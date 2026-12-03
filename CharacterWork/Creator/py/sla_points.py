"""(SLA 2026-12-03) The Creator's Points screen saves here (plain python, no Blender):

    py -3.11 sla_points.py <kind> <name> <edit.json>

<edit.json> = {"points": {"elbow.L": [x, y, z], ...}} in Blender armature space (the space the points step writes). Each
point is set, marked placed by hand (`points_placed`: the points step keeps it, the rig's limb re-centring leaves it),
the points step is marked done and every later step stale (rig again to see it). The donor's Creator wrote the same
fields from C# (MokkiWeekend SaunaDemo.CreatorBodyPoints.cs); here the pipeline's own `common.save` writes them.
"""
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import common

kind, name, edit = sys.argv[1], sys.argv[2], Path(sys.argv[3])
pts = json.loads(edit.read_text(encoding="utf-8")).get("points") or {}
prof = common.load(kind, name)
assert prof is not None, "no profile %s/%s" % (kind, name)
have = prof.setdefault("points", {})
placed = set(prof.get("points_placed") or [])
for k, v in pts.items():
    have[k] = [round(float(c), 5) for c in v]
    placed.add(k)
prof["points_placed"] = sorted(placed)
common.save(kind, name, prof)
common.step_done(kind, name, "points", guessed=len(have) - len(placed), placed=len(placed), warn="")
common.log("points: %d set by hand (%s); %d placed by hand in all; the rig is stale: rig again" % (len(pts), ", ".join(sorted(pts)), len(placed)))
