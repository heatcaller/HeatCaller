using System.Net;
using System.Text.Json;
using static HeatCaller.Tests.StreamSetupYouTubeCallsTests;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 30 (1 Dec 2026), the stream night's flow, fixer N:
/// N1 a night on air when YouTube's daily allowance runs out stays on air,
///    comes back when YouTube's day turns, and a restart while the
///    allowance is gone goes back onto tonight's broadcast once it returns;
/// N2 Be right back still on air in OBS after a restart is held again, so
///    the next race state doesn't take OBS off it;
/// N3 a Stop that went ahead while Go live was still working ends Go live:
///    no new broadcast, no OBS started, no "OBS is already streaming".
/// Lookback (NL1-NL3): an OBS link that drops during Go live is not OBS
/// stopping; a Stop refused for the allowance lets go of Sign out and Switch
/// channel once nothing goes out; HeatCaller's own Be right back stays its own
/// over a restart, and the page says whose it is.
/// </summary>
public sealed class BugHunt30_NightFlowTests
{
    private const string Title = "Club race night, Thu 12 Nov";
    private const string Tonight = "2026-11-12";
    private const string Club = "Thunder Valley RC";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly FakeClock _clock = new();
    private readonly FakeGoogle _google;
    private readonly GoogleHttp _http;
    private readonly MemoryNightStore _store = new();
    private int _viewers = 12;

    public BugHunt30_NightFlowTests()
    {
        _google = new FakeGoogle(_clock);
        _http = _clock.Http(_google);
    }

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

    private int Inserts => _google.Count(HttpMethod.Post, "/liveBroadcasts");

