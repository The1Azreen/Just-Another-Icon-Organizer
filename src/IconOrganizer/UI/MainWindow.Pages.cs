using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using IconOrganizer.Core;
using Trigger = IconOrganizer.Core.Trigger;
using IconOrganizer.Shell;
using Microsoft.Win32;

namespace IconOrganizer.UI;

/// <summary>Automatic switching, cleaning up, keyboard shortcuts, themes and preset files.</summary>
public partial class MainWindow
{
    List<AppChoice> _apps = [], _networks = [];
    DispatcherTimer? _recycleReset;

    // ---- Automatic ----

    void FillTriggers()
    {
        List<ActionChoice> actions = [new("Smart Sort", null), .. Data.Presets.Select(p => new ActionChoice($"Apply \"{p.Name}\"", p.Id))];
        TriggerList.ItemsSource = Data.Triggers.Select(t => new TriggerRow(t, t.Kind == TriggerKind.Network ? NetworksWith(t.App) : AppsWith(t.App), actions, _controller.Save, Browse)).ToList();
        NoTriggers.Visibility = Data.Triggers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Networks this PC is on now, or that are in use already. Others can be added while connected to them.</summary>
    List<AppChoice> NetworksWith(string network) =>
        _networks.Concat(Data.Triggers.Where(t => t.Kind == TriggerKind.Network && t.App.Length > 0).Select(t => new AppChoice(t.App, t.App))).DistinctBy(n => n.App, StringComparer.OrdinalIgnoreCase).ToList();

    List<AppChoice> AppsWith(string app)
    {
        List<AppChoice> apps = [.. _apps, new("Another program...", "")];
        if (app.Length > 0 && !_apps.Any(a => a.App.Equals(app, StringComparison.OrdinalIgnoreCase))) apps.Insert(0, new(app, app));
        return apps;
    }

    /// <summary>Programs to choose from: those with a shortcut on the desktop and those that are open now.</summary>
    async Task LoadAppsAsync()
    {
        var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var info in _controller.Desktop.Icons.Select(i => _controller.InfoOf(i.Key)).OfType<AppInfo>())
            if (AppOf(info) is { } app) known.TryAdd(app, info.Name);
        try
        {
            foreach (var app in await Task.Run(RunningApps.WithWindow))
                if (app is not ("explorer" or "ApplicationFrameHost" or "TextInputHost" or "SystemSettings" or "JustAnotherIconOrganizer")) known.TryAdd(app, app);
        }
        catch (Exception e) { Trace.WriteLine($"Can't list programs: {e.Message}"); }
        _networks = (await Task.Run(Surroundings.Networks)).Select(n => new AppChoice(n, n)).ToList();
        _apps = known.Select(k => new AppChoice(k.Value.Equals(k.Key, StringComparison.OrdinalIgnoreCase) ? k.Value : $"{k.Value} ({k.Key})", k.Key))
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (!TriggerList.IsKeyboardFocusWithin) FillTriggers();
    }

