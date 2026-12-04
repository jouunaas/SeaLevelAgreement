using System.Collections.Generic;
using SLA.Net;
using SLA.Sim;
using SLA.World;
using UnityEngine;

namespace SLA.Game
{
    /// <summary>
    /// Everything drawn from the shared state, the same on every machine (Docs/TECHNICAL_DESIGN.md "Items and hoses",
    /// "Machines on the float"): items, hoses, machine dials/lamps/fans/steam, the crane, crew avatars and ping markers.
    /// Reads <see cref="SlaGame.W"/> (the host's state, or a guest's interpolated snapshot) each frame.
    /// </summary>
    public sealed partial class Views : MonoBehaviour
    {
        SlaGame G => SlaGame.I;
        Harbour H => G.H;

        public static readonly Color[] CrewColours =
        {
            new(0.98f, 0.42f, 0.10f), new(0.20f, 0.62f, 0.86f), new(0.96f, 0.80f, 0.18f), new(0.72f, 0.36f, 0.85f),
        };

        // ---- items
        readonly Transform[] _item = new Transform[Slot.Count];
        readonly Transform[] _itemHose = new Transform[Slot.Count];
        readonly Vector3[] _itemShown = new Vector3[Slot.Count];
        readonly Quaternion[] _itemRot = new Quaternion[Slot.Count];
        // ---- hoses
        readonly Hose[] _hose = new Hose[2];
        public string DescribeHose(int r) => _hose[r] && _hose[r].gameObject.activeInHierarchy ? $"hose{r + 1} shudder {_hose[r].LastShudder:0} motion {_hose[r].Motion * 100f:0.0} cm/s" : $"hose{r + 1} off";
        // ---- machines
        Transform _lever, _pumpBody, _pumpNeedle, _towerFan, _steamAt; Vector3 _pumpHome; Quaternion _lever0, _towerFan0;
        ParticleSystem _steam;
        Material _steamMaterial;
        readonly List<(Transform t, Quaternion q0)>[] _rackFans = { new(), new() };
        readonly Renderer[] _rackLamp = new Renderer[2];
        readonly Transform[] _rackNeedle = new Transform[2];
        readonly Transform[] _drum = new Transform[2]; readonly Quaternion[] _drum0 = new Quaternion[2];
        Renderer _screen;
        float _fanAngle, _towerAngle;
        MaterialPropertyBlock _mpb;
        // ---- people
        readonly Dictionary<sbyte, Avatar> _avatars = new();
        readonly List<(Transform t, double until)> _pings = new();

        public sealed class Avatar
        {
            public Transform Root, Body, Head, ArmL, ArmR, LegL, LegR; public sbyte Id; public Vector3 Shown; public float ShownYaw; public PlayerWire Wire; public bool Seen;
            // the founder (Tools/CharacterForge; FounderActor poses it); null on a build without the character
            public FounderActor Actor; public Vector3 Vel; public RenderTexture Card; public string CardKey = ""; public int Held = -1; public float HeldSince = -9;
            // the pose each limb came in with: the forged Crew's nodes carry the FBX axis conversion (about X, so a swing
            // about the parent's X still reads as forward/back); the greybox's are identity
            public Quaternion HeadRest = Quaternion.identity, ArmLRest = Quaternion.identity, ArmRRest = Quaternion.identity,
                              LegLRest = Quaternion.identity, LegRRest = Quaternion.identity;
        }
        public IEnumerable<Avatar> Avatars => _avatars.Values;
        public Transform ItemView(int slot) => _item[slot];

        public void Build()
        {
            _mpb = new MaterialPropertyBlock();
            string[] models = { "IntakeHead", "FloatIntake", "Crate", "HeavyPump" };
            for (int i = 0; i < Slot.Count; i++)
            {
                int slot = i;
                var t = HarbourBuilder.Prop(models[i], transform, Vector3.zero, 0, g => ItemGreybox(slot, g));
                foreach (var c in t.GetComponentsInChildren<Collider>()) { c.isTrigger = true; c.gameObject.layer = 2; }
                var b = Bounds(t);
                var it = HarbourBuilder.MakeInteract(t, Interactable.K.Item, i, b.center - t.position, b.size + Vector3.one * 0.2f);
                _item[i] = t;
                _itemHose[i] = PropLibrary.Socket(t, "HoseOut");
                _itemRot[i] = Quaternion.identity;
                t.gameObject.SetActive(false);
            }
            _hose[0] = Hose.Make(transform, "Hose 1", Pal.Hose, 0.055f);
            _hose[1] = Hose.Make(transform, "Hose 2", Pal.HoseBlue, 0.07f);
            BuildMachines();
            BuildCoolingEffects();
        }

