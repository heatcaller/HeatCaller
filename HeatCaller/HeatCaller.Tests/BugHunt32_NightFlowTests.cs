using System.Net;
using static HeatCaller.Tests.StreamSetupYouTubeCallsTests;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 32 (1 Dec 2026), the stream night's flow, fixer N:
/// N1, N2 Test the stream asks YouTube about tonight's saved broadcast when Go
///    live was pressed for it but the night never took its copy (a restart
///    whose look-up got no answer, or a bind whose answer was lost), and
///    Stop ends that broadcast on YouTube too;
/// N3 a Stop while YouTube is still starting tonight's broadcast ends it as
///    soon as YouTube has, never with "Paste tonight's link", and never takes
///    it as live;
/// N4, N5 a Stop during Test the stream, with nothing of tonight's running,
///    only ends the test: no That's it for tonight, no second stop to OBS,
///    and no Stream ended line;
/// N6 Go live after OBS gave up keeps Be right back on;
/// N7 tonight's most-watching figure outlives a restart, also after Stop.
/// Lookback NL1 the end a Stop waited for (YouTube still starting) is said on
///    both cards; NL2 a Stop during a test YouTube never cleared ("Test
///    anyway?", or signed out with tonight's broadcast saved) makes no claim
///    that nothing went out, and signed in ends tonight's broadcast on YouTube.
/// </summary>
public sealed class BugHunt32_NightFlowTests : IDisposable
{
    private const string Title = "Club race night, Thu 12 Nov";
    private const string Tonight = "2026-11-12";

    private readonly FakeClock _clock = new();
    private readonly FakeGoogle _google;
    private readonly GoogleHttp _http;
    private readonly MemoryNightStore _store = new();
    private readonly TempAppData _data = new();

    public BugHunt32_NightFlowTests()
    {
        _google = new FakeGoogle(_clock);
        _http = _clock.Http(_google);
    }

    public void Dispose() => _data.Dispose();

    private static YouTubeNightPlan Plan() => new()
    {
        Title = Title,
        NightId = Tonight,
        StreamId = "stream-1",
        Privacy = "unlisted",
        Latency = "ultraLow",
        Laptop = "TRACK-LAPTOP",
    };

    private YouTubeNight Night() => new(new YouTubeLive(_http, new FakeAccess()), _store, Plan());

