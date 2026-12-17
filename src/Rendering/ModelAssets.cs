// SPDX-License-Identifier: AGPL-3.0-only
using System.Runtime.InteropServices;
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Bindings;
using Object = UnityEngine.Object;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

// Created and disposed on the Unity thread. One copy of each asset per active model ID.
internal sealed class ModelAssets : IDisposable
{
    private readonly List<Object> owned = new();
    private readonly List<(int Node, int[] Bones, Mesh Mesh, Material[] Materials, FaceBinding[] Face)> groups = new();
    public readonly Part[] Parts;
    public readonly SpringRig Springs;
    private readonly Dictionary<PrintSide, (Material Material, Vector2 Coverage)> prints = new();
    public Vector2 LiveFootprint { get; set; }

    public (Material Material, Vector2 Coverage) RoachMaterial(Material original, PrintSide side)
    {
        if (prints.TryGetValue(side, out var cached)) return cached;
        prints[side] = default;
        var texture = Own(RoachCapture.Capture(this, side, out var coverage));
        var material = Own(new Material(original));
        material.SetTexture("Base_Map", texture);
        prints[side] = (material, coverage);
        Plugin.Logger.LogInfo($"Created VRM cockroach decal: {side}");
        return prints[side];
    }

    public ModelAssets(Model data)
    {
        Parts = data.Nodes;
        Springs = data.Springs;
        try
        {
            var textures = data.Maps.Select(map => Own(MakeTexture(map))).ToArray();
            var materials = data.Materials.Select(m => MakeMaterial(m, textures)).ToArray();
            foreach (var group in data.Groups)
            {
                var mesh = MakeMesh(group);
                groups.Add((group.Node, group.Bones, mesh,
                    group.Sections.Select(section => materials[section.Material]).ToArray(), AddShapes(mesh, group)));
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private T Own<T>(T resource) where T : Object
    {
        owned.Add(resource);
        // Unity cannot trace this managed cache while no scene renderer references the asset.
        // The last user releases it explicitly in Dispose.
        resource.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        return resource;
    }

    public bool IsUsable
    {
        get
        {
            if (groups.Count == 0 || owned.Count == 0) return false;
            foreach (var asset in owned)
                if (!asset) return false;
            foreach (var group in groups)
                if (group.Mesh.vertexCount == 0 || group.Mesh.subMeshCount != group.Materials.Length ||
                    group.Mesh.blendShapeCount < group.Face.Length) return false;
            return true;
        }
    }

    public static unsafe Texture2D MakeTexture(Map map)
    {
        if (map.Width > SystemInfo.maxTextureSize || map.Height > SystemInfo.maxTextureSize)
            throw new InvalidDataException("Texture exceeds this GPU's maximum size");
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            // Unity 6's byte[] overload relies on a ReadOnlySpan<T> method stripped from IL2CPP.
            // The generated binding consumes this pinned span synchronously and retains no pointer.
            fixed (byte* bytes = map.Encoded)
            {
                var data = new UnityEngine.Bindings.ManagedSpanWrapper(bytes, map.Encoded.Length);
                if (!ImageConversion.LoadImage_Injected(texture.GetCachedPtr(), ref data, true) ||
                    texture.width != map.Width || texture.height != map.Height)
                    throw new InvalidDataException("Unable to decode VRM texture");
            }
            return texture;
        }
        catch { Object.Destroy(texture); throw; }
    }

    private Material MakeMaterial(Finish m, Texture2D[] textures)
    {
        const string shaderName = "Universal Render Pipeline/Lit";
        var shader = Shader.Find(shaderName);
        if (!shader || !shader.isSupported) throw new InvalidDataException("Shader not available: " + shaderName);
        var mat = Own(new Material(shader));
        var c = m.Color;
        var uv = m.TilingOffset;
        if (m.Texture >= 0)
        {
            string prop = mat.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
            if (!mat.HasProperty(prop)) throw new InvalidDataException("Shader has no base map: " + shaderName);
            mat.SetTexture(prop, textures[m.Texture]);
            mat.SetTextureScale(prop, new Vector2(uv[0], uv[1]));
            mat.SetTextureOffset(prop, new Vector2(uv[2], uv[3]));
        }
        mat.SetColor(mat.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", new Color(c[0], c[1], c[2], c[3]));
        void Float(string property, float value) { if (mat.HasProperty(property)) mat.SetFloat(property, value); }
        Float("_Smoothness", 0.12f);
        Float("_Cull", m.DoubleSided ? 0 : 2);
        if (m.Mode == SurfaceMode.Cutout)
        {
            mat.EnableKeyword("_ALPHATEST_ON");
            Float("_AlphaClip", 1);
            Float("_Cutoff", m.Cutoff);
            mat.renderQueue = (int)RenderQueue.AlphaTest;
        }
        if (m.Mode == SurfaceMode.Transparent)
        {
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            Float("_Surface", 1);
            Float("_ZWrite", m.TransparentWithZWrite ? 1 : 0);
            Float("_SrcBlend", (float)BlendMode.SrcAlpha);
            Float("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            // UniVRM draws depth-writing blends at the start of Unity's transparent range.
            int queue = m.TransparentWithZWrite ? (int)RenderQueue.GeometryLast + 1 : (int)RenderQueue.Transparent;
            mat.renderQueue = queue + m.RenderQueueOffset;
        }
        return mat;
    }

    private unsafe Mesh MakeMesh(Group g)
    {
        var mesh = Own(new Mesh());
        if (g.Vertices.Length / 3 > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
        mesh.vertices = MemoryMarshal.Cast<float, Vector3>(g.Vertices.AsSpan()).ToArray();
        mesh.normals = MemoryMarshal.Cast<float, Vector3>(g.Normals.AsSpan()).ToArray();
        mesh.uv = MemoryMarshal.Cast<float, Vector2>(g.UV.AsSpan()).ToArray();
        mesh.subMeshCount = g.Sections.Length;
        for (int i = 0; i < g.Sections.Length; ++i) mesh.SetTriangles(g.Sections[i].Triangles, i);

        // In this Unity 6 build the managed Span<T> accessors are stripped. These are
        // the generated Unity bindings for the validated, pinned arrays, element counts only.
        if (g.Bones.Length > 0)
        {
            fixed (float* matrices = g.InverseBind)
            fixed (byte* counts = g.Counts)
            fixed (Influence* weights = g.Weights)
            {
                Mesh.SetBindposesFromScript_NativeArray_Injected(mesh.GetCachedPtr(), (IntPtr)matrices, g.Bones.Length);
                Mesh.InternalSetBoneWeights_Injected(mesh.GetCachedPtr(), (IntPtr)counts, g.Counts.Length,
                    (IntPtr)weights, g.Weights.Length);
            }
        }
        return mesh;
    }

    private static unsafe FaceBinding[] AddShapes(Mesh mesh, Group group)
    {
        var bindings = new FaceBinding[group.Shapes.Length];
        try
        {
            for (int i = 0; i < bindings.Length; i++)
            {
                var shape = group.Shapes[i];
                string name = $"{shape.Key}_{i}";
                fixed (char* label = name)
                fixed (float* positions = shape.Positions)
                fixed (float* normals = shape.Normals)
                {
                    var key = new ManagedSpanWrapper(label, name.Length);
                    var delta = new ManagedSpanWrapper(positions, shape.Positions.Length / 3);
                    var normal = normals == null ? default : new ManagedSpanWrapper(normals, shape.Normals.Length / 3);
                    var tangent = default(ManagedSpanWrapper);
                    Mesh.AddBlendShapeFrame_Injected(mesh.GetCachedPtr(), ref key, 100f, ref delta, ref normal, ref tangent);
                }
                bindings[i] = new FaceBinding(shape.Key, shape.Weight, shape.Binary);
            }
            return bindings;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Could not load facial expressions: {e.Message}");
            return Array.Empty<FaceBinding>();
        }
    }

    public (Transform[] Nodes, Dictionary<BoneSlot, Transform> Slots) Instantiate(Transform parent, int layer, FacePlayer face)
    {
        if (!IsUsable) throw new InvalidDataException("Incomplete VRM assets before binding");
        var nodes = new Transform[Parts.Length];
        var target = new Dictionary<BoneSlot, Transform>();
        for (int i = 0; i < nodes.Length; i++)
        {
            var part = Parts[i];
            var t = new GameObject(part.BoneSlot.ToString()).transform;
            nodes[i] = t;
            t.gameObject.layer = layer;
            t.SetParent(i == 0 ? parent : nodes[part.Parent], false);
            var p = part.Pose;
            t.localPosition = new Vector3(p[0], p[1], p[2]);
            t.localRotation = new Quaternion(p[3], p[4], p[5], p[6]);
            t.localScale = new Vector3(p[7], p[8], p[9]);
            if (part.BoneSlot != BoneSlot.None) target.Add(part.BoneSlot, t);
        }
        AddRenderers(nodes, face);
        return (nodes, target);
    }

    private void AddRenderers(Transform[] transforms, FacePlayer face)
    {
        foreach (var g in groups)
        {
            var go = transforms[g.Node].gameObject;
            Renderer renderer;
            if (g.Bones.Length > 0 || g.Face.Length > 0)
            {
                var skin = go.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = g.Mesh;
                if (g.Bones.Length > 0) skin.bones = g.Bones.Select(b => transforms[b]).ToArray();
                if (!skin.sharedMesh || skin.sharedMesh.blendShapeCount < g.Face.Length)
                    throw new InvalidDataException("Incomplete VRM skin before facial animation");
                if (g.Face.Length > 0) face.Add(skin, g.Face);
                skin.updateWhenOffscreen = true;
                renderer = skin;
            }
            else
            {
                go.AddComponent<MeshFilter>().sharedMesh = g.Mesh;
                renderer = go.AddComponent<MeshRenderer>();
            }
            renderer.sharedMaterials = g.Materials;
        }
    }

    public void Dispose()
    {
        for (int i = owned.Count - 1; i >= 0; --i)
        {
            var asset = owned[i];
            if (!asset) continue;
            asset.hideFlags &= ~HideFlags.DontUnloadUnusedAsset;
            Object.Destroy(asset);
        }
        owned.Clear();
    }
}
