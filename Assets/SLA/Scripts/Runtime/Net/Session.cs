using System;
using System.Collections;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace SLA.Net
{
    /// <summary>
    /// The co-op session: Mirror NetworkManager, message-only, Telepathy (LAN / direct IP, TCP port 7788).
    /// Pattern from Thalassophobia Scripts/Runtime/Net/Session.cs (rewritten small): the host owns the world, players own
    /// their avatar, a stable participant id keeps a rejoining player's slot, protocol strings refuse mismatched builds,
    /// a full crew refuses a fifth player, and every client handler is registered on the host too (Mirror drops a
    /// client that receives a message it has no handler for; Thalassophobia found that the hard way, 2026-10-31).
    /// The game (SLA.Game.SlaGame) hooks the static events; Session knows nothing about the harbour.
    /// </summary>
    public sealed class Session : NetworkManager
    {
        public const string Protocol = "sla-1";
        public const ushort DefaultPort = 7788;
        public const int MaxPlayers = 4;

        public static Session I { get; private set; }
        public static bool Online => I != null && (NetworkServer.active || NetworkClient.isConnected);
        public static bool IsHost => NetworkServer.active;
        public static bool IsGuest => !NetworkServer.active && NetworkClient.active;
        /// <summary>My player id (host = 0), -1 before the welcome.</summary>
        public static sbyte Self { get; private set; } = -1;
        public static string LocalName = "Operator";
        public static string LocalPid;

        public sealed class Peer
        {
            public sbyte Id; public string Name; public string Pid; public byte Colour; public int ConnId = -1; public bool Here;
            public PlayerWire Latest; public bool HasState; public double LastOwn;
        }
        /// <summary>Everyone known this session, by player id (host side: authoritative; guest side: from MRoster).</summary>
        public static readonly Dictionary<sbyte, Peer> Peers = new();
        static readonly Dictionary<int, sbyte> _byConn = new();

        // ---- hooks the game sets ----
        /// <summary>Host: a guest's action (validated by the game). Also called for the host's own actions.</summary>
        public static Action<sbyte, MAct> OnAct;
        /// <summary>Host: a peer joined (true) or left (false). Left: drop what they held at their last valid position.</summary>
        public static Action<Peer, bool> OnPeer;
        /// <summary>Guest: a world snapshot arrived (host time, state).</summary>
        public static Action<double, WorldWire> OnWorld;
        public static Action<MEvent> OnEvent;
        public static Action OnRoster;
        /// <summary>Guest: the session ended or was refused (reason for the title screen).</summary>
        public static Action<string> OnEnded;
        /// <summary>Host: a snapshot of the whole harbour for a joining guest is sent right after the welcome.</summary>
        public static Func<WorldWire> SnapshotForJoin;

        public static string LastEndReason;
        bool _leaving;

        public static Session Ensure()
        {
            if (I != null) return I;
            var root = new GameObject("Session");
            root.SetActive(false);
            var n = root.AddComponent<Session>();
            var t = root.AddComponent<TelepathyTransport>();
            t.port = (ushort)Args.Int("-slaPort", DefaultPort);
            n.transport = t;
            n.autoCreatePlayer = false;
            n.maxConnections = MaxPlayers + 1;     // one extra so a fifth player can be told why, not just dropped
            n.sendRate = 60;
            n.headlessStartMode = HeadlessStartOptions.DoNothing;
            n.dontDestroyOnLoad = true;
            n.runInBackground = true;
            LocalName = Clean(Args.Get("-slaName", PlayerPrefs.GetString("sla.name", Environment.UserName)));
            LocalPid = Args.Get("-slaPid", PlayerPrefs.GetString("sla.pid", ""));
            if (string.IsNullOrEmpty(LocalPid)) { LocalPid = Guid.NewGuid().ToString("N"); PlayerPrefs.SetString("sla.pid", LocalPid); }
            I = n;
            root.SetActive(true);
            DontDestroyOnLoad(root);
            return n;
        }

        public static string Clean(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "Operator";
            s = s.Trim();
            return s.Length > 16 ? s.Substring(0, 16) : s;
        }

        public ushort Port => ((TelepathyTransport)transport).port;

        public void Host()
        {
            NetClock.Reset();
            Peers.Clear(); _byConn.Clear();
            _leaving = false;
            StartHost();
            Self = 0;
            Peers[0] = new Peer { Id = 0, Name = LocalName, Pid = LocalPid, Colour = 0, Here = true, ConnId = 0 };
            Debug.Log($"[SLA] session: hosting on port {Port} as {LocalName}");
        }

        public void Join(string address)
        {
            NetClock.Reset();
            Peers.Clear(); _byConn.Clear();
            _leaving = false;
            Self = -1;
            networkAddress = string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim();
            StartClient();
            Debug.Log($"[SLA] session: joining {networkAddress}:{Port} as {LocalName}");
        }

        public void Leave()
        {
            _leaving = true;
            if (NetworkServer.active) StopHost(); else if (NetworkClient.active) StopClient();
            Peers.Clear(); _byConn.Clear();
            Self = -1;
        }

        // ================================================================ host

        public override void OnStartServer()
        {
            NetworkServer.RegisterHandler<MHello>(OnHello, false);
            NetworkServer.RegisterHandler<MOwn>((c, m) =>
            {
                if (!_byConn.TryGetValue(c.connectionId, out var id) || !Peers.TryGetValue(id, out var p)) return;
                m.P.Id = id; p.Latest = m.P; p.HasState = true; p.LastOwn = NetClock.Local;
            }, false);
            NetworkServer.RegisterHandler<MAct>((c, m) => { if (_byConn.TryGetValue(c.connectionId, out var id)) OnAct?.Invoke(id, m); }, false);
        }

        void OnHello(NetworkConnectionToClient c, MHello m)
        {
            if (c.connectionId == NetworkConnection.LocalConnectionId) return;
            string refuse = null;
            if (m.Protocol != Protocol) refuse = $"That harbour runs a different version ({m.Protocol} here, {Protocol} there).";
            sbyte id = -1;
            if (refuse == null)
            {
                // a rejoining participant gets their old slot back
                foreach (var p in Peers.Values) if (p.Pid == m.Pid && !p.Here) id = p.Id;
                if (id < 0)
                {
                    int here = 0; foreach (var p in Peers.Values) if (p.Here) here++;
                    if (here >= MaxPlayers) refuse = $"That crew is full ({MaxPlayers} operators).";
                    else for (sbyte i = 1; i < 16; i++) if (!Peers.ContainsKey(i)) { id = i; break; }
                }
            }
            if (refuse != null)
            {
                c.Send(new MWelcome { You = -1, Refused = true, Reason = refuse, Time = NetClock.Local });
                StartCoroutine(DropLater(c));
                Debug.Log("[SLA] session: refused a guest: " + refuse);
                return;
            }
            if (!Peers.TryGetValue(id, out var peer)) Peers[id] = peer = new Peer { Id = id, Pid = m.Pid, Colour = (byte)(id % 4) };
            peer.Name = Clean(m.Name); peer.ConnId = c.connectionId; peer.Here = true; peer.HasState = false;
            _byConn[c.connectionId] = id;
            c.Send(new MWelcome { You = id, Time = NetClock.Local });
            if (SnapshotForJoin != null) c.Send(new MWorld { Time = NetClock.Local, W = SnapshotForJoin() });
            SendRoster();
            OnPeer?.Invoke(peer, true);
            Debug.Log($"[SLA] session: {peer.Name} joined as player {id}");
        }

        static IEnumerator DropLater(NetworkConnectionToClient c)
        {
            yield return new WaitForSecondsRealtime(0.5f);
            c.Disconnect();
        }

        public override void OnServerDisconnect(NetworkConnectionToClient c)
        {
            if (_byConn.TryGetValue(c.connectionId, out var id) && Peers.TryGetValue(id, out var p))
            {
                p.Here = false; p.ConnId = -1;
                _byConn.Remove(c.connectionId);
                OnPeer?.Invoke(p, false);
                SendRoster();
                Debug.Log($"[SLA] session: {p.Name} left");
            }
            base.OnServerDisconnect(c);
        }

        public static void SendRoster()
        {
            if (!NetworkServer.active) return;
            var list = new List<RosterEntry>();
            foreach (var p in Peers.Values) list.Add(new RosterEntry { Id = p.Id, Name = p.Name, Colour = p.Colour, Here = p.Here });
            SendAdmitted(new MRoster { Crew = list.ToArray() });
        }

        /// <summary>Host: to the host's own client and every admitted guest. Not SendToAll: that also reaches a connection
        /// still saying hello, or one being refused (probe-net 2026-12-02: a wrong-version client got world snapshots in
        /// the half second before it was dropped).</summary>
        public static void SendAdmitted<T>(T msg) where T : struct, NetworkMessage
        {
            foreach (var c in NetworkServer.connections.Values)
                if (c.connectionId == NetworkConnection.LocalConnectionId || _byConn.ContainsKey(c.connectionId)) c.Send(msg);
        }

        /// <summary>Host: the harbour to everyone (guests interpolate it; the host's own client ignores it).</summary>
        public static void Broadcast(in WorldWire w)
        {
            if (!NetworkServer.active) return;
            SendAdmitted(new MWorld { Time = NetClock.Local, W = w });
        }

        /// <summary>Host: a cosmetic event to everyone (player = -1) or to one player.</summary>
        public static void Event(MEvent e, sbyte only = -1)
        {
            if (!NetworkServer.active) { if (!Online) OnEvent?.Invoke(e); return; }
            if (only < 0) { SendAdmitted(e); return; }
            if (only == Self) { OnEvent?.Invoke(e); return; }
            if (Peers.TryGetValue(only, out var p) && p.Here && NetworkServer.connections.TryGetValue(p.ConnId, out var c)) c.Send(e);
        }

        // ================================================================ every client (host included)

        public override void OnStartClient()
        {
            NetworkClient.RegisterHandler<MWelcome>(m =>
            {
                if (NetworkServer.active) return;
                if (m.Refused) { LastEndReason = m.Reason; Debug.Log("[SLA] session: refused: " + m.Reason); return; }
                Self = m.You;
                NetClock.Observe(m.Time);
                Debug.Log($"[SLA] session: welcomed as player {m.You}");
            }, false);
            NetworkClient.RegisterHandler<MRoster>(m =>
            {
                if (!NetworkServer.active)
                {
                    var keep = new HashSet<sbyte>();
                    foreach (var r in m.Crew)
                    {
                        keep.Add(r.Id);
                        if (!Peers.TryGetValue(r.Id, out var p)) Peers[r.Id] = p = new Peer { Id = r.Id };
                        p.Name = r.Name; p.Colour = r.Colour; p.Here = r.Here;
                    }
                    foreach (var k in new List<sbyte>(Peers.Keys)) if (!keep.Contains(k)) Peers.Remove(k);
                }
                OnRoster?.Invoke();
            }, false);
            NetworkClient.RegisterHandler<MWorld>(m =>
            {
                if (NetworkServer.active) return;
                NetClock.Observe(m.Time);
                OnWorld?.Invoke(m.Time, m.W);
            }, false);
            NetworkClient.RegisterHandler<MEvent>(m => OnEvent?.Invoke(m), false);
        }

        public override void OnClientConnect()
        {
            base.OnClientConnect();
            if (!NetworkServer.active)
                NetworkClient.Send(new MHello { Protocol = Args.Get("-slaProtocol", Protocol), Name = LocalName, Pid = LocalPid });
        }

        public override void OnClientDisconnect()
        {
            if (NetworkServer.active) return;
            bool wasIn = Self >= 0;
            Self = -1;
            if (_leaving) return;
            string reason = LastEndReason ?? (wasIn ? "The host closed the harbour (or the connection dropped)." : "Couldn't reach that harbour.");
            LastEndReason = reason;
            OnEnded?.Invoke(reason);
        }

        // ================================================================ sending

        /// <summary>My avatar to the host (guests); on the host it is written straight into its own peer.</summary>
        public static void SendOwn(PlayerWire p)
        {
            p.Id = Self;
            if (NetworkServer.active) { if (Peers.TryGetValue(0, out var me)) { me.Latest = p; me.HasState = true; me.LastOwn = NetClock.Local; } return; }
            if (NetworkClient.isConnected && Self >= 0) NetworkClient.Send(new MOwn { P = p });
        }

        /// <summary>An action: the host (or a solo game) runs it at once; a guest sends it.</summary>
        public static void Act(MAct a)
        {
            if (NetworkServer.active || !Online) { OnAct?.Invoke(Self < 0 ? (sbyte)0 : Self, a); return; }
            if (NetworkClient.isConnected && Self >= 0) NetworkClient.Send(a);
        }
    }
}
