# Changelog

Notable changes to ShiftAtMidnight-VRMAvatarMod are listed here, newest first.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

## [1.4.0] - 2026-12-18

### Added

- Choose separate VRMs for Forest Rakes, Shrieking Dolls and Mutants under **F8 → Monsters**. Models follow the original monster animations.
- Guests follow the host by default. Missing models use your local choice, then the game original. **Ignore host** lasts until you leave the lobby.
- With CombatMod, pets pounce when attacking and use player animations when downed and rescued. Ground alignment keeps downed pets visible.

CombatMod is optional. Install CombatMod 1.2.0 or later to give Mutants a different appearance from Forest Rakes.

## [1.3.0] - 2026-12-17

### Added

- Choose what remains after a rat or cockroach dies in **F8 → Rats & cockroaches**. Keep the living model by default, choose another VRM or use the game original.
- Rat drops show a small, reclining model at the live rat's scale. Other sources of flesh are unaffected.
- Cockroaches leave a washable print of the selected model, face up about one third of the time and face down otherwise. The game's random roll sets the print to 1–3 times the living model's footprint along each axis.
- Guests follow the host's death appearance settings unless they enable **Ignore host**. The host also shares network IDs and dimensions for rat drops.

### Changed

- The wardrobe follows all nine game languages. Change the language in the game settings. The separate language button has been removed.
- Manual installs now require ShiftAtMidnightLocalizationAPI 1.0.0. Keep `VRMAvatarMod.Localization.json` beside the plugin DLL.

### Fixed

- Opening the wardrobe blocks local gameplay controls until it closes.
- Reduce flashes of the original model when picking up, throwing or dropping rats, spawning creatures and switching between VRMs.
- Retry temporary creature pose and size errors and clear their warnings when the model recovers.

## [1.2.0] - 2026-12-17

### Added

- Choose separate models in **F8 → Rats & cockroaches**. Rats keep their appearance when carried or thrown.
- Guests follow the Steam lobby host by default. **Ignore host** uses personal choices for both species until you leave.
- If the host has no shared choice or you lack the matching file, each species uses your selection, then the game original. An explicit original from the host takes priority.
- Creature models follow the original body, head and limb poses. Cockroaches use the front and rear pairs of legs to guide the VRM's arms and legs.

### Fixed

- Size first-person held rats using the original spine and the VRM's torso proportions.
- Keep cached VRM meshes, materials and textures alive across scene cleanup and rebuild invalid assets before reusing them.
- Keep first-person held items hidden while the UI camera renders in rear and front third-person views.

## [1.1.0] - 2026-12-16

### Added

- Choose a VRM for your pet in F8 → Me → Pet model. Pet appearances support Steam lobby ID sharing, independent per-player and global fallbacks, idle, walking and eating poses, blinking and SpringBone motion.
- Automatic blinking and game voice lip sync for VRM 1.0 avatars with preset morph bindings. Each feature has its own switch in F8 → Camera & face.
- Missing vowel bindings can use VRChat morph names. Missing blink bindings use VRChat names first, then MMD.

### Changed

- In F8, choose yourself, a teammate or the default fallback, then select the player or pet tab. Update everyone in the lobby for pet sharing. When the game supplies no owner, use distinct pet names so the mod can identify each pet locally.

### Fixed

- Fixed transparent hair and other overlapping surfaces drawing in the wrong order by honoring MToon depth writing and render queue offsets.

## [1.0.1] - 2026-12-16

### Changed

- The Thunderstore ZIP now includes the same two installation folders as the GitHub Windows ZIP for manual installation.

## [1.0.0] - 2026-12-16

### Changed

- The project is now named **ShiftAtMidnight-VRMAvatarMod**. The plugin ID, preferences filename and lobby key use `shiftatmidnight.vrmavatarmod`. Earlier settings and lobby announcements are not read.
- The model library now lives in `ShiftAtMidnight-VRMAvatarMod/Models/` under the game directory. All profiles for the same installation share this folder.

### Added

- A dedicated Thunderstore package declares the BepInEx 6 IL2CPP dependency for mod managers.
- Press **F5** during gameplay to cycle between first-person, rear and front views. Scroll to zoom, hold Alt to orbit, or open **F8 → Camera** to adjust the position and remember the view across sessions.
- Third-person views now show walking, running, crouching and airborne poses. Equipped items stay visible with a custom avatar.
- VRM 1.0 SpringBone simulates avatar hair, tails and accessories locally using the springs, spheres and capsules embedded in each model.
- VRM hands automatically align to the wrists and blend between relaxed, one-handed and two-handed poses using the avatar's finger bones. No animation files are needed.

For manual installation on Windows x64, download **ShiftAtMidnight-VRMAvatarMod-1.0.0-win-x64.zip**. You need BepInEx 6 IL2CPP and your own VRM 1.0 model. See the [installation guide](https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/blob/v1.0.0/README.md#play) and [compatibility notes](https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/blob/v1.0.0/docs/Compatibility.md).

## [0.2.0] - 2026-12-16

### Added

- The `[Compatibility]` line in `BepInEx/LogOutput.log` reports the VRMAvatarMod, game, Unity and BepInEx versions.
- A [compatibility guide](https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/blob/v0.2.0/docs/Compatibility.md) and [report form](https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/issues/new?template=compatibility.yml) let players share working builds and report problems.

### Changed

- A missing lobby API stops lobby polling until restart while local avatar updates continue. The F8 menu reports disabled lobby sync or player binding.
- Startup messages no longer include the local model directory.

This release has not been tested in game. See the [installation guide](https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/blob/v0.2.0/README.md#play) before upgrading.

## [0.1.0] - 2026-12-15

### Added

- Load self-contained VRM 1.0 avatars on Windows x64 with BepInEx 6 IL2CPP.
- Press **F8** to choose an avatar, refresh the model list or switch back to the original character. The menu supports English and Simplified Chinese.
- Use an ID derived from the model file or set a custom ID in `avatar.json`.
- Share model IDs through the Steam lobby. Teammates with the mod use their own local copies of matching avatars. Sharing is enabled by default and can be turned off. Model files stay on your device.
- Set a global fallback avatar and override it for individual teammates whose models are missing locally. Preferences are saved on your device.

[Unreleased]: https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/compare/v1.4.0...main
[1.4.0]: https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/compare/v1.3.0...v1.4.0
[1.3.0]: https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/compare/v1.2.0...v1.3.0
[1.2.0]: https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/compare/v1.1.0...v1.2.0
[1.1.0]: https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/compare/v1.0.1...v1.1.0
[1.0.1]: https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/compare/v1.0.0...v1.0.1
[1.0.0]: https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/compare/v0.2.0...v1.0.0
[0.2.0]: https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/releases/tag/v0.1.0
