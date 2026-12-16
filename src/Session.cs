// SPDX-License-Identifier: AGPL-3.0-only
using System.Globalization;
using Il2CppInterop.Runtime;
using ShiftAtMidnight.VRMAvatarMod.Models;
using ShiftAtMidnight.VRMAvatarMod.Networking;
using ShiftAtMidnight.VRMAvatarMod.Rendering;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShiftAtMidnight.VRMAvatarMod;

internal sealed class Peer(ulong id, string label, string announced, string shown)
{
    public readonly ulong Id = id;
    public readonly string Label = label;
    public readonly string Announced = announced;
    public readonly string Shown = shown;
}

internal sealed class Session : IDisposable
{
    public Selections Prefs { get; }
    public Catalog Library { get; private set; } = new();
    public List<Peer> Peers { get; private set; } = new();
    public Sync Sync { get; } = new();
    private readonly FeatureGuard lobby = new();
    private readonly FeatureGuard players = new();
    public bool LobbyDisabled => lobby.Disabled;
    public bool PlayersDisabled => players.Disabled;
    public bool Scanning => scan != null;
    public int Unresolved { get; private set; }
    private readonly Dictionary<int, string> bindingErrors = new();
    public string LastError { get; private set; } = "";
    public readonly HashSet<string> Failed = new();
    private readonly Dictionary<int, AvatarView> views = new();
    private readonly Dictionary<string, ModelAssets> assets = new();
    private readonly Dictionary<string, Task<Model>> reading = new();
    private readonly HashSet<string> errors = new();
    private readonly List<int> stale = new();
    private Task<Catalog> scan;
    private int lastUnmatched = -1;
    private double next;
    private readonly bool validConfig = true;
    private UI.Wardrobe wardrobe;
    private readonly ThirdPersonCamera camera = new();
    private bool cameraFailed;
    private static double Now => Time.realtimeSinceStartup;

    public Session()
    {
        bool zh = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
        try { Prefs = Selections.Load(Plugin.Preferences, zh); }
        catch (Exception e)
        {
            validConfig = false;
            Prefs = new Selections { Language = zh ? "zh" : "en" };
            Report("Preferences could not be loaded. Original file preserved.", e);
        }
        try { wardrobe = new UI.Wardrobe(this); }
        catch (Exception e) { Report("Wardrobe initialization", e); }
        Refresh();
    }

    public void Refresh()
    {
        if (scan != null) return;
        scan = Task.Run(() => Catalog.Scan(Plugin.Models));
    }

    public void Changed()
    {
        next = 0;
        if (!validConfig) return;
        try { Prefs.Save(Plugin.Preferences); }
        catch (Exception e) { Report("Preferences could not be saved", e); }
    }

    internal void Report(string what, Exception error)
    {
        LastError = what + " · " + error.GetBaseException().Message;
        if (errors.Add(LastError)) Plugin.Logger.LogError(what + "\n" + error);
    }

    public void Update()
    {
        try { wardrobe?.Update(); }
        catch (Exception e)
        {
            Report("Wardrobe", e);
            CloseWardrobe();
        }
        if (scan is { IsCompleted: true })
        {
            try
            {
                Library = scan.GetAwaiter().GetResult();
                // A replacement file may intentionally keep its model ID.
                ClearViews();
                DiscardReads();
                Failed.Clear();
                if (validConfig) LastError = "";
                foreach (var issue in Library.Issues) Plugin.Logger.LogWarning(issue);
                Plugin.Logger.LogInfo($"Found {Library.Models.Count} local avatar(s)");
                next = 0;
            }
            catch (Exception e) { Report("Scan failed", e); }
            scan = null;
        }
        if (Now >= next || reading.Values.Any(x => x.IsCompleted))
        {
            next = Now + 0.65;
            lobby.Run(UpdateLobby, LobbyFailed);
            players.Run(Reconcile, PlayersFailed);
        }
    }

    private bool Available(string modelId) => Library.Has(modelId) && !Failed.Contains(modelId);

    // Keep Steam-specific references outside player discovery and its caller.
    private void UpdateLobby() => Sync.Tick(SteamRoom.Current(), Prefs, Available, Now);

    private void LobbyFailed(Exception error)
    {
        Sync.Leave();
        Report(LobbyDisabled ? "[Compatibility] Lobby sync disabled until restart" : "Lobby unavailable", error);
    }

    private void PlayersFailed(Exception error)
    {
        Report(PlayersDisabled ? "[Compatibility] Player binding disabled until restart" : "Player update", error);
        ClearViews();
        DiscardReads();
    }

