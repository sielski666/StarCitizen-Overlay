using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using OrgBot.Overlay.Client;
using OrgBot.Overlay.Platform;
using OrgBot.Overlay.ViewModels;

namespace OrgBot.Overlay;

/// <summary>
/// The "island": a small pill that stays on screen while the overlay is hidden, so you know it's still running and
/// still listening. It shows the link light and unread count, stretches to show pop-ups, can be dragged anywhere
/// (it remembers where), and a click brings the overlay back.
/// </summary>
public sealed partial class IslandWindow : Window
{
    private readonly OverlaySettings _settings;
    private PixelPoint _anchor; // the middle of the island's top edge, in screen pixels: it grows out from here
    private bool _placed;
    private PixelPoint _pressedAt;

    // For the XAML previewer.
    public IslandWindow() : this(new MainViewModel(new OverlaySettings(), _ => { }), new OverlaySettings())
    {
    }

    public IslandWindow(MainViewModel vm, OverlaySettings settings)
    {
        _settings = settings;
        InitializeComponent();
        DataContext = vm;

        Pill.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                return;
            }

            _pressedAt = Position;
            BeginMoveDrag(e);
            if (WindowsOverlay.Supported)
            {
                Released(); // on Windows the drag runs until the button is let go
            }
        };
        Pill.PointerReleased += (_, _) =>
        {
            if (!WindowsOverlay.Supported)
            {
                Released();
            }
        };
    }

    /// <summary>Clicked (not dragged): the overlay should come back.</summary>
    public event Action? Clicked;

    private void Released()
    {
        var moved = Math.Abs(Position.X - _pressedAt.X) + Math.Abs(Position.Y - _pressedAt.Y);
        if (moved < 4)
        {
            Clicked?.Invoke();
            return;
        }

        var scale = RenderScaling;
        _anchor = new PixelPoint(Position.X + (int)(Bounds.Width * scale / 2), Position.Y);
        _settings.IslandX = _anchor.X;
        _settings.IslandY = _anchor.Y;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (!_placed)
        {
            _placed = true;
            var area = (Screens.Primary ?? Screens.All.FirstOrDefault())?.WorkingArea ?? new PixelRect(0, 0, 1920, 1080);
            _anchor = _settings.IslandX is { } x && _settings.IslandY is { } y && Screens.ScreenFromPoint(new PixelPoint((int)x, (int)y)) is not null
                ? new PixelPoint((int)x, (int)y)
                : new PixelPoint(area.X + area.Width / 2, area.Y + 6);
        }

        Place();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Place(); // grow and shrink around the middle, so the island stays where it was put
    }

    private void Place()
    {
        if (_placed)
        {
            Position = new PixelPoint(_anchor.X - (int)(Bounds.Width * RenderScaling / 2), _anchor.Y);
        }
    }
}
