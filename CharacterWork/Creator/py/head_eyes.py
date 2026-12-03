"""(2026-11-20, CHAR-08) Head setup, step EYES: a clean eyeball in each eye, the Eye / Lid joints, the head's UVs.

  blender -b --python head_eyes.py -- <head name>

From build/head_parts.blend (step PARTS), every time (so the eyes can be built again and again). Per side: a sphere fitted to the Tripo eye piece (EyePiece.L / R), or the profile's
own `eyes.<side>.centre / r` (the Workshop's sliders), and a CLEAN ball there ("EyeBall.<side>", material CA_Eyeball: the
game's eye shader draws the iris and the pupil from the eye's centre, radius and gaze, so the ball needs no UVs; it turns
with the Eye joint). Where the skin covers the ball (a sculpt with its lids closed over the eye piece: the full-O beaver),
the opening is cut: the skin's faces inside the ball's sphere (+ `eyes.opening`, 0.12 of r) in front of its centre go
(`eyes.cut`: auto | yes | no). The joints Eye.<side>, Lid.Up.<side>, Lid.Lo.<side> at the ball's centre (the lids turn
about it). Then the UVs of the skin and the pieces (Smart UV Project: the topology is final here; painting starts on
them). Writes build/head_eyes.blend, head_eyes.castmesh + head_eyes_library.json (with `eyes`), profile eyes + steps.eyes.
"""
import json
import math
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
import castmesh
import common
import meshops
import partsguess

NAME = sys.argv[sys.argv.index("--") + 1]
ARGS = dict(a.split("=", 1) for a in sys.argv[sys.argv.index("--") + 2:] if "=" in a)
D = common.folder("head", NAME); B = D / "build"
prof = common.load("head", NAME); size = float(prof.get("size", 0.45)); EY = prof.get("eyes") or {}
bpy.ops.wm.open_mainfile(filepath=str(common.stage(B, "parts", "blend")))   # (always the PARTS step's head: eyes again start clean)
skin = bpy.data.objects["Skin"]; arm = bpy.data.objects["Rig"]
fw = Vector(prof.get("frame", {}).get("forward", [0, -1, 0])).normalized()
cuts = {}; eyes = {}
for side in ("L", "R"):
    own = EY.get(side) or {}
    piece = bpy.data.objects.get("EyePiece." + side)
    if own.get("centre") and own.get("r"): c, r = Vector(own["centre"]), float(own["r"])
    elif piece:
        cc, rr, res = partsguess.sphere_fit(meshops.mesh_verts(piece)); c, r = Vector(cc.tolist()), float(rr)
    else:
        common.log("eye %s: no eye piece and no centre in the profile: skipped (give it one in the EYES step)" % side); continue
    nd = EY.get("nudge") or {}                                            # (the Workshop's sliders: both eyes, mirrored)
    if nd:
        mv = nd.get("move", [0, 0, 0]); sgn = 1.0 if side == "L" else -1.0
        c = c + Vector((sgn * float(mv[0]), float(mv[1]), float(mv[2]))); r = r * float(nd.get("size", 1.0))
    eyes[side] = (c, r)
    # is the ball covered by the skin in front? (a ray from in front toward the ball's front point)
    bm = bmesh.new(); bm.from_mesh(skin.data); bm.transform(skin.matrix_world); bvh = BVHTree.FromBMesh(bm); bm.free()
    # (2026-11-22, round 10; the owner's segmented fox: half-shut LIDS over the upper half of the ball - the front point
    #  was under them and the cut took the lids away) covered = the skin over the ball's front AND over its lower front: a
    #  sculpt with its eyes shut (the beaver's full-O). A half-shut lid leaves the lower front bare: no cut.
    def _covered(d):
        p = c + d * r; return bvh.ray_cast(p + fw * 3 * r, -fw, 3 * r - 1e-4)[0] is not None
    up_ = Vector((0.0, 0.0, 1.0)); low_ = (fw - up_ * 0.7).normalized()
    mode = EY.get("cut", "auto"); covered = _covered(fw) and _covered(low_)
    if mode == "yes" or (mode == "auto" and covered):
        margin = float(EY.get("opening", 0.12)); rr2 = r * (1 + margin)
        bm = bmesh.new(); bm.from_mesh(skin.data)
        M = skin.matrix_world; dead = []
        for f in bm.faces:
            ok = True
            for v in f.verts:
                p = M @ v.co; d = p - c
                if d.length > rr2 or d.dot(fw) < -0.3 * r: ok = False; break
            if ok: dead.append(f)
        bmesh.ops.delete(bm, geom=dead, context="FACES"); bm.to_mesh(skin.data); bm.free()
        cuts[side] = len(dead)
        common.log("eye %s: the skin covered the ball: %d faces cut (opening r x %.2f)" % (side, len(dead), 1 + margin))
    else:
        cuts[side] = 0
        # (2026-11-22, round 10; the segmented fox) an open / half-shut eye whose socket the sculpt modelled INSIDE the ball:
        # the push below laid that hidden skin over the ball's bare lower half (patches of skin through the eye). Faces wholly
        # deep inside the ball (every vertex under 0.95 r; never a lid's) are hidden by it from everywhere: they go. (The
        # marten's and the rabbit's rims hug the ball at 0.95-1.025 r: nothing of theirs is that deep.)
        bm = bmesh.new(); bm.from_mesh(skin.data); M = skin.matrix_world
        rl = bm.verts.layers.int.get("role"); deep_r = 0.95 * r
        dead = [f for f in bm.faces if all((M @ v.co - c).length < deep_r and (rl is None or v[rl] != 3) for v in f.verts)]
        if dead:
            bmesh.ops.delete(bm, geom=dead, context="FACES")
            loose = [v for v in bm.verts if not v.link_faces]
            if loose: bmesh.ops.delete(bm, geom=loose, context="VERTS")
            bm.to_mesh(skin.data); skin.data.update()
            common.log("eye %s: %d skin faces hidden deep inside the ball removed (the sculpt's socket under it)" % (side, len(dead)))
        bm.free()
    # the skin in front of the eye never INSIDE the ball: a lid edge the sculpt dipped into it would stay inside when the
    # lid turns down over the eye, and the iris showed through the shut lid (the beaver, 2026-11-20). Such vertices go out
    # onto a shell just outside the ball (the lids then slide over it).
    M = skin.matrix_world; Mi = M.inverted(); rmin = r * 1.025; pushed = 0
    for v in skin.data.vertices:
        p = M @ v.co; d = p - c
        if d.length < rmin and d.dot(fw) > -0.5 * r and d.length > 1e-9: v.co = Mi @ (c + d.normalized() * rmin); pushed += 1
    if pushed: skin.data.update(); common.log("eye %s: %d skin vertices were inside the ball: moved onto it (r x 1.025)" % (side, pushed))
    # the clean ball
    bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=32, v_segments=24, radius=r)
    bmesh.ops.translate(bm, verts=bm.verts, vec=c)
    me = bpy.data.meshes.new("EyeBall." + side); bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = True
    ball = bpy.data.objects.new("EyeBall." + side, me); bpy.context.scene.collection.objects.link(ball)
    me.materials.append(bpy.data.materials.get("CA_Eyeball") or bpy.data.materials.new("CA_Eyeball")); ball["rigid"] = "Eye." + side
    if piece: bpy.data.objects.remove(piece)
