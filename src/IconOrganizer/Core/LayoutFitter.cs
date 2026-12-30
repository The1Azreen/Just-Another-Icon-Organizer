namespace IconOrganizer.Core;

/// <summary>New positions by icon key, and what could not be matched.</summary>
public sealed record Placement(Dictionary<string, Pt> Targets, int Missing, int Unplaced, bool Exact);

/// <summary>Turns a saved layout into positions for the screens that are connected now.</summary>
public static class LayoutFitter
{
    public static Placement Fit(Layout saved, DisplaySetup now, DesktopSnapshot desktop, Func<string, bool>? isPinned = null)
    {
        var matches = Match(saved.Icons, desktop.Icons);
        var missing = saved.Icons.Count - matches.Count;
        var board = new Board(now, desktop.Spacing, desktop.IconSize);
        // Pinned icons stay, and nothing else may take their place.
        var pinned = isPinned is null ? [] : desktop.Icons.Where(i => isPinned(i.Key)).ToList();
        matches.RemoveAll(m => pinned.Contains(m.Icon));
        var fixedCells = new HashSet<(Grid, Cell)>();
        if (board.Grids.Count > 0)
            foreach (var icon in pinned)
            {
                board.TakeAt(icon.Pos);
                fixedCells.Add((board.GridAt(icon.Pos), board.GridAt(icon.Pos).CellOf(icon.Pos)));
            }
        var targets = new Dictionary<string, Pt>(StringComparer.OrdinalIgnoreCase);
        var unplaced = 0;

        var exact = saved.Setup.Key == now.Key && saved.Spacing == desktop.Spacing;
        if (exact)
        {
            bool Blocked(Pt pos) => fixedCells.Count > 0 && board.GridAt(pos) is var g && fixedCells.Contains((g, g.CellOf(pos)));
            foreach (var (icon, pos) in matches.Where(m => !Blocked(m.Pos)))
            {
                board.TakeAt(pos);
                targets[icon.Key] = pos;
            }
            foreach (var (icon, pos) in matches.Where(m => Blocked(m.Pos)))
            {
                var grid = board.GridAt(pos);
                if ((board.TakeNearest(grid, grid.CellOf(pos)) ?? board.TakeFirstFree(grid)) is { } placed) targets[icon.Key] = placed;
                else unplaced++;
            }
        }
        else
        {
            var oldBoard = new Board(saved.Setup, saved.Spacing, desktop.IconSize);
            var screenMap = MapScreens(saved.Setup, now);
            var homeless = new List<(DesktopIcon Icon, Pt Pos, int Order)>();

            foreach (var (icon, pos) in matches)
            {
                var from = oldBoard.GridAt(pos);
                if (screenMap.TryGetValue(from.Screen.Id, out var toId) && board.GridOf(toId) is { } to
                    && board.TakeNearest(to, Translate(from.CellOf(pos), from, to)) is { } placed)
                    targets[icon.Key] = placed;
                else
                    homeless.Add((icon, pos, oldBoard.Grids.IndexOf(from)));
            }

            // Icons whose screen is gone go into the gaps, keeping the order they had there.
            foreach (var (icon, _, _) in homeless.OrderBy(h => h.Order).ThenBy(h => h.Pos.X).ThenBy(h => h.Pos.Y))
            {
                if (board.Grids.Count > 0 && board.TakeFirstFree(board.Grids[0]) is { } placed) targets[icon.Key] = placed;
                else unplaced++;
            }
        }

        MoveNewIconsOutOfTheWay(board, desktop with { Icons = desktop.Icons.Except(pinned).ToList() }, targets);
        return new Placement(targets, missing, unplaced, exact);
    }

    /// <summary>Icons the layout doesn't know stay where they are, unless something else now needs that spot.</summary>
    static void MoveNewIconsOutOfTheWay(Board board, DesktopSnapshot desktop, Dictionary<string, Pt> targets)
    {
        if (board.Grids.Count == 0) return;
        foreach (var icon in desktop.Icons.Where(i => !targets.ContainsKey(i.Key)))
        {
            if (board.TakeAt(icon.Pos)) continue;
            var grid = board.GridAt(icon.Pos);
            var spot = board.TakeNearest(grid, grid.CellOf(icon.Pos)) ?? board.TakeFirstFree(grid);
            if (spot is { } p) targets[icon.Key] = p;
        }
    }

    /// <summary>Matches by path first, then by file name so a moved desktop folder (OneDrive on or off) still works.</summary>
    static List<(DesktopIcon Icon, Pt Pos)> Match(List<SavedIcon> saved, List<DesktopIcon> current)
    {
        var byKey = new Dictionary<string, DesktopIcon>(StringComparer.OrdinalIgnoreCase);
        foreach (var icon in current) byKey.TryAdd(icon.Key, icon);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<(DesktopIcon, Pt)>();
        var rest = new List<SavedIcon>();
        foreach (var s in saved)
        {
            if (byKey.TryGetValue(s.Key, out var icon) && used.Add(icon.Key)) result.Add((icon, s.Pos));
            else rest.Add(s);
        }
        foreach (var s in rest)
        {
            var file = FileName(s.Key);
            var icon = current.FirstOrDefault(c => !used.Contains(c.Key) && FileName(c.Key).Equals(file, StringComparison.OrdinalIgnoreCase));
            if (icon is null) continue;
            used.Add(icon.Key);
            result.Add((icon, s.Pos));
        }
        return result;
    }

    static string FileName(string key) => key[(key.LastIndexOf('\\') + 1)..];

    /// <summary>Pairs old screens with current ones: same device, then same model (another port), then left to right.</summary>
    public static Dictionary<string, string> MapScreens(DisplaySetup old, DisplaySetup now)
    {
        var map = new Dictionary<string, string>();
        var oldLeft = old.Screens.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToList();
        var nowLeft = now.Screens.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToList();

        void Pair(Func<Screen, Screen, bool> same)
        {
            foreach (var o in oldLeft.ToList())
            {
                if (nowLeft.FirstOrDefault(n => same(o, n)) is not { } n) continue;
                map[o.Id] = n.Id;
                oldLeft.Remove(o);
                nowLeft.Remove(n);
            }
        }

        Pair((o, n) => o.Id.Equals(n.Id, StringComparison.OrdinalIgnoreCase));
        Pair((o, n) => o.Model.Equals(n.Model, StringComparison.OrdinalIgnoreCase));
        Pair((o, n) => o.Primary && n.Primary);
        Pair((_, _) => true);
        return map;
    }

    /// <summary>Keeps an icon's distance to its nearest edges, so icons lined up on the right stay on the right.</summary>
    static Cell Translate(Cell c, Grid from, Grid to) =>
        new(Axis(c.Col, from.Cols, to.Cols), Axis(c.Row, from.Rows, to.Rows));

    static int Axis(int i, int oldCount, int newCount) =>
        oldCount == newCount ? i
        : Math.Clamp(i < oldCount / 2.0 ? i : newCount - (oldCount - i), 0, newCount - 1);
}
