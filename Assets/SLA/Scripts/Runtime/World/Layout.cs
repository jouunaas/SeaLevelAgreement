using System.Collections.Generic;
using UnityEngine;

namespace SLA.World
{
    /// <summary>Resources/SLA/layout.json: where everything in the harbour is (world metres, start sea level 0).</summary>
    public sealed class Layout
    {
        public float FloatHalfX, FloatHalfZ, DeckStart, DeckGrounded, FloatThickness;
        public Vector2[] Pilings; public float PilingTop, PilingRadius;
        public Vector2 DockLadder, LowBracket, DronePad, JetSkiMooring;
        public Vector2 DriftStart, DriftEnd;
        public Vector2 SalvageBarrel;
        public float ExpansionWidth, ExpansionHalfLength;
        public float QuayFaceZ, QuayTop, QuayMinX, QuayMaxX, QuayBackZ;
        public Vector3 GangwayQuay; public float GangwayFloatZ, GangwayWidth;
        public Vector3 DeliveryPad;
        public Vector2[] Racks; public Vector2 Tower, Pump, PumpPad, Terminal, Spawn, OffshoreSpawn, BracketHigh, Winch;
        public Vector2[] Reels;
        public float BracketHighInletBelowDeck, BracketLowInletY;
        public Vector3 BoatPos; public float BoatYaw, BoatHeel, BoatLength, BoatBeam;
        public Vector3 CraneBase; public float CranePost, CraneJib, LuffMin, LuffMax, LuffRest, SlewRest, HoistMin, HoistMax;
        public Vector2 Cradle;
        public Vector3[] Spit;
        public float BermX0, BermX1, BermCrest, BermZ0, BermZ1;
        public float BeachX0, BeachX1, BeachTop, BeachZ0, BeachZ1;
        public float BreakWestX, BreakNorthZ, MouthX0, MouthX1, BreakCrest;
        public float BedFloat, BedMid, BedNorth, BedOuter;
        /// <summary>The old intake sump off the float's north-west corner: the floating intake drifts into it and keeps
        /// water under it after the basin around the float has dried (the bed there is above the final sea).</summary>
        public Vector2 PitXZ; public float PitRadius, PitFloor;
        public Dictionary<string, string[]> ModelSockets = new();

        static Layout _i;
        public static Layout I => _i ??= Load(Resources.Load<TextAsset>("SLA/layout").text);

        static Vector2 V2(object o) { var f = o.Floats(); return new Vector2(f[0], f[1]); }
        static Vector3 V3(object o) { var f = o.Floats(); return new Vector3(f[0], f[1], f[2]); }

