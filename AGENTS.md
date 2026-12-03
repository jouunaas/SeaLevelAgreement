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
- `--visible` on any player run (`capture`, `probe-ocean`, every `coop.py` test) opens muted windows the owner can watch.
  They are shown without activation, tiled one per role, and the game's saved window size and position are put back
  afterwards (`Tools/run_visible.py`). Frames are rendered offscreen at 1920x1080 either way. On 2026-12-03 the owner
  asked to watch the runs: use `--visible` while they ask for it, and stay hidden otherwise.
- 3D art comes from `Tools/PropForge/forge_*.py` in headless Blender, checked with `Tools/sla.sh check-props`. No AI-made
  textures, models or audio; reference images are direction only. Audio is synthesised (`Audio/Synth.cs`).
  **Exception (owner, 2026-12-03):** the founder character is the owner's own Tripo export, `Founder_Character.fbx`,
  used as supplied: `Tools/CharacterForge/forge_founder.py` rigs it and never writes the source. The rule still holds
  for everything else (the hats are forged like props). See `Docs/FOUNDER.md`.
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
bash Tools/sla.sh check-props    # every forged model against its contract (and the founder's rig against its manifest)
bash Tools/sla.sh founder        # the founder: host + guest + late joiner, a rejoin, a solo run with a scene change (~5 min)
bash Tools/sla.sh forge hat_cap  # one forged model (headless Blender); the founder's rig: see Docs/FOUNDER.md
bash Tools/sla.sh bench          # hidden frame-time bench (not acceptance); --visible with the owner's OK
bash Tools/cscheck.sh            # compile the runtime C# with Unity's Roslyn, no Unity (safe with the Editor open)
cd CharacterWork/Creator && bash creator.sh body founder_body <import|points|rig|face|game [install]>   # the Creator's body steps
```

The Character Creator (port of MokkiWeekend's, plan and state in `Docs/CREATOR_PORT.md`) is the owner's tool:
`Character Creator.cmd` -> `Tools/creator.ps1` -> the player with `-slaCreator body/founder_body`, run from its own copy
`Build/CharacterCreator`. Its scripted check for agents: `powershell -NoProfile -ExecutionPolicy Bypass -File
Tools/creator.ps1 -Check <absolute dir> [-Post] -Width 1600 -Height 900` (a muted window that never takes focus, through
`Tools/run_visible.py`; it photographs the screen; `<dir>/creator_check.txt` ends in RESULT). Without `-Post` it never
saves. `-Post` runs the owner's loop for real (a dab saved, rig, the dab removed, Post to game: rig, install, build; a few
minutes, the Unity Editor closed) and is skipped if the profile has the owner's saved weights. `creator.sh body <n> game
install` replaces the game's `Founder.fbx` and manifests (the ones before go to the profile's `build/game/previous_*`):
build, then `check-props` and `founder`. Re-running the forge (`forge_founder.py`) rewrites `Founder.fbx` and drops the
graft: run `creator.sh body founder_body game install` again after it. `creator.sh body founder_body face [install]` (the
Face tab's Build face, and Post when the profile has a `face` block) runs the forge with the profile's face markers into
`build/game/Founder_forge.blend`, then the graft on it; with no markers that face is bit-identical to the forge's. The
expressions are `CharacterWork/Profiles/bodies/founder_body/faces.json` -> `Resources/SLA/Characters/Founder.faces.json`
(copied on install; `FounderActor` falls back to its coded moods without it), and `poses.json` -> `Founder.poses.json` likewise.
The looks (slice 5) are `materials.json` (overrides of the forge's `MAT`/`GRIME`), `paint/paint.png` (on the forge's
second UV set "Paint"; `SLA/Stylized` `_PaintMap`/`_Paint`, 0 by default) and `shape.json` (offsets keyed by the
unshaped castmesh's rest places, Blender axes): the graft applies the shape and installs `Founder.materials.json` and
`Founder.paint.png` next to `Founder.fbx`; `CharacterImport` reads both. The paid Voxel Heat Diffuse `vhd.exe` is called
where the owner installed it and is never copied.

The founder's look (2026-12-03): the `FND_*` materials are on `SLA/Character` (`Assets/SLA/Shaders/Character.shader`:
wrap light, warm scatter at the terminator, saturated shade, rim, a contact shadow under the head), not on
`SLA/Stylized`. The per-material values live in one place, `Game/FounderLook.cs`, used by `CharacterImport` and by the
Creator's materials: change the look there, then build (the import rewrites `FND_*.mat`). `FounderActor.FitHead` fits
the head sphere for the contact shadow from the mesh (so `Founder.fbx` imports readable) and `PushLook` sends it as
`_HeadOcc` each tick. The founder's vertex AO is its own bake in `forge_founder.py` (`ao` + `smooth_ao`), not the prop
bake: the prop bake's short grazing rays read the Tripo mesh's lumps as dirt. The renderer's SSAO takes its normals
from the DepthNormals pass (`Renderer.asset`, `Source: 1`): with depth-reconstructed normals every smooth mesh gets
per-triangle facets. A shader that draws opaque geometry here needs a DepthNormals pass.

Brows, mouth and springs (2026-12-03):

- **Brows:** the forge builds the brows on a shell just outside each upper lid, because hats cover the forehead.
  The manifest's `brows` block gives their lower edge's angles. `FounderActor.BrowGuard` keeps them 4 degrees
  above the lids.
- **Clearance:** after a brow or face change, re-forge the hats (`sla.sh forge hat_beanie hat_cap`) and read their
  `CLEAR brows` line.
- **New joints:** `Mic` (the boom's hinge) and `Belly` (soft, the polo's front) are optional in `FounderActor`
  (stand-ins when absent). The graft keeps Belly's whole share.
- **Asset order:** forge (writes `Founder.blend`, which the hats read), then the hats, then
  `creator.sh body founder_body face install`.
- **Hand-ticked shots:** a camera render after `FounderActor.Tick` in the same frame shows the last frame's
  skinning (bones and blend shapes). `yield return null` before each shot.
- **The founder's vertex colour** (premium pass): r = AO; g, b, a = 1 - the lash line, the cheeks, the lips'
  inside. Store a mask inverted, so white (or no colour) means none; `FounderActor.HasFaceMasks` turns the skin's
  mask terms off for a body without them. Write new masks after `ao()` (it and `mouth_depth` rewrite rgb). Bound a
  mask in all three axes: one bounded in x and z only reached the back of the head. The strengths are in
  `FounderLook`.
- **Eye shader data:** `FounderActor.PushEyes` puts the eyes and lid edges on the renderer's own property block.
  The eye slots read it, because only the skin, polo, brow and card slots have blocks of their own. The mouth
  (`_MouthC`, `PushMouth`) and the mask gate (`_Lash`/`_Blush`/`_InnerLip` 0) go on the skin slot's own block.

Gotchas found while building it: bash heredocs with apostrophes in the body break (`unexpected EOF`): write edit
scripts to a file and run them with `py -3.11`. `python` is not on PATH; use `py -3.11`. Vertex colours must be
converted with `Color.linear` (Linear project). A bot's one-frame key press must survive one `Update`.
`PlayerPrefs` are shared between every player process on the machine: tests must not read or write them (the
founder's outfit goes to `-slaProfile=<file>` in tests). Without `-slaSave`, a test that leaves a harbour writes the
owner's save: every new role passes `-slaSave=<capture dir>/<role>-harbour.json`. Steam never starts in an automated
run (it would show the owner as in game): Steam checks stay with a person. A bot that sets `P.In` must set
`P.Scripted = true` first, or the device read overwrites it every frame. Unity skins with four bones a vertex and
drops the rest silently: the founder forge limits and renormalises before export. Workbench review renders have no
shadows: a folded surface that reads smooth there can throw jagged shadows in game (look at an EEVEE render with a
sun, or at the game frame), and so does a T-pose: review in the game's arms-down pose too (bone heat had dragged the
collar down with the arms). Batch captures replay the IMGUI HUD once per shot (`HudRecorder`): anything eased inside
`OnGUI` never moves there, so ease HUD state in `Update` (the first-person badge card stayed down in captures until
it did). The reverse trap: in a real window `OnGUI` runs inside URP's frame, so an offscreen render started from it
(`Capture.RenderOffscreen`, `BadgePrinter.Print`, `DogStudio`) throws "UniversalCameraData has already been created".
Hidden batch runs never draw a frame, so they pass. Render from `Update`/`LateUpdate`; `RenderOffscreen` now refuses
inside a frame and logs "inside a frame" once with the caller's stack. Grep visible logs for it. Found by the first
`--visible` capture (2026-12-03): the terminal's SAMPLES portraits and the first-person badge card failed in windowed
play.
