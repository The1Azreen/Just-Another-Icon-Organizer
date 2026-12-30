using System.Runtime.InteropServices;
using IconOrganizer.Core;

namespace IconOrganizer.Shell;

/// <summary>Reads and moves the icons of Explorer's desktop view. Call it from one STA thread.</summary>
public static class DesktopView
{
    const uint FWF_AUTOARRANGE = 0x1, FWF_SNAPTOGRID = 0x4;
    const uint SVSI_POSITIONITEM = 0x80;
    const uint SVGIO_ALLVIEW = 0x2;
    static readonly Guid SID_STopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");

    public static DesktopSnapshot Read()
    {
        var (view, origin, list) = Open();
        try
        {
            var icons = new List<DesktopIcon>();
            ForEachItem(view, (pidl, key, name) =>
            {
                var p = view.GetItemPosition(pidl);
                icons.Add(new DesktopIcon(key, name, new Pt(p.X + origin.X, p.Y + origin.Y)));
                return false;
            });
            var spacing = new POINT();
            view.GetSpacing(ref spacing);
            var flags = view.GetCurrentFolderFlags();
            view.GetViewModeAndIconSize(out _, out var iconSize);
            return new DesktopSnapshot(icons, new Pt(spacing.X, spacing.Y), iconSize,
                (flags & FWF_AUTOARRANGE) != 0, (flags & FWF_SNAPTOGRID) != 0,
                Renaming: list != 0 && Native.FindWindowEx(list, 0, "Edit", null) != 0);
        }
        finally { Marshal.FinalReleaseComObject(view); }
    }

    /// <summary>Moves icons to the given screen positions. Turns "Auto arrange icons" off, since it would undo the move.</summary>
    public static void Move(IReadOnlyDictionary<string, Pt> targets)
    {
        if (targets.Count == 0) return;
        var (view, origin, _) = Open();
        var pidls = new List<nint>();
        try
        {
            var points = new List<POINT>();
            view.SetCurrentFolderFlags(FWF_AUTOARRANGE, 0);
            ForEachItem(view, (pidl, key, _) =>
            {
                if (!targets.TryGetValue(key, out var p)) return false;
                pidls.Add(pidl);
                points.Add(new POINT { X = p.X - origin.X, Y = p.Y - origin.Y });
                return true;
            });
            if (pidls.Count > 0)
                view.SelectAndPositionItems((uint)pidls.Count, [.. pidls], [.. points], SVSI_POSITIONITEM);
        }
        finally
        {
            foreach (var pidl in pidls) Marshal.FreeCoTaskMem(pidl);
            Marshal.FinalReleaseComObject(view);
        }
    }

    public static void SetSnapToGrid(bool on)
    {
        var (view, _, _) = Open();
        try { view.SetCurrentFolderFlags(FWF_SNAPTOGRID, on ? FWF_SNAPTOGRID : 0); }
        finally { Marshal.FinalReleaseComObject(view); }
    }

    /// <summary>Calls <paramref name="visit"/> for each icon. The visitor returns true to keep (and later free) the pidl.</summary>
    static void ForEachItem(IFolderView2 view, Func<nint, string, string, bool> visit)
    {
        Native.SHGetDesktopFolder(out var desktop);
        try
        {
            var count = view.ItemCount(SVGIO_ALLVIEW);
            for (var i = 0; i < count; i++)
            {
                var pidl = view.Item(i);
                var kept = false;
                try
                {
                    if (Native.SHCreateItemWithParent(0, desktop, pidl, typeof(IShellItem).GUID, out var item) < 0 || item is null)
                        continue;
                    var key = DisplayName(item, 0x80028000);  // SIGDN_DESKTOPABSOLUTEPARSING: a path or ::{CLSID}
                    var name = DisplayName(item, 0);
                    Marshal.ReleaseComObject(item);
                    if (key is not null) kept = visit(pidl, key, name ?? key);
                }
                finally { if (!kept) Marshal.FreeCoTaskMem(pidl); }
            }
        }
        finally { Marshal.Release(desktop); }
    }

    static string? DisplayName(IShellItem item, uint form)
    {
        if (item.GetDisplayName(form, out var p) < 0) return null;
        var text = Marshal.PtrToStringUni(p);
        Marshal.FreeCoTaskMem(p);
        return text;
    }

    /// <summary>Finds the desktop view, and the screen position of its top-left corner (negative when a screen is left of or above the primary).</summary>
    static (IFolderView2 View, POINT Origin, nint List) Open()
    {
        var windows = (IShellWindows)new ShellWindows();
        try
        {
            object loc = 0, root = Type.Missing;
            var desktop = windows.FindWindowSW(ref loc, ref root, 8 /* SWC_DESKTOP */, out _, 1 /* SWFO_NEEDDISPATCH */)
                ?? throw new InvalidOperationException("Explorer's desktop isn't available.");
            var browser = (IShellBrowser)((IServiceProvider)desktop).QueryService(SID_STopLevelBrowser, typeof(IShellBrowser).GUID);
            var shellView = browser.QueryActiveShellView();
            var hwnd = ((IShellView)shellView).GetWindow();
            var list = Native.FindWindowEx(hwnd, 0, "SysListView32", null);
            var origin = new POINT();
            Native.ClientToScreen(list != 0 ? list : hwnd, ref origin);
            return ((IFolderView2)shellView, origin, list);
        }
        finally { Marshal.ReleaseComObject(windows); }
    }
}
