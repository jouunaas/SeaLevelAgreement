"""Crane: the workboat's slewing jib crane. Root = the fixed slew-bearing base ring. Child "Slew" (pivot at the origin,
turns about Z): turntable, yellow 3 m post, winch on its back, counterweight, control stand with three orange levers.
Child of Slew "Jib" (pivot at the hinge (0, 0, 3.0), luffs about X): a tapered yellow box jib lying horizontal along -Y,
11.5 m to the tip sheave.

  blender --factory-startup -b -P Tools/PropForge/forge_crane.py

Contract: Socket_JibTip under Jib at (0, -11.5, 3.0), forward down, up -Y. The hoist cable runs over the hinge pin, so
it stays attached at any luff angle; the game draws the cable from Socket_JibTip to the hook.
"""
import math
import os
import sys

import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402
from mathutils import Vector  # noqa: E402

NAME = "Crane"
HINGE = (0.0, 0.0, 3.0)
TIP_Y = -11.5
ROOT_Y = 0.05
W0, H0, W1, H1 = 0.34, 0.6, 0.24, 0.32
VIEWS = ((35, 20), (145, 22), (110, 35), (0, 8))


def taper_beam(p, y_root, y_tip, z, w0, h0, w1, h1, m, bevel=0.0, seg=1):
    """A box beam along -Y from y_root (w0 x h0) to y_tip (w1 x h1), centred on z."""
    before = p._snap()
    r = bmesh.ops.create_cube(p.bm, size=1.0)
    for v in r["verts"]:
        tip = v.co.y < 0
        w, h = (w1, h1) if tip else (w0, h0)
        v.co = Vector((v.co.x * w, y_tip if tip else y_root, z + v.co.z * h))
    if bevel > 0:
        edges = list({e for v in r["verts"] for e in v.link_edges})
        bmesh.ops.bevel(p.bm, geom=edges, offset=bevel, segments=seg, affect="EDGES", clamp_overlap=True)
    p._tag(before, m)


def lerp(a, b, t):
    return a + (b - a) * t


