// SPDX-License-Identifier: AGPL-3.0-only
namespace ShiftAtMidnight.VRMAvatarMod.Models;

internal enum PrintSide { Front, Back }

internal static class RoachPrint
{
    // Mix the shared Fusion ID, not Unity's per-client instance ID. This also
    // keeps the game's random sequence untouched and survives a model rescan.
    public static PrintSide Side(uint id)
    {
        unchecked
        {
            id ^= id >> 16;
            id *= 0x7feb352dU;
            id ^= id >> 15;
            id *= 0x846ca68bU;
            id ^= id >> 16;
        }
        return id % 3 == 0 ? PrintSide.Front : PrintSide.Back;
    }

    public static bool IsSpill(string name) => name is "InsectBloodSpill" or "InsectBloodSpill(Clone)";
    public static string Model(string choice, string living) => choice == Creature.FollowLiving ? living : choice;

    // Spill.Start stores the sampled scale in decal units, not in the units
    // used by minScale/maxScale. Zero denotes a spill that has not started yet.
    public static bool TryMultiplier(float target, float min, float max, out float factor)
    {
        const float decalUnits = .6f;
        factor = 0;
        if (!float.IsFinite(target) || target <= 0 || !float.IsFinite(min) ||
            !float.IsFinite(max) || max <= min) return false;
        float fraction = (target / decalUnits - min) / (max - min);
        factor = 1 + 2 * Math.Clamp(fraction, 0, 1);
        return true;
    }

    public static float ProjectorLength(float live, float coverage, float scale, float multiplier) =>
        live * multiplier / (coverage * Math.Abs(scale));

    public static (float Width, float Length) Coverage(ReadOnlySpan<byte> pixels, int size)
    {
        if (size <= 0 || pixels.Length != (long)size * size * 4) throw new InvalidDataException("Invalid print size");
        int left = size, top = size, right = -1, bottom = -1;
        for (int y = 0; y < size; ++y)
            for (int x = 0; x < size; ++x)
            {
                if (pixels[4 * (y * size + x) + 3] == 0) continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
        if (right < left) throw new InvalidDataException("Empty roach print");
        return ((right - left + 1) / (float)size, (bottom - top + 1) / (float)size);
    }

    // The pipeline may write opaque alpha. Compare the same pose against black and
    // white so even white hair and black clothing keep their silhouette.
    public static int Cutout(Span<byte> black, ReadOnlySpan<byte> white)
    {
        if (black.Length != white.Length || black.Length % 4 != 0) throw new InvalidDataException("Invalid print size");
        int visible = 0;
        for (int i = 0; i < black.Length; i += 4)
        {
            int diff = 0;
            for (int c = 0; c < 3; c++) diff += Math.Max(0, white[i+c] - black[i+c]);
            int alpha = 255 - (diff + 1) / 3;
            if (alpha < 10) { black.Slice(i, 4).Clear(); continue; }
            for (int c = 0; c < 3; c++) black[i+c] = (byte)Math.Min(255, (black[i+c] * 255 + alpha / 2) / alpha);
            black[i+3] = (byte)alpha;
            visible++;
        }
        return visible;
    }
}
