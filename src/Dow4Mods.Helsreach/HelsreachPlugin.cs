using System;
using System.Reflection;
using Assets.Code.Campaign;
using Assets.Code.Configs;
using Assets.Code.UI.com.kingart.dow.ui.ViewModels;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using KingArt.UI.DataBindingItems.CampaignSelection;
using Il2CppTask = Il2CppSystem.Threading.Tasks.Task;

namespace Dow4Mods.Helsreach;

/// <summary>
/// The first step of the Helsreach campaign: an entry of its own on the New Campaign screen.
/// The entry is a copy of one of the game's campaigns under a new identifier, with its own title.
/// It cannot be started yet: every way of starting it is stopped here, so no save is ever written for it.
/// The plugin also writes the game's campaign list to the log, which is what the real campaign is built from.
/// </summary>
[BepInPlugin(Id, Name, Version)]
public sealed class HelsreachPlugin : BasePlugin
{
    public const string Id = "shanghainick.dow4mods.helsreach";
    public const string Name = "Dow4Mods Helsreach";
    public const string Version = "0.0.1";
    public const string CampaignId = "helsreach";

    internal static ManualLogSource Logger = null!;
    internal static ConfigEntry<bool> AddEntry = null!;
    internal static ConfigEntry<string> CopyFrom = null!;
    internal static ConfigEntry<string> Title = null!;
    internal static ConfigEntry<string> FactionTitle = null!;
    internal static ConfigEntry<string> Description = null!;
    internal static ConfigEntry<bool> ListCampaigns = null!;

    public override void Load()
    {
        Logger = Log;
        AddEntry = Config.Bind("General", "AddEntry", true,
            "Add a Helsreach entry to the New Campaign screen. Turn off to have the screen exactly as the game ships it.");
        CopyFrom = Config.Bind("General", "CopyFrom", "",
            "The identifier of the game campaign the entry is copied from. Empty: the first campaign in the game's list.");
        Title = Config.Bind("Text", "Title", "Helsreach", "The entry's title.");
        FactionTitle = Config.Bind("Text", "FactionTitle", "BLACK TEMPLARS", "The line under the title.");
        Description = Config.Bind("Text", "Description",
            "Armageddon burns. The hive city of Helsreach must hold.\n\nThis campaign is being built. It cannot be started yet.",
            "The entry's description.");
        ListCampaigns = Config.Bind("General", "ListCampaigns", true,
            "Write the game's campaigns and their missions to the BepInEx log once a session.");

        var harmony = new Harmony(Id);
        var set = 0;
        var screen = typeof(CampaignSelectionViewModel);
        var card = typeof(CampaignViewModel);
        var manager = typeof(CampaignManager);

        set += Patch(harmony, FindConstructor(screen, 7), nameof(Hooks.BeforeScreenBuilt), true, "screen constructor");
        set += Patch(harmony, AccessTools.Method(screen, "OnPayloadReceived"), nameof(Hooks.BeforeScreenOpened), true, "screen opened");
        set += Patch(harmony, FindConstructor(card, 4), nameof(Hooks.AfterCardBuilt), false, "card constructor");
        set += Patch(harmony, AccessTools.Method(card, "HandleState"), nameof(Hooks.AfterCardState), false, "card state");
        set += Patch(harmony, AccessTools.Method(screen, "OnCampaignSelected"), nameof(Hooks.AfterCampaignSelected), false, "campaign selected");
        set += Patch(harmony, AccessTools.Method(screen, "RefreshSelectedCampaign"), nameof(Hooks.AfterCampaignRefreshed), false, "campaign refreshed");
        set += Patch(harmony, AccessTools.Method(screen, "FinalizeSetCampaign"), nameof(Hooks.AfterCampaignRefreshed), false, "campaign set");

        // Every way of starting the entry is stopped.
        set += Patch(harmony, AccessTools.Method(screen, "TryStartCampaign"), nameof(Hooks.StopSelected), true, "start");
        set += Patch(harmony, AccessTools.Method(screen, "StartSelectedCampaign"), nameof(Hooks.StopSelected), true, "start selected");
        set += Patch(harmony, AccessTools.Method(screen, "ContinueSelectedCampaign"), nameof(Hooks.StopSelected), true, "continue selected");
        set += Patch(harmony, AccessTools.Method(screen, "StartOrContinueCampaign"), nameof(Hooks.StopGiven), true, "start or continue");
        set += Patch(harmony, AccessTools.Method(manager, "InitiateSingleplayerGame"), nameof(Hooks.StopInitiate), true, "initiate");
        set += Patch(harmony, AccessTools.Method(manager, "HasNextCampaign"), nameof(Hooks.AfterHasNextCampaign), false, "next campaign");

        Log.LogInfo($"[{Name}] {Version} loaded. {set} of 13 hooks set. Add the entry: {AddEntry.Value}.");
    }

