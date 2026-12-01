using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 28 (30 Nov 2026), the Stream page: a Stop during Go live's wait
/// on YouTube (page-1), Stop trying's words after Fix all (page-2), Fix all
/// only offered for fixes it really does (page-3), and a light clicked while
/// the Studio is open (page-4).
/// </summary>
public sealed class BugHunt28_PageTests
{
    private static readonly DateTime T0 = new(2026, 11, 30, 19, 0, 0, DateTimeKind.Utc);

    private static DateTime At(double seconds) => T0.AddSeconds(seconds);

    /// <summary>Go live's work over, waiting on YouTube to show the stream (the tail).</summary>
    private static StreamRunTracker InTheTail(Action<StreamRun.Id>? learned = null)
    {
        var run = new StreamRunTracker();

        if (learned is not null)
        {
            run.Learned += (id, _) => learned(id);
        }

        run.Start(StreamPageLayout.LongRun.GoLive, At(0));
        run.Report(new StreamRun.Report(StreamRun.Id.ObsSends, StreamRun.State.Running), At(0));
        run.Report(new StreamRun.Report(StreamRun.Id.YouTubeShows, StreamRun.State.Running), At(2));
        run.End(At(2));
        Assert.True(run.Tail);
        return run;
    }

    // ---------------------------------------------------------------- page-1

    [Fact]
    public void Hunt28_page1_a_stop_in_the_tail_ends_it_quietly_with_nothing_left_on_the_line()
    {
        var learnedYouTube = false;
        var run = InTheTail(id => learnedYouTube |= id == StreamRun.Id.YouTubeShows);

        run.TailDropped(At(15));

        Assert.False(run.Tail);
        Assert.False(run.Working);
        Assert.Equal(StreamRun.State.Done, run.Outcome);
        Assert.Equal(At(15), run.EndedUtc);
        Assert.Equal(string.Empty, run.Current!.Words);
        Assert.False(learnedYouTube, "a stopped stream's wait is not YouTube's usual time");

        // The minute's limit later says nothing about a stream that was stopped.
        run.TailOver(shown: false, At(62));
        Assert.Equal(StreamRun.State.Done, run.Outcome);
        Assert.NotEqual(StreamRun.YouTubeNotShownYet, run.Current!.Words);

        // Nothing is drawn: no amber line, no light needing the director.
        Assert.Equal(StreamWaitLook.Look.Nothing, StreamWaitLook.At(run, At(20), null, motion: true));
        Assert.Equal(StreamWaitLook.Look.Nothing, StreamWaitLook.At(run, At(70), null, motion: true));
    }

    [Fact]
    public void Hunt28_page1_obs_no_longer_sending_ends_the_tail_only_once_it_was_seen_sending()
    {
        var run = InTheTail();

        // OBS asked to start but not yet showing as sending: still waiting.
        run.TailWatchObs(obsStreaming: false, At(3));
        Assert.True(run.Tail);

        run.TailWatchObs(obsStreaming: true, At(5));
        Assert.True(run.Tail);

        // Stopped in OBS (or OBS failed): the wait ends quietly.
        run.TailWatchObs(obsStreaming: false, At(20));
        Assert.False(run.Tail);
        Assert.Equal(StreamRun.State.Done, run.Outcome);

        // A new run starts afresh: not seen sending yet.
        run.Start(StreamPageLayout.LongRun.GoLive, At(100));
        run.Report(new StreamRun.Report(StreamRun.Id.YouTubeShows, StreamRun.State.Running), At(101));
        run.End(At(101));
        run.TailWatchObs(obsStreaming: false, At(102));
        Assert.True(run.Tail);
    }

