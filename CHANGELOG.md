# SEAF Vehicles version history

## 0.1.21.15 · Lumberer armor, ammunition and service

- Rebuilt the EXO-51 cannon and flamethrower shoulders, including separate bolted plates and raised continuous welded guards on either arm. Updated the three armory icons.
- The Lumberer now takes 1 kg 75 mm rounds. One batch of five takes 15 steel and 5 chemfuel at a machining table. The six-shot anti-tank arm takes 22.3 kg 120 mm rounds. Old anti-tank stock and bills keep their identity, but loose stock is heavier.
- Set CE direct damage, sharp penetration and blast to 206 / 120 / 60 for the 75 mm and 405 / 420 / 208 for the 120 mm. Only the 120 mm stops the suit when firing. Vanilla damage is 100 and 180 respectively.
- Synchronized the hinged loading tray, magazine feed and two threaded fuel cylinders with the hauler's work. The cannon and single-can services take six seconds. Two cans take eleven. Sixteen positional sound cues follow the individual movements.
- Preserved loaded and stored round counts. Haulers already working at the suit on an older save can complete the old wait. Interrupting a service before completion returns the stock. The two cannon types have separate CE ammunition sets.

## 0.1.21.14 · Lumberer recoil

- The 25-shell Lumberer cannon on either arm now fires while walking. The barrel still recoils and the breech cycles. The six-round anti-tank cannon keeps its one-second stagger.
- Remember which cannon fired so a weapon swap during the 150-tick cooldown cannot transfer recoil to the replacement. Older saves use the fitted arm to interpret an active cooldown.

## 0.1.21.13 · Interchangeable factory arms and ship compatibility

- Keep the Patriot at SD slot 45. Assign the Emancipator, Lumberer and Breakthrough to 20001, 20002 and 20003. Keep model IDs, codes, art, loadouts, paint, prices and one-use charges intact.
- Check the ship roster and loaded definitions before resuming existing calls. Migrate identifiable 0.1.21.12 contracts, queued orders, SD code-entry jobs and inbound calls in memory. Refuse ambiguous ownership and retain the ship's named attacks.
- Allow any chassis with Rearm to fit a Lumberer cannon, flamethrower, flak cannon or shield on either arm. Keep magazines, fuel, reserve shells, active reloads and controls separate. Two shields share a bash recovery and intercept a hit once.
- Expose model lookup, a read-only loadout and paint snapshot, and paused appearance refresh for optional renderers.

## 0.1.21.12 · Factory exosuit stratagems

- Added the EXO-49 Emancipator, EXO-51 Lumberer and EXO-55 Breakthrough in **Supply** beside the Patriot. Each has its own code, icons, purchase and single use per hire.
- Delivered the paired autocannons, heavy cannon and flamethrower, and flak cannon and shield with their own firing, reload and movement behavior. The shield takes frontal hits and drives the suit forward during a bash.
- Preserved the model, paint, equipment, damage and ammunition through saves and refits. The original factory arms can be restored without refilling them. Existing Patriots keep their loadout.
- Added workshop, combat, payment, launch, queue and mid-flight save checks to the isolated range.

## 0.1.21.11 · Individual paint schemes

- Added **Customize → Paint** with a rotating preview, four presets, color swatches, RGB sliders and hex input.
- The panels and accents follow the chassis. Each arm and stripe can follow its parent or keep a separate color. The suit remembers those choices across weapon changes and save loads.
- Preserved unpainted suits, bare metal, weapons effects and the original damage shading. Different colors can share a stance without sharing a painted sprite.
- Updated the test references to Vehicle Physics 1.3.7 and included the Native and Ivory stratagem icons from production 0.1.22.

## 0.1.21.10 · Bolted Gatling laser shoulders

- Removed the hooked tab from both bolted laser shoulders. The front and side plates now share the same edge construction as the anti-tank cannon.
- Kept the laser housing, welded armor, mounting points and moving parts unchanged. This artwork update retains the flush chin guards and both game assemblies from 0.1.21.9.

## 0.1.21.9 · Flush chin guards

- Removed the spacer from both armor kits. The upright guard now sits directly against the chassis under the grille.
- Kept the height, width, taper, markings and chassis attachment. This visual change leaves armor values and movement unchanged.

## 0.1.21.8 · Upright chin guards

- Restored the tapered shape, vertical face and low yellow stripe on both armor kits. The bolted version retains two visible fasteners.
- Set the bracket forward for knee clearance while keeping the guard on the chassis. Armor values and damage rules stay unchanged.

## 0.1.21.7 · Chassis-mounted chin armor

- Shortened and widened both chin guards and tucked the mounting bracket under the grille. The plate follows the chassis when the pilot turns while walking.
- The guard now comes off with the damaged hull. Damage to the hips alone leaves it in place. Armor ratings, movement and saved data stay the same.

## 0.1.21.6 · Anti-tank shoulder

- Widened the anti-tank shoulder over the receiver and gave it a steep outer taper. The rear shelf and the gun’s original pivots stay in place.
- Fitted both armor kits to the wider shoulder. The bolted side plate now meets the front plate along one edge, removing the hook under the front corner.
- Updated the anti-tank upgrade icon. The Vanilla and Combat Extended assemblies are unchanged from 0.1.21.5.

