using System.IO;
using UnityEditor;
using UnityEngine;

namespace SLA.EditorTools
{
    static class LocalOceanSetup
    {
        const string Pack = "Assets/Stylized Water 3";
        const string Bridge = "#include \"Assets/SLA/Shaders/StylizedOceanBridge.hlsl\"";

        public static void Install()
        {
            string source = Pack + "/Materials/StylizedWater3_ArcadeOcean.mat";
            var preset = AssetDatabase.LoadAssetAtPath<Material>(source);
            if (!preset) return;
            Patch("Libraries/Vertex.hlsl", "float3 offset = 0;",
                "float3 offset = SLAOceanOffset(positionWS.xz, input.uv0.xy);");
            Patch("Libraries/Vertex.hlsl", "output.normalWS = float4(normalInput.normalWS, positionWS.x);",
                "output.normalWS = float4(SLAOceanNormal(normalInput.normalWS, positionWS.xz), positionWS.x);");
            Patch("Passes/ForwardPass.hlsl", "ApplyFog(finalColor.rgb, inputData.fogCoord, scene.positionSS, positionWS, fogMask);",
                "if (_SLASeaMist.z > 0) SLAOceanFinish(finalColor.rgb, positionWS);\n\telse ApplyFog(finalColor.rgb, inputData.fogCoord, scene.positionSS, positionWS, fogMask);");
            AssetDatabase.ImportAsset(Pack + "/Shaders/StylizedWater3_Standard.watershader3", ImportAssetOptions.ForceUpdate);
            string target = ProjectSetup.Res + "/StylizedOcean.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(target);
            if (!material)
            {
                material = new Material(preset);
                AssetDatabase.CreateAsset(material, target);
            }
            else material.CopyPropertiesFromMaterial(preset);
            material.DisableKeyword("_WAVES");
            material.SetFloat("_WavesOn", 0);
            material.SetFloat("_Cull", 0);
            material.SetFloat("_ZWrite", 1);
            material.SetFloat("_EnvironmentReflectionsOn", 1);
            material.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            material.SetFloat("_ReflectionStrength", .24f);
            material.SetFloat("_ReflectionDistortion", .12f);
            material.SetFloat("_ReflectionBlur", .11f);
            material.SetFloat("_SunReflectionStrength", 2.4f);
            material.SetFloat("_SunReflectionSize", .82f);
            material.SetFloat("_RefractionStrength", .075f);
            material.SetFloat("_RefractionChromaticAberration", 0);
            material.SetFloat("_NormalStrength", .36f);
            material.SetFloat("_FoamBaseAmount", .08f);
            material.SetFloat("_CausticsBrightness", .38f);
            material.SetFloat("_CausticsChromance", .025f);
            material.SetFloat("_TranslucencyStrength", .32f);
            material.SetFloat("_DepthVertical", 1.24f);
            material.SetFloat("_DepthHorizontal", .52f);
            material.SetFloat("_EdgeFade", .25f);
            material.SetFloat("_IntersectionFoamOn", 1);
            material.EnableKeyword("_INTERSECTION_FOAM");
            material.SetFloat("_IntersectionLength", .38f);
            material.SetFloat("_IntersectionSharp", 0);
            material.SetColor("_BaseColor", new Color(.027f, .238f, .312f, .98f));
            material.SetColor("_ShallowColor", new Color(.052f, .38f, .43f, .38f));
            material.SetColor("_HorizonColor", new Color(.027f, .238f, .312f, 0));
            EditorUtility.SetDirty(material);
        }

        static void Patch(string relative, string original, string replacement)
        {
            string path = Pack + "/Shaders/" + relative;
            string content = File.ReadAllText(path);
            if (content.Contains(replacement)) return;
            if (!content.Contains(original))
                throw new System.InvalidOperationException("Stylized Water 3 bridge requires the 3.3.4 shader layout: " + relative);
            if (!content.Contains(Bridge)) content = Bridge + "\n" + content;
            File.WriteAllText(path, content.Replace(original, replacement));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
    }
}
