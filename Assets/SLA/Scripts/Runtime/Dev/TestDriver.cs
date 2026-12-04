using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SLA.Game;
using SLA.Net;
using SLA.Sim;
using SLA.UI;
using UnityEngine;

namespace SLA.Dev
{
    /// <summary>
    /// Scripted crew for tests and captures (Docs/TECHNICAL_DESIGN.md "Verification"). A bot drives the real
    /// <see cref="Player"/> through its input pad (walk, face, press, hold) and the same UI verbs the terminal uses, so
    /// tests exercise the controller, the interaction ray, the wire and the host's validation. Each role writes
    /// report.txt and &lt;role&gt;-result.txt (CHECK lines) into -slaCapture and quits (exit 1 on any FAIL).
    /// </summary>
    public sealed partial class TestDriver : MonoBehaviour
    {
        SlaGame G => SlaGame.I;
        Player P => G.Player;
        string _role, _test;
        // static: a test that leaves to the title (a scene reload) carries on in the next driver with the same results
        static readonly List<string> _result = new();
        static bool _failed;
        static bool _leavingOnPurpose;
        /// <summary>True while a test is leaving to the title on purpose: the reloaded game adds a new driver.</summary>
        public static bool Resumes => _leavingOnPurpose;

        IEnumerator Start()
        {
            _leavingOnPurpose = false;
            Capture.Open(Args.Get("-slaCapture", "Captures/test"));
            _role = Args.Get("-slaRole", "host");
            _test = Args.Get("-slaTest", Args.Has("-slaTour") ? "tour" : "first");
            Log($"INFO test {_test} role {_role} speed {G.Speed} name {Session.LocalName}");
            G.EventSeen += e => { if (e.Kind != EventKind.Ping) Log($"INFO event {e.Kind} player {e.Player} a {e.A} '{e.Text}' at t {G.W.SimTime:0.0}"); };
            IEnumerator run = (_test, _role) switch
            {
                ("first", "guest") => FirstGuest(),
                ("first", _) => FirstHost(),
                ("slice", _) => Slice(),
                ("tour", _) => Slice(),     // the capture tour is the slice bot: arrival, first dry intake, salvage payoff, finale
                ("datacenter", _) => DataCenterPlay(),
                ("startup", _) => StartupPlay(),
                ("startup-coop", "guest") => StartupGuest(),
                ("startup-coop", _) => StartupPlay(),
                ("marine", _) => MarinePreview(),
                ("water-lens", _) => WaterLensPreview(),
                ("seaframes", _) => SeaFrames(),
                ("bench", _) => Bench(),
                ("coop", "host") => CoopHost(),
                ("coop", "guest") => CoopGuest(),
                ("coop", "late") => CoopLate(),
                ("drop", "host") => DropHost(),
                ("drop", "guest") => DropGuest(),
                ("drop", "rejoin") => DropRejoin(),
                ("coopfour", "host") => FourHost(),
                ("coopfour", _) => FourGuest(),
                ("save", "host") => SaveFirst(),
                ("save", "load") => SaveContinue(),
                ("founder", "host") => FounderHost(),
                ("founder", "guest") => FounderGuest(),
                ("founder", "late") => FounderLate(),
                ("founder", "rejoin") => FounderRejoin(),
                ("founder", "solo") => FounderSolo(),
                _ => Unknown(),
            };
            yield return run;
            Finish();
        }

        IEnumerator Unknown() { Check("scenario", false, "unknown test " + _test); yield break; }

        bool _finished;

        /// <summary>The title scene reloads when a session ends under a test (the host quit or dropped us): record it and
        /// stop, instead of leaving a process that never writes its result.</summary>
        void OnDestroy()
        {
            if (_finished || _role == null || _leavingOnPurpose) return;
            Check("session_still_up", false, "the session ended under the test: " + (G != null ? G.Status : "?"));
            Finish();
        }

        void Finish()
        {
            if (_finished) return;
            _finished = true;
            Log(_failed ? "RESULT FAIL" : "RESULT PASS");
            File.WriteAllLines(Path.Combine(Capture.Dir, _role + "-result.txt"), _result);
            Application.Quit(_failed ? 1 : 0);
        }

        void Log(string line) { Capture.Log(line); _result.Add(line); }
        bool Check(string name, bool ok, string detail = "")
        {
            Capture.Check(name, ok, detail);
            _result.Add($"CHECK {(ok ? "PASS" : "FAIL")} {name} {detail}");
            if (!ok) _failed = true;
            return ok;
        }

        // ================================================================ bot verbs

