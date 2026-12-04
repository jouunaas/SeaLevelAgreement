using UnityEngine;
using UnityEngine.Rendering;

namespace SLA.Water
{
    // Ported from Thalassophobia (Assets/Thal/Scripts/Runtime/Water/Ocean.cs, 2026-12-02): namespace, host clock hook,
    // Gerstner switch and Resources path adapted; the surface, grid and wave maths are unchanged.
    /// <summary>
    /// The sea: one infinite surface at <see cref="SeaLevel"/> with Gerstner waves. The same wave set is
    /// evaluated here (buoyancy, swim/underwater checks, camera) and in Thal/OceanSurface.shader, so what you
    /// see is what the player floats on. The surface mesh is a camera-centred grid with rings that get coarser
    /// with distance, snapped to the coarse cell size to avoid swimming vertices.
    /// </summary>
    [ExecuteAlways, DefaultExecutionOrder(-200)]
    public sealed class Ocean : MonoBehaviour
    {
        public static Ocean Instance { get; private set; }

        [System.Serializable]
        public struct Wave
        {
            public float Wavelength;   // m
            public float Amplitude;    // m
            public float DirectionDeg; // world heading, 0 = +Z
            public float Steepness;    // 0..1 Gerstner Q
        }

        public float SeaLevel = 0f;
        public Wave[] Waves =
        {
            new Wave { Wavelength = 38f, Amplitude = 0.42f, DirectionDeg = 20f, Steepness = 0.55f },
            new Wave { Wavelength = 21f, Amplitude = 0.22f, DirectionDeg = -35f, Steepness = 0.5f },
            new Wave { Wavelength = 9.5f, Amplitude = 0.08f, DirectionDeg = 75f, Steepness = 0.45f },
            new Wave { Wavelength = 4.2f, Amplitude = 0.03f, DirectionDeg = 140f, Steepness = 0.4f },
        };
        public Material SurfaceMaterial;
        public Material StylizedMaterial;
        public bool Stylized { get; set; }
        Vector4 _swell, _cross;
        public void SetSwell(Vector4 swell, Vector4 cross)
        {
            _swell = swell;
            _cross = cross;
            Shader.SetGlobalVector("_SLABridgeSwell", swell);
            Shader.SetGlobalVector("_SLABridgeCross", cross);
            if (!SurfaceMaterial) return;
            SurfaceMaterial.SetVector("_SLASwell", swell);
            SurfaceMaterial.SetVector("_SLACrossSwell", cross);
        }

        static float SwellHeight(Vector4 wave, float x, float z, float time) =>
            wave.w * Mathf.Sin(wave.x * x + wave.y * z - wave.z * time);
        [Tooltip("Half size of the surface grid in metres; beyond it the horizon skirt takes over.")]
        public float Extent = 4096f;

        [Tooltip("GPU FFT ocean (used when playing on a GPU with compute shaders; Gerstner waves are the fallback).")]
        public OceanSimulation.Settings Simulation = new OceanSimulation.Settings();
        OceanSimulation _sim;
        public OceanSimulation Sim => _sim;
        static readonly int FftFlagId = Shader.PropertyToID("_ThalOceanFFT");

        const int MaxWaves = 4;
        static readonly int WaveA = Shader.PropertyToID("_ThalWaveA");   // dir.x, dir.z, k, amplitude
        static readonly int WaveB = Shader.PropertyToID("_ThalWaveB");   // steepness, speed, 0, 0
        static readonly int SeaLevelId = Shader.PropertyToID("_ThalSeaLevel");
        static readonly int WaveCountId = Shader.PropertyToID("_ThalWaveCount");
        static readonly int OceanTimeId = Shader.PropertyToID("_ThalOceanTime");
        readonly Vector4[] _a = new Vector4[MaxWaves];
        readonly Vector4[] _b = new Vector4[MaxWaves];
        Mesh _mesh;

        // Co-op: everyone runs the waves on the host clock, so every peer draws the same sea (SLA: the game sets Clock to the
        // net session's host time; the waves are cosmetic, gameplay reads the wave-free mean level only).
        public static System.Func<double> Clock;
        /// <summary>Force the Gerstner fallback (SLA: replaces Thalassophobia's -thalGerstner command-line read).</summary>
        public static bool ForceGerstner;
        public float Time => !Application.isPlaying ? (float)(System.DateTime.Now.TimeOfDay.TotalSeconds % 3600.0)
            : Clock != null ? (float)(Clock() % 4096.0) : UnityEngine.Time.time;

        void OnEnable()
        {
            Instance = this;
            if (_mesh == null) _mesh = BuildGrid();
            if (Application.isPlaying && _sim == null && !ForceGerstner && OceanSimulation.Supported)
                _sim = new OceanSimulation(Simulation);
            RenderPipelineManager.beginCameraRendering += DrawForCamera;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= DrawForCamera;
            _sim?.Dispose(); _sim = null;
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            PushGlobals();
            if (_sim != null && !Stylized) _sim.Update(Time, UnityEngine.Time.deltaTime);
            else Shader.SetGlobalFloat(FftFlagId, 0f);
        }

