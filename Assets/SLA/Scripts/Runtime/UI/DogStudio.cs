using System.Collections.Generic;
using SLA.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SLA.UI
{
    /// <summary>
    /// The terminal's SAMPLES: six portraits of the delivered job, rendered live from the game's dog (the forged "Dog"
    /// model when it exists, else a built one) in the contract's theme: fur, sunglasses, prop and backdrop, with
    /// authored captions. Rendered once per (job, seed) on a hidden stage, offscreen. Authored procedural content,
    /// not generated imagery.
    /// </summary>
    public static class DogStudio
    {
        const int Layer = 3, Size = 256;
        static readonly Dictionary<long, (Texture[] tex, string[] captions)> Cache = new();
        static readonly List<(int contract, int seed)> Wanted = new();

        static readonly string[][] Captions =
        {
            // dog200
            new[] { "SAMPLE 1: DOG. SUNGLASSES. AS BRIEFED.", "SAMPLE 2: SLIGHTLY TOO SMUG", "SAMPLE 3: THE CLIENT'S FAVOURITE (THEY SAID 'FINE')",
                    "SAMPLE 4: LOOKING AT A SEAGULL", "SAMPLE 5: SUNGLASSES ON UPSIDE DOWN. KEPT IT.", "SAMPLE 6: GOOD BOY, PER SPEC" },
            // beach300
            new[] { "BEACH 1: THE SEA IS NOT IN SHOT, AS REQUESTED", "BEACH 2: HAS FOUND A BALL", "BEACH 3: 'WHERE DID THE WATER GO' (CROPPED)",
                    "BEACH 4: SAND IN THE RENDER FARM", "BEACH 5: SUNSCREEN ON THE NOSE", "BEACH 6: IS THIS ONE OF OURS" },
            // skate250
            new[] { "SKATER 1: KICKFLIP (IMPLIED)", "SKATER 2: STANDING ON THE BOARD, PROUDLY", "SKATER 3: THE BOARD IS UPSIDE DOWN AGAIN",
                    "SKATER 4: HELMET? SUNGLASSES.", "SKATER 5: SPONSORED BY NOBODY", "SKATER 6: RADICAL, ACCORDING TO THE DOG" },
            // formal450
            new[] { "FORMAL 1: THE GROOM", "FORMAL 2: THE GROOM'S COUSIN, ALSO A DOG", "FORMAL 3: BOW TIE STRAIGHT ON THE NINTH TRY",
                    "FORMAL 4: CRIED DURING THE VOWS", "FORMAL 5: PLUS ONE (A DIFFERENT DOG)", "FORMAL 6: DID NOT CATCH THE BOUQUET" },
            // rush600
            new[] { "RUSH 1: RENDERED HOT. VERY HOT.", "RUSH 2: SLIGHTLY MELTED GLASSES", "RUSH 3: DONE BY LUNCH. WHOSE LUNCH?",
                    "RUSH 4: THE RACKS SMELLED OF TOAST", "RUSH 5: CLIENT TYPED 'K'", "RUSH 6: OVERCLOCKED AND UNBOTHERED" },
            // final
            new[] { "BILLBOARD 1: SIX METRES TALL", "BILLBOARD 2: THE HARBOUR'S MOST EXPENSIVE DOG", "BILLBOARD 3: VISIBLE FROM THE SEA (WHAT IS LEFT OF IT)",
                    "BILLBOARD 4: SUNDOWN EDITION", "BILLBOARD 5: A THOUSAND OF THESE", "BILLBOARD 6: WORTH IT, PROBABLY" },
        };

        struct Theme { public Color fur, fur2, glasses, back, accent; public int prop; }
        static Theme ThemeFor(int contract) => contract switch
        {
            1 => new Theme { fur = new Color(.86f, .62f, .32f), fur2 = new Color(.97f, .9f, .78f), glasses = new Color(.9f, .2f, .3f), back = new Color(.98f, .83f, .55f), accent = new Color(.2f, .6f, .9f), prop = 1 },
            2 => new Theme { fur = new Color(.25f, .22f, .2f), fur2 = new Color(.9f, .88f, .82f), glasses = new Color(.15f, .15f, .15f), back = new Color(.55f, .75f, .85f), accent = new Color(.95f, .45f, .1f), prop = 2 },
            3 => new Theme { fur = new Color(.95f, .93f, .88f), fur2 = new Color(.7f, .55f, .4f), glasses = new Color(.08f, .08f, .1f), back = new Color(.42f, .2f, .3f), accent = new Color(.85f, .1f, .2f), prop = 3 },
            4 => new Theme { fur = new Color(.6f, .4f, .22f), fur2 = new Color(.95f, .85f, .7f), glasses = new Color(1f, .5f, .05f), back = new Color(.85f, .3f, .15f), accent = new Color(1f, .85f, .2f), prop = 4 },
            5 => new Theme { fur = new Color(.95f, .75f, .35f), fur2 = new Color(1f, .95f, .85f), glasses = new Color(.05f, .05f, .05f), back = new Color(.95f, .55f, .3f), accent = new Color(1f, .82f, .3f), prop = 5 },
            _ => new Theme { fur = new Color(.82f, .6f, .35f), fur2 = new Color(.97f, .92f, .85f), glasses = new Color(.06f, .06f, .07f), back = new Color(.45f, .7f, .72f), accent = new Color(.98f, .42f, .1f), prop = 0 },
        };

        /// <summary>The six portraits and captions. Asked for from OnGUI: in a window that runs inside URP's frame, where
        /// nothing can be rendered (Capture.InFrame), so the portraits are queued for <see cref="Pump"/> (Hud.Update) and
        /// the captions show without pictures for that one frame. A hidden batch replay renders at once, as before.</summary>
        public static (Texture[] tex, string[] captions) Samples(int contract, int seed)
        {
            long key = (long)contract << 32 | (uint)seed;
            if (Cache.TryGetValue(key, out var hit)) return hit;
            var caps = Captions[Mathf.Clamp(contract, 0, Captions.Length - 1)];
            var rng = new System.Random(seed);
            var order = new List<string>(caps);
            for (int i = order.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            if (Capture.InFrame)
            {
                if (!Wanted.Contains((contract, seed))) Wanted.Add((contract, seed));
                return (null, order.ToArray());
            }
            Texture[] tex = null;
            try { tex = Render(contract, seed); } catch (System.Exception e) { Debug.LogWarning("[SLA] dog studio: " + e.Message); }
            var r = (tex, order.ToArray());
            Cache[key] = r;
            return r;
        }

        /// <summary>Render what OnGUI asked for (call from Update: outside the frame).</summary>
        public static void Pump()
        {
            if (Wanted.Count == 0 || Capture.InFrame) return;
            var w = Wanted[0]; Wanted.RemoveAt(0);
            Samples(w.contract, w.seed);
        }

        static Texture[] Render(int contract, int seed)
        {
            var th = ThemeFor(contract);
            var rng = new System.Random(seed * 31 + contract);
            var stage = new GameObject("Dog stage").transform; stage.position = new Vector3(0, -500, 0);
            var cam = new GameObject("Dog camera").AddComponent<Camera>(); cam.enabled = false;
            cam.transform.SetParent(stage, false);
            cam.clearFlags = CameraClearFlags.SolidColor; cam.cullingMask = 1 << Layer; cam.fieldOfView = 30; cam.nearClipPlane = .05f; cam.farClipPlane = 20;
            var data = cam.GetUniversalAdditionalCameraData(); data.renderPostProcessing = false; data.renderShadows = false; data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var key = new GameObject("Dog key").AddComponent<Light>(); key.type = LightType.Point; key.range = 10; key.intensity = 9; key.color = new Color(1f, .95f, .88f); key.cullingMask = 1 << Layer;
            var fill = new GameObject("Dog fill").AddComponent<Light>(); fill.type = LightType.Point; fill.range = 10; fill.intensity = 4; fill.color = new Color(.7f, .85f, 1f); fill.cullingMask = 1 << Layer;
            key.transform.SetParent(stage, false); fill.transform.SetParent(stage, false);
            key.transform.localPosition = new Vector3(1.2f, 1.6f, 1.6f); fill.transform.localPosition = new Vector3(-1.5f, 0.8f, 1.2f);
            var result = new Texture[6];
            for (int i = 0; i < 6; i++)
            {
                var dog = BuildDog(stage, th, rng, i);
                cam.backgroundColor = Color.Lerp(th.back, Color.white, (float)rng.NextDouble() * .25f);
                float yaw = (float)(rng.NextDouble() * 50 - 25);
                // framed on the forged dog (~0.65 m sitting, hat included): it filled a third of the card at 2.3 m (2026-12-02)
                cam.transform.localPosition = Quaternion.Euler(8, yaw, 0) * new Vector3(0, 0, 1.6f) + new Vector3(0, .42f, 0);
                cam.transform.LookAt(stage.position + new Vector3(0, .36f, 0));
                var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { name = "Dog sample " + i };
                cam.targetTexture = rt;
                Capture.RenderOffscreen(cam, rt);
                result[i] = rt;
                Object.DestroyImmediate(dog.gameObject);
            }
            cam.targetTexture = null;
            Object.Destroy(stage.gameObject);
            return result;
        }

        static Material M(Color c, float smooth = .3f)
        {
            var m = new Material(Pal.Shader); m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Marks", 0); m.SetFloat("_Grime", 0.1f);
            return m;
        }

        static Transform P(Transform parent, PrimitiveType t, Vector3 pos, Vector3 scale, Material m, Vector3? euler = null)
        {
            var g = GameObject.CreatePrimitive(t); Object.Destroy(g.GetComponent<Collider>());
            g.layer = Layer; g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = scale; g.transform.localRotation = Quaternion.Euler(euler ?? Vector3.zero);
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g.transform;
        }

        /// <summary>A sitting dog in sunglasses: chunky, round, a little proud. Varies per sample.</summary>
        static Transform BuildDog(Transform stage, Theme th, System.Random rng, int i)
        {
            var root = new GameObject("Dog").transform; root.SetParent(stage, false); root.gameObject.layer = Layer;
            var forged = PropLibrary.Spawn("Dog", root);
            // every sample its own coat: the theme colour pulled halfway to one of six real coat colours
            var coats = new[] { new Color(.86f, .62f, .32f), new Color(.36f, .22f, .14f), new Color(.12f, .11f, .11f), new Color(.95f, .9f, .8f), new Color(.55f, .55f, .58f), new Color(.72f, .36f, .16f) };
            Color fur = Color.Lerp(th.fur, coats[rng.Next(coats.Length)], .55f);
            var mFur = M(fur, .15f); var mFur2 = M(th.fur2, .15f); var mNose = M(new Color(.06f, .05f, .05f), .6f);
            var mGlass = M(th.glasses, .9f); var mAcc = M(th.accent, .4f);
            if (forged)
            {
                foreach (var t in forged.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
                foreach (var r in forged.GetComponentsInChildren<Renderer>())
                {
                    var mats = r.sharedMaterials;
                    for (int k = 0; k < mats.Length; k++)
                        mats[k] = mats[k] && mats[k].name.StartsWith("SLA_Fur") ? (mats[k].name.Contains("Light") ? mFur2 : mFur)
                                : mats[k] && mats[k].name.StartsWith("SLA_Lens") ? mGlass
                                : mats[k] && mats[k].name.StartsWith("SLA_Accent") ? mAcc : mats[k];
                    r.sharedMaterials = mats;
                }
                // one accessory per theme (forge_dog.py OPTIONAL); the portraits used to show all five at once
                string keep = th.prop switch { 1 => "Prop_Ball", 2 => "Prop_Skate", 3 => "Bowtie", 4 => "Hat_Beach", 5 => "Hat_Formal", _ => "" };
                foreach (var opt in new[] { "Bowtie", "Hat_Beach", "Hat_Formal", "Prop_Skate", "Prop_Ball" })
                {
                    var o = PropLibrary.Find(forged.transform, opt);
                    if (o) o.gameObject.SetActive(opt == keep);
                }
                // and a little individuality: head tilt, size
                var fh = PropLibrary.Find(forged.transform, "Head");
                if (fh) fh.localRotation *= Quaternion.Euler(0, (float)(rng.NextDouble() * 20 - 10), (float)(rng.NextDouble() * 16 - 8));
                forged.transform.localScale = Vector3.one * (0.9f + (float)rng.NextDouble() * 0.2f);
            }
            else
            {
                float tilt = (float)(rng.NextDouble() * 16 - 8);
                P(root, PrimitiveType.Sphere, new Vector3(0, .32f, -.05f), new Vector3(.5f, .55f, .55f), mFur);                    // body
                P(root, PrimitiveType.Sphere, new Vector3(0, .3f, .12f), new Vector3(.32f, .4f, .3f), mFur2);                      // chest
                foreach (int s in new[] { -1, 1 })
                {
                    P(root, PrimitiveType.Capsule, new Vector3(s * .1f, .12f, .16f), new Vector3(.1f, .13f, .1f), mFur);            // front legs
                    P(root, PrimitiveType.Sphere, new Vector3(s * .18f, .12f, -.12f), new Vector3(.2f, .2f, .26f), mFur);           // haunches
                }
                var head = new GameObject("Head").transform; head.SetParent(root, false); head.localPosition = new Vector3(0, .68f, .1f);
                head.localRotation = Quaternion.Euler(-4, 0, tilt); head.gameObject.layer = Layer;
                P(head, PrimitiveType.Sphere, Vector3.zero, new Vector3(.36f, .33f, .34f), mFur);
                P(head, PrimitiveType.Sphere, new Vector3(0, -.06f, .17f), new Vector3(.2f, .15f, .2f), mFur2);                     // muzzle
                P(head, PrimitiveType.Sphere, new Vector3(0, -.02f, .27f), new Vector3(.07f, .05f, .05f), mNose);                    // nose
                bool floppy = rng.NextDouble() < .5;
                foreach (int s in new[] { -1, 1 })
                    P(head, PrimitiveType.Sphere, floppy ? new Vector3(s * .17f, -.03f, -.02f) : new Vector3(s * .11f, .17f, -.02f), floppy ? new Vector3(.08f, .2f, .12f) : new Vector3(.09f, .16f, .06f), mFur, new Vector3(0, 0, s * (floppy ? 15 : -12)));
                // the sunglasses: two dark lenses and a bridge
                foreach (int s in new[] { -1, 1 })
                    P(head, PrimitiveType.Cube, new Vector3(s * .075f, .05f, .165f), new Vector3(.11f, .07f, .02f), mGlass, new Vector3(0, s * -8, 0));
                P(head, PrimitiveType.Cube, new Vector3(0, .07f, .17f), new Vector3(.06f, .015f, .015f), mGlass);
                P(root, PrimitiveType.Capsule, new Vector3(0, .2f, -.34f), new Vector3(.06f, .12f, .06f), mFur, new Vector3(-50 + (float)rng.NextDouble() * 30, 0, (float)rng.NextDouble() * 40 - 20)); // tail
                Props(root, head, th.prop, mAcc, mFur2, rng);
            }
            root.localRotation = Quaternion.Euler(0, (float)(rng.NextDouble() * 30 - 15), 0);
            return root;
        }

        static void Props(Transform root, Transform head, int prop, Material acc, Material light, System.Random rng)
        {
            switch (prop)
            {
                case 1: P(root, PrimitiveType.Sphere, new Vector3(.26f, .08f, .3f), Vector3.one * .16f, acc); break;                                 // a beach ball
                case 2: P(root, PrimitiveType.Cube, new Vector3(0, .02f, .05f), new Vector3(.3f, .03f, .8f), acc); break;                              // a skateboard
                case 3: P(root, PrimitiveType.Cube, new Vector3(0, .5f, .2f), new Vector3(.16f, .07f, .04f), acc, new Vector3(0, 0, 0)); break;           // a bow tie
                case 4: P(head, PrimitiveType.Cylinder, new Vector3(0, .2f, 0), new Vector3(.2f, .06f, .2f), acc); break;                               // a little cap
                case 5: P(head, PrimitiveType.Cylinder, new Vector3(0, .24f, 0), new Vector3(.16f, .12f, .16f), acc); break;                            // a top hat
            }
        }
    }
}
