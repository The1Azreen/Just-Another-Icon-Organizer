using System.Security.AccessControl;
using System.Security.Principal;
using IconOrganizer.Shell;
using static IconOrganizer.Tests.TestData;

namespace IconOrganizer.Tests;

/// <summary>Areas, sort orders, map edits, preset files, clean-up, automation and boxes.</summary>
public class FeatureTests
{
    static SortOptions Options(Action<SortOptions>? change = null)
    {
        var o = new SortOptions();
        o.Normalize(Category.BuiltIn);
        change?.Invoke(o);
        return o;
    }

    static CategoryPref Pref(SortOptions o, string id) => o.Categories.Single(c => c.Id == id);
    static string Kind(string key) => key.Contains("game") ? "games" : key.Contains("dev") ? "dev" : "other";
    static Dictionary<string, string> Kinds(DesktopSnapshot d) => d.Icons.ToDictionary(i => i.Key, i => Kind(i.Key));
    static DesktopIcon[] Icons(string name, int count) => Enumerable.Range(0, count).Select(n => Icon($"{name}{n:00}", 23, 2)).ToArray();
    static readonly Grid MainGrid = new(Main, Spacing, 192, 53), SideGrid = new(Side, Spacing, 192, 53);

    // ---- Areas and order ----

    [Fact]
    public void A_group_stays_in_its_area_and_others_stay_out()
    {
        var area = Area.Between(MainGrid, MainGrid.PosOf(new(0, 0)), MainGrid.PosOf(new(1, 2)));
        var desktop = Desktop([.. Icons("game", 4), .. Icons("dev", 20)]);
        var plan = SmartSorter.Plan(desktop, Kinds(desktop), Options(o => Pref(o, "games").Area = area), Both);
        var cells = area.Cells(MainGrid).Select(MainGrid.PosOf).ToHashSet();
        Assert.Equal(6, cells.Count);
        Assert.All(plan.Targets, t => Assert.Equal(Kind(t.Key) == "games", cells.Contains(t.Value)));
        Assert.Equal(24, plan.Targets.Values.Distinct().Count());
    }

    [Fact]
    public void Icons_that_dont_fit_their_area_go_elsewhere()
    {
        var area = Area.Between(SideGrid, SideGrid.PosOf(new(24, 8)), SideGrid.PosOf(new(25, 9)));
        var desktop = Desktop(Icons("game", 7));
        var plan = SmartSorter.Plan(desktop, Kinds(desktop), Options(o => Pref(o, "games").Area = area), Both);
        Assert.Equal(0, plan.Unplaced);
        Assert.Equal(7, plan.Targets.Values.Distinct().Count());
        Assert.Equal(4, plan.Targets.Values.Count(area.Cells(SideGrid).Select(SideGrid.PosOf).Contains));
    }

    [Fact]
    public void An_area_on_a_missing_screen_is_ignored()
    {
        var area = Area.Between(SideGrid, SideGrid.PosOf(new(0, 0)), SideGrid.PosOf(new(3, 3)));
        var desktop = Desktop(Icons("game", 3));
        var plan = SmartSorter.Plan(desktop, Kinds(desktop), Options(o => Pref(o, "games").Area = area), MainOnly);
        Assert.Equal(new Pt(23, 2), plan.Targets[desktop.Icons[0].Key]);
    }

    [Fact]
    public void A_new_icon_goes_into_the_area_of_its_group()
    {
        var area = Area.Between(MainGrid, MainGrid.PosOf(new(5, 5)), MainGrid.PosOf(new(6, 6)));
        var spot = NewIconPlacer.FindSpot("game", "games", Desktop(Icon("dev", 23, 2)), Kind, Options(o => Pref(o, "games").Area = area), Both);
        Assert.Equal(MainGrid.PosOf(new(5, 5)), spot);
    }

    [Fact]
    public void Heavier_icons_come_first_and_ties_go_by_name()
    {
        var desktop = Desktop(Icon("game a", 0, 0), Icon("game b", 0, 0), Icon("game c", 0, 0));
        var plan = SmartSorter.Plan(desktop, Kinds(desktop), Options(), Both, i => i.Name == "game c" ? 5 : 0);
        Assert.Equal(["game c", "game a", "game b"], desktop.Icons.OrderBy(i => plan.Targets[i.Key].Y).Select(i => i.Name));
    }

    [Fact]
    public void Usage_names_are_decoded() => Assert.Equal(@"C:\Games\a1.lnk", UsageCounts.Rot13(@"P:\Tnzrf\n1.yax"));

    // ---- Dragging on the map ----

    [Fact]
    public void Dropping_on_a_free_cell_moves_and_on_an_icon_swaps()
    {
        var desktop = Desktop(Icon("a", 23, 2), Icon("b", 23, 222));
        var free = PlanEditor.Drop(desktop, Icon("a", 0, 0).Key, new(-2440, 150), Both);
        Assert.Equal(new Pt(-2451, 140), Assert.Single(free).Value);
        var swap = PlanEditor.Drop(desktop, Icon("a", 0, 0).Key, new(30, 230), Both);
        Assert.Equal(new Pt(23, 222), swap[Icon("a", 0, 0).Key]);
        Assert.Equal(new Pt(23, 2), swap[Icon("b", 0, 0).Key]);
    }

    // ---- Preset files ----

