using System.Collections.Generic;
using SLA.Net;
using SLA.Sim;
using UnityEngine;

namespace SLA.UI
{
    // Draw once at design resolution. The recorder and the live HUD both use these same marks.
    static class PencilHud
    {
        static readonly Dictionary<(int, int, bool), Texture2D> Frames = new();
        static readonly Dictionary<int, Texture2D> Icons = new();
        static readonly Color Ink = new(.97f, .97f, .91f);
        static readonly Color Wash = new(.025f, .072f, .076f);

        public static void Frame(Rect r, float s, bool emphasized = false)
        {
            int w = Mathf.Max(12, Mathf.RoundToInt(r.width / s)), h = Mathf.Max(12, Mathf.RoundToInt(r.height / s));
            if (!Frames.TryGetValue((w, h, emphasized), out var tex))
            {
                var pixels = new Color32[w * h];
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Soft pencil pressure, an uneven hand and a second short pass at the corners.
                    float px = x + .5f + .76f * Mathf.Sin(y * .091f + w) + .36f * Mathf.Sin(y * .24f);
                    float py = y + .5f + .9f * Mathf.Sin(x * .067f + h) + .32f * Mathf.Sin(x * .21f);
                    float dx = Mathf.Abs(px - w * .5f) - w * .5f + 7;
                    float dy = Mathf.Abs(py - h * .5f) - h * .5f + 7;
                    float d = new Vector2(Mathf.Max(dx, 0), Mathf.Max(dy, 0)).magnitude + Mathf.Min(Mathf.Max(dx, dy), 0) - 4;
                    float grain = Mathf.Repeat(x * .7548777f + y * .56984f, 1);
                    float width = (emphasized ? 2.15f : 1.2f) + .3f * Mathf.Sin((x + y) * .17f);
                    float stroke = Mathf.Clamp01(width + .45f - Mathf.Abs(d)) * (.82f + .18f * grain);
                    Color c = Color.Lerp(Wash, Ink, stroke);
                    c.a = Mathf.Max(stroke, (emphasized ? .55f : .38f) * Mathf.Clamp01(-d));
                    pixels[y * w + x] = c;
                }
                Frames[(w, h, emphasized)] = tex = Texture(w, h, pixels);
            }
            LabUi.Image(r, tex, Color.white);
        }

        public static void Item(Rect r, int item)
        {
            if (!Icons.TryGetValue(item, out var tex))
            {
                const int n = 64;
                var pixels = new Color32[n * n];
                Color ochre = new(.94f, .66f, .30f), blue = new(.55f, .84f, .85f);
                // Small isometric silhouettes with just enough interior detail to tell similar gear apart.
                void Stroke(Color c, params int[] coords)
                {
                    for (int j = 2; j < coords.Length; j += 2)
                    {
                        Vector2 a = new(coords[j-2], coords[j-1]), b = new(coords[j], coords[j+1]);
                        Vector2 ab = b - a;
                        for (int y = Mathf.Max(0, (int)Mathf.Min(a.y,b.y)-2); y < Mathf.Min(n, Mathf.Max(a.y,b.y)+3); y++)
                        for (int x = Mathf.Max(0, (int)Mathf.Min(a.x,b.x)-2); x < Mathf.Min(n, Mathf.Max(a.x,b.x)+3); x++)
                        {
                            Vector2 p = new(x, y);
                            float d = Vector2.Distance(p, a + ab * Mathf.Clamp01(Vector2.Dot(p-a, ab) / ab.sqrMagnitude));
                            float alpha = Mathf.Clamp01(2.05f - d);
                            int i = y * n + x;
                            if (alpha > pixels[i].a / 255f) { var ink = c; ink.a = alpha; pixels[i] = ink; }
                        }
                    }
                }
                switch (item)
                {
                    case (int)HardwareKind.Table:
                        Stroke(ochre, 5,36, 36,44, 58,36, 26,26, 5,36);
                        Stroke(Ink, 8,35, 8,20); Stroke(Ink, 26,25, 26,11); Stroke(Ink, 55,35, 55,20);
                        break;
                    case (int)HardwareKind.Laptop:
                        Stroke(blue, 13,31, 12,51, 45,45, 46,26, 13,31);
                        Stroke(Ink, 13,31, 5,22, 38,15, 47,25); Stroke(blue, 16,26, 39,22);
                        break;
                    case (int)HardwareKind.Computer:
                        Stroke(blue, 7,28, 7,48, 41,45, 41,25, 7,28); Stroke(Ink, 24,26, 24,19, 16,18, 33,17);
                        Stroke(ochre, 46,17, 47,42, 57,43, 56,19, 46,17);
                        break;
                    case (int)HardwareKind.Rack:
                        Stroke(blue, 17,11, 17,49, 39,54, 49,49, 48,13, 26,8, 17,11);
                        Stroke(Ink, 18,49, 26,45, 49,49); Stroke(Ink, 26,45, 26,9);
                        for (int y = 19; y < 44; y += 7) Stroke(ochre, 31,y, 43,y+2);
                        break;
                    case DataCenter.IntakeCrate:
                        Stroke(ochre, 9,40, 35,48, 55,39, 54,19, 30,12, 9,21, 9,40, 31,31, 55,39);
                        Stroke(Ink, 31,31, 30,12); Stroke(ochre, 12,37, 26,18);
                        break;
                    case SalvageInventory.HotbarOffset + SalvageInventory.Planks:
                        Stroke(ochre, 7,25, 45,49, 56,45, 18,21, 7,25);
                        Stroke(ochre, 7,18, 45,42, 56,38, 18,14, 7,18);
                        break;
                    case SalvageInventory.HotbarOffset + SalvageInventory.Tape:
                        Stroke(ochre, 12,24, 10,38, 21,47, 42,46, 53,36, 51,24, 40,16, 22,16, 12,24);
                        Stroke(Ink, 23,29, 23,36, 32,40, 41,35, 40,28, 31,25, 23,29);
                        break;
                    default:
                        Stroke(blue, 5,36, 37,47, 57,37, 56,26, 26,16, 6,25, 5,36, 26,26, 57,37);
                        Stroke(ochre, 30,23, 45,28); Stroke(Ink, 50,30, 52,31);
                        break;
                }
                Icons[item] = tex = Texture(n, n, pixels);
            }
            LabUi.Image(r, tex, Color.white);
        }

        static Texture2D Texture(int w, int h, Color32[] pixels)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(pixels); tex.Apply(false, true);
            return tex;
        }
    }
}
