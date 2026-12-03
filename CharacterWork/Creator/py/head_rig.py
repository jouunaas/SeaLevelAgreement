"""(2026-11-20, CHAR-08) Head setup, step RIG: the face's joints from the points (step POINTS) and their weights, automatic.

  blender -b --python head_rig.py -- <head name>

The game stores a face as joint ROTATIONS (CastActor), so every face joint is a PIVOT: it sits inside the head behind its
point and turns the skin round it (a lid about the eye's centre, a brow about a point behind the brow ...):
  Jaw (the hinge)  Eye / Lid.Up / Lid.Lo .L/.R  Brow.In / Brow.Mid / Brow.Out .L/.R  Cheek.L/.R  Nose.L/.R  Corner.L/.R
  Lip.Up.C / Lip.Up.L / Lip.Up.R  Lip.Lo.C / Lip.Lo.L / Lip.Lo.R (on the Jaw)  Tongue.0 / 1 / 2 (on the Jaw)  Ear.L/.R
Weights (the skin; geodesic = along the surface):
  head / jaw   per vertex the share of its geodesic distance to the UPPER lip and nose against the LOWER lip and chin
               (1 next to the lower lip, 0 next to the upper one, a blend at the corners), faded out behind the hinge
  a control    a smooth falloff of the geodesic distance from its point (radius in eye radii: brows 1.1, lids 1.0 on their
               side of the eye only, cheeks 1.8, nose 0.9, corners 1.4, lips 0.9); controls share at most the whole
  ears         the parts labelled ear / inner_ear in step PARTS; the neck: a ramp at the base
Pieces: brow pieces over their three brow joints (by x), the tongue along its chain, the eyeballs on their Eye, lower
teeth on the Jaw, the rest on the Head. Blink: each lid turned over the eye by the angle between the lid points.
From build/head_eyes.blend (step EYES), every time. Writes build/head_rig.blend (rigged, as modelled), head_rig.castmesh +
head_rig_library.json (bones, faceBones, blink, eyes), profile steps.rig.
"""
import heapq
import json
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import castmesh
import common
import meshops

NAME = sys.argv[sys.argv.index("--") + 1]
D = common.folder("head", NAME); B = D / "build"
prof = common.load("head", NAME); size = float(prof.get("size", 0.45)); PTS = {k: Vector(v) for k, v in (prof.get("points") or {}).items()}
assert PTS, "head %s: no points (step POINTS)" % NAME
bpy.ops.wm.open_mainfile(filepath=str(common.stage(B, "eyes", "blend")))   # (always the EYES step's head: a rig again starts clean)
skin = bpy.data.objects["Skin"]; arm = bpy.data.objects["Rig"]
EYES = {s: (Vector(c), r) for s, (c, r) in common.fitted_eyes(prof).items()}
r_eye = EYES["L"][1] if "L" in EYES else 0.06 * size
SV = meshops.mesh_verts(skin); yc = float(SV[:, 1].mean())


def inward(p):
    d = Vector((-p.x, yc - p.y, 0.0))
    return d.normalized() if d.length > 1e-9 else Vector((0, 1, 0))


# ---- the joints
J = {}                                                                   # name -> (parent, head, tail)
J["Jaw"] = ("Head", PTS["jaw.C"], PTS["chin.C"])
for side in ("L", "R"):
    if ("brow_mid." + side) in PTS:
        for nm, pk in (("Brow.In.", "brow_in."), ("Brow.Mid.", "brow_mid."), ("Brow.Out.", "brow_out.")):
            # (deep: a brow slides over the skull; a shallow pivot only tips it, and a face's 15 degrees moved it 6 mm)
            p = PTS[pk + side]; J[nm + side] = ("Head", p + inward(p) * 2.4 * r_eye, p)
    for nm, pk, depth, par in (("Cheek.", "cheek.", 2.0, "Head"), ("Nose.", "nose.", 1.0, "Head"), ("Corner.", "corner.", 1.5, "Head"),
                               ("Lip.Up.", "lip_up.", 1.2, "Head"), ("Lip.Lo.", "lip_lo.", 1.2, "Jaw")):
        if (pk + side) in PTS: p = PTS[pk + side]; J[nm + side] = (par, p + inward(p) * depth * r_eye, p)
    if ("ear_base." + side) in PTS: J["Ear." + side] = ("Head", PTS["ear_base." + side], PTS["ear_tip." + side])
for nm, pk, par in (("Lip.Up.C", "lip_up.C", "Head"), ("Lip.Lo.C", "lip_lo.C", "Jaw")):
    if pk in PTS: p = PTS[pk]; J[nm] = (par, p + inward(p) * 1.2 * r_eye, p)
if "tongue_root.C" in PTS:
    a, b = PTS["tongue_root.C"], PTS["tongue_tip.C"]
    for k in range(3):
        J["Tongue.%d" % k] = ("Jaw" if k == 0 else "Tongue.%d" % (k - 1), a.lerp(b, k / 3.0), a.lerp(b, (k + 1) / 3.0))
