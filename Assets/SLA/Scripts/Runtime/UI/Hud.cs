using System.Collections.Generic;
using SLA.Game;
using SLA.Net;
using SLA.Sim;
using UnityEngine;

namespace SLA.UI
{
    /// <summary>
    /// The screen (Docs/ART_UI_TOOLING.md "UI"): MoneyBin's Lab treatment through <see cref="LabUi"/>. Title, in-game HUD
    /// (work order, balance, tip line, banner, key-cap prompt with hold ring, tool panel, crosshair, crew tags, toasts),
    /// the green CRT terminal (contracts, shop, samples, crew), pause, the finale line and the result card. Everything a
    /// capture needs is drawn by <see cref="Draw"/>, which the HUD recorder replays offscreen.
    /// </summary>
    public sealed partial class Hud : MonoBehaviour
    {
        SlaGame G => SlaGame.I;
        public static bool Hidden;
        float S => HudScreen.H / 1080f;

        // balance count-up (MoneyBin LabHud pattern)
        float _countFrom, _countTo, _countAt = -9; int _lastMoney = int.MinValue; string _popLabel; int _pop; float _popAt = -9;
        readonly List<(string text, Color c, float at)> _toasts = new();
        public int Tab;            // terminal tab: 0 contracts, 1 shop, 2 samples, 3 crew
        public string NameField, IpField;
        bool _resultSeen;

        void Awake()
        {
            NameField = Session.LocalName;
            IpField = Args.Automated ? "127.0.0.1" : PlayerPrefs.GetString("sla.ip", "127.0.0.1");
        }

        public void Toast(string text, Color? c = null)
        {
            if (string.IsNullOrEmpty(text)) return;
            _toasts.Add((text, c ?? LabUi.White, Time.unscaledTime));
            if (_toasts.Count > 6) _toasts.RemoveAt(0);
        }

        public void Money(int delta, string why)
        {
            if (why == _popLabel && Time.unscaledTime - _popAt < 1.6f) _pop += delta; else { _popLabel = why; _pop = delta; }
            _popAt = Time.unscaledTime;
        }

        void Update()
        {
            // eased here, not in OnGUI: batch captures replay the HUD once per shot, so a draw-time ease would never rise
            var me = G != null ? G.Player : null;
            _present = Mathf.MoveTowards(_present, me != null && me.Presenting ? 1 : 0, Time.unscaledDeltaTime * 5f);
            DogStudio.Pump();   // the terminal's sample portraits OnGUI asked for: rendered here, outside the frame
            if (me != null && _present > 0.001f)   // the card in your hand, printed here: OnGUI runs inside the frame in a window
            {
                var o = Session.LocalLook;
                var card = Identity.For(G.Me);
                string key = card.Key + "|" + o;
                if (key != _myCardKey || !_myCard) { _myCardKey = key; _myCard = BadgePrinter.Print(card, o.Body, o.Polo, G.Me, _myCard); }
            }
            if (G == null || !G.Playing || G.W.Racks == null) return;
            int m = G.W.Money;
            if (_lastMoney == int.MinValue) { _lastMoney = m; _countFrom = _countTo = m; }
            if (m != _lastMoney) { _countFrom = Shown; _countTo = m; _countAt = Time.unscaledTime; _lastMoney = m; }
            while (_publicPrompts.Count > 0 && Time.unscaledTime - _publicPrompts[0].at > 5.2f) _publicPrompts.RemoveAt(0);
            if (Input.GetKeyDown(KeyCode.F1) && !Args.Automated) Hidden = !Hidden;
        }
        float Shown => Mathf.Lerp(_countFrom, _countTo, Out((Time.unscaledTime - _countAt) / .55f));
        static float Out(float t) { t = Mathf.Clamp01(t); return 1 - (1 - t) * (1 - t); }

        void OnGUI()
        {
            if (G == null || HudRecorder.Recording) return;
            GUI.depth = -10;
            Draw();
        }

        public void Draw()
        {
            if (!G.Playing) { Title(); return; }
            if (G.W.Racks == null) { Joining(); return; }
            if (G.ArrivalFade > 0)
            {
                var screen = new Rect(0, 0, HudScreen.W, HudScreen.H);
                LabUi.Box(screen, new Color(.02f, .05f, .07f, G.ArrivalFade));
                LabUi.Text(screen, "OPEN OCEAN", 40 * S, new Color(.97f, .97f, .95f, G.ArrivalFade), TextAnchor.MiddleCenter, true);
                return;
            }
            if (G.PostTuning && !G.FinaleCamera) { PostPreview(); return; }
            if (SLA.World.Look.UnderwaterTint > 0.01f) LabUi.Box(new Rect(0, 0, HudScreen.W, HudScreen.H), new Color(0.05f, 0.25f, 0.27f, SLA.World.Look.UnderwaterTint * 0.6f));
            if (Hidden) return;
            if (G.RepairOpen) { RepairGame(); DrawRaidHit(); return; }
            if (G.FinaleCamera) { Finale(); return; }
            if (G.LaptopOpen) { Laptop(); DrawRaidHit(); return; }
            if (G.BarrelOpen) { Barrel(); DrawRaidHit(); return; }
            if (G.TerminalOpen) { Terminal(); SubscriberFeedback(true); DrawRaidHit(); return; }
            DrawPublicPrompts();
            if (Startup.Plant(G.W) && !Startup.AtSea(G.W)) WorkOrder();
            Balance(); Tip(); Prompt(); ToolPanel(); Crosshair(); Tags(); Toasts(); Crew(); MyBadge(); Hotbar(); SubscriberFeedback(); RaidStatus();
            if (G.W.Phase == 2 && !_resultSeen) Result();
            if (G.Paused) Pause();
            DrawRaidHit();
        }

        // ================================================================ your badge, held out (first person)
        RenderTexture _myCard; string _myCardKey; float _present;
        /// <summary>Holding B: your own printed card comes up into view, the way the crew sees it on your founder.</summary>
        void MyBadge()
        {
            if (G.Player == null || _present <= 0.001f || !_myCard) return;   // (printed in Update)
            float s = S, W = HudScreen.W, H = HudScreen.H;
            float e = 1 - (1 - _present) * (1 - _present);
            float cw = 200 * s, ch = cw * BadgePrinter.H / BadgePrinter.W;
            var r = new Rect(W * .5f + 150 * s, H - (ch * .92f + 55 * s) * e - 10 * s + (1 - e) * 40 * s, cw, ch);
            LabUi.Box(new Rect(r.x + 6 * s, r.y + 8 * s, r.width, r.height), new Color(0, 0, 0, .35f));
            LabUi.Box(new Rect(r.x - 3 * s, r.y - 3 * s, r.width + 6 * s, r.height + 6 * s), new Color(.12f, .13f, .15f));
            LabUi.Image(r, _myCard, Color.white);
        }

