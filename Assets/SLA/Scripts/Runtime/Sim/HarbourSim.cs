using System;
using System.Collections.Generic;
using SLA.Net;
using SLA.World;
using UnityEngine;

namespace SLA.Sim
{
    /// <summary>Interaction targets (MAct.A for Hold / Latch).</summary>
    public static class Target
    {
        public const short Primer = 0, Reel0 = 1, Reel1 = 2, BracketHigh = 10, BracketLow = 11;
    }

    /// <summary>Fixed item slots in WorldWire.Items.</summary>
    public static class Slot
    {
        public const int Head = 0, Float = 1, Crate = 2, Heavy = 3, Count = 4;
    }

    /// <summary>
    /// The harbour's rules, run by the host only (Docs/TECHNICAL_DESIGN.md "Simulation"). Plain C#: Unity is used for
    /// maths types and, through <see cref="Cast"/>, the host's own colliders. The core (pump, racks, drain, contracts) is
    /// Tools/pacing.py's Sim.step line for line; -slaTest=sim replays pacing's actions and compares the trace.
    /// <see cref="W"/> is the state, the network snapshot and the save file at once.
    /// </summary>
    public sealed partial class HarbourSim
    {
        public readonly Tuning T;
        public readonly Layout L;
        readonly Basin _basin;
        public WorldWire W;

        /// <summary>Everyone's latest avatar (the game copies Session.Peers in before each step).</summary>
        public readonly Dictionary<sbyte, PlayerWire> Players = new();
        /// <summary>Where each player last stood on something walkable (drops on disconnect land there).</summary>
        public readonly Dictionary<sbyte, Vector3> LastValid = new();
        public Func<sbyte, string> NameOf = id => "OPERATOR " + id;
        /// <summary>World collision for free items: (from, to) → hit point and normal. Null: nothing is solid (parity test).</summary>
        public Func<Vector3, Vector3, (bool hit, Vector3 point, Vector3 normal)> Cast;
        /// <summary>Real seconds (unscaled), for hold windows: inputs arrive in real time even when the sim runs faster.</summary>
        public double Real;
        public readonly List<(MEvent e, sbyte only)> Events = new();

        // parity hooks (Dev.SimParity): pacing.py's intake modes instead of items
        public string ParityIntake;
        public float ParityHeldY;

        // runtime state not on the wire
        float _airT;
        readonly Vector3[] _vel = new Vector3[Slot.Count];
        double _primerUntil, _craneUntil;
        readonly double[] _reelUntil = new double[2];
        readonly int[] _reelDir = new int[2];
        Vector3 _craneAxes;
        double _lastRefuse;
        readonly string[] _boughtBy;
        bool _everSputter;

        public HarbourSim(Tuning t, Layout l)
        {
            T = t; L = l;
            _boughtBy = new string[t.shop.Length];
            _basin = new Basin(t.basin);
            W = new WorldWire
            {
                Sea = t.startSeaLevel, Money = t.startMoney, FloatY = l.DeckStart, Contract = -1, LastDone = -1, Banner = "", Operator = -1, OperatorName = "",
                Racks = new[]
                {
                    new RackWire { Installed = true, Temp = t.rackAmbientC, Load = 1 },
                    new RackWire { Installed = false, Temp = t.rackAmbientC, Load = 1 },
                },
                Reels = new[]
                {
                    new ReelWire { Installed = true, Payout = t.hoseStartPayout, Crank = 0 },
                    new ReelWire { Installed = false, Payout = t.hoseStartPayout, Crank = 0 },
                },
                Items = new ItemWire[Slot.Count],
                Hardware = new HardwareWire[DataCenter.Count],
                CraneSlew = l.SlewRest, CraneLuff = l.LuffRest, CraneHoist = 2.5f, CraneOperator = -1, CraneHooked = -1,
                Players = new PlayerWire[0], Board = new short[0],
                JetSki = new JetSkiWire { Rider = -1 },
            };
            var reel = l.Reels[0];
            W.Items[Slot.Head] = new ItemWire { Kind = ItemKind.IntakeHead, State = ItemState.Resting, Holder = -1, Mount = -1, Pos = new Vector3(reel.x + 0.55f, l.DeckStart, reel.y + 0.75f), Rot = Quaternion.Euler(0, 200, 0) };
            W.Items[Slot.Float] = new ItemWire { Kind = ItemKind.FloatIntake, State = ItemState.Gone, Holder = -1, Mount = -1, Rot = Quaternion.identity };
            W.Items[Slot.Crate] = new ItemWire { Kind = ItemKind.Crate, State = ItemState.Gone, Holder = -1, Mount = -1, Rot = Quaternion.identity };
            W.Items[Slot.Heavy] = new ItemWire { Kind = ItemKind.HeavyPump, State = ItemState.Resting, Holder = -1, Mount = -1, Pos = l.CradleCouple, Rot = Quaternion.Euler(0, l.BoatYaw, 0) };
            RestoreRaid();
            RefreshBoard();
        }

        public bool Has(HarbourFlags f) => (W.Flags & (int)f) != 0;
        void Set(HarbourFlags f) => W.Flags |= (int)f;
        public float Drop => T.startSeaLevel - W.Sea;
        Vector3 IntakeDeliveryPoint => Startup.AtSea(W) ? L.OnFloat(L.DronePad, W.FloatY) : L.DeliveryPad;
        public Tuning.Contract Active => W.Contract >= 0 ? T.contracts[W.Contract] : null;

        void Ev(EventKind k, sbyte player = -1, int a = 0, Vector3 pos = default, string text = null, sbyte only = -1) =>
            Events.Add((new MEvent { Kind = k, Player = player, A = a, Pos = pos, Text = text ?? "" }, only));

        void Refuse(sbyte player, string text)
        {
            Ev(EventKind.Refused, player, 0, default, text, player);
        }

        // ================================================================ inlet

