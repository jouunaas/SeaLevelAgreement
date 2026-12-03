using System.Collections.Generic;
using UnityEngine;

namespace SLA.Game
{
    /// <summary>(2026-12-03) How each of the founder's materials (FND_*) is lit by SLA/Character. One place, used by the
    /// editor's import (CharacterImport: the game's FND_*.mat) and by the Character Creator's own materials, so the
    /// Creator shows what the game shows. Colour, gloss, metal and grime come from the forge's materials.json (and the
    /// Creator's overrides); the rest is decided here by what the material is.</summary>
    public static class FounderLook
    {
        public const string ShaderName = "SLA/Character";
        static Shader _shader;
        public static Shader Shader => _shader ? _shader : (_shader = UnityEngine.Shader.Find(ShaderName));

        //                                  wrap  scatter shade sheen rim   rimPow ao    chin
        static readonly float[] Skin   = { 0.55f, 0.75f, 0.40f, 0.12f, 0.85f, 2.6f, 0.50f, 0.65f };
        static readonly float[] Cloth  = { 0.42f, 0.25f, 0.30f, 0.30f, 0.55f, 2.4f, 0.80f, 0.65f };
        static readonly float[] Hard   = { 0.32f, 0.10f, 0.20f, 0.10f, 0.55f, 3.2f, 0.80f, 0.50f };
        static readonly float[] Eye    = { 0.50f, 0.00f, 0.00f, 0.00f, 0.00f, 3.0f, 0.20f, 0.00f };   // (its baked shade would turn with the eyeball)
        static readonly float[] Mouth  = { 0.45f, 0.35f, 0.30f, 0.00f, 0.00f, 3.0f, 1.00f, 0.00f };   // (ao 1: the forge's depth darkening, the throat)
        static readonly float[] Brow   = { 0.45f, 0.15f, 0.25f, 0.25f, 0.30f, 3.0f, 0.60f, 0.00f };
        static readonly float[] Tooth  = { 0.50f, 0.20f, 0.00f, 0.00f, 0.10f, 3.0f, 0.25f, 0.00f };

        // (2026-12-03, the premium pass) one strength per new term: 0 gives the look before it
        public static float LashLine = 0.8f;      // the upper lids' edge, as deep as the brows (forge mask: vertex g)
        public static float Blush = 0.2f;         // the cheeks, warmer and rosier (forge mask: vertex b)
        public static float InnerLip = 1f;        // the lips' inner surfaces lip red, not skin (forge mask: vertex 1 - a)
        public static float IrisDetail = 1f;      // fibres, the rings, the lower glow; the white's warm corners
        public static float LidShadow = 1f;       // the lids' contact shadow on the eyeball (from their live edges)
        public static float Catchlight = 1f;      // two soft windows in the eyes, placed from the viewer
        public static float Weave = 1f;           // the cloth's relief and yarn colour (close up only)
        public static float Coat = 1f;            // a clear coat on the plastics

        static float[] Kind(string key)
        {
            switch (key)
            {
                case "FND_Skin": return Skin;
                case "FND_Polo": case "FND_Shorts": return Cloth;
                case "FND_EyeWhite": case "FND_Iris": case "FND_Pupil": return Eye;
                case "FND_Mouth": case "FND_Tongue": case "FND_Gum": return Mouth;
                case "FND_Brow": return Brow;
                case "FND_Tooth": return Tooth;
                default: return Hard;   // headset, clogs, reel, clip, card, buttons
            }
        }

