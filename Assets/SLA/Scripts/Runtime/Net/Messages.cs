using Mirror;
using UnityEngine;

namespace SLA.Net
{
    // The wire (Docs/TECHNICAL_DESIGN.md "Network"). Mirror message-only, as in Thalassophobia Net/Messages.cs:
    // no NetworkIdentity, no SyncVars. The host owns the harbour and sends it whole (MWorld, 15 Hz): everything a late
    // joiner must see is in that snapshot. Players own their avatar (MOwn, 30 Hz). Everything else a guest wants is an
    // MAct the host validates. MEvent is cosmetic only (sounds, toasts, payouts): missing one never desyncs anything.

    /// <summary>What a founder wears (SLA.Game.Wardrobe: palettes, hats, the profile). Colours are sRGB; the palette is a
    /// label; an unknown hat id shows as a bare head on a client that does not have it.</summary>
    [System.Serializable]
    public struct Outfit
    {
        public byte Palette; public Color32 Body; public Color32 Polo; public string Hat;
        public bool Same(Outfit o) => Palette == o.Palette && Body.Equals(o.Body) && Polo.Equals(o.Polo) && (Hat ?? "") == (o.Hat ?? "");
        public override string ToString() => $"palette {Palette} body #{ColorUtility.ToHtmlStringRGB(Body)} polo #{ColorUtility.ToHtmlStringRGB(Polo)} hat {Hat}";
    }

    /// <summary>Who a roster name belongs to. Only the host writes it: Steam when the host validated the player's Steam
    /// auth ticket (the SteamId is then the ticket's, never a claim), Session otherwise, Fixture in tests.</summary>
    public enum IdKind : byte { Session = 0, Steam = 1, Fixture = 2 }

    /// <summary>Guest -> host, first message. Pid is a stable participant id (rejoin keeps the same player slot).
    /// Ticket: a Steam auth session ticket when the guest runs Steam (the host validates it), else empty.</summary>
    public struct MHello : NetworkMessage { public string Protocol; public string Name; public string Pid; public Outfit Look; public ulong SteamClaim; public byte[] Ticket; }

    /// <summary>Guest -> host: I changed my outfit (sanitised by the host, then in the roster for everyone).</summary>
    public struct MLook : NetworkMessage { public Outfit Look; }

    /// <summary>One voice frame: 16 kHz mono mu-law, 40 ms (Thalassophobia TVoice). The host relays it and stamps the
    /// speaker from the connection it came on, never from the packet.</summary>
    public struct MVoice : NetworkMessage { public sbyte Speaker; public ushort Seq; public byte[] Data; }

    /// <summary>Host -> guest. Refused: the reason is shown on the title screen and the host disconnects.</summary>
    public struct MWelcome : NetworkMessage { public sbyte You; public double Time; public bool Refused; public string Reason; }

    [System.Serializable]
    public struct RosterEntry
    {
        public sbyte Id; public string Name; public byte Colour; public bool Here;
        public Outfit Look;
        public IdKind Kind; public ulong SteamId;   // host-written (see IdKind)
    }
    /// <summary>Host -> all, on every join and leave.</summary>
    public struct MRoster : NetworkMessage { public RosterEntry[] Crew; }

    [System.Flags]
    public enum PFlags : byte { None = 0, Swimming = 1, Climbing = 2, Pointing = 4, Winching = 8, Crane = 16, Grounded = 32, Running = 64, Badge = 128 }

    /// <summary>One avatar: feet position, look, what it is doing.</summary>
    [System.Serializable]
    public struct PlayerWire
    {
        public sbyte Id; public Vector3 Pos; public float Yaw; public float Pitch; public PFlags Flags; public Vector3 Aim;
        public byte Emote;   // SLA.Game.Expr: the founder's selected expression
    }

    /// <summary>Guest -> host (30 Hz): my avatar. The host also uses it to place what I hold.</summary>
    public struct MOwn : NetworkMessage { public PlayerWire P; }

    public enum ItemKind : byte { IntakeHead = 0, FloatIntake = 1, Crate = 2, HeavyPump = 3 }
    public enum ItemState : byte { Free = 0, Held = 1, Latched = 2, Floating = 3, Hooked = 4, Coupled = 5, Resting = 6, Gone = 7, Stowed = 8 }

    [System.Flags]
    public enum HarbourFlags
    {
        None = 0, FloatBought = 1, FloatDeployed = 2, Rack2 = 4, HeavyCoupled = 8, FloatGrounded = 16, SpitWalkable = 32,
        FinalUnlocked = 64, FinaleDone = 128, FirstFailure = 256, RushUnlocked = 512, EverPrimed = 1024, EverAccepted = 2048, EverPaid = 4096,
        AtSea = 8192
    }

