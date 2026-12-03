using SLA.Game;
using SLA.Net;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace SLA.UI
{
    /// <summary>
    /// Prints a founder's ID card (the card face on the badge, UV 0..1 from the forge) into a texture: the harbour
    /// company band, the portrait (or initials on the founder's body colour until it arrives, or offline), the name
    /// fitted to the card (long names shrink, then wrap to two lines, then end in an ellipsis), the role and how the
    /// identity was established, and a barcode from the player's id. Drawn the way HudRecorder draws the HUD offscreen
    /// (MoneyBin's HudPreview port): a uGUI canvas on a hidden camera, LabUi's Fira faces and colours.
    /// </summary>
    public static class BadgePrinter
    {
        public const int W = 288, H = 410;
        const int Layer = 29;
        public static int Printed { get; private set; }
        static readonly Color Orange = new(.98f, .47f, .12f), Ink = new(.1f, .11f, .13f), Paper = new(.96f, .95f, .92f);

        public static RenderTexture Print(Identity.Card card, Color32 body, Color32 polo, int playerId, RenderTexture into = null)
        {
            var rt = into && into.width == W ? into : new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { name = "badge " + playerId, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            var stage = new GameObject("Badge stage"); stage.transform.position = new Vector3(0, -800, 0);
            var cam = new GameObject("Badge camera").AddComponent<Camera>();
            cam.transform.SetParent(stage.transform, false);
            cam.enabled = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Paper;
            cam.cullingMask = 1 << Layer; cam.orthographic = true; cam.orthographicSize = 1; cam.nearClipPlane = .01f; cam.farClipPlane = 10;
            var data = cam.GetUniversalAdditionalCameraData(); data.renderPostProcessing = false; data.renderShadows = false; data.antialiasing = AntialiasingMode.None;
            var canvas = new GameObject("Badge canvas", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.gameObject.layer = Layer; canvas.transform.SetParent(stage.transform, false);
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 1;
            var scaler = canvas.gameObject.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            var prevActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt; cam.aspect = W / (float)H;
                var root = canvas.transform;
                // company band
                Rect(root, new Rect(0, 0, W, 64), Orange);
                Label(root, new Rect(14, 8, W - 28, 30), "SEA LEVEL AGREEMENT", 25, Color.white, TextAnchor.MiddleLeft, LabUi.Heavy);
                Label(root, new Rect(14, 37, W - 28, 20), "HARBOUR DRAINAGE  /  STAFF", 14, new Color(1, 1, 1, .85f), TextAnchor.MiddleLeft, LabUi.Bold);
                // the clip slot
                Rect(root, new Rect(W / 2 - 26, 70, 52, 8), new Color(.8f, .79f, .76f));
                // portrait (or initials on the body colour)
                var pr = new Rect(W / 2 - 78, 90, 156, 156);
                Rect(root, new Rect(pr.x - 3, pr.y - 3, pr.width + 6, pr.height + 6), Ink);
                if (card.Portrait) Image(root, pr, card.Portrait);
                else
                {
                    Rect(root, pr, body);
                    Label(root, pr, card.Initials, 72, Ink, TextAnchor.MiddleCenter, LabUi.Heavy);
                }
                // name: fitted (Text best fit from 34 down to 15 px, two lines at most)
                string name = Fit(card.Name, 60);
                var nameText = Label(root, new Rect(12, 254, W - 24, 70), name.ToUpperInvariant(), 34, Ink, TextAnchor.MiddleCenter, LabUi.Heavy);
                nameText.resizeTextForBestFit = true; nameText.resizeTextMinSize = 15; nameText.resizeTextMaxSize = 34;
                nameText.horizontalOverflow = HorizontalWrapMode.Wrap; nameText.verticalOverflow = VerticalWrapMode.Truncate; nameText.lineSpacing = .9f;
                // role strip in the polo colour
                Rect(root, new Rect(0, 328, W, 30), polo);
                Label(root, new Rect(12, 328, W - 24, 30), "FOUNDER  /  OPERATOR", 18, Color.white, TextAnchor.MiddleLeft, LabUi.Heavy);
                string how = card.Kind == IdKind.Steam ? "STEAM" : card.Kind == IdKind.Fixture ? "TEST ID" : "SESSION";
                Label(root, new Rect(12, 328, W - 24, 30), how, 14, new Color(1, 1, 1, .85f), TextAnchor.MiddleRight, LabUi.Bold);
                // barcode
                var rng = new System.Random(playerId * 977 + (card.Name ?? "").Length);
                float x = 16;
                while (x < W - 70)
                {
                    float w = rng.Next(1, 4) * 1.5f;
                    Rect(root, new Rect(x, 368, w, 30), Ink);
                    x += w + rng.Next(1, 3) * 1.5f;
                }
                Label(root, new Rect(W - 66, 368, 54, 30), "#" + (playerId + 1).ToString("00"), 18, Ink, TextAnchor.MiddleRight, LabUi.Heavy);
                Canvas.ForceUpdateCanvases();
                Capture.RenderOffscreen(cam, rt);
                Printed++;
            }
            finally
            {
                RenderTexture.active = prevActive;
                cam.targetTexture = null;
                Object.Destroy(stage);
            }
            return rt;
        }

        /// <summary>Very long names: cut at a word near the limit, with an ellipsis (the rest is fitted by size).</summary>
        public static string Fit(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "?";
            s = s.Trim();
            if (s.Length <= max) return s;
            int cut = s.LastIndexOf(' ', max - 1);
            if (cut < max / 2) cut = max - 1;
            return s.Substring(0, cut).TrimEnd() + "…";
        }

        static RectTransform El(Transform parent, Rect r)
        {
            var t = new GameObject("el", typeof(RectTransform)).GetComponent<RectTransform>();
            t.gameObject.layer = Layer; t.SetParent(parent, false);
            t.anchorMin = t.anchorMax = new Vector2(0, 1); t.pivot = new Vector2(0, 1);
            t.anchoredPosition = new Vector2(r.x, -r.y); t.sizeDelta = r.size;
            return t;
        }
        static void Rect(Transform p, Rect r, Color c) { var i = El(p, r).gameObject.AddComponent<RawImage>(); i.color = c; i.raycastTarget = false; }
        static void Image(Transform p, Rect r, Texture t) { var i = El(p, r).gameObject.AddComponent<RawImage>(); i.texture = t; i.raycastTarget = false; }
        static Text Label(Transform p, Rect r, string s, int size, Color c, TextAnchor a, Font f)
        {
            var t = El(p, r).gameObject.AddComponent<Text>();
            t.font = f; t.fontSize = size; t.color = c; t.alignment = a; t.text = s; t.supportRichText = false; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }
    }
}
