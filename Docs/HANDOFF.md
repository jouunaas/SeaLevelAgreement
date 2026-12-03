# Sea Level Agreement: handoff

## Raft expansion, 2026-12-03

- The existing monitor’s Shop orders an empty cabinet, server module, table and PC kit. Receive them on the marked
  deck area, use **E** to pick up, **Q** to rotate, **E / left-click** to place, and **G** to return a carried item to
  its delivery spot. Assemble the server in the cabinet and the PC on the table. Use **E** on the PC to link it.
- The monitor’s **Performance** tab shows operating health, cooling, compute, uplink, subscribers and revenue.
  Edit `Assets/StreamingAssets/public_prompts.txt` for prompts and `Assets/SLA/Resources/SLA/post_processing.json`
  for the look. An installed game reads its own `SeaLevelAgreement_Data/StreamingAssets/public_prompts.txt`.
- The dock ladder is centred at the north end beside the relocated low bracket. The gravel spit starts below it.
- The two C# assemblies compiled with Unity’s cached project references. A managed smoke check passed 15 assertions
  for ordering, assembly, placement rules, disconnect recovery and cooling-gated revenue. Blender exported all six
  models. The [prop preview](evidence/datacenter/forged-props.png) was reviewed. The solo and duo pacing traces reached
  the finale. Unity’s batch build exited 198
  with an Editor licensing error. Imported prop checks and the hidden `datacenter`, `slice` and co-op runs remain
  to be verified in a licensed Editor and player.

Previous build, 2026-12-02. A bot played the vertical slice end to end without dev commands (solo). Co-op was
tested by bots through the first failure and its crew fix, and by the network tests below (late join, disconnect,
simultaneous purchase); no bot crew has played the whole slice together. Every automated test below passes.

