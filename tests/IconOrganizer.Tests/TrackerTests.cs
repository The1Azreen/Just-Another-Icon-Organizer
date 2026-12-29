using static IconOrganizer.Tests.TestData;

namespace IconOrganizer.Tests;

public class TrackerTests
{
    static readonly DateTime Start = new(2026, 1, 1);
    static DateTime At(double s) => Start.AddSeconds(s);
    static Layout Now(DisplaySetup setup, int x, double s) => Save(setup, Icon("a", x, 2)) with { SavedAt = At(s) };

    static SetupTracker Running()
    {
        var t = new SetupTracker(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(5));
        t.Resume(Both.Key);
        return t;
    }

    [Fact]
    public void Layout_is_kept_only_after_it_was_confirmed()
    {
        var t = Running();
        Assert.Equal(SetupTracker.Step.TakeSnapshot, t.Tick(Both.Key, At(0)));
        Assert.Null(t.Offer(Now(Both, 1, 0), null, At(0)));
        Assert.Equal(SetupTracker.Step.None, t.Tick(Both.Key, At(2)));
        Assert.Equal(SetupTracker.Step.TakeSnapshot, t.Tick(Both.Key, At(6)));
        Assert.NotNull(t.Offer(Now(Both, 1, 6), null, At(6)));
    }

    [Fact]
    public void Icons_shuffled_by_windows_just_before_an_unplug_are_not_remembered()
    {
        var t = Running();
        t.Tick(Both.Key, At(0));
        Assert.Null(t.Offer(Now(Both, 999, 0), Now(Both, 1, -60), At(0)));
        t.Tick(MainOnly.Key, At(1));
        // Even if the old screens flicker back, the shuffled layout starts from zero again.
        t.Tick(Both.Key, At(2));
        Assert.Null(t.Offer(Now(Both, 999, 6), Now(Both, 1, -60), At(6)));
    }

    [Fact]
    public void Unplugging_and_replugging_reports_each_setup_once_it_is_settled()
    {
        var t = Running();
        Assert.Equal(SetupTracker.Step.None, t.Tick(MainOnly.Key, At(1)));
        Assert.Equal(SetupTracker.Step.None, t.Tick(MainOnly.Key, At(3)));
        Assert.Equal(SetupTracker.Step.SetupChanged, t.Tick(MainOnly.Key, At(5)));
        Assert.Equal(MainOnly.Key, t.ActiveKey);
        Assert.Equal(SetupTracker.Step.None, t.Tick(Both.Key, At(20)));
        Assert.Equal(SetupTracker.Step.SetupChanged, t.Tick(Both.Key, At(24)));
    }

    [Fact]
    public void A_short_dropout_still_restores_the_icons()
    {
        var t = Running();
        t.Tick(MainOnly.Key, At(1));
        t.Tick(Both.Key, At(2));
        Assert.Equal(SetupTracker.Step.SetupChanged, t.Tick(Both.Key, At(6)));
    }

    [Fact]
    public void Nothing_happens_during_a_fullscreen_game()
    {
        var t = Running();
        t.Tick(MainOnly.Key, At(1));
        Assert.Equal(SetupTracker.Step.None, t.Tick(MainOnly.Key, At(60), busy: true));
        Assert.Equal(SetupTracker.Step.SetupChanged, t.Tick(MainOnly.Key, At(61)));
    }

    [Fact]
    public void Nothing_is_recorded_while_waiting_for_an_answer()
    {
        var t = Running();
        t.Hold = true;
        Assert.Equal(SetupTracker.Step.None, t.Tick(Both.Key, At(30)));
        Assert.Null(t.Offer(Now(Both, 1, 30), null, At(30)));
    }

    [Fact]
    public void Data_survives_saving_and_a_damaged_file()
    {
        var folder = Path.Combine(Path.GetTempPath(), "jaio-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new Store(folder);
            var data = store.Load();
            data.Setups.Add(new SetupProfile { Key = Both.Key, Setup = Both, Last = Now(Both, 1, 0) });
            data.Overrides["C:\\X.lnk"] = "games";
            store.Save(data);
            store.Save(data);

            var loaded = store.Load();
            Assert.Equal(Both.Key, loaded.Setups[0].Setup.Key);
            Assert.True(loaded.Setups[0].Last!.SamePositions(data.Setups[0].Last));
            Assert.Equal("games", loaded.Overrides["c:\\x.LNK"]);

            File.WriteAllText(Path.Combine(folder, "data.json"), "{ broken");
            Assert.Single(store.Load().Setups);
        }
        finally { Directory.Delete(folder, true); }
    }
}
