// SPDX-License-Identifier: AGPL-3.0-only
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

internal sealed class SmallRig : IDisposable
{
    private readonly GameObject anchor;
    private readonly FacePlayer face = new(null);
    private readonly PetMotion motion = new();
    private readonly CreatureRig creature;
    private readonly SpringPlayer springs;
    private readonly Dictionary<BoneSlot, Transform> bones;
    private readonly Dictionary<BoneSlot, Quaternion> rest = new();
    private readonly Vector3 hipOrigin;
    private readonly float height;
    public bool Alive => anchor;
    public bool Shown { get; private set; }

    public SmallRig(ModelAssets model, int layer, float height, Animator original = null, CreatureForm? form = null)
    {
        this.height = height;
        // Independent world transform avoids inheriting animated scale and network hierarchy.
        anchor = new GameObject(ModInfo.Title + " Small model");
        anchor.SetActive(false);
        try
        {
            var instance = model.Instantiate(anchor.transform, layer, face);
            bones = instance.Slots;
            float head = bones[BoneSlot.Head].position.y;
            if (!float.IsFinite(head) || head <= .001f) throw new InvalidDataException("Invalid model head height");
            float scale = form == CreatureForm.FirstPerson
                ? CreatureRig.HeldScale(original.transform, bones)
                : height * .85f / head;
            anchor.transform.localScale = Vector3.one * scale;
            hipOrigin = bones[BoneSlot.Hips].localPosition;
            if (form.HasValue)
                creature = new CreatureRig(original.transform, form.Value, bones);
            else
            {
                foreach (var (key, bone) in bones) rest[key] = bone.localRotation;
                LowerArm(BoneSlot.LeftArm, BoneSlot.LeftForeArm, -1);
                LowerArm(BoneSlot.RightArm, BoneSlot.RightForeArm, 1);
            }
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

    public void Place(Vector3 position, Quaternion rotation) =>
        anchor.transform.SetPositionAndRotation(position, rotation);

    public void LieDown(Vector3 center, Quaternion rotation, float dt)
    {
        if (!Shown)
        {
            face.CloseEyes();
            Pitch(BoneSlot.Spine, 14);
            Pitch(BoneSlot.Head, 10);
            Pitch(BoneSlot.LeftUpLeg, -46);
            Pitch(BoneSlot.RightUpLeg, -23);
            Pitch(BoneSlot.LeftLeg, 65);
            Pitch(BoneSlot.RightLeg, 39);
            Pitch(BoneSlot.LeftArm, 23);
            Pitch(BoneSlot.RightArm, 32);
            Pitch(BoneSlot.LeftForeArm, -54);
            Pitch(BoneSlot.RightForeArm, -72);
        }
        var root = anchor.transform;
        root.rotation = rotation * Quaternion.Euler(0, 0, 90);
        root.position += center - bones[BoneSlot.Hips].position;
        springs?.Animate(center, dt, !Shown);
        if (!Shown) anchor.SetActive(true);
        Shown = true;
    }

    public Vector2 MeasureRoach() => Shown || creature.TryApply()
        ? RoachFootprint.Measure(anchor.transform) : default;

    public bool TryFollowCreature(Selections settings, float dt)
    {
        if (!creature.TryApply()) return false;
        Finish(settings, dt);
        return true;
    }

    public void Pose(Selections settings, float distance, float dt, bool eating)
    {
        motion.Step(distance, height, dt, eating);
        var hip = bones[BoneSlot.Hips];
        hip.localPosition = hipOrigin;
        hip.position += anchor.transform.up * (motion.Bob * height);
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
        Finish(settings, dt);
    }

    private void Finish(Selections settings, float dt)
    {
        face.Animate(settings, dt);
        springs?.Animate(bones[BoneSlot.Hips].position, dt, !Shown);
        if (!Shown) anchor.SetActive(true);
        Shown = true;
    }

    public void Hide()
    {
        if (Shown && anchor) anchor.SetActive(false);
        Shown = false;
    }

    public void Dispose()
    {
        Hide();
        if (anchor) Object.Destroy(anchor);
    }
}
