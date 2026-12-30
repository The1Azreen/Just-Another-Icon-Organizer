using static IconOrganizer.Tests.TestData;

namespace IconOrganizer.Tests;

public class LayoutTests
{
    [Theory]
    [InlineData(23, 222, 0, 1)]
    [InlineData(2911, 1542, 19, 7)]
    public void Grid_matches_explorers_positions_on_the_main_screen(int x, int y, int col, int row)
    {
        var grid = new Grid(Main, Spacing, 192, 53);
        Assert.Equal(new Pt(x, y), grid.PosOf(new(col, row)));
        Assert.Equal(new Cell(col, row), grid.CellOf(new(x, y)));
    }

    [Theory]
    [InlineData(-2546, 2, 0, 0)]
    [InlineData(-2451, 140, 1, 1)]
    [InlineData(-266, 1244, 24, 9)]
    public void Grid_matches_explorers_positions_on_a_screen_with_another_scale(int x, int y, int col, int row)
    {
        var grid = new Grid(Side, Spacing, 192, 53);
        Assert.Equal(new Pt(x, y), grid.PosOf(new(col, row)));
        Assert.Equal(new Cell(col, row), grid.CellOf(new(x, y)));
    }

    [Fact]
    public void Same_screens_restore_exact_positions()
    {
        var saved = Save(Both, Icon("a", 23, 2), Icon("b", -2546, 2), Icon("free", 400, 333));
        var fit = LayoutFitter.Fit(saved, Both, Desktop(Icon("a", 175, 2), Icon("b", 327, 2), Icon("free", 479, 2)));
        Assert.True(fit.Exact);
        Assert.Equal(saved.Icons.ToDictionary(i => i.Key, i => i.Pos), fit.Targets);
    }

    [Fact]
    public void Icons_of_a_missing_screen_fill_gaps_without_overlap()
    {
        var saved = Save(Both, Icon("a", 23, 2), Icon("b", -2546, 2), Icon("c", -2546, 140));
        var fit = LayoutFitter.Fit(saved, MainOnly, Desktop([.. saved.Icons.Select(i => new DesktopIcon(i.Key, i.Name, new(0, 0)))]));
        Assert.Equal(new Pt(23, 2), fit.Targets[Icon("a", 0, 0).Key]);
        Assert.Equal(new Pt(23, 222), fit.Targets[Icon("b", 0, 0).Key]);
        Assert.Equal(new Pt(23, 442), fit.Targets[Icon("c", 0, 0).Key]);
    }

    [Fact]
    public void A_screen_on_another_port_or_side_is_recognised()
    {
        var moved = Side with { Id = @"\\?\DISPLAY#BBB0002#7&1&0&UID999#{x}", Bounds = new(3840, 0, 2560, 1440), Work = new(3840, 0, 2560, 1380) };
        var now = new DisplaySetup { Screens = [Main, moved] };
        var saved = Save(Both, Icon("b", -2451, 140));
        var fit = LayoutFitter.Fit(saved, now, Desktop(Icon("b", 23, 2)));
        Assert.Equal(new Pt(3840 + 14 + 95, 140), Assert.Single(fit.Targets).Value);
    }

    [Fact]
    public void Right_aligned_icons_stay_on_the_right_when_the_resolution_changes()
    {
        var small = Main with { Bounds = new(0, 0, 1920, 1080), Work = new(0, 0, 1920, 984) };
        var big = new Grid(Main, Spacing, 192, 53);
        var corner = big.PosOf(new(big.Cols - 1, 0));
        var fit = LayoutFitter.Fit(Save(MainOnly, Icon("r", corner.X, corner.Y)), new DisplaySetup { Screens = [small] }, Desktop(Icon("r", 23, 2)));
        var grid = new Grid(small, Spacing, 192, 53);
        Assert.Equal(grid.PosOf(new(grid.Cols - 1, 0)), Assert.Single(fit.Targets).Value);
    }

