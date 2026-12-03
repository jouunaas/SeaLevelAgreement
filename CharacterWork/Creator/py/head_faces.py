"""(2026-11-20, CHAR-08) Head setup, step FACES: the game's faces from the poses the person made, into the head.

  blender -b --python head_faces.py -- <head name> [defaults=1 | defaults=all | defaults=<face>[,<face>]]

defaults=1: every face that has no pose yet gets a starting one (the table below; the person tunes them in the Workshop;
a face already posed stays), defaults=all: every face, defaults=<face>: that face back to its start. Written into
profile.json `poses` (per joint up-down / turn / tilt in degrees, MODEL axes: what the Workshop's sliders show) and
`poses_armature` (the same as rotations w, x, y, z in Blender armature axes).
Otherwise (Apply, after NEUTRAL): from build/head_neutral.blend (the resting face baked), every time
  faces   the game's 23 faces as joint rotations; a face's Jaw opening goes in as the key "jawOpen" (the game turns the jaw
          by jawDeg x jawOpen AND drives jawOpenFix with it: the open sculpt comes back), the rest as joint rotations
  shapes  the ones the game drives by name - mouthStretch, mouthFunnel, mouthUpperUp (talking), tongueOut (panting),
          mouthSmileLeft / Right, mouthFrownLeft / Right (the drunk grin) - baked from their poses into shape keys
Writes build/head.blend, head.castmesh + head_library.json (faces): the ready head (step READY paints it, a character
takes it), profile steps.faces.
"""
import json
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import castmesh
import common

argv = sys.argv[sys.argv.index("--") + 1:]
NAME = argv[0]; OPT = dict(a.split("=", 1) for a in argv[1:])
D = common.folder("head", NAME); B = D / "build"
prof = common.load("head", NAME)
FACES = ["happy", "angry", "sad", "suspicious", "worried", "hot", "cold", "laugh", "flinch", "surprise", "smug", "strain", "wink", "nope", "sip", "dismay", "pleased", "rage", "glee", "cheer", "panic", "peek"]
SHAPES = ["mouthStretch", "mouthFunnel", "mouthUpperUp", "tongueOut", "mouthSmileLeft", "mouthSmileRight", "mouthFrownLeft", "mouthFrownRight",
          "browInnerUpLeft", "browInnerUpRight", "browOuterUpLeft", "browOuterUpRight", "eyeWideLeft", "eyeWideRight",
          "mouthRollLower", "mouthRollUpper", "mouthPucker"]                # (CHAR-13: the lip ring's rolls; posed only where a head has them)
ONE_SIDED = {"wink", "mouthSmileLeft", "mouthSmileRight", "mouthFrownLeft", "mouthFrownRight", "browInnerUpLeft", "browInnerUpRight",
             "browOuterUpLeft", "browOuterUpRight", "eyeWideLeft", "eyeWideRight"}
