using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Assets.Code.BattlePlan;
using Assets.Code.Campaign;
using Il2CppInterop.Runtime;
using KingArt.BattleLib.BattlePlan;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Factions;
using KingArt.Data;
using UnityEngine;
using Vectrics;

namespace Dow4Mods.Helsreach;

/// <summary>
/// The allied garrison: at the start of a Helsreach mission, puts Imperial Guard units and turrets on the map
/// with the game's own mission-script spawn actions. Also writes the identifiers of every unit and structure
/// the game has loaded to a text file beside the plugin, so they can be named in the config.
/// </summary>
internal static class Garrison
{
    internal static CampaignManager? Manager;

    private static string _scenario = string.Empty;
    private static BattleSlotsConfig? _slots;
    private static bool _spawned;
    private static bool _armed;
    private static int _calls;
    private static int _errors;
    private static int _listedUnits;

    // ---------- hooks ----------

    public static void AfterInit(BattlePlanSystem __instance, ScenarioConfig scenarioConfig, BattleSlotsConfig battleSlotsConfig) =>
        Guard("mission script set up", () =>
        {
            _scenario = scenarioConfig?.Identifier ?? string.Empty;
            _slots = battleSlotsConfig ?? scenarioConfig?.BattleSlotsConfig;
            _spawned = false;
            _calls = 0;
            var campaign = CurrentCampaign();
            _armed = HelsreachPlugin.GarrisonEnabled.Value
                     && campaign == HelsreachPlugin.CampaignId
                     && Wanted(_scenario);
            Log($"mission script set up: scenario '{_scenario}', campaign '{campaign}'. Garrison will be placed: {_armed}.");
            LogSlots();
        });

    public static void AfterTick(BattlePlanSystem __instance, int tick) => Step(tick);

    public static void AfterUpdate(BattlePlanSystem __instance) => Step(-1);

    private static void Step(int tick)
    {
        if (_spawned || !_armed)
        {
            return;
        }

        Guard("mission tick", () =>
        {
            _calls++;
            var at = HelsreachPlugin.GarrisonTick.Value;
            if (tick >= 0)
            {
                // A mission loaded from a save starts past this tick, so its garrison is not placed twice.
                if (tick < at)
                {
                    return;
                }

                if (tick > at + 5)
                {
                    _spawned = true;
                    Log($"garrison: the mission is already at tick {tick} (loaded from a save?). Nothing placed.");
                    return;
                }
            }
            else if (_calls < at)
            {
                return;
            }

            _spawned = true;
            Log($"garrison: mission tick {tick} (call {_calls}).");
            ListLoaded("in the mission");
            Place();
        });
    }

    // ---------- placing ----------

