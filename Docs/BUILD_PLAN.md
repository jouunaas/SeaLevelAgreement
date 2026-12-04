# Sea Level Agreement: build plan and provenance

Living document. The order is riskiest first. Each milestone has acceptance checks that a command can show. The
**cut line**: the whole loop must be playable in greybox, on the real ocean, on two peers, before any further art
polish (custom shader tuning, set dressing, more props).

## Milestones

| # | Milestone | Acceptance (command → what must be true) | State |
|---|---|---|---|
| M0 | **Compatibility probes** | `sla.sh build` (0 errors); `probe-ocean` (FFT readback, frames through the −4 m sweep, prop from the library, marks); `probe-net` 8/8; `check-props` 12/12 with a reopen/re-export round trip | **done 2026-12-02** (`Docs/evidence/`) |
| M1 | **Greybox loop, solo** | `sla.sh test sim`: C# sim beats within 2 s of `pacing.py`. `sla.sh capture`: a scripted solo crew on the real ocean grabs the intake, latches, primes, accepts, earns, and reaches the **first intake failure** (splutter, flow drop, throttle, prime lost), with frames and pump parameters logged | **done 2026-12-02**: `test sim solo|duo` PASS; `first-solo` PASS through the failure and the solo fix (pay out, ladder, low bracket, re-prime, draining again). Scripted in `-slaTest=first` (TestDriver), not `capture`. Evidence `Docs/evidence/m1-m2/` |
| M2 | **Two peers** (cut line) | `sla.sh coop`: host + guest + late joiner agree on sea level, float height, money, contract, items, rack temps; the guest holds the intake and the host sees it in their hands; the late joiner (after the drop and the first upgrade) matches. `sla.sh drop`: the dropped intake lands somewhere reachable, and the rejoiner gets the same slot | **done 2026-12-02**: `first` PASS on two instances (the crew fix: guest pays out and primes, host holds the head under on the ladder, then latches it low). `coop` PASS: the host sees the guest's held intake 0.52 m from the guest's hip; the late joiner (after the float, the second rack and a 0.6 m drop) sees all of it; 76 + 74 paired SYNC lines, 0 mismatches (the comparison accepts the host sample just before or after an event). `drop` PASS: the head lands Resting on the deck, the rejoiner gets the same slot and regrabs it. Evidence `Docs/evidence/m2-m6/` |
| M3 | **The whole slice** | the tour reaches the result card: float intake bought and deployed, second rack or rush, spit walkable, crane lifts the heavy pump onto the pad, THE BIG ONE, finale camera, result, still playable after. `coopfour` (one purchase from two simultaneous BUYs), `test save` (identical continue) | **done 2026-12-02**: `slice` PASS with no dev verbs (float, second rack, spit walk, crane lift with the forged crane, rush paid, THE BIG ONE done at harbour t ≈ 1200 s / sea −3.73 m, result card, still playable after). `coopfour` PASS (guest3 bought, guest2 told "ALREADY ORDERED BY GUEST3"). `save` PASS (13 fields and 4 items identical) |
| M4 | **Art and feel** | hero set forged and passing `check-props`; harbour terrain with marks; steam, fans, gauges, lamps; synthesised audio; Lab HUD and terminal; dog samples. Captures reviewed beside MoneyBin's HUD frame and the water baselines | **done (agent-reviewed) 2026-12-02**: 15 forged models, `check-props` 171/0, all in the game (workboat, crane, hook and crew swapped in from greybox). Fixed from the review: bed colours (sRGB → linear), HUD panel opacity vs MoneyBin's frame, the berm through the boat, the drowned deck, dog accessories, toasts. Water A/B against Thalassophobia's sea in `Docs/evidence/m4/water_ab.png`. Not owner-reviewed |
| M5 | **Performance and defects** | `sla.sh bench` on a visible window (owner-approved): median and 95th-percentile CPU/GPU frame time at 1080p, 4 players, the finale; the worst frame identified and fixed; defects listed | **part 2026-12-02**: the bench exists (`sla.sh bench [--visible]`, FrameTimingManager, uncapped). Hidden run only (not acceptance, CPU-side: GPU reads n/a in batchmode): CPU p50 1.1-1.4 ms, p95 1.4-1.7 ms, worst 14 ms, at 1080p, solo (three runs). A runaway found and fixed (a guest whose host quit rejoined forever, 4.7 GB). Defects listed in `Docs/HANDOFF.md`. **Open: the visible, owner-approved run** |
| M7 | **The founder** (`Claude_Founder_Character.md`) | `sla.sh check-props` (founder rig vs manifest, hats); `sla.sh founder`: voice-driven mouth with no double driving, gaze/blinks/expressions replicated, outfit and hat swapped in place, late join + rejoin + scene change keep it, badge presented and clocked in (host-validated), wardrobe preview | see `Docs/FOUNDER.md` |
| M6 | **Delivery** | build copied outside `NewUnityPatch` runs (no sibling paths in the build: grep); `Docs/HANDOFF.md`; `AGENTS.md`; parent `TOOL_GUIDE.md` / `TOOL_CATALOG.md` updated and `py -3.11 Tooling/update_inventory.py` run | **done 2026-12-02**: see `Docs/HANDOFF.md` (standalone proof, how to play) |

