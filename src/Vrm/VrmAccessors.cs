// SPDX-License-Identifier: AGPL-3.0-only
using System.Buffers.Binary;
using System.Text.Json;
using ShiftAtMidnight.VRMAvatarMod.Models;

namespace ShiftAtMidnight.VRMAvatarMod.Vrm;

internal sealed partial class VrmReader
{
    private sealed class Channel
    {
        public int Count, Type, Step, Stride;
        public bool Normalized;
        public byte[] Data;

        public int Index(int item, int component = 0)
        {
            int offset = item * Stride + component * Step;
            return Type switch
            {
                5121 => Data[offset],
                5123 => BinaryPrimitives.ReadUInt16LittleEndian(Data.AsSpan(offset)),
                5125 => checked((int)BinaryPrimitives.ReadUInt32LittleEndian(Data.AsSpan(offset))),
                _ => throw new InvalidDataException("Integer channel expected")
            };
        }

        public float Value(int item, int component)
        {
            if (Type == 5126)
                return BinaryPrimitives.ReadSingleLittleEndian(Data.AsSpan(item * Stride + component * Step));
            if (!Normalized) throw new InvalidDataException("Normalized channel expected");
            return Index(item, component) / (Type == 5121 ? 255f : 65535f);
        }
    }

    private Channel ReadChannel(int id, string shape, int expectedCount = -1, bool integer = false, bool normalized = false,
        bool morph = false)
    {
        var a = At(accessors, id);
        Require(a.GetProperty("type").GetString() == shape, "Expected " + shape);
        bool sparse = a.TryGetProperty("sparse", out var patch);
        Require(!sparse || morph, "Sparse base geometry is not supported");
        int components = shape switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT4" => 16, _ => 0 };
        var c = new Channel
        {
            Count = a.GetProperty("count").GetInt32(),
            Type = a.GetProperty("componentType").GetInt32(),
            Normalized = a.TryGetProperty("normalized", out var norm) && norm.GetBoolean()
        };
        Require(c.Count > 0 && (expectedCount == -1 || c.Count == expectedCount), "Invalid accessor count");
        Require(integer
            ? !c.Normalized && (c.Type is 5121 or 5123 || c.Type == 5125 && shape == "SCALAR")
            : c.Type == 5126 && !c.Normalized || normalized && c.Normalized && c.Type is 5121 or 5123,
            "Invalid accessor component type or normalization");
        c.Step = c.Type switch { 5121 => 1, 5123 => 2, _ => 4 };
        int offset = Int(a, "byteOffset");
        int elementSize = components * c.Step;
        if (morph && !a.TryGetProperty("bufferView", out _))
        {
            Require(offset == 0, "Invalid morph offset");
            c.Stride = elementSize;
            c.Data = new byte[checked(c.Count * elementSize)];
            if (sparse) ApplySparse(c, patch);
            return c;
        }
        var view = View(a.GetProperty("bufferView").GetInt32());
        c.Stride = view.Stride == 0 ? elementSize : view.Stride;
        long span = ((long)c.Count - 1) * c.Stride + elementSize;
        Require(offset >= 0 && c.Stride >= elementSize && (view.Start + (long)offset) % c.Step == 0 &&
            span + offset <= view.Length && span <= 256 * 1024 * 1024, "Accessor outside its buffer view");
        c.Data = Bytes(view.Start + offset, (int)span);
        if (sparse) ApplySparse(c, patch);
        return c;
    }

    private void ReadSkin(Group group, int skin)
    {
        if (skin < 0)
        {
            group.Bones = Array.Empty<int>();
            group.InverseBind = Array.Empty<float>();
            return;
        }
        var sk = At(root.GetProperty("skins"), skin);
        var joints = sk.GetProperty("joints");
        Require(joints.GetArrayLength() is > 0 and <= 65535, "Invalid number of joints");
        group.Bones = joints.EnumerateArray().Select(j => PartIndex(j.GetInt32())).ToArray();
        var matrices = sk.TryGetProperty("inverseBindMatrices", out var m)
            ? ReadChannel(m.GetInt32(), "MAT4", group.Bones.Length) : null;
        // glTF MAT4 and Unity's native Matrix4x4 layout are both column-major.
        group.InverseBind = new float[group.Bones.Length * 16];
        for (int i = 0; i < group.Bones.Length; i++)
        for (int j = 0; j < 16; j++)
        {
            float v = matrices != null ? matrices.Value(i, j) : (j % 5 == 0 ? 1 : 0);
            group.InverseBind[i * 16 + j] = (j % 4 == 0) != (j / 4 == 0) ? -v : v;
        }
    }
}
