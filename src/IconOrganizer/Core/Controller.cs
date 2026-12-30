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
    public static readonly Platform Windows = new(Displays.Read, DesktopView.Read, DesktopView.Move,
        () => Native.SHQueryUserNotificationState(out var state) == 0 && state is (2 or 3 or 4), () => DateTime.Now);
}

/// <summary>Ties the desktop, the remembered data and the window together. Use it from the UI thread.</summary>
public sealed class Controller : IDisposable
{
    const int MaxUndo = 10;
    readonly Store _store;
    readonly Platform _windows;
    readonly ShellThread _shell = new();
    readonly SetupTracker _tracker;
    readonly ConcurrentDictionary<string, (DateTime Stamp, AppInfo Info)> _inspected = new(StringComparer.OrdinalIgnoreCase);
    readonly SemaphoreSlim _oneChange = new(1, 1);
    DateTime? _checkRestoreAt;
    bool _explorerRestarted;
    Dictionary<string, Pt>? _restored;
    bool _ticking;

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
        try { _store.Save(Data); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Said?.Invoke($"Couldn't save: {e.Message}", true); }
    }

    public void NotifyChanged() => Changed?.Invoke();

    // ---- Reading the desktop ----

    public async Task RefreshAsync()
    {
        try
        {
            Setup = _windows.ReadScreens();
            Desktop = await _shell.Run(_windows.ReadDesktop);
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
        await _shell.Run(() =>
        {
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

    void Reclassify() => Kinds = Desktop.Icons.Where(i => _inspected.ContainsKey(i.Key))
        .ToDictionary(i => i.Key, i => Classifier.Classify(_inspected[i.Key].Info, Data.Overrides), StringComparer.OrdinalIgnoreCase);

    public void SetCategory(string key, string? category)
    {
        if (category is null) Data.Overrides.Remove(key);
        else Data.Overrides[key] = category;
        Reclassify();
        Save();
        Changed?.Invoke();
    }

    // ---- Planning (nothing moves yet) ----

    public Placement PlanSort() =>
        SmartSorter.Plan(Desktop, Kinds.ToDictionary(k => k.Key, k => k.Value.Category, StringComparer.OrdinalIgnoreCase), Data.Sort, Setup);

    public Placement PlanLayout(Layout layout) => LayoutFitter.Fit(layout, Setup, Desktop);

    // ---- Presets ----

    public async Task<Preset?> SavePresetAsync(string name)
    {
        await RefreshAsync();
        if (Desktop.Icons.Count == 0) return null;
        var preset = new Preset { Name = name, Layout = Layout.From(Desktop, Setup, _windows.Now()) };
        Data.Presets.Add(preset);
        Save();
        Said?.Invoke($"Saved \"{name}\" with {Desktop.Icons.Count} icons", false);
        Changed?.Invoke();
        return preset;
    }

    public async Task UpdatePresetAsync(Preset preset)
    {
        await RefreshAsync();
        if (Desktop.Icons.Count == 0) return;
        preset.Layout = Layout.From(Desktop, Setup, _windows.Now());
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
        Save();
        Said?.Invoke($"Deleted \"{preset.Name}\"", false);
        Changed?.Invoke();
    }

    // ---- Moving icons ----

    public Task<bool> ApplyPresetAsync(Preset preset) => ApplyByHandAsync(() => PlanLayout(preset.Layout), $"Applied \"{preset.Name}\"");
    public Task<bool> ApplyAsync(Layout layout) => ApplyByHandAsync(() => PlanLayout(layout), "Fitted that layout to these screens");
    public Task<bool> ApplySortAsync() => ApplyByHandAsync(PlanSort, "Sorted your desktop");

    /// <summary>Arranging the icons yourself also answers an open question about the screens.</summary>
    async Task<bool> ApplyByHandAsync(Func<Placement> plan, string done, bool keepUndo = true)
    {
        if (!await ApplyAsync(plan, done, keepUndo)) return false;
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
        if (!await ApplyByHandAsync(() => PlanLayout(layout), "Put the icons back", keepUndo: false)) return;
        Data.Undo.Remove(layout);
        Save();
        Changed?.Invoke();
    }

    async Task<bool> ApplyAsync(Func<Placement> plan, string done, bool keepUndo = true)
    {
        await _oneChange.WaitAsync();
        try
        {
            Setup = _windows.ReadScreens();
            Desktop = await _shell.Run(_windows.ReadDesktop);
            await ClassifyAsync();
            var placement = plan();
            if (keepUndo)
            {
                Data.Undo.Add(Layout.From(Desktop, Setup, _windows.Now()));
                if (Data.Undo.Count > MaxUndo) Data.Undo.RemoveAt(0);
                Save();
            }

            // With "Align icons to grid" on, Explorer nudges icons away from spots that are taken while
            // the others are still moving, so check the result and move the stragglers again.
            var left = placement.Targets;
            for (var attempt = 0; attempt < 4 && left.Count > 0; attempt++)
            {
                var batch = left;
                Desktop = await _shell.Run(() => { _windows.MoveIcons(batch); return _windows.ReadDesktop(); });
                left = Misplaced(placement.Targets);
            }
            _restored = placement.Targets;

            var notes = new List<string>();
            if (placement.Missing > 0) notes.Add($"{placement.Missing} no longer on the desktop");
            var stuck = left.Count + placement.Unplaced;
            if (stuck > 0) notes.Add($"{stuck} couldn't be placed");
            Said?.Invoke(notes.Count == 0 ? done : $"{done} ({string.Join(", ", notes)})", stuck > 0);
            Changed?.Invoke();
            return true;
        }
        catch (Exception e)
        {
            Fail("Couldn't move the icons", e);
            return false;
        }
        finally { _oneChange.Release(); }
    }

    Dictionary<string, Pt> Misplaced(Dictionary<string, Pt> targets)
    {
        const int tolerance = 2;  // Explorer rounds positions on scaled screens
        return Desktop.Icons.Where(i => targets.TryGetValue(i.Key, out var t)
                && (Math.Abs(t.X - i.Pos.X) > tolerance || Math.Abs(t.Y - i.Pos.Y) > tolerance))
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
        }
        catch (Exception e)
        {
            // Explorer may be restarting. The next tick tries again.
            Trace.WriteLine($"Tick failed: {e.Message}");
        }
        finally { _ticking = false; }
    }

    async Task RecordAsync(DisplaySetup setup)
    {
        var desktop = await _shell.Run(_windows.ReadDesktop);
        if (_windows.ReadScreens().Key != setup.Key || _tracker.Changing) return;
        var moved = desktop.Icons.Count != Desktop.Icons.Count || !desktop.Icons.ToHashSet().SetEquals(Desktop.Icons);
        var profile = Remember(setup);
        desktop = await PutReturnedIconsBackAsync(desktop, setup, profile);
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
        if (_tracker.Hold || profile.Gone.Count == 0) return desktop;
        var returned = profile.Gone.Where(g => desktop.Icons.Any(i => g.Is(i.Key))).ToList();
        if (returned.Count == 0) return desktop;

        var board = new Board(setup, desktop.Spacing, desktop.IconSize);
        foreach (var icon in desktop.Icons.Where(i => !returned.Any(g => g.Is(i.Key)))) board.TakeAt(icon.Pos);
        var targets = returned.Where(g => board.TakeAt(g.Icon.Pos))
            .ToDictionary(g => g.Icon.Key, g => g.Icon.Pos, StringComparer.OrdinalIgnoreCase);
        if (targets.Count > 0)
            desktop = await _shell.Run(() => { _windows.MoveIcons(targets); return _windows.ReadDesktop(); });
        profile.Gone.RemoveAll(returned.Contains);  // once is enough: after this the user may move it anywhere
        Save();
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
        FinishAsync(layout is null ? null : () => PlanLayout(layout), done);

    /// <summary>Finishes a setup change by bringing back the setup's own layout.</summary>
    public Task AnswerAsync(SetupProfile own, string done) =>
        FinishAsync(() => PlanLayout(own.LastWithReturned(Desktop) ?? new Layout()), done);

    async Task FinishAsync(Func<Placement>? plan, string done)
    {
        if (plan is not null)
        {
            _tracker.Hold = true;
            if (!await ApplyAsync(plan, done))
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
        Desktop = await _shell.Run(_windows.ReadDesktop);
        var plan = PlanLayout(profile.LastWithReturned(Desktop)!);
        // One or two icons out of place is probably the user having moved them just before.
        if (Misplaced(plan.Targets).Count <= 2) return;
        if (await ApplyAsync(() => PlanLayout(profile.LastWithReturned(Desktop)!), "Put your icons back after Explorer restarted"))
            _checkRestoreAt = _windows.Now().AddSeconds(4);
        else ExplorerRestarted();
    }

    /// <summary>Explorer sometimes shuffles icons once more a few seconds after a screen change.</summary>
    async Task RepairRestoreAsync()
    {
        if (_restored is not { } targets) return;
        Desktop = await _shell.Run(_windows.ReadDesktop);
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

    public void Dispose() => _shell.Dispose();
}
