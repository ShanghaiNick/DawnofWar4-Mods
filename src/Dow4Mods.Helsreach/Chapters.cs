using System;
using System.Collections.Generic;
using System.Linq;

namespace Dow4Mods.Helsreach;

/// <summary>One battle of the campaign: the game's mission it is played on, our own name for it, and what stands with the player.</summary>
internal sealed class Chapter
{
    public string Scenario = string.Empty;
    public string Title = string.Empty;
    public string Blurb = string.Empty;

    /// <summary>Allied units placed in a line between the player and the enemy, by the game's identifiers.</summary>
    public string[] Units = Array.Empty<string>();

    /// <summary>Turrets and other emplacements placed in front of that line.</summary>
    public string[] Structures = Array.Empty<string>();

    /// <summary>The call-ins the player gets. Empty: the ones in the config.</summary>
    public string[] CallIns = Array.Empty<string>();

    /// <summary>Titans that walk with the allied line, when the mod that adds them is installed. Without it: nothing.</summary>
    public string[] Titans = Array.Empty<string>();

    /// <summary>Titan call-ins the player gets on top of the others, when the mod that adds them is installed.</summary>
    public string[] TitanCallIns = Array.Empty<string>();

    /// <summary>Guard squads that stand as a second rank behind the allied line, when the mod that adds them is installed. Without it: nothing.</summary>
    public string[] GuardUnits = Array.Empty<string>();

    /// <summary>An enemy war machine that waits before the enemy's lines in this chapter, larger and tougher than its kind. Empty: none.</summary>
    public string Boss = string.Empty;
    public string BossName = string.Empty;
    public float BossScale = 1f;
    public float BossHealth = 100f;

    /// <summary>For a map whose sides are not the ones this story needs: the faction the player's side becomes, and the faction of every side against it. Empty: as the map has them.</summary>
    public string PlayerFaction = string.Empty;
    public string EnemyFaction = string.Empty;
}

/// <summary>
/// The campaign's battles in order: the siege of a hive city from the first assault on its walls to the last
/// stand. The names and words are the mod's own.
/// </summary>
internal static class Chapters
{
    private const string Guard = "unit_imp_guardsman_lasgun_default";
    private const string Shock = "unit_imp_guardsman_shocktroop-lasgun";
    private const string Veterans = "unit_imp_veteran_default";
    private const string Sentinel = "unit_imp_sentinel_multilas_default";
    private const string SentinelMissile = "unit_imp_sentinel_missile";
    private const string Tank = "unit_imp_rogaldorntank_oppressor_default";
    private const string Skitarii = "unit_adm_skiranger_galvrifle_default";
    private const string Vanguard = "unit_adm_skivanguard_radium_default";
    private const string Kastelan = "unit_adm_kastelan_incencomb_default";
    private const string Dunecrawler = "unit_adm_dunecrawler_eradicbeamer_default";

    private const string LasTurret = "bdg_spm_turretsmall_twinlastalon_s1";
    private const string BolterTurret = "bdg_spm_turretsmall_twinhvybolter_tls";
    private const string Bunker = "bdg_spm_turretlarge_base_s1";
    private const string FlameBunker = "bdg_spm_turretlarge_heavyflamer_s1";
    private const string CognisLascannon = "bdg_adm_turretsmall_cognislascannon_s1";
    private const string CognisStubber = "bdg_adm_turretsmall_cognishvystubber_s1";
    private const string Artillery = "bdg_imp_ordnance_bombast_s1";

    // The Titans of the God Machines mod (Nexus Mods, Dawn of War IV mod 63), by the identifiers that mod gives
    // them. They are used only when that mod is installed; nothing of it is part of this one.
    private const string Warhound = "unit_warhound";
    private const string Reaver = "unit_reaver";
    private const string CallWarhound = "strat_warhound";
    private const string CallReaver = "strat_reaver";
    private const string CallWarlord = "strat_warlord";

    // The Guard squads of the Astra Militarum mod (github.com/NVG-Games/dow4-astra-militarum), by the identifiers that
    // mod gives them. They are used only when that mod is installed and switched on; nothing of it is part of this one.
    private const string Kasrkin = "unit_imp_kasrkin_skm";
    private const string SpecialWeapons = "unit_imp_specialweapons_skm";
    private const string CommandSquad = "unit_imp_commandsquad_skm";
    private const string Commissar = "unit_imp_commissar_skm";
    private const string PlasmaSentinel = "unit_imp_sentinel_plasmacannon_skm";

    private const string BombingRun = "strat_spm_attack_bombingrun";
    private const string OrbitalStrike = "strat_spm_attack_orbitalbeam";
    private const string Reveal = "strat_spm_util_globalreveal";
    private const string Terminators = "strat_spm_reinforce_terminator";

