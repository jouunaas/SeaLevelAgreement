"""The founder: the owner's segmented Tripo export -> a rigged, face-capable game character (headless Blender 5.1).

    blender --factory-startup -b --python-exit-code 1 -P Tools/CharacterForge/forge_founder.py [-- --out <fbx>] [--nosave]

Reads   Founder_Character.fbx (project root; never written: the source export stays intact)
Writes  ArtSource/Blender/Founder.blend                 the editable rig (Z-up, metres, rest = the export's own T-pose)
        Assets/SLA/Art/Characters/Founder.fbx           one skinned mesh, one armature (Unity: Generic, blendshapes)
        Assets/SLA/Art/Characters/Founder.rig.json      manifest: bones, sockets, shapes, eye/lid/mouth numbers

Pipeline (Docs/FOUNDER.md): MokkiWeekend's Character Creator (CharacterWork/Creator/py): head_rig.py's geodesic jaw
share and lids turned over the eye about a line through its centre; body_rig.py's bone-heat skin (ARMATURE_AUTO) with
the nearest joint for anything left unweighted; char_export.py's FBX settings (rest rig only, no animation: the
runtime animates). The Tripo export is the owner's own mesh, used as supplied (AGENTS.md exception, 2026-12-03); every
material is flat or procedural, and the eye shells, both lid caps and the tongue's placement are rebuilt here.
"""
import json
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import founder_lib as L  # noqa: E402

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "Founder_Character.fbx")
OUT_DIR = os.path.join(ROOT, "Assets", "SLA", "Art", "Characters")
BLEND = os.path.join(ROOT, "ArtSource", "Blender", "Founder.blend")
RES_DIR = os.path.join(ROOT, "Assets", "SLA", "Resources", "SLA", "Characters")   # the manifest the runtime reads
EYE_HEIGHT = 1.62          # Player.Eye: the first-person camera; the founder's eyes sit exactly there
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT_FBX = os.path.join(OUT_DIR, "Founder.fbx") if "--out" not in args else args[args.index("--out") + 1]
NO_SAVE = "--nosave" in args
if "--blend" in args:
    BLEND = args[args.index("--blend") + 1]
SEAM = 0.15                # the closed lips meet this far down from the upper lip (the lower jaw does the rest)
# (2026-12-03, the Character Creator's Face tab: Docs/CREATOR_PORT.md slice 3) `--face <json>`: the owner's face markers and
# tuning, each optional (absent: the forge's own fit, as before). The file is a body profile.json (its "face" block) or the
# block itself. Places are in the forge's final frame (Blender axes, metres, after the scale: the Creator body's frame).
#   eyes.<R|L>: centre [x,y,z], r, up_edge, low_edge (deg: the open lids' edges, from straight ahead, + up)
#   jaw: hinge [x,y,z], chin [x,y,z] (the Jaw joint's head and tail)
#   jaw_weights: start (0.35), width (0.30) of the jaw's share between the lips, neck_fade (0.55 mouth widths)
#   seam (0.15): where the closed lips meet, from the upper lip;  shapes: {shape name: strength (1)}
FACE = {}
if "--face" in args:
    with open(args[args.index("--face") + 1], encoding="utf-8") as _f:
        FACE = json.load(_f)
    FACE = FACE.get("face", FACE) if isinstance(FACE, dict) else {}
    SEAM = float(FACE.get("seam", SEAM))



AUTO = {"eyes": {}, "jaw": {}}   # the forge's own fit, before the markers (`--face-auto <json>`: the Face tab's defaults)


def face_vec(v):
    return Vector([float(c) for c in v]) if isinstance(v, (list, tuple)) and len(v) == 3 else None


def log(*a):
    print("FOUNDER", *a)


# ================================================================================================= materials (sRGB)
MAT = {
    "FND_Skin": ((0.58, 0.86, 0.72), 0.62),        # mint, soft matte (tinted per player)
    "FND_Polo": ((0.13, 0.19, 0.36), 0.78),        # navy knit (tinted per player)
    "FND_Button": ((0.86, 0.86, 0.82), 0.5),
    "FND_Shorts": ((0.20, 0.21, 0.23), 0.8),       # charcoal
    "FND_Clog": ((0.90, 0.86, 0.74), 0.45),        # cream rubber
    "FND_Headset": ((0.98, 0.47, 0.12), 0.45),     # orange plastic
    "FND_HeadsetDark": ((0.10, 0.10, 0.11), 0.6),  # mic boom and foam
    "FND_Mouth": ((0.30, 0.07, 0.08), 0.7),
    "FND_Tooth": ((0.96, 0.95, 0.90), 0.35),
    "FND_Tongue": ((0.80, 0.33, 0.36), 0.55),
    "FND_EyeWhite": ((0.95, 0.95, 0.93), 0.15),
    "FND_Iris": ((0.05, 0.27, 0.29), 0.15),        # dark teal
    "FND_Pupil": ((0.02, 0.03, 0.03), 0.1),
    "FND_Reel": ((0.98, 0.47, 0.12), 0.45),
    "FND_Clip": ((0.25, 0.26, 0.27), 0.4),
    "FND_Card": ((0.95, 0.95, 0.93), 0.5),
    "FND_CardFace": ((0.95, 0.95, 0.93), 0.5),     # the printed face: Unity draws the persona on it (UV 0..1)
    "FND_Brow": ((0.20, 0.15, 0.13), 0.7),         # (2026-12-03) the brows: tinted per player (a deep shade of the skin)
    "FND_Gum": ((0.80, 0.38, 0.42), 0.45),         # (2026-12-03) the gum the tooth grows from
}


def M(name):
    c, rough = MAT[name]
    return L.mat_srgb(name, c, rough)


# ================================================================================================= load
def load():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    assert os.path.isfile(SRC), "missing input: " + SRC
    st = os.stat(SRC)
    bpy.ops.import_scene.fbx(filepath=SRC)
    assert os.stat(SRC).st_mtime == st.st_mtime
    P = {}
    for o in list(bpy.data.objects):
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)
            continue
        o.data.transform(o.matrix_world)
        o.matrix_world = Matrix.Identity(4)
        P[int(o.name.split("_")[-1])] = o
    log("parts", sorted(P))
    return P


def centroid(o, idx=None):
    vs = o.data.vertices
    idx = range(len(vs)) if idx is None else idx
    s = Vector()
    n = 0
    for i in idx:
        s += vs[i].co
        n += 1
    return s / max(n, 1)


def check_map(P):
    """The part map from the rainbow sheet, checked against the geometry (Docs/FOUNDER.md "Part map")."""
    def c(n):
        return centroid(P[n])
    assert c(2).z > 0.75 and abs(c(2).x) < 0.05, "p2 head"
    assert c(36).z < 0.1 and c(36).x < 0 and c(42).z < 0.1 and c(42).x > 0, "shoes"
    assert c(11).x < -0.3 and c(12).x > 0.3, "arms (right = -X)"
    assert c(6).x < 0 and c(13).x > 0 and c(6).z < 0.35, "legs"
    assert 0.4 < c(38).z < 0.7, "polo"
    assert c(3).z > 0.9, "headband"
    assert c(23).z < 0.42 and c(23).y < -0.1, "card at the hip, front"
    assert c(25).y > -0.02, "tongue (Tripo left it inside the skull)"
    for n in (19, 16, 7, 5):
        assert c(n).z > 0.8 and c(n).y < -0.04, "eye shell %d" % n
    log("part map checked against geometry")


# ================================================================================================= eyes
def eye_frames(P):
    """Fit each eye's three shells to one sphere; the forward axis points at the visible band (levelled)."""
    eyes = {}
    me28 = P[28].data
    cap28 = [c for c in L.components(me28) if centroid(P[28], c).z > 0.7][0]
    spec = {"R": dict(top=(P[19], None), band=(P[16], None), low=(P[28], cap28)),
            "L": dict(top=(P[7], "top"), band=(P[5], None), low=(P[7], "low"))}
    for side, s in spec.items():
        pts = {}
        for k, (o, sel) in s.items():
            idx = list(range(len(o.data.vertices)))
            if sel in ("top", "low"):
                comps = sorted(L.components(o.data), key=lambda cc: centroid(o, cc).z)
                idx = comps[-1] if sel == "top" else comps[0]
            elif sel is not None:
                idx = sel
            pts[k] = [o.data.vertices[i].co.copy() for i in idx]
        allp = pts["top"] + pts["band"] + pts["low"]
        c, r = L.fit_sphere([tuple(p) for p in allp])
        f = Vector((0, -1, 0))      # straight ahead (the two spheres intersect, so the bands' centroids lean)
        u = Vector((0, 0, 1))
        lat = f.cross(u).normalized()

        def theta(p):
            d = p - c
            return math.degrees(math.atan2(d.dot(u), d.dot(f)))

        def front(p):
            d = (p - c).normalized()
            return abs(d.dot(lat)) < 0.35 and d.dot(f) > 0
        tu = min(theta(p) for p in pts["top"] if front(p))
        tl = max(theta(p) for p in pts["low"] if front(p))
        eyes[side] = dict(c=c, r=r, f=f, u=u, lat=lat, up_edge=tu, low_edge=tl)
        log("eye", side, "centre", tuple(round(v, 4) for v in c), "r", round(r, 4), "fwd", tuple(round(v, 3) for v in f),
            "upper lid edge", round(tu, 1), "lower lid edge", round(tl, 1))
    for o in (P[19], P[16], P[7], P[5]):
        bpy.data.objects.remove(o, do_unlink=True)
    bm = bmesh.new()
    bm.from_mesh(me28)
    bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[bm.verts[i] for i in cap28], context="VERTS")
    bm.to_mesh(me28)
    bm.free()
    return eyes


def sphere_point(e, theta, phi, R):
    t, p = math.radians(theta), math.radians(phi)
    return e["c"] + (e["f"] * (math.cos(p) * math.cos(t)) + e["u"] * (math.cos(p) * math.sin(t)) + e["lat"] * math.sin(p)) * R


def build_eyeball(name, e):
    """A UV sphere with its pole on the forward axis: rings exactly at the pupil and iris edges (crisp materials)."""
    R = e["r"] * 0.985
    rings = [0, 6, 11, 15, 20, 26, 32, 37, 45, 58, 72, 86, 100, 115, 130, 145, 160, 172, 180]
    seg = 40
    f, u, lat = e["f"], e["u"], e["lat"]
    verts, faces, fm = [], [], []
    for a in rings:
        ar = math.radians(a)
        for s in range(seg):
            b = 2 * math.pi * s / seg
            d = f * math.cos(ar) + (u * math.cos(b) + lat * math.sin(b)) * math.sin(ar)
            verts.append(e["c"] + d * R)
    for i in range(len(rings) - 1):
        mid = (rings[i] + rings[i + 1]) / 2
        mi = 2 if mid < 15 else 1 if mid < 37 else 0
        for s in range(seg):
            a0, a1 = i * seg + s, i * seg + (s + 1) % seg
            b0, b1 = a0 + seg, a1 + seg
            faces.append((a0, b0, b1, a1))
            fm.append(mi)
    o = L.mesh_object(name, verts, faces, [M("FND_EyeWhite"), M("FND_Iris"), M("FND_Pupil")], fm)
    weld(o, 1e-6)
    return o


