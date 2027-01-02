using System.IO.Compression;
using static IconOrganizer.Tests.TestData;

namespace IconOrganizer.Tests;

/// <summary>A pretend desktop that behaves like Explorer, with apps that the classifier knows.</summary>
public abstract class PretendDesktop : IDisposable
{
    protected readonly string Folder = Path.Combine(Path.GetTempPath(), "jaio-" + Guid.NewGuid().ToString("N"));
    protected DisplaySetup Screens = Both;
    protected DateTime Now = new(2026, 1, 5, 12, 0, 0);
    protected bool Snap = true, Broken;
    protected DesktopSnapshot Real;
    protected Controller App;

    protected static readonly Grid Cells = new(Main, Spacing, 192, 53);
    protected static DesktopIcon At(string name, int col, int row) => Icon(name, Cells.PosOf(new(col, row)).X, Cells.PosOf(new(col, row)).Y);

    // Two chat apps, three browsers and something that belongs nowhere.
    protected static readonly DesktopIcon Discord = At("Discord", 1, 1), Telegram = At("Telegram", 1, 2), Firefox = At("Firefox", 6, 1), Vivaldi = At("Vivaldi", 6, 2), Opera = At("Opera", 6, 3), Odd = At("Zzz", 2, 1);
    protected static readonly string[] Chat = [Discord.Key, Telegram.Key], Web = [Firefox.Key, Vivaldi.Key, Opera.Key];

    protected PretendDesktop()
    {
        Real = Desktop(Discord, Telegram, Firefox, Vivaldi, Opera, Odd);
        App = Start();
    }

    protected Controller Start() => new(new Store(Folder), false, new Platform(() => Screens, () => Broken ? throw new InvalidOperationException("Explorer is gone") : Real with { SnapToGrid = Snap }, Move, () => false, () => Now)
        { SetSnapToGrid = on => Snap = on });

    protected void Move(IReadOnlyDictionary<string, Pt> targets) => Real = Real with
    {
        Icons = Real.Icons.Select(i => !targets.TryGetValue(i.Key, out var p) ? i : i with { Pos = Snap && !OnScreen(p) ? new(3671, 2) : p }).ToList(),
    };

    protected bool OnScreen(Pt p) => Screens.Screens.Any(s => s.Bounds.Contains(p));
    protected Pt Pos(string key) => Real.Icons.Single(i => i.Key == key).Pos;
    protected bool Hidden(params string[] keys) => keys.All(k => !OnScreen(Pos(k)));
    protected bool Visible(params string[] keys) => keys.All(k => OnScreen(Pos(k)));

    /// <summary>No two icons that can be seen are on top of each other.</summary>
    protected void NothingOverlaps()
    {
        var seen = Real.Icons.Where(i => OnScreen(i.Pos)).Select(i => i.Pos).ToList();
        Assert.Equal(seen.Count, seen.Distinct().Count());
    }

    protected async Task Wait(int seconds)
    {
        for (var i = 0; i < seconds; i++) { Now = Now.AddSeconds(1); await App.TickAsync(); }
    }

    protected static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }

    public void Dispose()
    {
        Broken = false;
        App.Dispose();
        Remove(Folder);
        GC.SuppressFinalize(this);
    }
}

public sealed class TabTests : PretendDesktop
{
    TabBox _box = new();

    async Task Share(params string[] groups)
    {
        App.Data.ShowBoxes = true;
        await App.RefreshAsync();
        _box = App.AddTabs();
        foreach (var g in groups.Length == 0 ? ["chat", "internet"] : groups) await App.SetTabAsync(_box, g, true);
        _box = App.Data.Tabs.Single();
    }

    GroupBox Box() => App.FindBoxes(App.Desktop).Single(b => b.Tabs is not null);
    bool InBox(IEnumerable<string> keys) => keys.All(k => Box().Bounds.Contains(App.Desktop.Icons.Single(i => i.Key == k).Pos));

