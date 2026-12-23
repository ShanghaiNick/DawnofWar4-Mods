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
    private static int _watchUntil;
    private static string _lastWatch = string.Empty;
    private static float _startedAt;
    private static int _rawLines;
    private static readonly List<(string What, SpawnUnitScriptingAction? Action)> Orders = new();

    // ---------- hooks ----------

    public static void AfterInit(BattlePlanSystem __instance, BattlePlanConfig battlePlanConfig, ScenarioConfig scenarioConfig, BattleSlotsConfig battleSlotsConfig) =>
        Guard("mission script set up", () =>
        {
            _scenario = scenarioConfig?.Identifier ?? string.Empty;
            _slots = battleSlotsConfig ?? scenarioConfig?.BattleSlotsConfig;
            _spawned = false;
            _calls = 0;
            _reportAt = 0;
            _system = __instance;
            Regalia.Reset();
            _reclusiarchAt = null;
            Orders.Clear();
            var campaign = CurrentCampaign();
            _armed = HelsreachPlugin.GarrisonEnabled.Value
                     && campaign == HelsreachPlugin.CampaignId
                     && Wanted(_scenario);
            Log($"mission script set up: scenario '{_scenario}', campaign '{campaign}'. Garrison will be placed: {_armed}.");
            LogSlots();
            if (campaign == HelsreachPlugin.CampaignId)
            {
                Guard("tutorial films", () => MarkTutorialsSeen(battlePlanConfig));
            }

            DumpScript(battlePlanConfig);
            DumpOutcomes(scenarioConfig);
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
            Guard("ork waves", () => Waves(tick));
            Guard("enemy war machine", BossStep);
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
            else if (_watchUntil > 0)
            {
                Guard("mission watch", () =>
                {
                    _calls++;
                    var now = tick >= 0 ? tick : _calls;
                    if (now > _watchUntil)
                    {
                        _watchUntil = 0;
                    }
                    else if (now % 40 == 0)
                    {
                        if (_picturesAt > 0 && now >= _picturesAt)
                        {
                            _picturesAt = 0;
                            Guard("pictures", TakePictures);
                        }

                        if (_proofAt > 0 && now >= _proofAt)
                        {
                            _proofAt = 0;
                            Guard("call-in proof", CallInProof);
                        }

                        Watch(now);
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
            _watchUntil = HelsreachPlugin.GarrisonList.Value || HelsreachPlugin.Pictures.Value ? now + 2400 : 0;
            _picturesAt = HelsreachPlugin.Pictures.Value ? now + 160 : 0;
            _proofAt = string.IsNullOrWhiteSpace(HelsreachPlugin.CallInProof.Value) ? 0 : now + 320;
        });
    }
    /// <summary>Writes the mission's own script, as the game describes it, to a file beside the plugin.</summary>
    private static void DumpScript(BattlePlanConfig? plan)
    {
        if (plan == null || !HelsreachPlugin.GarrisonList.Value)
        {
            return;
        }

        try
        {
            var text = plan.CreateDump() ?? string.Empty;
            var folder = Path.Combine(Path.GetDirectoryName(typeof(HelsreachPlugin).Assembly.Location) ?? ".", "mission_scripts");
            Directory.CreateDirectory(folder);
            var name = string.Concat((_scenario.Length > 0 ? _scenario : plan.Identifier ?? "mission").Select(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_'));
            File.WriteAllText(Path.Combine(folder, name + ".txt"), text);
            Log($"mission script: {text.Length} characters written to mission_scripts beside the plugin, as '{name}.txt'.");
        }
        catch (Exception e)
        {
            Log("mission script: it could not be written: " + e.GetType().Name + ": " + Short(e.Message));
        }
    }

    /// <summary>Writes the mission's win and loss conditions (they live in the scenario, not in the script) to a file.</summary>
    private static void DumpOutcomes(ScenarioConfig? scenario)
    {
        if (scenario == null || !HelsreachPlugin.GarrisonList.Value)
        {
            return;
        }

        try
        {
            var settings = new Newtonsoft.Json.JsonSerializerSettings();
            settings.TypeNameHandling = Newtonsoft.Json.TypeNameHandling.Auto;
            settings.ReferenceLoopHandling = Newtonsoft.Json.ReferenceLoopHandling.Ignore;
            var text = Newtonsoft.Json.JsonConvert.SerializeObject(scenario.TeamConfigs.Cast<Il2CppSystem.Object>(), Newtonsoft.Json.Formatting.Indented, settings) ?? string.Empty;
            var folder = Path.Combine(Path.GetDirectoryName(typeof(HelsreachPlugin).Assembly.Location) ?? ".", "mission_scripts");
            Directory.CreateDirectory(folder);
            var name = string.Concat((_scenario.Length > 0 ? _scenario : scenario.Identifier ?? "mission").Select(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_'));
            File.WriteAllText(Path.Combine(folder, name + ".outcomes.txt"), text);
            Log($"mission outcomes: {text.Length} characters written to mission_scripts, as '{name}.outcomes.txt'.");
        }
        catch (Exception e)
        {
            Log("mission outcomes: they could not be written: " + e.GetType().Name + ": " + Short(e.Message));
        }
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

        var player = PlayerSlot(slots) ?? slots[0];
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
        if (middle.HasValue)
        {
            origin = middle.Value;
            Log($"garrison: the player's units stand around ({origin.X:0.0}, {origin.Y:0.0}); the garrison is placed beside them.");
        }
        else
        {
            Log($"garrison: the player's units could not be found; placing at the side's start ({origin.X:0.0}, {origin.Y:0.0}).");
        }

        TitanSpots.Clear();
        PlaceSquad(player.BattleSlotId, origin);
        PlaceTrials(player.BattleSlotId, origin);
        _pictureOf = origin;
        var chapter = HelsreachPlugin.ChapterGarrisons.Value ? Chapters.For(_scenario) : null;
        GiveCallIns(player.BattleSlotId, WithTitanCallIns(chapter));
        if (chapter != null && (chapter.Units.Length > 0 || chapter.Structures.Length > 0))
        {
            PlaceLine(chapter, owner.BattleSlotId, player, origin, slots);
            return;
        }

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

    /// <summary>
    /// A chapter's defence: its allied units in a row between the player's force and the enemy, and its turrets in
    /// a row in front of them. The enemy's direction is read from where the enemy stands on the map.
    /// </summary>
    private static Vector2D? _pictureOf;
    private static Vector2D? _pictureOfLine;

    /// <summary>Close pictures of the Reclusiarch from four sides (a test aid).</summary>
    internal static void HeroPictures(string tag)
    {
        var hero = Regalia.Entity >= 0 ? WhereIs(ReclusiarchGroupSuid, Regalia.Entity) : null;
        if (!hero.HasValue)
        {
            return;
        }

        var folder = Path.Combine(Path.GetDirectoryName(typeof(HelsreachPlugin).Assembly.Location) ?? ".", "pictures");
        Directory.CreateDirectory(folder);
        var ground = Regalia.Ground;
        var at = new Vector3(hero.Value.X, ground + 1.5f, -hero.Value.Y);
        Lens.Ask(at, Path.Combine(folder, "reclusiarch_" + tag + "_a.png"), 4.2f, 2.6f, 0f);
        Lens.Ask(at, Path.Combine(folder, "reclusiarch_" + tag + "_b.png"), 4.2f, 2.6f, 180f);
        Lens.Ask(at, Path.Combine(folder, "reclusiarch_" + tag + "_c.png"), 4.2f, 2.6f, 90f);
        Lens.Ask(at, Path.Combine(folder, "reclusiarch_" + tag + "_d.png"), 4.2f, 2.6f, 270f);
        var head = new Vector3(hero.Value.X, ground + 2.5f, -hero.Value.Y);
        Lens.Ask(head, Path.Combine(folder, "reclusiarch_" + tag + "_e.png"), 2.0f, 0.9f, 180f);
        Lens.Ask(head, Path.Combine(folder, "reclusiarch_" + tag + "_f.png"), 2.0f, 0.9f, 135f);
    }

    /// <summary>The test aid of [Test] Pictures: close pictures of the squad and of the allied line.</summary>
    private static void TakePictures()
    {
        if (!HelsreachPlugin.Pictures.Value || !_pictureOf.HasValue)
        {
            return;
        }

        var folder = Path.Combine(Path.GetDirectoryName(typeof(HelsreachPlugin).Assembly.Location) ?? ".", "pictures");
        Directory.CreateDirectory(folder);
        var name = string.Concat(_scenario.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_'));
        // A unit at (X, Y) on the map stands at (X, height, -Y) in the world.
        var squad = new Vector3(_pictureOf.Value.X, Regalia.Ground, -_pictureOf.Value.Y);
        Lens.Ask(squad, Path.Combine(folder, name + "_squad_close.png"), 8f, 8f);
        Lens.Ask(squad, Path.Combine(folder, name + "_squad_wide.png"), 30f, 24f);
        HeroPictures("0");
        Guard("trials", ReportTrials);
        if (_waveTitans > 0)
        {
            Lens.Ask(new Vector3(_waveFrom.X, Regalia.Ground + 2f, -_waveFrom.Y), Path.Combine(folder, name + "_wave.png"), 60f, 40f);
            var marching = new Vector3((_waveFrom.X + _waveTo.X) / 2f, 0f, -(_waveFrom.Y + _waveTo.Y) / 2f);
            Log($"waves: Ork models near the gathering place: {Regalia.Near(new Vector3(_waveFrom.X, 0f, -_waveFrom.Y), 30f, false)}");
            Log($"waves: models near the halfway point to the line: {Regalia.Near(marching, 30f, false)}");
        }

        for (var i = 0; i < TitanSpots.Count; i++)
        {
            var (what, where) = TitanSpots[i];
            var look = new Vector3(where.X, Regalia.Ground + 8f, -where.Y);
            Lens.Ask(look, Path.Combine(folder, $"{name}_titan_{i + 1}_{what}.png"), 60f, 40f);
            Log($"god-machines: models near where '{what}' was asked for: {Regalia.Near(new Vector3(where.X, 0f, -where.Y), 25f, false)}");
        }

        if (_pictureOfLine.HasValue)
        {
            var line = new Vector3(_pictureOfLine.Value.X, Regalia.Ground, -_pictureOfLine.Value.Y);
            Lens.Ask(line, Path.Combine(folder, name + "_line.png"), 38f, 30f);
        }
    }

    private static void PlaceLine(Chapter chapter, BattleSlotId owner, BattleSlotConfig player, Vector2D origin, List<BattleSlotConfig> slots)
    {
        float dx = 1f, dy = 0f;
        var foeCounts = new Dictionary<int, int>();
        Vector2D? foeMiddle = null;
        _waveTitans = 0;
        _bossWord = string.Empty;
        var system = _system;
        if (system != null)
        {
            var foes = slots.Where(s => s.Active && (int)s.BattleSlotId > 0 && s.ChosenTeam != player.ChosenTeam).Select(s => (int)s.BattleSlotId).ToHashSet();
            var seen = new HashSet<int>();
            float sx = 0f, sy = 0f;
            var count = 0;
            foreach (var e in AllEntities(system))
            {
                if (foes.Contains(e.Slot) && (Math.Abs(e.X) > 0.5f || Math.Abs(e.Y) > 0.5f) && seen.Add(e.Id))
                {
                    sx += e.X;
                    sy += e.Y;
                    count++;
                    foeCounts[e.Slot] = foeCounts.TryGetValue(e.Slot, out var had) ? had + 1 : 1;
                }
            }

            if (count > 0)
            {
                foeMiddle = new Vector2D(sx / count, sy / count);
                var tx = sx / count - origin.X;
                var ty = sy / count - origin.Y;
                var length = (float)Math.Sqrt(tx * tx + ty * ty);
                if (length > 1f)
                {
                    dx = tx / length;
                    dy = ty / length;
                }

                Log($"garrison: {count} enemy units and buildings are on the map, their middle {length:0} away; the line faces ({dx:0.00}, {dy:0.00}).");
            }
            else
            {
                Log("garrison: no enemy is on the map yet; the line faces east.");
            }
        }

        float px = -dy, py = dx;
        var forward = HelsreachPlugin.GarrisonOffset.Value;
        for (var i = 0; i < chapter.Units.Length; i++)
        {
            var across = (i - (chapter.Units.Length - 1) / 2f) * 7f;
            SpawnUnit(chapter.Units[i], owner, new Vector2D(origin.X + dx * forward + px * across, origin.Y + dy * forward + py * across));
        }

        for (var i = 0; i < chapter.Structures.Length; i++)
        {
            var across = (i - (chapter.Structures.Length - 1) / 2f) * 8f;
            SpawnStructure(chapter.Structures[i], owner, new Vector2D(origin.X + dx * (forward + 9f) + px * across, origin.Y + dy * (forward + 9f) + py * across));
        }

        if (chapter.GuardUnits.Length > 0 && HelsreachPlugin.AstraMilitarum.Value)
        {
            // The Astra Militarum mod's squads stand as a second rank, one step behind the line.
            var here = chapter.GuardUnits.Where(KnownUnit).ToList();
            for (var i = 0; i < here.Count; i++)
            {
                var across = (i - (here.Count - 1) / 2f) * 7f;
                SpawnUnit(here[i], owner, new Vector2D(origin.X + dx * (forward - 7f) + px * across, origin.Y + dy * (forward - 7f) + py * across));
            }

            Log(here.Count > 0
                ? $"garrison: astra militarum: {string.Join(", ", here)} asked for as a second rank behind the line, for slot {(int)owner}."
                : $"garrison: astra militarum: none of {string.Join(", ", chapter.GuardUnits.Distinct())} is in this game (the Astra Militarum mod adds them, when it is switched on); the line stands without them.");
        }

        if (chapter.Titans.Length > 0 && HelsreachPlugin.GodMachines.Value)
        {
            // Titans stand on the flanks of the line, well clear of it: first to the right, the next to the left.
            var here = chapter.Titans.Where(KnownUnit).ToList();
            var half = Math.Max(0, chapter.Units.Length - 1) / 2f * 7f;
            for (var i = 0; i < here.Count; i++)
            {
                var across = (i % 2 == 0 ? 1f : -1f) * (half + 20f + (i / 2) * 24f);
                var stand = new Vector2D(origin.X + dx * forward + px * across, origin.Y + dy * forward + py * across);
                SpawnUnit(here[i], owner, stand);
                TitanSpots.Add((here[i], stand));
            }

            Log(here.Count > 0
                ? $"garrison: god-machines: {string.Join(", ", here)} asked for on the flanks of the line, for slot {(int)owner}."
                : $"garrison: god-machines: none of {string.Join(", ", chapter.Titans)} is in this game (the God Machines mod adds them); the line stands without them.");
        }

        if (HelsreachPlugin.FilmCamera.Value.Trim().Length > 0)
        {
            var lineX = origin.X + dx * forward;
            var lineY = origin.Y + dy * forward;
            Film.Point("squad", origin.X, origin.Y);
            Film.Point("line", lineX, lineY);
            if (foeMiddle.HasValue)
            {
                Film.Point("foe", foeMiddle.Value.X, foeMiddle.Value.Y);
                Film.Point("mid", (lineX + foeMiddle.Value.X) / 2f, (lineY + foeMiddle.Value.Y) / 2f);
                Film.Point("near", lineX + (foeMiddle.Value.X - lineX) * 0.2f, lineY + (foeMiddle.Value.Y - lineY) * 0.2f);
            }

            for (var i = 0; i < TitanSpots.Count; i++)
            {
                var (_, where) = TitanSpots[i];
                Film.Point($"titan{i + 1}", where.X, where.Y);
            }

            Film.Begin();
        }

        if ((TitanSpots.Count > 0 || HelsreachPlugin.FilmWaves.Value) && foeMiddle.HasValue && foeCounts.Count > 0 && HelsreachPlugin.Waves.Value)
        {
            // [Test] FilmWaves: the waves come in a chapter without Titans too, counted as one Titan's worth.
            _waveTitans = Math.Max(1, TitanSpots.Count);
            _waveSlot = (BattleSlotId)foeCounts.OrderByDescending(p => p.Value).First().Key;
            _waveFrom = foeMiddle.Value;
            _waveTo = new Vector2D(origin.X + dx * forward, origin.Y + dy * forward);
            _waveNumber = 0;
            _waveNext = -1;
            _waveOrderAt = 0;
            Log($"waves: {_waveTitans} Titan(s) stand with the line, so the Orks (slot {(int)_waveSlot}) will come in waves from ({_waveFrom.X:0.0}, {_waveFrom.Y:0.0}) against ({_waveTo.X:0.0}, {_waveTo.Y:0.0}).");
        }

        if (chapter.Boss.Length > 0 && foeMiddle.HasValue && foeCounts.Count > 0)
        {
            if (KnownUnit(chapter.Boss))
            {
                // It waits a third of the way from the enemy's middle towards the line, then walks on it.
                var foe = (BattleSlotId)foeCounts.OrderByDescending(p => p.Value).First().Key;
                var at = new Vector2D(foeMiddle.Value.X + (origin.X - foeMiddle.Value.X) * 0.33f, foeMiddle.Value.Y + (origin.Y - foeMiddle.Value.Y) * 0.33f);
                SpawnOwn(chapter.Boss, foe, at, 3, 0, chapter.BossName, BossGroup, "Helsreach_Boss", chapter.BossHealth, "buff_damagereduction_tier2");
                var parts = chapter.Boss.Split('_');
                _bossWord = parts.Length > 2 ? parts[2] : chapter.Boss;
                _bossScale = chapter.BossScale;
                _bossName = chapter.BossName;
                _bossTo = new Vector2D(origin.X + dx * forward, origin.Y + dy * forward);
                _bossClock = 0;
                _bossSeen = false;
                _bossDrawn = false;
                Log($"boss: {chapter.BossName} ('{chapter.Boss}') asked for at ({at.X:0.0}, {at.Y:0.0}) for slot {(int)foe}: health {chapter.BossHealth:0} percent, drawn at {chapter.BossScale:0.0} times its size.");
            }
            else
            {
                Log($"boss: '{chapter.Boss}' is not in this game; the chapter is played without it.");
            }
        }

        _pictureOfLine = new Vector2D(origin.X + dx * (forward + 4f), origin.Y + dy * (forward + 4f));
        Log($"garrison: chapter '{chapter.Title}': {chapter.Units.Length} allied units and {chapter.Structures.Length} emplacements asked for, for slot {(int)owner}.");
    }

    // ---------- call-ins ----------

    private static int _proofAt;
    private static int _picturesAt;
    private static BattleSlotId _callInSlot;

    private static readonly List<(string What, Vector2D Where)> TitanSpots = new();

    // ---- The enemy's great war machine (Nick, 12-19: a Gorkanaut scaled larger and stronger) ----
    private const int BossGroup = 9410201;
    private static string _bossWord = string.Empty;
    private static string _bossName = string.Empty;
    private static float _bossScale = 1f;
    private static Vector2D _bossTo;
    private static int _bossClock;
    private static bool _bossSeen;
    private static bool _bossDrawn;

    private static void BossStep()
    {
        if (_bossWord.Length == 0 || ++_bossClock % 40 != 0)
        {
            return;
        }

        var members = GroupMembers(BossGroup);
        if (members.Count == 0)
        {
            if (_bossSeen)
            {
                Log($"boss: {_bossName} is destroyed.");
                _bossWord = string.Empty;
            }

            return;
        }

        var one = members[0];
        var drawn = Regalia.Enlarge(new Vector3(one.X, 0f, -one.Y), _bossWord, 8f, _bossScale);
        if (drawn && !_bossDrawn)
        {
            _bossDrawn = true;
            Log($"boss: {_bossName} came into sight at ({one.X:0.0}, {one.Y:0.0}) and its model was made {_bossScale:0.0} times its size.");
            if (HelsreachPlugin.Pictures.Value)
            {
                var folder = Path.Combine(Path.GetDirectoryName(typeof(Garrison).Assembly.Location) ?? ".", "pictures");
                Directory.CreateDirectory(folder);
                Lens.Ask(new Vector3(one.X, Regalia.Ground + 5f, -one.Y), Path.Combine(folder, "boss.png"), 34f, 24f);
            }
        }
        if (!_bossSeen)
        {
            _bossSeen = true;
            Log($"boss: {_bossName} stands at ({one.X:0.0}, {one.Y:0.0}); its model was {(drawn ? "found and made " + _bossScale.ToString("0.0") + " times its size" : "NOT found near it (it may be out of sight)")}.");
            try
            {
                var config = new AttackMoveToScriptingActionConfig();
                config.ScriptGroupSUID = BossGroup;
                config.Position = new IVector2ScriptingValue(new WorldScriptingPosition(_bossTo).BoxIl2CppObject().Pointer);
                config.GetAction().Execute(null);
                Log($"boss: {_bossName} ordered to attack towards ({_bossTo.X:0.0}, {_bossTo.Y:0.0}). The game took the order without an error.");
            }
            catch (Exception e)
            {
                Log($"boss: the marching order was NOT taken: {e.GetType().Name}: {Short(e.Message)}");
            }
        }
    }

    // ---- Ork waves while Titans stand with the line (Nick, 12-19) ----
    private const int WaveGroup = 9410200;
    private static int _waveTitans;
    private static int _waveNumber;
    private static int _waveNext;
    private static int _waveOrderAt;
    private static int _waveCheckAt;
    private static int _waveClock;
    private static BattleSlotId _waveSlot;
    private static Vector2D _waveFrom;
    private static Vector2D _waveTo;

    private static readonly string[] WaveMobs =
    {
        "unit_ork_choppaboy_choppa_default", "unit_ork_shootaboy_shoota_default", "unit_ork_choppaboy_choppa_default",
        "unit_ork_gretchin_blasta_default", "unit_ork_beastboy_choppa_default", "unit_ork_shootaboy_shoota_default",
        "unit_ork_stormboy_choppa_default", "unit_ork_choppaboy_choppa_default", "unit_ork_flashgitz_snazzgun_default",
        "unit_ork_squighogboy_standard_default", "unit_ork_bombsquig_standard_default",
    };

    private static readonly string[] WaveHeavies =
    {
        "unit_ork_meganob_kustomshoota_default", "unit_ork_deffdread_bigshoota_default", "unit_ork_gunwagon_kannon_default",
        "unit_ork_gorkanaut_megashoota_default",
    };

    private static void Waves(int tick)
    {
        Film.Step();
        if (_waveTitans <= 0)
        {
            return;
        }

        var now = tick >= 0 ? tick : ++_waveClock;
        if (_waveOrderAt > 0 && now >= _waveOrderAt)
        {
            _waveOrderAt = 0;
            WaveMarch();
            _waveCheckAt = now + 200;
        }

        if (_waveCheckAt > 0 && now >= _waveCheckAt)
        {
            // Proof that the wave marches: where its members stand some time after the order.
            _waveCheckAt = 0;
            var members = GroupMembers(WaveGroup);
            if (members.Count > 0)
            {
                var mx = members.Average(m => m.X);
                var my = members.Average(m => m.Y);
                var gone = Math.Sqrt((mx - _waveFrom.X) * (mx - _waveFrom.X) + (my - _waveFrom.Y) * (my - _waveFrom.Y));
                var left = Math.Sqrt((mx - _waveTo.X) * (mx - _waveTo.X) + (my - _waveTo.Y) * (my - _waveTo.Y));
                Log($"waves: 200 ticks after the order {members.Count} Orks of the waves are alive, their middle at ({mx:0.0}, {my:0.0}): {gone:0} from where they gathered, {left:0} from the line.");
            }
            else
            {
                Log("waves: 200 ticks after the order none of the wave is alive.");
            }
        }

        if (_waveNext < 0)
        {
            _waveNext = now + Math.Max(1, HelsreachPlugin.WavesFirst.Value);
            return;
        }

        var max = HelsreachPlugin.WavesMax.Value;
        if (now < _waveNext || (max > 0 && _waveNumber >= max))
        {
            return;
        }

        _waveNumber++;
        _waveNext = now + Math.Max(40, HelsreachPlugin.WavesEvery.Value);
        var mobs = WaveMobs.Where(KnownUnit).ToList();
        var heavies = WaveHeavies.Where(KnownUnit).ToList();
        if (mobs.Count == 0)
        {
            Log("waves: none of the Ork mobs is in this game; no wave comes.");
            _waveTitans = 0;
            return;
        }

        var grouped = false;
        try
        {
            grouped = MakeGroup(WaveGroup, "helsreach_ork_waves");
        }
        catch (Exception e)
        {
            Log($"waves: the script group could not be made ({e.GetType().Name}: {Short(e.Message)}); the wave comes without marching orders.");
        }

        var list = new List<string>();
        var count = Math.Max(1, HelsreachPlugin.WavesSquads.Value) * _waveTitans + Math.Max(0, HelsreachPlugin.WavesGrow.Value) * (_waveNumber - 1);
        for (var i = 0; i < count; i++)
        {
            list.Add(mobs[(i + _waveNumber) % mobs.Count]);
        }

        // Heavier things join as the waves go on: one for each Titan in every second wave, more of them later.
        if (heavies.Count > 0 && _waveNumber % 2 == 0)
        {
            for (var i = 0; i < _waveTitans * (_waveNumber / 2); i++)
            {
                list.Add(heavies[Math.Min(heavies.Count - 1, (i + _waveNumber / 2 - 1) % Math.Min(heavies.Count, 1 + _waveNumber / 2))]);
            }
        }

        var placed = 0;
        for (var i = 0; i < list.Count; i++)
        {
            var spot = new Vector2D(_waveFrom.X + ((i % 8) - 3.5f) * 5f, _waveFrom.Y + ((i / 8) - 1f) * 5f);
            if (SpawnWaveUnit(list[i], _waveSlot, spot, grouped))
            {
                placed++;
            }
        }

        _waveOrderAt = grouped ? now + 20 : 0;
        Log($"waves: wave {_waveNumber}: {placed} of {list.Count} Ork mobs and machines asked for at ({_waveFrom.X:0.0}, {_waveFrom.Y:0.0}) for slot {(int)_waveSlot} ({string.Join(", ", list.GroupBy(x => x).Select(g => g.Count() + " " + g.Key.Replace("unit_ork_", string.Empty)))}).");
    }

    private static bool SpawnWaveUnit(string identifier, BattleSlotId slot, Vector2D spot, bool grouped)
    {
        try
        {
            var config = new SpawnUnitScriptingActionConfig();
            if (grouped)
            {
                var groups = new Il2CppSystem.Collections.Generic.List<int>();
                groups.Add(WaveGroup);
                config.ScriptGroupSUIDs = groups;
            }

            config.UnitIdentifier = identifier;
            config.BattleSlotId = slot;
            config.PositionType = EntitySpawnPosition.WorldPosition;
            config.Position = spot;
            config.SpawnPosition = new IVector2ScriptingValue(new WorldScriptingPosition(spot).BoxIl2CppObject().Pointer);
            if (config.HealthPercent <= 0)
            {
                config.HealthPercent = 100;
            }

            config.GetAction().Execute(null);
            return true;
        }
        catch (Exception e)
        {
            Log($"waves: '{identifier}' was NOT placed: {e.GetType().Name}: {Short(e.Message)}");
            return false;
        }
    }

    /// <summary>Every Ork of the waves still alive marches on the line, fighting what it meets.</summary>
    private static void WaveMarch()
    {
        try
        {
            var config = new AttackMoveToScriptingActionConfig();
            config.ScriptGroupSUID = WaveGroup;
            config.Position = new IVector2ScriptingValue(new WorldScriptingPosition(_waveTo).BoxIl2CppObject().Pointer);
            config.GetAction().Execute(null);
            var members = _system != null && _system.GetScriptGroupBySUID(WaveGroup, out var group) && group != null ? group.MembersCount : -1;
            Log($"waves: wave {_waveNumber} ordered to attack towards ({_waveTo.X:0.0}, {_waveTo.Y:0.0}); {members} in the wave group. The game took the order without an error.");
        }
        catch (Exception e)
        {
            Log($"waves: the marching order was NOT taken: {e.GetType().Name}: {Short(e.Message)}");
        }
    }

    private static bool KnownUnit(string identifier) =>
        Units().Any(u => string.Equals(u.Identifier, identifier, StringComparison.OrdinalIgnoreCase));

    private static bool KnownStratagem(string identifier)
    {
        var found = Resources.FindObjectsOfTypeAll(Il2CppType.Of<StratagemData>());
        for (var i = 0; i < found.Length; i++)
        {
            var one = found[i];
            if (one != null && one.name != null && one.name.StartsWith(identifier, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The chapter's call-ins, with the Titan call-ins of the God Machines mod added when that mod is installed.</summary>
    private static string[]? WithTitanCallIns(Chapter? chapter)
    {
        if (chapter == null || chapter.TitanCallIns.Length == 0 || !HelsreachPlugin.GodMachines.Value)
        {
            return chapter?.CallIns;
        }

        // The mod's stratagems are not in memory until first used, so its unit being in the game counts as well.
        var extra = chapter.TitanCallIns.Where(s => KnownStratagem(s) || KnownUnit(s.Replace("strat_", "unit_"))).ToList();
        if (extra.Count == 0)
        {
            Log($"call-ins: none of {string.Join(", ", chapter.TitanCallIns)} is in this game (the God Machines mod adds them).");
            return chapter.CallIns;
        }

        var own = chapter.CallIns.Length > 0
            ? chapter.CallIns.ToList()
            : (HelsreachPlugin.CallIns.Value ?? string.Empty).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        own.AddRange(extra);
        return own.ToArray();
    }

    private static void GiveCallIns(BattleSlotId slot, string[]? ofChapter = null)
    {
        if (!HelsreachPlugin.CallInsEnabled.Value)
        {
            return;
        }

        var wanted = ofChapter != null && ofChapter.Length > 0
            ? ofChapter.ToList()
            : (HelsreachPlugin.CallIns.Value ?? string.Empty).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        if (wanted.Count == 0)
        {
            return;
        }

        try
        {
            var toggle = new ToggleStratagemsScriptingActionConfig();
            toggle.BattleSlotId = slot;
            toggle.Enable = true;
            toggle.GetAction().Execute(null);
            foreach (var one in wanted)
            {
                var status = new SetStratagemStatusScriptingActionConfig();
                status.BattleSlotId = slot;
                status.StratagemIdentifier = one;
                status.Status = KingArt.BattleLib.Actors.Stratagem.StratagemActor.StratagemLockStatus.Visible;
                status.GetAction().Execute(null);
            }

            _callInSlot = slot;
            Log($"call-ins: switched on for slot {(int)slot} and made visible: {string.Join(", ", wanted)}. The game took the orders without an error.");
        }
        catch (Exception e)
        {
            Log($"call-ins: NOT given: {e.GetType().Name}: {Short(e.Message)}");
        }
    }

    /// <summary>A test aid: one call-in fired at the enemy headquarters, to see it work without a click.</summary>
    private static void CallInProof()
    {
        var which = (HelsreachPlugin.CallInProof.Value ?? string.Empty).Trim();
        var system = _system;
        if (which.Length == 0 || system == null)
        {
            return;
        }

        var target = AllEntities(system).FirstOrDefault(e => e.Identifier.Contains("_hq_", StringComparison.OrdinalIgnoreCase) && e.Slot != (int)_callInSlot);
        if (target.Identifier == null)
        {
            Log("call-in proof: no enemy headquarters found to aim at.");
            return;
        }

        var spot = new Vector2D(target.X, target.Y);
        var config = new ExecuteStratagemScriptingActionConfig();
        config.BattleSlot = _callInSlot;
        config.StratagemIdentifier = which;
        config.ForceExecute = true;
        config.WithoutDelay = true;
        config.Position = new IVector2ScriptingValue(new WorldScriptingPosition(spot).BoxIl2CppObject().Pointer);
        config.GetAction().Execute(null);
        Log($"call-in proof: '{which}' ordered at ({spot.X:0.0}, {spot.Y:0.0}), on {target.Identifier}#{target.Id}. The game took the order without an error.");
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
            // The game reads the place from SpawnPosition; Position alone leaves the unit at the map's origin.
            config.SpawnPosition = new IVector2ScriptingValue(new WorldScriptingPosition(spot).BoxIl2CppObject().Pointer);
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
            // The game reads the place from SpawnPosition; Position alone leaves the unit at the map's origin.
            config.SpawnPosition = new IVector2ScriptingValue(new WorldScriptingPosition(spot).BoxIl2CppObject().Pointer);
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
        var knights = (HelsreachPlugin.SquadNames.Value ?? string.Empty).Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
        if (unit.Length > 0 && HelsreachPlugin.SquadSeparate.Value && knights.Count > 0)
        {
            // Every knight his own unit of one model, in a line, so each carries his own name and can fall alone.
            for (var i = 0; i < knights.Count; i++)
            {
                var x = origin.X + (i - (knights.Count - 1) / 2f) * 2.5f;
                SpawnOwn(unit, slot, new Vector2D(x, origin.Y - HelsreachPlugin.GarrisonOffset.Value),
                    HelsreachPlugin.SquadVeterancy.Value, 1, knights[i],
                    SquadGroupSuid, "Helsreach_SwordBrethren", HelsreachPlugin.SquadHealth.Value, HelsreachPlugin.SquadBuff.Value);
            }
        }
        else if (unit.Length > 0)
        {
            SpawnOwn(unit, slot, new Vector2D(origin.X, origin.Y - HelsreachPlugin.GarrisonOffset.Value),
                HelsreachPlugin.SquadVeterancy.Value, HelsreachPlugin.SquadModels.Value, HelsreachPlugin.SquadTitle.Value,
                SquadGroupSuid, "Helsreach_SwordBrethren", HelsreachPlugin.SquadHealth.Value, HelsreachPlugin.SquadBuff.Value);
        }

        // The Emperor's Champion: one knight on his own, built on the same unit as the squad.
        var champion = (HelsreachPlugin.ChampionUnit.Value ?? string.Empty).Trim();
        if (champion.Length > 0)
        {
            SpawnOwn(champion, slot, new Vector2D(origin.X, origin.Y - HelsreachPlugin.GarrisonOffset.Value - 3.5f),
                HelsreachPlugin.ChampionVeterancy.Value, HelsreachPlugin.ChampionModels.Value, HelsreachPlugin.ChampionName.Value,
                ChampionGroupSuid, "Helsreach_Champion", HelsreachPlugin.ChampionHealth.Value, HelsreachPlugin.ChampionBuff.Value);
        }

        // The Reclusiarch: one knight on foot; his crozius and skull helm are put on by Regalia.
        var reclusiarch = (HelsreachPlugin.GrimaldusUnit.Value ?? string.Empty).Trim();
        if (HelsreachPlugin.GrimaldusEnabled.Value && reclusiarch.Length > 0)
        {
            _reclusiarchAt = new Vector2D(origin.X + 4f, origin.Y - HelsreachPlugin.GarrisonOffset.Value - 3.5f);
            SpawnOwn(reclusiarch, slot, _reclusiarchAt.Value,
                HelsreachPlugin.GrimaldusVeterancy.Value, 1, HelsreachPlugin.GrimaldusName.Value,
                ReclusiarchGroupSuid, "Helsreach_Reclusiarch", HelsreachPlugin.GrimaldusHealth.Value, HelsreachPlugin.GrimaldusBuff.Value,
                (HelsreachPlugin.GrimaldusUnitModel.Value ?? string.Empty).Trim());
        }
    }

    private const int TrialGroupSuid = 9_410_100;
    private static readonly List<(string What, int Suid, Vector2D At)> TrialList = new();

    /// <summary>The test aid of [Test] Trials: units placed behind the squad so their models can be looked at.</summary>
    private static void PlaceTrials(BattleSlotId slot, Vector2D origin)
    {
        TrialList.Clear();
        var entries = (HelsreachPlugin.Trials.Value ?? string.Empty).Split(';').Select(e => e.Trim()).Where(e => e.Length > 0).ToList();
        for (var i = 0; i < entries.Count && i < 8; i++)
        {
            var parts = entries[i].Split(':').Select(x => x.Trim()).ToArray();
            var model = parts.Length > 1 ? parts[1] : string.Empty;
            var count = parts.Length > 2 && int.TryParse(parts[2], out var n) ? n : 0;
            var spot = new Vector2D(origin.X + (i - (entries.Count - 1) / 2f) * 7f, origin.Y - HelsreachPlugin.GarrisonOffset.Value - 10f);
            var suid = TrialGroupSuid + i;
            SpawnOwn(parts[0], slot, spot, 0, count, $"Trial {i + 1}", suid, $"Helsreach_Trial{i + 1}", 0f, string.Empty, model);
            TrialList.Add(($"trial {i + 1}: '{parts[0]}'{(model.Length > 0 ? " model '" + model + "'" : string.Empty)}{(count > 0 ? " count " + count : string.Empty)}", suid, spot));
        }
    }

    private static void ReportTrials()
    {
        if (TrialList.Count == 0)
        {
            return;
        }

        var text = new StringBuilder();
        text.AppendLine($"Trial units and the models that appeared for them. Written by {HelsreachPlugin.Name} {HelsreachPlugin.Version}.");
        var folder = Path.GetDirectoryName(typeof(HelsreachPlugin).Assembly.Location) ?? ".";
        var pictures = Path.Combine(folder, "pictures");
        Directory.CreateDirectory(pictures);
        for (var i = 0; i < TrialList.Count; i++)
        {
            var (what, suid, at) = TrialList[i];
            var members = GroupMembers(suid);
            var where = string.Join(", ", members.Select(m => $"#{m.Id} ({m.X:0.0}, {m.Y:0.0})"));
            var spot = members.Count > 0 ? new Vector3(members.Average(m => m.X), 0f, -members.Average(m => m.Y)) : new Vector3(at.X, 0f, -at.Y);
            var near = Regalia.Near(spot, 3.5f, false);
            Log($"{what}: {members.Count} entities in its group: {where}. Models there: {near}");
            text.AppendLine();
            text.AppendLine($"=== {what}: {members.Count} entities: {where}");
            text.Append(Regalia.Near(spot, 3.5f, true));
            if (HelsreachPlugin.Pictures.Value)
            {
                var look = new Vector3(spot.x, 0.9f, spot.z);
                Lens.Ask(look, Path.Combine(pictures, $"trial_{i + 1}_a.png"), 4.2f, 3.0f, 0f);
                Lens.Ask(look, Path.Combine(pictures, $"trial_{i + 1}_b.png"), 4.2f, 3.0f, 180f);
            }
        }

        File.WriteAllText(Path.Combine(folder, "trials.txt"), text.ToString());
    }

    internal const int ReclusiarchGroupSuid = 9_410_003;
    private static Vector2D? _reclusiarchAt;

    /// <summary>The members of one of our own script groups, with where each stands on the map.</summary>
    internal static List<(int Id, float X, float Y)> GroupMembers(int suid)
    {
        var result = new List<(int, float, float)>();
        var system = _system;
        if (system == null)
        {
            return result;
        }

        var id = system.GetScriptGroupIdBySUID(suid);
        if (id < 0 || !system.GetScriptGroupBySUID(suid, out var group) || group == null || group.MembersCount == 0)
        {
            return result;
        }

        var members = group.MemberEntityIds;
        var data = new Il2CppSystem.Collections.Generic.Dictionary<int, Il2CppSystem.ValueTuple<BattleSlotId, string, Vector2D>>();
        system.GetScriptGroupEntityData(id, data);
        for (var i = 0; members != null && i < members.Count; i++)
        {
            var member = members[i];
            if (data.ContainsKey(member))
            {
                var raw = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_unbox(data[member].Pointer);
                result.Add((member,
                    BitConverter.Int32BitsToSingle(System.Runtime.InteropServices.Marshal.ReadInt32(raw, 16)),
                    BitConverter.Int32BitsToSingle(System.Runtime.InteropServices.Marshal.ReadInt32(raw, 20))));
            }
        }

        return result;
    }

    /// <summary>Where one member of one of our groups stands, or nothing when it is no longer on the map.</summary>
    internal static Vector2D? WhereIs(int suid, int entity)
    {
        foreach (var (id, x, y) in GroupMembers(suid))
        {
            if (id == entity && (Math.Abs(x) > 0.01f || Math.Abs(y) > 0.01f))
            {
                return new Vector2D(x, y);
            }
        }

        return null;
    }

    // Script group numbers of our own, far above the ones a mission uses.
    private const int SquadGroupSuid = 9_410_001;
    private const int ChampionGroupSuid = 9_410_002;
    private static readonly List<(string What, int Suid, float Health, string Buff)> Buffs = new();
    private static readonly List<(SpawnUnitScriptingAction? Action, string Name, string Kind)> Named = new();
    private static BattleSlotId _playerSlot;
    private static System.Reflection.MethodInfo? _suggestName;
    private static bool _suggestLooked;

    /// <summary>Hands the names of our characters to the Names plugin, which writes them on the unit cards.</summary>
    private static void GiveNames()
    {
        if (Named.Count == 0)
        {
            return;
        }

        if (!_suggestLooked)
        {
            _suggestLooked = true;
            var names = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Dow4Mods.Names");
            _suggestName = names?.GetType("Dow4Mods.Names.Registry")?.GetMethod("SuggestBattleName",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null,
                new[] { typeof(int), typeof(string), typeof(string) }, null);
        }

        if (_suggestName == null)
        {
            Log("names: the Names plugin (0.1.4 or later) is not installed, so the knights keep the game's unit name.");
            Named.Clear();
            return;
        }

        var given = new List<string>();
        // The mission's own heroes on the player's side take the names the campaign gives them.
        try
        {
            var pairs = (HelsreachPlugin.HeroNames.Value ?? string.Empty).Split(';').Select(x => x.Split('=')).Where(x => x.Length == 2)
                .ToDictionary(x => x[0].Trim(), x => x[1].Trim(), StringComparer.OrdinalIgnoreCase);
            if (pairs.Count > 0 && _system != null)
            {
                foreach (var hero in AllEntities(_system).Where(e => e.Slot == (int)_playerSlot && pairs.ContainsKey(e.Identifier)).GroupBy(e => e.Id).Select(g => g.First()))
                {
                    var shown = _suggestName.Invoke(null, new object[] { hero.Id, pairs[hero.Identifier], string.Empty }) as string;
                    given.Add($"#{hero.Id} '{shown}'");
                }
            }
        }
        catch (Exception e)
        {
            Log($"names: the heroes could not be renamed: {e.GetType().Name}: {Short(e.Message)}");
        }

        foreach (var (action, name, kind) in Named)
        {
            var ids = action?.EntityIds;
            if (ids == null)
            {
                continue;
            }

            for (var i = 0; i < ids.Count && i < 4; i++)
            {
                var shown = _suggestName.Invoke(null, new object[] { ids[i], name, kind }) as string;
                given.Add($"#{ids[i]} '{shown}'");
            }
        }

        Log($"names: {given.Count} given to the Names plugin: {string.Join(", ", given)}.");
        Named.Clear();
    }

    /// <summary>A script group of our own, so that buffs reach these units and no others. False when it could not be made.</summary>
    private static bool MakeGroup(int suid, string name)
    {
        var system = _system;
        if (system == null)
        {
            return false;
        }

        try
        {
            if (system.GetScriptGroupIdBySUID(suid) >= 0 && system.GetScriptGroupBySUID(suid, out var existing) && existing != null)
            {
                return true;
            }
        }
        catch
        {
            // Not there yet.
        }

        var config = new ScriptGroupConfig(name, false);
        config.SUID = suid;
        var id = system.RegisterScriptGroup(new ScriptGroup(config));
        Log($"squad: script group '{name}' made (number {suid}, the game's id {id}).");
        return true;
    }

    /// <summary>Forty ticks after the spawn: more health and a buff for the units of our own groups.</summary>
    private static void ApplyBuffs()
    {
        foreach (var (what, suid, health, buff) in Buffs)
        {
            try
            {
                var members = _system != null && _system.GetScriptGroupBySUID(suid, out var group) && group != null ? group.MembersCount : -1;
                var done = new List<string>();
                if (health > 0f && Math.Abs(health - 100f) > 0.5f)
                {
                    var config = new SetEntityMaxHealthScriptingActionConfig();
                    config.Source = SetEntityMaxHealthSource.ScriptGroup;
                    config.ScriptGroupSUID = suid;
                    config.HealthPercentage = health;
                    config.GetAction().Execute(null);
                    done.Add($"health {health:0} percent");
                }

                if (!string.IsNullOrWhiteSpace(buff))
                {
                    var config = new ToggleScriptGroupBuffScriptingActionConfig();
                    config.ScriptGroupSUID = suid;
                    config.BuffIdentifier = buff.Trim();
                    config.IsOn = true;
                    config.GetAction().Execute(null);
                    done.Add($"buff '{buff.Trim()}'");
                }

                Log($"buff: {what}: {members} unit(s) in its group. {(done.Count == 0 ? "Nothing asked for." : "Asked for " + string.Join(" and ", done) + "; the game took the order without an error.")}");
            }
            catch (Exception e)
            {
                Log($"buff: {what}: NOT applied: {e.GetType().Name}: {Short(e.Message)}");
            }
        }

        Buffs.Clear();
    }

    private static void SpawnOwn(string identifier, BattleSlotId slot, Vector2D spot, int veterancy, int models, string what,
        int groupSuid, string groupName, float health, string buff, string model = "")
    {
        try
        {
            var grouped = false;
            try
            {
                grouped = MakeGroup(groupSuid, groupName);
            }
            catch (Exception e)
            {
                Log($"squad: the script group '{groupName}' could not be made ({e.GetType().Name}: {Short(e.Message)}). {what} is placed without its buff.");
            }

            var config = new SpawnUnitScriptingActionConfig();
            if (grouped)
            {
                var groups = new Il2CppSystem.Collections.Generic.List<int>();
                groups.Add(groupSuid);
                config.ScriptGroupSUIDs = groups;
                if (!Buffs.Any(b => b.Suid == groupSuid))
                {
                    Buffs.Add((groupName, groupSuid, health, buff ?? string.Empty));
                }
            }

            config.UnitIdentifier = identifier;
            config.BattleSlotId = slot;
            config.PositionType = EntitySpawnPosition.WorldPosition;
            config.Position = spot;
            // The game reads the place from SpawnPosition; Position alone leaves the unit at the map's origin.
            config.SpawnPosition = new IVector2ScriptingValue(new WorldScriptingPosition(spot).BoxIl2CppObject().Pointer);
            if (veterancy > 0)
            {
                config.VeterancyLevel = veterancy;
            }

            if (models > 0)
            {
                config.ModelCount = models;
            }

            if (model.Length > 0)
            {
                config.ModelIdentifier = model;
            }

            var action = config.GetAction();
            action.Execute(null);
            Named.Add((action.TryCast<SpawnUnitScriptingAction>(), what, groupSuid == SquadGroupSuid && HelsreachPlugin.SquadSeparate.Value ? (HelsreachPlugin.SquadKind.Value ?? string.Empty) : string.Empty));
            _playerSlot = slot;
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

        Guard("buffs", ApplyBuffs);
        Guard("names", GiveNames);
        Guard("regalia", () =>
        {
            var members = GroupMembers(ReclusiarchGroupSuid);
            if (members.Count > 0)
            {
                Regalia.Entity = members[0].Id;
                Log($"regalia: the Reclusiarch is entity {members[0].Id} at ({members[0].X:0.0}, {members[0].Y:0.0}).");
            }
        });
        Guard("model parts", DumpModels);
        Report("after", Slots());
    }

    /// <summary>One log line when the picture changes: each side's headquarters, and where the placed units are.</summary>
    private static void Watch(int tick)
    {
        var system = _system;
        if (system == null)
        {
            return;
        }

        var all = AllEntities(system).GroupBy(e => e.Id).Select(g => g.First()).ToList();
        var hqs = all.Where(e => e.Identifier.Contains("_hq_", StringComparison.OrdinalIgnoreCase))
            .Select(e => $"{e.Identifier}#{e.Id} slot {e.Slot}").OrderBy(s => s).ToList();
        var mine = new List<string>();
        foreach (var (what, action) in Orders)
        {
            var ids = action?.EntityIds;
            if (ids == null)
            {
                continue;
            }

            for (var i = 0; i < ids.Count && i < 4; i++)
            {
                var id = ids[i];
                var e = all.FirstOrDefault(x => x.Id == id);
                mine.Add(e.Identifier == null ? $"#{id} gone" : $"#{id} slot {e.Slot} at ({e.X:0}, {e.Y:0})");
            }
        }

        var bySlot = string.Join(", ", all.GroupBy(e => e.Slot).OrderBy(g => g.Key).Select(g => $"slot {g.Key}: {g.Count()}"));
        var line = $"HQs [{string.Join("; ", hqs)}] mine [{string.Join("; ", mine)}] counts [{bySlot}]";
        var key = $"{string.Join(";", hqs)}|{string.Join(";", mine.Select(m => m.Split(' ')[0] + (m.EndsWith("gone") ? "g" : "")))}";
        if (key != _lastWatch || tick % 320 == 0)
        {
            _lastWatch = key;
            Log($"watch, tick {tick}: {line}");
        }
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

        var player = PlayerSlot(slots);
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

    /// <summary>Every mission and map the game knows, with who fights on it; and on request their scripts.</summary>
    private static T FactionNamed<T>(T like, string name) where T : struct, Enum =>
        Enum.TryParse<T>(name, true, out var found) ? found : like;

    private static void ListScenarios(string folder)
    {
        try
        {
            var service = KingArt.GameCore.ServiceLocator.Instance.GetService<KingArt.Serialization.IConfigService>();
            var concrete = service?.TryCast<KingArt.Serialization.ConfigService>();
            var list = concrete?._availableScenarioConfigs;
            if (concrete == null || list == null)
            {
                Log("list: the game's mission store was not found.");
                return;
            }

            var text = new System.Text.StringBuilder();
            text.AppendLine($"Missions and maps the game knows ({list.Count}). Written by {HelsreachPlugin.Name} {HelsreachPlugin.Version}.");
            text.AppendLine("identifier | name in the map list / as a mission | mission type | modes | biome | shown in menu | sides (slot: faction, team) | goals");
            var known = new List<string>();
            for (var i = 0; i < list.Count; i++)
            {
                var one = list[i];
                if (one == null)
                {
                    continue;
                }

                var line = one.Identifier ?? string.Empty;
                known.Add(line);
                line += " | name: " + Texts.Say(one.ScenarioSelectionLocaKey) + " / " + Texts.Say(one.TitleLocaKey);
                try
                {
                    var sides = new List<string>();
                    var slots = one.BattleSlotsConfig?.BattleSlotConfigs?.Cast<Il2CppSystem.Collections.Generic.List<BattleSlotConfig>>();
                    var swap = Chapters.For(one.Identifier);
                    if (swap != null && swap.PlayerFaction.Length > 0 && slots != null)
                    {
                        // This chapter's map has other sides than the story needs: the player's side and every side against it change faction.
                        var mine = -99;
                        for (var s = 0; s < slots.Count; s++)
                        {
                            if (slots[s] != null && (int)slots[s].BattleSlotId == 1)
                            {
                                mine = (int)slots[s].ChosenTeam;
                            }
                        }

                        for (var s = 0; s < slots.Count; s++)
                        {
                            var slot = slots[s];
                            if (slot == null || !slot.Active || (int)slot.BattleSlotId < 1)
                            {
                                continue;
                            }

                            var was = slot.ChosenFaction;
                            if ((int)slot.BattleSlotId == 1)
                            {
                                slot.ChosenFaction = FactionNamed(was, swap.PlayerFaction);
                            }
                            else if ((int)slot.ChosenTeam != mine && swap.EnemyFaction.Length > 0)
                            {
                                slot.ChosenFaction = FactionNamed(was, swap.EnemyFaction);
                            }

                            if (!Equals(was, slot.ChosenFaction))
                            {
                                Log($"sides: '{one.Identifier}' slot {(int)slot.BattleSlotId}: {was} becomes {slot.ChosenFaction} for Helsreach.");
                            }
                        }
                    }

                    for (var s = 0; slots != null && s < slots.Count; s++)
                    {
                        var slot = slots[s];
                        if (slot != null && slot.Active)
                        {
                            sides.Add($"{(int)slot.BattleSlotId}: {slot.ChosenFaction}, team {(int)slot.ChosenTeam}");
                        }
                    }

                    var goals = new List<string>();
                    var teams = one.TeamConfigs;
                    for (var tm = 0; teams != null && tm < teams.Count; tm++)
                    {
                        var outcomes = teams[tm]?.Outcomes;
                        for (var o = 0; outcomes != null && o < outcomes.Count && goals.Count < 8; o++)
                        {
                            goals.Add(outcomes[o]?.Name ?? string.Empty);
                        }
                    }

                    line += $" | {one.MissionType} | {one.ScenarioType} | {one.Biome} | {one.ShowInMenu} | {string.Join("; ", sides)} | {string.Join(", ", goals)}";
                }
                catch (Exception e)
                {
                    line += " | (not readable: " + e.GetType().Name + ")";
                }

                text.AppendLine(line);
            }

            File.WriteAllText(Path.Combine(folder, "scenarios.txt"), text.ToString());
            Log($"list: {list.Count} missions and maps; written to scenarios.txt beside the plugin.");

            var asked = (HelsreachPlugin.DumpScenarios.Value ?? string.Empty).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            if (asked.Count == 0)
            {
                return;
            }

            if (asked.Any(x => x.Equals("all", StringComparison.OrdinalIgnoreCase)))
            {
                asked = known;
            }

            var scripts = Path.Combine(folder, "mission_scripts");
            Directory.CreateDirectory(scripts);
            var settings = new Newtonsoft.Json.JsonSerializerSettings();
            settings.TypeNameHandling = Newtonsoft.Json.TypeNameHandling.Auto;
            settings.ReferenceLoopHandling = Newtonsoft.Json.ReferenceLoopHandling.Ignore;
            var written = 0;
            var failed = new List<string>();
            foreach (var identifier in asked)
            {
                try
                {
                    var name = string.Concat(identifier.Select(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_'));
                    if (concrete.TryGetBattlePlan(identifier, out var plan, true) && plan != null)
                    {
                        File.WriteAllText(Path.Combine(scripts, name + ".txt"), plan.CreateDump() ?? string.Empty);
                        written++;
                    }

                    if (concrete.TryGetScenarioConfig(identifier, out var scenario, true) && scenario != null && scenario.TeamConfigs != null)
                    {
                        File.WriteAllText(Path.Combine(scripts, name + ".outcomes.txt"),
                            Newtonsoft.Json.JsonConvert.SerializeObject(scenario.TeamConfigs.Cast<Il2CppSystem.Object>(), Newtonsoft.Json.Formatting.Indented, settings) ?? string.Empty);
                    }
                }
                catch (Exception e)
                {
                    failed.Add($"{identifier} ({e.GetType().Name})");
                }
            }

            Log($"list: {written} mission scripts written to mission_scripts.{(failed.Count > 0 ? " Not written: " + string.Join(", ", failed.Take(6)) + "." : string.Empty)}");
        }
        catch (Exception e)
        {
            Log("list: the missions could not be listed: " + e.GetType().Name + ": " + Short(e.Message));
        }
    }

    /// <summary>The buffs, upgrades and stratagems the game has loaded, by name, for the config.</summary>
    private static void ListOthers(string folder, string when)
    {
        try
        {
            var text = new System.Text.StringBuilder();
            text.AppendLine($"Buffs, upgrades and stratagems the game had loaded {when}. Written by {HelsreachPlugin.Name} {HelsreachPlugin.Version}.");
            var counts = new List<string>();
            foreach (var (title, type) in new[]
                     {
                         ("BUFFS", Il2CppType.Of<Assets.Code.Data.Buff.ComponentBasedBuffData>()),
                         ("BUFF SETS", Il2CppType.Of<Assets.Code.Data.Buff.MultipleComponentBasedBuffData>()),
                         ("UPGRADES", Il2CppType.Of<UpgradeData>()),
                         ("STRATAGEMS", Il2CppType.Of<StratagemData>()),
                     })
            {
                var found = Resources.FindObjectsOfTypeAll(type);
                var names = new List<string>();
                for (var i = 0; i < found.Length; i++)
                {
                    var one = found[i];
                    if (one != null && !string.IsNullOrEmpty(one.name))
                    {
                        names.Add(one.name);
                    }
                }

                names = names.Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
                text.AppendLine();
                text.AppendLine($"{title} ({names.Count})");
                foreach (var name in names)
                {
                    text.AppendLine(name);
                }

                counts.Add($"{names.Count} {title.ToLowerInvariant()}");
            }

            File.WriteAllText(Path.Combine(folder, "buffs_and_upgrades.txt"), text.ToString());
            Log($"list: {string.Join(", ", counts)}; written to buffs_and_upgrades.txt beside the plugin.");
        }
        catch (Exception e)
        {
            Log("list: the buffs and upgrades could not be listed: " + e.GetType().Name + ": " + Short(e.Message));
        }
    }

    /// <summary>A test aid: the meshes, bones and materials of the models whose name holds one of the wanted words.</summary>
    private static void DumpModels()
    {
        var words = (HelsreachPlugin.ModelWords.Value ?? string.Empty).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        if (words.Count == 0)
        {
            return;
        }

        static string Where(Transform? at)
        {
            var parts = new List<string>();
            for (var depth = 0; at != null && depth < 14; depth++)
            {
                parts.Add(at.name);
                at = at.parent;
            }

            parts.Reverse();
            return string.Join("/", parts);
        }

        var text = new System.Text.StringBuilder();
        text.AppendLine($"Model parts on the map whose name holds one of: {string.Join(", ", words)}. Written by {HelsreachPlugin.Name} {HelsreachPlugin.Version}.");
        text.AppendLine("kind | where | mesh | bones | root bone | materials | shown | mesh readable, vertices, parts, bind poses | where the model stands");
        static string MeshFacts(Mesh? mesh)
        {
            if (mesh == null)
            {
                return "none";
            }

            var poses = -1;
            try
            {
                poses = mesh.bindposeCount;
            }
            catch
            {
                // Not every build of the engine has this.
            }

            return $"{mesh.isReadable}, {mesh.vertexCount}, {mesh.subMeshCount}, {poses}";
        }

        static string Stands(Transform? at)
        {
            if (at == null)
            {
                return string.Empty;
            }

            var root = at.root;
            var p = root.position;
            return $"({p.x:0.0}, {p.y:0.0}, {p.z:0.0})";
        }

        var lines = 0;
        var skinned = Resources.FindObjectsOfTypeAll(Il2CppType.Of<SkinnedMeshRenderer>());
        for (var i = 0; i < skinned.Length && lines < 4000; i++)
        {
            var one = skinned[i]?.TryCast<SkinnedMeshRenderer>();
            if (one == null)
            {
                continue;
            }

            var where = Where(one.transform);
            if (!words.Any(word => where.Contains(word, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var materials = one.sharedMaterials;
            var names = new List<string>();
            for (var m = 0; materials != null && m < materials.Length && m < 6; m++)
            {
                names.Add(materials[m] != null ? materials[m].name : "none");
            }

            text.AppendLine($"skinned | {where} | {(one.sharedMesh != null ? one.sharedMesh.name : "none")} | {(one.bones != null ? one.bones.Length : 0)} | {(one.rootBone != null ? one.rootBone.name : "none")} | {string.Join(",", names)} | {one.gameObject.activeInHierarchy} | {MeshFacts(one.sharedMesh)} | {Stands(one.transform)}");
            lines++;
        }

        var fixedMeshes = Resources.FindObjectsOfTypeAll(Il2CppType.Of<MeshFilter>());
        for (var i = 0; i < fixedMeshes.Length && lines < 8000; i++)
        {
            var one = fixedMeshes[i]?.TryCast<MeshFilter>();
            if (one == null)
            {
                continue;
            }

            var where = Where(one.transform);
            if (!words.Any(word => where.Contains(word, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            text.AppendLine($"fixed | {where} | {(one.sharedMesh != null ? one.sharedMesh.name : "none")} | 0 | none | | {one.gameObject.activeInHierarchy} | {MeshFacts(one.sharedMesh)} | {Stands(one.transform)}");
            lines++;
        }

        var folder = Path.GetDirectoryName(typeof(HelsreachPlugin).Assembly.Location) ?? ".";
        File.WriteAllText(Path.Combine(folder, "model_parts.txt"), text.ToString());
        Log($"model parts: {lines} lines written to model_parts.txt beside the plugin ({skinned.Length} skinned and {fixedMeshes.Length} fixed meshes looked at).");
    }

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

    /// <summary>
    /// The side the person plays. In every campaign mission that is slot 1, whatever its faction (Space Marines in
    /// some missions, the Adeptus Mechanicus in others).
    /// </summary>
    private static BattleSlotConfig? PlayerSlot(List<BattleSlotConfig> slots) =>
        slots.FirstOrDefault(s => s.Active && (int)s.BattleSlotId == 1)
        ?? slots.FirstOrDefault(s => s.Active && s.ChosenFaction == Faction.SpaceMarine)
        ?? slots.FirstOrDefault(s => s.Active && (int)s.BattleSlotId > 0);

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

    internal static string CurrentCampaign()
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
            ListOthers(folder, when);
            ListScenarios(folder);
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

    /// <summary>
    /// Some of the game's missions open with a tutorial film that stops the battle until it is closed, unless the
    /// campaign already carries the flag that says it was seen. In Helsreach those flags are set at mission start.
    /// </summary>
    private static void MarkTutorialsSeen(BattlePlanConfig? plan)
    {
        var flags = (HelsreachPlugin.SeenTutorials.Value ?? string.Empty).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        if (flags.RemoveAll(x => string.Equals(x, "auto", StringComparison.OrdinalIgnoreCase)) > 0 && plan != null)
        {
            // Every tutorial flag this mission's own script asks about or sets.
            var text = plan.CreateDump() ?? string.Empty;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, "\"(?:CampaignFlagIdentifier|FlagIdentifier)\":\\s*\"(tutorial_[^\"]+)\""))
            {
                if (!flags.Contains(m.Groups[1].Value))
                {
                    flags.Add(m.Groups[1].Value);
                }
            }
        }

        var done = new List<string>();
        foreach (var flag in flags)
        {
            try
            {
                var config = new KingArt.BattleLib.Public.BattlePlan.Actions.Instant.InstantActions.SetCampaignFlagScriptingActionConfig();
                config.FlagIdentifier = flag;
                config.GetAction().Execute(null);
                done.Add(flag);
            }
            catch (Exception e)
            {
                Log($"tutorial films: the flag '{flag}' was NOT set: {e.GetType().Name}: {Short(e.Message)}");
            }
        }

        if (done.Count > 0)
        {
            Log($"tutorial films: marked as seen for this campaign: {string.Join(", ", done)}. The game took the orders without an error.");
        }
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

    private float _tuneLook;
    private DateTime _configStamp;
    private float _tunePictureAt = -1f;
    private int _tuneCount;

    /// <summary>
    /// A test aid, with [Test] Pictures on: when the config file is saved while a mission runs, it is read again,
    /// the Reclusiarch's gear is put on anew and fresh pictures of him are taken. No restart needed to tune him.
    /// </summary>
    private void Tune()
    {
        if (!HelsreachPlugin.Pictures.Value || Regalia.Entity < 0)
        {
            return;
        }

        var now = Time.realtimeSinceStartup;
        if (_tunePictureAt > 0f && now >= _tunePictureAt)
        {
            _tunePictureAt = -1f;
            Garrison.HeroPictures(_tuneCount.ToString());
        }

        if (now < _tuneLook)
        {
            return;
        }

        _tuneLook = now + 1f;
        try
        {
            var file = HelsreachPlugin.Self?.Config.ConfigFilePath;
            if (string.IsNullOrEmpty(file))
            {
                return;
            }

            var stamp = File.GetLastWriteTimeUtc(file);
            if (_configStamp == default)
            {
                _configStamp = stamp;
                return;
            }

            if (stamp != _configStamp)
            {
                _configStamp = stamp;
                HelsreachPlugin.ReadConfigAgain();
                _configStamp = File.GetLastWriteTimeUtc(file);
                Regalia.Redress();
                _tuneCount++;
                _tunePictureAt = now + 2f;
                Say($"the config file changed: read again, the Reclusiarch's gear put on anew, pictures {_tuneCount} in two seconds.");
            }
        }
        catch (Exception e)
        {
            Say("tuning: " + e.GetType().Name + ": " + e.Message);
        }
    }

    public void Update()
    {
        Lens.Frame();
        Regalia.Frame();
        Tune();
        if (_step > 3)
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
                Texts.Proof();
                if (!HelsreachPlugin.TestAutoStart.Value)
                {
                    _step = 9;
                    return;
                }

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