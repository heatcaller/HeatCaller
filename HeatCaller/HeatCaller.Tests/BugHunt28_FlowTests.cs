using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 28 (30 Nov 2026), the Stream page's flows (StreamNightFlow,
/// StreamNightRules, ObsLink.SceneAfterReconnect):
/// flow-1 Go live while OBS is already streaming leaves its picture alone
///        (no Starting soon over the race);
/// flow-2 the scene buttons and a race scene keep "what the night wants"
///        right, so a reconnect puts back the right scene;
/// flow-3 Go live or Fix all with OBS only recording stops, saying so, when
///        OBS needs setting up, and still fills the camera when it doesn't;
/// flow-4 a Test the stream that passes on the YouTube Studio tick ends done;
/// flow-5 Stop trying marks the step that never started, not the one that
///        had just finished.
///
/// Never the real OBS: a FakeObs on a free port behind TestLinks.Make.
/// </summary>
public sealed class BugHunt28_FlowTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Club = "Thunder Valley RC";

    /// <summary>The window, written down, with the page's own run tracker behind RunStep.</summary>
    private sealed class Screen : IStreamNightScreen
    {
        public List<string> Live { get; } = new();
        public List<string> Told { get; } = new();
        public List<StreamRun.Report> Steps { get; } = new();
        public StreamRunTracker Run { get; } = new();
        public Action<StreamRun.Report>? OnStep { get; set; }

        public void SayLive(string words) { lock (Live) { Live.Add(words); } }

        public void SayObs(string words) { }

        public void SayYouTube(string words) { }

        public bool Confirm(string question, string title) => true;

        public void Tell(string words, string title) { lock (Told) { Told.Add(words); } }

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

        public void RunPlan(IReadOnlyList<StreamRun.Id> plan) => Run.SetPlan(plan);

        public void RunStep(StreamRun.Report report)
        {
            lock (Steps) { Steps.Add(report); }
            Run.Report(report, DateTime.UtcNow);
            OnStep?.Invoke(report);
        }
    }

    private sealed class ObsRig : IDisposable
    {
        public ObsRig(FakeObs obs)
        {
            Fake = obs;
            Settings = TestLinks.Settings(obs.Port);
            Settings.VideoEnabled = true;
            Link = TestLinks.Make(Settings, Tonight, samePc: true);
            Flow = new StreamNightFlow(new StreamNightParts
            {
                Settings = Settings,
                Obs = () => Link,
                Tonight = () => Tonight,
                Plan = () => YouTubeNightPlan.For(Settings, Club, DateTime.Now),
                ObsCollectionCurrent = () => CollectionCurrent,
                ObsSetUpWhole = () => Whole,
                LaptopAddress = _ => "http://localhost:8080/",
                ObsOnThisPc = () => true,
                ServerRunning = () => true,
                PageAnswers = (_, _) => Task.FromResult(true),
                MeasureUpload = _ => { Measures++; return Task.FromResult(MeasureGives); },
                Delay = (_, _) => Task.CompletedTask,
            }, Screen);
        }

        public FakeObs Fake { get; }
        public AppSettings Settings { get; }
        public StreamTonight Tonight { get; } = new();
        public ObsLink Link { get; }
        public Screen Screen { get; } = new();
        public StreamNightFlow Flow { get; }
        public bool CollectionCurrent { get; set; } = true;
        public bool? Whole { get; set; } = true;
        public int Measures { get; set; }
        public double? MeasureGives { get; set; }

        public async Task ConnectedAsync()
        {
            Link.Start();
            Assert.True(await TestLinks.Within(Wait, () => Link.Status.Connected), Link.State);
        }

        public int Count(string type) => Fake.Requests.Count(r => r.Type == type);

        public bool SceneAsked(string scene) =>
            Fake.Requests.Where(r => r.Type == "SetCurrentProgramScene")
                .Any(r => JsonDocument.Parse(r.Data).RootElement.GetProperty("sceneName").GetString() == scene);

        public void Dispose()
        {
            Link.Dispose();
            Fake.Dispose();
        }
    }

    private static StreamNightFlow QuietFlow()
    {
        var settings = new AppSettings { VideoEnabled = true };
        return new StreamNightFlow(new StreamNightParts
        {
            Settings = settings,
            Obs = () => null,
            Tonight = () => new StreamTonight(),
            Plan = () => YouTubeNightPlan.For(settings, Club, DateTime.Now),

            // OBS on a second PC, out of reach: Go live gets as far as OBS without one.
            ObsOnThisPc = () => false,
            LaptopAddress = _ => "http://192.168.1.20:8080/",
            ServerRunning = () => true,
        }, new Screen());
    }

    // ================================================================ flow-1: Go live while OBS is streaming

    [Theory]
    [InlineData(true, false, true, true)]
    // Already sending: its picture is left alone.
    [InlineData(true, true, true, false)]
    [InlineData(true, false, false, false)]
    [InlineData(false, false, true, false)]
    public void BugHunt28_Flow1_Starting_soon_is_shown_only_on_an_obs_that_is_not_already_streaming(
        bool connected, bool streaming, bool collection, bool shown) =>
        Assert.Equal(shown, StreamNightRules.GoLiveShowsStartingSoon(connected, streaming, collection));

    [Fact]
    public async Task BugHunt28_Flow1_Go_live_with_obs_already_streaming_puts_no_starting_soon_on_air()
    {
        using var rig = new ObsRig(new FakeObs { Streaming = true });
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.Streaming));

        await rig.Flow.GoLiveAsync(CancellationToken.None);
        await Task.Delay(300);

        // Before: OBS was cut to Starting soon mid-race, and the night "wanted" it on every reconnect.
        Assert.False(rig.SceneAsked(ObsSetupPlan.StartingSoon));
        Assert.Equal(string.Empty, rig.Flow.TopTailWanted);
        Assert.StartsWith("OBS is already streaming.", rig.Flow.LiveWords);
    }

    [Fact]
    public async Task BugHunt28_Flow1_Go_live_with_obs_not_streaming_still_opens_on_starting_soon()
    {
        using var rig = new ObsRig(new FakeObs());
        rig.Settings.ObsStartStopWithGoLive = false;
        await rig.ConnectedAsync();

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.True(await TestLinks.Within(Wait, () => rig.SceneAsked(ObsSetupPlan.StartingSoon)));
        Assert.Equal(ObsSetupPlan.StartingSoon, rig.Flow.TopTailWanted);
    }

    // ================================================================ flow-2: what the night wants stays true

    [Fact]
    public void BugHunt28_Flow2_A_race_scene_ends_starting_soon_and_thats_it_for_tonight_but_not_be_right_back()
    {
        Assert.Equal(string.Empty, StreamNightRules.TopTailAfterRaceScene(ObsSetupPlan.StartingSoon));
        Assert.Equal(string.Empty, StreamNightRules.TopTailAfterRaceScene(ObsSetupPlan.ThatsIt));
        Assert.Equal(ObsSetupPlan.BeRightBack, StreamNightRules.TopTailAfterRaceScene(ObsSetupPlan.BeRightBack));
        Assert.Equal(string.Empty, StreamNightRules.TopTailAfterRaceScene(string.Empty));
    }

    [Fact]
    public void BugHunt28_Flow2_A_scene_picked_by_hand_is_what_the_night_wants()
    {
        Assert.Equal(string.Empty, StreamNightRules.TopTailAfterHandPick(ObsSetupPlan.StartingSoon, ObsSetupPlan.Racing));
        Assert.Equal(ObsSetupPlan.StartingSoon, StreamNightRules.TopTailAfterHandPick(string.Empty, ObsSetupPlan.StartingSoon));
        Assert.Equal(ObsSetupPlan.ThatsIt, StreamNightRules.TopTailAfterHandPick(ObsSetupPlan.StartingSoon, ObsSetupPlan.ThatsIt));
        Assert.Equal(string.Empty, StreamNightRules.TopTailAfterHandPick(ObsSetupPlan.ThatsIt, "Club's own scene"));

        // Be right back has its own path (SetBeRightBack): picking it here changes nothing.
        Assert.Equal(ObsSetupPlan.StartingSoon, StreamNightRules.TopTailAfterHandPick(ObsSetupPlan.StartingSoon, ObsSetupPlan.BeRightBack));
    }

    [Fact]
    public async Task BugHunt28_Flow2_A_racing_press_after_go_live_lost_in_a_drop_comes_back_as_racing_not_starting_soon()
    {
        var flow = QuietFlow();
        await flow.GoLiveAsync(CancellationToken.None);
        Assert.Equal(ObsSetupPlan.StartingSoon, flow.TopTailWanted);

        // Scene switching off: the director presses Racing as the Wi-Fi blips.
        flow.SceneAskedByHand(ObsSetupPlan.Racing);
        Assert.Equal(string.Empty, flow.TopTailWanted);

        // Before: Starting soon was put on air on reconnect. Switching off means no race scene to send.
        Assert.Equal(ObsSetupPlan.Racing, ObsLink.SceneAfterReconnect(ObsSetupPlan.Racing, string.Empty, flow.TopTailWanted));
    }

    [Fact]
    public async Task BugHunt28_Flow2_After_stop_a_race_scene_means_a_reconnect_gives_the_race_not_thats_it()
    {
        var flow = QuietFlow();
        await flow.StopStreamAsync(CancellationToken.None);
        Assert.Equal(ObsSetupPlan.ThatsIt, flow.TopTailWanted);

        // A later stream started from OBS; the race's scenes carry on switching.
        flow.RaceSceneAsked();

        Assert.Equal("Racing", ObsLink.SceneAfterReconnect("Racing", "Racing", flow.TopTailWanted));
    }

    [Fact]
    public void BugHunt28_Flow2_A_starting_soon_picked_by_hand_and_lost_comes_back_as_itself()
    {
        var flow = QuietFlow();
        flow.SceneAskedByHand(ObsSetupPlan.StartingSoon);

        Assert.Equal(ObsSetupPlan.StartingSoon, ObsLink.SceneAfterReconnect(ObsSetupPlan.StartingSoon, "Racing", flow.TopTailWanted));
    }

    [Fact]
    public void BugHunt28_Flow2_A_lost_opening_or_closing_card_the_night_let_go_is_not_asked_for_again()
    {
        // Switching off and the night on the race's scenes: still let go (bug hunt 27 lookback).
        Assert.Equal(string.Empty, ObsLink.SceneAfterReconnect(ObsSetupPlan.BeRightBack, null, topTailNow: string.Empty));
        Assert.Equal(string.Empty, ObsLink.SceneAfterReconnect(ObsSetupPlan.StartingSoon, string.Empty, topTailNow: string.Empty));
    }

    [Fact]
    public void BugHunt28_Flow2_The_scene_buttons_tell_the_night_what_was_picked()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.StreamPage.cs"));
        var handler = source[source.IndexOf("private void OnSceneRequested(string scene)", StringComparison.Ordinal)..];
        handler = handler[..handler.IndexOf("\n    }", StringComparison.Ordinal)];

        var switched = handler.IndexOf("obs.SwitchTo(scene);", StringComparison.Ordinal);
        Assert.True(switched >= 0);
        Assert.True(handler.IndexOf("Flow.SceneAskedByHand(scene);", StringComparison.Ordinal) > switched);
    }

    // ================================================================ flow-3: OBS only recording

    [Fact]
    public async Task BugHunt28_Flow3_Go_live_with_obs_recording_and_needing_set_up_stops_and_says_so()
    {
        using var rig = new ObsRig(new FakeObs { Recording = true });
        rig.CollectionCurrent = false;
        rig.Whole = false;
        rig.Settings.ObsStartStopWithGoLive = true;
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.Recording));
        rig.Screen.Run.Start(StreamPageLayout.LongRun.GoLive, DateTime.UtcNow);

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        // Before: nothing said, set up skipped, and the stream started anyway.
        Assert.Equal(new[] { StreamNightRules.RecordingStopsSetUp }, rig.Screen.Told);
        Assert.Equal(0, rig.Count("StartStream"));
        Assert.Equal(0, rig.Count("CreateSceneCollection"));
        Assert.Equal(StreamRun.Id.SetUpObs, rig.Screen.Run.Current!.Id);
        Assert.Equal(StreamRun.State.Stopped, rig.Screen.Run.Current.State);
    }

    [Fact]
    public async Task BugHunt28_Flow3_Fix_all_with_obs_recording_and_needing_set_up_stops_and_says_so()
    {
        using var rig = new ObsRig(new FakeObs { Recording = true });
        rig.CollectionCurrent = false;
        rig.Whole = false;
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.Recording));

        Assert.False(await rig.Flow.FixWhatItCanAsync(CancellationToken.None));

        // Bug hunt 28 lookback: Fix all's own words, never "press Go live again".
        Assert.Equal(new[] { StreamNightRules.RecordingStopsSetUpFix }, rig.Screen.Told);
    }

    [Fact]
    public async Task BugHunt28_Flow3_With_obs_recording_and_set_up_already_the_camera_is_still_filled()
    {
        using var rig = new ObsRig(new FakeObs { Recording = true });
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.Recording));

        await rig.Flow.FixWhatItCanAsync(CancellationToken.None);

        // Before: the run returned before the camera step.
        Assert.Contains(rig.Screen.Steps, s => s is { Id: StreamRun.Id.FillCamera, State: StreamRun.State.Running });
        Assert.DoesNotContain(StreamNightRules.RecordingStopsSetUp, rig.Screen.Told);
    }

    [Fact]
    public void BugHunt28_Flow3_The_words_are_plain_and_say_what_to_do()
    {
        Assert.Equal(
            "OBS is recording, so HeatCaller can't set it up now. Stop the recording in OBS, then press Go live again.",
            StreamNightRules.RecordingStopsSetUp);
    }

    // ================================================================ flow-4: a test that passes on the tick

    [Fact]
    public void BugHunt28_Flow4_A_test_passing_on_the_persons_turn_ends_that_step_done()
    {
        var said = new StreamRun.Report(StreamRun.Id.TestStudio, StreamRun.State.Person);
        Assert.Equal(new StreamRun.Report(StreamRun.Id.TestStudio, StreamRun.State.Done), StreamNightRules.TestPassedOnPersonsTurn(said));

        // A running step is turned done by the run's own end; nothing to put right.
        Assert.Null(StreamNightRules.TestPassedOnPersonsTurn(new StreamRun.Report(StreamRun.Id.TestSending, StreamRun.State.Running)));
        Assert.Null(StreamNightRules.TestPassedOnPersonsTurn(null));
    }

    [Fact]
    public void BugHunt28_Flow4_The_run_then_ends_done_not_waiting_on_the_director()
    {
        var run = new StreamRunTracker();
        var t0 = new DateTime(2026, 11, 30, 19, 40, 0, DateTimeKind.Utc);
        run.Start(StreamPageLayout.LongRun.TestTheStream, t0);
        var said = new StreamRun.Report(StreamRun.Id.TestStudio, StreamRun.State.Person);
        run.Report(said, t0.AddSeconds(10));

        run.Report(StreamNightRules.TestPassedOnPersonsTurn(said)!, t0.AddSeconds(30));
        run.End(t0.AddSeconds(30));

        // Before: Outcome Person, so the line and the YouTube light said "needs you" for a minute.
        Assert.Equal(StreamRun.State.Done, run.Outcome);
    }

    [Fact]
    public void BugHunt28_Flow4_The_test_loop_says_the_tick_step_done_before_it_ends()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "StreamNightFlow.cs"));
        Assert.Contains("verdict.Passed == true && StreamNightRules.TestPassedOnPersonsTurn(said) is { } done", source);
    }

    // ================================================================ flow-5: Stop trying

    [Fact]
    public async Task BugHunt28_Flow5_Stop_trying_marks_the_step_that_never_started_and_the_one_before_done()
    {
        using var rig = new ObsRig(new FakeObs());
        await rig.ConnectedAsync();
        rig.Screen.Run.Start(StreamPageLayout.LongRun.FixAll, DateTime.UtcNow);
        rig.Screen.OnStep = r =>
        {
            if (r is { Id: StreamRun.Id.MeasureUpload, State: StreamRun.State.Running })
            {
                rig.Flow.StopTrying();
            }
        };

        await Assert.ThrowsAsync<StreamStoppedTrying>(() => rig.Flow.FixWhatItCanAsync(CancellationToken.None));

        // What the page's catch then says changes nothing.
        rig.Screen.Run.Report(new StreamRun.Report(null, StreamRun.State.Stopped, StreamNightFlow.StoppedTryingWords), DateTime.UtcNow);
        rig.Screen.Run.End(DateTime.UtcNow);

        var steps = rig.Screen.Run.Steps;
        var measure = steps.Single(s => s.Id == StreamRun.Id.MeasureUpload);
        Assert.Equal(StreamRun.State.Done, measure.State);

        // Before: the measure that had finished fine carried the red stop.
        Assert.Equal(StreamRun.Id.FillCamera, steps[^1].Id);
        Assert.Equal(StreamRun.State.Stopped, steps[^1].State);
        Assert.Equal(StreamNightFlow.StoppedTryingWords, steps[^1].Words);
        Assert.Equal(StreamRun.State.Stopped, rig.Screen.Run.Outcome);
    }

    // ================================================================ lookback

    [Fact]
    public async Task Lookback_Fix_all_with_obs_recording_says_press_the_fix_button_not_go_live()
    {
        using var rig = new ObsRig(new FakeObs { Recording = true });
        rig.CollectionCurrent = false;
        rig.Whole = false;
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.Recording));

        Assert.False(await rig.Flow.FixWhatItCanAsync(CancellationToken.None));

        // Before: "then press Go live again", which makes tonight's broadcast and starts the stream.
        Assert.Equal(new[] { StreamNightRules.RecordingStopsSetUpFix }, rig.Screen.Told);
        Assert.DoesNotContain(rig.Screen.Told, w => w.Contains("Go live", StringComparison.Ordinal));
        Assert.Equal(
            "OBS is recording, so HeatCaller can't set it up now. Stop the recording in OBS, then press the Fix button again.",
            StreamNightRules.RecordingStopsSetUpFix);
        Assert.Equal(0, rig.Count("StartStream"));
    }

    [Fact]
    public void Lookback_Go_live_counts_as_coming_back_only_while_the_gave_up_light_offers_it()
    {
        var now = new DateTime(2026, 11, 30, 20, 0, 0, DateTimeKind.Utc);
        Assert.True(StreamNightRules.GoLiveAfterObsGaveUp(now.AddMinutes(-2), string.Empty, now));
        Assert.True(StreamNightRules.GoLiveAfterObsGaveUp(now.AddMinutes(-2), ObsSetupPlan.StartingSoon, now));

        // Stop pressed since: a new stream, opened on Starting soon as usual.
        Assert.False(StreamNightRules.GoLiveAfterObsGaveUp(now.AddMinutes(-2), ObsSetupPlan.ThatsIt, now));
        Assert.False(StreamNightRules.GoLiveAfterObsGaveUp(now - StreamChain.GaveUpShownFor, string.Empty, now));
        Assert.False(StreamNightRules.GoLiveAfterObsGaveUp(null, string.Empty, now));
    }

    [Fact]
    public async Task Lookback_Go_live_after_obs_gave_up_mid_race_keeps_its_picture_and_wants_no_starting_soon()
    {
        using var rig = new ObsRig(new FakeObs { Streaming = true });
        rig.Settings.ObsStartStopWithGoLive = false;
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.Streaming));

        // OBS loses YouTube, tries again, and gives up: the stream stops by itself.
        await rig.Fake.SendEventAsync("StreamStateChanged", new { outputActive = true, outputState = "OBS_WEBSOCKET_OUTPUT_RECONNECTING" });
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.Reconnecting));
        await rig.Fake.StreamStateAsync(false);
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.GaveUpUtc is not null));

        await rig.Flow.GoLiveAsync(CancellationToken.None);
        await Task.Delay(300);

        // Before: Starting soon went on air mid-heat, and the night "wanted" it until Racing was pressed.
        Assert.False(rig.SceneAsked(ObsSetupPlan.StartingSoon));
        Assert.Equal(string.Empty, rig.Flow.TopTailWanted);
    }

    [Fact]
    public async Task Lookback_Go_live_after_obs_gave_up_and_then_stop_opens_on_starting_soon_not_the_closing_card()
    {
        using var rig = new ObsRig(new FakeObs { Streaming = true });
        rig.Settings.ObsStartStopWithGoLive = false;
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.Streaming));
        await rig.Fake.SendEventAsync("StreamStateChanged", new { outputActive = true, outputState = "OBS_WEBSOCKET_OUTPUT_RECONNECTING" });
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.Reconnecting));
        await rig.Fake.StreamStateAsync(false);
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.GaveUpUtc is not null));

        // The director presses Stop, sorts the internet out, then Go live.
        await rig.Flow.StopStreamAsync(CancellationToken.None);
        Assert.Equal(ObsSetupPlan.ThatsIt, rig.Flow.TopTailWanted);
        await rig.Flow.GoLiveAsync(CancellationToken.None);

        // A new stream: not left on That's it for tonight.
        Assert.True(await TestLinks.Within(Wait, () => rig.SceneAsked(ObsSetupPlan.StartingSoon)));
        Assert.Equal(ObsSetupPlan.StartingSoon, rig.Flow.TopTailWanted);
    }

    [Fact]
    public void Lookback_A_blip_on_the_link_to_obs_doesnt_end_the_wait_on_youtube()
    {
        var t0 = new DateTime(2026, 11, 30, 19, 0, 0, DateTimeKind.Utc);
        var run = new StreamRunTracker();
        run.Start(StreamPageLayout.LongRun.GoLive, t0);
        run.Report(new StreamRun.Report(StreamRun.Id.YouTubeShows, StreamRun.State.Running), t0.AddSeconds(2));
        run.End(t0.AddSeconds(2));
        run.TailWatchObs(obsStreaming: true, obsSaidStopped: false, t0.AddSeconds(5));

        // The link drops ("connecting") and comes back ("connected") before OBS says it streams.
        run.TailWatchObs(obsStreaming: false, obsSaidStopped: false, t0.AddSeconds(10));
        run.TailWatchObs(obsStreaming: false, obsSaidStopped: false, t0.AddSeconds(12));

        // Before: the wait ended as done with no words, and "check YouTube Studio" was never said.
        Assert.True(run.Tail);
        run.TailOver(shown: false, t0.AddSeconds(2) + StreamRun.YouTubeShowsLimit);
        Assert.Equal(StreamRun.YouTubeNotShownYet, run.Current!.Words);

        // OBS itself saying the stream stopped still ends it quietly.
        var stopped = new StreamRunTracker();
        stopped.Start(StreamPageLayout.LongRun.GoLive, t0);
        stopped.Report(new StreamRun.Report(StreamRun.Id.YouTubeShows, StreamRun.State.Running), t0.AddSeconds(2));
        stopped.End(t0.AddSeconds(2));
        stopped.TailWatchObs(obsStreaming: true, obsSaidStopped: false, t0.AddSeconds(5));
        stopped.TailWatchObs(obsStreaming: false, obsSaidStopped: true, t0.AddSeconds(20));
        Assert.False(stopped.Tail);
        Assert.Equal(StreamRun.State.Done, stopped.Outcome);
    }

    [Fact]
    public void Lookback_The_page_ends_the_wait_only_on_what_obs_said()
    {
        var page = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "StreamPageControl.cs"));
        Assert.Contains("Run.TailWatchObs(input.Obs == StreamChain.ObsState.Streaming, facts.ObsSaidStreamStopped, UtcNow());", page);

        var main = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.StreamPage.cs"));
        Assert.Contains("ObsSaidStreamStopped = _obsLink?.Status is { Connected: true, StreamKnown: true, Streaming: false },", main);
    }

    [Fact]
    public async Task Lookback_With_obs_recording_and_set_up_the_upload_isnt_measured_and_thrown_away()
    {
        using var rig = new ObsRig(new FakeObs { Recording = true });
        rig.MeasureGives = 4.0;
        rig.Settings.StreamUploadMbps = 0;
        rig.Settings.StreamUploadMeasuredUtc = null;
        Assert.True(UploadCheck.Needed(rig.Settings.StreamQualityName, 0, null, DateTime.UtcNow));
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.Recording));

        await rig.Flow.FixWhatItCanAsync(CancellationToken.None);

        // Before: measured and kept, the quality never put into OBS, and the next Go live didn't measure.
        Assert.Equal(0, rig.Measures);
        Assert.Equal(0, rig.Settings.StreamUploadMbps);
        Assert.DoesNotContain(rig.Screen.Steps, s => s.Id == StreamRun.Id.MeasureUpload);
        Assert.Contains(rig.Screen.Steps, s => s is { Id: StreamRun.Id.FillCamera, State: StreamRun.State.Running });
    }

    private static string RepoRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "check.cmd")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("Couldn't find the repo root (check.cmd) above the test folder.");
    }
}
