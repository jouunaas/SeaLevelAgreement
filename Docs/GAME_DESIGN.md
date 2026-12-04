# Sea Level Agreement: game design

Living document. Numbers live in `Assets/SLA/Resources/SLA/tuning.json`. The worked example below comes from
`py -3.11 Tools/pacing.py` (the same equations as the host simulation). Update both when a playtest or capture
changes a decision, and log the change at the bottom.

## Premise

One to four underqualified operators run an AI data centre off a floating dock. A single rack makes hundreds of pictures
of a dog wearing sunglasses. Racks earn money and make heat. A pump pulls seawater through a hose, and a cooling tower
throws it into the sky as an enormous steam plume. The sea goes down. The intake starts sucking air, and somebody has to
get wet. Stage by stage the plant grows until it has run the ocean dry, and the crew finishes the last puddle with the
original shop vac.

## From laptop to data centre

**Start Game** opens an online session on the raft in open ocean with $50 and a supply terminal. Friends can join
while the tutorial is in progress. Order the $20 work table and $30 laptop and assemble them.
The tutorial tracks the delivery, placement, and first laptop opening. The laptop has **Subscription Service** and
**Subscriber AI Prompts** tabs. Accept a subscription to get a timed request, type the prompt the subscriber asked
for, and wait for the render to earn $65. Submitting a wrong or empty prompt, or missing the deadline, fails that request.
A corner notification shows the subscriber's name and strike count. At three strikes they cancel and a new applicant
takes their slot after a short wait. The host can edit the laptop's names and prompts in `Assets/StreamingAssets/subscriber_names.txt`
and `subscriber_prompts.txt`, with one entry per line.

The first successful render unlocks the rest of the supply shop on the same raft. The PC fits beside the laptop
and connects to the installed server. Adding the first
server brings the seawater equipment onto the raft once it has room. Until then the desk can go anywhere on clear
deck, and players can move the assembled desk or rack as units to clear space when prompted. Prime the pump to run
the public service and see its automated prompt bubbles. The laptop can still earn while the automated service is offline.

The desktop PC can run the public service with both server modules fitted. As the cooling system carries the heat
away, the tower blows a denser steam plume, heat shimmers above the machinery, and mist rolls across the water beside
the raft. After sustained operation, pale fish float belly-up in the cooling outflow and drift away.

Orange salvage floats drift across the water past the north ladder. Collect planks, duct tape, and occasional GPUs
with E. Each side expansion costs four
planks and two tape. Use E on a yellow bracket at the rail to build a section of usable deck.
At sea the raft lifts, pitches and rolls on gentle crossing swells. Standing crew and deck equipment ride with it.
Small patches of foam spread a short way from the hull as waves meet it.
White mist starts at 75 m beneath scattered clouds, with a distinct sky and water line. Schools of fish swim near
the raft, and an occasional shark passes through offshore waters. Hold **Ctrl** while swimming to dip below
the surface, and release it to float back up. Nearby fish stay in focus underwater while distant shapes fade
into blue-green haze. Water runs off the camera for a moment when you surface.
Planks, tape and recovered GPUs occupy hotbar slots. The shared deck barrel stores all three. Deck expansion and
hull repair draw from the barrel and the acting player's hotbar. Floating GPUs come in five tiers. Select a better
GPU and click the desktop PC to install it and improve public request throughput. Superseded cards return to
the barrel, where they can be stored for future salvage.
The open ocean stays at the same mean waterline as the rig vaporizes water. The harbour contract loop below
describes the archived regression scenarios.

The open-ocean shop sells a one-seat jet ski for $195. It rises from under the water along the starboard side
and bobs before it can be boarded. Look at the seat and press **E** to board. **W** accelerates, **S** brakes and
reverses, **A/D** steer, and **Shift** lets the stern slide through a turn. Press **E** or **Space** to hop into the water.
The terminal can recall an unattended ski that has drifted away.

Pirate launches can approach after the first server is fitted, with a grace period before the first roll. The two
raiders fire at exposed players, the raft, and the desktop PC or server rack. If their boat is repelled, any floating
rifles they dropped remain available for the crew to pick up. Riders and swimmers can reach them after the shooting stops.

