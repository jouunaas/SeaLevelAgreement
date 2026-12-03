"""(2026-11-25, CHAR-13) A check, not a step: a head's blink the GAME's way, in numbers and clay.

  blender -b --python head_lidcheck.py -- <head name> [stage=rig|neutral] [tag=now]

From build/head_<stage>.blend and its library's blink (every lid joint's full turn: the lid fan's joints too). Each lid joint is
turned by its blink x the amount (0, 0.5, 1) about its rest head, the skin skinned by its own weights. Printed, per eye, in
segments along the lid (inner corner -> outer corner):
  gap    the upper lid's edge to the lower lid's edge with the eye shut (mm; ~0 = it closes there)
  sink   how far the lid's skin sinks toward the eye's centre as it turns (mm; a chord, not an arc: the skin dents)
  poke   skin points inside the eyeball with the eye shut (the ball pokes through the lid)
  clear  (CHAR-16 slice 5) the closest shut point in front of the eye, x its radius; touch: points within 1 % of the ball
         (the flat triangles between such points cut in: the game shows the eye through the lid)
Writes build/review/lid/lid_<eye>_<amount>.png and lid_sheet.png (rows: the eyes; columns: open, half, shut, shut with the
backs culled as the game draws it, shut seen from the side; the eyeballs red: red in a shut eye = the eye shows through).
  gap is point to EDGE (each upper-rim point to the lower rim's edges), the worst point of the segment; open_segments: how
  many of the five are open by more than 2 % of the eye's radius (CHAR-16 slice 5).
"""
import json
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Quaternion, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import common

argv = sys.argv[sys.argv.index("--") + 1:]
NAME = argv[0]; OPT = dict(a.split("=", 1) for a in argv[1:])
STAGE = OPT.get("stage", "rig"); TAG = OPT.get("tag", "now")
D = common.folder("head", NAME); B = D / "build"; prof = common.load("head", NAME)
L = json.loads(common.stage(B, STAGE, "library").read_text(encoding="utf-8"))
BLINK = {e["b"]: e["q"] for e in (L.get("blink") or [])}
bpy.ops.wm.open_mainfile(filepath=str(common.stage(B, STAGE, "blend")))
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE"); skin = bpy.data.objects["Skin"]
for o in bpy.data.objects:
    if o.type == "MESH" and not any(m.type == "ARMATURE" for m in o.modifiers) and o.vertex_groups: m = o.modifiers.new("Rig", "ARMATURE"); m.object = arm
EYES = {s: (np.array(c[:]), r) for s, (c, r) in common.fitted_eyes(prof).items()}
S0 = np.array([v.co[:] for v in skin.data.vertices])
gi = {g.index: g.name for g in skin.vertex_groups}
LIDW = {}
for v in skin.data.vertices:
    for g in v.groups:
        n = gi.get(g.group, "")
        if n.startswith("Lid.") and g.weight > 1e-4: LIDW.setdefault(n[-1], np.zeros(len(S0)))[v.index] += g.weight


def posed(k):
    for pb in arm.pose.bones: pb.rotation_mode = "QUATERNION"; pb.rotation_quaternion = Quaternion()
    for b, q in BLINK.items():
        pb = arm.pose.bones.get(b)
        if pb is None: continue
        R = pb.bone.matrix_local.to_quaternion(); qq = Quaternion().slerp(Quaternion(q), k)
        pb.rotation_quaternion = R.inverted() @ qq @ R
    if skin.data.shape_keys:                                             # (the lids' corrective as the game drives it: the closing squared)
        for kn in ("lidSkinFixLeft", "lidSkinFixRight"):
            kb = skin.data.shape_keys.key_blocks.get(kn)
            if kb: kb.value = k * k
    bpy.context.view_layer.update(); dg = bpy.context.evaluated_depsgraph_get()
    ev = skin.evaluated_get(dg); me = ev.to_mesh(); P = np.array([v.co[:] for v in me.vertices]); ev.to_mesh_clear()
    return P


