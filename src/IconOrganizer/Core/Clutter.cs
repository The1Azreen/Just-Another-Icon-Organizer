namespace IconOrganizer.Core;

/// <summary>A shortcut that may be thrown away, and why. Shortcuts with the same group above 0 do the same thing; -1 means unused.</summary>
public sealed record ClutterItem(string Key, string Name, string Reason, int Group);

/// <summary>How often something was opened, and when last (UTC).</summary>
public readonly record struct Usage(int Count, DateTime Last)
{
    public Usage And(Usage other) => new(Math.Max(Count, other.Count), Last > other.Last ? Last : other.Last);

    /// <summary>What a shortcut starts. With arguments, the program alone says nothing about the shortcut.</summary>
    public static string Start(string target, string arguments) => arguments.Length == 0 ? target : $"{target} {arguments}";

    /// <summary>How a desktop icon was used, also when its program was opened from the Start menu or the taskbar.</summary>
    public static Usage Of(AppInfo info, IReadOnlyDictionary<string, Usage> known) =>
        known.GetValueOrDefault(info.Key).And(known.GetValueOrDefault(Start(info.Target, info.Arguments))).And(known.GetValueOrDefault(info.AppId));
}

/// <summary>Finds shortcuts that lead nowhere and shortcuts that do the same as another one.</summary>
public static class ClutterFinder
{
    public static List<ClutterItem> Find(IEnumerable<AppInfo> icons, Func<string, bool> isMissing)
    {
        var shortcuts = icons.Where(i => IsShortcut(i.Key) && i.Target.Length > 0).ToList();
        var broken = shortcuts.Where(i => isMissing(i.Target)).ToList();
        var result = broken.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(i => new ClutterItem(i.Key, i.Name, $"Leads to {i.Target}, which is gone", 0)).ToList();

        var group = 0;
        foreach (var same in shortcuts.Except(broken)
                     .GroupBy(i => (i.Target.Trim().ToLowerInvariant(), i.Arguments.Trim().ToLowerInvariant()))
                     .Where(g => g.Count() > 1).OrderBy(g => g.First().Name, StringComparer.CurrentCultureIgnoreCase))
        {
            group++;
            foreach (var i in same)
                result.Add(new ClutterItem(i.Key, i.Name, $"Same as {string.Join(", ", same.Where(o => o != i).Select(o => $"\"{o.Name}\""))}", group));
        }
        return result;
    }

    /// <summary>
    /// Shortcuts to programs that were last opened before a date, as far as Windows knows. A program without
    /// any record is left out: some start by themselves or through a launcher, so that proves nothing.
    /// </summary>
    public static List<ClutterItem> FindUnused(IEnumerable<AppInfo> icons, IReadOnlyDictionary<string, Usage> usage, IReadOnlySet<string> running, DateTime since) => icons
        // Windows doesn't keep count for web addresses and games in launchers. A new shortcut hasn't had its chance yet.
        .Where(i => i.Key.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && i.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && i.Created < since)
        .Where(i => !running.Any(r => Path.GetFileNameWithoutExtension(i.Target).Equals(r, StringComparison.OrdinalIgnoreCase)
            || i.Arguments.Contains(r + ".exe", StringComparison.OrdinalIgnoreCase)))
        .Select(i => (Info: i, Usage.Of(i, usage).Last)).Where(i => i.Last != default && i.Last < since).OrderBy(i => i.Last).ThenBy(i => i.Info.Name, StringComparer.CurrentCultureIgnoreCase)
        .Select(i => new ClutterItem(i.Info.Key, i.Info.Name, $"Last opened {i.Last.ToLocalTime():d MMM yyyy}", -1)).ToList();

    public static bool IsShortcut(string key) =>
        key.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || key.EndsWith(".url", StringComparison.OrdinalIgnoreCase);

    /// <summary>True only when a file on a built-in drive is certainly gone, not when it just can't be seen now.</summary>
    public static bool IsMissing(string target)
    {
        try
        {
            if (target.Length < 3 || target[1] != ':' || target[2] != '\\') return false;
            var drive = new DriveInfo(target[..1]);
            if (drive.DriveType != DriveType.Fixed || !drive.IsReady) return false;
            if (File.Exists(target) || Directory.Exists(target)) return false;
            // Windows also says "doesn't exist" about files in folders we may not open, such as WindowsApps.
            var folder = Path.GetDirectoryName(target);
            while (folder is not null && !Directory.Exists(folder)) folder = Path.GetDirectoryName(folder);
            if (folder is null) return false;
            using var entries = Directory.EnumerateFileSystemEntries(folder).GetEnumerator();
            entries.MoveNext();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }
}