def build_lid(name, e, upper):
    """A skin shell over the eye: theta from the lid edge round over the top (upper) or under (lower) to the back,
    phi -90..90 (its two lateral poles lie on the lid's turning axis, so turning it never opens a gap there).
    A rounded bead on the edge; a soft crease on the upper lid ('sculpted lids')."""
    r = e["r"]
    ri, ro = r * 1.006, r * 1.05
    edge = e["up_edge"] if upper else e["low_edge"]
    sgn = 1 if upper else -1
    span = 215 if upper else 190
    th = [edge + sgn * x for x in np.linspace(0, span, 40)]
    phis = np.linspace(-90, 90, 25)
    rows = []        # (theta, radius) profile: outer surface far -> edge, bead, inner surface edge -> far
    for t in reversed(th[1:]):
        x = (t - (edge + sgn * 40)) / 7.0
        crease = 0.016 * r * math.exp(-x * x) if upper else 0.0
        rows.append((t, ro - crease))
    bead = r * 0.022
    rows += [(edge + sgn * 1.5, ro - 0.1 * (ro - ri)), (edge - sgn * math.degrees(bead / r), (ro + ri) / 2),
             (edge + sgn * 1.5, ri + 0.1 * (ro - ri))]
    rows += [(t, ri) for t in th[1:]]
    verts = []
    for (t, R) in rows:
        for p in phis:
            verts.append(sphere_point(e, t, p, R))
    n = len(phis)
    faces = []
    for i in range(len(rows) - 1):
        for j in range(n - 1):
            a, b = i * n + j, i * n + j + 1
            c_, d = a + n, b + n
            faces.append((a, b, d, c_) if upper else (a, c_, d, b))
    o = L.mesh_object(name, verts, faces, [M("FND_Skin")], [0] * len(faces))
    weld(o, r * 1e-4)
    if upper:
        lash_mask(o, e, edge, outward=1 if name.endswith("R") else -1)
    return o


def lash_mask(o, e, edge, outward):
    """(2026-12-03) A float 'fnd_lash' per vertex of an upper lid: 1 on its edge (the bead and just above it), a little
    wider towards the outer corner, gone towards the lid's turning poles. Becomes vertex colour g (masks())."""
    me = o.data
    a = me.attributes.new("fnd_lash", "FLOAT", "POINT")
    vals = []
    for v in me.vertices:
        d = (v.co - e["c"]).normalized()
        th = math.degrees(math.atan2(d.dot(e["u"]), d.dot(e["f"])))
        dt = ((th - edge + 180.0) % 360.0) - 180.0                  # degrees above the edge (the bead's tip is just below)
        ph = math.degrees(math.asin(max(-1.0, min(1.0, d.dot(e["lat"])))))
        out = max(0.0, min(1.0, outward * ph / 70.0))
        width = 3.0 + 4.0 * out
        w = 1.0 - L.smoothstep((dt - 0.45 * width) / (0.55 * width))
        w *= 1.0 - L.smoothstep((abs(ph) - 62.0) / 22.0)
        vals.append(max(0.0, min(1.0, w)) if dt > -12.0 else 0.0)
    a.data.foreach_set("value", vals)


# ---- (2026-12-03) the brows: a tapered strip over each eye, on a shell just outside the upper lid (radius 1.10 r about
# the eye's centre; the lid's outer surface is 1.05 r), so a lid turning about the same centre can never cut into it.
# The curve is drawn in the eye's own frame (h: towards the outer side, v: up, both in shell radii) and laid on the
# shell. The face sits so high on this head that the forehead is under every hat's hem: the brows live on the eye.
BROW_CP = [(-0.30, 0.74), (0.0, 0.80), (0.28, 0.81), (0.50, 0.75), (0.66, 0.58)]   # inner end -> outer tail
BROW_R = 1.10
BROW_UP, BROW_DOWN = 20.0, 10.0    # degrees about the eye's centre: browInnerUp + browOuterUp at 1 raise it 1.25 x 20
BROWS = {}                          # side -> what the shapes and the manifest need


def brow_wi(t):
    return 1.0 - 0.75 * t           # browInnerUp: the inner end most (with browOuterUp the two sum to 1.25 everywhere)


def brow_wo(t):
    return 0.25 + 0.75 * t          # browOuterUp


def brow_wd(t):
    return 1.0 - 0.45 * t           # browDown: the inner end most (a frown)


def catmull(pts, t):
    n = len(pts) - 1
    x = min(max(t, 0.0), 1.0) * n
    i = min(int(x), n - 1)
    u = x - i
    p0, p1, p2, p3 = pts[max(i - 1, 0)], pts[i], pts[i + 1], pts[min(i + 2, n)]
    return tuple(0.5 * (2 * p1[k] + (-p0[k] + p2[k]) * u + (2 * p0[k] - 5 * p1[k] + 4 * p2[k] - p3[k]) * u * u
                        + (-p0[k] + 3 * p1[k] - 3 * p2[k] + p3[k]) * u ** 3) for k in range(2))


def build_brow(side, e):
    """One brow (FND_Brow, rigid on Head; its shapes turn it about the eye's centre). Returns the object."""
    rs = e["r"] / 0.11
    Rb = e["r"] * BROW_R
    c, f, u = e["c"], e["f"], e["u"]
    out = -e["lat"] if side == "L" else e["lat"]           # (lat is -X: the character's left eye's outer side is +X)
    fb = FACE.get("brows") or {}
    lift, length, thick, tilt = (float(fb.get(k, d)) for k, d in (("lift", 0.0), ("length", 1.0), ("thickness", 1.0), ("tilt", 0.0)))

    def dirn(t):
        h, v = catmull(BROW_CP, t)
        h = (h - 0.22) * length + 0.22                     # longer or shorter about the middle
        v += lift - tilt * (t - 0.4)                       # + tilt: the outer tail lower
        return (out * h + u * v + f * math.sqrt(max(0.03, 1 - h * h - v * v))).normalized()
    NS, K = 30, 12
    verts, ts, rings = [], [], []
    for k in range(NS + 1):
        t = k / NS
        d = dirn(t)
        T = (dirn(min(1.0, t + 0.01)) - dirn(max(0.0, t - 0.01))).normalized()
        b = d.cross(T).normalized()
        if b.dot(u) < 0:
            b = -b
        w = 0.0160 * rs * thick * (0.55 + 0.45 * math.sin(math.pi * 0.5 * min(1.0, t / 0.3))) * (1 - 0.65 * L.smoothstep((t - 0.35) / 0.65))
        th = max(0.0022 * rs, 0.42 * w)
        Pc = c + d * Rb + d * (0.3 * th)
        ring = []
        for a in range(K):
            ang = 2 * math.pi * a / K
            ring.append(len(verts))
            verts.append(Pc + b * (math.cos(ang) * w / 2) + d * (math.sin(ang) * th / 2))
            ts.append(t)
        rings.append((ring, Pc, T, w, b))
    faces = []
    for k in range(NS):
        r0, r1 = rings[k][0], rings[k + 1][0]
        for a in range(K):
            faces.append((r0[a], r0[(a + 1) % K], r1[(a + 1) % K], r1[a]))
    for k, sg in ((0, -1.0), (NS, 1.0)):                   # rounded ends
        ring, Pc, T, w, b = rings[k]
        tip = len(verts)
        verts.append(Pc + T * (sg * w * 0.45))
        ts.append(k / NS)
        for a in range(K):
            faces.append((ring[a], ring[(a + 1) % K], tip))
    o = L.mesh_object("Brow" + side, verts, faces, [M("FND_Brow")], [0] * len(faces))
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(o.data)
    bm.free()

    def theta(p):
        d = p - c
        return math.degrees(math.atan2(d.dot(u), d.dot(f)))
    low = []
    for t in (0.0, 0.5, 1.0):
        ring, Pc, T, w, b = rings[round(t * NS)]
        low.append(round(theta(Pc - b * (w / 2)), 2))
    BROWS[side] = dict(c=c, lat=e["lat"], out=out, t=ts, low=low)
    log("brow", side, "on the shell %.2f r, lower edge at %s deg (the open upper lid's edge %.1f)" % (BROW_R, low, e["up_edge"]))
    return o


def build_gum(tooth):
    """(2026-12-03) A rounded gum ridge over the tooth's root, behind its front: the tooth grows out of it instead of
    floating in the mouth. Moves with the tooth in every shape (tagged as the tooth)."""
    xs = [v.co.x for v in tooth.data.vertices]
    ys = [v.co.y for v in tooth.data.vertices]
    zs = [v.co.z for v in tooth.data.vertices]
    x0, x1, y0, y1, z0, z1 = min(xs), max(xs), min(ys), max(ys), min(zs), max(zs)
    c = Vector(((x0 + x1) / 2, y0 + 0.70 * (y1 - y0), z1 - 0.06 * (z1 - z0)))
    hx, hy, hz = 0.64 * (x1 - x0), 0.42 * (y1 - y0), 0.17 * (z1 - z0)
    verts, faces = [], []
    nu, nv = 20, 10
    for j in range(nv + 1):
        a = math.pi * j / nv - math.pi / 2
        for i in range(nu):
            b = 2 * math.pi * i / nu
            verts.append(c + Vector((math.cos(a) * math.cos(b) * hx, math.cos(a) * math.sin(b) * hy, math.sin(a) * hz)))
    for j in range(nv):
        for i in range(nu):
            a0, a1 = j * nu + i, j * nu + (i + 1) % nu
            faces.append((a0, a1, a1 + nu, a0 + nu))
    o = L.mesh_object("Gum", verts, faces, [M("FND_Gum")], [0] * len(faces))
    weld(o, 1e-6)
    log("gum over the tooth's root: centre", tuple(round(v, 4) for v in c), "size %.3f x %.3f x %.3f m" % (2 * hx, 2 * hy, 2 * hz))
    return o


