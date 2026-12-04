using System;
using SLA.World;
using UnityEngine;

namespace SLA.Net
{
    public enum RaidPhase : byte { Quiet, Approaching, Attacking, Leaving }
    public enum RaidTool : byte { None, Wrench, Flare, Bandage, Rifle }
    public enum RaidRepair : byte { None, Computer, Rack, Hull }

    [Serializable]
    public struct RaiderWire
    {
        public int Health;
        public int DropRounds;
        public bool Dropped;
        public Vector2 Drop;
    }

    [Serializable]
    public struct RaidWire
    {
        public RaidPhase Phase;
        public bool Armed, Wrench, FlareGun, Rifle;
        public int Seed, FlareRounds, Bandages, RifleRounds;
        public int HullDamage, ComputerDamage, RackDamage;
        public byte[] CrewDamage;
        public RaiderWire[] Raiders;
        public Vector2 Boat, Approach;
        public float Yaw, Seconds, ShotIn;
        public bool Sinking;
        public RaidRepair Repair;
        public sbyte Repairer;
        public byte RepairStep, RepairOrder;
        public float RepairClock;
    }
}

namespace SLA.Sim
{
    using Net;

    public static class Raid
    {
        public const int CrewSize = 4, EnemyCount = 2, MaxDamage = 100;
        public const int RepairSteps = 3;
        public static bool Supply(string id) => id is "wrench" or "flare" or "bandage";
        public static bool Repairing(in WorldWire w, sbyte p) => w.Raid.Repair != RaidRepair.None && w.Raid.Repairer == p;
        public static int Health(in WorldWire w, sbyte p) =>
            w.Raid.CrewDamage != null && p >= 0 && p < w.Raid.CrewDamage.Length ? MaxDamage - w.Raid.CrewDamage[p] : MaxDamage;
        public static bool ServiceDisabled(in WorldWire w) =>
            w.Raid.HullDamage >= MaxDamage || w.Raid.ComputerDamage >= MaxDamage || w.Raid.RackDamage >= MaxDamage;
        public static bool Owned(in WorldWire w, RaidTool tool) => tool switch
        {
            RaidTool.Wrench => w.Raid.Wrench,
            RaidTool.Flare => w.Raid.FlareGun,
            RaidTool.Bandage => w.Raid.Bandages > 0,
            RaidTool.Rifle => w.Raid.Rifle,
            _ => false,
        };
        public static int Damage(in WorldWire w, RaidRepair target) => target switch
        {
            RaidRepair.Computer => w.Raid.ComputerDamage,
            RaidRepair.Rack => w.Raid.RackDamage,
            RaidRepair.Hull => w.Raid.HullDamage,
            _ => 0,
        };
        public static int RepairCost(Tuning t, RaidRepair target) => target == RaidRepair.Computer ? t.raidPcCost : t.raidRackCost;
        public static RaidRepair HardwareTarget(HardwareKind kind) => kind switch
        {
            HardwareKind.Computer => RaidRepair.Computer,
            HardwareKind.Rack or HardwareKind.Server or HardwareKind.ExtraServer => RaidRepair.Rack,
            _ => RaidRepair.None,
        };
        public static string Name(RaidRepair target) => target switch
        {
            RaidRepair.Computer => "DESKTOP PC",
            RaidRepair.Rack => "SERVER RACK",
            _ => "RAFT HULL",
        };
        public static Vector3 RepairPoint(Layout l, in WorldWire w, RaidRepair target) => target switch
        {
            RaidRepair.Computer => DataCenter.Position(l, w, HardwareKind.Computer) + Vector3.up * .32f,
            RaidRepair.Rack => DataCenter.Position(l, w, HardwareKind.Rack) + Vector3.up * .8f,
            _ => l.OnFloat(l.Winch, w.FloatY) + Vector3.up * .6f,
        };
        public static float Marker(float clock, Tuning t) => Mathf.Repeat(clock / t.raidRepairPeriod, 1f);
        public static float RepairCenter(int step) => step switch { 0 => .31f, 1 => .68f, _ => .49f };
        public static int RackPort(in RaidWire state, int step)
        {
            int first = state.RepairOrder % 3 + 1;
            int second = (first - 1 + (state.RepairOrder < 3 ? 1 : 2)) % 3 + 1;
            return step == 0 ? first : step == 1 ? second : 6 - first - second;
        }
        public static Vector3 EnemyFeet(in WorldWire w, int index, float surface)
        {
            var at = w.Raid.Boat + JetSki.Right(w.Raid.Yaw) * (index == 0 ? -.38f : .52f) +
                JetSki.Forward(w.Raid.Yaw) * (index == 0 ? .12f : -.85f);
            return new Vector3(at.x, surface + .46f, at.y);
        }
    }

