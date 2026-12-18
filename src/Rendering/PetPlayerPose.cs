// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime;
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

// An isolated copy of the three player animation hierarchies. Never instantiate
// a player prefab, a network behaviour, a renderer, or an animation event.
internal sealed class PetPlayerPose : IDisposable
{
    private readonly GameObject root = new("Pet player animation");
    private readonly List<Animator> controllers = new();
    private readonly List<(Transform From, Transform To, Quaternion Offset, BoneSlot Slot)> links = new();
    private bool reported;
    private bool down;
    private float blend;

    internal static PetPlayerPose Create(Transform anchor, Dictionary<BoneSlot, Transform> bones)
    {
        foreach (var item in Object.FindObjectsByType(Il2CppType.Of<PlayerManager>(), FindObjectsSortMode.None))
        {
            var player = item.Cast<PlayerManager>();
            if (!player || !PlayerManager.IsNetworkBehaviourValid(player)) continue;
            var owner = player.thirdPersonMan;
            if (!owner || !owner.bodyAnim || !owner.legsAnim || !owner.armsAnim) continue;
            return new PetPlayerPose(owner, anchor, bones);
        }
        return null;
    }

    private PetPlayerPose(ThirdPersonManager owner, Transform anchor, Dictionary<BoneSlot, Transform> bones)
    {
        root.SetActive(false);
        try
        {
            var body = owner.bodyAnim.transform;
            var shell = body.Find("PlayerJumpsuit");
            var skin = shell ? shell.GetComponent<SkinnedMeshRenderer>() : null;
            if (!skin || !skin.sharedMesh) throw new InvalidDataException("Missing player skin for pet animation");
            AvatarView.ReadPlayerBones(body, shell, skin, bones, out var bind, out var source);
            var copies = new Dictionary<int, Transform> { [body.GetInstanceID()] = root.transform };
            Transform Copy(Transform original)
            {
                if (!original) throw new InvalidDataException("Unexpected player bone hierarchy");
                int key = original.GetInstanceID();
                if (copies.TryGetValue(key, out var existing)) return existing;
                var parent = Copy(original.parent);
                var node = new GameObject(original.name).transform;
                copies.Add(key, node);
                node.SetParent(parent, false);
                node.localScale = original.localScale;
                node.localPosition = original.localPosition;
                node.localRotation = original.localRotation;
                return node;
            }

            int Depth(BoneSlot key)
            {
                int depth = 0;
                for (var node = bones[key]; node && node != anchor; node = node.parent) depth++;
                return depth;
            }
            // Retarget from the same inverse bind matrices as AvatarView. Reset
            // unkeyed bones so a player's current item and posture cannot leak in.
            foreach (var slot in source.Keys.OrderBy(Depth))
            {
                var node = Copy(source[slot]);
                var rest = bind[slot];
                node.SetPositionAndRotation(new Vector3(rest.m03, rest.m13, rest.m23), rest.rotation);
                var neutral = AvatarView.PlayerNeutral(anchor, bones, bind, slot);
                links.Add((node, bones[slot], Quaternion.Inverse(rest.rotation) * neutral, slot));
            }
            foreach (var original in new[] { owner.bodyAnim, owner.legsAnim, owner.armsAnim })
            {
                var animator = Copy(original.transform).gameObject.AddComponent<Animator>();
                animator.fireEvents = false;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.runtimeAnimatorController = original.runtimeAnimatorController;
                controllers.Add(animator);
            }
            root.SetActive(true);
        }
        catch { Dispose(); throw; }
    }

    public bool Apply(Transform anchor, Transform targetHip, bool requested, float dt, float height, float floor)
    {
        if (requested != down)
        {
            down = requested;
            foreach (var animator in controllers) animator.SetBool("Downed", down);
        }
        blend = Mathf.MoveTowards(blend, down ? 1 : 0, dt / (down ? .18f : .55f));
        if (blend <= 0) return false;
        foreach (var link in links)
            link.To.rotation = Quaternion.Slerp(link.To.rotation,
                anchor.rotation * link.From.rotation * link.Offset, blend);
        // Player controller translations are relative to the player prefab. Keep the
        // pet over its rescue point and fit the rotated VRM skeleton to the ground.
        float lowest = float.PositiveInfinity;
        foreach (var link in links)
            lowest = Mathf.Min(lowest, PetGround.Support(link.Slot, link.To.position.y, height));
        float offset = PetGround.Offset(floor, lowest, blend);
        targetHip.position += Vector3.up * offset;
        if (!reported && blend >= 1)
        {
            reported = true;
            Plugin.Logger.LogInfo($"Pet downed pose: floor={floor:F3}, hip={targetHip.position.y:F3}, support={lowest + offset:F3}, height={height:F3}");
        }
        return true;
    }

    public void Dispose()
    {
        if (root) Object.Destroy(root);
    }
}
