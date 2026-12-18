// SPDX-License-Identifier: AGPL-3.0-only
namespace ShiftAtMidnight.VRMAvatarMod.Models;

internal static class PetGround
{
    // Approximate the distance from each joint to the surface of its body part.
    public static float Support(BoneSlot bone, float y, float height) => y - height * (bone switch
    {
        BoneSlot.Head => .105f,
        BoneSlot.Hips or BoneSlot.Spine or BoneSlot.Chest or BoneSlot.UpperChest => .08f,
        BoneSlot.LeftToes or BoneSlot.RightToes => .015f,
        _ => .035f
    });

    public static float Offset(float floor, float lowest, float blend) =>
        (floor - lowest) * Math.Clamp(blend, 0, 1);
}

internal readonly record struct PetAction(float Strike, float Turn, bool Down, float Shrink)
{
    public static PetAction Read(int instance)
    {
        if (AppDomain.CurrentDomain.GetData("CQMHV.ShiftAtMidnight.PetMotion")
            is not Func<int, (float, float, bool, float)> read) return default;
        var (strike, turn, down, shrink) = read(instance);
        return new(strike, turn, down, shrink);
    }

    public float Size => Math.Clamp(1 - Shrink, .001f, 1);
}

// CombatMod's signed attack curve rises from -.45 to 1 at impact,
// then falls back to zero. Keep the landing distinct from takeoff.
internal readonly record struct Pounce(float Crouch, float Reach, float Lift, float Forward)
{
    public float Weight => Math.Min(1, Crouch + Reach);
}

internal sealed class PetPounce
{
    private float previous;
    private bool returning;

    public Pounce Step(PetAction action)
    {
        float strike = action.Down || action.Shrink > 0 ? 0 : Math.Clamp(action.Strike, -.45f, 1);
        if (strike <= 0) returning = false;
        else if (strike < previous) returning = true;
        previous = strike;
        if (strike <= 0)
        {
            float crouch = -strike / .45f;
            return new(crouch, 0, -.085f * crouch, -.065f * crouch);
        }

        // The feet touch down partway through recovery. Bend both knees
        // to absorb the landing before returning to the walking cycle.
        float air = returning ? Math.Clamp((strike - .6f) / .4f, 0, 1) : strike;
        float land = returning ? Math.Min(air == 0 ? strike / .6f : 1 - air, 1) : 0;
        float lift = .14f * air * (2 - air) - .055f * land;
        return new(.65f * land, strike, lift, .32f * strike);
    }
}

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
