"""Multi-process tests of the built player (hidden, muted, never focused): Tools/sla.sh probe-net | coop | ...

  py -3.11 Tools/coop.py <scenario> <exe> <outdir> [extra player args]

Each role runs as its own hidden process (Tools/run_hidden.py) with -batchmode, its own capture folder
<outdir>/<role>/ and a distinct -slaName / -slaPid. Roles write <role>-result.txt; this script compares them and
writes <outdir>/summary.txt (PASS/FAIL lines). Exit code 1 on any FAIL.

SLA_VISIBLE=1 in the environment (sla.sh --visible) opens each role in a real, muted 640x360 window the owner can watch,
tiled by role and never activated (Tools/run_visible.py), with no -batchmode. Frames are rendered offscreen at
1920x1080 either way, so the evidence is the same. The game's saved window size/position is put back after every
test, hidden or visible (players write it on exit).
"""
import os
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
VISIBLE = os.environ.get("SLA_VISIBLE") == "1"
SLOTS = {"host": 0, "guest": 1, "late": 2, "guest2": 2, "bogus": 2, "rejoin": 3, "guest3": 3, "solo": 4, "load": 4}


def without_size(args):
    """args minus any -screen-width/-screen-height pair (the player takes the first it sees)."""
    out, skip = [], False
    for a in args:
        if skip:
            skip = False
        elif a in ("-screen-width", "-screen-height"):
            skip = True
        else:
            out.append(a)
    return out


def launch(exe, out, role, args, delay=0.0, pid=None):
    d = os.path.join(out, role)
    os.makedirs(d, exist_ok=True)
    if VISIBLE:   # owner-requested: a muted window that does not take focus, tiled by role; no -batchmode
        run = [sys.executable, os.path.join(HERE, "run_visible.py"), "--slot", str(SLOTS.get(role, 5)), "--", exe,
               "-slaMute", "-screen-fullscreen", "0"]
        args = without_size(args) + ["-screen-width", "640", "-screen-height", "360"]
    else:
        run = [sys.executable, os.path.join(HERE, "run_hidden.py"), exe, "-batchmode"]
    cmd = run + ["-slaCapture=" + d, "-slaRole=" + role,
           "-slaName=" + role.capitalize(), "-slaPid=" + (pid or "pid-" + role)] +           ([] if "-screen-width" in args else ["-screen-width", "1280", "-screen-height", "720"]) +           ["-logFile", os.path.join(d, "player.log")] + list(args)   # the player takes the first -screen-width it sees
    if delay:
        time.sleep(delay)
    return subprocess.Popen(cmd, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)


def read(out, role):
    p = os.path.join(out, role, role + "-result.txt")
    return open(p, encoding="utf-8").read().splitlines() if os.path.exists(p) else []


def probe_net(exe, out, extra):
    procs = [launch(exe, out, "host", ["-slaProbe=net", "-slaRun=14"] + extra),
             launch(exe, out, "guest", ["-slaProbe=net", "-slaRun=14"] + extra, 0.5),
             launch(exe, out, "bogus", ["-slaProbe=net", "-slaRun=10", "-slaProtocol=sla-0-old"] + extra, 0.2)]
    for p in procs:
        p.wait(timeout=120)
    host, guest, bogus = read(out, "host"), read(out, "guest"), read(out, "bogus")
    checks = []
    sent = {tuple(l.split()[1:3]) for l in host if l.startswith("sent ")}
    got = [tuple(l.split()[1:3]) for l in guest if l.startswith("got ")]
    match = sum(1 for g in got if g in sent)
    checks.append((len(got) >= 100 and match == len(got),
                   f"guest snapshots {len(got)} (>= 100), every (time, sea level) identical to one the host sent: {match}/{len(got)}"))
    seas = [float(g[1]) for g in got]
    checks.append((all(b <= a for a, b in zip(seas, seas[1:])), "guest saw the sea level only fall, in order"))
    full = [l for l in guest if l.startswith("got ") and "items 1" in l and "board 3" in l and "banner probe" in l]
    checks.append((len(full) == len(got) and len(got) > 0, f"struct arrays and strings intact in {len(full)}/{len(got)} snapshots"))
    own = [l for l in host if l.startswith("own 1 ")]
    radii = [(float(l.split()[2]) ** 2 + float(l.split()[3]) ** 2) ** 0.5 for l in own]
    checks.append((len(own) > 50 and all(abs(r - 3.0) < 0.01 for r in radii), f"host received the guest's avatar {len(own)} times, on its 3 m circle"))
    checks.append(("self 1" in guest, "guest welcomed as player 1"))
    checks.append((any(l.startswith("roster 0 Host") for l in guest) and any(l.startswith("roster 1 Guest") for l in guest), "guest roster has Host (0) and Guest (1)"))
    ended = [l for l in bogus if l.startswith("ended ")]
    checks.append((len(ended) >= 1 and "different version" in ended[-1] and not any(l.startswith("got ") for l in bogus),
                   "wrong-version client refused with a reason, received no world: " + (ended[-1] if ended else "(no end)")))
    checks.append((any(l.startswith("peer 1 Guest joined") for l in host) and not any("Bogus joined" in l for l in host), "host admitted Guest, not Bogus"))
    return checks


