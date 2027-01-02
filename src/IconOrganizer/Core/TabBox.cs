namespace IconOrganizer.Core;

/// <summary>A box on the desktop that several groups share. One group is in it; the others are away until their tab is clicked.</summary>
public sealed class TabBox
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>In the order of the tabs.</summary>
    public List<string> Groups { get; set; } = [];
    /// <summary>The group whose tab was clicked last.</summary>
    public string Shown { get; set; } = "";
    /// <summary>Null while there are fewer than two groups, because then there is nothing to share.</summary>
    public Area? Place { get; set; }

    internal TabBox Copy() => new() { Id = Id, Groups = [.. Groups], Shown = Shown, Place = Place };
}

/// <summary>Where the icons of groups with tabs go. Groups in one box use the same spots, because only one of them is there at a time.</summary>
public static class TabPlanner
{
    static (int Left, int Top, int Right, int Bottom) Span(Area area, Grid g)
    {
        var cells = area.Cells(g).ToList();
        // On a much coarser grid no cell has its middle in the area.
        if (cells.Count == 0) cells.Add(new(Math.Clamp((int)(area.X * g.Cols), 0, g.Cols - 1), Math.Clamp((int)(area.Y * g.Rows), 0, g.Rows - 1)));
        return (cells.Min(c => c.Col), cells.Min(c => c.Row), cells.Max(c => c.Col), cells.Max(c => c.Row));
    }

    static Area Of(Grid g, int left, int top, int cols, int rows) => new(g.Screen.Id, (double)left / g.Cols, (double)top / g.Rows, (double)cols / g.Cols, (double)rows / g.Rows);

    /// <summary>The same area when it holds enough cells, or else a larger one that starts at the same corner as far as the screen allows.</summary>
    public static Area Grow(Area area, Grid g, int icons)
    {
        var (left, top, right, bottom) = Span(area, g);
        int cols = right - left + 1, rows = bottom - top + 1;
        if (cols * rows >= Math.Min(icons, g.Capacity) && area.Cells(g).Any()) return area;
        while (cols * rows < icons && top + rows < g.Rows) rows++;
        while (cols * rows < icons && left + cols < g.Cols) cols++;
        while (cols * rows < icons && top > 0) { top--; rows++; }
        while (cols * rows < icons && left > 0) { left--; cols++; }
        return Of(g, left, top, cols, rows);
    }

    /// <summary>A new box at the corner of another one, wide enough for its tabs.</summary>
    public static Area Start(Grid g, Box? at, int tabs, int icons)
    {
        var corner = at is { } b ? g.CellUnder(new(b.X + 1, b.Y + 1)) : new Cell(0, 0);
        var wide = at is { } box ? (int)Math.Round((double)box.W / g.CellW) : 1;
        var cols = Math.Clamp(Math.Max(wide, tabs + 1), 1, g.Cols);
        cols = Math.Clamp(Math.Max(cols, (int)Math.Ceiling((double)icons / g.Rows)), 1, g.Cols);
        var rows = Math.Clamp((int)Math.Ceiling((double)icons / cols), 1, g.Rows);
        return Of(g, Math.Min(corner.Col, g.Cols - cols), Math.Min(corner.Row, g.Rows - rows), cols, rows);
    }

    /// <summary>The area in screen coordinates.</summary>
    public static Box Bounds(Area area, Grid g)
    {
        var (left, top, right, bottom) = Span(area, g);
        Box a = g.CellBox(new(left, top)), b = g.CellBox(new(right, bottom));
        return new(a.X, a.Y, b.Right - a.X, b.Bottom - a.Y);
    }

