# Shift At Midnight Avatar Mod

[简体中文](README.zh-CN.md) · [Model format](docs/Models.md) · [Player guide](docs/Play.txt)

A client-side avatar mod for **Shift At Midnight** on Windows x64. Choose a local VRM 1.0 model with **F8**. Teammates with the mod see their local copy of the same model ID. Each player controls their own fallback choices.

**Preview status.** The loader has rendered a skinned VRM in the game’s main menu. Selection, character binding and fallback behavior have been tested in an offline IL2CPP fixture. A live multiplayer test is still pending. The renderer uses URP/Lit. It does not reproduce full MToon lighting, dynamic expressions, gaze, constraints or spring bone motion.

## Play

1. Start with a working BepInEx 6 IL2CPP installation. Close the game and move any previous avatar test plug-in outside `BepInEx/plugins`.
2. Extract the `win-x64.zip` package into the directory containing `ShiftAtMidnight.exe`. Merge the BepInEx folders. The DLL belongs in `BepInEx/plugins/ShiftAtMidnight-AvatarMod/`.
3. Put a trusted, self-contained `.vrm` file in the adjacent `Models/` directory. No avatar is included.
4. Open **F8 → My model**, choose a model and click **Wear this model**. Select **Refresh** after changing files.

The default ID is derived from the file contents. For a custom ID, put one model and an [optional avatar.json](docs/Models.md) in a dedicated subdirectory. Neither Unity nor an authoring SDK is required to play.

### Multiplayer and privacy

ID sharing is on by default. The mod writes the match slot and model ID or a clear marker to Steam lobby member data. It never uploads model files. Turn off **Share ID** to stop advertising your selection. A client that cannot match a slot may still display its own default fallback.

- A matching local model takes priority. An explicit original character choice displays the game character.
- When the announced ID is missing, select a teammate to override the global fallback. Select the default option to inherit it again.
- An unmatched player uses the global fallback, then the game character. Unavailable explicit personal choices display the game character.

Preferences, including per-player choices keyed by Steam ID, are local to `BepInEx/config/shiftatmidnight.avatarmod.json`. Back up the Models directory before removing the plug-in folder.

## Develop

Use PowerShell 7 and the .NET 9 SDK with .NET 6 targeting packs. The game build references your BepInEx `core` and generated `interop` assemblies locally. The tested target is Unity 6000.0.69f1 with BepInEx 6.0.0-be.788. Game updates may change the required bindings.

```powershell
# Standalone tests with a generated fixture. No game or avatar required.
dotnet run --project tests/CoreTests.csproj -c Release

# Build one plug-in DLL and run the tests.
./build.ps1 -BepInEx 'D:\Games\ShiftAtMidnight\BepInEx'

# Optionally exercise a private local model and generate both ZIPs.
./build.ps1 -BepInEx 'D:\Games\ShiftAtMidnight\BepInEx' -TestVrm 'D:\Models\Avatar.vrm' -Package
```

The DLL is under `artifacts/bin/ShiftAtMidnight.AvatarMod/release/`. The player and source ZIPs are under `artifacts/packages/`. The script does not install, publish or include the private model. The plug-in and package version come from `Directory.Build.props`.

| Location | Responsibility |
| --- | --- |
| `src/Plugin.cs`, `src/Session.cs` | BepInEx entry point, lifecycle and player tracking |
| `src/Models/`, `src/Vrm/` | Local catalog, ID policy, preferences, VRM parsing and validation |
| `src/Rendering/` | Unity resources, skinning, retargeting and original character visibility |
| `src/Networking/` | Steam lobby data and player-slot matching |
| `src/UI/` | English and Simplified Chinese wardrobe |
| `tests/` | Standalone .NET tests including two simulated clients and a synthetic GLB |

## License

[AGPL-3.0-only](LICENSE). The mod repository contains no game binaries, BepInEx distribution or third-party avatars. Models remain subject to their own terms.