        /// <summary>The active intake's inlet height and whether it is the self-priming float (pacing.py inlet_y).</summary>
        public float InletY(out bool floatActive, out bool connected)
        {
            floatActive = false; connected = true;
            if (ParityIntake != null)
            {
                switch (ParityIntake)
                {
                    case "bracket": return T.startSeaLevel - T.bracketInletDepth - Mathf.Min(Drop, T.pontoonFreeDrop);
                    case "low": return T.lowBracketInletY;
                    case "float": floatActive = true; return W.Sea - T.floatInletDepth;
                    case "held": return ParityHeldY;
                    default: connected = false; return 10f;
                }
            }
            var fl = W.Items[Slot.Float];
            if (fl.State == ItemState.Floating) { floatActive = true; return W.Sea - T.floatInletDepth; }
            if (fl.State == ItemState.Held && HolderInWater(fl.Holder)) { floatActive = true; return W.Sea - T.floatInletDepth; }
            var h = W.Items[Slot.Head];
            switch (h.State)
            {
                case ItemState.Latched: return h.Mount == 0 ? L.SeatHigh(W.FloatY).y : L.SeatLow.y;
                case ItemState.Held: return HolderInWater(h.Holder) ? W.Sea - 0.9f : h.Pos.y;
                case ItemState.Floating: return W.Sea - 0.08f;          // the foam cap floats it: it gulps air
                case ItemState.Free:
                case ItemState.Resting: return h.Pos.y;
                default: connected = false; return 10f;
            }
        }

        public bool HolderInWater(sbyte id) => Players.TryGetValue(id, out var p) && InWater(p, W.Sea);

        /// <summary>A player can hold an intake under: swimming, or on a ladder with the feet near the water.</summary>
        public static bool InWater(in PlayerWire p, float sea) =>
            (p.Flags & PFlags.Swimming) != 0 || ((p.Flags & PFlags.Climbing) != 0 && p.Pos.y < sea + 0.8f);

        // ================================================================ step

        /// <summary>One host step. dt is harbour seconds (already multiplied by the test speed).</summary>
        public void Step(float dt, float realDt)
        {
            UpdatePrimer(dt);
            UpdateReels(dt);
            UpdateItems(dt);
            UpdateCrane(dt);
            Core(dt);
            AfterCore(realDt);
            StepDataCenter(realDt);
            StepBusiness(realDt);
            StepJetSki(realDt);
            StepRaid(realDt);
        }

        void UpdatePrimer(float dt)
        {
            if (Real < _primerUntil && !W.Primed)
            {
                float s = W.Sea - InletY(out bool fl, out _);
                if (fl) { W.PrimeHold = 0; return; }
                if (s > T.submersionLoss) W.PrimeHold += dt / T.primeHoldSeconds;
                else W.PrimeHold = Mathf.Max(0, W.PrimeHold - dt);
                if (W.PrimeHold >= 1f)
                {
                    W.Primed = true; W.PrimeHold = 0; _airT = 0;
                    Set(HarbourFlags.EverPrimed);
                    Ev(EventKind.PrimeCaught, -1, 0, L.OnFloat(L.Pump, W.FloatY));
                }
            }
            else W.PrimeHold = Mathf.Max(0, W.PrimeHold - dt * 1.5f);
        }

        void UpdateReels(float dt)
        {
            for (int r = 0; r < 2; r++)
            {
                ref var reel = ref W.Reels[r];
                reel.Crank = (sbyte)(Real < _reelUntil[r] ? _reelDir[r] : 0);
                if (reel.Crank == 0 || !reel.Installed) continue;
                int slot = r == 0 ? Slot.Head : Slot.Float;
                var it = W.Items[slot];
                float min = 1.2f;
                if (it.State == ItemState.Held || it.State == ItemState.Latched) min = Mathf.Max(min, HosePath(r, it.Pos) + 0.05f);
                reel.Payout = Mathf.Clamp(reel.Payout + reel.Crank * T.hosePayoutSpeed * dt, Mathf.Min(min, reel.Payout), T.hoseMaxPayout);
            }
        }

        /// <summary>Hose length needed from reel r to p: over the float's edge (the lip) when p is below and outside the deck.</summary>
        public float HosePath(int reel, Vector3 p) => HosePath(reel, p, out _);
        public float HosePath(int reel, Vector3 p, out Vector3 lip) => HosePathFor(L, reel, p, W.FloatY, out lip);

        public static float HosePathFor(Layout L, int reel, Vector3 p, float floatY, out Vector3 lip)
        {
            var a = L.ReelAnchor(reel, floatY);
            if (!L.OnFloatRect(p) && p.y < floatY - 0.05f)
            {
                lip = new Vector3(Mathf.Clamp(p.x, -L.FloatHalfX, L.FloatHalfX), floatY + 0.05f, Mathf.Clamp(p.z, -L.FloatHalfZ, L.FloatHalfZ));
                return Vector3.Distance(a, lip) + Vector3.Distance(lip, p);
            }
            lip = a;
            return Vector3.Distance(a, p);
        }

        /// <summary>Where a player's hands hold an item (the host's pose; clients draw held items in the holder's hands).</summary>
        public Vector3 HandPose(sbyte id, int slot, out Quaternion rot)
        {
            rot = Quaternion.identity;
            if (!Players.TryGetValue(id, out var p)) return W.Items[slot].Pos;
            return HandPoseFor(p, slot, W.Sea, out rot);
        }

        /// <summary>The same pose on every machine: the host places the item with it, the holder draws it with it (no lag).</summary>
        public static Vector3 HandPoseFor(in PlayerWire p, int slot, float sea, out Quaternion rot)
        {
            var yaw = Quaternion.Euler(0, p.Yaw, 0);
            Vector3 fwd = yaw * Vector3.forward, right = yaw * Vector3.right;
            rot = yaw * Quaternion.Euler(0, 180, 0);
            if ((slot == Slot.Head || slot == Slot.Float) && InWater(p, sea))
                return new Vector3(p.Pos.x + fwd.x * 0.55f, sea - (slot == Slot.Head ? 0.9f : 0f), p.Pos.z + fwd.z * 0.55f);
            if (slot == Slot.Crate) return p.Pos + Vector3.up * 0.55f + fwd * 0.75f;
            if (slot == Slot.Float) return p.Pos + Vector3.up * 0.7f + fwd * 0.75f;
            return p.Pos + Vector3.up * 0.3f + fwd * 0.45f + right * 0.25f;   // the head carried by its bail at the hip
        }

