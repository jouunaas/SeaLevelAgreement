using System.Collections;
using SLA.Game;
using SLA.Net;
using SLA.Sim;
using UnityEngine;

namespace SLA.Dev
{
    public sealed partial class TestDriver
    {
        IEnumerator StartupPlay()
        {
            yield return WaitFor(() => G.Playing && P != null, 10);
            if (!Check("new_business", G.Playing && P != null && G.W.Startup.Enabled && G.W.Board.Length == 0 &&
                !G.H.Shore && !G.H.Boat && !G.H.Gangway && G.H.AtSea && Startup.AtSea(G.W))) yield break;
            P.Scripted = true;
            yield return null;
            Shot("ocean_tutorial_start", true);
            if (!Check("starter_affordable", G.W.Money >= HardwarePrice(HardwareKind.Table) + HardwarePrice(HardwareKind.Laptop))) yield break;
            yield return Walk(OnDeck(-1.25f, -.45f));
            int money = G.W.Money;
            G.Buy(G.T.ShopIndex("pc"));
            yield return null;
            if (!Check("advanced_purchase_locked", G.W.Money == money && HardwareStatus(HardwareKind.Computer) == HardwareState.Unordered)) yield break;
            yield return OrderHardware(HardwareKind.Table, HardwareKind.Laptop);
            yield return GrabHardware(HardwareKind.Table);
            if (_failed) yield break;
            yield return PlaceDeckHardware(HardwareKind.Table, OnDeck(-.7f, -2f), OnDeck(.92f, -1.30f), true);
            if (!Check("can_place_table_in_future_cooling_space", HardwareStatus(HardwareKind.Table) == HardwareState.Placed &&
                !Startup.Plant(G.W))) yield break;
            yield return GrabHardware(HardwareKind.Laptop);
            if (_failed) yield break;
            yield return Walk(OnDeck(-.7f, -2f));
            Face(HardwarePosition(HardwareKind.Table) + Vector3.up * .86f);
            yield return null;
            yield return PressUse();
            yield return WaitFor(() => HardwareStatus(HardwareKind.Laptop) == HardwareState.Placed, 2);
            if (!Check("laptop_on_table", HardwareStatus(HardwareKind.Laptop) == HardwareState.Placed, P.Prompt)) yield break;
            Face(HardwarePosition(HardwareKind.Laptop) + Vector3.up * .14f);
            yield return null;
            yield return PressUse();
            yield return WaitFor(() => G.LaptopOpen && G.W.Startup.LaptopOpened, 2);
            if (!Check("opened_laptop", G.LaptopOpen && G.W.Startup.LaptopOpened, P.Prompt)) yield break;

            G.Hud.LaptopTab = 1;
            G.Act(new MAct { Verb = Verb.AcceptSubscriber, A = 1 });
            yield return WaitFor(() => G.W.Startup.Jobs[1].State == PromptState.Waiting, 2);
            if (!Check("second_subscriber_waiting", G.W.Startup.Jobs[1].State == PromptState.Waiting)) yield break;
            string cancelledName = G.W.Startup.Jobs[1].Name;
            for (int strike = 1; strike <= Startup.FailureLimit; strike++)
            {
                var waiting = G.W.Startup.Jobs[1];
                G.Act(new MAct { Verb = Verb.SubmitPrompt, A = 1, B = waiting.Request, Text = "" });
                yield return WaitFor(() => G.W.Startup.Jobs[1].Failures == strike, 2);
                if (!Check($"empty_prompt_strike_{strike}", G.W.Startup.Jobs[1].Failures == strike)) yield break;
                if (strike < Startup.FailureLimit)
                    yield return WaitFor(() => G.W.Startup.Jobs[1].State == PromptState.Waiting, G.T.nextPromptSeconds + 2);
            }
            if (!Check("three_strikes_cancel", G.W.Startup.Jobs[1].State == PromptState.Cancelled && G.W.Subscribers == 0)) yield break;
            Shot("subscriber_cancelled", true);
            yield return WaitFor(() => G.W.Startup.Jobs[1].State == PromptState.Applicant, G.T.nextPromptSeconds + 2);
            if (!Check("different_applicant_after_cancellation", G.W.Startup.Jobs[1].State == PromptState.Applicant &&
                G.W.Startup.Jobs[1].Name != cancelledName)) yield break;

            G.Act(new MAct { Verb = Verb.AcceptSubscriber, A = 0 });
            yield return WaitFor(() => G.W.Startup.Jobs[0].State == PromptState.Waiting, 2);
            if (!Check("subscriber_waiting", G.W.Startup.Jobs[0].State == PromptState.Waiting)) yield break;
            if (Session.IsHost)
            {
                System.IO.File.WriteAllText(System.IO.Path.Combine(Capture.Dir, "invite.go"), "Join the live tutorial");
                yield return WaitFor(() => G.W.Players.Length == 2, 20);
                if (!Check("friend_joined_during_tutorial", G.W.Players.Length == 2 && G.W.Startup.ManualCompleted == 0)) yield break;
            }
            var job = G.W.Startup.Jobs[0];
            G.Act(new MAct { Verb = Verb.SubmitPrompt, A = 0, B = job.Request, Text = Startup.RequestedPrompt(job) });
            yield return WaitFor(() => G.W.Startup.Jobs[0].State == PromptState.Rendering, 2);
            if (!Check("laptop_rendering", G.W.Startup.Jobs[0].State == PromptState.Rendering && G.W.Startup.ManualCompleted == 0)) yield break;
            Shot("laptop_render", true);
            yield return WaitFor(() => G.W.Startup.ManualCompleted == 1, G.T.renderSeconds + 3);
            if (!Check("first_manual_payout", G.W.Startup.ManualCompleted == 1 && G.W.Money == G.T.manualPay &&
                Startup.AtSea(G.W) && Startup.CanBuy(G.W, "pc"))) yield break;
            G.LaptopOpen = false;
            var tableBefore = HardwarePosition(HardwareKind.Table);
            var laptopBefore = HardwarePosition(HardwareKind.Laptop);
            yield return Walk(OnDeck(-1.25f, -.45f));
            Face(G.H.Terminal.position + Vector3.up * 1.14f);
            yield return null;
            yield return PressUse();
            if (!Check("open_upgrade_terminal", G.TerminalOpen && G.Hud.NextTip().Contains("PC KIT"), P.Prompt)) yield break;
            Shot("ocean_upgrades", true);
            G.CloseTerminal();
            if (!Check("starter_setup_preserved", HardwarePosition(HardwareKind.Table) == tableBefore &&
                HardwarePosition(HardwareKind.Laptop) == laptopBefore && G.W.Money == G.T.manualPay &&
                G.W.Subscribers == 1)) yield break;
            Shot("ocean_tutorial_complete", true);
            if (Args.Has("-slaSeaFrames")) yield return SeaFrames();

            yield return WaitFor(() => (P.Flags & PFlags.Grounded) != 0, 2);
            float takeoff = P.transform.position.y;
            float peak = takeoff;
            yield return Press(p => { p.Jump = true; return p; });
            float landBy = Time.realtimeSinceStartup + 1;
            while (Time.realtimeSinceStartup < landBy)
            {
                peak = Mathf.Max(peak, P.transform.position.y);
                yield return null;
            }
            if (!Check("higher_deck_jump", peak - takeoff > .52f, $"rise {peak - takeoff:0.00} m")) yield break;

            yield return MountLadder();
            if (!Check("startup_ladder", P.OnLadder, P.Prompt)) yield break;
            yield return ClimbTo(G.W.FloatY - .85f);
            P.Yaw = 57f; P.Pitch = -11f;
            P.In = new Player.Pad { Move = Vector2.up };
            Vector3 last = P.transform.position;
            float longestStep = 0;
            float stop = Time.realtimeSinceStartup + 6;
            while (P.OnLadder && Time.realtimeSinceStartup < stop)
            {
                yield return null;
                longestStep = Mathf.Max(longestStep, Vector3.Distance(last, P.transform.position));
                last = P.transform.position;
            }
            P.In = default;
            if (!Check("ladder_steps_off_without_snap", !P.OnLadder && Mathf.Abs(Mathf.DeltaAngle(P.Yaw, 57f)) < .1f &&
                Mathf.Abs(P.Pitch + 11f) < .1f && longestStep < .25f, $"largest move {longestStep:0.00} m")) yield break;
            yield return new WaitForSecondsRealtime(.65f);
            yield return MountLadder();
            if (!Check("ladder_remount", P.OnLadder, P.Prompt)) yield break;
            yield return ClimbTo(G.W.FloatY - 1.15f);
            yield return Press(p => { p.Jump = true; return p; });
            yield return WaitFor(() => !P.OnLadder, 2);
            if (!Check("jump_releases_ladder", !P.OnLadder)) yield break;
            yield return WaitFor(() => (P.Flags & PFlags.Swimming) != 0, 7);
            yield return new WaitForSecondsRealtime(1.2f);
            Check("swimmer_at_surface", (P.Flags & PFlags.Swimming) != 0 && P.EyePos.y >= G.W.Sea + .04f,
                $"eye {P.EyePos.y:0.00} m, sea {G.W.Sea:0.00} m");
            Shot("swimmer_surface", true);
        }

