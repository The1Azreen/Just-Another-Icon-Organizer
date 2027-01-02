using System.Windows.Threading;
using IconOrganizer.Core;
using IconOrganizer.Shell;

namespace IconOrganizer.UI;

/// <summary>Draws a labelled box around each group on the desktop itself. Clicks go through a box; clicking its label rolls the group up and dragging it moves the group.</summary>
sealed class DesktopBoxes : IDisposable
{
    readonly Controller _controller;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly List<LayeredWindow> _frames = [], _labels = [];
    string _drawn = "";
    bool _peeking, _dragging;
    /// <summary>A rolled up group that is open for as long as the mouse is on it.</summary>
    (GroupBox Box, List<string> Keys)? _open;
    readonly DispatcherTimer _leave = new() { Interval = TimeSpan.FromMilliseconds(250) };

    public DesktopBoxes(Controller controller)
    {
        _controller = controller;
        _controller.Changed += Update;
        Themes.Changed += Update;
        _leave.Tick += (_, _) => CloseWhenLeft();
        _timer.Tick += async (_, _) => await FollowAsync();
        Update();
    }

    BoxStyle Style => _controller.Data.Boxes;

    void Update()
    {
        if (!_controller.Data.ShowBoxes) { Remove(); return; }
        _timer.Start();
        Draw(_controller.Desktop);
    }

    void Remove()
    {
        if (!_timer.IsEnabled) return;
        _timer.Stop();
        _leave.Stop();
        (_open, _dragging) = (null, false);
        DesktopLayer.Keep(this, []);
        foreach (var w in _frames.Concat(_labels)) w.Dispose();
        _frames.Clear();
        _labels.Clear();
        _drawn = "";
    }

    void Draw(DesktopSnapshot desktop)
    {
        if (_dragging) return;
        var boxes = (DesktopLayer.IconsVisible ? _controller.FindBoxes(desktop) : [])
            .Select(b => (Box: b, Rolled: b.Icons(desktop, _controller.CategoryOf).Any(_controller.IsRolled))).ToList();
        var state = $"{string.Join("|", boxes.Select(b => (b, string.Join(",", TabsOf(b.Box).Select(_controller.Data.GroupOf)))))}/{Style.OpenOnHover}/{BoxArt.State(Style)}";
        if (state == _drawn) return;
        _drawn = state;

        var open = boxes.Where(b => !b.Rolled).ToList();
        // Without its labels a box with tabs couldn't be used.
        var labelled = boxes.Where(b => b.Box.Tabs is not null || Style.Label != BoxLabel.None).ToList();
        Resize(_frames, open.Count, clickThrough: true);
        Resize(_labels, labelled.Sum(b => TabsOf(b.Box).Count), clickThrough: false);
        var used = 0;
        var wide = new Dictionary<GroupBox, int>();
        foreach (var (box, rolled) in labelled)
        {
            var windows = _labels.GetRange(used, TabsOf(box).Count);
            used += windows.Count;
            wide[box] = ShowLabels(windows, box, rolled, open.FindIndex(o => ReferenceEquals(o.Box, box)) is >= 0 and var f ? _frames[f] : null);
        }
        for (var i = 0; i < open.Count; i++)
        {
            var (box, b) = (open[i].Box, open[i].Box.Bounds);
            var foot = box.Tabs is null || wide[box] < b.W - 70 * Scale(box);
            _frames[i].Show(BoxArt.Frame(Style, _controller.Data.GroupOf(box.Category), b.W, b.H, Scale(box), foot), b.X, b.Y);
        }
        DesktopLayer.Keep(this, _frames.Concat(_labels).Select(w => w.Handle).ToList());
    }

    static IReadOnlyList<string> TabsOf(GroupBox box) => box.Tabs ?? [box.Category];

    static void Resize(List<LayeredWindow> windows, int count, bool clickThrough)
    {
        for (; windows.Count > count; windows.RemoveAt(windows.Count - 1)) windows[^1].Dispose();
        while (windows.Count < count) windows.Add(new LayeredWindow("Icon group boxes", clickThrough));
    }

    double Scale(GroupBox box) => (_controller.Setup.Screens.FirstOrDefault(s => s.Id == box.ScreenId)?.Dpi ?? 96) / 96.0;

