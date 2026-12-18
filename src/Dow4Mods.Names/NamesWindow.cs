using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Dow4Mods.Names;

/// <summary>The Unity component the game calls every frame. All the work is in <see cref="NamesUi"/>.</summary>
public sealed class NamesWindow : MonoBehaviour
{
    public NamesWindow(IntPtr pointer) : base(pointer)
    {
    }

    public void Update()
    {
        try
        {
            NamesUi.Update();
        }
        catch (Exception e)
        {
            NamesPlugin.Report("window update", e);
        }
    }

    public void OnGUI()
    {
        try
        {
            NamesUi.Draw();
        }
        catch (Exception e)
        {
            NamesPlugin.Report("window draw", e);
        }
    }

    public void OnDestroy()
    {
        NamesUi.Shutdown();
    }

    public void OnApplicationQuit()
    {
        NamesUi.Shutdown();
    }
}

/// <summary>The names window: a list of the units on screen, each with a text box.</summary>
internal static class NamesUi
{
    private const float Width = 560f;

    private static bool _open;
    private static Vector2 _scroll;
    private static float _nextRefresh;
    private static float _lastToggle = -10f;
    private static bool _keysParsed;
    private static Key _toggleKey = Key.F8;
    private static KeyCode _toggleKeyCode = KeyCode.F8;
    private static bool _inputSystemWorks = true;
    private static bool _legacyInputWorks = true;
    private static bool _saidHowKeysAreRead;
    private static InputDevice? _blockedKeyboard;
    private static bool _blockFailed;
    private static readonly List<RosterUnit> RosterRows = new();
    private static readonly List<BattleUnit> BattleRows = new();

    public static void Update()
    {
        var now = Time.realtimeSinceStartup;
        ParseKeys();

        if (ReadTogglePressed())
        {
            Toggle(now);
        }

        if (now >= _nextRefresh)
        {
            _nextRefresh = now + 1f;
            Registry.RefreshBattle();
            NameStore.SaveIfDirty();
            if (_open)
            {
                BuildRows();
            }
        }
    }

    public static void Draw()
    {
        var current = Event.current;
        if (current != null && current.type == EventType.KeyDown)
        {
            // While the keyboard is held back from the game, the window reads its own keys here.
            var readKeysHere = _blockedKeyboard != null || (!_inputSystemWorks && !_legacyInputWorks);
            if (readKeysHere && current.keyCode == _toggleKeyCode)
            {
                Toggle(Time.realtimeSinceStartup);
                current.Use();
            }
            else if (_open && (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter))
            {
                GUIUtility.keyboardControl = 0; // Enter finishes a name
                current.Use();
            }
            else if (_open && current.keyCode == KeyCode.Escape)
            {
                Close();
                current.Use();
            }
        }

        if (!_open)
        {
            return;
        }

        var scale = Mathf.Max(1f, Screen.height / 1080f);
        var oldMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
        var height = Mathf.Min(Screen.height / scale - 140f, 680f);
        var box = new Rect(30f, 70f, Width, height);
        GUI.Box(box, string.Empty);
        GUI.Box(box, string.Empty);
        GUILayout.BeginArea(new Rect(box.x + 12f, box.y + 10f, box.width - 24f, box.height - 20f));

        GUILayout.Label($"UNIT NAMES    ({NamesPlugin.ToggleKey.Value} closes)");
        GUILayout.Label("Click a box, type a name, press Enter. An empty box gives the unit its own name back.");
        _scroll = GUILayout.BeginScrollView(_scroll);

        if (BattleRows.Count == 0 && RosterRows.Count == 0)
        {
            GUILayout.Space(12f);
            GUILayout.Label("No units seen yet. Open a Crusade strike force, or start a battle, then look here again.");
        }

        if (BattleRows.Count > 0)
        {
            GUILayout.Space(8f);
            GUILayout.Label("IN THIS BATTLE");
            foreach (var unit in BattleRows)
            {
                var label = unit.DefaultTitle.Length > 0 ? unit.DefaultTitle : unit.Identifier;
                if (unit.RosterKey != null)
                {
                    label += "  (roster)";
                }

                var before = Registry.BattleName(unit);
                var after = Row(label, before);
                if (after != before)
                {
                    Registry.SetBattleName(unit, after);
                }
            }
        }

        if (RosterRows.Count > 0)
        {
            GUILayout.Space(8f);
            GUILayout.Label("CRUSADE ROSTER  (names are kept)");
            foreach (var unit in RosterRows)
            {
                var label = unit.DefaultName.Length > 0 ? unit.DefaultName : unit.Identifier;
                label += unit.IsHero ? "  hero" : $"  lv {unit.Level}";
                if (unit.StrikeForceName.Length > 0)
                {
                    label += $"  [{unit.StrikeForceName}]";
                }

                var before = Registry.RosterName(unit);
                var after = Row(label, before);
                if (after != before)
                {
                    Registry.SetRosterName(unit, after);
                }
            }
        }

        GUILayout.EndScrollView();
        GUILayout.BeginHorizontal();
        GUILayout.Label("Kept in BepInEx/config/Dow4Mods.Names.txt");
        if (GUILayout.Button("Close", GUILayout.Width(90f)))
        {
            Close();
        }

        GUILayout.EndHorizontal();
        GUILayout.EndArea();
        GUI.matrix = oldMatrix;

        if (_open)
        {
            BlockKeyboard(GUIUtility.keyboardControl != 0);
        }
    }

