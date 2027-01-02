using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Media.Imaging;
using IconOrganizer.Shell;

namespace IconOrganizer.Core;

/// <summary>What the app asks when screens change and the user wants to decide.</summary>
public sealed record SetupQuestion(SetupProfile Profile, bool IsNew, Layout? Previous);

/// <summary>The controller's view of Windows. Tests replace it to plug and unplug pretend screens.</summary>
public sealed record Platform(Func<DisplaySetup> ReadScreens, Func<DesktopSnapshot> ReadDesktop,
    Action<IReadOnlyDictionary<string, Pt>> MoveIcons, Func<bool> IsFullscreenAppRunning, Func<DateTime> Now)
{
    /// <summary>A game, rather than a video or a slide show, fills the screen.</summary>
    public Func<bool> IsGameFullscreen { get; init; } = () => false;
    public Action<bool> SetSnapToGrid { get; init; } = _ => { };
    /// <summary>The wallpaper file of each screen.</summary>
    public Func<Dictionary<string, string>> ReadWallpaper { get; init; } = () => [];
    public Action<IReadOnlyDictionary<string, string>> SetWallpaper { get; init; } = _ => { };
    /// <summary>How often each path was opened.</summary>
    public Func<Dictionary<string, Usage>> ReadUsage { get; init; } = () => [];
    /// <summary>Names of the running programs, without ".exe".</summary>
    public Func<HashSet<string>> ReadRunningApps { get; init; } = () => [];
    public Func<string, bool> IsMissing { get; init; } = _ => false;
    public Action<string> Recycle { get; init; } = _ => { };
    public Func<bool> AreIconsVisible { get; init; } = () => true;
    public Action<bool> SetIconsVisible { get; init; } = _ => { };
    /// <summary>The files in the desktop folder that could be moved.</summary>
    public Func<List<FileFacts>> ReadDesktopFiles { get; init; } = () => [];
    public Func<Shelf, string> FolderOf { get; init; } = _ => "";
    /// <summary>Names of the networks this PC is on.</summary>
    public Func<HashSet<string>> ReadNetworks { get; init; } = () => [];
    public Func<bool> IsGamepadConnected { get; init; } = () => false;
    public Func<bool> IsOnBattery { get; init; } = () => false;

    public static readonly Platform Windows = new(Displays.Read, DesktopView.Read, DesktopView.Move,
        () => Native.SHQueryUserNotificationState(out var state) == 0 && state is (2 or 3 or 4), () => DateTime.Now)
    {
        IsGameFullscreen = RunningApps.IsGameFullscreen,
        AreIconsVisible = () => DesktopLayer.IconsVisible,
        SetIconsVisible = DesktopLayer.SetIconsVisible,
        ReadDesktopFiles = DesktopFiles.Read,
        FolderOf = DesktopFiles.FolderOf,
        ReadNetworks = Surroundings.Networks,
        IsGamepadConnected = Surroundings.IsGamepadConnected,
        IsOnBattery = Surroundings.IsOnBattery,
        SetSnapToGrid = DesktopView.SetSnapToGrid,
        ReadWallpaper = Wallpapers.Read,
        SetWallpaper = Wallpapers.Set,
        ReadUsage = UsageCounts.Read,
        ReadRunningApps = RunningApps.Names,
        IsMissing = ClutterFinder.IsMissing,
        Recycle = file => Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file,
            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin),
    };
}

