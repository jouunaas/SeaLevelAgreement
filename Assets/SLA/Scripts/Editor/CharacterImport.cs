using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SLA.Game;
using UnityEditor;
using UnityEngine;

namespace SLA.EditorTools
{
    /// <summary>
    /// Rigged characters (Tools/CharacterForge -> Assets/SLA/Art/Characters/*.fbx) into the game. Import settings are
    /// MokkiWeekend's CastSetup.Configure (Generic, no clips, blend shapes, imported normals, MikkTSpace, metres);
    /// materials come from the forge's *.materials.json in the prop format (PropPipeline.ParseMaterials) as shared
    /// SLA/Stylized materials (the game tints skin and polo per avatar with property blocks, never by copying them);
    /// the prefab Resources/SLA/Characters/&lt;Name&gt;.prefab is the imported model without its Animator.
    /// Check(): the imported rig against the forge's manifest (&lt;Name&gt;.rig.json): every bone where the forge put it
    /// (1 mm, which also proves the axis conversion), unit scale, blend shapes, materials, vertex AO, triangle count.
    /// </summary>
    public sealed class CharacterImport : AssetPostprocessor
    {
        public const string Folder = "Assets/SLA/Art/Characters";
        public const string Prefabs = ProjectSetup.Res + "/Characters";
        static bool Ours(string path) => path.Replace('\\', '/').StartsWith(Folder + "/") && path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase);

        void OnPreprocessModel()
        {
            if (Ours(assetPath)) Configure((ModelImporter)assetImporter);
        }

        public static void Configure(ModelImporter mi)
        {
            mi.animationType = ModelImporterAnimationType.Generic; mi.importAnimation = false;
            mi.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            mi.optimizeGameObjects = false;                       // the game drives the joints by name
            mi.importBlendShapes = true; mi.importBlendShapeNormals = ModelImporterNormals.Calculate;
            mi.importNormals = ModelImporterNormals.Import; mi.importTangents = ModelImporterTangents.CalculateMikk; mi.normalSmoothingAngle = 180;
            mi.isReadable = false; mi.globalScale = 1; mi.useFileScale = true; mi.bakeAxisConversion = false;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.importVisibility = false; mi.importCameras = false; mi.importLights = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
            mi.skinWeights = ModelImporterSkinWeights.Standard;     // Unity keeps the four largest weights a vertex
        }

