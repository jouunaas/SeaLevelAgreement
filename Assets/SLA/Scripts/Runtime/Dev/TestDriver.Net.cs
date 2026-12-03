using System.Collections;
using System.IO;
using System.Linq;
using SLA.Game;
using SLA.Net;
using SLA.Sim;
using SLA.World;
using UnityEngine;

namespace SLA.Dev
{
    // Multi-process scenarios (Tools/coop.py coop | drop | coopfour | save). Each role is its own hidden player; coop.py
    // compares their SYNC lines and result files. Dev verbs appear here only where the test is about the network or
    // the save file rather than the economy (money for an upgrade), and are named in the log when used.
    public sealed partial class TestDriver
    {
        /// <summary>One line of the shared state, for coop.py to pair across processes by harbour time.</summary>
        string Sync() => $"SYNC t {G.W.SimTime:0.00} sea {G.W.Sea:0.0000} float {G.W.FloatY:0.000} money {G.W.Money} contract {G.W.Contract} flags {G.W.Flags} " +
                         $"head {(int)G.W.Items[Slot.Head].State}/{G.W.Items[Slot.Head].Mount} flt {(int)G.W.Items[Slot.Float].State} crate {(int)G.W.Items[Slot.Crate].State} " +
                         $"racks {(G.W.Racks[0].Installed ? 1 : 0)}{(G.W.Racks[1].Installed ? 1 : 0)} reels {(G.W.Reels[0].Installed ? 1 : 0)}{(G.W.Reels[1].Installed ? 1 : 0)} jobs {G.W.Jobs} " +
                         $"hardware {string.Join("", G.W.Hardware.Select(item => (int)item.State))} linked {G.W.WorkstationLinked} public {G.W.PublicRequests}";

        IEnumerator SyncLog(float seconds, float every = 0.1f)
        {
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < seconds) { Log(Sync()); yield return new WaitForSecondsRealtime(every); }
        }

        string Signal(string name) => Path.Combine(Path.GetDirectoryName(Capture.Dir) ?? Capture.Dir, name);
        int Here => Session.Peers.Values.Count(p => p.Here);
        Views.Avatar AvatarOf(sbyte id) => G.V.Avatars.FirstOrDefault(a => a.Id == id);

        IEnumerator Joined(int expectId = -1)
        {
            yield return WaitFor(() => G.Playing && P != null, 40);
            if (!Check("joined", G.Playing && P != null, "status " + G.Status)) yield break;
            if (expectId >= 0) Check("player_id", G.Me == expectId, $"player {G.Me} (want {expectId})");
            yield return new WaitForSecondsRealtime(1.5f);   // a few snapshots into the buffer
        }

        IEnumerator GrabHead()
        {
            var head = G.W.Items[Slot.Head].Pos;
            yield return Walk(head + new Vector3(0.55f, 0, -0.95f));
            Face(head + Vector3.up * 0.4f);
            yield return null; yield return null;
            Log("INFO aiming at " + Target() + " prompt '" + P.Prompt + "'");
            yield return PressUse();
            yield return WaitFor(() => G.HeldBy(G.Me) == Slot.Head, 3);
        }

        // ================================================================ coop: host + guest + late joiner

