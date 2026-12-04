using System.Collections.Generic;
using System.IO;
using System.Linq;
using SLA.Audio;
using SLA.Net;
using SLA.Sim;
using SLA.UI;
using SLA.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SLA.Game
{
    /// <summary>
    /// The game (Docs/TECHNICAL_DESIGN.md "Boot and modes", "Network", "Simulation"): builds the harbour, runs the title,
    /// and one session. Solo and host run <see cref="HarbourSim"/> at 30 Hz and broadcast it at 15 Hz; a guest
    /// interpolates the snapshots 110 ms in the past. <see cref="W"/> is what this machine shows now, the same struct
    /// either way, and everything visible reads it.
    /// </summary>
    public sealed class SlaGame : MonoBehaviour
    {
        public static SlaGame I { get; private set; }
        public Layout L; public Tuning T; public Harbour H; public Views V; public Hud Hud; public Player Player; public PumpVoice Pump;
        public DataCenterViews DataViews;
        public HarbourSim Sim;
        public WorldWire W;
        public sbyte Me;
        public bool Playing;
        public string Status;
        public bool TerminalOpen, LaptopOpen, BarrelOpen, Paused, FinaleCamera, PostTuning;
        public float FinaleT;
        float _arrivalUntil;
        public float ArrivalFade => Mathf.Clamp01((_arrivalUntil - Time.unscaledTime) * 2f);
        public bool RepairOpen => Raid.Repairing(W, Me);
        public bool UiOpen => TerminalOpen || LaptopOpen || BarrelOpen || RepairOpen || Paused || PostTuning || ArrivalFade > .4f || (Hud && Hud.ResultShowing);
        RaidView _raidView;
        public bool IsHostSide => Sim != null;
        public Pose JetSkiPose => JetSkiView.HullPose(W, T, L, IsHostSide ? _acc : 0f);
        public float Speed = 1;

        const float StepDt = 1f / 30f;
        float _acc;
        double _nextBroadcast, _nextSave, _joinStarted;
        static string _lastEnd;
        static bool _autoStarted;
        bool _joining;   // not "_joinStarted > 0": a -slaJoin from Start runs at unscaled time 0 (first-failure duo run, 2026-12-02)
        readonly SnapshotBuffer<WorldWire> _buf = new(LerpWorld, (s, _) => s);
        bool _haveWorld;
        Vector3 _finaleFrom; Quaternion _finaleRotFrom;

        void Start()
        {
            I = this;
            L = Layout.I; T = Tuning.I;
            Session.Ensure();   // before the Hud: its Awake reads the saved name (the first title showed "Operator")
            // the founder: my outfit from the profile, the host's rules for others', identity (Steam / session / fixture), voice
            Session.LocalLook = Wardrobe.Load();
            Session.Sanitise = Wardrobe.Sanitise;
            Identity.Hook(this);
            VoiceChat.Ensure();
            Look.Build(T.startSeaLevel);
            H = HarbourBuilder.Build(L);
            V = new GameObject("Views").AddComponent<Views>();
            V.Build();
            DataViews = new GameObject("Data centre").AddComponent<DataCenterViews>();
            DataViews.Build(this);
            new GameObject("Jet ski").AddComponent<JetSkiView>().Build(this);
            _raidView = new GameObject("Raids").AddComponent<RaidView>();
            _raidView.Build(this);
            Hud = gameObject.AddComponent<Hud>();
            Pump = PumpVoice.Attach(H.Pump);
            Ambience.Attach(gameObject);
            LabUi.Click = () => Synth.Play("click", null, 0.5f);
            Speed = Args.Float("-slaSpeed", 1f);
            Session.OnAct = OnAct;
            Session.OnPeer = (p, joined) => { if (Sim != null && !joined) Sim.PlayerLeft(p.Id); };
            Session.OnWorld = (t, w) => { _buf.Add(t, w); _haveWorld = true; };
            Session.OnEvent = OnEvent;
            Session.OnEnded = reason => { Status = reason; if (Playing || _joining) BackToTitle(reason); };
            Session.SnapshotForJoin = () => Sim != null ? Sim.W : default;
            VoiceChat.MouthOf = id => V ? V.MouthOf(id) : null;
            SLA.Water.Ocean.Clock = () => NetClock.HostNow;
            W = InitialView();
            TitleCamera();

            // command-line starts happen once per process: the title scene reloads when a session ends, and a guest whose
            // host had quit used to rejoin, fail, reload and rejoin until it held 4.7 GB (coop run 2026-12-02)
            if (_autoStarted)
            {
                // a test that left to the title on purpose carries on in a new driver (its results are static)
                if (Dev.TestDriver.Resumes) gameObject.AddComponent<Dev.TestDriver>();
                return;
            }
            _autoStarted = true;
            string join = Args.Get("-slaJoin");
            if (Args.Has("-slaHost")) StartHost(Args.Has("-slaContinue"));
            else if (!string.IsNullOrEmpty(join)) Join(join);
            else if (Args.Has("-slaSolo") || Args.Has("-slaTour")) StartSolo(Args.Has("-slaContinue"));
            else if (Args.Has("-slaContinue")) StartHost(true);
            if (Args.Has("-slaTest") || Args.Has("-slaTour")) gameObject.AddComponent<Dev.TestDriver>();
        }

        /// <summary>A sim's state for the title backdrop (nothing running).</summary>
        WorldWire InitialView()
        {
            var harbour = new HarbourSim(T, L);
            harbour.StartBusiness();
            return harbour.W;
        }

        Camera _titleCam;
        void TitleCamera()
        {
            _titleCam = new GameObject("Title camera").AddComponent<Camera>();
            _titleCam.tag = "MainCamera"; _titleCam.fieldOfView = 55; _titleCam.farClipPlane = 3000;
            Look.I.ConfigureCamera(_titleCam);
            _titleCam.transform.SetPositionAndRotation(new Vector3(-9f, 4.2f, -16f), Quaternion.Euler(14f, 28f, 0));
        }

        // ================================================================ sessions

        public void StartSolo(bool load) { if (Begin(load)) Debug.Log("[SLA] solo harbour"); }

        public void StartHost(bool load)
        {
            Session.I.Host();
            Begin(load);
            Debug.Log($"[SLA] hosting on port {Session.I.Port}");
        }

        bool Begin(bool load)
        {
            SaveName(); Status = null;
            Sim = new HarbourSim(T, L)
            {
                Cast = WorldCast, NameOf = NameOf,
                PublicPrompts = ReadLines("public_prompts.txt", 200),
                SubscriberNames = ReadLines("subscriber_names.txt", 40).Distinct(System.StringComparer.OrdinalIgnoreCase).ToArray(),
                SubscriberPrompts = ReadLines("subscriber_prompts.txt", 110),
                HardwareBlocked = DataViews.PlacementBlocked, HardwareOccluded = DataViews.PlacementOccluded, BedAt = H.Ground,
            };
            if (load && SaveGame.Load(out var w)) { Sim.W = w; Sim.AfterLoad(); Hud?.Toast("HARBOUR LOADED"); }
            else if (!Args.Has("-slaTour") && (!Args.Has("-slaTest") || Args.Get("-slaTest") == "startup")) Sim.StartBusiness();
            Me = Session.Online ? Session.Self : (sbyte)0;
            if (Me < 0) Me = 0;
            W = Sim.W;
            _nextSave = Time.unscaledTimeAsDouble + 30;
            EnterWorld();
            return true;
        }

        static string[] ReadLines(string file, int maxLength)
        {
            var prompts = new List<string>();
            try
            {
                foreach (string line in File.ReadLines(Path.Combine(Application.streamingAssetsPath, file)))
                {
                    string clean = line.Trim();
                    if (clean.Length == 0) continue;
                    if (clean.Length > maxLength) clean = clean.Substring(0, maxLength - 1) + "…";
                    prompts.Add(clean);
                }
            }
            catch (IOException e) { Debug.LogWarning("[SLA] Could not read " + file + ": " + e.Message); }
            catch (System.UnauthorizedAccessException e) { Debug.LogWarning("[SLA] Could not read " + file + ": " + e.Message); }
            return prompts.ToArray();
        }

        public void Join(string address)
        {
            SaveName();
            if (!Args.Automated) PlayerPrefs.SetString("sla.ip", address);
            Status = $"CONNECTING TO {address}:{Session.I.Port}…";
            _joining = true; _joinStarted = Time.unscaledTimeAsDouble;
            _buf.Clear(); _haveWorld = false;
            Session.I.Join(address);
        }

        void SaveName()
        {
            if (Args.Automated || Args.Has("-slaName")) return;   // bots name themselves and never write the owner's prefs (a guest bot came up as "Operator", 2026-12-02)
            if (Hud && !string.IsNullOrWhiteSpace(Hud.NameField)) { Session.LocalName = Session.Clean(Hud.NameField); PlayerPrefs.SetString("sla.name", Session.LocalName); }
        }

        void EnterWorld()
        {
            Playing = true; Status = null;
            if (_titleCam) Destroy(_titleCam.gameObject);
            H.SetAtSea(Startup.AtSea(W));
            gameObject.AddComponent<MarineLife>();
            H.Float.position = new Vector3(0, W.FloatY, 0);
            Player = Player.Spawn(SpawnPoint(), 0f);
            Player.Pitch = 6f;
        }

        public Vector3 SpawnPoint()
        {
            var p = L.OnFloat(L.Spawn, W.Racks != null ? W.FloatY : L.DeckStart);
            return p + new Vector3((Me % 4) * 0.8f, 0.15f, (Me / 4) * 0.8f);
        }

        public void Leave()
        {
            if (Sim != null) SaveGame.Save(Sim.W);
            Session.I.Leave();
            SceneManager.LoadScene(0);
        }

        void BackToTitle(string reason)
        {
            Session.LastEndReason = null;
            Session.I.Leave();
            _lastEnd = reason;   // survives the scene reload; never written to the shared prefs (another process read it, 2026-12-02)
            SceneManager.LoadScene(0);
        }

        public void Quit()
        {
            if (Sim != null) SaveGame.Save(Sim.W);
            Session.I.Leave();
            Application.Quit();
        }

        void OnApplicationQuit() { if (Sim != null && !Args.Automated) SaveGame.Save(Sim.W); }

        // ================================================================ frame

        void Update()
        {
            if (!Playing)
            {
                if (_joining && Session.Self >= 0 && _haveWorld)
                {
                    Me = Session.Self; _joining = false;
                    _buf.Sample(NetClock.RenderTime, out W);
                    EnterWorld();
                }
                else if (_joining && Time.unscaledTimeAsDouble - _joinStarted > 12 && Session.Self < 0)
                {
                    _joining = false; Status = Session.LastEndReason ?? "COULDN'T REACH THAT HARBOUR. IS THE HOST RUNNING AND THE PORT OPEN?";
                    Session.I.Leave();
                }
                if (_titleCam) _titleCam.transform.rotation = Quaternion.Euler(14f, 28f + Mathf.Sin(Time.time * 0.05f) * 6f, 0);
                if (Look.I) Look.I.SeaLevel = W.Sea;
                if (!Playing && string.IsNullOrEmpty(Status) && !string.IsNullOrEmpty(_lastEnd)) { Status = _lastEnd; _lastEnd = null; }
                return;
            }

            if (Sim != null) HostStep();
            else if (_buf.Count > 0 && _buf.Sample(NetClock.RenderTime, out var s)) W = s;
            if (Startup.AtSea(W) && !H.AtSea) ArriveAtSea();
            PoseRaft();

            if (!Args.Automated && RepairOpen)
            {
                if (W.Raid.Repair == RaidRepair.Computer && Input.GetKeyDown(KeyCode.E)) TapRaidRepair();
                if (W.Raid.Repair == RaidRepair.Rack)
                    for (short port = 1; port <= 3; port++)
                        if (Input.GetKeyDown(KeyCode.Alpha0 + port)) TapRaidRepair(port);
            }
            if (!Args.Automated && !FinaleCamera && !TerminalOpen && !LaptopOpen && !RepairOpen && !Hud.ResultShowing && Input.GetKeyDown(KeyCode.F8))
                TogglePostTuning();
            if (!Args.Automated && Input.GetKeyDown(KeyCode.Escape))
            {
                if (RepairOpen) Act(new MAct { Verb = Verb.RaidRepairCancel });
                else if (PostTuning) TogglePostTuning();
                else if (LaptopOpen || BarrelOpen) LaptopOpen = BarrelOpen = false;
                else if (TerminalOpen) CloseTerminal();
                else if (Hud.ResultShowing) Hud.DismissResult();
                else Paused = !Paused;
            }
            Cursor.lockState = !UiOpen && !FinaleCamera && Application.isFocused && !Args.Automated ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = Cursor.lockState != CursorLockMode.Locked;
            if (Pump) Pump.Set(W.Primed, W.Flow, W.Air, (W.Flags & (int)HarbourFlags.EverPrimed) != 0);
            UpdateFinale();
        }

        void PoseRaft()
        {
            var ocean = Look.I.Ocean;
            Look.I.SeaLevel = W.Sea;
            var raft = H.Float;
            var center = new Vector3(0, W.FloatY, 0);
            var rotation = Quaternion.identity;
            if (H.AtSea)
            {
                float x = L.FloatHalfX * .78f, z = L.FloatHalfZ * .78f;
                float t = ocean.Time;
                float aftPort = ocean.HeightAt(-x, -z, t), aftStarboard = ocean.HeightAt(x, -z, t);
                float bowPort = ocean.HeightAt(-x, z, t), bowStarboard = ocean.HeightAt(x, z, t);
                center.y += (aftPort + aftStarboard + bowPort + bowStarboard) * .25f - W.Sea;
                float dx = (aftStarboard + bowStarboard - aftPort - bowPort) / (4 * x);
                float dz = (bowPort + bowStarboard - aftPort - aftStarboard) / (4 * z);
                rotation = Quaternion.FromToRotation(Vector3.up, new Vector3(-dx, 1, -dz).normalized);
            }
            else if (W.FloatY > L.DeckGrounded)
            {
                // The four piling collars allow a little vertical travel until the float settles onto its stops.
                float heave = (ocean.HeightAt(0, L.FloatHalfZ * .6f) + ocean.HeightAt(0, -L.FloatHalfZ * .6f)) * .5f - W.Sea;
                center.y += Mathf.Clamp(heave, -.12f, .12f) * Mathf.InverseLerp(L.DeckGrounded, L.DeckStart, W.FloatY) * .55f;
            }
            bool carry = Player && Player.SupportedByRaft;
            Vector3 feet = carry ? raft.InverseTransformPoint(Player.transform.position) : default;
            raft.SetPositionAndRotation(center, rotation);
            if (carry) Player.transform.position = raft.TransformPoint(feet);
            if (H.AtSea || W.FloatY > L.DeckGrounded) Physics.SyncTransforms();
            var mat = ocean.SurfaceMaterial;
            if (!mat) return;
            mat.SetMatrix("_SLAHullToLocal", raft.worldToLocalMatrix);
            var hull = new Vector4(L.FloatHalfX - .01f, L.FloatHalfZ - .01f, L.FloatThickness, 1);
            var wings = new Vector4(L.FloatHalfX + (Startup.HasWing(W, 0) ? L.ExpansionWidth - .02f : 0),
                L.FloatHalfX + (Startup.HasWing(W, 1) ? L.ExpansionWidth - .02f : 0), L.ExpansionHalfLength - .01f, 0);
            mat.SetVector("_SLAHull", hull);
            mat.SetVector("_SLAWings", wings);
            Shader.SetGlobalMatrix("_SLABridgeToLocal", raft.worldToLocalMatrix);
            Shader.SetGlobalVector("_SLABridgeHull", hull);
            Shader.SetGlobalVector("_SLABridgeWings", wings);
        }

        void ArriveAtSea()
        {
            float rise = W.FloatY - H.Float.position.y;
            H.SetAtSea(true);
            H.Float.position = new Vector3(0, W.FloatY, 0);
            TerminalOpen = LaptopOpen = Paused = PostTuning = false;
            Look.I.SetPreview(true, Player.Cam);
            var feet = Player.transform.position;
            bool onDeck = (Player.Flags & (PFlags.Swimming | PFlags.Climbing | PFlags.Winching | PFlags.Crane)) == 0 &&
                (L.OnFloatRect(feet) || OnExtension(feet));
            if (!onDeck)
            {
                var landing = new Vector2((Me % 2 - .5f) * .70f, L.DockLadder.y - 1.24f + Me / 2 * .68f);
                feet = L.OnFloat(landing, W.FloatY + .15f);
            }
            else feet.y += rise;
            float pitch = Player.Pitch;
            Player.Teleport(feet, Player.Yaw);
            Player.Pitch = pitch;
            Session.SendOwn(Player.Wire);
            _arrivalUntil = Time.unscaledTime + 1.15f;
            if (Sim != null && !Args.Automated) SaveGame.Save(Sim.W);

            bool OnExtension(Vector3 point)
            {
                int side = point.x < 0 ? 0 : 1;
                return Startup.HasWing(W, side) && Mathf.Abs(point.x) <= L.FloatHalfX + L.ExpansionWidth &&
                    Mathf.Abs(point.z) <= L.ExpansionHalfLength;
            }
        }

        public void TogglePostTuning()
        {
            PostTuning = !PostTuning;
            Paused = false;
            if (!PostTuning) Look.I.SetPreview(true, Player.Cam);
        }

        void HostStep()
        {
            Sim.Real = Time.unscaledTimeAsDouble;
            // everyone's avatar into the sim (mine live; guests' latest MOwn)
            Sim.Players.Clear();
            if (Player) { var me = Player.Wire; me.Id = Me; Sim.Players[Me] = me; }
            if (Session.Online)
                foreach (var p in Session.Peers.Values)
                    if (p.Id != Me && p.Here && p.HasState) { var w = p.Latest; w.Id = p.Id; Sim.Players[p.Id] = w; }
            foreach (var kv in Sim.Players)
                if ((kv.Value.Flags & PFlags.Grounded) != 0 && (kv.Value.Flags & (PFlags.Swimming | PFlags.Climbing)) == 0) Sim.LastValid[kv.Key] = kv.Value.Pos;
            _acc = Mathf.Min(_acc + Time.unscaledDeltaTime, 0.25f);
            while (_acc >= StepDt)
            {
                _acc -= StepDt;
                Sim.Step(StepDt * Speed, StepDt);
                foreach (var (e, only) in Sim.Events) Session.Event(e, only);
                Sim.Events.Clear();
            }
            W = Sim.W;
            if (Session.IsHost && Time.unscaledTimeAsDouble >= _nextBroadcast) { _nextBroadcast = Time.unscaledTimeAsDouble + 1.0 / 15; Session.Broadcast(Sim.W); }
            if (Time.unscaledTimeAsDouble >= _nextSave && !Args.Automated) { _nextSave = Time.unscaledTimeAsDouble + 30; SaveGame.Save(Sim.W); }
        }

        /// <summary>World collision for free items (host): solid world colliders only (no players, no item or use triggers).</summary>
        static (bool, Vector3, Vector3) WorldCast(Vector3 a, Vector3 b)
        {
            var d = b - a; float len = d.magnitude;
            if (len < 1e-5f) return (false, b, Vector3.up);
            return Physics.Raycast(a, d / len, out var hit, len, ~(1 << 2), QueryTriggerInteraction.Ignore) ? (true, hit.point, hit.normal) : (false, b, Vector3.up);
        }

        static WorldWire LerpWorld(WorldWire a, WorldWire b, float t)
        {
            if (Startup.AtSea(a) != Startup.AtSea(b)) return b;
            var w = b;
            w.Sea = Mathf.Lerp(a.Sea, b.Sea, t); w.FloatY = Mathf.Lerp(a.FloatY, b.FloatY, t);
            w.CraneSlew = Mathf.LerpAngle(a.CraneSlew, b.CraneSlew, t); w.CraneLuff = Mathf.Lerp(a.CraneLuff, b.CraneLuff, t); w.CraneHoist = Mathf.Lerp(a.CraneHoist, b.CraneHoist, t);
            w.Work = Mathf.Lerp(a.Work, b.Work, t); w.Flow = Mathf.Lerp(a.Flow, b.Flow, t); w.PrimeHold = Mathf.Lerp(a.PrimeHold, b.PrimeHold, t);
            if (a.Items != null && b.Items != null && a.Items.Length == b.Items.Length)
            {
                w.Items = (ItemWire[])b.Items.Clone();
                for (int i = 0; i < w.Items.Length; i++)
                    if (a.Items[i].State == b.Items[i].State) { w.Items[i].Pos = Vector3.Lerp(a.Items[i].Pos, b.Items[i].Pos, t); w.Items[i].Rot = Quaternion.Slerp(a.Items[i].Rot, b.Items[i].Rot, t); }
            }
            if (a.Players != null && b.Players != null)
            {
                w.Players = (PlayerWire[])b.Players.Clone();
                for (int i = 0; i < w.Players.Length; i++)
                    foreach (var pa in a.Players)
                        if (pa.Id == w.Players[i].Id)
                        {
                            w.Players[i].Pos = Vector3.Lerp(pa.Pos, b.Players[i].Pos, t);
                            w.Players[i].Yaw = Mathf.LerpAngle(pa.Yaw, b.Players[i].Yaw, t);
                            w.Players[i].Pitch = Mathf.Lerp(pa.Pitch, b.Players[i].Pitch, t);
                        }
            }
            if (a.Racks != null && b.Racks != null && a.Racks.Length == b.Racks.Length)
            {
                w.Racks = (RackWire[])b.Racks.Clone();
                for (int i = 0; i < w.Racks.Length; i++) { w.Racks[i].Temp = Mathf.Lerp(a.Racks[i].Temp, b.Racks[i].Temp, t); w.Racks[i].Fan = Mathf.Lerp(a.Racks[i].Fan, b.Racks[i].Fan, t); }
            }
            if (a.Reels != null && b.Reels != null && a.Reels.Length == b.Reels.Length)
            {
                w.Reels = (ReelWire[])b.Reels.Clone();
                for (int i = 0; i < w.Reels.Length; i++) w.Reels[i].Payout = Mathf.Lerp(a.Reels[i].Payout, b.Reels[i].Payout, t);
            }
            if (a.DeliveryFlight > 0 && b.DeliveryFlight >= a.DeliveryFlight)
                w.DeliveryFlight = Mathf.Lerp(a.DeliveryFlight, b.DeliveryFlight, t);
            if (a.JetSki.State == b.JetSki.State)
            {
                w.JetSki.Position = Vector2.Lerp(a.JetSki.Position, b.JetSki.Position, t);
                w.JetSki.Velocity = Vector2.Lerp(a.JetSki.Velocity, b.JetSki.Velocity, t);
                w.JetSki.Yaw = Mathf.LerpAngle(a.JetSki.Yaw, b.JetSki.Yaw, t);
                w.JetSki.YawRate = Mathf.Lerp(a.JetSki.YawRate, b.JetSki.YawRate, t);
                w.JetSki.Steering = Mathf.Lerp(a.JetSki.Steering, b.JetSki.Steering, t);
                w.JetSki.DeliveryTime = Mathf.Lerp(a.JetSki.DeliveryTime, b.JetSki.DeliveryTime, t);
            }
            if (a.Raid.Phase == b.Raid.Phase && a.Raid.Phase != RaidPhase.Quiet)
            {
                w.Raid.Boat = Vector2.Lerp(a.Raid.Boat, b.Raid.Boat, t);
                w.Raid.Yaw = Mathf.LerpAngle(a.Raid.Yaw, b.Raid.Yaw, t);
                w.Raid.Seconds = Mathf.Lerp(a.Raid.Seconds, b.Raid.Seconds, t);
            }
            if (a.Raid.Repair == b.Raid.Repair && a.Raid.Repairer == b.Raid.Repairer &&
                b.Raid.RepairClock >= a.Raid.RepairClock)
                w.Raid.RepairClock = Mathf.Lerp(a.Raid.RepairClock, b.Raid.RepairClock, t);
            if (a.Startup.Drift != null && b.Startup.Drift != null && a.Startup.Drift.Length == b.Startup.Drift.Length)
            {
                w.Startup.Drift = (DriftWire[])b.Startup.Drift.Clone();
                for (int i = 0; i < w.Startup.Drift.Length; i++)
                    if (a.Startup.Drift[i].Id == b.Startup.Drift[i].Id && a.Startup.Drift[i].Kind == b.Startup.Drift[i].Kind)
                        w.Startup.Drift[i].Position = Vector2.Lerp(a.Startup.Drift[i].Position, b.Startup.Drift[i].Position, t);
            }
            return w;
        }

        // ================================================================ actions and events

        void OnAct(sbyte id, MAct a)
        {
            if (Sim == null) return;
            if (a.Verb == Verb.Dev && !Args.Automated) return;   // test shortcuts only in automated runs
            Sim.Real = Time.unscaledTimeAsDouble;
            if (id == Me && Player) Sim.Players[id] = Player.Wire;
            else if (Session.Peers.TryGetValue(id, out var peer) && peer.HasState) Sim.Players[id] = peer.Latest;
            if (a.Verb == Verb.HardwarePlace) Physics.SyncTransforms();
            Sim.Apply(id, a);
            foreach (var (e, only) in Sim.Events) Session.Event(e, only);
            Sim.Events.Clear();
        }

        public void Act(MAct a) => Session.Act(a);

        public System.Action<MEvent> EventSeen;   // tests listen here

        void OnEvent(MEvent e)
        {
            EventSeen?.Invoke(e);
            var mine = e.Player == Me;
            switch (e.Kind)
            {
                case EventKind.Toast: Hud.Toast(e.Text); break;
                case EventKind.Payout: Hud.Money(e.A, string.IsNullOrEmpty(e.Text) ? "JOB PAID" : "LAPTOP PROMPT PAID"); Synth.Play("chime", null, 0.7f); break;
                case EventKind.Purchase: Hud.Money(e.A, "PURCHASE"); Hud.Toast(e.Text, LabUi.Gold); Synth.Play("chime", null, 0.4f, 0.8f); break;
                case EventKind.Refused: Hud.Toast(e.Text, LabUi.Red); Synth.Play("fail", null, 0.4f); break;
                case EventKind.PrimeCaught: Hud.Toast("PRIMED: THE PUMP CAUGHT", LabUi.Green); Synth.Play("cough", e.Pos, 1f); break;
                case EventKind.PrimeLost: Hud.Toast("PRIME LOST: THE PUMP IS SUCKING NOTHING", LabUi.Red); Synth.Play("whine", e.Pos, 1f); break;
                case EventKind.Splutter: Hud.Toast(e.Text, LabUi.Amber); break;
                case EventKind.Clank: Synth.Play(e.A == 1 ? "clank2" : "clank", e.Pos, 1f); if (!string.IsNullOrEmpty(e.Text)) Hud.Toast(e.Text, LabUi.Gold); break;
                case EventKind.Splash: Synth.Play("splash", e.Pos, 1f); break;
                case EventKind.Yank: Synth.Play("yank", e.Pos, 1f); if (mine) Hud.Toast(e.Text, LabUi.Red); break;
                case EventKind.Couple: Synth.Play("clank", e.Pos, 1f); Hud.Toast(e.Text, LabUi.Green); break;
                case EventKind.JobDone: Hud.Toast("DELIVERED: " + e.Text + ". SAMPLES ON THE TERMINAL.", LabUi.Green); break;
                case EventKind.RushFailed: Hud.Toast(e.Text, LabUi.Red); Synth.Play("fail", null, 0.6f); break;
                case EventKind.Ping: V.Ping(e.Player, e.Pos); Synth.Play("blip", e.Pos, 0.8f); break;
                case EventKind.Trip: Hud.Toast($"RACK {e.A + 1} TRIPPED: TOO HOT", LabUi.Red); Synth.Play("buzz", e.Pos, 1f); break;
                case EventKind.Reveal: Hud.Toast(e.Text, LabUi.Gold); break;
                case EventKind.Finale: StartFinale(); break;
                case EventKind.ClockIn:
                    if (e.A == 1) { Hud.Toast((mine ? "YOU ARE" : e.Text + " IS") + " THE OPERATOR ON THIS ORDER", LabUi.Green); Synth.Play("chime", e.Pos, 0.6f, 1.3f); }
                    else if (mine) Hud.Toast("ALREADY CLOCKED IN ON THIS ORDER", LabUi.Gold);
                    break;
                case EventKind.DeliveryImpact: DataViews.Impact(e.Pos); Hud.Toast(e.Text, LabUi.Gold); Synth.Play("clank2", e.Pos, .65f); break;
                case EventKind.PublicPrompt: Hud.PublicPrompt(e.Text); break;
                case EventKind.SubscriberFailed: Hud.SubscriberFailed(e.Text, e.A); Synth.Play("fail", null, 0.3f); break;
                case EventKind.RaidShot:
                    _raidView.Shot(e);
                    if (mine) Hud.RaidHit();
                    break;
                case EventKind.RaidRescue:
                    if (mine && Player)
                    {
                        TerminalOpen = LaptopOpen = Paused = PostTuning = false;
                        Player.RaidRecovery = true;
                        Hud.Toast(e.Text, LabUi.Red);
                    }
                    break;
            }
        }

        public void Toast(string t) => Hud?.Toast(t);

        // ---- UI verbs (the terminal and the test bots use the same ones) ----
        public void OpenTerminal()
        {
            if (W.Startup.Enabled && (!Startup.AtSea(W) || Hud.Tab is 0 or 2)) Hud.Tab = 1;
            TerminalOpen = true;
            Synth.Play("click", null, 0.5f);
        }
        public void CloseTerminal() { TerminalOpen = false; }

        public void StartGame()
        {
            Session.SendOwn(Player.Wire);
            Act(new MAct { Verb = Verb.Depart });
        }

        public void OpenLaptop()
        {
            Session.SendOwn(Player.Wire);
            Act(new MAct { Verb = Verb.OpenLaptop });
            LaptopOpen = true;
        }
        public void Accept(int contract) => Act(new MAct { Verb = Verb.Accept, A = (short)contract });
        public void Buy(int shopItem)
        {
            if (shopItem < 0 || shopItem >= T.shop.Length) return;
            int slot = DataCenter.OrderSlot(W, DataCenter.ShopSlot(T.shop[shopItem].id));
            Act(new MAct { Verb = Verb.Buy, A = (short)shopItem, B = (short)(slot + 1) });
        }

        public void RecallJetSki()
        {
            Session.SendOwn(Player.Wire);
            Act(new MAct { Verb = Verb.JetSkiRecall });
        }

        public void TapRaidRepair(short port = 0) =>
            Act(new MAct { Verb = Verb.RaidRepairTap, A = W.Raid.RepairStep, B = port, F = Raid.Marker(W.Raid.RepairClock, T) });

        public int HeldBy(sbyte id)
        {
            if (W.Items == null) return -1;
            for (int i = 0; i < W.Items.Length; i++) if (W.Items[i].State == ItemState.Held && W.Items[i].Holder == id) return i;
            return -1;
        }
        public Vector3 HeldPose(int slot) => HarbourSim.HandPoseFor(Player.Wire, slot, W.Sea, out _);
        public float HosePathTo(int reel, Vector3 p) => HarbourSim.HosePathFor(L, reel, p, W.FloatY, out _);
        public void DropHeld(Vector3 at)
        {
            if (HeldBy(Me) >= 0) Act(new MAct { Verb = Verb.Drop, V = at, W = Vector3.zero });
        }

        /// <summary>My outfit changed (the customise panel): into the profile, to the host, onto everyone's view of me.</summary>
        public void SetOutfit(Outfit o)
        {
            o = Wardrobe.Sanitise(o);
            Wardrobe.Save(o);
            Session.SetLocalLook(o);
        }

        public string NameOf(sbyte id)
        {
            // the badge's name (a verified Steam persona once it has arrived), else the session name
            if (Session.Peers.TryGetValue(id, out var p)) { var c = Identity.For(id); return (c.Kind != IdKind.Session ? c.Name : p.Name).ToUpperInvariant(); }
            return id == Me ? Session.LocalName.ToUpperInvariant() : "OPERATOR " + id;
        }
        public int ColourOf(sbyte id) => Session.Peers.TryGetValue(id, out var p) ? p.Colour : id;
        public string CrewNames()
        {
            if (!Session.Online) return Session.LocalName.ToUpperInvariant();
            var names = new List<string>();
            foreach (var p in Session.Peers.Values) names.Add(p.Name.ToUpperInvariant());
            return string.Join(", ", names);
        }

        // ================================================================ finale

        void StartFinale()
        {
            if (FinaleCamera || Player == null) return;
            FinaleCamera = true; FinaleT = 0; TerminalOpen = false;
            _finaleFrom = Player.Cam.transform.position; _finaleRotFrom = Player.Cam.transform.rotation;
            Synth.Play("chime", null, 0.9f, 0.75f);
        }

        void UpdateFinale()
        {
            if (!FinaleCamera || Player == null) return;
            FinaleT += Time.unscaledDeltaTime;
            // rise from the player and look back up at the 0.0 mark on the nearest piling (6 s), hold 3 s, then hand back
            var me = Player.transform.position;
            Vector2 best = L.Pilings[0]; float bd = 1e9f;
            foreach (var p in L.Pilings) { float d = Vector2.Distance(p, new Vector2(me.x, me.z)); if (d < bd) { bd = d; best = p; } }
            var mark = new Vector3(best.x, T.startSeaLevel, best.y);
            // out from the float's centre through the piling, so the grounded float never hides the line (it did when
            // "away" pointed back at the player on the deck: tour 2026-12-02), and clear of the bed it now stands on
            var away = new Vector3(best.x, 0, best.y); if (away.sqrMagnitude < 0.01f) away = new Vector3(1, 0, 1);
            var camTo = mark + away.normalized * 5.5f + Vector3.up * (W.Sea - T.startSeaLevel + 0.9f);
            if (Physics.Raycast(new Vector3(camTo.x, 40f, camTo.z), Vector3.down, out var bedHit, 80f, ~0, QueryTriggerInteraction.Ignore))
                camTo.y = Mathf.Max(camTo.y, bedHit.point.y + 1.4f);
            float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(FinaleT / 6f));
            var cam = Player.Cam.transform;
            cam.position = Vector3.Lerp(_finaleFrom, camTo, k);
            cam.rotation = Quaternion.Slerp(_finaleRotFrom, Quaternion.LookRotation(mark + Vector3.up * 0.6f - cam.position), k);
            if (FinaleT > 9.5f)
            {
                FinaleCamera = false;
                cam.localPosition = new Vector3(0, Player.Eye, 0);
                cam.localRotation = Quaternion.Euler(Player.Pitch, 0, 0);
            }
        }
    }

    /// <summary>The host's harbour on disk (Docs/TECHNICAL_DESIGN.md "Save and continue"): WorldWire as JSON.</summary>
    public static class SaveGame
    {
        public static string Path => Args.Get("-slaSave") ?? System.IO.Path.Combine(Application.persistentDataPath, "harbour.json");
        public static bool Exists => File.Exists(Path);

        public static void Save(in WorldWire w)
        {
            try
            {
                var copy = w; copy.Players = new PlayerWire[0];
                var tmp = Path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(copy));
                if (File.Exists(Path)) File.Replace(tmp, Path, null);
                else File.Move(tmp, Path);
            }
            catch (System.Exception e) { Debug.LogWarning("[SLA] save failed: " + e.Message); }
        }

        public static bool Load(out WorldWire w)
        {
            w = default;
            try
            {
                if (!Exists) return false;
                w = JsonUtility.FromJson<WorldWire>(File.ReadAllText(Path));
                return w.Racks != null && w.Items != null;
            }
            catch (System.Exception e) { Debug.LogWarning("[SLA] load failed: " + e.Message); return false; }
        }
    }
}
