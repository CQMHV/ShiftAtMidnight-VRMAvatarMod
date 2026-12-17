// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime;
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

internal sealed class RoachSpills
{
    private sealed class Binding(Spill spill, DecalProjector projector, Material original,
        uint networkId, Material print, Vector2 coverage)
    {
        public readonly uint NetworkId = networkId;
        public readonly Material Print = print;
        public readonly Vector2 Coverage = coverage;
        public readonly Spill Spill = spill;
        public readonly DecalProjector Projector = projector;
        public readonly Material Original = original;
        public Vector3 NativeSize = projector.size;
        public Vector3 AppliedSize;
        public bool Growing = true;
        public float LastTarget;
    }

    private readonly Dictionary<int, Binding> bound = new();
    private Vector2 footprint;
    private ModelAssets liveModel;
    private ModelAssets current;

    public void Update(ModelAssets model, ModelAssets living)
    {
        if (liveModel != living || current != model) Clear();
        current = model;
        if (model == null) return;
        liveModel = living;
        if (living != null && living.LiveFootprint.x > 0) footprint = living.LiveFootprint;
        var seen = new HashSet<int>();
        foreach (var obj in Object.FindObjectsByType(Il2CppType.Of<Spill>(), FindObjectsSortMode.None))
        {
            var spill = obj.Cast<Spill>();
            if (!spill || !RoachPrint.IsSpill(spill.gameObject.name)) continue;
            var projector = spill.decalProj;
            if (!projector || !projector.material) continue;
            var network = spill.Object;
            if (!network || !network.IsValid || network.Id.Raw == 0) continue;
            uint networkId = network.Id.Raw;
            int id = projector.GetInstanceID();
            seen.Add(id);
            if (bound.TryGetValue(id, out var existing))
            {
                if (existing.NetworkId == networkId && projector.material == existing.Print) continue;
                Restore(id);
            }
            if (footprint.x <= 0)
            {
                footprint = RoachFootprint.FromPrefab(living);
                if (footprint.x <= 0) return;
            }
            var original = projector.material;
            if (!original.HasProperty("Base_Map"))
                throw new InvalidDataException("InsectBloodSpill material has no Base_Map");
            var side = RoachPrint.Side(networkId);
            var (print, coverage) = model.RoachMaterial(original, side);
            if (!print) continue;
            bound[id] = new Binding(spill, projector, original, networkId, print, coverage);
            projector.material = print;
            Plugin.Logger.LogDebug($"Applied {side} cockroach print to decal {id} (network {networkId}), live footprint " +
                $"{footprint.x:F4} x {footprint.y:F4} m, coverage {coverage.x:F3} x {coverage.y:F3}");
        }
        foreach (var id in bound.Keys.Where(id => !seen.Contains(id)).ToArray()) Restore(id);
    }

    // GrowBlood reads the previous projector size between Update and LateUpdate.
    // Give it its own last value so the smaller VRM print cannot stall growth.
    public void BeforeGrowth()
    {
        foreach (var entry in bound.Values)
        {
            if (!entry.Growing || entry.LastTarget == 0 || !entry.Spill || entry.Spill.cleaned) continue;
            var projector = entry.Projector;
            if (projector && projector.material == entry.Print && projector.size == entry.AppliedSize)
                projector.size = entry.NativeSize;
        }
    }

    public void Resize()
    {
        foreach (var entry in bound.Values)
        {
            var spill = entry.Spill;
            var projector = entry.Projector;
            if (!spill || !projector || spill.cleaned || projector.material != entry.Print) continue;
            var coverage = entry.Coverage;
            var scale = projector.effectiveScale;
            if (!float.IsFinite(scale.x + scale.y) || Math.Abs(scale.x) < .0001f || Math.Abs(scale.y) < .0001f) continue;
            float target = spill.targScale;
            if (!RoachPrint.TryMultiplier(target, spill.minScale, spill.maxScale, out float factor)) continue;
            var size = projector.size;
            if (entry.Growing || size != entry.AppliedSize)
            {
                entry.NativeSize = size;
                // Same completion threshold as the game's GrowBlood coroutine.
                entry.Growing = size.x <= target - .01f;
            }
            float x = RoachPrint.ProjectorLength(footprint.x, coverage.x, scale.x, factor);
            float y = RoachPrint.ProjectorLength(footprint.y, coverage.y, scale.y, factor);
            entry.AppliedSize = new Vector3(x, y, size.z);
            if (size != entry.AppliedSize) projector.size = entry.AppliedSize;
            if (entry.LastTarget != target)
                Plugin.Logger.LogDebug($"Cockroach decal {projector.GetInstanceID()}: target {target:F4}, factor {factor:F3}, " +
                    $"visible {x * Math.Abs(scale.x) * coverage.x:F4} x {y * Math.Abs(scale.y) * coverage.y:F4} m");
            entry.LastTarget = target;
        }
    }

    private void Restore(int id)
    {
        if (!bound.Remove(id, out var entry)) return;
        if (entry.Projector && entry.Original && entry.Projector.material == entry.Print)
        {
            if (entry.LastTarget != 0 && entry.Projector.size == entry.AppliedSize)
                entry.Projector.size = entry.NativeSize;
            entry.Projector.material = entry.Original;
        }
    }

    public void Clear()
    {
        foreach (var id in bound.Keys.ToArray()) Restore(id);
        current = liveModel = null;
        footprint = default;
    }
}
