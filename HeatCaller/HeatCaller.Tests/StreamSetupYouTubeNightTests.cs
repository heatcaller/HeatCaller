using System.Net;
using static HeatCaller.Tests.StreamSetupYouTubeCallsTests;

namespace HeatCaller.Tests;

/// <summary>
/// Tonight's YouTube broadcast (28 Nov 2026, stream setup plan S5.3-S5.7,
/// S5.12, S5.16, S5.17, N1, N8) against a pretend Google and a fake clock:
/// Go live, waiting for live, the health and viewer checks, Stop, and
/// coming back after a crash without making a second broadcast.
/// </summary>
public sealed class StreamSetupYouTubeNightTests
{
    private const string Title = "Club race night, Thu 12 Nov";

    private readonly FakeClock _clock = new();
    private readonly FakeGoogle _google;
    private readonly MemoryNightStore _store = new();
    private readonly YouTubeNightPlan _plan = new()
    {
        Title = Title,
        NightId = "2026-11-12",
        StreamId = "stream-1",
        Privacy = "unlisted",
        Latency = "ultraLow",
        Laptop = "TRACK-LAPTOP",
    };

    public StreamSetupYouTubeNightTests()
    {
        _google = new FakeGoogle(_clock);
    }

    private YouTubeNight Night() => new(new YouTubeLive(_clock.Http(_google), new FakeAccess()), _store, _plan);

    private int Inserts => _google.Count(HttpMethod.Post, "/liveBroadcasts");

