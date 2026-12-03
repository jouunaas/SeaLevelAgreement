"""StarterPump: the float's little engine pump with a hand primer, a suction camlock and a FLOW dial.

  blender --factory-startup -b -P Tools/PropForge/forge_starter_pump.py

Contract: Socket_Primer (on the root, at the lever grip's rest position), Socket_HoseIn (+X camlock face),
Socket_Gauge (FLOW dial centre, no needle: the game draws it). Child "PrimerLever" pivots at its hinge about local X.
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402

NAME = "StarterPump"
HINGE = (0.30, -0.06, 0.66)
VIEWS = ((35, 22), (145, 22), (110, 35), (0, 8))


def build():
    F.clear_scene()
    b = F.Part("body")
    # skid
    for y in (-0.24, 0.24):
        b.box((0.95, 0.07, 0.07), (0, y, 0.035), "SLA_SteelDark", bevel=0.015)
    for x in (-0.4, 0.4):
        b.box((0.07, 0.55, 0.05), (x, 0, 0.06), "SLA_SteelDark", bevel=0.012)
    b.box((0.86, 0.46, 0.03), (0, 0, 0.08), "SLA_SteelDark", bevel=0.008)
    # engine (-X)
    b.box((0.42, 0.42, 0.34), (-0.2, 0.02, 0.27), "SLA_PaintCream", bevel=0.035, seg=3)
    b.box((0.36, 0.36, 0.13), (-0.2, 0.02, 0.5), "SLA_PaintTeal", bevel=0.03, seg=3)
    for k in range(4):                                                         # cooling fins on the -X face
        b.box((0.03, 0.40, 0.025), (-0.425, 0.02, 0.17 + k * 0.06), "SLA_SteelDark", bevel=0.006)
    b.box((0.32, 0.27, 0.12), (-0.2, 0.05, 0.63), "SLA_PaintRed", bevel=0.04, seg=3)                  # fuel tank
    b.cyl((-0.12, 0.05, 0.69), (-0.12, 0.05, 0.72), 0.03, 0.03, "SLA_SteelDark", seg=12, bevel=0.006)  # filler cap
    b.cyl((-0.2, -0.2, 0.42), (-0.2, -0.27, 0.42), 0.07, 0.07, "SLA_PaintTeal", seg=16, bevel=0.012)    # air filter
    b.tube([(-0.42, 0.14, 0.45), (-0.49, 0.14, 0.5), (-0.49, 0.14, 0.76)], 0.026, "SLA_Rust", seg=10, fillet=0.05)  # exhaust
    b.cyl((-0.49, 0.14, 0.74), (-0.49, 0.14, 0.79), 0.034, 0.034, "SLA_SteelDark", seg=10)
    b.box((0.05, 0.03, 0.05), (-0.2, -0.205, 0.3), "SLA_SteelDark", bevel=0.01)                     # starter T-handle
    b.box((0.12, 0.03, 0.025), (-0.2, -0.225, 0.3), "SLA_SteelDark", bevel=0.008)
    # coupling + pump volute (+X)
    b.cyl((0.0, 0.02, 0.3), (0.08, 0.02, 0.3), 0.08, 0.08, "SLA_SteelDark", seg=16, bevel=0.01, up=(0, 0, 1))
    b.cyl((0.22, -0.09, 0.32), (0.22, 0.13, 0.32), 0.21, 0.21, "SLA_Galv", seg=28, bevel=0.03, up=(0, 0, 1))
    b.cyl((0.22, -0.11, 0.32), (0.22, -0.09, 0.32), 0.12, 0.12, "SLA_SteelDark", seg=20, bevel=0.006)   # eye boss
    import math
    for a in range(6):
        t = a * math.pi / 3
        b.cyl((0.22 + math.cos(t) * 0.17, -0.1, 0.32 + math.sin(t) * 0.17), (0.22 + math.cos(t) * 0.17, -0.115, 0.32 + math.sin(t) * 0.17),
              0.018, 0.018, "SLA_SteelDark", seg=8)                                                          # bolts
    # suction inlet on +X: pipe + camlock face
    b.cyl((0.40, 0.02, 0.27), (0.47, 0.02, 0.27), 0.06, 0.06, "SLA_Galv", seg=16, bevel=0.008)
    b.cyl((0.47, 0.02, 0.27), (0.53, 0.02, 0.27), 0.075, 0.075, "SLA_SteelDark", seg=18, bevel=0.01)
    b.torus((0.505, 0.02, 0.27), 0.078, 0.01, "SLA_Galv", axis=(1, 0, 0), seg=18, tube_seg=6)
    # outlet to the manifold, back (+Y)
    b.tube([(0.22, 0.02, 0.5), (0.22, 0.02, 0.6), (0.22, 0.34, 0.6)], 0.048, "SLA_Galv", seg=14, fillet=0.08, steps=5)
    b.cyl((0.22, 0.32, 0.6), (0.22, 0.36, 0.6), 0.075, 0.075, "SLA_SteelDark", seg=16, bevel=0.008)
    # the primer: a diaphragm housing on the volute, lever hinge above it
    b.cyl((0.30, -0.06, 0.5), (0.30, -0.06, 0.62), 0.07, 0.07, "SLA_PaintTeal", seg=16, bevel=0.015)
    b.box((0.07, 0.05, 0.07), (0.30, -0.06, 0.645), "SLA_SteelDark", bevel=0.01)
    # FLOW dial on a stand pipe at the front
    b.bar((0.04, -0.2, 0.08), (0.04, -0.2, 0.46), 0.03, 0.03, "SLA_SteelDark", bevel=0.006)
    F.disc_dial(b, (0.04, -0.24, 0.52), 0.085, red_low=True)
    b.box((0.06, 0.06, 0.05), (0.04, -0.21, 0.46), "SLA_SteelDark", bevel=0.01)
    root = b.to_object(NAME, (0, 0, 0))

    # the primer lever (child): arm out to the front, orange grip across its end
    l = F.Part("lever")
    l.cyl((0.27, -0.06, 0.66), (0.33, -0.06, 0.66), 0.025, 0.025, "SLA_SteelDark", seg=12)
    l.bar((0.30, -0.06, 0.66), (0.30, -0.40, 0.74), 0.035, 0.025, "SLA_SteelDark", bevel=0.008, up=(1, 0, 0))
    l.cyl((0.22, -0.41, 0.745), (0.38, -0.41, 0.745), 0.028, 0.028, "SLA_Interact", seg=14, bevel=0.01)
    l.to_object("PrimerLever", HINGE, parent=root)

    F.socket("Primer", (0.30, -0.41, 0.745), forward=(0, -1, 0), up=(0, 0, 1), parent=root)
    F.socket("HoseIn", (0.53, 0.02, 0.27), forward=(1, 0, 0), up=(0, 0, 1), parent=root)
    F.socket("Gauge", (0.04, -0.244, 0.52), forward=(0, -1, 0), up=(0, 0, 1), parent=root)
    F.collider("Box", "Pump", (1.0, 0.62, 0.72), (0.02, 0.02, 0.36), parent=root)
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main(NAME, build, views=VIEWS)
