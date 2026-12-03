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
            int flying = -1, queued = -1;
            for (int i = 0; i < W.Hardware.Length; i++)
            {
                var item = W.Hardware[i];
                if (item.Flight > 0) flying = i;
                if (item.State == HardwareState.Queued && (queued < 0 || item.Order < W.Hardware[queued].Order)) queued = i;
            }

            if (flying >= 0)
            {
                ref var item = ref W.Hardware[flying];
                item.Flight += dt;
                if (item.State == HardwareState.Delivering && item.Flight >= DataCenter.DeliveryImpact)
                {
                    item.State = HardwareState.Delivered;
                    var kind = (HardwareKind)flying;
                    Ev(EventKind.DeliveryImpact, -1, flying, DataCenter.Position(L, W, kind), DataCenter.Name(kind) + " DELIVERED TO THE RAFT");
                }
                if (item.Flight >= DataCenter.DeliveryEnd) item.Flight = 0;
            }
            else if (queued >= 0)
            {
                W.Hardware[queued].State = HardwareState.Delivering;
                W.Hardware[queued].Flight = dt;
            }

            if (!DataCenter.Online(T, W) || Busy()) return;
            W.PublicRequestTime += dt * Mathf.Clamp(DataCenter.Rating(T, W), .25f, 1f) * DataCenter.ExpansionCapacity(T, W);
            if (W.PublicRequestTime < T.publicRequestSeconds) return;
            W.PublicRequestTime -= T.publicRequestSeconds;
            W.PublicRequests++;
            W.Subscribers = Mathf.Min(T.maxSubscribers, T.launchSubscribers + W.PublicRequests / T.requestsPerSubscriber);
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

        void GrabHardware(sbyte p, int i)
        {
            if (Busy() || i < 0 || i >= DataCenter.Count || HeldBy(p) >= 0 || DataCenter.Held(W, p) >= 0) return;
            var kind = (HardwareKind)i;
            ref var item = ref W.Hardware[i];
            var child = DataCenter.MountedPart(kind);
            if (item.State != HardwareState.Delivered && (item.State != HardwareState.Placed || child == HardwareKind.Count)) return;
            if (item.State == HardwareState.Placed && DataCenter.Placed(W, child)) { RefuseOnce(p, "THE ASSEMBLED STATION IS FIXED IN PLACE"); return; }
            if (!HardwareWithinReach(p, kind, 3.2f)) return;
            item.State = HardwareState.Held;
            item.Holder = p;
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
                string problem = DataCenter.DeckRule(L, kind, xz, action.B);
                if (problem == null && (HardwareBlocked?.Invoke(kind, at, action.B) == true ||
                    SomeoneInFootprint(kind, at, action.B) || HardwareInFootprint(kind, xz, action.B)))
                    problem = "THERE'S SOMETHING IN THE WAY";
                if (problem != null) { RefuseOnce(p, problem); return; }
                item.DeckPosition = xz;
                item.Turns = action.B;
            }
            item.State = HardwareState.Placed;
            item.Holder = -1;
            if (kind == HardwareKind.Server) InstallExpansionRack();
            Ev(EventKind.Clank, p, 1, DataCenter.Position(L, W, kind));
        }

        internal void InstallExpansionRack()
        {
            Set(HarbourFlags.Rack2);
            W.Racks[1] = new RackWire { Installed = true, Temp = T.rackAmbientC, Load = 1 };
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
            int i = DataCenter.Held(W, p);
            if (i < 0) return;
            W.Hardware[i].State = HardwareState.Delivered;
            W.Hardware[i].Holder = -1;
        }

        void LinkHardware(sbyte p)
        {
            if (Busy() || W.WorkstationLinked || !DataCenter.Placed(W, HardwareKind.Computer) ||
                !HardwareWithinReach(p, HardwareKind.Computer, 3.2f)) return;
            if (!W.Racks[1].Installed) { RefuseOnce(p, "FIT A SERVER MODULE IN THE RACK FIRST"); return; }
            W.WorkstationLinked = true;
            W.Subscribers = Mathf.Max(W.Subscribers, T.launchSubscribers);
            Ev(EventKind.Toast, p, 0, default, "WORKSTATION LINKED. THE PUBLIC SERVICE NEEDS SEAWATER COOLING.");
        }
    }
}