    private static MethodBase? FindConstructor(Type type, int parameterCount)
    {
        foreach (var constructor in AccessTools.GetDeclaredConstructors(type))
        {
            var parameters = constructor.GetParameters();
            if (parameters.Length == parameterCount && parameters[0].ParameterType != typeof(IntPtr))
            {
                return constructor;
            }
        }

        return null;
    }

    private int Patch(Harmony harmony, MethodBase? target, string hook, bool before, string what)
    {
        try
        {
            if (target == null)
            {
                Log.LogWarning($"[{Name}] hook not set ({what}): the game method was not found.");
                return 0;
            }

            var method = new HarmonyMethod(typeof(Hooks), hook);
            if (before)
            {
                harmony.Patch(target, prefix: method);
            }
            else
            {
                harmony.Patch(target, postfix: method);
            }

            return 1;
        }
        catch (Exception e)
        {
            Log.LogError($"[{Name}] hook not set ({what}): {e.Message}");
            return 0;
        }
    }
}

internal static class Hooks
{
    private static bool _listed;
    private static int _errors;
    private static int _blockedLines;

    // ---------- the campaign list ----------

    public static void BeforeScreenBuilt(CampaignManager campaignManager) => Guard("screen built", () => Ensure(campaignManager));

    public static void BeforeScreenOpened(CampaignSelectionViewModel __instance) =>
        Guard("screen opened", () => Ensure(__instance._campaignManager));

    private static void Ensure(CampaignManager? manager)
    {
        var configs = manager?.CampaignConfigs;
        if (configs == null || configs.Count == 0)
        {
            return;
        }

        if (!_listed)
        {
            _listed = true;
            if (HelsreachPlugin.ListCampaigns.Value)
            {
                for (var i = 0; i < configs.Count; i++)
                {
                    Describe(configs[i]);
                }
            }
        }

        if (!HelsreachPlugin.AddEntry.Value)
        {
            return;
        }

        CampaignConfigData? source = null;
        var wanted = HelsreachPlugin.CopyFrom.Value ?? string.Empty;
        var highestOrder = int.MinValue;
        for (var i = 0; i < configs.Count; i++)
        {
            var config = configs[i];
            if (config == null)
            {
                continue;
            }

            if (config.Identifier == HelsreachPlugin.CampaignId)
            {
                return; // already in the list
            }

            highestOrder = Math.Max(highestOrder, config.Order);
            if (source == null || (wanted.Length > 0 && string.Equals(config.Identifier, wanted, StringComparison.OrdinalIgnoreCase)))
            {
                source = config; // the first in the list, unless the one asked for by name turns up
            }
        }

        if (source == null)
        {
            return;
        }

        // The plain (non-generic) Instantiate: the game has no compiled generic version for this type.
        var copy = UnityEngine.Object.Instantiate((UnityEngine.Object)source).Cast<CampaignConfigData>();
        copy.name = "Dow4Mods_" + HelsreachPlugin.CampaignId;
        copy.hideFlags = UnityEngine.HideFlags.HideAndDontSave;
        copy.Identifier = HelsreachPlugin.CampaignId;
        copy.Order = highestOrder + 1;
        configs.Add(copy);
        Log($"entry added: '{copy.Identifier}', a copy of '{source.Identifier}', order {copy.Order}. It cannot be started.");
    }

    private static void Describe(CampaignConfigData? config)
    {
        if (config == null)
        {
            return;
        }

        var entries = config.Entries;
        var count = entries?.Count ?? 0;
        Log($"campaign '{config.Identifier}' order={config.Order} icon='{config.CampaignIconIdentifier}' " +
            $"background='{config.CampaignBackgroundIdentifier}' entries={count} dialogs={config.Dialogs?.Count ?? 0} " +
            $"movies={config.Movies?.Count ?? 0} decisions={config.Decisions?.Count ?? 0}");
        for (var i = 0; i < count && i < 40; i++)
        {
            var entry = entries![i];
            if (entry == null)
            {
                continue;
            }

            var mission = entry.TryCast<CampaignEntry>();
            Log(mission != null
                ? $"   {i + 1}. '{mission.Identifier}' scenario='{mission.ScenarioIdentifier}' region={mission.RegionId} " +
                  $"autostart={mission.AutoStart} notPlayable={mission.NotPlayable}"
                : $"   {i + 1}. '{entry.Identifier}' ({entry.GetIl2CppType().Name})");
        }
    }

    // ---------- the entry's own text ----------