def role_checks(out, role):
    lines = read(out, role)
    checks = [(l.startswith("CHECK PASS"), role + ": " + l.split(" ", 2)[2]) for l in lines if l.startswith("CHECK ")]
    if not any(l.startswith("RESULT") for l in lines):
        checks.append((False, role + ": no RESULT line (crashed or timed out: see " + role + "/player.log)"))
    return checks


def first(exe, out, extra):
    """The cut line: host + guest reach the first intake failure on the real ocean (host bot plays, guest watches)."""
    procs = [launch(exe, out, "host", ["-slaTest=first", "-slaHost", "-slaExpect=2", "-slaSpeed=8", "-slaTimeout=360"] + extra),
             launch(exe, out, "guest", ["-slaTest=first", "-slaJoin=127.0.0.1", "-slaTimeout=360"] + extra, 4.0)]
    for p in procs:
        p.wait(timeout=420)
    return role_checks(out, "host") + role_checks(out, "guest")


def first_solo(exe, out, extra):
    p = launch(exe, out, "host", ["-slaTest=first", "-slaSolo", "-slaSpeed=8", "-slaTimeout=300"] + extra)
    p.wait(timeout=360)
    return role_checks(out, "host")


def slice_solo(exe, out, extra):
    p = launch(exe, out, "host", ["-slaTest=slice", "-slaSolo", "-slaSpeed=8", "-slaTimeout=900"] + extra)
    p.wait(timeout=960)
    return role_checks(out, "host")


def datacenter(exe, out, extra):
    p = launch(exe, out, "host", ["-slaTest=datacenter", "-slaSolo", "-slaSpeed=8", "-slaTimeout=480"] + extra)
    p.wait(timeout=540)
    return role_checks(out, "host")


def startup(exe, out, extra):
    p = launch(exe, out, "host", ["-slaTest=startup", "-slaSolo", "-slaTimeout=250"] + extra)
    p.wait(timeout=310)
    return role_checks(out, "host")


def wait_file(path, seconds, procs=()):
    t0 = time.time()
    while not os.path.exists(path) and time.time() - t0 < seconds:
        if procs and all(p.poll() is not None for p in procs):
            break
        time.sleep(0.25)
    return os.path.exists(path)


def startup_coop(exe, out, extra):
    port = 17888
    host = launch(exe, out, "host", ["-slaTest=startup-coop", "-slaHost", f"-slaPort={port}", "-slaTimeout=250",
        "-slaSave=" + os.path.join(out, "host-harbour.json"), "-slaProfile=" + os.path.join(out, "host-profile.json")] + extra)
    if not wait_file(os.path.join(out, "host", "invite.go"), 180, (host,)):
        host.wait(timeout=260)
        return role_checks(out, "host") + [(False, "guest: host never reached the live tutorial invite")]
    guest = launch(exe, out, "guest", ["-slaTest=startup-coop", f"-slaJoin=127.0.0.1:{port}", "-slaTimeout=60",
        "-slaSave=" + os.path.join(out, "guest-harbour.json"), "-slaProfile=" + os.path.join(out, "guest-profile.json")] + extra)
    guest.wait(timeout=70)
    host.wait(timeout=90)
    return role_checks(out, "host") + role_checks(out, "guest")


