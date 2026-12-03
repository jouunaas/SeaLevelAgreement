using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace SLA.Water
{
    /// <summary>
    /// GPU FFT ocean: three cascades (long swell tile to capillary tile), each 256 x 256, rebuilt every frame by
    /// Resources/SLA/OceanFFT.compute. Shaders read the cascades as global textures (displacement, derivatives with
    /// mips, slope variance for LEAN roughness, persistent foam). The CPU side gets the same surface through an async
    /// readback of the displacement, so the boat and the swimmer float on exactly what is drawn (~2 frames late).
    /// </summary>
    public sealed class OceanSimulation : System.IDisposable
    {
        public const int Size = 256;
        public const int Cascades = 3;

        [System.Serializable]
        public sealed class Settings
        {
            [Header("Wind sea")]
            public float WindSpeed = 2.4f;            // m/s at 10 m: light air (calmer than Unreal lvl_0: the bobbing was too much)
            public float WindDirectionDeg = 20f;
            public float Fetch = 60000f;              // m
            [Range(0, 1)] public float Spread = 0.35f;
            public float Gamma = 3.3f;
            [Header("Swell")]
            public float SwellSpeed = 5.5f;
            public float SwellDirectionDeg = -15f;
            public float SwellFetch = 400000f;
            [Range(0, 2)] public float SwellAmount = 0.15f;   // a gentle long swell carries the shape
            [Header("Shape")]
            [Range(0, 1.5f)] public float Choppiness = 0.6f;
            public float ShortWaveFade = 0.025f;      // m: damps capillaries below ~15 cm
            public float FoamDecay = 0.55f;
            public int Seed = 7;
            public float[] Lengths = { 250f, 37f, 7.3f };
        }

        public readonly Settings Config;
        public RenderTexture[] Displacement = new RenderTexture[Cascades];
        public RenderTexture[] Derivatives = new RenderTexture[Cascades];
        public RenderTexture[] SlopeVariance = new RenderTexture[Cascades];
        RenderTexture[] _h0 = new RenderTexture[Cascades], _wave = new RenderTexture[Cascades];
        RenderTexture _fieldsA, _fieldsB;
        readonly ComputeShader _cs;
        readonly int _kInit, _kPack, _kTime, _kRows, _kCols, _kAssemble;
        readonly CommandBuffer _cmd = new CommandBuffer { name = "Ocean FFT" };
        string _builtFor;

        // CPU copy of the displacement of the two big cascades (the 7 m one is centimetres: not worth reading back).
        readonly Vector4[][] _cpu = { new Vector4[Size * Size], new Vector4[Size * Size] };
        readonly bool[] _pending = new bool[2];
        public bool HasReadback { get; private set; }

        static readonly int[] DispIds = { Shader.PropertyToID("_ThalOceanDisp0"), Shader.PropertyToID("_ThalOceanDisp1"), Shader.PropertyToID("_ThalOceanDisp2") };
        static readonly int[] DerivIds = { Shader.PropertyToID("_ThalOceanDeriv0"), Shader.PropertyToID("_ThalOceanDeriv1"), Shader.PropertyToID("_ThalOceanDeriv2") };
        static readonly int[] VarIds = { Shader.PropertyToID("_ThalOceanVar0"), Shader.PropertyToID("_ThalOceanVar1"), Shader.PropertyToID("_ThalOceanVar2") };
        static readonly int LengthsId = Shader.PropertyToID("_ThalOceanLengths");
        static readonly int FftId = Shader.PropertyToID("_ThalOceanFFT");

        public static bool Supported => SystemInfo.supportsComputeShaders && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
                                        && Resources.Load<ComputeShader>("SLA/OceanFFT") != null;

        public OceanSimulation(Settings settings)
        {
            Config = settings;
            _cs = Resources.Load<ComputeShader>("SLA/OceanFFT");
            _kInit = _cs.FindKernel("InitSpectrum"); _kPack = _cs.FindKernel("PackConjugate"); _kTime = _cs.FindKernel("TimeSpectrum");
            _kRows = _cs.FindKernel("FFTRows"); _kCols = _cs.FindKernel("FFTCols"); _kAssemble = _cs.FindKernel("Assemble");
            _fieldsA = Rt(RenderTextureFormat.ARGBFloat, false); _fieldsB = Rt(RenderTextureFormat.ARGBFloat, false);
            for (int c = 0; c < Cascades; c++)
            {
                _h0[c] = Rt(RenderTextureFormat.ARGBFloat, false);
                _wave[c] = Rt(RenderTextureFormat.ARGBFloat, false);
                Displacement[c] = Rt(RenderTextureFormat.ARGBFloat, true);
                Derivatives[c] = Rt(RenderTextureFormat.ARGBHalf, true);
                SlopeVariance[c] = Rt(RenderTextureFormat.RGHalf, true);
            }
        }

        static RenderTexture Rt(RenderTextureFormat f, bool mips)
        {
            var rt = new RenderTexture(Size, Size, 0, f, RenderTextureReadWrite.Linear)
            {
                enableRandomWrite = true, useMipMap = mips, autoGenerateMips = false,
                wrapMode = TextureWrapMode.Repeat, filterMode = mips ? FilterMode.Trilinear : FilterMode.Point,
                anisoLevel = mips ? 8 : 0, hideFlags = HideFlags.DontSave,
            };
            rt.Create();
            return rt;
        }

        string Signature() => JsonUtility.ToJson(Config);

        void BuildSpectrum()
        {
            var s = Config;
            _cs.SetInt("_Size", Size);
            _cs.SetFloat("_Gravity", 9.81f);
            _cs.SetInt("_Seed", s.Seed);
            _cs.SetVector("_Wind", new Vector4(Mathf.Max(0.5f, s.WindSpeed), s.Fetch, s.WindDirectionDeg * Mathf.Deg2Rad, s.Spread));
            float wa = s.WindDirectionDeg * Mathf.Deg2Rad;
            Shader.SetGlobalVector("_ThalWind", new Vector4(Mathf.Cos(wa), Mathf.Sin(wa), s.WindSpeed, 0f));   // surface windrows
            _cs.SetVector("_Swell", new Vector4(Mathf.Max(0.5f, s.SwellSpeed), s.SwellFetch, s.SwellDirectionDeg * Mathf.Deg2Rad, 0.1f));
            _cs.SetFloat("_WindGamma", s.Gamma); _cs.SetFloat("_SwellGamma", 3.3f);
            _cs.SetFloat("_SwellAmount", s.SwellAmount);
            _cs.SetFloat("_ShortWaveFade", s.ShortWaveFade);
            for (int c = 0; c < Cascades; c++)
            {
                float L = s.Lengths[c];
                // Each cascade owns a wavenumber band so no wave is counted twice: [6 pi / L_c, 6 pi / L_c+1).
                float kMin = c == 0 ? 0.0001f : Mathf.PI * 6f / L;
                float kMax = c == Cascades - 1 ? 9999f : Mathf.PI * 6f / s.Lengths[c + 1];
                _cs.SetFloat("_Length", L); _cs.SetFloat("_KMin", kMin); _cs.SetFloat("_KMax", kMax);
                _cs.SetInt("_Seed", s.Seed + c * 101);
                _cs.SetTexture(_kInit, "_H0K", _h0[c]); _cs.SetTexture(_kInit, "_WaveData", _wave[c]);
                _cs.Dispatch(_kInit, Size / 8, Size / 8, 1);
                _cs.SetTexture(_kPack, "_H0K", _h0[c]); _cs.SetTexture(_kPack, "_FieldsA", _fieldsA);
                _cs.Dispatch(_kPack, Size / 8, Size / 8, 1);
                Graphics.CopyTexture(_fieldsA, _h0[c]);
            }
            _builtFor = Signature();
        }

        public void Update(float time, float dt)
        {
            if (_builtFor != Signature()) BuildSpectrum();
            var cmd = _cmd;
            cmd.Clear();
            cmd.SetComputeFloatParam(_cs, "_Time", time);
            cmd.SetComputeFloatParam(_cs, "_DeltaTime", Mathf.Clamp(dt, 0f, 0.1f));
            cmd.SetComputeFloatParam(_cs, "_Lambda", Config.Choppiness);
            cmd.SetComputeFloatParam(_cs, "_FoamDecay", Config.FoamDecay);
            for (int c = 0; c < Cascades; c++)
            {
                cmd.SetComputeTextureParam(_cs, _kTime, "_H0K", _h0[c]);
                cmd.SetComputeTextureParam(_cs, _kTime, "_WaveData", _wave[c]);
                cmd.SetComputeTextureParam(_cs, _kTime, "_FieldsA", _fieldsA);
                cmd.SetComputeTextureParam(_cs, _kTime, "_FieldsB", _fieldsB);
                cmd.DispatchCompute(_cs, _kTime, Size / 8, Size / 8, 1);
                foreach (int k in new[] { _kRows, _kCols })
                {
                    cmd.SetComputeTextureParam(_cs, k, "_FieldsA", _fieldsA);
                    cmd.SetComputeTextureParam(_cs, k, "_FieldsB", _fieldsB);
                    cmd.DispatchCompute(_cs, k, 1, Size, 1);
                }
                cmd.SetComputeTextureParam(_cs, _kAssemble, "_FieldsA", _fieldsA);
                cmd.SetComputeTextureParam(_cs, _kAssemble, "_FieldsB", _fieldsB);
                cmd.SetComputeTextureParam(_cs, _kAssemble, "_Displacement", Displacement[c], 0);
                cmd.SetComputeTextureParam(_cs, _kAssemble, "_Derivatives", Derivatives[c], 0);
                cmd.SetComputeTextureParam(_cs, _kAssemble, "_SlopeVariance", SlopeVariance[c], 0);
                cmd.DispatchCompute(_cs, _kAssemble, Size / 8, Size / 8, 1);
                cmd.GenerateMips(Displacement[c]);
                cmd.GenerateMips(Derivatives[c]);
                cmd.GenerateMips(SlopeVariance[c]);
            }
            Graphics.ExecuteCommandBuffer(cmd);

            for (int c = 0; c < Cascades; c++)
            {
                Shader.SetGlobalTexture(DispIds[c], Displacement[c]);
                Shader.SetGlobalTexture(DerivIds[c], Derivatives[c]);
                Shader.SetGlobalTexture(VarIds[c], SlopeVariance[c]);
            }
            Shader.SetGlobalVector(LengthsId, new Vector4(Config.Lengths[0], Config.Lengths[1], Config.Lengths[2], 0));
            Shader.SetGlobalFloat(FftId, 1f);

            for (int c = 0; c < 2; c++)
            {
                if (_pending[c]) continue;
                _pending[c] = true;
                int cc = c;
                AsyncGPUReadback.Request(Displacement[c], 0, TextureFormat.RGBAFloat, r =>
                {
                    _pending[cc] = false;
                    if (r.hasError) return;
                    r.GetData<Vector4>().CopyTo(_cpu[cc]);
                    if (cc == 0) HasReadback = true;
                });
            }
        }

        /// <summary>Displacement of the surface point resting at (x, z), from the read-back cascades.</summary>
        public Vector3 Sample(float x, float z)
        {
            Vector3 d = Vector3.zero;
            for (int c = 0; c < 2; c++)
            {
                float L = Config.Lengths[c];
                float u = x / L * Size - 0.5f, v = z / L * Size - 0.5f;
                int x0 = Mathf.FloorToInt(u), z0 = Mathf.FloorToInt(v);
                float fx = u - x0, fz = v - z0;
                var a = _cpu[c];
                Vector4 p00 = a[Idx(x0, z0)], p10 = a[Idx(x0 + 1, z0)], p01 = a[Idx(x0, z0 + 1)], p11 = a[Idx(x0 + 1, z0 + 1)];
                Vector4 s = Vector4.Lerp(Vector4.Lerp(p00, p10, fx), Vector4.Lerp(p01, p11, fx), fz);
                d += new Vector3(s.x, s.y, s.z);
            }
            return d;
        }

        static int Idx(int x, int z) => ((z % Size + Size) % Size) * Size + ((x % Size + Size) % Size);

        public void Dispose()
        {
            Shader.SetGlobalFloat(FftId, 0f);
            void Kill(RenderTexture t) { if (t != null) { t.Release(); Object.Destroy(t); } }
            Kill(_fieldsA); Kill(_fieldsB);
            for (int c = 0; c < Cascades; c++) { Kill(_h0[c]); Kill(_wave[c]); Kill(Displacement[c]); Kill(Derivatives[c]); Kill(SlopeVariance[c]); }
            _cmd.Release();
        }
    }
}