        // ================================================================ title

        void Title()
        {
            float s = S, W = HudScreen.W, H = HudScreen.H;
            LabUi.Box(new Rect(0, 0, W, H), new Color(0.01f, 0.05f, 0.06f, 0.55f));
            LabUi.Text(new Rect(0, H * .16f, W, 110 * s), "SEA LEVEL AGREEMENT", 92 * s, LabUi.White, TextAnchor.MiddleCenter, true, 4 * s);
            LabUi.Text(new Rect(0, H * .16f + 104 * s, W, 36 * s), "COOL THE DOG RACKS. DRAIN THE HARBOUR. NOBODY ASKED WHY.", 24 * s, LabUi.Gold, TextAnchor.MiddleCenter, false, 2 * s);
            bool wardrobe = FounderActor.Available;
            var p = new Rect(wardrobe ? W * .5f - 540 * s : W * .5f - 260 * s, H * .37f, 520 * s, 380 * s);
            if (wardrobe) WardrobePanel.Draw(new Rect(W * .5f + 20 * s, H * .37f, 520 * s, WardrobePanel.Height(false) * s), s, false);
            LabUi.Panel(p, s, true);
            float y = p.y + 22 * s;
            LabUi.Text(new Rect(p.x + 24 * s, y, 200 * s, 30 * s), "YOUR NAME", 18 * s, LabUi.Dim); y += 30 * s;
            if (!LabUi.Recording) NameField = GUI.TextField(new Rect(p.x + 24 * s, y, p.width - 48 * s, 34 * s), NameField ?? "", 16, Field(s));
            y += 50 * s;
            if (LabUi.Button(new Rect(p.x + 24 * s, y, p.width - 48 * s, 48 * s), "PLAY SOLO", 26 * s, s, LabUi.Line, new Color(0, 0, 0, .3f), true, LabUi.White)) G.StartSolo(false);
            y += 58 * s;
            if (LabUi.Button(new Rect(p.x + 24 * s, y, (p.width - 58 * s) / 2, 48 * s), "HOST CO-OP", 24 * s, s, LabUi.Line, new Color(0, 0, 0, .3f), true, LabUi.White)) G.StartHost(false);
            if (LabUi.Button(new Rect(p.x + 34 * s + (p.width - 58 * s) / 2, y, (p.width - 58 * s) / 2, 48 * s), "CONTINUE", 24 * s, s, LabUi.Line, new Color(0, 0, 0, .3f), SaveGame.Exists, LabUi.White)) G.StartHost(true);
            y += 66 * s;
            LabUi.Text(new Rect(p.x + 24 * s, y, 300 * s, 26 * s), "JOIN A FRIEND (IP ADDRESS)", 18 * s, LabUi.Dim); y += 28 * s;
            if (!LabUi.Recording) IpField = GUI.TextField(new Rect(p.x + 24 * s, y, p.width - 180 * s, 40 * s), IpField ?? "", 40, Field(s));
            if (LabUi.Button(new Rect(p.xMax - 148 * s, y, 124 * s, 40 * s), "JOIN", 22 * s, s, LabUi.Line, new Color(0, 0, 0, .3f), true, LabUi.White)) G.Join(IpField);
            y += 54 * s;
            LabUi.Text(new Rect(p.x, y, p.width, 24 * s), $"LAN OR DIRECT IP · TCP PORT {Session.I?.Port ?? Session.DefaultPort} · UP TO {Session.MaxPlayers} CREW", 15 * s, LabUi.Dim, TextAnchor.MiddleCenter);
            if (!string.IsNullOrEmpty(G.Status))
                LabUi.Text(new Rect(0, p.yMax + 18 * s, W, 30 * s), G.Status, 20 * s, LabUi.Red, TextAnchor.MiddleCenter, true, 2 * s);
            LabUi.Text(new Rect(0, H - 61 * s, W - 20 * s, 24 * s), "WASD MOVE · SHIFT RUN · SPACE JUMP · E USE · Q REEL IN · G DROP · RMB THROW · F PING · HOLD R WINCH", 15 * s, LabUi.Dim, TextAnchor.MiddleCenter);
            LabUi.Text(new Rect(0, H - 40 * s, W - 20 * s, 24 * s), "1–5 HOTBAR · ALT+1–4 EXPRESSIONS · HOLD B BADGE · V TALK · F8 LIVE POST · ESC MENU", 15 * s, LabUi.Dim, TextAnchor.MiddleCenter);
        }

        GUIStyle _field;
        GUIStyle Field(float s)
        {
            _field ??= new GUIStyle(GUI.skin.textField);
            _field.font = LabUi.Bold; _field.fontSize = Mathf.RoundToInt(22 * s); _field.alignment = TextAnchor.MiddleLeft;
            _field.normal.textColor = _field.focused.textColor = _field.hover.textColor = LabUi.White;
            return _field;
        }

        void Joining()
        {
            float s = S, W = HudScreen.W, H = HudScreen.H;
            LabUi.Box(new Rect(0, 0, W, H), new Color(.01f, .04f, .05f, 1));
            LabUi.Text(new Rect(0, H * .42f, W, 60 * s), "ROWING OVER TO YOUR FRIEND'S HARBOUR", 40 * s, LabUi.Gold, TextAnchor.MiddleCenter, true);
            LabUi.Text(new Rect(0, H * .42f + 64 * s, W, 34 * s), G.Status ?? "", 22 * s, LabUi.White, TextAnchor.MiddleCenter);
        }

        // ================================================================ HUD