        static Bounds Bounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            var b = new Bounds(t.position, Vector3.one * 0.3f);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static void ItemGreybox(int slot, Transform g)
        {
            switch (slot)
            {
                case Slot.Head:
                    HarbourBuilder.Box(g, "Strainer", new Vector3(0, 0.15f, 0), new Vector3(0.32f, 0.3f, 0.32f), Pal.Galv, true, null, true);
                    HarbourBuilder.Box(g, "Float cap", new Vector3(0, 0.42f, 0), new Vector3(0.4f, 0.22f, 0.4f), Pal.Interact, true, null, true);
                    HarbourBuilder.Box(g, "Elbow", new Vector3(0.14f, 0.53f, 0), new Vector3(0.28f, 0.1f, 0.1f), Pal.SteelDark, true, null, true);
                    HarbourBuilder.Box(g, "Bail", new Vector3(0, 0.66f, 0), new Vector3(0.3f, 0.04f, 0.04f), Pal.Interact, true, null, true);
                    HarbourBuilder.Socket(g, "HoseOut", new Vector3(0.275f, 0.53f, 0)); HarbourBuilder.Socket(g, "Grip", new Vector3(0, 0.69f, 0));
                    break;
                case Slot.Float:
                    HarbourBuilder.Box(g, "Float ring", new Vector3(0, 0.0f, 0), new Vector3(1.1f, 0.25f, 1.1f), Pal.Interact, true, null, true);
                    HarbourBuilder.Box(g, "Basket", new Vector3(0, -0.35f, 0), new Vector3(0.35f, 0.4f, 0.35f), Pal.Galv, true, null, true);
                    HarbourBuilder.Socket(g, "HoseOut", new Vector3(0, 0.15f, 0.45f)); HarbourBuilder.Socket(g, "Grip", new Vector3(0.5f, 0.15f, 0));
                    break;
                case Slot.Crate:
                    HarbourBuilder.Box(g, "Crate", new Vector3(0, 0.45f, 0), new Vector3(1.2f, 0.9f, 1.2f), Pal.Timber, true, null, true);
                    HarbourBuilder.Box(g, "Band", new Vector3(0, 0.45f, 0), new Vector3(1.22f, 0.1f, 1.22f), Pal.Interact, false, null, true);
                    break;
                default:
                    HarbourBuilder.Box(g, "Skid", new Vector3(0, 0.1f, 0), new Vector3(1.4f, 0.2f, 1.0f), Pal.SteelDark, true, null, true);
                    HarbourBuilder.Box(g, "Pump", new Vector3(0, 0.6f, 0), new Vector3(1.1f, 0.8f, 0.8f), Pal.Teal, true, null, true);
                    HarbourBuilder.Box(g, "Eye", new Vector3(0, 1.25f, 0), new Vector3(0.12f, 0.14f, 0.04f), Pal.Interact, false, null, true);
                    HarbourBuilder.Socket(g, "LiftEye", new Vector3(0, HarbourSim.LiftEyeHeight, 0)); HarbourBuilder.Socket(g, "Couple", Vector3.zero);
                    break;
            }
        }

        void BuildMachines()
        {
            _pumpBody = H.Pump; _pumpHome = H.Pump.localPosition;
            _lever = Find(H.Pump, "PrimerLever"); if (_lever) _lever0 = _lever.localRotation;
            _pumpNeedle = Needle(PropLibrary.Socket(H.Pump, "Gauge"), 0.07f);
            for (int i = 0; i < 2; i++)
            {
                foreach (var t in H.Racks[i].GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("Fan_")) _rackFans[i].Add((t, t.localRotation));
                var lamp = Find(H.Racks[i], "Lamp"); _rackLamp[i] = lamp ? lamp.GetComponentInChildren<Renderer>() : null;
                _rackNeedle[i] = Needle(PropLibrary.Socket(H.Racks[i], "Gauge"), 0.05f);
                _drum[i] = Find(H.Reels[i], "Drum"); if (_drum[i]) _drum0[i] = _drum[i].localRotation;
            }
            _towerFan = Find(H.Tower, "Fan_Top"); if (_towerFan) _towerFan0 = _towerFan.localRotation;
            _steamAt = PropLibrary.Socket(H.Tower, "Steam") ?? H.Tower;
            _steam = Steam(_steamAt);
            var scr = Find(H.Terminal, "Screen"); _screen = scr ? scr.GetComponentInChildren<Renderer>() : null;
            // the cooling chain on the deck: reel -> pump (suction), pump -> racks (coolant), racks -> tower (hot return)
            var L = G.L; float y = H.Float.position.y + 0.09f;
            var hoseIn = PropLibrary.Socket(H.Pump, "HoseIn");
            var pumpIn = hoseIn ? new Vector3(hoseIn.position.x, y, hoseIn.position.z) : new Vector3(L.Pump.x + 0.5f, y, L.Pump.y);
            for (int r = 0; r < 2; r++)
            {
                var reel = new Vector3(L.Reels[r].x, y, L.Reels[r].y - 0.35f);
                var pipe = new GameObject("Suction pipe " + (r + 1)).transform; pipe.SetParent(H.Reels[r], true);
                Run(pipe, reel, pumpIn, 0.07f, Pal.Teal);
            }
            var rackIn = new Vector3(L.Racks[0].x + 0.5f, y, L.Racks[0].y);
            _plantPipes = new GameObject("Cooling plant pipes").transform;
            _plantPipes.SetParent(H.Float, false);
            Run(_plantPipes, new Vector3(L.Pump.x, y, L.Pump.y - 0.45f), rackIn, 0.06f, Pal.Teal);
            Run(_plantPipes, rackIn + Vector3.up * .12f, new Vector3(L.Tower.x, y + .12f, L.Tower.y + .75f), .06f, Pal.Red);
            if (hoseIn) HarbourBuilder.Cyl(_plantPipes, "Pump suction riser", new Vector3(pumpIn.x, y, pumpIn.z), hoseIn.position, 0.07f, Pal.Teal, false);
        }

        Transform _plantPipes;

