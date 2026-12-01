using System.Net;
using static HeatCaller.Tests.StreamSetupYouTubeCallsTests;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 (29 Nov 2026), tonight's YouTube broadcast, against the
/// pretend Google and the fake clock:
/// #21 Go live on the red "YouTube ended tonight's broadcast" light did
///     nothing for up to ten minutes;
/// #22 the YouTube light stayed amber or red all night after one call that
///     got no answer, or after the one look at the picture;
/// #44 waiting for live asked YouTube every 10 seconds with no end.
/// </summary>
public sealed class BugHunt25_YouTubeNightTests
{
    private const string Title = "Club race night, Thu 12 Nov";
    private const string Viewers12 = """{"items":[{"id":"b1","status":{},"liveStreamingDetails":{"concurrentViewers":"12"}}]}""";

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

    public BugHunt25_YouTubeNightTests()
    {
        _google = new FakeGoogle(_clock);
    }

    private YouTubeNight Night() => new(new YouTubeLive(_clock.Http(_google), new FakeAccess()), _store, _plan);

    private int Inserts => _google.Count(HttpMethod.Post, "/liveBroadcasts");

    private static bool IsListMine(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("mine=true");

    private static bool IsGetById(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("&id=");

    private static bool IsGet(FakeGoogle.Sent s, string id) => IsGetById(s) && s.Url.Contains("&id=" + id);

    private static HttpResponseMessage NoAnswer() =>
        FakeGoogle.Json(FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable);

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

    /// <summary>
    /// Live on b1. What YouTube says about b1 afterwards is read from
    /// <paramref name="b1Now"/> each time, so a test can end it later.
    /// </summary>
    private async Task<YouTubeNight> LiveAsync(Func<string> b1Now)
    {
        var night = await WaitingAsync();
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(BroadcastJson("b1", b1Now(), Title, "stream-1", actualStart: "2026-11-28T00:00:20Z"))));
        await TickForAsync(night, TimeSpan.FromSeconds(10));
        Assert.Equal(YouTubeNightState.Live, night.State);
        return night;
    }

    // ---------------------------------------------------------------- #21

    [Fact]
    public async Task Go_live_after_youtube_ended_the_broadcast_makes_a_new_one_at_once()
    {
        var b1 = "live";
        var night = await LiveAsync(() => b1);
        var wentLive = 0;
        night.WentLive += () => wentLive++;

        // YouTube ends it while OBS keeps sending. The night's own viewers
        // check isn't due for ten minutes; the director presses Go live now.
        b1 = "complete";
        Assert.True(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal(2, Inserts);
        Assert.Equal("b2", night.Broadcast!.Id);
        Assert.Equal("b2", _store.Record!.BroadcastId);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        Assert.Contains(_google.Calls, c => c.Path.EndsWith("/liveBroadcasts/bind") && c.Url.Contains("id=b2"));

        // Lookback: while waiting on the new one, the ended one's video is not held.
        Assert.Null(night.VideoId);

        // And the new one goes live like the first: the piece gets its video.
        _google.On(s => IsGet(s, "b2"), _ => FakeGoogle.Json(Items(BroadcastJson("b2", "live", Title, "stream-1", actualStart: "2026-11-28T01:30:00Z"))));
        await TickForAsync(night, TimeSpan.FromSeconds(11));

        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b2", night.VideoId);
        Assert.Equal(1, wentLive);
        Assert.Equal(YouTubeLight.Green, night.Light);
    }

    [Fact]
    public async Task Lookback_Letting_the_ended_broadcast_go_lets_go_of_its_video_start_and_viewers()
    {
        var b1 = "live";
        var night = await LiveAsync(() => b1);
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson.Replace("noData", "good")));
        _google.On(HttpMethod.Get, "/videos", Viewers12);

        // Long enough for the first viewers check.
        await TickForAsync(night, TimeSpan.FromMinutes(11));
        Assert.Equal("b1", night.VideoId);
        Assert.NotNull(night.ActualStartUtc);
        Assert.NotNull(night.ActualStartLaptopUtc);
        Assert.Equal(12, night.CurrentViewers);
        Assert.Equal(12, night.PeakViewers);

        b1 = "complete";
        Assert.True(await night.GoLiveAsync(CancellationToken.None));

        // Waiting on b2: nothing of b1 is left for Show viewers, the count or Stop to pick up.
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        Assert.Equal("b2", night.Broadcast!.Id);
        Assert.Null(night.VideoId);
        Assert.Null(night.ActualStartUtc);
        Assert.Null(night.ActualStartLaptopUtc);
        Assert.Null(night.CurrentViewers);

