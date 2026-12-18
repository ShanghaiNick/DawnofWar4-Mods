using BepInEx;
using BepInEx.Unity.IL2CPP;

namespace Dow4Mods.Bench;

/// <summary>
/// The build bench. It changes nothing in the game: it loads and writes one line to the BepInEx log,
/// which proves that a plugin built from this repository loads on the installed game build.
/// </summary>
[BepInPlugin(Id, Name, Version)]
public sealed class BenchPlugin : BasePlugin
{
    public const string Id = "shanghainick.dow4mods.bench";
    public const string Name = "Dow4Mods Bench";
    public const string Version = "0.1.0";

    public override void Load()
    {
        Log.LogInfo($"[{Name}] {Version} loaded. This plugin changes nothing in the game.");
    }
}