## 0.1.21.5 · Experimental arm weapons

- Fit Emancipator twin autocannons, anti-tank cannons or Gatling lasers to either arm after installing Rearm. Retain the original factory loadout and use the same sockets and damage zones.
- Alternate the autocannon barrels and load helical magazines from the rear. Index the anti-tank drum once per shell. Both arms accept partial deliveries from haulers.
- Track heat separately for each laser. The pilot gauge fills from white 0 to red 75 as pulses accelerate. At the limit, steam vents and three shutters close in sequence before firing resumes.
- Extend a stepped rear shelf above the anti-tank drum. Keep its sloping nose and give the laser shallower wedges. Retain the original pivot locations and guards.
- Match the three new shoulders and receivers to the steel retrofit. Weld only shared panel edges. Keep the outline around the service cradle and expose the helical rounds.
- Add a larger anti-tank flash, brake jets and a one-second recoil stop that preserves movement orders.
- Start and restart the laser rotor from its resting angle. Keep its hot vents bright at night and mask steam against the suit as it rises.
- Show distinct weapon icons in Customize and keep the order button visible on 720p screens at high UI scale.
- Support automatic laser fire by default and opt-in explosive fire for each cannon type. Preserve direct control and independent arm disablement.
- Add both backend definitions, machining bills, synchronized sound cues and private range tests.

## 0.1.21.4 · Armor 17 experiment

- Fit bolted or welded armor on factory titanium or repairable steel. Upgrade Bolted to Welded for the remaining materials and work.
- Keep current damage, heat resistance and top speed. Add component protection, mass, a lower acceleration rate and the full installed material value.
- Draw the fitted kit on the moving suit and in Customize. Retain separate shoulders and the asymmetrical welded rear roof. Lose guards with the corresponding damaged parts.
- Release interrupted Patriot upgrade claims if a constructor has no current job when Vehicle Framework checks reservations. Preserve other workers and vehicles.
- Test paid construction, cancellation, save restoration, direct hits and real enemy attacks in separate headless fixtures.

## Hangar 14 · Experimental source checkpoint

