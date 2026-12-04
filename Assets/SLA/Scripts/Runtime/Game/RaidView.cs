using SLA.Audio;
using SLA.Net;
using SLA.Sim;
using SLA.Water;
using SLA.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace SLA.Game
{
    [DefaultExecutionOrder(30)]
    public sealed class RaidView : MonoBehaviour
    {
        SlaGame _game;
        Transform _boat;
        readonly FounderActor[] _raiders = new FounderActor[Raid.EnemyCount];
        readonly Transform[] _actors = new Transform[Raid.EnemyCount], _drops = new Transform[Raid.EnemyCount];
        readonly Transform[] _hand = new Transform[5];
        readonly LineRenderer[] _tracers = new LineRenderer[10];
        readonly float[] _endAt = new float[10];
        Material _rifleTracer, _flareTracer;
        Interactable _hull;
        int _trace;
        float _wakeAt;

        static readonly string[] HandModels = { null, "RaidWrench", "RaidFlare", "RaidBandage", "RaidRifle" };

        public void Build(SlaGame game)
        {
            _game = game;
            _boat = HarbourBuilder.Prop("RaidLaunch", transform, Vector3.zero, 0, g =>
            {
                HarbourBuilder.Box(g, "Launch hull", Vector3.up * .15f, new Vector3(2.15f, .52f, 5.85f), Pal.SteelDark, false);
                HarbourBuilder.Box(g, "Console", new Vector3(0, .66f, .52f), new Vector3(.56f, .5f, .52f), Pal.Cream, false);
            });
            for (int i = 0; i < _actors.Length; i++)
            {
                var founder = FounderActor.Spawn(transform, 8027 + i, "Raider");
                _raiders[i] = founder;
                if (founder)
                {
                    var outfit = Wardrobe.DefaultOutfit;
                    outfit.Body = i == 0 ? new Color32(143, 98, 70, 255) : new Color32(108, 76, 62, 255);
                    outfit.Polo = i == 0 ? new Color32(108, 34, 39, 255) : new Color32(66, 74, 83, 255);
                    founder.SetOutfit(outfit);
                    _actors[i] = founder.transform;
                }
                else
                {
                    var standIn = new GameObject("Raider stand-in").transform;
                    standIn.SetParent(transform, false);
                    HarbourBuilder.Box(standIn, "Body", Vector3.up * .86f, new Vector3(.48f, 1.2f, .28f), Pal.Red, false);
                    HarbourBuilder.Box(standIn, "Head", Vector3.up * 1.56f, new Vector3(.26f, .30f, .25f), Pal.Cream, false);
                    _actors[i] = standIn;
                }
                HarbourBuilder.Prop("RaidRifle", _actors[i], new Vector3(.25f, 1.08f, .49f), 0, RifleStandIn);
                _drops[i] = HarbourBuilder.Prop("RaidRifle", transform, Vector3.zero, 0, RifleStandIn);
                HarbourBuilder.MakeInteract(_drops[i], Interactable.K.RaidLoot, i, Vector3.up * .08f, new Vector3(.72f, .6f, 1.28f));
                _actors[i].gameObject.SetActive(false);
                _drops[i].gameObject.SetActive(false);
            }
            _boat.gameObject.SetActive(false);
            _hull = HarbourBuilder.MakeInteract(_game.H.Winch, Interactable.K.RaidHull, 0, Vector3.down * .26f, new Vector3(.92f, 1.27f, .8f));

            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            _rifleTracer = new Material(shader) { color = new Color(1f, .86f, .56f) };
            _flareTracer = new Material(shader) { color = new Color(1f, .23f, .065f) };
            for (int i = 0; i < _tracers.Length; i++)
            {
                var obj = new GameObject("Shot trail");
                obj.transform.SetParent(transform, false);
                var trail = obj.AddComponent<LineRenderer>();
                trail.positionCount = 2;
                trail.shadowCastingMode = ShadowCastingMode.Off;
                trail.receiveShadows = false;
                trail.enabled = false;
                _tracers[i] = trail;
            }
        }

        static void RifleStandIn(Transform root) =>
            HarbourBuilder.Box(root, "Rifle", Vector3.zero, new Vector3(.10f, .14f, .85f), Pal.SteelDark, false);

        public void Shot(in MEvent ev)
        {
            bool flare = ev.A == (int)RaidTool.Flare;
            int i = _trace++ % _tracers.Length;
            var trail = _tracers[i];
            var toward = (ev.End - ev.Pos).normalized;
            trail.sharedMaterial = flare ? _flareTracer : _rifleTracer;
            trail.startWidth = flare ? .08f : .024f;
            trail.endWidth = flare ? .042f : .009f;
            trail.SetPosition(0, ev.Pos + toward * .45f);
            trail.SetPosition(1, ev.End);
            trail.enabled = true;
            _endAt[i] = Time.unscaledTime + (flare ? .27f : .065f);
            Synth.Play(flare ? "raid-flare" : "raid-shot", ev.Pos, flare ? .66f : .62f);
        }

        void LateUpdate()
        {
            for (int i = 0; i < _tracers.Length; i++)
                if (_tracers[i].enabled && Time.unscaledTime >= _endAt[i]) _tracers[i].enabled = false;
            var w = _game.W;
            bool atSea = _game.Playing && Startup.AtSea(w);
            var raid = w.Raid;
            bool boat = atSea && raid.Phase != RaidPhase.Quiet;
            _boat.gameObject.SetActive(boat);
            for (int i = 0; i < _actors.Length; i++)
            {
                bool alive = boat && raid.Raiders != null && raid.Raiders[i].Health > 0;
                _actors[i].gameObject.SetActive(alive);
                bool dropped = atSea && raid.Raiders != null && raid.Raiders[i].Dropped;
                _drops[i].gameObject.SetActive(dropped);
                if (dropped)
                {
                    var at = raid.Raiders[i].Drop;
                    _drops[i].SetPositionAndRotation(new Vector3(at.x, Wave(at, w.Sea) + .13f, at.y),
                        Quaternion.Euler(Mathf.Sin(Time.time * 2f + i) * 9f, i * 119f + Time.time * 6f, 74f));
                }
            }
            _hull.gameObject.SetActive(atSea && raid.HullDamage > 0);
            if (boat)
            {
                float surface = Wave(raid.Boat, w.Sea);
                float sink = raid.Sinking ? (4f - raid.Seconds) * .85f : 0f;
                _boat.SetPositionAndRotation(new Vector3(raid.Boat.x, surface - sink, raid.Boat.y),
                    Quaternion.Euler(Mathf.Sin(Time.time * 1.8f) * 2.7f + sink * 5, raid.Yaw, Mathf.Sin(Time.time * 2.2f) * 3f + sink * 7));
                for (int i = 0; i < _actors.Length; i++)
                {
                    if (!_actors[i].gameObject.activeSelf) continue;
                    var feet = Raid.EnemyFeet(w, i, surface);
                    _actors[i].SetPositionAndRotation(feet, Quaternion.LookRotation(new Vector3(-feet.x, 0, -feet.z)));
                    if (!_raiders[i]) continue;
                    _raiders[i].Holding = true;
                    _raiders[i].AimPitch = 1.5f;
                    _raiders[i].Tick(Time.deltaTime);
                }
                if (!raid.Sinking && raid.Phase != RaidPhase.Attacking && Time.time >= _wakeAt)
                {
                    _wakeAt = Time.time + .22f;
                    var stern = _boat.position - _boat.forward * 2.75f;
                    WaterDisturbances.Ring(stern, .66f, .025f, 2.1f, .32f, 2f);
                }
            }
            UpdateHands(atSea);
        }

        void UpdateHands(bool atSea)
        {
            if (!_game.Player) return;
            var current = atSea && !_game.UiOpen && !JetSki.Riding(_game.W, _game.Me) ? _game.Player.SelectedTool : RaidTool.None;
            for (int i = 1; i < _hand.Length; i++)
            {
                bool visible = (int)current == i;
                if (!_hand[i] && visible)
                {
                    _hand[i] = HarbourBuilder.Prop(HandModels[i], _game.Player.Cam.transform, new Vector3(.34f, -.34f, .62f),
                        -6f, g => HarbourBuilder.Box(g, "Held tool", Vector3.zero, new Vector3(.075f, .10f, .25f), Pal.Galv, false));
                    foreach (var renderer in _hand[i].GetComponentsInChildren<Renderer>())
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                }
                if (_hand[i]) _hand[i].gameObject.SetActive(visible);
            }
        }

        static float Wave(Vector2 at, float sea) =>
            Look.I && Look.I.Ocean ? Look.I.Ocean.HeightAt(at.x, at.y) : sea;

        void OnDestroy()
        {
            if (_rifleTracer) Destroy(_rifleTracer);
            if (_flareTracer) Destroy(_flareTracer);
        }
    }
}
