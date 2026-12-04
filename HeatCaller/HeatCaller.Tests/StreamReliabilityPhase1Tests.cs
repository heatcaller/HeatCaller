using HeatCaller;
using Xunit;
using static HeatCaller.Tests.StreamSetupYouTubeCallsTests;

namespace HeatCaller.Tests;

/// <summary>
/// Phase 1 of plans/stream-reliability-plan.md (3 Dec 2026): Test the stream
/// can pass by itself for a club signed in to YouTube. Before it, the test let
/// go of tonight's broadcast and then waited for that broadcast's video link
/// and a box ticked by hand, so it always ran out at two minutes; and the
/// guide's last step ticked anyway while a YouTube stream was saved.
/// </summary>
public sealed class StreamReliabilityPhase1Tests
{
    private static StreamWiring.TestFacts SignedInGood(bool? youTube) => new()
    {
        ObsConnected = true,
        ObsStreaming = true,
        ObsBytesGrowing = true,
        OverlayAnswered = true,
        PublishingOn = true,
        SignedIn = true,
        YouTubeGetsPicture = youTube,
    };

    [Fact]
    public void Signed_in_the_test_passes_once_YouTube_gets_the_picture_with_no_tick_and_no_link()
    {
        var lines = StreamWiring.TestLines(SignedInGood(true));

        Assert.DoesNotContain(lines, l => l.Check is StreamWiring.TestCheck.YouTubeShowsPicture or StreamWiring.TestCheck.LinkPlayable);
        Assert.Contains(lines, l => l.Check == StreamWiring.TestCheck.YouTubeGetsPicture && l.Passed == true);

        var verdict = StreamWiring.TestVerdict(lines, timeUp: false);
        Assert.True(verdict.Passed);
        Assert.Equal("Everything works, from the camera to YouTube.", verdict.Words);
    }

    [Fact]
    public void Signed_in_the_test_waits_on_YouTube_as_YouTubes_step_not_the_directors()
    {
        var lines = StreamWiring.TestLines(SignedInGood(null));

        Assert.Null(StreamWiring.TestVerdict(lines, timeUp: false).Passed);
        Assert.Equal(StreamRun.Id.TestYouTube, StreamRun.TestStepFor(lines));
        Assert.Equal(StreamRun.Who.YouTube, StreamRun.For(StreamRun.Id.TestYouTube).Who);
    }

    [Fact]
    public void Signed_in_YouTube_not_getting_the_picture_fails_with_a_reason()
    {
        var verdict = StreamWiring.TestVerdict(StreamWiring.TestLines(SignedInGood(false)), timeUp: false);

        Assert.False(verdict.Passed);
        Assert.Equal(StreamWiring.YouTubeNotGettingWords, verdict.Words);
        Assert.Contains("club's key", verdict.Words, StringComparison.Ordinal);
    }

    [Fact]
    public void A_refusal_getting_the_clubs_stream_is_said_in_place_of_the_YouTube_check()
    {
        var facts = SignedInGood(false) with { YouTubeRefused = "YouTube says the sign-in has run out." };

        Assert.Equal("YouTube says the sign-in has run out.", StreamWiring.TestVerdict(StreamWiring.TestLines(facts), timeUp: false).Words);
    }

    [Fact]
    public void Signed_in_with_publishing_off_still_fails_on_it()
    {
        var facts = SignedInGood(true) with { PublishingOn = false };

        Assert.False(StreamWiring.TestVerdict(StreamWiring.TestLines(facts), timeUp: false).Passed);
    }

    [Fact]
    public void A_club_that_pastes_a_link_keeps_the_box_and_the_link_checks()
    {
        var lines = StreamWiring.TestLines(SignedInGood(null) with { SignedIn = false });

        Assert.Contains(lines, l => l.Check == StreamWiring.TestCheck.YouTubeShowsPicture);
        Assert.Contains(lines, l => l.Check == StreamWiring.TestCheck.LinkPlayable);
        Assert.DoesNotContain(lines, l => l.Check == StreamWiring.TestCheck.YouTubeGetsPicture);
    }

    [Theory]
    [InlineData("active", 1, true)]
    [InlineData("ACTIVE", null, true)]
    [InlineData("inactive", 10, null)]
    [InlineData("ready", 39, null)]
    [InlineData("inactive", 40, false)]
    [InlineData(null, 60, false)]
    [InlineData(null, null, null)]
    public void YouTube_gets_the_picture_from_its_stream_status_and_how_long_OBS_has_sent(string? status, int? sentSeconds, bool? expected)
    {
        TimeSpan? sent = sentSeconds is { } s ? TimeSpan.FromSeconds(s) : null;
        Assert.Equal(expected, StreamWiring.YouTubeGetsPictureFrom(status, sent));
    }

    [Fact]
    public void A_saved_stream_alone_no_longer_ticks_the_last_step()
    {
        Assert.False(StreamPageLayout.CountsAsTested(testPassedThisRun: false, realVideoTonight: false));
        Assert.True(StreamPageLayout.CountsAsTested(testPassedThisRun: true, realVideoTonight: false));
        Assert.True(StreamPageLayout.CountsAsTested(testPassedThisRun: false, realVideoTonight: true));

        var page = Source("MainForm.StreamPage.cs");
        Assert.Contains("Tested = _settings.StreamTestPassed,", page, StringComparison.Ordinal);
        Assert.DoesNotContain("_settings.StreamTestPassed || _settings.YouTubeReusableStreamId", page, StringComparison.Ordinal);
    }

