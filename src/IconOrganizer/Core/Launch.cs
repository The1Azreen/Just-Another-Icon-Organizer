namespace IconOrganizer.Core;

/// <summary>Something the quick launcher can open.</summary>
public sealed record LaunchItem(string Key, string Name, bool OnDesktop, int Uses = 0);

public static class LaunchSearch
{
    /// <summary>The best matches: names that start with the text, then words that do, then anything that contains it.</summary>
    public static List<LaunchItem> Find(IEnumerable<LaunchItem> items, string text, int max = 8)
    {
        text = text.Trim();
        return items.Select(i => (Item: i, Rank: Rank(i.Name, text))).Where(i => i.Rank < 4)
            .OrderBy(i => i.Rank).ThenByDescending(i => i.Item.Uses).ThenByDescending(i => i.Item.OnDesktop).ThenBy(i => i.Item.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(i => i.Item).DistinctBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).Take(max).ToList();
    }

    static int Rank(string name, string text)
    {
        const StringComparison any = StringComparison.CurrentCultureIgnoreCase;
        if (text.Length == 0) return 3;
        if (name.StartsWith(text, any)) return 0;
        if (name.Split(' ', '-', '_', '.', '(').Any(w => w.StartsWith(text, any))) return 1;
        // "vsc" finds Visual Studio Code.
        var initials = string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w[0]));
        if (text.Length > 1 && initials.StartsWith(text, any)) return 2;
        return name.Contains(text, any) ? 3 : 4;
    }
}

public sealed partial class Controller
{
    /// <summary>The desktop's icons and the Start menu's programs.</summary>
    public Task<List<LaunchItem>> ReadLaunchItemsAsync()
    {
        var icons = Desktop.Icons;
        return _shell.Run(() =>
        {
            var usage = _windows.ReadUsage();
            int Uses(string key) => (InfoOf(key) is { } info ? Usage.Of(info, usage) : usage.GetValueOrDefault(key)).Count;
            var items = icons.Select(i => new LaunchItem(i.Key, i.Name, true, Uses(i.Key))).ToList();
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            foreach (var folder in new[] { Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu }.Select(Environment.GetFolderPath).Where(Directory.Exists))
                items.AddRange(Directory.EnumerateFiles(folder, "*.lnk", options).Select(f => new LaunchItem(f, Path.GetFileNameWithoutExtension(f), false, Uses(f))));
            return items;
        });
    }

    public async Task<System.Windows.Media.Imaging.BitmapSource?> ImageOfAsync(string key)
    {
        if (!Images.TryGetValue(key, out var image)) Images[key] = image = await _shell.Run(() => Shell.IconImages.Load(key, 48));
        return image;
    }
}
