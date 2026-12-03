"""(2026-11-21, CHAR-08) Body setup, step POINTS: the body's landmarks (the shared skeleton is built from them) and its
hands' points (each hand's frame for the pose solver), a first guess the person then moves in the Workshop.

  blender -b --python body_points.py -- <body name> [keep=1] [from_cast=<Cast name>]

From build/body_src.blend (step IMPORT; metres, Z up, facing -Y, +X = the character's left). Points (*.L guessed, *.R
their mirror; a profile marked `asymmetric` only stops the Workshop mirroring the person's clicks):
  pelvis spine chest neck head head_top          the trunk's joints up the middle
  shoulder.L elbow.L wrist.L                      the arm
  hip.L knee.L ankle.L toe.L                      the leg
  knuckles.L fingertip.L thumb_base.L thumb_tip.L the hand (with the wrist: its frame - fingers along it, the thumb's
                                                   side, its size - and the finger / thumb joints)
  eye.L mouth nose jaw                            the face (where the old eyes were: a new head goes there)
The guess reads the silhouette: the crotch (the lowest height where the middle is filled), the legs' slices (the knee and the
ankle in the middle of the leg; the ankle over the heel, half the shin's depth in front of the leg's back), the feet's front, the
head's top, the arms by their outermost points. `from_cast=<Name>` takes a frozen cast member's own answers
(CharacterWork/Cast/<Name>/character.json `landmarks` and `hands`, in its source units: x the height, less its centre):
a fixture to test the steps against a body the old pipeline set up. keep=1: the points the person placed stay.
Writes profile.json `points` (+ `points_auto`).
"""
import json
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import common
import meshops

argv = sys.argv[sys.argv.index("--") + 1:]
NAME = argv[0]; OPT = dict(a.split("=", 1) for a in argv[1:])
D = common.folder("body", NAME); B = D / "build"
prof = common.load("body", NAME); H = float(prof.get("height", 1.75))
bpy.ops.wm.open_mainfile(filepath=str(B / "body_src.blend"))
P = meshops.mesh_verts(bpy.data.objects["Skin"])
x, y, z = P[:, 0], P[:, 1], P[:, 2]
import bodyweights
_me = bpy.data.objects["Skin"].data; _E = np.empty(len(_me.edges) * 2, np.int64); _me.edges.foreach_get("vertices", _E)
GRAPH = bodyweights.Graph(len(P), _E.reshape(-1, 2))                     # (the skin's edges: what is joined to what)


def sl(z0, half=0.006):
    return P[np.abs(z - z0) < half * H]


pts = {}
# ---- what is behind the trunk is left out of the legs' guess: a tail hanging behind the legs (the marten's, the fox's)
# filled the middle down to the floor (the crotch was found at 0.23 m) and pulled the legs back
mid_t = P[(z > 0.45 * H) & (z < 0.65 * H)]
y_trunk = float(np.median(mid_t[:, 1])) if len(mid_t) else 0.0
front = y < y_trunk + 0.06 * H
# ---- legs: the crotch is the lowest height where the middle (|x| small) is filled
crotch = 0.45 * H
for zi in np.arange(0.12, 0.75, 0.004) * H:
    s_ = P[front & (np.abs(z - zi) < 0.006 * H)]
    if len(s_) and (np.abs(s_[:, 0]) < 0.012 * H).any(): crotch = float(zi); break
