using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OrgBot.Overlay.Client;
using OrgBot.Overlay.Platform;
using OrgBot.Overlay.ViewModels;

namespace OrgBot.Overlay;

public sealed partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly OverlaySettings _settings;
    private readonly DispatcherTimer _keyPoll = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private bool _keyWasDown;
    private bool _hideKeyWasDown;
    private bool _hiddenByKey;
    private bool _shown = true;
    private bool _gameRunning;
    private int _gameCheckCountdown;
    private readonly int _ownProcessId = Environment.ProcessId;
    private readonly Dictionary<string, PortalWindow> _sites = new(); // popped-out website windows, by WebSite.Key
    private readonly Dictionary<string, PortalWindow> _docked = new(); // pages shown in the PORTAL/UEX/ERKUL tabs
    private PortalWindow? _dockShown;
    private (PixelPoint Position, double Width, double Height)? _normalPlace; // the overlay's own size while grown
    private bool _resizingForSite;
    private IslandWindow? _island;
    private bool _islandShown;

    // For the XAML previewer.
    public MainWindow() : this(new MainViewModel(new OverlaySettings(), _ => { }), new OverlaySettings())
    {
    }

    public MainWindow(MainViewModel vm, OverlaySettings settings)
    {
        _vm = vm;
        _settings = settings;
        InitializeComponent();
        DataContext = vm;

        Position = new PixelPoint((int)settings.Left, (int)settings.Top);
        // The smallest it can be dragged to is the size members are used to, as far as the screen allows.
        var screen = Screens.ScreenFromPoint(new PixelPoint((int)settings.Left + 20, (int)settings.Top + 20)) ?? Screens.Primary;
        var area = screen is null ? new Size(1920, 1040) : screen.WorkingArea.Size.ToSize(screen.Scaling);
        var (minWidth, minHeight) = OverlaySettings.SmallestFor(area.Width - 20, area.Height - 20);
        MinWidth = minWidth;
        MinHeight = minHeight;
        Width = Math.Max(settings.Width, minWidth);
        Height = Math.Max(settings.Height, minHeight);
        _frameBrush = Frame.Background;
        _screenBrush = Screen.Background;
        Glass = settings.Opacity;
        MoreGlass.Click += (_, _) => Glass = Math.Round(Glass - 0.1, 2);
        LessGlass.Click += (_, _) => Glass = Math.Round(Glass + 0.1, 2);

        Header.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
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
        MinimiseButton.Click += (_, _) => WindowState = WindowState.Minimized;
        CloseButton.Click += (_, _) => Close();

        vm.MessagesChanged += ScrollToNewest;
        vm.PortalRequested += () =>
        {
            if (WebSite.PortalOf(_settings) is { } portal)
            {
                ShowSite(portal);
            }
        };
        vm.SiteRequested += ShowSite;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.Tab) or nameof(MainViewModel.ClickThrough))
            {
                UpdateDock();
            }

            if (e.PropertyName == nameof(MainViewModel.IsChannelDrawerOpen) && vm.IsChannelDrawerOpen)
            {
                Dispatcher.UIThread.Post(() => ChannelSearchBox.Focus(), DispatcherPriority.Background);
            }
        };
        _keyPoll.Tick += (_, _) => PollToggleKey();
        PositionChanged += (_, _) => PlaceDockSoon();
        SizeChanged += (_, _) =>
        {
            if (_normalPlace is not null && !_resizingForSite)
            {
                // Resized by hand on a site tab: that's the size sites get from now on.
                _settings.SiteWidth = Width;
                _settings.SiteHeight = Height;
            }

            PlaceDockSoon();
        };

        // The @ popup follows the text and caret; while it's open the arrow keys, Tab, Enter and Esc work it.
        DraftBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty || e.Property == TextBox.CaretIndexProperty)
            {
                vm.DraftEdited(DraftBox.Text, DraftBox.CaretIndex);
            }
        };
        DraftBox.AddHandler(KeyDownEvent, OnDraftKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        vm.MentionInserted += caret => Dispatcher.UIThread.Post(() =>
        {
            DraftBox.Focus();
            DraftBox.CaretIndex = Math.Min(caret, DraftBox.Text?.Length ?? 0);
        });
    }

    private void OnDraftKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_vm.IsMentionOpen)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
                _vm.MoveMention(1);
                e.Handled = true;
                break;
            case Key.Up:
                _vm.MoveMention(-1);
                e.Handled = true;
                break;
            case Key.Tab or Key.Enter:
                e.Handled = _vm.AcceptMention(); // Enter picks a name instead of sending
                break;
            case Key.Escape:
                _vm.CloseMentions();
                e.Handled = true;
                break;
        }
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _keyPoll.Start();
        UpdateDock(); // starting on the portal tab shows the portal straight away
        await _vm.StartAsync();
    }

    // ---- website tabs (PORTAL, UEX, ERKUL) ---------------------------------------------------------------------------
    //
    // A web page can't be drawn inside the see-through overlay, so each site's page is its own frameless window
    // (a docked PortalWindow) that sits exactly over the tab's space and moves and sizes with the overlay. While a site
    // tab is open the overlay grows to site size; it shrinks back on the other tabs and in game mode (F10), when the
    // page is hidden. Pages stay loaded in the background, so a tab comes back where it was left.

    /// <summary>The site the overlay should be showing now, or null.</summary>
    private WebSite? WantedSite => _vm.ClickThrough ? null : _vm.SiteForTab(_vm.Tab);

    private void UpdateDock()
    {
        var site = WantedSite;
        if (site is null)
        {
            _dockShown?.Hide();
            _dockShown = null;
            ShrinkFromSite();
            return;
        }

        GrowForSite();
        ShowDock(site);
    }

    private void ShowDock(WebSite site)
    {
        if (!_docked.TryGetValue(site.Key, out var page))
        {
            page = new PortalWindow(_settings, site, this, docked: true);
            _docked[site.Key] = page;
            page.PopOutRequested += () =>
            {
                _vm.LeaveSiteTab();
                ShowSite(site);
            };
            page.Closed += (_, _) =>
            {
                _docked.Remove(site.Key);
                if (_dockShown == page)
                {
                    _dockShown = null;
                }

                if (page.ReopenRequested)
                {
                    // Safe mode was switched: every page shares one browser, so all of them start again.
                    CloseAllPages();
                    DispatcherTimer.RunOnce(UpdateDock, TimeSpan.FromSeconds(2));
                }
            };
        }

        if (_dockShown != page)
        {
            _dockShown?.Hide();
            _dockShown = page;
        }

        if (_resize is not null)
        {
            return; // still growing: the page appears once the overlay has reached its size (see Resize)
        }

        PlaceDock();
        if (_shown)
        {
            page.Show(this); // owned by the overlay: always just above it
        }
    }

    private void CloseAllPages()
    {
        foreach (var page in _docked.Values.Concat(_sites.Values).ToList())
        {
            page.Close();
        }
    }

    /// <summary>The overlay widens (and heightens) to the site size, staying on its screen.</summary>
    private void GrowForSite()
    {
        if (_normalPlace is not null)
        {
            return;
        }

        _normalPlace = (Position, Width, Height);
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
        {
            return;
        }

        var area = screen.WorkingArea;
        var scale = screen.Scaling <= 0 ? 1 : screen.Scaling;
        var (firstWidth, firstHeight) = OverlaySettings.PortalDefaultSize(area.Width / scale, area.Height / scale);
        var width = Math.Clamp(_settings.SiteWidth ?? firstWidth, Math.Max(MinWidth, Width), area.Width / scale);
        var height = Math.Clamp(_settings.SiteHeight ?? Math.Max(firstHeight, Height), MinHeight, area.Height / scale);

        // Keep the overlay's top-left corner where it is, unless that would push it off the screen.
        var x = Math.Clamp(Position.X, area.X, Math.Max(area.X, area.Right - (int)(width * scale)));
        var y = Math.Clamp(Position.Y, area.Y, Math.Max(area.Y, area.Bottom - (int)(height * scale)));
        Resize(new PixelPoint(x, y), width, height);
    }

    /// <summary>Back to the overlay's own size and place.</summary>
    private void ShrinkFromSite()
    {
        if (_normalPlace is not { } normal)
        {
            return;
        }

        _normalPlace = null;
        Resize(normal.Position, normal.Width, normal.Height);
    }

    // ---- the grow/shrink animation -----------------------------------------------------------------------------------

    private DispatcherTimer? _resize;
    private (PixelPoint Position, double Width, double Height)? _resizeTo; // where the running animation ends

    /// <summary>How long the overlay takes to grow to site size or shrink back.</summary>
    private static readonly TimeSpan ResizeTime = TimeSpan.FromMilliseconds(240);

    /// <summary>
    /// Glides the overlay to a new place and size (ease-out), then shows the site page if a site tab is open. A new
    /// call takes over from wherever the last one had got to, so quick tab switching never jumps.
    /// </summary>
    private void Resize(PixelPoint toPosition, double toWidth, double toHeight)
    {
        _resize?.Stop();
        var (fromPosition, fromWidth, fromHeight) = (Position, Width, Height);
        _resizeTo = (toPosition, toWidth, toHeight);
        var started = DateTime.UtcNow;
        var timer = _resize = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
        void Step()
        {
            var t = Math.Clamp((DateTime.UtcNow - started) / ResizeTime, 0, 1);
            var e = 1 - Math.Pow(1 - t, 3);
            _resizingForSite = true;
            try
            {
                Position = new PixelPoint(
                    (int)Math.Round(fromPosition.X + (toPosition.X - fromPosition.X) * e),
                    (int)Math.Round(fromPosition.Y + (toPosition.Y - fromPosition.Y) * e));
                Width = fromWidth + (toWidth - fromWidth) * e;
                Height = fromHeight + (toHeight - fromHeight) * e;
            }
            finally
            {
                _resizingForSite = false;
            }

            if (t >= 1)
            {
                timer.Stop();
                if (_resize == timer)
                {
                    _resize = null;
                    _resizeTo = null;
                    if (WantedSite is { } site)
                    {
                        Dispatcher.UIThread.Post(() => ShowDock(site), DispatcherPriority.Background); // after layout
                    }
                }
            }
        }

        timer.Tick += (_, _) => Step();
        timer.Start();
        Step();
    }

    private bool _placeQueued;

    private void PlaceDockSoon()
    {
        if (_dockShown is null || _placeQueued)
        {
            return;
        }

        _placeQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _placeQueued = false;
            PlaceDock();
        }, DispatcherPriority.Background); // after the overlay's new layout
    }

    /// <summary>Puts the shown page exactly over the tab's space (below the tab names).</summary>
    private void PlaceDock()
    {
        if (_dockShown is not { } page ||
            Tabs.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>()
                .FirstOrDefault(p => p.Name == "PART_SelectedContentHost") is not { } host ||
            host.TranslatePoint(new Point(0, 0), this) is not { } topLeft)
        {
            return;
        }

        var position = this.PointToScreen(topLeft);
        if (page.Position != position)
        {
            page.Position = position;
        }

        var size = host.Bounds.Size;
        if (size.Width > 0 && size.Height > 0 && (Math.Abs(page.Width - size.Width) > 0.5 || Math.Abs(page.Height - size.Height) > 0.5))
        {
            page.Width = size.Width;
            page.Height = size.Height;
        }
    }

    /// <summary>Opens a website (the members portal, UEX, Erkul) in its own window, or brings it to the front if it's open.</summary>
    private void ShowSite(WebSite site)
    {
        if (_sites.TryGetValue(site.Key, out var open))
        {
            if (open.WindowState == WindowState.Minimized)
            {
                open.WindowState = WindowState.Normal;
            }

            open.Activate();
            return;
        }

        var window = new PortalWindow(_settings, site, this);
        _sites[site.Key] = window;
        window.Closed += (_, _) =>
        {
            _sites.Remove(site.Key);
            SaveSettings();
            if (window.ReopenRequested)
            {
                // Safe mode was switched. Every site shares one page view, so the others close too and the
                // switch takes effect; give it a moment to shut down, then open a fresh one.
                foreach (var other in _sites.Values.ToList())
                {
                    other.Close();
                }

                Avalonia.Threading.DispatcherTimer.RunOnce(() => ShowSite(site), TimeSpan.FromSeconds(2));
            }
        };
        window.Show();
    }

    private void SaveSettings()
    {
        try
        {
            _settings.Save();
        }
        catch (IOException)
        {
            // Not worth interrupting anyone over; it's saved again on close.
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        _keyPoll.Stop();
        CloseAllPages();
        _island?.Close();
        var (position, width, height) = _normalPlace ?? _resizeTo ?? (Position, Width, Height); // its own size, not the site size
        _settings.Left = position.X;
        _settings.Top = position.Y;
        _settings.Width = width;
        _settings.Height = height;
        _settings.Opacity = Glass;
        SaveSettings();

        base.OnClosing(e);
    }

    private readonly IBrush? _frameBrush;
    private readonly IBrush? _screenBrush;
    private double _glass = 1;

    /// <summary>
    /// How solid the overlay's background is (GLASS − +), from 0.35 to 1. Only the backgrounds fade: text, the channel
    /// drawer and pop-ups stay solid, so nothing shows through them (fading the whole window did that).
    /// </summary>
    public double Glass
    {
        get => _glass;
        set
        {
            _glass = Math.Clamp(value, 0.35, 1);
            Frame.Background = Faded(_frameBrush, _glass);
            Screen.Background = Faded(_screenBrush, _glass);
        }
    }

    private static IBrush? Faded(IBrush? brush, double opacity) => brush switch
    {
        LinearGradientBrush g => Copy(g, opacity),
        ISolidColorBrush s => new SolidColorBrush(s.Color, opacity),
        _ => brush,
    };

    private static LinearGradientBrush Copy(LinearGradientBrush g, double opacity)
    {
        var copy = new LinearGradientBrush { StartPoint = g.StartPoint, EndPoint = g.EndPoint, Opacity = opacity };
        foreach (var stop in g.GradientStops)
        {
            copy.GradientStops.Add(new GradientStop(stop.Color, stop.Offset));
        }

        return copy;
    }

    /// <summary>
    /// The hotkeys work while the game has focus, so they're read straight from the keyboard. Also hides the overlay
    /// while you're alt-tabbed out of a running game.
    /// </summary>
    private void PollToggleKey()
    {
        var down = WindowsOverlay.IsKeyDown(_settings.ToggleKey);
        if (down && !_keyWasDown && _shown)
        {
            SetClickThrough(!_vm.ClickThrough);
        }

        _keyWasDown = down;

        var hideDown = WindowsOverlay.IsKeyDown(_settings.HideKey);
        if (hideDown && !_hideKeyWasDown)
        {
            ToggleHidden();
        }

        _hideKeyWasDown = hideDown;

        // Looking for the game's process is slower than the rest, so only every couple of seconds.
        if (--_gameCheckCountdown <= 0)
        {
            _gameCheckCountdown = 50;
            _gameRunning = WindowsOverlay.Supported && IsGameRunning();
        }

        UpdateVisibility();
    }

    /// <summary>Shows or hides the overlay (and the island) for the current state: F9, and whether you're in the game.</summary>
    private void UpdateVisibility()
    {
        var front = WindowsOverlay.ForegroundProcessId();
        var gameInFront = front != 0 && front != _ownProcessId && IsGame(front);
        var gameOrUsInFront = front == _ownProcessId || gameInFront;
        if (gameInFront)
        {
            _shownAnyway = false; // back in the game: hiding when you click away works as normal again
        }

        ApplyShown(OverlayVisibility.ShouldShow(_hiddenByKey, _settings.AutoHide, _gameRunning, gameOrUsInFront, _shownAnyway));

        // The island stands in whenever the overlay is out of sight, however it got there, so there's always a way back.
        ApplyIsland(!_shown && _settings.Island);
    }

    /// <summary>Shown on request while you're not in the game (see <see cref="OverlayVisibility.ShouldShow"/>).</summary>
    private bool _shownAnyway;

    /// <summary>The island stands in for the overlay whenever it's hidden with F9 (or the tray icon).</summary>
    private void ApplyIsland(bool shown)
    {
        if (shown == _islandShown)
        {
            return;
        }

        _islandShown = shown;
        if (shown)
        {
            if (_island is null)
            {
                _island = new IslandWindow(_vm, _settings);
                _island.Clicked += () =>
                {
                    if (_vm.IslandToast is { } toast)
                    {
                        _vm.OpenToastCommand.Execute(toast);
                    }

                    if (!_shown)
                    {
                        ToggleHidden(); // shows it, whether it was hidden with F9 or by clicking away from the game
                    }
                };
            }

            _island.Show();
            _island.Topmost = false;
            _island.Topmost = true;
        }
        else
        {
            _island?.Hide();
        }
    }

    /// <summary>Turns the island on or off (tray menu).</summary>
    public bool IslandEnabled
    {
        get => _settings.Island;
        set
        {
            _settings.Island = value;
            SaveSettings();
        }
    }

    /// <summary>Whether the overlay is out of sight (hidden with F9, or because you clicked away from the game).</summary>
    public bool HiddenByKey => !_shown;

    /// <summary>
    /// F9, the tray icon and the island: hides the overlay if it's on screen, otherwise brings it back, including when
    /// it went away because you clicked out of the game (it then stays until you're back in the game).
    /// </summary>
    public void ToggleHidden()
    {
        if (_shown)
        {
            _hiddenByKey = true;
            _shownAnyway = false;
        }
        else
        {
            _hiddenByKey = false;
            _shownAnyway = true;
        }

        UpdateVisibility(); // now rather than on the next tick
    }

    /// <summary>Raised when the overlay comes on or goes off screen, for whatever reason.</summary>
    public event Action? HiddenChanged;

    private void ApplyShown(bool shown)
    {
        if (shown == _shown)
        {
            return;
        }

        _shown = shown;
        _vm.Away = !shown;
        HiddenChanged?.Invoke(); // the tray's Show/Hide label
        foreach (var site in _sites.Values)
        {
            if (site.TryGetPlatformHandle()?.Handle is { } siteHandle && !WindowsOverlay.SetShown(siteHandle, shown))
            {
                site.Opacity = shown ? 1 : 0;
            }
        }

        if (_dockShown is { } page)
        {
            if (shown && _resize is null)
            {
                page.Show(this);
                PlaceDockSoon();
            }
            else if (!shown)
            {
                page.Hide();
            }
        }

        var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (!WindowsOverlay.SetShown(handle, shown))
        {
            // Other systems: fade out instead, and come back at the glass level the member last picked.
            if (!shown)
            {
                _opacityBeforeHide = Opacity;
            }

            Opacity = shown ? _opacityBeforeHide : 0;
        }

        if (shown)
        {
            Topmost = false;
            Topmost = true;
        }
    }

    private bool IsGameRunning()
    {
        var processes = System.Diagnostics.Process.GetProcessesByName(_settings.GameProcess);
        foreach (var p in processes)
        {
            p.Dispose();
        }

        return processes.Length > 0;
    }

    private int _gamePid;
    private double _opacityBeforeHide = 1;

    private bool IsGame(int pid)
    {
        if (pid == _gamePid)
        {
            return true;
        }

        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            if (string.Equals(process.ProcessName, _settings.GameProcess, StringComparison.OrdinalIgnoreCase))
            {
                _gamePid = pid;
                return true;
            }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }

        return false;
    }

    private void SetClickThrough(bool on)
    {
        _vm.ClickThrough = on;
        WindowsOverlay.SetClickThrough(TryGetPlatformHandle()?.Handle ?? IntPtr.Zero, on);
        Topmost = false; // re-assert topmost: games sometimes push other windows behind them
        Topmost = true;
    }

    private void ScrollToNewest()
    {
        var nearBottom = MessageScroll.Offset.Y >= MessageScroll.Extent.Height - MessageScroll.Viewport.Height - 80;
        if (nearBottom || MessageScroll.Offset.Y == 0)
        {
            Dispatcher.UIThread.Post(MessageScroll.ScrollToEnd, DispatcherPriority.Background);
        }
    }
}
