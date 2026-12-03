using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace SLA.EditorTools
{
    /// <summary>
    /// Forged props (Tools/PropForge -> Assets/SLA/Art/Models/*.fbx) into the game:
    ///   import settings (metres, no cameras/lights/animation, vertex colours kept);
    ///   one shared material per palette slot (Assets/SLA/Art/Materials/SLA_*.mat on SLA/Stylized, values from every
    ///   *.materials.json) remapped onto each FBX;
    ///   COL_Box_* / COL_Capsule_* / COL_Sphere_* proxies -> primitive colliders, their renderers stripped;
    ///   Resources/SLA/PropLibrary.asset listing every model for runtime spawning (the "prefab" step: the game
    ///   instantiates the imported model and finds Socket_* transforms by name).
    /// Check(): every *.forge.json's expected sockets (Unity space, written by the forge before export) against the
    /// imported model: position within 1 mm, forward and up within 0.5 degrees, unit scale, palette materials, colliders.
    /// </summary>
    public sealed class PropImport : AssetPostprocessor
    {
        public const string Models = "Assets/SLA/Art/Models";
        public const string Materials = "Assets/SLA/Art/Materials";
        static bool Ours(string path) => path.Replace('\\', '/').StartsWith(Models + "/") && path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase);

        void OnPreprocessModel()
        {
            if (!Ours(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f; mi.useFileScale = true; mi.bakeAxisConversion = false;
            mi.importCameras = false; mi.importLights = false; mi.importVisibility = false;
            mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None;
            mi.importBlendShapes = false; mi.importNormals = ModelImporterNormals.Import; mi.importTangents = ModelImporterTangents.None;
            mi.meshCompression = ModelImporterMeshCompression.Off; mi.isReadable = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
        }

        void OnPostprocessModel(GameObject root)
        {
            if (!Ours(assetPath)) return;
            foreach (var t in root.GetComponentsInChildren<Transform>(true).ToArray())
            {
                if (!t.name.StartsWith("COL_")) continue;
                var mf = t.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var b = mf.sharedMesh.bounds;
                var kind = t.name.Split('_')[1];
                if (kind == "Box") { var c = t.gameObject.AddComponent<BoxCollider>(); c.center = b.center; c.size = b.size; }
                else if (kind == "Sphere") { var c = t.gameObject.AddComponent<SphereCollider>(); c.center = b.center; c.radius = Mathf.Max(b.extents.x, b.extents.y, b.extents.z); }
                else
                {
                    var c = t.gameObject.AddComponent<CapsuleCollider>(); c.center = b.center;
                    var s = b.size; int axis = s.x >= s.y && s.x >= s.z ? 0 : s.y >= s.z ? 1 : 2;
                    c.direction = axis; c.height = s[axis];
                    c.radius = Mathf.Max(axis == 0 ? 0 : s.x, axis == 1 ? 0 : s.y, axis == 2 ? 0 : s.z) * 0.5f;
                }
                Object.DestroyImmediate(t.GetComponent<MeshRenderer>());
                Object.DestroyImmediate(mf);
            }
        }
    }

    public static class PropPipeline
    {
        [System.Serializable] internal sealed class MatDef { public float[] color; public float metallic; public float smoothness; public float grime; public float[] emission; }

        /// <summary>Materials from every *.materials.json, remaps onto every model, the runtime library. Called by ProjectSetup.Run.</summary>
        public static void Sync()
        {
            if (!AssetDatabase.IsValidFolder("Assets/SLA/Art")) AssetDatabase.CreateFolder("Assets/SLA", "Art");
            if (!AssetDatabase.IsValidFolder(PropImport.Models)) AssetDatabase.CreateFolder("Assets/SLA/Art", "Models");
            if (!AssetDatabase.IsValidFolder(PropImport.Materials)) AssetDatabase.CreateFolder("Assets/SLA/Art", "Materials");
            var shader = Shader.Find("SLA/Stylized");
            var slotsByModel = new Dictionary<string, List<string>>();
            foreach (var json in Directory.GetFiles(PropImport.Models, "*.materials.json"))
            {
                var text = File.ReadAllText(json);
                var defs = ParseMaterials(text);
                var fbx = json.Replace('\\', '/').Replace(".materials.json", ".fbx");
                slotsByModel[fbx] = defs.Keys.ToList();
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
                    if (System.IO.Path.GetFileName(fbx).StartsWith("Hat_")) m.SetFloat("_Marks", 0);   // worn by a founder: never marked by the start waterline
                    m.SetColor("_EmissionColor", d.emission != null ? new Color(d.emission[0], d.emission[1], d.emission[2]) * 2.5f : Color.black);
                    m.enableInstancing = true;
                    EditorUtility.SetDirty(m);
                }
            }
            AssetDatabase.SaveAssets();
            foreach (var kv in slotsByModel)
            {
                var mi = AssetImporter.GetAtPath(kv.Key) as ModelImporter;
                if (mi == null) continue;
                foreach (var slot in kv.Value)
                {
                    var m = AssetDatabase.LoadAssetAtPath<Material>(PropImport.Materials + "/" + slot + ".mat");
                    if (m != null) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), slot), m);
                }
                mi.SaveAndReimport();
            }
            // the runtime library
            var lib = AssetDatabase.LoadAssetAtPath<PropLibrary>(ProjectSetup.Res + "/PropLibrary.asset");
            if (lib == null) { lib = ScriptableObject.CreateInstance<PropLibrary>(); AssetDatabase.CreateAsset(lib, ProjectSetup.Res + "/PropLibrary.asset"); }
            lib.Models = Directory.GetFiles(PropImport.Models, "*.fbx").Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p.Replace('\\', '/'))).Where(g => g != null).ToArray();
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            Debug.Log($"[SLA] props: {slotsByModel.Count} models, {lib.Models.Length} in library");
            CharacterImport.Sync();
        }

        // tiny parser for the forge's {"SLA_X": {"color": [..], "metallic": .., ...}, ...} (JsonUtility has no dictionaries)
        internal static Dictionary<string, MatDef> ParseMaterials(string text)
        {
            var result = new Dictionary<string, MatDef>();
            int i = text.IndexOf('{') + 1;
            while (true)
            {
                int q0 = text.IndexOf('"', i); if (q0 < 0) break;
                int q1 = text.IndexOf('"', q0 + 1);
                string key = text.Substring(q0 + 1, q1 - q0 - 1);
                int b0 = text.IndexOf('{', q1), depth = 0, b1 = b0;
                for (; b1 < text.Length; b1++) { if (text[b1] == '{') depth++; else if (text[b1] == '}' && --depth == 0) break; }
                var body = text.Substring(b0, b1 - b0 + 1).Replace("null", "[]");
                var d = JsonUtility.FromJson<MatDef>(body);
                if (d.emission != null && d.emission.Length == 0) d.emission = null;
                result[key] = d;
                i = b1 + 1;
            }
            return result;
        }

        [System.Serializable] class Sock { public float[] pos; public float[] fwd; public float[] up; }

        /// <summary>Batch: every forged model against its .forge.json. Writes Logs/props-check.txt; exit 1 on any FAIL.</summary>
        [MenuItem("SLA/Check forged props")]
        public static void Check()
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            Sync();
            var sb = new StringBuilder();
            bool allOk = true;
            void Line(bool ok, string s) { sb.AppendLine((ok ? "PASS " : "FAIL ") + s); allOk &= ok; }
            foreach (var json in Directory.GetFiles(PropImport.Models, "*.forge.json"))
            {
                var text = File.ReadAllText(json);
                string fbx = json.Replace('\\', '/').Replace(".forge.json", ".fbx");
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                string name = Path.GetFileNameWithoutExtension(fbx);
                if (model == null) { Line(false, name + " not imported"); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var root = go.transform;
                Line(root.localScale == Vector3.one && root.GetComponentsInChildren<Transform>().All(t => t.localScale == Vector3.one), $"{name} unit scale everywhere (root {root.localScale})");
                Line(Quaternion.Angle(root.localRotation, Quaternion.identity) < 0.01f, $"{name} root rotation {root.localRotation.eulerAngles}");
                // sockets: the json block "sockets": {"Socket_X": {"pos": [..], "fwd": [..], "up": [..]}, ...}
                int s0 = text.IndexOf("\"sockets\"");
                int b0 = text.IndexOf('{', s0), depth = 0, b1 = b0;
                for (; b1 < text.Length; b1++) { if (text[b1] == '{') depth++; else if (text[b1] == '}' && --depth == 0) break; }
                string block = text.Substring(b0 + 1, b1 - b0 - 1);
                int k = 0, count = 0;
                while (true)
                {
                    int q0 = block.IndexOf('"', k); if (q0 < 0) break;
                    int q1 = block.IndexOf('"', q0 + 1);
                    string sname = block.Substring(q0 + 1, q1 - q0 - 1);
                    int c0 = block.IndexOf('{', q1), c1 = block.IndexOf('}', c0);
                    var exp = JsonUtility.FromJson<Sock>(block.Substring(c0, c1 - c0 + 1));
                    k = c1 + 1; count++;
                    var t = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == sname);
                    if (t == null) { Line(false, $"{name}.{sname} missing"); continue; }
                    var p = root.InverseTransformPoint(t.position);
                    var f = root.InverseTransformDirection(t.forward);
                    var u = root.InverseTransformDirection(t.up);
                    var ep = new Vector3(exp.pos[0], exp.pos[1], exp.pos[2]);
                    var ef = new Vector3(exp.fwd[0], exp.fwd[1], exp.fwd[2]);
                    var eu = new Vector3(exp.up[0], exp.up[1], exp.up[2]);
                    float dp = (p - ep).magnitude, af = Vector3.Angle(f, ef), au = Vector3.Angle(u, eu);
                    Line(dp < 0.001f && af < 0.5f && au < 0.5f,
                        $"{name}.{sname} pos {V(p)} (want {V(ep)}, off {dp * 1000:0.00} mm) fwd {V(f)} (want {V(ef)}, {af:0.00} deg) up {V(u)} (want {V(eu)}, {au:0.00} deg)");
                    float det = Vector3.Dot(Vector3.Cross(t.right, t.up), t.forward);
                    Line(det > 0.999f, $"{name}.{sname} handedness {det:0.000} (no mirroring)");
                }
                // a worn hat (forge_hat_*.py) has no sockets: it is built in the founder's Hat-joint space instead
                bool worn = name.StartsWith("Hat_");
                bool noSockets = name is "DockLadder" or "DeliveryDrone" or "ServerModule";
                Line(noSockets ? count == 0 : (count > 0 || worn), $"{name} sockets checked: {count}{(worn ? " (worn on the Hat joint: none by design)" : "")}");
                // materials: every renderer on palette materials with the SLA shader, vertex colours present
                var rends = root.GetComponentsInChildren<MeshRenderer>(true);
                var mats = rends.SelectMany(r => r.sharedMaterials).Distinct().ToArray();
                bool matsOk = mats.Length > 0 && mats.All(m => m != null && m.shader != null && m.shader.name == "SLA/Stylized" && AssetDatabase.GetAssetPath(m).StartsWith(PropImport.Materials));
                Line(matsOk, $"{name} materials {string.Join(", ", mats.Select(m => m ? m.name + "(" + (m.shader ? m.shader.name : "-") + ")" : "null"))}");
                var meshes = root.GetComponentsInChildren<MeshFilter>(true).Select(m => m.sharedMesh).Where(m => m != null).ToArray();
                int tris = meshes.Sum(m => (int)(m.GetIndexCount(0) / 3 + Enumerable.Range(1, m.subMeshCount - 1).Sum(i => m.GetIndexCount(i) / 3)));
                Line(meshes.All(m => m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color)), $"{name} vertex AO present on {meshes.Length} meshes, {tris} tris");
                var cols = root.GetComponentsInChildren<Collider>(true);
                // The runtime builds the ladder's climb trigger. The drone, portraits, remote avatars and worn hats have no solid collisions.
                bool noCols = name is "Dog" or "Crew" or "DockLadder" or "DeliveryDrone" || worn;
                Line((noCols ? cols.Length == 0 : cols.Length > 0) && !root.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("COL_") && t.GetComponent<Renderer>()),
                    $"{name} colliders {(noCols ? "(none by design) " : "")}{string.Join(", ", cols.Select(c => c.name + ":" + c.GetType().Name))}");
                var bounds = rends.Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
                sb.AppendLine($"INFO {name} bounds size {V(bounds.size)} centre {V(bounds.center)}");
                if (worn)   // in hat space: centred on the joint, its crown just above it, its hem down the dome
                {
                    var lb = root.InverseTransformPoint(bounds.center); var lmin = root.InverseTransformPoint(bounds.min); var lmax = root.InverseTransformPoint(bounds.max);
                    Line(Mathf.Abs(lb.x) < 0.03f && Mathf.Abs(lb.z) < 0.12f && lmax.y > 0f && lmax.y < 0.08f && lmin.y < -0.05f && bounds.size.x < 0.7f,
                        $"{name} sits on the Hat joint: centre {V(lb)}, top {lmax.y:0.000}, hem {lmin.y:0.000}, width {bounds.size.x:0.000}");
                }
                Object.DestroyImmediate(go);
            }
            // the model contract: every socket the game looks up (layout.json "models") must exist on a forged model
            var layout = File.ReadAllText(ProjectSetup.Res + "/layout.json");
            int m0 = layout.IndexOf("\"models\"");
            if (m0 >= 0)
            {
                int k0 = layout.IndexOf('{', m0), d = 0, k1 = k0;
                for (; k1 < layout.Length; k1++) { if (layout[k1] == '{') d++; else if (layout[k1] == '}' && --d == 0) break; }
                var block = layout.Substring(k0 + 1, k1 - k0 - 1);
                foreach (System.Text.RegularExpressions.Match mm in System.Text.RegularExpressions.Regex.Matches(block, @"""(\w+)""\s*:\s*\{\s*""sockets""\s*:\s*\[([^\]]*)\]"))
                {
                    string model = mm.Groups[1].Value;
                    var want = System.Text.RegularExpressions.Regex.Matches(mm.Groups[2].Value, @"""(\w+)""").Cast<System.Text.RegularExpressions.Match>().Select(x => x.Groups[1].Value).ToArray();
                    var go = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropImport.Models}/{model}.fbx");
                    if (go == null) { sb.AppendLine($"INFO {model} not forged yet (greybox stands in)"); continue; }
                    var names = new HashSet<string>(go.GetComponentsInChildren<Transform>(true).Select(t => t.name));
                    var missing = want.Where(w => !names.Contains("Socket_" + w)).ToArray();
                    Line(missing.Length == 0, $"{model} has the sockets the game uses ({string.Join(", ", want)})" + (missing.Length > 0 ? " MISSING " + string.Join(", ", missing) : ""));
                }
            }
            CharacterImport.Check(sb, Line);
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/props-check.txt", sb.ToString());
            Debug.Log("[SLA] props check\n" + sb);
            if (Application.isBatchMode) EditorApplication.Exit(allOk ? 0 : 1);
        }

        static string V(Vector3 v) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:0.000}, {1:0.000}, {2:0.000})", v.x, v.y, v.z);
    }
}