The terminal stocks a shared wrench, a flare gun with refillable flares, and bandages. Press **6** for the wrench,
**7** for the flare gun, **8** for bandages, and **9** for a recovered rifle. **Left-click** fires or applies a bandage.
With the wrench equipped, use **E** on the damaged PC to complete its timing challenge, on the rack to reconnect its
ports in order, or at the recovery winch to patch the hull with planks and tape. Equipment repairs charge the crew
after a successful repair. A failed component pauses the public service until repaired.

**Central rule: success changes the physical worksite.** Every meaningful drop creates a problem, reveals a resource or
opens a route. Every major upgrade visibly retires a chore the crew remembers doing by hand. The starter float, its
piling height marks and the first dangling hose stay in view as long as the game lasts.

### Pillars

1. **Cause and effect you can follow with your eyes.** Water enters the inlet, the hose stiffens, the pump note steadies,
   fans spin up, the tower plumes and the money lands. Every link has a sound, a motion and a gauge on the machine.
2. **The sea level is the progress bar.** There is no abstract XP. The height marks on the pilings, the bathtub ring on the
   quay and the reveals on the seabed are the record of what the crew achieved.
3. **Physical cooperation by pointing, looking and grabbing.** Props are heavy, have reach and have readable handles and
   sockets. Most problems have a solo answer (a bracket, a lock, a winch) and a funnier group answer.
4. **Always recoverable.** No job, prop or player can be lost for good. Failure costs time, never the run.

## Geography of the full game

Each stage is one hand-authored place. The sea surface is a single shared level everywhere. In the comedy the world
ocean behaves like a bathtub, and the basin curve (litres per metre) grows each stage. That growth is the progression
pressure: every stage needs an order of magnitude more cooled computation per metre.

| Stage | Place | Drop range | Manual job (by hand first) | Automation payoff (retires it) | New physical problem | Memorable reveal |
|---|---|---|---|---|---|---|
| 1. Dock | The starter float on four steel pilings off a stone quay | 0 → 0.7 m | Latch the intake head on its bracket; prime the pump with the hand lever | (next stage) | The float catches on its piling collars, then the bracket inlet breaks the surface | The float hanging in the air on its own pilings; the painted "0.0" mark climbing out of reach |
| 2. Harbour (**the slice**) | The harbour basin, rubble berm, a gravel spit, the grounded workboat | 0.7 → 4 m | Pay out hose and hold or re-latch the head; operate a deck crane | **Floating intake** (tracks the surface, self-priming) retires holding and priming; the crane's heavy pump retires babysitting temperatures | The exposed bed: mud, rubble, a stranded boat, players and props below the dock | The workboat *Good Enough* rising out of the water with its crane, then a walk out to it on the seabed |
| 3. Continental shelf | Kilometres of exposed shelf; a lighthouse becomes a tower on a hill | 4 → 150 m | Carry and clamp pipeline sections down the slope as the shore runs away | Pipeline crawler and booster pumps lay and walk the line themselves | The waterline retreats faster than you can walk: a rail cart and a moving camp | A field of shipwrecks; a cable-laying ship balanced on a ridge; the starter dock now a speck at the top of the shelf |
| 4. Abyssal basins | Trenches and pools on the plain, hydrothermal vents | 150 → 4,000 m | Rappel intakes down canyon walls; hand-route hoses through vents | Submersible deep-well pumps on winches; vent heat runs free racks | Water only in isolated pools; pressure-crushed gear; a sea of steam overhead | A whale fall in a dry trench; a submarine on a pedestal of rock; the vents lighting the plain |
| 5. The last puddle | One shallow puddle in the deepest trench | the rest | The **original shop vac**, carried down from the starter float | None. The ending is manual on purpose. | Nothing left to cool the racks: the plant winds down rack by rack as the water runs out | The crew looks up the dry trench wall at a dot that is their starter dock, sitting on its pilings on a mountain |

**End condition:** the last puddle is vacuumed. Every rack in the world shuts down, the final dog picture renders on the
original terminal, and the credits roll over the starter float. A post-game save keeps the dry world to walk around in.

### How the starter float grounds

