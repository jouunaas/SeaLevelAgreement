"""Review renders of the founder rig (headless Blender 5.1): the face controls and the pose tests, as clay-and-colour
Workbench frames + labelled sheets (founder_sheet.py). The donor's checks (MokkiWeekend Creator head_jawcheck /
head_lidcheck / body_bendcheck: the control at several weights, rendered) in one script.

    blender --factory-startup -b -P Tools/CharacterForge/founder_review.py -- <Founder.blend> <out dir> [face|pose|all] [arm] [body]

[arm] [body]: the armature and the skinned mesh by name (default Founder, FounderBody). The Character Creator's body
(CharacterWork/Profiles/bodies/<n>/build/body.blend) is `pose Rig Skin`: the same joint names, so the same poses.

Poses are set the way the game sets them (world-axis turns about each joint, parents first); the same numbers live in
Assets/SLA/Scripts/Runtime/Game/FounderActor.cs.
"""
import math
import os
import sys

import bpy
from mathutils import Matrix, Quaternion, Vector

argv = sys.argv[sys.argv.index("--") + 1:]
BLEND, OUT = argv[0], argv[1]
MODE = argv[2] if len(argv) > 2 else "all"
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=BLEND)
sc = bpy.context.scene
arm = bpy.data.objects[argv[3] if len(argv) > 3 else "Founder"]
body = bpy.data.objects[argv[4] if len(argv) > 4 else "FounderBody"]
keys = body.data.shape_keys.key_blocks if body.data.shape_keys else [None]   # (a body without face shapes: pose mode only)
sc.render.engine = "BLENDER_WORKBENCH"
sc.display.shading.light = "STUDIO"
sc.display.shading.color_type = "MATERIAL"
sc.display.shading.show_cavity = True
sc.display.shading.cavity_type = "WORLD"
sc.render.film_transparent = False
sc.view_settings.view_transform = "Standard"
cam_d = bpy.data.cameras.new("cam")
cam = bpy.data.objects.new("cam", cam_d)
sc.collection.objects.link(cam)
sc.camera = cam


def bone_head(n):
    bpy.context.view_layer.update()
    return arm.matrix_world @ arm.pose.bones[n].head


def reset():
    for pb in arm.pose.bones:
        pb.matrix_basis = Matrix.Identity(4)
    for k in keys[1:]:
        k.value = 0.0
    bpy.context.view_layer.update()


def rot(name, axis, deg):
    """Turn a joint about a WORLD axis through its head (the game's convention), children follow."""
    bpy.context.view_layer.update()
    pb = arm.pose.bones[name]
    M = pb.matrix.copy()
    h = M.translation.copy()
    R = Matrix.Rotation(math.radians(deg), 4, Vector(axis).normalized())
    pb.matrix = Matrix.Translation(h) @ R @ Matrix.Translation(-h) @ M
    bpy.context.view_layer.update()


def move(name, offset):
    bpy.context.view_layer.update()
    pb = arm.pose.bones[name]
    M = pb.matrix.copy()
    pb.matrix = Matrix.Translation(Vector(offset)) @ M
    bpy.context.view_layer.update()


def key(n, v):
    keys[n].value = v


LAT = (-1, 0, 0)   # the lid/eye/jaw turning axis (character's right); + turns forward towards up
UP = (0, 0, 1)


def lids(side, up, lo):
    rot("LidUp." + side, LAT, up)
    rot("LidLo." + side, LAT, lo)


def both_lids(up, lo):
    lids("L", up, lo)
    lids("R", up, lo)


def eyes(yaw, pitch):
    for sd in ("L", "R"):
        rot("Eye." + sd, UP, yaw)
        rot("Eye." + sd, LAT, pitch)


def jaw(deg):
    rot("Jaw", LAT, -deg)


def shoot(name, target, dist, az, el, scale, res=(520, 520)):
    sc.render.resolution_x, sc.render.resolution_y = res
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = scale
    a, e = math.radians(az), math.radians(el)
    t = Vector(target)
    cam.location = t + Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e))) * dist
    cam.rotation_euler = (t - cam.location).to_track_quat("-Z", "Y").to_euler()
    cam_d.clip_start, cam_d.clip_end = 0.01, 50
    sc.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)


def face_shots(name, fn, q34=False):
    reset()
    fn()
    c = (bone_head("EyeLine") + bone_head("Mouth")) / 2
    shoot("face_" + name, c, 3, 0, 4, 0.46)
    if q34:
        shoot("face_" + name + "_q34", c, 3, 38, 8, 0.5)


def idle_arms():
    rot("UpperArm.R", (0, 1, 0), -72)
    rot("UpperArm.L", (0, 1, 0), 72)
    rot("ForeArm.R", (0, 0, 1), 12)
    rot("ForeArm.L", (0, 0, 1), -12)


