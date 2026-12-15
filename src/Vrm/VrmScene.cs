// SPDX-License-Identifier: AGPL-3.0-only
using System.Numerics;
using System.Text.Json;
using ShiftAtMidnight.VRMAvatarMod.Models;

namespace ShiftAtMidnight.VRMAvatarMod.Vrm;

internal sealed partial class VrmReader
{
    private static readonly Dictionary<string, BoneSlot> Slots = new(StringComparer.Ordinal)
    {
        ["hips"] = BoneSlot.Hips, ["spine"] = BoneSlot.Spine, ["chest"] = BoneSlot.Chest,
        ["upperChest"] = BoneSlot.UpperChest, ["neck"] = BoneSlot.Neck, ["head"] = BoneSlot.Head,
        ["leftShoulder"] = BoneSlot.LeftShoulder, ["rightShoulder"] = BoneSlot.RightShoulder,
        ["leftUpperArm"] = BoneSlot.LeftArm, ["rightUpperArm"] = BoneSlot.RightArm,
        ["leftLowerArm"] = BoneSlot.LeftForeArm, ["rightLowerArm"] = BoneSlot.RightForeArm,
        ["leftHand"] = BoneSlot.LeftHand, ["rightHand"] = BoneSlot.RightHand,
        ["leftThumbMetacarpal"] = BoneSlot.LeftHandThumb1,
        ["leftThumbProximal"] = BoneSlot.LeftHandThumb2,
        ["leftThumbDistal"] = BoneSlot.LeftHandThumb3,
        ["leftIndexProximal"] = BoneSlot.LeftHandIndex1,
        ["leftIndexIntermediate"] = BoneSlot.LeftHandIndex2,
        ["leftIndexDistal"] = BoneSlot.LeftHandIndex3,
        ["leftMiddleProximal"] = BoneSlot.LeftHandMiddle1,
        ["leftMiddleIntermediate"] = BoneSlot.LeftHandMiddle2,
        ["leftMiddleDistal"] = BoneSlot.LeftHandMiddle3,
        ["leftRingProximal"] = BoneSlot.LeftHandRing1,
        ["leftRingIntermediate"] = BoneSlot.LeftHandRing2,
        ["leftRingDistal"] = BoneSlot.LeftHandRing3,
        ["leftLittleProximal"] = BoneSlot.LeftHandPinky1,
        ["leftLittleIntermediate"] = BoneSlot.LeftHandPinky2,
        ["leftLittleDistal"] = BoneSlot.LeftHandPinky3,
        ["rightThumbMetacarpal"] = BoneSlot.RightHandThumb1,
        ["rightThumbProximal"] = BoneSlot.RightHandThumb2,
        ["rightThumbDistal"] = BoneSlot.RightHandThumb3,
        ["rightIndexProximal"] = BoneSlot.RightHandIndex1,
        ["rightIndexIntermediate"] = BoneSlot.RightHandIndex2,
        ["rightIndexDistal"] = BoneSlot.RightHandIndex3,
        ["rightMiddleProximal"] = BoneSlot.RightHandMiddle1,
        ["rightMiddleIntermediate"] = BoneSlot.RightHandMiddle2,
        ["rightMiddleDistal"] = BoneSlot.RightHandMiddle3,
        ["rightRingProximal"] = BoneSlot.RightHandRing1,
        ["rightRingIntermediate"] = BoneSlot.RightHandRing2,
        ["rightRingDistal"] = BoneSlot.RightHandRing3,
        ["rightLittleProximal"] = BoneSlot.RightHandPinky1,
        ["rightLittleIntermediate"] = BoneSlot.RightHandPinky2,
        ["rightLittleDistal"] = BoneSlot.RightHandPinky3,
        ["leftUpperLeg"] = BoneSlot.LeftUpLeg, ["rightUpperLeg"] = BoneSlot.RightUpLeg,
        ["leftLowerLeg"] = BoneSlot.LeftLeg, ["rightLowerLeg"] = BoneSlot.RightLeg,
        ["leftFoot"] = BoneSlot.LeftFoot, ["rightFoot"] = BoneSlot.RightFoot,
        ["leftToes"] = BoneSlot.LeftToes, ["rightToes"] = BoneSlot.RightToes
    };

