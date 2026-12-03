"""(2026-11-20, CHAR-08) Body setup, step IMPORT: a body profile's model.

  blender -b --python body_import.py -- <body name>

Two kinds of source (profile.json `source` / `legacy`):
  legacy = <Cast name>   a body of the frozen cast (CharacterWork/Cast/<Name>/<Name>.blend, the editable source its last
                         export wrote): already rigged on the shared skeleton, weighted, UV'd, painted. Its head's own
                         pieces (eyes, lids, brows, teeth, tongue, whiskers, a hat ...: everything that rides only the head's
                         joints) are left out; the skin keeps its old head until a character cuts it off (step CUT). Its
                         library (poses, clips, seat, materials) comes along: the same skeleton, so they stay right.
                         The steps skeleton / weights / check are done (the old pipeline made them).
  source = <a full Tripo model>   the body set up from scratch: here its meshes joined into one skin "Skin" (the file's
                         AI texture is left out: reference only), turned by `turn` degrees about Z so it faces -Y, scaled
                         to `height` metres, its feet on z = 0, centred in x / y on its legs (or `center` [x, y] metres);
                         fresh UVs (Smart UV Project). Then the steps POINTS (its landmarks), RIG (the shared skeleton and
                         its weights), POSES (solved for it) and READY (its maps).
Writes (legacy) build/body.blend, body.castmesh + body_library.json (+ its maps), every step done; (a file)
build/body_src.blend + body_src.castmesh (+ _library.json), profile steps.import.
"""
import json
import shutil
import sys
from pathlib import Path

import bpy

sys.path.insert(0, str(Path(__file__).resolve().parent))
import castmesh
import common