    [Fact]
    public async Task Groups_share_a_box_and_a_click_changes_between_them()
    {
        await Share();
        Assert.Equal(["chat", "internet"], Box().Tabs!);
        Assert.True(Visible(Chat) && Hidden(Web) && Visible(Odd.Key));
        Assert.Equal(Discord.Pos, Pos(Discord.Key));
        Assert.False(Box().Bounds.Contains(Pos(Odd.Key)));  // it made room
        NothingOverlaps();
        var spots = Chat.Select(Pos).ToList();

        await App.ShowTabAsync("internet");
        Assert.True(Hidden(Chat) && Visible(Web) && InBox(Web));
        Assert.Equal("internet", Box().Category);
        NothingOverlaps();

        await App.ShowTabAsync("chat");
        Assert.Equal(spots, Chat.Select(Pos));
        Assert.Single(App.FindBoxes(App.Desktop));
    }

    [Fact]
    public async Task Undo_takes_the_tabs_away_again()
    {
        var before = Real.Icons;
        await Share("chat", "internet");
        await App.UndoAsync();
        await Until(() => Visible(Web));
        Assert.Equal(before, Real.Icons);
        Assert.Null(App.Data.Tabs.Single().Place);
        Assert.True(Snap);
    }

    [Fact]
    public async Task Removing_the_tabs_gives_every_icon_a_spot_and_undo_brings_them_back()
    {
        await Share();
        await App.RemoveTabsAsync(_box);
        await Until(() => Visible([.. Chat, .. Web]));
        Assert.Empty(App.Data.Tabs);
        NothingOverlaps();
        await App.UndoAsync();
        Assert.True(Hidden(Web) && Visible(Chat));
        await App.ShowTabAsync("internet");
        Assert.True(InBox(Web));
        NothingOverlaps();
    }

    [Theory]
    [InlineData("boxes")]
    [InlineData("untick")]
    [InlineData("hide")]
    [InlineData("unbox")]
    public async Task Nothing_stays_hidden_without_its_tab(string how)
    {
        await Share();
        if (how == "boxes") App.Data.ShowBoxes = false;
        if (how == "untick") await App.SetTabAsync(_box, "internet", false);
        if (how == "hide") { App.Data.Sort.Categories.Single(c => c.Id == "internet").Hidden = true; App.GroupsChanged(); }
        if (how == "unbox") App.Data.Boxes.Hidden.Add("internet");
        await App.UnrollLooseAsync();
        await Until(() => Visible([.. Chat, .. Web]));
        NothingOverlaps();
    }

    [Fact]
    public async Task The_tabs_keep_their_labels_when_other_boxes_have_none()
    {
        await Share();
        App.Data.Boxes.Label = BoxLabel.None;
        await App.ToggleRollAsync(Box());
        await App.UnrollLooseAsync();
        Assert.True(Hidden([.. Chat, .. Web]));
    }

    [Fact]
    public async Task A_rolled_up_box_opens_with_another_tab()
    {
        await Share();
        await App.ToggleRollAsync(Box());
        Assert.True(Hidden([.. Chat, .. Web]));
        await App.ShowTabAsync("internet");
        Assert.True(Hidden(Chat) && Visible(Web));
        await App.ShowTabAsync("chat");
        Assert.True(Visible(Chat) && Hidden(Web));
    }

    [Fact]
    public async Task Sorting_fills_the_box_for_every_tab()
    {
        await Share();
        await App.ApplySortAsync();
        Assert.True(InBox([.. Chat, .. Web]) && Hidden(Web));
        Assert.False(Box().Bounds.Contains(Pos(Odd.Key)));
        NothingOverlaps();
        var plan = App.PlanSort().Targets;
        Assert.Equal(plan[Discord.Key], plan[Firefox.Key]);  // both are the first of their group
    }

    [Fact]
    public async Task A_preset_from_before_puts_groups_in_the_box()
    {
        await App.RefreshAsync();
        var preset = (await App.SavePresetAsync("old"))!;
        await Share();
        await App.ApplyPresetAsync(preset);
        Assert.True(InBox([.. Chat, .. Web]) && Hidden(Web));
        NothingOverlaps();
    }