def syncs(out, role):
    rows = []
    for l in read(out, role):
        if not l.startswith("SYNC "):
            continue
        f = l.split()
        rows.append({f[i]: f[i + 1] for i in range(1, len(f) - 1, 2)})
    return rows


def sync_checks(out, a, b, label):
    # Pair every SYNC line of b with a's nearest in harbour time; the discrete state must match, the sea within 5 mm.
    A, B = syncs(out, a), syncs(out, b)
    if not A or not B:
        return [(False, f"{label}: no SYNC lines ({a} {len(A)}, {b} {len(B)})")]
    keys = ("contract", "flags", "head", "flt", "crate", "racks", "reels", "jobs", "hardware", "linked", "public")
    pairs, bad = 0, []
    for r in B:
        t = float(r["t"])
        n = min(A, key=lambda x: abs(float(x["t"]) - t))
        dt = abs(float(n["t"]) - t)
        if dt > 0.6:
            continue
        pairs += 1
        # A discrete event (a job paid, a latch) can fall between two of a's samples: b's state must then equal
        # the whole state of a's sample just before or just after b's harbour time, not a mix of the two.
        before = [x for x in A if float(x["t"]) <= t]
        after = [x for x in A if float(x["t"]) >= t]
        brackets = ([before[-1]] if before else []) + ([after[0]] if after else [])
        state = tuple(r[k] for k in keys)
        if not any(tuple(x[k] for k in keys) == state for x in brackets if abs(float(x["t"]) - t) <= 1.2):
            for k in keys:
                if r[k] != n[k]:
                    bad.append(f"t {t:.2f} {k} {b}={r[k]} {a}={n[k]}")
        if abs(float(r["sea"]) - float(n["sea"])) > 0.005 + 0.003 * dt:
            bad.append(f"t {t:.2f} sea {b}={r['sea']} {a}={n['sea']}")
        if abs(float(r["float"]) - float(n["float"])) > 0.005:
            bad.append(f"t {t:.2f} float {b}={r['float']} {a}={n['float']}")
        near = [x for x in A if abs(float(x["t"]) - t) < 3.0]
        if r["money"] not in {x["money"] for x in near}:
            bad.append(f"t {t:.2f} money {b}={r['money']} {a} nearby={sorted({x['money'] for x in near})}")
    return [(pairs >= 10 and not bad, f"{label}: {pairs} paired SYNC lines (harbour time within 0.6 s), {len(bad)} mismatches" + (": " + "; ".join(bad[:4]) if bad else ""))]


def coop(exe, out, extra):
    # Host + guest + a late joiner who arrives after the floating intake and the second rack, with the sea 0.6 m down.
    host = launch(exe, out, "host", ["-slaTest=coop", "-slaHost", "-slaExpect=2", "-slaSpeed=8", "-slaTimeout=420"] + extra)
    guest = launch(exe, out, "guest", ["-slaTest=coop", "-slaJoin=127.0.0.1", "-slaTimeout=420"] + extra, 4.0)
    late = None
    if wait_file(os.path.join(out, "late.go"), 330, (host,)):
        late = launch(exe, out, "late", ["-slaTest=coop", "-slaJoin=127.0.0.1", "-slaTimeout=120"] + extra)
    for p in (host, guest, late):
        if p:
            p.wait(timeout=480)
    checks = role_checks(out, "host") + role_checks(out, "guest")
    checks += role_checks(out, "late") if late else [(False, "late: never launched (the host wrote no late.go)")]
    checks += sync_checks(out, "host", "guest", "guest agrees with host")
    if late:
        checks += sync_checks(out, "host", "late", "late joiner agrees with host")
    return checks


def drop(exe, out, extra):
    # A guest's game dies while it holds the intake; the same participant rejoins and gets its slot back.
    host = launch(exe, out, "host", ["-slaTest=drop", "-slaHost", "-slaExpect=2", "-slaSpeed=2", "-slaTimeout=300"] + extra)
    guest = launch(exe, out, "guest", ["-slaTest=drop", "-slaJoin=127.0.0.1", "-slaTimeout=200"] + extra, 4.0)
    try:
        guest.wait(timeout=200)
    except subprocess.TimeoutExpired:
        pass
    time.sleep(3.0)
    rejoin = launch(exe, out, "rejoin", ["-slaTest=drop", "-slaJoin=127.0.0.1", "-slaTimeout=120"] + extra, pid="pid-guest")
    for p in (host, rejoin):
        p.wait(timeout=360)
    return role_checks(out, "host") + role_checks(out, "guest") + role_checks(out, "rejoin")


