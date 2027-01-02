# SEAF Vehicles version history

## IsoRim bridge 0.2.0 · Experimental · 2027-01-02

- Added one optional 3D bridge for production Patriot 0.1.22 and factory exosuits 0.1.21.13. Supports Super Destroyer 0.4.96.1 and Unstable 0.4.119 and 0.4.120. The factory package supplies the stratagem mapping.
- Added the Emancipator, Lumberer and Breakthrough alongside the Patriot. The installed Patriot supplies each suit’s rig, armor, paint, equipment, damage state and flight model. Selection uses the same articulated surfaces seen by the camera.
- Updated arm and roof weapon effects, shield swings, signal launches, landing and the optional Cinematic Combat Effects Hellbomb cloud. Isolated optional hooks so an obsolete effect binding can no longer disable all rendering.
- Added a multi-version build check, an offline binding test and [updated player instructions](IsoRim/README.md). The add-on retains its package ID and adds no save state.

## IsoRim bridge 0.1.0 · Experimental · 2026-12-29

- Added a separate RimWorld 1.7 add-on, `mow.seafvehicles.patriot.isorim`, for IsoRim Waylith and Patriot 0.1.15. It shares one articulated model and paint atlas across active, parked and descending Patriots.
- Pilot movement follows camera yaw. The visible pawn or wall under the pointer takes precedence over the projected ground. Upper-body selection tests the posed triangles.
- Projected the suit's lamps, weapon effects, damaged mounts, delivery beacon, re-entry, landing and Hellbomb into the 3D view. The original mods continue to own the simulation, saves and 2D presentation.
- Added the [build and test instructions](IsoRim/README.md) and a separate [add-on receipt](IsoRim/build-info.json).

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
