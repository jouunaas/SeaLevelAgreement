"""(2026-11-20, CHAR-08) The head's maps from its roles: a vectorised UV rasteriser (numpy, no Blender calls), shared by
step READY (`head_tex.py`: the head's own maps) and a character's export (`char_build.py`: the same maps in the
character's colours, the coat taken from its body).

  raster(UV, F, V, res)    UV (loops, 2) 0..1, F (tris, 3) loop indices, V {name: (tris, 3, C) per-corner values}
                           -> {name: (res, res, C)}, covered (res, res) bool; rows from the bottom (Blender's image
                           pixels, Unity's texture rows)
  pad(img, cov, n)         grows every island n texels (nearest covered neighbour average, n rings)
  head_maps(me, colours, res, mpu_scale=1)   the five maps of a head's skin by its "role" attribute (step PARTS)
  save(path, rgba)         an RGBA float image as a PNG (Blender's image writer; Blender only)
The texel -> surface positions (`pos`, the mesh's own frame) come with every raster: a paint layer reprojects through
them when a layout changes (CharacterWork/Cast/src/paint_layer.py `bake.npz`: ys, xs, pos, res).
"""
import math

import numpy as np

LABELS = ["skin", "muzzle", "nose", "lid", "brow", "ear", "inner_ear", "tongue", "cloth", "tail",
          "polo", "shorts", "clog"]   # (SLA 2026-12-03: the founder's clothes ARE its body: welded in, a material slot each)
COL = {"skin": (0.56, 0.36, 0.22), "muzzle": (0.90, 0.80, 0.62), "nose": (0.22, 0.12, 0.12), "lid": (0.56, 0.36, 0.22), "brow": (0.25, 0.16, 0.10),
       "ear": (0.56, 0.36, 0.22), "inner_ear": (0.88, 0.62, 0.58), "tongue": (0.85, 0.40, 0.42),
       "cloth": (0.23, 0.30, 0.20), "tail": (0.56, 0.36, 0.22)}
COAT = ("skin", "lid", "ear")                                            # (the roles that wear the coat: a body's colour fills them)
FUR = {"skin": 0.55, "muzzle": 0.25, "nose": 0.0, "lid": 0.2, "brow": 0.35, "ear": 0.45, "inner_ear": 0.15,
       "tongue": 0.0, "cloth": 0.0, "tail": 0.55}
GLOSS = {"nose": 0.7, "tongue": 0.6}
# the fur shader's heat map (CastFur _HeatMap): R where heat shows first (muzzle, cheeks, nose, inner ears), G the sweat
# zone, B thin skin (the inner ear's glow) - by role (a blank map: the head never flushed in the sauna)
HEAT = {"skin": (0.15, 0.4, 0.0), "muzzle": (0.85, 0.3, 0.1), "nose": (1.0, 0.1, 0.5), "lid": (0.5, 0.2, 0.2), "brow": (0.0, 0.3, 0.0),
        "ear": (0.35, 0.0, 0.35), "inner_ear": (0.9, 0.0, 1.0), "tongue": (0.0, 0.0, 0.0)}


def raster(UV, F, V, res, chunk=6000):
    """every triangle's texels (texel centres inside it, barycentric blend of its corners' values)"""
    out = {k: np.zeros((res, res, v.shape[2]), np.float32) for k, v in V.items()}
    cov = np.zeros((res, res), bool)
    T = UV[F] * res                                                     # (tris, 3, 2) in texels
    for c0 in range(0, len(F), chunk):
        t = T[c0:c0 + chunk]; n_ = len(t)
        x0 = np.clip(np.floor(t[:, :, 0].min(1)).astype(np.int64), 0, res - 1); x1 = np.clip(np.ceil(t[:, :, 0].max(1)).astype(np.int64), 0, res - 1)
        y0 = np.clip(np.floor(t[:, :, 1].min(1)).astype(np.int64), 0, res - 1); y1 = np.clip(np.ceil(t[:, :, 1].max(1)).astype(np.int64), 0, res - 1)
        w = x1 - x0 + 1; h = y1 - y0 + 1; cnt = w * h
        ti = np.repeat(np.arange(n_), cnt); loc = np.arange(cnt.sum()) - np.repeat(np.cumsum(cnt) - cnt, cnt)
        xs = x0[ti] + loc % w[ti]; ys = y0[ti] + loc // w[ti]
        px, py = xs + 0.5, ys + 0.5
        (ax, ay), (bx, by), (cx, cy) = (t[ti, 0, 0], t[ti, 0, 1]), (t[ti, 1, 0], t[ti, 1, 1]), (t[ti, 2, 0], t[ti, 2, 1])
        den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        ok = np.abs(den) > 1e-12; den = np.where(ok, den, 1.0)
        w0 = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) / den; w1 = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) / den; w2 = 1 - w0 - w1
        m = ok & (w0 >= -1e-3) & (w1 >= -1e-3) & (w2 >= -1e-3)
        ti, xs, ys, w0, w1, w2 = ti[m], xs[m], ys[m], w0[m], w1[m], w2[m]
        for k, v in V.items():
            vv = v[c0:c0 + chunk][ti]                                   # (cand, 3, C)
            out[k][ys, xs] = (w0[:, None] * vv[:, 0] + w1[:, None] * vv[:, 1] + w2[:, None] * vv[:, 2]).astype(np.float32)
        cov[ys, xs] = True
    return out, cov


