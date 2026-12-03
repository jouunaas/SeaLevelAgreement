"""Hat_Cap: the harbour company's cap. A six-panel navy crown with a structured front, a curved brim over the eyes, a
top button, and the company patch on the front (a cream patch: an orange wave over a navy line, the sea level).
Fitted to the founder's head by hat_fit.py; hat space (origin on the rig's Hat bone, front -Y). Under it the game hides
the headset's band (wardrobe.json hideHeadband); the ear cups stay.

  blender --factory-startup -b -P Tools/PropForge/forge_hat_cap.py           (Tools/sla.sh forge hat_cap)

Writes Assets/SLA/Art/Models/Hat_Cap.fbx (+ json), ArtSource/Blender/Hat_Cap.blend, Captures/forge/Hat_Cap/sheet.png
and the wardrobe icons Resources/SLA/Characters/Icons/cap.png and none.png.
"""
import math
import os
import sys

from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402
import hat_fit as H  # noqa: E402

NAME = "Hat_Cap"
SEG = 72                                   # 5 degrees; seams every 60 degrees from the centre front
FRONT_K = 54                               # phi = 270 deg = -Y, the front
OFF, OFF_IN = 0.016, 0.005
BRIM_SPAN, BRIM_LEN = 78.0, 0.118          # degrees each side of the front; metres forward at the centre


def zcut(p):
    """The brim's root rides on the brow just over the eyes, the back over the nape."""
    return -0.071 - (p.y + 0.17) * 0.15                  # (2026-12-03: 14 mm up, clear of the brows when raised)


