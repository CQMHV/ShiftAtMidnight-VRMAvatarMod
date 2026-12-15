// SPDX-License-Identifier: AGPL-3.0-only
namespace ShiftAtMidnight.VRMAvatarMod.Models;

internal readonly record struct Locomotion(bool Walking, bool Running, bool Crouching, bool MidAir)
{
    // Ground movement is sampled over multiple frames. Takeoff and landing are immediate.
    public Locomotion ForFrame(bool grounded) => grounded ? this : new(false, false, false, true);

    // The body controller requires Walking and Running to be mutually exclusive.
    public static Locomotion FromMovement(float speed, float walkSpeed, float runSpeed, bool crouched)
    {
        bool moving = speed > .1f;
        bool running = moving && !crouched && runSpeed > walkSpeed && speed > (walkSpeed + runSpeed) * .5f;
        return new(moving && !running, running, crouched, false);
    }
}
