using UnityEngine;

namespace SLA.Game
{
    /// <summary>
    /// The only object in the only scene. Reads the command line and starts the game (title, or a test/capture/probe
    /// mode). Everything else is built in code from here (the donors' "everything is code" convention).
    /// </summary>
    public sealed class Boot : MonoBehaviour
    {
        void Awake()
        {
            // reports, saves and the wire read the same on every machine (this one is Finnish: decimal commas)
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            Application.targetFrameRate = Args.Int("-slaFps", Args.Automated ? 60 : -1);
            QualitySettings.vSyncCount = Args.Automated ? 0 : 1;
            if (Args.Automated) AudioListener.volume = 0f;   // owner rule: every agent-launched run is muted
            // automated runs always end: a hung probe or test quits itself (exit 3) instead of waiting for a kill
            // (not the owner's Creator, which -Mute alone makes "automated": only its scripted check has a deadline)
            if (Args.Automated && (!Args.Has("-slaCreator") || Args.Has("-slaCreatorCheck"))) StartCoroutine(Watchdog(Args.Float("-slaTimeout", 420f)));
            string probe = Args.Get("-slaProbe");
            if (probe == "ocean") { gameObject.AddComponent<Dev.ProbeOcean>(); return; }
            if (probe == "net") { gameObject.AddComponent<Dev.ProbeNet>(); return; }
            if (Args.Get("-slaTest") == "sim") { gameObject.AddComponent<Dev.SimParity>(); return; }
            // the Character Creator (Character Creator.cmd -> Tools/creator.ps1): no game, no network, no Steam, no saves
            if (Args.Has("-slaCreator")) { gameObject.AddComponent<Creator.CreatorMode>(); return; }
            gameObject.AddComponent<SlaGame>();
        }

        System.Collections.IEnumerator Watchdog(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            Capture.Log($"FAIL watchdog: still running after {seconds:0} s, quitting");
            Application.Quit(3);
        }

        void OnEnable() => Application.logMessageReceived += OnLog;
        void OnDisable() => Application.logMessageReceived -= OnLog;
        static void OnLog(string msg, string stack, LogType type)
        {
            // an exception in an automated run is a failure on the report, not a silent hang
            if (type == LogType.Exception && Args.Automated) Capture.Log("FAIL exception: " + msg + " | " + stack.Split('\n')[0]);
        }
    }
}