NAME = sys.argv[sys.argv.index("--") + 1]
D = common.folder("body", NAME); B = D / "build"; B.mkdir(parents=True, exist_ok=True)
prof = common.load("body", NAME)
legacy = prof.get("legacy")
if not legacy:
    import math
    import numpy as np
    from mathutils import Matrix
    import meshops
    src = D / prof["source"]; H = float(prof.get("height", 1.75))
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if src.suffix.lower() == ".fbx": bpy.ops.import_scene.fbx(filepath=str(src))
    else: bpy.ops.import_scene.gltf(filepath=str(src))
    obs = [o for o in bpy.data.objects if o.type == "MESH"]
    for o in [x for x in bpy.data.objects if x.type != "MESH"]: bpy.data.objects.remove(o)
    for o in obs: o.data.transform(o.matrix_world); o.matrix_world = Matrix(); o.parent = None
    parts = prof.get("whole_parts")
    # (SLA 2026-12-03) `whole_parts.split` {part: {"drop_above": z}}: a part's loose pieces above z (model units, before the
    # scaling) removed first - the founder's shorts (part 28) carry a stray eye cap at the head
    for pn, rule in ((parts or {}).get("split") or {}).items():
        o = bpy.data.objects.get(pn)
        if o is None or "drop_above" not in rule: continue
        import bmesh as _bm
        bm = _bm.new(); bm.from_mesh(o.data); bm.verts.ensure_lookup_table()
        seen, gone = set(), []
        for v in bm.verts:
            if v.index in seen: continue
            comp, stack = [], [v]; seen.add(v.index)
            while stack:
                x = stack.pop(); comp.append(x)
                for e in x.link_edges:
                    y = e.other_vert(x)
                    if y.index not in seen: seen.add(y.index); stack.append(y)
            if sum(c.co.z for c in comp) / len(comp) > float(rule["drop_above"]): gone += comp
        _bm.ops.delete(bm, geom=gone, context="VERTS"); bm.to_mesh(o.data); bm.free(); o.data.update()
        common.log("split %s: %d vertices above z %.3f left out" % (pn, len(gone), float(rule["drop_above"])))
    # (SLA) `whole_parts.rigid` {part: bone}: pieces kept apart and riding one joint (the founder's headset and badge)
    rigid_parts = []
    for pn, bone in ((parts or {}).get("rigid") or {}).items():
        o = bpy.data.objects.get(pn)
        if o is None: common.log("NOTE rigid part %s is not in the file" % pn); continue
        o["rigid"] = bone; rigid_parts.append(o)
    towel_parts = parts.get("towel") if parts else None
    if isinstance(towel_parts, list):
        towel = meshops.join_objects([bpy.data.objects[n] for n in towel_parts], "Towel")
    else:
        towel = bpy.data.objects[towel_parts] if towel_parts else None
    skin_parts = [bpy.data.objects[n] for n in parts["skin"]] if parts else obs
    roles = parts.get("roles") if parts else None
    if roles:
        from texraster import LABELS
        labels = [LABELS.index(roles.get(o.name, "skin")) for o in skin_parts]
        skin, _, _, _ = meshops.weld_objects(skin_parts, "Skin", weld=0.00005, stitch_tol=0.00012,
                                             label_layer="role", labels=labels)
    else:
        skin = meshops.join_objects(skin_parts, "Skin") if len(skin_parts) > 1 else skin_parts[0]
    skin.name = skin.data.name = "Skin"
    if parts and parts.get("bridge_neck"):
        left, right, bridge_faces = meshops.bridge_source_neck(skin.data, parts["bridge_neck"])
        common.log("source neck: bridged loops of %d and %d edges with %d faces" % (left, right, bridge_faces))
    for o in [x for x in obs if x is not skin and x is not towel and x not in rigid_parts]:   # (the joined copy is the body: the parts go - left in, the
        me_o = o.data; bpy.data.objects.remove(o)                       #  segmented beaver's 12 high-poly parts rode into its character's
        if me_o.users == 0: bpy.data.meshes.remove(me_o)                #  FBX with Tripo's own material and broke the player build)
    P = meshops.mesh_verts(skin)
    a = math.radians(float(prof.get("turn", 0.0))); c_, s_ = math.cos(a), math.sin(a)
    P = P @ np.array([[c_, s_, 0], [-s_, c_, 0], [0, 0, 1]])
    base = P[:, 2].min()
    scale = H / max(float(np.ptp(P[:, 2])), 1e-9)
    if prof.get("scale"):                                                # (SLA) a fixed scale: the founder keeps the forge's frame
        scale = float(prof["scale"]); H = float(np.ptp(P[:, 2])) * scale
    P[:, 2] -= base; P *= scale
    if prof.get("center"): cx, cy = map(float, prof["center"])
    else:
        low = P[P[:, 2] < 0.35 * H]                                    # (the legs: the body's x / y middle, whatever the arms do)
        # (2026-11-22, round 10; the owner's fox: its big tail hangs down to 0.2 of the height, off to one side and behind, and
        #  pulled the middle 12 cm sideways and 27 cm back - every mirrored point missed) the shins alone (0.06-0.16 of the
        #  height: no feet, no tail) say where the legs are; when they disagree sideways with the whole band, something hangs
        #  into it and the shins are used. (The beavers: within 4 mm - they centre as before.)
        shin = P[(P[:, 2] >= 0.06 * H) & (P[:, 2] < 0.16 * H)]
        if len(shin) > 20 and abs(0.5 * (low[:, 0].min() + low[:, 0].max()) - 0.5 * (shin[:, 0].min() + shin[:, 0].max())) > 0.03 * H:
            common.log("NOTE something hangs into the legs' height (a tail?): the body centred on its shins")
            low = shin
        cx = 0.5 * (low[:, 0].min() + low[:, 0].max())
        cy = 0.5 * (low[:, 1].min() + low[:, 1].max())
    P[:, 0] -= cx; P[:, 1] -= cy
    if parts:
        from mathutils import Vector
        matrix = Matrix.Translation(Vector((-cx, -cy, -base * scale))) @ Matrix.Diagonal((scale, scale, scale, 1)) @ Matrix.Rotation(a, 4, "Z")
        (B / "source_frame.json").write_text(json.dumps([list(row) for row in matrix]), encoding="utf-8")
        if towel:
            towel.data.transform(matrix)
            towel.name = "Towel"
            towel.data.materials.clear()
            towel.data.materials.append(bpy.data.materials.new("CA_Towel"))
            for polygon in towel.data.polygons:
                polygon.use_smooth = True
            towel["rigid"] = "Root"
        for o in rigid_parts:
            o.data.transform(matrix)
            for polygon in o.data.polygons:
                polygon.use_smooth = True
    skin.data.vertices.foreach_set("co", P.astype(np.float32).ravel()); skin.data.update()
    n_in = len(skin.data.vertices)
    # (2026-11-21, round 6; the owner's segmented T-pose beaver: 12 parts, 151 300 vertices) a SEGMENTED export's parts share
    # their borders exactly: welded (profile `weld`, of the height; 0 = off) it is one closed skin - unwelded, a hand was a
    # piece apart from its arm and the limbs' weights (they flood through joined skin) stopped at every part's border
    import bmesh
    wd = float(prof.get("weld", 1e-4)) * H
    if wd > 0:
        bm_ = bmesh.new(); bm_.from_mesh(skin.data); nb0 = sum(1 for e in bm_.edges if e.is_boundary)
        bmesh.ops.remove_doubles(bm_, verts=bm_.verts, dist=wd); nb1 = sum(1 for e in bm_.edges if e.is_boundary)
        bm_.to_mesh(skin.data); bm_.free(); skin.data.update()
        common.log("welded at %.2f mm: %d -> %d vertices, open edges %d -> %d" % (wd * 1000, n_in, len(skin.data.vertices), nb0, nb1))
    # the BUDGET (profile `budget`, vertices; 0 = off): a whole Tripo model is ~150 000 (the cast's bodies 6 - 10 000); reduced
    # symmetrically like a head's parts (head_parts.reduce), before the UVs are laid
    BUDGET = int(prof.get("budget", 24000) or 0)
    if BUDGET and len(skin.data.vertices) > BUDGET:
        n0 = len(skin.data.vertices)
        md = skin.modifiers.new("budget", "DECIMATE"); md.decimate_type = "COLLAPSE"; md.ratio = BUDGET / n0
        md.use_symmetry = True; md.symmetry_axis = "X"
        dg = bpy.context.evaluated_depsgraph_get(); me2 = bpy.data.meshes.new_from_object(skin.evaluated_get(dg))
        skin.modifiers.remove(md); old = skin.data; skin.data = me2; bpy.data.meshes.remove(old); skin.data.name = "Skin"
        common.log("reduced to the budget: %d -> %d vertices (%d faces)" % (n0, len(skin.data.vertices), len(skin.data.polygons)))
    skin.data.materials.clear(); skin.data.materials.append(bpy.data.materials.new("CA_Fur"))
    for p_ in skin.data.polygons: p_.use_smooth = True
    while skin.data.uv_layers: skin.data.uv_layers.remove(skin.data.uv_layers[0])
    skin.data.uv_layers.new(name="UVMap")
    bpy.ops.object.select_all(action="DESELECT"); skin.select_set(True); bpy.context.view_layer.objects.active = skin
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.003, area_weight=0.0, scale_to_bounds=False)
    # (packed again, turned freely: on the segmented beaver's 48 000 small triangles the unwrap left the islands on 12.8 %
    # of the map - its paint would have been blurry)
    try: bpy.ops.uv.pack_islands(rotate=True, margin=0.002)
    except Exception as ex_: common.log("uv: the islands not packed again (%s)" % ex_)
    bpy.ops.object.mode_set(mode="OBJECT")
    arm = meshops.make_rig("Rig", [("Root", None, (0, 0, 0), (0, 0, 0.1 * H))]); skin["rigid"] = "Root"
    bpy.ops.wm.save_as_mainfile(filepath=str(B / "body_src.blend"))
    castmesh.write(B / "body_src.castmesh", arm, [skin] + ([towel] if towel else []) + rigid_parts, NAME)
    common.library(B / "body_src_library.json", NAME, [("Root", "", (0, 0, 0))], height=H)
    q = sum(1 for p_ in skin.data.polygons if len(p_.vertices) == 4)
    common.step_done("body", NAME, "import", verts=len(skin.data.vertices), quads=round(q / max(len(skin.data.polygons), 1), 3), height=H)
    common.log("body %s imported: %d meshes joined, %d vertices (%.0f %% quads), %.2f m tall" % (NAME, len(obs), len(skin.data.vertices), 100.0 * q / max(len(skin.data.polygons), 1), H))
    sys.exit(0)