def corner_relax(me, corners, cav, reach=0.035, thr=0.0008):
    """(2026-12-03) The mouth corners' pits out: the source's creased left corner, pulled in by the close, left a pit
    3.3 mm below its neighbours (the right corner 0.6 mm), a dent in close-ups. Skin within `reach` of a corner that
    sits more than `thr` inside its skin neighbours' average moves out along its normal, a little each pass."""
    n = len(me.vertices)
    cav = set(cav)
    E = np.array([e.vertices[:] for e in me.edges])
    E = E[[a not in cav and b not in cav for a, b in E]]
    deg = np.bincount(E.ravel(), minlength=n).astype(float)
    P = np.empty(n * 3); me.vertices.foreach_get("co", P); P = P.reshape(-1, 3)
    C = np.array([me.vertices[i].co[:] for i in corners])
    near = np.min(np.linalg.norm(P[:, None, :] - C[None, :, :], axis=2), axis=1) < reach
    region = near & (deg > 0)
    region[list(cav)] = False

    def pits():
        me.vertices.foreach_set("co", P.reshape(-1))
        me.update()
        N = np.empty(n * 3); me.vertices.foreach_get("normal", N); N = N.reshape(-1, 3)
        acc = np.zeros((n, 3))
        np.add.at(acc, E[:, 0], P[E[:, 1]]); np.add.at(acc, E[:, 1], P[E[:, 0]])
        lap = acc / np.maximum(deg, 1)[:, None] - P
        return (lap * N).sum(1), N
    d0, _ = pits()
    w0 = [float(d0[region & (np.linalg.norm(P - C[k], axis=1) < reach)].max()) for k in range(len(corners))]
    for _ in range(40):
        d, N = pits()
        mv = region & (d > thr)
        if not mv.any():
            break
        P[mv] += N[mv] * (0.5 * (d[mv] - thr))[:, None]
    d1, _ = pits()
    w1 = [float(d1[region & (np.linalg.norm(P - C[k], axis=1) < reach)].max()) for k in range(len(corners))]
    log("mouth corners: worst pit %s mm -> %s mm" % ([round(x * 1000, 2) for x in w0], [round(x * 1000, 2) for x in w1]))


def weld(o, d):
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=d)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(o.data)
    bm.free()


# ================================================================================================= scale
def scale_all(eyes):
    ez = (eyes["L"]["c"].z + eyes["R"]["c"].z) / 2
    s = EYE_HEIGHT / ez
    S = Matrix.Scale(s, 4)
    for o in bpy.data.objects:
        if o.type == "MESH":
            o.data.transform(S)
    for e in eyes.values():
        e["c"] = e["c"] * s
        e["r"] *= s
    top = max(v.co.z for o in bpy.data.objects if o.type == "MESH" for v in o.data.vertices)
    log("scale", round(s, 4), "eye height", EYE_HEIGHT, "height", round(top, 3))
    return s


def tuck_neck(head, polo):
    """A local repair: in the export the neck skin crosses the polo's collar all round (a ragged mint fringe at the
    collar, worse when the head turns). Around the neck's own axis, every neck vertex near the collar moves in until it
    is 8 mm inside the collar's inner radius at its angle and height."""
    loops = L.boundary_loops(head.data)
    neck = min(loops, key=lambda lp: sum(head.data.vertices[i].co.z for i in lp) / len(lp))
    ax = sum((head.data.vertices[i].co for i in neck), Vector()) / len(neck)
    pv = [v.co.copy() for v in polo.data.vertices]
    top = max(p.z for p in pv if (Vector((p.x, p.y, 0)) - Vector((ax.x, ax.y, 0))).length < 0.35)
    band = [p for p in pv if p.z > ax.z - 0.06 and (Vector((p.x - ax.x, p.y - ax.y, 0))).length < 0.3]
    moved = 0
    for v in head.data.vertices:
        if v.co.z > top + 0.02:
            continue
        h = Vector((v.co.x - ax.x, v.co.y - ax.y, 0))
        if h.length < 1e-6:
            continue
        ang = math.atan2(h.y, h.x)
        near = [p for p in band if abs(p.z - v.co.z) < 0.025 and abs(math.remainder(math.atan2(p.y - ax.y, p.x - ax.x) - ang, 2 * math.pi)) < 0.3]
        if not near:
            continue
        rin = min((Vector((p.x - ax.x, p.y - ax.y, 0))).length for p in near)
        want = rin - 0.008
        if h.length > want:
            k = want / h.length
            v.co.x, v.co.y = ax.x + h.x * k, ax.y + h.y * k
            moved += 1
    log("neck tucked inside the collar: %d vertices (collar top z %.3f, neck axis %.3f, %.3f)" % (moved, top, ax.x, ax.y))


# ================================================================================================= mouth
def mouth_setup(head, cavity, tooth_drop, tongue_src):
    """Weld the cavity (p9) to the face at their shared lip loop; one upper tooth (the one on the face's midline).
    Tripo's tongue is an open sheet left inside the skull, 10 cm behind the mouth: it is replaced by a closed one
    built in close_mouth()."""
    L.set_material(head, M("FND_Skin"))
    L.set_material(cavity, M("FND_Mouth"))
    for o in (head, cavity):
        # one simple (shape-keeping) subdivision: the export is ~7.5k triangles in all, too coarse round the mouth for
        # the lips to close and smile smoothly; the shared lip loop gets identical midpoints on both sides
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=1, use_grid_fill=True)
        bm.to_mesh(o.data)
        bm.free()
    loops = L.boundary_loops(head.data)
    loops.sort(key=lambda lp: -sum(head.data.vertices[i].co.z for i in lp) / len(lp))
    lip = [head.data.vertices[i].co.copy() for i in loops[0]]          # the higher loop is the mouth, the lower the neck
    neck = [head.data.vertices[i].co.copy() for i in loops[-1]]
    bpy.data.objects.remove(tooth_drop, do_unlink=True)
    bpy.data.objects.remove(tongue_src, do_unlink=True)
    head = L.join([head, cavity], "HeadSkin")
    weld(head, 1e-5)
    tree = L.nearest_tree([v.co for v in head.data.vertices])
    lip_idx = [tree.find(p)[1] for p in lip]
    neck_idx = [tree.find(p)[1] for p in neck]
    assert len(set(lip_idx)) == len(lip_idx), "lip loop welded"
    m = sum(lip, Vector()) / len(lip)
    W = max(p.x for p in lip) - min(p.x for p in lip)
    log("mouth centre", tuple(round(v, 3) for v in m), "width", round(W, 3), "lip loop", len(lip_idx), "neck loop", len(neck_idx))
    return head, lip_idx, neck_idx, m, W


def lip_arcs(me, lip_idx):
    co = [me.vertices[i].co for i in lip_idx]
    n = len(co)
    a = min(range(n), key=lambda i: co[i].x)
    b = max(range(n), key=lambda i: co[i].x)

    def walk(i, j):
        out = [i]
        while i != j:
            i = (i + 1) % n
            out.append(i)
        return out
    arc1, arc2 = walk(a, b), walk(b, a)
    z1 = sum(co[i].z for i in arc1) / len(arc1)
    z2 = sum(co[i].z for i in arc2) / len(arc2)
    up, lo = (arc1, arc2) if z1 > z2 else (arc2, arc1)
    U = sorted([lip_idx[i] for i in up], key=lambda v: me.vertices[v].co.x)
    Lo = sorted([lip_idx[i] for i in lo], key=lambda v: me.vertices[v].co.x)
    return U, Lo, lip_idx[a], lip_idx[b]


def interp_pts(pts, x):
    """pts: list of Vectors sorted by x; piecewise-linear by x."""
    if x <= pts[0].x:
        return pts[0].copy()
    if x >= pts[-1].x:
        return pts[-1].copy()
    for i in range(len(pts) - 1):
        if pts[i].x <= x <= pts[i + 1].x:
            t = (x - pts[i].x) / max(pts[i + 1].x - pts[i].x, 1e-9)
            return pts[i].lerp(pts[i + 1], t)
    return pts[-1].copy()


def jaw_share(me, U, Lo, cl, cr, W, dn):
    """MokkiWeekend head_rig: share = d_up/(d_up+d_lo) through smoothstep((raw-0.35)/0.30). The bean has no chin
    line, so the share also fades out towards the neck loop (inside the collar the neck never follows the jaw)."""
    jw = FACE.get("jaw_weights") or {}
    jw_start, jw_width, jw_neck = float(jw.get("start", 0.35)), max(float(jw.get("width", 0.30)), 1e-3), max(float(jw.get("neck_fade", 0.55)), 1e-3)
    adj = L.edge_graph(me)
    du = L.geo(adj, [v for v in U if v not in (cl, cr)])
    dl = L.geo(adj, [v for v in Lo if v not in (cl, cr)])
    share = []
    for i in range(len(me.vertices)):
        if math.isinf(du[i]) or math.isinf(dl[i]):
            share.append(0.0)
            continue
        raw = du[i] / max(du[i] + dl[i], 1e-9)
        s = L.smoothstep((raw - jw_start) / jw_width)
        s *= L.smoothstep(dn[i] / (jw_neck * W))
        share.append(s)
    for v in U:
        share[v] = 0.0
    for v in Lo:
        share[v] = 1.0
    share[cl] = share[cr] = 0.5
    return share, du, dl


