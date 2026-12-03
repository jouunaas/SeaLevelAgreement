"""(2026-11-20, CHAR-08) Head setup, step NEUTRAL (Apply): the resting face the person posed, baked into the head.

  blender -b --python head_neutral.py -- <head name>

profile.json `poses_armature.neutral` = per joint a rotation (w, x, y, z) about its rest head in armature axes (the
Workshop writes it). From build/head_rig.blend (the rigged head as modelled), every time: a bake again never stacks.
The rig is posed with it, the meshes are deformed by it and kept as their new rest, and the pose becomes the joints'
rest (the game's rule: the bind IS the neutral face).
A head modelled with its mouth OPEN (step POINTS found an opening) and closed by the Jaw: `jawOpenFix` (the CHAR-07
sculpt method) - a shape key the game drives with the jaw's opening, so that with the jaw at `open_at` (0.75) of its
range the mouth is the MODELLED one again: the sculpt with only the neutral's non-mouth joints posed (brows, lids, ears
... stay as the neutral put them; the jaw, lips, corners and tongue go back to the sculpt). Per vertex, A = its skinning
at that jaw angle by the game's own weights (the 4 biggest, summing to 1: what the .castmesh and the FBX carry), the key
K = (A^-1 * S - N) / open_at (S that sculpt, N the baked rest). jawDeg = the closing angle / open_at. The script checks
it: the game's skinning of N + open_at * K against S (printed in mm).
Writes build/head_neutral.blend, head_neutral.castmesh + head_neutral_library.json, profile jaw_deg / open_at, steps.neutral.
"""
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

NAME = sys.argv[sys.argv.index("--") + 1]
D = common.folder("head", NAME); B = D / "build"
prof = common.load("head", NAME); size = float(prof.get("size", 0.45))
NP = ((prof.get("poses_armature") or {}).get("neutral")) or {}
OPEN_AT = float(prof.get("open_at", 0.75))
TUCK = float(prof.get("chin_tuck", 0) or 0)
CAST_SRC = common.WORK / "Cast" / "src"
if str(CAST_SRC) not in sys.path: sys.path.insert(0, str(CAST_SRC))
import jawfix
import shape_layer
import weights_layer
# (2026-11-25, CHAR-12) the last bake's GENERATED rest (before the head's shape layer): the head's Workshop layers are keyed
# to it, and a new bake (a moved hinge, another closing turn) moves it by centimetres - the layers are re-keyed by vertex.
REST_NPZ = B / "head_neutral_rest.npz"; OLD_REST = {}
if REST_NPZ.exists():
    with np.load(REST_NPZ) as z_: OLD_REST = {k: z_[k] for k in z_.files}
elif common.stage(B, "neutral", "blend").exists():                      # (a bake before CHAR-12: no layer was ever laid on)
    bpy.ops.wm.open_mainfile(filepath=str(common.stage(B, "neutral", "blend")))
    OLD_REST = {o.name: np.array([v.co[:] for v in o.data.vertices]) for o in bpy.data.objects if o.type == "MESH"}
OLD_JAW_DEG = float(prof["jaw_deg"]) if "jaw_deg" in prof and "neutral_baked" in (prof.get("poses") or {}) else None   # (a bake before: the faces were posed on its opening; RIG marks NEUTRAL stale)
bpy.ops.wm.open_mainfile(filepath=str(common.stage(B, "rig", "blend")))   # (always the rigged head as modelled)
arm = bpy.data.objects["Rig"]; meshes = [o for o in bpy.data.objects if o.type == "MESH"]
BONES = {b.name for b in arm.data.bones}
# rigid pieces get their joint as a full weight (the armature deforms them like the skin)
for o in meshes:
    if not o.vertex_groups and o.get("rigid"):
        vg = o.vertex_groups.new(name=o["rigid"]); vg.add(list(range(len(o.data.vertices))), 1.0, "REPLACE")
    if not any(m.type == "ARMATURE" for m in o.modifiers): m = o.modifiers.new("Rig", "ARMATURE"); m.object = arm
S = {o.name: np.array([v.co[:] for v in o.data.vertices]) for o in meshes}           # the sculpt (rest as modelled)


def mouth_joint(j): return j == "Jaw" or j.startswith(("Lip.", "Corner.", "Tongue."))


