using System;
using System.Collections.Generic;
using UnityEngine;

namespace SLA.Net
{
    /// <summary>
    /// Crew voice, ported from Thalassophobia Net/VoiceChat.cs (2026-12-03): the microphone at 16 kHz mono, mu-law, 40 ms
    /// frames, sent only while talking; the host relays and stamps the speaker (Session's MVoice handler); each voice
    /// plays positionally from the speaker's founder through a ~100 ms jitter buffer, and the same samples that play
    /// feed that speaker's <see cref="VoiceMeter"/>: the mouth moves with what you hear.
    /// Changes from the donor: legacy Input (V = push to talk), SLA player ids, the Thal radio and underwater filters
    /// dropped, a main-thread meter when no audio thread reads (hidden runs), and a synthetic speech feed for tests
    /// (-slaVoiceFeed; an automated run never opens a microphone).
    ///  - Push to talk (default), open mic (level gate 0.04 held 0.4 s, the donor's), or off (muted: nothing is sent).
    ///  - Muting a peer (pause menu) drops their frames on arrival: no sound and no moving mouth from them.
    ///  - Your own founder (the customise preview) moves with what you actually transmit, never with the raw mic.
    /// </summary>
    public sealed class VoiceChat : MonoBehaviour
    {
        public const int Rate = 16000;
        const int FrameSamples = 640;       // 40 ms
        public enum Mode { PushToTalk = 0, OpenMic = 1, Off = 2 }

        public static VoiceChat I { get; private set; }
        static readonly HashSet<sbyte> Muted = new();
        public static bool IsMuted(sbyte peer) => Muted.Contains(peer);
        public static void SetMuted(sbyte peer, bool on) { if (on) { Muted.Add(peer); if (I && I._voices.TryGetValue(peer, out var v)) v.Clear(); } else Muted.Remove(peer); }
        public static Mode MicMode = Mode.PushToTalk;
        public static float Volume = 1f;
        /// <summary>Tests: "V is held" (a bot cannot press keys).</summary>
        public static bool TestPtt;
        /// <summary>Where a speaker's voice comes from (their founder's mouth), set by the game.</summary>
        public static Func<sbyte, Vector3?> MouthOf;

        public bool Transmitting { get; private set; }
        public float MicLevel { get; private set; }
        public string MeterPath { get; private set; } = "none";
        public int SentFrames { get; private set; }
        public int ReceivedFrames { get; private set; }

        readonly VoiceMeter _selfMeter = new();
        float _selfHeard = -9;
        AudioClip _mic; string _device; int _readPos, _micRate;
        readonly List<float> _pending = new();
        ushort _seq;
        float _openGateUntil;
        readonly Dictionary<sbyte, Voice> _voices = new();
        SpeechFeed _feed;

        public static VoiceChat Ensure()
        {
            if (I) return I;
            var go = new GameObject("SLA Voice");
            DontDestroyOnLoad(go);
            I = go.AddComponent<VoiceChat>();
            Session.OnVoice = m => I.Receive(m);
            if (!Args.Automated)
            {
                MicMode = (Mode)Mathf.Clamp(PlayerPrefs.GetInt("sla.mic", 0), 0, 2);
                Volume = PlayerPrefs.GetFloat("sla.voicevol", 1f);
            }
            string feed = Args.Get("-slaVoiceFeed", null);
            if (feed != null) I._feed = new SpeechFeed(feed, Args.Int("-slaPid", 0) + Session.LocalName.GetHashCode());
            return I;
        }

        public static void SaveSettings() { if (!Args.Automated) { PlayerPrefs.SetInt("sla.mic", (int)MicMode); PlayerPrefs.SetFloat("sla.voicevol", Volume); PlayerPrefs.Save(); } }

