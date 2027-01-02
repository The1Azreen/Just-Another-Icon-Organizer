using System.Text.RegularExpressions;

namespace IconOrganizer.Core;

/// <summary>A launcher that has games to install.</summary>
/// <param name="Link">Opens the launcher's own install window, or only the game's page when <paramref name="Action"/> is something else.</param>
public sealed partial record GameStore(string Id, string Name, string Link, string Action = "Install")
{
    /// <summary>These can't be installed on a PC, so they are only there to look at.</summary>
    public const string Switch = "switch";

    public static readonly IReadOnlyList<GameStore> All =
    [
        new("steam", "Steam", "steam://install/{0}"),
        new("gog", "GOG", "goggalaxy://openGameView/{0}", "Open"),
        new("epic", "Epic Games", "com.epicgames.launcher://apps/{0}?action=install"),
        new("amazon", "Amazon Games", "amazon-games://install/{0}"),
        new("uplay", "Ubisoft Connect", "uplay://install/{0}"),
        new(Switch, "Nintendo Switch", "https://ec.nintendo.com/apps/{0}/{1}", "View"),
    ];

    public static GameStore? Get(string id) => All.FirstOrDefault(s => s.Id == id);

    /// <summary>The link for a game. Ids come from files of other programs, so anything odd in them is refused.</summary>
    public string? LinkFor(string game, string country = "US") => SafeId().IsMatch(game) ? string.Format(Link, game, country) : null;

    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,120}\z")] private static partial Regex SafeId();
}

/// <summary>A game the user owns.</summary>
public sealed record Game(string Store, string Id, string Name)
{
    public int Minutes { get; init; }
    public DateTime? Played { get; init; }
    /// <summary>A small picture on this PC.</summary>
    public string? Picture { get; init; }
    /// <summary>The icon file the launcher makes once the game is installed.</summary>
    public string? IconFile { get; init; }
    public string Key => $"{Store}:{Id}";
}

/// <summary>What the launchers on this PC know. Problems are those of launchers whose games couldn't be read.</summary>
public sealed record GameList(List<Game> Games, List<string> Problems);

/// <summary>A game whose install was started here.</summary>
public sealed class GameWait
{
    public string Name { get; set; } = "";
    public string? IconFile { get; set; }
    public DateTime Since { get; set; }
}

public enum GameOrder { Name, LastPlayed, MostPlayed }

public static class Games
{
    /// <param name="installs">How far each game is, by key; 1 when it is ready to play.</param>
    public static List<Game> NotInstalled(IEnumerable<Game> games, IReadOnlyDictionary<string, double> installs, string search, string? store, GameOrder order)
    {
        var words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var left = games.Where(g => installs.GetValueOrDefault(g.Key) < 1 && (store is null || g.Store == store)
            && words.All(w => g.Name.Contains(w, StringComparison.CurrentCultureIgnoreCase)));
        // Those on their way come first.
        var sorted = left.OrderBy(g => !installs.ContainsKey(g.Key));
        sorted = order switch
        {
            GameOrder.LastPlayed => sorted.ThenByDescending(g => g.Played ?? DateTime.MinValue),
            GameOrder.MostPlayed => sorted.ThenByDescending(g => g.Minutes),
            _ => sorted,
        };
        return sorted.ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>The games in Steam's own files.</summary>
    public static List<Game> FromSteam(IEnumerable<VdfNode> apps, IReadOnlySet<uint> owned, VdfNode played, Func<uint, string, string?> pictureOf, Func<string, string?> iconOf)
    {
        var result = new Dictionary<uint, Game>();
        foreach (var app in apps)
        {
            var id = (uint)app.Number("appid");
            if (!owned.Contains(id) || app.Node("common") is not { } about || !about.Text("type").Equals("game", StringComparison.OrdinalIgnoreCase)) continue;
            var systems = about.Text("oslist");
            var name = about.Text("name").Trim();
            if (name.Length == 0 || systems.Length > 0 && !systems.Contains("windows", StringComparison.OrdinalIgnoreCase)) continue;
            var use = played.Node(id.ToString());
            result[id] = new("steam", id.ToString(), name)
            {
                Minutes = (int)(use?.Number("Playtime") ?? 0),
                Played = use?.Number("LastPlayed") is > 86400 and var seconds ? DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime : null,
                Picture = pictureOf(id, about.Text("icon")),
                IconFile = about.Text("clienticon") is { Length: > 0 } icon ? iconOf(icon) : null,
            };
        }
        return [.. result.Values];
    }

    /// <summary>How far a game is, from Steam's "appmanifest" file.</summary>
    public static (string Key, double Done)? SteamProgress(string manifest)
    {
        if (SteamFiles.ReadText(manifest).Node("AppState") is not { } state || state.Number("appid") is not (> 0 and var id)) return null;
        const long ready = 4;
        double all = state.Number("BytesToDownload") + state.Number("BytesToStage"), done = state.Number("BytesDownloaded") + state.Number("BytesStaged");
        // An update of an installed game isn't an install.
        return ($"steam:{id}", (state.Number("StateFlags") & ready) != 0 ? 1 : all > 0 ? Math.Min(0.99, done / all) : 0);
    }

    /// <summary>A desktop shortcut that starts a Steam game, like the ones Steam makes.</summary>
    public static string SteamShortcut(string id, string? iconFile) =>
        $"[InternetShortcut]\r\nURL=steam://rungameid/{id}\r\n{(iconFile is null ? "" : $"IconFile={iconFile}\r\nIconIndex=0\r\n")}";

    public static string FileName(string game)
    {
        var name = string.Concat(game.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c));
        name = string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.', ' ');
        return (name.Length == 0 ? "Game" : name.Length > 100 ? name[..100].TrimEnd() : name) + ".url";
    }
}