# ---- (2026-11-25, CHAR-13) FACE RIG 2 (opt-in, profile `face_rig: 2`; the owner: "how do high quality rigs do the mouth ... 5
# points in between the lip middle and left side ... the eyes ... as much great quality controls like this for as much of
# the face as we can"). THE LIP RING: the lips' line through the points the person places (corner.R, lip_up.R, lip_up.C,
# lip_up.L, corner.L; the lower lip the same), a joint where each point is and one halfway between each two (projected onto
# the skin): 16 joints round the mouth, the upper ones on the Head, the lower ones on the Jaw (so the jaw carries them), each
# sliding over the teeth about a deep pivot as before AND with a ROLL joint of its own, a child turning about the lip's core
# (a lip rolled in or out: F, V, a pout). Named so every rule that knows the lips knows them: Lip.Up<k>.<side>,
# Lip.Lo<k>.<side> (k "", 1, 3; the corners Corner.<side>), the rolls Lip.UpRoll<k>.<side> / Lip.LoRoll<k>.<side>.
# THE LID FANS: each lid (Lid.Up.<side>, Lid.Lo.<side>) gets children along its edge, turning about the eye's centre like it
# (Lid.Up0..4.<side>, Lid.Lo0..2.<side>, inner -> outer): the skin is shared among them along the lid, and the blink turns
# each by its own share, so the whole edge closes (one joint closed the middle and left the corners 7-11 mm open).
FR2 = int(prof.get("face_rig", 1) or 1) >= 2
LID_FANS = FR2 or bool(prof.get("lid_fans"))
# (2026-11-27, the owner's new fox: eyes 7 cm across, a mouth 6 cm from corner to corner) profile `mouth_unit` (metres): the
# mouth's joints reach in ITS unit instead of the eye's radius - the corners' 1.4 eye radii (5 cm) took the whole lower jaw
# from the Jaw, and the closed mouth crumpled. Unset: the eye's radius, as before (no other head changes).
r_mouth = float(prof.get("mouth_unit", 0) or 0) or r_eye
RINGS, FANS, RP = [], [], {}                                             # (RP: a ring joint's point on the skin, profile axes)
NFAN = tuple(prof.get("lid_fan", (5, 3)))
if FR2 and all(k in PTS for k in ("lip_up.C", "lip_lo.C", "corner.L", "corner.R", "lip_up.L", "lip_up.R", "lip_lo.L", "lip_lo.R")):
    def on_skin(q):
        return Vector(SV[int(np.argmin(np.linalg.norm(SV - np.array(q[:]), axis=1)))].tolist())
    def roll_of(n): return n.replace("Lip.Up", "Lip.UpRoll", 1).replace("Lip.Lo", "Lip.LoRoll", 1)
    for lip, par, pk in (("Up", "Head", "lip_up"), ("Lo", "Jaw", "lip_lo")):
        RP["Lip.%s.C" % lip] = PTS[pk + ".C"]
        for side in ("L", "R"):
            c_, m_, k_ = PTS[pk + ".C"], PTS[pk + "." + side], PTS["corner." + side]
            RP["Lip.%s.%s" % (lip, side)] = m_; RP["Corner." + side] = k_
            if side == "L":
                RP["Lip.%s1.L" % lip] = on_skin(c_.lerp(m_, 0.5)); RP["Lip.%s3.L" % lip] = on_skin(m_.lerp(k_, 0.5))
            else:                                                            # (the left's, mirrored: both sides weigh the same)
                for k__ in ("1", "3"): q__ = RP["Lip.%s%s.L" % (lip, k__)]; RP["Lip.%s%s.R" % (lip, k__)] = Vector((-q__.x, q__.y, q__.z))
        order_ = ["Corner.R", "Lip.%s3.R" % lip, "Lip.%s.R" % lip, "Lip.%s1.R" % lip, "Lip.%s.C" % lip, "Lip.%s1.L" % lip, "Lip.%s.L" % lip, "Lip.%s3.L" % lip, "Corner.L"]
        for n in order_[1:-1]:
            q_ = RP[n]
            J[n] = (par, q_ + inward(q_) * 1.2 * r_mouth, q_)               # (the slide: as the lips' joints before)
            J[roll_of(n)] = (n, q_ + inward(q_) * 0.35 * r_mouth, q_)       # (the roll: about the lip's core)
        RINGS.append(dict(name="lip_" + lip.lower(), joints=order_, roll=["" if n.startswith("Corner") else roll_of(n) for n in order_]))
    common.log("face rig 2: the lip ring, %d joints round the mouth and %d roll joints" % (len({n for r_ in RINGS for n in r_["joints"]}), sum(1 for r_ in RINGS for n in r_["roll"] if n)))
# (2026-11-25, CHAR-12) the person's own pivots (the RIG step's pivot dots, profile `pivots`: joint -> [x, y, z], profile
# axes): a joint turns about the point placed there instead of the one worked out from its face point. The Jaw's pivot is
# the hinge (the point jaw.C is the same thing: a placed Jaw pivot wins). Its tail (the face point it moves) stays.
PIV = {k: Vector(v) for k, v in (prof.get("pivots") or {}).items() if isinstance(v, (list, tuple)) and len(v) == 3}
for n_, p_ in PIV.items():
    if n_ in J: par_, h_, t_ = J[n_]; J[n_] = (par_, p_, t_)
if PIV: common.log("pivots placed by hand: %s" % ", ".join(sorted(n_ for n_ in PIV if n_ in J)))
bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode="EDIT")
eb = arm.data.edit_bones
for n in [x.name for x in eb if x.name not in ("Root", "Neck", "Head") and not x.name.startswith(("Eye.", "Lid."))]: eb.remove(eb[n])
order = ["Jaw"] + [n for n in J if n != "Jaw" and not n.startswith("Tongue")] + sorted(n for n in J if n.startswith("Tongue"))
for n in order:
    par, h, t = J[n]; b = eb.new(n); b.head = h; b.tail = t if (t - h).length > 1e-4 else h + Vector((0, -0.01, 0)); b.parent = eb[par]
