// SPDX-License-Identifier: AGPL-3.0-only
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using ShiftAtMidnight.VRMAvatarMod.Models;

namespace ShiftAtMidnight.VRMAvatarMod.Vrm;

// The file reader is managed-only. Unity resources are created later on the main thread.
public static class VrmFile
{
    public static Details ReadDetails(Stream input, string packageId = null) => Parse(input, packageId, false).Info;
    public static Model Read(Stream input, string packageId = null) => Parse(input, packageId, true);

    private static Model Parse(Stream input, string packageId, bool geometry)
    {
        try
        {
            using var r = new VrmReader(input);
            return r.Build(packageId, geometry);
        }
        catch (Exception e) when (e is JsonException or FormatException or OverflowException
            or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException or EndOfStreamException)
        {
            throw new InvalidDataException("Malformed VRM 1.0: " + e.Message, e);
        }
    }
}

internal sealed partial class VrmReader : IDisposable
{
    private readonly Stream stream;
    private readonly JsonDocument document;
    private readonly JsonElement root, vrm, nodes, accessors, views;
    private readonly int binStart, binSize;
    private readonly Model result = new();
    private readonly Dictionary<int, int> sceneIndex = new();
    private readonly List<(int Node, int Mesh, int Skin)> instances = new();
    private readonly Dictionary<int, int> mapIndex = new();
    private readonly List<Map> maps = new();

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    private static JsonElement At(JsonElement list, int index)
    {
        Require(list.ValueKind == JsonValueKind.Array && (uint)index < (uint)list.GetArrayLength(), "Invalid glTF array reference");
        return list[index];
    }

    private static int Int(JsonElement o, string field, int defaultValue = 0) =>
        o.TryGetProperty(field, out var x) ? x.GetInt32() : defaultValue;

    private static float[] Values(JsonElement obj, string name, params float[] values)
    {
        if (!obj.TryGetProperty(name, out var array)) return values;
        Require(array.GetArrayLength() == values.Length, "Invalid " + name);
        for (int i = 0; i < values.Length; i++) values[i] = array[i].GetSingle();
        return values;
    }

    private byte[] Bytes(int offset, int length)
    {
        Require(offset >= 0 && length >= 0 && (long)offset + length <= stream.Length, "Truncated GLB");
        var data = new byte[length];
        stream.Position = offset;
        for (int pos = 0; pos < length;)
        {
            int count = stream.Read(data, pos, length - pos);
            if (count == 0) throw new EndOfStreamException();
            pos += count;
        }
        return data;
    }

    internal VrmReader(Stream s)
    {
        stream = s;
        Require(s.CanRead && s.CanSeek && s.Length is >= 32 and <= int.MaxValue, "Invalid GLB size");
        var header = Bytes(0, 20);
        int Word(int start) => BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(start, 4));
        Require(Word(0) == 0x46546C67 && Word(4) == 2 && Word(8) == s.Length && Word(16) == 0x4E4F534A,
            "Expected a binary glTF 2.0 file");
        int jsonSize = Word(12);
        Require(jsonSize is > 0 and <= 32 * 1024 * 1024 && jsonSize % 4 == 0, "Invalid GLB JSON size");
        header = Bytes(20 + jsonSize, 8);
        int chunkSize = Word(0);
        binStart = 28 + jsonSize;
        Require(Word(4) == 0x004E4942 && chunkSize > 0 && chunkSize % 4 == 0 &&
            (long)binStart + chunkSize == s.Length, "Expected one embedded GLB BIN chunk");

        document = JsonDocument.Parse(Bytes(20, jsonSize));
        try
        {
            root = document.RootElement;
            Require(root.GetProperty("asset").GetProperty("version").GetString() == "2.0"
                && root.TryGetProperty("extensions", out var ext) && ext.TryGetProperty("VRMC_vrm", out _),
                "A VRM 1.0 model is required");
            vrm = root.GetProperty("extensions").GetProperty("VRMC_vrm");
            Require(vrm.GetProperty("specVersion").GetString() == "1.0", "Expected VRMC_vrm 1.0");
            if (root.TryGetProperty("extensionsRequired", out var required))
                foreach (var extension in required.EnumerateArray())
                    Require(extension.GetString() is "VRMC_vrm" or "VRMC_springBone" or "KHR_texture_transform" or "KHR_materials_unlit",
                        "Unsupported required extension: " + extension.GetString());
            var buffers = root.GetProperty("buffers");
            Require(buffers.GetArrayLength() == 1 && !buffers[0].TryGetProperty("uri", out _), "External buffers are not accepted");
            binSize = buffers[0].GetProperty("byteLength").GetInt32();
            Require(binSize > 0 && binSize <= chunkSize && chunkSize - binSize < 4, "Invalid buffer size");
            if (root.TryGetProperty("images", out var images))
                foreach (var image in images.EnumerateArray())
                    Require(!image.TryGetProperty("uri", out _), "External images are not accepted");
            nodes = root.GetProperty("nodes");
            views = root.GetProperty("bufferViews");
            accessors = root.GetProperty("accessors");
            Require(nodes.GetArrayLength() is > 0 and <= 65535, "Invalid node count");
        }
        catch { document.Dispose(); throw; }
    }

    public void Dispose() => document.Dispose();

    private (int Start, int Length, int Stride) View(int index)
    {
        var v = At(views, index);
        int offset = Int(v, "byteOffset"), size = v.GetProperty("byteLength").GetInt32();
        int stride = Int(v, "byteStride");
        Require(v.GetProperty("buffer").GetInt32() == 0 && offset >= 0 && size > 0 &&
            (long)offset + size <= binSize && (stride == 0 || stride is >= 4 and <= 252 && stride % 4 == 0),
            "Buffer view outside BIN chunk or invalid stride");
        return (binStart + offset, size, stride);
    }

    internal Model Build(string id, bool geometry)
    {
        if (id == null)
        {
            stream.Position = 0;
            using var sha = SHA256.Create();
            id = "vrm." + Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
        }
        var meta = vrm.GetProperty("meta");
        var info = result.Info;
        info.Id = id;
        info.Name = meta.GetProperty("name").GetString()?.Trim();
        info.Version = meta.TryGetProperty("version", out var version) ? version.GetString() ?? "" : "";
        info.Author = string.Join(", ", meta.GetProperty("authors").EnumerateArray().Select(a => a.GetString()));
        Require(!string.IsNullOrWhiteSpace(info.Author), "Missing VRM author");
        info.Description = "VRM 1.0";
        if (meta.TryGetProperty("thumbnailImage", out var thumb))
            info.Portrait = Image(thumb.GetInt32(), true);
        ReadScene();
        result.Springs = ReadSprings();
        ModelChecks.ValidateDetails(info);
        if (!geometry) return result;

        ReadMaterials();
        ReadExpressions();
        result.Groups = instances.Select(i => ReadGroup(i.Node, At(root.GetProperty("meshes"), i.Mesh), i.Skin)).ToArray();
        ModelChecks.Validate(result);
        return result;
    }
}
