# Donor survey (2026-12-02)

Read-only survey of the sibling projects that feed Sea Level Agreement. Nothing in a donor was modified or launched.
`NUP` = `C:\Users\Jonas\Desktop\1projektit\NewUnityPatch`. Line counts from `wc -l` on 2026-12-02.
The decisions taken from this survey are in [BUILD_PLAN.md](BUILD_PLAN.md) (reuse ledger) and
[TECHNICAL_DESIGN.md](TECHNICAL_DESIGN.md).

Machine: i7-9700K, GTX 1660 (6 GB), 32 GB, Windows 10 Pro 19045. Unity 6000.5.3f1 (only editor installed, Windows
standalone support present). Blender 5.1.2 (`E:\SteamLibrary\steamapps\common\Blender\blender.exe --version`; the `5.2`
folder holds only `python` + `scripts`, stale). Python 3.11 with numpy 2.4.6 + Pillow 12.3.0. .NET 9. No ffmpeg on PATH.

Concurrency at survey time: another session was running `MoneyBin.Editor.BinSetup.Build` in batch mode (PID 9728), so
MoneyBin was read only and never launched from here.

## Thalassophobia: the ocean (visual + technical foundation)

Unity 6000.5.3f1, URP 17.5.0, linear, D3D11 forced (`Editor/ProjectSetup.cs:149`). The sea is a GPU FFT ocean
(3 JONSWAP cascades, 250 / 37 / 7.3 m tiles, 256²) with a Gerstner fallback, drawn as one camera-centred LOD ring grid
(0.5 m cells to 48 m, doubling out to 2500 m, snapped to 16 m) via `Graphics.RenderMesh` in `beginCameraRendering`.
No scene serialises an Ocean: `ThalGame.BuildEnvironment` (ThalGame.cs:187-230) adds it at runtime.