    /// <summary>
    /// Changes a plan so that every group with a tab is inside its box and nothing else is. Icons that are in their box already stay
    /// where they are in it, unless <paramref name="order"/> tells how to sort them.
    /// </summary>
    public static Placement Fit(Placement plan, DesktopSnapshot desktop, DisplaySetup setup, IReadOnlyList<(Area Place, IReadOnlyList<string> Groups)> boxes,
        Func<string, string?> categoryOf, SortOptions options, Func<string, bool> isPinned, IReadOnlyCollection<Box> covered, Func<IEnumerable<DesktopIcon>, IEnumerable<DesktopIcon>>? order = null)
    {
        var board = new Board(setup, desktop.Spacing, desktop.IconSize);
        if (boxes.Count == 0 || board.Grids.Count == 0) return plan;
        var targets = new Dictionary<string, Pt>(plan.Targets, StringComparer.OrdinalIgnoreCase);
        Pt At(DesktopIcon i) => targets.GetValueOrDefault(i.Key, i.Pos);
        var unplaced = plan.Unplaced;

        foreach (var part in covered) board.Block(part);
        foreach (var icon in desktop.Icons.Where(i => isPinned(i.Key))) board.TakeAt(icon.Pos);
        var free = desktop.Icons.Where(i => !isPinned(i.Key)).ToLookup(i => categoryOf(i.Key) ?? Category.Other);
        var tooMany = new List<(DesktopIcon Icon, Grid Home)>();
        var inBoxes = new HashSet<string>();
        foreach (var (place, groups) in boxes)
        {
            if (board.GridOf(place.ScreenId) is not { } grid) continue;
            var cells = SmartSorter.InFlow(place.Cells(grid), options).Where(c => board.IsFree(grid, c)).ToList();
            foreach (var group in groups.Where(inBoxes.Add))
            {
                var taken = new HashSet<Cell>();
                var rest = new List<DesktopIcon>();
                var leave = options.Categories.Any(c => c.Id == group && c.Skip);
                foreach (var icon in free[group])
                {
                    var cell = grid.CellOf(At(icon));
                    if ((order is null || leave) && board.GridAt(At(icon)) == grid && cells.Contains(cell) && taken.Add(cell)) continue;
                    rest.Add(icon);
                }
                var open = new Queue<Cell>(cells.Where(c => !taken.Contains(c)));
                foreach (var icon in order?.Invoke(rest) ?? rest)
                    if (open.TryDequeue(out var cell)) targets[icon.Key] = grid.PosOf(cell);
                    else tooMany.Add((icon, grid));
            }
        }
        foreach (var (place, _) in boxes)
            if (board.GridOf(place.ScreenId) is { } grid) foreach (var cell in place.Cells(grid)) board.Take(grid, cell);

        // The others make room.
        var inTheWay = free.Where(g => !inBoxes.Contains(g.Key)).SelectMany(g => g).Where(i => !board.TakeAt(At(i))).ToList();
        foreach (var (icon, grid) in inTheWay.Select(i => (i, board.GridAt(At(i)))).Concat(tooMany))
            if ((board.TakeNearest(grid, grid.CellOf(At(icon))) ?? board.TakeFirstFree(grid)) is { } spot) targets[icon.Key] = spot;
            else unplaced++;
        return plan with { Targets = targets, Unplaced = unplaced };
    }
}

public sealed partial class Controller
{
    /// <summary>A box with tabs as it is on the desktop now.</summary>
    /// <param name="Tabs">The groups that have icons, and are on the page.</param>
    public sealed record LiveTabs(TabBox Box, Area Place, List<string> Tabs, string Shown);

    /// <summary>The boxes with tabs that work at the moment.</summary>
    public List<LiveTabs> FindTabs(IconPage? page = null)
    {
        // With "Auto arrange icons" Explorer decides where icons are, and none can be put away.
        if (!Data.ShowBoxes || Data.Tabs.Count == 0 || Desktop.AutoArrange) return [];
        var counts = Kinds.Where(k => !IsPinned(k.Key)).GroupBy(k => k.Value.Category).ToDictionary(g => g.Key, g => g.Count());
        var board = new Board(Setup, Desktop.Spacing, Desktop.IconSize);
        var result = new List<LiveTabs>();
        foreach (var box in Data.Tabs)
        {
            if (box.Place is null || board.GridOf(box.Place.ScreenId) is not { } grid) continue;
            var groups = box.Groups.Where(g => counts.ContainsKey(g) && !Data.Boxes.Hidden.Contains(g)).ToList();
            var tabs = groups.Where(g => page?.Groups.Contains(g) != false).ToList();
            if (groups.Count == 0) continue;
            result.Add(new(box, TabPlanner.Grow(box.Place, grid, groups.Max(g => counts[g])), tabs, tabs.Contains(box.Shown) ? box.Shown : tabs.FirstOrDefault() ?? ""));
        }
        return result;
    }

    /// <summary>Icons that are away because another tab of their box is open.</summary>
    public HashSet<string> BehindTabs() => BehindTabs(CurrentPage);