        void WorkOrder()
        {
            float s = S; var W = G.W;
            var wo = new Rect(20 * s, 18 * s, 420 * s, (W.Contract >= 0 ? 196 : 168) * s); LabUi.Panel(wo, s, true);
            LabUi.Text(new Rect(wo.x + 16 * s, wo.y + 8 * s, 300 * s, 34 * s), W.Contract >= 0 ? "WORK ORDER" : "NO JOB RUNNING", 27 * s, LabUi.White, TextAnchor.MiddleLeft, true);
            if (W.Contract >= 0)
            {
                var c = G.T.contracts[W.Contract];
                LabUi.Text(new Rect(wo.x + 12 * s, wo.y + 42 * s, wo.width - 24 * s, 34 * s), c.title, 21 * s, LabUi.White, TextAnchor.MiddleCenter, false, 0, true);
                string sub = $"{c.dogs:N0} DOGS · PAYS ${c.pay:N0}" + (c.oc ? " · OVERCLOCKED" : "");
                LabUi.Text(new Rect(wo.x, wo.y + 78 * s, wo.width, 24 * s), sub, 17 * s, LabUi.Dim, TextAnchor.MiddleCenter);
                LabUi.Text(new Rect(wo.x + 16 * s, wo.y + 120 * s, 110 * s, 28 * s), "PROGRESS:", 19 * s, LabUi.White);
                float f = W.Work / Mathf.Max(1, c.work);
                LabUi.Segments(new Rect(wo.x + 118 * s, wo.y + 124 * s, 156 * s, 20 * s), 8, f, LabUi.White, s);
                if (c.rush > 0)
                {
                    float left = Mathf.Max(0, W.RushLeft);
                    LabUi.Text(new Rect(wo.x + 284 * s, wo.y + 120 * s, 130 * s, 28 * s), $"{(int)left / 60}:{(int)left % 60:00} LEFT", 19 * s, left < 30 ? LabUi.Red : LabUi.Gold, TextAnchor.MiddleLeft, true);
                }
                else LabUi.Text(new Rect(wo.x + 284 * s, wo.y + 120 * s, 130 * s, 28 * s), $"{Mathf.FloorToInt(f * c.dogs):N0} / {c.dogs:N0}", 19 * s, LabUi.White);
                // who clocked in on this order (a badge scanned at the terminal); the pay is the same either way
                bool op = W.Operator >= 0 && !string.IsNullOrEmpty(W.OperatorName);
                string who = op ? "OPERATOR: " + BadgePrinter.Fit(W.OperatorName, 34) : "OPERATOR: NOBODY · HOLD B AT THE TERMINAL";
                LabUi.Text(new Rect(wo.x + 16 * s, wo.y + 156 * s, wo.width - 32 * s, 26 * s), who, 16 * s, op ? LabUi.Gold : LabUi.Dim, TextAnchor.MiddleLeft, op);
            }
            else
            {
                LabUi.Text(new Rect(wo.x + 12 * s, wo.y + 48 * s, wo.width - 24 * s, 60 * s), W.Board != null && W.Board.Length > 0 ? "OFFERS WAITING ON THE TERMINAL" : "NO OFFERS", 22 * s, LabUi.Gold, TextAnchor.MiddleCenter, true);
                LabUi.Text(new Rect(wo.x, wo.y + 108 * s, wo.width, 40 * s), $"JOBS DONE {W.Jobs} · DOGS DELIVERED {W.Dogs:N0}", 18 * s, LabUi.Dim, TextAnchor.MiddleCenter);
            }
        }

        void Balance()
        {
            float s = S, W = HudScreen.W;
            float pa = Time.unscaledTime - _popAt;
            PencilHud.Frame(new Rect(W * .5f - 160 * s, 8 * s, 320 * s, (pa < 2.6f && _popLabel != null ? 156 : 112) * s), s);
            float counting = Time.unscaledTime - _countAt;
            var balC = counting < .9f ? (_countTo >= _countFrom ? LabUi.Green : LabUi.Red) : LabUi.White;
            LabUi.Text(new Rect(0, 12 * s, W, 26 * s), "BALANCE:", 21 * s, LabUi.White, TextAnchor.MiddleCenter, false, 2 * s);
            LabUi.Text(new Rect(0, 36 * s, W, 52 * s), "$" + Mathf.RoundToInt(Shown).ToString("N0"), 46 * s, balC, TextAnchor.MiddleCenter, true, 2 * s);
            float drop = G.T.startSeaLevel - G.W.Sea;
            string water = Startup.AtSea(G.W) ? $"OPEN OCEAN  ·  {G.W.Litres / 1e6:0.0} ML VAPORIZED" :
                $"SEA {(drop > 0.005f ? "−" : "")}{drop:0.00} M  ·  {G.W.Litres / 1e6:0.0} ML PUMPED";
            LabUi.Text(new Rect(0, 86 * s, W, 24 * s), water, 17 * s, LabUi.Dim, TextAnchor.MiddleCenter, false, 1.5f * s);
            if (pa < 2.6f && _popLabel != null)
            {
                float a = Mathf.Clamp01((2.6f - pa) / .5f) * Mathf.Clamp01(pa / .06f);
                var c = _pop >= 0 ? LabUi.Green : LabUi.Red; c.a = a;
                LabUi.Text(new Rect(0, 110 * s, W, 28 * s), (_pop >= 0 ? "+$" : "−$") + Mathf.Abs(_pop).ToString("N0"), 26 * s, c, TextAnchor.MiddleCenter, true, 2 * s);
                LabUi.Text(new Rect(0, 135 * s, W, 22 * s), _popLabel, 17 * s, new Color(1, 1, 1, a), TextAnchor.MiddleCenter, false, 2 * s);
            }
            // the alert line: what is wrong with the rig right now
            var banner = G.W.Banner;
            if (!string.IsNullOrEmpty(banner))
            {
                float pulse = .75f + .25f * Mathf.Sin(Time.unscaledTime * 6);
                var col = banner.StartsWith("RACK THROTTLED") ? LabUi.Amber : LabUi.Red; col.a = pulse;
                float y = (pa < 2.6f && _popLabel != null ? 172 : 128) * s;
                float w = LabUi.Width(banner, 22 * s, true) + 40 * s;
                LabUi.Panel(new Rect(W * .5f - w / 2, y, w, 38 * s), s, false, new Color(.12f, .02f, .02f, .7f), col);
                LabUi.Text(new Rect(0, y, W, 38 * s), banner, 22 * s, col, TextAnchor.MiddleCenter, true);
            }
        }

