using System.Net;
using System.Text;
using System.Text.Json;
using OrgBot.Overlay.Client;

namespace OrgBot.Overlay.Tests;

/// <summary>The overlay app's non-UI half: its state, sign-in and settings.</summary>
public sealed class OverlayClientTests : IDisposable
{
    private readonly string _dataDirectory = Directory.CreateTempSubdirectory("orgbot-overlay-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dataDirectory, recursive: true); } catch (IOException) { }
    }

    private static Frame F(string json) => LiveFeed.Parse(Encoding.UTF8.GetBytes(json))!;

    private static string Msg(string id, string channel, string author, string content) =>
        $$$"""{"type":"message.created","data":{"id":"{{{id}}}","channelId":"{{{channel}}}","authorId":"{{{author}}}","authorName":"Pilot {{{author}}}","avatarUrl":"","content":"{{{content}}}","timestamp":"2026-12-04T20:00:00Z","isBot":false,"viaOverlay":false,"attachments":[],"embeds":[]}}""";

    private static string JobEvent(string type, string job) =>
        "{\"type\":\"org.event\",\"data\":{\"source\":\"jobs\",\"type\":\"" + type + "\",\"data\":{\"job\":" + job + "}}}";

    private static OverlayState NewState()
    {
        var state = new OverlayState { Me = new Me("42", "Vex") };
        state.SetChannels([new Channel("1", "general", null, 0, true, null), new Channel("2", "ops", "Fleet", 1, true, null)]);
        state.AddHistory("1", []);
        state.Select("1");
        return state;
    }

    [Fact]
    public void New_messages_count_as_unread_except_in_the_open_channel_or_your_own()
    {
        var state = NewState();

        Assert.Equal(Changed.Messages | Changed.Unread, state.Apply(F(Msg("10", "1", "7", "hi"))).Changed);
        Assert.Single(state.MessagesIn("1"));
        Assert.True(state.Apply(F(Msg("11", "2", "7", "o7"))).Changed.HasFlag(Changed.Unread));
        state.Apply(F(Msg("12", "2", "42", "me in the overlay").Replace("\"viaOverlay\":false", "\"viaOverlay\":true")));
        Assert.Equal(1, state.UnreadIn("2"));          // sent from here: you've seen it
        Assert.Null(state.Apply(F(Msg("13", "2", "42", "me in Discord"))).Toast);
        Assert.Equal(2, state.UnreadIn("2"));          // typed in Discord: lights the channel, but no pop-up

        state.Select("2");
        Assert.Equal(0, state.TotalUnread);
        Assert.Equal(Changed.None, state.Apply(F(Msg("10", "1", "7", "hi"))).Changed); // duplicate
    }

    [Fact]
    public void While_the_overlay_is_hidden_the_open_channel_collects_unread_and_loud_pop_ups_too()
    {
        var state = NewState();
        state.LoudChannels.Add("1");
        state.Away = true;
        var result = state.Apply(F(Msg("10", "1", "7", "anyone on?")));
        Assert.Equal(1, state.UnreadIn("1"));
        Assert.NotNull(result.Toast);

        state.Away = false;
        state.Select("1"); // back on screen
        Assert.Equal(0, state.TotalUnread);
        Assert.True(state.Apply(F(Msg("11", "1", "7", "o7"))).Toast?.SoundOnly); // 🔔 still rings, no pop-up
    }

    [Theory]
    [InlineData("@Vex can you fly?", true)]
    [InlineData("@everyone form up", true)]
    [InlineData("vex is late", false)]
    [InlineData("hello", false)]
    public void Mentions_pop_up_with_a_sound(string content, bool pops)
    {
        var result = NewState().Apply(F(Msg("10", "2", "7", content)));
        Assert.Equal(pops, result.Toast is { Important: true });
        if (pops)
        {
            Assert.Equal("2", result.Toast!.ChannelId);
            Assert.Contains("#ops", result.Toast.Title);
        }
    }

    [Theory]
    [InlineData("\"mentionUserIds\":[\"42\"]", true)]                 // "@Vex" typed in Discord arrives as "@vex_sc"
    [InlineData("\"mentionUserIds\":[],\"mentionRoleIds\":[\"900\"]", true)]                // a role Vex has
    [InlineData("\"mentionUserIds\":[],\"mentionRoleIds\":[\"901\"]", false)]
    [InlineData("\"mentionUserIds\":[],\"mentionsEveryone\":true", true)]
    [InlineData("\"mentionUserIds\":[\"8\"]", false)]
    public void Mentions_from_Discord_use_who_the_bot_says_was_pinged(string field, bool pops)
    {
        var state = NewState();
        state.Apply(F("""{"type":"hello","data":{"userId":"42","name":"Vex","roleIds":["900"]}}"""));
        var frame = Msg("10", "2", "7", "@vex_sc you on?").Replace("\"embeds\":[]", "\"embeds\":[]," + field);
        Assert.Equal(pops, state.Apply(F(frame)).Toast is { Important: true });
    }

