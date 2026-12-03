"""(2026-11-20, CHAR-08) What each part of a Tripo PARTS head is: a first guess per part, from shape, place and which parts
are welded to which (a segmented Tripo export is ONE surface cut along its colour regions; loose shells touch nothing).
The person checks every guess in the head setup's PARTS step. Scored 2026-11-20 (CHAR-07): the beaver 22/22, the rabbit
(open) 14/14; the fox, the marten and the bear right by eye.

    analyse(parts) -> dict(guess={i: (role, why)}, welded={i: set}, eyes=(a, b) or None, frame=...)
    parts: [dict(i, name, V (n,3) world verts, bd (m,3) open-border verts, col (rgb or None))]
Roles: skin (the head's surface) and the named skin roles eyeball, lid, brow, muzzle, nose, ear, inner_ear, tongue; the
pieces kept as the game's parts: teeth_up, teeth_lo, whisker, hat; drop (left out).
"""
import colorsys
import math

import numpy as np

ROLES = ["skin", "eyeball", "lid", "brow", "muzzle", "nose", "ear", "inner_ear", "tongue", "teeth_up", "teeth_lo", "whisker", "hat", "drop"]


def sphere_fit(Q):
    A = np.c_[2 * Q, np.ones(len(Q))]; b = (Q ** 2).sum(1)
    s = np.linalg.lstsq(A, b, rcond=None)[0]; c = s[:3]; r = math.sqrt(max(1e-12, s[3] + c @ c))
    return c, r, float(np.median(np.abs(np.linalg.norm(Q - c, axis=1) - r)) / r)


