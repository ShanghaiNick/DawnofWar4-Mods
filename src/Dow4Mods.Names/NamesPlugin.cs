using System;
using System.IO;
using Assets.Code.Crusades.Model;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using KingArt.UI.DataBindingItems.Crusades;
using KingArt.UI.DataBindingItems.InGameHud;
using UnityEngine;

namespace Dow4Mods.Names;

/// <summary>
/// Name your units. A window (F8 by default) lists the units on screen with a text box each.
/// Crusade roster names are kept between sessions; names given in a battle last for that battle.
/// </summary>
[BepInPlugin(Id, Name, Version)]
public sealed class NamesPlugin : BasePlugin
{
    public const string Id = "shanghainick.dow4mods.names";
    public const string Name = "Dow4Mods Names";
    public const string Version = "0.1.2";

    internal static ManualLogSource Logger = null!;
    internal static ConfigEntry<string> ToggleKey = null!;
    internal static ConfigEntry<bool> BlockGameKeysWhileTyping = null!;
    internal static ConfigEntry<bool> CarryRosterNamesIntoBattle = null!;
    internal static ConfigEntry<bool> DefaultNames = null!;
    internal static ConfigEntry<string> RosterFormat = null!;
    internal static ConfigEntry<string> TooltipFormat = null!;
    internal static ConfigEntry<bool> LogDiagnostics = null!;
    private static int _errorLines;

    public override void Load()
    {
        Logger = Log;
        ToggleKey = Config.Bind("Window", "ToggleKey", "F8",
            "The key that opens and closes the names window. Use a Unity key name such as F8, F7 or Insert.");
        BlockGameKeysWhileTyping = Config.Bind("Window", "BlockGameKeysWhileTyping", true,
            "While a name box has the cursor, the game does not receive the keyboard, so typing gives no orders.");
        CarryRosterNamesIntoBattle = Config.Bind("Names", "CarryRosterNamesIntoBattle", true,
            "In a battle, give each unit the name of the roster unit of the same type, in roster order. " +
            "This is a guess: the game shows no link between the two. Turn it off if names land on the wrong unit.");
        DefaultNames = Config.Bind("Names", "DefaultNames", true,
            "Give your Crusade units a name from their faction's list until you name them yourself. " +
            "The lists are in BepInEx/config/Dow4Mods.NameLists.txt and can be edited.");
        RosterFormat = Config.Bind("Names", "RosterFormat", "{name}",
            "How a named unit reads on the Crusade roster. {name} is your name, {unit} is the game's name.");
        TooltipFormat = Config.Bind("Names", "TooltipFormat", "{name} ({unit})",
            "How a named unit's card title reads in battle. {name} is your name, {unit} is the game's name.");
        LogDiagnostics = Config.Bind("General", "LogDiagnostics", true,
            "Write what the plugin sees (units, keys, titles) to the BepInEx log. Up to 120 lines a session.");

        var namesFile = Path.Combine(Paths.ConfigPath, "Dow4Mods.Names.txt");
        try
        {
            NameStore.Load(namesFile);
        }
        catch (Exception e)
        {
            Log.LogError($"[{Name}] could not read the names file: {e.Message}");
        }

        NameLists.Load(Path.Combine(Paths.ConfigPath, "Dow4Mods.NameLists.txt"));

        var harmony = new Harmony(Id);
        var patched = 0;
        patched += Patch(harmony, typeof(StrikeForceUnitViewModel), "Init", nameof(Patches.RosterInit));
        patched += Patch(harmony, typeof(StrikeForceUnitViewModel), "UpdateProperties", nameof(Patches.RosterUpdated));
        patched += Patch(harmony, typeof(UnitCardModuleViewModel), "Initialize", nameof(Patches.ModuleInitialized));
        patched += Patch(harmony, typeof(UnitCardViewModel), "OnHovered", nameof(Patches.CardTouched));
        patched += Patch(harmony, typeof(UnitCardViewModel), "UpdateUnitCard", nameof(Patches.CardTouched));

        AddComponent<NamesWindow>();
        Log.LogInfo($"[{Name}] {Version} loaded. {patched} of 5 hooks set, {NameStore.Count} names read, " +
                    $"default names for {NameLists.FactionCount} factions. " +
                    $"Press {ToggleKey.Value} to name units.");
    }

    private int Patch(Harmony harmony, Type type, string method, string postfix)
    {
        try
        {
            var target = AccessTools.Method(type, method);
            var reason = Dow4Mods.Shared.SafeHook.WhyUnsafe(target);
            if (reason != null)
            {
                Log.LogWarning($"[{Name}] hook not set: {type.Name}.{method}: {reason}");
                return 0;
            }

            harmony.Patch(target, postfix: new HarmonyMethod(typeof(Patches), postfix));
            return 1;
        }
        catch (Exception e)
        {
            Log.LogError($"[{Name}] hook not set: {type.Name}.{method}: {e.Message}");
            return 0;
        }
    }

    /// <summary>An error inside a hook must never reach the game. The first few are logged.</summary>
    internal static void Report(string where, Exception e)
    {
        if (_errorLines >= 12)
        {
            return;
        }

        _errorLines++;
        Logger.LogError($"[{Name}] {where}: {e}");
    }
}

internal static class Patches
{
    public static void RosterInit(StrikeForceUnitViewModel __instance, StrikeForceUnit unit, StrikeForceViewModel strikeForceVm)
    {
        try
        {
            Registry.OnRosterInit(__instance, unit, strikeForceVm);
        }
        catch (Exception e)
        {
            NamesPlugin.Report("roster unit", e);
        }
    }

    public static void RosterUpdated(StrikeForceUnitViewModel __instance)
    {
        try
        {
            Registry.OnRosterUpdated(__instance);
        }
        catch (Exception e)
        {
            NamesPlugin.Report("roster update", e);
        }
    }

    public static void ModuleInitialized(UnitCardModuleViewModel __instance)
    {
        try
        {
            Registry.OnModuleInitialized(__instance, Time.realtimeSinceStartup);
        }
        catch (Exception e)
        {
            NamesPlugin.Report("unit card module", e);
        }
    }

    public static void CardTouched(UnitCardViewModel __instance)
    {
        try
        {
            Registry.OnCard(__instance);
        }
        catch (Exception e)
        {
            NamesPlugin.Report("unit card", e);
        }
    }
}