        void UpdateItems(float dt)
        {
            float floatY = W.FloatY;
            for (int i = 0; i < Slot.Count; i++)
            {
                ref var it = ref W.Items[i];
                switch (it.State)
                {
                    case ItemState.Gone: continue;
                    case ItemState.Held:
                    {
                        if (!Players.ContainsKey(it.Holder)) { it.State = ItemState.Free; it.Holder = -1; break; }
                        it.Pos = HandPose(it.Holder, i, out it.Rot);
                        _vel[i] = Vector3.zero;
                        int reel = i == Slot.Head ? 0 : i == Slot.Float ? 1 : -1;
                        if (reel >= 0 && W.Reels[reel].Installed && HosePath(reel, it.Pos) > W.Reels[reel].Payout + T.hoseYankSlack)
                        {
                            Ev(EventKind.Yank, it.Holder, i, it.Pos, "THE HOSE IS TOO SHORT: PAY OUT MORE AT THE REEL");   // text shown to the holder only
                            it.State = ItemState.Free; it.Holder = -1;
                            _vel[i] = (L.ReelAnchor(reel, floatY) - it.Pos).normalized * 2.5f;
                        }
                        break;
                    }
                    case ItemState.Latched:
                        it.Pos = it.Mount == 0 ? L.SeatHigh(floatY) : L.SeatLow;
                        it.Rot = Quaternion.Euler(0, 180, 0);
                        break;
                    case ItemState.Coupled:
                        it.Pos = L.PadCouple(floatY);
                        break;
                    case ItemState.Hooked:
                        break;   // UpdateCrane places it
                    case ItemState.Floating:
                    {
                        float ground = GroundY(it.Pos);
                        if (ground > W.Sea - 0.15f) { it.State = ItemState.Resting; it.Pos.y = ground; break; }
                        it.Pos.y = W.Sea;
                        if (i == Slot.Float)
                        {
                            // drifts into the intake sump, sliding round the hull rather than under the deck (it once
                            // drifted across the float, "grounded" on the deck and lost the prime: slice 2026-12-02)
                            var home = Startup.AtSea(W) ? new Vector3(L.Reels[1].x, W.Sea, L.FloatHalfZ + 2f)
                                : new Vector3(L.PitXZ.x, W.Sea, L.PitXZ.y);
                            it.Pos = Vector3.MoveTowards(it.Pos, home, 0.35f * dt);
                            it.Pos = OutsideFloat(it.Pos, 0.9f);
                        }
                        break;
                    }
                    case ItemState.Resting:
                    {
                        // things on the float's deck ride it down
                        if (L.OnFloatRect(it.Pos, -0.1f) && Mathf.Abs(it.Pos.y - _lastFloatY) < 0.08f) it.Pos.y = floatY;
                        if (i != Slot.Heavy && it.Pos.y < W.Sea - 0.05f) EnterWater(i, ref it);   // the heavy pump stays in the mud
                        break;
                    }
                    case ItemState.Free:
                    {
                        var v = _vel[i];
                        bool wet = it.Pos.y < W.Sea;
                        if (wet)
                        {
                            if (i == Slot.Heavy) { v *= 1f - Mathf.Min(1f, 3f * dt); v.y = Mathf.Max(v.y - 4f * dt, -1.2f); }
                            else { EnterWater(i, ref it); break; }
                        }
                        else v.y -= 9.8f * dt;
                        var next = it.Pos + v * dt;
                        if (Cast != null)
                        {
                            var hit = Cast(it.Pos + Vector3.up * 0.05f, next);
                            if (hit.hit && hit.normal.y > 0.4f) { it.Pos = hit.point; _vel[i] = Vector3.zero; it.State = ItemState.Resting; if (it.Pos.y < W.Sea - 0.05f) EnterWater(i, ref it); break; }
                            if (hit.hit) { v = Vector3.Reflect(v, hit.normal) * 0.3f; next = it.Pos + v * dt; }
                        }
                        if (next.y < -30f) { next = L.CradleCouple; v = Vector3.zero; }
                        it.Pos = next; _vel[i] = v;
                        break;
                    }
                }
                // the hose holds what isn't in someone's hands or on a bracket
                int r = i == Slot.Head ? 0 : i == Slot.Float ? 1 : -1;
                if (r >= 0 && W.Reels[r].Installed && it.State != ItemState.Held && it.State != ItemState.Latched)
                {
                    float len = HosePath(r, it.Pos, out var lip);
                    if (r == 1 && it.State == ItemState.Floating && len > W.Reels[1].Payout)
                        W.Reels[1].Payout = Mathf.Min(T.hoseMaxPayout, len + 0.2f);   // the float pulls hose off a free-spooling reel
                    float excess = len - W.Reels[r].Payout;
                    if (excess > 0.01f)
                    {
                        var toward = (lip - it.Pos).normalized;
                        it.Pos += toward * excess;
                        if (it.State == ItemState.Resting && it.Pos.y > GroundY(it.Pos) + 0.1f) it.State = ItemState.Free;   // dragged off its rest: it hangs
                        if (it.State == ItemState.Floating) it.Pos.y = Mathf.Max(it.Pos.y, W.Sea);
                        _vel[i] *= 0.5f;
                    }
                }
            }
            _lastFloatY = floatY;
        }
        float _lastFloatY = 0.45f;

        /// <summary>Pushes a point out of the float's footprint (plus a margin) by the shortest way.</summary>
        Vector3 OutsideFloat(Vector3 p, float margin)
        {
            float hx = L.FloatHalfX + margin, hz = L.FloatHalfZ + margin;
            if (Mathf.Abs(p.x) >= hx || Mathf.Abs(p.z) >= hz) return p;
            float dx = hx - Mathf.Abs(p.x), dz = hz - Mathf.Abs(p.z);
            if (dx < dz) p.x = Mathf.Sign(p.x == 0 ? 1 : p.x) * hx; else p.z = Mathf.Sign(p.z == 0 ? 1 : p.z) * hz;
            return p;
        }

        void EnterWater(int i, ref ItemWire it)
        {
            if (i == Slot.Crate)
            {
                // the crate splits open: out bobs the floating intake, its hose already on reel two
                it.State = ItemState.Gone;
                ref var fl = ref W.Items[Slot.Float];
                fl.State = ItemState.Floating; fl.Pos = new Vector3(it.Pos.x, W.Sea, it.Pos.z); fl.Rot = Quaternion.identity; fl.Holder = -1;
                Set(HarbourFlags.FloatDeployed);
                Ev(EventKind.Splash, -1, 1, it.Pos);
                Ev(EventKind.Toast, -1, 0, it.Pos, "FLOATING INTAKE DEPLOYED: IT RIDES THE SURFACE AND PRIMES ITSELF");
                RefreshBoard();
                return;
            }
            if (i == Slot.Heavy) { it.State = ItemState.Free; return; }
            it.State = ItemState.Floating; it.Pos.y = W.Sea; _vel[i] = Vector3.zero;
            Ev(EventKind.Splash, -1, 0, it.Pos);
        }