def close_mouth(head, lip_idx, neck_idx, W, tooth):
    """The export's open mouth is a modelling pose: the closed, relaxed mouth becomes the basis.

    Both lips move (vertically) to a seam SEAM of the way down from the upper lip; the face around follows with
    geodesic falloff and nothing moves at the neck loop. Every moved skin vertex then slides back onto the original
    face surface (the face curves: a lower lip moved straight up would stand in front of the upper one), so the closed
    lips sit flush with a thin recessed slit between them. The cavity is pushed behind the skin. The tooth sits on the
    lips at the seam, hanging over the lower lip; a closed tongue lies on the cavity floor (rigid on Tongue).
    Returns the open positions (the 'mouthOpenModel' shape), the jaw share, the arcs and the tooth's shift."""
    from mathutils.bvhtree import BVHTree
    me = head.data
    U, Lo, cl, cr = lip_arcs(me, lip_idx)
    Upts = [me.vertices[v].co.copy() for v in U]
    Lpts = [me.vertices[v].co.copy() for v in Lo]
    adj = L.edge_graph(me)
    dn = L.geo(adj, neck_idx)
    share, du, dl = jaw_share(me, U, Lo, cl, cr, W, dn)
    cav = cavity_vertices(me)
    # the face surface (skin faces only, open pose): depth y at (x, z), across the mouth hole by the lips' own depth
    skin_faces = [p for p in me.polygons if p.material_index == 0]
    vco = [v.co.copy() for v in me.vertices]
    tree = BVHTree.FromPolygons(vco, [list(p.vertices) for p in skin_faces])
    ymid = sum(p.y for p in Upts + Lpts) / (len(Upts) + len(Lpts))

    def surf_y(x, z):
        hit = tree.ray_cast(Vector((x, ymid - 1.0, z)), Vector((0, 1, 0)), 2.0)
        u, lo = interp_pts(Upts, x), interp_pts(Lpts, x)
        if hit[0] is not None and hit[0].y < ymid + 0.25 * W:
            return hit[0].y
        t = 0.0 if abs(u.z - lo.z) < 1e-6 else min(1.0, max(0.0, (u.z - z) / (u.z - lo.z)))
        return u.y + (lo.y - u.y) * t
    xmin, xmax = me.vertices[cl].co.x, me.vertices[cr].co.x
    slit = 0.0016          # half the closed lips' dark slit (m)

    def seam_z(x):
        u, lo = interp_pts(Upts, x), interp_pts(Lpts, x)
        return u.z + (lo.z - u.z) * SEAM
    opened = [v.co.copy() for v in me.vertices]
    n = len(me.vertices)
    # a harmonic vertical displacement: the lips pinned to the seam, the neck loop and the face beyond the mouth's
    # reach pinned still, everything between relaxed over the mesh (no shear folds under the corners)
    fixed = np.zeros(n, dtype=bool)
    dz = np.zeros(n)
    for v in U:
        x = me.vertices[v].co.x
        dz[v], fixed[v] = (seam_z(x) + slit) - me.vertices[v].co.z, True
    for v in Lo:
        x = me.vertices[v].co.x
        dz[v], fixed[v] = (seam_z(x) - slit) - me.vertices[v].co.z, True
    for v in (cl, cr):
        dz[v] = 0.0
    for v in neck_idx:
        fixed[v], dz[v] = True, 0.0
    for i in range(n):
        if not fixed[i] and ((du[i] > 0.42 * W and share[i] < 0.5) or dl[i] > 1.25 * W or math.isinf(du[i])):
            fixed[i], dz[i] = True, 0.0
    E = np.array([e.vertices[:] for e in me.edges])
    deg = np.bincount(E.ravel(), minlength=n).astype(float)
    free = ~fixed
    for _ in range(1500):
        acc = np.zeros(n)
        np.add.at(acc, E[:, 0], dz[E[:, 1]])
        np.add.at(acc, E[:, 1], dz[E[:, 0]])
        dz[free] = acc[free] / np.maximum(deg[free], 1)
    gl = L.geo(adj, list(lip_idx), 0.05)
    closed = []
    for i, v in enumerate(me.vertices):
        nz = v.co.z + dz[i]
        if i in cav:
            ny = max(v.co.y, surf_y(v.co.x, nz) + 0.004 + 0.3 * (v.co.y - surf_y(v.co.x, v.co.z)))
        else:
            off = v.co.y - surf_y(v.co.x, v.co.z)
            w = L.smoothstep(abs(dz[i]) / 0.008)          # what moved slides onto the face surface
            ny = v.co.y + w * ((surf_y(v.co.x, nz) + off) - v.co.y)
            if gl[i] < 0.012:                              # the slit's recess: the lips roll in a little
                ny += 0.0028 * (1 - gl[i] / 0.012)
        closed.append(Vector((v.co.x, ny, nz)))
    # The slide onto the face is a front-on projection: where the face curves under towards the chin it folds the skin
    # (2026-12-03: spikes up to 5 cm from their neighbours, jagged self-shadows under the mouth in game; Workbench review
    # renders have no shadows and hid it). Relax what moved, volume-keeping (Taubin), with the lips, their recess, the
    # cavity and the neck loop pinned.
    C = np.array([c[:] for c in closed])
    moved = np.linalg.norm(C - np.array([v.co[:] for v in me.vertices]), axis=1) > 3e-4
    pinned = np.zeros(n, dtype=bool)
    pinned[list(U) + list(Lo) + [cl, cr] + list(neck_idx)] = True
    cav_set = set(cav)
    for i in range(n):
        if i in cav_set or gl[i] < 0.012:
            pinned[i] = True
    relax = moved & ~pinned

    def umbrella(X):
        acc = np.zeros_like(X)
        np.add.at(acc, E[:, 0], X[E[:, 1]])
        np.add.at(acc, E[:, 1], X[E[:, 0]])
        return acc / np.maximum(deg, 1)[:, None] - X

    def rough(X):
        return np.linalg.norm(umbrella(X)[relax], axis=1).max() if relax.any() else 0.0
    r0 = rough(C)
    for _ in range(30):
        C[relax] += 0.5 * umbrella(C)[relax]
        C[relax] -= 0.53 * umbrella(C)[relax]
    log("chin relaxed: %d of %d moved vertices free, worst offset from neighbours %.4f -> %.4f m"
        % (relax.sum(), moved.sum(), r0, rough(C)))
    closed = [Vector(c) for c in C]
    # the jaw share, relaxed the same way (lips and far face pinned): softer corners when the jaw opens
    sh = np.array(share)
    pin = np.zeros(n, dtype=bool)
    pin[list(U) + list(Lo) + [cl, cr] + list(neck_idx)] = True
    for _ in range(40):
        acc = np.zeros(n)
        np.add.at(acc, E[:, 0], sh[E[:, 1]])
        np.add.at(acc, E[:, 1], sh[E[:, 0]])
        upd = ~pin & (sh > 0.001) | (~pin & (acc > 0))
        sh[upd] = 0.5 * sh[upd] + 0.5 * acc[upd] / np.maximum(deg[upd], 1)
    share[:] = [float(x) for x in sh]
    for i, p in enumerate(closed):
        me.vertices[i].co = p
    corner_relax(me, [cl, cr], cav)
    # the tooth: on the lips at the seam, its top tucked under the upper lip, hanging over the lower one
    tx = centroid(tooth).x
    tz0 = max(v.co.z for v in tooth.data.vertices)
    th = tz0 - min(v.co.z for v in tooth.data.vertices)
    tyf = min(v.co.y for v in tooth.data.vertices)
    target_top = seam_z(tx) + 0.30 * th
    target_front = surf_y(tx, seam_z(tx) - 0.4 * th) - 0.0035      # its face just proud of the lower lip
    tooth_shift = Vector((0, target_front - tyf, target_top - tz0))
    tooth.data.transform(Matrix.Translation(tooth_shift))
    # a closed tongue (flattened ellipsoid) on the cavity floor behind the seam
    mx = (xmin + xmax) / 2
    tc = Vector((mx, surf_y(mx, seam_z(mx)) + 0.30 * W, seam_z(mx) - 0.07 * W))
    tongue = tongue_mesh(tc, 0.34 * W, 0.30 * W, 0.075 * W)
    gap = max(interp_pts([me.vertices[v].co for v in U], x).z - interp_pts([me.vertices[v].co for v in Lo], x).z for x in np.linspace(xmin, xmax, 21))
    log("mouth closed: slit %.4f m (largest); tooth shift %s; cavity vertices %d" % (gap, tuple(round(v, 4) for v in tooth_shift), len(cav)))
    return opened, share, (U, Lo, cl, cr), tooth_shift, tongue


def cavity_vertices(me):
    """Vertices whose every face is the cavity's (material 1); the lip loop itself is shared, so it counts as skin."""
    skin = set()
    for p in me.polygons:
        if p.material_index == 0:
            skin.update(p.vertices)
    return set(range(len(me.vertices))) - skin


def tongue_mesh(c, w, d, h):
    """A rounded tongue: a squashed UV ellipsoid, a little flatter on top, with a shallow middle groove."""
    verts, faces = [], []
    nu, nv = 20, 10
    for j in range(nv + 1):
        a = math.pi * j / nv - math.pi / 2
        for i in range(nu):
            b = 2 * math.pi * i / nu
            x, y, z = math.cos(a) * math.cos(b), math.cos(a) * math.sin(b), math.sin(a)
            if z > 0:
                z *= 0.75 - 0.25 * math.exp(-(x / 0.25) ** 2)
            verts.append(c + Vector((x * w / 2, y * d / 2, z * h)))
    for j in range(nv):
        for i in range(nu):
            a0, a1 = j * nu + i, j * nu + (i + 1) % nu
            faces.append((a0, a1, a1 + nu, a0 + nu))
    o = L.mesh_object("Tongue", verts, faces, [M("FND_Tongue")], [0] * len(faces))
    weld(o, 1e-6)
    return o


# ================================================================================================= armature
def J(x, y, z, s):
    return Vector((x, y, z)) * s


