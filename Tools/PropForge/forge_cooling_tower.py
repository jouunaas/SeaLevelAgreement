"""CoolingTower: a squat packaged cooling tower for the racks. Ribbed cream shell with teal bands, louvred air-inlet
skirt on four legs, a venturi fan stack on top, flanged pipe stubs and a small access ladder.

  blender --factory-startup -b -P Tools/PropForge/forge_cooling_tower.py

Contract: Socket_Fan (fan hub, forward up), Socket_Steam (top centre of the fan stack, forward up); child "Fan_Top"
(pivot on the vertical axis at the hub, blades in the XY plane, spins about local Z = Unity local Y).
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402
from mathutils import Vector  # noqa: E402

NAME = "CoolingTower"
R = 0.75                 # shell radius
HUB = (0, 0, 2.0)        # fan pivot
TOP = 2.15               # fan-stack lip
VIEWS = ((35, 22), (145, 22), (110, 40), (0, 8))


def ribbed(p, z0, z1, r, depth, ribs, m):
    """A vertically ribbed (trapezoid-corrugated) open cylinder, wound outward. No caps: bands and the deck close it."""
    before = p._snap()
    rings = []
    for z in (z0, z1):
        ring = []
        for i in range(ribs):
            for frac, rr in ((0.0, r), (0.38, r), (0.5, r - depth), (0.88, r - depth)):
                a = 2 * math.pi * (i + frac) / ribs
                ring.append(p.bm.verts.new(Vector((rr * math.cos(a), rr * math.sin(a), z))))
        rings.append(ring)
    a, b = rings
    n = len(a)
    for k in range(n):
        k2 = (k + 1) % n
        p.bm.faces.new([a[k], a[k2], b[k2], b[k]])
    p._tag(before, m)


def build():
    F.clear_scene()
    b = F.Part("tower")
    # legs + feet + braces
    corners = [(math.cos(a) * 0.5, math.sin(a) * 0.5) for a in (math.pi / 4, 3 * math.pi / 4, 5 * math.pi / 4, 7 * math.pi / 4)]
    for (x, y) in corners:
        b.box((0.2, 0.2, 0.03), (x, y, 0.015), "SLA_SteelDark", bevel=0.01, seg=1)
        b.box((0.1, 0.1, 0.34), (x, y, 0.19), "SLA_SteelDark", bevel=0.02, seg=1)
    for i in range(4):
        (x0, y0), (x1, y1) = corners[i], corners[(i + 1) % 4]
        b.bar((x0, y0, 0.14), (x1, y1, 0.14), 0.04, 0.04, "SLA_Galv", bevel=0.01, seg=1)
    # cold-water basin
    b.cyl((0, 0, 0.30), (0, 0, 0.58), R, R, "SLA_PaintTeal", seg=32, bevel=0.03, bseg=1)
    # louvred air inlet: dark core + three slanted louvre rings
    b.cyl((0, 0, 0.56), (0, 0, 0.92), R - 0.05, R - 0.05, "SLA_SteelDark", seg=32)
    for z in (0.66, 0.76, 0.86):
        b.cyl((0, 0, z - 0.035), (0, 0, z), R + 0.02, R - 0.04, "SLA_Galv", seg=32)
    # ribbed shell with teal bands
    ribbed(b, 0.9, 1.84, R - 0.01, 0.035, 22, "SLA_PaintCream")
    for (z0, z1) in ((0.88, 0.98), (1.33, 1.41), (1.76, 1.86)):
        b.cyl((0, 0, z0), (0, 0, z1), R + 0.015, R + 0.015, "SLA_PaintTeal", seg=32, bevel=0.012, bseg=1)
    # deck dome + venturi fan stack (open top, wall has thickness)
    b.lathe([(0, 1.84), (R + 0.005, 1.84), (R - 0.03, 1.89), (0.6, 1.93), (0, 1.93)], "SLA_PaintCream", seg=36)
    b.lathe([(0.6, 1.9), (0.555, 1.99), (0.57, 2.08), (0.64, TOP - 0.02), (0.64, TOP),
             (0.6, TOP), (0.53, 2.08), (0.515, 1.99), (0.56, 1.9)], "SLA_Galv", seg=36, close_axis=False)
    b.cyl((0, 0, 1.92), (0, 0, 1.95), 0.56, 0.56, "SLA_SteelDark", seg=28)                       # dark floor under the fan
    b.cyl((0, 0, 1.94), (0, 0, 1.985), 0.1, 0.1, "SLA_SteelDark", seg=16, bevel=0.01)              # motor under the hub
    for a in (0, math.pi / 2):                                                                   # motor spider
        d = Vector((math.cos(a), math.sin(a), 0))
        b.bar(tuple(-d * 0.53 + Vector((0, 0, 1.955))), tuple(d * 0.53 + Vector((0, 0, 1.955))), 0.04, 0.025,
              "SLA_SteelDark", bevel=0.008, seg=1)
    # pipe stubs on +X: hot water in near the top, cold water out of the basin
    for (z, rr) in ((1.58, 0.07), (0.44, 0.085)):
        b.cyl((R - 0.05, 0, z), (R + 0.2, 0, z), rr, rr, "SLA_Galv", seg=16, bevel=0.01, up=(0, 0, 1))
        b.cyl((R + 0.16, 0, z), (R + 0.22, 0, z), rr + 0.04, rr + 0.04, "SLA_SteelDark", seg=16, bevel=0.012, up=(0, 0, 1))
        b.cyl((R - 0.02, 0, z), (R + 0.03, 0, z), rr + 0.035, rr + 0.035, "SLA_SteelDark", seg=16, bevel=0.01, up=(0, 0, 1))
    # small access ladder on -X: rails goose-neck over onto the deck
    lx = -(R + 0.13)
    for y in (-0.19, 0.19):
        b.tube([(lx, y, 0.0), (lx, y, 2.02), (-(R - 0.12), y, 2.02), (-(R - 0.12), y, 1.9)], 0.022, "SLA_Galv",
               seg=8, fillet=0.08, steps=4)
        for z in (0.5, 1.2, 1.75):                                                               # standoffs
            b.bar((lx, y, z), (-(R - 0.02), y, z), 0.035, 0.035, "SLA_SteelDark")
    for k in range(7):
        z = 0.3 + k * 0.26
        b.cyl((lx, -0.19, z), (lx, 0.19, z), 0.018, 0.018, "SLA_Galv", seg=8, up=(0, 0, 1))
    root = b.to_object(NAME, (0, 0, 0))

    f = F.Part("fan")
    f.cyl((0, 0, HUB[2] - 0.03), (0, 0, HUB[2] + 0.04), 0.085, 0.07, "SLA_Galv", seg=16, bevel=0.012)
    for k in range(6):
        a = k * math.pi / 3
        d = Vector((math.cos(a), math.sin(a), 0))
        c = d * 0.29 + Vector(HUB)
        f.box((0.38, 0.13, 0.02), tuple(c), "SLA_SteelDark", bevel=0.006, seg=1, rot=(0.3, 0, a))
    f.to_object("Fan_Top", HUB, parent=root)

    F.socket("Fan", (0, 0, HUB[2] + 0.04), forward=(0, 0, 1), up=(0, -1, 0), parent=root)
    F.socket("Steam", (0, 0, TOP), forward=(0, 0, 1), up=(0, -1, 0), parent=root)
    F.collider("Capsule", "Tower", (1.56, 1.56, 2.16), (0, 0, 1.08), parent=root)
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main(NAME, build, views=VIEWS)
