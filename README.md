# ShiftAtMidnight-VRMAvatarMod

[Simplified Chinese](README.zh-CN.md) · [Model format](docs/Models.md) · [Player guide](docs/Play.txt) · [Changelog](CHANGELOG.md)

A client-side avatar mod for **Shift At Midnight** on Windows x64. Choose a local VRM 1.0 model with **F8**. Teammates with the mod see their local copy of the same model ID. Each player controls their own fallback choices.

**Testing and limitations.** Preview builds were playtested for third-person movement, hand poses, SpringBone motion and multiplayer pet sharing. The renderer uses URP/Lit and does not reproduce full MToon lighting, custom expressions, gaze or node constraints.

## Game versions

Use one Windows x64 package across game versions. Unlisted versions can load but may have untested features. See [compatibility and test results](docs/Compatibility.md) or [report a working or broken build](https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/issues/new?template=compatibility.yml).

## Play

The wardrobe follows the game language in all nine supported languages. Keep `VRMAvatarMod.Localization.json` next to the plugin DLL.

1. Choose one installation method. With a mod manager, install the Thunderstore package and launch the modded game once. For manual installation, close the game and install BepInEx 6 IL2CPP and [ShiftAtMidnightLocalizationAPI 1.0.0](https://thunderstore.io/c/shift-at-midnight/p/Ice_Box_Studio_SAM/ShiftAtMidnightLocalizationAPI/). From either the GitHub Windows ZIP or the Thunderstore ZIP, copy only `BepInEx` and `ShiftAtMidnight-VRMAvatarMod` into the directory containing `ShiftAtMidnight.exe`. Merge matching folders.
2. In that game directory, put a trusted, self-contained `.vrm` file in `ShiftAtMidnight-VRMAvatarMod/Models/`. All profiles for this installation share the folder. No avatar is included.
3. Open **F8 → Me → Player model**, choose a model and click **Wear this model**. Select **Refresh** after changing files.

Open **F8 → Me → Pet model** to choose your pet's VRM. Select a teammate or **Default fallback** and switch between **Player model** and **Pet model** to set independent local fallbacks. A missing pet model uses that teammate's pet override, then the pet default, then the original. Choose the original explicitly to skip the default.

Pets use the game's assigned player when available. Otherwise the mod checks for a unique match with your saved pet name locally. Unresolved pets use the pet default, then the original.

Open **F8 → Pests** to choose a VRM for each species. Carried and thrown rats use the same selection. Lightweight models are recommended for large groups.

Choose separate models for Forest Rakes, Shrieking Dolls and Mutants under **F8 → Monsters**. CombatMod is optional. It enables pet pounces, downed poses and rescue animations. Use CombatMod 1.2.0 or later for separate Mutant models.

Under **Rat death** and **Roach death**, keep the living model (default), select another VRM or choose the game original. Rats lie on their side. Cockroaches leave a flattened front or back print that you can mop up. The host shares these choices and the network IDs and sizes of confirmed rat drops.

Guests follow the Steam lobby host by default. Turn on **Ignore host** to use your personal choices for pests and monsters. The switch resets when you leave, even if you rejoin the same lobby. Following the host preserves your personal choices. Each species uses your selection if the host does not share a model or you lack the file, then the game original if your selection is unavailable. An explicit original from the host takes priority.

Close the menu during a shift and press **F5** to cycle through rear, front and first-person views. Scroll to zoom or hold **Alt** and move the mouse to orbit. Open **F8 → Camera & face** to adjust the camera position and enable **Remember view** across sessions.

Auto blink and lip sync are on by default. Toggle each in **F8 → Camera & face**. Your avatar opens its mouth with transmitted voice level. Teammates use approximate vowel shapes from incoming game voice. The mod does not open a microphone, save audio or send extra voice data. Live voice animation is pending playtesting.

The default ID is derived from the file contents. For a custom ID, put one model and an [optional avatar.json](docs/Models.md) in a dedicated subdirectory. Neither Unity nor an authoring SDK is required to play.

### Multiplayer and privacy

ID sharing is on by default. The mod writes the player slot, pet network number and corresponding model IDs or clear markers to Steam lobby member data. The host also shares creature and death appearance choices, plus network IDs and sizes for rat drops. It never uploads model files or pet names. Turn off **Share ID** to stop advertising your choices. A client that cannot match a slot may still display its own default fallback.

- A matching local model takes priority. An explicit original character choice displays the game character.
- When the announced ID is missing, select a teammate to override the global fallback. Select the default option to inherit it again.
- An unmatched player uses the global fallback, then the game character. Unavailable explicit personal choices display the game character.

Preferences, including per-player choices keyed by Steam ID, are stored in the current profile's `BepInEx/config/shiftatmidnight.vrmavatarmod.json`. Check which settings are included before sharing a profile.

## Develop

Use PowerShell 7 and the .NET 9 SDK with .NET 6 targeting packs. The game build references your BepInEx `core` and generated `interop` assemblies and `plugins/ShiftAtMidnightLocalizationAPI/ShiftAtMidnightLocalizationAPI.dll` locally. The tested target is Unity 6000.0.69f1 with BepInEx 6.0.0-be.788. Game updates may change the required bindings.

```powershell
# Standalone tests with a generated fixture. No game or avatar required.
dotnet run --project tests/CoreTests.csproj -c Release

# Build one plug-in DLL and run the tests.
./build.ps1

# Optionally exercise a private local model and package the player files.
./build.ps1 -BepInEx 'D:\Games\ShiftAtMidnight\BepInEx' -TestVrm 'D:\Models\Avatar.vrm' -Package
```

The build uses `-BepInEx`, then `SATM_BEPINEX`, then Windows Steam libraries in that order. For multiple matches or a custom installation, specify the BepInEx directory explicitly. The DLL is under `artifacts/bin/ShiftAtMidnight.VRMAvatarMod/release/`. Use `-Package` to create the manual ZIP and, for three-part release versions, a Thunderstore ZIP with the same DLL. Each has a SHA-256 file in `artifacts/packages/`. Private models and game libraries stay local. GitHub provides source archives for the release tag. The draft command uploads only the manual ZIP and its checksum to GitHub.

### Maintainers

Run `./check.ps1` before pushing. GitHub Actions checks tracked files, PowerShell syntax and locked NuGet dependencies, then runs standalone tests. Full builds use local game bindings.

Before drafting, move the relevant changes from `Unreleased` into a dated `## [0.1.0] - 2026-12-15` style section in [CHANGELOG.md](CHANGELOG.md). Use the exact version from `Directory.Build.props` without a leading `v`. Preview the Markdown with `./Get-ReleaseNotes.ps1 -Version 0.1.0`. A missing, duplicate or empty section stops the draft before compilation.

Only when ready to upload, run `./build.ps1 -Draft` with GitHub CLI authenticated in a clean checkout matching GitHub main. This builds, tests and uploads the ZIP and checksum to a **draft** targeting that commit. The section body becomes the release notes. The tag uses `v` plus the version. Versions containing a hyphen are marked as prereleases. Review the notes, verify the checksum and test the package in game with a teammate before publishing manually.

| Location | Responsibility |
| --- | --- |
| `src/Plugin.cs`, `src/Session.cs` | BepInEx entry point, lifecycle and player tracking |
| `src/Models/`, `src/Vrm/` | Local catalog, ID policy, preferences, VRM parsing and validation |
| `src/Rendering/` | Unity resources, skinning, retargeting and original character visibility |
| `src/Networking/` | Steam lobby data and player-slot matching |
| `src/UI/` | Wardrobe and camera controls in all nine game languages |
| `tests/` | Standalone .NET tests including two simulated clients and a synthetic GLB |

## License

[AGPL-3.0-only](LICENSE). The mod repository contains no game binaries, BepInEx distribution or third-party avatars. Models remain subject to their own terms.