def posed(qs):
    """the meshes' vertices (object space) with the rig posed: per joint a rotation about its rest head, armature axes
    (basis = R_rest^-1 Q R_rest)"""
    for pb in arm.pose.bones: pb.rotation_mode = "QUATERNION"; pb.rotation_quaternion = Quaternion()
    for j, q in qs.items():
        pb = arm.pose.bones.get(j)
        if pb: R = pb.bone.matrix_local.to_quaternion(); pb.rotation_quaternion = R.inverted() @ Quaternion(q) @ R
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get(); out = {}
    for o in meshes:
        ev = o.evaluated_get(dg); me = ev.to_mesh(); out[o.name] = np.array([v.co[:] for v in me.vertices]); ev.to_mesh_clear()
    return out


# ---- is it an open sculpt the neutral closes?
jaw_q = Quaternion(NP["Jaw"]) if "Jaw" in NP else None
theta = 0.0
if jaw_q is not None:
    ax, ang = jaw_q.to_axis_angle(); theta = ang * (1 if ax.x < 0 else -1)          # (the closing angle: about -X)
mouth_open = bool((prof.get("mouth_scan") or {}).get("open"))
OPENFIX = mouth_open and theta > math.radians(2)
S2 = posed({j: q for j, q in NP.items() if not mouth_joint(j)}) if OPENFIX else None   # what the open mouth comes back to
NEW = posed(NP)                                                          # the resting face
UJ = jawfix.under_jaw(arm); W0 = {o.name: jawfix.share(o, arm, UJ) for o in meshes}   # (the jaw's share, as generated)
# ---- (2026-11-25, CHAR-12) opt-in, profile `chin_tuck` (0..1): the closed mouth from CLOSING weights - the jaw's share
# eased down from its lower lip to the jaw's lowest skin, so the lips meet but the chin rises less: the jaw under the mouth
# comes out shorter (a turned open sculpt kept its whole open length under the closed lips: a long, square chin). Only the
# resting face changes; the game's weights stay, and the open mouth is still the sculpt (the corrective below is fitted to
# this rest).
if OPENFIX and TUCK > 0 and "Skin" in NEW and "lip_lo.C" in (prof.get("points") or {}):
    lipz = float(prof["points"]["lip_lo.C"][2]); A_INV0 = np.array(arm.matrix_world.inverted())
    sk = next(o for o in meshes if o.name == "Skin"); Ms = A_INV0 @ np.array(sk.matrix_world)
    Sk = S2["Skin"] @ Ms[:3, :3].T + Ms[:3, 3]; sel_ = W0["Skin"] > 0.3
    zmin = float(Sk[sel_, 2].min()) if sel_.any() else lipz - 0.05; H = max(lipz - zmin, 1e-3)
    for o in meshes:
        Mo = A_INV0 @ np.array(o.matrix_world); X = S2[o.name] @ Mo[:3, :3].T + Mo[:3, 3]
        h = np.clip((lipz - X[:, 2]) / H, 0, 1); g = 1 - TUCK * h * h * (3 - 2 * h)
        Lc, tc = jawfix.opening(arm, o, -theta)                          # (the closing turn, in o's axes)
        Y = S2[o.name] @ Lc.T + tc
        NEW[o.name] = NEW[o.name] + (W0[o.name] * g - W0[o.name])[:, None] * (Y - S2[o.name])
    common.log("chin tuck %.2f: the closed jaw's skin under the lower lip rises %.0f%% less at its lowest (%.1f mm of jaw under the lip)" % (TUCK, TUCK * 100, H * 1000))