    [System.Serializable]
    public struct ItemWire
    {
        public ItemKind Kind; public ItemState State; public sbyte Holder; public sbyte Mount; public Vector3 Pos; public Quaternion Rot;
    }

    [System.Serializable]
    public struct RackWire { public bool Installed; public float Temp; public byte State; public float Load; public bool Overclock; public float Fan; }
    [System.Serializable]
    public struct ReelWire { public bool Installed; public float Payout; public sbyte Crank; }

    /// <summary>The whole harbour as the host simulates it (HarbourSim). Also the save file's content.</summary>
    [System.Serializable]
    public struct WorldWire
    {
        public double SimTime;            // harbour clock, seconds since the harbour began (saved)
        public float Sea;                 // mean sea level, world Y (wave-free: gameplay reads this)
        public double Litres;             // removed so far
        public int Money, Earned, Dogs, Jobs;
        public float FloatY;              // the starter float's deck height
        public int Flags;                 // HarbourFlags
        public byte Phase;                // 0 working, 1 finale playing, 2 after the finale
        public float PhaseT;
        public short Contract;            // active contract index, -1 none
        public float Work;                // work done on it
        public float RushLeft;            // seconds, rush contracts only
        public int SampleSeed;            // the last completed job's samples (terminal gallery)
        public short LastDone;            // the last completed contract (gallery theme), -1 none
        public short[] Board;             // contract offers on the terminal
        public bool Primed;
        public float PrimeHold;           // 0..1 progress of the hold on the primer lever
        public float Flow;                // 0..1 pump flow factor (smoothed, after air)
        public byte Air;                  // 0 fine, 1 entraining air (splutter), 2 prime lost
        public float Cooling;             // cooling units available now
        public float Heat;                // heat units made now
        public RackWire[] Racks;
        public ReelWire[] Reels;
        public ItemWire[] Items;
        public float CraneSlew, CraneLuff, CraneHoist;
        public sbyte CraneOperator, CraneHooked;
        public PlayerWire[] Players;
        public float FinaleTime;          // harbour clock when THE BIG ONE paid
        public string Banner;             // the terminal's alert line ("" none)
        public sbyte Operator;            // the player clocked in on the active order by badge scan (-1 none)
        public string OperatorName;       // their name as the host printed it ("" none; old saves have none)
        public HardwareWire[] Hardware;
        public bool WorkstationLinked;
        public int PublicRequests, Subscribers, PublicEarned;
        public float DeliveryWait, DeliveryFlight;
        public StartupWire Startup;
        public JetSkiWire JetSki;
        public RaidWire Raid;
        public float PublicRequestTime;
    }

    /// <summary>Host -> all (15 Hz). Time = host clock (NetClock) for interpolation.</summary>
    public struct MWorld : NetworkMessage { public double Time; public WorldWire W; }

    public enum Verb : byte
    {
        Grab, Drop, Throw, Latch, Hold, Accept, Buy, Overclock, CraneEnter, CraneInput, CraneLatch, CraneLeave, Ping, Winch, Dev,
        Badge,   // a badge scan at the contract terminal (the host checks reach, the presenting flag, the order)
        HardwareGrab, HardwarePlace, HardwareSelect, HardwareLink, OpenLaptop, AcceptSubscriber, SubmitPrompt, CollectDrift, ExpandDeck, Depart,
        JetSkiBoard, JetSkiDrive, JetSkiLeave, JetSkiRecall, RaidUseTool, RaidLoot, RaidRepairStart, RaidRepairTap, RaidRepairCancel,
        StoreSalvage, TakeSalvage, UpgradePc
    }

    /// <summary>Guest (or host) -> host: something I did. Hold-type verbs repeat at 10 Hz while held.</summary>
    public struct MAct : NetworkMessage { public Verb Verb; public short A; public short B; public float F; public Vector3 V; public Vector3 W; public string Text; }

    public enum EventKind : byte
    {
        Toast, Payout, Purchase, Refused, PrimeCaught, PrimeLost, Splutter, Clank, Splash, Yank, Couple, JobDone, RushFailed, Ping, Trip, Reveal, Finale,
        ClockIn,   // a badge scan made someone the order's operator (A = 1 new, 0 already)
        DeliveryImpact, PublicPrompt, SubscriberFailed, RaidShot, RaidRescue
    }

    /// <summary>Host -> all (or one): cosmetic one-shots. Nothing persistent travels here.</summary>
    public struct MEvent : NetworkMessage { public EventKind Kind; public sbyte Player; public int A; public Vector3 Pos, End; public string Text; }
}
