namespace IconOrganizer.Core;

/// <summary>A shortcut that may be thrown away, and why. Shortcuts with the same group do the same thing.</summary>
public sealed record ClutterItem(string Key, string Name, string Reason, int Group);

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
