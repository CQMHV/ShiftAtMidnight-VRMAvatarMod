// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.Json.Serialization;

namespace ShiftAtMidnight.VRMAvatarMod.Models;

public enum ViewMode { First, Rear, Front }

public sealed class CameraSettings
{
    public const float DefaultDistance = 2.8f;
    private float distance = DefaultDistance, shoulder, height;
    private ViewMode mode;

    public float Distance { get => distance; set => distance = Math.Clamp(value, 1.2f, 5f); }
    public float Shoulder { get => shoulder; set => shoulder = Math.Clamp(value, -.8f, .8f); }
    public float Height { get => height; set => height = Math.Clamp(value, -.6f, .8f); }
    public bool Remember { get; set; }
    [JsonIgnore]
    public ViewMode Mode { get => mode; set => mode = Enum.IsDefined(value) ? value : ViewMode.First; }
    public ViewMode SavedMode { get; set; }

    public void Cycle() => Mode = Mode switch
    {
        ViewMode.First => ViewMode.Rear,
        ViewMode.Rear => ViewMode.Front,
        _ => ViewMode.First
    };

    public void Reset()
    {
        Distance = DefaultDistance;
        Shoulder = Height = 0;
    }

    // Contract immediately at walls. Ease out to avoid snapping at door frames.
    internal static float Clearance(float current, float limit, float seconds) =>
        current <= 0 || limit <= current ? limit : current + (limit - current) * (1 - MathF.Exp(-10 * seconds));

    internal static float Pitch(float look, bool front) => Math.Clamp(front ? 8f : look, -55f, 65f);
}
