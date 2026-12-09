using Avalonia;

namespace OrgBot.Overlay;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Drawn on the graphics card through the driver's own OpenGL (Wgl), or on the CPU if that can't start.
            // Avalonia's usual GPU layer (ANGLE) is an unsigned DLL that Smart App Control blocks, so it's left out.
            // Either way the overlay only redraws when something on it changes.
            .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Wgl, Win32RenderingMode.Software] })
            .WithInterFont()
            .LogToTrace();
}
