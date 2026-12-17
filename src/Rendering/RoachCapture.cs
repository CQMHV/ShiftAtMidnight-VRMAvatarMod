// SPDX-License-Identifier: AGPL-3.0-only
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;
using Object = UnityEngine.Object;
using static ShiftAtMidnight.VRMAvatarMod.Models.BoneSlot;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

internal static class RoachCapture
{
    private const int Size = 512;
    private const int Layer = 30;

    public static Texture2D Capture(ModelAssets model, PrintSide side, out Vector2 coverage)
    {
        var stage = new GameObject("VRM roach print");
        var meshes = new List<Mesh>();
        var previous = RenderTexture.active;
        RenderTexture target = null;
        Camera camera = null;
        Texture2D image = null;
        try
        {
            stage.SetActive(false);
            var root = stage.transform;
            root.position = new Vector3(0, -1000, 0);
            var face = new FacePlayer(null);
            var bones = model.Instantiate(root, Layer, face).Slots;
            face.CloseEyes();
            // Fan the limbs out in the image plane rather than leaving the bind pose.
            void Spread(BoneSlot start, BoneSlot end, float y)
            {
                var joint = bones[start];
                var delta = bones[end].position - joint.position;
                float side = Math.Sign(joint.position.x - bones[Hips].position.x);
                var direction = new Vector3(side, y, 0);
                joint.rotation = Quaternion.FromToRotation(delta, direction) * joint.rotation;
            }
            Spread(LeftArm, LeftForeArm, .38f);
            Spread(RightArm, RightForeArm, .24f);
            Spread(LeftForeArm, LeftHand, .86f);
            Spread(RightForeArm, RightHand, .72f);
            Spread(LeftUpLeg, LeftLeg, -1.1f);
            Spread(RightUpLeg, RightLeg, -1.35f);
            Spread(LeftLeg, LeftFoot, -2.2f);
            Spread(RightLeg, RightFoot, -1.9f);
            bones[Head].rotation = Quaternion.AngleAxis(-9, Vector3.forward) * bones[Head].rotation;
            // Turn the body around its head-to-foot axis before laying it flat.
            root.rotation = Quaternion.Euler(-90, 0, 0) *
                (side == PrintSide.Back ? Quaternion.Euler(0, 180, 0) : Quaternion.identity);
            root.localScale = new Vector3(1.16f, .9f, 1);
            stage.SetActive(true);

            // Bake now: the temporary skeleton will never receive a normal animation frame.
            foreach (var skin in stage.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = new Mesh();
                meshes.Add(mesh);
                // The print mesh inherits the skin's scale when parented below.
                skin.BakeMesh(mesh, true);
                mesh.RecalculateBounds();
                var part = new GameObject("Print mesh");
                part.layer = Layer;
                part.transform.SetParent(skin.transform, false);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
                skin.enabled = false;
            }
            Bounds bounds = default;
            bool first = true;
            foreach (var part in stage.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (first) bounds = part.bounds;
                else bounds.Encapsulate(part.bounds);
                first = false;
            }
            float radius = Math.Max(bounds.extents.x, bounds.extents.z);
            if (!(radius > 0) || !float.IsFinite(radius)) throw new InvalidDataException("Empty roach print");

            var cameraNode = new GameObject("Print camera");
            cameraNode.transform.SetParent(root, false);
            cameraNode.transform.position = bounds.center + Vector3.up * (bounds.extents.y + radius);
            cameraNode.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.back);
            camera = cameraNode.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.aspect = 1;
            camera.orthographicSize = radius * 1.07f;
            camera.nearClipPlane = radius * .1f;
            camera.farClipPlane = bounds.size.y + radius * 2;
            camera.useOcclusionCulling = false;
            camera.allowHDR = camera.allowMSAA = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.cullingMask = 1 << Layer;
            var light = cameraNode.AddComponent<Light>();
            light.type = LightType.Directional;
            light.cullingMask = camera.cullingMask;
            light.color = Color.white;
            light.intensity = 1.6f;

            target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32);
            if (!target.Create()) throw new InvalidDataException("Cannot allocate roach print target");
            camera.targetTexture = target;
            image = new Texture2D(Size, Size, TextureFormat.RGBA32, true);
            Il2CppStructArray<Color32> Read(Color background)
            {
                camera.backgroundColor = background;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, Size, Size), 0, 0, false);
                return image.GetPixels32(0);
            }
            var dark = Read(Color.black);
            var bright = Read(Color.white);
            int area = RoachPrint.Cutout(MemoryMarshal.AsBytes(dark.AsSpan()), MemoryMarshal.AsBytes(bright.AsSpan()));
            if (area == 0 || area == Size * Size) throw new InvalidDataException("Invalid roach silhouette");
            var occupied = RoachPrint.Coverage(MemoryMarshal.AsBytes(dark.AsSpan()), Size);
            coverage = new Vector2(occupied.Width, occupied.Length);
            image.SetPixels32(dark, 0);
            image.wrapMode = TextureWrapMode.Clamp;
            image.Apply(true, true);
            return image;
        }
        catch
        {
            if (image) Object.Destroy(image);
            throw;
        }
        finally
        {
            stage.SetActive(false);
            if (camera) camera.targetTexture = null;
            RenderTexture.active = previous;
            Object.Destroy(stage);
            foreach (var mesh in meshes) Object.Destroy(mesh);
            if (target) { target.Release(); Object.Destroy(target); }
        }
    }
}
