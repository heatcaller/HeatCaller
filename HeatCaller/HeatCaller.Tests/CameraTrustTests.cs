namespace HeatCaller.Tests;

/// <summary>
/// The camera, trusted (30 Nov 2026, Asher). Elgato Studio held the Facecam,
/// so OBS had no picture: the Camera card kept showing an old picture, the
/// light said to check the cable or press Restart camera (neither helped),
/// and with the cord back in he had to press Find cameras to get the Facecam
/// back in place of the laptop's webcam.
/// </summary>
public class CameraTrustTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 18, 28, 0, DateTimeKind.Utc);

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
        Picture = StreamChain.Picture.Unknown,
        WebServerRunning = true,
        StreamMixOn = true,
    };

    // --- 1. The Camera card shows "No picture from OBS", not an old picture.

    [Fact]
    public void The_card_shows_a_picture_OBS_has_just_given()
    {
        Assert.True(StreamWiring.CameraCardShowsPicture(gotShot: true, cardFailsInARow: 0, watchFailsInARow: 0, unplugged: false));
    }

    [Fact]
    public void Two_missed_pictures_in_a_row_blank_the_card()
    {
        // CHANGED (30 Nov 2026, bug hunt 27 L1): this pinned one miss as
        // blanking the card ("a miss shows nothing new" was asserted as
        // false, i.e. blank), so CardShotsFailedBeforeBlank did nothing and
        // one slow screenshot flashed "No picture from OBS". One miss keeps
        // what the card shows; two in a row blank it.
        Assert.True(StreamWiring.CameraCardShowsPicture(false, 1, 0, false), "one miss keeps the card as it is");
        Assert.False(StreamWiring.CameraCardShowsPicture(false, StreamWiring.CardShotsFailedBeforeBlank, 0, false));
    }

    [Fact]
    public void The_watch_seeing_no_picture_blanks_the_card_even_when_the_card_got_one()
    {
        Assert.False(StreamWiring.CameraCardShowsPicture(true, 0, StreamWiring.ShotsFailedBeforeSaying, false));
    }

    [Fact]
    public void An_unplugged_camera_never_shows_a_picture()
    {
        // OBS can hand back an old frame for a camera it isn't drawing.
        Assert.False(StreamWiring.CameraCardShowsPicture(true, 0, 0, unplugged: true));
    }

    [Fact]
    public void The_card_says_no_picture_from_OBS()
    {
        Assert.Equal("No picture from OBS", StreamWiring.NoPictureWords);
    }

    // --- 2. An app holding the camera is named on the light.

    [Fact]
    public void Elgato_Studio_using_the_camera_is_found_by_its_program_name()
    {
        // CHANGED (30 Nov 2026, bug hunt 27 M7): this went by the running
        // programs, so an app merely open in the tray counted. It goes by
        // Windows's record of camera use now: started, and not stopped.
        Assert.Equal("Elgato Studio", StreamWiring.CameraAppInUse([new(@"C:#Program Files#Elgato#Studio#Elgato.Studio.exe", 1, 0), new(@"C:#Program Files#obs-studio#bin#64bit#obs64.exe", 1, 0)]));
        Assert.Equal("the Windows Camera app", StreamWiring.CameraAppInUse([new("Microsoft.WindowsCamera_8wekyb3d8bbwe", 5, 0)]));
        Assert.Null(StreamWiring.CameraAppInUse([new(@"C:#Program Files#obs-studio#bin#64bit#obs64.exe", 1, 0)]));
    }

    [Fact]
    public void No_picture_with_Elgato_Studio_open_names_it_and_says_what_to_do()
    {
        var light = StreamChain.CameraAndObs(SettingUp with { CameraShotsFailing = true, CameraHeldBy = "Elgato Studio" });
        Assert.Equal(StreamChain.Light.Amber, light.Light);
        Assert.Equal("OBS isn't giving HeatCaller a picture from the camera. Elgato Studio is using the camera: close it, then press Restart camera.", light.Words);
        Assert.Equal(StreamChain.Fix.RestartCamera, light.Fix);
    }

    [Fact]
    public void A_black_picture_with_an_app_open_names_it_with_a_capital()
    {
        var light = StreamChain.CameraAndObs(SettingUp with { Picture = StreamChain.Picture.Black, CameraHeldBy = "the Windows Camera app" });
        Assert.Equal("The camera picture is black. The Windows Camera app may be using it: if the picture doesn't come back, close that app, then press Restart camera.", light.Words); // bug hunt 28 lookback: a hint now
    }

    [Fact]
    public void With_no_app_open_the_words_are_as_before()
    {
        var light = StreamChain.CameraAndObs(SettingUp with { CameraShotsFailing = true });
        Assert.Equal("OBS isn't giving HeatCaller a picture from the camera. Check the camera is plugged in, or press Restart camera.", light.Words);
    }

    [Fact]
    public void An_app_on_this_laptop_is_not_named_for_OBS_on_another_PC()
    {
        var light = StreamChain.CameraAndObs(SettingUp with { ObsOnThisPc = false, ObsHost = "studio-pc", CameraShotsFailing = true, CameraHeldBy = "Elgato Studio" });
        Assert.DoesNotContain("Elgato Studio", light.Words);
    }

    // --- 3. The club's camera plugged back in goes back in by itself.

    private const string Facecam = "Elgato Facecam 4K:\\\\?\\usb#22vid_0fd9&pid_0092&mi_00#226&4d45f09&0&0000#22{65e8773d}\\global";
    private const string Webcam = "HP True Vision 5MP Camera:\\\\?\\display#22int3480#224&25b66ba4&0&uid144512#22{65e8773d}\\{bd89b7f2}";

    [Fact]
    public void The_Facecam_back_in_the_list_with_the_laptop_webcam_in_OBS_goes_back()
    {
        var cameras = new[] { new ObsCamera("HP True Vision 5MP Camera", Webcam, true), new ObsCamera("Elgato Facecam 4K", Facecam, true) };

        // After a restart nothing remembers the stand-in: the laptop's own camera is enough.
        Assert.True(StreamNightRules.GoesBackToSavedCamera(Webcam, standIn: null, saved: Facecam, cameras));
    }

    [Fact]
    public void Nothing_goes_back_while_the_Facecam_is_still_out()
    {
        var cameras = new[] { new ObsCamera("HP True Vision 5MP Camera", Webcam, true) };
        Assert.False(StreamNightRules.GoesBackToSavedCamera(Webcam, null, Facecam, cameras));

        var greyed = new[] { new ObsCamera("HP True Vision 5MP Camera", Webcam, true), new ObsCamera("Elgato Facecam 4K", Facecam, false) };
        Assert.False(StreamNightRules.GoesBackToSavedCamera(Webcam, null, Facecam, greyed));
    }

    [Fact]
    public void The_watch_asks_for_the_swap_back_and_the_tick_does_it_once_per_return()
    {
        // The window's own wiring, read from its source: the watch sets the
        // flag from the swap-back rule, and the tick runs the fill once.
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.StreamSetup.cs"));
        Assert.Contains("_cameraBackDue = pluggedIn && plug.Cameras is { } cameras", source);
        // CHANGED (30 Nov 2026, bug hunt 27 L3, M2, L2): the watch asks only
        // for a stand-in HeatCaller put in (a laptop camera picked by hand in
        // OBS is left alone), and the tick goes by StreamWiring.CameraBackStepFor:
        // never on air, and again 30 s later when it didn't happen, not once per return.
        Assert.Contains("StreamNightRules.GoesBackToSavedCamera(plug.Device, _streamFlow?.StandInCamera, _settings.StreamCameraDeviceId, cameras, laptopCameraGivesWay: _cameraBackLaptopGivesWay)", source);
        Assert.Contains("StreamWiring.CameraBackStepFor(_cameraBackDue, StreamChain.CameraOnAir(cameraInput), _cameraBackRunning, _cameraBackSaidOnAir, _cameraBackNextUtc, now)", source);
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
