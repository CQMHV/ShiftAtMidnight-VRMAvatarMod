// SPDX-License-Identifier: AGPL-3.0-only
using Steamworks;
using Il2CppInterop.Runtime;

namespace ShiftAtMidnight.VRMAvatarMod.Networking;

internal sealed class SteamRoom : IRoom
{
    private readonly CSteamID id;
    public ulong Lobby => id.m_SteamID;
    public ulong Self { get; }
    public ulong Owner => SteamMatchmaking.GetLobbyOwner(id).m_SteamID;
    public int LocalSlot
    {
        get
        {
            var client = ClientPlayer.Instance;
            var player = client ? client.playerMan : null;
            return player && PlayerManager.IsNetworkBehaviourValid(player) && player.HasInputAuthority
                ? player.Object.InputAuthority.PlayerId : -1;
        }
    }
    public IReadOnlyList<ulong> Members { get; }

    private SteamRoom(CSteamID lobby)
    {
        id = lobby;
        Self = SteamUser.GetSteamID().m_SteamID;
        int count = SteamMatchmaking.GetNumLobbyMembers(id);
        var members = new List<ulong>();
        for (int i = 0; i < count; i++)
            members.Add(SteamMatchmaking.GetLobbyMemberByIndex(id, i).m_SteamID);
        Members = members;
    }

    public static SteamRoom Current()
    {
        var platform = PlatformManager.Instance;
        if (!platform) return null;
        var steam = platform.TryCast<PlatformManager_Steam>();
        if (!steam || steam._currentLobby.m_SteamID == 0 || !SteamManager.Initialized) return null;
        return new SteamRoom(steam._currentLobby);
    }

    public string Read(ulong member, string key) =>
        SteamMatchmaking.GetLobbyMemberData(id, new CSteamID(member), key);

    public void Write(string key, string value) =>
        SteamMatchmaking.SetLobbyMemberData(id, key, value);
}
