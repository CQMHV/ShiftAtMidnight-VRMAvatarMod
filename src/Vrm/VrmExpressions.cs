// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.Json;
using ShiftAtMidnight.VRMAvatarMod.Models;

namespace ShiftAtMidnight.VRMAvatarMod.Vrm;

internal sealed partial class VrmReader
{
    private readonly record struct Bind(Preset Preset, int Index, float Weight, bool Binary);
    private readonly Dictionary<int, List<Bind>> expressions = new();
    private int morphVertices;

    private void ReadExpressions()
    {
        if (vrm.TryGetProperty("expressions", out var all) && all.TryGetProperty("preset", out var presets))
            ReadPresets(presets);
        BindMissingExpressions();
    }

    private void ReadPresets(JsonElement presets)
    {
        int total = 0;
        bool combined = false;
        foreach (var (key, preset) in new[] {
            ("blink", Preset.Blink), ("blinkLeft", Preset.Left), ("blinkRight", Preset.Right),
            ("aa", Preset.Aa), ("ih", Preset.Ih), ("ou", Preset.Ou), ("ee", Preset.Ee), ("oh", Preset.Oh) })
        {
            if (combined && preset is Preset.Left or Preset.Right) continue;
            if (!presets.TryGetProperty(key, out var entry) || !entry.TryGetProperty("morphTargetBinds", out var binds)) continue;
            bool binary = entry.TryGetProperty("isBinary", out var flag) && flag.GetBoolean();
            foreach (var bind in binds.EnumerateArray())
            {
                int node = PartIndex(bind.GetProperty("node").GetInt32());
                int index = bind.GetProperty("index").GetInt32();
                float weight = bind.GetProperty("weight").GetSingle();
                Require(++total <= 1024 && index >= 0 && weight is >= 0 and <= 1, "Invalid expression binding");
                if (weight == 0) continue;
                if (preset == Preset.Blink) combined = true;
                if (!expressions.TryGetValue(node, out var list)) expressions[node] = list = new();
                list.Add(new Bind(preset, index, weight, binary));
            }
        }
    }

    private void BindMissingExpressions()
    {
        var assigned = new HashSet<Preset>();
        foreach (var list in expressions.Values)
            foreach (var bind in list) assigned.Add(bind.Preset);
        if (assigned.Contains(Preset.Left) || assigned.Contains(Preset.Right)) assigned.Add(Preset.Blink);
        var missing = new Dictionary<string, Preset>(StringComparer.OrdinalIgnoreCase)
        {
            ["vrc.blink"] = Preset.Blink, ["まばたき"] = Preset.Blink,
            ["vrc.v_aa"] = Preset.Aa, ["vrc.v_ih"] = Preset.Ih, ["vrc.v_ou"] = Preset.Ou,
            ["vrc.v_e"] = Preset.Ee, ["vrc.v_oh"] = Preset.Oh
        };
        foreach (var (name, key) in missing.ToArray())
            if (assigned.Contains(key)) missing.Remove(name);
        if (missing.Count == 0) return;

        // Pick the blink convention across the entire avatar before binding any mesh.
        var candidates = new List<(int Node, Bind Bind, bool Mmd)>();
        bool vrcBlink = false;
        foreach (var instance in instances)
        {
            var mesh = At(root.GetProperty("meshes"), instance.Mesh);
            if (!mesh.TryGetProperty("extras", out var extras) || extras.ValueKind != JsonValueKind.Object ||
                !extras.TryGetProperty("targetNames", out var names) || names.ValueKind != JsonValueKind.Array) continue;
            int limit = names.GetArrayLength();
            foreach (var primitive in mesh.GetProperty("primitives").EnumerateArray())
                limit = primitive.TryGetProperty("targets", out var targets) && targets.ValueKind == JsonValueKind.Array
                    ? Math.Min(limit, targets.GetArrayLength()) : 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int index = -1;
            foreach (var item in names.EnumerateArray())
            {
                if (++index >= limit) break;
                if (item.ValueKind != JsonValueKind.String) continue;
                string name = item.GetString();
                if (!missing.TryGetValue(name, out var key) || !seen.Add(name)) continue;
                bool mmd = name == "まばたき";
                if (key == Preset.Blink && !mmd) vrcBlink = true;
                candidates.Add((instance.Node, new Bind(key, index, 1, false), mmd));
            }
        }
        int total = expressions.Values.Sum(list => list.Count);
        foreach (var (node, bind, mmd) in candidates)
        {
            if (mmd && vrcBlink) continue;
            Require(++total <= 1024, "Too many expression bindings");
            if (!expressions.TryGetValue(node, out var list)) expressions[node] = list = new();
            list.Add(bind);
        }
    }

    private FaceShape[] ReadShapes(List<Bind> binds, JsonElement primitives,
        Dictionary<Channels, (int Start, int Count)> sources, int count)
    {
        var shapes = new List<FaceShape>();
        foreach (var bind in binds)
        {
            // Count both position and optional normal arrays before allocating.
            Require(count <= 4000000 - morphVertices, "Expression vertex budget exceeded");
            morphVertices += count;
            var delta = new float[count * 3];
            float[] normals = null;
            foreach (var (channels, source) in sources)
            {
                var targets = primitives[channels.MorphPart].GetProperty("targets");
                var target = At(targets, bind.Index);
                if (target.TryGetProperty("POSITION", out var position))
                    ReadDelta(position.GetInt32(), source.Start, source.Count, delta);
                if (target.TryGetProperty("NORMAL", out var normal))
                    ReadDelta(normal.GetInt32(), source.Start, source.Count, normals ??= new float[count * 3]);
            }
            shapes.Add(new FaceShape(bind.Preset, bind.Weight, bind.Binary, delta, normals));
        }
        return shapes.ToArray();
    }

    private void ReadDelta(int id, int start, int count, float[] values)
    {
        var channel = ReadChannel(id, "VEC3", count, morph: true);
        for (int i = 0; i < count; i++)
        for (int axis = 0; axis < 3; axis++)
        {
            float v = channel.Value(i, axis);
            Require(float.IsFinite(v), "Non-finite expression delta");
            values[(start + i) * 3 + axis] = axis == 0 ? -v : v;
        }
    }

    private void ApplySparse(Channel channel, JsonElement sparse)
    {
        int count = sparse.GetProperty("count").GetInt32();
        Require(count > 0 && count <= channel.Count, "Invalid sparse count");
        byte[] Packed(JsonElement part, int step, int alignment)
        {
            var view = View(part.GetProperty("bufferView").GetInt32());
            int start = Int(part, "byteOffset"), size = checked(count * step);
            Require(view.Stride == 0 && start >= 0 && (long)start + size <= view.Length &&
                (view.Start + start) % alignment == 0, "Invalid sparse view");
            return Bytes(view.Start + start, size);
        }
        var indices = sparse.GetProperty("indices");
        int type = indices.GetProperty("componentType").GetInt32();
        int width = type switch { 5121 => 1, 5123 => 2, 5125 => 4, _ => throw new InvalidDataException("Invalid sparse index type") };
        var ids = new Channel { Type = type, Stride = width, Step = width, Data = Packed(indices, width, width) };
        const int vec3 = 3 * sizeof(float);
        var data = Packed(sparse.GetProperty("values"), vec3, sizeof(float));
        int last = -1;
        for (int i = 0; i < count; i++)
        {
            int index = ids.Index(i);
            Require(index > last && index < channel.Count, "Invalid sparse vertex index");
            Buffer.BlockCopy(data, i * vec3, channel.Data, index * channel.Stride, vec3);
            last = index;
        }
    }
}
