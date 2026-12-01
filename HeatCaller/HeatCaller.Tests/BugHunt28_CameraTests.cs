namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 28 (30 Nov 2026), the camera:
/// #1 a camera OBS isn't showing (Be right back up) reads moving when its
///    picture changes, so HeatCaller's own Be right back puts the race back;
/// #2 before going live, OBS opened on That's it for tonight goes to
///    Starting soon once, so the camera checks run;
/// #3 only a known camera app holds back the auto restart, and no browser
///    is blamed while HeatCaller's own finish camera page is open;
/// #4 Go live's Start OBS wait says what the link found;
/// #5 "USB2.0 HD UVC WebCam" is the laptop's own camera.
/// Pure rules only, plus a few source pins for the wiring.
/// </summary>
public sealed class BugHunt28_CameraTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 19, 0, 0, DateTimeKind.Utc);

    private static CameraFrame Frame(byte level, int seed = 0)
    {
        var luma = new byte[32 * 18];

        for (var i = 0; i < luma.Length; i++)
        {
            luma[i] = (byte)(level + ((i * 7 + seed * 13) % 40));
        }

        return new CameraFrame(32, 18, luma);
    }

    // ================================================================ #1 a camera OBS isn't showing

    [Fact]
    public void A1_A_changing_picture_from_a_camera_not_shown_reads_moving_and_puts_the_race_back()
    {
        var picture = StreamWiring.NotShownPicture(Frame(80, 1), Now.AddSeconds(-5), Frame(80, 2), Now);
        Assert.Equal(StreamChain.Picture.Moving, picture);

        // Before: always Unknown here, so HeatCaller's own Be right back never came off by itself.
        Assert.True(StreamPageLayout.BackToTheRaceByItself(beRightBackOn: true, heatCallerPutItOn: true, picture));
    }

    [Fact]
    public void A1_The_same_picture_twice_black_or_no_shot_stays_not_known_never_frozen_or_black()
    {
        Assert.Equal(StreamChain.Picture.Unknown, StreamWiring.NotShownPicture(Frame(80, 1), Now.AddSeconds(-5), Frame(80, 1), Now));
        Assert.Equal(StreamChain.Picture.Unknown, StreamWiring.NotShownPicture(Frame(0), Now.AddSeconds(-5), new CameraFrame(32, 18, new byte[32 * 18]), Now));
        Assert.Equal(StreamChain.Picture.Unknown, StreamWiring.NotShownPicture(null, null, Frame(80, 2), Now));
        Assert.Equal(StreamChain.Picture.Unknown, StreamWiring.NotShownPicture(Frame(80, 1), Now.AddSeconds(-5), null, Now));
        Assert.False(StreamPageLayout.BackToTheRaceByItself(true, true, StreamChain.Picture.Unknown));
    }

    [Fact]
    public void A1_A_shot_from_long_ago_proves_nothing()
    {
        // A second Be right back must not be judged against a shot from the first one.
        Assert.Equal(StreamChain.Picture.Unknown, StreamWiring.NotShownPicture(Frame(80, 1), Now.AddMinutes(-3), Frame(80, 2), Now));
        Assert.Equal(StreamChain.Picture.Moving, StreamWiring.NotShownPicture(Frame(80, 1), Now - StreamWiring.NotShownShotsApart, Frame(80, 2), Now));
    }

    [Fact]
    public void A1_The_watch_takes_a_shot_when_the_camera_is_not_shown_and_forgets_it_when_shown()
    {
        var watch = Between(Source("MainForm.StreamSetup.cs"), "private async Task WatchCameraAsync(", "private string CameraHeldByNow()");
        var notShown = Between(watch, "if (cameraShown == false)", "var shot = await ObsSetup.CameraScreenshotAsync(obs, token);");
        Assert.Contains("StreamWiring.NotShownPicture(earlier, earlierUtc, notShown, takenUtc)", notShown, StringComparison.Ordinal);
        Assert.Contains("_cameraWatch.Clear();", notShown, StringComparison.Ordinal);
        Assert.Contains("_cameraShotsFailed = 0;", notShown, StringComparison.Ordinal);
        Assert.Contains("(_notShownFrame, _notShownUtc) = (null, null);", watch, StringComparison.Ordinal);
    }

    // ================================================================ #2 Starting soon before going live

    private static bool PreLive(string? scene, bool done = false, bool known = true, bool streaming = false, bool recording = false,
        bool brb = false, bool autoBrb = false, bool started = false, bool longRun = false) =>
        StreamWiring.PreLiveShowsStartingSoon(done, known, streaming, recording, scene, brb, autoBrb, started, longRun);

    [Fact]
    public void A2_OBS_opened_on_last_nights_closing_card_goes_to_Starting_soon()
    {
        Assert.True(PreLive(ObsSetupPlan.ThatsIt));
        Assert.True(PreLive(ObsSetupPlan.BeRightBack));
    }

    [Fact]
    public void A2_Never_live_recording_held_twice_or_after_tonights_own_stop()
    {
        Assert.False(PreLive(ObsSetupPlan.ThatsIt, streaming: true));
        Assert.False(PreLive(ObsSetupPlan.ThatsIt, recording: true));
        Assert.False(PreLive(ObsSetupPlan.ThatsIt, known: false)); // a new connection hasn't said yet
        Assert.False(PreLive(ObsSetupPlan.ThatsIt, done: true)); // once a connection
        Assert.False(PreLive(ObsSetupPlan.BeRightBack, brb: true)); // the director's (or HeatCaller's) Be right back
        Assert.False(PreLive(ObsSetupPlan.BeRightBack, autoBrb: true));
        Assert.False(PreLive(ObsSetupPlan.ThatsIt, started: true)); // tonight's Stop put it there
        Assert.False(PreLive(ObsSetupPlan.ThatsIt, longRun: true)); // Go live, Set up OBS or Fix all running
        Assert.False(PreLive(ObsSetupPlan.StartingSoon));
        Assert.False(PreLive("Between races"));
        Assert.False(PreLive(null));
    }

    [Fact]
    public void A2_The_words_say_why_and_the_tick_switches_once_a_connection()
    {
        Assert.Equal(
            "OBS opened on That's it for tonight, which has no camera, so HeatCaller put Starting soon up to check the camera before you go live. OBS wasn't streaming or recording.",
            StreamWiring.PreLiveStartingSoonWords(ObsSetupPlan.ThatsIt));

        var setup = Source("MainForm.StreamSetup.cs");
        // Bug hunt 29 #C1: "started" is keyed to the race night now (StreamWiring.NightStartedTonight).
        Assert.Contains("seenScene, Flow.BeRightBack, _autoBrbOn, nightStarted, _streamMainRunning);", setup, StringComparison.Ordinal);
        Assert.Contains("obs.SwitchTo(ObsSetupPlan.StartingSoon);", setup, StringComparison.Ordinal);
        Assert.Contains("PreLiveDecidedNight = null;", setup, StringComparison.Ordinal);
    }

    // ================================================================ #3 the camera-in-use check

    private const string Chrome = @"C:#Program Files#Google#Chrome#Application#chrome.exe";
    private const string Edge = @"C:#Program Files (x86)#Microsoft#Edge#Application#msedge.exe";
    private const string ElgatoStudio = @"C:#Program Files#Elgato#Studio#Elgato.Studio.exe";
    private const string Obs = @"C:#Program Files#obs-studio#bin#64bit#obs64.exe";

    [Fact]
    public void A3_An_app_not_on_the_list_is_named_but_does_not_hold_back_the_restart()
    {
        var named = StreamWiring.CameraAppInUse([new StreamWiring.CameraUse(Chrome, 5, 0), new StreamWiring.CameraUse(Obs, 5, 0)], finishCameraPageOpen: false);
        Assert.Equal("another app (chrome)", named);
        Assert.True(StreamWiring.AppHoldsCamera(true, named!));
        Assert.False(StreamWiring.AppBlocksAutoRestart(StreamWiring.AppHoldsCamera(true, named!), named!));

        // A known camera app still holds it back (hunt 27 M7 kept for these).
        Assert.True(StreamWiring.AppBlocksAutoRestart(true, "Elgato Studio"));
        Assert.False(StreamWiring.AppBlocksAutoRestart(true, "Microsoft Teams")); // lookback: a call app is a hint only
        Assert.False(StreamWiring.AppBlocksAutoRestart(false, "Elgato Studio")); // OBS on another PC
        Assert.False(StreamWiring.AppBlocksAutoRestart(true, string.Empty));
    }

    [Fact]
    public void A3_The_finish_camera_page_in_the_browser_is_not_blamed()
    {
        Assert.Equal(StreamWiring.FinishPageBrowserName("chrome"), StreamWiring.CameraAppInUse([new StreamWiring.CameraUse(Chrome, 5, 0), new StreamWiring.CameraUse(Obs, 5, 0)], finishCameraPageOpen: true)); // lookback: named as the finish page, a hint
        Assert.False(StreamWiring.AppBlocksAutoRestart(true, StreamWiring.CameraAppInUse([new StreamWiring.CameraUse(Edge, 5, 0)], finishCameraPageOpen: true)!));

        // An app that takes the camera for itself still is.
        Assert.Equal("Elgato Studio", StreamWiring.CameraAppInUse([new StreamWiring.CameraUse(Edge, 5, 0), new StreamWiring.CameraUse(ElgatoStudio, 5, 0)], finishCameraPageOpen: true));
    }

    [Fact]
    public void A3_A_known_app_is_named_before_a_browser_listed_first()
    {
        // Before: the first record found was named, so Elgato Studio after chrome was missed.
        Assert.Equal("Elgato Studio", StreamWiring.CameraAppInUse([new StreamWiring.CameraUse(Chrome, 5, 0), new StreamWiring.CameraUse(ElgatoStudio, 5, 0)], finishCameraPageOpen: false));
    }

    [Fact]
    public void A3_The_finish_camera_page_counts_as_open_while_it_keeps_asking()
    {
        Assert.False(StreamWiring.FinishCameraPageOpen(null, Now));
        Assert.True(StreamWiring.FinishCameraPageOpen(Now.AddSeconds(-1), Now));
        Assert.True(StreamWiring.FinishCameraPageOpen(Now - StreamWiring.FinishCameraPageGoneAfter, Now));
        Assert.False(StreamWiring.FinishCameraPageOpen(Now.AddSeconds(-30), Now));
    }

    [Fact]
    public void A3_The_wiring_uses_the_new_rules()
    {
        var setup = Source("MainForm.StreamSetup.cs");
        Assert.Contains("StreamWiring.AppBlocksAutoRestart(StreamWiring.AppHoldsCamera(cameraInput.ObsOnThisPc, _cameraHeldBy), _cameraHeldBy)", setup, StringComparison.Ordinal);
        Assert.Contains("StreamWiring.CameraAppInUse(uses, finishPageOpen)", setup, StringComparison.Ordinal);
        Assert.Contains("Interlocked.Exchange(ref _cameraPageAskedTicks, DateTime.UtcNow.Ticks);", Source("WebServerService.Camera.cs"), StringComparison.Ordinal);
    }

    // ================================================================ #4 the Start OBS wait

    [Fact]
    public void A4_A_refused_password_stops_the_wait_in_the_OBS_cards_words()
    {
        var stop = OneClick.ObsWaitStop(ObsProblem.PasswordRefused, null, TimeSpan.FromSeconds(6), waitOver: false);
        Assert.NotNull(stop);
        Assert.DoesNotContain("Enable WebSocket server", stop);

        var card = StreamChain.CameraAndObs(new StreamChain.Input
        {
            NowUtc = Now, VideoOn = true, Obs = StreamChain.ObsState.PasswordRefused, ObsHost = "localhost", ObsOnThisPc = true, WebServerRunning = true,
        });
        Assert.StartsWith(card.Words.TrimEnd('.'), stop);
    }

    [Fact]
    public void A4_A_too_old_OBS_says_so()
    {
        Assert.Equal("This OBS (27.2.4) is too old. HeatCaller needs OBS 28 or later.", OneClick.ObsWaitStop(ObsProblem.TooOld, "27.2.4", TimeSpan.FromSeconds(6), waitOver: true));
    }

    [Fact]
    public void A4_A_problem_from_before_OBS_started_is_not_trusted_at_once_and_nothing_found_still_says_tick_the_box()
    {
        Assert.Null(OneClick.ObsWaitStop(ObsProblem.PasswordRefused, null, TimeSpan.FromSeconds(1), waitOver: false));
        Assert.Null(OneClick.ObsWaitStop(ObsProblem.NothingAnswering, null, TimeSpan.FromSeconds(20), waitOver: false));
        Assert.Equal(OneClick.ObsDidNotAnswer, OneClick.ObsWaitStop(ObsProblem.NothingAnswering, null, TimeSpan.FromSeconds(45), waitOver: true));
        Assert.Equal(OneClick.ObsDidNotAnswer, OneClick.ObsWaitStop(ObsProblem.None, null, TimeSpan.FromSeconds(45), waitOver: true));
    }

    [Fact]
    public void A4_The_wait_asks_the_rule()
    {
        var wait = Between(Source("MainForm.StreamSetup.cs"), "private async Task<string?> StartObsAndWaitAsync(", "private async Task RestartCameraAsync(");
        Assert.Contains("OneClick.ObsWaitStop(waiting.Problem, waiting.Status.ObsVersion, DateTime.UtcNow - from, waitOver: false)", wait, StringComparison.Ordinal);
        Assert.DoesNotContain(": OneClick.ObsDidNotAnswer;", wait, StringComparison.Ordinal);
    }

    // ================================================================ #5 the laptop's own camera

    [Theory]
    [InlineData("USB2.0 HD UVC WebCam")]
    [InlineData("USB2.0 VGA UVC WebCam")]
    [InlineData("USB2.0 FHD UVC WebCam")]
    public void A5_Laptop_camera_modules_are_the_laptops_own(string name) =>
        Assert.True(CameraPick.IsBuiltIn(name), name);

    [Theory]
    [InlineData("Elgato Facecam 4K")]
    [InlineData("Logitech HD Webcam C270")]
    [InlineData("UVC Camera")]
    public void A5_USB_cameras_still_are_not(string name) =>
        Assert.False(CameraPick.IsBuiltIn(name), name);

    [Fact]
    public void A5_A_laptop_plus_a_Facecam_with_nothing_saved_picks_the_Facecam()
    {
        // Before: both counted as plug-in cameras, so Go live stopped at "Pick the camera".
        var picked = CameraPick.Choose([new("USB2.0 HD UVC WebCam", "laptop", true), new("Elgato Facecam 4K", "facecam", true)], null);
        Assert.Equal("facecam", picked?.DeviceId);
    }

    // ================================================================ lookback (30 Nov 2026)

    private static StreamChain.Status BlackLight(string heldBy, bool obsOnThisPc = true) =>
        StreamChain.CameraAndObs(new StreamChain.Input
        {
            NowUtc = Now, VideoOn = true, Obs = StreamChain.ObsState.Connected, ObsHost = "localhost", ObsOnThisPc = obsOnThisPc,
            ObsSetUp = true, CameraName = "Elgato Facecam 4K", Picture = StreamChain.Picture.Black, CameraHeldBy = heldBy, WebServerRunning = true,
        });

    [Fact]
    public void Lookback_An_app_that_does_not_hold_back_the_restart_is_named_as_a_hint_without_close_it_then_press()
    {
        // Before: "Another app (chrome) is using the camera: close it, then press Restart camera."
        // on the same row as "restarting the camera by itself".
        Assert.Equal(
            "The camera picture is black. Another app (chrome) may be using it: if the picture doesn't come back, close that app, then press Restart camera.",
            BlackLight("another app (chrome)").Words);

        // A camera maker's app still holds the restart back and is told to be closed.
        Assert.Equal(
            "The camera picture is black. Elgato Studio is using the camera: close it, then press Restart camera.",
            BlackLight("Elgato Studio").Words);

        // OBS on another PC names nothing.
        Assert.Equal("The camera picture is black. Check the camera is plugged in and its cover is off.", BlackLight("Elgato Studio", obsOnThisPc: false).Words);
        Assert.Null(StreamWiring.CameraHeldByWords(false, "Zoom"));
    }

    [Fact]
    public void Lookback_A_hint_app_closed_after_every_try_was_spent_gives_one_try_back_once_a_spell()
    {
        var spent = new StreamWiring.AutoRestartCount(StreamWiring.AutoRestartTries, Now, StreamWiring.CameraProblem.Black, StreamWiring.CameraProblem.Black);

        // Still named: nothing back.
        var still = StreamWiring.AutoRestartAfterAppGone(spent, false, "another app (chrome)", "another app (chrome)", stillInTrouble: true);
        Assert.Equal(StreamWiring.AutoRestartTries, still.Count.Tries);
        Assert.False(still.GivenBack);

        // A restart's own "not known yet" names no app: that is not the app closing, and the name is kept.
        var restarting = StreamWiring.AutoRestartAfterAppGone(spent, false, "another app (chrome)", string.Empty, stillInTrouble: false);
        Assert.Equal(StreamWiring.AutoRestartTries, restarting.Count.Tries);
        Assert.Equal("another app (chrome)", restarting.HeldBy);

        // Closed with the picture still black: one try back.
        var closed = StreamWiring.AutoRestartAfterAppGone(spent, false, restarting.HeldBy, string.Empty, stillInTrouble: true);
        Assert.Equal(StreamWiring.AutoRestartTries - 1, closed.Count.Tries);
        Assert.True(closed.GivenBack);
        Assert.True(StreamWiring.AutoRestartCameraDue(BlackLight(string.Empty), false, closed.Count.Tries, Now.AddMinutes(-5), Now));

        // Spent again, the app back and gone again: no second try back this spell.
        var again = StreamWiring.AutoRestartAfterAppGone(spent, closed.GivenBack, "another app (chrome)", string.Empty, stillInTrouble: true);
        Assert.Equal(StreamWiring.AutoRestartTries, again.Count.Tries);

        // A fresh spell may be given one back again.
        Assert.False(StreamWiring.AutoRestartAfterAppGone(StreamWiring.AutoRestartCount.Fresh, true, string.Empty, string.Empty, stillInTrouble: false).GivenBack);
    }

    [Fact]
    public void Lookback_The_tick_gives_the_try_back_by_the_rule()
    {
        var setup = Source("MainForm.StreamSetup.cs");
        Assert.Contains("StreamWiring.AutoRestartAfterAppGone(_autoRestart, _autoRestartGivenBack, _autoRestartHeldBy, heldByNow,", setup, StringComparison.Ordinal);
        Assert.Contains("var heldBy = StreamWiring.CameraHeldByWords(i.ObsOnThisPc, i.CameraHeldBy);", Source("StreamChain.cs"), StringComparison.Ordinal);
    }

    private const string Teams = @"C:#Users#Pat#AppData#Local#Microsoft#Teams#current#Teams.exe";
    private const string Zoom = @"C:#Users#Pat#AppData#Roaming#Zoom#bin#Zoom.exe";

    [Fact]
    public void Lookback_A_browser_alone_with_the_finish_camera_page_open_is_named_as_that_page_never_told_to_close()
    {
        // Before: dropped, so the light said to check the cable and cover while the page had the Facecam.
        var named = StreamWiring.CameraAppInUse([new StreamWiring.CameraUse(Chrome, 5, 0), new StreamWiring.CameraUse(Obs, 5, 0)], finishCameraPageOpen: true);
        Assert.Equal("the browser with HeatCaller's finish camera page (chrome)", named);
        Assert.False(StreamWiring.AppBlocksAutoRestart(true, named!));
        Assert.Equal(
            "The camera picture is black. HeatCaller's finish camera page may have taken this camera when it couldn't find its own: plug the finish-line camera in and reload that page, then press Restart camera.",
            BlackLight(named!).Words);

        // With another app also using a camera, the browser is still passed over for it.
        Assert.Equal("Zoom", StreamWiring.CameraAppInUse([new StreamWiring.CameraUse(Chrome, 5, 0), new StreamWiring.CameraUse(Zoom, 5, 0)], finishCameraPageOpen: true));

        // Page closed: the browser is another app, as before.
        Assert.Equal("another app (chrome)", StreamWiring.CameraAppInUse([new StreamWiring.CameraUse(Chrome, 5, 0)], finishCameraPageOpen: false));
    }

    [Theory]
    [InlineData("Microsoft Teams")]
    [InlineData("Zoom")]
    [InlineData("Skype")]
    [InlineData("the Windows Camera app")]
    public void Lookback_A_call_on_the_laptops_own_webcam_does_not_hold_back_the_restart(string app)
    {
        // Before: blocked, so a capped Facecam with a Zoom call on the laptop webcam was never restarted.
        Assert.False(StreamWiring.AppBlocksAutoRestart(true, app));
        Assert.Contains("may be using it", BlackLight(app).Words, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Elgato Studio")]
    [InlineData("Elgato Camera Hub")]
    [InlineData("NVIDIA Broadcast")]
    [InlineData("Logi Tune")]
    [InlineData("Logi Capture")]
    public void Lookback_A_camera_makers_app_still_holds_back_the_restart(string app) =>
        Assert.True(StreamWiring.AppBlocksAutoRestart(true, app));

    [Fact]
    public void Lookback_A_camera_makers_app_is_named_before_a_call_app_listed_first()
    {
        Assert.Equal("Elgato Studio", StreamWiring.CameraAppInUse(
            [new StreamWiring.CameraUse(Teams, 5, 0), new StreamWiring.CameraUse(ElgatoStudio, 5, 0)], finishCameraPageOpen: false));
        Assert.Equal("Microsoft Teams", StreamWiring.CameraAppInUse(
            [new StreamWiring.CameraUse(Chrome, 5, 0), new StreamWiring.CameraUse(Teams, 5, 0)], finishCameraPageOpen: false));
    }

    [Fact]
    public void Lookback_Starting_soon_goes_up_by_itself_only_with_automatic_scene_switching_on()
    {
        Assert.Equal(StreamWiring.PreLiveStep.SwitchToStartingSoon, StreamWiring.PreLiveStepFor(due: true, switchScenesOn: true));
        // Before: OBS was switched with it off too.
        Assert.Equal(StreamWiring.PreLiveStep.SayPressStartingSoon, StreamWiring.PreLiveStepFor(due: true, switchScenesOn: false));
        Assert.Equal(StreamWiring.PreLiveStep.None, StreamWiring.PreLiveStepFor(due: false, switchScenesOn: true));
        Assert.Equal(StreamWiring.PreLiveStep.None, StreamWiring.PreLiveStepFor(due: false, switchScenesOn: false));

        Assert.Equal(
            "OBS opened on That's it for tonight, which has no camera, so the camera can't be checked. Before you go live, press Starting soon under What people see.",
            StreamWiring.PreLivePressStartingSoonWords(ObsSetupPlan.ThatsIt));

        var setup = Source("MainForm.StreamSetup.cs");
        Assert.Contains("StreamWiring.PreLiveStepFor(startingSoon, _settings.ObsSwitchScenes)", setup, StringComparison.Ordinal);
        Assert.Contains("if (step == StreamWiring.PreLiveStep.SwitchToStartingSoon)", setup, StringComparison.Ordinal);
    }

    [Fact]
    public void Lookback_Camera_shown_at_connect_then_Thats_it_an_hour_later_switches_nothing()
    {
        // First watch of the connection: camera in the program scene. Decided, no scene read.
        var first = StreamWiring.PreLiveAfterWatch(done: false, cameraShown: true);
        Assert.Equal((true, false), first);

        // An hour later OBS shows That's it for tonight (camera not shown): already decided.
        var later = StreamWiring.PreLiveAfterWatch(first.Done, cameraShown: false);
        Assert.Equal((true, false), later);
        Assert.False(PreLive(ObsSetupPlan.ThatsIt, done: later.Done));

        // Not shown at the first watch: the scene is read and the tick decides.
        Assert.Equal((false, true), StreamWiring.PreLiveAfterWatch(done: false, cameraShown: false));
        // OBS didn't say: left for the next watch.
        Assert.Equal((false, false), StreamWiring.PreLiveAfterWatch(done: false, cameraShown: null));

        var watch = Between(Source("MainForm.StreamSetup.cs"), "private async Task WatchCameraAsync(", "private string CameraHeldByNow()");
        Assert.Contains("StreamWiring.PreLiveAfterWatch(PreLiveDecidedNow(watchNight), cameraShown);", watch, StringComparison.Ordinal);
        Assert.Contains("if (readScene)", watch, StringComparison.Ordinal);
    }

    [Fact]
    public void Lookback_A_recording_seen_this_run_counts_as_the_night_started()
    {
        // Bug hunt 29 #C1: kept as the race night it was seen in.
        Assert.Contains("StreamWiring.NightStartedAfterTick(_streamStartedNight, nightNow, status.Streaming || status.Recording,", Source("MainForm.StreamSetup.cs"), StringComparison.Ordinal);
    }

    // ================================================================ helpers

    private static string Source(string file) =>
        File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", file));

    private static string Between(string text, string from, string to)
    {
        var start = text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Couldn't find {from}");
        var end = text.IndexOf(to, start + from.Length, StringComparison.Ordinal);
        Assert.True(end > start, $"Couldn't find {to}");
        return text[start..end];
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root");
    }
}
