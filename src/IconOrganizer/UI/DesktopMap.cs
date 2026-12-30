using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using IconOrganizer.Core;

namespace IconOrganizer.UI;

public sealed record MapIcon(string Key, string Name, Pt Pos, ImageSource? Image, Brush? Color, string Note, bool Pinned = false);

/// <summary>A part of a screen that belongs to one group.</summary>
public sealed record MapArea(string Name, Box Bounds, Brush Color);

/// <summary>A small picture of all screens with every icon on it. Icons can be dragged and areas drawn when that is turned on.</summary>
public sealed class DesktopMap : FrameworkElement
{
    DisplaySetup _setup = new();
    IReadOnlyList<MapIcon> _icons = [];
    IReadOnlyList<MapArea> _areas = [];
    int _iconSize = 48;
    readonly ToolTip _tip = new() { Placement = System.Windows.Controls.Primitives.PlacementMode.Relative };
    string? _dragged;
    bool _pressed, _moved, _drawing;
    Point _from, _to;
    string _find = "";

    /// <summary>An icon was dropped on a point of a screen.</summary>
    public event Action<string, Pt>? IconDropped;
    /// <summary>A rectangle was drawn between two points of one screen.</summary>
    public event Action<Pt, Pt>? AreaDrawn;

    /// <summary>An icon was clicked with the right button.</summary>
    public event Action<string>? PinToggled;

    public bool CanDrag { get; set; }

    /// <summary>The next drag draws an area instead of moving an icon.</summary>
    public bool Drawing
    {
        get => _drawing;
        set { _drawing = value; Cursor = value ? Cursors.Cross : null; }
    }

    /// <summary>Icons with this in their name stand out; the rest fade.</summary>
    public string Find
    {
        get => _find;
        set { _find = value; InvalidateVisual(); }
    }

    public DesktopMap()
    {
        ClipToBounds = true;
        _tip.PlacementTarget = this;
        MouseLeave += (_, _) => _tip.IsOpen = false;
        LostMouseCapture += (_, _) => StopDrag();
        Themes.Changed += InvalidateVisual;
    }

    public void Show(DisplaySetup setup, IReadOnlyList<MapIcon> icons, int iconSize, IReadOnlyList<MapArea>? areas = null)
    {
        (_setup, _icons, _iconSize, _areas) = (setup, icons, iconSize, areas ?? []);
        InvalidateVisual();
    }

    public static bool Matches(string name, string find) => name.Contains(find, StringComparison.CurrentCultureIgnoreCase);

    (double Scale, double X, double Y) View()
    {
        var s = _setup.Screens;
        double left = s.Min(b => b.Bounds.X), top = s.Min(b => b.Bounds.Y);
        double w = s.Max(b => b.Bounds.Right) - left, h = s.Max(b => b.Bounds.Bottom) - top;
        const double label = 22;
        var scale = Math.Max(0.001, Math.Min((ActualWidth - 4) / w, (ActualHeight - 4 - label) / h));
        return (scale, (ActualWidth - w * scale) / 2 - left * scale, label + 2 + (ActualHeight - 4 - label - h * scale) / 2 - top * scale);
    }

    static Rect ToMap(Box b, (double Scale, double X, double Y) v) => new(b.X * v.Scale + v.X, b.Y * v.Scale + v.Y, b.W * v.Scale, b.H * v.Scale);

    /// <summary>The point on the desktop, kept inside the nearest screen.</summary>
    Pt ToScreen(Point p, Screen? within = null)
    {
        var v = View();
        var at = new Pt((int)Math.Floor((p.X - v.X) / v.Scale), (int)Math.Floor((p.Y - v.Y) / v.Scale));
        var b = (within ?? _setup.ScreenAt(at)!).Bounds;
        return new(Math.Clamp(at.X, b.X, b.Right - 1), Math.Clamp(at.Y, b.Y, b.Bottom - 1));
    }

    Rect IconRect(MapIcon icon, (double Scale, double X, double Y) v)
    {
        var size = _iconSize * (_setup.ScreenAt(icon.Pos)?.Dpi ?? 96) / 96.0 * v.Scale;
        var r = new Rect(icon.Pos.X * v.Scale + v.X, icon.Pos.Y * v.Scale + v.Y, size, size);
        if (_moved && icon.Key == _dragged) r.Offset(_to - _from);
        return r;
    }

    MapIcon? HitTest(Point p)
    {
        var v = View();
        return _icons.FirstOrDefault(i => { var r = IconRect(i, v); r.Inflate(3, 3); return r.Contains(p); });
    }

    Brush Theme(string key) => (Brush)FindResource(key);

