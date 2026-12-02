namespace HeatCaller.Tests;

/// <summary>
/// The Stream page itself (29 Nov 2026, plans/stream-tab-redesign-plan.md
/// option H with the fix guide): built on its own with made-up facts, on a
/// window thread. The rules under it are in StreamPageLayoutTests.
/// </summary>
public class StreamPageControlTests
{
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

    private static readonly IReadOnlyList<string> AllSteps = StreamPageLayout.AllSteps.Select(s => s.ToString()).ToList();

    private static StreamPageControl.PageFacts Facts(IReadOnlyList<string>? steps = null) => new()
    {
        Graphics = new StreamPageLayout.GraphicsFacts(true, true, "Race night (auto)", true, 9, 16),
        SavedSteps = steps ?? AllSteps,
        YouTubeChosen = true,
        Tested = true,
    };

    /// <summary>The page on a window thread; <paramref name="act"/> moves the clock and looks.</summary>
    private static void OnPage(Action<StreamPageControl, Action<TimeSpan>> act, Func<DateTime, StreamChain.Input> input, Func<StreamPageControl.PageFacts>? facts = null, Action<StreamPageControl>? before = null)
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                // After the page's first minute (its longer start-up grace).
                var now = DateTime.UtcNow.AddMinutes(5);
                using var page = new StreamPageControl();
                page.InputSource = () => input(now);
                page.FactsSource = facts ?? (() => Facts());

                foreach (var row in StreamPageLayout.AllRows)
                {
                    page.HostRow(row, new Label { Text = row.ToString() });
                }

                page.HostGraphics(new Label());
                page.HostCamera(new Panel(), new Label());
                before?.Invoke(page);
                page.Finish();

                act(page, by =>
                {
                    now += by;
                    page.Redraw();
                });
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

