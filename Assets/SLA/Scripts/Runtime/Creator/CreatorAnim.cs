using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SLA.Game;
using UnityEngine;

namespace SLA.Creator
{
    // (2026-12-03, Docs/CREATOR_PORT.md slice 4) The ANIMATE tab: the founder's motions and hold poses as the game plays them.
    //   Game motions  idle, walk, run, carry, point, badge, swim, climb, winch, crane: FounderActor's coded motion plus a
    //                 tuning per motion (a rotation added to any body joint, wiggles: a joint swung about one axis), played
    //                 moving or held at a step.
    //   Hold poses    named poses (wave, shrug, salute, sit ...) eased in over the idle stance, each with a face of the
    //                 expressions table and a hip drop.
    // Saved to the profile's poses.json; Post copies it into the game (Resources/SLA/Characters/Founder.poses.json).
    // The model: the founder the Face tab shows (the face step's build, else the game's own).
    public sealed partial class CreatorMode
    {
        const int AnimTab = 4;
        FounderActor.PoseSet _pset; bool _psetDirty; string _psetNote = "";
        bool _animHolds, _animMoving = true, _animMirror = true; int _animMotion, _animHold; float _animPhase = 0.9f;
        string _animJoint = "UpperArm.R", _animNewName = "";
        static readonly string[] AxisNames = { "Bend", "Turn", "Tilt" };

        string PosesFile => _dir == null ? null : Path.Combine(_dir, "poses.json");

        void AnimLoad()
        {
            _pset = null; _psetNote = "";
            string f = PosesFile;
            try { if (f != null && File.Exists(f)) { var txt = File.ReadAllText(f); _pset = FounderActor.PoseSet.Parse(txt); _psetNote = Json.Parse(txt).S("note"); } }
            catch (Exception e) { _status = "poses.json unreadable (" + e.Message + "): the game's coded motions instead."; _pset = null; }
            _pset ??= new FounderActor.PoseSet();
            for (int i = 0; i < FounderActor.MotionNames.Length; i++)
            {
                string n = FounderActor.MotionNames[i];
                if (_pset.Motion(n) == null) _pset.Motions.Insert(Mathf.Min(i, _pset.Motions.Count), FounderActor.BuiltInMotion(n) ?? new FounderActor.PoseDef { name = n });
            }
            FounderActor.UsePoses(_pset);
            _psetDirty = false; _animHold = Mathf.Clamp(_animHold, 0, Mathf.Max(0, _pset.Holds.Count - 1));
        }

