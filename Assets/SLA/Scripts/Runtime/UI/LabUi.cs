using UnityEngine;

namespace SLA.UI
{
    /// <summary>
    /// Ported 2026-12-02 from MoneyBin Assets/MoneyBin/Scripts/Runtime/Lab/LabUi.cs (namespace, fonts and the recorder
    /// changed; tool icons and 3D lettering left out). The "Lab" screen language MoneyBin took from the CRACK references:
    /// condensed bold capitals (Fira Sans Condensed), white on dark translucent panels with a thin light outline and
    /// rounded corners (the tab variant has its top-right corner clipped), key caps, segmented bars, and the green CRT
    /// palette for the terminal. Everything draws through here so a hidden capture run can record it onto a canvas
    /// (<see cref="HudRecorder"/>) and the frames show the HUD as the screen does.
    /// </summary>
    public static class LabUi
    {
        public static readonly Color White = new(.97f, .97f, .95f), Dim = new(.97f, .97f, .95f, .6f), PanelBg = new(.02f, .03f, .035f, .84f),   // MoneyBin .62 over dark interiors; outdoors, blended in Linear space, .62 read as pale blue (2026-12-02)
           
            Line = new(.97f, .97f, .95f, .9f), Gold = new(1f, .82f, .3f), Green = new(.42f, 1f, .5f), Red = new(1f, .3f, .32f),
            ScreenBg = new(.04f, .16f, .09f), ScreenPanel = new(.06f, .24f, .12f, .92f), ScreenLine = new(.45f, 1f, .45f), ScreenText = new(.88f, 1f, .86f),
            Blue = new(.22f, .62f, 1f), Amber = new(1f, .62f, .12f);
        static Font bold, heavy; static Texture2D fill, line, tabFill, tabLine, ring; static GUIStyle style;
        public static Font Bold => bold ? bold : bold = Load("SLA/Fonts/FiraCondBold");
        public static Font Heavy => heavy ? heavy : heavy = Load("SLA/Fonts/FiraCondExtraBold");
        static Font Load(string path) { var f = Resources.Load<Font>(path); return f ? f : Font.CreateDynamicFontFromOSFont("Arial", 16); }
        public static bool Recording => HudRecorder.Recording;
        public static System.Action Click;

        // ---- textures made once: a rounded panel, its outline, a corner-tab panel ----
        const int T = 64, Rad = 12; const float LineW = 2.6f;
        static Texture2D Fill => fill ? fill : fill = Rounded(false, false);
        static Texture2D Outline => line ? line : line = Rounded(true, false);
        static Texture2D TabFill => tabFill ? tabFill : tabFill = Rounded(false, true);
        static Texture2D TabOutline => tabLine ? tabLine : tabLine = Rounded(true, true);
        static Texture2D Rounded(bool outline, bool tab)
        {
            var t = new Texture2D(T, T, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[T * T];
            for (int y = 0; y < T; y++)
                for (int x = 0; x < T; x++)
                {
                    float cx = Mathf.Clamp(x + .5f, Rad, T - Rad), cy = Mathf.Clamp(y + .5f, Rad, T - Rad);
                    float d = Rad - Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(cx, cy));
                    if (tab) { float cut = (T - 1 - x) + (T - 1 - y) - Rad * 1.1f; d = Mathf.Min(d, cut * .7071f); }
                    float a = outline ? Mathf.Clamp01(d + .5f) * Mathf.Clamp01(LineW - d + .5f) : Mathf.Clamp01(d + .5f);
                    px[y * T + x] = new Color(1, 1, 1, a);
                }
            t.SetPixels32(px); t.Apply(); return t;
        }

        /// <summary>A ring (for hold progress), drawn as an annulus texture filled by angle on the CPU once per tenth.</summary>
        public static Texture2D Ring(float frac)
        {
            const int N = 64;
            int step = Mathf.Clamp(Mathf.RoundToInt(frac * 40), 0, 40);
            if (_rings[step]) return _rings[step];
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[N * N];
            float lim = step / 40f * 360f;
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float dx = x + .5f - N / 2f, dy = y + .5f - N / 2f, d = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Repeat(Mathf.Atan2(dx, dy) * Mathf.Rad2Deg, 360f);
                float a = Mathf.Clamp01(d - 22f) * Mathf.Clamp01(30f - d);
                px[y * N + x] = new Color(1, 1, 1, ang <= lim ? a : a * .18f);
            }
            t.SetPixels32(px); t.Apply();
            return _rings[step] = t;
        }
        static readonly Texture2D[] _rings = new Texture2D[41];

