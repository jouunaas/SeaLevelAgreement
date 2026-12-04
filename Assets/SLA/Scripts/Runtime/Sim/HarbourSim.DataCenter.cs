using System;
using SLA.Net;
using UnityEngine;

namespace SLA.Sim
{
    public sealed partial class HarbourSim
    {
        public Func<HardwareKind, Vector3, int, bool> HardwareBlocked;
        public Func<Vector3, Vector3, bool> HardwareOccluded;
        public string[] PublicPrompts = Array.Empty<string>();
        int _lastPublicPrompt = -1;

        void StepDataCenter(float dt)
        {
            StepDelivery(dt);

            if (!DataCenter.Online(T, W) || Busy()) return;
            W.PublicRequestTime += dt * Mathf.Clamp(DataCenter.Rating(T, W), .25f, 1f) * DataCenter.ExpansionCapacity(T, W) * Startup.GpuSpeed(T, W);
            if (W.PublicRequestTime < T.publicRequestSeconds) return;
            W.PublicRequestTime -= T.publicRequestSeconds;
            W.PublicRequests++;
            UpdateSubscribers();
            int pay = W.Subscribers * T.payPerRequest;
            W.Money += pay;
            W.Earned += pay;
            W.PublicEarned += pay;
            if (PublicPrompts.Length == 0) return;

            int next = UnityEngine.Random.Range(0, PublicPrompts.Length - (PublicPrompts.Length > 1 && _lastPublicPrompt >= 0 ? 1 : 0));
            if (PublicPrompts.Length > 1 && _lastPublicPrompt >= 0 && next >= _lastPublicPrompt) next++;
            _lastPublicPrompt = next;
            Ev(EventKind.PublicPrompt, -1, pay, DataCenter.Position(L, W, HardwareKind.Computer), PublicPrompts[next]);
        }

        void QueueHardware(int index)
        {
            if (!HasQueuedHardware()) W.DeliveryWait = T.deliveryWaitSeconds;
            W.Hardware[index] = new HardwareWire { State = HardwareState.Queued, Holder = -1 };
        }

        bool HasQueuedHardware()
        {
            foreach (var item in W.Hardware)
                if (item.State == HardwareState.Queued) return true;
            return false;
        }

        void StepDelivery(float dt)
        {
            float waitAtStart = W.DeliveryWait;
            if (W.DeliveryWait > 0) W.DeliveryWait = Mathf.Max(0, W.DeliveryWait - dt);
            if (W.DeliveryFlight > 0)
            {
                W.DeliveryFlight += dt;
                if (W.DeliveryFlight >= DataCenter.DeliveryImpact)
                {
                    int delivered = 0;
                    for (int i = 0; i < W.Hardware.Length; i++)
                    {
                        if (W.Hardware[i].State != HardwareState.Delivering) continue;
                        W.Hardware[i].State = HardwareState.Delivered;
                        delivered++;
                    }
                    if (delivered > 0)
                        Ev(EventKind.DeliveryImpact, -1, delivered, L.OnFloat(L.DronePad, W.FloatY),
                            delivered == 1 ? "1 ITEM DELIVERED TO THE RAFT" : $"{delivered} ITEMS DELIVERED TO THE RAFT");
                }
                if (W.DeliveryFlight >= DataCenter.DeliveryEnd) W.DeliveryFlight = 0;
                return;
            }
            if (W.DeliveryWait > 0 || !HasQueuedHardware()) return;

            for (int i = 0; i < W.Hardware.Length; i++)
                if (W.Hardware[i].State == HardwareState.Queued) W.Hardware[i].State = HardwareState.Delivering;
            W.DeliveryFlight = Mathf.Max(.0001f, dt - waitAtStart);
        }

        void GrabHardware(sbyte p, int i)
        {
            if (Busy() || i < 0 || i >= W.Hardware.Length) return;
            var kind = (HardwareKind)i;
            ref var item = ref W.Hardware[i];
            if (!DataCenter.CanPickUp(W, kind) || !HardwareWithinReach(p, kind, 3.2f)) return;
            if (!TryHotbarPickup(p, DataCenter.Position(L, W, kind), out byte slot, out bool equip)) return;
            item.State = HardwareState.Held;
            item.Holder = p;
            item.HotbarSlot = slot;
            item.Selected = equip;
        }

