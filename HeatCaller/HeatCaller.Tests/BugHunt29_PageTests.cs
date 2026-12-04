using System.Reflection;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 29 (1 Dec 2026), the Stream page: the live fix guide leading
/// with the problem viewers see and not drawing the page every second (P1),
/// "does them in order" only under Fix both / Fix all (P2), Paste the
/// password opening the box to paste into (P3), one Stop for both Stop
/// buttons, held against a second press (P4, P5), Paste the link only with
/// a piece to paste it into (P6), one Go live button (P7), the strip's red
/// let go after the director's own Stop (P8), and the songs left off counted
/// from the songs that play (P9).
/// </summary>
public sealed class BugHunt29_PageTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly DateTime Now = new(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc);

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

    private static string Label(StreamPageControl page, string field) =>
        ((Label)typeof(StreamPageControl).GetField(field, Private)!.GetValue(page)!).Text;

    private static StreamPageLayout.FixStep Step(StreamPageLayout.Row row, bool byItself = false, StreamChain.Fix fix = StreamChain.Fix.None) =>
        new(row, row + " words.", fix, byItself, null);

    /// <summary>The page on a window thread, with made-up facts; the second argument moves the clock and draws.</summary>
    private static void OnPage(Action<StreamPageControl, Action<TimeSpan>> act, Func<DateTime, StreamChain.Input> input)
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                var now = DateTime.UtcNow.AddMinutes(5);
                using var page = new StreamPageControl();
                page.InputSource = () => input(now);
                page.FactsSource = Facts;

                foreach (var row in StreamPageLayout.AllRows)
                {
                    page.HostRow(row, new System.Windows.Forms.Label { Text = row.ToString() });
                }

                page.HostGraphics(new System.Windows.Forms.Label());
                page.HostCamera(new Panel(), new System.Windows.Forms.Label());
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

    // ---------------------------------------------------------------- P1

    [Fact]
    public void P1_Lead_step_while_live_is_the_problem_viewers_see()
    {
        var sound = Step(StreamPageLayout.Row.Sound);
        var camera = Step(StreamPageLayout.Row.CameraAndObs);
        var upload = Step(StreamPageLayout.Row.Upload);

        // Before: always steps[0], the Sound row here.
        Assert.Equal(upload, StreamPageLayout.LeadStep([sound, upload], liveAndViewersSeeIt: true, pictureCounts: false));
        Assert.Equal(camera, StreamPageLayout.LeadStep([camera, sound, upload], liveAndViewersSeeIt: true, pictureCounts: true));
        Assert.Equal(upload, StreamPageLayout.LeadStep([camera, sound, upload], liveAndViewersSeeIt: true, pictureCounts: false));

        // Not live, or nothing viewers see: page order, as before.
        Assert.Equal(sound, StreamPageLayout.LeadStep([sound, upload], liveAndViewersSeeIt: false, pictureCounts: false));
        Assert.Null(StreamPageLayout.LeadStep([], true, true));
    }

    [Fact]
    public void P1_Live_with_sound_amber_and_the_upload_in_trouble_the_title_names_the_upload_and_counts_without_redrawing()
    {
        var since = DateTime.UtcNow.AddMinutes(-25);

        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));

            // Sound (first in page order) and Upload both wrong.
            Assert.Equal(StreamChain.Light.Amber, page.RowsShown.Single(r => r.Row == StreamPageLayout.Row.Sound).Light);
            Assert.Equal(StreamChain.Light.Amber, page.RowsShown.Single(r => r.Row == StreamPageLayout.Row.Upload).Light);
            Assert.All(page.RowsShown.Where(r => r.Row is StreamPageLayout.Row.CameraAndObs or StreamPageLayout.Row.Graphics), r => Assert.NotEqual(StreamChain.Light.Red, r.Light));

            // Before: "OBS takes this laptop's whole sound..." above "Viewers see it now".
            var title = Label(page, "_guideTitle");
            Assert.StartsWith("The upload can't keep up", title);
            Assert.Equal("Viewers see it now. Put Be right back on while you fix it.", Label(page, "_guideSub"));

            var draws = page.FullDraws;
            var keyBefore = page.DrawnKey;

            for (var i = 0; i < 5; i++)
            {
                tick(TimeSpan.FromSeconds(1));
            }

            // The seconds still count in the title, and the page was not drawn again for them.
            Assert.NotEqual(title, Label(page, "_guideTitle"));
            Assert.StartsWith("The upload can't keep up", Label(page, "_guideTitle"));
            Assert.True(draws == page.FullDraws, keyBefore + "  >>>  " + page.DrawnKey);
        }, now => Live(now, since) with { ObsTakesDesktopAudio = true, Congestion = 0.7 });
    }

    // ---------------------------------------------------------------- P2

    [Fact]
    public void P2_Does_them_in_order_only_under_fix_both_or_fix_all()
    {
        var stop = new StreamPageLayout.MainButton("Stop", StreamPageLayout.MainAction.Stop);
        var brb = new StreamPageLayout.MainButton("Be right back", StreamPageLayout.MainAction.BeRightBack);
        var fixBoth = new StreamPageLayout.MainButton("Fix both", StreamPageLayout.MainAction.FixAll);

        // Before: "Stop does them in order and stops only if one needs you."
        Assert.Equal("Each step ticks off as it turns green.", StreamPageLayout.FixGuideSub(false, stop));
        Assert.Equal("Each step ticks off as it turns green.", StreamPageLayout.FixGuideSub(false, brb));
        Assert.Equal("Fix both does them in order and stops only if one needs you.", StreamPageLayout.FixGuideSub(false, fixBoth));
        Assert.Equal("Viewers see it now. Put Be right back on while you fix it.", StreamPageLayout.FixGuideSub(true, fixBoth));

        // And the main button's own words come from Main, which never says Fix both while live.
        var steps = new[] { Step(StreamPageLayout.Row.Sound, byItself: true, StreamChain.Fix.SetUpObs), Step(StreamPageLayout.Row.Graphics, byItself: true, StreamChain.Fix.SetUpObs) };
        var live = StreamPageLayout.MainButtonFor(true, live: true, beRightBackOn: false, steps, viewersSeeIt: false);
        Assert.Equal(StreamPageLayout.MainAction.Stop, live.Action);
        Assert.DoesNotContain("in order", StreamPageLayout.FixGuideSub(false, live));
        Assert.Contains("in order", StreamPageLayout.FixGuideSub(false, StreamPageLayout.MainButtonFor(true, live: false, false, steps, false)));
    }

    // ---------------------------------------------------------------- P3

    [Fact]
    public void P3_Paste_the_password_opens_the_connect_info_box_not_the_web_page()
    {
        var stream = Source("MainForm.Stream.cs");
        var fix = Between(stream, "private void OnStreamFix(StreamChain.Fix fix)", "OnStreamSetupFix(fix);");
        var password = Between(fix, "case StreamChain.Fix.CopyObsPasswordAgain:", "break;");
        Assert.Contains("FocusObsPasswordBox();", password);
        Assert.DoesNotContain("OpenGuide", password);

        // How? still opens the help page.
        Assert.Contains("AppSupport.OpenGuide(", Between(fix, "case StreamChain.Fix.OpenObsHelp:", "break;"));

        // The row and Advanced open before the keyboard goes in: a hidden box takes none.
        var focus = Between(stream, "private void FocusObsPasswordBox()", "/// <summary>A fix button beside");
        var opened = focus.IndexOf("page.OpenRowFromOutside(StreamPageLayout.Row.CameraAndObs);", StringComparison.Ordinal);
        var advanced = focus.IndexOf("_obsAdvanced.Visible = true;", StringComparison.Ordinal);
        var keyboard = focus.IndexOf("_txtObsPass.Focus()", StringComparison.Ordinal);
        Assert.True(opened >= 0 && advanced > opened && keyboard > advanced, focus);
        Assert.Contains("page.HoldOutsideRowWhile(", focus);

        // The box is the one the button names.
        Assert.Contains("pair.AddRow(\"Paste OBS's connect info:\", _txtObsPaste, stretch: true);", Source("MainForm.StreamSetup.cs"));
        Assert.Equal("Paste the password", StreamPageControl.FixWords(StreamChain.Fix.CopyObsPasswordAgain));
    }

    // ---------------------------------------------------------------- P4, P5

    [Fact]
    public void P4_Both_stops_go_the_same_way()
    {
        Assert.Contains("page.StopButton.Click += (_, _) => StreamStop(page.StopButton);", Source("MainForm.StreamSetup.cs"));
        Assert.DoesNotContain("StreamRun(page.StopButton, Flow.StopStreamAsync)", Source("MainForm.StreamSetup.cs"));

        var page = Source("MainForm.StreamPage.cs");
        Assert.Contains("StreamStop(null);", Between(page, "case StreamPageLayout.MainAction.Stop:", "break;"));

        // The one Stop does what the main button's always did after a Stop that went ahead.
        var stop = Between(page, "private void StreamStop(Button? button)", "private readonly StreamPageLayout.StopHold");
        var yes = Between(stop, "if (await Flow.StopStreamAsync(ct))", "// Lookback: kept as when");
        Assert.Contains("_stopAsked = true;", yes);
        Assert.Contains("_streamPage?.RunTailDropped();", yes);
        Assert.Contains("_ytEnded = null;", yes);
        Assert.Contains("_streamStopHold.RunAsync(", stop);
        Assert.DoesNotContain("StreamRunMain(", stop);
    }

    [Fact]
    public async Task P5_A_second_press_while_a_stop_runs_runs_nothing()
    {
        var hold = new StreamPageLayout.StopHold();
        var pause = new TaskCompletionSource();
        var stops = 0;

        async Task Stop()
        {
            stops++;
            await pause.Task;
        }

        var first = hold.RunAsync(Stop);
        Assert.True(hold.Running);

        // Before: the second press asked again and ran a second Stop.
        Assert.False(await hold.RunAsync(Stop));
        Assert.Equal(1, stops);

        pause.SetResult();
        Assert.True(await first);
        Assert.False(hold.Running);

        // Once it's over, Stop works again.
        Assert.True(await hold.RunAsync(() => Task.CompletedTask));
    }

    [Fact]
    public async Task P5_A_stop_that_throws_lets_the_hold_go()
    {
        var hold = new StreamPageLayout.StopHold();
        await Assert.ThrowsAsync<InvalidOperationException>(() => hold.RunAsync(() => throw new InvalidOperationException()));
        Assert.False(hold.Running);
    }

    // ---------------------------------------------------------------- P6

    [Fact]
    public void P6_Paste_the_link_with_the_allowance_gone_only_with_an_open_piece_without_a_link()
    {
        StreamChain.Status YouTube(StreamChain.Input i) => StreamChain.For(i).Single(s => s.Link == StreamChain.LinkId.YouTube);
        var quota = Ready(Now) with { QuotaGone = true };

        // Before going live: no fix (before: Paste the link, which said "No piece of tonight's stream yet...").
        var before = YouTube(quota);
        Assert.Equal(StreamChain.Light.Amber, before.Light);
        Assert.Equal(StreamChain.Fix.None, before.Fix);
        Assert.StartsWith(StreamChain.QuotaGoneWords, before.Words);

        // Live with no link yet: Paste the link.
        var noLink = YouTube(Live(Now, Now.AddMinutes(-5)) with { QuotaGone = true, OpenPieceVideoId = string.Empty });
        Assert.Equal(StreamChain.Fix.PasteLink, noLink.Fix);

        // Live with the link in: nothing to paste.
        Assert.Equal(StreamChain.Fix.None, YouTube(Live(Now, Now.AddMinutes(-5)) with { QuotaGone = true }).Fix);

        // So before going live the main button is not Paste the link.
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));
            Assert.NotEqual("Paste the link", page.MainShown.Text);
        }, now => Ready(now) with { QuotaGone = true });
    }

    // ---------------------------------------------------------------- P7

    [Fact]
    public void P7_After_obs_gives_up_only_one_go_live_shows()
    {
        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));

            Assert.Equal(StreamChain.Fix.GoLiveAgain, page.MainShown.Fix);
            Assert.Equal("Go live", page.MainShown.Text);

            // Before: the small Go live showed beside it too.
            Assert.False(StreamPageLayout.SmallGoLiveShown(true, live: false, page.MainShown));
        }, now => Ready(now) with { ObsGaveUpUtc = now.AddMinutes(-2) });

        // Any other fix keeps the small Go live, as before.
        Assert.True(StreamPageLayout.SmallGoLiveShown(true, false, new StreamPageLayout.MainButton("Set up OBS", StreamPageLayout.MainAction.Fix, StreamChain.Fix.SetUpObs)));
        Assert.True(StreamPageLayout.SmallGoLiveShown(true, false, new StreamPageLayout.MainButton("Fix both", StreamPageLayout.MainAction.FixAll)));
        Assert.False(StreamPageLayout.SmallGoLiveShown(true, true, new StreamPageLayout.MainButton("Set up OBS", StreamPageLayout.MainAction.Fix, StreamChain.Fix.SetUpObs)));
        // 3 Dec 2026: through GoLiveShownBeside, which keeps this rule and adds setup's stand-in.
        Assert.Contains("Show(GoLiveButton, StreamPageLayout.GoLiveShownBeside(input.VideoOn, live, main, aside));", Source("StreamPageControl.cs"));
        Assert.False(StreamPageLayout.GoLiveShownBeside(true, false, new StreamPageLayout.MainButton("Go live", StreamPageLayout.MainAction.Fix, StreamChain.Fix.GoLiveAgain), headerAside: false));
    }

    // ---------------------------------------------------------------- P8

    [Fact]
    public void P8_The_directors_own_stop_lets_the_strips_red_go_once_obs_stops()
    {
        // Live: latched.
        var s = StreamAlert.WentLiveThisRun(false, streaming: true, stopWentAheadUtc: null, newRaceNight: false, Now);
        Assert.True(s.WentLive);

        // Stop pressed and went ahead; OBS still sends through the pause.
        s = StreamAlert.WentLiveThisRun(s.WentLive, streaming: true, Now, newRaceNight: false, Now.AddSeconds(5));
        Assert.True(s.WentLive);
        Assert.Equal(Now, s.StopWentAheadUtc);

        // OBS has stopped: let go, and the stop is used up.
        s = StreamAlert.WentLiveThisRun(s.WentLive, streaming: false, s.StopWentAheadUtc, newRaceNight: false, Now.AddSeconds(10));
        Assert.False(s.WentLive);
        Assert.Null(s.StopWentAheadUtc);

        // So closing OBS afterwards shows no red strip on Race Control.
        IReadOnlyList<StreamChain.Status> red = [new(StreamChain.LinkId.CameraAndObs, "Camera and OBS", StreamChain.Light.Red, "OBS isn't open.")];
        Assert.Null(StreamAlert.For(red, true, live: false, s.WentLive, onStreamPage: false));

        // A stream that dropped by itself keeps it: that red is what the director has to see.
        var dropped = StreamAlert.WentLiveThisRun(true, streaming: false, stopWentAheadUtc: null, newRaceNight: false, Now);
        Assert.True(dropped.WentLive);
        Assert.NotNull(StreamAlert.For(red, true, live: false, dropped.WentLive, onStreamPage: false));

        // And 6am lets it go too.
        Assert.False(StreamAlert.WentLiveThisRun(true, streaming: false, stopWentAheadUtc: null, newRaceNight: true, Now).WentLive);

        // The window ticks it through the rule, and a Stop that went ahead notes it.
        Assert.Contains("StreamAlert.WentLiveThisRun(", Source("MainForm.StreamAlert.cs"));
        Assert.DoesNotContain("_streamWentLiveThisRun |= streaming;", Source("MainForm.StreamAlert.cs"));
    }

    // ---------------------------------------------------------------- lookback

    [Fact]
    public void Lookback_Paste_the_password_puts_the_keyboard_in_server_password_not_the_connect_info_box()
    {
        var focus = Between(Source("MainForm.Stream.cs"), "private void FocusObsPasswordBox()", "/// <summary>A fix button beside");

        // Before: the connect info box, which takes a lone pasted password for the server's address.
        Assert.DoesNotContain("_txtObsPaste", focus);
        Assert.Contains("scroller.ScrollControlIntoView(_txtObsPass);", focus);
        Assert.Contains("var tookKeyboard = _txtObsPass.Focus();", focus);
        Assert.Contains("_txtObsPass.SelectAll();", focus);

        // The box is the one the help page names.
        Assert.Contains("pair.AddRow(\"Server Password:\", _txtObsPass);", Source("MainForm.StreamSetup.cs"));
        var docs = System.IO.File.ReadAllText(Path.Combine(RepoRoot, "website", "docs", "online", "race-video.md"));
        Assert.Contains("paste it into **Server Password:** under **Advanced** in the **Camera and OBS** row (**Paste the password** opens it with the keyboard there)", docs);

        // Why it matters: a lone line pasted in the connect info box is read as the address.
        Assert.Equal("s3cretPass", StreamWiring.ParseConnectInfo("s3cretPass")?.Host);
    }

    [Fact]
    public void Lookback_A_stop_with_obs_still_sending_lets_go_only_if_obs_stops_soon_after()
    {
        // Stop went ahead at Now with OBS left sending (Start and stop OBS's stream with Go live unticked).
        var s = StreamAlert.WentLiveThisRun(true, streaming: true, Now, newRaceNight: false, Now.AddMinutes(1));
        Assert.Equal(Now, s.StopWentAheadUtc);

        // The director presses Stop Streaming in OBS within the five minutes: let go.
        Assert.False(StreamAlert.WentLiveThisRun(s.WentLive, false, s.StopWentAheadUtc, false, Now.AddMinutes(3)).WentLive);

        // OBS goes on sending past them: the Stop is forgotten, and a drop later keeps its red.
        s = StreamAlert.WentLiveThisRun(true, streaming: true, Now, newRaceNight: false, Now + StreamAlert.StopLetsGoWithin + TimeSpan.FromSeconds(1));
        Assert.Null(s.StopWentAheadUtc);
        Assert.True(StreamAlert.WentLiveThisRun(s.WentLive, false, s.StopWentAheadUtc, false, Now.AddHours(2)).WentLive);

        // Every Go live forgets an earlier Stop: they all come through StreamRunMain as LongRun.GoLive.
        var page = Source("MainForm.StreamPage.cs");
        var main = Between(page, "private void StreamRunMain(", "StreamRun(button, async ct =>");
        var cleared = main.IndexOf("_streamStopWentAheadUtc = null;", StringComparison.Ordinal);
        Assert.True(cleared > main.IndexOf("return;", StringComparison.Ordinal), "after the press turned away");
        Assert.Contains("if (what == StreamPageLayout.LongRun.GoLive)", main);
        Assert.Contains("page.GoLiveButton.Click += (_, _) => StreamRunMain(Flow.GoLiveAsync, page.GoLiveButton);", Source("MainForm.StreamSetup.cs"));
        Assert.DoesNotContain("_streamStoppedOnPurpose", page + Source("MainForm.StreamAlert.cs"));
    }

    [Fact]
    public void Lookback_A_stop_that_fails_writing_the_chapters_still_lets_the_strip_go()
    {
        var stop = Between(Source("MainForm.StreamPage.cs"), "private void StreamStop(Button? button)", "private readonly StreamPageLayout.StopHold");
        // The whole Stop is in the try; the catch notes the stop before throwing on.
        var tried = stop.IndexOf("try", StringComparison.Ordinal);
        Assert.True(tried >= 0 && tried < stop.IndexOf("if (await Flow.StopStreamAsync(ct))", StringComparison.Ordinal), stop);
        var caught = Between(stop, "catch\n", "throw;");
        Assert.Contains("_streamStopWentAheadUtc = DateTime.UtcNow;", caught);

        // It relies on nothing in Stop throwing before its question.
        var flow = Source("StreamNightFlow.cs");
        var body = Between(flow, "public async Task<bool> StopStreamAsync(CancellationToken token)", "await EndTheTestAsync();");
        Assert.DoesNotContain("await", body.Replace("public async Task<bool>", string.Empty));
        Assert.Contains("if (!_screen.Confirm(", body);
    }

    [Fact]
    public void Lookback_Test_the_stream_does_not_count_as_going_live()
    {
        // While the test runs, and just after (OBS's word it stopped can be late).
        Assert.False(StreamAlert.StreamingForTheStrip(true, testRunning: true, null, Now));
        Assert.False(StreamAlert.StreamingForTheStrip(true, testRunning: false, Now, Now.AddSeconds(5)));

        // Still sending well after it: a real stream (OBS started by hand) counts.
        Assert.True(StreamAlert.StreamingForTheStrip(true, false, Now, Now + StreamAlert.TestTail));
        Assert.True(StreamAlert.StreamingForTheStrip(true, false, null, Now));
        Assert.False(StreamAlert.StreamingForTheStrip(false, false, null, Now));

        // So a test that ends by itself leaves nothing latched...
        var s = StreamAlert.WentLiveThisRun(false, StreamAlert.StreamingForTheStrip(true, true, null, Now), null, false, Now);
        s = StreamAlert.WentLiveThisRun(s.WentLive, StreamAlert.StreamingForTheStrip(true, false, Now.AddMinutes(1), Now.AddMinutes(1).AddSeconds(2)), null, false, Now.AddMinutes(1));
        s = StreamAlert.WentLiveThisRun(s.WentLive, StreamAlert.StreamingForTheStrip(false, false, Now.AddMinutes(1), Now.AddMinutes(2)), null, false, Now.AddMinutes(2));
        Assert.False(s.WentLive);

        // ...and a test over a stream already live keeps what it had.
        Assert.True(StreamAlert.WentLiveThisRun(true, StreamAlert.StreamingForTheStrip(true, true, null, Now), null, false, Now).WentLive);

        // The window asks the rule with the test's long run, and stamps the test's end.
        var window = Source("MainForm.StreamAlert.cs");
        Assert.Contains("var testRunning = (_streamMainRunning && _streamLongRun == StreamPageLayout.LongRun.TestTheStream) || _streamFlow?.Testing == true;", window);
        Assert.Contains("StreamAlert.StreamingForTheStrip(streaming, testRunning, _streamTestEndedUtc, nowUtc)", window);
        var main = Between(Source("MainForm.StreamPage.cs"), "private void StreamRunMain(", "/// <summary>Which long work holds the others");
        Assert.Contains("_streamTestEndedUtc = DateTime.UtcNow;", Between(main, "if (what == StreamPageLayout.LongRun.TestTheStream)", "_streamMainRunning = false;"));
    }

    [Fact]
    public void Lookback_Stop_of_yesterdays_broadcast_alone_writes_no_stream_ended_line()
    {
        Assert.False(StreamPageLayout.StopNotesTheEnd(tonightsPieceOpen: false, obsSending: false));
        Assert.True(StreamPageLayout.StopNotesTheEnd(true, false));
        Assert.True(StreamPageLayout.StopNotesTheEnd(false, true));
        Assert.True(StreamPageLayout.StopNotesTheEnd(true, true));

        // Read before Stop runs (it ends the piece and OBS's stream), and the end noted only then.
        var stop = Between(Source("MainForm.StreamPage.cs"), "private void StreamStop(Button? button)", "private readonly StreamPageLayout.StopHold");
        // Bug hunt 32 N5: through StreamWiring.StopNotesTonightsEnd, which also leaves out a Stop that only ends Test the stream.
        var read = stop.IndexOf("var tonightsOn = StreamWiring.StopNotesTonightsEnd(since is not null, _obsLink?.Status.Streaming == true, Flow.StopEndsOnlyTheTest);", StringComparison.Ordinal);
        Assert.True(read >= 0 && read < stop.IndexOf("await Flow.StopStreamAsync(ct)", StringComparison.Ordinal), stop);
        Assert.Contains("_stopAsked = true;", Between(stop, "if (tonightsOn)", "_streamPage?.RunTailDropped();"));
    }

    [Fact]
    public void Lookback_With_the_allowance_gone_after_tonights_stream_has_ended_the_light_says_so()
    {
        StreamChain.Status YouTube(StreamChain.Input i) => StreamChain.For(i).Single(s => s.Link == StreamChain.LinkId.YouTube);
        var ended = Ready(Now) with { QuotaGone = true, PiecesEnded = 1 };

        // Before: "Once the stream starts, paste tonight's link by hand." after it had ended.
        var withLink = YouTube(ended);
        Assert.Equal(StreamChain.QuotaGoneWords + StreamChain.QuotaGoneEndedWords, withLink.Words);
        Assert.Equal(StreamChain.Fix.None, withLink.Fix);

        var noLink = YouTube(ended with { PiecesWithoutLink = 1 });
        Assert.Equal(StreamChain.QuotaGoneWords + StreamChain.QuotaGoneEndedNoLinkWords, noLink.Words);
        Assert.Equal(StreamChain.Fix.None, noLink.Fix);
        Assert.DoesNotContain("Once the stream starts", noLink.Words);

        // The Drivers' phones row is where its Paste the link is.
        var heatCaller = StreamChain.For(ended with { PiecesWithoutLink = 1 }).Single(s => s.Link == StreamChain.LinkId.HeatCaller);
        Assert.Equal(StreamChain.Fix.PasteLink, heatCaller.Fix);
        Assert.Equal(StreamPageLayout.Row.Phones, StreamPageLayout.RowForLink(StreamChain.LinkId.HeatCaller));
        Assert.Contains("Drivers' phones", StreamChain.QuotaGoneEndedNoLinkWords);
        Assert.Equal("Paste the link", StreamPageControl.FixWords(StreamChain.Fix.PasteLink));

        // Before tonight's stream, the words are as they were.
        Assert.Equal(StreamChain.QuotaGoneWords + " Once the stream starts, paste tonight's link by hand.", YouTube(Ready(Now) with { QuotaGone = true }).Words);

        // The help page's row says it too.
        var docs = System.IO.File.ReadAllText(Path.Combine(RepoRoot, "website", "docs", "online", "race-video.md"));
        Assert.Contains("After the stream has ended, a piece still without its link gets **Paste the link** in the **Drivers' phones** row.", docs);
    }

    [Fact]
    public void Lookback_The_help_page_says_the_strip_lets_go_after_your_own_stop()
    {
        var docs = System.IO.File.ReadAllText(Path.Combine(RepoRoot, "website", "docs", "online", "race-video.md"));
        Assert.DoesNotContain("Once you've been live, a red light keeps showing there after the stream stops", docs);
        Assert.Contains("After your own **Stop**, the strip lets go once OBS has stopped sending", docs);
        Assert.Contains("It also lets go at 6am", docs);
        Assert.Equal(TimeSpan.FromMinutes(5), StreamAlert.StopLetsGoWithin);
    }

    // ---------------------------------------------------------------- P9

    [Fact]
    public void P9_Songs_left_off_are_counted_from_the_songs_the_player_plays()
    {
        var folder = Path.Combine(Path.GetTempPath(), "hc-hunt29-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        try
        {
            string File(string name)
            {
                var path = Path.Combine(folder, name + ".mp3");
                System.IO.File.WriteAllBytes(path, [0]);
                return path;
            }

            var ticked = new MusicTrack { FilePath = File("Club Song"), Enabled = true, SafeToStream = false };
            var unticked = new MusicTrack { FilePath = File("Old Song"), Enabled = false, SafeToStream = false };
            var themeSong = new MusicTrack { FilePath = File("Theme Song"), Enabled = false, SafeToStream = true };
            var library = new List<MusicTrack> { ticked, unticked, themeSong };
            var theme = new ThemeMusicSource("Night", ["Theme Song"]);

            // My music: only the ticked one plays. Before: the whole library, 2.
            Assert.Equal(1, StreamMusic.LeftOffCount(StreamMusic.TracksThePlayerPlays(library, playThemeMusic: false, theme)));

            // Theme music: only the soundscape's songs play, and that one is safe.
            Assert.Equal(0, StreamMusic.LeftOffCount(StreamMusic.TracksThePlayerPlays(library, playThemeMusic: true, theme)));
            Assert.Null(StreamMusic.LeftOffWords(StreamMusic.TracksThePlayerPlays(library, true, theme)));

            // Theme music with none of its songs here falls back to the club's own, as the player does.
            Assert.Equal(1, StreamMusic.LeftOffCount(StreamMusic.TracksThePlayerPlays(library, true, new ThemeMusicSource("Pit Lane", []))));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        // Both callers and the player use the one rule.
        Assert.Contains("UnsafeSongs = StreamMusic.LeftOffCount(SongsThePlayerPlays()),", Source("MainForm.Stream.cs"));
        Assert.Contains("StreamMusic.LeftOffWords(SongsThePlayerPlays())", Source("MainForm.StreamSetup.cs"));
        Assert.Contains("StreamMusic.TracksThePlayerPlays(library, Settings.PlayThemeMusic == true, Theme)", Source("MusicPlayer.cs"));
    }

    // ---------------------------------------------------------------- helpers

    private static string Between(string text, string from, string to)
    {
        var start = text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, "missing: " + from);
        var end = text.IndexOf(to, start + from.Length, StringComparison.Ordinal);
        Assert.True(end >= 0, "missing after it: " + to);
        return text[start..end];
    }

    private static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);

            while (dir is not null && !System.IO.File.Exists(Path.Combine(dir.FullName, "check.cmd")))
            {
                dir = dir.Parent;
            }

            return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root");
        }
    }

    private static string Source(string fileName) =>
        System.IO.File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", fileName));
}
