using System.Reflection;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 27 (30 Nov 2026): the stream strip and the Stream page.
/// L7: a dismiss survives a visit to the Stream page. L8: a dismissed
/// problem whose words carry a number that ticks stays dismissed, with no
/// second taskbar flash. L9: one press of "Hide each part" folds the rows
/// after a light click opened one. L10: the fix guide holds back the Sound,
/// Upload and Graphics buttons only while OBS itself can't be reached or
/// isn't set up.
/// </summary>
public sealed class BugHunt27_StripAndPageTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly DateTime Now = new(2026, 11, 30, 20, 40, 0, DateTimeKind.Utc);

    /// <summary>Live with every light green.</summary>
    private static StreamChain.Input Live => new()
    {
        NowUtc = Now,
        VideoOn = true,
        Obs = StreamChain.ObsState.Streaming,
        ObsHost = "localhost",
        ObsOnThisPc = true,
        ObsRunningHere = true,
        ObsInstalledHere = true,
        ObsVersion = "33.0.3",
        ObsSetUp = true,
        CameraName = "Elgato Facecam 4K",
        Picture = StreamChain.Picture.Moving,
        WebServerRunning = true,
        StreamMixOn = true,
        SignedInToYouTube = true,
        PublishingOn = true,
        BitrateKbps = 9000,
        LinkCheck = StreamChain.VideoCheck.Playable,
        OpenPieceSinceUtc = Now.AddMinutes(-20),
        OpenPieceVideoId = "z1VDKrXxHw8",
        RelayLiveVideo = "z1VDKrXxHw8",
        RelayAskedUtc = Now.AddSeconds(-20),
        BroadcastState = "live",
        StreamHealth = "good",
    };

    private static StreamChain.Input Silent(double seconds) => Live with { Racing = true, SilentSeconds = seconds };

    private static StreamChain.Status Made(StreamChain.LinkId link, StreamChain.Light light, string words) => new(link, link.ToString(), light, words);

    private static IReadOnlyList<StreamChain.Status> Lights(params StreamChain.Status[] wrong) =>
        Enum.GetValues<StreamChain.LinkId>()
            .Select(l => wrong.FirstOrDefault(w => w.Link == l) ?? Made(l, StreamChain.Light.Green, "fine"))
            .ToList();

    /// <summary>The window's strip, ticked as MainForm.UpdateStreamAlert ticks it, counting taskbar flashes.</summary>
    private sealed class Strip
    {
        public StreamAlert.Alert? Shown;
        public StreamAlert.Alert? Dismissed;
        public int Flashes;

        public void Tick(IReadOnlyList<StreamChain.Status> chain, bool onStreamPage = false, bool live = true, bool videoOn = true)
        {
            var tick = StreamAlert.Next(chain, videoOn, live, wentLiveThisRun: true, onStreamPage, null, Shown, Dismissed);
            Dismissed = tick.Dismissed;
            Flashes += tick.Flash ? 1 : 0;
            Shown = tick.Shows;
        }

        // What the Dismiss button does.
        public void Dismiss()
        {
            Dismissed = Shown;
            Shown = null;
        }
    }

    // ---------------------------------------------------------------- L7: a visit to the Stream page

    [Fact]
    public void L7_A_dismiss_survives_a_visit_to_the_Stream_page()
    {
        var black = Lights(Made(StreamChain.LinkId.CameraAndObs, StreamChain.Light.Red, "The camera picture is black."));
        var strip = new Strip();
        strip.Tick(black);
        Assert.NotNull(strip.Shown);
        Assert.Equal(1, strip.Flashes);
        strip.Dismiss();

        // The director opens Stream to look...
        strip.Tick(black, onStreamPage: true);
        strip.Tick(black, onStreamPage: true);
        Assert.Null(strip.Shown);
        Assert.NotNull(strip.Dismissed);

        // ...and comes back: still dismissed, no second flash.
        strip.Tick(black);
        Assert.Null(strip.Shown);
        Assert.Equal(1, strip.Flashes);
    }

    [Fact]
    public void L7_The_Stream_page_alone_never_shows_the_strip_but_keeps_an_undismissed_one_ready()
    {
        var black = Lights(Made(StreamChain.LinkId.CameraAndObs, StreamChain.Light.Red, "The camera picture is black."));
        var strip = new Strip();
        strip.Tick(black, onStreamPage: true);
        Assert.Null(strip.Shown);
        strip.Tick(black);
        Assert.NotNull(strip.Shown);
    }

    [Fact]
    public void L7_A_dismiss_ends_when_the_light_clears_and_the_problem_back_shows_again()
    {
        var black = Lights(Made(StreamChain.LinkId.CameraAndObs, StreamChain.Light.Red, "The camera picture is black."));
        var strip = new Strip();
        strip.Tick(black);
        strip.Dismiss();

        // Fixed while on the Stream page: that ends it too.
        strip.Tick(Lights(), onStreamPage: true);
        Assert.Null(strip.Dismissed);

        strip.Tick(black);
        Assert.NotNull(strip.Shown);
        Assert.Equal(2, strip.Flashes);
    }

    [Fact]
    public void L7_A_dismissed_amber_ends_once_the_stream_is_no_longer_live_and_a_red_stays()
    {
        var amber = Lights(Made(StreamChain.LinkId.HeatCaller, StreamChain.Light.Amber, "Posts are slow."));
        var strip = new Strip();
        strip.Tick(amber);
        strip.Dismiss();
        strip.Tick(amber, live: false);
        Assert.Null(strip.Dismissed);

        // A red still shows after the stream stops, so its dismiss stays: a Dismiss pressed then holds.
        var red = Lights(Made(StreamChain.LinkId.CameraAndObs, StreamChain.Light.Red, "The camera isn't plugged in."));
        strip.Tick(red, live: false);
        Assert.NotNull(strip.Shown);
        strip.Dismiss();
        strip.Tick(red, live: false);
        Assert.Null(strip.Shown);
        Assert.NotNull(strip.Dismissed);
    }

    [Fact]
    public void L7_Race_video_off_ends_a_dismiss()
    {
        var black = Lights(Made(StreamChain.LinkId.CameraAndObs, StreamChain.Light.Red, "The camera picture is black."));
        var strip = new Strip();
        strip.Tick(black);
        strip.Dismiss();
        strip.Tick(black, videoOn: false);
        Assert.Null(strip.Dismissed);
    }

    [Fact]
    public void L7_A_worse_problem_elsewhere_coming_and_going_does_not_end_the_dismiss()
    {
        var sound = Made(StreamChain.LinkId.Sound, StreamChain.Light.Amber, "Nothing is taking the stream sound.");
        var strip = new Strip();
        strip.Tick(Lights(sound));
        strip.Dismiss();

        // A red on another link takes the strip for a moment, then clears.
        var upload = Made(StreamChain.LinkId.ObsToYouTube, StreamChain.Light.Red, "OBS lost YouTube.");
        strip.Tick(Lights(sound, upload));
        Assert.Contains("OBS lost YouTube", strip.Shown!.Words);
        strip.Tick(Lights(sound));

        // The dismissed Sound warning does not come back.
        Assert.Null(strip.Shown);
        Assert.NotNull(strip.Dismissed);
    }

    [Fact]
    public void L7_The_window_hides_the_strip_for_the_Stream_page_only_after_keeping_the_dismiss()
    {
        var window = File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", "MainForm.StreamAlert.cs"));
        Assert.Contains("var tick = StreamAlert.Next(chain, true, live, _streamWentLiveThisRun, pageStream.Visible, _streamAlertSeen, _streamAlertShown, _streamAlertDismissed);", window);
        Assert.Contains("_streamAlertDismissed = tick.Dismissed;", window);
        Assert.DoesNotContain("StreamAlert.Showing(", window);
    }

    // ---------------------------------------------------------------- L8: numbers that tick

    [Fact]
    public void L8_No_sound_for_N_seconds_stays_dismissed_while_N_counts_and_never_flashes_again()
    {
        var first = StreamChain.For(Silent(31));
        Assert.Equal(StreamChain.Light.Red, first.Single(s => s.Link == StreamChain.LinkId.Sound).Light);

        var strip = new Strip();
        strip.Tick(first);
        Assert.Contains("no sound for 31 seconds", strip.Shown!.Words);
        Assert.Equal(1, strip.Flashes);
        strip.Dismiss();

        for (var s = 32; s < 120; s++)
        {
            strip.Tick(StreamChain.For(Silent(s)));
            Assert.Null(strip.Shown);
        }

        Assert.Equal(1, strip.Flashes);
        Assert.NotNull(strip.Dismissed);
    }

    [Fact]
    public void L8_Posts_taking_N_seconds_stays_dismissed_while_N_changes()
    {
        var strip = new Strip();
        strip.Tick(StreamChain.For(Live with { RelayPostSeconds = 3 }));
        Assert.Equal(StreamChain.LinkId.HeatCaller, strip.Shown!.Link);
        strip.Dismiss();

        strip.Tick(StreamChain.For(Live with { RelayPostSeconds = 4 }));
        strip.Tick(StreamChain.For(Live with { RelayPostSeconds = 12 }));
        Assert.Null(strip.Shown);
    }

    [Fact]
    public void L8_Skipped_frames_going_from_2_to_2_point_5_percent_is_the_same_problem()
    {
        var two = StreamChain.For(Live with { SkippedFramesPercent = 2 });
        var camera = two.Single(s => s.Link == StreamChain.LinkId.CameraAndObs);
        Assert.Equal(StreamChain.Light.Amber, camera.Light);
        Assert.Contains("%", camera.Words);

        var strip = new Strip();
        strip.Tick(two);
        Assert.NotNull(strip.Shown);
        strip.Dismiss();

        strip.Tick(StreamChain.For(Live with { SkippedFramesPercent = 2.5 }));
        strip.Tick(StreamChain.For(Live with { SkippedFramesPercent = 13.1 }));
        Assert.Null(strip.Shown);
    }

    [Fact]
    public void L8_A_different_problem_on_the_same_link_still_shows()
    {
        var black = Made(StreamChain.LinkId.CameraAndObs, StreamChain.Light.Red, "The camera picture is black.");
        var frozen = Made(StreamChain.LinkId.CameraAndObs, StreamChain.Light.Red, "The camera picture has frozen.");
        var strip = new Strip();
        strip.Tick(Lights(black));
        strip.Dismiss();

        strip.Tick(Lights(frozen));
        Assert.Contains("frozen", strip.Shown!.Words);
        Assert.Null(strip.Dismissed);
    }

    [Fact]
    public void L8_The_same_words_on_another_link_are_another_problem()
    {
        var dismissed = new StreamAlert.Alert(StreamChain.Light.Red, "Stream · Sound: Gone.", StreamChain.LinkId.Sound);
        Assert.False(StreamAlert.SameProblem(new StreamChain.Status(StreamChain.LinkId.Phones, "Sound", StreamChain.Light.Red, "Gone."), dismissed));
        Assert.True(StreamAlert.SameProblem(new StreamChain.Status(StreamChain.LinkId.Sound, "Sound", StreamChain.Light.Red, "Gone."), dismissed));
    }

    [Theory]
    [InlineData("no sound for 31 seconds", "no sound for 32 seconds")]
    [InlineData("skipped 2% of frames", "skipped 2.5% of frames")]
    [InlineData("Sending 3,000 kbps", "Sending 900 kbps")]
    [InlineData("gave up at 8:15 pm", "gave up at 10:02 pm")]
    public void L8_Numbers_are_taken_out_whole(string one, string other) =>
        Assert.Equal(StreamAlert.WithoutNumbers(one), StreamAlert.WithoutNumbers(other));

    [Fact]
    public void L8_The_strip_itself_still_says_the_number()
    {
        var strip = new Strip();
        strip.Tick(StreamChain.For(Silent(31)));
        strip.Tick(StreamChain.For(Silent(32)));
        Assert.Contains("32 seconds", strip.Shown!.Words);
    }

    // ---------------------------------------------------------------- L9: Hide each part

    private static StreamPageControl.PageFacts Facts() => new()
    {
        Graphics = new StreamPageLayout.GraphicsFacts(true, true, "Race night (auto)", true, 9, 16),
        SavedSteps = StreamPageLayout.AllSteps.Select(s => s.ToString()).ToList(),
        YouTubeChosen = true,
        Tested = true,
    };

    private static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(x => All(x).Prepend(x));

    private static Button EachPart(StreamPageControl page) => (Button)typeof(StreamPageControl).GetField("_eachPart", Private)!.GetValue(page)!;

    private static bool RowsVisible(StreamPageControl page) => (bool)typeof(StreamPageControl).GetField("_rowsVisible", Private)!.GetValue(page)!;

    // Pressed through Click itself: PerformClick does nothing on a button that isn't on screen.
    private static void Press(Button b) => typeof(Control).GetMethod("OnClick", Private)!.Invoke(b, [EventArgs.Empty]);

    private static void OnPage(Action<StreamPageControl, Action> act)
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                var now = DateTime.UtcNow.AddMinutes(5);
                using var page = new StreamPageControl();
                page.InputSource = () => Live with
                {
                    NowUtc = now,
                    OpenPieceSinceUtc = now.AddMinutes(-20),
                    RelayAskedUtc = now.AddSeconds(-20),
                };
                page.FactsSource = Facts;

                foreach (var row in StreamPageLayout.AllRows)
                {
                    page.HostRow(row, new Label { Text = row.ToString() });
                }

                page.HostGraphics(new Label());
                page.HostCamera(new Panel(), new Label());
                page.Finish();

                act(page, () =>
                {
                    now += TimeSpan.FromSeconds(1);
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
    public void L9_After_a_light_click_one_press_of_Hide_each_part_folds_the_rows()
    {
        OnPage((page, tick) =>
        {
            tick();

            // Live with nothing wrong: folded into the lights.
            Assert.False(RowsVisible(page));
            Assert.Equal("Show each part", EachPart(page).Text);

            // The Camera light is clicked: its row opens, and the button says Hide.
            page.OpenRowForLink(StreamChain.LinkId.CameraAndObs);
            Assert.Equal(StreamPageLayout.Row.CameraAndObs, page.OpenRow);
            Assert.True(RowsVisible(page));
            Assert.Equal("Hide each part", EachPart(page).Text);

            // One press folds them.
            Press(EachPart(page));
            Assert.Null(page.OpenRow);
            Assert.False(RowsVisible(page));
            Assert.Equal("Show each part", EachPart(page).Text);
            tick();
            Assert.False(RowsVisible(page));
        });
    }

    [Fact]
    public void L9_Show_then_a_light_click_then_one_press_of_Hide_folds_the_rows()
    {
        OnPage((page, tick) =>
        {
            tick();
            Press(EachPart(page));
            Assert.True(RowsVisible(page));
            Assert.Equal("Hide each part", EachPart(page).Text);

            page.OpenRowForLink(StreamChain.LinkId.Sound);
            Assert.Equal("Hide each part", EachPart(page).Text);

            Press(EachPart(page));
            Assert.Null(page.OpenRow);
            Assert.False(RowsVisible(page));
            Assert.Equal("Show each part", EachPart(page).Text);

            // And Show again shows them, in one press.
            Press(EachPart(page));
            Assert.True(RowsVisible(page));
            Assert.Equal("Hide each part", EachPart(page).Text);
        });
    }

    // ---------------------------------------------------------------- L10: what waits for OBS

    private static StreamChain.Input NotLive => Live with
    {
        Obs = StreamChain.ObsState.Connected,
        OpenPieceSinceUtc = null,
        BitrateKbps = 0,
        RelayLiveVideo = null,
        OpenPieceVideoId = string.Empty,
        RelayAskedUtc = null,
        BroadcastState = string.Empty,
        StreamHealth = string.Empty,
    };

    private static IReadOnlyList<StreamPageLayout.FixStep> Steps(StreamChain.Input i) =>
        StreamPageLayout.FixSteps(
            StreamPageLayout.Rows(StreamChain.For(i), new StreamPageLayout.GraphicsFacts(true, true, "Race night (auto)", true, 9, 16)),
            _ => true,
            StreamPageLayout.ObsItselfWrong(i));

    [Fact]
    public void L10_A_black_camera_does_not_hold_back_Turn_on_Stream_sound()
    {
        // The lens cap on, and Stream sound off.
        var i = NotLive with { Picture = StreamChain.Picture.Black, StreamMixOn = false, StreamSoundTicked = false, NoSoundOnStream = true };
        var steps = Steps(i);

        Assert.Contains(steps, s => s.Row == StreamPageLayout.Row.CameraAndObs);
        var sound = steps.Single(s => s.Row == StreamPageLayout.Row.Sound);
        Assert.Equal(StreamChain.Fix.TurnOnStreamSound, sound.Fix);
        Assert.Null(sound.WaitsFor);
    }

    [Fact]
    public void L10_OBS_not_set_up_still_holds_back_the_steps_that_need_it()
    {
        var i = NotLive with { ObsSetUp = false, StreamMixOn = false, StreamSoundTicked = false, NoSoundOnStream = true };
        var sound = Steps(i).Single(s => s.Row == StreamPageLayout.Row.Sound);
        Assert.Equal(StreamPageLayout.Row.CameraAndObs, sound.WaitsFor);
    }

    [Theory]
    [InlineData(StreamChain.ObsState.Off, true, true)]
    [InlineData(StreamChain.ObsState.Connecting, true, true)]
    [InlineData(StreamChain.ObsState.NotAnswering, true, true)]
    [InlineData(StreamChain.ObsState.PasswordRefused, true, true)]
    [InlineData(StreamChain.ObsState.Refused, true, true)]
    [InlineData(StreamChain.ObsState.NoRoute, true, true)]
    [InlineData(StreamChain.ObsState.TooOld, true, true)]
    [InlineData(StreamChain.ObsState.Connected, false, true)]
    [InlineData(StreamChain.ObsState.Streaming, false, true)]
    [InlineData(StreamChain.ObsState.Connected, true, false)]
    [InlineData(StreamChain.ObsState.Streaming, true, false)]
    public void L10_OBS_itself_is_wrong_only_when_it_cant_be_reached_or_isnt_set_up(StreamChain.ObsState obs, bool setUp, bool wrong) =>
        Assert.Equal(wrong, StreamPageLayout.ObsItselfWrong(NotLive with { Obs = obs, ObsSetUp = setUp }));

    [Fact]
    public void L10_A_camera_row_with_OBS_fine_holds_nothing_back()
    {
        IReadOnlyList<StreamPageLayout.RowLook> rows =
        [
            new(StreamPageLayout.Row.CameraAndObs, "Camera and OBS", StreamChain.Light.Red, "black", StreamChain.Fix.RestartCamera),
            new(StreamPageLayout.Row.Sound, "Sound", StreamChain.Light.Amber, "off", StreamChain.Fix.TurnOnStreamSound),
            new(StreamPageLayout.Row.Upload, "Upload", StreamChain.Light.Amber, "slow", StreamChain.Fix.LowerQuality),
            new(StreamPageLayout.Row.Graphics, "Graphics", StreamChain.Light.Amber, "none", StreamChain.Fix.None),
        ];

        Assert.All(StreamPageLayout.FixSteps(rows, _ => true, obsItselfWrong: false), s => Assert.Null(s.WaitsFor));
        Assert.All(StreamPageLayout.FixSteps(rows, _ => true, obsItselfWrong: true).Where(s => s.Row != StreamPageLayout.Row.CameraAndObs),
            s => Assert.Equal(StreamPageLayout.Row.CameraAndObs, s.WaitsFor));
    }

    [Fact]
    public void L10_The_page_tells_the_guide_whether_OBS_itself_is_wrong()
    {
        var page = File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", "StreamPageControl.cs"));
        Assert.Contains("StreamPageLayout.ObsItselfWrong(input));", page);
    }

    private static string RepoRoot
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "check.cmd")))
                {
                    return dir.FullName;
                }
            }

            throw new InvalidOperationException("Couldn't find the repo root");
        }
    }
}
