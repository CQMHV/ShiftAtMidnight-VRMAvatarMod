// SPDX-License-Identifier: AGPL-3.0-only
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;
using Point = System.Numerics.Vector3;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

internal sealed class AnimatedHand
{
    private readonly List<(Transform Joint, Quaternion Relaxed, Quaternion Grip)> fingers = new(15);
    private readonly Transform wrist, elbow;
    private readonly Vector3 localForward;
    private float weight;
    public Quaternion Calibration { get; } = Quaternion.identity;
    public int Count => fingers.Count;

    public AnimatedHand(Transform body, Dictionary<BoneSlot, Transform> bones,
        Dictionary<BoneSlot, Matrix4x4> bind, bool left)
    {
        var hand = left ? BoneSlot.LeftHand : BoneSlot.RightHand;
        var forearm = left ? BoneSlot.LeftForeArm : BoneSlot.RightForeArm;
        wrist = bones[hand];
        elbow = bones[forearm];
        var points = new Dictionary<BoneSlot, Point>();
        foreach (var (slot, bone) in bones)
        {
            if (slot != hand && slot < BoneSlot.LeftHandThumb1) continue;
            var v = body.InverseTransformPoint(bone.position);
            points.Add(slot, new Point(v.x, v.y, v.z));
        }
        var pose = new HandPose(points, left);
        if (pose.Forward == Point.Zero || pose.Palm == Point.Zero) return;
        static Vector3 ToUnity(Point v) => new(v.X, v.Y, v.Z);
        var forward = ToUnity(pose.Forward);
        localForward = wrist.InverseTransformDirection(body.TransformDirection(forward));

        // Align the knuckles to the source forearm in bind space, independent of the
        // bone's local axes or the action playing when the model was selected.
        var a = bind[forearm];
        var b = bind[hand];
        var direction = new Vector3(b.m03 - a.m03, b.m13 - a.m13, b.m23 - a.m23);
        if (Vector3.Cross(direction, Vector3.up).sqrMagnitude > 1e-8f)
            Calibration = Quaternion.LookRotation(direction, Vector3.up) *
                Quaternion.Inverse(Quaternion.LookRotation(forward, -ToUnity(pose.Palm)));

        foreach (var bend in pose.Fingers)
        {
            var joint = bones[bend.Slot];
            var axis = joint.InverseTransformDirection(body.TransformDirection(ToUnity(bend.Axis)));
            var bindRotation = joint.localRotation;
            fingers.Add((joint, bindRotation * Quaternion.AngleAxis(bend.Relaxed, axis),
                bindRotation * Quaternion.AngleAxis(bend.Closed, axis)));
        }
    }

    public float Advance(bool holding)
    {
        weight = HandPose.Blend(weight, holding, Time.deltaTime);
        return weight;
    }

    public void Apply()
    {
        // Limit excessive flex after reach correction, while preserving forearm twist.
        if (localForward.sqrMagnitude > 0)
        {
            var forward = wrist.TransformDirection(localForward);
            var arm = wrist.position - elbow.position;
            float angle = Vector3.Angle(forward, arm);
            float limit = Mathf.Lerp(32f, 55f, weight);
            if (angle > limit)
                wrist.rotation = Quaternion.Slerp(Quaternion.identity,
                    Quaternion.FromToRotation(forward, arm), 1f - limit / angle) * wrist.rotation;
        }
        foreach (var (joint, rest, grip) in fingers)
            joint.localRotation = Quaternion.Slerp(rest, grip, weight);
    }
}