        /// <summary>The next thing to do, from the state (the tip line under the work order).</summary>
        public string NextTip()
        {
            var W = G.W; var T = G.T;
            bool Has(HarbourFlags f) => (W.Flags & (int)f) != 0;
            var head = W.Items[Slot.Head];
            var startup = StartupTip(W);
            if (W.Phase >= 1 && !Startup.CanDepart(W)) return null;
            if (startup != null) return startup;
            if (Startup.AtSea(W))
            {
                if (W.Items[Slot.Crate].State == ItemState.Resting)
                    return "THE FLOATING INTAKE CRATE IS ON THE RAFT. PICK IT UP AND DROP IT IN THE WATER.";
                if (DataCenter.Online(T, W)) return null;
                if (head.State != ItemState.Latched && W.Items[Slot.Float].State != ItemState.Floating)
                    return "PICK UP THE ORANGE INTAKE HEAD BY THE REEL AND LATCH IT ON THE BRACKET AT THE RAFT'S NORTH END.";
                if (!W.Primed) return "HOLD E ON THE SEAWATER PUMP'S ORANGE PRIMER LEVER.";
                return null;
            }
            if (W.Air == 1) return "THE INTAKE IS SUCKING AIR. PAY OUT HOSE AT THE REEL, THEN LATCH THE HEAD ON THE LOW BRACKET BESIDE THE DOCK LADDER.";
            if (W.Air == 2) return "PRIME LOST. GET THE INTAKE UNDER WATER, THEN HOLD E ON THE PUMP'S ORANGE PRIMER LEVER.";
            if (!Has(HarbourFlags.EverPrimed))
            {
                if (head.State != ItemState.Latched) return "PICK UP THE ORANGE INTAKE HEAD BY THE HOSE REEL AND LATCH IT ON THE BRACKET AT THE FLOAT'S NORTH END.";
                return "HOLD E ON THE STARTER PUMP'S ORANGE PRIMER LEVER UNTIL IT CATCHES.";
            }
            if (!Has(HarbourFlags.EverAccepted)) return "THE PUMP IS RUNNING. TAKE A JOB AT THE GREEN TERMINAL.";
            if (Has(HarbourFlags.FloatBought) && !Has(HarbourFlags.FloatDeployed)) return "THE FLOATING INTAKE CAME IN A CRATE ON THE QUAY PAD. CARRY IT DOWN AND DROP IT IN THE WATER.";
            if (!Has(HarbourFlags.FloatBought) && W.Money >= T.shop[T.ShopIndex("float")].price) return "YOU CAN AFFORD THE FLOATING INTAKE (TERMINAL, SHOP). IT RIDES THE SURFACE DOWN.";
            if (Has(HarbourFlags.SpitWalkable) && !Has(HarbourFlags.HeavyCoupled)) return "THE SPIT IS DRY. CLIMB DOWN THE DOCK LADDER, WALK OUT TO THE WORKBOAT AND CRANE ITS HEAVY PUMP ONTO THE FLOAT'S YELLOW PAD.";
            if (Has(HarbourFlags.HeavyCoupled) && !Has(HarbourFlags.FinaleDone)) return "THE BIG ONE IS ON THE BOARD.";
            if (Has(HarbourFlags.Rack2) && !W.WorkstationLinked && W.Contract < 0) return "BUILD A TABLE AND PC FROM THE TERMINAL SHOP. LINK THE PC TO THE SERVER RACK TO OPEN THE PUBLIC SERVICE.";
            if (W.Contract < 0) return "PICK THE NEXT JOB AT THE TERMINAL.";
            return null;
        }

        string _tip; float _tipAt;
        void Tip()
        {
            float s = S;
            string t = NextTip();
            if (t != _tip) { _tip = t; _tipAt = Time.unscaledTime; }
            if (_tip == null) return;
            float age = Time.unscaledTime - _tipAt, slide = Out(age / .3f);
            var r = new Rect(20 * s - (1 - slide) * 460 * s, 200 * s, 420 * s, 112 * s); PencilHud.Frame(r, s);
            LabUi.Box(new Rect(r.x + 16 * s, r.y + 14 * s, 18 * s, 18 * s), LabUi.Gold);
            LabUi.Text(new Rect(r.x + 42 * s, r.y + 8 * s, 300 * s, 30 * s), "NEXT", 22 * s, LabUi.Gold, TextAnchor.MiddleLeft, true);
            LabUi.Text(new Rect(r.x + 16 * s, r.y + 40 * s, r.width - 30 * s, r.height - 44 * s), _tip, 17 * s, LabUi.White, TextAnchor.UpperLeft, false, 0, true);
        }

        void Prompt()
        {
            var p = G.Player; if (p == null) return;
            float s = S, W = HudScreen.W, H = HudScreen.H;
            if (!string.IsNullOrEmpty(p.Prompt))
            {
                float ks = 21 * s, py = H * .5f + 52 * s;
                float kw = 0, kw2 = 0;
                if (p.PromptKey != null) kw = KeyW(p.PromptKey, s) + 8 * s;
                if (p.PromptKey2 != null) kw2 = KeyW(p.PromptKey2, s) + 8 * s;
                float total = kw + kw2 + LabUi.Width(p.Prompt, ks);
                float x = (W - total) * .5f;
                LabUi.Panel(new Rect(x - 16 * s, py - 8 * s, total + 32 * s, 42 * s), s * .7f, false, new Color(0, 0, 0, .45f), new Color(1, 1, 1, .25f));
                if (p.PromptKey != null) { DrawKey(x, py, p.PromptKey, s); x += kw; }
                if (p.PromptKey2 != null) { DrawKey(x, py, p.PromptKey2, s); x += kw2; }
                LabUi.Text(new Rect(x, py - 2 * s, total + 40 * s, 30 * s), p.Prompt, ks, LabUi.White, TextAnchor.MiddleLeft, true, 1.5f * s);
                if (p.PromptFill >= 0)
                {
                    float rs = 64 * s;
                    LabUi.Image(new Rect(W * .5f - rs / 2, H * .5f - rs / 2, rs, rs), LabUi.Ring(p.PromptFill), p.PromptFill >= 1 ? LabUi.Green : LabUi.White);
                }
            }
            if (p.WinchHeld > 0)
            {
                float rs = 72 * s;
                LabUi.Image(new Rect(W * .5f - rs / 2, H * .5f - rs / 2, rs, rs), LabUi.Ring(p.WinchHeld), LabUi.Gold);
                LabUi.Text(new Rect(0, H * .5f + 44 * s, W, 26 * s), "RECOVERY WINCH", 19 * s, LabUi.Gold, TextAnchor.MiddleCenter, true, 1.5f * s);
            }
            if (!string.IsNullOrEmpty(p.Hint))
                LabUi.Text(new Rect(0, H - 102 * s, W, 30 * s), p.Hint, 19 * s, LabUi.White, TextAnchor.MiddleCenter, true, 1.5f * s);
        }