        /// <summary>The mouth's input for a player: true while they are heard (or, for me, while I transmit).</summary>
        public static bool Speech(sbyte id, out float level, out float bright)
        {
            level = 0; bright = .5f;
            if (!I) return false;
            if (id == Session.Self || (!Session.Online && id == 0))
            {
                if (Time.unscaledTime - I._selfHeard > 0.25f) return false;
                var r = I._selfMeter.Read(); level = r.Level; bright = r.Bright; return true;
            }
            if (Muted.Contains(id) || !I._voices.TryGetValue(id, out var v)) return false;
            if (Time.unscaledTime - v.LastHeard > 1.0f && v.Buffered == 0) return false;
            var m = v.Meter.Read(); level = m.Level; bright = m.Bright;
            return true;
        }

        public static bool IsTalking(sbyte id) => I && (id == Session.Self ? I.Transmitting && Time.unscaledTime - I._selfHeard < 0.25f
                                                                           : I._voices.TryGetValue(id, out var v) && Time.unscaledTime - v.LastHeard < 0.3f && !Muted.Contains(id));
        public static long MeteredSamples(sbyte id) => I && I._voices.TryGetValue(id, out var v) ? v.Meter.Fed : 0;

        void OnDestroy() { if (_device != null) Microphone.End(_device); if (I == this) I = null; }

        void Update()
        {
            int others = 0; foreach (var p in Session.Peers.Values) if (p.Here && p.Id != Session.Self) others++;
            bool online = Session.Online && Session.Self >= 0 && others > 0;
            bool wantMic = online && MicMode != Mode.Off && _feed == null && !Args.Automated && !Args.Has("-slaNoMic") && Microphone.devices.Length > 0;
            if (wantMic) StartMic(); else StopMic();
            if (_mic != null) CaptureMic();
            else if (_feed != null && online) { _feed.Generate(_pending, Time.unscaledDeltaTime); MicLevel = _feed.Level; }
            else _pending.Clear();
            if (online || _pending.Count > 0) SendPending();
            var gone = new List<sbyte>();
            foreach (var kv in _voices)
            {
                if (!Session.Peers.TryGetValue(kv.Key, out var p) || !p.Here) { gone.Add(kv.Key); continue; }
                kv.Value.Update(MouthOf?.Invoke(kv.Key), Muted.Contains(kv.Key) ? 0 : Volume);
            }
            foreach (var id in gone) { _voices[id].Dispose(); _voices.Remove(id); }
            string path = "none";
            foreach (var v in _voices.Values) path = v.AudioThreadReads ? "audio thread" : "main thread (no audio thread reading)";
            MeterPath = path;
        }

        // ================================================================ capture (the donor's)
        void StartMic()
        {
            string dev = Microphone.devices[0];
            if (_mic != null && dev == _device) return;
            StopMic();
            Microphone.GetDeviceCaps(dev, out int min, out int max);
            _micRate = max == 0 ? 48000 : Mathf.Clamp(48000, Mathf.Max(min, 8000), max);
            _mic = Microphone.Start(dev, true, 1, _micRate);
            _device = dev; _readPos = 0;
        }

        void StopMic()
        {
            if (_device != null) Microphone.End(_device);
            _mic = null; _device = null; MicLevel = 0f;
        }

        void CaptureMic()
        {
            int pos = Microphone.GetPosition(_device);
            if (pos < 0 || pos == _readPos) return;
            int count = (pos - _readPos + _mic.samples) % _mic.samples;
            var buf = new float[count * _mic.channels];
            if (_readPos + count <= _mic.samples) _mic.GetData(buf, _readPos);
            else
            {
                var a = new float[(_mic.samples - _readPos) * _mic.channels]; _mic.GetData(a, _readPos);
                var b = new float[(count - (_mic.samples - _readPos)) * _mic.channels]; _mic.GetData(b, 0);
                a.CopyTo(buf, 0); b.CopyTo(buf, a.Length);
            }
            _readPos = pos;
            float step = (float)_micRate / Rate, peak = 0f;
            for (float i = 0; i < count; i += step)
            {
                int i0 = (int)i, i1 = Mathf.Min(count - 1, (int)(i + step));
                float acc = 0f; int n = 0;
                for (int j = i0; j <= i1; j++) { acc += buf[j * _mic.channels]; n++; }
                float v = Mathf.Clamp(acc / Mathf.Max(1, n), -1f, 1f);
                peak = Mathf.Max(peak, Mathf.Abs(v));
                _pending.Add(v);
            }
            MicLevel = Mathf.Lerp(MicLevel, peak, 0.3f);
        }

