using System.Security.Cryptography;
using System.Text;

namespace IconOrganizer.Core;

/// <summary>Wallpapers that belong to a preset.</summary>
public sealed partial class Controller
{
    string WallpaperFolder => Path.Combine(Folder, "wallpapers");

    /// <summary>The wallpaper of every screen now. Files that Windows replaces or cleans up are copied.</summary>
    Task<Dictionary<string, string>> CurrentWallpaperAsync() => _shell.Run(() =>
    {
        var temporary = new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData }
            .Select(f => Environment.GetFolderPath(f) + "\\").ToList();
        var result = new Dictionary<string, string>();
        foreach (var (screen, file) in _windows.ReadWallpaper())
            result[screen] = !file.StartsWith(WallpaperFolder, StringComparison.OrdinalIgnoreCase)
                && temporary.Any(t => file.StartsWith(t, StringComparison.OrdinalIgnoreCase)) ? Copy(file) : file;
        return result;
    });

    string Copy(string file)
    {
        try
        {
            var mark = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(file + File.GetLastWriteTimeUtc(file).Ticks)))[..16];
            var extension = Path.GetExtension(file);
            var copy = Path.Combine(WallpaperFolder, mark + (extension.Length == 0 ? ".jpg" : extension));
            Directory.CreateDirectory(WallpaperFolder);
            if (!File.Exists(copy)) File.Copy(file, copy);
            return copy;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return file; }
    }

    async Task<bool> SetWallpaperAsync(Dictionary<string, string> wanted)
    {
        var screens = Setup.Screens.Select(s => s.Id).ToList();
        try
        {
            return await _shell.Run(() =>
            {
                var now = _windows.ReadWallpaper();
                var files = new Dictionary<string, string>();
                foreach (var id in screens)
                {
                    var file = wanted.GetValueOrDefault(id) ?? wanted.GetValueOrDefault("") ?? wanted.Values.FirstOrDefault();
                    if (file is null) continue;
                    if (!File.Exists(file)) return false;
                    if (now.GetValueOrDefault(id) != file) files[id] = file;
                }
                if (files.Count > 0) _windows.SetWallpaper(files);
                return true;
            });
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.WriteLine(e);
            return false;
        }
    }

    /// <summary>Ties a wallpaper to a preset: one picture for every screen, or the current ones when there is no file.</summary>
    public async Task KeepWallpaperAsync(Preset preset, string? file)
    {
        try
        {
            preset.Layout = preset.Layout with { Wallpaper = file is null ? await CurrentWallpaperAsync() : new() { [""] = file } };
            if (preset.Layout.Wallpaper!.Count == 0) DropWallpaper(preset);
            Save();
            Said?.Invoke(preset.Layout.Wallpaper is null ? "There is no picture on the desktop to keep" : $"\"{preset.Name}\" brings its wallpaper along now", preset.Layout.Wallpaper is null);
        }
        catch (Exception e) { Fail("Couldn't read the wallpaper", e); }
        Changed?.Invoke();
    }

    public void DropWallpaper(Preset preset)
    {
        preset.Layout = preset.Layout with { Wallpaper = null };
        DropUnusedWallpapers();
        Save();
        Changed?.Invoke();
    }

    /// <summary>Deletes copies that no preset or undo step needs.</summary>
    void DropUnusedWallpapers()
    {
        if (!Directory.Exists(WallpaperFolder)) return;
        var kept = Data.Presets.Select(p => p.Layout).Concat(Data.Undo).Concat(_toPutBack.Select(p => p.Before))
            .SelectMany(l => l.Wallpaper?.Values.AsEnumerable() ?? []).ToList();
        _ = _shell.Run(() =>
        {
            var used = kept.Concat(_windows.ReadWallpaper().Values).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var file in Directory.GetFiles(WallpaperFolder).Where(f => !used.Contains(f)))
                try { File.Delete(file); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }  // the next time then
            return true;
        });
    }
}
