using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace OrgBot.Overlay.Client;

/// <summary>A newer overlay on the update feed.</summary>
public sealed record UpdateInfo(Version Version, Uri Download, long Size, string Notes);

/// <summary>
/// Keeps the overlay up to date without an installer. New versions are GitHub Releases (made by the repository's
/// release workflow): the overlay asks the feed for the latest one, downloads its <c>OrgBotOverlay.exe</c> next to
/// itself, and swaps the files (Windows lets a running exe be renamed). The new version runs from the next start;
/// <see cref="CleanUp"/> then removes the old file.
/// </summary>
public sealed class Updater(HttpClient http, Uri feed, Version current, string exePath)
{
    public const string DefaultFeed = "https://api.github.com/repos/sielski666/StarCitizen-Overlay/releases/latest";
    public const string AssetName = "OrgBotOverlay.exe";

    /// <summary>The smallest believable overlay exe; anything smaller is an error page, not the app.</summary>
    public const long MinimumSize = 5_000_000;

    public Version Current { get; } = current;

    /// <summary>The running overlay's version (set by the release build from the tag, e.g. v1.2.0 → 1.2.0).</summary>
    public static Version RunningVersion
    {
        get
        {
            var v = Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
        }
    }

    /// <summary>The newest release on the feed, if it's newer than this overlay and has the exe; otherwise null.</summary>
    /// <remarks>
    /// GitHub's API allows 60 requests an hour per internet address, and a VPN or a shared connection can use that up
    /// for everyone on it. When the API refuses, the release page (github.com/…/releases/latest, which redirects to the
    /// newest tag and has no such limit) is asked instead.
    /// </remarks>
    public async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, feed);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("OrgBotOverlay", Current.ToString()));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null; // no releases yet
        }

        if (response.IsSuccessStatusCode)
        {
            return Parse(await response.Content.ReadAsStringAsync(ct), Current);
        }

        var limited = response.Headers.TryGetValues("x-ratelimit-remaining", out var left) && left.FirstOrDefault() == "0";
        if (ReleasePage(feed) is { } page)
        {
            try
            {
                return await CheckReleasePageAsync(page, ct);
            }
            catch (HttpRequestException)
            {
                // fall through: report what the API said
            }
        }

        // GitHub busy, its hourly limit reached, or something in between blocking it. Said out loud on a manual check
        // rather than passed off as "up to date".
        throw new HttpRequestException(limited
            ? "GitHub's hourly limit for your internet address is used up"
            : $"GitHub answered {(int)response.StatusCode} {response.ReasonPhrase}".TrimEnd(),
            null, response.StatusCode);
    }

    /// <summary>api.github.com/repos/{owner}/{repo}/releases/latest → github.com/{owner}/{repo}/releases/latest.</summary>
    public static Uri? ReleasePage(Uri feed)
    {
        var parts = feed.AbsolutePath.Trim('/').Split('/');
        return feed.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase) && parts is ["repos", var owner, var repo, "releases", "latest"]
            ? new Uri($"https://github.com/{owner}/{repo}/releases/latest")
            : null;
    }

    private async Task<UpdateInfo?> CheckReleasePageAsync(Uri page, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, page);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("OrgBotOverlay", Current.ToString()));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        // Followed redirect (the usual HttpClient) → the final address; not followed → the Location header.
        var landed = (int)response.StatusCode is >= 300 and < 400 ? response.Headers.Location : response.RequestMessage?.RequestUri;
        if (landed is not null && !landed.IsAbsoluteUri)
        {
            landed = new Uri(page, landed);
        }

        var tag = landed?.AbsolutePath.Split('/') is [.., "tag", var t] ? Uri.UnescapeDataString(t) : null;
        if (tag is null)
        {
            response.EnsureSuccessStatusCode();
            return null; // no releases yet: the page doesn't move to a tag
        }

        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version) || Normalise(version) <= Normalise(Current))
        {
            return null;
        }

        var root = page.AbsoluteUri[..page.AbsoluteUri.LastIndexOf("/latest", StringComparison.Ordinal)];
        return new UpdateInfo(Normalise(version), new Uri($"{root}/download/{Uri.EscapeDataString(tag)}/{AssetName}"), 0, "");
    }

    /// <summary>Reads a GitHub "latest release" answer. Drafts, pre-releases and older versions are ignored.</summary>
    public static UpdateInfo? Parse(string json, Version current)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                (root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) ||
                (root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True) ||
                !root.TryGetProperty("tag_name", out var tag) || tag.GetString() is not { } tagName ||
                !Version.TryParse(tagName.TrimStart('v', 'V'), out var version) ||
                Normalise(version) <= Normalise(current) ||
                !root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (var asset in assets.EnumerateArray())
            {
                if (asset.TryGetProperty("name", out var name) &&
                    string.Equals(name.GetString(), AssetName, StringComparison.OrdinalIgnoreCase) &&
                    asset.TryGetProperty("browser_download_url", out var url) &&
                    Uri.TryCreate(url.GetString(), UriKind.Absolute, out var download) && download.Scheme == Uri.UriSchemeHttps)
                {
                    var size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0;
                    var notes = root.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "";
                    return new UpdateInfo(Normalise(version), download, size, notes);
                }
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    /// <summary>
    /// Downloads the new exe and puts it in place of this one (this one is kept as <c>.old</c> until the next start).
    /// Nothing changes unless the whole download arrived and looks like a Windows program.
    /// </summary>
    /// <remarks>
    /// With <paramref name="replaceStaged"/>, an update downloaded earlier is waiting for a restart: the running exe is
    /// already <c>.old</c>, so the waiting one is simply swapped for the newer download.
    /// </remarks>
    public async Task InstallAsync(UpdateInfo update, CancellationToken ct = default, bool replaceStaged = false)
    {
        var folder = Path.GetDirectoryName(exePath) ?? throw new InvalidOperationException("Can't tell where the overlay is.");
        var incoming = exePath + ".new";
        try
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, update.Download))
            {
                request.Headers.UserAgent.Add(new ProductInfoHeaderValue("OrgBotOverlay", Current.ToString()));
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
                response.EnsureSuccessStatusCode();
                await using var from = await response.Content.ReadAsStreamAsync(ct);
                await using var to = new FileStream(incoming, FileMode.Create, FileAccess.Write, FileShare.None);
                await from.CopyToAsync(to, ct);
            }

            var length = new FileInfo(incoming).Length;
            if (length < MinimumSize || (update.Size > 0 && length != update.Size) || !StartsWithMz(incoming))
            {
                throw new InvalidDataException("The download didn't arrive whole. It will be tried again later.");
            }

            if (replaceStaged && File.Exists(exePath + ".old"))
            {
                File.Move(incoming, exePath, overwrite: true); // the waiting update isn't running: just replace it
                return;
            }

            var old = exePath + ".old";
            File.Delete(old);
            File.Move(exePath, old);       // a running exe can be renamed...
            try
            {
                File.Move(incoming, exePath); // ...so the new one can take its name
            }
            catch
            {
                File.Move(old, exePath);   // put things back as they were
                throw;
            }
        }
        catch (UnauthorizedAccessException)
        {
            throw new UnauthorizedAccessException(
                $"The overlay can't update itself in {folder}. Move OrgBotOverlay.exe to a folder of your own (for example C:\\OrgBotOverlay).");
        }
        finally
        {
            try { File.Delete(incoming); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Removes what an earlier update left behind (the previous version, a half-finished download).</summary>
    public static void CleanUp(string exePath)
    {
        foreach (var leftover in new[] { exePath + ".old", exePath + ".new" })
        {
            try { File.Delete(leftover); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static Version Normalise(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    private static bool StartsWithMz(string path)
    {
        using var file = File.OpenRead(path);
        return file.ReadByte() == 'M' && file.ReadByte() == 'Z';
    }
}
