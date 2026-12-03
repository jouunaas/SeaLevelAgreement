"""Crew: the player avatar, 1.75 m, facing -Y. Hard hat, hi-vis vest with an inflatable life-vest collar, work
trousers, dark boots. Built for a simple transform rig (no skinning): every limb is its own object on a pivot.

  blender --factory-startup -b -P Tools/PropForge/forge_crew.py

Hierarchy (root "Crew" is an empty at the feet):
  Torso  (pivot at the hips, z 0.95)      - pelvis, vest + stripes, collar, belt, neck
    Head (pivot at the neck, z 1.5)       - head, face, hard hat; Socket_Head on the hat top
    ArmL / ArmR (pivots at the shoulders) - straight down; Socket_HandL / Socket_HandR in the palms
  LegL / LegR (pivots at the hips)        - children of the root so a torso lean never drags the feet
Character right = Blender -X (= Unity +X). The game tints SLA_CrewVest / SLA_CrewHat per player. No colliders.
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402

NAME = "Crew"
HIP_Z = 0.95
NECK = (0.0, 0.0, 1.5)
SHOULDER = (0.255, 0.0, 1.4)
HAND_Z = 0.84
HAT_TOP = 1.75
VIEWS = ((35, 12), (145, 15), (200, 15), (0, 5))


def build():
    F.clear_scene()
    root = F.empty(NAME, (0, 0, 0), size=0.3)

    # ---- Torso
    t = F.Part("torso")
    t.box((0.38, 0.23, 0.2), (0, 0.0, 0.95), "SLA_Cloth", bevel=0.06, seg=2)                       # pelvis
    t.box((0.38, 0.235, 0.06), (0, 0.0, 1.03), "SLA_SteelDark", bevel=0.02, seg=1)                 # belt
    t.box((0.4, 0.23, 0.18), (0, 0.0, 1.13), "SLA_Cloth", bevel=0.06, seg=2)                       # shirt waist
    t.box((0.44, 0.25, 0.42), (0, 0.0, 1.27), "SLA_CrewVest", bevel=0.08, seg=3)                   # vest
    for z in (1.12, 1.22):                                                                         # reflective stripes
        for sy in (-1, 1):
            t.box((0.3, 0.012, 0.035), (0, sy * 0.127, z), "SLA_White", bevel=0.005, seg=1)
    t.box((0.34, 0.075, 0.17), (0, -0.115, 1.37), "SLA_CrewVest", bevel=0.035, seg=2)              # life-jacket front
    t.box((0.045, 0.012, 0.19), (0, -0.155, 1.36), "SLA_SteelDark", bevel=0.005, seg=1)            # buckle strap
    t.box((0.07, 0.016, 0.05), (0, -0.158, 1.33), "SLA_Galv", bevel=0.008, seg=1)                  # buckle
    t.torus((0, 0.0, 1.47), 0.12, 0.06, "SLA_CrewVest", seg=18, tube_seg=8)                         # inflatable collar
    t.cyl((0, 0, 1.45), (0, 0, 1.55), 0.055, 0.05, "SLA_Skin", seg=12)                              # neck
    torso = t.to_object("Torso", (0, 0, HIP_Z), parent=root)

    # ---- Head (pivot at the neck)
    h = F.Part("head")
    h.sphere((0, -0.005, 1.6), (0.105, 0.11, 0.12), "SLA_Skin", u=16, v=10)
    h.sphere((0, -0.115, 1.585), (0.028, 0.025, 0.032), "SLA_Skin", u=8, v=6)                       # nose
    for sx in (-1, 1):
        h.sphere((sx * 0.042, -0.098, 1.625), 0.02, "SLA_SteelDark", u=8, v=6)                      # eyes
        h.sphere((sx * 0.105, 0.0, 1.595), (0.022, 0.03, 0.035), "SLA_Skin", u=8, v=6)              # ears
    h.box((0.07, 0.02, 0.02), (0, -0.1, 1.545), "SLA_SteelDark", bevel=0.008, seg=1)                # mouth
    # hard hat: one lathe (underside, brim, dome), front peak, crest
    h.lathe([(0.0, 1.648), (0.168, 1.648), (0.168, 1.664), (0.137, 1.67), (0.134, 1.705), (0.112, 1.735),
             (0.065, 1.749), (0.0, HAT_TOP)], "SLA_CrewHat", seg=22)
    h.sphere((0, -0.155, 1.657), (0.1, 0.055, 0.014), "SLA_CrewHat", u=12, v=6)
    h.bar((0, -0.11, 1.715), (0, 0.11, 1.715), 0.035, 0.06, "SLA_CrewHat", bevel=0.012, seg=1, up=(0, 0, 1))
    head = h.to_object("Head", NECK, parent=torso, parent_origin=(0, 0, HIP_Z))

    # ---- Arms (pivot at the shoulders, hanging straight down)
    arms = {}
    for side, sx in (("L", 1), ("R", -1)):
        a = F.Part("arm" + side)
        sh = (sx * SHOULDER[0], 0.0, SHOULDER[2])
        a.sphere(sh, (0.075, 0.08, 0.078), "SLA_Cloth", u=12, v=8)
        a.tube([sh, (sx * 0.262, 0.0, 1.15), (sx * 0.268, 0.0, 0.9)], [0.07, 0.064, 0.058], "SLA_Cloth", seg=10)
        a.cyl((sx * 0.268, 0.0, 0.925), (sx * 0.268, 0.0, 0.885), 0.064, 0.064, "SLA_CrewVest", seg=10)  # cuff band
        a.sphere((sx * 0.27, -0.005, HAND_Z), (0.052, 0.058, 0.072), "SLA_Skin", u=12, v=8)            # hand
        arms[side] = a.to_object("Arm" + side, sh, parent=torso, parent_origin=(0, 0, HIP_Z))

    # ---- Legs (pivot at the hips, children of the root)
    for side, sx in (("L", 1), ("R", -1)):
        g = F.Part("leg" + side)
        hip = (sx * 0.11, 0.0, HIP_Z - 0.03)
        g.tube([hip, (sx * 0.112, 0.0, 0.5), (sx * 0.114, 0.0, 0.14)], [0.098, 0.088, 0.08], "SLA_Cloth", seg=10)
        g.box((0.15, 0.28, 0.14), (sx * 0.114, -0.035, 0.075), "SLA_SteelDark", bevel=0.045, seg=2)           # boot
        g.box((0.16, 0.29, 0.03), (sx * 0.114, -0.035, 0.015), "SLA_SteelDark", bevel=0.01, seg=1)          # sole
        g.to_object("Leg" + side, hip, parent=root)

    F.socket("Head", (0, 0, HAT_TOP), forward=(0, -1, 0), up=(0, 0, 1), parent=head, parent_origin=NECK)
    for side, sx in (("L", 1), ("R", -1)):
        sh = (sx * SHOULDER[0], 0.0, SHOULDER[2])
        F.socket("Hand" + side, (sx * 0.27, -0.01, HAND_Z), forward=(0, -1, 0), up=(0, 0, 1), parent=arms[side],
                 parent_origin=sh)
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main(NAME, build, views=VIEWS)