leg = P[front & (x > 0.01 * H) & (z < crotch - 0.01 * H)]
hip_s = leg[np.abs(leg[:, 2] - (crotch - 0.03 * H)) < 0.01 * H]
hx = float(np.median(hip_s[:, 0])) if len(hip_s) else 0.08 * H; hy = float(np.median(hip_s[:, 1])) if len(hip_s) else 0.0
# a middle filled this low is a towel's hem, not the crotch: the cast's hems are at 0.17-0.28 of the height, their hips at
# 0.29-0.44, 0.10-0.18 above the hem (the bear's guess put its hips at the hem, 17 cm low). The hem starts the kilt too.
hem = crotch if crotch < 0.30 * H else None
hipz = crotch + 0.13 * H if hem is not None else crotch + 0.01 * H
pts["hip.L"] = [hx, hy, hipz]
pts["pelvis"] = [0.0, hy, hipz + 0.025 * H]
foot = leg[leg[:, 2] < 0.05 * H]
ax_ = float(np.median(foot[:, 0])) if len(foot) else hx; ay_ = float(np.median(foot[:, 1])) if len(foot) else hy
pts["ankle.L"] = [ax_, ay_ + 0.02 * H, 0.07 * H]
fr = foot[foot[:, 1] <= np.percentile(foot[:, 1], 3)] if len(foot) else foot
pts["toe.L"] = [float(np.median(fr[:, 0])) if len(fr) else ax_, float(fr[:, 1].min()) + 0.015 * H if len(fr) else ay_ - 0.08 * H, 0.02 * H]
kz = 0.5 * (pts["ankle.L"][2] + pts["hip.L"][2]); ks = leg[np.abs(leg[:, 2] - kz) < 0.01 * H]
pts["knee.L"] = [float(np.median(ks[:, 0])) if len(ks) else hx, float(np.median(ks[:, 1])) - 0.01 * H if len(ks) else hy, kz]
# ---- (2026-12-01) the knee and the ankle in the MIDDLE of the leg, the ankle over the heel. The guess above took the median of
# the foot's skin for the ankle (the middle of the foot: 0.53-0.76 of the four cast feet's length from the heel, the shin
# bone outside the shin's front) and the median of a slice with the back of the leg cut off (the `front` filter, meant for
# a tail) for the knee (the bear's on its kneecap skin). The heel then lay outside the leg's capsule and went to the Hips:
# sitting left it at the bench (bodyweights.py). Now, over the skin of the leg's side below the crotch (a known tail left
# out): the knee the middle of its slice (the piece of the slice nearest where the leg is), the ankle half the
# shin's depth in front of the leg's back at the ankle's height. The trunk's line (`hy`) stays as it was, and so does the
# HIP (profile `hip_middle` true centres it too): in the middle of the thigh's top - 11 cm further back on the bear - the
# seated thighs swung up over its shorts and its paws slid off them (rigcheck clay: before / after / hipold, 2026-12-01).
_keep = np.ones(len(P), bool); _tl = prof.get("tail") or {}
try:                                                                      # (the roles the import gave the parts: a tail, a towel)
    from texraster import LABELS
    _ro = np.empty(len(P), np.int32); bpy.data.objects["Skin"].data.attributes["role"].data.foreach_get("value", _ro)
    _keep &= _ro != LABELS.index("cloth")                                 # (a towel in the skin hangs in front of the knees)
    if _tl.get("role"): _keep &= _ro != LABELS.index(_tl["role"])
except Exception as e: common.log("no part roles on the skin (%s): the legs' guess keeps all of it" % e)
if not _tl.get("role") and _tl.get("fade_y") and _tl.get("fade_z"):
    _keep &= ~((y > float(_tl["fade_y"][0])) & (z < float(_tl["fade_z"][1])))
_toe = np.array(pts["toe.L"], float)
# the leg's side up to the hip joint (not the crotch: a towel's hem taken for it is below the beaver's knee)
LEGM = (x > 0.01 * H) & (z < hipz) & _keep
_EE = _E.reshape(-1, 2)


def leg_slice(zq, near):
    """The leg's cross-section at height zq - where the skin's edges cross that plane (the bear's shins have 14 vertices
    in a 4 cm slab: the vertices alone are too few) - split into pieces (outline points within 3.5 % of the height of each
    other); the piece nearest `near` (x, y), its 2nd-98th percentile box: dict(c=middle, lo, hi) - or None."""
    za, zb = z[_EE[:, 0]], z[_EE[:, 1]]
    c_ = ((za - zq) * (zb - zq) < 0) & LEGM[_EE[:, 0]] & LEGM[_EE[:, 1]]
    if c_.sum() < 6: return None
    a_, b_ = _EE[c_, 0], _EE[c_, 1]; t_ = (zq - za[c_]) / (zb[c_] - za[c_])
    Q = P[a_, :2] + (P[b_, :2] - P[a_, :2]) * t_[:, None]
    near_ = np.linalg.norm(Q[:, None] - Q[None], axis=2) < 0.035 * H; lab = -np.ones(len(Q), int); nc = 0
    for i0 in range(len(Q)):
        if lab[i0] >= 0: continue
        lab[i0] = nc; st = [i0]
        while st:
            j0 = st.pop()
            for k_ in np.nonzero(near_[j0] & (lab < 0))[0]: lab[k_] = nc; st.append(int(k_))
        nc += 1
    near = np.asarray(near, float)
    best = min(range(nc), key=lambda c0: float(np.min(np.linalg.norm(Q[lab == c0] - near, axis=1))))
    S_ = Q[lab == best]
    if len(S_) < 5: return None
    lo, hi = np.percentile(S_, 2, axis=0), np.percentile(S_, 98, axis=0)
    return dict(c=(lo + hi) / 2, lo=lo, hi=hi)


