"""(2026-11-25, CHAR-12) A check, not a step: a head's jaw the GAME's way, in numbers and clay.

  blender -b --python head_jawcheck.py -- <head name> [opens=0,0.25,0.5,0.75]

From build/head_neutral.blend (the resting face baked, the head's Workshop layers laid on, jawOpenFix fitted) and
build/head_rig.blend (the sculpt as modelled). The jaw opened as CastActor opens it: the Jaw turned by jawDeg x jawOpen, the
key jawOpenFix at jawOpen (held at open_at past it), the skin's own weights (the game's 4 biggest). Prints:
  open      at open_at: how far the mouth is from the modelled one (the jaw's skin; ~0 mm when the key fits the weights)
  closed    the lower lip's middle: its gap to the upper lip (mm; the lips should meet) and how far the jaw's front sits in
            front of the sculpt's (mm; + = the chin pushed forward: the long square chin of a hinge set too high)
  jaw       how many vertices the jaw moves (> 5 %), and the lowest one's height
Writes build/review/jaw/jaw_<side|front|tq>_<open>.png and jaw_sheet.png (rows: side, front, three-quarter; columns: the
openings, then the sculpt).
"""
import json
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import common

CAST_SRC = common.WORK / "Cast" / "src"
if str(CAST_SRC) not in sys.path: sys.path.insert(0, str(CAST_SRC))
import jawfix

argv = sys.argv[sys.argv.index("--") + 1:]
NAME = argv[0]; OPT = dict(a.split("=", 1) for a in argv[1:])
D = common.folder("head", NAME); B = D / "build"; prof = common.load("head", NAME); P = prof.get("points") or {}
OPENS = [float(x) for x in OPT.get("opens", "0,0.25,0.5,0.75").split(",")]
L = json.loads(common.stage(B, "neutral", "library").read_text(encoding="utf-8"))
jaw_deg = float(L.get("jawDeg", 24.0)); OA = float(L.get("openAt") or prof.get("open_at", 0.75))
bpy.ops.wm.open_mainfile(filepath=str(common.stage(B, "rig", "blend")))
SCULPT = {o.name: np.array([v.co[:] for v in o.data.vertices]) for o in bpy.data.objects if o.type == "MESH"}
bpy.ops.wm.open_mainfile(filepath=str(common.stage(B, "neutral", "blend")))
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE"); skin = bpy.data.objects["Skin"]
UJ = jawfix.under_jaw(arm); wj = jawfix.share(skin, arm, UJ)
N, K = jawfix.key_delta(skin)
K = np.zeros_like(N) if K is None else K
S = SCULPT["Skin"]


def opened(k):
    Lj, tj = jawfix.opening(arm, skin, math.radians(jaw_deg * k))
    kk = min(k, OA) if L.get("openAt") else k
    return jawfix.skin(N + kk * K, wj, Lj, tj)


out = {}
G = opened(OA); jawv = wj > 0.05
out["open_mm"] = round(float(np.linalg.norm(G[jawv] - S[jawv], axis=1).max()) * 1000, 2) if jawv.any() else 0.0
mid = np.abs(N[:, 0]) < 0.01
low = mid & (wj > 0.6); upp = mid & (wj < 0.15) & (N[:, 2] > float(P.get("lip_lo.C", [0, 0, 0])[2]))
if low.any() and upp.any() and "lip_lo.C" in P:
    near_lo = low & (np.linalg.norm(S - np.array(P["lip_lo.C"]), axis=1) < 0.03)   # (the lower lip's own skin, found in the sculpt)
    if not near_lo.any(): near_lo = low
    from mathutils.kdtree import KDTree
    kd = KDTree(int(upp.sum())); ui = np.nonzero(upp)[0]
    for i, v in zip(ui, N[upp]): kd.insert(Vector(v.tolist()), int(i))
    kd.balance()
    out["closed_gap_mm"] = round(min(kd.find(Vector(v.tolist()))[2] for v in N[near_lo]) * 1000, 1)
    out["chin_forward_mm"] = round((float(S[wj > 0.6, 1].min()) - float(N[wj > 0.6, 1].min())) * 1000, 1)
out["jaw_vertices"] = int(jawv.sum()); out["jaw_lowest_z"] = round(float(N[jawv, 2].min()), 4) if jawv.any() else None
out["jaw_deg"] = round(jaw_deg, 2); out["open_at"] = OA
common.log("jawcheck %s: %s" % (NAME, json.dumps(out)))
# ---- clay
R = B / "review" / "jaw"; R.mkdir(parents=True, exist_ok=True)
sc = bpy.context.scene; sc.render.engine = "BLENDER_WORKBENCH"; sc.render.resolution_x = 360; sc.render.resolution_y = 360
sc.display.shading.light = "MATCAP"; sc.display.shading.color_type = "SINGLE"
for o in list(bpy.data.objects):
    if o.type == "MESH" and o is not skin: o.hide_render = True
skin.modifiers.clear()
if skin.data.shape_keys: skin.shape_key_clear()
size = float(prof.get("size", 0.45)); fr = prof.get("frame") or {}
lo = np.array(P.get("lip_lo.C", [0, -0.05, 0.1])); ctr = Vector((0.0, float(lo[1]) * 0.6, float(lo[2]) + 0.06 * size / 0.45))
cd = bpy.data.cameras.new("c"); cd.type = "ORTHO"; cd.ortho_scale = 0.58 * size
cam = bpy.data.objects.new("c", cd); sc.collection.objects.link(cam); sc.camera = cam
VIEWS = (("side", Vector((1.3 * size, 0, 0))), ("front", Vector((0, -1.3 * size, 0))), ("tq", Vector((0.92 * size, -0.92 * size, 0.1 * size))))
cols = [("%.2f" % k, opened(k)) for k in OPENS] + [("sculpt", S)]
for cn, X in cols:
    skin.data.vertices.foreach_set("co", X.astype(np.float32).ravel()); skin.data.update()
    for vn, off in VIEWS:
        cam.location = ctr + off; cam.rotation_euler = (ctr - cam.location).to_track_quat("-Z", "Y").to_euler()
        sc.render.filepath = str(R / ("jaw_%s_%s.png" % (vn, cn))); bpy.ops.render.render(write_still=True)
# the sheet (rows: the views, columns: the openings then the sculpt)
W_, H_ = 360, 360; sheet = np.ones((H_ * len(VIEWS), W_ * len(cols), 4), np.float32)
for r_, (vn, _) in enumerate(VIEWS):
    for c_, (cn, _) in enumerate(cols):
        im = bpy.data.images.load(str(R / ("jaw_%s_%s.png" % (vn, cn))))
        px = np.array(im.pixels[:], np.float32).reshape(im.size[1], im.size[0], 4)[:H_, :W_]
        sheet[(len(VIEWS) - 1 - r_) * H_:(len(VIEWS) - r_) * H_, c_ * W_:(c_ + 1) * W_] = px; bpy.data.images.remove(im)
img = bpy.data.images.new("sheet", W_ * len(cols), H_ * len(VIEWS)); img.pixels = sheet.ravel()
img.filepath_raw = str(R / "jaw_sheet.png"); img.file_format = "PNG"; img.save()
(R / "jaw.json").write_text(json.dumps(out, indent=1), encoding="utf-8")
common.log("jawcheck %s: the sheet %s (columns: %s, the sculpt)" % (NAME, R / "jaw_sheet.png", ", ".join(c for c, _ in cols[:-1])))
