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
    public const string Version = "0.0.6";
    public const string CampaignId = "helsreach";
    public const string DefaultCopyFrom = "campaign_spacemarines";

    internal static ManualLogSource Logger = null!;
    internal static ConfigEntry<bool> AddEntry = null!;
    internal static ConfigEntry<string> CopyFrom = null!;
    internal static ConfigEntry<string> Title = null!;
    internal static ConfigEntry<string> FactionTitle = null!;
    internal static ConfigEntry<string> Description = null!;
    internal static ConfigEntry<bool> ListCampaigns = null!;
    internal static ConfigEntry<bool> HookList = null!;
    internal static ConfigEntry<bool> HookBlock = null!;
    internal static ConfigEntry<bool> HookText = null!;
    internal static ConfigEntry<bool> HookPlayMission = null!;
    internal static bool CanAddEntry;

    public override void Load()
    {
        Logger = Log;
        AddEntry = Config.Bind("General", "AddEntry", true,
            "Add a Helsreach entry to the New Campaign screen. Turn off to have the screen exactly as the game ships it.");
        CopyFrom = Config.Bind("General", "CopyFrom", "",
            "The identifier of the game campaign the entry is copied from. Empty: the Space Marine campaign, or the first in the game's list when that one is not found.");
        Title = Config.Bind("Text", "Title", "Helsreach", "The entry's title.");
        FactionTitle = Config.Bind("Text", "FactionTitle", "BLACK TEMPLARS", "The line under the title.");
        Description = Config.Bind("Text", "Description",
            "Armageddon burns. The hive city of Helsreach must hold.\n\nThis campaign is being built. It cannot be started yet.",
            "The entry's description.");
        ListCampaigns = Config.Bind("General", "ListCampaigns", true,
            "Write the game's campaigns and their missions to the BepInEx log once a session.");

        HookList = Config.Bind("Hooks", "List", true, "Hook the campaign screen opening: log the campaigns and (with Block) add the entry.");
        HookBlock = Config.Bind("Hooks", "Block", true, "Hook every way of starting a campaign, to stop the Helsreach entry from starting. The entry is only added when all of these are set.");
        HookText = Config.Bind("Hooks", "Text", true, "Hook campaign selection, to give the entry its own title and description.");

        HookPlayMission = Config.Bind("Hooks", "PlayMission", true, "Hook the Play Mission screen, to take the Helsreach icon off its faction row.");

        var harmony = new Harmony(Id);
        var screen = typeof(CampaignSelectionViewModel);
        var manager = typeof(CampaignManager);
        var list = 0;
        var block = 0;
        var text = 0;

        // No constructor is hooked: on this game a constructor hook does not attach, and the game exits at startup.
        if (HookList.Value)
        {
            // OnPayloadReceived is an empty stub shared with other methods (hooking it made 0.0.1 exit), so the list is
            // reached through the campaign manager and the screen's own set-up instead.
            list += Patch(harmony, AccessTools.Method(manager, "GetCampaignConfig"), nameof(Hooks.WithManager), false, "campaign config asked for");
            list += Patch(harmony, AccessTools.Method(manager, "RestoreLatestCampaignState"), nameof(Hooks.WithManager), true, "latest campaign restored");
            list += Patch(harmony, AccessTools.Method(screen, "InitCampaignState"), nameof(Hooks.BeforeScreenOpened), true, "screen set-up");
        }

        if (HookBlock.Value)
        {
            block += Patch(harmony, AccessTools.Method(screen, "TryStartCampaign"), nameof(Hooks.StopSelected), true, "start");
            block += Patch(harmony, AccessTools.Method(screen, "StartSelectedCampaign"), nameof(Hooks.StopSelected), true, "start selected");
            block += Patch(harmony, AccessTools.Method(screen, "ContinueSelectedCampaign"), nameof(Hooks.StopSelected), true, "continue selected");
            block += Patch(harmony, AccessTools.Method(screen, "StartOrContinueCampaign"), nameof(Hooks.StopGiven), true, "start or continue");
            block += Patch(harmony, AccessTools.Method(manager, "InitiateSingleplayerGame"), nameof(Hooks.StopInitiate), true, "initiate");
            block += Patch(harmony, AccessTools.Method(manager, "HasNextCampaign"), nameof(Hooks.AfterHasNextCampaign), false, "next campaign");
        }

        if (HookText.Value)
        {
            text += Patch(harmony, AccessTools.Method(screen, "OnCampaignSelected"), nameof(Hooks.AfterCampaignSelected), false, "campaign selected");
            text += Patch(harmony, AccessTools.Method(screen, "RefreshSelectedCampaign"), nameof(Hooks.AfterCampaignRefreshed), false, "campaign refreshed");
            text += Patch(harmony, AccessTools.Method(screen, "FinalizeSetCampaign"), nameof(Hooks.AfterCampaignSet), false, "campaign set");
            text += Patch(harmony, AccessTools.Method(screen, "CycleCampaign"), nameof(Hooks.AfterCycle), false, "campaign cycled");
            text += Patch(harmony, AccessTools.Method(screen, "UpdateButtonAvailability"), nameof(Hooks.AfterButtons), false, "buttons updated");
            text += Patch(harmony, AccessTools.Method(screen, "UpdateCampaignSelectionPosition"), nameof(Hooks.AfterPosition), false, "position updated");
            text += Patch(harmony, AccessTools.Method(screen, "SetupVideoForCampaign"), nameof(Hooks.AfterVideo), false, "video set up");
        }

        var hide = 0;
        if (HookPlayMission.Value)
        {
            // On Play Mission every campaign is a faction icon that filters the mission grid. The entry has no
            // missions of its own yet, so its icon is taken off that row.
            var missions = typeof(KingArt.UI.ViewModels.CampaignMissionSelectionViewModel);
            hide += Patch(harmony, AccessTools.Method(missions, "Init"), nameof(Hooks.AfterMissionScreen), false, "mission screen set up");
            hide += Patch(harmony, AccessTools.Method(missions, "RefreshFilters"), nameof(Hooks.AfterMissionScreen), false, "mission filters refreshed");
            hide += Patch(harmony, AccessTools.Method(missions, "SetSelectCampaignFilter"), nameof(Hooks.StopMissionFilter), true, "mission filter chosen");
        }

        CanAddEntry = AddEntry.Value && list >= 1 && block == 6;
        Log.LogInfo($"[{Name}] {Version} loaded. Hooks set: list {list} of 3, block {block} of 6, text {text} of 7, play mission {hide} of 3. " +
                    $"The entry will be added: {CanAddEntry}.");
    }

    /// <summary>
    /// Hooks one game method, after checking that it is safe to hook. A hook rewrites the first bytes of the
    /// method's machine code. Very small methods can share one piece of code with unrelated methods, or be
    /// too short to rewrite; hooking those breaks the game, so they are refused.
    /// </summary>
    private int Patch(Harmony harmony, MethodBase? target, string hook, bool before, string what)
    {
        try
        {
            if (target == null)
            {
                Log.LogWarning($"[{Name}] hook not set ({what}): the game method was not found.");
                return 0;
            }

            var reason = Dow4Mods.Shared.SafeHook.WhyUnsafe(target);
            if (reason != null)
            {
                Log.LogWarning($"[{Name}] hook not set ({what}): {reason}");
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
    private static bool _cardSeen;
    private static bool _cardsListed;
    private static bool _filterSaid;
    private static bool _textSaid;
    private static readonly System.Collections.Generic.HashSet<string> Seen = new();

    // ---------- the campaign list ----------

    public static void WithManager(CampaignManager __instance) => Guard("campaign manager", () => Ensure(__instance));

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

        if (!HelsreachPlugin.CanAddEntry)
        {
            return;
        }

        CampaignConfigData? source = null;
        var wanted = HelsreachPlugin.CopyFrom.Value ?? string.Empty;
        if (wanted.Length == 0)
        {
            wanted = HelsreachPlugin.DefaultCopyFrom;
        }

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

    public static void AfterCampaignSelected(CampaignSelectionViewModel __instance, CampaignViewModel selectedCampaignViewModel) =>
        OnScreen("campaign selected", __instance, selectedCampaignViewModel);

    public static void AfterCampaignRefreshed(CampaignSelectionViewModel __instance, CampaignViewModel value) =>
        OnScreen("campaign refreshed", __instance, value);

    public static void AfterCampaignSet(CampaignSelectionViewModel __instance, CampaignViewModel value) =>
        OnScreen("campaign set", __instance, value);

    public static void AfterCycle(CampaignSelectionViewModel __instance) => OnScreen("campaign cycled", __instance, null);

    public static void AfterButtons(CampaignSelectionViewModel __instance) => OnScreen("buttons updated", __instance, null);

    public static void AfterPosition(CampaignSelectionViewModel __instance, CampaignViewModel selectedCampaignViewModel) =>
        OnScreen("position updated", __instance, selectedCampaignViewModel);

    public static void AfterVideo(CampaignSelectionViewModel __instance, CampaignViewModel selectedCampaignViewModel) =>
        OnScreen("video set up", __instance, selectedCampaignViewModel);

    /// <summary>Every place the screen changes its campaign leads here. The first call from each place is logged.</summary>
    private static void OnScreen(string where, CampaignSelectionViewModel? screen, CampaignViewModel? selected)
    {
        try
        {
            if (screen == null)
            {
                return;
            }

            selected ??= screen._selectedCampaign;
            if (Seen.Add(where))
            {
                Log($"screen hook '{where}' ran for the first time; selected: '{selected?._campaignConfig?.Identifier}'.");
            }

            if (!_cardsListed)
            {
                var cards = screen.Campaigns;
                if (cards != null && cards.Count > 0)
                {
                    _cardsListed = true;
                    var names = new System.Text.StringBuilder();
                    for (var i = 0; i < cards.Count; i++)
                    {
                        names.Append(i == 0 ? string.Empty : ", ").Append(cards[i]?._campaignConfig?.Identifier);
                    }

                    Log($"the screen's cards: {names}");
                }
            }

            DressScreen(screen, selected);
        }
        catch (Exception e)
        {
            Report(where, e);
        }
    }

    private static void Dress(CampaignViewModel? card)
    {
        if (!IsOurs(card))
        {
            return;
        }

        if (!_cardSeen)
        {
            _cardSeen = true;
            Log($"the Helsreach card is on the screen. The game's own text for it: title='{card!.Title}' faction='{card.FactionTitle}' " +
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

        Dress(selected);
        SetIfDifferent(screen.Title, HelsreachPlugin.Title.Value, value => screen.Title = value);
        SetIfDifferent(screen.FactionTitle, HelsreachPlugin.FactionTitle.Value, value => screen.FactionTitle = value);
        if (!_textSaid)
        {
            _textSaid = true;
            Log($"text set. The screen now says: title='{screen.Title}' faction='{screen.FactionTitle}'.");
        }
    }

    private static void SetIfDifferent(string? current, string? wanted, Action<string> set)
    {
        if (!string.IsNullOrEmpty(wanted) && current != wanted)
        {
            set(wanted);
        }
    }

    // ---------- off the Play Mission screen ----------

    public static void AfterMissionScreen(KingArt.UI.ViewModels.CampaignMissionSelectionViewModel __instance) =>
        Guard("mission screen", () =>
        {
            var filters = __instance?.Campaigns;
            if (filters == null)
            {
                return;
            }

            for (var i = filters.Count - 1; i >= 0; i--)
            {
                if (filters[i]?.Config?.Identifier != HelsreachPlugin.CampaignId)
                {
                    continue;
                }

                filters.RemoveAt(i);
                if (!_filterSaid)
                {
                    _filterSaid = true;
                    Log("Play Mission: the Helsreach icon was taken off the faction row. It has no missions of its own yet.");
                }
            }
        });

    public static bool StopMissionFilter(CampaignConfigData config)
    {
        try
        {
            return config == null || config.Identifier != HelsreachPlugin.CampaignId;
        }
        catch (Exception e)
        {
            Report("mission filter", e);
            return true;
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
