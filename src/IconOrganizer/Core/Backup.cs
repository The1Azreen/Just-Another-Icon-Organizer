using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace IconOrganizer.Core;

/// <summary>Everything the app knows in one zip file: its data, and the pictures that presets bring along.</summary>
public static class Backup
{
    const string Kind = "just-another-icon-organizer-backup", About = "backup.json", DataFile = "data.json";
    const int Version = 1;
    static readonly string[] Pictures = [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp", ".tif", ".tiff", ".heic", ".jxr"];

    /// <param name="Pictures">The files in the zip by the path they had on the PC.</param>
    sealed record Info(string Kind, int Version, DateTime Made, Dictionary<string, string>? Pictures);

    public sealed record Content(AppData Data, DateTime Made);

    public static void Write(string file, AppData data, DateTime now, bool pictures)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        var temp = file + ".tmp";
        try
        {
            File.Delete(temp);
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                var packed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (pictures)
                    foreach (var path in data.Presets.SelectMany(p => p.Layout.Wallpaper?.Values.AsEnumerable() ?? []).Distinct(StringComparer.OrdinalIgnoreCase).Where(IsPicture).Where(File.Exists))
                    {
                        var name = "pictures/" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant())))[..16] + Path.GetExtension(path).ToLowerInvariant();
                        zip.CreateEntryFromFile(path, name, CompressionLevel.NoCompression);
                        packed[path] = name;
                    }
                Add(zip, About, JsonSerializer.Serialize(new Info(Kind, Version, now, packed), Store.Json));
                Add(zip, DataFile, JsonSerializer.Serialize(data, Store.Json));
            }
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }

    static bool IsPicture(string path) => Pictures.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    static void Add(ZipArchive zip, string name, string text)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open());
        writer.Write(text);
    }

    /// <summary>
    /// Reads a backup. Pictures that are no longer where they were are put in <paramref name="pictureFolder"/>; null leaves them in the file.
    /// Throws <see cref="InvalidDataException"/> for any other file.
    /// </summary>
    public static Content Read(string file, string? pictureFolder = null)
    {
        ZipArchive zip;
        try { zip = ZipFile.OpenRead(file); }
        catch (InvalidDataException) { throw new InvalidDataException("That isn't a backup from this app"); }
        using (zip)
        try
        {
            T? Get<T>(string name) where T : class
            {
                using var stream = zip.GetEntry(name)?.Open();
                return stream is null ? null : JsonSerializer.Deserialize<T>(stream, Store.Json);
            }
            var info = Get<Info>(About);
            if (info?.Kind != Kind) throw new InvalidDataException("That isn't a backup from this app");
            if (info.Version > Version) throw new InvalidDataException("That backup is from a newer version of this app. Update the app first");
            var data = Get<AppData>(DataFile) ?? throw new InvalidDataException("The backup is damaged");
            Store.Normalize(data);
            if (pictureFolder is not null) Unpack(zip, data, info.Pictures ?? [], pictureFolder);
            return new(data, info.Made);
        }
        catch (Exception e) when (e is JsonException or NullReferenceException or ArgumentNullException) { throw new InvalidDataException("The backup is damaged"); }
    }

    static void Unpack(ZipArchive zip, AppData data, Dictionary<string, string> packed, string folder)
    {
        packed = new(packed, StringComparer.OrdinalIgnoreCase);
        var moved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, name) in packed)
        {
            // Only the name counts, so a file can't ask to be written anywhere else.
            if (File.Exists(path) || !IsPicture(name) || zip.GetEntry(name) is not { } entry) continue;
            var to = Path.Combine(folder, Path.GetFileName(name));
            Directory.CreateDirectory(folder);
            if (!File.Exists(to)) entry.ExtractToFile(to);
            moved[path] = to;
        }
        foreach (var preset in data.Presets.Where(p => p.Layout.Wallpaper is not null))
            preset.Layout = preset.Layout with { Wallpaper = preset.Layout.Wallpaper!.ToDictionary(w => w.Key, w => moved.GetValueOrDefault(w.Value, w.Value)) };
    }
}

public sealed partial class Controller
{
    const int WeeklyCopies = 5, CopiesBeforeRestoring = 3;
    DateTime _checkCopyAt;

    public string BackupFolder => Path.Combine(Folder, "backups");

    /// <summary>Saves everything to one file.</summary>
    public void BackUp(string file)
    {
        lock (Data.Rolled) Backup.Write(file, Data, _windows.Now(), pictures: true);
    }

    /// <summary>
    /// Replaces everything with what is in a backup. The data of now is kept in the backup folder first. Icons only move when
    /// <paramref name="moveIcons"/> is on: then they go where they were when the backup was made.
    /// </summary>
    public async Task RestoreAsync(string file, bool moveIcons)
    {
        var from = Backup.Read(file, WallpaperFolder).Data;
        KeepCopy("before-restoring", "yyyy-MM-dd-HHmmss", CopiesBeforeRestoring, pictures: true);

        // Nothing may be hidden in ways that the other data doesn't know about.
        await UnrollAsync();
        if (Data.Rolled.Parked) throw new InvalidOperationException("Couldn't bring back the hidden icons first. Try again in a moment");
        ShowHiddenIcons();

        await _oneChange.WaitAsync();
        Layout? layout;
        try
        {
            layout = from.SetupByKey(Setup.Key)?.Last ?? from.SetupByKey(from.ActiveSetupKey)?.Last;
            // These belong to the desktop as it is now.
            (from.Rolled, from.Page, from.IconsHidden, from.ActiveSetupKey, from.Moved, from.Undo) = (new(), null, false, Data.ActiveSetupKey, Data.Moved, []);
            foreach (var property in typeof(AppData).GetProperties().Where(p => p.CanWrite)) property.SetValue(Data, property.GetValue(from));
            Data.ShowGuide = false;
            _toPutBack.Clear();
            _movedAreas.Clear();
            Remember(Setup);
            Reclassify();
            Save();
        }
        finally { _oneChange.Release(); }
        Changed?.Invoke();
        if (!moveIcons || layout is null) { Said?.Invoke("Restored your backup", false); return; }
        await ApplyByHandAsync(() => PlanLayout(layout), "Restored your backup and your icons");
    }

    /// <summary>Keeps a copy of the data once a week. Pictures aren't in it, because they are still on this PC.</summary>
    void KeepWeeklyCopy(DateTime now)
    {
        if (!Data.WeeklyBackup || now < _checkCopyAt) return;
        _checkCopyAt = now.AddHours(1);
        try
        {
            if (Copies("weekly").FirstOrDefault() is { } last && DateTime.TryParseExact(Path.GetFileNameWithoutExtension(last)["weekly-".Length..], "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var made) && made <= now && now - made < TimeSpan.FromDays(7)) return;
            KeepCopy("weekly", "yyyy-MM-dd", WeeklyCopies, pictures: false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.WriteLine($"Couldn't keep a copy: {e.Message}"); }
    }

    /// <summary>The newest first.</summary>
    List<string> Copies(string kind) => !Directory.Exists(BackupFolder) ? []
        : Directory.GetFiles(BackupFolder, kind + "-*.zip").OrderByDescending(f => f, StringComparer.Ordinal).ToList();

    void KeepCopy(string kind, string date, int keep, bool pictures)
    {
        var file = Path.Combine(BackupFolder, $"{kind}-{_windows.Now().ToString(date, System.Globalization.CultureInfo.InvariantCulture)}.zip");
        lock (Data.Rolled) Backup.Write(file, Data, _windows.Now(), pictures);
        foreach (var old in Copies(kind).Skip(keep)) File.Delete(old);
    }
}
