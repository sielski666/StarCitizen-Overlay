using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace OrgBot.Overlay;

/// <summary>
/// Scroll bars fade out when they're not in use: a scroll viewer gets the "scrolling" class while it scrolls and
/// loses it a moment after it stops. Hud.axaml shows the bar only then, or while the pointer is on the bar.
/// </summary>
public static class ScrollFade
{
    public const string Class = "scrolling";
    private static readonly TimeSpan Linger = TimeSpan.FromSeconds(1.2);
    private static readonly ConditionalWeakTable<ScrollViewer, DispatcherTimer> Timers = new();

    public static void Install()
    {
        ScrollViewer.ScrollChangedEvent.AddClassHandler<ScrollViewer>((viewer, e) =>
        {
            if (e.OffsetDelta != default)
            {
                Wake(viewer); // it actually moved, not just grew
            }
        });
        InputElement.PointerWheelChangedEvent.AddClassHandler<ScrollViewer>((viewer, _) => Wake(viewer));
    }

    /// <summary>Shows the bar now and hides it once the viewer has been still for a moment.</summary>
    public static void Wake(ScrollViewer viewer)
    {
        viewer.Classes.Set(Class, true);
        var timer = Timers.GetValue(viewer, v =>
        {
            var t = new DispatcherTimer { Interval = Linger };
            t.Tick += (_, _) =>
            {
                t.Stop();
                v.Classes.Set(Class, false); // a bar under the pointer stays up through its own :pointerover style
            };
            return t;
        });
        timer.Stop();
        timer.Start();
    }
}