        bool TryHotbarPickup(sbyte p, Vector3 location, out byte slot, out bool equip)
        {
            int hand = HeldBy(p);
            int active = DataCenter.Held(W, p);
            slot = 1;
            equip = hand < 0 && active < 0 && SalvageInventory.Stack(W, p).Kind == 0;
            if (hand >= 0 && hand != Slot.Crate) { RefuseOnce(p, "YOUR HANDS ARE FULL"); return false; }
            while (slot <= DataCenter.HotbarSize && DataCenter.InHotbar(W, p, slot) >= 0) slot++;
            if (slot <= DataCenter.HotbarSize) return true;
            equip = true;
            if (hand == Slot.Crate)
            {
                ref var crate = ref W.Items[Slot.Crate];
                slot = (byte)crate.Mount;
                crate.State = ItemState.Free;
                crate.Holder = crate.Mount = -1;
                crate.Pos = location + Vector3.up * .15f;
                _vel[Slot.Crate] = Vector3.zero;
                return true;
            }
            if (active < 0) { RefuseOnce(p, "SELECT A HOTBAR ITEM TO SWAP"); return false; }
            ref var outgoing = ref W.Hardware[active];
            slot = outgoing.HotbarSlot;
            ReleaseHardware(ref outgoing);
            outgoing.SetDown = L.OnFloatRect(location, -.75f) && Mathf.Abs(location.y - W.FloatY) < .25f;
            outgoing.DeckPosition = new Vector2(location.x, location.z);
            return true;
        }

        void SelectHardware(sbyte p, int slot)
        {
            int hand = HeldBy(p);
            if (Busy() || slot < 1 || slot > DataCenter.HotbarSize || (hand >= 0 && hand != Slot.Crate)) return;
            int selected = DataCenter.InHotbar(W, p, slot);
            SetSalvageSelection(p, slot);
            int previous = DataCenter.Held(W, p);
            if (previous >= 0) W.Hardware[previous].Selected = false;
            if (hand == Slot.Crate) W.Items[Slot.Crate].State = ItemState.Stowed;
            if (selected == DataCenter.IntakeCrate)
            {
                if (hand != Slot.Crate) W.Items[Slot.Crate].State = ItemState.Held;
            }
            else if (selected >= 0 && selected < DataCenter.Count && selected != previous) W.Hardware[selected].Selected = true;
        }

        void PlaceHardware(sbyte p, MAct action)
        {
            int i = DataCenter.Held(W, p);
            if (Busy() || i < 0 || action.A != i) return;
            if (!Players.TryGetValue(p, out var player) ||
                (player.Flags & (PFlags.Swimming | PFlags.Climbing | PFlags.Winching | PFlags.Crane)) != 0) return;
            var kind = (HardwareKind)i;
            var support = DataCenter.Support(kind);
            ref var item = ref W.Hardware[i];
            if (support != HardwareKind.Count)
            {
                if (kind == HardwareKind.ExtraServer && !DataCenter.Placed(W, HardwareKind.Server))
                { RefuseOnce(p, "FIT THE FIRST SERVER MODULE FIRST"); return; }
                if (!DataCenter.Placed(W, support) || !HardwareWithinReach(p, support, 3.2f))
                { RefuseOnce(p, "AIM AT THE INSTALLED " + DataCenter.Name(support)); return; }
                item.Turns = W.Hardware[(int)support].Turns;
            }
            else
            {
                var xz = new Vector2(action.V.x, action.V.z);
                if (!float.IsFinite(xz.x) || !float.IsFinite(xz.y) || action.B < 0 || action.B > 3) return;
                var at = L.OnFloat(xz, W.FloatY);
                var eye = Eye(p);
                if (Vector3.Distance(at, eye) > DataCenter.PlacementReach + .15f ||
                    HardwareOccluded?.Invoke(eye, at + Vector3.up * .05f) == true)
                { RefuseOnce(p, "AIM AT A CLEAR SPOT ON THE RAFT"); return; }
                string problem = DataCenter.DeckRule(L, kind, xz, action.B, W);
                if (problem == null && (HardwareBlocked?.Invoke(kind, at, action.B) == true ||
                    SomeoneInFootprint(kind, at, action.B) || HardwareInFootprint(kind, xz, action.B)))
                    problem = "THERE'S SOMETHING IN THE WAY";
                if (problem != null) { RefuseOnce(p, problem); return; }
                item.DeckPosition = xz;
                item.Turns = action.B;
            }
            item.State = HardwareState.Placed;
            item.Holder = -1;
            item.HotbarSlot = 0;
            item.Selected = item.SetDown = false;
            if (kind == HardwareKind.Server) InstallExpansionRack();
            else if (kind is HardwareKind.Table or HardwareKind.Rack) TryInstallCooling();
            Ev(EventKind.Clank, p, 1, DataCenter.Position(L, W, kind));
        }

