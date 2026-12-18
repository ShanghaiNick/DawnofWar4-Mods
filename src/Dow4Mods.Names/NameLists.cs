using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Dow4Mods.Names;

/// <summary>
/// Default names for units the player has not named, one list per faction. The lists live in a text
/// file the player can edit; it is written with the built-in lists the first time the plugin runs.
/// </summary>
internal static class NameLists
{
    private sealed class FactionList
    {
        public string Format = "{0}";
        public readonly List<string> Names = new();
    }

    private static readonly Dictionary<string, FactionList> Lists = new(StringComparer.OrdinalIgnoreCase);

    private const string BuiltIn = @"# Dow4Mods name lists. Edit freely; the file is read when the game starts.
# A section starts with [Faction] and the pattern a name is put into; {0} is the name.
# The factions the game uses: SpaceMarine, Ork, ImperialGuard, AdeptusMechanicus, Necron.
# Delete this file to get the built-in lists back.

[SpaceMarine] Squad {0}
Aldric
Adalbert
Anselm
Baldwin
Bertrand
Conrad
Dietmar
Eberhard
Emeric
Engelhard
Folkmar
Gerhart
Godric
Gottfried
Hartwin
Hildebrand
Isengrim
Jorund
Leofric
Lothar
Luitpold
Manfred
Meinhard
Norbert
Odo
Osric
Radulf
Raimund
Reinhart
Roland
Sigurd
Theodric
Ulrich
Warin
Wolfram
Wendel

[Ork] {0}'s Mob
Snagrot
Urzog
Gitstompa
Morgash
Dakkrag
Borzag
Skarfang
Nazgrub
Wurgit
Zogrot
Gorzod
Uzgob
Ragnash
Thugrim
Drogg
Skabnak
Grimgutz
Bonekrusha
Irongob
Ruzgrot
Snazdakka
Garmek
Vorgul
Yazrak
Kragsnik
Oddgit
Lugnut
Magrot
Hrokk
Gubnash
Stompfist
Rotgut
Ugrak
Zagdreg
Bashgrot
Nobgrub

[ImperialGuard] Platoon {0}
Varn
Kessler
Brandt
Holt
Dreyer
Madsen
Korvin
Strade
Voss
Hartmann
Lenz
Ostrov
Reiker
Falk
Brenner
Tolan
Marek
Gant
Weller
Krone
Adler
Stahl
Juric
Morrow
Vance
Halden
Roth
Eisen
Novak
Petrov
Sorel
Dunmar

[AdeptusMechanicus] Maniple {0}
Kappa-7
Rho-12
Sigma-3
Tau-9
Omicron-41
Theta-6
Delta-88
Zeta-19
Lambda-5
Gamma-27
Xi-14
Epsilon-2
Phi-63
Psi-30
Chi-11
Upsilon-8
Eta-45
Iota-21
Mu-16
Nu-77
Beta-4
Alpha-13
Omega-50
Pi-36

[Necron] Phalanx {0}
Anubekh
Sekhtar
Khemros
Zanthek
Nephrun
Hekatesh
Amunrak
Thotmek
Ixarun
Seraptesh
Uhnakh
Djoskar
Rakhmet
Sobekhar
Kalutep
Menkhaur
Tzarekh
Ozmandar
Hotekra
Nebthut
Akhenra
Petubast
Sutekhan
Mehrenkh
";

    public static int FactionCount => Lists.Count;

    public static void Load(string path)
    {
        var text = BuiltIn;
        try
        {
            if (File.Exists(path))
            {
                text = File.ReadAllText(path, Encoding.UTF8);
            }
            else
            {
                File.WriteAllText(path, BuiltIn.Replace("\r\n", "\n"), new UTF8Encoding(false));
            }
        }
        catch (Exception e)
        {
            NamesPlugin.Logger.LogWarning($"[{NamesPlugin.Name}] name lists file not usable, using the built-in lists: {e.Message}");
        }

        Parse(text);
        if (Lists.Count == 0)
        {
            Parse(BuiltIn);
        }
    }

    /// <summary>A name for a unit of this faction that no other unit has, or an empty string if the faction has no list.</summary>
    public static string Pick(string faction, string key)
    {
        if (!Lists.TryGetValue(faction, out var list) || list.Names.Count == 0)
        {
            return string.Empty;
        }

        // Start somewhere that depends on the unit, so squads are not named in list order.
        var start = (int)(Hash(key) % (uint)list.Names.Count);
        for (var round = 1; round <= 9; round++)
        {
            for (var i = 0; i < list.Names.Count; i++)
            {
                var name = list.Names[(start + i) % list.Names.Count];
                var full = string.Format(list.Format, round == 1 ? name : $"{name} {Roman(round)}");
                full = NameStore.Clean(full);
                if (!NameStore.IsInUse(full))
                {
                    return full;
                }
            }
        }

        return string.Empty;
    }

    private static void Parse(string text)
    {
        Lists.Clear();
        FactionList? current = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            if (line[0] == '[')
            {
                var close = line.IndexOf(']');
                if (close < 2)
                {
                    current = null;
                    continue;
                }

                current = new FactionList();
                var format = line.Substring(close + 1).Trim();
                if (format.Contains("{0}"))
                {
                    current.Format = format.Replace("{", "{{").Replace("}", "}}").Replace("{{0}}", "{0}");
                }

                Lists[line.Substring(1, close - 1).Trim()] = current;
                continue;
            }

            current?.Names.Add(line);
        }
    }

    private static uint Hash(string value)
    {
        var hash = 2166136261u;
        foreach (var c in value)
        {
            hash = (hash ^ c) * 16777619u;
        }

        return hash;
    }

    private static string Roman(int number) => number switch
    {
        2 => "II",
        3 => "III",
        4 => "IV",
        5 => "V",
        6 => "VI",
        7 => "VII",
        8 => "VIII",
        _ => "IX",
    };
}
