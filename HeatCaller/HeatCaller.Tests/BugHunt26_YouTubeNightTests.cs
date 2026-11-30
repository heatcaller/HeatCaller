using System.Net;
using static HeatCaller.Tests.StreamSetupYouTubeCallsTests;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 26 (30 Nov 2026), tonight's YouTube broadcast, against the
/// pretend Google and the fake clock:
/// #1  a record saved under one channel is never taken under another, and a
///     fresh night object goes back onto a broadcast that is live right now;
/// #12 a restart after 6am let go of a broadcast that was still live;
/// #14 re-attaching answered "no" both for "nothing there" and "no answer";
/// #18 a second broadcast the same night showed the first one's video,
///     start and viewer count;
/// #19 backoff left from an outage refused a director's Go live or Stop
///     unsent, and the words blamed YouTube.
/// </summary>
public sealed class BugHunt26_YouTubeNightTests
{
    private const string Title = "Club race night, Thu 12 Nov";
    private const string Tonight = "2026-11-12";
    private const string LastNight = "2026-11-11";
    private const string ListCall = "liveBroadcasts.list";
    private const string Viewers12 = """{"items":[{"id":"b1","status":{},"liveStreamingDetails":{"concurrentViewers":"12"}}]}""";

    private readonly FakeClock _clock = new();
    private readonly FakeGoogle _google;
    private readonly GoogleHttp _http;
    private readonly MemoryNightStore _store = new();

    public BugHunt26_YouTubeNightTests()
    {
        _google = new FakeGoogle(_clock);
        _http = _clock.Http(_google);
    }

    private static YouTubeNightPlan Plan(string channel = "") => new()
    {
        Title = Title,
        NightId = Tonight,
        StreamId = "stream-1",
        Privacy = "unlisted",
        Latency = "ultraLow",
        Laptop = "TRACK-LAPTOP",
        ChannelId = channel,
    };

    /// <summary>Every night here shares one link to the pretend Google, so they share its backoff.</summary>
    private YouTubeNight Night(string channel = "") => new(new YouTubeLive(_http, new FakeAccess()), _store, Plan(channel));

    private int Inserts => _google.Count(HttpMethod.Post, "/liveBroadcasts");

    private int Transitions => _google.Count(HttpMethod.Post, "/liveBroadcasts/transition");

    private static bool IsListMine(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("mine=true");

    private static bool IsGetById(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("&id=");

    private static bool IsGet(FakeGoogle.Sent s, string id) => IsGetById(s) && s.Url.Contains("&id=" + id);

    private static bool IsTransition(FakeGoogle.Sent s) => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts/transition");

    private static HttpResponseMessage NoAnswer() =>
        FakeGoogle.Json(FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable);

    private static string LiveJson(string id) => BroadcastJson(id, "live", Title, "stream-1", actualStart: "2026-11-28T00:00:20Z");

    private void Saved(string night, string id = "b1", string channel = "", bool goLivePressed = true) =>
        _store.Record = new YouTubeNightRecord { NightId = night, BroadcastId = id, Title = Title, StreamId = "stream-1", GoLivePressed = goLivePressed, ChannelId = channel };

    private async Task TickForAsync(YouTubeNight night, TimeSpan howLong)
    {
        var end = _clock.Mono + howLong;

        while (_clock.Mono < end)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await night.TickAsync(CancellationToken.None);
        }
    }

    /// <summary>Go live pressed: b1 made and bound, waiting for live. A second insert would make b2.</summary>
    private async Task<YouTubeNight> WaitingAsync()
    {
        _google.On(IsListMine, _ => FakeGoogle.Json(Items()));
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("b1", "created", Title), once: true);
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("b2", "created", Title));
        _google.On(
            s => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts/bind"),
            s => FakeGoogle.Json(BroadcastJson(s.Url.Contains("id=b2") ? "b2" : "b1", "ready", Title, "stream-1")));

        var night = Night();
        Assert.True(await night.GoLiveAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        return night;
    }

    // ---------------------------------------------------------------- #12

