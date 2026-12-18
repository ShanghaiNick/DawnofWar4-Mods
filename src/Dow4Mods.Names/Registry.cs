using System;
using System.Collections.Generic;
using Assets.Code.Crusades.Model;
using KingArt.UI.DataBindingItems.Crusades;
using KingArt.UI.DataBindingItems.InGameHud;
using KingArt.UI.ViewModels;
using ObservableUnits = Il2CppSystem.Collections.ObjectModel.ObservableCollection<KingArt.UI.ViewModels.BaseInteractableViewModel>;

namespace Dow4Mods.Names;

/// <summary>A unit on a Crusade strike force's roster. Its name is kept between sessions.</summary>
internal sealed class RosterUnit
{
    public IntPtr Pointer;
    public StrikeForceUnitViewModel View = null!;
    public string Key = string.Empty;
    public int StrikeForceId;
    public string StrikeForceName = string.Empty;
    public int UnitId;
    public string Identifier = string.Empty;
    public int Level;
    public bool IsHero;
    public string DefaultName = string.Empty;
    public string Applied = string.Empty;
}

/// <summary>A unit card in the battle interface. Its name lasts for the battle unless it is tied to a roster unit.</summary>
internal sealed class BattleUnit
{
    public IntPtr Pointer;
    public UnitCardViewModel View = null!;
    public int EntityId;
    public string Identifier = string.Empty;
    public string DefaultTitle = string.Empty;
    public string Applied = string.Empty;
    public string? RosterKey;
    public int SeenStamp;
}

/// <summary>What the plugin knows about the units on screen, and where it writes their names.</summary>
internal static class Registry
{
    public static readonly Dictionary<string, RosterUnit> RosterByKey = new(StringComparer.Ordinal);
    public static readonly Dictionary<int, BattleUnit> BattleByEntity = new();

    private static readonly Dictionary<IntPtr, RosterUnit> RosterByPointer = new();
    private static readonly List<UnitCardModuleViewModel> Modules = new();
    private static readonly Dictionary<int, string> BattleNames = new();
    private static readonly HashSet<string> ClaimedRosterKeys = new(StringComparer.Ordinal);
    private static readonly Dictionary<int, string> SuggestedNames = new();
    private static readonly Dictionary<int, string> SuggestedUnitTitles = new();
    private static float _lastModuleInit = -1000f;
    private static int _stamp;
    private static int _diagnosticLines;

    public static int Stamp => _stamp;
    public static bool InBattle => Modules.Count > 0;

    // ---------- the Crusade roster ----------

    public static void OnRosterInit(StrikeForceUnitViewModel view, StrikeForceUnit? unit, StrikeForceViewModel? strikeForceView)
    {
        if (view == null || unit == null)
        {
            return;
        }

        var strikeForceId = -1;
        var strikeForceName = string.Empty;
        var strikeForce = strikeForceView?.StrikeForce;
        if (strikeForce != null)
        {
            strikeForceId = strikeForce.Id;
            strikeForceName = strikeForce.Name ?? string.Empty;
        }

        var record = new RosterUnit
        {
            Pointer = view.Pointer,
            View = view,
            StrikeForceId = strikeForceId,
            StrikeForceName = strikeForceName,
            UnitId = unit.Id,
            Identifier = unit.UnitIdentifier ?? string.Empty,
            Level = unit.Level,
            IsHero = unit.IsHero,
        };
        record.Key = $"sf{record.StrikeForceId}/u{record.UnitId}";
        RosterByPointer[record.Pointer] = record;
        RosterByKey[record.Key] = record;

        // A unit the player has not named takes a name from its faction's list. Heroes keep their own.
        var faction = "unknown";
        var human = false;
        var owner = unit.PlayerOwner;
        if (owner != null)
        {
            faction = owner.Faction.ToString();
            human = owner.IsHuman;
        }

        if (NamesPlugin.DefaultNames.Value && human && !record.IsHero &&
            NameStore.Get(record.Key, record.Identifier) == null)
        {
            var picked = NameLists.Pick(faction, record.Key);
            if (picked.Length > 0)
            {
                NameStore.Set(record.Key, picked, record.Identifier);
            }
        }

        ApplyRoster(record);
        Diagnose($"roster unit: key={record.Key} type='{record.Identifier}' shown as '{record.DefaultName}' " +
                 $"level={record.Level} hero={record.IsHero} faction={faction} human={human} " +
                 $"strike force='{record.StrikeForceName}' name='{RosterName(record)}'");
    }

