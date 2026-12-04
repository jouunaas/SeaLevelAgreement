using System.Collections.Generic;
using SLA.Net;
using SLA.Sim;
using SLA.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SLA.UI
{
    public sealed partial class Hud
    {
        static readonly string[] HotbarNumbers = { "1", "2", "3", "4", "5" };
        string _postStatus;

        void Hotbar()
        {
            float s = S;
            float right = HudScreen.W - 20 * s, bottom = HudScreen.H - 16 * s;
            for (int i = DataCenter.HotbarSize - 1; i >= 0; i--)
            {
                int item = DataCenter.InHotbar(G.W, G.Me, i + 1);
                var salvage = SalvageInventory.Stack(G.W, G.Me, i + 1);
                bool selected = item == DataCenter.IntakeCrate ? G.W.Items[Slot.Crate].State == ItemState.Held :
                    salvage.Kind > 0 ? salvage.Selected : item >= 0 && G.W.Hardware[item].Selected;
                float size = (selected ? 78 : 49) * s;
                var cell = new Rect(right - size, bottom - size, size, size);
                PencilHud.Frame(cell, s, selected);
                if (item >= 0)
                {
                    PencilHud.Item(new Rect(cell.x + 7*s, cell.y + 2*s, size - 13*s, size - 13*s), item);
                    if (selected)
                    {
                        string name = salvage.Kind > 0 ? SalvageInventory.Name(salvage.Kind) :
                            item == DataCenter.IntakeCrate ? "Intake crate" : DataCenter.Name((HardwareKind)item);
                        float labelWidth = LabUi.Width(name, 21*s) + 10*s;
                        float left = Mathf.Min(cell.center.x - labelWidth * .5f, HudScreen.W - 16*s - labelWidth);
                        LabUi.Text(new Rect(left, cell.y - 30*s, labelWidth, 28*s), name,
                            21*s, LabUi.White, TextAnchor.MiddleCenter, shadow: 1.5f*s);
                    }
                }
                LabUi.Text(new Rect(cell.x + 7*s, cell.yMax - 23*s, 18*s, 18*s), HotbarNumbers[i],
                    14*s, LabUi.White, shadow: s);
                if (salvage.Kind > 0)
                    LabUi.Text(new Rect(cell.x + 12*s, cell.yMax - 23*s, size - 19*s, 18*s), "×" + salvage.Count,
                        14*s, LabUi.White, TextAnchor.MiddleRight, shadow: s);
                right = cell.x - 3*s;
            }
        }

        void PostPreview()
        {
            var look = Look.I;
            var post = look.Post;
            var camera = G.Player.Cam;
            float s = S;
            float width = Mathf.Min(390 * s, HudScreen.W * .43f);
            var p = new Rect(HudScreen.W - width - 18 * s, 18 * s, width, 645 * s);
            LabUi.Panel(p, s, true);
            float x = p.x + 16 * s;
            float w = p.width - 32 * s;
            float y = p.y + 10 * s;
            bool changed = false;
            LabUi.Text(new Rect(x, y, w, 34 * s), "LIVE POST PROCESSING", 24 * s, LabUi.White);
            y += 42 * s;
            Slider("Exposure", ref post.postExposure, -4, 4);
            Slider("Contrast", ref post.contrast, -100, 100);
            Slider("Saturation", ref post.saturation, -100, 100);
            Slider("Temperature", ref post.temperature, -100, 100);
            Slider("Tint", ref post.tint, -100, 100);
            Slider("Bloom intensity", ref post.bloomIntensity, 0, 3);
            Slider("Bloom threshold", ref post.bloomThreshold, 0, 3);
            Slider("Vignette", ref post.vignetteIntensity, 0, 1);
            Slider("Shadow dither", ref post.shadowDitherStrength, 0, .2f);

            var aa = System.Enum.TryParse(post.antialiasing, out AntialiasingMode mode) ? mode : AntialiasingMode.None;
            string aaLabel = aa == AntialiasingMode.SubpixelMorphologicalAntiAliasing ? "SMAA" :
                aa == AntialiasingMode.FastApproximateAntialiasing ? "FXAA" : aa.ToString().ToUpperInvariant();
            if (Button(0, "AA  " + aaLabel))
            {
                post.antialiasing = (aa switch
                {
                    AntialiasingMode.None => AntialiasingMode.FastApproximateAntialiasing,
                    AntialiasingMode.FastApproximateAntialiasing => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
                    _ => AntialiasingMode.None,
                }).ToString();
                changed = true;
            }
            if (Button(1, post.colorDithering ? "COLOUR DITHER ON" : "COLOUR DITHER OFF"))
            { post.colorDithering = !post.colorDithering; changed = true; }
            y += 34 * s;
            if (Button(0, look.PreviewPost ? "BYPASS POST" : "ENABLE POST")) look.SetPreview(!look.PreviewPost, camera);
            if (Button(1, "PROJECT DEFAULTS")) { look.ResetPost(camera); _postStatus = "Project defaults restored"; }
            y += 34 * s;
            if (Button(0, "SAVE LOCALLY")) _postStatus = look.SavePost();
            if (Button(1, "COPY JSON"))
            {
                GUIUtility.systemCopyBuffer = JsonUtility.ToJson(look.Post, true);
                _postStatus = "Copied settings JSON";
            }
            y += 34 * s;
            if (Button(0, "CLOSE [F8]")) G.TogglePostTuning();
            LabUi.Text(new Rect(x + w * .5f, y, w * .5f, 27 * s), _postStatus ?? "", 15 * s, LabUi.Dim, TextAnchor.MiddleRight);
            if (changed) look.ApplyPost(camera);

            bool Button(int col, string label) =>
                LabUi.Button(new Rect(x + col * w * .5f, y, w * .5f - 4 * s, 29 * s), label, 15 * s, s, LabUi.Line, LabUi.PanelBg, true, LabUi.White);

            void Slider(string label, ref float value, float min, float max)
            {
                LabUi.Text(new Rect(x, y, w, 21 * s), $"{label}  {value:0.000}", 16 * s, LabUi.White);
                float next = GUI.HorizontalSlider(new Rect(x, y + 22 * s, w, 17 * s), value, min, max);
                if (next != value) { value = next; changed = true; }
                y += 45 * s;
            }
        }

        readonly List<(string text, float at)> _publicPrompts = new();
        static readonly string[] TerminalTabs = { "CONTRACTS", "SHOP", "SAMPLES", "CREW", "PERFORMANCE" };

        public void PublicPrompt(string text)
        {
            if (_publicPrompts.Count >= 3) _publicPrompts.RemoveAt(0);
            _publicPrompts.Add((text, Time.unscaledTime));
        }

        void DrawPublicPrompts()
        {
            if (_publicPrompts.Count == 0 || !G.Player) return;
            var cam = G.Player.Cam;
            var source = G.DataViews.PromptSource + Vector3.up * .05f;
            float distance = Vector3.Distance(cam.transform.position, source);
            if (distance > 13f || Physics.Linecast(cam.transform.position, source + Vector3.up * .18f,
                ~(1 << 2), QueryTriggerInteraction.Ignore)) return;
            float s = S * Mathf.Clamp(1.15f - distance * .04f, .72f, 1f);
            foreach (var (line, born) in _publicPrompts)
            {
                float age = Time.unscaledTime - born;
                var screen = cam.WorldToViewportPoint(source + Vector3.up * (.2f + age * .28f));
                if (screen.z <= 0 || screen.x < 0 || screen.x > 1 || screen.y < 0 || screen.y > 1) continue;
                float alpha = Mathf.Min(Mathf.Clamp01(age / .23f), Mathf.Clamp01((5.2f - age) / 1.4f));
                float textWidth = LabUi.Width(line, 20 * s);
                float width = Mathf.Clamp(textWidth + 32 * s, 180 * s, 360 * s);
                float height = Mathf.Max(42 * s, Mathf.Ceil(textWidth / (width - 32 * s)) * 25 * s + 17 * s);
                var box = new Rect(screen.x * HudScreen.W - width * .5f, (1 - screen.y) * HudScreen.H - height, width, height);
                LabUi.Box(new Rect(box.center.x - 4 * s, box.yMax - 3 * s, 8 * s, 9 * s), new Color(.035f, .09f, .085f, alpha * .9f));
                LabUi.Panel(box, s, false, new Color(.035f, .09f, .085f, alpha * .93f), new Color(.47f, .85f, .72f, alpha * .75f));
                LabUi.Text(new Rect(box.x + 12 * s, box.y + 3 * s, width - 24 * s, height - 6 * s), line, 20 * s,
                    new Color(.95f, 1f, .97f, alpha), TextAnchor.MiddleCenter, false, 0, true);
            }
        }

        int _shopPage;
        void EquipmentShop(Rect body, float s)
        {
            var w = G.W;
            var t = G.T;
            int columns = body.width >= 900 * s ? 2 : 1;
            float gap = 16 * s, width = (body.width - (columns - 1) * gap) / columns;
            float h = columns == 1 ? 80 * s : 124 * s;
            float stride = h + 9 * s;
            int total = 0;
            foreach (var item in t.shop) if (Startup.ShopVisible(w, item.id)) total++;
            int perPage = Mathf.Max(1, Mathf.FloorToInt((body.height + 9 * s) / stride)) * columns;
            if (total > perPage)
                perPage = Mathf.Max(1, Mathf.FloorToInt((body.height - 44 * s) / stride)) * columns;
            int pages = Mathf.Max(1, (total + perPage - 1) / perPage);
            _shopPage = Mathf.Clamp(_shopPage, 0, pages - 1);
            if (pages > 1)
            {
                var nav = new Rect(body.xMax - 282 * s, body.yMax - 36 * s, 102 * s, 36 * s);
                if (LabUi.Button(nav, "PREV", 17 * s, s, LabUi.ScreenLine, LabUi.ScreenPanel, _shopPage > 0)) _shopPage--;
                LabUi.Text(new Rect(nav.xMax, nav.y, 78 * s, nav.height), $"{_shopPage + 1} / {pages}", 17 * s,
                    LabUi.ScreenText, TextAnchor.MiddleCenter);
                nav.x += 180 * s;
                if (LabUi.Button(nav, "NEXT", 17 * s, s, LabUi.ScreenLine, LabUi.ScreenPanel, _shopPage + 1 < pages)) _shopPage++;
            }
            int visible = 0;
            for (int i = 0; i < t.shop.Length; i++)
            {
                var item = t.shop[i];
                if (!Startup.ShopVisible(w, item.id)) continue;
                int cell = visible++ - _shopPage * perPage;
                if (cell < 0 || cell >= perPage) continue;
                int slot = DataCenter.OrderSlot(w, DataCenter.ShopSlot(item.id));
                bool ski = item.id == JetSki.ShopId;
                bool recallSki = ski && JetSki.CanRecall(G.L, w);
                var r = new Rect(body.x + cell % columns * (width + gap), body.y + cell / columns * stride, width, h);
                string state = item.id == "float" && (w.Flags & (int)HarbourFlags.FloatBought) != 0 ? "OWNED" : null;
                if (ski)
                    state = w.JetSki.State switch
                    {
                        JetSkiState.Surfacing => "SURFACING",
                        JetSkiState.Afloat => w.JetSki.Rider >= 0 ? "IN USE" : recallSki ? "RECALL" : "AFLOAT",
                        _ => null,
                    };
                else if (item.id == "wrench" && w.Raid.Wrench) state = "OWNED";
                else if (slot >= 0)
                    state = w.Hardware[slot].State switch
                    {
                        HardwareState.Queued or HardwareState.Delivering => "IN DELIVERY",
                        HardwareState.Delivered => "ON RAFT",
                        HardwareState.Held => "CARRIED",
                        HardwareState.Placed => slot == (int)HardwareKind.ExtraServer ? "2/2 INSTALLED" : "INSTALLED",
                        _ => w.Racks[1].Installed && !DataCenter.Placed(w, HardwareKind.Rack) &&
                            (slot == (int)HardwareKind.Rack || DataCenter.IsServer((HardwareKind)slot)) ? "INSTALLED" : null,
                    };
                const float button = 152;
                LabUi.Panel(r, s, false, LabUi.ScreenPanel, state == null ? LabUi.ScreenLine : new Color(.45f, 1f, .45f, .4f));
                string title = slot == (int)HardwareKind.ExtraServer ? "SECOND SERVER MODULE" :
                    item.id == "flare" && w.Raid.FlareGun ? "FLARE REFILL" : item.title;
                if (slot == (int)HardwareKind.ExtraServer && state == "2/2 INSTALLED") title = item.title;
                LabUi.Text(new Rect(r.x + 17 * s, r.y + 6 * s, r.width - (button + 42) * s, 31 * s), title, 24 * s, LabUi.ScreenText, TextAnchor.MiddleLeft, true);
                string details = Startup.AtSea(w) && item.id == "salvage"
                    ? "Brings stranded cooling gear back to the raft." : item.flavour;
                LabUi.Text(new Rect(r.x + 17 * s, r.y + 39 * s, r.width - (button + 44) * s, h - 42 * s), details, 17 * s,
                    new Color(.75f, .95f, .75f), TextAnchor.UpperLeft, false, 0, true);
                bool unlocked = Startup.CanBuy(w, item.id);
                bool can = unlocked && (recallSki || (state == null && w.Money >= item.price)) && w.Phase != 1;
                string currency = "$" + item.price.ToString("N0");
                string label = state ?? (!unlocked ? "NEEDS COOLING PLANT" : slot >= 0 ? "ORDER " + currency : "BUY " + currency);
                if (LabUi.Button(new Rect(r.xMax - (button + 16) * s, r.center.y - 22 * s, button * s, 44 * s), label, 19 * s, s,
                    LabUi.ScreenLine, new Color(0, 0, 0, .3f), can))
                {
                    if (recallSki) G.RecallJetSki();
                    else G.Buy(i);
                }
            }
        }

        void Performance(Rect body, float s)
        {
            var w = G.W;
            var t = G.T;
            float rating = DataCenter.Rating(t, w);
            string grade = rating < .25f ? "POOR" : rating < .50f ? "FAIR" : rating < .8f ? "GOOD" : "EXCELLENT";
            Color gradeColor = rating < .25f ? LabUi.Red : rating < .8f ? LabUi.Amber : LabUi.Green;
            var top = new Rect(body.x, body.y, body.width, 119 * s);
            LabUi.Panel(top, s, false, LabUi.ScreenPanel, gradeColor);
            LabUi.Text(new Rect(top.x + 20 * s, top.y + 10 * s, top.width - 40 * s, 29 * s), "SERVER PERFORMANCE", 23 * s, LabUi.ScreenText, TextAnchor.MiddleLeft, true);
            LabUi.Text(new Rect(top.x + 20 * s, top.y + 10 * s, top.width - 40 * s, 29 * s), grade, 24 * s, gradeColor, TextAnchor.MiddleRight, true);
            LabUi.Segments(new Rect(top.x + 20 * s, top.y + 54 * s, top.width - 40 * s, 24 * s), 20, rating, gradeColor, s);
            LabUi.Text(new Rect(top.x + 20 * s, top.y + 81 * s, top.width - 40 * s, 25 * s), "POOR", 16 * s, LabUi.ScreenText);
            LabUi.Text(new Rect(top.x + 20 * s, top.y + 81 * s, top.width - 40 * s, 25 * s), "EXCELLENT", 16 * s, LabUi.ScreenText, TextAnchor.MiddleRight);

            float gap = 14 * s, cw = (body.width - 2 * gap) / 3;
            float y = top.yMax + gap;
            bool online = DataCenter.Online(t, w);
            float cooling = DataCenter.CoolingHealth(t, w);
            float hot = w.Racks[1].Installed ? Mathf.Max(w.Racks[0].Temp, w.Racks[1].Temp) : w.Racks[0].Temp;
            Card(0, "SEAWATER COOLING", $"{cooling:P0}", $"{w.Cooling:0.00} COOLING UNITS  ·  {hot:0} °C PEAK");
            Card(1, "COMPUTE POWER", $"{DataCenter.Compute(t, w):0.00} WORK/S", w.Racks[1].Installed ? "2 RACKS INSTALLED" : "1 RACK INSTALLED");
            Card(2, "NETWORK UPLINK", w.WorkstationLinked ? $"{t.uplinkMbps} MBPS" : "OFFLINE", w.WorkstationLinked ? "WIRED TO THE SERVER RACK" : "CONNECT THE WORKSTATION");
            y += 115 * s;
            Card(0, "SUBSCRIPTIONS", $"{w.Subscribers:N0}", $"{w.PublicRequests:N0} PUBLIC REQUESTS SERVED");
            Card(1, "PUBLIC SERVICE REVENUE", "$" + w.PublicEarned.ToString("N0"), "$" + (w.Subscribers * t.payPerRequest).ToString("N0") + " PER SERVED REQUEST");
            Card(2, "TOTAL REVENUE", "$" + w.Earned.ToString("N0"), "CONTRACTS + PUBLIC SERVICE");

            string status = online ? "ONLINE · ACCEPTING PUBLIC REQUESTS" : Raid.ServiceDisabled(w) ? "PAUSED · REPAIR RAID DAMAGE" :
                w.WorkstationLinked ? "PAUSED · RESTORE SEAWATER COOLING" :
                "OFFLINE · ASSEMBLE A SERVER RACK AND LINK THE WORKSTATION";
            LabUi.Text(new Rect(body.x + 4 * s, y + 126 * s, body.width - 8 * s, 36 * s), status, 21 * s,
                online ? LabUi.Green : LabUi.ScreenText, TextAnchor.MiddleLeft, true);

            void Card(int column, string title, string value, string detail)
            {
                var card = new Rect(body.x + column * (cw + gap), y, cw, 101 * s);
                LabUi.Panel(card, s, false, LabUi.ScreenPanel, LabUi.ScreenLine);
                LabUi.Text(new Rect(card.x + 13 * s, card.y + 5 * s, cw - 26 * s, 23 * s), title, 17 * s, LabUi.ScreenText);
                LabUi.Text(new Rect(card.x + 13 * s, card.y + 27 * s, cw - 26 * s, 39 * s), value, 30 * s, LabUi.ScreenLine, TextAnchor.MiddleLeft, true);
                LabUi.Text(new Rect(card.x + 13 * s, card.y + 66 * s, cw - 26 * s, 29 * s), detail, 15 * s, LabUi.ScreenText, TextAnchor.MiddleLeft, false, 0, true);
            }
        }
    }
}
