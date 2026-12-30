namespace IconOrganizer.Core;

/// <summary>
/// Rolling up groups and putting pages away. Windows can't hide single icons, so they are moved far off the screens. Reading and moving
/// go through here, so that presets, sorting and remembering all see a rolled up icon at its home.
/// </summary>
public sealed partial class Controller
{
    static readonly Pt ParkingSpot = new(12000, 3000);

    /// <summary>Icons that are off the screens now, for whatever reason.</summary>
    bool IsAway(string key) => Data.Rolled.Parked && Data.Rolled.Home.ContainsKey(key);

    /// <summary>Icons whose group is rolled up now.</summary>
    public bool IsRolled(string key) => IsAway(key) && !Data.Rolled.Paged.Contains(key);

    DesktopSnapshot ReadDesktop()
    {
        var desktop = _windows.ReadDesktop();
        lock (Data.Rolled)
            return !Data.Rolled.Parked ? desktop
                : desktop with { Icons = desktop.Icons.Select(i => Data.Rolled.Home.TryGetValue(i.Key, out var home) ? i with { Pos = home } : i).ToList() };
    }

    void MoveIcons(IReadOnlyDictionary<string, Pt> targets)
    {
        var visible = new Dictionary<string, Pt>(StringComparer.OrdinalIgnoreCase);
        lock (Data.Rolled)
            foreach (var (key, pos) in targets)
                if (IsAway(key)) Data.Rolled.Home[key] = pos;
                else visible[key] = pos;
        if (visible.Count > 0) _windows.MoveIcons(visible);
    }

    public List<GroupBox> FindBoxes(DesktopSnapshot desktop) => !Data.ShowBoxes ? []
        : GroupBoxes.Find(OnPage(desktop), CategoryOf, Data.Sort, Setup, Data.AllGroups)
            .Where(b => !Data.Boxes.Hidden.Contains(b.Category) && CurrentPage?.Groups.Contains(b.Category) != false).ToList();

    public string? CategoryOf(string key) => Kinds.GetValueOrDefault(key)?.Category;

    /// <summary>Rolls a box up, or down when it already is.</summary>
    public async Task ToggleRollAsync(GroupBox box)
    {
        var keys = box.Icons(OnPage(Desktop), CategoryOf);
        if (keys.Any(IsRolled)) await UnrollAsync(keys);
        else if (keys.All(IsPinned)) Said?.Invoke("Those icons are pinned, so they stay", false);
        else await RollAsync(keys.Where(k => !IsPinned(k)).ToList());
    }

    /// <summary>Opens a rolled up group for a moment. Returns what to roll up again afterwards.</summary>
    public async Task<List<string>> PeekIntoAsync(GroupBox box)
    {
        var keys = box.Icons(OnPage(Desktop), CategoryOf).Where(IsRolled).ToList();
        if (keys.Count > 0) await UnrollAsync(keys);
        return keys;
    }

    public async Task RollAsync(List<string> keys)
    {
        if (keys.Count == 0) return;
        await _oneChange.WaitAsync();
        try
        {
            await _shell.Run(() => { PutAway(keys, paged: false); return true; });
            Save();  // before anything moves, so the places aren't lost if the app is stopped now
            await _shell.Run(() => { Park(); return true; });
        }
        catch (Exception e) { Fail("Couldn't roll the group up", e); }
        finally { _oneChange.Release(); }
        Changed?.Invoke();
    }

    /// <summary>Remembers where icons are before they leave the screens.</summary>
    void PutAway(IReadOnlyCollection<string> keys, bool paged)
    {
        if (keys.Count == 0) return;
        var real = _windows.ReadDesktop();
        var rolled = Data.Rolled;
        lock (rolled)
        {
            if (!rolled.Parked)
            {
                rolled.Home.Clear();
                rolled.Paged.Clear();
                (rolled.SnapToGrid, rolled.SetupKey) = (real.SnapToGrid, Setup.Key);
            }
            foreach (var icon in real.Icons.Where(i => keys.Contains(i.Key) && !rolled.Home.ContainsKey(i.Key)))
            {
                rolled.Home[icon.Key] = icon.Pos;
                if (paged) rolled.Paged.Add(icon.Key);
            }
            rolled.Parked = true;
        }
    }

    void Park()
    {
        _windows.SetSnapToGrid(false);
        Dictionary<string, Pt> targets;
        lock (Data.Rolled) targets = Data.Rolled.Home.Keys.ToDictionary(k => k, _ => ParkingSpot, StringComparer.OrdinalIgnoreCase);
        _windows.MoveIcons(targets);
    }

    /// <summary>Brings icons back: the given ones, or all.</summary>
    public async Task UnrollAsync(IReadOnlyCollection<string>? keys = null)
    {
        if (keys is null) Data.Page = null;
        if (!Data.Rolled.Parked)
        {
            if (keys is null) lock (Data.Rolled) { Data.Rolled.Home.Clear(); Data.Rolled.Paged.Clear(); }
            return;
        }
        await _oneChange.WaitAsync();
        try
        {
            await _shell.Run(() => { BringBack(keys, forget: true); return true; });
            Save();
        }
        catch (Exception e) { Fail("Couldn't bring the icons back", e); }
        finally { _oneChange.Release(); }
        Changed?.Invoke();
    }

