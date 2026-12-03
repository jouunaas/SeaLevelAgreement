"""(2026-11-21, CHAR-08) Body setup, step RIG: the shared skeleton from the body's points (step POINTS), each hand's frame
for the pose solver, and the skin's weights.

  blender -b --python body_rig.py -- <body name>

The skeleton is the cast's (CharacterWork/Cast/src/c3_rig.py, the same joints, parents and rolls: the pose solver poses
through them): Root Hips Spine Chest Neck Head Jaw | Shoulder UpperArm ForeArm (ForeArmTwist1 ForeArmTwist) Hand
Fingers1 Fingers2 Thumb1 Thumb2 Grip (ShoulderHalf ElbowHalf) | Thigh Calf Foot  (.L / .R) [| Ear .L / .R]. The twist and
half joints are driven by the game (CastActor.ArmTwists) and carry the skin the cast gives them (`arm_helpers`, on unless
false; bodyweights.py); Root and Grip never carry any.
A hand's frame (`paws` in build/body.json, the solver's `body`): its five points - the wrist, the knuckles, the fingertip,
the thumb's base and tip - give the fingers' direction (`fwd`), the thumb's side (`x`, the thumb at +thumb_sign x), the
back of the hand (`up`), the size (the knuckles at 0.74 of it, the cast's paw layout) and the joints (fingers2 / thumb2
half way, the grip and the palm where the cast's paws have them).
Weights: Blender's bone heat over the skin (the deforming joints), then any vertex it left without a joint takes its
nearest joint, at most 4 joints per vertex, normalised.
Writes build/body.blend (Rig + Skin: what a character takes), body.json (hands, paws), body.castmesh + body_library.json
(the bones; POSES adds the poses and clips), profile steps.rig.
"""
import json
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import castmesh
import common

NAME = sys.argv[sys.argv.index("--") + 1]
D = common.folder("body", NAME); B = D / "build"
prof = common.load("body", NAME); H = float(prof.get("height", 1.75)); PTS = prof.get("points") or {}
if prof.get("legacy"):   # (2026-11-25, CHAR-14) a cast body: its skeleton and weights are the cast's - its import again lays the owner's weights on
    import runpy
    runpy.run_path(str(Path(__file__).with_name("body_import.py")), run_name="__main__"); sys.exit(0)
assert PTS, "body %s: no points (step POINTS)" % NAME
bpy.ops.wm.open_mainfile(filepath=str(B / "body_src.blend"))
skin = bpy.data.objects["Skin"]
for o in [x for x in bpy.data.objects if x.type == "ARMATURE"]: bpy.data.objects.remove(o)
if "rigid" in skin: del skin["rigid"]
for vg in list(skin.vertex_groups): skin.vertex_groups.remove(vg)


def lm(k, default=None):
    if k in PTS: return np.array(PTS[k], float)
    assert default is not None, "body %s: no point %s" % (NAME, k)
    return np.array(default, float)


def unit(v): return v / max(np.linalg.norm(v), 1e-12)


# ---- the hands' frames (the cast's paw layout: paws.layout)
paws, hands = {}, {}
for s, ts in (("L", 1.0), ("R", -1.0)):
    W, K, T = lm("wrist." + s), lm("knuckles." + s), lm("fingertip." + s); TB, TT = lm("thumb_base." + s), lm("thumb_tip." + s)
    fwd = unit(K - W)
    off = TB - W; off = off - (off @ fwd) * fwd; u = unit(off)
    a_ = np.arctan2(-0.06, ts * 0.40)                                  # (the layout's thumb base at (ts 0.40, -0.06) in (x, up):
    xv = np.cos(a_) * u - np.sin(a_) * np.cross(u, fwd)               #  checked on the fox's and marten's paws: within 1 deg, 1 mm)
    up = unit(np.cross(xv, fwd)); xv = unit(np.cross(fwd, up))
    size = float((K - W) @ fwd) / 0.74
    J = dict(hand=W, fingers1=K, fingers2=K + (T - K) * 0.55, fingertip=T, thumb1=TB, thumb2=TB + (TT - TB) * 0.55, thumbtip=TT,
             grip=W + fwd * 0.60 * size - up * 0.30 * size, palm=W + fwd * 0.40 * size - up * 0.33 * size)
    paws[s] = dict(frame=dict(x=xv.tolist(), fwd=fwd.tolist(), up=up.tolist(), size=size, thumb_sign=ts), joints={k: v.tolist() for k, v in J.items()})
    hands[s] = dict(wrist=W.tolist(), dir=fwd.tolist())

