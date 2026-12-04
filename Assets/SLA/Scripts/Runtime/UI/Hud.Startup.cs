using System.Collections.Generic;
using SLA.Net;
using SLA.Sim;
using UnityEngine;

namespace SLA.UI
{
    public sealed partial class Hud
    {
        internal int LaptopTab { get; set; }
        readonly string[] _typedPrompts = new string[Startup.Applicants.Length];
        readonly short[] _draftRequests = new short[Startup.Applicants.Length];
        readonly List<(string name, int strikes, float at)> _subscriberFeedback = new(2);

        public void SubscriberFailed(string name, int strikes)
        {
            if (_subscriberFeedback.Count == 2) _subscriberFeedback.RemoveAt(0);
            _subscriberFeedback.Add((name, strikes, Time.unscaledTime));
        }

        void SubscriberFeedback(bool laptop = false)
        {
            float s = S;
            float y = HudScreen.H - (laptop ? 140 : 76) * s;
            float width = Mathf.Min(308 * s, HudScreen.W * .38f);
            for (int i = _subscriberFeedback.Count - 1; i >= 0; i--)
            {
                var (name, strikes, at) = _subscriberFeedback[i];
                if (Time.unscaledTime - at > 5) continue;
                var card = new Rect(HudScreen.W - width - (laptop ? HudScreen.W * .10f + 26 * s : 20 * s), y - 58 * s, width, 58 * s);
                LabUi.Panel(card, s, false, LabUi.PanelBg, LabUi.Red);
                LabUi.Text(new Rect(card.x + 10 * s, card.y, 38 * s, card.height), ":(", 28 * s, LabUi.Red, TextAnchor.MiddleCenter);
                var text = new Rect(card.x + 54 * s, card.y + 3 * s, width - 63 * s, 26 * s);
                LabUi.Text(text, name, 22 * s, LabUi.White);
                text.y += 25 * s;
                string status = Mathf.Abs(strikes) >= Startup.FailureLimit ? "SUBSCRIPTION CANCELLED" :
                    strikes < 0 ? $"REQUEST EXPIRED  ·  {-strikes}/{Startup.FailureLimit}" : $"WRONG PROMPT  ·  {strikes}/{Startup.FailureLimit}";
                LabUi.Text(text, status, 16 * s, LabUi.Red);
                y -= 65 * s;
            }
        }

        string StartupTip(in WorldWire w)
        {
            if (Startup.CanDepart(w)) return "TUTORIAL COMPLETE. GO TO THE MAIN TERMINAL AND SELECT START GAME.";
            if (!w.Startup.Enabled || DataCenter.Ready(w)) return null;
            var desk = w.Hardware[(int)HardwareKind.Table].State;
            var laptop = w.Hardware[(int)HardwareKind.Laptop].State;
            if (desk == HardwareState.Unordered || laptop == HardwareState.Unordered)
                return "OPEN THE SUPPLY TERMINAL ON YOUR LEFT AND ORDER A WORK TABLE AND STARTER LAPTOP.";
            if (desk < HardwareState.Delivered || laptop < HardwareState.Delivered)
                return "YOUR STARTER KIT IS IN DELIVERY. WATCH THE MARKED LANDING AREA.";
            if (desk != HardwareState.Placed) return "PICK UP THE TABLE, SELECT ITS HOTBAR SLOT, AND PLACE IT ON THE DECK.";
            if (laptop != HardwareState.Placed) return "PICK UP THE LAPTOP, THEN AIM AT THE TABLE TO PLACE IT.";
            if (!w.Startup.LaptopOpened) return "LOOK AT THE LAPTOP AND PRESS E TO OPEN IT.";
            if (w.Startup.ManualCompleted == 0) return "ACCEPT A SUBSCRIBER ON THE LAPTOP AND TYPE THEIR REQUEST TO EARN YOUR FIRST PAYOUT.";
            if (w.Racks[1].Installed && !Startup.Plant(w)) return DataCenter.CoolingSetupProblem(G.L, w);
            if (!DataCenter.Placed(w, HardwareKind.Computer)) return "EARN MORE ON THE LAPTOP, THEN ORDER A PC KIT FROM THE SUPPLY TERMINAL. IT FITS BESIDE THE LAPTOP.";
            if (!w.Racks[1].Installed) return "ORDER A SERVER RACK AND MODULE. PLACE THE RACK AND FIT THE MODULE.";
            return "USE E ON THE DESKTOP PC TO CONNECT IT TO THE RACK. PRIME THE SEAWATER SYSTEM TO START AUTOMATING.";
        }

