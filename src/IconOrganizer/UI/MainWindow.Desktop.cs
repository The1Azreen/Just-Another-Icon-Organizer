using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using IconOrganizer.Core;
using Microsoft.Win32;

namespace IconOrganizer.UI;

/// <summary>Pages, folder boxes, hiding icons, loose files and sharing a setup.</summary>
public partial class MainWindow
{
    static Visibility Seen(bool? on) => on == true ? Visibility.Visible : Visibility.Collapsed;

    void DesktopTab_Checked(object s, RoutedEventArgs e)
    {
        if (_filling) return;
        BoxesTab.Visibility = Seen(TabBoxes.IsChecked);
        PagesTab.Visibility = Seen(TabPages.IsChecked);
        FoldersTab.Visibility = Seen(TabFolders.IsChecked);
    }

    void FillDesktop()
    {
        HideBox.IsChecked = Data.DoubleClickHides;
        HideNowButton.Content = Data.IconsHidden ? "Show icons" : "Hide icons now";
        AllIconsButton.IsEnabled = Data.Page is not null;
        NoPages.Visibility = Seen(Data.Pages.Count == 0);
        NoFolders.Visibility = Seen(Data.Folders.Count == 0);
        // Only made anew when something else is shown, so the keyboard doesn't lose its place with every tick.
        static bool Differs(ItemsControl list, string state)
        {
            if ((string?)list.Tag == state || list.IsKeyboardFocusWithin && Keyboard.FocusedElement is TextBox) return false;
            list.Tag = state;
            return true;
        }
        if (Differs(PageList, $"{Data.Page}/{string.Join("|", Data.Pages.Select(p => p.Id + p.Name))}/{string.Join("|", Data.VisibleGroups)}"))
            PageList.ItemsSource = Data.Pages.Select(p => new PageRow(p, p.Id == Data.Page, Data.VisibleGroups, PageChanged, PageRenamed)).ToList();
        if (Differs(TabList, $"{string.Join("|", Data.Tabs.Select(t => t.Id + string.Join(",", t.Groups) + Away(t)))}/{string.Join("|", Data.VisibleGroups)}"))
            TabList.ItemsSource = Data.Tabs.Select(t => new TabsRow(t, Away(t), Data.VisibleGroups)).ToList();
        bool Away(TabBox t) => t.Place is { } place && _controller.Setup.Screens.All(s => s.Id != place.ScreenId);
        if (Differs(FolderList, string.Join("|", Data.Folders.Select(f => $"{f.Id}{f.Title}{f.NewestFirst}{f.Bounds(_controller.Setup) is null}"))))
            FolderList.ItemsSource = Data.Folders.Select(f => new FolderRow(f, f.Bounds(_controller.Setup) is not null, FolderChanged)).ToList();
    }

    // ---- Boxes with tabs ----

    void AddTabs_Click(object s, RoutedEventArgs e) => _controller.AddTabs();
    async void RemoveTabs_Click(object s, RoutedEventArgs e) { if ((s as FrameworkElement)?.DataContext is TabsRow row) await Busy(() => _controller.RemoveTabsAsync(row.Box)); }