    public static void OnRosterUpdated(StrikeForceUnitViewModel view)
    {
        if (view != null && RosterByPointer.TryGetValue(view.Pointer, out var record))
        {
            ApplyRoster(record);
        }
    }

    public static string RosterName(RosterUnit record) => NameStore.Get(record.Key, record.Identifier) ?? string.Empty;

    public static void SetRosterName(RosterUnit record, string name)
    {
        NameStore.Set(record.Key, name, record.Identifier);
        ApplyRoster(record);
        foreach (var battleUnit in BattleByEntity.Values)
        {
            if (battleUnit.RosterKey == record.Key)
            {
                ApplyBattle(battleUnit);
            }
        }
    }

    private static void ApplyRoster(RosterUnit record)
    {
        var current = record.View.EntityName ?? string.Empty;
        if (current != record.Applied || record.Applied.Length == 0)
        {
            record.DefaultName = current; // the game wrote its own name since we last looked
        }

        var name = RosterName(record).Trim();
        var wanted = name.Length == 0
            ? record.DefaultName
            : Format(NamesPlugin.RosterFormat.Value, name, record.DefaultName);
        if (current != wanted)
        {
            record.View.EntityName = wanted;
        }

        record.Applied = wanted;
    }

    // ---------- a battle ----------

    public static void OnModuleInitialized(UnitCardModuleViewModel module, float now)
    {
        if (module == null)
        {
            return;
        }

        // The interface builds its unit card modules together. A gap means a new battle.
        if (now - _lastModuleInit > 5f)
        {
            Modules.Clear();
            BattleByEntity.Clear();
            BattleNames.Clear();
            SuggestedNames.Clear();
            SuggestedUnitTitles.Clear();
            ClaimedRosterKeys.Clear();
            Diagnose("new battle interface: battle names cleared");
        }

        _lastModuleInit = now;
        Modules.Add(module);
    }

    public static void OnCard(UnitCardViewModel card)
    {
        if (card != null)
        {
            Touch(card);
        }
    }

    /// <summary>Walks the unit cards the interface holds, so new units are known and names stay applied.</summary>
    public static void RefreshBattle()
    {
        if (Modules.Count == 0)
        {
            return;
        }

        _stamp++;
        foreach (var module in Modules)
        {
            Collect(module.UnitUnGroups?.Units);
            var groups = module.UnitGroups;
            if (groups == null)
            {
                continue;
            }

            for (var i = 0; i < groups.Count; i++)
            {
                Collect(groups[i]?.Units);
            }
        }
    }

    /// <summary>
    /// For another plugin (a campaign that places its own characters in a mission): the name of the unit with
    /// this entity id, until the player types another. Returns the name as the card will show it.
    /// </summary>
    /// <summary>
    /// As above, and the campaign also says what kind of unit this is ("Sword Brother") in place of the game's
    /// own unit name. An empty kind shows the name alone.
    /// </summary>
    public static string SuggestBattleName(int entityId, string name, string unitTitle)
    {
        SuggestedUnitTitles[entityId] = NameStore.Clean(unitTitle);
        return SuggestBattleName(entityId, name);
    }

    public static string SuggestBattleName(int entityId, string name)
    {
        name = NameStore.Clean(name);
        if (name.Length == 0)
        {
            return string.Empty;
        }

        SuggestedNames[entityId] = name;
        if (BattleByEntity.TryGetValue(entityId, out var unit))
        {
            ApplyBattle(unit);
            return unit.Applied;
        }

        return name;
    }

    public static string BattleName(BattleUnit unit)
    {
        if (BattleNames.TryGetValue(unit.EntityId, out var typed))
        {
            return typed;
        }

        if (SuggestedNames.TryGetValue(unit.EntityId, out var suggested))
        {
            return suggested;
        }

        if (unit.RosterKey != null)
        {
            return NameStore.Get(unit.RosterKey, unit.Identifier) ?? string.Empty;
        }

        return BattleNames.TryGetValue(unit.EntityId, out var name) ? name : string.Empty;
    }

