namespace OrgBot.Overlay.Client;

/// <summary>
/// A website the overlay opens in its own window on top of the game: the org's members portal, or one of the
/// community tools members use all the time (UEX for trading, Erkul for ship fits).
/// </summary>
/// <param name="Key">Names the site in the saved settings (where its window was left).</param>
/// <param name="Name">Shown on the window's title bar.</param>
/// <param name="Address">The page the window opens on, and goes back to with ⌂.</param>
/// <param name="Themed">Shown in the overlay's look. Only the org's own portal is: other sites keep their design.</param>
/// <param name="Hint">The line along the bottom of the window.</param>
public sealed record WebSite(string Key, string Name, Uri Address, bool Themed, string Hint)
{
    public const string PortalKey = "portal";

    /// <summary>UEX: commodity prices, trade routes, item and ship prices, refinery yields.</summary>
    public static readonly WebSite Uex = new(
        "uex", "UEX", new Uri("https://uexcorp.space/"), Themed: false,
        "Trade prices and routes. Log in on the site to keep your settings; it remembers you next time.");

    /// <summary>Erkul: ship loadouts, weapons and components, DPS and shield numbers.</summary>
    public static readonly WebSite Erkul = new(
        "erkul", "Erkul", new Uri("https://www.erkul.games/live/calculator"), Themed: false,
        "Ship fits and loadouts. Saved fits stay in this window next time.");

    /// <summary>The community tools, in the order of their tabs.</summary>
    public static IReadOnlyList<WebSite> Tools { get; } = [Uex, Erkul];

    /// <summary>The org's members portal from the settings, or null when there isn't one.</summary>
    public static WebSite? PortalOf(OverlaySettings settings) =>
        settings.PortalAddress is { } address
            ? new WebSite(PortalKey, settings.PortalName, address, Themed: true,
                "Log in on the site with Discord. You stay logged in next time.")
            : null;

    public bool IsPortal => Key == PortalKey;
}

/// <summary>Where a website's window was last left (screen pixels for the position, screen units for the size).</summary>
public sealed class WebPlace
{
    public double Left { get; set; }

    public double Top { get; set; }

    public double Width { get; set; }

    public double Height { get; set; }

    public bool Maximized { get; set; }
}
