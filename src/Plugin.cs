// SPDX-License-Identifier: AGPL-3.0-only
using BepInEx;
using BepInEx.Unity.IL2CPP;
using BepInEx.Logging;
using System.Reflection;
using UnityEngine;

namespace ShiftAtMidnight.VRMAvatarMod;

[BepInPlugin(ModInfo.Id, ModInfo.Title, ModInfo.Version)]
[BepInProcess("ShiftAtMidnight.exe")]
public sealed class Plugin : BasePlugin
{
    internal static ManualLogSource Logger { get; private set; }
    internal static string Models => Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location)!, "Models");
    internal static string Preferences => Path.Combine(Paths.ConfigPath, ModInfo.PreferencesFile);
    private Driver driver;

    public override void Load()
    {
        Logger = Log;
        Log.LogInfo(Compatibility.Describe(ModInfo.Version, () => UnityVersionField("version"),
            () => UnityVersionField("unityVersion"),
            () => typeof(Paths).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? typeof(Paths).Assembly.GetName().Version?.ToString()));
        driver = AddComponent<Driver>();
        Log.LogInfo($"{ModInfo.Title} ready. F5 cycles views. F8 opens the wardrobe.");
    }

    // A stripped Unity build may omit either getter. Probe only during startup.
    private static string UnityVersionField(string name) =>
        typeof(UnityEngine.Application).GetProperty(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as string;

    public override bool Unload()
    {
        if (driver) UnityEngine.Object.Destroy(driver);
        return true;
    }
}

public sealed class Driver(IntPtr ptr) : MonoBehaviour(ptr)
{
    private Session session;
    private bool stopped;

    private void Update()
    {
        if (stopped) return;
        try
        {
            session ??= new Session();
            session.Update();
        }
        catch (Exception error)
        {
            stopped = true;
            Plugin.Logger.LogError(error);
            OnDestroy();
        }
    }

    private void LateUpdate()
    {
        session?.Animate();
    }

    private void OnDestroy()
    {
        session?.Dispose();
        session = null;
    }
}
