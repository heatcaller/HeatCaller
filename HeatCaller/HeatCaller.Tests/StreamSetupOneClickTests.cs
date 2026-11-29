using System.Net;

namespace HeatCaller.Tests;

/// <summary>
/// One-click streaming (29 Nov 2026, Asher: "setting up the video, after
/// signing into google, should be a one click experience";
/// plans/one-click-stream-plan.md): the pure rules under Go live - which
/// camera, which steps, the internet check, the quality, the camera light.
/// The flows themselves run in StreamSetupFlowTests.
/// </summary>
public class StreamSetupOneClickTests
{
    private static ObsCamera Cam(string name, string id, bool enabled = true) => new(name, id, enabled);

    [Fact]
    public void The_only_real_camera_is_picked_and_virtual_ones_never_are()
    {
        var picked = CameraPick.Choose([Cam("OBS Virtual Camera", "v"), Cam("Elgato Facecam 4K", "f")], null);
        Assert.Equal("f", picked?.DeviceId);

        Assert.Null(CameraPick.Choose([Cam("OBS Virtual Camera", "v"), Cam("NDI Webcam Video 1", "n")], null));
        Assert.Null(CameraPick.Choose([], null));
    }

    [Fact]
    public void A_plug_in_camera_beats_the_laptops_own()
    {
        var picked = CameraPick.Choose([Cam("Integrated Camera", "i"), Cam("HP Wide Vision HD Camera", "h"), Cam("Elgato Facecam 4K", "f")], null);
        Assert.Equal("f", picked?.DeviceId);

        // Only the laptop's own: it's the one.
        Assert.Equal("i", CameraPick.Choose([Cam("Integrated Camera", "i")], null)?.DeviceId);
    }

    [Fact]
    public void Two_plug_in_cameras_need_a_person_unless_one_was_saved()
    {
        IReadOnlyList<ObsCamera> two = [Cam("Elgato Facecam 4K", "f"), Cam("Logitech C920", "c")];

        Assert.Null(CameraPick.Choose(two, null));
        Assert.Equal("c", CameraPick.Choose(two, "c")?.DeviceId);

        // A saved camera OBS no longer lists (unplugged) isn't picked.
        Assert.Null(CameraPick.Choose(two, "gone"));

        // A camera OBS says is in use elsewhere isn't picked.
        Assert.Equal("f", CameraPick.Choose([Cam("Elgato Facecam 4K", "f"), Cam("Logitech C920", "c", enabled: false)], null)?.DeviceId);
    }

    [Fact]
    public void From_nothing_go_live_does_every_step_in_order()
    {
        Assert.Equal(
            [OneClick.Step.TurnOnVideo, OneClick.Step.StartServer, OneClick.Step.StartObs, OneClick.Step.SetUpObs, OneClick.Step.FillCamera],
            OneClick.StepsFor(new OneClick.Facts { ObsOnThisPc = true, CameraFilled = false }));
    }

    [Fact]
    public void Go_live_says_first_what_it_is_about_to_do()
    {
        Assert.Equal("Go live will start OBS, set up OBS and pick the camera first.",
            OneClick.Summary([OneClick.Step.StartObs, OneClick.Step.SetUpObs, OneClick.Step.FillCamera]));
        Assert.Equal("Go live will start OBS first.", OneClick.Summary([OneClick.Step.StartObs]));
        Assert.Equal(string.Empty, OneClick.Summary([]));
    }

    [Fact]
    public void All_ready_go_live_has_nothing_to_do_first()
    {
        Assert.Empty(OneClick.StepsFor(new OneClick.Facts
        {
            VideoOn = true, ServerRunning = true, ObsOnThisPc = true, ObsConnected = true, ObsSetUp = true, CameraFilled = true,
        }));
    }