def coopfour(exe, out, extra):
    # Host + three guests; two of them press BUY on the same rack at the same moment: one purchase.
    procs = [launch(exe, out, "host", ["-slaTest=coopfour", "-slaHost", "-slaExpect=4", "-slaTimeout=240"] + extra)]
    for i, role in enumerate(["guest", "guest2", "guest3"]):
        procs.append(launch(exe, out, role, ["-slaTest=coopfour", "-slaJoin=127.0.0.1", "-slaTimeout=200"] + extra, 4.0 if i == 0 else 1.0))
    for p in procs:
        p.wait(timeout=300)
    checks = sum((role_checks(out, r) for r in ("host", "guest", "guest2", "guest3")), [])
    buys = [l for r in ("guest2", "guest3") for l in read(out, r) if l.startswith("BUY ")]
    checks.append((sorted(buys) == ["BUY bought", "BUY refused"], f"exactly one of the two buyers bought, the other was told who had: {buys}"))
    return checks


def save(exe, out, extra):
    # Play, save, quit; start again with -slaContinue: the harbour comes back as it was.
    path = os.path.join(out, "harbour.json")
    p = launch(exe, out, "host", ["-slaTest=save", "-slaSolo", "-slaSpeed=8", "-slaSave=" + path, "-slaTimeout=200"] + extra)
    p.wait(timeout=240)
    q = launch(exe, out, "load", ["-slaTest=save", "-slaSolo", "-slaContinue", "-slaSave=" + path, "-slaTimeout=60"] + extra)
    q.wait(timeout=90)
    checks = role_checks(out, "host") + role_checks(out, "load")
    saved = [l[6:] for l in read(out, "host") if l.startswith("SAVED ")]
    loaded = [l[7:] for l in read(out, "load") if l.startswith("LOADED ")]
    if saved and loaded:
        s_head, s_items = saved[-1].split(" items ")
        l_head, l_items = loaded[-1].split(" items ")
        s, l = s_head.split(), l_head.split()
        sd, ld = dict(zip(s[0::2], s[1::2])), dict(zip(l[0::2], l[1::2]))
        diff = [k for k in sd if sd.get(k) != ld.get(k)]
        ok = not diff and s_items == l_items
        checks.append((ok, f"continue matches the save: {len(sd)} fields and {len(s_items.split())} items" + (f", differs in {diff}" if diff else "") + ("" if s_items == l_items else f", items {s_items} vs {l_items}")))
    else:
        checks.append((False, f"no SAVED/LOADED lines ({len(saved)}, {len(loaded)})"))
    return checks