# (up/down, turn, tilt) degrees in MODEL axes, the LEFT side (mirrored to the right unless one-sided). + up/down moves a point
# in front of its joint DOWN (a jaw opens, a brow lowers, a lid closes); - turn moves a left point outward. A lid as
# ("b", k): k of the head's own blink (step RIG measured each eye's opening: 1 = shut, - = wider than at rest), so a
# wink closes exactly and a squint is a share of it on any head. The jaw as ("j", k): k of the head's MODELLED opening
# (jawDeg x open_at: 1 = the open sculpt's own mouth, never past it), so a laugh opens a big-jawed sculpt as far, relative,
# as a small one. (2026-11-20 round 2: the first table moved brows and
# corners 5-9 mm on a 45 cm head and the faces did not read: brows now slide on deep pivots, the angles are bigger.)
DEF = {
    "happy": {"Corner.L": (-20, -10, 0), "Cheek.L": (-14, 0, 0), "Lid.Lo.L": ("b", 0.35), "Brow.Mid.L": (-6, 0, 0), "Brow.Out.L": (-5, 0, 0), "Jaw": ("j", 0.15)},
    "angry": {"Brow.In.L": (14, 6, 0), "Brow.Mid.L": (7, 0, 0), "Brow.Out.L": (-3, 0, 0), "Lid.Up.L": ("b", 0.3), "Lid.Lo.L": ("b", 0.15), "Nose.L": (-12, 0, 0), "Corner.L": (12, 4, 0), "Lip.Up.C": (-6, 0, 0)},
    "sad": {"Brow.In.L": (-14, 4, 0), "Brow.Mid.L": (-4, 0, 0), "Brow.Out.L": (10, 0, 0), "Lid.Up.L": ("b", 0.35), "Corner.L": (16, 2, 0), "Lip.Lo.C": (-5, 0, 0)},
    "suspicious": {"Lid.Up.L": ("b", 0.45), "Lid.Lo.L": ("b", 0.3), "Brow.In.L": (9, 4, 0), "Corner.L": (6, 6, 0)},
    "worried": {"Brow.In.L": (-16, 5, 0), "Brow.Out.L": (5, 0, 0), "Corner.L": (8, 3, 0), "Lid.Up.L": ("b", -0.15)},
    "hot": {"Jaw": ("j", 0.5), "Lid.Up.L": ("b", 0.4), "Brow.In.L": (-8, 0, 0), "Corner.L": (6, 0, 0)},
    "cold": {"Lid.Up.L": ("b", 0.2), "Corner.L": (8, 8, 0), "Lip.Up.C": (-5, 0, 0)},
    "laugh": {"Jaw": ("j", 1.0), "Corner.L": (-24, -12, 0), "Cheek.L": (-18, 0, 0), "Lid.Lo.L": ("b", 0.5), "Lid.Up.L": ("b", 0.25), "Brow.Mid.L": (-10, 0, 0)},
    "flinch": {"Lid.Up.L": ("b", 0.85), "Lid.Lo.L": ("b", 0.6), "Brow.In.L": (12, 5, 0), "Nose.L": (-12, 0, 0), "Corner.L": (-8, -10, 0)},
    "surprise": {"Brow.In.L": (-18, 0, 0), "Brow.Mid.L": (-18, 0, 0), "Brow.Out.L": (-15, 0, 0), "Lid.Up.L": ("b", -0.3), "Lid.Lo.L": ("b", -0.2), "Jaw": ("j", 0.67)},
    "smug": {"Corner.L": (-14, -5, 0), "Lid.Up.L": ("b", 0.4), "Brow.Mid.L": (-6, 0, 0)},
    "strain": {"Lid.Up.L": ("b", 0.6), "Lid.Lo.L": ("b", 0.45), "Brow.In.L": (14, 6, 0), "Nose.L": (-14, 0, 0), "Corner.L": (-6, -14, 0), "Jaw": ("j", 0.12)},
    "wink": {"Lid.Up.L": ("b", 1.0), "Lid.Lo.L": ("b", 1.0), "Cheek.L": (-12, 0, 0), "Corner.L": (-12, -5, 0), "Brow.Out.L": (6, 0, 0), "Corner.R": (-6, 5, 0)},
    "nope": {"Corner.L": (10, 8, 0), "Brow.In.L": (8, 4, 0), "Lid.Up.L": ("b", 0.25)},
    "sip": {"Lip.Up.C": (-3, 0, 0), "Lip.Lo.C": (-8, 0, 0), "Corner.L": (5, 10, 0)},
    "dismay": {"Brow.In.L": (-16, 5, 0), "Jaw": ("j", 0.5), "Corner.L": (16, 0, 0), "Lid.Up.L": ("b", -0.15)},
    "pleased": {"Corner.L": (-14, -5, 0), "Lid.Up.L": ("b", 0.3), "Lid.Lo.L": ("b", 0.25), "Cheek.L": (-8, 0, 0)},
    "rage": {"Brow.In.L": (18, 10, 0), "Brow.Mid.L": (8, 0, 0), "Nose.L": (-16, 0, 0), "Lip.Up.C": (-12, 0, 0), "Lip.Up.L": (-10, 0, 0), "Jaw": ("j", 0.58), "Corner.L": (8, -8, 0), "Lid.Up.L": ("b", 0.2)},
    "glee": {"Jaw": ("j", 0.75), "Corner.L": (-26, -14, 0), "Cheek.L": (-18, 0, 0), "Lid.Lo.L": ("b", 0.45), "Brow.Mid.L": (-12, 0, 0), "Brow.In.L": (-6, 0, 0)},
    "cheer": {"Jaw": ("j", 0.83), "Corner.L": (-20, -12, 0), "Brow.Mid.L": (-14, 0, 0), "Brow.In.L": (-10, 0, 0), "Lid.Up.L": ("b", -0.2)},
    "panic": {"Jaw": ("j", 1.0), "Brow.In.L": (-20, 5, 0), "Lid.Up.L": ("b", -0.3), "Lid.Lo.L": ("b", -0.2), "Corner.L": (6, -16, 0)},
    "peek": {"Lid.Up.L": ("b", 0.45), "Brow.Mid.L": (-8, 0, 0)},
    "mouthStretch": {"Corner.L": (0, -14, 0), "Lip.Lo.C": (3, 0, 0)},
    "mouthFunnel": {"Corner.L": (0, 14, 0), "Lip.Up.C": (-5, 0, 0), "Lip.Lo.C": (5, 0, 0)},
    "mouthUpperUp": {"Lip.Up.C": (-12, 0, 0), "Lip.Up.L": (-10, 0, 0)},
    "tongueOut": {"Tongue.0": (12, 0, 0), "Tongue.1": (12, 0, 0), "Tongue.2": (10, 0, 0)},
    "mouthSmileLeft": {"Corner.L": (-18, -10, 0), "Cheek.L": (-8, 0, 0)},
    "mouthSmileRight": {"Corner.R": (-18, 10, 0), "Cheek.R": (-8, 0, 0)},
    "mouthFrownLeft": {"Corner.L": (14, 0, 0)},
    "mouthFrownRight": {"Corner.R": (14, 0, 0)},
    "browInnerUpLeft": {"Brow.In.L": (-14, 0, 0)},
    "browInnerUpRight": {"Brow.In.R": (-14, 0, 0)},
    "browOuterUpLeft": {"Brow.Out.L": (-14, 0, 0), "Brow.Mid.L": (-6, 0, 0)},
    "browOuterUpRight": {"Brow.Out.R": (-14, 0, 0), "Brow.Mid.R": (-6, 0, 0)},
    "eyeWideLeft": {"Lid.Up.L": ("b", -0.35), "Lid.Lo.L": ("b", -0.2)},
    "eyeWideRight": {"Lid.Up.R": ("b", -0.35), "Lid.Lo.R": ("b", -0.2)},
    # (CHAR-13, face rig 2) the lips rolled: a roll joint's + up/down moves the lip's edge below its core back (the upper lip
    # in) and the edge above it forward (the lower lip out); a pucker rolls both out and draws the corners in
    "mouthRollLower": {"Lip.LoRoll.C": (-24, 0, 0), "Lip.LoRoll1.L": (-21, 0, 0), "Lip.LoRoll.L": (-14, 0, 0), "Lip.LoRoll3.L": (-6, 0, 0), "Lip.Lo.C": (-3, 0, 0)},
    "mouthRollUpper": {"Lip.UpRoll.C": (22, 0, 0), "Lip.UpRoll1.L": (19, 0, 0), "Lip.UpRoll.L": (13, 0, 0), "Lip.UpRoll3.L": (5, 0, 0)},
    "mouthPucker": {"Lip.UpRoll.C": (-14, 0, 0), "Lip.UpRoll1.L": (-12, 0, 0), "Lip.UpRoll.L": (-8, 0, 0), "Lip.LoRoll.C": (14, 0, 0),
                    "Lip.LoRoll1.L": (12, 0, 0), "Lip.LoRoll.L": (8, 0, 0), "Corner.L": (0, 16, 0), "Lip.Up3.L": (0, 8, 0), "Lip.Lo3.L": (0, 8, 0)},
}
C = np.array([[-1, 0, 0], [0, 0, 1], [0, -1, 0]], float)                 # Blender armature axes -> model axes (CastModelFile)