        IEnumerator CoopHost()
        {
            yield return WaitFor(() => G.Playing && P != null, 20);
            if (!Check("playing", G.Playing && P != null)) yield break;
            yield return WaitFor(() => Here >= 2, 60);
            if (!Check("guest_here", Here >= 2, $"{Here} here")) yield break;

            // 1. the guest picks the intake head up: the host sees it in the guest's hands, not where it last lay
            yield return WaitFor(() => G.W.Items[Slot.Head].State == ItemState.Held && G.W.Items[Slot.Head].Holder > 0, 60);
            sbyte gid = G.W.Items[Slot.Head].Holder;
            if (!Check("guest_holds_head", G.W.Items[Slot.Head].State == ItemState.Held && gid > 0, $"head {G.W.Items[0].State} holder {gid}")) yield break;
            // Sampled only while the wire still says Held, after a 0.3 s settle: the first run measured the grab frame
            // (the view still easing from the deck) and the frames after the guest had latched it (2026-12-02).
            float worst = 0; int n = 0; bool shot = false;
            for (int i = 0; i < 30 && G.W.Items[Slot.Head].State == ItemState.Held; i++)
            {
                var av = AvatarOf(gid); var view = G.V.ItemView(Slot.Head);
                if (i >= 3 && av != null && view)
                {
                    float d = Vector3.Distance(view.position, av.Root.position + Vector3.up * 0.4f);
                    if (d > worst || i % 10 == 0) Log($"INFO held sample {i}: head view {Fmt(view.position)} wire {Fmt(G.W.Items[Slot.Head].Pos)}, avatar {av.Id} at {Fmt(av.Root.position)} wire {Fmt(av.Wire.Pos)}: {d:0.00} m");
                    worst = Mathf.Max(worst, d); n++;
                    if (!shot) { Face(av.Root.position + Vector3.up * 0.8f); }
                    if (!shot && n >= 3) { Shot("host_sees_guest_holding"); shot = true; }
                }
                yield return new WaitForSecondsRealtime(0.1f);
            }
            Check("host_sees_head_in_guest_hands", n >= 4 && worst < 1.2f, $"{n} samples while held, worst distance from the guest avatar's hip {worst:0.00} m");

            // 2. the guest latches it; the host primes and takes the first job
            yield return WaitFor(() => G.W.Items[Slot.Head].State == ItemState.Latched, 60);
            if (!Check("guest_latched", G.W.Items[Slot.Head].State == ItemState.Latched && G.W.Items[Slot.Head].Mount == 0, $"head {G.W.Items[0].State}/{G.W.Items[0].Mount}")) yield break;
            yield return Prime();
            if (!Check("primed", G.W.Primed)) yield break;
            G.Accept(G.T.ContractIndex("dog200"));

            // 3. an upgrade and a drop (dev money: this test is about the snapshot a late joiner gets, not the economy)
            Log("INFO dev: money set to 2000 for the upgrades");
            G.Act(new MAct { Verb = Verb.Dev, A = 1, F = 2000 });
            yield return WaitFor(() => G.W.Money == 2000, 2);
            G.Buy(G.T.ShopIndex("float"));
            yield return WaitFor(() => Flag(HarbourFlags.FloatBought), 2);
            yield return AssembleRack();
            if (!Check("upgrades_bought", Flag(HarbourFlags.FloatBought) && Flag(HarbourFlags.Rack2), $"money {G.W.Money}")) yield break;
            yield return CarryCrate();
            if (!Check("float_deployed", Flag(HarbourFlags.FloatDeployed), $"crate {G.W.Items[Slot.Crate].State}")) yield break;
            yield return KeepWorking(() => G.T.startSeaLevel - G.W.Sea >= 0.6f, 150);
            if (!Check("water_dropped", G.T.startSeaLevel - G.W.Sea >= 0.6f, State())) yield break;

            // 4. now the late joiner
            File.WriteAllText(Signal("late.go"), State());
            yield return WaitFor(() => Here >= 3, 90);
            if (!Check("late_here", Here >= 3, $"{Here} here")) yield break;
            yield return new WaitForSecondsRealtime(2f);
            yield return SyncLog(8f);
            Check("host_sees_two_avatars", G.V.Avatars.Count() >= 2, $"{G.V.Avatars.Count()} avatars");
            Shot("host_three_crew", true);
            // the invite a friend reads: the pause menu shows this PC's LAN address and the port (logged masked)
            G.Paused = true;
            yield return new WaitForSecondsRealtime(0.4f);
            Shot("host_pause_invite", true);
            string shown = SLA.UI.Hud.LocalAddresses;
            string masked = string.Join("  ", System.Array.ConvertAll(shown.Split(new[] { "  " }, System.StringSplitOptions.RemoveEmptyEntries),
                ip => { var o = ip.Split('.'); return o.Length == 4 ? $"{o[0]}.{o[1]}.x.x" : ip; }));
            Check("invite_shows_address", !shown.StartsWith("THIS PC"), $"pause menu shows {masked} port {Session.I.Port}");
            G.Paused = false;
            yield return WaitFor(() => File.Exists(Signal("late.done")), 30);
        }