if LID_FANS:
    for side, (c_, r_) in EYES.items():
        sx_ = 1.0 if side == "L" else -1.0
        for lid, nf, up_ in (("Up", NFAN[0], 1.0), ("Lo", NFAN[1], -1.0)):
            mname = "Lid.%s.%s" % (lid, side)
            if mname not in eb: continue
            kids = []
            for i in range(nf):
                n = "Lid.%s%d.%s" % (lid, i, side); b = eb.new(n); b.head = eb[mname].head
                b.tail = eb[mname].head + Vector((sx_ * (i / max(nf - 1, 1) - 0.5) * 1.4 * r_, -0.6 * r_, up_ * 1.0 * r_)); b.parent = eb[mname]; kids.append(n)
            FANS.append(dict(name=mname, joints=kids, side=side))
bpy.ops.object.mode_set(mode="OBJECT")
BONES = [b.name for b in arm.data.bones]

# ---- geodesic distances on the skin (a multi-source Dijkstra, stopped at `reach`)
me = skin.data; nV = len(me.vertices)
E = np.empty(len(me.edges) * 2, np.int64); me.edges.foreach_get("vertices", E); E = E.reshape(-1, 2)
L = np.linalg.norm(SV[E[:, 0]] - SV[E[:, 1]], axis=1)
ADJ = [[] for _ in range(nV)]
for (a, b), l in zip(E.tolist(), L.tolist()): ADJ[a].append((b, l)); ADJ[b].append((a, l))
from mathutils.kdtree import KDTree
KD = KDTree(nV)
for i, v in enumerate(SV): KD.insert(Vector(v.tolist()), i)
KD.balance()


def seeds(p, k=3):
    return [i for (_, i, _) in KD.find_n(p, k)]


def geo(seed_pts, reach):
    d = np.full(nV, np.inf); h = []
    for p in seed_pts:
        for i in seeds(p):
            dd = (Vector(SV[i].tolist()) - p).length
            if dd < d[i]: d[i] = dd; heapq.heappush(h, (dd, i))
    while h:
        dd, i = heapq.heappop(h)
        if dd > d[i] or dd > reach: continue
        for j, l in ADJ[i]:
            nd = dd + l
            if nd < d[j]: d[j] = nd; heapq.heappush(h, (nd, j))
    return d


def falloff(d, R): x = np.clip(d / R, 0, 1); return (1 - x * x) ** 2


W = {}                                                                   # bone -> weights over the skin's vertices
big = 3 * size
lo_pts = [PTS[k] for k in ("lip_lo.C", "lip_lo.L", "lip_lo.R", "chin.C") if k in PTS]
up_pts = [PTS[k] for k in ("lip_up.C", "lip_up.L", "lip_up.R", "nose.L", "nose.R") if k in PTS]
d_lo, d_up = geo(lo_pts, big), geo(up_pts, big)
raw = np.where(np.isfinite(d_lo) & np.isfinite(d_up), d_up / np.maximum(d_up + d_lo, 1e-9), 0.0)
w_jaw = np.clip((raw - 0.35) / 0.30, 0, 1); w_jaw = w_jaw * w_jaw * (3 - 2 * w_jaw)
jz = J["Jaw"][1]                                                         # (the hinge: jaw.C, or the Jaw pivot placed by hand)
behind = np.clip((SV[:, 1] - (jz.y + 0.6 * r_eye)) / (1.2 * r_eye), 0, 1)   # (behind the hinge: the head's back, the throat)
above = np.clip((SV[:, 2] - (jz.z + 0.5 * r_eye)) / (1.0 * r_eye), 0, 1)
w_jaw *= (1 - behind) * (1 - above)
CTRL = []
for side in ("L", "R"):
    for nm, pk, R in (("Brow.In.", "brow_in.", 1.1), ("Brow.Mid.", "brow_mid.", 1.1), ("Brow.Out.", "brow_out.", 1.1), ("Cheek.", "cheek.", 1.8),
                      ("Nose.", "nose.", 0.9), ("Corner.", "corner.", 1.4), ("Lip.Up.", "lip_up.", 0.9), ("Lip.Lo.", "lip_lo.", 0.9)):
        if nm + side in J: CTRL.append((nm + side, PTS[pk + side], R))
for nm, pk, R in (("Lip.Up.C", "lip_up.C", 0.9), ("Lip.Lo.C", "lip_lo.C", 0.9)):
    if nm in J: CTRL.append((nm, PTS[pk], R))
if RINGS: CTRL = [c_ for c_ in CTRL if not c_[0].startswith(("Lip.", "Corner."))]   # (face rig 2: the ring below)
for nm, p, R in CTRL: W[nm] = falloff(geo([p], R * r_eye), R * r_eye)
if prof.get("mouth_unit"):
    # (with the mouth's own unit) the jaw's own skin is the jaw's: the cheeks' and the nose's wide reach (in eye radii) no
    # longer holds the lower jaw's sides back on the head
    for nm in list(W):
        if nm.startswith(("Cheek.", "Nose.", "Brow.")): W[nm] = W[nm] * (1 - w_jaw)