        void PushGlobals()
        {
            int n = Mathf.Min(Waves.Length, MaxWaves);
            for (int i = 0; i < MaxWaves; i++)
            {
                if (i >= n) { _a[i] = Vector4.zero; _b[i] = Vector4.zero; continue; }
                var w = Waves[i];
                float rad = w.DirectionDeg * Mathf.Deg2Rad;
                float k = 2f * Mathf.PI / Mathf.Max(0.1f, w.Wavelength);
                _a[i] = new Vector4(Mathf.Sin(rad), Mathf.Cos(rad), k, w.Amplitude);
                _b[i] = new Vector4(Mathf.Clamp01(w.Steepness), Mathf.Sqrt(9.81f / k), 0, 0);
            }
            Shader.SetGlobalVectorArray(WaveA, _a);
            Shader.SetGlobalVectorArray(WaveB, _b);
            Shader.SetGlobalInt(WaveCountId, n);
            Shader.SetGlobalFloat(SeaLevelId, SeaLevel);
            Shader.SetGlobalFloat("_SLABridgeSeaLevel", SeaLevel);
            Shader.SetGlobalFloat(OceanTimeId, Time);
            Shader.SetGlobalFloat("_SLABridgeTime", Time);
            WaterDisturbances.Upload();
            Shader.SetGlobalVector(RegionId, Region.HasValue ? new Vector4(Region.Value.min.x, Region.Value.min.z, Region.Value.max.x, Region.Value.max.z) : new Vector4(-1e7f, -1e7f, 1e7f, 1e7f));
        }

        /// <summary>Gerstner displacement of the surface point that rests at (x, z).</summary>
        public Vector3 Displacement(float x, float z, float t)
        {
            if (_sim != null && _sim.HasReadback) return _sim.Sample(x, z);
            Vector3 d = Vector3.zero;
            int n = Mathf.Min(Waves.Length, MaxWaves);
            for (int i = 0; i < n; i++)
            {
                var w = Waves[i];
                float rad = w.DirectionDeg * Mathf.Deg2Rad;
                float dx = Mathf.Sin(rad), dz = Mathf.Cos(rad);
                float k = 2f * Mathf.PI / Mathf.Max(0.1f, w.Wavelength);
                float c = Mathf.Sqrt(9.81f / k);
                float f = k * (dx * x + dz * z - c * t);
                float q = Mathf.Clamp01(w.Steepness) / (k * Mathf.Max(1e-4f, w.Amplitude) * n);
                q = Mathf.Min(q, 1f / (k * Mathf.Max(1e-4f, w.Amplitude)));
                float qa = q * w.Amplitude;
                d.x += dx * qa * Mathf.Cos(f);
                d.z += dz * qa * Mathf.Cos(f);
                d.y += w.Amplitude * Mathf.Sin(f);
            }
            return d;
        }

        /// <summary>Water surface height above (x, z), solving the horizontal Gerstner shift in a few steps.</summary>
        public float HeightAt(float x, float z) => HeightAt(x, z, Time);

        public float HeightAt(float x, float z, float t)
        {
            if (Region.HasValue && !InRegion(x, z)) return NoWater;
            if (Stylized) return SeaLevel + SwellHeight(_swell, x, z, t) + SwellHeight(_cross, x, z, t);
            float px = x, pz = z;
            Vector3 d = Vector3.zero;
            for (int i = 0; i < 3; i++)
            {
                d = Displacement(px, pz, t);
                px = x - d.x; pz = z - d.z;
            }
            return SeaLevel + d.y + SwellHeight(_swell, x, z, t) + SwellHeight(_cross, x, z, t) + WaterDisturbances.Height(x, z);
        }

        public bool IsUnderwater(Vector3 p) => p.y < SurfaceAt(p);

        // ---- where water exists ----------------------------------------------------------------------------
        public const float NoWater = -10000f;
        static readonly int RegionId = Shader.PropertyToID("_ThalWaterRegion");
        /// <summary>Water only inside this world XZ rectangle (the lobby pool); null = open sea everywhere.</summary>
        public static Bounds? Region;
        /// <summary>Scripted runs (tests, captures): a near-flat sea so the boat and the camera hold still. -thalWaves keeps real waves.</summary>
        public static bool Calm;
        /// <summary>Dry insides (the boat hull below its deck): no water, no swimming, no underwater look.</summary>
        public static readonly System.Collections.Generic.List<(Transform t, Bounds local)> Dry = new System.Collections.Generic.List<(Transform, Bounds)>();
        public static bool InRegion(float x, float z) => !Region.HasValue || (x >= Region.Value.min.x && x <= Region.Value.max.x && z >= Region.Value.min.z && z <= Region.Value.max.z);
        /// <summary>Wet even inside a dry box (the diving cage hanging off the stern: Contracts/DivingCage).</summary>
        public static System.Func<Vector3, bool> Wet;