        IEnumerator CoopGuest()
        {
            yield return Joined(1);
            if (_failed) yield break;
            yield return GrabHead();
            if (!Check("guest_grabbed", G.HeldBy(G.Me) == Slot.Head, $"head {G.W.Items[0].State} holder {G.W.Items[0].Holder}")) yield break;
            // carry it round the deck for the host to watch, then latch it high
            // east of reel 1 (-0.6, 3.5) both ways: the straight line clipped its collider and the walk stuck (2026-12-02)
            yield return Walk(OnDeck(-1.0f, 2.0f));
            yield return Walk(OnDeck(0.35f, 2.6f));
            yield return Walk(OnDeck(0.35f, 4.6f));
            yield return Walk(OnDeck(G.L.BracketHigh.x, 5.3f));   // beside the high bracket (moved west to x -1.23 with the dock ladder, 2026-12-03)
            Face(G.L.SeatHigh(G.W.FloatY) + Vector3.up * 0.7f);
            // let the host's copy of our position catch up before asking: the sim checks reach on the host
            yield return new WaitForSecondsRealtime(0.5f);
            for (int attempt = 0; attempt < 2 && G.W.Items[Slot.Head].State != ItemState.Latched; attempt++)
            {
                Log("INFO aiming at " + Target() + " prompt '" + P.Prompt + "'");
                yield return PressUse();
                yield return WaitFor(() => G.W.Items[Slot.Head].State == ItemState.Latched, 3);
            }
            Check("guest_latched", G.W.Items[Slot.Head].State == ItemState.Latched, $"head {G.W.Items[0].State}");
            yield return Walk(OnDeck(0.35f, 4.6f));
            yield return Walk(OnDeck(0.35f, 2.6f));
            yield return Walk(OnDeck(-0.8f, 1.0f));
            yield return WaitFor(() => G.W.Players != null && G.W.Players.Length >= 3, 240);
            Check("guest_sees_late_joiner", G.W.Players != null && G.W.Players.Length >= 3);
            yield return new WaitForSecondsRealtime(2f);
            yield return SyncLog(8f);
            yield return WaitFor(() => File.Exists(Signal("late.done")), 30);
        }

        IEnumerator CoopLate()
        {
            yield return Joined(2);
            if (_failed) yield break;
            var W = G.W;
            Log("INFO late joiner's first view " + State());
            Check("late_sees_upgrades", Flag(HarbourFlags.FloatBought) && Flag(HarbourFlags.FloatDeployed) && Flag(HarbourFlags.Rack2) && W.Racks[1].Installed && W.Reels[1].Installed, $"flags {W.Flags}");
            Check("late_sees_drop", G.T.startSeaLevel - W.Sea >= 0.55f && Mathf.Abs(Look.I.SeaLevel - W.Sea) < 0.01f, $"sea {W.Sea:0.000} ocean drawn at {Look.I.SeaLevel:0.000}");
            var fv = G.V.ItemView(Slot.Float);
            var fw = W.Items[Slot.Float].Pos;
            Check("late_sees_floating_intake", W.Items[Slot.Float].State == ItemState.Floating && fv && fv.gameObject.activeInHierarchy && new Vector2(fv.position.x - fw.x, fv.position.z - fw.z).magnitude < 1.0f, $"float {W.Items[Slot.Float].State} view {(fv ? Fmt(fv.position) : "none")} wire {Fmt(fw)}");
            Check("late_sees_rack2_and_reel2", HardwareStatus(HardwareKind.Server) == HardwareState.Placed && G.H.Reels[1].gameObject.activeInHierarchy);
            Check("late_sees_head_latched", W.Items[Slot.Head].State == ItemState.Latched && W.Items[Slot.Head].Mount == 0, $"head {W.Items[0].State}/{W.Items[0].Mount}");
            Check("late_sees_float_grounded", Flag(HarbourFlags.FloatGrounded) && Mathf.Abs(W.FloatY - G.L.DeckGrounded) < 0.01f, $"float {W.FloatY:0.000}");
            yield return WaitFor(() => G.V.Avatars.Count() >= 2, 5);
            Check("late_sees_crew", G.V.Avatars.Count() >= 2, $"{G.V.Avatars.Count()} avatars");
            Face(G.W.Items[Slot.Float].Pos);
            yield return new WaitForSecondsRealtime(0.3f);
            Shot("late_arrival", true);
            yield return SyncLog(8f);
            File.WriteAllText(Signal("late.done"), State());
        }

        // ================================================================ drop: a guest disconnects holding the intake

