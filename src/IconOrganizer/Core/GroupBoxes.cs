namespace IconOrganizer.Core;

/// <summary>A box around icons of one group, in screen coordinates.</summary>
public sealed record GroupBox(string ScreenId, string Category, Box Bounds)
{
    /// <summary>The groups that share this box; <see cref="Category"/> is the one in it now.</summary>
    public IReadOnlyList<string>? Tabs { get; init; }

    /// <summary>The group's icons inside the box.</summary>
    public List<string> Icons(DesktopSnapshot desktop, Func<string, string?> categoryOf) =>
        desktop.Icons.Where(i => Bounds.Contains(i.Pos) && categoryOf(i.Key) == Category).Select(i => i.Key).ToList();
}

/// <summary>Finds where the groups are on the desktop, so a box can be drawn around each.</summary>
public static class GroupBoxes
{
    readonly record struct Span(int Left, int Top, int Right, int Bottom)
    {
        public bool Has(Cell c) => c.Col >= Left && c.Col <= Right && c.Row >= Top && c.Row <= Bottom;
        public Span With(Span o) => new(Math.Min(Left, o.Left), Math.Min(Top, o.Top), Math.Max(Right, o.Right), Math.Max(Bottom, o.Bottom));
        public bool Touches(Span o) => Left <= o.Right + 1 && o.Left <= Right + 1 && Top <= o.Bottom + 1 && o.Top <= Bottom + 1
            // Corners alone don't count.
            && (Left <= o.Right && o.Left <= Right || Top <= o.Bottom && o.Top <= Bottom);
    }

    public static List<GroupBox> Find(DesktopSnapshot desktop, Func<string, string?> categoryOf, SortOptions options, DisplaySetup setup,
        IReadOnlyList<Category>? groups = null)
    {
        var board = new Board(setup, desktop.Spacing, desktop.IconSize);
        var result = new List<GroupBox>();
        if (board.Grids.Count == 0) return result;
        var icons = desktop.Icons.Select(i => (Grid: board.GridAt(i.Pos), Icon: i))
            .Select(i => (i.Grid, Cell: i.Grid.CellOf(i.Icon.Pos), Category: categoryOf(i.Icon.Key) ?? Category.Other)).ToList();

        foreach (var grid in board.Grids)
        {
            var here = icons.Where(i => i.Grid == grid).ToList();
            foreach (var group in (groups ?? Category.BuiltIn).Where(c => c.Id != Category.Other))
            {
                var cells = here.Where(i => i.Category == group.Id).Select(i => i.Cell).ToHashSet();
                var others = here.Where(i => i.Category != group.Id).Select(i => i.Cell).ToHashSet();
                var spans = new List<Span>();
                if (options.Categories.FirstOrDefault(c => c.Id == group.Id)?.Area is { } area && area.ScreenId == grid.Screen.Id
                    && area.Cells(grid).ToList() is { Count: > 0 } own)
                {
                    spans.Add(new(own.Min(c => c.Col), own.Min(c => c.Row), own.Max(c => c.Col), own.Max(c => c.Row)));
                    cells.ExceptWith(own);
                }
                var total = cells.Count;
                foreach (var s in Merge(cells.Select(c => new Span(c.Col, c.Row, c.Col, c.Row)).ToList(), others))
                    // One stray icon isn't a group, unless it is the only one of its kind here.
                    if (total == 1 || cells.Count(s.Has) > 1) spans.Add(s);

                result.AddRange(spans.Select(s =>
                {
                    Box a = grid.CellBox(new(s.Left, s.Top)), b = grid.CellBox(new(s.Right, s.Bottom));
                    return new GroupBox(grid.Screen.Id, group.Id, new Box(a.X, a.Y, b.Right - a.X, b.Bottom - a.Y));
                }));
            }
        }
        return result;
    }

    /// <summary>Joins neighbouring cells into the largest boxes that hold nobody else's icon.</summary>
    static List<Span> Merge(List<Span> spans, HashSet<Cell> others)
    {
        for (var again = true; again;)
        {
            again = false;
            for (var i = 0; i < spans.Count && !again; i++)
                for (var j = i + 1; j < spans.Count && !again; j++)
                {
                    if (!spans[i].Touches(spans[j])) continue;
                    var both = spans[i].With(spans[j]);
                    if (others.Any(both.Has)) continue;
                    spans[i] = both;
                    spans.RemoveAt(j);
                    again = true;
                }
        }
        return spans;
    }
}
