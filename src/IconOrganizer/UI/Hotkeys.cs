using System.Runtime.InteropServices;
using System.Windows.Input;

namespace IconOrganizer.UI;

/// <summary>Keyboard shortcuts that work in every program, registered on one window.</summary>
public sealed class Hotkeys(nint window)
{
    public const int Message = 0x312;  // WM_HOTKEY
    readonly List<string> _actions = [];

    /// <summary>Replaces all shortcuts. Returns those that another program already uses.</summary>
    public List<string> Register(IReadOnlyDictionary<string, string> gestures)
    {
        Clear();
        var refused = new List<string>();
        foreach (var (action, gesture) in gestures)
        {
            if (!TryParse(gesture, out var modifiers, out var key)) continue;
            _actions.Add(action);
            const uint noRepeat = 0x4000;
            if (!RegisterHotKey(window, _actions.Count, (uint)modifiers | noRepeat, (uint)KeyInterop.VirtualKeyFromKey(key))) refused.Add(gesture);
        }
        return refused;
    }

    public void Clear()
    {
        for (var id = 1; id <= _actions.Count; id++) UnregisterHotKey(window, id);
        _actions.Clear();
    }

    public string? ActionOf(int id) => id >= 1 && id <= _actions.Count ? _actions[id - 1] : null;

    /// <summary>A name such as "Ctrl+Alt+S", or null when these keys can't be a shortcut on their own.</summary>
    public static string? Describe(ModifierKeys modifiers, Key key)
    {
        if (key is Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.System or Key.ImeProcessed or Key.DeadCharProcessed) return null;
        // A plain letter would stop working everywhere else.
        if ((modifiers & ~ModifierKeys.Shift) == 0 && key is not (>= Key.F13 and <= Key.F24)) return null;
        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(key is >= Key.D0 and <= Key.D9 ? key.ToString()[1..] : key.ToString());
        return string.Join("+", parts);
    }

    public static bool TryParse(string gesture, out ModifierKeys modifiers, out Key key)
    {
        (modifiers, key) = (ModifierKeys.None, Key.None);
        var parts = gesture.Split('+');
        foreach (var part in parts[..^1])
        {
            ModifierKeys? m = part switch { "Ctrl" => ModifierKeys.Control, "Alt" => ModifierKeys.Alt, "Shift" => ModifierKeys.Shift, "Win" => ModifierKeys.Windows, _ => null };
            if (m is null) return false;
            modifiers |= m.Value;
        }
        var name = parts[^1];
        if (name.Length == 1 && char.IsAsciiDigit(name[0])) name = "D" + name;
        return Enum.TryParse(name, out key) && Describe(modifiers, key) == gesture;
    }

    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint window, int id);
}
