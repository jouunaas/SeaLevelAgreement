"""Rack: one absurdly small AI server cabinet. Two front fans, a TEMP dial, a status lamp, LED strips.

  blender --factory-startup -b -P Tools/PropForge/forge_rack.py

Contract: Socket_Gauge (TEMP dial centre, no needle), Socket_Light (lamp centre); children "Fan_1", "Fan_2" (pivot at
the fan centre, blades in the XZ plane, spin about local Y = Unity local Z), "Lamp" (material SLA_Lamp: the game tints
its emission per state).
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402

NAME = "Rack"
FANS = [(0, -0.419, 0.43), (0, -0.419, 0.78)]
LAMP = (0.15, -0.415, 1.08)
VIEWS = ((35, 22), (145, 22), (110, 30), (0, 8))


def build():
    F.clear_scene()
    b = F.Part("body")
    b.box((0.64, 0.82, 0.08), (0, 0, 0.04), "SLA_SteelDark", bevel=0.015)                       # plinth
    b.box((0.6, 0.78, 1.18), (0, 0, 0.67), "SLA_SteelDark", bevel=0.03, seg=3)                  # cabinet
    b.box((0.54, 0.03, 1.1), (0, -0.395, 0.67), "SLA_PaintCream", bevel=0.015)                  # front door
    b.box((0.03, 0.03, 0.22), (0.24, -0.42, 0.62), "SLA_Galv", bevel=0.01)                      # door handle
    for (x, y, z) in FANS:                                                                      # fan wells + grilles
        b.cyl((x, -0.4135, z), (x, -0.4095, z), 0.175, 0.175, "SLA_SteelDark", seg=28)   # dark well on the door face
        b.torus((x, -0.425, z), 0.172, 0.016, "SLA_SteelDark", axis=(0, 1, 0), seg=28, tube_seg=6)
        for dz in (-0.09, 0.0, 0.09):
            hw = math.sqrt(max(0.0, 0.172 ** 2 - dz ** 2))
            b.bar((x - hw, -0.43, z + dz), (x + hw, -0.43, z + dz), 0.012, 0.01, "SLA_SteelDark", up=(0, -1, 0))
        b.bar((x, -0.43, z - 0.17), (x, -0.43, z + 0.17), 0.012, 0.01, "SLA_SteelDark", up=(0, -1, 0))
    F.disc_dial(b, (-0.14, -0.425, 1.07), 0.085, red_low=False)                                 # TEMP dial
    b.cyl((LAMP[0], -0.40, LAMP[2]), (LAMP[0], -0.42, LAMP[2]), 0.065, 0.065, "SLA_SteelDark", seg=20, bevel=0.006)  # lamp bezel
    for k in range(3):                                                                          # LED strips
        b.box((0.22, 0.012, 0.016), (-0.1, -0.414, 0.17 + k * 0.035), "SLA_Emit", bevel=0.003)
    for side in (-1, 1):                                                                        # side vents
        for k in range(5):
            b.box((0.012, 0.5, 0.025), (side * 0.302, 0, 0.35 + k * 0.12), "SLA_Galv", bevel=0.004)
    b.box((0.4, 0.5, 0.06), (0, 0.05, 1.29), "SLA_PaintTeal", bevel=0.02)                       # top cable tray
    b.cyl((0.12, 0.3, 1.3), (0.12, 0.42, 1.3), 0.03, 0.03, "SLA_Rubber", seg=10)                # cable out the back
    root = b.to_object(NAME, (0, 0, 0))

    for i, c in enumerate(FANS):
        f = F.Part("fan")
        x, y, z = c
        f.cyl((x, y + 0.012, z), (x, y - 0.012, z), 0.04, 0.04, "SLA_Galv", seg=14, bevel=0.006)
        for k in range(5):
            a = k * 2 * math.pi / 5
            f.box((0.055, 0.008, 0.13), (x + math.sin(a) * 0.095, y, z + math.cos(a) * 0.095), "SLA_Galv", bevel=0.003,
                  rot=(0.25, a, 0))
        f.to_object(f"Fan_{i + 1}", c, parent=root)

    lp = F.Part("lamp")
    lp.sphere((LAMP[0], -0.42, LAMP[2]), (0.05, 0.03, 0.05), "SLA_Lamp", u=16, v=8)
    lp.to_object("Lamp", (LAMP[0], -0.42, LAMP[2]), parent=root)

    F.socket("Gauge", (-0.14, -0.429, 1.07), forward=(0, -1, 0), up=(0, 0, 1), parent=root)
    F.socket("Light", (LAMP[0], -0.45, LAMP[2]), forward=(0, -1, 0), up=(0, 0, 1), parent=root)
    F.collider("Box", "Rack", (0.64, 0.84, 1.32), (0, 0, 0.66), parent=root)
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main(NAME, build, views=VIEWS)