The float is a timber pontoon held to four steel pilings by sliding hoops. Below each hoop a rusted collar sits at
0.20 m under the original waterline (a decade of barnacles nobody removed). For the first 0.20 m the float rides down
with the sea, and the gangway from the quay steepens. Then the hoops land on the collars with a clank, and from then on
the float **hangs** at a fixed height while the water drops away beneath it. The bracket on its end goes with it, which
is why the first intake fails. Painted height marks on the pilings (every 0.5 m, with "0.0" at the original line) and
a dark bathtub ring on the quay wall record every centimetre.

## The cooling and drainage model (every stage)

All of it runs on the host and is deterministic from the inputs:

- **Inlet submersion `s`**: the mean, wave-free sea level minus the inlet's height. Waves and bobbing are visual only, so
  the result is predictable.
- **Pump curve**: flow factor `f = clamp01((s − 0.12) / (0.45 − 0.12)) ^ 0.35`. Flow is full down to 0.45 m of
  submersion, then falls sharply and is zero at 0.12 m. Below 0.25 m the intake entrains air: the pitch rises, the pump
  splutters and the hose shudders. Below 0.12 m for 1 s the pump **loses prime**. A curve like this keeps draining
  until the inlet actually breaks the surface; a linear curve settles just above it and the failure never happens
  (found by `pacing.py`, 2026-12-02).
- **Cooling available** `C = rated × f × primed`. The starter pump is rated 1.4 cooling units; the salvaged heavy pump
  adds 1.4 through the same manifold.
- **Racks**: each makes heat `H = 1.0` at full load, or 1.4 overclocked, and computes 1.0 work/s, or 1.5 overclocked.
  Rack temperature eases (τ = 10 s) toward `31 °C + 30 × H + 120 × deficit`, where deficit is the share of its heat the
  cooling cannot take. Above 70 °C the rack throttles linearly to 30 % at 90 °C. At 95 °C it trips and restarts at
  60 °C.
  With no water at all the racks cycle (heat to 95 °C in about 3 s, trip, cool to 60 °C in about 8 s, restart): the
  job crawls on at about a quarter of its speed, so a contract always finishes, but nothing drains and the sea holds
  still. That limp mode is intended (the crew is paid for patience, never for the water). Measured 2026-12-02: work
  69.9 → 85.0 in 64 harbour seconds with prime lost.
- **Drainage is cooled computation.** Litres removed per second = `min(H_total, C) × 45,000`. The tower boils off only
  what the racks actually heated. **A stopped rig leaves the sea level exactly stationary,** even with the pump running:
  the water recirculates through the overflow.
- **Basin curve**: drop (m) ↔ litres removed, integrating a per-metre area table (harbour 9,000 m² at the start, growing
  to 13,000 m² at 4 m). One centimetre of harbour costs about 90,000 litres.

## Contracts

Contracts fund the starter operation. A wired and cooled public service adds subscription revenue after assembly.
A terminal on the float shows a board of offers: always three standard jobs, plus rush
jobs once the crew has the cooling for them. A contract is free to accept, and one runs at a time across all racks.

| Contract | Dogs | Work | Pay | Rush timer | Notes |
|---|---|---|---|---|---|
| SUNGLASSES DOG x200 | 200 | 75 | $120 | — | the tutorial job |
| SUNGLASSES DOG x300: BEACH | 300 | 110 | $175 | — | |
| SUNGLASSES DOG x250: SKATER | 250 | 90 | $140 | — | |
| SUNGLASSES DOG x450: FORMAL | 450 | 160 | $260 | — | after the floating intake |
| RUSH: DOG x600 BY LUNCH | 600 | 180 | $520 | 120 s | overclocked; after the floating intake and a second rack |
| THE BIG ONE: 1,000 DOGS BY SUNDOWN | 1,000 | 270 | $1,500 | 120 s | overclocked; unlocks when the heavy pump is coupled; completing it plays the finale |

On completion the terminal shows **samples of the finished job**: six dog portraits rendered live from the game's own
dog model, in that contract's theme (sunglasses style, fur colour, prop, backdrop, caption). This is authored, procedural
game content, not generated imagery.

**A failed rush** (the timer runs out) pays nothing, and the offer stays on the board. Retry it at once, or take standard
jobs and come back. Standard contracts cannot fail; thermal trips only slow them down.

## Upgrades and economy

