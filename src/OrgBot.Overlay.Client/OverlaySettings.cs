using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OrgBot.Overlay.Client;

/// <summary>Saved between runs in the member's profile folder. The sign-in token is encrypted for this Windows user.</summary>
public sealed class OverlaySettings
{
    public string ServerUrl { get; set; } = "";

    /// <summary>Encrypted with DPAPI on Windows (base64). Use <see cref="Token"/>.</summary>
    public string? SavedToken { get; set; }

    public double Opacity { get; set; } = 0.92;

    public double Left { get; set; } = 40;

    public double Top { get; set; } = 120;

    public double Width { get; set; } = MinWidth;

    public double Height { get; set; } = MinHeight;

    /// <summary>
    /// The smallest the overlay can be dragged to (bigger is fine). On a screen too short for it, the overlay's
    /// smallest height is the screen's usable height instead.
    /// </summary>
    public const double MinWidth = 540, MinHeight = 1300;

    /// <summary>The smallest size that fits on a screen with this usable area (logical pixels).</summary>
    public static (double Width, double Height) SmallestFor(double areaWidth, double areaHeight) =>
        (Math.Min(MinWidth, areaWidth), Math.Min(MinHeight, areaHeight));

    /// <summary>Key that switches between "click through to the game" and "use the overlay". Windows virtual-key code.</summary>
    public int ToggleKey { get; set; } = 0x79; // F10

    /// <summary>Key that hides or shows the whole overlay. Windows virtual-key code.</summary>
    public int HideKey { get; set; } = 0x78; // F9

    /// <summary>Hide the overlay while Star Citizen is running but another program is in front (alt-tabbed).</summary>
    public bool AutoHide { get; set; } = true;

    /// <summary>The game's process name, without ".exe".</summary>
    public string GameProcess { get; set; } = "StarCitizen";

    /// <summary>The members website on the Portal tab. Works without the org bot: members log in on the site itself.</summary>
    public string PortalName { get; set; } = "ArmorEx Members Portal";

    /// <summary>Only https addresses are opened. Empty hides the Portal tab.</summary>
    public string PortalUrl { get; set; } = "https://armorex.org/members/";

    /// <summary>Where the portal window was last left. Empty until then: it opens at the website's width, centred.</summary>
    public double? PortalLeft { get; set; }

    public double? PortalTop { get; set; }

    public double? PortalWidth { get; set; }

    public double? PortalHeight { get; set; }

    public bool PortalMaximized { get; set; }

    /// <summary>
    /// Which first-time size the saved portal size was made under. When the first-time size changes,
    /// <see cref="CurrentPortalLayout"/> goes up and a size saved before then is forgotten once, so everyone gets the new one.
    /// </summary>
    public int PortalLayout { get; set; }

    public const int CurrentPortalLayout = 1;

    /// <summary>Whether the saved portal size is used, or the window opens at the first-time size.</summary>
    public bool HasSavedPortalPlace =>
        PortalLayout >= CurrentPortalLayout && PortalLeft is not null && PortalTop is not null && PortalWidth is not null && PortalHeight is not null;

    /// <summary>
    /// How big the overlay grows while the PORTAL, UEX or ERKUL tab shows its page (screen units). Empty until it's
    /// resized on one of those tabs: it then grows to <see cref="SiteTabSize"/>. (Named Dock*, not Site*, so sizes
    /// saved by 1.3.9–1.3.11, when the default was narrower, are left behind.)
    /// </summary>
    public double? DockWidth { get; set; }

    public double? DockHeight { get; set; }

    /// <summary>
    /// How wide the overlay grows for a site tab: wide enough for UEX's price tables (its full desktop layout), or most
    /// of a smaller screen.
    /// </summary>
    public const double SiteTabWidth = 1880;

    /// <summary>The overlay's size on a site tab, in screen units, for a screen work area of the given size.</summary>
    public static (double Width, double Height) SiteTabSize(double areaWidth, double areaHeight) =>
        (Math.Min(SiteTabWidth, areaWidth * 0.94), areaHeight * PortalScreenShare);

    /// <summary>Where the other websites' windows (UEX, Erkul) were last left, by <see cref="WebSite.Key"/>.</summary>
    public Dictionary<string, WebPlace> WebPlaces { get; set; } = new();

    /// <summary>Where this website's window was last left, or null the first time (it opens at the first-time size).</summary>
    public WebPlace? SavedPlace(string key)
    {
        if (key != WebSite.PortalKey)
        {
            return WebPlaces.TryGetValue(key, out var place) ? place : null;
        }

        if (PortalLayout < CurrentPortalLayout)
        {
            return null;
        }

        return HasSavedPortalPlace
            ? new WebPlace { Left = PortalLeft!.Value, Top = PortalTop!.Value, Width = PortalWidth!.Value, Height = PortalHeight!.Value, Maximized = PortalMaximized }
            : PortalMaximized ? new WebPlace { Maximized = true } : null;
    }

    /// <summary>
    /// Remembers where a website's window was closed. <paramref name="normal"/> is where it sat when it was closed as an
    /// ordinary window, or null if it was closed maximised (the ordinary place saved before is kept).
    /// </summary>
    public void RememberPlace(string key, WebPlace? normal, bool maximized)
    {
        if (key != WebSite.PortalKey)
        {
            var place = normal ?? (WebPlaces.TryGetValue(key, out var old) ? old : new WebPlace());
            place.Maximized = maximized;
            WebPlaces[key] = place;
            return;
        }

        PortalMaximized = maximized;
        if (PortalLayout < CurrentPortalLayout && normal is null)
        {
            // Closed maximised before ever being sized under the new layout: don't let the old saved size come back.
            PortalLeft = PortalTop = PortalWidth = PortalHeight = null;
        }

        PortalLayout = CurrentPortalLayout;
        if (normal is not null)
        {
            (PortalLeft, PortalTop, PortalWidth, PortalHeight) = (normal.Left, normal.Top, normal.Width, normal.Height);
        }
    }

