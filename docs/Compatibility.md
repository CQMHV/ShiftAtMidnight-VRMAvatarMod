# Game compatibility

Use the same Windows x64 ZIP for all game versions. The mod does not block unfamiliar version numbers. A game update can still change the APIs, skeleton or lobby behavior it relies on. Each result applies only to the build and features listed.

[Report a result](https://github.com/CQMHV/ShiftAtMidnight-VRMAvatarMod/issues/new?template=compatibility.yml) · [Installation](../README.md#play)

## Evidence

| Game | VRMAvatarMod | Result | Scope |
| --- | --- | --- | --- |
| 1.0.3 | 1.2.0 | Preview playtested | Rat and cockroach models, held rat sizing, third-person visibility and scene transitions. Host selection and guest overrides tested offline. |
| 1.0.3 | 1.1.0 | Multiplayer pet sync tested in preview | Host and guest confirmed distinct pet appearances in the pre-release build. Use distinct pet names when the game does not assign ownership. |
| 1.0.3 and 1.1.0 | 1.0.0 and 1.0.1 | Build verified | Compiled against each game's BepInEx 6.0.0-be.788 references. Preview builds received in-game testing. Live multiplayer on the release builds remains unverified. |
| Unconfirmed builds | 0.2.0 | Untested in game | Compiled against two sets of BepInEx 6.0.0-be.788 references. Their game versions could not be confirmed. |
| 1.0.3 | 0.1.0 | Untested in game | Compiled against local BepInEx 6.0.0-be.788 references. Compilation alone does not confirm gameplay. |
| 1.1.0 | 0.1.0 | Untested | No in-game report for this combination. |
| 1.1.4 | 0.1.0 | Untested | No in-game report for this combination. |

Unlisted combinations are **Untested**. Earlier prototype tests and simulated clients do not establish compatibility for a release. Support for multiple game versions does not imply that different game versions can join one another.

## How to check

1. Start the game with BepInEx 6 IL2CPP. Check `BepInEx/LogOutput.log` for the mod loading and open **F8**.
2. Select a trusted VRM 1.0 model. Ask a teammate to check third-person movement and switching back to the original. A thumbnail alone does not verify rendering.
3. With sharing enabled, check both host and guest using the same model ID. Then test an ID missing on one machine and verify global and individual fallback choices.
4. Record the game version shown in the menu, platform, mod version and which steps you tested. Include the `[Compatibility]` startup line when available. Unity's reported game version can differ from the menu version. Redact identifying details before posting.

## Interpreting failures

| Symptom | Check |
| --- | --- |
| No startup line | Older releases lack the diagnostic line. Check BepInEx and IL2CPP interop generation first. |
| F8 unavailable | Check the first wardrobe or input exception. |
| Lobby sync disabled | Inspect Steam and Fusion bindings. Local rendering can still work. |
| Player binding disabled | Inspect player discovery and third-person references. Model selection alone cannot fix a missing game API. |
| One avatar fails | Compare another known working model and check VRM, mesh and skeleton errors. |

Missing managed bindings in lobby polling or player discovery disable the affected operation until restart. Other lobby and discovery errors are retried. Failures before the plugin loads and native crashes cannot be isolated this way.

## Maintaining this table

Record the exact game and mod versions, platform, tested scenarios and a link to the public report or test record. Keep evidence for earlier builds when a new one ships. Use **Verified** for maintainer gameplay tests, **Community verified** for player-confirmed scenarios, **Untested** for insufficient evidence, **Partially supported** for known feature failures and **Incompatible** for a confirmed blocking failure. Check installation and model-specific problems before classifying a build.