        static float KeyW(string key, float s)
        {
            string cap = key.StartsWith("HOLD ") ? key.Substring(5) : key;
            float w = Mathf.Max(26 * s, LabUi.Width(cap, 15 * s) + 12 * s);
            return key.StartsWith("HOLD ") ? w + LabUi.Width("HOLD ", 17 * s) : w;
        }
        static void DrawKey(float x, float y, string key, float s)
        {
            if (key.StartsWith("HOLD "))
            {
                LabUi.Text(new Rect(x, y - 2 * s, 80 * s, 30 * s), "HOLD", 17 * s, LabUi.Dim, TextAnchor.MiddleLeft, true);
                x += LabUi.Width("HOLD ", 17 * s); key = key.Substring(5);
            }
            LabUi.Key(x, y, key, s);
        }

        void ToolPanel()
        {
            float s = S, W = HudScreen.W, H = HudScreen.H; var Wd = G.W;
            int held = G.HeldBy(G.Me);
            string title = null, line = null, verb = null; float frac = -1; Color segC = LabUi.White;
            if (Wd.CraneOperator == G.Me && G.Me >= 0)
            {
                title = "DECK CRANE";
                var hook = G.L.JibTip(Wd.CraneSlew, Wd.CraneLuff) - Vector3.up * Wd.CraneHoist;
                line = $"SLEW {Wd.CraneSlew:0}°  BOOM {Wd.CraneLuff:0}°  HOOK {hook.y:0.0} M";
                verb = Wd.CraneHooked >= 0 ? "E: LET GO (OVER THE PAD: COUPLE)" : "E: HOOK THE PUMP'S LIFTING EYE";
            }
            else if (held >= 0)
            {
                title = Player.ItemName(held);
                int reel = held == Slot.Head ? 0 : held == Slot.Float ? 1 : -1;
                if (reel >= 0 && Wd.Reels[reel].Installed)
                {
                    line = "HOSE:"; frac = Wd.Reels[reel].Payout / G.T.hoseMaxPayout;
                    var path = G.HosePathTo(reel, G.HeldPose(held));
                    segC = path > Wd.Reels[reel].Payout - 0.3f ? LabUi.Red : LabUi.White;
                }
                verb = held == Slot.Crate ? "G: SET DOWN · RMB: THROW (IN THE WATER: IT OPENS)" : "G: DROP · RMB: THROW";
            }
            else if (G.Player && G.Player.Target && G.Player.Target.Kind == World.Interactable.K.Reel)
            {
                int r = G.Player.Target.Index;
                title = r == 0 ? "HOSE REEL 1" : "HOSE REEL 2"; line = "PAYOUT:"; frac = Wd.Reels[r].Payout / G.T.hoseMaxPayout;
                verb = "HOLD E: PAY OUT · HOLD Q: REEL IN";
            }
            if (title == null) return;
            var tp = new Rect(W - 400 * s, H - (HasRaidTools ? 310 : 255) * s, 380 * s, 118 * s); PencilHud.Frame(tp, s);
            LabUi.Text(new Rect(tp.x + 18 * s, tp.y + 8 * s, 340 * s, 36 * s), title, 28 * s, LabUi.White, TextAnchor.MiddleLeft, true);
            if (line != null) LabUi.Text(new Rect(tp.x + 18 * s, tp.y + 46 * s, 340 * s, 26 * s), line, 18 * s, LabUi.White);
            if (frac >= 0)
            {
                LabUi.Segments(new Rect(tp.x + 110 * s, tp.y + 50 * s, 170 * s, 18 * s), 7, frac, segC, s);
                LabUi.Text(new Rect(tp.x + 290 * s, tp.y + 46 * s, 90 * s, 26 * s), $"{frac * G.T.hoseMaxPayout:0.0} M", 18 * s, LabUi.White);
            }
            if (verb != null) LabUi.Text(new Rect(tp.x + 18 * s, tp.y + 78 * s, 360 * s, 30 * s), verb, 17 * s, LabUi.Dim);
        }

        void Crosshair()
        {
            float s = S; var c = new Vector2(HudScreen.W * .5f, HudScreen.H * .5f);
            bool live = G.Player && G.Player.Target;
            float d = live ? 7 * s : 5 * s;
            LabUi.Box(new Rect(c.x - d * .5f - 1, c.y - d * .5f - 1, d + 2, d + 2), new Color(0, 0, 0, .35f));
            LabUi.Box(new Rect(c.x - d * .5f, c.y - d * .5f, d, d), live ? LabUi.White : new Color(1, 1, 1, .8f));
        }

        void Tags()
        {
            var cam = G.Player ? G.Player.Cam : null; if (!cam) return;
            float s = S;
            foreach (var a in G.V.Avatars)
            {
                var head = a.Root.position + Vector3.up * 2.15f;
                var sp = cam.WorldToScreenPoint(head);
                if (sp.z < 0.3f || sp.z > 60f) continue;
                float x = sp.x / Screen.width * HudScreen.W, y = HudScreen.H - sp.y / Screen.height * HudScreen.H;
                var col = Views.CrewColours[G.ColourOf(a.Id) % Views.CrewColours.Length];
                string name = G.NameOf(a.Id);
                float w = LabUi.Width(name, 18 * s, true) + 20 * s;
                LabUi.Panel(new Rect(x - w / 2, y - 14 * s, w, 28 * s), s * .6f, false, new Color(0, 0, 0, .45f), col);
                LabUi.Text(new Rect(x - w / 2, y - 14 * s, w, 28 * s), name, 18 * s, LabUi.White, TextAnchor.MiddleCenter, true);
            }
        }

        void Toasts()
        {
            float s = S, H = HudScreen.H;
            float y = H - 160 * s;
            for (int i = _toasts.Count - 1; i >= 0; i--)
            {
                var (text, c, at) = _toasts[i];
                float age = Time.unscaledTime - at;
                if (age > 6f) { _toasts.RemoveAt(i); continue; }
                float a = Mathf.Clamp01((6f - age) / .6f) * Mathf.Clamp01(age / .1f);
                var col = c; col.a *= a;
                // a dark strip behind it: bare coloured text was lost over bright water (2026-12-02 tour)
                LabUi.Box(new Rect(18 * s, y - 1 * s, (text.Length * 10.5f + 22) * s, 30 * s), new Color(0, 0, 0, .5f * a));
                LabUi.Text(new Rect(26 * s, y, 900 * s, 28 * s), text, 20 * s, col, TextAnchor.MiddleLeft, true, 2 * s);
                y -= 30 * s;
            }
        }