| Item | Price | Delivery | What it retires or opens |
|---|---|---|---|
| Floating intake | $450 | a crate on the quay delivery pad; carry it (two-handed, slow) and throw it in | Holding the head, re-latching and **priming**: it rides the surface and primes itself. The old hand primer gets a zip tie and a "NOT NEEDED" tag. |
| Empty server rack | $280 | drone parcel to the raft | mount the cabinet near the seawater tower |
| Server module | $70 each | drone parcel to the raft | the first brings the cabinet online. The optional second increases that cabinet's compute and heat |
| Work table | $20 | drone parcel to the raft | deck-mounted support for the PC |
| PC kit | $30 | drone parcel to the raft | assemble on the table and link it to the populated rack |
| Salvage call-out | $40 | returns any heavy prop (pump, floating intake, crate) to its pad | recovery, always available |
| Heavy pump (salvage) | free, from the workboat | crane it onto the float's pump pad; it couples automatically | +1.4 cooling: runs two overclocked racks; required for the final contract |

Money is held in whole dollars by the host and never goes below zero. Purchases are atomic on the host: two people
pressing BUY together get one purchase, and the second sees "ALREADY ORDERED BY <name>".

The first hardware order starts a 20-second window. Orders placed during that window share one parcel. The shop
shows **In delivery** until the parcel lands. The drone drops it at a marked spot on the raft, where dust and
fragments reveal the equipment. Pick it up with E. Use Q to rotate a table or rack in ninety-degree steps. Green
shows a valid placement and red gives the reason it is blocked. E or left-click confirms. The five-slot hotbar
holds this equipment and the floating-intake crate. Keys 1–5 select slots. Press the selected key again to empty
your hand. Pickups fill the first empty slot. If every slot is full, picking up swaps the selected item out.
The table and rack can be repositioned until their PC or server is assembled.
The cabinet connects to the existing tower with seawater supply and return lines.

After linking the PC with E, cooling and rack performance govern the public service. The monitor’s Performance tab
shows the rating, cooling, compute, uplink, subscribers and revenue. Served requests pay per subscriber and the
subscribers grow as requests are served. A random line from `Assets/StreamingAssets/public_prompts.txt` floats above
the PC and fades. Prompts are in-game flavour displayed as text. The built player's `StreamingAssets` copy can be
edited without rebuilding and is read when the host starts a harbour.

### Worked example (solo crew, `pacing.py`)

The pacing model omits hardware delivery and handling time and leaves the public service offline.

Start: $50, the sea at 0.00 m, one rack, the starter pump (1.4 cooling), the intake head hanging from the reel.

| Time | Drop | Money | What happens |
|---|---|---|---|
| 0:25 | 0.00 m | $50 | intake head latched on the float's bracket (inlet 0.60 m under) |
| 0:38 | 0.00 m | $50 | pump primed by hand: hold E on the primer lever for 1.6 s; the pump catches with a cough |
| 0:55 | 0.00 m | $50 | SUNGLASSES DOG x200 accepted: 75 work at 1.0/s = **75 s**; heat 1.0 vs cooling 1.4, so the rack sits at ~61 °C; flow used 45,000 L/s |
| 1:25 | 0.15 m | $50 | the first fall is clearly visible on the piling marks (1.35 million litres) |
| 1:35 | 0.20 m | $50 | the float lands on its collars with a clank and hangs from then on |
| 2:09 | 0.37 m | $170 | first payout, **+$120**; the terminal shows six samples |
| 2:55 | 0.55 m | $170 | **first intake failure**: submersion falls under 0.25 m, the pitch rises, the hose shudders, flow falls (cooling 0.94 → 0.35), the rack climbs past 70 °C and throttles to 55 % throughput |
| ~3:40 | 0.68 m | $170 | prime lost: the racks trip at 95 °C, drainage stops dead and the sea holds still |
| 4:07 | 0.68 m | $170 | solo fix: pay out hose at the reel, climb down the dock ladder and latch the head on the low bracket (inlet −1.75 m), re-prime |
| 4:52 | 0.83 m | $345 | BEACH x300 paid (+$175) |
| 6:30 | 1.25 m | $485 → $35 | SKATER x250 paid, then the **floating intake bought ($450)** |
| 7:15 | 1.42 m | $35 | float deployed: it bobs down past the low bracket, which breaks the surface and splutters at ~1.63 m while the float carries on |
| 9:53 | 2.05 m | $275 | the gravel spit dries: a walkable path out to the workboat, whose deck is at −1.65 m (raised 2026-12-02, see the decision log) |
| 11:14 | 2.39 m | $450 → $100 | cabinet and module ordered and installed ($350 total); the rush is available with two racks |
| 11:53 | 2.57 m | $100 | the crane sets the **heavy pump** on the float's pad; cooling 2.8 |
| 12:34 | 3.00 m | $620 | rush paid (+$520) |
| 12:42 | 3.00 m | $620 | THE BIG ONE accepted: 270 work in 120 s; two overclocked racks make about 2.7 work/s at ~73 °C |
| 14:15 | 3.93 m | $2,120 | **+$1,500**, finale: the camera rises from the workboat deck to the "0.0" mark on the pilings, 3.9 m above the crew |

