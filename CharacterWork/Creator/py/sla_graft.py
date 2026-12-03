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
    mix = {n: w / tot * (1 - g_) for n, w in old.items() if n not in BODY}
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
                "Assets/SLA/Resources/SLA/Characters/Founder.rig.json"):
        src = SLA / rel
        if src.exists(): shutil.copy2(src, keep / rel.replace("/", "__"))
    common.log("the game's founder before this install kept in %s (copy the files back to undo)" % keep)
r = subprocess.run(args, capture_output=True, text=True, stdin=subprocess.DEVNULL)   # (no inherited stdin: see voxelweights.py)
for line in (r.stdout or "").splitlines():
    if line.startswith("EXPORT"): common.log(line)
if r.returncode != 0:
    common.log("export FAILED (exit %d): %s" % (r.returncode, (r.stderr or r.stdout or "")[-600:]))
    sys.exit(1)
common.step_done("body", NAME, "game", stale=False, installed=INSTALL, blend=str(OUT_BLEND.relative_to(SLA)).replace("\\", "/"))
common.log("body %s %s" % (NAME, "INSTALLED into the game's founder: build the player" if INSTALL else "exported as a dry run to build/game/ (add `install` to put it in the game)"))