    internal static readonly Chapter[] All =
    {
        new Chapter
        {
            // The desert opening (Nick, 12-19: the downed ship they go into the desert to retrieve): a march to the wreck.
            Scenario = "DesertWasteland_NoMansLand_c00m02_AngelsoftheEmperor",
            Title = "Prologue. The Fallen Ship",
            Blurb = "A ship lies broken in the ash wastes beyond the walls, and what it carried must not be left to the greenskins. Cross the wastes and reach the wreck.",
            Units = new[] { Guard, Sentinel },
            CallIns = new[] { BombingRun },
        },
        new Chapter
        {
            // The game's wave-defence map "Tomb of Iron": the stand at the wreck. Its sides are changed for this story.
            Scenario = "DesertWasteland_BarrenFrontline_WaveDefense_03",
            Title = "I. The Iron Tomb",
            Blurb = "The wreck is found, and so are the greenskins. Hold the crash site until what it carried is brought out.",
            Units = new[] { Guard, Veterans, Sentinel },
            Structures = new[] { LasTurret, BolterTurret },
            CallIns = new[] { BombingRun },
            GuardUnits = new[] { SpecialWeapons },
            PlayerFaction = "SpaceMarine",
            EnemyFaction = "Ork",
        },
        new Chapter
        {
            Scenario = "HiveCity_HighStratum_c02m14_HiveCityDefence",
            Title = "II. The Walls",
            Blurb = "The horde reaches the hive. Guard regiments and gun lines hold the outer wall; the knights hold where the line breaks.",
            Units = new[] { Guard, Guard, Guard, Guard, Shock, Sentinel },
            Structures = new[] { LasTurret, Bunker, CognisLascannon, BolterTurret, LasTurret, Bunker, Artillery },
            CallIns = new[] { BombingRun, OrbitalStrike },
            GuardUnits = new[] { CommandSquad, Commissar, Kasrkin, SpecialWeapons },
        },
        new Chapter
        {
            Scenario = "HiveCity_Slums_c04m02_Beachhead",
            Title = "III. The Docks",
            Blurb = "The enemy lands behind the wall. Take the waterfront back before the landing becomes a second front.",
            Units = new[] { Guard, Guard, Veterans },
            Structures = new[] { LasTurret, BolterTurret },
            CallIns = new[] { BombingRun, OrbitalStrike },
            GuardUnits = new[] { Kasrkin, Kasrkin },
        },
        new Chapter
        {
            Scenario = "HiveCity_Manufactorum_c02m13_ManufactorumDefence",
            Title = "IV. The Forge",
            Blurb = "The forges that arm the city must not fall. The priests of Mars stand with the crusade.",
            Units = new[] { Skitarii, Skitarii, Vanguard, Kastelan },
            Structures = new[] { CognisLascannon, CognisStubber, CognisLascannon, Bunker },
            CallIns = new[] { BombingRun, Reveal },
            Titans = new[] { Warhound },
        },
        new Chapter
        {
            Scenario = "HiveCity_Manufactorum_c02m15_ManofactorumCounterattack",
            Title = "V. The Counter-stroke",
            Blurb = "Out of the forges and into the enemy camps. Break their works before they are turned on the hive.",
            Units = new[] { Skitarii, Vanguard, Dunecrawler },
            Structures = new[] { CognisLascannon, BolterTurret },
            CallIns = new[] { BombingRun, OrbitalStrike, Terminators },
            Titans = new[] { Reaver },
            TitanCallIns = new[] { CallWarhound },
        },
        new Chapter
        {
            Scenario = "HiveCity_HighStratum_c02m16_HiveCityCounterattack",
            Title = "VI. Engines of War",
            Blurb = "Armour and god-machines take the avenues, and the greenskins bring an engine of their own to pull them down. Walk with the Titans, and keep the horde off their flanks.",
            Units = new[] { Guard, Guard, Tank, SentinelMissile, Sentinel },
            Structures = new[] { LasTurret, Bunker, Artillery },
            CallIns = new[] { BombingRun, OrbitalStrike, Terminators },
            Titans = new[] { Warhound, Reaver },
            TitanCallIns = new[] { CallReaver, CallWarlord },
            GuardUnits = new[] { CommandSquad, PlasmaSentinel },
            Boss = "unit_ork_gorkanaut_megashoota_default",
            BossName = "Gork's Hammer",
            BossScale = 1.8f,
            BossHealth = 800f,
        },
        new Chapter
        {
            // The cathedral streets, from the game's two-player skirmish map on the High Stratum ground.
            Scenario = "HiveCity_HighStratum_mp_2p_01",
            Title = "VII. The Avenue of Saints",
            Blurb = "The last road to the temple runs between the shrines. Take it back street by street before the horde closes it.",
            Units = new[] { Guard, Guard, Shock, Tank },
            Structures = new[] { LasTurret, Bunker },
            CallIns = new[] { BombingRun, OrbitalStrike, Terminators },
            GuardUnits = new[] { Kasrkin, Commissar },
            PlayerFaction = "SpaceMarine",
            EnemyFaction = "Ork",
        },
        new Chapter
        {
            Scenario = "HiveCity_HighStratum_c02m17_TheAideOfRavens_Marshal",
            Title = "VIII. The Last Temple",
            Blurb = "Everything that still stands falls back to holy ground. No step further.",
            Units = new[] { Guard, Guard, Shock, Veterans, Tank },
            Structures = new[] { LasTurret, FlameBunker, Bunker, BolterTurret, LasTurret, CognisLascannon },
            CallIns = new[] { BombingRun, OrbitalStrike, Terminators, Reveal },
            GuardUnits = new[] { CommandSquad, Commissar, Kasrkin, Kasrkin, SpecialWeapons },
        },
    };

    internal static string DefaultMissions => string.Join(",", All.Select(c => c.Scenario));

    internal static Chapter? For(string? scenario) =>
        string.IsNullOrEmpty(scenario) ? null : All.FirstOrDefault(c => string.Equals(c.Scenario, scenario, StringComparison.OrdinalIgnoreCase));

    /// <summary>The campaign's battles as a list for the card's description, in the order they are played.</summary>
    internal static string Listing(IEnumerable<string> scenarios)
    {
        var lines = scenarios.Select(For).Where(c => c != null).Select(c => c!.Title).ToList();
        return lines.Count == 0 ? string.Empty : string.Join("   ", lines);
    }
}