        public static Layout Load(string text)
        {
            var j = Json.Parse(text);
            var l = new Layout();
            var fl = j.Obj("float");
            l.FloatHalfX = fl.F("halfX"); l.FloatHalfZ = fl.F("halfZ"); l.DeckStart = fl.F("deckStart"); l.DeckGrounded = fl.F("deckGrounded"); l.FloatThickness = fl.F("thickness");
            var p = j.Arr("pilings"); l.Pilings = new Vector2[p.Count]; for (int i = 0; i < p.Count; i++) l.Pilings[i] = V2(p[i]);
            l.PilingTop = j.F("pilingTop"); l.PilingRadius = j.F("pilingRadius");
            var q = j.Obj("quay"); l.QuayFaceZ = q.F("faceZ"); l.QuayTop = q.F("top"); l.QuayMinX = q.F("minX"); l.QuayMaxX = q.F("maxX"); l.QuayBackZ = q.F("backZ");
            var g = j.Obj("gangway"); l.GangwayQuay = V3(g["quay"]); l.GangwayFloatZ = g.F("floatZ"); l.GangwayWidth = g.F("width");
            l.DeliveryPad = V3(((Dictionary<string, object>)j)["deliveryPad"]);
            var r = j.Arr("racks"); l.Racks = new Vector2[r.Count]; for (int i = 0; i < r.Count; i++) l.Racks[i] = V2(r[i]);
            var re = j.Arr("reels"); l.Reels = new Vector2[re.Count]; for (int i = 0; i < re.Count; i++) l.Reels[i] = V2(re[i]);
            var d = (Dictionary<string, object>)j;
            l.DockLadder = V2(d["dockLadder"]); l.LowBracket = V2(d["lowBracket"]); l.DronePad = V2(d["dronePad"]);
            l.JetSkiMooring = d.TryGetValue("jetSkiMooring", out var mooring) ? V2(mooring) : new Vector2(l.FloatHalfX + 1.5f, -3.65f);
            l.SalvageBarrel = d.TryGetValue("salvageBarrel", out var barrel) ? V2(barrel) : new Vector2(2.4f, -5.35f);
            var lane = j.Arr("driftLane"); l.DriftStart = V2(lane[0]); l.DriftEnd = V2(lane[1]);
            var expansion = j.Obj("deckExpansion"); l.ExpansionWidth = expansion.F("width"); l.ExpansionHalfLength = expansion.F("halfLength");
            l.Tower = V2(d["tower"]); l.Pump = V2(d["pump"]); l.PumpPad = V2(d["pumpPad"]); l.Terminal = V2(d["terminal"]);
            l.Spawn = V2(d["spawn"]); l.BracketHigh = V2(d["bracketHigh"]); l.Winch = V2(d["winch"]); l.Cradle = V2(d["cradle"]);
            l.OffshoreSpawn = d.TryGetValue("offshoreSpawn", out var offshoreSpawn) ? V2(offshoreSpawn) : new Vector2(-1.25f, 2.8f);
            l.BracketHighInletBelowDeck = j.F("bracketHighInletBelowDeck"); l.BracketLowInletY = j.F("bracketLowInletY");
            var b = j.Obj("workboat"); l.BoatPos = V3(b["pos"]); l.BoatYaw = b.F("yaw"); l.BoatHeel = b.F("heel"); l.BoatLength = b.F("length"); l.BoatBeam = b.F("beam");
            var c = j.Obj("crane"); l.CraneBase = V3(c["base"]); l.CranePost = c.F("post"); l.CraneJib = c.F("jib"); l.LuffMin = c.F("luffMin"); l.LuffMax = c.F("luffMax");
            l.LuffRest = c.F("luffRest"); l.SlewRest = c.F("slewRest"); l.HoistMin = c.F("hoistMin"); l.HoistMax = c.F("hoistMax");
            // layout.json writes spit points as [x, z, top height]; Spit holds them as world points (x, height, z)
            var s = j.Arr("spit"); l.Spit = new Vector3[s.Count]; for (int i = 0; i < s.Count; i++) { var f = s[i].Floats(); l.Spit[i] = new Vector3(f[0], f[2], f[1]); }
            var be = j.Obj("berm"); l.BermX0 = be.F("x0"); l.BermX1 = be.F("x1"); l.BermCrest = be.F("crest"); l.BermZ0 = be.F("z0"); l.BermZ1 = be.F("z1");
            var bc = j.Obj("beach"); l.BeachX0 = bc.F("x0"); l.BeachX1 = bc.F("x1"); l.BeachTop = bc.F("top"); l.BeachZ0 = bc.F("z0"); l.BeachZ1 = bc.F("z1");
            var bw = j.Obj("breakwater"); l.BreakWestX = bw.F("westX"); l.BreakNorthZ = bw.F("northZ"); l.MouthX0 = bw.F("mouthX0"); l.MouthX1 = bw.F("mouthX1"); l.BreakCrest = bw.F("crest");
            var bed = j.Obj("bed"); l.BedFloat = bed.F("float"); l.BedMid = bed.F("mid"); l.BedNorth = bed.F("north"); l.BedOuter = bed.F("outer");
            var pit = j.Obj("intakePit"); l.PitXZ = new Vector2(pit.F("x"), pit.F("z")); l.PitRadius = pit.F("radius"); l.PitFloor = pit.F("floor");
            foreach (var kv in j.Obj("models"))
            {
                var socks = kv.Value.Arr("sockets"); var names = new string[socks.Count];
                for (int i = 0; i < names.Length; i++) names[i] = (string)socks[i];
                l.ModelSockets[kv.Key] = names;
            }
            return l;
        }

        // ---- derived places (depend on the float's current deck height) ----
        public Vector3 OnFloat(Vector2 xz, float floatY) => new(xz.x, floatY, xz.y);
        /// <summary>Where the intake head's foot sits when latched high (moves with the float).</summary>
        public Vector3 SeatHigh(float floatY) => new(BracketHigh.x, floatY - BracketHighInletBelowDeck, BracketHigh.y + 0.25f);
        /// <summary>The fixed low bracket beside the dock ladder.</summary>
        public Vector3 SeatLow => new(LowBracket.x, BracketLowInletY, LowBracket.y);
        /// <summary>Where a reel's hose leaves its drum.</summary>
        public Vector3 ReelAnchor(int reel, float floatY) => new(Reels[reel].x, floatY + 0.8f, Reels[reel].y + 0.3f);
        public Vector3 PadCouple(float floatY) => new(PumpPad.x, floatY, PumpPad.y);
        public Vector3 CradleCouple => new(Cradle.x, BoatPos.y, Cradle.y);
        public bool OnFloatRect(Vector3 p, float margin = 0) => Mathf.Abs(p.x) <= FloatHalfX + margin && Mathf.Abs(p.z) <= FloatHalfZ + margin;
        public Vector3 CranePostTop => CraneBase + Vector3.up * CranePost;
        public Vector3 JibTip(float slewDeg, float luffDeg)
        {
            float s = slewDeg * Mathf.Deg2Rad, f = luffDeg * Mathf.Deg2Rad;
            return CranePostTop + new Vector3(Mathf.Sin(s) * Mathf.Cos(f), Mathf.Sin(f), Mathf.Cos(s) * Mathf.Cos(f)) * CraneJib;
        }
        public Vector3 CraneControls => CraneBase + new Vector3(Mathf.Sin(BoatYaw * Mathf.Deg2Rad) * 0.9f + Mathf.Cos(BoatYaw * Mathf.Deg2Rad) * 0.9f, 0, Mathf.Cos(BoatYaw * Mathf.Deg2Rad) * 0.9f - Mathf.Sin(BoatYaw * Mathf.Deg2Rad) * 0.9f);
    }
}