# ---- face: every control alone, at intermediate weights, and combined (talking while smiling or squinting)
FACE = [
    ("neutral_rest", lambda: None, True),
    ("lids_comfortable", lambda: both_lids(10, -2), False),
    ("deadpan", lambda: both_lids(-8, 3), False),
    ("blink_half", lambda: both_lids(-25, 8), False),
    ("blink_closed", lambda: (lids("L", -48, 12), lids("R", -48 + 0, 12)), True),
    ("wink_L", lambda: lids("L", -48, 12), False),
    ("squint", lambda: both_lids(-12, 16), False),
    ("wide", lambda: both_lids(28, -10), False),
    ("look_left", lambda: eyes(28, 0), False),
    ("look_right_up", lambda: eyes(-26, 16), False),
    ("look_down", lambda: eyes(0, -18), False),
    ("jaw_10", lambda: jaw(10), False),
    ("jaw_20", lambda: jaw(20), True),
    ("jaw_30", lambda: jaw(30), False),
    ("open_model", lambda: key("mouthOpenModel", 1.0), True),
    ("open_model_half", lambda: key("mouthOpenModel", 0.5), False),
    ("smile", lambda: (key("mouthSmileLeft", 1), key("mouthSmileRight", 1)), True),
    ("smile_half_talk", lambda: (key("mouthSmileLeft", .5), key("mouthSmileRight", .5), jaw(14)), False),
    ("frown", lambda: (key("mouthFrownLeft", 1), key("mouthFrownRight", 1)), False),
    ("funnel_talk", lambda: (key("mouthFunnel", 1), jaw(10)), False),
    ("press", lambda: (key("mouthPress", 1),), False),
    ("upper_up", lambda: key("mouthUpperUp", 1), False),
    ("stretch", lambda: (key("mouthStretchLeft", 1), key("mouthStretchRight", 1), jaw(8)), False),
    ("tongue_out", lambda: (jaw(22), key("tongueOut", 1)), True),
    ("pleased", lambda: (key("mouthSmileLeft", .8), key("mouthSmileRight", .8), both_lids(-6, 14)), True),
    ("suspicious", lambda: (lids("L", -16, 14), lids("R", 4, 4), key("mouthPress", .6), key("mouthFrownLeft", .4), eyes(-18, 0)), True),
    ("panic", lambda: (both_lids(30, -12), key("mouthOpenModel", .7), jaw(16), key("mouthStretchLeft", .5), key("mouthStretchRight", .5)), True),
    ("squint_talk", lambda: (both_lids(-12, 16), jaw(16), key("mouthFunnel", .4)), False),
]

POSES = [
    ("rest", lambda: None),
    ("idle", idle_arms),
    ("walk", lambda: (idle_arms(), rot("Thigh.R", (1, 0, 0), -28), rot("Calf.R", (1, 0, 0), 25), rot("Thigh.L", (1, 0, 0), 22),
                      rot("UpperArm.R", (1, 0, 0), 20), rot("UpperArm.L", (1, 0, 0), -20))),
    ("crouch", lambda: (idle_arms(), move("Hips", (0, 0, -0.22)), rot("Thigh.R", (1, 0, 0), -75), rot("Thigh.L", (1, 0, 0), -75),
                        rot("Calf.R", (1, 0, 0), 110), rot("Calf.L", (1, 0, 0), 110), rot("Foot.R", (1, 0, 0), -35), rot("Foot.L", (1, 0, 0), -35),
                        rot("Spine", (1, 0, 0), -14))),
    ("head_turn_L", lambda: (idle_arms(), rot("Neck", UP, 21), rot("Head", UP, 37))),
    ("head_turn_R_up", lambda: (idle_arms(), rot("Neck", UP, -21), rot("Head", UP, -37), rot("Head", LAT, 22))),
    ("head_down", lambda: (idle_arms(), rot("Neck", LAT, -10), rot("Head", LAT, -18))),
    ("carry_hose", lambda: (idle_arms(), rot("UpperArm.R", (1, 0, 0), -62), rot("UpperArm.L", (1, 0, 0), -62),
                            rot("ForeArm.R", (1, 0, 0), -30), rot("ForeArm.L", (1, 0, 0), -30))),
    ("show_badge", lambda: (idle_arms(), rot("UpperArm.L", (1, 0, 0), -70), rot("ForeArm.L", (1, 0, 0), -35),
                            rot("Badge", (1, 0, 0), -80), move("Badge", (0.03, -0.30, 0.42)))),
    ("arms_up", lambda: (rot("UpperArm.R", (0, 1, 0), 40), rot("UpperArm.L", (0, 1, 0), -40))),
]

if MODE in ("face", "all"):
    for name, fn, q in FACE:
        face_shots(name, fn, q)
if MODE in ("pose", "all"):
    for name, fn in POSES:
        reset()
        fn()
        c = Vector((0, 0, 0.95))
        shoot("pose_" + name, c, 6, 0, 6, 2.3, (440, 520))
        shoot("pose_" + name + "_q34", c, 6, 40, 10, 2.3, (440, 520))
        shoot("pose_" + name + "_side", c, 6, 90, 4, 2.3, (440, 520))
    # the armpit and hem close up in the idle pose, and the headset from above
    reset()
    idle_arms()
    shoot("detail_armpit_R", bone_head("UpperArm.R") + Vector((0, 0, -0.05)), 3, 60, 0, 0.5)
    shoot("detail_hem_back", Vector((0, 0, 0.8)), 3, 180, 0, 0.7)
    reset()
    rot("Neck", UP, -21)
    rot("Head", UP, -37)
    shoot("detail_headset_turned", bone_head("Head") + Vector((0, 0, 0.2)), 3, 25, 45, 0.6)
reset()
print("REVIEW done", OUT)