    [Fact]
    public void Mentioning_yourself_in_Discord_pings_and_marks_the_channel_and_plain_own_messages_only_light_it()
    {
        var state = NewState();
        var own = Msg("10", "2", "42", "just me").Replace("\"embeds\":[]", "\"embeds\":[],\"mentionUserIds\":[]");
        Assert.Null(state.Apply(F(own)).Toast);     // your own: lights the channel, no pop-up
        Assert.False(state.MentionedIn("2"));

        var ping = Msg("11", "2", "42", "@vex_sc test").Replace("\"embeds\":[]", "\"embeds\":[],\"mentionUserIds\":[\"42\"]");
        Assert.True(state.Apply(F(ping)).Toast?.Important);
        Assert.Equal(2, state.UnreadIn("2"));
        Assert.True(state.MentionedIn("2"));

        state.Select("2");
        Assert.False(state.MentionedIn("2"));
    }

    [Theory]
    [InlineData("hi @si", 6, 3, "si")]
    [InlineData("@", 1, 0, "")]
    [InlineData("hi @si there", 6, 3, "si")]
    [InlineData("mail me@si", 10, null, null)]   // an email address, not a mention
    [InlineData("hi @si there", 12, null, null)] // caret after the space
    [InlineData("", 0, null, null)]
    public void The_at_word_at_the_caret_opens_the_popup(string text, int caret, int? start, string? query)
    {
        var found = MentionDraft.Find(text, caret);
        Assert.Equal(start, found?.Start);
        Assert.Equal(query, found?.Query);
    }

    [Theory]
    [InlineData("hi @si", 3, 6, "hi @sielski666 ", 15)]
    [InlineData("hi @si there", 3, 6, "hi @sielski666 there", 15)]
    [InlineData("@sie and", 0, 2, "@sielski666 and", 12)]   // caret mid-word: the whole word is replaced
    public void Picking_a_name_swaps_in_the_username(string text, int start, int caret, string result, int newCaret) =>
        Assert.Equal((result, newCaret), MentionDraft.Insert(text, start, caret, "sielski666"));

    [Fact]
    public void Only_bell_channels_and_mentions_pop_up_everything_else_is_counted()
    {
        var state = NewState();
        Assert.Null(state.Apply(F(Msg("10", "2", "7", "anything"))).Toast);       // bell off: counted only
        Assert.Equal(1, state.UnreadIn("2"));

        state.LoudChannels.Add("2");
        Assert.Equal(new Toast("Pilot 7 in #ops", "again", true, "2"), state.Apply(F(Msg("13", "2", "7", "again"))).Toast);
        Assert.NotNull(state.Apply(F(Msg("11", "2", "42", "my own, typed in Discord"))).Toast);
        Assert.Null(state.Apply(F(Msg("15", "2", "42", "sent from here").Replace("\"viaOverlay\":false", "\"viaOverlay\":true"))).Toast);
        Assert.Null(state.Apply(F(Msg("12", "1", "7", "open channel, no bell"))).Toast);
        state.LoudChannels.Add("1");
        Assert.True(state.Apply(F(Msg("16", "1", "7", "open channel, bell on"))).Toast?.SoundOnly); // rings, no pop-up
        state.LoudChannels.Remove("1");

        state.LoudChannels.Clear();
        var ping = Msg("14", "2", "7", "@vex_sc").Replace("\"embeds\":[]", "\"embeds\":[],\"mentionUserIds\":[\"42\"]");
        Assert.True(state.Apply(F(ping)).Toast?.Important);                        // mentions always pop
        Assert.Equal(1, state.TotalMentions);
    }

    [Fact]
    public void Edits_and_deletes_change_the_history()
    {
        var state = NewState();
        state.Apply(F(Msg("10", "1", "7", "helo")));
        state.Apply(F(Msg("10", "1", "7", "hello").Replace("message.created", "message.updated")));
        Assert.Equal("hello", state.MessagesIn("1").Single().Content);
        state.Apply(F("""{"type":"message.deleted","data":{"id":"10","channelId":"1"}}"""));
        Assert.Empty(state.MessagesIn("1"));
    }

