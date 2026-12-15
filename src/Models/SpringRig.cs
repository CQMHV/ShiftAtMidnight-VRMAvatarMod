// SPDX-License-Identifier: AGPL-3.0-only
using System.Numerics;

namespace ShiftAtMidnight.VRMAvatarMod.Models;

internal sealed class SpringRig(SpringCollider[] colliders, SpringSegment[] segments, int chains)
{
    public readonly SpringCollider[] Colliders = colliders;
    public readonly SpringSegment[] Segments = segments;
    public readonly int Chains = chains;
}

internal readonly record struct SpringCollider(int Node, Vector3 Offset, Vector3 Tail, float Radius);
internal readonly record struct SpringSegment(int Head, int Tail, int Center, float Radius,
    float Stiffness, float Drag, Vector3 Gravity, int[] Colliders);

// World-space capsule. A sphere has coincident endpoints.
internal readonly record struct SpringObstacle(Vector3 A, Vector3 B, float Radius)
{
    public Vector3 Push(Vector3 point, float jointRadius, Vector3 normal)
    {
        var axis = B - A;
        float lengthSq = axis.LengthSquared();
        var closest = lengthSq < 1e-12f ? A :
            A + axis * Math.Clamp(Vector3.Dot(point - A, axis) / lengthSq, 0f, 1f);
        var delta = point - closest;
        float distanceSq = delta.LengthSquared();
        float limit = Radius + jointRadius;
        if (distanceSq >= limit * limit) return point;
        return closest + limit * (distanceSq < 1e-12f ? normal : delta / MathF.Sqrt(distanceSq));
    }
}

internal static class SpringSolver
{
    private static Vector3 Direction(Vector3 delta, Vector3 rest)
    {
        float squared = delta.LengthSquared();
        return squared > 1e-12f && float.IsFinite(squared) ? delta / MathF.Sqrt(squared) : rest;
    }

    // VRMC_springBone 1.0: inertia, restoring force and gravity, followed by
    // projection onto the bone length after each collision.
    public static Vector3 Step(in SpringSegment segment, Vector3 head, Vector3 rest, float length,
        Vector3 previous, Vector3 current, float seconds, float lastSeconds, float scale,
        SpringObstacle[] obstacles)
    {
        float inertia = (1f - segment.Drag) * seconds / lastSeconds;
        var next = current + (current - previous) * inertia +
            (rest * segment.Stiffness + segment.Gravity) * (seconds * scale);
        next = head + Direction(next - head, rest) * length;
        foreach (int index in segment.Colliders)
        {
            var resolved = obstacles[index].Push(next, segment.Radius * scale, rest);
            if (resolved != next) next = head + Direction(resolved - head, rest) * length;
        }
        return next;
    }
}
