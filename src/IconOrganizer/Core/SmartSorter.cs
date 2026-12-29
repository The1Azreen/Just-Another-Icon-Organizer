namespace IconOrganizer.Core;

public enum SortFlow { Columns, Rows }

/// <summary>What the user wants done with one category.</summary>
public sealed class CategoryPref
{
    public string Id { get; set; } = "";
    /// <summary>Screen to put it on; null means the main screen.</summary>
    public string? ScreenId { get; set; }
    /// <summary>Leave these icons exactly where they are.</summary>
    public bool Skip { get; set; }
}

public sealed class SortOptions
{
    public SortFlow Flow { get; set; } = SortFlow.Columns;
    public bool FromRight { get; set; }
    public bool Gaps { get; set; } = true;
    public List<CategoryPref> Categories { get; set; } = [];

    /// <summary>Adds categories that are missing from saved data and drops unknown ones.</summary>
    public void Normalize()
    {
        Categories = Categories.Where(c => Category.All.Any(a => a.Id == c.Id)).DistinctBy(c => c.Id).ToList();
        foreach (var c in Category.All.Where(a => Categories.All(p => p.Id != a.Id)))
            Categories.Add(new CategoryPref { Id = c.Id });
    }
}

/// <summary>Works out where each icon goes when the desktop is grouped by category.</summary>
public static class SmartSorter
{
    public static Placement Plan(DesktopSnapshot desktop, IReadOnlyDictionary<string, string> categoryByKey,
        SortOptions options, DisplaySetup setup)
    {
        var targets = new Dictionary<string, Pt>(StringComparer.OrdinalIgnoreCase);
        var board = new Board(setup, desktop.Spacing, desktop.IconSize);
        if (board.Grids.Count == 0) return new Placement(targets, 0, 0, true);

        string CategoryOf(DesktopIcon i) => categoryByKey.GetValueOrDefault(i.Key, Category.Other);
        var skipped = options.Categories.Where(c => c.Skip).Select(c => c.Id).ToHashSet();
        foreach (var icon in desktop.Icons.Where(i => skipped.Contains(CategoryOf(i)))) board.TakeAt(icon.Pos);

        var byCategory = desktop.Icons.ToLookup(CategoryOf);
        var overflow = new List<(DesktopIcon Icon, Grid Home)>();
        foreach (var perScreen in options.Categories.Where(c => !c.Skip)
                     .GroupBy(c => board.GridOf(c.ScreenId) ?? board.Grids[0]))
        {
            var groups = perScreen
                .Select(c => byCategory[c.Id].OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList())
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