        // ---- drawing (IMGUI on screen, a canvas when recording) ----
        public static void Box(Rect r, Color c)
        {
            if (Recording) { HudRecorder.Image(r, c, Texture2D.whiteTexture); return; }
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, c, 0, 0);
        }
        static void Sliced(Rect r, Color c, Texture2D t, float s)
        {
            if (Recording) { HudRecorder.Sliced(r, c, t, Rad + 2, s); return; }
            if (Event.current.type != EventType.Repaint) return;
            if (t == Fill || t == Outline)
            {
                if (c.a > 0)
                    GUI.DrawTexture(GUIUtility.AlignRectToDevice(r), Texture2D.whiteTexture, ScaleMode.StretchToFill,
                        true, 0, c, t == Outline ? LineW * s : 0, Rad * s);
                return;
            }
            var o = GUI.color; GUI.color = c; Nine(r, t, (Rad + 2) * s); GUI.color = o;
        }
        static void Nine(Rect r, Texture2D t, float b)
        {
            b = Mathf.Min(b, Mathf.Min(r.width, r.height) * .5f);
            float u = (Rad + 2) / (float)T;
            // Adjacent quads must use the same device-pixel edge at fractional HUD scales.
            var outer = GUIUtility.AlignRectToDevice(r);
            var center = GUIUtility.AlignRectToDevice(new Rect(r.x + b, r.y + b, r.width - 2 * b, r.height - 2 * b));
            float[] xs = { outer.x, center.x, center.xMax, outer.xMax };
            float[] ys = { outer.y, center.y, center.yMax, outer.yMax };
            float[] us = { 0, u, 1 - u, 1 }, vs = { 1, 1 - u, u, 0 };
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                {
                    var rr = new Rect(xs[i], ys[j], xs[i + 1] - xs[i], ys[j + 1] - ys[j]); if (rr.width <= 0 || rr.height <= 0) continue;
                    GUI.DrawTextureWithTexCoords(rr, t, new Rect(us[i], vs[j + 1], us[i + 1] - us[i], vs[j] - vs[j + 1]));
                }
        }
        /// <summary>The reference's panel: dark translucent, a thin light outline, rounded (tab: the top-right corner clipped).</summary>
        public static void Panel(Rect r, float s, bool tab = false, Color? fillC = null, Color? lineC = null)
        {
            Sliced(r, fillC ?? PanelBg, tab ? TabFill : Fill, s);
            Sliced(r, lineC ?? Line, tab ? TabOutline : Outline, s);
        }
        public static void Image(Rect r, Texture tex, Color c)
        {
            if (!tex) return;
            if (Recording) { HudRecorder.Image(r, c, tex); return; }
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(r, tex, ScaleMode.ScaleToFit, true, 0, c, 0, 0);
        }

        public static void Text(Rect r, string t, float size, Color c, TextAnchor a = TextAnchor.MiddleLeft, bool heavyFace = false, float shadow = 0, bool wrap = false)
        {
            if (string.IsNullOrEmpty(t)) return;
            var f = heavyFace ? Heavy : Bold; int fs = Mathf.Max(1, Mathf.RoundToInt(size));
            if (Recording)
            {
                if (shadow > 0) HudRecorder.Label(new Rect(r.x + shadow, r.y + shadow, r.width, r.height), t, fs, new Color(0, 0, 0, c.a * .6f), a, f, wrap);
                HudRecorder.Label(r, t, fs, c, a, f, wrap); return;
            }
            style ??= new GUIStyle();
            style.font = f; style.fontSize = fs; style.alignment = a; style.wordWrap = wrap; style.clipping = TextClipping.Overflow; style.richText = false; style.normal.textColor = Color.white;
            var o = GUI.color;
            if (shadow > 0) { GUI.color = new Color(0, 0, 0, c.a * .6f); GUI.Label(new Rect(r.x + shadow, r.y + shadow, r.width, r.height), t, style); }
            GUI.color = c; GUI.Label(r, t, style); GUI.color = o;
        }
        public static float Width(string t, float size, bool heavyFace = false)
        {
            if (Recording || Event.current == null) return t.Length * size * .5f;
            style ??= new GUIStyle(); style.font = heavyFace ? Heavy : Bold; style.fontSize = Mathf.RoundToInt(size); style.wordWrap = false;
            return style.CalcSize(new GUIContent(t)).x;
        }

        /// <summary>A key cap ("Q", "E", "ESC"); returns its width.</summary>
        public static float Key(float x, float y, string key, float s)
        {
            float h = 26 * s;
            float w = Mathf.Max(h, Width(key, 15 * s) + 12 * s);
            var r = new Rect(x, y, w, h);
            Sliced(r, White, Fill, s * .45f);
            Text(r, key, 15 * s, new Color(.06f, .06f, .07f), TextAnchor.MiddleCenter);
            return w;
        }

        /// <summary>A row of filled / empty segments, like the reference's bars.</summary>
        public static void Segments(Rect r, int n, float frac, Color on, float s)
        {
            float gap = 3 * s, w = (r.width - gap * (n - 1)) / n; int lit = Mathf.CeilToInt(Mathf.Clamp01(frac) * n - 1e-4f);
            for (int k = 0; k < n; k++)
            {
                var b = new Rect(r.x + k * (w + gap), r.y, w, r.height);
                if (k < lit) Box(b, on);
                else { Box(b, new Color(1, 1, 1, .1f)); Box(new Rect(b.x, b.y, b.width, 1.5f * s), new Color(1, 1, 1, .5f)); Box(new Rect(b.x, b.yMax - 1.5f * s, b.width, 1.5f * s), new Color(1, 1, 1, .5f)); Box(new Rect(b.x, b.y, 1.5f * s, b.height), new Color(1, 1, 1, .5f)); Box(new Rect(b.xMax - 1.5f * s, b.y, 1.5f * s, b.height), new Color(1, 1, 1, .5f)); }
            }
        }

        // ---- clickable things (title, terminal) ----
        public static Vector2 Mouse01 => new(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
        /// <summary>A screen button: outlined, lit under the mouse; true on the click.</summary>
        public static bool Button(Rect r, string label, float size, float s, Color line, Color fillC, bool enabled = true, Color? textC = null)
        {
            bool over = !Recording && enabled && r.Contains(Mouse01);
            Sliced(r, over ? Color.Lerp(fillC, line, .25f) : fillC, Fill, s);
            Sliced(r, enabled ? line : new Color(line.r, line.g, line.b, .35f), Outline, s);
            Text(r, label, size, enabled ? textC ?? ScreenText : new Color(1, 1, 1, .35f), TextAnchor.MiddleCenter, true);
            if (!Recording && enabled && Event.current.type == EventType.MouseUp && Event.current.button == 0 && r.Contains(Event.current.mousePosition)) { Event.current.Use(); Click?.Invoke(); return true; }
            return false;
        }
    }
}