    public static void Shutdown()
    {
        BlockKeyboard(false);
        try
        {
            NameStore.SaveIfDirty();
        }
        catch (Exception e)
        {
            NamesPlugin.Report("saving names", e);
        }
    }

    private static string Row(string label, string name)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(label, GUILayout.Width(Width - 290f));
        var typed = GUILayout.TextField(name, NameStore.MaxLength, GUILayout.Width(230f));
        GUILayout.EndHorizontal();
        return NameStore.Clean(typed);
    }

    private static void Toggle(float now)
    {
        if (now - _lastToggle < 0.25f)
        {
            return;
        }

        _lastToggle = now;
        if (_open)
        {
            Close();
            return;
        }

        _open = true;
        Registry.RefreshBattle();
        BuildRows();
    }

    private static void Close()
    {
        _open = false;
        GUIUtility.keyboardControl = 0;
        BlockKeyboard(false);
        NameStore.SaveIfDirty();
    }

    private static void BuildRows()
    {
        BattleRows.Clear();
        if (Registry.InBattle)
        {
            foreach (var unit in Registry.BattleByEntity.Values)
            {
                if (unit.SeenStamp == Registry.Stamp)
                {
                    BattleRows.Add(unit);
                }
            }

            BattleRows.Sort((a, b) => a.EntityId.CompareTo(b.EntityId));
        }

        RosterRows.Clear();
        RosterRows.AddRange(Registry.RosterByKey.Values);
        RosterRows.Sort((a, b) =>
        {
            var byForce = a.StrikeForceId.CompareTo(b.StrikeForceId);
            return byForce != 0 ? byForce : a.UnitId.CompareTo(b.UnitId);
        });
    }

    private static void ParseKeys()
    {
        if (_keysParsed)
        {
            return;
        }

        _keysParsed = true;
        var wanted = NamesPlugin.ToggleKey.Value ?? "F8";
        var gotKey = Enum.TryParse(wanted, true, out _toggleKey);
        var gotKeyCode = Enum.TryParse(wanted, true, out _toggleKeyCode);
        if (!gotKey && !gotKeyCode)
        {
            _toggleKey = Key.F8;
            _toggleKeyCode = KeyCode.F8;
            NamesPlugin.Logger.LogWarning($"[{NamesPlugin.Name}] '{wanted}' is not a key name. Using F8.");
        }
        else if (!gotKey)
        {
            _inputSystemWorks = false;
        }
        else if (!gotKeyCode)
        {
            _legacyInputWorks = false;
        }
    }

    private static bool ReadTogglePressed()
    {
        if (_inputSystemWorks)
        {
            try
            {
                var keyboard = Keyboard.current;
                if (keyboard != null)
                {
                    SayHowKeysAreRead("the Input System");
                    return keyboard[_toggleKey].wasPressedThisFrame;
                }
            }
            catch (Exception e)
            {
                _inputSystemWorks = false;
                NamesPlugin.Logger.LogInfo($"[{NamesPlugin.Name}] the Input System keyboard is not readable: {e.Message}");
            }
        }

        if (_legacyInputWorks)
        {
            try
            {
                var pressed = Input.GetKeyDown(_toggleKeyCode);
                SayHowKeysAreRead("Unity's old input");
                return pressed;
            }
            catch (Exception e)
            {
                _legacyInputWorks = false;
                NamesPlugin.Logger.LogInfo($"[{NamesPlugin.Name}] Unity's old input is not readable: {e.Message}");
            }
        }

        return false;
    }

    private static void SayHowKeysAreRead(string how)
    {
        if (_saidHowKeysAreRead)
        {
            return;
        }

        _saidHowKeysAreRead = true;
        NamesPlugin.Logger.LogInfo($"[{NamesPlugin.Name}] the toggle key is read through {how}.");
    }

    /// <summary>
    /// Holds the keyboard back from the game while a name box has the cursor, and gives it back after.
    /// The window still gets its keys, because Unity's own window events do not pass through the Input System.
    /// </summary>
    private static void BlockKeyboard(bool block)
    {
        if (_blockFailed || !NamesPlugin.BlockGameKeysWhileTyping.Value && _blockedKeyboard == null)
        {
            return;
        }

        try
        {
            if (block && _blockedKeyboard == null)
            {
                var keyboard = Keyboard.current;
                if (keyboard != null)
                {
                    UnityEngine.InputSystem.InputSystem.DisableDevice(keyboard, false);
                    _blockedKeyboard = keyboard;
                }
            }
            else if (!block && _blockedKeyboard != null)
            {
                var keyboard = _blockedKeyboard;
                _blockedKeyboard = null;
                UnityEngine.InputSystem.InputSystem.EnableDevice(keyboard);
            }
        }
        catch (Exception e)
        {
            _blockFailed = true;
            _blockedKeyboard = null;
            NamesPlugin.Report("holding the keyboard back", e);
        }
    }
}
