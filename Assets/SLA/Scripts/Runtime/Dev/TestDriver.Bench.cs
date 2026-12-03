using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SLA.Game;
using SLA.Net;
using SLA.Sim;
using UnityEngine;

namespace SLA.Dev
{
    // The busy-moment bench (Tools/sla.sh bench). Staged with dev verbs, named in the log: this measures frames, not the
    // economy. Uncapped (-slaFps=-1, no vsync); CPU/GPU times from FrameTimingManager (PlayerSettings.enableFrameTimingStats
    // is on), frame time from unscaledDeltaTime. A hidden or batchmode run is not an acceptance number (TOOL_GUIDE rule):
    // the report says which kind of run it was.
    public sealed partial class TestDriver
    {
        IEnumerator Bench()
        {
            yield return WaitFor(() => G.Playing && P != null, 20);
            if (!Check("playing", G.Playing && P != null)) yield break;
            Log($"INFO bench run: batchmode {Application.isBatchMode}, fps cap {Application.targetFrameRate}, vsync {QualitySettings.vSyncCount}, " +
                $"{Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), {SystemInfo.processorType}");

            // the busy moment: floating intake out, both racks and the heavy pump on a rush, the hose working, the sea
            // 1.5 m down (so the bed, the marks and the boat are all in view), with ambient + machine audio running
            Log("INFO dev: money 5000, prime, head latched low, sea 1.5 m down, heavy pump coupled (staging only)");
            G.Act(new MAct { Verb = Verb.Dev, A = 1, F = 5000 });
            yield return WaitFor(() => G.W.Money == 5000, 2);
            G.Buy(G.T.ShopIndex("float")); yield return WaitFor(() => Flag(HarbourFlags.FloatBought), 2);
            G.Buy(G.T.ShopIndex("rack2")); yield return WaitFor(() => Flag(HarbourFlags.Rack2), 2);
            yield return CarryCrate();
            G.Act(new MAct { Verb = Verb.Dev, A = 5, B = 1 });
            G.Act(new MAct { Verb = Verb.Dev, A = 3 });
            G.Act(new MAct { Verb = Verb.Dev, A = 2, F = 1.5f });
            G.Act(new MAct { Verb = Verb.Dev, A = 4 });
            yield return new WaitForSecondsRealtime(0.5f);
            if (G.W.Board != null && G.W.Board.Length > 0)
            {
                int rush = G.T.ContractIndex("rush600"); int pick = G.W.Board.Any(b => b == rush) ? rush : G.W.Board[0];
                G.Accept(pick);
            }
            yield return WaitFor(() => G.W.Contract >= 0, 3);
            G.Speed = 1f;
            Check("staged", Flag(HarbourFlags.FloatDeployed) && Flag(HarbourFlags.Rack2) && Flag(HarbourFlags.HeavyCoupled) && G.W.Contract >= 0, State());

            var views = new (string name, Vector3 feet, Vector3 look)[]
            {
                ("deck", OnDeck(-1.6f, -2.6f), OnDeck(0.5f, 4.5f) + Vector3.up * 1.2f),          // racks, tower steam, hoses, pump
                ("quay", new Vector3(-6f, G.L.QuayTop, -10.6f), new Vector3(6f, -1f, 14f)),       // the whole harbour, sea, boat
            };
            float seconds = Args.Float("-slaBenchSeconds", 15f);
            var summary = new List<string>();
            foreach (var v in views)
            {
                P.Teleport(v.feet, 0); Face(v.look);
                yield return new WaitForSecondsRealtime(3f);   // settle: streaming, first-use shader variants
                yield return Measure(v.name, seconds, summary);
                Shot("bench_" + v.name, true);
            }
            foreach (var s in summary) Log(s);
            Finish();
        }

        IEnumerator Measure(string view, float seconds, List<string> summary)
        {
            var dt = new List<float>(4096); var cpu = new List<double>(4096); var gpu = new List<double>(4096);
            var worst = new List<(float dt, double cpu, double gpu, float t, int gc)>();
            var buf = new FrameTiming[1];
            using var alloc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame");
            long allocSum = 0; int allocN = 0;
            int gc0 = System.GC.CollectionCount(0), gcPrev = gc0;
            long mem0 = System.GC.GetTotalMemory(false);
            float t0 = Time.realtimeSinceStartup;
            yield return null;
            while (Time.realtimeSinceStartup - t0 < seconds)
            {
                FrameTimingManager.CaptureFrameTimings();
                double c = 0, g = 0;
                if (FrameTimingManager.GetLatestTimings(1, buf) > 0) { c = buf[0].cpuFrameTime; g = buf[0].gpuFrameTime; }
                float d = Time.unscaledDeltaTime * 1000f;
                int gcNow = System.GC.CollectionCount(0);
                dt.Add(d); cpu.Add(c); gpu.Add(g);
                if (alloc.Valid) { allocSum += alloc.LastValue; allocN++; }
                worst.Add((d, c, g, Time.realtimeSinceStartup - t0, gcNow - gcPrev)); gcPrev = gcNow;
                yield return null;
            }
            int gcs = System.GC.CollectionCount(0) - gc0;
            long mem1 = System.GC.GetTotalMemory(false);
            string Pf(List<float> l, float q) { var s = l.OrderBy(x => x).ToList(); return s[Mathf.Clamp((int)(q * (s.Count - 1)), 0, s.Count - 1)].ToString("0.00"); }
            string Pd(List<double> l, float q) { var s = l.Where(x => x > 0).OrderBy(x => x).ToList(); return s.Count == 0 ? "n/a" : s[Mathf.Clamp((int)(q * (s.Count - 1)), 0, s.Count - 1)].ToString("0.00"); }
            var line = $"BENCH {view} frames {dt.Count} in {seconds:0} s ({dt.Count / seconds:0} fps) | frame ms p50 {Pf(dt, 0.5f)} p95 {Pf(dt, 0.95f)} p99 {Pf(dt, 0.99f)} max {dt.Max():0.00} " +
                       $"| cpu p50 {Pd(cpu, 0.5f)} p95 {Pd(cpu, 0.95f)} max {Pd(cpu, 1f)} | gpu p50 {Pd(gpu, 0.5f)} p95 {Pd(gpu, 0.95f)} max {Pd(gpu, 1f)} " +
                       $"| GC alloc {(allocN > 0 ? (allocSum / (float)allocN / 1024f).ToString("0.00") + " KB/frame" : "n/a")}, gen0 GCs {gcs}, managed heap {mem0 / 1048576f:0.0} -> {mem1 / 1048576f:0.0} MB | over 33 ms: {dt.Count(x => x > 33.3f)}";
            summary.Add(line);
            var sb = new StringBuilder($"INFO {view} worst frames:");
            foreach (var w in worst.OrderByDescending(w => w.dt).Take(5)) sb.Append($" [{w.dt:0.0} ms at {w.t:0.00} s, cpu {w.cpu:0.0}, gpu {w.gpu:0.0}{(w.gc > 0 ? ", GC" : "")}]");
            summary.Add(sb.ToString());
        }
    }
}
