# AC-91 Palisade

**[Download the 1.6.0 playtest](https://github.com/Leopodeo/NOAirborneCarrier/releases/download/v1.6.0/NOAirborneCarrier-1.6.0.zip)** · [Changelog](CHANGELOG.md) · [Pilot guide](#first-flight) · [More carriers to come](#more-carriers-to-come) · [Build from source](#build-from-source) · [Report a bug](https://github.com/Leopodeo/NOAirborneCarrier/issues/new)

![AC-91 Palisade on patrol above the clouds](Gallery/patrol.png)

The **AC-91 Palisade** is the first aircraft in the Flying Carrier Mod for Nuclear Option. Fly a 268-metre, eight-engine carrier, launch escorts from its two independent hangars, or take the controls of a returning aircraft and catch a moving lift in mid-air.

## Quick install

Use Nuclear Option 0.35.4 on Windows with BepInEx 5.4.23.4. Close the game, extract **NOAirborneCarrier-1.6.0.zip** and merge its BepInEx folder into the game directory. Choose the named mod ZIP under [Releases](https://github.com/Leopodeo/NOAirborneCarrier/releases). GitHub’s automatic source archives lack the flight assets.

**New in 1.6.0** · Hold **Alt** and click the captain’s console to launch aircraft, assign strikes, edit loadouts and inspect damage. Pilots can requisition an aircraft from the carrier on the map. Tarantulas and Ibises can land on the upper lift to deliver supplies.

[Changes since 1.5.1](CHANGELOG.md) · [Cockpit controls](#command-terminal) · [Flight director](Docs/FlightDirector.md) · [Carrier requisitions](Docs/CarrierPicker.md) · [Damage model](Docs/ComponentDamage.md) · [Airborne resupply](#deliver-supplies-in-flight)

| Select an aircraft and launch | Inspect an engine or airframe section |
| --- | --- |
| ![Seven-page command console showing the port hangar](Gallery/command-deck.png) | ![Engineering details beside the interactive damage diagram](Gallery/command-damage.png) |

[Watch the launcher cycle](Gallery/revolver-vls.mp4)

| Vertical launch | Defensive laser | 30 mm C-RAM |
| --- | --- | --- |
| ![Missile leaving an open VLS cell](Gallery/vls-launch.png) | ![Upper laser head with recessed optics](Gallery/laser.png) | ![One of four rotary gun mounts](Gallery/cram.png) |

## Aboard Palisade

| Flight deck and lift monitor | Folded fighters on the overhead rails |
| --- | --- |
| ![Cockpit with the live lift camera](Gallery/cockpit.png) | ![Aircraft stowed in the hangar](Gallery/hangar.png) |
| **Plan the air wing in the mission editor** | **Launch escorts below the wing** |
| ![Hangar editor](Gallery/editor.png) | ![Escorts separating from the carrier](Gallery/escort.png) |

### Recover, rearm and fly again

Approach from behind and below with gear up. Fly the HUD cues or use approach assist. The lift brings you inside for fuel and stores. When the ready cue appears, press your gear control to redeploy.

| 01 · Follow the diamond | 02 · Catch the lift |
| --- | --- |
| ![Pilot on approach](Gallery/approach.png) | ![External view of the pickup](Gallery/hook.png) |
| **03 · Ride into the bay** | **04 · Wait for service** |
| ![Inside the port bay](Gallery/inside.png) | ![Pilot ready to redeploy](Gallery/ready.png) |

![Fighter clearing the open bay](Gallery/release.png)

### Resupply from above

A Tarantula or Ibis can deliver supplies while the lower hangars remain available for launch and recovery. [Follow the approach guide](#deliver-supplies-in-flight) to make the transfer.

| VL-49 Tarantula | UH-90 Ibis |
| --- | --- |
| ![Tarantula at the lowered cargo platform](Gallery/tarantula-lift.png) | ![Ibis unloading a container down the rollers](Gallery/ibis-lift.png) |

## More carriers to come

Palisade is the only playable carrier in this release. Three more are planned. These concept paintings show the different ways each design could carry aircraft. Dimensions and details may change.

| [AC-76 Breakwater](Gallery/breakwater.png) | [AC-48 Skyrack](Gallery/skyrack.png) | [AC-62 Haven](Gallery/haven.png) |
| --- | --- | --- |
| ![Breakwater concept](Gallery/breakwater.png) | ![Skyrack concept](Gallery/skyrack.png) | ![Haven concept](Gallery/haven.png) |
| A heavy transport with an internal hangar and a shared belly lift. | A twin-boom carrier with exposed fighter cradles. | A vertical-lift tender with a rooftop helicopter deck. |

![All four carriers at the same scale](Fleet-scale.png)

## Build from source

The C# plugin source is in [Src](Src). Build with PowerShell 7.6 and a local Windows installation of Nuclear Option 0.35.4 with BepInEx 5.4.23.4. The build references the game and loader assemblies in that installation.

1. Clone this repo and download the matching 1.6.0 playtest ZIP. Extract it to a separate directory.
2. Copy the six files named Palisade.* from the extracted BepInEx/plugins/NOAirborneCarrier directory into Art. Keep the existing files in Art. The large textures and flight geometry ship with the release.
3. From the repository root, run the following commands. Adjust the Steam path to match your installation.

```powershell
$game = 'C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option'
& ./Tools/Build.ps1 -Game $game
& ./Tools/VerifyResources.ps1
```

The Build folder contains the compiled plugin and six flight assets. To install, close the game and copy these seven files to BepInEx/plugins/NOAirborneCarrier. To regenerate the original startup turntable from the flight geometry, run Tools/BootTurntable.ps1 before compiling.

## First flight

Open **Singleplayer** and select the **Free Flight** tab. If the game opens on **Recent**, switch tabs first. Choose an exercise to start in the air with the correct aircraft and equipment.

The controls below use the mod defaults. Existing installs keep **Operations** and **Couple** in `BepInEx/config/no.airbornecarrier.palisade.cfg`. Substitute your own bindings for **End** and **Insert**. The cockpit always uses **Alt**.

- **AC-91 Recovery** puts you in a CI-22 behind Palisade One, short of fuel and ammunition. Keep the gear up. Fly the diamond or press **Insert** for assist. Once the lift seals and service finishes, press **G** to fly again.
- **AC-91 Command** starts you in the carrier with heading hold engaged. Look down at the panel in cockpit view, hold **Alt**, select **STBD**, click **ARM** and click the red **RELEASE** button within ten seconds. Press **BAY** below the radar to watch the Q-4D leave.

These two exercises live in the mod. They leave the game's default flight and your saved missions alone.

## Starting from an airfield

Choose **Free Flight** on **Heartland**, **Ignus Archipelago** or **Inverno Highlands**. Join a faction, select a friendly fixed field on the map and pick **AC-91 Palisade** in the regular aircraft list. Choose fuel, stores and the optional **Hangar** plan, then press **Fly**.

- A **runway number** means you start on the ground. The AC-91 needs at least 1,850 m of level runway, 40 m of width, supported wheel tracks and clearance for the full wing. Traffic can delay departure.
- **AIR START** puts you at 145 m/s (522 km/h) with gear up at least 2,600 m above the field. This covers short strips, uneven shoulders, fixed obstacles in the wing path and sites without a conventional runway. The game checks the initial flight path for obstacles before launch. AI patrols always start airborne.
- Custom fields can provide a working hangar, a runway or a vertical landing pad. A field with all its hangars knocked out stays closed. Mission restrictions, ownership and allocation still apply. Ships and unclaimed fields are excluded.

**Cockpit startup.** A fresh runway start has a 30% battery reserve. The center screen waits for your first throttle input. Advance the throttle or use the engine control. A rotating Palisade appears behind the startup text. The flight displays come online as the sequence finishes. An airborne start goes straight to the instruments.

The airframe costs $475m. Check the map quote for the cost of the selected radar, pylons and missile banks. The map shows the cost of a guest flight separately. Leave enough in your allocation for both when calling an AI patrol.

**Call an AI carrier.** Select a friendly home airfield on the spawn map. **CALL AI AC-91** sends up a patrol with the default fit in one click. For a custom patrol, select **Edit** beside the call button first.

- **AC-91 Kit** lets you change the carrier's role, equipment on each of its nine stations and fuel percentage.
- **Hangar** opens both bays. Set the mix, fuel and stores for each aircraft and reserve empty recovery positions. Each bay can carry a different mix.
- **Apply** commits an edit to this order. **Cancel** discards that edit. **Done** collapses the choices. Changing airfields clears the draft. No money changes hands until you call the carrier. Check the carrier price on the top line and the separate flight quote below, then select **CALL AI AC-91**.

**Fly from the carrier.** After the carrier appears, follow its map line and select a flight, for example **FLY CI-22**. If an allied carrier is already up, skip the call and select a flight from it. The camera follows the lift down. Press **Insert** before release to cancel and return to the map. At release, you take control below the fuselage, moving with the carrier.

**Runway technique.** On Heartland, try **North Boscali** or **Agrapol** with 65% fuel. Use North Boscali for a full-fuel, 16-Vortex departure. Hold brakes for about six seconds at full throttle, release, and ease the nose up near 280 km/h. Aim for roughly six degrees of pitch. Retract the gear once climbing. Clear the runway before commanding a turn. Maris and Vigil Cay have shorter qualifying runways. Traffic, blocked approaches and damaged facilities can prevent a start.

**Requisition from the carrier.** On the spawn map, click the friendly Palisade and choose **Select Aircraft**, or press **AC-91 SELECT AIRCRAFT** on its moving marker. The standard selector shows aircraft that can reach a lift. Its arrows step through available berths. Set fuel and stations, then press **Requisition**. The Palisade supplies the airframe. Only fitted stores count toward your allocation. A mission without a friendly preview stand uses the per-bay editor instead. The quick FLY rows remain available.

## Damage and survivability

The 52 airframe sections now have 10 additional damageable equipment modules. Each engine has a separate path through the intakes and casing. Losing one C-RAM mount, laser head or VLS bank takes that unit offline at 25% health or below. The keel and command section can absorb light hits. Direct missile hits on an intake can shut that engine down. Tracked, low overflights can draw main battery fire from Argus and Dynamo. Loss of either one is fatal. The two hangars and inner spars have their own protection. Damage to a door can shut down a single bay. Losing an engine, a control surface or an outer panel still affects flight. Watch the engine indicators and bay status after an attack. Hard landings and collisions retain their full impact damage.

## Return to the hangar

1. **Join from behind and below.** Use a friendly carrier with a free berth for your aircraft type. Line up with its flight path, retract your landing gear and aim roughly 45 m below the lift at 300 m astern. The guidance display appears automatically. A clear inbound lane opens its doors and pays out the pickup head. After a new launch, give the lift 32 seconds to clear before rejoining.
2. **Fly the diamond toward the center.** Follow the direction and distance cues. The signed speed is closure along the carrier's track. A positive value means you are gaining. Reduce closure to single digits as you approach, match the carrier's bank and stay just under the pickup. You can hand-fly the whole approach. **Insert** couples the approach assist. Press it again to wave off.
3. **Let the winch catch you.** The pickup works with gear up and a clear flight path. Once it catches, the winch matches attitude, the latch closes and the rail lifts your aircraft 21.5 m. The doors close and the engines are secured. The pilot and aircraft stay together.
4. **Wait for service.** After roughly four seconds the carrier replenishes fuel to the sortie setting and rearms eligible stores. Fuel leaks, low carrier fuel, the remaining magazine and your allocation can limit service. The carrier keeps 15 tonnes of reserve fuel. It supplies conventional stores and countermeasures. A partial service warning identifies the limiting resource.
5. **Leave when ready.** Wait inside as long as needed. Press your normal **Gear** control (shown as **G** on the test setup) to redeploy. The doors open and the lift lowers the same aircraft, restarts the engines and releases it clear of the belly. **Insert** also works. To finish the sortie, **hold Eject for 1.35 seconds** at the ready cue. The display reads your current bindings, including modifiers such as **Ctrl+Shift+E**. The aircraft stays aboard and you return to the game's spawn map. In free flight, Eject has its normal meaning. If a departing lift encounters traffic or unsafe flight conditions, it retracts, reseals and waits for a new launch command. A hangar failure while docked triggers emergency lowering.

The two lifts can work simultaneously. The carrier needs a stable attitude, working deck power, intact shutters, gear up and at least 260 m of ground clearance. On a guided carrier, order the port and starboard escorts home independently, including while orbiting. Select **Recover AI** for each bay or use the lower BAY switch on each selected side. The director manages airspeed. Aircraft with different speed limits may take the hook at different times.

## Deliver supplies in flight

Load a **VL-49 Tarantula** or **UH-90 Ibis** with ammunition or fuel in Custom Cargo. Put the supplies nearest the rear ramp. The AC-91 needs room for the incoming supplies, working deck power, a healthy keel, its own gear up and more than 260 m of ground clearance. Both lower hangars remain available throughout delivery.

### Landing a transport in singleplayer

1. The captain can use **FLT → LIFT** to hold a straight track at 324 km/h. Approach the friendly carrier from behind and **above**. Match its heading, speed and bank. Lower the **transport's gear** and follow the diamond to the top lift. Aim to bring closure below 3.5 m/s and descend slower than 2.5 m/s.
2. Settle the wheels onto the platform. The lift secures the transport and lowers it 90 cm. The rotors stay above the carrier. Keep the engines running.
3. At **Open cargo ramp**, press **Insert** (the Couple binding) to unload. The ramp opens and each eligible container slides down the aft conveyor. Leave the normal cargo drop control alone. After unloading, the carrier services the transport using its available fuel and conventional stores.
4. At **Ready to raise**, press **Insert** again. The lift brings you back to deck level and releases the clamps. Climb clear when prompted. Retracting the transport's gear while secured triggers an emergency return and stops any unfinished transfers.

The carrier pilot can use **UNLOAD** and **RAISE** on the cockpit logistics page. Each step runs automatically after six seconds if no one presses the button. A package counts only when it reaches the storage end of the ramp.

### Hover deliveries

A connected **sling** takes priority over internal cargo. Hold the suspended container itself **4.5 m** above the platform. Experimental private multiplayer retains the hover handoff for internal cargo, with the aircraft centre **13 m** above the platform. Follow the diamond, hold steady for **1.5 seconds**, then climb clear when the transfer is confirmed.

Fuel goes to healthy tanks. Munitions fill up to 24 tonnes of service stores first, then eligible missile rails within the pilot's allocation. A partially used package is consumed whole. Unopened packages stay aboard.

## Launch one escort or the whole bay

On **DECK**, select the bay, then **DEPLOY ALL** and **CONFIRM ALL** within four seconds. The physical **ALL** key uses the same confirmation. You can also press **End** and choose **Deploy All** beside the single launch control. The lifts work independently, so you can run both queues at once. Each lift takes the next accessible aircraft with its own saved loadout and fuel. The shutters stay open between launches and close after the last aircraft. A one-off loadout edit applies only to a single launch.

**Cancel Deploy All** stops just that bay. In the cockpit, select the side and use its lower **BAY** switch to cancel. Aircraft already released keep flying. The usual clearance, fuel, power and damage limits still apply.

After a single launch the doors stay open while the lift returns. Once the carriage is home you have **five seconds** to launch again. The deck screen and Operations show the countdown. Another launch keeps the bay open. Otherwise it closes automatically.

## From the captain's seat

Look at the part of the panel you want to use, then **hold either Alt key**. The pointer appears where you are already looking. Hover to identify a control and left-click to use it. You can scroll over a lift selector without changing your zoom. Release Alt to return the mouse to flight controls. With virtual joystick enabled, use the usual Free Look or Center control to change the view afterward. The old instrument key is no longer needed.

### Command terminal

Look down and left of the radar. The seven keys below the glass match the touch tabs. **MIRROR** puts the same controls on the main screen. **RADAR** restores the scope. You can also tap the original deck, weapons, flight or engine display to open the corresponding controls on the main screen. These work without opening Operations.

| Page | What to do |
| --- | --- |
| DECK | Select PORT or STBD. Tap a reachable berth or use the arrows. Choose **ARM ONE** then **RELEASE**. **STOP** cancels a queue or waves off an inbound aircraft before capture. The selected lift has its own video button. |
| WING | Select known enemy tracks with the normal controls or tap the contacts on the radar. Tap **TGT** on the radar to open WING. **STRIKE SEL** sends those targets to the deployed aircraft and subsequent launches. Select new contacts and press it again to retask. Return to cover or faction orders to end the strike. **AUTO ON** delegates launch and recovery to the crew. Recall individual flights or confirm **RECALL ALL** to stop automatic launches and bring them home. |
| FIT | Pick the aircraft, change stations, toggle linked pairs, adjust fuel or load a saved kit. Edits immediately affect the next single dispatch. **ASSIGN** writes the change to one berth or matching aircraft in the idle hangars for batch launches. **RESET** restores the assigned kit. Save and delete named presets under **SAVED**. |
| WPN | Select a station, pin a VLS feed, check the 16 rotating magazines and monitor gun ammunition and laser temperature. The guarded ARM switch safes offensive stores. Defensive systems have their own switches. Rounds already committed to launch will clear the aircraft. |
| ENG | Use the engine, electrical, fuel, damage, logistics and caution pages. Select a fault to inspect it. Press **CAUT** to acknowledge. Shutdown takes two presses. **PWR** reconnects available generators and engine feeds and can restart ignition. The physical overhead engine switches control individual fuel valves. **LOG** also lets the captain operate the cargo ramp and lift. |
| FLT | Hold track, orbit left or right, change radius, select a destination on the map or the nearest friendly base, and fly **DIRECT**. The director holds track within 1 km. Approach and landing are manual. Use **MAN** to disengage. The page also controls gear, flaps, parking brake, split speed brake and transport speed hold. |
| CAM | Route either lift, either pickup hook, the top platform, landing view, rear view or VLS view to the main display. Tap **TGT** here to view an available target camera. Selecting a radar track keeps the radar visible. Only the selected external view runs. |

Scroll over the four knobs on the center pedestal to change track or radius, altitude, speed and radar range. Click a knob, type a value on the keypad and press **ENT** for direct entry. Enter altitude in metres and speed in km/h. Use the knob for orbit radius. **FIT** redirects the keypad to loadout entry, including fuel percentage. Releasing Alt cancels unconfirmed launch arming.

### Original panel controls

| Control | Function |
| --- | --- |
| PORT or STBD | Select a lift. Press the selected knob again for its camera. Scroll over a knob to change the escort loadout and reset ARM. |
| ARM, then red release | Send an AI escort from that lift. The interlock resets after ten seconds. |
| BAY softkey below the display | Show the selected lift on the display. Press again to return to radar. |
| BAY switch on the lower panel | Recall an AI escort, cancel an outgoing AI launch or wave off an approaching escort before capture. The label follows the current action. |
| NAV, RNG, SEN and ID | Switch between radar and flight director, adjust range, toggle the radar and show identification. |
| SYS | Check the 52 structural sections. Tap an engine or the airframe outline to inspect it on the command display. Select **ENG → DMG** for a list including all ten weapon modules. |
| HDG or ORB | Hold a course or enter an orbit above 60 m. Repeat the active mode or press **Insert** to resume manual flight. |
| FLT display | Select NAV to bring up the director. Use the minus and plus keys below the green targets to adjust track, altitude and speed. The carrier manages approach speed during recovery. |
| WPN, CM and flare switch | Select weapons and countermeasures or release flares. |
| GEN 1 to 4 | Connect or isolate opposing engine pairs 1/5, 2/6, 3/7 and 4/8. All four off leaves the battery powering the instruments. Restore a working pair to recharge. |
| BRT, flood and lamp test | Adjust instrument brightness and task lighting or test the annunciators. |

## Weapons and autonomous flight

Each of the four upper banks holds four five-round drums. After a launch the hatch closes, the drum drops into its housing, turns 72° and locks back into place. The same drum can fire again after 3.8 seconds. A rapid salvo uses the other drums in turn, spacing launches in each bank at least 0.85 seconds apart. Other banks can fire independently. The ammo counter deducts a round as soon as the shot is queued. A turn brings up a loaded chamber. Replacing spent missiles requires resupply.

The **Airborne command** fit carries an AESA radar and 88 missiles. Its four 20-cell vertical launch banks hold 40 AAM-36 Scimitars, 20 ARAD-116 anti-radar missiles and 20 AGM-68s. The wing rails carry four IRM-S2s and four MMR-S3s. Use **Standoff strike** for 40 cruise missiles plus 40 other surface-attack rounds, **Maritime strike** for ships, or **Fleet air defence** to cover the wing. Edit the banks individually or use **Link banks** for paired edits. Older custom fits may start with empty banks.

Two laser heads share one beam and the aircraft's electrical supply. Four 30 mm C-RAM mounts have 1,500 rounds each for the sortie. Both systems automatically defend the carrier against incoming missiles with the gear up. They need a track and a clear firing arc. Heat, electrical reserves, damage and ammunition limit protection.

**Leave an AI carrier in command** to have it launch a pair of escorts during a quiet patrol. Allow time for the startup delay, the lift and clearance below the aircraft. A threat raises the goal to four to eight airborne aircraft, depending on the contacts and the available wing. The crew uses actual berths, yields space to approaching pilots and cycles escorts through recovery. Taking the pilot seat gives you control over new launches and offensive fire. Automatic close defence stays active.

The AI crew searches for targets, fires conventional missiles at suitable contacts, and tries to keep the whole patrol orbit clear of known air defences. An immediate threat can override a manual course order. Check **Operations** for the patrol state. When low on fuel or badly damaged, the crew heads for friendly airspace. You still need to take over for landing. The two training exercises retain their scripted behaviour.

## Plan the air wing

**Mission Editor.** Place an **AC-91 Palisade**, select just that aircraft and open its aircraft options. Use the usual equipment and fuel controls for the carrier itself. Select **Hangar** to edit the aircraft it carries. A useful starting point for an airborne patrol is 2,600 m above terrain at 522 km/h with room to turn.

1. Select **Port** or **Starboard**. The map shows the actual tracks, nose to the left. Choose **Clear** to start with a bare bay. Add the CI-22 Cricket, Q-4D Hammerhead, T/A-30 Compass and FS-20 Vortex in any combination that fits. The deck percentage includes reserved space. Aircraft need a continuous stretch of rail, so a partially full bay can still have no space for a particular type.
2. Select a numbered aircraft. The arrows cycle presets. Press the name for a list. Select a station to see legal stores, mass and price. Change fuel in five-point steps. **Link pylon edits** applies your next station change to both sides when supported. Switch it off for an asymmetric load.
3. **Copy stores to all** applies that configuration to the same aircraft type in both bays. **Fill** repeats the selected berth in this bay until another one would not fit. **Keep empty** reserves that space for a returning aircraft. **Remove** frees the space.
4. Choose **Apply**, then save the mission normally. **Cancel** discards the current edit. Each Palisade keeps its own plan. Duplicating one copies its current plan. Missions refer to `AC91_Palisade` and need the same mod on each installation.

**Single-player airbase start.** In the normal airbase aircraft list, select the Palisade and choose **Hangar** above the livery selector. Set the wing before you fly. Changing aircraft clears the pending wing.

**In flight or on the spawn map.** Press **End** for the optional operations panel. **Air start** offers **Edit AC-91 stores** and **Plan air wing**. On a working carrier, use the aircraft arrows to choose an accessible position. Press the loadout name beside **Edit stores** to adjust just that launch. The regular map shortcut and cockpit release use the planned equipment without opening a panel. Mission restrictions, pilot rank, allocation and available fuel still apply.

The full catalogue includes 19 CI-22, 9 Q-4D, 15 T/A-30 and 20 FS-20 presets on the tested game build. Missions may restrict the list. You can also build a custom fit from legal station options, including empty stations. Warheads that require a nuclear stockpile and equipment disabled by the game are unavailable aboard the carrier. The hangar readout gives dry airframe mass, while the fitting panel lists dispatch fuel and stores separately. A reserved berth takes space but carries no dry airframe mass.

The carts slide lengthwise to reach the central hatch. An aircraft far down a packed track may have to wait for a nearer aircraft to leave. Folded wings open below the hull, clear of the parked aircraft. The lift keeps the same aircraft on a service stop.

**Try a mixed bay.** Clear one side. Add two FS-20 fighters, then one Q-4D. Select the Q-4D and press **Fill**. The planner parks the fighters nose to tail on one side so that **18 drones and two fighters** can share the bay. To leave a place for a visitor, select a position and choose **Keep empty**. The access hint tells you whether a nearer aircraft has to launch first.

### Named presets

Use **Kit presets** on a selected aircraft, **AC-91 presets** for the carrier, or **Wing presets** to save both bays together. A wing can include the carrier fit as well as aircraft, fuel, stores and reserved berths. Enter a name, choose **Save current**, then use **Load** and **Apply** to commit a draft. The compact fit selector calls its library **My presets**. Each installation keeps its library in `BepInEx/config/NOAirborneCarrier/Presets.json`.

### Modded aircraft

**More aircraft** appears next to the standard four types when compatible third-party aircraft are registered in the game. Install the aircraft mod and its dependencies separately. The Palisade reads the aircraft's own standard loadouts, fuel and hardpoints. Normal mission restrictions still apply. Modded guests use individual full-width positions, with capacity based on length. The current limits are 14.6 m of span, 34.17 m of length, 6.5 m of listed height and 16 station groups. The game must provide a valid aircraft prefab and a speed range that overlaps the carrier's launch envelope. No folding joints or reduced-scale models are imposed on their airframes.

## Optional setup

The first launch writes `BepInEx/config/no.airbornecarrier.palisade.cfg`. Close the game before editing it. Set `Port` and `Starboard` independently. Both default to 0. A default AI patrol called from the map leaves a starboard berth open for arrivals. The custom hangar plan overrides that reservation. Set `PatrolServiceCradle = false` for a completely full patrol.

On a machine with limited graphics memory, set `MaximumTextureSize = 2048` or `1024` before starting the game. The optimized build keeps the cockpit legends and main fuselage at 4096. Its 46 active maps use about 238 MiB at the default setting. Selecting 2048 saves a further 80 MiB.

| Setting | Guest aircraft | Arrangement per bay | Both bays full |
| ---: | --- | --- | ---: |
| 0 | CI-22 Cricket | 5 in one row | 10 |
| 1 | Q-4D Hammerhead | 4 rows of 6 | 48 |
| 2 | T/A-30 Compass | 4 in one row | 8 |
| 3 | FS-20 Vortex | 2 rows of 4 | 16 |


## Sound

Orbit and chase cameras have no wind while following the Palisade. The engine sound changes as the Palisade passes. Ahead of it you hear fan whine. Behind it you hear more jet wash. Two separate distant recordings take over as the aircraft recedes. In the pilot's seat, wind builds with airspeed and the ventilation falls quiet with the electrical bus.

On recovery, listen for a short contact tone and the catch closing. As the shutters seal, the outside engines fade behind the service machinery. The short double tone means service is complete. A lower buzz means the crew should check the guidance display for a restriction. The display also works with sound off.

Use the game's normal volume controls. For finer adjustment, these optional values live in the same configuration file under `[Audio]`. Each accepts a number between 0 and 1. Restart after editing.

| Setting | Default | What it changes |
| --- | ---: | --- |
| `FlightVolume` | 0.83 | Palisade jet recordings, cabin ventilation and wind. Zero restores the standard flight sounds. |
| `WindVolume` | 0.22 | Wind inside the Palisade cockpit only. |
| `RaiseGearVolume` | 0.36 | Spoken raise-gear reminder for the Palisade. Zero leaves the visual cue. |
| `MechanicalVolume` | 0.75 | Buttons, gear, wheels, structural sounds, hangar machinery and the service cycle. |
| `SignalVolume` | 0.64 | Touchscreen, interlock and recovery tones. |

## Installation and compatibility

The target is **Nuclear Option 0.35.4** with **BepInEx 5.4.23.4** installed. Close the game. Extract the release ZIP into its own folder and merge the included `BepInEx` folder into the game directory. Alternatively, open PowerShell in the extracted folder and run the installer with the actual game location.

```powershell
.\Install.ps1 -Game 'C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option'
```

Keep the plugin DLL and the six Palisade assets together in `BepInEx/plugins/NOAirborneCarrier`. The plugin loads its original artwork and uses equipment and controllers from the installed game. The installer verifies the payload and backs up files it replaces. To remove the mod, close the game and move its plugin folder outside BepInEx. Keep a separate copy of missions that contain this aircraft.

**Singleplayer is the main target.** Private multiplayer is experimental and disabled by default. Version 1.6.0 uses private deck protocol 9. The transport landing and individual VLS routing are singleplayer features. New strike and automatic wing commands require a local host pilot. Defensive switching and persistent berth edits require host authority. Individual engine valve positions are local to the pilot. Both sides need matching guest aircraft and station catalogues. Update the host and all clients together. The new weapon, escort and patrol systems still need multiplayer testing. On earlier builds, two instances on one PC verified a visiting pilot and a carrier captain on different clients, plus stowage, emergency lowering and a return with 85 ms of simulated latency and 0.5% packet loss. Separate PCs, live internet play and reconnecting mid-sortie remain unverified. Only enable `PrivateDeckLink` in a private game where the host and every participant use the same build and compatible mod lists. Keep the mod out of public and unmodded sessions.
