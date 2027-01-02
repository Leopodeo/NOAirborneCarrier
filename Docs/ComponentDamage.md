# AC-91 component damage

The Palisade has 52 aircraft sections and ten separately damageable weapon systems. The aircraft schematic covers the original 52 sections. The weapon readouts show the status of each C-RAM gun, laser head and missile bank.

## Engines and structure

A direct hit through a fan opening or above its casing can disable one of the eight engines. The adjacent rib and the lower tank compartment have their own collision geometry. Heavy rounds can penetrate multiple compartments and explosions can still damage adjacent systems. A destroyed core stops producing thrust even if the casing stays attached. Losing a complete shoulder can take its engines with it.

The center keel and command section are critical. The keel still resists machine gun fire and is designed to survive a single light anti-tank missile. Concentrated cannon fire, repeated hits, fire and penetrating weapons can destroy the aircraft. A successful defense matters more now that the engine casings, bay doors, control surfaces and outboard spars have lighter protection.

In the v1.6.0 scripted test, one direct AAM3 hit at the port No. 2 inlet and one AAM-29 hit at the starboard No. 3 inlet disabled those two engines. Six remained operable. Four consecutive AAM-29 impacts at the same upper keel point left 72.7%, 45.5%, 18.3% and finally a disabled carrier. The test applied the game’s penetration and blast effects at the surface. It bypassed interception, homing and fuzing. Hit location, weapon and range from the component all matter.

## Weapon systems

| Components | Position | Failure |
| --- | --- | --- |
| CRAM.1 to CRAM.4 | Port upper, port lower, starboard upper, starboard lower | The damaged mount stops firing. |
| LASER.1 and LASER.2 | Dorsal and ventral optical heads | The remaining head must have a clear line of sight. |
| VLS.1 to VLS.4 | Port inner, port outer, starboard inner, starboard outer | Damage to one bank can disable its four drums. |

Each module has its own damage ID. At or below 25% health the affected module becomes unavailable. Turning a damaged system back on cannot restore it.

## Naval threats

The Argus frigate's 127 mm gun and the Dynamo destroyer's 155 mm railgun can consider a tracked enemy Palisade passing at flight speed. Their stock surface target speed limit still applies to every other aircraft. The additional engagement opportunity requires a recent sighting, ammunition, a clear line of sight and a compatible firing solution. The game controls aim, traverse, elevation, firing timing and projectile behavior. A ship may still prioritize another target.

The maximum range for this extra opportunity is seven seconds of muzzle-speed travel, capped by the weapon's normal range. That is about 6 km for the Argus and 16.7 km for the Dynamo on 0.35.4. The actual engagement range can be shorter.

## Verification

Tap **SYS** on the center display. Select the outline or a numbered engine to inspect its condition on the captain’s console. **ENG → DMG** includes the mounted equipment and a damaged-only filter.

The isolated `components` scenario checks direct hit paths through both engine banks, equipment isolation and native damage transfer to one engine. The `naval-guns` scenario gives two stock ships the same fresh hostile track and watches their turrets. The `hull-air` test sends the stock missile penetration and blast effects into two inlets and the upper keel. The `hull-ignus`, `hull-ventral` and `hull-guns` cases check concentrated hits at the center of mass. Results from older armor trials describe the versions on which they ran.
