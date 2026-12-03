using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SLA
{
    /// <summary>
    /// A small JSON reader/writer (objects → Dictionary, arrays → List, numbers → double) for tuning.json and layout.json,
    /// which JsonUtility cannot read (nested arrays). Invariant culture throughout.
    /// </summary>
    public static class Json
    {
        public static object Parse(string s) { int i = 0; var v = Value(s, ref i); return v; }

        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static object Value(string s, ref int i)
        {
            Ws(s, ref i);
            char c = s[i];
            if (c == '{')
            {
                var d = new Dictionary<string, object>(); i++;
                Ws(s, ref i);
                if (s[i] == '}') { i++; return d; }
                while (true)
                {
                    Ws(s, ref i); string k = Str(s, ref i); Ws(s, ref i); i++; // ':'
                    d[k] = Value(s, ref i); Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    i++; return d;   // '}'
                }
            }
            if (c == '[')
            {
                var l = new List<object>(); i++;
                Ws(s, ref i);
                if (s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(Value(s, ref i)); Ws(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    i++; return l;   // ']'
                }
            }
            if (c == '"') return Str(s, ref i);
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (s.Length - i >= 5 && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            int st = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            return double.Parse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        static string Str(string s, ref int i)
        {
            var sb = new StringBuilder(); i++;
            while (s[i] != '"')
            {
                if (s[i] == '\\')
                {
                    i++;
                    char e = s[i];
                    if (e == 'n') sb.Append('\n'); else if (e == 't') sb.Append('\t');
                    else if (e == 'u') { sb.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16)); i += 4; }
                    else sb.Append(e);
                }
                else sb.Append(s[i]);
                i++;
            }
            i++;
            return sb.ToString();
        }

        // ---- typed access helpers ----
        public static Dictionary<string, object> Obj(this object o, string k) => (Dictionary<string, object>)((Dictionary<string, object>)o)[k];
        public static List<object> Arr(this object o, string k) => (List<object>)((Dictionary<string, object>)o)[k];
        public static bool Has(this object o, string k) => ((Dictionary<string, object>)o).ContainsKey(k);
        public static float F(this object o, string k, float fallback = 0)
        {
            var d = (Dictionary<string, object>)o;
            return d.TryGetValue(k, out var v) && v is double x ? (float)x : fallback;
        }
        public static int I(this object o, string k, int fallback = 0) => (int)Math.Round(F(o, k, fallback));
        public static bool B(this object o, string k, bool fallback = false)
        {
            var d = (Dictionary<string, object>)o;
            return d.TryGetValue(k, out var v) && v is bool b ? b : fallback;
        }
        public static string S(this object o, string k, string fallback = "")
        {
            var d = (Dictionary<string, object>)o;
            return d.TryGetValue(k, out var v) && v is string s ? s : fallback;
        }
        public static float[] Floats(this object list)
        {
            var l = (List<object>)list; var r = new float[l.Count];
            for (int i = 0; i < l.Count; i++) r[i] = (float)(double)l[i];
            return r;
        }
    }
}