_ankz = 0.07 * H
_shin = [s_ for s_ in (leg_slice(_ankz + f * H, _toe[:2]) for f in (0.03, 0.05, 0.07, 0.09)) if s_ is not None]
if _shin:
    _sx = float(np.median([s_["c"][0] for s_ in _shin])); _sd = float(np.median([s_["hi"][1] - s_["lo"][1] for s_ in _shin]))
    _sy = float(np.median([s_["c"][1] for s_ in _shin]))
    _a = leg_slice(_ankz, (_sx, _sy))
    _ay = float(_a["hi"][1]) - 0.5 * _sd if _a is not None else _sy       # (the leg's back there, half the shin's depth forward)
    pts["ankle.L"] = [_sx, _ay if _ay > _toe[1] + 0.03 * H else _sy, _ankz]   # (never at the toes: then the shin's middle)
    if prof.get("hip_middle"):                                            # (off: the hip stays the first guess - see above)
        _h = leg_slice(crotch - 0.03 * H, (hx, hy))
        if _h is not None: pts["hip.L"] = [float(_h["c"][0]), float(_h["c"][1]), hipz]
    kz = 0.5 * (pts["ankle.L"][2] + pts["hip.L"][2])
    _line = 0.5 * (np.array(pts["ankle.L"][:2]) + np.array(pts["hip.L"][:2]))
    _k = leg_slice(kz, _line)
    # the knee left-right in the slice's middle; front-back ON the hip-ankle line (a T-posed leg is straight: thigh and shin
    # in line), kept in the middle half of the slice. (The slice's own middle: the beaver's knee slice runs into its seat,
    # the knee came 11 cm behind the hip and the seated heels smeared again - 359 stretched edges, 214 before.)
    if _k is not None:
        _q = 0.25 * (_k["hi"][1] - _k["lo"][1])
        pts["knee.L"] = [float(_k["c"][0]), float(np.clip(_line[1], _k["lo"][1] + _q, _k["hi"][1] - _q)), kz]
    common.log("the leg's joints in its middle: hip %s, knee %s, ankle %s (the shin %.3f m deep), toe %s"
               % tuple([np.round(pts[k_], 3).tolist() for k_ in ("hip.L", "knee.L", "ankle.L")] + [_sd, np.round(pts["toe.L"], 3).tolist()]))
else:
    common.log("WARNING the leg's skin was not found from its toe: the legs' first guess stays")
# ---- the head and the trunk
top = P[np.abs(x) < 0.08 * H]; zt = float(top[:, 2].max())
# the shoulders: the arms' top - the highest point outside the trunk's width at chest height
mid = P[(np.abs(z - (hipz + 0.6 * (zt - hipz) * 0.6)) < 0.01 * H)]
trunk_w = float(np.percentile(np.abs(mid[:, 0]), 60)) if len(mid) else 0.15 * H
arm_ok = (x > trunk_w * 1.05) & (z > hipz - 0.05 * H)                   # (an arm hanging down: its hand by the thigh, not the thigh)
armv = P[arm_ok]
if len(armv):
    ai = np.nonzero(arm_ok)[0]
    hand_g = int(ai[int(np.argmin(armv[:, 2]))]) if armv[:, 0].max() < 0.45 * H else int(ai[int(np.argmax(armv[:, 0]))])   # (arms down: the lowest; out: the outermost)
    tipA = P[hand_g]
    # the arm: the skin joined to its hand outside the trunk's width (a wide head's cheeks reach past it too, joined to
    # the arm only through the neck) - when that reaches up to a shoulder's height at all (an upper arm lying within the
    # trunk's width stops it at the elbow: the beaver's; then all of it, the cheeks too: its shoulders 22 cm high)
    am_ = GRAPH.flood([hand_g], arm_ok)
    if am_.sum() >= 20 and P[am_][:, 2].max() > 0.45 * H: armv = P[am_]
    shz = float(np.percentile(armv[:, 2], 97)); sh_s = armv[armv[:, 2] > shz - 0.03 * H]
    S = np.array([float(np.percentile(sh_s[:, 0], 20)), float(np.median(sh_s[:, 1])), shz - 0.03 * H])
else:
    tipA = np.array([0.35 * H, 0.0, 0.45 * H]); S = np.array([0.15 * H, 0.0, 0.62 * H])
