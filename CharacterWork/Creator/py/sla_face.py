"""(SLA 2026-12-03, Docs/CREATOR_PORT.md slice 3) The Creator's Face tab saves the face markers and tuning here (plain
python, no Blender):

    py -3.11 sla_face.py <body name> <edit.json>

<edit.json> = {"face": {...}}: the whole block the forge reads with `--face` (Tools/CharacterForge/forge_founder.py: eyes,
jaw, jaw_weights, seam, shapes; places in the forge's final frame). It replaces the profile's "face" block; an empty block
means the forge's own fit. The face step (`creator.sh body <name> face`) then forges the founder again with it.
"""
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import common

name, edit = sys.argv[1], Path(sys.argv[2])
face = json.loads(edit.read_text(encoding="utf-8")).get("face")
assert isinstance(face, dict), "edit.json: no face block"
prof = common.load("body", name)
assert prof is not None, "no profile body/%s" % name
prof["face"] = face
common.save("body", name, prof)
parts = [k + (" " + ",".join(sorted(face[k])) if isinstance(face[k], dict) else "") for k in sorted(face)]
common.log("face: saved (%s); build the face (Face tab, or creator.sh body %s face) to see it" % ("; ".join(parts) or "the forge's own fit", name))
