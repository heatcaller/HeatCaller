using System.Net;
using HeatCaller;
using Xunit;
using static HeatCaller.Tests.StreamSetupYouTubeCallsTests;

namespace HeatCaller.Tests;

/// <summary>
/// Phase 2 of plans/stream-reliability-plan.md (3 Dec 2026): Go live never
/// waits blind. Before it, with OBS already streaming Go live never checked
/// OBS's key, and the wait for YouTube rested on its auto start alone, ending
/// after a minute with "Check YouTube Studio" and no reason.
/// </summary>
public sealed class StreamReliabilityPhase2Tests
{
    private const string Title = "Club race night, Thu 12 Nov";

    private readonly FakeClock _clock = new();
    private readonly FakeGoogle _google;
    private readonly MemoryNightStore _store = new();

    public StreamReliabilityPhase2Tests() => _google = new FakeGoogle(_clock);

    // ---- 1. OBS's key, streaming or not ----

    [Fact]
    public void OBS_streaming_here_to_another_key_is_restarted_with_the_clubs()
    {
        Assert.Equal(StreamWiring.GoLiveObsStep.RestartWithKey,
            StreamWiring.GoLiveObsStepFor(obsStreaming: true, obsConnectedHere: true, keyAlreadyInObs: false, keyShownForThisStream: false, keyRead: true));

        // The club's key already: carry on, as before.
        Assert.Equal(StreamWiring.GoLiveObsStep.Go,
            StreamWiring.GoLiveObsStepFor(obsStreaming: true, obsConnectedHere: true, keyAlreadyInObs: true, keyShownForThisStream: false, keyRead: true));

        // OBS's key couldn't be read, or OBS is on another PC: nothing to go on, so as before.
        Assert.Equal(StreamWiring.GoLiveObsStep.Go,
            StreamWiring.GoLiveObsStepFor(obsStreaming: true, obsConnectedHere: true, keyAlreadyInObs: false, keyShownForThisStream: false, keyRead: false));
        Assert.Equal(StreamWiring.GoLiveObsStep.Go,
            StreamWiring.GoLiveObsStepFor(obsStreaming: true, obsConnectedHere: false, keyAlreadyInObs: false, keyShownForThisStream: false, keyRead: false));

        // Not streaming: unchanged.
        Assert.Equal(StreamWiring.GoLiveObsStep.PushKey,
            StreamWiring.GoLiveObsStepFor(obsStreaming: false, obsConnectedHere: true, keyAlreadyInObs: false, keyShownForThisStream: false, keyRead: true));
    }

    [Fact]
    public void Go_live_reads_OBSs_key_while_it_streams_and_asks_before_cutting_a_live_piece()
    {
        var flow = Source("StreamNightFlow.cs");
        Assert.Contains("var has = here ? await Task.Run(() => ObsSetup.ServiceAsync(obs!, token), token) : null;", flow, StringComparison.Ordinal);
        Assert.Contains("keyRead: has is not null);", flow, StringComparison.Ordinal);
        Assert.Contains("&& !_screen.Confirm(RestartWithKeyQuestion, \"Go live\"))", flow, StringComparison.Ordinal);
        Assert.Contains("if (!await RestartObsWithKeyAsync(obs!, stream, token))", flow, StringComparison.Ordinal);
        Assert.Contains("status = obs!.Status;", flow, StringComparison.Ordinal);
    }

    // ---- 2. Asking YouTube about the stream while it waits ----

    [Theory]
    [InlineData("active", "ready", 10, false, 0)]
    [InlineData("active", "ready", 30, false, 2)]
    [InlineData("active", "ready", 30, true, 0)]
    [InlineData("active", "liveStarting", 60, false, 0)]
    [InlineData("inactive", "ready", 19, false, 0)]
    [InlineData("inactive", "ready", 20, false, 1)]
    [InlineData("ready", "ready", 25, false, 1)]
    [InlineData(null, "ready", 60, false, 0)]
    public void What_the_wait_does_after_a_look_at_the_clubs_stream(string? stream, string broadcast, int sentSeconds, bool movedAlready, int expected)
    {
        Assert.Equal((YouTubeNight.WaitStep)expected, YouTubeNight.WaitStepFor(stream, broadcast, TimeSpan.FromSeconds(sentSeconds), movedAlready));
    }

    [Fact]
    public void The_stream_is_asked_about_every_3_seconds_for_3_minutes_once_OBS_sends()
    {
        var start = TimeSpan.FromHours(1);
        YouTubeDue At(TimeSpan now, TimeSpan? sending, TimeSpan? last, YouTubeNightState state = YouTubeNightState.WaitingForLive) =>
            YouTubeNight.Due(state, now, lastLiveCheck: now, liveAt: null, healthChecked: false, lastViewers: null,
                waitingSince: start, poorHealthAt: null, sendingSince: sending, lastStreamCheck: last);

        Assert.True(At(start, start, null).HasFlag(YouTubeDue.StreamCheck));
        Assert.False(At(start + TimeSpan.FromSeconds(2), start, start).HasFlag(YouTubeDue.StreamCheck));
        Assert.True(At(start + TimeSpan.FromSeconds(3), start, start).HasFlag(YouTubeDue.StreamCheck));
        Assert.False(At(start + TimeSpan.FromMinutes(3), start, start).HasFlag(YouTubeDue.StreamCheck));

        // Not before OBS sends, and not once live.
        Assert.False(At(start, null, null).HasFlag(YouTubeDue.StreamCheck));
        Assert.False(At(start, start, null, YouTubeNightState.Live).HasFlag(YouTubeDue.StreamCheck));
    }

