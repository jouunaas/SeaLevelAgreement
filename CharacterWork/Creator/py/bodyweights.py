"""(2026-11-21, CHAR-08) A body's skin weights: Blender's bone heat inside each limb, the cast's limb membership and towel
kilt around it (CharacterWork/Cast/src/c3_rig.py 155-345, the parts that decide which skin is a limb at all).

Bone heat alone (seen on the beaver's Tripo body): the flanks went with the raised arms (wings in a cheer) and the thighs
took the towel and the belly, so sitting opened the waist and swept the towel's back under the seat. Here:
  * a LIMB is the skin reachable from its end (the toe; the fingertip) without leaving a capsule round its joints
    (radii per joint, `leg_capsule` / `arm_capsule` in units of the height; the cast's defaults), stopped by a plane at the
    shoulder and, for a leg, at the towel's hem (or the hip joint); its edge is softened over the surface (graph hops)
  * inside a limb the joints share it as bone heat said; outside, the trunk's joints have it (bone heat's trunk share)
  * the TOWEL (`towel` {z: [hem, top] in units of the height, back_follow}): a kilt fused to the hips - below the hip
    joints its front follows the thighs (sitting lifts it with the legs), its back by `back_follow` only
Pure numpy (Blender's python has no scipy).
"""
from collections import deque

import numpy as np

ARM = ("UpperArm", "ForeArm", "Hand", "Fingers1", "Fingers2", "Thumb1", "Thumb2")
LEG = ("Thigh", "Calf", "Foot")
HELPERS = ("ShoulderHalf", "ElbowHalf", "ForeArmTwist1", "ForeArmTwist")      # (the joints the game drives: their skin is split here)


def smoothstep(a, b, x):
    t = np.clip((np.asarray(x, float) - a) / (b - a), 0.0, 1.0); return t * t * (3 - 2 * t)


class Graph:
    def __init__(self, n, E):
        self.n = n; self.E = np.asarray(E, np.int64)
        self.deg = np.maximum(np.bincount(self.E.ravel(), minlength=n).astype(float), 1.0)
        self.adj = [[] for _ in range(n)]
        for a, b in self.E.tolist(): self.adj[a].append(b); self.adj[b].append(a)

    def diffuse(self, f, iters):
        f = np.asarray(f, float).copy()
        for _ in range(int(iters)):
            S = np.zeros_like(f); np.add.at(S, self.E[:, 0], f[self.E[:, 1]]); np.add.at(S, self.E[:, 1], f[self.E[:, 0]])
            f = 0.5 * f + 0.5 * (S / (self.deg[:, None] if f.ndim == 2 else self.deg))
        return f

    def flood(self, seeds, allowed):
        m = np.zeros(self.n, bool); q = deque(i for i in seeds if allowed[i])
        for i in q: m[i] = True
        while q:
            i = q.popleft()
            for j in self.adj[i]:
                if not m[j] and allowed[j]: m[j] = True; q.append(j)
        return m


def poly_dist(P, nodes, radii):
    """per vertex: the distance to the polyline through `nodes` minus the radius there (radii per node, interpolated)"""
    best = np.full(len(P), np.inf)
    for i in range(len(nodes) - 1):
        a, b = np.asarray(nodes[i], float), np.asarray(nodes[i + 1], float); ab = b - a
        t = np.clip((P - a) @ ab / max(ab @ ab, 1e-12), 0, 1)
        d = np.linalg.norm(a + np.outer(t, ab) - P, axis=1) - (radii[i] + (radii[i + 1] - radii[i]) * t)
        best = np.minimum(best, d)
    return best


