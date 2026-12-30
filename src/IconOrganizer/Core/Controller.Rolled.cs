namespace IconOrganizer.Core;

/// <summary>
/// Rolling up groups. Windows can't hide single icons, so they are moved far off the screens. Reading and moving
/// go through here, so that presets, sorting and remembering all see a rolled up icon at its home.
/// </summary>
public sealed partial class Controller
{
    static readonly Pt ParkingSpot = new(12000, 3000);

    /// <summary>Icons whose group is rolled up now.</summary>
    public bool IsRolled(string key) => Data.Rolled.Parked && Data.Rolled.Home.ContainsKey(key);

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
                if (IsRolled(key)) Data.Rolled.Home[key] = pos;
                else visible[key] = pos;
        if (visible.Count > 0) _windows.MoveIcons(visible);
    }

    public List<GroupBox> FindBoxes(DesktopSnapshot desktop) => !Data.ShowBoxes ? []
        : GroupBoxes.Find(desktop, CategoryOf, Data.Sort, Setup, Data.AllGroups).Where(b => !Data.Boxes.Hidden.Contains(b.Category)).ToList();

    public string? CategoryOf(string key) => Kinds.GetValueOrDefault(key)?.Category;

    /// <summary>Rolls a box up, or down when it already is.</summary>
    public async Task ToggleRollAsync(GroupBox box)
    {
        var keys = box.Icons(Desktop, CategoryOf);
        if (keys.Any(IsRolled)) await UnrollAsync(keys);
        else if (keys.All(IsPinned)) Said?.Invoke("Those icons are pinned, so they stay", false);
        else await RollAsync(keys.Where(k => !IsPinned(k)).ToList());
    }

    async Task RollAsync(List<string> keys)
    {
        if (keys.Count == 0) return;
        await _oneChange.WaitAsync();
        try
        {
            await _shell.Run(() =>
            {
                var real = _windows.ReadDesktop();
                var rolled = Data.Rolled;
                lock (rolled)
                {
                    if (!rolled.Parked)
                    {
                        rolled.Home.Clear();
                        (rolled.SnapToGrid, rolled.SetupKey) = (real.SnapToGrid, Setup.Key);
                    }
                    foreach (var icon in real.Icons.Where(i => keys.Contains(i.Key) && !rolled.Home.ContainsKey(i.Key))) rolled.Home[icon.Key] = icon.Pos;
                    rolled.Parked = true;
                }
                return true;
            });
            Save();  // before anything moves, so the places aren't lost if the app is stopped now
            await _shell.Run(() => { Park(); return true; });
        }
        catch (Exception e) { Fail("Couldn't roll the group up", e); }
        finally { _oneChange.Release(); }
        Changed?.Invoke();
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
        if (!Data.Rolled.Parked) { if (keys is null) Data.Rolled.Home.Clear(); return; }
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
            // Something may have been put in the empty space meanwhile.
            foreach (var icon in real.Icons.Where(i => !rolled.Home.ContainsKey(i.Key))) board.TakeAt(icon.Pos);
            var displaced = new List<(string Key, Pt Home)>();
            foreach (var (key, home) in back)
                if (board.TakeAt(home)) targets[key] = home;
                else displaced.Add((key, home));
            foreach (var (key, home) in displaced)
            {
                var grid = board.GridAt(home);
                targets[key] = board.TakeNearest(grid, grid.CellOf(home)) ?? board.TakeFirstFree(grid) ?? home;
            }
            last = back.Count == rolled.Home.Count;
        }
        if (last) _windows.SetSnapToGrid(rolled.SnapToGrid);
        _windows.MoveIcons(targets);
        lock (rolled)
        {
            if (forget) foreach (var key in targets.Keys) rolled.Home.Remove(key);
            if (last) rolled.Parked = false;
        }
    }

    /// <summary>Brings back rolled up icons that no box shows any more, because nothing could be clicked to get them back.</summary>
    public async Task UnrollLooseAsync()
    {
        if (!Data.Rolled.Parked) return;
        List<string> keys;
        lock (Data.Rolled) keys = Data.Rolled.Home.Keys.ToList();
        var present = Desktop.Icons.Select(i => i.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (keys.Any(k => present.Contains(k) && !Kinds.ContainsKey(k))) return;  // not looked at yet
        var shown = Data.Boxes.Label == BoxLabel.None ? [] : FindBoxes(Desktop).SelectMany(b => b.Icons(Desktop, CategoryOf)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var loose = keys.Where(k => !shown.Contains(k)).ToList();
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
        if (rolled.Home.Count == 0) return;
        if (!Data.ShowBoxes || rolled.SetupKey != Setup.Key) { await UnrollAsync(); return; }
        if (!rolled.Parked) await RollAsync(rolled.Home.Keys.ToList());  // the user may have moved them since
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
