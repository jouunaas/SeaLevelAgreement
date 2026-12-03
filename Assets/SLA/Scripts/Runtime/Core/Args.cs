using System;
using UnityEngine;

namespace SLA
{
    /// <summary>Command-line flags (-sla*), pattern from MoneyBin Net/Messages.cs Args and Thalassophobia Core/CommandLine.
    /// Every test or capture flag also mutes the game (owner rule: agent-launched runs are muted).</summary>
    public static class Args
    {
        static string[] _all;
        public static string[] All => _all ??= Environment.GetCommandLineArgs();

        public static bool Has(string flag)
        {
            foreach (var a in All) if (a.Equals(flag, StringComparison.OrdinalIgnoreCase) || a.StartsWith(flag + "=", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>-flag=value or -flag value.</summary>
        public static string Get(string flag, string fallback = null)
        {
            var a = All;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i].StartsWith(flag + "=", StringComparison.OrdinalIgnoreCase)) return a[i].Substring(flag.Length + 1).Trim('"');
                if (a[i].Equals(flag, StringComparison.OrdinalIgnoreCase) && i + 1 < a.Length && !a[i + 1].StartsWith("-")) return a[i + 1];
            }
            return fallback;
        }

        public static int Int(string flag, int fallback) => int.TryParse(Get(flag), out var v) ? v : fallback;
        public static float Float(string flag, float fallback) =>
            float.TryParse(Get(flag), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;

        /// <summary>Automated runs: never lock the cursor, never make a sound.</summary>
        public static bool Automated => Has("-slaCapture") || Has("-slaTest") || Has("-slaProbe") || Has("-slaBench") || Has("-slaMute") || Application.isBatchMode;
        public static bool Offscreen => Has("-slaOffscreen") || Application.isBatchMode;
    }
}