        void Crew()
        {
            if (!Session.Online) return;
            float s = S, W = HudScreen.W;
            float y = 18 * s;
            foreach (var p in Session.Peers.Values)
            {
                if (!p.Here) continue;
                var col = Views.CrewColours[p.Colour % Views.CrewColours.Length];
                LabUi.Box(new Rect(W - 34 * s, y + 6 * s, 14 * s, 14 * s), col);
                LabUi.Text(new Rect(W - 340 * s, y, 298 * s, 26 * s), p.Name.ToUpperInvariant() + (p.Id == G.Me ? " (YOU)" : ""), 18 * s, LabUi.White, TextAnchor.MiddleRight, true, 1.5f * s);
                y += 28 * s;
            }
        }

        // ================================================================ terminal

        void Terminal()
        {
            float s = S, W = HudScreen.W, H = HudScreen.H; var Wd = G.W; var T = G.T;
            LabUi.Box(new Rect(0, 0, W, H), new Color(LabUi.ScreenBg.r, LabUi.ScreenBg.g, LabUi.ScreenBg.b, .97f));
            for (float y0 = 0; y0 < H; y0 += 4 * s) LabUi.Box(new Rect(0, y0, W, 1.2f * s), new Color(0, 0, 0, .12f));   // scanlines
            var frame = new Rect(80 * s, 60 * s, W - 160 * s, H - 120 * s);
            LabUi.Panel(frame, s, true, new Color(0, 0, 0, .2f), LabUi.ScreenLine);
            bool atSea = Startup.AtSea(Wd);
            bool supplyOnly = Wd.Startup.Enabled && !atSea;
            bool canDepart = Startup.CanDepart(Wd);
            string title = atSea ? "RAFT COMPUTE TERMINAL" : supplyOnly ? "SUPPLY TERMINAL" : "HARBOUR COMPUTE · TERMINAL 1";
            LabUi.Text(new Rect(frame.x + 28 * s, frame.y + 14 * s, 700 * s, 44 * s), title, 34 * s, LabUi.ScreenLine, TextAnchor.MiddleLeft, true);
            LabUi.Text(new Rect(frame.x, frame.y + 14 * s, frame.width - 28 * s, 44 * s), $"BALANCE ${Wd.Money:N0}", 30 * s, LabUi.ScreenText, TextAnchor.MiddleRight, true);
            float tabWidth = Mathf.Min(190 * s, (frame.width - 56 * s) / TerminalTabs.Length);
            for (int i = 0; i < TerminalTabs.Length; i++)
            {
                if (supplyOnly && i != 1) continue;
                if (atSea && i is 0 or 2) continue;
                var r = new Rect(frame.x + 28 * s + i * tabWidth, frame.y + 70 * s, tabWidth - 12 * s, 44 * s);
                if (LabUi.Button(r, TerminalTabs[i], 21 * s, s, LabUi.ScreenLine, i == Tab ? LabUi.ScreenPanel : new Color(0, 0, 0, .25f))) Tab = i;
            }
            var body = new Rect(frame.x + 28 * s, frame.y + 132 * s, frame.width - 56 * s, frame.height - 200 * s);
            if (canDepart)
            {
                var start = new Rect(body.x, body.y + 58 * s, Mathf.Min(270 * s, body.width), 54 * s);
                LabUi.Text(new Rect(body.x, body.y, body.width, 40 * s), "TUTORIAL COMPLETE · READY TO DEPART", 25 * s, LabUi.ScreenText);
                if (LabUi.Button(start, "START GAME", 26 * s, s, LabUi.ScreenLine, LabUi.ScreenPanel)) G.StartGame();
            }
            else if (supplyOnly) EquipmentShop(body, s);
            else if (Tab == 0) Contracts(body, s);
            else if (Tab == 1) EquipmentShop(body, s);
            else if (Tab == 2) Samples(body, s);
            else if (Tab == 3) CrewTab(body, s);
            else Performance(body, s);
            if (!string.IsNullOrEmpty(Wd.Banner))
                LabUi.Text(new Rect(frame.x + 28 * s, frame.yMax - 56 * s, frame.width - 300 * s, 36 * s), "ALERT: " + Wd.Banner, 20 * s, LabUi.Amber, TextAnchor.MiddleLeft, true);
            if (LabUi.Button(new Rect(frame.xMax - 220 * s, frame.yMax - 60 * s, 192 * s, 44 * s), "CLOSE [ESC]", 20 * s, s, LabUi.ScreenLine, new Color(0, 0, 0, .25f))) G.CloseTerminal();
        }

        void Contracts(Rect body, float s)
        {
            var Wd = G.W; var T = G.T;
            float y = body.y;
            if (Wd.Contract >= 0)
            {
                var c = T.contracts[Wd.Contract];
                var r = new Rect(body.x, y, body.width, 92 * s);
                LabUi.Panel(r, s, false, LabUi.ScreenPanel, LabUi.Gold);
                LabUi.Text(new Rect(r.x + 20 * s, r.y + 8 * s, r.width, 34 * s), "RUNNING: " + c.title, 24 * s, LabUi.Gold, TextAnchor.MiddleLeft, true);
                // who clocked in on it (a badge scan at this terminal): the operator, or how to become one
                LabUi.Text(new Rect(r.x + 20 * s, r.y + 8 * s, r.width - 40 * s, 34 * s),
                           Wd.Operator >= 0 && !string.IsNullOrEmpty(Wd.OperatorName) ? "OPERATOR: " + BadgePrinter.Fit(Wd.OperatorName, 30) : "NO OPERATOR · HOLD B AT THE READER",
                           20 * s, Wd.Operator >= 0 ? LabUi.Gold : LabUi.ScreenText, TextAnchor.MiddleRight, true);
                LabUi.Segments(new Rect(r.x + 20 * s, r.y + 52 * s, 400 * s, 22 * s), 12, Wd.Work / c.work, LabUi.ScreenLine, s);
                LabUi.Text(new Rect(r.x + 440 * s, r.y + 46 * s, 600 * s, 32 * s), c.rush > 0 ? $"{Mathf.Max(0, Wd.RushLeft):0} S LEFT ON THE RUSH" : "ONE JOB AT A TIME", 20 * s, LabUi.ScreenText);
                y += 108 * s;
            }
            if (Wd.Board == null || Wd.Board.Length == 0) { LabUi.Text(new Rect(body.x, y, body.width, 40 * s), "NO OFFERS RIGHT NOW.", 24 * s, LabUi.ScreenText); return; }
            foreach (var ci in Wd.Board)
            {
                var c = T.contracts[ci];
                var r = new Rect(body.x, y, body.width, 104 * s);
                LabUi.Panel(r, s, false, LabUi.ScreenPanel, c.rush > 0 ? LabUi.Amber : LabUi.ScreenLine);
                LabUi.Text(new Rect(r.x + 20 * s, r.y + 8 * s, r.width - 300 * s, 34 * s), c.title, 25 * s, LabUi.ScreenText, TextAnchor.MiddleLeft, true);
                LabUi.Text(new Rect(r.x + 20 * s, r.y + 42 * s, r.width - 300 * s, 26 * s), c.flavour, 18 * s, new Color(.75f, .95f, .75f), TextAnchor.MiddleLeft);
                string meta = $"{c.dogs:N0} DOGS · PAYS ${c.pay:N0}" + (c.rush > 0 ? $" · RUSH {c.rush:0} S, NO PAY IF LATE" : "") + (c.oc ? " · OVERCLOCKED: HOT RACKS" : "");
                LabUi.Text(new Rect(r.x + 20 * s, r.y + 70 * s, r.width - 300 * s, 26 * s), meta, 18 * s, c.rush > 0 ? LabUi.Amber : LabUi.ScreenLine, TextAnchor.MiddleLeft, true);
                if (LabUi.Button(new Rect(r.xMax - 220 * s, r.y + 26 * s, 196 * s, 52 * s), "ACCEPT", 24 * s, s, LabUi.ScreenLine, new Color(0, 0, 0, .3f), Wd.Contract < 0 && Wd.Phase != 1))
                    G.Accept(ci);
                y += 116 * s;
                if (y > body.yMax - 100 * s) break;
            }
        }