    async void Tab_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not TabRow row) return;
        await Busy(() => _controller.SetTabAsync(row.Box, row.Id, !row.Show));
        TabList.Tag = null;  // the ticks have to match also when it didn't work out
        Fill();
    }

    // ---- Pages ----

    void PageRenamed()
    {
        _controller.Save();
        Dispatcher.BeginInvoke(Fill);
    }

    void PageChanged(IconPage page)
    {
        _controller.Save();
        _controller.NotifyChanged();
        if (page.Id == Data.Page) _ = Busy(() => _controller.ShowPageAsync(page, quiet: true));
    }

    void AddPage_Click(object s, RoutedEventArgs e) => _controller.AddPage();
    async void AllIcons_Click(object s, RoutedEventArgs e) => await Busy(() => _controller.ShowPageAsync(null));
    async void ShowPage_Click(object s, RoutedEventArgs e) { if ((s as FrameworkElement)?.DataContext is PageRow row) await Busy(() => _controller.ShowPageAsync(row.Page)); }

    async void RemovePage_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not PageRow row) return;
        await Busy(() => _controller.DeletePageAsync(row.Page));
        RegisterHotkeys();
    }

    void EnterCommits(object s, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || s is not TextBox box) return;
        Keyboard.ClearFocus();
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }

    void Hide_Changed(object s, RoutedEventArgs e)
    {
        if (_filling) return;
        Data.DoubleClickHides = HideBox.IsChecked == true;
        _controller.Save();
        _controller.NotifyChanged();
    }

    async void HideNow_Click(object s, RoutedEventArgs e) => await _controller.ToggleIconsAsync();

    // ---- Folder boxes ----

    void FolderChanged()
    {
        _controller.Save();
        _controller.NotifyChanged();
    }

    void AddFolder_Click(object s, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Which folder should be on the desktop?" };
        if (dialog.ShowDialog(this) != true) return;
        var box = _controller.AddFolder(dialog.FolderName);
        Say($"\"{box.Title}\" is on your desktop now. Drag it by its title", false);
    }

    void OpenFolderBox_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not FolderRow row) return;
        if (Directory.Exists(row.Box.Folder)) Process.Start(new ProcessStartInfo(row.Box.Folder) { UseShellExecute = true })?.Dispose();
        else Say($"Can't find {row.Box.Folder}", true);
    }

    void RemoveFolderBox_Click(object s, RoutedEventArgs e) { if ((s as FrameworkElement)?.DataContext is FolderRow row) _controller.RemoveFolder(row.Box); }

    // ---- Loose files ----

    DispatcherTimer? _moveReset;

    void CleanTab_Checked(object s, RoutedEventArgs e)
    {
        if (_filling) return;
        ShortcutsTab.Visibility = Seen(TabShortcuts.IsChecked);
        LooseTab.Visibility = Seen(TabLoose.IsChecked);
        LookAround();
    }

    void LookAround() => _ = TabLoose.IsChecked == true ? LookForLooseAsync() : LookForClutterAsync();

    async Task LookForLooseAsync()
    {
        ResetMove();
        if (_busy) { (NoLoose.Text, NoLoose.Visibility) = ("Icons are being moved. Press \"Look again\" in a moment.", Visibility.Visible); return; }
        if (LooseList.Items.Count == 0) (NoLoose.Text, NoLoose.Visibility) = ("Looking...", Visibility.Visible);
        await Busy(async () =>
        {
            try { ShowLoose(await _controller.FindLooseFilesAsync()); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ShowLoose([]);
                Say($"Couldn't look through the desktop: {e.Message}", true);
            }
        });
        ShowMoveButtons();
    }

    internal void ShowLoose(List<LooseFile> files)
    {
        LooseList.ItemsSource = files.Select(f => new LooseRow(f, _controller.Images.GetValueOrDefault(f.Path), ShowMoveButtons)).ToList();
        NoLoose.Text = "All tidy! No file here has been lying around that long.";
        NoLoose.Visibility = Seen(files.Count == 0);
        ShowMoveButtons();
    }

    void ShowMoveButtons()
    {
        var rows = LooseList.Items.Cast<LooseRow>().ToList();
        var count = rows.Count(r => r.Move);
        MoveFilesButton.IsEnabled = count > 0;
        if (_moveReset is null) MoveFilesButton.Content = count == 0 ? "Move files" : count == 1 ? "Move 1 file" : $"Move {count} files";
        MoveBackButton.IsEnabled = Data.Moved.Count > 0;
        TickAllButton.IsEnabled = rows.Count > 0;
        TickAllButton.Content = rows.Count > 0 && count == rows.Count ? "Tick none" : "Tick all";
    }

    void TickAll_Click(object s, RoutedEventArgs e)
    {
        var rows = LooseList.Items.Cast<LooseRow>().ToList();
        var on = !rows.All(r => r.Move);
        LooseList.ItemsSource = rows.Select(r => new LooseRow(r.File, r.Image, ShowMoveButtons) { Move = on }).ToList();
        ShowMoveButtons();
    }

    async void MoveFiles_Click(object s, RoutedEventArgs e)
    {
        var chosen = LooseList.Items.Cast<LooseRow>().Where(r => r.Move).Select(r => r.File).ToList();
        if (chosen.Count == 0) return;
        if (_moveReset is null)
        {
            MoveFilesButton.Content = $"Sure? {chosen.Count} will move";
            _moveReset = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _moveReset.Tick += (_, _) => { ResetMove(); ShowMoveButtons(); };
            _moveReset.Start();
            return;
        }
        ResetMove();
        await Busy(() => _controller.MoveFilesAsync(chosen));
        await LookForLooseAsync();
    }

    async void MoveBack_Click(object s, RoutedEventArgs e)
    {
        await Busy(_controller.MoveFilesBackAsync);
        await LookForLooseAsync();
    }

    void ResetMove()
    {
        _moveReset?.Stop();
        _moveReset = null;
    }

    void LooseDays_Changed(object s, SelectionChangedEventArgs e)
    {
        if (_filling || LooseBox.SelectedItem is not ComboBoxItem item) return;
        Data.LooseDays = int.Parse((string)item.Tag);
        _controller.Save();
        _ = LookForLooseAsync();
    }

    void ShowLooseFile_Click(object s, RoutedEventArgs e) { if ((s as FrameworkElement)?.DataContext is LooseRow row) Process.Start("explorer.exe", $"/select,\"{row.File.Path}\"")?.Dispose(); }

    // ---- Backup ----

    void BackUp_Click(object s, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "Backup|*.zip", FileName = $"Icon backup {DateTime.Now:yyyy-MM-dd}.zip" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            _controller.BackUp(dialog.FileName);
            Say("Saved everything to your backup", false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Say($"Couldn't save the backup: {error.Message}", true); }
    }

    async void Restore_Click(object s, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Backup|*.zip" };
        if (Directory.Exists(_controller.BackupFolder)) dialog.InitialDirectory = _controller.BackupFolder;
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var (data, made) = Backup.Read(dialog.FileName);
            var answer = MessageBox.Show(this, $"This backup is from {made:d MMMM yyyy, HH:mm} and has {data.Presets.Count} {(data.Presets.Count == 1 ? "preset" : "presets")} and {data.Groups.Count} of your own groups.\n\n"
                + "It replaces everything in the app. What you have now is kept in the folder \"backups\" first.\n\nAlso move your icons to where they were then?",
                Title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
            if (answer == MessageBoxResult.Cancel) return;
            await RestoreAsync(dialog.FileName, answer == MessageBoxResult.Yes);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException) { Say($"Couldn't restore: {error.Message}", true); }
    }

    internal async Task RestoreAsync(string file, bool moveIcons)
    {
        await Busy(() => _controller.RestoreAsync(file, moveIcons));
        _edits = null;
        Themes.SetMine(Data.MyColors);
        Themes.Apply(Themes.IdAt(Data, TimeOnly.FromDateTime(DateTime.Now)));
        UpdateAnimation();
        Fill();
        RegisterHotkeys();
    }

    // ---- Sharing a setup ----

    void ExportSetup_Click(object s, RoutedEventArgs e)
    {
        if (Data.Groups.Count == 0 && Data.GroupLooks.Count == 0 && Data.MyColors.Count == 0)
        {
            Say("There is nothing to share yet. Make a group or your own colours first", false);
            return;
        }
        var dialog = new SaveFileDialog { Filter = "Setup|*.json", FileName = "My icon setup.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, SetupFile.Export(Data));
            Say("Saved your groups, rules and colours", false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Say($"Couldn't export: {error.Message}", true); }
    }

    void ImportSetup_Click(object s, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Setup|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var setup = SetupFile.Read(File.ReadAllText(dialog.FileName));
            var colors = setup.Colors is { Count: > 0 } && (Data.MyColors.Count == 0 || setup.Colors.Any(c => Data.MyColors.GetValueOrDefault(c.Key) != c.Value)
                && MessageBox.Show(this, "The file also has theme colours. Replace your own colours with them?", Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
            ForgetEdits("sort");
            _controller.ImportSetup(setup, colors);
            if (colors) Themes.SetMine(Data.MyColors);
            Fill();
            Say($"Added {setup.Groups!.Count} {(setup.Groups.Count == 1 ? "group" : "groups")}{(colors ? ". Its colours are in the theme \"My colours\"" : "")}", false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { Say($"Couldn't import: {error.Message}", true); }
    }
}

/// <summary>A page on the Desktop page's list.</summary>
sealed class PageRow(IconPage page, bool shown, IReadOnlyList<Category> groups, Action<IconPage> changed, Action renamed)
{
    public IconPage Page => page;
    public string State => shown ? "on the desktop now" : "";
    public bool CanShow => !shown;
    public List<PageGroupRow> Groups { get; } = groups.Select(g => new PageGroupRow(g, page, changed)).ToList();
    public string Name
    {
        get => page.Name;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || value.Trim() == page.Name) return;
            page.Name = value.Trim();
            renamed();
        }
    }
}

