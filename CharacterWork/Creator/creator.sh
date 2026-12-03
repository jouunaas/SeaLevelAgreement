#!/usr/bin/env bash
# Sea Level Agreement's Character Creator, ported from MokkiWeekend CharacterWork/Creator (2026-12-03; Docs/CREATOR_PORT.md).
# Here: Blender from $BLENDER or the Steam install, the system py -3.11 (numpy, scipy, Pillow), no CharacterKit.
# Donor header follows. The Character Creator's steps (2026-11-20, CHAR-08; agents/briefs/CHAR-08-character-creator.md). The Cast Workshop runs
# these for its buttons; a person or an agent runs the same by hand. Profiles: CharacterWork/Profiles/<heads|bodies|characters>/<name>/.
#   ./creator.sh list                                   every profile and its steps
#   ./creator.sh head new <name> <file.glb> [size=0.45] a new head profile from a Tripo PARTS file, then its IMPORT step
#   ./creator.sh head <name> <step> [args]              a head step: import | parts | eyes | points | rig | neutral | faces | ready
#   ./creator.sh body new <name> legacy=<Cast name>     a body of the frozen cast (rigged, weighted, painted), then its IMPORT
#   ./creator.sh body new <name> <file.fbx|glb> [height=1.75] [turn=0]   a body from a full Tripo model (T / A pose), then IMPORT
#   ./creator.sh body <name> <step>                     a body step: import | points | rig | headoff | poses | ready
#   ./creator.sh body <name> game [install]             (SLA) the body's weights + joints into the game founder (dry run without install)
#   ./creator.sh body <name> face [install]             (SLA) the founder's face again from the profile's "face" markers and tuning, then `game`
#   ./creator.sh character new <name> <head> <body>     a new character from a ready head and a ready body
#   ./creator.sh character <name> <step>                join | bridge (quick) | joincheck | export | install (into the game)
#   ./creator.sh character <name> uninstall            out of the game's files (its profile stays)
#   ./creator.sh head <name> jawcheck [opens=0,0.25,0.5,0.75]   check: the jaw opened the game's way (build/review/jaw)
#   ./creator.sh head <name> relief [rounds=40] [strength=1] [off]   the carved fur relief (tufts, wedges) smoothed off: the head's Shape layer; then neutral, faces, ready
#   ./creator.sh body <name> bendcheck [side=R]         check: the arm's volume bent (build/review/bend)
#   ./creator.sh body <name> aposecheck [deg=40]        check: a T-posed body put in an A-pose by its rig, the POINTS guess against the truth
#   ./creator.sh body <name> rigcheck [tag=now]         check: bones in the limbs, ankles over the heels, heels on their legs (build/review/rig)
#   ./creator.sh character <name> contacts [set=neck|mouth]   check: the hand contacts / the neck / the open mouth in clay
#   ./creator.sh character <name> neckcheck [tag=now]   check: head turns and nods the game's way, seated, numbers and clay (build/review/neck)
#   ./creator.sh refresh                                after a tool change: every Creator body's stale steps, every installed character again
#   ./creator.sh pool [list]                            the game's characters (the pool: Resources/Cast/cast_pool.txt), in order
#   ./creator.sh character <name> pool add [name=NAME] [at=N]   "add to the game": the lobby, the car, the seats, the bots
#                                                       and the network pick from the pool (again = rename / move); build after
#   ./creator.sh character <name> pool remove           out of the game (it stays installed: the Workshop keeps it)
# A step reads its answers from profile.json, writes build/ (the .castmesh the Workshop opens) and marks itself done.
set -e
HERE="$(cd "$(dirname "$0")" && pwd -W 2>/dev/null || pwd)"
BLENDER="${BLENDER:-/e/SteamLibrary/steamapps/common/Blender/blender.exe}"
[ -x "$BLENDER" ] || { echo "[creator] no Blender at $BLENDER (set BLENDER)" >&2; exit 1; }
PYW() { py -3.11 "$@"; }   # (the donor ran its kit venv; here the system Python 3.11)
PY=PYW
PROF="$HERE/../Profiles"
bl() { local script="$1"; shift; local log="$LOGDIR/$(basename "$script" .py).log"; local rc=0
  "$BLENDER" -b --factory-startup --python-exit-code 1 --python "$HERE/py/$script" -- "$@" > "$log" 2>&1 || rc=$?
  grep -E "^CREATOR|Error|Traceback|^  File|line [0-9]+, in|AssertionError" "$log" | grep -v "HIPEW\|EXR codec" | tail -${TAILN:-40} || true
  if [ $rc -ne 0 ] || grep -q "^Traceback" "$log"; then echo "[creator] $script FAILED (exit $rc): $log" >&2; return 1; fi; }
