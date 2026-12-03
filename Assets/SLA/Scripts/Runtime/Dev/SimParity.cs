using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SLA.Net;
using SLA.Sim;
using SLA.World;
using UnityEngine;

namespace SLA.Dev
{
    /// <summary>
    /// -slaTest=sim -slaTrace=&lt;pacing trace.json&gt;: replays Tools/pacing.py's crew actions through HarbourSim at the
    /// same step indices and compares the states pacing recorded (every 10 steps). The water, money and machine
    /// equations are shared by design; this proves the C# copy did not drift. Beats (payouts, prime changes, the first
    /// rack throttle) must land within 2 s of pacing's (Docs/BUILD_PLAN.md M1).
    /// </summary>
    public sealed class SimParity : MonoBehaviour
    {
        void Start()
        {
            Capture.Open(Args.Get("-slaCapture", "Captures/test-sim"));
            int rc = 1;
            try { rc = Run(Args.Get("-slaTrace")) ? 0 : 1; }
            catch (System.Exception e) { Capture.Log("FAIL exception " + e); }
            Capture.Log(rc == 0 ? "RESULT PASS" : "RESULT FAIL");
            Application.Quit(rc);
        }

        struct State { public int i; public float t, drop, cooling, temp, work; public int money, dogs; public bool primed; }