# ---- the skeleton (c3_rig.py 43-130)
ad = bpy.data.armatures.new("Rig"); rig = bpy.data.objects.new("Rig", ad); bpy.context.scene.collection.objects.link(rig)
bpy.context.view_layer.objects.active = rig; bpy.ops.object.mode_set(mode="EDIT"); eb = ad.edit_bones


def bone(name, h, t, parent=None, deform=True, xaxis=None):
    b = eb.new(name); b.head = Vector(h); b.tail = Vector(t); b.use_deform = deform
    if (b.tail - b.head).length < 1e-4: b.tail = b.head + Vector((0, 0, 0.02))
    if parent: b.parent = eb[parent]; b.use_connect = False
    d = (b.tail - b.head).normalized()
    b.align_roll(Vector(xaxis) if xaxis is not None else (Vector((1, 0, 0)) if abs(d.x) < 0.9 else Vector((0, 0, 1))))
    return b


pel, sp, ch, nk, hd, ht = (lm(k) for k in ("pelvis", "spine", "chest", "neck", "head", "head_top"))
tail = prof.get("tail")
bone("Root", (0, 0, 0), (0, 0, 0.1 * H), deform=False)
bone("Hips", pel, sp, "Root"); bone("Spine", sp, ch, "Hips"); bone("Chest", ch, nk, "Spine")
bone("Neck", nk, hd, "Chest"); bone("Head", hd, ht, "Neck")
if tail:
    bone("Tail.0", tail["base"], tail["tip"], "Hips", deform=False)
jawp = lm("jaw", [0, 0.03 * H, 0.775 * H])
bone("Jaw", jawp, jawp + np.array([0, -0.10, -0.02]) * H, "Head")
for s in ("L", "R"):
    S, E, Wr = lm("shoulder." + s), lm("elbow." + s), lm("wrist." + s)
    bone("Shoulder." + s, [S[0] * 0.3, S[1], S[2] - 0.012 * H], S, "Chest")
    bone("UpperArm." + s, S, E, "Shoulder." + s); bone("ForeArm." + s, E, Wr, "UpperArm." + s)
    bone("ForeArmTwist1." + s, E + (Wr - E) / 3.0, E + (Wr - E) * (2.0 / 3.0), "ForeArm." + s, deform=False)
    bone("ForeArmTwist." + s, E + (Wr - E) * (2.0 / 3.0), Wr, "ForeArm." + s, deform=False)
    bone("ShoulderHalf." + s, S, S + (E - S) * 0.35, "Shoulder." + s, deform=False)
    bone("ElbowHalf." + s, E, E + (Wr - E) * 0.3, "UpperArm." + s, deform=False)
    J = {k: np.array(v) for k, v in paws[s]["joints"].items()}; fr = paws[s]["frame"]
    bone("Hand." + s, Wr, J["fingers1"], "ForeArm." + s, xaxis=fr["x"])
    bone("Fingers1." + s, J["fingers1"], J["fingers2"], "Hand." + s, xaxis=fr["x"])
    bone("Fingers2." + s, J["fingers2"], J["fingertip"], "Fingers1." + s, xaxis=fr["x"])
    bone("Thumb1." + s, J["thumb1"], J["thumb2"], "Hand." + s, xaxis=fr["up"])
    bone("Thumb2." + s, J["thumb2"], J["thumbtip"], "Thumb1." + s, xaxis=fr["up"])
    bone("Grip." + s, J["grip"], J["grip"] + np.array(fr["fwd"]) * 0.03 * H, "Hand." + s, deform=False, xaxis=fr["x"])
    Hp, K_, An, To = lm("hip." + s), lm("knee." + s), lm("ankle." + s), lm("toe." + s)
    bone("Thigh." + s, Hp, K_, "Hips"); bone("Calf." + s, K_, An, "Thigh." + s); bone("Foot." + s, An, To, "Calf." + s)
    if "ear_base." + s in PTS and "ear_tip." + s in PTS: bone("Ear." + s, lm("ear_base." + s), lm("ear_tip." + s), "Head")
