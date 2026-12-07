namespace OrgBot.Overlay.Client;

/// <summary>Whether the overlay should be on screen right now.</summary>
public static class OverlayVisibility
{
    /// <param name="hiddenByKey">The member pressed the show/hide key.</param>
    /// <param name="autoHide">The "hide when I'm not in the game" setting.</param>
    /// <param name="gameRunning">Star Citizen is running.</param>
    /// <param name="gameOrOverlayInFront">Star Citizen or the overlay itself is the window in front.</param>
    /// <param name="shownAnyway">
    /// The member asked for it (F9, the tray, the island) while it was hidden because they'd clicked away from the game:
    /// it stays up until they're back in the game.
    /// </param>
    public static bool ShouldShow(bool hiddenByKey, bool autoHide, bool gameRunning, bool gameOrOverlayInFront, bool shownAnyway = false) =>
        !hiddenByKey && (shownAnyway || !autoHide || !gameRunning || gameOrOverlayInFront);
}
