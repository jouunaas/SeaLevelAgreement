using SLA.Net;
using SLA.Sim;
using SLA.World;
using UnityEngine;

namespace SLA.Game
{
    /// <summary>
    /// The local player (Docs/TECHNICAL_DESIGN.md "Players and presence"): first-person CharacterController with walk,
    /// run, jump, ladders, the life-vest swim, the HOLD R recovery winch, and one interaction ray with prompts. Players
    /// own their avatar; everything else they do is an MAct the host validates. Test bots drive it through <see cref="In"/>.
    /// </summary>
    [DefaultExecutionOrder(10)]
    public sealed class Player : MonoBehaviour
    {
        public struct Pad
        {
            public Vector2 Move, Look;
            public bool Run, Jump, Use, UseDown, Alt, AltDown, Drop, Throw, Ping, Winch, Leave, PlaceClick;
            public bool Dive;
            public byte HotbarKey;
            public byte KitKey;
            public float Hoist;
            public bool Badge;        // held: present the badge (B)
            public int Emote;         // 1-4 pressed this frame (keys 1-4), 0 none
        }

        public const float Eye = 1.62f, Walk = 3.2f, RunSpeed = 5.4f, JumpSpeed = 5.15f, Gravity = 18f, Swim = 1.65f, Climb = 2.2f;
        public const float VestEye = 0.35f;   // the life vest holds the eye this far above the mean surface

        public Pad In;
        public bool Scripted;                 // a test bot fills In; the devices are not read
        public Camera Cam;
        public float Yaw, Pitch;
        public PFlags Flags;
        /// <summary>The selected expression (SLA.Game.Expr), replicated in the wire; kept until changed.</summary>
        public byte Emote;
        /// <summary>Holding the badge out this frame (B held, hands free, on my feet). Carrying, swimming, climbing, the
        /// crane or the winch interrupt it; so does opening a menu.</summary>
        public bool Presenting;
        double _nextScan; float _scanHeld;
        public Vector3 Velocity => _vel;
        public string Prompt, PromptKey, PromptKey2, Hint;
        public float PromptFill = -1;
        public Interactable Target;
        public Vector3 AimPoint;
        public float WinchHeld;               // 0..1 progress of the HOLD R recovery
        public bool Winching => _winchT >= 0;
        public RaidTool SelectedTool { get; private set; }
        public bool RaidRecovery;

