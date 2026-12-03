"""(2026-11-20, CHAR-08) Head setup, step PARTS (Apply): the head built from the roles the person gave its parts.

  blender -b --python head_parts.py -- <head name>

  skin, muzzle, nose, lid, ear, inner_ear (+ brow / tongue unless kept as pieces)  -> ONE welded surface "Skin" (the role
                                each vertex came from in its int attribute "role", the faces in a material per role)
  hat -> "Hat", teeth_up -> "TeethUp", teeth_lo -> "TeethLo", whisker -> "Whiskers", tongue -> "Tongue", brow -> "Brow.L/R"
  eyeball -> "EyePiece.L/R" (step EYES puts a clean eye there; an eye piece that was WELDED into the surface is simply not
                                in the Skin: its place is the socket)
  drop -> left out
Writes build/head_parts.blend (step EYES always starts from it), head_parts.castmesh + head_parts_library.json (the
Workshop's view: a three-bone rig Root / Neck / Head, the pieces rigid on the Head), profile.json steps.parts.
"""
import json
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import castmesh
import common
import meshops

NAME = sys.argv[sys.argv.index("--") + 1]
D = common.folder("head", NAME); B = D / "build"
prof = common.load("head", NAME); roles = prof.get("roles") or {}; own = set(prof.get("own") or [])
imp = prof.get("import") or {}; size = float(prof.get("size", 0.45))
assert roles, "head %s: no roles (step PARTS: give each part its role)" % NAME
src = D / prof["source"]
bpy.ops.wm.read_factory_settings(use_empty=True)
if src.suffix.lower() == ".fbx": bpy.ops.import_scene.fbx(filepath=str(src))
else: bpy.ops.import_scene.gltf(filepath=str(src))
obs = meshops.face_source_parts(sorted([o for o in bpy.data.objects if o.type == "MESH"], key=lambda o: o.name), prof)


def num(o, k):
    t = o.name.split(".")[0].split("_")[-1]
    return int(t) if t.isdigit() else 1000 + k


k_, off = float(imp.get("scale", 1.0)), np.array(imp.get("offset", [0, 0, 0]), float)
Mt = Matrix(imp["matrix"]) if imp.get("matrix") else Matrix.Diagonal((k_, k_, k_, 1.0)) @ Matrix.Translation(Vector((-off).tolist()))   # (the import's frame)
NUM = {o.name: num(o, k) for k, o in enumerate(obs)}
obs = meshops.split_parts(obs, NUM, prof.get("split"))   # (round 11: as IMPORT cut them)
byrole = {}
for k, o in enumerate(obs):
    o.data.transform(o.matrix_world); o.matrix_world.identity(); o.parent = None; o.data.transform(Mt)
    byrole.setdefault(roles.get(str(NUM[o.name]), "skin"), []).append(o)