This trial follows [Armory 13](https://github.com/Masterofworlds22/SEAF-Vehicles/commit/9df28b28b63a6487954c6b2f83d45322c93eae5e) and retains its 0.1.21.3 metadata.

- Open the Patriot's **Customize** tab to browse the chassis, arms, roof and legs from a front view of the fitted suit.
- Inspect live material costs, work, prerequisites and installed equipment. Jump to a missing Steel or Rearm retrofit. Track and cancel the current Vehicle Framework order.
- Change weapons in one job per mount, keep the previous fit until completion, and restore factory weapons through their own cards. Empty sockets remain clickable.
- Show current plating and leg condition. Reserve additional armor and motor upgrades for later.
- Add headless inspection, save, construction and equipment checks for both combat backends.

## Armory 13 · Experimental source checkpoint

This unversioned trial builds on 0.1.21.3. The package metadata retains that version.

- Extend the steel finish across the suit and add seamless welds. Fit a rear chemfuel tank with roof access and animated service doors for both weapons.
- Add independent roof machine gun, laser and flamethrower options. Let haulers refill the roof belt and fuel canister with the rearm retrofit.
- Support Gatling, missile pod and empty choices on either side. Preserve socket damage, separate ammunition reserves, per-arm firing effects and queued orders across saves.
- Keep both pilot gauges visible with empty sockets. Clear transient cursor aim on reload while preserving deliberate orders.
- Record both combat builds, the separate range probe and the rearm sound recipe for offline verification.

## 0.1.21.3 · Experimental steel finish

- Show the steel conversion on the original armor surfaces with RimWorld's neutral steel gray, mixed rivet heads and two interlocking welds running across the roof and down the sides of the cab. The factory silhouette, moving parts and damage geometry stay unchanged.
- Refresh the finish independently for each Patriot, including paused installation, removal and saves with steel already fitted.
- Keep full material value for all three kits and the existing steel tradeoffs. Chemfuel and rearm retain their current visuals.

## 0.1.21.2 · Experimental retrofit costs and market value

- Increase the combined price to 600 steel, 26 components, 15 plasteel and 3 advanced components. The steel conversion still requires only steel and regular components.
- Show each kit's material value in Customize and in the market value breakdown. At standard prices, steel adds 857 silver, chemfuel adds 1,159 and rearm adds 691.
- Calculate the increase from the installed nodes on each suit after normal pawn pricing. Existing installations count on load. Removing a kit removes its full value from the suit. Vehicle Framework handles physical refunds separately.

## 0.1.21.1 · Experimental Patriot retrofits

- Add independent Vehicle Framework upgrades to each Patriot in Vanilla and Combat Extended. Factory suits keep the original service restrictions and model.
- Fit steel plates to allow repairs, including broken arms and legs. Add 440 kg and reduce sharp and blunt armor on all six sections by 20%.
- Fit a refillable chemfuel system with 80% of the factory top speed and acceleration. Preserve the sealed E-710 reserve separately, including empty tanks.
- Fit rearm ports to let haulers load both weapons from matching Patriot ammunition. Add two machining table bills and an Auto-rearm toggle. Keep the original magazine capacities, damage and fire controls.
- Test on a separate save. This experimental build uses the standard package ID.

## 0.1.21 · First delivery

- Prepare the Patriot model and first-use code in the background when a ship with a Patriot goes on order or an eligible colony loads. Ask Vehicle Framework for pathfinding data only when its worker is available.
- Resume preparation for saved flights even when the charge is already spent. A confirmed drop also prepares code used when a pawn is caught at impact.
- Keep vehicle creation, damage and sound on the original landing tick. Pawn deaths, other mods and memory collection can still cause a pause.

## 0.1.20 · Orbital drops and nighttime gunfire

- Prepare the first Patriot model during the beacon countdown and skip the unused 12 MiB texture atlas. The vehicle still spawns on impact. The first landing can still take longer than later drops.
- Keep the descent texture alive while the renderer finishes the last airborne frame. This fixes a white square that could appear on repeat deliveries.
- Keep the minigun flash bright at night without adding a map light. Rocket and stratagem flashes, shot timing and damage are unchanged.

## 0.1.19 · Hellbomb presentation

- Move the full Hellbomb cloud to Cinematic Combat Effects (CCE). Use CCE 1.0.0 RC 3 and the RC 3 compatible build of Super Destroyer 0.4.96 or a later compatible pair.
- Show one vanilla explosion flash if either interface is missing. Skip the plume, debris, shock ring and Super Destroyer crater in that mode. Both modes use the same countdown, damage, sound and armed destruction behavior.
- Prevent a spent fuse from drawing a cloud on a paused load without CCE.

## 0.1.18 · Optional ground marks

- Follow Super Destroyer’s landing duration. The record expires with the dust after 54 ticks when custom marks are off or with the print after 420 ticks when enabled.
- Super Destroyer owns the Hellbomb crater. Cinematic Combat Effects provides optional lifetime and cleaning controls. The Patriot keeps its fuse, blast overlay, sound and damage.
- Retained the existing save fields and legacy landing duration for older Super Destroyer builds.

## 0.1.17 · Pilot camera and columns

- Pilot mode now keeps the camera on the rendered Patriot through walking, sprinting and zooming. Outside Pilot mode, the game follows your normal zoom preference.
- A moving Patriot can crush standard columns, even with a damaged leg. Unsupported roofs can collapse. Walls and closed doors still stop a limping suit.
- Shortened the Super Destroyer loadout description. Delivery limits, cost, catalogue details and save data are unchanged.

## 0.1.16 · Super Destroyer compatibility

- Fixed a startup failure after Super Destroyer added a caller argument to the command status method. The delivery badge now reads the contract and stratagem by name.
- The one-delivery limit, touchdown rendering and save format are unchanged.
- Rebuilt vanilla and Combat Extended against Super Destroyer 0.4.95.1 and Vehicle Physics 1.3.5.

## 0.1.15 · Patriot touchdown

- Fixed a white square that could replace the last airborne pose at touchdown. The renderer now keeps the flight texture and material alive until the next frame.
- Suppressed the extra Vehicle Framework hull when the descending suit is already visible on the landing frame. The normal fallback remains available if no airborne mesh was submitted.
- Kept the existing drop trajectory, impact tick, damage, ammunition and save data. Both backends were built against Vehicle Physics 1.3.4.

## 0.1.14 · SEAF Vehicles: Patriot

- Updated the display name and package ID to `mow.seafvehicles.patriot`. This package requires `mow.superdestroyer`. It excludes the earlier Patriot package and practice range from the same load order.
- Updated the population limit settings panel to use the package name and icon in both the full settings dialog and the narrower options pane.
- Rebuilt both combat backends against Super Destroyer 0.4.93, with Combat Extended 17.8 for CE.
- Preserved the same version number as the original package. Use the package ID and the [archive checksum](build-info.json) to distinguish them. The settings icon and other runtime media remain outside this repository.

## 0.1.14 · Original player package

- Kept the front light bars and rear lamps visible at night. The illuminated faces follow their own panels and leave the terrain and armor under normal map lighting.
- Preserved braking, occupancy, fuel and damage behavior.
- Imported the Vanilla and Combat Extended source for `seaf.vehicles.patriot`. The original package requires `superdestroyer.prototype`.

## 0.1.13

- Added warm front light bars and red rear lamps that brighten under braking, including in reverse. The lamps respond to the pilot, fuel and damaged parts.

## 0.1.12

- Corrected outline artifacts beneath the front plate and along the visor, and reduced flicker at panel seams.

## 0.1.11

- Concentrated barrel heat on the rotating tips, added vent smoke and introduced sparks from damaged components.

## 0.1.10

- Distributed 2,940 HP across the chassis, hips, arms and legs. The chassis now includes the power unit.
- Added visible component failures and improved the visibility of damaged legs.

## 0.1.9

- Improved pilot targeting over a pawn's head and lower body and refined aiming at moving targets.
