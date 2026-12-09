using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using OrgBot.Overlay.Client;
using OrgBot.Overlay.Platform;

namespace OrgBot.Overlay;

/// <summary>
/// A website on top of the game, in its own window: the org's members portal (for example the ArmorEx Members
/// Portal), UEX or Erkul.
/// </summary>
public sealed partial class PortalWindow : Window
{
    public WebSite Site => _site;

    /// <summary>The pop-out button on a docked site: the overlay opens the site in its own window.</summary>
    public event Action? PopOutRequested;

    private readonly OverlaySettings _settings;
    private readonly WebSite _site;

    private readonly bool _docked;

    // For the XAML previewer.
    public PortalWindow() : this(new OverlaySettings(), WebSite.Uex, null)
    {
    }

    /// <param name="overlay">The overlay window: the site first opens on the same screen.</param>
    /// <param name="docked">
    /// Shown inside the overlay's tab (the overlay places and sizes it over the tab's space): no title bar to drag,
    /// no close or maximise, and a pop-out button to open the site in its own window instead.
    /// </param>
    public PortalWindow(OverlaySettings settings, WebSite site, Window? overlay, bool docked = false)
    {
        _settings = settings;
        _site = site;
        _docked = docked;
        InitializeComponent();

        if (docked)
        {
            ShowInTaskbar = false;
            CanResize = false;
            MaximiseButton.IsVisible = CloseButton.IsVisible = SafeModeToggle.IsVisible = false;
            PopOutButton.IsVisible = true;
            Footer.IsVisible = false;
            Frame.BorderThickness = new Thickness(0);
            PopOutButton.Click += (_, _) => PopOutRequested?.Invoke();
        }
        else
        {
            PlaceWindow(overlay);
        }

        PortalTitle.Text = site.Name.ToUpperInvariant();
        Title = site.Name;
        PortalAddress.Text = site.Address.Host;
        HintText.Text = site.Hint;
        FailedKicker.Text = $"{site.Name.ToUpperInvariant()} DIDN'T LOAD";
        ToolTip.SetTip(HomeButton, $"Back to {site.Name}'s front page");
        ToolTip.SetTip(CloseButton, $"Close {site.Name}");
        Web.SafeRendering = settings.PortalSafeRendering; // one setting for every site: they share one browser
        Web.Themed = site.Themed; // the org's portal in the overlay's look; other sites keep their own
        Web.Source = site.Address;

        Header.PointerPressed += (_, e) =>
        {
            if (!_docked && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                BeginMoveDrag(e);
            }
        };
        ResizeGrip.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                BeginResizeDrag(WindowEdge.SouthEast, e);
            }
        };

        BackButton.Click += (_, _) => Web.GoBack();
        HomeButton.Click += (_, _) => Web.GoHome();
        ReloadButton.Click += (_, _) => Web.Reload();
        BrowserButton.Click += (_, _) => OpenInBrowser();
        FailedBrowserButton.Click += (_, _) => OpenInBrowser();
        RetryButton.Click += (_, _) =>
        {
            ShowProblem(null);
            Web.Reload();
        };
        SafeModeButton.Click += (_, _) => SwitchSafeMode();
        SafeModeToggle.Click += (_, _) => SwitchSafeMode();
        LogText.Text = $"Details for whoever helps you: {WebView2Host.LogFile}";
        CloseButton.Click += (_, _) => Close();
        MaximiseButton.Click += (_, _) => ToggleMaximised();
        Header.DoubleTapped += (_, _) =>
        {
            if (!_docked)
            {
                ToggleMaximised();
            }
        };

        Web.PageChanged += () =>
        {
            PortalAddress.Text = Web.CurrentAddress?.Host ?? "";
            BackButton.IsEnabled = Web.CanGoBack;
        };
        Web.Failed += message => ShowProblem(message, canRetry: false);
        Web.LoadProblem += message => ShowProblem(message);
        ShowSafeModeState();
        BackButton.IsEnabled = false;
    }

    /// <summary>
    /// Where it was last left, or (the first time) the website's width and most of the screen's height, centred on
    /// the screen the overlay is on.
    /// </summary>
    private void PlaceWindow(Window? overlay)
    {
        var saved = _settings.SavedPlace(_site.Key);
        if (saved is { Width: > 0, Height: > 0 })
        {
            Position = new PixelPoint((int)saved.Left, (int)saved.Top);
            Width = Math.Max(MinWidth, saved.Width);
            Height = Math.Max(MinHeight, saved.Height);
        }
        else if (((overlay is null ? null : Screens.ScreenFromWindow(overlay)) ?? Screens.Primary) is { } screen)
        {
            var area = screen.WorkingArea;
            var scale = screen.Scaling <= 0 ? 1 : screen.Scaling;
            var (firstWidth, firstHeight) = OverlaySettings.PortalDefaultSize(area.Width / scale, area.Height / scale);
            Width = Math.Max(MinWidth, firstWidth);
            Height = Math.Max(MinHeight, firstHeight);
            Position = new PixelPoint(
                area.X + (int)((area.Width - Width * scale) / 2),
                area.Y + (int)((area.Height - Height * scale) / 2));
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        if (saved?.Maximized == true)
        {
            WindowState = WindowState.Maximized;
        }

        MaximiseButton.Content = WindowState == WindowState.Maximized ? "❐" : "▢";
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ApplyCorners();
        SizeChanged += (_, _) => ApplyCorners();
        PropertyChanged += (_, change) =>
        {
            if (change.Property == WindowStateProperty)
            {
                ApplyCorners();
            }
        };
    }

    /// <summary>Rounded corners like the org comms box (square while it fills the screen).</summary>
    private void ApplyCorners()
    {
        var maximised = WindowState == WindowState.Maximized;
        Frame.CornerRadius = new CornerRadius(maximised ? 0 : 8);
        if (TryGetPlatformHandle()?.Handle is { } handle)
        {
            var scaling = RenderScaling;
            WindowsOverlay.RoundCorners(handle, (int)Math.Round(Bounds.Width * scaling), (int)Math.Round(Bounds.Height * scaling),
                maximised, scaling);
        }
    }

    /// <summary>
    /// Shows what went wrong in place of the page (null puts the page back). The page view is a separate native
    /// window that would cover anything drawn here, so it is hidden while the message shows.
    /// </summary>
    private void ShowProblem(string? message, bool canRetry = true)
    {
        Web.IsVisible = message is null;
        FailedPanel.IsVisible = message is not null;
        FailedText.Text = message ?? "";
        RetryButton.IsVisible = canRetry;
        SafeModeButton.Content = _settings.PortalSafeRendering ? "Turn safe mode off" : "Use safe mode";
    }

    /// <summary>Safe mode starts with the next window, so it closes this one and opens a fresh one.</summary>
    private void SwitchSafeMode()
    {
        _settings.PortalSafeRendering = !_settings.PortalSafeRendering;
        WebView2Host.Log($"Safe mode switched {(_settings.PortalSafeRendering ? "on" : "off")}");
        ReopenRequested = true;
        Close();
    }

    /// <summary>Closed to start again with new settings (safe mode): the overlay opens a new window for the same site.</summary>
    public bool ReopenRequested { get; private set; }

    private void ShowSafeModeState()
    {
        SafeModeToggle.Opacity = _settings.PortalSafeRendering ? 1 : 0.55;
        ToolTip.SetTip(SafeModeToggle, _settings.PortalSafeRendering
            ? "Safe mode is on (no graphics card). Click to turn it off"
            : "Black or white page? Click for safe mode (draws without the graphics card)");
    }

    private void ToggleMaximised()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        MaximiseButton.Content = WindowState == WindowState.Maximized ? "❐" : "▢";
    }

    private void OpenInBrowser()
    {
        if ((Web.CurrentAddress ?? _site.Address) is { } address)
        {
            LoopbackLogin.OpenInBrowser(address);
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_docked)
        {
            base.OnClosing(e); // the overlay decides where a docked site goes: nothing to remember
            return;
        }

        var normal = WindowState == WindowState.Normal
            ? new WebPlace { Left = Position.X, Top = Position.Y, Width = Width, Height = Height }
            : null;
        _settings.RememberPlace(_site.Key, normal, WindowState == WindowState.Maximized);

        base.OnClosing(e);
    }
}
