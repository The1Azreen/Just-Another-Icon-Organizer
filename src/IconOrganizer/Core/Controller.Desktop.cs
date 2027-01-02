namespace IconOrganizer.Core;

/// <summary>What is on the desktop now: pages of groups, all icons or none.</summary>
public sealed partial class Controller
{
    public IconPage? CurrentPage => Data.Pages.FirstOrDefault(p => p.Id == Data.Page);

    /// <summary>Tells which icons are to be seen on a page, with the tabs that are open now.</summary>
    Func<string, bool> IsOnPage(IconPage? page)
    {
        var behind = BehindTabs(page);
        return key => !behind.Contains(key) && (page is null || IsPinned(key) || page.Groups.Contains(CategoryOf(key) ?? Category.Other));
    }

    /// <summary>The desktop without the icons that the page leaves out.</summary>
    DesktopSnapshot OnPage(DesktopSnapshot desktop)
    {
        lock (Data.Rolled)
            return !Data.Rolled.Parked || Data.Rolled.Paged.Count == 0 ? desktop : desktop with { Icons = desktop.Icons.Where(i => !Data.Rolled.Paged.Contains(i.Key)).ToList() };
    }

    public IconPage AddPage()
    {
        var page = new IconPage { Name = "New page" };
        for (var n = 2; Data.Pages.Any(p => p.Name == page.Name); n++) page.Name = $"New page {n}";
        Data.Pages.Add(page);
        Save();
        Changed?.Invoke();
        return page;
    }

    public async Task DeletePageAsync(IconPage page)
    {
        Data.Pages.Remove(page);
        Data.Hotkeys.Remove("page:" + page.Id);
        Save();
        if (Data.Page == page.Id) await ShowPageAsync(null);
        Changed?.Invoke();
    }

    /// <summary>Shows the page after the current one, then all icons, then the first page again.</summary>
    public Task ShowNextPageAsync()
    {
        if (Data.Pages.Count == 0)
        {
            Said?.Invoke("There are no pages yet", false);
            return Task.CompletedTask;
        }
        return ShowPageAsync(Data.Pages.ElementAtOrDefault(CurrentPage is { } now ? Data.Pages.IndexOf(now) + 1 : 0));
    }

    /// <summary>Puts the icons of a page on the desktop and the others away; null shows every icon.</summary>
    public async Task ShowPageAsync(IconPage? page, bool quiet = false)
    {
        await _oneChange.WaitAsync();
        try
        {
            Desktop = await _shell.Run(ReadDesktop);
            if (Desktop.Icons.Any(i => !Kinds.ContainsKey(i.Key))) await ClassifyAsync();
            var rolled = Data.Rolled;
            var onPage = IsOnPage(page);
            var behind = BehindTabs(page);
            var hide = Desktop.Icons.Select(i => i.Key).Where(k => !onPage(k)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var leaving = hide.Where(k => !IsAway(k)).ToList();
            var tuckIn = hide.Where(k => behind.Contains(k) && !IsAway(k)).ToList();
            List<string> back;
            var swap = rolled.Parked;  // "Align icons to grid" is off already, so both can go in one move
            lock (rolled)
            {
                back = !rolled.Parked ? [] : rolled.Paged.Where(k => !hide.Contains(k)).ToList();
                // A rolled up group opens when its tab is clicked again.
                if (rolled.Parked) rolled.Paged.UnionWith(behind.Where(rolled.Home.ContainsKey));
            }
            await _shell.Run(() => { PutAway(hide, paged: true, Desktop); TuckIn(tuckIn); return true; });
            (Data.Page, rolled.SetupKey) = (page?.Id, Setup.Key);
            Save();  // before anything moves, so the places aren't lost if the app is stopped now
            await _shell.Run(() =>
            {
                if (swap && back.Count > 0) { BringBack(back, forget: true, Desktop, leaving); return true; }
                if (hide.Count > 0) Park();
                if (back.Count > 0) BringBack(back, forget: true);
                return true;
            });
            Save();
            if (!quiet) Said?.Invoke(page is null ? "Showing all icons" : $"Showing \"{page.Name}\"", false);
        }
        catch (Exception e) { Fail("Couldn't change the page", e); }
        finally { _oneChange.Release(); }
        Changed?.Invoke();
        _ = UnrollLooseAsync();
    }

    // ---- Hiding every icon ----

    /// <summary>Hides all icons, or shows them again, like Explorer's own "Show desktop icons".</summary>
    public async Task ToggleIconsAsync()
    {
        try
        {
            var show = !_windows.AreIconsVisible();
            Data.IconsHidden = !show;
            Save();  // first, so they are shown again even if the app is stopped now
            await _shell.Run(() => { _windows.SetIconsVisible(show); return true; });
            Said?.Invoke(show ? "Your icons are back" : "Hid all icons", false);
        }
        catch (Exception e) { Fail("Couldn't hide or show the icons", e); }
        Changed?.Invoke();
    }

    /// <summary>Shows the icons again if this app hid them.</summary>
    public void ShowHiddenIcons()
    {
        if (!Data.IconsHidden) return;
        if (!_windows.AreIconsVisible()) _windows.SetIconsVisible(true);
        Data.IconsHidden = false;
        Save();
    }

    // ---- Things a shortcut key or the launcher can do ----

    public IEnumerable<(string Action, string Name)> Actions =>
    [
        ("sort", "Sort desktop"), ("undo", "Undo the last change"), ("icons", "Hide or show all icons"),
        .. Data.Pages.Count > 0 ? new[] { ("page:next", "Next page"), ("page:", "Show all icons") } : [],
        .. Data.Pages.Select(p => ("page:" + p.Id, $"Show {p.Name}")),
        .. SharedBoxes.Where(t => t.Groups.Count > 1).Select(t => ("tabs:" + t.Id, $"Next tab: {string.Join(", ", t.Groups.Select(g => Data.GroupOf(g).Name))}")),
        .. SharedBoxes.SelectMany(t => t.Groups).Select(g => ("tab:" + g, $"Open the tab {Data.GroupOf(g).Name}")),
        .. Data.Presets.Select(p => ("preset:" + p.Id, $"Apply {p.Name}")),
    ];

    public Task DoAsync(string action)
    {
        if (action == "sort") return ApplySortAsync();
        if (action == "undo") return UndoAsync();
        if (action == "icons") return ToggleIconsAsync();
        if (action == "page:next") return ShowNextPageAsync();
        if (action.StartsWith("tab:", StringComparison.Ordinal)) return ShowTabAsync(action["tab:".Length..]);
        if (action.StartsWith("tabs:", StringComparison.Ordinal)) return ShowNextTabAsync(Data.Tabs.FirstOrDefault(t => "tabs:" + t.Id == action));
        if (action == "page:") return ShowPageAsync(null);
        if (Data.Pages.FirstOrDefault(p => "page:" + p.Id == action) is { } page) return ShowPageAsync(page);
        return Data.Presets.FirstOrDefault(p => "preset:" + p.Id == action) is { } preset ? ApplyPresetAsync(preset) : Task.CompletedTask;
    }
}
