using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IconOrganizer.Core;
using IconOrganizer.Shell;
using Files = Microsoft.VisualBasic.FileIO;

namespace IconOrganizer.UI;

sealed record FileTile(string Path, string Name, DateTime Changed, BitmapSource? Image);

/// <summary>A box on the desktop with the contents of a folder.</summary>
public partial class FolderBoxWindow : Window
{
    const int MaxFiles = 120;
    readonly Controller _controller;
    readonly FolderBox _box;
    readonly DispatcherTimer _soon = new() { Interval = TimeSpan.FromMilliseconds(400) };
    FileSystemWatcher? _watcher;
    string _watched = "";
    bool _newest;
    int _reading;
    List<FileTile> _tiles = [];
    /// <summary>The mouse is moving or resizing the box: where it began, the box then, and which of the two.</summary>
    (Pt From, Box Bounds, bool Size, bool Moved)? _drag;
    Point? _pressed;

    public nint Handle { get; }

    public FolderBoxWindow(Controller controller, FolderBox box)
    {
        InitializeComponent();
        (_controller, _box) = (controller, box);
        _soon.Tick += (_, _) => { _soon.Stop(); _ = ReadAsync(); };
        Handle = new WindowInteropHelper(this).EnsureHandle();
        const int exStyle = -20, toolWindow = 0x80, noActivate = 0x8000000;
        SetWindowLongPtr(Handle, exStyle, GetWindowLongPtr(Handle, exStyle) | toolWindow | noActivate);
        var source = HwndSource.FromHwnd(Handle)!;
        source.CompositionTarget!.RenderMode = RenderMode.SoftwareOnly;  // it hardly ever changes, and this takes less memory
        source.AddHook(OnMessage);
        // On a screen with another scale, Windows suggests a new size, but the box should stay the size it was given.
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        Closed += (_, _) => { _soon.Stop(); _watcher?.Dispose(); };
    }

    static nint OnMessage(nint window, int message, nint w, nint l, ref bool handled)
    {
        const int mouseActivate = 0x21, noActivate = 3;
        if (message != mouseActivate) return 0;
        handled = true;
        return noActivate;  // take the click without coming to the front
    }

    /// <summary>Shows the box as it is in the data now.</summary>
    public void Update()
    {
        TitleText.Text = _box.Title;
        NewestItem.IsChecked = _box.NewestFirst;
        Body.Visibility = _box.RolledUp ? Visibility.Collapsed : Visibility.Visible;
        Arrow.Data = Geometry.Parse(_box.RolledUp ? "M0,0 L5,5 L0,10 Z" : "M0,0 L10,0 L5,5 Z");
        if (_drag is null) Place();
        if (_watched == _box.Folder && _newest == _box.NewestFirst) return;
        (_watched, _newest) = (_box.Folder, _box.NewestFirst);
        Watch();
        _ = ReadAsync();
    }

    void Place()
    {
        if (_box.Bounds(_controller.Setup) is not { } b) return;
        var scale = (_controller.Setup.Screens.FirstOrDefault(s => s.Id == _box.Place.ScreenId)?.Dpi ?? 96) / 96.0;
        MoveTo(_box.RolledUp ? b with { H = (int)Math.Ceiling(38 * scale) } : b);
    }

    void MoveTo(Box b)
    {
        const uint noOrder = 0x4, noActivate = 0x10;
        SetWindowPos(Handle, 0, b.X, b.Y, b.W, b.H, noOrder | noActivate);
    }

    // ---- What is in the folder ----

