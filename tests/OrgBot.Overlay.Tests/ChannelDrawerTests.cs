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
    public void Picking_a_channel_opens_it_closes_the_drawer_and_puts_it_under_recent()
    {
        var (vm, settings) = Create();
        vm.IsChannelDrawerOpen = true;
        var trading = vm.Channels[2];
        vm.SelectChannelCommand.Execute(trading);

        Assert.Same(trading, vm.SelectedChannel);
        Assert.True(trading.IsSelected);
        Assert.False(vm.IsChannelDrawerOpen);
        Assert.Equal("#trading", vm.ChannelTitle);
        Assert.Equal("3", settings.RecentChannels[0]);

        vm.SelectChannelCommand.Execute(vm.Channels[0]);
        Assert.False(trading.IsSelected);
        Assert.Equal(["general", "trading"], vm.RecentChannels.Select(c => c.Name));
    }

    [Fact]
    public void Recent_keeps_the_last_five()
    {
        var (vm, settings) = Create();
        foreach (var c in vm.Channels.ToList().Concat(vm.Channels.Take(2)))
        {
            vm.SelectChannelCommand.Execute(c);
        }

        Assert.Equal(OverlaySettings.RecentKept, settings.RecentChannels.Count);
        Assert.Equal(["2", "1", "5", "4", "3"], settings.RecentChannels);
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

        vm.SelectChannelCommand.Execute(vm.Channels[0]);
        Assert.False(vm.AllChannelsOpen); // folded by default once RECENT has something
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
    public void The_overlay_opens_within_its_size_limits()
    {
        var settings = new OverlaySettings();
        Assert.InRange(settings.Width, 340, OverlaySettings.MaxWidth);
        Assert.InRange(settings.Height, 380, OverlaySettings.MaxHeight);
    }
}