    [Fact]
    public async Task Moving_the_box_takes_every_tab_along()
    {
        await Share();
        await App.ShowTabAsync("internet");
        var spots = Web.Concat(Chat).ToDictionary(k => k, k => App.Desktop.Icons.Single(i => i.Key == k).Pos);
        var old = Box().Bounds;
        await App.MoveGroupAsync(Box(), new(Cells.CellW * 9, Cells.CellH * 2));
        Assert.Equal((old.W, old.H), (Box().Bounds.W, Box().Bounds.H));
        Assert.All(spots, s => Assert.Equal(new Pt(s.Value.X + Cells.CellW * 9, s.Value.Y + Cells.CellH * 2), App.Desktop.Icons.Single(i => i.Key == s.Key).Pos));
        await App.ShowTabAsync("chat");
        Assert.True(InBox(Chat) && Visible(Chat));
        await App.UndoAsync();
        Assert.Equal(old, Box().Bounds);
        Assert.Equal(Discord.Pos, Pos(Discord.Key));
        NothingOverlaps();
    }

    [Fact]
    public async Task Moving_to_the_other_screen_keeps_everything_in_the_box()
    {
        await Share();
        await App.MoveGroupAsync(Box(), new(-3000, 0));
        Assert.Equal(Side.Id, Box().ScreenId);
        Assert.True(InBox([.. Chat, .. Web]) && Side.Bounds.Contains(Pos(Discord.Key)));
        NothingOverlaps();
    }

    [Fact]
    public async Task Closing_and_starting_again_keeps_the_places_in_the_box()
    {
        await Share();
        var homes = App.Desktop.Icons;
        App.Dispose();
        Assert.True(Visible([.. Chat, .. Web]) && Snap);
        NothingOverlaps();
        App = Start();
        await App.RefreshAsync();
        await App.ResumeRolledAsync();
        Assert.True(Hidden(Web) && Visible(Chat));
        await App.RefreshAsync();
        Assert.Equal(homes, App.Desktop.Icons);
    }

    [Fact]
    public async Task After_being_killed_the_tabs_still_work()
    {
        await Share();
        var homes = App.Desktop.Icons;
        var next = Start();  // the first one never closed properly
        await next.RefreshAsync();
        await next.ResumeRolledAsync();
        Assert.Equal(homes, next.Desktop.Icons);
        await next.ShowTabAsync("internet");
        Assert.True(Visible(Web) && Hidden(Chat));
        next.Data.Tabs.Clear();
        await next.UnrollLooseAsync();
        Assert.True(Visible([.. Chat, .. Web]));
        NothingOverlaps();
        next.Dispose();
    }

    [Fact]
    public async Task Another_screen_can_go_and_come_back()
    {
        await Share();
        await App.MoveGroupAsync(Box(), new(-3000, 0));
        await Wait(40);
        var homes = App.Desktop.Icons;
        Screens = MainOnly;
        App.Data.OnNewSetup = NewSetupAction.FitPrevious;
        App.DisplayChanged();
        await Wait(40);
        Assert.True(Visible([.. Chat, .. Web]));  // the box is on the other screen
        NothingOverlaps();
        Screens = Both;
        App.DisplayChanged();
        await Wait(40);
        Assert.True(Hidden(Web) && Visible(Chat));
        Assert.Equal(homes, App.Desktop.Icons);
        NothingOverlaps();
    }

    [Fact]
    public async Task A_page_shows_only_its_own_tabs()
    {
        await Share();
        var page = App.AddPage();
        page.Groups.Add("internet");
        await App.ShowPageAsync(page);
        Assert.True(Visible(Web) && Hidden([.. Chat, Odd.Key]));
        Assert.Equal(["internet"], Box().Tabs!);
        await App.ShowPageAsync(null);
        Assert.True(Hidden(Web) && Visible([.. Chat, Odd.Key]));
        NothingOverlaps();
    }