W_ = S + (tipA - S) * 0.82; E = S + (W_ - S) * 0.5
ARM_CAP = None                                                            # (the arms' capsule, measured below for arms held out)
# ---- ARMS OUT (a T-pose or an A-pose: the fingertip far from the body - the Tripo model the owner makes): in such a pose the
# arms cross the chest's slice above, so the trunk's width came out as wide as the arms and the shoulders were guessed out on
# the arm (the beaver in a T-pose: x 0.67 m, the real one ~0.35), the elbow and wrist bunched toward the hand. Instead, along
# the arm from the fingertip inward: the arm's section is thin, the trunk's thick - the shoulder is where the section first
# grows past twice the arm's; the wrist is the thinnest section between the elbow and the hand; the elbow half way.
# (A T-POSE only: an A-pose - arms 40-50 degrees down, the fingertip 0.36-0.45 of the height out - has its own branch below:
# the arm's axis taken from the skin round the fingertip picked up the hip the hand hangs by.)
if len(armv) and P[arm_ok][:, 0].max() >= 0.45 * H:
    ax_ = tipA.copy(); ax_[0] = 0.0; d_ = tipA - ax_; Lz = float(np.linalg.norm(d_)); u_ = d_ / max(Lz, 1e-9)   # (from the middle line out to the tip)
    rel = P - ax_; al_ = rel @ u_; pp_ = np.linalg.norm(rel - np.outer(al_, u_), axis=1)
    near_ = pp_ < 0.25 * H; step = 0.01 * H; secs = []
    for a0 in np.arange(Lz, 0.05 * H, -step):                            # (from the tip inward)
        m_ = near_ & (np.abs(al_ - a0) < step / 2)
        secs.append((a0, float(np.percentile(pp_[m_], 90)) if m_.sum() >= 6 else np.nan))
    sa = np.array([s_[0] for s_ in secs]); sr = np.array([s_[1] for s_ in secs]); okr = ~np.isnan(sr)
    if okr.sum() > 10:
        arm_r = float(np.nanmedian(sr[(sa > 0.55 * Lz) & okr])) if ((sa > 0.55 * Lz) & okr).any() else float(np.nanmedian(sr))
        a_sh = next((a0 for a0, r_ in zip(sa, sr) if a0 < 0.85 * Lz and not np.isnan(r_) and r_ > 2.0 * arm_r), 0.35 * Lz)
        S2 = ax_ + u_ * a_sh
        rootv = P[near_ & (np.abs(al_ - (a_sh + 0.03 * H)) < 0.02 * H) & (pp_ < 2.0 * arm_r)]   # (the arm's axis just outside the root)
        if len(rootv): S2 = np.array([a_sh * u_[0] + ax_[0], float(np.median(rootv[:, 1])), float(np.median(rootv[:, 2]))])
        span = (sa > a_sh + 0.5 * (Lz - a_sh)) & (sa < a_sh + 0.92 * (Lz - a_sh)) & okr     # (the wrist: the thinnest section there)
        a_wr = float(sa[span][np.argmin(sr[span])]) if span.any() else a_sh + 0.75 * (Lz - a_sh)
        wv = P[near_ & (np.abs(al_ - a_wr) < 0.01 * H) & (pp_ < 2.0 * arm_r)]
        W2 = np.array([a_wr * u_[0] + ax_[0], float(np.median(wv[:, 1])), float(np.median(wv[:, 2]))]) if len(wv) else ax_ + u_ * a_wr
        S, W_ = S2, W2; E = S + (W_ - S) * 0.5
        # the arm's own thickness along it (upper arm, elbow, forearm), for the weights' arm capsule: the default (4.6 % of
        # the height) was a third of the owner's beaver's arm - its outer skin went with the trunk and stayed out in a T as
        # flat sheets in every pose
        def r_at(f):
            a0 = a_sh + f * (a_wr - a_sh); w_ = (sa > a0 - 0.02 * H) & (sa < a0 + 0.02 * H) & okr
            return float(np.nanmax(sr[w_])) if w_.any() else arm_r
        ARM_CAP = [round(min(max(1.2 * r_at(f) / H, 0.03), 0.12), 4) for f in (0.25, 0.55, 0.85)]
        ev = P[near_ & (np.abs(al_ - float((E - ax_) @ u_)) < 0.01 * H) & (pp_ < 2.0 * arm_r)]
        if len(ev): E = np.array([E[0], float(np.median(ev[:, 1])), float(np.median(ev[:, 2]))])
        common.log("arms out: the arm %.3f m thick; the shoulder where the section grows past twice that (%.3f m out), the wrist at its thinnest (%.3f m out)" % (2 * arm_r, S[0], W_[0]))
