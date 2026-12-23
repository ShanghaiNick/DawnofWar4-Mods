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
    public const string Version = "0.1.46";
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
    internal static ConfigEntry<bool> HookVideo = null!;
    internal static ConfigEntry<bool> AllowStart = null!;
    internal static ConfigEntry<string> VideoCredit = null!;
    internal static ConfigEntry<bool> HookGarrison = null!;
    internal static ConfigEntry<bool> GarrisonEnabled = null!;
    internal static ConfigEntry<bool> GarrisonList = null!;
    internal static ConfigEntry<string> GarrisonScenarios = null!;
    internal static ConfigEntry<string> GarrisonUnit = null!;
    internal static ConfigEntry<int> GarrisonUnitCount = null!;
    internal static ConfigEntry<string> GarrisonStructure = null!;
    internal static ConfigEntry<string> GarrisonSide = null!;
    internal static ConfigEntry<float> GarrisonOffset = null!;
    internal static ConfigEntry<int> GarrisonTick = null!;
    internal static ConfigEntry<int> GarrisonWait = null!;
    internal static ConfigEntry<bool> TestAutoStart = null!;
    internal static ConfigEntry<bool> SquadEnabled = null!;
    internal static ConfigEntry<string> SquadUnit = null!;
    internal static ConfigEntry<string> SquadTitle = null!;
    internal static ConfigEntry<string> SquadNames = null!;
    internal static ConfigEntry<bool> SquadSeparate = null!;
    internal static ConfigEntry<string> ModelWords = null!;
    internal static ConfigEntry<string> SquadKind = null!;
    internal static ConfigEntry<string> HeroNames = null!;
    internal static ConfigEntry<bool> CallInsEnabled = null!;
    internal static ConfigEntry<string> CallIns = null!;
    internal static ConfigEntry<string> CallInProof = null!;
    internal static ConfigEntry<string> DumpScenarios = null!;
    internal static ConfigEntry<string> Words = null!;
    internal static ConfigEntry<bool> HookWords = null!;
    internal static ConfigEntry<string> LogKeys = null!;
    internal static ConfigEntry<string> Trials = null!;
    internal static ConfigEntry<string> SeenTutorials = null!;
    internal static ConfigEntry<bool> GodMachines = null!;
    internal static ConfigEntry<bool> AstraMilitarum = null!;
    internal static ConfigEntry<bool> FilmWaves = null!;
    internal static ConfigEntry<string> FilmCamera = null!;
    internal static ConfigEntry<bool> Waves = null!;
    internal static ConfigEntry<int> WavesFirst = null!;
    internal static ConfigEntry<int> WavesEvery = null!;
    internal static ConfigEntry<int> WavesSquads = null!;
    internal static ConfigEntry<int> WavesGrow = null!;
    internal static ConfigEntry<int> WavesMax = null!;
    internal static ConfigEntry<string> GrimaldusWeaponPart = null!;
    internal static ConfigEntry<string> GrimaldusHide = null!;
    internal static ConfigEntry<float> GrimaldusCroziusLength = null!;
    internal static ConfigEntry<float> GrimaldusHelmTurn = null!;
    internal static ConfigEntry<bool> ChapterGarrisons = null!;
    internal static ConfigEntry<bool> Pictures = null!;
    internal static ConfigEntry<bool> GrimaldusEnabled = null!;
    internal static ConfigEntry<string> GrimaldusUnit = null!;
    internal static ConfigEntry<string> GrimaldusName = null!;
    internal static ConfigEntry<int> GrimaldusVeterancy = null!;
    internal static ConfigEntry<float> GrimaldusHealth = null!;
    internal static ConfigEntry<string> GrimaldusBuff = null!;
    internal static ConfigEntry<bool> GrimaldusDress = null!;
    internal static ConfigEntry<string> GrimaldusModel = null!;
    internal static ConfigEntry<string> GrimaldusUnitModel = null!;
    internal static ConfigEntry<bool> GrimaldusCrozius = null!;
    internal static ConfigEntry<bool> GrimaldusHelm = null!;
    internal static ConfigEntry<float> GrimaldusScale = null!;
    internal static ConfigEntry<float> GrimaldusCroziusSize = null!;
    internal static ConfigEntry<float> GrimaldusCroziusBack = null!;
    internal static ConfigEntry<float> GrimaldusCroziusTurn = null!;
    internal static ConfigEntry<float> GrimaldusHelmSize = null!;
    internal static ConfigEntry<float> GrimaldusHelmLift = null!;
    internal static ConfigEntry<float> GrimaldusHelmForward = null!;
    internal static HelsreachPlugin? Self;

    /// <summary>Reads the config file again (a test aid: the Reclusiarch's gear can be tuned while the game runs).</summary>
    internal static void ReadConfigAgain() => Self?.Config.Reload();
    internal const string OldHeroNames = "unit_spm_chaplainuniq_default=Reclusiarch Grimaldus";
    internal const string TwoBattles = "HiveCity_Slums_c04m02_Beachhead,HiveCity_Slums_c04m05_GrandEngagement";
    internal const string SixBattles = "Armageddon burns. The hive city of Helsreach must hold.\n\nSix battles for the hive: the walls, the docks, the forge, the counter-stroke, the engines of war and the last temple.";
    internal static ConfigEntry<int> SquadVeterancy = null!;
    internal static ConfigEntry<int> SquadModels = null!;
    internal static ConfigEntry<string> ChampionUnit = null!;
    internal static ConfigEntry<string> ChampionName = null!;
    internal static ConfigEntry<int> ChampionModels = null!;
    internal static ConfigEntry<int> ChampionVeterancy = null!;
    internal static ConfigEntry<float> SquadHealth = null!;
    internal static ConfigEntry<string> SquadBuff = null!;
    internal static ConfigEntry<float> ChampionHealth = null!;
    internal static ConfigEntry<string> ChampionBuff = null!;
    internal static ConfigEntry<float> TestAutoStartDelay = null!;
    /// <summary>The card's description, with the film's credit under it when one is set.</summary>
    internal static string DescriptionText
    {
        get
        {
            var text = Description.Value ?? string.Empty;
            var credit = (VideoCredit.Value ?? string.Empty).Trim();
            return credit.Length == 0 ? text : text + "\n\nIntro film: " + credit;
        }
    }
    internal static ConfigEntry<string> Missions = null!;
    internal const string OldDescription = "Armageddon burns. The hive city of Helsreach must hold.\n\nThis campaign is being built. It cannot be started yet.";
    internal const string NewDescription = "Armageddon burns. The hive city of Helsreach must hold.\n\nA first cut: two hive-city battles. More to come.";
    internal static ConfigEntry<string> VideoFile = null!;

    /// <summary>The preview video's file name, and its full path when the file is in the plugin's folder.</summary>
    internal static string PreviewVideoName => System.IO.Path.GetFileName(VideoFile.Value ?? string.Empty);

    internal static string? PreviewVideoPath
    {
        get
        {
            var name = PreviewVideoName;
            if (name.Length == 0)
            {
                return null;
            }

            var folder = System.IO.Path.GetDirectoryName(typeof(HelsreachPlugin).Assembly.Location);
            if (string.IsNullOrEmpty(folder))
            {
                return null;
            }

            var path = System.IO.Path.Combine(folder, name);
            return System.IO.File.Exists(path) ? path : null;
        }
    }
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
            SixBattles,
            "The entry's description.");
        ListCampaigns = Config.Bind("General", "ListCampaigns", true,
            "Write the game's campaigns and their missions to the BepInEx log once a session.");

        HookList = Config.Bind("Hooks", "List", true, "Hook the campaign screen opening: log the campaigns and (with Block) add the entry.");
        HookBlock = Config.Bind("Hooks", "Block", true, "Hook every way of starting a campaign, to stop the Helsreach entry from starting. The entry is only added when all of these are set.");
        HookText = Config.Bind("Hooks", "Text", true, "Hook campaign selection, to give the entry its own title and description.");

        HookPlayMission = Config.Bind("Hooks", "PlayMission", true, "Hook the Play Mission screen, to take the Helsreach icon off its faction row.");

        HookVideo = Config.Bind("Hooks", "Video", true, "Hook the menu's video player, to play the Helsreach card's own video.");
        VideoFile = Config.Bind("Video", "File", "helsreach_preview.mp4",
            "A video file in this plugin's folder, played on the Helsreach card in place of the copied campaign's video " +
            "(H.264 .mp4 or VP8 .webm). When there is no such file, the copied campaign's video plays.");

        VideoCredit = Config.Bind("Video", "Credit", string.Empty,
            "Who made the film in [Video] File, or where it comes from. Shown under the card's description. " +
            "No film ships with this plugin: a film you add is yours to credit, and yours to have the right to use.");
        HookGarrison = Config.Bind("Hooks", "Garrison", true, "Hook the mission script engine, to place the allied garrison when a Helsreach mission starts.");
        GarrisonEnabled = Config.Bind("Garrison", "Enabled", true, "Place an allied garrison (Imperial Guard and a turret) at the start of the Helsreach missions named in Scenarios.");
        GarrisonList = Config.Bind("Garrison", "ListUnits", true, "Write the identifiers of every unit and structure the game has loaded to units_and_structures.txt beside the plugin.");
        GarrisonScenarios = Config.Bind("Garrison", "Scenarios", "", "The missions that get a garrison, by the game's identifiers, separated by commas. Empty: every Helsreach mission.");
        GarrisonUnit = Config.Bind("Garrison", "Unit", "unit_imp_guardsman_lasgun_default", "The unit to place, by the game's identifier (units_and_structures.txt beside the plugin lists them). Empty: the plugin picks an Imperial Guard infantry unit.");
        GarrisonUnitCount = Config.Bind("Garrison", "UnitCount", 1, "How many of that unit to place.");
        GarrisonStructure = Config.Bind("Garrison", "Structure", "bdg_spm_turretsmall_twinlastalon_s1", "The structure to place, by the game's identifier (units_and_structures.txt beside the plugin lists them). Empty: the plugin picks a turret.");
        GarrisonSide = Config.Bind("Garrison", "Side", "ally", "Who holds the garrison: 'ally' (a computer side on the player's team, when the mission has one; else the player's side) or 'player'.");
        GarrisonOffset = Config.Bind("Garrison", "Offset", 8f, "How far from the player's start the garrison is placed, in the game's map units.");
        GarrisonTick = Config.Bind("Garrison", "Tick", 40, "The first mission tick at which the garrison may be placed. It is placed once the player's own units are on the map.");
        GarrisonWait = Config.Bind("Garrison", "Wait", 4800, "How many ticks to wait for the player's own units before placing anyway.");
        SquadEnabled = Config.Bind("Squad", "Enabled", true, "Give the player the campaign's main squad and its Reclusiarch at the start of the missions that get a garrison.");
        SquadUnit = Config.Bind("Squad", "Unit", "unit_spm_bladeguard_default", "The unit the main squad is built on, by the game's identifier.");
        SquadTitle = Config.Bind("Squad", "Title", "Sword Brethren", "What the main squad is called.");
        SquadNames = Config.Bind("Squad", "Names", "Artarion, Priamus, Nerovar, Cador, Bastilan", "The names of the squad's knights, separated by commas.");
        ModelWords = Config.Bind("Test", "ModelParts", "", "A test aid: words separated by commas (for example chaplain,lion,bladeguard). The parts of every model on the map whose name holds one of them are written to model_parts.txt beside the plugin. Empty: off.");
        SquadKind = Config.Bind("Squad", "Kind", "Sword Brother", "What a knight of the squad is called after his name on the unit card, in place of the game's unit name.");
        HeroNames = Config.Bind("Heroes", "Names", "unit_spm_chaplainuniq_default=Reclusiarch Grimaldus", "New names for the mission's own heroes on the player's side: unit identifier=name, pairs separated by semicolons. Needs the Names plugin.");
        CallInsEnabled = Config.Bind("CallIns", "Enabled", true, "Give the player the call-ins below in Helsreach missions (the game calls them stratagems).");
        CallIns = Config.Bind("CallIns", "Stratagems", "strat_spm_attack_bombingrun, strat_spm_attack_orbitalbeam", "The call-ins, by the game's identifiers, separated by commas: the bombing run and the strike from orbit. See buffs_and_upgrades.txt beside the plugin for the others.");
        CallInProof = Config.Bind("Test", "CallInProof", "", "A test aid: the identifier of one call-in to fire once at the enemy headquarters, 20 seconds after the garrison is placed. Empty: off.");
        Words = Config.Bind("Text", "Words", "", "More of the mod's own words for the game's text keys, as key=text pairs separated by semicolons. Write \\n for a new line.");
        HookWords = Config.Bind("Hooks", "Words", true, "Answers the game's text look-ups for the Helsreach campaign's title, faction line and description (and the words in [Text] Words). Off: those show as bare keys or not at all.");
        GrimaldusEnabled = Config.Bind("Grimaldus", "Enabled", true, "Reclusiarch Grimaldus fights on foot beside the squad in every Helsreach battle.");
        Self = this;
        GrimaldusUnit = Config.Bind("Grimaldus", "Unit", "unit_spm_termcptuniq_hammer", "The unit he is built on, by its identifier in the game: the Terminator captain with the thunder hammer, a hero on foot whose hammer and shield are separate parts.");
        GrimaldusName = Config.Bind("Grimaldus", "Name", "Reclusiarch Grimaldus", "The name on his unit card (needs the Names plugin).");
        GrimaldusVeterancy = Config.Bind("Grimaldus", "Veterancy", 3, "His veterancy level.");
        GrimaldusHealth = Config.Bind("Grimaldus", "HealthPercent", 300f, "His health, in percent of the unit he is built on.");
        GrimaldusBuff = Config.Bind("Grimaldus", "Buff", "buff_damagereduction_tier2", "A buff he carries all mission, by its identifier in the game (buffs_and_upgrades.txt beside the plugin lists them). Empty: none.");
        GrimaldusDress = Config.Bind("Grimaldus", "Dress", true, "He carries a crozius and wears a skull helm, both built by the mod.");
        GrimaldusUnitModel = Config.Bind("Grimaldus", "UnitModel", "", "Leave empty. (A model identifier handed to the game with the unit; the ones tried gave a unit that is not drawn.)");
        GrimaldusModel = Config.Bind("Grimaldus", "Model", "termcptuniq", "A word in the name of the game model his unit uses; the gear is fixed to that model.");
        GrimaldusWeaponPart = Config.Bind("Grimaldus", "WeaponPart", "hammer", "The weapon whose place the crozius takes: the model's marker 'eff_' plus this word says where its head is.");
        GrimaldusHide = Config.Bind("Grimaldus", "Hide", "thunderhammer, stormshield", "Parts of the model that are not drawn while he wears his gear, by name, separated by commas.");
        GrimaldusCrozius = Config.Bind("Grimaldus", "Crozius", true, "He carries a crozius in place of the hammer.");
        GrimaldusHelm = Config.Bind("Grimaldus", "SkullHelm", true, "A skull helm is fixed over his head.");
        GrimaldusScale = Config.Bind("Grimaldus", "Scale", 1.0f, "His size against the model as the game makes it.");
        GrimaldusCroziusSize = Config.Bind("Grimaldus", "CroziusSize", 0.17f, "The size of the crozius head, against the height of his chest joint.");
        GrimaldusCroziusLength = Config.Bind("Grimaldus", "CroziusLength", 1.0f, "The length of the crozius haft, against the height of his chest joint.");
        GrimaldusCroziusBack = Config.Bind("Grimaldus", "CroziusBack", 0f, "How far back along the haft the crozius head sits from the hammer's head, in crozius heads.");
        GrimaldusCroziusTurn = Config.Bind("Grimaldus", "CroziusTurn", 0f, "The crozius head turned about its haft, in degrees.");
        GrimaldusHelmSize = Config.Bind("Grimaldus", "HelmSize", 0.098f, "The size of the skull helm, against the height of his chest joint.");
        GrimaldusHelmLift = Config.Bind("Grimaldus", "HelmLift", -0.065f, "How far above the line between his shoulder plates the helm sits, against the height of his chest joint.");
        GrimaldusHelmForward = Config.Bind("Grimaldus", "HelmForward", 0.085f, "How far in front of that line the helm sits, against the height of his chest joint.");
        GrimaldusHelmTurn = Config.Bind("Grimaldus", "HelmTurn", 0f, "The helm turned to his left or right, in degrees.");
        if (GrimaldusUnit.Value == "unit_spm_bladeguard_default" || GrimaldusUnit.Value == "unit_spm_asintercessor_sgt-hammer")
        {
            // Earlier builds put him on a knight with sword and shield, then on a hammer sergeant. Their settings go.
            GrimaldusUnit.Value = "unit_spm_termcptuniq_hammer";
            GrimaldusUnitModel.Value = string.Empty;
            GrimaldusModel.Value = "termcptuniq";
            GrimaldusHealth.Value = 300f;
            GrimaldusScale.Value = 1.0f;
            GrimaldusCroziusSize.Value = 0.17f;
            GrimaldusCroziusBack.Value = 0f;
            GrimaldusHelmSize.Value = 0.098f;
            GrimaldusHelmLift.Value = -0.065f;
            GrimaldusHelmForward.Value = 0.085f;
        }
        Pictures = Config.Bind("Test", "Pictures", false, "A test aid: a few seconds after the squad and the garrison are placed, close pictures of them are written to the pictures folder beside the plugin, taken with a camera of the mod's own (the game's camera is not moved).");
        GodMachines = Config.Bind("Campaign", "GodMachines", true, "When the God Machines mod (Nexus Mods, Dawn of War IV mod 63) is installed, its Titans walk with the allied line in the Mechanicus chapters (the Forge, the Counter-stroke, Engines of War) and can be called in there. Without that mod nothing changes.");
        AstraMilitarum = Config.Bind("Campaign", "AstraMilitarum", true, "When the Astra Militarum mod (github.com/NVG-Games/dow4-astra-militarum) is installed and switched on, its Guard squads (Kasrkin, Special Weapons and Command Squads, the Lord Commissar, the plasma Sentinel) stand as a second rank behind the allied line in the Guard chapters. Without that mod nothing changes.");
        FilmWaves = Config.Bind("Test", "FilmWaves", false, "A test aid for filming: the Ork waves of [Waves] come in every chapter, not only where Titans stand with the line.");
        FilmCamera = Config.Bind("Test", "FilmCamera", "", "A test aid for filming: the game's camera is set on places of the battle and held there, one after another, in a loop. Entries separated by commas, each place:seconds:zoom, the place one of squad, line, near, mid, foe, titan1, titan2. Empty: off.");
        Waves = Config.Bind("Waves", "Enabled", true, "While Titans stand with the allied line, the Orks answer with waves: mobs that gather at the enemy's middle and march on the line. No Titans in the chapter (or no God Machines mod): no extra waves.");
        WavesFirst = Config.Bind("Waves", "First", 240, "Game ticks after the line is placed before the first wave.");
        WavesEvery = Config.Bind("Waves", "Every", 480, "Game ticks between waves.");
        WavesSquads = Config.Bind("Waves", "SquadsPerTitan", 8, "Ork mobs in the first wave, for each Titan on the line.");
        WavesGrow = Config.Bind("Waves", "Grow", 2, "Mobs added to each later wave.");
        WavesMax = Config.Bind("Waves", "Max", 12, "How many waves come. 0: they never stop.");
        SeenTutorials = Config.Bind("Campaign", "SeenTutorials", "auto", "The game's tutorial films and hints do not play in Helsreach missions (some stop the battle until closed). auto: every tutorial the mission would show. Or the campaign flags that say each was seen, separated by commas. Empty: the tutorials play as in the game's own campaigns.");
        if (SeenTutorials.Value.StartsWith("tutorial_video_annihilation_done, tutorial_video_notifications_done", StringComparison.Ordinal))
        {
            SeenTutorials.Value = "auto";
        }
        Trials = Config.Bind("Test", "Trials", "", "A test aid: units placed behind the squad at the start of a mission, to look at their models. Entries separated by semicolons, each unit[:model[:count]]. With [Test] Pictures on, each is pictured and trials.txt beside the plugin lists the parts of the models that appeared. Empty: off.");
        LogKeys = Config.Bind("Test", "LogKeys", "", "A test aid: every text key the game asks for that contains one of these words (separated by commas) is written to the log once, with the game's answer. Empty: off.");
        DumpScenarios = Config.Bind("Test", "DumpScenarios", "", "A test aid: mission identifiers separated by commas (or the word all). Their scripts and win conditions are written to mission_scripts beside the plugin at the main menu, without playing them. Empty: off.");
        SquadSeparate = Config.Bind("Squad", "Separate", true, "true: every knight is his own unit of one model and carries his own name (needs the Names plugin to show it). false: one unit of [Squad] Models knights, called by [Squad] Title.");
        SquadVeterancy = Config.Bind("Squad", "Veterancy", 3, "The veterancy level the main squad starts with (0: none). Only this squad gets it.");
        SquadModels = Config.Bind("Squad", "Models", 5, "How many knights the squad has (0: the unit's own number).");
        SquadHealth = Config.Bind("Squad", "HealthPercent", 200f, "The squad's health, in percent of the unit's own (100: unchanged). Only this squad gets it.");
        SquadBuff = Config.Bind("Squad", "Buff", "", "A buff of the game switched on for the squad, by identifier (see buffs_and_upgrades.txt beside the plugin). Empty: none.");
        ChampionHealth = Config.Bind("Champion", "HealthPercent", 400f, "The champion's health, in percent of the unit's own (100: unchanged).");
        ChampionBuff = Config.Bind("Champion", "Buff", "", "A buff of the game switched on for the champion, by identifier. Empty: none.");
        ChampionUnit = Config.Bind("Champion", "Unit", "unit_spm_bladeguard_default", "The unit the Emperor's Champion is built on, by the game's identifier. Empty: no champion.");
        ChampionName = Config.Bind("Champion", "Name", "Bayard, the Emperor's Champion", "The champion's name.");
        ChampionModels = Config.Bind("Champion", "Models", 1, "How many models the champion's unit has. He fights alone.");
        ChampionVeterancy = Config.Bind("Champion", "Veterancy", 3, "The veterancy level the champion starts with.");
        TestAutoStart = Config.Bind("Test", "AutoStart", false, "A test aid: begin the Helsreach campaign from the main menu without a click. Each such start writes a new Helsreach save. Leave off for play.");
        TestAutoStartDelay = Config.Bind("Test", "AutoStartDelay", 30f, "Seconds to wait at the main menu before AutoStart begins the campaign.");
        AllowStart = Config.Bind("Campaign", "AllowStart", true,
            "Let Start Campaign begin the Helsreach campaign. Its saves carry its own name and never replace another campaign's.");
        Missions = Config.Bind("Campaign", "Missions",
            Chapters.DefaultMissions,
            "The campaign's battles, in order, by the game's own identifiers (scenarios.txt beside the plugin lists them all). " +
            "A mission of any campaign can be named. The first starts at once; each later one opens when the one before it is won.");
        ChapterGarrisons = Config.Bind("Campaign", "ChapterGarrisons", true,
            "Each battle of the campaign brings its own allied line (Guard, Mechanicus, turrets) and its own call-ins. Off: the single unit and structure of [Garrison] and the call-ins of [CallIns] are used everywhere.");
        if (Description.Value == OldDescription || Description.Value == NewDescription)
        {
            Description.Value = SixBattles;
        }

        if (HeroNames.Value == OldHeroNames && GrimaldusEnabled.Value)
        {
            // The Reclusiarch now has a model of his own, so the bike Chaplain of a mission keeps his own name.
            HeroNames.Value = string.Empty;
        }

        if (Missions.Value == TwoBattles)
        {
            // The first cut's two battles, never changed by hand: move on to the full list.
            Missions.Value = Chapters.DefaultMissions;
        }

        if (GarrisonScenarios.Value == "HiveCity_Slums_c04m02_Beachhead")
        {
            GarrisonScenarios.Value = string.Empty;
        }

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

        var words = 0;
        if (HookWords.Value)
        {
            // The service's own Localize takes a list of replacements that cannot be hooked; the table under it can.
            var table = typeof(KingArt.Localization.Internal.Text.LocalizationTextManager);
            words += Patch(harmony, AccessTools.Method(table, "LocalizeString"), nameof(Texts.AfterLocalize), false, "text looked up", typeof(Texts));
            words += Patch(harmony, AccessTools.Method(table, "HasKey"), nameof(Texts.AfterHasKey), false, "text key checked", typeof(Texts));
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

        var video = 0;
        if (HookVideo.Value)
        {
            var binding = typeof(KingArt.UI.DataBindingItems.InGameHud.MVVM.VideoPlayerBinding);
            video += Patch(harmony, AccessTools.Method(binding, "PlayMovie"), nameof(Hooks.BeforeMovie), true, "movie played");
        }

        var garrison = 0;
        if (HookGarrison.Value)
        {
            var engine = typeof(Assets.Code.BattlePlan.BattlePlanSystem);
            garrison += Patch(harmony, AccessTools.Method(engine, "Init"), nameof(Garrison.AfterInit), false, "mission script set up", typeof(Garrison));
            // One per-tick hook is enough: the first of these that is safe to hook is used.
            var tick = Patch(harmony, AccessTools.Method(engine, "NextTick"), nameof(Garrison.AfterTick), false, "mission tick", typeof(Garrison));
            if (tick == 0)
            {
                tick = Patch(harmony, AccessTools.Method(engine, "Prepare"), nameof(Garrison.AfterTick), false, "mission tick prepared", typeof(Garrison));
            }

            if (tick == 0)
            {
                tick = Patch(harmony, AccessTools.Method(engine, "UpdateActions"), nameof(Garrison.AfterUpdate), false, "mission actions updated", typeof(Garrison));
            }

            garrison += tick;
        }

        try
        {
            AddComponent<TestRunner>();
        }
        catch (Exception e)
        {
            Log.LogWarning($"[{Name}] the test aid was not added: {e.Message}");
        }

        CanAddEntry = AddEntry.Value && list >= 1 && block == 6;
        Log.LogInfo($"[{Name}] {Version} loaded. Hooks set: list {list} of 3, block {block} of 6, text {text} of 7, play mission {hide} of 3, video {video} of 1, garrison {garrison} of 2, words {words} of 2. " +
                    $"The entry will be added: {CanAddEntry}.");
    }

    /// <summary>
    /// Hooks one game method, after checking that it is safe to hook. A hook rewrites the first bytes of the
    /// method's machine code. Very small methods can share one piece of code with unrelated methods, or be
    /// too short to rewrite; hooking those breaks the game, so they are refused.
    /// </summary>
    private int Patch(Harmony harmony, MethodBase? target, string hook, bool before, string what, Type? owner = null)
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

            var method = new HarmonyMethod(owner ?? typeof(Hooks), hook);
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
    private static bool _videoSaid;
    private static bool _handBackSaid;
    private static CampaignSelectionViewModel? _screen;
    private static bool _filterSaid;
    private static bool _textSaid;
    private static readonly System.Collections.Generic.HashSet<string> Seen = new();

    // ---------- the campaign list ----------

    public static void WithManager(CampaignManager __instance) => Guard("campaign manager", () =>
        {
            Garrison.Manager = __instance;
            Ensure(__instance);
        });

    public static void BeforeScreenOpened(CampaignSelectionViewModel __instance) =>
        Guard("screen opened", () =>
        {
            _screen = __instance;
            Ensure(__instance._campaignManager);
        });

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
        // A mission of another campaign: a new entry of our own is made for it, so that campaign is left as it is.
        CampaignEntry? Elsewhere(string identifier)
        {
            for (var i = 0; i < configs.Count; i++)
            {
                var other = configs[i];
                var list = other?.Entries;
                if (other == null || list == null || other.Identifier == HelsreachPlugin.CampaignId)
                {
                    continue;
                }

                for (var j = 0; j < list.Count; j++)
                {
                    var entry = list[j]?.TryCast<CampaignEntry>();
                    if (entry != null && string.Equals(entry.Identifier, identifier, StringComparison.OrdinalIgnoreCase))
                    {
                        var made = new CampaignEntry();
                        made.ScenarioIdentifier = entry.ScenarioIdentifier;
                        made.RegionId = entry.RegionId;
                        Log($"missions: '{identifier}' is a mission of '{other.Identifier}' (region {entry.RegionId}); an entry of our own was made for it.");
                        return made;
                    }
                }
            }

            return null;
        }

        try
        {
            Shape(copy, Elsewhere);
        }
        catch (Exception e)
        {
            _startable = false;
            Report("missions", e);
        }

        configs.Add(copy);
        Log($"entry added: '{copy.Identifier}', a copy of '{source.Identifier}', order {copy.Order}. " +
            (CanStart(null) ? "Start Campaign will begin it." : "It cannot be started."));
    }

    private static bool _startable;
    private static int _startLines;

    /// <summary>True when Start Campaign may begin our campaign: the mission list was built and the player allows it.</summary>
    private static bool CanStart(string? what)
    {
        var can = _startable && HelsreachPlugin.AllowStart.Value;
        if (can && what != null && _startLines < 6)
        {
            _startLines++;
            Log($"start allowed ({what}): the game now begins the Helsreach campaign.");
        }

        return can;
    }

    /// <summary>
    /// Turns the copied campaign into ours: only the missions asked for, in order, the first starting at once and
    /// each later one opening when the one before it is won. The copied story (dialogs, films, decisions) is taken out.
    /// </summary>
    private static void Shape(CampaignConfigData copy, Func<string, CampaignEntry?> elsewhere)
    {
        _startable = false;
        var wanted = (HelsreachPlugin.Missions.Value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var entries = copy.Entries;
        if (entries == null || wanted.Length == 0)
        {
            Log("missions: none asked for, so the entry cannot be started.");
            return;
        }

        var found = new System.Collections.Generic.List<CampaignEntry>();
        foreach (var identifier in wanted)
        {
            CampaignEntry? match = null;
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i]?.TryCast<CampaignEntry>();
                if (entry != null && string.Equals(entry.Identifier, identifier, StringComparison.OrdinalIgnoreCase))
                {
                    match = entry;
                    break;
                }
            }

            match ??= elsewhere(identifier);
            if (match == null)
            {
                Log($"missions: '{identifier}' is not a mission of any campaign; left out.");
            }
            else if (!found.Contains(match))
            {
                found.Add(match);
            }
        }

        if (found.Count == 0)
        {
            Log("missions: none of the missions asked for was found, so the entry cannot be started.");
            return;
        }

        entries._list.Clear();
        string? previous = null;
        var names = new System.Text.StringBuilder();
        foreach (var entry in found)
        {
            var conditions = new CampaignEntryUnlockConditionList();
            if (previous != null)
            {
                var after = new Assets.Code.Campaign.Conditions.CampaignScenarioEntryUnlockedCondition();
                after.ScenarioIdentifier = previous;
                conditions.Add(after);
            }

            entry.UnlockConditions = conditions;
            entry.AutoStart = previous == null;
            entry.NotPlayable = false;
            entries.Add(entry);
            names.Append(previous == null ? string.Empty : ", ").Append(entry.Identifier);
            previous = entry.Identifier;
        }

        var dialogs = copy.Dialogs?.Count ?? 0;
        var movies = copy.Movies?.Count ?? 0;
        var decisions = copy.Decisions?.Count ?? 0;
        copy.Dialogs?._list?.Clear();
        copy.Movies?._list?.Clear();
        copy.Decisions?._list?.Clear();
        _startable = true;
        Log($"missions: {found.Count} in order: {names}. Taken out of the copy: {dialogs} dialogs, {movies} films, {decisions} decisions.");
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

            _screen = screen;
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
            ShowVideo(IsOurs(selected));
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
        SetIfDifferent(card.CampaignDescription, HelsreachPlugin.DescriptionText, value => card.CampaignDescription = value);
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

    // ---------- the entry's own video ----------

    private static KingArt.UI.DataBindingItems.InGameHud.MVVM.VideoPlayerBinding? _binding;
    private static Il2CppSystem.Collections.Generic.List<SubtitlesParser.Classes.SubtitleItem>? _gameSubtitles;
    private static bool _ownVideoOn;
    private static bool _bindingSaid;

    /// <summary>
    /// The menu's video player is about to load a campaign's video. The game only does this when the video
    /// differs from the one before, so this is also where the player itself is found and kept.
    /// </summary>
    public static bool BeforeMovie(KingArt.UI.DataBindingItems.InGameHud.MVVM.VideoPlayerBinding __instance, ref Il2CppTask __result)
    {
        try
        {
            if (__instance == null || __instance.VideoPlayer == null)
            {
                return true;
            }

            _binding = __instance;
            if (!_bindingSaid)
            {
                _bindingSaid = true;
                Log($"video: the menu's player is found. The game's name for the video it is loading: '{__instance._sourceURL}'.");
            }

            if (IsOurs(_screen?._selectedCampaign) && HelsreachPlugin.PreviewVideoPath != null)
            {
                ShowVideo(true);
                __result = Il2CppTask.CompletedTask;
                return false; // the game's own video is not loaded over ours
            }

            ShowVideo(false);
            return true;
        }
        catch (Exception e)
        {
            Report("video", e);
            return true;
        }
    }

    private static UnityEngine.Video.VideoPlayer? _player;
    private static int _playerSearches;
    private static bool _playersSaid;

    /// <summary>
    /// Finds the card's video player among the video players the menu holds, when the game's own loading call
    /// has not shown it to us. The first search writes every player it sees to the log.
    /// </summary>
    private static UnityEngine.Video.VideoPlayer? FindPlayer()
    {
        try
        {
            if (_player != null && _player.gameObject.activeInHierarchy)
            {
                return _player;
            }
        }
        catch
        {
            // the player we kept is gone; look again
        }

        _player = null;
        if (_playerSearches >= 60)
        {
            return null;
        }

        _playerSearches++;
        var all = UnityEngine.Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<UnityEngine.Video.VideoPlayer>());
        UnityEngine.Video.VideoPlayer? best = null;
        var bestScore = 0;
        var say = !_playersSaid;
        for (var i = 0; i < all.Length; i++)
        {
            var candidate = all[i]?.TryCast<UnityEngine.Video.VideoPlayer>();
            var owner = candidate?.gameObject;
            if (candidate == null || owner == null)
            {
                continue;
            }

            var path = owner.name;
            var parent = owner.transform.parent;
            for (var depth = 0; depth < 5 && parent != null; depth++)
            {
                path = parent.name + "/" + path;
                parent = parent.parent;
            }

            var active = owner.activeInHierarchy;
            var score = (active ? 2 : 0) + (candidate.isPlaying ? 1 : 0) +
                        (path.Contains("ampaign", StringComparison.Ordinal) ? 4 : 0) +
                        (path.Contains("ideo", StringComparison.Ordinal) ? 1 : 0);
            if (say)
            {
                Log($"video: a player at '{path}' active={active} playing={candidate.isPlaying} clip='{candidate.clip?.name}' source={candidate.source}");
            }

            if (active && score > bestScore)
            {
                best = candidate;
                bestScore = score;
            }
        }

        if (say && all.Length > 0)
        {
            _playersSaid = true;
            Log($"video: {all.Length} players seen; chosen: '{best?.gameObject.name}'.");
        }

        _player = best;
        return best;
    }

    /// <summary>Puts our file on the menu's player, or hands the player back to the game. Safe to call often.</summary>
    private static void ShowVideo(bool ours)
    {
        if (!ours && !_ownVideoOn)
        {
            return;
        }

        var player = _binding?.VideoPlayer ?? FindPlayer();
        if (player == null)
        {
            return;
        }

        var file = ours ? HelsreachPlugin.PreviewVideoPath : null;
        if (file != null)
        {
            if (_ownVideoOn && player.url == file)
            {
                return;
            }

            player.Stop();
            player.source = UnityEngine.Video.VideoSource.Url;
            player.url = file;
            player.isLooping = true;
            player.Play();
            _ownVideoOn = true;

            // The copied campaign's subtitles do not belong to our video. They are put aside, not thrown away.
            var controller = _screen?.VideoControllerViewModel;
            if (controller != null)
            {
                _gameSubtitles ??= controller._subtitles;
                controller._subtitles = new Il2CppSystem.Collections.Generic.List<SubtitlesParser.Classes.SubtitleItem>();
                controller.CurrentSubtitleText = string.Empty;
                controller.SecondCurrentSubtitleText = string.Empty;
            }

            if (!_videoSaid)
            {
                _videoSaid = true;
                Log($"video: playing '{HelsreachPlugin.PreviewVideoName}' on the Helsreach card.");
                try
                {
                    Log($"video: sound: output={player.audioOutputMode} tracks={player.controlledAudioTrackCount} direct mute={player.GetDirectAudioMute(0)} direct volume={player.GetDirectAudioVolume(0)}.");
                }
                catch (Exception e)
                {
                    Log("video: the player's sound settings could not be read (" + e.GetType().Name + ").");
                }
            }

            return;
        }

        if (ours && !_videoSaid)
        {
            _videoSaid = true;
            Log($"video: no file '{HelsreachPlugin.PreviewVideoName}' in the plugin's folder, so the copied campaign's video plays.");
        }

        if (!_ownVideoOn)
        {
            return;
        }

        // Hand the player back the way it was: the game's last clip is still on it.
        _ownVideoOn = false;
        player.Stop();
        player.url = string.Empty;
        player.source = UnityEngine.Video.VideoSource.VideoClip;
        player.isLooping = false;
        player.Play();
        var gameController = _screen?.VideoControllerViewModel;
        if (gameController != null && _gameSubtitles != null)
        {
            gameController._subtitles = _gameSubtitles;
        }

        _gameSubtitles = null;
        if (!_handBackSaid)
        {
            _handBackSaid = true;
            Log("video: another campaign is selected; the player is handed back to the game.");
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

        if (CanStart("initiate"))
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

            if (CanStart(what))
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
