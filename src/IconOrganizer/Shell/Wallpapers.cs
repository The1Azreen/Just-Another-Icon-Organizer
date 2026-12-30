using System.Runtime.InteropServices;

namespace IconOrganizer.Shell;

/// <summary>Reads and sets the wallpaper of each screen. Screens have the same ids as in <see cref="Displays"/>.</summary>
public static class Wallpapers
{
    public static Dictionary<string, string> Read() => With(w =>
    {
        var result = new Dictionary<string, string>();
        for (uint i = 0; i < w.GetMonitorDevicePathCount(); i++)
        {
            var id = w.GetMonitorDevicePathAt(i);
            // Screens that were connected before are listed too, but have no wallpaper to read.
            if (id.Length > 0 && w.GetWallpaper(id, out var file) == 0 && !string.IsNullOrEmpty(file)) result[id] = file;
        }
        return result;
    });

    public static void Set(IReadOnlyDictionary<string, string> files) => With(w =>
    {
        foreach (var (id, file) in files) w.SetWallpaper(id, file);
        return true;
    });

    static T With<T>(Func<IDesktopWallpaper, T> work)
    {
        var wallpaper = (IDesktopWallpaper)new DesktopWallpaper();
        try { return work(wallpaper); }
        finally { Marshal.ReleaseComObject(wallpaper); }
    }

    [ComImport, Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")] class DesktopWallpaper;

    // Only the first methods are needed. Their order defines the vtable.
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string file);
        [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] out string? file);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
    }
}
