using System;
using SLA.Sim;
using SLA.World;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace SLA.Game
{
    public sealed class MarineLife : MonoBehaviour
    {
        const string ResourcePath = "SLA/LocalMarine/";
        readonly Swimmer[] _fish = new Swimmer[18];
        Swimmer _shark;
        PlayableGraph _animation;

        sealed class Swimmer
        {
            public Transform Root;
            public AnimationClipPlayable Clip;
            public float Duration;

            public void Pose(Vector3 position, Vector3 heading, float time)
            {
                if (!Root) return;
                Root.gameObject.SetActive(true);
                Root.SetPositionAndRotation(position, Quaternion.LookRotation(heading));
                if (Clip.IsValid()) Clip.SetTime(Mathf.Repeat(time, Duration));
            }
        }

        void Start()
        {
            _animation = PlayableGraph.Create("Marine swim loops");
            _animation.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            for (int species = 0; species < 3; species++)
            {
                string path = ResourcePath + "Fish" + (species + 1);
                for (int i = 0; i < 6; i++)
                    _fish[species * 6 + i] = Spawn(path, .5f + i * .06f);
            }
            _shark = Spawn(ResourcePath + "Shark", 3.8f);
            _animation.Play();
        }

        Swimmer Spawn(string path, float length)
        {
            var model = Resources.Load<GameObject>(path);
            if (!model) return null;
            var root = new GameObject(model.name + " swimmer").transform;
            root.SetParent(transform, false);
            var body = Instantiate(model, root, false);
            var renderers = body.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) { Destroy(root.gameObject); return null; }
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            bool alongX = bounds.size.x > bounds.size.z;
            body.transform.localRotation = alongX ? Quaternion.Euler(0, -90, 0) : Quaternion.identity;
            body.transform.localScale *= length / Mathf.Max(.001f, Mathf.Max(bounds.size.x, bounds.size.z));
            body.transform.localPosition = -body.transform.TransformVector(bounds.center - body.transform.position);
            var swimmer = new Swimmer { Root = root };
            foreach (var asset in Resources.LoadAll<AnimationClip>(path))
            {
                if (asset.name.StartsWith("__", StringComparison.Ordinal) || asset.length <= 0) continue;
                var legacy = body.GetComponent<Animation>();
                if (legacy) legacy.enabled = false;
                var animator = body.GetComponent<Animator>() ?? body.AddComponent<Animator>();
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                swimmer.Clip = AnimationClipPlayable.Create(_animation, asset);
                swimmer.Clip.SetSpeed(0);
                swimmer.Duration = asset.length;
                AnimationPlayableOutput.Create(_animation, model.name, animator).SetSourcePlayable(swimmer.Clip);
                break;
            }
            return swimmer;
        }

        public static float SharkAge(Tuning tuning, in SLA.Net.WorldWire world)
        {
            if (!Startup.AtSea(world)) return -1;
            int seed = world.Startup.DriftSeed;
            float sinceDeparture = (float)(world.SimTime - world.Startup.DepartedAt);
            float cycle = tuning.sharkInterval;
            int pass = Mathf.FloorToInt(sinceDeparture / cycle);
            float start = new System.Random(unchecked(seed + pass * 7919)).Next(25, Mathf.Max(26, (int)cycle - 24));
            float age = Mathf.Repeat(sinceDeparture, cycle) - start;
            return age >= 0 && age < 20 ? age : -1;
        }

        void LateUpdate()
        {
            var game = SlaGame.I;
            if (!game || !game.Playing || !_animation.IsValid()) return;
            var ocean = Look.I.Ocean;
            float t = ocean.Time;
            for (int i = 0; i < _fish.Length; i++)
            {
                var fish = _fish[i];
                if (fish == null) continue;
                int school = i / 6;
                float phase = t * (.22f + school * .026f) + school * 2.1f + i % 6 * .16f;
                float radius = 3.9f + school * .8f + i % 3 * .28f;
                var at = new Vector3(Mathf.Cos(phase) * radius, 0, Mathf.Sin(phase) * radius + 5.2f);
                float water = ocean.HeightAt(at.x, at.z);
                at.y = water - (1.05f + school * .37f + .2f * Mathf.Sin(2 * phase + i));
                if (at.y < game.H.Ground(at.x, at.z) + .28f) { fish.Root.gameObject.SetActive(false); continue; }
                fish.Pose(at, new Vector3(-Mathf.Sin(phase), 0, Mathf.Cos(phase)), t + i * .21f);
            }
            if (_shark != null)
            {
                float age = SharkAge(game.T, game.W);
                if (age < 0) _shark.Root.gameObject.SetActive(false);
                else
                {
                    float side = (game.W.Startup.DriftSeed & 1) == 0 ? 1 : -1;
                    float theta = (age / 20f - .5f) * 2.6f;
                    var at = new Vector3(side * (6 + 13 * (1 - Mathf.Cos(theta))), 0, 15 * Mathf.Sin(theta));
                    at.y = ocean.HeightAt(at.x, at.z) - .95f - Mathf.Abs(theta) * 1.65f;
                    _shark.Pose(at, new Vector3(side * 13 * Mathf.Sin(theta), 0, 15 * Mathf.Cos(theta)), t);
                }
            }
            _animation.Evaluate(0);
        }

        void OnDestroy() { if (_animation.IsValid()) _animation.Destroy(); }
    }
}