        IEnumerator DropHost()
        {
            yield return WaitFor(() => G.Playing && P != null, 20);
            if (!Check("playing", G.Playing && P != null)) yield break;
            yield return WaitFor(() => Here >= 2, 60);
            if (!Check("guest_here", Here >= 2)) yield break;
            yield return WaitFor(() => G.W.Items[Slot.Head].State == ItemState.Held && G.W.Items[Slot.Head].Holder == 1, 60);
            if (!Check("guest_holds_head", G.W.Items[Slot.Head].Holder == 1, $"head {G.W.Items[0].State} holder {G.W.Items[0].Holder}")) yield break;
            yield return WaitFor(() => !Session.Peers.TryGetValue(1, out var p) || !p.Here, 60);
            Check("guest_gone", !Session.Peers.TryGetValue(1, out var gp) || !gp.Here);
            yield return null;
            Check("head_released", G.W.Items[Slot.Head].State != ItemState.Held, $"head {G.W.Items[0].State}");
            yield return WaitFor(() => G.W.Items[Slot.Head].State is ItemState.Resting or ItemState.Floating, 8);
            var h = G.W.Items[Slot.Head];
            bool onDeck = h.State == ItemState.Resting && G.L.OnFloatRect(h.Pos) && Mathf.Abs(h.Pos.y - G.W.FloatY) < 0.6f;
            bool swimmable = h.State == ItemState.Floating && G.L.OnFloatRect(h.Pos, 4f);
            Check("head_landed_reachable", onDeck || swimmable, $"head {h.State} at {Fmt(h.Pos)} (deck {G.W.FloatY:0.00}, sea {G.W.Sea:0.00})");
            Face(h.Pos);
            yield return new WaitForSecondsRealtime(0.3f);
            Shot("head_after_drop");
            // the same participant comes back: the same player slot
            yield return WaitFor(() => Session.Peers.TryGetValue(1, out var p) && p.Here, 90);
            Check("rejoined_same_slot", Session.Peers.TryGetValue(1, out var rp) && rp.Here && rp.Pid == "pid-guest", rp != null ? $"slot 1 pid {rp.Pid} here {rp.Here}" : "no slot 1");
            Check("no_new_slot", !Session.Peers.ContainsKey(2), string.Join(",", Session.Peers.Keys));
            yield return WaitFor(() => G.W.Items[Slot.Head].State == ItemState.Held && G.W.Items[Slot.Head].Holder == 1, 40);
            Check("rejoiner_regrabbed", G.W.Items[Slot.Head].Holder == 1, $"head {G.W.Items[0].State} holder {G.W.Items[0].Holder}");
            yield return WaitFor(() => File.Exists(Signal("rejoin.done")), 20);
        }

        IEnumerator DropGuest()
        {
            yield return Joined(1);
            if (_failed) yield break;
            yield return GrabHead();
            if (!Check("guest_grabbed", G.HeldBy(G.Me) == Slot.Head)) yield break;
            yield return Walk(OnDeck(1.2f, 1.5f));
            yield return new WaitForSecondsRealtime(0.5f);
            Log("INFO pulling the plug while holding the intake at " + Fmt(P.transform.position));
            Finish();
            System.Diagnostics.Process.GetCurrentProcess().Kill();   // a crash, not a goodbye: no disconnect message
        }

        IEnumerator DropRejoin()
        {
            yield return Joined(1);
            if (_failed) yield break;
            Check("rejoin_same_id", G.Me == 1, "player " + G.Me);
            yield return GrabHead();
            Check("rejoin_grabbed", G.HeldBy(G.Me) == Slot.Head, $"head {G.W.Items[0].State} at {Fmt(G.W.Items[0].Pos)}");
            yield return new WaitForSecondsRealtime(1f);
            File.WriteAllText(Signal("rejoin.done"), State());
        }

        // ================================================================ coopfour: two BUYs at once

        IEnumerator FourHost()
        {
            yield return WaitFor(() => G.Playing && P != null, 20);
            if (!Check("playing", G.Playing && P != null)) yield break;
            yield return WaitFor(() => Here >= 4, 90);
            if (!Check("four_here", Here >= 4, $"{Here} here")) yield break;
            yield return new WaitForSecondsRealtime(3f);
            Check("host_sees_three", G.V.Avatars.Count() == 3, $"{G.V.Avatars.Count()} avatars");
            int purchases = 0; System.Action<MEvent> count = e => { if (e.Kind == EventKind.Purchase) purchases++; };
            G.EventSeen += count;
            Log("INFO dev: money set to 1000 (the go signal: two guests press BUY on the same rack when they see it)");
            G.Act(new MAct { Verb = Verb.Dev, A = 1, F = 1000 });
            yield return new WaitForSecondsRealtime(4f);
            G.EventSeen -= count;
            int price = G.T.shop[G.T.ShopIndex("rack2")].price;
            Check("one_purchase", HardwareStatus(HardwareKind.Rack) != HardwareState.Unordered && purchases == 1 && G.W.Money == 1000 - price,
                $"rack order {HardwareStatus(HardwareKind.Rack)} purchases {purchases} money {G.W.Money} (want {1000 - price})");
            Shot("four_crew", true);
            yield return SyncLog(3f, 0.25f);
            yield return new WaitForSecondsRealtime(3f);
        }

