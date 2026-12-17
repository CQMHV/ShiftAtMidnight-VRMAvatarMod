// SPDX-License-Identifier: AGPL-3.0-only
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Photon.Voice.Fusion;
using ShiftAtMidnight.VRMAvatarMod.Models;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

internal readonly record struct FaceBinding(Preset Key, float Weight, bool Binary);

internal sealed class FacePlayer(PlayerManager player)
{
    private readonly FaceMotion motion = new();
    private readonly List<(SkinnedMeshRenderer Skin, FaceBinding[] Shapes, float[] Last)> targets = new();
    private readonly GameVoice voice = new();
    private bool mouth;

    public void Add(SkinnedMeshRenderer skin, FaceBinding[] shapes)
    {
        targets.Add((skin, shapes, new float[shapes.Length]));
        mouth |= shapes.Any(s => s.Key >= Preset.Aa);
    }

    public void Animate(Selections settings) => Animate(settings, Time.deltaTime);

    public void Animate(Selections settings, float dt)
    {
        if (targets.Count == 0) return;
        var sample = player && settings.LipSync && mouth ? voice.Read(player) : default;
        motion.Step(dt, settings.AutoBlink, sample);
        Apply(false);
    }

    public void CloseEyes() => Apply(true);

    private void Apply(bool closeEyes)
    {
        try
        {
            foreach (var (skin, shapes, last) in targets)
            {
                bool checkedMesh = false;
                for (int i = 0; i < shapes.Length; i++)
                {
                    var bind = shapes[i];
                    float amount = closeEyes ? (bind.Key is Preset.Blink or Preset.Left or Preset.Right ? 1 : 0)
                        : motion.Weight(bind.Key, bind.Binary);
                    float weight = amount * bind.Weight * 100;
                    if (last[i] == weight) continue;
                    if (!checkedMesh)
                    {
                        var mesh = skin ? skin.sharedMesh : null;
                        if (!mesh || mesh.blendShapeCount < shapes.Length) break;
                        checkedMesh = true;
                    }
                    skin.SetBlendShapeWeight(i, weight);
                    last[i] = weight;
                }
            }
        }
        catch (Exception e)
        {
            targets.Clear();
            Plugin.Logger.LogWarning($"Facial animation stopped: {e.Message}");
        }
    }
}

internal sealed class GameVoice
{
    private VoiceNetworkObject remote;
    private Photon.Voice.Unity.Speaker speaker;
    private AudioSource source;
    private Il2CppStructArray<float> spectrum;
    private float nextSearch, retry;
    private bool warned;

    public VoiceSample Read(PlayerManager player)
    {
        if (Time.unscaledTime < retry) return default;
        try
        {
            if (!player || !PlayerManager.IsNetworkBehaviourValid(player)) return default;
            if (player.HasInputAuthority)
            {
                var manager = FusionNetworkManager.Instance;
                var recorder = manager ? manager._voiceRecorder : null;
                if (!recorder || !recorder.TransmitEnabled || !recorder.IsCurrentlyTransmitting) return default;
                return VoiceSample.FromLevel(recorder.LevelMeter?.CurrentAvgAmp ?? 0);
            }
            return ReadRemote(player);
        }
        catch (Exception e)
        {
            remote = null;
            retry = Time.unscaledTime + 2;
            if (!warned) Plugin.Logger.LogWarning($"Game voice unavailable: {e.Message}");
            warned = true;
            return default;
        }
    }

    private VoiceSample ReadRemote(PlayerManager player)
    {
        var owner = player.Object.InputAuthority;
        bool Matches(VoiceNetworkObject item) => item && item.Object && item.Object.IsValid &&
            item.Runner == player.Runner && item.Object.InputAuthority == owner;
        if (!Matches(remote))
        {
            if (Time.unscaledTime < nextSearch) return default;
            nextSearch = Time.unscaledTime + 1;
            remote = null;
            foreach (var obj in Object.FindObjectsByType(Il2CppType.Of<VoiceNetworkObject>(), FindObjectsSortMode.None))
            {
                var candidate = obj.Cast<VoiceNetworkObject>();
                if (!Matches(candidate)) continue;
                remote = candidate;
                break;
            }
            if (!remote) return default;
        }

        var active = remote.SpeakerInUse;
        if (!active || !active.IsPlaying) return default;
        if (active != speaker || !source)
        {
            speaker = active;
            source = speaker.GetComponent<AudioSource>();
        }
        if (!source || source.mute || source.volume <= 0 || !source.isPlaying) return default;
        spectrum ??= new Il2CppStructArray<float>(512);
        source.GetSpectrumData(spectrum, 0, FFTWindow.Hanning);
        return VoiceSample.FromSpectrum(spectrum.AsSpan(), AudioSettings.outputSampleRate);
    }
}