    HashSet<string> BehindTabs(IconPage? page)
    {
        var closed = FindTabs(page).SelectMany(t => t.Tabs.Where(g => g != t.Shown)).ToHashSet();
        return closed.Count == 0 ? new(StringComparer.OrdinalIgnoreCase)
            : Kinds.Where(k => closed.Contains(k.Value.Category) && !IsPinned(k.Key)).Select(k => k.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    List<(Area Place, IReadOnlyList<string> Groups)> TabPlaces() =>
        FindTabs().Select(t => (t.Place, (IReadOnlyList<string>)t.Box.Groups.Where(g => !Data.Boxes.Hidden.Contains(g)).ToList())).ToList();

    Placement IntoTabs(Placement plan, bool sort = false) => TabPlanner.Fit(plan, Desktop, Setup, TabPlaces(), CategoryOf, Data.Sort, IsPinned, Covered,
        sort ? icons => icons.OrderByDescending(Weight).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase) : null);

    static Placement Nothing => new(new(StringComparer.OrdinalIgnoreCase), 0, 0, true);

    /// <summary>Gives icons that were behind a tab and no longer are a spot of their own.</summary>
    Placement Untangle()
    {
        var plan = Nothing;
        var inTabs = TabPlaces().SelectMany(t => t.Groups).ToHashSet();
        var board = new Board(Setup, Desktop.Spacing, Desktop.IconSize);
        if (board.Grids.Count == 0) return plan;
        var overlapping = Desktop.Icons.Where(i => !(inTabs.Contains(CategoryOf(i.Key) ?? Category.Other) && !IsPinned(i.Key)))
            .OrderBy(i => IsAway(i.Key)).ThenBy(i => CategoryOf(i.Key)).Where(i => !board.TakeAt(i.Pos)).ToList();
        foreach (var icon in overlapping)
        {
            var grid = board.GridAt(icon.Pos);
            if ((board.TakeNearest(grid, grid.CellOf(icon.Pos)) ?? board.TakeFirstFree(grid)) is { } spot) plan.Targets[icon.Key] = spot;
        }
        return plan;
    }

    // ---- Changing them ----

    Task<bool> ChangeTabsAsync(Action change, string done) => ApplyByHandAsync(() =>
    {
        change();
        foreach (var box in Data.Tabs) box.Place = box.Groups.Count < 2 ? null : box.Place ?? NewPlace(box);
        return IntoTabs(Untangle());
    }, done);

    /// <summary>Where the first of its groups is now.</summary>
    Area? NewPlace(TabBox box)
    {
        var board = new Board(Setup, Desktop.Spacing, Desktop.IconSize);
        if (board.Grids.Count == 0) return null;
        var most = Math.Max(1, box.Groups.Max(g => Kinds.Count(k => k.Value.Category == g && !IsPinned(k.Key))));
        var boxes = GroupBoxes.Find(Desktop, CategoryOf, new SortOptions(), Setup, Data.AllGroups).ToLookup(b => b.Category);
        var first = box.Groups.Select(g => boxes[g].MaxBy(b => b.Icons(Desktop, CategoryOf).Count)).FirstOrDefault(b => b is not null);
        return TabPlanner.Start(board.GridOf(first?.ScreenId) ?? board.Grids[0], first?.Bounds, box.Groups.Count, most);
    }

    public TabBox AddTabs()
    {
        var box = new TabBox();
        Data.Tabs.Add(box);
        Save();
        Changed?.Invoke();
        return box;
    }

    /// <summary>Puts a group in a box with tabs, or takes it out. A group can only be in one.</summary>
    public Task SetTabAsync(TabBox box, string group, bool on)
    {
        var name = Data.GroupOf(group).Name;
        return ChangeTabsAsync(() =>
        {
            foreach (var other in Data.Tabs.Where(t => on || t.Id == box.Id)) other.Groups.Remove(group);
            if (!on || Data.Tabs.FirstOrDefault(t => t.Id == box.Id) is not { } into) return;
            into.Groups.Add(group);
            Data.Boxes.Hidden.Remove(group);
        }, on ? $"{name} has a tab now" : $"{name} has its own place again");
    }

    public async Task RemoveTabsAsync(TabBox box)
    {
        if (box.Place is not null) { await ChangeTabsAsync(() => Data.Tabs.RemoveAll(t => t.Id == box.Id), "Removed the tabs. Every icon is on the desktop again"); return; }
        Data.Tabs.Remove(box);
        Save();
        Changed?.Invoke();
    }

    /// <summary>Opens the tab of a group.</summary>
    public async Task ShowTabAsync(string group)
    {
        var name = Data.GroupOf(group).Name;
        if (FindTabs(CurrentPage).FirstOrDefault(t => t.Tabs.Contains(group)) is not { } live)
        {
            Said?.Invoke(!Data.ShowBoxes ? "The boxes on the desktop are off" : CurrentPage is { } page && !page.Groups.Contains(group) ? $"{name} isn't on the page \"{page.Name}\"" : $"{name} has no tab on the desktop now", true);
            return;
        }
        live.Box.Shown = group;
        await ShowPageAsync(CurrentPage, quiet: true);
        // The tab may have been open already, but rolled up.
        if (Kinds.Where(k => k.Value.Category == group && IsRolled(k.Key)).Select(k => k.Key).ToList() is { Count: > 0 } rolled) await UnrollAsync(rolled);
        Said?.Invoke($"Opened the tab {name}", false);
    }

    /// <summary>The boxes that several groups share, also when they aren't on these screens.</summary>
    IEnumerable<TabBox> SharedBoxes => Data.Tabs.Where(t => t.Place is not null);

    /// <summary>Opens the tab after the open one, in the given box or in the first that has one.</summary>
    public Task ShowNextTabAsync(TabBox? box = null)
    {
        if (FindTabs(CurrentPage).FirstOrDefault(t => t.Tabs.Count > 1 && (box is null || t.Box == box)) is { } live)
            return ShowTabAsync(live.Tabs[(live.Tabs.IndexOf(live.Shown) + 1) % live.Tabs.Count]);
        Said?.Invoke("There is no other tab to open", true);
        return Task.CompletedTask;
    }

    /// <summary>Undo also puts the tabs back to how they were, but leaves open which one is open.</summary>
    void PutTabsBack(List<TabBox> tabs)
    {
        var open = Data.Tabs.ToDictionary(t => t.Id, t => t.Shown);
        Data.Tabs = tabs.Select(t => t.Copy()).ToList();
        foreach (var box in Data.Tabs) box.Shown = open.GetValueOrDefault(box.Id, box.Shown);
    }

    // ---- Keeping them right ----

    /// <summary>Gives icons that go behind a tab a spot in the box, for when it is opened. Call this on the shell's thread.</summary>
    void TuckIn(IReadOnlyCollection<string> keys)
    {
        if (keys.Count == 0) return;
        Desktop = WithHomes(Desktop);
        var plan = IntoTabs(Nothing);
        lock (Data.Rolled)
            foreach (var key in keys)
                if (Data.Rolled.Home.ContainsKey(key) && plan.Targets.TryGetValue(key, out var spot)) Data.Rolled.Home[key] = spot;
    }

    /// <summary>Puts icons behind their tab that aren't yet, such as new ones, and makes a box larger when its groups have grown.</summary>
    async Task KeepTabsAsync()
    {
        if (Data.Tabs.Count == 0 || _tracker.Changing || _tracker.Hold) return;
        var fresh = BehindTabs().Where(k => !IsAway(k)).ToList();
        if (FindTabs().Any(t => t.Place != t.Box.Place))
        {
            if (!(await PeekAsync()).Renaming) await ApplyAsync(() => IntoTabs(Nothing), fresh.Count is > 0 and <= 3 ? $"{PutIn(fresh)} and made its box larger" : "Made the box with tabs larger");
            return;
        }
        if (fresh.Count == 0) return;
        await _oneChange.WaitAsync();
        List<string> keys = [];
        try
        {
            var desktop = await _shell.Run(ReadDesktop);
            if (desktop.Renaming) return;  // the icon would vanish while its name is being typed
            var present = desktop.Icons.Select(i => i.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            keys = BehindTabs().Where(k => !IsAway(k) && present.Contains(k)).ToList();
            if (keys.Count == 0) return;
            await _shell.Run(() => { PutAway(keys, paged: true); TuckIn(keys); return true; });
            Save();  // before anything moves, so the places aren't lost if the app is stopped now
            await _shell.Run(() => { Park(); return true; });
            if (keys.Count <= 3) Said?.Invoke(PutIn(keys), false);
        }
        catch (Exception e) { Fail("Couldn't put the icons behind their tab", e); }
        finally { _oneChange.Release(); }
        Changed?.Invoke();
    }

    string PutIn(List<string> keys) => $"Put {string.Join(" and ", keys.Select(k => $"\"{Desktop.Icons.FirstOrDefault(i => i.Key == k)?.Name}\""))} in the tab {string.Join(" and ", keys.Select(k => Data.GroupOf(CategoryOf(k)).Name).Distinct())}";
}