        IEnumerator FourGuest()
        {
            yield return Joined();
            if (_failed) yield break;
            bool buyer = _role == "guest2" || _role == "guest3";
            string mine = null, refused = null;
            G.EventSeen += e =>
            {
                if (e.Kind == EventKind.Purchase && e.Player == G.Me) mine = e.Text;
                if (e.Text != null && e.Text.StartsWith("ALREADY ORDERED")) refused = e.Text;
            };
            yield return WaitFor(() => G.V.Avatars.Count() == 3, 60);
            Check("sees_three_others", G.V.Avatars.Count() == 3, $"{G.V.Avatars.Count()} avatars");
            if (buyer)
            {
                // open the terminal like a player and press BUY the moment the money shows up
                yield return Walk(OnDeck(-1.15f, -.55f));
                G.OpenTerminal(); G.Hud.Tab = 1;
                yield return WaitFor(() => G.W.Money >= 1000, 90);
                G.Buy(G.T.ShopIndex("rack2"));
                Log($"INFO pressed BUY at t {G.W.SimTime:0.00} (real {Time.realtimeSinceStartup:0.000})");
                yield return new WaitForSecondsRealtime(3f);
                Shot(_role + "_after_buy", true);
                G.CloseTerminal();
                Check("bought_xor_refused", (mine != null) ^ (refused != null), $"bought '{mine}' refused '{refused}'");
                Log("BUY " + (mine != null ? "bought" : refused != null ? "refused" : "nothing"));
            }
            else yield return WaitFor(() => HardwareStatus(HardwareKind.Rack) != HardwareState.Unordered, 100);
            yield return new WaitForSecondsRealtime(4f);
        }

        // ================================================================ save: quit and continue

        string SaveSummary()
        {
            var W = G.W;
            string items = string.Join(" ", Enumerable.Range(0, Slot.Count).Select(i => $"{(int)W.Items[i].State}/{W.Items[i].Mount}@{W.Items[i].Pos.x:0.0},{W.Items[i].Pos.y:0.0},{W.Items[i].Pos.z:0.0}"));
            return $"t {W.SimTime:0.0} sea {W.Sea:0.000} litres {W.Litres / 1e6:0.000} money {W.Money} earned {W.Earned} dogs {W.Dogs} jobs {W.Jobs} flags {W.Flags} " +
                   $"contract {W.Contract} work {W.Work:0} primed {W.Primed} payout {W.Reels[0].Payout:0.0}/{W.Reels[1].Payout:0.0} racks {(W.Racks[0].Installed ? 1 : 0)}{(W.Racks[1].Installed ? 1 : 0)} items {items}";
        }

        IEnumerator SaveFirst()
        {
            yield return WaitFor(() => G.Playing && P != null, 20);
            if (!Check("playing", G.Playing && P != null)) yield break;
            yield return GrabHead();
            yield return Walk(OnDeck(G.L.BracketHigh.x, 5.3f));   // beside the high bracket (moved west to x -1.23 with the dock ladder, 2026-12-03)
            Face(G.L.SeatHigh(G.W.FloatY) + Vector3.up * 0.7f);
            yield return null; yield return null;
            yield return PressUse();
            yield return Prime();
            G.Accept(G.T.ContractIndex("dog200"));
            yield return WaitFor(() => G.W.Jobs >= 1, 90);
            if (!Check("earned", G.W.Jobs >= 1, State())) yield break;
            G.Accept(G.T.ContractIndex("beach300"));
            yield return new WaitForSecondsRealtime(1f);
            G.Speed = 0;   // hold the harbour still while it is written
            yield return null;
            SaveGame.Save(G.Sim.W);
            Log("SAVED " + SaveSummary());
            Check("saved", File.Exists(SaveGame.Path), SaveGame.Path);
        }

        IEnumerator SaveContinue()
        {
            G.Speed = 0;
            yield return WaitFor(() => G.Playing && P != null, 20);
            if (!Check("continued", G.Playing && P != null && G.Sim != null)) yield break;
            Log("LOADED " + SaveSummary());
            G.Speed = 1;
            yield return new WaitForSecondsRealtime(3f);
            Check("still_running", G.W.Primed && G.W.Contract >= 0, State());
        }
    }
}
