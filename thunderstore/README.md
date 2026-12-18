# VRMAvatarMod for Shift At Midnight

Bring your own **VRM 1.0** character to a shift. View your avatar from the front or behind, adjust the camera and choose what to display when a teammate's model is missing. The mod animates mapped fingers and simulates hair, tails and accessories with embedded SpringBone settings.

## Install on Windows x64

The menu follows the game language. Keep `VRMAvatarMod.Localization.json` beside the plugin DLL. No avatar is included.

- **Mod manager** — Install **VRMAvatarMod** in your Shift At Midnight profile and launch the modded game once to create the model folder.
- **Manual download** — Close the game and install [BepInEx 6 IL2CPP](https://thunderstore.io/c/shift-at-midnight/p/BepInEx/BepInExPack_IL2CPP/) and [ShiftAtMidnightLocalizationAPI 1.0.0](https://thunderstore.io/c/shift-at-midnight/p/Ice_Box_Studio_SAM/ShiftAtMidnightLocalizationAPI/). Open this mod's ZIP and copy only the `BepInEx` and `ShiftAtMidnight-VRMAvatarMod` folders into the folder containing `ShiftAtMidnight.exe`. Merge matching folders. No mod manager is required.

## Start playing

1. Open the game directory containing `ShiftAtMidnight.exe`. Put a trusted, self-contained VRM 1.0 `.vrm` file in **`ShiftAtMidnight-VRMAvatarMod/Models/`** there. All profiles for that game installation share this folder.
2. In game, press **F8 → Refresh → Me → Player model**, select your avatar and click **Wear this model**. Close the menu with **F8**.

Choose your pet under **F8 → Me → Pet model**. Select a teammate or the default fallback and use the two tabs to set separate player and pet fallbacks. Unidentified pets use the pet default, then the game original.

In **F8 → Pests**, guests follow the host's shared model IDs by default. Turn on **Ignore host** to use your choices for pests and monsters until you leave the lobby. Each species uses your selection if the host does not share a model or you lack the file, then the game original if your selection is unavailable. An explicit original from the host takes priority.

Choose separate models for Forest Rakes, Shrieking Dolls and Mutants under **F8 → Monsters**. CombatMod is optional. It enables pet pounces, downed poses and rescue animations. Use CombatMod 1.2.0 or later for separate Mutant models.

Under **Rat death** and **Roach death**, keep the living model (default), select another VRM or choose the game original. Rats lie on their side. Cockroaches leave a flattened front or back print that you can mop up. The host shares these choices and the network IDs and sizes of confirmed rat drops.

## Camera

| Control | Action |
| --- | --- |
| F5 during a shift | Cycle between first-person, rear and front views |
| Mouse wheel | Zoom in or out |
| Hold Alt and move the mouse | Orbit your character |
| F8 → Camera & face | Adjust the camera, remember your view or toggle auto blink and voice lip sync |

## Playing with friends

Steam lobby sharing is enabled by default. The mod shares identifiers, never model files. Players who want to see the same avatar need the mod and a matching local model. You can turn sharing off in **F8**, choose a default fallback or override it for a particular teammate.

[Custom model IDs and supported features](https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/blob/main/docs/Models.md) · [Simplified Chinese guide](https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/blob/main/README.zh-CN.md) · [Report an issue](https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/issues)

The mod is licensed under AGPL-3.0-only. Models retain their own licenses.
