# Character Creator port (MokkiWeekend -> Sea Level Agreement)

The owner's request (2026-12-03): bring MokkiWeekend's whole Character Creator over, launched from a `.cmd` like the
sauna one, tailored to this game. They want to tweak the skeleton, weights, textures, animations, facial features and
topology. They want to take `Founder_Character.fbx` through rig -> auto weights -> face markers -> auto face (weights +
expressions) -> materials -> animations, with every animation the game needs already built in to preview and tweak.
"Post to game" should rebuild the game for in-game testing. It needs both a first-person and an orbit ("Blender view")
preview, and the paid Voxel Heat Diffuse weights that the donor's Creator calls. An agent does the bulk; the owner
finishes by hand.

Donor (read only; never edit or launch): `..\MokkiWeekend`. `MW` below is that folder.

## Status

The owner's priority (2026-12-03, after seeing the forge-built founders in visible runs): "the characters look pretty
malformed ... I will need to make them from the original fbx with the character creator so the character bodies bend
correctly ... mostly the weight paints if the bones are good like in the sauna game". So the bones and weights come
first, then the Weights tab to paint them, then the face, the animations and the other tabs.

| Slice | Delivers | State |
|---|---|---|
| 0 | Map of the donor (this file) and the four checks below | done 2026-12-03 |
| 1 Body, headless | `CharacterWork/` here: `creator.sh` + the donor's body steps. `Founder_Character.fbx` -> import (skin AND clothes welded into one Skin with role labels; gear kept rigid) -> points (guessed, then placed by hand) -> rig (the sauna game's skeleton + the SLA joints) -> weights (Voxel Heat Diffuse via the installed `vhd.exe`, bone heat as the logged fallback) -> export under the names `FounderActor` poses. Acceptance: an old-versus-new sheet in the game's poses (arms-down idle, carry, climb reach, badge present), with a shadowed render; the donor's `bendcheck` and `rigcheck` ported. | done 2026-12-03 (below): voxel weights, sleeve rule, the graft into the game's founder |
| 2 Weights in the Creator | `Character Creator.cmd` -> `Tools/creator.ps1`, mirroring `Build/SeaLevelAgreement` -> `Build/CharacterCreator`. A `-slaCreator` mode with the orbit studio ("Blender view"), the body steps' screens, the Weights tab (brush, smooth, lock, mirror, the heat view) and "Post to game" (install + build + reopen). | built and checked 2026-12-03 (below): `-slaCreatorCheck` PASS, frames looked at |
| 3 Face | Face markers and tuning into the game's own face builder (the forge), the expressions as data (`faces.json` -> `Founder.faces.json`, read by `FounderActor`), and the Face tab (expressions live on the founder; markers; Build face). The donor's head steps were tried first and do not fit this head (below). | built 2026-12-03 (below, "Slice 3: what was built") |
| 4 Animations | The game's motions tunable as data (`poses.json` -> `Founder.poses.json`), two new motions the game already flags (winch, crane), hold poses with faces, and the Animate tab (live, Blender and first-person views). | built 2026-12-03 (below, "Slice 4") |
| 5 The rest | Materials, Paint (an optional paint layer in Stylized on a second UV set), Shape, checks for each tab, the HANDOFF rows, parent TOOL_GUIDE / TOOL_CATALOG + `update_inventory.py`. | built 2026-12-03 (below, "Slice 5") |

The plan was to keep the forge-built founder as the game's default until the Creator-built one passed `sla.sh founder`
and the owner had seen it. It passed (70/0, with the whole suite) and is installed in the working tree, **uncommitted**:
the owner has not seen it yet, and `main` is shared with another contributor. To go back to the forge's founder, copy
the three files from `CharacterWork/Profiles/bodies/founder_body/build/game/previous_20261203-155720/` (they match HEAD)
or `git checkout --` them, then rebuild. Re-running the forge (`forge_founder.py`) also rewrites `Founder.fbx` and drops
the graft: run `creator.sh body founder_body game install` again after it.

## The four checks (2026-12-03)

- **Voxel weights run headless.** `vhd.exe` is installed (with `shd.exe`) under the owner's Blender 5.1 extensions.
  It is a command-line program (mesh.txt + bone.txt in, weight.txt out), the way the donor's `voxelweights.py` calls it.
- **The clothes are the body.** Rays from the centre line at 30-58 % of the height hit only the polo (part 38) or the
  shorts (part 28): there is no torso skin under them. So the polo, shorts and clogs weld into the one Skin with role
  labels (skin / polo / shorts / clog), and voxel weights and the Weights tab act on them directly. The donor's import
  deletes every non-skin part (`body_import.py` 53-68): that changes here. The roles become material slots at export,
  so the per-player skin and polo tint still apply. The headset (3, 14, 17, 18) stays rigid on Head, and the badge
  (22 reel, 31 clip, 32 cord, 23 card) on BadgeReel/Badge. Part 28 also carries a stray eye-cap component (z > 0.7)
  that belongs to the right eye.
- **`FounderActor` poses in model space** (`rotation = root * delta * rest`), so bone roll does not matter: a Creator rig
  with the same bone names (Root, Hips, Spine, Chest, Neck, Head, UpperArm/ForeArm/Hand/Grip.L/R, Thigh/Calf/Foot.L/R,
  Headband, Hat, BadgeReel, Badge) works under today's actor. The donor's extra bones (shoulders, twists, fingers, toes)
  follow their parents. The face joints the actor needs today (Eye, LidUp, LidLo, Jaw, Tongue, Mouth, EyeLine + 11
  blend shapes) come from the forge until slice 3.
- **Scale.** The FBX is 0.987 units tall; the forge scales it by 1.90402 (eye height 1.62 m). The Creator takes its
  height from that manifest, not the donor's 1.75 m default, so hats, the card and the eye line keep fitting.

## Slice 1 progress (2026-12-03)

