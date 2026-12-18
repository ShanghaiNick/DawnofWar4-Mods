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
    private static BattlePlanSystem? _system;
    private static int _reportAt;
    private static float _startedAt;
    private static int _rawLines;
    private static readonly List<(string What, SpawnUnitScriptingAction? Action)> Orders = new();

    // ---------- hooks ----------

    public static void AfterInit(BattlePlanSystem __instance, ScenarioConfig scenarioConfig, BattleSlotsConfig battleSlotsConfig) =>
        Guard("mission script set up", () =>
        {
            _scenario = scenarioConfig?.Identifier ?? string.Empty;
            _slots = battleSlotsConfig ?? scenarioConfig?.BattleSlotsConfig;
            _spawned = false;
            _calls = 0;
            _reportAt = 0;
            _system = __instance;
            Orders.Clear();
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
        if (!_armed)
        {
            return;
        }

        if (_spawned)
        {
            if (_reportAt > 0)
            {
                Guard("mission report", () =>
                {
                    _calls++;
                    if ((tick >= 0 ? tick : _calls) >= _reportAt)
                    {
                        _reportAt = 0;
                        After();
                    }
                });
            }

            return;
        }

        Guard("mission tick", () =>
        {
            _calls++;
            var now = tick >= 0 ? tick : _calls;
            if (_calls == 1)
            {
                _startedAt = Time.realtimeSinceStartup;
                if (tick > 5)
                {
                    // A mission loaded from a save starts past its first ticks: its garrison is already in the save.
                    _spawned = true;
                    Log($"garrison: the mission starts at tick {tick} (loaded from a save). Nothing placed.");
                    return;
                }
            }

            var at = HelsreachPlugin.GarrisonTick.Value;
            if (now < at || now % 20 != 0)
            {
                return;
            }

            // A unit given to the player before the mission has put its own forces on the map ends the
            // mission at once as a victory (the enemy has nothing yet). So wait for the player's own units.
            var middle = Report("before", Slots(), true);
            if (middle == null && now < at + HelsreachPlugin.GarrisonWait.Value)
            {
                return;
            }

            _spawned = true;
            Log($"garrison: mission tick {tick} (call {_calls}), {Time.realtimeSinceStartup - _startedAt:0} seconds into the mission. " +
                (middle == null ? "The player's units were not seen in time." : "The player's units are on the map."));
            ListLoaded("in the mission");
            Place();
            _reportAt = now + 40;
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
        var middle = Report("before", slots);
        if (middle.HasValue && player.ChosenFaction == Faction.SpaceMarine)
        {
            origin = middle.Value;
            Log($"garrison: the player's units stand around ({origin.X:0.0}, {origin.Y:0.0}); the garrison is placed beside them.");
        }
        else
        {
            Log($"garrison: the player's units could not be found; placing at the side's start ({origin.X:0.0}, {origin.Y:0.0}).");
        }

        PlaceSquad(player.BattleSlotId, origin);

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
            Orders.Add(($"garrison unit '{identifier}'", action.TryCast<SpawnUnitScriptingAction>()));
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

    // ---------- the main squad and its Reclusiarch ----------

    private static void PlaceSquad(BattleSlotId slot, Vector2D origin)
    {
        if (!HelsreachPlugin.SquadEnabled.Value)
        {
            return;
        }

        var unit = (HelsreachPlugin.SquadUnit.Value ?? string.Empty).Trim();
        if (unit.Length > 0)
        {
            SpawnOwn(unit, slot, new Vector2D(origin.X, origin.Y - HelsreachPlugin.GarrisonOffset.Value),
                HelsreachPlugin.SquadVeterancy.Value, HelsreachPlugin.SquadModels.Value, HelsreachPlugin.SquadTitle.Value);
        }

        // The Emperor's Champion: one knight on his own, built on the same unit as the squad.
        var champion = (HelsreachPlugin.ChampionUnit.Value ?? string.Empty).Trim();
        if (champion.Length > 0)
        {
            SpawnOwn(champion, slot, new Vector2D(origin.X + 5f, origin.Y - HelsreachPlugin.GarrisonOffset.Value),
                HelsreachPlugin.ChampionVeterancy.Value, HelsreachPlugin.ChampionModels.Value, HelsreachPlugin.ChampionName.Value);
        }
    }

    private static void SpawnOwn(string identifier, BattleSlotId slot, Vector2D spot, int veterancy, int models, string what)
    {
        try
        {
            var config = new SpawnUnitScriptingActionConfig();
            config.UnitIdentifier = identifier;
            config.BattleSlotId = slot;
            config.PositionType = EntitySpawnPosition.WorldPosition;
            config.Position = spot;
            if (veterancy > 0)
            {
                config.VeterancyLevel = veterancy;
            }

            if (models > 0)
            {
                config.ModelCount = models;
            }

            var action = config.GetAction();
            action.Execute(null);
            Orders.Add(($"{what} ('{identifier}')", action.TryCast<SpawnUnitScriptingAction>()));
            Log($"squad: {what} ('{identifier}') asked for at ({spot.X:0.0}, {spot.Y:0.0}) for the player, veterancy {veterancy}, models {models}. The game took the order without an error.");
        }
        catch (Exception e)
        {
            Log($"squad: {what} ('{identifier}') was NOT placed: {e.GetType().Name}: {Short(e.Message)}");
        }
    }

    // ---------- proof: what is on the map ----------

    private static void After()
    {
        foreach (var (what, action) in Orders)
        {
            try
            {
                var ids = action?.EntityIds;
                var list = new List<string>();
                if (ids != null)
                {
                    for (var i = 0; i < ids.Count && i < 30; i++)
                    {
                        list.Add(ids[i].ToString());
                    }
                }

                Log($"proof: {what}: {(ids == null ? "no entity list" : ids.Count + " entities on the map (ids " + string.Join(", ", list) + ")")}.");
            }
            catch (Exception e)
            {
                Log($"proof: {what}: the entity list could not be read ({e.GetType().Name}).");
            }
        }

        Report("after", Slots());
    }

    /// <summary>
    /// Writes what each side has on the map to mission_report_(when).txt beside the plugin, and returns the
    /// middle of the Space Marine player's units. The mission's script groups are the source: every unit the
    /// mission script placed is in one.
    /// </summary>
    private static Vector2D? Report(string when, List<BattleSlotConfig> slots, bool quiet = false)
    {
        var system = _system;
        if (system == null)
        {
            return null;
        }

        List<(int Group, string Name, int Id, int Slot, string Identifier, float X, float Y)> all;
        try
        {
            all = AllEntities(system);
        }
        catch (Exception e)
        {
            if (!quiet || _errors++ < 3)
            {
                Log($"report {when}: the mission's script groups could not be read: {e.GetType().Name}: {Short(e.Message)}");
            }

            return null;
        }

        var player = slots.FirstOrDefault(s => s.ChosenFaction == Faction.SpaceMarine && s.Active);
        // The player's units: the members of the group the game keeps for the side ("<side name> All Units")
        // that are on the map (a unit still held in reserve sits at 0, 0).
        var ownGroup = (player?.DisplayName ?? string.Empty) + " All Units";
        var own = all.Where(e => e.Name == ownGroup && e.Identifier.StartsWith("unit_", StringComparison.OrdinalIgnoreCase)
                                 && (Math.Abs(e.X) > 0.01f || Math.Abs(e.Y) > 0.01f) && Math.Abs(e.X) < 5000f && Math.Abs(e.Y) < 5000f)
            .GroupBy(e => e.Id).Select(g => g.First()).ToList();
        var enemyOnMap = all.Any(e => e.Identifier.Contains("_ork_", StringComparison.OrdinalIgnoreCase));
        Vector2D? middle = own.Count > 0 && enemyOnMap ? new Vector2D(own.Average(e => e.X), own.Average(e => e.Y)) : null;
        if (quiet && middle == null)
        {
            return null;
        }

        var text = new StringBuilder();
        text.AppendLine($"Scenario {_scenario}, {when} the garrison was placed. Written by {HelsreachPlugin.Name} {HelsreachPlugin.Version}.");
        text.AppendLine("Each line: entity id | unit or structure | position | the script groups it is in");
        foreach (var slot in all.Select(e => e.Slot).Distinct().OrderBy(s => s))
        {
            var mine = all.Where(e => e.Slot == slot).GroupBy(e => e.Id).ToList();
            var config = slots.FirstOrDefault(s => (int)s.BattleSlotId == slot);
            text.AppendLine();
            text.AppendLine($"SLOT {slot} {config?.ChosenFaction.ToString() ?? "?"}: {mine.Count} entities");
            foreach (var g in mine)
            {
                var e = g.First();
                text.AppendLine($"  {e.Id} | {e.Identifier} | ({e.X:0.0}, {e.Y:0.0}) | {string.Join(", ", g.Select(x => x.Name + "#" + x.Group).Distinct())}");
            }

            if (!quiet)
            {
                Log($"report {when}: slot {slot} {config?.ChosenFaction.ToString() ?? "?"}: {mine.Count} entities. " +
                    string.Join(", ", mine.GroupBy(g => g.First().Identifier).OrderByDescending(g => g.Count()).Select(g => g.Count() + " x " + g.Key).Take(8)));
            }
        }

        try
        {
            var folder = Path.GetDirectoryName(typeof(HelsreachPlugin).Assembly.Location) ?? ".";
            File.WriteAllText(Path.Combine(folder, $"mission_report_{when}.txt"), text.ToString());
        }
        catch (Exception e)
        {
            Log("report: the file could not be written: " + e.GetType().Name);
        }

        return middle;
    }

    private static List<(int Group, string Name, int Id, int Slot, string Identifier, float X, float Y)> AllEntities(BattlePlanSystem system)
    {
        var result = new List<(int, string, int, int, string, float, float)>();
        var groups = system.GetAllScriptGroups();
        if (groups == null)
        {
            return result;
        }

        foreach (var pair in groups)
        {
            var group = pair.Value;
            if (group == null || group.MembersCount == 0)
            {
                continue;
            }

            var members = group.MemberEntityIds;
            if (members == null)
            {
                continue;
            }

            var data = new Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppSystem.ValueTuple<BattleSlotId, string, Vector2D>>();
            system.GetScriptGroupEntityData(pair.Key, data);
            var name = group.Identifier ?? string.Empty;
            for (var i = 0; i < members.Count; i++)
            {
                var id = members[i];
                if (data.ContainsKey(id))
                {
                    var one = data[id];
                    // The interop reads this record's slot and position wrongly, so they are read from its
                    // memory: slot (4 bytes), padding, the identifier's pointer, then X and Y.
                    var raw = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_unbox(one.Pointer);
                    var slot = System.Runtime.InteropServices.Marshal.ReadInt32(raw, 0);
                    var x = BitConverter.Int32BitsToSingle(System.Runtime.InteropServices.Marshal.ReadInt32(raw, 16));
                    var y = BitConverter.Int32BitsToSingle(System.Runtime.InteropServices.Marshal.ReadInt32(raw, 20));
                    if (_rawLines < 3)
                    {
                        _rawLines++;
                        var bytes = new byte[32];
                        System.Runtime.InteropServices.Marshal.Copy(raw, bytes, 0, 32);
                        Log($"raw record of entity {id} ({one.Item2}): {BitConverter.ToString(bytes)} -> slot {slot}, ({x:0.0}, {y:0.0})");
                    }

                    result.Add((pair.Key, name, id, slot, one.Item2 ?? string.Empty, x, y));
                }
            }
        }

        return result;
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