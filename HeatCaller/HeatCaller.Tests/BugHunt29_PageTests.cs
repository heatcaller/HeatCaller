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
        var live = StreamPageLayout.Main(true, live: true, beRightBackOn: false, steps, viewersSeeIt: false);
        Assert.Equal(StreamPageLayout.MainAction.Stop, live.Action);
        Assert.DoesNotContain("in order", StreamPageLayout.FixGuideSub(false, live));
        Assert.Contains("in order", StreamPageLayout.FixGuideSub(false, StreamPageLayout.Main(true, live: false, false, steps, false)));
    }

    // ---------------------------------------------------------------- P3

    [Fact]
    public void P3_Paste_the_password_opens_the_connect_info_box_not_the_web_page()
    {
        var stream = Source("MainForm.Stream.cs");
        var fix = Between(stream, "private void OnStreamFix(StreamChain.Fix fix)", "OnStreamSetupFix(fix);");
        var password = Between(fix, "case StreamChain.Fix.CopyObsPasswordAgain:", "break;");
        Assert.Contains("FocusObsPasteBox();", password);
        Assert.DoesNotContain("OpenGuide", password);

        // How? still opens the help page.
        Assert.Contains("AppSupport.OpenGuide(", Between(fix, "case StreamChain.Fix.OpenObsHelp:", "break;"));

        // The row and Advanced open before the keyboard goes in: a hidden box takes none.
        var focus = Between(stream, "private void FocusObsPasteBox()", "/// <summary>A fix button beside");
        var opened = focus.IndexOf("page.OpenRowFromOutside(StreamPageLayout.Row.CameraAndObs);", StringComparison.Ordinal);
        var advanced = focus.IndexOf("_obsAdvanced.Visible = true;", StringComparison.Ordinal);
        var keyboard = focus.IndexOf("_txtObsPaste.Focus()", StringComparison.Ordinal);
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
        var yes = Between(stop, "if (await Flow.StopStreamAsync(ct))", "_streamStoppedOnPurpose = true;");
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
        Assert.Contains("Show(GoLiveButton, StreamPageLayout.SmallGoLiveShown(input.VideoOn, live, main));", Source("StreamPageControl.cs"));
    }

    // ---------------------------------------------------------------- P8

    [Fact]
    public void P8_The_directors_own_stop_lets_the_strips_red_go_once_obs_stops()
    {
        // Live: latched.
        var s = StreamAlert.WentLiveThisRun(false, streaming: true, stoppedOnPurpose: false, newRaceNight: false);
        Assert.True(s.WentLive);

        // Stop pressed and went ahead; OBS still sends through the pause.
        s = StreamAlert.WentLiveThisRun(s.WentLive, streaming: true, stoppedOnPurpose: true, newRaceNight: false);
        Assert.True(s.WentLive);
        Assert.True(s.StoppedOnPurpose);

        // OBS has stopped: let go, and the stop is used up.
        s = StreamAlert.WentLiveThisRun(s.WentLive, streaming: false, s.StoppedOnPurpose, newRaceNight: false);
        Assert.False(s.WentLive);
        Assert.False(s.StoppedOnPurpose);

        // So closing OBS afterwards shows no red strip on Race Control.
        IReadOnlyList<StreamChain.Status> red = [new(StreamChain.LinkId.CameraAndObs, "Camera and OBS", StreamChain.Light.Red, "OBS isn't open.")];
        Assert.Null(StreamAlert.For(red, true, live: false, s.WentLive, onStreamPage: false));

        // A stream that dropped by itself keeps it: that red is what the director has to see.
        var dropped = StreamAlert.WentLiveThisRun(true, streaming: false, stoppedOnPurpose: false, newRaceNight: false);
        Assert.True(dropped.WentLive);
        Assert.NotNull(StreamAlert.For(red, true, live: false, dropped.WentLive, onStreamPage: false));

        // And 6am lets it go too.
        Assert.False(StreamAlert.WentLiveThisRun(true, streaming: false, stoppedOnPurpose: false, newRaceNight: true).WentLive);

        // The window ticks it through the rule, and a Stop that went ahead notes it.
        Assert.Contains("StreamAlert.WentLiveThisRun(", Source("MainForm.StreamAlert.cs"));
        Assert.DoesNotContain("_streamWentLiveThisRun |= streaming;", Source("MainForm.StreamAlert.cs"));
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
