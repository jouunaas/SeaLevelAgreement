"""Workboat ("Good Enough"): the aground harbour workboat. Blue lofted hull with a red top strake, blue bulwarks with
cream insides and a red cap rail (gate gap at the stern), timber deck, white wheelhouse forward, mast lamp, crane
base plate aft, a cradle for the heavy pump, transom steps, tyre fenders, bollards and weed. No hull name.

  blender --factory-startup -b -P Tools/PropForge/forge_workboat.py

Contract: origin at the deck-level centre (deck top z = 0), bow at y = -5.5 (Unity +Z), beam 3.8, keel z = -1.25.
Socket_CraneBase (0, 3.4, 0) fwd -Y up Z; Socket_Cradle (0, -0.6, 0) fwd -Y up Z (the heavy pump's coupling point);
Socket_Board (0, 5.5, 0) fwd +Y up Z (stern gate); Socket_MastLight at the mast lamp, fwd up, up -Y.
"""
import math
import os
import sys

import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402
from mathutils import Vector  # noqa: E402

NAME = "Workboat"
L2, B2 = 5.5, 1.9
GATE = 0.6
BUL = 0.35
S = [0.0, 0.003, 0.009, 0.018, 0.03, 0.045, 0.063, 0.085, 0.11, 0.14, 0.175, 0.215, 0.26, 0.31, 0.37, 0.44, 0.52,
     0.6, 0.68, 0.75, 0.81, 0.86, 0.905, 0.945, 0.975, 1.0]
WH = [(-1.05, -4.6), (1.05, -4.6), (1.2, -4.15), (1.2, -2.4), (-1.2, -2.4), (-1.2, -4.15)]   # wheelhouse plan, CCW
WH_TOP = 1.97
ROOF = 2.09
MAST = (0.0, -3.0)
LAMP_Z = 3.6
CRANE = (0.0, 3.4)
CRADLE = (0.0, -0.6)
VIEWS = ((35, 25), (145, 25), (250, 45), (0, 10))


# ---- hull lines --------------------------------------------------------------------------------------------------------
def half_beam(s):
    if s < 0.3:
        u = 1 - s / 0.3
        return max(0.03, B2 * math.sqrt(max(0.0, 1 - u * u)))
    if s > 0.8:
        return B2 - 0.1 * ((s - 0.8) / 0.2) ** 2
    return B2


def keel_z(s):
    if s < 0.2:
        u = 1 - s / 0.2
        return -0.45 - 0.7 * (1 - u * u)
    if s > 0.72:
        return -1.15 + 0.3 * ((s - 0.72) / 0.28) ** 1.5
    return -1.15


def y_of(s):
    return -L2 + 2 * L2 * s


def s_of(y):
    return (y + L2) / (2 * L2)


def bul_h(y):
    return BUL + 0.25 * max(0.0, (-y - 3.0) / 2.5) ** 2


def section(s):
    """Starboard half-section from the keel up: [(x, z)]; the last segment is the red top strake."""
    b, zk = half_beam(s), keel_z(s)
    zc = -0.3 + (zk + 0.3) * 0.3
    return [(0.0, zk), (0.3 * b, zk + 0.05), (0.82 * b, zc), (0.965 * b, -0.3), (b, 0.0)]


def hull(p):
    rings = []
    for s in S:
        sec, y = section(s), y_of(s)
        pts = [(-x, z) for (x, z) in reversed(sec)] + sec[1:]
        rings.append([p.bm.verts.new(Vector((x, y, z))) for (x, z) in pts])
    nk = len(rings[0]) - 1
    red = {0, nk - 1}
    for mat in ("SLA_PaintRed", "SLA_HullBlue"):
        before = p._snap()
        for a, b in zip(rings[:-1], rings[1:]):
            for k in range(nk):
                if (k in red) == (mat == "SLA_PaintRed"):
                    p.bm.faces.new([a[k], b[k], b[k + 1], a[k + 1]])
        if mat == "SLA_HullBlue":
            p.bm.faces.new(rings[0])                       # stem face (-Y)
            p.bm.faces.new(list(reversed(rings[-1])))      # transom (+Y)
        p._tag(before, mat)


def deck(p):
    before = p._snap()
    prev = None
    for s in S:
        b, y = half_beam(s), y_of(s)
        cur = (p.bm.verts.new(Vector((-b, y, 0))), p.bm.verts.new(Vector((b, y, 0))))
        if prev:
            p.bm.faces.new([prev[0], prev[1], cur[1], cur[0]])
        prev = cur
    p._tag(before, "SLA_Timber")


