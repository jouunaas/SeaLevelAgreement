using System;
using System.Collections.Generic;
using UnityEngine;

namespace SLA.Net
{
    // Copied 2026-12-02 from Thalassophobia Scripts/Runtime/Net/SnapshotBuffer.cs (namespace changed only).

    /// <summary>Guest-side estimate of the host's clock: the least-delayed offset seen, drifting up
    /// slowly so it follows real changes. Remote things are drawn <see cref="Delay"/> in the past.</summary>
    public static class NetClock
    {
        public const double Delay = .11;
        static double offset;
        static bool known;

        public static double Local => Time.unscaledTimeAsDouble;

        public static void Observe(double hostTime)
        {
            double sample = Local - hostTime;
            if (!known || sample < offset) { offset = sample; known = true; }
            else offset += (sample - offset) * .02;
        }

        public static void Reset() => known = false;
        /// <summary>Host time now (on the host itself: its own clock).</summary>
        public static double HostNow => Local - (known ? offset : 0);
        public static double RenderTime => HostNow - Delay;
    }

    /// <summary>Timestamped states, interpolated at <see cref="NetClock.RenderTime"/>; if updates
    /// stop, extrapolates a short while, then holds.</summary>
    public sealed class SnapshotBuffer<T> where T : struct
    {
        readonly List<(double t, T s)> items = new();
        readonly Func<T, T, float, T> lerp;
        readonly Func<T, float, T> extrapolate;
        public const double MaxExtrapolate = .25;

        public SnapshotBuffer(Func<T, T, float, T> lerp, Func<T, float, T> extrapolate) { this.lerp = lerp; this.extrapolate = extrapolate; }

        public int Count => items.Count;
        public T Latest => items.Count > 0 ? items[items.Count - 1].s : default;
        public double LatestTime => items.Count > 0 ? items[items.Count - 1].t : double.NegativeInfinity;

        public void Add(double t, T s)
        {
            if (items.Count > 0 && t <= items[items.Count - 1].t) return;   // late or duplicate
            items.Add((t, s));
            if (items.Count > 24) items.RemoveAt(0);
        }

        public void Clear() => items.Clear();

        public bool Sample(double time, out T state)
        {
            state = default;
            if (items.Count == 0) return false;
            if (time <= items[0].t) { state = items[0].s; return true; }
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (items[i].t > time) continue;
                if (i == items.Count - 1)
                {
                    float ahead = (float)Math.Min(time - items[i].t, MaxExtrapolate);
                    state = extrapolate(items[i].s, ahead);
                }
                else
                {
                    var a = items[i]; var b = items[i + 1];
                    state = lerp(a.s, b.s, (float)((time - a.t) / Math.Max(1e-6, b.t - a.t)));
                }
                if (i > 1) items.RemoveRange(0, i - 1);
                return true;
            }
            state = items[0].s;
            return true;
        }
    }
}
