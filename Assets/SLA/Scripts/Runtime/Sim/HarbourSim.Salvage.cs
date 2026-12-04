using System;
using SLA.Net;
using UnityEngine;

namespace SLA.Sim
{
    public static class SalvageInventory
    {
        public const int GpuTiers = 5;
        public const int HotbarOffset = DataCenter.IntakeCrate + 1;
        public const byte Planks = 1, Tape = 2, FirstGpu = 3;
        public static byte Gpu(int tier) => (byte)(FirstGpu + tier - 1);
        public static int Tier(int kind) => kind >= FirstGpu ? kind - FirstGpu + 1 : 0;
        public static string Name(int kind) => kind == Planks ? "PLANKS" : kind == Tape ? "DUCT TAPE" : $"TIER {Tier(kind)} GPU";

        public static SalvageStack Stack(in WorldWire world, sbyte player, int slot = 0)
        {
            if (world.Startup.Salvage != null)
                foreach (var stack in world.Startup.Salvage)
                    if (stack.Player == player && (slot == 0 ? stack.Selected : stack.Slot == slot)) return stack;
            return default;
        }

        public static int Stock(in WorldWire world, int kind) => kind switch
        {
            Planks => world.Startup.Planks,
            Tape => world.Startup.Tape,
            >= FirstGpu and < FirstGpu + GpuTiers when world.Startup.StoredGpus?.Length == GpuTiers =>
                world.Startup.StoredGpus[Tier(kind) - 1],
            _ => 0
        };

        public static int Available(in WorldWire world, sbyte player, int kind)
        {
            int amount = Stock(world, kind);
            if (world.Startup.Salvage != null)
                foreach (var stack in world.Startup.Salvage)
                    if (stack.Player == player && stack.Kind == kind) amount += stack.Count;
            return amount;
        }
    }

    public sealed partial class HarbourSim
    {
        int SalvageIndex(sbyte player, int kind, int slot = 0) =>
            W.Startup.Salvage == null ? -1 : Array.FindIndex(W.Startup.Salvage, s =>
                s.Player == player && (kind == 0 || s.Kind == kind) && (slot == 0 || s.Slot == slot));

        bool AddSalvage(sbyte player, byte kind, int count)
        {
            int index = SalvageIndex(player, kind);
            if (index >= 0) { W.Startup.Salvage[index].Count += count; return true; }
            int slot = 1;
            while (slot <= DataCenter.HotbarSize && DataCenter.InHotbar(W, player, slot) >= 0) slot++;
            if (slot > DataCenter.HotbarSize) { RefuseOnce(player, "HOTBAR FULL"); return false; }
            index = W.Startup.Salvage?.Length ?? 0;
            Array.Resize(ref W.Startup.Salvage, index + 1);
            W.Startup.Salvage[index] = new SalvageStack { Player = player, Slot = (byte)slot, Kind = kind, Count = count };
            return true;
        }

        void SetSalvageSelection(sbyte player, int slot)
        {
            if (W.Startup.Salvage == null) return;
            foreach (ref var stack in W.Startup.Salvage.AsSpan())
                if (stack.Player == player) stack.Selected = stack.Slot == slot && !stack.Selected;
        }

        void AdjustBarrel(byte kind, int count)
        {
            if (kind == SalvageInventory.Planks) W.Startup.Planks += count;
            else if (kind == SalvageInventory.Tape) W.Startup.Tape += count;
            else
            {
                if (W.Startup.StoredGpus?.Length != SalvageInventory.GpuTiers) Array.Resize(ref W.Startup.StoredGpus, SalvageInventory.GpuTiers);
                W.Startup.StoredGpus[SalvageInventory.Tier(kind) - 1] += count;
            }
        }

        void RemoveSalvage(int index, int count)
        {
            ref var items = ref W.Startup.Salvage;
            items[index].Count -= count;
            if (items[index].Count > 0) return;
            items[index] = items[^1];
            Array.Resize(ref items, items.Length - 1);
        }

        void StoreSalvage(sbyte player)
        {
            var item = SalvageInventory.Stack(W, player);
            if (!AtBarrel(player) || item.Kind == 0) return;
            AdjustBarrel(item.Kind, item.Count);
            RemoveSalvage(SalvageIndex(player, item.Kind), item.Count);
        }

        bool AtBarrel(sbyte player) => Startup.AtSea(W) && !Busy() &&
            Vector3.Distance(Eye(player), L.OnFloat(L.SalvageBarrel, W.FloatY + .55f)) <= 3f;

        void TakeSalvage(sbyte player, int kind)
        {
            if (!AtBarrel(player) || kind < SalvageInventory.Planks || kind >= SalvageInventory.FirstGpu + SalvageInventory.GpuTiers) return;
            int count = SalvageInventory.Tier(kind) > 0 ? Mathf.Min(1, SalvageInventory.Stock(W, kind)) : SalvageInventory.Stock(W, kind);
            if (count > 0 && AddSalvage(player, (byte)kind, count)) AdjustBarrel((byte)kind, -count);
        }

        void UpgradePc(sbyte player)
        {
            if (!Startup.AtSea(W) || Busy() || !DataCenter.Placed(W, HardwareKind.Computer) ||
                Raid.Damage(W, RaidRepair.Computer) > 0 || !HardwareWithinReach(player, HardwareKind.Computer, 2.8f)) return;
            var item = SalvageInventory.Stack(W, player);
            int tier = SalvageInventory.Tier(item.Kind);
            if (tier <= W.Startup.PcGpuTier) return;
            if (W.Startup.PcGpuTier > 0) AdjustBarrel(SalvageInventory.Gpu(W.Startup.PcGpuTier), 1);
            W.Startup.PcGpuTier = (byte)tier;
            RemoveSalvage(SalvageIndex(player, item.Kind), 1);
            Ev(EventKind.Toast, player, 0, DataCenter.Position(L, W, HardwareKind.Computer), $"PC UPGRADED · TIER {tier} GPU");
        }

        void BankSalvage(sbyte player)
        {
            if (W.Startup.Salvage == null) return;
            for (int i = W.Startup.Salvage.Length - 1; i >= 0; i--)
            {
                var item = W.Startup.Salvage[i];
                if (item.Player != player && player >= 0) continue;
                if (item.Kind >= SalvageInventory.Planks && item.Kind < SalvageInventory.FirstGpu + SalvageInventory.GpuTiers && item.Count > 0)
                    AdjustBarrel(item.Kind, item.Count);
                RemoveSalvage(i, item.Count);
            }
        }

        bool SpendSalvage(sbyte player, int planks, int tape)
        {
            if (SalvageInventory.Available(W, player, SalvageInventory.Planks) < planks || SalvageInventory.Available(W, player, SalvageInventory.Tape) < tape) return false;
            Spend(SalvageInventory.Planks, planks);
            Spend(SalvageInventory.Tape, tape);
            return true;

            void Spend(byte kind, int amount)
            {
                int fromBarrel = Mathf.Min(amount, SalvageInventory.Stock(W, kind));
                AdjustBarrel(kind, -fromBarrel);
                if (fromBarrel < amount) RemoveSalvage(SalvageIndex(player, kind), amount - fromBarrel);
            }
        }
    }
}
