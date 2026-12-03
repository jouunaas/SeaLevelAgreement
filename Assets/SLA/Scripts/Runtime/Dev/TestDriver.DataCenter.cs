using System;
using System.Collections;
using SLA.Net;
using SLA.Sim;
using UnityEngine;

namespace SLA.Dev
{
    public sealed partial class TestDriver
    {
        int HardwarePrice(HardwareKind kind) => G.T.shop[G.T.ShopIndex(DataCenter.ShopId(kind))].price;
        Vector3 HardwarePosition(HardwareKind kind) => DataCenter.Position(G.L, G.W, kind);
        HardwareState HardwareStatus(HardwareKind kind) => G.W.Hardware[(int)kind].State;

        IEnumerator OrderHardware(params HardwareKind[] kinds)
        {
            yield return Walk(OnDeck(-1.25f, -.45f));
            Face(G.H.Terminal.position + Vector3.up * 1.3f);
            yield return null;
            yield return PressUse();
            if (!Check("hardware_terminal_open", G.TerminalOpen, P.Prompt)) yield break;
            G.Hud.Tab = 1;
            foreach (var kind in kinds) G.Buy(G.T.ShopIndex(DataCenter.ShopId(kind)));
            yield return WaitFor(() => HardwareStatus(kinds[0]) != HardwareState.Unordered, 2);
            Shot("equipment_orders", true);
            G.CloseTerminal();
        }

        IEnumerator GrabHardware(HardwareKind kind)
        {
            yield return WaitFor(() => HardwareStatus(kind) == HardwareState.Delivered,
                G.T.deliveryWaitSeconds + DataCenter.DeliveryEnd + 5);
            if (!Check("delivery_" + kind, HardwareStatus(kind) == HardwareState.Delivered, HardwareStatus(kind).ToString())) yield break;
            var at = HardwarePosition(kind);
            var approach = at + Vector3.right * (at.x > 0 ? 1f : -1f);
            if (at.x > 0) yield return Walk(OnDeck(1.6f, .35f));
            else yield return Walk(OnDeck(-1.55f, .25f));
            yield return Walk(approach);
            Face(at + Vector3.up * (DataCenter.Size(kind).y * .54f));
            yield return null;
            yield return PressUse();
            yield return WaitFor(() => DataCenter.Held(G.W, G.Me) == (int)kind, 2);
            Check("pickup_" + kind, DataCenter.Held(G.W, G.Me) == (int)kind, $"at {Fmt(P.transform.position)} looking at {Target()}");
        }

        IEnumerator PlaceDeckHardware(HardwareKind kind, Vector3 feet, Vector3 at, bool turn = false)
        {
            yield return Walk(feet);
            Face(at);
            yield return null;
            if (turn) yield return Press(p => { p.AltDown = true; return p; });
            if (turn) Shot("table_placement", true);
            yield return PressUse();
            yield return WaitFor(() => HardwareStatus(kind) == HardwareState.Placed, 2);
            Check("place_" + kind, HardwareStatus(kind) == HardwareState.Placed, $"at {Fmt(P.transform.position)} prompt '{P.Prompt}'");
        }

        IEnumerator AssembleRack(bool order = true)
        {
            if (order) yield return OrderHardware(HardwareKind.Rack, HardwareKind.Server);
            if (_failed) yield break;
            yield return GrabHardware(HardwareKind.Rack);
            if (_failed) yield break;
            yield return PlaceDeckHardware(HardwareKind.Rack, OnDeck(.55f, -2.55f), OnDeck(1.85f, -2.75f));
            if (_failed) yield break;
            Check("cabinet_empty", !G.W.Racks[1].Installed);
            yield return GrabHardware(HardwareKind.Server);
            if (_failed) yield break;
            yield return Walk(OnDeck(.67f, -2.58f));
            Face(HardwarePosition(HardwareKind.Rack) + Vector3.up * .86f);
            yield return null;
            yield return PressUse();
            yield return WaitFor(() => HardwareStatus(HardwareKind.Server) == HardwareState.Placed, 2);
            Check("server_racked", HardwareStatus(HardwareKind.Server) == HardwareState.Placed && G.W.Racks[1].Installed, P.Prompt);
        }

