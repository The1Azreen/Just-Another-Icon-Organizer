using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IconOrganizer.Core;

namespace IconOrganizer.UI;

public partial class MainWindow : Window
{
    readonly Controller _controller;
    readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(5) };
    readonly DispatcherTimer _deleteReset = new() { Interval = TimeSpan.FromSeconds(4) };
    /// <summary>Windows sends this to every window when Explorer has started again.</summary>
    static readonly int TaskbarCreated = (int)Shell.Native.RegisterWindowMessage("TaskbarCreated");
    /// <summary>The layout picked on the Screens page, kept while the list is rebuilt.</summary>
    Layout? _picked;
    string _group = Category.BuiltIn[0].Id;
    bool _filling, _quitting, _busy;
    readonly Hotkeys _hotkeys;

    /// <summary>The user closed the window and doesn't want the app to stay in the tray.</summary>
    public event Action? CloseRequested;
    public event Action? LaunchRequested;

    AppData Data => _controller.Data;
    Preset? Selected => (PresetList.SelectedItem as PresetRow)?.Preset;

    public MainWindow(Controller controller)
    {
        _controller = controller;
        _filling = true;
        Themes.SetMine(Data.MyColors);
        Themes.Apply(Themes.IdAt(Data, TimeOnly.FromDateTime(DateTime.Now)));
        InitializeComponent();
        FillThemes();
        CutWindowButtons();
        _filling = false;

        _controller.Changed += Fill;
        _controller.Said += Say;
        _clock.Tick += (_, _) => ShowClock();
        _deleteReset.Tick += (_, _) => ResetDelete();
        IsVisibleChanged += (_, _) => UpdateAnimation();
        StateChanged += (_, _) =>
        {
            // A maximized window hangs over the screen edges by the size of its resize border.
            Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : default;
            UpdateAnimation();
        };
        // The window handle also receives display changes while the window has never been shown.
        var handle = new WindowInteropHelper(this).EnsureHandle();
        HwndSource.FromHwnd(handle)!.AddHook(OnMessage);
        _hotkeys = new Hotkeys(handle);
        Map.IconDropped += DropIcon;
        Map.AreaDrawn += SetArea;
        Map.PinToggled += TogglePin;
        VersionText.Text = $"Asks GitHub for the number of the latest version. Nothing about you or your desktop is sent. You have version {Updates.Current}.";
        ShowClock();
        Fill();
        RegisterHotkeys();
    }

    nint OnMessage(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        const int WM_DISPLAYCHANGE = 0x7E;
        if (message == WM_DISPLAYCHANGE) _controller.DisplayChanged();
        else if (message == TaskbarCreated) _controller.ExplorerRestarted();
        else if (message == Hotkeys.Message && _hotkeys.ActionOf((int)w) is { } action) _ = RunHotkey(action);
        return 0;
    }

    public void Open()
    {
        if (HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.CompositionTarget is { } target) target.RenderMode = RenderMode.Default;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (Data.ShowGuide) StartGuide();
        _ = _controller.RefreshAsync();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_quitting) return;
        e.Cancel = true;
        Hide();
        if (Data.CloseToTray) { Trim(); return; }
        _quitting = true;
        Dispatcher.BeginInvoke(() => CloseRequested?.Invoke());
    }

    /// <summary>Gives back the memory that is only needed to draw the window.</summary>
    public void Trim()
    {
        if (HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.CompositionTarget is { } target) target.RenderMode = RenderMode.SoftwareOnly;
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
        {
            if (!IsVisible) GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        });
    }

    void CutWindowButtons()
    {
        var sheet = new BitmapImage(new Uri("pack://application:,,,/JustAnotherIconOrganizer;component/Assets/window_buttons2.png"));
        foreach (var (button, x) in new[] { (MinButton, 4), (MaxButton, 26), (CloseButton, 48) })
        {
            // Used as a mask, so the pixels take the colour of the theme.
            var mask = new ImageBrush(new CroppedBitmap(sheet, new Int32Rect(x, 2, 18, 18)));
            RenderOptions.SetBitmapScalingMode(mask, BitmapScalingMode.NearestNeighbor);
            var pixels = new System.Windows.Shapes.Rectangle { OpacityMask = mask };
            RenderOptions.SetBitmapScalingMode(pixels, BitmapScalingMode.NearestNeighbor);
            pixels.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Indigo");
            button.Content = pixels;
        }
    }

    void UpdateAnimation()
    {
        var on = Data.Animate && SystemParameters.ClientAreaAnimation && IsVisible && WindowState != WindowState.Minimized;
        Sky.Animate(on);
        LogoMove.BeginAnimation(TranslateTransform.YProperty, on
            ? new DoubleAnimation(0, -3, TimeSpan.FromSeconds(1.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }
            : null);
        _clock.IsEnabled = IsVisible;
        if (IsVisible) ShowClock();
    }

    void ShowClock() => Clock.Text = DateTime.Now.ToString("dd/MM/yyyy HH:mm");

    void Say(string text, bool bad) => Status.Text = bad ? $"! {text}" : text;

    // ---- Filling the window ----

    void Fill()
    {
        _filling = true;
        try
        {
            IconCount.Text = _controller.Desktop.Icons.Count.ToString();
            ScreenCount.Text = _controller.Setup.Screens.Count.ToString();
            PresetCount.Text = Data.Presets.Count.ToString();
            SavedAt.Text = _controller.ActiveProfile?.Last?.SavedAt.ToString("dd/MM HH:mm") ?? "not yet";
            UndoButton.IsEnabled = Data.Undo.Count > 0;

            FillPresets();
            FillSort();
            // Don't rebuild the row someone is typing a name in.
            if (!SetupList.IsKeyboardFocusWithin) FillSetups();

            NewSetupBox.SelectedIndex = (int)Data.OnNewSetup;
            AutostartBox.IsChecked = Autostart.Enabled;
            PlaceNewBox.IsChecked = Data.PlaceNewIcons;
            TrayBox.IsChecked = Data.CloseToTray;
            AnimateBox.IsChecked = Data.Animate;
            UpdatesBox.IsChecked = Data.CheckUpdates;
            WeeklyBox.IsChecked = Data.WeeklyBackup;
            FillGroupPage();
            FillBoxes();
            FillDesktop();
            FillTheme();
            UnusedBox.SelectedItem = UnusedBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == Data.UnusedMonths.ToString()) ?? UnusedBox.Items[0];
            LooseBox.SelectedItem = LooseBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == Data.LooseDays.ToString()) ?? LooseBox.Items[2];
            if (!HotkeyList.IsKeyboardFocusWithin)
            {
                FillHotkeys();
                if (_hotkeys is not null && _registered != Describe(WorkingHotkeys())) RegisterHotkeys();
            }
            if (!TriggerList.IsKeyboardFocusWithin) FillTriggers();
        }
        finally { _filling = false; }
        DrawMap();
        DrawHistoryMap();
    }

    void FillPresets()
    {
        var selected = Selected?.Id;
        var rows = Data.Presets.OrderByDescending(p => p.Layout.SavedAt)
            .Select(p => new PresetRow(p, p.Name, $"{(p.Part is { } part ? NameOf(part) + ": " : "")}{p.Layout.Icons.Count} icons on {p.Layout.Setup.Describe()}", p.Layout.SavedAt.ToString("d MMM yyyy HH:mm"))).ToList();
        PresetList.ItemsSource = rows;
        PresetList.SelectedItem = rows.FirstOrDefault(r => r.Preset.Id == selected);
        NoPresets.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!NewName.IsKeyboardFocused && NewName.Text.Length == 0) NewName.Text = SuggestName();
        FillParts();
        ShowPresetActions();
    }

    string SuggestName()
    {
        for (var n = Data.Presets.Count + 1; ; n++)
            if (Data.Presets.All(p => p.Name != $"Preset {n}")) return $"Preset {n}";
    }

    void ShowPresetActions()
    {
        PresetActions.Visibility = Selected is null ? Visibility.Collapsed : Visibility.Visible;
        if (Selected is { } p && !RenameBox.IsKeyboardFocused) RenameBox.Text = p.Name;
        FillWallpaper();
        ResetDelete();
    }

    void FillSort()
    {
        if (Data.Sort.Categories.All(c => c.Id != _group)) _group = Data.Sort.Categories[0].Id;  // it was deleted
        FlowBox.SelectedIndex = (int)Data.Sort.Flow;
        OrderBox.SelectedIndex = (int)Data.Sort.Order;
        GapsBox.IsChecked = Data.Sort.Gaps;
        RightBox.IsChecked = Data.Sort.FromRight;

        var places = new List<Place> { new("Main screen", null, false) };
        places.AddRange(_controller.Setup.Screens.Where(s => !s.Primary).Select(s => new Place(s.Name, s.Id, false)));
        foreach (var away in Data.Sort.Categories.Select(c => c.ScreenId).Where(id => id is not null && places.All(p => p.ScreenId != id)).Distinct().ToList())
        {
            var known = Data.Setups.SelectMany(s => s.Setup.Screens).FirstOrDefault(s => s.Id == away);
            places.Add(new Place($"{known?.Name ?? "Screen"} (away)", away, false));
        }
        places.Add(new Place("Leave alone", null, true));
        List<Place> all = [.. places, new Place("Hide group", null, false, Hide: true)];

        var counts = _controller.Kinds.Values.CountBy(k => k.Category).ToDictionary();
        var rows = Data.Sort.Categories.Select(c => new GroupRow(c, Data.GroupOf(c.Id), counts.GetValueOrDefault(c.Id), c.Id == Category.Other ? places : all, _ => Dispatcher.BeginInvoke(GroupEdited))).ToList();
        GroupList.ItemsSource = rows;
        GroupList.SelectedItem = rows.FirstOrDefault(r => r.Pref.Id == _group);
        FillIcons();
    }

    void FillIcons()
    {
        IconsPanel.Header = Data.GroupOf(_group).Name;
        var keys = _controller.Desktop.Icons.Select(i => i.Key).Where(k => _controller.CategoryOf(k) == _group).ToList();
        PinGroupButton.IsEnabled = keys.Count > 0;
        PinGroupButton.ToolTip = keys.Count > 0 && keys.All(_controller.IsPinned) ? "Let the whole group go again" : "Pin the whole group where it is, so sorting and presets don't move it";
        ClearAreaButton.IsEnabled = Data.Sort.Categories.Single(c => c.Id == _group).Area is not null;
        var choices = Data.VisibleGroups.Select(c => new CategoryChoice(c.Name, c.Id)).ToList();
        var chosen = choices.Append(new CategoryChoice("(decide for me)", null)).ToList();
        var rows = _controller.Desktop.Icons
            .Where(i => _controller.Kinds.TryGetValue(i.Key, out var k) && k.Category == _group)
            .OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(i => new IconRow(i, _controller.Kinds[i.Key], _controller.Images.GetValueOrDefault(i.Key), _controller.IsPinned(i.Key),
                Data.Overrides.ContainsKey(i.Key) ? chosen : choices,
                // Wait until the drop-down has finished before its row is rebuilt.
                (key, category) => Dispatcher.BeginInvoke(() => { ForgetEdits("sort"); _controller.SetCategory(key, category); })))
            .ToList();
        IconList.ItemsSource = rows;
        NoIcons.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void FillSetups() => SetupList.ItemsSource = Data.Setups.OrderByDescending(s => s == _controller.ActiveProfile).ThenByDescending(s => s.LastSeen)
        .Select(s => new SetupRow(s, s == _controller.ActiveProfile, Data.Presets, _picked, _controller.Save, PickLayout)).ToList();

    void PickLayout(Layout layout)
    {
        _picked = layout;
        DrawHistoryMap();
    }

    void DrawHistoryMap()
    {
        // The picked layout can disappear when its setup is forgotten or the history is full.
        if (_picked is not null && !Data.Setups.Any(s => s.Last == _picked || s.History.Contains(_picked))) _picked = null;
        HistoryPanel.Visibility = _picked is null ? Visibility.Collapsed : Visibility.Visible;
        if (_picked is null) return;
        HistoryPanel.Header = $"Layout from {_picked.SavedAt:d MMM HH:mm}";
        var behind = _controller.BehindTabs();
        HistoryMap.Show(_picked.Setup, _picked.Icons.Where(i => !behind.Contains(i.Key)).Select(i =>
            new MapIcon(i.Key, i.Name, i.Pos, _controller.Images.GetValueOrDefault(i.Key), null, "")).ToList(), _controller.Desktop.IconSize);
    }

    // ---- Events ----

    void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        static Visibility If(bool? on) => on == true ? Visibility.Visible : Visibility.Collapsed;
        CloseGroupPage();
        MapPages.Visibility = If(NavPresets.IsChecked == true || NavSort.IsChecked == true);
        PresetsPage.Visibility = If(NavPresets.IsChecked);
        SortPage.Visibility = If(NavSort.IsChecked);
        ScreensPage.Visibility = If(NavScreens.IsChecked);
        AutoPage.Visibility = If(NavAuto.IsChecked);
        CleanPage.Visibility = If(NavClean.IsChecked);
        BoxesPage.Visibility = If(NavBoxes.IsChecked);
        SettingsPage.Visibility = If(NavSettings.IsChecked);
        StopDrawing();
        DrawMap();
        if (NavAuto.IsChecked == true) _ = LoadAppsAsync();
        if (NavClean.IsChecked == true) LookAround();
    }

    /// <summary>Greys out everything that moves icons until the current move is done.</summary>
    async Task Busy(Func<Task> work)
    {
        if (_busy) return;
        _busy = true;
        Button[] buttons = [ApplyButton, SortButton, SaveButton, UpdateButton, DeleteButton, UndoButton, RefreshButton, MoveEditsButton, KeepEditsButton, RecycleButton, LookButton, MoveFilesButton, MoveBackButton, AllIconsButton];
        foreach (var b in buttons) b.IsEnabled = false;
        try { await work(); }
        finally
        {
            _busy = false;
            foreach (var b in buttons) b.IsEnabled = true;
            UndoButton.IsEnabled = Data.Undo.Count > 0;
            AllIconsButton.IsEnabled = Data.Page is not null;
            ShowMoveButtons();
        }
    }

    async void Save_Click(object s, RoutedEventArgs e)
    {
        var name = NewName.Text.Trim();
        if (name.Length == 0) name = SuggestName();
        NewName.Text = "";
        Preset? saved = null;
        await Busy(async () => saved = await _controller.SavePresetAsync(name, (SavePartBox.SelectedItem as PartChoice)?.Part));
        NewName.Text = SuggestName();
        PresetList.SelectedItem = PresetList.Items.Cast<PresetRow>().FirstOrDefault(r => r.Preset == saved);
    }

    void NewName_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.Enter && SaveButton.IsEnabled) Save_Click(s, e); }

    void Preset_Selected(object s, SelectionChangedEventArgs e)
    {
        if (_filling) return;
        _filling = true;
        ApplyPartBox.SelectedIndex = 0;
        FillParts();
        _filling = false;
        ShowPresetActions();
        DrawMap();
    }

    async void Preset_DoubleClick(object s, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(PresetList, (DependencyObject)e.OriginalSource) is ListBoxItem && ApplyButton.IsEnabled) await ApplySelected();
    }

    async void Apply_Click(object s, RoutedEventArgs e) => await ApplySelected();
    async Task ApplySelected()
    {
        if (Selected is not { } p) return;
        await Busy(async () =>
        {
            if (Edits is { } plan) { if (await _controller.ApplyPlanAsync(plan, $"Applied \"{p.Name}\" with your changes", p.Layout.Wallpaper)) ForgetEdits(View); }
            else await _controller.ApplyPresetAsync(p, ApplyPart);
        });
    }

    async void Update_Click(object s, RoutedEventArgs e) { if (Selected is { } p) { ForgetEdits(View); await Busy(() => _controller.UpdatePresetAsync(p)); } }

    void Delete_Click(object s, RoutedEventArgs e)
    {
        if (Selected is not { } preset) return;
        if (!_deleteReset.IsEnabled)
        {
            DeleteButton.Content = "Sure?";
            _deleteReset.Start();
            return;
        }
        ResetDelete();
        _controller.DeletePreset(preset);
        RegisterHotkeys();
    }

    void ResetDelete()
    {
        _deleteReset.Stop();
        DeleteButton.Content = "Delete";
    }

    void Rename_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.Enter) Keyboard.Focus(PresetList); }

    void Rename_LostFocus(object s, KeyboardFocusChangedEventArgs e)
    {
        var name = RenameBox.Text.Trim();
        if (Selected is not { } preset || name.Length == 0 || name == preset.Name) return;
        preset.Name = name;
        _controller.Save();
        Dispatcher.BeginInvoke(Fill);
    }

    void Group_Selected(object s, SelectionChangedEventArgs e)
    {
        if (_filling || GroupList.SelectedItem is not GroupRow row) return;
        _group = row.Pref.Id;
        StopDrawing();
        FillIcons();
    }

    void Up_Click(object s, RoutedEventArgs e) => MoveGroup(s, -1);
    void Down_Click(object s, RoutedEventArgs e) => MoveGroup(s, 1);

    void MoveGroup(object sender, int by)
    {
        if ((sender as FrameworkElement)?.DataContext is not GroupRow row) return;
        var list = Data.Sort.Categories;
        var from = list.IndexOf(row.Pref);
        var to = from + by;
        if (to < 0 || to >= list.Count) return;
        (list[from], list[to]) = (list[to], list[from]);
        _group = row.Pref.Id;
        GroupEdited();
    }

    void SortOption_Changed(object s, RoutedEventArgs e)
    {
        if (_filling) return;
        Data.Sort.Flow = (SortFlow)FlowBox.SelectedIndex;
        Data.Sort.Gaps = GapsBox.IsChecked == true;
        Data.Sort.FromRight = RightBox.IsChecked == true;
        Data.Sort.Order = (SortOrder)OrderBox.SelectedIndex;
        SortChanged();
        if (s == OrderBox) _ = _controller.RefreshAsync();  // reads how often things are used
    }

    void SortChanged()
    {
        ForgetEdits("sort");
        _controller.Save();
        DrawMap();
    }

    async void Sort_Click(object s, RoutedEventArgs e) => await Busy(async () =>
    {
        if (Edits is { } plan) { if (await _controller.ApplyPlanAsync(plan, "Sorted your desktop with your changes")) ForgetEdits(View); }
        else await _controller.ApplySortAsync();
    });

    async void Undo_Click(object s, RoutedEventArgs e) => await Busy(_controller.UndoAsync);
    async void Refresh_Click(object s, RoutedEventArgs e) => await Busy(_controller.RefreshAsync);

    void Forget_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is SetupRow row) _controller.Forget(row.Profile);
        FillSetups();
    }

    async void UseSetup_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is SetupRow { Picked: { } pick })
            await Busy(() => _controller.ApplyAsync(pick.Layout));
    }

    void Setting_Changed(object s, RoutedEventArgs e)
    {
        if (_filling) return;
        Data.OnNewSetup = (NewSetupAction)NewSetupBox.SelectedIndex;
        Data.PlaceNewIcons = PlaceNewBox.IsChecked == true;
        Data.CloseToTray = TrayBox.IsChecked == true;
        Data.Animate = AnimateBox.IsChecked == true;
        Data.CheckUpdates = UpdatesBox.IsChecked == true;
        Data.WeeklyBackup = WeeklyBox.IsChecked == true;
        if (s == AutostartBox) Autostart.Enabled = AutostartBox.IsChecked == true;
        _controller.Save();
        UpdateAnimation();
    }

    void Folder_Click(object s, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_controller.Folder);
        Process.Start(new ProcessStartInfo(_controller.Folder) { UseShellExecute = true });
    }

    void Min_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Max_Click(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Close_Click(object s, RoutedEventArgs e) => Close();
}