def designed(V, E, W, bones, pts, H, cfg, log=print):
    """V (n, 3) rest positions, E (m, 2) edges, W (n, k) bone heat's weights over `bones` (names) -> the new (n, k)"""
    n = len(V); G = Graph(n, E); P = G.diffuse(V, int(cfg.get("weight_smooth", 10)))   # (fur clumps sink into their root)
    col = {b: i for i, b in enumerate(bones)}
    lm = lambda k: np.asarray(pts[k], float)
    tw = cfg.get("towel")
    hem = (float(tw["z"][0]) + 0.012) * H if tw else None
    soft = {}
    for s, sx in (("L", 1.0), ("R", -1.0)):
        S, E_, Wr, Tip = lm("shoulder." + s), lm("elbow." + s), lm("wrist." + s), lm("fingertip." + s)
        ra = cfg.get("arm_capsule", 0.046); ra = [float(v) * H for v in (ra if isinstance(ra, list) else [ra] * 3)]
        n_sh = 0.55 * (E_ - S) / np.linalg.norm(E_ - S) + 0.45 * np.array([sx, 0.0, 0.0]); n_sh /= np.linalg.norm(n_sh)
        # the hand: everything past the wrist (toward the fingertip) within `hand_capsule` (0.13 of the height) of its axis -
        # only the hand is reachable from the fingertip there, unless the sculpt fused it to the hip (a mitten's back
        # bulged 11-15 cm off the axis and a tight capsule left it to the trunk: strips when the hand moved)
        hd = (Tip - Wr) / max(np.linalg.norm(Tip - Wr), 1e-9); dh = P - Wr; alh = dh @ hd
        perp_h = np.linalg.norm(dh - np.outer(alh, hd), axis=1)
        hand_zone = (alh > -0.02 * H) & (alh < np.linalg.norm(Tip - Wr) + 0.04 * H) & (perp_h < float(cfg.get("hand_capsule", 0.13)) * H)
        allowed = ((poly_dist(P, [S, E_, Wr], ra) < 0) | hand_zone) & ((P - S) @ n_sh > -0.015 * H)
        seeds = np.argsort(np.linalg.norm(V - Tip, axis=1))[:6]
        m = G.flood(seeds, allowed)
        soft["arm" + s] = smoothstep(0.08, 0.92, G.diffuse(m.astype(float), int(cfg.get("arm_blend", 22))))
        Hp, K, An, To = lm("hip." + s), lm("knee." + s), lm("ankle." + s), lm("toe." + s)
        arm_span = cfg.get("arm_span")
        if arm_span:
            # In a T-pose, the outer arm and paw stay on the arm even outside its fitted capsules - at the arm's height only
            # (2026-12-01: the bunny's outer toes are as far out as its span's start: 238 of them took up to 0.22 of the arm)
            outer = smoothstep(*arm_span, V[:, 0] * sx / H)
            mid_z = 0.5 * (Hp[2] + S[2]); outer = outer * smoothstep(mid_z - 0.03 * H, mid_z + 0.03 * H, V[:, 2])
            soft["arm" + s] = np.maximum(soft["arm" + s], outer)
        rl = [float(v) * H for v in cfg.get("leg_capsule", [0.058, 0.048, 0.045, 0.062])]
        allowed = (poly_dist(P, [Hp, K, An, To], rl) < 0) & (P[:, 2] < (hem if tw else Hp[2]))
        # (2026-12-01) below the knee nothing but the leg is there: the skin of that side within twice the capsule of the
        # shin is the leg's (the bear's thick calves reached past their capsule at the back and kept 20-30 % Hips - the
        # shard under its seat when sitting). A tail lying behind the legs stays outside twice the capsule.
        if cfg.get("calf_all", True):
            allowed |= (P[:, 2] < K[2]) & (P[:, 0] * sx > 0.01 * H) & (poly_dist(P, [K, An, To], [2 * rl[1], 2 * rl[2], 2 * rl[3]]) < 0)
        # (2026-12-01) the FOOT: the skin under the ankle from behind it (the heel) to past the toe, within `foot_zone`
        # ([reach behind the ankle, half width] in units of the height) of the foot's line on the floor. The capsule round
        # ankle -> toe missed the long cartoon heels (the beaver's, bear's and badger's heels went to the Hips: 94-100 %;
        # sitting left them at the bench). Only the skin joined to the toe inside it is taken (the flood below).
        fzc = cfg.get("foot_zone", [0.14, 0.09])
        if fzc:
            fd = (To - An) * np.array([1.0, 1.0, 0.0]); Lf = float(np.linalg.norm(fd)); fd = fd / max(Lf, 1e-9)
            d2 = (P - An) * np.array([1.0, 1.0, 0.0]); al = d2 @ fd; pf = np.linalg.norm(d2 - np.outer(al, fd), axis=1)
            allowed |= (al > -float(fzc[0]) * H) & (al < Lf + 0.04 * H) & (pf < float(fzc[1]) * H) & (P[:, 2] < An[2] + 0.03 * H)
        seeds = np.argsort(np.linalg.norm(V - To, axis=1))[:6]
        m = G.flood(seeds, allowed)
        soft["leg" + s] = smoothstep(0.08, 0.92, G.diffuse(m.astype(float), int(cfg.get("leg_blend", 14))))
        # (2026-12-01) a leg never crosses the middle line: the bear's inner thighs touch, and the blend spread over the
        # joined skin onto the other thigh (up to 0.23 of it)
        soft["leg" + s] = soft["leg" + s] * smoothstep(-0.01 * H, 0.01 * H, P[:, 0] * sx)
        log("member arm%s %d, leg%s %d vertices" % (s, int((soft["arm" + s] > 0.5).sum()), s, int((soft["leg" + s] > 0.5).sum())))
    # an arm or a hand TOUCHING the trunk (the sculpt fused them: the marten's hands on its hips, the bear's arms against
    # its flanks): moving the arm drags the trunk's skin with it (sails). Counted for the person: arm skin within 2 % of the
    # height of trunk skin, away from the shoulder (where they join anyway)
    warn = cfg.setdefault("_warn", [])
    legs_m = (soft["legL"] > 0.5) | (soft["legR"] > 0.5)
    for s in ("L", "R"):
        am = soft["arm" + s] > 0.5; Sj = lm("shoulder." + s)
        tm = ~am & ~legs_m & ~(soft["arm" + ("R" if s == "L" else "L")] > 0.5) & (np.linalg.norm(V - Sj, axis=1) > 0.12 * H)
        A_ = V[am & (np.linalg.norm(V - Sj, axis=1) > 0.12 * H)]; T_ = V[tm]
        touch = 0
        for i0 in range(0, len(A_), 256):
            d2 = ((A_[i0:i0 + 256, None, :] - T_[None, :, :]) ** 2).sum(-1) if len(T_) else np.full((1, 1), 1e9)
            touch += int((d2.min(1) < (0.02 * H) ** 2).sum())
        if touch > 40:                                                   # (the cast's bear, arms against its sides, on its own points: 26 - and clean)
            warn.append("the %s arm lies close to the body (%d of its vertices within %.0f mm of the trunk's): check its shoulder, elbow and wrist points (an arm guessed into the cheeks or the hips shows this) and look at the arms in the poses (4) - an arm the model fused to the body (hands on the hips) drags the body's skin with it" % ("left" if s == "L" else "right", touch, 20 * H))
            log("WARNING " + warn[-1])
    groups = {k: [col[b + "." + k[-1]] for b in (ARM if k.startswith("arm") else LEG) if b + "." + k[-1] in col] for k in soft}
    limb_cols = sorted({c for v in groups.values() for c in v})
    help_cols = sorted(col[b + "." + s] for b in HELPERS for s in "LR" if b + "." + s in col)   # (filled below, never by bone heat)
    trunk_cols = [i for i in range(len(bones)) if i not in limb_cols and i not in help_cols]
    seg = {i: (np.asarray(pts_bone[0], float), np.asarray(pts_bone[1], float)) for i, pts_bone in enumerate(cfg["_bone_segs"])}

    def share(cols, mask_w):
        """bone heat's weights over `cols`, normalised; a vertex with none there: its nearest of them"""
        Wc = W[:, cols]; s_ = Wc.sum(1, keepdims=True)
        out = np.where(s_ > 1e-6, Wc / np.maximum(s_, 1e-9), 0.0)
        need = np.nonzero((s_[:, 0] <= 1e-6) & (mask_w > 1e-4))[0]
        for i in need:
            p = V[i]; best, bi = np.inf, 0
            for k, c in enumerate(cols):
                a, b = seg[c]; ab = b - a; t = np.clip((p - a) @ ab / max(ab @ ab, 1e-12), 0, 1); d = np.linalg.norm(a + ab * t - p)
                if d < best: best, bi = d, k
            out[i, bi] = 1.0
        return out

    Wn = np.zeros_like(W)
    limb_sum = np.clip(sum(soft.values()), 0, 1)
    HP = cfg.get("arm_helpers", True); HP = HP if isinstance(HP, dict) else ({} if HP else None)
    for k, m in soft.items():
        cols = groups[k]
        if not cols: continue
        sh_ = share(cols, m); amt = m / np.maximum(limb_sum, 1.0)
        s = k[-1]; hc = {b: col.get(b + "." + s) for b in HELPERS}
        if not k.startswith("arm") or HP is None or None in hc.values():
            Wn[:, cols] += sh_ * amt[:, None]; continue
        # ---- the arm with the joints the game drives (CastActor.ArmTwists; the cast's c3_rig.py "arm_helpers" + "arm_twist",
        # soft mode). Linear skinning between two joints an angle A apart pulls the skin in between toward the joint by
        # cos(A / 2) (an elbow bent 140 degrees keeps 34 % of its width in the middle of the blend); a joint in between that
        # turns HALF as far makes each blend an A / 2 one. Bone heat's hand (Hand, Fingers, Thumb) stays as it was; its
        # upper arm + forearm part is split again:
        #   the shoulder: ShoulderHalf takes the ROOT of the arm's share on the shoulder's TOP (the trunk keeps exactly
        #     1 - m: c3's "soft" mode; on the armpit a helper held the skin out at full radius - a flap with a pocket)
        #   the elbow: UpperArm | ElbowHalf | ForeArm across a band round the elbow's bisector plane
        #   the forearm: ForeArm -> ForeArmTwist1 -> ForeArmTwist toward the wrist (a third of the hand's turn each: a hand
        #     turned half a turn winds the forearm instead of wringing the wrist)
        names_ = [bones[c] for c in cols]; iu, ifo = names_.index("UpperArm." + s), names_.index("ForeArm." + s)
        S, E_, Wr = lm("shoulder." + s), lm("elbow." + s), lm("wrist." + s); Lu = float(np.linalg.norm(E_ - S))
        tt = (P - S) @ ((E_ - S) / Lu)
        lr_ = HP.get("shoulder_reach", [0.35, 0.8]); tp_ = HP.get("shoulder_top", [-0.012, 0.02]); sa_ = HP.get("shoulder_arm", [0.3, 0.95])
        loc = 1 - smoothstep(float(lr_[0]) * Lu, float(lr_[1]) * Lu, tt)
        if tp_ is not None: loc = loc * smoothstep(float(tp_[0]) * H, float(tp_[1]) * H, P[:, 2] - S[2])
        hs = loc * (1 - smoothstep(float(sa_[0]), float(sa_[1]), m))       # (the helper's part of this arm's share)
        bn = (E_ - S) / Lu + (Wr - E_) / max(float(np.linalg.norm(Wr - E_)), 1e-9); bn /= np.linalg.norm(bn)
        be = float(HP.get("elbow_band", 0.032)) * H; dE = (P - E_) @ bn
        w_fo = smoothstep(-0.1 * be, be, dE); w_up = 1 - smoothstep(-be, 0.1 * be, dE); w_eh = np.clip(1 - w_fo - w_up, 0, 1)
        uF = np.clip(((P - E_) @ (Wr - E_)) / max(float((Wr - E_) @ (Wr - E_)), 1e-12), 0, 1)
        ft1 = smoothstep(float(HP.get("fore_from", 0.04)), float(HP.get("fore_mid", 0.40)), uF)
        ft = smoothstep(float(HP.get("fore_mid", 0.40)), float(HP.get("fore_to", 0.76)), uF)
        pr = amt * (sh_[:, iu] + sh_[:, ifo]); arm_ = pr * (1 - hs)
        Wn[:, hc["ShoulderHalf"]] += pr * hs
        Wn[:, cols[iu]] += arm_ * w_up; Wn[:, hc["ElbowHalf"]] += arm_ * w_eh
        Wn[:, cols[ifo]] += arm_ * w_fo * (1 - ft1); Wn[:, hc["ForeArmTwist1"]] += arm_ * w_fo * (ft1 - ft); Wn[:, hc["ForeArmTwist"]] += arm_ * w_fo * ft
        for j, c in enumerate(cols):
            if j not in (iu, ifo): Wn[:, c] += sh_[:, j] * amt
        log("arm%s helpers: ShoulderHalf on %d vertices (> 0.05), ElbowHalf on %d, the forearm's twist joints on %d"
            % (s, int((pr * hs > 0.05).sum()), int((arm_ * w_eh > 0.05).sum()), int((arm_ * w_fo * ft1 > 0.05).sum())))
    rest = 1 - np.clip(limb_sum, 0, 1)
    th = np.zeros(n)
    if tw:                                                               # the towel as a kilt: a share of the trunk's part to the thighs
        z = V[:, 2] / H; top = float(tw["z"][1])
        inz = smoothstep(float(tw["z"][0]) - 0.004, float(tw["z"][0]) + 0.004, z) * (1 - smoothstep(top - 0.012, top + 0.006, z))
        hipz = float(pts["hip.L"][2]) / H
        a = smoothstep(hipz + float(tw.get("follow_top", 0.035)), hipz - float(tw.get("follow_full", 0.045)), z)
        bf = float(tw.get("back_follow", 1.0)); c = bf + (1 - bf) * smoothstep(0.05, -0.03, V[:, 1] / H)
        th = inz * a * c * rest; sL = smoothstep(-0.03, 0.03, V[:, 0] / H)
        for s_, w_ in (("L", sL), ("R", 1 - sL)):
            if "Thigh." + s_ in col: Wn[:, col["Thigh." + s_]] += th * w_
        log("towel kilt: %d vertices follow the thighs" % int((th > 0.2).sum()))
    Wn[:, trunk_cols] += share(trunk_cols, rest) * (rest - th)[:, None]
    Wn /= np.maximum(Wn.sum(1, keepdims=True), 1e-9)
    return Wn
