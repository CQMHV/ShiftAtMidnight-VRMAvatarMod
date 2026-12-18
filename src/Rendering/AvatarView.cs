// SPDX-License-Identifier: AGPL-3.0-only
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

internal sealed class AvatarView : IDisposable
{
    private readonly GameObject anchor;
    private readonly SkinnedMeshRenderer source;
    private readonly List<(Renderer Part, bool Suppressed)> original = new();
    private readonly HashSet<int> replaced = new();
    private readonly List<(Transform From, Transform To, Quaternion Offset)> links = new();
    private readonly List<Arm> arms = new();
    private readonly List<Limb> legs = new();
    private readonly Limb leftReach, rightReach;
    private readonly AnimatedHand leftHand, rightHand;
    private readonly SpringPlayer springs;
    private readonly FacePlayer face;
    private readonly Animator armAnimator;
    private readonly Transform srcHip, dstHip;
    private readonly Transform sourceThigh, avatarThigh;
    private Vector3 sampleOrigin;
    private Quaternion initialSource, initialAvatar;
    private float sourceSwing, avatarSwing;
    private bool sampling, reported;
    private bool hiding;
    public string ModelId { get; }
    public bool Alive => anchor && source && srcHip && dstHip;

    public AvatarView(PlayerManager player, ThirdPersonManager owner, ModelAssets model, string modelId)
    {
        ModelId = modelId;
        var body = owner.bodyAnim.transform;
        var shell = body.Find("PlayerJumpsuit");
        if (!shell) throw new InvalidDataException("Missing PlayerJumpsuit on the third-person model");
        source = shell.GetComponent<SkinnedMeshRenderer>();
        if (!source || !source.sharedMesh) throw new InvalidDataException("No skinned player body");
        anchor = new GameObject(ModInfo.Title);
        anchor.SetActive(false);
        try
        {
            anchor.transform.SetParent(body, false);
            face = new FacePlayer(player);
            var (nodes, target) = model.Instantiate(anchor.transform, shell.gameObject.layer, face);
            ReadPlayerBones(body, shell, source, target, out var rest, out var driven);
            srcHip = driven[BoneSlot.Hips];
            dstHip = target[BoneSlot.Hips];
            sourceThigh = driven[BoneSlot.LeftUpLeg];
            avatarThigh = target[BoneSlot.LeftUpLeg];
            float hipHeight = body.InverseTransformPoint(dstHip.position).y;
            float scale = rest[BoneSlot.Hips].m13 / hipHeight;
            if (!(scale > 0) || !float.IsFinite(scale)) throw new InvalidDataException("Place the root at ground level");
            anchor.transform.localScale = Vector3.one * scale;
            if (model.Springs is { Segments.Length: > 0 } rig)
                springs = new SpringPlayer(rig, nodes, MathF.Abs(anchor.transform.lossyScale.x));

            // Compute offsets from the game's bind pose, never the animation at the time of switching.
            // The target is traversed parent first, even when the source has an extra spine bone.
            legs.Add(new Limb(target[BoneSlot.LeftUpLeg], target[BoneSlot.LeftLeg],
                target[BoneSlot.LeftFoot], driven[BoneSlot.LeftFoot]));
            legs.Add(new Limb(target[BoneSlot.RightUpLeg], target[BoneSlot.RightLeg],
                target[BoneSlot.RightFoot], driven[BoneSlot.RightFoot]));
            armAnimator = owner.armsAnim;
            leftHand = new AnimatedHand(body, target, rest, true);
            rightHand = new AnimatedHand(body, target, rest, false);
            Plugin.Logger.LogInfo($"Procedural finger joints: left={leftHand.Count}, right={rightHand.Count}");
            leftReach = new Limb(target[BoneSlot.LeftArm], target[BoneSlot.LeftForeArm],
                target[BoneSlot.LeftHand], driven[BoneSlot.LeftHand]);
            rightReach = new Limb(target[BoneSlot.RightArm], target[BoneSlot.RightForeArm],
                target[BoneSlot.RightHand], driven[BoneSlot.RightHand]);
            // A narrow shoulder span puts hanging sleeves inside the torso. Recover the
            // missing half-span at the elbow, using the rig dimensions in body space.
            var left = target[BoneSlot.LeftArm];
            var right = target[BoneSlot.RightArm];
            float referenceWidth = rest[BoneSlot.RightArm].m03 - rest[BoneSlot.LeftArm].m03;
            float avatarWidth = body.InverseTransformPoint(right.position).x - body.InverseTransformPoint(left.position).x;
            float clearance = Mathf.Max(0, (referenceWidth - avatarWidth) * .5f);
            void AddArm(BoneSlot a, BoneSlot b, BoneSlot c, Transform other)
            {
                var length = (body.InverseTransformPoint(target[a].position) -
                              body.InverseTransformPoint(target[b].position)).magnitude;
                if (length > .0001f && clearance > 0)
                    arms.Add(new Arm(target[a], target[b], target[c], other, dstHip,
                        Mathf.Min(.46f, 1.25f * clearance / length)));
            }
            AddArm(BoneSlot.LeftArm, BoneSlot.LeftForeArm, BoneSlot.LeftHand, right);
            AddArm(BoneSlot.RightArm, BoneSlot.RightForeArm, BoneSlot.RightHand, left);
            for (int i = 0; i < nodes.Length; i++)
            {
                var slot = model.Parts[i].BoneSlot;
                if (!driven.ContainsKey(slot)) continue;
                var to = nodes[i];
                var neutral = PlayerNeutral(body, target, rest, slot);
                if (slot == BoneSlot.LeftHand) neutral = leftHand.Calibration * neutral;
                if (slot == BoneSlot.RightHand) neutral = rightHand.Calibration * neutral;
                links.Add((driven[slot], to, Quaternion.Inverse(rest[slot].rotation) * neutral));
            }
            foreach (var name in new[] { "PlayerJumpsuit", "Player_Shirt", "Head", "Hand.L", "Hand.R" })
            {
                var child = body.Find(name);
                if (child) Remember(child.GetComponent<SkinnedMeshRenderer>());
            }
            var hats = owner.hatObjs;
            Remember(owner.shirt);
            if (hats != null)
                foreach (var hat in hats)
                    if (hat) foreach (var piece in hat.GetComponentsInChildren<Renderer>(true)) Remember(piece);
        }
        catch { Dispose(); throw; }
    }

