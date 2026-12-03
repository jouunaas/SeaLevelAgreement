using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SLA.Game;
using UnityEngine;

namespace SLA.Creator
{
    // (2026-12-03, Docs/CREATOR_PORT.md slice 5) The founder's looks, on the face step's founder (build/game/founder.castmesh):
    //   MATERIALS  each FND_ material's colour, gloss, metal and grime: the profile's materials.json (overrides of the
    //              forge's); Post writes Assets/SLA/Art/Characters/Founder.materials.json (the forge's + yours).
    //              FND_Skin and FND_Polo are tinted per player by the wardrobe: their colour here shows only where
    //              nothing tints them.
    //   PAINT      a colour layer over the materials, on the forge's second UV set ("Paint"): a 3D brush (it paints
    //              across UV seams: every texel whose place on the body is inside the brush), erase, pick, mirror, undo.
    //              The profile's paint/paint.png; Post installs Founder.paint.png and SLA/Stylized lays it on (_PaintMap).
    //   SHAPE      sculpting the rest mesh: grab, inflate, deflate, smooth, restore, mirror, undo. The profile's shape.json
    //              (offsets keyed by the rest place, Blender axes); Post moves the game's mesh and every face shape by them.
    // Paint and Shape work on the founder at rest (the bind pose, no face); new topology belongs in Blender (the source FBX).
    public sealed partial class CreatorMode
    {
        const int MatTab = 5, PaintTab = 6, ShapeTab = 7;

        // ================================================================ the founder at rest (Paint, Shape)
        readonly List<(Transform t, Vector3 p, Quaternion r)> _fRest = new List<(Transform, Vector3, Quaternion)>();
        SkinnedMeshRenderer _fSmr; Mesh _fMesh; MeshCollider _fCol; int[] _fTris; Vector3[] _fBase; Vector3[] _fNrm;
        bool _fColDirty = true;
        bool FounderRestTab => _tab == PaintTab || _tab == ShapeTab;
        bool FounderEditable => _fMesh != null && _fRest.Count > 0;
        float LookBrushRadius => _tab == PaintTab && _pTool != 2 ? _pSize : _tab == ShapeTab ? _sSize : 0f;