        void Barrel()
        {
            float s = S;
            var r = new Rect(HudScreen.W * .5f - 230*s, HudScreen.H * .5f - 238*s, 460*s, 476*s);
            LabUi.Panel(r, s);
            LabUi.Text(new Rect(r.x + 22*s, r.y + 12*s, 285*s, 38*s), "SALVAGE BARREL", 27*s, LabUi.White);
            if (LabUi.Button(new Rect(r.xMax - 102*s, r.y + 15*s, 82*s, 32*s),
                "CLOSE", 16*s, s, LabUi.Line, LabUi.PanelBg, textC: LabUi.White)) G.BarrelOpen = false;
            for (byte kind = SalvageInventory.Planks; kind < SalvageInventory.FirstGpu + SalvageInventory.GpuTiers; kind++)
            {
                float y = r.y + (61 + (kind - 1) * 47)*s;
                int count = SalvageInventory.Stock(G.W, kind);
                PencilHud.Item(new Rect(r.x + 20*s, y, 42*s, 42*s), SalvageInventory.HotbarOffset + kind);
                LabUi.Text(new Rect(r.x + 74*s, y, 255*s, 42*s), $"{SalvageInventory.Name(kind)}  ×{count}", 19*s, LabUi.White);
                if (LabUi.Button(new Rect(r.xMax - 112*s, y + 4*s, 90*s, 34*s),
                    "TAKE", 16*s, s, LabUi.Line, LabUi.PanelBg, count > 0, LabUi.White))
                    G.Act(new MAct { Verb = Verb.TakeSalvage, A = kind });
            }
            var selected = SalvageInventory.Stack(G.W, G.Me);
            string label = selected.Kind > 0 ? $"STORE {SalvageInventory.Name(selected.Kind)} ×{selected.Count}" : "SELECT SALVAGE IN THE HOTBAR TO STORE IT";
            if (LabUi.Button(new Rect(r.x + 22*s, r.yMax - 59*s, r.width - 44*s, 39*s),
                label, 17*s, s, LabUi.Line, LabUi.PanelBg, selected.Kind > 0, LabUi.White))
                G.Act(new MAct { Verb = Verb.StoreSalvage });
            Hotbar();
        }