    [Fact]
    public void A_problem_later_on_waits_out_its_grace_then_the_main_button_is_its_fix()
    {
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            Assert.Equal(StreamPageLayout.MainAction.GoLive, page.MainShown.Action);

            tick(TimeSpan.FromSeconds(6));
            Assert.Equal(StreamPageLayout.MainAction.Fix, page.MainShown.Action);
            Assert.Equal("Find cameras", page.MainShown.Text);
            Assert.Equal(StreamPageLayout.Row.CameraAndObs, page.OpenRow);
        }, now => Ready(now) with { CameraMissing = true });
    }

    [Fact]
    public void Two_problems_heatcaller_can_fix_make_the_main_button_fix_both()
    {
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));
            Assert.True(page.MainShown.Text == "Fix both", string.Join(" | ", page.RowsShown.Select(r => $"{r.Row} {r.Light} {r.Fix} {r.Words}")));
            Assert.Equal(StreamPageLayout.MainAction.FixAll, page.MainShown.Action);
        }, now => Ready(now) with { CameraMissing = true, WebServerRunning = false });
    }

    [Fact]
    public void While_live_a_black_camera_makes_be_right_back_the_main_button_and_stop_once_it_is_on()
    {
        var brb = false;
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));
            Assert.Equal(StreamPageLayout.MainAction.BeRightBack, page.MainShown.Action);

            brb = true;
            tick(TimeSpan.FromSeconds(1));
            Assert.Equal(StreamPageLayout.MainAction.Stop, page.MainShown.Action);
        }, now => Ready(now) with { Obs = StreamChain.ObsState.Streaming, OpenPieceSinceUtc = now.AddMinutes(-30), Picture = StreamChain.Picture.Black, Racing = true },
        () => Facts() with { BeRightBackOn = brb });
    }

    [Fact]
    public void All_green_and_set_up_the_main_button_is_go_live_and_the_six_statuses_are_kept_for_race_control()
    {
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            Assert.Equal("Go live", page.MainShown.Text);
            Assert.Equal(6, page.Shown.Count);
            Assert.Equal(6, page.RowsShown.Count);
            Assert.Null(page.OpenRow);
        }, Ready);
    }

    [Fact]
    public void A_club_that_was_already_streaming_starts_with_what_is_green_now_saved()
    {
        IReadOnlySet<StreamPageLayout.Step>? saved = null;
        OnPage((page, tick) => tick(TimeSpan.Zero), Ready, () => Facts(steps: []), before: page => page.StepsChanged += steps => saved = steps);

        Assert.NotNull(saved);
        Assert.Contains(StreamPageLayout.Step.TurnOn, saved!);
        Assert.Contains(StreamPageLayout.Step.CameraAndObs, saved!);
        Assert.Contains(StreamPageLayout.Step.Test, saved!);
    }

    [Fact]
    public void Video_off_the_main_button_turns_it_on()
    {
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            Assert.Equal(new StreamPageLayout.MainButton("Turn it on", StreamPageLayout.MainAction.TurnOn), page.MainShown);
        }, now => new StreamChain.Input { NowUtc = now }, () => new StreamPageControl.PageFacts());
    }

    [Fact]
    public void The_studio_takes_the_page_body_and_back_to_the_stream_gives_it_back()
    {
        OnPage((page, tick) =>
        {
            var studio = new Panel();
            var closed = false;
            page.StudioClosed += () => closed = true;

            page.ShowStudio(studio, 400);
            Assert.True(page.StudioShown);
            Assert.Same(page, FindPage(studio));

            page.HideStudio();
            Assert.False(page.StudioShown);
            Assert.Null(studio.Parent);
            Assert.False(closed);
        }, Ready);

        static Control? FindPage(Control c)
        {
            for (var p = c.Parent; p is not null; p = p.Parent)
            {
                if (p is StreamPageControl)
                {
                    return p;
                }
            }

            return null;
        }
    }

    [Fact]
    public void The_look_and_the_stream_ended_words()
    {
        Assert.Equal("http://localhost:8080/overlay/auto", StreamWiring.LookUrl("http://localhost:8080/", ""));
        Assert.Equal("http://192.168.1.4:8080/overlay/upstate", StreamWiring.LookUrl("http://192.168.1.4:8080", " upstate "));

        var start = new DateTime(2026, 11, 29, 19, 0, 0, DateTimeKind.Utc);
        Assert.Equal("Ran 2:31:10 · most watching 37 · Copy chapters is in the strip above · OBS's recording, if it kept one, is in OBS's recording folder.",
            StreamWiring.EndedWords(start, start + new TimeSpan(2, 31, 10), 37, chapters: true));
        Assert.StartsWith("OBS's recording", StreamWiring.EndedWords(null, start, null, chapters: false));

        var choices = StreamNightFlow.SetupChoices(true, "http://localhost:8080/", null, false, null, false);
        Assert.Equal("http://localhost:8080/overlay/auto", choices.OverlayUrl);
    }

    // ---------------------------------------------------------------- The flicker (29 Nov 2026, Asher's screen recording)

    /// <summary>A fixed start for the live made-up nights (their own clock moves; this doesn't).</summary>
    private static readonly DateTime Since = DateTime.UtcNow.AddMinutes(-25);

    private static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(x => All(x).Prepend(x));

    [Fact]
    public void A_steady_live_night_draws_the_page_once_and_only_the_clock_moves()
    {
        // WHY: the live clock's seconds were in what decided "something changed",
        // so the whole page was drawn again every second and flickered.
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            var draws = page.FullDraws;
            var keyBefore = page.DrawnKey;
            var first = page.Controls.Cast<Control>().SelectMany(All).OfType<Label>().First(l => l.Text.StartsWith("LIVE", StringComparison.Ordinal)).Text;

            for (var i = 0; i < 5; i++)
            {
                tick(TimeSpan.FromSeconds(1));
            }

            Assert.True(draws == page.FullDraws, keyBefore + "  >>>  " + page.DrawnKey);
            var after = page.Controls.Cast<Control>().SelectMany(All).OfType<Label>().First(l => l.Text.StartsWith("LIVE", StringComparison.Ordinal)).Text;
            Assert.NotEqual(first, after);
        }, now => Ready(now) with { Obs = StreamChain.ObsState.Streaming, OpenPieceSinceUtc = Since, BitrateKbps = 3000, RelayAskedUtc = now.AddSeconds(-20), RelayLiveVideo = "abc", OpenPieceVideoId = "abc", PublishingOn = true, LinkCheck = StreamChain.VideoCheck.Playable, BroadcastState = "live", StreamHealth = "good" });
    }

    [Theory]
    [InlineData("setup")]
    [InlineData("fix")]
    [InlineData("live")]
    [InlineData("folded")]
    public void Drawing_the_page_again_never_hides_and_shows_a_part(string state)
    {
        // WHY: each drawing hid parts of the guide and showed them again, and
        // each flip made the cards measure again - the scroll bar flashed.
        Func<DateTime, StreamChain.Input> input = state switch
        {
            "fix" => now => Ready(now) with { CameraMissing = true, WebServerRunning = false },
            "live" => now => Ready(now) with { Obs = StreamChain.ObsState.Streaming, OpenPieceSinceUtc = now.AddMinutes(-30), Picture = StreamChain.Picture.Black, Racing = true },
            _ => Ready,
        };
        Func<StreamPageControl.PageFacts> facts = state == "setup" ? () => Facts(steps: ["TurnOn", "YouTube"]) with { Tested = false } : () => Facts();

        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));

            var flips = 0;
            foreach (var c in All(page))
            {
                c.VisibleChanged += (_, _) => flips++;
                c.TextChanged += (_, _) => flips++;
            }

            page.Redraw(force: true);
            page.Redraw(force: true);
            Assert.Equal(0, flips);
        }, input, facts);
    }

    [Fact]
    public void Live_and_all_green_shows_the_lights_and_folds_back_after_a_row_is_closed()
    {
        // WHY (29 Nov 2026, Asher: "where did the green flow of dots go"): one row
        // opened and closed kept every row showing for the rest of the night.
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            Assert.Equal((true, true), page.LightsLook);

            // Pressed through Click itself: PerformClick does nothing on a button that isn't on screen.
            void Press(string name) => typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(All(page).OfType<Button>().First(b => b.AccessibleName == name || b.Text == name), [EventArgs.Empty]);

            Press("Open Camera and OBS");
            Assert.Equal((true, false), page.LightsLook);
            Press("Open Camera and OBS");
            Assert.Equal((true, true), page.LightsLook);

            // Show each part shows them all until Hide each part.
            Press("Show each part");
            Assert.Equal((true, false), page.LightsLook);
            Press("Hide each part");
            Assert.Equal((true, true), page.LightsLook);
        }, now => Ready(now) with { Obs = StreamChain.ObsState.Streaming, OpenPieceSinceUtc = Since, BitrateKbps = 3000, RelayAskedUtc = now.AddSeconds(-20), RelayLiveVideo = "abc", OpenPieceVideoId = "abc", PublishingOn = true, LinkCheck = StreamChain.VideoCheck.Playable, BroadcastState = "live", StreamHealth = "good" });
    }

    // ---------------------------------------------------------------- motion while it works (30 Nov 2026, plans/stream-wait-motion-plan.md)

    [Fact]
    public void The_lights_sit_under_the_header_when_not_live_too()
    {
        // Asher, 30 Nov 2026: "Under the header always".
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            Assert.True(page.LightsLook.Lights);
        }, Ready);
    }

    [Fact]
    public void Go_live_running_fills_the_button_lights_the_part_and_stops_when_the_work_ends()
    {
        OnPage((page, tick) =>
        {
            var clock = DateTime.UtcNow;
            page.UtcNow = () => clock;
            page.MotionOn = () => true;
            tick(TimeSpan.Zero);

            page.MainRunning = true;
            page.RunStarted(StreamPageLayout.LongRun.GoLive);
            page.RunReport(new StreamRun.Report(StreamRun.Id.StartObs, StreamRun.State.Running));
            clock = clock.AddSeconds(2);
            page.Animate();

            // The button that fills stands in for Go live, naming the step (no history yet: no countdown).
            Assert.Equal((true, "Start OBS..."), (page.GoingLook.Shown, page.GoingLook.Caption));
            Assert.Equal(StreamWaitLook.Turn.Waiting, page.LineTurn);
            Assert.Equal((StreamChain.LinkId.CameraAndObs, StreamWaitLook.Turn.Waiting), page.LightsRun);
            Assert.True(page.MotionTicking);
            Assert.Equal("Waiting on OBS.", page.LadderWords);

            // Late: the ladder says why, and the limit.
            clock = clock.AddSeconds(30);
            page.Animate();
            Assert.EndsWith("HeatCaller gives it up to 45 s.", page.LadderWords);

            page.RunReport(new StreamRun.Report(StreamRun.Id.FillCamera, StreamRun.State.Running));
            page.MainRunning = false;
            page.RunEnded();

            // Over and well: Go live is back, nothing is drawn, the timer stops.
            Assert.False(page.GoingLook.Shown);
            Assert.Equal(StreamWaitLook.Turn.None, page.LineTurn);
            Assert.Equal((null, StreamWaitLook.Turn.None), page.LightsRun);
            Assert.False(page.MotionTicking);
            Assert.Equal(string.Empty, page.LadderWords);
        }, Ready);
    }

    [Fact]
    public void A_stop_leaves_a_still_red_line_and_nothing_moving()
    {
        OnPage((page, tick) =>
        {
            var clock = DateTime.UtcNow;
            page.UtcNow = () => clock;
            page.MotionOn = () => true;
            tick(TimeSpan.Zero);

            page.RunStarted(StreamPageLayout.LongRun.GoLive);
            page.RunReport(new StreamRun.Report(StreamRun.Id.Internet, StreamRun.State.Running));
            page.RunReport(new StreamRun.Report(null, StreamRun.State.Stopped, NetCheck.Words(NetCheck.Result.Offline)));
            page.RunEnded();

            Assert.Equal(StreamWaitLook.Turn.Stopped, page.LineTurn);
            Assert.False(page.MotionShown.Moving);
            Assert.False(page.GoingLook.Shown);
        }, Ready);
    }

    [Fact]
    public void Youtube_showing_the_stream_ends_the_run_once_the_broadcast_is_live()
    {
        var state = "ready";

        OnPage((page, tick) =>
        {
            var clock = DateTime.UtcNow;
            page.UtcNow = () => clock;
            page.MotionOn = () => true;
            tick(TimeSpan.Zero);

            page.RunStarted(StreamPageLayout.LongRun.GoLive);
            page.RunReport(new StreamRun.Report(StreamRun.Id.ObsSends, StreamRun.State.Running));
            page.RunReport(new StreamRun.Report(StreamRun.Id.YouTubeShows, StreamRun.State.Running));
            page.RunEnded();

            // The work is over, but YouTube hasn't shown it yet: the filling
            // button, the line and the lights keep going (1 Dec 2026).
            Assert.True(page.Run.Tail);
            Assert.True(page.GoingLook.Shown);
            Assert.Equal((StreamChain.LinkId.YouTube, StreamWaitLook.Turn.Waiting), page.LightsRun);

            state = "live";
            tick(TimeSpan.FromSeconds(1));

            Assert.False(page.Run.Tail);
            Assert.False(page.GoingLook.Shown);
            Assert.Equal(StreamRun.State.Done, page.Run.Outcome);
            Assert.Equal(StreamWaitLook.Turn.None, page.LineTurn);
        }, now => Ready(now) with { BroadcastState = state });
    }

    [Fact]
    public void With_windows_animations_off_nothing_moves_but_the_words_and_colours_still_change()
    {
        OnPage((page, tick) =>
        {
            page.MotionOn = () => false;
            tick(TimeSpan.Zero);

            page.RunStarted(StreamPageLayout.LongRun.SetUpObs);
            page.Animate();

            Assert.False(page.MotionShown.Moving);
            Assert.Equal(StreamWaitLook.Turn.Waiting, page.LineTurn);
            Assert.Equal("Set up OBS...", page.GoingLook.Caption);
        }, Ready);
    }

    [Fact]
    public void Stop_trying_shows_for_go_live_only_and_says_it_is_stopping_once_pressed()
    {
        // D1 (30 Nov 2026, Asher: "All as suggested").
        OnPage((page, tick) =>
        {
            var asked = 0;
            page.StopTryingRequested += () => asked++;
            tick(TimeSpan.Zero);

            page.RunStarted(StreamPageLayout.LongRun.GoLive);
            Assert.Equal((true, StreamPageControl.StopTryingText, true), page.StopTryingLook);

            page.PressStopTrying();
            page.PressStopTrying();
            Assert.Equal(1, asked);
            Assert.Equal((true, StreamPageControl.StoppingText, false), page.StopTryingLook);

            page.RunEnded();
            Assert.False(page.StopTryingLook.Shown);

            // A run of one step has nothing to stop between.
            page.RunStarted(StreamPageLayout.LongRun.SetUpObs);
            Assert.False(page.StopTryingLook.Shown);
        }, Ready);
    }

    [Fact]
    public void The_camera_restarting_itself_shows_on_its_row_only()
    {
        // D4 (30 Nov 2026, Asher: "All as suggested").
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            page.RowWorking(StreamPageLayout.Row.CameraAndObs, StreamWiring.AutoRestartingWords(2));

            Assert.Equal("Restarting the camera (try 2 of 3)...", page.RowWorkingWords(StreamPageLayout.Row.CameraAndObs));
            Assert.Equal(StreamWaitLook.Turn.None, page.LineTurn);
            Assert.False(page.MotionTicking);

            page.RowWorking(StreamPageLayout.Row.CameraAndObs, null);
            Assert.Null(page.RowWorkingWords(StreamPageLayout.Row.CameraAndObs));
        }, Ready);
    }

    [Fact]
    public void Learned_times_are_kept_and_the_next_run_counts_down_from_them()
    {
        var history = new Dictionary<string, List<long>>();
        var saves = 0;

        OnPage((page, tick) =>
        {
            var clock = DateTime.UtcNow;
            page.UtcNow = () => clock;
            page.MotionOn = () => true;
            page.RunHistory = () => history;
            page.RunHistoryChanged += () => saves++;
            tick(TimeSpan.Zero);

            page.RunStarted(StreamPageLayout.LongRun.SetUpObs);
            clock = clock.AddSeconds(8);
            page.RunEnded();
            Assert.Equal(new List<long> { 8000 }, history["SetUpObs"]);
            Assert.Equal(1, saves);

            page.RunStarted(StreamPageLayout.LongRun.SetUpObs);
            clock = clock.AddSeconds(3);
            page.Animate();
            Assert.Equal("About 5 s · Set up OBS", page.GoingLook.Caption);
        }, Ready);
    }
}
