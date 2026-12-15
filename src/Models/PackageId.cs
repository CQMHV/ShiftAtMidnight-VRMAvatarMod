// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.Json;

namespace ShiftAtMidnight.VRMAvatarMod.Models;

// One optional sidecar per package directory. It never supplies a path to open.
internal static class PackageId
{
    public static string Read(string model)
    {
        string dir = Path.GetDirectoryName(Path.GetFullPath(model))!;
        var file = new FileInfo(Path.Combine(dir, "avatar.json"));
        if (!file.Exists) return null;
        if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length > 65536)
            throw new InvalidDataException("avatar.json must be a small local file");
        using var stream = file.OpenRead();
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 8 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String ||
            !ModelChecks.IsModelId(id.GetString()))
            throw new InvalidDataException("Invalid avatar.json id. Example: studio.name");
        if (root.TryGetProperty("model", out var name))
        {
            if (name.ValueKind != JsonValueKind.String || name.GetString() != Path.GetFileName(model))
                throw new InvalidDataException("avatar.json model must match the VRM filename in the same folder");
        }
        else if (Directory.EnumerateFiles(dir, "*.vrm").Take(2).Count() != 1)
            throw new InvalidDataException("Use one VRM file per avatar.json directory");
        return id.GetString();
    }
}