        IEnumerator DataCenterPlay()
        {
            yield return FirstHost();
            if (_failed) yield break;
            int budget = HardwarePrice(HardwareKind.Table) + HardwarePrice(HardwareKind.Computer) +
                HardwarePrice(HardwareKind.Rack) + 2 * HardwarePrice(HardwareKind.Server);
            yield return KeepWorking(() => G.W.Money >= budget, 155);
            if (!Check("equipment_budget", G.W.Money >= budget, State())) yield break;
            yield return OrderHardware(HardwareKind.Table, HardwareKind.Computer, HardwareKind.Rack, HardwareKind.Server);
            if (_failed) yield break;
            if (!Check("orders_waiting_for_drone", G.W.DeliveryWait > 0 && G.W.DeliveryFlight == 0 &&
                HardwareStatus(HardwareKind.Table) == HardwareState.Queued &&
                HardwareStatus(HardwareKind.Server) == HardwareState.Queued)) yield break;
            Face(G.L.OnFloat(G.L.DronePad, G.W.FloatY) + Vector3.up * 3f);
            yield return WaitFor(() => G.W.DeliveryFlight > 0, G.T.deliveryWaitSeconds + 3);
            if (!Check("one_shared_flight", G.W.DeliveryFlight > 0 &&
                HardwareStatus(HardwareKind.Table) == HardwareState.Delivering &&
                HardwareStatus(HardwareKind.Computer) == HardwareState.Delivering &&
                HardwareStatus(HardwareKind.Rack) == HardwareState.Delivering &&
                HardwareStatus(HardwareKind.Server) == HardwareState.Delivering)) yield break;
            yield return new WaitForSecondsRealtime(1.7f);
            Shot("drone_approach", true);
            yield return GrabHardware(HardwareKind.Table);
            if (_failed) yield break;
            if (!Check("one_shared_drop", HardwareStatus(HardwareKind.Computer) == HardwareState.Delivered &&
                HardwareStatus(HardwareKind.Rack) == HardwareState.Delivered &&
                HardwareStatus(HardwareKind.Server) == HardwareState.Delivered)) yield break;
            int tableSlot = G.W.Hardware[(int)HardwareKind.Table].HotbarSlot;
            yield return Press(p => { p.HotbarKey = (byte)tableSlot; return p; });
            yield return WaitFor(() => DataCenter.Held(G.W, G.Me) < 0, 2);
            if (!Check("table_stowed", DataCenter.Held(G.W, G.Me) < 0 &&
                DataCenter.InHotbar(G.W, G.Me, tableSlot) == (int)HardwareKind.Table, "same key empties the hand")) yield break;
            yield return Press(p => { p.HotbarKey = (byte)tableSlot; return p; });
            yield return WaitFor(() => DataCenter.Held(G.W, G.Me) == (int)HardwareKind.Table, 2);
            if (!Check("table_reselected", DataCenter.Held(G.W, G.Me) == (int)HardwareKind.Table)) yield break;
            G.Act(new MAct { Verb = Verb.HardwarePlace, A = (short)HardwareKind.Table, V = new Vector3(-3.3f, G.W.FloatY, .5f) });
            yield return null;
            Check("outside_deck_rejected", HardwareStatus(HardwareKind.Table) == HardwareState.Held);
            yield return PlaceDeckHardware(HardwareKind.Table, OnDeck(-.7f, -2.0f), OnDeck(-1.93f, -2.03f), true);
            if (_failed) yield break;
            Check("table_rotated", G.W.Hardware[(int)HardwareKind.Table].Turns == 1);
            yield return GrabHardware(HardwareKind.Computer);
            if (_failed) yield break;
            yield return Walk(OnDeck(-.7f, -2.0f));
            Face(HardwarePosition(HardwareKind.Table) + Vector3.up * .86f);
            yield return null;
            yield return PressUse();
            yield return WaitFor(() => HardwareStatus(HardwareKind.Computer) == HardwareState.Placed, 2);
            if (!Check("pc_assembled", HardwareStatus(HardwareKind.Computer) == HardwareState.Placed, P.Prompt)) yield break;
            yield return AssembleRack(false);
            if (_failed) yield break;
            yield return OrderHardware(HardwareKind.ExtraServer);
            if (_failed) yield break;
            yield return GrabHardware(HardwareKind.ExtraServer);
            if (_failed) yield break;
            yield return Walk(OnDeck(.67f, -2.58f));
            Face(HardwarePosition(HardwareKind.Rack) + Vector3.up);
            yield return null;
            yield return PressUse();
            yield return WaitFor(() => HardwareStatus(HardwareKind.ExtraServer) == HardwareState.Placed, 2);
            if (!Check("second_server_racked", HardwareStatus(HardwareKind.ExtraServer) == HardwareState.Placed, P.Prompt)) yield break;
            yield return Walk(OnDeck(-.7f, -2f));
            Face(HardwarePosition(HardwareKind.Computer) + Vector3.up * .29f);
            yield return null;
            yield return PressUse();
            yield return WaitFor(() => G.W.WorkstationLinked, 2);
            if (!Check("pc_linked", G.W.WorkstationLinked, P.Prompt)) yield break;
            string prompt = null;
            Action<MEvent> hearPrompt = e => { if (e.Kind == EventKind.PublicPrompt) prompt = e.Text; };
            G.EventSeen += hearPrompt;
            Face(HardwarePosition(HardwareKind.Computer) + Vector3.up * 1.10f);
            yield return WaitFor(() => prompt != null, 36);
            G.EventSeen -= hearPrompt;
            if (!Check("public_request", prompt != null && G.W.PublicEarned > 0 && G.W.Subscribers > 0, prompt)) yield break;
            yield return new WaitForSecondsRealtime(.8f);
            Shot("public_prompt", true);
            G.OpenTerminal(); G.Hud.Tab = 4;
            yield return new WaitForSecondsRealtime(.3f);
            Shot("data_center_performance", true);
            G.CloseTerminal();
        }
    }
}
