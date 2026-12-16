// SPDX-License-Identifier: AGPL-3.0-only
using ShiftAtMidnight.VRMAvatarMod.Models;
using ShiftAtMidnight.VRMAvatarMod.Networking;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

internal sealed class CreatureView : IDisposable
{
    private readonly SkinnedMeshRenderer source;
    private readonly Transform pivot;
    private readonly CreatureForm form;
    private readonly SmallRig rig;
    private readonly Animator animator;
    private AnimatorCullingMode? originalCulling;
    private readonly bool ground;
    private float elapsed;
    private bool suppressed;
    public string ModelId { get; }
    public bool Shown => rig.Shown;

    public CreatureView(SkinnedMeshRenderer skin, Transform frame, CreatureForm kind, ModelAssets model, string id)
    {
        source = skin;
        animator = skin.transform.parent.GetComponent<Animator>();
        pivot = frame;
        form = kind;
        ModelId = id;
        ground = form is CreatureForm.GroundRat or CreatureForm.Cockroach;
        float height = 0;
        if (form != CreatureForm.FirstPerson)
        {
            var size = source.bounds.size;
            float extent = Math.Max(size.y, .65f * Math.Max(size.x, size.z));
            if (!float.IsFinite(extent) || extent <= 0) throw new InvalidDataException("Invalid creature bounds");
            height = form == CreatureForm.Cockroach ? Math.Clamp(extent, .07f, .22f) : Math.Clamp(extent, .14f, .42f);
        }
        rig = new SmallRig(model, source.gameObject.layer, height, animator, form);
    }

    public bool Animate(Selections settings, CreatureChoices choices, ThirdPersonCamera camera, Vector3 eye, float dt)
    {
        if (!source || !pivot || !animator || !rig.Alive || !source.gameObject.activeInHierarchy ||
            choices.For(form) != ModelId) return false;
        bool reveal = form == CreatureForm.ThirdPerson && camera.Reveals(source);
        if ((form == CreatureForm.FirstPerson && camera.Hides(source)) ||
            (!reveal && (!source.enabled || source.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
                (!suppressed && source.forceRenderingOff))))
        {
            Restore();
            return true;
        }

        var position = pivot.position;
        rig.Place(position, pivot.rotation);
        elapsed += dt;
        if (!Shown || !ground || elapsed >= Creature.Interval((position - eye).sqrMagnitude))
        {
            if (!originalCulling.HasValue)
            {
                originalCulling = animator.cullingMode;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            rig.FollowCreature(settings, elapsed);
            elapsed = 0;
        }
        if (!source.forceRenderingOff)
        {
            source.forceRenderingOff = true;
            suppressed = true;
        }
        return true;
    }

    private void Restore()
    {
        if (originalCulling.HasValue && animator) animator.cullingMode = originalCulling.Value;
        originalCulling = null;
        if (suppressed && source) source.forceRenderingOff = false;
        suppressed = false;
        rig.Hide();
    }

    public void Dispose()
    {
        try { Restore(); }
        finally { rig.Dispose(); }
    }
}
