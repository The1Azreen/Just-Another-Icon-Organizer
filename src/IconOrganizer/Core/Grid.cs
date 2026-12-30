namespace IconOrganizer.Core;

public readonly record struct Cell(int Col, int Row);

/// <summary>
/// Explorer's icon grid on one screen. Explorer scales the primary screen's icon spacing by each
/// screen's DPI, and centres the icon image in its cell.
/// </summary>
public sealed class Grid
{
    const int TopMargin = 2;
    readonly double _cellW, _cellH;
    readonly int _offsetX;

    public Screen Screen { get; }
    public int Cols { get; }
    public int Rows { get; }
    public int CellW => (int)Math.Round(_cellW);
    public int CellH => (int)Math.Round(_cellH);

    public Grid(Screen screen, Pt primarySpacing, int primaryDpi, int iconSize)
    {
        Screen = screen;
        var scale = (double)screen.Dpi / Math.Max(primaryDpi, 1);
        _cellW = Math.Max(16, Math.Round(primarySpacing.X * scale));
        _cellH = Math.Max(16, Math.Round(primarySpacing.Y * scale, MidpointRounding.AwayFromZero));
        _offsetX = Math.Max(0, (int)((_cellW - iconSize * screen.Dpi / 96.0) / 2));
        Cols = Math.Max(1, (int)(screen.Work.W / _cellW));
        Rows = Math.Max(1, (int)(screen.Work.H / _cellH));
    }

    public int Capacity => Cols * Rows;

    public Pt PosOf(Cell c) => new(
        Screen.Work.X + _offsetX + (int)(c.Col * _cellW),
        Screen.Work.Y + TopMargin + (int)(c.Row * _cellH));

    public Cell CellOf(Pt p) => new(
        Math.Clamp((int)Math.Round((p.X - Screen.Work.X - _offsetX) / _cellW), 0, Cols - 1),
        Math.Clamp((int)Math.Round((p.Y - Screen.Work.Y - TopMargin) / _cellH), 0, Rows - 1));

    /// <summary>The cell a point is inside of. <see cref="CellOf"/> is for icon positions instead.</summary>
    public Cell CellUnder(Pt p) => new(
        Math.Clamp((int)Math.Floor((p.X - Screen.Work.X) / _cellW), 0, Cols - 1),
        Math.Clamp((int)Math.Floor((p.Y - Screen.Work.Y) / _cellH), 0, Rows - 1));

    /// <summary>The whole cell in screen coordinates, including the room for the icon's name.</summary>
    public Box CellBox(Cell c)
    {
        int x = Screen.Work.X + (int)(c.Col * _cellW), y = Screen.Work.Y + (int)(c.Row * _cellH);
        return new Box(x, y, CellW, CellH);
    }

    public bool Has(Cell c) => c.Col >= 0 && c.Col < Cols && c.Row >= 0 && c.Row < Rows;

    /// <summary>All cells in Explorer's own filling order: down each column, then the next column.</summary>
    public IEnumerable<Cell> Cells()
    {
        for (var col = 0; col < Cols; col++)
            for (var row = 0; row < Rows; row++)
                yield return new Cell(col, row);
    }
}

/// <summary>The grids of every screen in a setup, plus which cells are taken.</summary>
public sealed class Board
{
    readonly HashSet<(string Screen, Cell Cell)> _taken = [], _reserved = [];

    public DisplaySetup Setup { get; }
    public List<Grid> Grids { get; }

    public Board(DisplaySetup setup, Pt spacing, int iconSize)
    {
        Setup = setup;
        var dpi = setup.Primary?.Dpi ?? 96;
        Grids = setup.Screens.OrderByDescending(s => s.Primary).ThenBy(s => s.Bounds.X)
            .Select(s => new Grid(s, spacing, dpi, iconSize)).ToList();
    }

    public Grid GridAt(Pt p) => Grids.MinBy(g => g.Screen.Bounds.DistanceSquared(p))!;
    public Grid? GridOf(string? screenId) => Grids.FirstOrDefault(g => g.Screen.Id == screenId);

    public bool IsFree(Grid g, Cell c) => !_taken.Contains((g.Screen.Id, c)) && !_reserved.Contains((g.Screen.Id, c));

    /// <summary>Keeps a cell out of the way of other groups. It is still used when nothing else is left.</summary>
    public void Reserve(Grid g, Cell c) => _reserved.Add((g.Screen.Id, c));
    public bool Take(Grid g, Cell c) => _taken.Add((g.Screen.Id, c));

    /// <summary>Takes every cell that a part of the desktop covers.</summary>
    public void Block(Box part)
    {
        foreach (var g in Grids)
            foreach (var c in g.Cells())
                if (g.CellBox(c) is var b && b.X < part.Right && part.X < b.Right && b.Y < part.Bottom && part.Y < b.Bottom) Take(g, c);
    }

    /// <summary>Takes the cell under a position; false if another icon is already there.</summary>
    public bool TakeAt(Pt p)
    {
        var g = GridAt(p);
        return Take(g, g.CellOf(p));
    }

    /// <summary>Takes the free cell nearest to <paramref name="want"/>, or returns null when the screen is full.</summary>
    public Pt? TakeNearest(Grid g, Cell want)
    {
        var free = g.Cells().Where(c => IsFree(g, c)).Select(c => (Cell?)c)
            .MinBy(c => (long)Math.Pow(c!.Value.Col - want.Col, 2) + (long)Math.Pow(c.Value.Row - want.Row, 2));
        if (free is not { } cell) return null;
        Take(g, cell);
        return g.PosOf(cell);
    }

    /// <summary>Takes the first free cell on the first screen with room, trying <paramref name="first"/> before the others.</summary>
    public Pt? TakeFirstFree(Grid first)
    {
        foreach (var avoidReserved in new[] { true, false })
            foreach (var g in Grids.OrderByDescending(g => g == first))
                foreach (var c in g.Cells())
                    if ((!avoidReserved || IsFree(g, c)) && Take(g, c))
                        return g.PosOf(c);
        return null;
    }
}