    public static void SetBattleName(BattleUnit unit, string name)
    {
        name = NameStore.Clean(name);
        if (SuggestedNames.ContainsKey(unit.EntityId))
        {
            // A unit a campaign named: the player's own name for it lives for this battle.
            if (string.IsNullOrWhiteSpace(name))
            {
                BattleNames.Remove(unit.EntityId);
            }
            else
            {
                BattleNames[unit.EntityId] = name;
            }

            ApplyBattle(unit);
            return;
        }

        if (unit.RosterKey != null && RosterByKey.TryGetValue(unit.RosterKey, out var rosterUnit))
        {
            SetRosterName(rosterUnit, name); // also re-applies this card
            return;
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            BattleNames.Remove(unit.EntityId);
        }
        else
        {
            BattleNames[unit.EntityId] = name;
        }

        ApplyBattle(unit);
    }

    private static void Collect(ObservableUnits? units)
    {
        if (units == null)
        {
            return;
        }

        for (var i = 0; i < units.Count; i++)
        {
            var card = units[i]?.TryCast<UnitCardViewModel>();
            if (card != null)
            {
                Touch(card);
            }
        }
    }

    private static void Touch(UnitCardViewModel card)
    {
        var entityId = card.EntityId;
        if (!BattleByEntity.TryGetValue(entityId, out var unit) || unit.Pointer != card.Pointer)
        {
            unit = new BattleUnit { Pointer = card.Pointer, View = card, EntityId = entityId };
            BattleByEntity[entityId] = unit;
            unit.Identifier = card.EntityIdentifier ?? string.Empty;
            TryCarryFromRoster(unit);
            Diagnose($"battle unit: entity={entityId} type='{unit.Identifier}' title='{card.ToolTipTitle}' " +
                     $"roster link={(unit.RosterKey ?? "none")}");
        }
        else
        {
            unit.Identifier = card.EntityIdentifier ?? unit.Identifier;
        }

        unit.SeenStamp = _stamp;
        ApplyBattle(unit);
    }

    /// <summary>
    /// A guess, switched by the CarryRosterNamesIntoBattle setting: the game shows no link between a battle
    /// unit and its roster entry, so the first battle unit of a type takes the first roster unit of that type.
    /// </summary>
    private static void TryCarryFromRoster(BattleUnit unit)
    {
        if (!NamesPlugin.CarryRosterNamesIntoBattle.Value || unit.Identifier.Length == 0 || RosterByKey.Count == 0)
        {
            return;
        }

        RosterUnit? best = null;
        foreach (var candidate in RosterByKey.Values)
        {
            if (ClaimedRosterKeys.Contains(candidate.Key) ||
                !string.Equals(candidate.Identifier, unit.Identifier, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (best == null || candidate.StrikeForceId < best.StrikeForceId ||
                (candidate.StrikeForceId == best.StrikeForceId && candidate.UnitId < best.UnitId))
            {
                best = candidate;
            }
        }

        if (best != null)
        {
            unit.RosterKey = best.Key;
            ClaimedRosterKeys.Add(best.Key);
        }
    }

    private static void ApplyBattle(BattleUnit unit)
    {
        var current = unit.View.ToolTipTitle ?? string.Empty;
        if (current != unit.Applied || unit.Applied.Length == 0)
        {
            unit.DefaultTitle = current;
        }

        var name = BattleName(unit).Trim();
        var wanted = name.Length == 0
            ? unit.DefaultTitle
            : Format(NamesPlugin.TooltipFormat.Value, name,
                SuggestedUnitTitles.TryGetValue(unit.EntityId, out var kind) ? kind : unit.DefaultTitle);
        if (current != wanted)
        {
            unit.View.ToolTipTitle = wanted;
        }

        unit.Applied = wanted;
    }

    // ---------- shared ----------

    private static string Format(string? format, string name, string unitName)
    {
        if (string.IsNullOrEmpty(format) || unitName.Length == 0)
        {
            return name;
        }

        return format.Replace("{name}", name).Replace("{unit}", unitName);
    }

    private static void Diagnose(string line)
    {
        if (!NamesPlugin.LogDiagnostics.Value || _diagnosticLines >= 120)
        {
            return;
        }

        _diagnosticLines++;
        NamesPlugin.Logger.LogInfo($"[{NamesPlugin.Name}] {line}");
    }
}
