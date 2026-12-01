using System.Reflection;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 (29 Nov 2026): the Stream page. The main button held while
/// Go live or Fix all runs (#15); the guide closing again after Change the
/// setup (#18); the Stream ended line waiting for the stream to end, so a No
/// to "Stop tonight's stream?" doesn't write it (#39); a preset edited from
/// the page going on the stream as the club's copy (#4); and the Studio's
/// live picture started when it opens in the page (#5).
/// </summary>
public sealed class BugHunt25_StreamPageTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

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

    private static StreamChain.Input LiveWithABlackCamera(DateTime now) =>
        Ready(now) with { Obs = StreamChain.ObsState.Streaming, OpenPieceSinceUtc = now.AddMinutes(-30), Picture = StreamChain.Picture.Black, Racing = true };

    private static StreamPageControl.PageFacts Facts() => new()
    {
        Graphics = new StreamPageLayout.GraphicsFacts(true, true, "Race night (auto)", true, 9, 16),
        SavedSteps = StreamPageLayout.AllSteps.Select(s => s.ToString()).ToList(),
        YouTubeChosen = true,
        Tested = true,
    };

    private static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(x => All(x).Prepend(x));

    private static string GuideTitle(StreamPageControl page) =>
        ((Label)typeof(StreamPageControl).GetField("_guideTitle", Private)!.GetValue(page)!).Text;

    // Pressed through Click itself: PerformClick does nothing on a button that isn't on screen.
    private static void Press(StreamPageControl page, string name) =>
        typeof(Control).GetMethod("OnClick", Private)!
            .Invoke(All(page).OfType<Button>().First(b => b.Text == name), [EventArgs.Empty]);

    /// <summary>The page on a window thread, with made-up facts; the second argument moves the clock and draws.</summary>
    private static void OnPage(Action<StreamPageControl, Action<TimeSpan>> act, Func<DateTime, StreamChain.Input> input, Func<StreamPageControl.PageFacts>? facts = null)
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
                page.FactsSource = facts ?? Facts;

                foreach (var row in StreamPageLayout.AllRows)
                {
                    page.HostRow(row, new Label { Text = row.ToString() });
                }

                page.HostGraphics(new Label());
                page.HostCamera(new Panel(), new Label());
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

    // ---------------------------------------------------------------- #15: the main button is held

    [Theory]
    [InlineData(true, "GoLive", true)]
    [InlineData(true, "FixAll", true)]
    [InlineData(false, "GoLive", false)]
    [InlineData(false, "FixAll", false)]
    // Whatever is running, the director can always put Be right back on, stop, or do one fix.
    [InlineData(true, "Stop", false)]
    [InlineData(true, "BeRightBack", false)]
    [InlineData(true, "Fix", false)]
    [InlineData(true, "TurnOn", false)]
    public void Hunt25_15_Go_live_and_fix_all_are_held_while_one_of_them_runs(bool running, string action, bool held) =>
        Assert.Equal(held, StreamPageLayout.MainHeld(running, Enum.Parse<StreamPageLayout.MainAction>(action)));

    [Fact]
    public void Hunt25_15_Go_live_after_youtube_ended_the_broadcast_is_held_too_and_any_other_fix_is_not()
    {
        var again = new StreamPageLayout.MainButton("Go live", StreamPageLayout.MainAction.Fix, StreamChain.Fix.GoLiveAgain);
        var camera = new StreamPageLayout.MainButton("Find cameras", StreamPageLayout.MainAction.Fix, StreamChain.Fix.FindCameras);

        Assert.True(StreamPageLayout.MainHeld(true, again));
        Assert.False(StreamPageLayout.MainHeld(false, again));
        Assert.False(StreamPageLayout.MainHeld(true, camera));
        Assert.True(StreamPageLayout.MainHeld(true, new StreamPageLayout.MainButton("Go live", StreamPageLayout.MainAction.GoLive)));
        Assert.False(StreamPageLayout.MainHeld(true, new StreamPageLayout.MainButton("Stop", StreamPageLayout.MainAction.Stop)));

        var main = Between(Source("MainForm.StreamPage.cs"), "case StreamPageLayout.MainAction.Fix:", "case StreamPageLayout.MainAction.FixAll:");
        Assert.Contains("if (main.Fix == StreamChain.Fix.GoLiveAgain)", main);
        Assert.Contains("StreamRunMain(Flow.GoLiveAsync);", main);
    }

    [Fact]
    public void Hunt25_15_The_main_button_is_off_while_go_live_runs_and_on_again_after()
    {
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            Assert.Equal(StreamPageLayout.MainAction.GoLive, page.MainShown.Action);
            Assert.True(page.MainEnabled);

            page.MainRunning = true;
            Assert.False(page.MainEnabled);
            tick(TimeSpan.FromSeconds(1));
            Assert.False(page.MainEnabled);

            page.MainRunning = false;
            Assert.True(page.MainEnabled);
        }, Ready);
    }

    [Fact]
    public void Hunt25_15_While_live_the_main_button_stays_on_even_if_go_live_is_still_finishing()
    {
        OnPage((page, tick) =>
        {
            page.MainRunning = true;
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));
            Assert.Equal(StreamPageLayout.MainAction.BeRightBack, page.MainShown.Action);
            Assert.True(page.MainEnabled);
        }, LiveWithABlackCamera);
    }

    [Fact]
    public void Hunt25_15_The_main_buttons_go_live_and_fix_all_go_through_the_one_at_a_time_run()
    {
        var main = Between(Source("MainForm.StreamPage.cs"), "private void OnStreamMain(", "private static StreamPageLayout.Row RowOf(");

        Assert.Contains("if (StreamPageLayout.MainHeld(_streamMainRunning, main))", main);
        Assert.Contains("StreamRunMain(Flow.GoLiveAsync);", main);
        Assert.Contains("StreamRunMain(async ct => await Flow.FixWhatItCanAsync(ct), what: StreamPageLayout.LongRun.FixAll);", main);
        Assert.DoesNotContain("StreamRun(null, Flow.GoLiveAsync)", main);

        // And the run lets go whatever happens in the work.
        var run = Between(Source("MainForm.StreamPage.cs"), "private void StreamRunMain(", "private void OnStreamMain(");
        Assert.Contains("finally", run);
        Assert.Contains("_streamMainRunning = false;", run);
    }

    // ---------------------------------------------------------------- #18: the guide closes again

    [Fact]
    public void Hunt25_18_Change_the_setup_can_be_closed_again()
    {
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            Assert.Equal("Set up · all six done", GuideTitle(page));

            Press(page, "Change the setup");
            Assert.Equal("Set up streaming", GuideTitle(page));

            // Still open a while later: only the director or a problem while live closes it.
            tick(TimeSpan.FromSeconds(30));
            Assert.Equal("Set up streaming", GuideTitle(page));

            Press(page, "Close the setup");
            Assert.Equal("Set up · all six done", GuideTitle(page));
            Assert.Contains(All(page).OfType<Button>(), b => b.Text == "Change the setup");
        }, Ready);
    }

    [Fact]
    public void Hunt25_18_A_problem_while_live_brings_the_fix_guide_back_over_change_the_setup()
    {
        var black = false;
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            Press(page, "Change the setup");
            Assert.Equal("Set up streaming", GuideTitle(page));

            black = true;
            tick(TimeSpan.FromSeconds(1));
            tick(TimeSpan.FromSeconds(6));
            Assert.Equal(StreamPageLayout.MainAction.BeRightBack, page.MainShown.Action);
            Assert.StartsWith("The camera went black", GuideTitle(page));
        }, now => black ? LiveWithABlackCamera(now) : Ready(now));
    }

    [Fact]
    public void Hunt25_18_After_change_the_setup_a_clean_night_still_ends_on_the_stream_ended_line()
    {
        var live = false;
        var ended = string.Empty;
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            Press(page, "Change the setup");
            Assert.Equal("Set up streaming", GuideTitle(page));

            // Go live without closing the guide by hand: it folds by itself.
            live = true;
            tick(TimeSpan.FromSeconds(1));
            Assert.Equal("Set up · all six done", GuideTitle(page));

            // Stop: the night's summary shows.
            live = false;
            ended = "Ran 1:02:03";
            tick(TimeSpan.FromSeconds(1));
            Assert.Equal("Stream ended", GuideTitle(page));
        },
        now => live ? Ready(now) with { Obs = StreamChain.ObsState.Streaming, OpenPieceSinceUtc = now.AddMinutes(-1) } : Ready(now),
        () => Facts() with { EndedWords = ended });
    }

    [Theory]
    // Not live, before and now: open until Close the setup, whatever needs fixing.
    [InlineData(true, false, false, 0, true)]
    [InlineData(true, false, false, 2, true)]
    // Pressed while live with nothing wrong: open.
    [InlineData(true, true, true, 0, true)]
    // A problem while live: the fix guide.
    [InlineData(true, true, true, 1, false)]
    // Went live, or the stream ended: the night's guide.
    [InlineData(true, true, false, 0, false)]
    [InlineData(true, false, true, 0, false)]
    [InlineData(false, true, true, 1, false)]
    [InlineData(false, false, false, 0, false)]
    public void Hunt25_18_Changing_the_setup_ends_by_itself_when_the_night_needs_the_guide(bool changing, bool live, bool wasLive, int problems, bool still) =>
        Assert.Equal(still, StreamPageLayout.StillChanging(changing, live, wasLive, problems));

    [Fact]
    public void Hunt25_18_The_guides_button_says_what_it_will_do()
    {
        Assert.Equal("Change the setup", StreamPageLayout.ChangeButtonWords(changing: false));
        Assert.Equal("Close the setup", StreamPageLayout.ChangeButtonWords(changing: true));
    }

    // ---------------------------------------------------------------- #39: No to Stop writes no Stream ended line

    [Fact]
    public void Hunt25_39_The_stream_ended_line_waits_for_the_stream_to_end_and_uses_when_it_did()
    {
        var pressed = new DateTime(2026, 11, 29, 20, 40, 12, DateTimeKind.Utc);
        var ended = pressed.AddHours(2);

        // Stop pressed and answered No: still live, so nothing is written.
        Assert.Null(StreamPageLayout.EndedAfterStop(live: true, pieceEndedUtc: null, pressed));
        Assert.Null(StreamPageLayout.EndedAfterStop(live: true, pieceEndedUtc: null, ended.AddMinutes(-1)));

        // It ends later from OBS itself: the time it really ended, not the press.
        Assert.Equal(ended, StreamPageLayout.EndedAfterStop(live: false, pieceEndedUtc: ended, ended.AddSeconds(3)));

        // Nothing recorded for tonight (OBS streaming on its own): now.
        Assert.Equal(ended, StreamPageLayout.EndedAfterStop(live: false, pieceEndedUtc: null, ended));
    }

    [Fact]
    public void Hunt25_39_Stop_only_notes_the_press_and_the_page_writes_the_line_once_the_stream_has_ended()
    {
        var source = Source("MainForm.StreamPage.cs");
        var stop = Between(source, "case StreamPageLayout.MainAction.Stop:", "private static StreamPageLayout.Row RowOf(");

        Assert.DoesNotContain("EndedWords(", stop);
        Assert.Contains("_stopAsked = true;", stop);

        // Only a Stop that went ahead is noted: No (or race video off) shows nothing, ever.
        var asked = stop.IndexOf("if (await Flow.StopStreamAsync(ct))", StringComparison.Ordinal);
        Assert.True(asked >= 0, "Stop is only noted when StopStreamAsync says it went ahead.");
        Assert.True(stop.IndexOf("_stopAsked = true;", StringComparison.Ordinal) > asked);
        Assert.DoesNotContain("await Flow.StopStreamAsync(ct);", stop);

        var facts = Between(source, "private StreamPageControl.PageFacts StreamPageFacts()", "return new StreamPageControl.PageFacts");
        Assert.Contains("_stopAsked && StreamPageLayout.EndedAfterStop(", facts);
        Assert.Contains("StreamWiring.EndedWords(_stopAskedSince, endedUtc,", facts);
    }

    // ---------------------------------------------------------------- #4: the club's copy goes on the stream

    [Fact]
    public void Hunt25_4_A_preset_on_the_stream_swapped_for_its_copy_puts_the_copy_on_the_stream()
    {
        // Nothing saved is Race night (auto).
        Assert.Equal("copy1", StreamPageLayout.LookAfterSwap(string.Empty, OverlayLayouts.AutoId, "copy1"));
        Assert.Equal("copy1", StreamPageLayout.LookAfterSwap(null, OverlayLayouts.AutoId, "copy1"));
        Assert.Equal("copy1", StreamPageLayout.LookAfterSwap(OverlayLayouts.AutoId, OverlayLayouts.AutoId, "copy1"));

        // Undo takes the copy away: the preset it came from again.
        Assert.Equal(OverlayLayouts.AutoId, StreamPageLayout.LookAfterSwap("copy1", "copy1", OverlayLayouts.AutoId));

        // A look that isn't the one on the stream (Local Screens' Edit... on another): the stream stays.
        Assert.Null(StreamPageLayout.LookAfterSwap("ours", OverlayLayouts.AutoId, "copy1"));
        Assert.Null(StreamPageLayout.LookAfterSwap(string.Empty, "some-preset", "copy1"));
        Assert.Null(StreamPageLayout.LookAfterSwap("copy1", "copy1", "copy1"));
    }

    [Fact]
    public void Hunt25_4_The_stream_page_listens_to_the_studio_and_puts_the_swapped_look_on_the_stream()
    {
        var source = Source("MainForm.StreamPage.cs");
        Assert.Contains("_studio.LookSwapped = StudioSwappedLook;", Between(source, "private void OpenStudio(", "private void CloseStudio()"));

        var swapped = Between(source, "private bool StudioSwappedLook(", "private void CloseStudio()");
        Assert.Contains("StreamPageLayout.LookAfterSwap(_settings.StreamOverlayId, fromId, toId)", swapped);
        Assert.Contains("_settings.StreamOverlayId = now;", swapped);

        // True only when OBS was asked: otherwise the Studio still says to copy the new address.
        Assert.Contains("return PutLookOnTheStream();", swapped);
        Assert.Contains("private bool PutLookOnTheStream()", source);

        // A look deleted in the Studio while on the stream: OBS is pointed at Race night (auto) at once.
        var wire = Between(source, "private void WireStreamPage(", "private StreamPageControl.PageFacts StreamPageFacts()");
        Assert.DoesNotContain("StreamPost(() => FillLooks())", wire);
        Assert.Contains("if (FillLooks())", wire);
    }

    // ---------------------------------------------------------------- #5: the Studio's live picture in the page

    [Fact]
    public void Hunt25_5_Opening_the_studio_in_the_page_starts_its_live_picture()
    {
        var open = Between(Source("MainForm.StreamPage.cs"), "private void OpenStudio(", "private bool StudioSwappedLook(");
        var shown = open.IndexOf("page.ShowStudio(_studio.Body", StringComparison.Ordinal);
        var started = open.IndexOf("_studio.StartPicture();", StringComparison.Ordinal);

        Assert.True(shown >= 0, "OpenStudio no longer puts the Studio's page in the Stream page.");
        Assert.True(started > shown, "OpenStudio must start the Studio's live picture once its page is in the Stream page.");
    }

    // ---------------------------------------------------------------- #15: the other Go live buttons

    [Fact]
    public void Hunt25_15_The_small_go_live_and_the_youtube_lights_go_live_are_one_at_a_time_with_the_main_button()
    {
        var setup = Source("MainForm.StreamSetup.cs");
        Assert.Contains("StreamRunMain(Flow.GoLiveAsync, page.GoLiveButton)", setup);
        Assert.DoesNotContain("StreamRun(page.GoLiveButton, Flow.GoLiveAsync)", setup);

        var fix = Between(Source("MainForm.Stream.cs"), "private void OnStreamFix(", "case StreamChain.Fix.CheckLinkAgain:");
        Assert.Contains("StreamRunMain(Flow.GoLiveAsync);", fix);
        Assert.DoesNotContain("StreamRun(null, Flow.GoLiveAsync)", fix);

        // A button already running its own work is turned away before the hold is taken,
        // or the hold would never be let go (StreamRun runs nothing for a button that is off).
        var run = Between(Source("MainForm.StreamPage.cs"), "private void StreamRunMain(", "private void OnStreamMain(");
        var turnedAway = run.IndexOf("if (_streamMainRunning || button is { Enabled: false })", StringComparison.Ordinal);
        Assert.True(turnedAway >= 0 && turnedAway < run.IndexOf("_streamMainRunning = true;", StringComparison.Ordinal));
        Assert.Contains("StreamRun(button, async ct =>", run);
    }

    // ---------------------------------------------------------------- #15, open items: Set up OBS, Test the stream and the rest

    [Theory]
    [InlineData("GoLiveAgain", "GoLive")]
    [InlineData("SetUpObs", "SetUpObs")]
    [InlineData("LowerQuality", "LowerQuality")]
    [InlineData("UseClubStreamKey", "ClubStreamKey")]
    // Quick fixes, and the ones that only open something: never held.
    [InlineData("FindCameras", "None")]
    [InlineData("RestartCamera", "None")]
    [InlineData("StartObs", "None")]
    [InlineData("SignInToYouTube", "None")]
    [InlineData("StartWebServer", "None")]
    [InlineData("CheckLinkAgain", "None")]
    [InlineData("PasteLink", "None")]
    [InlineData("None", "None")]
    public void Hunt25_15_Open_A_fix_that_is_long_work_is_held_while_long_work_runs_and_a_quick_fix_never_is(string fixName, string longRun)
    {
        var fix = Enum.Parse<StreamChain.Fix>(fixName);
        var what = Enum.Parse<StreamPageLayout.LongRun>(longRun);
        var isLong = what != StreamPageLayout.LongRun.None;

        Assert.Equal(what, StreamPageLayout.LongRunFor(fix));
        Assert.Equal(isLong, StreamPageLayout.FixHeld(true, fix));
        Assert.False(StreamPageLayout.FixHeld(false, fix));

        // The main button showing that fix is held the same way.
        var main = new StreamPageLayout.MainButton("x", StreamPageLayout.MainAction.Fix, fix);
        Assert.Equal(isLong, StreamPageLayout.MainHeld(true, main));
        Assert.False(StreamPageLayout.MainHeld(false, main));
    }

    [Fact]
    public void Hunt25_15_Open_Every_long_run_holds_every_other_and_says_what_to_wait_for_in_plain_words()
    {
        var all = Enum.GetValues<StreamPageLayout.LongRun>().Where(r => r != StreamPageLayout.LongRun.None).ToList();

        foreach (var running in all)
        {
            foreach (var asked in all)
            {
                Assert.True(StreamPageLayout.LongRunHeld(running, asked), $"{asked} on top of {running}");
            }

            Assert.False(StreamPageLayout.LongRunHeld(StreamPageLayout.LongRun.None, running));

            var words = StreamPageLayout.WaitWords(running);
            Assert.StartsWith("Wait for ", words);
            Assert.EndsWith(".", words);
            Assert.DoesNotContain(running.ToString(), words);
        }

        Assert.Equal("Wait for Go live to finish.", StreamPageLayout.WaitWords(StreamPageLayout.LongRun.GoLive));
        Assert.Equal("Wait for Set up OBS to finish.", StreamPageLayout.WaitWords(StreamPageLayout.LongRun.SetUpObs));
        Assert.Equal("Wait for Test the stream to finish.", StreamPageLayout.WaitWords(StreamPageLayout.LongRun.TestTheStream));
        Assert.Equal(string.Empty, StreamPageLayout.WaitWords(StreamPageLayout.LongRun.None));

        // Stop and Be right back are not long runs at all: nothing here can hold them.
        Assert.DoesNotContain(all, r => r.ToString().Contains("Stop") || r.ToString().Contains("BeRightBack"));
        Assert.False(StreamPageLayout.MainHeld(true, new StreamPageLayout.MainButton("Stop", StreamPageLayout.MainAction.Stop)));
        Assert.False(StreamPageLayout.MainHeld(true, new StreamPageLayout.MainButton("Be right back", StreamPageLayout.MainAction.BeRightBack)));
    }

    [Fact]
    public void Hunt25_15_Open_Test_the_stream_and_the_small_go_live_are_off_while_long_work_runs_and_stop_never_is()
    {
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            Assert.True(page.LongButtonsEnabled);

            page.MainRunning = true;
            Assert.False(page.TestButton.Enabled);
            Assert.False(page.GoLiveButton.Enabled);
            tick(TimeSpan.FromSeconds(1));
            Assert.False(page.LongButtonsEnabled);
            Assert.True(page.StopButton.Enabled);
            Assert.True(page.BeRightBackButton.Enabled);

            page.MainRunning = false;
            Assert.True(page.TestButton.Enabled);
            Assert.True(page.GoLiveButton.Enabled);
        }, Ready);
    }

    [Fact]
    public void Hunt25_15_Open_Set_up_obs_test_the_stream_and_the_long_fixes_go_through_the_one_at_a_time_run()
    {
        var setup = Source("MainForm.StreamSetup.cs");

        Assert.Contains("StreamRunMain(Flow.TestTheStreamAsync, page.TestButton, StreamPageLayout.LongRun.TestTheStream)", setup);
        Assert.DoesNotContain("StreamRun(page.TestButton", setup);

        // Set up OBS: its own button and the row's fix.
        Assert.Equal(2, Count(setup, "StreamRunMain(SetUpObsStartingItFirstAsync, _btnSetUpObs, StreamPageLayout.LongRun.SetUpObs)"));
        Assert.DoesNotContain("StreamRun(_btnSetUpObs", setup);

        // The club's stream key: its own button and the row's fix.
        Assert.Equal(2, Count(setup, "StreamRunMain(Flow.UseClubStreamKeyAsync, _btnClubKey, StreamPageLayout.LongRun.ClubStreamKey)"));
        Assert.DoesNotContain("StreamRun(_btnClubKey", setup);

        // Lower the quality runs Set up OBS; Measure shares the line with Go live's measurement.
        Assert.Contains("StreamRunMain(LowerQualityAsync, what: StreamPageLayout.LongRun.LowerQuality)", setup);
        Assert.DoesNotContain("StreamRun(null, LowerQualityAsync)", setup);
        Assert.Contains("measure, StreamPageLayout.LongRun.MeasureUpload)", setup);
        Assert.DoesNotContain("StreamRun(measure", setup);

        // Stop is never held: both ways to it stay on the plain run.
        // Bug hunt 29 #P4: the small Stop goes through StreamStop, the main button's Stop (this pinned it skipping that).
        Assert.Contains("page.StopButton.Click += (_, _) => StreamStop(page.StopButton);", setup);
        var stop = Between(Source("MainForm.StreamPage.cs"), "case StreamPageLayout.MainAction.Stop:", "private static StreamPageLayout.Row RowOf(");
        Assert.Contains("StreamRun(button, async ct => await _streamStopHold.RunAsync(", stop);
        Assert.DoesNotContain("StreamRunMain(", stop);
        Assert.DoesNotContain("StreamRunMain(", Between(Source("MainForm.StreamPage.cs"), "private void OnSceneRequested(", "obs.SwitchTo("));
    }

    [Fact]
    public void Hunt25_15_Open_The_hold_is_let_go_whatever_happens_and_a_press_turned_away_starts_nothing()
    {
        var run = Between(Source("MainForm.StreamPage.cs"), "private void StreamRunMain(", "private void OnStreamMain(");
        var turnedAway = run.IndexOf("if (_streamMainRunning || button is { Enabled: false })", StringComparison.Ordinal);
        var taken = run.IndexOf("_streamMainRunning = true;", StringComparison.Ordinal);
        var started = run.IndexOf("StreamRun(button, async ct =>", StringComparison.Ordinal);
        var tried = run.IndexOf("try", started, StringComparison.Ordinal);
        var work = run.IndexOf("await work(ct);", StringComparison.Ordinal);
        var last = run.IndexOf("finally", StringComparison.Ordinal);

        // Turned away (and told what to wait for) before anything is taken or started.
        Assert.True(turnedAway >= 0 && turnedAway < taken && taken < started);
        Assert.Contains("StreamSayWait(what);", run[turnedAway..taken]);
        Assert.Contains("return;", run[turnedAway..taken]);

        // The other buttons go off inside the try, after StreamRun has turned the pressed one off:
        // turned off before it, StreamRun would run nothing and the hold would stick.
        var othersOff = run.IndexOf("other.Enabled = false;", StringComparison.Ordinal);
        var pageHeld = run.IndexOf("page.MainRunning = true;", StringComparison.Ordinal);
        Assert.True(started < tried && tried < othersOff && othersOff < work && work < last);
        Assert.True(tried < pageHeld && pageHeld < work);
        Assert.DoesNotContain("page.MainRunning = true", run[..started]);

        // And everything is let go in the finally.
        var after = run[last..];
        Assert.Contains("_streamMainRunning = false;", after);
        Assert.Contains("_streamLongRun = StreamPageLayout.LongRun.None;", after);
        Assert.Contains("other.Enabled = true;", after);
        Assert.Contains("shown.MainRunning = false;", after);
        Assert.Contains("StreamWaitOver();", after);

        // A row's fix that is turned away is not written down as a fix tried.
        var asked = Between(Source("MainForm.Stream.cs"), "page.FixRequested += fix =>", "_streamPage = page;");
        var held = asked.IndexOf("if (!StreamPageLayout.FixHeld(_streamMainRunning, fix))", StringComparison.Ordinal);
        Assert.True(held >= 0 && held < asked.IndexOf("page.Problems.Fixing(", StringComparison.Ordinal));
        Assert.Contains("OnStreamFix(fix);", asked);
    }

    private static int Count(string source, string text)
    {
        var count = 0;

        for (var at = source.IndexOf(text, StringComparison.Ordinal); at >= 0; at = source.IndexOf(text, at + text.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    // ---------------------------------------------------------------- #19: the Sound light and who is listening

    private static StreamChain.Status Sound(StreamChain.Input i) => StreamChain.For(i).Single(s => s.Link == StreamChain.LinkId.Sound);

    [Fact]
    public void Hunt25_19_Obs_streaming_with_nothing_taking_heatcallers_sound_is_amber_not_green()
    {
        var now = new DateTime(2026, 11, 29, 20, 0, 0, DateTimeKind.Utc);
        var streaming = Ready(now) with { Obs = StreamChain.ObsState.Streaming, OpenPieceSinceUtc = now.AddMinutes(-10) };

        // OBS is listening, or it isn't known: green, as before.
        Assert.Equal(StreamChain.Light.Green, Sound(streaming with { SoundListeners = 1 }).Light);
        Assert.Equal(StreamChain.Light.Green, Sound(streaming).Light);

        // Nothing is taking it while OBS streams: amber, in plain words, and no button
        // (Set up OBS is refused while OBS streams).
        var untaken = Sound(streaming with { SoundListeners = 0 });
        Assert.Equal(StreamChain.Light.Amber, untaken.Light);
        Assert.Equal(StreamChain.NobodyTakingSoundWords, untaken.Words);
        Assert.StartsWith("OBS isn't taking HeatCaller's sound", untaken.Words);
        Assert.Equal(StreamChain.Fix.None, untaken.Fix);

        // Not streaming yet, or the stream sound off: not this light's business.
        Assert.Equal(StreamChain.Light.Green, Sound(Ready(now) with { SoundListeners = 0 }).Light);
        Assert.Equal(StreamChain.Light.Off, Sound(streaming with { StreamMixOn = false, SoundListeners = 0 }).Light);

        // The louder problems still come first.
        Assert.Equal(StreamChain.Light.Red, Sound(streaming with { SoundListeners = 0, Racing = true, SilentSeconds = 40 }).Light);
        Assert.Contains("whole sound", Sound(streaming with { SoundListeners = 0, ObsTakesDesktopAudio = true }).Words);
    }

    [Fact]
    public void Hunt25_19_A_short_gap_while_obs_asks_again_is_not_said()
    {
        var now = new DateTime(2026, 11, 29, 20, 0, 0, DateTimeKind.Utc);

        // The stream sound isn't running: not known.
        Assert.Null(StreamChain.SoundListenersToSay(mixRunning: false, 0, now.AddMinutes(-5), now));

        // Somebody is listening.
        Assert.Equal(2, StreamChain.SoundListenersToSay(true, 2, null, now));

        // Nobody, but only just (or not yet noted): not known, so the light stays as it was.
        Assert.Null(StreamChain.SoundListenersToSay(true, 0, null, now));
        Assert.Null(StreamChain.SoundListenersToSay(true, 0, now.AddSeconds(-5), now));

        // Nobody for long enough: said.
        Assert.Equal(0, StreamChain.SoundListenersToSay(true, 0, now - StreamChain.SoundUntakenGrace, now));
    }

    [Fact]
    public void Hunt25_19_The_page_tells_the_light_who_is_listening_and_the_minutes_look_moves_the_sound_source()
    {
        var stream = Source("MainForm.Stream.cs");
        Assert.Contains("SoundListeners = SoundListenersNow(now),", Between(stream, "private StreamChain.Input StreamInput()", "internal static (string Words, StreamChain.Light Light) StreamBarWords("));
        Assert.Contains("StreamChain.SoundListenersToSay(", stream);

        var setup = Source("MainForm.StreamSetup.cs");
        Assert.Contains("NoteSoundListeners(status.Connected && status.Streaming, now);", Between(setup, "private void StreamSetupTick()", "private void ShowStreamCardWords("));

        // The first half of #19: the once-a-minute look moves OBS's sound source after the overlay and the card.
        var look = Between(setup, "private async Task LookAtObsAsync(", "private async Task UpdateCameraPreviewAsync(");
        var sources = look.IndexOf("StreamWiring.FollowedSources(look,", StringComparison.Ordinal);
        var sound = look.IndexOf("await StreamWiring.FollowSoundAsync(obs, look, OverlayBase(obs.ObsIsThisPc), token)", StringComparison.Ordinal);
        Assert.True(sources >= 0 && sound > sources, "LookAtObsAsync moves the sound source after the overlay and the card.");
    }

    // ---------------------------------------------------------------- reading the source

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

    private static string Between(string source, string from, string until)
    {
        var start = source.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"\"{from}\" is not in the file any more - this test needs its name updated.");

        var end = source.IndexOf(until, start + from.Length, StringComparison.Ordinal);
        Assert.True(end >= 0, $"\"{until}\" is not in the file any more - this test needs its name updated.");

        return source[start..end];
    }
}