def unity_euler(x, y, z):
    """Unity's Quaternion.Euler(x, y, z) as a rotation matrix (Z first, then X, then Y)"""
    a, b, c = (math.radians(t) for t in (x, y, z))
    Rx = np.array([[1, 0, 0], [0, math.cos(a), -math.sin(a)], [0, math.sin(a), math.cos(a)]])
    Ry = np.array([[math.cos(b), 0, math.sin(b)], [0, 1, 0], [-math.sin(b), 0, math.cos(b)]])
    Rz = np.array([[math.cos(c), -math.sin(c), 0], [math.sin(c), math.cos(c), 0], [0, 0, 1]])
    return Ry @ Rx @ Rz


def to_armature(e):
    q = Matrix((C.T @ unity_euler(*e) @ C).tolist()).to_quaternion(); return [q.w, q.x, q.y, q.z]


def mirror(j): return j[:-2] + (".R" if j.endswith(".L") else ".L") if j.endswith((".L", ".R")) else None


if OPT.get("defaults"):
    # defaults=1: only the faces that have no pose yet (a face the person posed stays); all: every face back to its
    # default; <face>[,<face>]: those faces back to their defaults
    which = OPT["defaults"]
    rb = common.stage(B, "rig", "blend")
    if not bpy.data.filepath and rb.exists(): bpy.ops.wm.open_mainfile(filepath=str(rb))
    have = {b.name for b in bpy.data.objects["Rig"].data.bones} if "Rig" in bpy.data.objects else set()
    poses = dict(prof.get("poses") or {}); arm = dict(prof.get("poses_armature") or {}); done_ = []
    BL = prof.get("blink") or {}
    # (CHAR-13) face rig 2: the rig's library knows each lid joint's full blink (the lid's fan too) and the lip rings
    _rl = common.stage(B, "rig", "library"); RL_ = json.loads(_rl.read_text(encoding="utf-8")) if _rl.exists() else {}
    BQ_ = {e["b"]: Quaternion(e["q"]) for e in (RL_.get("blink") or [])}
    FAN_ = {f_["name"]: f_["joints"] for f_ in (RL_.get("fans") or [])}; RINGS_ = RL_.get("rings") or []

    def model_euler(q):
        """a rotation in armature axes as the Workshop's (up/down, turn, tilt): Unity's Euler, M = Ry Rx Rz"""
        M = C @ np.array(q.to_matrix()) @ C.T
        a = math.degrees(math.asin(max(-1.0, min(1.0, -M[1, 2])))); b = math.degrees(math.atan2(M[0, 2], M[2, 2])); c_ = math.degrees(math.atan2(M[1, 0], M[1, 1]))
        return [round(a, 2), round(b, 2), round(c_, 2)]

    def share(q, k):
        """k of a rotation (k < 0: the other way, past 1: further)"""
        ax_, ang_ = q.to_axis_angle(); return Quaternion(ax_, ang_ * k)

    def lid(j, e):
        """a lid's ("b", k): k of that eye's blink (the upper lid closes with + up/down, the lower one with -)"""
        if not isinstance(e[0], str): return [float(x) for x in e]
        # (the jaw's share k of the MODELLED opening: jawDeg x open_at = the sculpt's own mouth, so k <= 1 never drives the
        # open sculpt's key past the sculpt; a closed-mouth head: 3/4 of its jaw range)
        if e[0] == "j": return [round(float(e[1]) * float(prof.get("jaw_deg", 24.0)) * float(prof.get("open_at", 0.75)), 2), 0.0, 0.0]
        b = BL.get(j[-1]) or {"up": 30.0, "lo": 15.0}
        return [round(float(e[1]) * float(b["up"] if j.startswith("Lid.Up") else -b["lo"]), 2), 0.0, 0.0]
    for f, js in DEF.items():
        if which == "1" and poses.get(f): continue
        if which not in ("1", "all") and f not in which.split(","): continue
        if f in ("mouthRollLower", "mouthRollUpper", "mouthPucker") and not RINGS_: continue   # (the rolls: a head with the lip ring only)
        done_.append(f); p = {}; pq = {}
        for j, e in js.items():
            if have and j not in have: continue
            m = mirror(j); targets = [j] + ([m] if m and f not in ONE_SIDED and (not have or m in have) and m not in js else [])
            if isinstance(e[0], str) and e[0] == "b" and j in BQ_ and FAN_:   # (a head with lid fans only: the others keep their lids as they were)
                # (face rig 2) a lid's share k of ITS blink, about its own axis, its fan's joints with it: a wink closes as a blink
                for t_ in targets:
                    for jj in [t_] + FAN_.get(t_, []):
                        if jj in BQ_: pq[jj] = share(BQ_[jj], float(e[1])); p[jj] = model_euler(pq[jj])
                continue
            p[j] = lid(j, e)
            if len(targets) > 1: e2 = lid(m, e); p[m] = [e2[0], -e2[1], -e2[2]]
        if RINGS_:
            # (face rig 2) a lip or corner set by the table spreads along its ring: its neighbours 0.6 and 0.25 of it (the ring's
            # joints each hold a short stretch of lip: one alone would be a bump)
            own_ = set(p); add_ = {}
            for r_ in RINGS_:
                js_ = r_["joints"]
                for i, jn in enumerate(js_):
                    if jn not in own_: continue
                    for d_, k_ in ((1, 0.6), (2, 0.25)):
                        for nb_ in (i - d_, i + d_):
                            if 0 <= nb_ < len(js_) and js_[nb_] not in own_:
                                v_ = add_.setdefault(js_[nb_], [0.0, 0.0, 0.0])
                                for c_ in range(3): v_[c_] += k_ * p[jn][c_]
            for jn, v_ in add_.items():
                if jn.endswith(".C"): v_[1] = v_[2] = 0.0                   # (the middle stays in the middle)
                p[jn] = [round(x_, 2) for x_ in v_]
        poses[f] = p; arm[f] = {j: ([pq[j].w, pq[j].x, pq[j].y, pq[j].z] if j in pq else to_armature(e)) for j, e in p.items()}
    prof = common.load("head", NAME); prof["poses"] = poses; prof["poses_armature"] = arm; common.save("head", NAME, prof)
    common.log("head %s: default poses for %d faces and shapes (%s)" % (NAME, len(done_), ", ".join(done_) or "every face already posed")); sys.exit(0)

