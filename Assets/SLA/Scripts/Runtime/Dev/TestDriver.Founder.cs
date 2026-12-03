using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SLA.Game;
using SLA.Net;
using SLA.Sim;
using SLA.UI;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SLA.Dev
{
    // The founder over the real network (Tools/coop.py founder): host + guest + a late joiner, each its own hidden
    // player. Voice is the real voice path (encode, host relay with the speaker stamped, jitter buffer, meter) fed by
    // a synthetic speech fixture instead of a microphone; identities are fixtures (-slaFixtureId) validated by the host
    // after a delay; outfits come from each process's own profile file (-slaProfile). Dev verbs: none.
    public sealed partial class TestDriver
    {
        const sbyte GuestId = 1, LateId = 2;

        /// <summary>A frame from a temporary camera (the player's settings: post, grading) at pos, looking at target.</summary>
        void ShotAt(string name, Vector3 pos, Vector3 target, float fov = 30f, int w = 1600, int h = 900)
        {
            var cam = new GameObject("Test camera").AddComponent<Camera>();
            cam.CopyFrom(P.Cam); cam.enabled = false; cam.fieldOfView = fov; cam.nearClipPlane = 0.03f;
            var d = cam.GetUniversalAdditionalCameraData(); d.renderPostProcessing = true; d.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos));
            Log($"INFO frame {name}: camera {Fmt(pos)} -> {Fmt(target)}");
            Capture.Shot(cam, name, w, h);
            Destroy(cam.gameObject);
        }

        /// <summary>A close-up of a founder's face from in front (fov 22: head and shoulders).</summary>
        void FaceShot(string name, FounderActor f, float dist = 1.15f, float side = 0.25f)
        {
            var eye = f.EyePoint; var fwd = f.transform.forward; var right = f.transform.right;
            ShotAt(name, eye + fwd * dist + right * side + Vector3.up * 0.02f, eye - Vector3.up * 0.12f, 24f);
        }

        /// <summary>A close-up framed on the eyes and brows (FaceShot aims under the eyes, at the mouth).</summary>
        void BrowShot(string name, FounderActor f)
        {
            var eye = f.EyePoint; var fwd = f.transform.forward; var right = f.transform.right;
            ShotAt(name, eye + fwd * 1.3f + right * 0.15f + Vector3.up * 0.1f, eye + Vector3.up * 0.04f, 24f);
        }

        void Say(string sig) => File.WriteAllText(Signal(sig), $"{Time.realtimeSinceStartup:0.000}");
        IEnumerator Await(string sig, float seconds = 60) { yield return WaitFor(() => File.Exists(Signal(sig)), seconds); }

        // ================================================================ host

        IEnumerator FounderHost()
        {
            yield return WaitFor(() => G.Playing && P != null, 20);
            if (!Check("playing", G.Playing && P != null)) yield break;
            Check("prefab_in_build", FounderActor.Available, "Resources/" + FounderActor.PrefabPath);
            Check("host_identity_fixture", Session.Peers.TryGetValue(0, out var hp) && hp.Kind == IdKind.Fixture, hp != null ? $"{hp.Kind} {hp.SteamId}" : "-");
            yield return WaitFor(() => Here >= 2, 60);
            if (!Check("guest_here", Here >= 2, $"{Here} here")) yield break;
            G.Accept(G.T.ContractIndex("dog200"));
            yield return WaitFor(() => G.V.FounderOf(GuestId) != null, 10);
            var f = G.V.FounderOf(GuestId);
            if (!Check("guest_is_a_founder", f && f.Ok, f ? f.Describe() : "no founder for player 1")) yield break;
            {   // the character shader and the head's contact-shadow sphere (SLA/Character, FounderLook; the mesh must be readable for the fit)
                var smr = f.GetComponentInChildren<SkinnedMeshRenderer>(); int onLook = 0, slots = 0;
                if (smr) foreach (var m in smr.sharedMaterials) { if (!m || m.name.StartsWith("FND_CardPrint")) continue; slots++; if (m.shader && m.shader.name == FounderLook.ShaderName) onLook++; }
                var ho = f.HeadOccluder;
                Check("founder_character_look", slots > 10 && onLook == slots && ho.w > 0.12f && ho.w < 0.45f && ho.y > f.transform.position.y + 1.0f,
                      $"{onLook} of {slots} materials on {FounderLook.ShaderName}; head sphere radius {ho.w:0.000} m at height {ho.y - f.transform.position.y:0.00} m");
            }
            var instance = f.GetEntityId();

            // identity: written by the host after validating the guest's (fixture) ticket, never the guest's claim
            yield return WaitFor(() => Session.Peers[GuestId].Kind == IdKind.Fixture, 6);
            var gp = Session.Peers[GuestId];
            Check("guest_identity_validated_by_host", gp.Kind == IdKind.Fixture && gp.SteamId == 76561190000000001UL, $"kind {gp.Kind} id {gp.SteamId} (claim {gp.Claim})");

            // the guest's outfit from its own profile file: palette 1 with the cap
            yield return WaitFor(() => Session.Peers[GuestId].Look.Palette == 1, 6);
            var want = Wardrobe.FromPalette(1, "cap");
            Check("guest_outfit_replicated", gp.Look.Palette == 1 && gp.Look.Body.Equals(want.Body) && gp.Look.Polo.Equals(want.Polo) && gp.Look.Hat == "cap", gp.Look.ToString());
            yield return null;
            bool capForged = PropLibrary.Has("Hat_Cap");
            Check("guest_hat_on_founder", f.HatId == (capForged ? "cap" : "none") && f.HeadbandHidden == (capForged && Wardrobe.Hat("cap").hideHeadband),
                  $"hat {f.HatId} (cap forged {capForged}) headband {(f.HeadbandHidden ? "hidden" : "on")}");

            // blinks: on each player's own clock
            int b0 = f.Blinks; float t0 = Time.time;
            yield return new WaitForSecondsRealtime(7f);
            Check("guest_founder_blinks", f.Blinks - b0 >= 1 && f.Blinks - b0 <= 5, $"{f.Blinks - b0} blinks in {Time.time - t0:0.0} s");

            // the guest walks in front of the host and talks (V held) for 3 s, then stops
            Face(f.EyePoint);
            Say("talk.go");
            yield return Await("talk.on", 20);
            float maxOpen = 0, maxJaw = 0; int frames = 0; bool shot = false;
            float until = Time.realtimeSinceStartup + 6f;
            while (!File.Exists(Signal("talk.off")) && Time.realtimeSinceStartup < until)
            {
                maxOpen = Mathf.Max(maxOpen, f.MouthOpen); maxJaw = Mathf.Max(maxJaw, f.JawDeg); frames++;
                if (!shot && f.MouthOpen > 0.3f) { FaceShot("founder_talking_close", f); shot = true; }
                yield return null;
            }
            Log($"INFO voice: received {VoiceChat.I.ReceivedFrames} frames from the relay, metered {VoiceChat.MeteredSamples(GuestId)} samples on the {VoiceChat.I.MeterPath}");
            Check("guest_mouth_follows_voice", maxOpen > 0.25f && maxJaw > 4f, $"mouth max {maxOpen:0.00}, jaw max {maxJaw:0.0} deg over {frames} frames; {VoiceChat.I.ReceivedFrames} voice frames received");
            yield return new WaitForSecondsRealtime(0.9f);
            Check("mouth_closes_in_silence", f.MouthOpen < 0.01f && f.JawDeg < 1.0f, $"0.9 s after V released: mouth {f.MouthOpen:0.000} jaw {f.JawDeg:0.00}");
            Check("no_double_driving", f.DoubleDriven == 0, $"{f.DoubleDriven} frames with two speech sources");
            Log("INFO " + f.Describe());

            // expressions 1-4 while talking: each shows up on the host
            Say("emote.go");
            var seen = new HashSet<Expr>(); float squintTalk = 0, smileTalk = 0;
            until = Time.realtimeSinceStartup + 18f;
            int shots = 0;
            while (!File.Exists(Signal("emote.done")) && Time.realtimeSinceStartup < until)
            {
                if (f.MoodWeight(f.Expression) > 0.9f && seen.Add(f.Expression))
                {
                    FaceShot("founder_expr_" + f.Expression.ToString().ToLowerInvariant(), f, 1.0f, 0.18f); shots++;
                    Log("INFO " + f.Describe());
                }
                if (f.Expression == Expr.Suspicious && f.MouthOpen > 0.2f) squintTalk = Mathf.Max(squintTalk, f.MouthOpen);
                if (f.Expression == Expr.Pleased && f.MouthOpen > 0.2f) smileTalk = Mathf.Max(smileTalk, f.MouthOpen);
                yield return null;
            }
            Check("expressions_replicated", seen.Count == 4, "seen " + string.Join(", ", seen));
            Check("talks_while_squinting", squintTalk > 0.2f, $"mouth {squintTalk:0.00} while suspicious (the lids keep the squint)");
            Check("talks_while_smiling", smileTalk > 0.2f, $"mouth {smileTalk:0.00} while pleased");

            // muting a crewmate (pause menu, VOICE): their voice stops here, and so does their mouth
            yield return Await("preview.talk", 15);
            VoiceChat.SetMuted(GuestId, true);
            yield return new WaitForSecondsRealtime(0.5f);
            float mutedMax = 0; long fed0 = VoiceChat.MeteredSamples(GuestId);
            until = Time.realtimeSinceStartup + 6f;
            while (!File.Exists(Signal("preview.quiet")) && Time.realtimeSinceStartup < until) { mutedMax = Mathf.Max(mutedMax, f.MouthOpen); yield return null; }
            VoiceChat.SetMuted(GuestId, false);
            Check("muted_crewmate_is_silent", mutedMax < 0.05f && File.Exists(Signal("preview.quiet")),
                  $"mouth max {mutedMax:0.000} while the guest talked muted; metered samples {VoiceChat.MeteredSamples(GuestId) - fed0}");

            // a new outfit mid-session: the same founder, the face carries on
            int blinksBefore = f.Blinks;
            Say("outfit.go");
            yield return WaitFor(() => Session.Peers[GuestId].Look.Palette == 3, 10);
            yield return null; yield return null;
            var f2 = G.V.FounderOf(GuestId);
            var want3 = Wardrobe.FromPalette(3, "beanie");
            bool beanie = PropLibrary.Has("Hat_Beanie");
            Check("outfit_swapped_in_place", f2 == f && f2.GetEntityId() == instance && f2.Outfit.Body.Equals(want3.Body) && f2.Outfit.Polo.Equals(want3.Polo) && f2.HatId == (beanie ? "beanie" : "none"),
                  $"same instance {f2 == f}, {f2.Outfit}, hat shown {f2.HatId}, blinks {blinksBefore} -> {f2.Blinks}");
            yield return new WaitForSecondsRealtime(1f);
            FaceShot("founder_new_outfit", f, 2.6f, 0.9f);

            // the badge held out: the host sees it presented, the card printed with the guest's (fixture) name
            Say("badge.go");
            yield return WaitFor(() => f.PresentAmount > 0.95f, 10);
            var card = Identity.For(GuestId);
            Check("badge_presented", f.PresentAmount > 0.95f, f.Describe());
            Check("badge_card_name", card.Kind == IdKind.Fixture && card.Name.StartsWith("Maximiliana") && UI.BadgePrinter.Printed > 0,
                  $"card '{card.Name}' ({card.Kind}, portrait {(card.Portrait ? "yes" : "pending")}), {UI.BadgePrinter.Printed} printed");
            yield return new WaitForSecondsRealtime(2.2f);   // the portrait arrives after its delay: reprinted
            FaceShot("founder_badge_presented", f, 1.5f, 0.35f);
            ShotAt("founder_badge_card_close", f.CardPoint + f.CardNormal * 0.32f + Vector3.up * 0.02f, f.CardPoint, 30f, 900, 900);
            yield return Await("badge.done", 15);

            // the scan at the terminal: the guest becomes the operator on the order; a second scan changes nothing
            int money = G.W.Money; int clock = 0, repeat = 0;
            System.Action<MEvent> count = e => { if (e.Kind == EventKind.ClockIn) { if (e.A == 1) clock++; else repeat++; } };
            G.EventSeen += count;
            Say("scan.go");
            yield return WaitFor(() => G.W.Operator == GuestId, 40);
            yield return Await("scan.done", 15);
            G.EventSeen -= count;
            Check("guest_clocked_in", G.W.Operator == GuestId && G.W.OperatorName == G.NameOf(GuestId) && clock == 1,
                  $"operator {G.W.Operator} '{G.W.OperatorName}' (want '{G.NameOf(GuestId)}'), clock-ins {clock}, repeats {repeat}");
            Check("repeat_scans_harmless", repeat >= 1 && G.W.Operator == GuestId && clock == 1, $"{repeat} repeat scans, still operator {G.W.Operator}");
            Check("scan_pays_nothing", G.W.Money == money, $"money {money} -> {G.W.Money}");
            Face(G.L.OnFloat(G.L.Terminal, G.W.FloatY) + Vector3.up * 1.2f);
            yield return null;
            Shot("terminal_operator", true);
            G.OpenTerminal(); G.Hud.Tab = 0;                    // the terminal's own screen names the operator too
            yield return new WaitForSecondsRealtime(0.4f);
            Shot("terminal_screen_operator", true);
            G.CloseTerminal();

            // a late joiner: sees the guest's outfit and the operator at once
            Say("late.go");
            yield return WaitFor(() => Here >= 3, 60);
            if (!Check("late_here", Here >= 3, $"{Here} here")) yield break;
            yield return WaitFor(() => G.V.FounderOf(LateId) != null, 10);
            var fl = G.V.FounderOf(LateId);
            yield return WaitFor(() => Session.Peers[LateId].Look.Hat == "fedora_xl", 6);
            Check("unknown_hat_is_bare_head", fl && fl.HatId == "none" && Session.Peers[LateId].Look.Hat == "fedora_xl",
                  $"late's hat id '{Session.Peers[LateId].Look.Hat}' shown as {(fl ? fl.HatId : "-")}");
            // staggered blinks: two founders never share a blink clock
            var bt = new List<float>[] { new(), new() }; int lb = fl.Blinks, gb = f.Blinks;
            until = Time.realtimeSinceStartup + 9f;
            while (Time.realtimeSinceStartup < until)
            {
                if (fl.Blinks != lb) { lb = fl.Blinks; bt[0].Add(Time.time); }
                if (f.Blinks != gb) { gb = f.Blinks; bt[1].Add(Time.time); }
                yield return null;
            }
            int together = bt[0].Count(a => bt[1].Any(b => Mathf.Abs(a - b) < 0.05f));
            Check("blinks_staggered", bt[0].Count >= 1 && bt[1].Count >= 1 && together < Mathf.Max(bt[0].Count, bt[1].Count),
                  $"late {bt[0].Count} blinks, guest {bt[1].Count}, simultaneous {together}");

            // both show badges to each other; the late one looks at the guest's card
            Say("both.go");
            yield return WaitFor(() => f.PresentAmount > 0.9f && fl.PresentAmount > 0.9f, 25);
            Check("two_badges_out", f.PresentAmount > 0.9f && fl.PresentAmount > 0.9f, $"guest {f.PresentAmount:0.00}, late {fl.PresentAmount:0.00} (seen on the host from the replicated flag)");
            yield return WaitFor(() => fl.Attention == "badge:" + GuestId || f.Attention == "badge:" + LateId, 6);
            Check("eyes_go_to_a_presented_badge", fl.Attention.StartsWith("badge:") || f.Attention.StartsWith("badge:"),
                  $"late attends '{fl.Attention}' eyes {fl.EyeYaw:0.0}, guest attends '{f.Attention}' eyes {f.EyeYaw:0.0}");
            var mid = (f.EyePoint + fl.EyePoint) / 2;
            var side = Vector3.Cross(fl.EyePoint - f.EyePoint, Vector3.up).normalized;
            if (Vector3.Dot(side, P.Cam.transform.position - mid) < 0) side = -side;
            ShotAt("two_founders_badges", mid + side * 2.6f + Vector3.up * 0.15f, mid - Vector3.up * 0.45f, 38f);
            Log("INFO guest " + f.Describe());
            Log("INFO late " + fl.Describe());
            Say("both.shot");                                   // the two lower their badges
            yield return Await("both.done", 20);

            // two talking at once: each mouth follows its own speaker, none is driven twice; eyes go to the one talking
            Say("overlap.go");
            float gmax = 0, lmax = 0, eyeMax = 0; string heard = "";
            int dg = f.DoubleDriven, dl = fl.DoubleDriven, both = 0;
            until = Time.realtimeSinceStartup + 12f;
            while (!(File.Exists(Signal("overlap.guest")) && File.Exists(Signal("overlap.late"))) && Time.realtimeSinceStartup < until)
            {
                gmax = Mathf.Max(gmax, f.MouthOpen); lmax = Mathf.Max(lmax, fl.MouthOpen);
                if (f.MouthOpen > 0.15f && fl.MouthOpen > 0.15f) both++;
                eyeMax = Mathf.Max(eyeMax, Mathf.Abs(f.EyeYaw), Mathf.Abs(fl.EyeYaw));
                if (heard == "" && (fl.Attention == "speaker:" + GuestId || f.Attention == "speaker:" + LateId)) heard = $"late '{fl.Attention}', guest '{f.Attention}'";
                yield return null;
            }
            Check("talk_over_each_other", gmax > 0.2f && lmax > 0.2f && both > 5 && f.DoubleDriven == dg && fl.DoubleDriven == dl,
                  $"guest mouth max {gmax:0.00}, late {lmax:0.00}, {both} frames both open, double driving {f.DoubleDriven - dg}/{fl.DoubleDriven - dl}");
            Check("eyes_go_to_a_speaker", heard != "", heard == "" ? $"late '{fl.Attention}', guest '{f.Attention}'" : heard);
            Check("gaze_within_limits", eyeMax <= 34.5f, $"largest eye turn {eyeMax:0.0} deg (clamp 34)");

            // the wardrobe: every palette and hat on local founders in harbour light
            yield return Lineup();

            // reconnect: the guest's process ends; a new one with the same participant id and profile file joins
            Say("rejoin.go");
            yield return WaitFor(() => !Session.Peers[GuestId].Here && G.V.FounderOf(GuestId) == null, 30);   // the view drops the avatar on its next update
            Check("guest_left", !Session.Peers[GuestId].Here && G.V.FounderOf(GuestId) == null, $"here {Session.Peers[GuestId].Here}, founder {(G.V.FounderOf(GuestId) ? "still drawn" : "gone")}");
            yield return Await("rejoin.done", 120);
            yield return WaitFor(() => G.V.FounderOf(GuestId) != null && Session.Peers[GuestId].Kind == IdKind.Fixture, 10);
            var fr = G.V.FounderOf(GuestId);
            var wantR = Wardrobe.FromPalette(3, "beanie");
            Check("rejoin_restores_outfit", fr && fr.Outfit.Body.Equals(wantR.Body) && fr.Outfit.Polo.Equals(wantR.Polo) && fr.Outfit.Hat == "beanie" && fr.HatId == (PropLibrary.Has("Hat_Beanie") ? "beanie" : "none"),
                  fr ? fr.Outfit + " shown " + fr.HatId : "no founder after the rejoin");
            Check("rejoin_revalidated", Session.Peers[GuestId].Kind == IdKind.Fixture && Session.Peers[GuestId].SteamId == 76561190000000001UL, $"{Session.Peers[GuestId].Kind} {Session.Peers[GuestId].SteamId}");
            if (fr) FaceShot("founder_rejoined_beanie", fr, 1.5f, 0.45f);
            Say("host.done");
            yield return Await("late.done", 30);
            yield return Await("rejoin.end", 20);
        }

        /// <summary>Four local founders on the deck, one per palette, each with a different hat (the last an id nobody has).</summary>
        IEnumerator Lineup()
        {
            var root = new GameObject("Lineup").transform;
            // the direction with all four on the deck and nothing between them and the camera (the terminal hid two)
            Vector3 fwd = P.transform.forward, me = P.transform.position; int best = -1;
            for (int k = 0; k < 16; k++)
            {
                var d = Quaternion.Euler(0, k * 22.5f, 0) * Vector3.forward;
                var r = Vector3.Cross(Vector3.up, d);
                var bp = me + d * 3.2f;
                var cam = bp - d * 2.8f + Vector3.up * 1.35f;
                int ok = 0;
                for (int i = 0; i < 4; i++)
                {
                    var pos = bp + r * ((i - 1.5f) * 1.05f);
                    bool deck = Physics.Raycast(pos + Vector3.up * 1.5f, Vector3.down, out var hit, 3f) && Mathf.Abs(hit.point.y - me.y) < 0.25f;
                    if (deck && !Physics.Linecast(cam, pos + Vector3.up * 1.45f) && !Physics.Linecast(cam, pos + Vector3.up * 0.5f)) ok++;
                }
                if (ok > best) { best = ok; fwd = d; }
            }
            fwd.y = 0; fwd.Normalize();
            var right = Vector3.Cross(Vector3.up, fwd);
            var basePos = me + fwd * 3.2f;
            Log($"INFO lineup: {best} of 4 places clear and on the deck, facing {Quaternion.LookRotation(fwd).eulerAngles.y:0} deg");
            string[] hats = { "none", "beanie", "cap", "fedora_xl" };
            var actors = new List<FounderActor>();
            for (int i = 0; i < 4; i++)
            {
                var a = FounderActor.Spawn(root, 40 + i, "Lineup " + i);
                a.transform.SetPositionAndRotation(basePos + right * ((i - 1.5f) * 1.05f), Quaternion.LookRotation(-fwd));
                a.SetOutfit(Wardrobe.FromPalette(i, hats[i]));
                a.Expression = (Expr)i;
                actors.Add(a);
            }
            for (int k = 0; k < 40; k++) { foreach (var a in actors) { a.Attend(P.Cam.transform.position, "camera", 2); a.Tick(Time.deltaTime); } yield return null; }
            Check("lineup_hats", actors[0].HatId == "none" && actors[3].HatId == "none" &&
                  actors[1].HatId == (PropLibrary.Has("Hat_Beanie") ? "beanie" : "none") && actors[2].HatId == (PropLibrary.Has("Hat_Cap") ? "cap" : "none"),
                  string.Join(", ", actors.Select(a => a.HatId)));
            ShotAt("founder_wardrobe_lineup", basePos - fwd * 2.8f + Vector3.up * 1.35f, basePos + Vector3.up * 0.95f, 46f);
            ShotAt("founder_harbour_light", basePos - fwd * 6.5f + right * 3.5f + Vector3.up * 2.2f, basePos + Vector3.up * 0.9f, 40f);
            yield return FounderFaceAndMotion(actors[3], actors[2], actors[0]);
            Destroy(root.gameObject);
        }

        /// <summary>(2026-12-03) The brows and the mouth, then the springs and the head following the eyes, on a lineup founder
        /// ticked by hand at 60 Hz (deterministic: no frame times in it).</summary>
        IEnumerator FounderFaceAndMotion(FounderActor a, FounderActor capped, FounderActor shot)
        {
            const float dt = 1f / 60f;
            var smr = a.GetComponentInChildren<SkinnedMeshRenderer>(); var mesh = smr ? smr.sharedMesh : null;
            int browShapes = 0;
            if (mesh) for (int i = 0; i < mesh.blendShapeCount; i++) if (mesh.GetBlendShapeName(i).StartsWith("brow")) browShapes++;
            var mats = smr ? smr.sharedMaterials.Where(m => m).Select(m => m.name).ToArray() : new string[0];
            bool browMat = mats.Any(n => n.StartsWith("FND_Brow")), gumMat = mats.Any(n => n.StartsWith("FND_Gum"));
            bool joints = a.Joint("Mic") && a.Joint("Belly") && System.Array.IndexOf(a.StandIns, "Mic") < 0 && System.Array.IndexOf(a.StandIns, "Belly") < 0;
            bool man = FounderActor.Rig?.brows?.L?.low != null && FounderActor.Rig.brows.L.low.Length == 3;
            Check("founder_brows_gum_joints", browShapes == 6 && browMat && gumMat && joints && man,
                  $"{browShapes} brow shapes; FND_Brow {browMat}, FND_Gum {gumMat}; Mic and Belly joints {(joints ? "in the rig" : "missing")}; manifest brows {man}");

            // every face of the table (and the coded moods) and a blink in each: the brows never sink under the upper lids
            var names = new List<string>();
            if (FounderActor.Faces != null) foreach (var fd in FounderActor.Faces.Faces) names.Add(fd.name);
            foreach (var n in new[] { "deadpan", "pleased", "suspicious", "panic" }) if (!names.Contains(n)) names.Add(n);
            var look = a.EyePoint + a.transform.forward * 3f;
            a.Velocity = Vector3.zero;
            float worst = 99f; string worstAt = "-";
            foreach (var n in names)
            {
                a.FaceOverride = n;
                for (int k = 0; k < 40; k++) { a.Attend(look, "camera", 2); a.Tick(dt); if (a.BrowMargin < worst) { worst = a.BrowMargin; worstAt = n; } }
                a.BlinkNow();
                for (int k = 0; k < 12; k++) { a.Attend(look, "camera", 2); a.Tick(dt); if (a.BrowMargin < worst) { worst = a.BrowMargin; worstAt = n + " (blink)"; } }
            }
            Check("founder_brows_clear_lids", worst >= 2f && names.Count >= 4,
                  $"the brows' lower edge stays {worst:0.0} deg or more above the upper lids' edge (closest: {worstAt}) over {names.Count} faces and their blinks");
            a.FaceOverride = null;
            foreach (var n in new[] { "surprised", "angry", "sad", "happy", "panic" })   // on the row's other end: a clear view
            {
                shot.FaceOverride = n;
                for (int k = 0; k < 45; k++) { shot.Attend(P.Cam.transform.position, "camera", 2); shot.Tick(dt); }
                yield return null;   // skinning runs once a frame: a shot between hand ticks would show the last frame's pose
                BrowShot("founder_brows_" + n, shot);
            }
            shot.FaceOverride = null;
            capped.FaceOverride = "surprised";
            for (int k = 0; k < 45; k++) { capped.Attend(P.Cam.transform.position, "camera", 2); capped.Tick(dt); }
            yield return null;
            BrowShot("founder_brows_cap_surprised", capped);
            capped.FaceOverride = null;

            // (2026-12-03, the premium pass) the look's data, then the eyes close up (into the shot's camera, to the side,
            // mid-blink, wide open) and the polo's knit
            {
                var smr0 = shot.GetComponentInChildren<SkinnedMeshRenderer>(); var mesh0 = smr0 ? smr0.sharedMesh : null;
                int lash = 0, blush = 0, inner = 0;
                if (mesh0 && mesh0.isReadable) foreach (var c in mesh0.colors) { if (c.g < 0.5f) lash++; if (c.b < 0.7f) blush++; if (c.a < 0.5f) inner++; }   // (stored inverted)
                var bare = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
                bool gate = shot.FaceMasks && !FounderActor.HasFaceMasks(bare); UnityEngine.Object.Destroy(bare);
                Material Mat(string n) => smr0 ? smr0.sharedMaterials.FirstOrDefault(m => m && m.name.StartsWith(n)) : null;
                var iris = Mat("FND_Iris"); var skin = Mat("FND_Skin"); var polo = Mat("FND_Polo");
                bool lookMats = iris && iris.GetFloat("_EyePart") == 2 && iris.GetFloat("_IrisDetail") > 0 && iris.GetFloat("_Catch") > 0 &&
                            skin && skin.GetFloat("_Lash") > 0 && polo && polo.GetFloat("_Weave") > 0;
                shot.FaceOverride = null;
                for (int k = 0; k < 30; k++) { shot.Attend(P.Cam.transform.position, "camera", 2); shot.Tick(dt); }
                var open = shot.LidEdges; var pushed = shot.EyePushed;
                shot.BlinkNow();
                for (int k = 0; k < 5; k++) { shot.Attend(P.Cam.transform.position, "camera", 2); shot.Tick(dt); }
                var mid = shot.LidEdges;
                for (int k = 0; k < 20; k++) { shot.Attend(P.Cam.transform.position, "camera", 2); shot.Tick(dt); }
                Check("founder_premium_look", lookMats && gate && shot.MouthPushed.w > 0.1f && lash > 60 && blush > 40 && inner > 10 && pushed.w > 0.08f && pushed.w < 0.14f &&
                      open.x - open.y > 20f && mid.x - mid.y < open.x - open.y - 30f,
                      $"materials {(lookMats ? "set" : "missing")}; masks on this body {shot.FaceMasks}, gate {gate}; mouth pushed {shot.MouthPushed.w:0.000} m; lash line {lash}, cheek {blush} and inner-lip {inner} vertices; eye radius pushed {pushed.w:0.000} m; " +
                      $"the right lids' edges open {open.x:0.0}/{open.y:0.0} deg, mid-blink {mid.x:0.0}/{mid.y:0.0}");
            }
            var hats = capped.HatSocket ? capped.HatSocket.GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials).Where(m => m).ToArray() : new Material[0];
            Check("founder_hat_on_look", hats.Length > 0 && hats.All(m => m.shader && m.shader.name == FounderLook.ShaderName),
                  $"{hats.Length} hat materials, on {string.Join(", ", hats.Select(m => m.shader ? m.shader.name : "-").Distinct())}");
            foreach (var (n, face, aside, blinkAt) in new[] { ("front", "", 0f, -1), ("side", "", 1.2f, -1), ("blink", "", 0f, 4), ("surprised", "surprised", 0f, -1) })
            {
                shot.FaceOverride = face == "" ? null : face;
                var eye = shot.EyePoint; var sf = shot.transform.forward; var sr = shot.transform.right;
                var cam = eye + sf * 0.95f + sr * 0.08f + Vector3.up * 0.06f;
                var lookAt = aside == 0 ? cam : eye + sf * 1.2f + sr * aside;
                for (int k = 0; k < 45; k++) { shot.Attend(lookAt, "camera", 2); shot.Tick(dt); }
                if (blinkAt >= 0) { shot.BlinkNow(); for (int k = 0; k < blinkAt; k++) { shot.Attend(lookAt, "camera", 2); shot.Tick(dt); } }
                yield return null;
                ShotAt("founder_eyes_" + n, cam, eye + Vector3.up * 0.02f, 24f);
                yield return null;   // (a blink would finish in the next hand ticks; the frame is taken)
            }
            shot.FaceOverride = null;
            {
                var sp = shot.transform.position; var sf = shot.transform.forward; var sr = shot.transform.right;
                for (int k = 0; k < 20; k++) { shot.Attend(P.Cam.transform.position, "camera", 2); shot.Tick(dt); }
                yield return null;
                ShotAt("founder_cloth_close", sp + sf * 0.85f + sr * 0.25f + Vector3.up * 1.05f, sp + Vector3.up * 1.0f, 30f);
            }
            yield return null;

            // the eyes lead: a target 50 degrees to the side; the eyes are there first, the head follows a beat later on a spring
            var eye0 = a.EyePoint; var fw = a.transform.forward;
            for (int k = 0; k < 60; k++) { a.Attend(eye0 + fw * 3f, "camera", 2); a.Tick(dt); }
            var side = Quaternion.AngleAxis(50f, Vector3.up) * fw;
            var hy = new List<float>(); var ey = new List<float>();
            for (int k = 0; k < 90; k++) { a.Attend(eye0 + side * 3f, "camera", 2); a.Tick(dt); hy.Add(a.HeadYaw); ey.Add(a.EyeYaw); }
            float fin = hy.Skip(80).Average(), peak = hy.Max(v => Mathf.Abs(v));
            int settle = hy.FindLastIndex(v => Mathf.Abs(v - fin) > 1.5f) + 1;
            bool lead = Mathf.Abs(ey[4]) > 10f && Mathf.Abs(hy[4]) < 0.3f * Mathf.Abs(ey[4]);
            float over = Mathf.Abs(fin) > 1f ? peak / Mathf.Abs(fin) - 1f : 0f;
            Check("founder_eyes_lead_head_settles", lead && over > 0.01f && over < 0.3f && settle * dt < 1.2f,
                  $"at 83 ms the eyes {ey[4]:0.0} deg, the head {hy[4]:0.0}; the head overshoots {over * 100f:0}% (peak {peak:0.0}, final {fin:0.0}) and is within 1.5 deg after {settle * dt:0.00} s");

            // walk, run, stop: the belly and the mic swing, breathing gets harder, the stop tips the body forward and it settles
            float bellyMove = 0, micMove = 0;
            void Run(Vector3 v, int frames) { a.Velocity = v; for (int k = 0; k < frames; k++) { a.Attend(eye0 + fw * 3f, "camera", 2); a.Tick(dt); bellyMove = Mathf.Max(bellyMove, Mathf.Abs(a.BellyDeg)); micMove = Mathf.Max(micMove, a.MicSwing); } }
            Run(fw * 2.4f, 60);
            Run(fw * 5.0f, 180);
            float exert = a.Exertion;
            a.Velocity = Vector3.zero;
            float leanPeak = 0; var leanT = new List<float>(); bool finite = true;
            var cpos = a.transform.position - a.transform.right * 2.8f + Vector3.up * 1.6f;   // the row's open end, over the rail
            int[] at = { 0, 6, 12, 18, 27, 40 };
            for (int k = 0; k < 150; k++)
            {
                a.Attend(eye0 + fw * 3f, "camera", 2); a.Tick(dt);
                leanPeak = Mathf.Max(leanPeak, a.Lean); leanT.Add(a.Lean);
                finite &= float.IsFinite(a.Lean) && float.IsFinite(a.MicSwing) && float.IsFinite(a.BellyDeg) && float.IsFinite(a.ReelDeg) && float.IsFinite(a.Twist);
                if (System.Array.IndexOf(at, k) >= 0) { yield return null; ShotAt($"founder_motion_stop_{k:00}", cpos, a.transform.position + Vector3.up * 0.85f, 40f, 800, 900); }
            }
            int leanSettle = leanT.FindLastIndex(v => Mathf.Abs(v) > 0.5f) + 1;
            float micRest = 0, bellyStep = 0, prevB = a.BellyDeg;
            for (int k = 0; k < 60; k++)
            {
                a.Attend(eye0 + fw * 3f, "camera", 2); a.Tick(dt);
                micRest = Mathf.Max(micRest, a.MicSwing); bellyStep = Mathf.Max(bellyStep, Mathf.Abs(a.BellyDeg - prevB)); prevB = a.BellyDeg;
            }
            // the game's case: the body really moves (5 m/s) and frames are uneven (50, 72, 60 Hz in turn); the springs must
            // read the same as at a steady 60 Hz, and be still again after the stop
            var home = a.transform.position; float[] dts = { 1f / 50f, 1f / 72f, 1f / 60f };
            float micJit = 0, bellyJit = 0, micJitRest = 0;
            a.Velocity = fw * 5f;
            for (int k = 0; k < 150; k++)
            {
                float d = dts[k % 3]; a.transform.position += a.Velocity * d;
                a.Attend(a.EyePoint + fw * 3f, "camera", 2); a.Tick(d);
                if (k >= 60) { micJit = Mathf.Max(micJit, a.MicSwing); bellyJit = Mathf.Max(bellyJit, Mathf.Abs(a.BellyDeg)); }
                finite &= float.IsFinite(a.MicSwing) && float.IsFinite(a.BellyDeg);
            }
            a.Velocity = Vector3.zero;
            for (int k = 0; k < 150; k++) { float d = dts[k % 3]; a.Attend(a.EyePoint + fw * 3f, "camera", 2); a.Tick(d); if (k >= 90) micJitRest = Mathf.Max(micJitRest, a.MicSwing); }
            a.transform.position = home;
            Check("founder_springs_uneven_frames", finite && micJit < micMove * 1.4f + 1f && bellyJit < bellyMove * 1.4f + 0.5f && micJit > 0.3f && micJitRest < 0.3f,
                  $"moving at 5 m/s with 20/14/17 ms frames: mic up to {micJit:0.0} deg, belly {bellyJit:0.0} (steady 60 Hz: {micMove:0.0}, {bellyMove:0.0}); 1.5 s after the stop the mic {micJitRest:0.00} deg");
            Check("founder_secondary_motion", finite && leanPeak > 2f && leanPeak < 10f && leanSettle * dt < 1.8f && bellyMove > 0.3f && micMove > 0.3f && micRest < 0.3f && bellyStep < 0.2f && exert > 0.5f,
                  $"stop lean peak {leanPeak:0.0} deg, under 0.5 after {leanSettle * dt:0.00} s; belly up to {bellyMove:0.0} deg and mic {micMove:0.0} deg on the move; at rest mic {micRest:0.00} deg, belly step {bellyStep:0.000} deg/frame; exertion after a 3 s run {exert:0.00}; all finite {finite}");
        }

        // ================================================================ guest

        IEnumerator FounderGuest()
        {
            yield return Joined(GuestId);
            if (_failed) yield break;
            Check("own_outfit_from_profile", Session.LocalLook.Palette == 1 && Session.LocalLook.Hat == "cap", Session.LocalLook.ToString());
            yield return StandBefore(0, 2.1f);
            yield return Await("talk.go", 60);
            VoiceChat.TestPtt = true; Say("talk.on");
            float until = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < until) yield return null;
            VoiceChat.TestPtt = false; Say("talk.off");
            Check("guest_transmitted", VoiceChat.I.SentFrames > 40, $"{VoiceChat.I.SentFrames} frames sent while V was held");
            int sent = VoiceChat.I.SentFrames;
            yield return new WaitForSecondsRealtime(1f);
            Check("nothing_sent_without_ptt", VoiceChat.I.SentFrames == sent, $"{VoiceChat.I.SentFrames - sent} frames after V was released");
            // the pause menu's other mic modes: mic off sends nothing even with V held; open mic sends on the voice alone
            VoiceChat.MicMode = VoiceChat.Mode.Off; VoiceChat.TestPtt = true; sent = VoiceChat.I.SentFrames;
            yield return new WaitForSecondsRealtime(1f);
            Check("mic_off_sends_nothing", VoiceChat.I.SentFrames == sent, $"{VoiceChat.I.SentFrames - sent} frames with the mic off and V held");
            VoiceChat.TestPtt = false; VoiceChat.MicMode = VoiceChat.Mode.OpenMic; sent = VoiceChat.I.SentFrames;
            yield return new WaitForSecondsRealtime(1.2f);
            Check("open_mic_sends_on_voice", VoiceChat.I.SentFrames > sent + 5, $"{VoiceChat.I.SentFrames - sent} frames without V (mic level {VoiceChat.I.MicLevel:0.00})");
            VoiceChat.MicMode = VoiceChat.Mode.PushToTalk;

            yield return Await("emote.go", 30);
            VoiceChat.TestPtt = true;
            for (int k = 2; k <= 5; k++) { P.In.Emote = k == 5 ? 1 : k; yield return new WaitForSecondsRealtime(1.8f); }
            VoiceChat.TestPtt = false;
            Say("emote.done");

            // the pause menu's wardrobe while talking: the preview founder speaks with the voice this player transmits
            G.Paused = true; WardrobePanel.Live = true; VoiceChat.TestPtt = true; Say("preview.talk");
            var wp = WardrobePanel.Ensure();
            float pmax = 0; int sent0 = VoiceChat.I.SentFrames;
            float tEnd = Time.realtimeSinceStartup + 2.5f;
            while (Time.realtimeSinceStartup < tEnd) { if (wp.Actor) pmax = Mathf.Max(pmax, wp.Actor.MouthOpen); yield return null; }
            Check("preview_talks_with_own_voice", wp.Actor && pmax > 0.2f && wp.Actor.DoubleDriven == 0,
                  $"preview mouth max {pmax:0.00}, {VoiceChat.I.SentFrames - sent0} frames sent, double {(wp.Actor ? wp.Actor.DoubleDriven : -1)}, renders {wp.Renders}");
            Shot("founder_wardrobe_pause", true);
            VoiceChat.TestPtt = false; Say("preview.quiet");
            yield return new WaitForSecondsRealtime(1.2f);
            Check("preview_quiet_in_silence", wp.Actor && wp.Actor.MouthOpen < 0.05f, wp.Actor ? $"mouth {wp.Actor.MouthOpen:0.000}" : "no preview");
            G.Paused = false; WardrobePanel.Live = false;

            yield return Await("outfit.go", 30);
            G.SetOutfit(Wardrobe.FromPalette(3, "beanie"));
            yield return new WaitForSecondsRealtime(0.6f);
            var hostF = G.V.FounderOf(0);
            Check("others_keep_their_look", hostF && hostF.Outfit.Same(Wardrobe.FromPalette(0, "none")) && hostF.HatId == "none",
                  hostF ? "the host's founder here: " + hostF.Outfit + " shown " + hostF.HatId : "no host founder");
            Check("outfit_saved_to_profile", File.Exists(Args.Get("-slaProfile")) && File.ReadAllText(Args.Get("-slaProfile")).Contains("beanie"), Args.Get("-slaProfile"));

            yield return Await("badge.go", 30);
            P.In.Badge = true;
            yield return new WaitForSecondsRealtime(5f);
            P.In.Badge = false;
            Say("badge.done");

            yield return Await("scan.go", 30);
            yield return ScanAtTerminal();
            Say("scan.done");

            yield return Await("both.go", 120);
            yield return StandBefore(LateId, 1.6f);
            P.In.Badge = true;
            yield return Await("both.shot", 40);               // held out until the host has looked
            P.In.Badge = false;
            Say("both.done");
            yield return Await("overlap.go", 30);              // talking over the late joiner
            VoiceChat.TestPtt = true;
            yield return new WaitForSecondsRealtime(3f);
            VoiceChat.TestPtt = false; Say("overlap.guest");
            yield return Await("rejoin.go", 90);               // this process ends; coop.py starts the same participant again
        }

        /// <summary>Walk to stand dist metres in front of another player and face them.</summary>
        IEnumerator StandBefore(sbyte other, float dist)
        {
            yield return WaitFor(() => G.W.Players != null && G.W.Players.Any(p => p.Id == other), 10);
            var o = G.W.Players.First(p => p.Id == other);
            var dir = Quaternion.Euler(0, o.Yaw, 0) * Vector3.forward;
            var spot = o.Pos + dir * dist;
            if (!G.L.OnFloatRect(spot)) spot = o.Pos - dir * dist;
            yield return Walk(new Vector3(spot.x, G.W.FloatY, spot.z), 0.35f, 12f);
            Face(o.Pos + Vector3.up * 1.55f);
            yield return new WaitForSecondsRealtime(0.6f);
        }

        IEnumerator ScanAtTerminal()
        {
            var term = G.L.OnFloat(G.L.Terminal, G.W.FloatY);
            var from = P.transform.position; from.y = term.y;
            var approach = term + (from - term).normalized * 1.3f;
            yield return Walk(approach, 0.3f, 15f);
            Face(term + Vector3.up * 1.0f);
            yield return null; yield return null;
            Log("INFO at the terminal: target " + Target() + " prompt '" + P.Prompt + "'");
            P.In.Badge = true;
            yield return WaitFor(() => G.W.Operator == G.Me, 8);
            Log("INFO scanning: prompt '" + P.Prompt + "' operator " + G.W.Operator + " '" + G.W.OperatorName + "'");
            yield return new WaitForSecondsRealtime(2.5f);   // held on: repeat scans
            P.In.Badge = false;
            Check("i_am_operator", G.W.Operator == G.Me, $"operator {G.W.Operator} '{G.W.OperatorName}'");
        }

        /// <summary>The host's clock-in rules, from raw scans (the client itself only scans at the terminal with the badge
        /// out): a scan without the badge out does nothing; out but away from the terminal, or at it with no order, is
        /// refused with the reason. Nobody becomes the operator.</summary>
        IEnumerator ScanRefusals()
        {
            var seen = new List<MEvent>();
            System.Action<MEvent> rec = e => { if (e.Kind == EventKind.Refused || e.Kind == EventKind.ClockIn) seen.Add(e); };
            G.EventSeen += rec;
            var term = G.L.OnFloat(G.L.Terminal, G.W.FloatY);
            P.Scripted = true;
            P.In.Badge = false;
            yield return new WaitForSecondsRealtime(0.4f);
            G.Act(new MAct { Verb = Verb.Badge });
            yield return new WaitForSecondsRealtime(1.0f);
            Check("scan_ignored_badge_not_out", G.W.Operator < 0 && seen.Count == 0, $"operator {G.W.Operator}, events {seen.Count}");

            var away = P.transform.position; away.y = term.y;
            yield return Walk(term + (away - term).normalized * 4.6f, 0.4f, 15f);
            float dist = Vector3.Distance(P.EyePos, term + Vector3.up * 1.0f);
            P.In.Badge = true;
            yield return new WaitForSecondsRealtime(0.5f);
            seen.Clear();
            G.Act(new MAct { Verb = Verb.Badge });
            yield return WaitFor(() => seen.Count > 0, 2);
            Check("scan_refused_too_far", dist > 3f && G.W.Operator < 0 && seen.Count > 0 && seen[0].Kind == EventKind.Refused && seen[0].Text.StartsWith("GET TO THE TERMINAL"),
                  $"{dist:0.0} m from the reader, operator {G.W.Operator}, '{(seen.Count > 0 ? seen[0].Text : "no event")}'");
            P.In.Badge = false;

            seen.Clear();
            yield return new WaitForSecondsRealtime(0.9f);              // the host refuses at most once in 0.8 s
            var from = P.transform.position; from.y = term.y;
            yield return Walk(term + (from - term).normalized * 1.3f, 0.3f, 15f);
            Face(term + Vector3.up * 1.0f);
            P.In.Badge = true;                                          // the client scans by itself at the reader
            yield return WaitFor(() => seen.Count > 0, 4);
            Check("scan_refused_no_order", G.W.Contract < 0 && G.W.Operator < 0 && seen.Count > 0 && seen[0].Kind == EventKind.Refused && seen[0].Text.StartsWith("NO ORDER"),
                  $"contract {G.W.Contract}, operator {G.W.Operator}, '{(seen.Count > 0 ? seen[0].Text : "no event")}', prompt '{P.Prompt}'");
            P.In.Badge = false;
            G.EventSeen -= rec;
            yield return new WaitForSecondsRealtime(0.3f);
        }

        // ================================================================ rejoin (the guest's participant again)

        IEnumerator FounderRejoin()
        {
            var want = Wardrobe.FromPalette(3, "beanie");
            Check("rejoin_outfit_from_profile", Session.LocalLook.Body.Equals(want.Body) && Session.LocalLook.Hat == "beanie", Session.LocalLook.ToString());
            yield return Joined(GuestId);
            if (_failed) yield break;
            yield return WaitFor(() => Session.Peers.TryGetValue(GuestId, out var me) && me.Kind == IdKind.Fixture, 6);
            Check("rejoin_identity_validated", Session.Peers[GuestId].Kind == IdKind.Fixture, Session.Peers[GuestId].Kind.ToString());
            yield return WaitFor(() => G.V.FounderOf(LateId) != null, 6);
            var fl = G.V.FounderOf(LateId);
            Check("rejoin_sees_late_outfit", fl && fl.Outfit.Body.Equals(Wardrobe.FromPalette(2, "none").Body) && fl.HatId == "none", fl ? fl.Outfit + " shown " + fl.HatId : "no founder for the late joiner");
            Say("rejoin.done");
            yield return Await("host.done", 60);
            Say("rejoin.end");
        }

        // ================================================================ solo: the title's wardrobe, clock-in alone, a scene change

        static int _soloPass;

        void TitleShot(string name)
        {
            var cam = Camera.main ? Camera.main : FindAnyObjectByType<Camera>();
            Log($"INFO frame {name}: title, outfit {Session.LocalLook}");
            HudRecorder.Save(cam, name, () => G.Hud.Draw(), 1600, 900);
        }

        IEnumerator FounderSolo()
        {
            _soloPass++;
            yield return WaitFor(() => G != null && G.Hud != null, 10);
            WardrobePanel.Live = true;
            var wp = WardrobePanel.Ensure();
            yield return WaitFor(() => wp.Actor != null && wp.Renders > 3, 10);
            bool hasBeanie = PropLibrary.Has("Hat_Beanie"), hasCap = PropLibrary.Has("Hat_Cap");
            var want1 = Wardrobe.FromPalette(1, "beanie");
            if (_soloPass == 1)
            {
                Check("title_preview_live", wp.Actor && wp.Renders > 3, $"renders {wp.Renders}, {(wp.Actor ? wp.Actor.Describe() : "no actor")}");
                Check("title_outfit_default", Session.LocalLook.Palette == 3 && Session.LocalLook.Hat == "cap", Session.LocalLook.ToString());
                yield return WaitFor(() => wp.Actor.HatId == (hasCap ? "cap" : "none"), 3);
                TitleShot("founder_wardrobe_title");
                var a0 = wp.Actor; var id0 = a0.GetEntityId(); int b0 = a0.Blinks;
                G.SetOutfit(want1);                                   // what a click on a palette and a hat does
                yield return new WaitForSecondsRealtime(0.4f);
                Check("preview_swaps_in_place", wp.Actor == a0 && wp.Actor.GetEntityId() == id0 && wp.Actor.HatId == (hasBeanie ? "beanie" : "none") && wp.Actor.Outfit.Body.Equals(want1.Body),
                      $"same {wp.Actor == a0}, {wp.Actor.Outfit} shown {wp.Actor.HatId}, blinks {b0} -> {wp.Actor.Blinks}");
                TitleShot("founder_wardrobe_title_beanie");
                WardrobePanel.Live = false;

                G.StartSolo(false);
                yield return WaitFor(() => G.Playing && P != null, 20);
                if (!Check("solo_playing", G.Playing && P != null)) yield break;
                var mine = Identity.For(G.Me);
                Check("offline_card_session_name", mine.Kind == IdKind.Session && mine.Name == Session.LocalName && !mine.Portrait && !string.IsNullOrEmpty(mine.Initials),
                      $"{mine.Kind} '{mine.Name}' initials '{mine.Initials}' portrait {(mine.Portrait ? "yes" : "none")}");
                yield return ScanRefusals();
                G.Accept(G.T.ContractIndex("dog200"));
                yield return WaitFor(() => G.W.Contract >= 0, 5);
                int money = G.W.Money;
                yield return ScanAtTerminal();
                Check("solo_clock_in", G.W.Operator == 0 && G.W.OperatorName == G.NameOf(0).ToUpperInvariant() && G.W.Money == money,
                      $"operator {G.W.Operator} '{G.W.OperatorName}' (me '{G.NameOf(0)}'), money {money} -> {G.W.Money}");
                P.In.Badge = true;
                yield return new WaitForSecondsRealtime(0.6f);
                Shot("founder_solo_first_person", true);              // the held card and the operator line on the work order
                P.In.Badge = false;
                G.Paused = true; WardrobePanel.Live = true;
                yield return new WaitForSecondsRealtime(0.6f);
                Shot("founder_wardrobe_pause_solo", true);
                G.Paused = false; WardrobePanel.Live = false;

                Log("INFO leaving to the title (the scene reloads) and coming back");
                _leavingOnPurpose = true;
                G.Leave();
                while (true) yield return null;                       // this driver goes with the scene; the next one is pass 2
            }

            // pass 2: a new scene, a new driver, the same process
            Check("outfit_survives_scene_change", Session.LocalLook.Body.Equals(want1.Body) && Session.LocalLook.Hat == "beanie" && Wardrobe.Load().Same(Session.LocalLook),
                  $"session {Session.LocalLook}, profile {Wardrobe.Load()}");
            Check("preview_survives_scene_change", wp.Actor.HatId == (hasBeanie ? "beanie" : "none") && wp.Actor.Outfit.Body.Equals(want1.Body), wp.Actor.Describe());
            WardrobePanel.Live = false;
            G.StartSolo(false);
            yield return WaitFor(() => G.Playing && P != null, 20);
            Check("solo_again_after_scene_change", G.Playing && P != null && G.W.Operator < 0, $"operator {G.W.Operator} (a fresh order has nobody clocked in)");
        }

        // ================================================================ late joiner

        IEnumerator FounderLate()
        {
            yield return Joined(LateId);
            if (_failed) yield break;
            var W = G.W;
            Check("late_sees_operator", W.Operator == GuestId && !string.IsNullOrEmpty(W.OperatorName), $"operator {W.Operator} '{W.OperatorName}'");
            yield return WaitFor(() => G.V.FounderOf(GuestId) != null, 6);
            var f = G.V.FounderOf(GuestId);
            var want = Wardrobe.FromPalette(3, "beanie");
            Check("late_sees_guest_outfit", f && f.Outfit.Body.Equals(want.Body) && f.Outfit.Hat == "beanie", f ? f.Outfit + " shown " + f.HatId : "no founder");
            yield return WaitFor(() => Identity.For(GuestId).Kind == IdKind.Fixture, 4);
            Check("late_sees_guest_identity", Identity.For(GuestId).Kind == IdKind.Fixture, Identity.For(GuestId).Name);
            yield return Await("both.go", 60);
            yield return new WaitForSecondsRealtime(2.5f);   // the guest comes over; turn to face them
            P.Scripted = true;                                // the bot fills the pad (else the devices overwrite it)
            P.In.Badge = true;
            yield return new WaitForSecondsRealtime(0.5f);
            Check("late_presents_badge", P.Presenting, $"presenting {P.Presenting}, flags {P.Flags}");
            float until = Time.realtimeSinceStartup + 40;
            while (!File.Exists(Signal("both.shot")) && Time.realtimeSinceStartup < until)
            {
                var g = G.W.Players.FirstOrDefault(p => p.Id == GuestId);   // keep turned to the guest as they come over
                Face(g.Pos + Vector3.up * 1.5f);
                yield return null;
            }
            P.In.Badge = false;
            yield return Await("overlap.go", 40);              // talking over the guest
            VoiceChat.TestPtt = true;
            yield return new WaitForSecondsRealtime(3f);
            VoiceChat.TestPtt = false; Say("overlap.late");
            yield return Await("host.done", 60);
            Say("late.done");
        }
    }
}
