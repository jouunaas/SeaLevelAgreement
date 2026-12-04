using System.Collections.Generic;
using SLA.Sim;
using UnityEngine;

namespace SLA.World
{
    /// <summary>What the game moves or animates after the harbour is built.</summary>
    public sealed class Harbour
    {
        public Transform Root, Shore, Float, Gangway, Boat, CraneTurret, CraneJib, CraneHook, CraneControls;
        public Transform Pump, Tower, Terminal, BracketHigh, BracketLow, PumpPad, Winch;
        public Collider Deck;
        public Transform SalvageBarrel;
        public readonly Collider[] WingDecks = new Collider[2];
        public readonly Transform[] Wings = new Transform[2], WingGates = new Transform[2], WingLatches = new Transform[2];
        public bool IsDeck(Collider collider) => collider == Deck || collider == WingDecks[0] || collider == WingDecks[1];
        public Transform[] Racks = new Transform[2], Reels = new Transform[2];
        public LineRenderer CraneCable;
        public System.Func<float, float, float> Ground;   // analytic bed height (x, z), no structures
        public readonly List<Renderer> Highlightable = new();
        public bool AtSea { get; private set; }

        public void SetAtSea(bool atSea)
        {
            AtSea = atSea;
            if (Shore) Shore.gameObject.SetActive(!atSea);
            SalvageBarrel.gameObject.SetActive(atSea);
            var look = Look.I;
            if (!look || !look.Ocean) return;
            var t = Tuning.I;
            look.Ocean.SetSwell(atSea ? t.oceanSwell : Vector4.zero, atSea ? t.oceanCrossSwell : Vector4.zero);
            var mat = look.Ocean.SurfaceMaterial;
            var mist = new Vector4(t.mistStart, t.mistRange, atSea ? t.mistOpacity : 0f, 0);
            if (mat) mat.SetVector("_SLASeaMist", mist);
            Shader.SetGlobalVector("_SLASeaMist", mist);
            look.Ocean.Stylized = atSea && look.Ocean.StylizedMaterial && look.Ocean.StylizedMaterial.shader.isSupported;
            if (RenderSettings.skybox)
            {
                bool skyChanged = RenderSettings.skybox.GetFloat("_OpenOcean") != (atSea ? 1f : 0f);
                RenderSettings.skybox.SetFloat("_Cover", atSea ? .47f : .34f);
                RenderSettings.skybox.SetFloat("_OpenOcean", atSea ? 1f : 0f);
                if (skyChanged) DynamicGI.UpdateEnvironment();
            }
            RenderSettings.fogColor = atSea ? Color.white : new Color(.66f, .76f, .83f);
            RenderSettings.fogMode = atSea ? FogMode.Linear : FogMode.Exponential;
            RenderSettings.fogStartDistance = t.mistStart;
            RenderSettings.fogEndDistance = t.mistStart + t.mistRange / Mathf.Max(.01f, t.mistOpacity);
        }
    }

    /// <summary>Marks a collider the player can use (Game.Player's interaction ray reads it).</summary>
    public sealed class Interactable : MonoBehaviour
    {
        public enum K : byte { Item, Primer, Reel, Terminal, BracketHigh, BracketLow, CraneControls, Ladder, Hardware, Drift, Expansion, JetSki, RaidLoot, RaidHull, SalvageBarrel }
        public K Kind; public int Index;
        public Renderer[] Glow;
    }

    /// <summary>On a prop that carries a use volume: lets the interaction ray resolve the prop's own solid colliders
    /// to its Interactable. A forged model's collider can stick out of the use box (the terminal's screen hood did, and
    /// the ray hit it before the trigger: no prompt at 1.2 m, first-solo 2026-12-02), and a player standing inside the box
    /// never hits the trigger at all. Only the prop's own colliders count: a piling or deck in front still blocks.</summary>
    public sealed class InteractRoot : MonoBehaviour { public Interactable It; }

    /// <summary>A ladder volume: inside it, forward/back climbs (Game.Player).</summary>
    public sealed class Ladder : MonoBehaviour
    {
        public float Bottom, Top; public Vector3 Facing;
        /// <summary>A ladder beside the float: climbing up past the float's deck steps out onto the deck at Exit (x, z).</summary>
        public bool ToFloat; public Vector2 Exit;
    }

    /// <summary>
    /// Builds the harbour from layout.json in code (Docs/TECHNICAL_DESIGN.md "Harbour layout"): the drained-basin
    /// terrain with the spit to the workboat, the quay with the delivery pad and hut, the breakwater, the starter float
    /// on its four pilings (painted depth marks every 0.5 m), the gangway, the machines (forged props where they exist,
    /// greybox otherwise), the dock ladder and nearby low bracket, and the grounded workboat with its crane.
    /// </summary>
    public static class HarbourBuilder
    {
        static Layout L;
        public const int WorldLayer = 0;

        public static Harbour Build(Layout layout, bool legacyHarbour)
        {
            L = layout;
            var h = new Harbour { Root = new GameObject("Raft world").transform };
            h.Ground = (x, z) => h.AtSea ? -100f : Bed(x, z);
            if (legacyHarbour)
            {
                h.Shore = new GameObject("Shore and harbour structures").transform;
                h.Shore.SetParent(h.Root, false);
                BuildTerrain(h.Shore);
                BuildQuay(h.Shore);
                BuildPilings(h.Shore);
            }
            BuildFloat(h);
            if (legacyHarbour)
            {
                BuildGangway(h);
                BuildBoat(h);
            }
            return h;
        }

        // ================================================================ terrain

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

        static float SegDist(Vector2 p, Vector2 a, Vector2 b, out float t)
        {
            var ab = b - a; t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }

        static Vector2[] _spitXZ; static float[] _spitY;
        /// <summary>The bed height at (x, z) before any structure: the basin, beach, berm, breakwater, spit and the boat's bank.</summary>
        public static float Bed(float x, float z)
        {
            // basin floor deepening to the north, the outer sea beyond the breakwater
            float b = z < 6 ? L.BedFloat : z < 22 ? Mathf.Lerp(L.BedFloat, L.BedMid, Smooth(6, 22, z)) : Mathf.Lerp(L.BedMid, L.BedNorth, Smooth(22, 44, z));
            float n = Mathf.PerlinNoise(x * 0.11f + 3.1f, z * 0.11f + 7.7f) - 0.5f;
            b += n * 0.35f;
            // the west beach: sand up to beach top, fading out to the north
            float beach = Smooth(L.BeachX1, L.BeachX0, x) * (1 - Smooth(L.BeachZ1 - 10, L.BeachZ1 + 6, z));
            b = Mathf.Lerp(b, L.BeachTop - (x - L.BeachX0) * 0.02f, beach);
            // the east berm: a grassy bank, land beyond it
            float bermD = x < L.BermX0 ? L.BermX0 - x : x > L.BermX1 ? 0 : 0;
            float berm = x >= L.BermX0 ? L.BermCrest : L.BermCrest - bermD * 0.55f;
            berm -= Smooth(L.BermZ1, L.BermZ1 + 12, z) * 4f;
            b = Mathf.Max(b, berm);
            // The spit starts below the dock ladder and leads out to the workboat.
            if (_spitXZ == null)
            {
                var pts = new List<Vector3>(L.Spit);   // world points (x, top, z)
                // ends at the stern's boarding steps (the forged Workboat's Board socket, local (0, 0, -5.5))
                var board = L.BoatPos + Quaternion.Euler(0, L.BoatYaw, 0) * new Vector3(0, 0, -L.BoatLength * 0.5f - 0.1f);
                pts.Add(new Vector3(board.x, L.Spit[L.Spit.Length - 1].y - 0.02f, board.z));
                _spitXZ = new Vector2[pts.Count]; _spitY = new float[pts.Count];
                for (int i = 0; i < pts.Count; i++) { _spitXZ[i] = new Vector2(pts[i].x, pts[i].z); _spitY[i] = pts[i].y; }
            }
            var p = new Vector2(x, z);
            float best = 1e9f, top = 0;
            for (int i = 0; i < _spitXZ.Length - 1; i++)
            {
                float d = SegDist(p, _spitXZ[i], _spitXZ[i + 1], out float t);
                if (d < best) { best = d; top = Mathf.Lerp(_spitY[i], _spitY[i + 1], t); }
            }
            float ridge = top - 0.06f - Mathf.Max(0, best - 1.0f) * 0.75f + (Mathf.PerlinNoise(x * 0.9f, z * 0.9f) - 0.5f) * 0.08f;
            b = Mathf.Max(b, ridge);
            // the intake sump: a bowl the floating intake rides down into
            float pd = Vector2.Distance(new Vector2(x, z), L.PitXZ) / L.PitRadius;
            if (pd < 1.6f) b = Mathf.Min(b, Mathf.Lerp(L.PitFloor, b, Smooth(0.45f, 1.6f, pd)));
            // the mud bank the workboat sits on, and the hollow it lies in: the east berm's slope used to run through the
            // hull and bury the bow 2 m deep (seen once the forged boat went in, 2026-12-02). Inside the hollow nothing
            // rises above the bank except the spit, which runs up to the stern steps.
            var local = Quaternion.Euler(0, -L.BoatYaw, 0) * new Vector3(x - L.BoatPos.x, 0, z - L.BoatPos.z);
            float e = (local.x * local.x) / (4.5f * 4.5f) + (local.z * local.z) / (8.5f * 8.5f);
            b = Mathf.Max(b, L.BoatPos.y - 0.85f - e * 1.4f);
            float hollow = L.BoatPos.y - 0.85f + Mathf.Max(0f, Mathf.Sqrt(e) - 0.8f) * 6f;
            b = Mathf.Min(b, Mathf.Max(hollow, ridge));
            // the breakwater: rubble along the west and the north, with the mouth open
            float wall = Mathf.Max(0, 1 - Mathf.Abs(x - L.BreakWestX) / 5f) * (z < L.BreakNorthZ + 3 ? 1 : 0);
            float northWall = Mathf.Max(0, 1 - Mathf.Abs(z - L.BreakNorthZ) / 5f) * (x < L.MouthX0 || x > L.MouthX1 ? 1 : 0) * (x > L.BreakWestX - 3 ? 1 : 0);
            float bw = Mathf.Max(wall, northWall);
            if (bw > 0) b = Mathf.Max(b, Mathf.Lerp(L.BedOuter, L.BreakCrest, Mathf.Pow(bw, 0.6f)) + (Mathf.PerlinNoise(x * 0.7f, z * 0.7f) - 0.5f) * 0.6f);
            // outside the breakwater: the open sea floor
            if (x < L.BreakWestX - 4 || z > L.BreakNorthZ + 4) b = Mathf.Min(b, Mathf.Lerp(b, L.BedOuter, Smooth(0, 8, Mathf.Max(L.BreakWestX - 4 - x, z - L.BreakNorthZ - 4))));
            return b;
        }

        static Color GroundColour(float x, float z, float y, float slope)
        {
            var sand = new Color(0.82f, 0.74f, 0.58f);
            var mud = new Color(0.47f, 0.43f, 0.35f);
            var shingle = new Color(0.62f, 0.60f, 0.55f);
            var rock = new Color(0.50f, 0.50f, 0.47f);
            var grass = new Color(0.50f, 0.55f, 0.36f);
            float n = Mathf.PerlinNoise(x * 0.35f + 11f, z * 0.35f + 5f);
            Color c = Color.Lerp(mud, sand, Smooth(-1.2f, 0.3f, y + (n - 0.5f) * 0.6f));
            if (y > 0.7f) c = Color.Lerp(c, grass, Smooth(0.7f, 1.0f, y) * 0.8f);
            // the spit's shingle
            float best = 1e9f;
            var p = new Vector2(x, z);
            for (int i = 0; i < _spitXZ.Length - 1; i++) best = Mathf.Min(best, SegDist(p, _spitXZ[i], _spitXZ[i + 1], out _));
            c = Color.Lerp(c, shingle, (1 - Smooth(0.8f, 2.2f, best)) * 0.85f);
            c = Color.Lerp(c, rock, Smooth(0.35f, 0.7f, slope));
            c *= Mathf.Lerp(0.9f, 1.07f, n);
            return c;
        }

        static void BuildTerrain(Transform root)
        {
            float x0 = -60, x1 = 44, z0 = -10.6f, z1 = 70, cell = 0.8f;
            int nx = Mathf.CeilToInt((x1 - x0) / cell) + 1, nz = Mathf.CeilToInt((z1 - z0) / cell) + 1;
            var v = new Vector3[nx * nz]; var c = new Color[nx * nz]; var t = new int[(nx - 1) * (nz - 1) * 6];
            var hgt = new float[nx * nz];
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++) { float x = x0 + i * cell, z = z0 + j * cell; hgt[j * nx + i] = Bed(x, z); }
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
            {
                int k = j * nx + i; float x = x0 + i * cell, z = z0 + j * cell, y = hgt[k];
                float hx = hgt[j * nx + Mathf.Min(nx - 1, i + 1)] - hgt[j * nx + Mathf.Max(0, i - 1)];
                float hz = hgt[Mathf.Min(nz - 1, j + 1) * nx + i] - hgt[Mathf.Max(0, j - 1) * nx + i];
                float slope = Mathf.Sqrt(hx * hx + hz * hz) / (2 * cell);
                // AO from concavity: lower than the neighbourhood mean = darker
                float mean = 0; int m = 0;
                for (int dj = -3; dj <= 3; dj += 3) for (int di = -3; di <= 3; di += 3)
                {
                    int ii = Mathf.Clamp(i + di, 0, nx - 1), jj = Mathf.Clamp(j + dj, 0, nz - 1); mean += hgt[jj * nx + ii]; m++;
                }
                float ao = Mathf.Clamp01(1 - Mathf.Max(0, mean / m - y) * 0.45f);
                v[k] = new Vector3(x, y, z);
                // the palette is picked in sRGB; vertex colours reach a Linear-space project unconverted, which washed the
                // mud and sand out to snow-white (2026-12-02)
                var col = GroundColour(x, z, y, slope);
                if (QualitySettings.activeColorSpace == ColorSpace.Linear) col = col.linear;
                col.a = ao;
                c[k] = col;
            }
            int q = 0;
            for (int j = 0; j < nz - 1; j++) for (int i = 0; i < nx - 1; i++)
            {
                int a = j * nx + i;
                t[q++] = a; t[q++] = a + nx; t[q++] = a + 1; t[q++] = a + 1; t[q++] = a + nx; t[q++] = a + nx + 1;
            }
            var mesh = new Mesh { name = "Bed", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, vertices = v, colors = c, triangles = t };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject("Bed", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
            go.transform.SetParent(root);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = Pal.Ground();
            go.GetComponent<MeshCollider>().sharedMesh = mesh;
        }

