// SPDX-License-Identifier: AGPL-3.0-only
using System.Buffers.Binary;
using System.Text.Json;
using ShiftAtMidnight.VRMAvatarMod.Models;

namespace ShiftAtMidnight.VRMAvatarMod.Vrm;

internal sealed partial class VrmReader
{
    private long imagePixels;
    private int defaultMaterial = -1;

    private Map Image(int index, bool portrait)
    {
        var image = At(root.GetProperty("images"), index);
        var (offset, size, stride) = View(image.GetProperty("bufferView").GetInt32());
        Require(stride == 0 && size <= (portrait ? 16 : 128) * 1024 * 1024, "Invalid embedded image size");
        var bytes = Bytes(offset, size);
        var (width, height) = Dimensions(bytes, image.GetProperty("mimeType").GetString());
        int max = portrait ? 4096 : 16384;
        Require(width > 0 && width <= max && height > 0 && height <= max &&
            (imagePixels += (long)width * height) <= 134217728, "Invalid or excessive image dimensions");
        return new Map { Width = width, Height = height, Encoded = bytes };
    }

    private static (int Width, int Height) Dimensions(ReadOnlySpan<byte> image, string type)
    {
        if (type == "image/png" && image.Length >= 33 &&
            image.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82 }))
            return (BinaryPrimitives.ReadInt32BigEndian(image.Slice(16)), BinaryPrimitives.ReadInt32BigEndian(image.Slice(20)));
        if (type == "image/jpeg" && image.Length >= 4 && image[0] == 255 && image[1] == 216)
        {
            int pos = 2;
            while (pos + 4 <= image.Length && image[pos++] == 255)
            {
                while (pos < image.Length && image[pos] == 255) pos++;
                if (pos + 3 > image.Length) break;
                byte marker = image[pos++];
                if (marker == 218 || marker == 217) break;
                int length = BinaryPrimitives.ReadUInt16BigEndian(image.Slice(pos));
                if (length < 2 || length > image.Length - pos) break;
                if (marker is 192 or 193 or 194 && length >= 8)
                    return (BinaryPrimitives.ReadUInt16BigEndian(image.Slice(pos + 5)),
                        BinaryPrimitives.ReadUInt16BigEndian(image.Slice(pos + 3)));
                pos += length;
            }
        }
        throw new InvalidDataException("Expected an embedded PNG or JPEG");
    }

    private int Texture(int index)
    {
        var texture = At(root.GetProperty("textures"), index);
        int source = texture.GetProperty("source").GetInt32();
        if (mapIndex.TryGetValue(source, out var existing)) return existing;
        int id = maps.Count;
        maps.Add(Image(source, false));
        mapIndex.Add(source, id);
        return id;
    }

    private static Finish Plain() => new()
    {
        Color = new float[] { 1, 1, 1, 1 }, TilingOffset = new float[] { 1, 1, 0, 0 },
        Texture = -1, Cutoff = .5f
    };

    private void ReadMaterials()
    {
        var finishes = new List<Finish>();
        if (root.TryGetProperty("materials", out var materials))
        {
            Require(materials.GetArrayLength() <= 16384, "Too many materials");
            foreach (var m in materials.EnumerateArray())
            {
                var f = Plain();
                finishes.Add(f);
                f.DoubleSided = m.TryGetProperty("doubleSided", out var ds) && ds.GetBoolean();
                if (m.TryGetProperty("alphaCutoff", out var cutoff)) f.Cutoff = cutoff.GetSingle();
                if (m.TryGetProperty("alphaMode", out var mode))
                    f.Mode = mode.GetString() switch
                    {
                        "OPAQUE" => SurfaceMode.Opaque,
                        "MASK" => SurfaceMode.Cutout,
                        "BLEND" => SurfaceMode.Transparent,
                        _ => throw new InvalidDataException("Invalid alphaMode")
                    };
                if (f.Mode == SurfaceMode.Transparent &&
                    m.TryGetProperty("extensions", out var materialExtensions) &&
                    materialExtensions.TryGetProperty("VRMC_materials_mtoon", out var toon))
                {
                    f.TransparentWithZWrite = toon.TryGetProperty("transparentWithZWrite", out var write) && write.GetBoolean();
                    int offset = Int(toon, "renderQueueOffsetNumber");
                    f.RenderQueueOffset = f.TransparentWithZWrite ? Math.Clamp(offset, 0, 9) : Math.Clamp(offset, -9, 0);
                }
                // MToon 1.0 also stores its base color and alpha in the glTF material.
                if (!m.TryGetProperty("pbrMetallicRoughness", out var pbr)) continue;
                f.Color = Values(pbr, "baseColorFactor", 1, 1, 1, 1);
                if (!pbr.TryGetProperty("baseColorTexture", out var tex)) continue;
                f.Texture = Texture(tex.GetProperty("index").GetInt32());
                int uv = Int(tex, "texCoord");
                if (tex.TryGetProperty("extensions", out var extensions) &&
                    extensions.TryGetProperty("KHR_texture_transform", out var tr))
                {
                    uv = Int(tr, "texCoord", uv);
                    Require(!tr.TryGetProperty("rotation", out var turn) || turn.GetSingle() == 0, "Rotated texture transform");
                    var scale = Values(tr, "scale", 1, 1);
                    var offset = Values(tr, "offset", 0, 0);
                    f.TilingOffset = new[] { scale[0], scale[1], offset[0], 1 - offset[1] - scale[1] };
                }
                Require(uv == 0, "Only TEXCOORD_0 is supported");
            }
        }
        defaultMaterial = finishes.Count;
        if (instances.Any(i => At(root.GetProperty("meshes"), i.Mesh).GetProperty("primitives")
            .EnumerateArray().Any(p => !p.TryGetProperty("material", out _))))
            finishes.Add(Plain());
        result.Materials = finishes.ToArray();
        result.Maps = maps.ToArray();
    }
}
