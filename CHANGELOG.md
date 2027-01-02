# Palisade changelog

[Download the 1.6.0 playtest](https://github.com/Leopodeo/NOAirborneCarrier/releases/download/v1.6.0/NOAirborneCarrier-1.6.0.zip) · [Pilot guide](README.md#first-flight) · [Compare with 1.5.1](https://github.com/Leopodeo/NOAirborneCarrier/compare/v1.5.1...v1.6.0)

## 1.6.0 · Command bridge

- Added an angled captain's console with seven pages. Hold Alt to operate the display, mirror it onto the center screen or tap an existing instrument to open its controls. Added working pedestal keypads and dials, overhead fuel valves, master caution, emergency power, guarded controls and a startup check.
- Select an accessible aircraft, edit its weapons and fuel, save a preset or assign a fit to one berth or matching aircraft. A confirmed Deploy All uses assigned fits. Each lift can run independently. Added eight selectable camera views sharing one feed.
- Added Strike Selected, automatic wing management under a human pilot, a live escort roster, queued individual recalls and recall all. Select hostile tracks in the game or on the PPI. Issued orders keep their targets until retasked or cancelled, subject to tracking and weapon checks.
- Selecting a friendly carrier on the spawn map opens the native aircraft picker. It uses real available berths, station options and a fuel slider. Requisition draws an existing airframe and charges only for stores. A missing preview stand falls back to the carrier editor.
- Tarantulas and Ibises can land on the upper lift, lower 90 cm and transfer containers down a roller ramp into storage. Both lower hangars remain available. Insert opens the ramp and raises the lift after service. The crew proceeds automatically after six seconds at either prompt.
- Added individual magazine, gun and laser controls, live drum cycling, engineering diagnostics, damage inspection, electrical and fuel readouts, warnings, waypoint flight, variable orbits, flap and brake controls, and a straight resupply hold.
- Separated engine hit paths and added ten independent weapon damage zones. Reduced armor around external systems while retaining protection against a single light center hit.
- A fresh runway spawn now has a starting charge. The center radar stays visible as you designate targets. Use CAM → TGT for target video. Tap the SYS airframe diagram or a numbered engine to inspect it.
- Rebalanced center blast resistance. The Argus 127 mm and Dynamo 155 mm guns can engage a tracked hostile AC-91 in addition to the ships' existing defenses.
- Applied the mixed-resolution texture build, retaining full-size cockpit labels and central fuselage maps.
- Private deck protocol 9 requires matching versions. Singleplayer is the primary target. See the pilot guide for multiplayer differences.

## 1.5.1 · Revolver magazines

- Expanded each VLS bank from 16 to 20 rounds. The 16 drums now hold 80 missiles. A full set of wing rails brings the total to 88. The loadout price and mass include the extra rounds.
- Staggered launches in each bank by at least 0.85 seconds. The hatch shuts before the drum retracts, turns 72° and locks under the next round. Each drum takes 3.8 seconds to cycle. Separate banks can fire together.
- Added sounds for the latch, magazine drive and lock. Replenishing a partly spent magazine now turns the drum back to the loaded chamber. The new hatches are numbered 01 through 80.

## 1.5.0 · Flight operations and resupply

- Accelerated both hangars, including shutter travel, loaded and empty lift strokes, servicing, stowage and emergency returns. The doors stay open for a batch. Single launches retain the five-second follow-up window.
- Added local named presets for guest aircraft, the Palisade and complete two-bay plans. The library stores exact fuel, equipment and empty berths. You can include the carrier fit when saving a wing.
- Detect compatible third-party aircraft registered with the game. The air wing planner now has a **More aircraft** picker when extra types are available. Each uses its own dimensions, stores and speeds. The lift keeps each aircraft at full scale.
- Added a dorsal cargo lift for Tarantula and Ibis deliveries. Hold station with the cargo director to transfer fuel and ammunition. Both lower hangars remain operational. The upper platform has its own doors, warning lights and cargo animation.
- Replaced the fixed VLS layout with 16 rotating four-round drums. They index after launch, show empty chambers and return to position when rearmed. Capacity is unchanged.
- Updated the experimental private deck link to protocol 8. The link maps guest aircraft by registration key, rejects mismatched catalogues and mirrors the upper lift and supply deliveries. Update every participant together.

## Earlier playtests

[Download the 1.4.1 playtest](https://github.com/Leopodeo/NOAirborneCarrier/releases/download/v1.4.1/NOAirborneCarrier-1.4.1.zip) · [Pilot guide](README.md#first-flight) · [Compare with v1.3.0](https://github.com/Leopodeo/NOAirborneCarrier/compare/v1.3.0...v1.4.1)

This release includes all changes since the [1.3.0 playtest](https://github.com/Leopodeo/NOAirborneCarrier/releases/tag/v1.3.0). Versions 1.3.1 and 1.4.0 were intermediate builds.

## 1.4.1 · Armor and airfields

### Stronger airframe

- Reinforced the center keel, command section, engine plenums, hangars and inner wing spars. Each of the 52 structural sections now has its own armor settings for penetration, blast and fire damage.
- Fixed the vulnerability that let a single AGM-48 hit through the center of mass destroy a healthy carrier. In a scripted overhead strike, the first hit left 94.7% keel health. Six hits left 63.3%. Six hits from below in a separate trial left 71.2%.
- Concentrated fire still matters. In a separate gun trial, the keel shrugged off 100 center hits from the Cricket’s 12.7 mm guns. Another 100 hits from the 20 mm rotary cannon brought it down to 62%.
- The keel and command section are still critical. Damage can disable a bay, cost an engine or tear off part of a wing. Hard landings and collisions retain their full impact damage. Stock aircraft keep their original armor.

### Launch from more bases

The Free Flight survey found **27 eligible fixed fields** across both factions. You can fly from the ones your side controls, subject to mission rules, available funds and traffic.

| Map | Runway starts | Air starts | Total | Try it at |
| --- | ---: | ---: | ---: | --- |
| Heartland | 4 | 4 | 8 | Agrapol Airbase |
| Ignus Archipelago | 5 | 5 | 10 | Harmony Sands Airstrip |
| Inverno Highlands | 0 | 9 | 9 | Red Belt Airstrip |

- Removed the 400 m minimum for air starts. The aircraft picker, Operations panel and AI patrol orders now support short and landing-only strips, hangar-only sites and fixed vertical landing pads. Bare strips can offer an AC-91 air start without giving other aircraft a working hangar.
- Fixed permanent holds at fields such as Harmony Sands. If buildings, terrain or uneven shoulders make every runway unsafe, the carrier starts airborne. Queued departures, inbound traffic and movable obstructions still cause a hold on a suitable runway.
- Air starts now head toward the map center where possible. The game checks the first 4,350 m of flight and tries up to six altitudes, 525 m apart. If all are blocked, it waits.
- Fixed **CALL AI AC-91** disappearing when the game refreshed airbase icons. The button follows the selected friendly field through a refresh.
- Ships, unclaimed or disabled bases, and fields that have lost all their hangars remain unavailable.

## 1.4.0 · Weapons and autonomous patrols

### Weapons and loadouts

- Added **64 vertical launch cells** in four banks of 16. The default **Airborne command** fit carries 72 missiles including eight on the wing rails.
- Each bank takes one type. Choose AAM-36 Scimitar, AAM-29 Scythe, ARAD-116, AGM-68, AGM-99, AShM-300 or ALM-C450. Each cell has its own hatch and launch sequence. The game tracks the cost, ammunition and mass of individual rounds and restores the correct orientation on rearm.
- Expanded the aircraft from five to nine loadout stations. Added **Fleet air defence**, **Standoff strike** and **Maritime strike** alongside **Airborne command**, **Electronic support** and **Ferry**. The AI uses a mission-legal fit when the game requests automatic equipment.
- The loadout panel shows the number of loaded cells and places matching port and starboard stations side by side. **Link banks** starts off so you can mix missiles. **Link pylon edits** stays independent.
- Existing five-station mission and player loadouts retain their radar and pylon choices. Exact matches for the old command and electronic support presets gain their new banks where permitted. Other custom fits and Ferry start with empty banks.

### Automatic missile defence

- Added a defensive laser with independently aimed upper and lower optical heads sharing one beam and the aircraft’s electrical supply. Four 30 mm C-RAM rotary guns carry 1,500 rounds each.
- Both systems guard player and AI carriers automatically with the gear up. They need a track and a clear firing arc. Power, heat, damage and ammunition limit protection.
- Fixed gun initialization on spawned carriers. The fire director checks the hull and the full travel of both doors and lifts before assigning targets and firing bursts.
- Added recessed laser optics, mechanical gun pivots, cooling grilles, hollow muzzles and textured paint and metal finishes. Repositioned the VLS banks to clear vents and access panels.
- The cockpit weapons display now shows laser status, remaining C-RAM ammunition and up to eight weapon groups at a time. It keeps the selected group visible on mixed loadouts.

### AI carrier and air wing

- AI carriers now launch and manage their own escorts. They aim to keep two aircraft on station in quiet air and four to eight during a threat, depending on available aircraft and contacts.
- The crew checks actual equipment, fuel, berth access and mission restrictions. It gives the caller time to take a seat, yields to approaching pilots and manual lift orders, and can call escorts back for fuel, weapons or stowage.
- Escorts prioritize threats to the carrier. The carrier uses radar and HQ tracks to engage suitable air, ground, radar and ship targets with conventional weapons. It checks for friendlies and shots already in flight.
- The pilot checks the full orbit for known air defences and map boundaries, looks ahead for terrain, and can break away from threats. Routine course corrections near a map edge no longer trigger a combat scramble. AI bank angles leave more margin for lift operations.
- **Operations** shows the patrol state. The AI respects course orders unless a threat requires a response. Low fuel or serious structural damage prompts a return toward friendly airspace. Landing still requires a pilot.
- Taking the pilot seat gives you control of new launches and offensive fire. Close defence remains automatic. The two training flights keep their scripted sequences.

### Private multiplayer

- Updated the private deck protocol from **6 to 7** for the larger loadouts, patrol state, laser target and status, gun positions and ammunition. The host controls the wing and firing decisions. Update the host and all clients together.

## 1.3.1 · Air starts from the aircraft picker

- Added **AIR START** to the normal map selection for friendly fields without a suitable heavy runway. The carrier starts with gear up at 145 m/s (522 km/h) at least 2,600 m above the field. Your selected fuel, stores and hangar plan carry over.
- Reduced the minimum runway width for ground starts from 50 m to 40 m. Runways must be level, at least 1,850 m long and able to support all six bogies. Strips under 50 m get extra shoulder checks. AI patrols start airborne.
- Version 1.4.1 expands this feature to more field types and resolves permanent obstructions.

## Test coverage

Singleplayer checks used Nuclear Option 0.35.4 on Windows. The map trials included a player departure on each map and a custom mixed wing at Harmony Sands. Earlier trials covered all six carrier presets, launches and rearming for all seven internal missile types, escort deployment and a controlled six-missile interception. The damage figures come from scripted hits through the center of mass. Results in combat will vary.

Private multiplayer is experimental and disabled by default. The new systems have not been verified in multiplayer. Keep the mod out of public lobbies.
