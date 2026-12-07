using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Markup.Xaml;
using OrgBot.Overlay.Client;
using OrgBot.Overlay.ViewModels;

namespace OrgBot.Overlay;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = OverlaySettings.Load();
            var vm = new MainViewModel(settings);
            var window = new MainWindow(vm, settings);
            desktop.MainWindow = window;
            desktop.ShutdownRequested += (_, _) => vm.Shutdown();
            AddTrayIcon(desktop, window, vm);
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// An icon in the system tray while the overlay runs: click it to hide or show the overlay (like F9), or right-click
    /// for the Members Portal and Quit. Handy when the overlay is hidden or behind the game.
    /// </summary>
    private void AddTrayIcon(IClassicDesktopStyleApplicationLifetime desktop, MainWindow window, MainViewModel vm)
    {
        var showHide = new NativeMenuItem();
        void Label() => showHide.Header = window.HiddenByKey ? "Show overlay (F9)" : "Hide overlay (F9)";
        Label();
        window.HiddenChanged += () => Avalonia.Threading.Dispatcher.UIThread.Post(Label);
        showHide.Click += (_, _) => window.ToggleHidden();

        var portal = new NativeMenuItem("Members Portal") { IsVisible = vm.HasPortal };
        portal.Click += (_, _) => vm.OpenPortalCommand.Execute(null);

        var quit = new NativeMenuItem("Quit");
        quit.Click += (_, _) => desktop.Shutdown();

        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://OrgBotOverlay/Assets/AppIcon.ico"))),
            ToolTipText = "OrgBot Overlay",
            Menu = [showHide, portal, new NativeMenuItemSeparator(), quit],
        };
        tray.Clicked += (_, _) => window.ToggleHidden();
        TrayIcon.SetIcons(this, [tray]);
        desktop.Exit += (_, _) => tray.Dispose(); // no ghost icon left in the tray
    }
}
