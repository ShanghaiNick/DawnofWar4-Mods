using System;
using System.Collections.Generic;
using KingArt.Localization.Public;

namespace Dow4Mods.Helsreach;

/// <summary>
/// The mod's own words. The game shows text by looking a key up in its language files; the Helsreach campaign's
/// keys are in none of them, so the look-up is answered here.
/// </summary>
internal static class Texts
{
    private static readonly HashSet<string> Said = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, string>? _words;
    private static string? _wordsFrom;

    /// <summary>The mod's text for a key, or null when the key is not the mod's.</summary>
    internal static string? For(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        var id = HelsreachPlugin.CampaignId;
        if (key.StartsWith(id, StringComparison.OrdinalIgnoreCase))
        {
            if (key.Length == id.Length)
            {
                return HelsreachPlugin.Title.Value;
            }

            var rest = key.Substring(id.Length).ToLowerInvariant();
            switch (rest)
            {
                case "_title":
                case "_name":
                    return HelsreachPlugin.Title.Value;
                case "_faction_title":
                case "_faction":
                    return HelsreachPlugin.FactionTitle.Value;
                case "_description":
                case "_desc":
                    return HelsreachPlugin.DescriptionText;
            }
        }

        if (key.StartsWith("scenario_", StringComparison.OrdinalIgnoreCase) && ChapterKeys().TryGetValue(key, out var ofChapter))
        {
            // A chapter's mission keeps the game's own name in the campaign it came from.
            return Garrison.CurrentCampaign() == id ? ofChapter : null;
        }

        var words = Words();
        return words.Count > 0 && words.TryGetValue(key, out var text) ? text : null;
    }

    private static Dictionary<string, string>? _chapterKeys;

    /// <summary>The game's keys for each chapter's mission name and briefing, with the chapter's own words.</summary>
    private static Dictionary<string, string> ChapterKeys()
    {
        if (_chapterKeys != null)
        {
            return _chapterKeys;
        }

        var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var chapter in Chapters.All)
        {
            keys["scenario_" + chapter.Scenario + "_title"] = chapter.Title;
            keys["scenario_" + chapter.Scenario + "_description"] = chapter.Blurb;
        }

        _chapterKeys = keys;
        return keys;
    }

    /// <summary>Extra words from the config: "key=text; key=text".</summary>
    private static Dictionary<string, string> Words()
    {
        var from = HelsreachPlugin.Words.Value ?? string.Empty;
        if (_words != null && _wordsFrom == from)
        {
            return _words;
        }

        var words = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in from.Split(';'))
        {
            var at = pair.IndexOf('=');
            if (at > 0)
            {
                var key = pair.Substring(0, at).Trim();
                if (key.Length > 0)
                {
                    words[key] = pair.Substring(at + 1).Trim().Replace("\\n", "\n");
                }
            }
        }

        _wordsFrom = from;
        _words = words;
        return words;
    }

    public static void AfterLocalize(ref string __result, string key)
    {
        try
        {
            var ours = For(key);
            Watch(key, __result);
            if (ours == null)
            {
                if (key != null && key.StartsWith(HelsreachPlugin.CampaignId, StringComparison.OrdinalIgnoreCase) && Said.Add(key))
                {
                    HelsreachPlugin.Logger.LogInfo($"[{HelsreachPlugin.Name}] text: the game asked for '{key}', which the mod has no words for.");
                }

                return;
            }

            __result = ours;
            if (Said.Add(key))
            {
                HelsreachPlugin.Logger.LogInfo($"[{HelsreachPlugin.Name}] text: the game asked for '{key}' and was given the mod's words.");
            }
        }
        catch
        {
            // A text look-up must never break the game.
        }
    }

    private static string? _watchFrom;
    private static string[] _watch = Array.Empty<string>();
    private static readonly HashSet<string> Watched = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The test aid of [Test] LogKeys.</summary>
    private static void Watch(string? key, string? answer)
    {
        var from = HelsreachPlugin.LogKeys.Value ?? string.Empty;
        if (_watchFrom != from)
        {
            _watchFrom = from;
            _watch = from.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        if (_watch.Length == 0 || string.IsNullOrEmpty(key) || Watched.Count > 400)
        {
            return;
        }

        foreach (var word in _watch)
        {
            if (key.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                if (Watched.Add(key))
                {
                    var shown = (answer ?? string.Empty).Replace("\n", " / ");
                    HelsreachPlugin.Logger.LogInfo($"[{HelsreachPlugin.Name}] key: '{key}' = '{(shown.Length > 90 ? shown.Substring(0, 90) + "..." : shown)}'");
                }

                return;
            }
        }
    }

    public static void AfterHasKey(ref bool __result, string key)
    {
        try
        {
            if (!__result && For(key) != null)
            {
                __result = true;
            }
        }
        catch
        {
            // As above.
        }
    }

    /// <summary>Asks the game for the description the way its screens do, and says what came back.</summary>
    internal static void Proof()
    {
        try
        {
            var service = KingArt.GameCore.ServiceLocator.Instance.GetService<ILocalizationService>();
            if (service == null)
            {
                HelsreachPlugin.Logger.LogInfo($"[{HelsreachPlugin.Name}] text: the game's text service was not found.");
                return;
            }

            var key = HelsreachPlugin.CampaignId + "_description";
            var manager = service.TryCast<KingArt.Localization.Internal.LocalizationService>()?._textManager;
            if (manager == null)
            {
                HelsreachPlugin.Logger.LogInfo($"[{HelsreachPlugin.Name}] text: the game's text table was not found.");
                return;
            }

            var text = manager.LocalizeString(key, null, true) ?? string.Empty;
            var shown = text.Replace("\n", " / ");
            HelsreachPlugin.Logger.LogInfo($"[{HelsreachPlugin.Name}] text: asked the game for '{key}'; it answers: '{(shown.Length > 160 ? shown.Substring(0, 160) + "..." : shown)}'.");
        }
        catch (Exception e)
        {
            HelsreachPlugin.Logger.LogInfo($"[{HelsreachPlugin.Name}] text: the proof could not be run: {e.GetType().Name}: {e.Message}");
        }
    }
    /// <summary>The game's own words for one of its text keys, in the player's language. Empty when it has none.</summary>
    internal static string Say(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return string.Empty;
        }

        try
        {
            var service = KingArt.GameCore.ServiceLocator.Instance.GetService<ILocalizationService>();
            var manager = service?.TryCast<KingArt.Localization.Internal.LocalizationService>()?._textManager;
            var text = manager?.LocalizeString(key, null, true) ?? string.Empty;
            return string.Equals(text, key, StringComparison.Ordinal) ? string.Empty : text.Replace("\n", " ").Trim();
        }
        catch
        {
            return string.Empty;
        }
    }
}