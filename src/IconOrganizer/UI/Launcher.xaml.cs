using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using IconOrganizer.Core;

namespace IconOrganizer.UI;

sealed record LaunchRow(LaunchItem Item, ImageSource? Image)
{
    public string Where => Item.OnDesktop ? "" : "Start menu";
}

/// <summary>A small search window: type a name, press Enter and it opens.</summary>
public partial class Launcher : Window
{
    readonly Controller _controller;
    List<LaunchItem> _items;
    int _search;
    bool _closing;

    public Launcher(Controller controller)
    {
        InitializeComponent();
        _controller = controller;
        _items = controller.Desktop.Icons.Select(i => new LaunchItem(i.Key, i.Name, true)).ToList();
        Left = SystemParameters.WorkArea.Left + (SystemParameters.WorkArea.Width - Width) / 2;
        Top = SystemParameters.WorkArea.Top + SystemParameters.WorkArea.Height * 0.2;
        Deactivated += (_, _) => Leave();
        Loaded += async (_, _) =>
        {
            Activate();
            Keyboard.Focus(SearchBox);
            await ShowResultsAsync();
            try { _items = await _controller.ReadLaunchItemsAsync(); }
            catch (Exception e) { Trace.WriteLine($"Can't read the Start menu: {e.Message}"); }
            await ShowResultsAsync();
        };
    }

    async void Search_Changed(object s, TextChangedEventArgs e) => await ShowResultsAsync();

    async Task ShowResultsAsync()
    {
        var search = ++_search;
        var found = LaunchSearch.Find(_items, SearchBox.Text);
        Show(found.Select(i => new LaunchRow(i, _controller.Images.GetValueOrDefault(i.Key))).ToList());
        if (found.All(i => _controller.Images.ContainsKey(i.Key))) return;
        var rows = new List<LaunchRow>();
        foreach (var item in found) rows.Add(new(item, await _controller.ImageOfAsync(item.Key)));
        if (search == _search) Show(rows);
    }

    void Show(List<LaunchRow> rows)
    {
        var at = Math.Max(0, Results.SelectedIndex);
        Results.ItemsSource = rows;
        Results.SelectedIndex = Math.Min(at, rows.Count - 1);
        Nothing.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void Window_KeyDown(object s, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: Leave(); break;
            case Key.Enter: Launch(); break;
            case Key.Down when Results.Items.Count > 0: Results.SelectedIndex = (Results.SelectedIndex + 1) % Results.Items.Count; break;
            case Key.Up when Results.Items.Count > 0: Results.SelectedIndex = (Results.SelectedIndex + Results.Items.Count - 1) % Results.Items.Count; break;
            default: return;
        }
        e.Handled = true;
    }

    void Results_Click(object s, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(Results, (DependencyObject)e.OriginalSource) is ListBoxItem) Launch();
    }

    void Launch()
    {
        if (Results.SelectedItem is not LaunchRow { Item: var item }) return;
        Leave();
        try
        {
            // Things such as the Recycle Bin have an id instead of a path.
            Process.Start(item.Key.StartsWith("::", StringComparison.Ordinal) ? new ProcessStartInfo("explorer.exe", "shell:" + item.Key)
                : new ProcessStartInfo(item.Key) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { }  // the user said no to the admin question
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            MessageBox.Show($"Couldn't open {item.Name}: {e.Message}", "Just Another Icon Organizer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    void Leave()
    {
        if (!_closing) Close();
    }

    /// <summary>A window that closes also loses the focus, which must not close it a second time.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _closing = true;
        base.OnClosing(e);
    }
}
