// SPDX-License-Identifier: AGPL-3.0-only
using System.Text;
using System.Text.Json;

// A synthetic in-memory GLB for the reader tests. No game or third-party avatar assets.
internal static class VrmFixture
{
    public static byte[] Create()
    {
        using var binary = new MemoryStream();
        using var data = new BinaryWriter(binary);
        // Interleave each position, normal, UV, joint indices and normalized weights.
        foreach (var (x, y) in new[] { (0f, 0f), (1f, 0f), (0f, 1f) })
        {
            foreach (float value in new[] { x, y, 0, 0, 0, 1, x, y }) data.Write(value);
            data.Write(new byte[] { 0, 1, 0, 0, 51, 204, 0, 0 });
        }
        int indices = (int)binary.Position;
        data.Write(new byte[] { 0, 1, 2, 0 });
        int bind = (int)binary.Position;
        foreach (float x in new[] { 0f, -.25f })
            foreach (float v in new float[] { 1,0,0,0, 0,1,0,0, 0,0,1,0, x,-1,0,1 }) data.Write(v);

        // A one-pixel PNG shared by the material and thumbnail.
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
        int image = (int)binary.Position;
        data.Write(png);
        string[] names = [
            "hips", "spine", "head",
            "leftUpperArm", "leftLowerArm", "leftHand", "rightUpperArm", "rightLowerArm", "rightHand",
            "leftUpperLeg", "leftLowerLeg", "leftFoot", "rightUpperLeg", "rightLowerLeg", "rightFoot"
        ];
        var bones = names.Select((key, i) => (key, i)).ToDictionary(p => p.key, p => new { node = p.i });
        bones.Add("rightThumbMetacarpal", new { node = 16 });
        bones.Add("rightThumbProximal", new { node = 17 });
        bones.Add("rightThumbDistal", new { node = 18 });
        bones.Add("leftLittleProximal", new { node = 19 });
        var nodes = new object[]
        {
            new { translation = new[] { 0, 1, 0 }, children = new[] { 1, 9, 12 } },
            new { translation = new[] { .25f, 0, 0 }, children = new[] { 2, 3, 6 } }, new { },
            new { children = new[] { 4 } }, new { children = new[] { 5 } }, new { children = new[] { 19 } },
            new { children = new[] { 7 } }, new { children = new[] { 8 } }, new { children = new[] { 16 } },
            new { children = new[] { 10 } }, new { children = new[] { 11 } }, new { },
            new { children = new[] { 13 } }, new { children = new[] { 14 } }, new { },
            new { mesh = 0, skin = 0 },
            new { children = new[] { 17 } }, new { children = new[] { 18 } }, new { }, new { }
        };
        object Attribute(int byteOffset, string type, int componentType = 5126, bool normalized = false) =>
            new { bufferView = 0, byteOffset, type, componentType, count = 3, normalized };
        var attributes = new { POSITION = 0, NORMAL = 1, TEXCOORD_0 = 2, JOINTS_0 = 3, WEIGHTS_0 = 4 };
        var json = JsonSerializer.SerializeToUtf8Bytes(new
        {
            asset = new { version = "2.0" },
            extensionsUsed = new[] { "VRMC_vrm" },
            extensions = new { VRMC_vrm = new
            {
                specVersion = "1.0",
                humanoid = new { humanBones = bones },
                meta = new { name = "Triangle", authors = new[] { "Tests" }, thumbnailImage = 0,
                    licenseUrl = "https://vrm.dev/licenses/1.0/" }
            } },
            scene = 0, scenes = new[] { new { nodes = new[] { 0, 15 } } }, nodes,
            meshes = new[] { new { primitives = new[] { new { attributes, indices = 5, material = 0 } } } },
            skins = new[] { new { joints = new[] { 0, 1 }, inverseBindMatrices = 6 } },
            buffers = new[] { new { byteLength = binary.Length } },
            bufferViews = new object[]
            {
                new { buffer = 0, byteLength = indices, byteStride = 40 },
                new { buffer = 0, byteOffset = indices, byteLength = 3 },
                new { buffer = 0, byteOffset = bind, byteLength = 128 },
                new { buffer = 0, byteOffset = image, byteLength = png.Length }
            },
            accessors = new object[]
            {
                Attribute(0, "VEC3"), Attribute(12, "VEC3"), Attribute(24, "VEC2"),
                Attribute(32, "VEC4", 5121), Attribute(36, "VEC4", 5121, true),
                new { bufferView = 1, componentType = 5121, type = "SCALAR", count = 3 },
                new { bufferView = 2, componentType = 5126, type = "MAT4", count = 2 }
            },
            images = new[] { new { bufferView = 3, mimeType = "image/png" } },
            textures = new[] { new { source = 0 } },
            materials = new[] { new { alphaMode = "MASK", doubleSided = true,
                pbrMetallicRoughness = new { baseColorTexture = new { index = 0 } } } }
        });
        using var glb = new MemoryStream();
        using var writer = new BinaryWriter(glb);
        writer.Write("glTF"u8);
        writer.Write(2);
        writer.Write(0);
        void Chunk(byte[] bytes, string type, byte padding)
        {
            writer.Write((bytes.Length + 3) & ~3);
            writer.Write(Encoding.ASCII.GetBytes(type));
            writer.Write(bytes);
            while (glb.Position % 4 != 0) writer.Write(padding);
        }
        Chunk(json, "JSON", 32);
        Chunk(binary.ToArray(), "BIN\0", 0);
        glb.Position = 8;
        writer.Write((int)glb.Length);
        return glb.ToArray();
    }
}
