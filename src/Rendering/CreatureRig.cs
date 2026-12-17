// SPDX-License-Identifier: AGPL-3.0-only
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;
using Point = System.Numerics.Vector3;
using static ShiftAtMidnight.VRMAvatarMod.Models.BoneSlot;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

// The game's Animator remains the source of motion, including grabs and throws.
// Read positions in world space so different bind axes and mirrored bones work.
internal sealed class CreatureRig
{
    private readonly Transform back, front, nose, neck, hips, head;
    private readonly Limb leftArm, rightArm, leftLeg, rightLeg;
    private readonly Quaternion hipBasis, headBasis;
    private readonly bool ground;

    private sealed class Limb
    {
        public readonly Transform Root, Tip, Upper;
        private readonly Transform bend, lower, end;
        private readonly Quaternion upperRest, lowerRest;
        private readonly float a, b;

        public Limb(Transform root, Transform middle, Transform tip, Transform upper, Transform joint, Transform terminal)
        {
            Root = root;
            bend = middle;
            Tip = tip;
            Upper = upper;
            lower = joint;
            end = terminal;
            upperRest = upper.localRotation;
            lowerRest = lower.localRotation;
            a = (lower.position - Upper.position).magnitude;
            b = (end.position - lower.position).magnitude;
        }

        private static Point ToPoint(Vector3 v) => new(v.x, v.y, v.z);
        private static Vector3 ToUnity(Point v) => new(v.X, v.Y, v.Z);

        public void Follow(Vector3 hint)
        {
            Upper.localRotation = upperRest;
            lower.localRotation = lowerRest;
            var origin = Upper.position;
            var root = Root.position;
            var paw = Tip.position;
            var axis = (paw - root).normalized;
            var pole = bend.position - root;
            pole -= axis * Vector3.Dot(pole, axis);
            var (joint, tip) = CreaturePose.Solve(ToPoint(paw - origin), ToPoint(pole),
                ToPoint(hint), a, b);
            Upper.rotation = Quaternion.FromToRotation(lower.position - origin, ToUnity(joint)) * Upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, ToUnity(tip - joint)) * lower.rotation;
        }
    }

    public static float HeldScale(Transform original, Dictionary<BoneSlot, Transform> bones)
    {
        var rear = original.Find("Bone001/Bone002");
        var middle = rear.Find("Bone003");
        var upper = middle.Find("Bone004");
        var front = upper.Find("Bone005");
        var shoulders = (bones[LeftArm].position + bones[RightArm].position) * .5f;
        float torso = (shoulders - bones[Hips].position).magnitude;
        float scale = CreaturePose.HeldScale((middle.position - rear.position).magnitude,
            (upper.position - middle.position).magnitude, (front.position - upper.position).magnitude, torso);
        Plugin.Logger.LogDebug($"First-person rat: torso {scale * torso:F3} m, VRM scale {scale:F3}");
        return scale;
    }

    public CreatureRig(Transform original, CreatureForm form, Dictionary<BoneSlot, Transform> bones)
    {
        var nodes = new Dictionary<string, Transform>();
        foreach (var node in original.GetComponentsInChildren<Transform>(true))
            nodes.TryAdd(node.name, node);
        bool insect = form == CreatureForm.Cockroach;
        ground = form is CreatureForm.GroundRat or CreatureForm.Cockroach;
        back = nodes[insect ? "body_02" : "Bone002"];
        front = nodes[insect ? "body_04" : "Bone005"];
        neck = nodes[insect ? "body_04" : "Bone006"];
        nose = nodes[insect ? "head" : "Bone008"];
        hips = bones[Hips];
        head = bones[Head];
        hipBasis = hips.rotation;
        headBasis = head.rotation;

        Limb Bind(bool left, bool arm, BoneSlot upper, BoneSlot joint, BoneSlot end)
        {
            string Node(int index)
            {
                if (insect) return $"limbs_{(arm ? "a" : "c")}_0{index}.{(left ? "L" : "R")}";
                return $"Bone0{(arm ? 24 : 29) + index}" + (left ? "(mirrored)" : "");
            }
            return new Limb(nodes[Node(1)], nodes[Node(3)], nodes[Node(4)], bones[upper], bones[joint], bones[end]);
        }
        leftArm = Bind(true, true, LeftArm, LeftForeArm, LeftHand);
        rightArm = Bind(false, true, RightArm, RightForeArm, RightHand);
        leftLeg = Bind(true, false, LeftUpLeg, LeftLeg, LeftFoot);
        rightLeg = Bind(false, false, RightUpLeg, RightLeg, RightFoot);
    }

    public bool TryApply()
    {
        var forward = (front.position - back.position).normalized;
        var right = (rightArm.Root.position - leftArm.Root.position) + (rightLeg.Root.position - leftLeg.Root.position);
        var up = Vector3.Cross(forward, right).normalized;
        if (!float.IsFinite(up.sqrMagnitude) || up.sqrMagnitude < .5f) return false;
        // The humanoid spine points along the animal's back. Its chest faces down.
        hips.rotation = Quaternion.LookRotation(-up, forward) * hipBasis;
        var shoulders = (leftArm.Upper.position + rightArm.Upper.position) * .5f;
        hips.position += ((back.position + front.position) - (hips.position + shoulders)) * .5f;
        var look = (nose.position - neck.position).normalized;
        if (Vector3.Cross(look, up).sqrMagnitude > .0001f)
            head.rotation = Quaternion.LookRotation(look, up) * headBasis;
        if (ground)
        {
            // Leave room for the VRM's larger head above the original contact plane.
            float bottom = Math.Min(Math.Min(leftArm.Tip.position.y, rightArm.Tip.position.y),
                Math.Min(leftLeg.Tip.position.y, rightLeg.Tip.position.y));
            float clearance = (head.position - hips.position).magnitude * .35f;
            hips.position += Vector3.up * Math.Max(0, bottom + clearance - head.position.y);
        }
        leftArm.Follow(-forward);
        rightArm.Follow(-forward);
        leftLeg.Follow(forward);
        rightLeg.Follow(forward);
        return true;
    }
}