    /// <summary>The program a shortcut starts. Some, like Discord, start an updater that is told what to run.</summary>
    internal static string? AppOf(AppInfo info)
    {
        if (!info.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        var started = Regex.Match(info.Arguments, @"--processStart[ =]""?([^""\s]+?)\.exe", RegexOptions.IgnoreCase);
        if (started.Success) return started.Groups[1].Value;
        // Anything else with arguments is usually a web app or a script, where the program says little.
        return info.Arguments.Length == 0 ? Path.GetFileNameWithoutExtension(info.Target) : null;
    }

    void Browse(Trigger trigger) => Dispatcher.BeginInvoke(() =>
    {
        var dialog = new OpenFileDialog { Filter = "Programs|*.exe", Title = "Which program?" };
        if (dialog.ShowDialog(this) == true)
        {
            trigger.App = Path.GetFileNameWithoutExtension(dialog.FileName);
            _controller.Save();
        }
        FillTriggers();
    });

    void AddApp_Click(object s, RoutedEventArgs e) => AddTrigger(new Trigger { PresetId = Data.Presets.LastOrDefault()?.Id, PutBack = true });
    void AddTime_Click(object s, RoutedEventArgs e) => AddTrigger(new Trigger { Kind = TriggerKind.Time, Time = new(9, 0), PresetId = Data.Presets.LastOrDefault()?.Id });

    void AddGame_Click(object s, RoutedEventArgs e) => AddTrigger(new Trigger { Kind = TriggerKind.GameFullscreen, PresetId = Data.Presets.LastOrDefault()?.Id, PutBack = true });

    void AddNetwork_Click(object s, RoutedEventArgs e)
    {
        if (_networks.Count == 0) { Say("Connect to the network first, then add it here", false); return; }
        AddTrigger(new Trigger { Kind = TriggerKind.Network, App = _networks[0].App, PresetId = Data.Presets.LastOrDefault()?.Id, PutBack = true });
    }

    void AddGamepad_Click(object s, RoutedEventArgs e) => AddTrigger(new Trigger { Kind = TriggerKind.Gamepad, PresetId = Data.Presets.LastOrDefault()?.Id, PutBack = true });
    void AddBattery_Click(object s, RoutedEventArgs e) => AddTrigger(new Trigger { Kind = TriggerKind.Battery, PresetId = Data.Presets.LastOrDefault()?.Id, PutBack = true });

    void AddTrigger(Trigger trigger)
    {
        Data.Triggers.Add(trigger);
        _controller.Save();
        FillTriggers();
        TriggerList.ScrollIntoView(TriggerList.Items[^1]);
    }

    void RemoveTrigger_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not TriggerRow row) return;
        Data.Triggers.Remove(row.Trigger);
        _controller.Save();
        FillTriggers();
    }

    void Time_KeyDown(object s, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || s is not TextBox box) return;
        var binding = box.GetBindingExpression(TextBox.TextProperty);
        binding.UpdateSource();
        binding.UpdateTarget();  // shows how it was understood
    }

    // ---- Clean up ----

    async void Look_Click(object s, RoutedEventArgs e) => await LookForClutterAsync();

    async Task LookForClutterAsync()
    {
        ResetRecycle();
        if (_busy) { (NoClutter.Text, NoClutter.Visibility) = ("Icons are being moved. Press \"Look again\" in a moment.", Visibility.Visible); return; }
        if (ClutterList.Items.Count == 0) (NoClutter.Text, NoClutter.Visibility) = ("Looking...", Visibility.Visible);
        await Busy(async () =>
        {
            try { ShowClutter(await _controller.FindClutterAsync()); }
            catch (Exception e)
            {
                ShowClutter([]);
                Say($"Couldn't check the shortcuts: {e.Message}", true);
            }
        });
        RecycleButton.IsEnabled = ClutterList.Items.Count > 0;
    }

    void Unused_Changed(object s, SelectionChangedEventArgs e)
    {
        if (_filling || UnusedBox.SelectedItem is not ComboBoxItem item) return;
        Data.UnusedMonths = int.Parse((string)item.Tag);
        _controller.Save();
        _ = LookForClutterAsync();
    }

    void ShowClutter(List<ClutterItem> found)
    {
        ClutterList.ItemsSource = found.Select(f => new ClutterRow(f, _controller.Images.GetValueOrDefault(f.Key))).ToList();
        NoClutter.Text = "All tidy! Nothing to clean up.";
        NoClutter.Visibility = found.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    async void Recycle_Click(object s, RoutedEventArgs e)
    {
        var rows = ClutterList.Items.Cast<ClutterRow>().ToList();
        var chosen = rows.Where(r => r.Remove).ToList();
        if (chosen.Count == 0) { Say("Tick the shortcuts that should go first", false); return; }
        if (rows.Where(r => r.Item.Group > 0).GroupBy(r => r.Item.Group).FirstOrDefault(g => g.All(r => r.Remove)) is { } all)
        {
            Say($"Keep at least one of {string.Join(" and ", all.Select(r => $"\"{r.Name}\""))}", true);
            return;
        }
        if (_recycleReset is null)
        {
            RecycleButton.Content = $"Sure? {chosen.Count} will go";
            _recycleReset = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _recycleReset.Tick += (_, _) => ResetRecycle();
            _recycleReset.Start();
            return;
        }
        ResetRecycle();
        await Busy(() => _controller.RecycleAsync(chosen.Select(r => r.Item.Key).ToList()));
        await LookForClutterAsync();
    }

    void ResetRecycle()
    {
        _recycleReset?.Stop();
        _recycleReset = null;
        RecycleButton.Content = "Move to Recycle Bin";
    }

    void ShowFile_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is ClutterRow row) Process.Start("explorer.exe", $"/select,\"{row.Item.Key}\"");
    }

    // ---- Keyboard shortcuts ----

    void FillHotkeys()
    {
        HotkeyList.ItemsSource = HotkeyActions.Select(a => new HotkeyRow(a.Action, a.Name, Data.Hotkeys.GetValueOrDefault(a.Action, "none"))).ToList();
    }

    IEnumerable<(string Action, string Name)> HotkeyActions => [("open", "Open this window"), ("launch", "Quick launcher"), .. _controller.Actions];

    /// <summary>The shortcuts that do something now. That of a tab stays in the data when the tab is gone, in case undo brings it back.</summary>
    Dictionary<string, string> WorkingHotkeys()
    {
        var known = HotkeyActions.Select(a => a.Action).ToHashSet();
        return Data.Hotkeys.Where(h => known.Contains(h.Key)).ToDictionary();
    }

    string _registered = "";
    static string Describe(Dictionary<string, string> hotkeys) => string.Join("|", hotkeys);

    void RegisterHotkeys()
    {
        var working = WorkingHotkeys();
        _registered = Describe(working);
        var refused = _hotkeys.Register(working);
        if (refused.Count > 0) Say($"Another program already uses {string.Join(" and ", refused)}", true);
    }

    public async Task RunHotkey(string action)
    {
        if (action == "open") Open();
        else if (action == "launch") LaunchRequested?.Invoke();
        else await Busy(() => _controller.DoAsync(action));
    }

    // While a box waits for keys, the shortcuts themselves must reach it.
    void Hotkey_Focus(object s, KeyboardFocusChangedEventArgs e) { _hotkeys.Clear(); ((TextBox)s).Text = "Press keys..."; }

    void Hotkey_Blur(object s, KeyboardFocusChangedEventArgs e)
    {
        RegisterHotkeys();
        Dispatcher.BeginInvoke(FillHotkeys);
    }

    void Hotkey_KeyDown(object s, KeyEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not HotkeyRow row) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) modifiers |= ModifierKeys.Windows;
        if (key == Key.Tab && (modifiers & ~ModifierKeys.Shift) == 0) return;  // moves on to the next box
        e.Handled = true;

        if (key is Key.Delete or Key.Back && modifiers == ModifierKeys.None) Data.Hotkeys.Remove(row.Action);
        else if (key != Key.Escape)
        {
            if (Hotkeys.Describe(modifiers, key) is not { } gesture)
            {
                if (key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9) Say("Hold Ctrl, Alt or Win as well", false);
                return;
            }
            foreach (var other in Data.Hotkeys.Where(h => h.Value == gesture).Select(h => h.Key).ToList()) Data.Hotkeys.Remove(other);
            Data.Hotkeys[row.Action] = gesture;
        }
        _controller.Save();
        Keyboard.ClearFocus();
    }

    // ---- Theme ----

    static readonly List<Theme> ThemeChoices = [.. Themes.All, Themes.Mine];

    void FillThemes() => ThemeBox.ItemsSource = NightThemeBox.ItemsSource = ThemeChoices;

    static Theme ChoiceOf(string id) => ThemeChoices.FirstOrDefault(t => t.Id == id) ?? ThemeChoices[0];

    void FillTheme()
    {
        ThemeBox.SelectedItem = ChoiceOf(Data.Theme);
        NightBox.IsChecked = Data.NightTheme is not null;
        NightOptions.Visibility = Data.NightTheme is null ? Visibility.Collapsed : Visibility.Visible;
        NightThemeBox.SelectedItem = ChoiceOf(Data.NightTheme ?? "");
        if (!NightFromBox.IsKeyboardFocused) NightFromBox.Text = Data.NightFrom.ToString("HH:mm");
        if (!NightToBox.IsKeyboardFocused) NightToBox.Text = Data.NightTo.ToString("HH:mm");

        MyColors.Visibility = Data.Theme == Themes.MyId || Data.NightTheme == Themes.MyId ? Visibility.Visible : Visibility.Collapsed;
        if (MyColors.IsKeyboardFocusWithin) return;
        var colors = Themes.PartsOf(Themes.Mine);
        MyColors.ItemsSource = Themes.MyParts.Select(p => new ColorRow(p.Key, p.Name, colors[p.Key], SetColor)).ToList();
    }

    void Theme_Changed(object s, SelectionChangedEventArgs e)
    {
        if (_filling || ThemeBox.SelectedItem is not Theme theme) return;
        StartMine(theme.Id);
        Data.Theme = theme.Id;
        ThemeChanged();
    }

    /// <summary>The first time, the user's own colours start as a copy of the theme they were using.</summary>
    void StartMine(string id)
    {
        if (id != Themes.MyId || Data.MyColors.Count > 0) return;
        Data.MyColors = Themes.PartsOf(Themes.Current);
        Themes.SetMine(Data.MyColors);
    }

    void ThemeChanged()
    {
        _controller.Save();
        CheckTheme();
        Fill();
    }

    /// <summary>Changes the theme when it is time to.</summary>
    public void CheckTheme()
    {
        var id = Themes.IdAt(Data, TimeOnly.FromDateTime(DateTime.Now));
        if (id == Themes.Current.Id) return;
        Themes.Apply(id);
        if (!_filling) Fill();
    }

    void Night_Changed(object s, RoutedEventArgs e)
    {
        if (_filling) return;
        Data.NightTheme = NightBox.IsChecked == true ? (NightThemeBox.SelectedItem as Theme)?.Id ?? "" : null;
        if (Data.NightTheme is { } night) StartMine(night);
        ThemeChanged();
    }

    void NightTime_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.Enter) Keyboard.Focus(NightBox); }

    void NightTime_Changed(object s, KeyboardFocusChangedEventArgs e)
    {
        if (TimeOnly.TryParse(NightFromBox.Text, out var from)) Data.NightFrom = from;
        if (TimeOnly.TryParse(NightToBox.Text, out var to)) Data.NightTo = to;
        Dispatcher.BeginInvoke(ThemeChanged);
    }

    void SetColor(string key, string color)
    {
        Data.MyColors[key] = color;
        Themes.SetMine(Data.MyColors);
        _controller.Save();
        Dispatcher.BeginInvoke(() => { MyColors.ItemsSource = null; Fill(); });
    }

    void PickColor_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is ColorRow row && AskColor(row.Color) is { } color) SetColor(row.Key, color);
    }

    static string? AskColor(string start)
    {
        using var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true, AnyColor = true };
        if (Themes.TryParse(start, out var c)) dialog.Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
        return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK ? $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}" : null;
    }

    // ---- Boxes ----

    void FillBoxes()
    {
        static object Pick(ComboBox box, string tag) => box.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == tag) ?? box.Items[^1];
        BoxesBox.IsChecked = Data.ShowBoxes;
        BoxOptions.IsEnabled = Data.ShowBoxes;
        BoxOptions.Opacity = Data.ShowBoxes ? 1 : 0.5;
        BoxLookBox.SelectedIndex = (int)Data.Boxes.Look;
        // The theme brings its own colours.
        BoxColorText.Visibility = BoxColorBox.Visibility = Data.Boxes.Look == BoxLook.Plain ? Visibility.Visible : Visibility.Collapsed;
        BoxColorBox.SelectedItem = Pick(BoxColorBox, Data.Boxes.Color);
        BoxPickItem.Content = BoxColorBox.SelectedItem == BoxPickItem ? $"Your own: {Data.Boxes.Color}" : "Pick a colour...";
        BoxFillBox.SelectedItem = Pick(BoxFillBox, Data.Boxes.Fill.ToString(System.Globalization.CultureInfo.InvariantCulture));
        BoxLabelBox.SelectedIndex = (int)Data.Boxes.Label;
        HoverBox.IsChecked = Data.Boxes.OpenOnHover;
        if (!BoxGroups.IsKeyboardFocusWithin)
            BoxGroups.ItemsSource = Data.VisibleGroups.Where(c => c.Id != Category.Other).Select(c => new BoxRow(c, Data.Boxes, BoxesChanged)).ToList();
    }

    void Box_Changed(object s, RoutedEventArgs e)
    {
        if (_filling) return;
        Data.ShowBoxes = BoxesBox.IsChecked == true;
        Data.Boxes.Fill = double.Parse((string)((ComboBoxItem)BoxFillBox.SelectedItem).Tag, System.Globalization.CultureInfo.InvariantCulture);
        Data.Boxes.Look = (BoxLook)BoxLookBox.SelectedIndex;
        Data.Boxes.OpenOnHover = HoverBox.IsChecked == true;
        Data.Boxes.Label = (BoxLabel)BoxLabelBox.SelectedIndex;
        var color = (string)((ComboBoxItem)BoxColorBox.SelectedItem).Tag;
        if (color != "pick") Data.Boxes.Color = color;
        else if (s == BoxColorBox)
            Dispatcher.BeginInvoke(() =>  // after the drop-down has closed
            {
                if (AskColor(Data.Boxes.Color) is { } picked) Data.Boxes.Color = picked;
                BoxesChanged();
            });
        BoxesChanged();
    }

    void BoxesChanged()
    {
        _controller.Save();
        _controller.NotifyChanged();
        _ = _controller.UnrollLooseAsync();
    }

    // ---- Parts and wallpapers of presets ----

    Part? ApplyPart => (ApplyPartBox.SelectedItem as PartChoice)?.Part;

    string NameOf(Part part) => part.Group is { } group ? Data.AllGroups.FirstOrDefault(g => g.Id == group)?.Name ?? "A deleted group"
        : Data.Setups.SelectMany(s => s.Setup.Screens).Concat(Data.Presets.SelectMany(p => p.Layout.Setup.Screens)).FirstOrDefault(s => s.Id == part.ScreenId)?.Name ?? "One screen";

    void FillParts()
    {
        void Set(ComboBox box, string everything, IEnumerable<Core.Screen> screens)
        {
            var selected = (box.SelectedItem as PartChoice)?.Part;
            List<PartChoice> choices = [new(everything, null)];
            if (screens.ToList() is { Count: > 1 } several) choices.AddRange(several.Select(s => new PartChoice($"Only {s.Name}", new Part(null, s.Id))));
            choices.AddRange(Data.VisibleGroups.Where(c => c.Id != Category.Other).Select(c => new PartChoice($"Only {c.Name}", new Part(c.Id, null))));
            box.ItemsSource = choices;
            box.SelectedItem = choices.FirstOrDefault(c => c.Part == selected) ?? choices[0];
        }
        Set(SavePartBox, "All icons", _controller.Setup.Screens);
        Set(ApplyPartBox, "Whole preset", Selected?.Layout.Setup.Screens ?? []);
    }

    void ApplyPart_Changed(object s, SelectionChangedEventArgs e)
    {
        if (_filling) return;
        ForgetEdits(View);
        DrawMap();
    }

    void FillWallpaper()
    {
        var before = _filling;
        _filling = true;
        var files = Selected?.Layout.Wallpaper?.Values.Distinct().ToList();
        List<WallpaperChoice> choices = [new(files is null ? "Wallpaper: leave as it is" : files.Count == 1 ? $"Wallpaper: {Path.GetFileName(files[0])}" : $"Wallpaper: {files.Count} pictures", WallpaperAction.Leave),
            new("Keep the current wallpaper", WallpaperAction.Current), new("Choose a picture...", WallpaperAction.Choose)];
        if (files is not null) choices.Add(new("No wallpaper of its own", WallpaperAction.Drop));
        WallpaperBox.ItemsSource = choices;
        WallpaperBox.SelectedIndex = 0;
        _filling = before;
    }

    void Wallpaper_Changed(object s, SelectionChangedEventArgs e)
    {
        if (_filling || Selected is not { } preset || WallpaperBox.SelectedItem is not WallpaperChoice { Action: var action } || action == WallpaperAction.Leave) return;
        Dispatcher.BeginInvoke(async () =>
        {
            if (action == WallpaperAction.Current) await _controller.KeepWallpaperAsync(preset, null);
            else if (action == WallpaperAction.Drop) _controller.DropWallpaper(preset);
            else
            {
                var dialog = new OpenFileDialog { Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.jfif;*.tif;*.tiff;*.heic|All files|*.*", Title = $"Wallpaper for {preset.Name}" };
                if (dialog.ShowDialog(this) == true) await _controller.KeepWallpaperAsync(preset, dialog.FileName);
                else FillWallpaper();
            }
        });
    }

    // ---- Preset files ----

    void Export_Click(object s, RoutedEventArgs e)
    {
        if (Data.Presets.Count == 0) { Say("There are no presets to export yet", false); return; }
        var dialog = new SaveFileDialog { Filter = "Presets|*.json", FileName = $"Icon presets {DateTime.Now:yyyy-MM-dd}.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, _controller.ExportPresets());
            Say($"Exported {Data.Presets.Count} {(Data.Presets.Count == 1 ? "preset" : "presets")}", false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Say($"Couldn't export: {error.Message}", true); }
    }

    void Import_Click(object s, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Presets|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var count = _controller.ImportPresets(File.ReadAllText(dialog.FileName));
            Say(count == 0 ? "There are no presets in that file" : $"Imported {count} {(count == 1 ? "preset" : "presets")}", false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { Say($"Couldn't import: {error.Message}", true); }
    }
}
