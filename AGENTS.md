# Sea Level Agreement: agent instructions

A co-op harbour-draining game (Unity 6000.5.3f1, URP 17.5, Mirror/Telepathy). Read these before changing anything:

- `Docs/GAME_DESIGN.md`, `Docs/TECHNICAL_DESIGN.md`, `Docs/ART_UI_TOOLING.md`, `Docs/BUILD_PLAN.md` (living documents:
  update them when the build changes what they say), and `Docs/HANDOFF.md` (state, tests, defects).
- The parent `..\AGENTS.md`, `..\TOOL_GUIDE.md` and `..\TOOL_CATALOG.md`.

## Rules

- All work for this game stays in this folder. The sibling projects are donors: read them, never edit or launch them.
  New reuse goes in the reuse ledger (`Docs/BUILD_PLAN.md`).
- Everything is built in code from the bootstrap scene (`ProjectSetup`, `HarbourBuilder`, `Views`, `Hud`). Positions
  live in `Assets/SLA/Resources/SLA/layout.json`, numbers in `tuning.json` (mirrored by `Tools/pacing.py`).
- One Unity at a time on this project. No batch Unity (`build`, `setup`, `check-props`) while the Editor has it open.
  Never rebuild while a player from `Build/` is running.
- Agent-launched players are hidden and muted (`Tools/run_hidden.py`, `Args.Automated` mutes). Never focus, activate
  or send keys to the owner's windows. Kill only processes you started (check the command line first).
- A visible run (`Tools/sla.sh bench --visible`, `play`) needs the owner's go-ahead. Hidden or batchmode frame times are
  never the acceptance figure.
- 3D art comes from `Tools/PropForge/forge_*.py` in headless Blender, checked with `Tools/sla.sh check-props`. No AI-made
  textures, models or audio; reference images are direction only. Audio is synthesised (`Audio/Synth.cs`).
- Tests must pass without dev verbs where they are about play (`slice`, `first*`). Dev verbs are allowed only where a
  test is about the network, the save file or frame time, and are named in the log.
- Look at the frames, not only the reports. Capture folders are replaced on every run: copy keepers to `Docs/evidence/`.
- No commits unless the owner asks. No Steam or other credentials, ever.

## Commands (Git Bash, from this folder)

```
bash Tools/sla.sh build          # Windows player -> Build/SeaLevelAgreement/SeaLevelAgreement.exe (~1.5 min; Burst DoNotShip moved to Build/)
bash Tools/sla.sh slice          # solo bot plays the whole slice (hidden, ~3 min)
bash Tools/sla.sh capture        # the same at 1080p into Captures/latest
bash Tools/sla.sh first-solo | first | coop | coopfour | drop | save
bash Tools/sla.sh check-props    # every forged model against its contract
bash Tools/sla.sh bench          # hidden frame-time bench (not acceptance); --visible with the owner's OK
```

Gotchas found while building it: bash heredocs with apostrophes in the body break (`unexpected EOF`): write edit
scripts to a file and run them with `py -3.11`. `python` is not on PATH; use `py -3.11`. Vertex colours must be
converted with `Color.linear` (Linear project). A bot's one-frame key press must survive one `Update`.
`PlayerPrefs` are shared between every player process on the machine: tests must not read or write them.
