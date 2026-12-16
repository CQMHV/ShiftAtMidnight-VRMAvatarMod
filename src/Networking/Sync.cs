// SPDX-License-Identifier: AGPL-3.0-only
using System.Globalization;
using ShiftAtMidnight.VRMAvatarMod.Models;

namespace ShiftAtMidnight.VRMAvatarMod.Networking;

public static class Identity
{
    public const string Original = "-";

    public static string Encode(Selections prefs, Func<string, bool> available) =>
        prefs.Share && ModelChecks.IsModelId(prefs.Mine) && available(prefs.Mine) ? prefs.Mine : Original;

    public static string Decode(string value) => ModelChecks.IsModelId(value) ? value : "";
}

internal readonly record struct CreatureChoices(string Rat, string Cockroach)
{
    public static readonly CreatureChoices Original = new("", "");
    public static CreatureChoices Local(Selections prefs, Func<string, bool> available)
    {
        string Valid(string id) => ModelChecks.IsModelId(id) && available(id) ? id : "";
        return new(Valid(prefs.Rat), Valid(prefs.Cockroach));
    }

    // A missing announcement (null) allows a personal choice. An explicit original ("") wins.
    public static string Encode(Selections prefs, Func<string, bool> available)
    {
        string Field(string id) => id == "" ? Identity.Original :
            ModelChecks.IsModelId(id) && available(id) ? id : "";
        return Field(prefs.Rat) + ":" + Field(prefs.Cockroach);
    }

    public static CreatureChoices Decode(string data)
    {
        if (string.IsNullOrEmpty(data) || data.Length > 193) return default;
        int split = data.IndexOf(':');
        if (split < 0 || split != data.LastIndexOf(':')) return default;
        static string Field(string id) => id == Identity.Original ? "" : ModelChecks.IsModelId(id) ? id : null;
        return new(Field(data[..split]), Field(data[(split + 1)..]));
    }

    public string For(CreatureForm form) => form == CreatureForm.Cockroach ? Cockroach : Rat;
}

public interface IRoom
{
    ulong Lobby { get; }
    ulong Self { get; }
    ulong Owner { get; }
    int LocalSlot { get; }
    IReadOnlyList<ulong> Members { get; }
    string Read(ulong member, string key);
    void Write(string key, string value);
}

public sealed class Sync
{
    public bool Guest { get; private set; }
    public bool IgnoreHost { get; private set; }
    public bool FollowingHost => Guest && !IgnoreHost;
    public void ToggleIgnoreHost() => IgnoreHost = Guest && !IgnoreHost;
    internal CreatureChoices HostCreatures { get; private set; }
    internal CreatureChoices Creatures(Selections prefs, Func<string, bool> available)
    {
        var personal = CreatureChoices.Local(prefs, available);
        if (!FollowingHost) return personal;
        string Resolve(string host, string mine) => host == "" || (host != null && available(host)) ? host : mine;
        return new(Resolve(HostCreatures.Rat, personal.Rat), Resolve(HostCreatures.Cockroach, personal.Cockroach));
    }

    private readonly Dictionary<uint, ulong> petOwners = new();
    private uint localPet;
    private int localSlot = -1;
    public static uint MatchPet(IEnumerable<(uint Id, string Field, string Label)> pets, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return 0;
        name = name.Trim();
        uint found = 0;
        foreach (var pet in pets)
        {
            // The networked nameplate may be populated without setting the local spawn field.
            if (pet.Label?.Trim() != name && pet.Field?.Trim() != name) continue;
            if (found != 0 || pet.Id == 0) return 0;
            found = pet.Id;
        }
        return found;
    }

    public string PetRoute(int? slot, uint id)
    {
        if (!Connected) return "offline";
        if (slot.HasValue)
        {
            if (slot.Value == localSlot) return "local-slot";
            return TryMember(slot.Value, out var member) && petIds.ContainsKey(member) ? "peer-slot" : "unknown-slot";
        }
        if (id == 0) return "pending-id";
        if (petOwners.TryGetValue(id, out var owner))
            return owner == 0 || id == localPet ? "conflict" : "peer-id";
        return id == localPet ? "local-id" : "unclaimed";
    }

    public string PetModel(int? slot, uint networkId, Selections prefs, Func<string, bool> available)
    {
        string mine = ModelChecks.IsModelId(prefs.Pet) && available(prefs.Pet) ? prefs.Pet : "";
        if (!Connected) return mine;
        ulong member;
        if (slot.HasValue)
        {
            if (slot.Value == localSlot) return mine;
            if (!TryMember(slot.Value, out member)) return prefs.ResolvePet(0, "", available);
        }
        else
        {
            petOwners.TryGetValue(networkId, out member);
            if (networkId != 0 && localPet == networkId)
                return petOwners.ContainsKey(networkId) ? prefs.ResolvePet(0, "", available) : mine;
        }
        if (member != 0 && petIds.TryGetValue(member, out var model))
            return model == "" ? "" : prefs.ResolvePet(member, model, available);
        return prefs.ResolvePet(0, "", available);
    }