    [Fact]
    public async Task A_restart_after_6am_keeps_a_broadcast_from_last_night_that_is_still_live()
    {
        Saved(LastNight);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(LiveJson("b1"))));

        var night = Night();
        Assert.True(await night.ResumeAsync(CancellationToken.None));

        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b1", night.VideoId);
        Assert.Equal("b1", _store.Record!.BroadcastId);

        // One call at start-up, as the sceptic asked.
        Assert.Single(_google.Calls);

        // And Go live makes nothing beside it.
        Assert.True(await night.GoLiveAsync(CancellationToken.None));
        Assert.Equal(0, Inserts);
        Assert.Equal("b1", night.Broadcast!.Id);
    }

    [Theory]
    [InlineData("ready")]
    [InlineData("created")]
    [InlineData("complete")]
    public async Task A_record_from_last_night_whose_broadcast_is_not_on_air_is_still_let_go(string status)
    {
        Saved(LastNight);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(BroadcastJson("b1", status, Title, "stream-1"))));

        var night = Night();
        Assert.Equal(YouTubeResume.NothingToResume, await night.TryResumeAsync(CancellationToken.None));

        Assert.Null(_store.Record);
        Assert.Equal(YouTubeNightState.Off, night.State);
        Assert.Null(night.Broadcast);
    }

    [Fact]
    public async Task A_record_from_last_night_that_youtube_no_longer_has_is_let_go()
    {
        Saved(LastNight);
        _google.On(IsGetById, _ => FakeGoogle.Json(Items()));

        Assert.False(await Night().ResumeAsync(CancellationToken.None));
        Assert.Null(_store.Record);
    }

    [Fact]
    public async Task A_record_from_an_older_night_is_let_go_without_asking_youtube()
    {
        Saved("2026-11-10");

        Assert.Equal(YouTubeResume.NothingToResume, await Night().TryResumeAsync(CancellationToken.None));

        Assert.Null(_store.Record);
        Assert.Empty(_google.Calls);
    }

    [Fact]
    public async Task Last_nights_record_is_kept_when_youtube_does_not_answer()
    {
        Saved(LastNight);
        _google.On(IsGetById, _ => NoAnswer());

        Assert.Equal(YouTubeResume.NoAnswer, await Night().TryResumeAsync(CancellationToken.None));
        Assert.Equal("b1", _store.Record!.BroadcastId);
    }

    [Fact]
    public async Task Go_live_before_the_re_attach_takes_last_nights_live_broadcast_and_makes_no_second_one()
    {
        Saved(LastNight);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(LiveJson("b1"))));

        var night = Night();
        Assert.True(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal(0, Inserts);
        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b1", night.VideoId);
    }

    [Fact]
    public async Task Go_live_does_not_take_last_nights_broadcast_that_never_went_live()
    {
        Saved(LastNight, id: "old1");
        _google.On(s => IsGet(s, "old1"), _ => FakeGoogle.Json(Items(BroadcastJson("old1", "ready", Title, "stream-1"))));

        var night = await WaitingAsync();

        Assert.Equal(1, Inserts);
        Assert.Equal("b1", night.Broadcast!.Id);
        Assert.Equal(Tonight, _store.Record!.NightId);
    }

    [Theory]
    [InlineData("2026-11-11", "2026-11-12", true)]
    [InlineData("2026-10-31", "2026-11-01", true)]
    [InlineData("2026-12-31", "2027-01-01", true)]
    [InlineData("2026-11-12", "2026-11-12", false)]
    [InlineData("2026-11-10", "2026-11-12", false)]
    [InlineData("2026-11-13", "2026-11-12", false)]
    [InlineData("", "2026-11-12", false)]
    [InlineData("not a night", "2026-11-12", false)]
    [InlineData("2026-11-11", "", false)]
    public void Only_the_night_just_before_can_still_be_on_air(string record, string plan, bool yes) =>
        Assert.Equal(yes, YouTubeNight.IsTheNightBefore(record, plan));

    // ---------------------------------------------------------------- #14

    [Fact]
    public async Task No_answer_is_told_apart_from_nothing_there_and_a_later_try_re_attaches()
    {
        var answering = false;
        Saved(Tonight);
        _google.On(s => IsGet(s, "b1"), _ => answering ? FakeGoogle.Json(Items(LiveJson("b1"))) : NoAnswer());

        var night = Night();
        Assert.Equal(YouTubeResume.NoAnswer, await night.TryResumeAsync(CancellationToken.None));

        // The record stays, and the words are now true: the caller tries again.
        Assert.Equal("b1", _store.Record!.BroadcastId);
        Assert.Equal(YouTubeNightState.Off, night.State);
        Assert.Equal(YouTubeWords.NoAnswer, night.Words);

        answering = true;
        _clock.Advance(YouTubeNight.ResumeAgainAfter(1));
        Assert.Equal(YouTubeResume.Attached, await night.TryResumeAsync(CancellationToken.None));

        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b1", night.VideoId);
        Assert.Equal(YouTubeLight.Green, night.Light);
        Assert.Null(night.Words);
    }

    [Fact]
    public async Task The_old_resume_still_answers_true_only_when_it_re_attached()
    {
        Saved(Tonight);
        _google.On(s => IsGet(s, "b1"), _ => NoAnswer());

        Assert.False(await Night().ResumeAsync(CancellationToken.None));
        Assert.NotNull(_store.Record);
    }

    [Fact]
    public async Task A_try_again_straight_away_goes_through_the_quota_guard_and_sends_nothing()
    {
        Saved(Tonight);
        _google.On(s => IsGet(s, "b1"), _ => NoAnswer());

        var night = Night();
        Assert.Equal(YouTubeResume.NoAnswer, await night.TryResumeAsync(CancellationToken.None));
        var sent = _google.Calls.Count;
        Assert.Equal(1 + QuotaGuard.MostRetriesAMinute, sent);

        // A caller that looped would get this each time: nothing reaches YouTube.
        Assert.Equal(YouTubeResume.NoAnswer, await night.TryResumeAsync(CancellationToken.None));
        Assert.Equal(sent, _google.Calls.Count);
        Assert.Equal(YouTubeWords.WaitingToAskAgain, night.Words);
        Assert.NotNull(_store.Record);
    }

    [Fact]
    public async Task When_a_later_try_finds_nothing_to_go_back_to_the_will_try_again_words_go()
    {
        var over = false;
        Saved(Tonight);
        _google.On(s => IsGet(s, "b1"), _ => over ? FakeGoogle.Json(Items(BroadcastJson("b1", "complete", Title, "stream-1"))) : NoAnswer());

        var night = Night();
        Assert.Equal(YouTubeResume.NoAnswer, await night.TryResumeAsync(CancellationToken.None));
        Assert.Equal(YouTubeWords.NoAnswer, night.Words);

        over = true;
        _clock.Advance(YouTubeNight.ResumeAgainAfter(1));
        Assert.Equal(YouTubeResume.NothingToResume, await night.TryResumeAsync(CancellationToken.None));

        Assert.Null(_store.Record);
        Assert.Equal(YouTubeNightState.Off, night.State);
        Assert.Equal(YouTubeLight.None, night.Light);
        Assert.Null(night.Words);
    }

    [Fact]
    public async Task With_no_record_there_is_nothing_to_resume_and_nothing_is_asked()
    {
        Assert.Equal(YouTubeResume.NothingToResume, await Night().TryResumeAsync(CancellationToken.None));
        Assert.Empty(_google.Calls);
    }

    [Fact]
    public async Task A_sign_in_that_has_died_is_refused_not_no_answer_and_the_record_is_kept()
    {
        Saved(Tonight);
        _google.On(IsGetById, _ => FakeGoogle.Json(FakeGoogle.Error(401, "authError"), HttpStatusCode.Unauthorized));

        var night = Night();
        Assert.Equal(YouTubeResume.Refused, await night.TryResumeAsync(CancellationToken.None));

        Assert.Equal("b1", _store.Record!.BroadcastId);
        Assert.Equal(YouTubeWords.SignInAgain, night.Words);
    }

    [Fact]
    public void The_wait_before_another_try_is_never_short_and_never_past_five_minutes()
    {
        for (var tries = 0; tries < 50; tries++)
        {
            var wait = YouTubeNight.ResumeAgainAfter(tries);
            Assert.True(wait > QuotaGuard.RetryWindow, "Longer than the guard's retry window, so the try is really sent.");
            Assert.True(wait <= QuotaGuard.LongestWait);
            Assert.True(wait >= YouTubeNight.ResumeAgainAfter(Math.Max(0, tries - 1)), "It only ever gets longer.");
        }

        Assert.Equal(QuotaGuard.LongestWait, YouTubeNight.ResumeAgainAfter(10));
    }

    // ---------------------------------------------------------------- #1

    [Fact]
    public async Task A_fresh_night_goes_back_onto_a_broadcast_that_is_live_right_now()
    {
        Saved(Tonight);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(LiveJson("b1"))));

        var night = Night();
        var wentLive = 0;
        night.WentLive += () => wentLive++;

        Assert.Equal(YouTubeResume.Attached, await night.TryResumeAsync(CancellationToken.None));

        // Everything the piece and the page read, and the piece is told once.
        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal(YouTubeLight.Green, night.Light);
        Assert.Equal("b1", night.Broadcast!.Id);
        Assert.Equal("b1", night.VideoId);
        Assert.Equal(new DateTime(2026, 11, 28, 0, 0, 20, DateTimeKind.Utc), night.ActualStartUtc);
        Assert.NotNull(night.ActualStartLaptopUtc);
        Assert.Equal(1, wentLive);
        Assert.True(_store.Record!.GoLivePressed);

        // Asked for again (the tick and a sign-in can both ask): nothing happens twice.
        var sent = _google.Calls.Count;
        Assert.Equal(YouTubeResume.Attached, await night.TryResumeAsync(CancellationToken.None));
        Assert.Equal(sent, _google.Calls.Count);
        Assert.Equal(1, wentLive);

        // And the night is watched again: the picture is asked about a minute on.
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson.Replace("noData", "good")));
        await TickForAsync(night, TimeSpan.FromSeconds(70));
        Assert.Equal(1, _google.Count(HttpMethod.Get, "/liveStreams"));
        Assert.Equal(YouTubeNightState.Live, night.State);
    }

    [Fact]
    public async Task A_resume_asked_for_after_go_live_got_there_first_changes_nothing()
    {
        var night = await WaitingAsync();
        var wentLive = 0;
        night.WentLive += () => wentLive++;
        var sent = _google.Calls.Count;

        Assert.Equal(YouTubeResume.Attached, await night.TryResumeAsync(CancellationToken.None));

        Assert.Equal(sent, _google.Calls.Count);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        Assert.Equal(0, wentLive);
    }

    [Fact]
    public async Task A_record_saved_under_another_channel_is_not_taken_and_not_thrown_away()
    {
        Saved(Tonight, channel: "UC-the-club");

        var night = Night(channel: "UC-somebody-else");
        Assert.Equal(YouTubeResume.NothingToResume, await night.TryResumeAsync(CancellationToken.None));

        // Not asked about as the wrong account (YouTube would say "not there").
        Assert.Empty(_google.Calls);
        Assert.Equal(YouTubeNightState.Off, night.State);
        Assert.Null(night.Broadcast);
        Assert.Equal("b1", _store.Record!.BroadcastId);

        // The club's own channel signs in again: back onto it.
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(LiveJson("b1"))));
        var again = Night(channel: "UC-the-club");
        Assert.Equal(YouTubeResume.Attached, await again.TryResumeAsync(CancellationToken.None));
        Assert.Equal("b1", again.VideoId);
    }

    [Fact]
    public async Task Go_live_under_another_channel_makes_its_own_broadcast()
    {
        Saved(Tonight, id: "theirs", channel: "UC-the-club");
        _google.On(IsListMine, _ => FakeGoogle.Json(Items()));
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("mine", "created", Title));
        _google.On(HttpMethod.Post, "/liveBroadcasts/bind", BroadcastJson("mine", "ready", Title, "stream-1"));

        var night = Night(channel: "UC-somebody-else");
        Assert.True(await night.GoLiveAsync(CancellationToken.None));

        Assert.DoesNotContain(_google.Calls, c => IsGetById(c));
        Assert.Equal("mine", night.Broadcast!.Id);
        Assert.Equal("UC-somebody-else", _store.Record!.ChannelId);
    }

    [Fact]
    public async Task The_record_says_which_channel_made_it_and_an_old_record_without_one_is_still_taken()
    {
        _google.On(IsListMine, _ => FakeGoogle.Json(Items()));
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("b1", "created", Title));
        _google.On(HttpMethod.Post, "/liveBroadcasts/bind", BroadcastJson("b1", "ready", Title, "stream-1"));

        Assert.True(await Night(channel: "UC-the-club").GoLiveAsync(CancellationToken.None));
        Assert.Equal("UC-the-club", _store.Record!.ChannelId);

        // Saved before the channel was kept: nothing to compare, so as before.
        Saved(Tonight);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(LiveJson("b1"))));
        Assert.Equal(YouTubeResume.Attached, await Night(channel: "UC-the-club").TryResumeAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("UC-a", "UC-b", true)]
    [InlineData("UC-a", "UC-a", false)]
    [InlineData("UC-a", " UC-a ", false)]
    [InlineData("", "UC-b", false)]
    [InlineData("UC-a", "", false)]
    [InlineData(null, null, false)]
    public void Another_channel_is_only_said_when_both_are_known(string? record, string? signedIn, bool another) =>
        Assert.Equal(another, YouTubeNight.AnotherChannels(record, signedIn));

    [Fact]
    public void The_plan_carries_the_signed_in_channel_when_it_is_given()
    {
        var settings = new AppSettings { YouTubeReusableStreamId = "stream-1" };
        var when = new DateTime(2026, 11, 12, 19, 0, 0);

        Assert.Equal("UC-the-club", YouTubeNightPlan.For(settings, "Thunder Valley RC", when, "UC-the-club").ChannelId);
        Assert.Equal(string.Empty, YouTubeNightPlan.For(settings, "Thunder Valley RC", when).ChannelId);
    }

    // ---------------------------------------------------------------- #18

    [Fact]
    public async Task Go_live_after_stop_lets_go_of_the_first_broadcasts_video_start_and_viewers()
    {
        var night = await WaitingAsync();
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(LiveJson("b1"))));
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson.Replace("noData", "good")));
        _google.On(HttpMethod.Get, "/videos", Viewers12);
        _google.On(IsTransition, _ => FakeGoogle.Json(BroadcastJson("b1", "complete", Title, "stream-1")));

        await TickForAsync(night, TimeSpan.FromMinutes(11));
        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal(12, night.CurrentViewers);

        // Stop for a break. The chapters are written after this and still need the video and its start.
        Assert.True(await night.StopAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.Ended, night.State);
        Assert.Equal("b1", night.VideoId);
        Assert.NotNull(night.ActualStartUtc);
        Assert.NotNull(night.ActualStartLaptopUtc);

        // On again the same night: a new broadcast, with nothing of the first one showing.
        Assert.True(await night.GoLiveAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        Assert.Equal("b2", night.Broadcast!.Id);
        Assert.Null(night.VideoId);
        Assert.Null(night.ActualStartUtc);
        Assert.Null(night.ActualStartLaptopUtc);
        Assert.Null(night.CurrentViewers);

        // The night's peak is the whole night's.
        Assert.Equal(12, night.PeakViewers);

        // Live on the second: its own video, and no count until YouTube gives one.
        _google.On(s => IsGet(s, "b2"), _ => FakeGoogle.Json(Items(BroadcastJson("b2", "live", Title, "stream-1", actualStart: "2026-11-28T01:30:00Z"))));
        await TickForAsync(night, TimeSpan.FromSeconds(11));
        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b2", night.VideoId);
        Assert.Null(night.CurrentViewers);
        Assert.Equal(new DateTime(2026, 11, 28, 1, 30, 0, DateTimeKind.Utc), night.ActualStartUtc);
    }

    [Fact]
    public async Task Go_live_after_youtube_ended_it_and_the_night_saw_that_lets_go_of_the_old_count_too()
    {
        var ended = false;
        var night = await WaitingAsync();
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(LiveJson("b1"))));
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson.Replace("noData", "good")));
        _google.On(
            s => s.Method == HttpMethod.Get && s.Path.EndsWith("/videos"),
            _ => FakeGoogle.Json(ended
                ? """{"items":[{"id":"b1","status":{},"liveStreamingDetails":{"concurrentViewers":"12","actualEndTime":"2026-11-28T00:20:00Z"}}]}"""
                : Viewers12));

        await TickForAsync(night, TimeSpan.FromMinutes(11));
        Assert.Equal(12, night.CurrentViewers);

        // YouTube ends it; the night's own viewers check sees that ten minutes on.
        ended = true;
        await TickForAsync(night, TimeSpan.FromMinutes(11));
        Assert.Equal(YouTubeNightState.Ended, night.State);
        Assert.Equal("b1", night.VideoId);

        Assert.True(await night.GoLiveAsync(CancellationToken.None));
        Assert.Equal("b2", night.Broadcast!.Id);
        Assert.Null(night.VideoId);
        Assert.Null(night.ActualStartUtc);
        Assert.Null(night.CurrentViewers);
        Assert.Equal(12, night.PeakViewers);
    }

    // ---------------------------------------------------------------- #19

    /// <summary>
    /// Waiting on b1 through an outage long enough that "is it live yet?" is
    /// backing off for longer than HeatCaller will wait inside a call, and
    /// the last try has only just failed. YouTube answers again when the
    /// returned setter is called, saying b1 is live.
    /// </summary>
    private async Task<(YouTubeNight Night, Action InternetIsBack)> WaitingAfterAnOutageAsync()
    {
        var answering = false;
        var night = await WaitingAsync();
        _google.On(s => IsGet(s, "b1"), _ => answering ? FakeGoogle.Json(Items(LiveJson("b1"))) : NoAnswer());
        _google.On(IsTransition, _ => FakeGoogle.Json(BroadcastJson("b1", "complete", Title, "stream-1")));

        await TickForAsync(night, TimeSpan.FromMinutes(4));

        var sent = _google.Calls.Count;

        for (var second = 0; second < 400 && _google.Calls.Count == sent; second++)
        {
            await TickForAsync(night, TimeSpan.FromSeconds(1));
        }

        Assert.True(_google.Calls.Count > sent, "The unattended asking still tries now and then.");
        Assert.True(
            _http.Guard.WaitUntil(ListCall) - _clock.Mono > GoogleHttp.LongestInlineWait + TimeSpan.FromSeconds(30),
            "The backoff is long enough that a call is refused without being sent.");
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        return (night, () => answering = true);
    }

    [Fact]
    public async Task After_an_outage_the_unattended_asking_keeps_its_backoff_and_says_whose_wait_it_is()
    {
        var (night, internetIsBack) = await WaitingAfterAnOutageAsync();
        internetIsBack();
        var sent = _google.Calls.Count;

        await TickForAsync(night, TimeSpan.FromSeconds(25));

        // Nothing is sent, and the words do not say YouTube asked for it.
        Assert.Equal(sent, _google.Calls.Count);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        Assert.Equal(YouTubeWords.WaitingToAskAgain, night.Words);
        Assert.NotEqual(YouTubeWords.SlowDown, night.Words);
    }

    [Fact]
    public async Task After_an_outage_the_directors_stop_is_sent()
    {
        var (night, internetIsBack) = await WaitingAfterAnOutageAsync();
        internetIsBack();

        Assert.True(await night.StopAsync(CancellationToken.None));

        Assert.Equal(1, Transitions);
        Assert.Equal(YouTubeNightState.Ended, night.State);
    }

    [Fact]
    public async Task After_an_outage_a_stop_that_still_gets_no_answer_is_sent_once_and_says_so_truly()
    {
        var (night, _) = await WaitingAfterAnOutageAsync();
        var sent = _google.Calls.Count;

        Assert.False(await night.StopAsync(CancellationToken.None));

        // One send for the press, not a run of them; and it really didn't answer.
        Assert.Equal(sent + 1, _google.Calls.Count);
        Assert.Equal(YouTubeWords.NoAnswer, night.Words);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);

        // The press did not wipe the backoff: the unattended asking still waits.
        await TickForAsync(night, TimeSpan.FromSeconds(25));
        Assert.Equal(sent + 1, _google.Calls.Count);
    }

    [Fact]
    public async Task After_an_outage_go_live_pressed_again_sees_live_within_seconds()
    {
        var (night, internetIsBack) = await WaitingAfterAnOutageAsync();
        internetIsBack();

        Assert.True(await night.GoLiveAsync(CancellationToken.None));
        await TickForAsync(night, TimeSpan.FromSeconds(11));

        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b1", night.VideoId);
        Assert.Equal(1, Inserts);
    }

    [Fact]
    public async Task After_an_outage_obs_beginning_to_stream_sees_live_within_seconds_but_only_once_a_minute()
    {
        var (night, internetIsBack) = await WaitingAfterAnOutageAsync();
        var sent = _google.Calls.Count;

        // OBS starts while YouTube still isn't answering: one send, no more.
        Assert.True(await night.ObsStartedSendingAsync(CancellationToken.None));
        await TickForAsync(night, TimeSpan.FromSeconds(11));
        Assert.Equal(sent + 1, _google.Calls.Count);

        // OBS drops and starts again seconds later: that earns nothing.
        Assert.True(await night.ObsStartedSendingAsync(CancellationToken.None));
        await TickForAsync(night, TimeSpan.FromSeconds(11));
        Assert.Equal(sent + 1, _google.Calls.Count);

        // A minute on, with the internet back, it does - and live is seen.
        internetIsBack();
        _clock.Advance(QuotaGuard.RetryWindow);
        Assert.True(await night.ObsStartedSendingAsync(CancellationToken.None));
        await TickForAsync(night, TimeSpan.FromSeconds(11));
        Assert.Equal(YouTubeNightState.Live, night.State);
    }

    [Fact]
    public async Task After_an_outage_go_live_on_a_fresh_night_is_sent()
    {
        var (_, internetIsBack) = await WaitingAfterAnOutageAsync();
        internetIsBack();

        // The same link to YouTube, so the same backoff; a new night object, as after a sign-in.
        var fresh = Night();
        Assert.True(await fresh.GoLiveAsync(CancellationToken.None));

        Assert.Equal(YouTubeNightState.Live, fresh.State);
        Assert.Equal("b1", fresh.VideoId);
        Assert.Equal(1, Inserts);
    }

    // ---------------------------------------------------------------- #19: the calls and the guard

    private void BackingOff(int failures)
    {
        for (var i = 0; i < failures; i++)
        {
            _http.Guard.Failed(ListCall, _clock.Mono);
        }
    }

    [Fact]
    public async Task A_call_held_back_by_heatcallers_own_backoff_says_so_and_sends_nothing()
    {
        BackingOff(8);
        var live = new YouTubeLive(_http, new FakeAccess());

        var ex = await Assert.ThrowsAsync<YouTubeException>(() => live.GetBroadcastAsync("b1", CancellationToken.None));

        Assert.Empty(_google.Calls);
        Assert.Equal(YouTubeFailure.TryLater, ex.Failure);
        Assert.Equal("waitingToAskAgain", ex.Reason);
        // (Lookback: a call says the words for something pressed; the tick and the resume put their own on the night.)
        Assert.Equal(YouTubeWords.HoldingOff, ex.Message);
    }

    [Fact]
    public async Task A_directors_press_gets_one_fresh_send_for_each_call_name()
    {
        BackingOff(8);
        _google.On(IsGetById, _ => NoAnswer());
        var live = new YouTubeLive(_http, new FakeAccess());
        var press = new DirectorsPress();

        // Sent once though the name is backing off; it fails, and is not sent again.
        var first = await Assert.ThrowsAsync<YouTubeException>(() => live.GetBroadcastAsync("b1", CancellationToken.None, press));
        Assert.Equal("backendError", first.Reason);
        Assert.Single(_google.Calls);

        // The same press asking again is held back like anything else.
        var second = await Assert.ThrowsAsync<YouTubeException>(() => live.GetBroadcastAsync("b1", CancellationToken.None, press));
        Assert.Equal("waitingToAskAgain", second.Reason);
        Assert.Single(_google.Calls);
    }

    [Fact]
    public async Task A_directors_press_that_is_answered_ends_the_backoff()
    {
        BackingOff(8);
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))));
        var live = new YouTubeLive(_http, new FakeAccess());

        Assert.NotNull(await live.GetBroadcastAsync("b1", CancellationToken.None, new DirectorsPress()));
        Assert.NotNull(await live.GetBroadcastAsync("b1", CancellationToken.None));
        Assert.Equal(2, _google.Calls.Count);
    }

    [Fact]
    public async Task A_directors_press_never_gets_past_a_used_up_allowance()
    {
        _http.Guard.QuotaUsedUp();
        var live = new YouTubeLive(_http, new FakeAccess());

        var ex = await Assert.ThrowsAsync<YouTubeException>(() => live.GetBroadcastAsync("b1", CancellationToken.None, new DirectorsPress()));

        Assert.Equal(YouTubeFailure.Quota, ex.Failure);
        Assert.Empty(_google.Calls);
    }

    [Fact]
    public void The_guard_lets_a_press_through_a_wait_and_counts_it_with_the_retries()
    {
        var guard = new QuotaGuard(() => 0);
        var now = TimeSpan.FromHours(1);

        // Nothing has failed: a press is like any other call.
        Assert.Equal(QuotaVerdict.Go, guard.MayForAPress("a", now));

        guard.Failed("a", now);
        Assert.Equal(QuotaVerdict.Wait, guard.May("a", now));
        Assert.Equal(QuotaVerdict.Go, guard.MayForAPress("a", now));
        Assert.Equal(QuotaVerdict.Go, guard.MayForAPress("a", now));
        Assert.Equal(QuotaVerdict.Go, guard.MayForAPress("a", now));

        // The wait is left as it was, and the presses count against three a minute.
        Assert.Equal(QuotaVerdict.Wait, guard.May("a", now));
        Assert.Equal(QuotaVerdict.TooManyRetries, guard.May("a", now + TimeSpan.FromSeconds(10)));
        Assert.Equal(QuotaVerdict.Go, guard.May("a", now + QuotaGuard.RetryWindow));

        guard.QuotaUsedUp();
        Assert.Equal(QuotaVerdict.QuotaGone, guard.MayForAPress("a", now));
    }

    [Fact]
    public void The_words_for_heatcallers_own_wait_do_not_blame_youtube_alone()
    {
        // CHANGED in the lookback (#19): the reason's own sentence is now the one for something a person
        // pressed (Go live, Stop, the chapters, Schedule, sign-in), where nothing asks again by itself.
        // The tick and the resume, which do ask again, keep the sentence below (YouTubeNight.Said).
        Assert.Equal(YouTubeWords.HoldingOff, YouTubeWords.For("waitingToAskAgain"));
        Assert.Contains("try again in a few minutes", YouTubeWords.HoldingOff);
        Assert.DoesNotContain("asks again", YouTubeWords.HoldingOff);
        Assert.DoesNotContain("will try again", YouTubeWords.HoldingOff);
        Assert.StartsWith("YouTube didn't answer or asked HeatCaller to slow down, so HeatCaller is", YouTubeWords.HoldingOff);

        Assert.Contains("HeatCaller is waiting up to five minutes before it asks again", YouTubeWords.WaitingToAskAgain);
        Assert.DoesNotContain("try again", YouTubeWords.WaitingToAskAgain);

        // What YouTube really says is unchanged.
        Assert.Equal(YouTubeWords.SlowDown, YouTubeWords.For("rateLimitExceeded"));
        Assert.Equal(YouTubeWords.NoAnswer, YouTubeWords.For("network"));
    }

    // ---------------------------------------------------------------- #19, lookback

    [Fact]
    public async Task Lookback_Schedule_held_back_by_heatcallers_own_wait_says_try_again_because_nothing_asks_again()
    {
        BackingOff(8);

        var night = Night();
        Assert.False(await night.ScheduleAsync(_clock.Utc.AddHours(1), CancellationToken.None));

        // Before: "HeatCaller is waiting up to five minutes before it asks again", and it never did.
        Assert.Empty(_google.Calls);
        Assert.Equal(YouTubeWords.HoldingOff, night.Words);
    }

    [Fact]
    public async Task Lookback_Go_lives_first_call_for_the_clubs_stream_gets_the_press_and_the_same_press_carries_on()
    {
        const string streamsCall = "liveStreams.list";

        for (var i = 0; i < 8; i++)
        {
            _http.Guard.Failed(streamsCall, _clock.Mono);
        }

        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson));
        var live = new YouTubeLive(_http, new FakeAccess());

        // Without a press (as Go live's first call was): refused unsent, behind the backoff an outage left.
        var ex = await Assert.ThrowsAsync<YouTubeException>(() => YouTubeNight.EnsureStreamAsync(live, "stream-1", "HeatCaller", CancellationToken.None));
        Assert.Equal("waitingToAskAgain", ex.Reason);
        Assert.Empty(_google.Calls);

        // With Go live's press: sent.
        var press = new DirectorsPress();
        var stream = await YouTubeNight.EnsureStreamAsync(live, "stream-1", "HeatCaller", CancellationToken.None, press);
        Assert.Equal("stream-1", stream.Id);
        Assert.Single(_google.Calls);

        // The same press goes on into the night's own calls, each name still fresh once.
        BackingOff(8);
        _google.On(IsListMine, _ => FakeGoogle.Json(Items()));
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("b1", "created", Title));
        _google.On(HttpMethod.Post, "/liveBroadcasts/bind", BroadcastJson("b1", "ready", Title, "stream-1"));

        var night = Night();
        Assert.True(await night.GoLiveAsync(CancellationToken.None, press));
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        Assert.Equal(1, Inserts);
    }

    [Fact]
    public async Task Lookback_A_press_never_gets_the_clubs_stream_past_a_used_up_allowance()
    {
        _http.Guard.QuotaUsedUp();
        var live = new YouTubeLive(_http, new FakeAccess());

        var ex = await Assert.ThrowsAsync<YouTubeException>(
            () => YouTubeNight.EnsureStreamAsync(live, "stream-1", "HeatCaller", CancellationToken.None, new DirectorsPress()));

        Assert.Equal(YouTubeFailure.Quota, ex.Failure);
        Assert.Empty(_google.Calls);
    }

    // ---------------------------------------------------------------- #12, lookback: left on since yesterday

    /// <summary>b1, live, having gone live this long ago on the pretend clock.</summary>
    private string LiveSince(TimeSpan ago) =>
        BroadcastJson("b1", "live", Title, "stream-1",
            actualStart: (_clock.Utc - ago).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture));

    [Theory]
    // Last night's, on air, 20 hours or more: left on since yesterday.
    [InlineData(false, true, 20.0, true)]
    [InlineData(false, true, 27.5, true)]
    // A stream running past 6am that began under 20 hours ago: still taken (the first fix for #12).
    [InlineData(false, true, 19.9, false)]
    [InlineData(false, true, 2.0, false)]
    // This race night's own, however long it has run: never.
    [InlineData(true, true, 21.0, false)]
    // Not on air: the other rules deal with it.
    [InlineData(false, false, 21.0, false)]
    public void Lookback_Only_last_nights_broadcast_on_air_twenty_hours_or_more_is_left_on_from_yesterday(bool tonights, bool onAir, double hours, bool leftOn)
    {
        var now = new DateTime(2026, 11, 30, 15, 0, 0, DateTimeKind.Utc);

        Assert.Equal(leftOn, YouTubeNight.LeftOnFromYesterday(tonights, onAir, now.AddHours(-hours), now));

        // With no start known nothing says it was left on.
        Assert.False(YouTubeNight.LeftOnFromYesterday(tonights, onAir, null, now));
    }

    [Fact]
    public async Task Lookback_A_restart_does_not_take_a_broadcast_left_on_since_yesterday_and_stop_can_end_it()
    {
        Saved(LastNight);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(LiveSince(TimeSpan.FromHours(21)))));
        _google.On(IsTransition, _ => FakeGoogle.Json(BroadcastJson("b1", "complete", Title, "stream-1")));

        var night = Night();
        var wentLive = 0;
        night.WentLive += () => wentLive++;

        Assert.Equal(YouTubeResume.Refused, await night.TryResumeAsync(CancellationToken.None));

        // Before: Live with b1's video, and a piece the 20-hour rule threw away, so phones got nothing.
        Assert.Equal(YouTubeNightState.Failed, night.State);
        Assert.Equal(YouTubeLight.Red, night.Light);
        Assert.Equal(YouTubeWords.YesterdaysStillLive, night.Words);
        Assert.Null(night.Broadcast);
        Assert.Null(night.VideoId);
        Assert.Equal(0, wentLive);
        Assert.Equal("b1", night.Yesterdays!.Id);
        Assert.Equal("b1", _store.Record!.BroadcastId);
        Assert.Single(_google.Calls);

        // "Press Stop to end it": Stop ends it.
        Assert.True(await night.StopAsync(CancellationToken.None));
        Assert.Equal(1, Transitions);
        Assert.Null(night.Yesterdays);
        Assert.Null(_store.Record);
        Assert.Equal(YouTubeNightState.Ended, night.State);
        Assert.Equal(YouTubeWords.YesterdaysEnded, night.Words);

        // "...then Go live for tonight's": a new broadcast, under tonight's night.
        _google.On(IsListMine, _ => FakeGoogle.Json(Items()));
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("b2", "created", Title));
        _google.On(HttpMethod.Post, "/liveBroadcasts/bind", BroadcastJson("b2", "ready", Title, "stream-1"));
        Assert.True(await night.GoLiveAsync(CancellationToken.None));
        Assert.Equal("b2", night.Broadcast!.Id);
        Assert.Equal(Tonight, _store.Record!.NightId);
    }

    [Fact]
    public async Task Lookback_Go_live_and_schedule_do_not_take_or_make_anything_beside_a_broadcast_left_on_since_yesterday()
    {
        Saved(LastNight);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(LiveSince(TimeSpan.FromHours(21)))));

        var night = Night();
        var wentLive = 0;
        night.WentLive += () => wentLive++;

        Assert.False(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal(0, Inserts);
        Assert.DoesNotContain(_google.Calls, c => IsListMine(c));
        Assert.Equal(YouTubeNightState.Failed, night.State);
        Assert.Equal(YouTubeWords.YesterdaysStillLive, night.Words);
        Assert.Equal("b1", night.Yesterdays!.Id);
        Assert.Null(night.Broadcast);
        Assert.Null(night.VideoId);
        Assert.Equal(0, wentLive);
        Assert.Equal(LastNight, _store.Record!.NightId);

        // Pressed again, or Schedule: the same answer, and still nothing made.
        Assert.False(await night.GoLiveAsync(CancellationToken.None));
        Assert.False(await night.ScheduleAsync(_clock.Utc.AddHours(1), CancellationToken.None));
        Assert.Equal(0, Inserts);
        Assert.Equal(YouTubeWords.YesterdaysStillLive, night.Words);
    }

    [Fact]
    public async Task Lookback_A_stream_past_6am_that_began_under_twenty_hours_ago_is_still_taken()
    {
        Saved(LastNight);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(LiveSince(TimeSpan.FromHours(19)))));

        var night = Night();
        Assert.Equal(YouTubeResume.Attached, await night.TryResumeAsync(CancellationToken.None));

        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b1", night.VideoId);
        Assert.Null(night.Yesterdays);

        // And Go live on a fresh object takes it too, making nothing.
        var fresh = Night();
        Assert.True(await fresh.GoLiveAsync(CancellationToken.None));
        Assert.Equal("b1", fresh.VideoId);
        Assert.Equal(0, Inserts);
    }

    [Fact]
    public async Task Lookback_This_race_nights_own_broadcast_is_never_yesterdays_however_long_it_has_run()
    {
        Saved(Tonight);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(LiveSince(TimeSpan.FromHours(21)))));

        var night = Night();
        Assert.Equal(YouTubeResume.Attached, await night.TryResumeAsync(CancellationToken.None));

        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Null(night.Yesterdays);
    }

    [Fact]
    public async Task A_real_slow_down_from_youtube_still_says_youtube_asked()
    {
        _google.On(IsGetById, _ => FakeGoogle.Json(FakeGoogle.Error(403, "rateLimitExceeded"), HttpStatusCode.Forbidden));
        var live = new YouTubeLive(_http, new FakeAccess());

        var ex = await Assert.ThrowsAsync<YouTubeException>(() => live.GetBroadcastAsync("b1", CancellationToken.None));

        Assert.Equal(YouTubeWords.SlowDown, ex.Message);
    }
}