assert eyes, "head %s: no eyes" % NAME
# the joints: the eye and its two lids at the ball's centre (the lids turn about it)
bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode="EDIT")
eb = arm.data.edit_bones
for side, (c, r) in eyes.items():
    for n, tail in (("Eye." + side, c + fw * r * 1.5), ("Lid.Up." + side, c + Vector((0, 0, r * 1.2))), ("Lid.Lo." + side, c - Vector((0, 0, r * 1.2)))):
        b = eb.get(n) or eb.new(n); b.head = c; b.tail = tail; b.parent = eb["Head"]
bpy.ops.object.mode_set(mode="OBJECT")
# UVs: the skin and every piece but the balls (painting starts on them). The same cut lays the same UVs again (Smart UV
# Project is deterministic); a DIFFERENT cut changes the skin and its layout: the head's paint (paint/, kept by its place
# on the head) is laid onto the new layout when READY runs again (paintapply.py).
topo = [len(skin.data.vertices), len(skin.data.polygons)]
was = (prof.get("uv") or {}).get("skin")
painted = [p.name for p in (D / "paint").glob("*") if p.is_file()] if (D / "paint").exists() else []
if painted and was and was != topo:                                     # (READY reprojects the paint onto the new layout by place)
    common.log("eyes %s: the skin changes (%s -> %s vertices / faces): the head's paint follows when READY runs again (reprojected by place)" % (NAME, was, topo))
for o in [x for x in bpy.data.objects if x.type == "MESH" and not x.name.startswith("EyeBall")]:
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
    if not o.data.uv_layers: o.data.uv_layers.new(name="UVMap")
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.004, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")
bpy.ops.wm.save_as_mainfile(filepath=str(common.stage(B, "eyes", "blend")))
meshes = [o for o in bpy.data.objects if o.type == "MESH"]
castmesh.write(common.stage(B, "eyes", "castmesh"), arm, meshes, NAME)
fr = prof.get("frame") or {}
lib_eyes = [dict(side=s, ball="EyeBall." + s, gaze=[float(x) for x in fw], centre=[float(x) for x in c], radius=float(r), converge=0.6) for s, (c, r) in eyes.items()]
common.library(common.stage(B, "eyes", "library"), NAME,[(b.name, b.parent.name if b.parent else "", tuple(b.head_local)) for b in arm.data.bones], eyes=lib_eyes,
               seat=dict(eyeMid=[0.0, float(fr.get("eye_mid", [0, 0, 0])[1]), float(fr.get("eye_line", 0.3 * size))], headTop=[0.0, 0.0, size],
                         mouth=[0.0, float(fr.get("eye_mid", [0, 0, 0])[1]), float(fr.get("eye_line", 0.3 * size)) - float(fr.get("eye_spacing", 0.1 * size))]),
               height=size)
prof = common.load("head", NAME); E = prof.setdefault("eyes", {})
for s, (c, r) in eyes.items(): E.setdefault(s, {}); E[s]["fitted"] = dict(centre=[round(float(x), 5) for x in c], r=round(float(r), 5)); E[s]["cut_faces"] = cuts[s]
prof["uv"] = dict(skin=topo, at=common.now())
common.save("head", NAME, prof)
common.step_done("head", NAME, "eyes", eyes={s: dict(r=round(float(r), 4), cut=cuts[s]) for s, (c, r) in eyes.items()})
common.log("head %s eyes: %s" % (NAME, json.dumps({s: dict(centre=[round(float(x), 4) for x in c], r=round(float(r), 4), cut=cuts[s]) for s, (c, r) in eyes.items()})))