    [Fact]
    public void History_is_capped_and_older_pages_go_in_front()
    {
        var state = NewState();
        for (var i = 0; i < OverlayState.MessagesKept + 20; i++)
        {
            state.Apply(F(Msg((1000 + i).ToString(), "1", "7", "spam")));
        }

        Assert.Equal(OverlayState.MessagesKept, state.MessagesIn("1").Count);
        state.AddHistory("1", [new Message("5", "1", "7", "x", "", "old", DateTimeOffset.UnixEpoch, false, false, [], [])]);
        Assert.Equal("5", state.MessagesIn("1")[0].Id);
    }

    [Fact]
    public void Voice_moves_people_between_channels_and_tells_you_who_joined_yours()
    {
        var state = NewState();
        state.SetVoice([
            new VoiceChannel("v1", "Bridge", [new VoiceMember("42", "Vex", "", false, false)]),
            new VoiceChannel("v2", "Hangar", [new VoiceMember("7", "Kai", "", false, false)]),
        ]);

        var result = state.Apply(F("""{"type":"voice.updated","data":{"member":{"id":"7","name":"Kai","avatarUrl":"","muted":true,"deafened":false},"fromChannelId":"v2","toChannelId":"v1"}}"""));

        Assert.Equal(["42", "7"], state.Voice[0].Members.Select(m => m.Id));
        Assert.Empty(state.Voice[1].Members);
        Assert.True(state.Voice[0].Members[1].Muted);
        Assert.Equal("Kai joined Bridge", result.Toast?.Text);

        state.Apply(F("""{"type":"voice.updated","data":{"member":{"id":"7","name":"Kai","avatarUrl":"","muted":false,"deafened":false},"fromChannelId":"v1","toChannelId":null}}"""));
        Assert.Single(state.Voice[0].Members);
    }

    [Fact]
    public void Org_events_update_jobs_money_and_rank()
    {
        var state = NewState();
        const string job = """{"id":"5","title":"Cargo haul","description":null,"reward":90000,"crewSize":2,"postedBy":"7","status":"open","createdAt":"2026-12-04T20:00:00Z","crew":[],"kind":"job","area":"hauling","minLevel":0,"startsAt":null}""";

        var posted = state.Apply(F(JobEvent("job.posted", job)));
        Assert.Equal("New job", posted.Toast?.Title);
        Assert.Equal("Cargo haul", state.OpenJobs.Single().Title);

        var paid = job.Replace("\"open\"", "\"paid\"").Replace("\"crew\":[]", "\"crew\":[\"42\"]");
        var result = state.Apply(F(JobEvent("job.paid", paid)));
        Assert.Empty(state.OpenJobs);
        Assert.True(result.Changed.HasFlag(Changed.NeedsRefresh));
        Assert.True(result.Toast?.Important);

        state.Apply(F("""{"type":"org.event","data":{"source":"treasury","type":"treasury.updated","data":{"id":"1","kind":"deposit","delta":5,"balanceAfter":1500000,"actor":"7","note":null,"createdAt":"2026-12-04T20:00:00Z"}}}"""));
        Assert.Equal(1_500_000, state.Treasury?.Balance);

        state.Apply(F("""{"type":"org.event","data":{"source":"accounts","type":"account.changed","data":{"userId":"42","credits":45000,"reputation":120,"level":1,"tier":"🟩 Open (anyone)","reputationToNextLevel":80}}}"""));
        Assert.Equal(45_000, state.Account?.Credits);

        Assert.Equal("Level up!", state.Apply(F("""{"type":"org.event","data":{"source":"accounts","type":"account.level_up","data":{"userId":42,"fromLevel":0,"toLevel":1}}}""")).Toast?.Title);
    }

