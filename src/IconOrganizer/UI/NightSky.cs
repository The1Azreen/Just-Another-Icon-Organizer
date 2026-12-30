using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IconOrganizer.UI;

/// <summary>What is behind the window's panels: the site's scrolling night sky, or the backdrop of another theme.</summary>
public sealed class NightSky : Grid
{
    // Position in the tile, radius, tile size, and how many tiles a layer moves in 40 seconds.
    static readonly (double X, double Y, double R, double W, double H, int Tiles)[] Layers =
        [(23, 41, 1.2, 211, 197, 1), (131, 87, 1.2, 263, 229, 1), (77, 163, 1.2, 241, 251, 2), (181, 19, 1.4, 307, 283, 1), (41, 121, 1.0, 173, 191, 2)];
    readonly List<(TranslateTransform Move, double Distance)> _moves = [];
    bool _on;

    public NightSky()
    {
        IsHitTestVisible = false;
        Build();
        Themes.Changed += Build;
    }

    void Build()
    {
        Children.Clear();
        _moves.Clear();
        var theme = Themes.Current;
        Background = Sky(theme);
        foreach (var tile in Tiles(theme))
        {
            var move = tile.Moves > 0 ? new TranslateTransform() : null;
            if (move is not null) _moves.Add((move, tile.H * tile.Moves));
            Children.Add(new System.Windows.Shapes.Rectangle { Fill = Fill(tile, move) });
        }
        Animate(_on);
    }

    /// <summary>A drawing that repeats, and how many times its height it moves in 40 seconds.</summary>
    internal readonly record struct Tile(double W, double H, Drawing Drawing, int Moves = 0);

    internal static Brush Sky(Theme theme)
    {
        var sky = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        for (var i = 0; i < theme.Sky.Length; i++) sky.GradientStops.Add(new(Themes.Parse(theme.Sky[i]), (double)i / (theme.Sky.Length - 1)));
        return sky;
    }

    /// <summary>What a theme has in front of its sky.</summary>
    internal static IEnumerable<Tile> Tiles(Theme theme)
    {
        Brush Mark(int i) => DesktopMap.Frozen(theme.Marks[i]);
        switch (theme.Backdrop)
        {
            case Backdrop.Stars:
                for (var i = 0; i < Layers.Length; i++)
                {
                    var l = Layers[i];
                    yield return new(l.W, l.H, new GeometryDrawing(Mark(i), null, new RectangleGeometry(new Rect(l.X - l.R, l.Y - l.R, l.R * 2, l.R * 2))), l.Tiles);
                }
                break;
            case Backdrop.Curtain:
                var folds = new LinearGradientBrush([new(Themes.Parse(theme.Marks[1]), 0), new(Themes.Parse(theme.Marks[0]), 0.45), new(Themes.Parse(theme.Marks[1]), 1)], 0) { Opacity = 0.6 };
                yield return new(92, 92, new GeometryDrawing(folds, null, new RectangleGeometry(new Rect(0, 0, 92, 92))));
                break;
            case Backdrop.Stripes:
                yield return new(56, 56, new GeometryDrawing(Mark(1), null, Geometry.Parse("M0,28 L28,0 H56 L0,56 Z M28,56 L56,28 V56 Z")));
                break;
            case Backdrop.Dots:
                yield return new(18, 18, new GeometryDrawing(Mark(0), null, new GeometryGroup
                    { Children = { new EllipseGeometry(new Point(4.5, 4.5), 3.4, 3.4), new EllipseGeometry(new Point(13.5, 13.5), 3.4, 3.4) } }));
                break;
            case Backdrop.Grid:
                yield return new(48, 48, new GeometryDrawing(Mark(0), null, Geometry.Parse("M0,0 H48 V1 H1 V48 H0 Z")));
                break;
        }
    }

    internal static Brush Fill(Tile tile, Transform? move = null)
    {
        tile.Drawing.Freeze();
        return new DrawingBrush(tile.Drawing)
        {
            TileMode = TileMode.Tile, Stretch = Stretch.None, Transform = move ?? Transform.Identity,
            Viewport = new Rect(0, 0, tile.W, tile.H), ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, tile.W, tile.H), ViewboxUnits = BrushMappingMode.Absolute,
        };
    }

    public void Animate(bool on)
    {
        _on = on;
        foreach (var (move, distance) in _moves)
        {
            if (!on) { move.BeginAnimation(TranslateTransform.YProperty, null); continue; }
            var drift = new DoubleAnimation(0, distance, TimeSpan.FromSeconds(40)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(drift, 20);
            move.BeginAnimation(TranslateTransform.YProperty, drift);
        }
    }
}