    private static bool IsGetById(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("&id=");

    private static bool IsListMine(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("mine=true");

    private static bool IsInsert(FakeGoogle.Sent s) => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts");

    private static bool IsBind(FakeGoogle.Sent s) => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts/bind");

    private static bool IsTransition(FakeGoogle.Sent s) => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts/transition");

    private static HttpResponseMessage NoAnswer() =>
        FakeGoogle.Json(FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable);

    private void SavedTonight() =>
        _store.Record = new YouTubeNightRecord { NightId = Tonight, BroadcastId = "b1", Title = Title, StreamId = "stream-1", GoLivePressed = true };

    private static Task<YouTubeStreamHold> HoldAsync(YouTubeNight night) => night.LetGoOfTheStreamAsync(CancellationToken.None);

    private static YouTubeBroadcast Read(string json) =>
        YouTubeLive.ReadBroadcast(System.Text.Json.Nodes.JsonNode.Parse(json) as System.Text.Json.Nodes.JsonObject)!;

    private static string Source(string fileName) =>
        File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", fileName));

    private static string RepoRoot
    {
        get
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "check.cmd")))
                {
                    return folder.FullName;
                }
            }

            throw new DirectoryNotFoundException("Couldn't find the repo root (the folder with check.cmd) above " + AppContext.BaseDirectory);
        }
    }

    private static string Between(string source, string from, string until)
    {
        var start = source.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"\"{from}\" is not in the file any more - this test needs its name updated.");
        var end = source.IndexOf(until, start + from.Length, StringComparison.Ordinal);
        Assert.True(end >= 0, $"\"{until}\" is not in the file any more - this test needs its name updated.");
        return source[start..end];
    }

    // ================================================================ N1, N2: tonight's saved broadcast holds the test

    [Fact]
    public void BugHunt32_N1_What_is_asked_about_before_the_test()
    {
        var bound = Read(BroadcastJson("b9", "ready", Title, "stream-1"));
        var pressed = new YouTubeNightRecord { NightId = Tonight, BroadcastId = "b1", GoLivePressed = true, ChannelId = "UC1" };

        // Before: an unmarked record with Go live pressed was never asked about.
        Assert.Equal("b1", YouTubeNight.StreamHoldToAsk(null, null, pressed, Tonight, "UC1"));

        // As before: the refused Stop's hold, then the night's own copy, then the marked record.
        Assert.Equal("b7", YouTubeNight.StreamHoldToAsk("b7", bound, pressed, Tonight, "UC1"));
        Assert.Equal("b9", YouTubeNight.StreamHoldToAsk(null, bound, pressed, Tonight, "UC1"));
        Assert.Equal("b1", YouTubeNight.StreamHoldToAsk(null, null, new YouTubeNightRecord { NightId = "2026-11-11", BroadcastId = "b1", StoppedStillBound = true }, Tonight, "UC1"));

        // Not another night's, not another channel's, not one only scheduled.
        Assert.Null(YouTubeNight.StreamHoldToAsk(null, null, new YouTubeNightRecord { NightId = "2026-11-11", BroadcastId = "b1", GoLivePressed = true }, Tonight, "UC1"));
        Assert.Null(YouTubeNight.StreamHoldToAsk(null, null, new YouTubeNightRecord { NightId = Tonight, BroadcastId = "b1", GoLivePressed = true, ChannelId = "UC2" }, Tonight, "UC1"));
        Assert.Null(YouTubeNight.StreamHoldToAsk(null, null, new YouTubeNightRecord { NightId = Tonight, BroadcastId = "b1" }, Tonight, "UC1"));
        Assert.Null(YouTubeNight.StreamHoldToAsk(null, null, null, Tonight, "UC1"));
    }

    [Theory]
    // YouTube's controls not reachable on the venue Wi-Fi.
    [InlineData(false, (int)YouTubeStreamHold.NoAnswer, StreamNightRules.TestWaitsForAnAnswer, StreamNightRules.TestAskWithNoAnswer)]
    // YouTube's allowance for the day used up.
    [InlineData(true, (int)YouTubeStreamHold.AllowanceGone, StreamNightRules.TestWaitsForTheAllowance, StreamNightRules.TestAskUnderTheAllowance)]
    public async Task BugHunt32_N1_After_a_restart_whose_look_up_got_no_answer_the_test_is_not_let_through(
        bool allowanceGone, int expected, string held, string ask)
    {
        // Go live had bound tonight's broadcast; HeatCaller restarts before YouTube went live.
        SavedTonight();
        var night = Night();

        if (allowanceGone)
        {
            _http.Guard.QuotaUsedUp();
        }
        else
        {
            _google.On(IsGetById, _ => NoAnswer());
        }

        Assert.NotEqual(YouTubeResume.Attached, await night.TryResumeAsync(CancellationToken.None));
        Assert.Null(night.Broadcast);
        Assert.False(night.StillBound);

        // Before: Free, and the test started tonight's broadcast with no question.
        var hold = await HoldAsync(night);
        Assert.Equal((YouTubeStreamHold)expected, hold);
        Assert.Equal(held, StreamNightRules.TestHeldFor(night.State, hold));
        Assert.Equal(ask, StreamNightRules.TestAskWithoutYouTube(night.State, hold));
    }

    [Fact]
    public async Task BugHunt32_N1_YouTube_lets_go_and_the_next_look_up_does_not_bind_it_again()
    {
        SavedTonight();
        var night = Night();
        string? bound = null;
        _google.On(IsGetById, _ => bound is null ? NoAnswer() : FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, bound))));
        Assert.Equal(YouTubeResume.NoAnswer, await night.TryResumeAsync(CancellationToken.None));

        // YouTube answers at the test: still bound, and lets go.
        bound = "stream-1";
        _google.On(IsBind, _ => { bound = string.Empty; return FakeGoogle.Json(BroadcastJson("b1", "ready", Title, "")); });
        Assert.Equal(YouTubeStreamHold.Free, await HoldAsync(night));
        var letGo = Assert.Single(_google.Calls, IsBind);
        Assert.DoesNotContain("streamId", letGo.Url);

        // No longer waiting to go live: the clock's next look-up takes it back
        // without binding it to the club's key while the test sends.
        Assert.False(_store.Record!.GoLivePressed);
        Assert.Equal(YouTubeResume.Attached, await night.TryResumeAsync(CancellationToken.None));
        Assert.Single(_google.Calls, IsBind);
        Assert.Equal(YouTubeNightState.Scheduled, night.State);
    }

    [Fact]
    public void BugHunt32_N1_The_test_makes_tonights_night_when_signed_in()
    {
        var test = Between(Source("StreamNightFlow.cs"), "public async Task TestTheStreamAsync(", "internal static class StreamNightRules");
        // Before: "_night is { } night ?", so with no night made yet nothing was asked.
        Assert.Contains("(TierTwo ? NightFor() : _night) is { } night ? await night.LetGoOfTheStreamAsync(token)", test);
    }

    private bool _bindAnswers;

    /// <summary>Go live whose bind took effect on YouTube but whose answer never came.</summary>
    private async Task<YouTubeNight> BindAnswerLostAsync()
    {
        _google.On(IsListMine, _ => FakeGoogle.Json(Items()));
        _google.On(IsInsert, _ => FakeGoogle.Json(BroadcastJson("b1", "created", Title)));
        _google.On(IsBind, _ => _bindAnswers ? FakeGoogle.Json(BroadcastJson("b1", "ready", Title, "")) : NoAnswer());

        var night = Night();
        Assert.False(await night.GoLiveAsync(CancellationToken.None));
        Assert.Null(night.Broadcast);
        Assert.True(_store.Record!.GoLivePressed);
        _google.Calls.Clear();
        return night;
    }

    [Fact]
    public async Task BugHunt32_N2_A_bind_whose_answer_was_lost_still_holds_the_test()
    {
        var night = await BindAnswerLostAsync();
        _google.On(IsGetById, _ => NoAnswer());

        // Before: Free without asking, and the test went out on the club's key.
        var hold = await HoldAsync(night);
        Assert.Equal(YouTubeStreamHold.NoAnswer, hold);
        Assert.NotNull(StreamNightRules.TestHeldFor(night.State, hold));
        Assert.Contains(_google.Calls, IsGetById);
    }

    [Fact]
    public async Task BugHunt32_N2_Stop_ends_tonights_broadcast_the_night_never_took()
    {
        var night = await BindAnswerLostAsync();
        Assert.Equal("b1", night.SavedGoLiveId);

        // YouTube had applied the bind.
        _google.Calls.Clear();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))), once: true);
        _bindAnswers = true;

        // Before: Stop never reached YouTube and kept the record, so a restart went back to waiting to go live.
        Assert.True(await night.StopAsync(CancellationToken.None));
        Assert.Contains(_google.Calls, IsGetById);
        Assert.DoesNotContain("streamId", Assert.Single(_google.Calls, IsBind).Url);
        Assert.Equal(YouTubeNightState.Ended, night.State);
        Assert.Null(_store.Record);
        Assert.Null(night.SavedGoLiveId);

        // The flow's Stop takes it from the record too.
        var stop = Between(Source("StreamNightFlow.cs"), "public async Task<bool> StopStreamAsync(", "internal sealed record ChapterVideo(");
        Assert.Contains("(night.Broadcast ?? night.Yesterdays)?.Id ?? night.SavedGoLiveId", stop);
    }

    // ================================================================ N3: Stop while YouTube is still starting

    private async Task<YouTubeNight> WaitingNightAsync()
    {
        SavedTonight();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))), once: true);
        var night = Night();
        await night.ResumeAsync(CancellationToken.None);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        return night;
    }

    [Fact]
    public void BugHunt32_N3_Still_starting_is_only_the_two_starting_states()
    {
        Assert.True(YouTubeNight.StillStarting(Read(BroadcastJson("b1", "liveStarting", Title, "stream-1"))));
        Assert.True(YouTubeNight.StillStarting(Read(BroadcastJson("b1", "testStarting", Title, "stream-1"))));
        Assert.False(YouTubeNight.StillStarting(Read(BroadcastJson("b1", "live", Title, "stream-1"))));
        Assert.False(YouTubeNight.StillStarting(Read(BroadcastJson("b1", "ready", Title, "stream-1"))));
        Assert.False(YouTubeNight.StillStarting(null));
        Assert.DoesNotContain("link", YouTubeNight.StillStartingWords, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BugHunt32_N3_Stop_while_youtube_is_still_starting_ends_it_once_started_and_never_takes_it_as_live()
    {
        var night = await WaitingNightAsync();
        var wentLive = 0;
        night.WentLive += () => wentLive++;

        var lifeCycle = "liveStarting";
        var completed = false;
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", completed ? "complete" : lifeCycle, Title, "stream-1"))));
        _google.On(IsTransition, _ =>
        {
            if (lifeCycle != "live")
            {
                return FakeGoogle.Json(FakeGoogle.Error(403, "invalidTransition"), HttpStatusCode.Forbidden);
            }

            completed = true;
            return FakeGoogle.Json(BroadcastJson("b1", "complete", Title, "stream-1"));
        });

        // Before: "YouTube said no. Paste tonight's link by hand", which nothing was wrong with.
        Assert.False(await night.StopAsync(CancellationToken.None));
        Assert.Equal(YouTubeNight.StillStartingWords, night.Words);
        Assert.NotEqual(YouTubeWords.SomethingElse, night.Words);

        // YouTube finishes starting it: ended at the next look, not taken as live.
        lifeCycle = "live";

        for (var i = 0; i < 30 && night.State != YouTubeNightState.Ended; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await night.TickAsync(CancellationToken.None);
        }

        // Before: WentLive fired, a piece opened and phones got Watch live for a stopped stream.
        Assert.Equal(0, wentLive);
        Assert.Null(night.VideoId);
        Assert.True(completed);
        Assert.Equal(YouTubeNightState.Ended, night.State);
        Assert.Null(_store.Record);
    }

    [Fact]
    public async Task BugHunt32_N3_Go_live_after_such_a_stop_goes_live_as_usual()
    {
        var night = await WaitingNightAsync();
        var lifeCycle = "liveStarting";
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", lifeCycle, Title, "stream-1"))));
        _google.On(IsTransition, _ => FakeGoogle.Json(FakeGoogle.Error(403, "invalidTransition"), HttpStatusCode.Forbidden));
        Assert.False(await night.StopAsync(CancellationToken.None));

        // The director changes their mind and presses Go live again.
        _google.On(s => s.Method == HttpMethod.Put && s.Path.EndsWith("/liveBroadcasts"), _ => FakeGoogle.Json(BroadcastJson("b1", lifeCycle, Title, "stream-1")));
        Assert.True(await night.GoLiveAsync(CancellationToken.None));
        lifeCycle = "live";

        for (var i = 0; i < 30 && night.State != YouTubeNightState.Live; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await night.TickAsync(CancellationToken.None);
        }

        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b1", night.VideoId);
    }

    // ================================================================ N4, N5: Stop during Test the stream

    [Theory]
    // Before tonight's stream: the test's own stream, or nothing sending.
    [InlineData(true, true, true, false, null, false, true)]
    [InlineData(true, false, false, false, null, false, true)]
    [InlineData(true, true, true, false, (int)YouTubeNightState.Ended, false, true)]
    // No test running: a Stop as before.
    [InlineData(false, false, true, false, null, false, false)]
    // A test over tonight's live stream: Stop stops the stream.
    [InlineData(true, false, true, true, (int)YouTubeNightState.Live, false, false)]
    // OBS started by hand for the test: the director's own stream.
    [InlineData(true, false, true, false, null, false, false)]
    // A piece open before the test began, or Go live on its way, or yesterday's left on.
    [InlineData(true, true, true, true, null, false, false)]
    [InlineData(true, true, true, false, (int)YouTubeNightState.WaitingForLive, false, false)]
    [InlineData(true, true, true, false, null, true, false)]
    public void BugHunt32_N4_When_stop_only_ends_the_test(
        bool testRunning, bool testsOwnStream, bool obsStreaming, bool pieceOpenBefore, int? state, bool yesterdays, bool onlyTheTest) =>
        Assert.Equal(onlyTheTest, StreamNightRules.StopEndsOnlyTheTest(
            testRunning, testsOwnStream, obsStreaming, pieceOpenBefore, (YouTubeNightState?)state, yesterdays));

    private sealed class Screen : IStreamNightScreen
    {
        public List<string> Questions { get; } = new();
        public List<string> Live { get; } = new();
        public List<string> YouTube { get; } = new();
        public void SayLive(string words) { lock (Live) { Live.Add(words); } }
        public void SayObs(string words) { }
        public void SayYouTube(string words) { lock (YouTube) { YouTube.Add(words); } }
        public bool Confirm(string question, string title) { lock (Questions) { Questions.Add(question); } return true; }
        public (string Server, string Key)? AskForClubStreamKey() => null;
        public void ShowStreamKey(string server, string key) { }
        public void HideStreamKey() { }
        public void ShowBeRightBack(bool on) { }
        public void SetChapters(string block, bool showCopyButton) { }
        public void ShowTesting(bool on) { }
        public void RunStep(StreamRun.Report report) { }
        public bool YouTubeStudioShowsPicture => false;
        public void ShowTestLines(string lines, string? phoneLink) { }
        public void LookAtObsSoon() { }
        public void VideoFieldsChanged() { }
        public void CheckTheLinkSoon() { }
        public void AskTheRelaySoon() { }
    }

    [Fact]
    public async Task BugHunt32_N4_Stop_during_the_test_before_racing_only_ends_the_test()
    {
        // HeatCaller starts and stops OBS's stream with Go live, so the test starts OBS's stream itself.
        using var obs = new FakeObs { FollowsStartStop = true };
        var settings = TestLinks.Settings(obs.Port);
        settings.RelayEnabled = true;
        settings.RelayBaseUrl = "https://relay.example.test";
        settings.RelayClub = "thunder-valley";
        settings.ObsStartStopWithGoLive = true;
        var tonight = new StreamTonight();
        using var link = TestLinks.Make(settings, tonight);
        link.Start();
        Assert.True(await TestLinks.Within(TimeSpan.FromSeconds(10), () => link.Status.Connected), link.State);

        var screen = new Screen();
        var clock = new FakeClock();
        var flow = new StreamNightFlow(new StreamNightParts
        {
            Settings = settings,
            Obs = () => link,
            Tonight = () => tonight,
            Plan = () => YouTubeNightPlan.For(settings, "Thunder Valley RC", DateTime.Now),
            ObsOnThisPc = () => true,
            ObsCollectionCurrent = () => true,
            ServerRunning = () => true,
            PageAnswers = (_, _) => Task.FromResult(true),
            UtcNow = () => clock.Utc,
            PeakNotePath = () => _data.PathOf("youtube-peak.txt"),
            Delay = (wait, token) => Task.Delay(TimeSpan.FromMilliseconds(5), token),
        }, screen);

        var test = flow.TestTheStreamAsync(CancellationToken.None);
        Assert.True(await TestLinks.Within(TimeSpan.FromSeconds(10), () => flow.Testing && link.Status.Streaming));
        Assert.True(flow.StopEndsOnlyTheTest);

        Assert.True(await flow.StopStreamAsync(CancellationToken.None));
        await test;
        await Task.Delay(300);

        // Before: "Stop tonight's stream?", That's it for tonight on air, and a second stop to OBS.
        Assert.Contains(StreamNightRules.StopTheTestQuestion, screen.Questions);
        Assert.Equal(1, obs.RequestTypes.Count(t => t == "StopStream"));
        Assert.DoesNotContain(obs.Requests, r => r.Type == "SetCurrentProgramScene" && r.Data.Contains("it for tonight"));
        Assert.Equal(StreamNightRules.TestStoppedWords, flow.LiveWords);
        Assert.NotEqual(ObsSetupPlan.ThatsIt, flow.TopTailWanted);
        Assert.False(flow.StopEndsOnlyTheTest);
    }

    [Fact]
    public void BugHunt32_N5_A_stop_that_only_ends_the_test_writes_no_stream_ended_line()
    {
        // Before: the test's open piece and its stream noted the end, so "Stream ended" followed.
        Assert.False(StreamWiring.StopNotesTonightsEnd(pieceOpen: true, obsSending: true, stopEndsOnlyTheTest: true));
        Assert.True(StreamWiring.StopNotesTonightsEnd(pieceOpen: true, obsSending: true, stopEndsOnlyTheTest: false));
        Assert.True(StreamWiring.StopNotesTonightsEnd(pieceOpen: false, obsSending: true, stopEndsOnlyTheTest: false));
        Assert.False(StreamWiring.StopNotesTonightsEnd(pieceOpen: false, obsSending: false, stopEndsOnlyTheTest: false));

        var stop = Between(Source("MainForm.StreamPage.cs"), "private void StreamStop(Button? button)", "private readonly StreamPageLayout.StopHold");
        var noted = stop.IndexOf("StreamWiring.StopNotesTonightsEnd(since is not null, _obsLink?.Status.Streaming == true, Flow.StopEndsOnlyTheTest)", StringComparison.Ordinal);
        Assert.True(noted >= 0, stop);
        Assert.True(noted < stop.IndexOf("if (await Flow.StopStreamAsync(ct))", StringComparison.Ordinal));
    }

    // ================================================================ N6: Be right back after OBS gave up

    [Theory]
    // Before: true, so Be right back was taken off while OBS still showed it.
    [InlineData(false, true, false, true, false)]
    [InlineData(true, true, false, true, false)]
    // As before when it isn't a come-back.
    [InlineData(false, true, false, false, true)]
    [InlineData(true, false, false, false, true)]
    [InlineData(false, true, true, false, false)]
    [InlineData(false, false, false, false, false)]
    public void BugHunt32_N6_Go_live_after_obs_gave_up_keeps_be_right_back(
        bool startingSoon, bool connected, bool streaming, bool cameBack, bool off) =>
        Assert.Equal(off, StreamNightRules.GoLiveTakesBeRightBackOff(startingSoon, connected, streaming, cameBack));

    [Fact]
    public void BugHunt32_N6_Go_live_passes_the_come_back_to_the_check()
    {
        var start = Between(Source("StreamNightFlow.cs"), "private async Task StartObsForGoLiveAsync(", "public async Task<bool> StopStreamAsync(");
        Assert.Contains("StreamNightRules.GoLiveTakesBeRightBackOff(startingSoon, status.Connected, status.Streaming, cameBack)", start);
    }

    // ================================================================ N7: the peak outlives a restart

    [Fact]
    public void BugHunt32_N7_The_peak_note_reads_back_what_was_written()
    {
        var path = _data.PathOf("youtube-peak.txt");
        Assert.Equal((string.Empty, 0), ViewersPeakNote.Read(path));

        ViewersPeakNote.Write(path, (Tonight, 60));
        Assert.Equal((Tonight, 60), ViewersPeakNote.Read(path));

        Assert.Equal((string.Empty, 0), ViewersPeakNote.Parse("rubbish"));
        Assert.Equal((string.Empty, 0), ViewersPeakNote.Parse(null));
        Assert.Equal((Tonight, 7), ViewersPeakNote.Parse(ViewersPeakNote.Text((Tonight, 7))));
    }

    private StreamNightFlow PeakFlow(string notePath) => new(new StreamNightParts
    {
        Settings = new AppSettings { VideoEnabled = true, YouTubeReusableStreamId = "stream-1" },
        Obs = () => null,
        Tonight = () => new StreamTonight(),
        YouTube = () => new YouTubeLive(_http, new FakeAccess()),
        SignedIn = () => true,
        Plan = Plan,
        NightStore = () => _store,
        PeakNotePath = () => notePath,
        UtcNow = () => _clock.Utc,
        Post = action => action(),
    }, new Screen());

    [Fact]
    public async Task BugHunt32_N7_A_restart_keeps_tonights_most_watching()
    {
        var path = _data.PathOf("youtube-peak.txt");
        var tonightLocal = new DateTime(2026, 11, 12, 21, 0, 0, DateTimeKind.Local);

        // Live, and 60 watching at the viewers check.
        SavedTonight();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "live", Title, "stream-1", actualStart: GoogleHttp.IsoUtc(_clock.Utc)))));
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson));
        _google.On(HttpMethod.Get, "/videos", """{"items":[{"id":"b1","status":{},"liveStreamingDetails":{"concurrentViewers":"60"}}]}""");

        var first = PeakFlow(path);
        var night = first.NightFor()!;
        Assert.Equal(YouTubeResume.Attached, await night.TryResumeAsync(CancellationToken.None));

        for (var i = 0; i < 25 && night.PeakViewers == 0; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(30));
            await night.TickAsync(CancellationToken.None);
        }

        Assert.Equal(60, first.PeakViewersTonight(tonightLocal));

        // HeatCaller restarts (after Stop let the night's record go).
        _store.Record = null;
        var again = PeakFlow(path);

        // Before: null, so the sponsor report and the closing checklist left the viewers out.
        Assert.Equal(60, again.PeakViewersTonight(tonightLocal));

        // The next race night starts again.
        Assert.Null(again.PeakViewersTonight(tonightLocal.AddDays(1)));
    }

    // ================================================================ Lookback NL1: the end Stop waited for is said

    private StreamNightFlow SignedInFlow(Screen screen, bool signedIn = true) => new(new StreamNightParts
    {
        Settings = new AppSettings { VideoEnabled = true, YouTubeReusableStreamId = "stream-1" },
        Obs = () => null,
        Tonight = () => _tonight,
        YouTube = () => new YouTubeLive(_http, new FakeAccess()),
        SignedIn = () => signedIn,
        Plan = Plan,
        NightStore = () => _store,
        PeakNotePath = () => _data.PathOf("youtube-peak.txt"),
        UtcNow = () => _clock.Utc,
        PageAnswers = (_, _) => Task.FromResult(true),
        Delay = (wait, token) => Task.Delay(TimeSpan.FromMilliseconds(5), token),
        Post = action => action(),
    }, screen);

    private readonly StreamTonight _tonight = new();

    [Theory]
    [InlineData("complete")]
    [InlineData("live")]
    public async Task BugHunt32_NL1_The_end_stop_waited_for_is_said(string then)
    {
        var night = await WaitingNightAsync();
        var lifeCycle = "liveStarting";
        var completed = false;
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", completed ? "complete" : lifeCycle, Title, "stream-1"))));
        _google.On(IsTransition, _ =>
        {
            if (lifeCycle != "live")
            {
                return FakeGoogle.Json(FakeGoogle.Error(403, "invalidTransition"), HttpStatusCode.Forbidden);
            }

            completed = true;
            return FakeGoogle.Json(BroadcastJson("b1", "complete", Title, "stream-1"));
        });

        Assert.False(await night.StopAsync(CancellationToken.None));
        Assert.True(night.EndsOnceStarted);

        // YouTube finishes starting it (HeatCaller ends it), or ends it itself.
        lifeCycle = then;

        for (var i = 0; i < 30 && night.State != YouTubeNightState.Ended; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await night.TickAsync(CancellationToken.None);
        }

        // Before: Ended with no words, so the promise to end it stayed up all night.
        Assert.Equal(YouTubeNightState.Ended, night.State);
        Assert.Equal(YouTubeNight.EndedOnceStartedWords, night.Words);
        Assert.False(night.EndsOnceStarted);
    }

    [Fact]
    public void BugHunt32_NL1_The_going_live_card_swaps_the_promise_for_the_end()
    {
        var stop = YouTubeNight.StillStartingWords + " OBS's stream stopped.";
        Assert.Equal(YouTubeNight.EndedOnceStartedWords + " OBS's stream stopped.", StreamNightRules.LiveWordsOnceEnded(stop, YouTubeNight.EndedOnceStartedWords));
        Assert.Null(StreamNightRules.LiveWordsOnceEnded("Something else.", YouTubeNight.EndedOnceStartedWords));
        Assert.Null(StreamNightRules.LiveWordsOnceEnded(stop, YouTubeWords.SomethingElse));
    }

    [Fact]
    public async Task BugHunt32_NL1_Both_cards_say_the_end_after_a_stop_youtube_was_still_starting()
    {
        var screen = new Screen();
        var flow = SignedInFlow(screen);
        SavedTonight();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))), once: true);
        var night = flow.NightFor()!;
        await night.ResumeAsync(CancellationToken.None);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);

        var lifeCycle = "liveStarting";
        var completed = false;
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", completed ? "complete" : lifeCycle, Title, "stream-1"))));
        _google.On(IsTransition, _ =>
        {
            if (lifeCycle != "live")
            {
                return FakeGoogle.Json(FakeGoogle.Error(403, "invalidTransition"), HttpStatusCode.Forbidden);
            }

            completed = true;
            return FakeGoogle.Json(BroadcastJson("b1", "complete", Title, "stream-1"));
        });

        await flow.StopStreamAsync(CancellationToken.None);
        Assert.Contains(YouTubeNight.StillStartingWords, flow.LiveWords);

        // Still this Stop's, so the once-a-minute look doesn't take the end for YouTube's own.
        Assert.True(flow.StoppedHere("b1"));

        lifeCycle = "live";

        for (var i = 0; i < 30 && night.State != YouTubeNightState.Ended; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await night.TickAsync(CancellationToken.None);
        }

        // Before: both cards kept "HeatCaller ends it as soon as YouTube has" for the rest of the night.
        Assert.True(completed);
        Assert.Equal(YouTubeNight.EndedOnceStartedWords, screen.YouTube.Last());
        Assert.DoesNotContain(YouTubeNight.StillStartingWords, flow.LiveWords);
        Assert.Contains(YouTubeNight.EndedOnceStartedWords, flow.LiveWords);
    }

    // ================================================================ Lookback NL2: a test YouTube never cleared

    [Fact]
    public void BugHunt32_NL2_What_counts_as_a_test_youtube_never_cleared()
    {
        Assert.True(StreamNightRules.TestWentUnchecked(YouTubeStreamHold.NoAnswer, false));
        Assert.True(StreamNightRules.TestWentUnchecked(YouTubeStreamHold.AllowanceGone, false));
        Assert.True(StreamNightRules.TestWentUnchecked(YouTubeStreamHold.Free, true));
        Assert.False(StreamNightRules.TestWentUnchecked(YouTubeStreamHold.Free, false));

        // A cleared test keeps its words; one never cleared makes no claim about tonight's broadcast.
        Assert.Equal(StreamNightRules.StopTheTestQuestion, StreamNightRules.StopTheTestQuestionFor(false, false));
        Assert.Equal(StreamNightRules.TestStoppedWords, StreamNightRules.TestStoppedWordsFor(false, null));

        foreach (var ends in new[] { true, false })
        {
            Assert.DoesNotContain("hasn't started", StreamNightRules.StopTheTestQuestionFor(true, ends));
        }

        Assert.DoesNotContain("Nothing went out", StreamNightRules.TestStoppedWordsFor(true, null));
        Assert.Equal("Testing stopped. " + YouTubeWords.NeverWentLive, StreamNightRules.TestStoppedWordsFor(true, YouTubeWords.NeverWentLive));
    }

    [Fact]
    public async Task BugHunt32_NL2_Stop_after_test_anyway_ends_tonights_broadcast_on_youtube()
    {
        // Go live was pressed for b1 and YouTube gives no answer at Test the stream: the director says Test anyway.
        SavedTonight();
        var answering = false;
        var completed = false;
        _google.On(IsGetById, _ => !answering ? NoAnswer()
            : FakeGoogle.Json(Items(BroadcastJson("b1", completed ? "complete" : "live", Title, "stream-1"))));
        _google.On(IsTransition, _ =>
        {
            completed = true;
            return FakeGoogle.Json(BroadcastJson("b1", "complete", Title, "stream-1"));
        });

        var screen = new Screen();
        var flow = SignedInFlow(screen);
        var test = flow.TestTheStreamAsync(CancellationToken.None);
        Assert.True(await TestLinks.Within(TimeSpan.FromSeconds(10), () => flow.Testing));
        Assert.Contains(StreamNightRules.TestAskWithNoAnswer, screen.Questions);
        Assert.True(flow.StopEndsOnlyTheTest);

        // The test's stream on the club's key put tonight's broadcast on air; YouTube answers again.
        answering = true;
        Assert.True(await flow.StopStreamAsync(CancellationToken.None));
        await test;

        // Before: "Tonight's stream hasn't started", "Nothing went out on tonight's broadcast", and it stayed on air.
        Assert.Contains(StreamNightRules.StopTheTestQuestionFor(true, true), screen.Questions);
        Assert.True(completed);
        Assert.DoesNotContain("Nothing went out", flow.LiveWords);
        Assert.Equal("Testing stopped. " + YouTubeNight.EndedOnceStartedWords, flow.LiveWords);
    }

    [Fact]
    public async Task BugHunt32_NL2_Signed_out_with_tonights_broadcast_saved_the_stop_says_to_look()
    {
        SavedTonight();
        var screen = new Screen();
        var flow = SignedInFlow(screen, signedIn: false);
        var test = flow.TestTheStreamAsync(CancellationToken.None);
        Assert.True(await TestLinks.Within(TimeSpan.FromSeconds(10), () => flow.Testing));
        Assert.True(flow.StopEndsOnlyTheTest);

        Assert.True(await flow.StopStreamAsync(CancellationToken.None));
        await test;

        // Before: "Nothing went out on tonight's broadcast", which HeatCaller couldn't know.
        Assert.Contains(StreamNightRules.StopTheTestQuestionFor(true, false), screen.Questions);
        Assert.Equal(StreamNightRules.TestStoppedUncheckedWords, flow.LiveWords);
    }
}
