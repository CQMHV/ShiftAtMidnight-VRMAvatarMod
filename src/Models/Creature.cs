// SPDX-License-Identifier: AGPL-3.0-only
namespace ShiftAtMidnight.VRMAvatarMod.Models;

internal enum CreatureForm { GroundRat, Cockroach, FirstPerson, ThirdPerson, Thrown }

internal static class Creature
{
    // Only the animated body of a known hierarchy can be replaced.
    public static CreatureForm? Identify(string animator, string parent, string root) =>
        (animator, parent, root) switch
        {
            ("Rat_prefab", "GFXHolder", "Rat" or "Rat(Clone)") => CreatureForm.GroundRat,
            ("Rat_prefab", "GFXHolder", "ThrownRat" or "ThrownRat(Clone)") => CreatureForm.Thrown,
            ("giant_cockroach", "GFXHolder", "Cockroach" or "Cockroach(Clone)") => CreatureForm.Cockroach,
            ("Rat_prefab", "Rat", "SwayObjectHolders") => CreatureForm.FirstPerson,
            ("Rat", "RatParent", "OBJECTS") => CreatureForm.ThirdPerson,
            _ => null
        };

    public static float Interval(float squaredDistance) =>
        squaredDistance >= 144 ? .1f : squaredDistance >= 36 ? .05f : 0;
}
