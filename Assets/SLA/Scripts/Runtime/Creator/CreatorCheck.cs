using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SLA.Game;
using UnityEngine;

namespace SLA.Creator
{
    // (2026-12-03) The Creator's scripted look (`-slaCreatorCheck <dir>`, in a real window: it photographs the screen). Opens
    // the profile, then: the heat map in the rest pose and a held walk, one brush dab and its undo (nothing saved: the
    // profile is never written), the first-person view, the Points screen, the bones in the carry pose. Writes
    // <dir>/creator_check.txt (RESULT PASS/FAIL) and the frames, then quits.
    // With -slaCreatorCheckPost (Tools/creator.ps1 -Check <dir> -Post, from Build/CharacterCreator): the owner's loop for
    // real, a few minutes. A dab saved, Rig with it (the saved weights must come back inside the mesh), the check's weights
    // taken away again, then Post to game: rig, the graft into the game's founder (installed: as before, the profile has no
    // saved weights again) and the player build. Skipped when the profile has saved weights of the owner's.
    public sealed partial class CreatorMode
    {
        IEnumerator CheckRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder(); var inv = CultureInfo.InvariantCulture; int fails = 0;
            void Check(bool ok, string what) { log.AppendLine((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; }
            IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
            IEnumerator Secs(float sec) { float t0 = Time.time; while (Time.time - t0 < sec) yield return null; }
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                var t = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), t.EncodeToPNG()); Destroy(t);
                log.AppendLine("frame " + name + ".png");
            }
            yield return Frames(20);
            string tuneAtStart = WtPath != null && File.Exists(WtPath) ? WtSha1(File.ReadAllBytes(WtPath)) : "";
            int verts = 0; foreach (var p in _parts) verts += p.mesh.vertexCount;
            log.AppendLine($"profile {_kind}/{_name}: {Path.GetFileName(_modelFile)}, {_parts.Count} parts, {verts} vertices, library built {_libBuilt}, weightsLayer '{_libWeightsLayer}', {_deform.Count} deforming joints");
            Check(_model != null && _parts.Count > 0, "the model loaded");
            Check(_actor != null && _actor.Ok, "the game's poses drive it (stand-ins: " + (_actor != null ? string.Join(" ", _actor.StandIns) : "-") + ")");
            Check(wtOk && wtJoints.Count > 10, "the Weights tab is ready: " + wtJoints.Count + " joints, warn '" + wtWarn + "', the layer in the mesh " + wtInMesh);
            Check(wtMat != null, "the heat-map shader is in the player");
            Check(_root != null && _bash != null, "the project folder and Git bash were found: " + _root);
            // ---- the heat map: rest pose, then a held walk
            _tab = 1; wtJointName = "Thigh.L"; _pose = 0; _poseDirty = true; Focus(1);
            yield return Frames(6); yield return Shot("1_weights_rest_ThighL");
            _pose = 2; _phase = 1.3f; _poseDirty = true; Focus(3);
            yield return Frames(6); yield return Shot("2_weights_walk_ThighL_side");
            // ---- the brush maps a screen click onto the rest mesh (the middle of the screen on the body)
            _pose = 0; _poseDirty = true; Focus(1); yield return Frames(4);
            BakeColliders();
            var hand = FindDeep(_model.transform, "UpperArm.L");
            var aim = hand ? hand.position + (FindDeep(_model.transform, "ForeArm.L").position - hand.position) * 0.5f : _model.transform.position + Vector3.up;
            bool hit = Ray(_cam.ScreenPointToRay(_cam.WorldToScreenPoint(aim)), out var rest, out var world, out _, out var part);
            Check(hit && (CastModelFile.ToUnity(rest.x, rest.y, rest.z) - world).magnitude < 0.02f,
                  string.Format(inv, "a click on the left upper arm lands on the rest mesh: hit {0}, part {1}, rest-to-world {2:0.0} mm", hit, part != null ? part.smr.name : "-", hit ? (CastModelFile.ToUnity(rest.x, rest.y, rest.z) - world).magnitude * 1000f : -1f));
            // ---- one Add dab on UpperArm.L with mirror, then undo: the weights come back exactly; nothing is saved
            if (wtOk && hit)
            {
                var before = WtTake();
                wtJointName = "UpperArm.L"; wtTool = 0; wtStrength = 1f; wtSize = 0.05f; wtMirror = true;
                WtPushUndo(); WtDab(rest);
                int changed = 0; foreach (var w in wtParts) for (int i = 0; i < w.nP; i++) if (w.changed[i]) changed++;
                foreach (var w in wtParts) { if (w.meshDirty) WtApplyMesh(w); if (wtShown && w.colDirty) WtColors(w); }
                _collDirty = true; yield return Frames(4); yield return Shot("3_weights_after_a_dab_UpperArmL");
                Check(changed > 10, "a mirrored Add dab changed " + changed + " points");
                WtUndoRedo(true);
                bool same = true; for (int k = 0; k < wtParts.Count; k++) for (int i = 0; i < before.bw[k].Length; i++) if (before.bw[k][i] != wtParts[k].bw[i] || before.bj[k][i] != wtParts[k].bj[i]) same = false;
                Check(same, "undo gives every weight back exactly");
                wtDirty = false;
            }
            // ---- first person: the founder as another player sees him
            _tab = 2; _pose = 1; _poseDirty = true; SetView(1); _fpPos = new Vector3(0.2f, Player0Eye, 1.9f); _fpYaw = 185f; _fpPitch = 6f;
            yield return Frames(8); yield return Shot("4_first_person_idle");
            _pose = 6; _poseDirty = true; yield return Frames(8); yield return Shot("5_first_person_badge");
            // ---- the Points screen and the bones in the carry pose
            SetView(0); _tab = 0; _ptOn = true; _poseDirty = true; _bonesOn = true; Focus(1);
            yield return Frames(8); yield return Shot("6_points");
            Check(_pts.Count >= 20, _pts.Count + " points read from the profile");
            _ptOn = false; _tab = 2; _pose = 4; _poseDirty = true; Focus(3);
            yield return Frames(8); yield return Shot("7_carry_side_bones");
            _bonesOn = false; _pose = 3; _phase = 0.4f; _poseDirty = true; Focus(1); _tab = 1; wtJointName = "Chest";
            yield return Frames(8); yield return Shot("8_weights_run_Chest");
            // ---- the Face tab (slice 3): the founder's face live, the expressions table (a round trip: the file put back), the markers
            SetTab(FaceTab); yield return Frames(10);
            Check(_faceActor != null && _faceActor.Ok, "Face: the tab shows a posable founder (" + _faceFrom + ")");
            Check(_fset != null && Array.TrueForAll(Moods, m => _fset.Find(m) != null), "Face: the expressions table has the four moods (" + (_fset != null ? _fset.Faces.Count : 0) + " faces, from " + (File.Exists(FacesFile ?? "") ? "faces.json" : "the built-in faces") + ")");
            Check(_autoOk, string.Format(inv, "Face: the forge's fit read from {0}: eyes R {1:0.0} mm / L {2:0.0} mm, hinge {3}", _autoFrom, _eyeR[0] * 1000f, _eyeR[1] * 1000f, _hinge.ToString("0.000")));
            if (_faceActor != null && _fset != null)
            {
                int Sel(string n) { int i = _fset.Faces.FindIndex(f => f.name == n); return i < 0 ? 0 : i; }
                _faceSel = Sel("panic"); yield return Secs(1.2f);
                Check(_faceActor.JawDeg > 6f && _faceActor.MoodWeight(SLA.Game.Expr.Panic) > 0.9f, string.Format(inv, "Face: panic plays (jaw {0:0.0} deg)", _faceActor.JawDeg));
                yield return Shot("10_face_panic");
                _faceSel = Sel("pleased"); yield return Secs(1.2f); yield return Shot("11_face_pleased");
                if (_fset.Find("surprised") != null)
                {
                    _faceSel = Sel("surprised"); yield return Secs(1.2f);
                    Check(_faceActor.FaceOverride == "surprised" && _faceActor.JawDeg > 8f, string.Format(inv, "Face: a face beyond the moods plays (surprised: jaw {0:0.0} deg)", _faceActor.JawDeg));
                    yield return Shot("12_face_surprised");
                }
                _faceSel = Sel("deadpan"); yield return Secs(1.2f);
                float maxBlink = 0; bool shot = false; _faceActor.BlinkNow();
                for (int i = 0; i < 40 && !shot; i++)
                {
                    maxBlink = Mathf.Max(maxBlink, _faceActor.Blink);
                    if (_faceActor.Blink > 0.8f) { yield return Shot("13_face_blink"); shot = true; } else yield return null;
                }
                Check(maxBlink > 0.8f, string.Format(inv, "Face: Blink closes the lids (blink {0:0.00})", maxBlink));
                _faceTalk = true; float maxOpen = 0; float tt = Time.time;
                while (Time.time - tt < 1.5f) { maxOpen = Mathf.Max(maxOpen, _faceActor.MouthOpen); yield return null; }
                yield return Shot("14_face_talking");
                _faceTalk = false;
                Check(maxOpen > 0.1f, string.Format(inv, "Face: Talk moves the mouth (open {0:0.00})", maxOpen));
                // a slider's edit reaches the founder at once (deadpan's jaw), then back
                var dp = _fset.Find("deadpan"); float oldJaw = dp.jaw; dp.jaw = 16f; yield return Secs(1f);
                float jEdit = _faceActor.JawDeg; dp.jaw = oldJaw; yield return Secs(0.6f);
                Check(jEdit > 10f && _faceActor.JawDeg < 3f, string.Format(inv, "Face: an edit plays live (deadpan's jaw 16: {0:0.0} deg; back: {1:0.0})", jEdit, _faceActor.JawDeg));
                // Save faces: the file written and read back the same, then its own bytes back
                string ff = FacesFile; byte[] had = ff != null && File.Exists(ff) ? File.ReadAllBytes(ff) : null;
                bool saved = FaceSaveTable(); FounderActor.FaceSet back = null;
                try { back = FounderActor.FaceSet.Parse(File.ReadAllText(ff)); } catch (Exception) { }
                var pa = back?.Find("panic"); var pb = _fset.Find("panic");
                Check(saved && back != null && back.Faces.Count == _fset.Faces.Count && pa != null && Mathf.Abs(pa.upR - pb.upR) < 0.01f && Mathf.Abs(KeyOf(pa, "mouthOpenModel") - KeyOf(pb, "mouthOpenModel")) < 0.002f,
                      "Face: Save faces writes faces.json and it reads back the same (" + (back != null ? back.Faces.Count : 0) + " faces)");
                try { if (had != null) File.WriteAllBytes(ff, had); else if (ff != null) File.Delete(ff); } catch (Exception e) { Check(false, "Face: putting faces.json back: " + e.Message); }
                FaceLoadTable();
                // the markers: nothing moved = an empty block; one moved eye = its centre in the block (nothing saved)
                _faceBuild = true; _mkSel = 1; yield return Frames(6); yield return Shot("15_face_markers");
                string none = FaceBlockJson(); var keep = _eyeEd[1].d; _eyeEd[1].d = keep + new Vector3(0, 0, 0.002f);
                string moved = FaceBlockJson(); _eyeEd[1].d = keep; _faceMkDirty = false; _faceBuild = false;
                Check((_faceBlock || none == "{}") && moved.Contains("\"L\": {\"centre\""), "Face: the markers make the forge's face block (nothing moved: " + none + "; the left eye up 2 mm: " + moved + ")");
            }
            // ---- the Animate tab (slice 4): the game's motions with their tuning, the new winch and crane, hold poses, a live edit
            SetTab(AnimTab); yield return Frames(6);
            Check(_pset != null && Array.TrueForAll(FounderActor.MotionNames, m => _pset.Motion(m) != null) && _pset.Holds.Count >= 5,
                  "Animate: the poses table has the " + FounderActor.MotionNames.Length + " motions and " + (_pset != null ? _pset.Holds.Count : 0) + " hold poses (from " + (File.Exists(PosesFile ?? "") ? "poses.json" : "the coded motions") + ")");
            if (_faceActor != null && _pset != null)
            {
                var a = _faceActor;
                _animHolds = false; _animMoving = true; _animMotion = Array.IndexOf(FounderActor.MotionNames, "winch"); yield return Secs(1.2f);
                var q1 = a.PoseOf("UpperArm.R"); yield return Secs(0.31f); var q2 = a.PoseOf("UpperArm.R");
                Check(a.WinchWeight > 0.9f && Quaternion.Angle(q1, q2) > 1f, string.Format(inv, "Animate: the winch plays and cranks (weight {0:0.00}, the right arm moved {1:0.0} deg in 0.3 s)", a.WinchWeight, Quaternion.Angle(q1, q2)));
                yield return Shot("16_anim_winch"); { float y0 = _yaw; _yaw = 90f; yield return Frames(3); yield return Shot("16_anim_winch_side"); _yaw = y0; }
                _animMotion = Array.IndexOf(FounderActor.MotionNames, "crane"); yield return Secs(1.2f);
                Check(a.CraneWeight > 0.9f, string.Format(inv, "Animate: the crane's levers play (weight {0:0.00})", a.CraneWeight));
                yield return Shot("17_anim_crane"); { float y0 = _yaw; _yaw = 90f; yield return Frames(3); yield return Shot("17_anim_crane_side"); _yaw = y0; }
                _animMotion = 1; _animMoving = false; _animPhase = 1.3f; yield return Secs(0.8f); yield return Shot("18_anim_walk_held");
                _animMoving = true; _animMotion = 0; yield return Secs(1f);
                var idleDef = _pset.Motion("idle"); var h0 = a.PoseOf("Head"); bool had = idleDef.joints.TryGetValue("Head", out var hv);
                idleDef.joints["Head"] = new Vector3(25, 0, 0); yield return Secs(0.4f);
                float turned = Quaternion.Angle(h0, a.PoseOf("Head"));
                if (had) idleDef.joints["Head"] = hv; else idleDef.joints.Remove("Head");
                Check(turned > 15f, string.Format(inv, "Animate: an edit plays live (idle's head bent 25: {0:0.0} deg)", turned));
                _animHolds = true; int shotN = 19;
                foreach (var hn in new[] { "wave", "salute", "cross_arms", "sit" })
                {
                    int hi = _pset.Holds.FindIndex(x => x.name == hn); if (hi < 0) continue;
                    _animHold = hi; _yaw = hn == "sit" || hn == "cross_arms" ? 120f : 150f; yield return Secs(1.2f);
                    if (hn == "wave") Check(a.HoldWeight > 0.9f, string.Format(inv, "Animate: a hold pose plays (wave: weight {0:0.00})", a.HoldWeight));
                    yield return Shot((shotN++) + "_hold_" + hn);
                }
                _animHold = Mathf.Max(0, _pset.Holds.FindIndex(x => x.name == "wave"));
                SetView(1); _fpPos = new Vector3(0.3f, Player0Eye, 2.1f); _fpYaw = 188f; _fpPitch = 6f; yield return Secs(0.8f); yield return Shot("23_anim_first_person_wave");
                SetView(0);
                // Save poses: written and read back the same, then the file's own bytes back
                string pf = PosesFile; byte[] hadP = pf != null && File.Exists(pf) ? File.ReadAllBytes(pf) : null;
                bool savedP = AnimSave(); FounderActor.PoseSet backP = null;
                try { backP = FounderActor.PoseSet.Parse(File.ReadAllText(pf)); } catch (Exception) { }
                var wa = backP?.Motion("winch"); var wb = _pset.Motion("winch");
                Check(savedP && backP != null && backP.Holds.Count == _pset.Holds.Count && wa != null && wa.wiggle.Count == wb.wiggle.Count && (wa.joints["UpperArm.R"] - wb.joints["UpperArm.R"]).magnitude < 0.01f,
                      "Animate: Save poses writes poses.json and it reads back the same (" + (backP != null ? backP.Motions.Count + " motions, " + backP.Holds.Count + " holds" : "unreadable") + ")");
                try { if (hadP != null) File.WriteAllBytes(pf, hadP); else if (pf != null) File.Delete(pf); } catch (Exception e) { Check(false, "Animate: putting poses.json back: " + e.Message); }
                AnimLoad();
            }
            // ---- Materials, Paint, Shape (slice 5): a live edit each, and Save's round trip with the file's own bytes put back
            SetTab(MatTab); yield return Frames(6);
            Check(_matNames.Count >= 5 && _faceGo != null, "Materials: the tab lists the founder's materials (" + _matNames.Count + ": " + string.Join(" ", _matNames) + ")");
            {
                int onLook = 0, slots = 0; foreach (var m in FounderMaterials()) { if (!m.name.StartsWith("FND_", StringComparison.Ordinal) || m.name.StartsWith("FND_CardPrint", StringComparison.Ordinal)) continue; slots++; if (m.shader && m.shader.name == FounderLook.ShaderName) onLook++; }
                var ho = _faceActor != null ? _faceActor.HeadOccluder : Vector4.zero;
                var cols = _fMesh != null ? _fMesh.colors : null; float aoMin = 1, aoSum = 0; if (cols != null) foreach (var c in cols) { aoMin = Mathf.Min(aoMin, c.r); aoSum += c.r; }
                Check(slots > 10 && onLook == slots && ho.w > 0.12f && ho.w < 0.45f && cols != null && cols.Length > 0 && aoMin < 0.9f,
                      string.Format(inv, "Materials: the game's look in the Creator: {0} of {1} on {2}; head sphere radius {3:0.000} m at height {4:0.00} m; baked AO on the mesh (mean {5:0.00}, min {6:0.00})",
                                    onLook, slots, FounderLook.ShaderName, ho.w, ho.y, cols != null && cols.Length > 0 ? aoSum / cols.Length : 1f, aoMin));
            }
            string mn = _matNames.Find(x => !Tinted.Contains(x) && x.Contains("Shorts")) ?? _matNames.Find(x => !Tinted.Contains(x));
            if (mn != null)
            {
                _matSel = _matNames.IndexOf(mn);
                _pivot = new Vector3(0, 0.95f, 0); _dist = 4.2f; _yaw = 160f; _pitch = 6f;
                _matOv[mn] = new MatDef { c = new Color(0.85f, 0.15f, 0.1f), smooth = 0.6f, metal = 0f, grime = 0.2f }; _matDirty = true; MatApply();
                yield return Frames(6); yield return Shot("24_materials_" + mn);
                bool live = false; foreach (var m in FounderMaterials()) if (MatKey(m) == mn && (m.GetColor("_BaseColor") - new Color(0.85f, 0.15f, 0.1f)).maxColorComponent < 0.01f) live = true;
                Check(live, "Materials: an edit plays live (" + mn + " red)");
                string mf = MatFile; byte[] hadM = mf != null && File.Exists(mf) ? File.ReadAllBytes(mf) : null;
                bool savedM = MatSave(); var backM = MatRead(mf); try { File.Copy(mf, Path.Combine(dir, "saved_materials.json"), true); } catch (Exception) { }
                Check(savedM && backM.TryGetValue(mn, out var bm) && Mathf.Abs(bm.c.r - 0.85f) < 0.002f && Mathf.Abs(bm.smooth - 0.6f) < 0.002f, "Materials: Save writes materials.json and it reads back the same (" + backM.Count + " overrides)");
                try { if (hadM != null) File.WriteAllBytes(mf, hadM); else if (mf != null && File.Exists(mf)) File.Delete(mf); } catch (Exception e) { Check(false, "Materials: putting materials.json back: " + e.Message); }
                MatLoad(); MatApply();
            }
            else Check(false, "Materials: no material to edit");

