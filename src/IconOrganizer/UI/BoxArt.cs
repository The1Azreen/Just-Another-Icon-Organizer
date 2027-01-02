using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IconOrganizer.Core;

namespace IconOrganizer.UI;

/// <summary>Draws the boxes around groups: as small windows of the current theme, or as plain coloured rectangles.</summary>
static class BoxArt
{
    static Brush Resource(string key) => (Brush)Application.Current.FindResource(key);

    static Brush PlainColor(BoxStyle style, Category group) => style.Color switch
    {
        "" => DesktopMap.Frozen(group.Color),
        "accent" => Resource("Pink"),
        var color => Themes.TryParse(color, out var c) ? new SolidColorBrush(c) : Brushes.White,
    };

    /// <summary>Everything the pictures depend on besides the groups.</summary>
    public static string State(BoxStyle style) =>
        $"{style.Look}/{style.Fill}/{style.Color}/{style.Label}/{Themes.Current.Id}/{string.Join(",", Themes.Current.Sky.Concat(Themes.Current.Marks).Concat(Themes.Current.Colors.Values))}";

    public static BitmapSource Frame(BoxStyle style, Category group, int w, int h, double scale, bool foot = true) => Picture(w, h, scale, (dc, width, height) =>
    {
        if (style.Look == BoxLook.Theme) ThemeFrame(dc, style, width, height, foot);
        else PlainFrame(dc, style, PlainColor(style, group), width, height);
    });

    static void PlainFrame(DrawingContext dc, BoxStyle style, Brush color, double w, double h)
    {
        var r = new Rect(2, 2, w - 4, h - 4);
        dc.PushOpacity(style.Fill);
        dc.DrawRectangle(color, null, r);
        dc.Pop();
        dc.DrawRectangle(null, new Pen(color, 1.5), r);
    }

    /// <summary>The frame of the app's own panels, thin enough to stay clear of the icons, over the theme's backdrop.</summary>
    static void ThemeFrame(DrawingContext dc, BoxStyle style, double w, double h, bool foot)
    {
        if (w < 12 || h < 12) return;
        var inside = new Rect(4, 4, w - 8, h - 8);
        if (style.Fill > 0)
        {
            // The box lies over the icons, so all of this has to stay see-through.
            dc.PushOpacity(style.Fill);
            dc.DrawRectangle(NightSky.Sky(Themes.Current), null, inside);
            dc.Pop();
            // Lines and stars may be clearer than patterns that cover the icons.
            dc.PushOpacity(Themes.Current.Backdrop is Backdrop.Grid or Backdrop.Stars ? Math.Min(0.7, style.Fill * 2) : style.Fill * 0.8);
            foreach (var tile in NightSky.Tiles(Themes.Current)) dc.DrawRectangle(NightSky.Fill(tile), null, inside);
            dc.Pop();
        }
        dc.DrawRectangle(null, new Pen(Resource("Panel"), 2.5), new Rect(2.5, 2.5, w - 5, h - 5));
        dc.DrawRectangle(null, new Pen(Resource("Frame"), 1.5), new Rect(0.75, 0.75, w - 1.5, h - 1.5));
        dc.DrawRectangle(null, new Pen(Resource("Frame"), 1), new Rect(4, 4, w - 8, h - 8));

        // The little bar and squares at the foot of every panel, on the side the label isn't.
        if (!foot || w < 180) return;
        const double wide = 50;
        double x = style.Label == BoxLabel.BottomRight ? 4 : w - 4 - wide - 4, y = h - 13;
        dc.DrawRectangle(Resource("Panel"), new Pen(Resource("Frame"), 1), new Rect(x, y, wide + 4, 9));
        dc.DrawRectangle(Resource("Indigo"), null, new Rect(x + 3, y + 3, 24, 3));
        for (var i = 0; i < 3; i++) dc.DrawRectangle(null, new Pen(Resource("Indigo"), 1), new Rect(x + 30.5 + i * 7, y + 2.5, 4, 4));
    }

    /// <param name="closed">A tab that isn't open: in the colours of a panel instead of a title, and without the arrow.</param>
    public static BitmapSource Label(BoxStyle style, Category group, bool rolled, int maxWidth, double scale, bool closed = false)
    {
        var themed = style.Look == BoxLook.Theme;
        var ink = Resource(closed ? "Strong" : "TitleText");
        // The theme's label has a square with the group's colour between the arrow and the name.
        var arrow = closed ? 0 : 14;
        double left = (themed ? 18 : 4) + (closed ? 4 : arrow), right = themed ? 8 : 6, over = themed ? 3 : 2;
        var font = new Typeface((FontFamily)Application.Current.FindResource("PixelBold"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var text = new FormattedText(group.Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, 12, ink, scale)
            { MaxTextWidth = Math.Max(10, maxWidth / scale - left - right - 4), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        int w = (int)Math.Ceiling((text.Width + left + right) * scale), h = (int)Math.Ceiling((text.Height + 2 * over) * scale);
        return Picture(w, h, scale, (dc, width, height) =>
        {
            var color = themed ? ink : PlainColor(style, group);
            dc.DrawRectangle(Resource(closed ? "Panel" : "Title"), new Pen(themed ? Resource("Frame") : color, 1.5), new Rect(0.75, 0.75, width - 1.5, height - 1.5));
            var middle = height / 2;
            // Points down when open, right when rolled up.
            if (closed) dc.PushOpacity(0.65);
            else dc.DrawGeometry(color, null, Geometry.Parse(rolled
                ? string.Create(CultureInfo.InvariantCulture, $"M7,{middle - 4} L11,{middle} L7,{middle + 4} Z")
                : string.Create(CultureInfo.InvariantCulture, $"M5,{middle - 2} L13,{middle - 2} L9,{middle + 2} Z")));
            if (themed) dc.DrawRectangle(DesktopMap.Frozen(Themes.Mix(group.Color, Themes.Current.Colors[closed ? "Strong" : "TitleText"], 0.25)), null, new Rect(closed ? 8 : 18, middle - 4.5, 9, 9));
            dc.DrawText(text, new Point(left, over));
            if (closed) dc.Pop();
        });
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
}
