using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Collections;
using UnityEngine;

namespace SLA.Creator
{
    // The WEIGHTS tab, ported 2026-12-03 from MokkiWeekend SaunaDemo.WorkshopWeights.cs (the owner there: "if i can somehow fast
    // change weight paints and review them with the animations"). Pick a joint (the list, or Alt + click the model): the
    // body shows that joint's weight as a heat map (violet/blue = little, green = half, red = all). The brush adds weight
    // to the joint, takes it away, smooths it, blends every joint under it, spreads it from a point, or gives the generated
    // weights back; the other joints of a vertex make room, so the weights always sum to one. Paint in any of the game's
    // poses: the skin follows at once.
    //
    // Saved (CharacterWork/Profiles/bodies/<name>/tune/weights.json) is the DIFFERENCE to the pipeline's own weights, per point
    // in rest space (Blender armature axes): CharacterWork/Cast/src/weights_layer.py lays it over the generated weights in
    // the Rig step, so the edit survives a rebuild and still receives later fixes to the generated weights. The donor's
    // file format and rules unchanged: at most four joints a vertex; Root, Jaw, eyes, lids and grips locked (here also every
    // joint that does not deform: the Rig step lists them in body_library.json).
    public sealed partial class CreatorMode
    {
        const int WtK = 4;
        static readonly string[] WtLockedPrefix = { "Root", "Jaw", "Eye.", "Lid.", "Grip." };   // as weights_layer.LOCKED
        static readonly string[] WtTools = { "Add", "Take away", "Smooth", "Restore", "Blend", "Spread" };
        static readonly string[] WtEasyTools = { "Claim", "Blend", "Restore", "Spread" }, WtModes = { "Easy", "All tools" };
        static readonly int[] WtEasyMap = { 0, 4, 3, 5 };
        const int WtSpreadTool = 5;
        static readonly string[] WtFalls = { "Smooth", "Sphere", "Linear", "Sharp", "Constant" };

        sealed class WtPart
        {
            public Part part; public string name; public Mesh mesh; public int nV, nP;
            public int[] pointOf, firstVert, start; public Vector3[] rest; public int[][] nb;
            public Dictionary<(int, int, int), int> byKey;
            public string[] bone; public bool[] boneLocked; public Dictionary<string, int> boneIdx;
            public int[] bj, gj; public float[] bw, gw;      // nP * WtK: joint index (-1 unused) and weight; g = as generated
            public bool[] touched, changed;
            public byte[] origPer; public BoneWeight1[] origW; public Color32[] colors; public bool meshDirty, colDirty;
            public bool Find(Vector3 p, out int pt)
            {
                if (byKey.TryGetValue(WtKey(p), out pt)) return true;
                pt = -1; float best = 1e-8f;   // (0.1 mm, as weights_layer `exact`)
                for (int i = 0; i < nP; i++) { float d = (rest[i] - p).sqrMagnitude; if (d < best) { best = d; pt = i; } }
                return pt >= 0;
            }
        }
        sealed class WtSnap { public int[][] bj; public float[][] bw; public bool[][] touched, changed; }
        [Serializable] sealed class WtFilePart { public string name; public int n; public float[] p; public int[] c; public int[] j; public float[] d; }
        [Serializable] sealed class WtFile { public int version = 1; public string character, built, saved, player; public string[] joints; public WtFilePart[] parts; }

        readonly List<WtPart> wtParts = new List<WtPart>();
        readonly List<string> wtJoints = new List<string>();
        readonly List<WtSnap> wtUndo = new List<WtSnap>(), wtRedo = new List<WtSnap>();
        readonly Dictionary<SkinnedMeshRenderer, Material[]> wtOrigMats = new Dictionary<SkinnedMeshRenderer, Material[]>();
        readonly int[] wtB = new int[24]; readonly float[] wtV = new float[24];
        string wtJointName = ""; int wtTool = 4, wtMode, wtFall; float wtSize = .03f, wtStrength = .4f;
        bool wtMirror = true, wtHeat = true, wtDirty, wtOk, wtCanSave, wtShown, wtInMesh, wtStroking, wtHasLast, wtConnected; Vector3 wtLastC;
        string wtWarn = "", wtHoverInfo = "", wtShownJoint;
        Material wtMat; Vector2 wtJointScroll;
        // spread: press on a spot, the wheel sets the reach while the button is held
        bool wtSpreading, wtSpreadTake; Vector3 wtSpreadC; float wtSpreadR; WtSnap wtSpreadSnap; WtPart wtSpreadPart; int wtSpreadPoint;