        IEnumerator WaitFor(Func<bool> cond, float seconds)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!cond() && Time.realtimeSinceStartup - t0 < seconds) yield return null;
        }

        IEnumerator Walk(Vector3 target, float tol = 0.3f, float timeout = 20f, bool run = false)
        {
            P.Scripted = true;
            float t0 = Time.realtimeSinceStartup;
            Vector3 last = P.transform.position; float stuckT = 0;
            while (Time.realtimeSinceStartup - t0 < timeout)
            {
                var p = P.transform.position; var d = target - p; d.y = 0;
                if (d.magnitude < tol) break;
                P.Yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; P.Pitch = 10;
                P.In = new Player.Pad { Move = new Vector2(0, Mathf.Clamp01(d.magnitude * 2f)), Run = run && d.magnitude > 2.5f };
                if ((p - last).magnitude < 0.002f) stuckT += Time.deltaTime; else stuckT = 0;
                last = p;
                if (stuckT > 1.5f)
                {
                    var near = Physics.OverlapCapsule(p + Vector3.up * 0.3f, p + Vector3.up * 1.5f, 0.45f, ~(1 << 2), QueryTriggerInteraction.Ignore);
                    Log($"INFO walk stuck at {Fmt(p)} heading for {Fmt(target)}, vel {Fmt(P.Velocity)} flags {P.Flags} move {P.In.Move} yaw {P.Yaw:0} ui {G.UiOpen} crane {G.W.CraneOperator} winch {P.Winching}, touching: " + string.Join(", ", near.Select(c => c.name + "<" + (c.transform.parent ? c.transform.parent.name : "") + "> " + Fmt(c.bounds.center) + " size " + Fmt(c.bounds.size))));
                    break;
                }
                yield return null;
            }
            P.In = default;
            yield return null;
        }

        void Face(Vector3 point)
        {
            var d = point - P.EyePos;
            P.Yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            P.Pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
        }

        IEnumerator Press(Func<Player.Pad, Player.Pad> set)
        {
            P.In = set(default);   // the player reads it in its next Update and clears the one-shot fields
            yield return null;
            P.In = default;
            yield return null;
        }
        IEnumerator PressUse() => Press(p => { p.UseDown = true; p.Use = true; return p; });

        IEnumerator HoldUse(Func<bool> until, float seconds)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!until() && Time.realtimeSinceStartup - t0 < seconds) { P.In = new Player.Pad { Use = true }; yield return null; }
            P.In = default;
        }

        static string Fmt(Vector3 v) => $"({v.x:0.00}, {v.y:0.00}, {v.z:0.00})";
        Vector3 OnDeck(float x, float z) => new(x, G.W.FloatY, z);
        bool Flag(HarbourFlags f) => (G.W.Flags & (int)f) != 0;
        string State() => $"t {G.W.SimTime:0.0} sea {G.W.Sea:0.000} flt {G.W.Items[Slot.Float].State} float {G.W.FloatY:0.00} money {G.W.Money} primed {G.W.Primed} air {G.W.Air} flow {G.W.Flow:0.00} cooling {G.W.Cooling:0.00} heat {G.W.Heat:0.00} rack1 {G.W.Racks[0].Temp:0.0}C state {G.W.Racks[0].State} contract {G.W.Contract} work {G.W.Work:0.0} head {G.W.Items[0].State}/{G.W.Items[0].Mount} payout {G.W.Reels[0].Payout:0.0} banner '{G.W.Banner}'";

        void Shot(string name, bool hud = false)
        {
            var cam = P.Cam;
            string line = $"INFO frame {name}: {State()} | pump {G.Pump.Describe()} | {G.V.DescribeHose(0)}";
            Log(line);
            if (hud) HudRecorder.Save(cam, name, () => G.Hud.Draw(), 1600, 900);
            else Capture.Shot(cam, name, 1600, 900);
        }

        string Target() => P.Target ? $"{P.Target.Kind}#{P.Target.Index}" : "nothing";

        // ================================================================ first intake failure (cut line)

        /// <summary>The host's crew: intake on the high bracket, prime, take jobs, then watch the sea fall until the
        /// intake breathes air. Logs the failure as both players see and hear it.</summary>
        IEnumerator FirstHost()
        {
            yield return WaitFor(() => G.Playing && P != null, 20);
            if (!Check("playing", G.Playing && P != null)) yield break;
            int expect = Args.Int("-slaExpect", 1);
            if (expect > 1)
            {
                yield return WaitFor(() => Session.Peers.Values.Count(p => p.Here) >= expect && G.W.Players != null && G.W.Players.Length >= expect, 60);
                Check("crew_joined", Session.Peers.Values.Count(p => p.Here) >= expect, $"{Session.Peers.Values.Count(p => p.Here)} here (want {expect}), avatars in the sim {G.W.Players?.Length}");
            }
            // the sea's persistent foam needs a few seconds to settle after load: the arrival frame shot at 1 s showed
            // whitecaps the harbour never has (tour 2026-12-02; probe-ocean frames, shot later, are calm)
            yield return new WaitForSecondsRealtime(6.0f);
            Log("INFO start " + State());
            Shot("arrival", true);

            // 1. the intake head, resting by reel 1
            var head = G.W.Items[Slot.Head].Pos;
            yield return Walk(head + new Vector3(0.55f, 0, -0.95f));
            Face(head + Vector3.up * 0.4f);
            yield return null; yield return null;
            Log("INFO aiming at " + Target() + " prompt '" + P.Prompt + "'");
            yield return PressUse();
            yield return WaitFor(() => G.HeldBy(G.Me) == Slot.Head, 2);
            if (!Check("grab_head", G.HeldBy(G.Me) == Slot.Head, $"head {G.W.Items[0].State} holder {G.W.Items[0].Holder}")) yield break;

            // 2. the high bracket at the float's north end
            yield return Walk(OnDeck(G.L.BracketHigh.x, 5.3f));   // beside the high bracket (moved west to x -1.23 with the dock ladder, 2026-12-03)
            var seat = G.L.SeatHigh(G.W.FloatY);
            Face(seat + Vector3.up * 0.7f);
            yield return null; yield return null;
            Log("INFO aiming at " + Target() + " prompt '" + P.Prompt + "'");
            yield return PressUse();
            yield return WaitFor(() => G.W.Items[Slot.Head].State == ItemState.Latched, 2);
            if (!Check("latch_high", G.W.Items[Slot.Head].State == ItemState.Latched && G.W.Items[Slot.Head].Mount == 0, $"head {G.W.Items[0].State} mount {G.W.Items[0].Mount} inlet {G.W.Items[0].Pos.y:0.00} (sea {G.W.Sea:0.00})")) yield break;

            // 3. prime: hold E on the pump's lever until it catches
            var primer = PropLibrary.Socket(G.H.Pump, "Primer");
            var pumpFront = G.H.Pump.position + G.H.Pump.forward * 1.05f;
            yield return Walk(new Vector3(pumpFront.x, G.W.FloatY, pumpFront.z));
            Face(primer ? primer.position : G.H.Pump.position + Vector3.up * 0.7f);
            yield return null; yield return null;
            Log("INFO aiming at " + Target() + " prompt '" + P.Prompt + "'");
            yield return HoldUse(() => G.W.Primed, 8);
            if (!Check("primed", G.W.Primed, $"prime hold {G.W.PrimeHold:0.00} flow {G.W.Flow:0.00}")) yield break;
            yield return new WaitForSecondsRealtime(0.5f);
            Shot("primed_pump");

            // 4. the terminal: the first job
            var termFront = G.H.Terminal.position + G.H.Terminal.forward * 1.0f;
            yield return Walk(new Vector3(termFront.x, G.W.FloatY, termFront.z));
            var screen = PropLibrary.Socket(G.H.Terminal, "Screen");
            Face(screen ? screen.position : G.H.Terminal.position + Vector3.up * 1.2f);
            yield return null; yield return null;
            Log($"INFO aiming at {Target()} prompt '{P.Prompt}' from {Fmt(P.transform.position)}, terminal {Fmt(G.H.Terminal.position)} fwd {Fmt(G.H.Terminal.forward)}, aim point {Fmt(P.AimPoint)}");
            yield return PressUse();
            Check("terminal_open", G.TerminalOpen, "prompt was '" + P.Prompt + "'");
            Shot("terminal_contracts", true);
            G.Accept(G.T.ContractIndex("dog200"));
            yield return WaitFor(() => G.W.Contract >= 0, 2);
            Check("accepted", G.W.Contract == G.T.ContractIndex("dog200"), "contract " + G.W.Contract);
            G.CloseTerminal();

            // 5. stand where the hose and the bracket are in view and let the harbour run
            yield return Walk(OnDeck(-1.2f, 2.4f));
            Face(G.L.SeatHigh(G.W.FloatY) + Vector3.up * 0.5f);
            string[] next = { "beach300", "skate250", "dog200" }; int ni = 0;
            bool paidOnce = false;
            float tWait = Time.realtimeSinceStartup;
            while (!Flag(HarbourFlags.FirstFailure) && G.W.Air != 1 && Time.realtimeSinceStartup - tWait < 150)
            {
                if (G.W.Contract < 0)
                {
                    if (!paidOnce) { paidOnce = true; Log("INFO first payout " + State()); G.OpenTerminal(); G.Hud.Tab = 2; yield return new WaitForSecondsRealtime(0.4f); Shot("terminal_samples", true); G.CloseTerminal(); }
                    G.Accept(G.T.ContractIndex(next[ni++ % next.Length]));
                }
                yield return new WaitForSecondsRealtime(0.25f);
                if (Time.frameCount % 120 == 0) Log("INFO waiting " + State());
            }
            bool failed = Flag(HarbourFlags.FirstFailure) || G.W.Air == 1;
            if (!Check("first_failure", failed, State())) yield break;
            Check("first_payout_before_failure", G.W.Jobs >= 1, $"jobs {G.W.Jobs} money {G.W.Money}");
            float drop = G.T.startSeaLevel - G.W.Sea;
            Check("failure_drop", drop > 0.45f && drop < 0.7f, $"drop at the failure {drop:0.000} m (design 0.55)");

            // 6. what it looks, sounds and reads like: first the head itself, hanging off the north end over the waterline
            yield return Walk(OnDeck(2.5f, 5.55f));
            Face(G.W.Items[Slot.Head].Pos + Vector3.up * 0.15f);
            yield return new WaitForSecondsRealtime(0.3f);
            Shot("first_dry_intake", true);
            // the voice is judged here, while the intake sucks air (later the prime is gone and the pump only idles)
            bool sputtered = G.W.Air == 1 && G.Pump.Splutter > 0;
            string dryVoice = $"air {G.W.Air}: {G.Pump.Describe()}";
            Log($"INFO the inlet sits {G.W.Sea - G.W.Items[Slot.Head].Pos.y:0.00} m under the surface (air below {G.T.submersionAir:0.00}, prime lost below {G.T.submersionLoss:0.00})");
            yield return Walk(OnDeck(-1.2f, 2.4f));
            Face(G.L.SeatHigh(G.W.FloatY) + Vector3.up * 0.2f);
            yield return new WaitForSecondsRealtime(0.3f);
            Shot("first_failure_intake", true);
            if (!sputtered && G.W.Air == 1 && G.Pump.Splutter > 0) { sputtered = true; dryVoice = $"air {G.W.Air}: {G.Pump.Describe()}"; }
            yield return Walk(OnDeck(0.2f, 0.4f));
            Face(G.H.Pump.position + Vector3.up * 0.5f);
            yield return new WaitForSecondsRealtime(0.3f);
            Shot("first_failure_pump");
            Face(G.H.Racks[0].position + Vector3.up * 1.0f);
            yield return new WaitForSecondsRealtime(0.3f);
            Shot("first_failure_racks", true);
            for (int i = 0; i < 30; i++)
            {
                Log($"INFO after failure +{i * 0.1f:0.0}s real: pump {G.Pump.Describe()} | {G.V.DescribeHose(0)} | air {G.W.Air} flow {G.W.Flow:0.00} rack1 {G.W.Racks[0].Temp:0.0}C load {G.W.Racks[0].Load:0.00} state {G.W.Racks[0].State}");
                yield return new WaitForSecondsRealtime(0.1f);
            }
            for (int i = 0; i < 10; i++) { Log("INFO later " + State()); yield return new WaitForSecondsRealtime(1f); }
            Check("pump_voice_splutters", sputtered, $"while sucking air {dryVoice} | after the prime went: {G.Pump.Describe()}");

            // 7. the fix (GAME_DESIGN "The crew improvises"): get the head deeper and prime again
            if (expect > 1) yield return CrewFix(); else yield return SoloFix();
            // let a guest see the result before the host leaves
            if (expect > 1) yield return new WaitForSecondsRealtime(6f);
        }

        /// <summary>Solo: pay out at the reel, carry the head down the piling ladder, latch it on the low bracket, climb
        /// back out, re-prime.</summary>
        IEnumerator SoloFix()
        {
            Log("INFO solo fix from " + State());
            yield return PayOut(0, 7.0f);
            if (!Check("paid_out", G.W.Reels[0].Payout >= 6.9f, $"payout {G.W.Reels[0].Payout:0.0} m")) yield break;
            yield return UnlatchHead();
            if (!Check("unlatched", G.HeldBy(G.Me) == Slot.Head, $"head {G.W.Items[0].State} holder {G.W.Items[0].Holder}")) yield break;
            yield return MountLadder();
            if (!Check("on_ladder", P.OnLadder, $"at {Fmt(P.transform.position)} target {Target()} prompt '{P.Prompt}'")) yield break;
            yield return ClimbTo(-1.0f);
            Log($"INFO on the ladder at {Fmt(P.transform.position)} flags {P.Flags}, head {G.W.Items[0].State} at {Fmt(G.W.Items[0].Pos)} sea {G.W.Sea:0.00} payout {G.W.Reels[0].Payout:0.0}");
            yield return LatchLow();
            if (!Check("latch_low", G.W.Items[Slot.Head].State == ItemState.Latched && G.W.Items[Slot.Head].Mount == 1, $"head {G.W.Items[0].State} mount {G.W.Items[0].Mount} inlet {G.W.Items[0].Pos.y:0.00} sea {G.W.Sea:0.00}")) yield break;
            Shot("fix_low_bracket", true);
            yield return ClimbOut();
            if (!Check("back_on_deck", !P.OnLadder && G.L.OnFloatRect(P.transform.position) && P.transform.position.y > G.W.FloatY - 0.2f, Fmt(P.transform.position))) yield break;
            yield return Prime();
            if (!Check("reprimed", G.W.Primed, $"prime hold {G.W.PrimeHold:0.00} air {G.W.Air}")) yield break;
            yield return Recovered("solo");
        }

        /// <summary>Crew: the guest pays out and works the primer; the host takes the head down the ladder and holds it
        /// under, then passes it to the low bracket.</summary>
        IEnumerator CrewFix()
        {
            Log("INFO crew fix from " + State());
            yield return WaitFor(() => G.W.Reels[0].Payout >= 6.4f, 40);
            if (!Check("guest_paid_out", G.W.Reels[0].Payout >= 6.4f, $"payout {G.W.Reels[0].Payout:0.0} m (the host saw it through the sim)")) yield break;
            yield return UnlatchHead();
            if (!Check("unlatched", G.HeldBy(G.Me) == Slot.Head, $"head {G.W.Items[0].State} holder {G.W.Items[0].Holder}")) yield break;
            yield return MountLadder();
            if (!Check("on_ladder", P.OnLadder, $"at {Fmt(P.transform.position)} target {Target()} prompt '{P.Prompt}'")) yield break;
            yield return ClimbTo(-1.0f);
            bool under = HarbourSim.InWater(P.Wire, G.W.Sea);
            Check("holding_under", under && G.HeldBy(G.Me) == Slot.Head, $"feet {P.transform.position.y:0.00} sea {G.W.Sea:0.00} flags {P.Flags} head at {Fmt(G.W.Items[0].Pos)}");
            Face(new Vector3(G.W.Items[0].Pos.x, G.W.Sea, G.W.Items[0].Pos.z) + Vector3.left * 0.4f);
            yield return WaitFor(() => G.W.Primed, 60);
            if (!Check("guest_reprimed", G.W.Primed, $"prime hold {G.W.PrimeHold:0.00} air {G.W.Air}")) yield break;
            yield return new WaitForSecondsRealtime(2f);
            Check("flow_while_held", G.W.Air == 0 && G.W.Flow > 0.5f, $"air {G.W.Air} flow {G.W.Flow:0.00} inlet {G.W.Items[0].Pos.y:0.00} sea {G.W.Sea:0.00}");
            Shot("fix_held_under", true);
            yield return LatchLow();
            if (!Check("latch_low", G.W.Items[Slot.Head].State == ItemState.Latched && G.W.Items[Slot.Head].Mount == 1, $"head {G.W.Items[0].State} mount {G.W.Items[0].Mount}")) yield break;
            yield return ClimbOut();
            Check("back_on_deck", !P.OnLadder && G.L.OnFloatRect(P.transform.position), Fmt(P.transform.position));
            yield return Recovered("crew");
        }

        /// <summary>After either fix: the pump settles, the racks cool, and the sea moves again.</summary>
        IEnumerator Recovered(string who)
        {
            // a stopped rig leaves the sea still: if the job finished during the fix, take the next one first
            if (G.W.Contract < 0 && G.W.Board != null && G.W.Board.Length > 0)
            {
                G.Accept(G.W.Board[0]);
                yield return WaitFor(() => G.W.Contract >= 0, 2);
                Log("INFO took the next job to see the drain: contract " + G.W.Contract);
            }
            float sea0 = G.W.Sea; double t0 = G.W.SimTime;
            yield return new WaitForSecondsRealtime(3f);
            Check("flow_restored", G.W.Primed && G.W.Air == 0 && G.W.Flow > 0.6f, $"air {G.W.Air} flow {G.W.Flow:0.00} | pump {G.Pump.Describe()} | {G.V.DescribeHose(0)}");
            // the job can also end DURING the wait (a visible run's timing, 2026-12-03): take the next one then too
            float next = 0;
            yield return WaitFor(() =>
            {
                if (G.W.Contract < 0 && G.W.Board != null && G.W.Board.Length > 0 && Time.realtimeSinceStartup > next)
                {
                    next = Time.realtimeSinceStartup + 1f;
                    G.Accept(G.W.Board[0]);
                    Log("INFO the job ended during the fix: took the next one to see the drain");
                }
                return G.W.Sea < sea0 - 0.02f;
            }, 20);
            Check("draining_again", G.W.Sea < sea0 - 0.02f, $"sea {sea0:0.000} -> {G.W.Sea:0.000} in {G.W.SimTime - t0:0} harbour s; inlet {G.W.Items[0].Pos.y:0.00}, submersion {G.W.Sea - G.W.Items[0].Pos.y:0.00} m");
            Log($"INFO {who} fix done " + State());
        }

        // ================================================================ the whole slice (solo, no dev verbs)

        /// <summary>GAME_DESIGN "The first session": from the first failure and the solo fix through the floating intake,
        /// a second rack and a rush, the walk out along the spit, the crane lift of the heavy pump, THE BIG ONE, the
        /// finale and the result card, then proof the harbour is still playable. Every step is a player's input.</summary>
        IEnumerator Slice()
        {
            yield return FirstHost();
            if (_failed) yield break;

            // 8. earn the floating intake and buy it
            int floatPrice = G.T.shop[G.T.ShopIndex("float")].price, rackPrice = HardwarePrice(HardwareKind.Rack) + HardwarePrice(HardwareKind.Server);
            yield return KeepWorking(() => G.W.Money >= floatPrice, 150);
            if (!Check("afford_float", G.W.Money >= floatPrice, State())) yield break;
            G.OpenTerminal(); G.Hud.Tab = 1;
            yield return new WaitForSecondsRealtime(0.3f);
            Shot("terminal_shop", true);
            G.Buy(G.T.ShopIndex("float"));
            yield return WaitFor(() => Flag(HarbourFlags.FloatBought), 2);
            G.CloseTerminal();
            if (!Check("float_bought", Flag(HarbourFlags.FloatBought) && G.W.Items[Slot.Crate].State == ItemState.Resting, $"crate {G.W.Items[Slot.Crate].State} at {Fmt(G.W.Items[Slot.Crate].Pos)} money {G.W.Money}")) yield break;

            // the crate: up the gangway to the quay pad, back down, over the side
            yield return CarryCrate();
            if (!Check("float_deployed", Flag(HarbourFlags.FloatDeployed), $"crate {G.W.Items[Slot.Crate].State} at {Fmt(G.W.Items[Slot.Crate].Pos)}, float {G.W.Items[Slot.Float].State}")) yield break;
            yield return new WaitForSecondsRealtime(1.5f);
            Face(G.W.Items[Slot.Float].Pos);
            yield return new WaitForSecondsRealtime(0.3f);
            Shot("float_deployed", true);

            // 9. the investment: a second rack, then the overclocked rush
            yield return KeepWorking(() => G.W.Money >= rackPrice, 200);
            if (!Check("afford_rack2", G.W.Money >= rackPrice, State())) yield break;
            yield return AssembleRack();
            if (!Check("rack2", Flag(HarbourFlags.Rack2) && G.W.Racks[1].Installed, State())) yield break;
            Face(HardwarePosition(HardwareKind.Rack) + Vector3.up);
            yield return new WaitForSecondsRealtime(1f);
            Shot("two_racks", true);

            // 10. the spit dries: down the piling ladder and out to the workboat (standard jobs meanwhile: the rush needs
            // the salvaged pump's cooling, GAME_DESIGN worked example 11:14-12:34)
            yield return KeepWorking(() => Flag(HarbourFlags.SpitWalkable), 300);
            if (!Check("spit_walkable", Flag(HarbourFlags.SpitWalkable), State())) yield break;
            Log($"INFO the workboat's deck is {G.L.BoatPos.y - G.W.Sea:+0.00;-0.00} m against the sea");
            yield return MountLadder();
            if (!Check("on_ladder_to_spit", P.OnLadder, $"at {Fmt(P.transform.position)} prompt '{P.Prompt}'")) yield break;
            yield return ClimbToGround();
            if (!Check("on_the_spit", !P.OnLadder && P.transform.position.y < G.W.FloatY - 1.0f, $"at {Fmt(P.transform.position)} flags {P.Flags} sea {G.W.Sea:0.00}")) yield break;
            foreach (var sp in G.L.Spit) yield return Walk(new Vector3(sp.x, sp.y, sp.z), 0.5f);
            Face(G.L.BoatPos + Vector3.up * 1.0f);
            yield return new WaitForSecondsRealtime(0.3f);
            Shot("spit_walk", true);
            yield return Walk(BoatPoint(0f, -5.9f), 0.4f);
            yield return Walk(BoatPoint(0f, -4.7f), 0.4f);
            yield return Walk(BoatPoint(1.45f, -3.7f), 0.4f);   // round the crane pedestal and its console
            yield return Walk(BoatPoint(1.45f, -1.7f), 0.4f);
            yield return Walk(BoatPoint(1.0f, -1.6f), 0.3f);
            string under = Physics.Raycast(P.transform.position + Vector3.up * 0.5f, Vector3.down, out var uh, 3f, ~0, QueryTriggerInteraction.Ignore)
                ? $"{uh.collider.name} at {uh.point.y:0.00}" : "nothing";
            if (!Check("aboard", OnBoat(P.transform.position), $"at {Fmt(P.transform.position)} boat local {Fmt(BoatLocal(P.transform.position))} standing on {under} sea {G.W.Sea:0.00}")) yield break;

            // 11. the crane: lift the heavy pump out of its cradle and set it on the float's pad
            Face(G.H.CraneControls.position + Vector3.up * 0.5f);
            yield return null; yield return null;
            Log("INFO aiming at " + Target() + " prompt '" + P.Prompt + "'");
            yield return PressUse();
            yield return WaitFor(() => G.W.CraneOperator == G.Me, 2);
            if (!Check("crane_operator", G.W.CraneOperator == G.Me, $"operator {G.W.CraneOperator} prompt '{P.Prompt}'")) yield break;
            float speed = G.Speed; G.Speed = 2f;   // the crane at a playable pace: the bot steers it like a player
            var eye = G.W.Items[Slot.Heavy].Pos + Vector3.up * HarbourSim.LiftEyeHeight;
            yield return CraneTo(eye + Vector3.up * (HarbourSim.EyeBelowHook + 1.5f), 40);
            yield return CraneTo(eye + Vector3.up * HarbourSim.EyeBelowHook, 25);
            Log($"INFO hook eye {Fmt(G.L.JibTip(G.W.CraneSlew, G.W.CraneLuff) - Vector3.up * (G.W.CraneHoist + HarbourSim.EyeBelowHook))} pump eye {Fmt(eye)} slew {G.W.CraneSlew:0.0} luff {G.W.CraneLuff:0.0} hoist {G.W.CraneHoist:0.00}");
            yield return Press(p => { p.UseDown = true; return p; });
            yield return WaitFor(() => G.W.CraneHooked == Slot.Heavy, 2);
            if (!Check("hooked", G.W.CraneHooked == Slot.Heavy, $"hooked {G.W.CraneHooked} heavy {G.W.Items[Slot.Heavy].State}")) { G.Speed = speed; yield break; }
            var tipS = PropLibrary.Socket(G.H.CraneJib, "JibTip");
            if (tipS) Check("crane_model_tip", Vector3.Distance(tipS.position, G.L.JibTip(G.W.CraneSlew, G.W.CraneLuff)) < 0.1f,
                $"forged JibTip {Fmt(tipS.position)} vs layout {Fmt(G.L.JibTip(G.W.CraneSlew, G.W.CraneLuff))}");
            Face(G.W.Items[Slot.Heavy].Pos + Vector3.up * 0.5f);   // the hook on the tarped pump, not the console post
            yield return new WaitForSecondsRealtime(0.2f);
            Shot("crane_hooked", true);
            // up, round, out over the float, down onto the pad
            var pad = G.L.PadCouple(G.W.FloatY);
            float lift = HarbourSim.EyeBelowHook + HarbourSim.LiftEyeHeight;
            yield return CraneHoistTo(2.0f, 20);
            yield return CraneTo(pad + Vector3.up * (lift + 3.2f), 60, keepHoist: true);
            Shot("crane_swing", true);
            yield return CraneTo(pad + Vector3.up * (lift - 0.3f), 30);
            Log($"INFO load at {Fmt(G.W.Items[Slot.Heavy].Pos)} pad {Fmt(pad)}");
            yield return Press(p => { p.UseDown = true; return p; });
            yield return WaitFor(() => Flag(HarbourFlags.HeavyCoupled), 2);
            G.Speed = speed;
            if (!Check("heavy_coupled", Flag(HarbourFlags.HeavyCoupled), $"heavy {G.W.Items[Slot.Heavy].State} at {Fmt(G.W.Items[Slot.Heavy].Pos)} pad {Fmt(pad)}")) yield break;
            yield return new WaitForSecondsRealtime(0.5f);
            Check("cooling_doubled", G.W.Cooling > G.T.pumpStarterRated + 0.5f || G.W.Contract < 0, $"cooling {G.W.Cooling:0.00} (starter {G.T.pumpStarterRated})");
            Face(pad + Vector3.up * 0.8f);
            yield return new WaitForSecondsRealtime(0.2f);
            Shot("salvage_payoff", true);
            yield return Press(p => { p.Leave = true; return p; });
            yield return WaitFor(() => G.W.CraneOperator < 0, 2);
            Check("left_crane", G.W.CraneOperator < 0);

            // 12. HOLD R: the recovery winch hauls the operator back to the float
            float tw = Time.realtimeSinceStartup;
            while (!P.Winching && Time.realtimeSinceStartup - tw < 5f) { P.In = new Player.Pad { Winch = true }; yield return null; }
            P.In = default;
            yield return WaitFor(() => !P.Winching, 6);
            yield return new WaitForSecondsRealtime(0.5f);
            if (!Check("winched_home", G.L.OnFloatRect(P.transform.position) && P.transform.position.y > G.W.FloatY - 0.3f, Fmt(P.transform.position))) yield break;
            // the payoff up close: the salvaged pump coupled on the float's pad, with the boat it came from behind it
            yield return Walk(OnDeck(0.2f, -2.0f));   // walked, not teleported: the slice uses no shortcuts
            yield return Walk(OnDeck(0.4f, 1.6f));
            Face(G.L.OnFloat(G.L.PumpPad, G.W.FloatY) + Vector3.up * 0.7f);
            yield return new WaitForSecondsRealtime(1f);
            Shot("salvage_coupled", true);

            // 13. the overclocked rush, now that there is cooling for it, then THE BIG ONE
            int jobs0 = G.W.Jobs;
            yield return KeepWorking(() => G.W.Contract == G.T.ContractIndex("rush600"), 200, "rush600");
            if (!Check("rush_accepted", G.W.Contract == G.T.ContractIndex("rush600"), State())) yield break;
            Face(HardwarePosition(HardwareKind.Rack) + Vector3.up);
            yield return new WaitForSecondsRealtime(1f);
            Shot("rush_racks", true);
            int rushIdx = G.T.ContractIndex("rush600");
            yield return WaitFor(() => G.W.Contract != rushIdx, 120);
            Check("rush_paid", G.W.Jobs > jobs0 && G.W.LastDone == rushIdx, $"jobs {G.W.Jobs} last {G.W.LastDone} " + State());
            yield return KeepWorking(() => G.W.Contract == G.T.ContractIndex("final"), 240, "final");
            if (!Check("final_accepted", G.W.Contract == G.T.ContractIndex("final"), State())) yield break;
            yield return WaitFor(() => G.W.Phase == 1, 200);
            if (!Check("finale", G.W.Phase == 1, State())) yield break;
            Log("INFO finale " + State());
            yield return new WaitForSecondsRealtime(3.0f);
            Shot("finale_rise", true);
            yield return new WaitForSecondsRealtime(3.5f);
            Shot("finale_mark", true);
            yield return WaitFor(() => G.W.Phase == 2, 20);
            yield return new WaitForSecondsRealtime(0.8f);
            if (!Check("result_card", G.Hud.ResultShowing, $"phase {G.W.Phase}")) yield break;
            Shot("result", true);
            float drop = G.T.startSeaLevel - G.W.Sea;
            Log($"INFO result: lowered {drop:0.00} m, {G.W.Litres / 1e6:0.0} million litres, {G.W.Dogs} dogs, ${G.W.Earned} earned, {G.W.Jobs} jobs, harbour time {G.W.SimTime / 60:0}:{G.W.SimTime % 60:00}");
            G.Hud.DismissResult();
            yield return new WaitForSecondsRealtime(0.5f);

            // 14. still playable: walk, take a job
            var before = P.transform.position;
            yield return Walk(OnDeck(-0.8f, 0.6f));
            bool moved = (P.transform.position - before).magnitude > 0.5f;
            yield return KeepWorking(() => G.W.Contract >= 0, 10);
            Check("playable_after", moved && G.W.Contract >= 0 && G.Playing && !G.UiOpen, $"moved {moved} contract {G.W.Contract} ui {G.UiOpen}");
            Shot("after_finale", true);
        }

        /// <summary>Accept work whenever the rig is idle (preferring a given contract when the board offers it) until done.</summary>
        IEnumerator KeepWorking(Func<bool> done, float seconds, string prefer = null)
        {
            float t0 = Time.realtimeSinceStartup;
            int want = prefer != null ? G.T.ContractIndex(prefer) : -1;
            while (!done() && Time.realtimeSinceStartup - t0 < seconds)
            {
                if (G.W.Contract < 0 && G.W.Board != null && G.W.Board.Length > 0 && G.W.Phase != 1)
                {
                    int pick = G.W.Board.Contains((short)want) ? want : G.W.Board.Where(b => G.T.contracts[b].rush == 0).DefaultIfEmpty(G.W.Board[0]).First();
                    G.Accept(pick);
                    yield return WaitFor(() => G.W.Contract >= 0, 1);
                    Log($"INFO took {G.T.contracts[Math.Max(0, (int)G.W.Contract)].id}: " + State());
                }
                yield return new WaitForSecondsRealtime(0.25f);
            }
        }

        IEnumerator CarryCrate()
        {
            var g = G.L;
            yield return Walk(OnDeck(0f, -5.0f));
            yield return Walk(new Vector3(0f, 1f, -8.0f), 0.4f);
            yield return Walk(new Vector3(0f, 2f, -11.0f), 0.4f);
            var crate = G.W.Items[Slot.Crate].Pos;
            yield return Walk(crate + new Vector3(1.4f, 0, 0.6f), 0.35f);
            Face(crate + Vector3.up * 0.4f);
            yield return null; yield return null;
            Log("INFO aiming at " + Target() + " prompt '" + P.Prompt + "'");
            yield return PressUse();
            yield return WaitFor(() => G.HeldBy(G.Me) == Slot.Crate, 2);
            if (!Check("crate_grabbed", G.HeldBy(G.Me) == Slot.Crate, $"crate {G.W.Items[Slot.Crate].State} holder {G.W.Items[Slot.Crate].Holder}")) yield break;
            yield return Walk(new Vector3(0f, 2f, -11.0f), 0.4f);
            yield return Walk(new Vector3(0f, 1f, -8.0f), 0.4f);
            yield return Walk(OnDeck(0f, -5.0f));
            yield return Walk(OnDeck(g.FloatHalfX - 0.6f, 0.6f));
            P.Yaw = 90f; P.Pitch = -5f;
            yield return null;
            yield return Press(p => { p.Throw = true; return p; });
            yield return WaitFor(() => Flag(HarbourFlags.FloatDeployed), 5);
        }

        IEnumerator ClimbToGround()
        {
            float t0 = Time.realtimeSinceStartup;
            while (P.OnLadder && Time.realtimeSinceStartup - t0 < 15) { P.Yaw = 180f; P.Pitch = 20f; P.In = new Player.Pad { Move = new Vector2(0, -1) }; yield return null; }
            P.In = default;
            yield return new WaitForSecondsRealtime(0.3f);
        }

        Vector3 BoatPoint(float x, float z) => G.L.BoatPos + Quaternion.Euler(0, G.L.BoatYaw, 0) * new Vector3(x, 0, z);
        Vector3 BoatLocal(Vector3 w) => Quaternion.Euler(0, -G.L.BoatYaw, 0) * (w - G.L.BoatPos);
        bool OnBoat(Vector3 w) { var l = BoatLocal(w); return Mathf.Abs(l.x) < G.L.BoatBeam * 0.5f && Mathf.Abs(l.z) < G.L.BoatLength * 0.5f && w.y > G.L.BoatPos.y - 0.5f; }

        /// <summary>Steer the crane like a player (A/D, W/S, R/F) until the hook's eye is at a point.</summary>
        IEnumerator CraneTo(Vector3 hookEye, float seconds, bool keepHoist = false)
        {
            var L = G.L;
            var hook = hookEye + Vector3.up * HarbourSim.EyeBelowHook;   // HookPos is the block; the eye hangs below it
            var d = hook - L.CranePostTop;
            float slew = Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360f);
            float r = new Vector2(d.x, d.z).magnitude;
            float luff = Mathf.Clamp(Mathf.Acos(Mathf.Clamp(r / L.CraneJib, -1f, 1f)) * Mathf.Rad2Deg, L.LuffMin, L.LuffMax);
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < seconds)
            {
                var W = G.W;
                var tip = L.JibTip(W.CraneSlew, W.CraneLuff);
                float hoist = Mathf.Clamp(tip.y - hook.y, L.HoistMin, L.HoistMax);
                float es = Mathf.DeltaAngle(W.CraneSlew, slew), el = luff - W.CraneLuff, eh = keepHoist ? 0 : hoist - W.CraneHoist;
                if (Mathf.Abs(es) < 0.4f && Mathf.Abs(el) < 0.3f && Mathf.Abs(eh) < 0.06f) break;
                // only luff once the slew is close (swinging a load at full reach is how jibs fold)
                float ax = Mathf.Clamp(es / 10f, -1f, 1f);
                float ay = Mathf.Abs(es) < 15f ? -Mathf.Clamp(el / 4f, -1f, 1f) : 0f;   // W = boom out = lower the jib
                float az = Mathf.Abs(es) < 15f ? -Mathf.Clamp(eh / 0.8f, -1f, 1f) : 0f;  // R = hoist up (shorter cable)
                P.In = new Player.Pad { Move = new Vector2(ax, ay), Hoist = az };
                yield return null;
            }
            P.In = default;
            yield return new WaitForSecondsRealtime(0.5f);
        }

        IEnumerator CraneHoistTo(float hoist, float seconds)
        {
            float t0 = Time.realtimeSinceStartup;
            while (Mathf.Abs(G.W.CraneHoist - hoist) > 0.06f && Time.realtimeSinceStartup - t0 < seconds)
            {
                P.In = new Player.Pad { Hoist = -Mathf.Clamp((hoist - G.W.CraneHoist) / 0.8f, -1f, 1f) };
                yield return null;
            }
            P.In = default;
            yield return new WaitForSecondsRealtime(0.3f);
        }

        // ---------------------------------------------------------------- the fix's verbs

        IEnumerator PayOut(int reel, float metres)
        {
            var r = G.H.Reels[reel];
            var front = r.position + r.forward * 1.15f;
            yield return Walk(new Vector3(front.x, G.W.FloatY, front.z));
            Face(r.position + Vector3.up * 0.55f);
            yield return null; yield return null;
            Log("INFO aiming at " + Target() + " prompt '" + P.Prompt + "'");
            yield return HoldUse(() => G.W.Reels[reel].Payout >= metres, 12);
        }

        IEnumerator UnlatchHead()
        {
            yield return Walk(OnDeck(G.L.BracketHigh.x, 5.3f));   // beside the high bracket (moved west to x -1.23 with the dock ladder, 2026-12-03)
            Face(G.W.Items[Slot.Head].Pos + Vector3.up * 0.2f);
            yield return null; yield return null;
            Log("INFO aiming at " + Target() + " prompt '" + P.Prompt + "'");
            yield return PressUse();
            yield return WaitFor(() => G.HeldBy(G.Me) == Slot.Head, 2);
        }

        IEnumerator MountLadder()
        {
            var lp = G.L.DockLadder;
            yield return Walk(OnDeck(lp.x, lp.y - 1f));
            Face(new Vector3(lp.x, G.W.FloatY + .15f, lp.y - .12f));
            yield return null; yield return null;
            Log("INFO aiming at " + Target() + " prompt '" + P.Prompt + "'");
            yield return PressUse();
            yield return WaitFor(() => P.OnLadder, 1);
        }

        IEnumerator ClimbTo(float feetY)
        {
            float t0 = Time.realtimeSinceStartup;
            while (P.OnLadder && Mathf.Abs(P.transform.position.y - feetY) > 0.08f && Time.realtimeSinceStartup - t0 < 12)
            {
                P.Yaw = 180f; P.Pitch = 20f;
                P.In = new Player.Pad { Move = new Vector2(0, Mathf.Clamp((feetY - P.transform.position.y) * 2f, -1f, 1f)) };
                yield return null;
            }
            P.In = default;
            yield return null;
        }

        IEnumerator ClimbOut()
        {
            float t0 = Time.realtimeSinceStartup;
            while (P.OnLadder && Time.realtimeSinceStartup - t0 < 12) { P.Yaw = 180f; P.In = new Player.Pad { Move = new Vector2(0, 1) }; yield return null; }
            P.In = default;
            yield return new WaitForSecondsRealtime(0.3f);
        }

        IEnumerator LatchLow()
        {
            Face(G.L.SeatLow + Vector3.up * 0.3f);
            yield return null; yield return null;
            Log("INFO aiming at " + Target() + " prompt '" + P.Prompt + "' from " + Fmt(P.EyePos));
            yield return PressUse();
            yield return WaitFor(() => G.W.Items[Slot.Head].State == ItemState.Latched, 2);
        }

        IEnumerator Prime()
        {
            var primer = PropLibrary.Socket(G.H.Pump, "Primer");
            var pumpFront = G.H.Pump.position + G.H.Pump.forward * 1.05f;
            yield return Walk(new Vector3(pumpFront.x, G.W.FloatY, pumpFront.z));
            Face(primer ? primer.position : G.H.Pump.position + Vector3.up * 0.7f);
            yield return null; yield return null;
            Log("INFO aiming at " + Target() + " prompt '" + P.Prompt + "'");
            yield return HoldUse(() => G.W.Primed, 60);
        }

        /// <summary>The guest: join, stand by the pump, and confirm the failure arrives through the snapshot.</summary>
        IEnumerator FirstGuest()
        {
            yield return WaitFor(() => G.Playing && P != null, 40);
            if (!Check("joined", G.Playing && P != null, "status " + G.Status)) yield break;
            Check("guest_id", G.Me > 0, "player " + G.Me);
            yield return new WaitForSecondsRealtime(1f);
            yield return Walk(OnDeck(0.9f, 1.6f));
            Face(G.H.Pump.position + Vector3.up * 0.6f);
            yield return WaitFor(() => G.V.Avatars.Any(), 10);
            Check("sees_host_avatar", G.V.Avatars.Any(), $"{G.V.Avatars.Count()} avatars");
            Shot("guest_arrival");
            bool sawLatched = false, sawPrimed = false, sawPaid = false;
            float t0 = Time.realtimeSinceStartup;
            while ((G.W.Flags & (int)HarbourFlags.FirstFailure) == 0 && G.W.Air != 1 && Time.realtimeSinceStartup - t0 < 170)
            {
                if (G.W.Items[Slot.Head].State == ItemState.Latched) sawLatched = true;
                if (G.W.Primed) sawPrimed = true;
                if (G.W.Jobs > 0) sawPaid = true;
                if (G.V.Avatars.Any())
                {
                    var host = G.V.Avatars.First();
                    if (Time.frameCount % 90 == 0) Face(host.Root.position + Vector3.up * 1.2f);
                }
                yield return null;
            }
            bool failed = (G.W.Flags & (int)HarbourFlags.FirstFailure) != 0 || G.W.Air == 1;
            Check("guest_saw_latch", sawLatched, "head latched on the high bracket, through snapshots");
            Check("guest_saw_prime", sawPrimed);
            Check("guest_saw_payout", sawPaid, $"jobs {G.W.Jobs}");
            if (!Check("guest_saw_failure", failed, State())) yield break;
            Face(G.H.Pump.position + Vector3.up * 0.5f);
            yield return new WaitForSecondsRealtime(0.4f);
            Shot("guest_first_failure_pump", true);
            Face(G.L.SeatHigh(G.W.FloatY));
            yield return new WaitForSecondsRealtime(0.3f);
            Shot("guest_first_failure_intake");
            for (int i = 0; i < 20; i++) { Log($"INFO guest hears: pump {G.Pump.Describe()} | {G.V.DescribeHose(0)} | air {G.W.Air} rack1 {G.W.Racks[0].Temp:0.0}C state {G.W.Racks[0].State} banner '{G.W.Banner}'"); yield return new WaitForSecondsRealtime(0.25f); }

            // the crew fix: pay out line so the host can take the head down the ladder, then work the primer
            yield return PayOut(0, 7.0f);
            Check("guest_paid_out", G.W.Reels[0].Payout >= 6.9f, $"payout {G.W.Reels[0].Payout:0.0} m");
            yield return Prime();
            Check("guest_reprimed", G.W.Primed, $"prime hold {G.W.PrimeHold:0.00} air {G.W.Air} head {G.W.Items[0].State}");
            for (int i = 0; i < 8; i++) { Log($"INFO guest hears after the prime: pump {G.Pump.Describe()} | {G.V.DescribeHose(0)} | air {G.W.Air} flow {G.W.Flow:0.00}"); yield return new WaitForSecondsRealtime(0.25f); }
            yield return WaitFor(() => G.W.Items[Slot.Head].State == ItemState.Latched && G.W.Items[Slot.Head].Mount == 1, 40);
            Check("guest_saw_low_latch", G.W.Items[Slot.Head].State == ItemState.Latched && G.W.Items[Slot.Head].Mount == 1, $"head {G.W.Items[0].State} mount {G.W.Items[0].Mount}");
            Face(G.L.SeatLow);
            yield return new WaitForSecondsRealtime(0.5f);
            Shot("guest_fix_done");
        }
    }
}
