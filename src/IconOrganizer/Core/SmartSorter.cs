namespace IconOrganizer.Core;

public enum SortFlow { Columns, Rows }

public enum SortOrder { Name, MostUsed, Newest }

/// <summary>A part of a screen, in fractions of its work area so it survives a change of resolution.</summary>
public sealed record Area(string ScreenId, double X, double Y, double W, double H)
{
    /// <summary>The cells whose middle is inside the area.</summary>
    public IEnumerable<Cell> Cells(Grid g) => g.Cells().Where(c =>
        (c.Col + 0.5) / g.Cols is var x && (c.Row + 0.5) / g.Rows is var y && x >= X && x < X + W && y >= Y && y < Y + H);

    /// <summary>The area made of whole cells between two points on a screen.</summary>
    public static Area Between(Grid g, Pt a, Pt b)
    {
        Cell p = g.CellUnder(a), q = g.CellUnder(b);
        int col = Math.Min(p.Col, q.Col), row = Math.Min(p.Row, q.Row);
        return new Area(g.Screen.Id, (double)col / g.Cols, (double)row / g.Rows,
            (Math.Abs(p.Col - q.Col) + 1.0) / g.Cols, (Math.Abs(p.Row - q.Row) + 1.0) / g.Rows);
    }
}

/// <summary>What the user wants done with one category.</summary>
public sealed class CategoryPref
{
    public string Id { get; set; } = "";
    /// <summary>Screen to put it on; null means the main screen.</summary>
    public string? ScreenId { get; set; }
    /// <summary>Leave these icons exactly where they are.</summary>
    public bool Skip { get; set; }
    /// <summary>The user doesn't want this group. Its icons count as "Everything else".</summary>
    public bool Hidden { get; set; }
    /// <summary>A part of a screen that belongs to this group alone.</summary>
    public Area? Area { get; set; }
}

public sealed class SortOptions
{
    public SortFlow Flow { get; set; } = SortFlow.Columns;
    public SortOrder Order { get; set; } = SortOrder.Name;
    public bool FromRight { get; set; }
    public bool Gaps { get; set; } = true;
    public List<CategoryPref> Categories { get; set; } = [];

    /// <summary>Adds categories that are missing from saved data and drops unknown ones.</summary>
    public void Normalize(IReadOnlyList<Category> all)
    {
        Categories = Categories.Where(c => all.Any(a => a.Id == c.Id)).DistinctBy(c => c.Id).ToList();
        foreach (var c in all.Where(a => Categories.All(p => p.Id != a.Id)))
            Categories.Add(new CategoryPref { Id = c.Id });
    }
}

