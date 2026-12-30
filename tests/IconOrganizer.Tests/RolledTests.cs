using static IconOrganizer.Tests.TestData;

namespace IconOrganizer.Tests;

/// <summary>Rolling groups up, partial presets, wallpapers and undo, on a pretend desktop that behaves like Explorer.</summary>
public sealed class RolledTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "jaio-" + Guid.NewGuid().ToString("N"));
    Controller _app;
    DisplaySetup _screens = Both;
    bool _snap = true;
    DateTime _now = new(2026, 1, 5, 12, 0, 0);
    Dictionary<string, string> _wallpaper = [];
    HashSet<string> _running = [];
    // Names the classifier knows: two chat apps and two browsers.
    static readonly DesktopIcon Discord = Icon("Discord", 23, 2), Telegram = Icon("Telegram", 23, 222), Firefox = Icon("Firefox", 327, 2), Vivaldi = Icon("Vivaldi", 327, 222);
    DesktopSnapshot _desktop = Desktop(Discord, Telegram, Firefox, Vivaldi);

    public RolledTests() => _app = Start();

    Controller Start()
    {
        var app = new Controller(new Store(_folder), false, new Platform(() => _screens, () => _desktop with { SnapToGrid = _snap }, Move, () => false, () => _now)
        {
            SetSnapToGrid = on => _snap = on, ReadRunningApps = () => _running,
            ReadWallpaper = () => new(_wallpaper), SetWallpaper = files => { foreach (var (id, f) in files) _wallpaper[id] = f; },
        });
        app.Data.ShowBoxes = true;
        return app;
    }

    public void Dispose()
    {
        _app.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    /// <summary>With "Align icons to grid" on, Explorer doesn't let an icon leave the screen.</summary>
    void Move(IReadOnlyDictionary<string, Pt> targets) => _desktop = _desktop with
    {
        Icons = _desktop.Icons.Select(i => !targets.TryGetValue(i.Key, out var p) ? i
            : i with { Pos = _snap && !_screens.Screens.Any(s => s.Bounds.Contains(p)) ? new(3671, 2) : p }).ToList(),
    };

    Pt Real(DesktopIcon icon) => _desktop.Icons.Single(i => i.Key == icon.Key).Pos;
    Pt Seen(DesktopIcon icon) => _app.Desktop.Icons.Single(i => i.Key == icon.Key).Pos;
    bool Hidden(DesktopIcon icon) => !_screens.Screens.Any(s => s.Bounds.Contains(Real(icon)));
    GroupBox Chat() => _app.FindBoxes(_app.Desktop).Single(b => b.Category == "chat");

    async Task RollChat()
    {
        await _app.RefreshAsync();
        await _app.ToggleRollAsync(Chat());
    }

    async Task Wait(int seconds)
    {
        for (var i = 0; i < seconds; i++) { _now = _now.AddSeconds(1); await _app.TickAsync(); }
    }

    [Fact]
    public async Task A_rolled_up_group_is_hidden_and_comes_back_exactly()
    {
        await RollChat();
        Assert.True(Hidden(Discord) && Hidden(Telegram));
        Assert.False(Hidden(Firefox) || _snap);
        await _app.RefreshAsync();
        Assert.Equal(Discord.Pos, Seen(Discord));  // the rest of the app sees it at home

        await _app.ToggleRollAsync(Chat());
        Assert.Equal([Discord.Pos, Telegram.Pos], [Real(Discord), Real(Telegram)]);
        Assert.True(_snap);
    }

    [Fact]
    public async Task Remembering_and_presets_see_rolled_up_icons_at_home()
    {
        await RollChat();
        await Wait(40);
        Assert.Equal(Discord.Pos, _app.ActiveProfile!.Last!.Icons.Single(i => i.Key == Discord.Key).Pos);
        var preset = (await _app.SavePresetAsync("x"))!;
        Assert.Equal(Telegram.Pos, preset.Layout.Icons.Single(i => i.Key == Telegram.Key).Pos);
    }

    [Fact]
    public async Task Sorting_moves_the_home_of_a_rolled_up_group()
    {
        await RollChat();
        _app.Data.Sort.Categories.Single(c => c.Id == "chat").ScreenId = Side.Id;
        await _app.ApplySortAsync();
        Assert.True(Hidden(Discord));
        Assert.True(Side.Bounds.Contains(Seen(Discord)));
        await _app.UnrollAsync();
        Assert.True(Side.Bounds.Contains(Real(Discord)) && Side.Bounds.Contains(Real(Telegram)));
    }

    [Fact]
    public async Task An_icon_put_in_the_empty_space_keeps_it()
    {
        await RollChat();
        Move(new Dictionary<string, Pt> { [Firefox.Key] = Discord.Pos });
        await _app.UnrollAsync();
        Assert.Equal(Discord.Pos, Real(Firefox));
        Assert.Equal(4, _desktop.Icons.Select(i => i.Pos).Distinct().Count());
        Assert.False(Hidden(Discord));
    }

    [Fact]
    public async Task Closing_shows_everything_and_the_next_start_rolls_up_again()
    {
        await RollChat();
        _app.Dispose();
        Assert.Equal(Discord.Pos, Real(Discord));
        Assert.True(_snap);

        // Moved while the app was closed: that is its home now.
        Move(new Dictionary<string, Pt> { [Telegram.Key] = new(175, 2) });
        _app = Start();
        await _app.RefreshAsync();
        await _app.ResumeRolledAsync();
        Assert.True(Hidden(Discord) && Hidden(Telegram));
        await _app.UnrollAsync();
        Assert.Equal(new Pt(175, 2), Real(Telegram));
    }

    [Fact]
    public async Task After_being_killed_the_icons_still_come_back()
    {
        await RollChat();
        var next = Start();  // the first one never closed properly
        await next.RefreshAsync();
        next.Data.ShowBoxes = false;
        await next.ResumeRolledAsync();
        Assert.Equal([Discord.Pos, Telegram.Pos], [Real(Discord), Real(Telegram)]);
        Assert.True(_snap);
        next.Dispose();
    }

    [Fact]
    public async Task Other_screens_bring_the_icons_back()
    {
        _desktop = Desktop(Icon("Discord", -2546, 2), Icon("Telegram", -2546, 140), Firefox, Vivaldi);
        await RollChat();
        Assert.True(Hidden(Discord));
        _screens = MainOnly;
        _app.DisplayChanged();
        await Wait(8);
        Assert.All(_desktop.Icons, i => Assert.True(Main.Bounds.Contains(i.Pos)));
    }

    [Fact]
    public async Task Icons_that_Explorer_brought_back_are_hidden_again()
    {
        await RollChat();
        _snap = true;
        Move(new Dictionary<string, Pt> { [Discord.Key] = new(3671, 2) });
        await Wait(12);
        Assert.True(Hidden(Discord));
    }

    [Theory]
    [InlineData("off")]
    [InlineData("label")]
    [InlineData("hidden")]
    [InlineData("group")]
    public async Task Without_a_label_to_click_the_icons_come_back(string how)
    {
        await RollChat();
        if (how == "off") _app.Data.ShowBoxes = false;
        if (how == "label") _app.Data.Boxes.Label = BoxLabel.None;
        if (how == "hidden") _app.Data.Boxes.Hidden.Add("chat");
        if (how == "group") { _app.SetCategory(Discord.Key, "other"); _app.SetCategory(Telegram.Key, "other"); }
        await _app.UnrollLooseAsync();
        for (var i = 0; i < 50 && Hidden(Discord); i++) await Task.Delay(10);
        Assert.False(Hidden(Discord) || Hidden(Telegram));
    }

    // ---- Parts, wallpapers, undo ----

    [Fact]
    public async Task A_preset_can_hold_one_group_and_leaves_the_rest_alone()
    {
        await _app.RefreshAsync();
        var preset = (await _app.SavePresetAsync("chat", new Part("chat", null)))!;
        Assert.Equal(["Discord", "Telegram"], preset.Layout.Icons.Select(i => i.Name).Order());
        Move(new Dictionary<string, Pt> { [Discord.Key] = new(1543, 2), [Firefox.Key] = new(1543, 222) });
        await _app.ApplyPresetAsync(preset);
        Assert.Equal(Discord.Pos, Real(Discord));
        Assert.Equal(new Pt(1543, 222), Real(Firefox));
        await _app.UpdatePresetAsync(preset);
        Assert.Equal(2, preset.Layout.Icons.Count);
    }

    [Fact]
    public async Task Part_of_a_preset_can_be_applied()
    {
        _desktop = Desktop(Discord, Icon("Firefox", -2546, 2));
        await _app.RefreshAsync();
        var preset = (await _app.SavePresetAsync("all"))!;
        Move(new Dictionary<string, Pt> { [Discord.Key] = new(1543, 2), [Firefox.Key] = new(1543, 222) });
        await _app.ApplyPresetAsync(preset, new Part(null, Side.Id));
        Assert.Equal(new Pt(1543, 2), Real(Discord));
        Assert.Equal(new Pt(-2546, 2), Real(Firefox));
    }

    [Fact]
    public async Task A_wallpaper_comes_with_its_preset_and_undo_brings_the_old_one_back()
    {
        Directory.CreateDirectory(_folder);
        string File(string name) { var f = Path.Combine(_folder, name); System.IO.File.WriteAllText(f, name); return f; }
        // Not under AppData, so nothing is copied.
        var (old, wanted) = (File("old.png"), File("new.png"));
        _wallpaper = new() { [Main.Id] = old, [Side.Id] = old };
        await _app.RefreshAsync();
        var preset = (await _app.SavePresetAsync("x"))!;
        await _app.ApplyPresetAsync(preset);
        Assert.Equal(old, _wallpaper[Main.Id]);
        await _app.KeepWallpaperAsync(preset, wanted);
        await _app.ApplyPresetAsync(preset);
        Assert.All(_wallpaper.Values, w => Assert.Equal(wanted, w));
        await _app.UndoAsync();
        Assert.All(_wallpaper.Values, w => Assert.Equal("old.png", System.IO.File.ReadAllText(w)));
        await _app.UpdatePresetAsync(preset);
        Assert.Equal(wanted, preset.Layout.Wallpaper![""]);
        Assert.DoesNotContain("new.png", _app.ExportPresets());
    }

    [Fact]
    public async Task Automatic_changes_dont_push_out_the_users_undo_steps()
    {
        await _app.RefreshAsync();
        await _app.ApplySortAsync();
        _app.Data.Triggers.Add(new Trigger { App = "obs64" });
        await Wait(3);
        for (var i = 0; i < 15; i++)
        {
            _running = ["obs64"]; await Wait(3);
            _running = []; await Wait(3);
        }
        Assert.Equal(1, _app.Data.Undo.Count(u => !u.Auto));
        Assert.Equal(3, _app.Data.Undo.Count(u => u.Auto));
        for (var i = 0; i < 12; i++) await _app.ApplySortAsync();
        Assert.Equal(10, _app.Data.Undo.Count(u => !u.Auto));
    }

    [Fact]
    public async Task Commands_say_how_it_went()
    {
        await _app.RefreshAsync();
        await _app.SavePresetAsync("Work");
        Assert.True((await _app.RunAsync(new("apply", "work"))).Ok);
        Assert.Equal((false, "There is no preset called \"Play\""), await _app.RunAsync(new("apply", "Play")));
        Assert.Equal((true, "Work"), await _app.RunAsync(new("list")));
        Assert.True((await _app.RunAsync(new("undo"))).Ok);
        Assert.False((await _app.RunAsync(new("undo"))).Ok);
    }
}

