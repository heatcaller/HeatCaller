namespace HeatCaller.Tests;

/// <summary>
/// Stream follow-ups (30 Nov 2026, asked by Asher after bug hunt 26): one
/// set of words for an unplugged camera. Before, the Camera and OBS light
/// said to press Restart camera (and Restart camera became the page's main
/// button before going live) while the row's own line said to press Find
/// cameras. Now, by what OBS can see: no other camera, "plug it back in"
/// and no button; another camera listed, Find cameras; a camera that is
/// plugged in with no picture, Restart camera as before.
///
/// The window itself can't be built in a test, so each decision is a pure
/// static rule tested here, and the wiring is held by its source text.
/// </summary>
public sealed class StreamFollowUps_CameraTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private static readonly DateTime Now = new(2026, 11, 30, 20, 40, 0, DateTimeKind.Utc);

    private const string Club = "Elgato Facecam 4K:\\\\?\\usb#22vid_0fd9&pid_0092&mi_00#226&4d45f09&0&0000#22{65e8773d}\\global";
    private const string Laptop = "Integrated Camera:\\\\?\\usb#vid_04f2";

    private static readonly ObsCamera ClubGreyedOut = new("Elgato Facecam 4K", Club, false);
    private static readonly ObsCamera LaptopCamera = new("Integrated Camera", Laptop, true);

    /// <summary>Set up and connected, not live, every light green or off.</summary>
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
        PublishingOn = true,
    };

    private static StreamChain.Input Live => SettingUp with
    {
        Obs = StreamChain.ObsState.Streaming,
        BitrateKbps = 9000,
        LinkCheck = StreamChain.VideoCheck.Playable,
        OpenPieceSinceUtc = Now.AddMinutes(-20),
        OpenPieceVideoId = "z1VDKrXxHw8",
        RelayLiveVideo = "z1VDKrXxHw8",
        RelayAskedUtc = Now.AddSeconds(-20),
    };

    private static StreamChain.Status Camera(StreamChain.Input i) => StreamChain.CameraAndObs(i);

    /// <summary>The page's main button for these lights, every problem past its grace.</summary>
    private static StreamPageLayout.MainButton AMain(StreamChain.Input i, bool live)
    {
        var rows = StreamPageLayout.Rows(StreamChain.For(i), new StreamPageLayout.GraphicsFacts(true, true, "Race night (auto)", true, 9, 16));
        var steps = StreamPageLayout.FixSteps(rows, _ => true, StreamPageLayout.ObsItselfWrong(i));
        var viewersSeeIt = StreamPageLayout.ViewersSeeIt(steps, i.Picture, i.Racing, i.CameraUnplugged, i.CameraShotsFailing);
        return StreamPageLayout.MainButtonFor(i.VideoOn, live, beRightBackOn: false, steps, viewersSeeIt);
    }

    // ---------------------------------------------------------------- case 1: unplugged, and nothing else to use

    [Fact]
    public void Unplugged_with_no_other_camera_says_plug_it_back_in_and_has_no_button()
    {
        foreach (var input in new[] { SettingUp with { CameraUnplugged = true }, Live with { CameraUnplugged = true } })
        {
            var light = Camera(input);

            Assert.Equal("The camera (Elgato Facecam 4K) isn't plugged in, or Windows can't see it. Plug it back in.", light.Words);

            // Before: Restart camera, which cannot bring back a camera that isn't there.
            Assert.Equal(StreamChain.Fix.None, light.Fix);
            Assert.DoesNotContain("Restart camera", light.Words);
            Assert.DoesNotContain("Find cameras", light.Words);
            Assert.DoesNotContain("press", light.Words, StringComparison.OrdinalIgnoreCase);
        }

        // Still amber before going live and red while live.
        Assert.Equal(StreamChain.Light.Amber, Camera(SettingUp with { CameraUnplugged = true }).Light);
        Assert.Equal(StreamChain.Light.Red, Camera(Live with { CameraUnplugged = true }).Light);
    }

    [Fact]
    public void Unplugged_with_no_other_camera_never_makes_Restart_camera_the_main_button()
    {
        // Before going live. Before: "Restart camera" was the page's one main button.
        var main = AMain(SettingUp with { CameraUnplugged = true }, live: false);
        Assert.NotEqual(StreamChain.Fix.RestartCamera, main.Fix);
        Assert.NotEqual("Restart camera", main.Text);
        Assert.Equal(new StreamPageLayout.MainButton("Go live", StreamPageLayout.MainAction.GoLive), main);

        // While live viewers see it, so the main button is Be right back, as before.
        Assert.Equal(StreamPageLayout.MainAction.BeRightBack, AMain(Live with { CameraUnplugged = true }, live: true).Action);
    }

    // ---------------------------------------------------------------- case 3: unplugged, and another camera is listed

    [Fact]
    public void Unplugged_with_another_camera_listed_offers_Find_cameras_and_says_what_it_does()
    {
        foreach (var input in new[] { SettingUp, Live })
        {
            var light = Camera(input with { CameraUnplugged = true, OtherCamera = "Integrated Camera" });

            Assert.Equal(StreamChain.Fix.FindCameras, light.Fix);
            Assert.Equal("Find cameras", StreamPageControl.FixWords(light.Fix));
            Assert.Equal(
                "The camera (Elgato Facecam 4K) isn't plugged in, or Windows can't see it. Plug it back in, "
                + "or press Find cameras in the Stream page's Camera and OBS row to put Integrated Camera on the stream until it's back.",
                light.Words);
            Assert.DoesNotContain("Restart camera", light.Words);
        }

        // Several to choose from: Find cameras fills the Camera box and a person picks.
        var pick = Camera(SettingUp with { CameraUnplugged = true, OtherCamera = string.Empty });
        Assert.Equal(StreamChain.Fix.FindCameras, pick.Fix);
        Assert.Equal(
            "The camera (Elgato Facecam 4K) isn't plugged in, or Windows can't see it. Plug it back in, "
            + "or press Find cameras in the Stream page's Camera and OBS row, then pick another camera in that row.",
            pick.Words);
    }

    [Fact]
    public void Unplugged_with_another_camera_listed_makes_Find_cameras_the_main_button_before_going_live()
    {
        var main = AMain(SettingUp with { CameraUnplugged = true, OtherCamera = "Integrated Camera" }, live: false);

        Assert.Equal(new StreamPageLayout.MainButton("Find cameras", StreamPageLayout.MainAction.Fix, StreamChain.Fix.FindCameras), main);
    }

    // ---------------------------------------------------------------- case 2: plugged in, and no picture

    [Fact]
    public void A_camera_that_is_plugged_in_with_no_picture_still_gets_Restart_camera()
    {
        foreach (var input in new[]
                 {
                     SettingUp with { Picture = StreamChain.Picture.Black },
                     SettingUp with { CameraShotsFailing = true },
                     SettingUp with { Picture = StreamChain.Picture.Frozen },
                     // What Find cameras could use makes no difference to a camera that is there.
                     SettingUp with { Picture = StreamChain.Picture.Black, OtherCamera = "Integrated Camera" },
                 })
        {
            Assert.Equal(StreamChain.Fix.RestartCamera, Camera(input).Fix);
            Assert.Equal("Restart camera", AMain(input, live: false).Text);
        }
    }

    // ---------------------------------------------------------------- what Find cameras could put in

    [Fact]
    public void What_find_cameras_could_put_in_follows_find_cameras_own_pick()
    {
        var c920 = new ObsCamera("Logitech C920", "Logitech C920:\\\\?\\usb#vid_046d", true);
        var brio = new ObsCamera("Logitech BRIO", "Logitech BRIO:\\\\?\\usb#vid_046d&pid_085e", true);
        var pretend = new ObsCamera("OBS Virtual Camera", "OBS Virtual Camera:", true);

        // Nothing OBS can use: no button helps.
        Assert.Null(StreamNightRules.CameraToFind(Club, [ClubGreyedOut]));
        Assert.Null(StreamNightRules.CameraToFind(Club, []));
        Assert.Null(StreamNightRules.CameraToFind(Club, null));
        Assert.Null(StreamNightRules.CameraToFind(Club, [ClubGreyedOut, LaptopCamera with { Enabled = false }]));

        // A pretend camera is not another camera.
        Assert.Null(StreamNightRules.CameraToFind(Club, [ClubGreyedOut, pretend]));

        // The only real one, or the only plug-in one: Find cameras puts it in by itself, so it is named.
        Assert.Equal("Integrated Camera", StreamNightRules.CameraToFind(Club, [ClubGreyedOut, LaptopCamera]));
        Assert.Equal("Integrated Camera", StreamNightRules.CameraToFind(Club, [ClubGreyedOut, LaptopCamera, pretend]));
        Assert.Equal("Logitech C920", StreamNightRules.CameraToFind(Club, [ClubGreyedOut, LaptopCamera, c920]));

        // Two plug-in cameras: a person picks, so no name.
        Assert.Equal(string.Empty, StreamNightRules.CameraToFind(Club, [ClubGreyedOut, LaptopCamera, c920, brio]));

        // The club's saved camera is listed (another one is in OBS, and that is the one unplugged): it goes back in.
        Assert.Equal("Elgato Facecam 4K", StreamNightRules.CameraToFind(Club, [ClubGreyedOut with { Enabled = true }, c920 with { Enabled = false }, LaptopCamera]));

        // The same pick as Find cameras makes, by the same words in its source.
        foreach (var list in new IReadOnlyList<ObsCamera>[] { [ClubGreyedOut, LaptopCamera], [ClubGreyedOut, LaptopCamera, c920], [ClubGreyedOut, LaptopCamera, c920, brio] })
        {
            var findCameras = ObsSetup.ListedCamera(Club, list) ?? CameraPick.Choose(list, Club);
            Assert.Equal(findCameras?.Name ?? string.Empty, StreamNightRules.CameraToFind(Club, list));
        }
    }

    // ---------------------------------------------------------------- one sentence, wherever it is said

    [Theory]
    [InlineData(null)]
    [InlineData("Integrated Camera")]
    [InlineData("")]
    public void The_rows_line_is_the_lights_own_sentence(string? other)
    {
        Assert.Equal(
            Camera(SettingUp with { CameraUnplugged = true, OtherCamera = other }).Words,
            StreamNightRules.CameraAwayWords("Elgato Facecam 4K", null, other));

        // And with no name saved.
        Assert.Equal(StreamChain.CameraUnpluggedWords(string.Empty, other), StreamNightRules.CameraAwayWords(null, null, other));
    }

    [Fact]
    public void A_camera_already_standing_in_is_said_as_before()
    {
        // Find cameras' own line once it has put the other camera in: unchanged.
        Assert.Equal(
            "Your camera (Elgato Facecam 4K) isn't plugged in, or OBS was opened before it was. OBS is showing Integrated Camera until it's back. "
            + "To keep Integrated Camera instead, pick it in Camera: in the Camera and OBS row.",
            StreamNightRules.CameraAwayWords("Elgato Facecam 4K", "Integrated Camera"));

        // What could be found is not read while a camera is showing.
        Assert.Equal(
            StreamNightRules.CameraAwayWords("Elgato Facecam 4K", "Integrated Camera"),
            StreamNightRules.CameraAwayWords("Elgato Facecam 4K", "Integrated Camera", "Logitech C920"));
    }

    [Fact]
    public void Find_cameras_with_nothing_to_find_says_the_same_sentence_not_pick_the_camera()
    {
        var pretend = new ObsCamera("OBS Virtual Camera", "OBS Virtual Camera:", true);

        // Only the club's camera, greyed out (or a pretend one beside it). Before: "Pick the camera.
        // Set up OBS puts it in every race scene." over an empty Camera box.
        Assert.True(StreamNightRules.FindCamerasSaysPlugItIn(Club, [ClubGreyedOut]));
        Assert.True(StreamNightRules.FindCamerasSaysPlugItIn(Club, [ClubGreyedOut, pretend]));

        // Something to put in or to pick, the club's camera there, none saved, or OBS listing nothing at all
        // ("OBS can't see a camera..."): Find cameras' own words, as before.
        Assert.False(StreamNightRules.FindCamerasSaysPlugItIn(Club, [ClubGreyedOut, LaptopCamera]));
        Assert.False(StreamNightRules.FindCamerasSaysPlugItIn(Club, [ClubGreyedOut with { Enabled = true }]));
        Assert.False(StreamNightRules.FindCamerasSaysPlugItIn(string.Empty, [pretend]));
        Assert.False(StreamNightRules.FindCamerasSaysPlugItIn(Club, []));

        var find = Between(Source("MainForm.StreamSetup.cs"), "private async Task FindCamerasAsync(", "private void FillCameraBox(");
        var pick = find.IndexOf("\"Pick the camera. Set up OBS puts it in every race scene.\";", StringComparison.Ordinal);
        var rule = find.IndexOf("if (picked is null && StreamNightRules.FindCamerasSaysPlugItIn(_settings.StreamCameraDeviceId, cameras))", StringComparison.Ordinal);
        var said = find.IndexOf("_obsSays.Text = StreamNightRules.CameraAwayWords(_settings.StreamCameraName, null);", StringComparison.Ordinal);
        Assert.True(pick >= 0 && rule > pick && said > rule, "Said after Find cameras' own line, in its place.");
        Assert.Equal("The camera (Elgato Facecam 4K) isn't plugged in, or Windows can't see it. Plug it back in.", StreamNightRules.CameraAwayWords("Elgato Facecam 4K", null));
    }

    [Fact]
    public void The_light_names_the_unplugged_camera_when_the_camera_box_has_no_pick()
    {
        // The Camera box only lists cameras OBS can use, so a camera away from the start left it empty.
        Assert.Equal("Elgato Facecam 4K", StreamNightRules.CameraNameToSay(string.Empty, unplugged: true, ObsSetup.CameraNameOf(Club)));

        // The box's pick is used whenever there is one, and nothing is made up while the camera is there.
        Assert.Equal("Integrated Camera", StreamNightRules.CameraNameToSay("Integrated Camera", unplugged: true, "Elgato Facecam 4K"));
        Assert.Equal(string.Empty, StreamNightRules.CameraNameToSay(string.Empty, unplugged: false, "Elgato Facecam 4K"));

        Assert.Contains("CameraName = StreamNightRules.CameraNameToSay(_cameraName, _cameraUnplugged, _cameraAwayName),", Source("MainForm.Stream.cs"));
        var watch = Between(Source("MainForm.StreamSetup.cs"), "private async Task WatchCameraAsync(", "private void LogCameraChanges(");
        Assert.Contains("_cameraAwayName = pluggedIn ? string.Empty : ObsSetup.CameraNameOf(plug.Device ?? string.Empty);", watch);
    }

    // ---------------------------------------------------------------- the watch hands back the list it already read

    [Theory]
    [InlineData("c920", false)]
    [InlineData("facecam", true)]
    public async Task The_camera_watch_gets_the_plug_and_the_list_from_the_same_two_gets(string inTheSource, bool pluggedIn)
    {
        using var obs = new FakeObs();
        obs.Answers["GetInputSettings"] = (true, 100, "", new { inputKind = "dshow_input", inputSettings = new { video_device_id = inTheSource } });
        obs.Answers["GetInputPropertiesListPropertyItems"] = (true, 100, "", new
        {
            propertyItems = new object[]
            {
                new { itemEnabled = true, itemName = "Elgato Facecam 4K", itemValue = "facecam" },
                new { itemEnabled = false, itemName = "Logitech C920", itemValue = "c920" },
            },
        });
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var before = obs.RequestTypes.Count(t => t == "GetInputPropertiesListPropertyItems");
        var plug = await ObsSetup.CameraPlugAsync(link, CancellationToken.None);

        Assert.Equal(pluggedIn, plug.PluggedIn);
        Assert.Equal(2, plug.Cameras!.Count);
        Assert.Equal(inTheSource, plug.Device);

        // The list is asked for once, and nothing is changed in OBS.
        Assert.Equal(before + 1, obs.RequestTypes.Count(t => t == "GetInputPropertiesListPropertyItems"));
        Assert.All(obs.RequestTypes, t => Assert.StartsWith("Get", t));

        // The older call gives the same answer.
        Assert.Equal(pluggedIn, await ObsSetup.CameraPluggedInAsync(link, CancellationToken.None));

        // With the C920 unplugged, the Facecam is what Find cameras could put in.
        if (!pluggedIn)
        {
            Assert.Equal("Elgato Facecam 4K", StreamNightRules.CameraToFind("c920", plug.Cameras));
        }
    }

    [Fact]
    public void The_window_hands_the_light_what_the_watch_found()
    {
        var setup = Source("MainForm.StreamSetup.cs");
        var watch = Between(setup, "private async Task WatchCameraAsync(", "private void LogCameraChanges(");

        // From the list the watch has just read: no request of its own.
        Assert.Contains("var plug = await ObsSetup.CameraPlugAsync(obs, token);", watch);
        Assert.Contains("_cameraOther = pluggedIn ? null : StreamNightRules.CameraToFind(_settings.StreamCameraDeviceId, plug.Cameras);", watch);
        Assert.Equal(1, Count(watch, "GetInputPropertiesListPropertyItems") + Count(watch, "CameraPlugAsync"));
        Assert.DoesNotContain("CamerasAsync(", watch);
        Assert.DoesNotContain("CameraListAsync(", watch);

        // And only while the camera is unplugged and OBS is connected.
        Assert.Contains("OtherCamera = _cameraUnplugged && (_obsLink?.Status.Connected == true) ? _cameraOther : null,", Source("MainForm.Stream.cs"));

        // The row's own line is told the same, from the list the fill has just read.
        Assert.Contains(
            "return StreamNightRules.CameraAwayWords(S.StreamCameraName, null, StreamNightRules.CameraToFind(saved, cameras));",
            Source("StreamNightFlow.cs"));

        // The fix guide draws a button only for a step that has one, so "plug it back in" gets none.
        Assert.Contains("var buttonShows = shown && steps[i].Fix != StreamChain.Fix.None && steps[i].WaitsFor is null;", Source("StreamPageControl.cs"));
    }

    private static int Count(string text, string what)
    {
        var count = 0;

        for (var at = text.IndexOf(what, StringComparison.Ordinal); at >= 0; at = text.IndexOf(what, at + what.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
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
