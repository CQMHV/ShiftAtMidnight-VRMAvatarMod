// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime;
using HarmonyLib;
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
    private string lastError = "";
    private string creatureError;
    public string LastError => lastError.Length > 0 ? lastError : creatureError ?? "";
    public readonly HashSet<string> Failed = new();
    private readonly Dictionary<int, AvatarView> views = new();
    private readonly Dictionary<int, MonsterView> monsters = new();
    private readonly Dictionary<int, double> monsterRetry = new();
    internal MonsterChoices DisplayedMonsters { get; private set; } = new("", "", "");
    private bool MonstersSelected => DisplayedMonsters != new MonsterChoices("", "", "");
    private readonly Dictionary<int, PetView> pets = new();
    private readonly Dictionary<int, CreatureView> creatures = new();
    private readonly Dictionary<uint, RatBodyView> bodies = new();
    internal string DisplayedDeath { get; private set; } = Creature.FollowLiving;
    private double nextCreatures;
    private string bodyModel = "";
    private string roachPrintModel = "";
    private readonly RoachSpills spills = new();
    internal string DisplayedRoachDeath { get; private set; } = Creature.FollowLiving;
    private CreatureChoices choices = CreatureChoices.Original;
    internal CreatureChoices DisplayedCreatures => choices;
    private readonly FeatureGuard petGuard = new();
    private readonly List<(Pet Pet, int? Slot, uint Id)> livePets = new();
    private uint localPetId;
    private readonly List<(uint Id, string Field, string Label)> petNames = new();
    private string lastPetStatus;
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
        try { Prefs = Selections.Load(Plugin.Preferences); }
        catch (Exception e)
        {
            validConfig = false;
            Prefs = new Selections();
            Report("Preferences could not be loaded. Original file preserved.", e);
        }
        try { wardrobe = new UI.Wardrobe(this); }
        catch (Exception e) { Report("Wardrobe initialization", e); }
        Refresh();
        spawnSession = this;
        try
        {
            spawnHook.Patch(AccessTools.Method(typeof(Fusion.NetworkRunner), "InvokeSpawnedCallback",
                new[] { typeof(Fusion.NetworkObject) }), postfix: new HarmonyMethod(typeof(Session), nameof(OnSpawned)));
        }
        catch (Exception e) { Report("Model spawn callback", e); }
    }

    public void Refresh()
    {
        if (scan != null) return;
        scan = Task.Run(() => Catalog.Scan(Plugin.Models));
    }

    public void Changed()
    {
        nextCreatures = 0;
        next = 0;
        if (!validConfig) return;
        try { Prefs.Save(Plugin.Preferences); }
        catch (Exception e) { Report("Preferences could not be saved", e); }
    }

    internal void Report(string what, Exception error)
    {
        lastError = what + " · " + error.GetBaseException().Message;
        if (errors.Add(LastError)) Plugin.Logger.LogError(what + "\n" + error);
    }

    public void Update()
    {
        try { spills.BeforeGrowth(); }
        catch (Exception error) { Report("Cockroach decal growth", error); }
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
                if (validConfig) lastError = "";
                foreach (var issue in Library.Issues) Plugin.Logger.LogWarning(issue);
                Plugin.Logger.LogInfo($"Found {Library.Models.Count} local avatar(s)");
                next = 0;
            }
            catch (Exception e) { Report("Scan failed", e); }
            scan = null;
        }
    }

    private bool includeStowed;

    private void RefreshBindings()
    {
        if (RatDrops.Changed || Now >= next || reading.Values.Any(x => x.IsCompleted))
        {
            next = Now + 0.65;
            livePets.Clear();
            includeStowed = true;
            localPetId = 0;
            petGuard.Run(DiscoverPets, PetFailed);
            RatDrops.Prune();
            lobby.Run(UpdateLobby, LobbyFailed);
            players.Run(Reconcile, PlayersFailed);
        }
        if (Now >= nextCreatures && (MonstersSelected || assets.ContainsKey(choices.Rat) || assets.ContainsKey(choices.Cockroach)))
        {
            nextCreatures = Now + .16;
            try { DiscoverCreatures(); }
            catch (Exception e) { Report("Creature discovery", e); }
        }
    }

    private bool Available(string modelId) => Library.Has(modelId) && !Failed.Contains(modelId);

    // Keep Steam-specific references outside player discovery and its caller.
    private void UpdateLobby() => Sync.Tick(SteamRoom.Current(), Prefs, Available, Now, localPetId, RatDrops.Remains);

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
        foreach (var id in assets.Where(pair => !pair.Value.IsUsable).Select(pair => pair.Key).ToArray())
        {
            Plugin.Logger.LogWarning($"Reloading invalidated VRM assets for {id}");
            foreach (var key in views.Keys.Where(k => views[k].ModelId == id).ToArray()) Remove(key);
            foreach (var pair in monsters)
                if (DisplayedMonsters.For(pair.Value.Kind) == id) RemoveMonster(pair.Key);
            foreach (var key in pets.Keys.Where(k => pets[k].ModelId == id).ToArray()) RemovePet(key);
            foreach (var key in bodies.Keys.Where(k => bodies[k].ModelId == id).ToArray()) RemoveBody(key);
            foreach (var key in creatures.Keys.Where(k => creatures[k].ModelId == id).ToArray()) RemoveCreature(key);
            foreach (var key in bindingErrors.Keys.Where(k => bindingErrors[k] == id).ToArray()) bindingErrors.Remove(key);
            if (id == roachPrintModel || id == choices.Cockroach) spills.Clear();
            assets[id].Dispose();
            assets.Remove(id);
        }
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
                if (views.TryGetValue(id, out var active) && active.ModelId == wanted && active.Alive)
                {
                    keep.Add(id);
                    continue;
                }
                var shared = Acquire(wanted);
                if (shared == null)
                {
                    if (active != null && active.Alive && reading.ContainsKey(wanted)) keep.Add(id);
                    continue;
                }
                if (active != null) Remove(id);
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
        petGuard.Run(() => ReconcilePets(needed), PetFailed);
        // Keep selected assets ready across pickup, throw and respawn transitions.
        var current = Sync.Creatures(Prefs, Available);
        var wantedMonsters = Sync.Monsters(Prefs, Available);
        DisplayedDeath = Sync.DeathChoice(Prefs, Available);
        DisplayedRoachDeath = Sync.DeathChoice(Prefs, Available, true);
        string printId = RoachPrint.Model(DisplayedRoachDeath, current.Cockroach);
        string bodyId = DisplayedDeath == Creature.FollowLiving ? current.Rat : DisplayedDeath;
        // Only preload in a playable scene, never while waiting in the title menu.
        bool inScene = live.Count > 0 || livePets.Count > 0;
        if (inScene)
            foreach (var id in new[] { current.Rat, current.Cockroach, bodyId, printId })
                if (Available(id) && needed.Add(id)) Acquire(id);
        // Pin resources still on screen until the replacement has finished loading.
        foreach (var view in views.Values) needed.Add(view.ModelId);
        foreach (var view in pets.Values) needed.Add(view.ModelId);
        string Visible(string previous, string wanted)
        {
            if (!inScene) return wanted;
            string id = ModelTransition.Visible(previous, wanted,
                assets.ContainsKey(previous) && reading.ContainsKey(wanted));
            if (id.Length > 0 && assets.ContainsKey(id)) needed.Add(id);
            return id;
        }
        string PrepareMonster(string previous, string wanted)
        {
            if (!inScene) return "";
            if (Available(wanted) && needed.Add(wanted)) Acquire(wanted);
            return Visible(previous, wanted);
        }
        var readyMonsters = new MonsterChoices(
            PrepareMonster(DisplayedMonsters.Mutant, MonsterView.Query == null ? "" : wantedMonsters.Mutant),
            PrepareMonster(DisplayedMonsters.ForestRake, wantedMonsters.ForestRake),
            PrepareMonster(DisplayedMonsters.BabyDoll, wantedMonsters.BabyDoll));
        if (DisplayedMonsters != readyMonsters)
        {
            foreach (var (id, view) in monsters)
                if (DisplayedMonsters.For(view.Kind) != readyMonsters.For(view.Kind)) RemoveMonster(id);
            DisplayedMonsters = readyMonsters;
            monsterRetry.Clear();
            nextCreatures = 0;
        }
        var ready = new CreatureChoices(Visible(choices.Rat, current.Rat), Visible(choices.Cockroach, current.Cockroach));
        if (choices != ready)
        {
            foreach (int key in creatures.Keys.Where(k => creatures[k].ModelId != ready.For(creatures[k].Form)).ToArray())
                RemoveCreature(key);
            nextCreatures = 0;
        }
        choices = ready;
        bodyModel = Visible(bodyModel, bodyId);
        roachPrintModel = Visible(roachPrintModel, printId);
        try { spills.Update(inScene ? assets.GetValueOrDefault(roachPrintModel) : null, assets.GetValueOrDefault(choices.Cockroach)); }
        catch (Exception error) { Report("Cockroach decal", error); }
        try { ReconcileBodies(bodyModel); }
        catch (Exception error)
        {
            foreach (uint key in bodies.Keys.ToArray()) RemoveBody(key);
            Report("Rat remains", error);
        }
        foreach (int key in creatures.Keys.Where(k => !needed.Contains(creatures[k].ModelId)).ToArray())
            RemoveCreature(key);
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

    private void PetFailed(Exception error)
    {
        livePets.Clear();
        ClearPets();
        Report("Pet binding", error);
    }

    private void DiscoverPets()
    {
        petNames.Clear();
        foreach (var obj in Object.FindObjectsByType(Il2CppType.Of<Pet>(), FindObjectsSortMode.None))
        {
            var pet = obj.Cast<Pet>();
            if (!pet || !pet.isActiveAndEnabled || !pet.anim) continue;
            var network = pet.Object;
            bool valid = network && network.IsValid;
            int? slot = valid && network.InputAuthority.IsRealPlayer ? network.InputAuthority.PlayerId : null;
            livePets.Add((pet, slot, valid ? network.Id.Raw : 0));
            if (!slot.HasValue)
            {
                var label = pet.petNameText;
                petNames.Add((valid ? network.Id.Raw : 0, pet.petName, label ? label.text : null));
            }
        }
        if (petNames.Count > 0)
            localPetId = Networking.Sync.MatchPet(petNames, PlayerPrefs.GetString("PetName", ""));
    }

    private void ReconcilePets(HashSet<string> needed)
    {
        if (livePets.Count == 0) lastPetStatus = null;
        else
        {
            var routes = livePets.OrderBy(p => p.Id).Select(p => $"{p.Id}={Sync.PetRoute(p.Slot, p.Id)}");
            string status = $"Pet links: fields={petNames.Count(p => !string.IsNullOrWhiteSpace(p.Field))}, " +
                $"labels={petNames.Count(p => !string.IsNullOrWhiteSpace(p.Label))}, local={localPetId}, " +
                string.Join(", ", routes);
            if (status != lastPetStatus) Plugin.Logger.LogInfo(status);
            lastPetStatus = status;
        }
        var live = new HashSet<int>();
        foreach (var (pet, slot, networkId) in livePets)
        {
            string wanted = Sync.PetModel(slot, networkId, Prefs, Available);
            if (!Sync.Connected && livePets.Count > 1 &&
                !(slot.HasValue ? pet.HasInputAuthority : networkId != 0 && networkId == localPetId))
                wanted = Prefs.ResolvePet(0, "", Available);
            if (wanted.Length == 0) continue;
            int id = pet.GetInstanceID();
            live.Add(id);
            needed.Add(wanted);
            if (pets.TryGetValue(id, out var existing) && existing.ModelId == wanted && existing.Alive) continue;
            var shared = Acquire(wanted);
            if (shared == null)
            {
                if (!reading.ContainsKey(wanted)) RemovePet(id);
                continue;
            }
            if (existing != null) RemovePet(id);
            try
            {
                pets.Add(id, new PetView(pet, shared, wanted));
                Plugin.Logger.LogInfo("Applied local pet model " + wanted);
            }
            catch (Exception e) when (!FeatureGuard.MissingBinding(e)) { Report("Pet model", e); }
        }
        foreach (int id in pets.Keys.Where(id => !live.Contains(id)).ToArray()) RemovePet(id);
    }

    private void RemovePet(int id)
    {
        if (!pets.Remove(id, out var pet)) return;
        try { pet.Dispose(); }
        catch (Exception e) { Report("Restore pet", e); }
    }

    private void ClearPets()
    {
        foreach (int id in pets.Keys.ToArray()) RemovePet(id);
    }

    internal bool ReplacesCreature(Renderer renderer) =>
        creatures.TryGetValue(renderer.GetInstanceID(), out var view) && view.Replacing;

    internal static float RatHeight(GameObject root)
    {
        if (!root || !Creature.IsRat(root.name)) return 0;
        var child = root.transform.Find("GFXHolder/Rat_prefab/rat_exp15");
        var skin = child ? child.GetComponent<SkinnedMeshRenderer>() : null;
        if (!skin) return 0;
        if (spawnSession != null && spawnSession.creatures.TryGetValue(skin.GetInstanceID(), out var view) &&
            view.Height > 0) return view.Height;
        // A host can select the original live rat and a custom death model.
        var size = skin.bounds.size;
        return Creature.Height(CreatureForm.GroundRat, size.x, size.y, size.z);
    }

    private void ReconcileBodies(string wanted)
    {
        var keep = new HashSet<uint>();
        if (assets.TryGetValue(wanted, out var model) && (RatDrops.Remains.Any() || Sync.HostRemains.Count > 0))
        {
            foreach (var obj in Object.FindObjectsByType(Il2CppType.Of<Trash>(), FindObjectsSortMode.None))
            {
                var trash = obj.Cast<Trash>();
                if (!trash || !Creature.IsRemains(trash.gameObject.name)) continue;
                var item = trash.Object;
                if (!item || !item.IsValid) continue;
                uint id = item.Id.Raw;
                if (!RatDrops.TryHeight(item, out float height) &&
                    !(Sync.Guest && Sync.HostRemains.TryGetValue(id, out height))) continue;
                if (bodies.TryGetValue(id, out var view))
                {
                    if (view.ModelId == wanted) { keep.Add(id); continue; }
                    RemoveBody(id);
                }
                var child = item.transform.Find("GFXHolder/Flesh");
                var mesh = child ? child.GetComponent<MeshRenderer>() : null;
                if (!mesh || !mesh.enabled || mesh.forceRenderingOff || !mesh.gameObject.activeInHierarchy) continue;
                bodies.Add(id, new RatBodyView(item, mesh, model, wanted, height));
                keep.Add(id);
            }
        }
        foreach (uint id in bodies.Keys.Where(id => !keep.Contains(id)).ToArray()) RemoveBody(id);
    }

    private void RemoveBody(uint id)
    {
        if (!bodies.Remove(id, out var body)) return;
        try { body.Dispose(); }
        catch (Exception e) { Report("Restore rat remains", e); }
    }

    private readonly Harmony spawnHook = new(ModInfo.Id + ".modelspawn");
    private static Session spawnSession;

    // Fusion invokes this on both the spawning peer and peers receiving the object.
    // Claim the renderer now, but wait for LateUpdate to read the animated skeleton.
    private static void OnSpawned(Fusion.NetworkObject __0)
    {
        var session = spawnSession;
        if (session == null) return;
        try
        {
            if (!__0) return;
            if (Creature.SpawnedForm(__0.gameObject.name) is not { } form)
            {
                if (session.MonstersSelected) session.nextCreatures = 0;
                if (RoachPrint.IsSpill(__0.gameObject.name)) session.next = 0;
                else if (__0.GetComponent<PlayerManager>() || __0.GetComponent<Pet>())
                    session.next = session.nextCreatures = 0;
                return;
            }
            string wanted = session.choices.For(form);
            if (!session.assets.TryGetValue(wanted, out var model)) return;
            var root = __0.transform;
            var node = root.Find("GFXHolder/" + Creature.Node(form));
            if (!node || !session.BindCreature(node, root, form, model, wanted))
                session.nextCreatures = 0;
        }
        catch (Exception e) { session.Report("Model spawn", e); }
    }

    private bool BindCreature(Transform node, Transform root, CreatureForm form, ModelAssets model, string wanted)
    {
        var child = node.Find(form == CreatureForm.Cockroach ? "giant_cockroach" : "rat_exp15");
        if (!child || (!Creature.Held(form) && !child.gameObject.activeInHierarchy)) return false;
        var skin = child.GetComponent<SkinnedMeshRenderer>();
        if (!skin || !skin.sharedMesh || creatures.ContainsKey(skin.GetInstanceID())) return false;
        var pivot = Creature.Held(form) ? node : root;
        creatures.Add(skin.GetInstanceID(), new CreatureView(skin, pivot, form, model, wanted));
        Plugin.Logger.LogDebug($"Applied {wanted} to {form}");
        return true;
    }

    private void DiscoverCreatures()
    {
        // VRM instances have no Animator. Avoid scanning their many skins.
        var animators = includeStowed
            ? Object.FindObjectsByType(Il2CppType.Of<Animator>(), FindObjectsInactive.Include, FindObjectsSortMode.None)
            : Object.FindObjectsByType(Il2CppType.Of<Animator>(), FindObjectsSortMode.None);
        includeStowed = false;
        foreach (var item in animators)
        {
            try
            {
                if (!item) continue;
                string name = item.name;
                if (MonstersSelected && name is ("The Rake 1" or "Baby Doll"))
                {
                    BindMonster(item.Cast<Animator>());
                    continue;
                }
                if (name is not ("Rat_prefab" or "Rat" or "giant_cockroach")) continue;
                var node = item.Cast<Animator>().transform;
                var parent = node.parent;
                if (!parent || !parent.parent) continue;
                var root = parent.parent;
                if (Creature.Identify(name, parent.name, root.name) is not { } form) continue;
                string wanted = choices.For(form);
                if (!assets.TryGetValue(wanted, out var model)) continue;
                // Binding only records the source. The rig is built once visible.
                BindCreature(node, root, form, model, wanted);
            }
            catch (Exception e) { Report("Creature model", e); }
        }
    }

    private void RemoveCreature(int id)
    {
        if (!creatures.Remove(id, out var creature)) return;
        try { creature.Dispose(); }
        catch (Exception e) { Report("Restore creature", e); }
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
            if (!shared.IsUsable)
            {
                shared.Dispose();
                throw new InvalidDataException("VRM assets incomplete after creation");
            }
            assets.Add(modelId, shared);
            nextCreatures = 0;
            return shared;
        }
        catch (Exception e)
        {
            Failed.Add(modelId);
            Report("Model " + modelId, e);
            return null;
        }
    }

    private void RemoveMonster(int id)
    {
        if (monsters.Remove(id, out var view)) view.Dispose();
    }

    private void BindMonster(Animator animator)
    {
        int id = animator.GetInstanceID();
        if (monsters.ContainsKey(id) || !animator.gameObject.activeInHierarchy ||
            monsterRetry.GetValueOrDefault(id) > Now || Mathf.Abs(animator.transform.lossyScale.y) <= 0) return;
        var parent = animator.transform.parent;
        if (!parent) return;
        Behaviour owner = null;
        MonsterKind? kind;
        if (animator.name == "Baby Doll")
        {
            owner = animator.GetComponentInParent<BabyDoll>();
            if (!owner) return;
            kind = MonsterKind.BabyDoll;
        }
        else if (parent.name == "RakeMoveHandler") kind = MonsterKind.ForestRake;
        else
        {
            owner = animator.GetComponentInParent<CustomerKillingEntity>();
            if (!owner) return;
            kind = MonsterView.RakeKind(owner);
        }
        if (kind == null || !assets.TryGetValue(DisplayedMonsters.For(kind.Value), out var model)) return;
        if (owner && !owner.isActiveAndEnabled) return;
        var body = animator.transform.Find(kind == MonsterKind.BabyDoll ? "mesh_002" : "Body");
        if (!body || !body.gameObject.activeInHierarchy) return;
        var skin = body.GetComponent<SkinnedMeshRenderer>();
        if (!skin || !skin.enabled || skin.forceRenderingOff || !skin.sharedMesh) return;
        var hit = owner ? (kind == MonsterKind.BabyDoll ? owner.Cast<BabyDoll>().hittable : owner.GetComponent<Hittable>()) : null;
        if (hit && hit.die) return;
        try
        {
            monsters.Add(id, new MonsterView(animator, owner, kind.Value, model, skin, hit));
            monsterRetry.Remove(id);
        }
        catch
        {
            monsterRetry[id] = Now + 5;
            throw;
        }
    }

    public void Animate()
    {
        // Include network spawns and inventory changes from this frame's Update.
        try { RefreshBindings(); }
        catch (Exception e) { Report("Model refresh", e); }
        try { spills.Resize(); }
        catch (Exception error) { Report("Cockroach decal size", error); }
        int? local = null;
        if (!cameraFailed)
        {
            try { local = camera.Prepare(this, wardrobe?.IsOpen == true, wardrobe?.OwnsCameraLocks == true); }
            catch (Exception e)
            {
                cameraFailed = true;
                Report("Third-person camera", e);
                try { camera.Dispose(); }
                catch (Exception cleanup) { Report("Restore camera", cleanup); }
            }
        }
        try { wardrobe?.FinishFrame(); }
        catch (Exception e)
        {
            Report("Restore wardrobe input", e);
            CloseWardrobe();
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
        foreach (var pair in pets)
        {
            try
            {
                if (pair.Value.Alive) pair.Value.Animate(Prefs);
                else stale.Add(pair.Key);
            }
            catch (Exception e)
            {
                Report("Pet animation", e);
                stale.Add(pair.Key);
            }
        }
        foreach (int id in stale) RemovePet(id);
        stale.Clear();
        foreach (var (id, view) in monsters)
        {
            try
            {
                if (!view.Animate(Prefs)) RemoveMonster(id);
            }
            catch (Exception error)
            {
                RemoveMonster(id);
                monsterRetry[id] = Now + 5;
                Report("Monster animation", error);
            }
        }
        if (bodies.Count > 0)
        {
            foreach (var (id, body) in bodies)
            {
                try { if (!body.Animate(id, Time.deltaTime)) RemoveBody(id); }
                catch (Exception e) { Report("Rat remains animation", e); RemoveBody(id); }
            }
        }
        creatureError = null;
        if (creatures.Count == 0) return;
        var main = Camera.main;
        var eye = main ? main.transform.position : Vector3.zero;
        float dt = Time.deltaTime;
        foreach (var pair in creatures)
        {
            try
            {
                if (!pair.Value.Animate(Prefs, choices, camera, eye, dt)) stale.Add(pair.Key);
                else if (pair.Value.Error is { } reason)
                {
                    creatureError ??= reason;
                    if (errors.Add(reason)) Plugin.Logger.LogError("Creature: " + reason);
                }
            }
            catch (Exception e)
            {
                Report("Creature animation", e);
                stale.Add(pair.Key);
            }
        }
        foreach (int id in stale) RemoveCreature(id);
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
        foreach (var id in monsters.Keys.ToArray()) RemoveMonster(id);
        monsterRetry.Clear();
        spills.Clear();
        creatureError = null;
        foreach (uint id in bodies.Keys.ToArray()) RemoveBody(id);
        foreach (int id in creatures.Keys.ToArray()) RemoveCreature(id);
        ClearPets();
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
        spawnSession = null;
        try { spawnHook.UnpatchSelf(); }
        catch (Exception e) { Report("Remove model spawn callback", e); }
        try { camera.Dispose(); }
        catch (Exception e) { Report("Restore camera", e); }
        CloseWardrobe();
        DiscardReads();
        ClearViews();
        Sync.Leave();
    }

    internal AvatarView LocalView(int id) => views.TryGetValue(id, out var view) && view.Alive ? view : null;
}
