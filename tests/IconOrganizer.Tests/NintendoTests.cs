using static IconOrganizer.Tests.TestData;

namespace IconOrganizer.Tests;

/// <summary>What the app does with the answer of Nintendo's page. Nothing here goes online.</summary>
public sealed class NintendoTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "jaio-" + Guid.NewGuid().ToString("N"));
    static readonly DateTime Now = new(2026, 1, 5, 12, 0, 0);
    public void Dispose() => Remove(_folder);

    [Theory]
    [InlineData("https://accounts.nintendo.com/portal/vgcs/", true)]
    [InlineData("https://accounts.nintendo.com/portal/vgcs?sort=x", true)]
    [InlineData("https://accounts.nintendo.com/login?post_login_redirect_uri=https://accounts.nintendo.com/portal/vgcs/", false)]
    [InlineData("http://accounts.nintendo.com/portal/vgcs/", false)]
    [InlineData("https://accounts.nintendo.com.example.com/portal/vgcs/", false)]
    [InlineData("https://accounts.nintendo.com@example.com/portal/vgcs/", false)]
    [InlineData("https://accounts.nintendo.com:8443/portal/vgcs/", false)]
    [InlineData("about:blank", false)]
    [InlineData(null, false)]
    public void Only_the_real_page_is_asked(string? address, bool expected) => Assert.Equal(expected, Nintendo.IsPage(address));

    [Fact]
    public void Games_are_read_and_odd_ones_left_out()
    {
        var library = Nintendo.Read("""
            {"country":"GB","games":[{"id":"0100ABF008968000","name":" Lantern Keep "},{"id":"0100abf008968000","name":"Twice"},{"id":"../x","name":"Odd"},{"id":"0100000000000001","name":""},{"id":null,"name":"x"},null]}
            """, Now);
        Assert.Equal(("GB", Now), (library.Country, library.Updated));
        Assert.Equal(new NintendoGame("0100abf008968000", "Lantern Keep"), Assert.Single(library.Games));
        Assert.Empty(Nintendo.Read("""{"country":"US","games":[]}""", Now).Games);
    }

    [Theory]
    [InlineData("""{"error":"page"}""", "may have changed")]
    [InlineData("""{"error":"shop","detail":"HTTP 403"}""", "HTTP 403")]
    [InlineData("""{"country":"US/../x","games":[]}""", "may have changed")]
    [InlineData("""{"games":5}""", "may have changed")]
    [InlineData("null", "may have changed")]
    [InlineData("\"text\"", "may have changed")]
    public void A_bad_answer_is_explained(string json, string part) => Assert.Contains(part, Assert.Throws<InvalidDataException>(() => Nintendo.Read(json, Now)).Message);

    [Fact]
    public async Task It_is_off_at_first_and_turning_it_off_removes_everything()
    {
        List<string> opened = [];
        using var app = new Controller(new Store(_folder), false, new Platform(() => Both, () => Desktop(Icon("a", 23, 2)), _ => { }, () => false, () => Now)
            { OpenLink = opened.Add, ReadGames = () => new([new("steam", "10", "Tiny Kingdoms")], []) });
        async Task<List<string>> List() => (await app.FindGamesAsync()).List.Games.Select(g => g.Key).ToList();
        Assert.False(app.Data.UseNintendo);
        await app.UseNintendoAsync(true);
        Assert.Equal(["steam:10"], await List());
        app.SetNintendo(new() { Country = "JP", Updated = Now, Games = [new("0100abf008968000", "Lantern Keep")] });
        Assert.Equal(["steam:10", "switch:0100abf008968000"], await List());
        Assert.Equal("JP", new Store(_folder).Load().Nintendo!.Country);

        Assert.True(app.InstallGame(new("switch", "0100abf008968000", "Lantern Keep")));
        Assert.Equal("https://ec.nintendo.com/apps/0100abf008968000/JP", Assert.Single(opened));
        Assert.Empty(app.Data.Installing);  // there is nothing to wait for

        Directory.CreateDirectory(Path.Combine(app.NintendoFolder, "EBWebView"));
        File.WriteAllText(Path.Combine(app.NintendoFolder, "EBWebView", "Cookies"), "x");
        Assert.True(await app.ForgetNintendoAsync());
        Assert.True(Directory.Exists(app.NintendoFolder));  // still wanted
        await app.UseNintendoAsync(false);
        Assert.False(Directory.Exists(app.NintendoFolder));
        Assert.True(File.Exists(Path.Combine(_folder, "data.json")) || Directory.GetFiles(_folder).Length > 0);
        Assert.Equal(["steam:10"], await List());
        Assert.Null(new Store(_folder).Load().Nintendo);
        Assert.DoesNotContain("Nintendo\":{", SetupFile.Export(app.Data));
    }
}