        public float GroundY(Vector3 p)
        {
            if (Cast == null) return -100f;
            var hit = Cast(new Vector3(p.x, 40f, p.z), new Vector3(p.x, -40f, p.z));
            return hit.hit ? hit.point.y : -100f;
        }

        public Vector3 HookPos => L.JibTip(W.CraneSlew, W.CraneLuff) - Vector3.up * W.CraneHoist;
        public const float EyeBelowHook = 0.45f, LiftEyeHeight = 1.32f;   // HeavyPump.forge.json LiftEye (Tools/PropForge/forge_heavy_pump.py EYE)

        void UpdateCrane(float dt)
        {
            if (W.CraneOperator >= 0 && !Players.ContainsKey(W.CraneOperator)) W.CraneOperator = -1;
            if (W.CraneOperator >= 0 && Real < _craneUntil)
            {
                W.CraneSlew = Mathf.Repeat(W.CraneSlew + _craneAxes.x * 24f * dt, 360f);
                W.CraneLuff = Mathf.Clamp(W.CraneLuff - _craneAxes.y * 9f * dt, L.LuffMin, L.LuffMax);   // boom out = lower the jib
                W.CraneHoist = Mathf.Clamp(W.CraneHoist - _craneAxes.z * 1.0f * dt, L.HoistMin, L.HoistMax);
            }
            if (W.CraneHooked >= 0)
            {
                ref var it = ref W.Items[W.CraneHooked];
                var want = HookPos - Vector3.up * (EyeBelowHook + LiftEyeHeight);
                // the load sits down on whatever is under it instead of passing through
                float floor = GroundY(want);
                if (L.OnFloatRect(want, 0.2f) && want.y < W.FloatY + 0.5f) floor = Mathf.Max(floor, W.FloatY);
                if (want.y < floor) { W.CraneHoist = Mathf.Max(L.HoistMin, W.CraneHoist - (floor - want.y)); want.y = floor; }
                it.Pos = want; it.Rot = Quaternion.Euler(0, W.CraneSlew, 0);
            }
        }

        // ---- the core: Tools/pacing.py Sim.step, line for line ----
        void Core(float dt)
        {
            float inlet = InletY(out bool floatActive, out bool connected);
            float s = W.Sea - inlet;
            float x = Mathf.Clamp01((s - T.submersionLoss) / (T.submersionFull - T.submersionLoss));
            float f = Mathf.Pow(x, T.flowCurveExponent);
            bool sputter = s < T.submersionAir && W.Primed && connected;
            if (floatActive) W.Primed = true;
            else if (W.Primed && s < T.submersionLoss)
            {
                _airT += dt;
                if (_airT >= T.airLossSeconds) { W.Primed = false; Ev(EventKind.PrimeLost, -1, 0, L.OnFloat(L.Pump, W.FloatY)); }
            }
            else _airT = 0;
            float rated = T.pumpStarterRated + (Has(HarbourFlags.HeavyCoupled) ? T.pumpHeavyRated : 0f);
            W.Cooling = rated * f * (W.Primed ? 1f : 0f);
            W.Flow = W.Primed ? f : 0f;
            W.Air = (byte)(!W.Primed ? (Has(HarbourFlags.EverPrimed) ? 2 : 0) : sputter ? 1 : 0);
            if (sputter && W.Contract >= 0 && !_everSputter)
            {
                _everSputter = true; Set(HarbourFlags.FirstFailure);
                Ev(EventKind.Splutter, -1, 0, L.OnFloat(L.Pump, W.FloatY), "THE INTAKE IS SUCKING AIR");
            }

            var c = Active;
            bool running = c != null;
            bool oc = running && c.oc;
            bool publicLoad = !running && DataCenter.Online(T, W);
            float expansionCapacity = DataCenter.ExpansionCapacity(T, W);
            float H = 0;
            Span<float> heats = stackalloc float[2];
            for (int i = 0; i < 2; i++)
            {
                ref var r = ref W.Racks[i];
                r.Overclock = oc;
                bool on = r.Installed && (running || (publicLoad && i == 1)) && r.State != 3;
                float heat = oc ? T.rackOcHeat : running ? T.rackHeat : T.rackHeat * T.publicRackLoad;
                heats[i] = on ? heat * r.Load * (i == 1 ? expansionCapacity : 1f) : 0f;
                H += heats[i];
            }
            W.Heat = H;
            float used = Mathf.Min(H, W.Cooling);
            float compute = 0;
            for (int i = 0; i < 2; i++)
            {
                ref var r = ref W.Racks[i];
                if (!r.Installed) continue;
                float h = heats[i];
                float share = H > 1e-6f ? W.Cooling * h / H : 0f;
                float deficit = h > 1e-6f ? Mathf.Max(0f, h - share) / h : 0f;
                float target = T.rackAmbientC + (h > 0 ? T.rackLoadC * h / T.rackHeat + T.rackDeficitC * deficit : 0f);
                r.Temp += (target - r.Temp) * Mathf.Min(1f, dt / T.rackTauSeconds);
                bool tripped = r.State == 3;
                if (r.Temp >= T.rackTripC && !tripped)
                {
                    tripped = true;
                    var rack = i == 1 && DataCenter.Placed(W, HardwareKind.Rack)
                        ? DataCenter.Position(L, W, HardwareKind.Rack) : L.OnFloat(L.Racks[i], W.FloatY);
                    Ev(EventKind.Trip, -1, i, rack);
                }
                if (tripped && r.Temp <= T.rackResumeC) tripped = false;
                if (r.Temp <= T.rackThrottleC) r.Load = 1f;
                else
                {
                    float k = Mathf.Min(1f, (r.Temp - T.rackThrottleC) / (T.rackThrottleFullC - T.rackThrottleC));
                    r.Load = 1f + (T.rackThrottleFloor - 1f) * k;
                }
                bool on = (running || (publicLoad && i == 1)) && !tripped;
                if (running && on) compute += (oc ? T.rackOcCompute : T.rackCompute) * r.Load * (i == 1 ? expansionCapacity : 1f);
                r.State = (byte)(tripped ? 3 : !on ? 0 : r.Load < 0.999f ? 2 : 1);
                r.Fan = tripped ? 0f : on ? Mathf.Clamp01(0.45f + 0.55f * h / T.rackOcHeat) : 0.12f;
            }

            W.Litres += used * T.litresPerCooling * dt;
            W.Sea = Startup.AtSea(W) ? T.startSeaLevel : (float)(T.startSeaLevel - _basin.LitresToDrop(W.Litres));
            W.SimTime += dt;

            if (c != null)
            {
                W.Work += compute * dt;
                if (c.rush > 0) W.RushLeft -= dt;
                if (W.Work >= c.work)
                {
                    W.Money += c.pay; W.Earned += c.pay; W.Dogs += c.dogs; W.Jobs++;
                    W.LastDone = W.Contract; W.SampleSeed = UnityEngine.Random.Range(1, int.MaxValue);
                    Set(HarbourFlags.EverPaid);
                    Ev(EventKind.JobDone, -1, W.Contract, default, c.title + (W.Operator >= 0 && !string.IsNullOrEmpty(W.OperatorName) ? ". OPERATOR: " + W.OperatorName : ""));
                    Ev(EventKind.Payout, -1, c.pay);
                    if (c.id == "final" && !Has(HarbourFlags.FinaleDone))
                    {
                        Set(HarbourFlags.FinaleDone); W.Phase = 1; W.PhaseT = 0; W.FinaleTime = (float)W.SimTime;
                        Ev(EventKind.Finale);
                    }
                    W.Contract = -1; W.Work = 0; W.RushLeft = 0; ClearOperator();
                    RefreshBoard();
                }
                else if (c.rush > 0 && W.RushLeft <= 0)
                {
                    Ev(EventKind.RushFailed, -1, W.Contract, default, "RUSH FAILED: NO PAY. THE OFFER IS STILL ON THE BOARD.");
                    W.Contract = -1; W.Work = 0; W.RushLeft = 0; ClearOperator();
                    RefreshBoard();
                }
            }
        }

