using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace SLA.UI
{
    /// <summary>
    /// Ported 2026-12-02 from MoneyBin Assets/MoneyBin/Scripts/Runtime/HudPreview.cs. A hidden batch-mode player never
    /// presents IMGUI, so a capture replays the HUD's LabUi draw calls onto a temporary screen-space canvas and renders
    /// it with the scene through <see cref="Capture.RenderOffscreen"/> (post and grading included).
    /// </summary>
    public static class HudRecorder
    {
        public static bool Recording { get; private set; }
        static Canvas canvas;
        static Camera camera;
        static Transform parent;
        static readonly Dictionary<Texture2D, Sprite> sliced = new();

        static void BeginFrame(Camera main, int w, int h)
        {
            camera = new GameObject("Offscreen HUD camera").AddComponent<Camera>();
            camera.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
            camera.CopyFrom(main); camera.enabled = false; camera.cullingMask = main.cullingMask | (1 << 5);
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            camera.GetUniversalAdditionalCameraData().antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            canvas = new GameObject("Offscreen HUD", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.gameObject.layer = 5; canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera;
            canvas.planeDistance = camera.nearClipPlane + .01f;
            parent = canvas.transform;
            Recording = true;
        }

        static RectTransform Element(Rect r)
        {
            var t = new GameObject("HUD element", typeof(RectTransform)).GetComponent<RectTransform>();
            t.gameObject.layer = 5; t.SetParent(parent, false); t.anchorMin = t.anchorMax = new Vector2(0, 1);
            t.pivot = new Vector2(0, 1); t.anchoredPosition = new Vector2(r.x, -r.y); t.sizeDelta = r.size;
            return t;
        }
        public static void Image(Rect r, Color c, Texture texture)
        {
            if (!Recording) return;
            var image = Element(r).gameObject.AddComponent<RawImage>(); image.texture = texture; image.color = c; image.raycastTarget = false;
        }
        public static void Sliced(Rect r, Color c, Texture2D texture, float border, float scale)
        {
            if (!Recording) return;
            if (!sliced.TryGetValue(texture, out var sprite) || !sprite)
                sliced[texture] = sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            var image = Element(r).gameObject.AddComponent<Image>(); image.sprite = sprite; image.type = UnityEngine.UI.Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1 / Mathf.Max(.05f, scale); image.color = c; image.raycastTarget = false;
        }
        public static void Label(Rect r, string text, int size, Color c, TextAnchor anchor, Font font, bool wrap)
        {
            if (!Recording) return;
            var label = Element(r).gameObject.AddComponent<Text>();
            label.font = font; label.fontSize = size; label.alignment = anchor; label.color = c; label.text = text;
            label.supportRichText = false; label.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow; label.raycastTarget = false;
        }

        /// <summary>The scene from <paramref name="main"/> with the HUD drawn by <paramref name="draw"/> on top, saved as name.png.</summary>
        public static float Save(Camera main, string name, System.Action draw, int w = 1920, int h = 1080)
        {
            BeginFrame(main, w, h);
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var active = RenderTexture.active;
            float lum = 0;
            try
            {
                HudScreen.Override = new Vector2(w, h);
                draw(); Recording = false;
                camera.targetTexture = rt; camera.aspect = w / (float)h;
                var scaler = canvas.gameObject.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                Canvas.ForceUpdateCanvases();
                Capture.RenderOffscreen(camera, rt);
                lum = Capture.SavePng(rt, name);
            }
            finally
            {
                HudScreen.Override = null;
                RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(canvas.gameObject); Object.Destroy(camera.gameObject); Recording = false;
            }
            return lum;
        }
    }

    /// <summary>Screen size for HUD layout: the real screen, or the capture's size while recording.</summary>
    public static class HudScreen
    {
        public static Vector2? Override;
        public static float W => Override?.x ?? Screen.width;
        public static float H => Override?.y ?? Screen.height;
    }
}
