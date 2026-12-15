// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Runtime.InteropServices;

namespace ShiftAtMidnight.AvatarMod.Models
{
    // Only the game adapter needs these slots. Other VRM nodes remain in the hierarchy.
    public enum BoneSlot : byte
    {
        None, Hips, Spine, Chest, Neck, Head,
        LeftShoulder, LeftArm, LeftForeArm, LeftHand,
        RightShoulder, RightArm, RightForeArm, RightHand,
        LeftUpLeg, LeftLeg, LeftFoot, LeftToes,
        RightUpLeg, RightLeg, RightFoot, RightToes, UpperChest
    }

    public enum SurfaceMode : byte { Opaque, Cutout, Transparent }

    public sealed class Details
    {
        public string Id = "", Name = "", Author = "", Version = "", Description = "";
        public int Triangles, Draws;
        public Map Portrait;
    }

    public sealed class Part
    {
        public int Parent;
        public BoneSlot BoneSlot;
        // local position, quaternion (xyzw), signed scale
        public float[] Pose;
    }

    public sealed class Map
    {
        public int Width, Height;
        public byte[] Encoded;
    }

    public sealed class Finish
    {
        public int Texture;
        public SurfaceMode Mode;
        public bool DoubleSided;
        public float Cutoff;
        public float[] Color, TilingOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Influence
    {
        // Unity BoneWeight1 memory order.
        public float Weight;
        public int Index;
    }

    public sealed class Section
    {
        public int Material;
        public int[] Triangles;
    }

    public sealed class Group
    {
        public int Node;
        public int[] Bones;
        public float[] InverseBind;
        public float[] Vertices, Normals, UV;
        public byte[] Counts;
        public Influence[] Weights;
        public Section[] Sections;
    }

    public sealed class Model
    {
        public Details Info = new Details();
        public Part[] Nodes;
        public Map[] Maps;
        public Finish[] Materials;
        public Group[] Groups;
    }
}