        public static bool InDry(Vector3 p)
        {
            if (Wet != null && Wet(p)) return false;
            foreach (var (t, b) in Dry) if (t != null && b.Contains(t.InverseTransformPoint(p))) return true;
            return false;
        }
        /// <summary>The water surface above a 3D point, or NoWater where there is none (outside the region, inside a hull).</summary>
        public float SurfaceAt(Vector3 p) => InDry(p) ? NoWater : HeightAt(p.x, p.z);

        public float DepthBelowSurface(Vector3 p) => HeightAt(p.x, p.z) - p.y;

        void DrawForCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (SurfaceMaterial == null || _mesh == null) return;
            if (cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            const float snap = 16f;
            Vector3 c = cam.transform.position;
            var pos = new Vector3(Mathf.Floor(c.x / snap) * snap, SeaLevel, Mathf.Floor(c.z / snap) * snap);
            Graphics.RenderMesh(new RenderParams(Stylized ? StylizedMaterial : SurfaceMaterial)
            {
                camera = cam,
                worldBounds = new Bounds(pos, new Vector3(Extent * 2f, 20f, Extent * 2f)),
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                layer = gameObject.layer,
            }, _mesh, 0, Matrix4x4.Translate(pos));
        }

        /// <summary>Concentric LOD grid: 0.5 m cells near the camera, doubling each ring out to <see cref="Extent"/>.</summary>
        Mesh BuildGrid()
        {
            var verts = new System.Collections.Generic.List<Vector3>();
            var stitch = new System.Collections.Generic.List<Vector2>();
            var idx = new System.Collections.Generic.List<int>();
            float cell = 0.5f;
            float inner = 0f, outer = 48f;
            AddRing(verts, stitch, idx, 0f, outer, cell, outer < Extent);
            inner = outer;
            while (inner < Extent)
            {
                cell *= 2f;
                outer = Mathf.Min(Extent, inner * 2f);
                AddRing(verts, stitch, idx, inner, outer, cell, outer < Extent);
                inner = outer;
            }
            var m = new Mesh { name = "OceanGrid", indexFormat = IndexFormat.UInt32 };
            m.SetVertices(verts);
            m.SetUVs(0, stitch);
            var normals = new Vector3[verts.Count];
            var tangents = new Vector4[verts.Count];
            System.Array.Fill(normals, Vector3.up);
            System.Array.Fill(tangents, new Vector4(1, 0, 0, -1));
            m.normals = normals;
            m.tangents = tangents;
            m.SetIndices(idx, MeshTopology.Triangles, 0);
            m.bounds = new Bounds(Vector3.zero, new Vector3(Extent * 2f, 20f, Extent * 2f));
            m.hideFlags = HideFlags.DontSave;
            return m;
        }

        /// <summary>
        /// One ring of quads. Vertices on the ring's outer border that fall between two vertices of the next, twice
        /// as coarse ring get a stitch offset (uv0 = +-cell along the border): the shader displaces them by the average
        /// of their two coarse neighbours, so they sit exactly on the coarse edge and no T-junction cracks open.
        /// </summary>
        static void AddRing(System.Collections.Generic.List<Vector3> v, System.Collections.Generic.List<Vector2> st, System.Collections.Generic.List<int> idx,
            float inner, float outer, float cell, bool stitchOuter)
        {
            int n = Mathf.CeilToInt(outer * 2f / cell);
            float start = -outer;
            for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                float x0 = start + ix * cell, z0 = start + iz * cell, x1 = x0 + cell, z1 = z0 + cell;
                // Skip cells fully inside the inner square (covered by the finer ring).
                if (x0 >= -inner && x1 <= inner && z0 >= -inner && z1 <= inner) continue;
                int b = v.Count;
                foreach (var p in new[] { new Vector2(x0, z0), new Vector2(x0, z1), new Vector2(x1, z1), new Vector2(x1, z0) })
                {
                    v.Add(new Vector3(p.x, 0, p.y));
                    st.Add(stitchOuter ? Stitch(p, outer, cell) : Vector2.zero);
                }
                idx.Add(b); idx.Add(b + 1); idx.Add(b + 2); idx.Add(b); idx.Add(b + 2); idx.Add(b + 3);
            }
        }

        static Vector2 Stitch(Vector2 p, float outer, float cell)
        {
            const float eps = 1e-3f;
            bool onX = Mathf.Abs(Mathf.Abs(p.x) - outer) < eps, onZ = Mathf.Abs(Mathf.Abs(p.y) - outer) < eps;
            bool Odd(float c) => Mathf.Abs(Mathf.Repeat(c + outer, 2f * cell) - cell) < eps;
            if (onX && !onZ && Odd(p.y)) return new Vector2(0f, cell);  // border runs along z
            if (onZ && !onX && Odd(p.x)) return new Vector2(cell, 0f);
            return Vector2.zero;
        }
    }
}
