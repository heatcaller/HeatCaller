using System.Reflection;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 26 (30 Nov 2026): the Stream page and its lights. A row opened
/// from outside for Paste the link, and handed back (#5); "Viewers see it"
/// counting a black or frozen picture only while racing (#8); a hidden live
/// piece not read as "within a minute", and "checked N s ago" not drawing
/// the page again every second (#31); no Set up OBS offered while OBS
/// streams (#33); the Sound light's fix with Stream sound off (#3); "Fixed"
/// only for a real fix (#34); and Show what viewers see keeping its own
/// "open" (#35).
/// </summary>
public sealed class BugHunt26_StreamPageTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly DateTime Now = new(2026, 11, 30, 20, 0, 0, DateTimeKind.Utc);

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

    /// <summary>Live and every light green: OBS streaming, the link in, phones showing it.</summary>
    private static StreamChain.Input Live(DateTime now, DateTime since) => Ready(now) with
    {
        Obs = StreamChain.ObsState.Streaming,
        OpenPieceSinceUtc = since,
        BitrateKbps = 3000,
        RelayAskedUtc = now.AddSeconds(-20),
        RelayLiveVideo = "abc",
        OpenPieceVideoId = "abc",
        LinkCheck = StreamChain.VideoCheck.Playable,
        BroadcastState = "live",
        StreamHealth = "good",
    };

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
            .Invoke(All(page).OfType<Button>().First(b => b.AccessibleName == name || b.Text == name), [EventArgs.Empty]);

    private static StreamChain.Status Link(StreamChain.Input i, StreamChain.LinkId id) =>
        StreamChain.For(i).Single(s => s.Link == id);

    /// <summary>The page on a window thread, with made-up facts; the second argument moves the clock and draws.</summary>
    private static void OnPage(Action<StreamPageControl, Action<TimeSpan>> act, Func<DateTime, StreamChain.Input> input)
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
                page.FactsSource = Facts;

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

    // ---------------------------------------------------------------- #5: a row opened from outside

    [Fact]
    public void Hunt26_5_A_row_opened_from_outside_opens_and_is_handed_back_when_no_longer_needed()
    {
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            Assert.Null(page.OpenRow);

            // Paste the link opens Drivers' phones, where the link boxes are.
            page.OpenRowFromOutside(StreamPageLayout.Row.Phones);
            Assert.Equal(StreamPageLayout.Row.Phones, page.OpenRow);
            Assert.Equal(StreamPageLayout.Row.Phones, page.RowOpenedFromOutside);

            // It stays while it is needed...
            var needed = true;
            page.HoldOutsideRowWhile(() => needed);
            tick(TimeSpan.FromSeconds(1));
            Assert.Equal(StreamPageLayout.Row.Phones, page.OpenRow);

            // ...and closes again by itself once it isn't.
            needed = false;
            tick(TimeSpan.FromSeconds(1));
            Assert.Null(page.OpenRow);
            Assert.Null(page.RowOpenedFromOutside);
        }, Ready);
    }

    [Fact]
    public void Hunt26_5_A_row_the_person_opened_by_hand_comes_back_after_the_borrowed_one()
    {
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            Press(page, "Open Camera and OBS");
            Assert.Equal(StreamPageLayout.Row.CameraAndObs, page.OpenRow);

            page.OpenRowFromOutside(StreamPageLayout.Row.Phones);
            Assert.Equal(StreamPageLayout.Row.Phones, page.OpenRow);
            page.HoldOutsideRowWhile(() => false);
            tick(TimeSpan.FromSeconds(1));

            // Their row again, and still theirs a tick later.
            Assert.Equal(StreamPageLayout.Row.CameraAndObs, page.OpenRow);
            tick(TimeSpan.FromSeconds(1));
            Assert.Equal(StreamPageLayout.Row.CameraAndObs, page.OpenRow);
        }, Ready);
    }

    [Fact]
    public void Hunt26_5_A_row_the_person_opens_while_one_is_borrowed_is_theirs()
    {
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            page.OpenRowFromOutside(StreamPageLayout.Row.Phones);
            page.HoldOutsideRowWhile(() => false);

            Press(page, "Open YouTube");
            Assert.Equal(StreamPageLayout.Row.YouTube, page.OpenRow);
            Assert.Null(page.RowOpenedFromOutside);

            tick(TimeSpan.FromSeconds(1));
            Assert.Equal(StreamPageLayout.Row.YouTube, page.OpenRow);
        }, Ready);
    }

    // ---------------------------------------------------------------- #5, lookback: when the borrowed row is handed back

    [Theory]
    // In the browser copying the link, or a box up: the keyboard is nowhere on the page. Kept.
    [InlineData(false, false, false, true, 1, true)]
    [InlineData(false, false, false, true, 240, true)]
    // The keyboard in the row: kept, however long.
    [InlineData(true, false, false, true, 0, true)]
    // The keyboard moved to another control on the Stream page: handed back.
    [InlineData(false, true, false, true, 1, false)]
    // The piece got its link: handed back, wherever the keyboard is.
    [InlineData(false, false, true, true, 1, false)]
    [InlineData(true, false, true, true, 0, false)]
    // Away for longer than the limit: handed back.
    [InlineData(false, false, false, true, 301, false)]
    // The box never took the keyboard: a short while, not for good - and not shut because the keyboard is still on Paste the link.
    [InlineData(false, true, false, false, 5, true)]
    [InlineData(false, false, false, false, 5, true)]
    [InlineData(false, true, false, false, 21, false)]
    [InlineData(false, false, false, false, 21, false)]
    public void Hunt26_5_Lookback_The_borrowed_row_is_kept_while_the_director_is_away_and_handed_back_when_done(
        bool inIt, bool elsewhereOnPage, bool gotIt, bool wasInIt, int secondsSince, bool kept) =>
        Assert.Equal(kept, StreamPageControl.BorrowedRowKept(inIt, elsewhereOnPage, gotIt, wasInIt, TimeSpan.FromSeconds(secondsSince)));

    [Fact]
    public void Hunt26_5_Lookback_A_trip_to_the_browser_and_back_keeps_the_row_until_the_link_is_in()
    {
        // The box took the keyboard.
        var hold = new StreamPageControl.BorrowedRowHold(tookKeyboard: true, Now);

        // A second later the browser is in front (the old rule handed the row back here), for two minutes.
        Assert.True(hold.StillNeeded(keyboardInIt: false, keyboardElsewhereOnPage: false, gotWhatItCameFor: false, Now.AddSeconds(1)));
        Assert.True(hold.StillNeeded(false, false, false, Now.AddMinutes(2)));

        // Back in the box: the time starts again from here.
        Assert.True(hold.StillNeeded(true, false, false, Now.AddMinutes(2).AddSeconds(5)));

        // The "That isn't a YouTube link" box is up, then away again for four minutes more.
        Assert.True(hold.StillNeeded(false, false, false, Now.AddMinutes(6)));

        // The link goes in: handed back.
        Assert.False(hold.StillNeeded(true, false, true, Now.AddMinutes(6).AddSeconds(10)));
    }

    [Fact]
    public void Hunt26_5_Lookback_A_box_that_could_not_take_the_keyboard_does_not_keep_the_row_for_good()
    {
        var hold = new StreamPageControl.BorrowedRowHold(tookKeyboard: false, Now);

        // The keyboard is still on Paste the link, on the page: not shut at once...
        Assert.True(hold.StillNeeded(false, true, false, Now.AddSeconds(1)));
        // ...but not kept for good either.
        Assert.False(hold.StillNeeded(false, true, false, Now + StreamPageControl.BorrowedRowUnusedLimit + TimeSpan.FromSeconds(1)));

        // Clicked into within the short while, it is held like any other.
        var clicked = new StreamPageControl.BorrowedRowHold(tookKeyboard: false, Now);
        Assert.True(clicked.StillNeeded(true, false, false, Now.AddSeconds(10)));
        Assert.True(clicked.StillNeeded(false, false, false, Now.AddMinutes(3)));
        Assert.False(clicked.StillNeeded(false, true, false, Now.AddMinutes(3).AddSeconds(1)));
    }

    [Fact]
    public void Hunt26_5_Lookback_A_row_borrowed_with_no_hold_is_handed_back_after_a_short_while()
    {
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            page.OpenRowFromOutside(StreamPageLayout.Row.Phones);

            // No hold was ever set (the old way out when the box could not take the keyboard).
            tick(TimeSpan.FromSeconds(1));
            Assert.Equal(StreamPageLayout.Row.Phones, page.OpenRow);

            tick(StreamPageControl.BorrowedRowUnusedLimit + TimeSpan.FromSeconds(1));
            Assert.Null(page.RowOpenedFromOutside);
            Assert.Null(page.OpenRow);
        }, Ready);
    }

    // ---------------------------------------------------------------- #3, lookback: a missing part does not grey the scene buttons

    [Fact]
    public void Hunt26_3_Lookback_A_missing_part_does_not_grey_the_scene_buttons_only_not_set_up_does()
    {
        const StreamChain.ObsState streaming = StreamChain.ObsState.Streaming;
        const StreamChain.ObsState connected = StreamChain.ObsState.Connected;

        // Whole: on, as before.
        Assert.True(StreamPageControl.SceneButtonsOn(true, streaming, obsSetUp: true, obsMissing: ""));
        Assert.True(StreamPageControl.SceneButtonsOn(true, connected, obsSetUp: true, obsMissing: ""));

        // The lookback's path: Stream sound ticked mid-stream, so HeatCaller's sound is the part missing. These went grey.
        Assert.True(StreamPageControl.SceneButtonsOn(true, streaming, obsSetUp: false, obsMissing: "HeatCaller's sound"));
        Assert.True(StreamPageControl.SceneButtonsOn(true, connected, obsSetUp: false, obsMissing: "the overlay in Grid"));

        // Not set up at all, or HeatCaller's collection not the one in use: grey, as before.
        Assert.False(StreamPageControl.SceneButtonsOn(true, streaming, obsSetUp: false, obsMissing: ""));
        Assert.False(StreamPageControl.SceneButtonsOn(true, connected, obsSetUp: false, obsMissing: null));

        // Race video off or OBS not connected: grey whatever is missing.
        Assert.False(StreamPageControl.SceneButtonsOn(false, streaming, true, "HeatCaller's sound"));
        Assert.False(StreamPageControl.SceneButtonsOn(true, StreamChain.ObsState.Off, false, "HeatCaller's sound"));
    }

    [Fact]
    public void Hunt26_3_Lookback_The_page_asks_the_rule_with_what_is_missing()
    {
        var draw = Between(Source("StreamPageControl.cs"), "internal void Redraw(bool force = false)", "DrawGuide(");
        Assert.Contains("var scenesOn = SceneButtonsOn(input.VideoOn, input.Obs, input.ObsSetUp, input.ObsMissing);", draw);
        Assert.Contains("b.Enabled = scenesOn;", draw);
        // Set only on a full draw, so it is part of what makes one.
        Assert.Contains("+ $\"|{scenesOn}\"", draw);
    }

    // ---------------------------------------------------------------- #8: viewers see a frozen picture only while racing

    // CHANGED when bug hunt 26 was merged with the camera watch (30 Nov 2026): this pinned a BLACK
    // picture between races as not seen by viewers. The camera watch made the Camera and OBS light red
    // for a black picture whenever the stream is on, so black now counts at any time; frozen is as #8 left it.
    [Fact]
    public void Hunt26_8_A_frozen_picture_counts_only_while_racing_and_a_black_one_and_the_upload_at_any_time()
    {
        var upload = new List<StreamPageLayout.FixStep> { new(StreamPageLayout.Row.Upload, "lost YouTube", StreamChain.Fix.None, false, null) };

        Assert.False(StreamPageLayout.ViewersSeeIt([], StreamChain.Picture.Frozen, racing: false));
        Assert.True(StreamPageLayout.ViewersSeeIt([], StreamChain.Picture.Black, racing: false));
        Assert.True(StreamPageLayout.ViewersSeeIt([], StreamChain.Picture.Frozen, racing: true));
        Assert.True(StreamPageLayout.ViewersSeeIt([], StreamChain.Picture.Black, racing: true));

        Assert.True(StreamPageLayout.ViewersSeeIt(upload, StreamChain.Picture.Moving, racing: false));
        Assert.True(StreamPageLayout.ViewersSeeIt(upload, StreamChain.Picture.Frozen, racing: false));

        // Nothing wrong is still nothing viewers see.
        Assert.False(StreamPageLayout.ViewersSeeIt([], StreamChain.Picture.Moving, racing: true));
        Assert.False(StreamPageLayout.ViewersSeeIt([], StreamChain.Picture.Unknown, racing: false));
    }

    [Fact]
    public void Hunt26_8_Merged_What_makes_the_camera_light_red_while_live_is_what_viewers_see()
    {
        var since = Now.AddMinutes(-25);

        // Between races, live: the cord pulled, a black picture, OBS giving no picture of the camera.
        // Before: each was a red Camera and OBS light that the page said viewers did not see.
        foreach (var wrong in new[]
                 {
                     Live(Now, since) with { CameraUnplugged = true, Picture = StreamChain.Picture.Moving },
                     Live(Now, since) with { Picture = StreamChain.Picture.Black },
                     Live(Now, since) with { CameraShotsFailing = true, Picture = StreamChain.Picture.Moving },
                 })
        {
            Assert.Equal(StreamChain.Light.Red, Link(wrong, StreamChain.LinkId.CameraAndObs).Light);
            Assert.True(StreamPageLayout.ViewersSeeIt([], wrong.Picture, wrong.Racing, wrong.CameraUnplugged, wrong.CameraShotsFailing));
        }

        // The page hands the rule the same facts the light reads.
        Assert.Contains(
            "StreamPageLayout.ViewersSeeIt(steps, picture, input.Racing, input.CameraUnplugged, input.CameraShotsFailing)",
            Source("StreamPageControl.cs"));
    }

    [Fact]
    public void Hunt26_8_Merged_The_guides_first_line_names_the_picture_by_the_same_rule()
    {
        var black = StreamChain.Picture.Black;
        var frozen = StreamChain.Picture.Frozen;
        var none = StreamChain.Picture.Unknown;

        Assert.Equal(black, StreamPageLayout.PictureViewersSee(black, racing: false, cameraUnplugged: false));
        Assert.Equal(black, StreamPageLayout.PictureViewersSee(black, racing: true, cameraUnplugged: false));
        Assert.Equal(frozen, StreamPageLayout.PictureViewersSee(frozen, racing: true, cameraUnplugged: false));
        Assert.Equal(none, StreamPageLayout.PictureViewersSee(frozen, racing: false, cameraUnplugged: false));
        Assert.Equal(none, StreamPageLayout.PictureViewersSee(StreamChain.Picture.Moving, racing: true, cameraUnplugged: false));

        // The cord pulled: an old picture can still read frozen, and the line must not say "froze".
        Assert.Equal(none, StreamPageLayout.PictureViewersSee(frozen, racing: true, cameraUnplugged: true));
        Assert.Equal(none, StreamPageLayout.PictureViewersSee(black, racing: false, cameraUnplugged: true));

        var words = StreamPageLayout.LiveProblemWords(
            StreamPageLayout.PictureViewersSee(frozen, racing: true, cameraUnplugged: true),
            TimeSpan.FromSeconds(20),
            StreamChain.CameraUnpluggedWords("Elgato Facecam 4K"));
        Assert.StartsWith("The camera (Elgato Facecam 4K) isn't plugged in", words);
        Assert.DoesNotContain("froze", words);
    }

    [Fact]
    public void Hunt26_8_Merged_Between_races_a_pulled_cord_makes_be_right_back_the_main_button()
    {
        var since = DateTime.UtcNow.AddMinutes(-25);

        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));

            // Before: Stop, under a red light saying the camera isn't plugged in.
            Assert.Equal(StreamPageLayout.MainAction.BeRightBack, page.MainShown.Action);
            Assert.DoesNotContain("froze", GuideTitle(page));
        }, now => Live(now, since) with { CameraUnplugged = true, Picture = StreamChain.Picture.Frozen, Racing = false });
    }

    // ---------------------------------------------------------------- merged with the camera watch: the strip across every page

    [Fact]
    public void Hunt26_31_Merged_The_strip_on_every_page_does_not_change_with_the_seconds()
    {
        static IReadOnlyList<StreamChain.Status> Chain(int checkedSecondsAgo) =>
        [
            new(StreamChain.LinkId.CameraAndObs, "Camera and OBS", StreamChain.Light.Green, "OBS on this laptop"),
            new(StreamChain.LinkId.Phones, "Drivers' phones", StreamChain.Light.Amber, $"Phones will see it within a minute{StreamChain.CheckedMark}{checkedSecondsAgo} s ago"),
        ];

        var first = StreamAlert.For(Chain(20), videoOn: true, live: true, wentLiveThisRun: true, onStreamPage: false);
        var aSecondOn = StreamAlert.For(Chain(21), videoOn: true, live: true, wentLiveThisRun: true, onStreamPage: false);

        // Before: the words carried "checked 20 s ago", so the strip's text and tooltip were set again every second.
        Assert.NotNull(first);
        Assert.Equal("Stream · Drivers' phones: Phones will see it within a minute", first!.Words);
        Assert.Equal(first, aSecondOn);

        // The lights really do carry the mark the strip leaves out.
        var amber = Link(Live(Now, Now.AddMinutes(-40)) with { RelayLiveVideo = string.Empty }, StreamChain.LinkId.Phones);
        Assert.Contains(StreamChain.CheckedMark, amber.Words);
    }

    [Fact]
    public void Hunt26_8_Between_races_a_still_picture_leaves_stop_as_the_main_button()
    {
        var since = DateTime.UtcNow.AddMinutes(-25);
        var racing = false;

        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));
            Assert.Equal(StreamPageLayout.MainAction.Stop, page.MainShown.Action);

            // The same picture once racing is what viewers are looking at.
            racing = true;
            tick(TimeSpan.FromSeconds(1));
            Assert.Equal(StreamPageLayout.MainAction.BeRightBack, page.MainShown.Action);
        }, now => Live(now, since) with { Picture = StreamChain.Picture.Frozen, Racing = racing });
    }

    // ---------------------------------------------------------------- #31: a hidden live piece, and "checked N s ago"

    [Fact]
    public void Hunt26_31_A_hidden_live_piece_is_not_within_a_minute_all_night()
    {
        var live = Live(Now, Now.AddMinutes(-40)) with { RelayLiveVideo = string.Empty };

        // Not hidden and not on the relay yet: amber, within a minute, as before.
        var notYet = Link(live, StreamChain.LinkId.Phones);
        Assert.Equal(StreamChain.Light.Amber, notYet.Light);
        Assert.Contains("within a minute", notYet.Words);

        // Hidden: the relay leaves it out for good, so it is said as it is, and is no problem.
        var hidden = Link(live with { OpenPieceHidden = true }, StreamChain.LinkId.Phones);
        Assert.Equal(StreamChain.Light.Off, hidden.Light);
        Assert.Equal(StreamChain.HiddenPieceWords, hidden.Words);
        Assert.DoesNotContain("within a minute", hidden.Words);

        // The Drivers' phones row (the worse of HeatCaller and phones) says it too.
        var rows = StreamPageLayout.Rows(StreamChain.For(live with { OpenPieceHidden = true }), new StreamPageLayout.GraphicsFacts(true, true, "x", true, 0, 0));
        Assert.Contains("hidden from phones", rows.Single(r => r.Row == StreamPageLayout.Row.Phones).Words);
    }

    [Fact]
    public void Hunt26_31_Steady_words_leave_out_the_part_that_counts()
    {
        Assert.Equal("Phones will see it within a minute", StreamChain.SteadyWords("Phones will see it within a minute · checked 20 s ago"));
        Assert.Equal("Phones show Open in YouTube, not the player", StreamChain.SteadyWords("Phones show Open in YouTube, not the player · checked 3 min ago"));
        Assert.Equal("OBS lost YouTube and is reconnecting.", StreamChain.SteadyWords("OBS lost YouTube and is reconnecting."));

        // The lights really do use the mark.
        var amber = Link(Live(Now, Now.AddMinutes(-40)) with { RelayLiveVideo = string.Empty }, StreamChain.LinkId.Phones);
        Assert.Contains(StreamChain.CheckedMark, amber.Words);
        Assert.Equal("Phones will see it within a minute", StreamChain.SteadyWords(amber.Words));
    }

    [Fact]
    public void Hunt26_31_An_amber_phones_light_counting_the_seconds_does_not_draw_the_page_every_second()
    {
        var since = DateTime.UtcNow.AddMinutes(-25);
        DateTime? asked = null;

        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));
            var phones = page.RowsShown.Single(r => r.Row == StreamPageLayout.Row.Phones);
            Assert.Equal(StreamChain.Light.Amber, phones.Light);
            var wordsBefore = phones.Words;
            var draws = page.FullDraws;
            var keyBefore = page.DrawnKey;

            for (var i = 0; i < 5; i++)
            {
                tick(TimeSpan.FromSeconds(1));
            }

            // The light's words counted on; the page was not drawn again for it.
            Assert.NotEqual(wordsBefore, page.RowsShown.Single(r => r.Row == StreamPageLayout.Row.Phones).Words);
            Assert.True(draws == page.FullDraws, keyBefore + "  >>>  " + page.DrawnKey);
        }, now =>
        {
            asked ??= now.AddSeconds(-10);
            return Live(now, since) with { RelayLiveVideo = string.Empty, RelayAskedUtc = asked };
        });
    }

    // ---------------------------------------------------------------- #33: no Set up OBS while OBS streams

    [Fact]
    public void Hunt26_33_While_obs_streams_the_camera_light_stays_amber_without_a_set_up_obs_button()
    {
        var notSetUp = Ready(Now) with { ObsSetUp = false };

        // Not streaming: the button, as before.
        var before = Link(notSetUp, StreamChain.LinkId.CameraAndObs);
        Assert.Equal(StreamChain.Light.Amber, before.Light);
        Assert.Equal(StreamChain.Fix.SetUpObs, before.Fix);
        Assert.Contains("Press Set up OBS", before.Words);

        // Streaming: still amber, no button, no "Press", and it says when.
        var streaming = Link(notSetUp with { Obs = StreamChain.ObsState.Streaming, OpenPieceSinceUtc = Now.AddMinutes(-5) }, StreamChain.LinkId.CameraAndObs);
        Assert.Equal(StreamChain.Light.Amber, streaming.Light);
        Assert.Equal(StreamChain.Fix.None, streaming.Fix);
        Assert.DoesNotContain("Press Set up OBS", streaming.Words);
        Assert.Contains("Once the stream has stopped", streaming.Words);

        // So the fix guide never says HeatCaller can do it itself.
        var rows = StreamPageLayout.Rows(StreamChain.For(notSetUp with { Obs = StreamChain.ObsState.Streaming }), new StreamPageLayout.GraphicsFacts(true, true, "x", true, 0, 0));
        Assert.DoesNotContain(StreamPageLayout.FixSteps(rows, _ => true, obsItselfWrong: true), s => s.Row == StreamPageLayout.Row.CameraAndObs && s.ByItself);
    }

    [Fact]
    public void Hunt26_33_While_obs_streams_the_sound_light_stays_amber_without_a_set_up_obs_button()
    {
        var wholeSound = Ready(Now) with { ObsTakesDesktopAudio = true };

        var before = Link(wholeSound, StreamChain.LinkId.Sound);
        Assert.Equal(StreamChain.Light.Amber, before.Light);
        Assert.Equal(StreamChain.Fix.SetUpObs, before.Fix);
        Assert.EndsWith("Set up OBS takes HeatCaller's sound only.", before.Words);

        foreach (var mixOn in new[] { true, false })
        {
            var streaming = Link(wholeSound with { Obs = StreamChain.ObsState.Streaming, StreamMixOn = mixOn }, StreamChain.LinkId.Sound);
            Assert.Equal(StreamChain.Light.Amber, streaming.Light);
            Assert.Equal(StreamChain.Fix.None, streaming.Fix);
            Assert.StartsWith(StreamChain.WholeSoundWords, streaming.Words);
            Assert.Contains("once the stream has stopped", streaming.Words, StringComparison.OrdinalIgnoreCase);
        }
    }

    // ---------------------------------------------------------------- #3: the Sound light with Stream sound off

    [Fact]
    public void Hunt26_3_With_stream_sound_off_the_sound_light_offers_turning_it_on_not_set_up_obs()
    {
        var off = Link(Ready(Now) with { ObsTakesDesktopAudio = true, StreamMixOn = false }, StreamChain.LinkId.Sound);

        // The warning is true and stays; the promise that Set up OBS alone cures it is gone.
        Assert.Equal(StreamChain.Light.Amber, off.Light);
        Assert.StartsWith(StreamChain.WholeSoundWords, off.Words);
        Assert.Equal(StreamChain.Fix.TurnOnStreamSound, off.Fix);
        Assert.Contains("turn on Stream sound, then press Set up OBS", off.Words);
        Assert.DoesNotContain("Set up OBS takes HeatCaller's sound only", off.Words);

        // The button has words, is a quick press, and is the director's choice, never part of Fix all.
        Assert.Equal("Turn on Stream sound", StreamPageControl.FixWords(StreamChain.Fix.TurnOnStreamSound));
        Assert.False(StreamPageLayout.FixesItself(StreamChain.Fix.TurnOnStreamSound));
        Assert.Equal(StreamPageLayout.LongRun.None, StreamPageLayout.LongRunFor(StreamChain.Fix.TurnOnStreamSound));

        // Once it is on, Set up OBS is the fix, and it works then.
        Assert.Equal(StreamChain.Fix.SetUpObs, Link(Ready(Now) with { ObsTakesDesktopAudio = true, StreamMixOn = true }, StreamChain.LinkId.Sound).Fix);

        // OBS on another PC, or not taking the laptop's sound: not this light's business, as before.
        Assert.Equal(StreamChain.Light.Off, Link(Ready(Now) with { StreamMixOn = false }, StreamChain.LinkId.Sound).Light);
        Assert.Equal(StreamChain.Light.Off, Link(Ready(Now) with { ObsTakesDesktopAudio = true, StreamMixOn = false, ObsOnThisPc = false }, StreamChain.LinkId.Sound).Light);
    }

    // ---------------------------------------------------------------- #34: "Fixed" only for a real fix

    [Theory]
    // A real fix, live or not.
    [InlineData(1, 0, true, false, false, true)]
    [InlineData(2, 0, true, true, true, true)]
    // Race video turned off; the stream stopped; the stream started.
    [InlineData(1, 0, false, false, false, false)]
    [InlineData(1, 0, true, true, false, false)]
    [InlineData(1, 0, true, false, true, false)]
    // Nothing was wrong, or something still is.
    [InlineData(0, 0, true, false, false, false)]
    [InlineData(2, 1, true, false, false, false)]
    public void Hunt26_34_Fixed_is_for_a_real_fix(int before, int nowCount, bool videoOn, bool wasLive, bool live, bool expected) =>
        Assert.Equal(expected, StreamPageLayout.JustFixed(before, nowCount, videoOn, wasLive, live));

    [Fact]
    public void Hunt26_34_A_fixed_line_comes_down_when_video_goes_off_or_the_stream_starts_or_stops()
    {
        Assert.True(StreamPageLayout.FixedStillTrue(videoOn: true, wasLive: false, live: false));
        Assert.True(StreamPageLayout.FixedStillTrue(videoOn: true, wasLive: true, live: true));
        Assert.False(StreamPageLayout.FixedStillTrue(videoOn: false, wasLive: false, live: false));
        Assert.False(StreamPageLayout.FixedStillTrue(videoOn: true, wasLive: true, live: false));
    }

    [Fact]
    public void Hunt26_34_A_real_fix_says_fixed()
    {
        var cameraMissing = true;

        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));
            Assert.Equal(StreamPageLayout.MainAction.Fix, page.MainShown.Action);

            cameraMissing = false;
            tick(TimeSpan.FromSeconds(1));
            Assert.Equal("Fixed: everything's working again.", GuideTitle(page));
        }, now => Ready(now) with { CameraMissing = cameraMissing });
    }

    [Fact]
    public void Hunt26_34_Turning_race_video_off_does_not_say_fixed()
    {
        var videoOn = true;

        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));
            Assert.Equal(StreamPageLayout.MainAction.Fix, page.MainShown.Action);

            videoOn = false;
            tick(TimeSpan.FromSeconds(1));
            Assert.DoesNotContain("Fixed", GuideTitle(page));
            Assert.Equal(StreamPageLayout.MainAction.TurnOn, page.MainShown.Action);
        }, now => Ready(now) with { CameraMissing = true, VideoOn = videoOn });
    }

    [Fact]
    public void Hunt26_34_The_stream_stopping_does_not_say_fixed()
    {
        var since = DateTime.UtcNow.AddMinutes(-25);
        var streaming = true;

        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));

            // Live, with the upload not keeping up.
            Assert.Contains(page.RowsShown, r => r.Row == StreamPageLayout.Row.Upload && r.Light == StreamChain.Light.Amber);

            // Stop: the Upload light goes off with the stream. Nothing was fixed.
            streaming = false;
            tick(TimeSpan.FromSeconds(1));
            Assert.DoesNotContain(page.RowsShown, r => r.Light is StreamChain.Light.Amber or StreamChain.Light.Red);
            Assert.DoesNotContain("Fixed", GuideTitle(page));
        }, now => streaming ? Live(now, since) with { Congestion = 0.7 } : Ready(now));
    }

    // ---------------------------------------------------------------- #35: Show what viewers see keeps its own "open"

    [Fact]
    public void Hunt26_35_The_viewers_player_is_open_by_its_own_flag_not_by_what_shows()
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                // Its row (or the whole page) hidden while the engine starts.
                using var hiddenRow = new Panel { Visible = false };
                using var player = new StreamViewersPlayer();
                hiddenRow.Controls.Add(player);

                Assert.False(player.Open);
                Assert.False(player.StillWanted);

                player.MarkOpen();
                Assert.False(player.Visible);
                Assert.True(player.Open);
                Assert.True(player.StillWanted);

                // A Close during the wait still stops the player being made.
                player.Close();
                Assert.False(player.Open);
                Assert.False(player.StillWanted);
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
    public void Hunt26_35_Opening_the_player_asks_its_own_flag_after_the_engine_starts()
    {
        var open = Between(Source("StreamViewersPlayer.cs"), "public async Task<bool> OpenAsync(string pageUrl)", "public void Close()");
        var started = open.IndexOf("CoreWebView2Environment.CreateAsync(", StringComparison.Ordinal);
        var asked = open.IndexOf("if (!StillWanted)", StringComparison.Ordinal);

        Assert.True(started >= 0 && asked > started);
        Assert.DoesNotContain("!Visible", open);
    }

    // ---------------------------------------------------------------- #12, lookback: Stop for a broadcast left on since yesterday

    [Fact]
    public void Hunt26_12_Lookback_Stop_shows_while_yesterdays_broadcast_is_still_on_live_or_not()
    {
        // Before: only while live, so "Press Stop to end it" pointed at nothing with OBS closed.
        Assert.True(StreamPageLayout.StopShown(live: false, yesterdaysStillLive: true, StreamPageLayout.MainAction.GoLive));
        Assert.True(StreamPageLayout.StopShown(live: false, yesterdaysStillLive: true, StreamPageLayout.MainAction.Fix));

        // Race video turned off since: the main button is Turn it on, and Stop is still there.
        Assert.True(StreamPageLayout.StopShown(live: false, yesterdaysStillLive: true, StreamPageLayout.MainAction.TurnOn));

        // As before: beside the main button while live, never twice, and not at all with nothing to stop.
        Assert.True(StreamPageLayout.StopShown(live: true, yesterdaysStillLive: false, StreamPageLayout.MainAction.BeRightBack));
        Assert.False(StreamPageLayout.StopShown(live: true, yesterdaysStillLive: false, StreamPageLayout.MainAction.Stop));
        Assert.False(StreamPageLayout.StopShown(live: true, yesterdaysStillLive: true, StreamPageLayout.MainAction.Stop));
        Assert.False(StreamPageLayout.StopShown(live: false, yesterdaysStillLive: false, StreamPageLayout.MainAction.GoLive));
    }

    [Fact]
    public void Hunt26_12_Lookback_Not_live_with_yesterdays_broadcast_on_the_main_button_is_not_stop()
    {
        // OBS can't be reached and no piece is open: the page is not live, so the Stop beside the main button is the one to press.
        var input = Ready(Now) with
        {
            Obs = StreamChain.ObsState.NotAnswering,
            TierTwoLight = StreamChain.Light.Red,
            TierTwoWords = YouTubeWords.YesterdaysStillLive,
            YesterdaysStillLive = true,
        };

        Assert.Equal(YouTubeWords.YesterdaysStillLive, Link(input, StreamChain.LinkId.YouTube).Words);

        var rows = StreamPageLayout.Rows(StreamChain.For(input), Facts().Graphics);
        var steps = StreamPageLayout.FixSteps(rows, _ => true, StreamPageLayout.ObsItselfWrong(input));
        var main = StreamPageLayout.MainButtonFor(input.VideoOn, live: false, beRightBackOn: false, steps, viewersSeeIt: false);

        Assert.NotEqual(StreamPageLayout.MainAction.Stop, main.Action);
        Assert.True(StreamPageLayout.StopShown(live: false, input.YesterdaysStillLive, main.Action));
    }

    [Fact]
    public void Hunt26_12_Lookback_The_page_is_told_and_asks_the_rule()
    {
        var draw = Between(Source("StreamPageControl.cs"), "internal void Redraw(bool force = false)", "DrawGuide(");
        Assert.Contains("Show(StopButton, StreamPageLayout.StopShown(live, input.YesterdaysStillLive, main.Action, going));", draw);
        Assert.DoesNotContain("Show(StopButton, live &&", draw);

        // Stop is shown only on a full draw, so what shows it is part of what makes one.
        Assert.Contains("+ $\"|{input.YesterdaysStillLive}\"", draw);

        // The main window fills it from the flow, only while signed in (when the light says it and Stop can end it).
        var input = Between(Source("MainForm.Stream.cs"), "private StreamChain.Input StreamInput()", "PiecesWithoutLink =");
        Assert.Contains("YesterdaysStillLive = signedIn && _streamFlow?.YesterdaysStillLive == true,", input);

        // And the Stop beside the main button goes to the main button's own Stop (bug hunt 29 #P4: it went to the flow's alone, skipping what that does).
        Assert.Contains("page.StopButton.Click += (_, _) => StreamStop(page.StopButton);", Source("MainForm.StreamSetup.cs"));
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