assert ((prof.get("steps") or {}).get("neutral") or {}).get("status") == "done", "head %s: bake the resting face first (step NEUTRAL)" % NAME
bpy.ops.wm.open_mainfile(filepath=str(common.stage(B, "neutral", "blend")))   # (always the baked resting face: faces again start clean)
arm_o = bpy.data.objects["Rig"]; meshes = [o for o in bpy.data.objects if o.type == "MESH"]
PA = prof.get("poses_armature") or {}; jaw_deg = float(prof.get("jaw_deg", 24.0))
# (2026-11-22, round 10: run by hand without `defaults=1` first, the fox's 23 faces were written EMPTY - every mood the
#  resting face - and nothing said so; the Workshop's button runs both)
if not any(k not in ("neutral", "neutral_baked", "try") and v for k, v in PA.items()):
    common.log("WARNING no face is posed (the profile's poses_armature has only the resting face): every face will BE the "
               "resting face - run `faces defaults=1` first for the starting poses")


def pose(qs):
    for pb in arm_o.pose.bones: pb.rotation_mode = "QUATERNION"; pb.rotation_quaternion = Quaternion()
    for j, q in (qs or {}).items():
        pb = arm_o.pose.bones.get(j)
        if pb: R = pb.bone.matrix_local.to_quaternion(); pb.rotation_quaternion = R.inverted() @ Quaternion(q) @ R
    bpy.context.view_layer.update()


