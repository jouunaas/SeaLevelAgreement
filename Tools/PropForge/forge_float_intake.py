"""FloatIntake: the bought floating intake. A hazard-yellow donut float rides the surface; a strainer hangs below it on
a galvanised column; a gooseneck with a blue hose collar leaves toward +Y; two orange grab loops on +-X.

  blender --factory-startup -b -P Tools/PropForge/forge_float_intake.py

Contract: origin at the waterline centre. Socket_WaterIn (strainer foot, forward down, up +X), Socket_HoseOut
(gooseneck camlock face, forward +Y, up Z), Socket_Grip (top bar of the +X loop, forward +Y, up Z).
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402
from mathutils import Vector  # noqa: E402

NAME = "FloatIntake"
RR, Rr = 0.45, 0.16          # float torus
FZ = 0.02                    # float centre (rides a touch high)
GRIP_Z = 0.33
HOSE_OUT = (0.0, 0.1, 0.38)
VIEWS = ((35, 22), (145, 22), (110, 35), (0, 8))


def build():
    F.clear_scene()
    b = F.Part("float")
    # the donut and its rubber straps
    b.torus((0, 0, FZ), RR, Rr, "SLA_HazardYellow", seg=32, tube_seg=12)
    spokes = [math.radians(a) for a in (45, 135, 225, 315)]
    for a in spokes:
        c = Vector((math.cos(a) * RR, math.sin(a) * RR, FZ))
        tan = Vector((-math.sin(a), math.cos(a), 0))
        b.torus(tuple(c), Rr + 0.012, 0.022, "SLA_Rubber", axis=tuple(tan), seg=14, tube_seg=4)
        # spoke from the column to the strap
        b.bar((math.cos(a) * 0.06, math.sin(a) * 0.06, FZ + 0.06), (math.cos(a) * (RR - Rr + 0.02), math.sin(a) * (RR - Rr + 0.02), FZ + 0.06),
              0.05, 0.04, "SLA_Galv", bevel=0.012, seg=1, up=(0, 0, 1))
    # central column + hub collar
    b.cyl((0, 0, -0.32), (0, 0, 0.16), 0.065, 0.065, "SLA_Galv", seg=16)
    b.cyl((0, 0, FZ + 0.02), (0, 0, FZ + 0.11), 0.1, 0.1, "SLA_SteelDark", seg=16, bevel=0.015)
    # strainer below (grooved drum, poles at both ends so it closes outward)
    prof = [(0.0, -0.55), (0.165, -0.55), (0.165, -0.52)]
    z = -0.505
    while z < -0.36:
        prof += [(0.155, z), (0.142, z + 0.008), (0.142, z + 0.026), (0.155, z + 0.034)]
        z += 0.042
    prof += [(0.155, -0.34), (0.165, -0.34), (0.165, -0.32), (0.11, -0.29), (0.0, -0.285)]
    b.lathe(prof, "SLA_Galv", seg=20)
    b.cyl((0, 0, -0.55), (0, 0, -0.515), 0.175, 0.175, "SLA_SteelDark", seg=20, bevel=0.01)
    for k in range(4):                                                                 # teal ribs on the drum
        a = math.pi / 4 + k * math.pi / 2
        x, y = math.cos(a) * 0.16, math.sin(a) * 0.16
        b.bar((x, y, -0.515), (x, y, -0.33), 0.03, 0.02, "SLA_PaintTeal", bevel=0.006, seg=1, up=(x, y, 0))
    b.lathe([(0.0, -0.33), (0.17, -0.33), (0.17, -0.305), (0.12, -0.275), (0.0, -0.27)], "SLA_PaintTeal", seg=20)  # cap
    # gooseneck to the hose: blue collar + camlock face
    b.tube([(0, 0, FZ + 0.1), (0, 0, HOSE_OUT[2]), (0, 0.075, HOSE_OUT[2])], 0.052, "SLA_Galv", seg=14, fillet=0.07, steps=6)
    b.cyl((0, 0.035, HOSE_OUT[2]), (0, 0.085, HOSE_OUT[2]), 0.072, 0.072, "SLA_HoseBlue", seg=16, bevel=0.012)
    b.cyl((0, 0.085, HOSE_OUT[2]), (0, HOSE_OUT[1], HOSE_OUT[2]), 0.066, 0.066, "SLA_SteelDark", seg=16, bevel=0.006)
    # orange grab loops on +-X (feet on the float top)
    for sx in (-1, 1):
        x = sx * RR
        top = FZ + Rr
        b.tube([(x, -0.13, top - 0.03), (x, -0.13, GRIP_Z), (x, 0.13, GRIP_Z), (x, 0.13, top - 0.03)], 0.026, "SLA_Interact",
               seg=10, fillet=0.07, steps=5)
        for y in (-0.13, 0.13):
            b.box((0.09, 0.08, 0.04), (x, y, top - 0.005), "SLA_SteelDark", bevel=0.012, seg=1)
    root = b.to_object(NAME, (0, 0, 0))

    F.socket("WaterIn", (0, 0, -0.55), forward=(0, 0, -1), up=(1, 0, 0), parent=root)
    F.socket("HoseOut", HOSE_OUT, forward=(0, 1, 0), up=(0, 0, 1), parent=root)
    F.socket("Grip", (RR, 0, GRIP_Z), forward=(0, 1, 0), up=(0, 0, 1), parent=root)
    F.collider("Box", "Float", (2 * (RR + Rr) + 0.02, 2 * (RR + Rr) + 0.02, 0.4), (0, 0, FZ + 0.03), parent=root)
    F.collider("Capsule", "Strainer", (0.36, 0.36, 0.6), (0, 0, -0.27), parent=root)
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main(NAME, build, lift=0.58, views=VIEWS)