def outline():
    """Deck edge, CCW from above: port gate end -> port side to the bow -> starboard side to the stern -> starboard gate end."""
    pts = [(-GATE, L2)]
    pts += [(-half_beam(s), y_of(s)) for s in reversed(S)]
    pts += [(half_beam(s), y_of(s)) for s in S]
    pts.append((GATE, L2))
    return pts


def normals(pts):
    P = [Vector((x, y, 0)) for x, y in pts]
    seg = []
    for k in range(len(P) - 1):
        t = (P[k + 1] - P[k]).normalized()
        seg.append(Vector((t.y, -t.x, 0)))
    out = []
    for k in range(len(P)):
        if k == 0:
            out.append(seg[0].copy())
        elif k == len(P) - 1:
            out.append(seg[-1].copy())
        else:
            nv = (seg[k - 1] + seg[k]).normalized()
            out.append(nv / max(0.35, nv.dot(seg[k])))
    return P, out


def wall(p, pts, z0, z1, inner, out0, out1, m_out, m_in, m_top, bottom=False):
    """A wall along a CCW path (outward = right of travel), mitred at the corners. z0/z1 may be callables of y."""
    P, N = normals(pts)
    zf = (lambda f, y: f(y) if callable(f) else f)
    O0, O1, I1, I0 = [], [], [], []
    for q, n in zip(P, N):
        a, b = Vector((0, 0, zf(z0, q.y))), Vector((0, 0, zf(z1, q.y)))
        O0.append(p.bm.verts.new(q + n * out0 + a))
        O1.append(p.bm.verts.new(q + n * out1 + b))
        I1.append(p.bm.verts.new(q - n * inner + b))
        I0.append(p.bm.verts.new(q - n * inner + a))
    faces = []
    for k in range(len(P) - 1):
        faces.append((m_out, [O0[k], O0[k + 1], O1[k + 1], O1[k]]))
        faces.append((m_in, [I0[k + 1], I0[k], I1[k], I1[k + 1]]))
        faces.append((m_top, [O1[k], O1[k + 1], I1[k + 1], I1[k]]))
        if bottom:
            faces.append((m_out, [O0[k + 1], O0[k], I0[k], I0[k + 1]]))
    faces.append((m_out, [O0[0], O1[0], I1[0], I0[0]]))
    faces.append((m_out, [I0[-1], I1[-1], O1[-1], O0[-1]]))
    for mat in dict.fromkeys(f[0] for f in faces):
        before = p._snap()
        for mm, vs in faces:
            if mm == mat:
                p.bm.faces.new(vs)
        p._tag(before, mat)


# ---- wheelhouse helpers ------------------------------------------------------------------------------------------------
def offset_poly(poly, d):
    P = [Vector((x, y, 0)) for x, y in poly]
    out = []
    for k in range(len(P)):
        a, b, c = P[k - 1], P[k], P[(k + 1) % len(P)]
        t0, t1 = (b - a).normalized(), (c - b).normalized()
        n0, n1 = Vector((t0.y, -t0.x, 0)), Vector((t1.y, -t1.x, 0))
        nv = (n0 + n1).normalized()
        q = b + nv * (d / max(0.35, nv.dot(n1)))
        out.append((q.x, q.y))
    return out


def prism(p, poly, z0, z1, m, bevel=0.0, seg=2):
    before = p._snap()
    lo = [p.bm.verts.new(Vector((x, y, z0))) for x, y in poly]
    hi = [p.bm.verts.new(Vector((x, y, z1))) for x, y in poly]
    n = len(poly)
    for k in range(n):
        k2 = (k + 1) % n
        p.bm.faces.new([lo[k], lo[k2], hi[k2], hi[k]])
    p.bm.faces.new(hi)
    p.bm.faces.new(list(reversed(lo)))
    if bevel > 0:
        edges = list({e for v in lo + hi for e in v.link_edges})
        bmesh.ops.bevel(p.bm, geom=edges, offset=bevel, segments=seg, affect="EDGES", clamp_overlap=True)
    p._tag(before, m)


def on_wall(a, b, frac, out):
    A, B = Vector((a[0], a[1], 0)), Vector((b[0], b[1], 0))
    t = (B - A).normalized()
    n = Vector((t.y, -t.x, 0))
    return A + (B - A) * frac + n * out, math.atan2(t.y, t.x), n


