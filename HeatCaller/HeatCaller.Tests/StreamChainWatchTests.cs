using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// Watching every link (30 Nov 2026, Asher: "i yanked out the camera cord and
/// the app didn't say anything. it needs to be trustworthy"): the camera's
/// plug, OBS's pictures of it, OBS giving up on YouTube, and the strip that
/// shows a stream problem on every page.
/// </summary>
public class StreamChainWatchTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 20, 40, 0, DateTimeKind.Utc);

    private static StreamChain.Input Live => new()
    {
        NowUtc = Now,
        VideoOn = true,
        Obs = StreamChain.ObsState.Streaming,
        ObsHost = "localhost",
        ObsOnThisPc = true,
        ObsVersion = "33.0.3",
        ObsSetUp = true,
        CameraName = "Elgato Facecam 4K",
        Picture = StreamChain.Picture.Moving,
        WebServerRunning = true,
        StreamMixOn = true,
        BitrateKbps = 9000,
        LinkCheck = StreamChain.VideoCheck.Playable,
        OpenPieceSinceUtc = Now.AddMinutes(-20),
        OpenPieceVideoId = "z1VDKrXxHw8",
        PublishingOn = true,
        RelayLiveVideo = "z1VDKrXxHw8",
        RelayAskedUtc = Now.AddSeconds(-20),
    };

    private static StreamChain.Input SettingUp => Live with { Obs = StreamChain.ObsState.Connected, OpenPieceSinceUtc = null, BitrateKbps = 0 };

    private static StreamChain.Status Camera(StreamChain.Input i) => StreamChain.CameraAndObs(i);

    private const string Facecam = "Elgato Facecam 4K:\\\\?\\usb#22vid_0fd9&pid_0092&mi_00#226&4d45f09&0&0000#22{65e8773d}\\global";
    private const string FacecamOtherSocket = "Elgato Facecam 4K:\\\\?\\usb#22vid_0fd9&pid_0092&mi_00#227&1aa2b3c&0&0000#22{65e8773d}\\global";
    private const string HpCamera = "HP True Vision 5MP Camera:\\\\?\\display#22int3480#224&25b66ba4&0&uid144512#22{65e8773d}";

    // ---------------------------------------------------------------- the camera's plug

    [Fact]
    public void A_pulled_cord_while_live_between_races_is_red_and_names_the_camera()
    {
        var s = Camera(Live with { CameraUnplugged = true });
        Assert.Equal(StreamChain.Light.Red, s.Light);
        Assert.Contains("Elgato Facecam 4K", s.Words);
        Assert.Contains("isn't plugged in", s.Words);

        // CHANGED (30 Nov 2026, stream follow-ups, asked by Asher): this pinned Restart camera beside an
        // unplugged camera. No button brings back a camera that isn't there, so with no other camera listed
        // there is none; with another one listed it is Find cameras (StreamFollowUps_CameraTests).
        Assert.Equal(StreamChain.Fix.None, s.Fix);
        Assert.DoesNotContain("Restart camera", s.Words);
    }

    [Fact]
    public void A_pulled_cord_before_going_live_is_amber()
    {
        Assert.Equal(StreamChain.Light.Amber, Camera(SettingUp with { CameraUnplugged = true }).Light);
    }

    [Fact]
    public void A_pulled_cord_says_so_even_while_the_old_picture_still_moves()
    {
        Assert.Contains("isn't plugged in", Camera(Live with { CameraUnplugged = true, Picture = StreamChain.Picture.Moving }).Words);
    }

    [Fact]
    public void Shots_failing_in_a_row_is_a_problem_not_a_moving_picture()
    {
        var s = Camera(Live with { CameraShotsFailing = true });
        Assert.Equal(StreamChain.Light.Red, s.Light);
        Assert.Contains("isn't giving HeatCaller a picture", s.Words);
        Assert.False(StreamWiring.CameraShotsFailing(StreamWiring.ShotsFailedBeforeSaying - 1));
        Assert.True(StreamWiring.CameraShotsFailing(StreamWiring.ShotsFailedBeforeSaying));
    }

    [Fact]
    public void A_frozen_picture_on_Starting_soon_while_live_is_red()
    {
        Assert.Equal(StreamChain.Light.Red, Camera(Live with { Picture = StreamChain.Picture.Frozen, Racing = false }).Light);
        Assert.Equal(StreamChain.Light.Amber, Camera(SettingUp with { Picture = StreamChain.Picture.Frozen }).Light);
    }

    [Fact]
    public void The_camera_is_plugged_in_when_OBS_lists_it_by_id_or_by_name()
    {
        var list = new List<ObsCamera> { new("HP True Vision 5MP Camera", HpCamera, true), new("Elgato Facecam 4K", Facecam, true) };
        Assert.True(ObsSetup.CameraPluggedIn(Facecam, list));

        // The same camera in another USB socket has another id; OBS finds it by name.
        Assert.True(ObsSetup.CameraPluggedIn(FacecamOtherSocket, list));
    }

    [Fact]
    public void The_camera_is_unplugged_when_OBS_lists_only_others()
    {
        Assert.False(ObsSetup.CameraPluggedIn(Facecam, [new("HP True Vision 5MP Camera", HpCamera, true)]));
    }

    [Fact]
    public void An_empty_camera_list_says_nothing_either_way()
    {
        Assert.Null(ObsSetup.CameraPluggedIn(Facecam, []));
    }

    [Fact]
    public void The_camera_name_is_what_comes_before_the_colon()
    {
        Assert.Equal("Elgato Facecam 4K", ObsSetup.CameraNameOf(Facecam));
        Assert.Equal(string.Empty, ObsSetup.CameraNameOf("nocolon"));
    }

    [Fact]
    public void The_real_OBS_list_of_30_Nov_reads_as_plugged_in()
    {
        // What Asher's OBS 33 answered (GetInputPropertiesListPropertyItems), the Facecam in.
        var json = JsonDocument.Parse("""
            {"propertyItems":[
              {"itemEnabled":true,"itemName":"HP True Vision 5MP Camera","itemValue":"HP True Vision 5MP Camera:\\\\?\\display#22int3480#224&25b66ba4&0&uid144512#22{65e8773d-8f56-11d0-a3b9-00a0c9223196}\\{bd89b7f2-631c-44fb-a505-17ef8b0e2c53}"},
              {"itemEnabled":true,"itemName":"Elgato Facecam 4K","itemValue":"Elgato Facecam 4K:\\\\?\\usb#22vid_0fd9&pid_0092&mi_00#226&4d45f09&0&0000#22{65e8773d-8f56-11d0-a3b9-00a0c9223196}\\global"}
            ]}
            """).RootElement;
        var device = "Elgato Facecam 4K:\\\\?\\usb#22vid_0fd9&pid_0092&mi_00#226&4d45f09&0&0000#22{65e8773d-8f56-11d0-a3b9-00a0c9223196}\\global";
        Assert.True(ObsSetup.CameraPluggedIn(device, ObsSetup.Cameras(json)));
        Assert.False(ObsSetup.CameraPluggedIn(device, ObsSetup.Cameras(json).Where(c => c.Name != "Elgato Facecam 4K").ToList()));
    }

    [Fact]
    public void The_real_OBS_list_with_the_cord_pulled_reads_as_unplugged()
    {
        // What Asher's OBS 33 answered on 30 Nov 2026 with the Facecam's cord out:
        // the camera is still listed, greyed out (itemEnabled false).
        var json = JsonDocument.Parse("""
            {"propertyItems":[
              {"itemEnabled":true,"itemName":"HP True Vision 5MP Camera","itemValue":"HP True Vision 5MP Camera:\\\\?\\display#22int3480#224&25b66ba4&0&uid144512#22{65e8773d-8f56-11d0-a3b9-00a0c9223196}\\{bd89b7f2-631c-44fb-a505-17ef8b0e2c53}"},
              {"itemEnabled":false,"itemName":"Elgato Facecam 4K","itemValue":"Elgato Facecam 4K:\\\\?\\usb#22vid_0fd9&pid_0092&mi_00#226&4d45f09&0&0000#22{65e8773d-8f56-11d0-a3b9-00a0c9223196}\\global"}
            ]}
            """).RootElement;
        var device = "Elgato Facecam 4K:\\\\?\\usb#22vid_0fd9&pid_0092&mi_00#226&4d45f09&0&0000#22{65e8773d-8f56-11d0-a3b9-00a0c9223196}\\global";
        Assert.False(ObsSetup.CameraPluggedIn(device, ObsSetup.Cameras(json)));
    }

    [Fact]
    public void A_greyed_out_camera_by_name_is_not_plugged_in_either()
    {
        Assert.False(ObsSetup.CameraPluggedIn(FacecamOtherSocket, [new("HP True Vision 5MP Camera", HpCamera, true), new("Elgato Facecam 4K", Facecam, false)]));
    }

    // ---------------------------------------------------------------- the log

    [Fact]
    public void A_pulled_cord_and_its_return_each_leave_a_line_in_the_log()
    {
        var fine = (StreamChain.Picture.Moving, false, false);
        var pulled = (StreamChain.Picture.Moving, true, false);
        Assert.Equal("The camera (Elgato Facecam 4K) isn't in OBS's list of cameras: unplugged?", StreamWiring.CameraLogLine(fine, pulled, "Elgato Facecam 4K"));
        Assert.Equal("The camera (Elgato Facecam 4K) is plugged in again.", StreamWiring.CameraLogLine(pulled, fine, "Elgato Facecam 4K"));
    }

    [Fact]
    public void Picture_changes_are_logged_but_not_knowing_yet_is_not()
    {
        Assert.Equal("The camera picture is black.", StreamWiring.CameraLogLine((StreamChain.Picture.Moving, false, false), (StreamChain.Picture.Black, false, false), ""));
        Assert.Equal("The camera picture is moving again.", StreamWiring.CameraLogLine((StreamChain.Picture.Frozen, false, false), (StreamChain.Picture.Moving, false, false), ""));
        Assert.Null(StreamWiring.CameraLogLine((StreamChain.Picture.Moving, false, false), (StreamChain.Picture.Unknown, false, false), ""));
        Assert.Null(StreamWiring.CameraLogLine((StreamChain.Picture.Unknown, false, false), (StreamChain.Picture.Moving, false, false), ""));
    }

    // ---------------------------------------------------------------- OBS giving up on YouTube

    [Fact]
    public void A_stop_while_reconnecting_is_OBS_giving_up()
    {
        var reconnecting = new ObsStatus { Connected = true, Streaming = true, Reconnecting = true };
        var stopped = reconnecting.WithStreamEvent(false, Now);
        Assert.Equal(Now, stopped.GaveUpUtc);
        Assert.False(stopped.Streaming);
        Assert.Null(stopped.WithStreamEvent(true, Now.AddMinutes(1)).GaveUpUtc);
    }

    [Fact]
    public void A_stop_on_purpose_is_not_giving_up()
    {
        var streaming = new ObsStatus { Connected = true, Streaming = true };
        Assert.Null(streaming.WithStreamEvent(false, Now).GaveUpUtc);
    }

    [Fact]
    public void OBS_giving_up_is_red_with_Go_live_for_half_an_hour()
    {
        var s = StreamChain.ObsToYouTube(SettingUp with { ObsGaveUpUtc = Now.AddMinutes(-3) });
        Assert.Equal(StreamChain.Light.Red, s.Light);
        Assert.Contains("gave up", s.Words);
        Assert.Equal(StreamChain.Fix.GoLiveAgain, s.Fix);
        Assert.Equal(StreamChain.Light.Off, StreamChain.ObsToYouTube(SettingUp with { ObsGaveUpUtc = Now.AddMinutes(-31) }).Light);
    }

    // ---------------------------------------------------------------- the strip on every page

    private static IReadOnlyList<StreamChain.Status> Chain(StreamChain.Input i) => StreamChain.For(i);

    [Fact]
    public void The_strip_shows_a_pulled_cord_on_every_page_while_live()
    {
        var a = StreamAlert.For(Chain(Live with { CameraUnplugged = true }), videoOn: true, live: true, wentLiveThisRun: true, onStreamPage: false);
        Assert.NotNull(a);
        Assert.Equal(StreamChain.Light.Red, a!.Light);
        Assert.StartsWith("Stream · Camera and OBS: The camera (Elgato Facecam 4K) isn't plugged in", a.Words);
    }

    [Fact]
    public void The_strip_never_shows_with_race_video_off_or_on_the_Stream_page()
    {
        var chain = Chain(Live with { CameraUnplugged = true });
        Assert.Null(StreamAlert.For(chain, videoOn: false, live: true, wentLiveThisRun: true, onStreamPage: false));
        Assert.Null(StreamAlert.For(chain, videoOn: true, live: true, wentLiveThisRun: true, onStreamPage: true));
    }

    [Fact]
    public void Before_going_live_only_red_shows_and_only_once_live_this_run()
    {
        var red = Chain(SettingUp with { WebServerRunning = false });
        Assert.Null(StreamAlert.For(red, true, live: false, wentLiveThisRun: false, onStreamPage: false));
        Assert.NotNull(StreamAlert.For(red, true, live: false, wentLiveThisRun: true, onStreamPage: false));

        var amber = Chain(SettingUp with { CameraUnplugged = true });
        Assert.Null(StreamAlert.For(amber, true, live: false, wentLiveThisRun: true, onStreamPage: false));
    }

    [Fact]
    public void A_healthy_stream_shows_no_strip()
    {
        Assert.Null(StreamAlert.For(Chain(Live), true, true, true, false));
    }

    [Fact]
    public void The_taskbar_flashes_once_when_the_strip_goes_red()
    {
        var red = new StreamAlert.Alert(StreamChain.Light.Red, "x");
        var amber = new StreamAlert.Alert(StreamChain.Light.Amber, "y");
        Assert.True(StreamAlert.JustWentRed(null, red));
        Assert.True(StreamAlert.JustWentRed(amber, red));
        Assert.False(StreamAlert.JustWentRed(red, red with { Words = "z" }));
        Assert.False(StreamAlert.JustWentRed(null, amber));
    }
}
