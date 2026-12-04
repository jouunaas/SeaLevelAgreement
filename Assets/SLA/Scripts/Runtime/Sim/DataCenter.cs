using SLA.World;
using UnityEngine;

namespace SLA.Net
{
    public enum HardwareKind : byte { Table, Computer, Rack, Server, ExtraServer, Laptop, Count }
    public enum HardwareState : byte { Unordered, Queued, Delivering, Delivered, Held, Placed }

    [System.Serializable]
    public struct HardwareWire
    {
        public HardwareState State;
        public sbyte Holder;
        public byte HotbarSlot;
        public bool Selected, SetDown;
        public short Turns;
        public Vector2 DeckPosition;
    }
}

namespace SLA.Sim
{
    using Net;

    public static class DataCenter
    {
        public const int Count = (int)HardwareKind.Count;
        public const int HotbarSize = 5;
        public const int IntakeCrate = Count;
        public const float DeliveryRelease = 3f, DeliveryImpact = 4f, DeliveryEnd = 6f, PlacementReach = 4.5f;
        public const float RackCoolingReach = 3.25f;

        static readonly string[] ShopIds = { "table", "pc", "rack2", "server", "server", "laptop" };
        public static string ShopId(HardwareKind kind) => ShopIds[(int)kind];
        public static int ShopSlot(string id) => System.Array.IndexOf(ShopIds, id);
        public static int OrderSlot(in WorldWire w, int slot) =>
            slot == (int)HardwareKind.Server && (w.Hardware[slot].State >= HardwareState.Held ||
                w.Hardware[(int)HardwareKind.ExtraServer].State != HardwareState.Unordered) ? (int)HardwareKind.ExtraServer : slot;

        public static bool IsServer(HardwareKind kind) =>
            kind is HardwareKind.Server or HardwareKind.ExtraServer;

        public static float ExpansionCapacity(Tuning t, in WorldWire w) =>
            Placed(w, HardwareKind.ExtraServer) ? 1f + t.extraServerCapacity : 1f;

        public static string Name(HardwareKind kind) => kind switch
        {
            HardwareKind.Table => "WORK TABLE",
            HardwareKind.Computer => "PC KIT",
            HardwareKind.Laptop => "STARTER LAPTOP",
            HardwareKind.Rack => "SERVER RACK",
            _ => "SERVER MODULE",
        };

        public static Vector3 Size(HardwareKind kind) => kind switch
        {
            HardwareKind.Table => new(1.42f, .86f, .76f),
            HardwareKind.Computer => new(.90f, .47f, .52f),
            HardwareKind.Laptop => new(.40f, .29f, .32f),
            HardwareKind.Rack => new(.78f, 1.62f, .96f),
            _ => new(.64f, .24f, .68f),
        };

        public static HardwareKind Support(HardwareKind kind) =>
            kind is HardwareKind.Computer or HardwareKind.Laptop ? HardwareKind.Table : IsServer(kind) ? HardwareKind.Rack : HardwareKind.Count;

        public static HardwareKind MountedPart(HardwareKind kind) =>
            kind == HardwareKind.Table ? HardwareKind.Computer : kind == HardwareKind.Rack ? HardwareKind.Server : HardwareKind.Count;

        public static Vector3 MountOffset(HardwareKind kind, in WorldWire w) => kind switch
        {
            HardwareKind.Computer => new(w.Startup.Enabled ? .22f : 0, .86f, 0),
            HardwareKind.Laptop => new(-.46f, .86f, 0),
            HardwareKind.ExtraServer => new(0, .96f, .077f),
            _ => new(0, .65f, .077f),
        };

        public static Vector2 DropSpot(Layout l, HardwareKind kind)
        {
            if (kind == HardwareKind.ExtraServer) return l.DronePad + new Vector2(0, .59f);
            if (kind == HardwareKind.Laptop) return l.DronePad;
            int slot = (int)kind;
            return l.DronePad + new Vector2(slot % 2 == 0 ? -.76f : .76f, slot < 2 ? -.59f : .59f);
        }

