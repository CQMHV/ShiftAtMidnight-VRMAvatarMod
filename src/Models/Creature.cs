// SPDX-License-Identifier: AGPL-3.0-only
namespace ShiftAtMidnight.VRMAvatarMod.Models;

internal enum CreatureForm { GroundRat, Cockroach, FirstPerson, ThirdPerson, Thrown }

internal static class Creature
{
    public const string FollowLiving = "~";

    public static CreatureForm? SpawnedForm(string name) => name switch
    {
        "Rat" or "Rat(Clone)" => CreatureForm.GroundRat,
        "ThrownRat" or "ThrownRat(Clone)" => CreatureForm.Thrown,
        "Cockroach" or "Cockroach(Clone)" => CreatureForm.Cockroach,
        _ => null
    };

    public static bool IsRat(string name) => SpawnedForm(name) is CreatureForm.GroundRat or CreatureForm.Thrown;
    public static bool Held(CreatureForm form) => form is CreatureForm.FirstPerson or CreatureForm.ThirdPerson;
    public static string Node(CreatureForm form) => form == CreatureForm.Cockroach ? "giant_cockroach" : "Rat_prefab";
    public static bool IsRemains(string name) => name is "FleshHead" or "FleshHead(Clone)";

    // Only the animated body of a known hierarchy can be replaced.
    public static CreatureForm? Identify(string animator, string parent, string root) =>
        (animator, parent, root) switch
        {
            (_, "GFXHolder", _) when SpawnedForm(root) is { } form && animator == Node(form) => form,
            ("Rat_prefab", "Rat", "SwayObjectHolders") => CreatureForm.FirstPerson,
            ("Rat", "RatParent", "OBJECTS") => CreatureForm.ThirdPerson,
            _ => null
        };

    public const float MinRatHeight = .14f;
    public const float MaxRatHeight = .42f;

    public static float Height(CreatureForm form, float x, float y, float z)
    {
        float extent = Math.Max(y, .65f * Math.Max(x, z));
        if (!float.IsFinite(extent) || extent <= 0) return 0;
        return form == CreatureForm.Cockroach ? Math.Clamp(extent, .07f, .22f) :
            Math.Clamp(extent, MinRatHeight, MaxRatHeight);
    }

    public static float Interval(float squaredDistance) =>
        squaredDistance >= 144 ? .1f : squaredDistance >= 36 ? .05f : 0;
}

// A pooled renderer may be active before its bounds and animation pose are valid.
internal sealed class CreatureReadiness
{
    private double? since;
    public bool Pending => since.HasValue;
    public string Error { get; private set; }

    public bool Retry(double now, string reason)
    {
        since ??= now;
        if (now - since.Value < .5) return true;
        Error = reason;
        return false;
    }

    public void Reset()
    {
        since = null;
        Error = null;
    }
}

internal static class ModelTransition
{
    public static string Visible(string current, string requested, bool loading) =>
        loading && requested.Length > 0 ? current : requested;
}
