"""HeavyPump: the big crane-deployed pump. A vertical red pump (volute at the bottom, motor above, cream fan cowl) in a
red lifting cage on a steel skid; the suction coupling flange is under the middle, an orange lifting eye on the top
beam, a FLOW dial on the cream control box, discharge up on +X, a rolled tarp strapped to the cage.

  blender --factory-startup -b -P Tools/PropForge/forge_heavy_pump.py

Contract: origin at the bottom coupling flange centre (its bottom face, z = 0). Socket_Couple there (forward down,
up -Y), Socket_LiftEye at the eye's centre (forward up, up -Y), Socket_Gauge on the FLOW dial (forward -Y).
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402

NAME = "HeavyPump"
FX, FY = 0.66, 0.46          # cage corner post centres
TOPZ = 1.18                  # top beam centre
EYE = (0.0, 0.0, 1.32)
DIAL = (-0.47, -0.205, 0.71)
VIEWS = ((35, 22), (145, 22), (110, 35), (0, 8))


def build():
    F.clear_scene()
    b = F.Part("pump")
    T = 0.075
    # skid: two rails along X, four cross members along Y (the flange sits between the middle pair)
    for y in (-FY, FY):
        b.box((1.42, 0.1, 0.1), (0, y, 0.05), "SLA_SteelDark", bevel=0.015, seg=1)
    for x in (-FX, -0.27, 0.27, FX):
        b.box((0.09, 2 * FY, 0.08), (x, 0, 0.05), "SLA_SteelDark", bevel=0.012, seg=1)
    # bottom coupling flange + neck + bolts
    b.cyl((0, 0, 0.0), (0, 0, 0.05), 0.21, 0.21, "SLA_SteelDark", seg=24, bevel=0.01)
    b.cyl((0, 0, 0.05), (0, 0, 0.22), 0.13, 0.13, "SLA_Galv", seg=20)
    for k in range(8):
        a = k * math.pi / 4 + math.pi / 8
        b.cyl((math.cos(a) * 0.175, math.sin(a) * 0.175, 0.05), (math.cos(a) * 0.175, math.sin(a) * 0.175, 0.08), 0.022, 0.022,
              "SLA_Galv", seg=8)
    # volute (vertical axis) with a bolt ring, discharge to +X then up
    b.cyl((0, 0, 0.2), (0, 0, 0.44), 0.36, 0.36, "SLA_PaintRed", seg=32, bevel=0.03, bseg=2)
    b.cyl((0, 0, 0.44), (0, 0, 0.47), 0.3, 0.3, "SLA_SteelDark", seg=28, bevel=0.008)
    for k in range(10):
        a = k * math.pi / 5
        b.cyl((math.cos(a) * 0.33, math.sin(a) * 0.33, 0.44), (math.cos(a) * 0.33, math.sin(a) * 0.33, 0.47), 0.024, 0.024,
              "SLA_SteelDark", seg=8)
    b.tube([(0.2, 0.16, 0.32), (0.5, 0.16, 0.32), (0.5, 0.16, 0.86)], 0.085, "SLA_PaintRed", seg=14, fillet=0.14, steps=6)
    b.cyl((0.5, 0.16, 0.84), (0.5, 0.16, 0.9), 0.13, 0.13, "SLA_SteelDark", seg=18, bevel=0.012)
    # bearing stool + yellow coupling guard + motor with fins + cream fan cowl
    b.cyl((0, 0, 0.47), (0, 0, 0.56), 0.17, 0.17, "SLA_PaintRed", seg=20, bevel=0.012)
    b.cyl((0, 0, 0.55), (0, 0, 0.66), 0.2, 0.2, "SLA_HazardYellow", seg=20, bevel=0.012)
    for k in range(4):
        a = k * math.pi / 2 + math.pi / 4
        b.box((0.06, 0.02, 0.08), (math.cos(a) * 0.2, math.sin(a) * 0.2, 0.605), "SLA_SteelDark", seg=1, bevel=0.005,
              rot=(0, 0, a + math.pi / 2))
    b.cyl((0, 0, 0.66), (0, 0, 1.0), 0.24, 0.24, "SLA_PaintRed", seg=24, bevel=0.02)
    for k in range(12):
        a = k * math.pi / 6
        b.box((0.05, 0.03, 0.3), (math.cos(a) * 0.255, math.sin(a) * 0.255, 0.83), "SLA_PaintRed", bevel=0.008, seg=1,
              rot=(0, 0, a))
    b.box((0.16, 0.12, 0.14), (0.0, 0.29, 0.86), "SLA_PaintRed", bevel=0.02, seg=1)              # terminal box (+Y)
    b.cyl((0, 0, 1.0), (0, 0, 1.1), 0.25, 0.25, "SLA_PaintCream", seg=24, bevel=0.025)
    b.torus((0, 0, 1.1), 0.16, 0.022, "SLA_SteelDark", seg=20, tube_seg=6)
    b.cyl((0, 0, 1.095), (0, 0, 1.11), 0.09, 0.09, "SLA_SteelDark", seg=14)
    # cream control box with the FLOW dial (front, -X side)
    b.box((0.3, 0.27, 0.44), (DIAL[0], -0.06, 0.66), "SLA_PaintCream", bevel=0.03, seg=2)
    b.box((0.32, 0.29, 0.04), (DIAL[0], -0.06, 0.9), "SLA_PaintRed", bevel=0.012, seg=1)
    b.bar((DIAL[0], -0.06, 0.44), (DIAL[0], -0.06, 0.1), 0.08, 0.08, "SLA_SteelDark", bevel=0.012, seg=1)
    F.disc_dial(b, DIAL, 0.1, red_low=True, depth=0.02)
    b.box((0.05, 0.02, 0.03), (DIAL[0] + 0.08, -0.205, 0.53), "SLA_Emit", bevel=0.006, seg=1)
    b.hose([(DIAL[0] + 0.15, -0.0, 0.62), (-0.24, 0.05, 0.7), (-0.2, 0.12, 0.85)], 0.022, "SLA_Rubber", seg=8, n=3)
    # cage: corner posts, top and mid rails, lifting beam
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.box((T, T, TOPZ - 0.1), (sx * FX, sy * FY, (TOPZ + 0.1) / 2), "SLA_PaintRed", bevel=0.015, seg=1)
    for z in (0.42, TOPZ):
        for sy in (-1, 1):
            b.box((2 * FX, T, T), (0, sy * FY, z), "SLA_PaintRed", bevel=0.015, seg=1)
        for sx in (-1, 1):
            b.box((T, 2 * FY, T), (sx * FX, 0, z), "SLA_PaintRed", bevel=0.015, seg=1)
    b.box((2 * FX, 0.11, 0.11), (0, 0, TOPZ), "SLA_PaintRed", bevel=0.02, seg=1)
    # lifting eye: steel plate + orange ring
    b.box((0.16, 0.04, 0.1), (0, 0, TOPZ + 0.08), "SLA_SteelDark", bevel=0.012, seg=1)
    b.torus(EYE, 0.07, 0.026, "SLA_Interact", axis=(0, 1, 0), seg=18, tube_seg=8)
    # rolled tarp strapped to the top rail (+X end)
    b.cyl((0.46, -0.4, TOPZ + 0.1), (0.46, 0.4, TOPZ + 0.1), 0.085, 0.085, "SLA_Fabric", seg=12, bevel=0.03)
    for y in (-0.22, 0.22):
        b.torus((0.46, y, TOPZ + 0.1), 0.088, 0.012, "SLA_SteelDark", axis=(0, 1, 0), seg=12, tube_seg=4)
    root = b.to_object(NAME, (0, 0, 0))

    F.socket("Couple", (0, 0, 0), forward=(0, 0, -1), up=(0, -1, 0), parent=root)
    F.socket("LiftEye", EYE, forward=(0, 0, 1), up=(0, -1, 0), parent=root)
    F.socket("Gauge", (DIAL[0], DIAL[1] - 0.004, DIAL[2]), forward=(0, -1, 0), up=(0, 0, 1), parent=root)
    F.collider("Box", "Pump", (2 * FX + 0.1, 2 * FY + 0.1, TOPZ + 0.06), (0, 0, (TOPZ + 0.06) / 2), parent=root)
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main(NAME, build, views=VIEWS)