P1 = posed(1.0); Ph = posed(0.5)
me = skin.data; E = np.empty(len(me.edges) * 2, np.int64); me.edges.foreach_get("vertices", E); E = E.reshape(-1, 2)
LE = np.empty(len(me.loops), np.int64); me.loops.foreach_get("edge_index", LE)
EC = np.bincount(LE, minlength=len(me.edges)); BV = np.unique(E[EC == 1].ravel())
out = {}
for side, (c, r) in EYES.items():
    dv = S0[BV] - c; dist = np.linalg.norm(dv, axis=1)
    rim = BV[(dist < 1.6 * r) & (-dv[:, 1] > -0.35 * r) & (S0[BV][:, 0] * (1.0 if side == "L" else -1.0) > 0)]   # (this eye's side only: CHAR-16 slice 5)
    if len(rim) < 8: out[side] = "no rim"; continue
    P = S0[rim] - c; sx = 1.0 if side == "L" else -1.0
    inner, outer = P[np.argmin(P[:, 0] * sx)], P[np.argmax(P[:, 0] * sx)]
    ax = outer - inner; ax /= np.linalg.norm(ax); f0 = np.array([0, -1.0, 0]); f0 -= f0.dot(ax) * ax; f0 /= np.linalg.norm(f0); up0 = np.cross(f0, ax)
    if up0[2] < 0: up0 = -up0
    hmid = 0.5 * (inner.dot(up0) + outer.dot(up0)); hp = P @ up0 - hmid
    a0, a1 = inner.dot(ax), outer.dot(ax); s = (P @ ax - a0) / max(a1 - a0, 1e-9)
    upp, low = rim[hp > 0.05 * r], rim[hp < -0.05 * r]
    segs = []; open_ = []
    # (2026-11-26, CHAR-16 slice 5) the lower rim as its EDGES (point-to-edge: the rim's own point spacing no longer counts),
    # and per segment the WORST upper point (an opening anywhere in it shows): ~0 = shut there
    ls_ = set(int(x) for x in low); seg_ = [(a_, b_) for a_, b_ in E[EC == 1] if int(a_) in ls_ and int(b_) in ls_]
    A_ = np.array([P1[a_] for a_, _ in seg_]) if seg_ else np.zeros((0, 3)); B_ = np.array([P1[b_] for _, b_ in seg_]) if seg_ else np.zeros((0, 3))
    def to_edge(x_):
        if not len(A_): return float(np.linalg.norm(P1[low] - x_, axis=1).min()) if len(low) else float("nan")
        d_ = B_ - A_; t_ = np.clip(np.einsum("ij,ij->i", x_ - A_, d_) / np.maximum(np.einsum("ij,ij->i", d_, d_), 1e-12), 0, 1)
        return float(np.linalg.norm(A_ + d_ * t_[:, None] - x_, axis=1).min())
    for k in range(5):
        lo_, hi_ = k / 5, (k + 1) / 5
        su = upp[(s[hp > 0.05 * r] >= lo_) & (s[hp > 0.05 * r] < hi_)]
        gap = max(to_edge(P1[i]) for i in su) * 1000 if len(su) and len(low) else None
        segs.append(None if gap is None else round(gap, 1)); open_.append(gap is not None and gap > 0.02 * r * 1000)
    w = LIDW.get(side, np.zeros(len(S0))); lid = (w > 0.5) & (np.linalg.norm(S0 - c, axis=1) < 2.2 * r) & ((S0[:, 1] - c[1]) < 0)
    sink = float(((np.linalg.norm(P1[lid] - c, axis=1) - np.linalg.norm(S0[lid] - c, axis=1))).min()) * 1000 if lid.any() else 0.0
    front = (P1[:, 1] - c[1]) < -0.2 * r
    poke = int((front & (np.linalg.norm(P1 - c, axis=1) < 0.985 * r)).sum())
    # (2026-11-26, CHAR-16 slice 5) how far the shut lid stays off the ball: the closest front point (x r) and how many lie
    # within 1 % of it (on the ball: the flat triangles between them cut in - the eye shows through in the game)
    dd = np.linalg.norm(P1 - c, axis=1) / r; nearf = front & (dd < 1.3)
    clear = float(dd[nearf].min()) if nearf.any() else None; touch = int((front & (dd < 1.01)).sum())
    out[side] = dict(gap_mm_inner_to_outer=segs, open_segments=int(sum(open_)), sink_mm=round(sink, 1), poke=poke, clear_x_r=None if clear is None else round(clear, 4), touch=touch, rim=int(len(rim)))
common.log("lidcheck %s (%s): blink %s; %s" % (NAME, STAGE, json.dumps(prof.get("blink", {}).get("L")), json.dumps(out)))
# ---- clay: each eye from the front at 0 / 0.5 / 1, and shut from the side
R_ = B / "review" / "lid"; R_.mkdir(parents=True, exist_ok=True)
sc = bpy.context.scene; sc.render.engine = "BLENDER_WORKBENCH"; sc.render.resolution_x = 360; sc.render.resolution_y = 300
sc.display.shading.light = "MATCAP"; sc.display.shading.color_type = "OBJECT"
for o in bpy.data.objects:                                               # (CHAR-16 slice 5: the eyeballs red, the rest clay)
    if o.type == "MESH": o.color = (0.85, 0.12, 0.10, 1.0) if o.name.startswith("Eye") else (0.8, 0.8, 0.8, 1.0)
cd = bpy.data.cameras.new("c"); cd.type = "ORTHO"; cam = bpy.data.objects.new("c", cd); sc.collection.objects.link(cam); sc.camera = cam
shots = []
for side, (c, r) in EYES.items():
    cd.ortho_scale = 5.2 * r; ctr = Vector(c.tolist())
    for k, view in ((0.0, "front"), (0.5, "front"), (1.0, "front"), (1.0, "culled"), (1.0, "side")):
        posed(k); sc.display.shading.show_backface_culling = view == "culled"   # (the game draws the fronts only: a fold shows as a hole)
        off = Vector((0, -12 * r, 0)) if view in ("front", "culled") else Vector(((12 * r) if side == "L" else (-12 * r), -4 * r, 0))
        cam.location = ctr + off; cam.rotation_euler = (ctr - cam.location).to_track_quat("-Z", "Y").to_euler()
        f = R_ / ("%s_lid_%s_%s_%.1f.png" % (TAG, side, view, k)); sc.render.filepath = str(f); bpy.ops.render.render(write_still=True); shots.append(f)
W_, H_ = 360, 300; cols = 5; rows = len(shots) // cols
sheet = np.ones((H_ * rows, W_ * cols, 4), np.float32)
for i, f in enumerate(shots):
    im = bpy.data.images.load(str(f)); px = np.array(im.pixels[:], np.float32).reshape(im.size[1], im.size[0], 4)[:H_, :W_]
    r_, c_ = divmod(i, cols); sheet[(rows - 1 - r_) * H_:(rows - r_) * H_, c_ * W_:(c_ + 1) * W_] = px; bpy.data.images.remove(im)
img = bpy.data.images.new("s", W_ * cols, H_ * rows); img.pixels = sheet.ravel(); img.filepath_raw = str(R_ / ("%s_lid_sheet.png" % TAG)); img.file_format = "PNG"; img.save()
common.log("lidcheck sheet: %s" % (R_ / ("%s_lid_sheet.png" % TAG)))