/// <summary>Works out where each icon goes when the desktop is grouped by category.</summary>
public static class SmartSorter
{
    public static Placement Plan(DesktopSnapshot desktop, IReadOnlyDictionary<string, string> categoryByKey,
        SortOptions options, DisplaySetup setup, Func<DesktopIcon, double>? weight = null, Func<string, bool>? isPinned = null,
        IReadOnlyCollection<Box>? covered = null)
    {
        var targets = new Dictionary<string, Pt>(StringComparer.OrdinalIgnoreCase);
        var board = new Board(setup, desktop.Spacing, desktop.IconSize);
        if (board.Grids.Count == 0) return new Placement(targets, 0, 0, true);

        foreach (var part in covered ?? []) board.Block(part);

        string CategoryOf(DesktopIcon i) => categoryByKey.GetValueOrDefault(i.Key, Category.Other);
        bool Pinned(DesktopIcon i) => isPinned?.Invoke(i.Key) == true;
        var skipped = options.Categories.Where(c => c.Skip).Select(c => c.Id).ToHashSet();
        foreach (var icon in desktop.Icons.Where(i => Pinned(i) || skipped.Contains(CategoryOf(i)))) board.TakeAt(icon.Pos);

        var byCategory = desktop.Icons.Where(i => !Pinned(i)).ToLookup(CategoryOf);
        var overflow = new List<(DesktopIcon Icon, Grid Home)>();
        List<DesktopIcon> Ordered(string category) => byCategory[category]
            .OrderByDescending(i => weight?.Invoke(i) ?? 0).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        // Areas first, so the other groups can flow around them.
        var withArea = options.Categories.Where(c => !c.Skip && c.Area is not null && board.GridOf(c.Area.ScreenId) is not null).ToList();
        foreach (var pref in withArea)
        {
            var grid = board.GridOf(pref.Area!.ScreenId)!;
            var cells = InFlow(pref.Area.Cells(grid), options).ToList();
            var free = new Queue<Cell>(cells.Where(c => board.IsFree(grid, c)));
            foreach (var icon in Ordered(pref.Id))
            {
                if (free.TryDequeue(out var cell) && board.Take(grid, cell)) targets[icon.Key] = grid.PosOf(cell);
                else overflow.Add((icon, grid));
            }
            foreach (var cell in cells) board.Reserve(grid, cell);
        }

        foreach (var perScreen in options.Categories.Where(c => !c.Skip && !withArea.Contains(c))
                     .GroupBy(c => board.GridOf(c.ScreenId) ?? board.Grids[0]))
        {
            var groups = perScreen
                .Select(c => Ordered(c.Id))
                .Where(g => g.Count > 0).ToList();
            PlaceGroups(board, perScreen.Key, groups, options, targets, overflow);
        }

        var unplaced = 0;
        foreach (var (icon, home) in overflow)
        {
            if (board.TakeFirstFree(home) is { } p) targets[icon.Key] = p;
            else unplaced++;
        }
        return new Placement(targets, 0, unplaced, true);
    }

    /// <summary>Puts cells in the order in which icons should fill them.</summary>
    public static IEnumerable<Cell> InFlow(IEnumerable<Cell> cells, SortOptions options)
    {
        int Col(Cell c) => options.FromRight ? -c.Col : c.Col;
        return options.Flow == SortFlow.Columns ? cells.OrderBy(Col).ThenBy(c => c.Row) : cells.OrderBy(c => c.Row).ThenBy(Col);
    }

    static void PlaceGroups(Board board, Grid grid, List<List<DesktopIcon>> groups, SortOptions options,
        Dictionary<string, Pt> targets, List<(DesktopIcon, Grid)> overflow)
    {
        // A "line" is a column when flowing in columns and a row when flowing in rows.
        var byColumns = options.Flow == SortFlow.Columns;
        var lines = byColumns ? grid.Cols : grid.Rows;
        var length = byColumns ? grid.Rows : grid.Cols;

        Cell At(int line, int i)
        {
            var (col, row) = byColumns ? (line, i) : (i, line);
            return new Cell(options.FromRight ? grid.Cols - 1 - col : col, row);
        }

        // Prefer an empty line between groups, then just a new line per group, then pack them tightly.
        List<Cell>? Try(bool newLine, bool gap)
        {
            var cells = new List<Cell>();
            int line = 0, i = 0;
            foreach (var group in groups)
            {
                if (cells.Count > 0 && newLine)
                {
                    if (i > 0) { line++; i = 0; }
                    if (gap) line++;
                }
                foreach (var _ in group)
                {
                    while (line < lines && !board.IsFree(grid, At(line, i))) Advance();
                    if (line >= lines) return newLine ? null : cells;
                    cells.Add(At(line, i));
                    Advance();
                }
            }
            return cells;

            void Advance() { if (++i >= length) { i = 0; line++; } }
        }

        var plan = (options.Gaps ? Try(true, true) : null) ?? Try(true, false) ?? Try(false, false)!;
        var icons = groups.SelectMany(g => g).ToList();
        for (var n = 0; n < icons.Count; n++)
        {
            if (n < plan.Count)
            {
                board.Take(grid, plan[n]);
                targets[icons[n].Key] = grid.PosOf(plan[n]);
            }
            else overflow.Add((icons[n], grid));
        }
    }
}
