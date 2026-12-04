# Sea Level Agreement: art, UI and tooling brief

Living document. Target: a **premium indie stylized** harbour. It should read like a carefully lit toy diorama of a
real working harbour: chunky bevelled shapes, honest materials without photo textures, warm sun on painted steel and
timber, and deep teal water you want to look into. Everything a player can grab, turn, latch or pull is one saturated
colour.

## Look pillars

1. **Readable at a glance.** Silhouettes first: oversized handles, couplings and levers; no thin greebles below 2 cm.
   An interactable must be identifiable from 10 m by shape and colour alone.
2. **One interaction colour.** Safety orange `SLA_Interact` (sRGB 0.98, 0.42, 0.10) is reserved for grips, levers,
   couplings, cranks, crane controls and the terminal key. Nothing decorative uses it. The looked-at item also
   pulses a warm rim (`_Highlight`).
3. **The water is the hero and the progress bar.** The deep teal sea, foam lines on pilings and the shoreline, and the
   marks it leaves as it goes (wet band, silt, salt line, painted height marks) carry the story.
4. **Material honesty without textures.** Colour per material slot, baked vertex AO, procedural grime, AO-driven
   crease darkening. No AI-made textures (shared rule). Concept and reference images give direction only.

## Palette

| Slot | sRGB | Use |
|---|---|---|
| Water shallow / deep | (0.03, 0.62, 0.56) / (0.008, 0.15, 0.16) | ocean material (deep teal; Thalassophobia used navy 0.006, 0.13, 0.20) |
| Foam | (0.75, 0.85, 0.85) | contact and shore foam |
| `SLA_Interact` / `InteractDark` | (0.98, 0.42, 0.10) / (0.62, 0.22, 0.05) | everything you use |
| `SLA_PaintCream` | (0.86, 0.80, 0.67) | warm painted steel: pilings, hut, machine bodies |
| `SLA_PaintTeal` | (0.27, 0.50, 0.48) | faded plant paint, caps, guards |
| `SLA_PaintRed` | (0.62, 0.20, 0.14) | the workboat's hull top, warning plates |
| `SLA_HullBlue` | (0.17, 0.30, 0.42) | the workboat's hull |
| `SLA_HazardYellow` | (0.95, 0.74, 0.16) | crane jib, float collar, the floating intake |
| `SLA_Timber` / `TimberDark` | (0.64, 0.56, 0.45) / (0.40, 0.33, 0.26) | faded deck boards, gangway, crates |
| `SLA_Galv` / `SteelDark` / `Rust` | (0.60, 0.62, 0.61) m 0.7 / (0.20, 0.21, 0.22) m 0.6 / (0.45, 0.22, 0.12) | pipes, frames, old iron |
| `SLA_Rubber` | (0.07, 0.07, 0.075) | hoses' cuffs, skids, tyres |
| `SLA_Concrete` | (0.60, 0.58, 0.54) | quay |
| `SLA_ScreenDark`, `SLA_Emit` | — | screens, lamps |

The palette lives in `Tools/PropForge/sla_forge.py` (`PALETTE`); each forged FBX carries a `.materials.json`, and
`PropPipeline.Sync` makes one shared Unity material per slot (`Assets/SLA/Art/Materials`), so all props agree.

## Lighting and post