def build_armature(s, eyes, mouth_c, W, P, head_obj):
    """Joint positions from the export's own geometry (original units x s). Names follow MokkiWeekend's Cast rig
    (c3_rig.py): Root/Hips/Spine/Chest/Neck/Head, UpperArm/ForeArm/Hand, Thigh/Calf/Foot, Grip.L/R; face joints after
    head_rig.py (Jaw, Tongue, Eye, lids). Character left = +X, front = -Y."""
    arm_d = bpy.data.armatures.new("FounderRig")
    arm = bpy.data.objects.new("Founder", arm_d)
    bpy.context.scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm_d.edit_bones
    B = {}

    def bone(name, h, t, parent=None, deform=True, roll_up=None):
        b = eb.new(name)
        b.head, b.tail = h, t
        if parent:
            b.parent = B[parent]
        b.use_deform = deform
        if roll_up is not None:
            b.align_roll(roll_up)
        B[name] = b
        return b

    head_top = max(v.co.z for v in head_obj.data.vertices)
    bone("Root", J(0, 0, 0, s), J(0, 0.1, 0, s), deform=False)
    bone("Hips", J(0, 0.012, 0.40, s), J(0, 0.012, 0.47, s), "Root")
    bone("Spine", J(0, 0.012, 0.47, s), J(0, 0.01, 0.56, s), "Hips")
    bone("Chest", J(0, 0.01, 0.56, s), J(0, 0.0, 0.675, s), "Spine")
    bone("Neck", J(0, -0.01, 0.675, s), J(0, -0.015, 0.735, s), "Chest")
    bone("Head", J(0, -0.015, 0.735, s), Vector((0, -0.015 * s, head_top)), "Neck")
    for side, sx in (("R", -1), ("L", 1)):
        bone("UpperArm." + side, J(sx * 0.135, 0.01, 0.655, s), J(sx * 0.27, 0.01, 0.662, s), "Chest", roll_up=Vector((0, 0, 1)))
        bone("ForeArm." + side, J(sx * 0.27, 0.01, 0.662, s), J(sx * 0.372, 0.012, 0.668, s), "UpperArm." + side, roll_up=Vector((0, 0, 1)))
        bone("Hand." + side, J(sx * 0.372, 0.012, 0.668, s), J(sx * 0.50, 0.0, 0.669, s), "ForeArm." + side, roll_up=Vector((0, 0, 1)))
        bone("Grip." + side, J(sx * 0.445, -0.03, 0.655, s), J(sx * 0.445, -0.10, 0.655, s), "Hand." + side, deform=False, roll_up=Vector((0, 0, 1)))
        bone("Thigh." + side, J(sx * 0.078, 0.012, 0.37, s), J(sx * 0.09, 0.015, 0.19, s), "Hips", roll_up=Vector((0, -1, 0)))
        bone("Calf." + side, J(sx * 0.09, 0.015, 0.19, s), J(sx * 0.103, 0.022, 0.065, s), "Thigh." + side, roll_up=Vector((0, -1, 0)))
        bone("Foot." + side, J(sx * 0.103, 0.022, 0.065, s), J(sx * 0.125, -0.12, 0.03, s), "Calf." + side, roll_up=Vector((0, 0, 1)))
    for side in ("R", "L"):
        e = eyes[side]
        bone("Eye." + side, e["c"], e["c"] + e["f"] * e["r"], "Head", roll_up=Vector((0, 0, 1)))
        bone("LidUp." + side, e["c"], e["c"] + e["f"] * e["r"] * 0.9, "Head", roll_up=Vector((0, 0, 1)))
        bone("LidLo." + side, e["c"], e["c"] + e["f"] * e["r"] * 0.8, "Head", roll_up=Vector((0, 0, 1)))
    hinge = Vector((mouth_c.x, mouth_c.y + 0.75 * W, mouth_c.z + 0.30 * W))
    chin = Vector((mouth_c.x, mouth_c.y - 0.05 * W, mouth_c.z - 0.45 * W))
    AUTO["jaw"] = {"hinge": [round(v, 5) for v in hinge], "chin": [round(v, 5) for v in chin]}
    fj = FACE.get("jaw") or {}
    hinge, chin = face_vec(fj.get("hinge")) or hinge, face_vec(fj.get("chin")) or chin
    if fj: log("jaw from the face markers: hinge", tuple(round(v, 4) for v in hinge), "chin", tuple(round(v, 4) for v in chin))
    bone("Jaw", hinge, chin, "Head", roll_up=Vector((0, 0, 1)))
    bone("Tongue", Vector((mouth_c.x, mouth_c.y + 0.45 * W, mouth_c.z - 0.15 * W)), Vector((mouth_c.x, mouth_c.y + 0.05 * W, mouth_c.z - 0.15 * W)), "Jaw", roll_up=Vector((0, 0, 1)))
    band = centroid(P[3])
    bone("Headband", band, band + Vector((0, 0, 0.06)), "Head", roll_up=Vector((0, -1, 0)))   # a hat may hide it (scale 0)
    bone("Hat", Vector((0, -0.015 * s, head_top - 0.004 * s)), Vector((0, -0.015 * s, head_top + 0.08 * s)), "Head", deform=False, roll_up=Vector((0, -1, 0)))
    bone("Mouth", mouth_c, mouth_c + Vector((0, -0.05, 0)), "Head", deform=False, roll_up=Vector((0, 0, 1)))
    em = (eyes["L"]["c"] + eyes["R"]["c"]) / 2
    bone("EyeLine", em, em + Vector((0, -0.08, 0)), "Head", deform=False, roll_up=Vector((0, 0, 1)))
    reel = centroid(P[22])
    clip = Vector((centroid(P[32]).x, centroid(P[32]).y, max(v.co.z for v in P[32].data.vertices)))
    card_lo = min(v.co.z for v in P[23].data.vertices)
    bone("BadgeReel", reel, reel + Vector((0, 0.05, 0)), "Hips", roll_up=Vector((0, 0, 1)))
    bone("Badge", clip, Vector((clip.x, clip.y, card_lo)), "BadgeReel", roll_up=Vector((0, -1, 0)))
    # (2026-12-03, secondary motion) the mic boom on a hinge at its ear cup (FounderActor springs it), and a soft belly
    # joint behind the polo's front (bounces with the steps): both on the forge's own weights, which the graft keeps
    boom = [v.co.copy() for v in P[18].data.vertices]
    far = max(boom, key=lambda p: (p - mouth_c).length)
    near_far = [p for p in boom if (p - far).length < 0.012]
    piv = sum(near_far, Vector()) / len(near_far)
    bone("Mic", piv, centroid(P[17]), "Head", roll_up=Vector((0, 0, 1)))
    polo = [v.co for v in P[38].data.vertices]
    z0, z1 = min(p.z for p in polo), max(p.z for p in polo)
    zb = z0 + 0.38 * (z1 - z0)
    yf = min(p.y for p in polo if abs(p.z - zb) < 0.03 and abs(p.x) < 0.06)
    BELLY["c"] = Vector((0.0, yf, zb))
    bone("Belly", Vector((0.0, yf + 0.22, zb)), Vector((0.0, yf + 0.02, zb)), "Spine", roll_up=Vector((0, 0, 1)))
    log("mic hinge", tuple(round(v, 3) for v in piv), "belly front", tuple(round(v, 3) for v in BELLY["c"]))
    bpy.ops.object.mode_set(mode="OBJECT")
    return arm


BELLY = {}


def belly_weights(polo, reach=0.24, most=0.6):
    """The polo's front round the belly shares up to `most` with Belly, fading over `reach` metres (front only)."""
    c = BELLY["c"]
    Wt = weights_of(polo)
    n = 0
    for v in polo.data.vertices:
        r = (v.co - c).length
        fr = L.smoothstep(((c.y + 0.15) - v.co.y) / 0.08)
        f = most * L.smoothstep(1 - r / reach) * fr
        if f < 0.004:
            continue
        w = {k: x * (1 - f) for k, x in Wt[v.index].items()}
        w["Belly"] = f
        Wt[v.index] = w
        n += 1
    set_weights(polo, Wt)
    log("  Polo: %d vertices share with Belly (up to %.0f %%)" % (n, most * 100))


# ================================================================================================= skin
def heat(obj, arm, allowed):
    """MokkiWeekend body_rig: bone heat (ARMATURE_AUTO), here per part with only its own bones deforming; anything
    left unweighted goes to the nearest allowed bone."""
    keep = {b.name: b.use_deform for b in arm.data.bones}
    for b in arm.data.bones:
        b.use_deform = b.name in allowed
    for o in bpy.context.scene.objects:
        o.select_set(False)
    obj.select_set(True)
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.parent_set(type="ARMATURE_AUTO")
    for b in arm.data.bones:
        b.use_deform = keep[b.name]
    fill_nearest(obj, arm, allowed)


def fill_nearest(obj, arm, allowed):
    segs = [(n, arm.data.bones[n].head_local, arm.data.bones[n].tail_local) for n in allowed]
    groups = {g.index: g.name for g in obj.vertex_groups}
    empty = 0
    for v in obj.data.vertices:
        tot = sum(g.weight for g in v.groups if groups.get(g.group) in allowed)
        if tot > 1e-4:
            continue
        empty += 1
        best = min(segs, key=lambda sg: L.seg_dist(v.co, sg[1], sg[2])[0])[0]
        g = obj.vertex_groups.get(best) or obj.vertex_groups.new(name=best)
        g.add([v.index], 1.0, "REPLACE")
    log("  %s: bone heat over %s; %d vertices unweighted -> nearest joint" % (obj.name, ",".join(allowed), empty))


def rigid(obj, arm, bone_name):
    obj.vertex_groups.clear()
    g = obj.vertex_groups.new(name=bone_name)
    g.add(list(range(len(obj.data.vertices))), 1.0, "REPLACE")
    obj.parent = arm


def weights_of(obj):
    names = {g.index: g.name for g in obj.vertex_groups}
    return [{names[g.group]: g.weight for g in v.groups if g.weight > 1e-5} for v in obj.data.vertices]


def set_weights(obj, Wt):
    for g in list(obj.vertex_groups):
        obj.vertex_groups.remove(g)
    groups = {}
    for i, w in enumerate(Wt):
        tot = sum(w.values()) or 1.0
        for n, x in w.items():
            if n not in groups:
                groups[n] = obj.vertex_groups.new(name=n)
            groups[n].add([i], x / tot, "REPLACE")


def collar_off_arms(polo, arm):
    """Bone heat gave the polo's collar 35-45 % of the upper arms (the shoulder joints sit just below it), so the game's
    arms-down idle dragged the collar down and showed the rough neck skin it hides (2026-12-03, seen in game, not in
    T-pose review renders). The arms' share now fades in across the shoulder, by distance from the midline: none
    inside 58 % of the shoulder joint's, all of it from 97 %. What it loses goes to the torso bones already there."""
    sx = abs((arm.matrix_world @ arm.data.bones["UpperArm.L"].head_local).x)
    inner, outer = 0.58 * sx, 0.97 * sx
    Wt = weights_of(polo)
    changed = 0
    for i, v in enumerate(polo.data.vertices):
        f = L.smoothstep((abs(v.co.x) - inner) / (outer - inner))
        w = Wt[i]
        if f >= 1.0 or not any(k.startswith("UpperArm") for k in w):
            continue
        nw = {k: (x * f if k.startswith("UpperArm") else x) for k, x in w.items()}
        nw = {k: x for k, x in nw.items() if x > 1e-5}
        Wt[i] = nw if sum(nw.values()) > 1e-6 else {"Chest": 1.0}
        changed += 1
    set_weights(polo, Wt)
    log("collar off the arms: %d polo vertices, arm share 0 inside |x| %.3f, full from %.3f" % (changed, inner, outer))


def limit_influences(obj, n=4):
    """Unity skins with at most four bones a vertex (ModelImporter SkinQuality Bone4) and silently drops the rest, while
    Blender deforms with all of them: the two disagree wherever a vertex had more. Keep each vertex's n heaviest bones
    and renormalise, so the game deforms like the review renders (2026-12-03: 645 vertices had more than four and lost
    up to 17% of their weight on import: shards at the chin and collar when the head turned)."""
    W = weights_of(obj)
    over, worst, out = 0, 0.0, []
    for w in W:
        items = sorted(w.items(), key=lambda kv: -kv[1])
        if len(items) > n:
            over += 1
            tot = sum(x for _, x in items) or 1.0
            worst = max(worst, sum(x for _, x in items[n:]) / tot)
        out.append(dict(items[:n]))
    set_weights(obj, out)
    log("influences: %d vertices had more than %d (worst %.1f%% of a weight dropped); now %d at most, normalised"
        % (over, n, worst * 100, n))


def transfer_inside(inner, outer, reach, fade, select=lambda co: True):
    """Where a limb runs inside a garment (arm in sleeve, leg in shorts, neck in collar), copy the garment's weights
    onto it so both bend as one: full within `reach` of the garment surface, fading out over `fade`."""
    Wi, Wo = weights_of(inner), weights_of(outer)
    tree = L.nearest_tree([v.co for v in outer.data.vertices])
    n = 0
    for i, v in enumerate(inner.data.vertices):
        if not select(v.co):
            continue
        co, j, d = tree.find(v.co)
        t = 1.0 - L.smoothstep((d - reach) / fade)
        if t <= 0:
            continue
        mix = {}
        for k, x in Wi[i].items():
            mix[k] = mix.get(k, 0) + x * (1 - t)
        for k, x in Wo[j].items():
            mix[k] = mix.get(k, 0) + x * t
        Wi[i] = mix
        n += 1
    set_weights(inner, Wi)
    log("  %s <- %s weights on %d vertices" % (inner.name, outer.name, n))


