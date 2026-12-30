using System.Runtime.InteropServices;

namespace IconOrganizer.Shell;

/// <summary>Keeps windows directly on top of the desktop icons, below every other window.</summary>
static class DesktopLayer
{
    delegate void WinEvent(nint hook, uint type, nint window, int obj, int child, uint thread, uint time);
    static WinEvent? _callback;  // Windows holds on to it, so it must not be collected
    static nint _hook;
    static Action? _foregroundChanged;
    static readonly Dictionary<object, List<nint>> _kept = [];

    /// <summary>The window that holds the icons. After "show desktop" or with some wallpapers it is a different one.</summary>
    static (nint Host, nint View) Find()
    {
        var host = FindWindow("Progman", null);
        var view = Native.FindWindowEx(host, 0, "SHELLDLL_DefView", null);
        for (host = view == 0 ? 0 : host; view == 0; )
        {
            host = Native.FindWindowEx(0, host, "WorkerW", null);
            if (host == 0) return default;
            view = Native.FindWindowEx(host, 0, "SHELLDLL_DefView", null);
        }
        return (host, view);
    }

    public static bool IconsVisible => Find().View is var view && view != 0 && Native.FindWindowEx(view, 0, "SysListView32", null) is var list && list != 0 && IsWindowVisible(list);

    /// <summary>Uses the switch behind "Show desktop icons" in the desktop's own menu.</summary>
    public static void SetIconsVisible(bool on)
    {
        const uint command = 0x111;
        const int toggle = 0x7402;
        if (on != IconsVisible) SendMessageTimeout(Find().View, command, toggle, 0, 2, 3000, out _);
    }

    /// <summary>Whether a point is on the desktop itself, with no icon there that was just clicked.</summary>
    public static bool IsEmptySpot(int x, int y)
    {
        const uint selectedCount = 0x1032;
        var window = WindowFromPoint(new() { X = x, Y = y });
        var (host, view) = Find();
        if (view == 0) return false;
        var list = Native.FindWindowEx(view, 0, "SysListView32", null);
        if (window == list) return SendMessageTimeout(list, selectedCount, 0, 0, 2, 500, out var count) != 0 && count == 0;
        return window == view || window == host || NameOf(window) is "Progman" or "WorkerW";
    }

    static string NameOf(nint window)
    {
        var name = new char[64];
        return new string(name, 0, GetClassName(window, name, name.Length));
    }

    public static bool IsInFront()
    {
        return NameOf(GetForegroundWindow()) is "Progman" or "WorkerW";
    }

    /// <summary>Keeps an owner's windows right above the icons from now on, whatever comes to the front. None ends it.</summary>
    public static void Keep(object owner, List<nint> windows)
    {
        if (_kept.Count == 0 && windows.Count > 0) ForegroundChanged += Restack;
        var some = _kept.Count > 0 || windows.Count > 0;
        if (windows.Count > 0) _kept[owner] = windows;
        else _kept.Remove(owner);
        if (_kept.Count > 0) Restack();
        else if (some) ForegroundChanged -= Restack;
    }

    /// <summary>Puts all those windows right above the icons.</summary>
    public static void Restack()
    {
        var windows = _kept.Values.SelectMany(w => w).ToList();
        if (windows.Count == 0) return;
        const uint previous = 3, noSize = 0x1, noMove = 0x2, noActivate = 0x10;
        var host = Find().Host;
        if (host == 0) return;
        var above = GetWindow(host, previous);
        var right = 0;
        // Hidden windows in between, such as the ones WPF makes to stay off the taskbar, don't matter.
        for (; above != 0 && (windows.Contains(above) || !IsWindowVisible(above)); above = GetWindow(above, previous))
            if (windows.Contains(above)) right++;
        if (right == windows.Count) return;
        // Going below a window that is always on top would make ours always on top too.
        if (above != 0 && (GetWindowLongPtr(above, -20) & 0x8) != 0) above = 0;
        foreach (var window in windows) SetWindowPos(window, above, 0, 0, 0, 0, noSize | noMove | noActivate);
    }

    /// <summary>Calls back whenever another window comes to the front.</summary>
    public static event Action ForegroundChanged
    {
        add
        {
            const uint foreground = 0x3;
            _foregroundChanged += value;
            if (_hook != 0) return;
            _callback = (_, _, _, _, _, _, _) => _foregroundChanged?.Invoke();
            _hook = SetWinEventHook(foreground, foreground, 0, _callback, 0, 0, 0);
        }
        remove
        {
            _foregroundChanged -= value;
            if (_foregroundChanged is not null || _hook == 0) return;
            UnhookWinEvent(_hook);
            (_hook, _callback) = (0, null);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindow(string cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(nint window, [Out] char[] name, int max);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern nint WindowFromPoint(POINT at);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] static extern nint SendMessageTimeout(nint window, uint message, nint w, nint l, uint flags, uint wait, out nint result);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern nint GetWindow(nint window, uint which);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint min, uint max, nint module, WinEvent callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
}