        internal void InstallExpansionRack()
        {
            Set(HarbourFlags.Rack2);
            W.Racks[1] = new RackWire { Installed = true, Temp = T.rackAmbientC, Load = 1 };
            TryInstallCooling();
            RefreshBoard();
        }

        public static bool InFootprint(HardwareKind kind, Vector3 at, int turns, in PlayerWire player)
        {
            var d = player.Pos - at;
            var half = DataCenter.HalfFootprint(kind, turns);
            return Mathf.Abs(d.x) < half.x + .32f && Mathf.Abs(d.z) < half.y + .32f && d.y > -1.7f && d.y < DataCenter.Size(kind).y;
        }

        bool SomeoneInFootprint(HardwareKind kind, Vector3 at, int turns)
        {
            foreach (var player in Players.Values)
                if (InFootprint(kind, at, turns, player)) return true;
            return false;
        }

        bool HardwareInFootprint(HardwareKind kind, Vector2 at, int turns)
        {
            var other = kind == HardwareKind.Rack ? HardwareKind.Table : HardwareKind.Rack;
            if (!DataCenter.Placed(W, other)) return false;
            var item = W.Hardware[(int)other];
            var separation = at - item.DeckPosition;
            var clearance = DataCenter.HalfFootprint(kind, turns) + DataCenter.HalfFootprint(other, item.Turns);
            return Mathf.Abs(separation.x) < clearance.x && Mathf.Abs(separation.y) < clearance.y;
        }

        bool HardwareWithinReach(sbyte p, HardwareKind kind, float range)
        {
            var at = DataCenter.Position(L, W, kind) + Vector3.up * (DataCenter.Size(kind).y * .5f);
            return Vector3.Distance(Eye(p), at) <= range;
        }

        void ReturnHardware(sbyte p)
        {
            for (int i = 0; i < W.Hardware.Length; i++)
                if (W.Hardware[i].State == HardwareState.Held && W.Hardware[i].Holder == p) ReleaseHardware(ref W.Hardware[i]);
        }

        static void ReleaseHardware(ref HardwareWire item)
        {
            item.State = HardwareState.Delivered;
            item.Holder = -1;
            item.HotbarSlot = 0;
            item.Selected = item.SetDown = false;
        }

        void LinkHardware(sbyte p)
        {
            if (Busy() || W.WorkstationLinked || !DataCenter.Placed(W, HardwareKind.Computer) ||
                !HardwareWithinReach(p, HardwareKind.Computer, 3.2f)) return;
            if (!W.Racks[1].Installed) { RefuseOnce(p, "FIT A SERVER MODULE IN THE RACK FIRST"); return; }
            W.WorkstationLinked = true;
            RefreshBoard();
            UpdateSubscribers();
            Ev(EventKind.Toast, p, 0, default, "WORKSTATION LINKED. THE PUBLIC SERVICE NEEDS SEAWATER COOLING.");
        }
    }
}