        void AfterCore(float realDt)
        {
            // the float rides the sea down to its collars, then hangs
            bool atSea = Startup.AtSea(W);
            float fy = atSea ? L.DeckStart - W.Raid.HullDamage * .002f :
                Mathf.Max(L.DeckGrounded, L.DeckStart + (W.Sea - T.startSeaLevel));
            W.FloatY = fy;
            if (!atSea && !Has(HarbourFlags.FloatGrounded) && fy <= L.DeckGrounded + 1e-4f)
            {
                Set(HarbourFlags.FloatGrounded);
                Ev(EventKind.Clank, -1, 0, new Vector3(0, fy, 0), "CLANK. THE FLOAT IS HANGING ON ITS PILING COLLARS.");
            }
            if (!Has(HarbourFlags.SpitWalkable) && Drop >= T.revealWalkDrop)
            {
                Set(HarbourFlags.SpitWalkable);
                Ev(EventKind.Reveal, -1, 0, L.Spit[L.Spit.Length - 1], "THE SPIT IS DRY: YOU CAN WALK OUT TO THE WORKBOAT");
            }
            if (W.Phase == 1) { W.PhaseT += realDt; if (W.PhaseT >= 14f) W.Phase = 2; }
            W.Banner = W.Air == 2 ? "PRIME LOST: SUBMERGE THE INTAKE, THEN HOLD THE PRIMER"
                : W.Air == 1 ? "INTAKE SUCKING AIR: GET IT DEEPER"
                : W.Racks[0].State == 3 || W.Racks[1].State == 3 ? "RACK TRIPPED: TOO HOT"
                : W.Racks[0].State == 2 || W.Racks[1].State == 2 ? "RACK THROTTLED: NOT ENOUGH COOLING"
                : "";
            var list = new PlayerWire[Players.Count]; int k = 0;
            foreach (var p in Players.Values) list[k++] = p;
            W.Players = list;
        }

        public void RefreshBoard()
        {
            var b = new List<short>();
            for (short i = 0; i < T.contracts.Length; i++)
            {
                if (i == W.Contract) continue;
                if (Unlocked(i)) b.Add(i);
            }
            W.Board = b.ToArray();
            if (Has(HarbourFlags.HeavyCoupled)) Set(HarbourFlags.FinalUnlocked);
            if (Has(HarbourFlags.FloatDeployed) && Has(HarbourFlags.Rack2)) Set(HarbourFlags.RushUnlocked);
        }

        public bool Unlocked(int i)
        {
            if (W.Startup.Enabled) return false;
            var c = T.contracts[i];
            if (c.id == "final") return !T.finalUnlockNeedsHeavyPump || Has(HarbourFlags.HeavyCoupled);
            if (c.rush > 0) return Has(HarbourFlags.FloatDeployed) && Has(HarbourFlags.Rack2);
            return c.tier == 0 || Has(HarbourFlags.FloatDeployed);
        }

        // ================================================================ actions

        Vector3 Eye(sbyte p) => Players.TryGetValue(p, out var w) ? w.Pos + Vector3.up * 1.6f : new Vector3(0, 100, 0);
        sbyte HeldBy(sbyte p) { for (sbyte i = 0; i < Slot.Count; i++) if (W.Items[i].State == ItemState.Held && W.Items[i].Holder == p) return i; return -1; }
        bool Busy() => W.Phase == 1;

