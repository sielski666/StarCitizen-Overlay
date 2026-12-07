using OrgBot.Overlay.Client;
using OrgBot.Overlay.ViewModels;

namespace OrgBot.Overlay.Tests;

public class ChannelRailTests
{
    private static ChannelItem Item(string id, string name, string? category) => new(new Channel(id, name, category, 0, true, null));

    private static (MainViewModel Vm, OverlaySettings Settings) Create(params string[] collapsed)
    {
        var settings = new OverlaySettings { CollapsedCategories = [.. collapsed] };
        var vm = new MainViewModel(settings, _ => { });
        foreach (var c in new[] { Item("1", "general", "ArmorEx"), Item("2", "fleet-ops", "Operations"), Item("3", "trading", "Operations"), Item("4", "lobby", null) })
        {
            vm.Channels.Add(c);
        }

        return (vm, settings);
    }

    [Fact]
    public void Channels_are_listed_by_category()
    {
        var (vm, _) = Create();
        Assert.Equal(["ARMOREX", "OPERATIONS", "CHANNELS"], vm.ChannelGroups.Select(g => g.Name));
        Assert.Equal(["fleet-ops", "trading"], vm.ChannelGroups[1].Channels.Select(c => c.Name));
        Assert.True(vm.ShowChannelRail);
    }

    [Fact]
    public void Clicking_a_channel_opens_it_and_lights_it_up()
    {
        var (vm, _) = Create();
        var trading = vm.Channels[2];
        vm.SelectChannelCommand.Execute(trading);
        Assert.Same(trading, vm.SelectedChannel);
        Assert.True(trading.IsSelected);
        Assert.Equal("#trading", vm.ChannelTitle);

        vm.SelectChannelCommand.Execute(vm.Channels[0]);
        Assert.False(trading.IsSelected);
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
        Assert.Equal(3, ops.Unread);

        vm.SelectChannelCommand.Execute(ops.Channels[0]); // showing a channel opens its category
        Assert.True(ops.IsExpanded);
        Assert.DoesNotContain("Operations", settings.CollapsedCategories);
    }

    [Fact]
    public void A_folded_category_stays_folded_after_a_reload() =>
        Assert.False(Create("Operations").Vm.ChannelGroups[1].IsExpanded);

    [Fact]
    public void Narrow_overlays_from_before_the_channel_list_are_widened_once()
    {
        var old = new OverlaySettings { Width = 420 };
        Assert.True(old.UpgradeCommsLayout());
        Assert.Equal(OverlaySettings.CommsDefaultWidth, old.Width);
        old.Width = 380; // the member made it narrow again on purpose
        Assert.False(old.UpgradeCommsLayout());
        Assert.Equal(380, old.Width);
    }
}