    [Fact]
    public async Task Pinned_icons_dont_hide()
    {
        await App.RefreshAsync();
        await App.TogglePinAsync(Firefox.Key);
        await Share();
        Assert.Equal(Firefox.Pos, Pos(Firefox.Key));
        Assert.True(Hidden(Vivaldi.Key, Opera.Key));
    }

    [Fact]
    public async Task New_icons_go_behind_their_tab_and_the_box_grows()
    {
        await Share();
        await Wait(40);
        var said = new List<string>();
        App.Said += (text, _) => said.Add(text);
        Real = Real with { Icons = [.. Real.Icons, At("Google Chrome", 15, 3)] };
        await Wait(40);
        var key = Real.Icons[^1].Key;
        Assert.True(Hidden(key) && InBox([key]));
        Assert.Contains(said, s => s.Contains("in the tab"));

        var room = Box().Bounds;
        Real = Real with { Icons = [.. Real.Icons, .. new[] { "Brave", "Microsoft Edge", "Tor Browser", "Waterfox", "LibreWolf", "Chromium", "Firefox Nightly" }.Select((n, i) => At(n, 15 + i, 5))] };
        await Wait(60);
        Assert.True(Box().Bounds.H * Box().Bounds.W > room.H * room.W);
        Assert.True(InBox(Real.Icons.Where(i => App.CategoryOf(i.Key) == "internet").Select(i => i.Key)));
        NothingOverlaps();
    }

    [Fact]
    public async Task Nothing_vanishes_while_its_name_is_typed()
    {
        await Share();
        await Wait(40);
        Real = Real with { Renaming = true, Icons = [.. Real.Icons, At("Google Chrome", 15, 3)] };
        await App.RefreshAsync();
        await Wait(40);
        Assert.True(Visible(Real.Icons[^1].Key));
        Real = Real with { Renaming = false };
        await Wait(40);
        Assert.True(Hidden(Real.Icons[^1].Key));
    }

    [Fact]
    public async Task When_Explorer_is_gone_the_tabs_stay_as_they_were()
    {
        await Share();
        Broken = true;
        await App.SetTabAsync(_box, "internet", false);
        Broken = false;
        Assert.Equal(["chat", "internet"], App.Data.Tabs.Single().Groups);
        await App.ShowTabAsync("internet");
        Assert.True(Visible(Web) && Hidden(Chat));
    }

    [Fact]
    public async Task Deleting_a_group_takes_its_tab_away()
    {
        await App.RefreshAsync();
        var mine = App.AddGroup();
        mine.Rules[0].Text = "Zzz";
        App.GroupsChanged();
        await Share("chat", mine.Id);
        Assert.True(Hidden(Odd.Key));
        App.DeleteGroup(mine);
        await Until(() => Visible(Odd.Key));
        Assert.Equal(["chat"], App.Data.Tabs.Single().Groups);
        NothingOverlaps();
    }

    [Fact]
    public async Task Shortcuts_and_commands_open_tabs()
    {
        await Share();
        Assert.Contains(App.Actions, a => a == ("tab:internet", "Open the tab Internet"));
        var next = App.Actions.Single(a => a.Action.StartsWith("tabs:")).Action;
        await App.DoAsync(next);
        Assert.True(Visible(Web) && Hidden(Chat));
        await App.DoAsync(next);
        Assert.True(Visible(Chat) && Hidden(Web));
        await App.DoAsync("tab:internet");
        Assert.True(Visible(Web) && Hidden(Chat));

        // Also when it was open already, but rolled up.
        await App.ToggleRollAsync(Box());
        Assert.True(Hidden(Web));
        await App.DoAsync("tab:internet");
        Assert.True(Visible(Web) && Hidden(Chat));

        Assert.Equal((true, "Opened the tab Chat"), await App.RunAsync(new("tab", "chat")));
        Assert.Equal((true, "Opened the tab Internet"), await App.RunAsync(new("tab", "next")));
        Assert.Equal((false, "There is no tab called \"Games\""), await App.RunAsync(new("tab", "Games")));
        Assert.Equal(new Command("tab", "Chat"), Command.Parse(["--tab", "Chat"]));
        NothingOverlaps();

        var page = App.AddPage();
        page.Groups.Add("chat");
        await App.ShowPageAsync(page);
        Assert.False((await App.RunAsync(new("tab", "internet"))).Ok);
        Assert.False((await App.RunAsync(new("tab", "next"))).Ok);
        await App.ShowPageAsync(null);
        App.Data.ShowBoxes = false;
        Assert.False((await App.RunAsync(new("tab", "chat"))).Ok);
        await App.RemoveTabsAsync(_box);
        Assert.DoesNotContain(App.Actions, a => a.Action.StartsWith("tab"));
    }

