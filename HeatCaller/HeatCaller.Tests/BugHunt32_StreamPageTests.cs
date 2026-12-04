using System.Reflection;
using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 32 (1 Dec 2026), the Stream page, fixer P:
/// P1 Be right back over a frozen or black camera keeps the Camera and OBS
///    light bad, and the Fixed line never says the race is on air under it;
/// P2 a double-click on Racing with Be right back on doesn't then ask
///    "You're live. Put Racing on air now?";
/// P3 the main button never takes a step that waits on Camera and OBS;
/// P4 a problem still open at Stop ends with the stream in "Problems tonight";
/// P5 the HeatCaller light on the line of lights follows its own changes;
/// P6 the going live strip's line and test list go at 6am.
/// </summary>
public sealed class BugHunt32_StreamPageTests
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

    [Theory]
    [InlineData(StreamChain.Picture.Frozen)]
    [InlineData(StreamChain.Picture.Black)]
    public void BugHunt32_P1_off_air_a_bad_picture_stays_bad_until_a_shot_shows_it_moving(StreamChain.Picture bad)
    {
        // Before: off air the picture became whatever the shots said, so Unknown, and the light went green.
        Assert.Equal(bad, StreamChain.PictureWhileNotShown(bad, StreamChain.Picture.Unknown));
        Assert.Equal(StreamChain.Picture.Moving, StreamChain.PictureWhileNotShown(bad, StreamChain.Picture.Moving));

        var light = StreamChain.CameraAndObs(Ready(T0) with { Picture = StreamChain.PictureWhileNotShown(bad, StreamChain.Picture.Unknown) }).Light;
        Assert.NotEqual(StreamChain.Light.Green, light);
    }

    [Fact]
    public void BugHunt32_P1_off_air_a_picture_that_was_fine_is_still_not_known()
    {
        Assert.Equal(StreamChain.Picture.Unknown, StreamChain.PictureWhileNotShown(StreamChain.Picture.Moving, StreamChain.Picture.Unknown));
        Assert.Equal(StreamChain.Picture.Unknown, StreamChain.PictureWhileNotShown(StreamChain.Picture.Unknown, StreamChain.Picture.Unknown));
    }

    [Fact]
    public void BugHunt32_P1_the_camera_watch_keeps_the_bad_picture_and_failing_shots_off_air()
    {
        var watch = Between(Source("MainForm.StreamSetup.cs"), "private async Task WatchCameraAsync(", "private string CameraHeldByNow()");
        var notShown = Between(watch, "if (cameraShown == false)", "var shot = await ObsSetup.CameraScreenshotAsync(obs, token);");
        Assert.Contains("StreamChain.PictureWhileNotShown((StreamChain.Picture)_cameraPicture,", notShown, StringComparison.Ordinal);
        Assert.Contains("if (notShown is not null)", notShown, StringComparison.Ordinal);
        Assert.DoesNotContain("_cameraWatch.Clear();\r\n            _cameraShotsFailed = 0;", notShown, StringComparison.Ordinal);
        Assert.DoesNotContain("_cameraWatch.Clear();\n            _cameraShotsFailed = 0;", notShown, StringComparison.Ordinal);
    }

    [Fact]
    public void BugHunt32_P1_the_fixed_line_says_be_right_back_is_still_on_air()
    {
        Assert.Equal("Be right back is still on air. Press Back to the race when you're ready.", StreamPageLayout.FixedSub(live: true, beRightBackOn: true));
        Assert.Equal("Racing is on air again.", StreamPageLayout.FixedSub(live: true, beRightBackOn: false));
        Assert.Equal("Go live when you're ready.", StreamPageLayout.FixedSub(live: false, beRightBackOn: true));

        // The page uses it, with Be right back's own state.
        Assert.Contains("StreamPageLayout.FixedSub(live, facts.BeRightBackOn)", Source("StreamPageControl.cs"), StringComparison.Ordinal);
    }

    // ================================================================ P2

    [Fact]
    public void BugHunt32_P2_a_scene_press_inside_the_be_right_back_hold_is_let_be()
    {
        var pressed = T0;
        Assert.False(StreamPageLayout.ScenePressCounts(pressed, pressed.AddSeconds(0.3)));
        Assert.True(StreamPageLayout.ScenePressCounts(pressed, pressed + StreamPageLayout.BeRightBackHold));
        Assert.True(StreamPageLayout.ScenePressCounts(null, pressed));
    }

    [Fact]
    public void BugHunt32_P2_racing_takes_be_right_back_off_through_its_press_and_the_question_waits_for_the_hold()
    {
        var scenes = Between(Source("MainForm.StreamPage.cs"), "private void OnSceneRequested(string scene)", "private void StreamPageTick(");
        var racing = Between(scenes, "if (scene == ObsSetupPlan.Racing && brb)", "return;");
        Assert.Contains("PressBeRightBack();", racing, StringComparison.Ordinal);
        Assert.DoesNotContain("Flow.ToggleBeRightBack();", racing, StringComparison.Ordinal);

        var hold = scenes.IndexOf("StreamPageLayout.ScenePressCounts(_brbPressedUtc, DateTime.UtcNow)", StringComparison.Ordinal);
        var ask = scenes.IndexOf("You're live. Put {scene} on air now?", StringComparison.Ordinal);
        Assert.True(hold >= 0 && ask > hold, "The hold must come before the question.");
    }

    // ================================================================ P3

    [Fact]
    public void BugHunt32_P3_with_obs_closed_the_main_button_is_obs_own_step_not_a_waiting_one()
    {
        var steps = new List<StreamPageLayout.FixStep>
        {
            new(StreamPageLayout.Row.CameraAndObs, "OBS isn't open on this laptop. Press Start OBS.", StreamChain.Fix.StartObs, true, null),
            new(StreamPageLayout.Row.Sound, "Turn on Stream sound.", StreamChain.Fix.TurnOnStreamSound, false, StreamPageLayout.Row.CameraAndObs),
        };

        // Before: "Turn on Stream sound", a step the guide itself said to leave until OBS was fixed.
        var main = StreamPageLayout.MainButtonFor(videoOn: true, live: false, beRightBackOn: false, steps, viewersSeeIt: false);
        Assert.Equal(StreamChain.Fix.StartObs, main.Fix);

        var setUp = steps.ToList();
        setUp[0] = setUp[0] with { Fix = StreamChain.Fix.SetUpObs, Words = "Press Set up OBS." };
        Assert.Equal(StreamChain.Fix.SetUpObs, StreamPageLayout.MainButtonFor(true, false, false, setUp, false).Fix);
    }

    [Fact]
    public void BugHunt32_P3_a_step_not_waiting_still_wins_as_before()
    {
        var steps = new List<StreamPageLayout.FixStep>
        {
            new(StreamPageLayout.Row.Upload, "Lower the quality.", StreamChain.Fix.LowerQuality, true, null),
            new(StreamPageLayout.Row.Sound, "Turn on Stream sound.", StreamChain.Fix.TurnOnStreamSound, false, null),
        };

        Assert.Equal(StreamChain.Fix.TurnOnStreamSound, StreamPageLayout.MainButtonFor(true, false, false, steps, false).Fix);
    }

    // ================================================================ P4

    private static IReadOnlyList<StreamPageLayout.RowLook> RowsWith(StreamPageLayout.Row bad, StreamChain.Fix fix) =>
        StreamPageLayout.Rows(StreamChain.For(Ready(T0)), new StreamPageLayout.GraphicsFacts(true, true, "Race night (auto)", true, 9, 16))
            .Select(r => r.Row == bad ? r with { Light = StreamChain.Light.Red, Fix = fix } : r with { Light = StreamChain.Light.Green, Fix = StreamChain.Fix.None })
            .ToList();

    [Fact]
    public void BugHunt32_P4_a_problem_still_open_at_stop_ends_with_the_stream()
    {
        var log = new StreamProblemLog();
        var camera = RowsWith(StreamPageLayout.Row.CameraAndObs, StreamChain.Fix.FindCameras);
        var allGreen = camera.Select(r => r with { Light = StreamChain.Light.Green, Fix = StreamChain.Fix.None }).ToList();

        log.Update(allGreen, T0, live: true);
        log.Update(camera, T0.AddMinutes(10), live: true);
        log.Update(camera, T0.AddMinutes(10).AddSeconds(10), live: true);

        // Stop two minutes after the cord came out; plugged back in twenty minutes later.
        log.Update(camera, T0.AddMinutes(12), live: false);
        log.Update(camera, T0.AddMinutes(20), live: false);
        log.Update(allGreen, T0.AddMinutes(32), live: false);

        var problem = Assert.Single(log.Problems);
        Assert.Equal(TimeSpan.FromMinutes(2), problem.EndUtc - problem.StartUtc);
        Assert.Equal(StreamProblemLog.StillWrongAtStop, problem.FixedBy);
        Assert.Equal("1 problem tonight: Camera and OBS 2:00 (still wrong when the stream stopped)", log.NightWords());
    }

    [Fact]
    public void BugHunt32_P4_still_wrong_at_the_next_go_live_it_is_listed_again_from_then()
    {
        var log = new StreamProblemLog();
        var camera = RowsWith(StreamPageLayout.Row.CameraAndObs, StreamChain.Fix.FindCameras);
        var allGreen = camera.Select(r => r with { Light = StreamChain.Light.Green, Fix = StreamChain.Fix.None }).ToList();

        log.Update(camera, T0, live: true);
        log.Update(camera, T0.AddSeconds(10), live: true);
        log.Update(camera, T0.AddMinutes(2), live: false);

        // A break of half an hour, then Go live again with the camera still out, fixed a minute in.
        log.Update(camera, T0.AddMinutes(32), live: true);
        log.Update(camera, T0.AddMinutes(32).AddSeconds(10), live: true);
        log.Update(allGreen, T0.AddMinutes(33), live: true);

        Assert.Equal(2, log.Problems.Count);
        Assert.Equal(TimeSpan.FromMinutes(2), log.Problems[0].EndUtc - log.Problems[0].StartUtc);
        Assert.Equal(T0.AddMinutes(32), log.Problems[1].StartUtc);
        Assert.Equal(TimeSpan.FromMinutes(1), log.Problems[1].EndUtc - log.Problems[1].StartUtc);
    }

    // ================================================================ P5

    [Fact]
    public void BugHunt32_P5_the_lights_key_changes_with_a_light_and_not_with_words()
    {
        var a = new List<StreamChain.Status> { new(StreamChain.LinkId.HeatCaller, "HeatCaller", StreamChain.Light.Amber, "slow") };
        var b = new List<StreamChain.Status> { new(StreamChain.LinkId.HeatCaller, "HeatCaller", StreamChain.Light.Green, "slow") };
        var c = new List<StreamChain.Status> { new(StreamChain.LinkId.HeatCaller, "HeatCaller", StreamChain.Light.Amber, "checked 4 s ago") };

        Assert.NotEqual(StreamPageLayout.LightsKey(a), StreamPageLayout.LightsKey(b));
        Assert.Equal(StreamPageLayout.LightsKey(a), StreamPageLayout.LightsKey(c));
    }

    [Fact]
    public void BugHunt32_P5_with_phones_amber_the_heatcaller_light_still_turns_green_again()
    {
        double? postSeconds = 5;

        OnPage((page, tick) =>
        {
            tick(TimeSpan.Zero);
            Assert.Contains("HeatCaller: Amber", Lights(page).AccessibleDescription);

            // HeatCaller's posts are quick again; the Drivers' phones row (amber) is unchanged.
            postSeconds = null;
            tick(TimeSpan.FromSeconds(1));
            Assert.Contains("HeatCaller: Green", Lights(page).AccessibleDescription);
        },
        now => Ready(now) with
        {
            Obs = StreamChain.ObsState.Streaming,
            OpenPieceSinceUtc = now.AddMinutes(-10),
            OpenPieceVideoId = "abc123",
            RelayPostSeconds = postSeconds,
        },
        Facts);
    }

    // ================================================================ P6

    [Fact]
    public void BugHunt32_P6_the_strip_goes_with_the_race_night_it_was_written_in()
    {
        var evening = new DateTime(2026, 12, 1, 22, 0, 0, DateTimeKind.Local).ToUniversalTime();
        var nextEvening = evening.AddHours(20);

        Assert.True(StreamPageLayout.StripKept(false, false, evening, evening.AddHours(2)));
        Assert.False(StreamPageLayout.StripKept(false, false, evening, nextEvening));

        // Never while a stream goes out or a run is working.
        Assert.True(StreamPageLayout.StripKept(true, false, evening, nextEvening));
        Assert.True(StreamPageLayout.StripKept(false, true, evening, nextEvening));
    }

    [Fact]
    public void BugHunt32_P6_the_tick_lets_last_nights_strip_go_through_the_flow()
    {
        var source = Source("MainForm.StreamSetup.cs");
        Assert.Contains("LetLastNightsStripGo(status.Streaming);", Between(source, "private void StreamSetupTick()", "UpdateStreamAlert("), StringComparison.Ordinal);

        var letGo = Between(source, "private void LetLastNightsStripGo(bool streaming)", "/// <summary>");
        Assert.Contains("StreamPageLayout.StripKept(", letGo, StringComparison.Ordinal);
        Assert.Contains("SayLive(string.Empty);", letGo, StringComparison.Ordinal);
        Assert.Contains("_testLines.Text = string.Empty;", letGo, StringComparison.Ordinal);
        Assert.Contains("_testLinkGrid.Visible = false;", letGo, StringComparison.Ordinal);

        // Each writer of the strip marks when.
        Assert.Contains("_stripWrittenUtc = DateTime.UtcNow;", Between(source, "private void ShowLiveWords(string words)", "private DateTime? _stripWrittenUtc;"), StringComparison.Ordinal);
        Assert.Contains("form._stripWrittenUtc = DateTime.UtcNow;", Between(source, "public void ShowTestLines(", "public void LookAtObsSoon()"), StringComparison.Ordinal);
    }

    [Fact]
    public void BugHunt32_PL1_the_strip_comes_off_once_its_night_is_over_and_nothing_is_left_on_it()
    {
        // Its night over, nothing left: off.
        Assert.True(StreamPageLayout.StripHides(kept: false, keyShown: false, chaptersShown: false));

        // Kept, or a key or Copy chapters still on it: up.
        Assert.False(StreamPageLayout.StripHides(kept: true, keyShown: false, chaptersShown: false));
        Assert.False(StreamPageLayout.StripHides(kept: false, keyShown: true, chaptersShown: false));
        Assert.False(StreamPageLayout.StripHides(kept: false, keyShown: false, chaptersShown: true));
    }

    [Fact]
    public void BugHunt32_PL1_last_nights_chapters_go_with_its_night_and_the_strip_is_looked_at_every_tick()
    {
        var source = Source("MainForm.StreamSetup.cs");
        var letGo = Between(source, "private void LetLastNightsStripGo(bool streaming)", "/// <summary>");

        // The Copy chapters a club not signed in is always offered at Stop goes with last night.
        var cleared = Between(letGo, "if (_stripWrittenUtc is not null && !kept)", "// Read from what was set");
        Assert.Contains("DropChapters();", cleared, StringComparison.Ordinal);

        // The hiding is outside the once-only clearing, so the strip still comes off when the key or the button goes later.
        var hide = letGo[letGo.IndexOf("// Read from what was set", StringComparison.Ordinal)..];
        Assert.Contains("StreamPageLayout.StripHides(kept, _keyText.Text.Length > 0, _copyChaptersShown)", hide, StringComparison.Ordinal);
        Assert.Contains("card.Visible = false;", hide, StringComparison.Ordinal);

        // Kept is worked out every tick, not only while something was written.
        Assert.DoesNotContain("if (_stripWrittenUtc is null\n", letGo.Replace("\r", string.Empty), StringComparison.Ordinal);
    }

    // ================================================================ rigs

    private static SignalPathControl Lights(StreamPageControl page) =>
        (SignalPathControl)typeof(StreamPageControl).GetField("_lights", Private)!.GetValue(page)!;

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
