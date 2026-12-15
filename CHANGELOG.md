# Changelog

Notable changes to Shift At Midnight Avatar Mod are listed here, newest first.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Added

- VRM 1.0 SpringBone simulates avatar hair, tails and accessories locally using the springs, spheres and capsules embedded in each model.
- VRM hands automatically align to the wrists and blend between relaxed, one-handed and two-handed poses using the avatar's finger bones. No animation files are needed.

- Press **F5** during gameplay to cycle between first-person, rear and front views. Use the mouse wheel to zoom, hold Alt to orbit, or open **F8 → Camera** to adjust the position and remember the view across sessions.

## [0.2.0] - 2026-12-16

### Added

- The `[Compatibility]` line in `BepInEx/LogOutput.log` reports the AvatarMod, game, Unity and BepInEx versions.
- A [compatibility guide](https://github.com/CQMHV/ShiftAtMidnight-AvatarMod/blob/v0.2.0/docs/Compatibility.md) and [report form](https://github.com/CQMHV/ShiftAtMidnight-AvatarMod/issues/new?template=compatibility.yml) let players share working builds and report problems.

### Changed

- A missing lobby API stops lobby polling until restart while local avatar updates continue. The F8 menu reports disabled lobby sync or player binding.
- Startup messages no longer include the local model directory.

This release has not been tested in game. See the [installation guide](https://github.com/CQMHV/ShiftAtMidnight-AvatarMod/blob/v0.2.0/README.md#play) before upgrading.

## [0.1.0] - 2026-12-15

### Added

- Load self-contained VRM 1.0 avatars on Windows x64 with BepInEx 6 IL2CPP.
- Press **F8** to choose an avatar, refresh the model list or switch back to the original character. The menu supports English and Simplified Chinese.
- Use an ID derived from the model file or set a custom ID in `avatar.json`.
- Share model IDs through the Steam lobby. Teammates with the mod use their own local copies of matching avatars. Sharing is enabled by default and can be turned off. Model files stay on your device.
- Set a global fallback avatar and override it for individual teammates whose models are missing locally. Preferences are saved on your device.

[Unreleased]: https://github.com/CQMHV/ShiftAtMidnight-AvatarMod/compare/v0.2.0...main
[0.2.0]: https://github.com/CQMHV/ShiftAtMidnight-AvatarMod/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/CQMHV/ShiftAtMidnight-AvatarMod/releases/tag/v0.1.0