/// <summary>A box with tabs on the Desktop page's list.</summary>
sealed class TabsRow(TabBox box, bool away, IReadOnlyList<Category> groups)
{
    public TabBox Box => box;
    public string State => box.Groups.Count switch { 0 => "Tick at least two groups", 1 => "Tick one more group", _ when away => "Its screen is away",
        _ => string.Join(" | ", box.Groups.Select(id => groups.FirstOrDefault(g => g.Id == id)?.Name).OfType<string>()) };
    public List<TabRow> Groups { get; } = groups.Where(g => g.Id != Category.Other).Select(g => new TabRow(g, box)).ToList();
}

sealed class TabRow(Category group, TabBox box)
{
    public TabBox Box => box;
    public string Id => group.Id;
    public string Name => group.Name;
    public Brush Color { get; } = DesktopMap.Frozen(group.Color);
    public bool Show { get; } = box.Groups.Contains(group.Id);
}

sealed class PageGroupRow(Category group, IconPage page, Action<IconPage> changed)
{
    public string Name => group.Name;
    public Brush Color { get; } = DesktopMap.Frozen(group.Color);
    public bool Show
    {
        get => page.Groups.Contains(group.Id);
        set
        {
            page.Groups.Remove(group.Id);
            if (value) page.Groups.Add(group.Id);
            changed(page);
        }
    }
}