        /// <summary>A player's action, validated against the current state (host only).</summary>
        public void Apply(sbyte p, MAct a)
        {
            if (JetSki.Riding(W, p) && a.Verb is not (Verb.JetSkiDrive or Verb.JetSkiLeave)) return;
            if (Raid.Repairing(W, p) && a.Verb is not (Verb.RaidRepairTap or Verb.RaidRepairCancel)) return;
            if (!Startup.Plant(W) && (a.Verb is Verb.Hold or Verb.Latch or Verb.CraneEnter ||
                (a.Verb == Verb.Grab && a.A is Slot.Head or Slot.Float or Slot.Heavy))) return;
            switch (a.Verb)
            {
                case Verb.Hold:
                    if (a.A == Target.Primer)
                    {
                        if (W.Items[Slot.Float].State == ItemState.Floating) { RefuseOnce(p, "NOT NEEDED: THE FLOATING INTAKE PRIMES ITSELF"); break; }
                        if (Vector3.Distance(Eye(p), L.OnFloat(L.Pump, W.FloatY)) > 3.2f) break;
                        if (!W.Primed && W.Sea - InletY(out _, out _) <= T.submersionLoss) RefuseOnce(p, "THE INTAKE ISN'T UNDER WATER: NOTHING TO PRIME");
                        _primerUntil = Real + 0.3;
                    }
                    else if (a.A == Target.Reel0 || a.A == Target.Reel1)
                    {
                        int r = a.A - Target.Reel0;
                        if (!W.Reels[r].Installed) break;
                        if (Vector3.Distance(Eye(p), L.OnFloat(L.Reels[r], W.FloatY)) > 3.2f) break;
                        _reelUntil[r] = Real + 0.3; _reelDir[r] = a.B >= 0 ? 1 : -1;
                    }
                    break;

                case Verb.Grab:
                {
                    int i = a.A;
                    if (i < 0 || i >= Slot.Count || i == Slot.Heavy) break;
                    ref var it = ref W.Items[i];
                    if (it.State is ItemState.Gone or ItemState.Hooked or ItemState.Coupled or ItemState.Stowed) break;
                    if (it.State == ItemState.Held) { if (it.Holder != p) RefuseOnce(p, NameOf(it.Holder) + " HAS IT"); break; }
                    if (Vector3.Distance(Eye(p), it.Pos) > 3.4f) break;
                    if (i == Slot.Crate)
                    {
                        if (!TryHotbarPickup(p, it.Pos, out byte slot, out bool equip)) break;
                        it.State = equip ? ItemState.Held : ItemState.Stowed;
                        it.Holder = p;
                        it.Mount = (sbyte)slot;
                        break;
                    }
                    if (HeldBy(p) >= 0 || DataCenter.Held(W, p) >= 0) { RefuseOnce(p, "YOUR HANDS ARE FULL"); break; }
                    it.State = ItemState.Held; it.Holder = p; it.Mount = -1;
                    break;
                }

                case Verb.Drop:
                case Verb.Throw:
                {
                    sbyte i = HeldBy(p);
                    if (i < 0) break;
                    ref var it = ref W.Items[i];
                    var hand = HandPose(p, i, out _);
                    var at = Vector3.Distance(a.V, hand) < 2.5f ? a.V : hand;
                    it.State = ItemState.Free; it.Holder = it.Mount = -1; it.Pos = at;
                    _vel[i] = Vector3.ClampMagnitude(a.W, a.Verb == Verb.Throw ? 9f : 3f);
                    break;
                }

                case Verb.Latch:
                {
                    ref var it = ref W.Items[Slot.Head];
                    if (!(it.State == ItemState.Held && it.Holder == p))
                    {
                        if (W.Items[Slot.Float].State == ItemState.Held && W.Items[Slot.Float].Holder == p) RefuseOnce(p, "THE FLOATING INTAKE DOESN'T GO ON A BRACKET: PUT IT IN THE WATER");
                        break;
                    }
                    int mount = a.A == Target.BracketLow ? 1 : 0;
                    if (mount == 1 && Startup.AtSea(W)) break;
                    var seat = mount == 0 ? L.SeatHigh(W.FloatY) : L.SeatLow;
                    if (Vector3.Distance(Eye(p), seat) > 3.0f) { RefuseOnce(p, "GET CLOSER TO THE BRACKET"); break; }
                    if (HosePath(0, seat) > W.Reels[0].Payout + 0.05f) { RefuseOnce(p, "THE HOSE WON'T REACH: PAY OUT MORE AT THE REEL"); break; }
                    it.State = ItemState.Latched; it.Holder = -1; it.Mount = (sbyte)mount; it.Pos = seat;
                    Ev(EventKind.Clank, p, 1, seat);
                    break;
                }

                case Verb.Accept:
                {
                    if (Busy()) break;
                    if (W.Contract >= 0) { RefuseOnce(p, "ONE JOB AT A TIME: FINISH THE CURRENT ONE"); break; }
                    int ci = a.A;
                    if (ci < 0 || ci >= T.contracts.Length || !Unlocked(ci)) break;
                    var c = T.contracts[ci];
                    W.Contract = (short)ci; W.Work = 0; W.RushLeft = c.rush; ClearOperator();
                    Set(HarbourFlags.EverAccepted);
                    Ev(EventKind.Toast, p, ci, default, NameOf(p) + " ACCEPTED " + c.title);
                    RefreshBoard();
                    break;
                }

                case Verb.Buy:
                {
                    if (Busy()) break;
                    int si = a.A;
                    if (si < 0 || si >= T.shop.Length) break;
                    var item = T.shop[si];
                    if (!Startup.CanBuy(W, item.id))
                    {
                        RefuseOnce(p, Startup.CanDepart(W) ? "START THE GAME AT THE MAIN TERMINAL TO UNLOCK UPGRADES"
                            : "COMPLETE THE LAPTOP TUTORIAL FIRST");
                        break;
                    }
                    bool watercraft = item.id == JetSki.ShopId;
                    bool raidSupply = Raid.Supply(item.id);
                    int hardware = DataCenter.OrderSlot(W, DataCenter.ShopSlot(item.id));
                    if (hardware >= 0 && a.B != hardware + 1) { RefuseOnce(p, "THE ORDER HAS CHANGED: CHECK THE SHOP"); break; }
                    bool legacyRack = Has(HarbourFlags.Rack2) && !DataCenter.Placed(W, HardwareKind.Rack);
                    bool owned = raidSupply ? item.id == "wrench" && W.Raid.Wrench :
                        watercraft ? W.JetSki.State != JetSkiState.Unowned : item.id == "float" ? Has(HarbourFlags.FloatBought) :
                        hardware >= 0 && (W.Hardware[hardware].State != HardwareState.Unordered ||
                            (legacyRack && (hardware == (int)HardwareKind.Rack || DataCenter.IsServer((HardwareKind)hardware))));
                    if (owned) { Refuse(p, "ALREADY ORDERED BY " + (_boughtBy[si] ?? "THE CREW")); break; }
                    if ((hardware >= 0 || watercraft || raidSupply) && !AtEquipmentTerminal(p))
                    { RefuseOnce(p, "ORDER HARDWARE FROM THE MAIN TERMINAL"); break; }
                    if (W.Money < item.price) { Refuse(p, $"NOT ENOUGH MONEY: ${item.price} NEEDED"); break; }
                    if (item.id == "salvage" && !Salvage(true)) { Refuse(p, "NOTHING TO SALVAGE: EVERYTHING IS WHERE IT CAN BE REACHED"); break; }
                    W.Money -= item.price;
                    _boughtBy[si] = NameOf(p);
                    if (item.id == "float")
                    {
                        Set(HarbourFlags.FloatBought);
                        ref var cr = ref W.Items[Slot.Crate];
                        cr.State = ItemState.Resting; cr.Pos = IntakeDeliveryPoint; cr.Rot = Quaternion.Euler(0, 20, 0); cr.Holder = -1;
                        W.Reels[1].Installed = true;
                    }
                    else if (hardware >= 0)
                    {
                        QueueHardware(hardware);
                    }
                    else if (watercraft) OrderJetSki();
                    else if (raidSupply)
                    {
                        if (item.id == "wrench") W.Raid.Wrench = true;
                        else if (item.id == "flare") { W.Raid.FlareGun = true; W.Raid.FlareRounds += T.raidFlarePack; }
                        else W.Raid.Bandages += T.raidBandagePack;
                    }
                    else if (item.id == "salvage") Salvage(false);
                    Ev(EventKind.Purchase, p, -item.price, default, NameOf(p) + " BOUGHT " + item.title);
                    RefreshBoard();
                    break;
                }

                case Verb.CraneEnter:
                    if (Startup.AtSea(W)) break;
                    if (W.CraneOperator >= 0 && W.CraneOperator != p) { RefuseOnce(p, NameOf(W.CraneOperator) + " IS ON THE CRANE"); break; }
                    if (Vector3.Distance(Eye(p), L.CraneControls + Vector3.up) > 3.2f) break;
                    if (L.CraneBase.y + 0.6f < W.Sea) { RefuseOnce(p, "THE CRANE CONTROLS ARE STILL UNDER WATER"); break; }
                    W.CraneOperator = p;
                    break;
                case Verb.CraneLeave:
                    if (W.CraneOperator == p) W.CraneOperator = -1;
                    break;
                case Verb.CraneInput:
                    if (W.CraneOperator != p) break;
                    _craneAxes = new Vector3(Mathf.Clamp(a.V.x, -1, 1), Mathf.Clamp(a.V.y, -1, 1), Mathf.Clamp(a.V.z, -1, 1));
                    _craneUntil = Real + 0.3;
                    break;
                case Verb.CraneLatch:
                {
                    if (W.CraneOperator != p) break;
                    var hookEye = HookPos - Vector3.up * EyeBelowHook;
                    if (W.CraneHooked >= 0)
                    {
                        ref var it = ref W.Items[W.CraneHooked];
                        var pad = L.PadCouple(W.FloatY);
                        var flat = new Vector2(it.Pos.x - pad.x, it.Pos.z - pad.z);
                        if (W.CraneHooked == Slot.Heavy && flat.magnitude < 1.5f && Mathf.Abs(it.Pos.y - pad.y) < 1.2f)
                        {
                            it.State = ItemState.Coupled; it.Pos = pad; it.Rot = Quaternion.identity;
                            Set(HarbourFlags.HeavyCoupled);
                            Ev(EventKind.Couple, p, 0, pad, "HEAVY PUMP COUPLED: COOLING DOUBLED. THE BIG ONE IS ON THE BOARD.");
                            RefreshBoard();
                        }
                        else { it.State = ItemState.Free; _vel[W.CraneHooked] = Vector3.zero; }
                        W.CraneHooked = -1;
                    }
                    else
                    {
                        ref var hv = ref W.Items[Slot.Heavy];
                        var eye = hv.Pos + Vector3.up * LiftEyeHeight;
                        if (hv.State != ItemState.Coupled && Vector3.Distance(eye, hookEye) < 1.1f)
                        {
                            hv.State = ItemState.Hooked; W.CraneHooked = Slot.Heavy;
                            Ev(EventKind.Clank, p, 2, eye);
                        }
                        else RefuseOnce(p, "NOTHING ON THE HOOK: LOWER IT ONTO THE PUMP'S LIFTING EYE");
                    }
                    break;
                }
                case Verb.Ping:
                    Ev(EventKind.Ping, p, 0, a.V);
                    break;
                case Verb.Badge:
                {
                    // a badge scan at the contract terminal: the presenting player clocks in as the order's operator.
                    // Checked here, not trusted from the client: their own avatar says they hold the badge out, they
                    // stand at the terminal, and there is an order. A repeat is harmless (A = 0); the pay is unchanged.
                    if (!Players.TryGetValue(p, out var pw) || (pw.Flags & PFlags.Badge) == 0) break;
                    if (Vector3.Distance(Eye(p), L.OnFloat(L.Terminal, W.FloatY) + Vector3.up * 1.0f) > 3.0f) { RefuseOnce(p, "GET TO THE TERMINAL TO SCAN YOUR BADGE"); break; }
                    if (W.Contract < 0) { RefuseOnce(p, "NO ORDER TO CLOCK IN ON: ACCEPT ONE AT THE TERMINAL"); break; }
                    bool fresh = W.Operator != p;
                    if (fresh) { W.Operator = p; W.OperatorName = NameOf(p); }
                    Ev(EventKind.ClockIn, p, fresh ? 1 : 0, L.OnFloat(L.Terminal, W.FloatY), W.OperatorName);
                    break;
                }
                case Verb.HardwareGrab: GrabHardware(p, a.A); break;
                case Verb.HardwarePlace: PlaceHardware(p, a); break;
                case Verb.HardwareSelect: SelectHardware(p, a.A); break;
                case Verb.HardwareLink: LinkHardware(p); break;
                case Verb.OpenLaptop: OpenLaptop(p); break;
                case Verb.AcceptSubscriber: AcceptSubscriber(p, a.A); break;
                case Verb.SubmitPrompt: SubmitPrompt(p, a); break;
                case Verb.CollectDrift: CollectDrift(p, a); break;
                case Verb.StoreSalvage: StoreSalvage(p); break;
                case Verb.TakeSalvage: TakeSalvage(p, a.A); break;
                case Verb.UpgradePc: UpgradePc(p); break;
                case Verb.ExpandDeck: ExpandDeck(p, a.A); break;
                case Verb.Depart: Depart(p); break;
                case Verb.JetSkiBoard: BoardJetSki(p); break;
                case Verb.JetSkiDrive: DriveJetSki(p, a); break;
                case Verb.JetSkiLeave: LeaveJetSki(p); break;
                case Verb.JetSkiRecall:
                    if (Startup.AtSea(W) && AtEquipmentTerminal(p) && JetSki.CanRecall(L, W)) OrderJetSki();
                    break;
                case Verb.RaidUseTool: UseRaidTool(p, (RaidTool)a.A); break;
                case Verb.RaidLoot: TakeRaidLoot(p, a.A); break;
                case Verb.RaidRepairStart: StartRepair(p, (RaidRepair)a.A); break;
                case Verb.RaidRepairTap: RepairTap(p, a); break;
                case Verb.RaidRepairCancel:
                    if (Raid.Repairing(W, p)) EndRepair();
                    break;
                case Verb.Dev:
                    Dev(p, a);
                    break;
            }
        }

