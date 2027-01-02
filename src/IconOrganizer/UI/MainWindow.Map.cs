using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using IconOrganizer.Core;

namespace IconOrganizer.UI;

/// <summary>The map that Presets and Smart Sort share: previews, changes by hand, areas and search.</summary>
public partial class MainWindow
{
    /// <summary>A preview that was changed by dragging: which one, on which screens, and where every icon goes.</summary>
    (string View, string Setup, Dictionary<string, Pt> Plan)? _edits;

    /// <summary>What the map shows now.</summary>
    string View => NavSort.IsChecked == true ? "sort" : Selected is { } p ? "preset:" + p.Id : "now";

    Dictionary<string, Pt>? Edits => _edits is { } e && e.View == View && e.Setup == _controller.Setup.Key ? e.Plan : null;

    void ForgetEdits(string view)
    {
        if (_edits?.View != view) return;
        _edits = null;
        DrawMap();
    }

    Dictionary<string, Pt> Plan() => Edits
        ?? (NavSort.IsChecked == true ? _controller.PlanSort().Targets : Selected is { } p ? _controller.PlanLayout(_controller.Only(p.Layout, ApplyPart)).Targets : []);

    void DrawMap()
    {
        var sorting = NavSort.IsChecked == true;
        var plan = Plan();
        MapPanel.Header = sorting ? "Preview: after sorting" : Selected is { } s ? $"Preview: {s.Name}" : "Your desktop now";

        var edited = Edits is not null;
        EditBar.Visibility = edited ? Visibility.Visible : Visibility.Collapsed;
        EditText.Text = View == "now" ? "Changed on the map only. Nothing has moved yet." : "Changed by hand. Applying uses your changes.";
        KeepEditsButton.Visibility = !sorting && Selected is not null ? Visibility.Visible : Visibility.Collapsed;
        MoveEditsButton.Visibility = View == "now" ? Visibility.Visible : Visibility.Collapsed;

        Map.Show(_controller.Setup, MapIcons(plan, sorting), _controller.Desktop.IconSize, [.. Folders(), .. sorting ? Areas() : []]);
        DrawGuideMap();
    }

    /// <summary>The desktop's icons at the places of a plan, in the colours of their groups when <paramref name="sorting"/>.</summary>
    List<MapIcon> MapIcons(Dictionary<string, Pt> plan, bool sorting)
    {
        var groups = Data.AllGroups.ToDictionary(g => g.Id);
        var other = Data.GroupOf(Category.Other);
        // Icons behind a tab are in the same spots as those of the open one.
        var behind = _controller.BehindTabs();
        return _controller.Desktop.Icons.Where(i => !behind.Contains(i.Key)).Select(i =>
        {
            var category = _controller.Kinds.TryGetValue(i.Key, out var k) ? groups.GetValueOrDefault(k.Category, other) : other;
            return new MapIcon(i.Key, i.Name, plan.GetValueOrDefault(i.Key, i.Pos), _controller.Images.GetValueOrDefault(i.Key),
                sorting ? DesktopMap.Frozen(category.Color) : null, sorting ? category.Name : "", _controller.IsPinned(i.Key));
        }).ToList();
    }

    IEnumerable<MapArea> Folders() => from f in Data.Folders let at = f.Bounds(_controller.Setup) where at is not null
        select new MapArea(f.Title, at.Value, DesktopMap.Frozen("#9A93B8"));

    List<MapArea> Areas()
    {
        var board = new Board(_controller.Setup, _controller.Desktop.Spacing, _controller.Desktop.IconSize);
        var result = new List<MapArea>();
        var tabs = _controller.FindTabs();
        foreach (var box in tabs)
            result.Add(new(string.Join(", ", box.Box.Groups.Select(g => Data.GroupOf(g).Name)), TabPlanner.Bounds(box.Place, board.GridOf(box.Place.ScreenId)!), DesktopMap.Frozen(Data.GroupOf(box.Shown).Color)));
        foreach (var pref in Data.Sort.Categories.Where(c => c is { Skip: false, Area: not null } && !tabs.Any(t => t.Box.Groups.Contains(c.Id))))
        {
            if (board.GridOf(pref.Area!.ScreenId) is not { } grid || pref.Area.Cells(grid).ToList() is not { Count: > 0 } cells) continue;
            Box a = grid.CellBox(new(cells.Min(c => c.Col), cells.Min(c => c.Row))), b = grid.CellBox(new(cells.Max(c => c.Col), cells.Max(c => c.Row)));
            var category = Data.GroupOf(pref.Id);
            result.Add(new(category.Name, new Box(a.X, a.Y, b.Right - a.X, b.Bottom - a.Y), DesktopMap.Frozen(category.Color)));
        }
        return result;
    }

