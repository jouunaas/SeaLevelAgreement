using SLA.Net;
using SLA.Sim;
using SLA.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace SLA.Game
{
    public sealed partial class Views
    {
        static readonly int HeatStrength = Shader.PropertyToID("_Strength");
        readonly GameObject[] _hotWaterFish = new GameObject[5];
        readonly float[] _fishAges = new float[5];
        readonly Vector3[] _fishStarts = new Vector3[5];
        readonly float[] _fishYaws = new float[5];
        readonly System.Random _fishRandom = new();
        ParticleSystem _waterMist;
        Material _heatMaterial;
        Mesh _heatQuad;
        Transform _towerShimmer, _rackShimmer;
        float _exhaust, _nextFish;

        void BuildCoolingEffects()
        {
            _waterMist = Steam(transform, "Cooling outflow mist");
            _waterMist.transform.rotation = Quaternion.LookRotation(new Vector3(1f, .22f, .35f));
            var mist = _waterMist.main;
            mist.startLifetime = new ParticleSystem.MinMaxCurve(3.2f, 5.2f);
            mist.startSpeed = new ParticleSystem.MinMaxCurve(.12f, .38f);
            mist.startSize = new ParticleSystem.MinMaxCurve(.66f, 1.16f);
            mist.startColor = new Color(.90f, .95f, .97f, .48f);
            mist.gravityModifier = 0;
            var mistShape = _waterMist.shape;
            mistShape.radius = .56f;
            mistShape.angle = 22f;
            var drift = _waterMist.velocityOverLifetime;
            drift.x = new ParticleSystem.MinMaxCurve(.30f);
            drift.y = new ParticleSystem.MinMaxCurve(.13f);
            drift.z = new ParticleSystem.MinMaxCurve(.16f);

            var shader = Shader.Find("SLA/HeatShimmer");
            if (shader)
            {
                _heatMaterial = new Material(shader);
                _heatQuad = new Mesh { name = "Heat shimmer billboard" };
                _heatQuad.vertices = new[] { new Vector3(-.5f, 0), new Vector3(.5f, 0), new Vector3(-.5f, 1), new Vector3(.5f, 1) };
                _heatQuad.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
                _heatQuad.triangles = new[] { 0, 2, 1, 1, 2, 3 };
                // The shader turns the quad to face the camera, so bounds cover its full rotation.
                _heatQuad.bounds = new Bounds(Vector3.up * .5f, new Vector3(1, 1, 4));
                _towerShimmer = MakeShimmer("Tower heat shimmer", new Vector3(3.6f, 3.2f, 1));
                _rackShimmer = MakeShimmer("Rack heat shimmer", new Vector3(2.1f, 1.6f, 1));
            }

            for (int i = 0; i < _hotWaterFish.Length; i++)
            {
                var fish = PropLibrary.Spawn("HotWaterFish", transform);
                if (!fish) break;
                fish.SetActive(false);
                _hotWaterFish[i] = fish;
            }
        }

        Transform MakeShimmer(string label, Vector3 size)
        {
            var obj = new GameObject(label);
            obj.transform.SetParent(transform, false);
            obj.transform.localScale = size;
            obj.AddComponent<MeshFilter>().sharedMesh = _heatQuad;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _heatMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            obj.SetActive(false);
            return obj.transform;
        }

        internal static float CoolingExhaust(Tuning tuning, in WorldWire world)
        {
            if (!Startup.Plant(world)) return 0;
            float used = Mathf.Min(world.Heat, world.Cooling);
            float heavyCooling = Mathf.InverseLerp(tuning.pumpStarterRated * .75f,
                tuning.pumpStarterRated + tuning.pumpHeavyRated, used);
            if (!DataCenter.Online(tuning, world) || !DataCenter.Placed(world, HardwareKind.ExtraServer))
                return heavyCooling;

            float publicHeat = tuning.rackHeat * tuning.publicRackLoad * (1f + tuning.extraServerCapacity);
            float fullService = Mathf.InverseLerp(publicHeat * .6f, publicHeat, used);
            return Mathf.Max(fullService, heavyCooling);
        }

        void UpdateCoolingEffects(in WorldWire world, float dt)
        {
            _exhaust = Mathf.MoveTowards(_exhaust, CoolingExhaust(G.T, world), dt * .24f);
            var outflow = new Vector3(G.L.FloatHalfX + .70f, world.Sea, G.L.Tower.y + .75f);
            bool wet = WetOutflow(outflow, world.Sea);
            var emission = _waterMist.emission;
            emission.rateOverTime = wet && _exhaust > .02f ? _exhaust * 19f : 0f;
            if (wet)
            {
                outflow.y = WaterHeight(outflow, world.Sea) + .13f;
                _waterMist.transform.position = outflow;
            }

            if (_towerShimmer)
            {
                bool visible = _exhaust > .02f && Startup.Plant(world);
                _towerShimmer.gameObject.SetActive(visible);
                _rackShimmer.gameObject.SetActive(visible);
                if (visible)
                {
                    _heatMaterial.SetFloat(HeatStrength, _exhaust);
                    _towerShimmer.position = _steamAt.position + Vector3.up * .08f;
                    var rack = DataCenter.Placed(world, HardwareKind.Rack)
                        ? DataCenter.Position(G.L, world, HardwareKind.Rack) : H.Racks[1].position;
                    _rackShimmer.position = rack + Vector3.up * 1.25f;
                }
            }
            UpdateHotWaterFish(outflow, world.Sea, wet, dt);
        }

        void UpdateHotWaterFish(Vector3 outflow, float sea, bool wet, float dt)
        {
            _nextFish -= dt;
            if (wet && _exhaust > .64f && _nextFish <= 0f)
            {
                for (int i = 0; i < _hotWaterFish.Length; i++)
                {
                    var fish = _hotWaterFish[i];
                    if (!fish || fish.activeSelf) continue;
                    _fishStarts[i] = outflow + new Vector3(FishRange(.24f, 1.05f), 0, FishRange(-.8f, .8f));
                    _fishYaws[i] = FishRange(0f, 360f);
                    _fishAges[i] = 0f;
                    _nextFish = FishRange(3.8f, 6.2f);
                    fish.SetActive(true);
                    break;
                }
            }

            for (int i = 0; i < _hotWaterFish.Length; i++)
            {
                var fish = _hotWaterFish[i];
                if (!fish || !fish.activeSelf) continue;
                float age = _fishAges[i] += dt;
                var at = _fishStarts[i] + new Vector3(.25f * age, 0, .13f * age + Mathf.Sin(age + i) * .18f);
                if (age >= 21f || !WetOutflow(at, sea))
                {
                    fish.SetActive(false);
                    continue;
                }
                float floatUp = Mathf.SmoothStep(0f, 1f, age / 1.5f);
                float sink = Mathf.SmoothStep(0f, 1f, (age - 17f) / 4f);
                at.y = WaterHeight(at, sea) - .11f - .23f * (1f - floatUp + sink);
                fish.transform.SetPositionAndRotation(at,
                    Quaternion.Euler(Mathf.Sin(age * 1.7f + i) * 7f, _fishYaws[i] + age * 3f, Mathf.Sin(age * 2f + i) * 8f));
            }
        }

        float FishRange(float low, float high) => Mathf.Lerp(low, high, (float)_fishRandom.NextDouble());

        bool WetOutflow(Vector3 at, float sea) =>
            H.Ground(at.x, at.z) < sea - .22f && !SLA.Water.Ocean.InDry(at);

        static float WaterHeight(Vector3 at, float sea) =>
            Look.I && Look.I.Ocean ? Look.I.Ocean.HeightAt(at.x, at.z) : sea;

        void OnDestroy()
        {
            if (_steamMaterial) Destroy(_steamMaterial);
            if (_heatMaterial) Destroy(_heatMaterial);
            if (_heatQuad) Destroy(_heatQuad);
        }
    }
}
