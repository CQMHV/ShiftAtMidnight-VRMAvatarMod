// SPDX-License-Identifier: AGPL-3.0-only
using ShiftAtMidnight.VRMAvatarMod.Models;
using ShiftAtMidnight.VRMAvatarMod.Networking;
using UnityEngine;
using Object = UnityEngine.Object;
using static ShiftAtMidnight.VRMAvatarMod.Models.BoneSlot;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

// Only CombatMod knows which instances of the shared prefab are transformed impostors.
internal sealed class MonsterView : IDisposable
{
    public static Func<Component, bool?> Query =>
        AppDomain.CurrentDomain.GetData("CQMHV.ShiftAtMidnight.IsMutant") as Func<Component, bool?>;

    // Parent first. The source's twist bones remain under the game's animator.
    private static readonly (BoneSlot Slot, string Name)[] mapping =
    {
        (Hips, "pelvis"), (Spine, "spine_01"), (Chest, "spine_02"), (UpperChest, "spine_03"),
        (Neck, "neck_01"), (Head, "head"),
        (LeftShoulder, "clavicle_l"), (LeftArm, "upperarm_l"), (LeftForeArm, "lowerarm_l"), (LeftHand, "hand_l"),
        (RightShoulder, "clavicle_r"), (RightArm, "upperarm_r"), (RightForeArm, "lowerarm_r"), (RightHand, "hand_r"),
        (LeftUpLeg, "thigh_l"), (LeftLeg, "calf_l"), (LeftFoot, "foot_l"), (LeftToes, "ball_l"),
        (RightUpLeg, "thigh_r"), (RightLeg, "calf_r"), (RightFoot, "foot_r"), (RightToes, "ball_r")
    };

    public MonsterKind Kind { get; }
    private readonly Behaviour enemy;
    private readonly bool ambient;
    private readonly float scaleRatio;
    private readonly Hittable hit;
    private readonly SkinnedMeshRenderer skin;
    private readonly Animator animator;
    private readonly AnimatorCullingMode culling;
    private readonly GameObject anchor;
    private readonly FacePlayer face = new(null);
    private readonly SpringPlayer springs;
    private readonly List<(Transform From, Transform To, Quaternion Offset, bool Position)> links = new();
    private bool shown;

    public static MonsterKind? RakeKind(Component entity)
    {
        var query = Query;
        if (query == null) return MonsterKind.ForestRake;
        return query(entity) switch { true => MonsterKind.Mutant, false => MonsterKind.ForestRake, null => null };
    }

    public MonsterView(Animator animator, Behaviour enemy, MonsterKind kind, ModelAssets model,
        SkinnedMeshRenderer skin, Hittable hit)
    {
        Kind = kind;
        this.enemy = enemy;
        this.animator = animator;
        ambient = !enemy;
        this.hit = hit;
        this.skin = skin;
        var body = animator.transform;
        var mesh = skin.transform;
        float originalScale = Mathf.Abs(body.lossyScale.y);
        if (!(originalScale > 0)) throw new InvalidDataException("Invalid monster scale");
        culling = animator.cullingMode;
        anchor = new GameObject(ModInfo.Title + " " + kind);
        anchor.SetActive(false);
        try
        {
            var root = anchor.transform;
            root.SetPositionAndRotation(body.position, body.rotation);
            var (nodes, target) = model.Instantiate(root, mesh.gameObject.layer, face);
            Dictionary<BoneSlot, Matrix4x4> rest;
            Dictionary<BoneSlot, Transform> driven;
            if (kind == MonsterKind.BabyDoll)
                AvatarView.ReadPlayerBones(body, mesh, skin, target, out rest, out driven, doll: true);
            else
            {
                var source = skin.bones;
                var bind = AvatarView.ReadBindPose(skin.sharedMesh, source.Length);
                var indices = new Dictionary<string, int>();
                for (int i = 0; i < source.Length; i++)
                    if (source[i]) indices[source[i].name] = i;
                rest = new();
                driven = new();
                foreach (var (slot, name) in mapping)
                {
                    if (!target.ContainsKey(slot)) continue;
                    int index = indices[slot == Chest && !target.ContainsKey(UpperChest) ? "spine_03" : name];
                    rest[slot] = bind[index].inverse;
                    driven[slot] = source[index];
                }
            }
            // Match standing height from the bind pose, even if spawned mid-swing.
            float reference = (rest[Head].m13 - rest[LeftFoot].m13) * Mathf.Abs(body.lossyScale.y);
            float scale = reference / (target[Head].position - target[LeftFoot].position).magnitude;
            if (!float.IsFinite(scale) || scale <= 0) throw new InvalidDataException("Invalid monster rig height");
            scaleRatio = scale / originalScale;
            root.localScale = Vector3.one * scale;
            foreach (var (slot, _) in mapping)
            {
                if (!driven.TryGetValue(slot, out var from)) continue;
                var neutral = AvatarView.PlayerNeutral(root, target, rest, slot);
                // Track the long limbs at the actual elbows, wrists, knees and ankles.
                // Keep the VRM's own neck, face and torso proportions.
                bool position = slot is Hips or LeftForeArm or RightForeArm or LeftHand or RightHand
                    or LeftLeg or RightLeg or LeftFoot or RightFoot;
                links.Add((from, target[slot], Quaternion.Inverse(rest[slot].rotation) * neutral, position));
            }
            if (model.Springs is { Segments.Length: > 0 } rig)
                springs = new SpringPlayer(rig, nodes, scale);
        }
        catch { Object.Destroy(anchor); throw; }
    }

    public bool Animate(Selections prefs)
    {
        if (!skin || !animator || !skin.enabled || !skin.gameObject.activeInHierarchy ||
            (!shown && skin.forceRenderingOff)) return false;
        if (!ambient && (!enemy || !enemy.isActiveAndEnabled || (hit && hit.die) ||
            (Kind != MonsterKind.BabyDoll && RakeKind(enemy) != Kind))) return false;
        var body = animator.transform;
        anchor.transform.SetPositionAndRotation(body.position, body.rotation);
        anchor.transform.localScale = Vector3.one * (scaleRatio * Mathf.Abs(body.lossyScale.y));
        foreach (var link in links)
        {
            if (link.Position) link.To.position = link.From.position;
            link.To.rotation = link.From.rotation * link.Offset;
        }
        face.Animate(prefs, Time.deltaTime);
        springs?.Animate(links[0].To.position, Time.deltaTime, !shown);
        if (!shown)
        {
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anchor.SetActive(true);
            skin.forceRenderingOff = true;
            shown = true;
            Plugin.Logger.LogDebug($"Applied VRM to {Kind} ({animator.name})");
        }
        return true;
    }

    public void Dispose()
    {
        if (anchor) { anchor.SetActive(false); Object.Destroy(anchor); }
        if (!shown) return;
        if (skin) skin.forceRenderingOff = false;
        if (animator) animator.cullingMode = culling;
    }
}