        bool WtDirty => wtDirty;
        bool WtStroking => wtStroking || wtSpreading;
        bool WtSpreadWheel => wtSpreading;
        float WtBrushRadius => _tab == 1 && wtOk && !_moving ? (wtSpreading ? wtSpreadR : wtSize) : 0f;
        bool WtInverseNow => wtTool <= 1 && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) || (wtSpreading && wtSpreadTake);
        int WtToolNow => wtTool <= 1 && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) ? 1 - wtTool : wtTool;
        string WtPath => _dir != null ? Path.Combine(_dir, "tune", "weights.json") : null;

        bool WtIsLocked(string n)
        {
            foreach (var p in WtLockedPrefix) if (n == p || n.StartsWith(p, StringComparison.Ordinal)) return true;
            return _deform.Count > 0 && !_deform.Contains(n);
        }
        static string WtMirrorName(string n) => n.EndsWith(".L", StringComparison.Ordinal) ? n.Substring(0, n.Length - 2) + ".R" : n.EndsWith(".R", StringComparison.Ordinal) ? n.Substring(0, n.Length - 2) + ".L" : n;
        static (int, int, int) WtKey(Vector3 r) => (Mathf.RoundToInt(r.x * 2e5f), Mathf.RoundToInt(r.y * 2e5f), Mathf.RoundToInt(r.z * 2e5f));
        static string WtSha1(byte[] b) { using (var h = System.Security.Cryptography.SHA1.Create()) { var d = h.ComputeHash(b); var sb = new StringBuilder(40); foreach (var x in d) sb.Append(x.ToString("x2")); return sb.ToString(); } }

        // ================================================================ build / release

        void WtRelease()
        {
            WtShow(false);
            foreach (var w in wtParts)
            {
                if (!w.mesh) continue;
                var per = new NativeArray<byte>(w.origPer, Allocator.Temp); var all = new NativeArray<BoneWeight1>(w.origW, Allocator.Temp);
                w.mesh.SetBoneWeights(per, all); per.Dispose(); all.Dispose();
                w.mesh.colors32 = null;
            }
            wtParts.Clear(); wtJoints.Clear(); wtUndo.Clear(); wtRedo.Clear(); wtDirty = false; wtOk = false; wtStroking = false; wtSpreading = false; wtShownJoint = null; wtHoverInfo = "";
        }

        void WtBuild()
        {
            WtRelease();
            wtWarn = ""; wtCanSave = _dir != null && _kind == "body"; wtInMesh = false;
            if (_parts.Count == 0) return;
            if (!wtMat) { var sh = Shader.Find("SLA/CreatorWeights"); if (!sh) wtWarn = "This player build has no heat-map shader (rebuild the player): the weights show in clay."; else wtMat = new Material(sh); }
            if (!_modelFile.EndsWith("body.castmesh", StringComparison.Ordinal)) { wtWarn = "Not rigged yet: run the Rig step (Body tab), then paint."; return; }
            var jointSet = new HashSet<string>();
            foreach (var p in _parts)
            {
                var mesh = p.mesh; var perN = mesh.GetBonesPerVertex(); var allN = mesh.GetAllBoneWeights();
                if (perN.Length == 0 || perN.Length != mesh.vertexCount) continue;
                var w = new WtPart { part = p, name = p.smr.name, mesh = mesh, nV = mesh.vertexCount, origPer = perN.ToArray(), origW = allN.ToArray() };
                var bones = p.smr.bones; w.bone = new string[bones.Length]; w.boneLocked = new bool[bones.Length]; w.boneIdx = new Dictionary<string, int>();
                for (int i = 0; i < bones.Length; i++) { w.bone[i] = bones[i] ? bones[i].name : "?" + i; w.boneLocked[i] = WtIsLocked(w.bone[i]); w.boneIdx[w.bone[i]] = i; }
                // weld: a vertex split along UV seams is one point for the weights
                w.byKey = new Dictionary<(int, int, int), int>(); w.pointOf = new int[w.nV]; var rest = new List<Vector3>(); var first = new List<int>();
                for (int v = 0; v < w.nV; v++)
                {
                    var r = p.rest[v]; var key = WtKey(r);
                    if (!w.byKey.TryGetValue(key, out int id)) { id = rest.Count; w.byKey[key] = id; rest.Add(r); first.Add(v); }
                    w.pointOf[v] = id;
                }
                w.nP = rest.Count; w.rest = rest.ToArray(); w.firstVert = first.ToArray();
                var nbs = new List<int>[w.nP]; var tri = p.tris;
                for (int t = 0; t + 2 < tri.Length; t += 3)
                    for (int e = 0; e < 3; e++)
                    {
                        int a = w.pointOf[tri[t + e]], b = w.pointOf[tri[t + (e + 1) % 3]]; if (a == b) continue;
                        (nbs[a] ??= new List<int>(6)).Add(b); (nbs[b] ??= new List<int>(6)).Add(a);
                    }
                w.nb = new int[w.nP][];
                for (int i = 0; i < w.nP; i++) { if (nbs[i] == null) { w.nb[i] = Array.Empty<int>(); continue; } nbs[i].Sort(); int m = 0; for (int k = 0; k < nbs[i].Count; k++) if (k == 0 || nbs[i][k] != nbs[i][k - 1]) nbs[i][m++] = nbs[i][k]; w.nb[i] = nbs[i].GetRange(0, m).ToArray(); }
                w.start = new int[w.nV + 1]; for (int v = 0; v < w.nV; v++) w.start[v + 1] = w.start[v] + w.origPer[v];
                w.bj = new int[w.nP * WtK]; w.bw = new float[w.nP * WtK]; w.touched = new bool[w.nP]; w.changed = new bool[w.nP];
                for (int i = 0; i < w.nP; i++)
                {
                    int v = w.firstVert[i], c = Mathf.Min(WtK, w.origPer[v]); float s = 0;
                    for (int k = 0; k < WtK; k++)
                    {
                        if (k < c && w.origW[w.start[v] + k].weight > 0) { var o = w.origW[w.start[v] + k]; w.bj[i * WtK + k] = o.boneIndex; w.bw[i * WtK + k] = o.weight; s += o.weight; }
                        else { w.bj[i * WtK + k] = -1; w.bw[i * WtK + k] = 0; }
                    }
                    if (s > 1e-6f && Mathf.Abs(s - 1) > 1e-5f) for (int k = 0; k < WtK; k++) w.bw[i * WtK + k] /= s;
                }
                w.gj = (int[])w.bj.Clone(); w.gw = (float[])w.bw.Clone(); w.colors = new Color32[w.nV];
                for (int i = 0; i < w.bone.Length; i++) if (!w.boneLocked[i]) jointSet.Add(w.bone[i]);
                wtParts.Add(w);
            }
            if (wtParts.Count == 0) { wtWarn = "No skinned parts to weight."; return; }
            // the joints in the rig's own order (the trunk from the hips up, then the arms, the legs)
            if (wtParts[0].bone != null) foreach (var n in wtParts[0].bone) if (jointSet.Contains(n) && !wtJoints.Contains(n)) wtJoints.Add(n);
            foreach (var n in jointSet) if (!wtJoints.Contains(n)) wtJoints.Add(n);
            if (!wtJoints.Contains(wtJointName)) wtJointName = wtJoints.Contains("UpperArm.L") ? "UpperArm.L" : wtJoints.Count > 0 ? wtJoints[0] : "";
            WtLoadLayer();
            wtOk = true;
            foreach (var w in wtParts) if (w.meshDirty) WtApplyMesh(w);
        }

        /// <summary>The saved layer. If this model was rigged WITH it (the library's weightsLayer is the file's hash) the generated
        /// weights are what the mesh has minus the layer; otherwise the layer is laid on here, so you see the last save either way.</summary>
        void WtLoadLayer()
        {
            string f = WtPath; if (f == null || !File.Exists(f)) return;
            try
            {
                var bytes = File.ReadAllBytes(f); string hash = WtSha1(bytes);
                wtInMesh = string.Equals(hash, _libWeightsLayer ?? "", StringComparison.OrdinalIgnoreCase);
                var file = JsonUtility.FromJson<WtFile>(Encoding.UTF8.GetString(bytes));
                if (file == null || file.parts == null || file.joints == null) { wtWarn = "tune/weights.json could not be read. Saving is off so it is not overwritten."; wtCanSave = false; return; }
                int lost = 0, total = 0, noBone = 0;
                foreach (var fp in file.parts)
                {
                    var w = wtParts.Find(x => x.name == fp.name);
                    if (w == null) { lost += fp.n; total += fp.n; continue; }
                    int o = 0;
                    for (int i = 0; i < fp.n; i++)
                    {
                        int c = fp.c[i]; total++;
                        if (!w.Find(new Vector3(fp.p[i * 3], fp.p[i * 3 + 1], fp.p[i * 3 + 2]), out int pt)) { lost++; o += c; continue; }
                        w.touched[pt] = true;
                        if (c == 0) continue;
                        float sign = wtInMesh ? -1f : 1f; int[] J = wtInMesh ? w.gj : w.bj; float[] W = wtInMesh ? w.gw : w.bw;
                        int n = WtRead(J, W, pt, wtB, wtV);
                        for (int k = 0; k < c; k++)
                        {
                            string jn = file.joints[fp.j[o + k]];
                            if (!w.boneIdx.TryGetValue(jn, out int b) || w.boneLocked[b]) { noBone++; continue; }
                            int at = -1; for (int q = 0; q < n; q++) if (wtB[q] == b) at = q;
                            if (at < 0) { at = n; wtB[n] = b; wtV[n] = 0; n++; }
                            wtV[at] = Mathf.Clamp01(wtV[at] + sign * fp.d[o + k]);
                        }
                        o += c;
                        WtWrite(w, J, W, pt, wtB, wtV, n, -1);
                        if (!wtInMesh) { w.changed[pt] = true; w.meshDirty = true; }
                    }
                }
                if (lost > 0)
                {
                    wtCanSave = false;
                    wtWarn = $"{lost} of {total} saved weight points are not on this mesh (the body was imported again since). Run Rig: it carries the edit over to the new mesh. Saving is off so nothing is lost.";
                }
                _status = wtInMesh ? $"Weights: this rig carries your saved edit ({total} points, saved {file.saved})." : $"Weights: your saved edit ({total} points, saved {file.saved}) is laid on here; Rig again (or Post to game) puts it into the body.";
                if (noBone > 0) _status += $" {noBone} entries name a joint this body does not have.";
            }
            catch (Exception e) { wtWarn = "tune/weights.json: " + e.Message + ". Saving is off so it is not overwritten."; wtCanSave = false; Debug.LogException(e); }
        }

        // ================================================================ a point's weights (the donor's rules)

        static int WtRead(int[] bj, float[] bw, int i, int[] B, float[] V)
        {
            int n = 0;
            for (int k = 0; k < WtK; k++) { int b = bj[i * WtK + k]; if (b >= 0 && bw[i * WtK + k] > 0) { B[n] = b; V[n] = bw[i * WtK + k]; n++; } }
            return n;
        }

        static float WtGet(int[] bj, float[] bw, int i, int b)
        {
            for (int k = 0; k < WtK; k++) if (bj[i * WtK + k] == b) return bw[i * WtK + k];
            return 0;
        }

        /// <summary>Write a point back: the locked joints keep exactly their weights, the others are scaled to fill the rest;
        /// at most WtK joints stay (the smallest free ones go first, never `keep`). No free weight left: not changed (false).</summary>
        static bool WtWrite(WtPart w, int[] bj, float[] bw, int i, int[] B, float[] V, int n, int keep)
        {
            float locked = 0; int count = 0;
            for (int k = 0; k < n; k++) { if (V[k] < 1e-5f) V[k] = 0; else count++; if (w.boneLocked[B[k]]) locked += V[k]; }
            while (count > WtK)
            {
                int m = -1; for (int k = 0; k < n; k++) if (V[k] > 0 && !w.boneLocked[B[k]] && B[k] != keep && (m < 0 || V[k] < V[m])) m = k;
                if (m < 0) break; V[m] = 0; count--;
            }
            float free = 0; for (int k = 0; k < n; k++) if (V[k] > 0 && !w.boneLocked[B[k]]) free += V[k];
            float room = Mathf.Max(0, 1 - locked);
            if (free < 1e-6f && room > 1e-4f) return false;
            float sc = free > 1e-6f ? room / free : 0; int o = 0;
            for (int pass = 0; pass < WtK; pass++)
            {
                int m = -1; float best = 0;
                for (int k = 0; k < n; k++) { float v = V[k] <= 0 ? 0 : w.boneLocked[B[k]] ? V[k] : V[k] * sc; if (v > best) { best = v; m = k; } }
                if (m < 0) break;
                bj[i * WtK + o] = B[m]; bw[i * WtK + o] = best; o++; V[m] = 0;
            }
            for (; o < WtK; o++) { bj[i * WtK + o] = -1; bw[i * WtK + o] = 0; }
            return true;
        }

        void WtApplyMesh(WtPart w)
        {
            int total = 0;
            for (int v = 0; v < w.nV; v++) { int i = w.pointOf[v]; if (!w.changed[i]) total += w.origPer[v]; else { int c = 0; for (int k = 0; k < WtK; k++) if (w.bj[i * WtK + k] >= 0 && w.bw[i * WtK + k] > 0) c++; total += Mathf.Max(1, c); } }
            var per = new NativeArray<byte>(w.nV, Allocator.Temp, NativeArrayOptions.UninitializedMemory); var all = new NativeArray<BoneWeight1>(total, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            int o = 0;
            for (int v = 0; v < w.nV; v++)
            {
                int i = w.pointOf[v];
                if (!w.changed[i]) { int c = w.origPer[v]; per[v] = (byte)c; for (int k = 0; k < c; k++) all[o++] = w.origW[w.start[v] + k]; continue; }
                int n = 0;
                for (int k = 0; k < WtK; k++) { int b = w.bj[i * WtK + k]; float x = w.bw[i * WtK + k]; if (b >= 0 && x > 0) { all[o++] = new BoneWeight1 { boneIndex = b, weight = x }; n++; } }
                if (n == 0) { all[o++] = w.origW[w.start[v]]; n = 1; }
                per[v] = (byte)n;
            }
            w.mesh.SetBoneWeights(per, all); per.Dispose(); all.Dispose();
            w.meshDirty = false;
        }

        static Color32 WtRamp(float t, bool lockedHere)
        {
            if (lockedHere) return new Color32(70, 70, 76, 255);
            if (t <= .0005f) return new Color32(34, 40, 78, 255);
            Color a, b; float u;
            if (t < .25f) { a = new Color(.58f, .20f, .78f); b = new Color(.10f, .55f, .95f); u = Mathf.Sqrt(t / .25f); }
            else if (t < .5f) { a = new Color(.10f, .55f, .95f); b = new Color(.16f, .80f, .30f); u = (t - .25f) / .25f; }
            else if (t < .75f) { a = new Color(.16f, .80f, .30f); b = new Color(.97f, .86f, .16f); u = (t - .5f) / .25f; }
            else { a = new Color(.97f, .86f, .16f); b = new Color(.92f, .12f, .10f); u = (t - .75f) / .25f; }
            return Color.Lerp(a, b, u);
        }

        void WtColors(WtPart w)
        {
            bool has = w.boneIdx.TryGetValue(wtJointName, out int b);
            for (int v = 0; v < w.nV; v++)
            {
                int i = w.pointOf[v]; float lockedW = 0;
                for (int k = 0; k < WtK; k++) { int j = w.bj[i * WtK + k]; if (j >= 0 && w.boneLocked[j]) lockedW += w.bw[i * WtK + k]; }
                w.colors[v] = WtRamp(has ? WtGet(w.bj, w.bw, i, b) : 0, lockedW > .97f);
            }
            w.mesh.colors32 = w.colors; w.colDirty = false;
        }

        /// <summary>The heat map on or off: the parts wear the weights material while it is on.</summary>
        void WtShow(bool on)
        {
            if (on && !wtMat) on = false;
            if (on == wtShown) return; wtShown = on;
            if (on)
            {
                wtOrigMats.Clear();
                foreach (var w in wtParts)
                {
                    var smr = w.part.smr; if (!smr || wtOrigMats.ContainsKey(smr)) continue;
                    wtOrigMats[smr] = smr.sharedMaterials;
                    var m = new Material[smr.sharedMaterials.Length]; for (int k = 0; k < m.Length; k++) m[k] = wtMat;
                    smr.sharedMaterials = m;
                }
                wtShownJoint = null;
            }
            else { foreach (var kv in wtOrigMats) if (kv.Key) kv.Key.sharedMaterials = kv.Value; wtOrigMats.Clear(); }
        }

        // ================================================================ brush

        void WtDab(Vector3 c)
        {
            for (int side = 0; side < (wtMirror ? 2 : 1); side++)
            {
                Vector3 cc = side == 0 ? c : new Vector3(-c.x, c.y, c.z);
                if (side == 1 && Mathf.Abs(c.x) < wtSize * .15f && WtMirrorName(wtJointName) == wtJointName) break;   // on the middle line the two dabs are one
                string jn = side == 0 ? wtJointName : WtMirrorName(wtJointName);
                foreach (var w in wtParts) WtDabPart(w, cc, jn);
            }
            wtDirty = true;
        }

        /// <summary>Joint bJ of point i set to `tgt`; the other free joints share what is left in their old proportions.</summary>
        bool WtSetJoint(WtPart w, int i, int bJ, float tgt)
        {
            int[] B = wtB; float[] V = wtV; int n = WtRead(w.bj, w.bw, i, B, V);
            float locked = 0; int kJ = -1;
            for (int k = 0; k < n; k++) { if (w.boneLocked[B[k]]) locked += V[k]; if (B[k] == bJ) kJ = k; }
            float room = Mathf.Max(0, 1 - locked); if (room < 1e-4f) return false;
            float cur = kJ >= 0 ? V[kJ] : 0; tgt = Mathf.Clamp(tgt, 0, room);
            if (Mathf.Abs(tgt - cur) < 1e-6f) return false;
            float others = room - cur;
            if (others < 1e-5f && tgt < cur)
            {   // no other free joint on this point to give the weight to: it goes to the strongest free joint of the neighbours
                int give = WtNeighbourJoint(w, i, bJ); if (give < 0 || n >= WtK) return false;
                V[kJ] = tgt; B[n] = give; V[n] = cur - tgt; n++;
            }
            else
            {
                if (others >= 1e-5f) { float sc = (room - tgt) / others; for (int k = 0; k < n; k++) if (k != kJ && !w.boneLocked[B[k]]) V[k] *= sc; }
                if (kJ < 0) { B[n] = bJ; V[n] = tgt; n++; } else V[kJ] = tgt;
            }
            if (!WtWrite(w, w.bj, w.bw, i, B, V, n, bJ)) return false;
            w.changed[i] = true; w.touched[i] = true; return true;
        }

        readonly Dictionary<int, float> wtNbSum = new Dictionary<int, float>();
        /// <summary>The free joint (not bJ, not locked) with the most weight on point i's neighbours, else bJ's nearest free
        /// parent: where a point that is bJ alone gives its weight when bJ is taken away.</summary>
        int WtNeighbourJoint(WtPart w, int i, int bJ)
        {
            int best = -1; float bw = 0; wtNbSum.Clear();
            foreach (int q in w.nb[i])
                for (int k = 0; k < WtK; k++)
                {
                    int b = w.bj[q * WtK + k]; float x = w.bw[q * WtK + k];
                    if (b < 0 || x <= 0 || b == bJ || w.boneLocked[b]) continue;
                    wtNbSum.TryGetValue(b, out float s); s += x; wtNbSum[b] = s;
                    if (s > bw) { bw = s; best = b; }
                }
            if (best >= 0) return best;
            var bones = w.part.smr.bones;
            for (var up = bJ < bones.Length && bones[bJ] ? bones[bJ].parent : null; up; up = up.parent)
                if (w.boneIdx.TryGetValue(up.name, out int pb) && !w.boneLocked[pb]) return pb;
            return -1;
        }

        readonly Dictionary<int, float> wtAvg = new Dictionary<int, float>(), wtSelf = new Dictionary<int, float>();
        readonly List<KeyValuePair<int, float>> wtSort = new List<KeyValuePair<int, float>>();
        /// <summary>BLEND: every free joint of point i moves toward the average of the point and its neighbours (amount a).</summary>
        bool WtRelax(WtPart w, int i, float a)
        {
            wtAvg.Clear(); wtSelf.Clear(); var nb = w.nb[i]; float inv = 1f / (nb.Length + 1); int[] B = wtB; float[] V = wtV; int n = 0;
            for (int k = 0; k < WtK; k++)
            {
                int b = w.bj[i * WtK + k]; float x = w.bw[i * WtK + k]; if (b < 0 || x <= 0) continue;
                if (w.boneLocked[b]) { B[n] = b; V[n] = x; n++; } else { wtSelf[b] = x; wtAvg[b] = x * inv; }
            }
            foreach (int q in nb)
                for (int k = 0; k < WtK; k++)
                {
                    int b = w.bj[q * WtK + k]; float x = w.bw[q * WtK + k]; if (b < 0 || x <= 0 || w.boneLocked[b]) continue;
                    wtAvg.TryGetValue(b, out float s0); wtAvg[b] = s0 + x * inv;
                }
            wtSort.Clear(); bool moved = false;
            foreach (var kv in wtAvg) { wtSelf.TryGetValue(kv.Key, out float me); float v = Mathf.Lerp(me, kv.Value, a); if (Mathf.Abs(v - me) > 1e-5f) moved = true; if (v > 1e-5f) wtSort.Add(new KeyValuePair<int, float>(kv.Key, v)); }
            if (!moved) return false;
            wtSort.Sort((p, q) => q.Value.CompareTo(p.Value));
            for (int k = 0; k < wtSort.Count && n < B.Length; k++) { B[n] = wtSort[k].Key; V[n] = wtSort[k].Value; n++; }
            if (!WtWrite(w, w.bj, w.bw, i, B, V, n, -1)) return false;
            w.changed[i] = true; w.touched[i] = true; return true;
        }

        void WtDabPart(WtPart w, Vector3 c, string jn)
        {
            bool has = w.boneIdx.TryGetValue(jn, out int bJ);
            if (!has && wtTool != 3 && wtTool != 4) return;
            float r2 = wtSize * wtSize; int[] B = wtB; float[] V = wtV; bool any = false;
            for (int i = 0; i < w.nP; i++)
            {
                Vector3 d = w.rest[i] - c; float d2 = d.sqrMagnitude; if (d2 >= r2) continue;
                w.touched[i] = true;
                float f = 1 - Mathf.Sqrt(d2) / wtSize; f = f * f * (3 - 2 * f);
                float a = Mathf.Clamp01(wtStrength * f * .5f);
                if (wtTool == 4) { if (WtRelax(w, i, Mathf.Clamp01(a * 1.6f))) any = true; continue; }
                if (wtTool == 3)
                {
                    int n = WtRead(w.bj, w.bw, i, B, V);
                    for (int k = 0; k < n; k++) V[k] *= 1 - a;
                    for (int k = 0; k < WtK; k++)
                    {
                        int gb = w.gj[i * WtK + k]; float gv = w.gw[i * WtK + k]; if (gb < 0 || gv <= 0) continue;
                        int at = -1; for (int q = 0; q < n; q++) if (B[q] == gb) at = q;
                        if (at < 0) { at = n; B[n] = gb; V[n] = 0; n++; }
                        V[at] += gv * a;
                    }
                    if (WtWrite(w, w.bj, w.bw, i, B, V, n, -1)) { w.changed[i] = true; any = true; }
                    continue;
                }
                float cur = WtGet(w.bj, w.bw, i, bJ), tgt; int t0 = WtToolNow;
                if (t0 == 0) tgt = cur + (1 - cur) * a;
                else if (t0 == 1) tgt = cur * (1 - a);
                else
                {
                    var nb = w.nb[i]; float s = cur; for (int k = 0; k < nb.Length; k++) s += WtGet(w.bj, w.bw, nb[k], bJ);
                    tgt = Mathf.Lerp(cur, s / (nb.Length + 1), Mathf.Clamp01(a * 2f));
                }
                if (WtSetJoint(w, i, bJ, tgt)) any = true;
            }
            if (any) { w.meshDirty = true; w.colDirty = true; }
        }

        /// <summary>Whole-part moves for the picked joint (and its mirror twin): 0 GROW its area by one ring of the mesh, 1 SHRINK
        /// it by one ring, 2 SOFTEN its border. The easy way to weight: claim a part, then soften its border a few times.</summary>
        void WtOp(int op, int rounds = 1)
        {
            if (!wtOk || wtJointName.Length == 0) return;
            WtPushUndo(); int changed = 0;
            string twin = WtMirrorName(wtJointName);
            var names = wtMirror && twin != wtJointName ? new[] { wtJointName, twin } : new[] { wtJointName };
            for (int r = 0; r < rounds; r++)
                foreach (var jn in names)
                    foreach (var w in wtParts)
                    {
                        if (!w.boneIdx.TryGetValue(jn, out int bJ)) continue;
                        var snap = new float[w.nP]; for (int i = 0; i < w.nP; i++) snap[i] = WtGet(w.bj, w.bw, i, bJ);
                        bool any = false;
                        for (int i = 0; i < w.nP; i++)
                        {
                            var nb = w.nb[i]; float me = snap[i];
                            if (op < 2)
                            {
                                float t = me; foreach (int q in nb) t = op == 0 ? Mathf.Max(t, snap[q]) : Mathf.Min(t, snap[q]);
                                if (Mathf.Abs(t - me) > 1e-4f && WtSetJoint(w, i, bJ, t)) { any = true; changed++; }
                            }
                            else
                            {
                                bool band = me > .002f && me < .998f;
                                if (!band) foreach (int q in nb) if (Mathf.Abs(snap[q] - me) > .02f) { band = true; break; }
                                if (band && WtRelax(w, i, 1f)) { any = true; changed++; }
                            }
                        }
                        if (any) { w.meshDirty = true; w.colDirty = true; }
                    }
            if (changed > 0) { wtDirty = true; _collDirty = true; }
            _status = (op == 0 ? "Grow " : op == 1 ? "Shrink " : "Soften the border of ") + wtJointName + (names.Length > 1 ? " (+ " + twin + ")" : "") + ": " + changed + " points.";
        }

        WtSnap WtTake()
        {
            var s = new WtSnap { bj = new int[wtParts.Count][], bw = new float[wtParts.Count][], touched = new bool[wtParts.Count][], changed = new bool[wtParts.Count][] };
            for (int i = 0; i < wtParts.Count; i++) { s.bj[i] = (int[])wtParts[i].bj.Clone(); s.bw[i] = (float[])wtParts[i].bw.Clone(); s.touched[i] = (bool[])wtParts[i].touched.Clone(); s.changed[i] = (bool[])wtParts[i].changed.Clone(); }
            return s;
        }

        void WtPushUndo() { wtUndo.Add(WtTake()); if (wtUndo.Count > 12) wtUndo.RemoveAt(0); wtRedo.Clear(); }

        void WtUndoRedo(bool undo)
        {
            var from = undo ? wtUndo : wtRedo; var to = undo ? wtRedo : wtUndo;
            if (from.Count == 0 || wtParts.Count == 0) return;
            to.Add(WtTake()); var s = from[from.Count - 1]; from.RemoveAt(from.Count - 1);
            for (int i = 0; i < wtParts.Count && i < s.bj.Length; i++)
            {
                var w = wtParts[i]; w.bj = s.bj[i]; w.bw = s.bw[i]; w.touched = s.touched[i];
                var ch = s.changed[i]; for (int k = 0; k < w.nP; k++) ch[k] = ch[k] || w.changed[k];   // (a point the newer state changed is written again)
                w.changed = ch; w.meshDirty = true; w.colDirty = true;
            }
            wtDirty = true; _collDirty = true;
        }

        /// <summary>Per frame: the heat map, the keys, the brush.</summary>
        void WtUpdate(bool overUi, bool alt, bool typing, bool ctrl)
        {
            WtShow(wtOk && wtHeat);
            if (!wtOk) { wtStroking = false; return; }
            if (wtShown && wtShownJoint != wtJointName) { foreach (var w in wtParts) w.colDirty = true; wtShownJoint = wtJointName; }
            if (!typing && !ctrl)
            {
                if (Input.GetKeyDown(KeyCode.W) && _view == 0) wtHeat = !wtHeat;
                if (Input.GetKeyDown(KeyCode.M)) wtMirror = !wtMirror;
                if (Input.GetKeyDown(KeyCode.LeftBracket) || Input.GetKeyDown(KeyCode.Comma)) wtSize = Mathf.Clamp(wtSize / 1.2f, .004f, .2f);
                if (Input.GetKeyDown(KeyCode.RightBracket) || Input.GetKeyDown(KeyCode.Period)) wtSize = Mathf.Clamp(wtSize * 1.2f, .004f, .2f);
                for (int k = 0; k < 6; k++) if (Input.GetKeyDown(KeyCode.Alpha1 + k)) { wtTool = k; if (wtMode == 0 && Array.IndexOf(WtEasyMap, k) < 0) wtMode = 1; }
            }
            bool can = _view == 0 && !_moving;
            if (can && _hover) WtHover(_hitRest); else wtHoverInfo = "";
            if (can && Input.GetMouseButtonDown(0) && _hover && !overUi)
            {
                if (alt) WtPickJoint(_hitRest);
                else if (wtTool == WtSpreadTool && wtJointName.Length > 0) WtSpreadBegin(ctrl);
                else if (wtJointName.Length > 0 || wtTool == 3 || wtTool == 4) { WtPushUndo(); wtStroking = true; wtHasLast = false; }
            }
            if (wtSpreading)
            {
                if (!Input.GetMouseButton(0)) { wtSpreading = false; wtSpreadSnap = null; _collDirty = true; }
                else { float sc = Input.mouseScrollDelta.y; if (Mathf.Abs(sc) > .01f) { wtSpreadR = Mathf.Clamp(wtSpreadR * Mathf.Pow(1.15f, sc), .004f, .4f); wtSize = wtSpreadR; WtSpreadApply(); } }
            }
            if (wtStroking && Input.GetMouseButton(0) && _hover)
            {
                Vector3 c = _hitRest;
                if (!wtHasLast || Vector3.Distance(c, wtLastC) > wtSize * 6f) { WtDab(c); wtLastC = c; wtHasLast = true; }
                else
                {
                    float step = Mathf.Max(wtSize * .3f, .001f); int guard = 0;
                    while (Vector3.Distance(c, wtLastC) >= step && guard++ < 32) { wtLastC = Vector3.MoveTowards(wtLastC, c, step); WtDab(wtLastC); }
                }
            }
            if (wtStroking && !Input.GetMouseButton(0)) { wtStroking = false; _collDirty = true; }   // the skin moved under the brush: new colliders
            foreach (var w in wtParts) { if (w.meshDirty) WtApplyMesh(w); if (wtShown && w.colDirty) WtColors(w); }
        }

        static float WtFall(int kind, float t)
        {
            t = Mathf.Clamp01(t);
            switch (kind)
            {
                case 1: return Mathf.Sqrt(1 - t * t);
                case 2: return 1 - t;
                case 3: return (1 - t) * (1 - t);
                case 4: return 1;
                default: return (1 - t) * (1 - t) * (1 + 2 * t);
            }
        }

        /// <summary>Distances along the mesh from a seed point (Dijkstra over the welded points' edges), up to `reach`.</summary>
        static float[] WtGeodesic(WtPart w, int seed, float reach)
        {
            var d = new float[w.nP]; for (int i = 0; i < w.nP; i++) d[i] = float.MaxValue;
            var open = new SortedSet<(float, int)>(); d[seed] = 0; open.Add((0, seed));
            while (open.Count > 0)
            {
                var (dist, i) = open.Min; open.Remove(open.Min);
                if (dist > reach) break;
                foreach (int q in w.nb[i])
                {
                    float nd = dist + (w.rest[q] - w.rest[i]).magnitude;
                    if (nd < d[q]) { if (d[q] < float.MaxValue) open.Remove((d[q], q)); d[q] = nd; open.Add((nd, q)); }
                }
            }
            return d;
        }

        void WtSpreadBegin(bool take)
        {
            WtPushUndo(); wtSpreading = true; wtSpreadTake = take; wtSpreadC = _hitRest; wtSpreadR = wtSize;
            wtSpreadSnap = WtTake(); wtSpreadPart = null; float bd = float.MaxValue;
            foreach (var w in wtParts) { int i = WtNearest(w, wtSpreadC, out float d); if (i >= 0 && d < bd) { bd = d; wtSpreadPart = w; wtSpreadPoint = i; } }
            WtSpreadApply();
        }

        /// <summary>The spread from the press: every part back to how it was at the press, then the joint (and its mirror twin at
        /// the mirrored spot) set to at least the falloff's weight (Ctrl: taken down by it).</summary>
        void WtSpreadApply()
        {
            var s = wtSpreadSnap; if (s == null) return;
            for (int k = 0; k < wtParts.Count && k < s.bj.Length; k++)
            {
                var w = wtParts[k]; Array.Copy(s.bj[k], w.bj, w.bj.Length); Array.Copy(s.bw[k], w.bw, w.bw.Length);
                Array.Copy(s.touched[k], w.touched, w.touched.Length); Array.Copy(s.changed[k], w.changed, w.changed.Length); w.meshDirty = true; w.colDirty = true;
            }
            float r = wtSpreadR, peak = wtMode == 0 ? 1f : Mathf.Clamp01(wtStrength);
            for (int side = 0; side < (wtMirror ? 2 : 1); side++)
            {
                Vector3 cc = side == 0 ? wtSpreadC : new Vector3(-wtSpreadC.x, wtSpreadC.y, wtSpreadC.z);
                string jn = side == 0 ? wtJointName : WtMirrorName(wtJointName);
                if (side == 1 && Mathf.Abs(wtSpreadC.x) < r * .15f && jn == wtJointName) break;
                foreach (var w in wtParts)
                {
                    if (!w.boneIdx.TryGetValue(jn, out int bJ) || w.boneLocked[bJ]) continue;
                    float[] geo = null;
                    if (wtConnected)
                    {
                        if (side == 0 && w != wtSpreadPart) continue;
                        float dd = 0; int seed = side == 0 ? wtSpreadPoint : WtNearest(w, cc, out dd);
                        if (seed < 0 || dd > r * r) continue; geo = WtGeodesic(w, seed, r);
                    }
                    for (int i = 0; i < w.nP; i++)
                    {
                        float d = geo != null ? geo[i] : (w.rest[i] - cc).magnitude; if (d >= r) continue;
                        float f = WtFall(wtFall, d / r) * peak, cur = WtGet(w.bj, w.bw, i, bJ);
                        float tgt = wtSpreadTake ? cur * (1f - f) : Mathf.Max(cur, f);
                        if (Mathf.Abs(tgt - cur) > 1e-5f) WtSetJoint(w, i, bJ, tgt); else w.touched[i] = true;
                    }
                }
            }
            wtDirty = true;
        }

        static int WtNearest(WtPart w, Vector3 c, out float best)
        {
            int m = -1; best = float.MaxValue;
            for (int i = 0; i < w.nP; i++) { float d = (w.rest[i] - c).sqrMagnitude; if (d < best) { best = d; m = i; } }
            return m;
        }

        void WtHover(Vector3 c)
        {
            WtPart bw = null; int bi = -1; float bd = float.MaxValue;
            foreach (var w in wtParts) { int i = WtNearest(w, c, out float d); if (i >= 0 && d < bd) { bd = d; bi = i; bw = w; } }
            if (bw == null) { wtHoverInfo = ""; return; }
            var sb = new StringBuilder(bw.name).Append(": ");
            for (int k = 0; k < WtK; k++) { int b = bw.bj[bi * WtK + k]; if (b < 0) continue; sb.Append(bw.bone[b]).Append(' ').Append(bw.bw[bi * WtK + k].ToString("0.00", CultureInfo.InvariantCulture)).Append(bw.boneLocked[b] ? " (locked)   " : "   "); }
            wtHoverInfo = sb.ToString();
        }

        void WtPickJoint(Vector3 c)
        {
            WtPart bw = null; int bi = -1; float bd = float.MaxValue;
            foreach (var w in wtParts) { int i = WtNearest(w, c, out float d); if (i >= 0 && d < bd) { bd = d; bi = i; bw = w; } }
            if (bw == null) return;
            int best = -1; float bv = 0;
            for (int k = 0; k < WtK; k++) { int b = bw.bj[bi * WtK + k]; if (b >= 0 && !bw.boneLocked[b] && bw.bw[bi * WtK + k] > bv) { bv = bw.bw[bi * WtK + k]; best = b; } }
            if (best >= 0) wtJointName = bw.bone[best];
        }

        // ================================================================ saving

        bool WtSave()
        {
            string f = WtPath;
            if (!wtOk || !wtCanSave || f == null) { _status = "Weights: saving is off. " + wtWarn; return false; }
            try
            {
                var joints = new List<string>(); var jIdx = new Dictionary<string, int>(); var parts = new List<WtFilePart>(); int points = 0, moved = 0;
                foreach (var w in wtParts)
                {
                    var P = new List<float>(); var C = new List<int>(); var J = new List<int>(); var D = new List<float>(); int n = 0;
                    for (int i = 0; i < w.nP; i++)
                    {
                        if (!w.touched[i] && !w.changed[i]) continue;
                        int c = 0;
                        int nn = WtRead(w.bj, w.bw, i, wtB, wtV);   // the union of the joints now and as generated
                        for (int k = 0; k < WtK; k++) { int gb = w.gj[i * WtK + k]; if (gb < 0) continue; bool have = false; for (int q = 0; q < nn; q++) if (wtB[q] == gb) have = true; if (!have) { wtB[nn] = gb; wtV[nn] = 0; nn++; } }
                        for (int q = 0; q < nn; q++)
                        {
                            float d = wtV[q] - WtGet(w.gj, w.gw, i, wtB[q]); if (Mathf.Abs(d) < 1e-5f || w.boneLocked[wtB[q]]) continue;
                            string jn = w.bone[wtB[q]]; if (!jIdx.TryGetValue(jn, out int ji)) { ji = joints.Count; joints.Add(jn); jIdx[jn] = ji; }
                            J.Add(ji); D.Add(d); c++;
                        }
                        P.Add(w.rest[i].x); P.Add(w.rest[i].y); P.Add(w.rest[i].z); C.Add(c); n++; if (c > 0) moved++;
                    }
                    if (n > 0) { parts.Add(new WtFilePart { name = w.name, n = n, p = P.ToArray(), c = C.ToArray(), j = J.ToArray(), d = D.ToArray() }); points += n; }
                }
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                if (File.Exists(f))
                {
                    string hist = Path.Combine(Path.GetDirectoryName(f), "history"); Directory.CreateDirectory(hist);
                    File.Copy(f, Path.Combine(hist, DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "_weights.json"), true);
                    var old = new List<string>(Directory.GetFiles(hist, "*_weights.json")); old.Sort();
                    for (int i = 0; i < old.Count - 30; i++) File.Delete(old[i]);
                }
                if (moved == 0) { if (File.Exists(f)) File.Delete(f); wtDirty = false; _status = "Weights saved: nothing differs from the generated weights (the file is removed)."; return true; }
                var file = new WtFile { character = _name, built = _libBuilt, saved = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), player = Application.version, joints = joints.ToArray(), parts = parts.ToArray() };
                File.WriteAllText(f, JsonUtility.ToJson(file, false), new UTF8Encoding(false));
                wtDirty = false;
                _status = $"Weights saved {DateTime.Now:HH:mm:ss}: {moved} points changed ({points} under the brush). Rig again (below) lays them into the body; Post to game puts them in the game.";
                return true;
            }
            catch (Exception e) { _status = "WEIGHTS SAVE FAILED: " + e.Message; Debug.LogException(e); return false; }
        }

        // ================================================================ panel

        void WtGui()
        {
            GUILayout.Space(6); GUILayout.Label("Weights", _sHead);
            if (wtWarn.Length > 0) GUILayout.Label(wtWarn, _sWarn);
            if (!wtOk) { GUILayout.Label("Nothing to weight here yet.", _sSmall); return; }
            GUILayout.Label("Joint  (Alt + click the model: the joint under the mouse)", _sSmall);
            wtJointScroll = GUILayout.BeginScrollView(wtJointScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Height(wtMode == 0 ? 150 : 220));
            int jSel = wtJoints.IndexOf(wtJointName);
            int jNew = GUILayout.SelectionGrid(jSel, wtJoints.ToArray(), 3, _sBtn);
            if (jNew != jSel && jNew >= 0) wtJointName = wtJoints[jNew];
            GUILayout.EndScrollView();
            GUILayout.Space(4);
            wtMode = GUILayout.Toolbar(wtMode, WtModes, _sBtn);
            if (wtMode == 0)
            {
                GUILayout.Label("Part: " + wtJointName, _sHead);
                GUILayout.Label("1. Alt + click the body part.  2. \"Claim\" what must move with it (it goes red).  3. \"Soften border\" a few times.  4. Pick a pose below and look. \"Blend\" where it still creases.", _sSmall);
                int et = Array.IndexOf(WtEasyMap, wtTool); if (et < 0) { et = 1; wtTool = 4; }
                int et2 = GUILayout.Toolbar(et, WtEasyTools, _sBtn); if (et2 != et) wtTool = WtEasyMap[et2];
                wtStrength = wtTool == 0 ? 1f : wtTool == 4 ? .7f : .6f;
                GUILayout.Label(wtTool == 0 ? "Claim: the skin under the brush moves wholly with " + wtJointName + "."
                    : wtTool == 4 ? "Blend: softens whatever joints meet under the brush. The cure for a crease, a step or a spike."
                    : wtTool == WtSpreadTool ? "Spread: press on a spot and HOLD; turn the wheel: " + wtJointName + "'s weight is full there and fades to the sides. Ctrl: takes it away."
                    : "Restore: gives the generated weights back.", _sSmall);
            }
            else
            {
                wtTool = GUILayout.SelectionGrid(wtTool, WtTools, 3, _sBtn);
                GUILayout.Label(wtTool == 0 ? "Add: the skin under the brush follows " + wtJointName + " more (the other joints make room). Ctrl: take away."
                    : wtTool == 1 ? "Take away: the skin follows " + wtJointName + " less (the other joints take it over). Ctrl: add."
                    : wtTool == 2 ? "Smooth: evens out " + wtJointName + "'s weight between neighbours."
                    : wtTool == 4 ? "Blend: every joint under the brush moves toward its neighbours' average."
                    : wtTool == WtSpreadTool ? "Spread: press and HOLD, turn the wheel: " + wtJointName + " at the peak there, fading to the sides (Ctrl: take away). Strength = the peak."
                    : "Restore: gives the generated weights back, all joints.", _sSmall);
                wtStrength = Slider("Strength", wtStrength, .02f, 1f, "0.00");
            }
            if (wtTool == WtSpreadTool)
            {
                GUILayout.BeginHorizontal(); GUILayout.Label("Falloff", _sSmall, GUILayout.Width(52));
                wtFall = GUILayout.SelectionGrid(wtFall, WtFalls, 5, _sBtn); GUILayout.EndHorizontal();
                wtConnected = GUILayout.Toggle(wtConnected, " Connected only (along the skin)");
            }
            wtSize = Slider("Size", wtSize * 1000f, 4f, 200f, "0 mm") / 1000f;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Grow", _sBtn, GUILayout.Width(70))) WtOp(0);
            if (GUILayout.Button("Shrink", _sBtn, GUILayout.Width(70))) WtOp(1);
            if (GUILayout.Button("Soften border", _sBtn, GUILayout.Width(120))) WtOp(2);
            if (GUILayout.Button("x4", _sBtn, GUILayout.Width(44))) WtOp(2, 4);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            wtMirror = GUILayout.Toggle(wtMirror, " Mirror (M)", GUILayout.Width(120));
            wtHeat = GUILayout.Toggle(wtHeat, " Heat map (W)");
            GUILayout.EndHorizontal();
            GUILayout.Label("Violet/blue: a little of this joint.  Green: half.  Red: all of it.  Grey: locked (Root, the jaw, the grips, joints that do not deform). 1-6: the tools, [ ]: brush size.", _sSmall);
            if (wtHoverInfo.Length > 0) GUILayout.Label(wtHoverInfo, _sSmall);
            GUILayout.Space(4);
            PoseGui();
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            GUI.enabled = wtUndo.Count > 0; if (GUILayout.Button("Undo (Ctrl+Z)", _sBtn)) WtUndoRedo(true);
            GUI.enabled = wtRedo.Count > 0; if (GUILayout.Button("Redo (Ctrl+Y)", _sBtn)) WtUndoRedo(false);
            GUI.enabled = true; GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUI.enabled = wtCanSave;
            if (GUILayout.Button(wtDirty ? "Save the weights (Ctrl+S)" : "Weights saved", wtDirty ? _sSave : _sBtn, GUILayout.Height(32))) WtSave();
            GUI.enabled = wtDirty;
            if (GUILayout.Button("Discard", _sBtn, GUILayout.Height(32), GUILayout.Width(90))) { WtBuild(); _status = "Weights: back to the last save."; }
            GUI.enabled = true; GUILayout.EndHorizontal();
            GUI.enabled = !wtDirty && !Busy && _root != null;
            if (GUILayout.Button("Rig this body again: your saved weights laid on  ›", _sBtn, GUILayout.Height(28)))
                Queue(Creator("Rig " + _name + " (your weights laid on)", "body " + _name + " rig", c => { if (c == 0) LoadModel(); }));
            GUI.enabled = true;
            GUILayout.Label("Saved weights go into this body's profile (tune/weights.json); the Rig step lays them over the automatic weights. In today's game founder (Post to game) only the body's joints carry them: Shoulder goes with Chest, the fingers with the hand, the twist helpers with their arm bone, and the head, face and gear keep the forge's weights until the face slice.", _sSmall);
        }
    }
}
