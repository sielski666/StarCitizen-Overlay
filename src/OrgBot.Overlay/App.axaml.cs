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
            StartUpdates(desktop, settings, vm);
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Keeps the overlay up to date by itself, when it runs as the published OrgBotOverlay.exe.</summary>
    private static void StartUpdates(IClassicDesktopStyleApplicationLifetime desktop, OverlaySettings settings, MainViewModel vm)
    {
        var exe = Environment.ProcessPath;
        if (exe is null || !string.Equals(Path.GetFileName(exe), Updater.AssetName, StringComparison.OrdinalIgnoreCase))
        {
            return; // a developer build (dotnet run): nothing to update
        }

        Updater.CleanUp(exe);
        vm.RestartRequested += () =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false });
            }
            finally
            {
                desktop.Shutdown();
            }
        };

        if (settings.AutoUpdate && Uri.TryCreate(settings.UpdateFeed, UriKind.Absolute, out var feed))
        {
            vm.StartUpdates(new Updater(new HttpClient { Timeout = TimeSpan.FromMinutes(10) }, feed, Updater.RunningVersion, exe));
        }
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

        var update = new NativeMenuItem { IsVisible = false };
        update.Click += (_, _) => vm.RestartToUpdateCommand.Execute(null);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.UpdateReady))
            {
                update.Header = vm.UpdateText;
                update.IsVisible = vm.UpdateReady;
            }
        };

        var island = new NativeMenuItem("Island while hidden") { ToggleType = NativeMenuItemToggleType.CheckBox, IsChecked = window.IslandEnabled };
        island.Click += (_, _) =>
        {
            window.IslandEnabled = !window.IslandEnabled;
            island.IsChecked = window.IslandEnabled;
        };

        var quit = new NativeMenuItem("Quit");
        quit.Click += (_, _) => desktop.Shutdown();

        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://OrgBotOverlay/Assets/AppIcon.ico"))),
            ToolTipText = "OrgBot Overlay",
            Menu = [showHide, island, portal, update, new NativeMenuItemSeparator(), quit],
        };
        tray.Clicked += (_, _) => window.ToggleHidden();
        TrayIcon.SetIcons(this, [tray]);
        desktop.Exit += (_, _) => tray.Dispose(); // no ghost icon left in the tray
    }
}