# ---- ARMS HALF RAISED (2026-11-22, round 8: an A-pose, the fingertip 0.36-0.45 of the height out): rings of equal distance
# over the skin from the fingertip trace the arm's own axis whatever its angle (a straight line out from the middle, as
# above, cuts through the armpit), each ring's centre on the axis, its size the arm's section; where a ring spreads onto
# the trunk the shoulder is reached. The shoulder: the ring before the first one twice the forearm's thickness; the
# wrist: the thinnest ring between; the elbow: the ring half way. (Tested on the owner's T-posed beaver turned into an
# A-pose by its own rig, 40 degrees down: the guess for arms down had the elbow 28 cm and the wrist 44 cm off.)
APOSE = False
if len(armv) and 0.36 * H <= P[arm_ok][:, 0].max() < 0.45 * H:
    import heapq
    import math
    _ai = np.nonzero(arm_ok)[0]; seed_ = int(_ai[int(np.argmax(P[arm_ok][:, 0]))])
    _Pl = P.tolist(); geo = np.full(len(P), np.inf); geo[seed_] = 0.0; _h = [(0.0, seed_)]; _lim = 0.6 * H
    while _h:                                                             # (Dijkstra over the skin's edges, to 0.6 of the height)
        _d, _i = heapq.heappop(_h)
        if _d > geo[_i]: continue
        if _d > _lim: break
        _pi = _Pl[_i]
        for _j in GRAPH.adj[_i]:
            _nd = _d + math.dist(_pi, _Pl[_j])
            if _nd < geo[_j]: geo[_j] = _nd; heapq.heappush(_h, (_nd, _j))
    rstep = 0.01 * H; rings = []
    for d0 in np.arange(0.0, _lim, rstep):
        m_ = (geo >= d0) & (geo < d0 + rstep)
        if m_.sum() < 6: rings.append((float(d0), None, np.nan)); continue
        c_ = P[m_].mean(axis=0); rings.append((float(d0), c_, float(np.percentile(np.linalg.norm(P[m_] - c_, axis=1), 90))))
    # the rings' centres give the arm's AXIS (a line through those of the forearm and the upper arm); along it the sections
    # are measured square to the arm, as for a T-pose, of the skin the fingertip reaches over the arm only (a vertex the
    # skin's path to is much longer than the straight one is the trunk or the hip beside the arm, not the arm)
    cs = np.array([r_[1] for r_ in rings if r_[1] is not None and 0.06 * H <= r_[0] <= 0.30 * H])
    if len(cs) >= 6:
        c0 = cs.mean(axis=0); u_ = np.linalg.svd(cs - c0)[2][0]; tip_ = P[seed_]
        if (tip_ - c0) @ u_ > 0: u_ = -u_                                 # (u_: from the tip toward the shoulder)
        o_ = c0 + u_ * float((tip_ - c0) @ u_)                            # (the tip's foot on the axis)
        rel = P - o_; al_ = rel @ u_; perp_ = rel - np.outer(al_, u_); pp_ = np.linalg.norm(perp_, axis=1)
        sa, sr, sm = [], [], []
        for a0 in np.arange(0.02 * H, 0.6 * H, 0.01 * H):
            m_ = (np.abs(al_ - a0) < 0.005 * H) & (geo < 1.5 * a0 + 0.04 * H) & (pp_ < 0.3 * H)
            sa.append(float(a0)); sr.append(float(np.percentile(pp_[m_], 90)) if m_.sum() >= 6 else np.nan); sm.append(m_)
        sa = np.array(sa); sr = np.array(sr); okr = ~np.isnan(sr)
        fore = (sa > 0.06 * H) & (sa < 0.18 * H) & okr
        if fore.sum() >= 4:
            arm_r = float(np.median(sr[fore]))
            k_sh = next((k for k in range(len(sa)) if sa[k] > 0.15 * H and okr[k] and sr[k] > 2.0 * arm_r), None)

            def joint(a):                                                # (the axis' point there, moved to the section's own middle)
                k = int(np.argmin(np.abs(sa - a))); m_ = sm[k]
                return o_ + u_ * a + (np.median(perp_[m_], axis=0) if m_.sum() >= 6 else 0.0)
            if k_sh is not None:
                a_sh = float(sa[k_sh]); span = (sa > 0.08 * a_sh) & (sa < 0.5 * a_sh) & okr
                a_wr = float(sa[span][np.argmin(sr[span])]) if span.any() else 0.25 * a_sh
                # the elbow and the wrist from the sections; the SHOULDER stays the arm's top (found above, as for arms down:
                # the shoulder is the arm's highest part in any lowered pose). The sections' own shoulder came out 10 cm off
                # on the fixture (the arm bends at the elbow: the forearm's line misses it) and 8 cm off along the upper arm's
                # own axis (a lowered arm closes the armpit: the section grows before the joint); the arm's top: 3.8 cm.
                W_ = joint(a_wr); E = joint(0.5 * (a_sh + a_wr))
                APOSE = True

                def r_at(f):
                    a0 = a_sh + f * (a_wr - a_sh); w_ = (sa > a0 - 0.02 * H) & (sa < a0 + 0.02 * H) & okr
                    return float(np.nanmax(sr[w_])) if w_.any() else arm_r
                ARM_CAP = [round(min(max(1.2 * r_at(f) / H, 0.03), 0.12), 4) for f in (0.25, 0.55, 0.85)]
                common.log("arms half raised: the arm's axis from rings over the skin; the forearm %.3f m thick, the shoulder %.3f m from the tip (%.3f m out), the wrist %.3f m (%.3f m out)"
                           % (2 * arm_r, a_sh, S[0], a_wr, W_[0]))
    if not APOSE: common.log("arms half raised, but no shoulder was found along the arm: the guess for arms down stays")