    FormattedText Text(string text, Brush color, double width) => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface((FontFamily)FindResource("Pixel"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 15, color, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        { MaxTextWidth = Math.Max(10, width), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (_setup.Screens.Count == 0 || ActualWidth < 20 || ActualHeight < 40) return;
        var v = View();
        var frame = new Pen(Theme("Frame"), 2);
        foreach (var s in _setup.Screens)
        {
            var r = ToMap(s.Bounds, v);
            r.Inflate(-2, -2);
            dc.DrawRectangle(Theme("MapBack"), frame, r);
            var barHeight = (s.Bounds.Bottom - s.Work.Bottom) * v.Scale;
            if (barHeight > 1) dc.DrawRectangle(Theme("Pink"), null, new Rect(r.X + 1, r.Bottom - 1 - barHeight, r.Width - 2, barHeight));
            dc.DrawText(Text($"{s.Name}{(s.Primary ? " (main)" : "")}", Theme("Teal"), r.Width), new Point(r.X, r.Y - 20));
        }

        foreach (var area in _areas)
        {
            var r = ToMap(area.Bounds, v);
            r.Inflate(-1, -1);
            dc.PushOpacity(0.22);
            dc.DrawRectangle(area.Color, null, r);
            dc.Pop();
            dc.DrawRectangle(null, new Pen(area.Color, 2) { DashStyle = new DashStyle([3, 2], 0) }, r);
        }

        var searching = _find.Length > 0;
        foreach (var icon in _icons.OrderBy(i => searching && Matches(i.Name, _find)).ThenBy(i => _moved && i.Key == _dragged))
        {
            var r = IconRect(icon, v);
            var found = searching && Matches(icon.Name, _find);
            dc.PushOpacity(searching && !found ? 0.18 : 1);
            if (icon.Color is not null)
            {
                var back = r;
                back.Inflate(r.Width * 0.12, r.Width * 0.12);
                dc.DrawRectangle(icon.Color, null, back);
            }
            if (icon.Image is not null) dc.DrawImage(icon.Image, r);
            else if (icon.Color is null) dc.DrawRectangle(Theme("Teal"), null, r);
            if (icon.Pinned)
            {
                dc.PushTransform(new TranslateTransform(Math.Round(r.Right - 2), Math.Round(r.Top - 7)));
                dc.DrawRectangle(Theme("MapBack"), null, new Rect(0, 0, 10, 12));
                dc.DrawGeometry(Theme("Strong"), null, PinShape);
                dc.Pop();
            }
            if (found)
            {
                var ring = r;
                ring.Inflate(5, 5);
                dc.DrawRectangle(null, new Pen(Theme("Strong"), 5), ring);
                dc.DrawRectangle(null, new Pen(Theme("Pink"), 3), ring);
            }
            dc.Pop();
        }

        if (Drawing && _moved) dc.DrawRectangle(null, new Pen(Theme("Strong"), 2) { DashStyle = DashStyles.Dash }, new Rect(_from, _to));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Press(e.GetPosition(this))) CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_setup.Screens.Count == 0) return;
        var p = e.GetPosition(this);
        if (_pressed) { DragTo(p); return; }
        var hit = HitTest(p);
        if (!Drawing) Cursor = CanDrag && hit is not null ? Cursors.Hand : null;
        _tip.IsOpen = hit is not null && !Drawing;
        if (hit is null) return;
        _tip.Content = string.Join("\n", new[] { hit.Name, hit.Note, hit.Pinned ? "Pinned" : "" }.Where(t => t.Length > 0));
        _tip.HorizontalOffset = p.X + 14;
        _tip.VerticalOffset = p.Y + 18;
    }

    static readonly Geometry PinShape = Geometry.Parse("M3,1 H7 V3 H6 V5 H8 V7 H6 V11 H4 V7 H2 V5 H4 V3 H3 Z");

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        if (CanDrag && !Drawing && !_pressed && _setup.Screens.Count > 0 && HitTest(e.GetPosition(this)) is { } hit) PinToggled?.Invoke(hit.Key);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_pressed) Release(e.GetPosition(this));
    }

    /// <summary>Starts a drag; false when there is nothing to drag at that point.</summary>
    internal bool Press(Point p)
    {
        if (_setup.Screens.Count == 0) return false;
        var hit = Drawing || !CanDrag ? null : HitTest(p);
        if (hit is null && !Drawing) return false;
        (_pressed, _moved, _dragged) = (true, false, hit?.Key);
        _from = _to = p;
        _tip.IsOpen = false;
        return true;
    }

    internal void DragTo(Point p)
    {
        _to = p;
        _moved |= (_to - _from).Length > 4;
        if (_moved) InvalidateVisual();
    }

    internal void Release(Point p)
    {
        DragTo(p);
        var (dragged, moved, from) = (_dragged, _moved, _from);
        StopDrag();
        ReleaseMouseCapture();
        if (!moved) return;
        if (Drawing)
        {
            var a = ToScreen(from);
            AreaDrawn?.Invoke(a, ToScreen(p, _setup.ScreenAt(a)));
        }
        else if (dragged is not null) IconDropped?.Invoke(dragged, ToScreen(p));
    }

    /// <summary>Where a point of the desktop is on the map.</summary>
    internal Point ToMap(Pt p)
    {
        var v = View();
        return new(p.X * v.Scale + v.X, p.Y * v.Scale + v.Y);
    }

    void StopDrag()
    {
        (_pressed, _dragged, _moved) = (false, null, false);
        InvalidateVisual();
    }

    public static Brush Frozen(string color)
    {
        var b = new SolidColorBrush(Themes.Parse(color));
        b.Freeze();
        return b;
    }
}
