using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 30 (1 Dec 2026), the Stream page, fixer P:
/// P1 YouTube ending the broadcast inside Go live's wait on YouTube ends the
///    wait, so Go live again shows in place of the filling button;
/// P2 the normal wait for YouTube to show a new stream is not a problem
///    (no "1 thing needs you while live", no "Fixed", nothing in the night's list);
/// P3 a double-click on Be right back does not put it on and straight off;
/// P4 the night's problem list lets go of earlier race nights and leaves
///    out Test the stream's own stream;
/// P5 Stop trying pressed while OBS starts the stream says it came too late.
/// PL1 (lookback) Race Control still reads YouTube's normal wait, amber.
/// </summary>
public sealed class BugHunt30_StreamPageTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Club = "Thunder Valley RC";

    private static readonly DateTime T0 = new(2026, 12, 1, 19, 0, 0, DateTimeKind.Utc);

    private static DateTime At(double seconds) => T0.AddSeconds(seconds);

    private static StreamChain.Input Ready(DateTime now) => new()
    {
        NowUtc = now,
        VideoOn = true,
        Obs = StreamChain.ObsState.Connected,
        ObsHost = "localhost",
        ObsOnThisPc = true,
        ObsRunningHere = true,
        ObsInstalledHere = true,
        ObsVersion = "32.0.2",
        ObsSetUp = true,
        CameraName = "Elgato Facecam 4K",
        WebServerRunning = true,
        StreamMixOn = true,
        SignedInToYouTube = true,
        PublishingOn = true,
    };

    private static StreamChain.Status YouTube(StreamChain.Input i) =>
        StreamChain.For(i).Single(s => s.Link == StreamChain.LinkId.YouTube);

    // ================================================================ P1

    [Fact]
    public void BugHunt30_P1_the_wait_gives_way_only_once_youtube_has_ended_the_broadcast()
    {
        Assert.True(StreamPageLayout.WaitGivesWayToGoLiveAgain(At(3)));
        Assert.False(StreamPageLayout.WaitGivesWayToGoLiveAgain(null));
    }

    [Fact]
    public void BugHunt30_P1_youtube_ending_the_broadcast_in_the_wait_puts_go_live_back_in_place_of_the_filling_button()
    {
        DateTime? ended = null;

        OnPage(page =>
        {
            var now = At(0);
            page.UtcNow = () => now;
            page.InputSource = () => Ready(now) with
            {
                Obs = StreamChain.ObsState.Streaming,
                OpenPieceSinceUtc = At(0),
                BroadcastState = "ready",
                YouTubeEndedUtc = ended,
            };

            page.RunStarted(StreamPageLayout.LongRun.GoLive);
            page.RunReport(new StreamRun.Report(StreamRun.Id.ObsSends, StreamRun.State.Running));
            page.RunReport(new StreamRun.Report(StreamRun.Id.YouTubeShows, StreamRun.State.Running));
            page.RunEnded();

            // The normal wait goes on while YouTube hasn't said anything.
            now = At(5);
            page.Redraw();
            Assert.True(page.Run.Tail);
            Assert.True(page.GoingLook.Shown);

            // YouTube ends the broadcast while OBS keeps sending.
            ended = At(8);
            now = At(10);
            page.Redraw();

            Assert.False(page.Run.Tail);
            Assert.Equal(StreamRun.State.Done, page.Run.Outcome);

            // Not "check YouTube Studio": the wait ended quietly.
            Assert.DoesNotContain(page.Run.Steps, s => s.Words == StreamRun.YouTubeNotShownYet);

            // Once the red light is past its grace, Go live again is the main button, shown.
            now = At(20);
            page.Redraw();
            Assert.False(page.GoingLook.Shown);
            Assert.Equal(StreamChain.Light.Red, page.RowsShown.Single(r => r.Row == StreamPageLayout.Row.YouTube).Light);
        });
    }

    // ================================================================ P2

    [Fact]
    public void BugHunt30_P2_youtube_not_live_yet_is_not_a_problem_for_the_first_minute_of_sending()
    {
        var sending = Ready(At(20)) with
        {
            Obs = StreamChain.ObsState.Streaming,
            OpenPieceSinceUtc = At(0),
            BroadcastState = "liveStarting",
        };

        var waiting = YouTube(sending);
        Assert.Equal(StreamChain.Light.Off, waiting.Light);
        Assert.Equal(StreamChain.WaitingForYouTubeWords, waiting.Words);

        // Longer than YouTube ever takes: amber, a problem, as before.
        var stuck = YouTube(sending with { NowUtc = At(61) });
        Assert.Equal(StreamChain.Light.Amber, stuck.Light);
        Assert.Equal(StreamChain.WaitingForYouTubeWords, stuck.Words);

        // With no piece to tell when sending began, it can't be told: amber.
        Assert.Equal(StreamChain.Light.Amber, YouTube(sending with { OpenPieceSinceUtc = null }).Light);

        Assert.True(StreamChain.YouTubeStillShowing(At(0), At(59)));
        Assert.False(StreamChain.YouTubeStillShowing(At(0), At(60)));
        Assert.False(StreamChain.YouTubeStillShowing(null, At(1)));
    }

    [Fact]
    public void BugHunt30_P2_a_normal_go_live_puts_nothing_in_the_nights_list_and_no_fix_step()
    {
        var state = "ready";

        OnPage(page =>
        {
            var now = At(0);
            page.UtcNow = () => now;
            page.InputSource = () => Ready(now) with
            {
                Obs = StreamChain.ObsState.Streaming,
                OpenPieceSinceUtc = At(0),
                BroadcastState = state,
            };

            for (var s = 0; s <= 25; s++)
            {
                now = At(s);
                page.Redraw();
            }

            Assert.Equal(StreamChain.Light.Off, page.RowsShown.Single(r => r.Row == StreamPageLayout.Row.YouTube).Light);
            Assert.Empty(page.Problems.Problems);

            state = "live";
            now = At(26);
            page.Redraw();
            Assert.Empty(page.Problems.Problems);
            Assert.Equal(string.Empty, page.Problems.NightWords());
        });
    }


    // ================================================================ PL1

    [Fact]
    public void BugHunt30_PL1_race_control_still_says_youtube_isnt_live_yet_during_the_normal_wait()
    {
        var sending = Ready(At(20)) with
        {
            Obs = StreamChain.ObsState.Streaming,
            OpenPieceSinceUtc = At(0),
            BroadcastState = "liveStarting",
        };
        var chain = StreamChain.For(sending);

        // Still no problem for the Stream page and the night's list...
        Assert.Equal(StreamChain.Light.Off, YouTube(sending).Light);
        Assert.NotEqual(StreamChain.LinkId.YouTube, StreamChain.Worst(chain).Link);

        // ...but Race Control's STREAM block reads the wait, amber, not "All good".
        var bar = MainForm.StreamBarWords(StreamChain.WorstForRaceControl(chain));
        Assert.Equal(StreamChain.Light.Amber, bar.Light);
        Assert.Equal("YouTube: " + StreamChain.WaitingForYouTubeWords, bar.Words);

        // A real problem elsewhere still comes first.
        var red = new StreamChain.Status(StreamChain.LinkId.CameraAndObs, "Camera and OBS", StreamChain.Light.Red, "OBS stopped.");
        Assert.Same(red, StreamChain.WorstForRaceControl([red, .. chain.Skip(1)]));

        // Once YouTube is live, the block goes back to the worst light as before.
        var live = StreamChain.For(sending with { BroadcastState = "live" });
        Assert.Equal(StreamChain.Worst(live), StreamChain.WorstForRaceControl(live));
    }

    [Fact]
    public void BugHunt30_PL1_the_stream_block_and_ready_to_race_read_the_race_control_light()
    {
        var pages = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.Pages.cs"));
        var stream = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.Stream.cs"));

        Assert.Contains("StreamBarWords(StreamChain.WorstForRaceControl(page.Shown))", pages);
        var ready = stream[stream.IndexOf("private string? StreamProblemForReady()", StringComparison.Ordinal)..];
        ready = ready[..ready.IndexOf("return worst.Light", StringComparison.Ordinal)];
        Assert.Contains("StreamChain.WorstForRaceControl(", ready);
    }

    // ================================================================ P3

    [Fact]
    public void BugHunt30_P3_a_second_press_inside_the_hold_does_nothing()
    {
        Assert.True(StreamPageLayout.BeRightBackPressCounts(null, At(0)));

        // A double-click: two Clicks a fraction of a second apart.
        Assert.False(StreamPageLayout.BeRightBackPressCounts(At(0), At(0.3)));

        // Still inside the hold. Bug hunt 31 P1: by now the draw has usually made
        // the main button Stop, so that second click is held by MainStopPressCounts.
        Assert.False(StreamPageLayout.BeRightBackPressCounts(At(0), At(1.2)));

        // A real second press, to come back to the race.
        Assert.True(StreamPageLayout.BeRightBackPressCounts(At(0), At(1.5)));
        Assert.True(StreamPageLayout.BeRightBackPressCounts(At(0), At(30)));

        // The clock put back: never held for good.
        Assert.True(StreamPageLayout.BeRightBackPressCounts(At(10), At(0)));
    }

    [Fact]
    public void BugHunt30_P3_both_be_right_back_buttons_go_through_the_hold()
    {
        var page = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.StreamPage.cs"));
        var setup = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.StreamSetup.cs"));

        var main = page[page.IndexOf("case StreamPageLayout.MainAction.BeRightBack:", StringComparison.Ordinal)..];
        main = main[..main.IndexOf("break;", StringComparison.Ordinal)];
        Assert.Contains("PressBeRightBack()", main);
        Assert.DoesNotContain("Flow.ToggleBeRightBack()", main);
        Assert.Contains("StreamPageLayout.BeRightBackPressCounts(_brbPressedUtc, now)", page);

        var small = setup[setup.IndexOf("page.BeRightBackButton.Click +=", StringComparison.Ordinal)..];
        small = small[..small.IndexOf("};", StringComparison.Ordinal)];
        Assert.Contains("PressBeRightBack();", small);
        Assert.DoesNotContain("Flow.ToggleBeRightBack()", small);
    }

    // ================================================================ P4

    private static IReadOnlyList<StreamPageLayout.RowLook> RowsWith(StreamChain.Light camera) =>
        StreamPageLayout.Rows(StreamChain.For(Ready(T0)), new StreamPageLayout.GraphicsFacts(true, true, "Race night (auto)", true, 9, 16))
            .Select(r => r.Row == StreamPageLayout.Row.CameraAndObs ? r with { Light = camera, Words = "The camera is black." } : r with { Light = StreamChain.Light.Green })
            .ToList();

    [Fact]
    public void BugHunt30_P4_last_race_nights_problems_are_not_tonights()
    {
        var log = new StreamProblemLog();

        // Last night, 9 PM local: a camera problem, fixed.
        var lastNight = new DateTime(2026, 11, 30, 21, 0, 0, DateTimeKind.Local).ToUniversalTime();
        log.Update(RowsWith(StreamChain.Light.Red), lastNight, live: true);
        log.Update(RowsWith(StreamChain.Light.Red), lastNight.AddSeconds(10), live: true);
        log.Update(RowsWith(StreamChain.Light.Green), lastNight.AddSeconds(20), live: true);
        Assert.StartsWith("1 problem tonight", log.NightWords());

        // Still the same race night after midnight (it runs 6am to 6am).
        var lateSameNight = new DateTime(2026, 12, 1, 2, 0, 0, DateTimeKind.Local).ToUniversalTime();
        log.Update(RowsWith(StreamChain.Light.Green), lateSameNight, live: false);
        Assert.StartsWith("1 problem tonight", log.NightWords());

        // HeatCaller left open into the next race night.
        var tonight = new DateTime(2026, 12, 1, 18, 0, 0, DateTimeKind.Local).ToUniversalTime();
        log.Update(RowsWith(StreamChain.Light.Green), tonight, live: false);
        Assert.Equal(string.Empty, log.NightWords());
    }

    [Fact]
    public void BugHunt30_P4_a_problem_still_going_at_the_turn_of_the_night_is_kept()
    {
        var log = new StreamProblemLog();
        var late = new DateTime(2026, 12, 1, 5, 59, 0, DateTimeKind.Local).ToUniversalTime();
        log.Update(RowsWith(StreamChain.Light.Red), late, live: true);
        log.Update(RowsWith(StreamChain.Light.Red), late.AddSeconds(10), live: true);
        log.Update(RowsWith(StreamChain.Light.Red), late.AddMinutes(2), live: true);

        Assert.Single(log.Problems);
    }

    [Fact]
    public void BugHunt30_P4_test_the_streams_own_stream_does_not_count_towards_the_night()
    {
        var now = At(100);

        // Tonight's stream: counts.
        Assert.True(StreamPageLayout.CountsTowardsTheNight(true, StreamPageLayout.LongRun.GoLive, false, At(10), now));
        Assert.True(StreamPageLayout.CountsTowardsTheNight(true, StreamPageLayout.LongRun.None, false, null, now));

        // Not live: never.
        Assert.False(StreamPageLayout.CountsTowardsTheNight(false, StreamPageLayout.LongRun.GoLive, false, At(10), now));

        // The test running, or its stream still ending after.
        Assert.False(StreamPageLayout.CountsTowardsTheNight(true, StreamPageLayout.LongRun.TestTheStream, true, null, now));
        Assert.False(StreamPageLayout.CountsTowardsTheNight(true, StreamPageLayout.LongRun.TestTheStream, false, At(90), now));

        // Long after the test: a stream started in OBS by hand counts.
        Assert.True(StreamPageLayout.CountsTowardsTheNight(true, StreamPageLayout.LongRun.TestTheStream, false, At(10), now));
    }

    [Fact]
    public void BugHunt30_P4_the_page_keeps_a_test_out_of_the_nights_list()
    {
        OnPage(page =>
        {
            var now = At(0);
            page.UtcNow = () => now;

            // The test's own stream, with a black camera the whole time.
            page.InputSource = () => Ready(now) with { Obs = StreamChain.ObsState.Streaming, Picture = StreamChain.Picture.Black };
            page.RunStarted(StreamPageLayout.LongRun.TestTheStream);

            for (var s = 0; s <= 20; s++)
            {
                now = At(s);
                page.Redraw();
            }

            Assert.Empty(page.Problems.Problems);

            // The control: the same black camera on tonight's own stream (no
            // test running, and long after the test) is listed.
            page.RunEnded();

            for (var s = 60; s <= 80; s++)
            {
                now = At(s);
                page.Redraw();
            }

            Assert.NotEmpty(page.Problems.Problems);
        });
    }

    // ================================================================ P5

    [Fact]
    public async Task BugHunt30_P5_stop_trying_while_obs_starts_the_stream_says_it_came_too_late()
    {
        using var rig = new ObsRig(new FakeObs { FollowsStartStop = true });
        rig.Settings.ObsStartStopWithGoLive = true;
        await rig.ConnectedAsync();
        rig.Screen.OnStep = r =>
        {
            if (r is { Id: StreamRun.Id.ObsSends, State: StreamRun.State.Running })
            {
                rig.Flow.StopTrying();
            }
        };

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        // The stream went ahead (D1: never stopped part-way), and the director is told.
        Assert.Single(rig.Fake.Requests, q => q.Type == "StartStream");
        string last;
        lock (rig.Screen.Live) { last = rig.Screen.Live[^1]; }
        Assert.StartsWith(StreamNightFlow.TooLateToStopTryingWords, last);
        Assert.Contains("Press Stop", StreamNightFlow.TooLateToStopTryingWords);

        // Said once, and the stop is not left over for anything after.
        lock (rig.Screen.Live)
        {
            Assert.Single(rig.Screen.Live, w => w.Contains(StreamNightFlow.TooLateToStopTryingWords));
        }
    }

    [Fact]
    public async Task BugHunt30_P5_a_go_live_without_stop_trying_says_nothing_of_it()
    {
        using var rig = new ObsRig(new FakeObs { FollowsStartStop = true });
        rig.Settings.ObsStartStopWithGoLive = true;
        await rig.ConnectedAsync();

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        lock (rig.Screen.Live)
        {
            Assert.DoesNotContain(rig.Screen.Live, w => w.Contains(StreamNightFlow.TooLateToStopTryingWords));
        }
    }

    [Fact]
    public async Task BugHunt30_P5_stop_trying_left_over_when_obs_is_already_streaming_is_said_too_late()
    {
        // OBS already sending: no step is said after Go live's checks, so a
        // Stop trying pressed while they run has nothing left to stop.
        using var rig = new ObsRig(new FakeObs { Streaming = true });
        rig.Settings.ObsStartStopWithGoLive = true;
        await rig.ConnectedAsync();
        rig.Asked = () => rig.Flow.StopTrying();

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        string last;
        lock (rig.Screen.Live) { last = rig.Screen.Live[^1]; }
        Assert.StartsWith(StreamNightFlow.TooLateToStopTryingWords + " OBS is already streaming.", last);
    }

    // ================================================================ rigs

    private static void OnPage(Action<StreamPageControl> act)
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var page = new StreamPageControl();
                page.InputSource = () => Ready(DateTime.UtcNow);
                page.FactsSource = () => new StreamPageControl.PageFacts
                {
                    Graphics = new StreamPageLayout.GraphicsFacts(true, true, "Race night (auto)", true, 9, 16),
                    SavedSteps = StreamPageLayout.AllSteps.Select(s => s.ToString()).ToList(),
                    YouTubeChosen = true,
                    Tested = true,
                };

                foreach (var row in StreamPageLayout.AllRows)
                {
                    page.HostRow(row, new Label { Text = row.ToString() });
                }

                page.HostGraphics(new Label());
                page.HostCamera(new Panel(), new Label());
                page.Finish();
                act(page);
            }
            catch (Exception ex)
            {
                failed = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failed is not null)
        {
            throw new Xunit.Sdk.XunitException(failed.ToString());
        }
    }

    /// <summary>The window, written down, with the page's own run tracker behind RunStep.</summary>
    private sealed class Screen : IStreamNightScreen
    {
        public List<string> Live { get; } = new();
        public StreamRunTracker Run { get; } = new();
        public Action<StreamRun.Report>? OnStep { get; set; }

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

        public void RunPlan(IReadOnlyList<StreamRun.Id> plan) => Run.SetPlan(plan);

        public void RunStep(StreamRun.Report report)
        {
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
                Obs = () => { Asked?.Invoke(); return Link; },
                Tonight = () => Tonight,
                Plan = () => YouTubeNightPlan.For(Settings, Club, DateTime.Now),
                ObsCollectionCurrent = () => true,
                ObsSetUpWhole = () => true,
                LaptopAddress = _ => "http://localhost:8080/",
                ObsOnThisPc = () => true,
                ServerRunning = () => true,
                PageAnswers = (_, _) => Task.FromResult(true),
                MeasureUpload = _ => Task.FromResult<double?>(null),
                Delay = (_, _) => Task.CompletedTask,
            }, Screen);
        }

        public FakeObs Fake { get; }
        public AppSettings Settings { get; }
        public StreamTonight Tonight { get; } = new();
        public ObsLink Link { get; }
        public Screen Screen { get; } = new();
        public StreamNightFlow Flow { get; }

        /// <summary>Called while Go live works, each time it looks at OBS (where no step is said).</summary>
        public Action? Asked { get; set; }

        public async Task ConnectedAsync()
        {
            Link.Start();
            Assert.True(await TestLinks.Within(Wait, () => Link.Status.Connected), Link.State);
        }

        public void Dispose()
        {
            Link.Dispose();
            Fake.Dispose();
        }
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
