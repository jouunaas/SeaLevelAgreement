using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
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
