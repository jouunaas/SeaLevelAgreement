"""(2026-11-20, CHAR-08) Profiles from the command line (kit python; creator.sh calls it):

  python profiles.py list                                  every profile, its kind and its steps
  python profiles.py new head <name> <file> [size=0.45]    a head profile: the file copied into source/
  python profiles.py new body <name> <file> [height=1.75] [turn=0] [center=x,y]   a body profile from a full Tripo model
  python profiles.py new character <name> <head> <body>    a character profile (a head and a body by name)
  python profiles.py ready <kind> <name>                   the setup done (every step before it done)
  python profiles.py step <kind> <name> <step>             a step marked done by hand
  python profiles.py uninstall <character>                 out of the game's files (and its pool); the profile stays
  python profiles.py pool [list]                           the game's characters (the pool), in the lobby's order
  python profiles.py pool add <character> [name=NAME] [at=N]   into the game (installed first); again = rename / move
  python profiles.py pool remove <character>               out of the game (it stays installed: the Workshop keeps it)
      The pool is Assets/Characters/Cast/Resources/Cast/cast_pool.txt ("<id> = <NAME>" a line; CastActor reads it): the
      lobby, the car, the seats, the bots and the network pick from it. Build the player after a change.
"""
import re
import shutil
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import common

a = sys.argv[1:]
RES = common.WORK.parent / "Assets" / "Characters" / "Cast" / "Resources" / "Cast"
POOL = RES / "cast_pool.txt"
POOL_HEAD = ["# The game's characters: the lobby, the car, the seats, the bots and the network pick from these, in this order.",
             "#   <id> = <the name the players see>",
             "# Add or remove a character here, or with the Character Creator's \"Add to the game\" step",
             "# (CharacterWork/Creator/creator.sh character <id> pool add name=<NAME> | pool remove), then build the player.",
             "# An id must be installed (Resources/Cast/<id>.fbx + <id>_library.json). Every player of a network game needs the same list."]


def pool_read():
    """(the comment lines before the first character, [[id, NAME], ...]) - the same reading as CastActor.ReadPool"""
    head, ents = [], []
    for x in (POOL.read_text(encoding="utf-8-sig").splitlines() if POOL.exists() else []):
        s = x.split("#", 1)[0].strip()
        if not s:
            if not ents and x.strip(): head.append(x.rstrip())
            continue
        i, _, n = s.partition("=")
        if i.strip(): ents.append([i.strip(), n.strip()])
    return head or list(POOL_HEAD), ents


def pool_write(head, ents):
    common.write_whole(POOL, "\n".join(head + [("%s = %s" % (i, n)) if n else i for i, n in ents]) + "\n", newline="\n")


def installed(i): return (RES / (i + ".fbx")).exists() and (RES / (i + "_library.json")).exists()


if not a or a[0] == "list":
    for kind, sub in common.KINDS.items():
        d = common.PROFILES / sub
        for p in sorted(d.iterdir()) if d.exists() else []:
            prof = common.load(kind, p.name)
            if not prof: continue
            st = prof.get("steps", {})
            print("%-9s %-20s %s" % (kind, p.name, " ".join("%s:%s" % (s, st.get(s, {}).get("status", "-")) for s in common.STEPS[kind])))
    sys.exit(0)
