using System.Diagnostics;

namespace IconOrganizer.Shell;

/// <summary>The programs that are running now.</summary>
public static class RunningApps
{
    public static HashSet<string> Names() => Read(_ => true);

    /// <summary>Only programs with a window, for a list to choose from.</summary>
    public static HashSet<string> WithWindow() => Read(p => p.MainWindowHandle != 0);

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