# (SLA 2026-12-03) profile `extra_bones` [{name, head, tail, parent, deform}] (metres, model axes): the game's own joints
# (the founder: Headband, Hat, BadgeReel, Badge, from the forge's manifest so the hats and the card keep their fit). They
# share none of the skin's weights (made deforming only after, for the rigid pieces that ride them).
EXTRA = [x for x in (prof.get("extra_bones") or []) if x.get("parent") is None or x["parent"] in eb or
         any(y["name"] == x["parent"] for y in prof.get("extra_bones") or [])]
for xb in EXTRA:
    bone(xb["name"], xb["head"], xb["tail"], xb.get("parent"), deform=False)
bpy.ops.object.mode_set(mode="OBJECT")

# ---- the weights: bone heat, then the leftovers to their nearest joint
bpy.ops.object.select_all(action="DESELECT"); skin.select_set(True); rig.select_set(True); bpy.context.view_layer.objects.active = rig
bpy.ops.object.parent_set(type="ARMATURE_AUTO")
me = skin.data; nV = len(me.vertices); V = np.array([v.co[:] for v in me.vertices])
deform = [b for b in rig.data.bones if b.use_deform]
gi = {g.index: g.name for g in skin.vertex_groups}
W_ = np.zeros((nV, len(deform))); col = {b.name: i for i, b in enumerate(deform)}
for v in me.vertices:
    for g in v.groups:
        n_ = gi.get(g.group)
        if n_ in col: W_[v.index, col[n_]] = g.weight
# (2026-12-01, CHAR-18 D) profile `weight_engine: "voxel"`: the owner's Voxel Heat Diffuse Skinning add-on (its own
# program, vhd.exe, from his Blender install - never copied into the project) shares the skin between the joints instead
# of Blender's bone heat; everything after (which skin is a limb, the feet, the helpers, the towel) stays the same.
# Not found or failed: bone heat, said in the log and the step's warning.
ENGINE = prof.get("weight_engine", "heat"); ENGINE_USED = "heat"
if ENGINE == "voxel":
    import voxelweights
    Wv, why = voxelweights.weights(skin, rig, [b.name for b in deform], B / "voxel", prof.get("voxel") or {}, log=common.log)
    if Wv is not None: W_ = Wv; ENGINE_USED = "voxel"
    else: common.log("WARNING the voxel weights could not be made (%s): Blender's bone heat is used" % why)
empty = W_.sum(1) < 1e-6
if empty.any():                                                          # (bone heat found no way to these: the nearest joint)
    segs = [(np.array(b.head_local), np.array(b.tail_local)) for b in deform]
    for i in np.nonzero(empty)[0]:
        p = V[i]; best, bi = 1e9, 0
        for k, (a, b_) in enumerate(segs):
            ab = b_ - a; t_ = np.clip((p - a) @ ab / max(ab @ ab, 1e-12), 0, 1); d_ = np.linalg.norm(a + ab * t_ - p)
            if d_ < best: best, bi = d_, k
        W_[i, bi] = 1.0
# which skin is a limb at all (the cast's membership) and the towel as a kilt (bodyweights.py); bone heat inside the limbs
import bodyweights
# (2026-11-22, round 7) the joints the game drives (CastActor.ArmTwists: half of the upper arm's and the forearm's turn, a
# third and two thirds of the hand's twist) carry skin when `arm_helpers` is on (the default; false = as before). They
# are made deforming only NOW: they lie along the upper arm and the forearm, and bone heat would have shared the arm's
# skin with them. bodyweights.designed() gives them theirs (the cast's c3_rig.py split).
HELP = prof.get("arm_helpers", True)
if HELP is not False:
    hb = [rig.data.bones[b + "." + s] for b in bodyweights.HELPERS for s in "LR" if (b + "." + s) in rig.data.bones]
    for b in hb: b.use_deform = True
    deform = deform + hb; W_ = np.c_[W_, np.zeros((nV, len(hb)))]
