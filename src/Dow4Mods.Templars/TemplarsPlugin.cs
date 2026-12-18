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
/// Space Marines start in the Black Templars scheme. It only replaces the scheme the game starts with:
/// a player who has already chosen a scheme in the Army Painter keeps it, and the plugin acts once.
/// </summary>
[BepInPlugin(Id, Name, Version)]
public sealed class TemplarsPlugin : BasePlugin
{
    public const string Id = "shanghainick.dow4mods.templars";
    public const string Name = "Dow4Mods Templars";
    public const string Version = "0.1.2";

    internal static ManualLogSource Logger = null!;
    internal static ConfigEntry<bool> Handled = null!;
    internal static ConfigEntry<string> SchemeMatch = null!;
    internal static ConfigEntry<string> ReplaceOnly = null!;
    internal static ConfigEntry<bool> ListSchemes = null!;
    private static bool _listedThisSession;

    public override void Load()
    {
        Logger = Log;
        Handled = Config.Bind("General", "Handled", false,
            "Set to true once the plugin has looked at your Space Marine scheme and either set the default " +
            "or left your own choice alone. Set back to false to have it look again.");
        SchemeMatch = Config.Bind("General", "SchemeMatch", "blacktemplars",
            "The default is the first built-in Space Marine scheme whose identifier or title contains this text.");
        ReplaceOnly = Config.Bind("General", "ReplaceOnly", "bloodravens",
            "The default is set only when your active Space Marine scheme is empty or is this one, the scheme " +
            "the game starts with. Any other active scheme is your choice and is left alone.");
        ListSchemes = Config.Bind("General", "ListSchemes", true,
            "Write the built-in Space Marine scheme names to the BepInEx log at startup.");

        var harmony = new Harmony(Id);
        var set = 0;
        set += Patch(harmony, nameof(ArmyPainterSchemeService.SetupSchemeForUserProfile), nameof(SchemeServicePatches.AfterSetupSchemeForUserProfile));
        set += Patch(harmony, nameof(ArmyPainterSchemeService.RefreshSavedSchemes), nameof(SchemeServicePatches.AfterRefreshSavedSchemes));
        Log.LogInfo($"[{Name}] {Version} loaded. {set} of 2 hooks set.");
    }

    private int Patch(Harmony harmony, string method, string postfix)
    {
        try
        {
            var target = AccessTools.Method(typeof(ArmyPainterSchemeService), method);
            var reason = Dow4Mods.Shared.SafeHook.WhyUnsafe(target);
            if (reason != null)
            {
                Log.LogWarning($"[{Name}] hook not set: {method}: {reason}");
                return 0;
            }

            harmony.Patch(target, postfix: new HarmonyMethod(typeof(SchemeServicePatches), postfix));
            return 1;
        }
        catch (Exception e)
        {
            Log.LogError($"[{Name}] hook not set: {method}: {e.Message}");
            return 0;
        }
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

            var active = ReadActive(service, out var profileReady);
            if (!profileReady)
            {
                return; // no player profile yet; a later call will have one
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
                    Logger.LogInfo($"[{Name}] built-in Space Marine scheme: '{identifier}'");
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
                _listedThisSession = true;
                Logger.LogInfo($"[{Name}] ({from}) active Space Marine scheme: '{active}'. Handled before: {Handled.Value}.");
            }

            if (Handled.Value)
            {
                return; // looked once already: the player's choice stands
            }

            var startingScheme = ReplaceOnly.Value ?? string.Empty;
            if (active.Length > 0 && !string.Equals(active, startingScheme, StringComparison.OrdinalIgnoreCase))
            {
                Handled.Value = true;
                Logger.LogInfo($"[{Name}] you already use '{active}'. Left alone.");
                return;
            }

            if (match == null)
            {
                Handled.Value = true; // do not warn on every call; set back to false to retry
                Logger.LogWarning($"[{Name}] no built-in Space Marine scheme matches '{wanted}'. Nothing changed.");
                return;
            }

            service.SetActiveScheme(Faction.SpaceMarine, match.Identifier);
            var after = ReadActive(service, out _);
            if (string.Equals(after, match.Identifier, StringComparison.OrdinalIgnoreCase))
            {
                Handled.Value = true;
                Logger.LogInfo($"[{Name}] default set: '{after}' (was '{active}'). Change it any time in the Army Painter.");
            }
            else
            {
                Logger.LogWarning($"[{Name}] asked for '{match.Identifier}' but the active scheme reads '{after}'. Will try again.");
            }
        }
        catch (Exception e)
        {
            Logger.LogError($"[{Name}] could not set the default scheme ({from}): {e}");
        }
    }

    /// <summary>The Space Marine scheme the player's profile has active, or an empty string for none.</summary>
    private static string ReadActive(ArmyPainterSchemeService service, out bool profileReady)
    {
        profileReady = false;
        var schemes = service._userProfileManager?.ActiveArmyPainterSchemes;
        if (schemes == null)
        {
            return string.Empty;
        }

        profileReady = true;
        return schemes.TryGetValue(Faction.SpaceMarine, out var active) ? active ?? string.Empty : string.Empty;
    }
}

internal static class SchemeServicePatches
{
    public static void AfterSetupSchemeForUserProfile(ArmyPainterSchemeService __instance)
        => TemplarsPlugin.ApplyDefault(__instance, "profile setup");

    public static void AfterRefreshSavedSchemes(ArmyPainterSchemeService __instance)
        => TemplarsPlugin.ApplyDefault(__instance, "schemes refreshed");
}
