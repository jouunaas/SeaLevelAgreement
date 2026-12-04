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
    public sealed class Player : MonoBehaviour
    {
        public struct Pad
        {
            public Vector2 Move, Look;
            public bool Run, Jump, Use, UseDown, Alt, AltDown, Drop, Throw, Ping, Winch, Leave, PlaceClick;
            public byte HotbarKey;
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

        CharacterController _cc;
        Vector3 _vel;
        Ladder _ladder; bool _onLadder;
        bool _aligningLadder, _steppingOff, _swimming;
        float _ladderMountY, _ladderReattachAt;
        int _placing = -1;
        short _placementTurns;
        float _winchT = -1; Vector3 _winchFrom, _winchTo;
        double _nextHold, _nextOwn, _pingUntil;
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
            bool crane = G.W.CraneOperator == G.Me && G.Me >= 0;
            bool locked = G.UiOpen || G.FinaleCamera;
            if (!locked)
            {
                Yaw = Mathf.Repeat(Yaw + In.Look.x, 360f);
                Pitch = Mathf.Clamp(Pitch - In.Look.y, -85f, 85f);
            }
            Cam.transform.localRotation = Quaternion.Euler(Pitch, 0, 0);
            transform.rotation = Quaternion.Euler(0, Yaw, 0);

            if (Winching) StepWinch(dt);
            else if (crane) { Flags = PFlags.Crane | PFlags.Grounded; Gravityonly(dt); CraneControls(); }
            else Move(locked ? default : In, dt);
            if (!locked && !crane && !Winching) RecoverWithWinch(dt);

            if (In.Emote >= 1 && In.Emote <= 4) Emote = (byte)(In.Emote - 1);
            // carrying anything (an item or data-center hardware), climbing, swimming, the crane and the winch put the badge away.
            // Flagged BEFORE Interact: an act sent from there makes the host read this avatar's state at once (SlaGame.OnAct),
            // and a scan from a host or solo player must already show the badge out.
            Presenting = In.Badge && !locked && !crane && !Winching && G.HeldBy(G.Me) < 0 && (G.W.Hardware == null || DataCenter.Held(G.W, G.Me) < 0)
                         && (Flags & (PFlags.Swimming | PFlags.Climbing)) == 0;
            if (Presenting) Flags |= PFlags.Badge;

            if (!locked && !crane && !Winching) Interact();
            else
            {
                G.DataViews.HidePreview();
                Target = null; Prompt = null; PromptFill = -1; Hint = crane ? "A/D SLEW   W/S BOOM   R/F HOOK   E HOOK ON/OFF   Q LEAVE" : null;
            }
            if (!Presenting || Target == null || Target.Kind != Interactable.K.Terminal) _scanHeld = 0;
            if (Scripted)
            {
                In.UseDown = In.AltDown = In.Drop = In.Throw = In.Ping = In.Jump = In.Leave = In.PlaceClick = false;
                In.HotbarKey = 0;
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
                p.Ping = Input.GetKeyDown(KeyCode.F) || Input.GetMouseButtonDown(2);
                p.Winch = Input.GetKey(KeyCode.R);
                p.Hoist = (Input.GetKey(KeyCode.R) ? 1 : 0) - (Input.GetKey(KeyCode.F) ? 1 : 0);
                p.Leave = Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.Escape);
                p.Badge = Input.GetKey(KeyCode.B);
            }
            In = p;
        }

        // ================================================================ movement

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
            float swimFeet = surface + VestEye - Eye;
            _swimming = p.y < sea - .82f || (_swimming && !_cc.isGrounded && p.y < sea - .48f);
            if (_swimming)
            {
                Flags |= PFlags.Swimming;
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
            float lip = _ladder.ToFloat ? G.W.FloatY + .07f : _ladder.Top;
            if (_steppingOff || (climb > 0 && feet.y >= lip - .06f))
            {
                _steppingOff = true;
                var exit = new Vector3(_ladder.Exit.x, lip, _ladder.Exit.y);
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
            if (In.HotbarKey > 0) G.Act(new MAct { Verb = Verb.HardwareSelect, A = In.HotbarKey });
            var ray = new Ray(Cam.transform.position, Cam.transform.forward);
            int n = Physics.RaycastNonAlloc(ray, Hits, 14f, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(Hits, 0, n, HitCmp);
            AimPoint = ray.GetPoint(14f);
            int held = G.HeldBy(G.Me);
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
                if (it.Kind == Interactable.K.Item && (it.Index == held ||
                    G.W.Items[it.Index].State is ItemState.Gone or ItemState.Stowed)) continue;
                if (h.distance > Reach(it.Kind)) continue;
                Target = it; AimPoint = h.point;
                break;
            }
            var W = G.W;
            int hardware = DataCenter.Held(W, G.Me);
            bool useTarget = Target && (CanPickUp(Target, hardware, W) || Target.Kind is Interactable.K.Drift or Interactable.K.Ladder);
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
                problem = hit && G.H.IsDeck(surface.collider) && surface.normal.y > .99f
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
                    PromptKey = "E"; Prompt = W.Startup.Enabled ? Startup.CanDepart(W) ? "OPEN MAIN TERMINAL TO START THE GAME" :
                        Startup.AtSea(W) ? "TERMINAL: SHOP, CREW, PERFORMANCE" : "OPEN SUPPLY SHOP" :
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
                    PromptKey = "E"; Prompt = "SALVAGE " + Startup.DriftName(item.Kind);
                    if (In.UseDown)
                    {
                        Session.SendOwn(Wire);
                        G.Act(new MAct { Verb = Verb.CollectDrift, A = (short)t.Index, B = item.Id });
                    }
                    break;
                }
                case Interactable.K.Expansion:
                    PromptKey = "E";
                    Prompt = $"BUILD DECK   PLANKS {W.Startup.Planks}/{G.T.planksPerDeck}   TAPE {W.Startup.Tape}/{G.T.tapePerDeck}";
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
                    if (kind == HardwareKind.Laptop && item.State == HardwareState.Placed)
                    {
                        PromptKey = "E";
                        Prompt = "OPEN LAPTOP";
                        if (In.UseDown) G.OpenLaptop();
                        break;
                    }
                    if (kind == HardwareKind.Computer && item.State == HardwareState.Placed)
                    {
                        Prompt = W.WorkstationLinked ? (DataCenter.Online(G.T, W) ? "WORKSTATION LINKED · PUBLIC SERVICE ONLINE" : "WORKSTATION LINKED · WAITING FOR COOLING")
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
