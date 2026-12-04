using System;
using System.Text;
using SLA.World;
using UnityEngine;

namespace SLA.Net
{
    public enum PromptState : byte { Applicant, Waiting, Rendering, BetweenRequests, Cancelled }
    public enum DriftKind : byte { None, Planks, Tape, Gpu }

    [Serializable]
    public struct PromptJobWire
    {
        public PromptState State;
        public short Request;
        public byte Prompt, Failures;
        public float Seconds;
        public string Name, PromptText;
    }

    [Serializable]
    public struct DriftWire
    {
        public DriftKind Kind;
        public byte GpuTier;
        public short Id;
        public Vector2 Position;
    }

    [Serializable]
    public struct SalvageStack
    {
        public sbyte Player;
        public byte Slot, Kind;
        public int Count;
        public bool Selected;
    }

    [Serializable]
    public struct StartupWire
    {
        public bool Enabled, LaptopOpened;
        public int ManualCompleted, Planks, Tape, Gpus, NextApplicant;
        public byte DeckWings;
        public float NextDrift;
        public int DriftSeed, DriftSequence;
        public PromptJobWire[] Jobs;
        public DriftWire[] Drift;
        public SalvageStack[] Salvage;
        public int[] StoredGpus;
        public byte PcGpuTier;
        public double DepartedAt;
    }
}

namespace SLA.Sim
{
    using Net;

    public static class Startup
    {
        public static readonly string[] Applicants = { "Mina", "Cal", "Jo", "Sam" };
        public static readonly string[] Prompts =
        {
            "Draw a dog in yellow rain boots.",
            "Write a bedtime story about a nervous crab.",
            "Draw a seal running a tiny coffee shop.",
            "Make a poster for a bird disco.",
            "Draw a lobster driving a forklift.",
            "Write a weather report for a fishbowl.",
            "Draw a cat in a captain's hat.",
            "Write a menu for a moon cafe.",
        };
        public const int DriftSlots = 3;
        public const int FailureLimit = 3;

        public static bool AtSea(in WorldWire w) => (w.Flags & (int)HarbourFlags.AtSea) != 0;
        public static bool Plant(in WorldWire w) => !w.Startup.Enabled || w.Racks[0].Installed;
        public static bool HasWing(in WorldWire w, int side) => (w.Startup.DeckWings & (1 << side)) != 0;
        public static bool ShopVisible(in WorldWire w, string id)
        {
            if (w.Startup.Enabled && w.Startup.ManualCompleted == 0) return id is "table" or "laptop";
            if (id == JetSki.ShopId || Raid.Supply(id)) return AtSea(w);
            return w.Startup.Enabled || id != "laptop";
        }
        public static bool CanBuy(in WorldWire w, string id) => ShopVisible(w, id) &&
            (id is not ("float" or "salvage") || Plant(w));
        public static float GpuSpeed(Tuning t, in WorldWire w) => 1f + w.Startup.PcGpuTier * t.gpuTierStep;

        public static int AcceptedSubscribers(in WorldWire w)
        {
            if (!w.Startup.Enabled) return 0;
            int accepted = 0;
            foreach (var request in w.Startup.Jobs)
                if (request.State is not (PromptState.Applicant or PromptState.Cancelled)) accepted++;
            return accepted;
        }

        public static string DriftName(DriftKind kind) => kind switch
        {
            DriftKind.Planks => "PLANK BUNDLE",
            DriftKind.Tape => "DUCT TAPE",
            DriftKind.Gpu => "SALVAGED GPU",
            _ => "",
        };
        public static Vector3 WingLatch(Layout l, float floatY, int side) =>
            new((side == 0 ? -1 : 1) * (l.FloatHalfX - .15f), floatY + .7f, l.ExpansionHalfLength - .28f);

        public static bool Matches(string typed, string expected) =>
            !string.IsNullOrWhiteSpace(typed) && typed.Length <= 200 &&
            string.Equals(Clean(typed), Clean(expected), StringComparison.OrdinalIgnoreCase);

