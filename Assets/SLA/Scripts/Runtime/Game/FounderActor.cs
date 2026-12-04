using System;
using System.Collections.Generic;
using UnityEngine;
using SLA.Net;

namespace SLA.Game
{
    /// <summary>The forge's manifest (Tools/CharacterForge/forge_founder.py -> Resources/SLA/Characters/Founder.rig.json),
    /// in Unity's model space. The editor check compares the imported rig with it.</summary>
    [Serializable]
    public sealed class FounderRig
    {
        [Serializable] public sealed class Bone { public string name, parent; public bool deform; public float[] head, tail; public Vector3 Head => new(head[0], head[1], head[2]); }
        [Serializable] public sealed class Eye { public float[] centre, forward; public float radius, upperEdge, lowerEdge; }
        [Serializable] public sealed class Eyes { public Eye L, R; }
        [Serializable] public sealed class Mouth { public float[] centre; public float width; }
        /// <summary>(2026-12-03) A brow: its lower edge's angle about its eye's centre at the inner end, middle and tail (deg, + up
        /// from straight ahead, as the lids' edges), and how far browInnerUp + browOuterUp (1.25 x up at 1) and browDown turn it.</summary>
        [Serializable] public sealed class Brow { public float[] low; public float up, down; }
        [Serializable] public sealed class Brows { public Brow L, R; }
        public string name, source, blend;
        public float scale, eyeHeight;
        public int vertices, triangles;
        public string[] materials, shapes;
        public Bone[] bones;
        public Eyes eyes;
        public Mouth mouth;
        public Brows brows;
    }

    /// <summary>The selectable expressions (keys 1-4 in play, the customise panel). Replicated in PlayerWire.Emote.</summary>
    public enum Expr : byte { Deadpan = 0, Pleased = 1, Suspicious = 2, Panic = 3 }

    /// <summary>
    /// The founder, posed in code (no clips): one skinned body (Tools/CharacterForge/forge_founder.py) whose joints are
    /// turned every frame by layers, each a rotation about the joint in the frame of the body part it belongs to
    /// (arms: the chest, legs: the hips, face: the head), parents first:
    ///   1 locomotion  walk/run cycle from the avatar's own motion, swim, climb, breathing
    ///   2 hands       carrying, pointing along the aim, presenting the badge (holds and interruptions: <see cref="Presenting"/>)
    ///   3 look        MokkiWeekend CastActor's look: the eyes lead (fast ease, saccades), the head follows (0.88 of
    ///                 what is left after the chest, clamped +-58 deg yaw, -22..26 pitch), the chest a quarter (+-24);
    ///                 an attention target (a speaker, a held tool, a presented badge) is held, clamped and released
    ///   4 face        the selected expression (eased), speech from the voice level on top (jaw, funnel/stretch from
    ///                 brightness, syllable flutter: CastActor numbers), blinks (seeded per player: staggered), lids
    ///                 that follow the gaze
    ///   5 badge       a damped pendulum from the reel at the hip (each observer simulates it from the avatar's motion);
    ///                 presented face-out in the left hand with a drawn cord back to the reel
    /// Colours are property blocks on the shared FND_Skin / FND_Polo materials (one renderer, per sub-mesh); hats are
    /// forged props on the Hat socket, swapped in place (<see cref="SetOutfit"/>: no respawn, the face keeps its state).
    /// The rotation numbers match Tools/CharacterForge/founder_review.py's (Blender) poses, converted to Unity axes:
    /// Blender (axis a, deg) is Unity (M a, -deg) with M(x, y, z) = (-x, z, -y).
    /// </summary>
    public sealed class FounderActor : MonoBehaviour
    {
        public const string PrefabPath = "SLA/Characters/Founder";
        static GameObject _prefab; static bool _looked;
        static Material _cardMat;
        public static bool Available { get { if (!_looked) { _prefab = Resources.Load<GameObject>(PrefabPath); _looked = true; } return _prefab; } }

        /// <summary>A founder under <paramref name="parent"/> (null when the prefab is not built). seed: the player id, so
        /// each player's blinks and idle run on their own clock.</summary>
        public static FounderActor Spawn(Transform parent, int seed, string name = "Founder")
        {
            if (!Available) return null;
            var go = Instantiate(_prefab, parent, false);
            go.name = name;
            var a = go.AddComponent<FounderActor>();
            a.Init(seed);
            return a;
        }

        /// <summary>(Character Creator, 2026-12-03) Pose a model built elsewhere (a Creator body loaded from its .castmesh) the
        /// way the game poses the founder. standIns: joints the model lacks (its face, gear and grips: a body has none yet)
        /// become empty transforms on the joint that would carry them, so the body's joints move exactly as in the game.
        /// The trunk and limb joints must exist.</summary>
        public static FounderActor Attach(GameObject model, int seed, bool standIns)
        {
            var a = model.AddComponent<FounderActor>();
            a._standIns = standIns;
            a.Init(seed);
            return a;
        }
        bool _standIns;
        /// <summary>(Creator) Hold the locomotion cycle at this phase (radians; -1 = run free).</summary>
        public float PhaseHold = -1f;
        public string[] StandIns { get; private set; } = Array.Empty<string>();

        // ================================================================ joints
        enum J
        {
            Root, Hips, Spine, Chest, Neck, Head, EyeR, LidUpR, LidLoR, EyeL, LidUpL, LidLoL, Jaw, Tongue, Headband, Hat, Mouth, EyeLine,
            UpperArmR, ForeArmR, HandR, GripR, UpperArmL, ForeArmL, HandL, GripL, ThighR, CalfR, FootR, ThighL, CalfL, FootL, BadgeReel, Badge, Mic, Belly, Count
        }
        static readonly string[] JName =
        {
            "Root", "Hips", "Spine", "Chest", "Neck", "Head", "Eye.R", "LidUp.R", "LidLo.R", "Eye.L", "LidUp.L", "LidLo.L", "Jaw", "Tongue", "Headband", "Hat", "Mouth", "EyeLine",
            "UpperArm.R", "ForeArm.R", "Hand.R", "Grip.R", "UpperArm.L", "ForeArm.L", "Hand.L", "Grip.L", "Thigh.R", "Calf.R", "Foot.R", "Thigh.L", "Calf.L", "Foot.L", "BadgeReel", "Badge", "Mic", "Belly",
        };
        const int N = (int)J.Count;
        readonly Transform[] _t = new Transform[N];
        readonly Quaternion[] _rest = new Quaternion[N];     // model-space rotation at rest
        readonly Vector3[] _restPos = new Vector3[N];         // model-space position at rest
        Vector3 _badgeLocal;                                    // the card's clip in the reel's space (PlaceBadge moves it: Compose puts it back)
        readonly int[] _parent = new int[N];
        readonly int[] _frame = new int[N];                   // whose frame a joint's rotation is given in (-1: the model)
        readonly Quaternion[] _q = new Quaternion[N];         // this frame's rotation per joint (in _frame's axes)
        readonly Quaternion[] _d = new Quaternion[N];         // accumulated model-space delta
        bool _ok;

        static readonly Vector3 Rt = Vector3.right, Up = Vector3.up, Fw = Vector3.forward;
        static Quaternion R(Vector3 axis, float deg) => Mathf.Abs(deg) < 1e-4f ? Quaternion.identity : Quaternion.AngleAxis(deg, axis);
        void Pre(J j, Quaternion r) => _q[(int)j] = r * _q[(int)j];
        static float Ease(float cur, float target, float rate, float dt) => Mathf.Lerp(cur, target, 1 - Mathf.Exp(-dt * rate));

        SkinnedMeshRenderer _body;
        readonly Dictionary<string, int> _shape = new();
        readonly Dictionary<int, float> _shapeSet = new();
        readonly Dictionary<string, float> _keys = new();
        int _skinSlot = -1, _poloSlot = -1, _cardSlot = -1, _browSlot = -1;
        MaterialPropertyBlock _mpb;
        System.Random _rng;
        public int Seed { get; private set; }