    internal static Quaternion PlayerNeutral(Transform body, Dictionary<BoneSlot, Transform> target,
        Dictionary<BoneSlot, Matrix4x4> rest, BoneSlot slot)
    {
        var child = slot switch
        {
            BoneSlot.LeftArm => BoneSlot.LeftForeArm,
            BoneSlot.LeftForeArm => BoneSlot.LeftHand,
            BoneSlot.RightArm => BoneSlot.RightForeArm,
            BoneSlot.RightForeArm => BoneSlot.RightHand,
            BoneSlot.LeftUpLeg => BoneSlot.LeftLeg,
            BoneSlot.LeftLeg => BoneSlot.LeftFoot,
            BoneSlot.RightUpLeg => BoneSlot.RightLeg,
            BoneSlot.RightLeg => BoneSlot.RightFoot,
            _ => slot
        };
        var neutral = Quaternion.Inverse(body.rotation) * target[slot].rotation;
        if (child == slot) return neutral;
        var a = rest[slot];
        var b = rest[child];
        var intended = new Vector3(b.m03 - a.m03, b.m13 - a.m13, b.m23 - a.m23);
        var actual = body.InverseTransformDirection(target[child].position - target[slot].position);
        return Quaternion.FromToRotation(actual, intended) * neutral;
    }

