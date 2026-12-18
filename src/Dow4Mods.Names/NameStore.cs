using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Dow4Mods.Names;

/// <summary>
/// The names the player has given, kept in a plain text file: one unit per line,
/// key, name and unit type separated by tabs. The player can read and edit it.
/// </summary>
internal static class NameStore
{
    internal sealed class Entry
    {
        public string Name = string.Empty;
        public string Identifier = string.Empty;
    }

    public const int MaxLength = 32;
    private const string Header = "# Dow4Mods Names 1. One unit per line: key <TAB> name <TAB> unit type.";

    private static readonly Dictionary<string, Entry> Entries = new(StringComparer.Ordinal);
    private static string _path = string.Empty;
    private static bool _dirty;

    public static int Count => Entries.Count;
    public static IEnumerable<KeyValuePair<string, Entry>> All => Entries;

    public static void Load(string path)
    {
        _path = path;
        Entries.Clear();
        if (!File.Exists(path))
        {
            return;
        }

        foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var parts = line.Split('\t');
            if (parts.Length < 2)
            {
                continue;
            }

            var name = Clean(parts[1]).Trim();
            if (parts[0].Length == 0 || name.Length == 0)
            {
                continue;
            }

            Entries[parts[0]] = new Entry { Name = name, Identifier = parts.Length > 2 ? parts[2].Trim() : string.Empty };
        }
    }

    /// <summary>The name stored under a key, or null. A name stored for another unit type does not count.</summary>
    public static string? Get(string key, string identifier)
    {
        if (!Entries.TryGetValue(key, out var entry))
        {
            return null;
        }

        if (entry.Identifier.Length > 0 && identifier.Length > 0 &&
            !string.Equals(entry.Identifier, identifier, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return entry.Name;
    }

    /// <summary>Stores a name. An empty name removes the entry.</summary>
    public static void Set(string key, string name, string identifier)
    {
        name = Clean(name);
        if (string.IsNullOrWhiteSpace(name))
        {
            _dirty |= Entries.Remove(key);
            return;
        }

        if (Entries.TryGetValue(key, out var entry) && entry.Name == name && entry.Identifier == identifier)
        {
            return;
        }

        Entries[key] = new Entry { Name = name, Identifier = identifier };
        _dirty = true;
    }

    public static void SaveIfDirty()
    {
        if (!_dirty || _path.Length == 0)
        {
            return;
        }

        _dirty = false;
        var keys = new List<string>(Entries.Keys);
        keys.Sort(StringComparer.Ordinal);
        var text = new StringBuilder();
        text.Append(Header).Append('\n');
        foreach (var key in keys)
        {
            var entry = Entries[key];
            var name = entry.Name.Trim();
            if (name.Length == 0)
            {
                continue;
            }

            text.Append(key).Append('\t').Append(name).Append('\t').Append(entry.Identifier).Append('\n');
        }

        // Write beside the file, then swap, so a crash in the middle cannot leave half a file.
        var temp = _path + ".tmp";
        File.WriteAllText(temp, text.ToString(), new UTF8Encoding(false));
        File.Move(temp, _path, true);
    }

    /// <summary>No tabs or line breaks, and no longer than the limit. Spaces at the ends are kept while typing.</summary>
    public static string Clean(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var text = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            if (c == '\t' || c == '\r' || c == '\n' || char.IsControl(c))
            {
                continue;
            }

            text.Append(c);
            if (text.Length >= MaxLength)
            {
                break;
            }
        }

        return text.ToString();
    }
}