        // The night's peak is the whole night's.
        Assert.Equal(12, night.PeakViewers);

        // Still nothing of b1 after ticks that find b2 not live yet.
        _google.On(s => IsGet(s, "b2"), _ => FakeGoogle.Json(Items(BroadcastJson("b2", "ready", Title, "stream-1"))));
        await TickForAsync(night, TimeSpan.FromSeconds(25));
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        Assert.Null(night.VideoId);
        Assert.Null(night.CurrentViewers);
    }

    [Fact]
    public async Task Go_live_pressed_again_while_it_is_still_live_makes_nothing_new()
    {
        var night = await LiveAsync(() => "live");

        Assert.True(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal(1, Inserts);
        Assert.Equal("b1", night.Broadcast!.Id);
        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b1", _store.Record!.BroadcastId);
    }

    [Fact]
    public async Task Go_live_pressed_again_with_no_answer_from_youtube_keeps_the_live_broadcast()
    {
        var answering = true;
        var night = await WaitingAsync();
        _google.On(s => IsGet(s, "b1"), _ => answering
            ? FakeGoogle.Json(Items(BroadcastJson("b1", "live", Title, "stream-1", actualStart: "2026-11-28T00:00:20Z")))
            : NoAnswer());
        await TickForAsync(night, TimeSpan.FromSeconds(10));
        Assert.Equal(YouTubeNightState.Live, night.State);

        answering = false;
        Assert.True(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal(1, Inserts);
        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b1", _store.Record!.BroadcastId);
    }

    // ---------------------------------------------------------------- #22

    [Fact]
    public async Task One_viewers_check_with_no_answer_does_not_leave_the_light_amber_all_night()
    {
        var answering = false;
        var night = await LiveAsync(() => "live");
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson.Replace("noData", "good")));
        _google.On(
            s => s.Method == HttpMethod.Get && s.Path.EndsWith("/videos"),
            _ => answering ? FakeGoogle.Json(Viewers12) : NoAnswer());

        // The first viewers check, ten minutes in, gets no answer.
        await TickForAsync(night, TimeSpan.FromMinutes(11));
        Assert.Equal(YouTubeLight.Amber, night.Light);
        Assert.Equal(YouTubeWords.NoAnswer, night.Words);
        Assert.Equal(YouTubeNightState.Live, night.State);

        // The next one works: the light is green again and the words are gone.
        answering = true;
        await TickForAsync(night, TimeSpan.FromMinutes(11));
        Assert.Equal(12, night.CurrentViewers);
        Assert.Equal(YouTubeLight.Green, night.Light);
        Assert.Null(night.Words);
    }

    [Fact]
    public async Task A_poor_picture_a_minute_after_live_is_asked_about_again_until_it_is_good()
    {
        var health = "bad";
        var night = await LiveAsync(() => "live");
        _google.On(
            s => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveStreams"),
            _ => FakeGoogle.Json(Items(StreamJson.Replace("noData", health))));
        _google.On(HttpMethod.Get, "/videos", Viewers12);

        await TickForAsync(night, TimeSpan.FromMinutes(2));
        Assert.Equal(YouTubeLight.Amber, night.Light);
        Assert.Equal(YouTubeWords.PoorPicture, night.Words);
        Assert.Equal(1, _google.Count(HttpMethod.Get, "/liveStreams"));

        // OBS settled. Ten minutes on HeatCaller asks again and the light clears.
        health = "good";
        await TickForAsync(night, TimeSpan.FromMinutes(10));
        Assert.Equal(2, _google.Count(HttpMethod.Get, "/liveStreams"));
        Assert.Equal(YouTubeLight.Green, night.Light);
        Assert.Null(night.Words);

        // A good picture is not asked about again.
        await TickForAsync(night, TimeSpan.FromMinutes(25));
        Assert.Equal(2, _google.Count(HttpMethod.Get, "/liveStreams"));
    }

    [Fact]
    public async Task While_waiting_for_live_a_call_with_no_answer_stops_being_said_once_youtube_answers()
    {
        var answering = false;
        var night = await WaitingAsync();
        _google.On(IsGetById, _ => answering ? FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))) : NoAnswer());

        await TickForAsync(night, TimeSpan.FromSeconds(15));
        Assert.Equal(YouTubeWords.NoAnswer, night.Words);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);

        // Long enough for the quota guard to let a call through again, and
        // short of the three minutes after which the words become "check OBS".
        answering = true;
        await TickForAsync(night, TimeSpan.FromSeconds(100));
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        Assert.Equal(YouTubeLight.Amber, night.Light);
        Assert.Null(night.Words);
    }

    [Fact]
    public void The_picture_is_owed_again_ten_minutes_after_a_poor_answer_and_never_after_a_good_one()
    {
        var live = TimeSpan.FromHours(1);
        var now = live + TimeSpan.FromMinutes(30);

        Assert.False(YouTubeNight.Due(YouTubeNightState.Live, now, null, live, healthChecked: true, lastViewers: now).HasFlag(YouTubeDue.HealthCheck));
        Assert.False(YouTubeNight.Due(YouTubeNightState.Live, now, null, live, true, now, poorHealthAt: now - TimeSpan.FromMinutes(9)).HasFlag(YouTubeDue.HealthCheck));
        Assert.True(YouTubeNight.Due(YouTubeNightState.Live, now, null, live, true, now, poorHealthAt: now - YouTubeNight.ViewersEvery).HasFlag(YouTubeDue.HealthCheck));
    }

    // ---------------------------------------------------------------- #44

    [Fact]
    public void Is_it_live_yet_is_asked_less_often_the_longer_the_wait()
    {
        Assert.Equal(YouTubeNight.LiveCheckEvery, YouTubeNight.LiveCheckGap(TimeSpan.Zero));
        Assert.Equal(YouTubeNight.LiveCheckEvery, YouTubeNight.LiveCheckGap(YouTubeNight.QuickWait - TimeSpan.FromSeconds(1)));
        Assert.Equal(TimeSpan.FromMinutes(1), YouTubeNight.LiveCheckGap(YouTubeNight.QuickWait));
        Assert.Equal(TimeSpan.FromMinutes(1), YouTubeNight.LiveCheckGap(YouTubeNight.LongWait - TimeSpan.FromSeconds(1)));
        Assert.Equal(TimeSpan.FromMinutes(5), YouTubeNight.LiveCheckGap(YouTubeNight.LongWait));
        Assert.Equal(TimeSpan.FromMinutes(5), YouTubeNight.LiveCheckGap(TimeSpan.FromHours(30)));

        // The quick asking outlasts the "check OBS is streaming" words by a wide margin.
        Assert.True(YouTubeNight.QuickWait >= YouTubeNight.SlowToGoLive + YouTubeNight.SlowToGoLive);
    }

    [Fact]
    public void Due_follows_the_wait()
    {
        var since = TimeSpan.FromHours(1);
        var halfAnHourIn = since + TimeSpan.FromMinutes(30);
        var threeHoursIn = since + TimeSpan.FromHours(3);

        YouTubeDue At(TimeSpan now, int secondsSinceLast) =>
            YouTubeNight.Due(YouTubeNightState.WaitingForLive, now, now - TimeSpan.FromSeconds(secondsSinceLast), null, false, null, waitingSince: since);

        Assert.Equal(YouTubeDue.LiveCheck, At(since + TimeSpan.FromMinutes(2), 10));
        Assert.Equal(YouTubeDue.Nothing, At(halfAnHourIn, 30));
        Assert.Equal(YouTubeDue.LiveCheck, At(halfAnHourIn, 60));
        Assert.Equal(YouTubeDue.Nothing, At(threeHoursIn, 120));
        Assert.Equal(YouTubeDue.LiveCheck, At(threeHoursIn, 300));

        // It never gives up: OBS started hours late is still seen.
        Assert.Equal(YouTubeDue.LiveCheck, At(since + TimeSpan.FromHours(20), 300));
    }

    [Fact]
    public async Task Two_hours_of_waiting_asks_youtube_far_fewer_than_every_ten_seconds()
    {
        var night = await WaitingAsync();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))));
        var before = _google.Calls.Count;

        await TickForAsync(night, TimeSpan.FromHours(2));

        // Every 10 s it was 720. Now about 59 in the first ten minutes, 50 in
        // the rest of the hour and 12 in the second hour.
        var asked = _google.Calls.Count - before;
        Assert.InRange(asked, 100, 135);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
    }

    [Fact]
    public async Task Obs_started_two_hours_late_is_still_seen()
    {
        var status = "ready";
        var night = await WaitingAsync();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", status, Title, "stream-1", actualStart: status == "live" ? "2026-11-28T02:00:00Z" : null))));

        await TickForAsync(night, TimeSpan.FromHours(2));
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);

        // Once it is live the picture is asked about a minute on.
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson.Replace("noData", "good")));
        status = "live";
        await TickForAsync(night, YouTubeNight.LiveCheckWhenLong + TimeSpan.FromSeconds(5));

        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b1", night.VideoId);
    }

    /// <summary>
    /// Two hours of waiting on b1, then on until YouTube has just been asked:
    /// the slow asking's next turn is then five minutes away, wherever in its
    /// round the two hours ended. What YouTube says is read from the returned setter.
    /// </summary>
    private async Task<(YouTubeNight Night, Action GoesLive)> WaitedTwoHoursAndJustAskedAsync()
    {
        var status = "ready";
        var night = await WaitingAsync();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", status, Title, "stream-1", actualStart: status == "live" ? "2026-11-28T02:10:00Z" : null))));
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson.Replace("noData", "good")));

        await TickForAsync(night, TimeSpan.FromHours(2));

        var asked = _google.Calls.Count;

        for (var second = 0; second < 400 && _google.Calls.Count == asked; second++)
        {
            await TickForAsync(night, TimeSpan.FromSeconds(1));
        }

        Assert.True(_google.Calls.Count > asked, "YouTube is still asked every five minutes.");
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        Assert.Equal(YouTubeWords.NotLiveYet, night.Words);
        return (night, () => status = "live");
    }

    [Fact]
    public async Task Lookback_Go_live_pressed_again_after_a_long_wait_asks_quickly_again()
    {
        var (night, goesLive) = await WaitedTwoHoursAndJustAskedAsync();
        var before = _google.Calls.Count;

        // The second press: nothing new is made, and the flow starts OBS next.
        Assert.True(await night.GoLiveAsync(CancellationToken.None));
        // Bug hunt 29 lookback: one look that the broadcast is still there (deleted in YouTube Studio, it is made again), and nothing more.
        Assert.Equal(before + 1, _google.Calls.Count);
        Assert.True(IsGetById(_google.Calls[^1]));
        Assert.Equal(1, Inserts);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);

        // "Check OBS is streaming" was about the wait that has just ended.
        Assert.Null(night.Words);
        Assert.Equal(YouTubeLight.Amber, night.Light);

        // OBS sends and YouTube goes live: seen within seconds, not five minutes on.
        goesLive();
        await TickForAsync(night, TimeSpan.FromSeconds(15));

        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b1", night.VideoId);
    }

    [Fact]
    public async Task Lookback_Obs_started_by_hand_after_a_long_wait_asks_quickly_again()
    {
        var (night, goesLive) = await WaitedTwoHoursAndJustAskedAsync();

        Assert.True(await night.ObsStartedSendingAsync(CancellationToken.None));
        Assert.Null(night.Words);

        goesLive();
        await TickForAsync(night, TimeSpan.FromSeconds(15));

        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b1", night.VideoId);
    }

    [Fact]
    public async Task Lookback_Without_a_new_press_or_obs_starting_the_slow_asking_stays_slow()
    {
        var (night, goesLive) = await WaitedTwoHoursAndJustAskedAsync();
        var before = _google.Calls.Count;

        // Nobody did anything: the allowance is still spared (#44).
        await TickForAsync(night, TimeSpan.FromMinutes(4));
        Assert.Equal(before, _google.Calls.Count);

        // And it is still seen at the slow asking's next turn.
        goesLive();
        await TickForAsync(night, TimeSpan.FromMinutes(2));
        Assert.Equal(YouTubeNightState.Live, night.State);
    }

    [Fact]
    public async Task Lookback_Obs_starting_changes_nothing_once_the_night_is_live()
    {
        var night = await LiveAsync(() => "live");
        var before = _google.Calls.Count;

        Assert.True(await night.ObsStartedSendingAsync(CancellationToken.None));

        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal(YouTubeLight.Green, night.Light);
        Assert.Equal("b1", night.VideoId);
        Assert.Equal(before, _google.Calls.Count);
    }

    [Fact]
    public void Lookback_The_flow_tells_the_night_when_obs_begins_to_stream_while_it_waits()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);

        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "check.cmd")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        var source = File.ReadAllText(Path.Combine(folder!.FullName, "HeatCaller", "HeatCaller", "StreamNightFlow.cs"));
        var from = source.IndexOf("public async Task TickYouTubeAsync(", StringComparison.Ordinal);
        var to = source.IndexOf("private void CarryOnInTheSameBroadcast(", StringComparison.Ordinal);
        Assert.True(from >= 0 && to > from);
        var tick = source[from..to];

        var told = tick.IndexOf("night.ObsStartedSendingAsync(token)", StringComparison.Ordinal);
        var asked = tick.IndexOf("await night.TickAsync(token)", StringComparison.Ordinal);
        Assert.True(told >= 0 && asked > told, "The night hears OBS has started before it decides what to ask YouTube.");
        Assert.Contains("Status: { Connected: true, Streaming: true }", tick);
    }
}
