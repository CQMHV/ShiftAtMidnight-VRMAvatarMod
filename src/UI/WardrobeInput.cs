// SPDX-License-Identifier: AGPL-3.0-only
namespace ShiftAtMidnight.VRMAvatarMod.UI;

// The wardrobe polls the physical devices directly. Block the local gameplay
// consumers, leaving the input devices, network runner and game clock alone.
internal sealed class WardrobeInput(PlayerManager player) : IDisposable
{
    private readonly FPSController fps = player.fpsScript;
    private readonly InteractManager interaction = player.interactMan;
    private readonly bool paused = player.paused;
    private readonly bool canPause = player.canPause;
    private readonly bool moveLocked = player.fpsScript && player.fpsScript.lockMove;
    private readonly bool cameraLocked = player.fpsScript && player.fpsScript.lockCam;
    private readonly bool checking = player.interactMan && player.interactMan.checkForInteractables;
    private bool disposed;

    public bool OwnsCameraLocks => !paused && !cameraLocked;

    public void Block()
    {
        if (disposed || !player) return;
        // Inventory reads legacy wheel and number keys before checking item
        // control. Its native paused gate covers both those and action bindings.
        player.canPause = false;
        player.paused = true;
        if (fps)
        {
            fps.lockMove = true;
            fps.lockCam = true;
        }
        if (interaction) interaction.checkForInteractables = false;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (player)
        {
            if (!paused) player.paused = false;
            if (canPause) player.canPause = true;
        }
        if (fps)
        {
            if (!moveLocked) fps.lockMove = false;
            if (!cameraLocked) fps.lockCam = false;
        }
        if (checking && interaction) interaction.checkForInteractables = true;
    }
}
