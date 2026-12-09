using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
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
    private readonly Dictionary<string, PortalWindow> _sites = new(); // open website windows, by WebSite.Key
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
            if (e.PropertyName == nameof(MainViewModel.IsChannelDrawerOpen) && vm.IsChannelDrawerOpen)
            {
                Dispatcher.UIThread.Post(() => ChannelSearchBox.Focus(), DispatcherPriority.Background);
            }
        };
        _keyPoll.Tick += (_, _) => PollToggleKey();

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
        await _vm.StartAsync();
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
        foreach (var site in _sites.Values.ToList())
        {
            site.Close();
        }

        _island?.Close();
        _settings.Left = Position.X;
        _settings.Top = Position.Y;
        _settings.Width = Width;
        _settings.Height = Height;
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