    [Theory]
    [InlineData(6, 3, 2)]
    [InlineData(9, 3, 3)]
    [InlineData(20, 3, 7)]
    [InlineData(40, 5, 9)]
    [InlineData(100000, 25, 9)]
    public void A_box_grows_as_far_as_the_screen_allows(int icons, int cols, int rows)
    {
        var start = TabPlanner.Start(Cells, null, 2, 6);
        var grown = TabPlanner.Grow(start, Cells, icons).Cells(Cells).ToList();
        Assert.Equal((cols, rows), (grown.Max(c => c.Col) - grown.Min(c => c.Col) + 1, grown.Max(c => c.Row) - grown.Min(c => c.Row) + 1));
    }
}

public sealed class BackupTests : PretendDesktop
{
    string File(string name) => Path.Combine(Folder, name);

    [Fact]
    public async Task A_backup_brings_everything_back()
    {
        await App.RefreshAsync();
        await App.SavePresetAsync("Work");
        var group = App.AddGroup();
        App.Data.Theme = "nier";
        App.Data.Pinned.Add(Odd.Key);
        App.Data.Hotkeys["sort"] = "Ctrl+Alt+S";
        await Wait(40);
        App.BackUp(File("x.zip"));

        App.DeletePreset(App.Data.Presets[0]);
        App.DeleteGroup(group);
        App.Data.Theme = "";
        App.Data.Pinned.Clear();
        App.Data.Hotkeys.Clear();
        Move(new Dictionary<string, Pt> { [Discord.Key] = Cells.PosOf(new(20, 5)) });
        await App.RestoreAsync(File("x.zip"), moveIcons: true);

        Assert.Equal("Work", App.Data.Presets.Single().Name);
        Assert.Equal(group.Id, App.Data.Groups.Single().Id);
        Assert.Equal(("nier", "Ctrl+Alt+S"), (App.Data.Theme, App.Data.Hotkeys["sort"]));
        Assert.Contains(Odd.Key.ToUpperInvariant(), App.Data.Pinned);
        Assert.Equal(Discord.Pos, Pos(Discord.Key));
        // It is on disk too, and so is what was there before.
        Assert.Equal("Work", new Store(Folder).Load().Presets.Single().Name);
        var kept = Assert.Single(Directory.GetFiles(App.BackupFolder, "before-restoring-*.zip"));
        Assert.Empty(Backup.Read(kept).Data.Presets);
    }

    [Fact]
    public async Task Icons_stay_when_they_shouldnt_move_and_hidden_ones_come_back()
    {
        await App.RefreshAsync();
        await Wait(40);
        App.BackUp(File("x.zip"));
        App.Data.ShowBoxes = true;
        await App.RefreshAsync();
        await App.ToggleRollAsync(App.FindBoxes(App.Desktop).Single(b => b.Category == "chat"));
        Assert.True(Hidden(Chat));
        Move(new Dictionary<string, Pt> { [Firefox.Key] = Cells.PosOf(new(20, 5)) });
        await App.RestoreAsync(File("x.zip"), moveIcons: false);
        Assert.True(Visible(Chat) && Snap);
        Assert.False(App.Data.ShowBoxes);
        Assert.Equal(Cells.PosOf(new(20, 5)), Pos(Firefox.Key));
        Assert.Empty(App.Data.Rolled.Home);
    }