        void SendPending()
        {
            bool ptt = TestPtt || (!Args.Automated && Input.GetKey(KeyCode.V));
            bool talk = MicMode == Mode.Off ? false
                      : MicMode == Mode.PushToTalk ? ptt
                      : (MicLevel > 0.04f ? (_openGateUntil = Time.unscaledTime + 0.4f) > 0f : Time.unscaledTime < _openGateUntil);
            Transmitting = talk && Session.Online;
            var frame = new float[FrameSamples];
            while (_pending.Count >= FrameSamples)
            {
                if (Transmitting)
                {
                    var data = new byte[FrameSamples];
                    for (int i = 0; i < FrameSamples; i++) { data[i] = MuLaw.Encode(_pending[i]); frame[i] = MuLaw.Decode(data[i]); }
                    Session.SendVoice(new MVoice { Speaker = Session.Self, Seq = _seq++, Data = data });
                    SentFrames++;
                    _selfMeter.Feed(frame, FrameSamples, Rate);     // my own founder: only what actually went out
                    _selfHeard = Time.unscaledTime;
                }
                _pending.RemoveRange(0, FrameSamples);
            }
            if (!Transmitting) _selfMeter.Silence();
        }

        // ================================================================ playback
        void Receive(MVoice m)
        {
            if (m.Data == null || m.Speaker == Session.Self || m.Speaker < 0 || Muted.Contains(m.Speaker)) return;
            if (!_voices.TryGetValue(m.Speaker, out var v)) _voices[m.Speaker] = v = new Voice(m.Speaker, transform);
            v.Push(m.Data);
            ReceivedFrames++;
        }

        /// <summary>One remote speaker: a jitter buffer feeding a streamed clip on a positional source; the samples that
        /// play feed the meter. If no audio thread reads (a hidden run), the main thread plays the buffer out to the meter
        /// at the same rate instead, so the mouth still follows the stream.</summary>
        sealed class Voice
        {
            readonly AudioSource _src;
            readonly float[] _ring = new float[Rate * 2];
            int _write, _read, _buffered; bool _primed;
            public readonly VoiceMeter Meter = new();
            public float LastHeard = -9f;
            long _audioReads, _audioReadsSeen; float _lastAudioRead = -9, _mainDebt;
            public bool AudioThreadReads => Time.unscaledTime - _lastAudioRead < 0.5f;
            public int Buffered { get { lock (_ring) return _buffered; } }

            public Voice(sbyte peer, Transform parent)
            {
                var go = new GameObject("Voice " + peer); go.transform.SetParent(parent, false);
                _src = go.AddComponent<AudioSource>();
                _src.clip = AudioClip.Create("voice " + peer, Rate, 1, Rate, true, Read);
                _src.loop = true; _src.spatialBlend = 1f; _src.rolloffMode = AudioRolloffMode.Linear;
                _src.minDistance = 2f; _src.maxDistance = 30f; _src.dopplerLevel = 0f;
                _src.Play();
            }

            public void Push(byte[] data)
            {
                lock (_ring)
                {
                    foreach (var b in data)
                    {
                        _ring[_write] = MuLaw.Decode(b);
                        _write = (_write + 1) % _ring.Length;
                        if (_buffered < _ring.Length) _buffered++; else _read = (_read + 1) % _ring.Length;
                    }
                    if (_buffered > Rate / 10) _primed = true;
                }
                LastHeard = Time.unscaledTime;
            }