    internal static void ReadPlayerBones(Transform body, Transform shell, SkinnedMeshRenderer source,
        Dictionary<BoneSlot, Transform> target, out Dictionary<BoneSlot, Matrix4x4> rest,
        out Dictionary<BoneSlot, Transform> driven, bool doll = false)
    {
        var bones = source.bones;
        var bind = ReadBindPose(source.sharedMesh, bones.Length);
        var skeleton = new Dictionary<string, (Transform Node, Matrix4x4 Bind)>();
        var meshToBody = body.worldToLocalMatrix * shell.localToWorldMatrix;
        for (int i = 0; i < bones.Length; i++)
            if (bones[i]) skeleton[bones[i].name] = (bones[i], meshToBody * bind[i].inverse);

        rest = new();
        driven = new();
        foreach (var slot in target.Keys)
        {
            if (slot >= BoneSlot.LeftHandThumb1) continue;
            string name = "mixamorig:" + (slot switch
            {
                BoneSlot.Chest => target.ContainsKey(BoneSlot.UpperChest) ? "Spine1" : "Spine2",
                BoneSlot.UpperChest => "Spine2",
                BoneSlot.LeftToes => "LeftToeBase",
                BoneSlot.RightToes => "RightToeBase",
                _ => slot.ToString()
            });
            // Both doll rigs parent the head directly to the neck, but use different neck names.
            if (doll && slot == BoneSlot.Neck)
            {
                if (!skeleton.TryGetValue("mixamorig:Head", out var head) || !head.Node.parent)
                    throw new InvalidDataException("Missing doll head or neck joint");
                name = head.Node.parent.name;
            }
            if (!skeleton.TryGetValue(name, out var bone)) throw new InvalidDataException("Missing source bone " + name);
            rest.Add(slot, bone.Bind);
            driven.Add(slot, bone.Node);
        }
    }

    internal static unsafe Matrix4x4[] ReadBindPose(Mesh mesh, int expected)
    {
        // Unity owns this view. Copy immediately on the main thread before touching the mesh again.
        IntPtr ptr = mesh.GetCachedPtr();
        int n = Mesh.get_bindposeCount_Injected(ptr);
        if (n != expected || n <= 0) throw new InvalidDataException("Skin has inconsistent bone data");
        IntPtr data = Mesh.GetBindposesArray_Injected(ptr);
        if (data == IntPtr.Zero) throw new InvalidDataException("Mesh has no bind pose");
        return new ReadOnlySpan<Matrix4x4>((void*)data, n).ToArray();
    }

    private void Remember(Renderer part)
    {
        if (part && replaced.Add(part.GetInstanceID()))
            original.Add((part, part.forceRenderingOff));
    }

    public int Layer => source.gameObject.layer;
    public bool Replaces(Renderer part) => replaced.Contains(part.GetInstanceID());

    public void Animate(bool localCamera, Selections settings)
    {
        // The game controls visibility, including the local view, cutscenes and death.
        bool visible = source.enabled && source.gameObject.activeInHierarchy &&
                       (hiding || !source.forceRenderingOff) && source.shadowCastingMode != ShadowCastingMode.ShadowsOnly;
        if (!visible && !localCamera)
        {
            if (hiding) Restore();
            return;
        }
        foreach (var link in links) link.To.rotation = link.From.rotation * link.Offset;
        dstHip.position = srcHip.position;
        foreach (var arm in arms) arm.Adjust();
        // Items stay on the game's skeleton. Only reach for the original wrists
        // during a hold. A free arm should retain its animated elbow bend.
        bool active = armAnimator && armAnimator.isActiveAndEnabled;
        var held = HandPose.Held(active && armAnimator.GetBool("HoldingSingle"),
            active && armAnimator.GetBool("HoldingDouble"));
        leftReach.Solve(leftHand.Advance(held.Left));
        rightReach.Solve(rightHand.Advance(held.Right));
        leftHand.Apply();
        rightHand.Apply();
        foreach (var leg in legs) leg.Solve();
        springs?.Animate(dstHip.position, Time.deltaTime, !hiding);
        face.Animate(settings);
        if (localCamera && !reported) CheckMovement();
        if (hiding) return;
        // Capture the original flags at the point of suppression, including after a respawn.
        for (int i = 0; i < original.Count; i++)
        {
            var renderer = original[i].Part;
            if (renderer) original[i] = (renderer, renderer.forceRenderingOff);
        }
        anchor.SetActive(true);
        hiding = true;
        foreach (var state in original) if (state.Part) state.Part.forceRenderingOff = true;
    }

