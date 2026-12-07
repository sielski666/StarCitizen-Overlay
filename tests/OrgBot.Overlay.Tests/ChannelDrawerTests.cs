using OrgBot.Overlay.Client;
using OrgBot.Overlay.ViewModels;

namespace OrgBot.Overlay.Tests;

/// <summary>The channel drawer: UNREAD, RECENT, ALL CHANNELS by category, and search.</summary>
public class ChannelDrawerTests
{
    private static ChannelItem Item(string id, string name, string? category) => new(new Channel(id, name, category, 0, true, null));

    private static (MainViewModel Vm, OverlaySettings Settings) Create(params string[] collapsed)
    {
        var settings = new OverlaySettings { CollapsedCategories = [.. collapsed] };
        var vm = new MainViewModel(settings, _ => { });
        foreach (var c in new[]
                 {
                     Item("1", "general", "ArmorEx"), Item("2", "fleet-ops", "Operations"), Item("3", "trading", "Operations"),
                     Item("4", "botcommandtesting", "-------------------"), Item("5", "lobby", null),
                 })
        {
            vm.Channels.Add(c);
        }

        return (vm, settings);
    }

    [Fact]
    public void All_channels_are_listed_by_category_and_dash_categories_are_just_lines()
    {
        var (vm, _) = Create();
        Assert.Equal(["ARMOREX", "OPERATIONS", "-------------------", "CHANNELS"], vm.ChannelGroups.Select(g => g.Name));
        Assert.True(vm.ChannelGroups[2].IsDivider);
        Assert.True(vm.ChannelGroups[2].ShowChannels);
        Assert.False(vm.ChannelGroups[1].IsDivider);
        Assert.Equal("5", vm.AllChannelsCount);
    }

    [Fact]
    public void Picking_a_channel_opens_it_and_closes_the_drawer()
    {
        var (vm, _) = Create();
        vm.IsChannelDrawerOpen = true;
        var trading = vm.Channels[2];
        vm.SelectChannelCommand.Execute(trading);

        Assert.Same(trading, vm.SelectedChannel);
        Assert.True(trading.IsSelected);
        Assert.False(vm.IsChannelDrawerOpen);
        Assert.Equal("#trading", vm.ChannelTitle);

        vm.SelectChannelCommand.Execute(vm.Channels[0]);
        Assert.False(trading.IsSelected);
    }

    [Fact]
    public void Recent_lists_the_channels_with_the_newest_messages_and_how_long_ago()
    {
        var settings = new OverlaySettings();
        var vm = new MainViewModel(settings, _ => { });
        var now = DateTimeOffset.Now;
        vm.State.SetChannels([
            new Channel("1", "general", "ArmorEx", 0, true, null, now.AddMinutes(-4)),
            new Channel("2", "fleet-ops", "Ops", 0, true, null, now.AddHours(-2)),
            new Channel("3", "quiet", "Ops", 1, true, null),
            new Channel("4", "trading", "Ops", 2, true, null, now.AddSeconds(-10)),
        ]);
        foreach (var c in vm.State.Channels)
        {
            vm.Channels.Add(new ChannelItem(c));
        }

        vm.IsChannelDrawerOpen = true;
        Assert.Equal(["trading", "general", "fleet-ops"], vm.RecentChannels.Select(c => c.Name));
        Assert.Equal(["now", "4m", "2h"], vm.RecentChannels.Select(c => c.ActivityText));
        Assert.Equal("", vm.Channels[2].ActivityText);
    }

    [Theory]
    [InlineData(-30, "now")]
    [InlineData(-90, "1m")]
    [InlineData(-7200, "2h")]
    [InlineData(-3 * 86400, "3d")]
    public void Ago_reads_like_a_chat_app(int seconds, string expected)
    {
        var now = DateTimeOffset.Now;
        Assert.Equal(expected, MainViewModel.Ago(now.AddSeconds(seconds), now));
    }

    [Fact]
    public void Search_finds_channels_by_name_best_match_first_and_enter_opens_it()
    {
        var (vm, _) = Create();
        vm.IsChannelDrawerOpen = true;
        vm.ChannelSearch = "#tr";
        Assert.True(vm.IsSearching);
        Assert.Equal(["trading"], vm.SearchResults.Select(c => c.Name));

        vm.Channels[1].Unread = 2;
        vm.ChannelSearch = "o";
        Assert.Equal(["fleet-ops", "botcommandtesting", "lobby"], vm.SearchResults.Select(c => c.Name)); // unread first, then A-Z

        vm.ChannelSearch = "zzz";
        Assert.True(vm.NothingFound);

        vm.ChannelSearch = "lob";
        vm.OpenFirstMatchCommand.Execute(null);
        Assert.Equal("lobby", vm.SelectedChannel?.Name);
        Assert.False(vm.IsChannelDrawerOpen);
        Assert.Equal("", vm.ChannelSearch); // closing clears the search
    }

    [Fact]
    public void All_channels_is_open_when_there_is_nothing_else_and_remembers_being_folded()
    {
        var (vm, settings) = Create();
        Assert.True(vm.AllChannelsOpen); // nothing unread or recent yet

        vm.Channels[0].Unread = 1;
        vm.IsChannelDrawerOpen = true;
        Assert.False(vm.AllChannelsOpen); // folded by default once UNREAD or RECENT has something
        vm.ToggleAllChannelsCommand.Execute(null);
        Assert.True(vm.AllChannelsOpen);
        Assert.True(settings.AllChannelsOpen);
    }

    [Fact]
    public void Folded_categories_are_remembered_and_show_their_unread_count()
    {
        var (vm, settings) = Create();
        var ops = vm.ChannelGroups[1];
        ops.ToggleCommand.Execute(null);
        Assert.False(ops.IsExpanded);
        Assert.Contains("Operations", settings.CollapsedCategories);

        ops.Channels[1].Unread = 3;
        Assert.True(ops.HasHiddenUnread);

        vm.SelectChannelCommand.Execute(ops.Channels[0]); // showing a channel opens its category
        Assert.True(ops.IsExpanded);
        Assert.False(Create("Operations").Vm.ChannelGroups[1].IsExpanded);
    }

    [Fact]
    public void The_island_is_on_by_default_and_names_the_hide_key()
    {
        var settings = new OverlaySettings();
        Assert.True(settings.Island);
        Assert.Null(settings.IslandX);
        Assert.Equal("F9", new MainViewModel(settings, _ => { }).HideKeyName);
    }

    [Fact]
    public void The_overlay_cant_be_made_smaller_than_its_usual_size_but_fits_short_screens()
    {
        var settings = new OverlaySettings();
        Assert.Equal(OverlaySettings.MinWidth, settings.Width);
        Assert.Equal(OverlaySettings.MinHeight, settings.Height);
        Assert.Equal((540d, 1300d), OverlaySettings.SmallestFor(2560, 1400));
        Assert.Equal((540d, 1020d), OverlaySettings.SmallestFor(1920, 1020)); // a 1080p screen
    }
}
