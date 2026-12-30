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
    List<AppChoice> _apps = [];
    DispatcherTimer? _recycleReset;

    // ---- Automatic ----

    void FillTriggers()
    {
        List<ActionChoice> actions = [new("Smart Sort", null), .. Data.Presets.Select(p => new ActionChoice($"Apply \"{p.Name}\"", p.Id))];
        TriggerList.ItemsSource = Data.Triggers.Select(t => new TriggerRow(t, AppsWith(t.App), actions, _controller.Save, Browse)).ToList();
        NoTriggers.Visibility = Data.Triggers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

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

    void ShowClutter(List<ClutterItem> found)
    {
        ClutterList.ItemsSource = found.Select(f => new ClutterRow(f, _controller.Images.GetValueOrDefault(f.Key))).ToList();
        NoClutter.Text = "All tidy! No broken or duplicate shortcuts.";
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
        IEnumerable<(string Action, string Name)> actions = [("sort", "Sort desktop"), ("undo", "Undo"), ("open", "Open this window"),
            .. Data.Presets.Select(p => ("preset:" + p.Id, $"Apply \"{p.Name}\""))];
        HotkeyList.ItemsSource = actions.Select(a => new HotkeyRow(a.Action, a.Name, Data.Hotkeys.GetValueOrDefault(a.Action, "none"))).ToList();
    }

    void RegisterHotkeys()
    {
        var refused = _hotkeys.Register(Data.Hotkeys);
        if (refused.Count > 0) Say($"Another program already uses {string.Join(" and ", refused)}", true);
    }

    async Task RunHotkey(string action)
    {
        if (action == "open") Open();
        else if (action == "sort") await Busy(_controller.ApplySortAsync);
        else if (action == "undo") await Busy(_controller.UndoAsync);
        else if (Data.Presets.FirstOrDefault(p => "preset:" + p.Id == action) is { } preset) await Busy(() => _controller.ApplyPresetAsync(preset));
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

    void Theme_Changed(object s, SelectionChangedEventArgs e)
    {
        if (_filling || ThemeBox.SelectedItem is not Theme theme) return;
        Data.Theme = theme.Id;
        _controller.Save();
        Themes.Apply(theme.Id);
        Fill();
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