        /// <summary>The castmesh founder just built: its rest transforms and its mesh (before FounderActor poses it).</summary>
        void FounderCapture(GameObject go)
        {
            _fRest.Clear(); _fSmr = null; _fMesh = null; _fCol = null; _fTris = null; _fBase = null; _fNrm = null; _fColDirty = true;
            _sUid = null; _pTri = null;
            if (!go) return;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) _fRest.Add((t, t.localPosition, t.localRotation));
            foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))   // (the body: the mesh with the most points)
                if (s.sharedMesh && (!_fSmr || s.sharedMesh.vertexCount > _fSmr.sharedMesh.vertexCount)) _fSmr = s;
            if (!_fSmr) return;
            _fMesh = _fSmr.sharedMesh; _fTris = _fMesh.triangles; _fBase = _fMesh.vertices; _fNrm = _fMesh.normals;
        }

        void FounderToRest()
        {
            foreach (var (t, p, r) in _fRest) if (t) { t.localPosition = p; t.localRotation = r; }
            if (_fSmr && _fMesh) for (int i = 0; i < _fMesh.blendShapeCount; i++) _fSmr.SetBlendShapeWeight(i, 0f);
        }

        bool FounderRay(Ray r, out Vector3 rest, out Vector3 world, out Vector3 normal)
        {
            rest = world = normal = Vector3.zero;
            if (!FounderEditable) return false;
            if (!_fCol) { _fCol = _fSmr.gameObject.AddComponent<MeshCollider>(); _fColDirty = true; }
            if (_fColDirty) { _fCol.sharedMesh = null; _fCol.sharedMesh = _fMesh; _fColDirty = false; Physics.SyncTransforms(); }
            if (!Physics.Raycast(r, out var h, 100f, ~(1 << OverlayLayer)) || h.collider != _fCol) return false;
            world = h.point; normal = h.normal; rest = _fSmr.transform.InverseTransformPoint(h.point);
            return true;
        }

        /// <summary>The profile's looks onto a founder model just loaded (any tab shows them).</summary>
        void LookApplyOnLoad()
        {
            MatLoad(); MatApply();
            PaintLoad(); PaintBind();
            ShapeLoad(); ShapeWrite(true);
        }

        void LookUpdate(bool overUi, bool ctrl, bool alt)
        {
            if (_faceActor == null) return;
            foreach (var d in _mkDots) if (d && d.activeSelf) d.SetActive(false);
            if (_tab == MatTab) { FounderStill(_faceActor); _faceActor.FaceOverride = null; _faceActor.Expression = Expr.Deadpan; _faceActor.Tick(Time.deltaTime, false); return; }
            FounderToRest(); _faceActor.PushLook();   // (no Tick at rest: the head's contact shadow still needs its place)
            if (!FounderEditable) { _hover = false; return; }
            _hover = !overUi && _view == 0 && FounderRay(_cam.ScreenPointToRay(Input.mousePosition), out _lookRest, out _hitWorld, out _hitNormal);
            if (_tab == PaintTab) PaintUpdate(overUi, alt); else ShapeUpdate(overUi, alt);
        }
        Vector3 _lookRest;

        // ================================================================ MATERIALS

        sealed class MatDef { public Color c; public float metal, smooth, grime; public MatDef Copy() => new MatDef { c = c, metal = metal, smooth = smooth, grime = grime }; }
        readonly Dictionary<string, MatDef> _matBase = new Dictionary<string, MatDef>(), _matOv = new Dictionary<string, MatDef>();
        readonly List<string> _matNames = new List<string>();
        int _matSel; bool _matDirty;
        static readonly HashSet<string> Tinted = new HashSet<string> { "FND_Skin", "FND_Polo" };
        string MatFile => _dir == null ? null : Path.Combine(_dir, "materials.json");

        static Dictionary<string, MatDef> MatRead(string path)
        {
            var r = new Dictionary<string, MatDef>();
            if (path == null || !File.Exists(path)) return r;
            if (!(Json.Parse(File.ReadAllText(path)) is Dictionary<string, object> j)) return r;
            foreach (var kv in j)
            {
                if (!(kv.Value is Dictionary<string, object>)) continue;
                var c = kv.Value.Has("color") ? kv.Value.Arr("color").Floats() : new[] { 1f, 1f, 1f };
                r[kv.Key] = new MatDef { c = new Color(c[0], c[1], c[2]), metal = kv.Value.F("metallic"), smooth = kv.Value.F("smoothness", 0.4f), grime = kv.Value.F("grime") };
            }
            return r;
        }

        void MatLoad()
        {
            _matBase.Clear(); _matOv.Clear(); _matNames.Clear();
            if (_root == null) return;
            foreach (var kv in MatRead(Path.Combine(_root, "Assets", "SLA", "Art", "Characters", "Founder.materials.json"))) _matBase[kv.Key] = kv.Value;
            try { foreach (var kv in MatRead(MatFile)) if (_matBase.ContainsKey(kv.Key)) _matOv[kv.Key] = kv.Value; }
            catch (Exception e) { _status = "materials.json unreadable: " + e.Message; }
            _matNames.AddRange(_matBase.Keys); _matNames.Sort(StringComparer.Ordinal);
            _matDirty = false; _matSel = Mathf.Clamp(_matSel, 0, Mathf.Max(0, _matNames.Count - 1));
        }

        MatDef MatOf(string n) => _matOv.TryGetValue(n, out var o) ? o : _matBase.TryGetValue(n, out var b) ? b : null;

        static string MatKey(Material m)
        {
            string n = m.name; if (n.StartsWith("Creator ", StringComparison.Ordinal)) n = n.Substring(8);
            int k = n.IndexOf(' '); if (k > 0) n = n.Substring(0, k); k = n.IndexOf('.'); if (k > 0) n = n.Substring(0, k);
            return n;
        }

        IEnumerable<Material> FounderMaterials()
        {
            if (!_faceGo) yield break;
            foreach (var r in _faceGo.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (m) yield return m;
        }

        void MatApply()
        {
            foreach (var m in FounderMaterials())
            {
                var d = MatOf(MatKey(m)); if (d == null) continue;
                m.SetColor("_BaseColor", d.c);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", d.smooth);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", d.metal);
                if (m.HasProperty("_Grime")) m.SetFloat("_Grime", d.grime);
            }
        }

        bool MatSave()
        {
            if (MatFile == null) return false;
            try
            {
                var ci = CultureInfo.InvariantCulture; var parts = new List<string>();
                foreach (var n in _matNames)
                    if (_matOv.TryGetValue(n, out var d))
                        parts.Add(string.Format(ci, "  \"{0}\": {{\"color\": [{1:0.###}, {2:0.###}, {3:0.###}], \"metallic\": {4:0.###}, \"smoothness\": {5:0.###}, \"grime\": {6:0.###}}}", n, d.c.r, d.c.g, d.c.b, d.metal, d.smooth, d.grime));
                if (parts.Count == 0) { if (File.Exists(MatFile)) File.Delete(MatFile); }
                else File.WriteAllText(MatFile, "{\n" + string.Join(",\n", parts) + "\n}\n", new UTF8Encoding(false));
                _matDirty = false; _status = "Saved " + parts.Count + " material override(s) (materials.json). Post to game puts them in the game.";
                return true;
            }
            catch (Exception e) { _status = "MATERIALS SAVE FAILED: " + e.Message; return false; }
        }

        void MatGui()
        {
            GUILayout.Space(6);
            if (_matNames.Count == 0) { GUILayout.Label("No founder materials found (Assets/SLA/Art/Characters/Founder.materials.json).", _sWarn); return; }
            GUILayout.Label("Materials (the forge's colours; yours override them)", _sHead);
            var shown = new string[_matNames.Count]; for (int i = 0; i < shown.Length; i++) shown[i] = _matNames[i].Replace("FND_", "") + (_matOv.ContainsKey(_matNames[i]) ? " *" : "");
            _matSel = GUILayout.SelectionGrid(Mathf.Clamp(_matSel, 0, shown.Length - 1), shown, 3, _sBtn);
            string n = _matNames[_matSel]; var cur = MatOf(n);
            if (Tinted.Contains(n)) GUILayout.Label(n == "FND_Skin" ? "Each player's skin colour comes from their wardrobe palette and replaces this colour in play; the gloss and grime here still count."
                                                                     : "Each player's polo colour comes from their wardrobe palette and replaces this colour in play; the gloss and grime here still count.", _sWarn);
            ColourBox(cur.c);
            float r = Slider("Red", cur.c.r, 0f, 1f, "0.00"), g = Slider("Green", cur.c.g, 0f, 1f, "0.00"), b = Slider("Blue", cur.c.b, 0f, 1f, "0.00");
            float sm = Slider("Gloss", cur.smooth, 0f, 1f, "0.00"), me = Slider("Metal", cur.metal, 0f, 1f, "0.00"), gr = Slider("Grime", cur.grime, 0f, 1f, "0.00");
            if (Mathf.Abs(r - cur.c.r) + Mathf.Abs(g - cur.c.g) + Mathf.Abs(b - cur.c.b) + Mathf.Abs(sm - cur.smooth) + Mathf.Abs(me - cur.metal) + Mathf.Abs(gr - cur.grime) > 1e-4f)
            {
                _matOv[n] = new MatDef { c = new Color(r, g, b), smooth = sm, metal = me, grime = gr }; _matDirty = true; MatApply();
            }
            GUILayout.Label("Colours are as you see them (sRGB). Grime: darkens the creases and folds.", _sSmall);
            GUILayout.BeginHorizontal();
            GUI.enabled = _matOv.ContainsKey(n);
            if (GUILayout.Button("Drop this override", _sBtn)) { _matOv.Remove(n); _matDirty = true; MatApply(); }
            GUI.enabled = true;
            if (GUILayout.Button("Back to saved", _sBtn)) { MatLoad(); MatApply(); }
            if (GUILayout.Button("Save (Ctrl+S)", _matDirty ? _sSave : _sBtn)) MatSave();
            GUILayout.EndHorizontal();
        }

        // ================================================================ PAINT

        const int PaintSize = 1024;
        Texture2D _ptex; Color32[] _ppx; bool[] _pMask; bool _pDirty, _pTexDirty, _pStroke;
        Vector2[] _fUv2; int[] _pTri; Vector3[] _pTc; float[] _pTr;
        Color _pCol = new Color(0.75f, 0.25f, 0.2f); float _pSize = 0.02f, _pStrength = 0.7f, _pHard = 0.5f; int _pTool; bool _pMirror; Vector3 _pLast; bool _pHasLast;
        readonly List<Color32[]> _pUndo = new List<Color32[]>(), _pRedo = new List<Color32[]>();
        string PaintFile => _dir == null ? null : Path.Combine(_dir, "paint", "paint.png");
        bool PaintOk => FounderEditable && _fUv2 != null && _fUv2.Length == _fBase.Length;
        static readonly Color[] Swatches =
        {
            new Color(0.05f, 0.05f, 0.05f), new Color(0.95f, 0.95f, 0.93f), new Color(0.75f, 0.25f, 0.2f), new Color(0.95f, 0.55f, 0.2f), new Color(0.95f, 0.85f, 0.3f),
            new Color(0.35f, 0.65f, 0.35f), new Color(0.2f, 0.4f, 0.75f), new Color(0.45f, 0.3f, 0.2f), new Color(0.58f, 0.86f, 0.72f), new Color(0.85f, 0.55f, 0.55f),
        };

        void PaintIndex()
        {
            _fUv2 = null; _pTri = null;
            if (!FounderEditable) return;
            var l = new List<Vector2>(); _fMesh.GetUVs(1, l);
            if (l.Count != _fBase.Length) return;
            _fUv2 = l.ToArray();
            int nt = _fTris.Length / 3; _pTri = _fTris; _pTc = new Vector3[nt]; _pTr = new float[nt];
            _pMask = new bool[PaintSize * PaintSize];
            for (int t = 0; t < nt; t++)
            {
                Vector3 a = _fBase[_fTris[t * 3]], b = _fBase[_fTris[t * 3 + 1]], c = _fBase[_fTris[t * 3 + 2]];
                var m = (a + b + c) / 3f; _pTc[t] = m; _pTr[t] = Mathf.Sqrt(Mathf.Max((a - m).sqrMagnitude, Mathf.Max((b - m).sqrMagnitude, (c - m).sqrMagnitude)));
                Raster(t, (x, y, w, P) => _pMask[y * PaintSize + x] = true, 0.0f);
            }
        }

        /// <summary>Each texel of a triangle's paint UVs (texel centres, a little dilated): its weights and its place at rest.</summary>
        void Raster(int t, Action<int, int, Vector3, Vector3> each, float grow)
        {
            int i0 = _pTri[t * 3], i1 = _pTri[t * 3 + 1], i2 = _pTri[t * 3 + 2];
            Vector2 a = _fUv2[i0] * PaintSize, b = _fUv2[i1] * PaintSize, c = _fUv2[i2] * PaintSize;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - 1)), x1 = Mathf.Min(PaintSize - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + 1));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - 1)), y1 = Mathf.Min(PaintSize - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y)) + 1));
            float den = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
            if (Mathf.Abs(den) < 1e-9f) return;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float w0 = ((b.y - c.y) * (px - c.x) + (c.x - b.x) * (py - c.y)) / den, w1 = ((c.y - a.y) * (px - c.x) + (a.x - c.x) * (py - c.y)) / den, w2 = 1 - w0 - w1;
                    if (w0 < -grow || w1 < -grow || w2 < -grow) continue;
                    var P = _fBase[i0] * w0 + _fBase[i1] * w1 + _fBase[i2] * w2;
                    each(x, y, new Vector3(w0, w1, w2), P);
                }
        }

        void PaintLoad()
        {
            PaintIndex();
            _pUndo.Clear(); _pRedo.Clear(); _pDirty = false;
            if (!PaintOk) return;
            if (!_ptex) _ptex = new Texture2D(PaintSize, PaintSize, TextureFormat.RGBA32, false, false) { wrapMode = TextureWrapMode.Clamp, name = "Creator paint" };
            _ppx = new Color32[PaintSize * PaintSize];
            try
            {
                if (PaintFile != null && File.Exists(PaintFile))
                {
                    var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                    if (t.LoadImage(File.ReadAllBytes(PaintFile)) && t.width == PaintSize && t.height == PaintSize) _ppx = t.GetPixels32();
                    else _status = "paint.png is not " + PaintSize + " square: a clean layer instead.";
                    Destroy(t);
                }
            }
            catch (Exception e) { _status = "paint.png unreadable: " + e.Message; }
            _ptex.SetPixels32(_ppx); _ptex.Apply(false); _pTexDirty = false;
        }

        void PaintBind()
        {
            bool on = PaintOk && _ptex;
            foreach (var m in FounderMaterials())
            {
                if (!m.HasProperty("_PaintMap")) continue;
                m.SetTexture("_PaintMap", on ? _ptex : null); m.SetFloat("_Paint", on ? 1f : 0f);
            }
        }

        void PaintDab(Vector3 hit, bool erase)
        {
            float R = _pSize, R2 = R * R; var col = (Color32)new Color(_pCol.r, _pCol.g, _pCol.b, 1f);
            int nt = _pTc.Length;
            for (int t = 0; t < nt; t++)
            {
                float lim = R + _pTr[t]; if ((_pTc[t] - hit).sqrMagnitude > lim * lim) continue;
                Raster(t, (x, y, w, P) =>
                {
                    float d2 = (P - hit).sqrMagnitude; if (d2 > R2) return;
                    float d = Mathf.Sqrt(d2) / R, f = d <= _pHard ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (d - _pHard) / Mathf.Max(1e-4f, 1f - _pHard));
                    f *= _pStrength; int k = y * PaintSize + x; var c = _ppx[k];
                    if (erase) { c.a = (byte)Mathf.RoundToInt(c.a * (1f - f)); if (c.a == 0) c = default; }   // (no colour left under nothing: see the shader)
                    else
                    {
                        float a0 = c.a / 255f, a1 = a0 + (1 - a0) * f;
                        // the colour mixes toward the brush's by its share of the new coverage
                        float s = a1 > 1e-4f ? f / a1 : 1f;
                        c.r = (byte)Mathf.RoundToInt(Mathf.Lerp(a0 > 0 ? c.r : col.r, col.r, s)); c.g = (byte)Mathf.RoundToInt(Mathf.Lerp(a0 > 0 ? c.g : col.g, col.g, s));
                        c.b = (byte)Mathf.RoundToInt(Mathf.Lerp(a0 > 0 ? c.b : col.b, col.b, s)); c.a = (byte)Mathf.RoundToInt(a1 * 255f);
                    }
                    _ppx[k] = c;
                }, 0.08f);
            }
            _pTexDirty = true; _pDirty = true;
        }

        void PaintUpdate(bool overUi, bool alt)
        {
            if (!PaintOk) return;
            bool down = Input.GetMouseButton(0) && !overUi && !alt && _view == 0;
            if (down && _hover)
            {
                if (_pTool == 2)
                {
                    if (Input.GetMouseButtonDown(0)) PaintPick(_lookRest);
                }
                else
                {
                    if (!_pStroke) { _pUndo.Add((Color32[])_ppx.Clone()); if (_pUndo.Count > 12) _pUndo.RemoveAt(0); _pRedo.Clear(); _pStroke = true; _pHasLast = false; }
                    if (!_pHasLast || (_lookRest - _pLast).magnitude > _pSize * 0.3f)
                    {
                        PaintDab(_lookRest, _pTool == 1);
                        if (_pMirror) PaintDab(new Vector3(-_lookRest.x, _lookRest.y, _lookRest.z), _pTool == 1);
                        _pLast = _lookRest; _pHasLast = true;
                    }
                }
            }
            if (!Input.GetMouseButton(0)) _pStroke = false;
            if (_pTexDirty) { _ptex.SetPixels32(_ppx); _ptex.Apply(false); _pTexDirty = false; }
        }

        void PaintPick(Vector3 hit)
        {
            // the nearest painted texel to the click, else the material colour under it
            int best = -1; float bd = 1e9f;
            for (int t = 0; t < _pTc.Length; t++)
            {
                float lim = 0.01f + _pTr[t]; if ((_pTc[t] - hit).sqrMagnitude > lim * lim) continue;
                Raster(t, (x, y, w, P) => { float d = (P - hit).sqrMagnitude; int k = y * PaintSize + x; if (_ppx[k].a > 128 && d < bd) { bd = d; best = k; } }, 0f);
            }
            if (best >= 0 && bd < 0.0001f) { var c = _ppx[best]; _pCol = new Color(c.r / 255f, c.g / 255f, c.b / 255f); _status = "Picked the paint's colour."; }
            else _status = "No paint under the brush to pick (pick from the swatches or the sliders).";
            _pTool = 0;
        }

        void PaintUndoRedo(bool undo)
        {
            var from = undo ? _pUndo : _pRedo; var to = undo ? _pRedo : _pUndo;
            if (from.Count == 0) return;
            to.Add(_ppx); _ppx = from[from.Count - 1]; from.RemoveAt(from.Count - 1);
            _pTexDirty = true; _pDirty = true; _ptex.SetPixels32(_ppx); _ptex.Apply(false); _pTexDirty = false;
        }

        bool PaintSave()
        {
            if (!PaintOk || PaintFile == null) return false;
            try
            {
                // the layer spread two texels into the empty gutters round each island (no seams where the texture filters)
                var o = (Color32[])_ppx.Clone();
                for (int k = 0; k < o.Length; k++) if (o[k].a == 0) o[k] = default;   // (no colour under nothing: the shader divides by alpha)
                for (int it = 0; it < 2; it++)
                {
                    var src = (Color32[])o.Clone();
                    for (int y = 0; y < PaintSize; y++)
                        for (int x = 0; x < PaintSize; x++)
                        {
                            int k = y * PaintSize + x; if (_pMask[k] || src[k].a > 0) continue;
                            for (int q = 0; q < 4; q++)
                            {
                                int nx = x + (q == 0 ? 1 : q == 1 ? -1 : 0), ny = y + (q == 2 ? 1 : q == 3 ? -1 : 0);
                                if (nx < 0 || ny < 0 || nx >= PaintSize || ny >= PaintSize) continue;
                                var c = src[ny * PaintSize + nx]; if (c.a > 0) { o[k] = c; break; }
                            }
                        }
                }
                bool any = false; foreach (var c in _ppx) if (c.a > 0) { any = true; break; }
                if (!any) { if (File.Exists(PaintFile)) File.Delete(PaintFile); _status = "Nothing painted: no paint layer (paint.png removed)."; }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(PaintFile));
                    var t = new Texture2D(PaintSize, PaintSize, TextureFormat.RGBA32, false, false); t.SetPixels32(o); t.Apply(false);
                    File.WriteAllBytes(PaintFile, t.EncodeToPNG()); Destroy(t);
                    _status = "Saved the paint layer (paint/paint.png). Post to game puts it in the game.";
                }
                _pDirty = false; return true;
            }
            catch (Exception e) { _status = "PAINT SAVE FAILED: " + e.Message; return false; }
        }

        void PaintGui()
        {
            GUILayout.Space(6);
            if (!FounderEditable) { LookNeedsBuild(); return; }
            if (!PaintOk) { GUILayout.Label("This founder has no paint UVs (the forge makes them since slice 5): Build face again (Face tab > Face build > Build face).", _sWarn); return; }
            GUILayout.Label("Paint on the founder (at rest). Left mouse paints; Alt + left orbits as everywhere.", _sSmall);
            _pTool = GUILayout.Toolbar(_pTool, new[] { "Paint", "Erase", "Pick" }, _sBtn, GUILayout.Height(26));
            ColourBox(_pCol);
            GUILayout.BeginHorizontal();
            foreach (var sw in Swatches)
            {
                var r = GUILayoutUtility.GetRect(30, 20, GUILayout.Width(30), GUILayout.Height(20));
                var prev = GUI.color; GUI.color = sw; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = prev;
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) _pCol = sw;
            }
            GUILayout.EndHorizontal();
            _pCol = new Color(Slider("Red", _pCol.r, 0f, 1f, "0.00"), Slider("Green", _pCol.g, 0f, 1f, "0.00"), Slider("Blue", _pCol.b, 0f, 1f, "0.00"));
            _pSize = Slider("Size m", _pSize, 0.003f, 0.12f, "0.000"); _pStrength = Slider("Strength", _pStrength, 0.02f, 1f, "0.00"); _pHard = Slider("Hardness", _pHard, 0f, 0.95f, "0.00");
            _pMirror = GUILayout.Toggle(_pMirror, " Mirror (left and right)");
            GUILayout.BeginHorizontal();
            GUI.enabled = _pUndo.Count > 0; if (GUILayout.Button("Undo (Ctrl+Z)", _sBtn)) PaintUndoRedo(true);
            GUI.enabled = _pRedo.Count > 0; if (GUILayout.Button("Redo (Ctrl+Y)", _sBtn)) PaintUndoRedo(false);
            GUI.enabled = true;
            if (GUILayout.Button("Clear all", _sBtn)) { _pUndo.Add(_ppx); _ppx = new Color32[PaintSize * PaintSize]; _pRedo.Clear(); _pDirty = true; _ptex.SetPixels32(_ppx); _ptex.Apply(false); }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Back to saved", _sBtn)) { PaintLoad(); PaintBind(); }
            if (GUILayout.Button("Save paint (Ctrl+S)", _pDirty ? _sSave : _sBtn, GUILayout.Height(30))) PaintSave();
            GUILayout.EndHorizontal();
            GUILayout.Label("The brush is a ball: it paints whatever of the body is inside it, across the texture's seams. Paint lies over the material colours (and over each player's skin and polo colour) at " + PaintSize + " x " + PaintSize + ".", _sSmall);
        }

        static void ColourBox(Color c)
        {
            var r = GUILayoutUtility.GetRect(10, 22, GUILayout.Height(22), GUILayout.ExpandWidth(true));
            var prev = GUI.color; GUI.color = new Color(c.r, c.g, c.b, 1f); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = prev;
        }

        void LookNeedsBuild()
        {
            GUILayout.Label("This tab works on your face build of the founder (its mesh at rest). Build it once: Face tab > Face build > Build face (about 10 s).", _sWarn);
            GUI.enabled = !Busy && _root != null;
            if (GUILayout.Button("Build face now", _sBtn, GUILayout.Height(30))) FaceBuild();
            GUI.enabled = true;
        }

        // ================================================================ SHAPE

        int[] _sUid; List<int>[] _sMembers; Vector3[] _sBaseU, _sOff, _sNrmU; int[][] _sNbr;
        float _sSize = 0.04f, _sStrength = 0.5f; int _sTool; bool _sMirror = true, _sDirty, _sStroke, _sMeshDirty;
        readonly List<Vector3[]> _sUndo = new List<Vector3[]>(), _sRedo = new List<Vector3[]>();
        List<(int u, float w1, float w2)> _sGrab; Vector3 _sGrabStart; Plane _sGrabPlane; Vector3[] _sGrabOff;
        static readonly string[] ShapeTools = { "Grab", "Inflate", "Deflate", "Smooth", "Restore" };
        string ShapeFile => _dir == null ? null : Path.Combine(_dir, "shape.json");

        void ShapeIndex()
        {
            _sUid = null;
            if (!FounderEditable) return;
            int n = _fBase.Length; _sUid = new int[n];
            var map = new Dictionary<Vector3, int>(); var bases = new List<Vector3>(); var mem = new List<List<int>>();
            for (int i = 0; i < n; i++)
            {
                if (!map.TryGetValue(_fBase[i], out int u)) { u = bases.Count; map[_fBase[i]] = u; bases.Add(_fBase[i]); mem.Add(new List<int>()); }
                _sUid[i] = u; mem[u].Add(i);
            }
            int nu = bases.Count; _sBaseU = bases.ToArray(); _sMembers = mem.ToArray(); _sOff = new Vector3[nu]; _sNrmU = new Vector3[nu];
            var nb = new HashSet<int>[nu]; for (int u = 0; u < nu; u++) nb[u] = new HashSet<int>();
            for (int t = 0; t < _fTris.Length; t += 3)
                for (int e = 0; e < 3; e++) { int a = _sUid[_fTris[t + e]], b = _sUid[_fTris[t + (e + 1) % 3]]; if (a != b) { nb[a].Add(b); nb[b].Add(a); } }
            _sNbr = new int[nu][]; for (int u = 0; u < nu; u++) { _sNbr[u] = new int[nb[u].Count]; nb[u].CopyTo(_sNbr[u]); }
            for (int i = 0; i < n; i++) _sNrmU[_sUid[i]] += _fNrm != null && i < _fNrm.Length ? _fNrm[i] : Vector3.up;
            for (int u = 0; u < nu; u++) _sNrmU[u] = _sNrmU[u].normalized;
            // (mirror works by place, not by partner point: the owner's Tripo mesh is not symmetric point for point)
        }

        static (long, long, long) BKey(Vector3 blender) => ((long)Math.Round((double)blender.x * 1e4), (long)Math.Round((double)blender.y * 1e4), (long)Math.Round((double)blender.z * 1e4));

        void ShapeLoad()
        {
            ShapeIndex();
            _sUndo.Clear(); _sRedo.Clear(); _sDirty = false;
            if (_sUid == null || ShapeFile == null || !File.Exists(ShapeFile)) return;
            try
            {
                var keys = new Dictionary<(long, long, long), int>();
                for (int u = 0; u < _sBaseU.Length; u++) keys[BKey(CastModelFile.ToBlender(_sBaseU[u]))] = u;
                int hit = 0, all = 0;
                foreach (var o in Json.Parse(File.ReadAllText(ShapeFile)).Arr("points"))
                {
                    var p = ((List<object>)o).Floats(); if (p.Length != 6) continue; all++;
                    if (!keys.TryGetValue(BKey(new Vector3(p[0], p[1], p[2])), out int u)) continue;
                    _sOff[u] = CastModelFile.ToUnity(p[3], p[4], p[5]); hit++;
                }
                if (hit < all) _status = string.Format(CultureInfo.InvariantCulture, "shape.json: {0} of {1} sculpted points found on this founder (a new topology? sculpt the rest again).", hit, all);
            }
            catch (Exception e) { _status = "shape.json unreadable: " + e.Message; }
        }

        void ShapeWrite(bool collider)
        {
            if (_sUid == null) return;
            var v = new Vector3[_fBase.Length];
            for (int i = 0; i < v.Length; i++) v[i] = _fBase[i] + _sOff[_sUid[i]];
            _fMesh.vertices = v;
            // smooth normals per point (all members of a seam alike: the founder is smooth-shaded throughout)
            var nu = new Vector3[_sBaseU.Length];
            for (int t = 0; t < _fTris.Length; t += 3)
            {
                Vector3 a = v[_fTris[t]], b = v[_fTris[t + 1]], c = v[_fTris[t + 2]]; var fn = Vector3.Cross(b - a, c - a);
                nu[_sUid[_fTris[t]]] += fn; nu[_sUid[_fTris[t + 1]]] += fn; nu[_sUid[_fTris[t + 2]]] += fn;
            }
            bool any = false; foreach (var o in _sOff) if (o.sqrMagnitude > 0) { any = true; break; }
            if (any)
            {
                var nn = new Vector3[v.Length];
                for (int i = 0; i < v.Length; i++) { var m = nu[_sUid[i]]; nn[i] = m.sqrMagnitude > 1e-20f ? m.normalized : (_fNrm != null ? _fNrm[i] : Vector3.up); }
                _fMesh.normals = nn;
            }
            else if (_fNrm != null) _fMesh.normals = _fNrm;
            _fMesh.RecalculateBounds();
            if (collider) _fColDirty = true;
            _sMeshDirty = false;
        }

        float ShapeFall(float d) { float x = Mathf.Clamp01(d / _sSize); return (1 - x * x) * (1 - x * x); }

        List<(int u, float w)> ShapeAround(Vector3 hit)
        {
            var r = new List<(int, float)>(); float R2 = _sSize * _sSize;
            for (int u = 0; u < _sBaseU.Length; u++) { var p = _sBaseU[u] + _sOff[u]; float d2 = (p - hit).sqrMagnitude; if (d2 < R2) r.Add((u, ShapeFall(Mathf.Sqrt(d2)))); }
            return r;
        }

        void ShapeUpdate(bool overUi, bool alt)
        {
            if (_sUid == null) return;
            bool down = Input.GetMouseButton(0) && !overUi && !alt && _view == 0;
            if (Input.GetMouseButtonDown(0) && down && _hover)
            {
                _sUndo.Add((Vector3[])_sOff.Clone()); if (_sUndo.Count > 20) _sUndo.RemoveAt(0); _sRedo.Clear(); _sStroke = true;
                if (_sTool == 0)
                {
                    ShapeGrabStart(_lookRest); _sGrabStart = _hitWorld;
                    _sGrabPlane = new Plane(-_cam.transform.forward, _hitWorld);
                }
            }
            if (_sStroke && Input.GetMouseButton(0))
            {
                var root = _faceGo.transform;
                if (_sTool == 0 && _sGrab != null)
                {
                    var ray = _cam.ScreenPointToRay(Input.mousePosition);
                    if (_sGrabPlane.Raycast(ray, out float e))
                    {
                        ShapeGrabMove(root.InverseTransformVector(ray.GetPoint(e) - _sGrabStart));
                        _sMeshDirty = true;
                    }
                }
                else if (_sTool > 0 && _hover)
                {
                    ShapeBrush(_lookRest, _sStrength * Time.deltaTime);
                    _sMeshDirty = true;
                }
                if (_sMeshDirty) { ShapeWrite(false); _sDirty = true; }
            }
            if (_sStroke && !Input.GetMouseButton(0)) { _sStroke = false; _sGrab = null; _fColDirty = true; }
        }

        /// <summary>Grab: the points round the place (and round its mirror), each with its share of either.</summary>
        void ShapeGrabStart(Vector3 at)
        {
            _sGrabOff = (Vector3[])_sOff.Clone();
            var acc = new Dictionary<int, (float w1, float w2)>();
            foreach (var (u, w) in ShapeAround(at)) acc[u] = (w, 0f);
            if (_sMirror) foreach (var (u, w) in ShapeAround(new Vector3(-at.x, at.y, at.z))) acc[u] = acc.TryGetValue(u, out var a) ? (a.w1, w) : (0f, w);
            _sGrab = new List<(int, float, float)>(); foreach (var kv in acc) _sGrab.Add((kv.Key, kv.Value.w1, kv.Value.w2));
        }

        /// <summary>The grabbed points moved by d (the model's axes), the mirror side by d mirrored. A point both sides
        /// reach (the middle of the body) moves by the two blended, never by their sum.</summary>
        void ShapeGrabMove(Vector3 d)
        {
            if (_sGrab == null) return;
            var dm = new Vector3(-d.x, d.y, d.z);
            foreach (var (u, w1, w2) in _sGrab)
            {
                float s = w1 + w2, k = s > 1e-6f ? Mathf.Max(w1, w2) / s : 0f;
                _sOff[u] = _sGrabOff[u] + (d * w1 + dm * w2) * k;
            }
        }

        /// <summary>One step of the brush tools (inflate, deflate, smooth, restore) at a place at rest, and its mirror.</summary>
        void ShapeBrush(Vector3 at, float k)
        {
            for (int side = 0; side < (_sMirror ? 2 : 1); side++)
                foreach (var (u, w) in ShapeAround(side == 0 ? at : new Vector3(-at.x, at.y, at.z)))
                {
                    var p = _sBaseU[u] + _sOff[u];
                    if (_sTool == 1 || _sTool == 2) _sOff[u] += _sNrmU[u] * ((_sTool == 1 ? 1f : -1f) * 0.02f * k * w);
                    else if (_sTool == 3)
                    {
                        var nb = _sNbr[u]; if (nb.Length == 0) continue;
                        var avg = Vector3.zero; foreach (var q in nb) avg += _sBaseU[q] + _sOff[q]; avg /= nb.Length;
                        _sOff[u] += (avg - p) * Mathf.Clamp01(6f * k * w);
                    }
                    else _sOff[u] *= 1f - Mathf.Clamp01(5f * k * w);
                }
        }

        void ShapeUndoRedo(bool undo)
        {
            var from = undo ? _sUndo : _sRedo; var to = undo ? _sRedo : _sUndo;
            if (from.Count == 0 || _sOff == null) return;
            to.Add(_sOff); _sOff = from[from.Count - 1]; from.RemoveAt(from.Count - 1);
            ShapeWrite(true); _sDirty = true;
        }

        bool ShapeSave()
        {
            if (_sUid == null || ShapeFile == null) return false;
            try
            {
                var ci = CultureInfo.InvariantCulture; var pts = new List<string>();
                for (int u = 0; u < _sOff.Length; u++)
                {
                    if (_sOff[u].sqrMagnitude < 1e-12f) continue;
                    var b = CastModelFile.ToBlender(_sBaseU[u]); var d = CastModelFile.ToBlender(_sOff[u]);
                    pts.Add(string.Format(ci, "[{0:R}, {1:R}, {2:R}, {3:0.#######}, {4:0.#######}, {5:0.#######}]", b.x, b.y, b.z, d.x, d.y, d.z));
                }
                if (pts.Count == 0) { if (File.Exists(ShapeFile)) File.Delete(ShapeFile); _status = "No sculpting: shape.json removed (the game's mesh as the forge made it)."; }
                else
                {
                    File.WriteAllText(ShapeFile, "{\n \"version\": 1,\n \"note\": \"The Creator's Shape tab: [rest x, y, z, offset x, y, z] per moved point, Blender axes, metres; the graft moves the founder's mesh and every face shape by them.\",\n \"points\": [\n  "
                                                 + string.Join(",\n  ", pts) + "\n ]\n}\n", new UTF8Encoding(false));
                    _status = "Saved " + pts.Count + " sculpted points (shape.json). Post to game puts the shape in the game.";
                }
                _sDirty = false; return true;
            }
            catch (Exception e) { _status = "SHAPE SAVE FAILED: " + e.Message; return false; }
        }

        void ShapeGui()
        {
            GUILayout.Space(6);
            if (!FounderEditable) { LookNeedsBuild(); return; }
            GUILayout.Label("Sculpt the founder (at rest). Left mouse sculpts; Alt + left orbits.", _sSmall);
            _sTool = GUILayout.Toolbar(_sTool, ShapeTools, _sBtn, GUILayout.Height(26));
            GUILayout.Label(_sTool == 0 ? "Grab: drag the surface under the brush (in the screen's plane)." : _sTool == 1 ? "Inflate: push out along the surface." : _sTool == 2 ? "Deflate: pull in." :
                            _sTool == 3 ? "Smooth: even out bumps." : "Restore: back toward the forge's shape.", _sSmall);
            _sSize = Slider("Size m", _sSize, 0.005f, 0.25f, "0.000"); _sStrength = Slider("Strength", _sStrength, 0.05f, 2f, "0.00");
            _sMirror = GUILayout.Toggle(_sMirror, " Mirror (left and right)");
            int moved = 0; float most = 0; if (_sOff != null) foreach (var o in _sOff) if (o.sqrMagnitude > 1e-12f) { moved++; most = Mathf.Max(most, o.magnitude); }
            GUILayout.Label(string.Format(CultureInfo.InvariantCulture, "{0} points moved, the most {1:0.0} mm.", moved, most * 1000f), _sSmall);
            GUILayout.BeginHorizontal();
            GUI.enabled = _sUndo.Count > 0; if (GUILayout.Button("Undo (Ctrl+Z)", _sBtn)) ShapeUndoRedo(true);
            GUI.enabled = _sRedo.Count > 0; if (GUILayout.Button("Redo (Ctrl+Y)", _sBtn)) ShapeUndoRedo(false);
            GUI.enabled = true;
            if (GUILayout.Button("Restore all", _sBtn)) { _sUndo.Add(_sOff); _sOff = new Vector3[_sOff.Length]; _sRedo.Clear(); ShapeWrite(true); _sDirty = true; }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Back to saved", _sBtn)) { ShapeLoad(); ShapeWrite(true); }
            if (GUILayout.Button("Save shape (Ctrl+S)", _sDirty ? _sSave : _sBtn, GUILayout.Height(30))) ShapeSave();
            GUILayout.EndHorizontal();
            GUILayout.Label("The shape moves the skin, clothes and gear; the bones and weights stay (keep changes moderate near the joints). The face's shapes move with it. New topology (more or fewer faces): edit Founder_Character.fbx in Blender, then run the steps again; sculpting that no longer matches is reported.", _sSmall);
        }
    }
}