Ed = np.empty(len(me.edges) * 2, np.int64); me.edges.foreach_get("vertices", Ed)
wcfg = {k: prof[k] for k in ("arm_capsule", "arm_span", "leg_capsule", "hand_capsule", "towel", "arm_blend", "leg_blend", "weight_smooth", "arm_helpers", "foot_zone", "calf_all") if k in prof}
if (prof.get("whole_parts") or {}).get("towel"):
    wcfg.pop("towel", None)
wcfg["_bone_segs"] = [(tuple(b.head_local), tuple(b.tail_local)) for b in deform]
if prof.get("designed", True) is not False:
    W_ = bodyweights.designed(V, Ed.reshape(-1, 2), W_, [b.name for b in deform], PTS, H, wcfg, log=lambda *a: common.log(*a))
else:   # (SLA 2026-12-03) profile `designed: false`: the engine's weights as they came (the founder: short limbs in clothes,
    common.log("designed limb weights OFF (profile): the %s weights as they came" % ENGINE_USED)   # which the sauna cast's capsules misread)
# (SLA 2026-12-03) profile `sleeves` {"from": f0, "to": f1}: outward of the shoulder point the Shoulder joint's share moves
# to the UpperArm (fully beyond f1 x the shoulder's distance from the middle, none inside f0): the game turns the upper
# arm, not the shoulder, so a sleeve weighted to Shoulder stayed behind when the arm swung forward
SLV = prof.get("sleeves")
if SLV:
    names_ = [b.name for b in deform]
    for s in "LR":
        if "Shoulder." + s not in names_ or "UpperArm." + s not in names_: continue
        ks, ku = names_.index("Shoulder." + s), names_.index("UpperArm." + s)
        sx = abs(float(PTS["shoulder." + s][0]))
        side = (V[:, 0] > 0) if s == "L" else (V[:, 0] < 0)
        f = bodyweights.smoothstep(float(SLV.get("from", 0.85)) * sx, float(SLV.get("to", 1.05)) * sx, np.abs(V[:, 0])) * side
        moved_ = W_[:, ks] * f
        W_[:, ks] -= moved_; W_[:, ku] += moved_
        common.log("sleeves %s: %.1f of the shoulder's weight moved to the upper arm (%d vertices)" % (s, float(moved_.sum()), int((moved_ > 0.01).sum())))
relax = prof.get("weight_relax") or {}
if relax:
    graph = bodyweights.Graph(nV, Ed.reshape(-1, 2))
if relax.get("hips"):
    # A segmented wrap welded to the legs can have abrupt weight changes around its hem.
    # Relax the weights across the welded surface, fading out at the paws and above the hips.
    z = V[:, 2] / H
    pelvis = PTS["pelvis"][2] / H
    blend = bodyweights.smoothstep(0.055, 0.14, z) * (1 - bodyweights.smoothstep(pelvis, pelvis + 0.10, z))
    W_ += (graph.diffuse(W_, relax["hips"]) - W_) * blend[:, None]
if relax.get("elbows"):
    # Keep the paw and shoulder weights while smoothing the joins between the elbow and twist bones.
    distance = np.minimum(*(np.linalg.norm(V - PTS["elbow." + side], axis=1) for side in "LR")) / H
    blend = 1 - bodyweights.smoothstep(0.15, 0.22, distance)
    W_ += (graph.diffuse(W_, relax["elbows"]) - W_) * blend[:, None]
if tail:
    tail_bone = rig.data.bones["Tail.0"]
    tail_bone.use_deform = True
    if tail.get("role"):
        from texraster import LABELS
        role_ids = np.empty(nV, np.int32)
        me.attributes["role"].data.foreach_get("value", role_ids)
        tail_weight = (role_ids == LABELS.index(tail["role"])).astype(float)
    else:
        tail_weight = bodyweights.smoothstep(*tail["fade_y"], V[:, 1])
        tail_weight *= 1 - bodyweights.smoothstep(*tail["fade_z"], V[:, 2])
    deform.append(tail_bone)
    W_ = np.c_[W_ * (1 - tail_weight[:, None]), tail_weight]
