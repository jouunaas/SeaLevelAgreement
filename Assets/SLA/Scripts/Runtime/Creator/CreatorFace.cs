using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SLA.Game;
using UnityEngine;

namespace SLA.Creator
{
    // (2026-12-03, Docs/CREATOR_PORT.md slice 3) The FACE tab: the founder's face as the game builds and plays it.
    //   Expressions  the table FounderActor plays (the four moods of keys 1-4 and the other faces): lids per side, the jaw,
    //                the eyes' side-eye and up/down, the mouth shapes; live on the founder, with a blink and a talk test.
    //                Saved to the profile's faces.json; Post copies it into the game (Resources/SLA/Characters/Founder.faces.json).
    //   Face build   the forge's face markers (each eye's centre, size and lid edges, the jaw's hinge and chin) and its
    //                tuning (the jaw's share of the skin between the lips, the lips' seam, each shape's strength): saved to
    //                the profile's "face" block (py/sla_face.py); "Build face" forges the founder again with them
    //                (creator.sh body <name> face: forge, the body's graft, a dry run) and shows the result here.
    // The model: the face step's founder (build/game/founder.castmesh) when there is one, else the game's own founder.
    // The donor's head steps (head_*.py, 30 pivot joints) do not fit this head (its lids are shells over the eyes, not skin):
    // see CREATOR_PORT.md "Slice 3".
    public sealed partial class CreatorMode
    {
        const int FaceTab = 3;
        static readonly string[] Moods = { "deadpan", "pleased", "suspicious", "panic" };
        static readonly string[] ShapeNames = { "mouthOpenModel", "mouthSmileLeft", "mouthSmileRight", "mouthFrownLeft", "mouthFrownRight",
                                                "mouthStretchLeft", "mouthStretchRight", "mouthFunnel", "mouthPress", "mouthUpperUp", "tongueOut",
                                                "browInnerUpLeft", "browInnerUpRight", "browOuterUpLeft", "browOuterUpRight", "browDownLeft", "browDownRight" };
        static readonly string[] Markers = { "Eye R", "Eye L", "Jaw hinge", "Chin" };

        GameObject _faceGo; FounderActor _faceActor; string _faceFrom = "";
        FounderActor.FaceSet _fset; bool _fsetDirty; string _fsetNote = "";
        int _faceSel; bool _faceBoth = true, _faceTalk, _faceLook, _faceBuild; string _faceNewName = "";
        bool _faceUseBuilt = true; Vector2 _faceScroll;
        // the face block (profile "face"): offsets from the forge's own fit, Blender axes, metres / degrees
        sealed class EyeEdit { public Vector3 d; public float rScale = 1f, dUp, dLo; }
        readonly EyeEdit[] _eyeEd = { new EyeEdit(), new EyeEdit() };   // R, L
        Vector3 _hingeD, _chinD; float _jwStart = 0.35f, _jwWidth = 0.30f, _jwNeck = 0.55f, _seam = 0.15f;
        float _brLift, _brLength = 1f, _brThick = 1f, _brTilt;   // (2026-12-03) the brows' build: the profile's face.brows
        readonly Dictionary<string, float> _shapeStr = new Dictionary<string, float>();
        bool _faceBlock, _faceMkDirty; int _mkSel;
        // the forge's own fit (build/game/face_auto.json, else the installed manifest)
        readonly Vector3[] _eyeC = new Vector3[2]; readonly float[] _eyeR = new float[2], _eyeUp = new float[2], _eyeLo = new float[2];
        Vector3 _hinge, _chin; bool _autoOk; string _autoFrom = "";
        readonly List<GameObject> _mkDots = new List<GameObject>(); Material _mkMat, _mkSelMat;

        string FacesFile => _dir == null ? null : Path.Combine(_dir, "faces.json");
        string FaceModelFile => _dir == null ? null : Path.Combine(_dir, "build", "game", "founder.castmesh");
        bool FaceDirty => _fsetDirty || _faceMkDirty;

        // ================================================================ the model

        void FaceEnter()
        {
            if (_fset == null) FaceLoadTable();
            if (_pset == null) AnimLoad();
            if (!_autoOk) FaceLoadMarkers();
            if (!_faceGo) FaceLoadModel();
            if (_model) _model.SetActive(false);
            if (_faceGo) _faceGo.SetActive(true);
        }

        void FaceLeave()
        {
            if (_faceGo) _faceGo.SetActive(false);
            if (_model) _model.SetActive(true);
            foreach (var d in _mkDots) if (d) d.SetActive(false);
        }

