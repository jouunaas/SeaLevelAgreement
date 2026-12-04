# Sea Level Agreement: handoff

## Hull contact and underwater light

The raft and its surface reflections follow the same crossing swell. Small broken ripples spread out from
the pontoon as it meets each wave. The offshore material has stronger depth attenuation and subdued caustics.
Hold **Ctrl** while swimming to see nearby fish in focus and distant objects in teal haze. Bright light from
above blooms and drops run down the lens for 2.4 seconds after resurfacing.

The hidden Windows `water-lens` and `seaframes` runs passed ten checks. Over the 6.4-second fixed-camera
capture the bow moved from −0.31 to +0.28 m and the peak deck angle was 2.24°. The standing player's maximum
deck-relative motion rounded to 0.000 m. Matching captures with foam enabled and disabled showed its hull-local extent.
[Raft motion](evidence/hull-water/raft-motion.mp4) · [Hull contact](evidence/hull-water/hull_contact.png) ·
[Underwater light](evidence/hull-water/underwater_light.png) · [Fish through the surface](evidence/hull-water/fish_through_surface.png)

## Open-ocean start and live joins

**Start Game** starts a host session on the open-ocean raft. The title backdrop and the opening tutorial use the raft
without building land, pilings or the dock. The first laptop payout unlocks the rest of the supply shop in the
same session. **Continue** puts old harbour saves offshore and preserves fitted deck equipment, earnings and
subscriber progress.

Open **Esc** or the terminal's **Crew** tab and use **Copy Join Address**. A friend pastes the address under
**Join a Friend** while the host keeps playing. The invite shows the host's LAN address and TCP port.
Across networks, use a reachable address and forward the host's port where needed. Session protocol is `sla-11`.

The hidden Windows `startup-coop` run passed 33 checks. The guest joined over loopback during the first laptop
request and saw the same equipment, payout and shop unlock.
[Opening raft](evidence/offshore-start/ocean_tutorial_start.png) · [Test summary](evidence/offshore-start/summary.txt)

## Stylized sea, wildlife and salvage

The private repository includes Stylized Water 3 **3.3.4**, the generated offshore material and the four animated
fish and shark FBXs. Pull Git LFS assets when setting up a checkout. **SLA / Setup project** in Unity and
`Tools/sla.sh build` regenerate the offshore material. To reinstall the marine models from the original archive,
run `py -3.12 Tools/import_marine.py "<path to Animated Fish Bundle-zip.zip>"`.

At sea, collect salvage into slots 1–5. Select a stack, open the barrel with **E**, and use **Store** or take
stock from a row. A higher-tier GPU offers **Upgrade PC** when selected and aimed at the desktop PC. A lower
or equal tier can be stored for future recycling. The shark is a random offshore sighting.

The hidden Windows preview verified the imported water material, all three fish swim clips, the shark pass,
salvage pickup, barrel transfers and clicking the PC to install a tier 3 GPU.
[Screenshots and test results](evidence/stylized-ocean/).

## Ocean swell and pencil HUD, 2026-12-04

The offshore raft follows the surface at four points. In the 6.4-second fixed-camera capture the bow ranged
from −0.35 to +0.33 m about its mean and the maximum deck tilt was 3.2°. The hovering water inside the pontoon
is clipped in hull coordinates. Light mist begins at 75 m. The equipment hotbar now has five pencil-outline
slots with item sketches, a larger equipped slot and its name above it.

The Windows player built with zero errors. All 34 checks passed in the hidden solo startup run, including
departure, standing on the moving deck, jumping, climbing back aboard and swimming. Captures used an isolated
profile and save. The legacy harbour run passed all 18 checks through grounding, the dry intake and recovery.
[Deck view](evidence/ocean-swell/ocean_deck.png) · [Raft in motion](evidence/ocean-swell/raft-motion.mp4) · [Hotbar detail](evidence/ocean-swell/hotbar-detail.png)

Open-ocean raids unlock after the first server is fitted. The main terminal sells the wrench, flare gun and
bandages. Raiders damage the crew, hull, PC and rack. The PC uses a timing repair and the rack uses ordered ports.
Use the wrench at the winch to patch the hull with salvage. Rifles drop in the water when raiders are downed.
The [Blender preview](evidence/raids/forge.jpg) was reviewed, and the managed raid checks passed. Live combat
and repair input still need a Unity playtest.

The open-ocean terminal shop sells a $195 jet ski. The ski rises and bounces next to the raft before boarding opens.
Use **E** to board, **W/S** to accelerate or brake and reverse, **A/D** to steer, **Shift** to drift and **E/Space** to hop off.
The terminal can recall an unattended ski. The [Blender preview](evidence/jet-ski/forge.png) was reviewed.
The C# checks passed for purchase, motion, rider ownership, collision and recovery. The in-game ride is pending.

The title backdrop matches a fresh offshore raft, with cooling equipment appearing after the first server is fitted
and space is clear. Heavy cooling loads bring thicker steam, waterline mist, heat shimmer and drifting fish.
The fish model was forged and reviewed in [the Blender sheet](evidence/cooling/fish.png). The effects still need
an in-game render check.

Fresh harbours start with a $50 desk-and-laptop order and a guided first subscriber prompt. Earnings unlock the PC
and server shop. Planks and tape collected from drifting salvage buy usable side decks at the yellow rail brackets.
Installed GPU upgrades improve public request throughput. The ladder moves through the character controller and preserves the camera angle.
Space detaches, and swimming follows the local water surface.

The raft's hotbar and balance use translucent fills and pencil outlines. Laptop rows retain their input
slots as requests arrive. Wrong and missed prompts show a sad-face notification, and the subscriber leaves after
three failures. Subscriber names and manual requests are editable in the two `subscriber_*.txt` files in StreamingAssets.
Cooling space is checked when the first server is fitted, and a furnished desk or rack can be moved to clear it.

Runtime and Editor C# compiled against cached Unity references. A managed smoke check passed 60 assertions,
including the starter delivery, failures and cancellation, desk relocation, cooled automation and deck expansion.
The Blender models were exported and reviewed in the [prop sheet](evidence/startup/props.png).
The hidden Unity startup playtest passed on 2026-12-04. The outstanding prop checks are separate.

**2026-12-03: the founder.** Every player is now the owner's founder character (`Founder_Character.fbx`): rigged,
with a voice-driven mouth (crew voice chat, push to talk on V), gaze and blinks, four expressions (Alt+1–4), colours and
hats in a wardrobe on the title screen and in the pause menu, and a badge (HOLD B) that clocks you in at the
terminal. Its own handoff, with controls, paths, tests, what is not verified and how to add a hat or a palette:
**[FOUNDER.md](FOUNDER.md)**. Wire protocol `sla-9` includes the shared raid, tool, damage and repair state.