End: 3.93 m lowered, 44.4 million litres removed, 3,050 dogs, $2,870 earned. A duo crew finishes about 20 s sooner,
mostly from the shared fix (one holds the head under while the other pays out line). Without the heavy pump THE BIG ONE
cannot be finished in time (cooling 1.4 against 2.8 heat: the racks run on the throttle floor), which is intended: the
salvage is what makes it possible.

## The first session, beat by beat (the vertical slice)

**Arrival (0:00).** You spawn on the starter float in the late-morning sun. In view are a weathered timber deck on four
painted steel pilings, a gangway up to the stone quay, one absurdly small server rack in a corrugated hut, a squat
cooling tower, a hand-primed pump, a hose reel, and a chunky orange intake head hanging off the reel. Out past the end
of the float, the yellow tip of a crane jib and a mast light stick up out of teal water. A painted sign on the quay
reads *SEA LEVEL AGREEMENT: HARBOUR WORKS*.

1. **Start the business.** The terminal's first tip: *GRAB THE INTAKE*. Look at the orange head and press E: you carry
   it on its hose. Latch it on the bracket at the float's end (E at the socket). Drop it in the sea instead and its foam-filled cap floats it at the surface, where it only gulps air. The primer
   lever glows. Hold E: the pump coughs, catches and settles. At the terminal, accept SUNGLASSES DOG x200. The hose
   twitches stiff, the FLOW gauge on the pump climbs, the rack's fans spin up and its lights go from amber to white,
   the tower's fans roar and a steam column rises. 75 seconds later the payout lands top centre (+$120) and the
   terminal shows six dogs in sunglasses.
2. **The crew improvises.** By the second job the inlet is breaking the surface. The pump's note climbs and coughs, the
   hose shudders, the rack's TEMP gauge (on the machine, where a friend can point at it) climbs into the red, its
   status light turns amber (THROTTLED) and throughput falls. Then the prime goes. Two fixes, both real:
   - **Solo**: crank the reel to pay out line (HOLD E: PAY OUT), carry the head down the dock ladder and latch it on
     the low bracket. Re-prime.
   - **Crew**: one player holds the head under at the bottom of the ladder or out on the rubble while another pays out
     line. Whoever holds it keeps the flow going for as long as they hold it under, so pass it to the bracket when
     you can.
3. **Buy your way out of a chore.** Three or four jobs later the FLOATING INTAKE ($450) is affordable. A crate drops on
   the quay pad. Two-handed and heavy, it goes down the gangway and over the edge with a splash. A yellow float with a
   blue hose bobs out, its hose spooling from a second reel, and from then on it rides the surface down. Stand on the
   float and watch it pass the low bracket as that intake breaks the surface behind it. The primer lever gets a zip
   tie. Order the cabinet and first server module ($350 total), then install them to unlock the two-rack rush.
4. **A place worth visiting.** At about two metres down the crane jib that was sticking out of the sea is attached to a
   whole boat: the workboat *Good Enough*, sitting on the bed, slightly heeled, weed hanging off its rails. A gravel spit
   dries out from the rubble berm to its side. Climb down the ladder and walk out on wet stones. On deck, a tarped
   heavy pump sits in a cradle by the crane. Take the crane's controls: slew with A/D, boom out and in with W/S, hook up and down with R/F, latch with E.
   Swing the pump over the float's pump pad and lower it. It couples with a thunk and the FLOW gauge doubles.
