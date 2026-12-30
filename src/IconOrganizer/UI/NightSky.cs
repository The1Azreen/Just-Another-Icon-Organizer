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
        var sky = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        for (var i = 0; i < theme.Sky.Length; i++) sky.GradientStops.Add(new(Themes.Parse(theme.Sky[i]), (double)i / (theme.Sky.Length - 1)));
        Background = sky;
        Brush Mark(int i) => DesktopMap.Frozen(theme.Marks[i]);
        switch (theme.Backdrop)
        {
            case Backdrop.Stars:
                for (var i = 0; i < Layers.Length; i++)
                {
                    var l = Layers[i];
                    var move = new TranslateTransform();
                    AddTiles(l.W, l.H, move, new GeometryDrawing(Mark(i), null, new RectangleGeometry(new Rect(l.X - l.R, l.Y - l.R, l.R * 2, l.R * 2))));
                    _moves.Add((move, l.H * l.Tiles));
                }
                break;
            case Backdrop.Curtain:
                var folds = new LinearGradientBrush([new(Themes.Parse(theme.Marks[1]), 0), new(Themes.Parse(theme.Marks[0]), 0.45), new(Themes.Parse(theme.Marks[1]), 1)], 0) { Opacity = 0.6 };
                AddTiles(92, 92, null, new GeometryDrawing(folds, null, new RectangleGeometry(new Rect(0, 0, 92, 92))));
                break;
            case Backdrop.Stripes:
                AddTiles(56, 56, null,
                    new GeometryDrawing(Mark(1), null, Geometry.Parse("M0,28 L28,0 H56 L0,56 Z M28,56 L56,28 V56 Z")));
                break;
            case Backdrop.Dots:
                AddTiles(18, 18, null, new GeometryDrawing(Mark(0), null, new GeometryGroup
                    { Children = { new EllipseGeometry(new Point(4.5, 4.5), 3.4, 3.4), new EllipseGeometry(new Point(13.5, 13.5), 3.4, 3.4) } }));
                break;
            case Backdrop.Grid:
                AddTiles(48, 48, null, new GeometryDrawing(Mark(0), null, Geometry.Parse("M0,0 H48 V1 H1 V48 H0 Z")));
                break;
        }
        Animate(_on);
    }

    void AddTiles(double w, double h, Transform? move, Drawing tile)
    {
        tile.Freeze();
        Children.Add(new System.Windows.Shapes.Rectangle
        {
            Fill = new DrawingBrush(tile)
            {
                TileMode = TileMode.Tile, Stretch = Stretch.None, Transform = move ?? Transform.Identity,
                Viewport = new Rect(0, 0, w, h), ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, w, h), ViewboxUnits = BrushMappingMode.Absolute,
            },
        });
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
