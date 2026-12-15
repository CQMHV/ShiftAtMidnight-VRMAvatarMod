// SPDX-License-Identifier: AGPL-3.0-only
using System.Numerics;

namespace ShiftAtMidnight.VRMAvatarMod.Models;

// Coordinates are measured in avatar space before animation and include rig scale.
internal sealed class HandPose
{
    internal readonly record struct Bend(BoneSlot Slot, Vector3 Axis, float Relaxed, float Closed);
    public readonly List<Bend> Fingers = new(15);
    public readonly Vector3 Forward, Palm;

    public static float Blend(float current, bool holding, float dt) =>
        current + ((holding ? 1f : 0f) - current) * (1f - MathF.Exp(-18f * MathF.Max(0, dt)));

    public static (bool Left, bool Right) Held(bool single, bool dual) => (dual, single || dual);

    private static Vector3 Unit(Vector3 v) =>
        v.LengthSquared() > 1e-12f && float.IsFinite(v.LengthSquared()) ? Vector3.Normalize(v) : Vector3.Zero;

    public HandPose(IReadOnlyDictionary<BoneSlot, Vector3> points, bool left)
    {
        var wrist = points[left ? BoneSlot.LeftHand : BoneSlot.RightHand];
        var first = left ? BoneSlot.LeftHandThumb1 : BoneSlot.RightHandThumb1;
        BoneSlot Slot(int digit, int joint) => (BoneSlot)((int)first + 3 * digit + joint);

        // Use the line across the knuckles even when some optional fingers are absent.
        var center = Vector3.Zero;
        var indexSide = Vector3.Zero;
        var littleSide = Vector3.Zero;
        int count = 0;
        for (int digit = 1; digit <= 4; digit++)
        {
            if (!points.TryGetValue(Slot(digit, 0), out var basePoint)) continue;
            if (count++ == 0) indexSide = basePoint;
            littleSide = basePoint;
            center += basePoint - wrist;
        }
        Forward = Unit(center);
        if (Forward == Vector3.Zero) return;
        var across = Unit(littleSide - indexSide);
        var normal = Unit(Vector3.Cross(Forward, across));
        // VRM T-pose palms face down. Orient the two mirrored hands consistently.
        if (normal.Y > 0) normal = -normal;
        if (normal == Vector3.Zero)
            normal = Unit(Vector3.Cross(Vector3.Cross(Forward, Vector3.UnitY), Forward)) * -1;
        Palm = normal;
        if (Palm == Vector3.Zero) return;

        for (int digit = 0; digit < 5; digit++)
        {
            var direction = Forward;
            for (int joint = 0; joint < 3; joint++)
            {
                var slot = Slot(digit, joint);
                if (!points.TryGetValue(slot, out var here)) continue;
                if (joint < 2 && points.TryGetValue(Slot(digit, joint + 1), out var next))
                    direction = Unit(next - here);
                // Oppose the thumb across the palm instead of curling it like a fifth finger.
                var toward = digit == 0 ? (joint == 0 ? Palm + .5f * across : across + .25f * Palm) : Palm;
                var axis = Unit(Vector3.Cross(direction, toward));
                if (axis == Vector3.Zero) continue;
                float relaxed = digit == 0 ? 6f : (joint == 1 ? 15f : 8f) + 2f * (digit - 1);
                float closed = digit == 0 ? (joint == 0 ? 32f : 24f)
                    : (joint == 0 ? 54f : joint == 1 ? 76f : 42f) + 2f * (digit - 1);
                Fingers.Add(new Bend(slot, axis, relaxed, closed));
            }
        }
    }
}