def build():
    F.clear_scene()
    # ---- root: fixed slew-bearing base
    r = F.Part("base")
    r.cyl((0, 0, 0), (0, 0, 0.12), 0.5, 0.5, "SLA_SteelDark", seg=28, bevel=0.015)
    for k in range(12):
        a = k * math.pi / 6 + math.pi / 12
        r.cyl((math.cos(a) * 0.44, math.sin(a) * 0.44, 0.12), (math.cos(a) * 0.44, math.sin(a) * 0.44, 0.15), 0.026, 0.026,
              "SLA_Galv", seg=8)
    root = r.to_object(NAME, (0, 0, 0))

    # ---- Slew: turntable, post, winch, counterweight, control stand
    s = F.Part("slew")
    s.cyl((0, 0, 0.12), (0, 0, 0.32), 0.46, 0.46, "SLA_HazardYellow", seg=28, bevel=0.03)
    s.cyl((0, 0, 0.32), (0, 0, 0.42), 0.24, 0.24, "SLA_SteelDark", seg=16, bevel=0.012)
    s.cyl((0, 0, 0.42), (0, 0, 2.6), 0.27, 0.2, "SLA_HazardYellow", seg=18)          # post (top below the jib root)
    s.cyl((0, 0, 2.55), (0, 0, 2.63), 0.235, 0.235, "SLA_SteelDark", seg=18, bevel=0.012)
    for sx in (-1, 1):                                                                     # hinge cheeks + pin
        s.box((0.05, 0.46, 0.7), (sx * 0.205, 0.0, 2.93), "SLA_HazardYellow", bevel=0.015, seg=1)
    s.cyl((-0.27, 0, 3.0), (0.27, 0, 3.0), 0.07, 0.07, "SLA_SteelDark", seg=14, bevel=0.01, up=(0, 0, 1))
    # winch on the post's back (+Y): side plates, drum with cable wraps, motor, hood; cable up to the hinge pin
    wy, wz = 0.36, 2.2
    for sx in (-1, 1):
        s.box((0.04, 0.34, 0.34), (sx * 0.2, wy, wz), "SLA_HazardYellow", bevel=0.012, seg=1)
    s.cyl((-0.18, wy, wz), (0.18, wy, wz), 0.12, 0.12, "SLA_SteelDark", seg=16, up=(0, 0, 1))
    for x in (-0.12, -0.04, 0.04, 0.12):
        s.torus((x, wy, wz), 0.125, 0.022, "SLA_Galv", axis=(1, 0, 0), seg=14, tube_seg=5)
    s.cyl((0.22, wy, wz), (0.36, wy, wz), 0.09, 0.09, "SLA_SteelDark", seg=14, bevel=0.015, up=(0, 0, 1))
    s.box((0.46, 0.38, 0.05), (0, wy + 0.02, wz + 0.2), "SLA_HazardYellow", bevel=0.015, seg=1)
    s.bar((0, 0.2, 1.98), (0, 0.24, 2.2), 0.12, 0.08, "SLA_SteelDark", bevel=0.015, seg=1)   # winch bracket to the post
    s.bar((0, wy - 0.04, wz + 0.12), (0, 0.04, 2.94), 0.03, 0.03, "SLA_SteelDark")            # cable to the hinge
    # counterweight on the turntable's back
    s.box((0.72, 0.34, 0.42), (0, 0.5, 0.53), "SLA_SteelDark", bevel=0.03, seg=2)
    s.box((0.74, 0.06, 0.12), (0, 0.68, 0.53), "SLA_HazardYellow", bevel=0.012, seg=1)
    # control stand on +X with three orange levers (slew, luff, hoist)
    s.bar((0.2, 0, 0.42), (0.42, 0, 0.95), 0.08, 0.08, "SLA_SteelDark", bevel=0.012, seg=1, up=(0, 1, 0))
    s.box((0.2, 0.36, 0.22), (0.44, 0, 1.06), "SLA_HazardYellow", bevel=0.03, seg=2)
    s.box((0.16, 0.32, 0.03), (0.45, 0, 1.18), "SLA_SteelDark", bevel=0.008, seg=1)
    for y in (-0.1, 0.0, 0.1):
        s.bar((0.45, y, 1.18), (0.5, y, 1.36), 0.03, 0.03, "SLA_Interact", bevel=0.008, seg=1)
        s.sphere((0.505, y, 1.38), 0.035, "SLA_Interact", u=10, v=6)
    slew = s.to_object("Slew", (0, 0, 0), parent=root)

    # ---- Jib: tapered box beam, lightening holes, hoist cable on top, tip sheave between cheek plates
    j = F.Part("jib")
    hz = HINGE[2]
    taper_beam(j, ROOT_Y, TIP_Y + 0.2, hz, W0, H0, W1, H1, "SLA_HazardYellow", bevel=0.03, seg=2)
    j.cyl((-0.17, 0, hz), (0.17, 0, hz), 0.24, 0.24, "SLA_HazardYellow", seg=18, bevel=0.02, up=(0, 0, 1))   # root boss
    for k in range(8):
        t = (k + 1) / 9.5
        y = lerp(-0.6, TIP_Y + 0.6, t)
        f = (y - ROOT_Y) / (TIP_Y + 0.2 - ROOT_Y)
        w, h = lerp(W0, W1, f), lerp(H0, H1, f)
        for sx in (-1, 1):
            j.cyl((sx * (w / 2 - 0.01), y, hz), (sx * (w / 2 + 0.008), y, hz), h * 0.28, h * 0.28, "SLA_SteelDark", seg=12)
    j.bar((0, -0.05, hz + H0 / 2 + 0.03), (0, TIP_Y + 0.12, hz + H1 / 2 + 0.03), 0.03, 0.03, "SLA_SteelDark")
    for sx in (-1, 1):
        j.box((0.04, 0.5, 0.44), (sx * 0.12, TIP_Y + 0.02, hz), "SLA_HazardYellow", bevel=0.015, seg=1)
    j.cyl((-0.08, TIP_Y, hz), (0.08, TIP_Y, hz), 0.19, 0.19, "SLA_SteelDark", seg=20, bevel=0.012, up=(0, 0, 1))
    j.cyl((-0.16, TIP_Y, hz), (0.16, TIP_Y, hz), 0.05, 0.05, "SLA_Galv", seg=10, up=(0, 0, 1))
    jib = j.to_object("Jib", HINGE, parent=slew)

    F.socket("JibTip", (0.0, TIP_Y, hz), forward=(0, 0, -1), up=(0, -1, 0), parent=jib, parent_origin=HINGE)
    F.collider("Capsule", "Post", (0.56, 0.56, 3.3), (0, 0, 1.65), parent=root)
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main(NAME, build, views=VIEWS)
