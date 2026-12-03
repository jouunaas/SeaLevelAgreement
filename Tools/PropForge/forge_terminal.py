"""Terminal: the float's contract console. A chunky cream CRT on a teal post, visor over the screen, keyboard shelf
with one big orange ACCEPT key.

  blender --factory-startup -b -P Tools/PropForge/forge_terminal.py

Contract: Socket_Screen (glass centre, forward -Y = Unity +Z, up Z); child "Screen" (SLA_ScreenDark, slightly bulged
glass, 0.42 x 0.32): the game puts its render texture / UI on it.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402
from mathutils import Vector  # noqa: E402

NAME = "Terminal"
SC = (0.0, -0.215, 1.35)     # screen centre (glass apex)
SW, SH = 0.42, 0.32
HY, HD = 0.05, 0.5           # housing centre y, depth (front face at HY - HD/2 = -0.20)
SHELF_A = 0.22               # keyboard shelf tilt (front edge down)
VIEWS = ((35, 22), (145, 22), (110, 30), (0, 8))


def curved_screen(p, c, w, h, bulge, m, nx=8, nz=6):
    """A gently bulged glass facing -Y (wound so its normals face -Y)."""
    before = p._snap()
    vs = []
    for j in range(nz + 1):
        row = []
        for i in range(nx + 1):
            u, v = i / nx * 2 - 1, j / nz * 2 - 1
            y = c[1] + bulge * (u * u * 0.6 + v * v * 0.4)            # apex at the centre, edges pulled back (+Y)
            row.append(p.bm.verts.new(Vector((c[0] + u * w / 2, y, c[2] + v * h / 2))))
        vs.append(row)
    for j in range(nz):
        for i in range(nx):
            p.bm.faces.new([vs[j][i], vs[j][i + 1], vs[j + 1][i + 1], vs[j + 1][i]])
    p._tag(before, m)


def build():
    F.clear_scene()
    b = F.Part("console")
    # base plate + post
    b.box((0.5, 0.46, 0.06), (0, 0.06, 0.03), "SLA_SteelDark", bevel=0.02)
    b.box((0.17, 0.17, 1.1), (0, 0.06, 0.6), "SLA_PaintTeal", bevel=0.025, seg=2)
    b.box((0.24, 0.24, 0.05), (0, 0.06, 0.08), "SLA_PaintTeal", bevel=0.015)                     # post foot collar
    # CRT housing: main box, stepped tube back, teal top cap, side vents
    zc = SC[2]
    b.box((0.58, HD, 0.48), (0, HY, zc), "SLA_PaintCream", bevel=0.045, seg=3)
    b.box((0.44, 0.16, 0.36), (0, HY + HD / 2 + 0.06, zc - 0.01), "SLA_PaintCream", bevel=0.04, seg=2)
    b.box((0.3, 0.1, 0.24), (0, HY + HD / 2 + 0.16, zc - 0.02), "SLA_PaintCream", bevel=0.03, seg=2)
    b.box((0.5, 0.38, 0.04), (0, HY + 0.02, zc + 0.245), "SLA_PaintTeal", bevel=0.015)
    for side in (-1, 1):
        for k in range(4):
            b.box((0.012, 0.26, 0.022), (side * 0.29, HY + 0.08, zc - 0.08 + k * 0.055), "SLA_SteelDark", bevel=0.004, seg=1)
    # bezel: a dark frame proud of the cream front
    fy0, fy1 = HY - HD / 2 + 0.01, HY - HD / 2 - 0.045
    yb = (fy0 + fy1) / 2
    bw, bh, t = SW + 0.1, SH + 0.1, 0.05
    b.box((bw, fy0 - fy1, t), (0, yb, zc + bh / 2 - t / 2), "SLA_SteelDark", bevel=0.015)
    b.box((bw, fy0 - fy1, t + 0.02), (0, yb, zc - bh / 2 + (t + 0.02) / 2), "SLA_SteelDark", bevel=0.015)
    for side in (-1, 1):
        b.box((t, fy0 - fy1, bh), (side * (bw / 2 - t / 2), yb, zc), "SLA_SteelDark", bevel=0.015)
    b.box((0.05, 0.012, 0.022), (0.17, fy1 - 0.004, zc - bh / 2 + 0.035), "SLA_Emit", bevel=0.004, seg=1)   # power LED
    # visor / hood over the screen
    b.box((0.64, 0.24, 0.035), (0, HY - HD / 2 - 0.07, zc + 0.235), "SLA_PaintTeal", bevel=0.014, rot=(0.22, 0, 0))
    for side in (-1, 1):                                                                       # visor cheeks
        b.bar((side * 0.305, HY - HD / 2 + 0.03, zc + 0.2), (side * 0.305, HY - HD / 2 - 0.15, zc + 0.19), 0.03, 0.07,
              "SLA_PaintTeal", bevel=0.01, up=(1, 0, 0))
    # keyboard shelf (tilted toward the user) on a bracket
    sc = Vector((0, -0.3, 1.02))
    w_ax = Vector((0, math.cos(SHELF_A), math.sin(SHELF_A)))          # along the shelf, toward the back
    n_ax = Vector((0, -math.sin(SHELF_A), math.cos(SHELF_A)))         # shelf normal
    b.box((0.58, 0.28, 0.045), tuple(sc), "SLA_PaintCream", bevel=0.018, rot=(SHELF_A, 0, 0))
    b.box((0.6, 0.04, 0.06), tuple(sc - w_ax * 0.15), "SLA_SteelDark", bevel=0.015, rot=(SHELF_A, 0, 0))  # front lip
    b.bar((0, 0.0, 0.86), tuple(sc - n_ax * 0.02 + w_ax * 0.05), 0.08, 0.05, "SLA_SteelDark", bevel=0.01)  # bracket
    b.bar((0, 0.0, 1.06), (0, -0.0, 0.84), 0.12, 0.06, "SLA_SteelDark", bevel=0.01)                         # clamp
    for i in range(4):                                                                                       # keypad
        for j in range(2):
            p = sc + Vector((-0.22 + i * 0.065, 0, 0)) + w_ax * (-0.04 + j * 0.07) + n_ax * 0.03
            b.box((0.05, 0.05, 0.022), tuple(p), "SLA_SteelDark", bevel=0.008, seg=1, rot=(SHELF_A, 0, 0))
    key = sc + Vector((0.16, 0, 0)) + w_ax * (-0.005) + n_ax * 0.04                                         # ACCEPT key
    b.box((0.17, 0.13, 0.045), tuple(key), "SLA_Interact", bevel=0.016, rot=(SHELF_A, 0, 0))
    b.box((0.2, 0.16, 0.02), tuple(key - n_ax * 0.025), "SLA_InteractDark", bevel=0.006, seg=1, rot=(SHELF_A, 0, 0))
    # cable down the back of the post
    b.hose([(0, HY + HD / 2 + 0.17, zc - 0.12), (0, 0.2, 1.0), (0, 0.165, 0.5), (0, 0.17, 0.12)], 0.025, "SLA_Rubber", seg=8, n=4)
    root = b.to_object(NAME, (0, 0, 0))

    s = F.Part("screen")
    curved_screen(s, SC, SW, SH, 0.018, "SLA_ScreenDark")
    s.to_object("Screen", SC, parent=root)

    F.socket("Screen", SC, forward=(0, -1, 0), up=(0, 0, 1), parent=root)
    F.collider("Box", "Terminal", (0.66, 0.98, 1.66), (0, 0.03, 0.83), parent=root)
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main(NAME, build, views=VIEWS)