        public static bool Placed(in WorldWire w, HardwareKind kind) =>
            w.Hardware[(int)kind].State == HardwareState.Placed;

        public static int Held(in WorldWire w, sbyte player)
        {
            for (int i = 0; i < w.Hardware.Length; i++)
                if (w.Hardware[i].State == HardwareState.Held && w.Hardware[i].Holder == player && w.Hardware[i].Selected) return i;
            return -1;
        }

        public static int InHotbar(in WorldWire w, sbyte player, int slot)
        {
            var crate = w.Items[Slot.Crate];
            if (crate.Holder == player && crate.Mount == slot && crate.State is ItemState.Held or ItemState.Stowed) return IntakeCrate;
            for (int i = 0; i < w.Hardware.Length; i++)
                if (w.Hardware[i].State == HardwareState.Held && w.Hardware[i].Holder == player && w.Hardware[i].HotbarSlot == slot) return i;
            var salvage = SalvageInventory.Stack(w, player, slot);
            if (salvage.Kind != 0) return SalvageInventory.HotbarOffset + salvage.Kind;
            return -1;
        }

        public static bool CanPickUp(in WorldWire w, HardwareKind kind)
        {
            var state = w.Hardware[(int)kind].State;
            var child = MountedPart(kind);
            return state == HardwareState.Delivered || (state == HardwareState.Placed && child != HardwareKind.Count &&
                ((w.Startup.Enabled && !Startup.Plant(w)) ||
                    (!Placed(w, child) && (kind != HardwareKind.Table || !Placed(w, HardwareKind.Laptop)))));
        }

        public static Vector3 Position(Layout l, in WorldWire w, HardwareKind kind)
        {
            var item = w.Hardware[(int)kind];
            if (item.State != HardwareState.Placed) return l.OnFloat(item.SetDown ? item.DeckPosition : DropSpot(l, kind), w.FloatY);
            var support = Support(kind);
            if (support == HardwareKind.Count) return l.OnFloat(item.DeckPosition, w.FloatY);
            var parent = w.Hardware[(int)support];
            return l.OnFloat(parent.DeckPosition, w.FloatY) + Rotation(parent.Turns) * MountOffset(kind, w);
        }

        public static Quaternion Rotation(int turns) => (turns & 3) switch
        {
            1 => new Quaternion(0, .70710678f, 0, .70710678f),
            2 => new Quaternion(0, 1, 0, 0),
            3 => new Quaternion(0, -.70710678f, 0, .70710678f),
            _ => Quaternion.identity,
        };

        public static Vector2 HalfFootprint(HardwareKind kind, int turns)
        {
            var size = Size(kind);
            return (turns % 2 == 0 ? new Vector2(size.x, size.z) : new Vector2(size.z, size.x)) * .5f;
        }

        public static bool Ready(in WorldWire w) =>
            w.WorkstationLinked && Placed(w, HardwareKind.Computer) && w.Racks[1].Installed && Startup.Plant(w);

        public static bool Online(Tuning t, in WorldWire w) =>
            Ready(w) && w.Cooling >= t.rackHeat * .35f && w.Racks[1].State != 3 && !Raid.ServiceDisabled(w);

        public static float CoolingHealth(Tuning t, in WorldWire w)
        {
            float capacity = 1 + (w.Racks[1].Installed ? ExpansionCapacity(t, w) : 0);
            return Mathf.Clamp01(w.Cooling / Mathf.Max(w.Heat, t.rackHeat * capacity));
        }

        public static float Compute(Tuning t, in WorldWire w)
        {
            float value = 0;
            for (int i = 0; i < w.Racks.Length; i++)
            {
                var rack = w.Racks[i];
                if (rack.Installed && rack.State != 3)
                    value += rack.Load * (rack.Overclock ? t.rackOcCompute : t.rackCompute) * (i == 1 ? ExpansionCapacity(t, w) : 1f);
            }
            return value;
        }