SKINLIKE = ["skin", "muzzle", "nose", "lid", "ear", "inner_ear"] + (["brow"] if "brow" not in own else []) + (["tongue"] if "tongue" not in own else [])
LABELS = ["skin", "muzzle", "nose", "lid", "brow", "ear", "inner_ear", "tongue"]
sk_objs = [o for r in SKINLIKE for o in byrole.get(r, [])]
sk_lab = [LABELS.index(r) for r in SKINLIKE for o in byrole.get(r, [])]
assert sk_objs, "head %s: no part is skin" % NAME
skin, n0, n1, ns = meshops.weld_objects(sk_objs, "Skin", weld=1e-5 * size, stitch_tol=5e-4 * size, label_layer="role", labels=sk_lab)
common.log("Skin: %d parts welded, %d -> %d vertices, %d T-junctions stitched" % (len(sk_objs), n0, n1, ns))
# ---- (2026-11-27) profile `seam_close` (mm): two skin parts whose borders do not quite meet (the owner's fox: the upper
# and the lower head, slits up to 12 cm long behind the ears) - the skin's OPEN-EDGE vertices within that distance of each
# other are merged, then what is still a small open loop is filled. Opt-in: no other head changes. Keep it under the
# mesh's edge length: an eye socket's or the neck ring's own neighbours must not merge.
SEAM = float(prof.get("seam_close", 0) or 0) * 1e-3
if SEAM > 0:
    import bmesh
    bm = bmesh.new(); bm.from_mesh(skin.data)
    def open_loops():
        be = [e for e in bm.edges if len(e.link_faces) == 1]; adj = {}; seen = set(); out = []
        for e in be:
            for v in e.verts: adj.setdefault(v, []).append(e)
        for e in be:
            if e in seen: continue
            st = [e]; es = []
            while st:
                x = st.pop()
                if x in seen: continue
                seen.add(x); es.append(x)
                for v in x.verts: st += [y for y in adj[v] if y not in seen]
            out.append(es)
        return out
    l0 = open_loops()
    bv = list({v for es in l0 for e in es for v in e.verts})
    bmesh.ops.remove_doubles(bm, verts=bv, dist=SEAM)
    small = [es for es in open_loops() if len(es) <= int(prof.get("seam_fill_max", 10))]
    if small: bmesh.ops.holes_fill(bm, edges=[e for es in small for e in es], sides=0)
    l1 = open_loops(); bm.normal_update(); bm.to_mesh(skin.data); bm.free(); skin.data.update()
    common.log("Skin seams closed within %.1f mm: %d open loops -> %d (%s edges)" % (SEAM * 1000, len(l0), len(l1), sorted((len(es) for es in l1), reverse=True)))
# materials by role (the Workshop shows the roles; the texture step paints by them): a face takes its verts' majority role
lab = np.zeros(len(skin.data.vertices), int)
if "role" in skin.data.attributes: skin.data.attributes["role"].data.foreach_get("value", lab)
ear_min_z = (prof.get("face_source") or {}).get("ear_min_z")
if ear_min_z is not None:
    source_from_head = Mt.inverted()
    for vertex in skin.data.vertices:
        if (source_from_head @ vertex.co).z > float(ear_min_z):
            lab[vertex.index] = LABELS.index("ear")
    skin.data.attributes["role"].data.foreach_set("value", lab.astype(np.int32))
used = sorted(set(lab.tolist()))
for r in used: skin.data.materials.append(bpy.data.materials.get("role_" + LABELS[r]) or bpy.data.materials.new("role_" + LABELS[r]))
for p in skin.data.polygons:
    vs = lab[list(p.vertices)]; vals, cnt = np.unique(vs, return_counts=True); p.material_index = used.index(int(vals[cnt.argmax()]))
for p in skin.data.polygons: p.use_smooth = True
# ---- the game's budget: a Tripo triangle soup (~140 k vertices) is reduced to `budget` vertices (symmetric across the
# face's middle, so the left side mirrors the right; the parts' borders kept by their materials). The game's characters
# are 35-60 k vertices in all (2026-11-20); a quad export from Tripo (5-20 k faces) needs no reduction and keeps its loops.
BUDGET = int(prof.get("budget", 16000) or 0)


def reduce(o, target, what):
    n = len(o.data.vertices)
    if not target or n <= target: return n
    if not o.users_collection: bpy.context.scene.collection.objects.link(o)
    md = o.modifiers.new("budget", "DECIMATE"); md.decimate_type = "COLLAPSE"; md.ratio = target / n
    md.use_symmetry = True; md.symmetry_axis = "X"
    dg = bpy.context.evaluated_depsgraph_get(); me2 = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    o.modifiers.remove(md); old = o.data; o.data = me2; bpy.data.meshes.remove(old)
    common.log("%s reduced to the budget: %d -> %d vertices (%d faces)" % (what, n, len(o.data.vertices), len(o.data.polygons)))
    return len(o.data.vertices)


