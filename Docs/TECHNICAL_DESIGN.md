# Sea Level Agreement: technical design

Living document. This covers how the game in `GAME_DESIGN.md` is built. Numbers live in
`Assets/SLA/Resources/SLA/tuning.json`, places in `Assets/SLA/Resources/SLA/layout.json`. Where a section says
**measured**, the figure comes from a run whose output is in `Docs/evidence/` or `Captures/`.

## Platform and project

| | |
|---|---|
| Engine | Unity **6000.5.3f1**, URP **17.5.0** (Render Graph), linear colour, D3D11, Mono, Windows 64-bit standalone |
| Input | legacy Input Manager (`activeInputHandler 0`): one input owner, no Input System package |
| Networking | Mirror **96.11.3**, trimmed copy (Core, Components, Editor weaver, Mono.Cecil, Telepathy), message-only |
| Scenes | one: `Assets/SLA/Scenes/Harbour.unity` holding a single `Boot` object. Everything else is built in code (the donors' convention). |
| Generated settings | `ProjectSetup.Run()` (batch) writes the URP asset, renderer, materials, quality levels, player settings, prop materials and the prop library. Nothing in `Assets/SLA/Settings` is edited by hand. |
| Build | `Tools/sla.sh build` → `Build/SeaLevelAgreement/SeaLevelAgreement.exe` + `build-manifest.txt` (protocol, Unity version, errors, warnings) |

**Measured:** first import + setup + build took 4 min 31 s; incremental builds take about 1 min. The player is 98 MB.

### Folder map

```
Assets/SLA/
  Scripts/Runtime/Core     Args, Capture, Tuning, PropLibrary
  Scripts/Runtime/Water    Ocean, OceanSimulation, WaterDisturbances (ported from Thalassophobia)
  Scripts/Runtime/World    Look (light, sky, post, ocean), Layout, HarbourBuilder (terrain, quay, float, boat), Marks
  Scripts/Runtime/Sim      HarbourSim (host-only rules), Contracts, Basin
  Scripts/Runtime/Net      Session, Messages, NetClock + SnapshotBuffer
  Scripts/Runtime/Game     SlaGame (orchestrator), Player (FP controller), CrewAvatar, Interact, ItemViews, Hose,
                           Machines (pump, racks, tower, reels, gauges), CraneView, Finale, SaveGame
  Scripts/Runtime/UI       LabUi (MoneyBin port), Hud, TerminalUi, Menus, HudRecorder, DogStudio
  Scripts/Runtime/Audio    Synth (procedural clips), Sfx
  Scripts/Runtime/Dev      ProbeOcean, ProbeNet, TestDriver (scripted bots for tests and captures)
  Scripts/Editor           ProjectSetup, PropPipeline (import, materials, library, check)
  Shaders                  OceanSurface + ThalWater.hlsl + Sky (Thalassophobia), Stylized (props, ground, greybox)
  Art/Models, Art/Materials   forged FBX + .materials.json + .forge.json; palette materials
  Resources/SLA            tuning.json, layout.json, PropLibrary.asset, fonts, ocean compute, sky/ocean materials
ArtSource/Blender          editable .blend sources (one per forged model)
Tools/                     sla.sh, coop.py, run_hidden.py, contact_sheet.py, pacing.py, PropForge/
```

## Boot and modes

The title and new games build an offshore raft. **Start Game** and **Continue** host a session that accepts joins
during play. The tutorial is part of the session snapshot. The first laptop payout unlocks later shop orders.
The old land geometry is built only by the archived harbour scenarios. Loading an old harbour save relocates
the raft offshore and rehomes legacy intake equipment.

`Boot.Awake` makes reports culture-invariant, sets the frame cap, mutes automated runs, starts a watchdog
(`-slaTimeout`, 420 s by default) and logs any exception as a `FAIL` line. It then picks a mode from the command line:

| Flag | Mode |
|---|---|
| (none) | title screen → Start Game / Continue / Join |
| `-slaProbe=ocean` | `ProbeOcean`: the water sweep, prop placement and marks frames |
| `-slaProbe=net -slaRole=host\|guest\|bogus` | `ProbeNet`: two players and a wrong-version client |
| `-slaTest=<scenario> -slaRole=...` | `TestDriver`: scripted crew for co-op tests (see Verification) |
| `-slaTour` | the capture tour: a scripted solo run through every beat, frames at each |
| `-slaHost`, `-slaJoin=<host[:port]>`, `-slaContinue` | skip the title screen |
| `-slaName`, `-slaPid`, `-slaPort` | identity and port (tests run several players on one machine) |
| `-slaCapture=<dir>` | where reports and frames go; also mutes |
| `-slaSpeed=<k>` | multiplies harbour time (tests only; the host's sim step, not `Time.timeScale`) |

Automated runs are always `-batchmode` (no window), hidden via `Tools/run_hidden.py` (SW_HIDE, CREATE_NO_WINDOW,
no crash dialogs), muted (`AudioListener.volume = 0`), and render offscreen through `Capture.RenderOffscreen`
(a URP render request plus a manual `VolumeManager` update, so post-processing matches the screen).

## The ocean (Thalassophobia port)

Ported files: `OceanSurface.shader` + `ThalWater.hlsl` + `OceanFFT.compute` + `Sky.shader`, `Ocean.cs`,
`OceanSimulation.cs`, `WaterDisturbances.cs`. Changes: namespace, shader names (`SLA/...`), Resources paths, the
`Ocean.Time` clock (a `Clock` hook so peers can share a time base) and a `ForceGerstner` switch. The ocean's own
renderer draws a camera-centred LOD ring grid in `beginCameraRendering`.

Thalassophobia's `UnderwaterPresentation` set globals the surface shader needs. `Look.LateUpdate` sets them instead:
`_ThalUnderwater 0`, `_ThalNearSurface 0`, `_ThalWaterExtinction (0.30, 0.085, 0.07)` (about three times
Thalassophobia's open water, so the basin reads teal), caustics 1.1 / 1.6, `_ThalSunDir`, `_ThalOvercast 0`. The
renderer copies depth **after opaques** (Thalassophobia copied after transparents and relied on SSAO pulling the copy
early). Since 2026-12-03 the SSAO takes its normals from a DepthNormals prepass (`Renderer.asset`, `Source: 1`), and
the depth texture comes from that prepass: every opaque shader needs a DepthNormals pass to be in it.

**The gameplay surface is not the visual surface.** `HarbourSim.Sea` is a wave-free mean level that only the host
changes, and only by draining. Inlet submersion, the nominal deck height, reveals and bathtub marks use this mean.
The offshore shader adds two travelling swells to the FFT or Gerstner surface. CPU queries share their wave vectors
and clock. Four surface samples inside the pontoon footprint set its height, pitch and roll. A grounded rider moves
with the deck collider and a hull-local water mask follows the raft. Equipment placement converts between the
moving deck and the level coordinates stored in saves and network messages. The piling collars allow a few
centimetres of vertical movement in the harbour, fading to zero as the raft grounds.
With Stylized Water 3 installed, the offshore material draws the same swell as the CPU in its vertex pass and
clips the hull in its fragment pass. The private repository includes the patched 3.3.4 shader and configured
material. Project setup regenerates the material and can reapply the bridge after reimporting 3.3.4.

The offshore shader shades a broken foam ripple within 1.55 m of the pontoon. It samples the swell velocity at
the nearest point on the hull at the time the ripple was emitted, so the foam follows the same clock as the deck.
The player camera's `WaterLens` samples the moving waterline and starts a short runoff animation on surfacing.
`WaterLensFeature` reads scene color and depth before post processing. Underwater it attenuates light by the
distance to geometry or the overhead surface, adds directional scattering and a halo around highlights.
The effect runs only while submerged or during runoff and leaves the HUD sharp.

Protocol `sla-11` carries salvage stacks, the shared barrel contents, the five-tier GPU state and the voyage start
time. The host checks range, stock, slot availability and the installed GPU tier. Cargo returns to the barrel
when a player disconnects or a save is loaded. Pre-barrel plank and tape stock become barrel stock and old GPU
pickups become stored tier 1 cards. Ambient schools use the shared clock, and the shark pass uses the saved voyage
clock and seed so guests see the same visit.

Harbour sea state: wind 2.0 m/s at 35°, fetch 1.5 km, swell 0.02 at 4 m/s, choppiness 0.5 (Thalassophobia's open sea
was 60 km of fetch and 0.15 swell). Deep colour teal (0.008, 0.15, 0.16).

**Measured (`Docs/evidence/probe-ocean-report.txt`, GTX 1660, 1080p):** the FFT runs in the batch-mode player (readback
OK). Over a 6 × 6 grid at 4 m spacing the surface sits within ±0.29 m of the mean: a slow swell of about 0.17 m and
roughly 0.04 m of chop. Before the retune it was a 0.6 m open-sea chop. Frames `ocean_00…40`, `marks_20` and
`ocean_lookdown_10` show refraction, caustics on the bed, contact foam at pilings and the shoreline, and the
waterline receding across the sloped bed through the whole −4 m sweep. The offscreen time figure (16.6 ms) is the
60 fps cap of automated runs, **not** a render cost. The real figure comes from the bench (Performance).

## Simulation (host only)

New games use the shared startup state in wire protocol `sla-11`. It includes subscriber names, strikes, request
text, identifiers and timers, resources, drifting items, and the two deck attachments. The host reads manually typed
request templates and applicant names from the subscriber text files in StreamingAssets. It checks nearby laptop
use and validates the typed prompt with case, punctuation, and extra whitespace normalized. Timers use real seconds.
After the first paid request, the main terminal shows **Start Game**. The host checks that the player is at the
terminal and that the table and laptop are placed. A saved and replicated voyage flag hides the shore, pilings,
gangway and workboat while keeping the existing raft and laptop business. Any crew member still off the deck
returns to the raft. The open ocean holds the sea level steady while counting the water vaporized. The host installs
cooling once the first server is fitted and the table and rack clear the equipment footprint. The legacy harbour
contract loop remains available to older saves and its existing regression scenarios.

The jet ski uses a separate host-owned state for its delivery timer, position, velocity, heading and rider.
The host steps it at 30 Hz, with different drag along and across the hull. Drift lowers the lateral grip, and
the hull slides along the raft edges and fitted extensions. Guests interpolate the snapshots. The local view
follows the surface height and wave slope, draws a wake, and poses the driver with the hull. Saves retain the
purchase and location. The seat clears on disconnect or continue.

The host rolls for raids once a server is fitted at sea. It owns the boat phases, individual raiders, loot, crew damage,
stock and repair session. Shots use the existing world cast for cover. Hull damage lowers freeboard, equipment damage
reduces performance, and a failed component pauses public requests. The PC uses a timing challenge and the rack uses
an ordered port sequence. Fees are charged at completion. Hull patches spend plank and tape stock immediately.
Data and damage persist in the save. An active repair is released on disconnect or continue.

Hardware is part of the host-owned `WorldWire` snapshot and save. The snapshot includes the order state, flight
clock, owner, deck coordinates, rotation and public service counters. The first queued order starts the configurable
delivery window. At takeoff, the host puts every queued item into one parcel and reveals them together at impact.
Orders placed after takeoff start the next window.
The raft moves with independent deck coordinates, and the host checks reach, the complete footprint, obstruction,
other equipment and operators before committing a pose. The PC and server snap to their installed supports.
Held items return to their marked delivery spots on disconnect or continue. Earlier saves keep their existing rack
and acquire empty order slots on load.

The host replicates hotbar slot and selection for equipment and the intake crate. Selecting an occupied slot
arms it for placement or physical carrying. A stowed crate is hidden until selected and still uses the existing
deployment throw. Tethered intake tools retain their physical hand and hose interactions.

The second rack enters the existing cooling and contract simulation when its module is mounted. A linked PC runs a
lower-load public service when the contract board is idle. Host-selected prompt strings and impact effects are
cosmetic events. The recurring revenue and subscriber counts are saved independently of effect playback.

`HarbourSim` is plain C# with no Unity objects. It owns a `WorldWire`, which is also the network snapshot and the
save file, plus the `Tuning`. The host steps it at a fixed 20 Hz (`Step(0.05 × speed)`). It is the same algorithm as
`Tools/pacing.py`, and a parity test (`-slaTest=sim`) runs the scripted solo crew through both and compares the beat
timeline.

Per step:
1. **Inlet height** from the active intake item. Latched on the high bracket: `FloatY − 1.05`. On the low bracket:
   −1.75. Floating intake: `Sea − 0.55`. Held: if the holder is in the water or on the ladder below deck,
   `Sea − 0.9` (held under at arm's length); otherwise the hand height. Free: the item's own height. Lying on the
   deck: in the air.
2. **Pump**: submersion `s = Sea − inlet`; flow factor `f = clamp01((s − 0.12)/(0.45 − 0.12))^0.35`; air
   (sputter) below 0.25; prime lost after 1 s below 0.12. The floating intake auto-primes. Cooling =
   (1.4 + 1.4 if the heavy pump is coupled) × f × primed. The starter pump draws from the best intake that is
   connected.
3. **Racks**: only while a contract runs. Per rack: heat 1.0 or 1.4 (overclocked contract) × load. The temperature
   eases (τ 10 s) toward `31 + 30·h + 120·deficit`. Throttle 70→90 °C to 30 %, trip at 95 °C, resume at 60 °C.
   Compute 1.0 or 1.5 × load.
4. **Drain**: litres += `min(H, C) × 45,000 × dt`; `Sea = start − Basin.Drop(litres)` (a per-metre area table,
   integrated at 1 cm). `FloatY` follows `Sea + 0.45` until it reaches 0.25, then hangs there.
5. **Contract**: work += compute·dt; a rush timer counts down; completion pays, adds dogs, sets `SampleSeed` and
   `LastDone`, and raises a `JobDone` event; a failed rush pays nothing and stays on the board.
6. **Items**: held items follow their holder's latest avatar (hand pose from position, yaw, pitch). Free items fall,
   sink (head) or float (float intake, crate), are stopped by the world's colliders (raycasts against the host's own
   colliders), and are pulled back inside their hose length from the reel. A carrier who walks past payout + 0.6 m is
   **yanked**: the item drops and slides back along the hose.
7. **Crane**: slew, luff and hoist move toward the operator's held inputs at fixed rates. The hook is at the jib tip
   minus the hoist. A hooked item follows the hook. Releasing within 1.0 m of the pump pad's couple socket
   **couples** the heavy pump: it snaps and cooling doubles.
8. **Reveals**: flags at fixed drops (float grounded 0.20 m, spit walkable 2.05 m) raise one event each.

`HarbourSim.Apply(player, MAct)` validates every verb against the current state: distance to the target (3 m from the
player's reported position), ownership (only the holder drops), money (atomic: the first BUY wins, the second gets
"ALREADY ORDERED BY <name>"), phase (no buying during the finale). Rejections go back as a `Refused` event to that
player only.

## Network

Topology: one host (listen server), up to three guests, LAN or direct IP over **Telepathy (TCP 7788)**. No relay
and no Steam lobby (a paper design only, see `GAME_DESIGN.md` Slice boundaries). Steam is used only to say who a
player is (auth ticket, persona name, avatar; see [The founder](#the-founder-avatar-voice-identity-badge)). Wire
protocol `sla-11` (Founder outfits, identity, voice and badge scans, raft equipment, jet ski state, raids and salvage inventory). The host's pause menu shows
what a friend types into JOIN (`Hud.LocalAddresses`): up to two IPv4 addresses of interfaces that are up, adapters
with an IPv4 gateway first (Windows can list an unreachable Hyper-V "Default Switch" first), 169.254 skipped. Shown
on screen only; never sent anywhere. The `coop` host checks it and saves `host_pause_invite.png`.

| Message | Direction | Rate | Content |
|---|---|---|---|
| `MHello` | guest → host | once | protocol, name, stable participant id, outfit, Steam claim + auth ticket (empty without Steam) |
| `MWelcome` | host → guest | once | player id or refusal + reason |
| `MRoster` | host → admitted | on join/leave/outfit change | ids, names, colours, present, outfit (sanitised), who they are (`IdKind` + SteamId, host-written) |
| `MLook` | guest → host | on change | my outfit (palette, body, polo, hat id) |
| `MVoice` | both | 25 Hz while transmitting | 40 ms of 16 kHz mu-law; the host relays it, stamping the speaker from the connection |
| `MWorld` | host → admitted | 15 Hz | host time + the whole `WorldWire` (≈1 KB) |
| `MOwn` | guest → host | 30 Hz | own avatar: feet, yaw, pitch, flags (incl. badge out), aim point, expression |
| `MAct` | guest → host | on input; holds at 10 Hz | a verb with target and arguments |
| `MEvent` | host → admitted or one | as needed | cosmetic one-shots (sound, toast, payout, ping) |

Rules:
- **Everything persistent is in `MWorld`.** A late joiner gets an `MWorld` immediately after `MWelcome`, so it
  sees the current sea level, float height, equipment, items, balance and contract on its first frame. `MEvent` only
  carries things it is fine to miss (sounds, toasts).
- **Only admitted connections receive anything** (`Session.SendAdmitted`). **Measured:** `SendToAll` reached a
  wrong-version client in the half second before it was dropped, so the first probe failed; it was fixed and re-run.
- Guests draw remote things 110 ms in the past (`NetClock`, `SnapshotBuffer<T>`, copied from Thalassophobia) and
  interpolate the sea level, items, crane and avatars. Their own avatar is local (no reconciliation: the host trusts
  positions, as all the donors do for co-op).
- A held item is drawn in its holder's hands on every client, from the holder's interpolated avatar (smooth), not
  from the item's snapshot pose.
- **Disconnect while holding**: the host drops the item at the holder's last valid standing position (the last
  avatar sample marked grounded on a walkable surface). A rejoin with the same participant id gets the same player
  slot and colour.
- Host quit: guests return to the title screen with the reason. The host autosaves every 30 s and on quit.

**Measured (`Docs/evidence/probe-net-summary.txt`):** host, guest and a wrong-version client ran as three hidden
batch-mode players over Telepathy on 127.0.0.1 for 14 s. The guest received 167 snapshots, and every (time, sea level)
pair was identical to one the host sent, in falling order. Struct arrays and strings arrived intact in all of them.
The host received the guest's avatar 203 times, all on the 3 m circle it walked. The wrong-version client was
refused with "That harbour runs a different version (sla-0-old here, sla-1 there)." and received no world. 8/8 PASS.

## Players and presence

- **Local player**: first-person `CharacterController` (walk 3.2 m/s, run 5.4, jump 5.15 m/s, gravity 18), mouse
  look, eye height 1.62 m, FOV 74. E approaches the ladder rungs via controller movement. W/S climbs at 2.2 m/s.
  At the top, the controller steps onto the deck and preserves look direction. Space pushes the player away and
  briefly suppresses reattachment. The swimmer tracks a point 0.35 m above the local surface with no dive input.
- **Recovery winch**: HOLD R for 3 s from anywhere: a cable line from the float's winch post reels the player along a
  straight arc back onto the deck (2.5 s), with collisions off. Always available.
- **Remote players**: the founder since 2026-12-03 (next section and `Docs/FOUNDER.md`). The fallback, used only
  if the founder prefab is missing from the build, is the earlier crew silhouette (the forged `Crew` model since 2026-12-02: Torso > Head/ArmL/ArmR,
  LegL/LegR, posed as rest rotation × a swing about the parent's X; greybox boxes as the fallback) with a
  player-coloured hard hat and vest (`SLA_CrewVest`/`SLA_CrewHat` swapped per player), a name tag that always faces the camera, procedural walk/climb/swim poses, the
  head following look pitch, arms forward when holding, and the right arm pointing at the aim point while pointing.
- **Pointing**: F or middle mouse sends `Ping`: a coloured marker at the aimed point for 4 s, seen by everyone.
- **Interaction**: one ray from the eye (2.4 m). The nearest interactable under the crosshair shows a key-cap prompt
  (`E  LATCH ON BRACKET`). Hold actions show a fill ring.

## The founder: avatar, voice, identity, badge

Built 2026-12-03 from `Claude_Founder_Character.md`; the handoff with controls, paths, tests and the how-tos is
`Docs/FOUNDER.md`. In short:

- **Avatar**: `Resources/SLA/Characters/Founder.prefab` (one skinned mesh, 34 joints, 11 blend shapes, at most four
  bones a vertex) posed every frame by `Game/FounderActor.cs`: locomotion from the replicated avatar state, look
  (eyes lead, neck 0.8 / head 0.2 of the turn, chest a quarter), attention (badge 3 > speaker 2 > tool 1, held 1 s,
  released 0.6 s after), blinks from a per-avatar seed, four expression presets, speech on top, the badge pendulum.
  One instance for the avatar's life: outfit and hat changes swap in place.
- **Voice** (`Net/VoiceChat.cs`, `VoiceMeter.cs`, from Thalassophobia): push to talk on V (or open mic / off);
  guests send `MVoice` to the host, which relays it with the speaker stamped from the connection. Each listener's
  jitter buffer feeds a meter that drives that speaker's mouth; the local preview founder is driven by the frames that
  actually went out. `Views.DriveFounder` gives each founder exactly one speech source a frame (`DoubleDriven` counts
  violations; tests assert 0).
- **Outfit**: `Outfit` (palette label, body and polo sRGB, hat id) in the profile, the hello, `MLook` and the roster.
  The host sanitises it (`Wardrobe.Sanitise`: unknown hat → bare head). Shared materials `FND_Skin` / `FND_Polo`
  with a per-renderer property block.
- **Identity** (`Game/Identity.cs`, `Net/SteamService.cs`): the host writes `IdKind` and SteamId into the roster: Steam
  only after `BeginAuthSession` accepts the player's ticket, else the session name. Clients print the card locally
  (`UI/BadgePrinter.cs`, portraits cached per SteamId). Steam app id 480 (Valve's test app) and never initialised
  in an automated run; tests use fixture tickets (`-slaFixtureId`).
- **Badge and clock-in**: HOLD B sets `PFlags.Badge` (blocked while carrying, swimming, climbing, on the crane or
  winch); everyone simulates the card's swing locally. Held 0.35 s at the contract terminal, the client sends
  `Verb.Badge`; the host checks that player's own replicated flag, 3 m from the terminal and a running order, then
  writes `W.Operator` / `W.OperatorName`. A repeat is an event with A = 0; money is untouched.

## Items and hoses

| Item | Carry | In water | Hose |
|---|---|---|---|
| Intake head | one hand, normal speed | floats (foam cap): gulps air at the surface unless latched or held under | reel 1, payout 4→14 m |
| Floating intake | two hands, slow | floats, rides the surface, auto-primes; drifts into the intake sump (`layout.json` `intakePit`, floor −5.2 m) and is kept 0.9 m off the float's hull | reel 2 (installed with the purchase), free-spools to the hose's path length + 0.2 m |
| Crate (delivery) | two hands, slow (normal with two carriers) | lands in the water → becomes the floating intake | — |
| Heavy pump | crane only | sinks | its couple socket meets the pad |

Hose rendering is local and visual on every client: a verlet rope of 24 points between the reel's `HoseOut` socket
and the item's `HoseOut` socket, with length = payout. It is drawn as a tube mesh rebuilt each frame (12 sides),
in the interaction colour's darker shade. The hose **stiffens** with flow (verlet damping and gravity drop as
`Flow` rises) and **shudders** while air is entrained (lateral noise at 9 Hz scaled by the splutter). The hose
length rule itself (yank, hang) is host logic on the item positions; the rope only illustrates it.

Reels: HOLD E on the crank pays out (1.6 m/s up to 14 m); HOLD Q reels in (and drags a free head up toward the reel).

## Machines on the float

Every machine shows its state on itself, so a friend can point at it:

- **Starter pump**: a FLOW dial (needle on the `Gauge` socket, 0-100 %), the primer lever (`Primer` socket, glows when
  unprimed), engine shake scaled by load, audio (below).
- **Racks**: a TEMP dial (30-100 °C, red arc from 70), a status light (white running, amber throttled, red tripped,
  dim idle), fan blades spinning at load, and a small world-space label with the rack's throughput %.
- **Cooling tower**: the top fan spins with the heat dissipated. Normal steam scales with `min(H, C)`. A fully fitted
  public service or a large contract cooling load thickens the plume, drives low mist over the wet outflow, and runs
  the heat shimmer shader above the tower and cabinet. The shader samples the URP opaque texture before the water draw.
  Up to five cosmetic fish bob with the ocean and drift away. These effects read the shared cooling state and run
  locally without changing the simulation. The title backdrop uses the same equipment visibility as a fresh harbour.
- **Terminal**: a green CRT screen on the float. E opens the terminal UI (contracts, shop, samples, crew).
- **Height marks**: painted rings every 0.5 m on the four pilings, with numbers (`0.0` at the original line, then
  `0.5`, `1.0`…), and a bathtub ring on the quay wall from the `SLA/Stylized` shader (wet band, silt, salt line).

## The workboat and crane (as built)

- **Placement**: the forged `Workboat` sits at `layout.json` `workboat.pos` (deck at −1.65 m, yaw 40°, heel −4°). Its
  `Socket_CraneBase`, `Socket_Cradle` and `Socket_Board` land within 2 cm of the layout's crane base, cradle and spit
  end, so nothing is re-aligned at runtime. The transom steps are drawn without a collider; an invisible tread
  (`Stern tread`) carries the walk aboard. The bed has a **hollow** round the hull (`HarbourBuilder.Bed`: bank at
  deck − 0.85, rising 6 m per normalised radius beyond 0.8, never cutting the spit ridge) so the east berm no longer
  runs through the bow.
- **Crane**: the forged `Crane` root sits on `crane.base` with no rotation; `Slew` turns about Y and `Jib` (hinge 3.0 m
  up, `Socket_JibTip` 11.5 m out) luffs about X. `Views.UpdateCrane` poses both as `yaw × luff × rest rotation`, the
  rest rotations read once from the imported nodes (they carry the FBX axis conversion). The slice checks the forged
  `JibTip` against `Layout.JibTip` (`crane_model_tip`, 0.00 m).
- **Hook**: the forged `CraneHook` (origin at the cable, `Socket_Eye` 0.45 m below = `HarbourSim.EyeBelowHook`) has its
  collider stripped: `HarbourSim.GroundY` casts down from 40 m and would find the hook above the load (the pump once
  "sat down" on its own hook 4.6 m over the pad).
- **Console**: a steel post with a yellow lever head at `Layout.CraneControls`, the interaction point; the forged
  crane's own control stand turns with the slew and is decoration.

## Presentation

- **Shader `SLA/Stylized`** (adapted from MokkiWeekend `Stylized.shader` with MoneyBin `Prop.shader`'s shadow and
  depth passes): palette colour × vertex AO, wrapped sun, SH/trilight ambient, GGX highlight, glossy environment,
  rim, fbm grime, SSAO; the drained-harbour marks from globals `_SLA_SeaLevel` and `_SLA_StartLevel` (silt and algae
  below the start line, a wet glossy band just above the water, a pale salt line at the start level); and
  `_Highlight` for the looked-at interactable. **Measured:** `marks_20` shows the salt line and wet band on a piling.
  The silt tint is too faint on cream paint and gets tuned in the art pass.
- **Vertex colours** (the bed): the palette is chosen in sRGB and converted with `Color.linear` before it goes into the
  mesh. The project renders in Linear, and unconverted colours washed mud and sand out to snow-white.
- **HUD panels**: MoneyBin's near-black panel at 84 % (MoneyBin uses 62 % over dark interiors; blended in Linear over
  a bright sky, 62 % read as a pale blue-grey).
- **Post**: Neutral tonemapping, exposure +0.25, contrast 10, saturation 14, white balance +6, bloom 0.3 at 1.1,
  vignette 0.2. SMAA, no TAA (Thalassophobia's visual rule).
- **Finale camera**: each client's own camera rises from its player to look at the `0.0` mark on the nearest piling
  (6 s), holds 3 s, then the result card. Control returns after it.

## UI

IMGUI with MoneyBin's "Lab" primitives (`LabUi` port: procedural rounded panels, nine-slice, tab panel with a clipped
corner, key caps, segment bars, Fira Sans Condensed Bold/ExtraBold), scaled by `Screen.height / 1080`. A hidden
batch-mode window never presents IMGUI, so captures replay the HUD's draw calls onto a uGUI canvas (`HudRecorder`,
the MoneyBin `HudPreview` pattern). The layout and treatment are in `ART_UI_TOOLING.md`.

## Audio

All sounds are synthesised in code at startup (`Synth`: oscillators, filtered noise, envelopes into `AudioClip`s). No
recorded or generated audio assets. Pump: a looped drone whose pitch and roughness follow flow and air. The splutter
is noise bursts gated at 5-9 Hz while air is entrained; the prime catch is a cough plus a rising drone; prime lost is a
falling whine to silence. Also rack fans, tower roar and hiss, crane motor, clank, splash, payout chime, UI clicks,
and a harbour bed of lapping water and distant gulls. 3D sources on the machines (log rolloff, 2-30 m). **Automated
runs are muted** and so cannot be heard by the agent. The pump's pitch, roughness and splutter rate are logged with
every capture frame instead.

## Save and continue

The host saves `WorldWire` (sim state, items, purchases, stats) as JSON to
`%USERPROFILE%/AppData/LocalLow/NewUnityPatch/Sea Level Agreement/harbour.json` every 30 s and on quit. Avatars are
not saved: everyone respawns on the float. "CONTINUE HARBOUR" loads it and hosts. `-slaTest=save` saves, quits, and
restarts with `-slaContinue`, then compares.

## Verification

| Command | What it proves |
|---|---|
| `Tools/sla.sh probe-ocean` | water, sweep, marks, prop through the library (frames + report) |
| `Tools/sla.sh probe-net` | Telepathy between hidden players, snapshot identity, refusal |
| `Tools/sla.sh check-props` | every forged model imports at unit scale, with no rotation and no mirroring; sockets within 1 mm / 0.5°; palette materials; AO; colliders; the sockets `layout.json` requires |
| `Tools/sla.sh test sim` | C# sim against `pacing.py` (beat times within 2 s) |
| `Tools/sla.sh coop` | host + guest + late joiner (joins after the water drop and an upgrade): same sea level, float height, money, contract, items and purchases on every peer |
| `Tools/sla.sh coopfour` | host + 3 guests: roster, avatars, pings, simultaneous purchase (exactly one) |
| `Tools/sla.sh drop` | a guest disconnects while holding the intake: the host drops it at a reachable spot; it rejoins with the same slot |
| `Tools/sla.sh save` | play, save, quit, `-slaContinue`: the 13 saved fields and every item come back identical |
| `Tools/sla.sh first-solo` / `first` | solo / host + guest play to the first intake failure and fix it (solo: pay out, ladder, low bracket; crew: one holds the head under while the other pays out and primes) |
| `Tools/sla.sh slice` | a solo bot (no dev verbs) plays the whole slice to the result card and keeps playing after it: float, second rack, spit walk, crane lift, rush, THE BIG ONE |
| `Tools/sla.sh capture` | the same bot at 1920×1080 into `Captures/latest` (`-slaTour`): arrival, first dry intake, salvage payoff, finale, result, HUD and terminal frames |
| `Tools/sla.sh founder` | host + guest + late joiner, then the guest rejoining from its profile, then a solo run through a scene reload: voice-driven mouth, no double driving, PTT, expressions, blinks, outfit/hat in place, unknown hat, identity, badge present, clock-in (host-validated, repeats, no pay change), wardrobe previews (see `Docs/FOUNDER.md`) |
| `Tools/sla.sh bench [--visible]` | frame times of the busy moment (see Performance) |
| `Tools/ab_sheet.py` | two capture folders side by side (the water A/B: `probe-ocean` vs the same probe with `-slaThalSea`) |

The test driver (`Dev/TestDriver*.cs`) is one partial class per family: `TestDriver.cs` (first, slice), `.Net.cs`
(coop, drop, coopfour, save), `.Bench.cs`, `.Founder.cs`. Its results are static, so a test that leaves to the title
on purpose (a scene reload) carries on in a new driver (`TestDriver.Resumes`). Every role gets its own profile file
(`-slaProfile`) and save file (`-slaSave`): without `-slaSave`, a test that leaves would write the owner's real
save. Every role writes `CHECK`/`RESULT` lines to `<role>-result.txt`;
`Tools/coop.py` launches the roles hidden and muted, pairs their `SYNC` lines by harbour time and prints the summary. A guest's discrete state (contract, flags, items, jobs) must equal the whole state of the host sample just before or just after its harbour time: a job paid between two host samples is not a desync (found 2026-12-02, when a payout at t 247.4 fell between host samples 247.2 and 248.0).
Dev verbs appear only where a test is about the network, the save file or frame time, and are named in the log.

Hidden runs are never the acceptance figure for frame time. Tests do not replace looking at the frames.

## Performance

Budget: 60 fps at 1080p on the reference PC (i7-9700K, GTX 1660, 16 GB) with four players during the finale (two
overclocked racks, steam, both hoses, crane, all avatars). The bench (`Tools/sla.sh bench`) runs the finale with
four players, uncapped (`targetFrameRate -1`, no vsync), and reads `FrameTimingManager` CPU and GPU frame times over
600 frames: median, 95th and 99th percentile. One run uses a visible window (owner-approved) and one is hidden; only
the visible run is the acceptance figure.

As built (`Dev/TestDriver.Bench.cs`, 2026-12-02): solo, staged with named dev verbs (both racks, the heavy pump
coupled, the floating intake out, a rush running, sea 1.5 m down), two views (the deck toward the racks and tower; the
quay over the whole harbour), 15 s each after a 3 s settle, frame time from `unscaledDeltaTime`, CPU/GPU from
`FrameTimingManager`, gen-0 GC count and the five worst frames. **Hidden run (batchmode, 1920×1080, GTX 1660,
i7-9700K), not acceptance, three runs:** 710-870 fps, frame p50 1.1-1.4 ms, p95 1.4-1.7 ms, p99 1.6-2.0 ms, worst
3.5-11 ms (deck) and 9.5-14 ms (quay; CPU 1.1-1.4 ms in that frame: a scheduling stall, not game work), nothing over
33 ms; GPU n/a because batchmode does not present frames; 5-8 gen-0 collections a second at that frame rate (one per
~110-130 frames), heap 3-5 MB. The per-frame renderer lookup behind the
primer lever's glow was cached. The four-player finale and the visible GPU figure are open: they need the owner's
go-ahead for a visible window (`bash Tools/sla.sh bench --visible`).

## Risks

| Risk | State |
|---|---|
| Ocean in a fresh URP project, batch mode | **retired** by probe-ocean |
| Mirror weaver on the trimmed copy, Telepathy between hidden players | **retired** by probe-net |
| Sockets surviving Blender → FBX → Unity with rotation | **retired** by check-props (0.00 mm, 0.00°) plus the reopen/re-export round trip |
| Hose feel (verlet rope + host length rule) | open: greybox first |
| Crane controls readable on keyboard | open: playtest via the tour; fallback is snap-to-pad assist within 1.5 m |
| Late join mid-finale | designed (snapshot-complete); the coop test covers it |
