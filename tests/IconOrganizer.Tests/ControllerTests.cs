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

    public void Dispose()
    {
        _app.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }
}