        void Laptop()
        {
            var w = G.W;
            if (w.Startup.Jobs == null) return;
            float s = S;
            var frame = new Rect(HudScreen.W * .10f, 68 * s, HudScreen.W * .80f, HudScreen.H - 136 * s);
            LabUi.Panel(frame, s, true, LabUi.ScreenBg, LabUi.ScreenLine);
            var heading = new Rect(frame.x + 26 * s, frame.y + 14 * s, frame.width - 52 * s, 38 * s);
            LabUi.Text(heading, "STARTER LAPTOP", 31 * s, LabUi.ScreenText, TextAnchor.MiddleLeft, true);
            LabUi.Text(heading, $"BALANCE ${w.Money:N0}", 25 * s, LabUi.Gold, TextAnchor.MiddleRight, true);
            var left = new Rect(heading.x, frame.y + 69 * s, Mathf.Min(270 * s, heading.width * .48f), 44 * s);
            var right = new Rect(left.xMax + 14 * s, left.y, left.width, left.height);
            if (LaptopButton(left, "SUBSCRIPTION SERVICE", LaptopTab == 0)) LaptopTab = 0;
            if (LaptopButton(right, "SUBSCRIBER AI PROMPTS", LaptopTab == 1)) LaptopTab = 1;
            bool showPrompts = LaptopTab == 1;
            bool online = DataCenter.Online(G.T, w);
            float y = left.yMax + 20 * s;
            for (int i = 0; i < w.Startup.Jobs.Length; i++)
            {
                var job = w.Startup.Jobs[i];
                float height = (showPrompts ? 126 : 70) * s;
                var row = new Rect(heading.x, y, heading.width, height);
                LabUi.Panel(row, s, false, LabUi.ScreenPanel, LabUi.ScreenLine);
                LabUi.Text(new Rect(row.x + 16 * s, row.y + 5 * s, row.width - 32 * s, 34 * s),
                    job.Name, 24 * s, LabUi.ScreenText, TextAnchor.MiddleLeft, true);
                var button = new Rect(row.xMax - 186 * s, row.y + 15 * s, 168 * s, 40 * s);
                var field = new Rect(row.x + 16 * s, row.y + 76 * s, row.width - 206 * s, 35 * s);
                bool waiting = job.State == PromptState.Waiting && !online;
                if (showPrompts) PromptField(i, job.Request, field, waiting, s);
                if (!showPrompts)
                {
                    if (job.State == PromptState.Applicant && !online)
                    {
                        if (LaptopButton(button, "ACCEPT"))
                        {
                            G.Act(new MAct { Verb = Verb.AcceptSubscriber, A = (short)i });
                            LaptopTab = 1;
                        }
                    }
                    else
                        LabUi.Text(button, job.State == PromptState.Cancelled ? "CANCELLED" :
                            job.State == PromptState.Applicant ? "AUTOMATED" : $"SUBSCRIBED  {job.Failures}/{Startup.FailureLimit}",
                            19 * s, job.State == PromptState.Cancelled ? LabUi.Red : LabUi.Green, TextAnchor.MiddleCenter);
                }
                else if (waiting)
                {
                    LabUi.Text(new Rect(row.x + 16 * s, row.y + 34 * s, row.width - 32 * s, 40 * s),
                        Startup.RequestedPrompt(job), 20 * s, LabUi.ScreenText, TextAnchor.MiddleLeft, false, 0, true);
                    LabUi.Text(new Rect(row.x + 16 * s, row.y + 5 * s, row.width - 32 * s, 34 * s),
                        $"{Mathf.CeilToInt(job.Seconds)}s left  ·  ${G.T.manualPay}", 18 * s, LabUi.Gold, TextAnchor.MiddleRight);
                    button.y = field.y;
                    if (LaptopButton(button, "RENDER"))
                        G.Act(new MAct { Verb = Verb.SubmitPrompt, A = (short)i, B = job.Request, Text = _typedPrompts[i] ?? "" });
                }
                else
                {
                    var status = new Rect(row.x + 16 * s, row.y + 41 * s, row.width - 32 * s, 28 * s);
                    if (job.State == PromptState.Rendering)
                    {
                        LabUi.Text(status, $"RENDERING  ·  {Mathf.CeilToInt(job.Seconds)}s", 20 * s, LabUi.Gold);
                        status.y += 38 * s;
                        status.height = 15 * s;
                        LabUi.Segments(status, 18, 1f - job.Seconds / G.T.renderSeconds, LabUi.Green, s);
                    }
                    else
                        LabUi.Text(status, job.State == PromptState.Cancelled ? "SUBSCRIPTION CANCELLED" :
                            online ? "REQUESTS ARE HANDLED BY THE DESKTOP PC" :
                            job.State == PromptState.Applicant ? "ACCEPT IN SUBSCRIPTION SERVICE" : $"NEXT REQUEST IN {Mathf.CeilToInt(job.Seconds)}s",
                            19 * s, LabUi.ScreenText);
                }
                y += height + 12 * s;
            }
            if (LaptopButton(new Rect(frame.xMax - 218 * s, frame.yMax - 60 * s, 192 * s, 42 * s), "CLOSE [ESC]")) G.LaptopOpen = false;
            if (_popLabel == "LAPTOP PROMPT PAID" && Time.unscaledTime - _popAt < 2.6f)
                LabUi.Text(new Rect(heading.x, frame.yMax - 60 * s, heading.width - 210 * s, 42 * s),
                    $"PROMPT DELIVERED  +${_pop}", 21 * s, LabUi.Green, TextAnchor.MiddleLeft, true);
            Toasts();
            SubscriberFeedback(true);

            bool LaptopButton(Rect rect, string label, bool selected = false) =>
                LabUi.Button(rect, label, 19 * s, s, LabUi.ScreenLine, selected ? LabUi.ScreenPanel : LabUi.PanelBg, true, LabUi.ScreenText);
        }

        void PromptField(int slot, short request, Rect field, bool waiting, float scale)
        {
            if (LabUi.Recording) return;
            string control = $"subscriber-prompt-{slot}";
            if (_draftRequests[slot] != request)
            {
                _draftRequests[slot] = request;
                _typedPrompts[slot] = "";
            }
            if (!waiting && GUI.GetNameOfFocusedControl() == control) GUI.FocusControl("");
            // IMGUI allocates text field IDs in draw order. Keep a field in every slot even while it has no request.
            GUI.SetNextControlName(control);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && waiting;
            string value = GUI.TextField(field, waiting ? _typedPrompts[slot] ?? "" : "", 200, waiting ? Field(scale) : GUIStyle.none);
            GUI.enabled = enabled;
            if (waiting) _typedPrompts[slot] = value;
        }
    }
}
