using System.Reflection;
using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 31 (1 Dec 2026), the Stream page, fixer P:
/// P1 the second click of a double-click on Be right back, landing after the
///    draw made the main button Stop, doesn't ask to stop the stream;
/// P2 a Stream ended line from an earlier race night (6am to 6am) is let go;
/// P3 after Stop, Stream ended and the night's problem list stay on top even
///    with a light amber or red, the fix steps under them;
/// P4 a fix is credited to the row that showed it in the night's list;
/// P5 a problem from before going live counts in the night's list from
///    going live, not from when its light first went wrong;
/// P6 last night's Stream ended line never sits over "No problems tonight."
///    the next day (the same let-go as P2).
/// </summary>
public sealed class BugHunt31_StreamPageTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly DateTime T0 = new(2026, 12, 1, 19, 0, 0, DateTimeKind.Utc);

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

    private static StreamPageControl.PageFacts Facts() => new()
    {
        Graphics = new StreamPageLayout.GraphicsFacts(true, true, "Race night (auto)", true, 9, 16),
        SavedSteps = StreamPageLayout.AllSteps.Select(s => s.ToString()).ToList(),
        YouTubeChosen = true,
        Tested = true,
    };

    // ================================================================ P1

    [Fact]
    public void BugHunt31_P1_a_main_button_stop_inside_the_be_right_back_hold_is_let_be()
    {
        var pressed = T0;

        // The second click of a double-click, after the draw turned the main button into Stop.
        Assert.False(StreamPageLayout.MainStopPressCounts(pressed, pressed.AddSeconds(0.4)));
        Assert.False(StreamPageLayout.MainStopPressCounts(pressed, pressed.AddSeconds(1.2)));

        // Past the hold, or Be right back never pressed: Stop asks as always.
        Assert.True(StreamPageLayout.MainStopPressCounts(pressed, pressed + StreamPageLayout.BeRightBackHold));
        Assert.True(StreamPageLayout.MainStopPressCounts(null, pressed));
    }

    [Fact]
    public void BugHunt31_P1_the_main_buttons_stop_goes_through_the_hold()
    {
        var stop = Between(Source("MainForm.StreamPage.cs"), "case StreamPageLayout.MainAction.Stop:", "break;");
        Assert.Contains("StreamPageLayout.MainStopPressCounts(_brbPressedUtc, DateTime.UtcNow)", stop);
        Assert.Contains("StreamStop(null);", stop);
    }

    // ================================================================ P2, P6

    [Fact]
    public void BugHunt31_P2_the_stream_ended_line_goes_with_the_race_night_it_was_written_in()
    {
        var ended = new DateTime(2026, 11, 30, 22, 30, 0, DateTimeKind.Local).ToUniversalTime();

        // The same race night, after midnight (it runs 6am to 6am): kept.
        var lateSameNight = new DateTime(2026, 12, 1, 2, 0, 0, DateTimeKind.Local).ToUniversalTime();
        Assert.True(StreamPageLayout.EndedWordsKept(streaming: false, stopAsked: false, ended, lateSameNight));

        // The next evening with HeatCaller left open: let go.
        var nextEvening = new DateTime(2026, 12, 1, 18, 0, 0, DateTimeKind.Local).ToUniversalTime();
        Assert.False(StreamPageLayout.EndedWordsKept(streaming: false, stopAsked: false, ended, nextEvening));

        // Streaming again: not the one that ended (as before).
        Assert.False(StreamPageLayout.EndedWordsKept(streaming: true, stopAsked: false, ended, lateSameNight));

        // A Stop pressed again and still ending: kept until it has.
        Assert.True(StreamPageLayout.EndedWordsKept(streaming: true, stopAsked: true, ended, lateSameNight));
    }

    [Fact]
    public void BugHunt31_P2_the_page_notes_when_the_stream_ended_and_lets_the_line_go_by_the_night()
    {
        var facts = Between(Source("MainForm.StreamPage.cs"), "private StreamPageControl.PageFacts StreamPageFacts()", "return new StreamPageControl.PageFacts");
        Assert.Contains("_streamEndedUtc = endedUtc;", facts);
        Assert.Contains("StreamPageLayout.EndedWordsKept(streaming, _stopAsked, _streamEndedUtc, DateTime.UtcNow)", facts);
        Assert.DoesNotContain("else if (streaming && !_stopAsked && _streamEndedWords.Length > 0)", facts);
    }

    [Fact]
    public void BugHunt31_P6_the_night_line_says_no_problems_only_when_there_were_none()
    {
        Assert.Equal("No problems tonight.", StreamPageLayout.NightLine(string.Empty));
        Assert.Equal("1 problem tonight: Upload 0:40", StreamPageLayout.NightLine("1 problem tonight: Upload 0:40"));
    }

    // ================================================================ P3

    [Fact]
    public void BugHunt31_P3_stream_ended_and_the_nights_list_stay_on_top_with_obs_closed_after_stop()
    {
        var ended = "Ran 2:14:05 · most watching 37";

        OnPage((page, tick) =>
        {
            // OBS closed after Stop: Camera and OBS goes red, past its grace.
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));
            tick(TimeSpan.FromSeconds(1));

            Assert.Equal("Stream ended", Text(page, "_guideTitle"));
            var sub = Text(page, "_guideSub");
            Assert.Contains(ended, sub);
            Assert.Contains("No problems tonight.", sub);
            Assert.Contains("1 thing needs you before going live", sub);

            // The fix step is still there, under it.
            Assert.Contains("OBS isn't open on this laptop", Text(page, "_fixWords", 0));

            // Go live pressed (the line let go): the fix guide as before.
            ended = string.Empty;
            tick(TimeSpan.FromSeconds(1));
            Assert.Equal("1 thing needs you before going live", Text(page, "_guideTitle"));
        },
        now => Ready(now) with { Obs = StreamChain.ObsState.NotAnswering, ObsRunningHere = false },
        () => Facts() with { EndedWords = ended });
    }

    [Fact]
    public void BugHunt31_P3_the_line_under_stream_ended_says_how_it_went_then_what_needs_the_director()
    {
        var nl = Environment.NewLine;
        Assert.Equal("Ran 1:00:00" + nl + "No problems tonight." + nl + "2 things need you before going live:",
            StreamPageLayout.EndedGuideSub("Ran 1:00:00", string.Empty, 2, string.Empty));
        Assert.Equal("Ran 1:00:00" + nl + "1 problem tonight: Upload 0:40",
            StreamPageLayout.EndedGuideSub("Ran 1:00:00", "1 problem tonight: Upload 0:40", 0, "Each step ticks off as it turns green."));
    }

    // ================================================================ lookback PL1

    [Fact]
    public void BugHunt31_PL1_under_stream_ended_the_fix_guides_own_line_still_says_what_fix_all_does()
    {
        var nl = Environment.NewLine;
        var fixAll = new StreamPageLayout.MainButton("Fix all", StreamPageLayout.MainAction.FixAll);

        // Before: "...2 things need you before going live:" and nothing about the Fix all button.
        Assert.Equal("Ran 1:00:00" + nl + "No problems tonight." + nl + "2 things need you before going live:" + nl
            + "Fix all does them in order and stops only if one needs you.",
            StreamPageLayout.EndedGuideSub("Ran 1:00:00", string.Empty, 2, StreamPageLayout.FixGuideSub(false, fixAll)));
    }

    [Fact]
    public void BugHunt31_PL1_on_the_page_after_stop_the_fix_guides_line_follows_stream_ended()
    {
        var ended = "Ran 2:14:05 · most watching 37";

        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            tick(TimeSpan.FromSeconds(6));
            tick(TimeSpan.FromSeconds(1));

            Assert.Equal("Stream ended", Text(page, "_guideTitle"));
            var sub = Text(page, "_guideSub");
            Assert.EndsWith(":" + Environment.NewLine + StreamPageLayout.FixGuideSub(false, page.MainShown), sub);
            Assert.Contains("Each step ticks off as it turns green.", sub);
        },
        now => Ready(now) with { Obs = StreamChain.ObsState.NotAnswering, ObsRunningHere = false },
        () => Facts() with { EndedWords = ended });
    }

    // ================================================================ P4

    private static IReadOnlyList<StreamPageLayout.RowLook> RowsWith(StreamPageLayout.Row bad, StreamChain.Fix fix) =>
        StreamPageLayout.Rows(StreamChain.For(Ready(T0)), new StreamPageLayout.GraphicsFacts(true, true, "Race night (auto)", true, 9, 16))
            .Select(r => r.Row == bad ? r with { Light = StreamChain.Light.Red, Fix = fix } : r with { Light = StreamChain.Light.Green, Fix = StreamChain.Fix.None })
            .ToList();

    [Theory]
    [InlineData("YouTube", "GoLiveAgain")]
    [InlineData("Upload", "GoLiveAgain")]
    [InlineData("Upload", "UseClubStreamKey")]
    [InlineData("CameraAndObs", "LowerQuality")]
    [InlineData("YouTube", "LowerQuality")]
    [InlineData("Phones", "LowerQuality")]
    public void BugHunt31_P4_a_fix_goes_to_the_row_showing_it(string rowName, string fixName)
    {
        var row = Enum.Parse<StreamPageLayout.Row>(rowName);
        var fix = Enum.Parse<StreamChain.Fix>(fixName);
        Assert.Equal(row, StreamPageLayout.RowForFix(RowsWith(row, fix), fix));
    }

    [Fact]
    public void BugHunt31_P4_with_no_row_showing_it_a_fix_goes_where_it_usually_belongs()
    {
        Assert.Equal(StreamPageLayout.Row.Sound, StreamPageLayout.RowForFix([], StreamChain.Fix.TurnOnStreamSound));
        Assert.Equal(StreamPageLayout.Row.Upload, StreamPageLayout.RowForFix([], StreamChain.Fix.LowerQuality));
        Assert.Equal(StreamPageLayout.Row.CameraAndObs, StreamPageLayout.RowForFix([], StreamChain.Fix.StartObs));

        // A green row with the fix on it isn't the one that needed it.
        var green = RowsWith(StreamPageLayout.Row.CameraAndObs, StreamChain.Fix.StartObs)
            .Select(r => r with { Light = StreamChain.Light.Green, Fix = StreamChain.Fix.LowerQuality }).ToList();
        Assert.Equal(StreamPageLayout.Row.Upload, StreamPageLayout.RowForFix(green, StreamChain.Fix.LowerQuality));
    }

    [Fact]
    public void BugHunt31_P4_go_live_after_youtube_ended_it_is_written_against_youtube()
    {
        var log = new StreamProblemLog();
        var youTubeEnded = RowsWith(StreamPageLayout.Row.YouTube, StreamChain.Fix.GoLiveAgain);
        var allGreen = RowsWith(StreamPageLayout.Row.YouTube, StreamChain.Fix.None).Select(r => r with { Light = StreamChain.Light.Green }).ToList();

        log.Update(youTubeEnded, T0, live: true);
        log.Update(youTubeEnded, T0.AddSeconds(10), live: true);
        log.Fixing(StreamPageLayout.RowForFix(youTubeEnded, StreamChain.Fix.GoLiveAgain), "Go live");
        log.Update(allGreen, T0.AddSeconds(40), live: true);

        var problem = Assert.Single(log.Problems);
        Assert.Equal(StreamPageLayout.Row.YouTube, problem.Row);
        Assert.Equal("Go live", problem.FixedBy);
    }

    [Fact]
    public void BugHunt31_P4_the_page_looks_the_row_up_from_the_rows_shown()
    {
        var rowOf = Between(Source("MainForm.StreamPage.cs"), "StreamPageLayout.Row RowOf(", "private void OnSceneRequested(");
        Assert.Contains("StreamPageLayout.RowForFix(_streamPage?.RowsShown ?? [], fix)", rowOf);
    }

    // ================================================================ P5

    [Fact]
    public void BugHunt31_P5_a_problem_from_before_going_live_counts_from_going_live()
    {
        var log = new StreamProblemLog();
        var upload = RowsWith(StreamPageLayout.Row.Upload, StreamChain.Fix.LowerQuality);
        var allGreen = upload.Select(r => r with { Light = StreamChain.Light.Green, Fix = StreamChain.Fix.None }).ToList();

        // Amber from setup at 5 PM, not live.
        log.Update(upload, T0.AddHours(-2), live: false);
        log.Update(upload, T0.AddHours(-1), live: false);
        Assert.Empty(log.Problems);

        // Live at 7 PM, fixed a minute in.
        log.Update(upload, T0, live: true);
        log.Update(upload, T0.AddSeconds(10), live: true);
        log.Update(allGreen, T0.AddMinutes(1), live: true);

        var problem = Assert.Single(log.Problems);
        Assert.Equal(T0, problem.StartUtc);
        Assert.Equal(TimeSpan.FromMinutes(1), problem.EndUtc - problem.StartUtc);
    }

    [Fact]
    public void BugHunt31_P5_a_problem_that_starts_on_air_still_counts_from_when_it_went_wrong()
    {
        var log = new StreamProblemLog();
        var upload = RowsWith(StreamPageLayout.Row.Upload, StreamChain.Fix.LowerQuality);
        var allGreen = upload.Select(r => r with { Light = StreamChain.Light.Green, Fix = StreamChain.Fix.None }).ToList();

        log.Update(allGreen, T0, live: true);
        log.Update(upload, T0.AddMinutes(10), live: true);
        log.Update(upload, T0.AddMinutes(10).AddSeconds(6), live: true);

        Assert.Equal(T0.AddMinutes(10), Assert.Single(log.Problems).StartUtc);
    }

    // ================================================================ rigs

    private static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(x => All(x).Prepend(x));

    private static string Text(StreamPageControl page, string field) =>
        ((Label)typeof(StreamPageControl).GetField(field, Private)!.GetValue(page)!).Text;

    private static string Text(StreamPageControl page, string field, int index) =>
        ((Label[])typeof(StreamPageControl).GetField(field, Private)!.GetValue(page)!)[index].Text;

    /// <summary>The page on a window thread, with made-up facts; the second argument moves the clock and draws.</summary>
    private static void OnPage(Action<StreamPageControl, Action<TimeSpan>> act, Func<DateTime, StreamChain.Input> input, Func<StreamPageControl.PageFacts> facts)
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                // After the page's first minute (its longer start-up grace).
                var now = DateTime.UtcNow.AddMinutes(5);
                using var page = new StreamPageControl();
                page.UtcNow = () => now;
                page.InputSource = () => input(now);
                page.FactsSource = facts;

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