if RINGS:
    # each ring joint: a falloff from its point (the corners 1.4 eye radii: they take the cheek's edge too; the others 1.4 x
    # the gap to their neighbours), then per vertex only its TWO strongest ring joints (the game keeps 4 weights a vertex:
    # jaw, head, two of the ring), shared in their proportion; on a joint with a roll joint the weight is the roll's
    members = []
    for r_ in RINGS:
        js_ = r_["joints"]
        for i, n in enumerate(js_):
            if any(n == m_[0] for m_ in members): continue
            nb_ = [RP[js_[k]] for k in (i - 1, i + 1) if 0 <= k < len(js_)]
            gap_ = min((RP[n] - q_).length for q_ in nb_) if nb_ else r_eye
            R_ = 1.4 * r_mouth if n.startswith("Corner") else max(0.55 * r_mouth, 1.4 * gap_)
            members.append((n, r_["roll"][i] or n, falloff(geo([RP[n]], R_), R_)))
    F_ = np.array([m_[2] for m_ in members])
    if len(members) > 2:
        cut_ = np.sort(F_, axis=0)[-2]; F_ = np.where(F_ >= cut_[None, :], F_, 0.0)   # (the two strongest)
    tot_ = F_.sum(0); share_ = np.minimum(tot_, 1.0) / np.maximum(tot_, 1e-9)
    for (n, wn, _), f_ in zip(members, F_): W[wn] = f_ * share_
    common.log("face rig 2: the lip ring weighted (%s)" % ", ".join("%s %d" % (wn, int((W[wn] > 0.05).sum())) for _, wn, _ in members))
if "Brow.Mid.L" in J or "Brow.Mid.R" in J:                                # (the brow ridge's skin goes with the brows: wider)
    for nm, p, R in CTRL:
        if nm.startswith("Brow."): W[nm] = falloff(geo([p], 1.5 * r_eye), 1.5 * r_eye)