    // One sample per local avatar, measured relative to the hip so turns don't count as walking.
    private void CheckMovement()
    {
        var from = Quaternion.Inverse(srcHip.rotation) * sourceThigh.rotation;
        var to = Quaternion.Inverse(dstHip.rotation) * avatarThigh.rotation;
        var origin = anchor.transform.position;
        if (!sampling)
        {
            sampling = true;
            sampleOrigin = origin;
            initialSource = from;
            initialAvatar = to;
            return;
        }
        sourceSwing = Mathf.Max(sourceSwing, Quaternion.Angle(initialSource, from));
        avatarSwing = Mathf.Max(avatarSwing, Quaternion.Angle(initialAvatar, to));
        if ((origin - sampleOrigin).sqrMagnitude < 4f) return;
        reported = true;
        Plugin.Logger.LogInfo($"Local thigh motion over 2m: game={sourceSwing:F1} deg, VRM={avatarSwing:F1} deg");
    }

    private void Restore()
    {
        if (anchor) anchor.SetActive(false);
        foreach (var state in original) if (state.Part) state.Part.forceRenderingOff = state.Suppressed;
        hiding = false;
    }

    public void Dispose()
    {
        try { if (hiding) Restore(); }
        finally { if (anchor) Object.Destroy(anchor); }
    }

    private readonly struct Arm(Transform shoulder, Transform elbow, Transform wrist,
        Transform opposite, Transform hip, float clearance)
    {
        public void Adjust()
        {
            var span = shoulder.position - opposite.position;
            var outward = span.normalized;
            var down = (hip.position - (shoulder.position + opposite.position) * .5f).normalized;
            var upper = (elbow.position - shoulder.position).normalized;
            var lower = (wrist.position - elbow.position).normalized;
            float drop = Mathf.Clamp01(Vector3.Dot(upper, down));
            // Avoid adding splay to lifted arms or moving a hand reaching forward.
            float weight = drop * drop * Mathf.Clamp01(Vector3.Dot(lower, down));
            float offset = Mathf.Min(clearance, Mathf.Max(0, .58f - Vector3.Dot(upper, outward))) * weight;
            if (offset <= .0001f) return;
            var handRotation = wrist.rotation;
            shoulder.rotation = Quaternion.FromToRotation(upper, upper + outward * offset) * shoulder.rotation;
            wrist.rotation = handRotation;
        }
    }

    private readonly struct Limb(Transform start, Transform middle, Transform end, Transform goal)
    {
        public void Solve(float weight = 1f)
        {
            if (weight < .001f) return;
            var a = start.position;
            var ab = middle.position - a;
            var bc = end.position - middle.position;
            var desired = Vector3.Lerp(end.position, goal.position, weight) - a;
            float len = desired.magnitude;
            float upper = ab.magnitude, lower = bc.magnitude;
            if (len < 0.0001f || upper < 0.0001f || lower < 0.0001f) return;
            var heading = desired / len;
            float reach = Mathf.Clamp(len, Mathf.Abs(upper - lower) + 0.00001f, upper + lower);
            var bend = ab - Vector3.Dot(ab, heading) * heading;
            var tipRotation = end.rotation;
            if (bend.sqrMagnitude > 1e-8f)
            {
                float along = (reach * reach + upper * upper - lower * lower) / (2 * reach);
                var elbow = heading * along + bend.normalized * Mathf.Sqrt(Mathf.Max(0, upper * upper - along * along));
                start.rotation = Quaternion.FromToRotation(ab, elbow) * start.rotation;
                middle.rotation = Quaternion.FromToRotation(end.position - middle.position,
                    a + heading * reach - middle.position) * middle.rotation;
            }
            else start.rotation = Quaternion.FromToRotation(end.position - a, heading) * start.rotation;
            end.rotation = tipRotation;
        }
    }
}