public class SmallFeatureTests
{
    [Fact]
    public void Command_lines_are_understood()
    {
        Assert.Null(Command.Parse(["--tray", "--data", "x"]));
        Assert.Equal(new Command("apply", "Game night"), Command.Parse(["--data", "x", "--apply", "Game night"]));
        Assert.Equal(new Command("sort"), Command.Parse(["--sort"]));
        Assert.Throws<ArgumentException>(() => Command.Parse(["--apply"]));
        Assert.Throws<ArgumentException>(() => Command.Parse(["--aply", "x"]));
        var command = new Command("apply", "Game night");
        Assert.Equal(command, Command.FromLine(command.ToLine()));
        Assert.Equal(new Command("sort"), Command.FromLine(new Command("sort").ToLine()));
    }

    [Fact]
    public void The_launcher_ranks_better_matches_first()
    {
        LaunchItem I(string name, int uses = 0, bool desktop = true) => new(name + desktop, name, desktop, uses);
        LaunchItem[] items = [I("OBS Studio"), I("Steam", 5), I("Steam", 0, false), I("Visual Studio Code"), I("Upstream"), I("Stellaris", 9)];
        Assert.Equal(["Stellaris", "Steam", "OBS Studio", "Visual Studio Code"], LaunchSearch.Find(items, "st").Select(i => i.Name).Take(4));
        Assert.Equal("Visual Studio Code", LaunchSearch.Find(items, "vsc").Single().Name);
        Assert.Equal(["Steam", "Upstream"], LaunchSearch.Find(items, "steam").Concat(LaunchSearch.Find(items, "stream")).Select(i => i.Name));
        Assert.Empty(LaunchSearch.Find(items, "zzz"));
    }