    void BringBack(IReadOnlyCollection<string>? keys, bool forget)
    {
        var rolled = Data.Rolled;
        var real = _windows.ReadDesktop();
        var board = new Board(_windows.ReadScreens(), real.Spacing, real.IconSize);
        Dictionary<string, Pt> targets = new(StringComparer.OrdinalIgnoreCase);
        bool last;
        lock (rolled)
        {
            var back = rolled.Home.Where(h => keys is null || keys.Contains(h.Key, StringComparer.OrdinalIgnoreCase)).ToList();
            // Something may have been put in the empty space meanwhile, or its screen may be gone.
            foreach (var icon in real.Icons.Where(i => !rolled.Home.ContainsKey(i.Key))) board.TakeAt(icon.Pos);
            var displaced = new List<(string Key, Pt Home)>();
            foreach (var (key, home) in back)
                if (board.Setup.Screens.Any(s => s.Bounds.Contains(home)) && board.TakeAt(home)) targets[key] = home;
                else displaced.Add((key, home));
            foreach (var (key, home) in displaced)
            {
                var grid = board.GridAt(home);
                targets[key] = board.TakeNearest(grid, grid.CellOf(home)) ?? board.TakeFirstFree(grid) ?? home;
            }
            last = back.Count == rolled.Home.Count;
        }
        _windows.MoveIcons(targets);
        // Only now: with it on, Explorer would first pull the icons onto free spots, where they are in each other's way.
        if (last) _windows.SetSnapToGrid(rolled.SnapToGrid);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var left = _windows.ReadDesktop().Icons.Where(i => targets.TryGetValue(i.Key, out var t) && (Math.Abs(t.X - i.Pos.X) > Tolerance || Math.Abs(t.Y - i.Pos.Y) > Tolerance))
                .ToDictionary(i => i.Key, i => targets[i.Key], StringComparer.OrdinalIgnoreCase);
            if (left.Count == 0) break;
            _windows.MoveIcons(left);
        }
        lock (rolled)
        {
            if (forget)
                foreach (var key in targets.Keys)
                {
                    rolled.Home.Remove(key);
                    rolled.Paged.Remove(key);
                }
            if (last) rolled.Parked = false;
        }
    }

    /// <summary>
    /// Brings back rolled up icons that no box shows any more, because nothing could be clicked to get them back,
    /// and icons that belong on the page after all.
    /// </summary>
    public async Task UnrollLooseAsync()
    {
        if (!Data.Rolled.Parked) return;
        List<string> keys;
        lock (Data.Rolled) keys = Data.Rolled.Home.Keys.ToList();
        var present = Desktop.Icons.Select(i => i.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (keys.Any(k => present.Contains(k) && !Kinds.ContainsKey(k))) return;  // not looked at yet
        var shown = Data.Boxes.Label == BoxLabel.None ? [] : FindBoxes(Desktop).SelectMany(b => b.Icons(Desktop, CategoryOf)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var page = CurrentPage;
        var loose = keys.Where(k => IsRolled(k) ? IsOnPage(k, page) && !shown.Contains(k) : present.Contains(k) && IsOnPage(k, page)).ToList();
        if (loose.Count > 0) await UnrollAsync(loose);
    }

    /// <summary>Explorer can bring icons back onto the screen by itself, for example after it restarted.</summary>
    async Task KeepParkedAsync()
    {
        if (!Data.Rolled.Parked || _oneChange.CurrentCount == 0) return;
        await _shell.Run(() =>
        {
            var real = _windows.ReadDesktop();
            bool stray;
            lock (Data.Rolled) stray = real.Icons.Any(i => Data.Rolled.Home.ContainsKey(i.Key) && Setup.Screens.Any(s => s.Bounds.Contains(i.Pos)));
            if (stray) Park();
            return true;
        });
        await UnrollLooseAsync();
    }

    /// <summary>Rolls up again what was rolled up when the app last closed.</summary>
    public async Task ResumeRolledAsync()
    {
        var rolled = Data.Rolled;
        if (rolled.Home.Count == 0 && Data.Page is null) return;
        if (rolled.SetupKey != Setup.Key) { await UnrollAsync(); return; }
        // The user may have moved them since, so they are put away from where they are now.
        if (!rolled.Parked && rolled.Home.Keys.Where(k => !rolled.Paged.Contains(k)).ToList() is { Count: > 0 } byHand && Data.ShowBoxes) await RollAsync(byHand);
        if (!rolled.Parked) { rolled.Home.Clear(); rolled.Paged.Clear(); }
        if (Data.Page is not null || rolled.Paged.Count > 0) await ShowPageAsync(CurrentPage, quiet: true);
        await UnrollLooseAsync();
    }

    /// <summary>Puts rolled up icons back on the screen because the app is closing, but remembers which they were.</summary>
    public void Unpark()
    {
        if (!Data.Rolled.Parked) return;
        try
        {
            if (_shell.Run(() => { BringBack(null, forget: false); return true; }).Wait(TimeSpan.FromSeconds(5))) Save();
        }
        catch (AggregateException e) { System.Diagnostics.Trace.WriteLine(e); }  // still marked as parked, so the next start fixes it
    }
}