# ---- the shapes the game drives by name: baked from their poses into shape keys
dg = bpy.context.evaluated_depsgraph_get()
for o in meshes:
    if not o.data.shape_keys: o.shape_key_add(name="Basis")
    for kb in list(o.data.shape_keys.key_blocks):
        if kb.name in SHAPES: o.shape_key_remove(kb)
def keys_off():
    """every shape key at 0 (a new key comes at 1 in this Blender, and the evaluated mesh mixes every key in: each shape
    baked with the keys before it at 1 carried all of them - the last ones were metres off and the drunk face exploded)"""
    for o in meshes:
        if o.data.shape_keys:
            for kb in o.data.shape_keys.key_blocks: kb.value = 0.0
            o.show_only_shape_key = False


made = []
keys_off()
for s in SHAPES:
    if not PA.get(s): continue
    pose(PA[s]); keys_off(); bpy.context.view_layer.update(); dg = bpy.context.evaluated_depsgraph_get()
    for o in meshes:
        base = np.array([v.co[:] for v in o.data.vertices])
        ev = o.evaluated_get(dg); me = ev.to_mesh(); P = np.array([v.co[:] for v in me.vertices]); ev.to_mesh_clear()
        if len(P) != len(base) or np.abs(P - base).max() < 1e-6: continue
        kb = o.shape_key_add(name=s, from_mix=False); kb.data.foreach_set("co", P.astype(np.float32).ravel()); kb.value = 0.0
    made.append(s)
