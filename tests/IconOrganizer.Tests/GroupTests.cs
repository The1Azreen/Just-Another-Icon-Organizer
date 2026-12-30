using IconOrganizer.UI;
using static IconOrganizer.Tests.TestData;

namespace IconOrganizer.Tests;

/// <summary>Groups of the user's own, pinned icons and the search for new versions.</summary>
public sealed class GroupTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "jaio-" + Guid.NewGuid().ToString("N"));
    DisplaySetup _screens = Both;
    DateTime _now = new(2026, 1, 5, 12, 0, 0);
    // Two chat apps and two browsers.
    static readonly DesktopIcon Discord = Icon("Discord", 23, 2), Telegram = Icon("Telegram", 23, 222), Firefox = Icon("Firefox", 327, 2), Vivaldi = Icon("Vivaldi", 327, 222);
    DesktopSnapshot _desktop = Desktop(Discord, Telegram, Firefox, Vivaldi);
    Controller _app;

    public GroupTests() => _app = Start();

    Controller Start() => new(new Store(_folder), false, new Platform(() => _screens, () => _desktop, Move, () => false, () => _now));

    public void Dispose()
    {
        _app.Dispose();
        Remove(_folder);
    }

    void Move(IReadOnlyDictionary<string, Pt> targets) => _desktop = _desktop with
    {
        Icons = _desktop.Icons.Select(i => targets.TryGetValue(i.Key, out var p) ? i with { Pos = p } : i).ToList(),
    };

    Pt At(DesktopIcon icon) => _desktop.Icons.Single(i => i.Key == icon.Key).Pos;
    void Put(DesktopIcon icon, Pt pos) => Move(new Dictionary<string, Pt> { [icon.Key] = pos });

    async Task Wait(int seconds)
    {
        for (var i = 0; i < seconds; i++) { _now = _now.AddSeconds(1); await _app.TickAsync(); }
    }

    void EverySpotIsUsedOnce() => Assert.Equal(_desktop.Icons.Count, _desktop.Icons.Select(i => i.Pos).Distinct().Count());

    // ---- Rules ----

    [Theory]
    [InlineData(RuleKind.Name, "unity", true)]
    [InlineData(RuleKind.Name, "godot, UNITY", true)]
    [InlineData(RuleKind.Name, "godot", false)]
    [InlineData(RuleKind.Name, " , ", false)]
    [InlineData(RuleKind.Name, "", false)]
    [InlineData(RuleKind.Folder, @"D:\Tools", true)]
    [InlineData(RuleKind.Folder, @"""d:\tools\""", true)]
    [InlineData(RuleKind.Folder, @"D:\", true)]
    [InlineData(RuleKind.Folder, @"D:\Too", false)]
    [InlineData(RuleKind.Folder, "", false)]
    [InlineData(RuleKind.Publisher, "technologies", true)]
    [InlineData(RuleKind.FileType, "exe", true)]
    [InlineData(RuleKind.FileType, "pdf, *.lnk", true)]
    [InlineData(RuleKind.FileType, "pdf", false)]
    [InlineData(RuleKind.FileType, ".", false)]
    [InlineData(RuleKind.Address, "Tools", false)]
    public void A_rule_fits_or_not(RuleKind kind, string text, bool fits)
    {
        var app = new AppInfo { Key = @"C:\Desktop\Unity Hub.lnk", Name = "Unity Hub", Target = @"D:\Tools\Unity\Hub.exe", Company = "Unity Technologies" };
        Assert.Equal(fits, new GroupRule { Kind = kind, Text = text }.Match(app) is not null);
    }

    [Fact]
    public void A_web_link_fits_by_its_address() =>
        Assert.NotNull(new GroupRule { Kind = RuleKind.Address, Text = "youtube.com" }.Match(new() { Key = "a.url", Name = "Videos", Target = "https://www.youtube.com/feed" }));

    [Fact]
    public async Task An_own_group_comes_before_the_built_in_ones_and_hand_picks_before_both()
    {
        await _app.RefreshAsync();
        var group = _app.AddGroup();
        Assert.Equal("chat", _app.CategoryOf(Discord.Key));  // a rule without text fits nothing
        group.Rules[0].Text = "disc, fire";
        _app.GroupsChanged();
        Assert.Equal(group.Id, _app.CategoryOf(Discord.Key));
        Assert.Contains("disc", _app.Kinds[Discord.Key].Reason);
        _app.SetCategory(Firefox.Key, "internet");
        Assert.Equal("internet", _app.CategoryOf(Firefox.Key));
        _app.SetCategory(Vivaldi.Key, group.Id);
        Assert.Equal(group.Id, _app.CategoryOf(Vivaldi.Key));
    }

    [Fact]
    public async Task The_higher_of_two_own_groups_wins()
    {
        await _app.RefreshAsync();
        var first = _app.AddGroup();
        first.Rules[0].Text = "discord";
        var second = _app.AddGroup();  // new groups start at the top
        second.Rules[0].Text = "discord";
        _app.GroupsChanged();
        Assert.Equal(second.Id, _app.CategoryOf(Discord.Key));
        _app.Data.Sort.Categories.Reverse(0, 2);
        _app.GroupsChanged();
        Assert.Equal(first.Id, _app.CategoryOf(Discord.Key));
    }

    [Fact]
    public async Task Own_groups_and_pins_are_kept_and_a_deleted_group_leaves_nothing_behind()
    {
        await _app.RefreshAsync();
        var group = _app.AddGroup();
        group.Rules[0].Text = "discord";
        _app.SetCategory(Vivaldi.Key, group.Id);
        _app.Data.Boxes.Hidden.Add(group.Id);
        await _app.TogglePinAsync(Firefox.Key);
        _app.Dispose();
        _app = Start();
        await _app.RefreshAsync();
        Assert.Equal(group.Id, _app.CategoryOf(Discord.Key));
        Assert.Equal(group.Id, _app.Data.Sort.Categories[0].Id);
        Assert.True(_app.IsPinned(Firefox.Key.ToUpperInvariant()));

        _app.DeleteGroup(_app.Data.Groups[0]);
        Assert.Equal("chat", _app.CategoryOf(Discord.Key));
        Assert.Equal("internet", _app.CategoryOf(Vivaldi.Key));
        Assert.DoesNotContain(_app.Data.Sort.Categories, c => c.Id == group.Id);
        Assert.Empty(_app.Data.Overrides);
        Assert.Empty(_app.Data.Boxes.Hidden);
    }

    [Fact]
    public async Task A_preset_of_a_deleted_group_isnt_overwritten_with_nothing()
    {
        await _app.RefreshAsync();
        var group = _app.AddGroup();
        group.Rules[0].Text = "discord";
        _app.GroupsChanged();
        var preset = (await _app.SavePresetAsync("Mine", new Part(group.Id, null)))!;
        _app.DeleteGroup(group);
        await _app.UpdatePresetAsync(preset);
        _app.SaveToPreset(preset, new Dictionary<string, Pt>());
        Assert.Single(preset.Layout.Icons);
    }

    // ---- Pins ----

    [Fact]
    public async Task Sorting_leaves_a_pinned_icon_and_its_spot_alone()
    {
        Put(Telegram, new(23, 442));
        Put(Vivaldi, new(23, 2));  // where the sort would like to start
        Put(Discord, new(3063, 1762));
        await _app.RefreshAsync();
        await _app.TogglePinAsync(Vivaldi.Key);
        await _app.TogglePinAsync(Discord.Key);
        Assert.True(await _app.ApplySortAsync());
        Assert.Equal(new(23, 2), At(Vivaldi));
        Assert.Equal(new(3063, 1762), At(Discord));
        EverySpotIsUsedOnce();
        await _app.TogglePinAsync(Discord.Key);
        await _app.ApplySortAsync();
        Assert.NotEqual(new(3063, 1762), At(Discord));
    }

    [Fact]
    public async Task A_preset_goes_around_a_pinned_icon()
    {
        await _app.RefreshAsync();
        var preset = (await _app.SavePresetAsync("Work"))!;
        Put(Discord, new(1847, 882));
        Put(Vivaldi, Telegram.Pos);  // sits on a spot that the preset gives to Telegram
        Put(Telegram, new(2151, 882));
        await _app.RefreshAsync();
        await _app.TogglePinAsync(Vivaldi.Key);
        await _app.ApplyPresetAsync(preset);
        Assert.Equal(Telegram.Pos, At(Vivaldi));
        Assert.Equal(Discord.Pos, At(Discord));
        Assert.Equal(Firefox.Pos, At(Firefox));
        EverySpotIsUsedOnce();
        await _app.UndoAsync();
        Assert.Equal(new(1847, 882), At(Discord));
        Assert.Equal(Telegram.Pos, At(Vivaldi));
        EverySpotIsUsedOnce();
    }

    /// <summary>Windows throws icons of a lost screen onto another. A pin mustn't keep them there.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_pinned_icon_returns_to_its_own_place_with_its_screen(bool usePreset)
    {
        var home = new Pt(-2546, 2);
        await _app.RefreshAsync();
        var preset = (await _app.SavePresetAsync("Work"))!;  // here Discord is somewhere else
        Put(Discord, home);
        await _app.TogglePinAsync(Discord.Key);
        await Wait(30);
        if (usePreset) (_app.ActiveProfile!.Rule, _app.ActiveProfile.PresetId) = (SetupRule.UsePreset, preset.Id);

        Put(Discord, new(631, 2));
        _screens = MainOnly;
        _app.DisplayChanged();
        await Wait(6);
        await _app.AnswerAsync(null);
        await Wait(30);
        _screens = Both;
        _app.DisplayChanged();
        await Wait(12);
        Assert.Equal(home, At(Discord));
        Assert.Equal(Telegram.Pos, At(Telegram));
        EverySpotIsUsedOnce();
    }

    [Fact]
    public async Task A_pinned_icon_stays_when_its_group_rolls_up()
    {
        _app.Data.ShowBoxes = true;
        await _app.RefreshAsync();
        await _app.TogglePinAsync(Discord.Key);
        GroupBox Chat() => _app.FindBoxes(_app.Desktop).Single(b => b.Category == "chat");
        await _app.ToggleRollAsync(Chat());
        Assert.Equal(Discord.Pos, At(Discord));
        Assert.True(_app.IsRolled(Telegram.Key));
        await _app.TogglePinAsync(Telegram.Key);  // pinning brings it back
        Assert.Equal(Telegram.Pos, At(Telegram));
        await _app.ToggleRollAsync(Chat());  // nothing left to hide
        Assert.Equal(Telegram.Pos, At(Telegram));
    }

    // ---- New versions ----

    [Theory]
    [InlineData("""{"tag_name":"v1.3.0","html_url":"https://github.com/The1Azreen/Just-Another-Icon-Organizer/releases/tag/v1.3.0"}""", "1.3.0", "tag/v1.3.0")]
    [InlineData("""{"tag_name":"v1.3","html_url":"https://example.com/evil"}""", "1.3.0", "releases/latest")]
    [InlineData("""{"tag_name":"v1.2.0"}""", null, "")]
    [InlineData("""{"tag_name":"v1.1.9"}""", null, "")]
    [InlineData("""{"tag_name":"nightly"}""", null, "")]
    [InlineData("""{"message":"Not Found"}""", null, "")]
    [InlineData("<html>", null, "")]
    [InlineData("[]", null, "")]
    public void Only_a_newer_version_is_reported(string answer, string? version, string page)
    {
        var release = Updates.Newer(answer, new(1, 2, 0));
        Assert.Equal(version, release?.Version.ToString());
        if (release is not null) Assert.EndsWith(page, release.Page);
    }
}
