using System.Collections.Generic;
using UnityEngine;

namespace SLA.Audio
{
    /// <summary>
    /// Every sound is synthesised here at startup or streamed live (Docs/ART_UI_TOOLING.md "Audio direction"): no
    /// recorded or generated audio assets. Automated runs are muted, so the pump's parameters are logged instead.
    /// </summary>
    public static class Synth
    {
        public static int Rate => AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
        static readonly Dictionary<string, AudioClip> Clips = new();
        static System.Random _rng = new(7);
        static float N() => (float)(_rng.NextDouble() * 2 - 1);

        public static AudioClip Get(string name)
        {
            if (Clips.TryGetValue(name, out var c)) return c;
            c = name switch
            {
                "clank" => Make(name, 0.9f, Clank),
                "clank2" => Make(name, 0.6f, t => Clank(t * 1.4f) * 0.8f),
                "splash" => Make(name, 1.1f, Splash),
                "jetski" => Make(name, .8f, JetMotor),
                "raid-shot" => Make(name, .31f, t => (N() * .70f + Mathf.Sin(t * 981f) * .26f) * Mathf.Exp(-t * 29f)),
                "raid-flare" => Make(name, .48f, t => (N() * .54f + Mathf.Sin(t * (2110f - t * 225f)) * .24f) * Mathf.Exp(-t * 8f)),
                "chime" => Make(name, 1.4f, Chime),
                "click" => Make(name, 0.05f, t => Mathf.Sin(t * 2 * Mathf.PI * 1800) * Mathf.Exp(-t * 120) * 0.5f),
                "cough" => Make(name, 0.9f, Cough),
                "whine" => Make(name, 1.3f, Whine),
                "blip" => Make(name, 0.25f, t => Mathf.Sin(t * 2 * Mathf.PI * (880 + 440 * t * 4)) * Mathf.Exp(-t * 14) * 0.45f),
                "buzz" => Make(name, 0.7f, t => Mathf.Sign(Mathf.Sin(t * 2 * Mathf.PI * 110)) * 0.25f * (t < 0.6f ? 1 : 0) * (Mathf.Sin(t * 2 * Mathf.PI * 6) > 0 ? 1 : 0.3f)),
                "yank" => Make(name, 0.5f, t => (N() * 0.5f + Mathf.Sin(t * 2 * Mathf.PI * 140)) * Mathf.Exp(-t * 9) * 0.5f),
                "fail" => Make(name, 1.0f, t => Mathf.Sin(t * 2 * Mathf.PI * (330 - 120 * t)) * Mathf.Exp(-t * 3) * 0.35f),
                _ => null,
            };
            Clips[name] = c;
            return c;
        }