        public static string RequestedPrompt(in PromptJobWire job) =>
            string.IsNullOrEmpty(job.PromptText) ? Prompts[job.Prompt % Prompts.Length] : job.PromptText;

        static string Clean(string input)
        {
            var clean = new StringBuilder(input.Length);
            bool space = false;
            foreach (char c in input)
            {
                if (char.IsWhiteSpace(c)) { space = clean.Length > 0; continue; }
                if (!char.IsLetterOrDigit(c)) continue;
                if (space) clean.Append(' ');
                clean.Append(c);
                space = false;
            }
            return clean.ToString();
        }
    }

    public sealed partial class HarbourSim
    {
        public Func<float, float, float> BedAt;
        public string[] SubscriberNames { get; set; }
        public string[] SubscriberPrompts { get; set; }
        string[] Names => SubscriberNames?.Length > 0 ? SubscriberNames : Startup.Applicants;
        string[] ManualPrompts => SubscriberPrompts?.Length > 0 ? SubscriberPrompts : Startup.Prompts;

        public void StartBusiness(bool preservePlant = false)
        {
            W.Startup = new StartupWire
            {
                Enabled = true, Jobs = new PromptJobWire[Startup.Applicants.Length], Drift = new DriftWire[Startup.DriftSlots],
                NextDrift = T.firstDriftSeconds, DriftSeed = Environment.TickCount,
            };
            foreach (ref var job in W.Startup.Jobs.AsSpan()) AssignApplicant(ref job);
            if (!preservePlant)
            {
                W.Racks[0].Installed = false;
                W.Reels[0].Installed = false;
            }
            StartOffshore();
        }

        bool AtLaptop(sbyte p) => W.Startup.Enabled && !Busy() &&
            DataCenter.Placed(W, HardwareKind.Table) && DataCenter.Placed(W, HardwareKind.Laptop) &&
            Vector3.Distance(Eye(p), DataCenter.Position(L, W, HardwareKind.Laptop) + Vector3.up * .15f) <= 3f;

        void OpenLaptop(sbyte p)
        {
            if (AtLaptop(p)) W.Startup.LaptopOpened = true;
        }

        public void StartOffshore()
        {
            if (Startup.AtSea(W)) return;
            Set(HarbourFlags.AtSea);
            W.Flags &= ~(int)HarbourFlags.FloatGrounded;
            W.Startup.DepartedAt = W.SimTime;
            W.Sea = T.startSeaLevel;
            W.FloatY = L.DeckStart;
            W.Contract = -1;
            W.Phase = 0;
            W.Work = W.RushLeft = 0;
            W.CraneOperator = W.CraneHooked = -1;
            ClearOperator();
            LastValid.Clear();
            if (W.Items[Slot.Heavy].State != ItemState.Coupled) W.Items[Slot.Heavy].State = ItemState.Gone;
            ref var head = ref W.Items[Slot.Head];
            if (head.State == ItemState.Latched)
            {
                head.Mount = 0;
                head.Pos = L.SeatHigh(W.FloatY);
            }
            else if (head.State is ItemState.Free or ItemState.Resting)
            {
                head.State = ItemState.Resting;
                head.Pos = L.OnFloat(L.Reels[0] + new Vector2(.76f, -.55f), W.FloatY + .15f);
            }
            ref var crate = ref W.Items[Slot.Crate];
            if (crate.State is ItemState.Free or ItemState.Resting)
            {
                crate.State = ItemState.Resting;
                crate.Pos = IntakeDeliveryPoint;
            }
            RefreshBoard();
        }

        void AcceptSubscriber(sbyte p, int index)
        {
            if (!W.Startup.LaptopOpened || !AtLaptop(p) || index < 0 || index >= W.Startup.Jobs.Length || DataCenter.Online(T, W)) return;
            ref var job = ref W.Startup.Jobs[index];
            if (job.State != PromptState.Applicant) return;
            BeginPrompt(ref job, index);
            UpdateSubscribers();
        }