public sealed partial class Controller
{
    DateTime _checkGamesAt;
    /// <summary>Games that were ready at the last look. A launcher may need a moment to make its own shortcut.</summary>
    readonly HashSet<string> _ready = [];

    public async Task<(GameList List, Dictionary<string, double> Installs)> FindGamesAsync()
    {
        var list = Task.Run(_windows.ReadGames);
        var installs = Task.Run(_windows.ReadInstalls);
        var found = await list;
        if (Data is { UseNintendo: true, Nintendo: { } nintendo })
            found = found with { Games = [.. found.Games, .. nintendo.Games.Select(g => new Game(GameStore.Switch, g.Id, g.Name))] };
        return (found, await installs);
    }

    public Task<Dictionary<string, double>> ReadInstallsAsync() => Task.Run(_windows.ReadInstalls);

    /// <summary>Asks the game's launcher to install it. The launcher then asks where, and downloads it.</summary>
    public bool InstallGame(Game game)
    {
        if (GameStore.Get(game.Store) is not { } store || store.LinkFor(game.Id, Data.Nintendo?.Country ?? "US") is not { } link) return false;
        try { _windows.OpenLink(link); }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Said?.Invoke($"Couldn't open {store.Name}. Is it still installed?", true);
            return false;
        }
        if (store.Id == GameStore.Switch) return true;
        Data.Installing[game.Key] = new() { Name = game.Name, IconFile = game.IconFile, Since = _windows.Now() };
        Save();
        Said?.Invoke(store.Action == "Install" ? $"Opening {store.Name} to install {game.Name}" : $"Opening {game.Name} in GOG Galaxy. Press Install there", false);
        return true;
    }

    /// <summary>Notices when a game is ready. Its icon then joins its group like any new icon.</summary>
    async Task CheckGamesAsync(DateTime now)
    {
        if (Data.Installing.Count == 0 || now < _checkGamesAt) return;
        _checkGamesAt = now.AddSeconds(15);
        var installs = await ReadInstallsAsync();
        foreach (var (key, game) in Data.Installing.ToList())
        {
            if (installs.GetValueOrDefault(key) < 1)
            {
                _ready.Remove(key);
                // The user changed their mind in the launcher.
                if (now - game.Since > TimeSpan.FromDays(installs.ContainsKey(key) ? 60 : 2) && Data.Installing.Remove(key)) Save();
                continue;
            }
            if (_ready.Add(key)) continue;
            _ready.Remove(key);
            Data.Installing.Remove(key);
            Save();
            // The other launchers make a shortcut by themselves.
            if (Data.GameIcons && key.StartsWith("steam:"))
                try { await Task.Run(() => _windows.AddGameIcon(key["steam:".Length..], game)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Fail($"{game.Name} is ready, but its icon couldn't be made", e); continue; }
            Said?.Invoke($"{game.Name} is ready to play", false);
        }
    }
}