Late-morning sun from behind the arrival view's left shoulder: Euler (38, 28, 0), 1.75, warm (1, 0.94, 0.84), soft
shadows (2048, 2 cascades, 80 m). Trilight ambient sky (0.56, 0.67, 0.80), equator (0.46, 0.50, 0.52), ground
(0.22, 0.20, 0.17). The noon sky uses cloud cover 0.34 at the dock and 0.47 offshore. The harbour uses light
exponential fog (0.66, 0.76, 0.83), 0.0011. Offshore mist starts at 75 m and the white veil on the water tops
out at 9%. Blue-green water meets a cool blue sky at a distinct horizon. Stylized Water 3 uses depth attenuation,
muted caustics and gentle refraction to show fish near the surface. Soft sky reflections are strongest at grazing angles.
Near the hull, broken arcs of pale foam spread and fade. Underwater, nearby silhouettes stay crisp, distant
shapes fade into teal and bright overhead light blooms. A few translucent drops run down the lens
and fade over 2.4 seconds after resurfacing.
SSAO 0.9 at 0.35 m. Post: Neutral tonemapping, +0.25 exposure, contrast 10, saturation 14, warm white balance (+6),
a little bloom (lamps, the steam's lit edge), vignette 0.2. SMAA.

Edit `Assets/SLA/Resources/SLA/post_processing.json` for camera AA mode and quality, final colour dithering,
exposure, colour grade, bloom and vignette. `shadowDitherStrength` controls the subtle screen-space pattern in
partially shadowed pixels on `SLA/Stylized`. Zero disables it. The SSAO renderer feature in
`Assets/SLA/Settings/Renderer.asset` exposes the ambient occlusion settings in the Unity Inspector. Setup keeps
edits to the existing feature.

Enter the harbour and aim the camera at the area you want to grade. Press **F8** or choose **Live Post Processing**
from Pause. The controls sit alongside the live player view and apply edits immediately. Bypass Post gives a
comparison for the grade, camera AA and dither. Save Locally stores a per-device override. Copy JSON exports the
values for the project's `post_processing.json`. SSAO still uses the URP Renderer feature in the Inspector.

## Water and its marks

- The ocean is Thalassophobia's FFT sea with a calm harbour state (see `TECHNICAL_DESIGN.md`) and 3× the water
  extinction, so the bed fades within a few metres and the basin reads teal.
- **Drained marks** (`SLA/Stylized`, globals `_SLA_SeaLevel`, `_SLA_StartLevel`): below the original line, silt and algae
  green-brown, darker the deeper it was; a wet, glossy, darker band just above the current water with a ragged drying
  edge; a thin pale salt line at the original waterline. They apply to anything that was under water at the start, so
  the float's deck (above it) stays dry.
- **Painted height marks** on all four pilings: a white ring every 0.5 m, numbers every 0.5 m (`0.0` at the original
  line). The finale camera frames the `0.0` mark from below.
- Harbour bed: sand near the beach, grey-brown mud in the basin, rubble on the berm and toe, gravel on the spit, all
  from vertex colour on the generated terrain plus the same marks.

## Shapes and models (Blender: `Tools/PropForge`)

The north-end ladder has galvanized rungs and handrails that curve onto bolted foot plates. Both long sides have
matching railings. `forge_datacenter.py` exports the ladder, workbench, workstation, open cabinet, server module and
drone. The placement shader uses the exact equipment mesh with a translucent tint. Drone impact uses wood fragments
and soft dust. The PC has an authored point for the rising prompt bubbles.

`forge_startup.py` exports the starter laptop and the orange floats for a GPU, a plank bundle, and duct tape.
The laptop uses the terminal's UI palette with tabs for subscriptions and queued prompts.

Shape language: chunky, bevelled 1-4 cm (handles and pipes rounder), overscaled fittings, a slightly heavy toy
proportion like a premium diorama. The human scale reference in every preview is a 1.75 m figure.

### Pipeline (`sla_forge.py`)

Adapted from BeforeItComesBack's `forge_b_lib.py`, with Thalassophobia's spline/hose/box-UV helpers and MoneyBin's AO:

1. Geometry is built in world metres (Blender Z up, front = −Y) as `Part`s. A part's origin is its pivot.
2. Parts are parented with pure translations (identity parent inverse), so FBX local transforms are joint offsets.
3. **Sockets**: `socket(name, pos, forward, up)` makes an empty `Socket_<name>` whose Unity `transform.forward` is
   `forward` and `transform.up` is `up` (Blender axes). Unity sees Blender (x, y, z) as (−x, z, −y).
4. **Colliders**: `collider("Box"|"Capsule"|"Sphere", name, size, centre)` makes a `COL_<Kind>_<name>` proxy box, which
   the importer turns into a primitive collider with its renderer removed. Never mesh colliders.
5. `finish(root)`: box UVs in metres on every part and whole-prop ray-cast vertex AO into colour attribute `Col`
   (rgb = AO), exported as **linear** values.
6. `preview(root, name)`: four EEVEE views beside the 1.75 m figure → `Captures/forge/<Name>/sheet.png`. **Look at it.**
7. `save_source(name)`: the editable `.blend` → `ArtSource/Blender/<Name>.blend` (Z-up, before export).
8. `export_fbx` + `flush_exports()`: hand conversion to Y-up (BIC; `bake_space_transform` breaks hierarchies in
   Blender 5.1). Meshes must be unrotated at unit scale; empties may rotate (their basis is conjugated by `G_YUP`).
   Writes `<Name>.fbx`, `<Name>.materials.json`, `<Name>.forge.json` (expected sockets in Unity space).

Commands: `Tools/sla.sh forge <name|all>`, `Tools/sla.sh roundtrip <Name> [--nudge Obj dx dy dz]`,
`Tools/sla.sh check-props`. Blender: `E:\SteamLibrary\steamapps\common\Blender\blender.exe` (5.1.2), headless only
(`--factory-startup -b`).

**Measured:** IntakeHead (5,636 tris, 3 parts, 3 sockets, 3 colliders) imported with all 12 checks passing: sockets
at 0.00 mm and 0.00° with no mirroring. Reopening the `.blend`, moving the coupling up 15 mm and re-exporting moved
`Socket_HoseOut` from y 0.530 to 0.545 in Unity, and nothing else changed. Moving it back gave 12/12 again
(`Docs/evidence/props-roundtrip-*.txt`). Found on the way: bmesh's `recalc_face_normals` turned a grooved lathe inside
out, so the library now relies on construction winding.

### The hero set (beat order) and the model contract

`layout.json` → `models` lists the sockets the game looks up; `check-props` fails a model that lacks one.

| Model | Budget (tris) | Sockets | Notes |
|---|---|---|---|
| IntakeHead | 6k | Grip, HoseOut, WaterIn | **done**: strainer drum, teal cap, galvanised elbow, orange camlock and bail grip |
| HoseReel | 5k | Crank, HoseOut | drum with wound hose, orange crank handle, lock pawl |
| StarterPump | 8k | Primer, HoseIn, Gauge | squat engine pump on skids, hand primer lever (orange), FLOW dial |
| Rack | 6k | Gauge, Light | a tiny server cabinet with two fan grilles (`Fan_*` children), a TEMP dial, a status lamp |
| CoolingTower | 6k | Steam, Fan | squat corrugated tower, top fan (`Fan_Top` child), inlet pipes |
| HotWaterFish | 3.2k | none | pale belly, dull teal fins, no collider. Floats in the cooling outflow |
| JetSki | 4k | Seat, Jet | amber cowl, cream hull, dark saddle, and turning handlebars |
| RaidLaunch | 3k | none | slate launch with red stripe, flag, and two founder stand-ins |
| RaidRifle, RaidFlare, RaidWrench, RaidBandage | 1k each | none | handheld and floating raid props |
| Terminal | 4k | Screen | a chunky CRT console on a post with an orange key |
| Bracket | 1k | Seat | a hoop bracket with a latch (used high and low) |
| FloatIntake | 5k | Grip, HoseOut, WaterIn | yellow donut float with a blue hose collar and a strainer below |
| Crate | 2k | Grip | timber delivery crate, stencilled lid (no text), rope handles |
| HeavyPump | 10k | LiftEye, Couple, Gauge | big red/cream pump on a frame, lifting eye on top, coupling flange below |
| Workboat | 25k | CraneBase, Cradle, Board, MastLight | *Good Enough*: blue hull, red top, wheelhouse, bulwark gate at the stern, weed |
| Crane, CraneHook | 8k + 1k | JibTip; Eye | knuckle-free luffing crane: `Slew` and `Jib` child pivots, yellow jib, hook block |
| Dog | 6k | Head, Face, Paw | the sunglasses dog for the terminal samples: separable `Glasses`, `Hat_*`, `Prop_*` |
| Crew | 4k | HandR, HandL, Head | the fallback remote player (only if the founder prefab is missing): `Torso`, `Head`, `ArmL/R`, `LegL/R` pivots; `HardHat` and `Vest` take the player colour |
| Hat_Beanie, Hat_Cap | 4k each | none (worn) | built in the founder's Hat-joint space (`hat_fit.py`), so `check-props` checks their fit instead of sockets; no colliders, no waterline marks |

### The founder (every player's avatar, 2026-12-03)

The owner's own Tripo export, `Founder_Character.fbx` (project root; input only, never written), is the one model in
this project not built from code: a stated exception to the no-AI-models rule (see `AGENTS.md`). The concept image
in the brief is direction only. Look: a mint bean with half-lidded eyes and one upper tooth, an orange headset with a
mic, a navy polo, charcoal shorts, cream clogs, and an orange badge reel and card at the hip.

- **Forge** (`Tools/CharacterForge/forge_founder.py` + `founder_lib.py`, headless Blender, adapted from MokkiWeekend
  `CharacterWork/Creator/py`): splits the mesh into parts, builds eyeballs, lids, tooth, tongue and mouth cavity,
  rigs 34 joints, skins per part (bone heat, nearest-joint fill, garments carrying the limb weights), limits every
  vertex to four bones (Unity's Bone4 drops the rest), adds 11 mouth shapes, UVs and vertex AO, and writes
  `Assets/SLA/Art/Characters/Founder.fbx` + `.rig.json` + `.materials.json` and `ArtSource/Blender/Founder.blend`.
  Review sheets: `founder_review.py`, `founder_sheet.py` (jaw, lids, bends). Hand or agent edits: a copy of the
  `.blend` through `export_founder.py` (see `Docs/FOUNDER.md`, "Editing the character").
- **Import** (`Editor/CharacterImport.cs`, from MokkiWeekend `CastSetup.cs`): Generic, no Animator, `FND_*`
  materials on `SLA/Stylized` (two-sided), the prefab `Resources/SLA/Characters/Founder.prefab`; `check-props`
  compares the import with the manifest (bone positions, parents, shapes, triangles, AO, materials).
- **Hats** (`Tools/PropForge/forge_hat_beanie.py`, `forge_hat_cap.py`, helper `hat_fit.py`): on the prop pipeline,
  but the crown is fitted to the founder's real head (rays from inside the dome to the skin, smoothed, never inside
  it) and built in the Hat joint's space, so the catalog fit is identity. Each forge also renders the wardrobe icon.
  Palette entries `SLA_Knit`, `SLA_CapNavy`, `SLA_CapCream`, `SLA_Logo`.
- **Catalog**: `Resources/SLA/Characters/wardrobe.json`: four palettes (mint/navy first), 8 body and 8 polo
  swatches, hats with model, icon, pos/euler/scale and `hideHeadband`. How to add a hat or a palette: `Docs/FOUNDER.md`.

### Generated in code

The float, pilings, gangway, quay, hut canopy and terrain are generated in code (they are boxes and extrusions,
sized from `layout.json`) on `SLA/Stylized`, so the layout can change without a forge round trip.

## UI: the "Lab" treatment (MoneyBin, from the CRACK references)

Source: MoneyBin `Assets/MoneyBin/Scripts/Runtime/Lab/` (`LabUi.cs`, `LabHud.cs`, `LabShop.cs`), its fonts and its
palette. Its look derives from screenshots of the commercial game CRACK in `NUP\MoneyBin\ArtSource\Paint\references\
crack_1..5.png`. Those are **referenced by path only, never copied** into this project or its build. Take colours
and technique, never logos, lettering or layouts. MoneyBin's own HUD frame
`NUP\MoneyBin\Captures\preview\preview_01_mine_hud.png` (1600×900) is the comparison baseline.

- **Fonts**: Fira Sans Condensed Bold / ExtraBold (SIL OFL, `Licenses/FiraSans-OFL.txt`), all caps for labels.
- **Colours**: white F7F7F2, dim at 60 %, panel 050809 at 62 % (84 % as built: outdoors, blended in Linear), line at 90 %, gold FFD14D (money), green 6BFF80 (good,
  income), red FF4D52 (bad, cost), blue 389EFF (info). Terminal: screen 0A2917, panel 0F3D1F at 92 %, line 73FF73,
  text E0FFDB.
- **Panels**: rounded rectangles (radius 12, 2.6 px outline) drawn as single IMGUI shapes for live fill and outline.
  The clipped-corner tab uses device-aligned slices, and offscreen captures use the recorder's texture slices.
  Key caps are white rounded boxes with dark letters. Bars are segmented.
- **HUD layout** (scaled by height / 1080):
  - top-left **work order** (420 × 168): contract name, dogs, a segmented progress bar, rush timer in red;
  - top centre **BALANCE**: counts up over 0.55 s, green for income and red for costs, with a +$ pop;
  - under it the **tip line** (slides in): the next thing to do (GRAB THE INTAKE, PRIME THE PUMP…);
  - bottom centre **key-cap prompt** at the aimed handle (`[E] LATCH ON BRACKET`), with a fill ring for holds;
  - bottom-right equipment hotbar with five numbered pencil-outline squares. Equipped gear has a larger frame,
    a drawn item icon and its name. The tool readout and raid shortcuts stack above it. The tip, balance and
    hotbar stack counts use the same off-white stroke. The shared barrel shows its contents when opened;
  - a dot crosshair, crew name tags in the world, pings;
  - Tab: crew list. F1 hides the HUD.
- **Terminal UI** (green CRT, full screen): tabs CONTRACTS · SHOP · SAMPLES · CREW. Each contract card has name,
  dogs, pay, rush badge, flavour line and ACCEPT. Shop cards have price, effect and delivery. SAMPLES is six live
  dog portraits from the last job.
- **Plant gauges are in the world** (dials, lamps, labels on the machines), not on the HUD. The HUD only says what
  you hold and what to do next.
- **Result card**: a large tab panel with metres lowered, litres removed, dogs, money earned, time and crew names.
- **Wardrobe** (`UI/WardrobePanel.cs`): beside the title panel and in the pause menu. A live preview of your own
  founder (an offscreen stage on layer 30 rendered into a 440 × 600 texture, the MoneyBin `RenderOffscreen` /
  `DogStudio` pattern; drag to turn, scroll to zoom), four expression buttons, the palettes as a 2 × 2 grid of colour
  chips, BODY and POLO swatches, hat icon buttons. In the pause menu it adds VOICE: push to talk / open mic / mic off,
  crew volume, mute per crewmate. Every change shows on the preview at once.
- **The badge card** (`UI/BadgePrinter.cs`): a uGUI card rendered offscreen into a texture (MoneyBin `HudPreview`
  pattern) in the Lab look: an orange company band (SEA LEVEL AGREEMENT / HARBOUR DRAINAGE / STAFF), the clip
  slot, the portrait (Steam avatar, or initials on the wearer's body colour), the name (best fit 34 → 15 px, two
  lines, then an ellipsis), a strip in the polo colour (FOUNDER / OPERATOR, and STEAM, SESSION or TEST ID), a
  barcode and the player number. Your own card rises at the bottom right while you hold B. The work order adds `OPERATOR: NAME` in gold once someone has clocked in.

## Audio direction

Mechanical and warm, never shrill. The pump is the heartbeat: a two-stroke drone around 70-90 Hz with a body
resonance. Its pitch rises up to 40 % with air, plus splutter bursts. A cough-catch gives a satisfying "primed"
moment. Fans whoosh up with load; the tower roars and hisses. Small UI clicks are soft. Payouts are a cash-register
chime with a bright tail. Ambience: lapping water and gulls far off. All synthesised in code (`Synth`), so no
asset licensing.

## Captures and comparisons

| Capture | Where | Compared against |
|---|---|---|
| arrival, first dry intake, float deploy, workboat exposed, crane lift, finale, result | `Tools/sla.sh capture` → `Captures/latest` | the beats in `GAME_DESIGN.md` |
| HUD | every tour frame at 1920 × 1080 (as built there is no separate `hud_*.png` pass): `arrival.png`, `terminal_contracts.png`, `terminal_shop.png`, `result.png` | `NUP\MoneyBin\Captures\preview\preview_01_mine_hud.png` (by path, not copied) |
| founder | `Tools/sla.sh founder` → `Captures/founder/<role>/` (talking close-up, expressions, badge presented, card, two founders with badges, the operator line, hats lineup, wardrobe title and pause, solo first person, the rejoined guest) | the brief's concept image (direction only); keepers in `Docs/evidence/founder/` |
| water | `probe-ocean` frames, plus the same view at Thalassophobia's own sea settings (`-slaThalSea`) | Thalassophobia's settings. Its own captures (`Captures/Edits/cold_open_v2/sheet_v3.png`, `Captures/Survey/float_check.png`) are underwater and serve only as a shading reference; donor games are not launched |