    private ulong lobby, local;
    private readonly Dictionary<string, (string Value, double RetryAt)> published = new();
    private readonly Dictionary<ulong, string> petIds = new();
    public string PetId(ulong member) => petIds.TryGetValue(member, out var id) ? id : "";
    private Dictionary<ulong, string> remote = new();
    private readonly Dictionary<int, ulong> membersBySlot = new();
    public bool TryMember(int slot, out ulong member) =>
        membersBySlot.TryGetValue(slot, out member) && member != 0;

    public bool Connected => lobby != 0;
    public IReadOnlyDictionary<ulong, string> Remote => remote;

    public void Leave()
    {
        lobby = local = 0;
        Guest = IgnoreHost = false;
        HostCreatures = default;
        published.Clear();
        petIds.Clear();
        petOwners.Clear();
        localSlot = -1;
        localPet = 0;
        remote.Clear();
        membersBySlot.Clear();
    }

    public void Tick(IRoom room, Selections prefs, Func<string, bool> available, double now, uint petId = 0)
    {
        if (room == null || room.Lobby == 0 || room.Self == 0 || !room.Members.Contains(room.Self))
        {
            Leave();
            return;
        }
        if (lobby != room.Lobby || local != room.Self)
        {
            Leave();
            lobby = room.Lobby;
            local = room.Self;
        }
        var snapshot = new Dictionary<ulong, string>();
        petIds.Clear();
        petOwners.Clear();
        membersBySlot.Clear();
        int ownSlot = room.LocalSlot;
        localSlot = ownSlot;
        localPet = petId;
        var claims = new List<(int Slot, ulong Member, uint Pet)>();
        foreach (var id in room.Members)
        {
            if (id == 0 || id == local) continue;
            snapshot[id] = "";
            var value = room.Read(id, ModInfo.LobbyKey);
            if (string.IsNullOrEmpty(value) || value.Length > 107) continue;
            int colon = value.IndexOf(':');
            if (colon < 1 || !int.TryParse(value.AsSpan(0, colon), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int slot) || slot == ownSlot ||
                slot.ToString(CultureInfo.InvariantCulture).Length != colon) continue;
            var choice = value[(colon + 1)..];
            if (choice != Identity.Original && !ModelChecks.IsModelId(choice)) continue;
            snapshot[id] = Identity.Decode(choice);
            // A slot is a cosmetic routing hint. Never guess when claims conflict.
            if (!membersBySlot.TryAdd(slot, id)) membersBySlot[slot] = 0;
            var data = room.Read(id, ModInfo.PetKey);
            if (string.IsNullOrEmpty(data) || data.Length > 107) continue;
            int split = data.IndexOf(':');
            if (split < 1 || !uint.TryParse(data.AsSpan(0, split), NumberStyles.None,
                CultureInfo.InvariantCulture, out uint petNumber) ||
                petNumber.ToString(CultureInfo.InvariantCulture).Length != split) continue;
            string model = data[(split + 1)..];
            if (model != Identity.Original && !ModelChecks.IsModelId(model)) continue;
            petIds[id] = Identity.Decode(model);
            if (petNumber != 0) claims.Add((slot, id, petNumber));
        }
        foreach (var claim in claims)
        {
            if (!TryMember(claim.Slot, out var owner) || owner != claim.Member ||
                !petOwners.TryAdd(claim.Pet, owner)) petOwners[claim.Pet] = 0;
        }
        remote = snapshot;
        var host = room.Owner;
        Guest = host != local;
        if (!Guest) IgnoreHost = false;
        HostCreatures = Guest && host != 0 && room.Members.Contains(host)
            ? CreatureChoices.Decode(room.Read(host, ModInfo.CreatureKey))
            : default;
        Publish(room, ModInfo.CreatureKey, !Guest && prefs.Share
            ? CreatureChoices.Encode(prefs, available) : Identity.Original, now);

        var wanted = prefs.Share && ownSlot >= 0
            ? ownSlot.ToString(CultureInfo.InvariantCulture) + ":" + Identity.Encode(prefs, available)
            : Identity.Original;
        Publish(room, ModInfo.LobbyKey, wanted, now);
        var modelId = ModelChecks.IsModelId(prefs.Pet) && available(prefs.Pet) ? prefs.Pet : Identity.Original;
        var pet = prefs.Share && ownSlot >= 0
            ? petId.ToString(CultureInfo.InvariantCulture) + ":" + modelId : Identity.Original;
        Publish(room, ModInfo.PetKey, pet, now);
    }

    private void Publish(IRoom room, string key, string wanted, double now)
    {
        var actual = room.Read(local, key);
        bool alreadyOriginal = wanted == Identity.Original && string.IsNullOrEmpty(actual);
        published.TryGetValue(key, out var last);
        if (actual != wanted && !alreadyOriginal && (wanted != last.Value || now >= last.RetryAt))
        {
            room.Write(key, wanted);
            last.RetryAt = now + 5;
        }
        published[key] = (wanted, last.RetryAt);
    }
}