| File (under `NUP\Thalassophobia\`) | Lines | Role |
|---|---|---|
| `Assets/Thal/Shaders/OceanSurface.shader` | 310 | `Thal/OceanSurface`, one forward pass, Queue Transparent-10, Cull Off, ZWrite On, no depth/shadow pass |
| `Assets/Thal/Shaders/ThalWater.hlsl` | 410 | Gerstner, FFT sampling, disturbances, caustics, fog maths |
| `Assets/Thal/Resources/Thal/OceanFFT.compute` | 209 | FFT kernels (`Resources.Load("Thal/OceanFFT")`) |
| `Assets/Thal/Scripts/Runtime/Water/Ocean.cs` | 247 | controller, grid mesh, globals, CPU height (`HeightAt`, `Displacement`) |
| `Assets/Thal/Scripts/Runtime/Water/OceanSimulation.cs` | 213 | FFT driver + async readback (CPU sample ~2 frames late, cascades 0-1 only) |
| `Assets/Thal/Scripts/Runtime/Water/WaterDisturbances.cs` | 229 | rings / mounds (12-97); `WaterFX` 104-228 optional |
| `Assets/Thal/Shaders/Sky.shader` + `Resources/Thal/Sky.mat` | 183 + 47 | skybox; ocean reflection + ambient come from it |
| `Assets/Thal/Resources/Thal/OceanSurface.mat` | 43 | tuned material |
| `Assets/Thal/Resources/Thal/AboveWater.asset` | 185 | post volume (exposure 0.3, contrast 8, sat 10, bloom 1.1/0.25, vignette .18; tonemapping forced Neutral at runtime) |

Cut for a dock-height camera: `Presentation/UnderwaterPresentation.cs` (465), `UnderwaterRenderFeature.cs` (165),
`Shaders/UnderwaterOptics.shader` (465), `WaterlineGuard.cs` (104), `Environment/*` (~720).

Shader needs: depth texture (refraction, thickness, contact foam, SSR), opaque texture (refraction, SSR), skybox
reflection (`defaultReflectionMode = Skybox` + `DynamicGI.UpdateEnvironment()`), in-shader SSR (28 + 4 steps, < 160 m).
Keywords: fog, main-light shadows (cascade/screen), soft shadows.

Tuned material: Shallow (0.03, 0.62, 0.56), Deep (0.006, 0.13, 0.20), Refraction 0.04, Smoothness 0.94, SunSpecular 3,
Foam (0.75, 0.85, 0.85), FoamBias 0.82, FoamAmount 1.6, SSS 1.4, SSR 1.

Globals: `_ThalWaveA/B[4]`, `_ThalWaveCount`, `_ThalSeaLevel`, `_ThalOceanTime`, `_ThalWaterRegion` (**zero = every
pixel discarded**), FFT textures from `OceanSimulation`, `_ThalWind`, `_ThalDisturb*`; and from
`UnderwaterPresentation` (needs a stub): `_ThalUnderwater`=0, `_ThalNearSurface`=0, `_ThalWaterExtinction`
(OpenWater 0.0969, 0.0237, 0.0172: **zero = no absorption, see-through water**), `_ThalCausticIntensity` 1.1,
`_ThalCausticScale` 1.6, `_ThalSunDir` = -sun.forward; `_ThalOvercast` (weather); hull mask globals optional.

Sea defaults: wind 2.4 m/s @20°, fetch 60 km, spread .35, gamma 3.3, swell 5.5 m/s @-15° amount .15, choppiness .6,
seed 7. Gerstner fallback 38 m/.42, 21/.22, 9.5/.08, 4.2/.03. Settings changes are detected by a per-frame
`JsonUtility.ToJson` compare (allocates) and rebuild the spectrum.

Lighting: sun Euler(62,135,0) intensity 1.6 colour (1,.96,.9); fog exp (0.62,0.72,0.80) density .0009; trilight ambient
sky (.55,.66,.80) equator (.42,.48,.52) ground (.18,.17,.15).

URP (`Assets/Thal/Settings/URP.asset`): depth + opaque texture on, HDR, MSAA off, shadows 2048 / 2 cascades (0.25) / 70 m
soft. Renderer `Resources/Thal/Renderer.asset`: forward, copy depth After Transparents (risk: the ocean samples depth
during transparents), SSAO, UnderwaterOptics, VolumetricLights, FaceAfterSSAO.
`docs/agents/VISUAL_RULES.md`: SMAA not TAA; never write asset materials at runtime; A/B captures.

## MoneyBin: the UI (CRACK reference treatment)

References: `NUP\MoneyBin\ArtSource\Paint\references\crack_1..5.png` (git-ignored screenshots of the commercial game
CRACK: work-order panel with clipped corner, wall monitor, lobby console, white-on-dark settings screen) and
`NUP\MoneyBin\CharacterWork\crackgameplay.mp4` (684 MB, not analysed). `CharacterWork/MoneyBin_Rework_Brief.md:45-46`
lists the UI asks (tool strip, short prompt at the aimed handle, PC shop with price/effect/delivery bay).
`Tools/PropPaint/README.md`: take colours and technique, never logos, lettering or layouts. No crack-named folders exist
elsewhere under NUP. These pictures are referenced by path only and are never copied into this project.

Implementation: the "Lab" style, IMGUI only (`Assets/MoneyBin/Scripts/Runtime/Lab/`):
`LabUi.cs` (249, primitives), `LabHud.cs` (276, layout), `LabShop.cs` (382, economy/orders/green CRT terminal),
`LabBoot.cs` (409, pause/co-op menus), `HudPreview.cs` (101, IMGUI replayed onto uGUI for hidden captures),
`Capture.cs:384-410` `RenderOffscreen` (URP render request + manual VolumeManager update).
Fonts: `Resources/MoneyBin/FiraCondBold.ttf`, `FiraCondExtraBold.ttf` (SIL OFL, `Licenses/FiraSans-OFL.txt`).
Palette: White F7F7F2, Dim 60 %, PanelBg 050809 @62 %, Line 90 %, Gold FFD14D, Green 6BFF80, Red FF4D52,
Blue 389EFF; terminal ScreenBg 0A2917, ScreenPanel 0F3D1F @92 %, ScreenLine 73FF73, ScreenText E0FFDB.
Panels: procedural 64 px rounded (r 12, outline 2.6 px), hand nine-slice, "tab" variant with the top-right corner cut.
HUD layout: work order top-left 420×168; BALANCE top centre (count-up 0.55 s ease-out, green/red, pop 2.6 s);
tip slide-in 0.3 s; hotbar bottom-left; key-cap prompts bottom centre; tool panel bottom-right 360×118; dot crosshair.
Baseline frame: `NUP\MoneyBin\Captures\preview\preview_01_mine_hud.png` (1600×900).
Hidden runs: `Tools/run_hidden_capture.py` (SW_HIDE + CREATE_NO_WINDOW + no crash dialogs) with
`-batchmode -binOffscreen -binMute -binNoSteam`; co-op `Tools/coop_hidden.sh` (host, guest, late joiner; marker files;
`<role>-result.txt`, "COOP: PASS/FAIL").

## Multiplayer: who supplies the backbone

All three donors vendor **Mirror 96.11.3** and use it **message-only** (no NetworkIdentity, SyncVar or spawning).

- Thalassophobia `Assets/Thal/Scripts/Runtime/Net/Session.cs` (1316): NetworkManager subclass, protocol string with
  refusal, host owns the world, each player owns their avatar (~30 Hz `TOwn`), `TWorld` snapshots, `NetClock` +
  `SnapshotBuffer<T>` (`SnapshotBuffer.cs`, 82) drawing remote state 110 ms in the past, stable participant id restores a
  slot on rejoin, carried items dropped at the last valid position on disconnect, Telepathy (LAN 7777) or FizzySteamworks.
  Tests: `Tools/thal.sh coop` (4 processes), `coopdrop`. Uses Input System 1.19.
- MoneyBin `Net/Session.cs` (677) + `MineNet.cs`, `Messages.cs` (`Args`), latency simulation, hidden 3-process co-op.
- MokkiWeekend `Assets/Sauna/Networking/SaunaNet.cs` (916): turn-based rule views as JSON over Telepathy 7790; presence
  relay (look yaw/pitch ~10 Hz), voice-driven mouths (`DemoVoice.cs` 261, raw PCM16), emote wheel (F), look-dot +
  click (`SaunaDemo.LookPlay.cs` 219) with the cursor focus policy (lock only when focused, ALT/TAB frees, 0.3 s
  click-through guard), protocol refusal with a reason, legacy Input Manager. No transform/physics sync, no reconnect,
  no disconnect test. `-saunaOffscreen/-saunaMute` were removed 2026-11-23 (commit 8da683d).

## Blender prop tooling

| Donor | Output | Sockets / hierarchy | Notes |
|---|---|---|---|
| Thalassophobia `Tools/PropForge/` (forge_props 432, forge_cellar 626, forge_tools 527, forge_contract 247) | one joined FBX per prop (`bake_space_transform`) | none | realistic 2-8 mm bevels; `world_uvs`; `--install` writes into Thal |
| MoneyBin `CharacterWork/kit/props_build.py` (595) / `machine_build.py` (427) | PRP1 `.bytes` + runtime `PropLib` | none, flattened | toy bevels (18 % of min size), per-vertex ray-cast AO `bake_ao`; `Prop.shader` (461) palette × AO + fbm grime |
| MokkiWeekend `Tools/PropForge/mk_lib.py` (426) | **MKM2** `.bytes` (docs say MKM1) | none | axis (x, z, y) + flipped winding, unlike others |
| BeforeItComesBack `Tools/Forge/forge_b_lib.py` (534) | FBX with hierarchy + EMPTY nodes, `<Name>.materials.json` | **yes**: part origin = pivot, empties survive | `flush_exports()` (:397) hand-converts to Y-up (`G_YUP`, :389), asserts zero rotation/unit scale |

Chosen: BIC's library as the base (only donor keeping pivots and sockets through FBX), extended for rotated socket
empties, `COL_*` collider proxies and vertex AO (MoneyBin `bake_ao`), with Thalassophobia's `spline`/`hose` helpers.
No donor generates simplified colliders.
