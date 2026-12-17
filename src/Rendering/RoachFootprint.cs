// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

internal static class RoachFootprint
{
    // Project the posed vertices onto the ground in the animal's own heading.
    // A world-axis bounding box would grow as the animal turns.
    public static Vector2 Measure(Transform root)
    {
        float left = float.PositiveInfinity, right = float.NegativeInfinity;
        float back = float.PositiveInfinity, front = float.NegativeInfinity;
        var frame = Matrix4x4.Rotate(Quaternion.Inverse(root.rotation));
        void Include(Mesh mesh, Transform part)
        {
            var m = frame * part.localToWorldMatrix;
            var vertices = mesh.vertices;
            foreach (var v in vertices.AsSpan())
            {
                float x = m.m00 * v.x + m.m01 * v.y + m.m02 * v.z + m.m03;
                float z = m.m20 * v.x + m.m21 * v.y + m.m22 * v.z + m.m23;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                back = Math.Min(back, z);
                front = Math.Max(front, z);
            }
        }
        var baked = new Mesh();
        try
        {
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin.enabled || !skin.sharedMesh) continue;
                // Include applies localToWorldMatrix. Compensate the transform scale
                // during baking so the miniature rig's scale is applied only once.
                skin.BakeMesh(baked, true);
                Include(baked, skin.transform);
            }
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh) Include(filter.sharedMesh, filter.transform);
        }
        finally { Object.Destroy(baked); }
        var size = new Vector2(right - left, front - back);
        if (!float.IsFinite(size.x + size.y) || size.x <= 0 || size.y <= 0)
            throw new InvalidDataException("Invalid live cockroach footprint");
        return size;
    }

    // A late joiner may have only a spill, or use an original insect with a custom print.
    public static Vector2 FromPrefab(ModelAssets living)
    {
        var events = EventManager.Instance;
        if (!events || !events.roach) return default;
        var root = events.roach.transform;
        var node = root.Find("GFXHolder/giant_cockroach");
        if (!node) return default;
        if (living == null) return Measure(node);
        var skin = node.GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (!skin) return default;
        var size = skin.bounds.size;
        float height = Creature.Height(CreatureForm.Cockroach, size.x, size.y, size.z);
        if (height <= 0) return default;
        using var rig = new SmallRig(living, skin.gameObject.layer, height, node.GetComponent<Animator>(), CreatureForm.Cockroach);
        rig.Place(root.position, root.rotation);
        return rig.MeasureRoach();
    }
}
