"""(SLA 2026-12-03) A head's review sheet: shadowed EEVEE renders (a sun, not Workbench: Workbench hides self-shadow folds),
the faces the game will use, beside each other. Headless:

    blender -b --factory-startup --python sla_face_sheet.py -- <head name> [stage=head] [faces=neutral,pleased,...] [out=<png>]

From build/<stage>.blend (head: after FACES; head_rig: the rig as modelled). Frames: the resting face from the front with the
profile's points (red: guessed, green: placed by hand), the same at three-quarters, the blink, the named faces of the
library, the jaw open (jawOpen 1, with jawOpenFix when the neutral made one) and the speech shapes. Writes
build/review/face_sheet.png (+ one png a frame).
"""
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Quaternion, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import common

argv = sys.argv[sys.argv.index("--") + 1:]
NAME = argv[0]
OPT = dict(a.split("=", 1) for a in argv[1:] if "=" in a)
prof = common.load("head", NAME)
D = common.folder("head", NAME); B = D / "build"; R = B / "review"; R.mkdir(parents=True, exist_ok=True)
stage = OPT.get("stage", "head")
bpy.ops.wm.open_mainfile(filepath=str(B / (stage + ".blend")))
lib = json.loads((B / (stage + "_library.json")).read_text(encoding="utf-8")) if (B / (stage + "_library.json")).exists() else {}
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
meshes = [o for o in bpy.data.objects if o.type == "MESH"]
size = float(prof.get("size", 0.45))

# ---- the stage: clay, a sun with soft shadows, a grey world
scn = bpy.context.scene
for eng in ("BLENDER_EEVEE_NEXT", "BLENDER_EEVEE"):
    try: scn.render.engine = eng; break
    except TypeError: pass
scn.render.resolution_x = scn.render.resolution_y = 520; scn.render.film_transparent = False
scn.world = scn.world or bpy.data.worlds.new("W"); scn.world.use_nodes = True
scn.world.node_tree.nodes["Background"].inputs[0].default_value = (0.32, 0.33, 0.35, 1); scn.world.node_tree.nodes["Background"].inputs[1].default_value = 0.7
for o in [o for o in bpy.data.objects if o.type in ("LIGHT", "CAMERA")]: bpy.data.objects.remove(o, do_unlink=True)
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN")); scn.collection.objects.link(sun)
sun.data.energy = 3.2; sun.data.angle = math.radians(6); sun.rotation_euler = (math.radians(52), 0, math.radians(-28))


def clay(name, rgb, rough=0.6):
    m = bpy.data.materials.new(name); m.use_nodes = True
    bs = m.node_tree.nodes.get("Principled BSDF"); bs.inputs["Base Color"].default_value = (*rgb, 1); bs.inputs["Roughness"].default_value = rough
    return m


SKIN, EYE, TOOTH, PT, PTH = clay("c_skin", (0.47, 0.70, 0.60)), clay("c_eye", (0.92, 0.92, 0.9), 0.3), clay("c_tooth", (0.95, 0.94, 0.88), 0.4), clay("c_pt", (0.9, 0.12, 0.1)), clay("c_pth", (0.1, 0.8, 0.2))
for o in meshes:
    m = EYE if o.name.startswith("Eye") else TOOTH if "Teeth" in o.name else SKIN
    o.data.materials.clear(); o.data.materials.append(m)
    for p in o.data.polygons: p.use_smooth = True
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scn.collection.objects.link(cam); scn.camera = cam
cam.data.lens = 85


def look(yaw_deg, dist=2.0, z=None, target=None):
    t = Vector(target or (0, -0.05, size * 0.5)); z = size * 0.5 if z is None else z
    a = math.radians(yaw_deg); cam.location = Vector((math.sin(a) * dist, -math.cos(a) * dist, z))
    cam.rotation_euler = (t - cam.location).to_track_quat("-Z", "Y").to_euler()


# ---- the points (small spheres), shown on the first frames only
pts = []
placed = set(prof.get("points_placed") or [])
for n, p in (prof.get("points") or {}).items():
    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.007, location=p, segments=12, ring_count=8)
    s = bpy.context.object; s.data.materials.append(PTH if n in placed else PT); pts.append(s)


def show_points(on):
    for s in pts: s.hide_render = not on


def pose(qs):
    for pb in arm.pose.bones: pb.rotation_mode = "QUATERNION"; pb.rotation_quaternion = Quaternion()
    for j, q in (qs or {}).items():
        pb = arm.pose.bones.get(j)
        if pb: Rq = pb.bone.matrix_local.to_quaternion(); pb.rotation_quaternion = Rq.inverted() @ Quaternion(q) @ Rq
    bpy.context.view_layer.update()


def keys(kw):
    for o in meshes:
        if not o.data.shape_keys: continue
        for kb in o.data.shape_keys.key_blocks[1:]: kb.value = float(kw.get(kb.name, 0.0))


jaw_deg = float(lib.get("jawDeg", prof.get("jaw_deg", 24.0)))
faces = {f["name"]: f for f in lib.get("faces", [])}


def face(name=None, extra_keys=None, jaw_open=0.0, blink=False):
    qs, kw = {}, dict(extra_keys or {})
    if name and name in faces:
        for b_ in faces[name]["bones"]: qs[b_["b"]] = b_["q"]
        for k_ in faces[name]["keys"]: kw[k_["k"]] = k_["w"]
    if blink:
        for b_ in lib.get("blink") or []: qs[b_["b"]] = b_["q"]
    jo = max(jaw_open, float(kw.pop("jawOpen", 0.0)))
    if jo > 0:
        qj = Quaternion((1, 0, 0), math.radians(jaw_deg * jo))
        qs["Jaw"] = list(qj @ Quaternion(qs["Jaw"])) if "Jaw" in qs else list(qj)
        kw["jawOpenFix"] = jo
    pose(qs); keys(kw)


frames = []


def shot(label):
    f = R / ("face_%02d_%s.png" % (len(frames), label.replace(" ", "_").replace("/", "-")))
    scn.render.filepath = str(f); bpy.ops.render.render(write_still=True); frames.append((f, label))


show_points(True); face(); look(0); shot("rest + points (red guessed)")
look(-35); shot("rest 3-4 + points")
show_points(False); look(0)
face(blink=True); shot("blink")
for n in (OPT.get("faces") or "pleased,suspicious,panic,happy").split(","):
    if n in faces: face(n); shot(n)
face(jaw_open=1.0); shot("jawOpen 1")
face(extra_keys={"mouthStretchLeft": 1, "mouthStretchRight": 1, "mouthStretch": 1}, jaw_open=0.35); shot("speech wide")
face(extra_keys={"mouthFunnel": 1}, jaw_open=0.35); shot("speech round")
face(extra_keys={"mouthSmileLeft": 1, "mouthSmileRight": 1}); shot("smile keys")
look(-35); face("pleased"); shot("pleased 3-4")
common.log("face sheet frames: %s" % ", ".join(l for _, l in frames))
(R / "frames.json").write_text(json.dumps([[str(f), l] for f, l in frames]), encoding="utf-8")
