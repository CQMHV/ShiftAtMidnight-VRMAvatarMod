// SPDX-License-Identifier: AGPL-3.0-only
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

internal sealed class PetView : IDisposable
{
    private readonly Pet pet;
    private readonly Animator animator;
    private readonly SmallRig rig;
    private readonly List<Renderer> body = new();
    private readonly float ground;
    private Vector3 previous;
    private bool shown;
    public string ModelId { get; }
    public bool Alive => pet && animator && pet.anim == animator && rig.Alive && pet.isActiveAndEnabled;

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
        float height = Math.Clamp(bounds.size.y, .45f, .95f);
        ground = Math.Clamp(bounds.min.y - pet.transform.position.y, -height * .6f, height * .25f);

        rig = new SmallRig(model, source.gameObject.layer, height);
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
        var forward = root.forward;
        forward.y = 0;
        var action = PetAction.Read(pet.GetInstanceID());
        rig.Place(position + Vector3.up * ground,
            Quaternion.Euler(0, action.Turn, 0) *
            (forward.sqrMagnitude > .001f ? Quaternion.LookRotation(forward) : Quaternion.identity));
        rig.Pose(settings, shown ? delta.magnitude : 0, Time.deltaTime, pet.currentlyEatingFlesh, action, position.y);
        if (shown) return;
        shown = true;
        foreach (var part in body) if (part) part.forceRenderingOff = true;
    }

    private void Restore()
    {
        if (!shown) return;
        rig.Hide();
        foreach (var part in body) if (part) part.forceRenderingOff = false;
        shown = false;
    }

    public void Dispose()
    {
        try { Restore(); }
        finally { rig.Dispose(); }
    }
}
