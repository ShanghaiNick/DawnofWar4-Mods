using System;
using System.Collections.Generic;
using System.Globalization;
using Il2CppInterop.Runtime;
using KingArt.RTSCamera.Public;
using UnityEngine;

namespace Dow4Mods.Helsreach;

/// <summary>
/// A test aid for filming: the game's own camera is set on named places of the battle (the squad, the allied line,
/// the enemy's middle, a Titan) and held there, one after another, so a recording needs no hand on the mouse.
/// Each hold is a still camera; the cut from one to the next is the only move.
/// </summary>
internal static class Film
{
    private static readonly Dictionary<string, Vector3> Points = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<(string What, float Seconds, float Zoom)> Plan = new();
    private static int _shot = -1;
    private static float _until;

    /// <summary>A named place, in the game's map units (the simulation's X and Y).</summary>
    internal static void Point(string name, float x, float y) => Points[name] = new Vector3(x, 0f, -y);

    /// <summary>Reads [Test] FilmCamera (place:seconds:zoom, separated by commas) and starts from its first hold.</summary>
    internal static void Begin()
    {
        Plan.Clear();
        _shot = -1;
        _until = 0f;
        foreach (var entry in (HelsreachPlugin.FilmCamera.Value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = entry.Trim().Split(':');
            var seconds = parts.Length > 1 && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var s) ? s : 20f;
            var zoom = parts.Length > 2 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var z) ? z : float.NaN;
            if (parts[0].Length > 0)
            {
                Plan.Add((parts[0], Math.Max(1f, seconds), zoom));
            }
        }

        Log($"film: {Plan.Count} holds planned; places known: {string.Join(", ", Points.Keys)}.");
    }

    /// <summary>Called every mission tick: moves to the next hold when the current one has run its time.</summary>
    internal static void Step()
    {
        if (Plan.Count == 0)
        {
            return;
        }

        var now = Time.realtimeSinceStartup;
        if (now < _until)
        {
            return;
        }

        _shot = (_shot + 1) % Plan.Count;
        var (what, seconds, zoom) = Plan[_shot];
        _until = now + seconds;
        if (!Points.TryGetValue(what, out var at))
        {
            Log($"film: no place called '{what}' in this battle; hold {_shot + 1} skipped.");
            _until = now;
            Plan.RemoveAt(_shot);
            _shot--;
            return;
        }

        try
        {
            var camera = Camera();
            if (camera == null)
            {
                Log("film: the game's camera is not there yet.");
                _until = now + 1f;
                _shot--;
                return;
            }

            camera.FocusOnPosition(at, true);
            if (!float.IsNaN(zoom))
            {
                camera.LerpToZoom(zoom, 0f, null, true);
            }

            Log($"film: hold {_shot + 1} of {Plan.Count}: '{what}' for {seconds:0} s, zoom {camera.ZoomValue:0.00}.");
        }
        catch (Exception e)
        {
            Log($"film: the camera was NOT set on '{what}': {e.GetType().Name}: {e.Message}");
        }
    }

    private static ICameraManager? Camera()
    {
        var services = KingArt.GameCore.ServiceLocator.Instance?.TryCast<KingArt.GameCore.ServiceManager>();
        if (services == null)
        {
            return null;
        }

        var type = Il2CppType.Of<ICameraManager>();
        return services.HasService(type) ? services.GetInstance(type)?.TryCast<ICameraManager>() : null;
    }

    private static void Log(string line) => HelsreachPlugin.Logger.LogInfo($"[{HelsreachPlugin.Name}] {line}");
}