    [Fact]
    public async Task A_backup_made_with_hidden_icons_knows_where_they_belong()
    {
        App.Data.ShowBoxes = true;
        await App.RefreshAsync();
        var box = App.AddTabs();
        await App.SetTabAsync(box, "chat", true);
        await App.SetTabAsync(box, "internet", true);
        await Wait(40);
        var homes = App.Desktop.Icons;
        App.BackUp(File("x.zip"));
        await App.RemoveTabsAsync(box);
        await App.RestoreAsync(File("x.zip"), moveIcons: true);
        Assert.True(Hidden(Web) && Visible(Chat));
        Assert.Equal(homes, App.Desktop.Icons);
        NothingOverlaps();
    }

    [Fact]
    public async Task Wallpapers_that_are_gone_come_out_of_the_backup()
    {
        await App.RefreshAsync();
        var preset = (await App.SavePresetAsync("x"))!;
        var picture = File("sky.png");
        System.IO.File.WriteAllText(picture, "stars");
        await App.KeepWallpaperAsync(preset, picture);
        App.BackUp(File("x.zip"));
        Assert.Equal(picture, Backup.Read(File("x.zip")).Data.Presets[0].Layout.Wallpaper![""]);
        await App.RestoreAsync(File("x.zip"), false);
        Assert.Equal(picture, App.Data.Presets[0].Layout.Wallpaper![""]);  // still there, so nothing is copied
        System.IO.File.Delete(picture);
        await App.RestoreAsync(File("x.zip"), false);
        var copy = App.Data.Presets[0].Layout.Wallpaper![""];
        Assert.Equal(Path.Combine(Folder, "wallpapers"), Path.GetDirectoryName(copy));
        Assert.Equal("stars", System.IO.File.ReadAllText(copy));
    }

    [Theory]
    [InlineData("text")]
    [InlineData("zip")]
    [InlineData("kind")]
    [InlineData("newer")]
    [InlineData("empty")]
    [InlineData("null")]
    public async Task Other_files_change_nothing(string what)
    {
        await App.RefreshAsync();
        await App.SavePresetAsync("Work");
        var file = File("x.zip");
        if (what == "text") System.IO.File.WriteAllText(file, "hello");
        else
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Create))
            {
                void Add(string name, string text) { using var w = new StreamWriter(zip.CreateEntry(name).Open()); w.Write(text); }
                if (what == "zip") Add("readme.txt", "hello");
                else Add("backup.json", $$"""{"kind":"{{(what == "kind" ? "other" : "just-another-icon-organizer-backup")}}","version":{{(what == "newer" ? 99 : 1)}},"made":"2026-01-01T00:00:00"}""");
                if (what == "null") Add("data.json", """{"presets":null,"overrides":null}""");
            }
        await Assert.ThrowsAsync<InvalidDataException>(() => App.RestoreAsync(file, true));
        Assert.Equal("Work", App.Data.Presets.Single().Name);
    }

    [Fact]
    public async Task A_copy_is_kept_every_week()
    {
        string[] Copies() => Directory.Exists(App.BackupFolder) ? [.. Directory.GetFiles(App.BackupFolder).Select(f => Path.GetFileName(f)).Order()] : [];
        await Wait(2);
        Assert.Equal(["weekly-2026-01-05.zip"], Copies());
        Now = Now.AddDays(6);
        await Wait(2);
        Assert.Single(Copies());
        for (var i = 0; i < 7; i++) { Now = Now.AddDays(7); await Wait(2); }
        Assert.Equal(5, Copies().Length);
        Assert.DoesNotContain("weekly-2026-01-05.zip", Copies());
        App.Data.WeeklyBackup = false;
        var before = Copies();
        Now = Now.AddDays(30);
        await Wait(2);
        Assert.Equal(before, Copies());
    }
}
