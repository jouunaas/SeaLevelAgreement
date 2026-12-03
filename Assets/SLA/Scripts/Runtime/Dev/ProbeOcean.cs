using System.Collections;
using SLA.World;
using UnityEngine.Rendering.Universal;
using UnityEngine;

namespace SLA.Dev
{
    /// <summary>
    /// Compatibility probe (Docs/BUILD_PLAN.md M0): the ported Thalassophobia ocean in a fresh URP project at dock eye
    /// height, against a sloped shore with pilings, a deck and a quay wall, swept through the slice's sea levels.
    /// Writes frames + report to -slaCapture=dir and quits. Run: Tools/sla.sh probe-ocean.
    /// </summary>
    public sealed class ProbeOcean : MonoBehaviour
    {
        Camera _cam;
        IEnumerator Start()
        {
            Capture.Open(Args.Get("-slaCapture", "Captures/probe-ocean"));
            var look = Look.Build(0f);
            var stage = new GameObject("Probe stage").transform;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            Material M(Color c, float smooth = 0.2f) { var m = new Material(lit); m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); return m; }
            // pilings on SLA/Stylized: the salt line at the start level and the wet band follow the sweep
            var pilingMat = new Material(Shader.Find("SLA/Stylized"));
            pilingMat.SetColor("_BaseColor", new Color(0.86f, 0.80f, 0.67f)); pilingMat.SetFloat("_Smoothness", 0.38f);
            // a sloped bed: shore at z=-14 (y +1.5), basin at z=+40 (y -6)
            var bed = new GameObject("Bed", typeof(MeshFilter), typeof(MeshRenderer));
            bed.transform.SetParent(stage);
            bed.GetComponent<MeshFilter>().sharedMesh = Slope(120, 90, 1f, (x, z) => Mathf.Lerp(1.5f, -6f, Mathf.InverseLerp(-14f, 40f, z)) + Mathf.Sin(x * 0.21f) * 0.25f + Mathf.Sin(z * 0.37f + x * 0.1f) * 0.18f);
            bed.GetComponent<MeshRenderer>().sharedMaterial = M(new Color(0.62f, 0.55f, 0.42f));
            // four pilings, a deck at +0.45, a quay wall
            for (int i = 0; i < 4; i++)
            {
                var p = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                p.transform.SetParent(stage);
                p.transform.position = new Vector3(i % 2 == 0 ? -2.6f : 2.6f, -2f, i < 2 ? 2f : 12f);
                p.transform.localScale = new Vector3(0.45f, 5f, 0.45f);
                p.GetComponent<Renderer>().sharedMaterial = pilingMat;
            }
            // the first forged prop through the real pipeline: on the deck, and hung off the deck end across the waterline
            var head1 = PropLibrary.Spawn("IntakeHead", stage);
            var head2 = PropLibrary.Spawn("IntakeHead", stage);
            Capture.Check("prop_library", head1 != null, "IntakeHead from Resources/SLA/PropLibrary");
            if (head1)
            {
                head1.transform.SetPositionAndRotation(new Vector3(0.3f, 0.45f, 12.2f), Quaternion.Euler(0, 200f, 0));
                head2.transform.SetPositionAndRotation(new Vector3(-1.2f, -0.45f, 13.9f), Quaternion.Euler(0, 160f, 0));
                var grip = PropLibrary.Socket(head1.transform, "Grip");
                Capture.Log($"INFO IntakeHead grip socket world {grip.position} (want deck +0.69 m)");
            }
            var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deck.transform.SetParent(stage); deck.transform.position = new Vector3(0, 0.3f, 7f); deck.transform.localScale = new Vector3(5.6f, 0.3f, 13f);
            deck.GetComponent<Renderer>().sharedMaterial = M(new Color(0.55f, 0.47f, 0.38f));
            var quay = GameObject.CreatePrimitive(PrimitiveType.Cube);
            quay.transform.SetParent(stage); quay.transform.position = new Vector3(0, -1.5f, -4f); quay.transform.localScale = new Vector3(40f, 8f, 3f);
            quay.GetComponent<Renderer>().sharedMaterial = M(new Color(0.58f, 0.57f, 0.53f));

            _cam = new GameObject("Probe camera").AddComponent<Camera>();
            _cam.tag = "MainCamera";
            _cam.fieldOfView = 70f; _cam.nearClipPlane = 0.05f; _cam.farClipPlane = 3000f;
            var data = _cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true; data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            _cam.transform.SetPositionAndRotation(new Vector3(0.6f, 0.45f + 1.65f, 9.5f), Quaternion.Euler(9f, 8f, 0f));