pts["shoulder.L"] = S.tolist(); pts["elbow.L"] = E.tolist(); pts["wrist.L"] = W_.tolist()
neck_z = S[2] + 0.05 * H                                                  # (the cast: 0.03-0.09 of the height above the shoulders)
# the skull's top on the middle line (between the ears: the ears' tips are not the head's top)
skull = P[(np.abs(x) < 0.02 * H) & (z > neck_z)]; zs = float(skull[:, 2].max()) if len(skull) else zt
pts["neck"] = [0.0, hy, neck_z]; pts["head"] = [0.0, hy, neck_z + 0.04 * H]; pts["head_top"] = [0.0, hy, zs]
pts["chest"] = [0.0, hy, pts["pelvis"][2] + 0.62 * (neck_z - pts["pelvis"][2])]; pts["spine"] = [0.0, hy, pts["pelvis"][2] + 0.3 * (neck_z - pts["pelvis"][2])]
# (2026-12-01, CHAR-18) the chest in the trunk's front-back middle at its height (the skin's edges cut there, within 6 % of
# the height of the middle line - not the arms), the spine on the line from the pelvis to it. All the trunk's joints sat
# at the hips' depth: the bear's chest 127 mm in front of its chest's middle (its back bent about a point near its
# belly). The pelvis, the neck and the head stay where they were (profile `trunk_line: "hips"` keeps the old chest too).
if prof.get("trunk_line") != "hips":
    _cz = pts["chest"][2]; _za, _zb = z[_EE[:, 0]], z[_EE[:, 1]]; _c = (_za - _cz) * (_zb - _cz) < 0
    _t = (_cz - _za[_c]) / (_zb[_c] - _za[_c]); _Q = P[_EE[_c, 0]] + (P[_EE[_c, 1]] - P[_EE[_c, 0]]) * _t[:, None]
    _Q = _Q[np.abs(_Q[:, 0]) < 0.06 * H]
    if len(_Q) >= 6:
        _cy = 0.5 * (float(np.percentile(_Q[:, 1], 2)) + float(np.percentile(_Q[:, 1], 98)))
        pts["chest"][1] = _cy
        _f = (pts["spine"][2] - pts["pelvis"][2]) / max(_cz - pts["pelvis"][2], 1e-6)
        pts["spine"][1] = hy + _f * (_cy - hy)
        common.log("the chest in the trunk's middle: %.3f m (the hips' line %.3f), the spine %.3f" % (_cy, hy, pts["spine"][1]))
# (2026-12-01, CHAR-18) profile `neck_line: "shoulders"`: the neck and the head joints at the shoulders' depth. On the hips'
# line the bear's neck joint sat 13 mm behind its throat's skin: a head turned about its throat dragged the chin's ruff
# across the chest (`character <c> neckcheck`: a 45-degree look 120 -> 6 stretched edges, 70 degrees 282 -> 57, a nod
# 112 -> 0). Set per body after its neck check (the bear and the beaver), not a default yet.
FP_PIVOTS = None
if prof.get("neck_line") == "shoulders":
    # (GAME-08) the joints where they were (the hips' line) kept for the first-person eye: the game rebuilds the eye's path
    # about them (CastActor.FirstPersonEye) - your view does not move when the neck joint does
    FP_PIVOTS = dict(neck=[round(float(c), 5) for c in pts["neck"]], head=[round(float(c), 5) for c in pts["head"]])
    for _k in ("neck", "head", "head_top"): pts[_k][1] = float(S[1])
    common.log("the neck and the head at the shoulders' depth: %.3f m" % float(S[1]))
face = P[(z > neck_z) & (np.abs(x) < 0.15 * H)]
# the eyes: 0.55 of the way from the neck to the skull's top (the cast: 0.48-0.64), 0.04 of the height out, on the face's
# surface there (the snout's tip + 7 cm was inside a long snout)
hz = neck_z + 0.55 * (zs - neck_z)
ex = face[(np.abs(face[:, 0] - 0.04 * H) < 0.012 * H) & (np.abs(face[:, 2] - hz) < 0.02 * H)] if len(face) else face
mid_f = face[np.abs(face[:, 0]) < 0.02 * H] if len(face) else face
tip = mid_f[int(np.argmin(mid_f[:, 1]))] if len(mid_f) else np.array([0.0, -0.1 * H, hz - 0.03 * H])   # (the nose: the face's front)
ey = float(np.percentile(ex[:, 1], 5)) if len(ex) >= 3 else float(tip[1]) + 0.04 * H
pts["eye.L"] = [0.04 * H, ey, hz]; pts["nose"] = [0.0, float(tip[1]), float(tip[2])]
ms = mid_f[np.abs(mid_f[:, 2] - (tip[2] - 0.04 * H)) < 0.01 * H] if len(mid_f) else mid_f   # (the mouth: the front 4 % of the height under the nose)
pts["mouth"] = [0.0, float(ms[:, 1].min()) if len(ms) else float(tip[1]) + 0.02 * H, float(tip[2]) - 0.04 * H]
pts["jaw"] = [0.0, hy, hz - 0.04 * H]