        void SubmitPrompt(sbyte p, MAct action)
        {
            if (!W.Startup.LaptopOpened || !AtLaptop(p) || action.A < 0 || action.A >= W.Startup.Jobs.Length || DataCenter.Online(T, W)) return;
            ref var job = ref W.Startup.Jobs[action.A];
            if (job.State != PromptState.Waiting || job.Seconds <= 0 || job.Request != action.B) return;
            if (!Startup.Matches(action.Text, Startup.RequestedPrompt(job)))
            {
                FailPrompt(ref job, false);
                return;
            }
            job.State = PromptState.Rendering;
            job.Seconds = T.renderSeconds;
        }

        void BeginPrompt(ref PromptJobWire job, int account)
        {
            int prompt = ((ushort)job.Request + account * 2) % ManualPrompts.Length;
            job.Prompt = (byte)prompt;
            job.PromptText = ManualPrompts[prompt];
            job.Request = unchecked((short)(job.Request + 1));
            job.State = PromptState.Waiting;
            job.Seconds = T.promptSeconds;
        }

        void AssignApplicant(ref PromptJobWire job)
        {
            int applicant = W.Startup.NextApplicant++;
            var name = applicant < Names.Length ? Names[applicant] : $"Subscriber {applicant + 1}";
            job = new PromptJobWire { Name = name, Request = job.Request };
        }

        void UpdateSubscribers()
        {
            int manual = Startup.AcceptedSubscribers(W);
            int subscribers = W.WorkstationLinked ? Mathf.Max(T.launchSubscribers, manual) + W.PublicRequests / T.requestsPerSubscriber : manual;
            W.Subscribers = Mathf.Min(T.maxSubscribers, subscribers);
        }

        void FailPrompt(ref PromptJobWire job, bool late)
        {
            job.Failures++;
            bool cancelled = job.Failures >= Startup.FailureLimit;
            job.State = cancelled ? PromptState.Cancelled : PromptState.BetweenRequests;
            job.Seconds = T.nextPromptSeconds;
            if (cancelled) UpdateSubscribers();
            Ev(EventKind.SubscriberFailed, -1, late ? -job.Failures : job.Failures, default, job.Name);
        }

        void StepBusiness(float dt)
        {
            if (!W.Startup.Enabled || Busy()) return;
            TryInstallCooling();
            bool online = DataCenter.Online(T, W);
            for (int i = 0; i < W.Startup.Jobs.Length; i++)
            {
                ref var job = ref W.Startup.Jobs[i];
                if (job.State == PromptState.Applicant || (online && job.State != PromptState.Rendering)) continue;
                job.Seconds = Mathf.Max(0, job.Seconds - dt);
                if (job.Seconds > 0) continue;
                if (job.State == PromptState.Cancelled)
                {
                    AssignApplicant(ref job);
                    continue;
                }
                if (job.State == PromptState.Waiting)
                {
                    FailPrompt(ref job, true);
                    continue;
                }
                if (job.State == PromptState.BetweenRequests)
                {
                    BeginPrompt(ref job, i);
                    continue;
                }
                if (job.State == PromptState.Rendering)
                {
                    W.Startup.ManualCompleted++;
                    W.Money += T.manualPay;
                    W.Earned += T.manualPay;
                    Ev(EventKind.Payout, -1, T.manualPay, default, "LAPTOP PROMPT DELIVERED");
                }
                job.State = PromptState.BetweenRequests;
                job.Seconds = T.nextPromptSeconds;
            }
            if (Startup.AtSea(W)) StepDrift(dt);
        }

        void TryInstallCooling()
        {
            if (Startup.Plant(W) || !DataCenter.Placed(W, HardwareKind.Server) || DataCenter.CoolingSetupProblem(L, W) != null)
                return;
            W.Racks[0].Installed = true;
            W.Reels[0].Installed = true;
            RefreshBoard();
            Ev(EventKind.Toast, -1, 0, default, "COOLING EQUIPMENT INSTALLED");
        }