    private static void Place()
    {
        var slots = Slots();
        if (slots.Count == 0)
        {
            Log("garrison: the mission's sides could not be read. Nothing placed.");
            return;
        }

        var player = slots.FirstOrDefault(s => s.ChosenFaction == Faction.SpaceMarine && s.Active) ?? slots[0];
        var ally = slots.FirstOrDefault(s => s.Pointer != player.Pointer && s.Active
                                             && s.ChosenTeam == player.ChosenTeam
                                             && (int)s.BattleSlotId > 0);
        var wantAlly = !string.Equals(HelsreachPlugin.GarrisonSide.Value, "player", StringComparison.OrdinalIgnoreCase);
        var owner = wantAlly && ally != null ? ally : player;
        Log(ally == null
            ? "garrison: this mission has no second side on the player's team, so the garrison is given to the player's own side."
            : $"garrison: the player's team has a second side, slot {(int)ally.BattleSlotId} ('{ally.DisplayName}'). The garrison goes to {(owner.Pointer == ally.Pointer ? "that side" : "the player's own side")}.");

        var origin = player.CameraStartPosition;
        Log($"garrison: the player's start is at ({origin.X:0.0}, {origin.Y:0.0}), slot {(int)player.BattleSlotId}.");

        var unit = PickUnit();
        if (unit != null)
        {
            var count = Math.Max(1, HelsreachPlugin.GarrisonUnitCount.Value);
            for (var i = 0; i < count; i++)
            {
                var spot = new Vector2D(origin.X + HelsreachPlugin.GarrisonOffset.Value + i * 3f, origin.Y);
                SpawnUnit(unit, owner.BattleSlotId, spot);
            }
        }

        var structure = PickStructure();
        if (structure != null)
        {
            var spot = new Vector2D(origin.X - HelsreachPlugin.GarrisonOffset.Value, origin.Y + 4f);
            SpawnStructure(structure, owner.BattleSlotId, spot);
        }
    }

    private static void SpawnUnit(string identifier, BattleSlotId slot, Vector2D spot)
    {
        try
        {
            var config = new SpawnUnitScriptingActionConfig();
            Log($"garrison: a new unit spawn starts as: models={config.ModelCount} veterancy={config.VeterancyLevel} health={config.HealthPercent}% " +
                $"model='{config.ModelIdentifier}' slot={(int)config.BattleSlotId} shown as={(int)config.VisualBattleSlot} position type={config.PositionType} faction deploy={config.UseFactionDeploy}.");
            config.UnitIdentifier = identifier;
            config.BattleSlotId = slot;
            config.PositionType = EntitySpawnPosition.WorldPosition;
            config.Position = spot;
            if (config.HealthPercent <= 0)
            {
                config.HealthPercent = 100;
            }

            var action = config.GetAction();
            action.Execute(null);
            Log($"garrison: unit '{identifier}' asked for at ({spot.X:0.0}, {spot.Y:0.0}) for slot {(int)slot}. The game took the order without an error.");
        }
        catch (Exception e)
        {
            Log($"garrison: unit '{identifier}' was NOT placed: {e.GetType().Name}: {Short(e.Message)}");
        }
    }

    private static void SpawnStructure(string identifier, BattleSlotId slot, Vector2D spot)
    {
        try
        {
            var config = new SpawnStructureScriptingActionConfig();
            config.StructureIdentifier = identifier;
            config.BattleSlotId = slot;
            config.PositionType = EntitySpawnPosition.WorldPosition;
            config.Position = spot;
            config.SkipTransitionAnimation = true;
            var action = config.GetAction();
            action.Execute(null);
            Log($"garrison: structure '{identifier}' asked for at ({spot.X:0.0}, {spot.Y:0.0}) for slot {(int)slot}. The game took the order without an error.");
        }
        catch (Exception e)
        {
            Log($"garrison: structure '{identifier}' was NOT placed: {e.GetType().Name}: {Short(e.Message)}");
        }
    }

    // ---------- choosing what to place ----------

    private static string? PickUnit()
    {
        var named = (HelsreachPlugin.GarrisonUnit.Value ?? string.Empty).Trim();
        if (named.Length > 0)
        {
            return named;
        }

        var guard = Units().Where(u => u.Faction == Faction.ImperialGuard)
            .Select(u => u.Identifier ?? string.Empty).Where(id => id.StartsWith("unit_", StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
        if (guard.Count == 0)
        {
            Log("garrison: no Imperial Guard unit is loaded in this mission, and none is named in [Garrison] Unit. No unit placed.");
            return null;
        }

        var best = guard.OrderByDescending(id => Score(id, UnitWords)).ThenBy(id => id.Length).First();
        Log($"garrison: {guard.Count} Imperial Guard units are loaded. Chosen: '{best}'. Others: {string.Join(", ", guard.Where(id => id != best).Take(12))}");
        return best;
    }

    private static string? PickStructure()
    {
        var named = (HelsreachPlugin.GarrisonStructure.Value ?? string.Empty).Trim();
        if (named.Length > 0)
        {
            return named;
        }

        var turrets = Structures().Select(s => s.Identifier ?? string.Empty)
            .Where(id => id.Length > 0 && Score(id, StructureWords) > 0 && !StructureNot.Any(w => id.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .Distinct().ToList();
        if (turrets.Count == 0)
        {
            Log("garrison: no turret-like structure is loaded in this mission, and none is named in [Garrison] Structure. No structure placed.");
            return null;
        }

        var best = turrets.OrderByDescending(id => Score(id, StructureWords)).ThenBy(id => id.Length).First();
        Log($"garrison: {turrets.Count} turret-like structures are loaded. Chosen: '{best}'. Others: {string.Join(", ", turrets.Where(id => id != best).Take(12))}");
        return best;
    }

    private static readonly (string Word, int Points)[] UnitWords =
    {
        ("guardsm", 6), ("infantry", 5), ("shock", 4), ("trooper", 4), ("cadian", 3), ("squad", 2), ("kasrkin", 1),
    };

    private static readonly (string Word, int Points)[] StructureWords =
    {
        ("lastalon", 8), ("lascannon", 7), ("hammerfall", 6), ("tarantula", 6), ("turret", 5), ("heavybolter", 4), ("emplacement", 3), ("bunker", 2),
    };

    private static readonly string[] StructureNot = { "_ork_", "_nec_", "_adm_", "wreck", "destroyed", "ghost", "ruin" };

    private static int Score(string identifier, (string Word, int Points)[] words) =>
        words.Where(w => identifier.Contains(w.Word, StringComparison.OrdinalIgnoreCase)).Sum(w => w.Points);

    // ---------- reading the game ----------

    private static List<UnitData> Units()
    {
        var result = new List<UnitData>();
        var found = Resources.FindObjectsOfTypeAll(Il2CppType.Of<UnitData>());
        if (found == null)
        {
            return result;
        }

        foreach (var one in found)
        {
            var unit = one?.TryCast<UnitData>();
            if (unit != null)
            {
                result.Add(unit);
            }
        }

        return result;
    }

    private static List<StructureData> Structures()
    {
        var result = new List<StructureData>();
        var found = Resources.FindObjectsOfTypeAll(Il2CppType.Of<StructureData>());
        if (found == null)
        {
            return result;
        }

        foreach (var one in found)
        {
            var structure = one?.TryCast<StructureData>();
            if (structure != null)
            {
                result.Add(structure);
            }
        }

        return result;
    }

    private static List<BattleSlotConfig> Slots()
    {
        var result = new List<BattleSlotConfig>();
        var slots = _slots;
        if (slots == null)
        {
            return result;
        }

        try
        {
            var all = slots.BattleSlotConfigs?.Cast<Il2CppSystem.Collections.Generic.List<BattleSlotConfig>>();
            if (all != null)
            {
                for (var i = 0; i < all.Count; i++)
                {
                    var one = all[i];
                    if (one != null)
                    {
                        result.Add(one);
                    }
                }
            }
        }
        catch (Exception e)
        {
            Log("the full list of sides could not be read (" + e.GetType().Name + "); using the playable ones.");
        }

        if (result.Count == 0)
        {
            var playable = slots.GetPlayableBattleSlotConfigs();
            if (playable != null)
            {
                for (var i = 0; i < playable.Count; i++)
                {
                    var one = playable[i];
                    if (one != null)
                    {
                        result.Add(one);
                    }
                }
            }
        }

        return result;
    }

    private static void LogSlots()
    {
        foreach (var s in Slots())
        {
            Log($"  side: slot {(int)s.BattleSlotId} active={s.Active} faction={s.ChosenFaction} team={(int)s.ChosenTeam} player id={s.AssignedPlayerId} " +
                $"name='{s.DisplayName}' start=({s.CameraStartPosition.X:0.0}, {s.CameraStartPosition.Y:0.0}) stratagems={s.EnableStratagems} production off={s.DisableProduction}");
        }
    }

    private static string CurrentCampaign()
    {
        try
        {
            return Manager?.CurrentCampaignState?.CurrentCampaignIdentifier ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static bool Wanted(string scenario)
    {
        var list = (HelsreachPlugin.GarrisonScenarios.Value ?? string.Empty)
            .Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        return list.Count == 0 || list.Any(s => string.Equals(s, scenario, StringComparison.OrdinalIgnoreCase));
    }

    // ---------- the list of units and structures ----------

    /// <summary>Writes every loaded unit and structure identifier to a file beside the plugin, when there are more than last time.</summary>
    internal static void ListLoaded(string when)
    {
        if (!HelsreachPlugin.GarrisonList.Value)
        {
            return;
        }

        try
        {
            var units = Units();
            var structures = Structures();
            if (units.Count + structures.Count <= _listedUnits)
            {
                return;
            }

            _listedUnits = units.Count + structures.Count;
            var text = new StringBuilder();
            text.AppendLine($"Units and structures the game had loaded {when}. Written by {HelsreachPlugin.Name} {HelsreachPlugin.Version}.");
            text.AppendLine();
            text.AppendLine($"UNITS ({units.Count}): identifier | faction | base unit | models");
            foreach (var u in units.OrderBy(u => u.Faction.ToString()).ThenBy(u => u.Identifier))
            {
                text.AppendLine($"{u.Identifier} | {u.Faction} | {u.BaseUnitIdentifier} | {Models(u)}");
            }

            text.AppendLine();
            text.AppendLine($"STRUCTURES ({structures.Count}): identifier");
            foreach (var s in structures.OrderBy(s => s.Identifier))
            {
                text.AppendLine(s.Identifier);
            }

            var folder = Path.GetDirectoryName(typeof(HelsreachPlugin).Assembly.Location) ?? ".";
            File.WriteAllText(Path.Combine(folder, "units_and_structures.txt"), text.ToString());
            var byFaction = string.Join(", ", units.GroupBy(u => u.Faction.ToString()).Select(g => g.Key + " " + g.Count()));
            Log($"list: {units.Count} units ({byFaction}) and {structures.Count} structures loaded {when}; written to units_and_structures.txt beside the plugin.");
        }
        catch (Exception e)
        {
            Log("list: the units and structures could not be listed: " + e.GetType().Name + ": " + Short(e.Message));
        }
    }

    private static string Models(UnitData unit)
    {
        try
        {
            var models = unit.Models;
            if (models == null || models.Count == 0)
            {
                return string.Empty;
            }

            var parts = new List<string>();
            for (var i = 0; i < models.Count; i++)
            {
                var m = models[i];
                if (m != null)
                {
                    parts.Add($"{m.Amount} x {m.Model?.name}");
                }
            }

            return string.Join(", ", parts);
        }
        catch
        {
            return "?";
        }
    }

    // ---------- helpers ----------

    private static string Short(string? text)
    {
        var line = (text ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ');
        return line.Length > 300 ? line.Substring(0, 300) : line;
    }

    private static void Guard(string where, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            if (_errors++ < 8)
            {
                HelsreachPlugin.Logger.LogError($"[{HelsreachPlugin.Name}] {where}: {e.GetType().Name}: {Short(e.Message)}");
            }
        }
    }

    private static void Log(string line) => HelsreachPlugin.Logger.LogInfo($"[{HelsreachPlugin.Name}] {line}");
}

/// <summary>
/// A test aid, off unless [Test] AutoStart is set: begins the Helsreach campaign from the main menu without a
/// click, so a build can be tried unattended. Each such start writes a new Helsreach save.
/// </summary>
public sealed class TestRunner : MonoBehaviour
{
    private float _seenAt = -1f;
    private float _stepAt;
    private int _step;
    private Il2CppSystem.Threading.Tasks.Task<bool>? _prepared;

    public TestRunner(IntPtr pointer) : base(pointer)
    {
    }

    public void Update()
    {
        if (_step > 3 || !HelsreachPlugin.TestAutoStart.Value)
        {
            return;
        }

        try
        {
            var manager = Garrison.Manager;
            if (manager == null)
            {
                return;
            }

            var now = Time.realtimeSinceStartup;
            if (_seenAt < 0f)
            {
                _seenAt = now;
                return;
            }

            if (_step == 0)
            {
                if (now - _seenAt < HelsreachPlugin.TestAutoStartDelay.Value)
                {
                    return;
                }

                Garrison.ListLoaded("at the main menu");
                var config = manager.GetCampaignConfig(HelsreachPlugin.CampaignId);
                if (config == null)
                {
                    _step = 9;
                    Say("the Helsreach campaign is not in the game's list. Nothing started.");
                    return;
                }

                Say($"creating a new Helsreach campaign without a click ([Test] AutoStart). In a campaign now: {manager.IsInCampaign}.");
                _prepared = manager.InitializeNewCampaign(config, GameDifficulty.Normal);
                _step = 1;
                _stepAt = now;
                return;
            }

            if (_step == 1)
            {
                if (_prepared != null && !_prepared.IsCompleted && now - _stepAt < 60f)
                {
                    return;
                }

                Say($"the new campaign was created: done={_prepared?.IsCompleted} failed={_prepared?.IsFaulted} result={(_prepared != null && _prepared.IsCompleted && !_prepared.IsFaulted ? _prepared.Result.ToString() : "?")}. Starting it.");
                manager.InitiateSingleplayerGame(HelsreachPlugin.CampaignId, GameDifficulty.Normal, null);
                _step = 2;
                _stepAt = now;
                return;
            }

            if (_step == 2 && now - _stepAt > 25f)
            {
                Say($"25 seconds on: in a campaign={manager.IsInCampaign}, on the campaign map={manager.IsInCampaignWorldMap}, mission='{manager.CurrentCampaignState?.CurrentMission}'.");
                _step = 9;
            }
        }
        catch (Exception e)
        {
            _step = 9;
            HelsreachPlugin.Logger.LogError($"[{HelsreachPlugin.Name}] test: the campaign could not be started: {e.GetType().Name}: {e.Message}");
        }
    }

    private static void Say(string line) => HelsreachPlugin.Logger.LogInfo($"[{HelsreachPlugin.Name}] test: {line}");
}