    [Fact]
    public void A_club_already_streaming_keeps_its_tick_once()
    {
        var streaming = new AppSettings { YouTubeReusableStreamId = "s1" };
        Assert.True(StreamPageLayout.CarryOverTestedOnce(streaming));
        Assert.True(streaming.StreamTestPassed);

        // After the one pass, a stream made later (by Go live or the test) ticks nothing.
        var fresh = new AppSettings();
        Assert.True(StreamPageLayout.CarryOverTestedOnce(fresh));
        Assert.False(fresh.StreamTestPassed);
        fresh.YouTubeReusableStreamId = "s2";
        Assert.False(StreamPageLayout.CarryOverTestedOnce(fresh));
        Assert.False(fresh.StreamTestPassed);

        Assert.Contains("StreamPageLayout.CarryOverTestedOnce(_settings)", Source("MainForm.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_flow_asks_YouTube_about_the_clubs_stream_and_the_box_hides_when_signed_in()
    {
        var flow = Source("StreamNightFlow.cs");
        Assert.Contains("await ClubStreamForTestAsync(api, obs, token)", flow, StringComparison.Ordinal);
        Assert.Contains("asking.GetStreamAsync(clubStream.Id, token)", flow, StringComparison.Ordinal);
        Assert.Contains("YouTubeGetsPicture = youTubeRefused is not null ? false : StreamWiring.YouTubeGetsPictureFrom(", flow, StringComparison.Ordinal);

        Assert.Contains("TierTwo && !_testUnchecked && _p.YouTube() is { } api", flow, StringComparison.Ordinal);
        Assert.Contains("_screen.ShowStudioTick(clubStream is null && youTubeRefused is null);", flow, StringComparison.Ordinal);
        Assert.Contains("public void ShowStudioTick(bool on) => form._testYouTubeShows.Visible = on;", Source("MainForm.StreamSetup.cs"), StringComparison.Ordinal);
    }

    // ---- Lookback: the whole test, against a fake OBS and a fake YouTube ----

    private sealed class Screen : IStreamNightScreen
    {
        public List<string> Live { get; } = new();
        public bool? StudioTick { get; private set; }
        public void SayLive(string words) { lock (Live) { Live.Add(words); } }
        public void SayObs(string words) { }
        public void SayYouTube(string words) { }
        public bool Confirm(string question, string title) => true;
        public (string Server, string Key)? AskForClubStreamKey() => null;
        public void ShowStreamKey(string server, string key) { }
        public void HideStreamKey() { }
        public void ShowBeRightBack(bool on) { }
        public void SetChapters(string block, bool showCopyButton) { }
        public void ShowTesting(bool on) { }
        public void ShowStudioTick(bool on) => StudioTick = on;
        public void RunStep(StreamRun.Report report) { }
        public bool YouTubeStudioShowsPicture => false;
        public void ShowTestLines(string lines, string? phoneLink) { }
        public void LookAtObsSoon() { }
        public void VideoFieldsChanged() { }
        public void CheckTheLinkSoon() { }
        public void AskTheRelaySoon() { }
    }

    private static async Task<(Screen Screen, StreamNightFlow Flow, FakeGoogle Google)> RunTestAsync(Func<int, string> streamStatusOnAsk)
    {
        using var obs = new FakeObs { FollowsStartStop = true, BytesPerAnswer = 1000 };
        var settings = TestLinks.Settings(obs.Port);
        settings.RelayEnabled = true;
        settings.ObsStartStopWithGoLive = true;
        settings.YouTubeReusableStreamId = "stream-1";
        var tonight = new StreamTonight();
        using var link = TestLinks.Make(settings, tonight);
        link.Start();
        Assert.True(await TestLinks.Within(TimeSpan.FromSeconds(10), () => link.Status.Connected), link.State);

        var clock = new FakeClock();
        var google = new FakeGoogle(clock);
        var asks = 0;
        google.On(s => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveStreams"),
            _ => FakeGoogle.Json(Items(StreamJson.Replace("\"ready\"", "\"" + streamStatusOnAsk(asks++) + "\""))));
        google.On(HttpMethod.Get, "/liveBroadcasts", Items());

        var screen = new Screen();
        var flow = new StreamNightFlow(new StreamNightParts
        {
            Settings = settings,
            Obs = () => link,
            Tonight = () => tonight,
            YouTube = () => new YouTubeLive(clock.Http(google), new FakeAccess()),
            SignedIn = () => true,
            Plan = () => YouTubeNightPlan.For(settings, "Thunder Valley RC", DateTime.Now),
            NightStore = () => new MemoryNightStore(),
            ObsOnThisPc = () => true,
            ObsCollectionCurrent = () => true,
            ServerRunning = () => true,
            PageAnswers = (_, _) => Task.FromResult(true),
            UtcNow = () => clock.Utc,
            Delay = async (wait, token) =>
            {
                clock.Advance(wait);
                await Task.Delay(TimeSpan.FromMilliseconds(300), token);
            },
            Post = action => action(),
        }, screen);

        await flow.TestTheStreamAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(60));
        return (screen, flow, google);
    }

    [Fact]
    public async Task A_signed_in_test_passes_by_itself_once_YouTube_says_the_stream_is_active()
    {
        var (screen, flow, google) = await RunTestAsync(ask => ask < 2 ? "ready" : "active");

        Assert.NotNull(flow.TestedUtc);
        Assert.Contains(screen.Live, l => l.Contains("from the camera to YouTube", StringComparison.Ordinal));
        Assert.False(screen.StudioTick);
        Assert.Equal(0, google.Count(HttpMethod.Post, "/liveBroadcasts"));
    }

    [Fact]
    public async Task A_signed_in_test_says_YouTube_isnt_getting_the_picture_when_it_never_is()
    {
        var (screen, flow, _) = await RunTestAsync(_ => "inactive");

        Assert.Null(flow.TestedUtc);
        Assert.Contains(screen.Live, l => l.Contains(StreamWiring.YouTubeNotGettingWords, StringComparison.Ordinal));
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
