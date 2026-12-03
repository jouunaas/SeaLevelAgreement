"""(2026-11-20, CHAR-08) Head setup, step IMPORT: a Tripo PARTS head (a .glb of `tripo_part_N` meshes) into its profile.

  blender -b --python head_import.py -- <head name>

Reads profile.json `source` (the file as given, in source/), puts the head in the head's own frame (its base's centre at
the origin, Z up, facing -Y, `size` metres tall: 0.45 unless set), guesses what each part is (partsguess.py) and writes
  build/parts.json        per part: number, vertices, the guess and why, centre, sphere fit, welded neighbours
  build/parts.castmesh    every part a mesh of its own ("part_<n>", material "role_<role>": the Workshop colours by role)
  build/parts_library.json
  profile.json            roles (the guesses where none are set yet: the owner's answers are kept), own (the loose roles
                          kept as pieces), frame (eye line, spacing, forward), steps.import
"""
import json
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import castmesh
import common
import meshops
import partsguess

NAME = sys.argv[sys.argv.index("--") + 1]
D = common.folder("head", NAME); B = D / "build"; B.mkdir(parents=True, exist_ok=True)
prof = common.load("head", NAME)
assert prof and prof.get("source"), "head %s: no profile with a source file (creator.sh head new <name> <file.glb>)" % NAME
src = D / prof["source"]
bpy.ops.wm.read_factory_settings(use_empty=True)
if src.suffix.lower() == ".fbx": bpy.ops.import_scene.fbx(filepath=str(src))
else: bpy.ops.import_scene.gltf(filepath=str(src))
obs = meshops.face_source_parts([o for o in bpy.data.objects if o.type == "MESH"], prof)
assert obs, "head %s: no meshes in %s" % (NAME, src.name)


def num(o, k):
    t = o.name.split(".")[0].split("_")[-1]
    return int(t) if t.isdigit() else 1000 + k


obs = sorted(obs, key=lambda o: num(o, 0)); NUM = {o.name: num(o, k) for k, o in enumerate(obs)}
obs = meshops.split_parts(obs, NUM, prof.get("split"))   # (round 11: a part Tripo made of two things, cut apart: profile `split`)
# apply each object's transform into its mesh, then one frame for all: base centre at the origin, `size` tall
for o in obs:
    o.data.transform(o.matrix_world); o.matrix_world.identity(); o.parent = None
allv = np.concatenate([np.array([v.co[:] for v in o.data.vertices]) for o in obs])
skin_o = max(obs, key=lambda o: len(o.data.vertices)); SV = np.array([v.co[:] for v in skin_o.data.vertices])
z0, z1 = allv[:, 2].min(), allv[:, 2].max(); size = float(prof.get("size", 0.45)); k = size / (z1 - z0)
off = np.array([SV[:, 0].mean(), SV[:, 1].mean(), z0])
from mathutils import Matrix, Vector
Mt = Matrix.Diagonal((k, k, k, 1.0)) @ Matrix.Translation(Vector((-off).tolist()))
for o in obs: o.data.transform(Mt)

parts = []
for o in obs:
    me = o.data; V = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("co", V); V = V.reshape(-1, 3)
    E = np.empty(len(me.edges) * 2, np.int64); me.edges.foreach_get("vertices", E); E = E.reshape(-1, 2)
    le = np.empty(len(me.loops), np.int64); me.loops.foreach_get("edge_index", le)
    bd = np.unique(E[np.bincount(le, minlength=len(E)) == 1].ravel()) if len(E) else np.zeros(0, int)
    parts.append(dict(i=NUM[o.name], name=o.name, V=V, bd=V[bd] if len(bd) else np.zeros((0, 3)), col=None, faces=len(me.polygons)))
FACING = prof.get("facing")   # (2026-11-24, CHAR-11) opt-in: the way the file's face looks (file axes), when the guess turns it round
A = partsguess.analyse(parts, facing=FACING)
# the face square to the frame: turned about Z so it looks straight along -Y, the eyes' middle on x = 0 (the face's centre
# line: every left / right point and joint is mirrored across it)
fr0 = A["frame"]
# (SLA 2026-12-03) profile `frame_keep`: the file's own frame (already facing -Y, centred on the skin), no turn and no
# shift onto the eyes' middle: the founder's eyes are not a mirrored pair (11.4 and 7.1 cm off the middle, at different
# heights and depths), and squaring the face to them turned the head
if A["eyes"] and not prof.get("frame_keep"):
    import math as _m
    fwv = np.array(fr0["forward"]); ang = _m.atan2(fwv[0], -fwv[1])         # (the turn that takes the forward onto -Y)
    em = np.array(fr0["eye_mid"])
    Mr = Matrix.Translation(Vector((0.0, 0.0, 0.0))) @ Matrix.Rotation(-ang, 4, "Z")
    p_em = Mr @ Vector(em.tolist()); Mfix = Matrix.Translation(Vector((-p_em.x, 0.0, 0.0))) @ Mr
    for o in obs: o.data.transform(Mfix)
    for p, o in zip(parts, obs):
        me = o.data; V = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("co", V); p["V"] = V.reshape(-1, 3)
        R3 = np.array(Mfix)[:3, :3]; t3 = np.array(Mfix)[:3, 3]
        p["bd"] = p["bd"] @ R3.T + t3 if len(p["bd"]) else p["bd"]
    A = partsguess.analyse(parts, facing=[0.0, -1.0, 0.0] if FACING else None)   # (turned: the face looks down -Y now)
    common.log("frame: turned %.1f deg about Z, moved %.4f m in x (the eyes' middle on the centre line)" % (_m.degrees(-ang), -p_em.x))
    Mt = Mfix @ Mt