pose(None); keys_off()
for o in meshes:                                                         # (no empty key lists)
    if o.data.shape_keys and len(o.data.shape_keys.key_blocks) == 1: o.shape_key_clear()
# the check: no key moves anything more than a quarter of the head (a key that does is a bake gone wrong)
size_ = float(prof.get("size", 0.45))
for o in meshes:
    if not o.data.shape_keys: continue
    kbs = o.data.shape_keys.key_blocks; n_ = len(o.data.vertices)
    B0 = np.empty(n_ * 3, np.float32); kbs[0].data.foreach_get("co", B0)
    for kb in kbs[1:]:
        C_ = np.empty(n_ * 3, np.float32); kb.data.foreach_get("co", C_); d_ = float(np.abs(C_ - B0).max())
        assert d_ < 0.25 * size_, "head %s: the key %s on %s moves %.3f m (a quarter of the head is %.3f): the bake went wrong" % (NAME, kb.name, o.name, d_, 0.25 * size_)
bpy.ops.wm.save_as_mainfile(filepath=str(common.stage(B, "faces", "blend")))
castmesh.write(common.stage(B, "faces", "castmesh"), arm_o, meshes, NAME)
# ---- the faces: joint rotations; the Jaw's opening as "jawOpen"
faces = [dict(name="neutral", bones=[], keys=[])]
PE = prof.get("poses") or {}                                             # (the same poses as the Workshop's sliders: model axes)
for f in FACES:
    qs = PA.get(f) or {}; bones = []; keys = []
    for j, q in qs.items():
        if j == "Jaw":
            # the jaw's opening (its up / down, + opens) as the game opens a jaw: the key jawOpen (the jaw turned by jawDeg x
            # the key AND jawOpenFix with it: the open sculpt), its turn / tilt as a joint turn (the Workshop shows the same)
            e = (PE.get(f) or {}).get("Jaw")
            if e is not None and float(e[0]) > 0.5 and jaw_deg > 0:
                keys.append(dict(k="jawOpen", w=round(min(1.0, float(e[0]) / jaw_deg), 4)))
                if abs(float(e[1])) > 0.05 or abs(float(e[2])) > 0.05: bones.append(dict(b=j, q=[round(float(c), 6) for c in to_armature((0.0, float(e[1]), float(e[2])))]))
                continue
            if e is None:
                ax, ang = Quaternion(q).to_axis_angle(); deg = math.degrees(ang) * (1 if ax.x > 0 else -1)
                if deg > 0.5 and jaw_deg > 0: keys.append(dict(k="jawOpen", w=round(min(1.0, deg / jaw_deg), 4))); continue
        bones.append(dict(b=j, q=[round(float(c), 6) for c in q]))
    faces.append(dict(name=f, bones=bones, keys=keys))
L = json.loads(common.stage(B, "neutral", "library").read_text(encoding="utf-8"))
L["faces"] = faces; L["built"] = common.now(); L["jawDeg"] = jaw_deg
L["meshes"] = [dict(name=o.name, verts=len(o.data.vertices), tris=0, keys=[k.name for k in o.data.shape_keys.key_blocks[1:]] if o.data.shape_keys else [], materials=[]) for o in meshes]
common.stage(B, "faces", "library").write_text(json.dumps(L, indent=1), encoding="utf-8")
common.step_done("head", NAME, "faces", faces=len(faces), shapes=made)
common.log("head %s: %d faces, shapes baked %s" % (NAME, len(faces), made))