        static AudioClip Make(string name, float seconds, System.Func<float, float> f)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate), -1, 1);
            // a few ms fade in/out so nothing clicks
            int fade = Mathf.Min(n / 4, Rate / 200);
            for (int i = 0; i < fade; i++) { float k = i / (float)fade; data[i] *= k; data[n - 1 - i] *= k; }
            var c = AudioClip.Create(name, n, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        static float Clank(float t)
        {
            // struck steel: inharmonic partials, a quick body thump
            float s = 0;
            float[] f = { 220, 563, 1010, 1645, 2390 }; float[] d = { 5, 7, 9, 13, 18 };
            for (int k = 0; k < f.Length; k++) s += Mathf.Sin(t * 2 * Mathf.PI * f[k]) * Mathf.Exp(-t * d[k]) / (k + 1);
            s += Mathf.Sin(t * 2 * Mathf.PI * 70) * Mathf.Exp(-t * 25) * 0.8f;
            return s * 0.45f;
        }
        static float _lp;
        static float JetMotor(float t)
        {
            float pulse = t * Mathf.PI * 2f * 95f;
            float ripple = .8f + .2f * Mathf.Sin(t * Mathf.PI * 2f * 20f);
            return (Mathf.Sin(pulse) * .40f + Mathf.Sin(pulse * 2f) * .16f + Mathf.Sin(pulse * 5f) * .09f) * ripple;
        }

        static float Splash(float t)
        {
            _lp += (N() - _lp) * (0.25f + 0.5f * Mathf.Exp(-t * 4));
            return _lp * Mathf.Exp(-t * 3.2f) * (t < 0.02f ? t / 0.02f : 1) * 0.9f;
        }
        static float Chime(float t)
        {
            float a = Mathf.Sin(t * 2 * Mathf.PI * 1318.5f) * Mathf.Exp(-t * 3) + Mathf.Sin(t * 2 * Mathf.PI * 2637f) * Mathf.Exp(-t * 6) * 0.3f;
            float b = t > 0.11f ? Mathf.Sin((t - 0.11f) * 2 * Mathf.PI * 1975.5f) * Mathf.Exp(-(t - 0.11f) * 2.5f) : 0;
            float clack = t < 0.03f ? N() * (1 - t / 0.03f) * 0.4f : 0;
            return (a * 0.35f + b * 0.4f + clack);
        }
        static float Cough(float t)
        {
            // the pump catching: a choked gulp, then the drone rising
            float gulp = t < 0.25f ? (N() * 0.6f + Mathf.Sin(t * 2 * Mathf.PI * 60)) * Mathf.Sin(t / 0.25f * Mathf.PI) : 0;
            float rise = t > 0.2f ? Mathf.Sin(t * 2 * Mathf.PI * Mathf.Lerp(40, 82, Mathf.Clamp01((t - 0.2f) / 0.5f))) * Mathf.Clamp01((t - 0.2f) * 4) * Mathf.Exp(-(t - 0.2f) * 1.5f) : 0;
            return (gulp * 0.6f + rise * 0.5f);
        }
        static float Whine(float t)
        {
            float f = Mathf.Lerp(95, 25, Mathf.Clamp01(t / 1.2f));
            return Mathf.Sin(t * 2 * Mathf.PI * f) * Mathf.Exp(-t * 2.2f) * 0.5f + N() * Mathf.Exp(-t * 6) * 0.15f;
        }

        /// <summary>A one-shot at a world point (3D) or flat (pos == null).</summary>
        public static void Play(string name, Vector3? pos = null, float volume = 1f, float pitch = 1f)
        {
            var c = Get(name); if (!c) return;
            var go = new GameObject("Sfx " + name);
            var src = go.AddComponent<AudioSource>();
            src.clip = c; src.volume = volume; src.pitch = pitch;
            if (pos.HasValue) { go.transform.position = pos.Value; src.spatialBlend = 1; src.rolloffMode = AudioRolloffMode.Logarithmic; src.minDistance = 2; src.maxDistance = 40; }
            src.Play();
            Object.Destroy(go, c.length / Mathf.Max(0.1f, pitch) + 0.1f);
        }
    }

    /// <summary>
    /// The starter pump's voice, streamed: a two-stroke drone (70-90 Hz under load) with a body resonance; pitch climbs
    /// up to 40 % and roughness rises with air; splutter gates the sound in 5-9 Hz bursts while the intake gulps air;
    /// silence when unprimed. Parameters are set from the game thread and logged with capture frames.
    /// </summary>
    public sealed class PumpVoice : MonoBehaviour
    {
        public volatile float Hz, Rough, Splutter, Gain;
        double _ph, _ph2; float _lp, _gate = 1, _gateT, _body; System.Random _r = new(3); int _rate;
        public string Describe() => $"pitch {Hz:0.0} Hz, roughness {Rough:0.00}, splutter {Splutter:0.0} Hz, gain {Gain:0.00}";

        public static PumpVoice Attach(Transform at)
        {
            var src = at.gameObject.AddComponent<AudioSource>();
            var v = at.gameObject.AddComponent<PumpVoice>();
            v._rate = Synth.Rate;
            src.clip = AudioClip.Create("Pump", v._rate * 2, 1, v._rate, true, v.Read);
            src.loop = true; src.spatialBlend = 1; src.rolloffMode = AudioRolloffMode.Logarithmic; src.minDistance = 2.5f; src.maxDistance = 45; src.volume = 0.8f;
            src.Play();
            return v;
        }

        /// <summary>Set from the shared state each frame.</summary>
        public void Set(bool primed, float flow, byte air, bool everPrimed)
        {
            // idle drone when unprimed but the engine runs (it always runs once someone has primed it)
            float load = primed ? flow : 0;
            Hz = primed ? Mathf.Lerp(62f, 82f, load) * (air == 1 ? 1.32f : 1f) : everPrimed ? 48f : 44f;
            Rough = primed ? (air == 1 ? 0.75f : 0.12f + 0.15f * (1 - flow)) : 0.3f;
            Splutter = air == 1 ? 7f : 0f;
            Gain = primed ? 0.55f + 0.35f * load : 0.22f;
        }

        void Read(float[] data)
        {
            float hz = Hz, rough = Rough, sp = Splutter, gain = Gain;
            float dt = 1f / _rate;
            for (int i = 0; i < data.Length; i++)
            {
                _ph += hz * dt; if (_ph > 1) _ph -= 1;
                _ph2 += hz * 0.5 * dt; if (_ph2 > 1) _ph2 -= 1;
                float p = (float)_ph;
                // two-stroke: a sharp firing pulse each cycle plus a sub, through a body resonance
                float pulse = Mathf.Exp(-p * 9f) * 1.6f - 0.25f;
                float sub = Mathf.Sin((float)_ph2 * Mathf.PI * 2) * 0.35f;
                float noise = (float)(_r.NextDouble() * 2 - 1);
                _lp += (noise - _lp) * 0.08f;
                float s = pulse + sub + _lp * rough * 2.2f;
                _body += (s - _body) * 0.18f;
                s = _body * 0.7f + s * 0.3f;
                if (sp > 0)
                {
                    _gateT -= dt;
                    if (_gateT <= 0) { _gate = _gate > 0.5f ? 0.15f : 1f; _gateT = 1f / (sp * 2) * (0.6f + (float)_r.NextDouble() * 0.8f); }
                }
                else _gate = 1;
                data[i] = Mathf.Clamp(s * gain * _gate * 0.5f, -1, 1);
            }
        }
    }

    /// <summary>The harbour bed: lapping water and the odd gull, streamed.</summary>
    public sealed class Ambience : MonoBehaviour
    {
        double _t; float _lp, _lp2, _gull, _gullT = 4, _gullF; System.Random _r = new(11); int _rate;
        public static Ambience Attach(GameObject go)
        {
            var a = go.AddComponent<Ambience>(); a._rate = Synth.Rate;
            var src = go.AddComponent<AudioSource>();
            src.clip = AudioClip.Create("Ambience", a._rate * 2, 1, a._rate, true, a.Read);
            src.loop = true; src.spatialBlend = 0; src.volume = 0.35f; src.Play();
            return a;
        }
        void Read(float[] data)
        {
            float dt = 1f / _rate;
            for (int i = 0; i < data.Length; i++)
            {
                _t += dt;
                float n = (float)(_r.NextDouble() * 2 - 1);
                _lp += (n - _lp) * 0.02f; _lp2 += (_lp - _lp2) * 0.05f;
                float lap = _lp2 * (0.6f + 0.4f * Mathf.Sin((float)_t * 0.9f) * Mathf.Sin((float)_t * 0.37f + 1));
                _gullT -= dt;
                if (_gullT <= 0) { _gull = 1; _gullF = 1500 + (float)_r.NextDouble() * 600; _gullT = 6 + (float)_r.NextDouble() * 14; }
                float g = 0;
                if (_gull > 0) { _gull -= dt * 2.5f; float f = _gullF * (1 - 0.25f * (1 - _gull)); g = Mathf.Sin((float)_t * 2 * Mathf.PI * f) * _gull * _gull * 0.04f * (Mathf.Sin((float)_t * 40) > -0.3f ? 1 : 0); }
                data[i] = lap * 2.2f + g;
            }
        }
    }
}