    [Fact]
    public void A_streaming_obs_is_never_set_up_and_a_second_pc_is_never_started()
    {
        var streaming = OneClick.StepsFor(new OneClick.Facts { VideoOn = true, ServerRunning = true, ObsOnThisPc = true, ObsConnected = true, ObsStreaming = true });
        Assert.Empty(streaming);

        var secondPc = OneClick.StepsFor(new OneClick.Facts { VideoOn = true, ServerRunning = true, ObsOnThisPc = false, ObsConnected = false });
        Assert.DoesNotContain(OneClick.Step.StartObs, secondPc);
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, "Online")]
    [InlineData(HttpStatusCode.OK, "SignInPage")]
    [InlineData(HttpStatusCode.Found, "SignInPage")]
    [InlineData(null, "Offline")]
    public void Only_googles_own_no_content_answer_counts_as_online(HttpStatusCode? status, string result) =>
        Assert.Equal(Enum.Parse<NetCheck.Result>(result), NetCheck.From(status));

    [Fact]
    public void Each_internet_problem_says_what_to_do()
    {
        Assert.Contains("accept the Wi-Fi's page", NetCheck.Words(NetCheck.Result.SignInPage));
        Assert.Contains("Check the Wi-Fi or cable", NetCheck.Words(NetCheck.Result.Offline));
        Assert.Equal(string.Empty, NetCheck.Words(NetCheck.Result.Online));
        Assert.StartsWith("https://", NetCheck.ProbeUrl);
    }

    [Fact]
    public void With_no_upload_known_go_live_streams_at_720p30_and_says_so()
    {
        var (guess, note) = OneClick.QualityFor(null, 0);
        Assert.Equal("720p30", guess.Name);
        Assert.StartsWith("Upload speed not known", note);

        var (known, none) = OneClick.QualityFor(null, 20);
        Assert.Null(none);
        Assert.Equal(StreamWiring.QualityFor(null, 20, false), known);
    }

    [Fact]
    public void Go_live_waits_45_seconds_for_obs_and_names_the_firewall_question()
    {
        Assert.Equal(TimeSpan.FromSeconds(45), OneClick.ObsWait);
        Assert.Contains("Windows", OneClick.ObsDidNotAnswer);
        Assert.Contains("Enable WebSocket server", OneClick.ObsDidNotAnswer);
    }

    [Fact]
    public void An_empty_camera_source_is_amber_with_find_cameras_not_green()
    {
        var input = new StreamChain.Input
        {
            VideoOn = true,
            Obs = StreamChain.ObsState.Connected,
            ObsHost = "localhost",
            ObsOnThisPc = true,
            ObsVersion = "33.0.3",
            ObsSetUp = true,
            WebServerRunning = true,
            CameraMissing = true,
        };

        var link = StreamChain.For(input).Single(s => s.Link == StreamChain.LinkId.CameraAndObs);
        Assert.Equal(StreamChain.Light.Amber, link.Light);
        Assert.Equal(StreamChain.Fix.FindCameras, link.Fix);
        Assert.Equal("Find cameras", StreamPageControl.FixWords(link.Fix));

        Assert.Equal(StreamChain.Light.Green, StreamChain.For(input with { CameraMissing = false }).Single(s => s.Link == StreamChain.LinkId.CameraAndObs).Light);
    }

    [Fact]
    public void Obss_picture_is_read_with_or_without_its_data_start()
    {
        var png = Convert.ToBase64String([0x89, 0x50, 0x4E, 0x47]);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, ObsFrameCheck.ImageBytes("data:image/png;base64," + png));
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, ObsFrameCheck.ImageBytes(png));
        Assert.Null(ObsFrameCheck.ImageBytes("not base64 !!"));
        Assert.Null(ObsFrameCheck.ImageBytes(null));
    }

    [Fact]
    public void The_camera_is_remembered_with_the_settings()
    {
        var fresh = new AppSettings();
        Assert.Equal(string.Empty, fresh.StreamCameraDeviceId);
        Assert.Equal(string.Empty, fresh.StreamCameraName);
    }
}