def build(head):
    root = F.empty(NAME, (0, 0, 0), size=0.1)
    rows_s = [0.0, 0.008, 0.020]
    rows_t = [0.05, 0.15, 0.27, 0.40, 0.53, 0.66, 0.78, 0.88, 0.95]
    grid, pole, frac = head.dome(SEG, rows_s, rows_t, zcut)
    N = H.normals(grid, pole)
    nb = len(rows_s)

    def front(k):                                              # 1 at the centre front, 0 at the sides and back
        return max(0.0, -math.sin(2 * math.pi * k / SEG)) ** 3

    def off(r, k):
        o = OFF
        if (k - FRONT_K) % 12 == 0:
            o -= 0.0028                                            # a panel seam
        if r >= nb:
            o += 0.02 * front(k) * math.sin(math.pi * min(1.0, frac[r] / 0.8))   # the structured front stands up
        return o

    outer = [[grid[r][k] + N[r][k] * off(r, k) for k in range(SEG)] for r in range(len(grid))]
    npole = (pole - H.CENTRE).normalized()
    top = pole + npole * OFF
    inner = [[grid[r][k] + N[r][k] * OFF_IN for k in range(SEG)] for r in (2, 0)]          # the sweatband, downward
    lip = []
    for k in range(SEG):
        down = (grid[0][k] - grid[1][k]).normalized()
        lip.append(grid[0][k] + N[0][k] * ((OFF + OFF_IN) / 2) + down * 0.004)
    c = F.Part("crown")
    H.strip(c, inner + [lip] + outer, "SLA_CapNavy", pole=top)
    c.to_object("Crown", (0, 0, 0), parent=root, smooth_deg=50)

    # top button
    b = F.Part("button")
    b.sphere(top + npole * 0.002, (0.015, 0.015, 0.007), "SLA_CapNavy", u=12, v=6)
    b.to_object("Button", (0, 0, 0), parent=root)

    # the brim: a D-shaped plate from the front hem, dropping a little forward, its sides curling down
    cols = [k for k in range(SEG) if abs(((k - FRONT_K) * 360 / SEG + 180) % 360 - 180) <= BRIM_SPAN]
    cols.sort(key=lambda k: ((k - FRONT_K) * 360 / SEG + 180) % 360 - 180)
    us = (0.0, 0.3, 0.62, 0.86, 1.0)
    T, B = [], []
    for u in us:
        tr, br = [], []
        for k in cols:
            d = (((k - FRONT_K) * 360 / SEG + 180) % 360 - 180) / BRIM_SPAN    # -1..1 across the brim
            h = outer[0][k]
            radial = Vector((h.x - H.CENTRE.x, h.y - H.CENTRE.y, 0)).normalized()
            L = BRIM_LEN * max(0.0, 1 - d * d) ** 0.55
            p = h + radial * (L * u - 0.008 * (1 - u))                         # its root sinks into the crown
            p.z += -L * u * math.tan(math.radians(9)) - 0.016 * d * d * u       # dips forward, sides curl down
            th = 0.0045 * (1 - 0.3 * u)
            tr.append(p + Vector((0, 0, th)))
            br.append(p - Vector((0, 0, th)))
        T.append(tr)
        B.append(br)
    bp = F.Part("brim")
    bm = bp.bm
    before = bp._snap()
    Tv = [[bm.verts.new(p) for p in row] for row in T]
    Bv = [[bm.verts.new(p) for p in row] for row in B]
    n, J = len(us), len(cols)
    for i in range(n - 1):
        for j in range(J - 1):
            bm.faces.new([Tv[i][j], Tv[i + 1][j], Tv[i + 1][j + 1], Tv[i][j + 1]])
            bm.faces.new([Bv[i][j], Bv[i][j + 1], Bv[i + 1][j + 1], Bv[i + 1][j]])
    for j in range(J - 1):
        bm.faces.new([Bv[-1][j], Bv[-1][j + 1], Tv[-1][j + 1], Tv[-1][j]])
        bm.faces.new([Tv[0][j], Tv[0][j + 1], Bv[0][j + 1], Bv[0][j]])
    for j in (0, J - 1):
        for i in range(n - 1):
            bm.faces.new([Tv[i][j], Bv[i][j], Bv[i + 1][j], Tv[i + 1][j]])
    bp._tag(before, "SLA_CapNavy")
    bp.to_object("Brim", (0, 0, 0), parent=root, smooth_deg=45, recalc=True)

    # the company patch on the front panels
    r = nb + 1
    Z = (N[r][FRONT_K] + N[r + 1][FRONT_K]).normalized()
    X = outer[r][FRONT_K + 1] - outer[r][FRONT_K - 1]
    X = (X - Z * X.dot(Z)).normalized()
    Y = Z.cross(X)
    at = (outer[r][FRONT_K] + outer[r + 1][FRONT_K]) / 2 + Z * 0.0005
    rot = Matrix((X, Y, Z)).transposed().to_euler()
    pt = F.Part("patch")
    pt.box((0.07, 0.045, 0.004), at, "SLA_CapCream", bevel=0.0018, seg=2, rot=rot)
    wave = [at + X * (0.025 * u) + Y * (0.004 + 0.006 * math.sin(u * math.pi * 1.5)) + Z * 0.0035
            for u in [i / 6 - 1 for i in range(13)]]
    pt.tube(wave, 0.0033, "SLA_Logo", seg=8)
    pt.tube([at - X * 0.024 - Y * 0.01 + Z * 0.003, at + X * 0.024 - Y * 0.01 + Z * 0.003], 0.0022, "SLA_CapNavy", seg=8)
    pt.to_object("Patch", (0, 0, 0), parent=root, smooth_deg=50)
    F.finish(root)
    return root


def main():
    F.clear_scene()
    head = H.Head()
    root = build(head)
    tris, sockets = F.report(root, NAME)
    head.clearance(root)
    head.review(NAME)
    head.icon("cap")
    objs = F.all_descendants(root)
    for o in objs:
        o.hide_render = True
    head.icon("none", band=True)
    for o in objs:
        o.hide_render = False
    head.remove()
    print("source", F.save_source(NAME))
    F.export_fbx(root, os.path.join(F.MODELS, NAME + ".fbx"))
    F.flush_exports()
    F.write_forge_json(NAME, tris, sockets)


if __name__ == "__main__":
    main()
