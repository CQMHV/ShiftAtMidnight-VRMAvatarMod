// SPDX-License-Identifier: AGPL-3.0-only
using System.Numerics;

namespace ShiftAtMidnight.VRMAvatarMod.Models;

// Map a multi-joint animal limb onto two rigid human segments. The original
// paw gives the goal and the intermediate joint determines the bending plane.
internal static class CreaturePose
{
    // The held prefab has its own scale. Match hip-to-shoulder spans, excluding
    // the tail and accessories. Segment lengths do not change with camera yaw.
    public static float HeldScale(float rear, float middle, float front, float torso)
    {
        float span = rear + middle + front;
        if (!(rear > 0 && middle > 0 && front > 0 && torso > 1e-6f) || !float.IsFinite(span + torso))
            throw new InvalidDataException("Invalid first-person torso dimensions");
        return span / torso;
    }

    public static (Vector3 Joint, Vector3 End) Solve(Vector3 goal, Vector3 bend, Vector3 hint,
        float upper, float lower)
    {
        float distance = goal.Length();
        if (!(upper > 1e-6f && lower > 1e-6f) ||
            !float.IsFinite(distance + upper + lower + bend.LengthSquared() + hint.LengthSquared()))
            throw new InvalidDataException("Invalid creature limb");
        var axis = distance > 1e-6f ? goal / distance : -Vector3.UnitY;
        var pole = bend - axis * Vector3.Dot(bend, axis);
        if (pole.LengthSquared() < 1e-8f)
            pole = hint - axis * Vector3.Dot(hint, axis);
        if (pole.LengthSquared() < 1e-8f)
            pole = Vector3.Cross(axis, Math.Abs(axis.X) < .9f ? Vector3.UnitX : Vector3.UnitY);
        float reach = Math.Clamp(distance, Math.Max(Math.Abs(upper - lower), 1e-6f), upper + lower);
        float along = (upper * upper - lower * lower + reach * reach) / (2 * reach);
        float across = MathF.Sqrt(Math.Max(0, upper * upper - along * along));
        return (axis * along + Vector3.Normalize(pole) * across, axis * reach);
    }
}
