using SLA.Net;
using SLA.Sim;
using SLA.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace SLA.Game
{
    [DefaultExecutionOrder(30)]
    public sealed class DataCenterViews : MonoBehaviour
    {
        static readonly string[] Models = { "Workbench", "Workstation", "ServerCabinet", "ServerModule", "ServerModule", "StarterLaptop" };
        static readonly string[] DriftModels = { "DriftPlanks", "DriftTape", "DriftGpu" };
        static readonly int Tint = Shader.PropertyToID("_Tint");
        readonly Transform[] _props = new Transform[DataCenter.Count], _ghosts = new Transform[DataCenter.Count];
        readonly Collider[][] _solids = new Collider[DataCenter.Count][];
        readonly Transform[] _rotors = new Transform[4];
        readonly LineRenderer[] _coolant = new LineRenderer[2];
        readonly Collider[] _overlaps = new Collider[16];
        readonly Transform[] _drift = new Transform[Startup.DriftSlots];
        readonly GameObject[,] _driftModels = new GameObject[Startup.DriftSlots, DriftModels.Length];
        SlaGame _game;
        Transform _drone, _crate, _promptSource, _pcNetwork, _rackNetwork, _rackCoolant;
        LineRenderer _network;
        Material _ghostMat, _dustMat;
        ParticleSystem _dust, _splinters;
        Mesh _shardMesh;
        int _preview = -1;

        public void Build(SlaGame game)
        {
            _game = game;
            _ghostMat = new Material(Shader.Find("SLA/PlacementGhost"));
            for (int i = 0; i < Models.Length; i++)
            {
                var kind = (HardwareKind)i;
                _props[i] = Make(kind, game.H.Float);
                _ghosts[i] = Make(kind, transform);
                _solids[i] = _props[i].GetComponentsInChildren<Collider>();
                var size = DataCenter.Size(kind);
                HarbourBuilder.MakeInteract(_props[i], Interactable.K.Hardware, i, Vector3.up * size.y * .5f, size + Vector3.one * .08f);
                foreach (var collider in _ghosts[i].GetComponentsInChildren<Collider>()) collider.enabled = false;
                foreach (var renderer in _ghosts[i].GetComponentsInChildren<Renderer>())
                {
                    var materials = new Material[renderer.sharedMaterials.Length];
                    for (int m = 0; m < materials.Length; m++) materials[m] = _ghostMat;
                    renderer.sharedMaterials = materials;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                }
                _props[i].gameObject.SetActive(false);
                _ghosts[i].gameObject.SetActive(false);
            }

            _promptSource = PropLibrary.Socket(_props[(int)HardwareKind.Computer], "Prompt");
            _pcNetwork = PropLibrary.Socket(_props[(int)HardwareKind.Computer], "Network");
            _rackNetwork = PropLibrary.Socket(_props[(int)HardwareKind.Rack], "Network");
            _rackCoolant = PropLibrary.Socket(_props[(int)HardwareKind.Rack], "Coolant");
            _drone = HarbourBuilder.Prop("DeliveryDrone", transform, Vector3.zero, 0, root =>
                HarbourBuilder.Box(root, "Drone body", Vector3.zero, new Vector3(.82f, .20f, .84f), Pal.Interact, false, null, true));
            for (int i = 0; i < _rotors.Length; i++) _rotors[i] = PropLibrary.Find(_drone, "Rotor_" + (i + 1));
            _crate = HarbourBuilder.Prop("Crate", transform, Vector3.zero, 0, root =>
                HarbourBuilder.Box(root, "Parcel", new Vector3(0, .45f, 0), new Vector3(1.2f, .9f, 1.2f), Pal.Timber, false, null, true));
            _crate.localScale = Vector3.one * .67f;
            foreach (var c in _crate.GetComponentsInChildren<Collider>()) c.enabled = false;
            _drone.gameObject.SetActive(false);
            _crate.gameObject.SetActive(false);
            _coolant[0] = Cable("Coolant supply", Pal.Get(Pal.HoseBlue), .055f);
            _coolant[1] = Cable("Hot return", Pal.Get(Pal.Red), .055f);
            _network = Cable("Workstation network cable", Pal.Get(Pal.Rubber), .027f);
            BuildImpact();
            BuildDrift();
        }

        void BuildDrift()
        {
            for (int i = 0; i < _drift.Length; i++)
            {
                var root = new GameObject("Floating salvage").transform;
                root.SetParent(transform, false);
                _drift[i] = root;
                for (int j = 0; j < DriftModels.Length; j++)
                {
                    var model = HarbourBuilder.Prop(DriftModels[j], root, Vector3.zero, 0, g =>
                        HarbourBuilder.Box(g, "Salvage float", Vector3.up * .10f, new Vector3(.68f, .20f, .47f), Pal.Interact, false, null, true));
                    foreach (var collider in model.GetComponentsInChildren<Collider>()) collider.enabled = false;
                    _driftModels[i, j] = model.gameObject;
                }
                HarbourBuilder.MakeInteract(root, Interactable.K.Drift, i, Vector3.up * .1f, new Vector3(.9f, .45f, .62f));
                root.gameObject.SetActive(false);
            }
        }

        static Transform Make(HardwareKind kind, Transform parent)
        {
            return HarbourBuilder.Prop(Models[(int)kind], parent, Vector3.zero, 0, root =>
            {
                var size = DataCenter.Size(kind);
                HarbourBuilder.Box(root, DataCenter.Name(kind), Vector3.up * size.y * .5f, size, Pal.SteelDark, true, null, true);
            });
        }

        LineRenderer Cable(string label, Material material, float width)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform);
            line.sharedMaterial = material;
            line.generateLightingData = true;
            line.widthMultiplier = width;
            line.positionCount = 4;
            line.numCornerVertices = 4;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.enabled = false;
            return line;
        }

        void SetCable(LineRenderer line, Vector3 from, Vector3 to, float y)
        {
            var deck = _game.H.Float;
            Vector3 a = deck.InverseTransformPoint(from), b = deck.InverseTransformPoint(to);
            a.y = b.y = y - _game.W.FloatY;
            line.SetPosition(0, from);
            line.SetPosition(1, deck.TransformPoint(a));
            line.SetPosition(2, deck.TransformPoint(b));
            line.SetPosition(3, to);
        }

        public Vector3 PromptSource
        {
            get
            {
                var pc = _props[(int)HardwareKind.Computer];
                return _promptSource ? _promptSource.position : pc.position + Vector3.up * .5f;
            }
        }

        public void Preview(HardwareKind kind, Vector3 at, int turns, bool valid)
        {
            int i = (int)kind;
            if (_preview != i) { HidePreview(); _preview = i; }
            _ghostMat.SetColor(Tint, valid ? new Color(.16f, 1f, .41f, .48f) : new Color(1f, .20f, .15f, .5f));
            _ghosts[i].SetPositionAndRotation(DeckPoint(at + Vector3.up * .008f), _game.H.Float.rotation * DataCenter.Rotation(turns));
            _ghosts[i].gameObject.SetActive(true);
        }

        public void HidePreview()
        {
            if (_preview < 0) return;
            _ghosts[_preview].gameObject.SetActive(false);
            _preview = -1;
        }

        // Hardware positions on the wire use the level deck. Collision tests and rendering use the moving deck.
        Vector3 DeckPoint(Vector3 at) => _game.H.Float.TransformPoint(at - Vector3.up * _game.W.FloatY);
        public bool PlacementBlocked(HardwareKind kind, Vector3 at, int turns)
        {
            var size = DataCenter.Size(kind);
            int count = Physics.OverlapBoxNonAlloc(DeckPoint(at + Vector3.up * (size.y * .5f + .035f)), size * .5f,
                _overlaps, _game.H.Float.rotation * DataCenter.Rotation(turns), ~(1 << 2), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!_game.H.IsDeck(_overlaps[i])) return true;
            return false;
        }

        public bool PlacementOccluded(Vector3 eye, Vector3 end) =>
            Physics.Linecast(eye, DeckPoint(end), out var hit, ~(1 << 2), QueryTriggerInteraction.Ignore) && !_game.H.IsDeck(hit.collider);

        void LateUpdate()
        {
            if (!_game || !_game.Playing || _game.W.Hardware == null) return;
            var w = _game.W;
            for (int i = 0; i < _props.Length; i++)
                UpdateProp(w, (HardwareKind)i, w.Hardware[i]);
            UpdateDrone(w.DeliveryFlight, w.FloatY);
            UpdateConnections(w);
            UpdateDrift(w);
            for (int i = 0; i < _game.H.Wings.Length; i++)
            {
                bool expanded = Startup.HasWing(w, i);
                _game.H.Wings[i].gameObject.SetActive(expanded);
                _game.H.WingGates[i].gameObject.SetActive(!expanded);
                _game.H.WingLatches[i].gameObject.SetActive(Startup.AtSea(w) && !expanded);
            }
        }

        void UpdateDrift(in WorldWire w)
        {
            for (int i = 0; i < _drift.Length; i++)
            {
                var item = w.Startup.Enabled ? w.Startup.Drift[i] : default;
                _drift[i].gameObject.SetActive(item.Kind != DriftKind.None);
                if (item.Kind == DriftKind.None) continue;
                for (int model = 0; model < DriftModels.Length; model++)
                    _driftModels[i, model].SetActive(model + 1 == (int)item.Kind);
                var p = item.Position;
                float height = Look.I && Look.I.Ocean ? Look.I.Ocean.HeightAt(p.x, p.y) : w.Sea;
                _drift[i].SetPositionAndRotation(new Vector3(p.x, height - .04f, p.y),
                    Quaternion.Euler(0, item.Id * 31f + Time.time * 8f, Mathf.Sin(Time.time * 2f + i) * 5f));
            }
        }

        void UpdateProp(in WorldWire w, HardwareKind kind, HardwareWire item)
        {
            int i = (int)kind;
            var prop = _props[i];
            var support = DataCenter.Support(kind);
            bool installed = item.State == HardwareState.Placed && (support == HardwareKind.Count || DataCenter.Placed(w, support));
            bool solid = item.State == HardwareState.Delivered || installed;
            bool visible = solid;
            if (solid)
            {
                int turns = installed ? (support == HardwareKind.Count ? item.Turns : w.Hardware[(int)support].Turns) : 0;
                prop.SetLocalPositionAndRotation(DataCenter.Position(_game.L, w, kind) - Vector3.up * w.FloatY, DataCenter.Rotation(turns));
            }
            else if (item.State == HardwareState.Held && item.Selected && item.Holder != _game.Me)
            {
                foreach (var player in w.Players)
                {
                    if (player.Id != item.Holder) continue;
                    var rot = Quaternion.Euler(0, player.Yaw, 0);
                    prop.SetPositionAndRotation(player.Pos + Vector3.up * .42f + rot * Vector3.forward * .9f, rot);
                    visible = true;
                    break;
                }
            }
            foreach (var collider in _solids[i]) collider.enabled = solid;
            prop.gameObject.SetActive(visible);
        }

        void UpdateDrone(float t, float deckY)
        {
            _drone.gameObject.SetActive(t > 0);
            _crate.gameObject.SetActive(t > 0 && t < DataCenter.DeliveryImpact);
            if (t <= 0) return;
            var land = DeckPoint(_game.L.OnFloat(_game.L.DronePad, deckY));
            var hover = land + Vector3.up * 3.65f;
            float flightIn = Mathf.SmoothStep(0, 1, t / DataCenter.DeliveryRelease);
            float flightOut = Mathf.SmoothStep(0, 1, (t - DataCenter.DeliveryRelease) / (DataCenter.DeliveryEnd - DataCenter.DeliveryRelease));
            var approach = new Vector3(-15, 5, 11) * (1 - flightIn);
            var exit = new Vector3(16, 8, 13) * flightOut;
            _drone.SetPositionAndRotation(hover + approach + exit,
                Quaternion.Euler(7f * (flightOut - (1 - flightIn)), 112f - 35f * flightOut, -7f * flightOut));
            for (int i = 0; i < _rotors.Length; i++)
                if (_rotors[i]) _rotors[i].localRotation = Quaternion.Euler(0, t * 1700f * (i % 2 == 0 ? 1 : -1), 0);
            if (_crate.gameObject.activeSelf)
            {
                float drop = Mathf.InverseLerp(DataCenter.DeliveryRelease, DataCenter.DeliveryImpact, t);
                var at = t < DataCenter.DeliveryRelease
                    ? _drone.position - Vector3.up * .76f
                    : Vector3.Lerp(hover - Vector3.up * .76f, land, drop * drop);
                _crate.SetPositionAndRotation(at, Quaternion.Euler(t < DataCenter.DeliveryRelease ? 0 : Mathf.Sin(drop * Mathf.PI) * 11f, 14f + drop * 23f, 0));
            }
        }

        void UpdateConnections(in WorldWire w)
        {
            bool rackPlaced = DataCenter.Placed(w, HardwareKind.Rack);
            foreach (var hose in _coolant) hose.enabled = rackPlaced && Startup.Plant(w);
            var cabinet = rackPlaced ? _props[(int)HardwareKind.Rack] : _game.H.Racks[1];
            if (rackPlaced && Startup.Plant(w))
            {
                var at = _rackCoolant ? _rackCoolant.position : cabinet.position + Vector3.up * .32f;
                for (int i = 0; i < _coolant.Length; i++)
                {
                    var valve = _game.H.Tower.position + new Vector3(-.66f, .31f + i * .11f, -.15f + i * .21f);
                    SetCable(_coolant[i], valve, at + cabinet.right * (i == 0 ? -.19f : .19f), w.FloatY + .04f + i * .035f);
                }
            }
            _network.enabled = DataCenter.Ready(w);
            if (!_network.enabled) return;
            var pc = _props[(int)HardwareKind.Computer];
            SetCable(_network, _pcNetwork ? _pcNetwork.position : pc.position,
                rackPlaced && _rackNetwork ? _rackNetwork.position : cabinet.position + Vector3.up * .22f, w.FloatY + .025f);
        }

        void BuildImpact()
        {
            var source = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _shardMesh = source.GetComponent<MeshFilter>().sharedMesh;
            Destroy(source);
            _dustMat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            _dustMat.SetFloat("_Surface", 1f);
            _dustMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _dustMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _dustMat.SetFloat("_ZWrite", 0f);
            _dustMat.SetTexture("_BaseMap", Views.SoftDot());
            _dustMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _dustMat.renderQueue = (int)RenderQueue.Transparent;
            _dust = ImpactParticles("Cardboard dust", _dustMat, false);
            _splinters = ImpactParticles("Parcel fragments", Pal.Get(Pal.TimberDark), true);
        }

        ParticleSystem ImpactParticles(string label, Material material, bool shards)
        {
            var ps = new GameObject(label).AddComponent<ParticleSystem>();
            ps.transform.SetParent(transform);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.33f, shards ? .78f : .86f);
            main.startSize = shards ? new ParticleSystem.MinMaxCurve(.035f, .10f) : new ParticleSystem.MinMaxCurve(.18f, .43f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.55f, shards ? 2.8f : 1.45f);
            main.gravityModifier = shards ? .72f : -.035f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0, 6.28f);
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Hemisphere; shape.radius = .32f;
            ps.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var color = ps.colorOverLifetime;
            if (!shards)
            {
                main.startColor = new Color(.75f, .63f, .44f, .54f);
                var fade = new Gradient();
                fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                    new[] { new GradientAlphaKey(.85f, 0), new GradientAlphaKey(0, 1) });
                color.enabled = true;
                color.color = fade;
            }
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            if (shards) { renderer.renderMode = ParticleSystemRenderMode.Mesh; renderer.mesh = _shardMesh; }
            return ps;
        }

        public void Impact(Vector3 at)
        {
            at = DeckPoint(at);
            _dust.transform.position = at + Vector3.up * .11f;
            _splinters.transform.position = at + Vector3.up * .12f;
            _dust.Play();
            _splinters.Play();
            _dust.Emit(35);
            _splinters.Emit(18);
        }

        void OnDestroy()
        {
            Destroy(_ghostMat);
            Destroy(_dustMat);
        }
    }
}