# ---- the lids, from the eye's OPENING: the skin's rim round the ball (its edge: the cut, or the sculpt's own eye hole)
# is the lid's edge and goes all the way with its lid (weight 1), the skin behind it less and less (geodesic, ~1 r).
# The rim is split into the upper and the lower lid at the line through its two corners (a corner: half each, so it
# stays). The blink turns each lid about that line (through the eye's centre) until they meet a third of the way up the
# opening (the upper lid travels most), with a little overlap. Lid points the person placed (step POINTS) set the lid
# edges' middles instead of the rim.
LE = np.empty(len(me.loops), np.int64); me.loops.foreach_get("edge_index", LE)
EC = np.bincount(LE, minlength=len(me.edges)); BV = np.unique(E[EC == 1].ravel())
placed = set(prof.get("points_placed") or [])
LIDS = {}                                                                # side -> dict(ax, up_q, lo_q, ...)
LIDW = {}
for side, (c, r) in EYES.items():
    cc = np.array(c[:]); dv = SV[BV] - cc if len(BV) else np.zeros((0, 3)); dist = np.linalg.norm(dv, axis=1)
    # (2026-11-26, CHAR-16 slice 5) the rim on THIS eye's side of the face's middle (+X the left): within 1.6 r it took the
    # other eye's inner corner too where the eyes sit close (fox_seg: 1.7 cm apart) - that point became this eye's "inner
    # corner", and the lid's axis, its split into upper / lower and its curves came out skewed
    own_ = (SV[BV][:, 0] * (1.0 if side == "L" else -1.0) > 0) if len(BV) else np.zeros(0, bool)
    rim = BV[(dist < 1.6 * r) & (-dv[:, 1] > -0.35 * r) & own_] if len(BV) else BV
    if len(rim) < 8:
        common.log("eye %s: no opening's rim in the skin (%d edge points): lids from the lid points" % (side, len(rim)))
        brush = float(prof.get("lid_fallback_reach", 1.0)) * r
        for nm, pk, sgn in (("Lid.Up." + side, "lid_up." + side, 1), ("Lid.Lo." + side, "lid_lo." + side, -1)):
            if pk not in PTS: continue
            w = falloff(geo([PTS[pk]], brush), brush)
            dz = (SV[:, 2] - c.z) * sgn; near = np.linalg.norm(SV - cc, axis=1) < 1.8 * r
            LIDW[nm] = w * np.clip(dz / (0.25 * r) + 0.4, 0, 1) * near
        continue
    P = SV[rim] - cc
    sgn_x = 1.0 if side == "L" else -1.0
    inner, outer = P[np.argmin(P[:, 0] * sgn_x)], P[np.argmax(P[:, 0] * sgn_x)]   # (the corners: nearest / furthest from the middle)
    ax = outer - inner if side == "L" else inner - outer; ax = ax / max(np.linalg.norm(ax), 1e-9)   # (+x-ish on both sides)
    f0 = np.array([0.0, -1.0, 0.0]); f0 = f0 - f0.dot(ax) * ax; f0 /= max(np.linalg.norm(f0), 1e-9)
    up0 = np.cross(f0, ax)                                               # (ax = X: up0 = Z)
    h_mid = float(0.5 * (inner.dot(up0) + outer.dot(up0)))               # (the corners' line, in the eye's up)
    hp = P @ up0 - h_mid; along = P @ ax; mid_ax = 0.5 * (inner.dot(ax) + outer.dot(ax)); half = 0.5 * abs(outer.dot(ax) - inner.dot(ax))
    th = np.degrees(np.arctan2(P @ f0, P @ up0))                         # (the angle from straight up, toward the front: down = more)
    middle = np.abs(along - mid_ax) < 0.4 * max(half, 1e-6)
    upm, lom = middle & (hp > 0), middle & (hp < 0)
    if not upm.any() or not lom.any(): upm, lom = hp > 0, hp < 0
    th_up = float(np.median(th[upm])) if upm.any() else 60.0; th_lo = float(np.median(th[lom])) if lom.any() else 120.0
    for pk, which in (("lid_up." + side, "up"), ("lid_lo." + side, "lo")):   # (lid points the person placed win)
        if pk in placed and pk in PTS:
            q_ = np.array(PTS[pk][:]) - cc; t_ = float(np.degrees(np.arctan2(q_ @ f0, q_ @ up0)))
            if which == "up": th_up = t_
            else: th_lo = t_
    if LID_FANS and any(pk_ in placed for pk_ in ("lid_up." + side, "lid_lo." + side)):   # (the rim decides; a lid point
        th_up = float(np.median(th[upm])) if upm.any() else th_up; th_lo = float(np.median(th[lom])) if lom.any() else th_lo   # placed off the middle closed 2/3)
        common.log("eye %s: the lid points placed by hand are not used (face rig 2: the opening's own rim, segment by segment)" % side)
    opening = max(th_lo - th_up, 1.0); ov = 3.5                          # (2 deg left a pinhole where the lids meet)
    a_up, a_lo = 0.65 * opening + ov, 0.35 * opening + ov
    d = geo([Vector(SV[i].tolist()) for i in rim], 1.3 * r)
    R0, R1 = 0.1 * r, 1.0 * r
    f = falloff(np.maximum(d - R0, 0.0), R1 - R0)
    hv = (SV - cc) @ up0 - h_mid
    s_up = np.clip((hv / (0.2 * r) + 1) / 2, 0, 1); s_up = s_up * s_up * (3 - 2 * s_up)
    front = ((-(SV[:, 1] - cc[1])) > -0.6 * r) & (np.linalg.norm(SV - cc, axis=1) < 2.4 * r)
    LIDW["Lid.Up." + side] = f * s_up * front; LIDW["Lid.Lo." + side] = f * (1 - s_up) * front
    FAN = {}
    if LID_FANS:
        # along the lid: 0 at the inner corner, 1 at the outer; each fan joint a hat over its share (they sum to 1), the
        # opening per segment from the rim's own angles (upper / lower, smoothed in bins, read at each joint's place)
        a0_, a1_ = inner.dot(ax), outer.dot(ax)
        den_ = (a1_ - a0_) if abs(a1_ - a0_) > 1e-9 else 1e-9                # (the right eye's axis runs outer -> inner: negative)
        svr_ = ((SV - cc) @ ax - a0_) / den_; sv_ = np.clip(svr_, 0, 1); sr_ = np.clip((P @ ax - a0_) / den_, 0, 1)
        # (past a corner the lid fades out over a quarter of the eye's width: a sculpt's lash flick beyond the outer corner
        # took the outer joint's whole weight and swung down into a fin)
        past_ = np.maximum(np.maximum(svr_ - 1.0, -svr_), 0.0); fade_ = np.clip(1 - past_ / 0.25, 0, 1); fade_ = fade_ * fade_ * (3 - 2 * fade_)
        def curve_(sel):
            if sel.sum() < 3: return None
            xs_ = np.linspace(0, 1, 9); ys_ = []
            for x_ in xs_:
                m_ = sel & (np.abs(sr_ - x_) < 0.12)
                ys_.append(float(np.median(th[m_])) if m_.any() else np.nan)
            ys_ = np.array(ys_); ok_ = ~np.isnan(ys_)
            return (lambda q: float(np.interp(q, xs_[ok_], ys_[ok_]))) if ok_.sum() >= 2 else None
        cu_, cl_ = curve_(hp > 0.05 * r), curve_(hp < -0.05 * r)
        for lid, nf, key_ in (("Up", NFAN[0], "Lid.Up." + side), ("Lo", NFAN[1], "Lid.Lo." + side)):
            pos_ = np.linspace(0, 1, nf); hw_ = 1.0 / max(nf - 1, 1); w0_ = LIDW.pop(key_)
            ops_ = []
            for i, x_ in enumerate(pos_):
                LIDW["Lid.%s%d.%s" % (lid, i, side)] = w0_ * fade_ * np.clip(1 - np.abs(sv_ - x_) / hw_, 0, 1)
                ops_.append(max(cl_(x_) - cu_(x_), 0.0) if (cu_ and cl_) else opening)
            FAN[lid] = ops_
        if cu_ and cl_:                                                  # (the rim's shape for the shut eye's corrective: head_neutral)
            xs_ = [round(float(x_), 4) for x_ in np.linspace(0, 1, 17)]
            FAN["geo"] = dict(axis=[round(float(x_), 6) for x_ in ax], f0=[round(float(x_), 6) for x_ in f0], up0=[round(float(x_), 6) for x_ in up0],
                              a0=float(a0_), den=float(den_), xs=xs_, up=[round(cu_(x_), 3) for x_ in xs_], lo=[round(cl_(x_), 3) for x_ in xs_])
    # the eye shader's lids (CastEye: "n . N > k is under that lid", N on the ball from its centre): a plane fitted to
    # each half of the rim's directions; the socket: where the opening faces
    U = P / np.maximum(np.linalg.norm(P, axis=1), 1e-9)[:, None]

    def lid_plane(sel, toward):
        Q = U[sel]
        if len(Q) < 3: return None
        m = Q.mean(0); n = np.linalg.svd(Q - m)[2][2]
        if n.dot(toward) < 0: n = -n
        return [round(float(x), 6) for x in n] + [round(float(n.dot(m)), 6)]
    sock = U.mean(0); sock = sock / max(np.linalg.norm(sock), 1e-9)
    LIDS[side] = dict(ax=ax, a_up=a_up, a_lo=a_lo, opening=opening, rim=len(rim), fan=FAN, lidUp=lid_plane(hp > 0, up0), lidLo=lid_plane(hp < 0, -up0),
                      socket=[round(float(x), 6) for x in sock], up=[round(float(x), 6) for x in up0])
    common.log("eye %s: the opening %.1f deg (rim of %d edge points); the blink turns the upper lid %.1f, the lower %.1f deg" % (side, opening, len(rim), a_up, a_lo)
               + ("; along the lid (inner -> outer) the opening %s deg" % [round(x_, 1) for x_ in FAN.get("Up", [])] if FAN else ""))
