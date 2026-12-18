// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.Json;

namespace ShiftAtMidnight.VRMAvatarMod.Models;

// An empty choice means the original game appearance. An absent per-player
// entry has a separate meaning: use the observer's global setting.
public sealed class Selections
{
    public string Mine { get; set; } = "";
    public string Pet { get; set; } = "";
    public string ForestRake { get; set; } = "";
    public string BabyDoll { get; set; } = "";
    public string Mutant { get; set; } = "";
    public string Rat { get; set; } = "";
    public string RatDeath { get; set; } = Creature.FollowLiving;
    public string Cockroach { get; set; } = "";
    public string RoachDeath { get; set; } = Creature.FollowLiving;
    public string DefaultPet { get; set; } = "";
    public Dictionary<ulong, string> PetOverrides { get; set; } = new();
    public string Default { get; set; } = "";
    public Dictionary<ulong, string> Players { get; set; } = new();
    public bool Share { get; set; } = true;
    public bool AutoBlink { get; set; } = true;
    public bool LipSync { get; set; } = true;
    public CameraSettings Camera { get; set; } = new();

    public string Unmatched(Func<string, bool> available) =>
        ModelChecks.IsModelId(Default) && available(Default) ? Default : "";

    public string Resolve(ulong peer, string announced, Func<string, bool> available)
    {
        if (peer == 0 || !ModelChecks.IsModelId(announced)) return "";
        if (available(announced)) return announced;
        var choice = Players.TryGetValue(peer, out var personal) ? personal : Default;
        return ModelChecks.IsModelId(choice) && available(choice) ? choice : "";
    }

    public string ResolvePet(ulong peer, string announced, Func<string, bool> available)
    {
        if (peer != 0 && ModelChecks.IsModelId(announced))
        {
            if (available(announced)) return announced;
            if (PetOverrides.TryGetValue(peer, out var choice) && (choice == "" || available(choice)))
                return choice;
        }
        return ModelChecks.IsModelId(DefaultPet) && available(DefaultPet) ? DefaultPet : "";
    }

    private void Validate()
    {
        Camera ??= new CameraSettings();
        static bool Choice(string value) => value == "" || ModelChecks.IsModelId(value);
        if ((RatDeath != Creature.FollowLiving && !Choice(RatDeath)) ||
            (RoachDeath != Creature.FollowLiving && !Choice(RoachDeath)) ||
            !Choice(ForestRake) || !Choice(BabyDoll) || !Choice(Mutant) ||
            !Choice(Rat) || !Choice(Cockroach) || !Choice(Mine) || !Choice(Pet) || !Choice(Default) ||
            Players == null ||
            Players.Any(p => p.Key == 0 || !Choice(p.Value)) || !Choice(DefaultPet) || PetOverrides == null ||
            PetOverrides.Any(p => p.Key == 0 || !Choice(p.Value)))
            throw new InvalidDataException("Invalid appearance preferences");
    }

    public static Selections Load(string path)
    {
        if (!File.Exists(path)) return new Selections();
        var data = JsonSerializer.Deserialize<Selections>(File.ReadAllText(path))
                   ?? throw new InvalidDataException("Empty preferences");
        data.Validate();
        if (data.Camera.Remember) data.Camera.Mode = data.Camera.SavedMode;
        return data;
    }

    public void Save(string path)
    {
        Validate();
        Camera.SavedMode = Camera.Remember ? Camera.Mode : ViewMode.First;
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