        void FaceLoadModel()
        {
            if (_faceGo) Destroy(_faceGo);
            _faceGo = null; _faceActor = null;
            string f = FaceModelFile;
            try
            {
                if (_faceUseBuilt && f != null && File.Exists(f))
                {
                    var data = CastModelFile.Read(f);
                    var mats = FaceMaterials();
                    _faceGo = CastModelFile.Build(data, key => FaceMaterial(key, mats));
                    _faceGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    FounderCapture(_faceGo);   // (its rest, for Paint and Shape: before the actor poses it)
                    _faceActor = FounderActor.Attach(_faceGo, 1, false);
                    _faceFrom = "your face build (" + File.GetLastWriteTime(f).ToString("HH:mm", CultureInfo.InvariantCulture) + ")";
                }
                else if (FounderActor.Available)
                {
                    FounderCapture(null);
                    _faceActor = FounderActor.Spawn(null, 1, "Founder (the game's)");
                    _faceGo = _faceActor ? _faceActor.gameObject : null;
                    if (_faceGo) _faceGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    _faceFrom = "the game's founder (as installed)";
                }
                if (_faceActor != null && !_faceActor.Ok) { _warn = "The face model lacks joints the game needs (the log names them)."; Destroy(_faceActor); _faceActor = null; }
                if (_faceActor != null) _faceActor.Tick(0.02f, true);
            }
            catch (Exception e) { Debug.LogException(e); _status = "Could not open the face model: " + e.Message; }
            try { LookApplyOnLoad(); } catch (Exception e) { Debug.LogException(e); _status = "Could not lay your materials, paint or shape on: " + e.Message; }
            if (_faceGo && _tab < FaceTab) _faceGo.SetActive(false);
        }

        Dictionary<string, (Color c, float smooth)> FaceMaterials()
        {
            var r = new Dictionary<string, (Color, float)>();
            if (_root == null) return r;
            string p = Path.Combine(_root, "Assets", "SLA", "Art", "Characters", "Founder.materials.json");
            if (!File.Exists(p)) return r;
            var j = Json.Parse(File.ReadAllText(p)) as Dictionary<string, object>;
            if (j == null) return r;
            foreach (var kv in j)
            {
                if (!kv.Value.Has("color")) continue;
                var c = kv.Value.Arr("color").Floats();
                if (c.Length >= 3) r[kv.Key] = (new Color(c[0], c[1], c[2]), kv.Value.F("smoothness", 0.4f));
            }
            return r;
        }

        static Material FaceMaterial(string key, Dictionary<string, (Color c, float smooth)> mats)
        {
            string n = key.Substring(key.IndexOf('|') + 1); int dot = n.IndexOf('.'); if (dot > 0) n = n.Substring(0, dot);
            // (the game's own look: SLA/Character with FounderLook's values per material, as CharacterImport makes FND_*.mat)
            var m = new Material(FounderLook.Shader ? FounderLook.Shader : World.Pal.Shader) { name = n };   // (the game's own names: FounderActor finds the skin, polo and card slots by them)
            var (c, sm) = mats.TryGetValue(n, out var v) ? v : (new Color(0.58f, 0.86f, 0.72f), 0.38f);
            FounderLook.Apply(m, n, c, 0f, sm, 0f);
            return m;
        }

        // ================================================================ the expressions table

        void FaceLoadTable()
        {
            _fset = null; _fsetNote = "";
            string f = FacesFile;
            try { if (f != null && File.Exists(f)) { var txt = File.ReadAllText(f); _fset = FounderActor.FaceSet.Parse(txt); _fsetNote = Json.Parse(txt).S("note"); } }
            catch (Exception e) { _status = "faces.json unreadable (" + e.Message + "): the game's built-in faces instead."; _fset = null; }
            if (_fset == null)
            {
                _fset = new FounderActor.FaceSet();
                foreach (var n in Moods) { var d = FounderActor.BuiltInFace(n); if (d != null) _fset.Faces.Add(d); }
            }
            foreach (var n in Moods) if (_fset.Find(n) == null) { var d = FounderActor.BuiltInFace(n); if (d != null) _fset.Faces.Add(d); }
            FounderActor.UseFaces(_fset);
            _fsetDirty = false; _faceSel = Mathf.Clamp(_faceSel, 0, _fset.Faces.Count - 1);
        }

