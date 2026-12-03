"""(2026-12-01) A body rig's check, in numbers: what the owner saw on the four cast bodies (the shin bones running down the
front of the legs, outside the skin; the heels left at the bench when sitting; the bunny's toes moving with its arms).

  measure(skin, rig, H) -> dict(ok, passed, total, lines=[dict(key, ok, value, say)])

Read at rest, in the skin's own coordinates (= the armature's, as body_rig.py builds them):
  bones      each leg and arm bone sampled at 5 points along it: inside the skin or not (rays in 6 directions: the first
             surface met from inside is met from its back). A bone more than one sample in five outside: a joint is off
             the limb's middle.
  ankle      the ankle's place along the foot, from the heel (0) to the toes (1): over the heel is under 0.5
  heel       the trunk's share (not the leg's own joints, not a tail) of the back third of the foot's skin
  arm_legs   leg skin (under the hips) carrying any arm joint (> 0.02); more than 5 such vertices fail
  cross      leg skin carrying the other side's joints (> 0.1); more than 5 fail (a stray vertex by the crotch is no fault)
  (a towel in the skin - role "cloth" - is not leg skin: as a kilt it follows both thighs)
body_rig.py writes it to build/rigcheck.json (the Workshop's RIG step shows it); body_rigcheck.py prints it with clay.
"""
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

import bodyweights

ARMS = ("ShoulderHalf", "UpperArm", "ElbowHalf", "ForeArm", "ForeArmTwist1", "ForeArmTwist", "Hand", "Fingers1", "Fingers2", "Thumb1", "Thumb2")
LEGS = ("Thigh", "Calf", "Foot")
DIRS = [Vector(d).normalized() for d in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))]
SAY = {"Thigh": "thigh", "Calf": "shin", "Foot": "foot", "UpperArm": "upper arm", "ForeArm": "forearm"}


def weights(skin):
    gi = {g.index: g.name for g in skin.vertex_groups}; names = sorted(set(gi.values())); col = {n: i for i, n in enumerate(names)}
    W = np.zeros((len(skin.data.vertices), len(names)))
    for v in skin.data.vertices:
        for g in v.groups:
            n = gi.get(g.group)
            if n in col: W[v.index, col[n]] = g.weight
    return W, names


def inside(bvh, p):
    """inside the skin: most of 6 rays first meet a surface from its back"""
    votes = 0
    for d in DIRS:
        hit, nrm, _i, _d = bvh.ray_cast(Vector(p), d)
        if hit is not None and nrm.dot(d) > 0: votes += 1
    return votes >= 4


