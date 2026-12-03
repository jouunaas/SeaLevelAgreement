using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace SLA.Creator
{
    /// <summary>
    /// The Character Creator's model file (`.castmesh`, written by CharacterWork/Creator/py/castmesh.py), loaded at runtime
    /// so the Creator shows a profile's step result without an install or a player build. Ported from MokkiWeekend
    /// Assets/Characters/Cast/Runtime/CastModelFile.cs (2026-12-03): the reader and the builder unchanged; the materials
    /// are SLA's (Stylized clay by material name) instead of the sauna cast's templates.
    /// Bones are built at their rest heads with identity rotations; FounderActor poses in model space, so their roll does
    /// not matter.
    /// </summary>
    public static class CastModelFile
    {
        public sealed class MeshData
        {
            public string name; public Vector3[] pos, nrm; public List<(string name, Vector2[] uv)> uvs = new List<(string, Vector2[])>();
            public ushort[] bi; public float[] bw; public List<(string mat, int[] tris)> subs = new List<(string, int[])>();
            public List<(string name, Vector3[] dp, Vector3[] dn)> keys = new List<(string, Vector3[], Vector3[])>();
        }
        public sealed class Data
        {
            public string id; public string[] boneName; public int[] boneParent; public float[][] boneHead;   // (Blender armature space)
            public List<MeshData> meshes = new List<MeshData>();
            public List<(string name, List<(string slot, string path)> maps)> mats = new List<(string, List<(string, string)>)>();
            public string dir;
        }

        /// <summary>Blender armature axes (Z up, -Y front) to Unity's (Y up, +Z front): (x, y, z) -> (-x, z, -y).</summary>
        public static Vector3 ToUnity(float x, float y, float z) => new Vector3(-x, z, -y);
        /// <summary>The inverse: a Unity model-space point in Blender armature axes (the space tune/*.json files use).</summary>
        public static Vector3 ToBlender(Vector3 u) => new Vector3(-u.x, -u.z, u.y);

        public static Data Read(string path)
        {
            var d = new Data { dir = Path.GetDirectoryName(path) };
            using (var r = new BinaryReader(File.OpenRead(path)))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "CMSH") throw new InvalidDataException("not a .castmesh: " + path);
                uint ver = r.ReadUInt32(); if (ver != 1) throw new InvalidDataException(".castmesh version " + ver);
                d.id = Str(r);
                int nb = (int)r.ReadUInt32(); d.boneName = new string[nb]; d.boneParent = new int[nb]; d.boneHead = new float[nb][];
                for (int i = 0; i < nb; i++) { d.boneName[i] = Str(r); d.boneParent[i] = r.ReadInt32(); d.boneHead[i] = new[] { r.ReadSingle(), r.ReadSingle(), r.ReadSingle() }; }
                int nm = (int)r.ReadUInt32();
                for (int m = 0; m < nm; m++)
                {
                    var md = new MeshData { name = Str(r) }; int n = (int)r.ReadUInt32();
                    md.pos = V3(r, n); md.nrm = V3(r, n);
                    int nuv = (int)r.ReadUInt32();
                    for (int u = 0; u < nuv; u++) { string un = Str(r); var f = Floats(r, n * 2); var uv = new Vector2[n]; for (int i = 0; i < n; i++) uv[i] = new Vector2(f[i * 2], f[i * 2 + 1]); md.uvs.Add((un, uv)); }
                    int ni = (int)r.ReadUInt32(); md.bi = new ushort[n * ni]; var raw = r.ReadBytes(n * ni * 2); Buffer.BlockCopy(raw, 0, md.bi, 0, raw.Length); md.bw = Floats(r, n * ni);
                    if (ni != 4) throw new InvalidDataException("expected 4 influences, got " + ni);
                    int ns = (int)r.ReadUInt32();
                    for (int s = 0; s < ns; s++) { string mt = Str(r); int nt = (int)r.ReadUInt32(); var tb = r.ReadBytes(nt * 12); var t = new int[nt * 3]; Buffer.BlockCopy(tb, 0, t, 0, tb.Length); md.subs.Add((mt, t)); }
                    int nk = (int)r.ReadUInt32();
                    for (int k = 0; k < nk; k++) { string kn = Str(r); md.keys.Add((kn, V3(r, n), V3(r, n))); }
                    d.meshes.Add(md);
                }
                int nmat = (int)r.ReadUInt32();
                for (int i = 0; i < nmat; i++)
                {
                    string mn = Str(r); int nmap = (int)r.ReadUInt32(); var maps = new List<(string, string)>();
                    for (int k = 0; k < nmap; k++) maps.Add((Str(r), Str(r)));
                    d.mats.Add((mn, maps));
                }
            }
            return d;
        }

        static string Str(BinaryReader r) { int n = r.ReadUInt16(); return Encoding.UTF8.GetString(r.ReadBytes(n)); }
        static float[] Floats(BinaryReader r, int n) { var b = r.ReadBytes(n * 4); var f = new float[n]; Buffer.BlockCopy(b, 0, f, 0, b.Length); return f; }
        static Vector3[] V3(BinaryReader r, int n)
        {
            var f = Floats(r, n * 3); var v = new Vector3[n];
            for (int i = 0; i < n; i++) v[i] = ToUnity(f[i * 3], f[i * 3 + 1], f[i * 3 + 2]);
            return v;
        }

        /// <summary>Builds the model under a new (inactive) GameObject: the bones at their rest heads, one SkinnedMeshRenderer per
        /// mesh. `materialFor(name)` gives each material (null: SLA clay).</summary>
        public static GameObject Build(Data d, Func<string, Material> materialFor)
        {
            var root = new GameObject(d.id); root.SetActive(false);
            int nb = d.boneName.Length; var bones = new Transform[nb]; var world = new Vector3[nb];
            for (int i = 0; i < nb; i++) { world[i] = ToUnity(d.boneHead[i][0], d.boneHead[i][1], d.boneHead[i][2]); bones[i] = new GameObject(d.boneName[i]).transform; }
            for (int i = 0; i < nb; i++)
            {
                var p = d.boneParent[i] >= 0 ? bones[d.boneParent[i]] : root.transform;
                bones[i].SetParent(p, false); bones[i].localPosition = world[i] - (d.boneParent[i] >= 0 ? world[d.boneParent[i]] : Vector3.zero);
                bones[i].localRotation = Quaternion.identity; bones[i].localScale = Vector3.one;
            }
            var bind = new Matrix4x4[nb]; for (int i = 0; i < nb; i++) bind[i] = Matrix4x4.Translate(-world[i]);
            Transform rootBone = nb > 0 ? bones[Math.Max(0, Array.IndexOf(d.boneName, "Root"))] : root.transform;
            var matCache = new Dictionary<string, Material>();
            foreach (var md in d.meshes)
            {
                int n = md.pos.Length;
                var mesh = new Mesh { name = md.name, indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.vertices = md.pos; mesh.normals = md.nrm;
                // UV sets in order; "__col_rg" + "__col_ba" are the vertex colour (the founder's baked AO), carried as two layers
                int ch = 0; Vector2[] crg = null, cba = null;
                foreach (var (un, uv) in md.uvs) { if (un == "__col_rg") crg = uv; else if (un == "__col_ba") cba = uv; else if (ch < 4) mesh.SetUVs(ch++, uv); }
                if (crg != null && cba != null) { var cols = new Color[n]; for (int i = 0; i < n; i++) cols[i] = new Color(crg[i].x, crg[i].y, cba[i].x, cba[i].y); mesh.colors = cols; }
                var bw = new BoneWeight[n];
                for (int i = 0; i < n; i++)
                {
                    int o = i * 4;
                    bw[i] = new BoneWeight { boneIndex0 = md.bi[o], weight0 = md.bw[o], boneIndex1 = md.bi[o + 1], weight1 = md.bw[o + 1], boneIndex2 = md.bi[o + 2], weight2 = md.bw[o + 2], boneIndex3 = md.bi[o + 3], weight3 = md.bw[o + 3] };
                }
                mesh.boneWeights = bw; mesh.bindposes = bind;
                mesh.subMeshCount = md.subs.Count; var mats = new Material[md.subs.Count];
                for (int s = 0; s < md.subs.Count; s++)
                {
                    var t = md.subs[s].tris; var tf = new int[t.Length];
                    for (int k = 0; k < t.Length; k += 3) { tf[k] = t[k]; tf[k + 1] = t[k + 2]; tf[k + 2] = t[k + 1]; }   // (the axis map is a mirror: the winding flips)
                    mesh.SetTriangles(tf, s, false);
                    string key = md.name + "|" + md.subs[s].mat;
                    if (!matCache.TryGetValue(key, out var mat)) { mat = (materialFor ?? Clay)(key); matCache[key] = mat; }
                    mats[s] = mat;
                }
                foreach (var (kn, dp, dn) in md.keys) mesh.AddBlendShapeFrame(kn, 100f, dp, dn, null);
                mesh.RecalculateBounds(); if (md.uvs.Count > 0) mesh.RecalculateTangents();
                var go = new GameObject(md.name); go.transform.SetParent(root.transform, false);
                var smr = go.AddComponent<SkinnedMeshRenderer>(); smr.sharedMesh = mesh; smr.bones = bones; smr.rootBone = rootBone; smr.sharedMaterials = mats;
                smr.updateWhenOffscreen = true;
            }
            return root;
        }

        /// <summary>SLA clay for "mesh|material": the skin the founder's green, the gear (rigid pieces) a dark grey.</summary>
        public static Material Clay(string key)
        {
            bool skin = key.StartsWith("Skin|", StringComparison.Ordinal);
            var m = new Material(World.Pal.Shader) { name = "Creator " + key };
            m.SetColor("_BaseColor", skin ? new Color(0.47f, 0.70f, 0.60f) : new Color(0.22f, 0.23f, 0.26f));
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", skin ? 0.35f : 0.25f);
            // (Stylized reads baked AO from the vertex colour: these meshes have none, and the Weights tab's heat map writes one)
            if (m.HasProperty("_AO")) m.SetFloat("_AO", 0f);
            if (m.HasProperty("_Grime")) m.SetFloat("_Grime", 0f);
            if (m.HasProperty("_Marks")) m.SetFloat("_Marks", 0f);
            return m;
        }
    }
}