# ================================================================================================= shapes
def add_shapes(body, b2h, h2b, arcs, W, mouth_c, opened, share, tooth_body, tooth_shift, tongue_body, brow_body=None):
    """Face shapes on the closed basis (ARKit-style names, as both donors use). b2h: body vertex -> head-mesh vertex
    (-1 elsewhere); h2b the reverse. Shapes move head skin, plus the tooth (open model) and tongue (tongueOut)."""
    me = body.data
    body.shape_key_add(name="Basis", from_mix=False)
    U, Lo, cl, cr = [[h2b[i] for i in a] for a in arcs[:2]] + [h2b[arcs[2]], h2b[arcs[3]]]
    adj = L.edge_graph(me)
    gL = L.geo(adj, [cr], 0.8 * W)      # +X corner = character's left
    gR = L.geo(adj, [cl], 0.8 * W)
    glip = L.geo(adj, U + Lo, 0.9 * W)
    tooth_set, tongue_set = set(tooth_body), set(tongue_body)

    strength = {str(k): float(v) for k, v in (FACE.get("shapes") or {}).items()}

    def key(name, fn):
        k = body.shape_key_add(name=name, from_mix=False)
        st = strength.get(name, 1.0)
        data = np.empty(len(me.vertices) * 3)
        me.vertices.foreach_get("co", data)
        moved = 0
        for v in me.vertices:
            d = fn(v.index, v.co)
            if d is not None and d.length > 1e-7:
                data[v.index * 3:v.index * 3 + 3] = (v.co + d * st)[:]
                moved += 1
        k.data.foreach_set("co", data)
        k.value = 0.0
        log("  shape", name, "moves", moved, "" if st == 1.0 else "(strength %.2f)" % st)

    def open_model(i, co):
        if b2h[i] >= 0:
            return opened[b2h[i]] - co
        if i in tooth_set:
            return -tooth_shift
        return None
    key("mouthOpenModel", open_model)
    # (2026-12-03) smile and frown sculpted: the corner's move slides over the face (each skin point lands back on the
    # skin at its own depth: the corners no longer lift off a curved face), then the smile's cheek rises and bulges
    # towards the lower lid, and the frown rolls the lower lip out a little and bunches the chin on its side
    from mathutils.bvhtree import BVHTree
    names = [m.name if m else "" for m in me.materials]
    skin_v = set()
    skin_f = []
    for p in me.polygons:
        if names[p.material_index] == "FND_Skin" and all(b2h[v] >= 0 for v in p.vertices):
            skin_f.append(list(p.vertices))
            skin_v.update(p.vertices)
    sbvh = BVHTree.FromPolygons([v.co for v in me.vertices], skin_f)
    nrm = [v.normal.copy() for v in me.vertices]
    glo = L.geo(adj, Lo, 0.3 * W)
    cco = {"Left": me.vertices[cr].co.copy(), "Right": me.vertices[cl].co.copy()}

    def on_skin(i, co, d):
        if i not in skin_v:
            return d
        a = sbvh.find_nearest(co)
        b = sbvh.find_nearest(co + d)
        if a[0] is None or b[0] is None:
            return d
        off = (co - a[0]).dot(a[1])
        return b[0] + b[1] * off - co

    def sidew(co, sx):
        return L.smoothstep(0.5 + sx * (co.x - mouth_c.x) / (0.6 * W))
    for side, g, sx in (("Left", gL, 1), ("Right", gR, -1)):
        def corner(i, vec, g=g):
            w = L.falloff(g[i], 0.62 * W)
            return vec * w if w > 0 else None

        def smile(i, co, sx=sx, corner=corner, side=side):
            d = corner(i, Vector((0.10 * sx * W, 0.07 * W, 0.20 * W)))
            d = on_skin(i, co, d) if d is not None else Vector()
            if i in skin_v:
                ch = cco[side] + Vector((0.10 * sx * W, 0.0, 0.38 * W))
                f = L.smoothstep(1 - (co - ch).length / (0.36 * W))
                d += (nrm[i] * 0.05 * W + Vector((0, 0, 0.05 * W))) * f
            return d

        def frown(i, co, sx=sx, corner=corner):
            d = corner(i, Vector((0.0, 0.03 * W, -0.17 * W)))
            d = on_skin(i, co, d) if d is not None else Vector()
            if i in skin_v:
                sw = sidew(co, sx)
                fl = L.smoothstep(1 - glo[i] / (0.14 * W)) if not math.isinf(glo[i]) else 0.0
                d += Vector((0, -0.012 * W, -0.02 * W)) * fl * sw
                chin = Vector((mouth_c.x, co.y, mouth_c.z - 0.42 * W))
                fc = L.smoothstep(1 - (co - chin).length / (0.32 * W))
                d += (Vector((0, 0, 0.035 * W)) + nrm[i] * 0.022 * W) * fc * sw
            return d
        key("mouthSmile" + side, smile)
        key("mouthFrown" + side, frown)
        key("mouthStretch" + side, lambda i, co, sx=sx, corner=corner: corner(i, Vector((0.16 * sx * W, 0.05 * W, -0.02 * W))))

    def lips(i, co, vec):
        w = L.falloff(glip[i], 0.42 * W)
        return vec * w if w > 0 else None
    key("mouthFunnel", lambda i, co: lips(i, co, Vector((-(co.x - mouth_c.x) * 0.30, -0.13 * W, 0))))
    key("mouthPress", lambda i, co: lips(i, co, Vector((0, 0.06 * W, 0))))

    def upper_up(i, co):
        if b2h[i] < 0 and i not in tooth_set:
            return None
        s = share[b2h[i]] if b2h[i] >= 0 else 0.0
        w = L.falloff(glip[i], 0.40 * W) * (1 - s) if b2h[i] >= 0 else 1.0
        return Vector((0, -0.02 * W, 0.11 * W)) * w
    key("mouthUpperUp", upper_up)
    key("tongueOut", lambda i, co: Vector((0, -0.30 * W, 0.02 * W)) if i in tongue_set else None)

    # (2026-12-03) the brows: turned about their eye's centre (the lid's own axis), so they stay on their shell
    for sd, side in (("L", "Left"), ("R", "Right")):
        if not brow_body or sd not in BROWS:
            continue
        B_ = BROWS[sd]
        tmap = {bi: B_["t"][li] for bi, li in brow_body[sd]}

        def turn(i, co, deg_of, B_=B_, tmap=tmap):
            if i not in tmap:
                return None
            ang = deg_of(tmap[i])
            if abs(ang) < 1e-6:
                return None
            R_ = Matrix.Rotation(math.radians(ang), 3, B_["lat"])
            return (B_["c"] + R_ @ (co - B_["c"])) - co

        def down(i, co, B_=B_, tmap=tmap, turn=turn):
            d = turn(i, co, lambda t: -BROW_DOWN * brow_wd(t))
            if d is None:
                return None
            t = tmap[i]
            return d - B_["out"] * (0.004 * (1 - t) ** 2)         # the inner end pulls in a little (a scowl)
        key("browInnerUp" + side, lambda i, co, turn=turn: turn(i, co, lambda t: BROW_UP * brow_wi(t)))
        key("browOuterUp" + side, lambda i, co, turn=turn: turn(i, co, lambda t: BROW_UP * brow_wo(t)))
        key("browDown" + side, down)


# ================================================================================================= build
def tag(obj, code, index=False):
    """Integer attributes that survive the join: which part a vertex came from, and its index in that part."""
    a = obj.data.attributes.new("fnd_part", "INT", "POINT")
    a.data.foreach_set("value", [code] * len(obj.data.vertices))
    b = obj.data.attributes.new("fnd_idx", "INT", "POINT")
    b.data.foreach_set("value", list(range(len(obj.data.vertices))) if index else [-1] * len(obj.data.vertices))