    static readonly DateTime Now = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Unused_shortcuts_are_those_nobody_opened_in_any_way()
    {
        AppInfo Lnk(string name, string args = "", int age = 300, string id = "") => new() { Key = name + ".lnk", Name = name, Target = name + ".exe", Arguments = args, AppId = id, Created = Now.AddDays(-age) };
        var usage = new Dictionary<string, Usage>
        {
            ["old.lnk"] = new(3, Now.AddDays(-200)), ["pinned.exe"] = new(9, Now.AddDays(-1)), ["webapp.exe"] = new(99, Now), ["used.lnk"] = new(1, Now.AddDays(-5)),
            ["webapp.lnk"] = new(1, Now.AddDays(-150)), ["taskbar.lnk"] = new(1, Now.AddDays(-150)), ["Some.App"] = new(0, Now.AddDays(-2)),
            ["running.lnk"] = new(1, Now.AddDays(-150)), ["updater.lnk"] = new(1, Now.AddDays(-150)),
        };
        var found = ClutterFinder.FindUnused([Lnk("old"), Lnk("pinned"), Lnk("webapp", "--app"), Lnk("used"), Lnk("never"), Lnk("fresh", age: 3),
            Lnk("taskbar", id: "Some.App"), Lnk("running"), Lnk("updater", "--processStart Chat.exe"),
            new() { Key = "game.url", Name = "game", Target = "steam://1", Created = Now.AddDays(-300) }], usage, new HashSet<string> { "Running", "chat" }, Now.AddMonths(-3));
        Assert.Equal(["old", "webapp"], found.Select(f => f.Name));
        Assert.All(found, f => Assert.Equal(-1, f.Group));
    }

