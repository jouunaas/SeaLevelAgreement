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
            m.enableInstancing = true;
        }
    }
}
