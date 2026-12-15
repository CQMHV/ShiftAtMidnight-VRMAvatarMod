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

public interface IRoom
{
    ulong Lobby { get; }
    ulong Self { get; }
    int LocalSlot { get; }
    IReadOnlyList<ulong> Members { get; }
    string Read(ulong member);
    void Write(string value);
}

public sealed class Sync
{
    private ulong lobby, local;
    private string published;
    private double retryAt;
    private Dictionary<ulong, string> remote = new();
    private readonly Dictionary<int, ulong> membersBySlot = new();
    public bool TryMember(int slot, out ulong member) =>
        membersBySlot.TryGetValue(slot, out member) && member != 0;

    public bool Connected => lobby != 0;
    public IReadOnlyDictionary<ulong, string> Remote => remote;

    public void Leave()
    {
        lobby = local = 0;
        published = null;
        remote.Clear();
        membersBySlot.Clear();
        retryAt = 0;
    }

    public void Tick(IRoom room, Selections prefs, Func<string, bool> available, double now)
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
        membersBySlot.Clear();
        int ownSlot = room.LocalSlot;
        foreach (var id in room.Members)
        {
            if (id == 0 || id == local) continue;
            snapshot[id] = "";
            var value = room.Read(id);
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
        }
        remote = snapshot;

        var wanted = prefs.Share && ownSlot >= 0
            ? ownSlot.ToString(CultureInfo.InvariantCulture) + ":" + Identity.Encode(prefs, available)
            : Identity.Original;
        var actual = room.Read(local);
        bool alreadyOriginal = wanted == Identity.Original && string.IsNullOrEmpty(actual);
        if (actual != wanted && !alreadyOriginal && (wanted != published || now >= retryAt))
        {
            room.Write(wanted);
            retryAt = now + 5;
        }
        published = wanted;
    }
}