        void Init(int seed)
        {
            Seed = seed;
            _rng = new System.Random(seed * 7919 + 17);
            var all = GetComponentsInChildren<Transform>(true);
            var byName = new Dictionary<string, Transform>();
            foreach (var t in all) byName[t.name] = t;
            _ok = true;
            var made = new List<string>();
            for (int i = 0; i < N; i++)
            {
                if (byName.TryGetValue(JName[i], out _t[i])) continue;
                // (Mic, Belly: the springs' joints, 2026-12-03; an older Founder.fbx has neither and still plays)
                var host = _standIns || (J)i == J.Mic || (J)i == J.Belly ? StandInHost((J)i) : J.Count;
                if (host != J.Count && _t[(int)host])
                {
                    _t[i] = new GameObject(JName[i]).transform;
                    _t[i].SetParent(_t[(int)host], false);
                    _t[i].localPosition = StandInOffset((J)i);
                    made.Add(JName[i]);
                    continue;
                }
                Debug.LogWarning("[SLA] founder: no joint " + JName[i]); _ok = false;
            }
            StandIns = made.ToArray();
            if (!_ok) return;
            var inv = Quaternion.Inverse(transform.rotation);
            for (int i = 0; i < N; i++)
            {
                _rest[i] = inv * _t[i].rotation;
                _restPos[i] = transform.InverseTransformPoint(_t[i].position);
                if ((J)i == J.Badge) _badgeLocal = _t[i].localPosition;
                // the nearest driven joint above (the forge's rig: the transform parent; a Creator rig has joints the game does
                // not drive in between, such as Shoulder between Chest and UpperArm, which follow their parents)
                int p = -1;
                for (var up = _t[i].parent; up && p < 0; up = up.parent) p = Array.IndexOf(_t, up);
                _parent[i] = p;
            }
            for (int i = 0; i < N; i++)
            {
                var j = (J)i;
                _frame[i] = j switch
                {
                    J.Root or J.Hips => -1,
                    J.Spine or J.Chest or J.ThighR or J.ThighL or J.CalfR or J.CalfL or J.FootR or J.FootL or J.BadgeReel or J.Badge => (int)J.Hips,
                    J.Neck or J.Head or J.UpperArmR or J.ForeArmR or J.HandR or J.GripR or J.UpperArmL or J.ForeArmL or J.HandL or J.GripL => (int)J.Chest,
                    J.Tongue => (int)J.Jaw,
                    J.Belly => (int)J.Spine,
                    _ => (int)J.Head,
                };
                if (j == J.Spine) _frame[i] = (int)J.Hips;
                if (j == J.Chest) _frame[i] = (int)J.Spine;
            }
            _body = GetComponentInChildren<SkinnedMeshRenderer>();
            if (_body && _body.sharedMesh)
            {
                var m = _body.sharedMesh;
                for (int i = 0; i < m.blendShapeCount; i++) { _shape[m.GetBlendShapeName(i)] = i; _keys[m.GetBlendShapeName(i)] = 0; }
                var mats = _body.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i]) continue;
                    if (mats[i].name.StartsWith("FND_Skin")) _skinSlot = i;
                    else if (mats[i].name.StartsWith("FND_Polo")) _poloSlot = i;
                    else if (mats[i].name.StartsWith("FND_CardFace")) _cardSlot = i;
                    else if (mats[i].name.StartsWith("FND_Brow")) _browSlot = i;
                }
                if (_cardSlot >= 0)
                {
                    if (!_cardMat)
                    {
                        _cardMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "FND_CardPrint" };
                        _cardMat.SetFloat("_Smoothness", 0.45f);
                        _cardMat.SetColor("_BaseColor", Color.white);
                    }
                    mats[_cardSlot] = _cardMat;
                    _body.sharedMaterials = mats;
                }
            }
            _mpb = new MaterialPropertyBlock();
            FaceMasks = _body && HasFaceMasks(_body.sharedMesh);
            if (_body && _skinSlot >= 0 && !FaceMasks)
            {   // (a mesh without the forge's masks: its colours would read as a lash line, cheeks or the lips' inside)
                _mpb.Clear(); _body.GetPropertyBlock(_mpb, _skinSlot);
                _mpb.SetFloat(LashId, 0); _mpb.SetFloat(BlushId, 0); _mpb.SetFloat(InnerLipId, 0);
                _body.SetPropertyBlock(_mpb, _skinSlot);
            }
            FitHead();
            _blinkAt = Time.time + (float)_rng.NextDouble() * 3.5f + 0.4f;
            _phase = (float)_rng.NextDouble() * 10f;
            _breath = (float)_rng.NextDouble() * 6f;
            _breathPh = _breath;
            _micBoom = _restPos[(int)J.Mouth] - _restPos[(int)J.Mic];   // the boom from its hinge towards the mouth (model, rest)
            _dartNext = Time.time + (float)_rng.NextDouble();
            _cord = new GameObject("Badge cord").AddComponent<LineRenderer>();
            _cord.transform.SetParent(transform, false);
            _cord.positionCount = 6; _cord.useWorldSpace = true; _cord.widthMultiplier = 0.004f; _cord.numCapVertices = 2;
            _cord.sharedMaterial = World.Pal.Get(World.Pal.SteelDark);
            _cord.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _cord.enabled = false;
            Tick(0.02f, true);
        }

        /// <summary>The joint a missing joint's stand-in hangs on (J.Count: none; the joint is required).</summary>
        static J StandInHost(J j) => j switch
        {
            J.EyeR or J.LidUpR or J.LidLoR or J.EyeL or J.LidUpL or J.LidLoL or J.Jaw or J.Mouth or J.EyeLine or J.Headband or J.Hat => J.Head,
            J.Tongue => J.Jaw,
            J.GripR => J.HandR,
            J.GripL => J.HandL,
            J.BadgeReel => J.Hips,
            J.Badge => J.BadgeReel,
            J.Mic => J.Head,
            J.Belly => J.Spine,
            _ => J.Count,
        };
        /// <summary>Where a stand-in sits on its host (model axes, metres): near enough for the look and the badge maths.</summary>
        static Vector3 StandInOffset(J j) => j switch
        {
            J.EyeR => new Vector3(0.05f, 0.1f, 0.12f), J.EyeL => new Vector3(-0.05f, 0.1f, 0.12f),
            J.EyeLine => new Vector3(0, 0.1f, 0.12f), J.Mouth => new Vector3(0, -0.02f, 0.14f),
            J.Hat => new Vector3(0, 0.3f, 0), J.Headband => new Vector3(0, 0.22f, 0),
            J.GripR or J.GripL => new Vector3(0, -0.06f, 0.02f),
            J.BadgeReel => new Vector3(-0.14f, -0.05f, 0.25f), J.Badge => new Vector3(0, -0.03f, 0),
            _ => Vector3.zero,
        };

        public bool Ok => _ok;
        public Transform Joint(string name) { int i = Array.IndexOf(JName, name); return i >= 0 && _ok ? _t[i] : null; }
        public Transform HatSocket => _ok ? _t[(int)J.Hat] : null;
        public Vector3 EyePoint => _ok ? _t[(int)J.EyeLine].position : transform.position + Vector3.up * Player.Eye;
        public Vector3 MouthPoint => _ok ? _t[(int)J.Mouth].position : transform.position + Vector3.up * 1.47f;
        public Vector3 BadgePoint => _ok ? _t[(int)J.Badge].position + _t[(int)J.Badge].rotation * Vector3.zero : transform.position;
        /// <summary>The card's printed face (centre) in the world: what a scanner reads and what others glance at.</summary>
        public Vector3 CardPoint { get; private set; }
        public Vector3 CardNormal { get; private set; }

        // ================================================================ inputs (set before Tick)
        /// <summary>World velocity of the avatar (m/s), from its smoothed position.</summary>
        public Vector3 Velocity;
        public bool Swim, Climb, Holding, Pointing;
        /// <summary>(2026-12-03) At a winch (cranking) / at the crane's controls (PFlags.Winching / PFlags.Crane).</summary>
        public bool Winch, Crane, RidingJetSki;
        /// <summary>A hold pose of the poses table by name (the Creator's Animate tab; later emotes), eased in over whatever
        /// the founder is doing; its face plays unless <see cref="FaceOverride"/> is set. Null: none.</summary>
        public string HoldPose;
        /// <summary>The player's camera pitch (deg, + = down): where the head points when nothing else draws it.</summary>
        public float AimPitch;
        public Expr Expression = Expr.Deadpan;
        /// <summary>Holding the badge out (replicated flag). Ignored while carrying, climbing or swimming: those interrupt it.</summary>
        public bool Presenting;

        float _voice, _voiceBright = .5f; int _voiceFrame = -10, _speakCalls, _speakFrame;
        /// <summary>The speech driver: one call per frame from exactly one source (the voice heard from this player, or for
        /// your own preview the voice you transmit). Stop calling and the mouth closes cleanly.</summary>
        public void Speak(float level, float brightness)
        {
            if (_speakFrame != Time.frameCount) { _speakFrame = Time.frameCount; _speakCalls = 0; }
            _speakCalls++;
            if (_speakCalls > 1) DoubleDriven++;
            _voice = Mathf.Max(0, level); _voiceBright = Mathf.Clamp01(brightness); _voiceFrame = Time.frameCount;
        }
        /// <summary>Frames in which the mouth got more than one speech source (a test asserts 0).</summary>
        public int DoubleDriven { get; private set; }

        // ---- attention: the view offers the best candidate each frame; the actor holds, clamps and releases
        Vector3 _attPoint; string _att = "", _attOffered = ""; float _attSince, _attLast = -9, _attW;
        int _attPri;
        /// <summary>Offer something to look at this frame (priority: 3 a presented badge, 2 a speaker, 1 a held tool). A new
        /// target replaces a held one only if it ranks higher or the old one has been held for its minimum (1 s).</summary>
        public void Attend(Vector3 world, string label, int priority)
        {
            if (string.IsNullOrEmpty(label)) return;
            var d = transform.InverseTransformDirection(world - EyePoint);
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            if (Mathf.Abs(yaw) > 115f) return;                                  // behind: out of reach of eyes + head + chest
            bool same = label == _att;
            bool canSwitch = _att == "" || same || priority > _attPri || Time.time - _attSince > 1.0f || Time.time - _attLast > 0.3f;
            if (_attOffered == label || canSwitch)
            {
                if (!same && canSwitch) { _att = label; _attSince = Time.time; _attPri = priority; }
                if (label == _att) { _attPoint = world; _attLast = Time.time; }
            }
            _attOffered = label;
        }

        // ================================================================ outputs (tests, the view)
        public string Attention => _attW > 0.5f ? _att : "";
        public float MouthOpen => _speech;
        public float JawDeg { get; private set; }
        public float Blink { get; private set; }
        public float EyeYaw => _eyeYaw;
        public float EyePitch => _eyePitch;
        public float HeadYaw => _headYaw;
        public float PresentAmount => _pres;
        public Vector2 BadgeSwing => new(_swX, _swZ);
        public string HatId { get; private set; } = "none";
        public bool HeadbandHidden { get; private set; }
        public int Blinks { get; private set; }
        public float MoodWeight(Expr e) => _mood[(int)e];
        /// <summary>A face of the expressions table by name (the Creator's Face tab, a hold pose): it replaces the mood while
        /// set (eased in and out). Null or unknown: the selected <see cref="Expression"/>.</summary>
        public string FaceOverride;

        // ================================================================ per frame
        float _phase, _amp, _runW, _breath, _swimW, _climbW, _holdW, _pointW, _pres;
        float _chestYaw, _headYaw, _headPitch, _eyeYaw, _eyePitch, _dartYaw, _dartPitch, _dartNext, _glanceUntil;
        bool _dartFast;
        readonly float[] _mood = { 1, 0, 0, 0 };
        float _speech, _speechBright = .5f, _jaw, _blinkT = -1, _blinkAt, _lastBlink = -9;
        Vector3 _lastPos; bool _hasLast;

        /// <summary>Pose everything for this frame. snap: settle at once (a new avatar, a capture).</summary>
        public void Tick(float dt, bool snap = false)
        {
            if (!_ok) return;
            dt = Mathf.Clamp(dt, 0, 0.1f);
            for (int i = 0; i < N; i++) _q[i] = Quaternion.identity;
            float t = Time.time;
            Vector3 hipOffset = Vector3.zero;

            // ---- 1 locomotion
            var vl = transform.InverseTransformDirection(Velocity);
            float speed = new Vector2(vl.x, vl.z).magnitude;
            if (RidingJetSki) speed = 0;
            bool climb = Climb, swim = Swim && !climb;
            _swimW = snap ? (swim ? 1 : 0) : Ease(_swimW, swim ? 1 : 0, 5f, dt);
            _climbW = snap ? (climb ? 1 : 0) : Ease(_climbW, climb ? 1 : 0, 6f, dt);
            float ground = 1 - Mathf.Max(_swimW, _climbW);
            _amp = Ease(_amp, Mathf.Clamp01(speed / 2.4f), 7f, snap ? 1 : dt);
            _runW = Ease(_runW, Mathf.Clamp01((speed - 3.6f) / 1.2f), 5f, snap ? 1 : dt);
            float stride = 1.25f + 0.16f * speed;
            _phase += dt * (speed > 0.05f ? Mathf.PI * 2f * speed / stride : 0) + dt * (swim ? 3.2f : climb ? 4f : 0);
            if (PhaseHold >= 0) _phase = PhaseHold;
            float s = Mathf.Sin(_phase), c = Mathf.Cos(_phase), a = _amp * ground;
            float thighA = (26f + 10f * _runW) * a, knee = (38f + 32f * _runW) * a;
            float tR = -thighA * s, tL = thighA * s;
            float kR = knee * Mathf.Max(0, c) + 6f * a, kL = knee * Mathf.Max(0, -c) + 6f * a;
            Pre(J.ThighR, R(Rt, tR)); Pre(J.CalfR, R(Rt, kR)); Pre(J.FootR, R(Rt, -(tR + kR) * 0.6f));
            Pre(J.ThighL, R(Rt, tL)); Pre(J.CalfL, R(Rt, kL)); Pre(J.FootL, R(Rt, -(tL + kL) * 0.6f));
            hipOffset.y += (-0.035f * Mathf.Abs(s) - 0.02f * _runW) * a;
            Pre(J.Hips, R(Up, -7f * a * s));
            Pre(J.Spine, R(Up, 5f * a * s) * R(Rt, (4f + 7f * _runW) * a));
            Pre(J.Chest, R(Up, 7f * a * s));
            // breathing and a slow weight shift when standing
            _breath += dt;
            float idle = 1 - a;
            // (2026-12-03) faster and deeper for a while after running (builds over ~3 s of running, calms over ~10 s)
            _exert = snap ? 0 : Mathf.Clamp01(_exert + (_runW * a > _exert ? 0.35f * _runW * a : -0.1f) * dt);
            _breathPh += dt * (1.6f + 2.0f * _exert);
            float inhale = Mathf.Sin(_breathPh) * (1f + 1.2f * _exert);
            Pre(J.Chest, R(Rt, -1.4f * inhale));
            // (2026-12-03) the body's inertia: stopping tips it forward, setting off back, then it settles with a wobble
            float fwdV = vl.z;
            if (snap || !_leanInit) { _prevFwd = fwdV; _accF = 0; _leanS.Reset(0); _leanInit = true; }
            float accRaw = dt > 1e-4f ? Mathf.Clamp((fwdV - _prevFwd) / dt, -20f, 20f) : 0f;
            _prevFwd = fwdV;
            _accF = Ease(_accF, accRaw, 12f, dt);
            Lean = snap ? 0 : _leanS.Step(Mathf.Clamp(-_accF * 1.6f, -8f, 8f) * ground, 9f, 0.42f, dt);
            Pre(J.Spine, R(Rt, Lean * 0.6f)); Pre(J.Chest, R(Rt, Lean * 0.4f));
            Pre(J.Hips, R(Fw, 1.6f * idle * ground * Mathf.Sin(_breath * 0.45f + Seed)));
            Pre(J.Spine, R(Fw, -1.2f * idle * ground * Mathf.Sin(_breath * 0.45f + Seed)));
            // swim: horizontal-ish, a slow breaststroke and a kick; climb: hands over hands
            if (_swimW > 0.01f)
            {
                Pre(J.Hips, R(Rt, 58f * _swimW));
                hipOffset += new Vector3(0, 0.34f, 0) * _swimW;
                float k = Mathf.Sin(_phase * 1.3f) * 22f * _swimW;
                Pre(J.ThighR, R(Rt, k)); Pre(J.ThighL, R(Rt, -k));
                Pre(J.Neck, R(Rt, -26f * _swimW)); Pre(J.Head, R(Rt, -22f * _swimW));   // the face up out of the water
            }
            if (_climbW > 0.01f)
            {
                float k = Mathf.Sin(_phase) * 24f * _climbW;
                Pre(J.ThighR, R(Rt, -30f * _climbW + k)); Pre(J.ThighL, R(Rt, -30f * _climbW - k));
                Pre(J.CalfR, R(Rt, 45f * _climbW)); Pre(J.CalfL, R(Rt, 45f * _climbW));
            }

            // ---- 2 hands
            _holdW = snap ? (Holding ? 1 : 0) : Ease(_holdW, Holding ? 1 : 0, 9f, dt);
            _pointW = snap ? (Pointing ? 1 : 0) : Ease(_pointW, Pointing && !Holding ? 1 : 0, 9f, dt);
            bool present = Presenting && !Holding && !swim && !climb;
            _pres = snap ? (present ? 1 : 0) : Ease(_pres, present ? 1 : 0, 8f, dt);
            float swing = (30f + 18f * _runW) * a;
            float elbow = 12f + (14f + 55f * _runW) * a;
            // right arm: down (review "idle": -72 about forward), swung, or carrying (-62 forward), or pointing along the aim
            {
                var down = R(Fw, -72f);
                var walk = R(Rt, swing * s) * down;
                var carry = R(Rt, -62f) * down;
                var point = R(Up, -6f) * R(Rt, -(84f - Mathf.Clamp(AimPitch, -60, 60) * 0.9f)) * R(Fw, -84f);
                var swimA = R(Rt, -120f - 50f * Mathf.Sin(_phase)) * R(Fw, -60f);
                var climbA = R(Rt, -150f - 20f * Mathf.Sin(_phase)) * R(Fw, -78f);
                var q = Quaternion.Slerp(walk, carry, _holdW);
                q = Quaternion.Slerp(q, point, _pointW);
                q = Quaternion.Slerp(q, swimA, _swimW);
                q = Quaternion.Slerp(q, climbA, _climbW);
                Pre(J.UpperArmR, q);
                float fe = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(elbow, 30f, _holdW), 4f, _pointW), 20f, Mathf.Max(_swimW, _climbW));
                Pre(J.ForeArmR, R(Rt, -fe));
            }
            // left arm: the mirror, or presenting the badge (review "show_badge": -70 forward, the forearm -35, a little in)
            {
                var down = R(Fw, 72f);
                var walk = R(Rt, -swing * s) * down;
                var carry = R(Rt, -62f) * down;
                var show = R(Up, 24f) * R(Rt, -58f) * R(Fw, 80f);
                var swimA = R(Rt, -120f - 50f * Mathf.Sin(_phase)) * R(Fw, 60f);
                var climbA = R(Rt, -150f + 20f * Mathf.Sin(_phase)) * R(Fw, 78f);
                var q = Quaternion.Slerp(walk, carry, _holdW);
                q = Quaternion.Slerp(q, show, _pres);
                q = Quaternion.Slerp(q, swimA, _swimW);
                q = Quaternion.Slerp(q, climbA, _climbW);
                Pre(J.UpperArmL, q);
                float fe = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(elbow, 30f, _holdW), 62f, _pres), 20f, Mathf.Max(_swimW, _climbW));
                Pre(J.ForeArmL, R(Rt, -fe));
                if (_pres > 0.01f) Pre(J.HandL, R(Up, 18f * _pres));
            }
            // (2026-12-03) standing with empty hands the arms relax: a little closer to the body and forward, the elbows
            // softer, the left a touch less than the right (on top of the coded pose: walking, carrying, the badge and the
            // poses' tuning are unchanged)
            {
                float relax = ArmRelax * idle * ground * (1 - _holdW) * (1 - _pointW) * (1 - _pres) * (1 - _winchW) * (1 - _craneW);   // (winch, crane: last frame's)
                Pre(J.UpperArmR, R(Rt, -4f * relax) * R(Fw, -3.5f * relax)); Pre(J.ForeArmR, R(Rt, -13f * relax));
                Pre(J.UpperArmL, R(Rt, -3f * relax) * R(Fw, 3f * relax)); Pre(J.ForeArmL, R(Rt, -10f * relax));
            }
            // the shoulders rise a little with each breath
            Pre(J.UpperArmR, R(Fw, 0.8f * inhale * ground)); Pre(J.UpperArmL, R(Fw, -0.8f * inhale * ground));

            // ---- 2b the motions' tuning and the hold poses (data: Resources/SLA/Characters/Founder.poses.json, the Creator's
            // Animate tab): per motion, rotations added on top of the coded pose above, weighted by how much of it is playing
            bool atWinch = Winch && !swim && !climb, atCrane = Crane && !atWinch && !swim && !climb;
            _winchW = snap ? (atWinch ? 1 : 0) : Ease(_winchW, atWinch ? 1 : 0, 6f, dt);
            _craneW = snap ? (atCrane ? 1 : 0) : Ease(_craneW, atCrane ? 1 : 0, 6f, dt);
            {
                var ps = Poses; float gw = ground * (1 - _winchW) * (1 - _craneW);
                Span<float> mw = stackalloc float[MotionNames.Length];
                mw[0] = (1 - _amp) * gw; mw[1] = a * (1 - _runW) * (1 - _winchW) * (1 - _craneW); mw[2] = a * _runW * (1 - _winchW) * (1 - _craneW);
                mw[3] = _holdW; mw[4] = _pointW; mw[5] = _pres; mw[6] = _swimW; mw[7] = _climbW; mw[8] = _winchW; mw[9] = _craneW;
                for (int i = 0; i < MotionNames.Length; i++)
                {
                    if (mw[i] < 1e-3f) continue;
                    var def = ps?.Motion(MotionNames[i]) ?? BuiltInMotion(MotionNames[i]);
                    if (def != null) ApplyPoseDef(def, mw[i], t, ref hipOffset);
                }
                var hp = string.IsNullOrEmpty(HoldPose) ? null : ps?.Hold(HoldPose);
                if (hp != null) _holdP = hp;
                _holdPW = snap ? (hp != null ? 1 : 0) : Ease(_holdPW, hp != null ? 1 : 0, 7f, dt);
                if (_holdPW < 1e-3f) _holdP = null;
                if (_holdP != null) ApplyPoseDef(_holdP, _holdPW, t, ref hipOffset);
            }

            // ---- 3 look (MokkiWeekend CastActor numbers)
            if (RidingJetSki)
            {
                hipOffset.y -= .35f;
                Pre(J.ThighL, R(Fw, 19f) * R(Rt, -54f));
                Pre(J.ThighR, R(Fw, -19f) * R(Rt, -54f));
                Pre(J.CalfL, R(Rt, 80f)); Pre(J.CalfR, R(Rt, 80f));
                Pre(J.FootL, R(Rt, -21f)); Pre(J.FootR, R(Rt, -21f));
                Pre(J.Spine, R(Rt, 13f));
                Pre(J.UpperArmL, R(Rt, -57f)); Pre(J.UpperArmR, R(Rt, -57f));
                Pre(J.ForeArmL, R(Rt, -13f)); Pre(J.ForeArmR, R(Rt, -13f));
            }
            float lookYaw = 0, lookPitch = Mathf.Clamp(AimPitch, -60, 70);
            bool attending = _att != "" && Time.time - _attLast < 0.6f;     // released 0.6 s after the target stops being offered
            _attW = snap ? (attending ? 1 : 0) : Ease(_attW, attending ? 1 : 0, attending ? 5f : 2.5f, dt);
            if (!attending && _attW < 0.02f) { _att = ""; _attPri = 0; }
            if (_attW > 0.001f)
            {
                var d = transform.InverseTransformDirection(_attPoint - EyePoint);
                float ay = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, ap = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
                lookYaw = Mathf.Lerp(lookYaw, ay, _attW);
                lookPitch = Mathf.Lerp(lookPitch, ap, _attW);
            }
            if (_pres > 0.3f && _att == "") { lookPitch = Mathf.Lerp(lookPitch, 28f, 0.5f * _pres); lookYaw = Mathf.Lerp(lookYaw, -8f, _pres); }   // a glance at the own card
            float wantChest = Mathf.Clamp(lookYaw * .25f, -24, 24);
            if (snap) _chestS.Reset(wantChest);
            _chestYaw = snap ? wantChest : _chestS.Step(wantChest, 7f, 0.75f, dt);
            float wantHead = Mathf.Clamp((lookYaw - _chestYaw) * .88f, -58, 58), wantPitch = Mathf.Clamp(lookPitch * .8f, -16, 18) * (1 - _swimW);   // Mokki -22..26: the bean has no neck, the collar would show
            Darts(dt, snap, wantHead - _headYaw);
            // (2026-12-03) the eyes lead: on a jump of the look the head waits a beat (the eyes are already on it), then turns on a
            // spring that overshoots a little and settles; meanwhile the eyes counter-turn to stay on the target
            if (snap) { _headGoalY = wantHead; _headGoalP = wantPitch; _headWait = 0; _headYawS.Reset(wantHead); _headPitchS.Reset(wantPitch); }
            else if (Mathf.Abs(wantHead - _headGoalY) > 8f || Mathf.Abs(wantPitch - _headGoalP) > 6f)
            {
                _headWait += dt;
                if (_headWait >= HeadLag) { _headGoalY = wantHead; _headGoalP = wantPitch; _headWait = 0; }
            }
            else { _headGoalY = wantHead; _headGoalP = wantPitch; _headWait = 0; }
            _headYaw = snap ? wantHead : Mathf.Clamp(_headYawS.Step(_headGoalY, 13f, 0.62f, dt), -64f, 64f);
            _headPitch = snap ? wantPitch : Mathf.Clamp(_headPitchS.Step(_headGoalP, 13f, 0.66f, dt), -20f, 22f);
            float eyeRate = _dartFast ? 60f : 26f;
            float wantEyeYaw = Mathf.Clamp(lookYaw - _chestYaw - _headYaw + _dartYaw, -34, 34);
            float wantEyePitch = Mathf.Clamp(lookPitch - _headPitch + _dartPitch, -20, 22);
            _eyeYaw = snap ? wantEyeYaw : Ease(_eyeYaw, wantEyeYaw, eyeRate, dt);
            _eyePitch = snap ? wantEyePitch : Ease(_eyePitch, wantEyePitch, eyeRate, dt);
            Pre(J.Spine, R(Up, _chestYaw * .4f)); Pre(J.Chest, R(Up, _chestYaw * .6f));
            // Mokki splits .36/.64 (a neck under a head). The bean's collar follows the Neck bone and its skin the Head: turning
            // mostly from the neck keeps skin and collar together (a .64 head share pushed the skin out through the collar)
            Pre(J.Neck, R(Up, _headYaw * .8f) * R(Rt, _headPitch * .8f));
            Pre(J.Head, R(Up, _headYaw * .2f) * R(Rt, _headPitch * .2f));

            // ---- 4 face
            Face(dt, t, snap);

            // ---- 5 badge
            SwingBadge(dt, snap);
            Secondary(dt, snap, inhale);

            Compose(hipOffset);
            ApplyShapes();
            PlaceBadge();
            PushLook();
        }

        // ================================================================ (2026-12-03) brows and secondary motion
        /// <summary>The brows' colour for a skin colour: the same hue, richer and much darker (reads on every palette).</summary>
        /// <summary>(2026-12-03) How much the arms relax when standing with empty hands (0: the pose before).</summary>
        public static float ArmRelax = 1f;

        public static Color BrowTint(Color skin)
        {
            Color.RGBToHSV(skin, out float h, out float s, out float v);
            return Color.HSVToRGB(h, Mathf.Clamp01(s * 1.15f + 0.25f), v * 0.36f);
        }

        static FounderRig _rig; static bool _rigLooked;
        /// <summary>The forge's manifest in Resources (the lids' and brows' angles), or null.</summary>
        public static FounderRig Rig
        {
            get
            {
                if (!_rigLooked)
                {
                    _rigLooked = true;
                    var ta = Resources.Load<TextAsset>("SLA/Characters/Founder.rig");
                    if (ta) { try { _rig = JsonUtility.FromJson<FounderRig>(ta.text); } catch (Exception e) { Debug.LogWarning("[SLA] founder: Founder.rig.json unreadable: " + e.Message); } }
                }
                return _rig;
            }
        }

        const float BrowGap = 4f;
        /// <summary>(tests) This frame's smallest angle between a brow's lower edge and its upper lid's edge (deg, about the eye).</summary>
        public float BrowMargin { get; private set; } = 99f;

        /// <summary>Raise a brow (both of its up shapes alike) until its lower edge is BrowGap above the upper lid's edge: a lid
        /// opened wide (panic, surprise, a look up) would otherwise rise in front of it. The angles are about the eye's centre,
        /// which is the lid's axis and the brow's (the forge turns the brow shapes about it).</summary>
        void BrowGuard(string side, FounderRig.Brow b, FounderRig.Eye e, float lid)
        {
            if (b == null || b.low == null || b.low.Length < 3 || e == null || b.up <= 0) return;
            string iu = "browInnerUp" + side, ou = "browOuterUp" + side, dn = "browDown" + side;
            if (!_keys.ContainsKey(iu) || !_keys.ContainsKey(ou) || !_keys.ContainsKey(dn)) return;
            float edge = e.upperEdge - lid;
            float Th(int k) { float t = k * .5f; return b.low[k] + b.up * (_keys[iu] * (1 - .75f * t) + _keys[ou] * (.25f + .75f * t)) - b.down * _keys[dn] * (1 - .45f * t); }
            float need = 0;
            for (int k = 0; k < 3; k++) need = Mathf.Max(need, edge + BrowGap - Th(k));
            if (need > 0) { float add = need / (1.25f * b.up); Key(iu, add); Key(ou, add); }
            for (int k = 0; k < 3; k++) BrowMargin = Mathf.Min(BrowMargin, Th(k) - edge);
        }

        /// <summary>A damped spring (semi-implicit, sub-stepped). force: an extra acceleration (inertia).</summary>
        struct Spring
        {
            public float x, v;
            public void Reset(float to) { x = to; v = 0; }
            public float Step(float target, float w, float z, float dt, float force = 0f)
            {
                int n = Mathf.Max(1, Mathf.CeilToInt(dt * w / 0.2f)); float h = dt / n;
                for (int i = 0; i < n; i++) { v += (w * w * (target - x) - 2f * z * w * v + force) * h; x += v * h; }
                return x;
            }
        }
        Spring _headYawS, _headPitchS, _chestS, _leanS, _bellyS, _reelS, _twistS;
        float _headGoalY, _headGoalP, _headWait, _prevFwd, _accF, _exert, _breathPh, _yaw1, _yawRate1;
        bool _leanInit, _secInit;
        Vector3 _micD, _micV, _tip1, _tipV1, _sp1, _spV1, _micBoom; bool _secVel;
        const float HeadLag = 0.11f;
        /// <summary>(tests) This frame's secondary motion (deg): the stop/start lean, the mic boom's swing, the belly, the reel, the card's twist.</summary>
        public float Lean { get; private set; }
        public float MicSwing { get; private set; }
        public float BellyDeg => _bellyS.x;
        public float ReelDeg => _reelS.x;
        public float Twist { get; private set; }
        /// <summary>(tests) How hard the founder is breathing after running (0..1).</summary>
        public float Exertion => _exert;

        /// <summary>The springs on the mic boom, the belly, the badge reel and the card's twist, driven by how the body moved
        /// over the last frames (as last composed: applied in this frame's compose). Each observer simulates them; nothing is
        /// replicated.</summary>
        void Secondary(float dt, bool snap, float inhale)
        {
            Vector3 tip = _t[(int)J.Mouth].position, sp = _t[(int)J.Spine].position;
            float yaw = transform.eulerAngles.y;
            if (snap || !_secInit || dt <= 1e-4f)
            {
                _tip1 = tip; _sp1 = sp; _tipV1 = _spV1 = Vector3.zero; _secVel = false; _yaw1 = yaw; _yawRate1 = 0;
                _micD = _micV = Vector3.zero; _bellyS.Reset(0); _reelS.Reset(0); _twistS.Reset(0); _secInit = true;
                MicSwing = 0; Twist = 0;
                return;
            }
            // each frame's velocity over its own dt, then their difference: uneven frames at a steady speed give no
            // acceleration (a second difference over one dt^2 read 16 ms then 14 ms frames at 5 m/s as ~70 m/s^2)
            Vector3 vTip = (tip - _tip1) / dt, vSp = (sp - _sp1) / dt;
            if (!_secVel) { _tipV1 = vTip; _spV1 = vSp; _secVel = true; }   // the first frame after a reset: no kick if already moving
            Vector3 aTip = (vTip - _tipV1) / dt, aSp = (vSp - _spV1) / dt;
            _tip1 = tip; _sp1 = sp; _tipV1 = vTip; _spV1 = vSp;
            if (aTip.sqrMagnitude > 3600f || aSp.sqrMagnitude > 3600f) aTip = aSp = Vector3.zero;   // a snap (respawn, a correction)
            float yawRate = Mathf.DeltaAngle(_yaw1, yaw) / dt; _yaw1 = yaw;
            float yawAcc = Mathf.Clamp((yawRate - _yawRate1) / dt, -3000f, 3000f); _yawRate1 = yawRate;
            if (Mathf.Abs(yawRate) > 2000f) yawAcc = 0;

            // the mic: a stiff, lightly damped boom from its hinge at the ear cup; its tip lags what the head does
            float len = _micBoom.magnitude;
            if (len > 0.02f)
            {
                var bn = _micBoom / len;
                var a = Quaternion.Inverse(_d[(int)J.Head]) * (Quaternion.Inverse(transform.rotation) * aTip);
                a -= bn * Vector3.Dot(a, bn);
                const float w = 14f, z = 0.2f;
                int n = Mathf.Max(1, Mathf.CeilToInt(dt * w / 0.2f)); float h = dt / n;
                for (int i = 0; i < n; i++) { _micV += (-w * w * _micD - 2f * z * w * _micV - a) * h; _micD += _micV * h; }
                _micD -= bn * Vector3.Dot(_micD, bn); _micV -= bn * Vector3.Dot(_micV, bn);
                if (_micD.magnitude > 0.25f * len) { _micD = _micD.normalized * (0.25f * len); _micV *= 0.5f; }
                Pre(J.Mic, Quaternion.FromToRotation(_micBoom, _micBoom + _micD));
                MicSwing = Mathf.Atan2(_micD.magnitude, len) * Mathf.Rad2Deg;
            }
            // the belly and the badge reel lag the body's ups and downs (each step, a stop); the belly breathes a little
            float up = Vector3.Dot(aSp, transform.up);
            _bellyS.Step(-0.8f * inhale, 15f, 0.22f, dt, 45f * up);
            if (Mathf.Abs(_bellyS.x) > 6f) { _bellyS.x = Mathf.Clamp(_bellyS.x, -6f, 6f); _bellyS.v *= 0.5f; }
            Pre(J.Belly, R(Rt, _bellyS.x));
            _reelS.Step(0f, 18f, 0.3f, dt, 40f * up);
            if (Mathf.Abs(_reelS.x) > 8f) { _reelS.x = Mathf.Clamp(_reelS.x, -8f, 8f); _reelS.v *= 0.5f; }
            Pre(J.BadgeReel, R(Rt, _reelS.x));
            // the card twists on its clip when the body turns sharply, and spins back
            Twist = Mathf.Clamp(_twistS.Step(0f, 9f, 0.15f, dt, -0.5f * yawAcc), -40f, 40f);
        }

        // ================================================================ the head's contact shadow (SLA/Character _HeadOcc)
        static readonly int HeadOccId = Shader.PropertyToID("_HeadOcc"), MouthCId = Shader.PropertyToID("_MouthC");
        static readonly int LashId = Shader.PropertyToID("_Lash"), BlushId = Shader.PropertyToID("_Blush"), InnerLipId = Shader.PropertyToID("_InnerLip");
        static readonly Dictionary<Mesh, bool> MaskMeshes = new Dictionary<Mesh, bool>();

        /// <summary>(2026-12-03) Whether the body carries the forge's face masks (the lash line, cheeks and lips' inside in
        /// vertex g, b, a, stored inverted). Without them the skin's mask terms are off for this founder.</summary>
        public bool FaceMasks { get; private set; }

        /// <summary>A mesh has the masks when some vertex is inside the lips (alpha under 0.5): the forge writes all three
        /// together. Unreadable or colourless meshes have none. Cached per mesh.</summary>
        public static bool HasFaceMasks(Mesh mesh)
        {
            if (!mesh) return false;
            if (MaskMeshes.TryGetValue(mesh, out bool has)) return has;
            has = false;
            if (mesh.isReadable && mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color))
                foreach (var c in mesh.colors) if (c.a < 0.5f) { has = true; break; }
            MaskMeshes[mesh] = has;
            return has;
        }
        static readonly int EyeRcId = Shader.PropertyToID("_EyeRc"), EyeLcId = Shader.PropertyToID("_EyeLc"), GazeRId = Shader.PropertyToID("_GazeR"),
            GazeLId = Shader.PropertyToID("_GazeL"), HeadUpId = Shader.PropertyToID("_HeadUpV"), HeadFwId = Shader.PropertyToID("_HeadFwV");

        /// <summary>(2026-12-03) The lids' edges this frame, degrees up from straight ahead: right upper, right lower, left
        /// upper, left lower (Face). The eye shader's lid shadow follows them.</summary>
        public Vector4 LidEdges { get; private set; } = new Vector4(30, -20, 30, -20);
        /// <summary>(2026-12-03) The right eye's centre and radius as last pushed to the eye materials (w 0: never).</summary>
        public Vector4 EyePushed { get; private set; }

        /// <summary>(2026-12-03) Each eyeball's centre and radius, its gaze, the head's up and forward and the lids' edges,
        /// to the eye materials (SLA/Character's eye path: iris detail, lid shadow). The eye slots read the renderer's own
        /// block (only skin, polo, brow and card slots carry blocks of their own).</summary>
        void PushEyes()
        {
            var em = Rig?.eyes; if (em?.R == null || em.L == null || em.R.forward == null || em.L.forward == null) return;
            var root = transform.rotation; float sc = transform.lossyScale.y;
            Vector4 Ball(J j, FounderRig.Eye e) { var p = _t[(int)j].position; return new Vector4(p.x, p.y, p.z, e.radius * 0.985f * sc); }
            Vector4 Gaze(J j, FounderRig.Eye e, float edge)
            {
                var g = root * _d[(int)j] * new Vector3(e.forward[0], e.forward[1], e.forward[2]).normalized;
                return new Vector4(g.x, g.y, g.z, edge);
            }
            var up = root * _d[(int)J.Head] * Vector3.up; var fw = root * _d[(int)J.Head] * Vector3.forward;
            var eR = Ball(J.EyeR, em.R); EyePushed = eR;
            _mpb.Clear(); _body.GetPropertyBlock(_mpb);
            _mpb.SetVector(EyeRcId, eR); _mpb.SetVector(EyeLcId, Ball(J.EyeL, em.L));
            _mpb.SetVector(GazeRId, Gaze(J.EyeR, em.R, LidEdges.x)); _mpb.SetVector(GazeLId, Gaze(J.EyeL, em.L, LidEdges.z));
            _mpb.SetVector(HeadUpId, new Vector4(up.x, up.y, up.z, LidEdges.y)); _mpb.SetVector(HeadFwId, new Vector4(fw.x, fw.y, fw.z, LidEdges.w));
            _body.SetPropertyBlock(_mpb);
        }
        /// <summary>(2026-12-03) The mouth's front and width to the skin: the shader turns the skin's back faces near it lip
        /// red (the lips' far side, seen only through the open mouth).</summary>
        void PushMouth()
        {
            if (_skinSlot < 0 || !FaceMasks) return;
            float w = Rig?.mouth != null ? Rig.mouth.width : 0f; if (w <= 0) return;
            var p = _t[(int)J.Mouth].position;
            MouthPushed = new Vector4(p.x, p.y, p.z, w * transform.lossyScale.y);
            _mpb.Clear(); _body.GetPropertyBlock(_mpb, _skinSlot); _mpb.SetVector(MouthCId, MouthPushed); _body.SetPropertyBlock(_mpb, _skinSlot);
        }
        /// <summary>(2026-12-03) The mouth as last pushed to the skin (w 0: never).</summary>
        public Vector4 MouthPushed { get; private set; }
        static readonly Dictionary<Mesh, Vector4> HeadFits = new Dictionary<Mesh, Vector4>();
        Vector4 _headFit;   // the sphere under the head: its centre in the Head joint's space, its radius in the model's (w 0: none)
        /// <summary>The head's sphere in the world (xyz, radius; w 0: none): tests and the Creator.</summary>
        public Vector4 HeadOccluder { get; private set; }

        /// <summary>A sphere for the lower head, from the skin the Head and Jaw joints carry (the model at rest): as wide as
        /// the head, sitting on its lowest point. The shader darkens what looks up at it (collar, shoulders, chest).</summary>
        void FitHead()
        {
            _headFit = Vector4.zero;
            var mesh = _body ? _body.sharedMesh : null;
            if (!mesh || _skinSlot < 0 || !mesh.isReadable) return;
            if (HeadFits.TryGetValue(mesh, out _headFit)) return;
            var head = _t[(int)J.Head]; var bones = _body.bones;
            int hi = Array.IndexOf(bones, head), ji = Array.IndexOf(bones, _t[(int)J.Jaw]);
            if (hi >= 0)
            {
                var vs = mesh.vertices; var bw = mesh.boneWeights; var bind = mesh.bindposes;
                var toModel = transform.worldToLocalMatrix * head.localToWorldMatrix * bind[hi];
                bool any = false; Vector3 lo = Vector3.zero, up = Vector3.zero;
                foreach (int v in mesh.GetTriangles(_skinSlot))
                {
                    int b = bw[v].boneIndex0; if (b != hi && b != ji) continue;
                    var p = toModel.MultiplyPoint3x4(vs[v]);
                    if (!any) { lo = up = p; any = true; } else { lo = Vector3.Min(lo, p); up = Vector3.Max(up, p); }
                }
                if (any)
                {
                    float r = 0.25f * ((up.x - lo.x) + (up.z - lo.z)) * 0.95f;
                    var c = new Vector3((lo.x + up.x) * 0.5f, lo.y + r, (lo.z + up.z) * 0.5f);
                    var inHead = head.InverseTransformPoint(transform.TransformPoint(c));
                    _headFit = new Vector4(inHead.x, inHead.y, inHead.z, r);
                }
            }
            HeadFits[mesh] = _headFit;
        }

        /// <summary>This frame's head sphere to the body's materials. The skin and polo slots carry their own blocks (the
        /// player's colours), so it goes into those too. Tick calls it; the Creator calls it where it poses the model itself.</summary>
        public void PushLook()
        {
            if (_body && _ok) { PushEyes(); PushMouth(); }
            if (!_body || _headFit.w <= 0) { HeadOccluder = Vector4.zero; return; }
            var c = _t[(int)J.Head].TransformPoint(new Vector3(_headFit.x, _headFit.y, _headFit.z));
            var v = new Vector4(c.x, c.y, c.z, _headFit.w * transform.lossyScale.y);
            HeadOccluder = v;
            _mpb.Clear(); _body.GetPropertyBlock(_mpb); _mpb.SetVector(HeadOccId, v); _body.SetPropertyBlock(_mpb);
            if (_skinSlot >= 0) { _mpb.Clear(); _body.GetPropertyBlock(_mpb, _skinSlot); _mpb.SetVector(HeadOccId, v); _body.SetPropertyBlock(_mpb, _skinSlot); }
            if (_poloSlot >= 0) { _mpb.Clear(); _body.GetPropertyBlock(_mpb, _poloSlot); _mpb.SetVector(HeadOccId, v); _body.SetPropertyBlock(_mpb, _poloSlot); }
        }

        // ================================================================ poses as data (the Creator's Animate tab)
        /// <summary>A motion's tuning or a hold pose: per joint a rotation (degrees: x bends about the right axis, y turns about
        /// up, z tilts about forward, in the frame the joint is posed in), wiggles (a joint swung about one axis), a hip drop
        /// (metres) and, for a hold, a face of the expressions table.</summary>
        public sealed class PoseDef
        {
            public string name = "", face = ""; public float drop;
            public readonly Dictionary<string, Vector3> joints = new();
            public readonly List<Wiggle> wiggle = new();
            public PoseDef Copy(string n)
            {
                var c = new PoseDef { name = n, face = face, drop = drop };
                foreach (var kv in joints) c.joints[kv.Key] = kv.Value;
                foreach (var w in wiggle) c.wiggle.Add(new Wiggle { joint = w.joint, axis = w.axis, deg = w.deg, hz = w.hz, phase = w.phase });
                return c;
            }
        }
        public sealed class Wiggle { public string joint = ""; public int axis; public float deg, hz = 1f, phase; }
        /// <summary>The game's motions, in the order the poses table and the Creator list them.</summary>
        public static readonly string[] MotionNames = { "idle", "walk", "run", "carry", "point", "badge", "swim", "climb", "winch", "crane" };
        /// <summary>The joints a pose may turn (the body's; the face has the expressions table).</summary>
        public static readonly string[] PoseJoints = { "Hips", "Spine", "Chest", "Neck", "Head", "UpperArm.R", "ForeArm.R", "Hand.R", "UpperArm.L", "ForeArm.L", "Hand.L",
                                                       "Thigh.R", "Calf.R", "Foot.R", "Thigh.L", "Calf.L", "Foot.L" };
        public sealed class PoseSet
        {
            public readonly List<PoseDef> Motions = new(), Holds = new();
            public PoseDef Motion(string n) { foreach (var p in Motions) if (p.name == n) return p; return null; }
            public PoseDef Hold(string n) { foreach (var p in Holds) if (p.name == n) return p; return null; }
            public static PoseSet Parse(string text)
            {
                var r = new PoseSet(); var j = Json.Parse(text);
                void Read(string key, List<PoseDef> into)
                {
                    if (!j.Has(key)) return;
                    foreach (var o in j.Arr(key))
                    {
                        var p = new PoseDef { name = o.S("name"), face = o.S("face"), drop = o.F("drop") };
                        if (o.Has("joints")) foreach (var kv in o.Obj("joints")) { if (kv.Value is List<object> l && l.Count == 3) { var f = l.Floats(); p.joints[kv.Key] = new Vector3(f[0], f[1], f[2]); } }
                        if (o.Has("wiggle")) foreach (var w in o.Arr("wiggle"))
                                p.wiggle.Add(new Wiggle { joint = w.S("joint"), axis = Mathf.Clamp(w.I("axis"), 0, 2), deg = w.F("deg"), hz = w.F("hz", 1f), phase = w.F("phase") });
                        if (p.name.Length > 0) into.Add(p);
                    }
                }
                Read("motions", r.Motions); Read("holds", r.Holds);
                return r;
            }
        }
        static PoseSet _poseSet; static bool _poseLooked;
        /// <summary>The poses table in use: the posted Resources one, or what the Creator set (<see cref="UsePoses"/>).</summary>
        public static PoseSet Poses
        {
            get
            {
                if (!_poseLooked)
                {
                    _poseLooked = true;
                    var ta = Resources.Load<TextAsset>("SLA/Characters/Founder.poses");
                    if (ta) { try { _poseSet = PoseSet.Parse(ta.text); } catch (Exception e) { Debug.LogWarning("[SLA] founder: Founder.poses.json unreadable, the coded motions only: " + e.Message); } }
                }
                return _poseSet;
            }
        }
        public static void UsePoses(PoseSet set) { _poseSet = set; _poseLooked = true; }
        /// <summary>The coded tuning of a motion (the winch and the crane's poses; the others have none), or null.</summary>
        public static PoseDef BuiltInMotion(string n)
        {
            if (n == "winch")
            {
                var p = new PoseDef { name = n };   // both hands on the crank in front, the right one turning it; a braced stance
                p.joints["UpperArm.R"] = new Vector3(-52, 0, 8); p.joints["ForeArm.R"] = new Vector3(-38, 0, 0);
                p.joints["UpperArm.L"] = new Vector3(-48, 0, -8); p.joints["ForeArm.L"] = new Vector3(-42, 0, 0);
                p.joints["Spine"] = new Vector3(9, 0, 0); p.joints["Thigh.R"] = new Vector3(-10, 0, 0); p.joints["Calf.R"] = new Vector3(14, 0, 0); p.joints["Thigh.L"] = new Vector3(7, 0, 0);
                p.wiggle.Add(new Wiggle { joint = "UpperArm.R", axis = 0, deg = 14, hz = 0.8f });
                p.wiggle.Add(new Wiggle { joint = "UpperArm.R", axis = 2, deg = 9, hz = 0.8f, phase = 1.571f });
                p.wiggle.Add(new Wiggle { joint = "ForeArm.R", axis = 0, deg = 10, hz = 0.8f, phase = 1.571f });
                p.wiggle.Add(new Wiggle { joint = "Chest", axis = 1, deg = 4, hz = 0.8f });
                return p;
            }
            if (n == "crane")
            {
                var p = new PoseDef { name = n };   // at the levers: forearms forward, a small lean, the hands working the levers
                p.joints["UpperArm.R"] = new Vector3(-36, 0, 6); p.joints["ForeArm.R"] = new Vector3(-58, 0, 0);
                p.joints["UpperArm.L"] = new Vector3(-36, 0, -6); p.joints["ForeArm.L"] = new Vector3(-58, 0, 0);
                p.joints["Spine"] = new Vector3(6, 0, 0);
                p.wiggle.Add(new Wiggle { joint = "ForeArm.R", axis = 0, deg = 6, hz = 0.5f });
                p.wiggle.Add(new Wiggle { joint = "ForeArm.L", axis = 0, deg = 4, hz = 0.35f, phase = 1f });
                return p;
            }
            return null;
        }
        float _winchW, _craneW, _holdPW; PoseDef _holdP;
        /// <summary>How much of a motion or hold is playing (0..1): the Creator's check and tests.</summary>
        public float HoldWeight => _holdPW;
        public float WinchWeight => _winchW;
        public float CraneWeight => _craneW;
        /// <summary>This frame's rotation of a posable joint (its frame's axes), for the Creator's check.</summary>
        public Quaternion PoseOf(string joint) { int i = Array.IndexOf(JName, joint); return i >= 0 ? _q[i] : Quaternion.identity; }

        void ApplyPoseDef(PoseDef p, float w, float t, ref Vector3 hipOffset)
        {
            foreach (var kv in p.joints)
            {
                int i = Array.IndexOf(JName, kv.Key); if (i < 0) continue;
                var e = kv.Value * w;
                Pre((J)i, R(Up, e.y) * R(Rt, e.x) * R(Fw, e.z));
            }
            foreach (var g in p.wiggle)
            {
                int i = Array.IndexOf(JName, g.joint); if (i < 0) continue;
                float deg = g.deg * w * Mathf.Sin(t * Mathf.PI * 2f * g.hz + g.phase);
                Pre((J)i, R(g.axis == 0 ? Rt : g.axis == 1 ? Up : Fw, deg));
            }
            hipOffset.y -= p.drop * w;
        }

        void Darts(float dt, bool snap, float headToGo)
        {
            if (snap) { _dartYaw = _dartPitch = 0; _dartFast = false; return; }
            float now = Time.time; _dartFast = true;
            if (Mathf.Abs(headToGo) > 24f && _blinkT < 0 && now - _lastBlink > .7f) StartBlink();   // a big head turn begins with a blink
            if (now < _dartNext) { _dartFast = false; return; }
            if (now >= _glanceUntil && _rng.NextDouble() < .14 && _att == "")
            {
                _dartYaw = Rand(6f, 13f) * (_rng.NextDouble() < .5 ? -1 : 1); _dartPitch = Rand(2f, 9f);
                _glanceUntil = now + Rand(3.5f, 8f); _dartNext = now + Rand(.28f, .6f); return;
            }
            _dartYaw = Rand(-3.4f, 3.4f); _dartPitch = Rand(-1.6f, 2.6f); _dartNext = now + Rand(.55f, 2.1f);
        }
        float Rand(float a, float b) => a + (float)_rng.NextDouble() * (b - a);
        /// <summary>A blink now (the Creator's Face tab).</summary>
        public void BlinkNow() { if (_blinkT < 0) StartBlink(); }
        void StartBlink() { _blinkT = 0; _lastBlink = Time.time; Blinks++; }

        // expression presets (founder_review.py FACE, in Unity degrees: + on an upper lid closes it, + on a lower lid opens it).
        // (2026-12-03, the Creator's Face tab) the table Resources/SLA/Characters/Founder.faces.json (the profile's faces.json,
        // posted) overrides them by name; these stay the fallback (no table, a face missing from it).
        public sealed class FaceDef { public string name; public float upR, upL, loR, loL, jaw, eyeYaw, eyePitch; public (string k, float w)[] keys = Array.Empty<(string, float)>(); }
        static readonly FaceDef[] Presets =
        {
            new() { name = "deadpan", upR = 8, upL = 8, loR = -3, loL = -3, keys = new[] { ("mouthPress", .15f), ("browDownLeft", .15f), ("browDownRight", .15f) } },
            new() { name = "pleased", upR = 6, upL = 6, loR = -14, loL = -14, keys = new[] { ("mouthSmileLeft", .8f), ("mouthSmileRight", .8f), ("browOuterUpLeft", .35f), ("browOuterUpRight", .35f), ("browInnerUpLeft", .1f), ("browInnerUpRight", .1f) } },
            new() { name = "suspicious", upR = -4, upL = 16, loR = -4, loL = -14, eyeYaw = 14, keys = new[] { ("mouthPress", .6f), ("mouthFrownLeft", .4f), ("browDownLeft", .7f), ("browOuterUpRight", .5f), ("browInnerUpRight", .3f) } },
            new() { name = "panic", upR = -30, upL = -30, loR = 12, loL = 12, jaw = 11, keys = new[] { ("mouthOpenModel", .85f), ("mouthStretchLeft", .5f), ("mouthStretchRight", .5f), ("browInnerUpLeft", .9f), ("browInnerUpRight", .9f), ("browOuterUpLeft", .5f), ("browOuterUpRight", .5f) } },
        };
        /// <summary>The expressions table: the moods (by name), the other faces, the blink's lid angles and the jaw's range.</summary>
        public sealed class FaceSet
        {
            public readonly List<FaceDef> Faces = new();
            public float BlinkUp = 48f, BlinkLo = -12f, JawDeg = 24f;
            public FaceDef Find(string n) { foreach (var f in Faces) if (f.name == n) return f; return null; }
            public static FaceSet Parse(string text)
            {
                var r = new FaceSet(); var j = Json.Parse(text);
                if (j.Has("blink")) { var b = j.Obj("blink"); r.BlinkUp = b.F("up", 48f); r.BlinkLo = b.F("lo", -12f); }
                r.JawDeg = Mathf.Max(1f, j.F("jawDeg", 24f));
                if (j.Has("faces"))
                    foreach (var o in j.Arr("faces"))
                    {
                        var f = new FaceDef { name = o.S("name"), upR = o.F("upR"), upL = o.F("upL"), loR = o.F("loR"), loL = o.F("loL"), jaw = o.F("jaw"), eyeYaw = o.F("eyeYaw"), eyePitch = o.F("eyePitch") };
                        var ks = new List<(string, float)>();
                        if (o.Has("keys")) foreach (var kv in o.Obj("keys")) if (kv.Value is double w) ks.Add((kv.Key, (float)w));
                        f.keys = ks.ToArray();
                        if (f.name.Length > 0) r.Faces.Add(f);
                    }
                return r;
            }
        }
        static FaceSet _faceSet; static bool _faceLooked;
        /// <summary>The table in use: the posted Resources one, or what the Creator set (<see cref="UseFaces"/>).</summary>
        public static FaceSet Faces
        {
            get
            {
                if (!_faceLooked)
                {
                    _faceLooked = true;
                    var ta = Resources.Load<TextAsset>("SLA/Characters/Founder.faces");
                    if (ta) { try { _faceSet = FaceSet.Parse(ta.text); } catch (Exception e) { Debug.LogWarning("[SLA] founder: Founder.faces.json unreadable, the built-in faces instead: " + e.Message); } }
                }
                return _faceSet;
            }
        }
        /// <summary>(the Creator) a table for every founder from now on (null: the built-in faces).</summary>
        public static void UseFaces(FaceSet set) { _faceSet = set; _faceLooked = true; }
        /// <summary>A copy of a built-in face (the moods' coded values) by name, or null.</summary>
        public static FaceDef BuiltInFace(string n)
        {
            var p = Array.Find(Presets, f => f.name == n); if (p == null) return null;
            return new FaceDef { name = p.name, upR = p.upR, upL = p.upL, loR = p.loR, loL = p.loL, jaw = p.jaw, eyeYaw = p.eyeYaw, eyePitch = p.eyePitch, keys = (ValueTuple<string, float>[])p.keys.Clone() };
        }
        static FaceDef MoodFace(int i) => Faces?.Find(Presets[i].name) ?? Presets[i];
        float _ovW; FaceDef _ovFace;

        void Face(float dt, float t, bool snap)
        {
            for (int i = 0; i < 4; i++) _mood[i] = snap ? ((int)Expression == i ? 1 : 0) : Ease(_mood[i], (int)Expression == i ? 1 : 0, 6.5f, dt);
            var names = new List<string>(_keys.Keys); foreach (var n in names) _keys[n] = 0;
            float upR = 0, upL = 0, loR = 0, loL = 0, faceJaw = 0, eyeOff = 0, pitchOff = 0;
            var set = Faces; float jawMax = set?.JawDeg ?? 24f;
            string ovName = !string.IsNullOrEmpty(FaceOverride) ? FaceOverride : _holdP != null && _holdP.name == HoldPose && _holdP.face.Length > 0 ? _holdP.face : null;
            var ov = ovName == null ? null : set?.Find(ovName) ?? Array.Find(Presets, f => f.name == ovName);
            if (ov != null) _ovFace = ov;
            _ovW = snap ? (ov != null ? 1 : 0) : Ease(_ovW, ov != null ? 1 : 0, 6.5f, dt);
            if (_ovW < 1e-4f) _ovFace = null;
            for (int i = 0; i <= 4; i++)
            {
                float w = i < 4 ? _mood[i] * (1 - _ovW) : _ovW; if (w < 1e-4f) continue;
                var p = i < 4 ? MoodFace(i) : _ovFace; if (p == null) continue;
                upR += p.upR * w; upL += p.upL * w; loR += p.loR * w; loL += p.loL * w; faceJaw += p.jaw * w; eyeOff += p.eyeYaw * w; pitchOff += p.eyePitch * w;
                foreach (var (k, kw) in p.keys) Key(k, kw * w);
            }
            // speech (CastActor): gate .06, open = ((lvl - gate) / .69)^.7, eased 30 up / 12 down, a syllable flutter
            float lvl = Time.frameCount - _voiceFrame > 2 ? 0 : Mathf.Clamp01(_voice);
            if (Time.frameCount - _voiceFrame > 2) _voiceBright = .5f;
            const float gate = .06f;
            float open = lvl <= gate ? 0 : Mathf.Pow(Mathf.InverseLerp(gate, .75f, lvl), .7f);
            _speech = snap ? open : Ease(_speech, open, open > _speech ? 30f : 12f, dt);
            if (_speech < 0.004f && open == 0) _speech = 0;                    // clean silence: no residue
            _speechBright = Ease(_speechBright, _voiceBright, 10f, dt);
            float syll = .72f + .28f * Mathf.Sin(t * 17f + Mathf.Sin(t * 5.3f) * 2f);
            float jaw01 = Mathf.Clamp01(faceJaw / jawMax * (1 - _speech * .45f) + _speech * syll * .52f);
            if (_speech > .02f)
            {
                float wide = Mathf.Clamp01((_speechBright - .5f) * 2), round = Mathf.Clamp01((.5f - _speechBright) * 2);
                Key("mouthStretchLeft", _speech * wide * .5f); Key("mouthStretchRight", _speech * wide * .5f);
                Key("mouthFunnel", _speech * round * .75f); Key("mouthUpperUp", _speech * .25f * syll);
                Key("mouthOpenModel", _speech * .18f * syll);
                _keys["mouthPress"] = _keys["mouthPress"] * (1 - _speech);   // a pressed mouth opens to talk
            }
            _jaw = snap ? jaw01 : Ease(_jaw, jaw01, jaw01 > _jaw ? 28f : 14f, dt);
            JawDeg = jawMax * _jaw;
            Pre(J.Jaw, R(Rt, JawDeg));
            // the eyes: the look plus the expression's side-eye; both meet a little at the attention distance
            float conv = 0;
            if (_attW > 0.05f) { float dist = Mathf.Clamp((_attPoint - EyePoint).magnitude, 0.4f, 20f); conv = Mathf.Atan2(0.09f, dist) * Mathf.Rad2Deg * _attW; }
            float ey = _eyeYaw + eyeOff * (1 - _attW);
            float ep = _eyePitch + pitchOff * (1 - _attW);
            Pre(J.EyeR, R(Up, ey - conv) * R(Rt, ep));
            Pre(J.EyeL, R(Up, ey + conv) * R(Rt, ep));
            // blinks: CastActor's (2.2-5.5 s apart on each player's own seeded clock; 0.15 s down and up)
            if (!snap && Time.time > _blinkAt) { StartBlink(); _blinkAt = Time.time + Rand(2.2f, 5.5f); }
            float blink = 0; const float bh = .075f;
            if (_blinkT >= 0) { _blinkT += dt; blink = Mathf.Clamp01(1 - Mathf.Abs(_blinkT - bh) / bh); if (_blinkT > 2f * bh) _blinkT = -1; }
            Blink = blink;
            // lids follow the gaze a little (looking down lowers the upper lid), then the blink closes them
            float gUp = Mathf.Clamp(_eyePitch, -20, 22) * .5f, gLo = Mathf.Clamp(_eyePitch, -20, 22) * .3f;
            float bUp = set?.BlinkUp ?? 48f, bLo = set?.BlinkLo ?? -12f;
            float lidR = Mathf.Lerp(upR + gUp, bUp, blink), lidL = Mathf.Lerp(upL + gUp, bUp, blink);
            float lowR = Mathf.Lerp(loR + gLo, bLo, blink), lowL = Mathf.Lerp(loL + gLo, bLo, blink);
            Pre(J.LidUpR, R(Rt, lidR)); Pre(J.LidLoR, R(Rt, lowR));
            Pre(J.LidUpL, R(Rt, lidL)); Pre(J.LidLoL, R(Rt, lowL));
            // (2026-12-03) where the lids' edges are now (degrees up from straight ahead; a lid turned by +a moves its edge
            // down by a), for the eye shader's contact shadow (PushLook)
            var eyesM = Rig?.eyes;
            if (eyesM?.R != null && eyesM.L != null)
                LidEdges = new Vector4(eyesM.R.upperEdge - lidR, eyesM.R.lowerEdge - lowR, eyesM.L.upperEdge - lidL, eyesM.L.lowerEdge - lowL);
            // (2026-12-03) the brows: the face's, a lift on loud syllables, a dip with each blink; then never under the lid's edge
            if (_speech > .02f)
            {
                float bl = _speech * syll * .16f;
                Key("browInnerUpLeft", bl); Key("browInnerUpRight", bl); Key("browOuterUpLeft", bl * .6f); Key("browOuterUpRight", bl * .6f);
            }
            Key("browDownLeft", blink * .25f); Key("browDownRight", blink * .25f);
            BrowMargin = 99f;
            var rig = Rig;
            if (rig?.brows != null && rig.eyes != null) { BrowGuard("Right", rig.brows.R, rig.eyes.R, lidR); BrowGuard("Left", rig.brows.L, rig.eyes.L, lidL); }
        }

        void Key(string k, float w) { if (_keys.ContainsKey(k)) _keys[k] = Mathf.Clamp01(_keys[k] + w); }

        void ApplyShapes()
        {
            if (!_body) return;
            foreach (var kv in _keys)
            {
                if (!_shape.TryGetValue(kv.Key, out int i)) continue;
                float w = kv.Value * 100f;
                if (_shapeSet.TryGetValue(i, out float old) && Mathf.Abs(old - w) < 0.05f) continue;
                _shapeSet[i] = w;
                _body.SetBlendShapeWeight(i, w);
            }
        }

        // ---- the badge: a damped pendulum about the clip (the Badge joint's head), in the model's upright frame
        float _swX, _swZ, _vX, _vZ; Vector3 _pivPrev, _pivVel; bool _pivInit;
        const float Len = 0.1f, Damp = 2.6f;

        void SwingBadge(float dt, bool snap)
        {
            var piv = _t[(int)J.BadgeReel].TransformPoint(_badgeLocal);   // the clip on the reel, wherever the hand has the card
            if (!_pivInit || snap || dt <= 0) { _pivPrev = piv; _pivVel = Vector3.zero; _pivInit = true; _swX = _swZ = _vX = _vZ = 0; return; }
            var vel = (piv - _pivPrev) / dt; _pivPrev = piv;
            if (vel.sqrMagnitude > 400) vel = _pivVel;                      // a teleport (respawn, a big correction)
            var acc = (vel - _pivVel) / dt; _pivVel = Vector3.Lerp(_pivVel, vel, 0.6f);
            acc = Vector3.ClampMagnitude(acc, 40f);
            var al = transform.InverseTransformDirection(acc);
            float g = 9.81f + al.y;
            int steps = 4; float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                // + _swX: the card's bottom swings forward; + _swZ: to the character's right
                float ax = -(g / Len) * Mathf.Sin(_swX * Mathf.Deg2Rad) - (al.z / Len) * Mathf.Cos(_swX * Mathf.Deg2Rad) - Damp * _vX * Mathf.Deg2Rad;
                float az = -(g / Len) * Mathf.Sin(_swZ * Mathf.Deg2Rad) - (al.x / Len) * Mathf.Cos(_swZ * Mathf.Deg2Rad) - Damp * _vZ * Mathf.Deg2Rad;
                _vX += ax * Mathf.Rad2Deg * h; _vZ += az * Mathf.Rad2Deg * h;
                _swX += _vX * h; _swZ += _vZ * h;
                if (_swX < -6f) { _swX = -6f; _vX = Mathf.Max(0, _vX) * 0.3f; }     // the belly is behind it
                _swX = Mathf.Clamp(_swX, -6f, 70f); _swZ = Mathf.Clamp(_swZ, -60f, 60f);
            }
        }

        void Compose(Vector3 hipOffset)
        {
            var root = transform.rotation;
            for (int i = 0; i < N; i++)
            {
                int p = _parent[i], f = _frame[i];
                var dp = p >= 0 ? _d[p] : Quaternion.identity;
                var df = f >= 0 ? _d[f] : Quaternion.identity;
                _d[i] = df * _q[i] * Quaternion.Inverse(df) * dp;
                if ((J)i == J.Badge)
                {
                    // the card hangs from its clip in the model's upright frame (gravity), not the hips' (a lean)
                    _d[i] = R(Rt, -_swX) * R(Fw, _swZ) * R(Up, Twist);
                    _t[i].localPosition = _badgeLocal;
                }
                if ((J)i == J.Hips) _t[i].position = transform.TransformPoint(_restPos[i] + hipOffset);
                _t[i].rotation = root * _d[i] * _rest[i];
            }
        }

        // ---- presenting: the card in the left hand, face out, with a cord back to the reel
        LineRenderer _cord;
        void PlaceBadge()
        {
            var badge = _t[(int)J.Badge];
            var reel = _t[(int)J.BadgeReel];
            if (_pres > 0.001f)
            {
                var grip = _t[(int)J.GripL];
                // held by its top edge between thumb and fingers: the clip sits at the grip, the card hangs a little below,
                // its face turned to whoever stands in front (+Z of the model), tipped back a touch so it reads
                var wantRot = transform.rotation * R(Rt, -12f) * _rest[(int)J.Badge];
                var wantPos = grip.position + transform.rotation * new Vector3(0.02f, 0.03f, 0.04f);
                badge.SetPositionAndRotation(Vector3.Lerp(badge.position, wantPos, _pres), Quaternion.Slerp(badge.rotation, wantRot, _pres));
            }
            // the card's centre and normal (its face is the model's +Z at rest, 6 cm below the clip)
            CardNormal = badge.rotation * Quaternion.Inverse(_rest[(int)J.Badge]) * Vector3.forward;
            CardPoint = badge.position + badge.rotation * Quaternion.Inverse(_rest[(int)J.Badge]) * new Vector3(0, -0.075f, 0.004f);
            bool showCord = _pres > 0.05f;
            if (_cord.enabled != showCord) _cord.enabled = showCord;
            if (showCord)
            {
                Vector3 a = reel.position, b = badge.position;
                float sag = 0.05f * (1 - _pres) + 0.02f;
                for (int i = 0; i < 6; i++) { float u = i / 5f; _cord.SetPosition(i, Vector3.Lerp(a, b, u) + Vector3.down * sag * 4f * u * (1 - u)); }
            }
        }

        // ================================================================ outfit
        Outfit _outfit; bool _hasOutfit; GameObject _hatGo;

        /// <summary>Colours (property blocks: the shared materials stay shared) and the hat, swapped in place.</summary>
        public void SetOutfit(Outfit o)
        {
            if (!_ok) return;
            if (_hasOutfit && _outfit.Same(o)) return;
            bool hatChanged = !_hasOutfit || (_outfit.Hat ?? "") != (o.Hat ?? "");
            _outfit = o; _hasOutfit = true;
            if (_body)
            {
                if (_skinSlot >= 0) { _mpb.Clear(); _body.GetPropertyBlock(_mpb, _skinSlot); _mpb.SetColor("_BaseColor", o.Body); _body.SetPropertyBlock(_mpb, _skinSlot); }
                if (_poloSlot >= 0) { _mpb.Clear(); _body.GetPropertyBlock(_mpb, _poloSlot); _mpb.SetColor("_BaseColor", o.Polo); _body.SetPropertyBlock(_mpb, _poloSlot); }
                if (_browSlot >= 0) { _mpb.Clear(); _body.GetPropertyBlock(_mpb, _browSlot); _mpb.SetColor("_BaseColor", BrowTint(o.Body)); _body.SetPropertyBlock(_mpb, _browSlot); }
            }
            if (hatChanged) SetHat(o.Hat);
        }
        public Outfit Outfit => _outfit;

        void SetHat(string id)
        {
            if (_hatGo) Destroy(_hatGo);
            _hatGo = null;
            var def = Wardrobe.Hat(id);                                         // unknown ids are the bare head
            HatId = def.id;
            var socket = _t[(int)J.Hat];
            if (!string.IsNullOrEmpty(def.model) && PropLibrary.Has(def.model))
            {
                _hatGo = PropLibrary.Spawn(def.model, socket);
                if (_hatGo)
                {
                    // the fit is authored in the model's upright frame relative to the socket (not the bone's own axes)
                    var hr = _hatGo.transform;
                    hr.localRotation = Quaternion.Inverse(_rest[(int)J.Hat]) * def.Rot;
                    hr.localPosition = Quaternion.Inverse(_rest[(int)J.Hat]) * def.Pos;
                    hr.localScale = Vector3.one * def.scale;
                    foreach (var r in _hatGo.GetComponentsInChildren<Renderer>())
                    {
                        r.gameObject.layer = gameObject.layer;
                        // (2026-12-03) the founder's look: knit and cotton with relief, the logo with a coat (FounderLook)
                        var ms = r.sharedMaterials;
                        for (int i = 0; i < ms.Length; i++) ms[i] = FounderLook.HatMaterial(ms[i]);
                        r.sharedMaterials = ms;
                    }
                }
            }
            else if (!string.IsNullOrEmpty(def.model)) HatId = "none";             // the catalog names a model this build lacks
            bool hide = _hatGo && def.hideHeadband;
            HeadbandHidden = hide;
            _t[(int)J.Headband].localScale = hide ? Vector3.one * 0.001f : Vector3.one;
        }

        /// <summary>The printed card (BadgePrinter) on the card's face.</summary>
        public void SetCard(Texture tex)
        {
            if (!_body || _cardSlot < 0) return;
            _mpb.Clear(); _body.GetPropertyBlock(_mpb, _cardSlot);
            if (tex) _mpb.SetTexture("_BaseMap", tex);
            _body.SetPropertyBlock(_mpb, _cardSlot);
        }

        public void SetLayer(int layer)
        {
            foreach (var tr in GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = layer;
        }

        /// <summary>A probe line for the logs: where the joints are and how the face is set.</summary>
        public string Describe() =>
            $"founder seed {Seed} hat {HatId} band {(HeadbandHidden ? "hidden" : "on")} expr {Expression} mouth {_speech:0.00} jaw {JawDeg:0.0} blink {Blink:0.00} blinks {Blinks} " +
            $"eyes {_eyeYaw:0.0}/{_eyePitch:0.0} head {_headYaw:0.0}/{_headPitch:0.0} chest {_chestYaw:0.0} att '{Attention}' present {_pres:0.00} swing {_swX:0.0}/{_swZ:0.0} double {DoubleDriven}";
    }
}
