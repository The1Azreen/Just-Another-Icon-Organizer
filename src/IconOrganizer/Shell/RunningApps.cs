using System.Diagnostics;

namespace IconOrganizer.Shell;

/// <summary>The programs that are running now.</summary>
public static class RunningApps
{
    public static HashSet<string> Names() => Read(_ => true);

    /// <summary>Only programs with a window, for a list to choose from.</summary>
    public static HashSet<string> WithWindow() => Read(p => p.MainWindowHandle != 0);

    // They fill the screen too, but not with a game.
    static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "zen", "librewolf", "waterfox", "arc", "vlc", "mpc-hc64", "mpc-hc", "mpc-be64", "mpc-be",
        "mpv", "PotPlayerMini64", "PotPlayerMini", "Plex", "Jellyfin Media Player", "stremio", "FreeTube", "Spotify", "POWERPNT", "Zoom", "ms-teams", "Discord",
        "obs64", "explorer", "LockApp", "LogonUI", "mstsc", "parsecd", "Moonlight", "ApplicationFrameHost",
    };

    public static bool IsGameFullscreen()
    {
        const int busy = 2, fullscreen3D = 3;
        if (Native.SHQueryUserNotificationState(out var state) != 0 || state is not (busy or fullscreen3D)) return false;
        GetWindowThreadProcessId(GetForegroundWindow(), out var id);
        try
        {
            using var process = Process.GetProcessById((int)id);
            return id != 0 && !NotGames.Contains(process.ProcessName);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint process);

    static HashSet<string> Read(Func<Process, bool> include)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
            using (process)
                try { if (include(process)) names.Add(process.ProcessName); }
                catch (InvalidOperationException) { }  // it has just closed
        return names;
    }
}
