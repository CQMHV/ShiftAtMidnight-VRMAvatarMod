// SPDX-License-Identifier: AGPL-3.0-only
using System.Numerics;
using System.Text.Json;
using ShiftAtMidnight.VRMAvatarMod.Models;

namespace ShiftAtMidnight.VRMAvatarMod.Vrm;

internal sealed partial class VrmReader
{
    private SpringRig ReadSprings()
    {
        if (!root.GetProperty("extensions").TryGetProperty("VRMC_springBone", out var ext)) return null;
        Require(ext.GetProperty("specVersion").GetString() == "1.0", "Expected VRMC_springBone 1.0");

        static JsonElement[] Items(JsonElement obj, string key, bool required = false)
        {
            if (!required && !obj.TryGetProperty(key, out _)) return Array.Empty<JsonElement>();
            var list = obj.GetProperty(key);
            Require(list.GetArrayLength() is > 0 and <= 4096, "Invalid spring array: " + key);
            return list.EnumerateArray().ToArray();
        }

        static float Scalar(JsonElement obj, string key, float initial = 0)
        {
            float value = obj.TryGetProperty(key, out var property) ? property.GetSingle() : initial;
            Require(float.IsFinite(value) && value >= 0, "Invalid spring " + key);
            return value;
        }

        static Vector3 Vector(JsonElement obj, string key, float y = 0)
        {
            var p = Values(obj, key, 0, y, 0);
            var v = new Vector3(-p[0], p[1], p[2]);
            Require(float.IsFinite(v.LengthSquared()), "Invalid spring " + key);
            return v;
        }

        int Node(JsonElement item) => PartIndex(item.GetProperty("node").GetInt32());
        var colliders = Items(ext, "colliders").Select(item =>
        {
            var shape = item.GetProperty("shape");
            bool capsule = shape.TryGetProperty("capsule", out var data);
            Require(capsule != shape.TryGetProperty("sphere", out var sphere), "Invalid spring collider shape");
            if (!capsule) data = sphere;
            var offset = Vector(data, "offset");
            return new SpringCollider(Node(item), offset, capsule ? Vector(data, "tail") : offset, Scalar(data, "radius"));
        }).ToArray();
        var groups = Items(ext, "colliderGroups").Select(group =>
            Items(group, "colliders", true).Select(value =>
            {
                int index = value.GetInt32();
                Require((uint)index < colliders.Length, "Invalid spring collider index");
                return index;
            }).ToArray()).ToArray();

        var chains = Items(ext, "springs");
        var used = new HashSet<int>();
        var segments = new List<SpringSegment>();
        int budget = 131072;
        foreach (var chain in chains)
        {
            int center = chain.TryGetProperty("center", out var space) ? PartIndex(space.GetInt32()) : -1;
            var indices = new HashSet<int>();
            foreach (var reference in Items(chain, "colliderGroups"))
            {
                int group = reference.GetInt32();
                Require((uint)group < groups.Length, "Invalid spring collider group");
                budget -= groups[group].Length;
                Require(budget >= 0, "Spring collider budget exceeded");
                indices.UnionWith(groups[group]);
            }
            var hits = indices.ToArray();
            var joints = Items(chain, "joints", true);
            budget -= (joints.Length - 1) * hits.Length;
            Require(budget >= 0 && used.Count + joints.Length <= 4096, "Spring simulation budget exceeded");
            for (int i = 0; i < joints.Length; i++)
            {
                var joint = joints[i];
                int head = Node(joint);
                Require(used.Add(head), "Repeated spring joint");
                float drag = Scalar(joint, "dragForce", .5f);
                Require(drag <= 1, "Invalid spring drag");
                float radius = Scalar(joint, "hitRadius");
                float stiffness = Scalar(joint, "stiffness", 1);
                var gravity = Vector(joint, "gravityDir", -1) * Scalar(joint, "gravityPower");
                Require(float.IsFinite(gravity.LengthSquared()), "Invalid spring gravity");
                if (i + 1 == joints.Length) break;
                int tail = Node(joints[i + 1]);
                int ancestor = result.Nodes[tail].Parent;
                while (ancestor >= 0 && ancestor != head) ancestor = result.Nodes[ancestor].Parent;
                Require(ancestor == head, "Spring joints must follow the node hierarchy");
                segments.Add(new SpringSegment(head, tail, center, radius, stiffness, drag, gravity, hits));
            }
        }
        // Scene indices are in parent-first order, including across separate chains.
        return new SpringRig(colliders, segments.OrderBy(s => s.Head).ToArray(), chains.Length);
    }
}