        /// <summary>The whole look of one founder material. colour: sRGB (Unity linearises). The paint layer (_PaintMap,
        /// _Paint) is the caller's.</summary>
        public static void Apply(Material m, string key, Color colour, float metallic, float smoothness, float grime)
        {
            if (!m) return;
            if (Shader && m.shader != Shader) m.shader = Shader;
            var k = Kind(key);
            m.SetColor("_BaseColor", new Color(colour.r, colour.g, colour.b, 1));
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Grime", grime);
            m.SetColor("_EmissionColor", Color.black);
            m.SetFloat("_Cull", 0);   // two-sided: the source mesh has single-sided garment edges and inward faces
            m.SetFloat("_Wrap", k[0]); m.SetFloat("_Scatter", k[1]); m.SetFloat("_ShadeSat", k[2]); m.SetFloat("_Sheen", k[3]);
            m.SetFloat("_Rim", k[4]); m.SetFloat("_RimPower", k[5]); m.SetFloat("_AO", k[6]); m.SetFloat("_ChinShadow", k[7]);
            m.SetVector("_HeadOcc", Vector4.zero);   // (per founder, by property block)
            // (2026-12-03) the premium pass's terms, by material
            bool skin = key == "FND_Skin";
            m.SetFloat("_Lash", skin ? LashLine : 0); m.SetFloat("_Blush", skin ? Blush : 0); m.SetFloat("_InnerLip", skin ? InnerLip : 0);
            int eye = key == "FND_EyeWhite" ? 1 : key == "FND_Iris" ? 2 : key == "FND_Pupil" ? 3 : 0;
            m.SetFloat("_EyePart", eye); m.SetFloat("_IrisDetail", eye > 0 ? IrisDetail : 0);
            m.SetFloat("_LidShadow", eye > 0 ? LidShadow : 0); m.SetFloat("_Catch", eye > 0 ? Catchlight : 0);
            float weave = 0, kind = 0, cells = 400, heather = 0;
            if (key == "FND_Polo") { weave = 1f; kind = 0; cells = 420; heather = 1f; }           // pique knit
            else if (key == "FND_Shorts") { weave = 0.7f; kind = 1; cells = 560; heather = 0.7f; }  // plain weave cotton
            SetWeave(m, weave * Weave, kind, cells, heather * Weave, 4f);
            m.SetFloat("_Coat", CoatOf(key) * Coat);
            m.enableInstancing = true;
        }

        static float CoatOf(string key)
        {
            switch (key)
            {
                case "FND_Headset": case "FND_Reel": case "FND_Button": return 1f;
                case "FND_HeadsetDark": case "FND_Clip": return 0.7f;
                case "FND_Clog": return 0.35f;
                case "FND_Card": case "FND_CardFace": case "FND_Tooth": return 0.5f;
                default: return 0f;
            }
        }

        static void SetWeave(Material m, float weave, float kind, float cells, float heather, float uvPerMetre)
        {
            m.SetFloat("_Weave", weave); m.SetFloat("_WeaveKind", kind); m.SetFloat("_WeaveCells", cells);
            m.SetFloat("_Heather", heather); m.SetFloat("_UVMetre", uvPerMetre);
        }

        static readonly Dictionary<Material, Material> HatMats = new Dictionary<Material, Material>();

        /// <summary>(2026-12-03) A hat's material on the founder's look: a knit (ribbed), a cap's cotton or a printed logo,
        /// in the prop's own colour, gloss and grime. One shared instance per prop material (the prop's stays untouched).
        /// The props' box UVs are metres.</summary>
        public static Material HatMaterial(Material src)
        {
            if (!src || !Shader) return src;
            if (HatMats.TryGetValue(src, out var m) && m) return m;
            string n = src.name;
            bool logo = n.Contains("Logo"), knit = n.Contains("Knit");
            m = new Material(Shader) { name = n + " (founder look)" };
            Color c = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : Color.white;
            Apply(m, logo ? "FND_Headset" : "FND_Polo", c, 0f,   // (GetColor gives the stored sRGB value, as Apply takes it)
                  src.HasProperty("_Smoothness") ? src.GetFloat("_Smoothness") : 0.25f, src.HasProperty("_Grime") ? src.GetFloat("_Grime") : 0f);
            if (logo) m.SetFloat("_Coat", 0.4f * Coat);
            else SetWeave(m, (knit ? 1f : 0.7f) * Weave, knit ? 2 : 1, knit ? 210 : 520, (knit ? 1f : 0.6f) * Weave, 1f);
            HatMats[src] = m;
            return m;
        }
    }
}
