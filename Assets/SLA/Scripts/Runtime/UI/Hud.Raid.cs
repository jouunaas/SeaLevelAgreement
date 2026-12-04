using SLA.Net;
using SLA.Sim;
using UnityEngine;

namespace SLA.UI
{
    public sealed partial class Hud
    {
        float _raidHitUntil;
        public void RaidHit() => _raidHitUntil = Time.unscaledTime + .42f;

        void DrawRaidHit()
        {
            float alpha = Mathf.Clamp01((_raidHitUntil - Time.unscaledTime) / .42f) * .32f;
            if (alpha <= 0) return;
            var shade = new Color(.75f, .022f, .025f, alpha);
            float border = 32 * S;
            LabUi.Box(new Rect(0, 0, HudScreen.W, border), shade);
            LabUi.Box(new Rect(0, HudScreen.H - border, HudScreen.W, border), shade);
            LabUi.Box(new Rect(0, border, border, HudScreen.H - border * 2), shade);
            LabUi.Box(new Rect(HudScreen.W - border, border, border, HudScreen.H - border * 2), shade);
        }

        void RaidStatus()
        {
            var w = G.W;
            if (!Startup.AtSea(w)) return;
            var raid = w.Raid;
            float s = S;
            int health = Raid.Health(w, G.Me);
            bool fighting = raid.Phase is RaidPhase.Approaching or RaidPhase.Attacking;
            if (fighting || health < Raid.MaxDamage || raid.HullDamage + raid.ComputerDamage + raid.RackDamage > 0)
            {
                var p = new Rect(HudScreen.W - 306 * s, 18 * s, 286 * s, 84 * s);
                LabUi.Panel(p, s, false, LabUi.PanelBg, fighting ? LabUi.Red : LabUi.Line);
                string heading = raid.Phase == RaidPhase.Approaching ? "RAIDER BOAT INBOUND" :
                    raid.Phase == RaidPhase.Attacking ? "RAID IN PROGRESS" : "CONDITION";
                LabUi.Text(new Rect(p.x + 12 * s, p.y + 3 * s, p.width - 24 * s, 23 * s), heading,
                    17 * s, fighting ? LabUi.Red : LabUi.Gold);
                LabUi.Text(new Rect(p.x + 12 * s, p.y + 27 * s, p.width - 24 * s, 23 * s),
                    $"HEALTH {health}%   HULL {100 - raid.HullDamage}%", 19 * s, LabUi.White);
                LabUi.Text(new Rect(p.x + 12 * s, p.y + 51 * s, p.width - 24 * s, 23 * s),
                    $"PC {100 - raid.ComputerDamage}%   RACK {100 - raid.RackDamage}%", 18 * s, LabUi.White);
            }
            if (!raid.Wrench && !raid.FlareGun && raid.Bandages == 0 && !raid.Rifle) return;
            float width = Mathf.Min(402 * s, HudScreen.W - 28 * s);
            var bar = new Rect(HudScreen.W - width - 18 * s, HudScreen.H - 62 * s, width, 41 * s);
            // Leave room for the equipment hotbar on narrow windows.
            if (HudScreen.W / s < 1570) bar.y -= 50 * s;
            LabUi.Panel(bar, s, false, LabUi.PanelBg);
            float cell = width * .25f;
            Tool(0, RaidTool.Wrench, "6 WRENCH");
            Tool(1, RaidTool.Flare, $"7 FLARE {raid.FlareRounds}");
            Tool(2, RaidTool.Bandage, $"8 MED {raid.Bandages}");
            Tool(3, RaidTool.Rifle, $"9 RIFLE {raid.RifleRounds}");

            void Tool(int column, RaidTool tool, string label)
            {
                if (!Raid.Owned(w, tool)) return;
                bool selected = G.Player && G.Player.SelectedTool == tool;
                var area = new Rect(bar.x + column * cell, bar.y, cell, bar.height);
                LabUi.Text(area, label, 15 * s, selected ? LabUi.Gold : LabUi.White, TextAnchor.MiddleCenter);
            }
        }

        void RepairGame()
        {
            var state = G.W.Raid;
            float s = S;
            float width = Mathf.Min(620 * s, HudScreen.W - 44 * s);
            var panel = new Rect((HudScreen.W - width) / 2f, HudScreen.H * .36f, width, 218 * s);
            LabUi.Panel(panel, s, true);
            LabUi.Text(new Rect(panel.x + 22 * s, panel.y + 12 * s, width - 44 * s, 31 * s),
                $"REPAIR {Raid.Name(state.Repair)}   ${Raid.RepairCost(G.T, state.Repair)}", 26 * s, LabUi.Gold, heavyFace: true);
            var track = new Rect(panel.x + 22 * s, panel.y + 88 * s, width - 44 * s, 34 * s);
            if (state.Repair == RaidRepair.Rack)
            {
                LabUi.Text(new Rect(panel.x + 22 * s, panel.y + 52 * s, width - 44 * s, 27 * s),
                    $"RECONNECT PORTS IN ORDER   {state.RepairStep}/{Raid.RepairSteps}", 17 * s, LabUi.White);
                float cell = track.width / 3;
                for (int step = 0; step < Raid.RepairSteps; step++)
                    LabUi.Text(new Rect(track.x + step * cell, track.y - 7 * s, cell, 35 * s),
                        Raid.RackPort(state, step).ToString(), 22 * s, step < state.RepairStep ? LabUi.Green : LabUi.White,
                        TextAnchor.MiddleCenter);
                for (short port = 1; port <= 3; port++)
                {
                    if (LabUi.Button(new Rect(track.x + (port - 1) * cell, track.y + 34 * s, cell - 8 * s, 28 * s),
                        $"PORT {port}", 17 * s, s, LabUi.ScreenLine, LabUi.ScreenPanel)) G.TapRaidRepair(port);
                }
            }
            else
            {
                LabUi.Text(new Rect(panel.x + 22 * s, panel.y + 52 * s, width - 44 * s, 27 * s),
                    $"STOP THE MARKER IN THE GREEN   {state.RepairStep}/{Raid.RepairSteps}", 17 * s, LabUi.White);
                LabUi.Box(track, new Color(.19f, .22f, .22f));
                float goal = Raid.RepairCenter(state.RepairStep);
                LabUi.Box(new Rect(track.x + track.width * (goal - G.T.raidRepairWindow), track.y,
                    track.width * (G.T.raidRepairWindow * 2f), track.height), LabUi.Green);
                float marker = Raid.Marker(state.RepairClock, G.T);
                LabUi.Box(new Rect(track.x + track.width * marker - 2 * s, track.y - 5 * s, 4 * s, track.height + 10 * s), LabUi.White);
                if (LabUi.Button(new Rect(panel.x + 22 * s, panel.yMax - 66 * s, 178 * s, 44 * s),
                    "LOCK IN [E]", 19 * s, s, LabUi.ScreenLine, LabUi.ScreenPanel)) G.TapRaidRepair();
            }
            if (LabUi.Button(new Rect(panel.xMax - 191 * s, panel.yMax - 66 * s, 169 * s, 44 * s),
                "CANCEL [ESC]", 18 * s, s, LabUi.Line, LabUi.PanelBg)) G.Act(new MAct { Verb = Verb.RaidRepairCancel });
            Toasts();
        }
    }
}