            // let the FFT spin up and readbacks arrive
            for (int i = 0; i < 90; i++) yield return null;
            Capture.Check("ocean_fft", look.Ocean.Sim != null && look.Ocean.Sim.HasReadback, $"sim {(look.Ocean.Sim != null)} readback {(look.Ocean.Sim != null && look.Ocean.Sim.HasReadback)} compute {SystemInfo.supportsComputeShaders}");
            foreach (float level in new[] { 0f, -0.5f, -1f, -2f, -3f, -4f })
            {
                look.SeaLevel = level;
                for (int i = 0; i < 20; i++) yield return null;
                // wave height: rms and peak of the surface about the mean over a 6x6 grid, 4 m apart, near the dock
                double sum = 0, sq = 0; float peak = 0; int k = 0;
                for (int gx = 0; gx < 6; gx++) for (int gz = 0; gz < 6; gz++)
                {
                    float d = look.Ocean.HeightAt(-10f + gx * 4f, 14f + gz * 4f) - level;
                    sum += d; sq += d * d; peak = Mathf.Max(peak, Mathf.Abs(d)); k++;
                }
                Capture.Log($"INFO level {level:0.0} waves rms {System.Math.Sqrt(sq / k):0.000} m peak {peak:0.000} m mean offset {sum / k:0.000} m");
                Capture.Shot(_cam, $"ocean_{-level * 10:00}");
            }
            // a look down at the pilings from the deck edge (contact foam, refraction, caustics on the bed)
            look.SeaLevel = -1f;
            _cam.transform.SetPositionAndRotation(new Vector3(2.4f, 2.1f, 12.5f), Quaternion.Euler(42f, 150f, 0f));
            for (int i = 0; i < 20; i++) yield return null;
            Capture.Shot(_cam, "ocean_lookdown_10");
            // close-up of both heads (palette, vertex AO, the salt line and wet band on the hung one)
            _cam.transform.SetPositionAndRotation(new Vector3(1.6f, 1.25f, 10.6f), Quaternion.Euler(24f, -42f, 0f));
            for (int i = 0; i < 10; i++) yield return null;
            Capture.Shot(_cam, "prop_closeup_10");
            // the drained harbour's marks: a piling and the hung head side-on at -2 m (salt line at 0, silt, wet band)
            look.SeaLevel = -2f;
            _cam.transform.position = new Vector3(-6.5f, 0.4f, 8.5f);
            _cam.transform.LookAt(new Vector3(-2.6f, -0.9f, 12f));
            for (int i = 0; i < 20; i++) yield return null;
            Capture.Shot(_cam, "marks_20");
            // the waterline on the sloped shore from low down
            look.SeaLevel = -2f;
            _cam.transform.SetPositionAndRotation(new Vector3(-8f, -0.4f, 1f), Quaternion.Euler(8f, 20f, 0f));
            for (int i = 0; i < 20; i++) yield return null;
            Capture.Shot(_cam, "ocean_shoreline_20");
            // frame time at gameplay height (offscreen, not acceptance)
            look.SeaLevel = 0f;
            _cam.transform.SetPositionAndRotation(new Vector3(0.6f, 2.1f, 9.5f), Quaternion.Euler(9f, 8f, 0f));
            var rt = RenderTexture.GetTemporary(1920, 1080, 24);
            _cam.targetTexture = rt;
            float t0 = Time.realtimeSinceStartup; int frames = 0;
            while (frames < 120) { Capture.RenderOffscreen(_cam, rt); frames++; yield return null; }
            float ms = (Time.realtimeSinceStartup - t0) / frames * 1000f;
            Capture.Log($"time probe_offscreen_1080p {ms:0.0} ms/frame over {frames} frames (offscreen, not acceptance)");
            _cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
            Capture.Log("INFO probe done");
            Application.Quit(0);
        }

        static Mesh Slope(float w, float d, float cell, System.Func<float, float, float> h)
        {
            int nx = Mathf.CeilToInt(w / cell) + 1, nz = Mathf.CeilToInt(d / cell) + 1;
            var v = new Vector3[nx * nz]; var t = new int[(nx - 1) * (nz - 1) * 6];
            for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++)
            {
                float wx = -w / 2 + x * cell, wz = -14f - 6f + z * cell;
                v[z * nx + x] = new Vector3(wx, h(wx, wz), wz);
            }
            int k = 0;
            for (int z = 0; z < nz - 1; z++) for (int x = 0; x < nx - 1; x++)
            {
                int a = z * nx + x;
                t[k++] = a; t[k++] = a + nx; t[k++] = a + 1; t[k++] = a + 1; t[k++] = a + nx; t[k++] = a + nx + 1;
            }
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, vertices = v, triangles = t };
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }
}