        bool AnimSave()
        {
            if (_pset == null || PosesFile == null) return false;
            try
            {
                var ci = CultureInfo.InvariantCulture;
                string V(Vector3 v) => string.Format(ci, "[{0:0.##}, {1:0.##}, {2:0.##}]", v.x, v.y, v.z);
                string One(FounderActor.PoseDef p)
                {
                    var j = new List<string>(); foreach (var kv in p.joints) if (kv.Value.sqrMagnitude > 1e-6f) j.Add("\"" + kv.Key + "\": " + V(kv.Value));
                    var w = new List<string>(); foreach (var g in p.wiggle) if (Mathf.Abs(g.deg) > 1e-3f)
                            w.Add(string.Format(ci, "{{\"joint\": \"{0}\", \"axis\": {1}, \"deg\": {2:0.##}, \"hz\": {3:0.###}, \"phase\": {4:0.###}}}", g.joint, g.axis, g.deg, g.hz, g.phase));
                    return string.Format(ci, "  {{\"name\": \"{0}\", \"face\": \"{1}\", \"drop\": {2:0.###}, \"joints\": {{{3}}}, \"wiggle\": [{4}]}}", p.name, p.face, p.drop, string.Join(", ", j), string.Join(", ", w));
                }
                var sb = new StringBuilder("{\n \"version\": 1,\n");
                if (_psetNote.Length > 0) sb.Append(" \"note\": \"").Append(_psetNote.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append("\",\n");
                sb.Append(" \"motions\": [\n");
                for (int i = 0; i < _pset.Motions.Count; i++) sb.Append(One(_pset.Motions[i])).Append(i < _pset.Motions.Count - 1 ? ",\n" : "\n");
                sb.Append(" ],\n \"holds\": [\n");
                for (int i = 0; i < _pset.Holds.Count; i++) sb.Append(One(_pset.Holds[i])).Append(i < _pset.Holds.Count - 1 ? ",\n" : "\n");
                sb.Append(" ]\n}\n");
                File.WriteAllText(PosesFile, sb.ToString(), new UTF8Encoding(false));
                _psetDirty = false; _status = "Saved " + _pset.Motions.Count + " motions and " + _pset.Holds.Count + " hold poses (poses.json). Post to game puts them in the game.";
                return true;
            }
            catch (Exception e) { _status = "POSES SAVE FAILED: " + e.Message; Debug.LogException(e); return false; }
        }

        FounderActor.PoseDef AnimCurrent => _pset == null ? null : _animHolds ? (_pset.Holds.Count > 0 ? _pset.Holds[Mathf.Clamp(_animHold, 0, _pset.Holds.Count - 1)] : null)
                                                                              : _pset.Motion(FounderActor.MotionNames[_animMotion]);

        static string MirrorJoint(string j) => j.EndsWith(".R", StringComparison.Ordinal) ? j.Substring(0, j.Length - 2) + ".L" : j.EndsWith(".L", StringComparison.Ordinal) ? j.Substring(0, j.Length - 2) + ".R" : null;

        void AnimUpdate()
        {
            foreach (var d in _mkDots) if (d && d.activeSelf) d.SetActive(false);   // (the Face tab's markers)
            if (_faceActor == null) return;
            var a = _faceActor;
            string m = _animHolds ? "idle" : FounderActor.MotionNames[_animMotion];
            bool loco = m == "walk" || m == "run" || m == "swim" || m == "climb";
            a.Velocity = _faceGo.transform.forward * (m == "walk" ? 1.6f : m == "run" ? Player.RunSpeed : 0f);
            a.Holding = m == "carry"; a.Pointing = m == "point"; a.Presenting = m == "badge"; a.Swim = m == "swim"; a.Climb = m == "climb";
            a.Winch = m == "winch"; a.Crane = m == "crane"; a.AimPitch = 0;
            a.PhaseHold = _animMoving || !loco ? -1f : _animPhase;
            a.HoldPose = _animHolds ? AnimCurrent?.name : null;
            a.FaceOverride = null; a.Expression = Expr.Deadpan;
            a.Tick(Time.deltaTime, false);
        }

        /// <summary>The Face tab plays the face over a still founder: no motion, no hold.</summary>
        void FounderStill(FounderActor a)
        {
            a.Velocity = Vector3.zero; a.Holding = a.Pointing = a.Presenting = a.Swim = a.Climb = a.Winch = a.Crane = false;
            a.HoldPose = null; a.PhaseHold = -1f; a.AimPitch = 0;
        }

        void AnimGui()
        {
            GUILayout.Space(6);
            if (_kind != "body") { GUILayout.Label("Not a body.", _sSmall); return; }
            if (_pset == null) AnimLoad();
            if (_fset == null) FaceLoadTable();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Game motions", !_animHolds ? _sOn : _sBtn, GUILayout.Height(26))) _animHolds = false;
            if (GUILayout.Button("Hold poses", _animHolds ? _sOn : _sBtn, GUILayout.Height(26))) _animHolds = true;
            GUILayout.EndHorizontal();
            GUILayout.Label("Showing " + (_faceActor != null ? _faceFrom : "no founder model") + ".", _sSmall);
            bool ch = false;
            if (!_animHolds)
            {
                _animMotion = GUILayout.SelectionGrid(_animMotion, FounderActor.MotionNames, 5, _sBtn);
                string m = FounderActor.MotionNames[_animMotion];
                bool loco = m == "walk" || m == "run" || m == "swim" || m == "climb";
                if (loco)
                {
                    _animMoving = GUILayout.Toggle(_animMoving, " Moving (off: held at a step of the cycle)");
                    if (!_animMoving) _animPhase = Slider("Step", _animPhase, 0f, Mathf.PI * 2f, "0.00");
                }
                GUILayout.Label("The game's own motion, with your tuning added on top while it plays (" + (m == "winch" || m == "crane" ? "this one is new: the game plays it at the " + m + "; " : "") + "a joint's turn and its wiggles).", _sSmall);
            }
            else
            {
                if (_pset.Holds.Count > 0)
                {
                    var hn = new string[_pset.Holds.Count]; for (int i = 0; i < hn.Length; i++) hn[i] = _pset.Holds[i].name;
                    _animHold = GUILayout.SelectionGrid(Mathf.Clamp(_animHold, 0, hn.Length - 1), hn, 3, _sBtn);
                }
                else GUILayout.Label("No hold poses yet: name one below and add it.", _sSmall);
                var h = AnimCurrent;
                if (h != null)
                {
                    GUILayout.Label("Its face", _sHead);
                    var fn = new List<string> { "(none)" }; foreach (var f in _fset.Faces) fn.Add(f.name);
                    int fi = Mathf.Max(0, fn.IndexOf(h.face.Length > 0 ? h.face : "(none)"));
                    int nf = GUILayout.SelectionGrid(fi, fn.ToArray(), 4, _sBtn);
                    if (nf != fi) { h.face = nf == 0 ? "" : fn[nf]; ch = true; }
                    float d = Slider("Hips down m", h.drop, 0f, 0.6f, "0.00"); if (Mathf.Abs(d - h.drop) > 1e-4f) { h.drop = d; ch = true; }
                }
                GUILayout.BeginHorizontal();
                _animNewName = GUILayout.TextField(_animNewName, GUILayout.Width(150), GUILayout.Height(26));
                string nn = _animNewName.Trim().ToLowerInvariant().Replace(' ', '_');
                GUI.enabled = nn.Length > 0 && _pset.Hold(nn) == null;
                if (GUILayout.Button(h != null ? "New hold (a copy)" : "New hold", _sBtn)) { _pset.Holds.Add(h != null ? h.Copy(nn) : new FounderActor.PoseDef { name = nn }); _animHold = _pset.Holds.Count - 1; _animNewName = ""; ch = true; }
                GUI.enabled = h != null;
                if (GUILayout.Button("Delete", _sBtn)) { _pset.Holds.Remove(h); _animHold = 0; ch = true; }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
            var p = AnimCurrent;
            if (p != null)
            {
                GUILayout.Label("Joint (" + p.name + ")", _sHead);
                int ji = Mathf.Max(0, Array.IndexOf(FounderActor.PoseJoints, _animJoint));
                ji = GUILayout.SelectionGrid(ji, FounderActor.PoseJoints, 3, _sBtn); _animJoint = FounderActor.PoseJoints[ji];
                _animMirror = GUILayout.Toggle(_animMirror, " Mirror to the other side");
                var v = p.joints.TryGetValue(_animJoint, out var have) ? have : Vector3.zero;
                var nv = new Vector3(Slider("Bend", v.x, -180f, 180f, "0"), Slider("Turn", v.y, -180f, 180f, "0"), Slider("Tilt", v.z, -180f, 180f, "0"));
                if ((nv - v).sqrMagnitude > 1e-4f)
                {
                    p.joints[_animJoint] = nv; ch = true;
                    string mj = MirrorJoint(_animJoint); if (_animMirror && mj != null) p.joints[mj] = new Vector3(nv.x, -nv.y, -nv.z);
                }
                GUILayout.Label("Degrees added to the game's pose, in the body's axes (arms: the chest's) and down the chain (a forearm adds to its upper arm). Bend: about the side-to-side axis (an arm hanging down swings forward, a knee bends); Turn: about up; Tilt: about forward (an arm out to the side or back in; on an arm raised to the side it folds the forearm up).", _sSmall);
                GUILayout.Label("Wiggles on " + _animJoint, _sHead);
                for (int i = 0; i < p.wiggle.Count; i++)
                {
                    var g = p.wiggle[i]; if (g.joint != _animJoint) continue;
                    GUILayout.BeginHorizontal();
                    int ax = GUILayout.Toolbar(g.axis, AxisNames, _sBtn); if (ax != g.axis) { g.axis = ax; ch = true; }
                    if (GUILayout.Button("Remove", _sBtn, GUILayout.Width(70))) { p.wiggle.RemoveAt(i); ch = true; GUILayout.EndHorizontal(); break; }
                    GUILayout.EndHorizontal();
                    float dg = Slider("  degrees", g.deg, 0f, 60f, "0"), hz = Slider("  per second", g.hz, 0f, 4f, "0.00"), ph = Slider("  offset", g.phase, 0f, Mathf.PI * 2f, "0.00");
                    if (Mathf.Abs(dg - g.deg) + Mathf.Abs(hz - g.hz) + Mathf.Abs(ph - g.phase) > 1e-4f) { g.deg = dg; g.hz = hz; g.phase = ph; ch = true; }
                }
                if (GUILayout.Button("Add a wiggle to " + _animJoint, _sBtn)) { p.wiggle.Add(new FounderActor.Wiggle { joint = _animJoint, axis = 0, deg = 10, hz = 1 }); ch = true; }
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Reset this joint", _sBtn))
                {
                    p.joints.Remove(_animJoint); p.wiggle.RemoveAll(g => g.joint == _animJoint);
                    string mj = MirrorJoint(_animJoint); if (_animMirror && mj != null) p.joints.Remove(mj);
                    ch = true;
                }
                if (GUILayout.Button("Reset the pose", _sBtn))
                {
                    var b = _animHolds ? null : FounderActor.BuiltInMotion(p.name);
                    p.joints.Clear(); p.wiggle.Clear();
                    if (b != null) { foreach (var kv in b.joints) p.joints[kv.Key] = kv.Value; p.wiggle.AddRange(b.wiggle); }
                    ch = true;
                }
                GUILayout.EndHorizontal();
            }
            if (ch) _psetDirty = true;
            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Back to saved", _sBtn, GUILayout.Height(30))) AnimLoad();
            if (GUILayout.Button("Save poses (Ctrl+S)", _psetDirty ? _sSave : _sBtn, GUILayout.Height(30))) AnimSave();
            GUILayout.EndHorizontal();
            GUILayout.Label("First person (top right) shows the founder as another player sees him. Post to game puts the motions and holds in the game.", _sSmall);
        }
    }
}
