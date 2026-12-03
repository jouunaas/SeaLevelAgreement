using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SLA
{
    /// <summary>
    /// Frames and reports for automated runs. Offscreen frames go through a URP render request into a RenderTexture,
    /// with a manual volume update so post-processing matches the screen (MoneyBin Capture.RenderOffscreen, adapted).
    /// A hidden window never presents IMGUI, so the HUD is recorded onto a canvas by <see cref="UI.HudRecorder"/>.
    /// The report is plain lines: "CHECK PASS|FAIL name detail", "shot name", "time label ms", "INFO ...".
    /// </summary>
    public static class Capture
    {
        public static string Dir { get; private set; }
        static StreamWriter _report;
        static bool _logged;

        public static void Open(string dir)
        {
            if (_report != null && Dir == Path.GetFullPath(dir)) return;   // already open (a second open hit a sharing violation)
            Dir = Path.GetFullPath(dir);
            Directory.CreateDirectory(Dir);
            _report = new StreamWriter(Path.Combine(Dir, "report.txt"), true) { AutoFlush = true };
            Log($"INFO run {DateTime.Now:yyyy-MM-dd HH:mm:ss} {Application.productName} {Application.version} unity {Application.unityVersion} " +
                $"gpu {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType} cpu {SystemInfo.processorType} screen {Screen.width}x{Screen.height} batch {Application.isBatchMode}");
        }

        public static void Log(string line)
        {
            Debug.Log("[SLA] " + line);
            _report?.WriteLine(line);
        }

        public static bool Check(string name, bool ok, string detail = "")
        {
            Log($"CHECK {(ok ? "PASS" : "FAIL")} {name} {detail}");
            return ok;
        }

        /// <summary>True while URP is drawing a frame. In a window, IMGUI (OnGUI) runs inside the frame, and a render
        /// request submitted there throws "UniversalCameraData has already been created". A hidden batch player never
        /// draws a frame, so only visible runs and real play hit it (found 2026-12-03 by the first visible capture).</summary>
        public static bool InFrame => _frameDepth > 0 && _frameAt == Time.frameCount;   // (a frame that threw never ends: not stuck past it)
        static int _frameDepth, _frameAt = -1;
        static bool _warnedInFrame;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void TrackFrames()
        {
            _frameDepth = 0;
            RenderPipelineManager.beginContextRendering -= Begin; RenderPipelineManager.beginContextRendering += Begin;
            RenderPipelineManager.endContextRendering -= End; RenderPipelineManager.endContextRendering += End;
        }
        static void Begin(ScriptableRenderContext c, System.Collections.Generic.List<Camera> cams)
        {
            if (_frameAt != Time.frameCount) { _frameAt = Time.frameCount; _frameDepth = 0; }
            _frameDepth++;
        }
        static void End(ScriptableRenderContext c, System.Collections.Generic.List<Camera> cams) => _frameDepth = Mathf.Max(0, _frameDepth - 1);

        /// <summary>Render the camera into rt now. Returns false (and renders nothing) when called inside a frame:
        /// render from Update/LateUpdate or a coroutine instead, never from OnGUI.</summary>
        public static bool RenderOffscreen(Camera cam, RenderTexture rt)
        {
            if (InFrame)
            {
                if (!_warnedInFrame) { _warnedInFrame = true; Debug.LogWarning("[SLA] offscreen render asked for inside a frame (OnGUI?): skipped; render from Update instead\n" + Environment.StackTrace); }
                return false;
            }
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            var stack = new RenderPipeline.StandardRequest { destination = rt };
            bool whole = RenderPipeline.SupportsRenderRequest(cam, stack);
            var vm = VolumeManager.instance;
            if (!vm.isInitialized) RenderPipeline.SubmitRenderRequest(cam, request);   // a hidden player builds the pipeline on its first render
            var data = cam.GetComponent<UniversalAdditionalCameraData>();
            if (vm.isInitialized)
            {
                vm.ResetMainStack();
                vm.Update(data && data.volumeTrigger ? data.volumeTrigger : cam.transform, data ? data.volumeLayerMask : (LayerMask)1);
                if (!_logged)
                {
                    _logged = true;
                    var tm = vm.stack.GetComponent<Tonemapping>();
                    Log($"INFO offscreen frames carry post {(data && data.renderPostProcessing ? "on" : "OFF")}, tonemapping {(tm ? tm.mode.value.ToString() : "?")}");
                }
            }
            if (whole) RenderPipeline.SubmitRenderRequest(cam, stack);
            else RenderPipeline.SubmitRenderRequest(cam, request);
            return true;
        }

        /// <summary>Render the camera offscreen at w x h and save a PNG; returns the mean luminance (0..1) for the report.</summary>
        public static float Shot(Camera cam, string name, int w = 1920, int h = 1080)
        {
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture; var prevAspect = cam.aspect;
            cam.targetTexture = rt; cam.aspect = w / (float)h;
            float lum = 0;
            try
            {
                RenderOffscreen(cam, rt);
                lum = SavePng(rt, name);
            }
            finally
            {
                cam.targetTexture = prevTarget; cam.aspect = prevAspect;
                RenderTexture.ReleaseTemporary(rt);
            }
            return lum;
        }

        public static float SavePng(RenderTexture rt, string name)
        {
            var active = RenderTexture.active; RenderTexture.active = rt;
            var frame = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            float lum = 0;
            try
            {
                frame.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); frame.Apply();
                var px = frame.GetPixels32();
                double sum = 0; int step = Math.Max(1, px.Length / 20000);
                int n = 0;
                for (int i = 0; i < px.Length; i += step) { var c = px[i]; sum += (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) / 255.0; n++; }
                lum = (float)(sum / Math.Max(1, n));
                File.WriteAllBytes(Path.Combine(Dir ?? ".", name + ".png"), frame.EncodeToPNG());
            }
            finally { RenderTexture.active = active; UnityEngine.Object.Destroy(frame); }
            Log($"shot {name} meanLum {lum:0.000}");
            return lum;
        }
    }
}
