using System.Net;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 (29 Nov 2026), the Stream page's background watch and how
/// tonight's stream ends: a failed YouTube call ended the watch for good
/// (#13); HeatCaller's own Stop was taken for YouTube ending the broadcast
/// (#12); a link to an earlier stream dated tonight's pieces to last week
/// (#14); a stream whose OBS had gone could never be ended (#17); Set up OBS
/// wrote to the OBS card off the window's thread (#40); and a new night's Go
/// live was refused on yesterday's used-up allowance (#43).
/// </summary>
public sealed class BugHunt25_StreamEndStatesTests
{
    private const string Video = "A_JSVfrQYyM";
    private static readonly DateTime Began = new(2026, 11, 29, 19, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Ended = new(2026, 11, 29, 21, 58, 59, DateTimeKind.Utc);
    private static readonly DateTime Now = new(2026, 11, 29, 21, 59, 40, DateTimeKind.Utc);

    private static StreamNightRules.EndedStep Step(
        DateTime? ended = null, string? openVideo = Video, DateTime? openSince = null, bool noPiece = false,
        string? seen = null, bool stoppedHere = false, bool obsSending = true) =>
        StreamNightRules.WhenYouTubeEnded(
            Video, ended ?? Ended, noPiece ? null : openVideo, noPiece ? null : openSince ?? Began, seen, stoppedHere, obsSending, Now);

    // ---------------------------------------------------------------- #12, #14, #17: YouTube says the video ended

    [Fact]
    public void YouTube_ending_tonights_broadcast_while_obs_sends_ends_the_piece_and_starts_a_new_one_once()
    {
        Assert.Equal(StreamNightRules.EndedStep.EndPieceAndStartNew, Step());

        // The same video, heard again a minute later: no second new piece.
        Assert.Equal(StreamNightRules.EndedStep.Nothing, Step(seen: Video));
    }

    [Fact]
    public void BugHunt25_12_A_stop_pressed_here_is_not_youtube_ending_the_broadcast()
    {
        Assert.Equal(StreamNightRules.EndedStep.Nothing, Step(stoppedHere: true));
        Assert.Equal(StreamNightRules.EndedStep.Nothing, Step(stoppedHere: true, obsSending: false));
    }

    [Fact]
    public void BugHunt25_14_A_video_that_ended_before_the_piece_began_changes_nothing()
    {
        // Last week's link, pasted into tonight's open piece by mistake.
        Assert.Equal(StreamNightRules.EndedStep.Nothing, Step(ended: Began.AddDays(-7)));
        Assert.Equal(StreamNightRules.EndedStep.Nothing, Step(ended: Began.AddDays(-7), obsSending: false));

        // An earlier broadcast from today that ended a moment before this piece began.
        Assert.Equal(StreamNightRules.EndedStep.Nothing, Step(ended: Began.AddSeconds(-1)));

        // An end that hasn't happened yet can't be right either.
        Assert.Equal(StreamNightRules.EndedStep.Nothing, Step(ended: Now.AddHours(1)));
    }

    [Fact]
    public void BugHunt25_17_With_obs_gone_the_piece_ends_and_no_empty_one_is_opened()
    {
        Assert.Equal(StreamNightRules.EndedStep.EndPiece, Step(obsSending: false));
    }

    [Fact]
    public void A_piece_that_has_moved_on_since_youtube_was_asked_is_left_alone()
    {
        Assert.Equal(StreamNightRules.EndedStep.Nothing, Step(noPiece: true));
        Assert.Equal(StreamNightRules.EndedStep.Nothing, Step(openVideo: "newVideo123"));
        Assert.Equal(StreamNightRules.EndedStep.Nothing, Step(openVideo: string.Empty));
    }

    [Fact]
    public void BugHunt25_12_14_17_The_window_asks_the_rule_before_touching_the_pieces()
    {
        var source = Source("MainForm.Stream.cs");
        var handler = Between(source, "private void OnYouTubeEnded(", "private void CheckStreamLinkNow(");

        Assert.Contains("StreamNightRules.WhenYouTubeEnded(", handler);
        Assert.Contains("StoppedHere(video)", handler);
        Assert.Contains("obs.Connected && obs.Streaming", handler);
        Assert.True(
            handler.IndexOf("StreamNightRules.WhenYouTubeEnded(", StringComparison.Ordinal) < handler.IndexOf("tonight.Stopped(", StringComparison.Ordinal),
            "The pieces are changed only after the rule has said what to do.");

        // #16: the flow hears of the end before the new, empty piece is opened.
        Assert.True(
            handler.IndexOf("NoteYouTubeEnded(video)", StringComparison.Ordinal) < handler.IndexOf("tonight.Started(", StringComparison.Ordinal),
            "The flow must know the video ended before a new piece opens.");
    }

    // ---------------------------------------------------------------- #17: Stop with OBS gone

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    public void BugHunt25_17_Stop_ends_the_piece_itself_when_it_ended_the_broadcast_or_obs_cant_be_reached(bool endedOnYouTube, bool obsReachable, bool ends) =>
        Assert.Equal(ends, StreamNightRules.StopEndsThePiece(endedOnYouTube, obsReachable));

    /// <summary>The window, for a flow that only needs its questions answered yes.</summary>
    private sealed class YesScreen(bool answer = true) : IStreamNightScreen
    {
        public string YouTubeSaid { get; private set; } = string.Empty;

        public void SayLive(string words) { }

        public void SayObs(string words) { }

        public void SayYouTube(string words) => YouTubeSaid = words;

        public bool Confirm(string question, string title) => answer;

        public (string Server, string Key)? AskForClubStreamKey() => null;

        public void ShowStreamKey(string server, string key) { }

        public void HideStreamKey() { }

        public void ShowBeRightBack(bool on) { }

        public void SetChapters(string block, bool showCopyButton) { }

        public void ShowTesting(bool on) { }

        public bool YouTubeStudioShowsPicture => false;

        public void ShowTestLines(string lines, string? phoneLink) { }

        public void LookAtObsSoon() { }

        public void VideoFieldsChanged() { }

        public void CheckTheLinkSoon() { }

        public void AskTheRelaySoon() { }
    }

    [Fact]
    public async Task BugHunt25_17_Stop_with_no_obs_to_reach_ends_tonights_piece_and_says_so()
    {
        var settings = new AppSettings { VideoEnabled = true };
        var tonight = new StreamTonight(null, DateTime.UtcNow);
        tonight.Started(DateTime.UtcNow.AddMinutes(-30));
        Assert.True(tonight.Live);

        var flow = new StreamNightFlow(new StreamNightParts
        {
            Settings = settings,
            Obs = () => null,
            Tonight = () => tonight,
            Plan = () => YouTubeNightPlan.For(settings, "Thunder Valley RC", DateTime.Now),
        }, new YesScreen());

        await flow.StopStreamAsync(CancellationToken.None);

        Assert.False(tonight.Live);
        Assert.NotNull(Assert.Single(tonight.Pieces).EndedUtc);

        // Lookback: not signed in, so nothing was ended on YouTube. The words
        // must not claim the stream was ended, and must send the director to
        // YouTube Studio.
        Assert.StartsWith(StreamNightRules.ClosedHereOnlyWords, flow.LiveWords);
        Assert.Contains("end the stream in YouTube Studio", flow.LiveWords);
        Assert.DoesNotContain("has ended tonight's stream", flow.LiveWords);
    }

    [Fact]
    public void BugHunt25_17_Lookback_Stop_without_obs_says_ended_only_when_the_broadcast_was_ended_here()
    {
        Assert.Equal(StreamNightRules.EndedHereWords, StreamNightRules.StoppedWithoutObsWords(endedOnYouTube: true));
        Assert.DoesNotContain("YouTube Studio", StreamNightRules.EndedHereWords);

        var notEnded = StreamNightRules.StoppedWithoutObsWords(endedOnYouTube: false);
        Assert.Equal(StreamNightRules.ClosedHereOnlyWords, notEnded);
        Assert.Contains("end the stream in YouTube Studio", notEnded);
        Assert.Contains("press Stop Streaming in OBS", notEnded);
        Assert.DoesNotContain("has ended", notEnded);

        // Stop asks the rule with whether YouTube was ended, not with whether the club is signed in.
        var stop = Between(Source("StreamNightFlow.cs"), "public async Task<bool> StopStreamAsync(", "private async Task WriteChaptersAsync(");
        Assert.Contains("StreamNightRules.StoppedWithoutObsWords(endedOnYouTube)", stop);
    }

    [Fact]
    public void BugHunt25_12_Stop_remembers_the_video_it_ends_from_before_it_asks_youtube()
    {
        var stop = Between(Source("StreamNightFlow.cs"), "public async Task<bool> StopStreamAsync(", "private async Task WriteChaptersAsync(");

        Assert.True(
            stop.IndexOf("_stoppedVideo = video;", StringComparison.Ordinal) < stop.IndexOf("night.StopAsync(token)", StringComparison.Ordinal),
            "The video is remembered as stopped here before YouTube is asked to end it.");
        Assert.Contains("StreamNightRules.StopEndsThePiece(endedOnYouTube, obsReachable)", stop);
    }

    // ---------------------------------------------------------------- #13: the watch

    [Fact]
    public void BugHunt25_13_A_failed_youtube_call_is_not_known_this_time_not_the_end_of_the_watch()
    {
        Assert.True(StreamNightRules.WatchCarriesOnAfter(new YouTubeException(YouTubeFailure.TryLater, "network")));
        Assert.True(StreamNightRules.WatchCarriesOnAfter(new YouTubeException(YouTubeFailure.Quota, "quotaExceeded", 403)));
        Assert.True(StreamNightRules.WatchCarriesOnAfter(new YouTubeException(YouTubeFailure.SignInAgain, "invalid_grant", 401)));

        // What it carried on after before.
        Assert.True(StreamNightRules.WatchCarriesOnAfter(new HttpRequestException()));
        Assert.True(StreamNightRules.WatchCarriesOnAfter(new TaskCanceledException()));
        Assert.True(StreamNightRules.WatchCarriesOnAfter(new System.Text.Json.JsonException()));
        Assert.True(StreamNightRules.WatchCarriesOnAfter(new InvalidOperationException()));

        var loop = Between(Source("MainForm.Stream.cs"), "private async Task WatchStreamAsync(", "private StreamChain.VideoCheck LinkCheckFor(");
        Assert.Contains("when (StreamNightRules.WatchCarriesOnAfter(ex))", loop);
        Assert.Contains("StreamNightRules.EndedAtAsync(endApi, piece.VideoId, token)", loop);
        Assert.DoesNotContain("endApi.GetVideoStatusAsync(", loop);
    }

    [Fact]
    public async Task BugHunt25_13_Asking_whether_the_video_ended_answers_not_known_when_youtube_cant_be_asked()
    {
        var clock = new FakeClock();
        var google = new FakeGoogle(clock);
        google.On(HttpMethod.Get, "/videos", FakeGoogle.Error(403, "quotaExceeded"), HttpStatusCode.Forbidden);
        var api = new YouTubeLive(clock.Http(google), new FakeAccess());

        // The call itself throws...
        await Assert.ThrowsAsync<YouTubeException>(() => api.GetVideoStatusAsync(Video, CancellationToken.None));

        // ...and the watch's question does not.
        Assert.Null(await StreamNightRules.EndedAtAsync(api, Video, CancellationToken.None));
    }

    [Fact]
    public async Task Asking_whether_the_video_ended_gives_youtubes_end_and_null_while_it_is_live()
    {
        var clock = new FakeClock();
        var google = new FakeGoogle(clock);
        var api = new YouTubeLive(clock.Http(google), new FakeAccess());

        google.On(HttpMethod.Get, "/videos",
            "{\"items\":[{\"id\":\"" + Video + "\",\"status\":{\"embeddable\":true,\"privacyStatus\":\"unlisted\"},"
            + "\"liveStreamingDetails\":{\"actualStartTime\":\"2026-11-29T19:00:00Z\"}}]}", once: true);
        Assert.Null(await StreamNightRules.EndedAtAsync(api, Video, CancellationToken.None));

        google.On(HttpMethod.Get, "/videos",
            "{\"items\":[{\"id\":\"" + Video + "\",\"status\":{\"embeddable\":true,\"privacyStatus\":\"unlisted\"},"
            + "\"liveStreamingDetails\":{\"actualStartTime\":\"2026-11-29T19:00:00Z\",\"actualEndTime\":\"2026-11-29T21:58:59Z\"}}]}");
        var ended = await StreamNightRules.EndedAtAsync(api, Video, CancellationToken.None);

        // On the laptop's clock: within the second or two the pretend Google's clock differs by.
        Assert.NotNull(ended);
        Assert.InRange(ended!.Value, Ended.AddSeconds(-5), Ended.AddSeconds(5));
    }

    // ---------------------------------------------------------------- #43: a new night's allowance

    [Fact]
    public void BugHunt25_43_A_new_night_starts_the_allowance_again_and_the_same_night_does_not()
    {
        // Bug hunt 26 #20 (30 Nov 2026): a used-up allowance is no longer let
        // go by the race night but by YouTube's own day turning (midnight
        // Pacific time). This is the case hunt 25 #43 was found on - left
        // open from the night it ran out, pressed the next evening - on
        // those terms; the rest is in BugHunt26_StreamNightFlowTests.
        var guard = new QuotaGuard(() => 0);
        var held = "2026-11-28";
        DateTime? seen = null;
        guard.QuotaUsedUp();

        // Still the night it ran out (9pm Eastern on the 28th): it stays gone.
        Assert.False(StreamNightRules.NewNightStartsTheGuard(ref held, ref seen, "2026-11-28", new DateTime(2026, 11, 29, 2, 0, 0, DateTimeKind.Utc), guard));
        Assert.True(guard.QuotaGone);

        // The next race night (6pm Eastern on the 29th): everything may be tried again.
        Assert.True(StreamNightRules.NewNightStartsTheGuard(ref held, ref seen, "2026-11-29", new DateTime(2026, 11, 29, 23, 0, 0, DateTimeKind.Utc), guard));
        Assert.False(guard.QuotaGone);
        Assert.Equal("2026-11-29", held);

        // With the allowance not used up, a new race night still clears the waits left from last night's errors.
        guard.Failed("liveBroadcasts.list", TimeSpan.FromSeconds(10));
        Assert.Equal(QuotaVerdict.Wait, guard.May("liveBroadcasts.list", TimeSpan.FromSeconds(10)));
        Assert.False(StreamNightRules.NewNightStartsTheGuard(ref held, ref seen, "2026-11-29", new DateTime(2026, 11, 30, 2, 0, 0, DateTimeKind.Utc), guard));
        Assert.Equal(QuotaVerdict.Wait, guard.May("liveBroadcasts.list", TimeSpan.FromSeconds(10)));
        Assert.True(StreamNightRules.NewNightStartsTheGuard(ref held, ref seen, "2026-11-30", new DateTime(2026, 11, 30, 23, 0, 0, DateTimeKind.Utc), guard));
        Assert.Equal(QuotaVerdict.Go, guard.May("liveBroadcasts.list", TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void BugHunt25_43_Go_live_starts_a_new_nights_allowance_before_its_first_youtube_call()
    {
        var goLive = Between(Source("StreamNightFlow.cs"), "public async Task GoLiveAsync(", "internal const string ServerDidNotStart");

        var reset = goLive.IndexOf("StreamNightRules.NewNightStartsTheGuard(", StringComparison.Ordinal);
        var firstCall = goLive.IndexOf("YouTubeNight.EnsureStreamAsync(", StringComparison.Ordinal);

        Assert.True(reset >= 0 && firstCall >= 0 && reset < firstCall, "The allowance is started again before EnsureStreamAsync is called.");
    }

    [Theory]
    // Says gone, the allowance started again, nothing streaming: let go.
    [InlineData("QuotaGone", false, false, true)]
    // Still the night it ran out.
    [InlineData("QuotaGone", true, false, false)]
    // A piece of tonight's stream is open: Stop and the chapters still need it.
    [InlineData("QuotaGone", false, true, false)]
    // Any other night is kept.
    [InlineData("Live", false, false, false)]
    [InlineData("Off", false, false, false)]
    [InlineData(null, false, false, false)]
    public void BugHunt25_43_A_night_left_saying_the_allowance_is_gone_is_let_go_once_it_is_started_again(string? state, bool guardSaysGone, bool pieceOpen, bool letGo) =>
        Assert.Equal(letGo, StreamNightRules.LetsGoOfTheNight(
            state is null ? (YouTubeNightState?)null : Enum.Parse<YouTubeNightState>(state), guardSaysGone, pieceOpen));

    [Fact]
    public async Task BugHunt25_43_The_pages_tick_starts_a_new_nights_allowance_without_go_live()
    {
        var clock = new FakeClock();
        var api = new YouTubeLive(clock.Http(new FakeGoogle(clock)), new FakeAccess());
        var settings = new AppSettings { VideoEnabled = true, YouTubeReusableStreamId = "stream-1" };

        // Bug hunt 26 #20 (30 Nov 2026): the allowance is let go when
        // YouTube's day turns (midnight Pacific time), not by the race
        // night, so the times here are fixed moments (they were this PC's
        // own evening hours, which only fell right in some time zones).
        // 8pm Eastern on Saturday the 28th.
        var when = new DateTime(2026, 11, 29, 1, 0, 0, DateTimeKind.Utc);
        var screen = new YesScreen();
        var flow = new StreamNightFlow(new StreamNightParts
        {
            Settings = settings,
            Obs = () => null,
            Tonight = () => null,
            YouTube = () => api,
            SignedIn = () => true,
            Plan = () => YouTubeNightPlan.For(settings, "Thunder Valley RC", when.ToLocalTime()),
            NightStore = () => new MemoryNightStore(),
            UtcNow = () => when,
        }, screen);

        // The night the allowance runs out: Go live is refused before anything is sent.
        flow.NewNightStartsAgain(when.ToLocalTime());
        var night = flow.NightFor();
        Assert.NotNull(night);
        api.Http.Guard.QuotaUsedUp();
        Assert.False(await night!.GoLiveAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.QuotaGone, night.State);
        flow.NewNightStartsAgain(when.ToLocalTime());

        // Later the same night (2am Eastern): nothing changes.
        when = new DateTime(2026, 11, 29, 7, 0, 0, DateTimeKind.Utc);
        flow.NewNightStartsAgain(when.ToLocalTime());
        Assert.True(api.Http.Guard.QuotaGone);
        Assert.Same(night, flow.Night);

        // The next evening (6pm Eastern), with no button pressed: the allowance is new and the old night is let go.
        when = new DateTime(2026, 11, 29, 23, 0, 0, DateTimeKind.Utc);
        flow.NewNightStartsAgain(when.ToLocalTime());
        Assert.False(api.Http.Guard.QuotaGone);
        Assert.Null(flow.Night);
        Assert.Equal(StreamNightFlow.NewNightWords, screen.YouTubeSaid);

        // And the tick asks.
        var tick = Between(Source("MainForm.StreamSetup.cs"), "private void StreamSetupTick()", "private void ShowStreamCardWords(");
        Assert.Contains("Flow.NewNightStartsAgain(DateTime.Now);", tick);
    }

    // ---------------------------------------------------------------- #39: Stop says whether it went ahead

    [Fact]
    public async Task BugHunt25_39_Stop_answered_no_says_it_did_not_stop_and_leaves_the_stream_alone()
    {
        var settings = new AppSettings { VideoEnabled = true };
        var tonight = new StreamTonight(null, DateTime.UtcNow);
        tonight.Started(DateTime.UtcNow.AddMinutes(-40));

        StreamNightFlow FlowWith(bool answer) => new(new StreamNightParts
        {
            Settings = settings,
            Obs = () => null,
            Tonight = () => tonight,
            Plan = () => YouTubeNightPlan.For(settings, "Thunder Valley RC", DateTime.Now),
        }, new YesScreen(answer));

        // No: nothing stopped, and the caller is told so.
        Assert.False(await FlowWith(answer: false).StopStreamAsync(CancellationToken.None));
        Assert.True(tonight.Live);

        // Race video off: the same.
        settings.VideoEnabled = false;
        Assert.False(await FlowWith(answer: true).StopStreamAsync(CancellationToken.None));
        Assert.True(tonight.Live);

        // Yes: it went ahead.
        settings.VideoEnabled = true;
        Assert.True(await FlowWith(answer: true).StopStreamAsync(CancellationToken.None));
        Assert.False(tonight.Live);
    }

    // ---------------------------------------------------------------- #40: Set up OBS's lines

    [Fact]
    public void BugHunt25_40_Set_up_obs_hands_each_steps_line_to_the_windows_thread()
    {
        var setUp = Between(Source("StreamNightFlow.cs"), "new InOrderProgress<ObsStepResult>(", "var report = await Task.Run(() => ObsSetup.RunAsync(");

        var post = setUp.IndexOf("_p.Post(", StringComparison.Ordinal);
        var say = setUp.IndexOf("_screen.SayObs(", StringComparison.Ordinal);

        Assert.True(post >= 0 && say > post, "Each step's line goes to the OBS card through Post, never straight from ObsSetup's thread.");
        Assert.Equal(say, setUp.LastIndexOf("_screen.SayObs(", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------- The source, for the parts that need a window

    private static string RepoRoot
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);

            while (folder is not null)
            {
                if (File.Exists(Path.Combine(folder.FullName, "check.cmd")))
                {
                    return folder.FullName;
                }

                folder = folder.Parent;
            }

            throw new DirectoryNotFoundException("No folder with check.cmd in it above " + AppContext.BaseDirectory);
        }
    }

    private static string Source(string fileName) =>
        File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", fileName));

    private static string Between(string source, string from, string to)
    {
        var start = source.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{from}' is not in the source any more.");
        var end = source.IndexOf(to, start, StringComparison.Ordinal);
        Assert.True(end > start, $"'{to}' is not after '{from}' in the source any more.");
        return source[start..end];
    }
}
