"""(2026-11-20, CHAR-08) Head setup, step POINTS: a first guess of the face's points, which the person then moves in the
Workshop (a click on the model puts the chosen point there; the left side is mirrored to the right).

  blender -b --python head_points.py -- <head name> [keep=1]     (keep=1: points the person placed stay)

Points (head frame, metres; *.L mirrored to *.R across x = 0):
  brow_in.L brow_mid.L brow_out.L   the brow's inner / middle / outer (the brow piece's front, else above the eye)
  lid_up.L lid_lo.L                 the upper / lower lid's edge over the middle of the eye (the opening's rim)
  corner.L                          the mouth's corner                 lip_up.L lip_lo.L   the lips halfway to the corner
  lip_up.C lip_lo.C                 the upper / lower lip's middle     chin.C              the chin
  cheek.L                           the cheek (between the eye and the corner)    nose.L   the nose's wing
  jaw.C                             the jaw's hinge (inside: just behind the eye, a quarter up from the mouth)
  tongue_tip.C tongue_root.C        the tongue (its piece)             ear_base.L ear_tip.L  (a head with ears)
The mouth's opening is found by a depth scan from the front (cells where the first hit is far behind the face around
it): its sides are the corners, its top / bottom at the middle the lips. Writes profile.json `points` (+ `points_auto`).
"""
import json
import math
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
import common
import meshops

argv = sys.argv[sys.argv.index("--") + 1:]
NAME = argv[0]; OPT = dict(a.split("=", 1) for a in argv[1:])
D = common.folder("head", NAME); B = D / "build"
prof = common.load("head", NAME); size = float(prof.get("size", 0.45))
bpy.ops.wm.open_mainfile(filepath=str(common.stage(B, "eyes", "blend")))   # (the head as modelled: a guess again sees the sculpt's mouth)
skin = bpy.data.objects["Skin"]
bm = bmesh.new(); bm.from_mesh(skin.data); bm.transform(skin.matrix_world); bm.verts.ensure_lookup_table()
bvh = BVHTree.FromBMesh(bm)
SV = np.array([v.co[:] for v in bm.verts])
FW = Vector((0, -1, 0)); UP = Vector((0, 0, 1))
E = {s: (Vector(c), r) for s, (c, r) in common.fitted_eyes(prof).items()}
assert "L" in E, "head %s: no left eye (step EYES first)" % NAME
cL, r = E["L"]; spacing = 2 * abs(cL.x)


def on_skin(p, d=FW, reach=None):
    """the skin's point seen from the side `d` points to (FW: from in front): a ray from p + d * reach back along -d, its
    first hit (the outside surface)"""
    reach = reach or size
    h = bvh.ray_cast(p + d * reach, -d, 2 * reach)
    return h[0] if h[0] is not None else Vector(SV[np.argmin(np.linalg.norm(SV - np.array(p[:]), axis=1))].tolist())


P = {}
# ---- brows: the brow piece's front (inner / middle / outer by distance from the centre line), else above the eye
bp = bpy.data.objects.get("Brow.L")
if bp:
    V = meshops.mesh_verts(bp); xs = V[:, 0]
    for nm, q in (("brow_in.L", 0.1), ("brow_mid.L", 0.5), ("brow_out.L", 0.9)):
        x = np.quantile(xs, q); band = V[np.abs(xs - x) < 0.08 * np.ptp(xs) + 1e-6]
        P[nm] = Vector(band[np.argmin(band[:, 1])].tolist())              # (its front-most vertex there)
else:
    for nm, dx in (("brow_in.L", -0.7), ("brow_mid.L", 0.0), ("brow_out.L", 0.8)):
        P[nm] = on_skin(cL + Vector((dx * r, 0, 1.7 * r)))
