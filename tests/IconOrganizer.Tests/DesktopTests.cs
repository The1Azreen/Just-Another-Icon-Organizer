using System.Globalization;
using static IconOrganizer.Tests.TestData;

namespace IconOrganizer.Tests;

/// <summary>Pages, moving whole groups, hidden groups, tidying files, sharing and sums, on a pretend desktop.</summary>
public sealed class DesktopTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "jaio-" + Guid.NewGuid().ToString("N"));
    DisplaySetup _screens = Both;
    bool _snap = true, _visible = true, _battery;
    DateTime _now = new(2026, 1, 5, 12, 0, 0);
    HashSet<string> _networks = [];
    static readonly DesktopIcon Discord = Icon("Discord", 23, 2), Telegram = Icon("Telegram", 23, 222), Firefox = Icon("Firefox", 327, 2), Vivaldi = Icon("Vivaldi", 327, 222);
    DesktopSnapshot _desktop = Desktop(Discord, Telegram, Firefox, Vivaldi);
    Controller _app;

    public DesktopTests() => _app = Start();

    string DeskFolder => Path.Combine(_folder, "Desk");

    Controller Start() => new(new Store(_folder), false, new Platform(() => _screens, () => _desktop with { SnapToGrid = _snap }, Move, () => false, () => _now)
    {
        SetSnapToGrid = Snap, AreIconsVisible = () => _visible, SetIconsVisible = on => _visible = on,
        ReadNetworks = () => _networks, IsOnBattery = () => _battery,
        ReadDesktopFiles = () => new DirectoryInfo(DeskFolder).GetFiles().Select(f => new FileFacts(f.FullName, f.LastWriteTime)).ToList(),
        FolderOf = shelf => Path.Combine(_folder, shelf.ToString()),
    });

    public void Dispose()
    {
        _app.Dispose();
        Remove(_folder);
    }

    void Move(IReadOnlyDictionary<string, Pt> targets) => _desktop = _desktop with
    {
        Icons = _desktop.Icons.Select(i => targets.TryGetValue(i.Key, out var p) ? i with { Pos = p } : i).ToList(),
    };

    /// <summary>Like Explorer: switching "Align icons to grid" on pulls icons that are off the screens onto free spots.</summary>
    void Snap(bool on)
    {
        _snap = on;
        if (!on) return;
        var board = new Board(_screens, Spacing, 53);
        bool Off(DesktopIcon i) => !_screens.Screens.Any(s => s.Bounds.Contains(i.Pos));
        foreach (var icon in _desktop.Icons.Where(i => !Off(i))) board.TakeAt(icon.Pos);
        _desktop = _desktop with { Icons = _desktop.Icons.Select(i => Off(i) ? i with { Pos = board.TakeFirstFree(board.Grids[0])!.Value } : i).ToList() };
    }

    Pt At(DesktopIcon icon) => _desktop.Icons.Single(i => i.Key == icon.Key).Pos;
    bool Away(DesktopIcon icon) => !_screens.Screens.Any(s => s.Bounds.Contains(At(icon)));
    void EverySpotIsUsedOnce() => Assert.Equal(_desktop.Icons.Count, _desktop.Icons.Select(i => i.Pos).Distinct().Count());
    CategoryPref Pref(string id) => _app.Data.Sort.Categories.Single(c => c.Id == id);

    async Task Wait(int seconds)
    {
        for (var i = 0; i < seconds; i++) { _now = _now.AddSeconds(1); await _app.TickAsync(); }
    }

    // ---- Pages ----

    IconPage Page(string name, params string[] groups)
    {
        var page = _app.AddPage();
        (page.Name, page.Groups) = (name, [.. groups]);
        return page;
    }

    [Fact]
    public async Task A_page_shows_only_its_groups_and_flipping_back_changes_nothing()
    {
        await _app.RefreshAsync();
        IconPage chat = Page("Chat", "chat"), web = Page("Web", "internet");
        await _app.ShowPageAsync(chat);
        Assert.False(Away(Discord) || Away(Telegram));
        Assert.True(Away(Firefox) && Away(Vivaldi));
        await _app.ShowNextPageAsync();
        Assert.Equal(web.Id, _app.Data.Page);
        Assert.True(Away(Discord) && Away(Telegram));
        Assert.Equal(Firefox.Pos, At(Firefox));
        await _app.ShowNextPageAsync();
        Assert.Null(_app.Data.Page);
        Assert.Equal([Discord.Pos, Telegram.Pos, Firefox.Pos, Vivaldi.Pos], _desktop.Icons.Select(i => i.Pos));
        Assert.True(_snap);
        Assert.False(_app.Data.Rolled.Parked);
    }

    [Fact]
    public async Task What_is_remembered_has_the_icons_of_every_page()
    {
        await _app.RefreshAsync();
        await _app.ShowPageAsync(Page("Chat", "chat"));
        await Wait(40);
        Assert.Equal(Firefox.Pos, _app.ActiveProfile!.Last!.Icons.Single(i => i.Key == Firefox.Key).Pos);
        Assert.Equal(Vivaldi.Pos, (await _app.SavePresetAsync("x"))!.Layout.Icons.Single(i => i.Key == Vivaldi.Key).Pos);
        Assert.True(Away(Firefox));
    }

    [Fact]
    public async Task Pinned_icons_are_on_every_page()
    {
        await _app.RefreshAsync();
        await _app.TogglePinAsync(Firefox.Key);
        await _app.ShowPageAsync(Page("Chat", "chat"));
        Assert.False(Away(Firefox));
        Assert.True(Away(Vivaldi));
        await _app.TogglePinAsync(Vivaldi.Key);
        Assert.Equal(Vivaldi.Pos, At(Vivaldi));
    }

    [Fact]
    public async Task A_group_rolled_up_by_hand_stays_so_across_pages()
    {
        _app.Data.ShowBoxes = true;
        await _app.RefreshAsync();
        await _app.ToggleRollAsync(_app.FindBoxes(_app.Desktop).Single(b => b.Category == "chat"));
        IconPage chat = Page("Chat", "chat"), web = Page("Web", "internet");
        await _app.ShowPageAsync(web);
        Assert.Equal(["internet"], _app.FindBoxes(_app.Desktop).Select(b => b.Category));
        await _app.ShowPageAsync(chat);
        Assert.True(Away(Discord) && _app.IsRolled(Discord.Key));
        Assert.False(_app.IsRolled(Firefox.Key));
        await _app.ToggleRollAsync(_app.FindBoxes(_app.Desktop).Single());
        Assert.Equal(Discord.Pos, At(Discord));
        Assert.True(Away(Firefox));
        await _app.ShowPageAsync(null);
        Assert.Equal(Firefox.Pos, At(Firefox));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Closing_shows_everything_and_the_next_start_returns_to_the_page(bool properly)
    {
        await _app.RefreshAsync();
        await _app.ShowPageAsync(Page("Chat", "chat"));
        if (properly)
        {
            _app.Dispose();
            Assert.Equal(Firefox.Pos, At(Firefox));
            Assert.True(_snap);
        }
        _app = Start();
        await _app.RefreshAsync();
        await _app.ResumeRolledAsync();
        Assert.True(Away(Firefox) && !Away(Discord));
        await _app.ShowPageAsync(null);
        Assert.Equal(Firefox.Pos, At(Firefox));
        Assert.True(_snap);
    }

    [Fact]
    public async Task Other_screens_and_deleting_the_page_bring_everything_back()
    {
        await _app.RefreshAsync();
        var chat = Page("Chat", "chat");
        await _app.ShowPageAsync(chat);
        _screens = MainOnly;
        _app.DisplayChanged();
        await Wait(8);
        Assert.False(Away(Firefox));
        Assert.Null(_app.Data.Page);

        await _app.ShowPageAsync(chat);
        Assert.True(Away(Firefox));
        await _app.DeletePageAsync(chat);
        Assert.False(Away(Firefox) || Away(Vivaldi));
        EverySpotIsUsedOnce();
    }

    [Fact]
    public async Task Sorting_on_a_page_leaves_the_others_away()
    {
        await _app.RefreshAsync();
        await _app.ShowPageAsync(Page("Chat", "chat"));
        Pref("internet").ScreenId = Side.Id;
        await _app.ApplySortAsync();
        Assert.True(Away(Firefox));
        await _app.ShowPageAsync(null);
        Assert.True(Side.Bounds.Contains(At(Firefox)) && Side.Bounds.Contains(At(Vivaldi)));
        EverySpotIsUsedOnce();
    }

    [Fact]
    public async Task Pages_can_be_changed_by_command()
    {
        await _app.RefreshAsync();
        Page("Chat", "chat");
        Assert.True((await _app.RunAsync(Command.Parse(["--page", "chat"])!)).Ok);
        Assert.True(Away(Firefox));
        Assert.False((await _app.RunAsync(new("page", "nope"))).Ok);
        Assert.True((await _app.RunAsync(new("page", "all"))).Ok);
        Assert.False(Away(Firefox));
    }

    // ---- Hiding all icons ----

    [Fact]
    public async Task Hidden_icons_are_shown_again_when_the_app_closes()
    {
        await _app.RunAsync(new("icons"));
        Assert.False(_visible);
        _app.Dispose();
        Assert.True(_visible);

        _visible = false;  // the user's own choice in Windows
        _app = Start();
        _app.Dispose();
        Assert.False(_visible);
        _app = Start();
    }

    // ---- Moving a whole group ----

    [Fact]
    public async Task A_dragged_group_keeps_its_shape_and_others_make_room()
    {
        _app.Data.ShowBoxes = true;
        await _app.RefreshAsync();
        var chat = _app.FindBoxes(_app.Desktop).Single(b => b.Category == "chat");
        await _app.MoveGroupAsync(chat, new(300, 0));  // onto the browsers, two columns to the right
        Assert.Equal([Firefox.Pos, Vivaldi.Pos], [At(Discord), At(Telegram)]);
        EverySpotIsUsedOnce();
        await _app.UndoAsync();
        Assert.Equal([Discord.Pos, Firefox.Pos], [At(Discord), At(Firefox)]);
    }

    [Fact]
    public async Task A_group_can_move_to_another_screen_with_its_area_and_undo_brings_both_back()
    {
        _app.Data.ShowBoxes = true;
        await _app.RefreshAsync();
        var grid = new Board(Both, Spacing, 53).GridOf(Main.Id)!;
        var before = Pref("chat").Area = Area.Between(grid, new(10, 10), new(200, 600));
        var chat = _app.FindBoxes(_app.Desktop).Single(b => b.Category == "chat");
        await _app.MoveGroupAsync(chat, new(-1500, 0));
        Assert.True(Side.Bounds.Contains(At(Discord)) && Side.Bounds.Contains(At(Telegram)));
        Assert.Equal(Side.Id, Pref("chat").Area!.ScreenId);
        Assert.Contains(new Board(Both, Spacing, 53).GridOf(Side.Id)!, new[] { new Board(Both, Spacing, 53).GridAt(At(Discord)) }, EqualityComparer<Grid>.Create((a, b) => a!.Screen.Id == b!.Screen.Id));
        await _app.UndoAsync();
        Assert.Equal(before, Pref("chat").Area);
        Assert.Equal(Discord.Pos, At(Discord));
    }

    [Fact]
    public void A_move_past_the_edge_ends_on_the_screen_and_goes_around_pins_and_covered_parts()
    {
        var desktop = _desktop;
        var box = GroupBoxes.Find(desktop, k => k.Contains("Discord") || k.Contains("Telegram") ? "chat" : "internet", new SortOptions(), Both).Single(b => b.Category == "chat");
        string[] keys = [Discord.Key, Telegram.Key];
        var far = GroupMover.Plan(desktop, box, keys, new(9000, 9000), Both).Targets;
        Assert.All(far.Values, p => Assert.True(Main.Work.Contains(p)));
        Assert.Equal(2, far.Values.Distinct().Count());

        var around = GroupMover.Plan(desktop, box, keys, new(300, 0), Both, k => k == Firefox.Key, [new(300, 200, 200, 300)]).Targets;
        Assert.DoesNotContain(Firefox.Key, around.Keys);
        Assert.DoesNotContain(Firefox.Pos, around.Values);
        Assert.DoesNotContain(new Pt(327, 222), around.Values);
        Assert.Equal(around.Count, around.Values.Distinct().Count());
    }

    [Fact]
    public async Task A_group_opened_by_the_mouse_can_be_rolled_up_again()
    {
        _app.Data.ShowBoxes = true;
        await _app.RefreshAsync();
        var chat = _app.FindBoxes(_app.Desktop).Single(b => b.Category == "chat");
        Assert.Empty(await _app.PeekIntoAsync(chat));  // it is open
        await _app.ToggleRollAsync(chat);
        var keys = await _app.PeekIntoAsync(chat);
        Assert.Equal(2, keys.Count);
        Assert.False(Away(Discord));
        await _app.RollAsync(keys);
        Assert.True(Away(Discord));
    }

    // ---- Groups ----

    [Fact]
    public async Task A_built_in_group_can_be_renamed_and_hidden()
    {
        await _app.RefreshAsync();
        _app.Data.GroupLooks["chat"] = new() { Name = "Talk", Color = "#123456" };
        Assert.Equal(new Category("chat", "Talk", "#123456"), _app.Data.GroupOf("chat"));
        Pref("chat").Hidden = true;
        _app.GroupsChanged();
        Assert.Equal(Category.Other, _app.CategoryOf(Discord.Key));
        Assert.DoesNotContain(_app.Data.VisibleGroups, g => g.Id == "chat");
        var again = new Store(_folder).Load();
        Assert.True(again.IsHidden("chat"));
        Assert.Equal("Talk", again.GroupOf("chat").Name);
    }

    [Fact]
    public async Task A_hidden_group_of_the_users_own_lets_the_other_rules_decide()
    {
        await _app.RefreshAsync();
        var mine = _app.AddGroup();
        mine.Rules[0].Text = "discord";
        _app.GroupsChanged();
        Assert.Equal(mine.Id, _app.CategoryOf(Discord.Key));
        Pref(mine.Id).Hidden = true;
        _app.GroupsChanged();
        Assert.Equal("chat", _app.CategoryOf(Discord.Key));
    }

    [Fact]
    public async Task A_whole_group_can_be_pinned_and_let_go()
    {
        await _app.RefreshAsync();
        await _app.TogglePinAsync(Discord.Key);
        await _app.TogglePinGroupAsync("chat");
        Assert.True(_app.IsPinned(Discord.Key) && _app.IsPinned(Telegram.Key));
        Assert.False(_app.IsPinned(Firefox.Key));
        await _app.TogglePinGroupAsync("chat");
        Assert.Empty(_app.Data.Pinned);
    }

    [Fact]
    public async Task Sorting_and_new_icons_stay_out_from_under_folder_boxes()
    {
        await _app.RefreshAsync();
        var box = _app.AddFolder(@"C:\Stuff");
        box.MoveTo(new(0, 0, 800, 900), Both);
        await _app.ApplySortAsync();
        Assert.All(_desktop.Icons, i => Assert.False(new Box(0, 0, 800, 900).Contains(i.Pos)));
        Assert.Equal(new Box(0, 0, 800, 900), box.Bounds(Both));
        Assert.Equal("Stuff", box.Title);
        box.MoveTo(new(-2000, 100, 600, 500), Both);
        Assert.Equal(Side.Id, box.Place.ScreenId);
        Assert.Null(box.Bounds(MainOnly));
    }

    // ---- More triggers ----

    [Fact]
    public async Task A_network_and_battery_power_can_switch_the_layout()
    {
        await _app.RefreshAsync();
        _app.Data.Triggers.Add(new() { Kind = TriggerKind.Network, App = "Office", PutBack = true });
        _app.Data.Triggers.Add(new() { Kind = TriggerKind.Network });  // no name picked yet
        _app.Data.Triggers.Add(new() { Kind = TriggerKind.Battery });
        var said = new List<string>();
        _app.Said += (text, _) => said.Add(text);
        await Wait(10);
        Assert.Empty(said);
        _networks = ["Home", "Office"];
        await Wait(12);
        Assert.Equal("Sorted your desktop because you're on Office", Assert.Single(said));
        _networks = [];
        await Wait(4);
        _networks = ["office"];  // back within a moment
        await Wait(12);
        Assert.Single(said);
        _networks = [];
        await Wait(12);
        Assert.Contains("you left Office", said[^1]);
        _battery = true;
        await Wait(12);
        Assert.Contains("runs on battery", said[^1]);
    }

    // ---- Loose files ----

    string Lay(string name, int days = 100)
    {
        Directory.CreateDirectory(DeskFolder);
        var path = Path.Combine(DeskFolder, name);
        File.WriteAllText(path, name);
        File.SetLastWriteTime(path, _now.AddDays(-days));
        return path;
    }

    [Theory]
    [InlineData("Screenshot 2025-01-01.png", "Screenshot", @"Pictures\Screenshots")]
    [InlineData("cat.JPG", "Picture", "Pictures")]
    [InlineData("notes.pdf", "Document", "Documents")]
    [InlineData("clip.mp4", "Video", "Videos")]
    [InlineData("song.flac", "Audio", "Music")]
    [InlineData("pack.zip", "Archive", "Downloads")]
    [InlineData("tool.msi", "Installer", @"Downloads\Installers")]
    [InlineData("VC_redist-setup.exe", "Installer", @"Downloads\Installers")]
    [InlineData("SteamSetup.exe", "Installer", @"Downloads\Installers")]
    [InlineData("rufus-4.4.exe", null, null)]
    [InlineData("reinstalled.exe", null, null)]
    [InlineData("game.lnk", null, null)]
    [InlineData("desktop.ini", null, null)]
    [InlineData("model.blend", null, null)]
    public async Task Each_kind_of_file_has_its_place(string name, string? kind, string? folder)
    {
        Lay(name);
        var found = await _app.FindLooseFilesAsync();
        if (kind is null) { Assert.Empty(found); return; }
        Assert.Equal((kind, Path.Combine(_folder, folder!)), (Assert.Single(found).Kind, found[0].Folder.TrimEnd('\\')));
    }

    [Fact]
    public async Task Files_are_moved_without_replacing_any_and_can_be_put_back()
    {
        string old = Lay("a.pdf"), kept = Lay("b.pdf"), recent = Lay("new.pdf", 3);
        _app.Data.Pinned.Add(kept);
        Directory.CreateDirectory(Path.Combine(_folder, "Documents"));
        File.WriteAllText(Path.Combine(_folder, "Documents", "a.pdf"), "another");

        var found = await _app.FindLooseFilesAsync();
        Assert.Equal(old, Assert.Single(found).Path);
        Assert.Equal(1, await _app.MoveFilesAsync(found));
        Assert.False(File.Exists(old));
        Assert.Equal("another", File.ReadAllText(Path.Combine(_folder, "Documents", "a.pdf")));
        Assert.Equal("a.pdf", File.ReadAllText(Path.Combine(_folder, "Documents", "a (2).pdf")));
        Assert.Single(new Store(_folder).Load().Moved);

        Assert.Equal(1, await _app.MoveFilesBackAsync());
        Assert.Equal("a.pdf", File.ReadAllText(old));
        Assert.Empty(_app.Data.Moved);
        Assert.True(File.Exists(recent));
        Assert.Equal(0, await _app.MoveFilesBackAsync());
    }

    [Fact]
    public async Task A_file_in_use_stays_and_the_rest_still_moves()
    {
        string busy = Lay("a.pdf"), free = Lay("b.pdf");
        using (File.Open(busy, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(1, await _app.MoveFilesAsync(await _app.FindLooseFilesAsync()));
        Assert.True(File.Exists(busy) && !File.Exists(free));
    }

    [Fact]
    public async Task A_group_of_the_users_own_can_have_its_own_folder()
    {
        var path = Lay("invoice.pdf");
        _desktop = Desktop(new DesktopIcon(path, "invoice.pdf", new(23, 2)));
        await _app.RefreshAsync();
        var bills = _app.AddGroup();
        (bills.Rules[0].Text, bills.MoveTo) = ("invoice", Path.Combine(_folder, "Bills"));
        _app.GroupsChanged();
        Assert.Equal(bills.MoveTo, Assert.Single(await _app.FindLooseFilesAsync()).Folder);
    }

    // ---- Sharing ----

    [Fact]
    public void A_setup_can_be_shared_without_giving_the_users_name_away()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var mine = _app.AddGroup();
        (mine.Name, mine.MoveTo) = ("Tools", home + @"\Stuff");
        mine.Rules = [new() { Kind = RuleKind.Folder, Text = home + @"\Tools" }, new() { Text = "hammer" }];
        _app.Data.GroupLooks["chat"] = new() { Name = "Talk" };
        _app.Data.MyColors["Panel"] = "#102030";
        _app.Data.Overrides[Discord.Key] = "games";
        var json = SetupFile.Export(_app.Data);
        Assert.DoesNotContain(Path.GetFileName(home), json);
        Assert.DoesNotContain("Discord", json);

        using var other = new Controller(new Store(_folder + "-2"), false, new Platform(() => Both, () => _desktop, _ => { }, () => false, () => _now));
        try
        {
            var there = other.AddGroup();
            (there.Name, there.Rules) = ("tools", [new() { Text = "Hammer" }]);
            other.ImportSetup(SetupFile.Read(json), colors: true);
            Assert.Equal(2, Assert.Single(other.Data.Groups).Rules.Count);
            Assert.Equal("Talk", other.Data.GroupOf("chat").Name);
            Assert.Equal("#102030", other.Data.MyColors["Panel"]);
            Assert.NotNull(there.Rules[1].Match(new() { Name = "x", Target = home + @"\Tools\x.exe" }));
            other.ImportSetup(SetupFile.Read(json), colors: true);
            Assert.Equal(2, Assert.Single(other.Data.Groups).Rules.Count);
        }
        finally { other.Dispose(); Remove(_folder + "-2"); }
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("{}")]
    [InlineData("""{"kind":"just-another-icon-organizer-presets","version":1,"presets":[]}""")]
    public void Other_files_are_refused(string json) => Assert.Throws<InvalidDataException>(() => SetupFile.Read(json));

    [Fact]
    public void Broken_parts_of_a_setup_file_are_left_out()
    {
        var read = SetupFile.Read("""{"kind":"just-another-icon-organizer-setup","version":1,"groups":[null,{"name":" "},{"name":"A","color":"red","rules":null,"moveTo":null}],"looks":{"chat":null,"nope":{"name":"x"},"dev":{"color":"blue"}},"colors":{"Panel":"#12","Text":"#ABCDEF"}}""");
        Assert.Matches("^#[0-9A-F]{6}$", Assert.Single(read.Groups!).Color);
        Assert.Null(Assert.Single(read.Looks!).Value.Color);
        Assert.Equal("Text", Assert.Single(read.Colors!).Key);
    }

    // ---- Sums ----

    [Theory]
    [InlineData("6*7", "42")]
    [InlineData("6 x 7", "42")]
    [InlineData("12 * (3 + 4) - 1", "83")]
    [InlineData("2+3*4^2", "50")]
    [InlineData("-2^2", "-4")]
    [InlineData("0.1+0.2", "0.3")]
    [InlineData("1,000 + 1", "1001")]
    [InlineData("80*15%", "12")]
    [InlineData("10/4", "2.5")]
    [InlineData("42", null)]
    [InlineData("1/0", null)]
    [InlineData("1,5+2", null)]
    [InlineData("7-Zip", null)]
    [InlineData("2+", null)]
    [InlineData("(2+3", null)]
    [InlineData("2 3+1", null)]
    [InlineData("", null)]
    [InlineData("x", null)]
    public void Sums_are_worked_out(string text, string? answer) => Assert.Equal(answer, Sum.Solve(text, CultureInfo.InvariantCulture));

    [Fact]
    public void Sums_follow_the_local_decimal_sign() => Assert.Equal("3,5", Sum.Solve("1,5+2", CultureInfo.GetCultureInfo("de-DE")));
}
