namespace IconOrganizer.Core;

/// <summary>Works out where icons go when a whole group is dragged somewhere else.</summary>
public static class GroupMover
{
    public sealed record Result(Dictionary<string, Pt> Targets, Area NewPlace);

    /// <summary>
    /// The group keeps its shape as far as it fits on the screen it lands on. Icons that were in the way go to the
    /// nearest free spots; pinned icons and covered parts of the desktop are left alone.
    /// </summary>
    public static Result Plan(DesktopSnapshot desktop, GroupBox box, IReadOnlyCollection<string> keys, Pt by, DisplaySetup setup,
        Func<string, bool>? isPinned = null, IReadOnlyCollection<Box>? covered = null)
    {
        var board = new Board(setup, desktop.Spacing, desktop.IconSize);
        foreach (var part in covered ?? []) board.Block(part);
        var from = board.GridOf(box.ScreenId) ?? board.Grids[0];
        var b = box.Bounds;
        var to = board.GridAt(new(b.X + by.X + b.W / 2, b.Y + by.Y + b.H / 2));
        Cell old = from.CellUnder(new(b.X + 1, b.Y + 1));
        int cols = Math.Min(to.Cols, (int)Math.Round((double)b.W / from.CellW)), rows = Math.Min(to.Rows, (int)Math.Round((double)b.H / from.CellH));
        var corner = new Cell(Math.Clamp((int)Math.Round((double)(b.X + by.X - to.Screen.Work.X) / to.CellW), 0, to.Cols - cols),
            Math.Clamp((int)Math.Round((double)(b.Y + by.Y - to.Screen.Work.Y) / to.CellH), 0, to.Rows - rows));

        var group = keys.Where(k => isPinned?.Invoke(k) != true).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var targets = new Dictionary<string, Pt>(StringComparer.OrdinalIgnoreCase);
        foreach (var icon in desktop.Icons.Where(i => isPinned?.Invoke(i.Key) == true)) board.TakeAt(icon.Pos);
        foreach (var icon in desktop.Icons.Where(i => group.Contains(i.Key)).OrderBy(i => i.Pos.X).ThenBy(i => i.Pos.Y))
        {
            var cell = from.CellOf(icon.Pos);
            var want = new Cell(Math.Clamp(corner.Col + cell.Col - old.Col, 0, to.Cols - 1), Math.Clamp(corner.Row + cell.Row - old.Row, 0, to.Rows - 1));
            targets[icon.Key] = board.TakeNearest(to, want) ?? board.TakeFirstFree(to) ?? icon.Pos;
        }

        var inTheWay = desktop.Icons.Where(i => !group.Contains(i.Key) && isPinned?.Invoke(i.Key) != true && !board.TakeAt(i.Pos)).ToList();
        foreach (var icon in inTheWay)
        {
            var grid = board.GridAt(icon.Pos);
            if ((board.TakeNearest(grid, grid.CellOf(icon.Pos)) ?? board.TakeFirstFree(grid)) is { } p) targets[icon.Key] = p;
        }
        return new(targets, new(to.Screen.Id, (double)corner.Col / to.Cols, (double)corner.Row / to.Rows, (double)cols / to.Cols, (double)rows / to.Rows));
    }
}

public sealed partial class Controller
{
    /// <summary>Areas that moved along with their group, so undo can move them back.</summary>
    readonly List<(Layout Before, string Group, Area Area)> _movedAreas = [];

    /// <summary>Moves all icons of a box, together with the group's own area when it has one there.</summary>
    public async Task MoveGroupAsync(GroupBox box, Pt by)
    {
        GroupMover.Result? result = null;
        var name = Data.GroupOf(box.Category).Name;
        if (!await ApplyByHandAsync(() =>
            {
                result = GroupMover.Plan(OnPage(Desktop), box, box.Icons(OnPage(Desktop), CategoryOf), by, Setup, IsPinned, Covered);
                var plan = new Placement(result.Targets, 0, 0, true);
                if (box.Tabs is null || Data.Tabs.FirstOrDefault(t => t.Groups.Contains(box.Category)) is not { } shared) return plan;
                MoveBehindTabs(shared, box, result);
                shared.Place = result.NewPlace;
                return IntoTabs(plan);
            }, box.Tabs is null ? $"Moved {name}" : "Moved the box with tabs")) return;
        if (box.Tabs is not null) return;
        if (Data.Sort.Categories.FirstOrDefault(c => c.Id == box.Category) is not { Area: { } area } pref || area.ScreenId != box.ScreenId) return;
        if (new Board(Setup, Desktop.Spacing, Desktop.IconSize).GridOf(area.ScreenId) is not { } grid || !area.Cells(grid).Any(c => box.Bounds.Contains(grid.PosOf(c)))) return;
        if (Data.Undo.Count > 0) _movedAreas.Add((Data.Undo[^1], pref.Id, area));
        pref.Area = result!.NewPlace;
        Save();
        Changed?.Invoke();
    }

    /// <summary>The groups behind the other tabs come along, each icon to the same spot in the box as before.</summary>
    void MoveBehindTabs(TabBox shared, GroupBox box, GroupMover.Result result)
    {
        var board = new Board(Setup, Desktop.Spacing, Desktop.IconSize);
        if (board.GridOf(box.ScreenId) is not { } from || board.GridOf(result.NewPlace.ScreenId) is not { } to) return;
        Cell old = from.CellUnder(new(box.Bounds.X + 1, box.Bounds.Y + 1));
        int left = (int)Math.Round(result.NewPlace.X * to.Cols), top = (int)Math.Round(result.NewPlace.Y * to.Rows);
        foreach (var icon in Desktop.Icons.Where(i => CategoryOf(i.Key) is { } c && c != box.Category && shared.Groups.Contains(c) && !IsPinned(i.Key) && box.Bounds.Contains(i.Pos)))
        {
            var cell = from.CellOf(icon.Pos);
            result.Targets[icon.Key] = to.PosOf(new(Math.Clamp(left + cell.Col - old.Col, 0, to.Cols - 1), Math.Clamp(top + cell.Row - old.Row, 0, to.Rows - 1)));
        }
    }

    void MoveAreaBack(Layout undone)
    {
        foreach (var (_, group, area) in _movedAreas.Where(m => ReferenceEquals(m.Before, undone)))
            if (Data.Sort.Categories.FirstOrDefault(c => c.Id == group) is { Area: not null } pref) pref.Area = area;
        _movedAreas.RemoveAll(m => ReferenceEquals(m.Before, undone) || !Data.Undo.Any(u => ReferenceEquals(u, m.Before)));
    }
}
