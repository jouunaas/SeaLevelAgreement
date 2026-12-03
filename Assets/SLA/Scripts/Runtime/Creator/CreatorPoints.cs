using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace SLA.Creator
{
    // The body's POINTS screen (Body tab), ported 2026-12-03 from MokkiWeekend SaunaDemo.CreatorBodyPoints.cs: the skeleton's
    // landmarks as dots on the body in its rest pose. Choose one, click the model: a joint lands in the middle of the limb
    // under the click (the middle of where the click goes in and out), a trunk joint on the middle line, a surface point
    // (the top of the head, a fingertip, a toe, an eye) where you clicked; a left-side point is mirrored to the right.
    // Saved through CharacterWork/Creator/py/sla_points.py into the profile (placed by hand: the points step and the rig
    // keep them); the rig is then stale: Rig again, and the bones are where you put them.
    public sealed partial class CreatorMode
    {
        static readonly string[] PtNames = { "pelvis", "spine", "chest", "neck", "head", "head_top", "jaw", "shoulder.L", "elbow.L", "wrist.L",
                                             "knuckles.L", "fingertip.L", "thumb_base.L", "thumb_tip.L", "hip.L", "knee.L", "ankle.L", "toe.L",
                                             "eye.L", "nose", "mouth" };
        static readonly HashSet<string> PtSurface = new HashSet<string> { "head_top", "fingertip.L", "fingertip.R", "thumb_tip.L", "thumb_tip.R", "toe.L", "toe.R", "eye.L", "eye.R", "nose", "mouth" };
        static readonly HashSet<string> PtTrunk = new HashSet<string> { "pelvis", "spine", "chest", "neck", "head", "head_top", "jaw", "nose", "mouth" };

        bool _ptOn; string _ptSel = "elbow.L";
        readonly Dictionary<string, Vector3> _pts = new Dictionary<string, Vector3>();    // (Blender armature space, as the profile)
        readonly Dictionary<string, Vector3> _ptEdit = new Dictionary<string, Vector3>();
        readonly HashSet<string> _ptPlaced = new HashSet<string>();
        readonly Dictionary<string, GameObject> _ptDots = new Dictionary<string, GameObject>();
        Material _ptMat, _ptSelMat, _ptEditMat;

        bool PtScreenOn => _tab == 0 && _ptOn;
        bool PtDirty => _ptEdit.Count > 0;

        void PtLoad()
        {
            _pts.Clear(); _ptPlaced.Clear();
            try
            {
                var p = _dir != null ? Path.Combine(_dir, "profile.json") : null; if (p == null || !File.Exists(p)) return;
                var j = Json.Parse(File.ReadAllText(p));
                if (j.Has("points"))
                    foreach (var kv in j.Obj("points"))
                    {
                        var f = kv.Value.Floats(); if (f.Length == 3) _pts[kv.Key] = new Vector3(f[0], f[1], f[2]);
                    }
                if (j.Has("points_placed")) foreach (var o in j.Arr("points_placed")) _ptPlaced.Add(o as string);
            }
            catch (Exception e) { Debug.LogException(e); _status = "The profile's points could not be read: " + e.Message; }
        }

        void PtUpdate(bool overUi)
        {
            if (_view != 0 || overUi || !Input.GetMouseButtonDown(0) || Input.GetKey(KeyCode.LeftAlt)) return;
            if (_collDirty) BakeColliders();
            if (!PtPick(_cam.ScreenPointToRay(Input.mousePosition), _ptSel, out var b)) return;
            _ptEdit[_ptSel] = b;
            string twin = WtMirrorName(_ptSel);
            if (twin != _ptSel) _ptEdit[twin] = new Vector3(-b.x, b.y, b.z);
            _status = string.Format(CultureInfo.InvariantCulture, "{0} placed at {1:0.000}, {2:0.000}, {3:0.000} m{4}. Save the points, then Rig.", _ptSel, b.x, b.y, b.z, twin != _ptSel ? " (and " + twin + ")" : "");
            // next point in the list, as the donor's screen walks the landmarks
            int i = Array.IndexOf(PtNames, _ptSel); if (i >= 0 && i + 1 < PtNames.Length) _ptSel = PtNames[i + 1];
        }

        /// <summary>The point a click means: on the surface, in the middle of the limb (between where the ray goes in and out),
        /// or that middle moved onto the middle line (x = 0) for the trunk. Blender armature space.</summary>
        bool PtPick(Ray r, string name, out Vector3 blender)
        {
            blender = Vector3.zero;
            bool bf = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
            var hits = Physics.RaycastAll(r, 100f, ~(1 << OverlayLayer));
            Physics.queriesHitBackfaces = bf;
            if (hits.Length == 0) return false;
            Array.Sort(hits, (a, c) => a.distance.CompareTo(c.distance));
            Vector3 p = hits[0].point;
            if (!PtSurface.Contains(name) && hits.Length > 1) p = (hits[0].point + hits[1].point) * 0.5f;
            if (PtTrunk.Contains(name)) p.x = 0;
            blender = CastModelFile.ToBlender(_model ? _model.transform.InverseTransformPoint(p) : p);
            return true;
        }

        void PtSave()
        {
            if (_ptEdit.Count == 0 || _dir == null) return;
            try
            {
                var sb = new StringBuilder("{\"points\": {");
                bool first = true;
                foreach (var kv in _ptEdit)
                {
                    if (!first) sb.Append(", "); first = false;
                    sb.AppendFormat(CultureInfo.InvariantCulture, "\"{0}\": [{1:0.######}, {2:0.######}, {3:0.######}]", kv.Key, kv.Value.x, kv.Value.y, kv.Value.z);
                }
                sb.Append("}}");
                string f = Path.Combine(_dir, "build", "points_edit.json");
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, sb.ToString(), new UTF8Encoding(false));
                string py = Path.Combine(_root, "CharacterWork", "Creator", "py", "sla_points.py");
                Queue(new Job { title = "Save " + _ptEdit.Count + " points", exe = "py", args = "-3.11 \"" + py + "\" " + _kind + " " + _name + " \"" + f + "\"", cwd = Path.GetDirectoryName(py),
                                then = c => { if (c == 0) { _ptEdit.Clear(); PtLoad(); } } });
            }
            catch (Exception e) { _status = "POINTS SAVE FAILED: " + e.Message; Debug.LogException(e); }
        }

        void PtOverlay()
        {
            bool on = PtScreenOn && _model;
            if (!_ptMat) { _ptMat = World.Pal.Unlit(new Color(0.3f, 0.85f, 1f)); _ptSelMat = World.Pal.Unlit(new Color(1f, 0.85f, 0.2f)); _ptEditMat = World.Pal.Unlit(new Color(1f, 0.45f, 0.2f)); }
            var names = new HashSet<string>(_pts.Keys); foreach (var k in _ptEdit.Keys) names.Add(k);
            foreach (var n in names)
            {
                if (!_ptDots.TryGetValue(n, out var d) || !d)
                {
                    d = GameObject.CreatePrimitive(PrimitiveType.Sphere); d.name = "Point " + n; d.layer = OverlayLayer;
                    Destroy(d.GetComponent<Collider>()); d.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    _ptDots[n] = d;
                }
                d.SetActive(on);
                if (!on) continue;
                var b = _ptEdit.TryGetValue(n, out var e) ? e : _pts[n];
                var u = CastModelFile.ToUnity(b.x, b.y, b.z);
                d.transform.position = _model.transform.TransformPoint(u);
                bool sel = n == _ptSel || n == WtMirrorName(_ptSel);
                d.transform.localScale = Vector3.one * (sel ? 0.03f : 0.02f);
                d.GetComponent<Renderer>().sharedMaterial = sel ? _ptSelMat : _ptEdit.ContainsKey(n) ? _ptEditMat : _ptMat;
            }
        }

        void PtGui()
        {
            GUILayout.Label("Points (where the joints go)", _sHead);
            bool on = GUILayout.Toggle(_ptOn, " Place points by hand (the body stands in its rest pose)");
            if (on != _ptOn) { _ptOn = on; _poseDirty = true; _collDirty = true; if (on) { _bonesOn = true; Focus(1); } }
            if (!_ptOn) { GUILayout.Label(_pts.Count + " points, " + _ptPlaced.Count + " placed by hand.", _sSmall); return; }
            GUILayout.Label("Choose a point, then click the model: a joint goes in the middle of the limb under the click (click the limb's middle as you see it from the front, then check from the side), a trunk joint on the middle line, a surface point where you click. Left points are mirrored to the right. Yellow: the chosen one, orange: moved and not saved yet.", _sSmall);
            int sel = Array.IndexOf(PtNames, _ptSel);
            int ns = GUILayout.SelectionGrid(sel, PtNames, 3, _sBtn);
            if (ns != sel && ns >= 0) _ptSel = PtNames[ns];
            GUILayout.Label(_ptSel + (PtSurface.Contains(_ptSel) ? ": on the surface" : PtTrunk.Contains(_ptSel) ? ": in the trunk (middle line)" : ": inside the limb") +
                            (_ptPlaced.Contains(_ptSel) ? ", placed by hand" : ", guessed"), _sSmall);
            GUILayout.BeginHorizontal();
            GUI.enabled = _ptEdit.Count > 0 && !Busy;
            if (GUILayout.Button("Save " + _ptEdit.Count + " points (Ctrl+S)", _ptEdit.Count > 0 ? _sSave : _sBtn, GUILayout.Height(30))) PtSave();
            GUI.enabled = _ptEdit.Count > 0;
            if (GUILayout.Button("Discard", _sBtn, GUILayout.Height(30), GUILayout.Width(90))) { _ptEdit.Clear(); _status = "Points: back to the saved ones."; }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUI.enabled = _ptEdit.Count == 0 && !Busy && _root != null;
            if (GUILayout.Button("Rig with these points  ›", _sBtn, GUILayout.Height(28)))
                Queue(Creator("Rig " + _name + " (your points)", "body " + _name + " rig", c => { if (c == 0) LoadModel(); }));
            GUI.enabled = true;
        }
    }
}
