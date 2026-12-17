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
    private SmallRig rig;
    private readonly ModelAssets model;
    private readonly CreatureReadiness readiness = new();
    public string Error => readiness.Error;
    private readonly Animator animator;
    private AnimatorCullingMode? originalCulling;
    private readonly bool ground;
    private float elapsed;
    private bool suppressed;
    public string ModelId { get; }
    public bool Shown => rig?.Shown == true;
    public bool Replacing => Shown || suppressed || (readiness.Pending && Error == null);
    public CreatureForm Form => form;
    public float Height { get; private set; }

    public CreatureView(SkinnedMeshRenderer skin, Transform frame, CreatureForm kind, ModelAssets model, string id)
    {
        source = skin;
        animator = skin.transform.parent.GetComponent<Animator>();
        pivot = frame;
        form = kind;
        ModelId = id;
        ground = form is CreatureForm.GroundRat or CreatureForm.Cockroach;
        this.model = model;
        if (!Creature.Held(form)) Suppress();
    }

    private bool Prepare()
    {
        float height = 0;
        if (form != CreatureForm.FirstPerson)
        {
            var size = source.bounds.size;
            height = Creature.Height(form, size.x, size.y, size.z);
            if (height <= 0) return false;
        }
        rig = new SmallRig(model, source.gameObject.layer, height, animator, form);
        Height = height;
        return true;
    }

    public bool Animate(Selections settings, CreatureChoices choices, ThirdPersonCamera camera, Vector3 eye, float dt)
    {
        if (!source || !pivot || !animator || (rig != null && !rig.Alive) ||
            choices.For(form) != ModelId) return false;
        // Held objects are toggled in place. Keep the binding while the item is stowed.
        if (!source.gameObject.activeInHierarchy)
        {
            if (!Creature.Held(form)) return false;
            readiness.Reset();
            if (Shown || suppressed || originalCulling.HasValue) Restore();
            return true;
        }
        bool reveal = form == CreatureForm.ThirdPerson && camera.Reveals(source);
        if ((form == CreatureForm.FirstPerson && camera.Hides(source)) ||
            (!reveal && (!source.enabled || source.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
                (!suppressed && source.forceRenderingOff))))
        {
            readiness.Reset();
            Restore();
            return true;
        }

        if (rig == null && !Prepare()) return Wait("Invalid creature bounds");
        var position = pivot.position;
        rig.Place(position, pivot.rotation);
        elapsed += dt;
        if (!Shown || !ground || readiness.Pending || elapsed >= Creature.Interval((position - eye).sqrMagnitude))
        {
            if (!originalCulling.HasValue)
            {
                originalCulling = animator.cullingMode;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            bool ready = rig.TryFollowCreature(settings, elapsed);
            elapsed = 0;
            if (!ready) return Wait("Degenerate creature body axes");
            if (form == CreatureForm.Cockroach && model.LiveFootprint.x == 0)
            {
                try { model.LiveFootprint = rig.MeasureRoach(); }
                catch (Exception error)
                {
                    model.LiveFootprint = new Vector2(-1, -1);
                    Plugin.Logger.LogWarning("Cockroach footprint: " + error.Message);
                }
            }
            readiness.Reset();
        }
        Suppress();
        return true;
    }

    private bool Wait(string reason)
    {
        if (!readiness.Retry(Time.realtimeSinceStartup, reason)) Restore();
        else Suppress();
        return true;
    }

    private void Suppress()
    {
        if (!source.forceRenderingOff)
        {
            source.forceRenderingOff = true;
            suppressed = true;
        }
    }

    private void Restore()
    {
        if (originalCulling.HasValue && animator) animator.cullingMode = originalCulling.Value;
        originalCulling = null;
        if (suppressed && source) source.forceRenderingOff = false;
        suppressed = false;
        rig?.Hide();
    }

    public void Dispose()
    {
        try { Restore(); }
        finally { rig?.Dispose(); }
    }
}