if a[0] == "new":
    kind, name = a[1], a[2]; rest = a[3:]; opt = dict(x.split("=", 1) for x in rest if "=" in x); pos = [x for x in rest if "=" not in x]
    d = common.folder(kind, name)
    assert not (d / "profile.json").exists(), "%s %s exists already (a profile is never overwritten)" % (kind, name)
    prof = dict(kind=kind, name=name, created=common.now(), steps={})
    if kind == "body" and opt.get("legacy"):                               # (a body of the frozen cast: CharacterWork/Cast/<Name>)
        assert (common.WORK / "Cast" / opt["legacy"] / (opt["legacy"] + ".blend")).exists(), "no cast member %s" % opt["legacy"]
        prof["legacy"] = opt["legacy"]
    elif kind in ("head", "body"):
        src = Path(pos[0]); assert src.exists(), "no file %s" % src
        (d / "source").mkdir(parents=True, exist_ok=True)
        dst = d / "source" / src.name.replace(" ", "_"); shutil.copy2(src, dst)
        prof["source"] = "source/" + dst.name
        if kind == "head": prof["size"] = float(opt.get("size", 0.45))
        else:
            prof["height"] = float(opt.get("height", 1.75))
            if opt.get("turn"): prof["turn"] = float(opt["turn"])                     # (degrees about Z: the body faces -Y)
            if opt.get("center"): prof["center"] = [float(c) for c in opt["center"].split(",")]   # (metres: x, y)
    else:
        prof["head"], prof["body"] = pos[0], pos[1]
        assert common.load("head", pos[0]), "no head %s" % pos[0]; assert common.load("body", pos[1]), "no body %s" % pos[1]
        if (common.load("body", pos[1]).get("steps", {}).get("headoff") or {}).get("status") == "done":   # (CHAR-14: its head cut off by hand)
            prof["join"] = dict(kind="bridge", snap=True)
    for sub in ("build", "paint", "tune"): (d / sub).mkdir(parents=True, exist_ok=True)
    common.save(kind, name, prof); common.log("%s %s made: %s" % (kind, name, d))
elif a[0] == "ready":
    kind, name = a[1], a[2]; prof = common.load(kind, name); st = prof.get("steps", {})
    missing = [s for s in common.STEPS[kind][:-1] if st.get(s, {}).get("status") != "done"]
    assert not missing, "%s %s is not ready: %s not done" % (kind, name, ", ".join(missing))
    common.step_done(kind, name, "ready"); prof = common.load(kind, name); prof["status"] = "ready"; common.save(kind, name, prof)
    common.log("%s %s is ready" % (kind, name))
elif a[0] == "refresh":                                                    # (2026-11-22) what `creator.sh refresh` runs, one line each
    # every Creator body's steps from its first stale one (a changed tool marks them so: RIG makes POSES and READY stale),
    # then every INSTALLED character (Resources/Cast/creator_cast.txt) joined, exported and installed again - so after a
    # change to the tools the game's files are made from the same code as the profiles (round 7: a test variant of a
    # body's rig had gone into the installed character because a later step was not run again)
    for p in sorted((common.PROFILES / "bodies").iterdir()):
        prof = common.load("body", p.name)
        if not prof or prof.get("legacy"): continue
        st = prof.get("steps", {}); order = common.STEPS["body"]
        if st.get("rig", {}).get("status") not in ("done", "stale"): continue          # (not rigged yet: the owner's to finish)
        bad = [s_ for s_ in order if st.get(s_, {}).get("status") != "done"]
        first = min(order.index(bad[0]) if bad else len(order), order.index("poses"))   # (POSES and READY always: the pose solver changes too)
        if all(st.get(s_, {}).get("status") == "done" for s_ in order[:first]):
            for s_ in order[first:]: print("body %s %s" % (p.name, s_))
    lst = common.WORK.parent / "Assets" / "Characters" / "Cast" / "Resources" / "Cast" / "creator_cast.txt"
    for n in [x.strip() for x in lst.read_text(encoding="utf-8").splitlines() if x.strip()] if lst.exists() else []:
        if common.load("character", n): print("character %s install" % n)
elif a[0] == "step":                                                       # (marked by hand: the later steps keep their status)
    common.step_done(a[1], a[2], a[3], stale=False); common.log("%s %s: %s done" % (a[1], a[2], a[3]))
