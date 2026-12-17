// SPDX-License-Identifier: AGPL-3.0-only
using Fusion;
using HarmonyLib;
using ShiftAtMidnight.VRMAvatarMod.Models;
using ShiftAtMidnight.VRMAvatarMod.Networking;

namespace ShiftAtMidnight.VRMAvatarMod;

// FleshHead is shared by many prefabs. Record only the NetworkObject returned
// by the game's spawn inside an actual rat death or thrown-rat impact.
internal static class RatDrops
{
    private static readonly Harmony Hooks = new(ModInfo.Id + ".ratdrops");
    private static readonly Dictionary<uint, (NetworkObject Item, float Height)> live = new();
    internal static bool Changed { get; private set; }
    [ThreadStatic] private static float sourceHeight;

    internal static void Install()
    {
        try
        {
            var end = new HarmonyMethod(typeof(RatDrops), nameof(End));
            Hooks.Patch(AccessTools.Method(typeof(Hittable), nameof(Hittable.SpawnFlesh)),
                prefix: new HarmonyMethod(typeof(RatDrops), nameof(BeginDeath)), finalizer: end);
            Hooks.Patch(AccessTools.Method(typeof(ThrownObject), nameof(ThrownObject.Rpc_CMD_SpawnObj)),
                prefix: new HarmonyMethod(typeof(RatDrops), nameof(BeginThrow)), finalizer: end);
            Hooks.Patch(AccessTools.Method(typeof(FusionNetworkManager), nameof(FusionNetworkManager.SpawnItem)),
                postfix: new HarmonyMethod(typeof(RatDrops), nameof(Spawned)));
        }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning("Rat drop tracking unavailable: " + error.Message);
            Uninstall();
        }
    }

    internal static void Uninstall()
    {
        Hooks.UnpatchSelf();
        live.Clear();
        sourceHeight = 0;
    }

    private static void BeginDeath(Hittable __instance, out float __state) => Begin(__instance, out __state);
    private static void BeginThrow(ThrownObject __instance, out float __state) => Begin(__instance, out __state);

    private static void Begin(UnityEngine.Component source, out float state)
    {
        state = sourceHeight;
        sourceHeight = 0;
        try { if (source) sourceHeight = Session.RatHeight(source.gameObject); }
        catch (Exception error) { Plugin.Logger.LogWarning("Rat size: " + error.Message); }
    }

    private static void End(float __state) => sourceHeight = __state;

    private static void Spawned(NetworkObject __result)
    {
        if (sourceHeight <= 0) return;
        try
        {
            if (!__result || !__result.IsValid || !Creature.IsRemains(__result.gameObject.name)) return;
            uint id = __result.Id.Raw;
            if (id == 0) return;
            live[id] = (__result, sourceHeight);
            Changed = true;
            Plugin.Logger.LogDebug($"Tracked rat remains {id}, height {sourceHeight:F3}");
        }
        catch (Exception error) { Plugin.Logger.LogWarning(error.Message); }
    }

    internal static IEnumerable<RatRemains> Remains =>
        live.Select(pair => new RatRemains(pair.Key, pair.Value.Height));

    internal static void Prune()
    {
        foreach (var (id, (obj, _)) in live.ToArray())
            if (!obj || !obj.IsValid || obj.Id.Raw != id || !obj.gameObject.activeInHierarchy) live.Remove(id);
        Changed = false;
    }

    internal static bool TryHeight(NetworkObject obj, out float height)
    {
        bool found = live.TryGetValue(obj.Id.Raw, out var tracked) && tracked.Item == obj;
        height = tracked.Height;
        return found;
    }
}
