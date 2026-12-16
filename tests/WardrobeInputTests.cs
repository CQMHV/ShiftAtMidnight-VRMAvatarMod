// SPDX-License-Identifier: AGPL-3.0-only
namespace ShiftAtMidnight.VRMAvatarMod.UI;

// Only the standalone test assembly sees these substitutes for Unity objects.
internal class SceneObject
{
    public bool Destroyed { get; set; }
    public static implicit operator bool(SceneObject value) => value is { Destroyed: false };
}

internal sealed class PlayerManager : SceneObject
{
    public bool paused, canPause;
    public FPSController fpsScript = new();
    public InteractManager interactMan = new();
}

internal sealed class FPSController : SceneObject
{
    public bool lockMove, lockCam;
}

internal sealed class InteractManager : SceneObject
{
    public bool checkForInteractables;
}

internal static class WardrobeInputTests
{
    public static void Run(Action<bool, string> require)
    {
        for (int mask = 0; mask < 32; mask++)
        {
            var player = new PlayerManager { paused = (mask & 1) != 0, canPause = (mask & 2) != 0 };
            var fps = player.fpsScript;
            var interaction = player.interactMan;
            fps.lockMove = (mask & 4) != 0;
            fps.lockCam = (mask & 8) != 0;
            interaction.checkForInteractables = (mask & 16) != 0;
            var input = new WardrobeInput(player);
            input.Block();
            input.Block();
            require(player.paused && !player.canPause && fps.lockMove && fps.lockCam &&
                !interaction.checkForInteractables, "wardrobe blocks gameplay");
            require(input.OwnsCameraLocks == ((mask & 9) == 0), "respect native camera locks");
            input.Dispose();
            require(player.paused == ((mask & 1) != 0) && player.canPause == ((mask & 2) != 0) &&
                fps.lockMove == ((mask & 4) != 0) && fps.lockCam == ((mask & 8) != 0) &&
                interaction.checkForInteractables == ((mask & 16) != 0), "restore original controls");
            player.paused = true;
            input.Dispose();
            require(player.paused, "repeated cleanup leaves later menu untouched");
        }
        var old = new PlayerManager();
        var guard = new WardrobeInput(old);
        guard.Block();
        old.fpsScript.Destroyed = true;
        old.fpsScript = new FPSController { lockCam = true };
        guard.Dispose();
        require(old.fpsScript.lockCam && !old.fpsScript.lockMove, "do not unlock a replacement camera");
    }
}