        static bool Run(string tracePath)
        {
            if (string.IsNullOrEmpty(tracePath) || !File.Exists(tracePath)) return Capture.Check("trace", false, "no trace file: " + tracePath);
            var j = Json.Parse(File.ReadAllText(tracePath));
            float dt = j.F("dt");
            var acts = new List<(int i, string verb, string arg)>();
            foreach (var a in j.Arr("acts")) { var l = (List<object>)a; acts.Add(((int)(double)l[0], (string)l[1], (string)l[2])); }
            var want = new List<State>();
            foreach (var s in j.Arr("states"))
                want.Add(new State { i = s.I("i"), t = s.F("t"), drop = s.F("drop"), cooling = s.F("cooling"), temp = s.F("temp"), work = s.F("work"), money = s.I("money"), dogs = s.I("dogs"), primed = s.B("primed") });
            Capture.Log($"INFO trace {acts.Count} acts, {want.Count} states, dt {dt}");

            var T = Tuning.I; var L = Layout.I;
            var sim = new HarbourSim(T, L) { ParityIntake = "deck" };
            var got = new List<State>();
            int ai = 0, last = want[want.Count - 1].i;
            for (int i = 0; i <= last; i++)
            {
                while (ai < acts.Count && acts[ai].i == i) { Act(sim, acts[ai].verb, acts[ai].arg); ai++; }
                if (i % 10 == 0)
                {
                    float temp = sim.W.Racks[0].Temp;
                    if (sim.W.Racks[1].Installed) temp = Mathf.Max(temp, sim.W.Racks[1].Temp);
                    got.Add(new State { i = i, t = (float)sim.W.SimTime, drop = sim.Drop, cooling = sim.W.Cooling, temp = temp, work = sim.W.Work, money = sim.W.Money, dogs = sim.W.Dogs, primed = sim.W.Primed });
                }
                sim.Real += dt;
                sim.Step(dt, dt);
                sim.Events.Clear();
            }

            using (var csv = new StreamWriter(Path.Combine(Capture.Dir, "states.csv")))
            {
                csv.WriteLine("i,t,p_drop,c_drop,p_money,c_money,p_primed,c_primed,p_cool,c_cool,p_temp,c_temp,p_work,c_work");
                for (int k = 0; k < Mathf.Min(want.Count, got.Count); k++)
                {
                    var w = want[k]; var g = got[k];
                    csv.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0},{1:0.0},{2:0.0000},{3:0.0000},{4},{5},{6},{7},{8:0.0000},{9:0.0000},{10:0.00},{11:0.00},{12:0.00},{13:0.00}",
                        w.i, w.t, w.drop, g.drop, w.money, g.money, w.primed ? 1 : 0, g.primed ? 1 : 0, w.cooling, g.cooling, w.temp, g.temp, w.work, g.work));
                }
            }

            // per-state errors
            float eDrop = 0, eTemp = 0, eCool = 0; int moneyOff = 0, primedOff = 0, n = Mathf.Min(want.Count, got.Count);
            int firstOff = -1;
            for (int k = 0; k < n; k++)
            {
                var w = want[k]; var g = got[k];
                eDrop = Mathf.Max(eDrop, Mathf.Abs(w.drop - g.drop));
                eTemp = Mathf.Max(eTemp, Mathf.Abs(w.temp - g.temp));
                eCool = Mathf.Max(eCool, Mathf.Abs(w.cooling - g.cooling));
                if (w.money != g.money) moneyOff++;
                if (w.primed != g.primed) primedOff++;
                if (firstOff < 0 && (w.money != g.money || w.primed != g.primed || Mathf.Abs(w.drop - g.drop) > 0.01f))
                {
                    firstOff = k;
                    Capture.Log($"INFO first difference at t {w.t:0.0}: pacing drop {w.drop:0.000} money {w.money} primed {w.primed} temp {w.temp:0.0} | C# drop {g.drop:0.000} money {g.money} primed {g.primed} temp {g.temp:0.0}");
                }
            }
            Capture.Log($"INFO max |drop| {eDrop:0.0000} m, max |temp| {eTemp:0.00} C, max |cooling| {eCool:0.0000}, money differs in {moneyOff}/{n} states, primed in {primedOff}/{n}");

            // beats: payouts, prime changes, the first throttle (temp over rackThrottleC)
            var bw = Beats(want, T); var bg = Beats(got, T);
            bool beatsOk = bw.Count == bg.Count;
            float worst = 0;
            for (int k = 0; k < Mathf.Min(bw.Count, bg.Count); k++)
            {
                float d = Mathf.Abs(bw[k].t - bg[k].t);
                bool same = bw[k].what == bg[k].what;
                worst = Mathf.Max(worst, same ? d : 999f);
                Capture.Log($"beat {bw[k].t,7:0.0}s {bw[k].what,-28} C# {bg[k].t,7:0.0}s {bg[k].what}{(same && d <= 2f ? "" : "  <-- DIFFERS")}");
            }
            if (bw.Count != bg.Count) Capture.Log($"INFO beat counts differ: pacing {bw.Count}, C# {bg.Count}");
            var we = want[n - 1]; var ge = got[n - 1];
            Capture.Log($"INFO end t {we.t:0.0}: pacing drop {we.drop:0.000} money {we.money} dogs {we.dogs} | C# drop {ge.drop:0.000} money {ge.money} dogs {ge.dogs}");
            bool ok = true;
            ok &= Capture.Check("sim_states", n == want.Count, $"{n}/{want.Count}");
            ok &= Capture.Check("sim_drop", eDrop <= 0.02f, $"max {eDrop:0.0000} m (<= 0.02)");
            ok &= Capture.Check("sim_beats", beatsOk && worst <= 2f, $"{bg.Count} beats, worst {worst:0.0} s (<= 2)");
            ok &= Capture.Check("sim_end", Mathf.Abs(we.drop - ge.drop) <= 0.02f && we.money == ge.money && we.dogs == ge.dogs, "end drop, money and dogs");
            return ok;
        }

        static List<(float t, string what)> Beats(List<State> s, Tuning T)
        {
            var b = new List<(float, string)>();
            bool throttled = false;
            for (int k = 1; k < s.Count; k++)
            {
                if (s[k].money > s[k - 1].money) b.Add((s[k].t, "paid +" + (s[k].money - s[k - 1].money)));
                if (s[k].money < s[k - 1].money) b.Add((s[k].t, "spent " + (s[k - 1].money - s[k].money)));
                if (s[k].primed != s[k - 1].primed) b.Add((s[k].t, s[k].primed ? "primed" : "prime lost"));
                if (!throttled && s[k].temp > T.rackThrottleC) { throttled = true; b.Add((s[k].t, "first throttle")); }
                if (s[k - 1].drop < T.revealWalkDrop && s[k].drop >= T.revealWalkDrop) b.Add((s[k].t, "spit walkable"));
            }
            return b;
        }

        static void Act(HarbourSim sim, string verb, string arg)
        {
            const sbyte P = 0;
            switch (verb)
            {
                case "intake":
                {
                    var parts = arg.Split(' ');
                    sim.ParityIntake = parts[0];
                    if (parts.Length > 1) sim.ParityHeldY = float.Parse(parts[1], CultureInfo.InvariantCulture);
                    if (parts[0] == "float") { sim.W.Flags |= (int)HarbourFlags.FloatDeployed; sim.RefreshBoard(); }
                    break;
                }
                case "prime": sim.Apply(P, new MAct { Verb = Verb.Dev, A = 3 }); break;
                case "accept": sim.Apply(P, new MAct { Verb = Verb.Accept, A = (short)sim.T.ContractIndex(arg) }); break;
                case "buy":
                    sim.Players[P] = new PlayerWire { Pos = sim.L.OnFloat(sim.L.Terminal, sim.W.FloatY) };
                    sim.Apply(P, new MAct { Verb = Verb.Buy, A = (short)sim.T.ShopIndex(arg),
                        B = (short)(DataCenter.OrderSlot(sim.W, DataCenter.ShopSlot(arg)) + 1) });
                    sim.Players.Remove(P);
                    break;
                case "assemble": sim.InstallExpansionRack(); break;
                case "heavy": sim.Apply(P, new MAct { Verb = Verb.Dev, A = 4 }); break;
                default: Capture.Log("INFO unknown act " + verb); break;
            }
        }
    }
}