def measure(skin, rig, H, log=print):
    me = skin.data; V = np.array([v.co[:] for v in me.vertices]); n = len(V)
    bvh = BVHTree.FromPolygons([v.co.copy() for v in me.vertices], [tuple(p.vertices) for p in me.polygons], all_triangles=False)
    E = np.empty(len(me.edges) * 2, np.int64); me.edges.foreach_get("vertices", E); G = bodyweights.Graph(n, E.reshape(-1, 2))
    W, names = weights(skin); col = {k: i for i, k in enumerate(names)}
    bones = rig.data.bones
    def seg(b): return np.array(bones[b].head_local), np.array(bones[b].tail_local)
    lines = []

    def add(key, ok, value, say):
        lines.append(dict(key=key, ok=bool(ok), value=value, say=say)); log("rig check %-5s %s: %s" % ("PASS" if ok else "FAIL", key, say))

    sides = [s for s in ("L", "R") if "Thigh." + s in bones]
    # ---- the bones inside the limbs
    out = {}
    for s in sides:
        for b, t0, t1 in (("Thigh", .15, .85), ("Calf", .15, .85), ("Foot", .1, .6), ("UpperArm", .15, .85), ("ForeArm", .15, .85)):
            if b + "." + s not in bones: continue
            a, c = seg(b + "." + s)
            outside = [not inside(bvh, a + (c - a) * t) for t in np.linspace(t0, t1, 5)]
            out[b + "." + s] = round(sum(outside) / 5.0, 2)
    bad = {k: v for k, v in out.items() if v > 0.2}
    add("bones", not bad, out, "every leg and arm bone runs inside its limb" if not bad else
        "%s outside the skin (%s): move the joints at its ends into the limb's middle (Points: Centre in limb)"
        % (", ".join("the %s %s" % ("left" if k.endswith(".L") else "right", SAY[k.split(".")[0]]) for k in bad),
           ", ".join("%s %d %%" % (k, int(v * 100)) for k, v in bad.items())))
    # ---- the feet: the ankle over the heel, the heel on its leg
    tail_c = [col[k] for k in names if k.startswith("Tail")]
    tailw = W[:, tail_c].sum(1) if tail_c else np.zeros(n)
    hip_z = float(bones["Thigh." + sides[0]].head_local[2]) if sides else 0.5 * H
    fr_, heel_ = {}, {}
    for s in sides:
        an = np.array(bones["Foot." + s].head_local); to = np.array(bones["Foot." + s].tail_local)
        ok_ = (V[:, 2] < 0.06 * H) & (np.abs(V[:, 0] - to[0]) < 0.15 * H) & (tailw < 0.3) & (np.sign(V[:, 0]) == (1 if s == "L" else -1))
        F = G.flood(np.argsort(np.linalg.norm(V - to, axis=1))[:6], ok_)
        if F.sum() < 12: continue
        hy, ty = float(np.percentile(V[F, 1], 99)), float(V[F, 1].min()); Lf = max(hy - ty, 1e-6)
        fr_[s] = round((hy - float(an[1])) / Lf, 2)
        fy = (hy - V[:, 1]) / Lf; heel = F & (fy < 0.33)
        own = [col[b + "." + s] for b in LEGS if b + "." + s in col]
        if heel.any():
            trunk = 1.0 - W[heel][:, own].sum(1) - tailw[heel]
            heel_[s] = round(float(np.clip(trunk, 0, 1).mean()), 2)
    badf = {s: v for s, v in fr_.items() if v > 0.5}
    add("ankle", not badf, fr_, "the ankles sit over the heels (%s of the foot from the heel)" % ", ".join("%.2f" % v for v in fr_.values()) if not badf else
        "the %s ankle sits %s of the foot from the heel (over the heel is under 0.5): move it back over the heel, in the leg's middle"
        % (" and ".join("left" if s == "L" else "right" for s in badf), " / ".join("%.2f" % v for v in badf.values())))
    badh = {s: v for s, v in heel_.items() if v > 0.2}
    add("heel", not badh, heel_, "the heels go with their legs" if not badh else
        "%d %% of the %s heel's weight is on the trunk: it stays behind when the leg moves (sitting stretches it to the bench) - the leg must reach the heel (the ankle over it), or paint it onto Foot in Weights"
        % (int(max(badh.values()) * 100), " and ".join("left" if s == "L" else "right" for s in badh)))
    # ---- no arm on the legs, no leg on the other leg (a towel in the skin left out: as a kilt it follows both thighs on
    # purpose - the beaver's front flap carried both)
    cloth = np.zeros(n, bool)
    if "role" in me.attributes:
        from texraster import LABELS
        ro = np.empty(n, np.int32); me.attributes["role"].data.foreach_get("value", ro); cloth = ro == LABELS.index("cloth")
    arm_c = [col[k] for k in names if k.split(".")[0] in ARMS]
    low = (V[:, 2] < hip_z - 0.03 * H) & ~cloth
    na = int((low & (W[:, arm_c].sum(1) > 0.02)).sum()) if arm_c else 0
    add("arm_legs", na <= 5, na, "no arm weight on the legs" + (" (%d stray vertices)" % na if na else "") if na <= 5 else "%d vertices under the hips carry an arm's weight (they move with the arm): Take away in Weights, or `arm_span`" % na)
    nx = 0
    for s, sx in (("L", 1.0), ("R", -1.0)):
        other = [col[k] for k in names if k.endswith("." + ("R" if s == "L" else "L"))]
        leg = (V[:, 0] * sx > 0.04 * H) & (V[:, 2] < hip_z - 0.05 * H) & ~cloth
        if other: nx += int((leg & (W[:, other].sum(1) > 0.1)).sum())
    add("cross", nx <= 5, nx, "no weight across the legs" + (" (%d stray vertices)" % nx if nx else "") if nx <= 5 else "%d leg vertices carry the other side's joints (over 0.1)" % nx)
    ok = sum(1 for l_ in lines if l_["ok"])
    return dict(ok=ok == len(lines), passed=ok, total=len(lines), lines=lines)
