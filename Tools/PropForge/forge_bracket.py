"""Bracket: the high intake bracket bolted to the float's deck edge. A galvanised arm hangs 1.1 m below the deck and
holds an open hoop 0.25 m out in front; an orange latch gate closes the hoop's front gap.

  blender --factory-startup -b -P Tools/PropForge/forge_bracket.py

Contract: origin at the top mounting plate (deck level); Socket_Seat at the hoop centre (0, -0.25, -1.05),
forward -Y (Unity +Z), up Z. The intake head (strainer radius <= 0.17) drops into the 0.19 m hoop.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402

NAME = "Bracket"
SEAT = (0.0, -0.25, -1.05)
RIN = 0.19
RT = 0.036                     # hoop bar radius
RC = RIN + RT                  # hoop centreline radius
GAP = 60                       # degrees of opening at the front (-Y)
VIEWS = ((35, 18), (145, 22), (110, 30), (0, 8))


def hoop_pt(deg, dz=0.0):
    a = math.radians(deg)
    return (SEAT[0] + RC * math.cos(a), SEAT[1] + RC * math.sin(a), SEAT[2] + dz)


def build():
    F.clear_scene()
    b = F.Part("bracket")
    # top mounting plate on the deck (bottom face at the origin) + bolts
    b.box((0.34, 0.28, 0.035), (0, 0.09, 0.0175), "SLA_SteelDark", bevel=0.012)
    for x in (-0.12, 0.12):
        for y in (0.02, 0.17):
            b.cyl((x, y, 0.035), (x, y, 0.06), 0.024, 0.024, "SLA_Galv", seg=8)
    # arm: rounded over the deck edge, then straight down
    b.box((0.11, 0.09, 0.09), (0, -0.02, -0.0), "SLA_Galv", bevel=0.025)
    b.bar((0, -0.02, 0.0), (0, -0.02, -1.1), 0.1, 0.08, "SLA_Galv", bevel=0.02)
    b.box((0.12, 0.1, 0.03), (0, -0.02, -1.1), "SLA_SteelDark", bevel=0.01, seg=1)        # end cap
    b.box((0.14, 0.05, 0.18), (0, 0.035, -0.12), "SLA_Rubber", bevel=0.015, seg=1)       # chafe pad against the float
    # the hoop: an open ring, gap at the front
    start, end = -90 + GAP / 2, 270 - GAP / 2
    pts = [hoop_pt(start + (end - start) * k / 20) for k in range(21)]
    b.tube(pts, RT, "SLA_Galv", seg=8)
    b.bar((0, -0.02, -1.0), hoop_pt(90, 0.0), 0.08, 0.07, "SLA_Galv", bevel=0.015)        # weld block to the arm
    for sgn in (-1, 1):                                                                 # knee braces
        b.bar((sgn * 0.03, -0.05, -0.72), hoop_pt(90 - sgn * 50, 0.01), 0.05, 0.045, "SLA_Galv", bevel=0.012, seg=1)
    # latch gate across the gap: hinge knuckle on the left, catch on the right, orange gate + handle
    hinge, catch = hoop_pt(end), hoop_pt(start)
    b.cyl((hinge[0], hinge[1], hinge[2] - 0.05), (hinge[0], hinge[1], hinge[2] + 0.05), 0.038, 0.038, "SLA_SteelDark",
          seg=10, bevel=0.008)
    b.box((0.06, 0.07, 0.08), catch, "SLA_SteelDark", bevel=0.012, seg=1)
    b.bar(hinge, (catch[0] - 0.02, catch[1], catch[2]), 0.05, 0.045, "SLA_Interact", bevel=0.012, up=(0, 0, 1))
    b.bar((catch[0] - 0.03, catch[1] - 0.01, catch[2]), (catch[0] - 0.03, catch[1] - 0.1, catch[2] + 0.09), 0.04, 0.035,
          "SLA_Interact", bevel=0.01, seg=1)
    b.sphere((catch[0] - 0.03, catch[1] - 0.105, catch[2] + 0.1), 0.032, "SLA_Interact", u=10, v=6)
    root = b.to_object(NAME, (0, 0, 0))

    F.socket("Seat", SEAT, forward=(0, -1, 0), up=(0, 0, 1), parent=root)
    F.collider("Box", "Arm", (0.12, 0.1, 1.14), (0, -0.02, -0.55), parent=root)
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main(NAME, build, lift=1.2, views=VIEWS)
