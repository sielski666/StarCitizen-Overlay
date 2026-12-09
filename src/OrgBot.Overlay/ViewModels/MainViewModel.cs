using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OrgBot.Overlay.Client;
using OrgBot.Overlay.Platform;

namespace OrgBot.Overlay.ViewModels;

/// <summary>
/// The whole overlay: the org bot's tabs (Comms, Voice, Jobs, Me) once signed in, the sign-in tab before that, the
/// Portal tab (works without the bot), and pop-ups.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    public const int CommsTab = 0, VoiceTab = 1, JobsTab = 2, AccountTab = 3, SignInTab = 4, PortalTab = 5, UexTab = 6, ErkulTab = 7;

    private readonly OverlaySettings _settings;
    private readonly Action<OverlaySettings> _save;
    private readonly Func<HttpClient> _httpFactory;
    private readonly Func<Uri, CancellationToken, Task<System.Net.WebSockets.WebSocket>> _connect;
    private OrgApi? _api;
    private CancellationTokenSource? _session;
    private bool _refreshQueued;

    public MainViewModel(OverlaySettings settings, Action<OverlaySettings>? save = null, Func<HttpClient>? httpFactory = null,
        Func<Uri, CancellationToken, Task<System.Net.WebSockets.WebSocket>>? connect = null)
    {
        _settings = settings;
        _save = save ?? (s => s.Save());
        _httpFactory = httpFactory ?? (() => new HttpClient { Timeout = TimeSpan.FromSeconds(20) });
        _connect = connect ?? LiveFeed.ConnectAsync;
        _serverUrl = settings.ServerUrl;
        State.LoudChannels.UnionWith(settings.LoudChannels);
        Channels.CollectionChanged += (_, _) => RebuildChannelGroups();
        // Signed-in members land on their channels once connected; everyone else starts on the portal.
        _tab = HasPortal && settings.SavedToken is null ? PortalTab : SignInTab;
    }

    // ---- members portal (works without the bot) ------------------------------------------------------------------

    public bool HasPortal => _settings.PortalAddress is not null;

    public string PortalName => _settings.PortalName;

    public string PortalHost => _settings.PortalAddress?.Host ?? "";

    /// <summary>The window opens the portal window when this fires.</summary>
    public event Action? PortalRequested;

    [RelayCommand]
    private void OpenPortal()
    {
        if (HasPortal)
        {
            PortalRequested?.Invoke();
        }
    }

    [RelayCommand]
    private void OpenPortalInBrowser()
    {
        if (_settings.PortalAddress is { } address)
        {
            LoopbackLogin.OpenInBrowser(address);
        }
    }

    // ---- community websites (UEX, Erkul): no bot needed either ----------------------------------------------------

    /// <summary>The window opens a website's window (UEX, Erkul) when this fires.</summary>
    public event Action<WebSite>? SiteRequested;

    private static WebSite? ToolSite(string? key) => WebSite.Tools.FirstOrDefault(site => site.Key == key);

    /// <summary>Opens a community website by its key ("uex", "erkul") in its own window on top of the game.</summary>
    [RelayCommand]
    private void OpenSite(string? key)
    {
        if (ToolSite(key) is { } site)
        {
            SiteRequested?.Invoke(site);
        }
    }

    [RelayCommand]
    private void OpenSiteInBrowser(string? key)
    {
        if (ToolSite(key) is { } site)
        {
            LoopbackLogin.OpenInBrowser(site.Address);
        }
    }

    /// <summary>The website a tab shows (PORTAL, UEX, ERKUL), or null for the overlay's own tabs.</summary>
    public WebSite? SiteForTab(int tab) => tab switch
    {
        PortalTab => WebSite.PortalOf(_settings),
        UexTab => WebSite.Uex,
        ErkulTab => WebSite.Erkul,
        _ => null,
    };

    /// <summary>Back to the overlay's own tabs (after popping a site out into its own window).</summary>
    /// <summary>What the PORTAL/UEX/ERKUL tabs say while their page isn't over them.</summary>
    public string SiteTabNote => ClickThrough
        ? "Game mode is on (F10), so the page is hidden and your clicks go to the game. Press F10 again to bring the page back."
        : "Loading the page… Log in on the site the first time; it remembers you after that. The ⧉ button above the page pops it out into its own window.";

    public void LeaveSiteTab() => Tab = HasComms ? CommsTab : SignInTab;

    public OverlayState State { get; } = new();

    public ObservableCollection<ChannelItem> Channels { get; } = [];

    /// <summary>ALL CHANNELS in the channel drawer, by category.</summary>
    public ObservableCollection<ChannelGroup> ChannelGroups { get; } = [];

    /// <summary>UNREAD in the channel drawer: channels with new messages.</summary>
    public ObservableCollection<ChannelItem> UnreadChannels { get; } = [];

    /// <summary>RECENT in the channel drawer: the channels with the newest messages (not already under UNREAD).</summary>
    public ObservableCollection<ChannelItem> RecentChannels { get; } = [];

    /// <summary>What the drawer's search box finds.</summary>
    public ObservableCollection<ChannelItem> SearchResults { get; } = [];

    /// <summary>The channel drawer slid out over the messages.</summary>
    [ObservableProperty]
    private bool _isChannelDrawerOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearching), nameof(IsBrowsing))]
    private string _channelSearch = "";

    public bool IsSearching => ChannelSearch.Trim().Length > 0;

    public bool IsBrowsing => !IsSearching;

    public bool HasUnreadChannels => UnreadChannels.Count > 0;

    public bool HasRecentChannels => RecentChannels.Count > 0;

    public bool NothingFound => IsSearching && SearchResults.Count == 0;

    public string UnreadTotal => UnreadChannels.Sum(c => c.Unread).ToString();

    public string AllChannelsCount => Channels.Count.ToString();

    /// <summary>ALL CHANNELS unfolded: as left last time, and always when there's nothing under UNREAD or RECENT.</summary>
    public bool AllChannelsOpen => _settings.AllChannelsOpen || (UnreadChannels.Count == 0 && RecentChannels.Count == 0);

    public string AllChannelsChevron => AllChannelsOpen ? "▾" : "▸";

    [RelayCommand]
    private void ToggleAllChannels()
    {
        _settings.AllChannelsOpen = !AllChannelsOpen;
        _save(_settings);
        OnPropertyChanged(nameof(AllChannelsOpen));
        OnPropertyChanged(nameof(AllChannelsChevron));
    }

    [RelayCommand]
    private void ToggleChannelDrawer() => IsChannelDrawerOpen = !IsChannelDrawerOpen;

    [RelayCommand]
    private void CloseChannelDrawer() => IsChannelDrawerOpen = false;

    partial void OnIsChannelDrawerOpenChanged(bool value)
    {
        if (value)
        {
            RebuildSections(); // fresh "2m ago" times
        }
        else
        {
            ChannelSearch = "";
        }
    }

    partial void OnChannelSearchChanged(string value) => RebuildSearch();

    /// <summary>Enter in the search box opens the first match.</summary>
    [RelayCommand]
    private void OpenFirstMatch() => SelectChannel(SearchResults.FirstOrDefault());

    [RelayCommand]
    private void SelectChannel(ChannelItem? channel)
    {
        if (channel is null)
        {
            return;
        }

        SelectedChannel = channel;
        IsChannelDrawerOpen = false;
    }

    public string ChannelTitle => SelectedChannel is { } c ? "#" + c.Name : "Pick a channel";

    /// <summary>The overlay is hidden (F9): new messages count as unread even in the open channel, and the island shows them.</summary>
    public bool Away
    {
        get => State.Away;
        set
        {
            if (State.Away == value)
            {
                return;
            }

            State.Away = value;
            if (!value && SelectedChannel is { } open)
            {
                State.Select(open.Id); // back: what came in on the open channel is read now
                UpdateUnread();
            }

            OnPropertyChanged();
        }
    }

    /// <summary>The newest pop-up, for the island to show while the overlay is hidden. Clears itself after a few seconds.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIslandToast))]
    private ToastItem? _islandToast;

    public bool HasIslandToast => IslandToast is not null;

    private void RebuildChannelGroups()
    {
        var collapsed = _settings.CollapsedCategories.ToHashSet(StringComparer.OrdinalIgnoreCase);
        ChannelGroups.ReplaceWith(Channels
            .GroupBy(c => c.Channel.Category ?? "")
            .Select(g => new ChannelGroup(g.Key, g.ToList(),
                !collapsed.Contains(g.Key) || g.Any(c => c.IsSelected), OnGroupToggled)));
        RebuildSections();
    }

    /// <summary>Refills UNREAD, RECENT and the search results from the channels as they are now.</summary>
    private void RebuildSections()
    {
        var unread = Channels.Where(c => c.Unread > 0).OrderByDescending(c => c.Unread).ToList();
        UnreadChannels.ReplaceWith(unread);
        var now = DateTimeOffset.Now;
        foreach (var channel in Channels)
        {
            channel.ActivityText = Ago(State.LastActivityIn(channel.Id), now);
        }

        RecentChannels.ReplaceWith(Channels
            .Where(c => !unread.Contains(c) && State.LastActivityIn(c.Id) is { } last &&
                        (!_settings.RecentCleared.TryGetValue(c.Id, out var cleared) || last > cleared))
            .OrderByDescending(c => State.LastActivityIn(c.Id))
            .Take(RecentShown));
        OnPropertyChanged(nameof(HasUnreadChannels));
        OnPropertyChanged(nameof(HasRecentChannels));
        OnPropertyChanged(nameof(UnreadTotal));
        OnPropertyChanged(nameof(AllChannelsCount));
        OnPropertyChanged(nameof(AllChannelsOpen));
        OnPropertyChanged(nameof(AllChannelsChevron));
        RebuildSearch();
    }

    /// <summary>✕ on a RECENT row: hides it until that channel has a new message.</summary>
    [RelayCommand]
    private void RemoveRecent(ChannelItem? channel)
    {
        if (channel is null)
        {
            return;
        }

        _settings.RecentCleared[channel.Id] = State.LastActivityIn(channel.Id) ?? DateTimeOffset.UtcNow;
        _save(_settings);
        RebuildSections();
    }

    /// <summary>CLEAR on RECENT: empties it; channels come back as they get new messages.</summary>
    [RelayCommand]
    private void ClearRecent()
    {
        foreach (var channel in RecentChannels.ToList())
        {
            _settings.RecentCleared[channel.Id] = State.LastActivityIn(channel.Id) ?? DateTimeOffset.UtcNow;
        }

        // Forget channels that no longer exist so the settings file doesn't grow forever.
        foreach (var gone in _settings.RecentCleared.Keys.Where(id => Channels.All(c => c.Id != id)).ToList())
        {
            _settings.RecentCleared.Remove(gone);
        }

        _save(_settings);
        RebuildSections();
    }

    /// <summary>How many channels RECENT shows.</summary>
    public const int RecentShown = 6;

    /// <summary>"now", "4m", "2h", "3d": how long ago a channel last had a message.</summary>
    public static string Ago(DateTimeOffset? at, DateTimeOffset now)
    {
        if (at is not { } when)
        {
            return "";
        }

        var gap = now - when;
        return gap.TotalMinutes < 1 ? "now"
            : gap.TotalHours < 1 ? $"{(int)gap.TotalMinutes}m"
            : gap.TotalDays < 1 ? $"{(int)gap.TotalHours}h"
            : gap.TotalDays < 7 ? $"{(int)gap.TotalDays}d"
            : when.ToLocalTime().ToString("d MMM");
    }

    private void RebuildSearch()
    {
        var text = ChannelSearch.Trim().TrimStart('#');
        SearchResults.ReplaceWith(text.Length == 0
            ? []
            : Channels.Where(c => c.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(c => c.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(c => c.Unread > 0)
                .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(NothingFound));
    }

    private void OnGroupToggled(ChannelGroup group)
    {
        _settings.CollapsedCategories.RemoveAll(k => string.Equals(k, group.Key, StringComparison.OrdinalIgnoreCase));
        if (!group.IsExpanded)
        {
            _settings.CollapsedCategories.Add(group.Key);
        }

        _save(_settings);
    }

    public ObservableCollection<MessageItem> Messages { get; } = [];

    public ObservableCollection<VoiceChannelItem> Voice { get; } = [];

    public ObservableCollection<JobItem> Jobs { get; } = [];

    public ObservableCollection<SummaryLine> AccountLines { get; } = [];

    public ObservableCollection<ToastItem> Toasts { get; } = [];

    // ---- sign-in -------------------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand))]
    private string _serverUrl;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowLogin), nameof(ShowMeTab))]
    private bool _signedIn;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand))]
    private bool _working;

    [ObservableProperty]
    private string? _loginMessage;

    public bool ShowLogin => !SignedIn;

    [ObservableProperty]
    private string _who = "";

    // ---- status bar ----------------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLive))]
    private string _status = "OFFLINE";

    public bool IsLive => Status == "LIVE";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeText), nameof(SiteTabNote))]
    private bool _clickThrough;

    /// <summary>The show/hide key, for the island (e.g. "F9").</summary>
    public string HideKeyName => KeyName(_settings.HideKey);

    public string ModeText => (ClickThrough ? "Click-through" : "Interactive") + $" · {KeyName(_settings.ToggleKey)}  ·  Hide {KeyName(_settings.HideKey)}";

    // ---- tabs ----------------------------------------------------------------------------------------------------

    [ObservableProperty]
    private int _tab;

    [ObservableProperty]
    private bool _hasComms;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowJobsTab))]
    private bool _hasJobs;

    /// <summary>The Jobs tab is switched off in the overlay for now. Set to true to bring it back.</summary>
    public static readonly bool JobsTabEnabled = false;

    public bool ShowJobsTab => JobsTabEnabled && HasJobs;

    /// <summary>The Me tab (credits, rank, treasury...) is switched off in the overlay for now. True brings it back.</summary>
    public static readonly bool MeTabEnabled = false;

    public bool ShowMeTab => MeTabEnabled && SignedIn;

    /// <summary>Where to land after signing in: the first tab that's switched on.</summary>
    private int FirstTab => HasComms ? CommsTab : ShowJobsTab ? JobsTab : ShowMeTab ? AccountTab : HasPortal ? PortalTab : CommsTab;

    [ObservableProperty]
    private bool _hasAccount;

    [ObservableProperty]
    private string _unreadBadge = "";

    /// <summary>"@2": pings waiting for you (red on the island).</summary>
    [ObservableProperty]
    private string _mentionBadge = "";

    /// <summary>How long pop-ups stay (footer POP button, or tray menu → Pop-up time).</summary>
    public int PopupSeconds
    {
        get => _settings.PopupSeconds;
        set
        {
            _settings.PopupSeconds = Math.Clamp(value, 2, 120);
            _save(_settings);
            OnPropertyChanged();
            OnPropertyChanged(nameof(PopupText));
        }
    }

    public string PopupText => $"{PopupSeconds}s";

    /// <summary>The footer's POP button: the next choice (5, 8, 12, 20, 30 seconds, then round again).</summary>
    [RelayCommand]
    private void NextPopupTime()
    {
        var choices = OverlaySettings.PopupChoices;
        PopupSeconds = choices.FirstOrDefault(c => c > PopupSeconds, choices[0]);
    }

    /// <summary>Sounds at all; unticked is "Mute all sounds".</summary>
    public bool Sounds
    {
        get => _settings.Sounds;
        set
        {
            _settings.Sounds = value;
            _save(_settings);
            OnPropertyChanged();
            OnPropertyChanged(nameof(MuteAllSounds));
        }
    }

    public bool MentionSound
    {
        get => _settings.MentionSound;
        set
        {
            _settings.MentionSound = value;
            _save(_settings);
            OnPropertyChanged();
        }
    }

    public bool BellSound
    {
        get => _settings.BellSound;
        set
        {
            _settings.BellSound = value;
            _save(_settings);
            OnPropertyChanged();
            OnPropertyChanged(nameof(MuteBellSounds));
        }
    }

    /// <summary>Footer 🔔 mute: silences 🔔 channels; @mentions still ring.</summary>
    public bool MuteBellSounds
    {
        get => !BellSound;
        set => BellSound = !value;
    }

    /// <summary>Footer ALL mute: silences everything, mentions included.</summary>
    public bool MuteAllSounds
    {
        get => !Sounds;
        set => Sounds = !value;
    }

    /// <summary>
    /// The sound a pop-up makes, if any. Mentions and 🔔 channels each have their own; "Mute 🔔 channel sounds" leaves
    /// mentions ringing, "Mute all sounds" silences both.
    /// </summary>
    public static byte[]? SoundFor(Toast toast, OverlaySettings settings) =>
        !toast.Important || !settings.Sounds ? null
        : toast.Mention ? (settings.MentionSound ? Chimes.Mention : null)
        : settings.BellSound ? Chimes.Bell : null;

    [ObservableProperty]
    private string _jobsBadge = "";

    [ObservableProperty]
    private bool _noJobs = true;

    // ---- comms ---------------------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanType), nameof(DraftHint), nameof(Topic), nameof(IsLoud))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand), nameof(LoadOlderCommand))]
    private ChannelItem? _selectedChannel;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _draft = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private bool _sending;

    [ObservableProperty]
    private string? _commsError;

    public bool CanType => SelectedChannel?.Channel.CanSend == true;

    // ---- @ mention popup ---------------------------------------------------------------------------------------------

    /// <summary>Who matches the "@na" being typed; picking one puts "@username" in the message, which pings them in Discord.</summary>
    public ObservableCollection<MentionItem> MentionSuggestions { get; } = [];

    [ObservableProperty]
    private bool _isMentionOpen;

    /// <summary>A name was picked: the view puts the caret here.</summary>
    public event Action<int>? MentionInserted;

    private (int Start, string Query)? _mention;
    private int _mentionCaret;
    private CancellationTokenSource? _mentionLookup;

    /// <summary>The message box changed or its caret moved: open, update or close the popup.</summary>
    public void DraftEdited(string? text, int caret)
    {
        _mentionCaret = caret;
        var found = CanType ? MentionDraft.Find(text, caret) : null;
        if (found is null || _api is not { } api || SelectedChannel is not { } channel)
        {
            CloseMentions();
            return;
        }

        if (_mention == found)
        {
            return;
        }

        _mention = found;
        _mentionLookup?.Cancel();
        var lookup = _mentionLookup = new CancellationTokenSource();
        _ = LookUpMentionsAsync(api, channel.Id, found.Value.Query, lookup.Token);
    }

    private async Task LookUpMentionsAsync(OrgApi api, string channelId, string query, CancellationToken ct)
    {
        try
        {
            await Task.Delay(query.Length == 0 ? 0 : 120, ct); // let a quick typist finish the word
            var people = await api.GetMentionSuggestionsAsync(channelId, query, ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            MentionSuggestions.Clear();
            foreach (var person in people)
            {
                MentionSuggestions.Add(new MentionItem(person, PickMention));
            }

            if (MentionSuggestions.Count > 0)
            {
                MentionSuggestions[0].IsHighlighted = true;
            }

            IsMentionOpen = MentionSuggestions.Count > 0;
        }
        catch (Exception e) when (e is OperationCanceledException or HttpRequestException or System.Text.Json.JsonException or SignedOutException)
        {
            // the popup just doesn't show; sending still works
        }
    }

    public void CloseMentions()
    {
        _mentionLookup?.Cancel();
        _mention = null;
        IsMentionOpen = false;
        MentionSuggestions.Clear();
    }

    /// <summary>Up/Down in the popup (wraps around).</summary>
    public void MoveMention(int by)
    {
        if (MentionSuggestions.Count == 0)
        {
            return;
        }

        var i = MentionSuggestions.ToList().FindIndex(m => m.IsHighlighted);
        var next = ((i < 0 ? 0 : i + by) % MentionSuggestions.Count + MentionSuggestions.Count) % MentionSuggestions.Count;
        for (var k = 0; k < MentionSuggestions.Count; k++)
        {
            MentionSuggestions[k].IsHighlighted = k == next;
        }
    }

    /// <summary>Tab or Enter: takes the highlighted name.</summary>
    public bool AcceptMention()
    {
        if (!IsMentionOpen || (MentionSuggestions.FirstOrDefault(m => m.IsHighlighted) ?? MentionSuggestions.FirstOrDefault()) is not { } item)
        {
            return false;
        }

        PickMention(item);
        return true;
    }

    private void PickMention(MentionItem item)
    {
        if (_mention is not { } mention)
        {
            return;
        }

        var (text, caret) = MentionDraft.Insert(Draft, mention.Start, Math.Min(_mentionCaret, Draft.Length), item.Member.Username);
        CloseMentions();
        Draft = text;
        MentionInserted?.Invoke(caret);
    }

    public string DraftHint => SelectedChannel is null ? "Pick a channel" :
        CanType ? $"Message #{SelectedChannel.Channel.Name}" : "You can't post in this channel";

    public string? Topic => SelectedChannel?.Channel.Topic;

    public bool IsLoud
    {
        get => SelectedChannel is { } c && State.LoudChannels.Contains(c.Id);
        set
        {
            if (SelectedChannel is not { } c)
            {
                return;
            }

            if (value)
            {
                State.LoudChannels.Add(c.Id);
            }
            else
            {
                State.LoudChannels.Remove(c.Id);
            }

            _settings.LoudChannels = State.LoudChannels.ToList();
            _save(_settings);
            OnPropertyChanged();
        }
    }

    // ---- account -------------------------------------------------------------------------------------------------

    [ObservableProperty]
    private string _level = "";

    [ObservableProperty]
    private double _levelProgress;

    [ObservableProperty]
    private string _levelHint = "";

    [ObservableProperty]
    private bool _hasLevel;

    /// <summary>Called by the window once it's on screen.</summary>
    public async Task StartAsync()
    {
        if (_settings.Server is not null && _settings.Token is { } token)
        {
            await ConnectAsync(_settings.Server, token);
        }
    }

    // Sign in can always be pressed again while the browser is open: a sign-in that went wrong in the browser (or a
    // tab closed by mistake) doesn't leave the overlay stuck waiting until it times out.
    private bool CanSignIn() => OverlaySettings.Normalize(ServerUrl).Length > 0;

    private CancellationTokenSource? _signIn;

    /// <summary>The sign-in button's label: "Try again" while an earlier sign-in is still waiting for the browser.</summary>
    public string SignInLabel => Working ? "Try again" : "Sign in with Discord";

    partial void OnWorkingChanged(bool value) => OnPropertyChanged(nameof(SignInLabel));

    [RelayCommand]
    private void CancelSignIn()
    {
        _signIn?.Cancel();
        LoginMessage = "Sign-in cancelled.";
    }

    [RelayCommand(CanExecute = nameof(CanSignIn))]
    private async Task SignInAsync()
    {
        _settings.ServerUrl = OverlaySettings.Normalize(ServerUrl);
        ServerUrl = _settings.ServerUrl;
        if (_settings.Server is not { } server)
        {
            LoginMessage = "That doesn't look like a web address. Ask your org's admin for the bot's address.";
            return;
        }

        _signIn?.Cancel(); // an earlier attempt still waiting for the browser gives way to this one
        var attempt = _signIn = new CancellationTokenSource();
        Working = true;
        try
        {
            using var login = new LoopbackLogin(server);
            LoginMessage = "Your browser opened: sign in with Discord there, then come back.";
            LoopbackLogin.OpenInBrowser(login.LoginUrl);
            var token = await login.WaitForTokenAsync(TimeSpan.FromMinutes(5), attempt.Token);
            _settings.Token = token;
            _save(_settings);
            await ConnectAsync(server, token);
        }
        catch (OperationCanceledException) when (attempt.IsCancellationRequested)
        {
            // Replaced by a newer attempt, or cancelled: that one says what's going on.
        }
        catch (Exception e)
        {
            if (_signIn == attempt)
            {
                LoginMessage = e switch
                {
                    TimeoutException or SignInFailedException => e.Message,
                    _ => $"Sign-in didn't work: {e.Message}",
                };
            }
        }
        finally
        {
            if (_signIn == attempt)
            {
                _signIn = null;
                Working = false;
            }

            attempt.Dispose();
        }
    }

    [RelayCommand]
    private void SignOut()
    {
        _settings.Token = null;
        _save(_settings);
        Disconnect("Signed out.");
    }

    public async Task ConnectAsync(Uri server, string token)
    {
        Disconnect(null);
        var session = _session = new CancellationTokenSource();
        var http = _httpFactory();
        http.BaseAddress ??= server;
        _api = new OrgApi(http);
        _api.SignIn(token);
        Working = true;
        LoginMessage = "Connecting…";
        try
        {
            State.Me = await _api.GetMeAsync(session.Token) ?? throw new SignedOutException();
            Who = State.Me.Name ?? "member";
            SignedIn = true;
            LoginMessage = null;
            await ReloadAsync(session.Token);
            if (Tab == SignInTab)
            {
                Tab = FirstTab;
            }

            var feed = new LiveFeed(_connect);
            feed.FrameReceived += frame => Dispatcher.UIThread.Post(() => OnFrame(frame));
            feed.StateChanged += state => Dispatcher.UIThread.Post(() => OnFeedState(state));
            _ = feed.RunAsync(server, token, session.Token);
        }
        catch (SignedOutException)
        {
            _settings.Token = null;
            _save(_settings);
            Disconnect("Your sign-in has expired. Sign in again.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            Disconnect($"Can't reach the bot at {server.Host}. Is it running? ({e.Message})");
        }
        finally
        {
            Working = false;
        }
    }

    public void Shutdown()
    {
        _session?.Cancel();
        _updates?.Cancel();
    }

    // ---- updates ---------------------------------------------------------------------------------------------------

    private CancellationTokenSource? _updates;

    /// <summary>This overlay's version, shown in the footer.</summary>
    public string VersionText => $"v{Updater.RunningVersion}";

    /// <summary>"Update 1.2.0 ready: restart" once a new version has been downloaded.</summary>
    [ObservableProperty]
    private string? _updateText;

    [ObservableProperty]
    private bool _updateReady;

    /// <summary>The app restarts into the new version when this fires.</summary>
    public event Action? RestartRequested;

    [RelayCommand]
    private void RestartToUpdate() => RestartRequested?.Invoke();

    /// <summary>
    /// Looks for a new version shortly after start and then every few hours, and downloads it in the background. It
    /// runs from the next start; <see cref="UpdateReady"/> offers to restart now. Problems (no internet, GitHub busy)
    /// are tried again later and never get in the way.
    /// </summary>
    public void StartUpdates(Updater updater, TimeSpan? firstDelay = null, TimeSpan? every = null)
    {
        _updates?.Cancel();
        _updater = updater;
        var stop = _updates = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(firstDelay ?? TimeSpan.FromSeconds(20), stop.Token);
                // Keeps looking even once an update is waiting: a newer release replaces it before the restart.
                while (!stop.IsCancellationRequested && await CheckForUpdatesAsync(manual: false, stop.Token))
                {
                    await Task.Delay(every ?? UpdateInterval, stop.Token);
                }
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    /// <summary>How often a running overlay looks for a new version.</summary>
    public static readonly TimeSpan UpdateInterval = TimeSpan.FromMinutes(30);

    private Updater? _updater;
    private int _checkingForUpdates;

    /// <summary>"Check for updates" in the tray: looks now and says what it found.</summary>
    public bool CanCheckForUpdates => _updater is not null;

    public void CheckForUpdatesNow() => _ = Task.Run(() => CheckForUpdatesAsync(manual: true, _updates?.Token ?? CancellationToken.None));

    /// <summary>The version downloaded and waiting for a restart, if any.</summary>
    private Version? _staged;

    /// <summary>Looks for a new version and downloads it. False once updating can't work here (stop looking).</summary>
    private async Task<bool> CheckForUpdatesAsync(bool manual, CancellationToken ct)
    {
        void Say(string? text) => Avalonia.Threading.Dispatcher.UIThread.Post(() => UpdateText = text);
        string Waiting() => $"Update {_staged} ready: restart";
        if (_updater is not { } updater)
        {
            return false;
        }

        if (Interlocked.Exchange(ref _checkingForUpdates, 1) == 1)
        {
            if (manual && !UpdateReady)
            {
                Say("Already checking for updates…");
            }

            return true;
        }

        try
        {
            if (manual && !UpdateReady)
            {
                Say("Checking for updates…");
            }

            if (await updater.CheckAsync(ct) is not { } update || (_staged is { } staged && update.Version <= staged))
            {
                if (manual)
                {
                    Say(_staged is null ? $"Up to date (v{updater.Current})" : Waiting());
                }

                return true;
            }

            if (!UpdateReady)
            {
                Say($"Downloading {update.Version}…");
            }

            await updater.InstallAsync(update, ct, replaceStaged: _staged is not null);
            _staged = update.Version;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                UpdateText = Waiting();
                UpdateReady = true;
            });
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException
                                      or TaskCanceledException && !ct.IsCancellationRequested)
        {
            if (e is UnauthorizedAccessException)
            {
                Say(e.Message);
                return false; // can't write next to itself: say so once, don't keep trying
            }

            Say(UpdateReady ? Waiting() : manual
                ? e is HttpRequestException { StatusCode: not null } ? $"Couldn't check for updates: {e.Message}" : "Couldn't reach GitHub to check for updates"
                : null);
            return true;
        }
        finally
        {
            Interlocked.Exchange(ref _checkingForUpdates, 0);
        }
    }

    private void Disconnect(string? message)
    {
        _session?.Cancel();
        _session = null;
        _api?.Http.Dispose();
        _api = null;
        SignedIn = false;
        HasComms = false;
        HasJobs = false;
        HasAccount = false;
        if (Tab < PortalTab)
        {
            Tab = SignInTab; // the website tabs work without the bot, so they stay put
        }

        Status = "OFFLINE";
        LoginMessage = message;
        Channels.Clear();
        Messages.Clear();
        Voice.Clear();
        Jobs.Clear();
        AccountLines.Clear();
    }

    /// <summary>Fetches everything again (after sign-in, and when features are switched on or off).</summary>
    private async Task ReloadAsync(CancellationToken ct)
    {
        var api = _api!;
        State.Addons = await api.GetAddonsAsync(ct);
        HasComms = State.IsOn("overlay");
        HasJobs = State.IsOn("jobs");
        HasAccount = State.IsOn("accounts") || State.IsOn("treasury") || State.IsOn("bonds") || State.IsOn("stocks");

        if (HasComms)
        {
            State.SetChannels(await api.GetChannelsAsync(ct));
            State.SetVoice(await api.GetVoiceAsync(ct));
        }
        else
        {
            State.SetChannels([]);
            State.SetVoice([]);
        }

        State.SetJobs(ShowJobsTab ? await api.GetOpenJobsAsync(ct) : []);
        await RefreshMemberAsync(ct);

        var previous = SelectedChannel?.Id ?? _settings.LastChannelId;
        Channels.ReplaceWith(State.Channels.Select(c => new ChannelItem(c) { Unread = State.UnreadIn(c.Id) }));
        SelectedChannel = Channels.FirstOrDefault(c => c.Id == previous) ?? Channels.FirstOrDefault();
        UpdateVoice();
        UpdateJobs();
        if (!HasComms && Tab is CommsTab or VoiceTab)
        {
            Tab = FirstTab;
        }
    }

    /// <summary>The member's own numbers: credits, level, treasury, IOUs, stocks.</summary>
    private async Task RefreshMemberAsync(CancellationToken ct)
    {
        if (!MeTabEnabled)
        {
            return; // nothing on screen uses these numbers while the Me tab is off
        }

        var api = _api!;
        State.Account = State.IsOn("accounts") ? await api.GetAccountAsync(ct) : null;
        State.Treasury = State.IsOn("treasury") ? await api.GetTreasuryAsync(ct) : null;
        State.Bonds = State.IsOn("bonds") ? await api.GetBondsAsync(ct) : [];
        State.Market = State.IsOn("stocks") ? await api.GetMarketAsync(ct) : null;
        State.Holding = State.IsOn("stocks") ? await api.GetHoldingAsync(ct) : null;
        UpdateAccount();
    }

    private void OnFeedState(FeedState state)
    {
        Status = state switch
        {
            FeedState.Live => "LIVE",
            FeedState.Connecting => "CONNECTING…",
            FeedState.Reconnecting => "RECONNECTING…",
            _ => "OFFLINE",
        };

        if (state == FeedState.SignedOut)
        {
            _settings.Token = null;
            _save(_settings);
            Disconnect("Your sign-in has expired. Sign in again.");
        }
        else if (state == FeedState.Live && _session is { } session)
        {
            // Anything could have happened while the connection was down.
            _ = SafeAsync(() => ReloadAsync(session.Token));
        }
    }

    public void OnFrame(Frame frame)
    {
        var result = State.Apply(frame);
        if (result.Changed.HasFlag(Changed.Messages) && frame.Data.TryGetProperty("channelId", out var channel) &&
            channel.GetString() == SelectedChannel?.Id)
        {
            ShowMessages();
        }

        if (result.Changed.HasFlag(Changed.Unread))
        {
            UpdateUnread();
        }

        if (result.Changed.HasFlag(Changed.Voice))
        {
            UpdateVoice();
        }

        if (result.Changed.HasFlag(Changed.Jobs))
        {
            UpdateJobs();
        }

        if ((result.Changed & (Changed.Treasury | Changed.Account | Changed.Market)) != 0)
        {
            UpdateAccount();
        }

        if (result.Changed.HasFlag(Changed.NeedsRefresh))
        {
            QueueRefresh(frame);
        }

        if (result.Changed.HasFlag(Changed.ChannelList))
        {
            QueueChannelReload();
        }

        if (result.Toast is { } toast)
        {
            ShowToast(toast);
        }
    }

    private void QueueRefresh(Frame frame)
    {
        if (_refreshQueued || _session is not { } session)
        {
            return;
        }

        _refreshQueued = true;
        var addonChange = frame.Data.TryGetProperty("type", out var t) && t.GetString() is "addon.enabled" or "addon.disabled";
        _ = SafeAsync(async () =>
        {
            await Task.Delay(500, session.Token); // several events often arrive together
            _refreshQueued = false;
            await (addonChange ? ReloadAsync(session.Token) : RefreshMemberAsync(session.Token));
        });
    }

    private bool _channelReloadQueued;

    private void QueueChannelReload()
    {
        if (_channelReloadQueued || _session is not { } session || _api is not { } api)
        {
            return;
        }

        _channelReloadQueued = true;
        _ = SafeAsync(async () =>
        {
            try
            {
                await Task.Delay(300, session.Token);
                await ReloadChannelsAsync(api, session.Token);
            }
            finally
            {
                _channelReloadQueued = false;
            }
        });
    }

    /// <summary>Fetches the channel and voice lists again and redraws them, keeping the open channel and unread counts.</summary>
    private async Task ReloadChannelsAsync(OrgApi api, CancellationToken ct)
    {
        if (!HasComms)
        {
            return;
        }

        State.SetChannels(await api.GetChannelsAsync(ct));
        State.SetVoice(await api.GetVoiceAsync(ct));
        var keep = SelectedChannel?.Id;
        var items = State.Channels.Select(c => new ChannelItem(c) { Unread = State.UnreadIn(c.Id) }).ToList();
        Channels.ReplaceWith(items);
        SelectedChannel = items.FirstOrDefault(c => c.Id == keep) ?? items.FirstOrDefault();
        if (keep is not null && SelectedChannel?.Id != keep)
        {
            CommsError = "That channel was deleted or you can no longer see it.";
        }

        UpdateUnread();
        UpdateVoice();
    }

    partial void OnSelectedChannelChanged(ChannelItem? oldValue, ChannelItem? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        if (newValue is not null)
        {
            newValue.IsSelected = true;
            if (ChannelGroups.FirstOrDefault(g => g.Channels.Contains(newValue)) is { IsExpanded: false } group)
            {
                group.ToggleCommand.Execute(null); // open the category of the channel being shown
            }

        }

        OnPropertyChanged(nameof(ChannelTitle));
        RebuildSections();
    }

    partial void OnSelectedChannelChanged(ChannelItem? value)
    {
        CommsError = null;
        CloseMentions();
        State.Select(value?.Id);
        if (value is null)
        {
            Messages.Clear();
            return;
        }

        value.Unread = 0;
        UpdateUnread();
        _settings.LastChannelId = value.Id;
        _save(_settings);
        ShowMessages();
        if (!State.HasHistory(value.Id) && _api is { } api && _session is { } session)
        {
            _ = SafeAsync(async () =>
            {
                State.AddHistory(value.Id, await api.GetMessagesAsync(value.Id, ct: session.Token));
                if (SelectedChannel == value)
                {
                    ShowMessages();
                }
            });
        }
    }

    private bool CanSend() => CanType && !Sending && Draft.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        if (_api is not { } api || SelectedChannel is not { } channel)
        {
            return;
        }

        Sending = true;
        CommsError = null;
        try
        {
            var result = await api.SendMessageAsync(channel.Id, Draft.Trim());
            if (result.Succeeded)
            {
                CloseMentions();
                Draft = "";
            }
            else
            {
                CommsError = result.Error;
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            CommsError = "Couldn't send: the bot isn't answering.";
        }
        finally
        {
            Sending = false;
        }
    }

    private bool CanLoadOlder() => SelectedChannel is not null;

    [RelayCommand(CanExecute = nameof(CanLoadOlder))]
    private async Task LoadOlderAsync()
    {
        if (_api is not { } api || SelectedChannel is not { } channel)
        {
            return;
        }

        var oldest = State.MessagesIn(channel.Id).FirstOrDefault()?.Id;
        await SafeAsync(async () =>
        {
            State.AddHistory(channel.Id, await api.GetMessagesAsync(channel.Id, oldest));
            ShowMessages();
        });
    }

    /// <summary>✕ on a pop-up: puts it away now, without opening the channel (it stays unread).</summary>
    [RelayCommand]
    private void DismissToast()
    {
        if (IslandToast is { } toast)
        {
            Toasts.Remove(toast);
            IslandToast = null;
        }
    }

    [RelayCommand]
    private void OpenToast(ToastItem? toast)
    {
        if (toast is null)
        {
            return;
        }

        Toasts.Remove(toast);
        if (IslandToast == toast)
        {
            IslandToast = null;
        }

        if (toast.Toast.ChannelId is { } id && Channels.FirstOrDefault(c => c.Id == id) is { } channel)
        {
            Tab = CommsTab;
            SelectedChannel = channel;
        }
    }

    [RelayCommand]
    private Task RefreshAsync() => _session is { } session ? SafeAsync(() => ReloadAsync(session.Token)) : Task.CompletedTask;

    private void ShowMessages()
    {
        if (SelectedChannel is not { } channel)
        {
            return;
        }

        var items = new List<MessageItem>();
        Message? previous = null;
        foreach (var message in State.MessagesIn(channel.Id))
        {
            var continues = previous is not null && previous.AuthorId == message.AuthorId &&
                            message.Timestamp - previous.Timestamp < TimeSpan.FromMinutes(5);
            items.Add(new MessageItem(message, State.Mentions(message), continues));
            previous = message;
        }

        Messages.ReplaceWith(items);
        MessagesChanged?.Invoke();
    }

    /// <summary>Raised after the message list is redrawn (the window scrolls to the bottom).</summary>
    public event Action? MessagesChanged;

    private void UpdateUnread()
    {
        foreach (var channel in Channels)
        {
            channel.Unread = State.UnreadIn(channel.Id);
            channel.Mentioned = State.MentionedIn(channel.Id);
        }

        UnreadBadge = State.TotalUnread switch { 0 => "", > 99 => "99+", var n => n.ToString() };
        MentionBadge = State.TotalMentions switch { 0 => "", > 99 => "@99+", var n => "@" + n };
        RebuildSections();
    }

    private void UpdateVoice() =>
        Voice.ReplaceWith(State.Voice.Select(v => new VoiceChannelItem(v, State.Me?.Id, JoinVoiceAsync, LeaveVoiceAsync)));

    /// <summary>
    /// Join: if you're already in voice the bot moves you there straight away; otherwise the channel opens in your
    /// Discord app, where it connects (the overlay itself carries no audio).
    /// </summary>
    private async Task JoinVoiceAsync(VoiceChannelItem voice)
    {
        if (_api is not { } api)
        {
            return;
        }

        voice.Busy = true;
        voice.Note = null;
        try
        {
            var result = await api.JoinVoiceAsync(voice.Id);
            if (result is null)
            {
                voice.Note = "You can't join that channel.";
            }
            else if (result.Moved)
            {
                voice.Note = result.Note; // the live feed shows you arriving
            }
            else
            {
                OpenLink(result.Url);
                // Discord only lets you connect yourself: once you're in any voice channel, JOIN moves you directly.
                voice.Note = result.Note ?? "You're not in voice yet, so it's open in Discord: click Join Voice there. After that, JOIN here moves you straight across.";
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            voice.Note = "The bot isn't answering. Try again in a moment.";
        }
        finally
        {
            voice.Busy = false;
        }
    }

    /// <summary>Leave: the bot disconnects you from voice.</summary>
    private async Task LeaveVoiceAsync(VoiceChannelItem voice)
    {
        if (_api is not { } api)
        {
            return;
        }

        voice.Busy = true;
        voice.Note = null;
        try
        {
            var result = await api.LeaveVoiceAsync();
            voice.Note = result is null ? "Couldn't leave from here: leave from Discord." : result.Note; // the live feed shows you going
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            voice.Note = "The bot isn't answering. Try again in a moment.";
        }
        finally
        {
            voice.Busy = false;
        }
    }

    /// <summary>Opens a link (a discord:// one opens the Discord app). Replaceable for tests.</summary>
    public Action<string> OpenLink { get; set; } = url =>
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
        }
    };

    private void UpdateJobs()
    {
        var level = State.Account?.Level;
        Jobs.ReplaceWith(State.OpenJobs.Select(j => new JobItem(j, State.Me?.Id, level, JoinAsync, LeaveAsync)));
        JobsBadge = Jobs.Count == 0 ? "" : Jobs.Count.ToString();
        NoJobs = Jobs.Count == 0;
    }

    private Task JoinAsync(JobItem job) => JobActionAsync(job, (api, id) => api.JoinJobAsync(id));

    private Task LeaveAsync(JobItem job) => JobActionAsync(job, (api, id) => api.LeaveJobAsync(id));

    private async Task JobActionAsync(JobItem job, Func<OrgApi, string, Task<ApiResult>> action)
    {
        if (_api is not { } api)
        {
            return;
        }

        job.Busy = true;
        job.Error = null;
        try
        {
            var result = await action(api, job.Id);
            if (!result.Succeeded)
            {
                job.Error = result.Error;
            }

            // On success the live feed sends the updated job, which redraws the list.
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            job.Error = "The bot isn't answering. Try again in a moment.";
        }
        finally
        {
            job.Busy = false;
        }
    }

    private void UpdateAccount()
    {
        var lines = new List<SummaryLine>();
        if (State.Account is { } account)
        {
            lines.Add(new("ORG CREDITS", $"{account.Credits:N0}", "From jobs and IOUs"));
            lines.Add(new("REPUTATION", $"{account.Reputation:N0}", "Earned by finishing jobs"));
            Level = $"Level {account.Level} · {account.Tier}";
            // Reputation needed per level = (reputation + still needed) / (level + 1).
            var span = Math.Max(1, (account.Reputation + account.ReputationToNextLevel) / Math.Max(1, account.Level + 1));
            LevelProgress = Math.Clamp(1.0 - account.ReputationToNextLevel / (double)span, 0, 1);
            LevelHint = $"{account.ReputationToNextLevel:N0} reputation to level {account.Level + 1}";
            HasLevel = true;
        }
        else
        {
            HasLevel = false;
        }

        if (State.Bonds.Count > 0)
        {
            lines.Add(new("IOUS OWED", $"{State.Bonds.Sum(b => b.Amount):N0}", $"{State.Bonds.Count} IOU(s) · cash in via Discord"));
        }

        if (State.Holding is { Shares: > 0 } holding && State.Market is { } market)
        {
            lines.Add(new("STOCKS", $"{holding.Shares:N0}", $"Worth ~{holding.Shares * market.Price:N0} aUEC" +
                                                             (holding.Locked > 0 ? $" · {holding.Locked:N0} cashing out" : "")));
        }

        if (State.Market is { } m)
        {
            lines.Add(new("STOCK PRICE", $"{m.Price:N0}", $"{(m.ChangeTodayBps >= 0 ? "▲" : "▼")} {Math.Abs(m.ChangeTodayBps) / 100.0:0.00}% today"));
        }

        if (State.Treasury is { } treasury)
        {
            lines.Add(new("ORG TREASURY", $"{treasury.Balance:N0}", "aUEC"));
        }

        AccountLines.ReplaceWith(lines);
    }

    private void ShowToast(Toast toast)
    {
        if (toast.SoundOnly)
        {
            if (SoundFor(toast, _settings) is { } only)
            {
                WindowsOverlay.Play(only);
            }

            return;
        }

        var item = new ToastItem(toast);
        if (toast.ChannelId is { } channelId)
        {
            // One pop-up per channel: a newer message replaces the one before, so a busy channel doesn't flood the screen.
            foreach (var older in Toasts.Where(t => t.Toast.ChannelId == channelId && !t.Important).ToList())
            {
                Toasts.Remove(older);
            }
        }

        Toasts.Insert(0, item);
        while (Toasts.Count > 4)
        {
            Toasts.RemoveAt(Toasts.Count - 1);
        }

        if (SoundFor(toast, _settings) is { } sound)
        {
            WindowsOverlay.Play(sound);
        }

        var shownFor = TimeSpan.FromSeconds(Math.Clamp(_settings.PopupSeconds, 2, 120));
        DispatcherTimer.RunOnce(() => Toasts.Remove(item), shownFor);
        IslandToast = item;
        DispatcherTimer.RunOnce(() =>
        {
            if (IslandToast == item)
            {
                IslandToast = null;
            }
        }, shownFor);
    }

    private async Task SafeAsync(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (OperationCanceledException)
        {
        }
        catch (SignedOutException)
        {
            _settings.Token = null;
            _save(_settings);
            Disconnect("Your sign-in has expired. Sign in again.");
        }
        catch (HttpRequestException)
        {
            Status = "RECONNECTING…"; // the feed reconnects and reloads by itself
        }
    }

    private static string KeyName(int vk) => vk is >= 0x70 and <= 0x87 ? $"F{vk - 0x6F}" : $"KEY {vk}";
}