def pad(img, cov, n=12):
    """the islands grown outward n texels (no dark seams in the game's mip maps)"""
    cov = cov.copy()
    for _ in range(n):
        acc = {k: np.zeros_like(v) for k, v in img.items()}; cnt = np.zeros(cov.shape, np.float32)
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            sh = np.roll(np.roll(cov, dy, 0), dx, 1)
            for k in img: acc[k] += np.roll(np.roll(img[k], dy, 0), dx, 1) * sh[..., None]
            cnt += sh
        grow = (~cov) & (cnt > 0)
        if not grow.any(): break
        for k in img: img[k][grow] = acc[k][grow] / cnt[grow][:, None]
        cov |= grow
    return img


LINING = ((0.22, 0.08, 0.09), (0.11, 0.04, 0.05))                       # (the mouth's inside: by the lips, deep inside; sRGB)
RIM = ("lip_up.C", "lip_up.L", "corner.L", "lip_lo.L", "lip_lo.C", "lip_lo.R", "corner.R", "lip_up.R")


def mouth_lining(P, pts, role=None, edge=(0.002, 0.012), depth=0.05):
    """(2026-11-22, CHAR-08 round 8) how much of each vertex is the inside of the mouth, 0..1: the skin BEHIND the lips'
    plane (fitted through the head's lip points: step POINTS) and inside the outline of the opening, faded in from `edge`
    [0] to [1] metres behind it (the lips' inner side turns from coat to lining), the tongue's own vertices left out.
    Astra r6: "the inside of the mouth reads as body fur rather than an intentional oral cavity". None: the head has no
    lip points."""
    if not pts or any(k not in pts for k in RIM): return None
    R = np.array([pts[k] for k in RIM], np.float64); c = R.mean(0)
    _, _, vt = np.linalg.svd(R - c); n = vt[2]
    if n[1] > 0: n = -n                                                  # (out of the mouth: the face looks down -Y)
    u = vt[0]; v = np.cross(n, u)
    d = (c - P) @ n                                                      # (metres behind the lips' plane)
    Q = np.stack([(P - c) @ u, (P - c) @ v], 1); R2 = np.stack([(R - c) @ u, (R - c) @ v], 1) * 1.3   # (wider: the walls widen past the corners)
    inside = np.zeros(len(P), bool)                                      # (the opening's outline, a little wider: even-odd rule)
    for i in range(len(R2)):
        a, b = R2[i], R2[(i + 1) % len(R2)]
        cross = ((a[1] > Q[:, 1]) != (b[1] > Q[:, 1])) & (Q[:, 0] < (b[0] - a[0]) * (Q[:, 1] - a[1]) / (b[1] - a[1] + 1e-12) + a[0])
        inside ^= cross
    t = np.clip((d - edge[0]) / max(edge[1] - edge[0], 1e-9), 0, 1); w = t * t * (3 - 2 * t)
    near = np.linalg.norm(P - c, axis=1) < 1.5 * float(np.linalg.norm(R - c, axis=1).max())   # (lip points off the mouth: never far from them)
    w = np.where(inside & near & (d < depth * 4), w, 0.0)
    if role is not None: w = np.where(role == LABELS.index("tongue"), 0.0, w)
    return w.astype(np.float32)


AREA_LABEL = {"CA_HeadMuzzle": 1, "CA_HeadNose": 2, "CA_HeadLids": 3, "CA_HeadInnerEar": 6}


def marked_labels(me, marks, M=None):
    """(2026-11-23, round 12) a head's role labels with the areas the owner MARKED in the Workshop laid over them, so the
    maps (colour, fur, heat) treat a marked nose / eyelid / inner ear as the parts' own (the owner: his marked left inner
    ear stayed brown beside the part-given pink right one). Each mark (a triangle's middle; M takes it into the mesh's
    coordinates) goes to the ONE face nearest it - as the Workshop and char_build.py lay marks on; "CA_Head" (a part's area
    erased) gives the plain skin back. The stored "role" attribute is never changed: a mark taken off gives the part's own
    label back at the next READY."""
    from mathutils import Vector
    from mathutils.kdtree import KDTree
    nV = len(me.vertices); lab = np.zeros(nV, np.int64)
    if "role" in me.attributes: me.attributes["role"].data.foreach_get("value", lab)
    if not marks: return lab
    polys = list(me.polygons); kd = KDTree(len(polys))
    for i, p in enumerate(polys): kd.insert(p.center, i)
    kd.balance()
    for name, pts in marks.items():
        if name not in AREA_LABEL and name != "CA_Head": continue
        for c in pts:
            c = Vector(c); c = (M @ c) if M is not None else c
            co, i, d = kd.find(c)
            if i is None: continue
            p = polys[i]
            if d >= max(0.003, 0.7 * max((me.vertices[v].co - p.center).length for v in p.vertices)): continue
            for v in p.vertices:
                if name != "CA_Head": lab[v] = AREA_LABEL[name]
                elif lab[v] in (2, 3, 6): lab[v] = 0
    return lab


