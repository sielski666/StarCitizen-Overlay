using OrgBot.Overlay.Client;
using OrgBot.Overlay.ViewModels;

namespace OrgBot.Overlay.Tests;

/// <summary>The UEX and Erkul tabs: community websites opened in their own windows, like the portal.</summary>
public sealed class WebSiteTests
{
    [Fact]
    public void Uex_and_erkul_are_https_sites_in_their_own_look()
    {
        Assert.Equal(["uex", "erkul"], WebSite.Tools.Select(site => site.Key));
        Assert.All(WebSite.Tools, site =>
        {
            Assert.Equal(Uri.UriSchemeHttps, site.Address.Scheme);
            Assert.False(site.Themed); // only the org's own portal gets the overlay's look
            Assert.False(site.IsPortal);
        });
        Assert.Equal("uexcorp.space", WebSite.Uex.Address.Host);
        Assert.Equal("www.erkul.games", WebSite.Erkul.Address.Host);
    }

    [Fact]
    public void Portal_site_comes_from_the_settings_and_is_themed()
    {
        var portal = WebSite.PortalOf(new OverlaySettings());
        Assert.NotNull(portal);
        Assert.True(portal.IsPortal);
        Assert.True(portal.Themed);
        Assert.Equal("https://armorex.org/members/", portal.Address.AbsoluteUri);
        Assert.Null(WebSite.PortalOf(new OverlaySettings { PortalUrl = "" }));
    }

    [Fact]
    public void Tabs_open_the_site_they_name_without_the_bot()
    {
        var vm = new MainViewModel(new OverlaySettings(), _ => { });
        var opened = new List<string>();
        vm.SiteRequested += site => opened.Add(site.Key);

        vm.OpenSiteCommand.Execute("uex");
        vm.OpenSiteCommand.Execute("erkul");
        vm.OpenSiteCommand.Execute("somewhere-else"); // not a known site: nothing opens
        vm.OpenSiteCommand.Execute(null);

        Assert.Equal(["uex", "erkul"], opened);
    }

    [Fact]
    public void Each_site_remembers_its_own_window_place()
    {
        var path = Path.Combine(Path.GetTempPath(), $"overlay-{Guid.NewGuid():N}.json");
        try
        {
            var settings = new OverlaySettings();
            Assert.Null(settings.SavedPlace("uex")); // first time: the first-time size

            settings.RememberPlace("uex", new WebPlace { Left = 10, Top = 20, Width = 1200, Height = 800 }, maximized: false);
            settings.RememberPlace("erkul", null, maximized: true); // closed maximised, never sized
            settings.RememberPlace(WebSite.PortalKey, new WebPlace { Left = 5, Top = 6, Width = 1300, Height = 900 }, maximized: false);
            settings.Save(path);

            var loaded = OverlaySettings.Load(path);
            var uex = loaded.SavedPlace("uex")!;
            Assert.Equal((10d, 20d, 1200d, 800d, false), (uex.Left, uex.Top, uex.Width, uex.Height, uex.Maximized));
            var erkul = loaded.SavedPlace("erkul")!;
            Assert.True(erkul.Maximized);
            Assert.Equal(0, erkul.Width); // no ordinary size yet: opens at the first-time size, maximised

            // The portal keeps using its own saved fields, so places saved by older versions still work.
            Assert.True(loaded.HasSavedPortalPlace);
            Assert.Equal((5d, 6d, 1300d, 900d), (loaded.PortalLeft!.Value, loaded.PortalTop!.Value, loaded.PortalWidth!.Value, loaded.PortalHeight!.Value));
            var portal = loaded.SavedPlace(WebSite.PortalKey)!;
            Assert.Equal(1300, portal.Width);

            // Closed maximised later: the ordinary place is kept for when it's restored.
            loaded.RememberPlace("uex", null, maximized: true);
            Assert.Equal((1200d, true), (loaded.SavedPlace("uex")!.Width, loaded.SavedPlace("uex")!.Maximized));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Website_tabs_stay_open_when_the_bot_disconnects()
    {
        Assert.True(MainViewModel.UexTab > MainViewModel.PortalTab);
        Assert.True(MainViewModel.ErkulTab > MainViewModel.UexTab);
    }
}