        /// <summary>Materials, remaps, prefabs. Called by PropPipeline.Sync (so by ProjectSetup.Run and check-props).</summary>
        public static void Sync()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) return;
            if (!AssetDatabase.IsValidFolder(Prefabs)) AssetDatabase.CreateFolder(ProjectSetup.Res, "Characters");
            var shader = Shader.Find("SLA/Stylized");
            foreach (var json in Directory.GetFiles(Folder, "*.materials.json"))
            {
                var fbx = json.Replace('\\', '/').Replace(".materials.json", ".fbx");
                var mi = AssetImporter.GetAtPath(fbx) as ModelImporter;
                if (mi == null) continue;
                var defs = PropPipeline.ParseMaterials(File.ReadAllText(json));
                // (2026-12-03, the Creator's Paint tab) <name>.paint.png beside the FBX: the paint layer on every slot (UV2)
                string paintPath = fbx.Replace(".fbx", ".paint.png");
                Texture2D paint = null;
                if (File.Exists(paintPath))
                {
                    if (AssetImporter.GetAtPath(paintPath) is TextureImporter ti && (ti.wrapMode != TextureWrapMode.Clamp || !ti.sRGBTexture || ti.maxTextureSize < 2048 || ti.textureCompression != TextureImporterCompression.CompressedHQ))
                    { ti.wrapMode = TextureWrapMode.Clamp; ti.sRGBTexture = true; ti.alphaIsTransparency = false; ti.maxTextureSize = 2048; ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.mipmapEnabled = true; ti.SaveAndReimport(); }
                    paint = AssetDatabase.LoadAssetAtPath<Texture2D>(paintPath);
                }
                var existing = mi.GetExternalObjectMap();
                bool changed = false;
                foreach (var kv in defs)
                {
                    string path = PropImport.Materials + "/" + kv.Key + ".mat";
                    var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
                    if (m.shader != shader) m.shader = shader;
                    var d = kv.Value;
                    m.SetColor("_BaseColor", new Color(d.color[0], d.color[1], d.color[2], 1));   // sRGB in, Unity linearises
                    m.SetFloat("_Metallic", d.metallic);
                    m.SetFloat("_Smoothness", d.smoothness);
                    m.SetFloat("_Grime", d.grime);
                    m.SetFloat("_Marks", 0);           // people are never marked by the start waterline
                    m.SetFloat("_Cull", 0);            // two-sided: the source mesh has single-sided garment edges and inward faces (Blender draws both sides)
                    m.SetFloat("_AO", 0.85f);
                    bool skin = kv.Key == "FND_Skin";
                    m.SetFloat("_Wrap", skin ? 0.55f : 0.35f);   // soft, a little subsurface-ish on the bean
                    m.SetFloat("_Sheen", skin ? 0.35f : kv.Key == "FND_Polo" ? 0.3f : 0.2f);
                    m.SetColor("_EmissionColor", Color.black);
                    m.SetTexture("_PaintMap", paint); m.SetFloat("_Paint", paint ? 1f : 0f);
                    m.enableInstancing = true;
                    EditorUtility.SetDirty(m);
                    var sid = new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key);
                    if (!existing.TryGetValue(sid, out var cur) || cur != m) { mi.AddRemap(sid, m); changed = true; }
                }
                AssetDatabase.SaveAssets();
                if (changed) mi.SaveAndReimport();
            }
            foreach (var fbx in Directory.GetFiles(Folder, "*.fbx").Select(p => p.Replace('\\', '/')))
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                if (model == null) continue;
                var go = Object.Instantiate(model);
                go.name = model.name;
                foreach (var an in go.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(an);
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    // bounds about the hips, wide enough for a raised arm, a presented badge and a hat
                    var hips = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Hips");
                    if (hips) smr.rootBone = hips;
                    smr.localBounds = new Bounds(Vector3.zero, new Vector3(2.4f, 2.6f, 2.4f));
                    smr.updateWhenOffscreen = false;
                    smr.skinnedMotionVectors = false;
                    smr.quality = SkinQuality.Bone4;
                }
                string path = Prefabs + "/" + model.name + ".prefab";
                PrefabUtility.SaveAsPrefabAsset(go, path);
                Object.DestroyImmediate(go);
                Debug.Log("[SLA] character prefab " + path);
            }
            AssetDatabase.SaveAssets();
        }

        static string V(Vector3 v) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:0.000}, {1:0.000}, {2:0.000})", v.x, v.y, v.z);

        /// <summary>Every character against its rig manifest (part of check-props: Logs/props-check.txt).</summary>
        public static void Check(StringBuilder sb, System.Action<bool, string> line)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) return;
            foreach (var json in Directory.GetFiles(Folder, "*.rig.json"))
            {
                var rig = JsonUtility.FromJson<FounderRig>(File.ReadAllText(json));
                string name = rig.name;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + "/" + name + ".prefab");
                if (prefab == null) { line(false, name + " prefab missing (" + Prefabs + ")"); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var root = go.transform;
                var all = root.GetComponentsInChildren<Transform>(true);
                line(all.All(t => (t.localScale - Vector3.one).sqrMagnitude < 1e-8f), $"{name} unit scale everywhere ({string.Join(", ", all.Where(t => (t.localScale - Vector3.one).sqrMagnitude >= 1e-8f).Select(t => t.name + " " + V(t.localScale)).Take(4))})");
                line(root.GetComponent<Animator>() == null, $"{name} has no Animator (the game poses it)");
                float worst = 0; string worstName = "-"; int missing = 0;
                foreach (var b in rig.bones)
                {
                    var t = all.FirstOrDefault(x => x.name == b.name);
                    if (t == null) { line(false, $"{name}.{b.name} missing"); missing++; continue; }
                    var p = root.InverseTransformPoint(t.position);
                    float d = (p - b.Head).magnitude;
                    if (d > worst) { worst = d; worstName = $"{b.name} at {V(p)} want {V(b.Head)}"; }
                    if (!string.IsNullOrEmpty(b.parent) && t.parent != null && t.parent.name != b.parent) line(false, $"{name}.{b.name} parent {t.parent.name} (want {b.parent})");
                }
                line(missing == 0 && worst < 0.001f, $"{name} {rig.bones.Length} bones where the forge put them: worst {worst * 1000:0.00} mm ({worstName})");
                // facing: the face is on +Z (Unity forward), the character's right hand on +X
                var eyeR = all.FirstOrDefault(x => x.name == "Eye.R"); var hips = all.FirstOrDefault(x => x.name == "Hips"); var handR = all.FirstOrDefault(x => x.name == "Hand.R");
                line(eyeR && hips && handR && eyeR.position.z > hips.position.z + 0.1f && handR.position.x > 0.5f,
                    $"{name} faces +Z with its right hand on +X (eye.R z {(eyeR ? eyeR.position.z : 0):0.000}, hips z {(hips ? hips.position.z : 0):0.000}, hand.R x {(handR ? handR.position.x : 0):0.000})");
                var smr = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                line(smr.Length == 1, $"{name} one skinned body ({smr.Length})");
                if (smr.Length > 0)
                {
                    var mesh = smr[0].sharedMesh;
                    var shapes = Enumerable.Range(0, mesh.blendShapeCount).Select(i => mesh.GetBlendShapeName(i)).ToArray();
                    var lost = rig.shapes.Where(s => !shapes.Contains(s)).ToArray();
                    line(lost.Length == 0, $"{name} blend shapes {shapes.Length}: {string.Join(", ", shapes)}" + (lost.Length > 0 ? " MISSING " + string.Join(", ", lost) : ""));
                    int tris = Enumerable.Range(0, mesh.subMeshCount).Sum(i => (int)mesh.GetIndexCount(i) / 3);
                    line(tris == rig.triangles, $"{name} triangles {tris} (forge {rig.triangles}), vertices {mesh.vertexCount} (forge {rig.vertices}, split by normals/UVs)");
                    line(mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color), $"{name} vertex AO present");
                    var mats = smr[0].sharedMaterials;
                    bool ok = mats.Length == rig.materials.Length && mats.All(m => m && m.shader && m.shader.name == "SLA/Stylized" && AssetDatabase.GetAssetPath(m).StartsWith(PropImport.Materials));
                    line(ok, $"{name} materials {string.Join(", ", mats.Select(m => m ? m.name : "null"))}");
                    line(smr[0].bones.Length >= 20 && smr[0].bones.All(b => b != null), $"{name} skinned to {smr[0].bones.Length} joints");
                }
                Object.DestroyImmediate(go);
            }
        }
    }
}