    [Fact]
    public void Channel_changes_ask_for_the_channel_list_again()
    {
        var result = NewState().Apply(F("""{"type":"channels.changed","data":{"reason":"channels"}}"""));
        Assert.Equal(Changed.ChannelList, result.Changed);
        Assert.Null(result.Toast);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"data":{}}""")]
    public void Garbage_frames_are_ignored(string json) => Assert.Null(LiveFeed.Parse(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void Frames_from_a_newer_bot_dont_crash_the_overlay()
    {
        Assert.Equal(FrameResult.Nothing, NewState().Apply(F("""{"type":"message.created","data":{"surprise":true}}""")));
        Assert.Equal(FrameResult.Nothing, NewState().Apply(F("""{"type":"something.new","data":1}""")));
    }

    [Theory]
    [InlineData("orgbot.example.com", "https://orgbot.example.com/")]
    [InlineData("localhost:5080", "http://localhost:5080/")]
    [InlineData(" https://bot.example.com/sub ", "https://bot.example.com/sub/")]
    [InlineData("", "")]
    public void Bot_addresses_are_tidied_up(string typed, string expected) => Assert.Equal(expected, OverlaySettings.Normalize(typed));

    [Fact]
    public void Settings_survive_a_restart_and_a_damaged_file_starts_fresh()
    {
        var path = Path.Combine(_dataDirectory, "settings.json");
        new OverlaySettings { ServerUrl = "https://bot.example.com/", Token = "secret", LoudChannels = ["2"] }.Save(path);

        var loaded = OverlaySettings.Load(path);
        Assert.Equal("secret", loaded.Token);
        Assert.DoesNotContain("\"secret\"", File.ReadAllText(path));
        Assert.Equal(["2"], loaded.LoudChannels);

        File.WriteAllText(path, "{ broken");
        Assert.Null(OverlaySettings.Load(path).Token);
    }

    [Fact]
    public async Task Sign_in_page_hands_the_token_from_the_browser_to_the_app()
    {
        using var login = new LoopbackLogin(new Uri("https://bot.example.com/"));
        Assert.Equal($"https://bot.example.com/auth/login?redirect={Uri.EscapeDataString($"http://127.0.0.1:{login.Port}/done")}",
            login.LoginUrl.AbsoluteUri);

        var waiting = login.WaitForTokenAsync(TimeSpan.FromSeconds(10));
        using var browser = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri($"http://127.0.0.1:{login.Port}/") };
        var page = await browser.GetStringAsync("done");
        Assert.Contains("fetch('/token'", page);
        Assert.Equal(HttpStatusCode.OK, (await browser.PostAsync("token", new StringContent("tok-123"))).StatusCode);
        Assert.Equal("tok-123", await waiting);
    }

    [Fact]
    public async Task A_sign_in_the_bot_refused_ends_at_once_with_its_reason()
    {
        using var login = new LoopbackLogin(new Uri("https://bot.example.com/"));
        var waiting = login.WaitForTokenAsync(TimeSpan.FromSeconds(10));
        using var browser = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri($"http://127.0.0.1:{login.Port}/") };
        Assert.Contains("fetch('/error'", await browser.GetStringAsync("done"));
        await browser.PostAsync("error", new StringContent("Sign-in isn't set up on this bot yet."));
        var failed = await Assert.ThrowsAsync<SignInFailedException>(() => waiting);
        Assert.Equal("Sign-in isn't set up on this bot yet.", failed.Message);
    }

    [Fact]
    public async Task A_waiting_sign_in_can_be_cancelled()
    {
        using var login = new LoopbackLogin(new Uri("https://bot.example.com/"));
        using var cancel = new CancellationTokenSource();
        var waiting = login.WaitForTokenAsync(TimeSpan.FromSeconds(10), cancel.Token);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }

    [Fact]
    public async Task Sign_in_gives_up_after_the_timeout()
    {
        using var login = new LoopbackLogin(new Uri("https://bot.example.com/"));
        await Assert.ThrowsAsync<TimeoutException>(() => login.WaitForTokenAsync(TimeSpan.FromMilliseconds(200)));
    }
}

public sealed class OverlayVisibilityTests
{
    [Theory]
    [InlineData(true, false, false, true, false)]  // hidden with the key: always hidden
    [InlineData(true, true, true, true, false)]
    [InlineData(false, true, true, false, false)]  // alt-tabbed out of a running game: hidden
    [InlineData(false, true, true, true, true)]    // back in the game (or clicking the overlay): shown
    [InlineData(false, true, false, false, true)]  // game not running: stay on the desktop
    [InlineData(false, false, true, false, true)]  // auto-hide switched off
    public void Overlay_shows_and_hides(bool hiddenByKey, bool autoHide, bool gameRunning, bool inFront, bool expected) =>
        Assert.Equal(expected, OverlayVisibility.ShouldShow(hiddenByKey, autoHide, gameRunning, inFront));

    [Fact]
    public void Asking_for_it_brings_it_back_even_when_you_clicked_away_from_the_game()
    {
        Assert.False(OverlayVisibility.ShouldShow(false, true, true, false));                     // clicked onto the desktop
        Assert.True(OverlayVisibility.ShouldShow(false, true, true, false, shownAnyway: true));    // F9 / tray / island
        Assert.False(OverlayVisibility.ShouldShow(true, true, true, false, shownAnyway: true));   // but F9 to hide still wins
    }

    [Fact]
    public void Hide_key_and_auto_hide_have_sensible_defaults()
    {
        var settings = new OverlaySettings();
        Assert.Equal(0x78, settings.HideKey);
        Assert.True(settings.AutoHide);
        Assert.Equal("StarCitizen", settings.GameProcess);
    }
}
