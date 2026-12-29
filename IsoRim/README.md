# SEAF Vehicles: Patriot — IsoRim

**Experimental add-on 0.1.0** · RimWorld 1.7 · Vanilla and Combat Extended

This add-on gives the EXO-45 Patriot a solid, articulated body in [IsoRim Waylith](https://steamcommunity.com/sharedfiles/filedetails/?id=3819577715). Rotate the camera while paused to see the same pose from every side. On the move, the feet plant, the torso tracks the target and the weapon arms turn using the original Patriot rig.

The add-on is for the **production Patriot 0.1.15**. It has its own mod folder and package ID, `mow.seafvehicles.patriot.isorim`. It contains no models, sounds, saves, replacement vehicle definitions or refit content.

## Install and use

1. Install the normal SEAF Vehicles: Patriot 0.1.15 package with its dependencies. These include Harmony, Vehicle Framework, Vehicle Physics and Super Destroyer. Keep your usual combat backend. Combat Extended is optional.
2. Install **IsoRim Waylith** for RimWorld 1.7 (`Peren.IsoRim17`, Workshop item 3819577715). The older `connor.isorim` package is incompatible with this port.
3. Extract the experimental zip into RimWorld's `Mods` directory. Check that the file `Mods/SEAFVehiclesPatriotIsoRim/About/About.xml` exists. Enable **SEAF Vehicles: Patriot — IsoRim (Experimental)** after both the Patriot and IsoRim. Leave the base mod installed.
4. Open a test colony. Use IsoRim's cube button or its default **0** binding. Enable 3D models and model textures in IsoRim to see all the paintwork. Add the Patriot to a Super Destroyer loadout and deploy it as usual.

The normal 2D view uses the original renderer. With the 3D camera active, **WASD** follows the view and **Shift** requests full speed. In Pilot mode, aim with the pointer, left-click for rockets and right-click for the minigun. Vanilla fires bursts. CE supports continuous fire after spin-up. Pointing at a visible pawn or wall resolves its shape before the ground beyond it. The original targeting, cover, range, ammunition and damage rules still apply.

To remove the experiment, disable just this add-on and restart RimWorld. It adds no saved state. Keep the base mods that your colony depends on. Use a copy of a colony for testing.

## What changes in 3D

- The first 3D Patriot creates a shared paint atlas and rigid mesh sections from the installed mod's display mesh. The original joint matrices drive every visible section. The same geometry handles selection on the roof and upper hull without expanding the vehicle's 3 × 3 footprint.
- The model follows the original north-axis scale, planted feet and muzzle positions. Damaged sections replace intact ones. Lights, muzzle flashes, heat, sparks, break debris and fire use world positions. A shot's horizontal travel comes from the real projectile. Tracer elevation is an illustration of the shot path.
- A Patriot call shows the signal ball, vertical beam, feet-first flight, atmospheric fade and landing dust. Super Destroyer and the base Patriot still issue the order, compute the path and spawn the vehicle. The add-on also projects the Hellbomb timer above the suit and gives the detonation a vertical smoke column.
- Other vehicles and Super Destroyer calls keep their own renderers. The add-on does not include a cockpit view, a general vehicle pack or the experimental steel refit.

## Compatibility and checks

The reference setup is RimWorld **1.7.5041 rev1065**, IsoRim Waylith **API 82**, Patriot **0.1.15**, Super Destroyer **0.4.94**, Vehicle Framework **1.7.2537 rev31438** and Vehicle Physics **1.3.5**. The CE setup adds Combat Extended **17.8.0**. Older IsoRim builds are unqualified. The bridge needs the runtime mesh and camera APIs introduced in versions 62 and 66.

The bridge uses IsoRim's [public API](https://github.com/peren717/IsoRim-1.7/blob/master/Docs/Api.md) and binds to specific internal fields of the installed Patriot. The first model build can cause a short pause. If a binding or drawing failure disables the bridge, the log contains `[Patriot IsoRim] Restoring the stock renderer`. Check versions before reporting a missing model. Third-party vehicle model replacements, stacked-floor extensions and first-person views require separate testing.

For a smoke test, compare an occupied and an empty suit from several angles. Switch 3D off and back on. Turn 90 degrees, walk right and check the direction on screen. Target a pawn and a wall with the camera tilted, then aim at bare ground. Check an orbital landing, boarding, both weapons and a lost arm. Verify the 2D view still shows each suit once. Test self-destruct only on a disposable save.

## Build from source

Use the [private experiment branch](https://github.com/Masterofworlds22/SEAF-Vehicles/tree/experiment/patriot-isorim). From the repository root, run the commands below with Python 3.10+ and a .NET SDK that supports C# 10. The reference SDK is 6.0.202. The Super Destroyer package must contain its `Vanilla/Assemblies` and `CE/Assemblies` folders.

```powershell
$env:RIMWORLD17 = Read-Host "RimWorld 1.7 game directory"
$workshop = Read-Host "RimWorld Workshop content directory (294100)"
$env:HARMONY17 = Join-Path $workshop '2009463077/1.7/Assemblies/0Harmony.dll'
$env:ISORIM17 = Join-Path $workshop '3819577715'
$env:SD17 = Read-Host "Super Destroyer mod directory"
python -B IsoRim/build.py --package --verify
```

The build compiles independently against both Super Destroyer assemblies and requires byte-identical results. The verification step compares the sources, reference hashes, DLL and deterministic zip with `IsoRim/build-info.json` in the checkout. Use `--package` alone to evaluate newer inputs, then review the differences in `IsoRim/Build/receipt.json`. The output directory is `IsoRim/Build/`. A build cannot supply the base mod's excluded runtime assets.

Original integration work by [Masterofworlds22](https://github.com/Masterofworlds22/SEAF-Vehicles). See LICENSE and THIRD_PARTY_NOTICES.md in the package or repository root.
