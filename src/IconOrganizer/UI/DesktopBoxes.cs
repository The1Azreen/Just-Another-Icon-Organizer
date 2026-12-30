using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IconOrganizer.Core;
using IconOrganizer.Shell;

namespace IconOrganizer.UI;

/// <summary>Draws a labelled box around each group on the desktop itself. Clicks go through a box; clicking its label rolls the group up.</summary>
sealed class DesktopBoxes : IDisposable
{
    readonly Controller _controller;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly List<LayeredWindow> _frames = [], _labels = [];
    string _drawn = "";
    bool _peeking;

    public DesktopBoxes(Controller controller)
    {
        _controller = controller;
        _controller.Changed += Update;
        Themes.Changed += Update;
        _timer.Tick += async (_, _) => await FollowAsync();
        Update();
    }

    BoxStyle Style => _controller.Data.Boxes;

    void Update()
    {
        if (!_controller.Data.ShowBoxes) { Remove(); return; }
        if (!_timer.IsEnabled)
        {
            DesktopLayer.Watch(Restack);
            _timer.Start();
        }
        Draw(_controller.Desktop);
    }

    void Remove()
    {
        if (!_timer.IsEnabled) return;
        _timer.Stop();
        DesktopLayer.Unwatch();
        foreach (var w in _frames.Concat(_labels)) w.Dispose();
        _frames.Clear();
        _labels.Clear();
        _drawn = "";
    }

    void Restack() => DesktopLayer.Restack(_frames.Concat(_labels).Select(w => w.Handle).ToList());

    void Draw(DesktopSnapshot desktop)
    {
        var boxes = (DesktopLayer.IconsVisible ? _controller.FindBoxes(desktop) : [])
            .Select(b => (Box: b, Rolled: b.Icons(desktop, _controller.CategoryOf).Any(_controller.IsRolled))).ToList();
        var state = $"{string.Join("|", boxes.Select(b => (b, _controller.Data.GroupOf(b.Box.Category))))}/{Style.Fill}/{Style.Color}/{Style.Label}/{string.Join(",", Themes.Current.Colors.Values)}";
        if (state == _drawn) return;
        _drawn = state;

        var open = boxes.Where(b => !b.Rolled).ToList();
        var labelled = Style.Label == BoxLabel.None ? [] : boxes;
        Resize(_frames, open.Count, clickThrough: true);
        Resize(_labels, labelled.Count, clickThrough: false);
        for (var i = 0; i < open.Count; i++)
        {
            var b = open[i].Box.Bounds;
            _frames[i].Show(Picture(b.W, b.H, Scale(open[i].Box), (dc, w, h) => DrawFrame(dc, open[i].Box, w, h)), b.X, b.Y);
        }
        for (var i = 0; i < labelled.Count; i++) ShowLabel(_labels[i], labelled[i].Box, labelled[i].Rolled);
        Restack();
    }

    static void Resize(List<LayeredWindow> windows, int count, bool clickThrough)
    {
        for (; windows.Count > count; windows.RemoveAt(windows.Count - 1)) windows[^1].Dispose();
        while (windows.Count < count) windows.Add(new LayeredWindow("Icon group boxes", clickThrough));
    }

    double Scale(GroupBox box) => (_controller.Setup.Screens.FirstOrDefault(s => s.Id == box.ScreenId)?.Dpi ?? 96) / 96.0;

    static Brush Resource(string key) => (Brush)Application.Current.FindResource(key);

    Brush Color(GroupBox box) => Style.Color switch
    {
        "" => DesktopMap.Frozen(_controller.Data.GroupOf(box.Category).Color),
        "accent" => Resource("Pink"),
        var color => Themes.TryParse(color, out var c) ? new SolidColorBrush(c) : Brushes.White,
    };

    void DrawFrame(DrawingContext dc, GroupBox box, double w, double h)
    {
        var r = new Rect(2, 2, w - 4, h - 4);
        dc.PushOpacity(Style.Fill);
        dc.DrawRectangle(Color(box), null, r);
        dc.Pop();
        dc.DrawRectangle(null, new Pen(Color(box), 1.5), r);
    }

    void ShowLabel(LayeredWindow window, GroupBox box, bool rolled)
    {
        var scale = Scale(box);
        var font = new Typeface((FontFamily)Application.Current.FindResource("PixelBold"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var text = new FormattedText(_controller.Data.GroupOf(box.Category).Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, 12, Resource("TitleText"), scale)
            { MaxTextWidth = Math.Max(10, box.Bounds.W / scale - 28), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        int w = (int)Math.Ceiling((text.Width + 24) * scale), h = (int)Math.Ceiling((text.Height + 4) * scale), edge = (int)scale;
        var b = box.Bounds;
        var x = Style.Label is BoxLabel.BottomRight or BoxLabel.TopRight ? b.Right - edge - w : b.X + edge;
        var y = Style.Label is BoxLabel.TopLeft or BoxLabel.TopRight ? b.Y + edge : b.Bottom - edge - h;
        window.Clicked = () => _ = _controller.ToggleRollAsync(box);
        window.Show(Picture(w, h, scale, (dc, width, height) =>
        {
            dc.DrawRectangle(Resource("Title"), new Pen(Color(box), 1.5), new Rect(0.75, 0.75, width - 1.5, height - 1.5));
            var middle = height / 2;
            // Points down when open, right when rolled up.
            dc.DrawGeometry(Color(box), null, Geometry.Parse(rolled
                ? string.Create(CultureInfo.InvariantCulture, $"M7,{middle - 4} L11,{middle} L7,{middle + 4} Z")
                : string.Create(CultureInfo.InvariantCulture, $"M5,{middle - 2} L13,{middle - 2} L9,{middle + 2} Z")));
            dc.DrawText(text, new Point(18, 2));
        }), x, y);
    }

    static BitmapSource Picture(int w, int h, double scale, Action<DrawingContext, double, double> draw)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            draw(dc, w / scale, h / scale);
        }
        var picture = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        return picture;
    }

    /// <summary>Follows icons that are dragged around, which can only happen while the desktop is in front.</summary>
    async Task FollowAsync()
    {
        Restack();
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
