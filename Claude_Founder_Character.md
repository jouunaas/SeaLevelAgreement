# Build the playable founder for Sea Level Agreement

Work inside the existing game. I’m dropping the segmented Tripo character export into this project. Make this exact character playable from the normal lobby through the harbour, with a working body and face rig, voice-driven mouth, gaze, emotes, player colours, swappable hats and a physical Steam employee badge. Own implementation, art direction, integration and playtesting. Carry the work through a playable build.

## Start with our working pipelines

Read the project’s agent instructions and existing design/handoff docs. Follow the established sibling-project paths to **SaunaWeekend and Moneybin**. Inspect both projects’ character and prop pipelines, including their Blender automation, export presets, Unity importers, assembly scripts, working prefabs and in-game capture tools. In SaunaWeekend specifically, trace a working character from its Blender eye and face controls through exported shapes, animation layers, gaze, emotes and voice playback. In Moneybin inspect the current facial animation test scene if present, plus the proven prop attachment, interaction and multiplayer workflows. Open the relevant scenes or prefabs and identify which implementation actually runs. Use the best working pieces together inside this project. Keep the donor projects untouched. Record actual source paths, adopted components and adaptations in one short handoff.

Locate the real model export and inspect it in Blender. The rainbow screenshot shows part boundaries. The intended look is the latest mint founder front/side and face references, with a clean navy polo, charcoal shorts, cream clogs, orange headset and reel, dark teal irises, sculpted lids and a single upper tooth. Preserve the supplied mesh’s recognisable proportions and use its actual rest pose. Keep the source export intact. If the mesh is missing, identify the exact missing input, then complete whatever donor discovery and integration work can be verified independently.

## Build from the pieces

- Map the imported objects to body, eyes, lids, mouth interior, tooth, tongue, clothing, shoes, headset, reel and card, checking names against geometry. Inspect normals, shared borders, UVs and deformation loops. Keep sound topology. Repair local defects such as disconnected lip corners, intersecting lids or exposed seams where deformation reveals them.
- Use the existing Blender character pipeline to skin the body, sleeves and shorts. Keep eyes independently aimable, rigid parts correctly attached, and the badge free to move. Pose-test walking, crouching, head turns, carrying a pump hose and showing the badge. Check the armpits, shirt hem and headset at the extremes. Save editable Blender sources and verify a re-export preserves Unity bindings and socket positions.
- Assign materials by part or reusable masks. Give skin soft matte shading, eyes controlled highlights, the polo a subtle knit, clogs a rubber finish and the badge a legible printed face. Judge the result under the actual harbour light at teammate distance as well as close-up.

## Give the player a face worth watching

Adapt SaunaWeekend’s proven facial setup to this noseless bean head. Fit the controls to this character’s spheres, lids, mouth and proportions. Build independent left/right blinks, lid height and squint, coordinated eye aim, jaw opening, lip seal, smile/frown and the useful speech shapes supported by our pipeline. Retain the single tooth on the upper jaw and a tongue inside a real mouth cavity. The exported open mouth is a modeling pose. Give the avatar a comfortable closed-mouth idle and an optional half-lidded deadpan expression.

Drive speech through the game’s actual voice chat. Bind the local avatar to its own transmitted voice and remote avatars to their corresponding speakers. Use available visemes or the donor’s smoothed speech envelope with tuned opening, peaks and release. Honour push-to-talk and the game’s mute semantics. Silence must settle cleanly. Avoid double-driving the host or animating every player from one microphone. Preserve the existing voice transport.

Coordinate gaze, blinks, emotes and speech through the existing animation layers. Have eyes lead a small head turn when attention shifts to a nearby speaker, a held tool or the badge someone is presenting. Limit eye and neck angles, hold targets long enough to read, release them naturally, and stagger idle blinks between players. Give players selectable deadpan, pleased, suspicious and panic expressions through the existing input/UI. Let someone talk while squinting or smiling, then return smoothly to idle. Test the combined controls at intermediate weights as well as extremes. Watch for exposed gaps, clipping and eyelids cutting through eyeballs.

## Make four crew members easy to distinguish

Expose player-selectable **body colour and polo colour** in the existing lobby/customization UI. Use shared tintable materials with per-avatar overrides following the render pipeline already in use. Tint exposed head, arms, hands and legs consistently. Protect eyes, lids’ relationship to skin colour, pupils, teeth, tongue, badge portrait and other fixed details. Ship four coordinated starting palettes, including the original mint/navy look. Give a fresh crew distinguishable defaults and make manual choices preview immediately. Check all four together in sun and shadow.

**Make hats changeable on the finished character.** Add a stable head socket and use the actual donor prop pipeline to author or adapt at least two wearable hats, such as a low beanie and a company cap, plus a bare-head option. Expose hat selection alongside colours. I should be able to switch hats after spawning, while friends watch, without respawning, rebuilding the character or resetting the face. Fit each hat against the dome, earcup and headband; use per-hat offsets or hide only the covered headset section where necessary. Keep eyes and lids visible through emotes and head turns. Make the next hat addable as a catalog entry with its prefab, icon and fit data.

Save local appearance choices with the game’s existing profile system. Replicate stable palette/colour values and hat IDs per player using its existing network state. Restore on reconnect, late join and scene transition. One player changing colour or hats must affect only that avatar. Handle unknown or removed hat IDs with the bare-head fallback.

## Give the employee badge a job

Keep the orange reel anchored at the hip. The card should swing under movement, settle at rest, and stay attached as players sprint, jump or turn. Use a short constrained tether with damping and limited collision, or the donor’s equivalent. Let the player hold an input to pull the card forward and present it face-out to a teammate or reader, then retract it on release. Handle interruptions such as picking up a two-handed tool, leaving the lobby or disconnecting. Replicate the presentation state and let observers simulate cosmetic swing locally.

Print the owner’s **Steam persona name and avatar** on the physical card using the project’s existing Steam identity integration. Resolve each owner from the authenticated session identity. Cache portraits, handle delayed loads and long names, and use a session name and initials while offline or waiting. Verify the badge shown by a remote player displays that player. Make the card readable at inspection distance using the established Moneybin-derived visual style.

Implement one harbour use through the normal interaction system: presenting a badge at the contract terminal clocks the player in as the operator for that order. Show the operator’s name on the terminal and preserve the crew’s shared payout. Have the host validate proximity, ownership and current contract state, and make repeated scans safe. Fit this to the existing contract flow and keep solo play viable.

## Definition of done

Launch through the real game entry point. Test host and remote client together: talk over one another, blink, emote while speaking, look at a presented badge, swap hats and recolour one avatar while the other keeps its appearance. Scan a badge, transition scenes, and join an existing session after customization. Exercise four visual combinations together and inspect from gameplay distance. Check offline identity fallback separately from live Steam identities. Record which checks used real voice, authenticated Steam accounts, independent clients or local fixtures.

Capture the finished avatar in harbour lighting, a close-up of speech and blink in motion, two players showing badges, and the hat/colour choices. Use the captures to find and fix the most visible issues. Deliver the editable rig and sources, runtime character and prop prefabs, playable build, controls, reproducible test steps, and a short explanation of how to add a hat or palette. State precisely which live multiplayer or Steam behaviours remain unverified if the environment prevents testing them.