KIND="${1:?list | head | body | character}"
if [ "$KIND" = list ]; then "$PY" -I "$HERE/py/profiles.py" list; exit 0; fi
if [ "$KIND" = pool ]; then shift; "$PY" -I "$HERE/py/profiles.py" pool "$@"; exit $?; fi
if [ "$KIND" = refresh ]; then                                         # (every Creator body's stale steps, then every installed character)
  plan="$("$PY" -I "$HERE/py/profiles.py" refresh | tr -d '\015')"; [ -n "$plan" ] || { echo "[creator] refresh: nothing stale, nothing installed"; exit 0; }
  echo "$plan" | sed 's/^/[creator] refresh plan: /'
  while read -r k n s; do echo "[creator] refresh: $k $n $s"; bash "$0" "$k" "$n" "$s" || { echo "[creator] refresh stopped at $k $n $s" >&2; exit 1; }; done <<< "$plan"
  exit 0
fi
case "$KIND" in head) DIRK=heads;; body) DIRK=bodies;; character) DIRK=characters;; *) sed -n 2,19p "$0"; exit 1;; esac
NAME="${2:?name}"; shift 2 || true
if [ "$NAME" = new ]; then
  NAME="${1:?name}"; shift
  "$PY" -I "$HERE/py/profiles.py" new "$KIND" "$NAME" "$@"
  STEP=import; [ "$KIND" = character ] && STEP=pair
else
  STEP="${1:?step}"; shift || true
