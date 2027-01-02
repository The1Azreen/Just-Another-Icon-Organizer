using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace IconOrganizer.UI;

/// <summary>A newer version of the app and the page to get it from.</summary>
/// <param name="Files">The addresses of its files by name.</param>
public sealed record Release(Version Version, string Page, IReadOnlyDictionary<string, string> Files);

/// <summary>How this copy of the app was put on the PC.</summary>
public enum Copy { Installed, Portable, Other }

/// <summary>Asks GitHub for the latest release and installs it. Nothing about the user is sent.</summary>
static class Updates
{
    const string Repository = "The1Azreen/Just-Another-Icon-Organizer";
    const string Pages = $"https://github.com/{Repository}/releases/", Sums = "SHA256SUMS.txt";
    const long MostBytes = 500_000_000;

    public static Version Current { get; } = Three(Assembly.GetExecutingAssembly().GetName().Version ?? new());

    /// <summary>The latest release when it is newer than this copy. Null also when there is no answer, such as without internet.</summary>
    public static async Task<Release?> FindAsync()
    {
        try
        {
            using var web = Web(null);
            web.Timeout = TimeSpan.FromSeconds(15);
            return Newer(await web.GetStringAsync($"https://api.github.com/repos/{Repository}/releases/latest"), Current);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Trace.WriteLine($"Can't look for updates: {e.Message}");
            return null;
        }
    }

    static HttpClient Web(HttpMessageHandler? handler)
    {
        var web = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        web.DefaultRequestHeaders.UserAgent.ParseAdd("JustAnotherIconOrganizer");
        return web;
    }