sealed class FolderRow(FolderBox box, bool onScreen, Action changed)
{
    public FolderBox Box => box;
    public string Folder => box.Folder + (onScreen ? "" : "  ·  its screen is away");
    public int Order { get => box.NewestFirst ? 1 : 0; set { box.NewestFirst = value == 1; changed(); } }
    public string Name
    {
        get => box.Title;
        set
        {
            if (value.Trim() == box.Title) return;
            box.Name = value.Trim();  // empty goes back to the folder's own name
            changed();
        }
    }
}

/// <summary>A file on the Clean up page.</summary>
sealed class LooseRow(LooseFile file, ImageSource? image, Action changed)
{
    static readonly string Cloud = Environment.GetEnvironmentVariable("OneDrive") ?? "";
    static bool InCloud(string path) => Cloud.Length > 0 && path.StartsWith(Cloud + "\\", StringComparison.OrdinalIgnoreCase);
    bool _move = true;
    public LooseFile File => file;
    public string Name => file.Name;
    public ImageSource? Image => image;
    public string Reason => $"{file.Kind} from {file.Touched:d MMM yyyy}, goes to {file.Folder.TrimEnd('\\')}{(InCloud(file.Path) && !InCloud(file.Folder) ? " (leaves OneDrive)" : "")}";
    public bool Move { get => _move; set { _move = value; changed(); } }
}