    [Fact]
    public void A_time_can_be_for_some_days_only()
    {
        var auto = new Automation();
        var friday = new DateTime(2026, 1, 2, 8, 0, 0);
        var work = new Trigger { Kind = TriggerKind.Time, Time = new(9, 0), Days = [DayOfWeek.Monday, DayOfWeek.Friday] };
        List<Automation.Event> At(DateTime t) => auto.Check([work], _ => false, t);
        Assert.Empty(At(friday));
        Assert.Single(At(friday.AddHours(2)));
        Assert.Empty(At(friday.AddDays(1).AddHours(2)));
        Assert.Empty(At(friday.AddDays(2).AddHours(2)));
        Assert.Single(At(friday.AddDays(3).AddHours(2)));
    }

    [Fact]
    public void A_game_must_stay_fullscreen_or_gone_for_a_moment()
    {
        var auto = new Automation();
        var game = new Trigger { Kind = TriggerKind.GameFullscreen };
        var t = Now;
        List<Automation.Event> For(int seconds, bool on)
        {
            var all = new List<Automation.Event>();
            for (var i = 0; i < seconds; i += 2) all.AddRange(auto.Check([game], _ => false, t = t.AddSeconds(2), on));
            return all;
        }
        Assert.Empty(For(10, false));
        Assert.False(Assert.Single(For(12, true)).Ended);
        Assert.Empty(For(4, false));  // Alt+Tab
        Assert.Empty(For(10, true));
        Assert.True(Assert.Single(For(12, false)).Ended);
    }

    [Theory]
    [InlineData("#FFFFFF", "#FFFF00")]
    [InlineData("#000000", "#101010")]
    [InlineData("#808080", "#7F7F7F")]
    public void Own_colours_make_a_complete_theme(string panel, string accent)
    {
        var theme = UI.Themes.BuildMine(new Dictionary<string, string> { ["Panel"] = panel, ["Accent"] = accent, ["Text"] = "nonsense" });
        Assert.Equal(UI.Themes.All[0].Colors.Keys.Order(), theme.Colors.Keys.Order());
        Assert.All(theme.Colors.Values, c => Assert.True(UI.Themes.TryParse(c, out _)));
        Assert.Equal(UI.Themes.All[0].Colors["Gold"], theme.Colors["Gold"]);
    }

    [Fact]
    public void The_evening_theme_lasts_past_midnight()
    {
        var data = new AppData { Theme = "nier", NightTheme = "velvet" };
        Assert.Equal("nier", UI.Themes.IdAt(data, new(12, 0)));
        Assert.Equal("velvet", UI.Themes.IdAt(data, new(23, 0)));
        Assert.Equal("velvet", UI.Themes.IdAt(data, new(2, 0)));
        data.NightTheme = null;
        Assert.Equal("nier", UI.Themes.IdAt(data, new(23, 0)));
    }
}