CAST = common.WORK / "Cast" / legacy
GAME = common.WORK.parent / "Assets" / "Characters" / "Cast"
# (round 12) the originals archived: the body's own copies of the cast's inputs (source/legacy: its .blend, maps, library)
OWN = D / "source" / "legacy"
BLEND = CAST / (legacy + ".blend") if (CAST / (legacy + ".blend")).exists() else OWN / (legacy + ".blend")
ARTD = GAME / "Art" / legacy if (GAME / "Art" / legacy).exists() else OWN
LIBF = GAME / "Resources" / "Cast" / (legacy + "_library.json")
if not LIBF.exists(): LIBF = OWN / (legacy + "_library.json")
bpy.ops.wm.open_mainfile(filepath=str(BLEND))
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
HEADJ = {"Head", "Jaw", "Eye.L", "Eye.R", "Lid.Up.L", "Lid.Lo.L", "Lid.Up.R", "Lid.Lo.R", "Ear.L", "Ear.R", "Ear2.L", "Ear2.R"}
dropped = []
for o in [x for x in bpy.data.objects if x.type == "MESH"]:
    groups = {g.name for g in o.vertex_groups}
    rigid_head = (o.parent_type == "BONE" and o.parent_bone in HEADJ) or (groups and groups <= HEADJ)
    if o.name != "Skin" and rigid_head: dropped.append(o.name); bpy.data.objects.remove(o)
