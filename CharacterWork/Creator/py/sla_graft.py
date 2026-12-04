"""(SLA 2026-12-03) A Creator body into today's game founder: `creator.sh body <name> game [install]`.

  blender -b --python sla_graft.py -- <body name> [install]

Until the face steps and the cast runtime are ported (Docs/CREATOR_PORT.md slices 3-4), the game's FounderActor poses
the forge's rig: its face (eyes, lids, jaw, tongue, 11 mouth shapes) and gear joints live in ArtSource/Blender/
Founder.blend. This step puts the Creator body's work into that file:
  - the body's WEIGHTS: every founder vertex the forge gave to a body joint (Hips, Spine, Chest, arms, legs) takes the
    Creator skin's weights at the same place (nearest point on the welded skin, interpolated across its triangle). The
    head, face, eyes and gear keep the forge's. The neck blends by how much of each vertex the forge gave the body.
  - the body's JOINTS: Hips, Spine, Chest, the arms, hands, grips and legs move to the Creator rig's places (the
    weights were made for them). Neck, Head, the face and the gear joints stay.
  - joints the game does not drive go to the one it does: Shoulder -> Chest, ShoulderHalf -> UpperArm, ElbowHalf and the
    forearm twists -> ForeArm, fingers and thumbs -> Hand, Root -> Hips.
Writes ArtSource/Blender/Founder_Creator.blend, then exports it with Tools/CharacterForge/export_founder.py: a dry run
into the body's build/game/ (Assets unchanged) unless `install` is given (then Assets/SLA/Art/Characters/Founder.fbx and
the manifest: build the player, then `sla.sh check-props` and `sla.sh founder`). Same frame as the forge: the body
profile's `scale` must be the forge's (Founder.rig.json).
"""
import json
import subprocess
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform

sys.path.insert(0, str(Path(__file__).resolve().parent))
import common

argv = sys.argv[sys.argv.index("--") + 1:]
NAME = argv[0]
INSTALL = "install" in argv[1:]
D = common.folder("body", NAME); B = D / "build"
SLA = common.WORK.parent
FORGE_BLEND = SLA / "ArtSource" / "Blender" / "Founder.blend"
# (slice 3: the Face tab) the face step's forge (the owner's face markers and tuning: creator.sh body <name> face) wins
if (B / "game" / "Founder_forge.blend").exists(): FORGE_BLEND = B / "game" / "Founder_forge.blend"
FACES = D / "faces.json"                                                # (the expressions: the Face tab's; the game reads them)
POSES = D / "poses.json"                                                # (the motions' tuning and the hold poses: the Animate tab's)
MATS = D / "materials.json"                                             # (slice 5: the Materials tab's overrides of the forge's colours)
PAINT = D / "paint" / "paint.png"                                       # (the Paint tab's layer, on the forge's second UV set)
SHAPE = D / "shape.json"                                                # (the Shape tab's offsets, keyed by the rest place)
OUT_BLEND = SLA / "ArtSource" / "Blender" / "Founder_Creator.blend"
assert (B / "body.blend").exists(), "body %s: no rig yet (step RIG)" % NAME

BODY = {"Hips", "Spine", "Chest", "UpperArm.L", "UpperArm.R", "ForeArm.L", "ForeArm.R", "Hand.L", "Hand.R",
        "Thigh.L", "Thigh.R", "Calf.L", "Calf.R", "Foot.L", "Foot.R"}
MOVE = BODY | {"Grip.L", "Grip.R"}


def to_game(n):
    """a Creator joint -> the game rig's joint that carries its weight"""
    if n == "Root": return "Hips"
    base, _, side = n.partition(".")
    if base == "Shoulder": return "Chest"
    if base == "ShoulderHalf": return "UpperArm." + side
    if base in ("ElbowHalf", "ForeArmTwist", "ForeArmTwist1"): return "ForeArm." + side
    if base in ("Fingers1", "Fingers2", "Thumb1", "Thumb2"): return "Hand." + side
    return n


