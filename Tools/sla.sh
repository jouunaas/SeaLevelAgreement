#!/bin/bash
# Sea Level Agreement: every build, test and capture command. Run from anywhere (Git Bash).
#   Tools/sla.sh setup                 batch Unity: URP asset, renderer, materials, scene (ProjectSetup.Run)
#   Tools/sla.sh build                 setup + Windows player -> Build/SeaLevelAgreement/SeaLevelAgreement.exe
#   Tools/sla.sh play [args]           start the built player (visible, with sound: for people, not agents)
#   Tools/sla.sh probe-ocean [dir]     hidden, muted: the ocean probe sweep (frames + report)
#   Tools/sla.sh capture [dir] [args]  hidden, muted: the scripted slice tour (arrival, first dry intake, salvage, ...)
#   Tools/sla.sh probe-net [dir]       hidden, muted: host + guest + wrong-version client over Telepathy (M0 probe)
#   Tools/sla.sh coop [dir]            hidden, muted: host + guest + late joiner over Telepathy on 127.0.0.1
#   Tools/sla.sh coopfour [dir]        hidden, muted: host + 3 guests
#   Tools/sla.sh drop [dir]            hidden, muted: a guest disconnects while holding the intake
#   Tools/sla.sh bench [dir] [args]    frame times of the busy moment (offscreen unless --visible; see TECHNICAL_DESIGN)
#   Tools/sla.sh pacing                the economy/water pacing model (no Unity)
#   Tools/sla.sh test sim [crew]       hidden: the C# HarbourSim replays pacing.py's crew and must match it (Captures/test-sim)
#   Tools/sla.sh first [dir]           hidden, muted: host bot + guest over Telepathy play to the first intake failure
#   Tools/sla.sh first-solo [dir]      hidden, muted: the same, solo
#   Tools/sla.sh save [dir]            hidden, muted: play, save, quit, continue: the harbour comes back identical
#   Tools/sla.sh founder [dir]         hidden, muted: the founder over the network (host + guest + late joiner, fixture ids and voice)
#   Tools/sla.sh slice [dir]           hidden, muted: a solo bot plays the whole slice to the result card (no dev verbs)
#   Tools/sla.sh datacenter [dir]      hidden, muted: earn, order, place, link and serve a public request (no dev verbs)
#   Tools/sla.sh startup [dir]         hidden, muted: order a starter kit, earn from the laptop, test ladder and swim
#   Tools/sla.sh startup-coop [dir]    hidden, muted: a friend joins the open-ocean tutorial during the first request
#   Tools/sla.sh forge <script|all>    headless Blender: Tools/PropForge/forge_<script>.py (FBX + .blend + preview sheet)
#   Tools/sla.sh roundtrip <Name>      reopen ArtSource/Blender/<Name>.blend, nudge, re-export (then check-props)
#   Tools/sla.sh check-props           batch Unity: import forged props, compare sockets/materials/colliders (Logs/props-check.txt)
# --visible (anywhere after the command; or SLA_VISIBLE=1): the player runs (capture, probe-ocean, every coop.py test,
#   bench) open in real windows the owner can watch, still muted, never activated, tiled by role, saved window
#   size/position restored afterwards (Tools/run_visible.py). Owner's standing go-ahead for this, 2026-12-03.
# Rules (Docs/TECHNICAL_DESIGN.md "Verification"): one Unity at a time on this project; agent runs are muted and
# hidden unless --visible; look at the frames, not only the report. Capture folders are replaced, so copy keepers first.
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"; cd "$ROOT"
UNITY="${UNITY:-/c/Program Files/Unity/Hub/Editor/6000.5.3f1/Editor/Unity.exe}"
EXE="$ROOT/Build/SeaLevelAgreement/SeaLevelAgreement.exe"
HID="py -3.11 Tools/run_hidden.py"
BLENDER="${BLENDER:-/e/SteamLibrary/steamapps/common/Blender/blender.exe}"
W() { cygpath -w "$1"; }

project_free() {
  # the Editor (or a batch Unity) holds Temp/UnityLockfile open while the project is open; a stale file can be removed
  if [ -f Temp/UnityLockfile ] && ! rm -f Temp/UnityLockfile 2>/dev/null; then echo "Unity has this project open: close it first."; return 1; fi
  if [ -f Temp/UnityLockfile ]; then echo "Unity has this project open: close it first."; return 1; fi
  return 0
}

batch() { # method logname
  project_free || exit 1
  mkdir -p Logs
  local log="$ROOT/Logs/$2.log"
  "$UNITY" -batchmode -quit -projectPath "$(W "$ROOT")" -logFile "$(W "$log")" -executeMethod "$1"
  local rc=$?
  grep -E "error CS[0-9]+|Shader error|\[SLA\] (setup|build)|Exception" "$log" | grep -v "^UnityEngine" | head -30
  if [ $rc -ne 0 ]; then echo "FAILED ($rc): see Logs/$2.log"; exit $rc; fi
}