elif a[0] == "uninstall":                                                  # (2026-11-22) a character out of the game's files
    # everything `install` (char_export.py) and the player build (CastSetup: Generated/<Name>_CA_*.mat) made for it, with the
    # .meta files, and its lines in cast_pool.txt / creator_cast.txt (/ the old game_cast.txt); the PROFILE stays (install it
    # again any time). The game's only character is not uninstalled (the pool would be empty).
    name = a[1]; NL = chr(10)
    assert name.lower() not in [x.lower() for x in ("Fox", "Beaver", "Bunny", "Bear", "Marten", "Rabbit")], "%s is a frozen cast member: not uninstalled here" % name
    _h, _e = pool_read(); _k = [e for e in _e if e[0].lower() == name.lower()]
    assert not (_k and len(_e) == 1), "%s is the game's only character: add another to the pool before uninstalling it" % name
    game = common.WORK.parent / "Assets" / "Characters" / "Cast"; res = game / "Resources" / "Cast"
    gone = []
    def rm(p_):
        p_ = Path(p_)
        for q_ in (p_, p_.with_name(p_.name + ".meta")):
            if q_.is_dir(): shutil.rmtree(q_); gone.append(str(q_.relative_to(game)))
            elif q_.exists(): q_.unlink(); gone.append(str(q_.relative_to(game)))
    for suf in (".fbx", "_library.json", "_tune.json", "_shape.json", "_strands.json", "_lips.json", "_teeth.json"): rm(res / (name + suf))
    rm(game / "Art" / name)
    for m_ in sorted((game / "Generated").glob(name + "_CA_*.mat")): rm(m_)
    if _k: pool_write(_h, [e for e in _e if e[0].lower() != name.lower()]); gone.append("cast_pool.txt: the line")
    for lst in ("creator_cast.txt", "game_cast.txt"):
        f = res / lst
        if not f.exists(): continue
        lines = f.read_text(encoding="utf-8").splitlines()
        keep = [x for x in lines if not (x.strip().lower() == name.lower() or (("=" in x) and x.split("=", 1)[1].strip().lower() == name.lower()))]
        if keep != lines:
            if [x for x in keep if x.strip() and not x.strip().startswith("#")]: f.write_text(NL.join(keep) + NL, encoding="utf-8")
            else: rm(f)
            gone.append("%s: the line" % lst)
    common.log("uninstalled %s: %s (its profile stays; build the player)" % (name, ", ".join(gone) or "nothing was installed"))
elif a[0] == "pool":                                                       # (2026-11-23) the game's characters (CastActor's pool)
    op = a[1] if len(a) > 1 else "list"
    head, ents = pool_read()
    if op == "list":
        for k, (i, n) in enumerate(ents):
            print("%d. %s = %s%s" % (k + 1, i, n or i.upper(), "" if installed(i) else "   (NOT INSTALLED: the game leaves it out)"))
        if not ents: print("(the pool is empty: the game falls back to every installed character)")
        sys.exit(0)
    assert op in ("add", "remove") and len(a) > 2, "pool list | add <character> [name=NAME] [at=N] | remove <character>"
    name = a[2]; opt = dict(x.split("=", 1) for x in a[3:] if "=" in x)
    have = next((k for k, e in enumerate(ents) if e[0].lower() == name.lower()), None)
    if op == "add":
        assert re.fullmatch(r"[A-Za-z0-9_]+", name), "%s: a character id is letters, digits and _ only" % name
        assert installed(name), "%s is not installed in the game's files: run `character %s install` first" % (name, name)
        disp = opt.get("name", "").strip().upper()
        assert not re.search(r"[#=,|\r\n]", disp) and len(disp) <= 20, "name %r: at most 20 characters, no # = , |" % disp
        if have is None:
            prof = common.load("character", name) or {}
            ent = [name, disp or str(prof.get("display") or name.upper())]
        else:
            ent = ents.pop(have)
            if disp: ent[1] = disp
        at = int(opt["at"]) - 1 if "at" in opt else (len(ents) if have is None else have)
        ents.insert(max(0, min(at, len(ents))), ent)
        what = "%s added as %s" % (ent[0], ent[1]) if have is None else "%s: %s, place %d" % (ent[0], ent[1], ents.index(ent) + 1)
    else:
        assert have is not None, "%s is not one of the game's characters (pool list)" % name
        assert len(ents) > 1, "%s is the game's only character: add another before removing it" % name
        what = "%s removed (it stays installed: the Workshop keeps it)" % ents.pop(have)[0]
    pool_write(head, ents)
    common.log("the game's characters: %s; %s (build the player; the main player only when the owner says so)" % (", ".join(e[0] for e in ents), what))
