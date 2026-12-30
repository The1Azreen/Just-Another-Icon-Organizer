namespace IconOrganizer.Core;

/// <summary>Changes a planned layout when an icon is dropped somewhere else on the map.</summary>
public static class PlanEditor
{
    /// <summary>Returns the icons that move: the dropped one, and the one it trades places with, if any.</summary>
    public static Dictionary<string, Pt> Drop(DesktopSnapshot planned, string key, Pt drop, DisplaySetup setup)
    {
        var moves = new Dictionary<string, Pt>(StringComparer.OrdinalIgnoreCase);
        var board = new Board(setup, planned.Spacing, planned.IconSize);
        if (board.Grids.Count == 0 || planned.Icons.FirstOrDefault(i => i.Key == key) is not { } icon) return moves;

        var grid = board.GridAt(drop);
        var cell = grid.CellUnder(drop);
        moves[key] = grid.PosOf(cell);
        var there = planned.Icons.FirstOrDefault(i => i.Key != key && board.GridAt(i.Pos) == grid && grid.CellOf(i.Pos) == cell);
        if (there is not null) moves[there.Key] = icon.Pos;
        return moves;
    }
}