def build():
    P = load()
    check_map(P)
    eyes = eye_frames(P)
    s = scale_all(eyes)
    for side, e in eyes.items():
        AUTO["eyes"][side] = {"centre": [round(v, 5) for v in e["c"]], "r": round(e["r"], 5), "up_edge": round(e["up_edge"], 2), "low_edge": round(e["low_edge"], 2)}
    for side, fe in (FACE.get("eyes") or {}).items():           # the owner's eye markers (after the scale: the final frame)
        if side not in eyes or not isinstance(fe, dict):
            continue
        e = eyes[side]
        e["c"] = face_vec(fe.get("centre")) or e["c"]
        e["r"] = float(fe.get("r", e["r"]))
        e["up_edge"] = float(fe.get("up_edge", e["up_edge"]))
        e["low_edge"] = float(fe.get("low_edge", e["low_edge"]))
        log("eye", side, "from the face markers: centre", tuple(round(v, 4) for v in e["c"]), "r", round(e["r"], 4),
            "lid edges", round(e["up_edge"], 1), round(e["low_edge"], 1))
    tuck_neck(P[2], P[38])

    head, lip_idx, neck_idx, mouth_c, W = mouth_setup(P[2], P[9], P[29], P[25])
    tooth = P[30]
    tooth.name = "Tooth"
    opened, share, arcs, tooth_shift, tongue = close_mouth(head, lip_idx, neck_idx, W, tooth)
    split = L.split_components(P[38], {"Buttons": lambda c: c.y < -0.1 * s})
    polo, buttons = P[38], split["Buttons"]
    polo.name = "Polo"
    shorts = P[28]
    shorts.name = "Shorts"
    for n, nm in ((11, "ArmR"), (12, "ArmL"), (6, "LegR"), (13, "LegL"), (36, "ClogR"), (42, "ClogL"), (23, "Card"),
                  (22, "Reel"), (31, "Clip"), (32, "Cord"), (3, "Headband"), (14, "Earcups"), (17, "MicTip"), (18, "MicBoom")):
        P[n].name = nm
    eyeballs = {sd: build_eyeball("Eye" + sd, eyes[sd]) for sd in ("R", "L")}
    lids_up = {sd: build_lid("LidUp" + sd, eyes[sd], True) for sd in ("R", "L")}
    lids_lo = {sd: build_lid("LidLo" + sd, eyes[sd], False) for sd in ("R", "L")}
    brows = {sd: build_brow(sd, eyes[sd]) for sd in ("R", "L")}
    gum = build_gum(tooth)

    for o, m in ((polo, "FND_Polo"), (buttons, "FND_Button"), (shorts, "FND_Shorts"), (P[11], "FND_Skin"), (P[12], "FND_Skin"),
                 (P[6], "FND_Skin"), (P[13], "FND_Skin"), (P[36], "FND_Clog"), (P[42], "FND_Clog"), (P[3], "FND_Headset"),
                 (P[14], "FND_Headset"), (P[17], "FND_HeadsetDark"), (P[18], "FND_HeadsetDark"), (P[22], "FND_Reel"),
                 (P[31], "FND_Clip"), (P[32], "FND_Clip"), (tooth, "FND_Tooth"), (tongue, "FND_Tongue")):
        if o:
            L.set_material(o, M(m))
    card_face(P[23])

    arm = build_armature(s, eyes, mouth_c, W, P, head)

    heat(head, arm, ["Neck", "Head"])
    hw = weights_of(head)
    for i, w in enumerate(hw):
        j = share[i]
        if j > 0:
            hw[i] = {k: x * (1 - j) for k, x in w.items()}
            hw[i]["Jaw"] = j
    set_weights(head, hw)
    heat(polo, arm, ["Hips", "Spine", "Chest", "Neck", "UpperArm.L", "UpperArm.R"])
    collar_off_arms(polo, arm)
    belly_weights(polo)
    heat(shorts, arm, ["Hips", "Spine", "Thigh.L", "Thigh.R"])
    for o, sd in ((P[11], "R"), (P[12], "L")):
        heat(o, arm, ["Chest", "UpperArm." + sd, "ForeArm." + sd, "Hand." + sd])
        transfer_inside(o, polo, 0.012, 0.05)
    for o, sd in ((P[6], "R"), (P[13], "L")):
        heat(o, arm, ["Thigh." + sd, "Calf." + sd, "Foot." + sd])
        transfer_inside(o, shorts, 0.012, 0.05, select=lambda co: co.z > 0.25 * s)
    transfer_inside(shorts, polo, 0.01, 0.04, select=lambda co: co.z > 0.39 * s)
    transfer_inside(head, polo, 0.012, 0.05, select=lambda co: co.z < 0.73 * s)
    for o, b in ((P[36], "Foot.R"), (P[42], "Foot.L"), (P[3], "Headband"), (P[14], "Head"), (P[17], "Mic"), (P[18], "Mic"),
                 (tooth, "Head"), (gum, "Head"), (brows["R"], "Head"), (brows["L"], "Head"), (tongue, "Tongue"), (P[22], "BadgeReel"), (P[31], "Badge"), (P[32], "Badge"), (P[23], "Badge"),
                 (buttons, "Chest")):
        if o:
            rigid(o, arm, b)
    for sd in ("R", "L"):
        rigid(eyeballs[sd], arm, "Eye." + sd)
        rigid(lids_up[sd], arm, "LidUp." + sd)
        rigid(lids_lo[sd], arm, "LidLo." + sd)

    # ---- one mesh
    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    for o in meshes:
        code = 1 if o == head else 2 if o == tongue else 3 if o in (tooth, gum) else 4 if o == brows["L"] else 5 if o == brows["R"] else 0
        tag(o, code, index=code in (1, 4, 5))
        for m in list(o.modifiers):
            o.modifiers.remove(m)
    body = L.join([head] + [o for o in meshes if o != head], "FounderBody")
    part = [0] * len(body.data.vertices)
    idx = [0] * len(body.data.vertices)
    body.data.attributes["fnd_part"].data.foreach_get("value", part)
    body.data.attributes["fnd_idx"].data.foreach_get("value", idx)
    b2h = [idx[i] if part[i] == 1 else -1 for i in range(len(part))]
    h2b = {}
    for i, h in enumerate(b2h):
        if h >= 0:
            h2b[h] = i
    tooth_body = [i for i in range(len(part)) if part[i] == 3]
    tongue_body = [i for i in range(len(part)) if part[i] == 2]
    brow_body = {sd: [(i, idx[i]) for i in range(len(part)) if part[i] == code] for sd, code in (("L", 4), ("R", 5))}
    blush_mask(body, part, eyes, mouth_c, W)
    inner_lip_mask(body, part, mouth_c, W)
    body.data.attributes.remove(body.data.attributes["fnd_part"])
    body.data.attributes.remove(body.data.attributes["fnd_idx"])
    body.parent = arm
    limit_influences(body, 4)
    mod = body.modifiers.new("Armature", "ARMATURE")
    mod.object = arm
    add_shapes(body, b2h, h2b, arcs, W, mouth_c, opened, share, tooth_body, tooth_shift, tongue_body, brow_body)
    uvs(body)
    paint_uvs(body)
    ao(body)
    masks(body)
    for p in body.data.polygons:
        p.use_smooth = True
    return arm, body, eyes, s, mouth_c, W


def card_face(card):
    """The card's front face gets its own material and a 0..1 UV square: Unity prints the owner's persona there."""
    me = card.data
    me.materials.clear()
    me.materials.append(M("FND_Card"))
    me.materials.append(M("FND_CardFace"))
    xs = [v.co.x for v in me.vertices]
    zs = [v.co.z for v in me.vertices]
    x0, x1, z0, z1 = min(xs), max(xs), min(zs), max(zs)
    n_front = 0
    for p in me.polygons:
        front = p.normal.y < -0.6
        p.material_index = 1 if front else 0
        n_front += front
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    uv = me.uv_layers[0].data
    for p in me.polygons:
        for li in p.loop_indices:
            v = me.vertices[me.loops[li].vertex_index].co
            uv[li].uv = ((v.x - x0) / (x1 - x0), (v.z - z0) / (z1 - z0))
    log("card face polygons", n_front, "of", len(me.polygons), "size %.3f x %.3f m" % (x1 - x0, z1 - z0))


def uvs(body):
    """Box UVs (4 tiles a metre) everywhere (the polo's knit, the clogs' grain) except the card face's own 0..1 square."""
    me = body.data
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    uv = me.uv_layers[0].data
    face_slot = [i for i, m in enumerate(me.materials) if m and m.name == "FND_CardFace"]
    for p in me.polygons:
        if p.material_index in face_slot:
            continue
        n = p.normal
        ax = max(range(3), key=lambda k: abs(n[k]))
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            a, b = [(co.y, co.z), (co.x, co.z), (co.x, co.y)][ax]
            uv[li].uv = (a * 4.0, b * 4.0)


def paint_uvs(body):
    """(2026-12-03, the Creator's Paint tab) a second UV set, "Paint": every face its own place (Smart UV Project, even
    texel density), for the paint layer SLA/Stylized lays over the material colours (_PaintMap on UV2). The first set
    stays the box UVs (the card face, any tiling)."""
    me = body.data
    lay = me.uv_layers.new(name="Paint")
    me.uv_layers.active = lay
    for o in bpy.context.scene.objects:
        o.select_set(False)
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.006, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    me.uv_layers.active = me.uv_layers[0]
    me.uv_layers[0].active_render = True   # (the box UVs stay the first set everywhere: the FBX's and the castmesh's order)
    log("paint uvs: %d faces on the second UV set" % len(me.polygons))


def ao(body):
    """Per-vertex AO into 'Col' (rgb), which SLA/Character multiplies. (2026-12-03) The prop forge's bake
    (sla_forge.bake_ao: 24 rays from 4 mm off the surface, grazing rays included) read the source's small lumps as
    occlusion: the head's open skin averaged 0.74 with steps of up to 16% between neighbouring points, and the cheeks
    looked faceted and dirty in the game. This bake is the character's own: rays start above the lumps, grazing rays are
    left out, near things count more than far ones; then it is smoothed over the surface and levelled."""
    from mathutils.bvhtree import BVHTree
    me = body.data
    mw = body.matrix_world
    nm = mw.to_3x3().inverted().transposed()
    verts = [mw @ v.co for v in me.vertices]
    tree = BVHTree.FromPolygons(verts, [list(p.vertices) for p in me.polygons])
    rays, dist, strength, min_cos, lift = 192, 0.12, 0.7, 0.3, 0.008
    rng = np.random.default_rng(3)
    D = rng.normal(size=(rays, 3)); D /= np.linalg.norm(D, axis=1)[:, None]
    D = [Vector(d) for d in D]
    out = np.ones(len(me.vertices))
    for v in me.vertices:
        n = (nm @ v.normal).normalized()
        org = verts[v.index] + n * lift
        hit = tot = 0.0
        cast = inside = 0
        for d in D:
            c = d.dot(n)
            if c <= min_cos:
                continue
            tot += c; cast += 1
            h = tree.ray_cast(org, d, dist)
            if h[0] is None:
                continue
            hit += c * (1.0 - 0.6 * h[3] / dist)
            if h[1].dot(d) > 0:
                inside += 1
        a = 1.0 if cast and inside == cast else 1.0 - hit / max(tot, 1e-6)
        out[v.index] = 1.0 - (1.0 - max(0.0, min(1.0, a))) * strength
    col = me.color_attributes.get("Col") or me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    lv = np.empty(len(me.loops), np.int64); me.loops.foreach_get("vertex_index", lv)
    C = np.ones((len(me.loops), 4), np.float32); C[:, 0] = C[:, 1] = C[:, 2] = out[lv]
    col.data.foreach_set("color", C.reshape(-1))
    me.color_attributes.active_color = col
    try:
        me.color_attributes.render_color_index = me.color_attributes.find("Col")
    except Exception:  # noqa: BLE001
        pass
    log("ao baked: %d rays, from %.0f mm off the surface, mean %.2f" % (rays, lift * 1000, out.mean()))
    smooth_ao(body)
    mouth_depth(body)


def mouth_depth(body, reach=0.06, most=0.72):
    """(2026-12-03) The mouth's inside darkens with depth behind the lips (pink at the lips, deep red-brown at the
    throat): the cavity is closed inside the head, so the AO rays count it as inside the mesh and leave it flat."""
    me = body.data
    col = me.color_attributes.get("Col")
    names = [m.name if m else "" for m in me.materials]
    inner = {"FND_Mouth", "FND_Tongue", "FND_Gum"}
    front = [me.vertices[v].co.y for p in me.polygons if names[p.material_index] == "FND_Mouth" for v in p.vertices]
    if col is None or not front:
        return
    y0 = min(front)
    C = np.empty(len(me.loops) * 4, np.float32); col.data.foreach_get("color", C); C = C.reshape(-1, 4)
    fs = []
    for p in me.polygons:
        if names[p.material_index] not in inner:
            continue
        for li in p.loop_indices:
            y = me.vertices[me.loops[li].vertex_index].co.y
            f = 1.0 - most * L.smoothstep((y - y0 - 0.008) / reach)
            C[li, :3] *= f
            fs.append(f)
    col.data.foreach_set("color", C.reshape(-1))
    log("mouth depth: %d corners inside the mouth darkened, mean x%.2f, deepest x%.2f" % (len(fs), sum(fs) / max(len(fs), 1), min(fs or [1])))