# ---- the head's own Workshop layers (2026-11-25, CHAR-12; before, saved on a head they reached nothing): re-keyed to this
# bake's generated rest by vertex when the last bake moved it (a new hinge, another closing turn), laid on below
def rekey(path_, kind):
    if not path_.exists() or not OLD_REST: return
    D_ = json.loads(path_.read_text(encoding="utf-8")); moved_ = 0; total_ = 0
    parts_ = D_.get("parts", []) if kind == "weights" else [pp for L_ in D_.get("layers", []) for pp in L_.get("parts", [])]
    from mathutils import kdtree
    for part_ in parts_:
        nm_ = part_.get("name"); n_ = int(part_.get("n", 0))
        if nm_ not in OLD_REST or nm_ not in NEW or n_ == 0 or len(OLD_REST[nm_]) != len(NEW[nm_]): continue
        O_ = OLD_REST[nm_]; kd_ = kdtree.KDTree(len(O_))
        for i_, v_ in enumerate(O_): kd_.insert(Vector(v_.tolist()), i_)
        kd_.balance(); P_ = part_["p"]
        for k_ in range(n_):
            _c, i_, d_ = kd_.find(Vector(P_[k_ * 3:k_ * 3 + 3])); total_ += 1
            if i_ is None or d_ > 1e-4: continue
            q_ = NEW[nm_][i_]
            if np.abs(q_ - O_[i_]).max() > 1e-7: moved_ += 1
            P_[k_ * 3:k_ * 3 + 3] = [round(float(x), 7) for x in q_]
    if moved_:
        import datetime, shutil
        hist_ = path_.parent / "history"; hist_.mkdir(exist_ok=True)
        shutil.copy2(path_, hist_ / (datetime.datetime.now().strftime("%Y%m%d-%H%M%S") + "_" + path_.stem + "_before_rekey.json"))
        path_.write_text(json.dumps(D_, separators=(",", ":")), encoding="utf-8")
        common.log("%s: %d of %d saved points moved with the new resting face (re-keyed by vertex; the old file is in tune/history)" % (path_.name, moved_, total_))


rekey(weights_layer.path(D), "weights"); rekey(shape_layer.path(D), "shape")
# ---- the pose becomes the rest: joints, then the meshes' own coordinates
bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode="POSE"); bpy.ops.pose.select_all(action="SELECT")
bpy.ops.pose.armature_apply(selected=False); bpy.ops.object.mode_set(mode="OBJECT")
for pb in arm.pose.bones: pb.rotation_quaternion = Quaternion()
for o in meshes:
    if o.data.shape_keys: o.shape_key_clear()
    o.data.vertices.foreach_set("co", NEW[o.name].astype(np.float32).ravel()); o.data.update()
np.savez(REST_NPZ, **{o.name: NEW[o.name].astype(np.float64) for o in meshes})   # (the generated rest: the next bake re-keys to it)
# the weights the person painted (the head's Weights tab: the Jaw and the lids are free on a head), then the shape they
# sculpted (the head's Shape tab: the resting face; on the jaw's skin it shapes the CLOSED mouth only, elsewhere every pose)
WL = weights_layer.apply(meshes, arm, D, log=common.log, rewrite=False, free=("Jaw", "Lid."), settle=True)
SH = shape_layer.apply(meshes, D, log=common.log, rewrite=False)
if SH["faces"]: common.log("shape layer: the face layers (%s) are not laid on a head yet: sculpt them on the character" % ", ".join(SH["faces"]))
NOW = {o.name: np.array([v.co[:] for v in o.data.vertices]) for o in meshes}
# ---- the open sculpt as the jaw's corrective, fitted to THESE weights and this rest
jaw_deg = float(prof.get("jaw_deg", 24.0)); made_fix = False; err = {}
# (2026-11-26, CHAR-16 step 1-lite) the shape layer is taken off the open mouth only ROUND THE LIPS (a fix to the closed
# mouth there must not reshape the open one); on the rest of the jaw's skin - the chin, the jowls, the throat - it stays in
# the open mouth too, so fur relief smoothed off the chin does not spring back as the mouth opens. The lips' zone: within
# 0.35 of the mouth's width of its rim (the head's lip points), fading out to 0.6.
_pts = prof.get("points") or {}
_rim = [_pts[k] for k in ("lip_up.C", "lip_up.L", "corner.L", "lip_lo.L", "lip_lo.C", "lip_lo.R", "corner.R", "lip_up.R") if k in _pts]
def mouth_zone(o, X):
    if len(_rim) < 4: return np.ones(len(X))                               # (no lip points: as before, off the whole jaw)
    Mi = o.matrix_world.inverted(); Q = np.array([(Mi @ Vector(p))[:] for p in _rim])
    w_ = float(np.ptp(Q, axis=0).max()); d = np.min(np.linalg.norm(X[:, None, :] - Q[None, :, :], axis=2), axis=1)
    t = np.clip((d - 0.35 * w_) / max(0.25 * w_, 1e-6), 0, 1); return 1.0 - t * t * (3 - 2 * t)
