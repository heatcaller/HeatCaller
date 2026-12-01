using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 27 (30 Nov 2026), the camera:
/// M1  the auto restart's three tries are really three;
/// M2  no swap back to the club's camera while on air, and the stand-in is
///     kept until the club's camera gives a picture;
/// M7  "an app holding the camera" is an app Windows says is using it now;
/// L1  the Camera card blanks after two missed pictures, not one;
/// L2  a swap back that didn't happen is tried again;
/// L3  a laptop camera picked by hand in OBS is left alone by the watch;
/// L4  the app check only counts with OBS on this laptop;
/// L5  the auto restart says what happened, and waits for long runs;
/// L6  clearing the pictures lets "No picture from OBS" be drawn again;
/// L18 USB club cameras are not taken for the laptop's own.
///
/// Never the real OBS: a FakeObs on a free port behind TestLinks.Make.
/// </summary>
public sealed class BugHunt27_CameraTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 19, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private const string Facecam = "Elgato Facecam 4K:\\\\?\\usb#vid_0fd9&pid_0092";
    private const string Laptop = "Integrated Camera:\\\\?\\usb#vid_04f2";

    private static StreamChain.Input SettingUp => new()
    {
        NowUtc = Now,
        VideoOn = true,
        Obs = StreamChain.ObsState.Connected,
        ObsHost = "localhost",
        ObsOnThisPc = true,
        ObsVersion = "33.0.3",
        ObsSetUp = true,
        CameraName = "Elgato Facecam 4K",
        Picture = StreamChain.Picture.Moving,
        WebServerRunning = true,
        StreamMixOn = true,
    };

    // ================================================================ M1: three tries are three

    /// <summary>
    /// The tick's auto restart, as MainForm.StreamSetup runs it: the count
    /// goes through AutoRestartCountAfter, then a due restart is made and
    /// the picture becomes "not known yet" (RestartCameraQuietAsync).
    /// </summary>
    private static (int Restarts, StreamWiring.AutoRestartCount Count) RunTicks(IEnumerable<(int Seconds, StreamChain.Picture Picture)> ticks, StreamWiring.AutoRestartCount? start = null)
    {
        var count = start ?? StreamWiring.AutoRestartCount.Fresh;
        var restarts = 0;

        foreach (var (seconds, picture) in ticks)
        {
            var at = Now.AddSeconds(seconds);
            var input = SettingUp with { Picture = picture };
            var light = StreamChain.CameraAndObs(input);
            count = StreamWiring.AutoRestartCountAfter(count, light, picture, input.CameraShotsFailing);

            if (StreamWiring.AutoRestartMayRun(false) && StreamWiring.AutoRestartCameraDue(light, false, count.Tries, count.LastUtc, at))
            {
                count = count with { Tries = count.Tries + 1, LastUtc = at };
                restarts++;
            }
        }

        return (restarts, count);
    }

    /// <summary>Black, restarted (not known yet), black again at once: the lens cap left on, ticks every 5 s.</summary>
    private static IEnumerable<(int, StreamChain.Picture)> LensCapOn(int minutes)
    {
        for (var s = 0; s < minutes * 60; s += 5)
        {
            // A restart's next tick reads "not known yet", then one dark frame reads black.
            yield return (s, s % 10 == 5 ? StreamChain.Picture.Unknown : StreamChain.Picture.Black);
        }
    }

    [Fact]
    public void M1_Black_restart_unknown_black_restarts_three_times_then_leaves_it_to_the_director()
    {
        // Before: the "not known yet" after each restart started the count
        // again, so this restarted about every 5-10 s all evening, always try 1.
        var (restarts, count) = RunTicks(LensCapOn(minutes: 10));
        Assert.Equal(StreamWiring.AutoRestartTries, restarts);
        Assert.Equal(StreamWiring.AutoRestartTries, count.Tries);
    }

    [Fact]
    public void M1_The_tries_are_half_a_minute_apart_through_the_unknowns()
    {
        var made = new List<int>();
        var count = StreamWiring.AutoRestartCount.Fresh;

        foreach (var (s, picture) in LensCapOn(minutes: 3))
        {
            var (r, after) = RunTicks([(s, picture)], count);
            count = after;

            if (r > 0)
            {
                made.Add(s);
            }
        }

        Assert.Equal([0, 30, 60], made);
    }

    [Fact]
    public void M1_A_moving_picture_starts_the_count_again()
    {
        var (_, spent) = RunTicks(LensCapOn(minutes: 5));
        var (_, fine) = RunTicks([(400, StreamChain.Picture.Moving)], spent);
        Assert.Equal(StreamWiring.AutoRestartCount.Fresh, fine);

        // Black again later is a new spell: three more tries.
        var (again, _) = RunTicks(LensCapOn(minutes: 5).Select(t => (t.Item1 + 600, t.Item2)), fine);
        Assert.Equal(StreamWiring.AutoRestartTries, again);
    }

    [Fact]
    public void M1_A_new_problem_gets_its_own_tries_but_one_come_round_again_gets_none()
    {
        var (_, spentOnBlack) = RunTicks(LensCapOn(minutes: 5));

        // Frozen is a different problem: it gets its own tries.
        var (frozen, afterFrozen) = RunTicks([(400, StreamChain.Picture.Frozen), (430, StreamChain.Picture.Frozen)], spentOnBlack);
        Assert.Equal(2, frozen);
        Assert.Equal(StreamWiring.CameraProblem.Frozen, afterFrozen.For);

        // Black again in the same spell: none left, so it can't go round for ever.
        var (black, _) = RunTicks([(500, StreamChain.Picture.Black), (600, StreamChain.Picture.Black)], afterFrozen);
        Assert.Equal(0, black);
    }

    [Fact]
    public void M1_Red_on_air_keeps_the_count()
    {
        var (_, spent) = RunTicks(LensCapOn(minutes: 5));
        var live = SettingUp with { Obs = StreamChain.ObsState.Streaming, Picture = StreamChain.Picture.Black };
        Assert.Equal(spent, StreamWiring.AutoRestartCountAfter(spent, StreamChain.CameraAndObs(live), live.Picture, false));
    }

    [Fact]
    public void M1_The_tick_counts_through_the_rule_and_no_longer_resets_on_a_quiet_light()
    {
        var tick = Source("MainForm.StreamSetup.cs");
        Assert.Contains("_autoRestart = StreamWiring.AutoRestartCountAfter(_autoRestart, cameraLight, cameraInput.Picture, cameraInput.CameraShotsFailing);", tick, StringComparison.Ordinal);
        Assert.DoesNotContain("else if (!StreamWiring.AutoRestartWanted(cameraLight))", tick, StringComparison.Ordinal);
    }

    // ================================================================ M2 and L2: the swap back

    [Fact]
    public void M2_On_air_nothing_is_swapped_and_the_director_is_told_once()
    {
        Assert.True(StreamChain.CameraOnAir(SettingUp with { Obs = StreamChain.ObsState.Streaming }));
        Assert.True(StreamChain.CameraOnAir(SettingUp with { OpenPieceSinceUtc = Now.AddMinutes(-3) }));
        Assert.True(StreamChain.CameraOnAir(SettingUp with { Racing = true }));
        Assert.False(StreamChain.CameraOnAir(SettingUp));

        Assert.Equal(StreamWiring.CameraBackStep.SayFindCameras, StreamWiring.CameraBackStepFor(true, onAir: true, running: false, saidOnAir: false, DateTime.MinValue, Now));
        Assert.Equal(StreamWiring.CameraBackStep.None, StreamWiring.CameraBackStepFor(true, onAir: true, running: false, saidOnAir: true, DateTime.MinValue, Now));
        Assert.Equal(StreamWiring.CameraBackStep.SwapBack, StreamWiring.CameraBackStepFor(true, onAir: false, running: false, saidOnAir: true, DateTime.MinValue, Now));
        Assert.Equal(StreamWiring.CameraBackStep.None, StreamWiring.CameraBackStepFor(false, onAir: false, running: false, saidOnAir: false, DateTime.MinValue, Now));
    }

    [Fact]
    public void M2_The_on_air_words_are_plain_and_name_the_button()
    {
        Assert.Equal(
            "Your camera (Elgato Facecam 4K) is back. The stream stays on the camera it's on now: press Find cameras between races to put yours back.",
            StreamWiring.CameraBackOnAirWords("Elgato Facecam 4K"));
        Assert.StartsWith("Your camera is back.", StreamWiring.CameraBackOnAirWords(string.Empty));
    }

    [Fact]
    public void L2_A_swap_back_that_did_not_happen_is_tried_again_after_half_a_minute()
    {
        var next = Now + StreamWiring.CameraBackRetry;
        Assert.Equal(StreamWiring.CameraBackStep.None, StreamWiring.CameraBackStepFor(true, false, false, false, next, Now.AddSeconds(29)));
        Assert.Equal(StreamWiring.CameraBackStep.SwapBack, StreamWiring.CameraBackStepFor(true, false, false, false, next, Now.AddSeconds(30)));

        // Not while one is still running.
        Assert.Equal(StreamWiring.CameraBackStep.None, StreamWiring.CameraBackStepFor(true, false, running: true, false, DateTime.MinValue, Now));
    }

    [Fact]
    public void M2_L2_The_tick_clears_the_camera_watch_only_after_a_swap_that_happened()
    {
        var tick = Source("MainForm.StreamSetup.cs");
        var swap = tick.IndexOf("laptopCameraGivesWay: _cameraBackLaptopGivesWay);", tick.IndexOf("backStep == StreamWiring.CameraBackStep.SwapBack", StringComparison.Ordinal), StringComparison.Ordinal);
        var put = tick.IndexOf("if (Flow.SavedCameraPutBack)", swap, StringComparison.Ordinal);
        var clear = tick.IndexOf("_cameraWatchClear = true;", put, StringComparison.Ordinal);
        Assert.True(swap > 0 && put > swap && clear > put && clear - put < 600, "the watch is cleared right after a swap that happened");
        Assert.Contains("_cameraBackNextUtc = now + StreamWiring.CameraBackRetry;", tick, StringComparison.Ordinal);
    }

    [Fact]
    // CHANGED (30 Nov 2026, bug hunt 27 lookback): the stand-in was kept until the
    // Facecam gave a picture, but nothing ever put it back, and keeping it re-armed
    // the swap against a laptop camera then picked by hand. It is forgotten at once.
    public async Task M2_The_stand_in_is_forgotten_once_the_clubs_camera_is_put_back()
    {
        using var rig = new Rig(Laptop, ("Integrated Camera", Laptop, true), ("Elgato Facecam 4K", Facecam, false));
        rig.Settings.StreamCameraDeviceId = Facecam;
        rig.Settings.StreamCameraName = "Elgato Facecam 4K";
        await rig.ConnectedAsync();
        rig.Flow.NoteStandInCamera(Laptop);

        // The Facecam is back: off air the swap is made.
        rig.CamerasNow(Laptop, ("Integrated Camera", Laptop, true), ("Elgato Facecam 4K", Facecam, true));
        Assert.Null(await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None, pickIfMissing: false, laptopCameraGivesWay: false));
        Assert.True(rig.Flow.SavedCameraPutBack);
        Assert.Equal(Facecam, rig.CameraSet());

        Assert.Null(rig.Flow.StandInCamera);
        Assert.False(rig.Flow.StandInAwaitingPicture);

        // The director then picks the laptop camera in OBS by hand: the watch's rule leaves it alone.
        IReadOnlyList<ObsCamera> both = [new("Integrated Camera", Laptop, true), new("Elgato Facecam 4K", Facecam, true)];
        Assert.False(StreamNightRules.GoesBackToSavedCamera(Laptop, rig.Flow.StandInCamera, Facecam, both, laptopCameraGivesWay: false));
    }

    [Fact]
    public async Task L2_A_put_OBS_refused_is_not_a_swap_back()
    {
        using var rig = new Rig(Laptop, ("Integrated Camera", Laptop, true), ("Elgato Facecam 4K", Facecam, true));
        rig.Settings.StreamCameraDeviceId = Facecam;
        rig.Settings.StreamCameraName = "Elgato Facecam 4K";
        await rig.ConnectedAsync();
        rig.Flow.NoteStandInCamera(Laptop);
        rig.Fake.Answers["SetInputSettings"] = (false, 600, "No source was found.", null);

        Assert.Null(await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None, pickIfMissing: false, laptopCameraGivesWay: false));
        Assert.False(rig.Flow.SavedCameraPutBack);
        Assert.Equal(Laptop, rig.Flow.StandInCamera);
        Assert.False(rig.Flow.StandInAwaitingPicture);
    }

    // ================================================================ L3: a laptop camera picked by hand in OBS

    [Fact]
    public void L3_The_watch_swaps_back_only_a_stand_in_HeatCaller_put_in()
    {
        IReadOnlyList<ObsCamera> both = [new("Integrated Camera", Laptop, true), new("Elgato Facecam 4K", Facecam, true)];

        // The connection's fill, Go live and Set up OBS keep the laptop-camera rule.
        Assert.True(StreamNightRules.GoesBackToSavedCamera(Laptop, null, Facecam, both));

        // The 5-second watch: picked by hand in OBS, left alone; HeatCaller's own stand-in still goes back.
        Assert.False(StreamNightRules.GoesBackToSavedCamera(Laptop, null, Facecam, both, laptopCameraGivesWay: false));
        Assert.True(StreamNightRules.GoesBackToSavedCamera(Laptop, Laptop, Facecam, both, laptopCameraGivesWay: false));
    }

    [Fact]
    public async Task L3_The_ticks_swap_back_leaves_a_laptop_camera_picked_in_OBS()
    {
        using var rig = new Rig(Laptop, ("Integrated Camera", Laptop, true), ("Elgato Facecam 4K", Facecam, true));
        rig.Settings.StreamCameraDeviceId = Facecam;
        rig.Settings.StreamCameraName = "Elgato Facecam 4K";
        await rig.ConnectedAsync();

        Assert.Null(await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None, pickIfMissing: false, laptopCameraGivesWay: false));
        Assert.False(rig.Flow.SavedCameraPutBack);
        Assert.Null(rig.CameraSet());
    }

    [Fact]
    public void L3_The_watch_and_the_tick_pass_the_rule_off_and_a_saved_camera_forgets_the_stand_in()
    {
        var setup = Source("MainForm.StreamSetup.cs");
        // CHANGED (bug hunt 27 lookback): off unless this run has seen the club camera away (StreamWiring.LaptopCameraGivesWay).
        Assert.Contains("_settings.StreamCameraDeviceId, cameras, laptopCameraGivesWay: _cameraBackLaptopGivesWay);", setup, StringComparison.Ordinal);
        Assert.Contains("Flow.FillCameraAsync(obs, ct, pickIfMissing: false, laptopCameraGivesWay: _cameraBackLaptopGivesWay)", setup, StringComparison.Ordinal);

        // Find cameras or the Camera box saving a camera clears a stale stand-in.
        var saved = setup.IndexOf("_settings.StreamCameraName = picked.Camera.Name;", StringComparison.Ordinal);
        var forgot = setup.IndexOf("Flow.NoteStandInCamera(null);", saved, StringComparison.Ordinal);
        Assert.True(saved > 0 && forgot > saved && forgot - saved < 600, "the stand-in is forgotten where the camera is saved");
    }

    // ================================================================ M7: an app using the camera now

    [Fact]
    public void M7_An_app_open_in_the_tray_but_not_using_the_camera_is_not_named()
    {
        // Teams used the camera this morning (stopped), Camera Hub never has.
        Assert.Null(StreamWiring.CameraAppInUse(
        [
            new("MSTeams_8wekyb3d8bbwe", 133_700_000_000_000_000, 133_700_000_100_000_000),
            new(@"C:#Program Files#Elgato#CameraHub#Camera Hub.exe", 0, 0),
        ]));
    }

    [Fact]
    public void M7_The_app_using_the_camera_now_is_named_by_its_friendly_name()
    {
        Assert.Equal("Microsoft Teams", StreamWiring.CameraAppInUse([new("MSTeams_8wekyb3d8bbwe", 133_700_000_000_000_000, 0)]));
        Assert.Equal("Zoom", StreamWiring.CameraAppInUse([new(@"C:#Users#Pat#AppData#Roaming#Zoom#bin#Zoom.exe", 5, 0)]));
        Assert.Equal("Elgato Camera Hub", StreamWiring.CameraAppInUse([new(@"C:#Program Files#Elgato#CameraHub#Camera Hub.exe", 5, 0)]));
    }

    [Fact]
    public void M7_OBS_itself_is_never_named_and_an_app_not_on_the_list_goes_by_its_file_name()
    {
        Assert.Null(StreamWiring.CameraAppInUse([new(@"C:#Program Files#obs-studio#bin#64bit#obs64.exe", 5, 0)]));
        // CHANGED (bug hunt 27 lookback): an app not on the list is "another app (name)".
        Assert.Equal("another app (Discord)", StreamWiring.CameraAppInUse(
        [
            new(@"C:#Program Files#obs-studio#bin#64bit#obs64.exe", 5, 0),
            new(@"C:#Users#Pat#AppData#Local#Discord#app-1.0.9#Discord.exe", 5, 0),
        ]));
        Assert.Equal("SomeVendor.Webcam", StreamWiring.ProgramOf(new("SomeVendor.Webcam_abc123xyz", 5, 0)));
    }

    [Fact]
    public void M7_The_light_says_the_app_is_using_the_camera()
    {
        var light = StreamChain.CameraAndObs(SettingUp with { Picture = StreamChain.Picture.Black, CameraHeldBy = "Microsoft Teams" });
        Assert.Equal("The camera picture is black. Microsoft Teams may be using it: if the picture doesn't come back, close that app, then press Restart camera.", light.Words); // bug hunt 28 lookback: a call app is a hint
    }

    [Fact]
    public void M7_The_record_is_read_only_and_never_the_running_programs()
    {
        var setup = Source("MainForm.StreamSetup.cs");
        Assert.Contains(@"CapabilityAccessManager\ConsentStore\webcam", setup, StringComparison.Ordinal);
        Assert.Contains("OpenSubKey(WebcamConsentKey, writable: false)", setup, StringComparison.Ordinal);
        Assert.DoesNotContain("Process.GetProcesses()", Between(setup, "private string CameraHeldByNow()", "private static void AddCameraUses("), StringComparison.Ordinal);
    }

    // ================================================================ L4: only with OBS on this laptop

    [Fact]
    public void L4_An_app_on_this_laptop_holds_nothing_for_OBS_on_another_PC()
    {
        Assert.False(StreamWiring.AppHoldsCamera(obsOnThisPc: false, "Microsoft Teams"));
        Assert.True(StreamWiring.AppHoldsCamera(obsOnThisPc: true, "Microsoft Teams"));
        Assert.False(StreamWiring.AppHoldsCamera(obsOnThisPc: true, string.Empty));

        var setup = Source("MainForm.StreamSetup.cs");
        Assert.Contains("StreamWiring.AppHoldsCamera(cameraInput.ObsOnThisPc, _cameraHeldBy)", setup, StringComparison.Ordinal);
        Assert.Contains("ObsHost.IsThisPc((_settings.VideoObsHost ?? string.Empty).Trim()) ? CameraAppInUseNow() : string.Empty", setup, StringComparison.Ordinal);
    }

    // ================================================================ L5: the auto restart's words, and long runs

    [Fact]
    public void L5_The_words_say_what_OBS_answered()
    {
        Assert.Equal("HeatCaller restarted the camera by itself (try 1 of 3).", StreamWiring.AutoRestartWords(1, new ObsResult(true, "The camera was restarted.")));
        Assert.Equal(
            "HeatCaller tried to restart the camera by itself (try 2 of 3). Restarting the camera didn't work: OBS didn't answer.",
            StreamWiring.AutoRestartWords(2, new ObsResult(false, "Restarting the camera didn't work: OBS didn't answer.")));
        Assert.Null(StreamWiring.AutoRestartWords(1, null));
    }

    [Fact]
    public void L5_Not_while_Go_live_Set_up_OBS_or_Fix_all_runs()
    {
        Assert.False(StreamWiring.AutoRestartMayRun(longRunGoing: true));
        Assert.True(StreamWiring.AutoRestartMayRun(longRunGoing: false));

        var setup = Source("MainForm.StreamSetup.cs");
        Assert.Contains("if (StreamWiring.AutoRestartMayRun(_streamMainRunning)", setup, StringComparison.Ordinal);
        Assert.Contains("StreamWiring.AutoRestartWords(tryNumber, result)", setup, StringComparison.Ordinal);
    }

    // ================================================================ L1 and L6: the Camera card

    [Fact]
    public void L1_One_missed_picture_keeps_the_card_two_blank_it()
    {
        Assert.True(StreamWiring.CameraCardShowsPicture(gotShot: false, cardFailsInARow: 1, watchFailsInARow: 0, unplugged: false));
        Assert.False(StreamWiring.CameraCardShowsPicture(false, StreamWiring.CardShotsFailedBeforeBlank, 0, false));
        Assert.False(StreamWiring.CameraCardShowsPicture(false, 1, 0, unplugged: true));
        Assert.False(StreamWiring.CameraCardShowsPicture(false, 1, StreamWiring.ShotsFailedBeforeSaying, false));
    }

    [Fact]
    public void L6_Clearing_the_pictures_lets_no_picture_from_OBS_be_drawn_again()
    {
        var clear = Between(Source("MainForm.StreamPage.cs"), "private void ClearStreamPictures()", "private bool StreamPicturesWanted()");
        Assert.Contains("_cameraCardBlank = false;", clear, StringComparison.Ordinal);
        Assert.Contains("_cameraCardFails = 0;", clear, StringComparison.Ordinal);
    }

    // ================================================================ L18: which camera is the laptop's own

    [Theory]
    [InlineData("Logitech HD Webcam C270")]
    [InlineData("Logitech HD Webcam C525")]
    [InlineData("HP 320 FHD Webcam")]
    [InlineData("HP Webcam HD 2300")]
    [InlineData("HP 620 FHD Webcam")]
    [InlineData("Elgato Facecam 4K")]
    [InlineData("Logitech C920")]
    [InlineData("Microsoft LifeCam HD-3000")]
    public void L18_USB_club_cameras_are_not_the_laptops_own(string name) =>
        Assert.False(CameraPick.IsBuiltIn(name), name);

    [Theory]
    [InlineData("Integrated Camera")]
    [InlineData("Integrated Webcam")]
    [InlineData("HP TrueVision HD Camera")]
    [InlineData("HP True Vision 5MP Camera")]
    [InlineData("HP Wide Vision HD Camera")]
    [InlineData("HP HD Camera")]
    [InlineData("HD Webcam")]
    [InlineData("FaceTime HD Camera")]
    [InlineData("Surface Camera Front")]
    [InlineData("Surface Camera Rear")]
    [InlineData("Chicony USB2.0 Camera")]
    [InlineData("Realtek USB2.0 HD UVC WebCam")]
    [InlineData("Windows Hello IR Camera")]
    public void L18_Laptop_cameras_are_still_the_laptops_own(string name) =>
        Assert.True(CameraPick.IsBuiltIn(name), name);

    [Fact]
    public void L18_A_laptop_camera_and_a_C270_with_nothing_saved_picks_the_C270()
    {
        // Before: both read as the laptop's own, so Go live stopped at "pick the camera".
        var picked = CameraPick.Choose([new("Integrated Camera", "i", true), new("Logitech HD Webcam C270", "c270", true)], null);
        Assert.Equal("c270", picked?.DeviceId);
    }

    // ================================================================ helpers

    private static string Source(string file) =>
        File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", file));

    private static string Between(string text, string from, string to)
    {
        var start = text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, from);
        var end = text.IndexOf(to, start, StringComparison.Ordinal);
        Assert.True(end > start, to);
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

    /// <summary>The window, written down (only what the camera fill uses).</summary>
    private sealed class Screen : IStreamNightScreen
    {
        public List<string> Obs { get; } = new();

        public void SayLive(string words) { }

        public void SayObs(string words) { lock (Obs) { Obs.Add(words); } }

        public void SayYouTube(string words) { }

        public bool Confirm(string question, string title) => true;

        public (string Server, string Key)? AskForClubStreamKey() => null;

        public void ShowStreamKey(string server, string key) { }

        public void HideStreamKey() { }

        public void ShowBeRightBack(bool on) { }

        public void SetChapters(string block, bool showCopyButton) { }

        public void ShowTesting(bool on) { }

        public bool YouTubeStudioShowsPicture => false;

        public void ShowTestLines(string lines, string? phoneLink) { }

        public void LookAtObsSoon() { }

        public void VideoFieldsChanged() { }

        public void CheckTheLinkSoon() { }

        public void AskTheRelaySoon() { }
    }

    /// <summary>A FakeObs with HeatCaller's camera source, a real link to it, and the night's flow.</summary>
    private sealed class Rig : IDisposable
    {
        public Rig(string inTheSource, params (string Name, string Id, bool Enabled)[] cameras)
        {
            Fake = new FakeObs();
            Fake.Answers["GetInputList"] = (true, 100, "", new { inputs = new[] { new { inputName = ObsSetupPlan.CameraInput, inputKind = "dshow_input" } } });
            CamerasNow(inTheSource, cameras);
            Settings = TestLinks.Settings(Fake.Port);
            Link = TestLinks.Make(Settings, Tonight);
            Flow = new StreamNightFlow(new StreamNightParts
            {
                Settings = Settings,
                Obs = () => Link,
                Tonight = () => Tonight,
                Plan = () => YouTubeNightPlan.For(Settings, "Thunder Valley RC", DateTime.Now),
                ObsCollectionCurrent = () => true,
                Delay = (_, _) => Task.CompletedTask,
            }, Screen);
        }

        public FakeObs Fake { get; }
        public AppSettings Settings { get; }
        public StreamTonight Tonight { get; } = new();
        public ObsLink Link { get; }
        public Screen Screen { get; } = new();
        public StreamNightFlow Flow { get; }

        public void CamerasNow(string inTheSource, params (string Name, string Id, bool Enabled)[] cameras)
        {
            Fake.Answers["GetInputSettings"] = (true, 100, "", new { inputKind = "dshow_input", inputSettings = new { video_device_id = inTheSource } });
            Fake.Answers["GetInputPropertiesListPropertyItems"] = (true, 100, "", new
            {
                propertyItems = cameras.Select(c => new { itemEnabled = c.Enabled, itemName = c.Name, itemValue = c.Id }).ToArray(),
            });
        }

        public async Task ConnectedAsync()
        {
            Link.Start();
            Assert.True(await TestLinks.Within(Wait, () => Link.Status.Connected), Link.State);
        }

        /// <summary>The last camera put into HeatCaller's camera source, or null for none.</summary>
        public string? CameraSet() =>
            Fake.Requests.Where(r => r.Type == "SetInputSettings").Select(r => JsonDocument.Parse(r.Data).RootElement)
                .Where(d => d.GetProperty("inputName").GetString() == ObsSetupPlan.CameraInput && d.GetProperty("inputSettings").TryGetProperty("video_device_id", out _))
                .Select(d => d.GetProperty("inputSettings").GetProperty("video_device_id").GetString())
                .LastOrDefault();

        public void Dispose()
        {
            Link.Dispose();
            Fake.Dispose();
        }
    }
}
