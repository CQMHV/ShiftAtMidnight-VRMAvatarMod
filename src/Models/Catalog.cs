// SPDX-License-Identifier: AGPL-3.0-only
using ShiftAtMidnight.VRMAvatarMod.Vrm;

namespace ShiftAtMidnight.VRMAvatarMod.Models;

public sealed class Entry
{
    public readonly string Path;
    public string ModelId => Info.Id;
    public readonly Details Info;

    internal Entry(string path)
    {
        Path = path;
        using var stream = Open();
        Info = VrmFile.ReadDetails(stream, PackageId.Read(path));
    }

    private FileStream Open() => new(Path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);

    public Model Load()
    {
        using var stream = Open();
        var model = VrmFile.Read(stream, PackageId.Read(Path));
        if (model.Info.Id != ModelId) throw new InvalidDataException("Model ID changed. Refresh the catalog.");
        return model;
    }
}

public sealed class Catalog
{
    private readonly Dictionary<string, Entry> lookup = new(StringComparer.Ordinal);
    public readonly List<Entry> Models = new();
    public readonly List<string> Issues = new();
    public readonly List<string> Conflicts = new();

    public Entry Find(string id) => id != null && lookup.TryGetValue(id, out var entry) ? entry : null;
    public bool Has(string id) => Find(id) != null;

    public static Catalog Scan(string folder)
    {
        var catalog = new Catalog();
        Directory.CreateDirectory(folder);
        var options = new EnumerationOptions
        {
            AttributesToSkip = FileAttributes.ReparsePoint,
            RecurseSubdirectories = true,
            IgnoreInaccessible = true
        };
        var entries = new List<Entry>();
        foreach (string path in Directory.EnumerateFiles(folder, "*.vrm", options).OrderBy(p => p, StringComparer.Ordinal))
        {
            try
            {
                entries.Add(new Entry(path));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or OverflowException or System.Text.Json.JsonException)
            {
                catalog.Issues.Add(Path.GetRelativePath(folder, path) + " — " + ex.Message);
            }
        }
        // Every copy of a duplicate ID is ambiguous, regardless of filename or version.
        foreach (var group in entries.GroupBy(item => item.ModelId, StringComparer.Ordinal))
        {
            if (group.Count() > 1)
            {
                var files = string.Join(", ", group.Select(e => Path.GetRelativePath(folder, e.Path)));
                catalog.Conflicts.Add(group.Key);
                catalog.Issues.Add($"Duplicate model ID {group.Key} — {files}");
                continue;
            }
            var entry = group.Single();
            catalog.lookup.Add(entry.ModelId, entry);
            catalog.Models.Add(entry);
        }
        catalog.Models.Sort((a, b) =>
        {
            int byName = StringComparer.OrdinalIgnoreCase.Compare(a.Info.Name, b.Info.Name);
            return byName != 0 ? byName : StringComparer.Ordinal.Compare(a.ModelId, b.ModelId);
        });
        return catalog;
    }
}