if OPENFIX:
    jaw_deg = math.degrees(theta) / OPEN_AT
    for o in meshes:
        wj = jawfix.share(o, arm, UJ); Nn = NOW[o.name]; off = Nn - NEW[o.name]
        mz = mouth_zone(o, NEW[o.name])
        Tn = S2[o.name] + (1 - wj * mz)[:, None] * off                   # (the open target: the sculpt, with the shape layer off the jaw ROUND THE LIPS only)
        if (np.abs(off).max(1) > 1e-6).any(): common.log("shape layer on %s: kept in the open mouth on %d points of the jaw's skin away from the lips" % (o.name, int(((np.abs(off).max(1) > 1e-6) & (wj > 0.01) & (mz < 0.5)).sum())))
        w0 = W0[o.name]                                                  # (the jaw's share as generated: the sculpt is fitted to it)
        moved = (w0 > 1e-4) | (wj > 1e-4) | (np.abs(Tn - Nn).max(1) > 1e-6)
        if not moved.any(): continue
        Lj, tj = jawfix.opening(arm, o, theta)
        K = np.zeros_like(Nn); idx = np.nonzero(moved)[0]
        K[idx] = jawfix.solve(Nn[idx], Tn[idx], w0[idx], Lj, tj, OPEN_AT)
        # (2026-11-26) then the weights painted in the Workshop decide how much each point opens: one painted off the jaw
        # stays put (fitted straight to the sculpt with them, the throat he took off the jaw still opened 93 mm - the bear)
        K, Tn = jawfix.retarget(Nn, K, w0, wj, Lj, tj, OPEN_AT)
        if (np.abs(wj - w0) > 1e-4).any(): common.log("open mouth on %s: %d points' jaw share painted (%d off the jaw): they open by their weights" % (
            o.name, int((np.abs(wj - w0) > 1e-4).sum()), int(((wj < 0.005) & (w0 > 0.005)).sum())))
        if np.abs(K).max() < 1e-6: continue
        if not o.data.shape_keys: o.shape_key_add(name="Basis")
        kb = o.shape_key_add(name="jawOpenFix"); kb.data.foreach_set("co", (Nn + K).astype(np.float32).ravel()); kb.value = 0.0; made_fix = True   # (a new key comes at 1: at 0, nothing evaluated later mixes it in)
        # the check: the game's skinning of the key at open_at against the open target
        err[o.name] = round(float(np.linalg.norm(jawfix.skin(Nn + OPEN_AT * K, wj, Lj, tj) - Tn, axis=1).max()) * 1000, 3)
    common.log("open mouth: closed by %.1f deg; jawDeg %.1f (open_at %.2f); jawOpenFix %s; at open_at off the sculpt by (max mm) %s"
               % (math.degrees(theta), jaw_deg, OPEN_AT, "made" if made_fix else "not needed", json.dumps(err)))
