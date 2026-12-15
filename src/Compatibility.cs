// SPDX-License-Identifier: AGPL-3.0-only
namespace ShiftAtMidnight.VRMAvatarMod;

internal static class Compatibility
{
    // Version strings are evidence for bug reports, never an allowlist.
    public static string Describe(string mod, Func<string> game, Func<string> unity, Func<string> loader) =>
        $"[Compatibility] Mod={mod} Game={Read(game)} Unity={Read(unity)} BepInEx={Read(loader)}";

    private static string Read(Func<string> read)
    {
        try
        {
            var value = read()?.Trim();
            return string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl) ? "unknown" : value;
        }
        catch (Exception) { return "unknown"; }
    }
}

// A missing managed binding cannot recover before restart. Temporary failures can.
internal sealed class FeatureGuard
{
    public bool Disabled { get; private set; }

    public static bool MissingBinding(Exception error)
    {
        for (var cause = error; cause != null; cause = cause.InnerException)
            if (cause is MissingMemberException or TypeLoadException or FileLoadException
                or FileNotFoundException or BadImageFormatException or DllNotFoundException) return true;
        return false;
    }

    public void Run(Action update, Action<Exception> failed)
    {
        if (Disabled) return;
        try { update(); }
        catch (Exception error)
        {
            Disabled = MissingBinding(error);
            failed(error);
        }
    }
}
