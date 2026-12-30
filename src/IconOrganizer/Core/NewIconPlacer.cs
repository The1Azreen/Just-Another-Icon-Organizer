namespace IconOrganizer.Core;

/// <summary>Finds a spot for a new icon next to the icons of its own category, wherever those are now.</summary>
public static class NewIconPlacer
{
    /// <summary>Returns null when the category has no area and no icons on the desktop to join, or its screens are full.</summary>
    public static Pt? FindSpot(string iconKey, string category, DesktopSnapshot desktop,
        Func<string, string?> categoryOf, SortOptions options, DisplaySetup setup, IReadOnlyCollection<Box>? covered = null)
    {
        var board = new Board(setup, desktop.Spacing, desktop.IconSize);
        if (board.Grids.Count == 0) return null;
        foreach (var part in covered ?? []) board.Block(part);
        var family = new HashSet<(Grid Grid, Cell Cell)>();
        foreach (var icon in desktop.Icons.Where(i => !i.Key.Equals(iconKey, StringComparison.OrdinalIgnoreCase)))
        {
            board.TakeAt(icon.Pos);
            var grid = board.GridAt(icon.Pos);
            if (categoryOf(icon.Key) == category) family.Add((grid, grid.CellOf(icon.Pos)));
        }

        if (options.Categories.FirstOrDefault(c => c.Id == category)?.Area is { } area && board.GridOf(area.ScreenId) is { } home)
            foreach (var cell in SmartSorter.InFlow(area.Cells(home), options))
                if (board.IsFree(home, cell)) return home.PosOf(cell);

        var best = family.Select(f => f.Grid).Distinct()
            .SelectMany(g => g.Cells().Where(c => board.IsFree(g, c)).Select(c => (Grid: g, Cell: c, Score: Score(g, c))))
            .OrderByDescending(s => s.Score)
            .FirstOrDefault();
        return best.Grid?.PosOf(best.Cell);

        // Best is the end of the group's longest line, so a sorted column simply grows. Next is the start
        // of a new line beside the group, and otherwise the free cell nearest to any of its icons.
        double Score(Grid g, Cell c)
        {
            var columns = options.Flow == SortFlow.Columns;
            var back = columns ? new Cell(0, -1) : new Cell(options.FromRight ? 1 : -1, 0);
            var beside = columns ? new Cell(options.FromRight ? 1 : -1, 0) : new Cell(0, -1);

            var run = 0;
            while (family.Contains((g, new Cell(c.Col + back.Col * (run + 1), c.Row + back.Row * (run + 1))))) run++;
            if (run > 0) return 10_000 + run;
            if (family.Contains((g, new Cell(c.Col + beside.Col, c.Row + beside.Row))))
                return 5_000 - (columns ? c.Row : options.FromRight ? g.Cols - c.Col : c.Col);
            return -family.Where(f => f.Grid == g).Min(f => Math.Pow(f.Cell.Col - c.Col, 2) + Math.Pow(f.Cell.Row - c.Row, 2));
        }
    }
}
