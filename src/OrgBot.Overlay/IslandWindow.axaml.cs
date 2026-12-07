using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using OrgBot.Overlay.Client;
using OrgBot.Overlay.Platform;
using OrgBot.Overlay.ViewModels;

namespace OrgBot.Overlay;

/// <summary>
/// The "island": a small pill that stays on screen while the overlay is hidden, so you know it's still running and
/// listening. It shows the link light and unread count, grows into a card for each new message, can be dragged
/// anywhere (it remembers where), and a click brings the overlay back. The window is a little bigger than the pill so
/// it has room to grow; clicks outside the pill go straight through to whatever is underneath.
/// </summary>
public sealed partial class IslandWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly OverlaySettings _settings;
    private readonly DispatcherTimer _hitTest = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private bool _clickThrough;
    private bool _pressed;
    private bool _dragging;
    private PixelPoint _pressScreen;
    private PixelPoint _pressWindow;

    // For the XAML previewer.
    public IslandWindow() : this(new MainViewModel(new OverlaySettings(), _ => { }), new OverlaySettings())
    {
    }

    public IslandWindow(MainViewModel vm, OverlaySettings settings)
    {
        _vm = vm;
        _settings = settings;
        InitializeComponent();
        DataContext = vm;

        Pill.PointerPressed += OnPressed;
        Pill.PointerMoved += OnMoved;
        Pill.PointerReleased += OnReleased;
        _hitTest.Tick += (_, _) => UpdateClickThrough();
        vm.PropertyChanged += OnViewModelChanged;
        Opened += (_, _) => FitWidth();
    }

    /// <summary>How wide the island opens for a message.</summary>
    public const double ExpandedWidth = 346;

    /// <summary>
    /// Snug around the logo, status and counts when closed (no empty end), wide enough for a message when open. Set
    /// here rather than in a style so the change animates and follows the badges as they come and go.
    /// </summary>
    private void FitWidth()
    {
        PillHeader.Measure(Size.Infinity);
        var snug = Math.Ceiling(PillHeader.DesiredSize.Width + Pill.Padding.Left + Pill.Padding.Right + Pill.BorderThickness.Left * 2) + 2;
        Pill.Width = _vm.HasIslandToast ? Math.Max(ExpandedWidth, snug) : snug;
    }

    /// <summary>Clicked (not dragged): the overlay should come back.</summary>
    public event Action? Clicked;

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.HasIslandToast) or nameof(MainViewModel.IslandToast) or nameof(MainViewModel.UnreadBadge)
            or nameof(MainViewModel.MentionBadge) or nameof(MainViewModel.IsLive) or nameof(MainViewModel.HideKeyName)
            or nameof(MainViewModel.UpdateReady))
        {
            // After the badges have re-rendered.
            Dispatcher.UIThread.Post(FitWidth, DispatcherPriority.Background);
        }

        if (e.PropertyName == nameof(MainViewModel.IslandToast) && _vm.IslandToast is not null && IsVisible)
        {
            // A little bump on each new message, even when the island is already open.
            Pill.Classes.Add("bump");
            DispatcherTimer.RunOnce(() => Pill.Classes.Remove("bump"), TimeSpan.FromMilliseconds(150));
        }
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _pressed = true;
        _dragging = false;
        _pressScreen = this.PointToScreen(e.GetPosition(this));
        _pressWindow = Position;
        e.Pointer.Capture(Pill);
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (!_pressed)
        {
            return;
        }

        var now = this.PointToScreen(e.GetPosition(this));
        var dx = now.X - _pressScreen.X;
        var dy = now.Y - _pressScreen.Y;
        if (!_dragging && Math.Abs(dx) + Math.Abs(dy) < 5)
        {
            return;
        }

        _dragging = true;
        Position = new PixelPoint(_pressWindow.X + dx, _pressWindow.Y + dy);
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_pressed)
        {
            return;
        }

        _pressed = false;
        e.Pointer.Capture(null);
        if (!_dragging)
        {
            Clicked?.Invoke();
            return;
        }

        _settings.IslandX = Position.X;
        _settings.IslandY = Position.Y;
        try
        {
            _settings.Save();
        }
        catch (IOException)
        {
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        var scale = RenderScaling;
        if (_settings.IslandX is { } x && _settings.IslandY is { } y &&
            Screens.ScreenFromPoint(new PixelPoint((int)x + (int)(Width * scale / 2), (int)y + 20)) is not null)
        {
            Position = new PixelPoint((int)x, (int)y);
        }
        else
        {
            var area = (Screens.Primary ?? Screens.All.FirstOrDefault())?.WorkingArea ?? new PixelRect(0, 0, 1920, 1080);
            Position = new PixelPoint(area.X + (area.Width - (int)(Width * scale)) / 2, area.Y);
        }

        _clickThrough = false;
        _hitTest.Start();
    }

    protected override void OnClosed(EventArgs e)
    {
        _hitTest.Stop();
        _vm.PropertyChanged -= OnViewModelChanged;
        base.OnClosed(e);
    }

    /// <summary>Only the pill takes clicks; the empty space it grows into lets them through to the game or desktop.</summary>
    private void UpdateClickThrough()
    {
        if (!IsVisible || WindowsOverlay.CursorPosition() is not { } cursor)
        {
            return;
        }

        var topLeft = Pill.PointToScreen(new Point(0, 0));
        var bottomRight = Pill.PointToScreen(new Point(Pill.Bounds.Width, Pill.Bounds.Height));
        var overPill = cursor.X >= topLeft.X && cursor.X <= bottomRight.X && cursor.Y >= topLeft.Y && cursor.Y <= bottomRight.Y;
        var through = !overPill && !_pressed;
        if (through != _clickThrough)
        {
            _clickThrough = through;
            WindowsOverlay.SetClickThrough(TryGetPlatformHandle()?.Handle ?? IntPtr.Zero, through);
        }
    }
}