if BUDGET and len(skin.data.vertices) > BUDGET:
    n1 = reduce(skin, BUDGET, "Skin")
    # the role per vertex again from its faces' materials (the reduction merges vertices: the majority role wins)
    mi = np.empty(len(skin.data.polygons), np.int64); skin.data.polygons.foreach_get("material_index", mi)
    votes = np.zeros((len(skin.data.vertices), len(used)), int)
    for p, m in zip(skin.data.polygons, mi.tolist()):
        for v in p.vertices: votes[v, m] += 1
    lab = np.array([used[i] for i in votes.argmax(1)], int)
    if "role" in skin.data.attributes: skin.data.attributes.remove(skin.data.attributes["role"])
    at = skin.data.attributes.new("role", "INT", "POINT"); at.data.foreach_set("value", lab.astype(np.int32))
    for p in skin.data.polygons: p.use_smooth = True
# ---- (2026-11-27, the owner's smooth low-poly fox: 3.3 k skin vertices) profile `subdivide`: N levels of Catmull-Clark
# on the welded skin (and the brow pieces): a designed low-poly head keeps its forms and gets round silhouettes - ears,
# cheek lobes - and enough points for the lids and lips to bend. Opt-in: no other head changes. The role per vertex is
# taken again from its faces' materials.
SUBDIV = int(prof.get("subdivide", 0) or 0)


def subdivide(o, what):
    if not SUBDIV: return
    if not o.users_collection: bpy.context.scene.collection.objects.link(o)
    n = len(o.data.vertices)
    # (a Tripo quad export arrives as triangle pairs: joined back into quads first - a third fewer points after the
    # subdivision, and the loops stay loops)
    import bmesh
    bm = bmesh.new(); bm.from_mesh(o.data)
    bmesh.ops.join_triangles(bm, faces=bm.faces[:], cmp_materials=True, angle_face_threshold=0.7, angle_shape_threshold=0.9)
    nq = sum(1 for f in bm.faces if len(f.verts) == 4); nt = sum(1 for f in bm.faces if len(f.verts) == 3)
    bm.to_mesh(o.data); bm.free(); o.data.update()
    common.log("%s: triangle pairs joined: %d quads, %d triangles left" % (what, nq, nt))
    md = o.modifiers.new("subdivide", "SUBSURF"); md.levels = SUBDIV; md.render_levels = SUBDIV
    # (SLA 2026-12-03) profile `subdivide_type: "simple"`: every new point ON the old surface (no rounding in), so the face
    # rigged here still lies on the game's founder mesh it is grafted back onto (the forge subdivides the same way)
    md.subdivision_type = "SIMPLE" if prof.get("subdivide_type") == "simple" else "CATMULL_CLARK"
    md.boundary_smooth = "PRESERVE_CORNERS"
    dg = bpy.context.evaluated_depsgraph_get(); me2 = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    o.modifiers.remove(md); old = o.data; o.data = me2; bpy.data.meshes.remove(old)
    for p in o.data.polygons: p.use_smooth = True
    common.log("%s subdivided x%d: %d -> %d vertices (%d faces)" % (what, SUBDIV, n, len(o.data.vertices), len(o.data.polygons)))


if SUBDIV:
    subdivide(skin, "Skin")
    mi = np.empty(len(skin.data.polygons), np.int64); skin.data.polygons.foreach_get("material_index", mi)
    votes = np.zeros((len(skin.data.vertices), len(used)), int)
    for p, m in zip(skin.data.polygons, mi.tolist()):
        for v in p.vertices: votes[v, m] += 1
    lab = np.array([used[i] for i in votes.argmax(1)], int)
    if "role" in skin.data.attributes: skin.data.attributes.remove(skin.data.attributes["role"])
    at = skin.data.attributes.new("role", "INT", "POINT"); at.data.foreach_set("value", lab.astype(np.int32))
pieces = {}


