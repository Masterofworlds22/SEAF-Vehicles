# SEAF Vehicles: Patriot

**RimWorld 1.7** · **0.1.21** · **Vanilla and Combat Extended**

[SEAF Vehicles](https://github.com/Masterofworlds22/SEAF-Vehicles) by **Masterofworlds22** adds the EXO-45 Patriot to Super Destroyer's Galactic War Table. Hire a destroyer, reserve a Patriot in a colonist's loadout and mark an outdoor landing site. One beacon delivers one single-seat exosuit. Keep the entire 3 × 3 landing area clear.

- Give vehicle orders or take direct control. In Pilot mode, use WASD to walk, Shift for full speed and the mouse to aim. Left click fires a rocket. Right click fires the minigun in bursts with vanilla combat or continuously after spin-up with CE.
- Queue mounted stratagems while moving. The torso tracks the target while the legs can step sideways or backwards.
- Manage a sealed supply of E-710, 14 rockets and 1,000 minigun rounds. A disabled arm loses its weapon. Leg damage slows the suit. The orbital model cannot be repaired, rearmed or refueled.
- Arm the Hellbomb with one click and start its ten-second countdown with a second. The pilot stays aboard until ordered out. Destroying an armed suit detonates it immediately.

## What this checkout contains

This is the source for `mow.seafvehicles.patriot` version 0.1.21. See the [version history](CHANGELOG.md) and [build record](build-info.json) for the matching package.

**A clone can compile both assemblies but cannot run as a standalone mod.** The game also needs five model and animation data files, textures and sounds. These are excluded along with game files and third-party binaries. The [player guide](Mod/README.txt) describes a complete packaged installation. Keep the source checkout outside the game's Mods directory.

## Dependencies and saves

Cinematic Combat Effects (CCE) is optional. For the full Hellbomb fireball, mushroom cloud and debris, use CCE 1.0.0 RC 3 and the Super Destroyer 0.4.96 build with RC 3 support, or a later compatible pair. CCE draws the cloud. If either interface is missing, self-destruct shows one vanilla flash. The fuse, 24-cell damage radius and sound work the same either way. Landing dust remains visible.

Super Destroyer 0.4.96 uses CCE with GroundMarksV1 for a seven-second landing print. With the full Hellbomb effects active, Super Destroyer also leaves a crater. Set crater lifetime and optional Home area cleaning in CCE. Earlier Super Destroyer versions keep their original landing print. Loading and saving without CCE on Super Destroyer 0.4.96 removes existing Super Destroyer cosmetic craters from that save. The Patriot has no separate mark settings or CCE assembly dependency.

Load Harmony, Vehicle Framework, Vehicle Physics and Super Destroyer before SEAF Vehicles. If used, load Combat Extended before Super Destroyer. SEAF Weapons Lite is optional. [LoadFolders.xml](Mod/LoadFolders.xml) selects the backend. Stay on the same combat backend throughout a save.

Use the Super Destroyer package with ID `mow.superdestroyer`. The earlier player build and the original Super Destroyer 0.4.93 source snapshot use `superdestroyer.prototype`. Check the package ID as well as the version. Do not combine the two Patriot packages or enable the practice range alongside this mod.

## Build the assemblies

Use Python 3.11 or newer, a .NET SDK with C# 10 support and local copies of the game and dependencies. The release used RimWorld 1.7.5041 rev1065, SDK 6.0.202, Harmony 3.0.5.0, Vehicle Framework 1.7.2537 and Vehicle Physics 1.3.5. Both backends used Super Destroyer 0.4.96. The CE build used Combat Extended 17.8.

Run the following in PowerShell from the checkout. Enter the game directory containing `Assembly-CSharp.dll` and the Workshop directory for app 294100. Adjust individual variables if the mods are installed elsewhere. The script reads local references and writes only under `Build/`.

```powershell
$env:RIMWORLD17 = Read-Host "RimWorld 1.7 game directory"
$workshop = Read-Host "RimWorld Workshop content directory (294100)"
$env:HARMONY17 = Join-Path $workshop '2009463077/1.7/Assemblies/0Harmony.dll'
$env:VF17 = Join-Path $workshop '3014915404'
$env:VP17 = Join-Path $workshop '3857279032'
$env:SD17 = Read-Host "Super Destroyer mod directory"
$env:CE17 = Join-Path $workshop '2890901044'
python build.py --verify
```

- Use `python build.py` to compile with compatible local inputs when exact release hashes are unnecessary.
- Pass `--backend Vanilla` or `--backend CE` to build one assembly. Vanilla alone requires no CE installation. For CE, `CE17` must contain `Assemblies/CombatExtended.dll`.
- `SD17` is the Super Destroyer root containing `Vanilla/Assemblies/SuperDestroyer.dll` and `CE/Assemblies/SuperDestroyer.dll`. The optional `SD17_VANILLA` and `SD17_CE` roots override it individually.
- Results go to `Build/Vanilla/SEAFVehicles.dll` and `Build/CE/SEAFVehicles.dll` with portable debug symbols. Choose only the backend appropriate to the game session.

Verification checks the source, package text, game version, compiler, reference set and resulting DLLs against [build-info.json](build-info.json). The original ZIP is unnecessary. The aggregate fingerprints hash UTF-8 lines of `<sha256>  <name>` in name order, with a trailing LF per entry. Source and mod paths are relative to this checkout with forward slashes. References use file names. The historical `/SuperDestroyer` debug path is intentional. Preserving it and the original line endings makes identical builds possible.

## Source guide

| Area | Entry points |
| --- | --- |
| Loadout, drop and beacon queue | [DropCall](Source/DropCall.cs), [Orbital](Source/Orbital.cs), [MountedLauncher](Source/MountedLauncher.cs) |
| Movement and pilot controls | [WalkerPhysics](Source/WalkerPhysics.cs), [Pilot](Source/Pilot.cs), [PilotAim](Source/PilotAim.cs) |
| Damage and weapons | [Armor](Source/Armor.cs), [Weapons](Source/Weapons.cs), [AutomaticFire](Source/AutomaticFire.cs) |
| Drawing and effects | [RigData](Source/RigData.cs), [Raster](Source/Raster.cs), [Lamps](Source/Lamps.cs) |
| Definitions | [Common](Mod/Common/Defs/), [Integration](Mod/Integration/Defs/), [Vanilla](Mod/Vanilla/Defs/), [CE](Mod/CE/Defs/) |

Include the current root `LICENSE` and `THIRD_PARTY_NOTICES.md` in the mod folder when packaging this build.

## License and credit

[SEAF Vehicles: Patriot](https://github.com/Masterofworlds22/SEAF-Vehicles) by **Masterofworlds22** uses [CC BY-NC-ND 4.0 with additional permissions](LICENSE) for the original material covered by the license. You can share it unchanged for noncommercial purposes with credit and the required notices.

You can publish free translations, compatibility patches and original add-ons that require this mod. Freely accessible monetized gameplay videos, livestreams and voluntary tips are welcome. Paid copies, paywalls and paid early access are outside these permissions.

[Third-party notices](THIRD_PARTY_NOTICES.md) explain the separate rights covering games, dependencies and media.

> Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon.