        void Samples(Rect body, float s)
        {
            var Wd = G.W;
            if (Wd.LastDone < 0) { LabUi.Text(new Rect(body.x, body.y, body.width, 40 * s), "NO FINISHED JOBS YET. SAMPLES OF EACH DELIVERY SHOW HERE.", 22 * s, LabUi.ScreenText); return; }
            var c = G.T.contracts[Wd.LastDone];
            LabUi.Text(new Rect(body.x, body.y, body.width, 34 * s), "DELIVERED: " + c.title, 24 * s, LabUi.Gold, TextAnchor.MiddleLeft, true);
            var shots = DogStudio.Samples(Wd.LastDone, Wd.SampleSeed);
            float cw = (body.width - 5 * 20 * s) / 6f, ch = cw * 1.25f;
            for (int i = 0; i < 6; i++)
            {
                var r = new Rect(body.x + i * (cw + 20 * s), body.y + 52 * s, cw, ch);
                LabUi.Panel(r, s * .8f, false, new Color(0, 0, 0, .35f), LabUi.ScreenLine);
                if (shots.tex != null && i < shots.tex.Length) LabUi.Image(new Rect(r.x + 8 * s, r.y + 8 * s, r.width - 16 * s, r.width - 16 * s), shots.tex[i], Color.white);
                LabUi.Text(new Rect(r.x + 8 * s, r.y + r.width, r.width - 16 * s, ch - r.width - 8 * s), shots.captions[i], 15 * s, LabUi.ScreenText, TextAnchor.UpperCenter, false, 0, true);
            }
        }

        void CrewTab(Rect body, float s)
        {
            float y = body.y;
            LabUi.Text(new Rect(body.x, y, body.width, 34 * s), Session.Online ? (Session.IsHost ? $"HOSTING ON PORT {Session.I.Port}. FRIENDS JOIN WITH YOUR IP ADDRESS." : "CONNECTED TO THE HOST'S HARBOUR.") : "SOLO HARBOUR. HOST CO-OP FROM THE TITLE TO PLAY WITH FRIENDS.", 21 * s, LabUi.ScreenText);
            y += 50 * s;
            if (!Session.Online) return;
            foreach (var p in Session.Peers.Values)
            {
                var col = Views.CrewColours[p.Colour % Views.CrewColours.Length];
                LabUi.Box(new Rect(body.x, y + 8 * s, 18 * s, 18 * s), col);
                LabUi.Text(new Rect(body.x + 30 * s, y, 600 * s, 34 * s), p.Name.ToUpperInvariant() + (p.Here ? "" : "  (AWAY)") + (p.Id == 0 ? "  · HOST" : ""), 22 * s, p.Here ? LabUi.ScreenText : LabUi.Dim, TextAnchor.MiddleLeft, true);
                y += 40 * s;
            }
        }

        // ================================================================ menus, finale, result

        static string _addresses;
        /// <summary>This machine's IPv4 LAN address(es) for the host's pause menu: interfaces that are up, not loopback, and
        /// have an IPv4 gateway come first (a Hyper-V "Default Switch" or VirtualBox host-only adapter has none and is
        /// unreachable for a friend, yet Windows can list it first); link-local 169.254 addresses are skipped.</summary>
        internal static string LocalAddresses
        {
            get
            {
                if (_addresses != null) return _addresses;
                var routed = new List<string>(); var other = new List<string>();
                try
                {
                    foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                        if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                        var props = ni.GetIPProperties();
                        bool gateway = false;
                        try
                        {
                            foreach (var g in props.GatewayAddresses)
                                if (g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any)) gateway = true;
                        }
                        catch (System.Exception) { }
                        foreach (var a in props.UnicastAddresses)
                        {
                            if (a.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                            string ip = a.Address.ToString();
                            if (ip.StartsWith("169.254.")) continue;
                            (gateway ? routed : other).Add(ip);
                        }
                    }
                }
                catch (System.Exception) { }
                var list = routed.Count > 0 ? routed : other;
                return _addresses = list.Count > 0 ? string.Join("  ", list.GetRange(0, Mathf.Min(2, list.Count))) : "THIS PC'S IP ADDRESS (IPCONFIG)";
            }
        }