        // ================================================================ primitives

        public static GameObject Box(Transform parent, string name, Vector3 centre, Vector3 size, string mat, bool collide = true, Quaternion? rot = null, bool local = false)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            g.transform.SetParent(parent, false);
            if (local) { g.transform.localPosition = centre; g.transform.localRotation = rot ?? Quaternion.identity; }
            else { g.transform.position = centre; g.transform.rotation = rot ?? Quaternion.identity; }
            g.transform.localScale = size;
            g.GetComponent<Renderer>().sharedMaterial = Pal.Get(mat);
            if (!collide) Object.Destroy(g.GetComponent<Collider>());
            return g;
        }

        public static GameObject Cyl(Transform parent, string name, Vector3 a, Vector3 b, float radius, string mat, bool collide = true)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            g.name = name;
            g.transform.SetParent(parent, true);
            g.transform.position = (a + b) * 0.5f;
            g.transform.rotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
            g.transform.localScale = new Vector3(radius * 2, Vector3.Distance(a, b) * 0.5f, radius * 2);
            g.GetComponent<Renderer>().sharedMaterial = Pal.Get(mat);
            if (!collide) Object.Destroy(g.GetComponent<Collider>());   // the primitive's own capsule collider otherwise
            return g;
        }

        /// <summary>A forged prop when it exists, else the greybox stand-in the callback builds. Placed at pos/yaw under parent.</summary>
        public static Transform Prop(string model, Transform parent, Vector3 localPos, float yaw, System.Action<Transform> greybox)
        {
            var go = PropLibrary.Spawn(model, parent);
            if (go == null)
            {
                go = new GameObject(model + " (greybox)");
                go.transform.SetParent(parent, false);
                greybox(go.transform);
            }
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            return go.transform;
        }

        public static Transform Socket(Transform parent, string name, Vector3 localPos, Quaternion? rot = null)
        {
            var s = new GameObject("Socket_" + name).transform;
            s.SetParent(parent, false); s.localPosition = localPos; s.localRotation = rot ?? Quaternion.identity;
            return s;
        }

        /// <summary>Move a placed prop so its named socket lands on a world point (contracts put sockets, not origins, where they matter).</summary>
        public static void AlignSocket(Transform prop, string socket, Vector3 world)
        {
            var s = PropLibrary.Socket(prop, socket);
            if (s) prop.position += world - s.position;
        }

        /// <summary>The intake bracket greybox, to the forged Bracket's contract: origin at the mounting plate, Seat 1.05 m
        /// below and 0.25 m in front (+Z).</summary>
        static void BracketGreybox(Transform g)
        {
            Box(g, "Plate", new Vector3(0, 0.02f, -0.09f), new Vector3(0.34f, 0.035f, 0.28f), Pal.SteelDark, false, null, true);
            Box(g, "Arm", new Vector3(0, -0.55f, 0.02f), new Vector3(0.1f, 1.1f, 0.08f), Pal.Galv, false, null, true);
            Box(g, "Hoop", new Vector3(0, -1.05f, 0.25f), new Vector3(0.46f, 0.07f, 0.46f), Pal.Galv, false, null, true);
            Box(g, "Gate", new Vector3(0, -1.05f, 0.48f), new Vector3(0.3f, 0.06f, 0.05f), Pal.Interact, false, null, true);
            Socket(g, "Seat", new Vector3(0, -1.05f, 0.25f));
        }

        public static Interactable MakeInteract(Transform t, Interactable.K kind, int index, Vector3 centre, Vector3 size)
        {
            var g = new GameObject("Use " + kind);
            g.transform.SetParent(t, false); g.transform.localPosition = centre;
            var bc = g.AddComponent<BoxCollider>(); bc.size = size; bc.isTrigger = true;
            g.layer = 2;   // Ignore Raycast: world casts (items falling) skip it; the interaction ray asks for it explicitly
            var it = g.AddComponent<Interactable>(); it.Kind = kind; it.Index = index;
            it.Glow = t.GetComponentsInChildren<Renderer>();
            if (!t.TryGetComponent<InteractRoot>(out var root)) root = t.gameObject.AddComponent<InteractRoot>();
            root.It = it;
            return it;
        }

        // ================================================================ quay, pilings, marks

        static void BuildQuay(Transform root)
        {
            var q = new GameObject("Quay").transform; q.SetParent(root);
            float top = L.QuayTop, bottom = L.BedFloat - 0.6f, depth = L.QuayFaceZ - L.QuayBackZ;
            // the wall: concrete blocks in courses (the marks shader paints the bathtub ring on it)
            Box(q, "Quay wall", new Vector3((L.QuayMinX + L.QuayMaxX) / 2, (top + bottom) / 2, L.QuayFaceZ - depth / 2), new Vector3(L.QuayMaxX - L.QuayMinX, top - bottom, depth), Pal.Concrete);
            for (float y = bottom + 0.75f; y < top - 0.2f; y += 0.75f)
                Box(q, "Course", new Vector3((L.QuayMinX + L.QuayMaxX) / 2, y, L.QuayFaceZ + 0.02f), new Vector3(L.QuayMaxX - L.QuayMinX, 0.05f, 0.06f), Pal.SteelDark, false);
            // a timber fender every 4 m, the coping stone, bollards
            for (float x = L.QuayMinX + 2; x < L.QuayMaxX; x += 4)
                Box(q, "Fender", new Vector3(x, (top + bottom) / 2 + 0.6f, L.QuayFaceZ + 0.12f), new Vector3(0.28f, top - bottom - 1.2f, 0.22f), Pal.TimberDark);
            Box(q, "Coping", new Vector3((L.QuayMinX + L.QuayMaxX) / 2, top + 0.06f, L.QuayFaceZ - 0.3f), new Vector3(L.QuayMaxX - L.QuayMinX, 0.12f, 0.7f), Pal.Cream);
            foreach (float x in new[] { -8f, 6f, 14f })
            {
                Cyl(q, "Bollard", new Vector3(x, top, L.QuayFaceZ - 0.5f), new Vector3(x, top + 0.55f, L.QuayFaceZ - 0.5f), 0.16f, Pal.SteelDark);
                Cyl(q, "Bollard cap", new Vector3(x, top + 0.5f, L.QuayFaceZ - 0.5f), new Vector3(x, top + 0.62f, L.QuayFaceZ - 0.5f), 0.22f, Pal.SteelDark);
            }
            // the delivery pad (hazard-painted) and the harbour hut
            var pad = L.DeliveryPad;
            Box(q, "Delivery pad", new Vector3(pad.x, top + 0.02f, pad.z), new Vector3(2.4f, 0.04f, 2.4f), Pal.Hazard, false);
            Box(q, "Delivery pad inner", new Vector3(pad.x, top + 0.03f, pad.z), new Vector3(2.0f, 0.04f, 2.0f), Pal.Concrete, false);
            var hut = new Vector3(-11f, top, -15f);
            Box(q, "Hut", hut + new Vector3(0, 1.3f, 0), new Vector3(4.2f, 2.6f, 3.2f), Pal.Teal);
            Box(q, "Hut roof", hut + new Vector3(0, 2.75f, 0), new Vector3(4.6f, 0.25f, 3.6f), Pal.Red);
            Box(q, "Hut door", hut + new Vector3(1.2f, 1.0f, 1.61f), new Vector3(0.9f, 2.0f, 0.05f), Pal.Cream, false);
            Box(q, "Hut window", hut + new Vector3(-0.8f, 1.5f, 1.61f), new Vector3(1.2f, 0.8f, 0.05f), Pal.Glass, false);
            // crates and drums for scale
            Box(q, "Pallet", new Vector3(-7.5f, top + 0.4f, -13f), new Vector3(1.1f, 0.8f, 1.1f), Pal.Timber);
            Cyl(q, "Drum", new Vector3(-3f, top, -15f), new Vector3(-3f, top + 0.9f, -15f), 0.3f, Pal.Teal);
            Cyl(q, "Drum", new Vector3(-2.3f, top, -15.3f), new Vector3(-2.3f, top + 0.9f, -15.3f), 0.3f, Pal.Red);
            // a lamp post at the gangway head
            Cyl(q, "Lamp post", new Vector3(1.6f, top, L.QuayFaceZ - 0.6f), new Vector3(1.6f, top + 3.6f, L.QuayFaceZ - 0.6f), 0.06f, Pal.SteelDark);
            Box(q, "Lamp", new Vector3(1.6f, top + 3.6f, L.QuayFaceZ - 0.35f), new Vector3(0.3f, 0.18f, 0.5f), Pal.Emit, false);
        }

        static void BuildPilings(Transform root)
        {
            var pr = new GameObject("Pilings").transform; pr.SetParent(root);
            for (int i = 0; i < L.Pilings.Length; i++)
            {
                var p = L.Pilings[i];
                float bottom = Bed(p.x, p.y) - 0.5f;
                var a = new Vector3(p.x, bottom, p.y); var b = new Vector3(p.x, L.PilingTop, p.y);
                var pile = Cyl(pr, "Piling " + i, a, b, L.PilingRadius, Pal.Cream);
                Cyl(pr, "Piling cap", b, b + Vector3.up * 0.08f, L.PilingRadius + 0.03f, Pal.SteelDark, false);
                Marks(pr, new Vector3(p.x, 0, p.y), bottom);
            }
        }

        /// <summary>Depth marks: a dark ring every 0.5 m below the start line, with stencilled numbers facing the float.</summary>
        static void Marks(Transform parent, Vector3 at, float bottom)
        {
            var m = new GameObject("Marks", typeof(MeshFilter), typeof(MeshRenderer)).transform;
            m.SetParent(parent);
            var verts = new List<Vector3>(); var tris = new List<int>();
            float r = L.PilingRadius + 0.004f;
            for (int k = 0; k <= 12; k++)
            {
                float y = -k * 0.5f;
                if (y < bottom + 0.3f) break;
                float w = k % 2 == 0 ? 0.05f : 0.025f;
                Ring(verts, tris, at, r, y - w / 2, y + w / 2);
                // number on the face toward the float centre
                var toward = new Vector3(-at.x, 0, -at.z).normalized;
                string txt = (k * 0.5f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                Digits(verts, tris, at + toward * (r + 0.003f) + Vector3.up * (y + 0.07f), toward, txt, 0.12f);
            }
            var mesh = new Mesh { name = "Marks" }; mesh.SetVertices(verts); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            m.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mat = Pal.Copy(Pal.SteelDark); mat.SetFloat("_Marks", 0.4f); mat.SetFloat("_Metallic", 0); mat.SetFloat("_Smoothness", 0.25f);
            m.GetComponent<MeshRenderer>().sharedMaterial = mat;
            m.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static void Ring(List<Vector3> v, List<int> t, Vector3 c, float r, float y0, float y1)
        {
            int n = 20, b = v.Count;
            for (int i = 0; i <= n; i++)
            {
                float a = i * Mathf.PI * 2 / n; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
                v.Add(c + d + Vector3.up * y0); v.Add(c + d + Vector3.up * y1);
            }
            for (int i = 0; i < n; i++) { int k = b + i * 2; t.Add(k); t.Add(k + 1); t.Add(k + 2); t.Add(k + 2); t.Add(k + 1); t.Add(k + 3); }
        }

        // stencil digits from seven segments (a painted look, no font asset)
        static readonly int[] Seg = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };
        public static void Digits(List<Vector3> v, List<int> t, Vector3 origin, Vector3 facing, string s, float h)
        {
            var right = Vector3.Cross(Vector3.up, facing).normalized * -1f;
            float w = h * 0.55f, th = h * 0.14f, x = -(s.Length * (w + th)) * 0.5f;
            foreach (char ch in s)
            {
                if (ch == '.') { Quad(v, t, origin, right, facing, x + 0.0f, 0, th, th); x += th * 2; continue; }
                if (ch == '-') { Quad(v, t, origin, right, facing, x, h / 2 - th / 2, w, th); x += w + th; continue; }
                int m = Seg[ch - '0'];
                if ((m & 1) != 0) Quad(v, t, origin, right, facing, x, h - th, w, th);
                if ((m & 2) != 0) Quad(v, t, origin, right, facing, x + w - th, h / 2, th, h / 2);
                if ((m & 4) != 0) Quad(v, t, origin, right, facing, x + w - th, 0, th, h / 2);
                if ((m & 8) != 0) Quad(v, t, origin, right, facing, x, 0, w, th);
                if ((m & 16) != 0) Quad(v, t, origin, right, facing, x, 0, th, h / 2);
                if ((m & 32) != 0) Quad(v, t, origin, right, facing, x, h / 2, th, h / 2);
                if ((m & 64) != 0) Quad(v, t, origin, right, facing, x, h / 2 - th / 2, w, th);
                x += w + th * 1.6f;
            }
        }

        static void Quad(List<Vector3> v, List<int> t, Vector3 o, Vector3 right, Vector3 facing, float x, float y, float w, float h)
        {
            int b = v.Count;
            var p = o + right * x + Vector3.up * y;
            v.Add(p); v.Add(p + Vector3.up * h); v.Add(p + right * w); v.Add(p + right * w + Vector3.up * h);
            // wind so the face points along facing
            if (Vector3.Dot(Vector3.Cross(Vector3.up, right), facing) > 0) { t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b + 2); t.Add(b + 1); t.Add(b + 3); }
            else { t.Add(b); t.Add(b + 2); t.Add(b + 1); t.Add(b + 2); t.Add(b + 3); t.Add(b + 1); }
        }

        static Transform BuildLowBracket(Transform parent)
        {
            var seat = L.SeatLow;
            var br = Prop("Bracket", parent, seat, -90f, BracketGreybox);
            AlignSocket(br, "Seat", seat);
            br.name = "Bracket low";
            var foot = new Vector3(br.position.x, Bed(br.position.x, br.position.z) - .2f, br.position.z);
            Cyl(br, "Low bracket stake", foot, br.position, .095f, Pal.Galv, false);
            MakeInteract(br, Interactable.K.BracketLow, 1, new Vector3(0, -.54f, .15f), new Vector3(.84f, 1.20f, .74f));
            return br;
        }

        static void BuildDockLadder(Transform raft)
        {
            const float bottom = -2.55f, top = .25f;
            var mount = new Vector3(L.DockLadder.x, 0, L.DockLadder.y);
            var ladder = Prop("DockLadder", raft, mount, 0f, g =>
            {
                for (int j = 0; j < 9; j++)
                    Box(g, "Tread", new Vector3(0, -.08f - j * .295f, .02f), new Vector3(.76f, .04f, .12f), Pal.Galv, false, null, true);
                foreach (float x in new[] { -.38f, .38f })
                {
                    var end = new Vector3(x, .62f, .02f);
                    Cyl(g, "Stile", g.TransformPoint(new Vector3(x, bottom, .02f)), g.TransformPoint(end), .034f, Pal.Galv, false);
                    for (int j = 1; j <= 12; j++)
                    {
                        float a = j * Mathf.PI / 12;
                        var next = new Vector3(x, .62f + .36f * Mathf.Sin(a), .02f - .36f * (1 - Mathf.Cos(a)));
                        Cyl(g, "Handhold", g.TransformPoint(end), g.TransformPoint(next), .034f, Pal.Galv, false);
                        end = next;
                    }
                    Cyl(g, "Deck anchor", g.TransformPoint(end), g.TransformPoint(new Vector3(x, .03f, end.z)), .034f, Pal.Galv, false);
                }
            });
            var vol = new GameObject("Dock ladder climb volume");
            vol.transform.SetParent(ladder, false);
            vol.transform.localPosition = new Vector3(0, (bottom + top) * .5f, .50f);
            var box = vol.AddComponent<BoxCollider>(); box.isTrigger = true; box.size = new Vector3(.92f, top - bottom, .9f);
            vol.layer = 2;
            var ld = vol.AddComponent<Ladder>();
            ld.Bottom = bottom; ld.Top = top; ld.Facing = Vector3.back; ld.ToFloat = true;
            ld.Exit = new Vector2(mount.x, mount.z - 1.08f);
            vol.AddComponent<FloatLocal>();
            MakeInteract(ladder, Interactable.K.Ladder, 0, new Vector3(0, -.75f, -.02f), new Vector3(.80f, 3.35f, .74f));
        }

        // ================================================================ the float

        static void BuildFloat(Harbour h)
        {
            var f = new GameObject("Float").transform; f.SetParent(h.Root);
            f.position = new Vector3(0, L.DeckStart, 0);
            h.Float = f;
            h.SalvageBarrel = Socket(f, "Salvage barrel", new Vector3(L.SalvageBarrel.x, 0, L.SalvageBarrel.y));
            var barrel = h.SalvageBarrel;
            Cyl(barrel, "Staves", barrel.position, barrel.position + Vector3.up * .86f, .34f, Pal.TimberDark);
            for (int i = 0; i < 12; i++)
            {
                float angle = i * Mathf.PI / 6f;
                var radial = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
                Box(barrel, "Oak stave", radial * .322f + Vector3.up * .43f, new Vector3(.166f, .83f, .065f),
                    i % 3 == 0 ? Pal.TimberDark : Pal.Timber, false, Quaternion.Euler(0, i * 30, 0), true);
            }
            foreach (float y in new[] { .12f, .70f, .86f })
                Cyl(barrel, "Steel hoop", barrel.position + Vector3.up * y, barrel.position + Vector3.up * (y + .064f), .37f, Pal.SteelDark, false);
            MakeInteract(barrel, Interactable.K.SalvageBarrel, 0, Vector3.up * .44f, new Vector3(.78f, .91f, .78f));
            barrel.gameObject.SetActive(false);
            float hx = L.FloatHalfX, hz = L.FloatHalfZ, th = L.FloatThickness;
            // pontoon body (cream steel) with a timber deck, a rubbing strake, collars round the pilings
            Box(f, "Pontoon", new Vector3(0, -th / 2 - 0.05f, 0), new Vector3(hx * 2, th - 0.1f, hz * 2), Pal.Cream, true, null, true);
            h.Deck = Box(f, "Deck", new Vector3(0, -0.05f, 0), new Vector3(hx * 2 - 0.1f, 0.1f, hz * 2 - 0.1f), Pal.Timber, true, null, true).GetComponent<Collider>();
            for (float x = -hx + 0.3f; x < hx; x += 0.3f)
                Box(f, "Deck seam", new Vector3(x, 0.002f, 0), new Vector3(0.015f, 0.004f, hz * 2 - 0.12f), Pal.TimberDark, false, null, true);
            foreach (int s in new[] { -1, 1 })
            {
                Box(f, "Strake", new Vector3(s * (hx + 0.04f), -0.16f, 0), new Vector3(0.1f, 0.14f, hz * 2), Pal.Rubber, false, null, true);
                Box(f, "Strake", new Vector3(0, -0.16f, s * (hz + 0.04f)), new Vector3(hx * 2, 0.14f, 0.1f), Pal.Rubber, false, null, true);
                BuildWing(h, s < 0 ? 0 : 1, s);
            }
            foreach (var p in h.Shore ? L.Pilings : System.Array.Empty<Vector2>())
            {
                var c = new Vector3(p.x, 0, p.y);
                Box(f, "Collar arm", new Vector3(p.x * 0.5f + Mathf.Sign(p.x) * hx * 0.5f, -0.12f, p.y), new Vector3(Mathf.Abs(Mathf.Abs(p.x) - hx) + 0.3f, 0.16f, 0.5f), Pal.SteelDark, false, null, true);
                var ring = Cyl(f, "Collar", c + new Vector3(0, -0.25f, 0) + f.position, c + new Vector3(0, 0.05f, 0) + f.position, L.PilingRadius + 0.09f, Pal.SteelDark, false);
                ring.transform.SetParent(f, true);
            }
            BuildDockLadder(f);
            foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
            {
                var corner = L.DronePad + new Vector2(sx * 1.16f, sz * 1.08f);
                var at = new Vector3(corner.x, .006f, corner.y);
                Box(f, "Delivery pad stripe", at - sx * Vector3.right * .17f, new Vector3(.38f, .006f, .046f), Pal.Hazard, false, null, true);
                Box(f, "Delivery pad stripe", at - sz * Vector3.forward * .17f, new Vector3(.046f, .006f, .38f), Pal.Hazard, false, null, true);
            }

            // ---- the machines (forged props, greybox stand-ins otherwise); fronts face local +Z
            for (int i = 0; i < 2; i++)
            {
                var r = L.Racks[i];
                h.Racks[i] = Prop("Rack", f, new Vector3(r.x, 0, r.y), 90f, g =>
                {
                    Box(g, "Cabinet", new Vector3(0, 0.95f, 0), new Vector3(0.62f, 1.9f, 0.8f), Pal.Teal, true, null, true);
                    Box(g, "Door", new Vector3(0, 0.95f, 0.41f), new Vector3(0.56f, 1.8f, 0.02f), Pal.SteelDark, false, null, true);
                    for (int k = 0; k < 3; k++) { var fan = Box(g, "Fan_" + (k + 1), new Vector3(0, 0.45f + k * 0.5f, 0.43f), new Vector3(0.34f, 0.06f, 0.02f), Pal.Galv, false, null, true); }
                    var lamp = Box(g, "Lamp", new Vector3(0.2f, 1.78f, 0.43f), new Vector3(0.08f, 0.08f, 0.04f), Pal.Lamp, false, null, true);
                    Socket(g, "Gauge", new Vector3(-0.14f, 1.07f, 0.43f)); Socket(g, "Light", new Vector3(0.2f, 1.78f, 0.45f));
                });
                h.Racks[i].name = "Rack " + (i + 1);
                h.Racks[i].gameObject.SetActive(i == 0);
            }
            h.Tower = Prop("CoolingTower", f, new Vector3(L.Tower.x, 0, L.Tower.y), -90f, g =>
            {
                Cyl(g, "Shell", g.position, g.position + Vector3.up * 2.2f, 0.7f, Pal.Cream).transform.SetParent(g, true);
                var fan = Box(g, "Fan_Top", new Vector3(0, 2.25f, 0), new Vector3(1.0f, 0.04f, 0.12f), Pal.SteelDark, false, null, true);
                Socket(g, "Fan", new Vector3(0, 2.3f, 0)); Socket(g, "Steam", new Vector3(0, 2.4f, 0));
            });
            h.Pump = Prop("StarterPump", f, new Vector3(L.Pump.x, 0, L.Pump.y), -90f, g =>
            {
                Box(g, "Skid", new Vector3(0, 0.08f, 0), new Vector3(1.1f, 0.16f, 0.7f), Pal.SteelDark, true, null, true);
                Box(g, "Engine", new Vector3(-0.15f, 0.45f, 0), new Vector3(0.6f, 0.55f, 0.5f), Pal.Red, true, null, true);
                Cyl(g, "Volute", g.position + new Vector3(0.35f, 0.4f, -0.2f), g.position + new Vector3(0.35f, 0.4f, 0.2f), 0.22f, Pal.Teal, false).transform.SetParent(g, true);
                var lever = new GameObject("PrimerLever").transform; lever.SetParent(g, false); lever.localPosition = new Vector3(0.3f, 0.745f, 0.41f);
                Box(lever, "Lever arm", new Vector3(0, 0.12f, 0), new Vector3(0.05f, 0.25f, 0.05f), Pal.Interact, false, null, true);
                Socket(g, "Primer", new Vector3(0.3f, 0.745f, 0.41f)); Socket(g, "HoseIn", new Vector3(0.53f, 0.27f, -0.02f)); Socket(g, "Gauge", new Vector3(0.04f, 0.52f, 0.25f));
            });
            MakeInteract(h.Pump, Interactable.K.Primer, 0, new Vector3(0, 0.6f, 0.1f), new Vector3(1.2f, 1.2f, 1.0f));
            for (int i = 0; i < 2; i++)
            {
                var r = L.Reels[i];
                h.Reels[i] = Prop("HoseReel", f, new Vector3(r.x, 0, r.y), 180f, g =>
                {
                    Box(g, "Frame", new Vector3(0, 0.45f, 0), new Vector3(0.9f, 0.9f, 0.6f), Pal.Galv, true, null, true);
                    var drum = new GameObject("Drum").transform; drum.SetParent(g, false); drum.localPosition = new Vector3(0, 0.55f, 0);
                    Box(drum, "Drum body", Vector3.zero, new Vector3(0.7f, 0.6f, 0.6f), Pal.Hose, false, null, true);
                    Socket(g, "Crank", new Vector3(0.495f, 0.32f, 0)); Socket(g, "HoseOut", new Vector3(0, 0.8f, 0.34f));
                });
                h.Reels[i].name = "Reel " + (i + 1);
                MakeInteract(h.Reels[i], Interactable.K.Reel, i, new Vector3(0, 0.5f, 0), new Vector3(1.2f, 1.1f, 0.9f));
                h.Reels[i].gameObject.SetActive(i == 0);
            }
            h.Terminal = Prop("Terminal", f, new Vector3(L.Terminal.x, 0, L.Terminal.y), 90f, g =>
            {
                Box(g, "Stand", new Vector3(0, 0.55f, 0), new Vector3(0.5f, 1.1f, 0.4f), Pal.Cream, true, null, true);
                Box(g, "Screen", new Vector3(0, 1.25f, 0.12f), new Vector3(0.45f, 0.35f, 0.05f), Pal.Screen, false, null, true);
                Socket(g, "Screen", new Vector3(0, 1.25f, 0.15f));
            });
            MakeInteract(h.Terminal, Interactable.K.Terminal, 0, new Vector3(0, 1.0f, 0), new Vector3(0.9f, 1.6f, 0.9f));
            // the high bracket on the north end: the head hangs below the deck edge
            h.BracketHigh = Prop("Bracket", f, new Vector3(L.BracketHigh.x, 0, L.BracketHigh.y), 0f, BracketGreybox);
            AlignSocket(h.BracketHigh, "Seat", L.SeatHigh(L.DeckStart));
            h.BracketHigh.name = "Bracket high";
            MakeInteract(h.BracketHigh, Interactable.K.BracketHigh, 0, new Vector3(0, -0.45f, 0.15f), new Vector3(1.2f, 1.5f, 1.0f));
            if (h.Shore) h.BracketLow = BuildLowBracket(h.Shore);
            // the pump pad (where the heavy pump couples) and the recovery winch post
            var pad = new Vector3(L.PumpPad.x, 0, L.PumpPad.y);
            h.PumpPad = Box(f, "Pump pad", pad + new Vector3(0, 0.015f, 0), new Vector3(1.6f, 0.03f, 1.6f), Pal.Hazard, false, null, true).transform;
            Box(f, "Pump pad inner", pad + new Vector3(0, 0.02f, 0), new Vector3(1.3f, 0.03f, 1.3f), Pal.SteelDark, false, null, true);
            var w = new Vector3(L.Winch.x, 0, L.Winch.y);
            h.Winch = Box(f, "Winch post", w + new Vector3(0, 0.6f, 0), new Vector3(0.25f, 1.2f, 0.25f), Pal.Interact, true, null, true).transform;
            Box(f, "Winch drum", w + new Vector3(0, 1.0f, 0.2f), new Vector3(0.4f, 0.25f, 0.25f), Pal.SteelDark, false, null, true);
        }

        static void BuildWing(Harbour h, int index, int side)
        {
            float hx = L.FloatHalfX, z = L.ExpansionHalfLength, width = L.ExpansionWidth;
            float inside = side * (hx - .08f);
            Rail(h.Float, inside, -L.FloatHalfZ + .3f, -z);
            Rail(h.Float, inside, z, L.FloatHalfZ - .3f);

            var gate = new GameObject("Removable rail").transform;
            gate.SetParent(h.Float, false);
            h.WingGates[index] = gate;
            Rail(gate, inside, -z, z);
            var latch = new GameObject("Deck expansion bracket").transform;
            latch.SetParent(h.Float, false);
            latch.localPosition = Startup.WingLatch(L, 0, index);
            Box(latch, "Expansion bracket", Vector3.zero, new Vector3(.16f, .28f, .16f), Pal.Hazard, false, null, true);
            MakeInteract(latch, Interactable.K.Expansion, index, Vector3.zero, new Vector3(.36f, .40f, .36f));
            h.WingLatches[index] = latch;
            latch.gameObject.SetActive(false);

            var wing = new GameObject("Raft extension").transform;
            wing.SetParent(h.Float, false);
            h.Wings[index] = wing;
            float center = side * (hx + width * .5f - .04f);
            float outer = side * (hx + width - .10f);
            h.WingDecks[index] = Box(wing, "Extension deck", new Vector3(center, -.05f, 0),
                new Vector3(width + .05f, .10f, z * 2), Pal.Timber, true, null, true).GetComponent<Collider>();
            for (float offset = .27f; offset < width; offset += .27f)
                Box(wing, "Deck seam", new Vector3(side * (hx + offset), .002f, 0),
                    new Vector3(.015f, .004f, z * 2), Pal.TimberDark, false, null, true);
            foreach (int end in new[] { -1, 1 })
            {
                Box(wing, "Buoyancy tank", new Vector3(center, -.31f, end * (z - .5f)), new Vector3(width, .43f, .78f), Pal.Teal, true, null, true);
                Box(wing, "End rail", new Vector3(center, 1, end * (z - .06f)), new Vector3(width + .08f, .07f, .06f), Pal.Interact, true, null, true);
                Box(wing, "End mid rail", new Vector3(center, .55f, end * (z - .06f)), new Vector3(width + .08f, .05f, .05f), Pal.Galv, true, null, true);
            }
            Rail(wing, outer, -z, z);
            wing.gameObject.SetActive(false);
        }

        static void Rail(Transform parent, float x, float start, float end)
        {
            float midpoint = (start + end) * .5f, length = end - start;
            Box(parent, "Kerb", new Vector3(x, .06f, midpoint), new Vector3(.08f, .12f, length), Pal.Hazard, true, null, true);
            Box(parent, "Rail", new Vector3(x, 1f, midpoint), new Vector3(.06f, .06f, length), Pal.Interact, true, null, true);
            Box(parent, "Rail mid", new Vector3(x, .55f, midpoint), new Vector3(.04f, .04f, length), Pal.Galv, true, null, true);
            int posts = Mathf.CeilToInt(length / 1.6f);
            for (int i = 0; i <= posts; i++)
                Box(parent, "Stanchion", new Vector3(x, .5f, Mathf.Lerp(start, end, i / (float)posts)), new Vector3(.05f, 1, .05f), Pal.Galv, false, null, true);
        }

        // ================================================================ gangway

        static void BuildGangway(Harbour h)
        {
            var g = new GameObject("Gangway").transform; g.SetParent(h.Shore);
            g.position = L.GangwayQuay;
            h.Gangway = g;
            float len = Mathf.Sqrt(Mathf.Pow(L.GangwayQuay.z - L.GangwayFloatZ, 2) + Mathf.Pow(L.GangwayQuay.y - L.DeckGrounded, 2)) + 0.35f;
            float w = L.GangwayWidth;
            // modelled along +Z from the hinge; SlaGame tilts it to the float's deck each frame
            Box(g, "Walkway", new Vector3(0, 0.03f, len / 2), new Vector3(w, 0.06f, len), Pal.Galv, true, null, true);
            for (float z = 0.3f; z < len; z += 0.35f) Box(g, "Tread", new Vector3(0, 0.07f, z), new Vector3(w - 0.1f, 0.025f, 0.04f), Pal.SteelDark, false, null, true);
            foreach (int s in new[] { -1, 1 })
            {
                Box(g, "Handrail", new Vector3(s * w / 2, 0.95f, len / 2), new Vector3(0.05f, 0.05f, len), Pal.Interact, true, null, true);
                Box(g, "Side", new Vector3(s * w / 2, 0.15f, len / 2), new Vector3(0.04f, 0.25f, len), Pal.Galv, true, null, true);
                for (float z = 0.1f; z < len; z += 1.2f) Box(g, "Post", new Vector3(s * w / 2, 0.5f, z), new Vector3(0.04f, 0.9f, 0.04f), Pal.Galv, false, null, true);
            }
            Box(g, "Roller", new Vector3(0, -0.05f, len - 0.15f), new Vector3(w + 0.1f, 0.1f, 0.1f), Pal.Rubber, false, null, true);
            g.GetComponent<Transform>().localScale = Vector3.one;
        }

        /// <summary>Tilt the gangway so its far end rests on the float's deck.</summary>
        public static void PoseGangway(Harbour h, float floatY)
        {
            float dz = L.GangwayFloatZ - L.GangwayQuay.z, dy = floatY + 0.02f - L.GangwayQuay.y;
            h.Gangway.rotation = Quaternion.Euler(-Mathf.Atan2(dy, dz) * Mathf.Rad2Deg, 0, 0);
        }

        // ================================================================ the workboat and its crane

        static void BuildBoat(Harbour h)
        {
            // the forged Workboat (Tools/PropForge/forge_workboat.py): its CraneBase/Cradle/Board sockets sit on the layout's
            // crane base, cradle and spit end (checked 2026-12-02: within 2 cm), so it drops in at the boat's origin
            var fb = PropLibrary.Spawn("Workboat", h.Shore);
            if (fb != null)
            {
                var t = fb.transform;
                t.position = L.BoatPos; t.rotation = Quaternion.Euler(0, L.BoatYaw, L.BoatHeel);
                h.Boat = t;
                // the transom steps are drawn but carry no collider: an invisible tread so the spit walks straight aboard
                Box(t, "Stern tread", new Vector3(0, -0.05f, -L.BoatLength / 2 - 0.3f), new Vector3(1.2f, 0.1f, 0.6f), Pal.Timber, true, null, true)
                    .GetComponent<Renderer>().enabled = false;
            }
            else BoatGreybox(h);
            BuildCrane(h);
        }

        static void BoatGreybox(Harbour h)
        {
            var b = new GameObject("Workboat (greybox)").transform; b.SetParent(h.Shore);
            b.position = L.BoatPos; b.rotation = Quaternion.Euler(0, L.BoatYaw, L.BoatHeel);
            h.Boat = b;
            float len = L.BoatLength, beam = L.BoatBeam;
            // hull: a blue steel box with a raked bow, a white sheer line, the deck at the boat's origin
            Box(b, "Hull", new Vector3(0, -0.65f, -0.6f), new Vector3(beam, 1.3f, len - 1.6f), Pal.Hull, true, null, true);
            Box(b, "Bow", new Vector3(0, -0.45f, len / 2 - 1.2f), new Vector3(beam * 0.7f, 1.0f, 1.6f), Pal.Hull, true, Quaternion.Euler(-18, 0, 0), true);
            Box(b, "Deck", new Vector3(0, -0.02f, -0.4f), new Vector3(beam - 0.2f, 0.06f, len - 1.8f), Pal.TimberDark, true, null, true);
            foreach (int s in new[] { -1, 1 })
            {
                Box(b, "Bulwark", new Vector3(s * (beam / 2 - 0.05f), 0.25f, 0.6f), new Vector3(0.1f, 0.5f, len - 3.8f), Pal.Hull, true, null, true);
                Box(b, "Sheer", new Vector3(s * (beam / 2 + 0.01f), 0.45f, 0.6f), new Vector3(0.03f, 0.08f, len - 3.8f), Pal.White, false, null, true);
            }
            // laid out like the forged Workboat: wheelhouse forward, an open working deck aft, boarding steps over the stern
            Box(b, "Transom", new Vector3(0, 0.12f, -len / 2 + 0.25f), new Vector3(beam, 0.25f, 0.1f), Pal.Hull, true, null, true);
            Box(b, "Stern step", new Vector3(0, 0.0f, -len / 2 - 0.3f), new Vector3(1.4f, 0.1f, 0.6f), Pal.Timber, true, null, true);
            Box(b, "Wheelhouse", new Vector3(0, 1.1f, len / 2 - 2.0f), new Vector3(2.4f, 2.2f, 1.9f), Pal.White, true, null, true);
            Box(b, "Wheelhouse roof", new Vector3(0, 2.25f, len / 2 - 2.0f), new Vector3(2.6f, 0.12f, 2.1f), Pal.Red, false, null, true);
            Box(b, "Windows", new Vector3(0, 1.55f, len / 2 - 2.96f), new Vector3(2.0f, 0.5f, 0.03f), Pal.Glass, false, null, true);
            Box(b, "Mast", new Vector3(0, 2.5f, 3.0f), new Vector3(0.08f, 2.2f, 0.08f), Pal.Galv, false, null, true);
            Box(b, "Mast light", new Vector3(0, 3.6f, 3.0f), new Vector3(0.14f, 0.14f, 0.14f), Pal.Emit, false, null, true);
            // weed and barnacle tint on the hull comes from the marks shader (it has been under since the start)
            // the cradle the heavy pump sits in (the forged boat has its own)
            var cr = L.CradleCouple;
            Box(h.Shore, "Cradle", cr + new Vector3(0, -0.05f, 0), new Vector3(1.6f, 0.12f, 1.6f), Pal.SteelDark, true, Quaternion.Euler(0, L.BoatYaw, 0));
        }

        /// <summary>The crane: the forged Crane (root = base ring, child Slew about Y, its child Jib luffing about X at
        /// (0, 3.0, 0), Socket_JibTip 11.5 m out: the layout's post and jib) and CraneHook (origin at the cable, Socket_Eye
        /// 0.45 m below: HarbourSim.EyeBelowHook), or the greybox. Views poses Slew and Jib from their rest rotations.</summary>
        static void BuildCrane(Harbour h)
        {
            var cb = L.CraneBase;
            var fc = PropLibrary.Spawn("Crane", h.Shore);
            Transform slew = fc ? PropLibrary.Find(fc.transform, "Slew") : null, jibT = fc ? PropLibrary.Find(fc.transform, "Jib") : null;
            if (fc && slew && jibT)
            {
                fc.transform.SetPositionAndRotation(cb, Quaternion.identity);
                h.CraneTurret = slew; h.CraneJib = jibT;
            }
            else
            {
                if (fc) Object.Destroy(fc);
                CraneGreybox(h, cb);
            }
            var fh = PropLibrary.Spawn("CraneHook", h.Shore);
            if (fh)
            {
                // no collider on the hook: HarbourSim.GroundY casts down from 40 m and found the hook above the load, so
                // the pump "sat down" on its own hook 4.6 m over the pad (slice 2026-12-02)
                foreach (var c in fh.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                h.CraneHook = fh.transform;
            }
            else
            {
                var hook = new GameObject("Crane hook").transform; hook.SetParent(h.Shore);
                h.CraneHook = hook;
                Box(hook, "Block", new Vector3(0, -0.15f, 0), new Vector3(0.3f, 0.3f, 0.2f), Pal.Interact, false, null, true);
                Box(hook, "Hook", new Vector3(0, -0.42f, 0), new Vector3(0.08f, 0.3f, 0.08f), Pal.SteelDark, false, null, true);
            }
            var cable = new GameObject("Crane cable").AddComponent<LineRenderer>();
            cable.transform.SetParent(h.Shore);
            cable.positionCount = 2; cable.widthMultiplier = 0.025f; cable.sharedMaterial = Pal.Unlit(new Color(0.08f, 0.08f, 0.09f));
            cable.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            h.CraneCable = cable;
            // the controls: a steel console beside the base with a yellow lever head (the interaction point; the forged
            // crane's own control stand turns with the slew)
            var cc = L.CraneControls;
            var con = Box(h.Shore, "Crane controls", cc + new Vector3(0, 0.5f, 0), new Vector3(0.36f, 1.0f, 0.3f), Pal.SteelDark, true, Quaternion.Euler(0, L.BoatYaw, 0));
            Box(con.transform, "Lever head", new Vector3(0, 0.55f, 0), new Vector3(1.5f, 0.12f, 1.6f), Pal.Hazard, false, null, true);
            for (int k = -1; k <= 1; k++)
                Box(con.transform, "Lever", new Vector3(k * 0.28f, 0.75f, 0.1f), new Vector3(0.12f, 0.3f, 0.12f), Pal.Interact, false, null, true);
            h.CraneControls = con.transform;
            MakeInteract(con.transform, Interactable.K.CraneControls, 0, Vector3.zero, new Vector3(2.2f, 2.0f, 2.2f));
        }

        static void CraneGreybox(Harbour h, Vector3 cb)
        {
            var ped = Cyl(h.Shore, "Crane pedestal", cb, cb + Vector3.up * L.CranePost, 0.28f, Pal.Hazard);
            var turret = new GameObject("Crane turret").transform; turret.SetParent(h.Shore);
            turret.position = L.CranePostTop;
            h.CraneTurret = turret;
            Box(turret, "Turret", new Vector3(0, 0.25f, -0.2f), new Vector3(0.9f, 0.6f, 1.0f), Pal.Hazard, false, null, true);
            Box(turret, "Winch", new Vector3(0, 0.3f, -0.7f), new Vector3(0.7f, 0.4f, 0.4f), Pal.SteelDark, false, null, true);
            var jib = new GameObject("Crane jib").transform; jib.SetParent(turret, false);
            jib.localPosition = Vector3.zero;   // the hinge is the post top (Layout.JibTip)
            h.CraneJib = jib;
            Box(jib, "Jib", new Vector3(0, 0, L.CraneJib / 2), new Vector3(0.3f, 0.36f, L.CraneJib), Pal.Hazard, false, null, true);
            Box(jib, "Jib tip", new Vector3(0, -0.1f, L.CraneJib), new Vector3(0.36f, 0.5f, 0.3f), Pal.SteelDark, false, null, true);
        }
    }

    /// <summary>Keeps a ladder volume's Ladder top/bottom in world space as the float moves.</summary>
    public sealed class FloatLocal : MonoBehaviour
    {
        Ladder _l; float _b, _t;
        void Awake() { _l = GetComponent<Ladder>(); _b = _l.Bottom; _t = _l.Top; }
        void LateUpdate()
        {
            var ladder = transform.parent;
            _l.Bottom = ladder.TransformPoint(Vector3.up * _b).y;
            _l.Top = ladder.TransformPoint(Vector3.up * _t).y;
        }
    }
}
