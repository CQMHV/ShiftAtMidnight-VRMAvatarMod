// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.Json;

namespace ShiftAtMidnight.VRMAvatarMod.Models;

// An empty choice means the original game appearance. An absent per-player
// entry has a separate meaning: use the observer's global setting.
public sealed class Selections
{
    public string Mine { get; set; } = "";
    public string Default { get; set; } = "";
    public Dictionary<ulong, string> Players { get; set; } = new();
    public string Language { get; set; } = "en";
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

    private void Validate()
    {
        Camera ??= new CameraSettings();
        static bool Choice(string value) => value == "" || ModelChecks.IsModelId(value);
        if (!Choice(Mine) || !Choice(Default) || Language is not ("en" or "zh") || Players == null ||
            Players.Any(p => p.Key == 0 || !Choice(p.Value)))
            throw new InvalidDataException("Invalid appearance preferences");
    }

    public static Selections Load(string path, bool chinese)
    {
        if (!File.Exists(path)) return new Selections { Language = chinese ? "zh" : "en" };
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
