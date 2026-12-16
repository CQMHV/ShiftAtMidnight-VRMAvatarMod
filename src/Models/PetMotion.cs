// SPDX-License-Identifier: AGPL-3.0-only
namespace ShiftAtMidnight.VRMAvatarMod.Models;

// World distance drives the stride even when network updates are uneven.
internal sealed class PetMotion
{
    private float phase, time, walk;
    public float Eat { get; private set; }
    public float Swing => MathF.Sin(phase) * walk;
    public float Bob => .006f * MathF.Sin(time * 3) + .024f * MathF.Abs(Swing);
    public float Nod => 2 * MathF.Sin(time * 2) + Eat * (25 + 7 * MathF.Sin(time * 8));

    public void Step(float distance, float height, float seconds, bool eating)
    {
        float dt = Math.Clamp(seconds, 0, .1f);
        if (dt == 0) return;
        time = (time + dt) % (2 * MathF.PI);
        float stride = distance / height;
        if (stride > 1)
        {
            walk = phase = 0;
            stride = 0;
        }
        float mix = 1 - MathF.Exp(-12 * dt);
        Eat += ((eating ? 1 : 0) - Eat) * mix;
        float speed = eating ? 0 : Math.Clamp(stride / dt, 0, 3);
        walk += (Math.Min(speed, 1) - walk) * mix;
        phase = (phase + speed * dt * 6) % (2 * MathF.PI);
    }
}