# ---- lids: the opening's rim above / below the eye's middle (the skin's open border round the ball), else the skin there
bd = [v for v in bm.verts if v.is_boundary and (v.co - cL).length < 1.6 * r]
if len(bd) >= 6:
    col = sorted(bd, key=lambda v: abs(v.co.x - cL.x))[:max(4, len(bd) // 6)]
    P["lid_up.L"] = max(col, key=lambda v: v.co.z).co.copy(); P["lid_lo.L"] = min(col, key=lambda v: v.co.z).co.copy()
else:
    P["lid_up.L"] = on_skin(cL + Vector((0, 0, 0.55 * r)) + FW * 0.8 * r); P["lid_lo.L"] = on_skin(cL - Vector((0, 0, 0.55 * r)) + FW * 0.8 * r)
# ---- the mouth: a depth scan from the front below the nose (the opening = cells whose first hit lies far behind the face)
front_y = float(SV[:, 1].min()); z_eye = cL.z
zs = np.arange(z_eye - 0.05 * size, max(float(SV[:, 2].min()) + 0.02 * size, z_eye - 0.75 * size), -0.004 * size)
xs = np.arange(-1.6 * spacing, 1.6 * spacing + 1e-9, 0.004 * size)
depth = np.full((len(zs), len(xs)), np.nan)
for i, z in enumerate(zs):
    for j, x in enumerate(xs):
        h = bvh.ray_cast(Vector((x, front_y - 0.2 * size, z)), Vector((0, 1, 0)), 1.5 * size)
        if h[0] is not None: depth[i, j] = h[0].y
# the local face front: per row the front-most 30 % of the row's hits; "open" = deeper than it by tau
tau = max(0.02 * size, 0.6 * r)
openc = np.zeros_like(depth, bool)
for i in range(len(zs)):
    row = depth[i]; ok = ~np.isnan(row)
    if ok.sum() < 5: continue
    ref = np.nanpercentile(row, 25)
    openc[i] = ok & (row > ref + tau)
# the opening: the open cells connected to the middle column
mid = int(np.argmin(np.abs(xs)))
seed = [(i, mid) for i in range(len(zs)) if openc[i, mid]]
mouth = np.zeros_like(openc)
st = list(seed)
while st:
    i, j = st.pop()
    if mouth[i, j] or not openc[i, j]: continue
    mouth[i, j] = True
    for di, dj in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        a, b = i + di, j + dj
        if 0 <= a < len(zs) and 0 <= b < len(xs) and not mouth[a, b] and openc[a, b]: st.append((a, b))
if mouth.sum() >= 6:
    ii, jj = np.nonzero(mouth)
    xr = xs[jj.max()]; zc = float(zs[ii[jj == jj.max()]].mean())               # (the right-most open cell: the left corner, +x)
    col_m = ii[jj == mid]; z_top, z_bot = float(zs[col_m.min()]), float(zs[col_m.max()])
    P["corner.L"] = on_skin(Vector((xr + 0.004 * size, front_y, zc)))
    P["lip_up.C"] = on_skin(Vector((0.0, front_y, z_top + 0.006 * size)))
    P["lip_lo.C"] = on_skin(Vector((0.0, front_y, z_bot - 0.006 * size)))
    for nm, zz in (("lip_up.L", z_top), ("lip_lo.L", z_bot)):
        jx = int(np.argmin(np.abs(xs - 0.5 * xr))); cc = ii[jj == jx]
        z_ = float(zs[cc.min()]) + 0.006 * size if nm == "lip_up.L" and len(cc) else (float(zs[cc.max()]) - 0.006 * size if len(cc) else zz)
        P[nm] = on_skin(Vector((0.5 * xr, front_y, z_)))
    mouth_info = dict(open=True, cells=int(mouth.sum()), half=float(xr), top=z_top, bottom=z_bot)
else:                                                                   # (a shut mouth: below the nose, by proportion)
    zc = z_eye - 1.6 * spacing
    P["corner.L"] = on_skin(Vector((0.55 * spacing, front_y, zc))); P["lip_up.C"] = on_skin(Vector((0, front_y, zc + 0.03 * size)))
    P["lip_lo.C"] = on_skin(Vector((0, front_y, zc - 0.03 * size))); P["lip_up.L"] = on_skin(Vector((0.3 * spacing, front_y, zc + 0.025 * size)))
    P["lip_lo.L"] = on_skin(Vector((0.3 * spacing, front_y, zc - 0.025 * size))); mouth_info = dict(open=False)
lo_c = P["lip_lo.C"]; P["chin.C"] = on_skin(Vector((0.0, front_y, lo_c.z - 0.6 * max(0.02 * size, P["lip_up.C"].z - lo_c.z))))
cr = P["corner.L"]
P["cheek.L"] = on_skin(Vector((0.5 * (cL.x + cr.x) + 0.3 * r, cL.y, 0.55 * cL.z + 0.45 * cr.z)), d=Vector((0.4, -0.9, 0)).normalized())   # (seen from the front-left)
nose_z = 0.5 * (cL.z + P["lip_up.C"].z) - 0.1 * r
P["nose.L"] = on_skin(Vector((0.45 * spacing, front_y, nose_z)))
# the jaw's hinge: just behind the eyeball, a quarter of the way up from the mouth to the eye (on the centre line, inside)
P["jaw.C"] = Vector((0.0, cL.y + 1.6 * r, cr.z + 0.25 * (cL.z - cr.z)))
tg = bpy.data.objects.get("Tongue")
if tg:
    V = meshops.mesh_verts(tg); P["tongue_tip.C"] = Vector(V[np.argmin(V[:, 1])].tolist()); P["tongue_root.C"] = Vector(V[np.argmax(V[:, 1])].tolist())
# ears: the skin's vertices labelled ear (step PARTS) on the left
lab = np.zeros(len(skin.data.vertices), int)
if "role" in skin.data.attributes: skin.data.attributes["role"].data.foreach_get("value", lab)
earv = SV[(lab == 5) & (SV[:, 0] > 0)] if len(lab) == len(SV) else np.zeros((0, 3))
if len(earv) > 10:
    P["ear_tip.L"] = Vector(earv[np.argmax(earv[:, 2])].tolist()); P["ear_base.L"] = Vector(earv[np.argmin(earv[:, 2])].tolist())
# mirrored to the right
for k in list(P):
    if k.endswith(".L"): v = P[k]; P[k[:-2] + ".R"] = Vector((-v.x, v.y, v.z))
pts = {k: [round(float(c), 5) for c in v] for k, v in P.items()}
prof = common.load("head", NAME)
have = prof.get("points") or {}
if OPT.get("keep") == "1": pts = dict(pts, **{k: v for k, v in have.items() if k in (prof.get("points_placed") or [])})
# an open sculpt: the jaw's turn that shuts it (the lower lip's middle up onto the upper one's, seen from the hinge):
# step NEUTRAL offers it as its first pose ("Close the mouth")
if mouth_info.get("open") and all(k in pts for k in ("jaw.C", "lip_up.C", "lip_lo.C")):
    j_, u_, l_ = (Vector(pts[k]) for k in ("jaw.C", "lip_up.C", "lip_lo.C"))
    el = lambda v: math.degrees(math.atan2(v.z, -v.y))                    # (the angle up from straight forward, about X)
    mouth_info["close_deg"] = round(max(0.0, el(u_ - j_) - el(l_ - j_)), 2)
prof["points"] = pts; prof["points_auto"] = {k: [round(float(c), 5) for c in v] for k, v in P.items()}; prof["mouth_scan"] = mouth_info
common.save("head", NAME, prof)
common.step_done("head", NAME, "points", guessed=len(P))
common.log("head %s: %d points guessed; the mouth %s" % (NAME, len(pts), json.dumps(mouth_info)))
