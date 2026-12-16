// SPDX-License-Identifier: AGPL-3.0-only
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

internal readonly record struct FaceBinding(Preset Key, float Weight, bool Binary);

internal sealed class FacePlayer
{
    private readonly FaceMotion motion = new();
    private readonly List<(SkinnedMeshRenderer Skin, FaceBinding[] Shapes, float[] Last)> targets = new();

    public void Add(SkinnedMeshRenderer skin, FaceBinding[] shapes)
    {
        targets.Add((skin, shapes, new float[shapes.Length]));
    }

    public void Animate(Selections settings)
    {
        if (targets.Count == 0) return;
        motion.Step(Time.deltaTime, settings.AutoBlink);
        try
        {
            foreach (var (skin, shapes, last) in targets)
            for (int i = 0; i < shapes.Length; i++)
            {
                var bind = shapes[i];
                float weight = motion.Weight(bind.Key, bind.Binary) * bind.Weight * 100;
                if (last[i] == weight) continue;
                skin.SetBlendShapeWeight(i, weight);
                last[i] = weight;
            }
        }
        catch (Exception e)
        {
            targets.Clear();
            Plugin.Logger.LogWarning($"Facial animation stopped: {e.Message}");
        }
    }
}
