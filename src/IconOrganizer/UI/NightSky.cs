using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace IconOrganizer.UI;

/// <summary>The site's scrolling night sky: five layers of tiled stars that drift at different speeds.</summary>
public sealed class NightSky : Grid
{
    // Position in the tile, colour, radius, tile size, and how many tiles a layer moves in 40 seconds.
    static readonly (double X, double Y, string Color, double R, double W, double H, int Tiles)[] Layers =
    [
        (23, 41, "#FFFFFF", 1.2, 211, 197, 1), (131, 87, "#F7C948", 1.2, 263, 229, 1), (77, 163, "#6DE0F6", 1.2, 241, 251, 2),
        (181, 19, "#FFFFFF", 1.4, 307, 283, 1), (41, 121, "#FF6FF2", 1.0, 173, 191, 2),
    ];
    readonly List<(TranslateTransform Move, double Distance)> _moves = [];

    public NightSky()
    {
        IsHitTestVisible = false;
        Background = new LinearGradientBrush(
            [new(Color.FromRgb(0x0d, 0x08, 0x20), 0), new(Color.FromRgb(0x1d, 0x12, 0x40), 0.7), new(Color.FromRgb(0x2B, 0x1B, 0x4F), 1)], 90);
        foreach (var l in Layers)
        {
            var move = new TranslateTransform();
            var star = new GeometryDrawing(DesktopMap.Frozen(l.Color), null, new RectangleGeometry(new Rect(l.X - l.R, l.Y - l.R, l.R * 2, l.R * 2)));
            star.Freeze();
            Children.Add(new System.Windows.Shapes.Rectangle
            {
                Fill = new DrawingBrush(star)
                {
                    TileMode = TileMode.Tile, Stretch = Stretch.None, Transform = move,
                    Viewport = new Rect(0, 0, l.W, l.H), ViewportUnits = BrushMappingMode.Absolute,
                    Viewbox = new Rect(0, 0, l.W, l.H), ViewboxUnits = BrushMappingMode.Absolute,
                },
            });
            _moves.Add((move, l.H * l.Tiles));
        }
    }

    public void Animate(bool on)
    {
        foreach (var (move, distance) in _moves)
        {
            if (!on) { move.BeginAnimation(TranslateTransform.YProperty, null); continue; }
            var drift = new DoubleAnimation(0, distance, TimeSpan.FromSeconds(40)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(drift, 20);
            move.BeginAnimation(TranslateTransform.YProperty, drift);
        }
    }
}