# at most 4 joints, normalised (what the game's skinning keeps)
idx = np.argsort(-W_, axis=1)[:, :4]; W4 = np.zeros_like(W_)
np.put_along_axis(W4, idx, np.take_along_axis(W_, idx, axis=1), axis=1); W4[W4 < 0.004] = 0
W4 /= np.maximum(W4.sum(1, keepdims=True), 1e-9)
drop = (W4 == 0) & (W_ > 0.004)                                          # (what the cap took: per joint, the weight it dropped)
lost = {b.name: round(float(W_[drop[:, k], k].sum()), 2) for k, b in enumerate(deform)}
common.log("4-joint cap: %d vertices lost a joint (the largest weight dropped %.3f); the weight dropped per joint %s"
           % (int(drop.any(1).sum()), float(np.where(drop, W_, 0).max()), json.dumps({k: v for k, v in lost.items() if v > 0})))
if HELP is not False:
    common.log("helper weight before / after the cap: %s" % json.dumps({b.name: [round(float(W_[:, k].sum()), 1), round(float(W4[:, k].sum()), 1)]
                                                                      for k, b in enumerate(deform) if b.name.split(".")[0] in bodyweights.HELPERS}))
for vg in list(skin.vertex_groups): skin.vertex_groups.remove(vg)
for k, b in enumerate(deform):
    nz = np.nonzero(W4[:, k] > 0)[0]
    if not len(nz): continue
    vg = skin.vertex_groups.new(name=b.name)
    for i in nz.tolist(): vg.add([i], float(W4[i, k]), "REPLACE")
if not any(m.type == "ARMATURE" for m in skin.modifiers): m = skin.modifiers.new("Rig", "ARMATURE"); m.object = rig
# ---- the owner's WEIGHTS edits on this body (2026-11-22, round 7): the Workshop's WEIGHTS tab on the body's own model
# saves bodies/<b>/tune/weights.json (deltas against these weights, per point at rest); laid on here as a character's
# export lays its own (Cast/src/weights_layer.py: generated + delta, the locked joints kept), then at most 4 joints again.
# Every character made from this body carries it; the body's library records the file's hash (the Workshop then shows
# the model as carrying the edit). The join's cut and neck line come from the Head / Neck weights: an edit there moves them.
CAST_SRC = Path(__file__).resolve().parents[2] / "Cast" / "src"
if str(CAST_SRC) not in sys.path: sys.path.insert(0, str(CAST_SRC))
import weights_layer
W4g = W4.copy(); LAYER = weights_layer.apply([skin], rig, D, log=common.log, rewrite=False)
if LAYER:
    gi2 = {g.index: g.name for g in skin.vertex_groups}; colx = {b.name: k for k, b in enumerate(deform)}
    Wl = np.zeros((nV, len(deform)))
    for v in me.vertices:
        for g in v.groups:
            k_ = colx.get(gi2.get(g.group))
            if k_ is not None: Wl[v.index, k_] = g.weight
    idx = np.argsort(-Wl, axis=1)[:, :4]; W4 = np.zeros_like(Wl)
    np.put_along_axis(W4, idx, np.take_along_axis(Wl, idx, axis=1), axis=1); W4[W4 < 0.004] = 0
    W4 /= np.maximum(W4.sum(1, keepdims=True), 1e-9)
    for vg in list(skin.vertex_groups): skin.vertex_groups.remove(vg)
    for k, b in enumerate(deform):
        nz = np.nonzero(W4[:, k] > 0)[0]
        if not len(nz): continue
        vg = skin.vertex_groups.new(name=b.name)
        for i in nz.tolist(): vg.add([i], float(W4[i, k]), "REPLACE")
    common.log("the owner's weights (tune/weights.json, %s) laid on: %d vertices differ from the generated weights" % (LAYER[:10], int((np.abs(Wl - W4g).max(1) > 1e-4).sum())))