    public sealed partial class HarbourSim
    {
        readonly double[] _raidNextUse = new double[Raid.CrewSize];
        readonly double[] _raidSafeUntil = new double[Raid.CrewSize];
        double _lastRepairInput;

        void RestoreRaid()
        {
            Array.Resize(ref W.Raid.CrewDamage, Raid.CrewSize);
            Array.Resize(ref W.Raid.Raiders, Raid.EnemyCount);
            if (W.Raid.Seed == 0) W.Raid.Seed = Environment.TickCount | 1;
            EndRepair();
        }

        float RaidRandom()
        {
            W.Raid.Seed = unchecked(W.Raid.Seed * 1664525 + 1013904223);
            return ((uint)W.Raid.Seed >> 8) / 16777216f;
        }

        void StartRaid()
        {
            float angle = RaidRandom() * Mathf.PI * 2f;
            W.Raid.Approach = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            W.Raid.Boat = W.Raid.Approach * T.raidSpawnRange;
            W.Raid.Phase = RaidPhase.Approaching;
            W.Raid.Sinking = false;
            FaceRaidBoat(-W.Raid.Approach);
            for (int i = 0; i < W.Raid.Raiders.Length; i++)
                W.Raid.Raiders[i].Health = T.raiderHealth;
            Ev(EventKind.Toast, -1, 0, default, "RAIDER BOAT INBOUND");
        }

        void FaceRaidBoat(Vector2 heading) => W.Raid.Yaw = Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg;

        void StepRaid(float dt)
        {
            if (!Startup.AtSea(W)) return;
            if (W.Raid.CrewDamage == null) RestoreRaid();
            StepRepair(dt);
            if (!DataCenter.Placed(W, HardwareKind.Server)) return;
            ref var raid = ref W.Raid;
            switch (raid.Phase)
            {
                case RaidPhase.Quiet:
                    if (!raid.Armed) { raid.Armed = true; raid.Seconds = T.raidGrace; }
                    raid.Seconds -= dt;
                    if (raid.Seconds > 0) break;
                    if (RaidRandom() < T.raidChance) StartRaid();
                    else raid.Seconds = NextRaidCheck();
                    break;
                case RaidPhase.Approaching:
                    var stop = raid.Approach * T.raidAttackRange;
                    raid.Boat = Vector2.MoveTowards(raid.Boat, stop, T.raidBoatSpeed * dt);
                    if ((raid.Boat - stop).sqrMagnitude > .025f) break;
                    raid.Phase = RaidPhase.Attacking;
                    raid.Seconds = T.raidAttackSeconds;
                    raid.ShotIn = 1.15f;
                    FaceRaidBoat(new Vector2(raid.Approach.y, -raid.Approach.x));
                    Ev(EventKind.Toast, -1, 0, default, "RAID IN PROGRESS · TAKE COVER");
                    break;
                case RaidPhase.Attacking:
                    raid.Seconds -= dt;
                    if (raid.Seconds <= 0) { Retreat(false); break; }
                    raid.ShotIn -= dt;
                    if (raid.ShotIn <= 0)
                    {
                        raid.ShotIn = T.raidShotSeconds;
                        RaiderShot();
                    }
                    break;
                case RaidPhase.Leaving:
                    raid.Seconds -= dt;
                    if (!raid.Sinking)
                        raid.Boat = Vector2.MoveTowards(raid.Boat, raid.Approach * (T.raidSpawnRange + 12), T.raidBoatSpeed * dt);
                    if (raid.Seconds <= 0 || (!raid.Sinking && raid.Boat.magnitude > T.raidSpawnRange))
                    {
                        raid.Phase = RaidPhase.Quiet;
                        raid.Seconds = NextRaidCheck();
                    }
                    break;
            }
        }

