// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.Json;
using ShiftAtMidnight.VRMAvatarMod.Models;

namespace ShiftAtMidnight.VRMAvatarMod.Vrm;

internal sealed partial class VrmReader
{
    private int vertexCount;
    private readonly record struct Channels(int Position, int Normal, int UV, int Joints, int Weights, int MorphPart);

    private Group ReadGroup(int node, JsonElement mesh, int skin)
    {
        var group = new Group { Node = node };
        ReadSkin(group, skin);
        var sections = new List<Section>();
        var sources = new Dictionary<Channels, (int Start, int Count)>();
        expressions.TryGetValue(node, out var binds);
        var primitives = mesh.GetProperty("primitives");
        int count = 0;
        foreach (var p in primitives.EnumerateArray())
        {
            var a = p.GetProperty("attributes");
            Require(!a.TryGetProperty("WEIGHTS_1", out _) && !a.TryGetProperty("JOINTS_1", out _),
                "More than four skin influences per vertex");
            var channels = new Channels(a.GetProperty("POSITION").GetInt32(), Int(a, "NORMAL", -1),
                Int(a, "TEXCOORD_0", -1), Int(a, "JOINTS_0", -1), Int(a, "WEIGHTS_0", -1),
                binds == null ? -1 : sections.Count);
            Require((skin >= 0 && channels.Joints >= 0 && channels.Weights >= 0) ||
                (skin < 0 && channels.Joints == -1 && channels.Weights == -1), "Missing or unexpected skin attributes");
            if (!sources.TryGetValue(channels, out var source))
            {
                int n = At(accessors, channels.Position).GetProperty("count").GetInt32();
                Require(n > 0 && n <= 4000000 - vertexCount, "Geometry exceeds the vertex budget");
                vertexCount += n;
                source = (count, n);
                sources.Add(channels, source);
                count += n;
            }
            int material = defaultMaterial;
            if (p.TryGetProperty("material", out var index))
            {
                material = index.GetInt32();
                Require(material >= 0 && material < defaultMaterial, "Invalid material index");
            }
            Require(channels.UV >= 0 || result.Materials[material].Texture < 0, "Missing texture coordinate");
            var indices = p.TryGetProperty("indices", out var attr)
                ? ReadChannel(attr.GetInt32(), "SCALAR", integer: true) : null;
            int[] triangles = new int[indices?.Count ?? source.Count];
            int Vertex(int i)
            {
                int local = indices?.Index(i) ?? i;
                Require((uint)local < (uint)source.Count, "Vertex index outside primitive");
                return source.Start + local;
            }
            for (int i = 0; i < triangles.Length; i += 3)
            {
                triangles[i] = Vertex(i);
                triangles[i + 1] = Vertex(i + 2);
                triangles[i + 2] = Vertex(i + 1);
            }
            sections.Add(new Section { Triangles = triangles, Material = material });
        }

        group.Sections = sections.ToArray();
        group.Vertices = new float[count * 3];
        group.Normals = new float[count * 3];
        group.UV = new float[count * 2];
        group.Counts = skin >= 0 ? new byte[count] : Array.Empty<byte>();
        var weights = new List<Influence>(skin >= 0 ? count * 2 : 0);
        foreach (var (channels, source) in sources.OrderBy(pair => pair.Value.Start))
        {
            var pos = ReadChannel(channels.Position, "VEC3", source.Count);
            var norm = ReadChannel(channels.Normal, "VEC3", source.Count);
            var uv = channels.UV < 0 ? null : ReadChannel(channels.UV, "VEC2", source.Count, normalized: true);
            for (int n = 0; n < source.Count; n++)
            {
                int v = source.Start + n;
                group.Vertices[v * 3] = -pos.Value(n, 0);
                group.Vertices[v * 3 + 1] = pos.Value(n, 1);
                group.Vertices[v * 3 + 2] = pos.Value(n, 2);
                group.Normals[v * 3] = -norm.Value(n, 0);
                group.Normals[v * 3 + 1] = norm.Value(n, 1);
                group.Normals[v * 3 + 2] = norm.Value(n, 2);
                if (uv == null) continue;
                group.UV[v * 2] = uv.Value(n, 0);
                group.UV[v * 2 + 1] = 1f - uv.Value(n, 1);
            }
            if (skin >= 0)
                ReadWeights(group, weights, channels, source.Start, source.Count);
        }
        group.Weights = weights.ToArray();
        if (binds != null)
            group.Shapes = ReadShapes(binds, primitives, sources, count);
        return group;
    }

    private void ReadWeights(Group g, List<Influence> output, Channels channels, int start, int count)
    {
        var joints = ReadChannel(channels.Joints, "VEC4", count, integer: true);
        var weights = ReadChannel(channels.Weights, "VEC4", count, normalized: true);
        Span<Influence> influences = stackalloc Influence[4];
        for (int i = 0; i < count; i++)
        {
            byte used = 0;
            float sum = 0;
            for (int k = 0; k < 4; k++)
            {
                float value = weights.Value(i, k);
                if (value == 0) continue;
                int index = joints.Index(i, k);
                Require(index < g.Bones.Length && value > 0 && value <= 1, "Invalid skin weight or joint");
                int slot = used++;
                while (slot > 0 && influences[slot - 1].Weight < value)
                {
                    influences[slot] = influences[slot - 1];
                    slot--;
                }
                influences[slot] = new Influence { Index = index, Weight = value };
                sum += value;
            }
            Require(Math.Abs(sum - 1) < .02f, "Unnormalized vertex weights");
            g.Counts[start + i] = used;
            for (int k = 0; k < used; k++)
            {
                influences[k].Weight /= sum;
                output.Add(influences[k]);
            }
        }
    }
}