# ---- the Creator body: its rest skin, weights and joints
bpy.ops.wm.open_mainfile(filepath=str(B / "body.blend"))
skin = bpy.data.objects["Skin"]; rig = bpy.data.objects["Rig"]
sV = [v.co.copy() for v in skin.data.vertices]
sT = [tuple(p.vertices) for p in skin.data.polygons]
gname = {g.index: g.name for g in skin.vertex_groups}
sW = [{to_game(gname[g.group]): 0.0 for g in v.groups} for v in skin.data.vertices]
for i, v in enumerate(skin.data.vertices):
    for g in v.groups:
        k = to_game(gname[g.group]); sW[i][k] = sW[i].get(k, 0.0) + g.weight
joints = {b.name: (b.head_local.copy(), b.tail_local.copy()) for b in rig.data.bones}
tris = []
for t in sT:                                                            # (fan any quad: the skin is triangles already)
    for k in range(1, len(t) - 1): tris.append((t[0], t[k], t[k + 1]))
bvh = BVHTree.FromPolygons(sV, tris)
common.log("the founder's face from %s" % FORGE_BLEND.relative_to(SLA).as_posix())
common.log("creator body %s: %d vertices, %d triangles, %d joints" % (NAME, len(sV), len(tris), len(joints)))

# ---- the forge's founder
bpy.ops.wm.open_mainfile(filepath=str(FORGE_BLEND))
arm = bpy.data.objects["Founder"]; body = bpy.data.objects["FounderBody"]
fg = {g.index: g.name for g in body.vertex_groups}
changed, far, dmax = 0, 0, 0.0
newW = []
for v in body.data.vertices:
    old = {fg[g.group]: g.weight for g in v.groups}
    tot = sum(old.values()) or 1.0
    g_ = sum(w for n, w in old.items() if n in BODY) / tot            # (how much of this vertex the forge gave the body)
    if g_ < 1e-3:
        newW.append(None); continue
    hit = bvh.find_nearest(v.co)
    if hit[0] is None:
        newW.append(None); continue
    loc, _, fi, dist = hit
    a, b_, c = tris[fi]
    if dist > 0.02: far += 1
    dmax = max(dmax, dist)
    # barycentric weights of the hit point in its triangle
    P = [sV[a], sV[b_], sV[c]]
    from mathutils import Vector
    bw = barycentric_transform(loc, P[0], P[1], P[2], Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)))
    bw = [max(0.0, bw[0]), max(0.0, bw[1]), max(0.0, bw[2])]; s_ = sum(bw) or 1.0
    cw = {}
    for idx, f in zip((a, b_, c), bw):
        for n, w in sW[idx].items():
            cw[n] = cw.get(n, 0.0) + w * f / s_
    # the creator's head/jaw share near the collar goes to the neck (the forge's face joints stay its own)
    for n in [x for x in cw if x not in BODY and x != "Neck"]:
        cw["Neck"] = cw.get("Neck", 0.0) + cw.pop(n)
    ct = sum(cw.values()) or 1.0
    # (2026-12-03) the forge's soft Belly joint keeps its whole share (the Creator body has no belly joint)
    mix = {n: w / tot * (1.0 if n == "Belly" else 1 - g_) for n, w in old.items() if n not in BODY}
    for n, w in cw.items(): mix[n] = mix.get(n, 0.0) + g_ * w / ct
    top = sorted(mix.items(), key=lambda kv: -kv[1])[:4]
    top = [(n, w) for n, w in top if w >= 0.004]; s2 = sum(w for _, w in top) or 1.0
    newW.append({n: w / s2 for n, w in top}); changed += 1
for n in {n for w in newW if w for n in w} - set(body.vertex_groups.keys()):
    body.vertex_groups.new(name=n)
for i, w in enumerate(newW):
    if w is None: continue
    for g in list(body.data.vertices[i].groups):
        body.vertex_groups[g.group].remove([i])
    for n, x in w.items():
        body.vertex_groups[n].add([i], x, "REPLACE")