def hand_points(W, E):
    """the hand's four points from its wrist and elbow: the fingertip the farthest point along the arm, the knuckles a
    little over half way, the thumb the hand's most forward point (an arm down or out: the thumb is toward the front)"""
    f = (W - E) / max(np.linalg.norm(W - E), 1e-9)
    d = P - W; along = d @ f; perp = d - np.outer(along, f)
    hv = (along > -0.01 * H) & (np.linalg.norm(perp, axis=1) < 0.06 * H) & (along < 0.14 * H)
    # only the skin reachable from the wrist inside that capsule (a hand hanging by the thigh: the thigh is in the capsule
    # but not joined to the hand - the bear's fingertip was found on its thigh)
    if hv.sum() >= 6:
        seeds = np.argsort(np.linalg.norm(P - W, axis=1))[:8]
        hv = GRAPH.flood(seeds, hv) if any(hv[s] for s in seeds) else hv
    if hv.sum() < 6: return dict(knuckles=(W + f * 0.06 * H), fingertip=(W + f * 0.11 * H), thumb_base=(W + f * 0.03 * H + np.array([0, -0.025 * H, 0])), thumb_tip=(W + f * 0.07 * H + np.array([0, -0.04 * H, 0])))
    Hd = P[hv]; al = along[hv]
    tip = Hd[int(np.argmax(al))]; Lh = float(al.max())
    kn = W + f * 0.55 * Lh
    prox = Hd[(al > 0.2 * Lh) & (al < 0.8 * Lh)]                         # (the thumb's tip: past the wrist's cuff, short of the fingers' ends)
    tt = prox[int(np.argmin(prox[:, 1]))] if len(prox) else W + f * 0.5 * Lh
    tb = W + f * 0.22 * Lh + (tt - (W + f * float((tt - W) @ f))) * 0.45
    return dict(knuckles=kn, fingertip=tip, thumb_base=tb, thumb_tip=tt)


if OPT.get("from_cast"):                                                 # (a fixture: the cast's own answers)
    C = json.loads((common.WORK / "Cast" / OPT["from_cast"] / "character.json").read_text(encoding="utf-8"))
    cx, cy = float(C.get("center_x", 0.0)), float(C.get("center_y", 0.0))
    for k, v in (C.get("landmarks") or {}).items():
        if isinstance(v, list) and len(v) == 3 and not isinstance(v[0], list): pts[k] = (np.array(v, float) * H).tolist()
    hl = (C.get("hands") or {}).get("L") or {}
    if hl.get("wrist"): pts["wrist.L"] = (np.array(hl["wrist"], float) * H).tolist()
    common.log("points from the cast's %s (its centre %.3f %.3f source units: the import's `center` must match)" % (OPT["from_cast"], cx, cy))
# (2026-12-01, GAME-08; profile `elbow_middle` true, opt-in) the ELBOW and the WRIST in the middle of the arm's own section
# (the plane square to the arm through the point: its skin's extent, the middle of the 3rd-97th percentiles): the guesses
# sat 4-8 cm off it (the beaver's elbow 76 mm behind, the bear's 51 mm and its wrist 73 mm, the badger's 38 mm in front),
# so every arm bent off its middle. A point the owner placed (points_placed) is his.
if prof.get("elbow_middle") and not OPT.get("from_cast"):
    _placed = set(prof.get("points_placed") or [])

    def arm_mid(p, ax):
        for _it in range(2):
            rel = P - p; al = rel @ ax; perp = rel - np.outer(al, ax)
            m_ = (np.abs(al) < 0.006 * H) & (np.linalg.norm(perp, axis=1) < 0.10 * H) & (x > 0.02 * H)
            if m_.sum() < 8: return None
            lo, hi = np.percentile(perp[m_], 3, axis=0), np.percentile(perp[m_], 97, axis=0)
            q = p + (lo + hi) / 2
            if np.linalg.norm(q - p) > 0.10 * H: return None
            p = q
        return p
    _S, _E, _W = (np.array(pts[k], float) for k in ("shoulder.L", "elbow.L", "wrist.L"))
    for _k, _p, _ax in (("elbow.L", _E, _W - _S), ("wrist.L", _W, _W - _E)):
        if _k in _placed: continue
        _q = arm_mid(_p, _ax / max(np.linalg.norm(_ax), 1e-9))
        if _q is None: common.log("elbow_middle: no section at %s - left where it was" % _k); continue
        common.log("elbow_middle: %s moved %.0f mm to the arm's middle" % (_k, np.linalg.norm(_q - _p) * 1000))
        pts[_k] = _q.tolist()
