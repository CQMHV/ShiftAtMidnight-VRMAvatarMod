// SPDX-License-Identifier: AGPL-3.0-only
using System.Globalization;
using System.Buffers.Binary;
using ShiftAtMidnight.VRMAvatarMod.Models;

namespace ShiftAtMidnight.VRMAvatarMod.Networking;

// Fixed-size records keep 128 network IDs and exact world heights within the lobby field.
public readonly record struct RatRemains(uint Id, float Height)
{
    private const int Limit = 128;
    private const int Bytes = 8;
    private bool Valid => Id != 0 && Height is >= Creature.MinRatHeight and <= Creature.MaxRatHeight;

    internal static string Encode(IEnumerable<RatRemains> items)
    {
        if (items == null) return "";
        Span<byte> data = stackalloc byte[Limit * Bytes];
        int count = 0;
        foreach (var item in items.Where(x => x.Valid).DistinctBy(x => x.Id).OrderByDescending(x => x.Id).Take(Limit))
        {
            BinaryPrimitives.WriteUInt32LittleEndian(data[count..], item.Id);
            BinaryPrimitives.WriteSingleLittleEndian(data[(count + 4)..], item.Height);
            count += Bytes;
        }
        return Convert.ToBase64String(data[..count]);
    }

    internal static void Decode(ReadOnlySpan<char> text, Dictionary<uint, float> result)
    {
        Span<byte> data = stackalloc byte[Limit * Bytes];
        if (!Convert.TryFromBase64Chars(text, data, out int length) || length % Bytes != 0) return;
        for (int i = 0; i < length; i += Bytes)
        {
            var item = new RatRemains(BinaryPrimitives.ReadUInt32LittleEndian(data[i..]),
                BinaryPrimitives.ReadSingleLittleEndian(data[(i + 4)..]));
            if (item.Valid) result.TryAdd(item.Id, item.Height);
        }
    }
}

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

internal enum MonsterKind { Mutant, ForestRake, BabyDoll }

internal readonly record struct MonsterChoices(string Mutant, string ForestRake, string BabyDoll)
{
    public string For(MonsterKind kind) => kind switch
    {
        MonsterKind.Mutant => Mutant,
        MonsterKind.ForestRake => ForestRake,
        MonsterKind.BabyDoll => BabyDoll,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static MonsterChoices Local(Selections prefs) => new(prefs.Mutant, prefs.ForestRake, prefs.BabyDoll);

    public string Encode(Func<string, bool> available)
    {
        string Field(string id) => id == "" ? Identity.Original : available(id) ? id : "";
        return $"{Field(Mutant)}:{Field(ForestRake)}:{Field(BabyDoll)}";
    }

    public static MonsterChoices Decode(string data)
    {
        if (string.IsNullOrEmpty(data) || data.Length > 3 * 96 + 2) return default;
        var fields = data.Split(':');
        static string Field(string id) => id == Identity.Original ? "" : ModelChecks.IsModelId(id) ? id : null;
        return fields.Length == 3 ? new(Field(fields[0]), Field(fields[1]), Field(fields[2])) : default;
    }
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

    internal MonsterChoices HostMonsters { get; private set; }
    internal MonsterChoices Monsters(Selections prefs, Func<string, bool> available)
    {
        string Resolve(string host, string mine)
        {
            if (FollowingHost && (host == "" || host != null && available(host))) return host;
            return ModelChecks.IsModelId(mine) && available(mine) ? mine : "";
        }
        return new(Resolve(HostMonsters.Mutant, prefs.Mutant), Resolve(HostMonsters.ForestRake, prefs.ForestRake),
            Resolve(HostMonsters.BabyDoll, prefs.BabyDoll));
    }

    internal string HostDeath { get; private set; }
    internal string HostRoachDeath { get; private set; }
    internal readonly Dictionary<uint, float> HostRemains = new();
    internal string DeathChoice(Selections prefs, Func<string, bool> available, bool roach = false)
    {
        bool Valid(string id) => id is Creature.FollowLiving or "" || (ModelChecks.IsModelId(id) && available(id));
        string host = roach ? HostRoachDeath : HostDeath;
        string localChoice = roach ? prefs.RoachDeath : prefs.RatDeath;
        if (FollowingHost && Valid(host)) return host;
        return Valid(localChoice) ? localChoice : "";
    }

    private void SyncRemains(IRoom room, ulong host, Selections prefs, Func<string, bool> available,
        double now, IEnumerable<RatRemains> remains)
    {
        HostDeath = null;
        HostRemains.Clear();
        if (Guest && host != 0 && room.Members.Contains(host))
        {
            var message = room.Read(host, ModInfo.RemainsKey);
            int split = message?.IndexOf(':') ?? -1;
            if (split is >= 0 and <= 96 && message.Length <= 1600)
            {
                var field = message[..split];
                HostDeath = field == Identity.Original ? "" :
                    field == Creature.FollowLiving || ModelChecks.IsModelId(field) ? field : null;
                RatRemains.Decode(message.AsSpan(split + 1), HostRemains);
            }
        }
        string data = Identity.Original;
        if (!Guest && prefs.Share)
        {
            string field = prefs.RatDeath == "" ? Identity.Original :
                prefs.RatDeath == Creature.FollowLiving || available(prefs.RatDeath) ? prefs.RatDeath : "";
            data = field + ":" + RatRemains.Encode(remains);
        }
        Publish(room, ModInfo.RemainsKey, data, now);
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
        HostMonsters = default;
        HostRoachDeath = null;
        HostDeath = null;
        HostRemains.Clear();
        published.Clear();
        petIds.Clear();
        petOwners.Clear();
        localSlot = -1;
        localPet = 0;
        remote.Clear();
        membersBySlot.Clear();
    }

    public void Tick(IRoom room, Selections prefs, Func<string, bool> available, double now, uint petId = 0, IEnumerable<RatRemains> remains = null)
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

        HostMonsters = Guest && host != 0 && room.Members.Contains(host)
            ? MonsterChoices.Decode(room.Read(host, ModInfo.MonsterKey)) : default;
        Publish(room, ModInfo.MonsterKey, !Guest && prefs.Share
            ? MonsterChoices.Local(prefs).Encode(available) : Identity.Original, now);

        SyncRemains(room, host, prefs, available, now, remains);
        string death = Guest && host != 0 && room.Members.Contains(host)
            ? room.Read(host, ModInfo.RoachDeathKey) : null;
        HostRoachDeath = death == "original" ? "" :
            death == Creature.FollowLiving || ModelChecks.IsModelId(death) ? death : null;
        Publish(room, ModInfo.RoachDeathKey, !Guest && prefs.Share
            ? prefs.RoachDeath == "" ? "original" :
                prefs.RoachDeath == Creature.FollowLiving || available(prefs.RoachDeath) ? prefs.RoachDeath : ""
            : "", now);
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