def piece(role, name):
    objs = byrole.get(role, [])
    if not objs: return None
    o = meshops.join_objects(objs, name); o.data.materials.append(bpy.data.materials.get("piece_" + role) or bpy.data.materials.new("piece_" + role))   # (piece_: not the skin's role_ materials)
    if BUDGET: reduce(o, max(2000, BUDGET // 4), name)                    # (a piece: a quarter of the head's budget at most)
    for p in o.data.polygons: p.use_smooth = True
    pieces[name] = len(o.data.vertices); return o


for role, name in (("hat", "Hat"), ("teeth_up", "TeethUp"), ("teeth_lo", "TeethLo"), ("whisker", "Whiskers")): piece(role, name)
if "tongue" in own: piece("tongue", "Tongue")
if "brow" in own and byrole.get("brow"):
    for side, sgn in (("L", 1), ("R", -1)):                              # (the character's left is +X)
        objs = [o for o in byrole["brow"] if sgn * meshops.mesh_verts(o)[:, 0].mean() > 0]
        if objs:
            o = meshops.join_objects(objs, "Brow." + side); o.data.materials.append(bpy.data.materials.get("piece_brow") or bpy.data.materials.new("piece_brow"))
            subdivide(o, "Brow." + side)
            for p in o.data.polygons: p.use_smooth = True
            pieces["Brow." + side] = len(o.data.vertices)
# (2026-11-22, round 11; the owner's fixed boy rabbit: BOTH eyeballs in one part) an eyeball part reaching well over both
# sides is cut into its loose pieces first, each then going to its own side (by its middle) - else both eyes went left
eyeparts = []
for o in byrole.get("eyeball", []):
    xs_ = meshops.mesh_verts(o)[:, 0]
    if (xs_ > 0.02 * size).sum() > 10 and (xs_ < -0.02 * size).sum() > 10:
        NUM_ = {o.name: 0}; ps_ = meshops.split_parts([o], NUM_, [0])
        for p_ in ps_:
            if p_ not in obs: obs.append(p_)                              # (removed with the source parts below)
        eyeparts += ps_; common.log("eyeballs: one part with both eyes cut into %d pieces" % len(ps_))
    else: eyeparts.append(o)
for side, sgn in (("L", 1), ("R", -1)):
    objs = [o for o in eyeparts if sgn * meshops.mesh_verts(o)[:, 0].mean() > 0]
    if objs:
        o = meshops.join_objects(objs, "EyePiece." + side); o.data.materials.append(bpy.data.materials.get("piece_eyeball") or bpy.data.materials.new("piece_eyeball"))
        pieces["EyePiece." + side] = len(o.data.vertices)
for o in obs: bpy.data.objects.remove(o)                                 # (the source parts: the new objects hold them)
# a first rig: Root at the base, Neck, Head (the face's joints come in step RIG)
SV = meshops.mesh_verts(skin); zb = float(SV[:, 2].min()); yc = float(np.median(SV[SV[:, 2] < zb + 0.15 * size][:, 1])) if (SV[:, 2] < zb + 0.15 * size).any() else 0.0
arm = meshops.make_rig("Rig", [("Root", None, (0, 0, 0), (0, 0, 0.03 * size)), ("Neck", "Root", (0, yc, zb + 0.02 * size), (0, yc, zb + 0.12 * size)),
                               ("Head", "Neck", (0, yc, zb + 0.12 * size), (0, yc, zb + 0.6 * size))])
meshes = [skin] + [bpy.data.objects[n] for n in pieces]
for o in meshes: o["rigid"] = "Head"
bpy.ops.wm.save_as_mainfile(filepath=str(common.stage(B, "parts", "blend")))
castmesh.write(common.stage(B, "parts", "castmesh"), arm, meshes, NAME)
fr = prof.get("frame") or {}
common.library(common.stage(B, "parts", "library"), NAME,[(b.name, b.parent.name if b.parent else "", tuple(b.head_local)) for b in arm.data.bones],
               seat=dict(eyeMid=[0.0, float(fr.get("eye_mid", [0, 0, 0])[1]), float(fr.get("eye_line", 0.3 * size))], headTop=[0.0, 0.0, size],
                         mouth=[0.0, float(fr.get("eye_mid", [0, 0, 0])[1]), float(fr.get("eye_line", 0.3 * size)) - float(fr.get("eye_spacing", 0.1 * size))]),
               height=size)
common.step_done("head", NAME, "parts", skin=n1, pieces=pieces)
common.log("head %s built: Skin %d vertices (%d faces), pieces %s" % (NAME, n1, len(skin.data.polygons), json.dumps(pieces)))
