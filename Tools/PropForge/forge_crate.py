"""Crate: a delivery crate. Plank timber faces on a dark timber frame, steel corner brackets, orange rope handles on
the front (-Y) and back (+Y) faces. Blank panels: no text.

  blender --factory-startup -b -P Tools/PropForge/forge_crate.py

Contract: origin at the floor centre; Socket_Grip at the front rope handle (0, -0.45, 0.6), forward +Y (into the
crate, the carrier's hands), up Z.
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402

NAME = "Crate"
W, H = 0.9, 0.7
VIEWS = ((35, 25), (145, 25), (110, 35), (0, 8))


def build():
    F.clear_scene()
    b = F.Part("crate")
    h = W / 2
    b.box((W - 0.06, W - 0.06, H - 0.04), (0, 0, H / 2), "SLA_TimberDark")                          # core
    # side planks: 4 per face, 2 cm gaps
    ph = (H - 0.1 - 3 * 0.02) / 4
    for k in range(4):
        z = 0.05 + ph / 2 + k * (ph + 0.02)
        for sy in (-1, 1):
            b.box((W - 0.1, 0.03, ph), (0, sy * (h - 0.015), z), "SLA_Timber")
        for sx in (-1, 1):
            b.box((0.03, W - 0.1, ph), (sx * (h - 0.015), 0, z), "SLA_Timber")
    # lid planks along X
    pw = (W - 0.04 - 4 * 0.02) / 5
    for k in range(5):
        y = -h + 0.02 + pw / 2 + k * (pw + 0.02)
        b.box((W - 0.04, pw, 0.03), (0, y, H - 0.015), "SLA_Timber", bevel=0.008, seg=1)
    # frame: vertical corner battens, top and bottom rims
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.box((0.08, 0.08, H), (sx * (h - 0.035), sy * (h - 0.035), H / 2), "SLA_TimberDark", bevel=0.012, seg=1)
    for z in (0.03, H - 0.045):
        for sy in (-1, 1):
            b.box((W - 0.08, 0.05, 0.06), (0, sy * (h - 0.02), z), "SLA_TimberDark", bevel=0.01, seg=1)
        for sx in (-1, 1):
            b.box((0.05, W - 0.08, 0.06), (sx * (h - 0.02), 0, z), "SLA_TimberDark", bevel=0.01, seg=1)
    # steel corner brackets
    for sx in (-1, 1):
        for sy in (-1, 1):
            for z in (0.06, H - 0.06):
                b.box((0.13, 0.13, 0.13), (sx * (h - 0.055), sy * (h - 0.055), z), "SLA_SteelDark", bevel=0.02, seg=1)
    # rope handles: front (-Y) and back (+Y), each through two steel cleats
    for sy in (-1, 1):
        y = sy * (h + 0.005)
        for x in (-0.16, 0.16):
            b.box((0.07, 0.04, 0.07), (x, y, 0.6), "SLA_SteelDark", bevel=0.012, seg=1)
        b.hose([(-0.16, y, 0.6), (-0.11, y + sy * 0.05, 0.58), (0, y + sy * 0.065, 0.565), (0.11, y + sy * 0.05, 0.58),
                (0.16, y, 0.6)], 0.024, "SLA_Interact", seg=6, n=3)
    root = b.to_object(NAME, (0, 0, 0))

    F.socket("Grip", (0, -0.45, 0.6), forward=(0, 1, 0), up=(0, 0, 1), parent=root)
    F.collider("Box", "Crate", (W, W, H), (0, 0, H / 2), parent=root)
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main(NAME, build, views=VIEWS)
