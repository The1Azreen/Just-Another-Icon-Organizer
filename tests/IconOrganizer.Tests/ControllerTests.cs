using static IconOrganizer.Tests.TestData;

namespace IconOrganizer.Tests;

/// <summary>Runs the whole app logic against pretend screens and a pretend desktop.</summary>
public sealed class ControllerTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "jaio-" + Guid.NewGuid().ToString("N"));
    readonly Controller _app;
    readonly List<SetupQuestion> _questions = [];
    DisplaySetup _screens = Both;
    DesktopSnapshot _desktop = Desktop(Icon("main", 23, 2), Icon("side1", -2546, 2), Icon("side2", -2451, 140));
    DateTime _now = new(2026, 1, 1);
    bool _fullscreen;

    public ControllerTests()
    {
        _app = new Controller(new Store(_folder), false, new Platform(() => _screens, () => _desktop, Move, () => _fullscreen, () => _now));
        _app.Asked += _questions.Add;
    }

    void Move(IReadOnlyDictionary<string, Pt> targets) => _desktop = _desktop with
    {
        Icons = _desktop.Icons.Select(i => targets.TryGetValue(i.Key, out var p) ? i with { Pos = p } : i).ToList(),
    };

    async Task Wait(int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            _now = _now.AddSeconds(1);
            await _app.TickAsync();
        }
    }

    /// <summary>Unplugs the side screen the way Windows does it: the icons jump first.</summary>
    async Task Unplug()
    {
        Move(new Dictionary<string, Pt> { [Icon("side1", 0, 0).Key] = new(175, 2), [Icon("side2", 0, 0).Key] = new(327, 2) });
        await _app.TickAsync();
        _screens = MainOnly;
        _app.DisplayChanged();
        await Wait(6);
    }

    async Task Replug()
    {
        _screens = Both;
        _app.DisplayChanged();
        await Wait(6);
    }

    [Fact]
    public async Task Unplugging_a_screen_asks_and_replugging_brings_every_icon_back()
    {
        await Wait(30);
        var before = _desktop.Icons;

        await Unplug();
        Assert.True(Assert.Single(_questions).IsNew);
        await _app.AnswerAsync(null);
        await Wait(30);

        await Replug();
        Assert.Equal(before, _desktop.Icons);
        Assert.Single(_questions);

        // The single-screen layout is known by now too, so this time there's no question.
        await Wait(30);
        await Unplug();
        Assert.Single(_questions);
        Assert.Equal(new Pt(175, 2), _desktop.Icons[1].Pos);
    }

    [Fact]
    public async Task Ignoring_the_question_loses_nothing()
    {
        await Wait(30);
        var before = _desktop.Icons;
        await Unplug();
        await Wait(60);
        await Replug();
        Assert.Equal(before, _desktop.Icons);
    }

    [Fact]
    public async Task A_preset_can_be_tied_to_a_setup()
    {
        await Wait(30);
        var preset = await _app.SavePresetAsync("Work");
        Move(new Dictionary<string, Pt> { [Icon("main", 0, 0).Key] = new(479, 442) });
        await Wait(30);
        var profile = _app.ActiveProfile!;
        (profile.Rule, profile.PresetId) = (SetupRule.UsePreset, preset!.Id);
        await Unplug();
        await Replug();
        Assert.Equal(preset.Layout.Icons.Select(i => i.Pos), _desktop.Icons.Select(i => i.Pos));
    }

    [Fact]
    public async Task Waits_until_a_fullscreen_game_is_over()
    {
        await Wait(30);
        _fullscreen = true;
        await Unplug();
        await Wait(60);
        Assert.Empty(_questions);
        _fullscreen = false;
        await Wait(2);
        Assert.Single(_questions);
    }

    [Fact]
    public async Task Sorting_can_be_undone()
    {
        await _app.RefreshAsync();
        var before = _desktop.Icons;
        await _app.ApplySortAsync();
        Assert.NotEqual(before, _desktop.Icons);
        await _app.UndoAsync();
        Assert.Equal(before, _desktop.Icons);
        Assert.Empty(_app.Data.Undo);
    }

    static IEnumerable<Pt> Places(IEnumerable<DesktopIcon> icons) => icons.Select(i => i.Pos);
    static IEnumerable<Pt> Places(Layout? layout) => layout!.Icons.Select(i => i.Pos);

    void Shuffle() => Move(_desktop.Icons.Select((icon, n) => (icon, n)).ToDictionary(x => x.icon.Key, x => new Pt(23 + 152 * x.n, 1762)));

    /// <summary>Two known setups, with the question open because the first one is set to ask.</summary>
    async Task<List<DesktopIcon>> ReturnToSetupThatAsks()
    {
        await Wait(30);
        var good = _desktop.Icons;
        _app.ActiveProfile!.Rule = SetupRule.Ask;
        await Unplug();
        await _app.AnswerAsync(null);
        await Wait(30);
        await Replug();
        Assert.False(_questions[^1].IsNew);
        return good;
    }

    [Fact]
    public async Task Quitting_before_answering_keeps_the_layout_and_asks_again()
    {
        var good = await ReturnToSetupThatAsks();
        _app.Save();
        using var again = new Controller(new Store(_folder), true, new Platform(() => _screens, () => _desktop, Move, () => false, () => _now));
        SetupQuestion? asked = null;
        again.Asked += q => asked = q;
        for (var i = 0; i < 60; i++) { _now = _now.AddSeconds(1); await again.TickAsync(); }
        Assert.Equal(Places(good), Places(again.ActiveProfile!.Last));
        await again.AnswerAsync(asked!.Profile, "");
        Assert.Equal(good, _desktop.Icons);
        Assert.False(again.ActiveProfile.Unsettled);
    }

    [Fact]
    public async Task Arranging_icons_while_the_question_is_open_answers_it()
    {
        await ReturnToSetupThatAsks();
        var withdrawn = 0;
        _app.QuestionWithdrawn += () => withdrawn++;
        await _app.ApplySortAsync();
        await Wait(30);
        Assert.Equal(1, withdrawn);
        Assert.Equal(Places(_desktop.Icons), Places(_app.ActiveProfile!.Last));
    }

    [Fact]
    public async Task An_ignored_question_on_new_screens_doesnt_stop_remembering()
    {
        await Wait(30);
        await Unplug();
        await Wait(60);
        Assert.Equal(Places(_desktop.Icons), Places(_app.ActiveProfile!.Last));
    }

    [Fact]
    public async Task Icons_shuffled_by_an_explorer_restart_go_back()
    {
        await Wait(30);
        var good = _desktop.Icons;
        Shuffle();
        _app.ExplorerRestarted();
        await Wait(30);
        Assert.Equal(good, _desktop.Icons);
        Assert.Empty(_questions);
    }

    [Fact]
    public async Task Explorer_restarting_doesnt_answer_an_open_question()
    {
        var good = await ReturnToSetupThatAsks();
        var asked = _questions.Count;
        _app.ExplorerRestarted();
        await Wait(30);
        Assert.Equal(asked + 1, _questions.Count);
        Assert.Equal(Places(good), Places(_app.ActiveProfile!.Last));
    }

    [Fact]
    public async Task A_layout_replaced_by_an_unexplained_shuffle_is_in_the_history()
    {
        await Wait(30);
        var good = _desktop.Icons;
        Shuffle();
        await Wait(60);
        var old = Assert.Single(_app.ActiveProfile!.History);
        Assert.Equal(Places(good), Places(old));
        await _app.ApplyAsync(old);
        Assert.Equal(good, _desktop.Icons);
    }

    [Fact]
    public async Task A_recreated_shortcut_returns_to_its_place_once()
    {
        await Wait(30);
        var icon = _desktop.Icons[1];
        _desktop = _desktop with { Icons = _desktop.Icons.Where(i => i != icon).ToList() };
        await Wait(60);
        _desktop = _desktop with { Icons = [.. _desktop.Icons, icon with { Pos = new(175, 222) }] };
        await Wait(30);
        Assert.Equal(icon.Pos, _desktop.Icons[^1].Pos);

        Move(new Dictionary<string, Pt> { [icon.Key] = new(327, 442) });
        await Wait(60);
        Assert.Equal(new Pt(327, 442), _desktop.Icons[^1].Pos);
    }

    [Fact]
    public async Task A_recreated_shortcut_doesnt_push_another_icon_away()
    {
        await Wait(30);
        var icon = _desktop.Icons[1];
        _desktop = _desktop with { Icons = _desktop.Icons.Where(i => i != icon).ToList() };
        await Wait(60);
        Move(new Dictionary<string, Pt> { [Icon("main", 0, 0).Key] = icon.Pos });
        _desktop = _desktop with { Icons = [.. _desktop.Icons, icon with { Pos = new(175, 222) }] };
        await Wait(30);
        Assert.Equal(new Pt(175, 222), _desktop.Icons[^1].Pos);
    }

    [Fact]
    public async Task A_shortcut_recreated_on_other_screens_still_finds_its_place()
    {
        await Wait(30);
        var icon = _desktop.Icons[1];
        _desktop = _desktop with { Icons = _desktop.Icons.Where(i => i != icon).ToList() };
        await Wait(60);
        await Unplug();
        await _app.AnswerAsync(null);
        _desktop = _desktop with { Icons = [.. _desktop.Icons, icon with { Pos = new(175, 222) }] };
        await Wait(30);
        await Replug();
        Assert.Equal(icon.Pos, _desktop.Icons.Single(i => i.Key == icon.Key).Pos);
    }

    /// <summary>A desktop with two creative apps in the first column and a browser in the third.</summary>
    async Task Grouped()
    {
        _desktop = Desktop(Icon("Blender", 23, 2), Icon("Krita", 23, 222), Icon("Firefox", 327, 2));
        await Wait(30);
        Assert.NotNull(_app.ActiveProfile!.Last);
    }

    void Add(DesktopIcon icon) => _desktop = _desktop with { Icons = [.. _desktop.Icons, icon] };
    Pt PlaceOf(string name) => _desktop.Icons.Single(i => i.Name == name).Pos;

    [Fact]
    public async Task A_new_icon_joins_its_group_and_is_remembered_there()
    {
        await Grouped();
        Add(Icon("GIMP", 1847, 1102));
        await Wait(60);
        Assert.Equal(new Pt(23, 442), PlaceOf("GIMP"));
        Assert.Contains(_app.ActiveProfile!.Last!.Icons, i => i.Name == "GIMP" && i.Pos == new Pt(23, 442));

        Move(new Dictionary<string, Pt> { [Icon("GIMP", 0, 0).Key] = new(1847, 1102) });
        await Wait(60);
        Assert.Equal(new Pt(1847, 1102), PlaceOf("GIMP"));
    }

    [Fact]
    public async Task Several_new_icons_get_a_cell_each()
    {
        await Grouped();
        Add(Icon("GIMP", 1847, 2));
        Add(Icon("Inkscape", 1847, 222));
        Add(Icon("Vivaldi", 1847, 442));
        await Wait(60);
        Assert.Equal([new Pt(23, 442), new Pt(23, 662), new Pt(327, 222)], new[] { PlaceOf("GIMP"), PlaceOf("Inkscape"), PlaceOf("Vivaldi") });
    }

    [Fact]
    public async Task New_icons_stay_put_when_nothing_should_move_them()
    {
        await Grouped();
        Add(Icon("Zzyzx", 1847, 2));       // not recognised
        Add(Icon("Discord", 1847, 222));   // recognised, but there is no group to join
        await Wait(60);
        Assert.Equal(new Pt(1847, 2), PlaceOf("Zzyzx"));
        Assert.Equal(new Pt(1847, 222), PlaceOf("Discord"));

        _app.Data.Sort.Categories.Single(c => c.Id == "creative").Skip = true;
        Add(Icon("GIMP", 1847, 442));
        await Wait(60);
        Assert.Equal(new Pt(1847, 442), PlaceOf("GIMP"));

        _app.Data.PlaceNewIcons = false;
        Add(Icon("Vivaldi", 1847, 662));
        await Wait(60);
        Assert.Equal(new Pt(1847, 662), PlaceOf("Vivaldi"));
    }

    [Fact]
    public async Task Icons_the_user_drags_or_renames_stay_put()
    {
        await Grouped();
        Move(new Dictionary<string, Pt> { [Icon("Krita", 0, 0).Key] = new(1847, 1102) });
        await Wait(60);
        _desktop = _desktop with { Icons = _desktop.Icons.Select(i => i.Name == "Krita" ? Icon("Krita paint", i.Pos.X, i.Pos.Y) : i).ToList() };
        await Wait(60);
        Assert.Equal(new Pt(1847, 1102), PlaceOf("Krita paint"));

        // Dragged somewhere right after it arrived.
        Add(Icon("GIMP", 479, 2));
        while (!await SeenOnce("GIMP")) { }
        Move(new Dictionary<string, Pt> { [Icon("GIMP", 0, 0).Key] = new(631, 882) });
        await Wait(60);
        Assert.Equal(new Pt(631, 882), PlaceOf("GIMP"));
    }

    async Task<bool> SeenOnce(string name)
    {
        await Wait(1);
        return _app.Desktop.Icons.Any(i => i.Name == name);
    }

    [Fact]
    public async Task Nothing_moves_while_an_icon_is_being_renamed()
    {
        await Grouped();
        Add(Icon("GIMP", 1847, 2));
        _desktop = _desktop with { Renaming = true };
        await Wait(60);
        Assert.Equal(new Pt(1847, 2), PlaceOf("GIMP"));
        _desktop = _desktop with { Renaming = false };
        await Wait(60);
        Assert.Equal(new Pt(23, 442), PlaceOf("GIMP"));
    }

    [Fact]
    public async Task Icons_that_load_late_after_sign_in_are_not_new()
    {
        await Grouped();
        var all = _desktop;
        _app.Save();
        _desktop = all with { Icons = all.Icons.Take(1).ToList() };
        using var again = new Controller(new Store(_folder), true, new Platform(() => _screens, () => _desktop, Move, () => false, () => _now));
        for (var i = 0; i < 40; i++)
        {
            if (i == 12) _desktop = all;
            _now = _now.AddSeconds(1);
            await again.TickAsync();
        }
        Assert.Equal(all.Icons, _desktop.Icons);
    }

    [Theory]
    [InlineData(SortFlow.Columns, false, 9, 175, 2)]   // the column is full, so a new one starts beside it
    [InlineData(SortFlow.Columns, false, 4, 23, 882)]
    [InlineData(SortFlow.Rows, false, 1, 175, 2)]
    public void A_group_grows_the_way_it_was_sorted(SortFlow flow, bool right, int count, int x, int y)
    {
        var icons = Enumerable.Range(0, count).Select(n => Icon($"g{n}", 23, 2 + 220 * n)).ToArray();
        var spot = NewIconPlacer.FindSpot("new", "games", Desktop(icons), _ => "games", new SortOptions { Flow = flow, FromRight = right }, Both);
        Assert.Equal(new Pt(x, y), spot);
    }

    [Fact]
    public void History_ignores_small_steps_and_keeps_ten()
    {
        var profile = new SetupProfile();
        Layout At(int x, double minutes) => Save(Both, Icon("a", x, 2)) with { SavedAt = _now.AddMinutes(minutes) };
        profile.Record(At(1, 0));
        profile.Record(At(2, 1));
        Assert.Empty(profile.History);
        for (var i = 0; i < 15; i++) profile.Record(At(10 + i, 60 * (i + 1)));
        Assert.Equal(10, profile.History.Count);
        Assert.Equal(new Pt(23, 2), Assert.Single(profile.History[^1].Icons).Pos);
    }

    public void Dispose()
    {
        _app.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }
}