    public static void AfterCardBuilt(CampaignViewModel __instance) => Guard("card built", () => Dress(__instance, true));

    public static void AfterCardState(CampaignViewModel __instance) => Guard("card state", () => Dress(__instance, false));

    public static void AfterCampaignSelected(CampaignSelectionViewModel __instance, CampaignViewModel selectedCampaignViewModel) =>
        Guard("campaign selected", () => DressScreen(__instance, selectedCampaignViewModel));

    public static void AfterCampaignRefreshed(CampaignSelectionViewModel __instance, CampaignViewModel value) =>
        Guard("campaign refreshed", () => DressScreen(__instance, value));

    private static void Dress(CampaignViewModel? card, bool say)
    {
        if (!IsOurs(card))
        {
            return;
        }

        if (say)
        {
            Log($"card built. The game's own text for it: title='{card!.Title}' faction='{card.FactionTitle}' " +
                $"description='{Shorten(card.CampaignDescription)}'");
        }

        SetIfDifferent(card!.Title, HelsreachPlugin.Title.Value, value => card.Title = value);
        SetIfDifferent(card.FactionTitle, HelsreachPlugin.FactionTitle.Value, value => card.FactionTitle = value);
        SetIfDifferent(card.CampaignDescription, HelsreachPlugin.Description.Value, value => card.CampaignDescription = value);
    }

    private static void DressScreen(CampaignSelectionViewModel? screen, CampaignViewModel? selected)
    {
        if (screen == null || !IsOurs(selected))
        {
            return;
        }

        Dress(selected, false);
        SetIfDifferent(screen.Title, HelsreachPlugin.Title.Value, value => screen.Title = value);
        SetIfDifferent(screen.FactionTitle, HelsreachPlugin.FactionTitle.Value, value => screen.FactionTitle = value);
    }

    private static void SetIfDifferent(string? current, string? wanted, Action<string> set)
    {
        if (!string.IsNullOrEmpty(wanted) && current != wanted)
        {
            set(wanted);
        }
    }

    // ---------- no starting it ----------

    public static bool StopSelected(CampaignSelectionViewModel __instance) => !Blocked(__instance?._selectedCampaign, "start");

    public static bool StopGiven(CampaignViewModel campaign) => !Blocked(campaign, "start or continue");

    public static bool StopInitiate(string campaignIdentifier, ref Il2CppTask __result)
    {
        if (campaignIdentifier != HelsreachPlugin.CampaignId)
        {
            return true;
        }

        SayBlocked("initiate");
        __result = Il2CppTask.CompletedTask;
        return false;
    }

    /// <summary>The game must never move on to our entry by itself when a campaign of its own is finished.</summary>
    public static void AfterHasNextCampaign(CampaignManager __instance, CampaignConfigData campaign, ref bool __result)
    {
        if (!__result || campaign == null)
        {
            return;
        }

        try
        {
            var configs = __instance.CampaignConfigs;
            if (configs == null)
            {
                return;
            }

            for (var i = 0; i < configs.Count; i++)
            {
                var other = configs[i];
                if (other != null && other.Order > campaign.Order && other.Identifier != HelsreachPlugin.CampaignId)
                {
                    return; // a real campaign follows
                }
            }

            __result = false;
        }
        catch (Exception e)
        {
            Report("next campaign", e);
        }
    }

    private static bool Blocked(CampaignViewModel? campaign, string what)
    {
        try
        {
            if (!IsOurs(campaign))
            {
                return false;
            }

            SayBlocked(what);
            return true;
        }
        catch (Exception e)
        {
            Report("stopping a start", e);
            return false;
        }
    }

    private static void SayBlocked(string what)
    {
        if (_blockedLines < 10)
        {
            _blockedLines++;
            Log($"stopped ({what}): the Helsreach campaign cannot be started yet.");
        }
    }

    // ---------- shared ----------

    private static bool IsOurs(CampaignViewModel? card) => card?._campaignConfig?.Identifier == HelsreachPlugin.CampaignId;

    private static string Shorten(string? text)
    {
        text = (text ?? string.Empty).Replace('\n', ' ').Replace('\r', ' ');
        return text.Length > 80 ? text.Substring(0, 80) + "..." : text;
    }

    private static void Guard(string where, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Report(where, e);
        }
    }

    private static void Report(string where, Exception e)
    {
        if (_errors < 12)
        {
            _errors++;
            HelsreachPlugin.Logger.LogError($"[{HelsreachPlugin.Name}] {where}: {e}");
        }
    }

    private static void Log(string line) => HelsreachPlugin.Logger.LogInfo($"[{HelsreachPlugin.Name}] {line}");
}
