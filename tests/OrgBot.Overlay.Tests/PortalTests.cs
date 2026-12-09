using OrgBot.Overlay.Client;
using OrgBot.Overlay.Platform;
using OrgBot.Overlay.ViewModels;

namespace OrgBot.Overlay.Tests;

/// <summary>The Members Portal window: its settings, its tab, and the theme forced onto the site.</summary>
public sealed class PortalTests
{
    [Theory]
    [InlineData("https://armorex.org/members/", "https://armorex.org/members/")]
    [InlineData("armorex.org/members/", "https://armorex.org/members/")]
    [InlineData("http://armorex.org/members/", null)]
    [InlineData("", null)]
    [InlineData("file:///C:/Windows/", null)]
    public void Overlay_only_opens_https_portals(string url, string? expected) =>
        Assert.Equal(expected, OverlaySettings.PortalAddressOf(url)?.AbsoluteUri);

    [Fact]
    public void Overlay_defaults_to_the_armorex_portal_and_starts_there_without_the_bot()
    {
        var settings = new OverlaySettings();
        Assert.Equal("https://armorex.org/members/", settings.PortalAddress?.AbsoluteUri);

        var vm = new MainViewModel(settings, _ => { });
        Assert.True(vm.HasPortal);
        Assert.Equal(MainViewModel.PortalTab, vm.Tab);
        Assert.Equal("armorex.org", vm.PortalHost);

        var opened = 0;
        vm.PortalRequested += () => opened++;
        vm.OpenPortalCommand.Execute(null);
        Assert.Equal(1, opened);
    }

    [Fact]
    public void Portal_window_has_no_saved_size_until_it_is_first_closed()
    {
        var path = Path.Combine(Path.GetTempPath(), $"overlay-{Guid.NewGuid():N}.json");
        try
        {
            var fresh = new OverlaySettings();
            Assert.Null(fresh.PortalWidth); // opens at most of the screen the first time
            Assert.False(fresh.PortalMaximized);
            Assert.InRange(OverlaySettings.PortalScreenShare, 0.7, 0.95);
            Assert.Equal((1320d, 1440 * OverlaySettings.PortalScreenShare), OverlaySettings.PortalDefaultSize(2560, 1440)); // big screen: the site's width
            Assert.Equal(1366 * 0.9, OverlaySettings.PortalDefaultSize(1366, 728).Width);                                    // small laptop: most of it
            Assert.Equal(1880d, OverlaySettings.SiteTabSize(2560, 1440).Width);   // site tabs: room for UEX's tables
            Assert.Equal(1920 * 0.94, OverlaySettings.SiteTabSize(1920, 1040).Width); // 1080p: nearly all of it

            fresh.PortalLeft = 100;
            fresh.PortalTop = 50;
            fresh.PortalWidth = 1600;
            fresh.PortalHeight = 900;
            fresh.PortalMaximized = true;
            fresh.Save(path);
            Assert.False(OverlaySettings.Load(path).HasSavedPortalPlace); // saved before the new first-time size: forgotten once

            fresh.PortalLayout = OverlaySettings.CurrentPortalLayout;
            fresh.Save(path);
            var loaded = OverlaySettings.Load(path);
            Assert.True(loaded.HasSavedPortalPlace);
            Assert.Equal((100d, 50d, 1600d, 900d, true),
                (loaded.PortalLeft!.Value, loaded.PortalTop!.Value, loaded.PortalWidth!.Value, loaded.PortalHeight!.Value, loaded.PortalMaximized));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Members_signed_in_to_the_bot_start_on_the_sign_in_tab_until_connected()
    {
        var vm = new MainViewModel(new OverlaySettings { SavedToken = "plain:dG9rZW4=" }, _ => { });
        Assert.Equal(MainViewModel.SignInTab, vm.Tab);
    }

    [Fact]
    public void Jobs_tab_is_switched_off_for_now_even_when_the_jobs_add_on_is_on()
    {
        var vm = new MainViewModel(new OverlaySettings(), _ => { }) { HasJobs = true };
        Assert.False(vm.ShowJobsTab);
        vm.SignedIn = true;
        Assert.False(vm.ShowMeTab); // the Me tab is off for now too
    }

    [Fact]
    public void No_portal_tab_when_the_address_is_cleared()
    {
        var vm = new MainViewModel(new OverlaySettings { PortalUrl = "" }, _ => { });
        Assert.False(vm.HasPortal);
        Assert.Equal(MainViewModel.SignInTab, vm.Tab);
        vm.OpenPortalCommand.Execute(null); // does nothing, doesn't throw
    }

    [Fact]
    public void Portal_theme_is_on_by_default_and_remembered()
    {
        Assert.True(new OverlaySettings().PortalTheme);
        Assert.False(new OverlaySettings().PortalSafeRendering); // the graphics card is used unless a member switches it off
        var path = Path.Combine(Path.GetTempPath(), $"overlay-{Guid.NewGuid():N}.json");
        try
        {
            new OverlaySettings { PortalTheme = false, PortalSafeRendering = true }.Save(path);
            var loaded = OverlaySettings.Load(path);
            Assert.False(loaded.PortalTheme);
            Assert.True(loaded.PortalSafeRendering);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Portal_theme_stylesheet_is_built_into_the_overlay()
    {
        Assert.Contains("#0a1222", PortalThemeScript.Stylesheet); // the navy behind the site
        // Colours only: the site keeps its own layout, boxes, tabs and labels.
        foreach (var layout in new[] { "padding", "margin", "border-radius", "font-", "display", "text-transform" })
        {
            Assert.DoesNotContain(layout, PortalThemeScript.Stylesheet);
        }

        // The script recolours the site's own stylesheets, and leaves text and coloured things alone.
        Assert.Contains("cssRules", PortalThemeScript.Recolour);
        Assert.Contains("KEEP", PortalThemeScript.Recolour);
    }

    [Fact]
    public void Portal_theme_only_applies_to_the_portal_site()
    {
        var script = PortalThemeScript.Apply("www.ArmorEx.org");
        Assert.Contains("!== site) return;", script);
        Assert.Contains("})(\"armorex.org\", ", script);
        Assert.Contains("window.__orgbotTheme", script); // the recolouring pass is included
        Assert.Contains(PortalThemeScript.StyleId, script);
        Assert.Contains(PortalThemeScript.StyleId, PortalThemeScript.Remove);
        Assert.Contains("__orgbotTheme.off()", PortalThemeScript.Remove);
    }

    [Theory]
    [InlineData("armorex.org", "armorex.org")]
    [InlineData("WWW.armorex.org", "armorex.org")]
    [InlineData("members.armorex.org", "members.armorex.org")]
    public void Portal_theme_matches_the_site_with_or_without_www(string host, string expected) =>
        Assert.Equal(expected, PortalThemeScript.BareHost(host));

    [Fact]
    public void WebView2_loader_is_carried_in_the_overlay_and_unpacked_once()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"loader-{Guid.NewGuid():N}");
        try
        {
            var first = WebView2Loader.Unpack(folder);
            var dll = Path.Combine(first, WebView2Loader.FileName);
            Assert.True(File.Exists(dll));
            Assert.True(new FileInfo(dll).Length > 50_000);
            Assert.Equal((byte)'M', File.ReadAllBytes(dll)[0]); // a Windows DLL ("MZ")
            var written = File.GetLastWriteTimeUtc(dll);

            Assert.Equal(first, WebView2Loader.Unpack(folder)); // the same folder, not written again
            Assert.Equal(written, File.GetLastWriteTimeUtc(dll));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
