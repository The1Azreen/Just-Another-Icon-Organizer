using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace IconOrganizer.UI;

/// <summary>A newer version of the app and the page to get it from.</summary>
public sealed record Release(Version Version, string Page);

/// <summary>Asks GitHub for the latest release. Nothing about the user is sent.</summary>
static class Updates
{
    const string Repository = "The1Azreen/Just-Another-Icon-Organizer";
    const string Pages = $"https://github.com/{Repository}/releases/";

    public static Version Current { get; } = Three(Assembly.GetExecutingAssembly().GetName().Version ?? new());

    /// <summary>The latest release when it is newer than this copy. Null also when there is no answer, such as without internet.</summary>
    public static async Task<Release?> FindAsync()
    {
        try
        {
            using var web = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            web.DefaultRequestHeaders.UserAgent.ParseAdd("JustAnotherIconOrganizer");
            return Newer(await web.GetStringAsync($"https://api.github.com/repos/{Repository}/releases/latest"), Current);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Trace.WriteLine($"Can't look for updates: {e.Message}");
            return null;
        }
    }

    internal static Release? Newer(string json, Version current)
    {
        try
        {
            using var answer = JsonDocument.Parse(json);
            if (!Version.TryParse(answer.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v'), out var version) || Three(version) <= current) return null;
            // Only ever open this app's own page.
            var page = answer.RootElement.TryGetProperty("html_url", out var url) ? url.GetString() : null;
            return new(Three(version), page?.StartsWith(Pages, StringComparison.OrdinalIgnoreCase) == true ? page : Pages + "latest");
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    static Version Three(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    public static void Open(Release release) => Process.Start(new ProcessStartInfo(release.Page) { UseShellExecute = true })?.Dispose();
}