        CharacterController _cc;
        bool _raftContact;
        public bool SupportedByRaft => !Winching && !_wasRiding && (_onLadder && _ladder.ToFloat || _cc.isGrounded && _raftContact);
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.normal.y > .55f && hit.transform.IsChildOf(G.H.Float)) _raftContact = true;
        }
        Vector3 _vel;
        Ladder _ladder; bool _onLadder;
        bool _aligningLadder, _steppingOff, _swimming;
        float _ladderMountY, _ladderReattachAt;
        int _placing = -1;
        short _placementTurns;
        float _winchT = -1; Vector3 _winchFrom, _winchTo;
        double _nextHold, _nextOwn, _pingUntil;
        bool _wasRiding;
        float _skiMount, _lastSkiYaw;
        Vector3 _skiMountFrom;
        double _nextSkiInput;
        Vector2 _sentSkiInput;
        bool _sentDrift;
        static readonly RaycastHit[] Hits = new RaycastHit[24];
        static readonly Collider[] Overlap = new Collider[8];

        SlaGame G => SlaGame.I;

        public static Player Spawn(Vector3 feet, float yaw)
        {
            var go = new GameObject("Player");
            go.layer = 2;
            var p = go.AddComponent<Player>();
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.3f; cc.center = new Vector3(0, 0.9f, 0); cc.stepOffset = 0.4f; cc.slopeLimit = 50f; cc.skinWidth = 0.04f;
            p._cc = cc;
            var cam = new GameObject("Eye").AddComponent<Camera>();
            cam.gameObject.AddComponent<Water.WaterLens>();
            cam.transform.SetParent(go.transform, false);
            cam.transform.localPosition = new Vector3(0, Eye, 0);
            cam.tag = "MainCamera";
            cam.fieldOfView = 74f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 3000f;
            Look.I.ConfigureCamera(cam);
            go.AddComponent<AudioListener>();
            p.Cam = cam;
            p.Teleport(feet, yaw);
            return p;
        }

        /// <summary>Approach the rungs without changing the player's view.</summary>
        public void Mount(Ladder l)
        {
            if (Time.time < _ladderReattachAt) return;
            _ladderMountY = Mathf.Clamp(transform.position.y, l.Bottom, Mathf.Max(l.Bottom, l.ToFloat ? G.W.FloatY - .15f : l.Top - .5f));
            _vel = Vector3.zero;
            _ladder = l; _onLadder = true;
            _aligningLadder = true;
            _steppingOff = _swimming = false;
        }

        public bool OnLadder => _onLadder;
        bool _craneMoving;

        public void Teleport(Vector3 feet, float yaw)
        {
            Cam.GetComponent<Water.WaterLens>().Clear();
            _cc.enabled = false; transform.position = feet; _cc.enabled = true;
            Yaw = yaw; Pitch = 8f; _vel = Vector3.zero; _onLadder = false; _winchT = -1;
            _ladder = null;
            _aligningLadder = _steppingOff = _swimming = false;
        }

        public PlayerWire Wire => new PlayerWire { Id = G ? G.Me : (sbyte)0, Pos = transform.position, Yaw = Yaw, Pitch = Pitch, Flags = Flags, Aim = AimPoint, Emote = Emote };
        public Vector3 EyePos => Cam.transform.position;

        void Update()
        {
            if (G == null || !G.Playing) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (!Scripted) ReadDevices();
            if (G.BarrelOpen && In.HotbarKey > 0) G.Act(new MAct { Verb = Verb.HardwareSelect, A = In.HotbarKey });
            _raftContact = false;
            bool crane = G.W.CraneOperator == G.Me && G.Me >= 0;
            bool locked = G.UiOpen || G.FinaleCamera;
            if (!locked)
            {
                Yaw = Mathf.Repeat(Yaw + In.Look.x, 360f);
                Pitch = Mathf.Clamp(Pitch - In.Look.y, -85f, 85f);
            }
            bool riding = JetSki.Riding(G.W, G.Me);
            if (RaidRecovery && !riding)
            {
                RaidRecovery = false;
                _wasRiding = false;
                Cam.transform.localPosition = Vector3.up * Eye;
                Teleport(G.SpawnPoint(), Yaw);
            }
            if (riding) RideJetSki(locked ? default : In, dt);
            else if (_wasRiding) HopOffJetSki();
            Cam.transform.localRotation = Quaternion.Euler(Pitch, 0, 0);
            transform.rotation = Quaternion.Euler(0, Yaw, 0);

            if (riding) Flags = PFlags.None;
            else if (Winching) StepWinch(dt);
            else if (crane) { Flags = PFlags.Crane | PFlags.Grounded; Gravityonly(dt); CraneControls(); }
            else Move(locked ? default : In, dt);
            if (!locked && !crane && !Winching && !riding) RecoverWithWinch(dt);

            if (In.Emote >= 1 && In.Emote <= 4) Emote = (byte)(In.Emote - 1);
            // carrying anything (an item or data-center hardware), climbing, swimming, the crane and the winch put the badge away.
            // Flagged BEFORE Interact: an act sent from there makes the host read this avatar's state at once (SlaGame.OnAct),
            // and a scan from a host or solo player must already show the badge out.
            Presenting = In.Badge && !locked && !crane && !Winching && !riding && SelectedTool == RaidTool.None &&
                         G.HeldBy(G.Me) < 0 && (G.W.Hardware == null || DataCenter.Held(G.W, G.Me) < 0)
                         && (Flags & (PFlags.Swimming | PFlags.Climbing)) == 0;
            if (Presenting) Flags |= PFlags.Badge;

            if (!locked && !crane && !Winching && !riding) Interact();
            else
            {
                G.DataViews.HidePreview();
                Target = null; Prompt = PromptKey = PromptKey2 = null; PromptFill = -1;
                Hint = riding ? $"{G.W.JetSki.Velocity.magnitude * 3.6f:0} KM/H   W GO   S BRAKE / REVERSE   A/D STEER   SHIFT DRIFT   E / SPACE HOP OFF" :
                    crane ? "A/D SLEW   W/S BOOM   R/F HOOK   E HOOK ON/OFF   Q LEAVE" : null;
            }
            if (!Presenting || Target == null || Target.Kind != Interactable.K.Terminal) _scanHeld = 0;
            if (Scripted)
            {
                In.UseDown = In.AltDown = In.Drop = In.Throw = In.Ping = In.Jump = In.Leave = In.PlaceClick = false;
                In.HotbarKey = 0;
                In.KitKey = 0;
                In.Emote = 0;
            }
            if (Time.unscaledTimeAsDouble < _pingUntil) Flags |= PFlags.Pointing;
            if (transform.position.y < -40f) Teleport(G.SpawnPoint(), 0);
            if (Time.unscaledTimeAsDouble >= _nextOwn) { _nextOwn = Time.unscaledTimeAsDouble + 1.0 / 30; Session.SendOwn(Wire); }
        }

        void ReadDevices()
        {
            var p = new Pad();
            bool ui = G.UiOpen;
            if (!ui)
            {
                p.Move = new Vector2((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0), (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
                if (Cursor.lockState == CursorLockMode.Locked)
                    p.Look = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 2.0f * Settings.Sensitivity;
                p.Run = Input.GetKey(KeyCode.LeftShift);
                p.Dive = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                p.Jump = Input.GetKeyDown(KeyCode.Space);
                p.Use = Input.GetKey(KeyCode.E); p.UseDown = Input.GetKeyDown(KeyCode.E);
                p.Alt = Input.GetKey(KeyCode.Q); p.AltDown = Input.GetKeyDown(KeyCode.Q);
                p.PlaceClick = Input.GetMouseButtonDown(0);
                p.Drop = Input.GetKeyDown(KeyCode.G) || p.PlaceClick;
                bool expressionKey = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
                for (int i = 1; i <= DataCenter.HotbarSize; i++)
                {
                    if (!Input.GetKeyDown(KeyCode.Alpha0 + i)) continue;
                    if (!expressionKey) p.HotbarKey = (byte)i;
                    else if (i <= 4) p.Emote = i;
                }
                p.Throw = Input.GetMouseButtonDown(1);
                for (int i = 1; i <= 4; i++)
                    if (Input.GetKeyDown(KeyCode.Alpha5 + i)) p.KitKey = (byte)i;
                p.Ping = Input.GetKeyDown(KeyCode.F) || Input.GetMouseButtonDown(2);
                p.Winch = Input.GetKey(KeyCode.R);
                p.Hoist = (Input.GetKey(KeyCode.R) ? 1 : 0) - (Input.GetKey(KeyCode.F) ? 1 : 0);
                p.Leave = Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.Escape);
                p.Badge = Input.GetKey(KeyCode.B);
            }
            else if (G.BarrelOpen)
                for (int i = 1; i <= DataCenter.HotbarSize; i++)
                    if (Input.GetKeyDown(KeyCode.Alpha0 + i)) p.HotbarKey = (byte)i;
            In = p;
        }

        // ================================================================ movement

        void RideJetSki(Pad input, float dt)
        {
            var ski = G.W.JetSki;
            var hull = G.JetSkiPose;
            if (!_wasRiding)
            {
                if (_onLadder) LeaveLadder();
                _swimming = false;
                WinchHeld = 0;
                _skiMount = 0;
                _skiMountFrom = transform.position;
                _cc.enabled = false;
                _vel = Vector3.zero;
                _nextSkiInput = 0;
                _pingUntil = 0;
            }
            else Yaw += Mathf.DeltaAngle(_lastSkiYaw, ski.Yaw);

            _skiMount = Mathf.MoveTowards(_skiMount, 1, dt / .22f);
            if (!_wasRiding || _skiMount < 1f)
                Yaw = Mathf.LerpAngle(Yaw, ski.Yaw, 1f - Mathf.Exp(-dt * 13f));
            _wasRiding = true;
            _lastSkiYaw = ski.Yaw;
            transform.position = Vector3.Lerp(_skiMountFrom, JetSkiView.RiderFeet(hull), Mathf.SmoothStep(0, 1, _skiMount));
            Cam.transform.localPosition = Vector3.up * (Eye - _skiMount * .30f);

            if (input.UseDown || input.Jump)
            {
                G.Act(new MAct { Verb = Verb.JetSkiLeave });
                return;
            }

            double now = Time.unscaledTimeAsDouble;
            bool changed = input.Move != _sentSkiInput || input.Run != _sentDrift;
            if (!changed && (input.Move == Vector2.zero || now < _nextSkiInput)) return;
            _sentSkiInput = input.Move;
            _sentDrift = input.Run;
            _nextSkiInput = now + .05;
            G.Act(new MAct { Verb = Verb.JetSkiDrive, A = (short)(input.Run ? 1 : 0), V = new Vector3(input.Move.x, 0, input.Move.y) });
        }

        void HopOffJetSki()
        {
            _wasRiding = false;
            var ski = G.W.JetSki;
            var normal = JetSki.Right(ski.Yaw);
            if (Vector2.Dot(ski.Position, normal) < 0) normal = -normal;
            var side = new Vector3(normal.x, 0, normal.y);
            transform.position = JetSkiView.RiderFeet(G.JetSkiPose) + side * .99f;
            Cam.transform.localPosition = Vector3.up * Eye;
            _cc.enabled = true;
            _vel = side * 3.2f + Vector3.up * (JumpSpeed * .78f) +
                new Vector3(ski.Velocity.x, 0, ski.Velocity.y) * .14f;
        }

        Ladder FindLadder()
        {
            var p = transform.position;
            int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * 0.3f, p + Vector3.up * 1.5f, 0.35f, Overlap, 1 << 2, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++) { var l = Overlap[i].GetComponent<Ladder>(); if (l) return l; }
            return null;
        }

        void Gravityonly(float dt)
        {
            _vel.x = _vel.z = 0;
            _vel.y = _cc.isGrounded ? -2f : _vel.y - Gravity * dt;
            _cc.Move(_vel * dt);
        }

        void Move(Pad i, float dt)
        {
            float sea = G.W.Sea;
            var p = transform.position;
            var yawQ = Quaternion.Euler(0, Yaw, 0);
            var wish = yawQ * new Vector3(i.Move.x, 0, i.Move.y);
            if (wish.sqrMagnitude > 1) wish.Normalize();
            Flags = PFlags.None;
            if (!_onLadder && Time.time >= _ladderReattachAt && i.Move.y > .1f)
            {
                var nearby = FindLadder();
                if (nearby != null && Vector3.Dot(wish, nearby.Facing) > .3f && p.y < G.W.FloatY - .3f) Mount(nearby);
            }

            if (_onLadder)
            {
                MoveOnLadder(i, dt);
                return;
            }

            float surface = Look.I && Look.I.Ocean ? Look.I.Ocean.HeightAt(p.x, p.z) : sea;
            _swimming = p.y < sea - .82f || (_swimming && !_cc.isGrounded && p.y < sea - .48f);
            if (_swimming)
            {
                Flags |= PFlags.Swimming;
                float swimFeet = surface + (i.Dive ? -G.T.diveEyeDepth : VestEye) - Eye;
                float vy = Mathf.Clamp((swimFeet - p.y) * 8f, -2.2f, 4f);
                var h = wish * Swim * (i.Run ? 1.35f : 1f);
                _vel = new Vector3(Mathf.Lerp(_vel.x, h.x, dt * 4f), vy, Mathf.Lerp(_vel.z, h.z, dt * 4f));
                _cc.Move(_vel * dt);
                return;
            }

            bool wading = p.y < sea - 0.3f;
            float speed = (i.Run ? RunSpeed : Walk) * (wading ? 0.55f : 1f);
            if (i.Run && !wading) Flags |= PFlags.Running;
            bool grounded = _cc.isGrounded;
            if (grounded) Flags |= PFlags.Grounded;
            var hv = wish * speed;
            float accel = grounded ? 14f : 3f;
            _vel.x = Mathf.MoveTowards(_vel.x, hv.x, accel * speed * dt);
            _vel.z = Mathf.MoveTowards(_vel.z, hv.z, accel * speed * dt);
            if (grounded && _vel.y < 0) _vel.y = -2f;
            if (grounded && i.Jump && !wading) _vel.y = JumpSpeed;
            _vel.y -= Gravity * dt;
            if (wading) _vel.y = Mathf.Max(_vel.y, -3f);
            _cc.Move(_vel * dt);

        }

        void MoveOnLadder(Pad input, float dt)
        {
            if (input.Jump)
            {
                _vel = -_ladder.Facing * 3.2f + Vector3.up * (JumpSpeed * .75f);
                LeaveLadder();
                _cc.Move(_vel * dt);
                return;
            }
            Flags |= PFlags.Climbing;
            var feet = transform.position;
            var line = _ladder.transform.position;
            if (_aligningLadder)
            {
                var target = new Vector3(line.x, feet.y, line.z);
                if ((target - feet).sqrMagnitude < .0064f) target.y = _ladderMountY;
                _cc.Move(Vector3.MoveTowards(feet, target, 4f * dt) - feet);
                if ((transform.position - new Vector3(line.x, _ladderMountY, line.z)).sqrMagnitude < .0064f)
                    _aligningLadder = false;
                return;
            }

            float climb = input.Move.y * Climb;
            var deckExit = G.H.Float.TransformPoint(new Vector3(_ladder.Exit.x, .07f, _ladder.Exit.y));
            float lip = _ladder.ToFloat ? deckExit.y : _ladder.Top;
            if (_steppingOff || (climb > 0 && feet.y >= lip - .06f))
            {
                _steppingOff = true;
                var exit = _ladder.ToFloat ? deckExit : new Vector3(_ladder.Exit.x, lip, _ladder.Exit.y);
                _cc.Move(Vector3.MoveTowards(feet, exit, Walk * dt) - feet);
                var delta = exit - transform.position;
                if (delta.x * delta.x + delta.z * delta.z < .0144f) LeaveLadder();
                return;
            }
            if (climb < 0 && (_cc.isGrounded || feet.y <= _ladder.Bottom)) { LeaveLadder(); return; }
            var centering = Vector3.ClampMagnitude(new Vector3(line.x - feet.x, 0, line.z - feet.z) * 8f, 3f);
            float rise = Mathf.Clamp(climb * dt, Mathf.Min(0, _ladder.Bottom - feet.y), Mathf.Max(0, lip - feet.y));
            _cc.Move(centering * dt + Vector3.up * rise);
        }

        void LeaveLadder()
        {
            _onLadder = _aligningLadder = _steppingOff = false;
            _ladder = null;
            _ladderReattachAt = Time.time + .6f;
            Flags &= ~PFlags.Climbing;
        }

        void RecoverWithWinch(float dt)
        {
            WinchHeld = In.Winch ? WinchHeld + dt / 3f : 0f;
            if (WinchHeld >= 1f) StartWinch();
        }

        void StartWinch()
        {
            WinchHeld = 0;
            LeaveLadder();
            G.DropHeld(transform.position);
            _winchFrom = transform.position;
            var post = G.H.Winch.position;
            _winchTo = new Vector3(post.x + 1.0f, G.W.FloatY + 0.05f, post.z + 0.5f);   // onto the clear deck at the gangway foot
            _winchT = 0;
            _cc.enabled = false;
            G.Toast("RECOVERY WINCH: HOLD ON");
        }

        void StepWinch(float dt)
        {
            Flags = PFlags.Winching;
            _winchT += dt / 2.5f;
            float t = Mathf.SmoothStep(0, 1, Mathf.Clamp01(_winchT));
            var to = new Vector3(_winchTo.x, G.W.FloatY + 0.05f, _winchTo.z);
            var pos = Vector3.Lerp(_winchFrom, to, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * (2.0f + Vector3.Distance(_winchFrom, to) * 0.15f);
            transform.position = pos;
            if (_winchT >= 1f) { _winchT = -1; _cc.enabled = true; _vel = Vector3.zero; }
        }

        // ================================================================ crane

        void CraneControls()
        {
            if (In.Leave) { G.Act(new MAct { Verb = Verb.CraneLeave }); return; }
            if (In.UseDown) G.Act(new MAct { Verb = Verb.CraneLatch });
            var axes = new Vector3(In.Move.x, In.Move.y, In.Hoist);
            bool moving = axes.sqrMagnitude > 0.0001f;
            if (moving && Time.unscaledTimeAsDouble >= _nextHold)
            {
                _nextHold = Time.unscaledTimeAsDouble + 0.1;
                G.Act(new MAct { Verb = Verb.CraneInput, V = axes });
            }
            else if (!moving && _craneMoving) G.Act(new MAct { Verb = Verb.CraneInput, V = Vector3.zero });   // let go: stop now, not 0.3 s later
            _craneMoving = moving;
        }

        // ================================================================ interaction

        float Reach(Interactable.K k) => k == Interactable.K.Item ? 3.0f : k == Interactable.K.CraneControls || k == Interactable.K.BracketHigh || k == Interactable.K.BracketLow ? 3.1f : 2.6f;

        void Interact()
        {
            Target = null; Prompt = null; PromptKey = null; PromptKey2 = null; PromptFill = -1; Hint = null;
            if (In.HotbarKey > 0)
            {
                SelectedTool = RaidTool.None;
                G.Act(new MAct { Verb = Verb.HardwareSelect, A = In.HotbarKey });
            }
            int held = G.HeldBy(G.Me);
            int hardware = DataCenter.Held(G.W, G.Me);
            bool salvageSelected = SalvageInventory.Stack(G.W, G.Me).Kind != 0;
            if (!Raid.Owned(G.W, SelectedTool) || held >= 0 || hardware >= 0 || salvageSelected) SelectedTool = RaidTool.None;
            if (In.KitKey > 0 && Raid.Owned(G.W, (RaidTool)In.KitKey))
            {
                if (held >= 0 || hardware >= 0 || salvageSelected) G.Toast("FREE YOUR HANDS FIRST");
                else SelectedTool = SelectedTool == (RaidTool)In.KitKey ? RaidTool.None : (RaidTool)In.KitKey;
            }
            if (In.PlaceClick && SelectedTool is RaidTool.Flare or RaidTool.Bandage or RaidTool.Rifle)
            {
                Session.SendOwn(Wire);
                G.Act(new MAct { Verb = Verb.RaidUseTool, A = (short)SelectedTool });
            }
            var ray = new Ray(Cam.transform.position, Cam.transform.forward);
            int n = Physics.RaycastNonAlloc(ray, Hits, 14f, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(Hits, 0, n, HitCmp);
            AimPoint = ray.GetPoint(14f);
            for (int k = 0; k < n; k++)
            {
                var h = Hits[k];
                if (h.collider == _cc) continue;
                var it = h.collider.GetComponentInParent<Interactable>();
                if (it == null && !h.collider.isTrigger)
                {
                    var root = h.collider.GetComponentInParent<InteractRoot>();
                    if (root) it = root.It;
                }
                if (it == null)
                {
                    if (h.collider.isTrigger) continue;
                    AimPoint = h.point;
                    break;
                }
                if (!it.isActiveAndEnabled)
                {
                    if (h.collider.isTrigger) continue;
                    AimPoint = h.point;
                    break;
                }
                if (it.Kind == Interactable.K.Item && (it.Index == held ||
                    G.W.Items[it.Index].State is ItemState.Gone or ItemState.Stowed)) continue;
                if (h.distance > Reach(it.Kind)) continue;
                Target = it; AimPoint = h.point;
                break;
            }
            var W = G.W;
            hardware = DataCenter.Held(W, G.Me);
            bool useTarget = Target && (CanPickUp(Target, hardware, W) || Target.Kind is Interactable.K.Drift or Interactable.K.Ladder or Interactable.K.JetSki or Interactable.K.SalvageBarrel);
            if (hardware >= 0 && !_onLadder && !useTarget) PlaceHardware((HardwareKind)hardware, ray);
            else
            {
                if (hardware < 0) _placing = -1;
                G.DataViews.HidePreview();
                if (Target != null) Describe(Target, held, W);
            }

            // what my hands can do anywhere
            if (held >= 0)
            {
                Hint = "G DROP   RMB THROW";
                if (In.Drop) G.Act(new MAct { Verb = Verb.Drop, V = G.HeldPose(held), W = _vel });
                else if (In.Throw) G.Act(new MAct { Verb = Verb.Throw, V = G.HeldPose(held), W = _vel + Cam.transform.forward * 6.5f + Vector3.up * 1.5f });
            }
            if (_onLadder) Hint = "W / S CLIMB   SPACE LET GO";
            else if ((Flags & PFlags.Swimming) != 0 && Hint == null)
                Hint = In.Dive ? "RELEASE CTRL TO SURFACE" : "HOLD CTRL TO DIP UNDER";
            else if (Hint == null)
                Hint = SelectedTool switch
                {
                    RaidTool.Flare => $"LMB FIRE FLARE   {W.Raid.FlareRounds} LEFT",
                    RaidTool.Rifle => $"LMB FIRE   {W.Raid.RifleRounds} ROUNDS",
                    RaidTool.Bandage => $"LMB BANDAGE SELF   {W.Raid.Bandages} LEFT",
                    _ => null,
                };
            if (In.Ping) { _pingUntil = Time.unscaledTimeAsDouble + 1.2; G.Act(new MAct { Verb = Verb.Ping, V = AimPoint }); }
        }

        static bool CanPickUp(Interactable target, int hardware, in WorldWire w)
        {
            if (target.Kind == Interactable.K.Item)
                return target.Index == Slot.Crate && w.Items[Slot.Crate].State is ItemState.Free or ItemState.Resting;
            if (target.Kind != Interactable.K.Hardware) return false;
            var kind = (HardwareKind)target.Index;
            if (hardware >= 0 && kind == DataCenter.Support((HardwareKind)hardware) && DataCenter.Placed(w, kind)) return false;
            return DataCenter.CanPickUp(w, kind);
        }

        void PlaceHardware(HardwareKind kind, Ray ray)
        {
            if (_placing != (int)kind)
            {
                _placing = (int)kind;
                _placementTurns = G.W.Hardware[_placing].Turns;
            }
            if (In.AltDown) _placementTurns = (short)((_placementTurns + 1) % 4);
            var support = DataCenter.Support(kind);
            bool mounted = support != HardwareKind.Count;
            bool hit = Physics.Raycast(ray, out var surface, DataCenter.PlacementReach, ~(1 << 2), QueryTriggerInteraction.Ignore);
            var at = hit ? surface.point : ray.GetPoint(2.6f);
            at = G.H.Float.InverseTransformPoint(at) + Vector3.up * G.W.FloatY;
            short turns = _placementTurns;
            string problem;
            if (mounted)
            {
                bool aimed = Target && Target.Kind == Interactable.K.Hardware && Target.Index == (int)support;
                bool ready = DataCenter.Placed(G.W, support);
                problem = aimed && ready ? null : "AIM AT THE INSTALLED " + DataCenter.Name(support);
                if (aimed && ready)
                {
                    turns = G.W.Hardware[(int)support].Turns;
                    at = DataCenter.Position(G.L, G.W, support) + DataCenter.Rotation(turns) * DataCenter.MountOffset(kind, G.W);
                }
            }
            else
            {
                problem = hit && G.H.IsDeck(surface.collider) && Vector3.Dot(surface.normal, G.H.Float.up) > .99f
                    ? DataCenter.DeckRule(G.L, kind, new Vector2(at.x, at.z), turns, G.W)
                    : "AIM AT THE RAFT DECK";
                if (problem == null && (G.DataViews.PlacementBlocked(kind, at, turns) || HarbourSim.InFootprint(kind, at, turns, Wire)))
                    problem = "THERE'S SOMETHING IN THE WAY";
                if (problem == null)
                    foreach (var other in G.W.Players)
                        if (other.Id != G.Me && HarbourSim.InFootprint(kind, at, turns, other))
                        { problem = "THERE'S SOMETHING IN THE WAY"; break; }
            }
            if ((Flags & (PFlags.Swimming | PFlags.Climbing | PFlags.Winching)) != 0) problem = "GET ONTO THE DECK TO BUILD";
            if (kind == HardwareKind.ExtraServer && !DataCenter.Placed(G.W, HardwareKind.Server)) problem = "FIT THE FIRST SERVER MODULE FIRST";
            bool valid = problem == null;
            G.DataViews.Preview(kind, at, turns, valid);
            Prompt = valid ? (mounted ? "ASSEMBLE " : "PLACE ") + DataCenter.Name(kind) : problem;
            PromptKey = valid ? "E / LMB" : null;
            Hint = mounted ? null : "Q ROTATE 90°";
            if (valid && (In.UseDown || In.PlaceClick || (Scripted && In.Drop)))
            {
                Session.SendOwn(Wire);
                G.Act(new MAct { Verb = Verb.HardwarePlace, A = (short)kind, B = turns, V = at });
            }
        }

        static readonly System.Collections.Generic.IComparer<RaycastHit> HitCmp = Comparer.I;
        sealed class Comparer : System.Collections.Generic.IComparer<RaycastHit>
        {
            public static readonly Comparer I = new();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }

        void Hold(MAct a)
        {
            if (Time.unscaledTimeAsDouble < _nextHold) return;
            _nextHold = Time.unscaledTimeAsDouble + 0.1;
            G.Act(a);
        }

        void Describe(Interactable t, int held, WorldWire W)
        {
            switch (t.Kind)
            {
                case Interactable.K.Item:
                {
                    var it = W.Items[t.Index];
                    string name = ItemName(t.Index);
                    if (t.Index == Slot.Heavy)
                    {
                        Prompt = (W.Flags & (int)HarbourFlags.HeavyCoupled) != 0 ? "HEAVY PUMP: COUPLED AND PUMPING" : "TOO HEAVY TO CARRY: LIFT IT WITH THE WORKBOAT'S CRANE";
                        break;
                    }
                    if (it.State == ItemState.Held) { Prompt = G.NameOf(it.Holder) + " HAS THE " + name; break; }
                    if (held >= 0) { Prompt = "HANDS FULL"; break; }
                    PromptKey = "E";
                    Prompt = (it.State == ItemState.Latched ? "UNLATCH " : t.Index == Slot.Crate ? "CARRY " : "PICK UP ") + name;
                    if (In.UseDown) G.Act(new MAct { Verb = Verb.Grab, A = (short)t.Index });
                    break;
                }
                case Interactable.K.Primer:
                {
                    var fl = W.Items[Slot.Float];
                    if (fl.State == ItemState.Floating) { Prompt = "STARTER PUMP: THE FLOATING INTAKE PRIMES ITSELF NOW"; break; }
                    if (W.Primed) { Prompt = W.Air == 1 ? "STARTER PUMP: PRIMED, BUT SUCKING AIR" : $"STARTER PUMP: PRIMED   FLOW {W.Flow * 100:0}%"; break; }
                    PromptKey = "HOLD E"; Prompt = "PRIME THE PUMP"; PromptFill = W.PrimeHold;
                    if (In.Use) Hold(new MAct { Verb = Verb.Hold, A = SLA.Sim.Target.Primer });
                    break;
                }
                case Interactable.K.Reel:
                {
                    var r = W.Reels[t.Index];
                    if (!r.Installed) break;
                    PromptKey = "HOLD E"; PromptKey2 = "HOLD Q";
                    Prompt = $"PAY OUT  /  REEL IN      HOSE {r.Payout:0.0} OF {G.T.hoseMaxPayout:0} M";
                    if (In.Use) Hold(new MAct { Verb = Verb.Hold, A = (short)(SLA.Sim.Target.Reel0 + t.Index), B = 1 });
                    else if (In.Alt) Hold(new MAct { Verb = Verb.Hold, A = (short)(SLA.Sim.Target.Reel0 + t.Index), B = -1 });
                    break;
                }
                case Interactable.K.Terminal:
                    if (Presenting)
                    {
                        // the badge held up to the terminal's reader: a scan (the host checks it; repeats are harmless)
                        bool mine = W.Operator == G.Me && W.Contract >= 0;
                        PromptKey = "B"; Prompt = W.Contract < 0 ? "SCAN: NO ORDER TO CLOCK IN ON" : mine ? "CLOCKED IN: YOU RUN THIS ORDER" : "SCANNING BADGE: CLOCK IN AS OPERATOR";
                        // held to the reader for a moment first: the host sees the badge out in my avatar before the scan
                        _scanHeld += Time.deltaTime;
                        if (_scanHeld > 0.35f && Time.unscaledTimeAsDouble >= _nextScan) { _nextScan = Time.unscaledTimeAsDouble + 1.0; G.Act(new MAct { Verb = Verb.Badge }); }
                        break;
                    }
                    PromptKey = "E"; Prompt = W.Startup.Enabled ? "TERMINAL: SHOP, CREW, PERFORMANCE" :
                        "TERMINAL: CONTRACTS, SHOP, PERFORMANCE" + (W.Contract >= 0 && W.Operator < 0 ? "   (HOLD B: SCAN YOUR BADGE)" : "");
                    if (In.UseDown) G.OpenTerminal();
                    break;
                case Interactable.K.BracketHigh:
                case Interactable.K.BracketLow:
                {
                    int mount = t.Kind == Interactable.K.BracketHigh ? 0 : 1;
                    var head = W.Items[Slot.Head];
                    string which = mount == 0 ? "HIGH BRACKET" : "LOW BRACKET";
                    if (held == Slot.Head)
                    {
                        PromptKey = "E"; Prompt = "LATCH THE INTAKE ON THE " + which;
                        if (In.UseDown) G.Act(new MAct { Verb = Verb.Latch, A = mount == 0 ? SLA.Sim.Target.BracketHigh : SLA.Sim.Target.BracketLow });
                    }
                    else if (head.State == ItemState.Latched && head.Mount == mount && held < 0)
                    {
                        PromptKey = "E"; Prompt = "UNLATCH THE INTAKE HEAD";
                        if (In.UseDown) G.Act(new MAct { Verb = Verb.Grab, A = Slot.Head });
                    }
                    else Prompt = which + (held >= 0 ? ": ONLY THE INTAKE HEAD FITS" : ": BRING THE INTAKE HEAD");
                    break;
                }
                case Interactable.K.Ladder:
                {
                    var l = t.transform.parent ? t.transform.parent.GetComponentInChildren<Ladder>() : null;
                    if (l == null || _onLadder) break;
                    PromptKey = "E"; Prompt = transform.position.y >= W.FloatY - .1f ? "CLIMB DOWN THE DOCK LADDER" : "CLIMB THE DOCK LADDER";
                    if (In.UseDown) Mount(l);
                    break;
                }
                case Interactable.K.Drift:
                {
                    var item = W.Startup.Drift[t.Index];
                    if (item.Kind == DriftKind.None) break;
                    PromptKey = "E"; Prompt = "SALVAGE " + (item.Kind == DriftKind.Gpu ?
                        SalvageInventory.Name(SalvageInventory.Gpu(Mathf.Max(1, item.GpuTier))) : Startup.DriftName(item.Kind));
                    if (In.UseDown)
                    {
                        Session.SendOwn(Wire);
                        G.Act(new MAct { Verb = Verb.CollectDrift, A = (short)t.Index, B = item.Id });
                    }
                    break;
                }
                case Interactable.K.JetSki:
                    if (W.JetSki.State != JetSkiState.Afloat) break;
                    if (W.JetSki.Rider >= 0) { Prompt = "JET SKI IN USE"; break; }
                    if (W.JetSki.Velocity.sqrMagnitude > 9f) { Prompt = "WAIT FOR THE JET SKI TO SLOW"; break; }
                    if (held >= 0 || DataCenter.Held(W, G.Me) >= 0) { Prompt = "FREE YOUR HANDS TO BOARD"; break; }
                    if (Vector3.Distance(EyePos, JetSki.BoardingPoint(W)) > JetSki.BoardingReach) { Prompt = "GET CLOSER TO THE SEAT"; break; }
                    PromptKey = "E"; Prompt = "BOARD JET SKI";
                    if (In.UseDown)
                    {
                        Session.SendOwn(Wire);
                        G.Act(new MAct { Verb = Verb.JetSkiBoard });
                    }
                    break;
                case Interactable.K.RaidLoot:
                    PromptKey = "E"; Prompt = "SALVAGE RAIDER RIFLE";
                    if (In.UseDown)
                    {
                        Session.SendOwn(Wire);
                        G.Act(new MAct { Verb = Verb.RaidLoot, A = (short)t.Index });
                    }
                    break;
                case Interactable.K.RaidHull:
                    DescribeRaidRepair(RaidRepair.Hull);
                    break;
                case Interactable.K.SalvageBarrel:
                    PromptKey = "E";
                    Prompt = "OPEN SALVAGE BARREL";
                    if (In.UseDown) G.BarrelOpen = true;
                    break;
                case Interactable.K.Expansion:
                    PromptKey = "E";
                    Prompt = $"BUILD DECK   PLANKS {SalvageInventory.Available(W, G.Me, SalvageInventory.Planks)}/{G.T.planksPerDeck}   TAPE {SalvageInventory.Available(W, G.Me, SalvageInventory.Tape)}/{G.T.tapePerDeck}";
                    if (In.UseDown)
                    {
                        Session.SendOwn(Wire);
                        G.Act(new MAct { Verb = Verb.ExpandDeck, A = (short)t.Index });
                    }
                    break;
                case Interactable.K.Hardware:
                {
                    var kind = (HardwareKind)t.Index;
                    var item = W.Hardware[t.Index];
                    string name = DataCenter.Name(kind);
                    if (item.State is not (HardwareState.Delivered or HardwareState.Placed)) break;
                    var repair = Raid.HardwareTarget(kind);
                    if (item.State == HardwareState.Placed && Raid.Damage(W, repair) > 0)
                    {
                        DescribeRaidRepair(repair);
                        break;
                    }
                    if (kind == HardwareKind.Laptop && item.State == HardwareState.Placed)
                    {
                        PromptKey = "E";
                        Prompt = "OPEN LAPTOP";
                        if (In.UseDown) G.OpenLaptop();
                        break;
                    }
                    if (kind == HardwareKind.Computer && item.State == HardwareState.Placed)
                    {
                        int tier = SalvageInventory.Tier(SalvageInventory.Stack(W, G.Me).Kind);
                        if (tier > 0)
                        {
                            bool better = tier > W.Startup.PcGpuTier;
                            Prompt = better ? $"UPGRADE PC · TIER {tier} GPU" : $"PC ALREADY HAS A TIER {W.Startup.PcGpuTier} GPU";
                            if (better)
                            {
                                PromptKey = "LMB / E";
                                if (In.PlaceClick || In.UseDown)
                                {
                                    Session.SendOwn(Wire);
                                    G.Act(new MAct { Verb = Verb.UpgradePc });
                                }
                            }
                            break;
                        }
                        Prompt = W.WorkstationLinked ? (DataCenter.Online(G.T, W) ? "WORKSTATION LINKED · PUBLIC SERVICE ONLINE" :
                            Raid.ServiceDisabled(W) ? "PUBLIC SERVICE OFFLINE · REPAIR RAID DAMAGE" : "WORKSTATION LINKED · WAITING FOR COOLING")
                            : W.Racks[1].Installed ? "CONNECT WORKSTATION TO THE SERVER RACK" : "FIT A SERVER MODULE IN THE RACK FIRST";
                        if (!W.WorkstationLinked && W.Racks[1].Installed)
                        {
                            PromptKey = "E";
                            if (In.UseDown) G.Act(new MAct { Verb = Verb.HardwareLink });
                        }
                        break;
                    }
                    if (item.State == HardwareState.Placed && !DataCenter.CanPickUp(W, kind))
                    {
                        Prompt = kind == HardwareKind.Rack ? $"SERVER RACK · {W.Racks[1].Temp:0} °C" : name;
                        break;
                    }
                    bool handsFree = held < 0 || held == Slot.Crate;
                    Prompt = handsFree ? (item.State == HardwareState.Placed ? "MOVE " : "PICK UP ") + name : "HANDS FULL";
                    if (handsFree)
                    {
                        PromptKey = "E";
                        if (In.UseDown) G.Act(new MAct { Verb = Verb.HardwareGrab, A = (short)kind });
                    }
                    break;
                }
                case Interactable.K.CraneControls:
                {
                    if (G.L.CraneBase.y + 0.6f < W.Sea) { Prompt = "CRANE CONTROLS: STILL UNDER WATER"; break; }
                    if (W.CraneOperator >= 0 && W.CraneOperator != G.Me) { Prompt = G.NameOf(W.CraneOperator) + " IS ON THE CRANE"; break; }
                    PromptKey = "E"; Prompt = "OPERATE THE DECK CRANE";
                    if (In.UseDown) G.Act(new MAct { Verb = Verb.CraneEnter });
                    break;
                }
            }
        }

        void DescribeRaidRepair(RaidRepair repair)
        {
            int damage = Raid.Damage(G.W, repair);
            if (damage == 0) return;
            if (!G.W.Raid.Wrench) { Prompt = "BUY A WRENCH TO REPAIR " + Raid.Name(repair); return; }
            if (SelectedTool != RaidTool.Wrench) { PromptKey = "6"; Prompt = "EQUIP WRENCH"; return; }
            PromptKey = "E";
            Prompt = repair == RaidRepair.Hull
                ? $"PATCH HULL   {G.T.raidRepairPlanks} PLANKS / {G.T.raidRepairTape} TAPE"
                : $"REPAIR {Raid.Name(repair)}   ${Raid.RepairCost(G.T, repair)}";
            if (!In.UseDown) return;
            Session.SendOwn(Wire);
            G.Act(new MAct { Verb = Verb.RaidRepairStart, A = (short)repair });
        }

        public static string ItemName(int slot) => slot switch
        {
            Slot.Head => "INTAKE HEAD", Slot.Float => "FLOATING INTAKE", Slot.Crate => "INTAKE CRATE", _ => "HEAVY PUMP",
        };
    }

    /// <summary>Player settings kept between runs.</summary>
    public static class Settings
    {
        public static float Sensitivity { get => PlayerPrefs.GetFloat("sla.sens", 1f); set => PlayerPrefs.SetFloat("sla.sens", value); }
    }
}
