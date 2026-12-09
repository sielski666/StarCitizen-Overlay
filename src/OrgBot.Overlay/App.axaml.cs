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
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        ScrollFade.Install();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = OverlaySettings.Load();
            var vm = new MainViewModel(settings);
            var window = new MainWindow(vm, settings);
            desktop.MainWindow = window;
            desktop.ShutdownRequested += (_, _) => vm.Shutdown();
            StartUpdates(desktop, settings, vm); // first, so the tray knows whether updating works here
            AddTrayIcon(desktop, window, vm);
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Keeps the overlay up to date by itself, when it runs as the published OrgBotOverlay.exe.</summary>
    private static void StartUpdates(IClassicDesktopStyleApplicationLifetime desktop, OverlaySettings settings, MainViewModel vm)
    {
        var exe = Environment.ProcessPath;
        // A developer build (dotnet run) runs as dotnet or OrgBot.Overlay: nothing to update. The released exe updates
        // whatever it's called (browsers save a second download as "OrgBotOverlay (1).exe").
        var name = exe is null ? "" : Path.GetFileNameWithoutExtension(exe);
        if (exe is null || !name.StartsWith("OrgBotOverlay", StringComparison.OrdinalIgnoreCase))
        {
            return;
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
    /// for the Members Portal, UEX, Erkul and Quit. Handy when the overlay is hidden or behind the game.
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
        var sites = WebSite.Tools.Select(site =>
        {
            var item = new NativeMenuItem(site.Name);
            item.Click += (_, _) => vm.OpenSiteCommand.Execute(site.Key);
            return item;
        }).ToList();

        var update = new NativeMenuItem { IsVisible = false };
        update.Click += (_, _) => vm.RestartToUpdateCommand.Execute(null);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.UpdateReady) or nameof(MainViewModel.UpdateText))
            {
                update.Header = vm.UpdateText;
                update.IsVisible = vm.UpdateReady;
            }
        };

        // Pop-ups: how long they stay, and the chime.
        var popupTime = new NativeMenuItem("Pop-up time") { Menu = [] };
        foreach (var seconds in OverlaySettings.PopupChoices)
        {
            var choice = new NativeMenuItem($"{seconds} seconds")
            {
                ToggleType = NativeMenuItemToggleType.Radio,
                IsChecked = vm.PopupSeconds == seconds,
            };
            choice.Click += (_, _) =>
            {
                vm.PopupSeconds = seconds;
                foreach (var item in popupTime.Menu!.Items.OfType<NativeMenuItem>())
                {
                    item.IsChecked = item == choice;
                }
            };
            popupTime.Menu!.Items.Add(choice);
        }

        // Sounds: two mutes. One silences 🔔 channels but still lets @mentions ring; the other silences everything.
        // The "play" items let you hear which sound is which.
        var sounds = new NativeMenuItem("Sounds") { Menu = [] };
        var muteBell = new NativeMenuItem("Mute 🔔 channel sounds (@ mentions still ring)")
        {
            ToggleType = NativeMenuItemToggleType.CheckBox, IsChecked = !vm.BellSound,
        };
        var muteAll = new NativeMenuItem("Mute all sounds") { ToggleType = NativeMenuItemToggleType.CheckBox, IsChecked = !vm.Sounds };
        muteBell.IsEnabled = vm.Sounds;
        muteBell.Click += (_, _) =>
        {
            vm.BellSound = !vm.BellSound;
            muteBell.IsChecked = !vm.BellSound;
        };
        muteAll.Click += (_, _) =>
        {
            vm.Sounds = !vm.Sounds;
            muteAll.IsChecked = !vm.Sounds;
            muteBell.IsEnabled = vm.Sounds;
        };
        // The footer has the same switches: keep the tray's ticks in step with them.
        vm.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(MainViewModel.Sounds):
                    muteAll.IsChecked = !vm.Sounds;
                    muteBell.IsEnabled = vm.Sounds;
                    break;
                case nameof(MainViewModel.BellSound):
                    muteBell.IsChecked = !vm.BellSound;
                    break;
                case nameof(MainViewModel.PopupSeconds):
                    foreach (var item in popupTime.Menu!.Items.OfType<NativeMenuItem>())
                    {
                        item.IsChecked = item.Header == $"{vm.PopupSeconds} seconds";
                    }

                    break;
            }
        };

        var playMention = new NativeMenuItem("▶ Play the @ mention sound");
        playMention.Click += (_, _) => Platform.WindowsOverlay.Play(Chimes.Mention);
        var playBell = new NativeMenuItem("▶ Play the 🔔 channel sound");
        playBell.Click += (_, _) => Platform.WindowsOverlay.Play(Chimes.Bell);
        sounds.Menu!.Items.Add(muteBell);
        sounds.Menu.Items.Add(muteAll);
        sounds.Menu.Items.Add(new NativeMenuItemSeparator());
        sounds.Menu.Items.Add(playMention);
        sounds.Menu.Items.Add(playBell);

        var check = new NativeMenuItem("Check for updates") { IsVisible = vm.CanCheckForUpdates };
        check.Click += (_, _) => vm.CheckForUpdatesNow();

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
            Menu = [showHide, island, popupTime, sounds, portal, .. sites, check, update, new NativeMenuItemSeparator(), quit],
        };
        tray.Clicked += (_, _) => window.ToggleHidden();
        TrayIcon.SetIcons(this, [tray]);
        desktop.Exit += (_, _) => tray.Dispose(); // no ghost icon left in the tray
    }
}