    private void Reconcile()
    {
        var needed = new HashSet<string>();
        var keep = new HashSet<int>();
        var peers = new List<Peer>();
        var live = new HashSet<int>();
        Unresolved = 0;
        var players = Object.FindObjectsByType(Il2CppType.Of<PlayerManager>(), FindObjectsSortMode.None);
        foreach (var item in players)
        {
            try
            {
                var manager = item.Cast<PlayerManager>();
                if (!manager || !PlayerManager.IsNetworkBehaviourValid(manager)) continue;
                var third = manager.thirdPersonMan;
                if (!third || !third.bodyAnim) continue;
                int id = manager.GetInstanceID();
                live.Add(id);
                string wanted;
                if (manager.HasInputAuthority)
                {
                    wanted = Available(Prefs.Mine) ? Prefs.Mine : "";
                }
                else
                {
                    int slot = manager.Object.InputAuthority.PlayerId;
                    if (!Sync.TryMember(slot, out var steamId) ||
                        !Sync.Remote.TryGetValue(steamId, out var announced))
                    {
                        Unresolved++;
                        wanted = Prefs.Unmatched(Available);
                    }
                    else
                    {
                        wanted = Prefs.Resolve(steamId, announced, Available);
                        peers.Add(new Peer(steamId, manager.playerName ?? "", announced, wanted));
                    }
                }
                if (bindingErrors.TryGetValue(id, out var failed) && failed == wanted) continue;
                bindingErrors.Remove(id);
                if (wanted.Length == 0) continue;
                needed.Add(wanted);
                if (views.TryGetValue(id, out var active))
                {
                    if (active.ModelId == wanted && active.Alive) { keep.Add(id); continue; }
                    Remove(id);
                }
                var shared = Acquire(wanted);
                if (shared == null) continue;
                try { views.Add(id, new AvatarView(manager, third, shared, wanted)); }
                catch
                {
                    bindingErrors[id] = wanted;
                    throw;
                }
                keep.Add(id);
                Plugin.Logger.LogInfo("Applied local model " + wanted);
            }
            catch (Exception e) when (!FeatureGuard.MissingBinding(e)) { Report("Avatar binding", e); }
        }
        foreach (var id in bindingErrors.Keys.Where(k => !live.Contains(k)).ToArray()) bindingErrors.Remove(id);
        if (Peers.Count != peers.Count || lastUnmatched != Unresolved)
        {
            Plugin.Logger.LogInfo($"Avatar links: matched {peers.Count}, unmatched {Unresolved}");
            lastUnmatched = Unresolved;
        }
        Peers = peers.OrderBy(p => p.Id).ToList();
        foreach (var id in views.Keys.Where(k => !keep.Contains(k)).ToArray()) Remove(id);
        foreach (var modelId in assets.Keys.Where(k => !needed.Contains(k)).ToArray())
        {
            assets[modelId].Dispose();
            assets.Remove(modelId);
        }
        foreach (var modelId in reading.Keys.Where(k => !needed.Contains(k) && reading[k].IsCompleted).ToArray())
        {
            _ = reading[modelId].Exception;
            reading.Remove(modelId);
        }
    }

    private ModelAssets Acquire(string modelId)
    {
        if (assets.TryGetValue(modelId, out var shared)) return shared;
        if (!reading.TryGetValue(modelId, out var task))
        {
            var entry = Library.Find(modelId);
            reading.Add(modelId, Task.Run(entry.Load));
            return null;
        }
        if (!task.IsCompleted) return null;
        reading.Remove(modelId);
        try
        {
            shared = new ModelAssets(task.GetAwaiter().GetResult());
            assets.Add(modelId, shared);
            return shared;
        }
        catch (Exception e)
        {
            Failed.Add(modelId);
            Report("Model " + modelId, e);
            return null;
        }
    }

    public void Animate()
    {
        int? local = null;
        if (!cameraFailed)
        {
            try { local = camera.Prepare(this, wardrobe?.IsOpen == true); }
            catch (Exception e)
            {
                cameraFailed = true;
                Report("Third-person camera", e);
                try { camera.Dispose(); }
                catch (Exception cleanup) { Report("Restore camera", cleanup); }
            }
        }
        foreach (var pair in views)
        {
            try
            {
                if (pair.Value.Alive) pair.Value.Animate(pair.Key == local, Prefs);
                else stale.Add(pair.Key);
            }
            catch (Exception e)
            {
                bindingErrors[pair.Key] = pair.Value.ModelId;
                Report("Animation", e);
                stale.Add(pair.Key);
            }
        }
        foreach (int id in stale) Remove(id);
        stale.Clear();
    }

    private void Remove(int id)
    {
        if (!views.Remove(id, out var view)) return;
        try { view.Dispose(); }
        catch (Exception e) { Report("Restore player", e); }
    }

    private void ClearViews()
    {
        foreach (int id in views.Keys.ToArray()) Remove(id);
        foreach (var asset in assets.Values)
        {
            try { asset.Dispose(); }
            catch (Exception e) { Report("Release model", e); }
        }
        assets.Clear();
        Peers.Clear();
        bindingErrors.Clear();
    }

    private static void ObserveFailure(Task<Model> task) => _ = task.Exception;

    private void DiscardReads()
    {
        foreach (var task in reading.Values)
            _ = task.ContinueWith(ObserveFailure, TaskContinuationOptions.OnlyOnFaulted);
        reading.Clear();
    }

    private void CloseWardrobe()
    {
        var closing = wardrobe;
        wardrobe = null;
        try { closing?.Dispose(); }
        catch (Exception e) { Report("Restore wardrobe", e); }
    }

    public void Dispose()
    {
        try { camera.Dispose(); }
        catch (Exception e) { Report("Restore camera", e); }
        CloseWardrobe();
        DiscardReads();
        ClearViews();
        Sync.Leave();
    }

    internal AvatarView LocalView(int id) => views.TryGetValue(id, out var view) && view.Alive ? view : null;
}
