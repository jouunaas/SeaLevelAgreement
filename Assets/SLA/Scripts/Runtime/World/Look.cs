using SLA.Water;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SLA.World
{
    /// <summary>
    /// The harbour's light and water: sun, sky, fog, ambient, the post volume, and the Thalassophobia ocean with the
    /// handful of globals its surface shader reads that Thalassophobia's UnderwaterPresentation used to set (the stub).
    /// The camera stays above the water by design (life vests); <see cref="UnderwaterTint"/> is the safety net.
    /// Values: Docs/ART_UI_TOOLING.md "Lighting". Build once at boot; <see cref="SeaLevel"/> follows the shared simulation.
    /// </summary>
    public sealed class Look : MonoBehaviour
    {
        public static Look I { get; private set; }
        public Ocean Ocean { get; private set; }
        public Light Sun { get; private set; }
        public Volume Volume { get; private set; }
        public VolumeProfile Profile { get; private set; }
        /// <summary>The visible mean water level (world Y). The renderer follows the simulation through this.</summary>
        public float SeaLevel { get => Ocean ? Ocean.SeaLevel : 0; set { if (Ocean) Ocean.SeaLevel = value; Shader.SetGlobalFloat(SeaLevelId, value); } }
        public static float UnderwaterTint;   // 0..1, the HUD draws a teal veil when the eye dips (should be rare)

        [System.Serializable]
        public sealed class PostSettings
        {
            public string antialiasing = "SubpixelMorphologicalAntiAliasing", antialiasingQuality = "High";
            public bool colorDithering = true;
            public float shadowDitherStrength = .045f, postExposure = .25f, contrast = 10, saturation = 14, temperature = 6, tint = 2;
            public float bloomIntensity = .3f, bloomThreshold = 1.1f, vignetteIntensity = .2f;
        }
        public PostSettings Post { get; private set; }
        bool _previewPost = true;
        public bool PreviewPost => _previewPost;
        static string PostPath => System.IO.Path.Combine(Application.persistentDataPath, "post_processing.json");

        static PostSettings ReadPostDefaults()
        {
            var post = new PostSettings();
            var settings = Resources.Load<TextAsset>("SLA/post_processing");
            if (settings) JsonUtility.FromJsonOverwrite(settings.text, post);
            return post;
        }

        public string SavePost()
        {
            try
            {
                System.IO.File.WriteAllText(PostPath, JsonUtility.ToJson(Post, true));
                return "Saved on this device";
            }
            catch (System.Exception e) when (e is System.IO.IOException || e is System.UnauthorizedAccessException)
            {
                Debug.LogWarning(e.Message);
                return "Could not save post settings";
            }
        }

        public void ResetPost(Camera camera)
        {
            Post = ReadPostDefaults();
            ApplyPost(camera);
        }

        public void SetPreview(bool enabled, Camera camera)
        {
            _previewPost = enabled;
            ApplyPost(camera);
        }

        public void ApplyPost(Camera camera)
        {
            Shader.SetGlobalFloat("_SLA_ShadowDither", _previewPost ? Mathf.Clamp01(Post.shadowDitherStrength) : 0f);
            if (Profile.TryGet<ColorAdjustments>(out var ca))
            {
                ca.postExposure.value = Post.postExposure;
                ca.contrast.value = Post.contrast;
                ca.saturation.value = Post.saturation;
            }
            if (Profile.TryGet<WhiteBalance>(out var wb))
            {
                wb.temperature.value = Post.temperature;
                wb.tint.value = Post.tint;
            }
            if (Profile.TryGet<Bloom>(out var bloom))
            {
                bloom.threshold.value = Post.bloomThreshold;
                bloom.intensity.value = Post.bloomIntensity;
            }
            if (Profile.TryGet<Vignette>(out var vig)) vig.intensity.value = Post.vignetteIntensity;
            if (camera) ConfigureCamera(camera);
        }

        public void ConfigureCamera(Camera camera)
        {
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = _previewPost;
            data.dithering = _previewPost && Post.colorDithering;
            data.antialiasing = _previewPost && System.Enum.TryParse(Post.antialiasing, true, out AntialiasingMode aa)
                ? aa : AntialiasingMode.None;
            if (System.Enum.TryParse(Post.antialiasingQuality, true, out AntialiasingQuality quality)) data.antialiasingQuality = quality;
        }

        static readonly int SeaLevelId = Shader.PropertyToID("_SLA_SeaLevel");
        static readonly int StartLevelId = Shader.PropertyToID("_SLA_StartLevel");

        // the water globals Thalassophobia's UnderwaterPresentation set every frame (Docs/DONOR_SURVEY.md, Thalassophobia)
        static readonly int Underwater = Shader.PropertyToID("_ThalUnderwater"), NearSurface = Shader.PropertyToID("_ThalNearSurface"),
            Extinction = Shader.PropertyToID("_ThalWaterExtinction"), CausticI = Shader.PropertyToID("_ThalCausticIntensity"),
            CausticS = Shader.PropertyToID("_ThalCausticScale"), SunDir = Shader.PropertyToID("_ThalSunDir"), SunColor = Shader.PropertyToID("_ThalSunColor"),
            Overcast = Shader.PropertyToID("_ThalOvercast");

        /// <summary>Harbour water: about 3x the open-ocean extinction of Thalassophobia's OpenWater profile, so the basin reads
        /// teal and the bed fades out within a few metres (the brief: deep teal water).</summary>
        public Vector3 WaterExtinction = new Vector3(0.30f, 0.085f, 0.07f);

        public static Look Build(float startLevel)
        {
            var go = new GameObject("Look");
            var l = go.AddComponent<Look>();
            I = l;
            l.Make(startLevel);
            return l;
        }

        void Make(float startLevel)
        {
            Post = ReadPostDefaults();
            if (!Args.Automated)
            {
                try
                {
                    if (System.IO.File.Exists(PostPath)) JsonUtility.FromJsonOverwrite(System.IO.File.ReadAllText(PostPath), Post);
                }
                catch (System.Exception e) when (e is System.IO.IOException || e is System.UnauthorizedAccessException || e is System.ArgumentException)
                {
                    Debug.LogWarning(e.Message);
                    Post = ReadPostDefaults();
                }
            }
            Shader.SetGlobalFloat(StartLevelId, startLevel);
            // ---- sun: late morning, from behind the arrival camera's left shoulder (the float looks north at the boat)
            var sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(transform);
            Sun = sunGo.AddComponent<Light>();
            Sun.type = LightType.Directional;
            Sun.transform.rotation = Quaternion.Euler(38f, 28f, 0f);
            Sun.intensity = 1.75f;
            Sun.color = new Color(1f, 0.94f, 0.84f);
            Sun.shadows = LightShadows.Soft;
            Sun.shadowStrength = 0.92f;
            Sun.shadowBias = 0.04f; Sun.shadowNormalBias = 0.35f;
            RenderSettings.sun = Sun;

            // ---- sky: Thalassophobia's noon sky shader, instanced (never write the asset at runtime)
            var skyMat = Resources.Load<Material>("SLA/Sky");
            if (skyMat) RenderSettings.skybox = new Material(skyMat);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.56f, 0.67f, 0.80f);
            RenderSettings.ambientEquatorColor = new Color(0.46f, 0.50f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.20f, 0.17f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(0.66f, 0.76f, 0.83f);
            RenderSettings.fogDensity = 0.0011f;
            DynamicGI.UpdateEnvironment();

            // ---- post: Thalassophobia AboveWater grade (Neutral tonemapping forced at runtime there), warmed for the harbour
            Profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tm = Profile.Add<Tonemapping>(true); tm.mode.value = TonemappingMode.Neutral;
            Profile.Add<ColorAdjustments>(true);
            Profile.Add<WhiteBalance>(true);
            Profile.Add<Bloom>(true).scatter.value = .7f;
            Profile.Add<Vignette>(true).smoothness.value = .45f;
            var smh = Profile.Add<ShadowsMidtonesHighlights>(true); smh.shadows.value = new Vector4(0.96f, 1.0f, 1.05f, 0f); smh.highlights.value = new Vector4(1.04f, 1.0f, 0.95f, 0f);
            var volGo = new GameObject("Post");
            volGo.transform.SetParent(transform);
            Volume = volGo.AddComponent<Volume>();
            Volume.isGlobal = true; Volume.priority = 1; Volume.sharedProfile = Profile;
            ApplyPost(null);

            // ---- the ocean: Thalassophobia's FFT sea, calmed for a harbour
            var oceanGo = new GameObject("Ocean");
            oceanGo.transform.SetParent(transform);
            oceanGo.SetActive(false);
            Ocean = oceanGo.AddComponent<Ocean>();
            var mat = Resources.Load<Material>("SLA/OceanSurface");
            Ocean.SurfaceMaterial = mat ? new Material(mat) : null;
            Ocean.StylizedMaterial = Resources.Load<Material>("SLA/StylizedOcean");
            Shader.SetGlobalVector("_SLASeaMist", Vector4.zero);
            Ocean.SeaLevel = startLevel;
            // sheltered harbour: light air over a short fetch, a trace of swell through the entrance (Thalassophobia's open
            // sea used 60 km fetch and 0.15 swell: ~0.6 m chop at the dock, measured by Tools/sla.sh probe-ocean)
            Ocean.Simulation.WindSpeed = 2.0f;
            Ocean.Simulation.WindDirectionDeg = 35f;
            Ocean.Simulation.Fetch = 1500f;
            Ocean.Simulation.SwellAmount = 0.02f;
            Ocean.Simulation.SwellSpeed = 4f;
            Ocean.Simulation.SwellDirectionDeg = 10f;
            Ocean.Simulation.Choppiness = 0.5f;
            Ocean.Ocean_Waves_Harbour();
            if (Args.Has("-slaThalSea"))
            {
                // the A/B view for Docs/ART_UI_TOOLING.md "Captures and comparisons": Thalassophobia's own sea. Its material
                // differs from ours only in the deep colour (Resources/Thal/OceanSurface.mat); its simulation is the
                // OceanSimulation defaults this copy kept (60 km fetch, 0.15 swell, 2.4 m/s wind, choppiness 0.6)
                Ocean.Simulation = new OceanSimulation.Settings();
                if (Ocean.SurfaceMaterial) Ocean.SurfaceMaterial.SetColor("_DeepColor", new Color(0.006f, 0.13f, 0.2f));
                Debug.Log("[SLA] -slaThalSea: Thalassophobia's sea settings and deep colour");
            }
            oceanGo.SetActive(true);
            SeaLevel = startLevel;
        }

        void LateUpdate()
        {
            if (Sun == null) return;
            Shader.SetGlobalFloat(Underwater, 0f);
            Shader.SetGlobalFloat(NearSurface, 0f);
            Shader.SetGlobalVector(Extinction, WaterExtinction);
            Shader.SetGlobalFloat(CausticI, 1.1f);
            Shader.SetGlobalFloat(CausticS, 1.6f);
            Shader.SetGlobalVector(SunDir, -Sun.transform.forward);
            Shader.SetGlobalVector(SunColor, (Vector4)(Sun.color * Sun.intensity));
            Shader.SetGlobalFloat(Overcast, 0f);
            var cam = Camera.main;
            UnderwaterTint = cam && Ocean ? Mathf.Clamp01((SeaLevel - cam.transform.position.y) * 4f) : 0f;
        }
    }

    static class OceanHarbourExt
    {
        /// <summary>Gerstner fallback scaled down for a sheltered harbour (Thalassophobia's open-sea set, about 40 %).</summary>
        public static void Ocean_Waves_Harbour(this Ocean o)
        {
            o.Waves = new[]
            {
                new Ocean.Wave { Wavelength = 26f, Amplitude = 0.16f, DirectionDeg = 20f, Steepness = 0.5f },
                new Ocean.Wave { Wavelength = 14f, Amplitude = 0.08f, DirectionDeg = -35f, Steepness = 0.45f },
                new Ocean.Wave { Wavelength = 6.5f, Amplitude = 0.035f, DirectionDeg = 75f, Steepness = 0.4f },
                new Ocean.Wave { Wavelength = 3.1f, Amplitude = 0.015f, DirectionDeg = 140f, Steepness = 0.35f },
            };
        }
    }
}
