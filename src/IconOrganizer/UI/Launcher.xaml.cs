using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using IconOrganizer.Core;

namespace IconOrganizer.UI;

sealed record LaunchRow(LaunchItem Item, ImageSource? Image)
{
    public const string Action = "do:", Answer = "sum:";
    public bool IsOurs => Item.Key.StartsWith(Action, StringComparison.Ordinal) || Item.Key.StartsWith(Answer, StringComparison.Ordinal);
    public string Where => Item.Key.StartsWith(Action, StringComparison.Ordinal) ? "This app" : Item.Key.StartsWith(Answer, StringComparison.Ordinal) ? "Enter copies it" : Item.OnDesktop ? "" : "Start menu";
}

/// <summary>A small search window: type a name, press Enter and it opens. It also knows presets and pages, and does sums.</summary>
public partial class Launcher : Window
{
    static readonly ImageSource Own = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/JustAnotherIconOrganizer;component/Assets/app.png")) { DecodePixelWidth = 56 };
    readonly Controller _controller;
    readonly Func<string, Task> _act;
    List<LaunchItem> _items;
    int _search;
    bool _closing;

    public Launcher(Controller controller, Func<string, Task>? act = null)
    {
        InitializeComponent();
        (_controller, _act) = (controller, act ?? controller.DoAsync);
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
        var found = LaunchSearch.Find(_items.Concat(_controller.Actions.Select(a => new LaunchItem(LaunchRow.Action + a.Action, a.Name, false))), SearchBox.Text);
        if (Sum.Solve(SearchBox.Text) is { } answer) found.Insert(0, new(LaunchRow.Answer + answer, $"= {answer}", false));
        List<LaunchRow> rows = found.Select(i => new LaunchRow(i, _controller.Images.GetValueOrDefault(i.Key))).Select(r => r.IsOurs ? r with { Image = Own } : r).ToList();
        Show(rows);
        if (rows.All(r => r.IsOurs || _controller.Images.ContainsKey(r.Item.Key))) return;
        for (var i = 0; i < rows.Count; i++)
            if (!rows[i].IsOurs) rows[i] = rows[i] with { Image = await _controller.ImageOfAsync(rows[i].Item.Key) };
        if (search == _search) Show([.. rows]);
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
        if (item.Key.StartsWith(LaunchRow.Action, StringComparison.Ordinal)) { _ = _act(item.Key[LaunchRow.Action.Length..]); return; }
        if (item.Key.StartsWith(LaunchRow.Answer, StringComparison.Ordinal))
        {
            try { Clipboard.SetDataObject(item.Key[LaunchRow.Answer.Length..], true); }
            catch (System.Runtime.InteropServices.COMException e) { Trace.WriteLine($"The clipboard is in use: {e.Message}"); }
            return;
        }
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
