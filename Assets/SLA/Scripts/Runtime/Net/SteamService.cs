using System;
using System.Collections.Generic;
using Steamworks;
using UnityEngine;

namespace SLA.Net
{
    /// <summary>
    /// Steam for the founder's badge (pattern from Thalassophobia Net/SteamService.cs; Steamworks.NET 2025.164.1 copied
    /// from there): who I am, auth session tickets so the host can verify who a guest is, and persona names and avatars
    /// for the printed badge. Transport stays Telepathy (no lobby, no relay, no rich presence).
    /// App id 480 is Valve's public test app ("Spacewar"): this project has no store app and never uses another
    /// game's id. Off in every automated or batch run and with -slaNoSteam (initialising Steam shows the account as in
    /// game: tests never do it). No credentials are ever read: the Steam client does the signing in.
    /// </summary>
    public sealed class SteamService : MonoBehaviour
    {
        public const uint DevAppId = 480;
        public static SteamService I { get; private set; }
        public static bool Ready => I != null && I._ready;
        public string Status { get; private set; } = "Steam off";
        bool _ready;
        public ulong MyId { get; private set; }

        Callback<ValidateAuthTicketResponse_t> _validated;
        Callback<PersonaStateChange_t> _persona;
        Callback<AvatarImageLoaded_t> _avatar;
        HAuthTicket _ticket = HAuthTicket.Invalid;
        readonly Dictionary<ulong, Session.Peer> _validating = new();
        readonly Dictionary<ulong, Texture2D> _avatars = new();
        readonly HashSet<ulong> _requested = new();

        public static bool Disabled => Args.Automated || Args.Has("-slaNoSteam") || Application.isBatchMode;

        public static SteamService Ensure()
        {
            if (I) return I;
            I = new GameObject("SLA Steam").AddComponent<SteamService>();
            DontDestroyOnLoad(I.gameObject);
            return I;
        }

        void Awake()
        {
            if (Disabled) { Status = "Steam off (automated run or -slaNoSteam)"; return; }
            try
            {
                Environment.SetEnvironmentVariable("SteamAppId", DevAppId.ToString());
                _ready = SteamAPI.InitEx(out var message) == ESteamAPIInitResult.k_ESteamAPIInitResult_OK;
                if (!_ready) { Status = "Steam unavailable: " + message; Debug.Log("[SLA] " + Status); return; }
                MyId = SteamUser.GetSteamID().m_SteamID;
                Status = "Steam: " + SteamFriends.GetPersonaName();
                _validated = Callback<ValidateAuthTicketResponse_t>.Create(OnValidated);
                _persona = Callback<PersonaStateChange_t>.Create(_ => { });
                _avatar = Callback<AvatarImageLoaded_t>.Create(x => _avatars.Remove(x.m_steamID.m_SteamID));
                Debug.Log("[SLA] Steam ready (dev app " + DevAppId + ")");
            }
            catch (Exception e) { _ready = false; Status = "Steam unavailable: " + e.Message; Debug.Log("[SLA] " + Status); }
        }

        void Update() { if (_ready) SteamAPI.RunCallbacks(); }

        void OnApplicationQuit()
        {
            if (!_ready) return;
            if (_ticket != HAuthTicket.Invalid) SteamUser.CancelAuthTicket(_ticket);
            foreach (var id in _validating.Keys) SteamUser.EndAuthSession(new CSteamID(id));
            SteamAPI.Shutdown();
            _ready = false;
        }

        // ---- guest: a ticket for the hello
        public (ulong, byte[]) Ticket()
        {
            if (!_ready) return (0, null);
            if (_ticket != HAuthTicket.Invalid) SteamUser.CancelAuthTicket(_ticket);
            var buf = new byte[1024];
            var who = new SteamNetworkingIdentity(); who.Clear();
            _ticket = SteamUser.GetAuthSessionTicket(buf, buf.Length, out uint size, ref who);
            if (_ticket == HAuthTicket.Invalid || size == 0) return (0, null);
            var t = new byte[size]; Array.Copy(buf, t, size);
            return (MyId, t);
        }

        // ---- host: is this ticket that account's?
        public void Validate(Session.Peer p, ulong claim, byte[] ticket)
        {
            if (!_ready) { Session.Validated(p, false, IdKind.Session, 0); return; }
            var r = SteamUser.BeginAuthSession(ticket, ticket.Length, new CSteamID(claim));
            if (r != EBeginAuthSessionResult.k_EBeginAuthSessionResultOK) { Debug.Log("[SLA] Steam ticket refused: " + r); Session.Validated(p, false, IdKind.Session, 0); return; }
            _validating[claim] = p;
        }

        void OnValidated(ValidateAuthTicketResponse_t x)
        {
            ulong id = x.m_SteamID.m_SteamID;
            if (!_validating.TryGetValue(id, out var p)) return;
            bool ok = x.m_eAuthSessionResponse == EAuthSessionResponse.k_EAuthSessionResponseOK;
            if (!ok) { _validating.Remove(id); SteamUser.EndAuthSession(x.m_SteamID); }
            Session.Validated(p, ok && p.Claim == id, IdKind.Steam, id);
        }

        public void End(ulong id)
        {
            if (!_ready || id == 0) return;
            _validating.Remove(id);
            SteamUser.EndAuthSession(new CSteamID(id));
        }

        // ---- names and avatars for the badge (may arrive later: the caller asks again each frame)
        public string Persona(ulong id)
        {
            if (!_ready || id == 0) return null;
            var sid = new CSteamID(id);
            if (id == MyId) return SteamFriends.GetPersonaName();
            if (_requested.Add(id) && SteamFriends.RequestUserInformation(sid, false)) return null;   // being fetched
            var n = SteamFriends.GetFriendPersonaName(sid);
            return string.IsNullOrEmpty(n) || n == "[unknown]" ? null : n;
        }

        /// <summary>The large avatar, or null while Steam fetches it (pending) or when there is none.</summary>
        public Texture2D Avatar(ulong id, out bool pending)
        {
            pending = false;
            if (!_ready || id == 0) return null;
            if (_avatars.TryGetValue(id, out var t) && t) return t;
            int h = SteamFriends.GetLargeFriendAvatar(new CSteamID(id));
            if (h == -1) { pending = true; return null; }
            if (h == 0 || !SteamUtils.GetImageSize(h, out uint w, out uint hh) || w == 0) return null;
            var raw = new byte[w * hh * 4];
            if (!SteamUtils.GetImageRGBA(h, raw, raw.Length)) return null;
            // Steam's rows run top-down; Unity's bottom-up
            var flip = new byte[raw.Length]; int row = (int)w * 4;
            for (int y = 0; y < hh; y++) Buffer.BlockCopy(raw, y * row, flip, ((int)hh - 1 - y) * row, row);
            t = new Texture2D((int)w, (int)hh, TextureFormat.RGBA32, false) { name = "avatar " + id, wrapMode = TextureWrapMode.Clamp };
            t.LoadRawTextureData(flip); t.Apply(false, true);
            _avatars[id] = t;
            return t;
        }
    }
}
