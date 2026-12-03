using System.Collections;
using System.Collections.Generic;
using SLA.Net;
using UnityEngine;

namespace SLA.Game
{
    /// <summary>
    /// Who is on a badge. The roster carries an identity only the host wrote (Session.Validated): Steam when the host
    /// verified the player's auth ticket, Session otherwise. Each client then resolves what to print locally:
    ///   Steam    the persona name and large avatar from this client's own Steam (both may take a while: the session
    ///            name and initials show until they arrive)
    ///   Session  the session name and initials (offline, LAN, Steam not running)
    ///   Fixture  tests only (-slaFixtureId=N on every process): a host in fixture mode accepts a "FIXTURE" ticket after
    ///            a delay, and names and portraits come from a fixed table after their own delays (a long name, a
    ///            non-ASCII name, a short one). A real host never accepts a fixture ticket.
    /// Portraits are cached per account for the session.
    /// </summary>
    public static class Identity
    {
        public static bool FixtureMode => Args.Has("-slaFixtureId");
        static int FixtureIndex => Args.Int("-slaFixtureId", 0);
        const ulong FixtureBase = 76561190000000000UL;   // outside the real individual-account range (7656119 7960265728+)
        static readonly string[] FixtureNames =
        {
            "Captain Mintbean",
            "Maximiliana Featherstonehaugh-Abernathy of the Lower Harbour Drainage Board",
            "Ødegård Ünal-Şahin",
            "Bo",
        };
        static readonly Dictionary<ulong, float> _firstAsked = new();
        static readonly Dictionary<ulong, Texture2D> _fixturePortraits = new();
        public static int PortraitsMade { get; private set; }

        public static void Hook(MonoBehaviour host)
        {
            SteamService.Ensure();
            Session.TicketForHello = () =>
            {
                if (FixtureMode) return (FixtureBase + (ulong)FixtureIndex, System.Text.Encoding.ASCII.GetBytes("FIXTURE"));
                return SteamService.Ready ? SteamService.I.Ticket() : (0UL, null);
            };
            Session.ValidateTicket = (peer, claim, ticket) =>
            {
                bool fixtureTicket = ticket.Length == 7 && System.Text.Encoding.ASCII.GetString(ticket) == "FIXTURE";
                if (fixtureTicket)
                {
                    if (FixtureMode && claim >= FixtureBase && claim < FixtureBase + 1000) host.StartCoroutine(FixtureValidate(peer, claim));
                    else Session.Validated(peer, false, IdKind.Session, 0);
                }
                else if (SteamService.Ready) SteamService.I.Validate(peer, claim, ticket);
                else Session.Validated(peer, false, IdKind.Session, 0);   // this host cannot check: the session name stands
            };
            Session.HostIdentity = () => FixtureMode ? (IdKind.Fixture, FixtureBase + (ulong)FixtureIndex)
                                     : SteamService.Ready ? (IdKind.Steam, SteamService.I.MyId) : (IdKind.Session, 0UL);
            Session.EndTicket = p => { if (SteamService.Ready) SteamService.I.End(p.SteamId != 0 ? p.SteamId : p.Claim); };
        }

        static IEnumerator FixtureValidate(Session.Peer peer, ulong claim)
        {
            yield return new WaitForSecondsRealtime(0.6f);           // a validation takes a moment, like Steam's
            if (peer.Here) Session.Validated(peer, true, IdKind.Fixture, claim);
        }

        /// <summary>What the badge prints for a player: the name and, when it is ready, the portrait.</summary>
        public struct Card
        {
            public string Name, Initials, Source; public Texture2D Portrait; public bool Pending; public IdKind Kind;
            public string Key => $"{Name}|{Kind}|{(Portrait ? Portrait.GetHashCode() : 0)}";
        }

        public static Card For(sbyte id)
        {
            string session = Session.Peers.TryGetValue(id, out var p) ? p.Name : (id == Session.Self || !Session.Online ? Session.LocalName : "Operator " + id);
            var kind = p?.Kind ?? (Session.Online ? IdKind.Session : (FixtureMode ? IdKind.Fixture : SteamService.Ready ? IdKind.Steam : IdKind.Session));
            ulong sid = p?.SteamId ?? (kind == IdKind.Fixture ? FixtureBase + (ulong)FixtureIndex : kind == IdKind.Steam && SteamService.Ready ? SteamService.I.MyId : 0);
            var c = new Card { Name = session, Kind = IdKind.Session, Source = "session" };
            if (kind == IdKind.Steam && sid != 0 && SteamService.Ready)
            {
                var persona = SteamService.I.Persona(sid);
                if (persona != null) { c.Name = persona; c.Kind = IdKind.Steam; c.Source = "steam"; }
                else c.Pending = true;
                c.Portrait = SteamService.I.Avatar(sid, out bool pend);
                c.Pending |= pend;
            }
            else if (kind == IdKind.Fixture && sid >= FixtureBase)
            {
                if (!_firstAsked.TryGetValue(sid, out float t0)) _firstAsked[sid] = t0 = Time.unscaledTime;
                float age = Time.unscaledTime - t0;
                if (age > 0.8f) { c.Name = FixtureNames[(int)((sid - FixtureBase) % (ulong)FixtureNames.Length)]; c.Kind = IdKind.Fixture; c.Source = "fixture"; }
                else c.Pending = true;
                if (age > 1.6f) c.Portrait = FixturePortrait(sid); else c.Pending = true;
            }
            c.Initials = Initials(c.Name);
            return c;
        }

        public static string Initials(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "?";
            var parts = name.Trim().Split(new[] { ' ', '-', '_', '.' }, System.StringSplitOptions.RemoveEmptyEntries);
            string s = "";
            foreach (var w in parts) { if (char.IsLetterOrDigit(w[0])) s += char.ToUpperInvariant(w[0]); if (s.Length == 2) break; }
            return s.Length == 0 ? name.Substring(0, 1).ToUpperInvariant() : s;
        }

        /// <summary>A test portrait: a flat-colour tile with a simple bean silhouette, seeded by the id (procedural, no
        /// generated imagery), made once and cached like a Steam avatar.</summary>
        static Texture2D FixturePortrait(ulong id)
        {
            if (_fixturePortraits.TryGetValue(id, out var t) && t) return t;
            const int S = 64;
            var rng = new System.Random((int)(id % 100000));
            Color bg = Color.HSVToRGB((float)rng.NextDouble(), .45f, .9f), fg = Color.HSVToRGB((float)rng.NextDouble(), .55f, .55f);
            t = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "fixture portrait " + id, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x - S / 2f) / S, v = (y - S * .42f) / S;
                    bool head = u * u / (.22f * .22f) + v * v / (.3f * .3f) < 1;
                    bool body = y < S * .2f && Mathf.Abs(u) < .38f;
                    bool eye = Mathf.Abs(v - .08f) < .03f && (Mathf.Abs(u - .09f) < .035f || Mathf.Abs(u + .09f) < .035f);
                    px[y * S + x] = eye ? new Color(.05f, .05f, .06f) : head || body ? fg : bg;
                }
            t.SetPixels32(px); t.Apply(false, true);
            _fixturePortraits[id] = t; PortraitsMade++;
            return t;
        }
    }
}
