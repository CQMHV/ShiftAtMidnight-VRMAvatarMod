// SPDX-License-Identifier: AGPL-3.0-only
namespace ShiftAtMidnight.VRMAvatarMod.Models;

internal enum Preset { Blink, Left, Right }
internal readonly record struct FaceShape(Preset Key, float Weight, bool Binary, float[] Positions, float[] Normals);
internal sealed class FaceMotion
{
    private readonly float[] weights = new float[3];
    private float untilBlink = Random.Shared.NextSingle() * 3 + .8f;
    private bool second;
    private const float BlinkDuration = .205f;

    public void Step(float seconds, bool autoBlink)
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
    }

    public float Weight(Preset key, bool binary)
    {
        float value = weights[(int)key];
        return binary ? (value > .5f ? 1 : 0) : value;
    }
}
