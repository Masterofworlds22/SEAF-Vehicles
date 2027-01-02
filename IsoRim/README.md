# SEAF Vehicles: Patriot — IsoRim

**Experimental add-on 0.2.0** · RimWorld 1.7 · Vanilla and Combat Extended

Walk, aim and fire from a rotating camera in [IsoRim Waylith](https://steamcommunity.com/sharedfiles/filedetails/?id=3819577715). Swing the camera around a parked exosuit or watch the legs sidestep while the torso follows a target. An orbital call brings the selected suit down feet first.

## Choose your exosuits

Install **one** Patriot package and **one** Super Destroyer package. Each pair of alternatives shares a package ID.

| Mod | Version | What it provides |
| --- | --- | --- |
| SEAF Vehicles: Patriot | 0.1.22 | The production EXO-45 Patriot |
| SEAF Vehicles: Patriot, factory experiment | 0.1.21.13 | EXO-45 Patriot, EXO-49 Emancipator, EXO-51 Lumberer and EXO-55 Breakthrough, with refits |
| Super Destroyer | 0.4.96.1, Unstable 0.4.119 or 0.4.120 | Loadouts, signals and delivery |
| IsoRim Waylith | RimWorld 1.7, API 82 | 3D camera and model rendering |
| Cinematic Combat Effects (optional) | 1.0.0 RC4 | Extended Hellbomb cloud when enabled in the parent mods |

**Avoid factory 0.1.21.12 with Super Destroyer Unstable 0.4.119 or 0.4.120.** Their stratagem registrations conflict. Upgrade the factory package first. Keep backups of existing saves and follow the parent mods’ migration instructions. This bridge cannot repair a conflicting loadout.

## Install

1. Use RimWorld 1.7 and install Harmony, Vehicle Framework and Vehicle Physics. Keep Combat Extended if your colony uses it. Install the parent mods above with their dependencies.
2. Install [IsoRim Waylith](https://steamcommunity.com/sharedfiles/filedetails/?id=3819577715) (`Peren.IsoRim17`). The older `connor.isorim` package is incompatible.
3. With the game closed, replace only the previous **add-on** folder. Extract this zip into `Mods`. Check for `Mods/SEAFVehiclesPatriotIsoRim/About/About.xml`. Do not install another copy from a second source.
4. Use the order below, observing the parent mods’ load rules. Enable **SEAF Vehicles: Patriot — IsoRim (Experimental)** last in this group.
5. Restart and use a test colony. Toggle IsoRim with the cube button at the bottom right or the default **0** key. In the English settings, enable **Hand-made models** and **Textures on models** for full paintwork. Assign an exosuit through Super Destroyer and mark a clear outdoor landing site.

| Order | Mods |
| --- | --- |
| 1 | Harmony, Core, installed expansions |
| 2 | Vehicle Framework, Combat Extended if used, Vehicle Physics |
| 3 | SEAF Weapons Lite if used, Super Destroyer, one Patriot package |
| 4 | Cinematic Combat Effects if used, IsoRim Waylith |
| 5 | This add-on (`mow.seafvehicles.patriot.isorim`) |

To remove the bridge, disable just this add-on and restart. It adds no saved vehicle definitions or persistent gameplay data. Keep the parent mods your colony depends on.

## Playing in 3D

- **WASD** follows the camera in Pilot mode. Hold **Shift** for full speed. Aim with the pointer and click the left or right mouse button for the corresponding arm. The stock Patriot has rockets on the left and a minigun on the right.
- Point at a suit’s roof or upper hull to select it. The model uses the current pose, including damaged sections. Turning the camera leaves the original 3 × 3 footprint intact.
- In the factory experiment, each suit keeps its own paint, armor, arm loadout and roof equipment. Look for the steel finish, seamless welds, bolted or welded plating, chemfuel tanks, rearming gear and replacement weapons. The original Patriot mod handles the upgrades and repairs.
- Watch for the signal, descent, touchdown, barrel heat, weapon fire, shield swing and damaged mounts. The Hellbomb timer stays above the suit. The extra cloud follows the parent mods’ effects setting. **Test self-destruct only on a disposable save.**
- Switch back to 2D for the parent mods’ normal rendering. Ammunition, hit resolution, cover, fuel, damage and deployment still come from the loaded combat backend and vehicle mods.

## Limits and diagnostics

The bridge reads meshes, paint masks and joint transforms from the installed Patriot. It shares rigid sections across suits and reuses appearance textures. The first sight of a new loadout or finish may cause a brief pause. Disabling model textures reduces paint detail. Tracers and effect heights are visual approximations. Body picking on stacked floors uses the normal IsoRim picker. If you save during a signal’s flight, the bridge can recover the launcher height when the same operator is still seated. Otherwise it uses the ordinary signal path. The bridge adds no cockpit camera or models for other vehicle packs.

Look for `[Patriot IsoRim]` in the game log. The ready line reports the detected profile and number of skipped features. A missing optional effect produces a diagnostic for that feature. If the essential model interface fails, the bridge restores the stock renderer. Include the first relevant message, mod versions, backend, load order, active equipment and camera angle when reporting a problem. Strip private paths from any shared logs.

## Build the add-on

Use the [IsoRim experiment branch](https://github.com/Masterofworlds22/SEAF-Vehicles/tree/experiment/patriot-isorim). The historical base source at the repository root is separate. Run the commands below from the checkout root with Python 3.11+ and a .NET SDK supporting C# 10. The reference build uses RimWorld 1.7.5041 rev1065 and SDK 6.0.202. Supply extracted Super Destroyer mod directories with both `Vanilla/Assemblies` and `CE/Assemblies`.

```powershell
$env:RIMWORLD17 = Read-Host "RimWorld 1.7 game directory"
$workshop = Read-Host "RimWorld Workshop content directory (294100)"
$env:HARMONY17 = Join-Path $workshop '2009463077/1.7/Assemblies/0Harmony.dll'
$env:ISORIM17 = Join-Path $workshop '3819577715'
$env:SD17 = Read-Host "Super Destroyer 0.4.96.1 mod directory"
$env:SD17_ALT = Read-Host "Super Destroyer 0.4.119 mod directory"
$env:SD17_NEXT = Read-Host "Super Destroyer 0.4.120 mod directory"
python -B IsoRim/build.py --additional-ship SD17_ALT --additional-ship SD17_NEXT --package --verify
```

The build checks that all six ship references produce one byte-identical DLL. Omit the two `--additional-ship` options to build with just `SD17`. Use `--package` without `--verify` for a development build with changed inputs. Check `IsoRim/Build/receipt.json` and `compiled-with.json` against `IsoRim/build-info.json` and `IsoRim/targets.json`. The package contains the bridge only. Supply the game, mods and runtime assets separately.

### Offline contract check

Once built, use PowerShell 7.6+ and trusted local copies of the mods. Run a fresh process for each pair, changing `SD17` and the Patriot folder as appropriate. For CE use `-Backend CE` and add `-CombatExtended (Join-Path $workshop '2890901044')`.

```powershell
$patriot = Read-Host "Patriot mod directory"
pwsh -NoProfile -File IsoRim/Tests/Verify-Contracts.ps1 -Backend Vanilla -Patriot $patriot -Framework (Join-Path $workshop '3014915404') -Physics (Join-Path $workshop '3857279032')
```

This checks bindings and rig construction. In-game checks are still required for Harmony patches, input, draw order, materials, shots and saves. Compare an empty and occupied suit in both views, rotate the camera, replace an arm, change paint and reload a copied save.

Original integration by [Masterofworlds22](https://github.com/Masterofworlds22/SEAF-Vehicles). See LICENSE and THIRD_PARTY_NOTICES.md in the package or repository root. The parent games, mods and their assets remain subject to their respective terms.