    private bool IsListMine(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("mine=true");

    private bool IsGetById(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("&id=");

    private void NothingOpenYet() => _google.On(IsListMine, _ => FakeGoogle.Json(Items()));

    private void Binds() => _google.On(HttpMethod.Post, "/liveBroadcasts/bind", BroadcastJson("b1", "ready", Title, "stream-1"));

    private async Task<YouTubeNight> WaitingAsync()
    {
        NothingOpenYet();
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("b1", "created", Title));
        Binds();

        var night = Night();
        Assert.True(await night.GoLiveAsync(CancellationToken.None));
        return night;
    }

    private async Task TickForAsync(YouTubeNight night, TimeSpan howLong)
    {
        var end = _clock.Mono + howLong;

        while (_clock.Mono < end)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await night.TickAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Go_live_makes_tonights_broadcast_binds_the_stream_and_waits()
    {
        var night = await WaitingAsync();

        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        Assert.Equal(1, Inserts);
        Assert.Contains(_google.Calls, c => c.Path.EndsWith("/liveBroadcasts/bind") && c.Url.Contains("streamId=stream-1"));
        Assert.Equal("b1", _store.Record!.BroadcastId);
        Assert.Equal("2026-11-12", _store.Record.NightId);
        Assert.True(_store.Record.GoLivePressed);
        Assert.True(night.ChatLeftOn);
    }

    [Fact]
    public async Task The_broadcast_id_is_kept_before_the_bind_so_a_crash_there_loses_nothing()
    {
        NothingOpenYet();
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("b1", "created", Title));
        _google.On(HttpMethod.Post, "/liveBroadcasts/bind", FakeGoogle.Error(403, "insufficientLivePermissions"), HttpStatusCode.Forbidden);

        var night = Night();
        Assert.False(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal("b1", _store.Record!.BroadcastId);
        Assert.Equal(YouTubeNightState.Failed, night.State);
        Assert.Equal(YouTubeWords.NoLivePermission, night.Words);
    }

    [Fact]
    public async Task Go_live_uses_the_broadcast_scheduled_this_afternoon()
    {
        _google.On(IsListMine, _ => FakeGoogle.Json(Items(BroadcastJson("old", "complete", Title), BroadcastJson("sched", "ready", Title))));
        _google.On(HttpMethod.Post, "/liveBroadcasts/bind", BroadcastJson("sched", "ready", Title, "stream-1"));

        var night = Night();
        Assert.True(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal(0, Inserts);
        Assert.Equal("sched", night.Broadcast!.Id);
    }

    [Fact]
    public async Task Scheduling_in_the_afternoon_then_go_live_makes_one_broadcast()
    {
        NothingOpenYet();
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("b1", "created", Title));
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "created", Title))));
        Binds();

        var afternoon = Night();
        Assert.True(await afternoon.ScheduleAsync(new DateTime(2026, 11, 13, 0, 0, 0, DateTimeKind.Utc), CancellationToken.None));
        Assert.Equal(YouTubeNightState.Scheduled, afternoon.State);
        Assert.False(_store.Record!.GoLivePressed);
        Assert.Contains("2026-11-13T00:00:00.000Z", _google.Calls.Single(c => c.Method == HttpMethod.Post).Body);

        var evening = Night();
        Assert.True(await evening.GoLiveAsync(CancellationToken.None));

        Assert.Equal(1, Inserts);
        Assert.Equal("b1", evening.Broadcast!.Id);

        // Found again, not made: the turn-chat-off line still shows (decision 7).
        Assert.True(evening.ChatLeftOn);
    }

    [Fact]
    public async Task A_health_check_that_gets_no_answer_is_tried_again()
    {
        var night = await LiveAsync();
        _google.On(HttpMethod.Get, "/liveStreams", FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable, once: true);
        _google.On(HttpMethod.Get, "/liveStreams", FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable, once: true);
        _google.On(HttpMethod.Get, "/liveStreams", FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable, once: true);
        _google.On(HttpMethod.Get, "/liveStreams", FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable, once: true);
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson));

        await TickForAsync(night, TimeSpan.FromMinutes(3));

        Assert.Equal(YouTubeLight.Red, night.Light);
        Assert.Equal(YouTubeWords.NotGettingPicture, night.Words);
    }

    [Fact]
    public async Task A_timed_out_insert_that_worked_is_found_not_made_again()
    {
        _google.On(IsListMine, _ => FakeGoogle.Json(Items()), once: true);
        _google.On(s => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts"), _ => throw new TaskCanceledException("pretend timeout"));
        _google.On(IsListMine, _ => FakeGoogle.Json(Items(BroadcastJson("made-anyway", "created", Title))));
        Binds();

        var night = Night();
        Assert.True(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal(1, Inserts);
        Assert.Equal("made-anyway", _store.Record!.BroadcastId);
    }

    [Fact]
    public async Task A_timed_out_insert_that_did_not_work_is_tried_once_more()
    {
        NothingOpenYet();
        _google.On(s => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts"), _ => throw new TaskCanceledException("pretend timeout"), once: true);
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("b2", "created", Title));
        Binds();

        var night = Night();
        Assert.True(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal(2, Inserts);
        Assert.Equal("b2", _store.Record!.BroadcastId);
    }

    [Fact]
    public async Task Two_timeouts_in_a_row_give_up_in_plain_words()
    {
        NothingOpenYet();
        _google.On(s => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts"), _ => throw new TaskCanceledException("pretend timeout"));

        var night = Night();
        Assert.False(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal(2, Inserts);
        Assert.Equal(YouTubeWords.NoAnswer, night.Words);
        Assert.Equal(YouTubeNightState.Off, night.State);
    }

    [Fact]
    public async Task It_asks_every_ten_seconds_until_live_then_starts_the_piece_at_actual_start_on_the_laptops_clock()
    {
        var night = await WaitingAsync();
        _google.GoogleAhead = TimeSpan.FromSeconds(3);
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "testing", Title, "stream-1"))), once: true);
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "testing", Title, "stream-1"))), once: true);
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "live", Title, "stream-1", actualStart: "2026-11-28T00:00:20Z"))));

        var wentLive = 0;
        night.WentLive += () => wentLive++;
        var before = _google.Calls.Count;

        await TickForAsync(night, TimeSpan.FromSeconds(29));
        Assert.Equal(2, _google.Calls.Count - before);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);

        await TickForAsync(night, TimeSpan.FromSeconds(2));
        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal(1, wentLive);
        Assert.Equal("b1", night.VideoId);
        Assert.Equal(new DateTime(2026, 11, 28, 0, 0, 20, DateTimeKind.Utc), night.ActualStartUtc);

        // Google's 00:00:20 is the laptop's 00:00:20 less Google's lead (about 3 s, N1).
        var offset = night.GoogleClockOffset!.Value;
        Assert.InRange(offset.TotalSeconds, 2.4, 3.6);
        Assert.Equal(night.ActualStartUtc!.Value - offset, night.ActualStartLaptopUtc);
        Assert.Equal(night.ActualStartUtc, _store.Record!.ActualStartUtc);
    }

    [Fact]
    public async Task Slow_to_go_live_asks_whether_obs_is_streaming()
    {
        var night = await WaitingAsync();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))));

        await TickForAsync(night, YouTubeNight.SlowToGoLive + TimeSpan.FromSeconds(10));

        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        Assert.Equal(YouTubeWords.NotLiveYet, night.Words);
    }

    private async Task<YouTubeNight> LiveAsync()
    {
        var night = await WaitingAsync();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "live", Title, "stream-1", actualStart: "2026-11-28T00:00:20Z"))));
        await TickForAsync(night, TimeSpan.FromSeconds(10));
        Assert.Equal(YouTubeNightState.Live, night.State);
        return night;
    }

    [Fact]
    public async Task One_health_check_a_minute_after_live_and_no_data_turns_the_light_red()
    {
        var night = await LiveAsync();
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson));

        await TickForAsync(night, TimeSpan.FromMinutes(5));

        Assert.Equal(1, _google.Count(HttpMethod.Get, "/liveStreams"));
        Assert.Equal(YouTubeLight.Red, night.Light);
        Assert.Equal(YouTubeWords.NotGettingPicture, night.Words);
    }

    [Fact]
    public async Task Viewers_every_ten_minutes_and_the_peak_is_kept()
    {
        var night = await LiveAsync();
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson.Replace("noData", "good")));
        _google.On(HttpMethod.Get, "/videos", """{"items":[{"id":"b1","status":{},"liveStreamingDetails":{"concurrentViewers":"37"}}]}""", once: true);
        _google.On(HttpMethod.Get, "/videos", """{"items":[{"id":"b1","status":{},"liveStreamingDetails":{"concurrentViewers":"12"}}]}""");

        await TickForAsync(night, TimeSpan.FromMinutes(21));

        Assert.Equal(2, _google.Count(HttpMethod.Get, "/videos"));
        Assert.Equal(12, night.CurrentViewers);
        Assert.Equal(37, night.PeakViewers);
        Assert.Equal(YouTubeLight.Green, night.Light);
    }

    [Fact]
    public async Task Stop_ends_the_broadcast_and_lets_the_record_go()
    {
        var night = await LiveAsync();
        _google.On(HttpMethod.Post, "/liveBroadcasts/transition", BroadcastJson("b1", "complete", Title));

        Assert.True(await night.StopAsync(CancellationToken.None));

        Assert.Equal(YouTubeNightState.Ended, night.State);
        Assert.Equal(1, _google.Count(HttpMethod.Post, "/liveBroadcasts/transition"));
        Assert.Null(_store.Record);
    }

    [Fact]
    public async Task Stop_before_it_went_live_leaves_it_upcoming_and_says_so()
    {
        var night = await WaitingAsync();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))));

        Assert.True(await night.StopAsync(CancellationToken.None));

        Assert.Equal(0, _google.Count(HttpMethod.Post, "/liveBroadcasts/transition"));
        Assert.Equal(YouTubeWords.NeverWentLive, night.Words);
    }

    [Fact]
    public async Task After_a_crash_it_re_attaches_to_tonights_live_broadcast()
    {
        _store.Record = new YouTubeNightRecord { NightId = "2026-11-12", BroadcastId = "b1", Title = Title, StreamId = "stream-1", GoLivePressed = true };
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "live", Title, "stream-1", actualStart: "2026-11-28T00:00:20Z"))));

        var night = Night();
        Assert.True(await night.ResumeAsync(CancellationToken.None));

        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b1", night.VideoId);
        Assert.True(night.ChatLeftOn);

        // Go live after re-attaching makes nothing new.
        Assert.True(await night.GoLiveAsync(CancellationToken.None));
        Assert.Equal(0, Inserts);
    }

    [Fact]
    public async Task After_a_crash_before_live_it_goes_back_to_waiting()
    {
        _store.Record = new YouTubeNightRecord { NightId = "2026-11-12", BroadcastId = "b1", Title = Title, GoLivePressed = true };
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))));

        var night = Night();
        Assert.True(await night.ResumeAsync(CancellationToken.None));

        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
    }

    [Fact]
    public async Task A_record_from_another_night_or_a_finished_broadcast_is_let_go()
    {
        _store.Record = new YouTubeNightRecord { NightId = "2026-11-05", BroadcastId = "old" };
        Assert.False(await Night().ResumeAsync(CancellationToken.None));
        Assert.Null(_store.Record);
        Assert.Empty(_google.Calls);

        _store.Record = new YouTubeNightRecord { NightId = "2026-11-12", BroadcastId = "b1" };
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "complete", Title))));
        Assert.False(await Night().ResumeAsync(CancellationToken.None));
        Assert.Null(_store.Record);
    }

    [Fact]
    public async Task Quota_gone_falls_back_to_pasting_the_link()
    {
        _google.On(IsListMine, _ => FakeGoogle.Json(FakeGoogle.Error(403, "quotaExceeded"), HttpStatusCode.Forbidden));

        var night = Night();
        Assert.False(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal(YouTubeNightState.QuotaGone, night.State);
        Assert.Equal(YouTubeWords.QuotaGone, night.Words);
        Assert.Equal(0, Inserts);
    }

    [Fact]
    public async Task A_broadcast_deleted_in_youtube_studio_says_so()
    {
        var night = await WaitingAsync();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items()));

        await TickForAsync(night, TimeSpan.FromSeconds(11));

        Assert.Equal(YouTubeNightState.Failed, night.State);
        Assert.Equal(YouTubeWords.BroadcastGone, night.Words);
    }

    [Fact]
    public async Task The_clubs_stream_is_kept_from_night_to_night()
    {
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson));
        var live = new YouTubeLive(_clock.Http(_google), new FakeAccess());

        var kept = await YouTubeNight.EnsureStreamAsync(live, "stream-1", "HeatCaller", CancellationToken.None);
        Assert.Equal("stream-1", kept.Id);
        Assert.Equal(0, _google.Count(HttpMethod.Post, "/liveStreams"));

        _google.On(HttpMethod.Post, "/liveStreams", StreamJson.Replace("stream-1", "stream-2"));
        var made = await YouTubeNight.EnsureStreamAsync(live, "", "HeatCaller", CancellationToken.None);
        Assert.Equal("stream-2", made.Id);
    }
}