def _welded(P, HH):
    """which parts share border vertices with which (KD-tree over all open borders)"""
    try:
        from scipy.spatial import cKDTree
        allv = np.concatenate([p["bd"] for p in P if len(p["bd"])] or [np.zeros((0, 3))]); owner = np.concatenate([[p["i"]] * len(p["bd"]) for p in P if len(p["bd"])] or [[]]).astype(int)
        tree = cKDTree(allv) if len(allv) else None
        def near(v, tol): return tree.query_ball_point(v, tol) if tree is not None else []
    except ImportError:                                                  # (Blender's python: mathutils' KD-tree)
        from mathutils import Vector
        from mathutils.kdtree import KDTree
        pts = [(p["i"], v) for p in P for v in p["bd"]]; kd = KDTree(max(1, len(pts)))
        for k, (_, v) in enumerate(pts): kd.insert(Vector(v.tolist()), k)
        kd.balance(); owner = np.array([o for o, _ in pts], int)
        def near(v, tol): return [k for (_, k, _) in kd.find_range(Vector(v.tolist()), tol)]
    T = {p["i"]: {} for p in P}; tol = 6e-4 * HH
    for p in P:
        for v in p["bd"][:: max(1, len(p["bd"]) // 3000)]:
            for k in near(v, tol):
                q = int(owner[k])
                if q != p["i"]: T[p["i"]][q] = T[p["i"]].get(q, 0) + 1
    return {i: {q for q, n in t.items() if n >= 3} for i, t in T.items()}


def analyse(parts, facing=None):
    """facing (2026-11-24, CHAR-11): the way the file's face looks, when known (profile `facing`): a head whose eyes sit
    BEHIND the middle of its skin (the Moneybin dog's v6 head: big eyeballs set back, a long muzzle) was turned round by
    the rule below (the face where the eyes are from the skin's middle). None: the rule, as always."""
    P = []
    for p in parts:
        V = np.asarray(p["V"], float); lo, hi = V.min(0), V.max(0)
        sph = sphere_fit(V) if len(V) >= 8 else (V.mean(0), 0.0, 1.0)
        P.append(dict(p, V=V, lo=lo, hi=hi, c=V.mean(0), sph=sph, verts=len(V), bd=np.asarray(p.get("bd", np.zeros((0, 3))), float)))
    skin = max(P, key=lambda p: p["verts"])
    Z0, Z1 = min(p["lo"][2] for p in P), max(p["hi"][2] for p in P); HH = Z1 - Z0
    cen = skin["c"]; BYI = {p["i"]: p for p in P}
    NB = _welded(P, HH)
    cand = [p for p in P if p is not skin and p["sph"][2] < 0.08 and 0.012 * HH < p["sph"][1] < 0.16 * HH and p["c"][2] > Z0 + 0.12 * HH]
    pairs = []
    for a in cand:
        for b in cand:
            if a["i"] < b["i"]:
                d = a["sph"][0] - b["sph"][0]; ra, rb = a["sph"][1], b["sph"][1]
                if abs(d[2]) < 0.4 * max(ra, rb) and abs(ra - rb) < 0.12 * max(ra, rb) and 1.5 * ra < math.hypot(d[0], d[1]) < 12 * ra:
                    pairs.append((abs(d[2]) / ra + abs(ra - rb) / ra, a, b))
    pair = max([q for q in pairs if q[0] < 0.3] or pairs, key=lambda q: q[1]["sph"][1] + q[2]["sph"][1]) if pairs else None
    if pair:
        _, ea, eb = pair; em = 0.5 * (ea["sph"][0] + eb["sph"][0]); lat = eb["sph"][0] - ea["sph"][0]; lat[2] = 0; lat /= np.linalg.norm(lat)
        fw = np.array([-lat[1], lat[0], 0.0])
        if facing is not None:
            if fw @ np.asarray(facing, float) < 0: fw = -fw
        elif (em - cen) @ fw < 0: fw = -fw
        S = float(np.linalg.norm(ea["sph"][0] - eb["sph"][0])); ZE = float(em[2])
    else:
        ea = eb = None; fw = np.array([0.0, -1.0, 0.0]); lat = np.array([1.0, 0.0, 0.0]); S = 0.25 * HH; ZE = Z0 + 0.7 * HH; em = cen.copy(); em[2] = ZE
    FRONT = max(float((p["V"] @ fw).max()) for p in P)

    def hsv(col): return colorsys.rgb_to_hsv(*col) if col else (0, 0, 0.5)

    def mirror_twin(p):
        for q in P:
            if q is p or q is skin: continue
            a, b = (p["c"] - em) @ lat, (q["c"] - em) @ lat
            if a * b < 0 and abs(abs(a) - abs(b)) < 0.15 * S and abs(p["c"][2] - q["c"][2]) < 0.15 * S and 0.6 < p["verts"] / max(1, q["verts"]) < 1.67: return q
        return None

    def side_share(p):
        l = (p["V"] - em) @ lat; return float(max((l > 0).mean(), (l < 0).mean()))

    G = {}; NV = sum(p["verts"] for p in P); MOUTHP = []
    if pair:
        for p in P:
            if p is skin: continue
            for e in (ea, eb):
                ce, re = e["sph"][0], e["sph"][1]; dd = np.linalg.norm(p["V"] - ce, axis=1)
                if p["verts"] < 0.2 * skin["verts"] and (np.percentile(dd, 90) < 1.12 * re or 0.85 * re < np.median(dd) < 1.1 * re and np.percentile(dd, 90) < 1.4 * re):
                    G[p["i"]] = ("eyeball", "on the eye's ball (part %d's sphere)" % e["i"]); break
                if np.linalg.norm(p["sph"][0] - ce) < 0.4 * re and 1.05 * re < p["sph"][1] < 1.8 * re and p["sph"][2] < 0.08:
                    G[p["i"]] = ("lid", "a shell round the eye's ball"); break
        EYEP = {i for i, g in G.items() if g[0] == "eyeball"}
        for p in P:
            if p["i"] in G or p is skin or not (NB[p["i"]] & EYEP): continue
            if abs(float(p["c"][2]) - ZE) < 0.6 * S and np.ptp(p["V"][:, 2]) < 0.9 * S: G[p["i"]] = ("lid", "welded to the eye, at the eye line")
    SURF = {skin["i"]}; todo = [skin["i"]]
    while todo:
        for q in NB[todo.pop()]:
            if q not in SURF: SURF.add(q); todo.append(q)
    for p in P:
        if p["i"] in G: continue
        if p is skin: G[p["i"]] = ("skin", "the biggest part"); continue
        if p["verts"] < 20: G[p["i"]] = ("drop", "a speck of %d vertices" % p["verts"]); continue
        l_ = float((p["c"] - em) @ lat); f_ = float(FRONT - (p["V"] @ fw).max()); z_ = float(p["c"][2]); dims = np.sort(p["hi"] - p["lo"])[::-1]
        small = dims[0] < 0.35 * HH; twin = mirror_twin(p); one_side = side_share(p) > 0.85; loose = not NB[p["i"]]
        if small and z_ < ZE and abs(l_) > 0.3 * S and dims[2] < 0.25 * dims[0] and p["verts"] < 0.05 * NV and loose:
            G[p["i"]] = ("whisker", "small, flat, loose, below the eyes at the side"); continue
        if p["lo"][2] < Z0 + 0.04 * HH and dims[2] < 0.06 * HH and abs(l_) < 0.4 * S: G[p["i"]] = ("drop", "flat, at the bottom of the neck (a cap)"); continue
        if twin and ZE < z_ < ZE + 1.1 * S and small and p["hi"][2] < ZE + 1.4 * S: G[p["i"]] = ("brow", "mirrored, just above the eyes"); continue
        if one_side and p["hi"][2] > ZE + 0.8 * S and (NB[p["i"]] & SURF) and dims[0] > 0.12 * HH:
            G[p["i"]] = ("ear", "big, on one side, above the eyes, welded to the head"); continue
        if loose and p["hi"][2] > ZE + 0.8 * S and z_ > ZE - 0.2 * S:
            G[p["i"]] = ("hat", "a loose shell on top"); continue
        if z_ < ZE - 0.5 * S and abs(l_) < 0.6 * S and small and 0.02 * S < f_ < 1.0 * S and float((p["c"] - cen) @ fw) > 0:
            MOUTHP.append(p); G[p["i"]] = ("skin", ""); continue
        if f_ < 0.08 * S and abs(l_) < 0.8 * S and ZE - 2.2 * S < z_ < ZE:
            G[p["i"]] = ("nose", "in front, below the eyes, narrow") if dims[0] < 0.5 * S else ("muzzle", "in front, below the eyes"); continue
        G[p["i"]] = ("skin", "the rest of the head's surface")
    for p in P:
        if G[p["i"]][0] == "ear" and any(G[q][0] == "ear" and BYI[q]["verts"] > p["verts"] for q in NB[p["i"]]):
            G[p["i"]] = ("inner_ear", "welded to a bigger ear")
    for _ in range(2):
        for p in P:
            if G[p["i"]][0] != "skin" or p is skin or not NB[p["i"]] or p in MOUTHP: continue
            r_ = {G[q][0] for q in NB[p["i"]]}
            if "ear" in r_ and r_ <= {"ear", "inner_ear"}: G[p["i"]] = ("inner_ear", "welded to an ear only")
            elif r_ <= {"hat"}: G[p["i"]] = ("hat", "welded to the hat only")
    wh = [p for p in P if G[p["i"]][0] == "whisker"]
    for p in P:
        if G[p["i"]][0] == "skin" and p is not skin and p not in MOUTHP and p["c"][2] < ZE and abs(float((p["c"] - em) @ lat)) > 0.3 * S and \
                sum(1 for q in wh if 0.7 < p["verts"] / q["verts"] < 1.4) >= 3:
            G[p["i"]] = ("whisker", "the size of the other whiskers")
    if MOUTHP:
        def light(p): h_, s_, v_ = hsv(p.get("col")); return p.get("col") is not None and v_ > 0.7 and s_ < 0.25
        def red(p): h_, s_, v_ = hsv(p.get("col")); return p.get("col") is not None and s_ > 0.3 and (h_ < 0.06 or h_ > 0.88)
        def deep(p): return float(np.ptp(p["V"] @ fw)), float(np.ptp(p["V"] @ lat))
        tg = [p for p in MOUTHP if red(p)]
        if not tg:
            dp = max(MOUTHP, key=lambda p: deep(p)[0])
            if deep(dp)[0] > 0.45 * deep(dp)[1]: tg = [dp]
        for p in MOUTHP:
            if p in tg: G[p["i"]] = ("tongue", "in the mouth, the deepest part there"); continue
            up = (p["c"][2] > max(q["hi"][2] for q in tg) - 0.02 * S) if tg else True
            G[p["i"]] = ("teeth_up" if up else "teeth_lo", "in the mouth, " + ("above the tongue" if up else "below the tongue's top"))
        if not tg:
            rows = sorted(MOUTHP, key=lambda p: -p["c"][2])
            for p in rows[1:]:
                if p["c"][2] < rows[0]["lo"][2]: G[p["i"]] = ("teeth_lo", "in the mouth, below the upper row")
    # pieces of their own: only loose parts (a welded part cut out would leave a hole)
    own = sorted({G[p["i"]][0] for p in P if G[p["i"]][0] in ("hat", "tongue", "brow") and not NB[p["i"]]})
    return dict(guess=G, welded=NB, own=own, eyes=(ea["i"], eb["i"]) if pair else None,
                frame=dict(height=HH, z0=Z0, eye_line=ZE, eye_spacing=S, forward=fw.tolist(), lateral=lat.tolist(), eye_mid=em.tolist()),
                spheres={p["i"]: (p["sph"][0].tolist(), p["sph"][1], p["sph"][2]) for p in P})