# ---- (2026-11-25, CHAR-13) face rig 2: the shut eye exact - "lidSkinFixLeft / Right", a corrective the game drives with the
# upper lid's closing (squared; CastActor's lidFix). Shut, each lid point is TURNED about the eye's centre by its own blend of
# its lid joints' turns (a true turn: it stays on the ball; the blend varies smoothly along the lid: no fold at a corner) -
# where the joints' linear skinning cut across the ball (the lid sank 2.7 mm, the ball poked through) and five segments
# folded the outer corner. The key: what the skinning at the full blink must start from to land there.
_RL = json.loads(common.stage(B, "rig", "library").read_text(encoding="utf-8"))
if _RL.get("fans") and "Skin" in [o.name for o in meshes]:
    sk_ = next(o for o in meshes if o.name == "Skin"); n_ = len(sk_.data.vertices)
    BQ_ = {e["b"]: Quaternion(e["q"]) for e in (_RL.get("blink") or [])}
    gi_ = {g.index: g.name for g in sk_.vertex_groups}; bones_ = {b.name for b in arm.data.bones}
    Wv_ = [dict() for _ in range(n_)]
    for v in sk_.data.vertices:                                          # (the game's weights: the 4 biggest, normalised)
        gs_ = sorted(((g.weight, gi_.get(g.group)) for g in v.groups if g.weight > 1e-5 and gi_.get(g.group) in bones_), reverse=True)[:4]
        t_ = sum(x for x, _ in gs_)
        if t_ > 0: Wv_[v.index] = {nm: x / t_ for x, nm in gs_}
    if sk_.data.shape_keys: _N = np.empty(n_ * 3, np.float32); sk_.data.shape_keys.reference_key.data.foreach_get("co", _N); _N = _N.reshape(n_, 3).astype(float)
    else: _N = np.array([v.co[:] for v in sk_.data.vertices])
    Mo_ = np.array(arm.matrix_world.inverted()) @ np.array(sk_.matrix_world); Mi_ = np.linalg.inv(Mo_)
    Na_ = _N @ Mo_[:3, :3].T + Mo_[:3, 3]                                # (armature space: the joints' frame)
    # (2026-11-26, CHAR-16 slice 5) the shut lid a little OFF the ball: a point that rests touching the eye ended its true turn
    # exactly on it, and the flat triangles between such points cut into the ball - in the game the shut eye showed through
    # the lid (its dark iris and its highlight in holes). Every shut point in front of the eye's middle is kept at least
    # (1 + lid_margin) x the fitted eye's radius from its centre (profile `lid_margin`, default 0.08: at 0.03 the ball still poked
    # through the middle of the fox's big flat lid triangles - their corners clear, their middles not).
    LID_MARGIN = float(prof.get("lid_margin", 0.08)); _EY = common.fitted_eyes(prof); _MS = float(np.linalg.norm(Mo_[:3, 0]))
    LID_RIGID = bool(prof.get("lid_rigid", False))                       # (True: each lid as one piece - tried 2026-11-26: the holes stayed, a seam came)
    for side, keyname in (("L", "lidSkinFixLeft"), ("R", "lidSkinFixRight")):
        mU = "Lid.Up." + side
        if mU not in BQ_ or mU not in arm.data.bones: continue
        c_ = np.array(arm.data.bones[mU].head_local[:]); ax_ = np.array(BQ_[mU].axis[:]); ax_ /= max(np.linalg.norm(ax_), 1e-9)
        def sang(q):                                                     # (the signed turn about this eye's axis, degrees)
            return math.degrees(2.0 * math.atan2(float(np.dot([q.x, q.y, q.z], ax_)), q.w))
        tot_ = {}
        for nm, q in BQ_.items():
            if not nm.endswith("." + side) or not nm.startswith("Lid."): continue
            base_ = "Lid.Up." + side if nm.startswith("Lid.Up") else "Lid.Lo." + side
            tot_[nm] = sang(q) + (sang(BQ_[base_]) if nm != base_ and base_ in BQ_ else 0.0)
        def R_(deg):
            return np.array(Matrix.Rotation(math.radians(deg), 3, Vector(ax_.tolist())))
        G_ = next((f_.get("geo") for f_ in _RL["fans"] if f_.get("name") == mU and f_.get("geo")), None)
        if G_:                                                           # (the rim's own frame: the eye's axis, its up and front)
            gax_, gf0_, gup_ = np.array(G_["axis"]), np.array(G_["f0"]), np.array(G_["up0"])
        K_ = np.zeros((n_, 3)); moved_ = 0; pushed_ = 0
        # (2026-11-26, CHAR-16 slice 5) the rim's OWN angles: each rim point of this eye's opening goes to the meeting line by its
        # own angle (the smoothed curve left points that sat off it short of the line: openings in the shut eye - the lid
        # check's red eyeball); the skin near the rim turns with its nearest rim point, blended into the curve's turn over
        # rim_band x the eye's radius (profile `rim_band`, 0.15; 0 = the curve only, as before)
        RIM_BAND = float(prof.get("rim_band", 0.15)); rimP_ = rimTh_ = None
        if G_ and RIM_BAND > 0 and side in _EY:
            _me = sk_.data; _E = np.empty(len(_me.edges) * 2, np.int64); _me.edges.foreach_get("vertices", _E); _E = _E.reshape(-1, 2)
            _LE = np.empty(len(_me.loops), np.int64); _me.loops.foreach_get("edge_index", _LE); _EC = np.bincount(_LE, minlength=len(_me.edges))
            _BV = np.unique(_E[_EC == 1].ravel()); _ce = Mo_[:3, :3] @ np.array(_EY[side][0], float) + Mo_[:3, 3]; _re = float(_EY[side][1]) * _MS
            _dv = Na_[_BV] - _ce; _sel = (np.linalg.norm(_dv, axis=1) < 1.6 * _re) & (-_dv[:, 1] > -0.35 * _re) & (Na_[_BV][:, 0] * (1.0 if side == "L" else -1.0) > 0)
            _rim = _BV[_sel]
            if len(_rim) >= 8:
                _th = []
                for j_ in _rim:
                    rel_ = Na_[j_] - c_; a_ = math.degrees(math.atan2(float(rel_ @ gf0_), float(rel_ @ gup_)))
                    sx_ = float(np.clip((rel_ @ gax_ - G_["a0"]) / G_["den"], 0, 1))
                    tu_, tl_ = float(np.interp(sx_, G_["xs"], G_["up"])), float(np.interp(sx_, G_["xs"], G_["lo"])); m_ = tu_ + 0.65 * max(tl_ - tu_, 0.0)
                    _th.append(m_ - a_)
                rimP_, rimTh_ = Na_[_rim], np.array(_th); rimR_ = _re
        ec_ = None
        if side in _EY and LID_MARGIN > 0:
            ec_ = Mo_[:3, :3] @ np.array(_EY[side][0], float) + Mo_[:3, 3]; er_ = float(_EY[side][1]) * _MS * (1.0 + LID_MARGIN)
        for i in range(n_):
            w_ = Wv_[i]; lw_ = {nm: x for nm, x in w_.items() if nm in tot_}
            sw_ = sum(lw_.values())
            if sw_ < 1e-3: continue
            th_ = sum(x * tot_[nm] for nm, x in lw_.items())
            if G_:
                # the opening squeezed shut along the lid: where the upper edge is (tu) and the lower (tl) at this place
                # along it, both go to the line between (0.65 of the way down); the skin between them (the corners) onto it;
                # the skin further off follows by its lid weight
                rel_ = Na_[i] - c_; a_ = math.degrees(math.atan2(float(rel_ @ gf0_), float(rel_ @ gup_)))
                sx_ = float(np.clip((rel_ @ gax_ - G_["a0"]) / G_["den"], 0, 1))
                tu_, tl_ = float(np.interp(sx_, G_["xs"], G_["up"])), float(np.interp(sx_, G_["xs"], G_["lo"])); m_ = tu_ + 0.65 * max(tl_ - tu_, 0.0)
                if LID_RIGID:
                    # (2026-11-26, CHAR-16 slice 5) each lid turned as ONE piece by its weights: the upper lid's edge to the
                    # line, its inner side and its outer side alike - by the angle, the edge's inner side (inside the opening)
                    # turned less than the outer one and folded under it: holes in the shut lid (the game culls the folded
                    # triangles' backs; the eye showed through - a green-tinted lid had dark holes in it)
                    upw_ = sum(x for nm, x in lw_.items() if nm.startswith("Lid.Up")); low_ = sw_ - upw_
                    th_ = upw_ * (m_ - tu_) - low_ * (tl_ - m_)
                else:
                    th_ = sw_ * ((m_ - tu_) if a_ <= tu_ else -(tl_ - m_) if a_ >= tl_ else (m_ - a_))
                if rimP_ is not None:
                    dr_ = np.linalg.norm(rimP_ - Na_[i], axis=1); k_ = int(np.argmin(dr_))
                    bw_ = 1.0 - min(float(dr_[k_]) / max(RIM_BAND * rimR_, 1e-9), 1.0); bw_ = bw_ * bw_ * (3 - 2 * bw_)
                    if bw_ > 0: th_ = th_ * (1 - bw_) + float(rimTh_[k_]) * bw_
            T_ = c_ + R_(th_) @ (Na_[i] - c_)                            # (the true turn: on the ball)
            if ec_ is not None:                                          # (... and off it by the margin, in front of its middle: -Y the front)
                d_ = T_ - ec_; dl_ = float(np.linalg.norm(d_))
                if 1e-9 < dl_ < er_ and float(d_[1]) < 0.0: T_ = ec_ + d_ / dl_ * er_; pushed_ += 1
            M_ = (1 - sw_) * np.eye(3) + sum(x * R_(tot_[nm]) for nm, x in lw_.items())
            P_ = np.linalg.solve(M_, T_ - c_) + c_
            K_[i] = (Mi_[:3, :3] @ (P_ - Na_[i])); moved_ += 1
        if moved_ == 0 or np.abs(K_).max() < 1e-7: continue
        if not sk_.data.shape_keys: sk_.shape_key_add(name="Basis")
        kb_ = sk_.shape_key_add(name=keyname, from_mix=False); kb_.data.foreach_set("co", (_N + K_).astype(np.float32).ravel()); kb_.value = 0.0
        common.log("face rig 2: %s - %d lid points, the largest correction %.1f mm (the shut lid on the ball, smooth along its edge); %d shut points kept %.0f %% off the ball" % (keyname, moved_, float(np.linalg.norm(K_, axis=1).max()) * 1000, pushed_, 100 * LID_MARGIN))