    void Watch()
    {
        _watcher?.Dispose();
        _watcher = null;
        try
        {
            _watcher = new FileSystemWatcher(_box.Folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite };
            void Soon() => Dispatcher.BeginInvoke(() => { _soon.Stop(); _soon.Start(); });
            _watcher.Created += (_, _) => Soon();
            _watcher.Deleted += (_, _) => Soon();
            _watcher.Renamed += (_, _) => Soon();
            _watcher.Changed += (_, _) => Soon();
            _watcher.Error += (_, _) => Dispatcher.BeginInvoke(() => { _watched = ""; _soon.Start(); });
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { _watcher?.Dispose(); _watcher = null; }
    }

    /// <summary>A folder on a drive that was away can come back without a word.</summary>
    public void LookAgain()
    {
        if (_watcher is not null || _reading > 0 || !Directory.Exists(_box.Folder)) return;
        Watch();
        _ = ReadAsync();
    }

    async Task ReadAsync()
    {
        _reading++;
        try
        {
            var (folder, newest, old) = (_box.Folder, _box.NewestFirst, _tiles);
            var (tiles, count) = await Task.Run(() => Read(folder, newest));
            if (folder != _box.Folder || newest != _box.NewestFirst) return;
            // Pictures that are known already stay, so nothing flickers.
            var known = old.Where(t => t.Image is not null).ToDictionary(t => (t.Path, t.Changed), t => t.Image);
            Show(tiles.Select(t => t with { Image = known.GetValueOrDefault((t.Path, t.Changed)) }).ToList());
            CountText.Text = count > MaxFiles ? $"{MaxFiles} of {count}" : count.ToString();
            Note.Text = count == 0 ? "This folder is empty. Drop something here." : "";
            foreach (var some in _tiles.Where(t => t.Image is null).Chunk(20).ToList())
            {
                var images = new Dictionary<string, BitmapSource?>();
                foreach (var tile in some) images[tile.Path] = await _controller.ReadImageAsync(tile.Path);
                Show(_tiles.Select(t => images.TryGetValue(t.Path, out var image) ? t with { Image = image } : t).ToList());
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        {
            Show([]);
            (CountText.Text, Note.Text) = ("", e is DirectoryNotFoundException ? $"Can't find {_box.Folder}" : $"Can't open {_box.Folder}");
            _watcher?.Dispose();
            _watcher = null;
        }
        finally { _reading--; }
    }

    void Show(List<FileTile> tiles)
    {
        var selected = (Tiles.SelectedItem as FileTile)?.Path;
        Tiles.ItemsSource = _tiles = tiles;
        if (selected is not null) Tiles.SelectedItem = tiles.FirstOrDefault(t => t.Path == selected);
    }

    static (List<FileTile> Tiles, int Count) Read(string folder, bool newest)
    {
        var all = new DirectoryInfo(folder).EnumerateFileSystemInfos().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0).ToList();
        var ordered = newest ? all.OrderByDescending(f => f.LastWriteTimeUtc) : all.OrderByDescending(f => f is DirectoryInfo).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase);
        return (ordered.Take(MaxFiles).Select(f => new FileTile(f.FullName, f.Extension.ToLowerInvariant() is ".lnk" or ".url" ? System.IO.Path.GetFileNameWithoutExtension(f.Name) : f.Name, f.LastWriteTimeUtc, null)).ToList(), all.Count);
    }

    // ---- Opening ----

    static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { }  // the user said no to the admin question
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            MessageBox.Show($"Couldn't open {System.IO.Path.GetFileName(path)}: {e.Message}", "Just Another Icon Organizer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    static FileTile? TileAt(object source) => source is DependencyObject d && ItemsControl.ContainerFromElement(null, d) is ListBoxItem { DataContext: FileTile tile } ? tile : null;

    void Tiles_DoubleClick(object s, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Left && TileAt(e.OriginalSource) is { } tile) { _pressed = null; Open(tile.Path); } }
    void OpenFile_Click(object s, RoutedEventArgs e) { if (Tiles.SelectedItem is FileTile tile) Open(tile.Path); }
    void ShowFile_Click(object s, RoutedEventArgs e) { if (Tiles.SelectedItem is FileTile tile) Process.Start("explorer.exe", $"/select,\"{tile.Path}\"")?.Dispose(); }
    void OpenFolder_Click(object s, RoutedEventArgs e) => Open(_box.Folder);

    /// <summary>A menu only closes by a click elsewhere when its window is in front.</summary>
    void Menu_Opened(object s, RoutedEventArgs e) => SetForegroundWindow(Handle);

    void Newest_Click(object s, RoutedEventArgs e) => Change(() => _box.NewestFirst = NewestItem.IsChecked);
    void Remove_Click(object s, RoutedEventArgs e) => _controller.RemoveFolder(_box);

    void Change(Action change)
    {
        change();
        _controller.Save();
        _controller.NotifyChanged();
    }

    // ---- Moving and resizing ----

    void Head_Down(object s, MouseButtonEventArgs e) => StartDrag((UIElement)s, size: false, e);
    void Grip_Down(object s, MouseButtonEventArgs e) => StartDrag((UIElement)s, size: true, e);

    void StartDrag(UIElement part, bool size, MouseButtonEventArgs e)
    {
        var at = Pointer.At;
        if (_box.Bounds(_controller.Setup) is not { } bounds || !part.CaptureMouse()) return;
        _drag = (at, bounds, size, false);
        e.Handled = true;
    }

    void Head_Move(object s, MouseEventArgs e)
    {
        if (_drag is not { } drag) return;
        var at = Pointer.At;
        int dx = at.X - drag.From.X, dy = at.Y - drag.From.Y;
        if (!drag.Moved && Math.Abs(dx) < 6 && Math.Abs(dy) < 6) return;
        _drag = drag with { Moved = true };
        MoveTo(Dragged(drag.Bounds, drag.Size, dx, dy, _box.RolledUp ? (int)ActualHeightInPixels : null));
    }

    double ActualHeightInPixels => ActualHeight * VisualTreeHelper.GetDpi(this).DpiScaleY;

    static Box Dragged(Box b, bool size, int dx, int dy, int? height = null) =>
        size ? b with { W = Math.Max(200, b.W + dx), H = Math.Max(120, b.H + dy) } : b with { X = b.X + dx, Y = b.Y + dy, H = height ?? b.H };

    void Head_Up(object s, MouseButtonEventArgs e)
    {
        if (_drag is not { } drag) return;
        var at = Pointer.At;
        _drag = null;  // before the capture ends, because losing it otherwise means the drag was called off
        ((UIElement)s).ReleaseMouseCapture();
        if (drag.Moved) Change(() => _box.MoveTo(Dragged(drag.Bounds, drag.Size, at.X - drag.From.X, at.Y - drag.From.Y), _controller.Setup));
        else if (!drag.Size) Change(() => _box.RolledUp = !_box.RolledUp);
    }

    void Head_Lost(object s, MouseEventArgs e)
    {
        if (_drag is null) return;
        _drag = null;
        Place();
    }

    // ---- Dragging files in and out ----

    void Tiles_Down(object s, MouseButtonEventArgs e) => _pressed = TileAt(e.OriginalSource) is null ? null : e.GetPosition(this);

    void Tiles_Move(object s, MouseEventArgs e)
    {
        if (_pressed is not { } from || e.LeftButton != MouseButtonState.Pressed || Tiles.SelectedItem is not FileTile tile) return;
        var by = e.GetPosition(this) - from;
        if (Math.Abs(by.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(by.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _pressed = null;
        DragDrop.DoDragDrop(Tiles, new DataObject(DataFormats.FileDrop, new[] { tile.Path }), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
    }

    /// <summary>Like Explorer: moves on the same drive and copies to another, unless Ctrl or Shift says otherwise.</summary>
    internal static DragDropEffects EffectOf(IReadOnlyList<string> files, string folder, DragDropKeyStates keys, DragDropEffects allowed)
    {
        if (!files.Any(f => CanGoInto(f, folder))) return DragDropEffects.None;
        var copy = keys.HasFlag(DragDropKeyStates.ControlKey) || !keys.HasFlag(DragDropKeyStates.ShiftKey)
            && !string.Equals(System.IO.Path.GetPathRoot(files[0]), System.IO.Path.GetPathRoot(folder), StringComparison.OrdinalIgnoreCase);
        var effect = copy ? DragDropEffects.Copy : DragDropEffects.Move;
        return allowed.HasFlag(effect) ? effect : allowed.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    /// <summary>Not something that is in the folder already, and not the folder itself or one it is in.</summary>
    static bool CanGoInto(string file, string folder) =>
        !string.Equals(System.IO.Path.GetDirectoryName(file), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
        && !(folder.TrimEnd('\\') + "\\").StartsWith(file.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    static string[] FilesOf(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files ? files : [];

    void Window_DragOver(object s, DragEventArgs e)
    {
        e.Effects = EffectOf(FilesOf(e), _box.Folder, e.KeyStates, e.AllowedEffects);
        e.Handled = true;
    }

    void Window_Drop(object s, DragEventArgs e)
    {
        var (files, folder) = (FilesOf(e), _box.Folder);
        var effect = EffectOf(files, folder, e.KeyStates, e.AllowedEffects);
        // The files are moved here, so the program they came from has nothing left to delete.
        e.Effects = effect == DragDropEffects.Copy ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        if (effect == DragDropEffects.None || !Directory.Exists(folder)) return;
        // Windows' own dialogs ask what to do with names that are taken, and they need a thread of their own kind.
        var thread = new Thread(() =>
        {
            try { foreach (var file in files.Where(f => CanGoInto(f, folder))) Take(file, System.IO.Path.Combine(folder, System.IO.Path.GetFileName(file.TrimEnd('\\'))), effect == DragDropEffects.Copy); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException) { Trace.WriteLine(error.Message); }  // Windows has already told the user
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    static void Take(string from, string to, bool copy)
    {
        const Files.UIOption ask = Files.UIOption.AllDialogs;
        const Files.UICancelOption stop = Files.UICancelOption.ThrowException;
        if (Directory.Exists(from)) { if (copy) Files.FileSystem.CopyDirectory(from, to, ask, stop); else Files.FileSystem.MoveDirectory(from, to, ask, stop); }
        else if (copy) Files.FileSystem.CopyFile(from, to, ask, stop);
        else Files.FileSystem.MoveFile(from, to, ask, stop);
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern nint SetWindowLongPtr(nint window, int index, nint value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
}