        float NextRaidCheck() => Mathf.Lerp(T.raidCheckMin, T.raidCheckMax, RaidRandom());

        bool RaidEnemyAlive(int i) => W.Raid.Raiders[i].Health > 0;

        void Retreat(bool sinking)
        {
            W.Raid.Phase = RaidPhase.Leaving;
            W.Raid.Sinking = sinking;
            W.Raid.Seconds = sinking ? 4f : 20f;
            if (!sinking) FaceRaidBoat(W.Raid.Approach);
            Ev(EventKind.Toast, -1, 0, default, sinking ? "RAID REPELLED" : "RAIDER BOAT RETREATING");
        }

        void RaiderShot()
        {
            int shooter = RaidRandom() < .5f ? 0 : 1;
            if (!RaidEnemyAlive(shooter)) shooter = 1 - shooter;
            if (!RaidEnemyAlive(shooter)) return;
            var from = Raid.EnemyFeet(W, shooter, W.Sea) + Vector3.up * 1.22f;
            float target = RaidRandom();
            if (target < .34f)
            {
                sbyte nearest = -1;
                float distance = (T.raidAttackRange + 10f) * (T.raidAttackRange + 10f);
                foreach (var p in Players.Values)
                {
                    if (p.Id < 0 || p.Id >= Raid.CrewSize || Real < _raidSafeUntil[p.Id]) continue;
                    var chest = p.Pos + Vector3.up * 1.08f;
                    float near = (chest - from).sqrMagnitude;
                    if (near >= distance || Cover(from, chest, .12f, out _)) continue;
                    nearest = p.Id;
                    distance = near;
                }
                if (nearest >= 0)
                {
                    TraceRaidShot(from, Players[nearest].Pos + Vector3.up * 1.08f, RaidTool.Rifle, nearest);
                    Injure(nearest);
                    return;
                }
            }
            if (target >= .34f && target < .79f)
            {
                bool computer = target < .54f && DataCenter.Placed(W, HardwareKind.Computer);
                var part = computer ? RaidRepair.Computer : RaidRepair.Rack;
                var at = Raid.RepairPoint(L, W, part);
                if (!Cover(from, at, .50f, out _))
                {
                    TraceRaidShot(from, at, RaidTool.Rifle);
                    if (computer) W.Raid.ComputerDamage = Mathf.Min(Raid.MaxDamage, W.Raid.ComputerDamage + T.raidGearDamage);
                    else W.Raid.RackDamage = Mathf.Min(Raid.MaxDamage, W.Raid.RackDamage + T.raidGearDamage);
                    return;
                }
            }
            var edge = W.Raid.Approach * Mathf.Min(L.FloatHalfX, L.FloatHalfZ);
            var hull = L.OnFloat(edge, W.FloatY - .1f);
            if (Cover(from, hull, 0, out var cover)) hull = cover;
            TraceRaidShot(from, hull, RaidTool.Rifle);
            W.Raid.HullDamage = Mathf.Min(Raid.MaxDamage, W.Raid.HullDamage + T.raidHullDamage);
        }

        bool Cover(Vector3 from, Vector3 target, float margin, out Vector3 impact)
        {
            impact = target;
            if (Cast == null) return false;
            var hit = Cast(from, target);
            if (!hit.hit || (hit.point - target).sqrMagnitude <= margin * margin) return false;
            impact = hit.point;
            return true;
        }

        void TraceRaidShot(Vector3 from, Vector3 end, RaidTool gun, sbyte victim = -1)
        {
            Events.Add((new MEvent { Kind = EventKind.RaidShot, Player = victim, A = (int)gun, Pos = from, End = end }, -1));
        }

        void Injure(sbyte p)
        {
            int damage = W.Raid.CrewDamage[p] + T.raidPlayerDamage;
            W.Raid.CrewDamage[p] = (byte)Mathf.Min(Raid.MaxDamage, damage);
            if (damage < Raid.MaxDamage) return;
            LeaveJetSki(p);
            if (Raid.Repairing(W, p)) EndRepair();
            _raidSafeUntil[p] = Real + 9;
            W.Raid.CrewDamage[p] = 70;
            Ev(EventKind.RaidRescue, p, 0, default, "CREW RECOVERED YOU · USE A BANDAGE", p);
        }