lab = np.zeros(nV, int)
if "role" in me.attributes: me.attributes["role"].data.foreach_get("value", lab)
for side, sgn in (("L", 1), ("R", -1)):
    if "Ear." + side in J:
        ear = ((lab == 5) | (lab == 6)) & (SV[:, 0] * sgn > 0)
        if ear.any():
            d = geo([Vector(v.tolist()) for v in SV[ear][:: max(1, ear.sum() // 60)]], 0.6 * r_eye)
            W["Ear." + side] = np.where(ear, 1.0, falloff(d, 0.6 * r_eye))
# (2026-11-26, CHAR-16 slice 5) each eye's lid joints only on ITS side of the face's middle (+X the left): the weights reach
# a whole eye's radius from the rim along the skin, and on a head whose eyes sit close (fox_seg: the inner corners 1.7 cm
# apart, the radius 4.9 cm) each eye's lids took half of the other eye's inner rim - it could not shut there (a slit: the
# pupil and its highlight showed through the shut eye)
_mid_ = 0.05 * r_eye
for n_ in list(LIDW):
    if n_.endswith(".L") or n_.endswith(".R"):
        sg_ = 1.0 if n_.endswith(".L") else -1.0
        LIDW[n_] = LIDW[n_] * np.clip(SV[:, 0] * sg_ / _mid_ + 0.5, 0.0, 1.0)
# the lids first (their edge goes all the way with them); the other controls share what is left of the whole; the rest:
# head / jaw; the neck at the base
SL = sum(LIDW.values()) if LIDW else np.zeros(nV); TL = np.minimum(SL, 1.0)
for n in LIDW: LIDW[n] = LIDW[n] / np.maximum(SL, 1.0)
T = sum(W.values()) if W else np.zeros(nV)
room = 1 - TL
k_ = np.where(T > room, room / np.maximum(T, 1e-9), 1.0)
for n in W: W[n] = W[n] * k_
W.update(LIDW)
T = sum(W.values()) if W else np.zeros(nV)
rest = 1 - np.minimum(T, 1)
zb = float(SV[:, 2].min()); w_neck = np.clip((zb + 0.1 * size - SV[:, 2]) / (0.08 * size), 0, 1) * rest
ramp_ = np.clip((zb + 0.1 * size - SV[:, 2]) / (0.08 * size), 0, 1)
# (2026-11-25, CHAR-12) the neck's ramp leaves the jaw's own skin alone: on a head whose chin hangs into the ramp (the boy
# rabbit: its chin 1-2.5 cm above the cut, the ramp 4.5 cm) the Neck took half of the chin's middle and the closed mouth
# left it hanging - "the chin stays put" (the owner, 2026-11-25). Profile `neck_takes_jaw: true` = the old ramp.
# The cut itself stays on the Neck (the body's neck meets it there): the jaw's skin goes over to the Neck only in a short
# band above the cut - profile `jaw_throat` (eye radii, default 0.6; a chin that hangs to the cut stretches the throat
# when the mouth closes instead of lifting the join). (A line from the chin to the hinge, tried first, cut the chin's own
# underside on the boy rabbit: the flap again.)
if not prof.get("neck_takes_jaw"):
    TH_ = float(prof.get("jaw_throat", 0.6) or 0.6) * r_eye
    near_cut = np.clip((zb + TH_ - SV[:, 2]) / TH_, 0, 1); near_cut = near_cut * near_cut * (3 - 2 * near_cut)
    w_neck = (ramp_ * (1 - w_jaw) + near_cut * w_jaw) * rest
W["Neck"] = w_neck; rest = rest - w_neck
W["Jaw"] = rest * w_jaw; W["Head"] = rest * (1 - w_jaw)
# ---- an open sculpt: the jaw's closing turn, measured: the lower jaw (its skin and lower lip, in the mouth's middle half)
# turned up about the hinge a degree at a time until its lip comes within 2 mm (per 45 cm of head) of the upper lip.
# Step NEUTRAL offers it as "Close the mouth" (thick lips touch before their edges meet: the lip points' angle overshoots).
MS = dict(prof.get("mouth_scan") or {})
if MS.get("open"):
    wjs = W["Jaw"] + sum(W[n] for n in W if n.startswith("Lip.Lo"))
    half = float(MS.get("half", 0.05)); midx = np.abs(SV[:, 0]) < 0.5 * half
    near_lo = np.linalg.norm(SV - np.array(PTS["lip_lo.C"][:]), axis=1) < 0.9 * r_mouth   # (the lips themselves: the skin round
    near_up = np.linalg.norm(SV - np.array(PTS["lip_up.C"][:]), axis=1) < 0.9 * r_mouth   #  each lip point, not the mouth's inside)
    low = np.nonzero((wjs > 0.5) & midx & near_lo)[0]; upp = np.nonzero((wjs <= 0.5) & midx & near_up & ~near_lo)[0]
    if len(low) > 4 and len(upp) > 4:
        # (point to SURFACE: the upper lip's faces, so a lower-lip vertex cannot slip between two upper vertices 1 cm apart)
        from mathutils.bvhtree import BVHTree
        us = set(upp.tolist()); FV = [list(p.vertices) for p in me.polygons]
        uf = [f for f in FV if all(v in us for v in f)] or [f for f in FV if any(v in us for v in f)]
        BU = BVHTree.FromPolygons([Vector(v.tolist()) for v in SV], uf)
        gap = 0.002 * size / 0.45; close_deg = 0.0; piv_ = np.array(jz[:])
        for deg in np.arange(1.0, 80.0, 0.5):
            a_ = math.radians(-deg); Rx = np.array([[1, 0, 0], [0, math.cos(a_), -math.sin(a_)], [0, math.sin(a_), math.cos(a_)]])
            Pl = (SV[low] - piv_) @ Rx.T + piv_
            if min(BU.find_nearest(Vector(p.tolist()))[3] for p in Pl[:: max(1, len(Pl) // 600)]) < gap: close_deg = float(deg); break
        if close_deg > 0:
            MS["close_deg"] = close_deg; common.merge_save("head", NAME, mouth_scan=MS)
            common.log("open mouth: the lips touch with the jaw turned up %.0f deg (step NEUTRAL: 'Close the mouth')" % close_deg)
for vg in list(skin.vertex_groups): skin.vertex_groups.remove(vg)
for n, w in W.items():
    vg = skin.vertex_groups.new(name=n); idx = np.nonzero(w > 1e-4)[0]
    for i in idx.tolist(): vg.add([i], float(w[i]), "REPLACE")
# ---- the pieces
for o in [x for x in bpy.data.objects if x.type == "MESH" and x is not skin]:
    for vg in list(o.vertex_groups): o.vertex_groups.remove(vg)
    V = meshops.mesh_verts(o); n = o.name
    if n.startswith("EyeBall."): o["rigid"] = "Eye." + n[-1]; continue
    if n.startswith("Brow.") and "Brow.Mid." + n[-1] in J:
        s = n[-1]; xs_ = [PTS["brow_in." + s].x, PTS["brow_mid." + s].x, PTS["brow_out." + s].x]; nms = ["Brow.In." + s, "Brow.Mid." + s, "Brow.Out." + s]
        order_ = np.argsort(xs_); xs_ = np.array(xs_)[order_]; nms = [nms[i] for i in order_]
        for k_i, nm in enumerate(nms):
            w = np.interp(V[:, 0], xs_, np.eye(3)[k_i]); vg = o.vertex_groups.new(name=nm)
            for i in np.nonzero(w > 1e-4)[0].tolist(): vg.add([i], float(w[i]), "REPLACE")
        continue
    if n == "Tongue" and "Tongue.0" in J:
        a, b = PTS["tongue_root.C"], PTS["tongue_tip.C"]; ab = np.array((b - a)[:]); t = np.clip(((V - np.array(a[:])) @ ab) / (ab @ ab), 0, 1) * 3
        for k in range(3):
            w = np.clip(1 - np.abs(t - (k + 0.5)), 0, 1); vg = o.vertex_groups.new(name="Tongue.%d" % k)
            for i in np.nonzero(w > 1e-4)[0].tolist(): vg.add([i], float(w[i]), "REPLACE")
        continue
    o["rigid"] = "Jaw" if n == "TeethLo" else "Head"
for o in [x for x in bpy.data.objects if x.type == "MESH"]:
    if not any(m.type == "ARMATURE" for m in o.modifiers):
        m = o.modifiers.new("Rig", "ARMATURE"); m.object = arm
bpy.ops.wm.save_as_mainfile(filepath=str(common.stage(B, "rig", "blend")))   # (the rigged head as modelled: step NEUTRAL always starts here)
meshes = [o for o in bpy.data.objects if o.type == "MESH"]
castmesh.write(common.stage(B, "rig", "castmesh"), arm, meshes, NAME)
# ---- the library: the face joints, the blink, the eyes
FACE = ["Jaw"] + [n for n in BONES if n.startswith(("Eye.", "Lid.", "Ear."))] + ["Neck", "Head"] + [n for n in BONES if n.startswith(("Brow.", "Cheek.", "Nose.", "Corner.", "Lip.", "Tongue."))]
blink = []; BLINK = {}
if "L" in LIDS and "R" in LIDS:                                          # (one blink for both eyes of a mirrored head: the rim's middle
    for k in ("a_up", "a_lo", "opening"):                                #  is a handful of edge points, and the two sides measured 29 / 40 deg)
        m_ = 0.5 * (LIDS["L"][k] + LIDS["R"][k]); LIDS["L"][k] = LIDS["R"][k] = m_
    for lid_ in ("Up", "Lo"):
        fl_, fr_ = LIDS["L"].get("fan", {}).get(lid_), LIDS["R"].get("fan", {}).get(lid_)
        if fl_ and fr_ and len(fl_) == len(fr_): LIDS["L"]["fan"][lid_] = LIDS["R"]["fan"][lid_] = [0.5 * (a_ + b_) for a_, b_ in zip(fl_, fr_)]
# (2026-11-24, CHAR-11) opt-in, profile `lid_planes_from`: "L" | "R" - the eye shader's lid planes (and socket / up) of one
# side mirrored onto the other (x -> -x). The Moneybin dog's v6 head: each eye's rim mixes its socket's edge with the lid
# shells' edges, and the plane fitted to the left half pointed FORWARD (the whole front of the ball "under the lid": a
# dark eye in the game) while the right one matched the six heads' (up and back).
_LPF = prof.get("lid_planes_from")
if _LPF in ("L", "R") and _LPF in LIDS and ({"L", "R"} - {_LPF}) <= set(LIDS):
    _to = "R" if _LPF == "L" else "L"
    for k in ("socket", "up", "lidUp", "lidLo"):
        v_ = LIDS[_LPF].get(k)
        if v_: LIDS[_to][k] = [-v_[0]] + list(v_[1:])
    common.log("eye %s: the lid planes mirrored from eye %s (profile lid_planes_from)" % (_to, _LPF))
for side, (c, r) in EYES.items():
    if side in LIDS:                                                     # (from the opening's rim: each lid about the corners' line)
        Ld = LIDS[side]; axv = Vector(Ld["ax"].tolist())
        for nm, ang in (("Lid.Up." + side, Ld["a_up"]), ("Lid.Lo." + side, -Ld["a_lo"])):
            q = Quaternion(axv, math.radians(ang)); blink.append(dict(b=nm, q=[q.w, q.x, q.y, q.z]))
        # (face rig 2) each fan joint: what its segment needs on top of the lid's turn (0.65 / 0.35 of ITS opening, the overlap)
        for lid_, k_, sg_ in (("Up", 0.65, 1.0), ("Lo", 0.35, -1.0)):
            for i, op_ in enumerate((Ld.get("fan") or {}).get(lid_, [])):
                extra_ = (k_ * op_ + 3.5) - (Ld["a_up"] if lid_ == "Up" else Ld["a_lo"])
                q = Quaternion(axv, math.radians(sg_ * extra_)); blink.append(dict(b="Lid.%s%d.%s" % (lid_, i, side), q=[q.w, q.x, q.y, q.z]))
        BLINK[side] = dict(up=round(Ld["a_up"], 2), lo=round(Ld["a_lo"], 2), opening=round(Ld["opening"], 2))
    elif "lid_up." + side in PTS and "lid_lo." + side in PTS:
        a, b = PTS["lid_up." + side] - c, PTS["lid_lo." + side] - c
        ang = math.degrees(abs(math.atan2(-a.y, a.z) - math.atan2(-b.y, b.z)))   # (the opening's angle seen from the side, about X)
        upper = float(prof.get("lid_fallback_upper", 0.65 * ang + 2))
        lower = float(prof.get("lid_fallback_lower", 0.35 * ang + 2))
        for nm, a_ in (("Lid.Up." + side, upper), ("Lid.Lo." + side, -lower)):
            q = Quaternion((1, 0, 0), math.radians(a_)); blink.append(dict(b=nm, q=[q.w, q.x, q.y, q.z]))
        BLINK[side] = dict(up=round(upper, 2), lo=round(lower, 2), opening=round(ang, 2))
common.merge_save("head", NAME, blink=BLINK)                             # (step FACES' defaults close the lids by these: a wink = the blink)
fr = prof.get("frame") or {}
eyes = []
for s, (c, r) in EYES.items():                                          # (`ball` names the eye's renderer: without it the game
    e = dict(side=s, ball="EyeBall." + s, gaze=[0.0, -1.0, 0.0], centre=[float(x) for x in c], radius=float(r), converge=0.6)   # draws no iris)
    Ld = LIDS.get(s) or {}
    for k in ("socket", "up", "lidUp", "lidLo"):
        if Ld.get(k): e[k] = Ld[k]
    eyes.append(e)
mouth = PTS.get("lip_up.C", Vector((0, 0, 0))).lerp(PTS.get("lip_lo.C", Vector((0, 0, 0))), 0.5)
common.library(common.stage(B, "rig", "library"), NAME, [(b.name, b.parent.name if b.parent else "", tuple(b.head_local)) for b in arm.data.bones],
               face_bones=FACE, blink=blink, eyes=eyes, jaw_deg=float(prof.get("jaw_deg", 24.0)),
               seat=dict(eyeMid=[0.0, float(EYES["L"][0].y) if "L" in EYES else 0.0, float(EYES["L"][0].z) if "L" in EYES else 0.3 * size], headTop=[0.0, 0.0, size], mouth=[0.0, float(mouth.y), float(mouth.z)]),
               height=size)
for f_ in FANS:                                                      # (the upper lid's entry carries its eye's rim shape)
    g_ = ((LIDS.get(f_["side"]) or {}).get("fan") or {}).get("geo")
    if g_ and f_["name"].startswith("Lid.Up"): f_["geo"] = g_
if RINGS or FANS:
    _lp = common.stage(B, "rig", "library"); _L = json.loads(_lp.read_text(encoding="utf-8")); _L["rings"] = RINGS; _L["fans"] = FANS
    _lp.write_text(json.dumps(_L, indent=1), encoding="utf-8")
# (CHAR-13) the game keeps a vertex's 4 strongest weights: what a 5th and more would have carried, at most
_Wm = np.array([w for w in W.values()]); _Ws = -np.sort(-_Wm, axis=0); _drop = _Ws[4:].sum(0) if len(_Ws) > 4 else np.zeros(nV)
common.log("the 4-weight cap drops at most %.3f of a vertex (%d vertices lose more than 0.05)" % (float(_drop.max()), int((_drop > 0.05).sum())))
summ = {n: int((w > 0.05).sum()) for n, w in W.items()}
common.step_done("head", NAME, "rig", bones=len(BONES), weighted=summ)
common.log("head %s rigged: %d joints; vertices per joint (> 5 %%): %s" % (NAME, len(BONES), json.dumps(summ)))
