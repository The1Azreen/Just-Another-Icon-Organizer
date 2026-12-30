using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using IconOrganizer.Core;
using IconOrganizer.Shell;

namespace IconOrganizer.UI;

/// <summary>Draws a labelled box around each group on the desktop itself. The boxes are only a picture: clicks go through them.</summary>
sealed class DesktopBoxes : IDisposable
{
    readonly Controller _controller;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly List<BoxWindow> _windows = [];
    string _setup = "";
    bool _peeking;

    public DesktopBoxes(Controller controller)
    {
        _controller = controller;
        _controller.Changed += Update;
        Themes.Changed += Redraw;
        _timer.Tick += async (_, _) => await FollowAsync();
        Update();
    }

    void Update()
    {
        if (!_controller.Data.ShowBoxes) { Remove(); return; }
        if (_setup != _controller.Setup.Key || _windows.Count == 0) Build();
        Draw(_controller.Desktop);
    }

    void Build()
    {
        Remove();
        _setup = _controller.Setup.Key;
        foreach (var screen in _controller.Setup.Screens) _windows.Add(new BoxWindow(screen));
        DesktopLayer.Watch(Restack);
        Restack();
        _timer.Start();
    }

    void Remove()
    {
        if (_windows.Count == 0) return;
        _timer.Stop();
        DesktopLayer.Unwatch();
        foreach (var w in _windows) w.Close();
        _windows.Clear();
    }

    void Restack() => DesktopLayer.Restack(_windows.Select(w => w.Handle).ToList());

    void Draw(DesktopSnapshot desktop)
    {
        var show = DesktopLayer.IconsVisible;
        var boxes = show ? GroupBoxes.Find(desktop, k => _controller.Kinds.GetValueOrDefault(k)?.Category, _controller.Data.Sort, _controller.Setup) : [];
        foreach (var w in _windows) w.Show(boxes.Where(b => b.ScreenId == w.Screen.Id).ToList());
    }

    void Redraw() { foreach (var w in _windows) w.InvalidateVisual(); }

    /// <summary>Follows icons that are dragged around, which can only happen while the desktop is in front.</summary>
    async Task FollowAsync()
    {
        Restack();
        if (_peeking || !DesktopLayer.IsInFront()) return;
        _peeking = true;
        try
        {
            var desktop = await _controller.PeekAsync();
            if (_windows.Count > 0) Draw(desktop);
        }
        catch (Exception e) { System.Diagnostics.Trace.WriteLine($"Can't follow the icons: {e.Message}"); }
        finally { _peeking = false; }
    }

    public void Dispose()
    {
        _controller.Changed -= Update;
        Themes.Changed -= Redraw;
        Remove();
    }

    sealed class BoxWindow : Window
    {
        List<GroupBox> _boxes = [];
        public Core.Screen Screen { get; }
        public nint Handle { get; }

        public BoxWindow(Core.Screen screen)
        {
            Screen = screen;
            Title = "Icon group boxes";
            (WindowStyle, ResizeMode, AllowsTransparency, Background) = (WindowStyle.None, ResizeMode.NoResize, true, Brushes.Transparent);
            (ShowInTaskbar, ShowActivated, Focusable, IsHitTestVisible) = (false, false, false, false);
            (WindowStartupLocation, Left, Top, Width, Height) = (WindowStartupLocation.Manual, 0, 0, 1, 1);
            Handle = new WindowInteropHelper(this).EnsureHandle();
            DesktopLayer.MakeGhost(Handle);
            // Moving to a screen with another scale makes WPF resize the window, so set the size again after that.
            DesktopLayer.Place(Handle, screen.Bounds);
            Show();
            DesktopLayer.Place(Handle, screen.Bounds);
        }

        public void Show(List<GroupBox> boxes)
        {
            if (boxes.SequenceEqual(_boxes)) return;
            _boxes = boxes;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var font = new Typeface((FontFamily)FindResource("PixelBold"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            foreach (var box in _boxes)
            {
                var kind = Category.Get(box.Category);
                var color = DesktopMap.Frozen(kind.Color);
                var r = new Rect((box.Bounds.X - Screen.Bounds.X) / dpi.DpiScaleX, (box.Bounds.Y - Screen.Bounds.Y) / dpi.DpiScaleY,
                    box.Bounds.W / dpi.DpiScaleX, box.Bounds.H / dpi.DpiScaleY);
                r.Inflate(-2, -2);
                dc.PushOpacity(0.12);
                dc.DrawRectangle(color, null, r);
                dc.Pop();
                dc.DrawRectangle(null, new Pen(color, 1.5), r);
                var text = new FormattedText(kind.Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, 12, (Brush)FindResource("TitleText"), dpi.PixelsPerDip)
                    { MaxTextWidth = Math.Max(10, r.Width - 10), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
                var tab = new Rect(r.X, r.Bottom - text.Height - 3, Math.Min(r.Width, text.Width + 10), text.Height + 3);
                dc.DrawRectangle((Brush)FindResource("Title"), new Pen(color, 1.5), tab);
                dc.DrawText(text, new Point(tab.X + 5, tab.Y + 1.5));
            }
        }
    }
}