def window(p, a, b, frac, w, z0, z1):
    c, ang, _ = on_wall(a, b, frac, 0.015)
    zc = Vector((0, 0, (z0 + z1) / 2))
    p.box((w + 0.08, 0.05, z1 - z0 + 0.08), tuple(c + zc), "SLA_SteelDark", rot=(0, 0, ang))
    p.box((w, 0.032, z1 - z0), tuple(c + zc), "SLA_Glass", rot=(0, 0, ang))


def bollard(p, x, y, across=False):
    p.box((0.42, 0.18, 0.04) if across else (0.18, 0.42, 0.04), (x, y, 0.02), "SLA_SteelDark", bevel=0.01, seg=1)
    for d in (-0.12, 0.12):
        px, py = (x + d, y) if across else (x, y + d)
        p.cyl((px, py, 0.04), (px, py, 0.3), 0.065, 0.065, "SLA_SteelDark", seg=12)
        p.cyl((px, py, 0.3), (px, py, 0.345), 0.085, 0.085, "SLA_SteelDark", seg=12, bevel=0.01)


def build():
    F.clear_scene()
    b = F.Part("boat")
    hull(b)
    deck(b)
    ol = outline()
    # bulwark (blue outside, cream inside) + red cap rail
    wall(b, ol, 0.0, lambda y: bul_h(y) - 0.06, 0.1, 0.0, 0.02, "SLA_HullBlue", "SLA_PaintCream", "SLA_PaintCream")
    wall(b, ol, lambda y: bul_h(y) - 0.08, lambda y: bul_h(y) + 0.01, 0.14, 0.055, 0.06, "SLA_PaintRed", "SLA_PaintRed",
         "SLA_PaintRed", bottom=True)
    # black rubbing band all round at the deck edge
    rb = [(0.0, L2)] + ol[1:-1] + [(0.001, L2)]
    P, N = normals(rb)
    b.tube([tuple(q + n * 0.05 + Vector((0, 0, -0.02))) for q, n in zip(P, N)], 0.07, "SLA_Rubber", seg=8, fillet=0.25, steps=4)
    # deck seams (aft working deck) and a hatch
    for k in range(9):
        x = -1.4 + k * 0.35
        b.box((0.025, 7.7, 0.008), (x, 1.5, 0.004), "SLA_TimberDark")
    b.box((0.95, 0.75, 0.1), (0.0, 1.55, 0.05), "SLA_SteelDark", bevel=0.025, seg=2)
    b.box((0.75, 0.55, 0.03), (0.0, 1.55, 0.11), "SLA_PaintCream", bevel=0.01, seg=1)
    # keel bar, skeg, rudder
    b.box((0.12, 5.7, 0.12), (0, -0.45, -1.19), "SLA_SteelDark", bevel=0.02, seg=1)
    b.bar((0, 2.3, -1.19), (0, 5.05, -0.92), 0.12, 0.14, "SLA_SteelDark", bevel=0.02, seg=1, up=(1, 0, 0))
    b.box((0.07, 0.5, 0.42), (0, 5.2, -1.05), "SLA_SteelDark", bevel=0.02, seg=1)
    # wheelhouse: white walls, blue kick band, cream roof, windows, door, life ring, exhaust
    prism(b, WH, 0.0, WH_TOP, "SLA_White", bevel=0.04, seg=2)
    prism(b, offset_poly(WH, 0.014), 0.0, 0.32, "SLA_HullBlue", bevel=0.012, seg=1)
    prism(b, offset_poly(WH, 0.13), WH_TOP - 0.02, ROOF, "SLA_PaintCream", bevel=0.035, seg=2)
    for frac in (0.18, 0.5, 0.82):
        window(b, WH[0], WH[1], frac, 0.56, 1.12, 1.68)
    for (i, j) in ((1, 2), (5, 0)):
        window(b, WH[i], WH[j], 0.5, 0.3, 1.12, 1.68)
    for (i, j) in ((2, 3), (4, 5)):
        for frac in (0.27, 0.73):
            window(b, WH[i], WH[j], frac, 0.55, 1.12, 1.62)
    window(b, WH[3], WH[4], 0.78, 0.6, 1.12, 1.62)
    door, ang, n = on_wall(WH[3], WH[4], 0.3, 0.02)
    b.box((0.72, 0.05, 1.78), tuple(door + Vector((0, 0, 0.93))), "SLA_HullBlue", bevel=0.02, seg=1, rot=(0, 0, ang))
    b.box((0.05, 0.06, 0.14), tuple(door + n * 0.04 + Vector((0.24, 0, 0.95))), "SLA_SteelDark", bevel=0.01, seg=1)
    b.torus((1.24, -3.3, 0.72), 0.24, 0.065, "SLA_PaintRed", axis=(1, 0, 0), seg=20, tube_seg=8)       # life ring
    b.cyl((0.92, -2.62, ROOF), (0.92, -2.62, 2.85), 0.09, 0.09, "SLA_SteelDark", seg=12)              # exhaust
    b.cyl((0.92, -2.62, 2.8), (0.92, -2.62, 2.9), 0.115, 0.115, "SLA_SteelDark", seg=12, bevel=0.015)
    # mast with yard + lamp; radar bar
    mx, my = MAST
    b.cyl((mx, my, ROOF), (mx, my, LAMP_Z - 0.12), 0.055, 0.045, "SLA_Galv", seg=12)
    b.bar((mx - 0.45, my, 3.1), (mx + 0.45, my, 3.1), 0.05, 0.05, "SLA_Galv", bevel=0.01, seg=1)
    b.cyl((mx, my, LAMP_Z - 0.13), (mx, my, LAMP_Z - 0.06), 0.07, 0.07, "SLA_SteelDark", seg=12, bevel=0.01)
    b.cyl((mx, my - 1.0, ROOF), (mx, my - 1.0, ROOF + 0.22), 0.06, 0.06, "SLA_SteelDark", seg=10)
    b.box((0.95, 0.12, 0.09), (mx, my - 1.0, ROOF + 0.27), "SLA_SteelDark", bevel=0.03, seg=2)
    # crane base: hazard ring, bolt plate
    cx, cy = CRANE
    b.cyl((cx, cy, 0.0), (cx, cy, 0.008), 0.66, 0.66, "SLA_HazardYellow", seg=28)
    b.cyl((cx, cy, 0.0), (cx, cy, 0.03), 0.5, 0.5, "SLA_SteelDark", seg=28, bevel=0.01)
    for k in range(12):
        a = k * math.pi / 6
        b.cyl((cx + math.cos(a) * 0.42, cy + math.sin(a) * 0.42, 0.03), (cx + math.cos(a) * 0.42, cy + math.sin(a) * 0.42, 0.055),
              0.026, 0.026, "SLA_Galv", seg=8)
    # cradle for the heavy pump (skid 1.42 x 1.02): rails + yellow corner guides
    rx, ry = CRADLE
    for sy in (-1, 1):
        b.box((1.82, 0.1, 0.1), (rx, ry + sy * 0.62, 0.05), "SLA_SteelDark", bevel=0.015, seg=1)
    for sx in (-1, 1):
        b.box((0.1, 1.34, 0.1), (rx + sx * 0.86, ry, 0.05), "SLA_SteelDark", bevel=0.015, seg=1)
        for sy in (-1, 1):
            b.box((0.13, 0.13, 0.42), (rx + sx * 0.86, ry + sy * 0.62, 0.21), "SLA_HazardYellow", bevel=0.025, seg=1)
            b.box((0.16, 0.16, 0.04), (rx + sx * 0.86, ry + sy * 0.62, 0.43), "SLA_SteelDark", bevel=0.012, seg=1)
    # stern gate posts + transom steps down to z -0.4
    for sx in (-1, 1):
        b.box((0.1, 0.12, 0.55), (sx * (GATE + 0.02), L2 - 0.07, 0.275), "SLA_SteelDark", bevel=0.02, seg=1)
    for (y0, y1, zt) in ((L2, L2 + 0.3, -0.2), (L2 + 0.3, L2 + 0.6, -0.4)):
        b.box((1.1, y1 - y0, 0.06), (0, (y0 + y1) / 2, zt - 0.03), "SLA_Timber", bevel=0.015, seg=1)
    for sx in (-1, 1):
        b.bar((sx * 0.5, L2 - 0.02, -0.02), (sx * 0.5, L2 + 0.62, -0.45), 0.06, 0.06, "SLA_SteelDark", bevel=0.012, seg=1,
              up=(0, 0, 1))
    # bollards, rope coils
    for sx in (-1, 1):
        for y in (0.9, 4.85):
            bollard(b, sx * 1.48, y)
    bollard(b, 0.0, -5.0, across=True)
    for (x, y) in ((1.25, 4.1), (-1.25, 2.6)):
        b.torus((x, y, 0.05), 0.22, 0.05, "SLA_Fabric", seg=18, tube_seg=6)
        b.torus((x, y, 0.13), 0.19, 0.05, "SLA_Fabric", seg=18, tube_seg=6)
    # tyre fenders on ropes over the cap rail
    for sx in (-1, 1):
        for y in (-1.7, 0.9, 3.6):
            bb = half_beam(s_of(y))
            x = sx * (bb + 0.09)
            b.torus((x, y, -0.36), 0.21, 0.09, "SLA_Rubber", axis=(1, 0, 0), seg=16, tube_seg=6)
            b.tube([(x, y, -0.1), (sx * (bb + 0.1), y, bul_h(y) + 0.09), (sx * (bb - 0.14), y, bul_h(y) + 0.03)], 0.022,
                   "SLA_Fabric", seg=6, fillet=0.08, steps=3)
    b.torus((0, -L2 - 0.12, -0.32), 0.2, 0.09, "SLA_Rubber", axis=(0, 1, 0), seg=16, tube_seg=6)       # bow tyre
    # weed strands hanging below the strake
    k = 0
    for sx in (-1, 1):
        for y in (-2.3, -1.1, 0.2, 1.4, 2.5, 3.0, 4.3, 5.1):
            s = s_of(y)
            bb, zk = half_beam(s), keel_z(s)
            zc = -0.3 + (zk + 0.3) * 0.3
            ln = 0.35 + 0.3 * ((k * 7) % 5) / 4
            j = 0.04 * (1 if k % 2 else -1)
            pts = [(sx * (0.965 * bb + 0.025), y, -0.29), (sx * (0.9 * bb + 0.05), y + j, (zc - 0.3) / 2),
                   (sx * (0.82 * bb + 0.06), y - j, zc), (sx * (0.82 * bb + 0.07), y + j, zc - ln * 0.6),
                   (sx * (0.82 * bb + 0.06), y, zc - ln)]
            b.tube(pts, [0.065, 0.06, 0.05, 0.034, 0.015], "SLA_Weed", seg=5)
            k += 1
    root = b.to_object(NAME, (0, 0, 0))

    lamp = F.Part("lamp")
    lamp.sphere((mx, my, LAMP_Z), 0.075, "SLA_Lamp", u=14, v=8)
    lamp.to_object("MastLamp", (mx, my, LAMP_Z), parent=root)

    F.socket("CraneBase", (CRANE[0], CRANE[1], 0.0), forward=(0, -1, 0), up=(0, 0, 1), parent=root)
    F.socket("Cradle", (CRADLE[0], CRADLE[1], 0.0), forward=(0, -1, 0), up=(0, 0, 1), parent=root)
    F.socket("Board", (0.0, L2, 0.0), forward=(0, 1, 0), up=(0, 0, 1), parent=root)
    F.socket("MastLight", (mx, my, LAMP_Z), forward=(0, 0, 1), up=(0, -1, 0), parent=root)
    # colliders: axis-aligned boxes only (the importer reads each proxy's local bounds)
    F.collider("Box", "HullMid", (3.7, 7.9, 1.15), (0, 1.55, -0.575), parent=root)
    F.collider("Box", "HullBow", (2.6, 2.2, 1.0), (0, -3.5, -0.5), parent=root)
    F.collider("Box", "HullStem", (1.4, 0.9, 0.6), (0, -5.05, -0.3), parent=root)
    F.collider("Box", "Deck", (3.6, 7.9, 0.12), (0, 1.55, -0.06), parent=root)
    F.collider("Box", "Wheelhouse", (2.42, 2.22, ROOF), (0, -3.5, ROOF / 2), parent=root)
    for sx, side in ((-1, "P"), (1, "S")):
        F.collider("Box", "Bulwark" + side, (0.16, 7.9, 0.45), (sx * 1.86, 1.55, 0.225), parent=root)
        F.collider("Box", "Transom" + side, (1.3, 0.16, 0.45), (sx * (GATE + 0.65), L2 - 0.06, 0.225), parent=root)
    F.finish(root)
    return root


if __name__ == "__main__":
    F.forge_main(NAME, build, lift=1.3, views=VIEWS, dist=19)