    // ---- Changes by hand ----

    void DropIcon(string key, Pt at)
    {
        var plan = Plan();
        var desktop = _controller.Desktop with { Icons = _controller.Desktop.Icons.Select(i => i with { Pos = plan.GetValueOrDefault(i.Key, i.Pos) }).ToList() };
        var result = desktop.Icons.ToDictionary(i => i.Key, i => i.Pos, StringComparer.OrdinalIgnoreCase);
        var behind = _controller.BehindTabs();
        var moves = PlanEditor.Drop(desktop with { Icons = desktop.Icons.Where(i => !behind.Contains(i.Key)).ToList() }, key, at, _controller.Setup);
        if (desktop.Icons.FirstOrDefault(i => moves.ContainsKey(i.Key) && _controller.IsPinned(i.Key)) is { } pinned)
        {
            Say($"\"{pinned.Name}\" is pinned. Right-click it to let it go first", false);
            return;
        }
        foreach (var (moved, pos) in moves) result[moved] = pos;
        _edits = (View, _controller.Setup.Key, result);
        DrawMap();
    }

    void ResetEdits_Click(object s, RoutedEventArgs e) => ForgetEdits(View);

    void KeepEdits_Click(object s, RoutedEventArgs e)
    {
        if (Selected is not { } preset || Edits is not { } plan) return;
        _edits = null;
        _controller.SaveToPreset(preset, plan);
    }

    async void MoveEdits_Click(object s, RoutedEventArgs e)
    {
        if (Edits is { } plan) await Busy(async () => { if (await _controller.ApplyPlanAsync(plan, "Moved your icons")) ForgetEdits("now"); });
    }

    // ---- Areas ----

    void Area_Click(object s, RoutedEventArgs e)
    {
        if (Map.Drawing) { StopDrawing(); return; }
        Map.Drawing = true;
        AreaButton.Content = "Cancel";
        Say($"Drag a rectangle on the map for {Data.GroupOf(_group).Name}", false);
    }

    void StopDrawing()
    {
        Map.Drawing = false;
        AreaButton.Content = "Draw area";
    }

    void SetArea(Pt a, Pt b)
    {
        StopDrawing();
        var grid = new Board(_controller.Setup, _controller.Desktop.Spacing, _controller.Desktop.IconSize).GridAt(a);
        var pref = Data.Sort.Categories.Single(c => c.Id == _group);
        (pref.Area, pref.Skip) = (Area.Between(grid, a, b), false);
        SortChanged();
        Fill();
        var room = pref.Area.Cells(grid).Count();
        var count = _controller.Kinds.Values.Count(k => k.Category == _group);
        var name = Data.GroupOf(_group).Name;
        Say(count > room ? $"{name} has room for {room} there, the other {count - room} go elsewhere" : $"{name} has its own area now", false);
    }

    void ClearArea_Click(object s, RoutedEventArgs e)
    {
        Data.Sort.Categories.Single(c => c.Id == _group).Area = null;
        SortChanged();
        Fill();
    }

    // ---- Search ----

    void Find_Changed(object s, TextChangedEventArgs e)
    {
        var find = FindBox.Text.Trim();
        Map.Find = find;
        if (find.Length == 0) { Say("", false); return; }
        if (MapPages.Visibility != Visibility.Visible) NavPresets.IsChecked = true;

        var plan = Plan();
        var found = _controller.Desktop.Icons.Where(i => DesktopMap.Matches(i.Name, find)).ToList();
        if (found.Count != 1) { Say(found.Count == 0 ? $"No icon is called \"{find}\"" : $"{found.Count} icons match", false); return; }
        if (_controller.BehindTabs().Contains(found[0].Key)) { Say($"{found[0].Name}: behind the tab {Data.GroupOf(_controller.CategoryOf(found[0].Key)).Name}", false); return; }
        var grid = new Board(_controller.Setup, _controller.Desktop.Spacing, _controller.Desktop.IconSize).GridAt(plan.GetValueOrDefault(found[0].Key, found[0].Pos));
        var cell = grid.CellOf(plan.GetValueOrDefault(found[0].Key, found[0].Pos));
        Say($"{found[0].Name}: {grid.Screen.Name}, column {cell.Col + 1}, row {cell.Row + 1}", false);
    }

    void Find_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.Escape) FindBox.Text = ""; }
}