common.log("weights: %d of %d founder vertices took the Creator body's (%d more than 2 cm from its skin, the farthest %.1f mm)"
           % (changed, len(newW), far, dmax * 1000))

# ---- the joints the weights were made for
bpy.context.view_layer.objects.active = arm
for o in bpy.context.selected_objects: o.select_set(False)
arm.select_set(True)
bpy.ops.object.mode_set(mode="EDIT")
moved = []
for n in sorted(MOVE):
    if n in arm.data.edit_bones and n in joints:
        eb = arm.data.edit_bones[n]; h, t = joints[n]
        if (eb.head - h).length > 0.001: moved.append("%s %.0f mm" % (n, (eb.head - h).length * 1000))
        eb.head = h; eb.tail = t
bpy.ops.object.mode_set(mode="OBJECT")
common.log("joints moved to the Creator rig: %s" % (", ".join(moved) or "none"))
bpy.ops.wm.save_as_mainfile(filepath=str(OUT_BLEND))
common.log("wrote %s" % OUT_BLEND)
# the Face tab's model: the grafted founder as a .castmesh (face shapes, every joint) + its library (the deform joints)
import castmesh
(B / "game").mkdir(parents=True, exist_ok=True)
for m_ in body.modifiers:
    if m_.type == "ARMATURE": m_.object = arm
castmesh.write(B / "game" / "founder.castmesh", arm, [body], "founder")
common.library(B / "game" / "founder_library.json", "founder", [(b.name, b.parent.name if b.parent else "", tuple(b.head_local)) for b in arm.data.bones],
               height=max(v.co.z for v in body.data.vertices))
lib_ = json.loads((B / "game" / "founder_library.json").read_text(encoding="utf-8")); lib_["deform"] = [b.name for b in arm.data.bones if b.use_deform]
(B / "game" / "founder_library.json").write_text(json.dumps(lib_, indent=1), encoding="utf-8")
# (slice 5) the Shape tab's offsets: each founder vertex found by its rest place (0.1 mm), moved with every shape key, so
# the face's shapes keep their deltas. After the castmesh (the Creator lays the same file on it): the game's mesh only.
if SHAPE.exists():
    pts_ = json.loads(SHAPE.read_text(encoding="utf-8")).get("points") or []
    key_ = lambda x, y, z: (round(x * 1e4), round(y * 1e4), round(z * 1e4))
    off_ = {key_(p[0], p[1], p[2]): (p[3], p[4], p[5]) for p in pts_ if len(p) == 6}
    me_ = body.data; hit_ = 0; found_ = set()
    blocks_ = list(me_.shape_keys.key_blocks) if me_.shape_keys else []
    from mathutils import Vector as V_
    base_ = [key_(*v.co) for v in me_.vertices]                      # (looked up on the rest places before any moves)
    for v, k_ in zip(me_.vertices, base_):
        d_ = off_.get(k_)
        if d_ is None: continue
        dv_ = V_(d_); hit_ += 1; found_.add(k_)
        v.co += dv_
        for kb in blocks_: kb.data[v.index].co += dv_
    common.log("shape: %d of %d sculpted points found on the founder, %d vertices moved with every shape%s" % (
        len(found_), len(off_), hit_, "" if len(found_) == len(off_) else " (the rest did not match: a new topology? sculpt them again)"))
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT_BLEND))
common.log("the Face tab's model: build/game/founder.castmesh (%d vertices, %d shapes)" % (len(body.data.vertices), len(body.data.shape_keys.key_blocks) - 1 if body.data.shape_keys else 0))

# ---- export (the forge's own exporter: four bones a vertex, the manifest from this rig, its FBX settings)
blender = bpy.app.binary_path
exp = SLA / "Tools" / "CharacterForge" / "export_founder.py"
args = [blender, "--factory-startup", "-b", "--python-exit-code", "1", "-P", str(exp), "--", str(OUT_BLEND)]
if not INSTALL:
    (B / "game").mkdir(parents=True, exist_ok=True)
    args += ["--out", str(B / "game" / "Founder.fbx")]
