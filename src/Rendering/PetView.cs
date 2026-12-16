// SPDX-License-Identifier: AGPL-3.0-only
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

internal sealed class PetView : IDisposable
{
    private readonly Pet pet;
    private readonly Animator animator;
    private readonly GameObject anchor;
    private readonly List<Renderer> body = new();
    private readonly FacePlayer face = new(null);
    private readonly PetMotion motion = new();
    private readonly SpringPlayer springs;
    private readonly Dictionary<BoneSlot, Transform> bones;
    private readonly Dictionary<BoneSlot, Quaternion> rest = new();
    private readonly Vector3 hipOrigin;
    private readonly float height, ground;
    private Vector3 previous;
    private bool shown;
    public string ModelId { get; }
    public bool Alive => pet && animator && pet.anim == animator && anchor && pet.isActiveAndEnabled;

    public PetView(Pet owner, ModelAssets model, string modelId)
    {
        ModelId = modelId;
        pet = owner;
        animator = owner.anim;
        // Capture only the animated body. Keep the name canvas, particles and game logic intact.
        foreach (var skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (skin && skin.sharedMesh && !skin.forceRenderingOff) body.Add(skin);
        foreach (var mesh in animator.GetComponentsInChildren<MeshRenderer>(true))
            if (mesh && mesh.GetComponent<MeshFilter>() && !mesh.forceRenderingOff) body.Add(mesh);
        var source = body.Where(r => r.enabled && r.gameObject.activeInHierarchy)
            .OrderByDescending(r => r.bounds.size.y).FirstOrDefault();
        if (!source) throw new InvalidDataException("No visible pet mesh under the animator");
        var bounds = source.bounds;
        height = Math.Clamp(bounds.size.y, .45f, .95f);
        ground = Math.Clamp(bounds.min.y - pet.transform.position.y, -height * .6f, height * .25f);

        // Independent world transform avoids inheriting animated scale and network hierarchy.
        anchor = new GameObject(ModInfo.Title + " Pet");
        anchor.SetActive(false);
        try
        {
            var instance = model.Instantiate(anchor.transform, source.gameObject.layer, face);
            bones = instance.Slots;
            float head = bones[BoneSlot.Head].position.y;
            if (!float.IsFinite(head) || head <= .001f) throw new InvalidDataException("Invalid pet head height");
            float scale = height * .85f / head;
            anchor.transform.localScale = Vector3.one * scale;
            hipOrigin = bones[BoneSlot.Hips].localPosition;
            foreach (var (key, bone) in bones) rest[key] = bone.localRotation;
            LowerArm(BoneSlot.LeftArm, BoneSlot.LeftForeArm, -1);
            LowerArm(BoneSlot.RightArm, BoneSlot.RightForeArm, 1);
            if (model.Springs is { Segments.Length: > 0 } rig)
                springs = new SpringPlayer(rig, instance.Nodes, scale);
        }
        catch
        {
            Object.Destroy(anchor);
            throw;
        }
    }

    private void LowerArm(BoneSlot upper, BoneSlot elbow, float side)
    {
        var arm = bones[upper];
        var direction = bones[elbow].position - arm.position;
        arm.rotation = Quaternion.FromToRotation(direction, new Vector3(side * .24f, -1, .08f)) * arm.rotation;
        rest[upper] = arm.localRotation;
    }

    private void Pitch(BoneSlot slot, float degrees)
    {
        var joint = bones[slot];
        var axis = joint.parent.InverseTransformDirection(anchor.transform.right);
        joint.localRotation = Quaternion.AngleAxis(degrees, axis) * rest[slot];
    }

    public void Animate(Selections settings)
    {
        bool visible = false;
        foreach (var renderer in body)
            if (renderer && renderer.enabled && renderer.gameObject.activeInHierarchy) { visible = true; break; }
        if (!visible) { Restore(); return; }

        var root = pet.transform;
        var position = root.position;
        var delta = position - previous;
        delta.y = 0;
        previous = position;
        float dt = Time.deltaTime;
        motion.Step(shown ? delta.magnitude : 0, height, dt, pet.currentlyEatingFlesh);
        var forward = root.forward;
        forward.y = 0;
        if (forward.sqrMagnitude > .001f) anchor.transform.rotation = Quaternion.LookRotation(forward);
        anchor.transform.position = position + Vector3.up * ground;
        var hip = bones[BoneSlot.Hips];
        hip.localPosition = hipOrigin;
        hip.position += Vector3.up * (motion.Bob * height);
        Pitch(BoneSlot.Spine, 32 * motion.Eat);
        Pitch(BoneSlot.Head, motion.Nod);
        float swing = motion.Swing;
        Pitch(BoneSlot.LeftUpLeg, -28 * swing);
        Pitch(BoneSlot.RightUpLeg, 28 * swing);
        Pitch(BoneSlot.LeftLeg, 34 * Math.Max(0, -swing));
        Pitch(BoneSlot.RightLeg, 34 * Math.Max(0, swing));
        Pitch(BoneSlot.LeftArm, 22 * swing - 32 * motion.Eat);
        Pitch(BoneSlot.RightArm, -22 * swing - 32 * motion.Eat);
        Pitch(BoneSlot.LeftForeArm, -12 - 28 * motion.Eat);
        Pitch(BoneSlot.RightForeArm, -12 - 28 * motion.Eat);
        face.Animate(settings);
        springs?.Animate(hip.position, dt, !shown);
        if (shown) return;
        anchor.SetActive(true);
        shown = true;
        foreach (var part in body) if (part) part.forceRenderingOff = true;
    }

    private void Restore()
    {
        if (!shown) return;
        if (anchor) anchor.SetActive(false);
        foreach (var part in body) if (part) part.forceRenderingOff = false;
        shown = false;
    }

    public void Dispose()
    {
        try { Restore(); }
        finally { if (anchor) Object.Destroy(anchor); }
    }
}
