"""Send a hand- or agent-edited founder .blend to the game (headless Blender 5.1): the round trip the forge lacks.

    blender --factory-startup -b --python-exit-code 1 -P Tools/CharacterForge/export_founder.py -- <edited.blend> [--out <fbx>] [--ao]

The forge (forge_founder.py) always starts again from Founder_Character.fbx and overwrites
ArtSource/Blender/Founder.blend. So: copy Founder.blend to a name of your own (e.g. Founder_Edit.blend), edit that in
Blender (weights, sculpt, shape keys, materials, a bone nudged), save, then run this on it. It
  - checks the objects the game needs are there: armature "Founder", skinned mesh "FounderBody" with its shape keys;
  - keeps at most four bones a vertex, renormalised (what Unity skins with), and says how many vertices it trimmed;
  - optionally re-bakes the vertex AO (--ao: after a sculpt);
  - rewrites the manifest (Founder.rig.json) from the edited rig: bones, vertex and triangle counts, materials, shapes.
    The eye, lid and mouth numbers are build-time measurements: they are carried over from the current manifest
    (a moved eye needs a forge change, not this);
  - exports with the forge's own FBX settings.
Without --out it writes Assets/SLA/Art/Characters/Founder.fbx and both copies of Founder.rig.json; with --out it writes
only that FBX and a manifest beside it (a dry run: nothing in Assets changes). Then: bash Tools/sla.sh build,
bash Tools/sla.sh check-props (the import against the new manifest), bash Tools/sla.sh founder, and look at the frames.
The hats are fitted to the head in ArtSource/Blender/Founder.blend: after a head change, re-forge them against it.
"""
import json
import os
import sys

import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if not argv or argv[0].startswith("--"):
    raise SystemExit("usage: ... export_founder.py -- <edited.blend> [--out <fbx>] [--ao]")
SRC_BLEND = os.path.abspath(argv[0])
OUT = os.path.abspath(argv[argv.index("--out") + 1]) if "--out" in argv else None
bpy.ops.wm.open_mainfile(filepath=SRC_BLEND)

import forge_founder as F  # noqa: E402  (its main() does not run on import: this reuses its helpers and settings)


def log(*a):
    print("EXPORT", *a)


arm = bpy.data.objects.get("Founder")
body = bpy.data.objects.get("FounderBody")
if arm is None or arm.type != "ARMATURE":
    raise SystemExit("EXPORT no armature named 'Founder' in " + SRC_BLEND)
if body is None or body.type != "MESH" or not body.data.shape_keys:
    raise SystemExit("EXPORT no mesh 'FounderBody' with shape keys in " + SRC_BLEND)
if not any(m.type == "ARMATURE" and m.object == arm for m in body.modifiers):
    raise SystemExit("EXPORT 'FounderBody' is not skinned to 'Founder' (its Armature modifier is missing)")
extra = [o.name for o in bpy.context.scene.objects if o.type == "MESH" and o is not body and o.parent == arm]
if extra:
    log("note: other meshes under the rig are not exported (the game uses one skinned mesh):", ", ".join(extra))

for o in (arm, body):                      # a hidden object cannot be selected for the export
    o.hide_viewport = False
    try:
        o.hide_set(False)
    except RuntimeError:
        raise SystemExit("EXPORT '%s' is not in the scene's view layer" % o.name)
F.limit_influences(body, 4)
if "--ao" in argv:
    F.ao(body)
    log("vertex AO baked again")

old_path = os.path.join(F.OUT_DIR, "Founder.rig.json")
with open(old_path) as f:
    old = json.load(f)
man = dict(old)
man["bones"] = [{"name": b.name, "parent": b.parent.name if b.parent else None, "deform": b.use_deform,
                 "head": F.unity(b.head_local), "tail": F.unity(b.tail_local)} for b in arm.data.bones]
man["vertices"] = len(body.data.vertices)
man["triangles"] = sum(len(p.vertices) - 2 for p in body.data.polygons)
man["materials"] = [m.name for m in body.data.materials]
man["shapes"] = [k.name for k in body.data.shape_keys.key_blocks[1:]]
man["blend"] = os.path.relpath(SRC_BLEND, F.ROOT).replace("\\", "/")

old_bones = {b["name"]: b for b in old["bones"]}
moved = [b["name"] for b in man["bones"] if b["name"] not in old_bones
         or max(abs(x - y) for x, y in zip(b["head"], old_bones[b["name"]]["head"])) > 0.001]
for k in ("vertices", "triangles"):
    if man[k] != old[k]:
        log("%s %d -> %d" % (k, old[k], man[k]))
if set(man["shapes"]) != set(old["shapes"]):
    log("shapes changed: the game drives", ", ".join(old["shapes"]), "| now", ", ".join(man["shapes"]))
if set(man["materials"]) != set(old["materials"]):
    log("materials changed: a new slot needs an entry in Founder.materials.json (the forge's MAT) to get a colour")
if moved:
    log("bones moved or added (more than 1 mm):", ", ".join(moved[:12]), "..." if len(moved) > 12 else "")
missing = sorted(set(old_bones) - {b["name"] for b in man["bones"]})
if missing:
    raise SystemExit("EXPORT bones the game poses are missing: " + ", ".join(missing))

if OUT:
    F.export(arm, body, OUT)
    with open(os.path.splitext(OUT)[0] + ".rig.json", "w") as f:
        json.dump(man, f, indent=1)
    log("dry run: wrote", OUT, "and its manifest; Assets unchanged")
else:
    for d in (F.OUT_DIR, F.RES_DIR):
        with open(os.path.join(d, "Founder.rig.json"), "w") as f:
            json.dump(man, f, indent=1)
    F.export(arm, body, os.path.join(F.OUT_DIR, "Founder.fbx"))
    log("wrote Assets/SLA/Art/Characters/Founder.fbx and Founder.rig.json: now build, check-props, founder")
log("done: %d vertices, %d triangles, %d bones, %d shapes" % (man["vertices"], man["triangles"], len(man["bones"]), len(man["shapes"])))
