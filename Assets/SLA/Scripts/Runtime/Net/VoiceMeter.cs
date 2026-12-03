using UnityEngine;

namespace SLA.Net
{
    /// <summary>
    /// Speech features for the founder's mouth, ported as is from Thalassophobia Net/VoiceMeter.cs (2026-12-03): fed from
    /// the audio thread (or the main thread when no audio thread reads: hidden runs), read on the main thread.
    ///  - Level: loudness (speech-normalised RMS). - Hiss: zero-crossing rate. - Round: energy below ~500 Hz.
    ///  - Wide: energy in ~1.4-3 kHz (spread vowels). - Closure: a voiced onset after near-silence (m/b/p).
    /// Change from the donor: the caller passes the sample rate (the donor fed 16 kHz voice with 48 kHz filters).
    /// </summary>
    public sealed class VoiceMeter
    {
        public struct Reading
        {
            public float Level, Hiss, Round, Wide, Closure, Age;
            /// <summary>Dark ("oo") 0 .. bright ("ee") 1, for the mouth's funnel / stretch.</summary>
            public float Bright => Mathf.Clamp01(0.5f + (Wide - Round) * 0.8f);
        }

        readonly object _lock = new object();
        float _level, _hiss, _round, _wide, _closure, _lastVoiced = -9f, _quiet = 1f;
        float _lp1, _lp2, _hp1;
        float _now;
        public long Fed { get; private set; }   // samples metered (tests: proves the meter saw the stream)

        public void Feed(float[] data, int count, int rate)
        {
            if (count <= 0) return;
            float aLow = 1f - Mathf.Exp(-2f * Mathf.PI * 500f / rate);
            float aMidLo = 1f - Mathf.Exp(-2f * Mathf.PI * 1400f / rate);
            float aMidHi = 1f - Mathf.Exp(-2f * Mathf.PI * 3000f / rate);
            double sum = 0, lowSum = 0, midSum = 0; int zc = 0; float prev = data[0];
            float lp1, lp2, hp1;
            lock (_lock) { lp1 = _lp1; lp2 = _lp2; hp1 = _hp1; }
            for (int i = 0; i < count; i++)
            {
                float x = data[i];
                sum += x * x;
                if ((x >= 0f) != (prev >= 0f)) zc++;
                prev = x;
                lp1 += (x - lp1) * aLow; lowSum += lp1 * lp1;
                lp2 += (x - lp2) * aMidHi; hp1 += (x - hp1) * aMidLo;
                float band = lp2 - hp1; midSum += band * band;
            }
            float rms = Mathf.Sqrt((float)(sum / count));
            float level = Mathf.Clamp01((rms - 0.008f) * 9f);
            float zcr = zc / (float)count * (48000f / rate);
            lock (_lock)
            {
                Fed += count;
                _lp1 = lp1; _lp2 = lp2; _hp1 = hp1;
                if (level > 0.2f && _quiet > 0.06f) _closure = 1f;
                _quiet = level < 0.06f ? _quiet + count / (float)rate : 0f;
                _closure = Mathf.Max(0f, _closure - count / (float)rate / 0.08f);
                _level = Mathf.Max(level, _level * 0.6f);
                _hiss = Mathf.Clamp01((zcr - 0.08f) * 5f);
                _round = sum > 1e-7 ? Mathf.Clamp01((float)(lowSum / sum) * 1.4f - 0.3f) : 0f;
                _wide = sum > 1e-7 ? Mathf.Clamp01((float)(midSum / sum) * 6f - 0.15f) : 0f;
                if (level > 0.05f) _lastVoiced = _now;
            }
        }

        public Reading Read()
        {
            lock (_lock)
            {
                _now = Time.unscaledTime;
                var r = new Reading { Level = _level, Hiss = _hiss, Round = _round, Wide = _wide, Closure = _closure, Age = _now - _lastVoiced };
                _level *= 0.85f;   // decays if nothing feeds it (silence, underrun)
                return r;
            }
        }

        public void Silence() { lock (_lock) { _level = 0; _closure = 0; } }
    }

    /// <summary>G.711 mu-law (Thalassophobia Net/VoiceChat.cs MuLaw, as is).</summary>
    public static class MuLaw
    {
        public static byte Encode(float f)
        {
            int s = Mathf.Clamp((int)(f * 32767f), -32767, 32767);
            int sign = (s >> 8) & 0x80;
            if (sign != 0) s = -s;
            s = Mathf.Min(s + 0x84, 32635);
            int exp = 7;
            for (int mask = 0x4000; (s & mask) == 0 && exp > 0; mask >>= 1) exp--;
            int mant = (s >> (exp + 3)) & 0x0F;
            return (byte)~(sign | (exp << 4) | mant);
        }

        public static float Decode(byte b)
        {
            int u = ~b & 0xFF;
            int sign = u & 0x80, exp = (u >> 4) & 0x07, mant = u & 0x0F;
            int s = (((mant << 3) + 0x84) << exp) - 0x84;
            return (sign != 0 ? -s : s) / 32768f;
        }
    }
}