### Risk order inside M1-M3

The laptop opening is covered by `sla.sh startup`, which exercises the first order, table placement, failure and
cancellation, manual payment, the upgrade unlock on the same raft, ladder step-off, jump release, and swimming in a hidden player.
`sla.sh startup-coop` runs the same opening with a guest who joins by address and port during the laptop tutorial.
`Tools/pacing.py --startup` reports the opening
budget and the manual work needed for automation.

Jet ski verification covers underwater delivery, boarding authority, acceleration, lateral drift, raft and extension
collision, dismount, save recovery and recall. Boarding reach, camera feel and the wake still need a Unity playtest.

Raid verification covers unlock timing, chance rolls, approach, damage, bandages, rifle loot, both repair puzzles,
material costs, and recovery from a save. The Unity playtest still needs to check live combat and repair input.

1. Host item physics and the hose length rule (yank, hang): greybox first, tuned in the tour.
2. Held-item presentation across peers (in hands, not snapshot-lagged).
3. Crane on the keyboard (slew A/D, reach W/S, hoist R/F). Fallback: a snap-to-pad assist within 1.5 m.
4. Late join after the float grounds and the floating intake exists (snapshot completeness).
5. Steam, outflow mist and heat shimmer with 4 avatars and 2 hoses in the finale (perf).

## Reuse ledger

The offshore swell extends this project's ocean shader and CPU surface query. The raft uses its existing deck
colliders and the pencil HUD draws its own outlines and item icons through the existing HUD recorder.
The startup playthrough accepts `-slaSeaFrames` to capture a fixed-camera wave sequence and check deck-relative footing.

The offshore water uses the owner's licensed Stylized Water 3 Arcade Ocean material and the raft's existing swell
math. The owner supplied three animated fish and one shark FBX in Animated Fish Bundle. The installed assets and
the configured offshore material are included in the private repository. See the handoff for checkout and verification.

The raft data centre expansion uses the existing forge library and palette, delivery crate, raft cooling simulation,
monitor and snapshot transport. The expansion models and placement shader were authored here. No new donor files
were reused.

Every file brought in from a sibling project, with what it depends on, what was done to it and how it was verified.
The donors themselves are untouched. Paths: `NUP` = `C:\Users\Jonas\Desktop\1projektit\NewUnityPatch`.