        void UseRaidTool(sbyte p, RaidTool tool)
        {
            if (!Startup.AtSea(W) || p < 0 || p >= Raid.CrewSize || !Raid.Owned(W, tool) ||
                Raid.Repairing(W, p) || Real < _raidNextUse[p] || !Players.TryGetValue(p, out var player) ||
                (player.Flags & (PFlags.Swimming | PFlags.Climbing | PFlags.Winching | PFlags.Crane)) != 0 ||
                HeldBy(p) >= 0 || DataCenter.Held(W, p) >= 0) return;
            if (tool == RaidTool.Bandage)
            {
                if (Raid.Health(W, p) == Raid.MaxDamage) return;
                W.Raid.CrewDamage[p] = (byte)Mathf.Max(0, W.Raid.CrewDamage[p] - T.raidHeal);
                W.Raid.Bandages--;
                _raidNextUse[p] = Real + .9;
                Ev(EventKind.Toast, p, 0, default, "BANDAGE APPLIED", p);
                return;
            }
            if (tool == RaidTool.Flare && W.Raid.FlareRounds > 0) W.Raid.FlareRounds--;
            else if (tool == RaidTool.Rifle && W.Raid.RifleRounds > 0) W.Raid.RifleRounds--;
            else return;
            _raidNextUse[p] = Real + (tool == RaidTool.Flare ? .85 : .29);

            var eye = Eye(p);
            var facing = JetSki.Forward(player.Yaw);
            float pitch = player.Pitch * Mathf.Deg2Rad;
            var forward = new Vector3(facing.x * Mathf.Cos(pitch), -Mathf.Sin(pitch), facing.y * Mathf.Cos(pitch));
            float length = tool == RaidTool.Flare ? 45f : 75f;
            var impact = eye + forward * length;
            if (Cover(eye, impact, 0, out var obstacle)) length = Vector3.Distance(eye, obstacle);
            int victim = -1;
            if (W.Raid.Phase == RaidPhase.Approaching || W.Raid.Phase == RaidPhase.Attacking ||
                (W.Raid.Phase == RaidPhase.Leaving && !W.Raid.Sinking))
            {
                for (int i = 0; i < Raid.EnemyCount; i++)
                {
                    if (!RaidEnemyAlive(i)) continue;
                    var center = Raid.EnemyFeet(W, i, W.Sea) + Vector3.up * .92f;
                    float along = Vector3.Dot(center - eye, forward);
                    if (along <= 0 || along >= length || (center - (eye + forward * along)).sqrMagnitude > .53f * .53f) continue;
                    victim = i;
                    length = along;
                }
            }
            TraceRaidShot(eye, eye + forward * length, tool);
            if (victim < 0) return;
            ref var raider = ref W.Raid.Raiders[victim];
            raider.Health = Mathf.Max(0, raider.Health - (tool == RaidTool.Flare ? T.raidFlareDamage : T.raidRifleDamage));
            if (raider.Health != 0) return;
            if (!raider.Dropped)
            {
                var feet = Raid.EnemyFeet(W, victim, W.Sea);
                raider.Drop = new Vector2(feet.x, feet.z) + W.Raid.Approach * .8f;
            }
            raider.Dropped = true;
            raider.DropRounds += T.raidLootRounds;
            if (!RaidEnemyAlive(0) && !RaidEnemyAlive(1)) Retreat(true);
        }

        void TakeRaidLoot(sbyte p, int i)
        {
            if (i < 0 || i >= Raid.EnemyCount || W.Raid.Raiders == null) return;
            ref var raider = ref W.Raid.Raiders[i];
            if (!raider.Dropped || Vector3.Distance(Eye(p), L.OnFloat(raider.Drop, W.Sea + .13f)) > 3.05f) return;
            int rounds = raider.DropRounds;
            raider.Dropped = false;
            raider.DropRounds = 0;
            W.Raid.Rifle = true;
            W.Raid.RifleRounds += rounds;
            Ev(EventKind.Toast, p, 0, default, $"RAIDER RIFLE SALVAGED · +{rounds} ROUNDS", p);
        }