**2026-12-03, later: the Character Creator.** `Character Creator.cmd` opens the sauna game's Character Creator, ported
and set up for the founder: its bones, weights (the Voxel Heat Diffuse plugin and the brush), the game's poses, a
Blender view and a first-person view, and **Post to game**. The game's founder now bends with the Creator's voxel
weights. Since then: the Face, Animate, Materials, Paint and Shape tabs (slices 3-5). See [Character Creator](#character-creator-2026-12-03) below.

## Raft expansion, 2026-12-03

- The existing monitor’s Shop orders an empty cabinet, server module, table and PC kit. Receive them on the marked
  deck area. Use **E** to pick up, **1–5** to select a hotbar slot, **Q** to rotate, and **E / left-click** to place.
  Orders placed within 20 seconds of the first go into one drone parcel. The shop shows **In delivery** until impact.
  Press the selected number again to empty your hand. Assemble the server in the cabinet and the PC on the table.
  Use **E** on the PC to link it. **F8** opens the live post-processing panel beside the raft view.
- The monitor’s **Performance** tab shows operating health, cooling, compute, uplink, subscribers and revenue.
  Edit `Assets/StreamingAssets/public_prompts.txt` for prompts and `Assets/SLA/Resources/SLA/post_processing.json`
  for the look. An installed game reads its own `SeaLevelAgreement_Data/StreamingAssets/public_prompts.txt`.
- The dock ladder is centred at the north end beside the relocated low bracket. The gravel spit starts below it.
- The two C# assemblies compiled with Unity’s cached project references. A managed smoke check passed 22 assertions
  for ordering, hotbar selection and swapping, assembly, placement rules, disconnect recovery and cooling-gated revenue. Blender exported all six
  models. The [prop preview](evidence/datacenter/forged-props.png) was reviewed. The solo and duo pacing traces reached
  the finale. In that session Unity's batch build exited 198 with an Editor licensing error.
- **Verified after the merge with the founder (2026-12-03, this machine):** the build, `check-props` 249/0 (the six
  new models included), `datacenter` 41/0, and every other test below pass on one build
  (`Docs\evidence\merge-2026-12-03\`: suite log, summaries, two frames). Two fixes were needed on the raft side:
  - The bots in `first`, `first-solo`, `datacenter` and the net tests still walked to x 0 to latch the intake on the
    high bracket. That bracket moved to x -1.23 with the dock ladder, which left the bots 3.05 m from the seat, just
    out of reach. They now walk to `G.L.BracketHigh.x`.
  - The host now refreshes a player's state from the avatar before applying that player's act (`SlaGame.OnAct`).
    The badge flag was set after `Interact()`, where the scan act is sent, so a host or solo player's badge scan
    read "badge away" and did nothing. `Player.cs` now sets `Presenting` and the flag before `Interact()`.

## Character Creator (2026-12-03)

The owner asked for MokkiWeekend's Character Creator here, launched like the sauna one, with the founder taken from the
original FBX through rig, auto weights and (later) the face and animations. They also asked for the bones and weights
first: the forge's founders bent badly. The plan, the donor map and every change are in
**[CREATOR_PORT.md](CREATOR_PORT.md)**.

- **Launch:** double-click `Character Creator.cmd` (project root). It mirrors `Build\SeaLevelAgreement` into
  `Build\CharacterCreator` and opens the founder's body profile (`CharacterWork\Profiles\bodies\founder_body`) in a
  window. The game's saved window size is put back when it closes. It needs a built player: `powershell
  -ExecutionPolicy Bypass -File Tools\creator.ps1 -Build` builds one, with the Unity Editor closed.
- **Body tab:** the steps import, points, rig + weights and "into the game", each with its state and a Run button (they
  run `CharacterWork\Creator\creator.sh` in Git bash, one at a time, logged in the footer). **Points**: place the
  skeleton's landmarks on the model by hand, left mirrored to right, then "Rig with these points".
- **Weights tab:** the sauna Creator's brush, unchanged maths. Easy: Claim, Blend, Restore, Spread. All tools: Add,
  Take away, Smooth, Restore, Blend, Spread with falloffs. Mirror, grow, shrink, soften border, the heat map, undo
  (Ctrl+Z / Ctrl+Y), save (Ctrl+S). Alt+click picks the joint under the mouse. The joints offered are the rig's
  deforming ones. Paint in any of the game's poses, held mid-step.
- **Preview tab:** the game's own poses, driven by `FounderActor` as in play: T-pose, idle, walk, run, carry, point,
  badge, swim, climb; held or moving; look up/down; head turn.
- **Views:** the Blender view (right mouse orbits, middle pans, wheel zooms, F focuses, Face/Front/Side/Back, B bones)
  and First person (the game's eye height 1.62 m and 74 degree field of view, WASD, right mouse looks).
- **Post to game:** saves the weights, rigs again with them, grafts the result into the game's founder, installs it and
  builds the player (a few minutes). Then **Play the game**. It refuses while the Unity Editor has the project open or a
  game from `Build\` is running.
- **For an agent** (the owner can ask an agent to do the bulk, then touch up by hand): `cd CharacterWork/Creator && bash
  creator.sh body founder_body <import|points|rig|game [install]>`, then `bash Tools/sla.sh build`. The Creator's scripted
  check: `Tools/creator.ps1 -Check <dir> [-Post]` (AGENTS.md).
- **Verified 2026-12-03 through `Tools/creator.ps1 -Check <dir> -Post`** (the mirror into `Build/CharacterCreator` and the
  Creator itself; the owner's double-click path, `Character Creator.cmd` with its window-values watcher, has not been run,
  because it opens a window that takes focus). RESULT PASS: a dab saved, rigged with voxel weights from
  inside the Creator, the painted weights back in the mesh exactly, a point saved by hand and read back, then Post to game
  (rig, install, build: 49 s). On the build Post made: `check-props` 249/0 and `founder` 70/0 (visible, 0 exceptions). That
  run first found every step started from the Creator falling back to bone heat without saying so (no stdin for the
  step: WinError 6), now fixed and caught by the check; see CREATOR_PORT.md. Not yet driven by the owner's mouse.
- **The game's founder is the grafted one now (uncommitted).** `creator.sh body founder_body game install` gave the
  forge's founder (face, eyes, mouth shapes, headset, badge) the Creator body's voxel weights and joint places (3800 of
  15396 vertices; hips and thighs moved about 14 cm). The sleeves follow the arm (a sleeve rule moves the shoulder's
  share to the upper arm). Installed: `Assets\SLA\Art\Characters\Founder.fbx`, `Founder.rig.json` and
  `Assets\SLA\Resources\SLA\Characters\Founder.rig.json`; the build regenerates `Founder.prefab` from them. **To go
  back:** copy the three files from `CharacterWork\Profiles\bodies\founder_body\build\game\previous_20261203-155720\`
  (named by their path; they match HEAD) or `git checkout --` them, then rebuild. Re-running the forge
  (`forge_founder.py`) also rewrites `Founder.fbx` and drops the graft: run `creator.sh body founder_body game install`
  after it. Evidence: `Docs\evidence\creator\` (pose sheets 0-4:
  forge, voxel, graft, sleeves; Creator frames 5-9).
- **Face tab (slice 3, 2026-12-03 evening):**
  - *Expressions:* the founder's faces live: the four moods of keys 1-4 plus happy, sad, angry, surprised, smug, wince,
    sleepy and focused. Sliders for the lids per side, jaw, side-eye, eyes up/down and the 11 mouth shapes; Blink and
    Talk tests; new and delete; Save. They are kept in `CharacterWork\Profilesodiesounder_bodyaces.json`.
  - *Face build:* markers for each eye (move, size, lid edges), the jaw hinge and the chin, plus the jaw's weights, the
    lips' seam and each shape's strength. Build face forges the founder again with them (9 s) and shows it.
  - The donor's head steps were tried on this head and rejected (its lids are shells, not skin); CREATOR_PORT.md
    "Slice 3" has why.
- **Animate tab (slice 4):** the game's ten motions (idle, walk, run, carry, point, badge, swim, climb, and the new
  winch and crane, which the game already flagged but never played; now it does), each with your tuning on top: a turn
  per body joint and wiggles. Nine hold poses (wave, shrug, thumbs up, salute, cross arms, hands on hips, think,
  celebrate, sit) with a face each. Moving or held, Blender view or first person, Save. They are kept in
  `founder_body\poses.json`.
- **Post to game** now also installs `faces.json` and `poses.json` as `Assets\SLA\Resources\SLA\Characters\Founder.faces.json` / `Founder.poses.json`, and runs the face build when the profile has face markers. With neither
  file the game plays its coded faces and motions. The installed faces equal the coded ones; the installed motions add
  only the winch and the crane.
- **Materials, Paint, Shape (slice 5):**
  - *Materials:* each of the founder's 17 materials gets colour, gloss, metal and grime, live. Skin and polo are tinted
    per player in play, so only their gloss and grime show there.
  - *Paint:* a 3D brush paints a colour layer over the materials, across UV seams (paint, erase, pick, mirror, undo).
  - *Shape:* sculpt the rest mesh (grab, inflate, deflate, smooth, restore, mirror, undo); bones and weights stay.
  - Saved in `founder_body\materials.json`, `paint\paint.png` and `shape.json`. Post installs them
    (`Founder.materials.json`, `Founder.paint.png`, the shaped mesh and face shapes).
  - The forge now makes a second UV set ("Paint") for the layer; nothing else in its output changed.
  - Checked: the final end pass PASS (48 Creator checks, props 249/0, founder 70/0); one real install of all three
    looked at in the game (CREATOR_PORT slice 5).
- **Not yet:** Hold poses are not triggered in play (emotes would need a wire
  field). Painting the face's weights with the brush is not possible: the jaw's share is tuned by three values. Topology (adding or removing faces) goes through Blender:
  the Creator re-imports the edited mesh and re-applies saved weights by nearest point.

## The founder's look (2026-12-03)

The owner asked for three steps toward a premium look, one at a time: 1 a character shader pass, 2 eyebrows and a
real mouth, 3 secondary motion. **All three are done** (step 1 the shader, below; steps 2 and 3 after it).

- **What changed for the eye:** soft warm falloff into shade instead of a hard grey terminator, a light rim on
  the shadow side and limb edges, a contact shadow under the chin and collar, and the faceted chin, lid smudges and
  "dirt" on the skin are gone. Before/after sheets: `Docs/evidence/founder-look/1..5_*.png` (before = the 18:57
  pass, after = 19:44, same cameras).
- **Shader:** `Assets/SLA/Shaders/Character.shader` (`SLA/Character`), for the founder's `FND_*` materials only. It
  keeps Stylized's fog, shadow dither and paint layer and drops the world mottling and waterline marks. The values
  per kind of material (skin, cloth, hard, eye, mouth, tooth) are in `Game/FounderLook.cs`.
- **Contact shadow:** `FounderActor.FitHead` fits a sphere to the lower head (skin vertices on Head/Jaw; 0.268 m at
  1.62 m) and `PushLook` passes it as `_HeadOcc`; the shader darkens what faces it. `Founder.fbx` is imported
  readable for this.
- **Where the dirt came from** (three causes, the last the largest):
  1. the prop AO bake on a lumpy mesh (head skin mean 0.74, neighbour steps p90 0.158). The founder now has its own
     bake in `forge_founder.py`: 192 rays from 8 mm off the surface, grazing rays skipped, then a 15 mm diffusion
     (mean 0.84, p90 0.065). Geometry, weights, shapes and bones are bit-identical to before;
  2. shadow-map self-shadow at the terminator, which also blacked out the wrap light. The shader reads the shadow
     map a little toward the light, further at the terminator;
  3. the renderer's SSAO rebuilt normals from depth, so every triangle was flat and the chin came out faceted.
     `Assets/SLA/Settings/Renderer.asset` now has `Source: 1` (DepthNormals). **This is a global setting**: every
     smooth-shaded mesh gets smooth SSAO. Unity rewrote two prefilter flags in `URP.asset` as a consequence. The
     harbour frames look the same (sheet 4). It is also faster: `bench --visible` (1920x1080, GTX 1660) gave GPU p50
     10.2 / 11.5 ms (deck / quay) with DepthNormals, 14.4 / 15.4 ms with the old setting, 9.8 / 12.5 ms with
     DepthNormals again (`Captures/bench-vis-normals`, `-depth`, `-normals2`). The depth texture the sea reads now
     comes from that prepass, so an opaque shader without a DepthNormals pass would be missing from it.
- **The Creator shows the same thing:** its founder materials use `FounderLook` too, and the castmesh carries the
  baked AO (`castmesh.py` writes the colour layer as two extra UV layers, `CastModelFile` reads them back).
- **Checked:** the end pass on the final code: build OK, Creator check PASS (49; new: "Materials: the game's look in
  the Creator"), props 249/0, founder 71/0 (new: `founder_character_look`), 0 exceptions. Frames looked at.
- **A trade-off:** reading the shadow map toward the light also thins shadows that near things cast on the founder
  (a cap's brim on the forehead, an arm across the chest) by up to 17 cm at the terminator.
- **Left:** a faint fine weave on skin in close-ups is the SSAO's interleaved-gradient noise (`AOMethod: 1`);
  blue noise would remove it and is another global renderer change, not made. Hats stay on `SLA/Stylized`.

### Step 2: brows and a real mouth

- **Brows:** the forge builds one per eye (`build_brow`, material `FND_Brow`). The face sits so high on this head that
  every hat's hem covers the forehead, so each brow lies on a shell just outside its upper lid (1.10 eye radii from
  the eye's centre; the lid is 1.05). A lid turns about the same centre, so it can never cut a brow.
  - Six shapes: `browInnerUp`, `browOuterUp` and `browDown`, each per side, turned about the eye's centre. Inner up
    plus outer up at 1 raise the brow 25 degrees.
  - The game keeps each brow 4 degrees above its upper lid's edge (`FounderActor.BrowGuard`, angles from the
    manifest's new `brows` block). A wide-open lid (panic, surprise, a look up) lifts the brows with it.
  - Every face in `faces.json` (and the coded moods) has brow values. Brows lift on loud syllables and dip with a
    blink.
  - Colour: a deep shade of each player's skin (`FounderActor.BrowTint`).
  - The Creator's Face tab has the six brow shapes and four build sliders (higher, longer, thicker, tail lower),
    saved in the profile's `face.brows`.
- **Hats:** `hat_fit` now checks clearance to the brows at rest and raised 20 degrees. The beanie clears them by
  3.7 mm. The cap's hem was raised 14 mm (`forge_hat_cap.py` `zcut`): it touched before, now 4.8 mm.
- **Mouth:**
  - The inside darkens with depth behind the lips (`mouth_depth` in the forge's AO; `FounderLook` Mouth `ao` 1.0).
  - A gum ridge (`FND_Gum`) over the tooth's root moves with the tooth in every shape.
  - Smile and frown were re-sculpted. The corners slide over the face instead of off it, the smile raises and
    rounds the cheek, and the frown rolls the lower lip out and bunches the chin on its side.
- **The mouth-corner dent** is fixed in `close_mouth` (`corner_relax`). The left corner's worst pit went from 3.25 mm
  to 0.80 mm below its neighbours (the right corner is 0.55 mm).

### Step 3: secondary motion

All of it is in `FounderActor`, simulated by each observer (nothing replicated); `Spring` is a damped, sub-stepped
spring.

- **The head follows the eyes:** when the look jumps, the eyes get there first. The head waits 0.11 s, turns on a
  spring that overshoots a little and settles, and the eyes counter-turn to stay on target. The chest is a slower
  spring.
- **Stopping and starting:** stopping tips the body forward and setting off tips it back, then it settles with a
  wobble (from the forward acceleration).
- **Breathing:** the shoulders rise with each breath. After running, breathing is faster and deeper; it builds over
  about 3 s of running and calms over about 10 s.
- **New joints** (the rig has 36): `Mic`, a hinge at the ear cup that the boom and its tip now hang on, springs from
  how the head moves. `Belly` sits behind the polo's front (65 polo vertices, up to 60 %) and bounces with the steps.
  The graft keeps the belly's whole share (`sla_graft.py`). A model without these joints gets stand-ins, so an older
  `Founder.fbx` still plays.
- **The badge:** the reel bounces with the steps, and the card twists on its clip when the body turns sharply.

### Steps 2 and 3: tests (2026-12-03, hidden runs)

- **Build OK.** The Creator's check passes (40 checks). check-props: 249 PASS, 0 FAIL (36 bones, worst 0.01 mm;
  17 shapes; 19 materials; hats fit). The founder test: 76 PASS, 0 FAIL in 83 s.
- **New founder checks:**
  - `founder_brows_gum_joints`: six brow shapes, FND_Brow and FND_Gum, real Mic and Belly joints, the manifest's brows.
  - `founder_brows_clear_lids`: the brows stay at least 3.6 degrees above the lids (closest: panic), over 12 faces
    and a blink in each.
  - `founder_eyes_lead_head_settles`: at 83 ms the eyes are at 30 degrees and the head at 0.1. The head overshoots
    19 % and is within 1.5 degrees after 0.50 s.
  - `founder_secondary_motion`: the stop lean peaks at 2.3 degrees, under 0.5 after 0.40 s. On the move the belly
    reaches 3.3 degrees and the mic 7.6. At rest the mic stays within 0.13 degrees. Exertion is 0.98 after a 3 s run.
  - `founder_springs_uneven_frames`: the body moves at 5 m/s with 20, 14 and 17 ms frames in turn. The mic peaks
    at 8.1 degrees and the belly at 3.0, and the mic is at 0.17 degrees 1.5 s after the stop. The springs read
    acceleration as a difference of velocities, each over its own frame's dt. The first version divided one
    second difference by dt squared, and uneven frames at a steady speed read as ~70 m/s^2.
- **Evidence:** `Docs/evidence/founder-brows-motion/`:
  - before/after faces against step 1;
  - the lineup;
  - the brows on six faces (one under the cap);
  - the stop strip (frames 0-40 of a stop from a run).
- **Test-harness fix:** a camera render between hand ticks in the same frame showed the last frame's skinning.
  The first brow and stop shots were all one stale pose. `FounderFaceAndMotion` now yields a frame before each shot.
  The lineup's founder 0 was mid-blink in its shot (it is in the founder's first lineup frame too). It is not a
  lid defect.
- **Not verified:**
  - the springs on a real remote player (uneven frames are covered; interpolated network snapshots are not);
  - the first-person view with the mic swinging;
  - the owner's mouse on the Creator's brow sliders.
- **Seen and left:** the `pleased` close-up (`1_2_expr_pleased.png`) shows a flat skin-coloured sheet inside the
  upper lip. The open mouth there is speech (the frame is taken while the guest talks), not the smile. The sheet
  is still there after the premium pass: see its "Left".

### Step 4: the premium pass (2026-12-03, unasked design changes, each with its own strength)

The owner asked to push the founder's look as far as possible after steps 1-3. No reference images are in the
project (searched here and in the parent folder), so nothing was compared against them. The brief's direction was
used instead. Every new term has a strength in `FounderLook` (`LashLine`, `Blush`, `InnerLip`, `IrisDetail`,
`LidShadow`, `Catchlight`, `Weave`, `Coat`) or `FounderActor.ArmRelax`. 0 gives the look before.

- **Eyes** (`SLA/Character`'s eye path, `_EyePart` 1-3 on `FND_EyeWhite`/`Iris`/`Pupil`):
  - the iris: radial fibres (faded out before they alias), a lighter ring by the pupil, a dark outer ring and a
    lower glow;
  - the white: warmer towards the corners;
  - the lids' contact shadow, from the lids' live edges;
  - two soft catchlights placed from the viewer, as bright as the sky and the sun allow.
  - The data comes per founder each frame (`FounderActor.PushEyes`, from `PushLook`, on the renderer's own
    property block): each eyeball's centre and radius, its gaze, the head's up and forward, and the four lid edges
    (`LidEdges`). A pixel picks its eye by its distance to each ball's surface, because the eyes differ in size and
    overlap. Without the data, the eyes keep the old look.
- **Forge masks** in the vertex colour (r stays the AO), all stored inverted so white means none:
  - g = 1 - a lash line on the upper lids' edge, in the brows' depth of the skin colour;
  - b = 1 - warmer, rosier cheeks;
  - a = 1 - the lips' inside: lip red where the mouth's inner skin was beige (`lash_mask`, `blush_mask`,
    `inner_lip_mask`, `masks`).
  - The Creator's castmesh carries all four channels.
  - `FounderActor.HasFaceMasks` (per mesh: some vertex alpha under 0.5) turns the skin's three mask terms off for a
    body without them, on the skin slot's block. Checked only on a bare mesh: `founder_body` is the only body, so
    no second body was there to try it on.
  - `_MouthC` (`FounderActor.PushMouth`, on the skin slot's block): the skin's back faces within the mouth's width
    (full to 70 %, gone at 100 %, about 19 cm) are lip red. It is active and changed nothing visible in any frame.
    Whether the branch runs at all was not confirmed (the test checks only that the mouth is pushed). Kept: it is
    one branch on back faces.
- **Cloth:** a pique knit on the polo and a plain weave on the shorts, as relief (a surface-gradient bump on the box
  UVs, no tangents) with a little yarn colour. It fades out before a cell is a pixel, so it shows only up close.
  **Hats** now use `SLA/Character` at runtime (`FounderLook.HatMaterial`: one instance per prop material; the
  prop's own material is untouched): a rib knit on the beanie, cotton on the cap, the logo with a coat.
- **Plastics:** a clear-coat lobe on the headset, reel, buttons, clip, clogs (less) and card.
- **Idle arms:** standing with empty hands, the arms hang a little closer and forward with softer elbows. This is a
  layer weighted by idle; walking, carrying, the badge, the winch, the crane and the poses' tuning are unchanged.
- **Tests:** founder 78 PASS, 0 FAIL. New checks:
  - `founder_premium_look`: material values; 244 lash-line, 265 cheek and 199 inner-lip vertices (g under 0.5,
    b under 0.7, a under 0.5); the masks found on this body and not on a bare mesh; the mouth pushed (0.192 m);
    eye data pushed; the right lids' edges are 26.6/-16.8 degrees open and -9.3/-7.6 mid-blink (closed: the sign
    is right).
  - `founder_hat_on_look`: 6 hat materials on `SLA/Character`.
  - New frames: `founder_eyes_{front,side,blink,surprised}`, `founder_cloth_close`.
  - Creator check: PASS, 40 checks. check-props: 249 PASS, 0 FAIL. Build OK; no exceptions but the usual socket
    shutdown.
- **Evidence:** `Docs/evidence/founder-premium/`. Before is the end of steps 2-3, after is this pass, same cameras.
- **Found and fixed on the way:**
  - The first inner-lip mask was bounded only in width and height, so it painted the back of the head lip red
    (seen in `4_harbour.png`). It is now bounded in depth too, and must face a point inside the cavity.
  - A smile fix was tried and measured, then reverted: the open mouth in the pleased frame was speech, not the
    smile.
  - The masks were first stored straight (g = the lash line, b = the cheeks), so a body with white or no vertex
    colour would have read as one big lash line and blush. Now stored inverted, and gated per mesh.
- **Left:**
  - **The beige sheet remains:** talking while smiling, close up, a flat skin-coloured sheet still shows inside the
    upper lip at the founder's right corner (`5_2`), and the open mouth's left wall in panic (`5_4`) is beige too.
    Both frames are the same as before this pass there. Still unknown: whether it is a front or a back face, and
    which material slot draws it. The inner-lip mask (a box and a facing test at rest) misses it. The back-face
    tint did not change it, but it was not shown to work on a known back face. Next: with the smile and talk
    shapes applied, find the sheet's faces and slot (for example a debug colour per slot and per face side), then
    mask them in the forge.
  - Older than this work, seen in the Creator check: `4_first_person_idle.png` shows the whole founder in the skin
    colour in every check since the first one (`Captures/creator-check`, 16:22, before steps 1-4). Also a faint
    triangle on the right cheek in `14_face_talking.png`, the same in `Captures/creator-23`. Neither looked into.
  - Not measured: frame time with the new shader paths, catchlights in shade or indoors, the arms in first
    person, any view from inside or very near the head, anything in motion beyond the existing checks.
  - At play distance the pass is subtle: the eyes read crisper, while the knit, the fibres and the blush need
    close-ups.
  - The blush is kept low (0.2): the owner's design has none.

## The vertical slice (2026-12-02)

State of the slice on 2026-12-02. The vertical slice is built and a bot plays it end to end without dev commands (solo). Co-op is
tested by bots through the first failure and its crew fix, and by the network tests below (late join, disconnect,
simultaneous purchase); no bot crew has played the whole slice together. Every automated test below passes.

What has **not** been exercised: real keyboard and mouse input (the bots set the player's input state directly), the
title screen's buttons and the JOIN address field (the bots start from command-line flags), two PCs, sound that anyone
has heard (every run is muted), frame time on a visible window, and a session timed by a person. Nothing has been
reviewed by the owner. The first visible launch is also the first click-through.

## Where the build is and how to run it

- **Build**: `Build\SeaLevelAgreement\SeaLevelAgreement.exe` (Windows x64, about 112 MB, self-contained). Copy the whole
  `Build\SeaLevelAgreement` folder to share it; the game reads nothing from `NewUnityPatch` (a copy elsewhere passes
  the tests, see [Standalone proof](#standalone-proof)).
- **Save file** (solo or host; guests keep none):
  `%USERPROFILE%\AppData\LocalLow\NewUnityPatch\Sea Level Agreement\harbour.json`, written every 30 s, on SAVE AND
  LEAVE and on quit. CONTINUE loads it. The folder name comes from `PlayerSettings.companyName` ("NewUnityPatch", set
  in `ProjectSetup`); change it there before a public release (existing saves would then not be found).
- **Rebuild**: from this folder in Git Bash, `bash Tools/sla.sh build` (about 1.5 minutes). Close the Unity Editor on
  this project and every running copy of the game from `Build\` first.
- **Title screen**:
  - **START GAME**: a fresh offshore session that friends can join. **CONTINUE**: the host's autosave.
  - **JOIN A FRIEND**: paste the host's join address and press **JOIN**.
  - **YOUR NAME**: what the crew sees over your head. It starts as your Windows user name; change it here. With
    Steam running, your badge shows your Steam name and picture once the host has checked your Steam ticket (Valve's
    test app 480: Steam shows you as playing "Spacewar"; `-slaNoSteam` turns Steam off).
  - **Wardrobe** (beside the main panel, and in the pause menu): palette, body and polo colour, hat, expression.

### Playing with a friend

1. The host presses **Start Game** or **Continue**, then copies a join address such as `192.168.1.20:7788`
   from the session menu (Esc) or terminal Crew tab.
2. The friend starts the same build, pastes the address under **Join a Friend** and presses **Join**.
   Up to four players share the raft. Late joiners get the live tutorial, orders, equipment and current earnings.
3. Same house or LAN: should work as is; allow the game through Windows Firewall when Windows asks (on the host, at
   least). **Untested between two PCs**: every co-op test ran two to four copies on one PC over 127.0.0.1.
4. Over the internet, the host forwards the session's TCP port (7788 by default) and shares a reachable public address.
   The join field expects a direct address such as `host.example.com:7788`.
5. If the host quits, guests go back to the title with the reason. The host's autosave keeps the harbour.
6. If the title screen gets in the way, the same starts work from the command line (not muted, autosave on):
   `SeaLevelAgreement.exe -slaHost` (add `-slaContinue` to load the save), `SeaLevelAgreement.exe -slaJoin=<host IP>`,
   `SeaLevelAgreement.exe -slaSolo`. Optional `-slaName=<name>` and `-slaPort=<port>`.

## Controls

| Input | Action |
|---|---|
| WASD, mouse | move, look; on the ladder W/S climb |
| Shift / Space | run / jump |
| E | grab, latch, interact. HOLD E primes the pump or pays hose out at a reel. E mounts the dock ladder |
| Q (hold) at a reel | reel hose in |
| G or LMB / RMB | drop / throw what you hold (the float crate goes over the side with RMB) |
| F or middle mouse | point: a ping everyone sees |
| R (hold 3 s) | the quay winch hauls you back onto the float from anywhere |
| Crane console | E take the controls; A/D slew, W/S boom out/in, R/F hook up/down, E hook on/off, Q leave |
| B (hold) | hold your badge out; at the contract terminal, clock in as the order's operator |
| 1 / 2 / 3 / 4 | expression: deadpan / pleased / suspicious / panic |
| V (hold) | push to talk (pause menu → VOICE: open mic, mic off, crew volume, mute a crewmate) |
| Esc / F1 | pause menu (wardrobe, voice; closes the terminal) / hide the HUD |

The HUD's bottom line repeats the context keys. Not built: Tab crew panel, Alt free cursor, gamepad.

### A new player's path to the workboat (no dev commands)

Play the contracts until the sea is down about 2 m. The pacing model (`Tools/pacing.py`, `GAME_DESIGN.md` "Worked
example") puts a solo crew there at about 10 minutes and the finale at 14:15. The slice bot gets there at harbour time
≈ 860 s and to the finale at ≈ 1200-1220 s (20 minutes), but it spends harbour time standing still for its ~25 frames, so
that is an upper bound, not a measurement of a player. When the gravel spit dries, the HUD's tip line
says "THE SPIT IS DRY. CLIMB DOWN THE LADDER PILING, WALK OUT TO THE WORKBOAT…". Then:
press E at the centre of the north end to mount the dock ladder, climb down (S) onto the spit, walk the wet stones east to the
workboat's stern and step aboard. The crane console is the yellow lever post on deck. Hook the tarped pump (E over
it), lift it with R, slew it over the float's yellow pump pad with A/D and W/S, lower it with F and press E to couple
it. HOLD R for 3 s to get home. The `slice` test walks exactly this route with no dev verbs.

## What is in the slice

The dog-in-sunglasses contract, the cooling chain (pump → hose → rack → tower), the first intake failure and its two
fixes, the floating intake purchase, the second rack or the rush contract, the gravel spit, the workboat crane lifting
the heavy pump, THE BIG ONE, the finale camera and result card, and the harbour staying playable after it. Host
autosave and CONTINUE. Details: `GAME_DESIGN.md` (the slice beat by beat), `TECHNICAL_DESIGN.md`, `ART_UI_TOOLING.md`,
`BUILD_PLAN.md` (milestones, reuse ledger).

## What I observed at the first intake failure

From `first-solo` on the final build (`Docs\evidence\m2-m6\first-solo-report.txt`). The bot plays as a new player
would, with no dev verbs. The sea starts at 0.00 m and the intake head is latched on the high bracket, inlet −0.60 m.
Harbour times include the bot's stops for frames. Every test run is muted, so the pump-sound column is the
synthesiser's parameters as logged; nobody has listened to it yet.

| Moment | Harbour time | Sea | Flow and rack 1 | Pump sound (synth) | Hose |
|---|---|---|---|---|---|
| Running normally, just primed | 91.5 s | 0.00 m | flow 1.00, 31 °C | 82.0 Hz, roughness 0.12, gain 0.90 | 16 cm/s |
| Splutter: "THE INTAKE IS SUCKING AIR" | 214.7 s | −0.55 m | flow 0.72, 60.7 °C | | |
| First dry intake (frame) | 230.1 s | −0.62 m | flow 0.56, 72.1 °C, THROTTLED | 96.6 Hz, roughness 0.75, coughing 7 times a second, gain 0.75 | 77 cm/s, shuddering |
| | 245.6 s | −0.67 m | flow 0.34, 79.6 °C | 90.8 Hz, gain 0.67, coughing | 85 cm/s, shuddering |
| | 254.1 s | −0.68 m | flow 0.12, 88.3 °C | 85.1 Hz, gain 0.59, coughing | 80 cm/s, shuddering |
| Rack trips, then the prime goes | 255.7 / 256.0 s | −0.68 m | flow 0, TRIPPED; drainage stops | 48 Hz idle, gain 0.22, no cough | 49 cm/s, still |
| Fixed: head on the low bracket, re-primed | 420.5 s | −0.68 m | flow 1.00; draining again (−0.680 → −0.708 m in 24 s) | 82.0 Hz, gain 0.90 | |

The failure comes at a drop of 0.552 m (design 0.55), with the inlet 0.18 m under the surface. The banner reads
"INTAKE SUCKING AIR: GET IT DEEPER". The pump's note climbs and coughs, the hose moves about five times as much as in
normal running and shudders, and flow drains away over about 40 harbour seconds while rack 1's TEMP climbs into the
red. Then the rack trips and the prime is lost, and the sea stops falling. With no cooling, rack 1 keeps tripping
every 12 s: it restarts at about 60 °C and trips again at 95 °C, 14 times before the fix took. The solo fix: pay out
7.4 m of hose at the reel, unlatch the head, mount the ladder, latch the head on the low bracket (inlet −1.75 m),
climb back and hold the primer. In co-op (`first`) the guest pays out and primes while the host holds the head under
at the foot of the ladder, then latches it low. The guest's own pump synth goes through the same change (99.1 Hz,
coughing 7 times a second, gain 0.78).

## Tests

All run muted from Git Bash, `bash Tools/sla.sh <name>` (`Tools/coop.py` launches the players). They run hidden by
default. Add `--visible` (or set `SLA_VISIBLE=1`) to watch them in real windows: muted, never activated, tiled one
per role, with the game's saved window size put back afterwards (`Tools/run_visible.py`). Frames are rendered
offscreen at 1920×1080 either way. Everything below ran on the merged founder + raft build (2026-12-03 14:36), one
suite: build, check-props, every test (log: `Docs\evidence\merge-2026-12-03\suite.txt`). The standalone proof
below is from the founder build before the merge (13:44); the bench figures further down are from the 2026-12-02
build.

| Test | What it proves | Result |
|---|---|---|
| `capture` | the solo bot plays the whole slice at 1920×1080 and saves the frames below | PASS, 49 checks |
| `slice` | the same with no dev verbs: float, second rack, spit walk, crane lift, rush, THE BIG ONE, result card, still playable after | PASS, 49 checks, 202 s at 8× |
| `first-solo` | a new player reaches the first failure and fixes it alone | PASS, 18 checks (also from the standalone copy) |
| `first` | host + guest: the guest sees everything, the crew fix | PASS, 31 checks |
| `coop` | the host sees the intake in the guest's hands; a late joiner after a 0.6 m drop, the float and the second rack sees all of it; paired SYNC lines match | PASS, 37 checks (29 on the 2026-12-02 build): the host sees the intake 0.52 m from the guest's hip; the late joiner sees the 0.75 m drop, the floating intake, the second rack and the latched head; 73 + 75 paired SYNC lines, 0 mismatches; the host's pause menu shows a LAN address and port 7788 |
| `coopfour` | four players; two guests press BUY on the same item in the same frame: one purchase | PASS, 13 checks (guest3 bought; guest2 was told "ALREADY ORDERED BY GUEST3"; money charged once) |
| `drop` | a guest disconnects while holding the intake: the host drops it where it can be reached; the guest rejoins and regrabs it | PASS, 16 checks (the head lands Resting on the deck; the rejoiner gets the same slot and regrabs it) |
| `save` | play, save, quit, CONTINUE: every saved field and item identical | PASS, 6 checks (13 fields and 4 items identical; also from the standalone copy) |
| `check-props` | every forged model against its contract | PASS, 249/0 (the founder, two hats and the six raft models) |
| `founder` (2026-12-03) | the founder: see [FOUNDER.md](FOUNDER.md#tests-and-what-they-used) | PASS, 70 checks, 83 s (also from the standalone copy, before the merge) |
| `datacenter` (2026-12-03) | no dev verbs: earn, order the table, PC, rack and servers, place (off-deck refused), rotate, assemble, link the PC, serve a public request | PASS, 41 checks, 129 s |

**Re-run on the build with the grafted founder (2026-12-03 15:57-16:11, one pass, every test visible and muted):** the
build (81 s), `check-props` 249/0 (the founder's 34 bones match its new manifest), `founder` 70/0 (105 s), `coop` 37/0
(66 s), `slice` 49/0 (205 s), `datacenter` 41/0 (134 s), `capture` 49 checks RESULT PASS (209 s); no offscreen render
refused "inside a frame" and no exception in any player log. `first-solo`, `first`, `coopfour`, `drop` and `save` were not re-run on it (they passed
on the 14:36 build; the graft changes only the founder's mesh weights and joint places). The current build (16:53,
made by the Creator's Post to game) adds the Creator's own code, one `Boot` condition (the watchdog skips the owner's
Creator) and `run_visible.py`'s absolute exe path; on it `check-props` 249/0 and `founder` 70/0 passed again. The Creator's own check
(`-slaCreatorCheck`) passes: see [CREATOR_PORT.md](CREATOR_PORT.md#slice-1-finish-and-slice-2-2026-12-03).

### Visible runs (2026-12-03)

The owner asked to watch the runs. `--visible` shows each player in its own muted window, never activated. The first
visible runs found three faults that hidden batch players can never hit, because those never draw a frame:

- **An offscreen render asked for from `OnGUI`** runs inside URP's frame in a window and throws ("UniversalCameraData
  has already been created"). `Capture.RenderOffscreen` now refuses inside a frame (`Capture.InFrame`) and logs "inside a
  frame" once with the caller's stack.
- **The terminal's SAMPLES portraits** (`DogStudio`) were asked for from `OnGUI`: they are now queued and rendered from
  `Hud.Update`.
- **`capture`'s bot** could miss the drain when a job ended during its 20 s wait (a window's timing): it now takes the
  next job then.

Also found: every hidden test had been leaving the game's saved window at 1280x720 (Unity writes its "Screenmanager"
registry values on exit). `run_visible.py --keep-window-prefs` and `coop.py` now put them back after a test.

Two things to know about the earlier visible runs: one visible `coop` (13:25) failed `host_sees_two_avatars` with "1
avatars" (36/1); it did not come back in the final pass and is not explained (a window's slower start may leave the
late joiner's avatar unspawned when the host counts, 10 s after the join). And an earlier visible `capture` re-run
logged 6 exceptions in its player log; the final pass above logged none.

Dev commands appear only in `coop`, `coopfour`, `drop`, `save` and `bench`, where the test is about the network, the
save file or frame time, and they are named in each log.

One harness fix during the day: `coop` first reported 2 "mismatches" at harbour t 247.47. A job was paid between
two host samples (t 247.20 and 248.00), and the guest's sample was paired with the earlier one. The comparison now
requires the guest's whole state to equal the host sample just before or just after; a planted desync still fails it.
Summaries, reports and key frames: `Docs\evidence\m2-m6\` (the 2026-12-02 suite) and `Docs\evidence\founder\`
(this one). `test sim solo` and `test sim duo` (the harbour simulation without graphics) also pass.

## Standalone proof

`Build\SeaLevelAgreement` (113 MB, 183 files) was copied outside `NewUnityPatch` (to a temp folder), and `save`,
`first-solo` and `founder` were run from the copy: all three PASS (6, 18 and 70 checks) (`Docs\evidence\founder\results\standalone-proof.txt`;
the 2026-12-02 proof is in `Docs\evidence\m2-m6\`). The copy carries `steam_api64.dll` and no `steam_appid.txt`
(the app id is set in code). A case-insensitive grep of
every file in the copy finds no `Thalassophobia`, `MoneyBin`, `MokkiWeekend`, `SaunaWeekend` or `BeforeItComesBack`.
It finds `NewUnityPatch` in four places, none of them a path the game reads:

- `app.info` and `globalgamemanagers`: the company name (see the save file above).
- `Telepathy.dll` and (since the founder) `com.rlabrecque.steamworks.net.dll`: the debug record of each locally
  compiled assembly holds this project's own `Library\Bee` path, which includes the Windows user name. Harmless; it only names where the file was compiled.

Unity writes a `…_BurstDebugInformation_DoNotShip` folder into the player folder; `sla.sh build` now moves it to
`Build\BurstDebugInformation_DoNotShip`, so `Build\SeaLevelAgreement` is exactly what to share.

## Captures

`Captures\latest\` (replaced on every `capture` run; keepers are copied to `Docs\evidence\`):

- `arrival.png`, `primed_pump.png`, `terminal_contracts.png`, `terminal_samples.png` (the dogs), `terminal_shop.png`
- `first_failure_intake.png`, `first_failure_pump.png`, `first_failure_racks.png`, `first_dry_intake.png`,
  `fix_low_bracket.png`
- `float_deployed.png`, `two_racks.png`, `rush_racks.png`
- `spit_walk.png`, `crane_hooked.png`, `crane_swing.png`, `salvage_payoff.png`, `salvage_coupled.png`
- `finale_rise.png`, `finale_mark.png`, `result.png`, `after_finale.png`
- From `coop`: `Captures\coop\host\host_pause_invite.png` (the pause menu's invite; it shows this PC's LAN address),
  `host_sees_guest_holding.png`, `host_three_crew.png`, `Captures\coop\late\late_arrival.png`

Comparisons:

- **Water**: `Docs\evidence\m4\water_ab.png` puts this sea beside the same scene with Thalassophobia's sea settings
  (`-slaThalSea`): this sea is teal where Thalassophobia's is navy, with the same FFT waves.
- **UI**: `arrival.png`, `terminal_contracts.png` and `result.png` were viewed beside MoneyBin's own HUD frame,
  `..\MoneyBin\Captures\preview\preview_01_mine_hud.png` (read by path, not copied). Same fonts, near-black panels with
  a light line, gold money and all-caps labels. The panel opacity went from MoneyBin's 62 % to 84 %, because the
  harbour is outdoors and bright and 62 % read as pale grey. This was an agent's comparison; the owner has not
  reviewed it.

Keepers from the final run are in `Docs\evidence\m2-m6\` (frames, summaries, reports, the suite log). The founder's
frames (`Captures\founder\<role>\`) are listed in [FOUNDER.md](FOUNDER.md#tests-and-what-they-used); keepers in
`Docs\evidence\founder\frames\`.

## Performance

`bash Tools/sla.sh bench` stages a busy moment (the floating intake out and the heavy pump coupled, both racks, the
rush contract running, the sea 1.5 m down) and records 15 s from two views (on the deck, and
from the quay over the whole harbour) with the frame cap off, reading `FrameTimingManager`. It uses dev commands to
get there quickly (named in its log).

Hidden run only, 1920×1080, GTX 1660 / i7-9700K. **This is not the acceptance figure**: a hidden window does not
present frames the way a visible one does, and the GPU time reads n/a.

| View | p50 | p95 | p99 | worst |
|---|---|---|---|---|
| deck | 1.36 ms | 1.70 ms | 1.97 ms | 11.17 ms |
| quay | 1.37 ms | 1.72 ms | 1.95 ms | 9.53 ms |

About 715 frames a second, no frame over 33 ms. Garbage collections: 100 and 69 in 15 s; the managed heap stays near
4-5 MB. Three runs today gave p50 1.1-1.4 ms and a worst frame of 3.5-14 ms.

**Visible window, 2026-12-03** (`bash Tools/sla.sh bench <dir> --visible`, 1920x1080, cap off, the build with the
founder's look): deck p50 10.5-11.0 ms (99-103 fps), quay p50 12.1-13.1 ms (81-86 fps), GPU-bound (GPU p50 9.8-12.5
ms), one frame over 33 ms in two of three runs. These are the first figures from a presented window.

Still to do: a 4-player version.

## Known defects and limits

- **No visible-window frame time yet** (needs the owner's go-ahead). The game allocates enough to collect garbage 5-7
  times a second; not felt in the hidden run, but worth checking on a visible one.
- **"RACK THROTTLED: NOT ENOUGH COOLING" during THE BIG ONE**: rack 1 starts the final job hot (71 °C after the rush)
  and stays throttled for a while even with cooling 2.8 against heat 2.68. The job still finishes. Either intended
  drama or a tuning fix (start the final with a cooldown).
- **The crane console is built from code boxes**, not a forged model. The forged crane's own control stand turns
  with the crane and is decoration only.
- **One ladder**, now at the centre of the north end.
- **Internet play needs TCP 7788 forwarded**; no relay, Steam lobby or invite.
- **No real input yet**: keyboard/mouse mapping, the title buttons and the JOIN field have never been driven by a
  person or by the tests (bots set input state and start from flags). The HUD shows the keys; a first visible launch
  should click through HOST CO-OP / JOIN once.
- **Never tested between two PCs**: all co-op runs were 2-4 copies on one PC over 127.0.0.1.
- **Nobody has listened to the audio**: every run was muted; the pump and rack sounds are checked as logged
  synthesiser parameters only, and the voice chat ran on a synthetic speech buzz, never a microphone.
- **The shared folder names its builder**: the debug records of `Telepathy.dll` and the Steamworks.NET dll contain this PC's project path, Windows
  user name included (see [Standalone proof](#standalone-proof)).
- **Art nits**: the intake head is small in the frame from the float; the hose has small kinks where it bends hard,
  and the slack red hose zig-zags once the sea is far down (visible in `finale_mark.png`).
  (The white stripe across the crane post is the old-waterline salt mark: the crane stood in the sea up to there.)
- **The founder**: see [FOUNDER.md](FOUNDER.md#not-verified-and-known-defects) (live Steam, real microphones and
  two PCs are not verified). A faint SSAO weave shows on skin in close-ups (see
  [The founder's look](#the-founders-look-2026-12-03)).
- **The Character Creator** has all eight tabs (CREATOR_PORT slices 1-5). It was driven by its scripted check, not yet by
  the owner's mouse. The face's weights are three values, not a brush. Hold poses don't play in the game yet (no emote
  input). Materials, paint and shape were installed once with real edits and seen in the game, then removed:
  nothing of slice 5 is installed now.
- **One unexplained visible `coop` failure** (`host_sees_two_avatars`, once; see [Visible runs](#visible-runs-2026-12-03)).
- Not built (paper only): stages 3-5, gamepad, Steam lobbies and invites, more than one save slot.

## Tooling notes updated in the parent folder

2026-12-03 (the founder's look): `..\TOOL_GUIDE.md` gained three character-shading lessons (SSAO normals from depth
facet smooth meshes; shadow-map self-shadow kills wrap light; a lumpy mesh needs its own vertex AO bake) and
`..\TOOL_CATALOG.md` a row for the character shader. `py -3.11 Tooling/update_inventory.py` was re-run.

2026-12-03 (the Character Creator): `..\TOOL_GUIDE.md` now describes the ported Creator (launch, tabs, graft, the
scripted check) with its lessons (weight the joints the game turns, graft rather than replace a working rig, a URP
overlay camera keeps its own projection), plus three gotchas (never edit a running bash script, relative exe paths in
`Popen`, `cscheck.sh`). `..\TOOL_CATALOG.md`: the Creator row rewritten and a `cscheck.sh` row added.
`py -3.11 Tooling/update_inventory.py` was re-run. MokkiWeekend was read, never written or launched.

2026-12-03 (the founder): `..\TOOL_GUIDE.md` gained the founder character forge, fitted hats, the `founder` test and
voice chat, with this build's lessons (Unity's four bones a vertex, Workbench renders hide self-shadow folds,
per-role save files, scripted bots, a test that survives a scene reload); `..\TOOL_CATALOG.md` gained four rows.
`py -3.11 Tooling/update_inventory.py` was re-run. The donors (MokkiWeekend, Thalassophobia, MoneyBin) were read,
never written.

2026-12-02:
`..\TOOL_GUIDE.md` and `..\TOOL_CATALOG.md` were corrected where this build found them out of date (Blender 5.1.2,
hidden runs, the BeforeItComesBack and MokkiWeekend entries) and gained this project's tools: the co-op harness,
the forged-props contract, the FFT ocean copy, A/B sheets, the bench, and a networking gotchas section.
`py -3.11 Tooling/update_inventory.py` was re-run (`Tooling\Projects\SeaLevelAgreement.md`).

The donor projects were not edited. This was checked by auditing every tool call of this session and of its subagents:
all writes went to `SeaLevelAgreement`, the session's temp folder and the parent `TOOL_GUIDE.md` / `TOOL_CATALOG.md` /
`Tooling\update_inventory.py`, and every command naming a donor either read it or copied out of it. The donors do
show other activity on 2026-12-02 (MoneyBin and MokkiWeekend from separate work during the day, Thalassophobia a
steamcmd run at 10:30). None of it came from this session.

## For the next agent

Read `AGENTS.md` first (rules, commands, gotchas). Living docs: update `GAME_DESIGN.md`, `TECHNICAL_DESIGN.md`,
`ART_UI_TOOLING.md` and `BUILD_PLAN.md` when the build changes what they say, and this file when tests or defects
change.
