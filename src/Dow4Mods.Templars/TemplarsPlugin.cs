using System;
using Assets.Code.ArmyPainter;
using Assets.Code.ArmyPainter.Serialization;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using KingArt.BattleLib.Config;

namespace Dow4Mods.Templars;

/// <summary>
/// Space Marines start in the Black Templars scheme. The default is applied once; after that the
/// player's own choice in the Army Painter is never touched.
/// </summary>
[BepInPlugin(Id, Name, Version)]
public sealed class TemplarsPlugin : BasePlugin
{
    public const string Id = "shanghainick.dow4mods.templars";
    public const string Name = "Dow4Mods Templars";
    public const string Version = "0.1.0";

    internal static ManualLogSource Logger = null!;
    internal static ConfigEntry<bool> DefaultApplied = null!;
    internal static ConfigEntry<string> SchemeMatch = null!;
    internal static ConfigEntry<bool> ListSchemes = null!;
    private static bool _listedThisSession;

    public override void Load()
    {
        Logger = Log;
        DefaultApplied = Config.Bind("General", "DefaultApplied", false,
            "Set to true once the default scheme has been applied. Set back to false to apply it again.");
        SchemeMatch = Config.Bind("General", "SchemeMatch", "templar",
            "The default is the first built-in Space Marine scheme whose identifier or title contains this text.");
        ListSchemes = Config.Bind("General", "ListSchemes", true,
            "Write the built-in Space Marine scheme names to the BepInEx log at startup.");

        new Harmony(Id).PatchAll(typeof(SchemeServicePatches));
        Log.LogInfo($"[{Name}] {Version} loaded.");
    }

    /// <summary>Runs after the game has set up its schemes. Safe to call more than once.</summary>
    internal static void ApplyDefault(ArmyPainterSchemeService service, string from)
    {
        try
        {
            var builtIn = new Il2CppSystem.Collections.Generic.List<ArmyPainterSchemeData>();
            service.GetBuiltInSchemes(Faction.SpaceMarine, builtIn);
            if (builtIn.Count == 0)
            {
                return; // the service is not ready yet; a later call will find the schemes
            }

            ArmyPainterSchemeData? match = null;
            var wanted = SchemeMatch.Value ?? string.Empty;
            for (var i = 0; i < builtIn.Count; i++)
            {
                var scheme = builtIn[i];
                if (scheme == null)
                {
                    continue;
                }

                var identifier = scheme.Identifier ?? string.Empty;
                var title = scheme.Title ?? string.Empty;
                if (ListSchemes.Value && !_listedThisSession)
                {
                    Logger.LogInfo($"[{Name}] built-in Space Marine scheme: identifier='{identifier}' title='{title}'");
                }

                if (match == null && wanted.Length > 0 &&
                    (identifier.Contains(wanted, StringComparison.OrdinalIgnoreCase) ||
                     title.Contains(wanted, StringComparison.OrdinalIgnoreCase)))
                {
                    match = scheme;
                }
            }

            if (!_listedThisSession)
            {
                var current = service.GetScheme(Faction.SpaceMarine);
                Logger.LogInfo($"[{Name}] ({from}) {builtIn.Count} built-in schemes; active now: '{current?.Identifier}'");
                _listedThisSession = true;
            }

            if (DefaultApplied.Value)
            {
                return; // already applied once: the player's choice stands
            }

            if (match == null)
            {
                Logger.LogWarning($"[{Name}] no built-in Space Marine scheme matches '{wanted}'. Nothing changed.");
                DefaultApplied.Value = true; // do not warn on every call; set back to false to retry
                return;
            }

            service.SetActiveScheme(Faction.SpaceMarine, match.Identifier);
            DefaultApplied.Value = true;
            var after = service.GetScheme(Faction.SpaceMarine);
            Logger.LogInfo($"[{Name}] default applied: '{match.Identifier}'. Active now: '{after?.Identifier}'. " +
                           "Change it any time in the Army Painter.");
        }
        catch (Exception e)
        {
            Logger.LogError($"[{Name}] could not apply the default scheme ({from}): {e}");
        }
    }
}

internal static class SchemeServicePatches
{
    [HarmonyPostfix]
    [HarmonyPatch(typeof(ArmyPainterSchemeService), nameof(ArmyPainterSchemeService.SetupSchemeForUserProfile))]
    private static void AfterSetupSchemeForUserProfile(ArmyPainterSchemeService __instance)
        => TemplarsPlugin.ApplyDefault(__instance, "profile setup");

    [HarmonyPostfix]
    [HarmonyPatch(typeof(ArmyPainterSchemeService), nameof(ArmyPainterSchemeService.RefreshSavedSchemes))]
    private static void AfterRefreshSavedSchemes(ArmyPainterSchemeService __instance)
        => TemplarsPlugin.ApplyDefault(__instance, "schemes refreshed");
}