else:
    # the game's founder as it was (the FBX is shared on main): kept beside the build so it can be put back by hand
    import shutil, time
    keep = B / "game" / ("previous_" + time.strftime("%Y%m%d-%H%M%S")); keep.mkdir(parents=True, exist_ok=True)
    for rel in ("Assets/SLA/Art/Characters/Founder.fbx", "Assets/SLA/Art/Characters/Founder.rig.json",
                "Assets/SLA/Resources/SLA/Characters/Founder.rig.json", "Assets/SLA/Resources/SLA/Characters/Founder.faces.json",
                "Assets/SLA/Resources/SLA/Characters/Founder.poses.json", "Assets/SLA/Art/Characters/Founder.materials.json",
                "Assets/SLA/Art/Characters/Founder.paint.png"):
        src = SLA / rel
        if src.exists(): shutil.copy2(src, keep / rel.replace("/", "__"))
    common.log("the game's founder before this install kept in %s (copy the files back to undo)" % keep)
    for src_, dst_, what_ in ((FACES, "Founder.faces.json", "the expressions"), (POSES, "Founder.poses.json", "the motions and hold poses")):
        if src_.exists():                                                # (FounderActor reads them, its coded ones as the fallback)
            json.loads(src_.read_text(encoding="utf-8"))                 # (a broken file stops here, not in the game)
            shutil.copy2(src_, SLA / "Assets/SLA/Resources/SLA/Characters" / dst_)
            common.log("%s (%s) into the game: Resources/SLA/Characters/%s" % (what_, src_.name, dst_))
    # the materials: the forge's own, with the Materials tab's overrides (a removed override goes back to the forge's)
    sys.path.insert(0, str(SLA / "Tools" / "CharacterForge"))
    import forge_founder as F_
    mats_ = {k: {"color": [round(c, 3) for c in rgb], "metallic": 0.0, "smoothness": round(1 - rough, 2), "grime": F_.GRIME.get(k, 0.0), "emission": None}
             for k, (rgb, rough) in sorted(F_.MAT.items())}
    if MATS.exists():
        for k, o in (json.loads(MATS.read_text(encoding="utf-8")) or {}).items():
            if k in mats_ and isinstance(o, dict):
                for f in ("color", "metallic", "smoothness", "grime"):
                    if f in o: mats_[k][f] = o[f]
        common.log("the materials with your overrides (%s) into the game: Art/Characters/Founder.materials.json" % ", ".join(sorted(json.loads(MATS.read_text(encoding="utf-8")))))
    (SLA / "Assets/SLA/Art/Characters/Founder.materials.json").write_text(json.dumps(mats_, indent=2), encoding="utf-8")
    pdst_ = SLA / "Assets/SLA/Art/Characters/Founder.paint.png"
    if PAINT.exists():
        shutil.copy2(PAINT, pdst_); common.log("the paint layer (paint/paint.png) into the game: Art/Characters/Founder.paint.png")
    elif pdst_.exists():
        pdst_.unlink(); Path(str(pdst_) + ".meta").unlink(missing_ok=True); common.log("no paint layer in the profile: the game's Founder.paint.png removed")
r = subprocess.run(args, capture_output=True, text=True, stdin=subprocess.DEVNULL)   # (no inherited stdin: see voxelweights.py)
for line in (r.stdout or "").splitlines():
    if line.startswith("EXPORT"): common.log(line)
if r.returncode != 0:
    common.log("export FAILED (exit %d): %s" % (r.returncode, (r.stderr or r.stdout or "")[-600:]))
    sys.exit(1)
common.step_done("body", NAME, "game", stale=False, installed=INSTALL, blend=str(OUT_BLEND.relative_to(SLA)).replace("\\", "/"))
common.log("body %s %s" % (NAME, "INSTALLED into the game's founder: build the player" if INSTALL else "exported as a dry run to build/game/ (add `install` to put it in the game)"))