        void RefuseOnce(sbyte p, string text)
        {
            if (Real - _lastRefuse < 0.8) return;
            _lastRefuse = Real;
            Refuse(p, text);
        }

        /// <summary>The salvage call-out: lost heavy things back where they can be reached. test: only report if any.</summary>
        bool Salvage(bool test)
        {
            bool any = false;
            ref var hv = ref W.Items[Slot.Heavy];
            if (hv.State == ItemState.Free || (hv.State == ItemState.Resting && Vector3.Distance(hv.Pos, L.CradleCouple) > 0.5f && hv.Pos.y < W.Sea))
            { any = true; if (!test) { hv.State = ItemState.Resting; hv.Pos = L.CradleCouple; } }
            ref var cr = ref W.Items[Slot.Crate];
            if ((cr.State == ItemState.Resting || cr.State == ItemState.Free) && Vector3.Distance(cr.Pos, IntakeDeliveryPoint) > 2f && !L.OnFloatRect(cr.Pos))
            { any = true; if (!test) { cr.State = ItemState.Resting; cr.Pos = IntakeDeliveryPoint; } }
            ref var fl = ref W.Items[Slot.Float];
            if (fl.State == ItemState.Resting && fl.Pos.y > W.Sea + 0.2f)
            { any = true; if (!test) { fl.State = ItemState.Floating; fl.Pos = new Vector3(L.Reels[1].x - 1.5f, W.Sea, L.FloatHalfZ + 2.5f); } }
            ref var hd = ref W.Items[Slot.Head];
            if ((hd.State == ItemState.Resting || hd.State == ItemState.Free) && !L.OnFloatRect(hd.Pos) && hd.Pos.y > W.Sea + 0.2f)
            { any = true; if (!test) { hd.State = ItemState.Resting; hd.Pos = new Vector3(L.Reels[0].x + 0.55f, W.FloatY, L.Reels[0].y + 0.75f); } }
            return any;
        }

