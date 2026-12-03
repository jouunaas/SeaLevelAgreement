using System;
using System.Collections.Generic;
using SLA.Net;
using UnityEngine;

namespace SLA.Game
{
    /// <summary>
    /// The founder's catalog: palettes, colour swatches and hats, from Resources/SLA/Characters/wardrobe.json (adding a
    /// hat or a palette is a data edit plus, for a hat, a forged model: Docs/FOUNDER.md). Hat models are forged props
    /// (Tools/PropForge/forge_hat_*.py with hat_fit.py: the MoneyBin-derived prop pipeline) spawned through <see cref="PropLibrary"/> onto the
    /// founder's Hat socket with the fit stored here.
    /// </summary>
    public static class Wardrobe
    {
        [Serializable] public sealed class PaletteDef { public string id, name; public float[] body, polo; }
        [Serializable] public sealed class HatDef
        {
            public string id, name, model, icon;
            public float[] pos = { 0, 0, 0 }, euler = { 0, 0, 0 };
            public float scale = 1;
            public bool hideHeadband;
            public Vector3 Pos => pos != null && pos.Length == 3 ? new Vector3(pos[0], pos[1], pos[2]) : Vector3.zero;
            public Quaternion Rot => euler != null && euler.Length == 3 ? Quaternion.Euler(euler[0], euler[1], euler[2]) : Quaternion.identity;
        }
        [Serializable] sealed class Catalog { public PaletteDef[] palettes; public float[] bodySwatches, poloSwatches; public HatDef[] hats; }

        static Catalog _c;
        static Catalog C
        {
            get
            {
                if (_c != null) return _c;
                var ta = Resources.Load<TextAsset>("SLA/Characters/wardrobe");
                _c = ta ? JsonUtility.FromJson<Catalog>(ta.text) : null;
                if (_c == null || _c.palettes == null || _c.palettes.Length == 0)
                    _c = new Catalog { palettes = new[] { new PaletteDef { id = "mint", name = "MINT / NAVY", body = new[] { .58f, .86f, .72f }, polo = new[] { .13f, .19f, .36f } } },
                                       hats = new[] { new HatDef { id = "none", name = "BARE HEAD" } }, bodySwatches = new float[0], poloSwatches = new float[0] };
                return _c;
            }
        }

        public static IReadOnlyList<PaletteDef> Palettes => C.palettes;
        public static IReadOnlyList<HatDef> Hats => C.hats;
        static List<Color32> Swatches(float[] f) { var l = new List<Color32>(); for (int i = 0; i + 2 < (f?.Length ?? 0); i += 3) l.Add(new Color(f[i], f[i + 1], f[i + 2])); return l; }
        public static List<Color32> BodySwatches => Swatches(C.bodySwatches);
        public static List<Color32> PoloSwatches => Swatches(C.poloSwatches);
        static Color32 Col(float[] f) => new Color(f[0], f[1], f[2]);

        public static Outfit DefaultOutfit => FromPalette(0, "none");

        /// <summary>The host's rule for what a client may claim: any opaque colour, a palette index in range, a hat id that
        /// is short and plain. An id the host does not know is kept: a client that has the hat shows it, the others show a
        /// bare head (<see cref="Hat"/>).</summary>
        public static Outfit Sanitise(Outfit o)
        {
            o.Palette = (byte)Mathf.Min(o.Palette, Palettes.Count - 1);
            o.Body.a = o.Polo.a = 255;
            o.Hat = CleanId(o.Hat);
            return o;
        }

        public static Outfit FromPalette(int i, string hat)
        {
            i = Mathf.Clamp(i, 0, Palettes.Count - 1);
            return new Outfit { Palette = (byte)i, Body = Col(Palettes[i].body), Polo = Col(Palettes[i].polo), Hat = hat ?? "none" };
        }

        /// <summary>The hat for an id; an unknown or empty id is the bare head (never an exception, never a missing model).</summary>
        public static HatDef Hat(string id)
        {
            foreach (var h in Hats) if (h.id == id) return h;
            foreach (var h in Hats) if (h.id == "none") return h;
            return new HatDef { id = "none", name = "BARE HEAD" };
        }
        public static bool Known(string id) { foreach (var h in Hats) if (h.id == id) return true; return false; }

        public static string CleanId(string id)
        {
            if (string.IsNullOrEmpty(id)) return "none";
            var sb = new System.Text.StringBuilder();
            foreach (var ch in id.ToLowerInvariant()) if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '_') sb.Append(ch);
            var s = sb.ToString();
            return s.Length == 0 ? "none" : s.Length > 24 ? s.Substring(0, 24) : s;
        }

        // ---- the profile: PlayerPrefs for people; -slaProfile=<file> for tests (PlayerPrefs are shared by every player
        // process on the machine); automated runs without a file keep it in memory only
        const string Key = "sla.outfit";
        static Outfit? _mem;
        [Serializable] sealed class Saved { public int palette = -1; public string body, polo, hat; }

        public static Outfit Load()
        {
            string json = null;
            string file = Args.Get("-slaProfile", null);
            try
            {
                if (file != null) { if (System.IO.File.Exists(file)) json = System.IO.File.ReadAllText(file); }
                else if (_mem.HasValue) return _mem.Value;
                else if (!Args.Automated) json = PlayerPrefs.GetString(Key, "");
            }
            catch (Exception e) { Debug.LogWarning("[SLA] outfit profile: " + e.Message); }
            var o = Default();
            if (string.IsNullOrEmpty(json)) return o;
            var s = JsonUtility.FromJson<Saved>(json);
            if (s == null) return o;
            if (s.palette >= 0) o = FromPalette(s.palette, s.hat);
            if (ColorUtility.TryParseHtmlString("#" + s.body, out var b)) o.Body = b;
            if (ColorUtility.TryParseHtmlString("#" + s.polo, out var p)) o.Polo = p;
            o.Hat = CleanId(s.hat);
            return o;
        }

        static Outfit Default()
        {
            var o = DefaultOutfit;
            string arg = Args.Get("-slaOutfit", null);     // tests: "<palette>,<hat>"
            if (arg != null) { var parts = arg.Split(','); int.TryParse(parts[0], out int pi); o = FromPalette(pi, parts.Length > 1 ? parts[1] : "none"); }
            return o;
        }

        public static void Save(Outfit o)
        {
            var json = JsonUtility.ToJson(new Saved { palette = o.Palette, body = ColorUtility.ToHtmlStringRGB(o.Body), polo = ColorUtility.ToHtmlStringRGB(o.Polo), hat = o.Hat });
            string file = Args.Get("-slaProfile", null);
            try
            {
                if (file != null) System.IO.File.WriteAllText(file, json);
                else if (Args.Automated) _mem = o;
                else { PlayerPrefs.SetString(Key, json); PlayerPrefs.Save(); }
            }
            catch (Exception e) { Debug.LogWarning("[SLA] outfit profile: " + e.Message); }
        }
    }
}