    /// <summary>Unused since 1.3.5: the portal always has the overlay's look.</summary>
    public bool PortalTheme { get; set; } = true;

    /// <summary>Draw the portal without the graphics card (⚠ in the portal window), for PCs that show only black or white.</summary>
    public bool PortalSafeRendering { get; set; }

    /// <summary>How much of the screen's height the portal window covers the first time it opens.</summary>
    public const double PortalScreenShare = 0.92;

    /// <summary>
    /// How wide the portal window is the first time it opens: the website's own width plus a little room, not the whole
    /// screen (wider just adds empty space either side of the site). Narrower screens get most of their width.
    /// </summary>
    public const double PortalDefaultWidth = 1320;

    /// <summary>The portal window's first-time size, in screen units (not pixels), for a screen work area of the given size.</summary>
    public static (double Width, double Height) PortalDefaultSize(double areaWidth, double areaHeight) =>
        (Math.Min(PortalDefaultWidth, areaWidth * 0.9), areaHeight * PortalScreenShare);

    [JsonIgnore]
    public Uri? PortalAddress => PortalAddressOf(PortalUrl);

    /// <summary>"armorex.org/members" → https://armorex.org/members. Null for anything that isn't https.</summary>
    public static Uri? PortalAddressOf(string? url)
    {
        var text = url?.Trim() ?? "";
        if (text.Length == 0)
        {
            return null;
        }

        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }

        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Contains('.') ? uri : null;
    }

    public string? LastChannelId { get; set; }

    /// <summary>ALL CHANNELS unfolded in the channel drawer.</summary>
    public bool AllChannelsOpen { get; set; }

    /// <summary>Channel categories folded shut under ALL CHANNELS.</summary>
    public List<string> CollapsedCategories { get; set; } = [];

    /// <summary>Channels taken off RECENT, and when: one shows again once it has a newer message.</summary>
    public Dictionary<string, DateTimeOffset> RecentCleared { get; set; } = [];

    /// <summary>Show the island (a small pill) while the overlay is hidden with F9.</summary>
    public bool Island { get; set; } = true;

    /// <summary>Where the island was dragged to (its centre-top), or null for the top middle of the main screen.</summary>
    public double? IslandX { get; set; }

    public double? IslandY { get; set; }

    public List<string> LoudChannels { get; set; } = [];

    /// <summary>Sounds at all (false is "Mute all sounds" in the tray).</summary>
    public bool Sounds { get; set; } = true;

    /// <summary>The two-note ding when someone @mentions you.</summary>
    public bool MentionSound { get; set; } = true;

    /// <summary>The single note for messages in 🔔 channels.</summary>
    public bool BellSound { get; set; } = true;

    /// <summary>How long a pop-up (and the island's message) stays, in seconds.</summary>
    public int PopupSeconds { get; set; } = DefaultPopupSeconds;

    public const int DefaultPopupSeconds = 8;

    /// <summary>The choices offered in the tray menu.</summary>
    public static readonly int[] PopupChoices = [5, 8, 12, 20, 30];

    /// <summary>Download new versions of the overlay by itself (they install on the next start).</summary>
    public bool AutoUpdate { get; set; } = true;

    /// <summary>Where new versions are published: a GitHub "latest release" address.</summary>
    public string UpdateFeed { get; set; } = Updater.DefaultFeed;

    [JsonIgnore] // only the encrypted copy is written to disk
    public string? Token
    {
        get => SavedToken is null ? null : Unprotect(SavedToken);
        set => SavedToken = value is null ? null : Protect(value);
    }

    [JsonIgnore]
    public Uri? Server => Uri.TryCreate(Normalize(ServerUrl), UriKind.Absolute, out var uri) &&
                          (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) ? uri : null;

    /// <summary>"bot.example.com" → "https://bot.example.com/". Local addresses default to http.</summary>
    public static string Normalize(string url)
    {
        url = url.Trim();
        if (url.Length == 0)
        {
            return url;
        }

        if (!url.Contains("://", StringComparison.Ordinal))
        {
            var local = url.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) || url.StartsWith("127.", StringComparison.Ordinal);
            url = (local ? "http://" : "https://") + url;
        }

        return url.EndsWith('/') ? url : url + "/";
    }

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OrgBotOverlay", "settings.json");

    public static OverlaySettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<OverlaySettings>(File.ReadAllText(path)) ?? new() : new();
        }
        catch (JsonException)
        {
            return new(); // damaged file: start fresh rather than refuse to open
        }
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, path, overwrite: true);
    }

    private static string Protect(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        return OperatingSystem.IsWindows()
            ? "dpapi:" + Convert.ToBase64String(ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser))
            : "plain:" + Convert.ToBase64String(bytes);
    }

    private static string? Unprotect(string saved)
    {
        try
        {
            if (saved.StartsWith("dpapi:", StringComparison.Ordinal) && OperatingSystem.IsWindows())
            {
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(saved[6..]), null, DataProtectionScope.CurrentUser));
            }

            return saved.StartsWith("plain:", StringComparison.Ordinal) ? Encoding.UTF8.GetString(Convert.FromBase64String(saved[6..])) : null;
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            return null; // copied from another PC or user: just sign in again
        }
    }
}
