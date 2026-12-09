using System.Net;
using OrgBot.Overlay.Client;

namespace OrgBot.Overlay.Tests;

public sealed class UpdaterTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("overlay-update-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    private static string Release(string tag, bool prerelease = false, string asset = Updater.AssetName, long size = 0) => $$"""
        {"tag_name":"{{tag}}","draft":false,"prerelease":{{(prerelease ? "true" : "false")}},"body":"Fixes",
         "assets":[{"name":"OrgBotOverlay-win-x64.zip","browser_download_url":"https://github.com/x/y/releases/download/{{tag}}/OrgBotOverlay-win-x64.zip","size":1},
                   {"name":"{{asset}}","browser_download_url":"https://github.com/x/y/releases/download/{{tag}}/{{asset}}","size":{{size}}}]}
        """;

    [Fact]
    public void Newer_releases_with_the_exe_are_updates()
    {
        var update = Updater.Parse(Release("v1.2.0"), new Version(1, 0, 0));
        Assert.NotNull(update);
        Assert.Equal(new Version(1, 2, 0), update.Version);
        Assert.EndsWith("/v1.2.0/OrgBotOverlay.exe", update.Download.AbsoluteUri);
        Assert.Equal("Fixes", update.Notes);
    }

    [Theory]
    [InlineData("v1.0.0", false, Updater.AssetName)] // the same version
    [InlineData("v0.9.5", false, Updater.AssetName)] // older
    [InlineData("v2.0.0", true, Updater.AssetName)]  // a pre-release
    [InlineData("v2.0.0", false, "Something.exe")]   // no overlay exe in it
    [InlineData("latest", false, Updater.AssetName)] // not a version
    public void Everything_else_is_not(string tag, bool prerelease, string asset) =>
        Assert.Null(Updater.Parse(Release(tag, prerelease, asset), new Version(1, 0, 0)));

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"message":"Not Found"}""")]
    public void Garbage_is_not_an_update(string json) => Assert.Null(Updater.Parse(json, new Version(1, 0, 0)));

    private sealed class Serve(byte[] body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(body) });
    }

    private static byte[] FakeExe(int size)
    {
        var bytes = new byte[size];
        bytes[0] = (byte)'M';
        bytes[1] = (byte)'Z';
        bytes[^1] = 42;
        return bytes;
    }

    [Fact]
    public async Task A_new_version_takes_the_exes_place_and_the_old_one_is_cleaned_up_next_start()
    {
        var exe = Path.Combine(_folder, Updater.AssetName);
        await File.WriteAllTextAsync(exe, "old version");
        var download = FakeExe((int)Updater.MinimumSize + 10);
        var updater = new Updater(new HttpClient(new Serve(download)), new Uri("https://example.com/feed"), new Version(1, 0, 0), exe);

        await updater.InstallAsync(new UpdateInfo(new Version(1, 1, 0), new Uri("https://example.com/OrgBotOverlay.exe"), download.Length, ""));

        Assert.Equal(download, await File.ReadAllBytesAsync(exe));
        Assert.Equal("old version", await File.ReadAllTextAsync(exe + ".old"));
        Assert.False(File.Exists(exe + ".new"));

        Updater.CleanUp(exe);
        Assert.False(File.Exists(exe + ".old"));
        Assert.True(File.Exists(exe));
    }

    [Fact]
    public async Task A_newer_release_replaces_an_update_still_waiting_for_a_restart()
    {
        var exe = Path.Combine(_folder, Updater.AssetName);
        await File.WriteAllTextAsync(exe, "running version");
        var first = FakeExe((int)Updater.MinimumSize + 10);
        await new Updater(new HttpClient(new Serve(first)), new Uri("https://example.com/feed"), new Version(1, 0, 0), exe)
            .InstallAsync(new UpdateInfo(new Version(1, 1, 0), new Uri("https://example.com/OrgBotOverlay.exe"), first.Length, ""));

        var second = FakeExe((int)Updater.MinimumSize + 20);
        await new Updater(new HttpClient(new Serve(second)), new Uri("https://example.com/feed"), new Version(1, 0, 0), exe)
            .InstallAsync(new UpdateInfo(new Version(1, 2, 0), new Uri("https://example.com/OrgBotOverlay.exe"), second.Length, ""), replaceStaged: true);

        Assert.Equal(second, await File.ReadAllBytesAsync(exe));                       // the restart runs the newest
        Assert.Equal("running version", await File.ReadAllTextAsync(exe + ".old")); // the running one is left alone
        Assert.False(File.Exists(exe + ".new"));
    }

    [Theory]
    [InlineData(1000, true)]  // far too small: an error page, not the app
    [InlineData(0, false)]    // big enough, but not a Windows program
    public async Task A_broken_download_changes_nothing(int size, bool looksLikeExe)
    {
        var exe = Path.Combine(_folder, Updater.AssetName);
        await File.WriteAllTextAsync(exe, "old version");
        var body = looksLikeExe ? FakeExe(size) : new byte[(int)Updater.MinimumSize + 10];
        var updater = new Updater(new HttpClient(new Serve(body)), new Uri("https://example.com/feed"), new Version(1, 0, 0), exe);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            updater.InstallAsync(new UpdateInfo(new Version(1, 1, 0), new Uri("https://example.com/OrgBotOverlay.exe"), 0, "")));

        Assert.Equal("old version", await File.ReadAllTextAsync(exe));
        Assert.False(File.Exists(exe + ".old"));
        Assert.False(File.Exists(exe + ".new"));
    }

    [Fact]
    public async Task No_feed_or_a_private_one_just_means_no_update_for_now()
    {
        var updater = new Updater(new HttpClient(new Serve([], HttpStatusCode.NotFound)), new Uri("https://example.com/feed"),
            new Version(1, 0, 0), Path.Combine(_folder, Updater.AssetName));
        Assert.Null(await updater.CheckAsync());
    }

    /// <summary>The API refuses (rate limit); the release page redirects to the newest tag.</summary>
    private sealed class RateLimited(string? tag) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.Host == "api.github.com")
            {
                var refused = new HttpResponseMessage(HttpStatusCode.Forbidden) { RequestMessage = request };
                refused.Headers.Add("x-ratelimit-remaining", "0");
                return Task.FromResult(refused);
            }

            Assert.Equal("https://github.com/o/r/releases/latest", request.RequestUri.AbsoluteUri);
            var answer = new HttpResponseMessage(tag is null ? HttpStatusCode.OK : HttpStatusCode.Found) { RequestMessage = request };
            if (tag is not null)
            {
                answer.Headers.Location = new Uri($"https://github.com/o/r/releases/tag/{tag}");
            }

            return Task.FromResult(answer);
        }
    }

    private static readonly Uri ApiFeed = new("https://api.github.com/repos/o/r/releases/latest");

    [Fact]
    public async Task Rate_limited_api_falls_back_to_the_release_page()
    {
        var updater = new Updater(new HttpClient(new RateLimited("v1.3.10")), ApiFeed, new Version(1, 3, 9), Path.Combine(_folder, Updater.AssetName));
        var update = await updater.CheckAsync();
        Assert.NotNull(update);
        Assert.Equal(new Version(1, 3, 10), update.Version);
        Assert.Equal("https://github.com/o/r/releases/download/v1.3.10/OrgBotOverlay.exe", update.Download.AbsoluteUri);
    }

    [Theory]
    [InlineData("v1.3.9")]
    [InlineData("v1.2.0")]
    [InlineData(null)]
    public async Task Release_page_with_nothing_newer_is_no_update(string? tag)
    {
        var updater = new Updater(new HttpClient(new RateLimited(tag)), ApiFeed, new Version(1, 3, 9), Path.Combine(_folder, Updater.AssetName));
        Assert.Null(await updater.CheckAsync());
    }

    [Fact]
    public void Release_page_comes_from_the_api_feed()
    {
        Assert.Equal("https://github.com/sielski666/StarCitizen-Overlay/releases/latest", Updater.ReleasePage(new Uri(Updater.DefaultFeed))!.AbsoluteUri);
        Assert.Null(Updater.ReleasePage(new Uri("https://example.com/feed")));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task GitHub_refusing_is_an_error_not_up_to_date(HttpStatusCode status)
    {
        var updater = new Updater(new HttpClient(new Serve([], status)), new Uri("https://example.com/feed"),
            new Version(1, 0, 0), Path.Combine(_folder, Updater.AssetName));
        var e = await Assert.ThrowsAsync<HttpRequestException>(() => updater.CheckAsync());
        Assert.Equal(status, e.StatusCode);
        Assert.Contains(((int)status).ToString(), e.Message);
    }

    [Fact]
    public void Updates_are_on_by_default_from_the_overlays_releases()
    {
        var settings = new OverlaySettings();
        Assert.True(settings.AutoUpdate);
        Assert.Equal(Updater.DefaultFeed, settings.UpdateFeed);
    }
}