    private static bool IsGetById(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("&id=");

    private static bool IsTransitionLive(FakeGoogle.Sent s) =>
        s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts/transition") && s.Url.Contains("broadcastStatus=live");

    private async Task<YouTubeNight> WaitingNightAsync()
    {
        _store.Record = new YouTubeNightRecord { NightId = "2026-11-12", BroadcastId = "b1", Title = Title, StreamId = "stream-1", GoLivePressed = true };
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))), once: true);

        var night = new YouTubeNight(new YouTubeLive(_clock.Http(_google), new FakeAccess()), _store, new YouTubeNightPlan
        {
            Title = Title,
            NightId = "2026-11-12",
            StreamId = "stream-1",
            Privacy = "unlisted",
            Latency = "ultraLow",
            Laptop = "TRACK-LAPTOP",
        });

        await night.ResumeAsync(CancellationToken.None);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        return night;
    }

    private async Task TickForAsync(YouTubeNight night, TimeSpan howLong)
    {
        for (var waited = TimeSpan.Zero; waited < howLong; waited += TimeSpan.FromSeconds(1))
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await night.TickAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task OBS_sending_but_YouTube_not_getting_it_is_said_with_the_reason()
    {
        var night = await WaitingNightAsync();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))));
        var status = "inactive";
        _google.On(s => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveStreams"), _ => FakeGoogle.Json(Items(StreamJson.Replace("\"ready\"", "\"" + status + "\""))));

        Assert.True(await night.ObsStartedSendingAsync(CancellationToken.None));
        Assert.True(night.WatchesTheStream);
        await TickForAsync(night, TimeSpan.FromSeconds(25));

        Assert.Equal(YouTubeWords.NoPictureFromObs, night.Words);
        Assert.Equal(YouTubeLight.Red, night.Light);
        Assert.Equal(0, _google.Count(HttpMethod.Post, "/liveBroadcasts/transition"));

        // The picture arrives: the red words go.
        // The picture arrives (past 30 s, so HeatCaller also tries moving it live): the red words go.
        _google.On(IsTransitionLive, _ => FakeGoogle.Json(FakeGoogle.Error(403, "invalidTransition"), HttpStatusCode.Forbidden));
        status = "active";
        await TickForAsync(night, TimeSpan.FromSeconds(4));
        Assert.NotEqual(YouTubeWords.NoPictureFromObs, night.Words);
    }

    [Fact]
    public async Task YouTube_getting_the_picture_but_not_going_live_is_moved_live_once()
    {
        var night = await WaitingNightAsync();
        var wentLive = 0;
        night.WentLive += () => wentLive++;
        var moved = false;
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", moved ? "live" : "ready", Title, "stream-1"))));
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson.Replace("\"ready\"", "\"active\"")));
        _google.On(IsTransitionLive, _ =>
        {
            moved = true;
            return FakeGoogle.Json(BroadcastJson("b1", "live", Title, "stream-1", actualStart: "2026-11-28T00:00:40Z"));
        });

        Assert.True(await night.ObsStartedSendingAsync(CancellationToken.None));
        await TickForAsync(night, TimeSpan.FromSeconds(40));

        Assert.Equal(1, _google.Count(HttpMethod.Post, "/liveBroadcasts/transition"));
        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal(1, wentLive);
    }

    [Fact]
    public async Task A_refused_move_live_is_tried_once_and_the_wait_goes_on()
    {
        var night = await WaitingNightAsync();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))));
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson.Replace("\"ready\"", "\"active\"")));
        _google.On(IsTransitionLive, _ => FakeGoogle.Json(FakeGoogle.Error(403, "invalidTransition"), HttpStatusCode.Forbidden));

        Assert.True(await night.ObsStartedSendingAsync(CancellationToken.None));
        await TickForAsync(night, TimeSpan.FromSeconds(90));

        Assert.Equal(1, _google.Count(HttpMethod.Post, "/liveBroadcasts/transition"));
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
    }

    [Fact]
    public void A_wait_OBS_was_already_sending_for_is_told_too()
    {
        Assert.Contains("else if (!_obsWasSending || (night.State == YouTubeNightState.WaitingForLive && !night.WatchesTheStream))",
            Source("StreamNightFlow.cs"), StringComparison.Ordinal);
    }

    // ---- 3. The minute's end gives a reason ----

    [Fact]
    public void The_end_of_the_minute_says_what_YouTube_says_not_just_check_YouTube_Studio()
    {
        Assert.Equal(YouTubeWords.NoPictureFromObs, StreamRun.TailWords(YouTubeWords.NoPictureFromObs));
        Assert.Equal(StreamRun.YouTubeNotShownYet, StreamRun.TailWords(""));
        Assert.Equal(StreamRun.YouTubeNotShownYet, StreamRun.TailWords(null));
        Assert.DoesNotContain("Check YouTube Studio", StreamRun.YouTubeNotShownYet, StringComparison.Ordinal);

        var run = new StreamRunTracker();
        var start = new DateTime(2026, 12, 3, 18, 0, 0, DateTimeKind.Utc);
        run.Start(StreamPageLayout.LongRun.GoLive, start);
        run.Report(new StreamRun.Report(StreamRun.Id.YouTubeShows, StreamRun.State.Running), start);
        run.End(start);
        Assert.True(run.Tail);
        run.TailOver(shown: false, start.AddSeconds(61), YouTubeWords.NoPictureFromObs);
        Assert.Equal(YouTubeWords.NoPictureFromObs, run.Current!.Words);

        Assert.Contains("Run.TailOver(shown: false, UtcNow(), input.TierTwoWords);", Source("StreamPageControl.cs"), StringComparison.Ordinal);
    }

    private static string Source(string file) =>
        File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", file));

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root");
    }
}