What has **not** been exercised: real keyboard and mouse input (the bots set the player's input state directly), the
title screen's buttons and the JOIN address field (the bots start from command-line flags), two PCs, sound that anyone
has heard (every run is muted), frame time on a visible window, and a session timed by a person. Nothing has been
reviewed by the owner. The first visible launch is also the first click-through.

## Where the build is and how to run it

- **Build**: `Build\SeaLevelAgreement\SeaLevelAgreement.exe` (Windows x64, about 100 MB, self-contained). Copy the whole
  `Build\SeaLevelAgreement` folder to share it; the game reads nothing from `NewUnityPatch` (a copy elsewhere passes
  the tests, see [Standalone proof](#standalone-proof)).
- **Save file** (solo or host; guests keep none):
  `%USERPROFILE%\AppData\LocalLow\NewUnityPatch\Sea Level Agreement\harbour.json`, written every 30 s, on SAVE AND
  LEAVE and on quit. CONTINUE loads it. The folder name comes from `PlayerSettings.companyName` ("NewUnityPatch", set
  in `ProjectSetup`); change it there before a public release (existing saves would then not be found).
- **Rebuild**: from this folder in Git Bash, `bash Tools/sla.sh build` (about 1.5 minutes). Close the Unity Editor on
  this project and every running copy of the game from `Build\` first.
- **Title screen**:
  - **PLAY SOLO**: a fresh harbour, no network.
  - **HOST CO-OP**: a fresh harbour that friends can join. **CONTINUE**: the host's autosave, also open to friends.
  - **JOIN A FRIEND**: type the host's IP address and press **JOIN**.
  - **YOUR NAME**: what the crew sees over your head. It starts as your Windows user name; change it here.

### Playing with a friend

1. The host presses **HOST CO-OP** (or **CONTINUE**). The pause menu (Esc) shows "FRIENDS JOIN WITH" and the host's
   LAN address(es) and port, for example `192.168.1.20 · PORT 7788`. It lists adapters with a gateway first, so a
   Hyper-V "Default Switch" or VirtualBox adapter is not offered. If the address looks wrong, run `ipconfig` and use
   the IPv4 address of the adapter that has a default gateway.
2. The friend starts the same build, types that address under JOIN A FRIEND and presses **JOIN**. Up to 4 players.
   Friends can join at any time; a late joiner gets the harbour exactly as it is (sea level, purchases, who holds
   what).
3. Same house or LAN: should work as is; allow the game through Windows Firewall when Windows asks (on the host, at
   least). **Untested between two PCs**: every co-op test ran two to four copies on one PC over 127.0.0.1.
4. Over the internet: the host forwards **TCP 7788** on their router to their PC and gives the friend their public IP.
   There is no relay, Steam lobby or invite yet (designed, not built).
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
| Esc / F1 | pause menu (and closes the terminal) / hide the HUD |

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

All run hidden and muted from Git Bash, `bash Tools/sla.sh <name>` (`Tools/coop.py` launches the players). Everything
below ran on the final build (2026-12-02 21:18), one suite: check-props, build, every test, the bench, the standalone
proof (log: `Docs\evidence\m2-m6\suite-2026-12-02.txt`).

| Test | What it proves | Result |
|---|---|---|
| `capture` | the solo bot plays the whole slice at 1920×1080 and saves the frames below | PASS, 41 checks |
| `slice` | the same with no dev verbs: float, second rack, spit walk, crane lift, rush, THE BIG ONE, result card, still playable after | PASS, 41 checks, 185 s at 8× |
| `first-solo` | a new player reaches the first failure and fixes it alone | PASS, 18 checks (also from the standalone copy) |
| `first` | host + guest: the guest sees everything, the crew fix | PASS, 31 checks |
| `coop` | the host sees the intake in the guest's hands; a late joiner after a 0.6 m drop, the float and the second rack sees all of it; paired SYNC lines match | PASS, 29 checks: the host sees the intake 0.52 m from the guest's hip; the late joiner sees the 0.75 m drop, the floating intake, the second rack and the latched head; 76 + 74 paired SYNC lines, 0 mismatches; the host's pause menu shows a LAN address and port 7788 |
| `coopfour` | four players; two guests press BUY on the same item in the same frame: one purchase | PASS, 13 checks (guest3 bought; guest2 was told "ALREADY ORDERED BY GUEST3"; money charged once) |
| `drop` | a guest disconnects while holding the intake: the host drops it where it can be reached; the guest rejoins and regrabs it | PASS, 16 checks (the head lands Resting on the deck; the rejoiner gets the same slot and regrabs it) |
| `save` | play, save, quit, CONTINUE: every saved field and item identical | PASS, 6 checks (13 fields and 4 items identical; also from the standalone copy) |
| `check-props` | every forged model against its contract | PASS, 171/0 |

Dev commands appear only in `coop`, `coopfour`, `drop`, `save` and `bench`, where the test is about the network, the
save file or frame time, and they are named in each log.

One harness fix during the day: `coop` first reported 2 "mismatches" at harbour t 247.47. A job was paid between
two host samples (t 247.20 and 248.00), and the guest's sample was paired with the earlier one. The comparison now
requires the guest's whole state to equal the host sample just before or just after; a planted desync still fails it.
Summaries, reports and key frames: `Docs\evidence\m2-m6\` (`suite-2026-12-02.txt` is the suite's own log).

## Standalone proof

`Build\SeaLevelAgreement` (102 MB, 180 files) was copied outside `NewUnityPatch` (to a temp folder), and `save` and
`first-solo` were run from the copy: both PASS (`Docs\evidence\m2-m6\standalone-proof.txt`). A case-insensitive grep of
every file in the copy finds no `Thalassophobia`, `MoneyBin`, `MokkiWeekend`, `SaunaWeekend` or `BeforeItComesBack`.
It finds `NewUnityPatch` in three places, none of them a path the game reads:

- `app.info` and `globalgamemanagers`: the company name (see the save file above).
- `Telepathy.dll`: the debug record of the locally compiled assembly holds this project's own `Library\Bee` path,
  which includes the Windows user name. Harmless; it only names where the file was compiled.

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

Keepers from the final run are in `Docs\evidence\m2-m6\` (frames, summaries, reports, the suite log).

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

Still to do, with the owner's go-ahead: `bash Tools/sla.sh bench --visible` (a muted window on screen) and a 4-player
version.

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
  synthesiser parameters only.
- **The shared folder names its builder**: `Telepathy.dll`'s debug record contains this PC's project path, Windows
  user name included (see [Standalone proof](#standalone-proof)).
- **Art nits**: the intake head is small in the frame from the float; the hose has small kinks where it bends hard,
  and the slack red hose zig-zags once the sea is far down (visible in `finale_mark.png`).
  (The white stripe across the crane post is the old-waterline salt mark: the crane stood in the sea up to there.)
- Not built (paper only): stages 3-5, gamepad, voice chat, character customisation, more than one save slot.

## Tooling notes updated in the parent folder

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
