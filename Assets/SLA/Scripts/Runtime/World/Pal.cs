using System.Collections.Generic;
using UnityEngine;

namespace SLA.World
{
    /// <summary>
    /// The palette at runtime: SLA/Stylized materials with the same names and values as Tools/PropForge/sla_forge.py
    /// PALETTE (the forged props use the imported copies in Assets/SLA/Art/Materials; greybox and built geometry use
    /// these). One material per name, shared.
    /// </summary>
    public static class Pal
    {
        public const string Interact = "SLA_Interact", InteractDark = "SLA_InteractDark", Cream = "SLA_PaintCream", Teal = "SLA_PaintTeal",
            Red = "SLA_PaintRed", Hazard = "SLA_HazardYellow", Galv = "SLA_Galv", SteelDark = "SLA_SteelDark", Rust = "SLA_Rust",
            Timber = "SLA_Timber", TimberDark = "SLA_TimberDark", Rubber = "SLA_Rubber", Concrete = "SLA_Concrete", Glass = "SLA_Glass",
            Screen = "SLA_ScreenDark", Fabric = "SLA_Fabric", Hull = "SLA_HullBlue", White = "SLA_White", Emit = "SLA_Emit", Lamp = "SLA_Lamp",
            Hose = "SLA_Hose", HoseBlue = "SLA_HoseBlue", Weed = "SLA_Weed", Cloth = "SLA_Cloth", Skin = "SLA_Skin", Dial = "SLA_DialFace";

        struct Def { public Color c; public float metal, smooth, grime; public Color emit; }
        static Def D(float r, float g, float b, float metal, float smooth, float grime = 0.5f, Color emit = default) =>
            new Def { c = new Color(r, g, b), metal = metal, smooth = smooth, grime = grime, emit = emit };

        static readonly Dictionary<string, Def> Defs = new()
        {
            [Interact] = D(0.98f, 0.42f, 0.10f, 0, 0.45f, 0.35f), [InteractDark] = D(0.62f, 0.22f, 0.05f, 0, 0.40f, 0.35f),
            [Cream] = D(0.86f, 0.80f, 0.67f, 0, 0.38f), [Teal] = D(0.27f, 0.50f, 0.48f, 0, 0.36f), [Red] = D(0.62f, 0.20f, 0.14f, 0, 0.35f),
            [Hazard] = D(0.95f, 0.74f, 0.16f, 0, 0.4f), [Galv] = D(0.60f, 0.62f, 0.61f, 0.7f, 0.42f), [SteelDark] = D(0.20f, 0.21f, 0.22f, 0.6f, 0.35f),
            [Rust] = D(0.45f, 0.22f, 0.12f, 0.2f, 0.15f), [Timber] = D(0.64f, 0.56f, 0.45f, 0, 0.18f, 0.7f), [TimberDark] = D(0.40f, 0.33f, 0.26f, 0, 0.15f, 0.7f),
            [Rubber] = D(0.07f, 0.07f, 0.075f, 0, 0.28f), [Concrete] = D(0.60f, 0.58f, 0.54f, 0, 0.1f), [Glass] = D(0.30f, 0.42f, 0.46f, 0, 0.92f),
            [Screen] = D(0.03f, 0.06f, 0.05f, 0, 0.85f), [Fabric] = D(0.34f, 0.40f, 0.33f, 0, 0.1f), [Hull] = D(0.17f, 0.30f, 0.42f, 0, 0.35f),
            [White] = D(0.90f, 0.89f, 0.85f, 0, 0.4f), [Emit] = D(1f, 0.95f, 0.85f, 0, 0.5f, 0.5f, new Color(1f, 0.95f, 0.85f) * 3f),
            [Lamp] = D(0.95f, 0.92f, 0.85f, 0, 0.7f, 0.5f, new Color(0.6f, 0.6f, 0.6f)), [Hose] = D(0.62f, 0.22f, 0.05f, 0, 0.35f, 0.4f),
            [HoseBlue] = D(0.16f, 0.36f, 0.62f, 0, 0.35f, 0.4f), [Weed] = D(0.26f, 0.36f, 0.18f, 0, 0.25f, 0.6f), [Cloth] = D(0.20f, 0.24f, 0.30f, 0, 0.15f, 0.4f),
            [Skin] = D(0.80f, 0.62f, 0.50f, 0, 0.3f, 0f), [Dial] = D(0.93f, 0.91f, 0.84f, 0, 0.5f, 0.1f),
        };

        static readonly Dictionary<string, Material> Cache = new();
        static Shader _shader;
        public static Shader Shader => _shader ? _shader : (_shader = Shader.Find("SLA/Stylized"));

        public static Material Get(string name)
        {
            if (Cache.TryGetValue(name, out var m) && m) return m;
            var d = Defs.TryGetValue(name, out var def) ? def : D(1, 0, 1, 0, 0);
            m = new Material(Shader) { name = name };
            m.SetColor("_BaseColor", d.c); m.SetFloat("_Metallic", d.metal); m.SetFloat("_Smoothness", d.smooth); m.SetFloat("_Grime", d.grime);
            if (d.emit != default) m.SetColor("_EmissionColor", d.emit);
            Cache[name] = m;
            return m;
        }

        /// <summary>A private copy (for per-instance tints, lamps, highlight).</summary>
        public static Material Copy(string name) { var m = new Material(Get(name)) { name = name + " (instance)" }; return m; }

        /// <summary>Ground and built geometry whose vertex colours carry the tint (rgb) and AO (a).</summary>
        public static Material Ground(float smooth = 0.18f, float grime = 0.55f)
        {
            string key = $"ground {smooth} {grime}";
            if (Cache.TryGetValue(key, out var m) && m) return m;
            m = new Material(Shader) { name = key };
            m.SetColor("_BaseColor", Color.white); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Grime", grime); m.SetFloat("_VertexTint", 1f);
            Cache[key] = m;
            return m;
        }

        /// <summary>Unlit, for lines and markers (URP Unlit, referenced by Resources/SLA/ShaderRefs so the player has it).</summary>
        public static Material Unlit(Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetColor("_BaseColor", c);
            return m;
        }
    }
}
