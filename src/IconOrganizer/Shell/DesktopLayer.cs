using System.Runtime.InteropServices;
using IconOrganizer.Core;

namespace IconOrganizer.Shell;

/// <summary>Keeps windows directly on top of the desktop icons, below every other window.</summary>
static class DesktopLayer
{
    delegate void WinEvent(nint hook, uint type, nint window, int obj, int child, uint thread, uint time);
    static WinEvent? _callback;  // Windows holds on to it, so it must not be collected
    static nint _hook;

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

    public static bool IsInFront()
    {
        var name = new char[64];
        var length = GetClassName(GetForegroundWindow(), name, name.Length);
        return new string(name, 0, length) is "Progman" or "WorkerW";
    }

    /// <summary>Makes a window ignore the mouse and stay out of Alt+Tab.</summary>
    public static void MakeGhost(nint window)
    {
        const int exStyle = -20;
        const long transparent = 0x20, toolWindow = 0x80, noActivate = 0x8000000;
        SetWindowLongPtr(window, exStyle, (nint)(GetWindowLongPtr(window, exStyle) | transparent | toolWindow | noActivate));
    }

    public static void Place(nint window, Box b)
    {
        const uint noZOrder = 0x4, noActivate = 0x10;
        SetWindowPos(window, 0, b.X, b.Y, b.W, b.H, noZOrder | noActivate);
    }

    /// <summary>Puts the windows right above the icons.</summary>
    public static void Restack(IReadOnlyCollection<nint> windows)
    {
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
    public static void Watch(Action foregroundChanged)
    {
        const uint foreground = 0x3;
        if (_hook != 0) return;
        _callback = (_, _, _, _, _, _, _) => foregroundChanged();
        _hook = SetWinEventHook(foreground, foreground, 0, _callback, 0, 0, 0);
    }

    public static void Unwatch()
    {
        if (_hook != 0) UnhookWinEvent(_hook);
        (_hook, _callback) = (0, null);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindow(string cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(nint window, [Out] char[] name, int max);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern nint GetWindow(nint window, uint which);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern nint SetWindowLongPtr(nint window, int index, nint value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint min, uint max, nint module, WinEvent callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
}