meshes = [skin]
towel = bpy.data.objects.get("Towel") if prof.get("whole_parts") else None
if towel:
    towel.parent = rig
    if "rigid" in towel:
        del towel["rigid"]
    hips = towel.vertex_groups.new(name="Hips")
    thighs = [towel.vertex_groups.new(name="Thigh." + side) for side in ("L", "R")]
    zmin = min(v.co.z for v in towel.data.vertices)
    zmax = max(v.co.z for v in towel.data.vertices)
    for vertex in towel.data.vertices:
        follow = 0.42 * (1 - bodyweights.smoothstep(zmin, zmax, vertex.co.z))
        side = bodyweights.smoothstep(-0.12 * H, 0.12 * H, vertex.co.x)
        hips.add([vertex.index], 1 - follow, "REPLACE")
        thighs[0].add([vertex.index], follow * side, "REPLACE")
        thighs[1].add([vertex.index], follow * (1 - side), "REPLACE")
    towel.modifiers.new("Rig", "ARMATURE").object = rig
    meshes.append(towel)
# (SLA) the rigid pieces (whole_parts.rigid: the headset, the badge): all of each on its one joint
for o in [x for x in bpy.data.objects if x.type == "MESH" and x is not skin and x is not towel and "rigid" in x]:
    bn = o["rigid"]; del o["rigid"]
    if bn not in rig.data.bones:
        common.log("WARNING rigid piece %s: no joint %s in the rig (left on Root)" % (o.name, bn)); bn = "Root"
    rig.data.bones[bn].use_deform = True
    o.parent = rig
    for vg in list(o.vertex_groups): o.vertex_groups.remove(vg)
    o.vertex_groups.new(name=bn).add(list(range(len(o.data.vertices))), 1.0, "REPLACE")
    o.modifiers.new("Rig", "ARMATURE").object = rig
    meshes.append(o)
if len(meshes) > 1 + (1 if towel else 0):
    common.log("rigid pieces: %s" % ", ".join("%s on %s" % (o.name, o.vertex_groups[0].name) for o in meshes if o is not skin and o is not towel))
bpy.ops.wm.save_as_mainfile(filepath=str(B / "body.blend"))
(B / "body.json").write_text(json.dumps(dict(hands=hands, paws=paws), indent=1), encoding="utf-8")
castmesh.write(B / "body.castmesh", rig, meshes, NAME, mats={"CA_Fur": str(B / (NAME + "_Body"))})
common.library(B / "body_library.json", NAME, [(b.name, b.parent.name if b.parent else "", tuple(b.head_local)) for b in rig.data.bones], height=H)
_L = json.loads((B / "body_library.json").read_text(encoding="utf-8")); _L["weightsLayer"] = LAYER   # (the hash of the edit this model carries)
_L["deform"] = [b.name for b in rig.data.bones if b.use_deform]   # (SLA 2026-12-03: the joints the Creator's Weights tab offers)
(B / "body_library.json").write_text(json.dumps(_L, indent=1), encoding="utf-8")
per = {b.name: int((W4[:, k] > 0.05).sum()) for k, b in enumerate(deform)}
# (2026-12-01) the rig's check: bones inside the limbs, the ankles over the heels, the heels on their legs, no arm on the
# legs, nothing across them (rigmeasure.py) - the Workshop's RIG step shows it
import rigmeasure
RC = rigmeasure.measure(skin, rig, H, log=common.log)
(B / "rigcheck.json").write_text(json.dumps(RC, indent=1), encoding="utf-8")
if ENGINE == "voxel" and ENGINE_USED != "voxel": wcfg.setdefault("_warn", []).append("The Voxel Heat Diffuse weights could not be made (see the log): Blender's bone heat was used.")
common.step_done("body", NAME, "rig", bones=len(rig.data.bones), unweighted_fixed=int(empty.sum()), warn=" ".join(wcfg.get("_warn") or []), weights_layer=LAYER,
                 check="%d of %d" % (RC["passed"], RC["total"]), engine=ENGINE_USED)
common.log("body %s rigged: %d joints (%d deforming); %d vertices bone heat missed went to their nearest joint; per joint %s"
           % (NAME, len(rig.data.bones), len(deform), int(empty.sum()), json.dumps(per)))
