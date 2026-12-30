using System.Windows.Threading;
using IconOrganizer.Core;
using IconOrganizer.Shell;

namespace IconOrganizer.UI;

/// <summary>Keeps a window on the desktop for each folder box.</summary>
sealed class FolderBoxes : IDisposable
{
    readonly Controller _controller;
    readonly Dictionary<string, FolderBoxWindow> _windows = [];
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };

    public FolderBoxes(Controller controller)
    {
        _controller = controller;
        _controller.Changed += Update;
        _timer.Tick += (_, _) =>
        {
            DesktopLayer.Restack();
            foreach (var window in _windows.Values) window.LookAgain();
        };
        Update();
    }

    void Update()
    {
        // A box goes away with its screen, and with the icons when they are hidden.
        var shown = _controller.Data.IconsHidden ? [] : _controller.Data.Folders.Where(f => f.Bounds(_controller.Setup) is not null).ToList();
        foreach (var id in _windows.Keys.Where(id => shown.All(f => f.Id != id)).ToList())
        {
            _windows[id].Close();
            _windows.Remove(id);
        }
        var before = _windows.Count;
        foreach (var box in shown)
        {
            if (!_windows.TryGetValue(box.Id, out var window)) _windows[box.Id] = window = new FolderBoxWindow(_controller, box);
            window.Update();
            if (!window.IsVisible) window.Show();
        }
        DesktopLayer.Keep(this, _windows.Values.Select(w => w.Handle).ToList());
        _timer.IsEnabled = _windows.Count > 0;
    }

    public void Dispose()
    {
        _controller.Changed -= Update;
        _timer.Stop();
        DesktopLayer.Keep(this, []);
        foreach (var window in _windows.Values) window.Close();
        _windows.Clear();
    }
}