    [Fact]
    public void Hunt28_page1_tail_dropped_does_nothing_outside_the_tail()
    {
        var run = new StreamRunTracker();
        run.Start(StreamPageLayout.LongRun.GoLive, At(0));
        run.Report(new StreamRun.Report(StreamRun.Id.StartObs, StreamRun.State.Running), At(0));

        // Still working: a Stop doesn't end Go live's work here.
        run.TailDropped(At(1));
        run.TailWatchObs(obsStreaming: false, At(1));
        Assert.True(run.Working);
        Assert.Null(run.EndedUtc);

        // A run that ended waiting on the person stays as it ended.
        run.Report(new StreamRun.Report(StreamRun.Id.StartObs, StreamRun.State.Person, "Open OBS."), At(2));
        run.End(At(2));
        run.TailDropped(At(3));
        Assert.Equal(StreamRun.State.Person, run.Outcome);
    }

    [Fact]
    public void Hunt28_page1_the_page_ends_the_wait_when_obs_stops_sending()
    {
        var obs = StreamChain.ObsState.Streaming;

        OnPage(page =>
        {
            var now = At(0);
            page.UtcNow = () => now;
            page.InputSource = () => Ready(now) with { Obs = obs };

            // Bug hunt 28 lookback: OBS, still connected, says its stream stopped.
            var facts = page.FactsSource!;
            page.FactsSource = () => facts() with { ObsSaidStreamStopped = obs == StreamChain.ObsState.Connected };
            var changed = 0;
            page.Run.Changed += () => changed++;

            page.RunStarted(StreamPageLayout.LongRun.GoLive);
            page.RunReport(new StreamRun.Report(StreamRun.Id.YouTubeShows, StreamRun.State.Running));
            page.RunEnded();

            now = At(5);
            page.Redraw();
            Assert.True(page.Run.Tail);

            obs = StreamChain.ObsState.Connected;
            now = At(15);
            changed = 0;
            page.Redraw();

            Assert.False(page.Run.Tail);
            Assert.Equal(StreamRun.State.Done, page.Run.Outcome);
            Assert.True(changed > 0, "the sidebar's working dot is told");

            // The Stop press's own path ends it too.
            page.RunStarted(StreamPageLayout.LongRun.GoLive);
            page.RunReport(new StreamRun.Report(StreamRun.Id.YouTubeShows, StreamRun.State.Running));
            page.RunEnded();
            Assert.True(page.Run.Tail);
            page.RunTailDropped();
            Assert.False(page.Run.Tail);
            Assert.Equal(StreamRun.State.Done, page.Run.Outcome);
        });
    }

    [Fact]
    public void Hunt28_page1_a_stop_that_went_ahead_ends_the_wait_on_youtube()
    {
        var stop = Between(Source("MainForm.StreamPage.cs"), "case StreamPageLayout.MainAction.Stop:", "/// <summary>The row a fix belongs to");
        var yes = Between(stop, "if (await Flow.StopStreamAsync(ct))", "_ytEnded = null;");
        Assert.Contains("_streamPage?.RunTailDropped();", yes);
    }

    // ---------------------------------------------------------------- page-2

    [Fact]
    public void Hunt28_page2_stop_trying_after_fix_all_never_says_to_press_go_live()
    {
        var fixAll = StreamPageLayout.StoppedTryingWords(StreamPageLayout.LongRun.FixAll);

        Assert.Equal("Stopped. Everything done so far stays done, and nothing went live: press the Fix button again to carry on.", fixAll);
        Assert.DoesNotContain("Go live", fixAll);

        // Go live's words are as they were.
        Assert.Equal(StreamNightFlow.StoppedTryingWords, StreamPageLayout.StoppedTryingWords(StreamPageLayout.LongRun.GoLive));

        // Fix both and Fix all both start "Fix", so "the Fix button" names either.
        var steps = new List<StreamPageLayout.FixStep>
        {
            new(StreamPageLayout.Row.CameraAndObs, "OBS isn't open", StreamChain.Fix.StartObs, true, null),
            new(StreamPageLayout.Row.Graphics, "server", StreamChain.Fix.StartWebServer, true, null),
        };
        Assert.StartsWith("Fix ", StreamPageLayout.MainButtonFor(true, false, false, steps, false).Text);
        Assert.StartsWith("Fix ", StreamPageLayout.MainButtonFor(true, false, false, [.. steps, steps[1] with { Row = StreamPageLayout.Row.Upload }], false).Text);

        // The catch picks the words by the run that stopped.
        var main = Between(Source("MainForm.StreamPage.cs"), "catch (StreamStoppedTrying)", "finally");
        Assert.Contains("StreamPageLayout.StoppedTryingWords(what)", main);
        Assert.DoesNotContain("StreamNightFlow.StoppedTryingWords", main);
    }