    internal static Release? Newer(string json, Version current)
    {
        try
        {
            using var answer = JsonDocument.Parse(json);
            if (!Version.TryParse(answer.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v'), out var version) || Three(version) <= current) return null;
            // Only ever open this app's own page, and only get files from it.
            var page = answer.RootElement.TryGetProperty("html_url", out var url) ? url.GetString() : null;
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (answer.RootElement.TryGetProperty("assets", out var assets))
                foreach (var asset in assets.EnumerateArray())
                    if (asset.GetProperty("name").GetString() is { } name && asset.GetProperty("browser_download_url").GetString() is { } from
                        && from.StartsWith(Pages + "download/", StringComparison.OrdinalIgnoreCase)) files[name] = from;
            return new(Three(version), page?.StartsWith(Pages, StringComparison.OrdinalIgnoreCase) == true ? page : Pages + "latest", files);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    static Version Three(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    public static void Open(Release release) => Process.Start(new ProcessStartInfo(release.Page) { UseShellExecute = true })?.Dispose();

    // ---- Installing ----

    /// <summary>The installer leaves its uninstaller next to the app. A portable copy is a single file, and a build from the source is neither.</summary>
#pragma warning disable IL3000 // being empty in a single file is what this looks for
    public static Copy Kind { get; } = KindOf(Environment.ProcessPath, singleFile: typeof(Updates).Assembly.Location.Length == 0);
#pragma warning restore IL3000

    internal static Copy KindOf(string? exe, bool singleFile) => exe is null ? Copy.Other
        : File.Exists(Path.Combine(Path.GetDirectoryName(exe)!, "unins000.exe")) ? Copy.Installed : singleFile ? Copy.Portable : Copy.Other;

    internal static string? FileFor(Release release, Copy kind)
    {
        var name = $"JustAnotherIconOrganizer-{release.Version}-{(kind == Copy.Installed ? "setup" : "portable")}.exe";
        return kind != Copy.Other && release.Files.ContainsKey(name) && release.Files.ContainsKey(Sums) ? name : null;
    }

    static string Downloads => Path.Combine(Path.GetTempPath(), "JustAnotherIconOrganizer-update");

    /// <summary>Gets a file of a release and checks it against the list of checksums. Throws when anything is wrong with it.</summary>
    internal static async Task<string> DownloadAsync(Release release, string name, string folder, IProgress<double>? progress, HttpMessageHandler? handler = null)
    {
        using var web = Web(handler);
        web.Timeout = TimeSpan.FromSeconds(60);  // for an answer to start; the file itself may take longer
        var sums = await web.GetStringAsync(release.Files[Sums]);
        var wanted = sums.Split('\n').Select(l => l.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .FirstOrDefault(l => l.Length == 2 && l[1].TrimStart('*') == name)?[0] ?? throw new InvalidDataException("The release has no checksum for it");

        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name);
        try
        {
            using var answer = await web.GetAsync(release.Files[name], HttpCompletionOption.ResponseHeadersRead);
            answer.EnsureSuccessStatusCode();
            var size = answer.Content.Headers.ContentLength;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var from = await answer.Content.ReadAsStreamAsync())
            await using (var to = File.Create(file))
            {
                var buffer = new byte[128 * 1024];
                long done = 0;
                while (true)
                {
                    using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                    var read = await from.ReadAsync(buffer, patience.Token);
                    if (read == 0) break;
                    if ((done += read) > MostBytes) throw new InvalidDataException("The file is far too large");
                    hash.AppendData(buffer, 0, read);
                    await to.WriteAsync(buffer.AsMemory(0, read));
                    if (size > 0) progress?.Report((double)done / size.Value);
                }
            }
            if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(wanted, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The download is damaged");
            return file;
        }
        catch
        {
            try { File.Delete(file); } catch (IOException) { }
            throw;
        }
    }

    /// <summary>
    /// Downloads a release and starts what replaces this copy. True means that this copy must close now. An installer asks the app to close
    /// by itself, so then this only returns, with false, when that didn't happen.
    /// </summary>
    public static async Task<bool> InstallAsync(Release release, bool windowOpen, string? dataFolder, IProgress<double> progress)
    {
        var name = FileFor(release, Kind) ?? throw new InvalidOperationException("This copy can't update itself");
        if (Kind == Copy.Portable)
        {
            // Better to find out now than after the app has closed.
            File.WriteAllText(Environment.ProcessPath + ".new", "");
            File.Delete(Environment.ProcessPath + ".new");
        }
        ClearDownloads();
        var file = await Task.Run(() => DownloadAsync(release, name, Downloads, progress));
        progress.Report(1);
        if (Kind == Copy.Installed)
        {
            using var setup = Process.Start(file, ["/SP-", "/SILENT", "/NORESTART", $"/reopen={(windowOpen ? "window" : "tray")}"]);
            await setup.WaitForExitAsync();
            return false;
        }
        List<string> args = [ReplaceOption, Environment.ProcessPath!, Environment.ProcessId.ToString(), .. windowOpen ? Array.Empty<string>() : ["--tray"]];
        if (dataFolder is not null) args.AddRange(["--data", dataFolder]);
        Process.Start(file, args).Dispose();
        return true;
    }

    public const string ReplaceOption = "--replace";

    /// <summary>
    /// The new portable version runs this from the downloads: it waits until the old one has closed, takes its place and starts there.
    /// The old one can't be replaced while it runs, because it still reads parts of itself from its file.
    /// </summary>
    public static void Replace(string[] args)
    {
        var (old, rest) = (args[1], args[3..]);
        string? problem = null;
        try
        {
            if (int.TryParse(args[2], out var id)) WaitFor(id);
            TakePlace(Environment.ProcessPath!, old);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { problem = e.Message; }
        if (problem is not null)
            System.Windows.MessageBox.Show($"Couldn't update: {problem}\n\nThe version you had will open again.", "Just Another Icon Organizer", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        Process.Start(old, rest).Dispose();
    }

    static void WaitFor(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            if (!process.WaitForExit(TimeSpan.FromSeconds(30))) throw new InvalidOperationException("The old version didn't close");
        }
        catch (ArgumentException) { }  // closed already
    }

    /// <summary>Copies next to the old file first, so there is always a whole one.</summary>
    internal static void TakePlace(string file, string old)
    {
        var next = old + ".new";
        File.Copy(file, next, true);
        for (var attempt = 1; ; attempt++)
            try { File.Move(next, old, true); return; }
            // A virus scanner can hold on to the old file for a moment after it closed.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (attempt < 20) { Thread.Sleep(250); continue; }
                File.Delete(next);
                throw;
            }
    }

    /// <summary>Removes what an update left behind.</summary>
    public static void ClearDownloads()
    {
        try { if (Directory.Exists(Downloads)) Directory.Delete(Downloads, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Trace.WriteLine($"Can't remove the update: {e.Message}"); }  // the next time then
    }
}
