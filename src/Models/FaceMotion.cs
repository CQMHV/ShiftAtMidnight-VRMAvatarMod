// SPDX-License-Identifier: AGPL-3.0-only
namespace ShiftAtMidnight.VRMAvatarMod.Models;

internal enum Preset { Blink, Left, Right, Aa, Ih, Ou, Ee, Oh }
internal readonly record struct FaceShape(Preset Key, float Weight, bool Binary, float[] Positions, float[] Normals);
internal readonly record struct VoiceSample(float Level, Preset Vowel)
{
    public static VoiceSample FromLevel(float amplitude) =>
        new(float.IsFinite(amplitude) ? Math.Clamp((amplitude - .003f) * 12, 0, 1) : 0, Preset.Aa);

    // Approximate vowel colour using broad spectral bands, without recognizing speech.
    public static VoiceSample FromSpectrum(ReadOnlySpan<float> bins, int rate)
    {
        if (rate <= 0 || bins.Length == 0) return default;
        float low = 0, middle = 0, high = 0;
        for (int i = 1; i < bins.Length; i++)
        {
            float hz = i * (float)rate / (2 * bins.Length);
            if (hz < 90) continue;
            if (hz > 3400) break;
            float power = bins[i] * bins[i];
            if (hz < 450) low += power;
            else if (hz < 1300) middle += power;
            else high += power;
        }
        float energy = low + middle + high;
        if (!float.IsFinite(energy) || energy <= 0) return default;
        var vowel = high > energy * .14f ? (middle > low ? Preset.Ee : Preset.Ih)
            : low > energy * .85f ? Preset.Ou : middle > low * 1.5f ? Preset.Aa : Preset.Oh;
        return new VoiceSample(FromLevel(MathF.Sqrt(energy) * 2).Level, vowel);
    }
}

internal sealed class FaceMotion
{
    private readonly float[] weights = new float[8];
    private float untilBlink = Random.Shared.NextSingle() * 3 + .8f;
    private bool second;
    private const float BlinkDuration = .205f;

    public void Step(float seconds, bool autoBlink, VoiceSample voice)
    {
        float dt = Math.Clamp(seconds, 0, .1f);
        float closed = 0;
        if (autoBlink)
        {
            untilBlink -= dt;
            if (untilBlink <= -BlinkDuration)
            {
                second = !second && Random.Shared.NextSingle() < .12f;
                untilBlink = second ? .12f : 2.2f + Random.Shared.NextSingle() * 4;
            }
            if (untilBlink < 0)
            {
                float t = -untilBlink;
                float amount = Math.Min(1, Math.Min(t / .065f, (BlinkDuration - t) / .11f));
                closed = amount * amount * (3 - 2 * amount);
            }
        }
        weights[(int)Preset.Blink] = weights[(int)Preset.Left] = weights[(int)Preset.Right] = closed;
        float mix = 1 - MathF.Exp(-dt * (voice.Level > 0 ? 25 : 18));
        for (int i = (int)Preset.Aa; i <= (int)Preset.Oh; i++)
        {
            float target = i == (int)voice.Vowel ? voice.Level : 0;
            weights[i] += (target - weights[i]) * mix;
            if (weights[i] < .001f) weights[i] = 0;
        }
    }

    public float Weight(Preset key, bool binary)
    {
        float value = weights[(int)key];
        return binary ? (value > .5f ? 1 : 0) : value;
    }
}