def blush_mask(body, part, eyes, mouth_c, W):
    """(2026-12-03) A float 'fnd_blush' on the head's skin: a soft patch on each cheek, under and a little outside each
    eye, kept off the lips. Becomes vertex colour b (masks())."""
    me = body.data
    head = [i for i in range(len(part)) if part[i] == 1]
    vals = np.zeros(len(me.vertices))
    if not head:
        return
    co = np.array([tuple(me.vertices[i].co) for i in head])
    mc = np.array(tuple(mouth_c))
    for sd, e in eyes.items():
        out = e["lat"] if sd == "R" else -e["lat"]
        t0 = e["c"] - e["u"] * (1.0 * e["r"]) + e["f"] * (0.55 * e["r"]) + out * (0.25 * e["r"])
        ch = co[int(np.argmin(((co - np.array(tuple(t0))) ** 2).sum(1)))]
        sig = 0.45 * e["r"]
        g = np.exp(-((co - ch) ** 2).sum(1) / (2 * sig * sig))
        m = np.clip((np.sqrt(((co - mc) ** 2).sum(1)) - 0.25 * W) / (0.3 * W), 0, 1)
        m = m * m * (3 - 2 * m)
        for k, i in enumerate(head):
            vals[i] = max(vals[i], g[k] * m[k] if g[k] * m[k] > 0.03 else 0.0)
        log("blush: the %s cheek at" % sd, tuple(round(float(x), 3) for x in ch), "radius %.0f mm" % (sig * 1000))
    a = me.attributes.new("fnd_blush", "FLOAT", "POINT")
    a.data.foreach_set("value", vals.tolist())


def inner_lip_mask(body, part, mouth_c, W):
    """(2026-12-03) A float 'fnd_inner' on the head's skin inside the mouth: the lips' inner surfaces and the corners'
    walls, i.e. skin within the mouth's width and height, no deeper than the cavity, that faces a point inside it (the
    outer face looks away from that point). They were skin-coloured: an open mouth showed a flat beige sheet inside the
    upper lip. Becomes vertex colour a = 1 - inner (masks()); SLA/Character tints it lip red."""
    me = body.data
    cc = mouth_c + Vector((0.0, 0.4 * W, 0.0))                       # inside, behind the lips (Blender: +y is back)
    vals = np.zeros(len(me.vertices))
    for i, v in enumerate(me.vertices):
        if part[i] != 1:
            continue
        co, n = v.co, v.normal
        bx = L.smoothstep((0.7 * W - abs(co.x - mouth_c.x)) / (0.15 * W)) * L.smoothstep((0.45 * W - abs(co.z - mouth_c.z)) / (0.12 * W))
        depth = L.smoothstep((co.y - (mouth_c.y - 0.03 * W)) / (0.06 * W)) * (1.0 - L.smoothstep((co.y - (mouth_c.y + 0.6 * W)) / (0.2 * W)))
        if bx <= 0 or depth <= 0:
            continue
        to = (cc - co).normalized()
        facing = L.smoothstep((n.dot(to) - 0.15) / 0.35)
        vals[i] = bx * depth * facing
    a = me.attributes.new("fnd_inner", "FLOAT", "POINT")
    a.data.foreach_set("value", vals.tolist())


def masks(body):
    """(2026-12-03) The forge's masks into the colour layer SLA/Character reads: r stays the AO; g = 1 - the lash line,
    b = 1 - the cheeks, a = 1 - the lips' inside (stored inverted: white means none, as a mesh without them reads).
    The float attributes go (they would not export)."""
    me = body.data
    col = me.color_attributes.get("Col")
    if col is None:
        return
    nV, nL = len(me.vertices), len(me.loops)
    lv = np.empty(nL, np.int64); me.loops.foreach_get("vertex_index", lv)
    C = np.empty(nL * 4, np.float32); col.data.foreach_get("color", C); C = C.reshape(-1, 4)
    for ch, nm in ((1, "fnd_lash"), (2, "fnd_blush"), (3, "fnd_inner")):
        a = me.attributes.get(nm)
        v = np.zeros(nV, np.float32)
        if a is not None:
            a.data.foreach_get("value", v)
            me.attributes.remove(a)
        C[:, ch] = 1.0 - v[lv]          # (inverted: 1 everywhere but on the mask)
        log("mask %s -> colour %s: %d vertices over 0.5, %d over 0" % (nm, "gba"[ch - 1], int((v > 0.5).sum()), int((v > 0).sum())))
    col.data.foreach_set("color", C.reshape(-1))


def smooth_ao(body, sigma=0.015, passes=24):
    """The baked AO per point, blurred over the surface by about `sigma` metres whatever the mesh's density (the head
    is dense and lumpy, the body coarse): the creases stay, the point-to-point steps go. Then levelled so open skin is 1."""
    me = body.data
    col = me.color_attributes.get("Col")
    if col is None or col.domain != "CORNER":
        return
    nL, nV = len(me.loops), len(me.vertices)
    C = np.empty(nL * 4, np.float32); col.data.foreach_get("color", C); C = C.reshape(-1, 4)
    lv = np.empty(nL, np.int64); me.loops.foreach_get("vertex_index", lv)
    a = np.zeros(nV); cnt = np.zeros(nV)
    np.add.at(a, lv, C[:, 0]); np.add.at(cnt, lv, 1); a /= np.maximum(cnt, 1)
    E = np.empty(len(me.edges) * 2, np.int64); me.edges.foreach_get("vertices", E); E = E.reshape(-1, 2)
    P = np.empty(nV * 3, np.float64); me.vertices.foreach_get("co", P); P = P.reshape(-1, 3)
    w = 1.0 / np.maximum(((P[E[:, 0]] - P[E[:, 1]]) ** 2).sum(1), 1e-8)          # 1 / length^2: diffusion in metres
    W = np.zeros(nV); np.add.at(W, E[:, 0], w); np.add.at(W, E[:, 1], w)
    step = np.minimum(0.6, (sigma * sigma / passes) * W)                           # (explicit, clamped where the mesh is fine)
    before = np.abs(a[E[:, 0]] - a[E[:, 1]])
    for _ in range(passes):
        s = np.zeros(nV); np.add.at(s, E[:, 0], w * a[E[:, 1]]); np.add.at(s, E[:, 1], w * a[E[:, 0]])
        a = np.where(W > 0, a + step * (s / np.maximum(W, 1e-12) - a), a)
    top = max(0.5, float(np.percentile(a, 80)))
    a = np.clip(a / top, 0.0, 1.0)
    after = np.abs(a[E[:, 0]] - a[E[:, 1]])
    C[:, 0] = C[:, 1] = C[:, 2] = a[lv].astype(np.float32); C[:, 3] = 1.0
    col.data.foreach_set("color", C.reshape(-1))
    log("ao smoothed over %.0f mm: neighbour steps mean %.3f -> %.3f, 90th %.3f -> %.3f; open surface was %.2f, now 1; mean %.2f" %
        (sigma * 1000, before.mean(), after.mean(), np.percentile(before, 90), np.percentile(after, 90), top, a.mean()))


# ================================================================================================= manifest + export
def unity(v):
    """Blender (x, y, z) -> this export in Unity (axis_forward -Z, axis_up Y): checked by the importer's probe."""
    return [round(-v.x, 5), round(v.z, 5), round(-v.y, 5)]


def manifest(arm, body, eyes, s, mouth_c, W):
    bones = []
    for b in arm.data.bones:
        bones.append({"name": b.name, "parent": b.parent.name if b.parent else None, "deform": b.use_deform,
                      "head": unity(b.head_local), "tail": unity(b.tail_local)})
    keys = [k.name for k in body.data.shape_keys.key_blocks[1:]]
    mats = [m.name for m in body.data.materials]
    lids = {}
    for sd, e in eyes.items():
        lids[sd] = {"centre": unity(e["c"]), "radius": round(e["r"], 5), "forward": [round(-e["f"].x, 4), round(e["f"].z, 4), round(-e["f"].y, 4)],
                    "upperEdge": round(e["up_edge"], 2), "lowerEdge": round(e["low_edge"], 2)}
    return {"name": "Founder", "source": "Founder_Character.fbx", "scale": round(s, 5), "eyeHeight": EYE_HEIGHT,
            "vertices": len(body.data.vertices), "triangles": sum(len(p.vertices) - 2 for p in body.data.polygons),
            "materials": mats, "shapes": keys, "bones": bones, "eyes": lids,
            "mouth": {"centre": unity(mouth_c), "width": round(W, 5)},
            "brows": {sd: {"low": b["low"], "up": BROW_UP, "down": BROW_DOWN} for sd, b in BROWS.items()},
            "blend": "ArtSource/Blender/Founder.blend"}


GRIME = {"FND_Shorts": 0.25, "FND_Clog": 0.3, "FND_Polo": 0.12, "FND_Reel": 0.15, "FND_Clip": 0.2}


def write_materials(path):
    """The prop forge's *.materials.json format (sla_forge.write_materials_json): Unity's character import makes one
    SLA/Stylized material per slot from it. Colours are sRGB; smoothness = 1 - roughness."""
    out = {k: {"color": [round(c, 3) for c in rgb], "metallic": 0.0, "smoothness": round(1 - rough, 2),
               "grime": GRIME.get(k, 0.0), "emission": None}
           for k, (rgb, rough) in sorted(MAT.items())}
    with open(path, "w") as f:
        json.dump(out, f, indent=2)
    log("materials", path)


def export(arm, body, path):
    for o in bpy.context.scene.objects:
        o.select_set(False)
    body.select_set(True)
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    os.makedirs(os.path.dirname(path), exist_ok=True)
    tmp = os.path.splitext(path)[0] + ".tmp.fbx.part"
    # MokkiWeekend char_export.py's settings; colours LINEAR for the AO (the SLA forge's choice)
    bpy.ops.export_scene.fbx(filepath=tmp, use_selection=True, object_types={"MESH", "ARMATURE"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                             add_leaf_bones=False, bake_anim=False, use_mesh_modifiers=False, mesh_smooth_type="OFF",
                             use_tspace=False, path_mode="STRIP", embed_textures=False, colors_type="LINEAR",
                             use_armature_deform_only=False, armature_nodetype="NULL")
    os.replace(tmp, path)
    log("exported", path)


def main():
    arm, body, eyes, s, mouth_c, W = build()
    man = manifest(arm, body, eyes, s, mouth_c, W)
    os.makedirs(OUT_DIR, exist_ok=True)
    if not NO_SAVE or "--blend" in args:
        os.makedirs(os.path.dirname(BLEND), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=BLEND, check_existing=False, compress=True)
        log("source", BLEND)
    if not NO_SAVE:
        for d in (OUT_DIR, RES_DIR):
            os.makedirs(d, exist_ok=True)
            with open(os.path.join(d, "Founder.rig.json"), "w") as f:
                json.dump(man, f, indent=1)
        write_materials(os.path.join(OUT_DIR, "Founder.materials.json"))
    if "--face-auto" in args:
        AUTO["mouth"] = {"centre": [round(v, 5) for v in mouth_c], "width": round(W, 5)}
        with open(args[args.index("--face-auto") + 1], "w", encoding="utf-8") as f:
            json.dump(AUTO, f, indent=1)
    export(arm, body, OUT_FBX)
    log("done: %d vertices, %d triangles, %d bones, %d shapes" % (man["vertices"], man["triangles"], len(man["bones"]), len(man["shapes"])))


if __name__ == "__main__":
    main()