    [Fact]
    public void Exported_presets_can_be_imported_and_hold_no_folder_names()
    {
        var icon = new DesktopIcon(@"C:\Users\somebody\Desktop\Steam.lnk", "Steam", new(23, 442));
        var json = PresetFile.Export([new Preset { Name = "Work", Layout = Save(Both, icon) }]);
        Assert.DoesNotContain("somebody", json);

        var back = Assert.Single(PresetFile.Import(json, ["work"]));
        Assert.Equal("Work (2)", back.Name);
        var fit = LayoutFitter.Fit(back.Layout, Both, Desktop(Icon("Steam", 23, 2)));
        Assert.Equal(new Pt(23, 442), Assert.Single(fit.Targets).Value);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("{\"kind\":\"something else\",\"presets\":[]}")]
    public void Other_files_are_refused(string json) => Assert.Throws<InvalidDataException>(() => PresetFile.Import(json, []));

    // ---- Clean-up ----

    [Fact]
    public void Broken_and_duplicate_shortcuts_are_found()
    {
        static AppInfo Lnk(string name, string target, string args = "") => new() { Key = $@"C:\D\{name}.lnk", Name = name, Target = target, Arguments = args };
        var found = ClutterFinder.Find([
            Lnk("Filezilla", @"C:\FZ\filezilla.exe"), Lnk("FileZilla Client", @"c:\fz\FileZilla.exe"),
            Lnk("Docs", @"C:\chrome.exe", "--app=1"), Lnk("Sheets", @"C:\chrome.exe", "--app=2"),
            Lnk("Old game", @"C:\gone.exe"), Lnk("No target", ""),
            new() { Key = @"C:\D\folder", Name = "folder", IsFolder = true },
        ], t => t.Contains("gone"));
        Assert.Equal(["Old game", "Filezilla", "FileZilla Client"], found.Select(f => f.Name));
        Assert.Equal([0, 1, 1], found.Select(f => f.Group));
    }

    [Fact]
    public void Only_files_that_are_certainly_gone_count_as_missing()
    {
        Assert.True(ClutterFinder.IsMissing(Path.Combine(Path.GetTempPath(), "jaio-none", "x.exe")));
        Assert.False(ClutterFinder.IsMissing(Environment.ProcessPath!));
        Assert.False(ClutterFinder.IsMissing(@"\\server\share\x.exe"));
        Assert.False(ClutterFinder.IsMissing("steam://rungameid/1"));
    }

    /// <summary>Like WindowsApps, where Windows says that a file doesn't exist when it only may not be seen.</summary>
    [Fact]
    public void A_file_in_a_folder_we_may_not_open_doesnt_count_as_missing()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "jaio-" + Guid.NewGuid().ToString("N")));
        var file = Path.Combine(folder.FullName, "App_1.0", "x.exe");
        Assert.True(ClutterFinder.IsMissing(file));
        var no = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var access = folder.GetAccessControl();
        access.AddAccessRule(no);
        folder.SetAccessControl(access);
        try { Assert.False(ClutterFinder.IsMissing(file)); }
        finally
        {
            access.RemoveAccessRule(no);
            folder.SetAccessControl(access);
            folder.Delete(true);
        }
    }

    // ---- Automation ----

    static readonly DateTime Noon = new(2026, 1, 1, 12, 0, 0);

    [Fact]
    public void Apps_trigger_when_they_start_and_stop_but_not_when_already_running()
    {
        var auto = new Automation();
        var obs = new Trigger { App = "obs64" };
        Assert.Empty(auto.Check([obs], _ => true, Noon));
        Assert.True(Assert.Single(auto.Check([obs], _ => false, Noon)).Ended);
        Assert.False(Assert.Single(auto.Check([obs], _ => true, Noon)).Ended);
        Assert.Empty(auto.Check([obs], _ => true, Noon));
        obs.App = "blender";
        Assert.Empty(auto.Check([obs], _ => false, Noon));
    }

    [Fact]
    public void Times_trigger_once_and_only_the_latest_after_sleep()
    {
        var auto = new Automation();
        Trigger one = new() { Kind = TriggerKind.Time, Time = new(13, 0) }, late = new() { Kind = TriggerKind.Time, Time = new(23, 0) };
        Assert.Empty(auto.Check([one, late], _ => false, Noon));
        Assert.Same(one, Assert.Single(auto.Check([one, late], _ => false, Noon.AddMinutes(60))).Trigger);
        Assert.Empty(auto.Check([one, late], _ => false, Noon.AddMinutes(61)));
        Assert.Same(late, Assert.Single(auto.Check([one, late], _ => false, Noon.AddHours(20))).Trigger);
    }

    // ---- Boxes ----

    [Fact]
    public void Each_group_gets_a_box_without_foreign_icons()
    {
        // Two columns of games with a gap below the second, and one dev icon next to them.
        var icons = Enumerable.Range(0, 12).Select(n => new DesktopIcon($"game{n}", "", MainGrid.PosOf(new(n / 9, n % 9))))
            .Append(new("dev", "", MainGrid.PosOf(new(3, 0)))).ToArray();
        var boxes = GroupBoxes.Find(Desktop(icons), Kind, Options(), Both);
        Assert.Equal(new Box(0, 0, 304, 1980), boxes.Single(b => b.Category == "games").Bounds);
        Assert.Equal(new Box(456, 0, 152, 220), boxes.Single(b => b.Category == "dev").Bounds);
    }

    [Fact]
    public void A_foreign_icon_splits_the_box()
    {
        DesktopIcon At(string key, int col, int row) => new(key, "", MainGrid.PosOf(new(col, row)));
        var boxes = GroupBoxes.Find(Desktop(At("game1", 0, 0), At("game2", 0, 1), At("dev", 0, 2), At("game3", 0, 3), At("game4", 0, 4), At("game5", 9, 5)),
            Kind, Options(), Both).Where(b => b.Category == "games").ToList();
        Assert.Equal(2, boxes.Count);  // and the lone fifth game gets none
        Assert.All(boxes, b => Assert.Equal(440, b.Bounds.H));
    }
}
