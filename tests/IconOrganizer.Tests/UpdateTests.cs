using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using IconOrganizer.UI;
using static IconOrganizer.Tests.TestData;

namespace IconOrganizer.Tests;

public sealed class UpdateTests : IDisposable
{
    readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "jaio-" + Guid.NewGuid().ToString("N"))).FullName;
    const string From = "https://github.com/The1Azreen/Just-Another-Icon-Organizer/releases/download/v1.3.0/", Setup = "JustAnotherIconOrganizer-1.3.0-setup.exe", Portable = "JustAnotherIconOrganizer-1.3.0-portable.exe", Sums = "SHA256SUMS.txt";
    static readonly byte[] App = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("a new version ", 50_000)));

    public void Dispose() => Remove(_folder);

    static Release Release(params string[] files)
    {
        var assets = string.Join(",", files.Select(f => $$"""{"name":"{{f[(f.LastIndexOf('/') + 1)..]}}","browser_download_url":"{{(f.Contains('/') ? f : From + f)}}"}"""));
        return Updates.Newer($$"""{"tag_name":"v1.3.0","assets":[{{assets}}]}""", new(1, 2, 0))!;
    }

    sealed class Web(Func<string, HttpContent?> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop) =>
            Task.FromResult(answer(request.RequestUri!.ToString()) is { } content ? new HttpResponseMessage(HttpStatusCode.OK) { Content = content } : new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    static Web Serving(string? sums = null, byte[]? app = null)
    {
        sums ??= $"{new string('0', 64)}  {Portable}\r\n{Convert.ToHexString(SHA256.HashData(App)).ToLower()}  {Setup}\r\n";
        return new(url => url == From + Sums ? new StringContent(sums) : url == From + Setup ? new ByteArrayContent(app ?? App) : null);
    }

    [Fact]
    public void Each_kind_of_copy_gets_its_own_file()
    {
        var release = Release(Setup, Portable, Sums);
        Assert.Equal(Setup, Updates.FileFor(release, Copy.Installed));
        Assert.Equal(Portable, Updates.FileFor(release, Copy.Portable));
        Assert.Null(Updates.FileFor(release, Copy.Other));
        Assert.Null(Updates.FileFor(Release(Setup), Copy.Installed));  // without checksums
        Assert.Null(Updates.FileFor(Release("https://example.com/" + Setup, Sums), Copy.Installed));  // from elsewhere
    }

    [Fact]
    public void The_installer_leaves_a_mark()
    {
        var exe = Path.Combine(_folder, "app.exe");
        Assert.Equal(Copy.Portable, Updates.KindOf(exe, singleFile: true));
        Assert.Equal(Copy.Other, Updates.KindOf(exe, singleFile: false));
        File.WriteAllText(Path.Combine(_folder, "unins000.exe"), "");
        Assert.Equal(Copy.Installed, Updates.KindOf(exe, singleFile: false));
    }

    [Fact]
    public async Task A_good_download_is_kept()
    {
        var file = await Updates.DownloadAsync(Release(Setup, Sums), Setup, _folder, null, Serving());
        Assert.Equal(App, File.ReadAllBytes(file));
    }

    [Theory]
    [InlineData("damaged")]
    [InlineData("unlisted")]
    [InlineData("gone")]
    public async Task A_bad_download_is_not(string how)
    {
        var web = how switch { "damaged" => Serving(app: [1, 2, 3]), "unlisted" => Serving(sums: "abc  other.exe"), _ => new Web(url => url.EndsWith(Sums) ? new StringContent($"00  {Setup}") : null) };
        await Assert.ThrowsAnyAsync<Exception>(() => Updates.DownloadAsync(Release(Setup, Sums), Setup, _folder, null, web));
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public async Task The_new_file_takes_the_place_of_the_old_one_once_it_is_free()
    {
        string old = Path.Combine(_folder, "app.exe"), next = Path.Combine(_folder, "new.exe");
        File.WriteAllText(old, "old");
        File.WriteAllText(next, "new");
        var busy = new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.Read);
        var work = Task.Run(() => Updates.TakePlace(next, old));
        await Task.Delay(400);
        Assert.False(work.IsCompleted);
        busy.Dispose();
        await work;
        Assert.Equal("new", File.ReadAllText(old));
        Assert.Equal(2, Directory.GetFiles(_folder).Length);
    }

    [Fact]
    public void The_guide_is_for_new_people_only()
    {
        Assert.True(new Store(_folder).Load().ShowGuide);
        new Store(_folder).Save(new AppData());
        Assert.False(new Store(_folder).Load().ShowGuide);
    }
}