        public static float Rating(Tuning t, in WorldWire w)
        {
            float capacity = 1 + (w.Racks[1].Installed ? ExpansionCapacity(t, w) : 0);
            float compute = Compute(t, w) / (t.rackCompute * capacity);
            float condition = 1f - .0065f * Mathf.Max(w.Raid.ComputerDamage, w.Raid.RackDamage);
            return Mathf.Clamp01(Mathf.Min(CoolingHealth(t, w), compute) * condition);
        }

        public static string DeckRule(Layout l, HardwareKind kind, Vector2 xz, int turns, in WorldWire w)
        {
            var half = HalfFootprint(kind, turns);
            bool wing = Mathf.Abs(xz.y) + half.y < l.ExpansionHalfLength - .14f;
            float left = l.FloatHalfX + (wing && Startup.HasWing(w, 0) ? l.ExpansionWidth : 0);
            float right = l.FloatHalfX + (wing && Startup.HasWing(w, 1) ? l.ExpansionWidth : 0);
            if (xz.x - half.x < -left + .16f || xz.x + half.x > right - .16f || Mathf.Abs(xz.y) + half.y > l.FloatHalfZ - .12f)
                return "KEEP THE WHOLE ITEM ON THE RAFT";
            if (kind == HardwareKind.Rack && (Startup.Plant(w) || w.Racks[1].Installed) && Vector2.Distance(xz, l.Tower) > RackCoolingReach)
                return "PLACE THE RACK WITHIN REACH OF THE COOLING TOWER";
            if (Overlaps(l.DronePad, new Vector2(1.16f, 1.08f)) ||
                Overlaps(new Vector2(l.DockLadder.x, l.FloatHalfZ - .65f), new Vector2(.64f, .66f)) ||
                Overlaps(new Vector2(0, l.GangwayFloatZ + .42f), new Vector2(l.GangwayWidth * .5f, .75f)) ||
                Overlaps(l.PumpPad, new Vector2(.82f, .82f)))
                return "KEEP ACCESS AND LANDING PADS CLEAR";
            if (w.Startup.Enabled && w.Racks[1].Installed && !Startup.Plant(w) && OverlapsPlant(l, xz, half))
                return "THE COOLING EQUIPMENT NEEDS THIS SPACE";
            return null;

            bool Overlaps(Vector2 center, Vector2 extents) =>
                Mathf.Abs(xz.x - center.x) < half.x + extents.x && Mathf.Abs(xz.y - center.y) < half.y + extents.y;
        }

        public static string CoolingSetupProblem(Layout l, in WorldWire w)
        {
            if (!Placed(w, HardwareKind.Table) || !Placed(w, HardwareKind.Rack))
                return "SET THE TABLE AND RACK DOWN TO INSTALL COOLING.";
            var table = w.Hardware[(int)HardwareKind.Table];
            var rack = w.Hardware[(int)HardwareKind.Rack];
            if (Vector2.Distance(rack.DeckPosition, l.Tower) > RackCoolingReach)
                return "MOVE THE RACK WITHIN REACH OF THE COOLING TOWER AT THE SOUTH END.";
            if (OverlapsPlant(l, table.DeckPosition, HalfFootprint(HardwareKind.Table, table.Turns)))
                return "MOVE THE WORK TABLE TO CLEAR SPACE FOR THE COOLING EQUIPMENT.";
            if (OverlapsPlant(l, rack.DeckPosition, HalfFootprint(HardwareKind.Rack, rack.Turns)))
                return "MOVE THE SERVER RACK TO CLEAR SPACE FOR THE COOLING EQUIPMENT.";
            return null;

        }

        static bool OverlapsPlant(Layout l, Vector2 at, Vector2 half)
        {
            return Overlaps(l.Tower, new Vector2(.9f, .91f)) || Overlaps(l.Pump, new Vector2(.66f, .72f)) ||
                Overlaps(l.Racks[0], new Vector2(.53f, .44f)) || Overlaps(l.Reels[0], new Vector2(.57f, .52f)) ||
                Overlaps(l.Reels[1], new Vector2(.57f, .52f));

            bool Overlaps(Vector2 center, Vector2 extents) =>
                Mathf.Abs(at.x - center.x) < half.x + extents.x && Mathf.Abs(at.y - center.y) < half.y + extents.y;
        }
    }
}