    private static float[] Pose(JsonElement node)
    {
        float[] t, r, s;
        if (node.TryGetProperty("matrix", out _))
        {
            Require(!node.TryGetProperty("translation", out _) && !node.TryGetProperty("scale", out _) &&
                !node.TryGetProperty("rotation", out _), "Node has both matrix and TRS");
            var m = Values(node, "matrix", new float[16]);
            // glTF uses column vectors, System.Numerics uses row vectors.
            var matrix = new Matrix4x4(m[0],m[1],m[2],m[3], m[4],m[5],m[6],m[7],
                m[8],m[9],m[10],m[11], m[12],m[13],m[14],m[15]);
            Require(Matrix4x4.Decompose(matrix, out var size, out var q, out var position), "Invalid node matrix");
            t = new[] { position.X, position.Y, position.Z };
            r = new[] { q.X, q.Y, q.Z, q.W };
            s = new[] { size.X, size.Y, size.Z };
        }
        else
        {
            t = Values(node, "translation", 0, 0, 0);
            r = Values(node, "rotation", 0, 0, 0, 1);
            s = Values(node, "scale", 1, 1, 1);
        }
        // Mirror X consistently for transforms, vertex data, winding and bind poses.
        return new[] { -t[0], t[1], t[2], r[0], -r[1], -r[2], r[3], s[0], s[1], s[2] };
    }

    private int PartIndex(int node) => sceneIndex.TryGetValue(node, out var mapped)
        ? mapped : throw new InvalidDataException("Referenced bone is outside the active scene");

    private void ReadScene()
    {
        var parts = new List<Part> { new() { Parent = -1, Pose = new float[] { 0,0,0, 0,0,0,1, 1,1,1 } } };
        var scene = At(root.GetProperty("scenes"), Int(root, "scene"));
        foreach (var n in scene.GetProperty("nodes").EnumerateArray()) Visit(n.GetInt32(), 0, 1);

        var occupied = new HashSet<int>();
        foreach (var bone in vrm.GetProperty("humanoid").GetProperty("humanBones").EnumerateObject())
        {
            int index = PartIndex(bone.Value.GetProperty("node").GetInt32());
            Require(occupied.Add(index), "Duplicate humanoid bone node");
            var pose = parts[index].Pose;
            Require(pose[7] > 0 && pose[8] > 0 && pose[9] > 0, "Invalid humanoid bone scale");
            if (Slots.TryGetValue(bone.Name, out var slot)) parts[index].BoneSlot = slot;
        }
        result.Nodes = parts.ToArray();
        ModelChecks.ValidateRig(result.Nodes);

        void Visit(int id, int parent, int depth)
        {
            Require(depth <= 256 && sceneIndex.TryAdd(id, parts.Count), "Cyclic, repeated or excessively deep node");
            var node = At(nodes, id);
            int current = parts.Count;
            parts.Add(new Part { Parent = parent, Pose = Pose(node) });
            if (node.TryGetProperty("mesh", out var reference))
            {
                int mesh = reference.GetInt32();
                int skin = Int(node, "skin", -1);
                Require(!node.TryGetProperty("skin", out _) || skin >= 0, "Invalid skin index");
                instances.Add((current, mesh, skin));
                var primitives = At(root.GetProperty("meshes"), mesh).GetProperty("primitives");
                foreach (var primitive in primitives.EnumerateArray())
                {
                    Require(Int(primitive, "mode", 4) == 4, "Only triangle lists are supported");
                    int position = primitive.GetProperty("attributes").GetProperty("POSITION").GetInt32();
                    int count = At(accessors, Int(primitive, "indices", position)).GetProperty("count").GetInt32();
                    Require(count > 0 && count % 3 == 0, "Invalid triangle list");
                    result.Info.Triangles = checked(result.Info.Triangles + count / 3);
                    result.Info.Draws++;
                    Require(result.Info.Draws <= 16384 && result.Info.Triangles <= 8000000, "Geometry exceeds the reader budget");
                }
            }
            if (node.TryGetProperty("children", out var children))
                foreach (var child in children.EnumerateArray()) Visit(child.GetInt32(), current, depth + 1);
        }
    }
}