Copied from the donor (unchanged unless named): `CharacterWork/Creator/creator.sh` (Blender from `$BLENDER` or the Steam
install, system `py -3.11`), `py/{common, profiles, meshops, castmesh, texraster, body_import, body_points, body_rig,
bodyweights, voxelweights, rigmeasure}.py`, `CharacterWork/Cast/src/weights_layer.py`. Profile
`CharacterWork/Profiles/bodies/founder_body/profile.json` (source: a copy of `Founder_Character.fbx`).

    cd CharacterWork/Creator
    bash creator.sh body founder_body import     # skin + clothes welded (roles), gear rigid, scale 1.90402: 1.85 m
    bash creator.sh body founder_body points     # 33 landmarks guessed (eyes at 1.614 m; the forge measured 1.62)
    bash creator.sh body founder_body rig        # the sauna skeleton + Headband/Hat/BadgeReel/Badge, voxel weights

Changes to the donor's scripts (each marked `(SLA 2026-12-03)` in the code):
- `texraster.LABELS` + polo, shorts, clog (role labels on the welded skin).
- `body_import`: `whole_parts.split` (drop a part's pieces above a height: the stray eye cap in the shorts),
  `whole_parts.rigid` {part: joint} (pieces kept apart, each on one joint), `scale` (a fixed scale instead of a height).
- `body_rig`: `extra_bones` (the game's joints, non-deforming while the skin is weighted; a joint carrying a rigid
  piece deforms), rigid pieces attached, `designed: false` (keep the engine's weights).

Results (`Docs/evidence/creator/`, Workbench clay in the forge's review poses, `founder_review.py ... pose Rig Skin`):
- `0_forge_baseline_pose_sheet.png`: today's game founder. The shorts pinch in the crouch, the knees fold in, the
  arms crease at the sleeves.
- `1_creator_voxel_designed_pose_sheet.png`: voxel weights (vhd.exe, 4025 vertices, 28 joints, 8 s) followed by the
  donor's designed limb pass. Thigh got 0 vertices, so the legs did not bend at all. The pass's capsules were tuned on
  the sauna animals and misread short limbs inside clothes.
- `2_creator_voxel_raw_pose_sheet.png`: the voxel weights as they came (`designed: false`). Legs and shorts bend
  cleanly in the walk and crouch. Still wrong: the sleeves sit mostly on Shoulder, which the game does not turn, so they
  lag the upper arm when it swings forward (carry). Next: a sleeve rule (or the owner's brush), then an export under
  `FounderActor`'s names with the forge's face joints and shapes grafted on, then the game.

Parts (`tripo_part_N`): 2 head (with neck; mouth modelled open), 9 / 29 mouth inside, 25 tongue, 30 tooth, 5 / 7 / 16 / 19
eye shells, 11 / 12 arms (T-pose), 6 / 13 legs, 38 polo, 28 shorts, 36 / 42 clogs, 3 headband, 14 ear cups, 17 / 18 mic,
22 reel, 23 card, 31 clip, 32 cord.

## Slice 1 finish and slice 2 (2026-12-03)

- **Sleeves.** Profile `sleeves {from: 0.85, to: 1.05}` (`body_rig.py`): outward of the shoulder point the Shoulder joint's
  share moves to UpperArm (about 52 weight-units a side, 212-228 vertices), because the game turns the upper arm, not the
  shoulder. `Docs/evidence/creator/4_creator_voxel_sleeves_pose_sheet.png`: the sleeve now follows the arm in carry_hose.
- **Into the game: `creator.sh body <name> game [install]`** (`py/sla_graft.py`). Until the face slice the game's
  `FounderActor` drives the forge's rig (face joints, 11 mouth shapes, gear). The graft opens `ArtSource/Blender/
  Founder.blend` and gives every founder vertex the forge had on a body joint the Creator skin's weights at the same place
  (nearest point on the welded skin, interpolated across its triangle). It maps Creator-only joints to the game's
  (Shoulder -> Chest, ShoulderHalf -> UpperArm, ElbowHalf/twists -> ForeArm, fingers -> Hand, Root -> Hips) and moves the
  body joints to the Creator rig's places. It writes `ArtSource/Blender/Founder_Creator.blend` and exports through
  `Tools/CharacterForge/export_founder.py`: a dry run into `build/game/` by default, or with `install` into Assets. Install
  first copies the game's FBX and both manifests into `build/game/previous_<stamp>/`. On the founder 3800 of 15396
  vertices took the Creator's weights (35 more than 2 cm from its skin, the farthest 35.5 mm). Hips and thighs moved
  about 14 cm, to where the voxel weights expect them. `Docs/evidence/creator/3_graft_into_game_founder_pose_sheet.png`:
  the knees now bend inside the shorts in the crouch and walk.
- **The Creator (slice 2)** is a mode of the game's player: `Boot` sees `-slaCreator <kind>/<name>` before any game,
  network or Steam code. `Assets/SLA/Scripts/Runtime/Creator/`:
  - `CastModelFile.cs`: the donor's `.castmesh` reader, with SLA Stylized clay.
  - `CreatorMode.cs`: the studio, the Blender and first-person views, the game's poses through
    `FounderActor.Attach(model, seed, standIns)`, the step runner (`creator.sh` in Git bash, one at a time, logged), the
    Body tab and Post to game.
  - `CreatorWeights.cs`: the donor's Weights tab, with its maths and file unchanged.
  - `CreatorPoints.cs`: the donor's body Points screen, saved through `py/sla_points.py`.
  - `CreatorCheck.cs`: `-slaCreatorCheck <dir>`, a scripted look with no saves.
  - The heat-map shader is `Assets/SLA/Shaders/CreatorWeights.shader` (ProjectSetup gives every SLA shader a Resources
    material).
  - Launch: `Character Creator.cmd` -> `Tools/creator.ps1` (mirror into `Build/CharacterCreator`, the game's window
    values put back on exit).
- **`FounderActor` changes** (game-safe):
  - `Attach` stands in empty joints for a model's missing face and gear joints, only when asked.
  - A joint's parent is now its nearest driven ancestor. That is identical on the forge rig; on a Creator rig the
    Shoulder sits between Chest and UpperArm.
  - `PhaseHold` freezes the step cycle for painting in a held walk.
- **The joints the Weights tab offers** are the rig's deforming ones (`body_library.json` `deform`, written by the rig
  step). Painting a non-deforming joint would be lost in Blender.
- **Compile check without Unity:** `bash Tools/cscheck.sh`. It runs Unity's Roslyn over the last `Assembly-CSharp.rsp`
  plus every runtime `.cs`, and is safe while the Editor is open.
- Not ported yet: the donor's gizmo, wire overlay, Shape/Paint/Materials/Animation/Face tabs, and the head and character
  steps (slices 3-5).
- **Checked (2026-12-03, `-slaCreatorCheck`, a muted visible window, 1600x900): RESULT PASS.** 9 parts, 7037 vertices,
  39 deforming joints; the game's poses drive the body (stand-ins only for the face joints: eyes, lids, tongue, mouth,
  eye line); a click on the upper arm lands on the rest mesh 0.0 mm off; a mirrored Add dab changed 32 points and undo gave
  every weight back exactly; 33 points read. Frames: `Docs/evidence/creator/5_creator_weights_tab_ThighL.png`,
  `6_creator_points_and_bones.png`, `7_creator_carry_pose_side.png`, `8_creator_first_person_badge.png`, and
  `creator_check.txt`.
- **The owner's loop, run for real (`Tools/creator.ps1 -Check <dir> -Post`, through the launcher and the
  `Build/CharacterCreator` mirror): RESULT PASS, 19 checks (16:51 run).** Points: Save ran `sla_points.py` through the
  runner and elbow.L came back from `profile.json` at its place, marked placed by hand (`profile.json` then put back byte
  for byte). Weights: a mirrored Add dab saved to `tune/weights.json` (32 points);
  Rig from inside the Creator with vhd.exe (no fallback); the library's `weightsLayer` is the file's sha1 and the painted
  UpperArm.L weights came back from Blender inside the mesh exactly (mean 0.463 painted, 0.463 in the mesh, the worst
  point 0.000 off); the check's file removed; Post to game ran rig, the graft install and the player build in 49 s. The
  re-installed founder's manifests (joint places) are identical to the 15:57 install; the FBX bytes are not (export
  timestamps at least), so `check-props` (249/0) and `founder` (70/0, visible, 0 exceptions) were run again on the build
  Post made. Frame
  `9_creator_rig_with_saved_weights_UpperArmL.png`; the step log is in `creator_check.txt`.
- **What that run found, fixed:**
  - **Every step started from the Creator quietly fell back to bone heat**, and Post's install failed. The runner gave
    Git bash no stdin, so a Python under it could not start a program (`subprocess.run` -> `OSError: [WinError 6] the
    handle is invalid`): vhd.exe never ran (the rig logged a WARNING and used Blender's bone heat) and the graft's export
    never started. The runner now gives every step a stdin pipe and closes it; `voxelweights.py` and `sla_graft.py` pass
    `stdin=DEVNULL`. A step's WARNING lines now stay in the Creator's footer (orange) until the next run, and the check
    fails on any.
  - `-Mute` made the Creator "automated", and the game's watchdog would have closed it after 7 minutes. Only the scripted
    check has a deadline now.
  - With the step log showing, the footer ran past the bottom of the panel: the panel's scroll view is shorter (620) and
    the footer shows 6 log lines.
- **Two faults the frames showed, fixed:**
  - The bones, the point dots and the brush ring were drawn at about half size, pulled toward the middle of the screen
    (the leg bones stopped at the shorts). The URP overlay camera keeps its own projection, and it had the default 60
    degrees against the views' 30 (Blender view) and 74 (first person). `OverlayUpdate` now copies the main camera's field
    of view and clip planes every frame.
  - The panel scrolled sideways and clipped joint names: fixed widths (372, 370, 360) were wider than the scroll view
    inside the 410 panel. The grids and toolbars now fill the width they get, and both scroll views scroll up and down
    only. The chosen button of every grid is the view bar's orange.

## Slice 3 plan: the face (started 2026-12-03)

The owner (2026-12-03): keep going in the order face, animations, the rest. The owner's goal for the face: place the
markers, run the auto face, get a weighted, expressive face, then tweak it in the Creator.

- **Stage A, headless (first; no Unity, the game's founder untouched).** Copy the donor's head steps (`head_import`,
  `head_parts`, `head_eyes`, `head_points`, `head_rig`, `head_neutral`, `head_faces`, with `partsguess` and `whole_skin`)
  into `CharacterWork/Creator/py`, changed as little as possible. Profile `heads/founder_face` from the same
  `Founder_Character.fbx` (the donor's "whole face" route, as its unified bear and beaver): `face_source` taken from the
  body profile's neck and head points, not by hand. Run import -> faces, then ONE shadowed sheet (EEVEE with a sun)
  beside today's forge face: neutral, blink, the four moods, speech open / wide / round.
- **One mouth and one pair of eyes.** The forge closes the modelled-open mouth harmonically (`mouthOpenModel`); the donor
  closes it with the Jaw plus a `jawOpenFix` key. The forge builds rigid lids; the donor weights the lid skin to lid
  joints (lid fans). Different rest meshes: shapes from one cannot be laid on the other. The Stage A sheet decides, and the
  choice is written here.
- **Runtime contract, kept narrow.** The 11 shape names the game drives stay (the head step writes them), as do `Speak`,
  the test probes and the four moods on the wire (no new protocol). Only the moods, lids and blink become data: a `faces`
  table in the founder's rig manifest, with today's presets as the fallback when it is absent. `CastActor` is not
  ported.
- **Stage B, the Creator:** head profiles in the Creator: the face Points screen (the donor's 30 face markers), the Face
  tab (pose each face's joints, preview the moods and speech), the Weights tab on the face (its locks revisited: the
  donor locks Jaw / Eye / Lid).
- **Stage C, into the game (last, behind a gate):** the face joints, weights and faces grafted into the game's founder;
  `FounderActor` reads the `faces` table. Installed only after `check-props` and `founder` pass on it in one pass. Hats
  were fitted to the forge's head: re-checked if the neutral face moves the head skin.
- Watch: donor joint names (`Lid.Up.L`) against the game's (`LidUp.L`); Unity's four bones a vertex with about 25 more
  face joints; the donor's eye shader is not in SLA.

## Slice 3: what was built (2026-12-03)

**The donor's head steps were run first and rejected for this head.** `heads/founder_face` (the founder's head cut from
`Founder_Character.fbx` at z 0.70, import through faces with the 36 default faces) made the sheet
`CharacterWork/Profiles/heads/founder_face/build/review/face_sheet.png` (`py/sla_face_sheet.py`): the blink tore the face,
panic stretched the head top, the jaw dropped the chin skin, the eyes came out as plain white balls and the neutral left
the mouth open. Three of these faults are in the structure, so no tuning fixes them:
- *Eyes:* the founder has no lid skin. Its eyes are three shells (top cap, iris band, bottom cap), and the caps are the
  lids. The donor's EYES step cut sockets into the skin, and the RIG step then took those cuts for the eye openings
  (`head_rig.log`: openings of 134° and 167°, a blink of 90-112°). Its lid weights spread over the face (Lid.Lo.L 965
  vertices).
- *Scale:* every donor reach is in eye radii, and this eye is about a fifth of the head's height. Cheeks (1.8 r), brows
  (1.5 r) and lids (1.3 r) each cover most of the face; the brows pull a browless forehead.
- *Mouth:* the forge already welds the cavity at the lip loop, closes the mouth harmonically and makes the 11 shapes the
  game plays. Rebuilding that on a 437-vertex head would only repeat it.
The game's own face (the forge's: fitted eye shells, rigid lid shells turned about each eye's centre, the harmonic
close; `Docs/evidence/founder/frames/founder_expr_*.png`) is the face to keep. **Decision:** the face slice makes the
forge's face tunable and the expressions data. The donor's 30-joint face rig is not used for the founder, and the
`head_*` copies stay in `py/` for a future character with lid skin. The face as one mouth and one pair of eyes: the
forge's.

- **The forge takes face markers and tuning** (`Tools/CharacterForge/forge_founder.py --face <profile.json>`, each value
  optional):
  - each eye's centre, radius and open-lid edges (its eyeball and both lid shells are rebuilt on that sphere);
  - the Jaw's hinge and chin;
  - the jaw's weights over the skin between the lips (`jaw_weights` start, width, neck fade);
  - the closed lips' seam;
  - each of the 11 shapes' strength.
  `--face-auto <json>` writes the forge's own fit (the Face tab's starting values). **With no markers it is the same face
  bit for bit**: `Founder_forge.blend` against `ArtSource/Blender/Founder.blend` showed 0.0 difference in every vertex,
  every one of the 11 shapes, every weight group and every bone. A test with markers (the left eye 3 mm up and 5% bigger,
  its lid edge +5°, the hinge 10 mm back, the seam 0.2, the jaw share starting at 0.3, the left smile 1.5×) moved only the
  head (z 1.28-1.75 m) and the joints named.
- **`creator.sh body <n> face [install]`:** the forge with the profile's `face` block into `build/game/Founder_forge.blend`
  (plus `face_auto.json`), then the graft on that blend. The graft uses `Founder_forge.blend` whenever it exists and
  `ArtSource/Blender/Founder.blend` otherwise. It also writes `build/game/founder.castmesh` (the Face tab's model: all 34
  joints, the 11 shapes, the FND_ materials). With `install` it copies the profile's `faces.json` to
  `Assets/SLA/Resources/SLA/Characters/Founder.faces.json`. The forge and the graft take 9 s.
- **Expressions as data:** `faces.json` (profile) -> `Founder.faces.json` (Resources). It holds the four moods by name
  (deadpan, pleased, suspicious, panic: keys 1-4, no protocol change) and eight more faces (happy, sad, angry, surprised,
  smug, wince, sleepy, focused) for the Creator and later hold poses. Each face has its lids per side, jaw, side-eye, eyes
  up/down and shape weights; the file also sets the blink's lid angles and the jaw's widest angle. `FounderActor` reads it
  (`FounderActor.Faces`) and keeps its coded presets as the fallback (no file, a face missing). `FaceOverride` plays any
  face by name, eased in and out; `BlinkNow()` blinks. The seed file's moods equal the presets, so the game is unchanged
  until the owner edits them.
- **The Face tab (Creator, 4th tab)** shows the face step's founder (`founder.castmesh`) or the game's installed founder.
  - *Expressions:* the faces, sliders for every value, Blink, Talk (a voice-like level into `Speak`), "Eyes on me", new
    face (a copy) and delete (not the moods), Save faces (Ctrl+S).
  - *Face build:* the markers as offsets from the fit (eye R / L: move in mm, size %, the lid edges; Jaw hinge; Chin),
    with overlay dots (each eye's centre, its ring and lid edges, the hinge, the chin), the jaw weights, the seam and the
    shape strengths. Save markers (`py/sla_face.py` -> profile `face`), then Build face (save, the face step as a dry
    run, reload).
  - *Post to game* saves the faces and the markers, then runs `face install` when the profile has a face block or a
    face build, else `game install` as before.
- **Not in this slice:** painting the face's weights with the brush (the Weights tab works on the Creator body, which has
  no face; the jaw's share is tuned by its three values). There are no brow joints and no new shapes: more expression
  range belongs in the forge's `add_shapes`, not in donor joints, because the 4-weight cap already drops weight.

## Slice 4: what was built (2026-12-03)

The founder has no clips: `FounderActor` poses every joint in code each frame (locomotion, hands, look, face, badge).
Porting the donor's clip system (`CastActor`, `anim_defs`, baked clips) would mean a second animation system beside one
the tests already cover. Instead, as with the face, **the motions became data on top of the coded ones**:
- **`poses.json`** (profile) -> `Resources/SLA/Characters/Founder.poses.json` (copied on install; without it, only the
  coded motions):
  - `motions`: the game's ten: idle, walk, run, carry, point, badge, swim and climb (coded), plus **winch** and **crane**,
    which are new. The wire already carried `PFlags.Winching` and `PFlags.Crane`, but nothing played them; `Views` now
    sets `FounderActor.Winch` and `.Crane` from the flags, with no protocol change. Each motion's tuning is a rotation
    per body joint, *added* to the coded pose and weighted by how much of that motion is playing, plus wiggles (a joint
    swung about one axis: degrees, per second, offset). The winch's crank is two wiggles a quarter-turn apart.
  - `holds`: named poses eased in over whatever the founder does, each with a face from `faces.json` and a hip drop:
    wave, shrug, thumbs_up, salute, cross_arms, hands_on_hips, think, celebrate, sit. They are first-pass numbers for the
    owner to tune. `FounderActor.HoldPose` plays one; nothing in play sets it yet (emotes would need a wire field).
- **The Animate tab (Creator, 5th tab)**, on the founder the Face tab shows:
  - the motion or hold, played moving or held at a step;
  - a joint grid (17 body joints), Bend / Turn / Tilt sliders, mirror to the other side, wiggles per joint;
  - for a hold: its face and its hip drop; new hold (a copy), delete;
  - reset joint or pose, Back to saved, Save poses (Ctrl+S);
  - the Blender view or First person (the game's eye height and FOV);
  - Post to game saves it and installs it.
- The Preview tab's poses gained Winch and Crane.
- **Limits:** the tuning adds rotations, so it changes a motion's look but not its timing (stride, speed and cycle stay
  coded). A hold has no root motion beyond the hip drop, and there are no keyframed clips.

**Checked 2026-12-03 (18:24-18:28, one end pass on the final code):**
- `Tools/creator.ps1 -Check <dir> -Post`: RESULT PASS, 35 checks. The new ones:
  - *Face:* panic, a face beyond the moods, blink, talk, a live edit, the faces.json round trip, the markers' block.
  - *Animate:* winch cranks, crane, a live edit, a hold plays, the poses.json round trip.
  - *Post:* went through `face install` and installed both tables.
- On that build: `check-props` 249/0, `founder` 70/0, 0 exceptions.

Frames looked at (`Docs/evidence/creator/creator_1*.png`, `creator_2*.png`): the moods, blink, talk, markers, winch and
crane from the side (hands forward at the crank and the levers), salute, first person. Two faults the earlier pass's
frames showed were fixed before this pass:
- salute and cross_arms were written as if arm rotations were local; they are in the chest's axes, down the chain;
- the face markers stayed on screen in the Animate tab.
Not yet driven by the owner's mouse.

## Slice 5: what was built (2026-12-03)

Three tabs after Animate, on the same founder (the face step's `build/game/founder.castmesh`). Each saves into the
profile; Post to game saves what is unsaved and installs it with the rest.
- **Materials (6th tab).** The founder's 17 `FND_` materials:
  - per material: colour, gloss, metal, grime, live on the model;
  - "Drop this override", Back to saved, Save (Ctrl+S);
  - saved to the profile's `materials.json`, as overrides of the forge's `MAT` / `GRIME` tables;
  - the install writes `Assets/SLA/Art/Characters/Founder.materials.json` (the forge's values + the overrides), and
    `CharacterImport` builds the materials from it.
  - `FND_Skin` and `FND_Polo` are tinted per player by the wardrobe (a property block), so their colour shows only where
    nothing tints them; the tab says so. Their gloss and grime still count.
- **Paint (7th tab).** A colour layer over the materials:
  - The forge makes a second UV set, "Paint" (Smart UV Project, even texel density). The first set stays the box UVs,
    so nothing that uses them changes. Geometry, weights, shapes and bones were compared before and after: bit-identical.
  - `SLA/Stylized` gained `_PaintMap` (on UV2) and `_Paint` (0 by default). Every other prop renders as before.
  - The brush is a ball in 3D: it paints every texel whose place on the body is inside it, so a stroke crosses UV
    seams without a break. Paint, erase, pick, mirror, size, strength, hardness, swatches, undo / redo (12), clear.
  - Saved as the profile's `paint/paint.png` (1024 x 1024, gutters dilated 2 texels). The install copies it to
    `Assets/SLA/Art/Characters/Founder.paint.png`; `CharacterImport` puts it on every founder material. Without a paint
    file the install removes the old one and the layer is off.
- **Shape (8th tab).** Sculpting the rest mesh:
  - grab (in the screen's plane), inflate, deflate, smooth, restore; size, strength, mirror (on by default), undo / redo (20);
  - points that share a place move together, so UV seams don't tear;
  - saved as the profile's `shape.json`: `[rest x, y, z, offset x, y, z]` per moved point, in Blender axes;
  - the graft moves the game's mesh and every face shape (Basis included) by it, matching points by rest place
    (0.1 mm). It logs how many points it found, and the tab says when saved sculpting no longer matches (new topology);
  - bones and weights stay where they are.
- **Paint and Shape work on the founder at rest** (bind pose, blend shapes zeroed), with a mesh collider on the body
  only in those two tabs. Materials shows the founder standing with a neutral face.
- **Tabs:** eight, in two rows.
- **Not in this slice:** texture painting of roughness or normals; adding or removing topology (that stays in Blender,
  on `Founder_Character.fbx`, then the steps again); paint brushes beyond a soft round ball.

**Checked 2026-12-03:**
- *First end pass (18:40-18:44):*
  - 47 PASS, 1 FAIL: only 3834 of 15380 points had a mirror partner within 3 mm. The owner's mesh is not symmetric point
    for point, so Shape's mirror now works by place, as the brushes already did.
  - A review then found Grab with mirror on moving centreline points twice as far as the hand. Each point now takes the
    larger of its two shares, split between the two moves, and a check grabs in the middle (peak 19.5 mm for a 20 mm drag).
- *The looks through the owner's loop, for real (18:51-18:54):*
  - the check's saved edits were put into the profile (red shorts, two yellow dabs, a 20 mm belly), then
    `creator.sh body founder_body face install`, the build, and `sla.sh founder --visible`;
  - the graft found 21 of 21 sculpted points and moved them with every shape;
  - `Founder.materials.json` carried the override, `Founder.paint.png` was installed, and `FND_*.mat` got `_Paint: 1`
    and the texture;
  - founder 70/0. In the game frames (`Docs/evidence/creator/creator_27_*.png`) every founder wears red shorts and the
    dabs sit at the collar with soft edges;
  - the three files were then removed again.
  - Paint edges: unpainted texels are (0,0,0,0) and the shader divides the filtered colour by the filtered alpha, so a
    stroke's edge keeps its colour instead of darkening (erase and save clear colour under zero alpha).
- *Final end pass on the final code (18:54-18:57):*
  - build OK;
  - Creator check RESULT PASS, 48 checks: Materials 3, Paint 5, Shape 5 new; Post through `face install` put the clean
    founder back: no paint, shorts dark grey, `Founder.materials.json` as committed;
  - `check-props` 249/0, `founder` 70/0, 0 exceptions.
  - Afterwards, two small fixes, checked with `cscheck` and a build only: the check's own paint save no longer leaves an
    empty `paint/` folder, and Save makes the folder only when it writes.
- *Frames looked at* (`creator_24..26*.png`): red shorts live, the dabs soft and unbroken, the inflated belly smooth
  from the front and the side.
  - The first frames showed the colour boxes near black (GUI.color on a dark box); they now draw a tinted white texture.
  - A 6 cm test inflate was spiky: the torso is coarse, about 20 points in a 12 cm ball. Sculpt the body with a large,
    soft brush; finer work there needs more topology (Blender).
- **Post takes the face route whenever the profile has looks** (`materials.json`, `paint/paint.png` or `shape.json`).
  Without `build/game/Founder_forge.blend` (a fresh clone: `build/` is ignored), the plain graft starts from
  `ArtSource/Blender/Founder.blend`, which has no Paint UV set.

## After slice 5: brows, mouth, springs (2026-12-03)

- **Face tab:** six brow shapes (inner up, outer up, down, per side) in each face's sliders and in the shape
  strengths. The markers part has four brow build sliders (higher, longer, thicker, tail lower), saved in the
  profile's `face.brows`; Build face uses them.
- **Faces table:** `faces.json` gained brow values for all twelve faces, still one face a line.
- **Graft:** it keeps the forge's `Belly` share whole (it used to scale every non-body joint's share down twice).
  The Neck blend is unchanged.
- **Details:** see HANDOFF, "The founder's look", steps 2 and 3.

## Decisions and limits (said plainly to the owner)

- **Topology.** The Shape tab (like the donor's) moves vertices; the offsets are stored in the profile's `shape.json`. It does not add or remove
  vertices, edges or faces. Real topology work (retopo, loop cuts, decimation) happens in Blender. The pipeline then
  re-imports that mesh as the profile's source and re-runs the steps. Sculpting is matched by exact rest place, so after a topology change the graft and the tab report what no longer matches.
- **Textures.** `SLA/Stylized` had only `_BaseColor` + vertex tint. Slice 5 added an optional paint layer instead of a
  base map: `_PaintMap` on UV2 with `_Paint` 0 by default, so every existing prop renders the same. The paint lies over
  the material colour, and over the per-player skin and polo tint.
- **One actor.** No second avatar system. `FounderActor` keeps its public surface and test probes; the internals move
  from the forge's 34-joint enum to name-matched library bones.
- **Weights plugin.** `vhd.exe` (Voxel Heat Diffuse Skinning, Mesh Online, paid, GPL-3.0-or-later) is found under
  `%APPDATA%\Blender Foundation\Blender\5.1\extensions\superhivemarket_com\voxel_skinning\bin\Windows\x64\vhd.exe`. It is
  called there, never copied into the project. When it is missing the step falls back to bone heat and says so in the log
  and in the Creator.
- **Python.** System `py -3.11` (numpy, scipy, Pillow present). No copied kit venv. Blender from
  `E:\SteamLibrary\steamapps\common\Blender\blender.exe` (5.1), headless only.
- **Git.** Before anything under `CharacterWork/` is committed: ignore `Profiles/*/build/`, and add LFS rules for
  `.castmesh` and `.npz`. The paint is a PNG in the profile (`paint/paint.png`). The donor build script's `git checkout --` on whitespace-only changes is
  not ported.
- **Safety.** "Post to game" refuses while `Temp/UnityLockfile` exists or a `Build/` player is running. Automated
  Creator runs are muted (visible while the owner asks to watch: `--visible`) and never touch PlayerPrefs. The donor saves the panel width in PlayerPrefs; here the
  panel has a fixed width and nothing is stored there.

## Animations the game needs (generated, then tweakable as offsets)

Standing idle, walk, run, carry (crate in both hands), hold tool, ladder climb, swim, crane seat, winch, badge present
(reel out, card up), wave/point/thumbs/shrug emotes. Faces: neutral, deadpan, pleased, suspicious, panic, speech visemes
(the 11 mouth shapes `Views.DriveFounder` drives today), blink. The donor ships 10 seated poses and 15 seated clips
(sauna); its only standing locomotion is a two-pose walk. So the SLA loops are new generators, written against the
donor's `poselib`/`anim_defs` formats.

## Donor map

### Unity side (Workshop + Creator)
- The Workshop is a MODE of the sauna player (SaunaDemo.exe): `-saunademo-auto cards ... -projectroot <root> -workshop <Id>`;
  `-creator [head|body|character/<name>]`. Hooks: Update -> WsUpdate (SaunaDemo.cs:702); OnGUI -> WsGui (Hud.cs:185).
- Launch: "Cast Workshop.cmd" -> Tools/cast-workshop.ps1. It mirrors Build/SaunaDemo -> Build/CastWorkshop with robocopy
  when the build is newer and no workshop is running, then starts the exe with `-screen-fullscreen 0 -screen-width 1920
  -screen-height 1080 ... -capture <root>/Captures/workshop-<stamp> -logFile ... -projectroot <root> -workshop <Char>`.
  creator.ps1 adds `-creator`.
- WsProjectRoot: the `-projectroot` folder if it holds CharacterWork/Cast; otherwise walk up from dataPath; otherwise
  saving is off.
- Studio at (0,-2000,0): a CastActor "Workshop subject" + StudyLook. StudioLights are 3 directional lights + a post
  Volume at priority 100 (FaceStudy.cs:599-648, about 70 lines to reimplement). It uses the game camera via
  stillEye/stillLook/stillFov=24.
- UI: pure IMGUI, with GUI.matrix scaled to 1080p. WsTheme() builds a GUISkin in code (WorkshopTheme.cs, 377 lines)
  with the OS font Segoe UI. The left panel resizes from 372 to 820 (PlayerPrefs `ws.panelW`). Footer:
  WsFooterGui/WsMain/WsMainAlso.
- Orbit: RMB orbit, MMB pan, wheel zoom (0.12-9 m), F focus, and presets WsFocus(0..3) for face, body, back and side.
- Keys:
  - Ctrl+Z/Y undo/redo per tab; Ctrl+S save; Ctrl+Shift+S save all.
  - [ ] brush size; M mirror; H hide panel; O wire; B bones; Tab before.
  - Ctrl inverts the tool; Alt+click picks.
  - Gizmo G/R/S (WorkshopGizmo, 670 lines; CastOverlay shader).
- Brushes: MeshColliders are baked from SkinnedMeshRenderer.BakeMesh; a hit maps to rest space via wsRestOf; CastPaint
  shader.
- Tabs (line counts):

  | Tab | Code | Saves to |
  |---|---|---|
  | PAINT | Workshop.cs 1671 | `paint/<key>.points.bin` ("MKPT1"); needs `paint/generated/<tex>.png`, `built.txt`, `layout_id.txt` |
  | MATERIALS | 321 + Areas 290 | `tune/materials.json` |
  | WEIGHTS | 1005 + JawFix 223 | `tune/weights.json`; Blender install only |
  | SHAPE | 1420 | `tune/shape.json`; Blender install only |
  | ANIMATION | 750 + AnimFix 440 | `tune/anim/<clip>.json` |
  | FACE | 679 + Handles 330 + Values 134 + Acting 139 | `tune/face.json` |
  | IN PLAY (sauna first-person seat view) | 752 | `tune/hands.json` |
  | LIGHT (sauna) | 366 | |

  Not needed here: FUR/Strands/Coat (animals) and LIPS (legacy, hidden).
- Creator files: Creator.cs 500, CreatorUi 1043, CreatorFace 325, CreatorDots 496, CreatorTex 481, CreatorBody 445,
  CreatorBodyPoints 446, CreatorHeadOff 797, CreatorChar 118.
- Profiles: `CharacterWork/Profiles/<heads|bodies|characters>/<n>/profile.json`. Step models are `build/*.castmesh`.
- CrRun (Creator.cs:231): Git bash -c "cd <root>/CharacterWork/Creator && ./creator.sh <args>". Stdout is read
  asynchronously, one run at a time, polled in CrUpdate.
- "Update the game" (Workshop.cs:911):
  1. Refuse if Temp/UnityLockfile exists.
  2. WsSaveAll.
  3. `creator.sh character <id> install`.
  4. `powershell creator.ps1 -Build -Character <id>`, then Application.Quit (rebuild and reopen).
- Checks/automation: about 3230 lines (optional). Shared infra: Theme, Gizmo, Wire, MiniJson (76 lines).

### Runtime (CastActor)
- An installed character:
  - `Resources/Cast/<Id>.fbx`, with weights and shape baked in.
  - `<Id>_library.json`: bones, meshes, poses, clips, faces, blink, faceBones, seat, eyes, materials, fans, rings...
  - `_shape.json` (workshop only).
  - `Art/<Id>/*_BaseColor/Normal/Mask...`.
- `_tune.json` is merged at build by CastSetup.MergeTunes (Editor/CastSetup.cs, 299 lines). Pool: cast_pool.txt,
  creator_cast.txt.
- Changes need a player rebuild. The `.castmesh` path (CastModelFile.cs, 201 lines, "CMSH" v1) loads at runtime, which
  is what the Creator preview uses.
- CastActor.cs is 2080 lines. LateUpdate layers:
  - base idle/seat/walk (two-pose);
  - held poses;
  - clip (Gesture) with fades;
  - idle extras;
  - look: chest .25 yaw (up to 24), head .88 (up to 58 yaw), neck .36/head .64; eyes ease 26/60 with saccades;
  - face (Face 1865-2037) + acting springs (CastActorActing, 167 lines);
  - first-person selfView (161-500);
  - ArmIk (seated only);
  - springs.
- Clip format CastClip: fps 20; `joints[]`; `q[]` as frames x joints (w,x,y,z in Blender armature axes); root offset;
  mask; group; loop; fadeIn/Out.
  - Generated in Python: Cast/src/anim_defs.py (509 lines) + poselib.py (298), plus Creator body_poses.py (68) and
    bodypose.py (722, seat-frame IK).
  - The donor has 10 poses and 15 clips, all seat gestures.
- Tune edits are OFFSETS on generated clips (CastTuneClip: `joints{t[],q[],ease[]}`, timeMap, fades, lead, faceTrack,
  blinks, copyOf; `pose_<name>` edits a pose). Live preview goes through CastTune.Override.
- Face:
  - Face joints: Jaw, Lip.*, Corner, Cheek, Nose, Brow.*, Ear, Tongue.0-2, Eye, Lid.* + lid fans.
  - 23 faces (head_faces.py:34) and 14 named shapes. The jawOpen key rotates the Jaw.
  - Six fixed moods (SetMood); the others go through React.
  - Speech: Speak(level, brightness), with the same numbers SLA uses.
- Eyes: separate eyeball meshes using Mokki/CastEye with property blocks.
- No shared skeleton: each library has its own bones (about 80-85), matched by name: Root, Hips, Spine, Chest, Neck, Head,
  Shoulder/UpperArm/ForeArm/Hand/Fingers1-2/Thumb1-2/Grip.<S>, twists, Thigh/Calf/Foot, Tail, Ear.
- Shaders (line counts):
  - runtime: CastFur 497 (sauna heat/towel), CastEye 228, CastGloss 177, CastLip 187, CastCard 123, CastShadowOnly 49,
    CastCommon.hlsl 200 (globals such as _MK_Interior), CastHeat 44;
  - workshop tools: CastPaint 428, CastWeights 58, CastWire 48, CastOverlay 35.
- Network: none in CastActor (SaunaNet carries presence, emotes and voice).
- What SLA needs that CastActor lacks:
  - run, standing carry/hold, ladder climb, swim, crane/winch;
  - badge present + reel pendulum;
  - attention priorities, seeded blinks;
  - hats on the Hat joint, body/polo tint via property blocks;
  - Tick(dt) driven by Views.

### Pipeline (CW = MW/CharacterWork, PY = CW/Creator/py)
- Profiles: `CW/Profiles/<heads|bodies|characters>/<n>/{profile.json, source/, build/ (regenerated), paint/, tune/}`.
- common.py step lists:
  - HEAD_STEPS: import parts eyes points rig neutral faces ready.
  - BODY_STEPS: import points rig poses ready.
  - CHARACTER_STEPS: pair cut place join ready.
- Marking a step done (step_done) makes any later step that was done stale. profiles.py has `refresh`.
- creator.sh runs `"$BLENDER" -b --factory-startup --python-exit-code 1 --python PY/<s>.py -- <name> args` and logs to
  `build/logs`. The kit's Python is `CW/kit/.venv/Scripts/python.exe -I` (numpy, scipy, Pillow). KIT=NUP/CharacterKit
  (tools/env.sh; config/tools.env sets BLENDER=E:/SteamLibrary/steamapps/common/Blender/blender.exe).
- ONE-PIECE ("unified") route: the same FBX goes into two profiles, with budget 0 on both.
  - Head profile: a face sample (face_source parts + min_z).
  - Body profile: whole_parts.skin welded into one Skin with role labels; towel; bridge_neck.
  - The character sets `whole_skin: true`. char_build's WHOLE path is about 150 lines (139-151, 287-303, 342,
    1051-1150).
  - whole_skin.bind_face KD-matches the body skin to the head_rig Skin (within 8 mm), alpha-blends the weights, and
    copies the face shape keys as deltas.
- GAP: body_import.py:53-68 deletes every part not in whole_parts.skin/towel. Clothes, clogs, headset and badge need new
  code: the headset is like a "hat" role, rigid on Head; the polo and shorts could weld as a "cloth" role.
- Auto face:
  - head_points.py guesses the points from a front depth scan: brow in/mid/out, lid up/lo, corner, lip up/lo L/C, chin,
    cheek, nose, jaw hinge, tongue, ears. `points_placed` means placed by hand.
  - head_rig.py: about 30 joints + lid fans; geodesic weights; measures the jaw close.
  - head_neutral bakes the closed pose, jawOpenFix and lidSkinFix.
  - head_faces: 22 faces + neutral as joint quaternions, plus 14 shape keys.
- Body weights: ARMATURE_AUTO bone heat + nearest, then bodyweights.designed (capsules, towel, helpers) + relax + a cap
  of 4 + the tune layer.
  - weight_engine "voxel": voxelweights.py writes mesh.txt/bone.txt and runs vhd.exe (Voxel Heat Diffuse Skinning, Mesh
    Online v3.5.4, GPL-3.0-or-later, PAID, superhivemarket).
  - vhd.exe is found via MOKKI_VHD or `%APPDATA%/Blender Foundation/Blender/*/extensions/*/voxel_skinning/bin/Windows/x64/vhd.exe`.
    "Never copied into the project": call it in place. It is installed here under
    AppData/Roaming/Blender Foundation/Blender/5.1/extensions/superhivemarket_com/voxel_skinning.
- Workshop layers:
  - Cast/src/weights_layer.py (172 lines): tune/weights.json deltas per rest point. LOCKED: Root, Jaw, Eye., Lid., Grip.
  - shape_layer.py (276 lines).
  - jawfix.py (99 lines).
- Textures: texraster/texraster2/body_tex are fur-heavy (a coat_pattern per animal). paintapply (495 lines) handles
  MKPT1 points, KD reprojection and OKLab. Materials come from templates/CA_*.json + tune/materials.json.
- Export (char_export.py, 96 lines): `build/unity/<Name>.fbx` (-Z forward, Y up, FBX_SCALE_ALL, no leaf bones, no
  animation), `_library.json`, `_shape.json`, `_Body_*.png`. Install copies them into MW Assets/Characters/Cast.
  - Paths to change: common.WORK, profiles.py 25/108/121, char_export 89, paintapply 404/451, body_import 144, body_tex
    169/179, and everything that uses CAST_SRC.
- Poses and clips: anim_defs.py (509 lines) + poselib.py (298) + bodypose.py (722; seat-frame solver, cast.json).
  - Pose: `{name, group, offset, bones[{b, q wxyz armature axes, s?}], keys}`.
  - Clip: `{name, group, mask, fps 20, length, loop, frames, joints[], q flat, fadeIn, fadeOut}`.
- Scripts by class:
  - Essential, generic: creator.sh, common, profiles, meshops, whole_skin, head_import, head_parts, partsguess,
    head_eyes, head_points, head_rig, head_neutral, head_faces (replace its content), body_import, body_points,
    body_rig, bodyweights, voxelweights, rigmeasure, char_build (the whole subset), char_export, jawfix, weights_layer,
    shape_layer, castmesh (for the Workshop).
  - Replace: body_poses/bodypose/anim_defs/poselib (sauna content) and body_tex.
  - Skip: head_coat, head_relief, neckjoin, body_headoff, char_joincheck, weld_view.