bpy.ops.wm.save_as_mainfile(filepath=str(common.stage(B, "neutral", "blend")))
castmesh.write(common.stage(B, "neutral", "castmesh"), arm, meshes, NAME)
L = json.loads(common.stage(B, "rig", "library").read_text(encoding="utf-8"))
L["bones"] = [dict(name=b.name, parent=b.parent.name if b.parent else "", head=[round(float(c), 6) for c in b.head_local]) for b in arm.data.bones]
L["jawDeg"] = float(jaw_deg); L["built"] = common.now()
L["openAt"] = OPEN_AT if made_fix else 0.0                                 # (the game holds the key at open_at past it: CastActor)
L["weightsLayer"] = WL; L["shapeLayer"] = SH["hash"]                     # (which files these meshes carry: the Workshop compares)
(B / "head_shape.json").write_text(json.dumps(SH["installed"]), encoding="utf-8")   # (the offsets they carry: the Workshop takes them off)
for e in L.get("eyes", []):                                              # (a resting face that turned an eye or a lid: its shader frame too)
    s = e.get("side", "L")
    for key, j in (("lidUp", "Lid.Up." + s), ("lidLo", "Lid.Lo." + s), ("gaze", "Eye." + s)):
        if e.get(key) and j in NP:
            v = Quaternion(NP[j]) @ Vector(e[key][:3]); e[key] = [round(float(x), 6) for x in v] + list(e[key][3:])
