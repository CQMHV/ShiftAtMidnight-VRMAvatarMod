# Changelog

Notable changes to Shift At Midnight Avatar Mod are listed here, newest first.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Added

- The startup log reports AvatarMod, game, Unity and BepInEx versions for compatibility reports.

### Changed

- A missing lobby API stops lobby polling until restart while local avatar updates continue. The F8 menu reports disabled lobby sync or player binding.

## [0.1.0] - 2026-12-15

### Added

- Load self-contained VRM 1.0 avatars on Windows x64 with BepInEx 6 IL2CPP.
- Press **F8** to choose an avatar, refresh the model list or switch back to the original character. The menu supports English and Simplified Chinese.
- Use an ID derived from the model file or set a custom ID in `avatar.json`.
- Share model IDs through the Steam lobby. Teammates with the mod use their own local copies of matching avatars. Sharing is enabled by default and can be turned off. Model files stay on your device.
- Set a global fallback avatar and override it for individual teammates whose models are missing locally. Preferences are saved on your device.

[Unreleased]: https://github.com/CQMHV/ShiftAtMidnight-AvatarMod/compare/v0.1.0...main
[0.1.0]: https://github.com/CQMHV/ShiftAtMidnight-AvatarMod/releases/tag/v0.1.0
