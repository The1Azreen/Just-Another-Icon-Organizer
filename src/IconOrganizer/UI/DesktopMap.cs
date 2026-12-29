using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using IconOrganizer.Core;

namespace IconOrganizer.UI;

public sealed record MapIcon(string Name, Pt Pos, ImageSource? Image, Brush? Color, string Note);

/// <summary>A small picture of all screens with every icon on it.</summary>
public sealed class DesktopMap : FrameworkElement
{
    static readonly Brush Back = Frozen("#0D0820"), Bar = Frozen("#FF6FF2"), Label = Frozen("#6DE0F6");
    static readonly Pen Frame = FrozenPen("#F7C948", 2);

    DisplaySetup _setup = new();
    IReadOnlyList<MapIcon> _icons = [];
    int _iconSize = 48;
    readonly ToolTip _tip = new() { Placement = System.Windows.Controls.Primitives.PlacementMode.Relative };

    public DesktopMap()
    {
        ClipToBounds = true;
        _tip.PlacementTarget = this;
        MouseLeave += (_, _) => _tip.IsOpen = false;
    }

    public void Show(DisplaySetup setup, IReadOnlyList<MapIcon> icons, int iconSize)
    {
        (_setup, _icons, _iconSize) = (setup, icons, iconSize);
        InvalidateVisual();
    }

    (double Scale, double X, double Y) View()
    {
        var s = _setup.Screens;
        double left = s.Min(b => b.Bounds.X), top = s.Min(b => b.Bounds.Y);
        double w = s.Max(b => b.Bounds.Right) - left, h = s.Max(b => b.Bounds.Bottom) - top;
        const double label = 22;
        var scale = Math.Max(0.001, Math.Min((ActualWidth - 4) / w, (ActualHeight - 4 - label) / h));
        return (scale, (ActualWidth - w * scale) / 2 - left * scale, label + 2 + (ActualHeight - 4 - label - h * scale) / 2 - top * scale);
    }

    Rect IconRect(MapIcon icon, (double Scale, double X, double Y) v)
    {
        var size = _iconSize * (_setup.ScreenAt(icon.Pos)?.Dpi ?? 96) / 96.0 * v.Scale;
        return new Rect(icon.Pos.X * v.Scale + v.X, icon.Pos.Y * v.Scale + v.Y, size, size);
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (_setup.Screens.Count == 0 || ActualWidth < 20 || ActualHeight < 40) return;
        var v = View();
        var font = new Typeface((FontFamily)FindResource("Pixel"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        foreach (var s in _setup.Screens)
        {
            var r = new Rect(s.Bounds.X * v.Scale + v.X, s.Bounds.Y * v.Scale + v.Y, s.Bounds.W * v.Scale, s.Bounds.H * v.Scale);
            r.Inflate(-2, -2);
            dc.DrawRectangle(Back, Frame, r);
            var barHeight = (s.Bounds.Bottom - s.Work.Bottom) * v.Scale;
            if (barHeight > 1) dc.DrawRectangle(Bar, null, new Rect(r.X + 1, r.Bottom - 1 - barHeight, r.Width - 2, barHeight));
            var text = new FormattedText($"{s.Name}{(s.Primary ? " (main)" : "")}", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                font, 15, Label, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = Math.Max(10, r.Width), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            dc.DrawText(text, new Point(r.X, r.Y - 20));
        }
        foreach (var icon in _icons)
        {
            var r = IconRect(icon, v);
            if (icon.Color is not null)
            {
                var back = r;
                back.Inflate(r.Width * 0.12, r.Width * 0.12);
                dc.DrawRectangle(icon.Color, null, back);
            }
            if (icon.Image is not null) dc.DrawImage(icon.Image, r);
            else if (icon.Color is null) dc.DrawRectangle(Label, null, r);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_setup.Screens.Count == 0) return;
        var p = e.GetPosition(this);
        var v = View();
        var hit = _icons.FirstOrDefault(i => { var r = IconRect(i, v); r.Inflate(3, 3); return r.Contains(p); });
        _tip.IsOpen = hit is not null;
        if (hit is null) return;
        _tip.Content = hit.Note.Length > 0 ? $"{hit.Name}\n{hit.Note}" : hit.Name;
        _tip.HorizontalOffset = p.X + 14;
        _tip.VerticalOffset = p.Y + 18;
    }

    public static Brush Frozen(string color)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        b.Freeze();
        return b;
    }

    static Pen FrozenPen(string color, double width)
    {
        var p = new Pen(Frozen(color), width);
        p.Freeze();
        return p;
    }
}