for k, v in hand_points(np.array(pts["wrist.L"]), np.array(pts["elbow.L"])).items(): pts[k + ".L"] = [float(c) for c in v]
for k in list(pts):                                                      # (the right side's guess is the left's mirror, always:
    if k.endswith(".L"): v = pts[k]; pts[k[:-2] + ".R"] = [-v[0], v[1], v[2]]   #  `asymmetric` only stops the Workshop mirroring clicks)
pts = {k: [round(float(c), 5) for c in v] for k, v in pts.items()}
prof = common.load("body", NAME)
if OPT.get("keep") == "1": pts.update({k: v for k, v in (prof.get("points") or {}).items() if k in (prof.get("points_placed") or [])})
prof["points"] = pts; prof["points_auto"] = pts
if FP_PIVOTS: prof["fp_pivots"] = FP_PIVOTS
else: prof.pop("fp_pivots", None)
# the limbs' capsules for the weights (bodyweights.py: a limb is the skin reachable from its end inside them), measured on
# THIS model where the profile has none of its own (or only a measured one): the defaults (the cast's slim limbs) were a
# third of the owner's beaver's arm and left the arm's outer skin to the trunk - flat sheets in every pose. Legs: each
# point's slice on its side, the 90th percentile of the distance from the point, x 1.15; arms held out: the section above.
def leg_r(k):
    q = np.array(pts[k], float); sl_ = P[(np.abs(z - q[2]) < 0.012 * H) & (x > 0.0) & (np.hypot(x - q[0], y - q[1]) < 0.12 * H)]
    return float(np.percentile(np.hypot(sl_[:, 0] - q[0], sl_[:, 1] - q[1]), 80)) if len(sl_) >= 6 else None
if not OPT.get("from_cast"):
    lr_ = [leg_r(k) for k in ("hip.L", "knee.L", "ankle.L", "toe.L")]
    if all(r_ is not None for r_ in lr_) and (prof.get("leg_capsule") is None or prof.get("leg_capsule_auto")):
        prof["leg_capsule"] = [round(min(max(1.15 * r_ / H, 0.03), 0.12), 4) for r_ in lr_]; prof["leg_capsule_auto"] = True
    if ARM_CAP and (prof.get("arm_capsule") is None or prof.get("arm_capsule_auto")):
        prof["arm_capsule"] = ARM_CAP; prof["arm_capsule_auto"] = True
    common.log("the limbs' capsules (of the height): arms %s, legs %s" % (prof.get("arm_capsule", "default"), prof.get("leg_capsule", "default")))
if hem is not None and "towel" not in prof and not OPT.get("from_cast"):   # (a first kilt from the hem; the Workshop's sliders move it, its box removes it)
    prof["towel"] = dict(z=[round(hem / H - 0.008, 4), round(min(hipz / H + 0.1, 0.56), 4)], back_follow=0.15)
    common.log("a towel's hem at %.3f m: the towel set as a kilt from there to %.3f m" % (hem, prof["towel"]["z"][1] * H))
if OPT.get("from_cast"):                                                 # (the fixture: the cast's seat and acting answers too)
    for k_ in ("sit_forward", "seat_h", "acting", "car_scale", "arm_capsule", "leg_capsule", "towel"):
        if C.get(k_) is not None: prof[k_] = C[k_]
common.save("body", NAME, prof)
# (2026-11-22, round 7) not a T-pose: the guess above is made for arms DOWN (the cast's Tripo models: hands at the hips); an
# A-pose (arms half raised: the fingertip ~0.41 of the height out; the hands-on-hips beaver reaches 0.34, a T-pose 0.48) gets
# its hands guessed at the hips. Said in the POINTS step (profile steps.points.warn: the Creator shows it), the points are
# then the owner's to click. (Round 8: an A-pose is guessed along the arm - the branch above - and only asked to be checked;
# `creator.sh body <T-posed body> aposecheck` measures it: the shoulder 3.8, the elbow 1.4-1.8, the wrist 2.5 cm off.)
reach_ = float(P[arm_ok][:, 0].max()) / H if arm_ok.any() else 0.0
warn_ = ""
if APOSE:
    warn_ = "An A-pose (the arms reach %.2f of the height out): the arm points were guessed along the arms' own length - check the shoulder, elbow and wrist points (a T-pose model is guessed best)." % reach_
    common.log("NOTE " + warn_)
elif reach_ < 0.45:
    warn_ = ("The arms reach %.2f of the height out: not a T-pose. The guess is made for arms DOWN (hands at the hips)%s - check the shoulder, elbow and wrist points and click them where they are (a T-pose model is guessed best)."
             % (reach_, "; this looks like an A-POSE (arms half raised), so the arm points are likely wrong" if reach_ >= 0.36 else ""))
    common.log("WARNING " + warn_)
common.step_done("body", NAME, "points", guessed=len(pts), warn=warn_)
common.log("body %s: %d points (crotch at %.3f m, the shoulders at %.3f m)" % (NAME, len(pts), crotch, S[2]))
