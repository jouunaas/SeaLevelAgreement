using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using SLA.Net;
using UnityEngine;

namespace SLA.Dev
{
    /// <summary>
    /// Compatibility probe (Docs/BUILD_PLAN.md M0): Mirror + Telepathy between separate hidden players, with the real
    /// messages (struct arrays, strings). -slaProbe=net -slaRole=host|guest|bogus -slaCapture=dir.
    ///   host  hosts, broadcasts a WorldWire whose sea level is a function of its own clock, logs every value it sent;
    ///   guest joins, logs every snapshot it got, walks its avatar in a circle (the host logs what it receives);
    ///   bogus joins with another protocol string and must be refused with a reason.
    /// Tools/coop.py probe-net starts all three and compares the files.
    /// </summary>
    public sealed class ProbeNet : MonoBehaviour
    {
        readonly StringBuilder _log = new();
        string _dir, _role;
        static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        IEnumerator Start()
        {
            _role = Args.Get("-slaRole", "host");
            _dir = Args.Get("-slaCapture", "Captures/probe-net");
            Capture.Open(_dir);
            var s = Session.Ensure();
            float run = Args.Float("-slaRun", 14f);
            if (_role == "host")
            {
                s.Host();
                var w = new WorldWire { Board = new short[] { 0, 1, 2 }, Racks = new RackWire[2], Reels = new ReelWire[2], Contract = -1, LastDone = -1 };
                Session.SnapshotForJoin = () => w;
                Session.OnPeer = (p, joined) => _log.AppendLine($"peer {p.Id} {p.Name} {(joined ? "joined" : "left")}");
                float t0 = Time.realtimeSinceStartup, next = 0;
                while (Time.realtimeSinceStartup - t0 < run)
                {
                    float t = Time.realtimeSinceStartup - t0;
                    if (t >= next)
                    {
                        next += 1f / 15f;
                        w.SimTime = t;
                        w.Sea = (float)(-0.01 * w.SimTime);
                        w.Banner = "probe " + Time.frameCount;
                        w.Items = new[] { new ItemWire { Kind = ItemKind.IntakeHead, Pos = new Vector3(0, w.Sea, 6), Rot = Quaternion.Euler(0, t * 10, 0), Holder = -1, Mount = 1 } };
                        var list = new System.Collections.Generic.List<PlayerWire>();
                        foreach (var p in Session.Peers.Values) if (p.HasState) list.Add(p.Latest);
                        w.Players = list.ToArray();
                        Session.Broadcast(w);
                        _log.AppendLine($"sent {F(w.SimTime)} {F(w.Sea)}");
                        foreach (var p in Session.Peers.Values)
                            if (p.Id != 0 && p.HasState) _log.AppendLine($"own {p.Id} {p.Latest.Pos.x.ToString("0.000", CultureInfo.InvariantCulture)} {p.Latest.Pos.z.ToString("0.000", CultureInfo.InvariantCulture)}");
                    }
                    yield return null;
                }
                int here = 0; foreach (var p in Session.Peers.Values) if (p.Here) here++;
                _log.AppendLine($"peers_here {here}");
            }
            else
            {
                int snaps = 0;
                Session.OnWorld = (time, w) =>
                {
                    snaps++;
                    _log.AppendLine($"got {F(w.SimTime)} {F(w.Sea)} items {w.Items?.Length ?? 0} players {w.Players?.Length ?? 0} board {w.Board?.Length ?? 0} banner {w.Banner}");
                };
                Session.OnEnded = reason => _log.AppendLine("ended " + reason);   // (retries log "Couldn't reach" first)
                // the host may still be starting: retry until welcomed (or refused for good)
                for (int attempt = 0; attempt < 20 && Session.Self < 0; attempt++)
                {
                    Session.LastEndReason = null;
                    s.Join(Args.Get("-slaJoin", "127.0.0.1"));
                    float w0 = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup - w0 < 2f && Session.Self < 0 && Session.LastEndReason == null) yield return null;
                    if (Session.LastEndReason != null && Session.LastEndReason.Contains("version")) break;
                    if (Session.Self < 0) { s.Leave(); _log.AppendLine("retry " + attempt); yield return new WaitForSecondsRealtime(0.5f); }
                }
                float t0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - t0 < run - 3f)
                {
                    float t = Time.realtimeSinceStartup - t0;
                    Session.SendOwn(new PlayerWire { Pos = new Vector3(Mathf.Cos(t) * 3f, 0.45f, Mathf.Sin(t) * 3f), Yaw = t * 57f });
                    yield return new WaitForSecondsRealtime(1f / 30f);
                }
                _log.AppendLine($"self {Session.Self}");
                foreach (var p in Session.Peers.Values) _log.AppendLine($"roster {p.Id} {p.Name} {(p.Here ? "here" : "gone")}");
                _log.AppendLine($"snapshots {snaps}");
                s.Leave();
            }
            File.WriteAllText(Path.Combine(Capture.Dir, _role + "-result.txt"), _log.ToString());
            Capture.Log("INFO probe-net done " + _role);
            yield return new WaitForSecondsRealtime(0.3f);
            Application.Quit(0);
        }
    }
}
