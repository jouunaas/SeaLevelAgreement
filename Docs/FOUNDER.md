# The founder: handoff

State on 2026-12-03. The owner's Tripo mesh (`Founder_Character.fbx`, project root, never modified) is now every
player's avatar: rigged, with a face, a voice-driven mouth, gaze, blinks, four expressions, colours, hats, a
replicated badge that clocks you in at the terminal, and a wardrobe on the title screen and in the pause menu.
Brief: `Claude_Founder_Character.md`. Test results: [Tests](#tests-and-what-they-used).

## Controls

| Input | Action |
|---|---|
| HOLD B | hold your badge out: your crew sees the card face-out in your hand, and you see it at the bottom of the screen. Held 0.35 s at the contract terminal: clock in as the order's operator |
| 1 / 2 / 3 / 4 | expression: deadpan / pleased / suspicious / panic (your crew sees it; you can talk while squinting) |
| V (hold) | push to talk (the default). Esc → VOICE: open mic, or mic off |
| Esc | pause menu with the wardrobe (palette, body, polo, hat, expression) and VOICE (mic mode, crew volume, mute per crewmate: a muted crewmate is neither heard nor seen talking) |
| E at the terminal | the CONTRACTS screen shows the running order's operator, or "NO OPERATOR · HOLD B AT THE READER" |
| Title screen | the same wardrobe beside the main panel, with a live preview (drag to turn, scroll to zoom) |

## Where things are

| What | Path |
|---|---|
| Owner's source mesh (input only) | `Founder_Character.fbx` |
| Rig + face forge (headless Blender) | `Tools/CharacterForge/forge_founder.py`, `founder_lib.py`; review renders `founder_review.py` + `founder_sheet.py` |
| Rig and sources (Blender) | `ArtSource/Blender/Founder.blend`, `Hat_Beanie.blend`, `Hat_Cap.blend`: written by the forges. The forge overwrites `Founder.blend` on every run: edit a copy, and send it to the game with `Tools/CharacterForge/export_founder.py` (see [Editing by hand](#editing-the-character-by-hand-or-with-an-agent)) |
| Game character | `Assets/SLA/Art/Characters/Founder.fbx` + `.rig.json` + `.materials.json`; prefab `Assets/SLA/Resources/SLA/Characters/Founder.prefab` (made by `Editor/CharacterImport.cs`); materials `Assets/SLA/Art/Materials/FND_*.mat` |
| Hats | `Tools/PropForge/forge_hat_beanie.py`, `forge_hat_cap.py`, fitting helper `hat_fit.py` → `Assets/SLA/Art/Models/Hat_*.fbx`; icons `Assets/SLA/Resources/SLA/Characters/Icons/{none,beanie,cap}.png` |
| Catalog (palettes, swatches, hats with fit) | `Assets/SLA/Resources/SLA/Characters/wardrobe.json`, read by `Game/Wardrobe.cs` |
| Runtime posing (all layers) | `Game/FounderActor.cs` |
| Who drives which avatar | `Game/Views.cs` (`DriveFounder`, `Attention`, `Card`) |
| Voice | `Net/VoiceChat.cs`, `Net/VoiceMeter.cs` (host relay in `Net/Session.cs`) |
| Identity (who is on the badge) | `Game/Identity.cs`, `Net/SteamService.cs`, `Assets/com.rlabrecque.steamworks.net/` |
| Card printing | `UI/BadgePrinter.cs` |
| Wardrobe UI, first-person card, operator line | `UI/WardrobePanel.cs`, `UI/Hud.cs` (`MyBadge`, `WorkOrder`) |
| Clock-in rule (host) | `Sim/HarbourSim.cs` `case Verb.Badge` |
| Tests | `Dev/TestDriver.Founder.cs`, `Tools/coop.py founder` |
| Kept frames | `Docs/evidence/founder/` |

## Reused, and what changed

| Donor (NUP\…) | Here | Adaptation |
|---|---|---|
| `MokkiWeekend\CharacterWork\Creator\py\head_rig.py` (geodesic jaw share, rig helpers), `char_export.py` (FBX settings), `head_jawcheck` / `head_lidcheck` / `body_bendcheck` (review idea) | `Tools/CharacterForge/` | jaw share also fades out towards the neck (the bean has no chin line); eyes, lids, tooth, tongue and the mouth cavity built for this mesh; garments carry the limb weights inside them (`transfer_inside`); neck tucked into the collar |
| `MokkiWeekend\Assets\Characters\Cast\Editor\CastSetup.cs` | `Editor/CharacterImport.cs` | same import settings; adds FND materials on `SLA/Character` (since 2026-12-03, values from `Game/FounderLook.cs`; two-sided: the export has single-sided garment edges), the prefab, and a check against the forge's manifest |
| `MokkiWeekend\Assets\Characters\Cast\Runtime\CastActor.cs` | `Game/FounderActor.cs` | its look numbers (eyes lead, head follows, chest a quarter), saccades, blink timing and speech-to-jaw shaping; new: the neck takes 0.8 of the head turn (the collar follows the neck), layered locomotion / hands / face / badge for this rig, expression presets, attention with hold and release |
| `Thalassophobia\Assets\Thal\Scripts\Runtime\Net\VoiceChat.cs`, `VoiceMeter.cs` | `Net/VoiceChat.cs`, `Net/VoiceMeter.cs` | legacy Input (V), SLA ids, no radio/underwater filters, the meter's sample rate passed in, a main-thread meter fallback, a synthetic speech feed for tests, mute per crewmate |
| `Thalassophobia\Assets\Thal\Scripts\Runtime\Net\SteamService.cs` + `Assets\com.rlabrecque.steamworks.net\` (2025.164.1) | `Net/SteamService.cs` + the same package | only auth tickets (host validates), persona names and avatars; Valve's public test app id 480; off in every automated run. No lobby, relay or rich presence |
| MoneyBin `HudPreview.cs` (already ported as `HudRecorder`) and `Capture.RenderOffscreen` | `UI/BadgePrinter.cs`, `UI/WardrobePanel.cs` | the card is a uGUI canvas rendered offscreen into a texture; the wardrobe preview is an offscreen stage (the `DogStudio` pattern) |
| MoneyBin `props_build.py` AO via `sla_forge.py` (BIC `forge_b_lib.py`) | `Tools/PropForge/forge_hat_*.py` + `hat_fit.py` | new: a crown fitted to the founder's real head (rays from inside the dome, smoothing, never inside the skin), built in the Hat socket's space so the catalog fit is identity |

## How it works (one paragraph each)

**Look.** The `FND_*` materials are on `SLA/Character` (`Shaders/Character.shader`): wrap light with a warm scatter
at the terminator, shade that keeps its colour, a rim, the baked vertex AO, and a contact shadow from a sphere fitted
to the lower head (`FounderActor.FitHead`, sent as `_HeadOcc` by `PushLook`). `Game/FounderLook.cs` holds the values
per kind of material and is shared with the Character Creator. The AO is the founder's own bake in
`forge_founder.py` (`ao`, `smooth_ao`). See HANDOFF, "The founder's look".

**Rig.** 36 joints (`Founder.rig.json`; `Mic` and `Belly` added 2026-12-03 for the springs), Generic, no Animator.
`FounderActor` poses every joint in code each frame,
parents first, each rotation expressed in a named frame (arms in the chest's, legs in the hips', face in the head's),
then sets blend shapes (17: mouth open, smile/frown/stretch per side, funnel, press, upper lip up, tongue out, and
since 2026-12-03 brow inner up / outer up / down per side). Every
vertex has at most four bones (what Unity skins with), so the game deforms exactly like Blender.

**What the forge repaired on the owner's mesh** (the source file is never written; these happen to the copy):
the model's mouth is modelled open, so the forge closes it (the open pose is kept as the `mouthOpenModel` shape) and
relaxes the skin the closing moved, which a front-on projection had folded under the chin; the neck is tucked inside
the collar (it crossed it all round); the polo's collar and upper chest no longer follow the upper arms (bone heat had
given them 35-45 %, so arms down dragged the collar off the neck); eyeballs, lids, the tooth and a tongue are built
for this face. The same steps rerun from scratch every forge.

**Voice → mouth.** A guest's microphone frames (16 kHz mu-law, 40 ms) go to the host, which relays them stamped with
the speaker's id taken from the connection (never from the packet). Each listener's jitter buffer feeds a meter; the
meter drives that speaker's founder (`Views.DriveFounder` → `Speak`). Your own preview founder is driven by the frames
you actually sent, so push-to-talk, open-mic gating and mic-off all show. Exactly one source per founder per frame
(`DoubleDriven` counts violations; tests assert 0). Silence closes the mouth within a fraction of a second.

**Gaze, blinks, expressions.** Each frame the view offers each founder things to look at: a badge held out to it
(priority 3, within 5 m), whoever is talking (2, within 9 m), a tool it just picked up (1). The actor keeps a target at
least 1 s unless something more important comes, releases it 0.6 s after it stops being offered, and ignores anything
more than 115° behind. Eyes lead (fast ease, small saccades), the head follows, the chest a quarter; big turns blink.
Blinks are 2.2-5.5 s apart from a per-avatar seed, so two founders do not blink together. Expressions are lid, brow
and mouth presets; speech adds on top, so a squint or a smile keeps its shape while talking.

**Colours and hats.** The body and polo materials are shared (`FND_Skin`, `FND_Polo`); each avatar overrides the
colour per sub-mesh with a property block. A hat is a forged prop spawned under the Hat joint with the catalog's
pos/euler/scale; a catalog hat with `hideHeadband` hides the headset's band (the ear cups stay). Changing outfit or
hat swaps in place: no respawn, no face reset (the test checks the same instance and a blink count that carries on).

**Persistence and replication.** Your outfit is saved in your profile (PlayerPrefs `sla.outfit`; tests use a file via
`-slaProfile`) and sent in the hello. The host sanitises it (unknown hat ids become the bare head) and puts it in the
roster, so late joiners, a rejoining player and everyone after a scene change get it. Wire protocol `sla-9` includes the shared raid state alongside raft and jet ski state.

**Identity and the badge.** The host alone writes who a player is: Steam only after validating that player's Steam
auth ticket (BeginAuthSession), otherwise the session name. Each client then prints the card locally: the Steam
persona name and large avatar (cached; the session name and initials show until they arrive), or the session name and
initials offline. Long names shrink, wrap to two lines, then end in an ellipsis. A normal launch with the Steam client
running starts Steam as Valve's public test app 480, so Steam shows you as playing "Spacewar"; launch with
`-slaNoSteam` to play without Steam (session name and initials). Holding B is a replicated flag;
everyone simulates the card's swing locally (a damped pendulum on the reel, 4 substeps); carrying, climbing,
swimming, the crane and the winch interrupt it.

**Clock-in.** Holding the badge out at the contract terminal for 0.35 s sends a scan; the host checks the presenting
flag on that player's own avatar state, distance (3 m from the terminal) and that an order is running, then makes
that player the order's operator. A repeat scan does nothing new; the pay is unchanged; solo works the same way. The
work order shows "OPERATOR: NAME", the terminal's contracts screen shows it too (or "NO OPERATOR · HOLD B AT THE
READER"), and the job's done line names them. A scan without the badge out is ignored; too far from the reader or with
no order running, the scanner gets a one-line refusal on screen and nothing changes.

## Tests and what they used

`bash Tools/sla.sh founder` (about 85 s): host + guest + late joiner, then the guest's process ends and the same
participant joins again from its saved profile, then a solo run that leaves to the title (a scene reload) and comes
back. Every role is its own hidden, muted `-batchmode` player on this PC over 127.0.0.1.

| Check family | Real or fixture |
|---|---|
| Network, roster, late join, rejoin | real: independent processes over TCP, one PC |
| Scene change (leave to the title, play again) | real, **solo only**: with a crew, leaving to the title ends the session for that player, and a crew coming back is the rejoin above |
| Voice path (encode, relay, jitter buffer, meter, PTT gate) | real code path, **fixture sound**: a synthetic speech buzz (`-slaVoiceFeed=talk`) instead of a microphone |
| Identity | **fixtures**: `-slaFixtureId` tickets that only a host in fixture mode accepts, with Steam-like delays; three names (long, non-ASCII, short) |
| Steam persona, avatar, auth ticket | **not run**: Steam stays off in automated runs (initialising it shows the owner as in-game) |
| Profiles | per-process files (`-slaProfile`), never PlayerPrefs |
| Saves | per-role files in the capture folder (`-slaSave`) |

### Results of record (2026-12-03 13:44, the final build)

`founder`: **70 PASS, 0 FAIL, 83 s**. Every check by brief area (each is a `PASS` line in
`Docs/evidence/founder/results/founder-summary.txt`; the role in brackets measured it):

| Brief area | Checks | Real or fixture |
|---|---|---|
| Lobby to harbour | `playing` (host), `joined` + `player_id` (guest, late, rejoin), `solo_playing`; the `first-solo` and `first` suites play the whole slice | real |
| Rig and prefab | `check-props` founder lines (bones vs manifest, shapes, materials, triangles, hats), `prefab_in_build`, `guest_is_a_founder` | real import |
| Voice-driven mouth | `guest_mouth_follows_voice`, `mouth_closes_in_silence`, `no_double_driving`, `talk_over_each_other` (two talkers, 30 frames both open), `guest_transmitted`, `nothing_sent_without_ptt`, `mic_off_sends_nothing`, `open_mic_sends_on_voice`, `muted_crewmate_is_silent`, `preview_talks_with_own_voice` (the local founder from its own sent voice), `preview_quiet_in_silence` | real path, **fixture sound** |
| Gaze and blinks | `guest_founder_blinks`, `blinks_staggered` (0 simultaneous), `eyes_go_to_a_presented_badge`, `eyes_go_to_a_speaker`, `gaze_within_limits` (weak: the largest turn seen was 3.2°, far from the 34° clamp) | real |
| Expressions | `expressions_replicated` (all four seen on the host), `talks_while_squinting`, `talks_while_smiling` | real (bots press 1-4) |
| Colours and hats | `guest_outfit_replicated`, `guest_hat_on_founder` (headband hidden), `outfit_swapped_in_place` (same instance, blink count unbroken), `others_keep_their_look`, `lineup_hats`, `title_preview_live`, `preview_swaps_in_place`, `unknown_hat_is_bare_head` | real |
| Persistence | `own_outfit_from_profile`, `outfit_saved_to_profile`, `late_sees_guest_outfit` (late join after customising), `rejoin_outfit_from_profile`, `rejoin_restores_outfit`, `rejoin_sees_late_outfit`, `outfit_survives_scene_change`, `preview_survives_scene_change`, `title_outfit_default` | real (per-process profile files) |
| Badge and identity | `host_identity_fixture`, `guest_identity_validated_by_host`, `rejoin_identity_validated`, `rejoin_revalidated`, `late_sees_guest_identity`, `badge_card_name` (a 74-character name), `badge_presented`, `two_badges_out`, `late_presents_badge` | **fixture identities**; the card and the replication are real |
| Offline identity (checked on its own) | `offline_card_session_name` (session name, initials, no picture) | real, no Steam |
| Clock-in | `guest_clocked_in`, `i_am_operator` (guest, solo), `late_sees_operator`, `repeat_scans_harmless`, `scan_pays_nothing`, `scan_ignored_badge_not_out`, `scan_refused_too_far`, `scan_refused_no_order`, `solo_clock_in`, `solo_again_after_scene_change` | real (host rules) |
| Leaving | `guest_left` (founder removed) | real |

The rest of the game on the same build: `check-props` 195/0, `probe-net` 8/0, `first-solo` 18/0, `first` 31/0, `coop` 29/0, `coopfour` 13/0, `drop` 16/0, `save` 6/0, `slice` 41/0, `capture` 41/0, `test sim solo` and `duo` PASS (one suite, log `Docs/evidence/founder/results/suite-2026-12-03.txt`).

Frames (looked at, kept in `Docs/evidence/founder/frames/`): `founder_harbour_light` (harbour light),
`founder_talking_close` (speech close-up), `founder_expr_*` (the four expressions), `two_founders_badges` (two players
with badges out), `founder_badge_presented` and `founder_badge_card_close` (the card in the hand),
`terminal_operator` and `terminal_screen_operator` (clock-in), `founder_wardrobe_lineup` (four palettes and the hats on
four founders), `founder_wardrobe_title`, `founder_wardrobe_title_beanie`, `founder_wardrobe_pause`,
`founder_wardrobe_pause_solo` (the wardrobe at the title and in the pause menu), `founder_new_outfit` and
`founder_rejoined_beanie` (a swap and a rejoin as seen by the host), `founder_solo_first_person` (your own card held
up). The forge's hat sheets are in `Docs/evidence/founder/forge/`; the review renders of the character are
in `Docs/evidence/founder/review/` (face controls, poses, details; Workbench, from the final `Founder.blend`).
The same build copied outside `NewUnityPatch` also passes `save`, `first-solo` and `founder`
(`Docs/evidence/founder/results/standalone-proof.txt`).

## Adding a hat

1. Copy `Tools/PropForge/forge_hat_cap.py` to `forge_hat_<name>.py`; set `NAME = "Hat_<Name>"`, its `zcut` (the hem
   line in hat space: z up, front -Y, origin on the Hat joint) and the shell offsets; build extra parts with
   `F.Part`. Colours come from `PALETTE` in `sla_forge.py` (add entries there).
2. `bash Tools/sla.sh forge hat_<name>` (headless Blender). Look at `Captures/forge/Hat_<Name>/sheet.png` (on the
   founder's head) and read the `CLEAR` lines (eyes, ear cups). The script also writes
   `Assets/SLA/Resources/SLA/Characters/Icons/<id>.png` when you call `head.icon("<id>")`.
3. Add an entry to `wardrobe.json` → `hats`: `id` (a-z, 0-9, _), `name` (shown in the wardrobe), `model`
   (`Hat_<Name>`), `icon` (`SLA/Characters/Icons/<id>`), `pos`/`euler`/`scale` (0/0/1 = as forged; nudge here if a
   hat needs it), `hideHeadband` (true if the hat covers the band).
4. `bash Tools/sla.sh build`, `bash Tools/sla.sh check-props`, `bash Tools/sla.sh founder`, and look at
   `founder_wardrobe_lineup.png` (the lineup puts hats on four founders).

## Adding a palette or swatches

`wardrobe.json` → `palettes`: `id`, `name`, `body` and `polo` as sRGB 0-1. `bodySwatches` / `poloSwatches` are flat
r,g,b lists (8 each fit the panel). Players may wear any colour; a palette is a starting pair. Rebuild; the lineup frame
shows the first four palettes.

## Rebuilding the character

`"$BLENDER" --factory-startup -b -P Tools/CharacterForge/forge_founder.py > Logs/forge-founder.log` (about 1 min; it
prints `FOUNDER` lines: look at `mouth closed`, `chin relaxed`, `collar off the arms` and `influences`. The build of
2026-12-03 printed: chin relaxed 163 of 400 moved vertices, worst offset from neighbours 0.0576 → 0.0049 m; collar off
the arms 643 polo vertices; influences 403 vertices had more than 4, worst 17.3 % dropped; done 15396 vertices, 29919
triangles, 34 bones, 11 shapes), then
`bash Tools/sla.sh build` and `bash Tools/sla.sh check-props` (the import is checked against the manifest: bone
positions to 1 mm, parents, facing, one skinned mesh, blend shapes, triangle count, vertex AO, materials, joints).
The hats read `ArtSource/Blender/Founder.blend`: re-forge them after the head changes. Review renders:
`"$BLENDER" --factory-startup -b -P Tools/CharacterForge/founder_review.py -- ArtSource/Blender/Founder.blend <dir> all`
then `py -3.11 Tools/CharacterForge/founder_sheet.py <dir> <prefix> <out.png>`. They are Workbench (no shadows): also
look at a game frame or an EEVEE render with a sun, and at the arms-down pose, before calling a face change done.

Every forge starts again from `Founder_Character.fbx`. A new Tripo export saved over that file goes through the same
steps, but the forge was tuned on this mesh (its part names, the mouth opening, the collar line), so check the
`FOUNDER` lines and the review renders.

## Editing the character by hand or with an agent

1. Copy `ArtSource/Blender/Founder.blend` to a name of your own, e.g. `ArtSource/Blender/Founder_Edit.blend` (the
   forge overwrites `Founder.blend`).
2. Edit it in Blender: sculpt the body (`FounderBody`; move the shape keys with it), paint weights, adjust the 11
   shape keys, change a material's colour, nudge a joint of the `Founder` armature. Keep the object, bone and shape
   names: the game poses those 36 joints and drives those 17 shapes by name. Save.
3. `"$BLENDER" --factory-startup -b --python-exit-code 1 -P Tools/CharacterForge/export_founder.py --
   ArtSource/Blender/Founder_Edit.blend` (add `--out <file.fbx>` for a dry run that leaves `Assets` alone, `--ao` to
   bake the vertex AO again after a sculpt). It trims every vertex to four bones (Unity's limit), rewrites the
   manifest from your rig and says what changed (bones moved, shapes or materials renamed, counts).
4. `bash Tools/sla.sh build`, `bash Tools/sla.sh check-props`, `bash Tools/sla.sh founder`; look at the frames (and
   at the review sheets: `founder_review.py` on your `.blend`). After a head change, re-forge the hats.

An agent can do the same headless: edit the `.blend` with a Blender script, run steps 3-4, and read the frames. Tested
2026-12-03 on a copy: the unedited `.blend` exports to the same counts and manifest as the forge; a test edit (cheek
pushed out, the Hat joint 5 mm up, 30 vertices given a fifth bone) came back through an FBX re-import with the joint
moved and four bones a vertex. **Not yet tested: an edited export imported by Unity and played** (that would have
replaced the build of record). The eye, lid and mouth numbers are measured by the forge and carried over: moving an
eye needs the forge.

MokkiWeekend's interactive Character Creator (`MokkiWeekend\CharacterWork\Creator`: the Cast Workshop's steps for
parts, eyes, face points, rig, neutral face, faces, weights, shape and paint, by hand or by an agent through
`creator.sh`) was **not** brought over; only its jaw, weighting and export ideas were.

## The look's extras (2026-12-03, the premium pass)

Iris detail, the lids' shadow on the eyes, catchlights, a lash line, cheeks, the lips' inside, cloth relief, a
coat on the plastics, hats on `SLA/Character` and relaxed idle arms. Each has a strength in `FounderLook` (or
`FounderActor.ArmRelax`), and 0 gives the look before. Details: HANDOFF, "Step 4: the premium pass".

## Not verified, and known defects

Not verified (each needs a person, a second PC or Steam, which automated runs must not start):

- **Live Steam.** No run has initialised Steam: persona names, large avatars, auth tickets and `BeginAuthSession`
  have run only as fixtures with Steam-like delays. First check: two Steam accounts on two PCs, app id 480, look at
  each other's badge (name, picture) and the work order's operator line.
- **A real microphone.** The voice path (capture → mu-law → host relay → jitter buffer → meter → mouth) ran end to
  end with a synthetic speech buzz in place of the microphone. Nobody has heard the crew voice, judged the mouth
  against real speech, or checked echo or gain. There is no device picker: the game uses the first microphone Unity
  lists (`Microphone.devices[0]`), which may not be the Windows default.
- **Two PCs.** Every multiplayer run was 3 to 5 processes on one PC over 127.0.0.1.
- **Real input.** Bots set the input state (B, 1-4, V, the wardrobe buttons through the same methods the UI calls).
  Nobody has pressed the keys, dragged the preview or clicked a swatch.
- **Frame time with founders on screen.** Hidden runs only; the `bench` figures in HANDOFF.md predate the founder.
- **The owner's eye.** Nothing here has been reviewed by the owner. The frames in `Docs/evidence/founder/` are an
  agent's judgement against the concept image.

Known defects and limits:

- (Fixed 2026-12-03: the dent at the founder's left mouth corner. `corner_relax` in `close_mouth` lifts the pit from
  3.25 mm to 0.80 mm below its neighbours.)
- **The title screen's name field does not show in batch captures** (IMGUI text fields are not replayed by
  `HudRecorder`); it does show in a normal window.
- **Steam auth is host-side only**: a guest cannot check the host's own identity (the host is trusted, as for
  everything else).
- **The operator is cosmetic** by design: pay is unchanged, and nothing stops another crewmate from clocking in over
  you (the last scan wins).
- **Not exercised by any test**: the badge interruptions (carrying, climbing, swimming, the crane and the winch drop
  the card: code only); the gaze to a held tool; how long attention holds before it lets go; real clicks on the title
  screen and the wardrobe. The game has no crouch, so nothing interrupts the badge for it.
- **Scene change with a crew connected was not exercised as such.** The game has one harbour scene; its only scene
  change is leaving to the title and starting again. That was tested solo (outfit, preview and a fresh order survive
  it) and, for a crew, as a process that leaves and rejoins. A host leaving to the title and hosting again with the
  same guests has not been run.
- **Holding B at the reader re-scans once a second**: after you are the operator, each repeat shows you "ALREADY
  CLOCKED IN ON THIS ORDER" again (visible three times in `founder_solo_first_person.png`). Harmless (the host ignores
  repeats); a fix would scan once per hold (`Player.cs`, `_scanHeld`).
- **`gaze_within_limits` is weak**: the bots stood close together, so the largest eye turn it saw was 3.2° against a
  34° clamp. The clamp is in code; a run with a speaker behind the listener would test it.
- **No in-game blink close-up**: in the game, blinks are measured (counts, staggering), not shown in a kept frame;
  the blink is shown in Blender in `review/founder_face_sheet.png` (`blink_half`, `blink_closed`, `wink_L`).
- **The neck at the collar** is slightly jagged at the sides and the back of the neck when seen from a few metres; the
  front reads cleanly.
- **Hand edits reach the game through `export_founder.py`** (added at the end of the day): checked in Blender, not
  yet through a Unity import and a played build.
- **The card close-up** (`founder_badge_card_close`) has the fist over half of the card; the card reads in
  `founder_badge_presented` and in first person.