5. **A shared achievement.** THE BIG ONE unlocks. Two overclocked racks, both pumps, 120 seconds, and everyone watching
   gauges. On completion the camera (each player's own) rises from where they stand to the "0.0" mark on the piling and
   holds on the bathtub ring, then the result card: metres lowered, litres removed, dogs made, money earned, time, the
   crew's names. The harbour stays playable, and contracts keep running and draining.

### Slice boundaries

In the slice: the harbour (stages 1-2), solo and 2-4 player LAN/IP co-op, late join, host save/continue, the six
contracts and three upgrades above, the crane salvage and the finale. Since 2026-12-03 also the founder (below):
every player's avatar, crew voice chat with voice-driven mouths, expressions, colours and hats, and the badge
clock-in.

Designed but not built (paper only): stages 3-5, the shelf pipeline and rail cart, deep-well pumps, vent heat, the shop
vac ending, Steam lobbies and invites, more than one save slot, gamepad.

## The founder (every player)

Everyone plays the same founder: a mint bean in a headset, polo, shorts and clogs, with a company badge on a reel at
the hip. What makes yours yours is the outfit and the face you pull.

- **Talk**: hold V (push to talk; or open mic, or mic off, in the pause menu). Your founder's mouth moves with what
  your crew actually hears; when you stop, it closes. Crewmates look at whoever is talking.
- **Faces**: 1 deadpan, 2 pleased, 3 suspicious, 4 panic. You can talk while squinting or smiling.
- **Outfit**: four palettes (mint/navy is the default), any body and polo swatch, and a hat: bare head, a knitted
  beanie or the harbour company cap. Pick on the title screen or in the pause menu; the preview shows it at once and
  your crew sees it change without a respawn. It is saved, and it comes back when you rejoin.
- **Badge**: HOLD B to hold it out. Your crew sees the card face-out with your name and picture (your Steam name and
  avatar when Steam is running, otherwise your session name and initials); a crewmate's eyes go to a badge held out
  to them. You see your own card rise at the bottom of the screen.
- **Clocking in**: hold the badge out at the contract terminal while an order runs. You become the order's
  operator: the work order says OPERATOR: YOUR NAME for everyone, and the job's done line names you. It is a
  flourish, not a payout: the pay is the same whoever clocks in, scanning again does nothing new, and solo works the
  same way. Anything that takes your hands (carrying, climbing, swimming, the crane, the winch) lowers the badge.

## Failure and recovery

| What goes wrong | What the player sees and hears | Recovery |
|---|---|---|
| Inlet near the surface | the pump pitch rises, coughs; the hose shudders; FLOW drops; TEMP climbs | lower the head: hold it, re-latch it lower, or float it |
| Prime lost | silence from the pump, FLOW 0, the primer lever lights, a terminal alert | re-submerge the inlet, hold E on the primer |
| Rack overheats | TEMP gauge red, status light amber (THROTTLED) then red (TRIPPED), fans howl then stop | more cooling, or wait: the rack restarts at 60 °C and the job continues |
| Rush timer runs out | "RUSH FAILED: NO PAY", the offer stays | retry; standard jobs are always there |
| Hose over-stretched | the head is yanked out of your hands with a snap of the hose | pay out more line at the reel |
| Intake head lost below the dock | it floats on its hose (foam cap) | reel in (HOLD Q at the crank): the hose drags it back up |
| Heavy prop dropped in the mud or deep water | it lies where it fell (host physics) | re-hook it with the crane, or the $40 salvage call-out returns it to its pad |
| Player in the water or stranded below the dock | the life vest floats you at the surface; you swim slowly | the ladder in the middle of the raft's north end; **HOLD R for 3 s**: the quay winch hauls you back to the float |
| Player disconnects holding something | — | the host drops it at their last valid position, so it stays reachable |
| Host quits | guests return to the title screen with the reason | the host's autosave keeps the harbour; "CONTINUE HARBOUR" brings it back |

## Controls (keyboard and mouse)

As built (2026-12-03; the HUD's bottom line repeats the essentials):

| Input | Action |
|---|---|
| WASD, mouse | move, look; W/S climbs the ladder without moving the view |
| Space on a ladder | jump away from the rungs |
| Shift | run |
| Space | jump |
| E | grab, latch or interact; HOLD E to prime the pump or pay out hose; E mounts the dock ladder |
| E / left-click, Q while carrying hardware | place or assemble, rotate |
| 1–5 | select a hotbar slot, or press it again to empty your hand |
| F8 | edit post processing over the live raft view |
| Q (HOLD) at a reel | reel hose in |
| G or LMB | drop what you hold |
| RMB | throw what you hold (the float crate goes over the side this way) |
| F or middle mouse | point: your avatar points, and a ping marker shows everyone the spot |
| R (HOLD 3 s) | the recovery winch hauls you up onto the float from anywhere (water, mud, spit, boat) |
| B (HOLD) | hold your badge out; at the contract terminal, clock in as the order's operator |
| 1 / 2 / 3 / 4 | expression: deadpan / pleased / suspicious / panic |
| V (HOLD) | push to talk (open mic and mic off in the pause menu's VOICE) |
| Esc | pause menu (wardrobe, voice); closes the terminal |
| F1 | hide the HUD (screenshots) |
| Crane | at the console beside the crane: E take the controls; A/D slew, W/S boom (W lowers the jib and reaches out, 3.9-11.3 m), R/F hook up/down, E hook on/off (over the yellow pad: couple), Q leave |

The crew list is always on screen (top right, player colours). Planned but not built: Tab crew panel, Alt free cursor.

## Co-op interactions and crew size

- **Presence**: every player is a founder, with their own colours and hat, a name tag, eyes and head that follow
  who is talking and what they hold, a mouth that moves with their voice, a face they choose, a badge they can hold
  out, and pointing with a world ping.
- **Holding is shared state**: anything one player holds, the others see in their hands, on its hose.
- **Fluid roles**: nothing is class-locked. The physical layout invites splits: reel, ladder, terminal, crane.
- **1 player**: brackets, reel locks, the crane and the recovery winch make every chore soloable.
- **2 players**: one holds while the other pays out; one operates the crane while the other spots from the float.
- **3-4 players**: a relay down the ladder; carrying the float crate together (two carriers move at normal speed);
  one on the terminal calling the gauges. Pay does not scale with crew size; chores just get faster.

## Decision log

- 2026-12-02 (build): the floating intake drifts into an **intake sump** off the float's north-west corner (a bowl in
  the bed, floor −5.2 m) and reel 2 free-spools behind it. Before, it drifted across the deck, "grounded" on the
  float and lost the prime in the slice run.
- 2026-12-02 (build): the quay **winch** moved to (−1.15, −5.7): at (0, −5.4) its post blocked the gangway foot and the
  float crate could not be carried down.
- 2026-12-02 (build): the piling **ladder** is mounted with E (it was a walk-into volume that was easy to miss) and
  climbing up past the deck steps you off onto the float.
- 2026-12-02 (build): the **workboat** sits 0.55 m higher (deck −1.65 m) in a hollow scooped out of the east berm.
  With the forged boat in, the deck showed under water when the spit opened (sea −2.07 m) and the berm ran through the
  bow. Now the deck is clear by 0.4 m when you can first walk out.
- 2026-12-02 (build): with no water reaching the pump, the racks trip-cycle and jobs crawl at about a quarter speed
  ("limp mode", see the cooling model); the sea does not move. A dry rig is a problem, not a softlock.

- 2026-12-02: pump curve changed from linear to a shouldered power curve (exponent 0.35) after `pacing.py` showed the
  linear curve stabilising just above the surface, so the first failure never happened.
- 2026-12-02: low bracket raised to −1.75 m so the improvised fix fails at ~1.6 m, just after the floating intake
  normally arrives; the float visibly outlasts the crew's own fix.
- 2026-12-02: the crane gained a reach control (W/S boom, R/F hook). With slew and hoist only, the hook traces a
  single circle and cannot reach both the cradle on the boat (4 m) and the float's pump pad (10 m) (`layout.json`).
- 2026-12-02: the intake head floats (foam-filled cap). A free head that sank on its hose would dangle a metre or more
  down and quietly solve the first failure. Floating, it gulps air at the surface: it must be latched or held under,
  which is the chore the floating intake retires.