for o in [x for x in bpy.data.objects if x.type == "MESH"]:
    if o.data.shape_keys: o.shape_key_clear()                        # (the old head's face keys: the new head brings its own)
# (2026-11-25, CHAR-14) the owner's WEIGHTS edits on a cast body (the Workshop's Weights tab on it: tune/weights.json, deltas
# per point) laid on the cast's own weights - none were before (body_rig.py, which lays them on a Tripo body, cannot run on
# a cast body: its skeleton and weights are the cast's); at most 4 joints again. No file: the cast's weights as they were.
CAST_SRC = Path(__file__).resolve().parents[2] / "Cast" / "src"
if str(CAST_SRC) not in sys.path: sys.path.insert(0, str(CAST_SRC))
import weights_layer
LAYER = weights_layer.apply([o for o in bpy.data.objects if o.type == "MESH"], arm, D, log=common.log, rewrite=False)
if LAYER:
    _parts = {pt.get("name") for pt in json.loads(weights_layer.path(D).read_text(encoding="utf-8")).get("parts", [])}
    for o in [x for x in bpy.data.objects if x.type == "MESH" and x.name in _parts]:   # (only the meshes the edit is on: the cast's others stay as they were)
        gn_ = {g.index: g.name for g in o.vertex_groups}; capped_ = 0
        for v in o.data.vertices:
            gs_ = sorted(v.groups, key=lambda g: -g.weight)
            if len(gs_) > 4 or any(g.weight < 0.004 for g in gs_):
                keep_ = [g for g in gs_[:4] if g.weight >= 0.004]; tot_ = sum(g.weight for g in keep_) or 1.0
                drop_ = [(gn_[g.group], g.weight) for g in gs_ if g not in keep_]; vals_ = [(gn_[g.group], g.weight / tot_) for g in keep_]
                for nm_, _ in drop_: o.vertex_groups[nm_].remove([v.index])
                for nm_, w_ in vals_: o.vertex_groups[nm_].add([v.index], w_, "REPLACE")
                capped_ += 1
        if capped_: common.log("the owner's weights on %s: %d vertices back to at most 4 joints" % (o.name, capped_))
    common.log("the owner's weights (tune/weights.json, %s) laid on the cast's" % LAYER[:10])
bpy.ops.wm.save_as_mainfile(filepath=str(B / "body.blend"))
# the legacy maps and library beside it
for f in ARTD.glob(legacy + "_Body_*.png"): shutil.copy2(f, B / f.name.replace(legacy + "_", NAME + "_"))
L = json.loads(LIBF.read_text(encoding="utf-8"))
L["id"] = NAME; L["faces"] = [dict(name="neutral", bones=[], keys=[])]; L["source"] = "creator legacy " + legacy
if LAYER: L["weightsLayer"] = LAYER                                   # (the edit this model carries: the Workshop's baseline)
(B / "body_library.json").write_text(json.dumps(L, indent=1), encoding="utf-8")
meshes = [o for o in bpy.data.objects if o.type == "MESH"]
castmesh.write(B / "body.castmesh", arm, meshes, NAME, mats={"CA_Fur": str(B / (NAME + "_Body"))})
for s in ("import", "points", "rig", "poses"): common.step_done("body", NAME, s, legacy=legacy)
common.log("body %s from the cast's %s: %s kept, %s left out (its head's pieces)" % (NAME, legacy, [o.name for o in meshes], dropped))
