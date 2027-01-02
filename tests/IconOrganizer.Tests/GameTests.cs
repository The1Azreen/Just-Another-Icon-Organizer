using System.Text;
using IconOrganizer.Shell;
using static IconOrganizer.Tests.TestData;

namespace IconOrganizer.Tests;

/// <summary>Reading game libraries from made-up files, and installing from a pretend launcher.</summary>
public sealed class GameTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "jaio-" + Guid.NewGuid().ToString("N"));
    public void Dispose() => Remove(_folder);

    // ---- Steam's files ----

    static readonly (uint Id, string Name, string Type, string Systems)[] Apps =
        [(10, "Tiny Kingdoms", "Game", "windows,linux"), (20, "Tiny Kingdoms Soundtrack", "Music", ""), (30, "Ghost Train™", "game", ""), (40, "Only for Macs", "game", "macos"), (50, "Not mine", "game", "windows")];

    /// <summary>Writes the format the way Steam does, with names in the data or in a table.</summary>
    static byte[] App((uint Id, string Name, string Type, string Systems) app, List<string>? keys)
    {
        var b = new List<byte>();
        void Key(byte kind, string key)
        {
            b.Add(kind);
            if (keys is null) { b.AddRange(Encoding.UTF8.GetBytes(key)); b.Add(0); return; }
            if (!keys.Contains(key)) keys.Add(key);
            b.AddRange(BitConverter.GetBytes(keys.IndexOf(key)));
        }
        void Text(string key, string value) { Key(1, key); b.AddRange(Encoding.UTF8.GetBytes(value)); b.Add(0); }
        Key(0, "appinfo");
        Key(2, "appid"); b.AddRange(BitConverter.GetBytes(app.Id));
        Key(0, "common");
        Text("name", app.Name); Text("type", app.Type); Text("icon", "abc"); Text("clienticon", "def");
        if (app.Systems.Length > 0) Text("oslist", app.Systems);
        Key(7, "big"); b.AddRange(BitConverter.GetBytes(1234567890123UL));
        b.AddRange([8, 8, 8]);
        return [.. b];
    }

    static byte[] Join(params IEnumerable<byte>[] parts) => parts.SelectMany(p => p).ToArray();
    static byte[] U(params uint[] numbers) => numbers.SelectMany(BitConverter.GetBytes).ToArray();
    static byte[] Table(List<string> keys) => keys.SelectMany(k => Encoding.UTF8.GetBytes(k).Append((byte)0)).ToArray();

    static byte[] AppFile(string version)
    {
        if (version == "single") return Join(U(0x07564428, 1), Apps.SelectMany(a => App(a, null) is var d ? Join(U(a.Id, (uint)d.Length + 60), new byte[60], d) : []), U(0));
        var keys = new List<string>();
        var data = Apps.Select(a => App(a, keys)).ToList();
        if (version == "table")
        {
            var body = Join([.. data.Select((d, i) => Join(U(Apps[i].Id, (uint)d.Length + 60), new byte[60], d)), U(0)]);
            return Join(U(0x07564429, 1), BitConverter.GetBytes(16L + body.Length), body, U((uint)keys.Count), Table(keys));
        }
        // The index has entries of different sizes, which must not matter.
        var index = new byte[80 * Apps.Length + 2];
        var all = Join([.. data.Select(d => Join(new byte[20], d))]);
        return Join(U(0x0756442A, 1, 0, 256, (uint)Apps.Length, (uint)index.Length, (uint)keys.Count, (uint)Table(keys).Length, (uint)all.Length, 0, 0), index, Table(keys), all);
    }

    static byte[] Licences(params (uint Package, uint[] Apps)[] packages)
    {
        byte[] T(string s) => [.. Encoding.UTF8.GetBytes(s), 0];
        return Join(U(0x06565528, 1), packages.SelectMany(p => Join(U(p.Package), new byte[32], [0], T(p.Package.ToString()), [0], T("appids"),
            p.Apps.SelectMany((a, i) => Join([2], T(i.ToString()), U(a))), [8, 8, 8])), U(uint.MaxValue));
    }

    [Theory]
    [InlineData("split")]
    [InlineData("table")]
    [InlineData("single")]
    public void Steam_games_are_those_with_a_licence_that_run_on_Windows(string version)
    {
        var owned = SteamFiles.ReadOwned(Licences((0, [50]), (7, [10, 20]), (8, [30, 40])));
        var played = SteamFiles.ReadText("\"apps\" { \"10\" { \"LastPlayed\" \"1700000000\" \"Playtime\" \"125\" } }").Node("apps")!;
        var games = Games.FromSteam(SteamFiles.ReadApps(AppFile(version)), owned, played, (id, icon) => $"{id}/{icon}", icon => icon + ".ico");
        Assert.Equal(["Tiny Kingdoms", "Ghost Train™"], games.Select(g => g.Name));
        Assert.Equal((125, 2023, "10/abc", "def.ico", "steam:10"), (games[0].Minutes, games[0].Played!.Value.Year, games[0].Picture, games[0].IconFile, games[0].Key));
        Assert.Null(games[1].Played);
    }

    [Fact]
    public void Files_that_are_cut_off_or_unknown_give_an_error_and_never_hang()
    {
        Assert.Throws<InvalidDataException>(() => SteamFiles.ReadApps(U(1, 2, 3)));
        Assert.Throws<InvalidDataException>(() => SteamFiles.ReadOwned(U(1, 2, 3)));
        foreach (var version in new[] { "split", "table", "single" })
        {
            var file = AppFile(version);
            for (var length = 1; length < file.Length; length += 3)
                try { SteamFiles.ReadApps(file[..length]); }
                catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException) { }
        }
    }

    [Theory]
    [InlineData("4", 0, 0, 1.0)]
    [InlineData("6", 100, 10, 1.0)]  // an update of a game that is there
    [InlineData("1026", 100, 25, 0.25)]
    [InlineData("1026", 100, 100, 0.99)]
    [InlineData("1026", 0, 0, 0.0)]
    public void Progress_of_a_Steam_install(string flags, int all, int done, double expected)
    {
        var text = $"\"AppState\"\n{{\n\t\"appid\"\t\t\"10\"\n\t\"StateFlags\"\t\t\"{flags}\"\n\t\"BytesToDownload\"\t\t\"{all}\"\n\t\"BytesDownloaded\"\t\t\"{done}\"\n\t\"UserConfig\"\n\t{{\n\t}}\n}}";
        Assert.Equal(("steam:10", expected), Games.SteamProgress(text));
    }

    [Fact]
    public void Folders_of_Steam_are_read_from_text() =>
        Assert.Equal(@"D:\My ""games""", SteamFiles.ReadText("// note\n\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"D:\\\\My \\\"games\\\"\"\n\t}\n}").Node("LibraryFolders")!.Node("0")!.Text("path"));

    // ---- The list ----

    static readonly Game[] Mine =
    [
        new("steam", "10", "Tiny Kingdoms") { Minutes = 30, Played = new(2025, 1, 1) }, new("gog", "5", "Ghost Train"),
        new("epic", "Abc", "Orbit Runner") { Minutes = 900, Played = new(2020, 1, 1) }, new("steam", "11", "Tiny Trains"),
    ];

    [Fact]
    public void The_list_leaves_out_installed_games_and_can_be_searched_and_sorted()
    {
        List<string> List(string search = "", string? store = null, GameOrder order = GameOrder.Name, params (string, double)[] installs) =>
            Games.NotInstalled(Mine, installs.ToDictionary(i => i.Item1, i => i.Item2), search, store, order).Select(g => g.Name).ToList();
        Assert.Equal(["Ghost Train", "Orbit Runner", "Tiny Kingdoms", "Tiny Trains"], List());
        Assert.Equal(["Tiny Trains", "Ghost Train", "Orbit Runner"], List(installs: [("steam:10", 1), ("steam:11", 0.4)]));
        Assert.Equal(["Ghost Train", "Tiny Trains"], List(" TRAIN "));
        Assert.Equal(["Tiny Trains"], List("train tiny"));
        Assert.Equal(["Tiny Kingdoms", "Tiny Trains"], List(store: "steam"));
        Assert.Equal("Orbit Runner", List(order: GameOrder.MostPlayed)[0]);
        Assert.Equal("Tiny Kingdoms", List(order: GameOrder.LastPlayed)[0]);
    }

    [Fact]
    public void Only_plain_ids_become_links()
    {
        Assert.Equal("steam://install/10", GameStore.Get("steam")!.LinkFor("10"));
        Assert.Equal("com.epicgames.launcher://apps/Abc?action=install", GameStore.Get("epic")!.LinkFor("Abc"));
        foreach (var odd in new[] { "", "10/../x", "a b", "1?x=2", "a\"b", "10\n" }) Assert.Null(GameStore.Get("steam")!.LinkFor(odd));
    }

    [Fact]
    public void A_shortcut_gets_a_name_Windows_allows()
    {
        Assert.Equal("Half-Life 2 Episode One.url", Games.FileName("Half-Life 2: Episode One"));
        Assert.Equal("Who.url", Games.FileName("Who?.. "));
        Assert.Equal("Game.url", Games.FileName("???"));
        Assert.Contains("URL=steam://rungameid/10\r\n", Games.SteamShortcut("10", null));
    }

    // ---- Installing ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_game_that_gets_ready_gets_an_icon_once(bool wanted)
    {
        var now = new DateTime(2026, 1, 5, 12, 0, 0);
        List<string> opened = [], added = [], said = [];
        Dictionary<string, double> installs = [];
        using var app = new Controller(new Store(_folder), false, new Platform(() => Both, () => Desktop(Icon("a", 23, 2)), _ => { }, () => false, () => now)
        {
            OpenLink = opened.Add, ReadInstalls = () => new(installs), AddGameIcon = (id, game) => added.Add($"{id} {game.Name}"),
        });
        app.Said += (text, _) => said.Add(text);
        app.Data.GameIcons = wanted;
        async Task Wait(int seconds) { for (var i = 0; i < seconds; i++) { now = now.AddSeconds(1); await app.TickAsync(); } }

        Assert.True(app.InstallGame(Mine[0]));
        Assert.True(app.InstallGame(Mine[2]));
        Assert.Equal(["steam://install/10", "com.epicgames.launcher://apps/Abc?action=install"], opened);
        installs["steam:10"] = 0.5;
        await Wait(60);
        Assert.Empty(added);
        Assert.Equal(2, new Store(_folder).Load().Installing.Count);  // also known after a restart
        (installs["steam:10"], installs["epic:Abc"]) = (1, 1);
        await Wait(60);
        Assert.Equal(wanted ? ["10 Tiny Kingdoms"] : [], added);  // Epic makes its own shortcut
        Assert.Contains("Tiny Kingdoms is ready to play", said);
        Assert.Contains("Orbit Runner is ready to play", said);
        Assert.Empty(app.Data.Installing);
    }

    [Fact]
    public async Task An_install_that_never_starts_is_forgotten_and_a_missing_launcher_is_reported()
    {
        var now = new DateTime(2026, 1, 5, 12, 0, 0);
        var gone = false;
        (string Text, bool Bad) last = default;
        using var app = new Controller(new Store(_folder), false, new Platform(() => Both, () => Desktop(Icon("a", 23, 2)), _ => { }, () => false, () => now)
            { OpenLink = _ => { if (gone) throw new IOException("x"); } });
        app.Said += (text, bad) => last = (text, bad);
        app.InstallGame(Mine[0]);
        for (var i = 0; i < 6; i++) { now = now.AddHours(12); await app.TickAsync(); }
        Assert.Empty(app.Data.Installing);
        gone = true;
        Assert.False(app.InstallGame(Mine[2]));
        Assert.Equal(("Couldn't open Epic Games. Is it still installed?", true), last);
        Assert.Empty(app.Data.Installing);
    }

    [Fact]
    public void A_database_that_is_missing_or_broken_gives_an_error()
    {
        Directory.CreateDirectory(_folder);
        var file = Path.Combine(_folder, "odd #1 %.db");
        Assert.Throws<IOException>(() => new Sqlite(file));
        Assert.False(File.Exists(file));
        File.WriteAllText(file, new string('x', 5000));
        Assert.Throws<IOException>(() => new Sqlite(file));
        File.WriteAllBytes(file, []);  // an empty file is an empty database
        using var db = new Sqlite(file);
        Assert.Equal("ä|", string.Join("|", db.Query("select 'ä', null").Single()));
    }
}