    /// <summary>Shows the label of a box, or its tabs side by side, and returns how wide that is.</summary>
    int ShowLabels(List<LayeredWindow> windows, GroupBox box, bool rolled, LayeredWindow? frame)
    {
        var tabs = TabsOf(box);
        var b = box.Bounds;
        var edge = (int)Scale(box);
        List<System.Windows.Media.Imaging.BitmapSource> Pictures(int room) =>
            tabs.Select(t => BoxArt.Label(Style, _controller.Data.GroupOf(t), rolled, room, Scale(box), closed: t != box.Category)).ToList();
        var pictures = Pictures(b.W);
        if (tabs.Count > 1 && pictures.Sum(p => p.PixelWidth) > b.W - 2 * edge) pictures = Pictures((b.W - 2 * edge) / tabs.Count);
        int w = pictures.Sum(p => p.PixelWidth), h = pictures[0].PixelHeight;
        var left = Style.Label is BoxLabel.BottomRight or BoxLabel.TopRight ? b.Right - edge - w : b.X + edge;
        var y = Style.Label is BoxLabel.TopLeft or BoxLabel.TopRight ? b.Y + edge : b.Bottom - edge - h;
        var at = tabs.Select((_, i) => left + pictures.Take(i).Sum(p => p.PixelWidth)).ToList();
        for (var i = 0; i < tabs.Count; i++)
        {
            var (window, tab) = (windows[i], tabs[i]);
            window.Clicked = () => Click(box, tab);
            window.Dragging = (dx, dy) =>
            {
                _dragging = (dx, dy) != (0, 0);
                for (var n = 0; n < windows.Count; n++) windows[n].MoveTo(at[n] + dx, y + dy);
                frame?.MoveTo(b.X + dx, b.Y + dy);
            };
            window.Dropped = (dx, dy) => _ = DropAsync(box, new(dx, dy));
            window.Hovered = rolled && Style.OpenOnHover && tab == box.Category ? () => _ = OpenAsync(box) : null;
            window.Show(pictures[i], at[i], y);
        }
        return w;
    }

    void Click(GroupBox box, string tab)
    {
        if (tab != box.Category)
        {
            if (_open?.Box.Category == box.Category) { _open = null; _leave.Stop(); }
            _ = _controller.ShowTabAsync(tab);
            return;
        }
        // A click on a group that is only open for a moment keeps it open.
        if (_open?.Box.Category == box.Category) { _open = null; _leave.Stop(); }
        else _ = _controller.ToggleRollAsync(box);
    }

    async Task DropAsync(GroupBox box, Pt by)
    {
        try { await _controller.MoveGroupAsync(box, by); }
        finally
        {
            _dragging = false;
            _drawn = "";  // the box may have to go back to where it was
            Update();
        }
    }

    async Task OpenAsync(GroupBox box)
    {
        if (_open is not null || _dragging) return;
        _open = (box, []);
        var keys = await _controller.PeekIntoAsync(box);
        if (_open is null || keys.Count == 0) { _open = null; return; }
        _open = (box, keys);
        _leave.Start();
    }

    void CloseWhenLeft()
    {
        if (_open is not { Keys: { Count: > 0 } keys } open) return;
        // An icon that is being dragged or named must not vanish.
        if (System.Windows.Forms.Control.MouseButtons != 0 || _controller.Desktop.Renaming) return;
        if (open.Box.Bounds.Contains(Pointer.At)) return;
        _leave.Stop();
        _open = null;
        _ = _controller.RollAsync(keys);
    }

    /// <summary>Follows icons that are dragged around, which can only happen while the desktop is in front.</summary>
    async Task FollowAsync()
    {
        DesktopLayer.Restack();
        if (_peeking || !DesktopLayer.IsInFront()) return;
        _peeking = true;
        try
        {
            var desktop = await _controller.PeekAsync();
            if (_timer.IsEnabled) Draw(desktop);
        }
        catch (Exception e) { System.Diagnostics.Trace.WriteLine($"Can't follow the icons: {e.Message}"); }
        finally { _peeking = false; }
    }

    public void Dispose()
    {
        _controller.Changed -= Update;
        Themes.Changed -= Update;
        Remove();
    }
}
