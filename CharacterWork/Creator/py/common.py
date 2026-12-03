"""(2026-11-20, CHAR-08) What the Character Creator's steps share: where profiles live, reading / writing a profile, the
library json the game and the Workshop read beside a .castmesh (Assets/Characters/Cast/Runtime/CastLibrary.cs).

A profile is a folder: CharacterWork/Profiles/<heads|bodies|characters>/<name>/ with profile.json (every answer given in
setup, step by step; the Workshop and the steps both write it, each only its own keys), source/ (the files as given),
build/ (what the steps made: regenerated, not kept in git), paint/ and tune/ (the owner's own layers: kept).
Pure python (json): imported by Blender scripts and the kit python alike.
"""
import datetime
import json
import os
import time
from pathlib import Path

CREATOR = Path(__file__).resolve().parents[1]
WORK = CREATOR.parent                                                    # CharacterWork/
PROFILES = WORK / "Profiles"
KINDS = {"head": "heads", "body": "bodies", "character": "characters"}

# the head setup's steps, in order (the Workshop shows them as a list; each one's status in profile["steps"])
HEAD_STEPS = ["import", "parts", "eyes", "points", "rig", "neutral", "faces", "ready"]
BODY_STEPS = ["import", "points", "rig", "poses", "ready"]               # (a body from a Tripo file; a legacy body: all done at import)
CHARACTER_STEPS = ["pair", "cut", "place", "join", "ready"]
STEPS = {"head": HEAD_STEPS, "body": BODY_STEPS, "character": CHARACTER_STEPS}

# Each head step that makes a model writes its OWN files and reads the step before's (so any step runs again from the same
# start, as often as wanted: EYES always from PARTS' head, RIG from EYES', NEUTRAL from RIG's, FACES from NEUTRAL's):
#   parts -> build/head_parts.*   eyes -> head_eyes.*   rig -> head_rig.*   neutral -> head_neutral.*   faces -> head.* (the ready head)
# (POINTS reads head_eyes; READY paints head.blend; a character takes head.blend.)
STAGE = {"parts": "head_parts", "eyes": "head_eyes", "rig": "head_rig", "neutral": "head_neutral", "faces": "head"}


def stage(build, step, what="blend"):
    """build/<the step's own file>: what = blend | castmesh | library"""
    return Path(build) / (STAGE[step] + {"blend": ".blend", "castmesh": ".castmesh", "library": "_library.json"}[what])


def fitted_eyes(prof):
    """{side: (centre [x, y, z], r)} of the eyes step EYES built ("L" / "R"; the profile's `eyes` also holds the step's
    settings: opening, cut, nudge)"""
    E = (prof or {}).get("eyes") or {}
    return {s: (list(E[s]["fitted"]["centre"]), float(E[s]["fitted"]["r"])) for s in ("L", "R") if isinstance(E.get(s), dict) and E[s].get("fitted")}


def now(): return datetime.datetime.now().isoformat(timespec="seconds")


def folder(kind, name): return PROFILES / KINDS[kind] / name


def load(kind, name):
    p = folder(kind, name) / "profile.json"
    return json.loads(p.read_text(encoding="utf-8")) if p.exists() else None


def save(kind, name, prof):
    d = folder(kind, name); d.mkdir(parents=True, exist_ok=True)
    prof["saved"] = now()
    write_whole(d / "profile.json", json.dumps(prof, indent=1, ensure_ascii=False))


def write_whole(path, text, newline=None):
    """(2026-11-23, round 12) a profile written whole and swapped in: a reader never sees half a file, and the Workshop
    reading it at the same moment no longer fails the step (PermissionError, the Creator's acceptance twice in a row): it
    reads sharing the swap (CrRead); a swap still blocked is tried again for up to 2 s."""
    tmp = path.with_name(path.name + ".tmp")
    for _ in range(40):
        try:
            with open(tmp, "w", encoding="utf-8", newline=newline) as f_: f_.write(text)
            os.replace(tmp, path); return
        except PermissionError:
            time.sleep(0.05)
    with open(path, "w", encoding="utf-8", newline=newline) as f_: f_.write(text)


def merge_save(kind, name, **keys):
    """re-reads the profile (the Workshop may have written it meanwhile) and writes only these keys"""
    prof = load(kind, name) or {}
    prof.update(keys); save(kind, name, prof); return prof


def step_done(kind, name, step, stale=True, **info):
    """marks a step done (and, unless stale=False, every later step stale: it reruns from its saved answers)"""
    prof = load(kind, name) or {}
    st = prof.setdefault("steps", {}); order = STEPS[kind]
    st[step] = dict(status="done", at=now(), **info)
    if stale:
        for s in order[order.index(step) + 1:]:
            if st.get(s, {}).get("status") == "done": st[s]["status"] = "stale"
    save(kind, name, prof); return prof


def log(*a): print("CREATOR", *a, flush=True)


def library(path, ident, bones, display=None, faces=None, face_bones=None, blink=None, eyes=None, jaw_deg=24.0, seat=None,
            meshes=None, poses=None, clips=None, hide=None, height=None):
    """the library json beside a .castmesh: `bones` = [(name, parent or "", (x, y, z) head in armature space)]"""
    J = dict(version=1, id=ident, display=display or ident.upper(), built=now(), source="creator", jawDeg=float(jaw_deg),
             height=float(height or 0), bones=[dict(name=n, parent=p or "", head=[round(float(c), 6) for c in h]) for n, p, h in bones],
             meshes=meshes or [], poses=poses or [dict(name="bind", bones=[], keys=[])], clips=clips or [], faces=faces or [dict(name="neutral", bones=[], keys=[])],
             blink=blink or [], faceBones=face_bones or [], seat=seat or {}, eyes=eyes or [], hide=hide or [])
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    Path(path).write_text(json.dumps(J, indent=1), encoding="utf-8")
    return J


def model_euler_to_armature(e):
    """(2026-11-25, CHAR-12) a pose's (up/down, turn, tilt) degrees in MODEL axes (the Workshop's sliders: Unity's
    Quaternion.Euler, Z then X then Y) as a rotation (w, x, y, z) in Blender armature axes - as head_faces.to_armature"""
    import math
    import numpy as np
    from mathutils import Matrix
    a, b, c = (math.radians(float(t)) for t in e)
    Rx = np.array([[1, 0, 0], [0, math.cos(a), -math.sin(a)], [0, math.sin(a), math.cos(a)]])
    Ry = np.array([[math.cos(b), 0, math.sin(b)], [0, 1, 0], [-math.sin(b), 0, math.cos(b)]])
    Rz = np.array([[math.cos(c), -math.sin(c), 0], [math.sin(c), math.cos(c), 0], [0, 0, 1]])
    C = np.array([[-1, 0, 0], [0, 0, 1], [0, -1, 0]], float)
    q = Matrix((C.T @ (Ry @ Rx @ Rz) @ C).tolist()).to_quaternion()
    return [q.w, q.x, q.y, q.z]