fi
LOGDIR="$PROF/$DIRK/$NAME/build/logs"; mkdir -p "$LOGDIR"
case "$KIND:$STEP" in
  head:import)  bl head_import.py "$NAME" "$@" ;;
  head:parts)   bl head_parts.py "$NAME" "$@" ;;
  head:eyes)    bl head_eyes.py "$NAME" "$@" ;;
  head:points)  bl head_points.py "$NAME" "$@" ;;
  head:rig)     bl head_rig.py "$NAME" "$@" ;;
  head:neutral) bl head_neutral.py "$NAME" "$@" ;;
  head:faces)   bl head_faces.py "$NAME" "$@" ;;
  head:relief)  bl head_relief.py "$NAME" "$@" ;;                 # (CHAR-16 step 1: the carved fur relief smoothed into tune/shape.json - [rounds=40] [strength=1] [off] [replace]; then NEUTRAL, FACES, READY)
  head:lidcheck) bl head_lidcheck.py "$NAME" "$@" ;;              # (a check: the blink the game's way, per segment of the lid: build/review/lid)
  head:jawcheck) bl head_jawcheck.py "$NAME" "$@" ;;              # (a check: the jaw the game's way, in numbers and clay: build/review/jaw)
  head:ready)   bl head_tex.py "$NAME" "$@" && "$PY" -I "$HERE/py/paintapply.py" head "$NAME" && "$PY" -I "$HERE/py/profiles.py" ready head "$NAME" ;;
  head:coat)    "$PY" -I "$HERE/py/head_coat.py" "$NAME" "$@" ;;              # (CHAR-15: the head's coat colour - body=<b> | rgb=r,g,b | reset; then READY)
  body:import)  bl body_import.py "$NAME" "$@" ;;
  body:points)  bl body_points.py "$NAME" "$@" ;;
  body:rig)     bl body_rig.py "$NAME" "$@" ;;
  body:headoff) bl body_headoff.py "$NAME" "$@" ;;                   # (CHAR-14: the old head cut off along the owner's plane - checked, the body's files stay whole)
  body:poses)   bl body_poses.py "$NAME" "$@" ;;
  body:ready)   bl body_tex.py "$NAME" "$@" && "$PY" -I "$HERE/py/paintapply.py" body "$NAME" && "$PY" -I "$HERE/py/profiles.py" ready body "$NAME" ;;
  body:bendcheck) bl body_bendcheck.py "$NAME" "$@" ;;                # (a check, not a step: the arms' volume bent, in numbers and clay)
  body:aposecheck) "$PY" -I "$HERE/py/body_aposecheck.py" "$BLENDER" "$NAME" "$@" ;;   # (a check: the T-posed body in an A-pose by its own rig, the POINTS guess against the truth)
  body:rigcheck) bl body_rigcheck.py "$NAME" "$@" ;;
  body:face)    FB="$PROF/bodies/$NAME/build/game"; mkdir -p "$FB"; rc=0   # (SLA slice 3: the forge again with the profile's face markers and tuning, then the graft - [install])
                "$BLENDER" --factory-startup -b --python-exit-code 1 -P "$HERE/../../Tools/CharacterForge/forge_founder.py" -- --face "$PROF/bodies/$NAME/profile.json"                   --face-auto "$FB/face_auto.json" --nosave --blend "$FB/Founder_forge.blend" --out "$FB/forge_only.fbx" > "$LOGDIR/forge_face.log" 2>&1 || rc=$?
                grep -E "^FOUNDER (eye|jaw|mouth|  shape|done)|Error|Traceback" "$LOGDIR/forge_face.log" | sed 's/^FOUNDER/CREATOR face:/' | tail -30 || true
                if [ $rc -ne 0 ] || grep -q "^Traceback" "$LOGDIR/forge_face.log"; then echo "[creator] the face's forge FAILED (exit $rc): $LOGDIR/forge_face.log" >&2; exit 1; fi
                bl sla_graft.py "$NAME" "$@" ;;
  body:game)    bl sla_graft.py "$NAME" "$@" ;;                     # (SLA: the body's weights and joints into today's game founder - [install])                  # (a check: bones in the limbs, ankles over the heels, heels on their legs - numbers and clay, rest and seated)
  character:pair) "$PY" -I "$HERE/py/profiles.py" step character "$NAME" pair ;;
  character:pool) OP="${1:-list}"; shift || true; "$PY" -I "$HERE/py/profiles.py" pool "$OP" "$NAME" "$@" ;;
  character:uninstall) "$PY" -I "$HERE/py/profiles.py" uninstall "$NAME" ;;
  character:contacts) bl char_contacts.py "$NAME" "$@" ;;             # (a check: the hands at the face, the neck, the open mouth; set=neck|mouth)
  character:neckcheck) bl char_neckcheck.py "$NAME" "$@" ;;          # (a check: the head turned and nodded the game's way, seated; the head / body weights)
  character:cut|character:place|character:join) bl char_build.py "$NAME" join && "$PY" -I "$HERE/py/paintapply.py" character "$NAME" ;;
  character:bridge) bl char_build.py "$NAME" bridge ;;              # (CHAR-14: the join again, quick - the poses not solved, the head maps kept)
  character:neck-preview) bl char_build.py "$NAME" neck-preview ;;
  character:joincheck) bl char_joincheck.py "$NAME" "$@" && bl weld_view.py "$NAME" tag=joincheck ;;   # (a check: the join in numbers and clay)
  character:export|character:install) bl char_build.py "$NAME" join && "$PY" -I "$HERE/py/paintapply.py" character "$NAME" && bl char_export.py "$NAME" "$STEP" && "$PY" -I "$HERE/py/paintapply.py" furchar "$NAME" ;;
  *:ready)      "$PY" -I "$HERE/py/profiles.py" ready "$KIND" "$NAME" ;;
  *) echo "[creator] no step $KIND $STEP" >&2; exit 1 ;;
esac