    // ---------------------------------------------------------------- page-3

    [Theory]
    [InlineData(StreamChain.Fix.RestartCamera)]
    [InlineData(StreamChain.Fix.CheckLinkAgain)]
    public void Hunt28_page3_fix_all_is_not_offered_for_fixes_it_never_does(StreamChain.Fix fix)
    {
        Assert.False(StreamPageLayout.FixesItself(fix));

        // The lens cap on and the phone pages server off: the camera's own fix first, not "Fix both".
        IReadOnlyList<StreamPageLayout.RowLook> rows = StreamPageLayout.AllRows
            .Select(r => r == StreamPageLayout.Row.CameraAndObs ? Look(r, StreamChain.Light.Amber, fix)
                : r == StreamPageLayout.Row.Graphics ? Look(r, StreamChain.Light.Red, StreamChain.Fix.StartWebServer)
                : Look(r, StreamChain.Light.Green))
            .ToList();
        var steps = StreamPageLayout.FixSteps(rows, _ => true, obsItselfWrong: false);
        var main = StreamPageLayout.MainButtonFor(true, false, false, steps, false);

        Assert.Equal(2, steps.Count);
        Assert.NotEqual(StreamPageLayout.MainAction.FixAll, main.Action);
        Assert.Equal(StreamPageLayout.MainAction.Fix, main.Action);
        Assert.Equal(fix, main.Fix);
    }

    [Theory]
    [InlineData(StreamChain.Fix.StartObs)]
    [InlineData(StreamChain.Fix.SetUpObs)]
    [InlineData(StreamChain.Fix.StartWebServer)]
    [InlineData(StreamChain.Fix.FindCameras)]
    public void Hunt28_page3_the_fixes_fix_all_does_are_still_offered(StreamChain.Fix fix)
    {
        Assert.True(StreamPageLayout.FixesItself(fix));
    }

    private static StreamPageLayout.RowLook Look(StreamPageLayout.Row row, StreamChain.Light light, StreamChain.Fix fix = StreamChain.Fix.None) =>
        new(row, StreamPageLayout.RowName(row), light, row + " words", fix);

    // ---------------------------------------------------------------- page-4

    [Fact]
    public void Hunt28_page4_a_light_clicked_with_the_studio_open_closes_it_and_shows_the_row()
    {
        OnPage(page =>
        {
            page.InputSource = () => Ready(DateTime.UtcNow);
            page.StudioClosed += page.HideStudio;
            page.ShowStudio(new Panel(), 400);
            Assert.True(page.StudioShown);

            page.OpenRowForLink(StreamChain.LinkId.YouTube);

            Assert.False(page.StudioShown);
            Assert.Equal(StreamPageLayout.RowForLink(StreamChain.LinkId.YouTube), page.OpenRow);
        });
    }

    [Fact]
    public void Hunt28_page4_a_light_clicked_with_a_studio_that_stays_open_changes_nothing()
    {
        OnPage(page =>
        {
            page.InputSource = () => Ready(DateTime.UtcNow);
            page.ShowStudio(new Panel(), 400);
            var before = page.OpenRow;

            page.OpenRowForLink(StreamChain.LinkId.YouTube);

            Assert.True(page.StudioShown);
            Assert.Equal(before, page.OpenRow);

            // Back to the stream: no row was opened behind the Studio.
            page.HideStudio();
            Assert.Equal(before, page.OpenRow);
        });
    }

    // ---------------------------------------------------------------- the page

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