        void StepDrift(float dt)
        {
            var lane = L.DriftEnd - L.DriftStart;
            var current = lane.normalized * T.driftSpeed;
            int free = -1;
            for (int i = 0; i < W.Startup.Drift.Length; i++)
            {
                ref var drift = ref W.Startup.Drift[i];
                if (drift.Kind != DriftKind.None)
                {
                    drift.Position += current * dt;
                    if (Vector2.Dot(drift.Position - L.DriftStart, lane) >= lane.sqrMagnitude ||
                        (BedAt != null && BedAt(drift.Position.x, drift.Position.y) > W.Sea - .04f))
                        drift.Kind = DriftKind.None;
                }
                if (drift.Kind == DriftKind.None) free = i;
            }
            W.Startup.NextDrift -= dt;
            if (free < 0 || W.Startup.NextDrift > 0) return;
            int sequence = W.Startup.DriftSequence++;
            // Shuffle each set of two plank bundles, two tapes and a GPU so supplies stay findable.
            int[] bag = { 1, 1, 2, 2, 3 };
            var random = new System.Random(unchecked(W.Startup.DriftSeed + sequence / bag.Length));
            for (int i = bag.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (bag[i], bag[j]) = (bag[j], bag[i]);
            }
            var position = L.DriftStart + new Vector2(0, (float)random.NextDouble() * 1.15f - .35f);
            W.Startup.Drift[free] = new DriftWire { Kind = (DriftKind)bag[sequence % bag.Length],
                Id = unchecked((short)sequence), Position = position };
            if (W.Startup.Drift[free].Kind == DriftKind.Gpu)
            {
                int roll = new System.Random(unchecked(W.Startup.DriftSeed ^ (sequence * 8191))).Next(100);
                W.Startup.Drift[free].GpuTier = (byte)(roll < 42 ? 1 : roll < 69 ? 2 : roll < 86 ? 3 : roll < 96 ? 4 : 5);
            }
            W.Startup.NextDrift = Mathf.Lerp(T.driftMinSeconds, T.driftMaxSeconds,
                (float)new System.Random(unchecked(W.Startup.DriftSeed ^ sequence)).NextDouble());
        }

        void CollectDrift(sbyte p, MAct action)
        {
            if (!Startup.AtSea(W) || Busy() || action.A < 0 || action.A >= W.Startup.Drift.Length) return;
            ref var drift = ref W.Startup.Drift[action.A];
            var at = L.OnFloat(drift.Position, W.Sea + .12f);
            if (drift.Kind == DriftKind.None || drift.Id != action.B || Vector3.Distance(Eye(p), at) > 3.25f) return;
            byte kind = drift.Kind == DriftKind.Gpu ? SalvageInventory.Gpu(Mathf.Max(1, drift.GpuTier)) : (byte)drift.Kind;
            int count = kind == SalvageInventory.Planks ? T.planksPerPickup : 1;
            if (!AddSalvage(p, kind, count)) return;
            drift.Kind = DriftKind.None;
            Ev(EventKind.Toast, p, 0, at, $"+{count} {SalvageInventory.Name(kind)}");
        }

        void ExpandDeck(sbyte p, int side)
        {
            if (!Startup.AtSea(W) || Busy() || side is < 0 or > 1 || Startup.HasWing(W, side)) return;
            var at = Startup.WingLatch(L, W.FloatY, side);
            if (Vector3.Distance(Eye(p), at) > 2.8f) return;
            byte wings = (byte)(W.Startup.DeckWings | 1 << side);
            if (W.JetSki.State != JetSkiState.Unowned && !JetSki.Fits(L, wings, W.JetSki.Position, W.JetSki.Yaw))
            {
                RefuseOnce(p, "MOVE THE JET SKI OUT OF THE WAY");
                return;
            }
            if (!SpendSalvage(p, T.planksPerDeck, T.tapePerDeck))
            {
                RefuseOnce(p, $"NEEDS {T.planksPerDeck} PLANKS AND {T.tapePerDeck} DUCT TAPE");
                return;
            }
            W.Startup.DeckWings = wings;
            Ev(EventKind.Toast, p, 0, at, "NEW DECK SPACE READY");
        }
    }
}