def head_maps(me, colours=None, res=2048, labels=None):
    """the five maps of a head's skin (a Blender mesh with UVs and the int attribute "role") + its texel positions:
    returns {BaseColor, Mask, Fur, Heat, Normal: (res, res, 4)}, bake {ys, xs, pos, res}, coverage, metres per UV"""
    col = dict(COL); col.update({k: tuple(v) for k, v in (colours or {}).items()})
    me.calc_loop_triangles()
    nV = len(me.vertices); lab = np.zeros(nV, np.int64)
    if labels is not None: lab = np.asarray(labels, np.int64).copy()   # (round 12: the marked areas laid over the roles: marked_labels)
    elif "role" in me.attributes: me.attributes["role"].data.foreach_get("value", lab)
    lab = np.clip(lab, 0, len(LABELS) - 1)
    nT = len(me.loop_triangles)
    TL = np.empty(nT * 3, np.int64); me.loop_triangles.foreach_get("loops", TL); TL = TL.reshape(-1, 3)
    LV = np.empty(len(me.loops), np.int64); me.loops.foreach_get("vertex_index", LV)
    UV = np.empty(len(me.loops) * 2, np.float32); me.uv_layers.active.data.foreach_get("uv", UV); UV = UV.reshape(-1, 2)
    P = np.empty(nV * 3, np.float32); me.vertices.foreach_get("co", P); P = P.reshape(-1, 3)
    cv = np.array([col[n] for n in LABELS], np.float32)[lab]; fv = np.array([FUR[n] for n in LABELS], np.float32)[lab][:, None]
    gv = np.array([GLOSS.get(n, 0.0) for n in LABELS], np.float32)[lab][:, None]
    hv = np.array([HEAT.get(n, (0, 0, 0)) for n in LABELS], np.float32)[lab]
    if "lining" in me.attributes:                                        # (the mouth's inside: dark, matte, no fur, no heat - mouth_lining)
        lin = np.zeros(nV, np.float32); me.attributes["lining"].data.foreach_get("value", lin); lin = np.clip(lin, 0, 1)[:, None]
        deep = np.clip(lin * 1.6 - 0.6, 0, 1)
        dark = np.array(LINING[0], np.float32) * (1 - deep) + np.array(LINING[1], np.float32) * deep
        cv = cv * (1 - lin) + dark * lin; fv = fv * (1 - lin); gv = gv * (1 - lin); hv = hv * (1 - lin)
    VL = LV[TL]                                                          # (tris, 3) vertex per corner
    img, cov = raster(UV, TL, {"col": cv[VL], "fur": fv[VL], "gloss": gv[VL], "heat": hv[VL], "pos": P[VL]}, res)
    ys, xs = np.nonzero(cov); bake = dict(ys=ys.astype(np.int32), xs=xs.astype(np.int32), pos=img["pos"][ys, xs].astype(np.float32), res=np.int32(res))
    del img["pos"]
    img = pad(img, cov)
    # metres per UV (the fur map's A: the strands' scale)
    p = P[VL]; u = UV[TL]
    A3 = 0.5 * np.linalg.norm(np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]), axis=1).sum()
    d1, d2 = u[:, 1] - u[:, 0], u[:, 2] - u[:, 0]; Auv = 0.5 * np.abs(d1[:, 0] * d2[:, 1] - d1[:, 1] * d2[:, 0]).sum()
    mpu = math.sqrt(A3 / max(Auv, 1e-12))
    one = np.ones((res, res, 1), np.float32); zero = np.zeros((res, res, 1), np.float32)
    maps = {"BaseColor": np.concatenate([img["col"], one], 2),
            "Mask": np.concatenate([np.clip(img["fur"] * 1.6, 0, 1), zero, img["gloss"], one], 2),
            "Fur": np.concatenate([img["fur"], zero + 0.5, zero + 0.5, zero + min(1.0, mpu / 4)], 2),
            "Heat": np.concatenate([img["heat"], one], 2),
            "Normal": np.concatenate([zero + 0.5, zero + 0.5, one, one], 2)}
    return maps, bake, float(cov.mean()), mpu


def save(path, rgba):
    import bpy
    h, w = rgba.shape[:2]
    im = bpy.data.images.new("tex", w, h, alpha=True)
    im.pixels.foreach_set(np.clip(rgba, 0, 1).astype(np.float32).ravel())
    im.filepath_raw = str(path); im.file_format = "PNG"; im.save(); bpy.data.images.remove(im)