            SetTab(PaintTab); yield return Frames(6);
            Check(FounderEditable && PaintOk, "Paint: the founder at rest with its paint UVs (" + (_fBase != null ? _fBase.Length : 0) + " points, the second UV set " + (_fUv2 != null ? "there" : "missing") + ")");
            if (PaintOk)
            {
                _pivot = new Vector3(0, 1.3f, 0); _dist = 2.2f; _yaw = 180f; _pitch = 4f; yield return Frames(4);
                bool onChest = FounderRay(_cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0)), out var chest, out _, out _);
                if (!onChest) { _yaw = 0f; yield return Frames(4); onChest = FounderRay(_cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0)), out chest, out _, out _); }
                Check(onChest, string.Format(inv, "Paint: the brush finds the body (at rest {0})", chest.ToString("0.000")));
                if (onChest)
                {
                    int before = 0; foreach (var c in _ppx) if (c.a > 0) before++;
                    _pCol = new Color(0.95f, 0.85f, 0.3f); _pSize = 0.06f; _pStrength = 1f; _pHard = 0.6f; _pMirror = true;
                    _pUndo.Add((Color32[])_ppx.Clone()); PaintDab(chest + new Vector3(0.07f, 0, 0), false); PaintDab(new Vector3(-chest.x - 0.07f, chest.y, chest.z), false);
                    _ptex.SetPixels32(_ppx); _ptex.Apply(false); _pTexDirty = false;
                    int after = 0; foreach (var c in _ppx) if (c.a > 0) after++;
                    Check(after - before > 200, "Paint: a mirrored dab painted " + (after - before) + " texels");
                    yield return Frames(4); yield return Shot("25_paint_dabs");
                    string pngF = PaintFile; byte[] hadPng = pngF != null && File.Exists(pngF) ? File.ReadAllBytes(pngF) : null;
                    bool savedPng = PaintSave(); int backN = 0; try { File.Copy(pngF, Path.Combine(dir, "saved_paint.png"), true); } catch (Exception) { }
                    try { var t = new Texture2D(2, 2); if (t.LoadImage(File.ReadAllBytes(pngF))) foreach (var c in t.GetPixels32()) if (c.a > 0) backN++; Destroy(t); } catch (Exception) { }
                    Check(savedPng && backN >= after, "Paint: Save writes paint/paint.png (" + backN + " painted texels with the gutters)");
                    try { if (hadPng != null) File.WriteAllBytes(pngF, hadPng); else if (pngF != null && File.Exists(pngF)) { File.Delete(pngF); var pd = Path.GetDirectoryName(pngF); if (Directory.GetFileSystemEntries(pd).Length == 0) Directory.Delete(pd); } } catch (Exception e) { Check(false, "Paint: putting paint.png back: " + e.Message); }
                    PaintUndoRedo(true);
                    int undone = 0; foreach (var c in _ppx) if (c.a > 0) undone++;
                    Check(undone == before, "Paint: undo takes the dab away (" + undone + " texels, " + before + " before)");
                    PaintLoad(); PaintBind();
                }
            }

            SetTab(ShapeTab); yield return Frames(6);
            Check(_sUid != null && _sBaseU.Length > 1000, "Shape: the founder's points welded by place (" + (_sBaseU != null ? _sBaseU.Length : 0) + " points from " + (_fBase != null ? _fBase.Length : 0) + ")");
            if (_sUid != null)
            {
                _pivot = new Vector3(0, 1.0f, 0); _dist = 2.6f; _yaw = 90f; _pitch = 4f; yield return Frames(4);
                Vector3 belly = Vector3.zero; bool onBelly = false;
                for (int k = 0; k < 2 && !onBelly; k++) { _yaw = k == 0 ? 180f : 0f; yield return Frames(3); onBelly = FounderRay(_cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0)), out belly, out _, out _); }
                if (onBelly)
                {
                    var off0 = (Vector3[])_sOff.Clone(); _sTool = 1; _sSize = 0.12f; _sMirror = true;
                    for (int i = 0; i < 8; i++) ShapeBrush(belly + new Vector3(0.05f, 0, 0), 0.1f);
                    ShapeWrite(true); _sDirty = true;
                    float most = 0; int moved = 0, onR = 0, onL = 0;
                    for (int u = 0; u < _sOff.Length; u++) { float d = (_sOff[u] - off0[u]).magnitude; if (d > 1e-5f) { moved++; most = Mathf.Max(most, d); if (_sBaseU[u].x > 0.01f) onR++; else if (_sBaseU[u].x < -0.01f) onL++; } }
                    Check(most > 0.005f && most < 0.04f && onR > 0 && onL > 0, string.Format(inv, "Shape: a mirrored inflate moved {0} points ({1} on +x, {2} on -x), the most {3:0.0} mm", moved, onR, onL, most * 1000f));
                    _pivot = new Vector3(0, 1.0f, 0); _dist = 3.4f; _yaw = 90f; yield return Frames(4); yield return Shot("26_shape_inflated_side");
                    _yaw = 160f; yield return Frames(3); yield return Shot("26_shape_inflated_front");
                    string sf = ShapeFile; byte[] hadS = sf != null && File.Exists(sf) ? File.ReadAllBytes(sf) : null;
                    var mine = (Vector3[])_sOff.Clone(); bool savedS = ShapeSave(); try { File.Copy(sf, Path.Combine(dir, "saved_shape.json"), true); } catch (Exception) { }
                    ShapeLoad(); float worst = 0;
                    for (int u = 0; u < mine.Length; u++) worst = Mathf.Max(worst, (mine[u] - _sOff[u]).magnitude);
                    Check(savedS && worst < 1e-5f, string.Format(inv, "Shape: Save writes shape.json and it reads back onto the same points (the worst off by {0:0.000000} m)", worst));
                    try { if (hadS != null) File.WriteAllBytes(sf, hadS); else if (sf != null && File.Exists(sf)) File.Delete(sf); } catch (Exception e) { Check(false, "Shape: putting shape.json back: " + e.Message); }
                    ShapeLoad(); ShapeWrite(true);
                    // grab in the middle, mirror on: the points both sides reach move as far as the hand, not twice
                    var offG = (Vector3[])_sOff.Clone(); _sTool = 0; _sMirror = true;
                    ShapeGrabStart(new Vector3(0f, belly.y, belly.z)); ShapeGrabMove(new Vector3(0f, 0f, 0.02f)); _sGrab = null;
                    float peak = 0; for (int u = 0; u < _sOff.Length; u++) peak = Mathf.Max(peak, (_sOff[u] - offG[u]).magnitude);
                    Check(peak > 0.012f && peak < 0.0205f, string.Format(inv, "Shape: a mirrored grab in the middle moves the surface as far as the hand at most (2 cm: the peak {0:0.0} mm)", peak * 1000f));
                    _sOff = offG; ShapeWrite(true);
                    var vb = _fMesh.vertices; float res = 0; for (int i = 0; i < vb.Length; i++) res = Mathf.Max(res, (vb[i] - _fBase[i] - _sOff[_sUid[i]]).magnitude);
                    Check(res < 1e-6f, "Shape: back to the saved shape");
                }
                else Check(false, "Shape: the brush did not find the body");
            }
            SetTab(2);
            // ---- the owner's loop for real (-slaCreatorCheckPost): save, rig with it, Post to game
            if (Args.Has("-slaCreatorCheckPost"))
            {
                // Points: Save one point where it already is (sla_points.py through the runner), then profile.json's own bytes back
                string profFile = _dir != null ? Path.Combine(_dir, "profile.json") : null;
                if (profFile == null || !File.Exists(profFile) || !_pts.TryGetValue("elbow.L", out var elbow)) Check(false, "Points: no profile or no elbow.L point to save");
                else
                {
                    var profBytes = File.ReadAllBytes(profFile);
                    bool wasPlaced = _ptPlaced.Contains("elbow.L");
                    float tp = Time.realtimeSinceStartup;
                    _ptEdit.Clear(); _ptEdit["elbow.L"] = elbow; PtSave();
                    while (Busy && Time.realtimeSinceStartup - tp < 60f) yield return null;
                    bool placedNow = _ptEdit.Count == 0 && _ptPlaced.Contains("elbow.L") && _pts.TryGetValue("elbow.L", out var back) && (back - elbow).magnitude < 1e-4f;
                    Check(placedNow && _stepWarn.Count == 0, string.Format(inv, "Points: Save ran sla_points.py through the runner in {0:0.0} s; elbow.L came back from profile.json at its place, marked placed by hand (before: {1})", Time.realtimeSinceStartup - tp, wasPlaced ? "already placed" : "guessed"));
                    try { File.WriteAllBytes(profFile, profBytes); File.Delete(Path.Combine(_dir, "build", "points_edit.json")); } catch (Exception e) { Check(false, "Points: putting profile.json back: " + e.Message); }
                    _ptEdit.Clear(); PtLoad();
                    Check(_ptPlaced.Contains("elbow.L") == wasPlaced, "Points: profile.json put back byte for byte");
                }
                string wf = WtPath, hist = wf != null ? Path.Combine(Path.GetDirectoryName(wf), "history") : null;
                if (wf == null || tuneAtStart.Length > 0) log.AppendLine("SKIP the save/rig/post round trip: " + (wf == null ? "no profile folder" : "the profile has saved weights of the owner's, and the check never touches them"));
                else if (!wtOk || !hit) Check(false, "the round trip needs the Weights tab and the arm click");
                else
                {
                    bool histBefore = Directory.Exists(hist);
                    _tab = 1; _pose = 0; _poseDirty = true; wtJointName = "UpperArm.L"; Focus(1); yield return Frames(4);
                    wtTool = 0; wtStrength = 1f; wtSize = 0.05f; wtMirror = true;
                    WtPushUndo(); WtDab(rest);
                    var pts = new List<(int part, int pt, float w)>();
                    for (int k = 0; k < wtParts.Count; k++)
                    {
                        var w = wtParts[k]; if (!w.boneIdx.TryGetValue("UpperArm.L", out int b)) continue;
                        for (int i = 0; i < w.nP; i++) if (w.changed[i]) pts.Add((k, i, WtGet(w.bj, w.bw, i, b)));
                    }
                    foreach (var w in wtParts) if (w.meshDirty) WtApplyMesh(w);
                    bool saved = WtSave();
                    Check(saved && File.Exists(wf), "Save wrote tune/weights.json (" + pts.Count + " painted points)");
                    int rigRc = -99; float t0 = Time.realtimeSinceStartup;
                    Queue(Creator("Rig " + _name + " (check: the saved weights laid on)", "body " + _name + " rig", c => { rigRc = c; if (c == 0) LoadModel(); }));
                    while (Busy && Time.realtimeSinceStartup - t0 < 400f) yield return null;
                    Check(rigRc == 0 && wtInMesh, string.Format(inv, "Rig with the saved weights: exit {0} in {1:0} s; the rigged body carries the saved file (the library's weightsLayer is its sha1): {2}", rigRc, Time.realtimeSinceStartup - t0, wtInMesh));
                    Check(_stepWarn.Count == 0 && _log.Exists(l => l.Contains("voxel weights")) && !_log.Exists(l => l.Contains("voxel weights could not be made")),
                          "the rig from inside the Creator used the voxel weights (vhd.exe), no fallback: " + (_stepWarn.Count > 0 ? _stepWarn[0] : "no warning"));
                    float sumPaint = 0, sumMesh = 0, worst = 0; int nCmp = 0;
                    foreach (var (k, i, wp) in pts)
                    {
                        if (k >= wtParts.Count) continue;
                        var w = wtParts[k]; if (i >= w.nP || !w.boneIdx.TryGetValue("UpperArm.L", out int b)) continue;
                        float wm = WtGet(w.bj, w.bw, i, b); sumPaint += wp; sumMesh += wm; worst = Mathf.Max(worst, Mathf.Abs(wm - wp)); nCmp++;
                    }
                    Check(nCmp > 10 && Mathf.Abs(sumMesh - sumPaint) / nCmp < 0.05f,
                          string.Format(inv, "the painted UpperArm.L weights came back from Blender inside the mesh: {0} points, mean painted {1:0.000}, mean in the mesh {2:0.000}, the worst point off by {3:0.000}", nCmp, sumPaint / Mathf.Max(1, nCmp), sumMesh / Mathf.Max(1, nCmp), worst));
                    wtJointName = "UpperArm.L"; yield return Frames(6); yield return Shot("9_weights_after_rig_with_the_save_UpperArmL");
                    // the check's weights away again (and the history folder, if the save made it)
                    try { File.Delete(wf); if (!histBefore && Directory.Exists(hist)) Directory.Delete(hist, true); }
                    catch (Exception e) { Check(false, "removing the check's weights: " + e.Message); }
                    // Post to game: rig (no saved weights now: the body as before), into the game's founder, build the player
                    _posted = null; float t1 = Time.realtimeSinceStartup;
                    PostToGame();
                    bool started = Busy;
                    while (Busy && Time.realtimeSinceStartup - t1 < 1500f) yield return null;
                    Check(_stepWarn.Count == 0, "Post's steps gave no warning: " + (_stepWarn.Count > 0 ? string.Join(" / ", _stepWarn) : "none"));
                    Check(started && _posted != null, string.Format(inv, "Post to game: rig, the graft into the game's founder and the player build in {0:0} s: {1}", Time.realtimeSinceStartup - t1, _posted != null ? "posted at " + _posted : "NOT posted (" + _status + ")"));
                    Check(!wtInMesh && string.IsNullOrEmpty(_libWeightsLayer) && !File.Exists(wf), "the profile is back as it was: no saved weights, the rig without a layer");
                    log.AppendLine("the steps' log (last 80 lines):");
                    foreach (var l in _log.GetRange(Math.Max(0, _log.Count - 80), Math.Min(80, _log.Count))) log.AppendLine("  | " + l);
                }
            }
            string tuneAtEnd = WtPath != null && File.Exists(WtPath) ? WtSha1(File.ReadAllBytes(WtPath)) : "";
            Check(tuneAtEnd == tuneAtStart, "the profile's saved weights are as they were before the check");
            log.AppendLine(fails == 0 ? "RESULT PASS" : "RESULT FAIL " + fails);
            File.WriteAllText(Path.Combine(dir, "creator_check.txt"), log.ToString());
            Debug.Log("[Creator] check:\n" + log);
            Application.Quit(fails == 0 ? 0 : 1);
        }
        static float Player0Eye => SLA.Game.Player.Eye;
    }
}