def founder(exe, out, extra):
    # The founder over the network: host + guest + a late joiner with fixture identities (validated by the host after a
    # delay), outfits from their own profile files, the voice path fed by a speech fixture (no microphone). Then the
    # guest's process ends and the same participant joins again from its saved profile (reconnect). Last, a solo run:
    # the title screen's wardrobe, clocking in alone, and leaving to the title and back (a scene reload).
    # Every role saves its harbour into the capture folder (-slaSave): a test never touches the owner's save.
    fx = ["-slaTest=founder"]
    prof = lambda r: "-slaProfile=" + os.path.join(out, r + "-profile.json")
    save = lambda r: "-slaSave=" + os.path.join(out, r + "-harbour.json")
    for r in ("host", "guest", "late", "solo"):
        for f in (r + "-profile.json", r + "-harbour.json"):
            if os.path.exists(os.path.join(out, f)):
                os.remove(os.path.join(out, f))
    host = launch(exe, out, "host", fx + ["-slaHost", "-slaExpect=2", "-slaTimeout=360", "-slaFixtureId=0", "-slaOutfit=0,none", prof("host"), save("host")] + extra)
    guest = launch(exe, out, "guest", fx + ["-slaJoin=127.0.0.1", "-slaTimeout=300", "-slaFixtureId=1", "-slaOutfit=1,cap", "-slaVoiceFeed=talk", prof("guest"), save("guest")] + extra, 4.0)
    late = rejoin = None
    if wait_file(os.path.join(out, "late.go"), 240, (host,)):
        late = launch(exe, out, "late", fx + ["-slaJoin=127.0.0.1", "-slaTimeout=240", "-slaFixtureId=2", "-slaOutfit=2,fedora_xl", "-slaVoiceFeed=talk", prof("late"), save("late")] + extra)
    try:
        guest.wait(timeout=300)
    except subprocess.TimeoutExpired:
        pass
    if os.path.exists(os.path.join(out, "rejoin.go")):
        time.sleep(2.0)
        # the guest's participant again: no -slaOutfit, so the outfit can only come from the profile the guest saved
        rejoin = launch(exe, out, "rejoin", fx + ["-slaJoin=127.0.0.1", "-slaTimeout=150", "-slaFixtureId=1", prof("guest"), save("rejoin")] + extra, pid="pid-guest")
    for p in (host, late, rejoin):
        if p:
            p.wait(timeout=400)
    solo = launch(exe, out, "solo", fx + ["-slaTimeout=200", "-slaOutfit=3,cap", prof("solo"), save("solo")] + extra)
    solo.wait(timeout=240)
    checks = role_checks(out, "host") + role_checks(out, "guest")
    checks += role_checks(out, "late") if late else [(False, "late: never launched (the host wrote no late.go)")]
    checks += role_checks(out, "rejoin") if rejoin else [(False, "rejoin: never launched (the host wrote no rejoin.go)")]
    checks += role_checks(out, "solo")
    return checks


def bench(exe, out, extra):
    """The busy-moment bench. Hidden + batchmode by default: those numbers are NOT acceptance (TOOL_GUIDE). With
    --visible it opens a real, muted 1920x1080 window: run that only with the owner's go-ahead, at their desk."""
    visible = "--visible" in extra or VISIBLE
    extra = [a for a in extra if a != "--visible"]
    args = ["-slaTest=bench", "-slaSolo", "-slaSpeed=8", "-slaFps=-1", "-slaTimeout=240"] + extra
    if visible:
        d = os.path.join(out, "host")
        os.makedirs(d, exist_ok=True)
        cmd = [exe, "-slaCapture=" + d, "-slaRole=host", "-slaName=Host", "-slaMute", "-screen-fullscreen", "0",
               "-screen-width", "1920", "-screen-height", "1080", "-logFile", os.path.join(d, "player.log")] + args
        p = subprocess.Popen(cmd, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    else:
        p = launch(exe, out, "host", args + ["-screen-width", "1920", "-screen-height", "1080"])
    p.wait(timeout=300)
    checks = role_checks(out, "host")
    for l in read(out, "host"):
        if l.startswith("BENCH ") or " worst frames:" in l or l.startswith("INFO bench run"):
            print(l)
    checks.append((True, "run kind: " + ("VISIBLE window (owner-approved run)" if visible else "hidden batchmode: not an acceptance number")))
    return checks


def main():
    scenario, exe, out = sys.argv[1], sys.argv[2], sys.argv[3]
    extra = sys.argv[4:]
    os.makedirs(out, exist_ok=True)
    t0 = time.time()
    # every player writes its window size/position into the game's registry key on exit, hidden ones included:
    # put the owner's values back after any test (Tools/run_visible.py)
    sys.path.insert(0, HERE)
    import run_visible
    snap = run_visible.window_prefs_snapshot()
    try:
        checks = {"probe-net": probe_net, "first": first, "first-solo": first_solo, "slice": slice_solo,
              "coop": coop, "drop": drop, "coopfour": coopfour, "save": save, "bench": bench, "founder": founder,
              "datacenter": datacenter, "startup": startup, "startup-coop": startup_coop}[scenario](exe, out, extra)
    finally:
        run_visible.window_prefs_restore(snap)
    lines = [("PASS " if ok else "FAIL ") + text for ok, text in checks]
    lines.append(f"INFO {scenario} took {time.time() - t0:.0f} s" + (" (visible windows)" if VISIBLE else ""))
    open(os.path.join(out, "summary.txt"), "w", encoding="utf-8").write("\n".join(lines) + "\n")
    print("\n".join(lines))
    sys.exit(0 if all(ok for ok, _ in checks) else 1)


if __name__ == "__main__":
    main()
