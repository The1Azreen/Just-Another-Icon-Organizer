using System.Text.RegularExpressions;

namespace IconOrganizer.Core;

/// <summary>A file that lies on the desktop, and when something last happened to it.</summary>
public sealed record FileFacts(string Path, DateTime Touched);

/// <summary>A file that could go somewhere else, and where.</summary>
public sealed record LooseFile(string Path, string Kind, string Folder, DateTime Touched)
{
    public string Name => System.IO.Path.GetFileName(Path);
}

public sealed record MovedFile(string From, string To);

/// <summary>Files that were moved together, so they can be put back together.</summary>
public sealed class FileMove
{
    public DateTime At { get; set; }
    public List<MovedFile> Files { get; set; } = [];
}

public enum Shelf { Pictures, Videos, Music, Documents, Downloads }

/// <summary>Finds files on the desktop that have a better place. It never lists shortcuts, programs or folders.</summary>
public static partial class LooseFiles
{
    static readonly (string Kind, Shelf Shelf, string Sub, string[] Types)[] Places =
    [
        ("Picture", Shelf.Pictures, "", ["png", "jpg", "jpeg", "gif", "bmp", "webp", "heic", "avif", "tif", "tiff", "jfif"]),
        ("Video", Shelf.Videos, "", ["mp4", "mkv", "mov", "avi", "webm", "wmv", "m4v"]),
        ("Audio", Shelf.Music, "", ["mp3", "wav", "flac", "ogg", "m4a", "aac", "opus", "wma"]),
        ("Document", Shelf.Documents, "", ["pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "odt", "ods", "odp", "txt", "rtf", "csv", "md", "epub"]),
        ("Installer", Shelf.Downloads, "Installers", ["msi", "msix", "msixbundle", "appx", "appxbundle"]),
        ("Archive", Shelf.Downloads, "", ["zip", "7z", "rar", "tar", "gz", "iso"]),
    ];

    /// <param name="ownFolder">The folder the user chose for the group a file is in, or null.</param>
    public static List<LooseFile> Find(IEnumerable<FileFacts> files, DateTime now, int days, Func<Shelf, string> folderOf, Func<string, string?> ownFolder)
    {
        var result = new List<LooseFile>();
        foreach (var file in files.Where(f => now - f.Touched >= TimeSpan.FromDays(days)))
        {
            var type = Path.GetExtension(file.Path).TrimStart('.').ToLowerInvariant();
            if (type is "lnk" or "url" or "appref-ms" or "ini" or "") continue;
            var name = Path.GetFileNameWithoutExtension(file.Path);
            var place = Places.FirstOrDefault(p => p.Types.Contains(type));
            // Any other program is probably used from where it is.
            if (type == "exe" && Setup().IsMatch(name)) place = Places.Single(p => p.Kind == "Installer");
            if (place.Kind == "Picture" && Screenshot().IsMatch(name)) place = ("Screenshot", Shelf.Pictures, "Screenshots", []);

            var folder = type == "exe" && place.Kind is null ? null : ownFolder(file.Path);
            if (folder is null && place.Kind is not null && folderOf(place.Shelf) is { Length: > 0 } shelf) folder = Path.Combine(shelf, place.Sub);
            if (folder is null || SamePlace(folder, Path.GetDirectoryName(file.Path)!)) continue;
            result.Add(new(file.Path, place.Kind ?? $"{type.ToUpperInvariant()} file", folder, file.Touched));
        }
        return result.OrderBy(f => f.Folder, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static bool SamePlace(string a, string b) => a.TrimEnd('\\').Equals(b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>A path in the folder that isn't taken, with a number after the name when needed.</summary>
    public static string FreePath(string folder, string file, Func<string, bool> exists)
    {
        var path = Path.Combine(folder, file);
        for (var n = 2; exists(path); n++) path = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(file)} ({n}){Path.GetExtension(file)}");
        return path;
    }

    [GeneratedRegex(@"^(screen ?shot|screen ?capture|snip|capture|bildschirmfoto|スクリーンショット|captura de pantalla|capture d)|\d{4}-\d{2}-\d{2}.*screen", RegexOptions.IgnoreCase)] private static partial Regex Screenshot();
    [GeneratedRegex(@"(^|[^a-z])(setup|install|installer)([^a-z]|$)|(setup|installer)$", RegexOptions.IgnoreCase)] private static partial Regex Setup();
}

public sealed partial class Controller
{
    const int MaxMoves = 10;

    /// <summary>Files on the desktop that could go to a folder. Nothing moves yet.</summary>
    public async Task<List<LooseFile>> FindLooseFilesAsync()
    {
        await RefreshAsync();
        var days = Data.LooseDays;
        var own = Data.Groups.Where(g => g.MoveTo.Length > 0 && !Data.IsHidden(g.Id)).ToDictionary(g => g.Id, g => Environment.ExpandEnvironmentVariables(g.MoveTo));
        var kinds = Kinds;
        return await Task.Run(() => LooseFiles.Find(_windows.ReadDesktopFiles().Where(f => !IsPinned(f.Path)), _windows.Now(), days, _windows.FolderOf,
            path => kinds.GetValueOrDefault(path) is { } kind ? own.GetValueOrDefault(kind.Category) : null));
    }

    /// <summary>Moves files to their folders and returns how many went. It never replaces a file.</summary>
    public async Task<int> MoveFilesAsync(IReadOnlyCollection<LooseFile> files)
    {
        var move = new FileMove { At = _windows.Now() };
        var problem = await Task.Run(() => MoveAll(files.Select(f => new MovedFile(f.Path, Path.Combine(f.Folder, f.Name))), move.Files));
        if (move.Files.Count > 0)
        {
            Data.Moved.Add(move);
            if (Data.Moved.Count > MaxMoves) Data.Moved.RemoveAt(0);
            Save();
        }
        await RefreshAsync();
        Said?.Invoke($"Moved {Count(move.Files.Count)}{(problem is null ? "" : $", but: {problem}")}", problem is not null);
        return move.Files.Count;
    }

    /// <summary>Puts the files that were moved last back on the desktop.</summary>
    public async Task<int> MoveFilesBackAsync()
    {
        if (Data.Moved.Count == 0) return 0;
        var move = Data.Moved[^1];
        var back = new List<MovedFile>();
        var there = move.Files.Where(f => File.Exists(f.To)).ToList();
        var problem = await Task.Run(() => MoveAll(there.Select(f => new MovedFile(f.To, f.From)), back));
        // What couldn't be moved now can be tried again.
        move.Files.RemoveAll(f => !there.Contains(f) || back.Any(b => b.From == f.To));
        var gone = move.Files.Count == 0 && back.Count == 0;
        if (move.Files.Count == 0) Data.Moved.Remove(move);
        Save();
        await RefreshAsync();
        Said?.Invoke(gone ? "Those files are no longer where they were moved to" : $"Put {Count(back.Count)} back{(problem is null ? "" : $", but: {problem}")}", gone || problem is not null);
        return back.Count;
    }

    static string Count(int files) => files == 1 ? "1 file" : $"{files} files";

    /// <summary>Moves files one by one and adds those that went to a list. Returns what went wrong, if anything did.</summary>
    static string? MoveAll(IEnumerable<MovedFile> files, List<MovedFile> done)
    {
        string? problem = null;
        foreach (var file in files)
            try
            {
                var folder = Path.GetDirectoryName(file.To)!;
                Directory.CreateDirectory(folder);
                var to = LooseFiles.FreePath(folder, Path.GetFileName(file.To), p => File.Exists(p) || Directory.Exists(p));
                File.Move(file.From, to);
                done.Add(new(file.From, to));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { problem = e.Message; }
        return problem;
    }
}
