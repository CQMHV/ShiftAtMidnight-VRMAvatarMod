// SPDX-License-Identifier: AGPL-3.0-only
namespace ShiftAtMidnight.VRMAvatarMod;

internal static partial class ModInfo
{
    public const string Id = "shiftatmidnight.vrmavatarmod";
    public const string Title = "ShiftAtMidnight-VRMAvatarMod";
    public const string PreferencesFile = Id + ".json";
    public const string LobbyKey = Id + ".model";
    public const string PetKey = Id + ".pet";
    public const string MonsterKey = Id + ".monsters";
    public const string CreatureKey = Id + ".creatures";
    public const string RemainsKey = Id + ".ratremains";
    public const string RoachDeathKey = Id + ".roachdeath";
    public const string ModelFolder = Title + "/Models";
    public static string ModelDirectory(string gameRoot) =>
        Path.Combine(gameRoot, ModelFolder.Replace('/', Path.DirectorySeparatorChar));
}
