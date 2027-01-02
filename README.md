# SEAF Vehicles: Patriot

**RimWorld 1.7** · **0.1.21.15 · Experimental armory** · **Vanilla and Combat Extended**

Choose a factory loadout at the Galactic War Table, then change the paint or refit the suit in your colony. The package ID remains `mow.seafvehicles.patriot`. The [build record](build-info.json) identifies both assemblies and the matching local package.

[SEAF Vehicles](https://github.com/Masterofworlds22/SEAF-Vehicles) by **Masterofworlds22** adds four single-seat exosuits to Super Destroyer. Choose **Supply** in a colonist's loadout. Each selected model costs 2,500 silver in addition to the ship hire. Each has its own single use per hire. Throwing its beacon spends that charge. Clear everyone from the 3 × 3 landing area. A drop crushes friendlies too. Overhead mountains block delivery.

| Factory suit | Code | Pilot's right arm | Pilot's left arm |
| --- | --- | --- | --- |
| EXO-45 Patriot | ← ↓ → ↑ ← ↓ ↓ | Gatling, 1,000 rounds | 14 rockets |
| EXO-49 Emancipator | ← ↓ → ↑ ← ↓ ↑ | Twin autocannon, 100 rounds | Twin autocannon, 100 rounds |
| EXO-51 Lumberer | ← ↓ → ↑ → ← ↑ | 75 mm cannon, 25 shells | Flamethrower, 500 fuel |
| EXO-55 Breakthrough | ← ↓ → ← → ↓ ↑ | Flak, six loaded and 64 in reserve | Frontal shield and bash |

All four count toward the same optional map limit. Each model keeps its name, stock arm fittings and original finish when saved. Pre-existing Patriots remain EXO-45s.

At 1280 × 720, the War Table fits at 112.5% effective interface scale. At 150%, the scrolling picker has room for only part of an icon and the details panel clips even the original Patriot's statistics. Check RimWorld's system scaling preference if you see this.

- Hold an Emancipator trigger to alternate the two barrels on that arm. The Lumberer can fire its cannon while walking. Hold its other trigger for a short-range stream of flame.
- The piloted Breakthrough diverts 80% of incoming physical damage from the forward 120° arc to its shield, up to the shield's remaining health. Left click to lunge and bash. The flak cannon feeds from reserve when empty. Use **Reload** to top up early.
- Open **Customize → Paint** to recolor any model. Factory weapons can be swapped after Rearm. Choosing a paint preset leaves the weapons in place.

- Give vehicle orders or take direct control. In Pilot mode, use WASD to walk, Shift for full speed and the mouse to aim. Left click fires the left arm and right click fires the right. Hold a Gatling trigger for repeated bursts in vanilla or continuous fire after spin-up in CE. A missile pod fires once per click.
- Queue mounted stratagems while moving. The torso tracks the target while the legs can step sideways or backwards.
- Manage a sealed supply of E-710 and the ammunition for your loadout. A disabled arm loses its weapon. A destroyed leg makes the suit limp. A factory suit stays sealed until you install the corresponding retrofit.
- Arm the Hellbomb with one click and start its ten-second countdown with a second. The pilot stays aboard until ordered out. Destroying an armed suit detonates it immediately.

## Super Destroyer compatibility

Use **0.4.96.1** (stable) or **0.4.120** (unstable). Upgrade Vehicles before opening a 0.1.21.12 colony with the unstable ship. Keep a backup, load a copy and save to a new slot. Remain on the same combat backend.

| Vehicle | Persistent SD slot | Older experimental slot |
| --- | ---: | ---: |
| EXO-45 | 45 | 45 |
| EXO-49 | 20001 | 49 |
| EXO-51 | 20002 | 51 |
| EXO-55 | 20003 | 55 |

[VehicleStratagems.cs](Source/VehicleStratagems.cs) owns these explicit assignments. The deployment defs mirror the allocation. Vehicles checks the loaded definitions and native roster before catalogue access and before resuming saved calls. The Super Destroyer maintainer has agreed to keep 45 and 20000–20999 clear for this integration. The stable ship predates the formal reservation API.

Super Destroyer 0.4.120 documents these slots in its [extension API](https://github.com/Masterofworlds22/Super-Destroyer/blob/b7f3efb6b5141d1358f6a216482cfa6d4dfe8d16/STRATAGEM_API.md). Separate ship-side tests with Vehicles 0.1.21.13 passed four deliveries, the three native strikes and a queued 0.4.119 → 0.4.120 ship upgrade in Vanilla and CE. Vehicles still supports the older ships without a V1 dependency.

[VehicleSave.cs](Source/VehicleSave.cs) inspects the original XML tokens in memory before enum conversion. A decimal legacy slot requires the matching experimental package ID and name, plus an owning contract loadout. The migration follows that contract through its prepared order, cooldown keys, queued orders, live calls and code-entry jobs. It leaves deployed model IDs, equipment, paint, charge timestamps and unrelated coordinates alone. New saves carry a registry version. Missing ownership, conflicting slot evidence or an unsupported registry revision stops the load with a diagnostic. The source save stays untouched.

Unstable's named `OrbitalGas`, `EagleNapalm` and `SentryMortarGas` belong to the ship. If a previous session with the incompatible pair already rewrote a vehicle token to one of these names, restore an earlier backup. A name alone cannot identify the former vehicle. Downgrading the ship on saves containing its newer orders is unsupported.

Optional renderers can call [ExosuitAPI](Source/ExosuitAPI.cs) on the game thread. Use `TryGetFactoryId` for a stratagem, `TryGetConfiguration` for a live vehicle and `RefreshVisualState` before reading a driver's pose, including on pause. A snapshot distinguishes right and left mounts from the pilot's perspective. Paint is resolved RGB with −1 for the source material and a seven-bit mask for explicit overrides. The mod has no IsoRim dependency.

## Testing the retrofits

Use a copy of a colony. This experimental build replaces the regular Patriot for the duration of the test and shares its package ID. To return to production, restore the normal mod and the pre-test save. Avoid opening an experimental save with an older build.

Park the suit, undraft it and have the pilot disembark. Select the suit and open **Customize**. Click a part on the front view or its label. The pilot's left arm appears on your right. Use the arrow beside the arm options for additional choices. The highlighted silhouette shows the equipment fitted to this suit. Selecting an option lets you read its effects and cost before placing an order.

| Select | Choices |
| --- | --- |
| Chassis → Core refits | Steel, Chemfuel and Rearm can be fitted in any order. Seamless Welds requires Steel. |
| Chassis → Armor | No extra plates, Bolted or Welded. Both kits fit either hull material. |
| Left arm or Right arm | No arm, Gatling, Missiles, Autocannon, Anti-tank, Laser, Cannon, Flamer, Flak or Shield. Every change from the factory fit requires Rearm. |
| Roof | None, Machine gun, Laser or Flamer. The stratagem launcher keeps its own mount. |
| Legs | Current condition of each leg. Motor upgrades are reserved for later. |

**View Steel** and **View Rearm** open a missing prerequisite. **Install** or **Replace** starts a Vehicle Framework job. Haulers deliver the listed materials and constructors do the work. Each suit takes one order at a time. You can browse other parts, return with **View job**, or cancel before completion. A previous weapon stays in place until its replacement is ready.

To undo an arm change, select the original weapon, then **Restore factory**. To clear the roof, choose **None** and **Remove weapon**. Undo dependent changes before removing their parent. For example, remove Seamless Welds before Steel. Removing a material-based retrofit asks for confirmation and returns only part of its cost.

The steel retrofit adds interlocking seams and rivets to the cab, limbs and weapon housings. Seamless welds remove the visible welds while retaining the structural outlines. Chemfuel adds a rear tank and moves access to the roof. Rearm adds a swinging cassette door to each missile pod and a belt port to each Gatling.

| Upgrade | Steel | Components | Plasteel | Advanced components | Added market value |
| --- | ---: | ---: | ---: | ---: | ---: |
| Steel | 350 | 6 | 0 | 0 | 857 |
| Chemfuel | 150 | 12 | 10 | 2 | 1,159 |
| Rearm | 100 | 8 | 5 | 1 | 691 |
| **Total** | **600** | **26** | **15** | **3** | **2,707** |

**Customize** shows the value of each kit in silver. Each finished retrofit adds its ingredients' current base market value to that suit. Changes to ingredient prices or recipes also apply to installed kits when the save loads. Removing a kit removes its contribution. The table uses standard RimWorld material prices.

On the tested RimWorld 1.7 setup a new Patriot is worth **1,800 silver**. RimWorld treats it as a pawn without the Moving and Manipulation capacities, so its 5,000 base value gets multiplied by 0.6 twice. The upgrades add their full value after that calculation. A Patriot with all three is worth **4,507 silver**. The War Table price is separate.

If you load a save from 0.1.21.1, completed retrofits stay installed. For unfinished work, Vehicle Framework credits the materials already delivered toward the new requirements.

- Steel enables repairs, including destroyed limbs. It adds 440 kg and reduces sharp and blunt armor by 20%. Existing damage remains.
- Chemfuel enables refueling. The new tank starts empty. Acceleration drops by 20%. Top speed falls from 3.70 to 2.96 cells per second before movement modifiers.
- Rearm enables ammunition deliveries to working arms and eligible roof weapons while parked. It also unlocks individual arm choices. Use the arrows to move between all three pages.

Removing the chemfuel system restores the exact sealed E-710 reserve. Drain any remaining chemfuel before removing the system to avoid losing it. The fuel gauge controls the refueling target.

With **Auto-rearm** enabled, haulers take matching ammunition to the weapons directly. At a machining table, 14 steel and 2 chemfuel make 250 Patriot rotary rounds. Another bill uses 14 steel and 8 chemfuel to make 2 Patriot rockets. Cargo space stays at 80 kg.

## Paint

Select an exosuit and open **Customize → Paint**. Use the arrows to rotate the fitted model. Pick a swatch, drag the RGB sliders or enter a six-digit hex color with or without `#`. **Apply paint** updates this suit immediately. **Cancel** discards the draft. Painting costs no materials and leaves vehicle jobs, equipment and stats alone.

| Zone | Default source | Painted surfaces |
| --- | --- | --- |
| Chassis | Factory finish | Cab, roof and fitted hull plates |
| Panels | Chassis | Knee panels, leg armor and the default arm color |
| Accent | Chassis | Hatch and knee markings and the default arm stripes |
| Left arm or Right arm | Panels | That shoulder, weapon housing and armor cap |
| Left stripe or Right stripe | Accent | That arm's bands and markings |

Changing a linked color makes it independent. **Unlink** pins the inherited RGB before you change its parent. **Match** restores the link. Left and right are the pilot's sides, so left appears on the viewer's right from the front. Colors stay with the socket even when it is empty.

**Factory** restores the delivered model's colors and clears all overrides. The Emancipator, Lumberer and Breakthrough presets change only the colors. The preview shows the complete fitted suit in a neutral stance. The map keeps the current damage, lighting and movement. Earlier saves retain the original finish until you apply paint.

## Additional armor

Select **Chassis → Armor**. Each kit covers the hull, hips, both arms and both legs. The percentages use the original titanium rating of each part. Steel can be fitted before or after the plates. Armor preserves current and maximum HP, heat protection, fuel and top speed. Acceleration penalties multiply the engine's existing acceleration. These kits do not enable repairs.

| Order | Steel | Components | Plasteel | Work shown | Added value | Extra mass | Sharp and blunt | Acceleration |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Bolted | 240 | 4 | 0 | 50 | 584 | 120 kg | +20% | −5% |
| Welded | 400 | 8 | 20 | 100 | 1,196 | 200 kg | +40% | −10% |
| Bolted → Welded, remaining bill | 160 | 4 | 20 | 50 | 612 | 80 kg | +20% | −10% total |

**Weld plates** reuses the bolted kit. The old plates keep working until the job finishes. Canceling an unfinished conversion leaves them fitted. Both routes end with one welded kit, with the same value and removal refund. Select **None** to remove it before switching back to Bolted. The underlying titanium or steel stays in place.

| Healthy suit | Mass | Vanilla sharp, body / limbs | Vanilla blunt | CE sharp, body / limbs | CE blunt |
| --- | ---: | ---: | ---: | ---: | ---: |
| Titanium | 2,200 kg | 125% / 75% | 45% | 25 / 12 mm | 24 MPa |
| Titanium + Bolted | 2,320 kg | 150% / 90% | 54% | 30 / 14.4 mm | 28.8 MPa |
| Titanium + Welded | 2,400 kg | 175% / 105% | 63% | 35 / 16.8 mm | 33.6 MPa |
| Steel | 2,640 kg | 100% / 60% | 36% | 20 / 9.6 mm | 19.2 MPa |
| Steel + Bolted | 2,760 kg | 125% / 75% | 45% | 25 / 12 mm | 24 MPa |
| Steel + Welded | 2,840 kg | 150% / 90% | 54% | 30 / 14.4 mm | 28.8 MPa |

The hull and hips use the body rating. The arms and legs use the limb rating. Combat Extended also scales protection by component efficiency. Stopped rounds can wear armor down. The game keeps Vehicle Framework's combined health rule.

Under CE 17.8 a fresh welded titanium hull stops an ordinary .50 BMG FMJ hit without wear. Its limbs can still take damage. AP and sabot can also damage the hull. The added rating does not grant caliber immunity. A penetrating round can damage both armor and the underlying component, so a higher rating does not guarantee a longer engagement against heavy weapons.

## Arm and roof choices

Install **Rearm** and choose either arm on the diagram. Each side accepts every weapon below, the factory Gatling or missile pod, or an empty socket. Matching pairs and mixed pairs both work. All four models accept the Lumberer cannon, flamethrower, flak cannon and shield on either side. These four weapons retain their factory geometry without extra shoulder plates. Armor bonuses still apply. New ballistic arms arrive empty. Stowing a weapon keeps its ammunition or heat with that weapon on the same side. Changing guns preserves damage to the socket.

| New weapon per arm | Operation in Pilot mode | Service | Steel / components / plasteel / advanced components | Added value |
| --- | --- | --- | ---: | ---: |
| Emancipator twin autocannon | Hold to alternate barrels every 30 ticks | 75 shells across the two helical magazines | 180 / 10 / 15 / 1 | 997 |
| Anti-tank cannon | Click once per shot. The suit braces for 60 ticks and the gun cycles in 150 ticks | Six 120 mm shells in the rear drum | 220 / 12 / 25 / 1 | 1,227 |
| Gatling laser | Hold to accelerate from one pulse every 36 ticks to one every four ticks | At 75 heat the vents purge for 240 ticks | 140 / 14 / 40 / 2 | 1,474 |
| Lumberer cannon | Fire on the move. The gun cycles in 150 ticks | 25 Lumberer 75 mm shells | 220 / 12 / 25 / 1 | 1,227 |
| Flamethrower | Hold to project flame | 500 units from 50 chemfuel | 125 / 7 / 10 / 0 | 551.5 |
| Flak cannon | Fire one spread per shot | Six loaded and 64 in reserve | 180 / 10 / 20 / 1 | 1,042 |
| Ballistic shield | Use that arm's trigger to bash | Guards a 120° arc | 200 / 5 / 20 / 0 | 720 |

The four new conversion bills are provisional. Flak reserves stay with their sockets. Installing two shields gives each side its own damage pool. Only one shield intercepts each frontal hit and they share a single bash recovery.

Only the six-round anti-tank cannon interrupts walking for one second at normal speed. The suit resumes its path or the current movement input after recoil. The laser's hot vents remain visible at night. On the far arm the hull hides the steam until it clears the silhouette.

Steel changes the shoulder and receiver finish on each of these weapons. The welds follow panel edges. Seamless welds retain the steel color and panel outlines. This finish is independent of extra armor.

At the machining table, 18 steel and 4 chemfuel make 25 autocannon rounds or 25 flak shells. Two 120 mm anti-tank shells cost 24 steel and 8 chemfuel. Five Lumberer 75 mm shells cost 15 steel and 5 chemfuel. One chemfuel adds 10 units of flame fuel independently of the engine retrofit. The 75-round capacity above applies to a converted arm. Factory Emancipator sockets retain their 100-round magazines. Leave Auto-rearm enabled and park the suit. Haulers can deliver a partial load. The laser needs no shells.

### Lumberer service

The Lumberer cannon now takes **75 mm shells**. Its 25 rounds weigh 25 kg as loose stock. Six 120 mm anti-tank rounds weigh 133.8 kg. The cannon keeps firing on the move. The larger gun briefly stops the suit with each shot.

| Weapon | Damage in Vanilla | CE direct damage | CE sharp penetration | CE explosive damage |
| --- | ---: | ---: | ---: | ---: |
| Lumberer 75 mm | 100 | 206 | 120 | 60 |
| Anti-tank 120 mm | 180 | 405 | 420 | 208 |

The 75 mm uses the loaded weight of the Bulldog's regular AP round in Combat Extended 17.8, 1 kg. Its sharp penetration sits between AP and APCR. The 120 mm follows CE's 22.3 kg HEAT round. Its direct damage, penetration and blast match the reference values, with the exosuit's own projectile path and blast falloff. Both guns retain dedicated ammunition, recipes and effects. They require no additional vehicle packs.

With **Rearm** installed, one hauler services one arm at a time. The outboard hatch folds into a tray and guides the cassette into the receiver. The window shows the last three shells. The flamethrower uses two twist-lock cylinders. A delivery of up to 25 chemfuel exchanges one cylinder in six seconds at normal speed. Larger deliveries exchange both in eleven seconds. A cannon load takes six seconds. Stock is consumed only at completion.

An upgrade from 0.1.21.14 preserves magazine counts, including stowed arms. Existing stockpiles of anti-tank shells keep their original type. A hauler already working at a Lumberer with an old load can finish that one job on the old timer. A pending pickup needs the correct ammunition and may be dropped. New jobs use the 75 mm recipe. The same reload works on either arm under the factory, bolted and welded shoulders.

### Controls and ammunition

In Pilot mode the laser gauge starts white at 0 and fills through amber to red at 75. It empties as the vents close. A ballistic gauge counts rounds remaining. Empty sockets show an empty bracket, unloaded ballistic weapons show a red 0 and broken arms show red dashes.

Outside Pilot mode, a drafted pilot uses miniguns and Gatling lasers automatically by default. Each explosive weapon type has its own opt-in toggle. Manual orders take priority. Costs and performance are provisional.

The roof mount tracks nearby hostiles independently. Fit one of the following weapons.

| Weapon | Supply |
| --- | --- |
| Machine gun | 175 Patriot rotary rounds, separate from both arm magazines |
| Laser | Heat and cooldown |
| Flamethrower | 120 shots, ten per whole unit of chemfuel, separate from engine fuel |

## What this checkout contains

The repository includes the C# source, XML definitions, [player guide](Mod/README.txt), [version history](CHANGELOG.md) and separate [test fixtures](Tests/). The gameplay assemblies exclude the test fixtures.

**A clone can compile both assemblies but cannot run as a standalone mod.** The playable package also contains 17 model and animation data files, textures and sounds. These are excluded along with game files and third-party binaries. Keep the source checkout outside the game's Mods directory.

## Dependencies and saves

Cinematic Combat Effects (CCE) is optional. For the full Hellbomb fireball, mushroom cloud and debris, use CCE 1.0.0 RC 3 and the Super Destroyer 0.4.96 build with RC 3 support, or a later compatible pair. CCE draws the cloud. If either interface is missing, self-destruct shows one vanilla flash. The fuse, 24-cell damage radius and sound work the same either way. Landing dust remains visible.

Super Destroyer 0.4.96 uses CCE with GroundMarksV1 for a seven-second landing print. With the full Hellbomb effects active, Super Destroyer also leaves a crater. Set crater lifetime and optional Home area cleaning in CCE. Earlier Super Destroyer versions keep their original landing print. Loading and saving without CCE on Super Destroyer 0.4.96 removes existing Super Destroyer cosmetic craters from that save. The Patriot has no separate mark settings or CCE assembly dependency.

Load Harmony, Vehicle Framework, Vehicle Physics and Super Destroyer before SEAF Vehicles. If used, load Combat Extended before Super Destroyer. SEAF Weapons Lite is optional. [LoadFolders.xml](Mod/LoadFolders.xml) selects the backend. Stay on the same combat backend throughout a save.

Use the Super Destroyer package with ID `mow.superdestroyer`. The earlier player build and the original Super Destroyer 0.4.93 source snapshot use `superdestroyer.prototype`. Check the package ID as well as the version. Do not combine the two Patriot packages or enable the practice range alongside this mod.

## Build the assemblies

Use Python 3.11 or newer, a .NET SDK with C# 10 support and local copies of the game and dependencies. The test build used RimWorld 1.7.5041 rev1065, SDK 6.0.202, Harmony 3.0.5.0, Vehicle Framework 1.7.2537 and Vehicle Physics 1.3.8. Both backends compile against Super Destroyer 0.4.96.1. The same DLLs support 0.4.119. The CE build used Combat Extended 17.8.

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
- Results go to `Build/Vanilla/SEAFVehicles.dll` and `Build/CE/SEAFVehicles.dll`. The trial used deterministic compilation without debug symbols.
- Use `python build.py --verify --probe` to verify the final range probe as well. It compiles into `Build/Tests/` and stays separate from gameplay. This command never launches the game. Running the probe requires the private range harness, fixtures and assets. Keep it out of normal colonies.

Verification checks the source, mod text, game version, compiler, reference set and resulting DLLs against [build-info.json](build-info.json). The original ZIP is unnecessary. The aggregate fingerprints hash UTF-8 lines of `<sha256>  <name>` in name order, with a trailing LF per entry. Source and mod paths are relative to this checkout with forward slashes. References and the original trial source fingerprint use bare file names. The compiler processes the original source names in case-insensitive order and then the 17 entries in `appendSources` in the recorded order.

### Experimental weapon data

The [arm exporter](Tools/ExportArms.ps1) uses the private geometry studies, the pinned 0.1.21.4 checkout and local reference data. It writes three external meshes for the animated arms. The [helical magazine](Tools/Helical.cs) and [tapered shoulder](Tools/Shoulders.cs) builders run during export. The [reaction sampler](Tools/stagger.py) takes a local walker GLB and a destination path for `Model/brace.bin`. It keeps the pelvis motion of the backward stagger and leaves root travel to vehicle physics. The runtime uses the exported files directly. These optional asset steps need separate inputs and play no part in compiling the mod.

The [icon renderer](Tools/RenderIcons.ps1) takes a local `-Model` directory containing the complete rig, three retrofit meshes, six factory arms and both factory motion files. Supply an empty `-Output` directory and use PowerShell 7 with the .NET 6 SDK and Windows Desktop reference pack. The three retrofit icons go under `Common/Textures/UI/Patriot/Arms` and the seven new suit and equipment thumbnails under `Common/Textures/UI/Patriot/Factory`. The War Table uses separate catalogue, white, Native and Ivory artwork for each suit.

### Optional rearm sounds

With NumPy installed, run `python Tools/rearm_audio.py "<local Common/Sounds/Patriot directory>"` against a matching local sound bank. The [mixing script](Tools/rearm_audio.py) checks ten source recordings and verifies the eight resulting cues in memory. Supply `--write` to save a local copy into a new `Build/RearmAudio` folder. Existing output is never overwritten. The recordings remain subject to the [third-party notices](THIRD_PARTY_NOTICES.md).

The [Lumberer sound builder](Tools/lumberer_audio.py) verifies 16 short effects against the [build record](build-info.json). Run `python Tools/lumberer_audio.py` with one `--bank <directory>` argument for each of the four decoded banks listed in the script. An optional `--out <new directory>` writes the verified WAVs. The mix uses local walker, GR-8 and FLAM-66 recordings timed to the shoulder and canister motions. The walker clips have known bank names, but their original event assignments are unconfirmed.

### Extending the equipment menu

The Patriot uses `ArmoryProperties` to replace its own inspect tab. Vehicle Framework still stores the installed node keys, prerequisites, ingredients and jobs. The diagram uses a cached front view of the suit's local model. It redraws only when fitted equipment changes.

Add a `Patriot.ExoNode` in [PatriotRetrofits.xml](Mod/Integration/Defs/PatriotRetrofits.xml) with the usual Vehicle Framework fields and these menu fields.

| Field | Purpose |
| --- | --- |
| `slot` | `Core`, `Armor`, `LeftArm`, `RightArm`, `Roof` or `Legs` |
| `caption` | Short label below the icon. Keep the full name in `label`. |
| `order` | Ascending display order within that section. Put lighter armor first. |

The first visible Armor or Legs node replaces its preview. Four choices fit on each page. For mutually exclusive equipment, declare reciprocal `replaces` entries for every alternative on the same mount. Keep independent mounts separate. The standard arms and empty roof are represented by the absence of a modification. A new weapon still needs its own gameplay and art support.

### Verifying the tab

The optional range probe exercises the actual inspect tab at 720p and 1080p. Its input hooks exist only in the separate test assembly, inside a private headless game with an explicitly selected test profile. `hangar` and `hangarfull` cover navigation, prerequisites, ordering and cancellation. `hangarjob` and `hangarresume` exercise materials, construction, reload and arm changes. `hangarsets` covers a Steel-equipped fixture, roof changes and switching vehicles. `hangarlegacy` checks an earlier Armory 13 save.

[Deployment checks](Tests/FactoryCalls.cs) use `factorycalls` on a fresh fixture, `factoryresume` on its in-flight save and `factorylanded` on the resulting save. Use `factorydirect` separately to exercise the order queue. Run [factory combat and workshop checks](Tests/FactoryCombat.cs) with `factorycombat` and `factoryworkshop` on the `factoryresume` save. Load the combat save using `factorycombatload` to verify the partially reloaded cylinder and remaining ammunition.

[Lumberer service checks](Tests/LumbererService.cs) use `lumberproof` to observe the two live hauler jobs, including both socket angles, sound playback and resource counts. `lumberfilm` captures both actions at two simulation ticks per frame with a three-quarter view. `lumberprofile` captures a side view. To compare live projectile definitions with other tank guns, `lumbershells` additionally requires Vanilla Vehicles Expanded, its Tier 3 pack and their dependencies. Use `lumberinterrupt` on a landed fleet for cancellation, partial deliveries and mixed ammunition. `lumberswap` fires both cannon types through the same turret and then services both arms on opposite sockets. Cases suffixed `c` and `t` cover the cannon and flamethrower respectively. Pair `lumberhold` with `lumberresume` for mid-job saves and `lumberold` on 0.1.21.14 with `lumbercarry` on the new player for migration.

[Socket checks](Tests/SocketTrials.cs) cycle the four additional weapon choices on both sides of each chassis. Use `factorysockets` from a landed fleet and `factorysocketsload` and `factorymirror` from that save. These check market value, ammunition, hauler jobs, repeated swaps, pilot controls, damage and shield interception. From a landed fleet, `factoryinstall` selects both arms through the tab and follows the colony's material hauling and construction jobs. `factorycustom` uses a prior experimental fixture with partially used, stowed magazines and custom paint.

[Registry checks](Tests/RegistryChecks.cs) exercise raw XML tokens and ambiguous input separately from gameplay. On the unstable ship, [native orders](Tests/NativeStratagems.cs) use `factorynative` and `factorynativeload` to check all three former conflicts. The `factorymix` and `factorymixair` cases put the corresponding vehicle and ship orders on the same contract. Append `load` to recheck each saved queue. [Ship scenarios](Tests/ShipScenarios.cs) cover regular orders in groups 1–3, unstable additions in 4–8, the fleet in 9, optional equipment in 10–13 and Pelican arrival in 14. CE group 15 uses the ship's manifest helper to simulate the retired combined allowance on a paid MG-43 hire.

[Paint checks](Tests/PaintChecks.cs) use `hangarpaint` or `hangarpaintwide` with a fresh fixture. Continue with `hangarpaintload` or `hangarpaintloadwide` from that run's save. These cover color links, previews, paused updates, weapon changes, shared rendering, fitted armor and hull damage. Use `hangarpaintlegacy` with a single Patriot saved before this version to check the original finish.

[Arm trials](Tests/ArmTrials.cs) exercise single, paired and mixed arms, independent damage, rearm prerequisites, heat and save restoration. Run `acarms`, `atarms` and `laserarms` from a fresh fixture, then `acresume`, `atresume` and `laserresume` from their respective saves. Run `mixedarms`, `armtargets`, `armauto` and `hangararms` separately. `lumbererright`, `lumbererleft` and `atcontrol` compare pilot and ordered movement during a shot. Load a mid-cycle save with `heavyload` and then `heavyswap` to verify that a refit preserves cooldown without transferring recoil. [Arm range](Tests/ArmRange.cs) includes optional `armshow`, `braceview` and `steamview` recording fixtures. These check the service and firing sequence, recoil during pilot and route movement, and near and far vent visibility at night. They write large image sequences, so keep them out of routine runs.

[Plate checks](Tests/PlateChecks.cs) cover the six loadouts, live physics, material accounting, conversion, save restoration and removal. [Enemy trials](Tests/ArmorBattles.cs) order hostile pawns to attack a crewed suit with automatic fire disabled. The separate CE panel test applies a known round to a specified component. Neither fixture is loaded by the normal mod.

For the isolated range host, run `platesmatrix` and load its output with `platesload`. The paid job sequence is `platesjob` → `platesresume` → `platesdone`, using the previous save each time. The separate `platesclaim` test checks reservation cleanup with one working constructor and two pawns between jobs. Only CE supports `platesrounds`. Give each test a fresh output directory.

For a timed trial, start from an empty range seed. Set `PATRIOT_CASE` to `battle-rifle`, `battle-lmg`, `battle-lancer`, `battle-pikeman`, `battle-blaster` or `battle-scyther`. CE also supports `battle-lmgap`. Set `BATTLE_COUNT` to four gunners, three ranged mechanoids or one scyther, `BATTLE_TICKS` to 18000 and `BATTLE_MAGAZINES` to 16. The three-shooter line uses `BATTLE_SPACING=1` for outer shooters two cells from center or `2` for four cells. Change `BATTLE_SEED` between runs. Each seed rotates the order of the six kits.

Read `battle.csv` for end reasons and event ticks, `battle-attackers.csv` for actual firing activity, `battle-hp.csv` for condition over time and `battle-events.csv` for component damage. Divide event ticks by 60 for elapsed seconds. Negative event ticks mean that event was never observed. A timeout or an exhausted magazine supply gives only a lower bound on survival. CE can evaluate multiple layers for one hit. Check component HP changes before inferring penetration or shot counts from notifications.

## Source guide

| Area | Entry points |
| --- | --- |
| Loadout, drop and beacon queue | [DropCall](Source/DropCall.cs), [Orbital](Source/Orbital.cs), [MountedLauncher](Source/MountedLauncher.cs) |
| Movement and pilot controls | [WalkerPhysics](Source/WalkerPhysics.cs), [Pilot](Source/Pilot.cs), [PilotAim](Source/PilotAim.cs) |
| Customize tab | [Menu](Source/PatriotUpgrades.cs), [Slot and job rules](Source/Armory.cs), [Silhouette](Source/ArmoryDiagram.cs) |
| Paint | [Controls](Source/PatriotPaint.cs), [Fitted preview](Source/PaintPreview.cs), [Color links and masks](Source/PaintScheme.cs) |
| Retrofits and service | [Upgrade nodes](Mod/Integration/Defs/PatriotRetrofits.xml), [Retrofit](Source/Retrofit.cs), [SealedTank](Source/SealedTank.cs), [Rearm](Source/Rearm.cs), [Jobs and bills](Mod/Integration/Defs/PatriotService.xml) |
| Plate geometry | [Attachments and draw pass](Source/PlateLayout.cs), [Chassis](Source/PlateBody.cs), [Shoulders](Source/PlateShoulders.cs), [Legs](Source/PlateLegs.cs) |
| Damage and weapons | [Armor](Source/Armor.cs), [Weapons](Source/Weapons.cs), [AutomaticFire](Source/AutomaticFire.cs) |
| Arm loadouts and pilot gauges | [Armament](Source/Armament.cs), [PilotAmmo](Source/PilotAmmo.cs), [Loader](Source/Loader.cs), [Service](Source/Service.cs) |
| New weapons | [Arm kinematics](Source/ArmRig.cs), [Panel finishes](Source/ArmSkin.cs), [Ammunition and heat](Source/CannonState.cs), [Anti-tank flash](Source/HeavyBlast.cs), [Pulses](Source/ArmLaser.cs), [Steam](Source/LaserVents.cs) |
| Roof station | [RoofMount](Source/RoofMount.cs), [Auxiliary](Source/Auxiliary.cs), [Ballistics](Source/Ballistics.cs), [Laser](Source/Laser.cs), [Flamer](Source/Flamer.cs) |
| Drawing and effects | [RigData](Source/RigData.cs), [Raster](Source/Raster.cs), [Lamps](Source/Lamps.cs) |
| Definitions | [Common](Mod/Common/Defs/), [Integration](Mod/Integration/Defs/), [Vanilla](Mod/Vanilla/Defs/), [CE](Mod/CE/Defs/) |

## License and credit

[SEAF Vehicles: Patriot](https://github.com/Masterofworlds22/SEAF-Vehicles) by **Masterofworlds22** uses [CC BY-NC-ND 4.0 with additional permissions](LICENSE) for the original material covered by the license. You can share it unchanged for noncommercial purposes with credit and the required notices.

You can publish free translations, compatibility patches and original add-ons that require this mod. Freely accessible monetized gameplay videos, livestreams and voluntary tips are welcome. Paid copies, paywalls and paid early access are outside these permissions.

[Third-party notices](THIRD_PARTY_NOTICES.md) explain the separate rights covering games, dependencies and media.

> Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon.