    private static bool IsGetById(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("&id=");

    private static bool IsVideos(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/videos");

    private static string LiveJson(string id) => BroadcastJson(id, "live", Title, "stream-1", actualStart: "2026-11-28T00:00:20Z");

    private void SavedTonight() =>
        _store.Record = new YouTubeNightRecord { NightId = Tonight, BroadcastId = "b1", Title = Title, StreamId = "stream-1", GoLivePressed = true };

    /// <summary>YouTube answering for a live b1: its broadcast, a good picture and the viewer count in <see cref="_viewers"/>.</summary>
    private void YouTubeHasB1Live()
    {
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(LiveJson("b1"))));
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson.Replace("noData", "good")));
        _google.On(IsVideos, _ => FakeGoogle.Json(
            "{\"items\":[{\"id\":\"b1\",\"status\":{},\"liveStreamingDetails\":{\"concurrentViewers\":\"" + _viewers + "\"}}]}"));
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

    // ================================================================ N1: the allowance runs out mid-stream

    [Theory]
    [InlineData((int)YouTubeNightState.Live, true, (int)YouTubeNightState.Live)]
    [InlineData((int)YouTubeNightState.WaitingForLive, true, (int)YouTubeNightState.WaitingForLive)]
    [InlineData((int)YouTubeNightState.Live, false, (int)YouTubeNightState.QuotaGone)]
    [InlineData((int)YouTubeNightState.Preparing, true, (int)YouTubeNightState.QuotaGone)]
    [InlineData((int)YouTubeNightState.Off, false, (int)YouTubeNightState.QuotaGone)]
    [InlineData((int)YouTubeNightState.Ended, true, (int)YouTubeNightState.QuotaGone)]
    public void BugHunt30_N1_Only_a_night_on_its_way_or_on_air_keeps_its_state_when_the_allowance_runs_out(
        int state, bool holdsBroadcast, int after) =>
        Assert.Equal((YouTubeNightState)after, YouTubeNight.StateAfterQuota((YouTubeNightState)state, holdsBroadcast));

    [Fact]
    public async Task BugHunt30_N1_A_live_night_stays_live_while_the_allowance_is_gone_and_comes_back_when_youtubes_day_turns()
    {
        SavedTonight();
        YouTubeHasB1Live();
        var night = Night();
        Assert.True(await night.ResumeAsync(CancellationToken.None));
        await TickForAsync(night, TimeSpan.FromMinutes(11));
        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal(12, night.CurrentViewers);

        // The shared daily allowance runs out in the middle of racing.
        _http.Guard.QuotaUsedUp();
        _viewers = 30;
        await TickForAsync(night, TimeSpan.FromMinutes(11));

        // Before: QuotaGone, never asked again, so the count froze and Sign out was let through.
        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal(YouTubeLight.Amber, night.Light);
        Assert.Equal(YouTubeWords.QuotaGone, night.Words);
        Assert.Equal(12, night.CurrentViewers);

        // YouTube's day turns (NewNightStartsTheGuard resets the guard): the very next tick asks again.
        _http.Guard.Reset();
        await TickForAsync(night, TimeSpan.FromSeconds(2));

        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal(30, night.CurrentViewers);
        Assert.NotEqual(YouTubeWords.QuotaGone, night.Words);
        Assert.NotEqual(YouTubeLight.Amber, night.Light);
    }

    [Fact]
    public async Task BugHunt30_N1_A_restart_while_the_allowance_is_gone_asks_again_and_goes_back_on_once_it_returns()
    {
        SavedTonight();
        _http.Guard.QuotaUsedUp();
        var night = Night();

        // Before: Refused, which is never asked again by the clock.
        Assert.Equal(YouTubeResume.AllowanceGone, await night.TryResumeAsync(CancellationToken.None));
        Assert.Equal("b1", _store.Record!.BroadcastId);

        // Nothing was sent: the guard refuses unsent while the allowance is gone.
        Assert.Empty(_google.Calls);

        var next = MainForm.ResumeNext(YouTubeResume.AllowanceGone, 3);
        Assert.True(next.Again);
        Assert.Equal(0, next.Tries);
        Assert.Equal(MainForm.AllowanceGoneAskAgain, next.Wait);

        // Once YouTube's day has turned, the next try goes back onto tonight's broadcast.
        _http.Guard.Reset();
        YouTubeHasB1Live();
        Assert.Equal(YouTubeResume.Attached, await night.TryResumeAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal("b1", night.VideoId);
    }

    [Fact]
    public void BugHunt30_N1_A_refusal_that_is_not_the_allowance_is_still_not_asked_again_by_the_clock() =>
        Assert.False(MainForm.ResumeNext(YouTubeResume.Refused, 2).Again);

    [Theory]
    [InlineData((int)YouTubeNightState.Live, false, true)]
    [InlineData((int)YouTubeNightState.WaitingForLive, false, true)]
    [InlineData((int)YouTubeNightState.Preparing, false, true)]
    // Before: a night saying the allowance is gone was never busy, stream going out or not.
    [InlineData((int)YouTubeNightState.QuotaGone, true, true)]
    [InlineData((int)YouTubeNightState.QuotaGone, false, false)]
    [InlineData((int)YouTubeNightState.Failed, true, false)]
    [InlineData((int)YouTubeNightState.Off, true, false)]
    public void BugHunt30_N1_A_night_saying_the_allowance_is_gone_is_busy_while_tonights_stream_goes_out(
        int state, bool pieceOpen, bool busy) =>
        Assert.Equal(busy, StreamNightRules.YouTubeBusyFor((YouTubeNightState)state, pieceOpen));

    [Fact]
    public void BugHunt30_N1_No_night_is_not_busy() =>
        Assert.False(StreamNightRules.YouTubeBusyFor(null, pieceOpen: true));

    // ================================================================ NL2: Stop refused for the allowance

    [Fact]
    public void BugHunt30_NL2_A_stop_refused_for_the_allowance_leaves_the_night_saying_so()
    {
        // Before: Live stayed Live, always busy and never let go.
        Assert.Equal(YouTubeNightState.QuotaGone, YouTubeNight.StateAfterQuota(YouTubeNightState.Live, holdsBroadcast: true, stopPressed: true));
        Assert.Equal(YouTubeNightState.QuotaGone, YouTubeNight.StateAfterQuota(YouTubeNightState.WaitingForLive, holdsBroadcast: true, stopPressed: true));

        // The tick's own refusal still keeps a live night live (N1).
        Assert.Equal(YouTubeNightState.Live, YouTubeNight.StateAfterQuota(YouTubeNightState.Live, holdsBroadcast: true));
    }

    [Fact]
    public async Task BugHunt30_NL2_Stop_refused_for_the_allowance_is_not_busy_once_nothing_goes_out_and_a_later_stop_still_ends_it()
    {
        SavedTonight();
        YouTubeHasB1Live();
        var night = Night();
        Assert.True(await night.ResumeAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.Live, night.State);

        _http.Guard.QuotaUsedUp();

        // The tick's refusal keeps it live and busy while the stream goes out.
        await TickForAsync(night, TimeSpan.FromMinutes(11));
        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.True(StreamNightRules.YouTubeBusyFor(night.State, pieceOpen: true));

        // The director presses Stop: YouTube's side is refused, OBS stops and the piece ends.
        Assert.False(await night.StopAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.QuotaGone, night.State);
        Assert.Equal(YouTubeWords.QuotaGone, night.Words);
        Assert.True(StreamNightRules.YouTubeBusyFor(night.State, pieceOpen: true));
        Assert.False(StreamNightRules.YouTubeBusyFor(night.State, pieceOpen: false));

        // The record stays, so Stop after YouTube's day turns still ends the broadcast.
        Assert.Equal("b1", _store.Record!.BroadcastId);
        _http.Guard.Reset();
        _google.On(s => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts/transition"),
            _ => FakeGoogle.Json(BroadcastJson("b1", "complete", Title, "stream-1")));
        Assert.True(await night.StopAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.Ended, night.State);
        Assert.Equal(1, _google.Count(HttpMethod.Post, "/liveBroadcasts/transition"));
    }

    // ================================================================ N2: Be right back after a restart

    [Theory]
    // HeatCaller restarted mid-stream with Be right back on air: held again.
    [InlineData(ObsSetupPlan.BeRightBack, true, false, false, true)]
    // Not streaming: Starting soon's own rule decides (PreLiveShowsStartingSoon).
    [InlineData(ObsSetupPlan.BeRightBack, false, false, false, false)]
    // Already held.
    [InlineData(ObsSetupPlan.BeRightBack, true, true, false, false)]
    // A later look in the same run: what HeatCaller holds stands.
    [InlineData(ObsSetupPlan.BeRightBack, true, false, true, false)]
    [InlineData(ObsSetupPlan.Racing, true, false, false, false)]
    [InlineData(null, true, false, false, false)]
    public void BugHunt30_N2_Be_right_back_on_air_at_the_first_look_is_held_again(
        string? scene, bool streaming, bool held, bool lookedBefore, bool takenUp) =>
        Assert.Equal(takenUp, MainForm.BeRightBackTakenUpAtStart(scene, streaming, held, lookedBefore));

    [Fact]
    public void BugHunt30_N2_The_first_look_takes_up_be_right_back_and_the_race_scenes_then_wait()
    {
        var settings = new AppSettings { VideoEnabled = true, ObsSwitchScenes = true };
        var flow = new StreamNightFlow(new StreamNightParts
        {
            Settings = settings,
            Obs = () => null,
            Tonight = () => new StreamTonight(),
            Plan = () => YouTubeNightPlan.For(settings, Club, DateTime.Now),
        }, new Screen());

        Assert.True(MainForm.BeRightBackTakenUpAtStart(ObsSetupPlan.BeRightBack, streaming: true, flow.BeRightBack, lookedBefore: false));
        flow.SetBeRightBack(true);

        Assert.True(flow.BeRightBack);
        Assert.Equal(ObsSetupPlan.BeRightBack, flow.TopTailWanted);

        // The race's scene switching (MainForm.Video) now holds OBS on Be right back.
        Assert.Equal(string.Empty, ObsScenes.ToSend(settings, RaceState.Racing, practice: false, demo: false, beRightBack: flow.BeRightBack));
    }

    [Fact]
    public void BugHunt30_N2_The_tick_takes_up_be_right_back_where_it_reads_obss_scene_and_only_once_a_run()
    {
        var setup = File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", "MainForm.StreamSetup.cs"));
        var at = setup.IndexOf("_notShownProgramScene is { } seenScene && status.StreamAndRecordKnown", StringComparison.Ordinal);
        Assert.True(at > 0);
        var block = setup.Substring(at, 3500);

        Assert.Contains("if (BeRightBackTakenUpAtStart(seenScene, status.Streaming, Flow.BeRightBack, _brbLookedAtStart))", block);
        Assert.Contains("Flow.SetBeRightBack(true);", block);
        Assert.Contains("_brbLookedAtStart = true;", block);
    }

    // ================================================================ NL3: HeatCaller's own Be right back over a restart

    private static readonly DateTime Now = new(2026, 11, 12, 20, 0, 0, DateTimeKind.Utc);

    [Theory]
    // HeatCaller put it on ten minutes into a stream that has run half an hour: its own.
    [InlineData(-10.0, 30.0, true, true)]
    // Before: every one was the director's.
    [InlineData(-29.5, 30.0, true, true)]
    // A note from before this stream began: an earlier stream's, the director's.
    [InlineData(-45.0, 30.0, true, false)]
    // Automatic Be right back turned off since: the director's.
    [InlineData(-10.0, 30.0, false, false)]
    // OBS not saying how long it has streamed: the director's.
    [InlineData(-10.0, 0.0, true, false)]
    public void BugHunt30_NL3_Be_right_back_on_air_after_a_restart_is_heatcallers_own_only_by_its_note_for_this_stream(
        double noteMinutes, double streamingMinutes, bool autoOn, bool ours) =>
        Assert.Equal(ours, MainForm.AutoBeRightBackOursAtStart(Now.AddMinutes(noteMinutes), Now, TimeSpan.FromMinutes(streamingMinutes), autoOn));

    [Fact]
    public void BugHunt30_NL3_No_note_is_the_directors() =>
        Assert.False(MainForm.AutoBeRightBackOursAtStart(null, Now, TimeSpan.FromMinutes(30), autoRuleOn: true));

    [Fact]
    public void BugHunt30_NL3_Heatcallers_own_after_a_restart_comes_off_by_itself_when_the_picture_is_back() =>
        Assert.True(StreamPageLayout.BackToTheRaceByItself(beRightBackOn: true,
            heatCallerPutItOn: MainForm.AutoBeRightBackOursAtStart(Now.AddMinutes(-5), Now, TimeSpan.FromMinutes(20), autoRuleOn: true),
            StreamChain.Picture.Moving));

    [Fact]
    public void BugHunt30_NL3_The_note_is_kept_with_the_flag_and_read_at_the_first_look_and_the_page_says_whose()
    {
        var page = File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", "MainForm.StreamPage.cs"));
        Assert.Contains("ObsRecordingNote.Write(AutoBrbNotePath, value ? DateTime.UtcNow : null);", page);

        var setup = File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", "MainForm.StreamSetup.cs"));
        var at = setup.IndexOf("if (BeRightBackTakenUpAtStart(seenScene", StringComparison.Ordinal);
        Assert.True(at > 0);
        var block = setup.Substring(at, 1500);
        Assert.Contains("AutoBeRightBackOursAtStart(ObsRecordingNote.Read(AutoBrbNotePath), DateTime.UtcNow, status.Duration, _settings.StreamAutoBeRightBack)", block);
        Assert.Contains("_autoBrbOn = ours;", block);
        Assert.Contains("SayLive(ours ? BeRightBackKeptOurs : BeRightBackKeptDirectors);", block);
        Assert.Contains("Back to the race", MainForm.BeRightBackKeptDirectors);
    }

    [Fact]
    public void BugHunt30_NL3_The_note_on_disk_reads_back_and_goes()
    {
        var path = Path.Combine(Path.GetTempPath(), "hc-h30-nl3-" + Guid.NewGuid().ToString("N"), "obs-auto-brb.txt");

        try
        {
            ObsRecordingNote.Write(path, Now);
            Assert.Equal(Now, ObsRecordingNote.Read(path));
            ObsRecordingNote.Write(path, null);
            Assert.Null(ObsRecordingNote.Read(path));
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); } catch (IOException) { }
        }
    }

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

            throw new DirectoryNotFoundException("Couldn't find the repo root (the folder with check.cmd) above " + AppContext.BaseDirectory);
        }
    }

    // ================================================================ N3: Stop while Go live is still working

    [Fact]
    public void BugHunt30_NL1_Only_obs_saying_on_a_live_link_that_it_stopped_is_stopped()
    {
        var heardStopped = new ObsStatus { Connected = true, StreamKnown = true, Streaming = false };

        Assert.True(StreamNightRules.ObsStoppedDuringGoLive(true, heardStopped));

        // Before: the link dropping (LinkGone) read as OBS stopping.
        Assert.False(StreamNightRules.ObsStoppedDuringGoLive(true, new ObsStatus { Connected = true, StreamKnown = true, Streaming = true }.LinkGone()));

        // Reconnected, OBS not heard yet.
        Assert.False(StreamNightRules.ObsStoppedDuringGoLive(true, new ObsStatus { Connected = true, StreamKnown = false, Streaming = false }));

        // Still streaming, no OBS at all, or not streaming when Go live began.
        Assert.False(StreamNightRules.ObsStoppedDuringGoLive(true, heardStopped with { Streaming = true }));
        Assert.False(StreamNightRules.ObsStoppedDuringGoLive(true, null));
        Assert.False(StreamNightRules.ObsStoppedDuringGoLive(false, heardStopped));
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(0, 1, true)]
    [InlineData(4, 5, true)]
    [InlineData(5, 5, false)]
    public void BugHunt30_N3_A_stop_came_during_go_live_when_the_count_moved(int atStart, int now, bool came) =>
        Assert.Equal(came, StreamNightRules.StopCameDuringGoLive(atStart, now));

    [Fact]
    public async Task BugHunt30_N3_A_night_that_a_stop_took_first_makes_no_broadcast()
    {
        _google.On(s => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("mine=true"), _ => FakeGoogle.Json(Items()));
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("b1", "created", Title));

        var night = Night();

        // Before: Go live, waiting behind the Stop, found or made a broadcast and bound it - left Upcoming.
        Assert.False(await night.GoLiveAsync(CancellationToken.None, stopped: () => true));
        Assert.Equal(0, Inserts);
        Assert.Empty(_google.Calls);
        Assert.Equal(YouTubeNightState.Off, night.State);

        // And with no Stop, Go live is as it was.
        _google.On(
            s => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts/bind"),
            _ => FakeGoogle.Json(BroadcastJson("b1", "ready", Title, "stream-1")));
        Assert.True(await night.GoLiveAsync(CancellationToken.None, stopped: () => false));
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
    }

    [Fact]
    public async Task BugHunt30_N3_Stop_pressed_while_go_live_works_leaves_obs_stopped_and_says_nothing_after_it()
    {
        using var obs = new FakeObs { Streaming = true, FollowsStartStop = true };
        var settings = TestLinks.Settings(obs.Port);
        settings.VideoEnabled = true;
        var tonight = new StreamTonight();
        using var link = TestLinks.Make(settings, tonight, samePc: true);
        var screen = new Screen();
        StreamNightFlow? flow = null;
        Task<bool>? stop = null;

        // The director presses Stop and answers Yes while Go live is still working.
        screen.OnPlan = () => stop ??= flow!.StopStreamAsync(CancellationToken.None);

        flow = new StreamNightFlow(new StreamNightParts
        {
            Settings = settings,
            Obs = () => link,
            Tonight = () => tonight,
            Plan = () => YouTubeNightPlan.For(settings, Club, DateTime.Now),
            ObsCollectionCurrent = () => true,
            ObsSetUpWhole = () => true,
            LaptopAddress = _ => "http://localhost:8080/",
            ObsOnThisPc = () => true,
            ServerRunning = () => true,
            PageAnswers = (_, _) => Task.FromResult(true),
            Delay = (_, _) => Task.CompletedTask,
        }, screen);

        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected && link.Status.Streaming), link.State);

        await flow.GoLiveAsync(CancellationToken.None);
        Assert.NotNull(stop);
        Assert.True(await stop!);

        // Before: "OBS is already streaming. When YouTube Studio shows the stream..." after Stop.
        lock (screen.Live)
        {
            Assert.DoesNotContain(screen.Live, w => w.StartsWith("OBS is already streaming.", StringComparison.Ordinal));
        }

        lock (screen.Steps)
        {
            Assert.Contains(screen.Steps, s => s.State == StreamRun.State.Stopped && s.Words == StreamNightFlow.GoLiveStoppedByStop);
        }

        // OBS was stopped by Stop and not started again; the night still wants That's it for tonight.
        Assert.Equal(0, obs.Requests.Count(r => r.Type == "StartStream"));
        Assert.Equal(ObsSetupPlan.ThatsIt, flow.TopTailWanted);
        Assert.DoesNotContain(obs.Requests, r => r.Type == "SetCurrentProgramScene"
            && JsonDocument.Parse(r.Data).RootElement.GetProperty("sceneName").GetString() == ObsSetupPlan.StartingSoon);
    }

    /// <summary>The window, written down.</summary>
    private sealed class Screen : IStreamNightScreen
    {
        public List<string> Live { get; } = new();
        public List<StreamRun.Report> Steps { get; } = new();
        public Action? OnPlan { get; set; }

        public void SayLive(string words) { lock (Live) { Live.Add(words); } }

        public void SayObs(string words) { }

        public void SayYouTube(string words) { }

        public bool Confirm(string question, string title) => true;

        public void Tell(string words, string title) { }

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

        public void RunPlan(IReadOnlyList<StreamRun.Id> plan) => OnPlan?.Invoke();

        public void RunStep(StreamRun.Report report) { lock (Steps) { Steps.Add(report); } }
    }
}
