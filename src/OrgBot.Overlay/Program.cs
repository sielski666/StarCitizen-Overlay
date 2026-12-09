using Avalonia;

namespace OrgBot.Overlay;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Drawn on the CPU, not the graphics card. Avalonia's GPU layer is an unsigned DLL that Smart App Control
            // blocks, and a panel this size draws fast enough without it (it also leaves the GPU to the game).
            .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] })
            .WithInterFont()
            .LogToTrace();
}