        void StartRepair(sbyte p, RaidRepair target)
        {
            if (!Startup.AtSea(W) || !W.Raid.Wrench || HeldBy(p) >= 0 || DataCenter.Held(W, p) >= 0 || target is < RaidRepair.Computer or > RaidRepair.Hull ||
                Raid.Damage(W, target) == 0 || Vector3.Distance(Eye(p), Raid.RepairPoint(L, W, target)) > 3f) return;
            if (target == RaidRepair.Hull)
            {
                if (W.Startup.Planks < T.raidRepairPlanks || W.Startup.Tape < T.raidRepairTape)
                {
                    RefuseOnce(p, $"REPAIR NEEDS {T.raidRepairPlanks} PLANKS AND {T.raidRepairTape} TAPE");
                    return;
                }
                W.Startup.Planks -= T.raidRepairPlanks;
                W.Startup.Tape -= T.raidRepairTape;
                W.Raid.HullDamage = Mathf.Max(0, W.Raid.HullDamage - T.raidHullPatch);
                Ev(EventKind.Toast, p, 0, default, "HULL PATCHED");
                return;
            }
            if (W.Raid.Repair != RaidRepair.None) return;
            if (W.Money < Raid.RepairCost(T, target))
            {
                RefuseOnce(p, $"REPAIR NEEDS ${Raid.RepairCost(T, target)}");
                return;
            }
            W.Raid.Repair = target;
            W.Raid.Repairer = p;
            W.Raid.RepairClock = 0;
            if (target == RaidRepair.Rack) W.Raid.RepairOrder = (byte)(RaidRandom() * 6f);
            _lastRepairInput = Real;
        }

        void StepRepair(float dt)
        {
            if (W.Raid.Repair == RaidRepair.None) return;
            if (Real - _lastRepairInput > 20 || Vector3.Distance(Eye(W.Raid.Repairer), Raid.RepairPoint(L, W, W.Raid.Repair)) > 3.2f)
            {
                EndRepair();
                return;
            }
            W.Raid.RepairClock += dt;
        }

        void RepairTap(sbyte p, MAct action)
        {
            if (!Raid.Repairing(W, p) || W.Raid.RepairStep != action.A || !float.IsFinite(action.F) ||
                Real - _lastRepairInput < .20) return;
            _lastRepairInput = Real;
            float reported = Mathf.Clamp01(action.F);
            float phase = Raid.Marker(W.Raid.RepairClock, T);
            float error = Mathf.Abs(reported - phase);
            bool aligned = W.Raid.Repair == RaidRepair.Rack
                ? action.B == Raid.RackPort(W.Raid, W.Raid.RepairStep)
                : Mathf.Min(error, 1f - error) <= .20f && Mathf.Abs(reported - Raid.RepairCenter(W.Raid.RepairStep)) <= T.raidRepairWindow;
            if (!aligned)
            {
                W.Raid.RepairStep = 0;
                Ev(EventKind.Toast, p, 0, default, W.Raid.Repair == RaidRepair.Rack
                    ? "WRONG PORT · START THE SEQUENCE AGAIN" : "MISALIGNED · TRY AGAIN", p);
                return;
            }
            if (++W.Raid.RepairStep < Raid.RepairSteps) return;
            int cost = Raid.RepairCost(T, W.Raid.Repair);
            if (W.Money < cost) { RefuseOnce(p, "THE CREW NO LONGER HAS ENOUGH MONEY"); EndRepair(); return; }
            W.Money -= cost;
            if (W.Raid.Repair == RaidRepair.Computer) W.Raid.ComputerDamage = 0;
            else W.Raid.RackDamage = 0;
            Ev(EventKind.Purchase, p, -cost, default, Raid.Name(W.Raid.Repair) + " REPAIRED");
            EndRepair();
        }

        void EndRepair()
        {
            W.Raid.Repair = RaidRepair.None;
            W.Raid.Repairer = -1;
            W.Raid.RepairStep = 0;
            W.Raid.RepairClock = 0;
        }
    }
}