        /// <summary>Test and capture shortcuts (only accepted from automated runs, see SlaGame).</summary>
        void Dev(sbyte p, MAct a)
        {
            switch (a.A)
            {
                case 1: W.Money = (int)a.F; break;                                     // set money
                case 2: W.Litres = LitresForDrop(a.F); W.Sea = T.startSeaLevel - a.F; AfterCore(0); RefreshBoard(); break;   // jump to a drop
                case 3: W.Primed = true; Set(HarbourFlags.EverPrimed); break;
                case 4: { ref var h = ref W.Items[Slot.Heavy]; h.State = ItemState.Coupled; Set(HarbourFlags.HeavyCoupled); RefreshBoard(); break; }
                case 5: { ref var it = ref W.Items[Slot.Head]; it.State = ItemState.Latched; it.Mount = (sbyte)a.B; it.Holder = -1; break; }
                case 6: W.Contract = -1; W.Work = 0; ClearOperator(); break;
            }
        }

        void ClearOperator() { W.Operator = -1; W.OperatorName = ""; }

        public double LitresForDrop(float drop)
        {
            double lo = 0, hi = 2e8;
            for (int i = 0; i < 60; i++) { double mid = (lo + hi) / 2; if (_basin.LitresToDrop(mid) < drop) lo = mid; else hi = mid; }
            return lo;
        }

        /// <summary>A player left: whatever they held is dropped where they last stood; they leave the crane.</summary>
        public void PlayerLeft(sbyte id)
        {
            if (Raid.Repairing(W, id)) EndRepair();
            LeaveJetSki(id);
            ReturnHardware(id);
            BankSalvage(id);
            for (int i = 0; i < Slot.Count; i++)
            {
                ref var it = ref W.Items[i];
                if ((it.State is ItemState.Held or ItemState.Stowed) && it.Holder == id)
                {
                    var at = LastValid.TryGetValue(id, out var lv) ? lv : L.OnFloat(L.Spawn, W.FloatY);
                    it.State = ItemState.Free; it.Holder = it.Mount = -1; it.Pos = at + Vector3.up * 0.4f; _vel[i] = Vector3.zero;
                }
            }
            if (W.CraneOperator == id) W.CraneOperator = -1;
            Players.Remove(id);
        }

        /// <summary>A loaded save: runtime caches that are not on the wire.</summary>
        public void AfterLoad()
        {
            RestoreJetSki();
            RestoreRaid();
            Array.Resize(ref W.Hardware, DataCenter.Count);
            if (W.Startup.Enabled)
            {
                Array.Resize(ref W.Startup.Jobs, Startup.Applicants.Length);
                Array.Resize(ref W.Startup.Drift, Startup.DriftSlots);
                BankSalvage(-1);
                if (W.Startup.Gpus > 0) AdjustBarrel(SalvageInventory.Gpu(1), W.Startup.Gpus);
                W.Startup.Gpus = 0;
                for (int i = 0; i < W.Startup.Jobs.Length; i++)
                {
                    ref var job = ref W.Startup.Jobs[i];
                    if (string.IsNullOrEmpty(job.Name))
                        job.Name = i < Names.Length ? Names[i] : Startup.Applicants[i];
                }
                W.Startup.NextApplicant = Math.Max(W.Startup.NextApplicant, W.Startup.Jobs.Length);
            }
            for (int i = 0; i < W.Hardware.Length; i++)
            {
                if (W.Hardware[i].State == HardwareState.Held)
                {
                    ReleaseHardware(ref W.Hardware[i]);
                }
                else if (W.Hardware[i].State == HardwareState.Delivering && W.DeliveryFlight <= 0)
                {
                    // Saves from the single-parcel version have no shared flight clock.
                    W.Hardware[i].State = HardwareState.Queued;
                }
            }
            _lastFloatY = W.FloatY;
            _everSputter = Has(HarbourFlags.FirstFailure);
            if (W.Items[Slot.Crate].State == ItemState.Stowed)
            {
                ref var crate = ref W.Items[Slot.Crate];
                crate.State = ItemState.Resting;
                crate.Holder = crate.Mount = -1;
                crate.Pos = IntakeDeliveryPoint;
            }
            for (int i = 0; i < Slot.Count; i++) if (W.Items[i].State == ItemState.Held || W.Items[i].State == ItemState.Hooked) { W.Items[i].State = ItemState.Free; W.Items[i].Holder = -1; }
            W.CraneOperator = -1; W.CraneHooked = -1;
            W.Players = new PlayerWire[0];
            if (string.IsNullOrEmpty(W.OperatorName) || W.Contract < 0) ClearOperator();   // saves from before the badge have none (0 would name player 0)
            RefreshBoard();
        }
    }
}