fresh() { local d="${1}"; rm -rf "$d"; mkdir -p "$d"; }

cmd="${1:-help}"; shift || true
args=(); for a in "$@"; do if [ "$a" = --visible ]; then export SLA_VISIBLE=1; else args+=("$a"); fi; done
set -- "${args[@]+"${args[@]}"}"
if [ "${SLA_VISIBLE:-}" = 1 ]; then   # a muted window, tiled, not activated; frames are rendered offscreen either way
  RUNP() { py -3.11 Tools/run_visible.py --slot 0 --keep-window-prefs -- "$@" -slaMute -screen-fullscreen 0 -screen-width 960 -screen-height 540; }
else
  RUNP() { py -3.11 Tools/run_visible.py --hidden --keep-window-prefs -- "$1" -batchmode -screen-width 1920 -screen-height 1080 "${@:2}"; }   # the old hidden command, window prefs kept
fi
case "$cmd" in
  setup) batch SLA.EditorTools.ProjectSetup.Run setup ;;
  build) batch SLA.EditorTools.ProjectSetup.Build build
    # Unity writes its Burst debug folder inside the player folder ("DoNotShip"): keep it beside the build, not in what gets copied
    dns="Build/SeaLevelAgreement/Sea Level Agreement_BurstDebugInformation_DoNotShip"
    if [ -d "$dns" ]; then rm -rf "Build/BurstDebugInformation_DoNotShip"; mv "$dns" "Build/BurstDebugInformation_DoNotShip"; fi
    cat Build/SeaLevelAgreement/build-manifest.txt 2>/dev/null ;;
  play) "$EXE" "$@" & ;;
  probe-ocean)
    d="${1:-Captures/probe-ocean}"; fresh "$d"
    RUNP "$EXE" -slaProbe=ocean -slaCapture="$(W "$ROOT/$d")" -logFile "$(W "$ROOT/$d/player.log")"
    cat "$d/report.txt" ;;
  capture)
    d="${1:-Captures/latest}"; shift || true; fresh "$d"
    RUNP "$EXE" -slaCapture="$(W "$ROOT/$d")" -slaTour -slaSolo -slaSpeed=8 -slaTimeout=900 -logFile "$(W "$ROOT/$d/player.log")" "$@"
    cat "$d/report.txt"; grep -a "Exception" "$d/player.log" | head -5 ;;
  probe-net|coop|coopfour|drop|first|first-solo|slice|save|founder|datacenter|startup|startup-coop)
    d="${1:-Captures/$cmd}"; fresh "$d"
    py -3.11 Tools/coop.py "$cmd" "$EXE" "$ROOT/$d" ;;
  bench)
    d="${1:-Captures/bench}"; shift || true; fresh "$d"
    py -3.11 Tools/coop.py bench "$EXE" "$ROOT/$d" "$@" ;;
  pacing) py -3.11 Tools/pacing.py "$@" ;;
  test)
    case "${1:-}" in
      sim)
        d="Captures/test-sim-${2:-solo}"; fresh "$d"
        py -3.11 Tools/pacing.py --crew "${2:-solo}" --trace "$d/trace.json" > "$d/pacing.txt" || exit 1
        $HID "$EXE" -batchmode -nographics -slaTest=sim -slaTrace="$(W "$ROOT/$d/trace.json")" -slaCapture="$(W "$ROOT/$d")" -logFile "$(W "$ROOT/$d/player.log")"
        cat "$d/report.txt"; grep -q "RESULT PASS" "$d/report.txt" ;;
      *) echo "test sim [solo|duo]"; exit 2 ;;
    esac ;;
  forge)
    if [ "${1:-all}" = all ]; then set -- $(ls Tools/PropForge/forge_*.py | grep -v roundtrip | sed 's#.*/forge_##; s#\.py##'); fi
    for f in "$@"; do "$BLENDER" --factory-startup -b -P "Tools/PropForge/forge_$f.py" 2>&1 | grep -E "^==|^  |TOTAL|Error|Traceback|exported|sheet" ; done ;;
  roundtrip) "$BLENDER" --factory-startup -b -P Tools/PropForge/forge_roundtrip.py -- "$@" 2>&1 | grep -E "^==|^  |TOTAL|Error|Traceback|exported|ROUNDTRIP" ;;
  check-props) batch SLA.EditorTools.PropPipeline.Check props; cat Logs/props-check.txt ;;
  *) sed -n '2,22p' "$0" ;;
esac
