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

/// <summary>
/// The names window: a list of the units on screen, each with a text box.
/// It is drawn with fixed rectangles only. This game build has Unity's automatic layout calls
/// (GUILayout) stripped out, so every one of them fails; the plain GUI calls used here are present.
/// </summary>
internal static class NamesUi
{
    private const float Width = 580f;
    private const float RowHeight = 26f;

    private sealed class Row
    {
        public string Header = string.Empty;
        public RosterUnit? Roster;
        public BattleUnit? Battle;
    }

    private static bool _open;
    private static int _firstRow;
    private static float _nextRefresh;
    private static float _lastToggle = -10f;
    private static bool _keysParsed;
    private static Key _toggleKey = Key.F8;
    private static KeyCode _toggleKeyCode = KeyCode.F8;
    private static bool _inputSystemWorks = true;
    private static bool _legacyInputWorks = true;
    private static bool _saidHowKeysAreRead;
    private static bool _saidWindowDrew;
    private static InputDevice? _blockedKeyboard;
    private static bool _blockFailed;
    private static readonly List<Row> Rows = new();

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

        var scale = Math.Max(1f, Screen.height / 1080f);
        var oldMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
        try
        {
            DrawWindow(current, scale);
        }
        finally
        {
            GUI.matrix = oldMatrix;
        }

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

    private static void DrawWindow(Event? current, float scale)
    {
        var height = Math.Min(Screen.height / scale - 140f, 700f);
        var box = new Rect(30f, 70f, Width, height);
        GUI.Box(box, string.Empty);
        GUI.Box(box, string.Empty);

        var x = box.x + 12f;
        var width = box.width - 24f;
        var y = box.y + 8f;
        GUI.Label(new Rect(x, y, width, 22f), $"UNIT NAMES    ({NamesPlugin.ToggleKey.Value} or Esc closes)");
        y += 22f;
        GUI.Label(new Rect(x, y, width, 22f), "Click a box, type a name, press Enter. An empty box means no name.");
        y += 28f;

        var listBottom = box.y + box.height - 40f;
        var visible = Math.Max(1, (int)Math.Floor((listBottom - y) / RowHeight));
        var lastFirst = Math.Max(0, Rows.Count - visible);

        if (current != null && current.type == EventType.ScrollWheel && Inside(current.mousePosition, 30f, 70f, Width, height))
        {
            Scroll(current.delta.y > 0f ? 3 : -3, lastFirst);
            current.Use();
        }

        _firstRow = Math.Clamp(_firstRow, 0, lastFirst);

        if (Rows.Count == 0)
        {
            GUI.Label(new Rect(x, y, width, 44f),
                "No units seen yet. Open a Crusade strike force, or start a battle, then look here again.");
        }

        for (var i = 0; i < visible && _firstRow + i < Rows.Count; i++)
        {
            DrawRow(Rows[_firstRow + i], x, y + i * RowHeight, width);
        }

        var footer = box.y + box.height - 32f;
        if (Rows.Count > visible)
        {
            GUI.Label(new Rect(x, footer + 2f, 180f, 22f),
                $"{_firstRow + 1}-{Math.Min(Rows.Count, _firstRow + visible)} of {Rows.Count}");
            if (GUI.Button(new Rect(x + 190f, footer, 70f, 24f), "Up"))
            {
                Scroll(-visible + 1, lastFirst);
            }

            if (GUI.Button(new Rect(x + 266f, footer, 70f, 24f), "Down"))
            {
                Scroll(visible - 1, lastFirst);
            }
        }

        if (GUI.Button(new Rect(box.x + box.width - 102f, footer, 90f, 24f), "Close"))
        {
            Close();
        }

        if (!_saidWindowDrew)
        {
            _saidWindowDrew = true;
            NamesPlugin.Logger.LogInfo($"[{NamesPlugin.Name}] the window drew {Rows.Count} rows without an error.");
        }
    }

    private static void DrawRow(Row row, float x, float y, float width)
    {
        if (row.Header.Length > 0)
        {
            GUI.Label(new Rect(x, y + 4f, width, 22f), row.Header);
            return;
        }

        const float fieldWidth = 240f;
        var fieldRect = new Rect(x + width - fieldWidth, y, fieldWidth, 22f);
        var labelRect = new Rect(x + 8f, y, width - fieldWidth - 16f, 22f);

        if (row.Battle != null)
        {
            var unit = row.Battle;
            var label = unit.DefaultTitle.Length > 0 ? unit.DefaultTitle : unit.Identifier;
            GUI.Label(labelRect, unit.RosterKey != null ? label + "  (roster)" : label);
            var before = Registry.BattleName(unit);
            var after = TextField(fieldRect, before);
            if (after != before)
            {
                Registry.SetBattleName(unit, after);
            }
        }
        else if (row.Roster != null)
        {
            var unit = row.Roster;
            var label = unit.DefaultName.Length > 0 ? unit.DefaultName : unit.Identifier;
            GUI.Label(labelRect, unit.IsHero ? label + "  hero" : $"{label}  lv {unit.Level}");
            var before = Registry.RosterName(unit);
            var after = TextField(fieldRect, before);
            if (after != before)
            {
                Registry.SetRosterName(unit, after);
            }
        }
    }

    /// <summary>A one-line text box, built from the same two calls Unity's own TextField makes.</summary>
    private static string TextField(Rect rect, string text)
    {
        var content = new GUIContent(text);
        var id = GUIUtility.GetControlID(FocusType.Keyboard, rect);
        GUI.DoTextField(rect, id, content, false, NameStore.MaxLength, GUI.skin.textField);
        return NameStore.Clean(content.text);
    }

    private static bool Inside(Vector2 point, float left, float top, float width, float height)
        => point.x >= left && point.x <= left + width && point.y >= top && point.y <= top + height;

    private static void Scroll(int rows, int lastFirst)
    {
        var target = Math.Clamp(_firstRow + rows, 0, lastFirst);
        if (target != _firstRow)
        {
            _firstRow = target;
            GUIUtility.keyboardControl = 0; // the boxes move, so the cursor must not stay behind in another unit's box
        }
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
        _firstRow = 0;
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
        Rows.Clear();

        var battle = new List<BattleUnit>();
        if (Registry.InBattle)
        {
            foreach (var unit in Registry.BattleByEntity.Values)
            {
                if (unit.SeenStamp == Registry.Stamp)
                {
                    battle.Add(unit);
                }
            }

            battle.Sort((a, b) => a.EntityId.CompareTo(b.EntityId));
        }

        if (battle.Count > 0)
        {
            Rows.Add(new Row { Header = "IN THIS BATTLE" });
            foreach (var unit in battle)
            {
                Rows.Add(new Row { Battle = unit });
            }
        }

        var roster = new List<RosterUnit>(Registry.RosterByKey.Values);
        roster.Sort((a, b) =>
        {
            var byForce = a.StrikeForceId.CompareTo(b.StrikeForceId);
            return byForce != 0 ? byForce : a.UnitId.CompareTo(b.UnitId);
        });

        var lastForce = int.MinValue;
        foreach (var unit in roster)
        {
            if (unit.StrikeForceId != lastForce)
            {
                lastForce = unit.StrikeForceId;
                var force = unit.StrikeForceName.Length > 0 ? unit.StrikeForceName : $"strike force {unit.StrikeForceId}";
                Rows.Add(new Row { Header = $"CRUSADE ROSTER: {force}  (names are kept)" });
            }

            Rows.Add(new Row { Roster = unit });
        }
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
                    NamesPlugin.Logger.LogInfo($"[{NamesPlugin.Name}] a name box has the cursor: keyboard held back from the game.");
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
