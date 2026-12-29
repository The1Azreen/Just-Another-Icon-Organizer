namespace IconOrganizer.Tests;

public class ClassifierTests
{
    static string Lnk(string name, string target = "", string args = "") =>
        Classifier.Classify(new AppInfo { Key = $@"C:\Desktop\{name}.lnk", Name = name, Target = target, Arguments = args }).Category;

    static string Url(string name, string target) =>
        Classifier.Classify(new AppInfo { Key = $@"C:\Desktop\{name}.url", Name = name, Target = target }).Category;

    [Theory]
    [InlineData("Visual Studio Code", "dev")]
    [InlineData("Unity 2022.3.47f1", "dev")]
    [InlineData("R 4.4.1", "dev")]
    [InlineData("foobar2000 - Shortcut", "media")]
    [InlineData("MPC-BE x64", "media")]
    [InlineData("Google Chrome", "internet")]
    [InlineData("Zoom Workplace", "chat")]
    [InlineData("Epic Games Launcher", "gametools")]
    [InlineData("EA", "gametools")]
    [InlineData("AMD Software\uA789 Adrenalin Edition", "system")]
    [InlineData("DaVinci Resolve", "creative")]
    [InlineData("OBS Studio", "creative")]
    public void Knows_common_apps_by_name(string name, string category) => Assert.Equal(category, Lnk(name));

    [Fact]
    public void Steam_shortcuts_are_games_unless_the_app_is_known()
    {
        Assert.Equal("games", Url("Hades II", "steam://rungameid/1145350"));
        Assert.Equal("creative", Url("Krita", "steam://rungameid/1360000"));
        Assert.Equal("internet", Url("My site", "https://example.com"));
    }

    [Fact]
    public void Web_apps_are_judged_by_name_not_by_the_browser()
    {
        const string chrome = @"C:\Program Files\Google\Chrome\Application\chrome_proxy.exe";
        Assert.Equal("office", Lnk("Google Docs", chrome, "--profile-directory=Default --app-id=abc"));
        Assert.Equal("internet", Lnk("Something", chrome, "--app-id=abc"));
    }

    [Fact]
    public void Game_folders_and_launcher_arguments_mean_games()
    {
        Assert.Equal("games", Lnk("Foo", @"D:\SteamLibrary\steamapps\common\Foo\foo.exe"));
        Assert.Equal("games", Lnk("Valorant", @"C:\Riot Games\Riot Client\RiotClientServices.exe", "--launch-product=valorant"));
    }

    [Fact]
    public void Game_titles_are_not_mistaken_for_apps()
    {
        Assert.Equal("games", Lnk("Mirror's Edge", @"D:\Games\Edge\me.exe"));
        Assert.Equal("games", Url("Sunshine Heavy Industries", "steam://rungameid/1"));
        Assert.Equal("games", Url("SteamWorld Dig", "steam://rungameid/2"));
    }

    [Fact]
    public void Files_folders_and_choices()
    {
        Assert.Equal("files", Classifier.Classify(new AppInfo { Key = @"C:\D\discorddelete.ahk", Name = "discorddelete" }).Category);
        Assert.Equal("folders", Classifier.Classify(new AppInfo { Key = @"C:\D\Github", Name = "Github", IsFolder = true }).Category);
        Assert.Equal("system", Classifier.Classify(new AppInfo { Key = "::{645FF040-5081-101B-9F08-00AA002F954E}", Name = "Recycle Bin" }).Category);
        var mine = new Dictionary<string, string> { [@"C:\D\x.lnk"] = "media" };
        Assert.Equal("media", Classifier.Classify(new AppInfo { Key = @"C:\D\x.lnk", Name = "Blender" }, mine).Category);
    }
}