    [Fact]
    public void New_icons_make_room_and_removed_icons_are_counted()
    {
        var saved = Save(MainOnly, Icon("a", 23, 2), Icon("gone", 23, 222));
        var fit = LayoutFitter.Fit(saved, MainOnly, Desktop(Icon("a", 175, 2), Icon("new", 23, 2)));
        Assert.Equal(1, fit.Missing);
        Assert.Equal(new Pt(23, 2), fit.Targets[Icon("a", 0, 0).Key]);
        Assert.NotEqual(new Pt(23, 2), fit.Targets[Icon("new", 0, 0).Key]);
    }

    [Fact]
    public void Icons_are_found_again_after_the_desktop_folder_moved()
    {
        var saved = Save(MainOnly, Icon("a", 23, 442));
        var fit = LayoutFitter.Fit(saved, MainOnly, Desktop(new DesktopIcon(@"D:\OneDrive\Desktop\a.lnk", "a", new(23, 2))));
        Assert.Equal(new Pt(23, 442), fit.Targets[@"D:\OneDrive\Desktop\a.lnk"]);
    }

    static (DesktopSnapshot, Dictionary<string, string>) Mixed(int games, int dev, int files)
    {
        var icons = new List<DesktopIcon>();
        var categories = new Dictionary<string, string>();
        foreach (var (category, count) in new[] { ("games", games), ("dev", dev), ("files", files) })
            for (var i = 0; i < count; i++)
            {
                var icon = Icon($"{category}{i:000}", 23, 2);
                icons.Add(icon);
                categories[icon.Key] = category;
            }
        return (Desktop([.. icons]), categories);
    }

    static SortOptions Options(Action<SortOptions>? change = null)
    {
        var o = new SortOptions();
        o.Normalize(Category.BuiltIn);
        change?.Invoke(o);
        return o;
    }

    [Theory]
    [InlineData(SortFlow.Columns, false, 10, 12, 3)]
    [InlineData(SortFlow.Rows, true, 10, 12, 3)]
    [InlineData(SortFlow.Columns, false, 100, 80, 40)]  // only fits when packed tightly
    [InlineData(SortFlow.Rows, false, 180, 100, 120)]   // spills onto the second screen
    public void Sorting_places_every_icon_in_its_own_cell(SortFlow flow, bool right, int games, int dev, int files)
    {
        var (desktop, categories) = Mixed(games, dev, files);
        var plan = SmartSorter.Plan(desktop, categories, Options(o => { o.Flow = flow; o.FromRight = right; }), Both);
        Assert.Equal(0, plan.Unplaced);
        Assert.Equal(desktop.Icons.Count, plan.Targets.Count);
        Assert.Equal(desktop.Icons.Count, plan.Targets.Values.Distinct().Count());
    }

    [Fact]
    public void Groups_get_their_own_columns_and_chosen_screen()
    {
        var (desktop, categories) = Mixed(2, 2, 1);
        var plan = SmartSorter.Plan(desktop, categories, Options(o => o.Categories.Single(c => c.Id == "games").ScreenId = Side.Id), Both);
        Assert.True(plan.Targets[Icon("games000", 0, 0).Key].X < 0);
        Assert.Equal(23, plan.Targets[Icon("dev001", 0, 0).Key].X);
        Assert.Equal(23 + 2 * 152, plan.Targets[Icon("files000", 0, 0).Key].X);
    }

    [Fact]
    public void Skipped_categories_keep_their_spot()
    {
        var (desktop, categories) = Mixed(1, 3, 0);
        var plan = SmartSorter.Plan(desktop, categories, Options(o => o.Categories.Single(c => c.Id == "games").Skip = true), Both);
        Assert.False(plan.Targets.ContainsKey(Icon("games000", 0, 0).Key));
        Assert.DoesNotContain(new Pt(23, 2), plan.Targets.Values);
    }
}