# (SLA 2026-12-03) profile `eyes_source` {L/R: {centre, r}} in FILE coordinates (the forge's fitted eye spheres): into the
# head frame as the EYES step's own centres, and the frame's eye line, middle and spacing from them
if prof.get("eyes_source"):
    Mh = np.array(Mt)
    E = prof.setdefault("eyes", {})
    cs = {}
    for side, e in prof["eyes_source"].items():
        c = Mh[:3, :3] @ np.array(e["centre"], float) + Mh[:3, 3]; cs[side] = c
        E.setdefault(side, {}); E[side]["centre"] = [round(float(x), 5) for x in c]; E[side]["r"] = round(float(e["r"]) * k, 5)
    if "L" in cs and "R" in cs:
        mid = (cs["L"] + cs["R"]) / 2
        A["frame"].update(eye_mid=[float(x) for x in mid], eye_line=float(mid[2]), eye_spacing=float(abs(cs["L"][0] - cs["R"][0])),
                          forward=[0.0, -1.0, 0.0], lateral=[-1.0, 0.0, 0.0])
        common.log("eyes from the profile (file coordinates): L %s  R %s, eye line %.4f, spacing %.4f" % (E["L"], E["R"], mid[2], abs(cs["L"][0] - cs["R"][0])))
G = A["guess"]
roles = {str(i): r for i, (r, _) in G.items()}
have = prof.get("roles") or {}
if have and set(have) == set(roles): roles = have                     # (the owner's answers stay)
else: prof["own"] = A["own"]

# the parts as the Workshop shows them: each its own mesh, a material per role, on a two-bone rig (Root, Head)
arm_d = bpy.data.armatures.new("Rig"); arm = bpy.data.objects.new("Rig", arm_d); bpy.context.scene.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode="EDIT")
eb = arm_d.edit_bones.new("Root"); eb.head = (0, 0, 0); eb.tail = (0, 0, 0.05 * size)
eh = arm_d.edit_bones.new("Head"); eh.head = (0, 0, 0.1 * size); eh.tail = (0, 0, 0.5 * size); eh.parent = eb
bpy.ops.object.mode_set(mode="OBJECT")
mats = {}
for o in obs:
    r = roles.get(str(NUM[o.name]), "skin"); o.name = o.data.name = "part_%d" % NUM[o.name]
    m = mats.get(r) or bpy.data.materials.new("role_" + r); mats[r] = m
    o.data.materials.clear(); o.data.materials.append(m); o["rigid"] = "Head"
castmesh.write(B / "parts.castmesh", arm, obs, NAME + "_parts")
fr = A["frame"]
common.library(B / "parts_library.json", NAME + "_parts", [("Root", "", (0, 0, 0)), ("Head", "Root", (0, 0, 0.1 * size))],
               seat=dict(eyeMid=[0.0, float(fr["eye_mid"][1]), float(fr["eye_line"])], headTop=[0.0, 0.0, size], mouth=[0.0, float(fr["eye_mid"][1]), float(fr["eye_line"]) - fr["eye_spacing"]]),
               height=size)
info = [dict(i=int(p["i"]), verts=len(p["V"]), faces=p["faces"], guess=G[p["i"]][0], why=G[p["i"]][1],
             centre=[round(float(x), 4) for x in p["V"].mean(0)], sphere=[[round(float(x), 4) for x in A["spheres"][p["i"]][0]], round(A["spheres"][p["i"]][1], 4), round(A["spheres"][p["i"]][2], 4)],
             welded=sorted(int(q) for q in A["welded"][p["i"]])) for p in parts]
(B / "parts.json").write_text(json.dumps(dict(file=prof["source"], scale=k, offset=off.tolist(), frame=fr, eyes=A["eyes"], parts=info), indent=1), encoding="utf-8")
prof = common.load("head", NAME); prof["roles"] = roles; prof.setdefault("own", A["own"]); prof["frame"] = fr
prof["import"] = dict(scale=k, offset=off.tolist(), parts=len(parts), matrix=[list(r) for r in Mt])   # (file -> head frame, every step uses it)
common.save("head", NAME, prof)
common.step_done("head", NAME, "import", parts=len(parts))
common.log("head %s imported: %d parts, %.3f m tall (x%.3f); roles %s" % (NAME, len(parts), size, k, json.dumps({r: sorted(int(i) for i, rr in roles.items() if rr == r) for r in sorted(set(roles.values()))})))
