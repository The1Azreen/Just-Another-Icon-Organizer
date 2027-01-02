using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using IconOrganizer.Core;
using Microsoft.Win32;

namespace IconOrganizer.Shell;

/// <summary>Finds the user's games in the files the launchers keep on this PC. It only reads, and sends nothing anywhere.</summary>
static class GameLibraries
{
    static string? SteamFolder => (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string)?.Replace('/', '\\') is { } path && Directory.Exists(path) ? path : null;
    static string Galaxy => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"GOG.com\Galaxy\storage\galaxy-2.0.db");

    public static GameList Read()
    {
        var games = new List<Game>();
        var problems = new List<string>();
        void Try(string name, Func<IEnumerable<Game>> read)
        {
            try { games.AddRange(read()); }
            catch (Exception e) when (IsExpected(e))
            {
                Trace.WriteLine(e);
                problems.Add(name);
            }
        }
        if (SteamFolder is { } steam) Try("Steam", () => ReadSteam(steam));
        if (File.Exists(Galaxy)) Try("GOG Galaxy", ReadGalaxy);
        return new(games, problems);
    }

    static bool IsExpected(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or IndexOutOfRangeException
        or JsonException or FormatException or InvalidCastException or OverflowException or System.Security.SecurityException;

    /// <summary>Reads a file even while its program is writing to it.</summary>
    static byte[] Bytes(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    static string Text(string path) => System.Text.Encoding.UTF8.GetString(Bytes(path));

    // ---- Steam ----

    static List<Game> ReadSteam(string steam)
    {
        var cache = Path.Combine(steam, "appcache");
        var owned = SteamFiles.ReadOwned(Bytes(Path.Combine(cache, "packageinfo.vdf")));
        // Newer versions have a folder with many files and older ones a single file.
        var split = Path.Combine(cache, "appinfo");
        var files = Directory.Exists(split) ? Directory.GetFiles(split, "appinfo_*.vdf") : [];
        if (files.Length == 0) files = [Path.Combine(cache, "appinfo.vdf")];
        var apps = new List<VdfNode>();
        Exception? problem = null;
        foreach (var file in files)
            try { apps.AddRange(SteamFiles.ReadApps(Bytes(file))); }
            catch (Exception e) when (IsExpected(e)) { problem = e; }  // one that is being written shouldn't hide all others
        if (apps.Count == 0 && problem is not null) throw new IOException(problem.Message, problem);

        string pictures = Path.Combine(cache, "librarycache"), icons = Path.Combine(steam, @"steam\games");
        return Games.FromSteam(apps, owned, ReadPlayed(steam),
            (id, icon) => icon.Length > 0 ? Path.Combine(pictures, id.ToString(), icon + ".jpg") : null,
            icon => Path.Combine(icons, icon + ".ico"));
    }

    /// <summary>When the account that is signed in, or was last, played what.</summary>
    static VdfNode ReadPlayed(string steam)
    {
        try
        {
            var user = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "ActiveUser", 0) is int id ? id : 0;
            var folder = new DirectoryInfo(Path.Combine(steam, "userdata"));
            if (!folder.Exists) return [];
            var files = folder.GetDirectories().Select(d => new FileInfo(Path.Combine(d.FullName, @"config\localconfig.vdf"))).Where(f => f.Exists).ToList();
            var mine = files.FirstOrDefault(f => f.Directory!.Parent!.Name == unchecked((uint)user).ToString()) ?? files.MaxBy(f => f.LastWriteTimeUtc);
            return mine is null ? [] : SteamFiles.ReadText(Text(mine.FullName)).Node("UserLocalConfigStore")?.Node("Software")?.Node("Valve")?.Node("Steam")?.Node("apps") ?? [];
        }
        catch (Exception e) when (IsExpected(e)) { return []; }
    }

    // ---- GOG Galaxy, which also knows the games of launchers the user has linked to it ----

    static List<Game> ReadGalaxy()
    {
        using var db = new Sqlite(Galaxy);
        var stores = string.Join(" or ", GameStore.All.Where(s => s.Id != "steam").Select(s => $"l.releaseKey like '{s.Id}\\_%' escape '\\'"));
        var rows = db.Query($"""
            select l.releaseKey, g.value, max(t.minutesInGame), max(d.lastPlayedDate)
            from LibraryReleases l
            join LicensedReleases o on o.libraryId = l.id and o.isOwned = 1
            join ReleaseProperties p on p.releaseKey = l.releaseKey and p.isDlc = 0 and p.isVisibleInLibrary = 1
            join GamePieces g on g.releaseKey = l.releaseKey and g.userId = l.userId and g.gamePieceTypeId = (select id from GamePieceTypes where type = 'title')
            left join UserReleaseProperties u on u.releaseKey = l.releaseKey and u.userId = l.userId
            left join GameTimes t on t.releaseKey = l.releaseKey and t.userId = l.userId
            left join LastPlayedDates d on d.gameReleaseKey = l.releaseKey and d.userId = l.userId
            where coalesce(u.isHidden, 0) = 0 and ({stores})
            group by l.releaseKey
            """);
        var result = new List<Game>();
        foreach (var row in rows)
        {
            if (row[0]?.Split('_', 2) is not [var store, var id] || row[1] is null) continue;
            using var json = JsonDocument.Parse(row[1]!);
            if (!json.RootElement.TryGetProperty("title", out var title) || title.ValueKind != JsonValueKind.String || title.GetString()!.Trim() is not { Length: > 0 } name) continue;
            result.Add(new(store, id, name)
            {
                Minutes = int.TryParse(row[2], out var minutes) ? minutes : 0,
                Played = DateTime.TryParse(row[3], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var played) && played.Year > 1990 ? played : null,
            });
        }
        return result;
    }

    // ---- What is installed ----

    public static Dictionary<string, double> ReadInstalls()
    {
        var found = new Dictionary<string, double>();
        static void Try(Action read)
        {
            try { read(); }
            catch (Exception e) when (IsExpected(e)) { Trace.WriteLine(e.Message); }
        }
        Try(() => { foreach (var (key, done) in SteamInstalls()) found[key] = Math.Max(done, found.GetValueOrDefault(key)); });
        void Ready(string store, IEnumerable<string> ids) { foreach (var id in ids) found[$"{store}:{id}"] = 1; }
        Try(() => Ready("gog", KeysOf(@"SOFTWARE\GOG.com\Games")));
        Try(() => Ready("uplay", KeysOf(@"SOFTWARE\Ubisoft\Launcher\Installs")));
        Try(() => Ready("epic", EpicInstalls()));
        Try(() => Ready("amazon", AmazonInstalls()));
        return found;
    }

    static IEnumerable<(string, double)> SteamInstalls()
    {
        if (SteamFolder is not { } steam) yield break;
        var list = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
        var folders = File.Exists(list) ? SteamFiles.ReadText(Text(list)).Node("libraryfolders")?.Values.OfType<VdfNode>().Select(f => f.Text("path")) ?? [] : [];
        foreach (var folder in folders.Append(steam).Select(f => Path.Combine(f, "steamapps")).Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
            foreach (var file in Directory.EnumerateFiles(folder, "appmanifest_*.acf"))
            {
                string text;
                try { text = Text(file); } catch (IOException) { continue; }  // just removed, or being written
                if (Games.SteamProgress(text) is { } game) yield return game;
            }
    }

    static List<string> KeysOf(string path)
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using var key = machine.OpenSubKey(path);
        return [.. key?.GetSubKeyNames() ?? []];
    }

    static IEnumerable<string> EpicInstalls()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
        if (!Directory.Exists(folder)) yield break;
        foreach (var file in Directory.EnumerateFiles(folder, "*.item"))
        {
            using var json = JsonDocument.Parse(Bytes(file));
            var unfinished = json.RootElement.TryGetProperty("bIsIncompleteInstall", out var b) && b.ValueKind == JsonValueKind.True;
            if (!unfinished && json.RootElement.TryGetProperty("AppName", out var name) && name.GetString() is { } id) yield return id;
        }
    }

    static IEnumerable<string> AmazonInstalls()
    {
        using var all = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
        foreach (var name in all?.GetSubKeyNames() ?? [])
        {
            using var key = all!.OpenSubKey(name);
            if (key?.GetValue("UninstallString") is string command && Regex.Match(command, @"Amazon Game Remover\.exe.*\s-p\s+""?([\w.-]+)", RegexOptions.IgnoreCase) is { Success: true } match) yield return match.Groups[1].Value;
        }
    }

    // ---- Doing something ----

    public static void Open(string link)
    {
        using (var key = Registry.ClassesRoot.OpenSubKey(link[..link.IndexOf(':')]))
            if (key?.GetValue("URL Protocol") is null) throw new IOException("No program opens this");
        Process.Start(new ProcessStartInfo(link) { UseShellExecute = true })?.Dispose();
    }

    /// <summary>Puts a shortcut to a Steam game on the desktop, unless there is one.</summary>
    public static void AddIcon(string id, GameWait game)
    {
        var desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var link = new Regex($@"steam://(rungameid|run|launch)/{Regex.Escape(id)}\b", RegexOptions.IgnoreCase);
        foreach (var folder in new[] { desk, Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) }.Where(Directory.Exists))
            if (Directory.EnumerateFiles(folder, "*.url").Any(f => link.IsMatch(Text(f)))) return;
        var path = LooseFiles.FreePath(desk, Games.FileName(game.Name), p => File.Exists(p) || Directory.Exists(p));
        File.WriteAllText(path, Games.SteamShortcut(id, File.Exists(game.IconFile) ? game.IconFile : null));
    }
}