common.stage(B, "neutral", "library").write_text(json.dumps(L, indent=1), encoding="utf-8")
prof = common.load("head", NAME); prof["jaw_deg"] = round(float(jaw_deg), 3); prof["open_at"] = OPEN_AT
if OLD_JAW_DEG and OPENFIX and abs(jaw_deg / OLD_JAW_DEG - 1) > 1e-3:
    # (2026-11-25, CHAR-12) a face's jaw is degrees of THIS head's opening (step FACES' ("j", k): k x jawDeg x open_at); a new
    # closing turn (a moved hinge) changes jawDeg, so every face's opening is scaled with it: the same share of the mouth
    k_ = jaw_deg / OLD_JAW_DEG; n_ = 0
    PS_, PA_ = prof.setdefault("poses", {}), prof.setdefault("poses_armature", {})
    for f_, js_ in PS_.items():
        if f_ in ("neutral", "neutral_baked", "try") or not isinstance(js_, dict) or "Jaw" not in js_: continue
        e_ = [float(x) for x in js_["Jaw"]]
        if e_[0] <= 0.5: continue
        e_[0] = round(e_[0] * k_, 3); js_["Jaw"] = e_; PA_.setdefault(f_, {})["Jaw"] = common.model_euler_to_armature(e_); n_ += 1
    common.log("the jaw's opening is now %.1f deg (was %.1f): %d faces' jaw openings scaled by %.3f" % (jaw_deg, OLD_JAW_DEG, n_, k_))
prof.setdefault("poses", {})["neutral_baked"] = (prof.get("poses") or {}).get("neutral", {})
common.save("head", NAME, prof)
common.step_done("head", NAME, "neutral", jaw_deg=round(float(jaw_deg), 2), open_fix=made_fix, joints_posed=len(NP), open_err_mm=err,
                 weights_layer=WL, shape_layer=SH["hash"], chin_tuck=TUCK)
common.log("head %s: the resting face baked (%d joints posed)" % (NAME, len(NP)))