        bool FaceSaveTable()
        {
            if (_fset == null || FacesFile == null) return false;
            try
            {
                var ci = CultureInfo.InvariantCulture;
                var sb = new StringBuilder("{\n \"version\": 1,\n");
                if (_fsetNote.Length > 0) sb.Append(" \"note\": \"").Append(_fsetNote.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append("\",\n");
                sb.AppendFormat(ci, " \"blink\": {{\"up\": {0:0.##}, \"lo\": {1:0.##}}},\n \"jawDeg\": {2:0.##},\n \"faces\": [\n", _fset.BlinkUp, _fset.BlinkLo, _fset.JawDeg);
                for (int i = 0; i < _fset.Faces.Count; i++)
                {
                    var f = _fset.Faces[i];
                    sb.AppendFormat(ci, "  {{\"name\": \"{0}\", \"upR\": {1:0.##}, \"upL\": {2:0.##}, \"loR\": {3:0.##}, \"loL\": {4:0.##}, \"jaw\": {5:0.##}, \"eyeYaw\": {6:0.##}, \"eyePitch\": {7:0.##}, \"keys\": {{",
                        f.name, f.upR, f.upL, f.loR, f.loL, f.jaw, f.eyeYaw, f.eyePitch);
                    bool first = true;
                    foreach (var (k, w) in f.keys) { if (w < 0.005f) continue; sb.Append(first ? "" : ", ").AppendFormat(ci, "\"{0}\": {1:0.###}", k, w); first = false; }
                    sb.Append("}}").Append(i < _fset.Faces.Count - 1 ? ",\n" : "\n");
                }
                sb.Append(" ]\n}\n");
                File.WriteAllText(FacesFile, sb.ToString(), new UTF8Encoding(false));
                _fsetDirty = false; _status = "Saved " + _fset.Faces.Count + " faces (faces.json). Post to game puts them in the game.";
                return true;
            }
            catch (Exception e) { _status = "FACES SAVE FAILED: " + e.Message; Debug.LogException(e); return false; }
        }

        static float KeyOf(FounderActor.FaceDef f, string k) { foreach (var (n, w) in f.keys) if (n == k) return w; return 0f; }
        static void SetKey(FounderActor.FaceDef f, string k, float w)
        {
            var l = new List<(string, float)>(f.keys); int i = l.FindIndex(x => x.Item1 == k);
            if (i >= 0) l[i] = (k, w); else l.Add((k, w));
            f.keys = l.ToArray();
        }

        // ================================================================ the face markers (profile "face")

        void FaceLoadMarkers()
        {
            _autoOk = false; _autoFrom = "";
            if (_dir == null || _root == null) return;
            try
            {
                string auto = Path.Combine(_dir, "build", "game", "face_auto.json");
                if (File.Exists(auto))
                {
                    var j = Json.Parse(File.ReadAllText(auto));
                    var eyes = j.Obj("eyes");
                    for (int s = 0; s < 2; s++)
                    {
                        var e = eyes[s == 0 ? "R" : "L"];
                        _eyeC[s] = V(e.Arr("centre")); _eyeR[s] = e.F("r"); _eyeUp[s] = e.F("up_edge"); _eyeLo[s] = e.F("low_edge");
                    }
                    var jw = j.Obj("jaw"); _hinge = V(jw.Arr("hinge")); _chin = V(jw.Arr("chin"));
                    _autoOk = true; _autoFrom = "the face step's forge fit";
                }
                else
                {
                    string man = Path.Combine(_root, "Assets", "SLA", "Resources", "SLA", "Characters", "Founder.rig.json");
                    var rig = JsonUtility.FromJson<FounderRig>(File.ReadAllText(man));
                    var es = new[] { rig.eyes.R, rig.eyes.L };
                    for (int s = 0; s < 2; s++)
                    {
                        _eyeC[s] = CastModelFile.ToBlender(new Vector3(es[s].centre[0], es[s].centre[1], es[s].centre[2]));
                        _eyeR[s] = es[s].radius; _eyeUp[s] = es[s].upperEdge; _eyeLo[s] = es[s].lowerEdge;
                    }
                    foreach (var b in rig.bones)
                        if (b.name == "Jaw") { _hinge = CastModelFile.ToBlender(new Vector3(b.head[0], b.head[1], b.head[2])); _chin = CastModelFile.ToBlender(new Vector3(b.tail[0], b.tail[1], b.tail[2])); }
                    _autoOk = true; _autoFrom = "the installed founder's manifest";
                }
                // the profile's face block: absolute places -> offsets from the fit
                _faceBlock = false; _eyeEd[0] = new EyeEdit(); _eyeEd[1] = new EyeEdit(); _hingeD = _chinD = Vector3.zero;
                _jwStart = 0.35f; _jwWidth = 0.30f; _jwNeck = 0.55f; _seam = 0.15f; _shapeStr.Clear();
                _brLift = 0f; _brLength = 1f; _brThick = 1f; _brTilt = 0f;
                string pf = Path.Combine(_dir, "profile.json");
                var prof = File.Exists(pf) ? Json.Parse(File.ReadAllText(pf)) : null;
                if (prof != null && prof.Has("face"))
                {
                    _faceBlock = true;
                    var fb = prof.Obj("face");
                    if (fb.Has("eyes"))
                    {
                        var ey = fb.Obj("eyes");
                        for (int s = 0; s < 2; s++)
                        {
                            string sd = s == 0 ? "R" : "L"; if (!ey.ContainsKey(sd)) continue; var e = ey[sd];
                            if (e.Has("centre")) _eyeEd[s].d = V(e.Arr("centre")) - _eyeC[s];
                            if (e.Has("r") && _eyeR[s] > 1e-6f) _eyeEd[s].rScale = e.F("r") / _eyeR[s];
                            if (e.Has("up_edge")) _eyeEd[s].dUp = e.F("up_edge") - _eyeUp[s];
                            if (e.Has("low_edge")) _eyeEd[s].dLo = e.F("low_edge") - _eyeLo[s];
                        }
                    }
                    if (fb.Has("jaw")) { var jw = fb.Obj("jaw"); if (jw.ContainsKey("hinge")) _hingeD = V(jw.Arr("hinge")) - _hinge; if (jw.ContainsKey("chin")) _chinD = V(jw.Arr("chin")) - _chin; }
                    if (fb.Has("jaw_weights")) { var w = fb.Obj("jaw_weights"); _jwStart = w.F("start", 0.35f); _jwWidth = w.F("width", 0.30f); _jwNeck = w.F("neck_fade", 0.55f); }
                    _seam = fb.F("seam", 0.15f);
                    if (fb.Has("brows")) { var b = fb.Obj("brows"); _brLift = b.F("lift", 0f); _brLength = b.F("length", 1f); _brThick = b.F("thickness", 1f); _brTilt = b.F("tilt", 0f); }
                    if (fb.Has("shapes")) foreach (var kv in fb.Obj("shapes")) if (kv.Value is double x) _shapeStr[kv.Key] = (float)x;
                }
                _faceMkDirty = false;
            }
            catch (Exception e) { Debug.LogException(e); _status = "The face markers could not be read: " + e.Message; }
        }

        static Vector3 V(List<object> l) => new Vector3((float)(double)l[0], (float)(double)l[1], (float)(double)l[2]);

        string FaceBlockJson()
        {
            var ci = CultureInfo.InvariantCulture; var parts = new List<string>();
            string P(Vector3 v) => string.Format(ci, "[{0:0.#####}, {1:0.#####}, {2:0.#####}]", v.x, v.y, v.z);
            var eyes = new List<string>();
            for (int s = 0; s < 2; s++)
            {
                var e = _eyeEd[s]; var f = new List<string>();
                if (e.d.sqrMagnitude > 1e-10f) f.Add("\"centre\": " + P(_eyeC[s] + e.d));
                if (Mathf.Abs(e.rScale - 1f) > 1e-4f) f.Add(string.Format(ci, "\"r\": {0:0.#####}", _eyeR[s] * e.rScale));
                if (Mathf.Abs(e.dUp) > 0.01f) f.Add(string.Format(ci, "\"up_edge\": {0:0.##}", _eyeUp[s] + e.dUp));
                if (Mathf.Abs(e.dLo) > 0.01f) f.Add(string.Format(ci, "\"low_edge\": {0:0.##}", _eyeLo[s] + e.dLo));
                if (f.Count > 0) eyes.Add("\"" + (s == 0 ? "R" : "L") + "\": {" + string.Join(", ", f) + "}");
            }
            if (eyes.Count > 0) parts.Add("\"eyes\": {" + string.Join(", ", eyes) + "}");
            var jaw = new List<string>();
            if (_hingeD.sqrMagnitude > 1e-10f) jaw.Add("\"hinge\": " + P(_hinge + _hingeD));
            if (_chinD.sqrMagnitude > 1e-10f) jaw.Add("\"chin\": " + P(_chin + _chinD));
            if (jaw.Count > 0) parts.Add("\"jaw\": {" + string.Join(", ", jaw) + "}");
            if (Mathf.Abs(_jwStart - 0.35f) > 1e-3f || Mathf.Abs(_jwWidth - 0.30f) > 1e-3f || Mathf.Abs(_jwNeck - 0.55f) > 1e-3f)
                parts.Add(string.Format(ci, "\"jaw_weights\": {{\"start\": {0:0.###}, \"width\": {1:0.###}, \"neck_fade\": {2:0.###}}}", _jwStart, _jwWidth, _jwNeck));
            if (Mathf.Abs(_seam - 0.15f) > 1e-3f) parts.Add(string.Format(ci, "\"seam\": {0:0.###}", _seam));
            if (Mathf.Abs(_brLift) > 1e-3f || Mathf.Abs(_brLength - 1f) > 1e-3f || Mathf.Abs(_brThick - 1f) > 1e-3f || Mathf.Abs(_brTilt) > 1e-3f)
                parts.Add(string.Format(ci, "\"brows\": {{\"lift\": {0:0.###}, \"length\": {1:0.###}, \"thickness\": {2:0.###}, \"tilt\": {3:0.###}}}", _brLift, _brLength, _brThick, _brTilt));
            var sh = new List<string>();
            foreach (var kv in _shapeStr) if (Mathf.Abs(kv.Value - 1f) > 1e-3f) sh.Add(string.Format(ci, "\"{0}\": {1:0.###}", kv.Key, kv.Value));
            if (sh.Count > 0) parts.Add("\"shapes\": {" + string.Join(", ", sh) + "}");
            return "{" + string.Join(", ", parts) + "}";
        }

        Job FaceSaveMarkersJob()
        {
            string f = Path.Combine(_dir, "build", "face_edit.json");
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            File.WriteAllText(f, "{\"face\": " + FaceBlockJson() + "}", new UTF8Encoding(false));
            string py = Path.Combine(_root, "CharacterWork", "Creator", "py", "sla_face.py");
            return new Job { title = "Save the face markers", exe = "py", args = "-3.11 \"" + py + "\" " + _name + " \"" + f + "\"", cwd = Path.GetDirectoryName(py),
                             then = c => { if (c == 0) { _faceMkDirty = false; _faceBlock = true; } } };
        }

        /// <summary>Forge the face again with the markers (saved first), graft the body (a dry run), show the result.</summary>
        void FaceBuild()
        {
            if (_root == null || _dir == null) return;
            var jobs = new List<Job>();
            if (_faceMkDirty) jobs.Add(FaceSaveMarkersJob());
            jobs.Add(Creator("Build the face (" + _name + ")", "body " + _name + " face", c => { if (c == 0) { _faceUseBuilt = true; FaceLoadMarkers(); FaceLoadModel(); if (_tab == FaceTab) FaceEnter(); } }));
            Queue(jobs.ToArray());
        }

        /// <summary>Post: the face step (forge + graft) when the profile has a face block or a face build, else the body's graft.</summary>
        bool FaceInPost => _dir != null && (_faceBlock || _faceMkDirty || File.Exists(Path.Combine(_dir, "build", "game", "Founder_forge.blend")) || ProfileHasFace()
                                         || File.Exists(Path.Combine(_dir, "materials.json")) || File.Exists(Path.Combine(_dir, "paint", "paint.png")) || File.Exists(Path.Combine(_dir, "shape.json")));   // (the looks need the face step's founder: its paint UVs)
        bool ProfileHasFace()
        {
            try { string pf = Path.Combine(_dir, "profile.json"); return File.Exists(pf) && Json.Parse(File.ReadAllText(pf)).Has("face"); }
            catch (Exception) { return false; }
        }

        // ================================================================ per frame

        void FaceUpdate()
        {
            if (_faceActor == null) return;
            var a = _faceActor; FounderStill(a);
            var sel = _fset != null && _faceSel < _fset.Faces.Count ? _fset.Faces[_faceSel] : null;
            int mood = sel != null ? Array.IndexOf(Moods, sel.name) : -1;
            if (mood >= 0) { a.Expression = (Expr)mood; a.FaceOverride = null; } else a.FaceOverride = sel?.name;
            if (_faceTalk)
            {
                float t = Time.time;
                float lvl = Mathf.Clamp01(0.42f + 0.32f * Mathf.Sin(t * 7.3f) * Mathf.Sin(t * 2.1f + 1f));
                a.Speak(lvl, 0.5f + 0.5f * Mathf.Sin(t * 1.3f));
            }
            if (_faceLook) a.Attend(_cam.transform.position, "creator", 1);
            a.Tick(Time.deltaTime, false);
            FaceOverlay();
        }

        void FaceOverlay()
        {
            bool on = _faceBuild && _autoOk && _faceGo && _faceGo.activeSelf;
            if (!_mkMat) { _mkMat = World.Pal.Unlit(new Color(0.3f, 0.85f, 1f)); _mkSelMat = World.Pal.Unlit(new Color(1f, 0.85f, 0.2f)); }
            var pts = new List<(Vector3 p, int mk, float size)>();
            if (on)
            {
                for (int s = 0; s < 2; s++)
                {
                    var c = _eyeC[s] + _eyeEd[s].d; float r = _eyeR[s] * _eyeEd[s].rScale;
                    pts.Add((c, s, 0.012f));
                    foreach (float th in new[] { _eyeUp[s] + _eyeEd[s].dUp, _eyeLo[s] + _eyeEd[s].dLo })
                    {
                        float a = th * Mathf.Deg2Rad;   // (from straight ahead (-Y), + up (+Z))
                        pts.Add((c + new Vector3(0, -Mathf.Cos(a), Mathf.Sin(a)) * r * 1.06f, s, 0.007f));
                    }
                    for (int k = 0; k < 8; k++) { float a = k * Mathf.PI / 4f; pts.Add((c + new Vector3(Mathf.Cos(a) * r, -0.2f * r, Mathf.Sin(a) * r), s, 0.004f)); }
                }
                pts.Add((_hinge + _hingeD, 2, 0.012f)); pts.Add((_chin + _chinD, 3, 0.012f));
            }
            while (_mkDots.Count < pts.Count)
            {
                var d = GameObject.CreatePrimitive(PrimitiveType.Sphere); d.name = "Face marker"; d.layer = OverlayLayer;
                Destroy(d.GetComponent<Collider>()); d.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _mkDots.Add(d);
            }
            for (int i = 0; i < _mkDots.Count; i++)
            {
                var d = _mkDots[i]; bool use = i < pts.Count; d.SetActive(use); if (!use) continue;
                var (p, mk, size) = pts[i];
                d.transform.position = _faceGo.transform.TransformPoint(CastModelFile.ToUnity(p.x, p.y, p.z));
                d.transform.localScale = Vector3.one * size * (mk == _mkSel ? 1.3f : 1f);
                d.GetComponent<Renderer>().sharedMaterial = mk == _mkSel ? _mkSelMat : _mkMat;
            }
        }

        void FocusFace()
        {
            Focus(0);
            if (_faceActor != null) { _pivot = (_faceActor.EyePoint + _faceActor.MouthPoint) * 0.5f + new Vector3(0, 0.02f, 0); _dist = 1.9f; }
        }

        // ================================================================ the panel

        void FaceGui()
        {
            GUILayout.Space(6);
            if (_kind != "body") { GUILayout.Label("Not a body.", _sSmall); return; }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Expressions", !_faceBuild ? _sOn : _sBtn, GUILayout.Height(26))) _faceBuild = false;
            if (GUILayout.Button("Face build (markers)", _faceBuild ? _sOn : _sBtn, GUILayout.Height(26))) _faceBuild = true;
            GUILayout.EndHorizontal();
            GUILayout.Label("Showing " + (_faceActor != null ? _faceFrom : "no face model") + ".", _sSmall);
            if (File.Exists(FaceModelFile ?? "") && GUILayout.Button(_faceUseBuilt ? "Show the game's founder instead" : "Show your face build", _sBtn)) { _faceUseBuilt = !_faceUseBuilt; FaceLoadModel(); FaceEnter(); }
            if (_faceBuild) FaceBuildGui(); else FaceExprGui();
        }

        void FaceExprGui()
        {
            if (_fset == null) return;
            GUILayout.Label("Faces (the first four are the game's moods, keys 1-4)", _sHead);
            var names = new string[_fset.Faces.Count]; for (int i = 0; i < names.Length; i++) names[i] = _fset.Faces[i].name;
            int s = GUILayout.SelectionGrid(_faceSel, names, 3, _sBtn); if (s != _faceSel) _faceSel = s;
            var f = _fset.Faces[Mathf.Clamp(_faceSel, 0, _fset.Faces.Count - 1)];
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Blink", _sBtn)) _faceActor?.BlinkNow();
            if (GUILayout.Button(_faceTalk ? "Talking…" : "Talk", _faceTalk ? _sOn : _sBtn)) _faceTalk = !_faceTalk;
            if (GUILayout.Button("Eyes on me", _faceLook ? _sOn : _sBtn)) _faceLook = !_faceLook;
            if (GUILayout.Button("Face", _sBtn)) FocusFace();
            GUILayout.EndHorizontal();
            if (_faceLook) GUILayout.Label("(The eyes follow the camera: a face's side-eye is held back while they do, as in play when someone is looked at.)", _sSmall);
            bool ch = false;
            float F(string label, float v, float lo, float hi, string fmt = "0.#") { float n = Slider(label, v, lo, hi, fmt); if (Mathf.Abs(n - v) > 1e-4f) ch = true; return n; }
            GUILayout.Label("Eyes and lids (degrees)", _sHead);
            _faceBoth = GUILayout.Toggle(_faceBoth, " Both sides together");
            float upR = F("Upper lid R", f.upR, -40f, 50f), upL = _faceBoth ? f.upL + (upR - f.upR) : F("Upper lid L", f.upL, -40f, 50f);
            if (_faceBoth) upL = F("Upper lid L", upL, -40f, 50f);
            float loR = F("Lower lid R", f.loR, -30f, 25f), loL = _faceBoth ? f.loL + (loR - f.loR) : F("Lower lid L", f.loL, -30f, 25f);
            if (_faceBoth) loL = F("Lower lid L", loL, -30f, 25f);
            f.upR = upR; f.upL = upL; f.loR = loR; f.loL = loL;
            GUILayout.Label("+ closes an upper lid; + drops (opens) a lower lid.", _sSmall);
            f.eyeYaw = F("Side-eye", f.eyeYaw, -30f, 30f); f.eyePitch = F("Eyes up/down", f.eyePitch, -25f, 25f);
            GUILayout.Label("Jaw and mouth", _sHead);
            f.jaw = F("Jaw open", f.jaw, 0f, _fset.JawDeg);
            foreach (var k in ShapeNames)
            {
                float w = KeyOf(f, k), n = F(Pretty(k), w, 0f, 1f, "0.00");
                if (Mathf.Abs(n - w) > 1e-4f) SetKey(f, k, n);
            }
            GUILayout.Label("Every face", _sHead);
            _fset.BlinkUp = F("Blink: upper", _fset.BlinkUp, 20f, 70f); _fset.BlinkLo = F("Blink: lower", _fset.BlinkLo, -30f, 0f);
            _fset.JawDeg = F("Jaw: widest", _fset.JawDeg, 10f, 40f);
            if (ch) _fsetDirty = true;
            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            _faceNewName = GUILayout.TextField(_faceNewName, GUILayout.Width(150), GUILayout.Height(26));
            string nn = _faceNewName.Trim().ToLowerInvariant().Replace(' ', '_');
            GUI.enabled = nn.Length > 0 && _fset.Find(nn) == null;
            if (GUILayout.Button("New face (a copy)", _sBtn))
            {
                var c = new FounderActor.FaceDef { name = nn, upR = f.upR, upL = f.upL, loR = f.loR, loL = f.loL, jaw = f.jaw, eyeYaw = f.eyeYaw, eyePitch = f.eyePitch, keys = (ValueTuple<string, float>[])f.keys.Clone() };
                _fset.Faces.Add(c); _faceSel = _fset.Faces.Count - 1; _faceNewName = ""; _fsetDirty = true;
            }
            GUI.enabled = Array.IndexOf(Moods, f.name) < 0;
            if (GUILayout.Button("Delete", _sBtn)) { _fset.Faces.Remove(f); _faceSel = 0; _fsetDirty = true; }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Back to saved", _sBtn, GUILayout.Height(30))) FaceLoadTable();
            if (GUILayout.Button("Save faces (Ctrl+S)", _fsetDirty ? _sSave : _sBtn, GUILayout.Height(30))) FaceSaveTable();
            GUILayout.EndHorizontal();
        }

        static string Pretty(string k) => k switch
        {
            "mouthOpenModel" => "Mouth open", "mouthSmileLeft" => "Smile L", "mouthSmileRight" => "Smile R", "mouthFrownLeft" => "Frown L",
            "mouthFrownRight" => "Frown R", "mouthStretchLeft" => "Stretch L", "mouthStretchRight" => "Stretch R", "mouthFunnel" => "Funnel (oo)",
            "mouthPress" => "Press", "mouthUpperUp" => "Upper lip up", "tongueOut" => "Tongue out",
            "browInnerUpLeft" => "Brow inner up L", "browInnerUpRight" => "Brow inner up R", "browOuterUpLeft" => "Brow outer up L",
            "browOuterUpRight" => "Brow outer up R", "browDownLeft" => "Brow down L", "browDownRight" => "Brow down R", _ => k,
        };

        void FaceBuildGui()
        {
            if (!_autoOk) { GUILayout.Label("The forge's face fit was not found (no manifest): " + _status, _sWarn); return; }
            GUILayout.Label("The forge builds the face from the model: each eye fitted to its shells (the eyeball and both lids rebuilt on that sphere), the mouth closed from its lip loop, the jaw's hinge from the mouth. The markers move those; the dots show them (the eyes' ring, their lid edges, the hinge and the chin). Build face to see the change.", _sSmall);
            GUILayout.Label("Fit from " + _autoFrom + (_faceBlock ? "; your markers are in the profile" : "; no markers of yours yet") + ".", _sSmall);
            _mkSel = GUILayout.SelectionGrid(_mkSel, Markers, 4, _sBtn);
            bool ch = false;
            float F(string label, float v, float lo, float hi, string fmt) { float n = Slider(label, v, lo, hi, fmt); if (Mathf.Abs(n - v) > 1e-5f) ch = true; return n; }
            Vector3 Move(Vector3 d)
            {
                // (Blender axes: +X the character's left, -Y the front, +Z up; shown in millimetres)
                float x = F("Left/right mm", d.x * 1000f, -30f, 30f, "0.0"), y = F("Back/front mm", -d.y * 1000f, -30f, 30f, "0.0"), z = F("Up/down mm", d.z * 1000f, -30f, 30f, "0.0");
                return new Vector3(x, -y, z) / 1000f;
            }
            if (_mkSel < 2)
            {
                var e = _eyeEd[_mkSel];
                e.d = Move(e.d);
                e.rScale = F("Size %", e.rScale * 100f, 80f, 125f, "0") / 100f;
                e.dUp = F("Upper lid edge", e.dUp, -25f, 25f, "+0.0;-0.0;0") ; e.dLo = F("Lower lid edge", e.dLo, -25f, 25f, "+0.0;-0.0;0");
                GUILayout.Label(string.Format(CultureInfo.InvariantCulture, "The fit: radius {0:0.0} mm, lid edges {1:0.0}° and {2:0.0}° (+ up from straight ahead).", _eyeR[_mkSel] * 1000f, _eyeUp[_mkSel], _eyeLo[_mkSel]), _sSmall);
                if (GUILayout.Button("Mirror to the other eye (mirrored offsets)", _sBtn))
                {
                    var o = _eyeEd[1 - _mkSel]; o.d = new Vector3(-e.d.x, e.d.y, e.d.z); o.rScale = e.rScale; o.dUp = e.dUp; o.dLo = e.dLo; ch = true;
                }
            }
            else if (_mkSel == 2) _hingeD = Move(_hingeD);
            else _chinD = Move(_chinD);
            if (GUILayout.Button("Reset this marker", _sBtn))
            {
                if (_mkSel < 2) _eyeEd[_mkSel] = new EyeEdit(); else if (_mkSel == 2) _hingeD = Vector3.zero; else _chinD = Vector3.zero;
                ch = true;
            }
            GUILayout.Label("Jaw weights (the skin between the lips that goes with the jaw)", _sHead);
            _jwStart = F("Share starts", _jwStart, 0.1f, 0.6f, "0.00"); _jwWidth = F("Share width", _jwWidth, 0.05f, 0.6f, "0.00");
            _jwNeck = F("Neck fade", _jwNeck, 0.2f, 1.2f, "0.00");
            _seam = F("Lips' seam", _seam, 0f, 0.5f, "0.00");
            GUILayout.Label("Share starts / width: where between the upper and the lower lip the jaw takes over, and how softly. Neck fade: how far (mouth widths) from the neck the jaw lets go. Lips' seam: where the closed lips meet (0 the upper lip, 0.5 halfway).", _sSmall);
            GUILayout.Label("Brows (built on a shell just outside each upper lid)", _sHead);
            _brLift = F("Brows higher", _brLift, -0.08f, 0.08f, "+0.00;-0.00;0"); _brLength = F("Brows longer", _brLength, 0.7f, 1.3f, "0.00");
            _brThick = F("Brows thicker", _brThick, 0.6f, 1.6f, "0.00"); _brTilt = F("Tail lower", _brTilt, -0.15f, 0.25f, "+0.00;-0.00;0");
            GUILayout.Label("Shape strength (1 = the forge's)", _sHead);
            foreach (var k in ShapeNames)
            {
                float v = _shapeStr.TryGetValue(k, out var x) ? x : 1f, n = F(Pretty(k), v, 0f, 2f, "0.00");
                if (Mathf.Abs(n - v) > 1e-4f) _shapeStr[k] = n;
            }
            if (ch) _faceMkDirty = true;
            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            GUI.enabled = !Busy;
            if (GUILayout.Button("Back to saved", _sBtn, GUILayout.Height(30))) FaceLoadMarkers();
            if (GUILayout.Button("Save markers", _faceMkDirty ? _sSave : _sBtn, GUILayout.Height(30))) Queue(FaceSaveMarkersJob());
            if (GUILayout.Button("Build face", _sBtn, GUILayout.Height(30))) FaceBuild();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Label("Build face: saves the markers, forges the founder again with them and your body's weights (a dry run: the game is unchanged until Post to game), then shows it here (a few minutes).", _sSmall);
        }
    }
}