/// <summary>Ties the desktop, the remembered data and the window together. Use it from the UI thread.</summary>
public sealed partial class Controller : IDisposable
{
    const int MaxUndo = 10, MaxAutoUndo = 3;
    const int Tolerance = 2;  // Explorer rounds positions on scaled screens
    readonly Store _store;
    readonly Platform _windows;
    readonly ShellThread _shell = new();
    readonly SetupTracker _tracker;
    readonly ConcurrentDictionary<string, (DateTime Stamp, AppInfo Info)> _inspected = new(StringComparer.OrdinalIgnoreCase);
    readonly SemaphoreSlim _oneChange = new(1, 1);
    DateTime? _checkRestoreAt;
    bool _explorerRestarted;
    /// <summary>New icons seen once, and where. They are placed when they are still there the next time.</summary>
    readonly Dictionary<string, Pt> _arrivals = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Icons that arrived while the app was running and have been dealt with.</summary>
    readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);
    Dictionary<string, Pt>? _restored;
    bool _ticking;
    Dictionary<string, Usage> _usage = [];
    readonly Automation _automation = new();
    DateTime _checkTriggersAt;
    /// <summary>Apps that switched the layout and are still open, with the layout to put back, oldest first.</summary>
    readonly List<(string TriggerId, Layout Before)> _toPutBack = [];

    public AppData Data { get; }
    public DisplaySetup Setup { get; private set; } = new();
    public DesktopSnapshot Desktop { get; private set; } = new([], new(75, 100), 48, false, true);
    public Dictionary<string, Classification> Kinds { get; private set; } = new(StringComparer.OrdinalIgnoreCase);
    public ConcurrentDictionary<string, BitmapSource?> Images { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string Folder => _store.Folder;

    /// <summary>The desktop or the saved data changed, so the window should redraw.</summary>
    public event Action? Changed;
    /// <summary>Something worth telling the user, and whether it went wrong.</summary>
    public event Action<string, bool>? Said;
    public event Action<SetupQuestion>? Asked;
    public event Action? QuestionWithdrawn;

    public Controller(Store store, bool startedWithWindows, Platform? platform = null)
    {
        _store = store;
        _windows = platform ?? Platform.Windows;
        Data = store.Load();
        // Right after sign-in, screens can take a while to all wake up.
        _tracker = new SetupTracker(TimeSpan.FromSeconds(startedWithWindows ? 8 : 4), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(5));
        Setup = _windows.ReadScreens();
        _tracker.Resume(Data.ActiveSetupKey);
        if (Data.ActiveSetupKey.Length == 0)
        {
            Remember(Setup);
            _tracker.Resume(Setup.Key);
        }
        // The app was closed before these screens were dealt with, so go through it again.
        if (ActiveProfile is { Unsettled: true }) _tracker.DisplayChanged(_windows.Now());
    }

    public SetupProfile? ActiveProfile => Data.SetupByKey(_tracker.ActiveKey);

    public void Save()
    {
        try
        {
            // The shell thread edits the list of rolled up icons, which must not change while it is written.
            lock (Data.Rolled) _store.Save(Data);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Said?.Invoke($"Couldn't save: {e.Message}", true); }
    }

    public void NotifyChanged() => Changed?.Invoke();

    // ---- Reading the desktop ----

    public async Task RefreshAsync()
    {
        try
        {
            Setup = _windows.ReadScreens();
            Desktop = await _shell.Run(ReadDesktop);
            Changed?.Invoke();
            await ClassifyAsync();
            Changed?.Invoke();
            await LoadImagesAsync();
        }
        catch (Exception e) { Fail("Couldn't read the desktop", e); }
    }

    async Task ClassifyAsync()
    {
        var icons = Desktop.Icons;
        var byUse = Data.Sort.Order == SortOrder.MostUsed;
        await _shell.Run(() =>
        {
            if (byUse) _usage = _windows.ReadUsage();
            foreach (var icon in icons)
            {
                var stamp = File.GetLastWriteTimeUtc(icon.Key);
                if (!_inspected.TryGetValue(icon.Key, out var known) || known.Stamp != stamp)
                    _inspected[icon.Key] = (stamp, AppInspector.Inspect(icon));
            }
            return true;
        });
        Reclassify();
    }

    async Task LoadImagesAsync()
    {
        foreach (var some in Desktop.Icons.Where(i => !Images.ContainsKey(i.Key)).Chunk(30))
        {
            await _shell.Run(() =>
            {
                foreach (var icon in some) Images[icon.Key] = IconImages.Load(icon.Key, 48);
                return true;
            });
            Changed?.Invoke();
        }
    }

    void Reclassify()
    {
        // When several of the user's own groups fit, the one higher up in the list wins.
        var groups = Data.Groups.Where(g => !Data.IsHidden(g.Id)).OrderBy(g => Data.Sort.Categories.FindIndex(c => c.Id == g.Id)).ToList();
        Kinds = Desktop.Icons.Where(i => _inspected.ContainsKey(i.Key))
            .ToDictionary(i => i.Key, i => Shown(Classifier.Classify(_inspected[i.Key].Info, Data.Overrides, groups)), StringComparer.OrdinalIgnoreCase);

        Classification Shown(Classification kind) => Data.IsHidden(kind.Category) ? new(Category.Other, $"{Data.GroupOf(kind.Category).Name} is hidden") : kind;
    }

    public void SetCategory(string key, string? category)
    {
        if (category is null) Data.Overrides.Remove(key);
        else Data.Overrides[key] = category;
        Reclassify();
        Save();
        Changed?.Invoke();
        _ = UnrollLooseAsync();
    }

    // ---- Planning (nothing moves yet) ----

    public Placement PlanSort()
    {
        var kinds = Kinds.ToDictionary(k => k.Key, k => k.Value.Category, StringComparer.OrdinalIgnoreCase);
        var tabs = TabPlaces();
        if (tabs.Count == 0) return SmartSorter.Plan(Desktop, kinds, Data.Sort, Setup, Weight, IsPinned, Covered);

        // Groups with tabs are sorted inside their box, and the others go around it.
        var inTabs = tabs.SelectMany(t => t.Groups).ToHashSet();
        var others = Desktop with { Icons = Desktop.Icons.Where(i => IsPinned(i.Key) || !inTabs.Contains(kinds.GetValueOrDefault(i.Key, Category.Other))).ToList() };
        var options = new SortOptions { Flow = Data.Sort.Flow, Order = Data.Sort.Order, FromRight = Data.Sort.FromRight, Gaps = Data.Sort.Gaps, Categories = Data.Sort.Categories.Where(c => !inTabs.Contains(c.Id)).ToList() };
        var board = new Board(Setup, Desktop.Spacing, Desktop.IconSize);
        return IntoTabs(SmartSorter.Plan(others, kinds, options, Setup, Weight, IsPinned, [.. Covered, .. tabs.Select(t => TabPlanner.Bounds(t.Place, board.GridOf(t.Place.ScreenId)!))]), sort: true);
    }

    /// <summary>Heavier icons come first in their group.</summary>
    double Weight(DesktopIcon icon)
    {
        if (!_inspected.TryGetValue(icon.Key, out var known)) return 0;
        var info = known.Info;
        return Data.Sort.Order switch
        {
            SortOrder.Newest => info.Created.Ticks,
            // With arguments the program's own count says little: web apps all share the browser's.
            SortOrder.MostUsed => Usage.Of(info, _usage).Count,
            _ => 0,
        };
    }

    /// <summary>What was found out about an icon, or null when it hasn't been looked at yet.</summary>
    public AppInfo? InfoOf(string key) => _inspected.TryGetValue(key, out var known) ? known.Info : null;

    /// <summary>Reads the desktop without remembering or changing anything.</summary>
    public Task<DesktopSnapshot> PeekAsync() => _shell.Run(ReadDesktop);

    public Placement PlanLayout(Layout layout) => IntoTabs(PlanAroundPins(layout, homes: null));

    /// <summary>Leaves only one group or one screen in a layout. The other icons then stay where they are.</summary>
    public Layout Only(Layout layout, Part? part)
    {
        if (part is null) return layout;
        static string File(string key) => key[(key.LastIndexOf('\\') + 1)..];
        var group = part.Group is null ? null : Kinds.Where(k => k.Value.Category == part.Group).Select(k => File(k.Key)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return layout with { Icons = layout.Icons.Where(i => group is null ? layout.Setup.ScreenAt(i.Pos)?.Id == part.ScreenId : group.Contains(File(i.Key))).ToList() };
    }

    // ---- Presets ----

    public async Task<Preset?> SavePresetAsync(string name, Part? part = null)
    {
        await RefreshAsync();
        if (Desktop.Icons.Count == 0) return null;
        var preset = new Preset { Name = name, Part = part, Layout = Only(Layout.From(Desktop, Setup, _windows.Now()), part) };
        if (preset.Layout.Icons.Count == 0)
        {
            Said?.Invoke("There are no icons in that part of the desktop", true);
            return null;
        }
        Data.Presets.Add(preset);
        Save();
        Said?.Invoke($"Saved \"{name}\" with {preset.Layout.Icons.Count} icons", false);
        Changed?.Invoke();
        return preset;
    }

    public async Task UpdatePresetAsync(Preset preset)
    {
        await RefreshAsync();
        if (Desktop.Icons.Count == 0) return;
        var layout = Only(Layout.From(Desktop, Setup, _windows.Now()), preset.Part);
        if (layout.Icons.Count == 0)  // its group is empty now, or was deleted
        {
            Said?.Invoke("There are no icons in that part of the desktop", true);
            return;
        }
        preset.Layout = layout with { Wallpaper = preset.Layout.Wallpaper };
        Save();
        Said?.Invoke($"Updated \"{preset.Name}\"", false);
        Changed?.Invoke();
    }

    public void DeletePreset(Preset preset)
    {
        Data.Presets.Remove(preset);
        foreach (var s in Data.Setups.Where(s => s.PresetId == preset.Id))
        {
            s.PresetId = null;
            if (s.Rule == SetupRule.UsePreset) s.Rule = SetupRule.RestoreLast;
        }
        Data.Triggers.RemoveAll(t => t.PresetId == preset.Id);
        Data.Hotkeys.Remove("preset:" + preset.Id);
        DropUnusedWallpapers();
        Save();
        Said?.Invoke($"Deleted \"{preset.Name}\"", false);
        Changed?.Invoke();
    }

    /// <summary>Saves a layout that was arranged on the map into a preset. Icons that aren't on the desktop now keep their place.</summary>
    public void SaveToPreset(Preset preset, IReadOnlyDictionary<string, Pt> plan)
    {
        var present = Desktop.Icons.Select(i => i.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var away = preset.Layout.Setup.Key == Setup.Key ? preset.Layout.Icons.Where(i => !present.Contains(i.Key)) : [];
        var layout = Layout.From(Desktop with { Icons = Desktop.Icons.Select(i => i with { Pos = plan.GetValueOrDefault(i.Key, i.Pos) }).ToList() }, Setup, _windows.Now());
        layout = Only(layout, preset.Part);
        if (layout.Icons.Count == 0)
        {
            Said?.Invoke("There are no icons in that part of the desktop", true);
            return;
        }
        preset.Layout = layout with { Wallpaper = preset.Layout.Wallpaper };
        preset.Layout.Icons.AddRange(away);
        Save();
        Said?.Invoke($"Updated \"{preset.Name}\"", false);
        Changed?.Invoke();
    }

    public string ExportPresets() => PresetFile.Export(Data.Presets);

    /// <summary>Adds the presets from an exported file and returns how many there were.</summary>
    public int ImportPresets(string json)
    {
        var presets = PresetFile.Import(json, Data.Presets.Select(p => p.Name));
        Data.Presets.AddRange(presets);
        Save();
        Changed?.Invoke();
        return presets.Count;
    }

    // ---- Cleaning up ----

    public async Task<List<ClutterItem>> FindClutterAsync()
    {
        await RefreshAsync();
        var infos = Desktop.Icons.Select(i => InfoOf(i.Key)).OfType<AppInfo>().ToList();
        var months = Data.UnusedMonths;
        return await _shell.Run(() =>
        {
            var found = ClutterFinder.Find(infos, _windows.IsMissing);
            if (months > 0)
                found.AddRange(ClutterFinder.FindUnused(infos.Where(i => found.All(f => f.Key != i.Key)), _windows.ReadUsage(), _windows.ReadRunningApps(), _windows.Now().ToUniversalTime().AddMonths(-months)));
            return found;
        });
    }

    /// <summary>Moves shortcuts to the Recycle Bin and returns how many went. Anything that isn't a shortcut is left alone.</summary>
    public async Task<int> RecycleAsync(IEnumerable<string> keys)
    {
        var count = 0;
        string? problem = null;
        foreach (var key in keys.Where(ClutterFinder.IsShortcut))
        {
            try
            {
                await _shell.Run(() => { _windows.Recycle(key); return true; });
                count++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException or System.Security.SecurityException) { problem = e.Message; }
        }
        await RefreshAsync();
        Said?.Invoke($"Moved {count} {(count == 1 ? "shortcut" : "shortcuts")} to the Recycle Bin{(problem is null ? "" : $", but: {problem}")}", problem is not null);
        return count;
    }

    // ---- Moving icons ----

    public Task<bool> ApplyPresetAsync(Preset preset, Part? part = null) =>
        ApplyByHandAsync(() => PlanLayout(Only(preset.Layout, part)), $"Applied \"{preset.Name}\"", wallpaper: part is null ? preset.Layout.Wallpaper : null);
    public Task<bool> ApplyAsync(Layout layout) => ApplyByHandAsync(() => PlanLayout(layout), "Fitted that layout to these screens");
    public Task<bool> ApplySortAsync() => ApplyByHandAsync(PlanSort, "Sorted your desktop");

    /// <summary>Moves icons to places picked on the map.</summary>
    public Task<bool> ApplyPlanAsync(IReadOnlyDictionary<string, Pt> plan, string done, Dictionary<string, string>? wallpaper = null) => ApplyByHandAsync(() =>
        new Placement(Desktop.Icons.Where(i => plan.ContainsKey(i.Key)).ToDictionary(i => i.Key, i => plan[i.Key], StringComparer.OrdinalIgnoreCase), 0, 0, true), done, wallpaper: wallpaper);

    /// <summary>Arranging the icons yourself also answers an open question about the screens.</summary>
    async Task<bool> ApplyByHandAsync(Func<Placement> plan, string done, bool keepUndo = true, Dictionary<string, string>? wallpaper = null, bool auto = false)
    {
        if (!await ApplyAsync(plan, done, keepUndo, wallpaper, auto)) return false;
        if (!_tracker.Changing) Settle();
        return true;
    }

    /// <summary>The icons are where the user wants them on these screens, so start remembering again.</summary>
    void Settle()
    {
        QuestionWithdrawn?.Invoke();
        _tracker.Hold = false;
        if (ActiveProfile is not { Unsettled: true } profile) return;
        profile.Unsettled = false;
        Save();
    }

    public async Task UndoAsync()
    {
        if (Data.Undo.Count == 0) return;
        var layout = Data.Undo[^1];
        if (!await ApplyByHandAsync(() =>
            {
                if (layout.Tabs is { } tabs) PutTabsBack(tabs);
                return PlanLayout(layout);
            }, "Put the icons back", keepUndo: false, wallpaper: layout.Wallpaper)) return;
        Data.Undo.Remove(layout);
        MoveAreaBack(layout);
        DropUnusedWallpapers();
        Save();
        Changed?.Invoke();
    }

    async Task<bool> ApplyAsync(Func<Placement> plan, string done, bool keepUndo = true, Dictionary<string, string>? wallpaper = null, bool auto = true)
    {
        await _oneChange.WaitAsync();
        var tabs = Data.Tabs.Select(t => t.Copy()).ToList();  // the plan may change them
        try
        {
            Setup = _windows.ReadScreens();
            Desktop = await _shell.Run(ReadDesktop);
            await ClassifyAsync();
            var placement = plan();
            foreach (var t in FindTabs()) t.Box.Place = t.Place;  // may have grown
            if (keepUndo)
            {
                KeepForUndo(Layout.From(Desktop, Setup, _windows.Now()) with { Auto = auto, Tabs = tabs, Wallpaper = wallpaper is null ? null : await CurrentWallpaperAsync() });
                Save();
            }

            // Icons behind a tab share their spots with others, so they must be away before anything moves there.
            if (BehindTabs().Where(k => !IsAway(k)).ToList() is { Count: > 0 } behind)
            {
                await _shell.Run(() => { PutAway(behind, paged: true); return true; });
                Save();
                await _shell.Run(() => { Park(); return true; });
            }

            // With "Align icons to grid" on, Explorer nudges icons away from spots that are taken while
            // the others are still moving, so check the result and move the stragglers again.
            var left = placement.Targets;
            for (var attempt = 0; attempt < 4 && left.Count > 0; attempt++)
            {
                var batch = left;
                Desktop = await _shell.Run(() => { MoveIcons(batch); return ReadDesktop(); });
                left = Misplaced(placement.Targets);
            }
            _restored = placement.Targets;
            if (Data.Rolled.Parked) Save();  // the homes of hidden icons have changed

            var notes = new List<string>();
            if (wallpaper is not null && !await SetWallpaperAsync(wallpaper)) notes.Add("the wallpaper couldn't be set");
            if (placement.Missing > 0) notes.Add($"{placement.Missing} no longer on the desktop");
            var stuck = left.Count + placement.Unplaced;
            if (stuck > 0) notes.Add($"{stuck} couldn't be placed");
            Said?.Invoke(notes.Count == 0 ? done : $"{done} ({string.Join(", ", notes)})", stuck > 0);
            Changed?.Invoke();
            _ = UnrollLooseAsync();
            return true;
        }
        catch (Exception e)
        {
            Data.Tabs = tabs;
            Fail("Couldn't move the icons", e);
            return false;
        }
        finally { _oneChange.Release(); }
    }

    /// <summary>The app's own changes have a few undo steps of their own, so they don't push out the user's.</summary>
    void KeepForUndo(Layout layout)
    {
        Data.Undo.Add(layout);
        var same = Data.Undo.Where(u => u.Auto == layout.Auto).ToList();
        if (same.Count > (layout.Auto ? MaxAutoUndo : MaxUndo)) Data.Undo.Remove(same[0]);
    }

    Dictionary<string, Pt> Misplaced(Dictionary<string, Pt> targets)
    {
        return Desktop.Icons.Where(i => targets.TryGetValue(i.Key, out var t)
                && (Math.Abs(t.X - i.Pos.X) > Tolerance || Math.Abs(t.Y - i.Pos.Y) > Tolerance))
            .ToDictionary(i => i.Key, i => targets[i.Key], StringComparer.OrdinalIgnoreCase);
    }

    // ---- Screens coming and going ----

    public void DisplayChanged()
    {
        _tracker.DisplayChanged(_windows.Now());
        _checkRestoreAt = null;
    }

    /// <summary>Explorer crashed or was restarted, which can leave the icons shuffled on the same screens.</summary>
    public void ExplorerRestarted()
    {
        _explorerRestarted = true;
        DisplayChanged();
    }

    /// <summary>Call this about once a second.</summary>
    public async Task TickAsync()
    {
        if (_ticking) return;
        _ticking = true;
        try
        {
            var now = _windows.Now();
            var setup = _windows.ReadScreens();
            switch (_tracker.Tick(setup.Key, now, _windows.IsFullscreenAppRunning()))
            {
                case SetupTracker.Step.SetupChanged:
                    Setup = setup;
                    await OnSetupChangedAsync(setup);
                    break;
                case SetupTracker.Step.TakeSnapshot when _oneChange.CurrentCount > 0:
                    await RecordAsync(setup);
                    break;
            }

            if (_checkRestoreAt is { } at && now >= at && !_tracker.Changing)
            {
                _checkRestoreAt = null;
                await RepairRestoreAsync();
            }
            if (!_tracker.Changing && !_tracker.Hold && _oneChange.CurrentCount > 0) await RunTriggersAsync(now);
            KeepWeeklyCopy(now);
        }
        catch (Exception e)
        {
            // Explorer may be restarting. The next tick tries again.
            Trace.WriteLine($"Tick failed: {e.Message}");
        }
        finally { _ticking = false; }
    }

    async Task RunTriggersAsync(DateTime now)
    {
        if (now < _checkTriggersAt) return;
        _checkTriggersAt = now.AddSeconds(2);
        var apps = Data.Triggers.Any(t => t.Kind == TriggerKind.AppStarts) ? await Task.Run(_windows.ReadRunningApps) : [];
        bool Any(TriggerKind kind) => Data.Triggers.Any(t => t.Kind == kind);
        var fullscreen = Any(TriggerKind.GameFullscreen) && _windows.IsGameFullscreen();
        var gamepad = Any(TriggerKind.Gamepad) && _windows.IsGamepadConnected();
        var battery = Any(TriggerKind.Battery) && _windows.IsOnBattery();
        var networks = Any(TriggerKind.Network) ? await Task.Run(_windows.ReadNetworks) : [];
        bool IsOn(Trigger t) => t.Kind switch
        {
            TriggerKind.GameFullscreen => fullscreen, TriggerKind.Gamepad => gamepad, TriggerKind.Battery => battery, _ => networks.Contains(t.App, StringComparer.OrdinalIgnoreCase),
        };
        foreach (var (trigger, ended) in _automation.Check(Data.Triggers, apps.Contains, now, IsOn))
        {
            if (ended) await PutBackAsync(trigger);
            else await StartAsync(trigger);
        }
    }

    async Task StartAsync(Trigger trigger)
    {
        var preset = Data.PresetById(trigger.PresetId);
        if (trigger.PresetId is not null && preset is null) return;
        var why = trigger.Kind switch
        {
            TriggerKind.Time => $"it's {trigger.Time:HH:mm}", TriggerKind.GameFullscreen => "a game went fullscreen", TriggerKind.Network => $"you're on {trigger.App}",
            TriggerKind.Gamepad => "a controller is connected", TriggerKind.Battery => "it runs on battery", _ => $"{trigger.App} started",
        };
        var wallpaper = preset?.Layout.Wallpaper;
        var before = Layout.From(await PeekAsync(), Setup, _windows.Now()) with { Wallpaper = wallpaper is null ? null : await CurrentWallpaperAsync() };
        var done = preset is null ? $"Sorted your desktop because {why}" : $"Applied \"{preset.Name}\" because {why}";
        if (!await ApplyByHandAsync(preset is null ? PlanSort : () => PlanLayout(preset.Layout), done, wallpaper: wallpaper, auto: true)) return;
        if (trigger.Kind != TriggerKind.Time && trigger.PutBack) _toPutBack.Add((trigger.Id, before));
    }

    async Task PutBackAsync(Trigger trigger)
    {
        var at = _toPutBack.FindIndex(p => p.TriggerId == trigger.Id);
        if (at < 0) return;
        var before = _toPutBack[at].Before;
        _toPutBack.RemoveAt(at);
        // Another app has switched the layout since. When that one closes, go back to before both.
        if (at < _toPutBack.Count) _toPutBack[at] = _toPutBack[at] with { Before = before with { Wallpaper = before.Wallpaper ?? _toPutBack[at].Before.Wallpaper } };
        else if (trigger.PutBack) await ApplyByHandAsync(() => PlanLayout(before), $"Put the icons back because {trigger.Kind switch
        {
            TriggerKind.GameFullscreen => "the game is over", TriggerKind.Network => $"you left {trigger.App}", TriggerKind.Gamepad => "the controller is gone",
            TriggerKind.Battery => "it's plugged in again", _ => $"{trigger.App} closed",
        }}", wallpaper: before.Wallpaper, auto: true);
    }

    async Task RecordAsync(DisplaySetup setup)
    {
        await KeepParkedAsync();
        await KeepTabsAsync();
        var desktop = await _shell.Run(ReadDesktop);
        if (_windows.ReadScreens().Key != setup.Key || _tracker.Changing) return;
        var moved = desktop.Icons.Count != Desktop.Icons.Count || !desktop.Icons.ToHashSet().SetEquals(Desktop.Icons);
        var profile = Remember(setup);
        if (desktop.Renaming) return;  // moving icons now would end the typing
        desktop = await PutReturnedIconsBackAsync(desktop, setup, profile);
        desktop = await PlaceNewIconsAsync(desktop, setup, profile);
        if (_tracker.Offer(Layout.From(desktop, setup, _windows.Now()), profile.Last, _windows.Now()) is { } confirmed)
        {
            profile.Record(confirmed);
            Save();
            Changed?.Invoke();
        }
        if (!moved) return;
        Desktop = desktop;
        Setup = setup;
        await ClassifyAsync();
        Changed?.Invoke();
        await LoadImagesAsync();
    }

    /// <summary>Updates often delete a shortcut and create it again. Such an icon goes back to its old place if that is still free.</summary>
    async Task<DesktopSnapshot> PutReturnedIconsBackAsync(DesktopSnapshot desktop, DisplaySetup setup, SetupProfile profile)
    {
        if (_tracker.Hold || desktop.AutoArrange || profile.Gone.Count == 0) return desktop;
        var returned = profile.Gone.Where(g => desktop.Icons.Any(i => g.Is(i.Key))).ToList();
        if (returned.Count == 0) return desktop;

        var board = new Board(setup, desktop.Spacing, desktop.IconSize);
        foreach (var icon in desktop.Icons.Where(i => !returned.Any(g => g.Is(i.Key)))) board.TakeAt(icon.Pos);
        var targets = returned.Where(g => board.TakeAt(g.Icon.Pos))
            .ToDictionary(g => g.Icon.Key, g => g.Icon.Pos, StringComparer.OrdinalIgnoreCase);
        if (targets.Count > 0)
            desktop = await _shell.Run(() => { MoveIcons(targets); return ReadDesktop(); });
        profile.Gone.RemoveAll(returned.Contains);  // once is enough: after this the user may move it anywhere
        Save();
        return desktop;
    }

    /// <summary>Puts icons that are new since the last remembered layout with others of their kind.</summary>
    async Task<DesktopSnapshot> PlaceNewIconsAsync(DesktopSnapshot desktop, DisplaySetup setup, SetupProfile profile)
    {
        // Without a remembered layout there is no telling which icons are new.
        if (!Data.PlaceNewIcons || desktop.AutoArrange || _tracker.Hold || profile.Last is null)
        {
            _arrivals.Clear();
            return desktop;
        }

        var known = Data.Setups.SelectMany(s => (s.Last?.Icons ?? []).Concat(s.Gone.Select(g => g.Icon))).Select(i => i.Key)
            .Concat(_seen).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var present = desktop.Icons.Select(i => i.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A renamed icon also has a key nobody has seen, but it sits where an icon has just disappeared.
        var vacated = profile.Last.Icons.Where(i => !present.Contains(i.Key)).Select(i => i.Pos).ToHashSet();

        var ready = new List<DesktopIcon>();
        foreach (var icon in desktop.Icons.Where(i => !known.Contains(i.Key)))
        {
            if (vacated.Contains(icon.Pos)) _seen.Add(icon.Key);
            else if (!_arrivals.TryGetValue(icon.Key, out var before)) _arrivals[icon.Key] = icon.Pos;
            else
            {
                _arrivals.Remove(icon.Key);
                _seen.Add(icon.Key);
                if (before == icon.Pos) ready.Add(icon);  // otherwise the user has already put it somewhere
            }
        }
        foreach (var gone in _arrivals.Keys.Where(k => !present.Contains(k)).ToList()) _arrivals.Remove(gone);
        if (ready.Count == 0) return desktop;

        Desktop = desktop;
        await ClassifyAsync();
        var kinds = Kinds;
        var plan = desktop;
        var targets = new Dictionary<string, Pt>(StringComparer.OrdinalIgnoreCase);
        var groups = new HashSet<string>();
        var behind = BehindTabs();
        var inTabs = TabPlaces().SelectMany(t => t.Groups).ToHashSet();
        foreach (var icon in ready)
        {
            if (behind.Contains(icon.Key)) continue;  // KeepTabsAsync puts it there
            if (!kinds.TryGetValue(icon.Key, out var kind) || kind.Category == Category.Other) continue;
            if (Data.Sort.Categories.Any(c => c.Id == kind.Category && c.Skip)) continue;
            if ((inTabs.Contains(kind.Category) ? IntoTabs(Nothing).Targets.GetValueOrDefault(icon.Key, icon.Pos)
                : NewIconPlacer.FindSpot(icon.Key, kind.Category, plan, k => kinds.GetValueOrDefault(k)?.Category, Data.Sort, setup, CoveredAndTabs)) is not { } spot || spot == icon.Pos) continue;
            targets[icon.Key] = spot;
            groups.Add(kind.Category);
            plan = plan with { Icons = plan.Icons.Select(i => i.Key == icon.Key ? i with { Pos = spot } : i).ToList() };
        }
        // Classifying took a moment, in which a screen may have gone or the user may have moved things by hand.
        if (targets.Count == 0 || _tracker.Changing || _oneChange.CurrentCount == 0) return desktop;

        desktop = await _shell.Run(() => { MoveIcons(targets); return ReadDesktop(); });
        Desktop = desktop;
        var what = targets.Count == 1 ? $"\"{ready.First(i => targets.ContainsKey(i.Key)).Name}\"" : $"{targets.Count} new icons";
        var where = groups.Count == 1 ? Data.GroupOf(groups.First()).Name : "their groups";
        Said?.Invoke($"Put {what} with {where}", false);
        Changed?.Invoke();
        return desktop;
    }

    async Task OnSetupChangedAsync(DisplaySetup setup)
    {
        var explorerRestarted = _explorerRestarted;
        _explorerRestarted = false;
        if (explorerRestarted && setup.Key == Data.ActiveSetupKey && Data.SetupByKey(setup.Key) is { Unsettled: false, Last: not null } same)
        {
            await RestoreAfterExplorerAsync(same);
            return;
        }

        if (setup.Key != Data.Rolled.SetupKey) await UnrollAsync();  // their places belong to other screens
        QuestionWithdrawn?.Invoke();
        _tracker.Hold = false;
        var previous = Data.SetupByKey(Data.ActiveSetupKey);
        var profile = Data.SetupByKey(setup.Key);
        var isNew = profile?.Last is null;
        // Coming back from a setup that was never recorded: fall back on the most recent one that was.
        if (previous?.Last is null || previous == profile)
            previous = Data.Setups.Where(s => s.Last is not null && s.Key != setup.Key).MaxBy(s => s.LastSeen);

        profile = Remember(setup);
        profile.Unsettled = true;
        Data.ActiveSetupKey = setup.Key;
        Save();
        // Not awaited: loading every icon image can take seconds, and the icons should move or the question appear now.
        _ = RefreshAsync();

        if (isNew && profile.Rule == SetupRule.RestoreLast)
        {
            if (previous?.Last is null || Data.OnNewSetup == NewSetupAction.Nothing) await AnswerAsync(null);
            else if (Data.OnNewSetup == NewSetupAction.FitPrevious) await AnswerAsync(previous.Last);
            else Ask(new(profile, true, previous.Last));
            return;
        }

        switch (profile.Rule)
        {
            case SetupRule.UsePreset when Data.PresetById(profile.PresetId) is { } preset:
                await AnswerAsync(preset.Layout, $"Welcome back! Applied \"{preset.Name}\"");
                break;
            case SetupRule.RestoreLast or SetupRule.UsePreset when profile.Last is not null:
                await AnswerAsync(profile, "Welcome back! Your icons are where you left them");
                break;
            case SetupRule.Ask:
                Ask(new(profile, isNew, previous?.Last));
                break;
            default:
                await AnswerAsync(null);
                break;
        }
    }

    void Ask(SetupQuestion question)
    {
        // Without an earlier layout there is nothing to protect, so remembering can go on meanwhile.
        _tracker.Hold = question.Profile.Last is not null;
        try { Asked?.Invoke(question); }
        catch (Exception e)
        {
            _tracker.Hold = false;
            Fail("Couldn't ask about the new screens", e);
        }
    }

    /// <summary>Finishes a setup change by applying a layout, or by leaving the icons alone when it is null.</summary>
    public Task AnswerAsync(Layout? layout, string done = "Fitted your icons to these screens") =>
        FinishAsync(layout is null ? null : () => IntoTabs(PlanAroundPins(layout, homes: ActiveProfile?.Last ?? new Layout())), done, layout?.Wallpaper);

    /// <summary>Finishes a setup change by bringing back the setup's own layout.</summary>
    public Task AnswerAsync(SetupProfile own, string done) =>
        FinishAsync(() => IntoTabs(LayoutFitter.Fit(own.LastWithReturned(Desktop) ?? new Layout(), Setup, Desktop)), done);

    async Task FinishAsync(Func<Placement>? plan, string done, Dictionary<string, string>? wallpaper = null)
    {
        if (plan is not null)
        {
            _tracker.Hold = true;
            if (!await ApplyAsync(plan, done, wallpaper: wallpaper))
            {
                _tracker.DisplayChanged(_windows.Now());  // start over once Explorer is back
                return;
            }
            _checkRestoreAt = _windows.Now().AddSeconds(4);
        }
        // If the screens changed again meanwhile, that change takes over.
        if (!_tracker.Changing) Settle();
    }

    async Task RestoreAfterExplorerAsync(SetupProfile profile)
    {
        Desktop = await _shell.Run(ReadDesktop);
        var plan = LayoutFitter.Fit(profile.LastWithReturned(Desktop)!, Setup, Desktop);
        // One or two icons out of place is probably the user having moved them just before.
        if (Misplaced(plan.Targets).Count <= 2) return;
        if (await ApplyAsync(() => LayoutFitter.Fit(profile.LastWithReturned(Desktop)!, Setup, Desktop), "Put your icons back after Explorer restarted"))
            _checkRestoreAt = _windows.Now().AddSeconds(4);
        else ExplorerRestarted();
    }

    /// <summary>Explorer sometimes shuffles icons once more a few seconds after a screen change.</summary>
    async Task RepairRestoreAsync()
    {
        if (_restored is not { } targets) return;
        Desktop = await _shell.Run(ReadDesktop);
        // One or two icons out of place is probably the user dragging them.
        if (Misplaced(targets).Count > 2)
            await ApplyAsync(() => new Placement(targets, 0, 0, true), "Tidied up after Windows moved icons again", keepUndo: false);
    }

    SetupProfile Remember(DisplaySetup setup)
    {
        var profile = Data.SetupByKey(setup.Key);
        if (profile is null)
        {
            profile = new SetupProfile { Key = setup.Key, Name = setup.Describe() };
            Data.Setups.Add(profile);
        }
        if (Data.ActiveSetupKey.Length == 0) Data.ActiveSetupKey = setup.Key;
        profile.Setup = setup;
        profile.LastSeen = _windows.Now();
        return profile;
    }

    public void Forget(SetupProfile profile)
    {
        Data.Setups.Remove(profile);
        Save();
        Changed?.Invoke();
    }

    void Fail(string what, Exception e)
    {
        Trace.WriteLine(e);
        Said?.Invoke($"{what}: {e.Message}", true);
    }

    public void Dispose()
    {
        Unpark();
        ShowHiddenIcons();
        _shell.Dispose();
    }
}