        void Pause()
        {
            float s = S, W = HudScreen.W, H = HudScreen.H;
            LabUi.Box(new Rect(0, 0, W, H), new Color(0, 0, 0, .5f));
            bool invite = Session.IsHost;
            bool wardrobe = FounderActor.Available;
            var p = new Rect(wardrobe ? W * .5f - 470 * s : W * .5f - 220 * s, H * .5f - 195 * s, 440 * s, (invite ? 465 : 395) * s); LabUi.Panel(p, s, true);
            if (wardrobe) WardrobePanel.Draw(new Rect(W * .5f + 10 * s, H * .5f - 320 * s, 520 * s, WardrobePanel.Height(true) * s), s, true);
            LabUi.Text(new Rect(p.x, p.y + 16 * s, p.width, 44 * s), "PAUSED", 34 * s, LabUi.White, TextAnchor.MiddleCenter, true);
            if (invite)
            {
                // what a friend types into JOIN: this machine's LAN address(es); over the internet, the public address with
                // TCP 7788 forwarded (shown here only, never sent anywhere)
                LabUi.Text(new Rect(p.x + 30 * s, p.y + 389 * s, p.width - 60 * s, 26 * s), "FRIENDS JOIN WITH", 16 * s, LabUi.Dim);
                LabUi.Text(new Rect(p.x + 30 * s, p.y + 413 * s, p.width - 60 * s, 30 * s), $"{LocalAddresses} · PORT {Session.I?.Port ?? Session.DefaultPort}", 20 * s, LabUi.Gold, TextAnchor.MiddleLeft, true);
            }
            if (LabUi.Button(new Rect(p.x + 30 * s, p.y + 80 * s, p.width - 60 * s, 50 * s), "RESUME", 24 * s, s, LabUi.Line, new Color(0, 0, 0, .3f), true, LabUi.White)) G.Paused = false;
            LabUi.Text(new Rect(p.x + 30 * s, p.y + 140 * s, 200 * s, 30 * s), $"MOUSE {Settings.Sensitivity:0.00}", 20 * s, LabUi.White);
            if (LabUi.Button(new Rect(p.x + 230 * s, p.y + 140 * s, 80 * s, 34 * s), "−", 24 * s, s, LabUi.Line, new Color(0, 0, 0, .3f), true, LabUi.White)) Settings.Sensitivity = Mathf.Max(0.2f, Settings.Sensitivity - 0.1f);
            if (LabUi.Button(new Rect(p.x + 320 * s, p.y + 140 * s, 80 * s, 34 * s), "+", 24 * s, s, LabUi.Line, new Color(0, 0, 0, .3f), true, LabUi.White)) Settings.Sensitivity = Mathf.Min(4f, Settings.Sensitivity + 0.1f);
            if (LabUi.Button(new Rect(p.x + 30 * s, p.y + 196 * s, p.width - 60 * s, 50 * s), Session.IsGuest ? "LEAVE THE HARBOUR" : "SAVE AND LEAVE", 24 * s, s, LabUi.Line, new Color(0, 0, 0, .3f), true, LabUi.White)) G.Leave();
            if (LabUi.Button(new Rect(p.x + 30 * s, p.y + 262 * s, p.width - 60 * s, 50 * s), "QUIT TO DESKTOP", 24 * s, s, LabUi.Line, new Color(0, 0, 0, .3f), true, LabUi.White)) G.Quit();
            if (LabUi.Button(new Rect(p.x + 30 * s, p.y + 328 * s, p.width - 60 * s, 46 * s), "LIVE POST PROCESSING [F8]", 21 * s, s, LabUi.Line, LabUi.PanelBg, true, LabUi.White)) G.TogglePostTuning();
        }

        void Finale()
        {
            float s = S, W = HudScreen.W, H = HudScreen.H;
            float drop = G.T.startSeaLevel - G.W.Sea;
            float a = Mathf.Clamp01(G.FinaleT / 1.5f);
            LabUi.Box(new Rect(0, 0, W, 90 * s * a), Color.black); LabUi.Box(new Rect(0, H - 90 * s * a, W, 90 * s * a), Color.black);
            if (G.FinaleT > 2f)
            {
                var c = LabUi.White; c.a = Mathf.Clamp01((G.FinaleT - 2f) / 1.2f);
                LabUi.Text(new Rect(0, H - 200 * s, W, 60 * s), "THAT LINE IS WHERE THE SEA WAS THIS MORNING", 40 * s, c, TextAnchor.MiddleCenter, true, 3 * s);
                LabUi.Text(new Rect(0, H - 146 * s, W, 40 * s), $"{drop:0.00} M LOWER. 1,000 DOGS IN SUNGLASSES, ON TIME.", 26 * s, new Color(LabUi.Gold.r, LabUi.Gold.g, LabUi.Gold.b, c.a), TextAnchor.MiddleCenter, true, 2 * s);
            }
        }

        void Result()
        {
            float s = S, W = HudScreen.W, H = HudScreen.H; var Wd = G.W;
            var p = new Rect(W * .5f - 420 * s, H * .5f - 280 * s, 840 * s, 560 * s);
            LabUi.Panel(p, s, true);
            LabUi.Text(new Rect(p.x, p.y + 20 * s, p.width, 56 * s), "CONTRACT FULFILLED", 48 * s, LabUi.Gold, TextAnchor.MiddleCenter, true, 3 * s);
            float drop = G.T.startSeaLevel - Wd.Sea;
            int t = Mathf.RoundToInt(Wd.FinaleTime);
            string[] rows =
            {
                $"SEA LOWERED          {drop:0.00} M",
                $"WATER REMOVED        {Wd.Litres / 1e6:0.0} MILLION LITRES",
                $"DOGS IN SUNGLASSES   {Wd.Dogs:N0}",
                $"EARNED               ${Wd.Earned:N0}",
                $"TIME                 {t / 60}:{t % 60:00}",
                $"CREW                 {G.CrewNames()}",
            };
            for (int i = 0; i < rows.Length; i++)
                LabUi.Text(new Rect(p.x + 70 * s, p.y + (110 + i * 54) * s, p.width - 140 * s, 44 * s), rows[i], 28 * s, LabUi.White, TextAnchor.MiddleLeft, true);
            LabUi.Text(new Rect(p.x, p.yMax - 96 * s, p.width, 30 * s), "THE HARBOUR STAYS OPEN: KEEP PLAYING, TAKE MORE JOBS.", 20 * s, LabUi.Dim, TextAnchor.MiddleCenter);
            if (LabUi.Button(new Rect(p.x + p.width / 2 - 150 * s, p.yMax - 62 * s, 300 * s, 46 * s), "BACK TO THE HARBOUR", 22 * s, s, LabUi.Line, new Color(0, 0, 0, .3f), true, LabUi.White)) _resultSeen = true;
        }
        public bool ResultShowing => G.W.Phase == 2 && !_resultSeen;
        public void DismissResult() => _resultSeen = true;
    }
}