            public void Clear() { lock (_ring) { _buffered = 0; _read = _write; _primed = false; } Meter.Silence(); }

            int Take(float[] data, int n)
            {
                lock (_ring)
                {
                    for (int i = 0; i < n; i++)
                    {
                        if (!_primed || _buffered == 0) { data[i] = 0f; _primed = false; continue; }
                        data[i] = _ring[_read]; _read = (_read + 1) % _ring.Length; _buffered--;
                    }
                }
                return n;
            }

            // the audio thread
            void Read(float[] data)
            {
                Take(data, data.Length);
                Meter.Feed(data, data.Length, Rate);
                System.Threading.Interlocked.Increment(ref _audioReads);
            }

            public void Update(Vector3? at, float volume)
            {
                if (at.HasValue) _src.transform.position = at.Value;
                _src.volume = volume;
                long reads = System.Threading.Interlocked.Read(ref _audioReads);
                if (reads != _audioReadsSeen) { _audioReadsSeen = reads; _lastAudioRead = Time.unscaledTime; }
                if (!AudioThreadReads)
                {
                    _mainDebt += Time.unscaledDeltaTime * Rate;
                    int n = Mathf.Min((int)_mainDebt, Rate / 2);
                    _mainDebt -= n;
                    if (n > 0) { var buf = new float[n]; Take(buf, n); Meter.Feed(buf, n, Rate); }
                }
                else _mainDebt = 0;
            }

            public void Dispose() { if (_src) Destroy(_src.gameObject); }
        }

        /// <summary>
        /// Tests: speech-like audio instead of a microphone (a fixture, not a voice): a 110-150 Hz buzz shaped into
        /// syllables (~4 a second) of alternating bright and dark vowels, in phrases with pauses. It goes through the
        /// same gate, encoder, relay, jitter buffer and meter as a real voice. Pattern: "talk" (always on while the bot
        /// holds V) or "phrases".
        /// </summary>
        sealed class SpeechFeed
        {
            readonly System.Random _rng;
            double _t; float _ph, _lp, _lp2;
            public float Level;
            public SpeechFeed(string pattern, int seed) { _rng = new System.Random(seed); }
            public void Generate(List<float> into, float dt)
            {
                int n = Mathf.Clamp((int)(dt * Rate), 0, Rate / 4);
                float peak = 0;
                for (int i = 0; i < n; i++)
                {
                    _t += 1.0 / Rate;
                    float t = (float)_t;
                    float phrase = Mathf.Repeat(t, 3.2f) < 2.4f ? 1f : 0f;                 // 2.4 s of words, 0.8 s pause
                    float syl = Mathf.Max(0, Mathf.Sin(t * Mathf.PI * 2f * 4.1f));           // syllables
                    float env = phrase * Mathf.Pow(syl, 0.6f);
                    float f0 = 118f + 22f * Mathf.Sin(t * 1.7f);
                    _ph += f0 / Rate; if (_ph > 1) _ph -= 1;
                    float buzz = _ph * 2f - 1f;                                              // a sawtooth glottal buzz
                    bool bright = ((int)(t * 4.1f)) % 3 != 0;                                // ee/a vs oo
                    float cut = bright ? 0.55f : 0.12f;
                    _lp += (buzz - _lp) * cut; _lp2 += (_lp - _lp2) * cut;
                    float x = (bright ? (buzz - _lp2) * 0.8f + _lp2 * 0.4f : _lp2) * env * 0.45f;
                    x += ((float)_rng.NextDouble() - 0.5f) * 0.004f;
                    into.Add(x);
                    peak = Mathf.Max(peak, Mathf.Abs(x));
                }
                Level = Mathf.Lerp(Level, peak, 0.3f);
            }
        }
    }
}