| Source (NUP\…) | Destination (SeaLevelAgreement\…) | Depends on | Reuse / adapt / rebuild | Verified by |
|---|---|---|---|---|
| `Thalassophobia\Assets\Thal\Shaders\OceanSurface.shader` | `Assets\SLA\Shaders\OceanSurface.shader` | ThalWater.hlsl, OceanFFT, depth + opaque textures, globals set by `Look` | adapt: renamed `SLA/OceanSurface`, provenance header | probe-ocean frames |
| `…\Thal\Shaders\ThalWater.hlsl` | `Assets\SLA\Shaders\ThalWater.hlsl` | — | reuse unchanged | probe-ocean |
| `…\Thal\Shaders\Sky.shader` | `Assets\SLA\Shaders\Sky.shader` | — | adapt: renamed `SLA/Sky`; material values re-made in `ProjectSetup` | probe-ocean frames |
| `…\Thal\Resources\Thal\OceanFFT.compute` | `Assets\SLA\Resources\SLA\OceanFFT.compute` | compute shaders (D3D11) | reuse | `CHECK PASS ocean_fft` |
| `…\Thal\Scripts\Runtime\Water\Ocean.cs`, `OceanSimulation.cs`, `WaterDisturbances.cs` | `Assets\SLA\Scripts\Runtime\Water\` | URP camera callbacks | adapt: namespace, Resources path, `Ocean.Clock` + `ForceGerstner` hooks, WaterFX removed | probe-ocean |
| `…\Thal\Scripts\Runtime\Net\SnapshotBuffer.cs` | `Assets\SLA\Scripts\Runtime\Net\NetClock.cs` | — | reuse (namespace) | probe-net |
| `…\Thal\Scripts\Runtime\Net\Session.cs` (patterns) | `Assets\SLA\Scripts\Runtime\Net\Session.cs` | Mirror, Telepathy | rebuild: hello/welcome/refuse, participant ids, host-registered client handlers, admitted-only sends | probe-net 8/8 |
| `…\Thal\Scripts\Editor\ProjectSetup.cs` (URP-asset-in-code pattern) | `Assets\SLA\Scripts\Editor\ProjectSetup.cs` | URP 17.5 | rebuild | `sla.sh build` |
| `MokkiWeekend\Assets\Mirror\` (trimmed) + Thal `Assets\Mirror\version.txt` | `Assets\Mirror\` | Mono.Cecil (weaver) | reuse (Core, Components, Editor, Plugins/Mono.Cecil, Transports/Telepathy; Core identical to Thalassophobia's) | builds; probe-net |
| `MokkiWeekend\Packages\manifest.json` | `Packages\manifest.json` | — | adapt (URP 17.5.0, ugui, modules) | builds |
| `MokkiWeekend\Assets\Mokki\Shaders\Stylized.shader` + `MoneyBin\Assets\MoneyBin\Shaders\Prop.shader` (passes) | `Assets\SLA\Shaders\Stylized.shader` | URP Lighting.hlsl | adapt: vertex AO, grime, drained marks, highlight | probe-ocean `prop_closeup_10`, `marks_20` |
| `MoneyBin\Assets\MoneyBin\Resources\MoneyBin\FiraCondBold.ttf`, `FiraCondExtraBold.ttf`, `Licenses\FiraSans-OFL.txt` | `Assets\SLA\Resources\SLA\Fonts\`, `Licenses\` | — | reuse (SIL OFL) | imported |
| `MoneyBin\Assets\MoneyBin\Scripts\Runtime\Lab\LabUi.cs`, `LabHud.cs`, `HudPreview.cs` | `Assets\SLA\Scripts\Runtime\UI\` | fonts, IMGUI, uGUI | adapt: SLA layout, terminal, recorder | M4 HUD frames vs MoneyBin baseline |
| `MoneyBin\Assets\MoneyBin\Scripts\Runtime\Capture.cs:384-410` (`RenderOffscreen`) | `Assets\SLA\Scripts\Runtime\Core\Capture.cs` | URP render requests | adapt | probe frames carry post ("tonemapping Neutral") |
| `MoneyBin\Tools\run_hidden_capture.py` | `Tools\run_hidden.py` | Python 3.11 (Windows) | reuse | every hidden run |
| `MoneyBin\Tools\contact_sheet.py` | `Tools\contact_sheet.py` | Pillow | reuse | capture sheets |
| `MoneyBin\Tools\coop_hidden.sh` (pattern) | `Tools\coop.py` | run_hidden.py | rebuild | probe-net |
| `BeforeItComesBack\Tools\Forge\forge_b_lib.py` | `Tools\PropForge\sla_forge.py` | Blender 5.1 | adapt: sockets with rotation, `COL_*` colliders, AO, box UVs, hose, sources, `.forge.json`, normals by construction | check-props 12/12 + round trip |
| `Thalassophobia\Tools\PropForge\forge_tools.py` (`spline`, `hose`), `forge_cellar.py` (`world_uvs`) | `Tools\PropForge\sla_forge.py` | — | adapt | forge previews |
| `MoneyBin\CharacterWork\kit\props_build.py` (`bake_ao`) | `Tools\PropForge\sla_forge.py` (`bake_ao`) | Blender BVHTree | adapt: whole-prop, one BVH | AO present in Unity (check-props) |
| `MokkiWeekend\Assets\Sauna\...\SaunaDemo.LookPlay.cs` (cursor focus policy, look-dot + point) | `Assets\SLA\Scripts\Runtime\Game\` | — | pattern only (rebuild) | M2 |
| `MokkiWeekend\...\DemoVoice.cs` (voice mouths) | — | — | **not used** (paper design) | — |
| `MokkiWeekend\CharacterWork\Creator\py\head_rig.py` (geodesic jaw share, auto weights + nearest-joint fill), `char_export.py` (FBX settings), `head_jawcheck`/`head_lidcheck`/`body_bendcheck` (review idea) | `Tools\CharacterForge\founder_lib.py`, `forge_founder.py`, `founder_review.py` | Blender 5.1, numpy | adapt (2026-12-03): jaw share fades towards the neck; eyes, lids, tooth, tongue, cavity built for the owner's Tripo mesh; garment weights carried into limbs; neck tucked into the collar | `check-props` founder lines (bones within 1 mm of the manifest; measured 0.01 mm); review sheets; `founder` frames |
| `MokkiWeekend\Assets\Characters\Cast\Editor\CastSetup.cs` | `Assets\SLA\Scripts\Editor\CharacterImport.cs` | ModelImporter | adapt: same settings + FND materials (two-sided), prefab, manifest check | `check-props` |
| `MokkiWeekend\Assets\Characters\Cast\Runtime\CastActor.cs` (look, saccades, blinks, speech shaping numbers) | `Assets\SLA\Scripts\Runtime\Game\FounderActor.cs` | — | pattern + numbers (rebuilt for this rig; the neck carries 0.8 of a head turn) | `founder` checks and frames |
| `Thalassophobia\Assets\Thal\Scripts\Runtime\Net\VoiceChat.cs`, `VoiceMeter.cs` | `Assets\SLA\Scripts\Runtime\Net\` | Mirror messages, Microphone | adapt: V push to talk, SLA ids, no radio filters, meter sample rate, main-thread meter fallback, speech fixture, per-peer mute | `founder` voice checks (fixture sound through the real path) |
| `Thalassophobia\Assets\Thal\Scripts\Runtime\Net\SteamService.cs` + `Thalassophobia\Assets\com.rlabrecque.steamworks.net\` (2025.164.1) | `Assets\SLA\Scripts\Runtime\Net\SteamService.cs`, `Assets\com.rlabrecque.steamworks.net\` | Steam client at run time | adapt: auth tickets, persona names, avatars only; dev app id 480 (Valve's public test app); off in automated runs | builds; **live Steam not run** |
| MoneyBin `HudPreview.cs` (as `HudRecorder`) + `Capture.RenderOffscreen`; SLA's own `DogStudio` stage | `Assets\SLA\Scripts\Runtime\UI\BadgePrinter.cs`, `WardrobePanel.cs` | uGUI, URP render requests | rebuilt on the pattern | `founder` card and wardrobe frames |
| MoneyBin `props_build.py` AO and BIC's forge lib (via `sla_forge.py`) | `Tools\PropForge\forge_hat_beanie.py`, `forge_hat_cap.py`, `hat_fit.py` | Blender 5.1, `ArtSource\Blender\Founder.blend` | new on the pipeline: crowns fitted to the founder's head, built in Hat-joint space | `check-props` (fit lines), hat sheets, lineup frame |

The owner's `Founder_Character.fbx` (their own Tripo export) is an input, not a donor file: read, never written.

Not copied, by rule: credentials, Steam ids or app ids (the Steam layer uses only Valve's public test id 480), local secret files, virtual environments, cached vendor
dependencies, `Library/`, the CRACK reference images, MoneyBin's 684 MB gameplay video.

Added in the build (2026-12-02): `Tools/ab_sheet.py` (new), `Dev/TestDriver.Net.cs` and `.Bench.cs` (new),
`-slaThalSea` (Thalassophobia's sea settings for A/B, values read from `Thalassophobia\Assets\Thal\Resources\Thal\OceanSurface.mat`
and the `OceanSimulation` defaults this copy kept).

New in this project: `Tools/pacing.py`, `tuning.json`, `layout.json`, `HarbourSim` and the rest of `Sim`, `Game`,
`UI` and `Audio`, `ProbeOcean`, `ProbeNet`, `PropPipeline`, `forge_*.py`, `coop.py`.

## Working rules (from the owner's instructions and the parent `TOOL_GUIDE.md`)

- All new work stays in `SeaLevelAgreement/`; donor projects are read-only.
- One Unity per project; no batch Unity while an Editor has this project open (`Temp/UnityLockfile`).
- Agent-launched runs are hidden, muted, never focused, and kill only their own processes.
- No AI-made textures or audio; reference images are direction only, never traced or shipped.
- No commits unless the owner asks. No Steam credentials, ever.