        IEnumerator StartupGuest()
        {
            yield return WaitFor(() => G.Playing && P && G.W.Startup.Enabled, 16);
            if (!Check("guest_spawned_offshore", G.Playing && P && G.H.AtSea && !G.H.Shore &&
                Session.IsGuest && G.Me > 0)) yield break;
            if (!Check("guest_has_current_tutorial_state", DataCenter.Placed(G.W, HardwareKind.Table) &&
                DataCenter.Placed(G.W, HardwareKind.Laptop) && G.W.Startup.Jobs[0].State == PromptState.Waiting &&
                G.W.Startup.ManualCompleted == 0 && !Startup.CanBuy(G.W, "pc"))) yield break;
            Shot("joined_live_tutorial", true);
            yield return WaitFor(() => G.W.Startup.ManualCompleted > 0, 22);
            Check("guest_sees_shared_payout_and_unlock", G.W.Startup.ManualCompleted == 1 && G.W.Money == G.T.manualPay &&
                Startup.CanBuy(G.W, "pc"));
        }

        IEnumerator SeaFrames()
        {
            yield return WaitFor(() => G.Playing && G.H.AtSea && P, 10);
            if (!Check("preview_at_sea", G.Playing && G.H.AtSea && P)) yield break;
            P.Scripted = true;
            float yaw = P.Yaw, pitch = P.Pitch;
            P.Yaw = 32; P.Pitch = 6;
            yield return new WaitForSecondsRealtime(1.2f);
            UI.HudRecorder.Save(P.Cam, "ocean_deck", () => G.Hud.Draw(), 1920, 1080);

            var cam = new GameObject("Raft waterline preview").AddComponent<Camera>();
            cam.CopyFrom(P.Cam); cam.enabled = false;
            World.Look.I.ConfigureCamera(cam);
            cam.fieldOfView = 42;
            cam.transform.position = new Vector3(12.5f, 1.65f, -7.5f);
            cam.transform.LookAt(new Vector3(0, .45f, .35f));
            bool high = false, low = false;
            float min = float.MaxValue, max = float.MinValue, maxTilt = 0;
            Vector3 standing = G.H.Float.InverseTransformPoint(P.transform.position);
            float feetTravel = 0;
            int frame = 0;
            float nextFrame = Time.realtimeSinceStartup;
            float stop = Time.realtimeSinceStartup + 18;
            while (Time.realtimeSinceStartup < stop && !(high && low && frame >= 64))
            {
                float bow = G.H.Float.TransformPoint(Vector3.forward * G.L.FloatHalfZ).y - G.W.FloatY;
                min = Mathf.Min(bow, min); max = Mathf.Max(bow, max);
                maxTilt = Mathf.Max(maxTilt, Vector3.Angle(G.H.Float.up, Vector3.up));
                if (!high && bow > .14f) { Capture.Shot(cam, "raft_rising"); high = true; }
                if (!low && bow < -.14f) { Capture.Shot(cam, "raft_falling"); low = true; }
                feetTravel = Mathf.Max(feetTravel, Vector3.Distance(standing, G.H.Float.InverseTransformPoint(P.transform.position)));
                if (frame < 64 && Time.realtimeSinceStartup >= nextFrame)
                {
                    Log($"INFO motion frame {frame} at {Time.realtimeSinceStartup:F3}");
                    Capture.Shot(cam, $"swell_{frame++:D3}", 768, 432);
                    nextFrame += .1f;
                }
                yield return null;
            }
            Check("raft_rides_swell", high && low && maxTilt > .5f,
                $"bow {min:F2} to {max:F2} m relative to mean deck, peak tilt {maxTilt:F2} degrees");
            Check("idle_feet_ride_deck", feetTravel < .14f, $"maximum deck-relative movement {feetTravel:F3} m");
            Destroy(cam.gameObject);
            P.Yaw = yaw; P.Pitch = pitch;
        }
    }
}