        /// <summary>An L-shaped deck pipe run (x first, then z) with flanges at the joints.</summary>
        static void Run(Transform parent, Vector3 a, Vector3 b, float r, string mat)
        {
            var corner = new Vector3(b.x, a.y, a.z);
            if ((corner - a).sqrMagnitude > 0.01f) HarbourBuilder.Cyl(parent, "Pipe", a, corner, r, mat, false);
            if ((b - corner).sqrMagnitude > 0.01f) HarbourBuilder.Cyl(parent, "Pipe", corner, b, r, mat, false);
            foreach (var p in new[] { a, corner, b }) HarbourBuilder.Cyl(parent, "Flange", p - Vector3.right * 0.02f, p + Vector3.right * 0.02f, r * 1.5f, Pal.SteelDark, false);
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        /// <summary>A dial needle pivoting on a Gauge socket (the socket's +Z faces out of the dial).</summary>
        static Transform Needle(Transform socket, float len)
        {
            if (socket == null) return null;
            var pivot = new GameObject("Needle").transform;
            pivot.SetParent(socket, false); pivot.localPosition = new Vector3(0, 0, 0.006f);
            var n = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(n.GetComponent<Collider>());
            n.transform.SetParent(pivot, false);
            n.transform.localPosition = new Vector3(0, len * 0.4f, 0); n.transform.localScale = new Vector3(0.006f, len, 0.004f);
            n.GetComponent<Renderer>().sharedMaterial = Pal.Get(Pal.Red);
            n.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return pivot;
        }

        ParticleSystem Steam(Transform at, string name = "Steam")
        {
            var go = new GameObject(name);
            go.transform.SetParent(at, false);
            go.transform.rotation = Quaternion.LookRotation(Vector3.up);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.6f, 4.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startColor = new Color(0.96f, 0.97f, 0.97f, 0.55f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            main.gravityModifier = -0.04f;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 12f; shape.radius = 0.35f;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.5f, 1, 3.2f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(0.85f, 0.88f, 0.9f), 1) },
                         new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.5f, 0.12f), new GradientAlphaKey(0.25f, 0.6f), new GradientAlphaKey(0, 1) });
            col.color = grad;
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.35f; noise.frequency = 0.4f;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.5f); vel.y = new ParticleSystem.MinMaxCurve(0f); vel.z = new ParticleSystem.MinMaxCurve(0.35f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (!_steamMaterial)
            {
                var mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", 0);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha); mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = 3000;
                mat.SetTexture("_BaseMap", SoftDot());
                _steamMaterial = mat;
            }
            r.sharedMaterial = _steamMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var em = ps.emission; em.rateOverTime = 0;
            ps.Play();
            return ps;
        }

        static Texture2D _dot;
        internal static Texture2D SoftDot()
        {
            if (_dot) return _dot;
            const int n = 64;
            _dot = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1, d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1 - d); a = a * a * (3 - 2 * a);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            _dot.SetPixels32(px); _dot.Apply();
            return _dot;
        }

        // ================================================================ per frame

        void LateUpdate()
        {
            if (G == null || G.W.Items == null) return;
            var W = G.W;
            float dt = Time.deltaTime;
            if (!G.Playing)
            {
                UpdateMachines(W, dt);
                return;
            }
            if (!H.AtSea) HarbourBuilder.PoseGangway(H, H.Float.position.y);
            UpdateAvatars(W, dt);
            UpdateItems(W, dt);
            UpdateHoses(W, dt);
            UpdateCoolingEffects(W, dt);
            UpdateMachines(W, dt);
            if (!H.AtSea) UpdateCrane(W);
            for (int i = _pings.Count - 1; i >= 0; i--)
            {
                var (t, until) = _pings[i];
                if (Time.unscaledTimeAsDouble > until) { Destroy(t.gameObject); _pings.RemoveAt(i); continue; }
                t.Rotate(0, 90 * dt, 0);
                t.localScale = Vector3.one * (0.6f + 0.1f * Mathf.Sin(Time.time * 6));
            }
        }

        /// <summary>Where a player's wire puts them right now (me: live; others: their avatar's smoothed pose).</summary>
        PlayerWire WireOf(sbyte id)
        {
            if (id == G.Me && G.Player) return G.Player.Wire;
            return _avatars.TryGetValue(id, out var a) ? new PlayerWire { Id = id, Pos = a.Shown, Yaw = a.ShownYaw, Flags = a.Wire.Flags } : default;
        }

        void UpdateItems(WorldWire W, float dt)
        {
            for (int i = 0; i < Slot.Count; i++)
            {
                var it = W.Items[i]; var t = _item[i];
                bool on = it.State is not (ItemState.Gone or ItemState.Stowed) && (i != Slot.Head || Startup.Plant(W));
                if (t.gameObject.activeSelf != on) { t.gameObject.SetActive(on); _itemShown[i] = it.Pos; _itemRot[i] = it.Rot; }
                if (!on) continue;
                Vector3 pos; Quaternion rot;
                if (it.State == ItemState.Held && (it.Holder == G.Me || _avatars.ContainsKey(it.Holder)))
                {
                    pos = HarbourSim.HandPoseFor(WireOf(it.Holder), i, W.Sea, out rot);
                    _itemShown[i] = pos; _itemRot[i] = rot;
                }
                else
                {
                    // the host's own view steps at the sim rate: ease toward it (guests are already interpolated)
                    float k = G.IsHostSide ? 1 - Mathf.Exp(-dt * 22f) : 1f;
                    if ((_itemShown[i] - it.Pos).sqrMagnitude > 9f) k = 1;
                    _itemShown[i] = Vector3.Lerp(_itemShown[i], it.Pos, k);
                    _itemRot[i] = Quaternion.Slerp(_itemRot[i], it.Rot, k);
                    pos = _itemShown[i]; rot = _itemRot[i];
                }
                if (it.State == ItemState.Floating && Look.I && Look.I.Ocean)
                {
                    // ride the waves (cosmetic: gameplay reads the mean level)
                    var o = Look.I.Ocean;
                    float h = o.HeightAt(pos.x, pos.z), hx = o.HeightAt(pos.x + 0.4f, pos.z), hz = o.HeightAt(pos.x, pos.z + 0.4f);
                    pos.y += (h - W.Sea) * 0.9f;
                    var n = Vector3.Cross(new Vector3(0, hz - h, 0.4f), new Vector3(0.4f, hx - h, 0)).normalized;
                    rot = Quaternion.FromToRotation(Vector3.up, n) * rot;
                }
                if (it.State == ItemState.Latched && it.Mount == 0 ||
                    it.State == ItemState.Resting && G.L.OnFloatRect(pos) && Mathf.Abs(pos.y - W.FloatY) < .6f)
                {
                    pos = H.Float.TransformPoint(pos - Vector3.up * W.FloatY);
                    rot = H.Float.rotation * rot;
                }
                t.SetPositionAndRotation(pos, rot);
            }
        }

        void UpdateHoses(WorldWire W, float dt)
        {
            for (int r = 0; r < 2; r++)
            {
                int slot = r == 0 ? Slot.Head : Slot.Float;
                bool on = W.Reels[r].Installed && W.Items[slot].State != ItemState.Gone && H.Reels[r].gameObject.activeInHierarchy;
                _hose[r].gameObject.SetActive(on);
                if (!on) continue;
                var a = PropLibrary.Socket(H.Reels[r], "HoseOut");
                var b = _itemHose[slot] ? _itemHose[slot].position : _item[slot].position + Vector3.up * 0.3f;
                float shudder = W.Air == 1 && W.Items[slot].State != ItemState.Floating ? 1f : 0f;
                _hose[r].Step(a ? a.position : H.Reels[r].position + Vector3.up * 0.8f, b, W.Reels[r].Payout, W.Flow, shudder, W.Sea, W.FloatY, G.L, dt);
            }
        }

        void UpdateMachines(WorldWire W, float dt)
        {
            bool plant = Startup.Plant(W);
            H.Pump.gameObject.SetActive(plant);
            H.Tower.gameObject.SetActive(plant);
            H.BracketHigh.gameObject.SetActive(plant);
            if (H.BracketLow) H.BracketLow.gameObject.SetActive(plant);
            _plantPipes.gameObject.SetActive(plant);
            // starter pump: shake with load, needle on flow, primer lever dips with the hold and glows while unprimed
            float load = W.Primed ? W.Flow : 0.1f;
            float t = Time.time;
            var shake = new Vector3(Mathf.PerlinNoise(t * 31f, 0) - 0.5f, 0, Mathf.PerlinNoise(0, t * 29f) - 0.5f) * (0.004f + 0.01f * load + (W.Air == 1 ? 0.02f : 0));
            _pumpBody.localPosition = _pumpHome + shake;
            if (_pumpNeedle) _pumpNeedle.localRotation = Quaternion.Euler(0, 0, Mathf.Lerp(120f, -120f, W.Flow) + (W.Air == 1 ? Mathf.Sin(t * 40f) * 12f : 0));
            if (_lever) _lever.localRotation = _lever0 * Quaternion.AngleAxis(-35f * W.PrimeHold, Vector3.right);
            bool needPrime = !W.Primed && W.Items[Slot.Float].State != ItemState.Floating;
            Highlight(_lever, needPrime ? 0.5f + 0.5f * Mathf.Sin(t * 5f) : 0f);

            float used = Mathf.Min(W.Heat, W.Cooling);
            for (int i = 0; i < 2; i++)
            {
                var rw = W.Racks[i];
                H.Racks[i].gameObject.SetActive(rw.Installed && (i == 0 || !DataCenter.Placed(W, HardwareKind.Rack)));
                if (!rw.Installed) continue;
                _fanAngle += rw.Fan * 1400f * dt;
                foreach (var (f, q0) in _rackFans[i]) f.localRotation = Quaternion.AngleAxis(_fanAngle * (i == 0 ? 1 : 1.07f), Vector3.forward) * q0;
                if (_rackNeedle[i]) _rackNeedle[i].localRotation = Quaternion.Euler(0, 0, Mathf.Lerp(120f, -120f, Mathf.InverseLerp(30f, 100f, rw.Temp)));
                if (_rackLamp[i])
                {
                    Color c = rw.State switch
                    {
                        1 => new Color(0.9f, 1f, 0.95f) * 2.2f,
                        2 => new Color(1f, 0.55f, 0.05f) * (2f + Mathf.Sin(t * 6f)),
                        3 => new Color(1f, 0.05f, 0.03f) * (Mathf.Sin(t * 12f) > 0 ? 4f : 0.3f),
                        _ => new Color(0.3f, 0.35f, 0.32f) * 0.4f,
                    };
                    _rackLamp[i].GetPropertyBlock(_mpb); _mpb.SetColor("_EmissionColor", c); _rackLamp[i].SetPropertyBlock(_mpb);
                }
            }
            for (int r = 0; r < 2; r++)
            {
                H.Reels[r].gameObject.SetActive(W.Reels[r].Installed);
                if (_drum[r]) _drum[r].localRotation = Quaternion.AngleAxis(W.Reels[r].Payout / (2 * Mathf.PI * 0.24f) * 360f, Vector3.right) * _drum0[r];
            }
            _towerAngle += (0.15f + used / 1.4f) * 900f * dt;
            if (_towerFan) _towerFan.localRotation = Quaternion.AngleAxis(_towerAngle, Vector3.up) * _towerFan0;
            var em = _steam.emission; em.rateOverTime = used > 0.02f ? 6f + used * 26f + _exhaust * 37f : 0f;
            var main = _steam.main; main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f + used, 1.4f + used * 1.4f);
            if (_screen)
            {
                Color c = string.IsNullOrEmpty(W.Banner) ? new Color(0.25f, 1f, 0.55f) * 1.6f : new Color(1f, 0.45f, 0.1f) * (1.4f + Mathf.Sin(t * 8f) * 0.6f);
                _screen.GetPropertyBlock(_mpb); _mpb.SetColor("_EmissionColor", c); _screen.SetPropertyBlock(_mpb);
            }
            // the looked-at thing glows
            if (_lastGlow != null && (G.Player == null || G.Player.Target != _lastGlow)) { foreach (var r in _lastGlow.Glow) if (r) Highlight(r.transform, 0, false); _lastGlow = null; }
            if (G.Player && G.Player.Target && G.Player.Target.Glow != null)
            {
                _lastGlow = G.Player.Target;
                foreach (var r in _lastGlow.Glow) if (r) Highlight(r.transform, 0.8f, false);
            }
        }
        Interactable _lastGlow;

        // renderer lists cached per (transform, children): the primer lever pulses every frame and the lookup allocated
        // each time (bench 2026-12-02: 123 gen0 GCs in 15 s on the deck view)
        readonly Dictionary<(Transform, bool), Renderer[]> _hl = new();

        void Highlight(Transform t, float v, bool children = true)
        {
            if (!t) return;
            if (!_hl.TryGetValue((t, children), out var rs))
                _hl[(t, children)] = rs = children ? t.GetComponentsInChildren<Renderer>() : new[] { t.GetComponent<Renderer>() };
            foreach (var r in rs)
            {
                if (!r || r is ParticleSystemRenderer || r is LineRenderer) continue;
                r.GetPropertyBlock(_mpb); _mpb.SetFloat("_Highlight", v); r.SetPropertyBlock(_mpb);
            }
        }

        Quaternion _slewRest, _jibRest; bool _craneRest;

        void UpdateCrane(WorldWire W)
        {
            // posed from the rest rotations the model came in with (slew 0, luff 0 = jib level along +Z): the forged
            // crane's nodes carry the FBX axis conversion, the greybox's are identity
            if (!_craneRest) { _slewRest = H.CraneTurret.rotation; _jibRest = H.CraneJib.rotation; _craneRest = true; }
            var yaw = Quaternion.Euler(0, W.CraneSlew, 0);
            H.CraneTurret.rotation = yaw * _slewRest;
            H.CraneJib.rotation = yaw * Quaternion.Euler(-W.CraneLuff, 0, 0) * _jibRest;
            var tip = G.L.JibTip(W.CraneSlew, W.CraneLuff);
            var hook = tip - Vector3.up * W.CraneHoist;
            H.CraneHook.SetPositionAndRotation(hook, Quaternion.Euler(0, W.CraneSlew, 0));
            H.CraneCable.SetPosition(0, tip); H.CraneCable.SetPosition(1, hook);
        }

        // ================================================================ avatars

        void UpdateAvatars(WorldWire W, float dt)
        {
            foreach (var a in _avatars.Values) a.Seen = false;
            if (W.Players != null)
                foreach (var p in W.Players)
                {
                    if (p.Id == G.Me) continue;
                    if (!_avatars.TryGetValue(p.Id, out var a)) { a = MakeAvatar(p.Id); a.Shown = p.Pos; a.ShownYaw = p.Yaw; _avatars[p.Id] = a; }
                    a.Seen = true; a.Wire = p;
                }
            var gone = new List<sbyte>();
            foreach (var kv in _avatars)
            {
                var a = kv.Value;
                if (!a.Seen) { gone.Add(kv.Key); continue; }
                float k = G.IsHostSide ? 1 - Mathf.Exp(-dt * 18f) : 1f;
                if ((a.Shown - a.Wire.Pos).sqrMagnitude > 25f) k = 1;
                var prev = a.Shown;
                a.Shown = Vector3.Lerp(a.Shown, a.Wire.Pos, k);
                a.ShownYaw = Mathf.LerpAngle(a.ShownYaw, a.Wire.Yaw, k);
                bool riding = JetSki.Riding(W, a.Id);
                var rotation = Quaternion.Euler(0, a.ShownYaw, 0);
                if (riding)
                {
                    var hull = G.JetSkiPose;
                    a.Shown = JetSkiView.RiderFeet(hull);
                    a.ShownYaw = W.JetSki.Yaw;
                    rotation = hull.rotation;
                }
                float speed = dt > 0 ? new Vector2(a.Shown.x - prev.x, a.Shown.z - prev.z).magnitude / dt : 0;
                var f = a.Wire.Flags;
                if (a.Actor) { DriveFounder(a, W, prev, rotation, riding, dt); continue; }
                bool swim = (f & PFlags.Swimming) != 0, climb = (f & PFlags.Climbing) != 0;
                a.Root.SetPositionAndRotation(a.Shown, rotation);
                float ph = Time.time * (speed > 3.5f ? 11f : 7.5f);
                float sw = Mathf.Clamp01(speed / 3f);
                a.Body.localRotation = Quaternion.Euler(swim ? 55f : climb ? -5f : sw * 6f, 0, 0);
                a.Body.localPosition = new Vector3(0, swim ? 0.55f : Mathf.Abs(Mathf.Sin(ph)) * 0.05f * sw, 0);
                a.Head.localRotation = Quaternion.Euler(Mathf.Clamp(a.Wire.Pitch, -50, 60) * (swim ? 0.3f : 0.8f), 0, 0) * a.HeadRest;
                bool holding = HoldsSomething(W, a.Id);
                bool point = (f & PFlags.Pointing) != 0;
                float armL = climb ? -150f + Mathf.Sin(ph) * 20f : holding ? -70f : swim ? -120f + Mathf.Sin(ph) * 60f : Mathf.Sin(ph) * 35f * sw;
                float armR = climb ? -150f - Mathf.Sin(ph) * 20f : point ? -95f + a.Wire.Pitch * -0.6f : holding ? -70f : swim ? -120f - Mathf.Sin(ph) * 60f : -Mathf.Sin(ph) * 35f * sw;
                a.ArmL.localRotation = Quaternion.Euler(armL, 0, 0) * a.ArmLRest; a.ArmR.localRotation = Quaternion.Euler(armR, 0, 0) * a.ArmRRest;
                if (a.LegL)
                {
                    float leg = climb ? Mathf.Sin(ph) * 25f : swim ? Mathf.Sin(ph * 1.3f) * 20f : Mathf.Sin(ph) * 20f * sw;
                    a.LegL.localRotation = Quaternion.Euler(-leg, 0, 0) * a.LegLRest; a.LegR.localRotation = Quaternion.Euler(leg, 0, 0) * a.LegRRest;
                }
            }
            foreach (var id in gone) { if (_avatars[id].Card) _avatars[id].Card.Release(); Destroy(_avatars[id].Root.gameObject); _avatars.Remove(id); }
        }

        // ================================================================ founders

        /// <summary>One remote founder for this frame: motion, hands, expression, outfit, voice, attention, the badge.</summary>
        void DriveFounder(Avatar a, WorldWire W, Vector3 prev, Quaternion rotation, bool riding, float dt)
        {
            var actor = a.Actor; var f = a.Wire.Flags;
            a.Root.SetPositionAndRotation(a.Shown, rotation);
            var v = dt > 0 ? (a.Shown - prev) / dt : Vector3.zero;
            if (v.sqrMagnitude > 400) v = Vector3.zero;                       // a snap (rejoin, a big correction)
            a.Vel = Vector3.Lerp(a.Vel, v, 1 - Mathf.Exp(-dt * 10f));
            actor.Velocity = a.Vel;
            actor.RidingJetSki = riding;
            actor.Swim = !riding && (f & PFlags.Swimming) != 0; actor.Climb = !riding && (f & PFlags.Climbing) != 0;
            actor.Winch = (f & PFlags.Winching) != 0; actor.Crane = (f & PFlags.Crane) != 0;
            int held = G.HeldBy(a.Id);
            if (held != a.Held) { a.Held = held; a.HeldSince = held >= 0 ? Time.time : -9; }
            actor.Holding = held >= 0;
            actor.Pointing = (f & PFlags.Pointing) != 0;
            actor.AimPitch = a.Wire.Pitch;
            actor.Expression = (Expr)Mathf.Min(a.Wire.Emote, (byte)3);
            actor.Presenting = (f & PFlags.Badge) != 0;
            actor.SetOutfit(Session.Peers.TryGetValue(a.Id, out var peer) && peer.Look.Hat != null ? peer.Look : Wardrobe.DefaultOutfit);
            if (VoiceChat.Speech(a.Id, out float lvl, out float bright)) actor.Speak(lvl, bright);
            Attention(a);
            Card(a.Actor, a.Id, ref a.Card, ref a.CardKey);
            actor.Tick(dt);
        }

        /// <summary>What a founder looks at (offered each frame; the actor holds and releases): a badge held out to it, then
        /// whoever is talking, then a tool it just picked up. Within reach of eyes and head only.</summary>
        void Attention(Avatar a)
        {
            var me = a.Actor.EyePoint;
            Vector3 best = default; string label = null; int pri = 0; float bd = 1e9f;
            void Offer(Vector3 p, string l, int pr, float range)
            {
                float d = Vector3.Distance(me, p);
                if (d > range || d < 0.2f) return;
                if (pr > pri || (pr == pri && d < bd)) { best = p; label = l; pri = pr; bd = d; }
            }
            foreach (var o in _avatars.Values)
            {
                if (o == a || !o.Actor) continue;
                if ((o.Wire.Flags & PFlags.Badge) != 0) Offer(o.Actor.CardPoint, "badge:" + o.Id, 3, 5f);
                if (VoiceChat.IsTalking(o.Id)) Offer(o.Actor.MouthPoint, "speaker:" + o.Id, 2, 9f);
            }
            if (G.Player)
            {
                var cam = G.Player.Cam.transform;
                if (G.Player.Presenting) Offer(cam.position + cam.forward * 0.42f - cam.up * 0.22f, "badge:" + G.Me, 3, 5f);
                if (VoiceChat.IsTalking(G.Me)) Offer(cam.position - Vector3.up * 0.14f, "speaker:" + G.Me, 2, 9f);
            }
            if (a.Held >= 0 && Time.time - a.HeldSince < 1.8f && _item[a.Held]) Offer(_item[a.Held].position, "tool:" + a.Held, 1, 4f);
            if (label != null) a.Actor.Attend(best, label, pri);
        }

        static int _printedFrame = -1;
        /// <summary>The printed card: reprinted when the name, the portrait or the colours change (one print a frame).</summary>
        public static void Card(FounderActor actor, sbyte id, ref RenderTexture rt, ref string key)
        {
            var card = Identity.For(id);
            var o = actor.Outfit;
            string k = card.Key + "|" + o;
            if (k == key || _printedFrame == Time.frameCount) return;
            _printedFrame = Time.frameCount;
            rt = UI.BadgePrinter.Print(card, o.Body, o.Polo, id, rt);
            key = k;
            actor.SetCard(rt);
        }

        public FounderActor FounderOf(sbyte id) => _avatars.TryGetValue(id, out var a) ? a.Actor : null;
        public Vector3? MouthOf(sbyte id)
        {
            if (_avatars.TryGetValue(id, out var a)) return a.Actor ? a.Actor.MouthPoint : a.Root.position + Vector3.up * 1.5f;
            return null;
        }

        static bool HoldsSomething(WorldWire W, sbyte id)
        {
            foreach (var it in W.Items) if (it.State == ItemState.Held && it.Holder == id) return true;
            return false;
        }

        Avatar MakeAvatar(sbyte id)
        {
            var colour = CrewColours[G.ColourOf(id) % CrewColours.Length];
            var vest = Pal.Copy(Pal.Interact); vest.SetColor("_BaseColor", colour);
            var root = new GameObject("Crew " + id).transform; root.SetParent(transform);
            var body = new GameObject("Body").transform; body.SetParent(root, false);
            var a = new Avatar { Root = root, Body = body, Id = id };
            // the founder (Docs/FOUNDER.md), one instance for the avatar's whole life: outfit changes swap in place
            var founder = FounderActor.Spawn(root, id, "Founder " + id);
            if (founder && founder.Ok)
            {
                a.Actor = founder; a.Head = founder.Joint("Head");
                founder.SetOutfit(Session.Peers.TryGetValue(id, out var peer) && peer.Look.Hat != null ? peer.Look : Wardrobe.DefaultOutfit);
                return a;
            }
            if (founder) Destroy(founder.gameObject);
            // the forged Crew (Tools/PropForge/forge_crew.py: Torso > Head/ArmL/ArmR, LegL/LegR, vest and hat tinted per player)
            var crew = PropLibrary.Spawn("Crew", body);
            if (crew)
            {
                var c = crew.transform;
                Transform head0 = PropLibrary.Find(c, "Head"), al = PropLibrary.Find(c, "ArmL"), ar = PropLibrary.Find(c, "ArmR");
                if (head0 && al && ar)
                {
                    foreach (var r in c.GetComponentsInChildren<Renderer>())
                    {
                        var mats = r.sharedMaterials;
                        for (int k = 0; k < mats.Length; k++)
                            if (mats[k] && (mats[k].name.StartsWith("SLA_CrewVest") || mats[k].name.StartsWith("SLA_CrewHat"))) mats[k] = vest;
                        r.sharedMaterials = mats;
                    }
                    a.Head = head0; a.ArmL = al; a.ArmR = ar; a.LegL = PropLibrary.Find(c, "LegL"); a.LegR = PropLibrary.Find(c, "LegR");
                    a.HeadRest = head0.localRotation; a.ArmLRest = al.localRotation; a.ArmRRest = ar.localRotation;
                    if (a.LegL && a.LegR) { a.LegLRest = a.LegL.localRotation; a.LegRRest = a.LegR.localRotation; } else a.LegL = a.LegR = null;
                    return a;
                }
                Destroy(crew);
            }
            // greybox: a chunky silhouette: legs, torso in a life vest, head with a hard hat, arms on shoulder pivots
            foreach (int s in new[] { -1, 1 })
                HarbourBuilder.Box(body, "Leg", new Vector3(s * 0.11f, 0.42f, 0), new Vector3(0.17f, 0.84f, 0.2f), Pal.Cloth, false, null, true);
            HarbourBuilder.Box(body, "Torso", new Vector3(0, 1.12f, 0), new Vector3(0.48f, 0.62f, 0.28f), Pal.Cloth, false, null, true);
            var v = HarbourBuilder.Box(body, "Vest", new Vector3(0, 1.14f, 0), new Vector3(0.52f, 0.5f, 0.33f), Pal.Interact, false, null, true);
            v.GetComponent<Renderer>().sharedMaterial = vest;
            var head = new GameObject("Head").transform; head.SetParent(body, false); head.localPosition = new Vector3(0, 1.5f, 0);
            var skull = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(skull.GetComponent<Collider>());
            skull.transform.SetParent(head, false); skull.transform.localPosition = new Vector3(0, 0.12f, 0); skull.transform.localScale = new Vector3(0.26f, 0.28f, 0.26f);
            skull.GetComponent<Renderer>().sharedMaterial = Pal.Get(Pal.Skin);
            var hat = HarbourBuilder.Box(head, "Hat", new Vector3(0, 0.26f, 0.01f), new Vector3(0.32f, 0.1f, 0.34f), Pal.Interact, false, null, true);
            hat.GetComponent<Renderer>().sharedMaterial = vest;
            HarbourBuilder.Box(head, "Brim", new Vector3(0, 0.22f, 0.12f), new Vector3(0.3f, 0.03f, 0.16f), Pal.Interact, false, null, true).GetComponent<Renderer>().sharedMaterial = vest;
            HarbourBuilder.Box(head, "Visor", new Vector3(0, 0.14f, 0.12f), new Vector3(0.2f, 0.06f, 0.04f), Pal.SteelDark, false, null, true);
            Transform Arm(int s)
            {
                var pv = new GameObject(s < 0 ? "ArmL" : "ArmR").transform; pv.SetParent(body, false); pv.localPosition = new Vector3(s * 0.31f, 1.38f, 0);
                HarbourBuilder.Box(pv, "Arm", new Vector3(0, -0.3f, 0), new Vector3(0.13f, 0.6f, 0.14f), Pal.Cloth, false, null, true);
                HarbourBuilder.Box(pv, "Glove", new Vector3(0, -0.62f, 0), new Vector3(0.12f, 0.12f, 0.12f), Pal.Rubber, false, null, true);
                return pv;
            }
            a.ArmL = Arm(-1); a.ArmR = Arm(1); a.Head = head;
            foreach (var r in root.GetComponentsInChildren<Renderer>()) { var m = r.sharedMaterial; }
            return a;
        }

        public void Ping(sbyte player, Vector3 at)
        {
            var colour = CrewColours[G.ColourOf(player) % CrewColours.Length];
            var root = new GameObject("Ping").transform; root.SetParent(transform); root.position = at;
            var mat = Pal.Unlit(colour * 1.6f);
            for (int i = 0; i < 4; i++)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(b.GetComponent<Collider>());
                b.transform.SetParent(root, false);
                b.transform.localRotation = Quaternion.Euler(0, i * 90, 0);
                b.transform.localPosition = b.transform.localRotation * new Vector3(0, 0, 0.35f);
                b.transform.localScale = new Vector3(0.36f, 0.05f, 0.05f);
                b.GetComponent<Renderer>().sharedMaterial = mat;
            }
            var stem = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(stem.GetComponent<Collider>());
            stem.transform.SetParent(root, false); stem.transform.localPosition = new Vector3(0, 0.6f, 0); stem.transform.localScale = new Vector3(0.04f, 1.2f, 0.04f);
            stem.GetComponent<Renderer>().sharedMaterial = mat;
            _pings.Add((root, Time.unscaledTimeAsDouble + 4));
        }
    }

    /// <summary>
    /// A hose drawn between a reel and its intake: verlet rope (length = payout), a tube mesh rebuilt each frame. It
    /// stiffens with flow and shudders while the intake gulps air. Visual only: the host's length rule decides yanks.
    /// </summary>
    public sealed class Hose : MonoBehaviour
    {
        const int N = 22, Sides = 10;
        readonly Vector3[] _p = new Vector3[N], _o = new Vector3[N];
        Mesh _mesh; Vector3[] _v; Vector3[] _n; float _r; bool _init;
        /// <summary>Telemetry for the test logs: the shudder input and the mean speed of the hose's inner points (m/s).</summary>
        public float LastShudder, Motion;

        public static Hose Make(Transform parent, string name, string mat, float radius)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            var h = go.AddComponent<Hose>();
            h._r = radius;
            h._mesh = new Mesh { name = name }; h._mesh.MarkDynamic();
            h._v = new Vector3[N * (Sides + 1)]; h._n = new Vector3[h._v.Length];
            var tris = new List<int>();
            for (int i = 0; i < N - 1; i++) for (int s = 0; s < Sides; s++)
            {
                int a = i * (Sides + 1) + s, b = a + Sides + 1;
                tris.Add(a); tris.Add(b); tris.Add(a + 1); tris.Add(a + 1); tris.Add(b); tris.Add(b + 1);
            }
            h._mesh.vertices = h._v; h._mesh.SetTriangles(tris, 0);
            go.GetComponent<MeshFilter>().sharedMesh = h._mesh;
            var m = Pal.Copy(mat); m.SetFloat("_Marks", 0.6f);
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return h;
        }

        public void Step(Vector3 a, Vector3 b, float length, float flow, float shudder, float sea, float floatY, Layout L, float dt)
        {
            if (!_init) { for (int i = 0; i < N; i++) _p[i] = _o[i] = Vector3.Lerp(a, b, i / (N - 1f)); _init = true; }
            dt = Mathf.Clamp(dt, 0.001f, 0.033f);
            float seg = Mathf.Max(0.05f, length / (N - 1));
            float straight = Vector3.Distance(a, b);
            float g = Mathf.Lerp(9.8f, 3.5f, flow);   // a hose full of moving water stiffens
            float t = Time.time;
            for (int i = 1; i < N - 1; i++)
            {
                var p = _p[i];
                var v = (p - _o[i]) * 0.96f;
                _o[i] = p;
                float wet = p.y < sea ? 0.15f : 1f;
                p += v + Vector3.down * g * wet * dt * dt;
                if (shudder > 0)
                {
                    float k = Mathf.Sin(i * 0.9f + t * 57f) * 0.004f + Mathf.Sin(i * 1.7f - t * 41f) * 0.003f;
                    p += new Vector3(k, k * 0.6f, -k) * shudder * 2f;
                }
                _p[i] = p;
            }
            _p[0] = a; _p[N - 1] = b;
            LastShudder = shudder;
            for (int it = 0; it < 24; it++)
            {
                for (int i = 0; i < N - 1; i++)
                {
                    var d = _p[i + 1] - _p[i]; float len = d.magnitude;
                    if (len < 1e-5f) continue;
                    float diff = (len - seg) / len;
                    if (diff < 0 && straight < length) diff *= 0.2f;   // slack hoses bunch only a little
                    var c = d * 0.5f * diff;
                    if (i > 0) _p[i] += c;
                    if (i + 1 < N - 1) _p[i + 1] -= c;
                }
                for (int i = 1; i < N - 1; i++)
                {
                    var p = _p[i];
                    if (L.OnFloatRect(p, 0.0f) && p.y < floatY + _r && p.y > floatY - 0.6f) p.y = floatY + _r;
                    float bed = HarbourBuilder.Bed(p.x, p.z) + _r;
                    if (p.y < bed) p.y = bed;
                    _p[i] = p;
                }
                _p[0] = a; _p[N - 1] = b;
            }
            if (straight >= length) for (int i = 0; i < N; i++) _p[i] = Vector3.Lerp(a, b, i / (N - 1f));
            float m = 0; for (int i = 1; i < N - 1; i++) m += (_p[i] - _o[i]).magnitude;
            Motion = Mathf.Lerp(Motion, m / (N - 2) / dt, 0.2f);
            Build();
        }

        void Build()
        {
            Vector3 up = Vector3.up;
            for (int i = 0; i < N; i++)
            {
                var fwd = (i < N - 1 ? _p[i + 1] - _p[i] : _p[i] - _p[i - 1]).normalized;
                if (fwd.sqrMagnitude < 0.5f) fwd = Vector3.forward;
                var side = Vector3.Cross(fwd, Mathf.Abs(Vector3.Dot(fwd, up)) > 0.95f ? Vector3.right : up).normalized;
                var up2 = Vector3.Cross(side, fwd);
                for (int s = 0; s <= Sides; s++)
                {
                    float an = s * Mathf.PI * 2 / Sides;
                    var n = side * Mathf.Cos(an) + up2 * Mathf.Sin(an);
                    _v[i * (Sides + 1) + s] = _p[i] + n * _r;
                    _n[i * (Sides + 1) + s] = n;
                }
            }
            _mesh.vertices = _v; _mesh.normals = _n; _mesh.RecalculateBounds();
        }
    }
}
