"""Reopen a forged prop's editable source, change it, re-export it: the brief's round-trip check.

  blender --factory-startup -b -P Tools/PropForge/forge_roundtrip.py -- IntakeHead [--nudge Socket_HoseOut 0 0 0.015]

Opens ArtSource/Blender/<Name>.blend (Z-up, as saved before export), optionally moves one object by a Blender-space
offset (the default nudge raises the hose coupling 15 mm, so the change must show up in Unity), saves the source again,
re-exports Assets/SLA/Art/Models/<Name>.fbx and rewrites <Name>.forge.json with the new expected sockets.
Then: Tools/sla.sh check-props (Unity reimports and compares).
"""
import json
import os
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import sla_forge as F  # noqa: E402

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
name = argv[0] if argv else "IntakeHead"
nudge = ("Coupling", Vector((0, 0, 0.015)))
if "--nudge" in argv:
    i = argv.index("--nudge")
    nudge = (argv[i + 1], Vector(tuple(float(x) for x in argv[i + 2:i + 5])))
if "--no-nudge" in argv:
    nudge = None

src = os.path.join(F.SOURCES, name + ".blend")
bpy.ops.wm.open_mainfile(filepath=src)
root = bpy.data.objects[name]
_, before = F.report(root, name + " as reopened")
if nudge:
    ob = bpy.data.objects[nudge[0]]
    ob.location = Vector(ob.location) + nudge[1]
    print(f"ROUNDTRIP moved {nudge[0]} by {tuple(nudge[1])} (Blender metres)")
tris, sockets = F.report(root, name + " after edit")
for k in sockets:
    if sockets[k] != before.get(k):
        print(f"ROUNDTRIP {k} changed {before.get(k, {}).get('pos')} -> {sockets[k]['pos']}")
F.save_source(name)
F.export_fbx(root, os.path.join(F.MODELS, name + ".fbx"))
F.flush_exports()
F.write_forge_json(name, tris, sockets, roundtrip=True)
print("ROUNDTRIP done", name)
