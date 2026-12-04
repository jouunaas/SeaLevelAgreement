using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SLA.EditorTools
{
    /// <summary>
    /// Idempotent project setup and the Windows build (Tools/sla.sh setup | build). Everything Unity needs that is not
    /// code is generated here: the URP asset and renderer (depth + opaque textures for the ocean, SSAO), the runtime
    /// materials in Resources/SLA, the bootstrap scene and the player settings. Adapted from Thalassophobia's
    /// Editor/ProjectSetup.cs (URP asset, renderer feature by name, post-process data) and MoneyBin's BinSetup (fonts).
    /// Never hand-edit the generated assets: change this file and re-run setup.
    /// </summary>
    public static class ProjectSetup
    {
        public const string Settings = "Assets/SLA/Settings";
        public const string Res = "Assets/SLA/Resources/SLA";
        public const string ScenePath = "Assets/SLA/Scenes/Harbour.unity";
        public const string BuildDir = "Build/SeaLevelAgreement";
        public const string Exe = "SeaLevelAgreement.exe";

        static void Folder(string path)
        {
            var parts = path.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }

        static Material SaveMaterial(string shaderName, string path)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new Exception("[SLA] missing shader " + shaderName);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != shader) m.shader = shader;
            return m;
        }

        [MenuItem("SLA/Setup project")]
        public static void Run()
        {
            Folder(Settings); Folder(Res); Folder("Assets/SLA/Scenes");
            Fonts();
            LocalOceanSetup.Install();

            // ---- runtime materials (loaded from Resources; instanced at runtime, never written at runtime) ----
            var ocean = SaveMaterial("SLA/OceanSurface", Res + "/OceanSurface.mat");
            // Thalassophobia's tuned values (Resources/Thal/OceanSurface.mat), then the harbour grade (Docs/ART_UI_TOOLING.md)
            ocean.SetColor("_ShallowColor", new Color(0.03f, 0.62f, 0.56f));
            ocean.SetColor("_DeepColor", new Color(0.008f, 0.15f, 0.16f));   // deep teal (Thalassophobia: navy 0.006, 0.13, 0.20)
            ocean.SetFloat("_RefractionStrength", 0.04f);
            ocean.SetFloat("_Smoothness", 0.94f);
            ocean.SetFloat("_SunSpecular", 3f);
            ocean.SetColor("_FoamColor", new Color(0.75f, 0.85f, 0.85f));
            ocean.SetFloat("_FoamBias", 0.82f); ocean.SetFloat("_FoamAmount", 1.6f); ocean.SetFloat("_SSS", 1.4f); ocean.SetFloat("_SSR", 1f);
            EditorUtility.SetDirty(ocean);
            var sky = SaveMaterial("SLA/Sky", Res + "/Sky.mat");
            sky.SetFloat("_Cover", 0.34f); sky.SetFloat("_Exposure", 1.15f); sky.SetFloat("_CloudBright", 1.25f); sky.SetFloat("_CloudScale", 0.55f);
            sky.SetColor("_Ground", new Color(0.2f, 0.36f, 0.44f));
            EditorUtility.SetDirty(sky);
            // Every SLA shader gets a material in Resources so the build includes it (shaders found by name at runtime).
            foreach (var s in AssetDatabase.FindAssets("t:Shader", new[] { "Assets/SLA/Shaders" }))
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(AssetDatabase.GUIDToAssetPath(s));
                if (shader == null || shader.name == "SLA/OceanSurface" || shader.name == "SLA/Sky") continue;
                Folder(Res + "/ShaderRefs");
                SaveMaterial(shader.name, Res + "/ShaderRefs/" + shader.name.Replace('/', '_') + ".mat");
            }
            // URP shaders the runtime creates materials from (dev probes, the greybox, particles): referenced the same way.
            foreach (var name in new[] { "Universal Render Pipeline/Lit", "Universal Render Pipeline/Unlit", "Universal Render Pipeline/Particles/Unlit" })
            {
                Folder(Res + "/ShaderRefs");
                SaveMaterial(name, Res + "/ShaderRefs/" + name.Replace('/', '_').Replace(' ', '_') + ".mat");
            }

            // ---- renderer: forward, SSAO (depth source, after opaque), depth copied after opaques (the ocean reads it
            // in the transparent queue: Thalassophobia used After Transparents and relied on SSAO pulling the copy early)
            string rendererPath = Settings + "/Renderer.asset";
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (renderer == null) { renderer = ScriptableObject.CreateInstance<UniversalRendererData>(); AssetDatabase.CreateAsset(renderer, rendererPath); }
            var ppd = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            if (ppd != null) renderer.postProcessData = ppd;
            var ssaoType = typeof(UniversalRendererData).Assembly.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion");
            if (ssaoType != null && !renderer.rendererFeatures.Any(feature => feature && ssaoType.IsInstanceOfType(feature)))
            {
                var ssao = (ScriptableRendererFeature)ScriptableObject.CreateInstance(ssaoType);
                ssao.name = "SSAO";
                AssetDatabase.AddObjectToAsset(ssao, renderer);
                renderer.rendererFeatures.Add(ssao);
                var f = new SerializedObject(ssao);
                var st = f.FindProperty("m_Settings");
                void SetF(string field, float value) { var p = st?.FindPropertyRelative(field); if (p != null) p.floatValue = value; }
                SetF("Intensity", 0.9f); SetF("Radius", 0.35f); SetF("DirectLightingStrength", 0.2f);
                var ds = st?.FindPropertyRelative("Downsample"); if (ds != null) ds.boolValue = false;
                var method = st?.FindPropertyRelative("AOMethod"); if (method != null) method.enumValueIndex = 1;      // interleaved gradient (no TAA)
                var normals = st?.FindPropertyRelative("NormalSamples"); if (normals != null) normals.enumValueIndex = 1;
                var src = st?.FindPropertyRelative("Source"); if (src != null) src.enumValueIndex = 0;            // depth
                var after = st?.FindPropertyRelative("AfterOpaque"); if (after != null) after.boolValue = true;
                f.ApplyModifiedPropertiesWithoutUndo();
            }
            else if (ssaoType == null) Debug.LogWarning("[SLA] URP SSAO feature not found");
            if (!renderer.rendererFeatures.Any(feature => feature is Water.WaterLensFeature))
            {
                var lens = ScriptableObject.CreateInstance<Water.WaterLensFeature>();
                lens.name = "Water lens";
                AssetDatabase.AddObjectToAsset(lens, renderer);
                renderer.rendererFeatures.Add(lens);
            }
            var r = new SerializedObject(renderer);
            var map = r.FindProperty("m_RendererFeatureMap");
            map.ClearArray();
            for (int i = 0; i < renderer.rendererFeatures.Count; i++)
            {
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(renderer.rendererFeatures[i], out string _, out long id);
                map.InsertArrayElementAtIndex(i); map.GetArrayElementAtIndex(i).longValue = id;
            }
            r.FindProperty("m_RenderingMode").intValue = 0;
            var copy = r.FindProperty("m_CopyDepthMode"); if (copy != null) copy.intValue = 0;   // after opaques
            r.ApplyModifiedPropertiesWithoutUndo();
            renderer.SetDirty();
            EditorUtility.SetDirty(renderer);

            string pipePath = Settings + "/URP.asset";
            var pipe = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipePath);
            if (pipe == null) { pipe = UniversalRenderPipelineAsset.Create(renderer); AssetDatabase.CreateAsset(pipe, pipePath); }
            pipe.msaaSampleCount = 1;
            pipe.supportsHDR = true;
            pipe.supportsCameraDepthTexture = true;
            pipe.supportsCameraOpaqueTexture = true;
            pipe.shadowDistance = 80f;
            pipe.shadowCascadeCount = 2;
            pipe.maxAdditionalLightsCount = 8;
            pipe.renderScale = 1f;
            var so = new SerializedObject(pipe);
            so.FindProperty("m_MainLightShadowmapResolution").intValue = 2048;
            so.FindProperty("m_SoftShadowsSupported").boolValue = true;
            so.FindProperty("m_OpaqueDownsampling").intValue = 0;
            var cascade = so.FindProperty("m_Cascade2Split"); if (cascade != null) cascade.floatValue = 0.22f;
            var list = so.FindProperty("m_RendererDataList");
            list.arraySize = 1; list.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipe);
            GraphicsSettings.defaultRenderPipeline = pipe;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++) { QualitySettings.SetQualityLevel(i, false); QualitySettings.renderPipeline = pipe; }
            QualitySettings.SetQualityLevel(current, false);

            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.companyName = "NewUnityPatch";
            PlayerSettings.productName = "Sea Level Agreement";
            PlayerSettings.defaultScreenWidth = 1920; PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.gcIncremental = true;
            PlayerSettings.enableFrameTimingStats = true;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
            var ps = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            var input = ps.FindProperty("activeInputHandler");
            if (input != null) { input.intValue = 0; ps.ApplyModifiedPropertiesWithoutUndo(); }   // legacy Input Manager (one input owner)

            AssetDatabase.SaveAssets();
            foreach (var name in new[] { "SLA/OceanSurface", "SLA/Sky" }.Concat(Directory.Exists("Assets/SLA/Shaders")
                         ? AssetDatabase.FindAssets("t:Shader", new[] { "Assets/SLA/Shaders" }).Select(g => AssetDatabase.LoadAssetAtPath<Shader>(AssetDatabase.GUIDToAssetPath(g))?.name).Where(n => n != null)
                         : Enumerable.Empty<string>()).Distinct())
            {
                var shader = Shader.Find(name);
                if (shader == null) throw new Exception("[SLA] missing shader " + name);
                var errors = ShaderUtil.GetShaderMessages(shader).Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error).ToArray();
                if (errors.Length > 0) throw new Exception(name + ": " + string.Join("\n", errors.Select(e => e.message + " @" + e.file + ":" + e.line)));
            }

            // ---- forged props: palette materials, remaps, the runtime library (Docs/TECHNICAL_DESIGN.md "Props") ----
            PropPipeline.Sync();

            // ---- the one scene: a bootstrap object; the harbour is built in code (SLA.Game.Boot) ----
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var boot = new GameObject("Boot");
            boot.AddComponent<SLA.Game.Boot>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[SLA] setup done: URP " + pipePath + ", renderer features " + renderer.rendererFeatures.Count + ", scene " + ScenePath);
        }

        static void Fonts()
        {
            foreach (var (file, family) in new[] { ("FiraCondBold.ttf", "Fira Sans Condensed"), ("FiraCondExtraBold.ttf", "Fira Sans Condensed ExtraBold") })
            {
                if (AssetImporter.GetAtPath(Res + "/Fonts/" + file) is not TrueTypeFontImporter imp) { Debug.LogWarning("[SLA] missing font " + file); continue; }
                var names = new[] { family, "Segoe UI Symbol", "Segoe UI", "Arial" };
                if (imp.fontTextureCase == FontTextureCase.Dynamic && imp.includeFontData && string.Join(",", imp.fontNames ?? new string[0]) == string.Join(",", names)) continue;
                imp.fontTextureCase = FontTextureCase.Dynamic; imp.includeFontData = true; imp.fontNames = names; imp.fontRenderingMode = FontRenderingMode.Smooth;
                imp.SaveAndReimport();
            }
        }

        /// <summary>Setup, then the Windows player in Build/SeaLevelAgreement with a manifest (protocol, time, result).</summary>
        [MenuItem("SLA/Build Windows player")]
        public static void Build()
        {
            Run();
            Directory.CreateDirectory(BuildDir);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = Path.Combine(BuildDir, Exe),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            var s = report.summary;
            File.WriteAllText(Path.Combine(BuildDir, "build-manifest.txt"),
                $"product: Sea Level Agreement\nprotocol: {SLA.Net.Session.Protocol}\nunity: {Application.unityVersion}\nbuilt: {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n" +
                $"result: {s.result}\nsize: {s.totalSize / (1024 * 1024)} MB\nerrors: {s.totalErrors}\nwarnings: {s.totalWarnings}\n");
            Debug.Log($"[SLA] build {s.result}: {s.totalSize / (1024 * 1024)} MB, {s.totalErrors} errors, {s.totalWarnings} warnings -> {BuildDir}/{Exe}");
            if (s.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(2);
        }
    }
}
