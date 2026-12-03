using SLA.Game;
using SLA.Net;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SLA.UI
{
    /// <summary>
    /// The wardrobe, on the title screen and in the pause menu: your founder live on a small stage (offscreen, the
    /// DogStudio way), the palettes, body and polo swatches, the hats (icons from the hat forge), the four expressions; in
    /// game also the voice settings and a mute per crewmate. Every pick applies at once: SlaGame.SetOutfit saves the
    /// profile and sends it to the host, the preview founder swaps colours and hat in place, and so does every other
    /// player's view of you. The preview talks with the voice you transmit (its only speech source), looks at you,
    /// blinks, wears your printed badge, and turns when dragged (scroll zooms to the face).
    /// A batch player draws no IMGUI: tests set <see cref="Live"/> to keep the stage running for HudRecorder captures.
    /// </summary>
    public sealed class WardrobePanel : MonoBehaviour
    {
        public static WardrobePanel I { get; private set; }
        public static bool Live;
        const int Layer = 30, RW = 440, RH = 600;
        static readonly Vector3 StagePos = new(0, 700, 0);   // far above the harbour (no water, no marks, no shadows cascade)
        Transform _stage; Camera _cam; FounderActor _actor; RenderTexture _rt, _card; string _cardKey;
        float _yaw = -18f, _zoom; int _shown = -9; Expr _expr;
        static readonly string[] ExprNames = { "DEADPAN", "PLEASED", "SUSPICIOUS", "PANIC" };
        public FounderActor Actor => _actor;
        public int Renders { get; private set; }
        public int Picks { get; private set; }

        public static WardrobePanel Ensure()
        {
            if (I) return I;
            I = new GameObject("SLA Wardrobe").AddComponent<WardrobePanel>();
            DontDestroyOnLoad(I.gameObject);
            return I;
        }

        void Build()
        {
            _stage = new GameObject("Wardrobe stage").transform;
            _stage.SetParent(transform, false); _stage.position = StagePos;
            _actor = FounderActor.Spawn(_stage, 7, "Wardrobe founder");
            if (!_actor) return;
            _actor.SetLayer(Layer);
            _cam = new GameObject("Wardrobe camera").AddComponent<Camera>(); _cam.enabled = false;
            _cam.transform.SetParent(_stage, false);
            _cam.clearFlags = CameraClearFlags.SolidColor; _cam.backgroundColor = new Color(.06f, .12f, .14f);
            _cam.cullingMask = 1 << Layer; _cam.fieldOfView = 26; _cam.nearClipPlane = .05f; _cam.farClipPlane = 20;
            var data = _cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true; data.renderShadows = false; data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            void Lamp(string n, Vector3 at, float intensity, Color c)
            {
                var l = new GameObject(n).AddComponent<Light>(); l.type = LightType.Point; l.range = 12; l.intensity = intensity; l.color = c;
                l.cullingMask = 1 << Layer; l.shadows = LightShadows.None; l.transform.SetParent(_stage, false); l.transform.localPosition = at;
            }
            Lamp("Wardrobe key", new Vector3(1.6f, 2.6f, 2.4f), 7f, new Color(1f, .95f, .88f));
            Lamp("Wardrobe fill", new Vector3(-2.2f, 1.4f, 1.8f), 3f, new Color(.7f, .85f, 1f));
            Lamp("Wardrobe rim", new Vector3(0.4f, 2.4f, -2.2f), 5f, new Color(1f, .8f, .6f));
            _rt = new RenderTexture(RW, RH, 24, RenderTextureFormat.ARGB32) { name = "Wardrobe preview" };
        }

        void LateUpdate()
        {
            if (!Live && Time.frameCount - _shown > 2) return;
            if (!_stage) Build();
            if (!_actor) return;
            var main = Camera.main;
            if (main && (main.cullingMask & (1 << Layer)) != 0) main.cullingMask &= ~(1 << Layer);   // the stage is never in the game's view

            var o = Wardrobe.Sanitise(Session.LocalLook);
            _actor.SetOutfit(o);
            var G = SlaGame.I;
            if (G && G.Playing && G.Player) _expr = (Expr)G.Player.Emote;
            _actor.Expression = _expr;
            if (VoiceChat.Speech(Session.Self, out float lv, out float br)) _actor.Speak(lv, br);   // your transmitted voice, nothing else

            // the printed badge, as your crew sees it
            sbyte me = Session.Online ? Session.Self : (sbyte)0;
            var card = Identity.For(me);
            string key = card.Key + "|" + o;
            if (key != _cardKey) { _cardKey = key; _card = BadgePrinter.Print(card, o.Body, o.Polo, me, _card); _actor.SetCard(_card); }

            float dist = Mathf.Lerp(4.7f, 1.55f, _zoom), aimY = Mathf.Lerp(1.0f, 1.62f, _zoom);
            _cam.transform.localPosition = new Vector3(0, Mathf.Lerp(1.15f, 1.7f, _zoom), dist);
            _cam.transform.LookAt(StagePos + new Vector3(0, aimY, 0));
            _actor.transform.localRotation = Quaternion.Euler(0, _yaw, 0);
            _actor.Attend(_cam.transform.position, "viewer", 1);
            _actor.Tick(Time.unscaledDeltaTime);
            Capture.RenderOffscreen(_cam, _rt);
            Renders++;
        }

        /// <summary>Apply a pick: saved, replicated, previewed.</summary>
        void Apply(Outfit o)
        {
            Picks++;
            var G = SlaGame.I;
            if (G) G.SetOutfit(o);
            else { o = Wardrobe.Sanitise(o); Wardrobe.Save(o); Session.SetLocalLook(o); }
        }

        public static float Height(bool inGame) => inGame ? 640 : 486;

        /// <summary>The panel at p (width 520 x Height, scaled by s).</summary>
        public static void Draw(Rect p, float s, bool inGame) => Ensure().DrawPanel(p, s, inGame);

        void DrawPanel(Rect p, float s, bool inGame)
        {
            _shown = Time.frameCount;
            LabUi.Panel(p, s, true);
            LabUi.Text(new Rect(p.x + 18 * s, p.y + 10 * s, p.width - 36 * s, 38 * s), "YOUR FOUNDER", 28 * s, LabUi.White, TextAnchor.MiddleLeft, true);
            var o = Wardrobe.Sanitise(Session.LocalLook);

            // ---- the preview (drag to turn, scroll to zoom)
            var pv = new Rect(p.x + 16 * s, p.y + 56 * s, 220 * s, 300 * s);
            LabUi.Box(pv, new Color(0, 0, 0, .35f));
            if (_rt && Renders > 0) LabUi.Image(pv, _rt, Color.white);
            else LabUi.Text(pv, "…", 30 * s, LabUi.Dim, TextAnchor.MiddleCenter);
            var e = Event.current;
            if (!LabUi.Recording && e != null && pv.Contains(e.mousePosition))
            {
                if (e.type == EventType.MouseDrag) { _yaw -= e.delta.x * 0.6f; e.Use(); }
                else if (e.type == EventType.ScrollWheel) { _zoom = Mathf.Clamp01(_zoom - e.delta.y * 0.08f); e.Use(); }
            }
            LabUi.Text(new Rect(pv.x, pv.yMax + 2 * s, pv.width, 20 * s), "DRAG TO TURN · SCROLL TO ZOOM", 13 * s, LabUi.Dim, TextAnchor.MiddleCenter);

            // ---- expressions (in game: keys 1-4; the crew sees them)
            for (int i = 0; i < 4; i++)
            {
                var r = new Rect(pv.x + (i % 2) * 112 * s, pv.yMax + 26 * s + (i / 2) * 40 * s, 108 * s, 34 * s);
                var cur = (int)_expr;
                if (LabUi.Button(r, (inGame ? (i + 1) + " " : "") + ExprNames[i], 15 * s, s, i == cur ? LabUi.Gold : LabUi.Line, i == cur ? new Color(1, .8f, .3f, .18f) : new Color(0, 0, 0, .3f), true, LabUi.White))
                {
                    _expr = (Expr)i;
                    var G = SlaGame.I;
                    if (G && G.Playing && G.Player) G.Player.Emote = (byte)i;
                }
            }

            // ---- palettes
            float x = p.x + 252 * s, w = p.width - 268 * s, y = p.y + 56 * s;
            LabUi.Text(new Rect(x, y, w, 22 * s), "PALETTE", 16 * s, LabUi.Dim); y += 24 * s;
            for (int i = 0; i < Wardrobe.Palettes.Count; i++)
            {
                var pd = Wardrobe.Palettes[i];
                var r = new Rect(x + (i % 2) * (w / 2 + 2 * s), y + (i / 2) * 48 * s, w / 2 - 2 * s, 44 * s);
                var pal = Wardrobe.FromPalette(i, o.Hat);
                bool on = o.Body.Equals(pal.Body) && o.Polo.Equals(pal.Polo);
                if (LabUi.Button(r, "", 14 * s, s, on ? LabUi.Gold : LabUi.Line, new Color(0, 0, 0, .3f), true)) Apply(pal);
                LabUi.Box(new Rect(r.x + 8 * s, r.y + 8 * s, 14 * s, 28 * s), pal.Body);
                LabUi.Box(new Rect(r.x + 24 * s, r.y + 8 * s, 14 * s, 28 * s), pal.Polo);
                LabUi.Text(new Rect(r.x + 44 * s, r.y, r.width - 48 * s, r.height), pd.name, 13 * s, LabUi.White, TextAnchor.MiddleLeft, true);
            }
            y += 100 * s;

            // ---- body and polo
            Swatches(ref y, x, w, s, "BODY", Wardrobe.BodySwatches, o.Body, c => { var n = o; n.Body = c; Apply(n); });
            Swatches(ref y, x, w, s, "POLO", Wardrobe.PoloSwatches, o.Polo, c => { var n = o; n.Polo = c; Apply(n); });

            // ---- hats
            LabUi.Text(new Rect(x, y, w, 22 * s), "HAT", 16 * s, LabUi.Dim); y += 24 * s;
            int nh = Wardrobe.Hats.Count;
            float hw = (w - (nh - 1) * 6 * s) / nh;
            for (int i = 0; i < nh; i++)
            {
                var h = Wardrobe.Hats[i];
                var r = new Rect(x + i * (hw + 6 * s), y, hw, hw);
                bool on = Wardrobe.Hat(o.Hat).id == h.id;
                if (LabUi.Button(r, "", 14 * s, s, on ? LabUi.Gold : LabUi.Line, new Color(0, 0, 0, .3f), true)) { var n = o; n.Hat = h.id; Apply(n); }
                var icon = Icon(h.icon);
                if (icon) LabUi.Image(new Rect(r.x + 3 * s, r.y + 3 * s, r.width - 6 * s, r.height - 6 * s), icon, Color.white);
                LabUi.Text(new Rect(r.x - 4 * s, r.yMax + 2 * s, r.width + 8 * s, 18 * s), h.name, 12 * s, on ? LabUi.Gold : LabUi.Dim, TextAnchor.MiddleCenter, true);
            }
            y += hw + 24 * s;
            LabUi.Text(new Rect(x, y, w, 20 * s), inGame ? "SAVED · YOUR CREW SEES IT NOW" : "SAVED TO YOUR PROFILE", 13 * s, LabUi.Dim);

            if (inGame) Voice(new Rect(p.x + 16 * s, p.y + 470 * s, p.width - 32 * s, 160 * s), s);
        }

        void Swatches(ref float y, float x, float w, float s, string label, System.Collections.Generic.List<Color32> sw, Color32 cur, System.Action<Color32> pick)
        {
            LabUi.Text(new Rect(x, y, w, 22 * s), label, 16 * s, LabUi.Dim); y += 24 * s;
            float sz = (w - (sw.Count - 1) * 4 * s) / sw.Count;
            for (int i = 0; i < sw.Count; i++)
            {
                var r = new Rect(x + i * (sz + 4 * s), y, sz, sz);
                bool on = sw[i].Equals(cur);
                if (on) LabUi.Box(new Rect(r.x - 2 * s, r.y - 2 * s, r.width + 4 * s, r.height + 4 * s), LabUi.Gold);
                LabUi.Box(r, sw[i]);
                if (!LabUi.Recording && Event.current != null && Event.current.type == EventType.MouseUp && Event.current.button == 0 && r.Contains(Event.current.mousePosition))
                {
                    Event.current.Use(); LabUi.Click?.Invoke(); pick(sw[i]);
                }
            }
            y += sz + 12 * s;
        }

        // ---- in game: the mic and who you hear
        void Voice(Rect r, float s)
        {
            LabUi.Box(new Rect(r.x, r.y - 6 * s, r.width, 1.5f * s), new Color(1, 1, 1, .25f));
            LabUi.Text(new Rect(r.x, r.y, 200 * s, 24 * s), "VOICE", 16 * s, LabUi.Dim);
            string[] modes = { "PUSH TO TALK [V]", "OPEN MIC", "MIC OFF" };
            float bw = (r.width - 8 * s) / 3;
            for (int i = 0; i < 3; i++)
                if (LabUi.Button(new Rect(r.x + i * (bw + 4 * s), r.y + 26 * s, bw, 34 * s), modes[i], 14 * s, s, (int)VoiceChat.MicMode == i ? LabUi.Gold : LabUi.Line, new Color(0, 0, 0, .3f), true, LabUi.White))
                { VoiceChat.MicMode = (VoiceChat.Mode)i; VoiceChat.SaveSettings(); }
            LabUi.Text(new Rect(r.x, r.y + 66 * s, 200 * s, 28 * s), $"CREW VOLUME {VoiceChat.Volume * 100:0}%", 15 * s, LabUi.White);
            if (LabUi.Button(new Rect(r.x + 200 * s, r.y + 66 * s, 50 * s, 28 * s), "−", 20 * s, s, LabUi.Line, new Color(0, 0, 0, .3f), true, LabUi.White)) { VoiceChat.Volume = Mathf.Max(0, VoiceChat.Volume - .1f); VoiceChat.SaveSettings(); }
            if (LabUi.Button(new Rect(r.x + 254 * s, r.y + 66 * s, 50 * s, 28 * s), "+", 20 * s, s, LabUi.Line, new Color(0, 0, 0, .3f), true, LabUi.White)) { VoiceChat.Volume = Mathf.Min(2, VoiceChat.Volume + .1f); VoiceChat.SaveSettings(); }
            float x = r.x, y = r.y + 100 * s;
            foreach (var kv in Session.Peers)
            {
                if (kv.Key == Session.Self || !kv.Value.Here) continue;
                bool muted = VoiceChat.IsMuted(kv.Key);
                var b = new Rect(x, y, 158 * s, 28 * s);
                if (b.xMax > r.xMax) { x = r.x; y += 32 * s; b = new Rect(x, y, 158 * s, 28 * s); }
                string n = SlaGame.I ? SlaGame.I.NameOf(kv.Key) : kv.Value.Name;
                if (n.Length > 13) n = n.Substring(0, 12) + "…";
                if (LabUi.Button(b, (muted ? "MUTED · " : "") + n.ToUpperInvariant(), 13 * s, s, muted ? LabUi.Red : LabUi.Line, new Color(0, 0, 0, .3f), true, LabUi.White))
                    VoiceChat.SetMuted(kv.Key, !muted);
                x += 162 * s;
            }
        }

        static readonly System.Collections.Generic.Dictionary<string, Texture2D> _icons = new();
        static Texture2D Icon(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (!_icons.TryGetValue(path, out var t)) _icons[path] = t = Resources.Load<Texture2D>(path);
            return t;
        }
    }
}
