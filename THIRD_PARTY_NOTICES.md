# Third-party notices

The [CC BY-NC-ND 4.0 license and additional permissions](LICENSE) apply only to original material the project has the right to license. The original player package credits the SEAF Vehicles project. Its current package is titled **SEAF Vehicles: Patriot** and credits **Masterofworlds22**. Preserve applicable author credits, copyright notices and license terms when reusing material.

## RimWorld and Helldivers 2

RimWorld, its game assemblies and the associated game content belong to Ludeon Studios or their respective rights holders. The [RimWorld EULA](https://rimworldgame.com/eula/) separately governs mod distribution. Distribute RimWorld mods free of charge unless Ludeon has given prior written consent. The project license and additional permissions do not override those terms.

Helldivers 2 names, insignia, vehicle designs, models, animations, textures, recordings and other third-party material remain with their respective rights holders. This unofficial fan project has no affiliation with or endorsement from Arrowhead Game Studios or Sony Interactive Entertainment.

## Separately installed dependencies

| Dependency | Use in this project |
| --- | --- |
| [Harmony](https://github.com/pardeike/Harmony) | Runtime patches through `0Harmony.dll` |
| [Vehicle Framework](https://steamcommunity.com/sharedfiles/filedetails/?id=3014915404) | Vehicle definitions, occupants, movement and damage. Build references include Vehicles, SmashTools, SmashTools.PathFinder and AnimationKit. |
| [Vehicle Physics](https://steamcommunity.com/sharedfiles/filedetails/?id=3857279032) | Vehicle movement integration through `VehicleTurretStabilizer.dll` |
| [Super Destroyer](https://github.com/Masterofworlds22/Super-Destroyer) by Masterofworlds22 | Contracts, delivery and mounted stratagems. A matching separately built assembly is required for each combat backend. |
| [Combat Extended](https://github.com/CombatExtended-Continued/CombatExtended) | Optional combat backend through `CombatExtended.dll` |
| SEAF Weapons Lite | Optional companion mod referenced in load ordering |
| Cinematic Combat Effects by Masterofworlds22 | Optional Hellbomb renderer and ground mark controls through FieldEffects.dll |

These projects have their own terms. This repository includes SEAF Vehicles integration code and XML. It does not bundle dependency source or assemblies.

## Experimental arm recordings

The private 0.1.21.5 to 0.1.21.10 playtests use a locally supplied Emancipator model and a sampled walker stagger animation. The model data and animation remain outside this repository. The exporter and sampler do not grant any rights to the inputs or derived game content.

The private 0.1.21.5 to 0.1.21.10 playtests use edited motor recordings by [jasonLON](https://freesound.org/people/jasonLON/sounds/125401/) and [onursamli](https://freesound.org/people/onursamli/sounds/846905/). The local source record identifies both as [CC0](https://creativecommons.org/publicdomain/zero/1.0/). The remaining game recordings, including the LAS-12 layers, retain their respective owners' rights. The supplied IS-2 firing sample is for private testing. Its origin and redistribution rights have not been verified. Obtain clearance or substitute appropriate material before sharing a playable build.

## Runtime assets

[The rig reader](Source/RigData.cs) expects separate model, attachment, movement and damage data. [The renderer](Source/DisplayMesh.cs) contains project-specific code for displaying that data. Neither the reader nor the rendering code grants rights to the underlying designs or data.

Model files, extracted assets, textures, icons, music and sound effects are excluded. Asset references remain in the source so it corresponds to the packaged mod. Before distributing a playable build, obtain the necessary rights and include the applicable notices for any content supplied separately.

## Unofficial mod

> Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon.
