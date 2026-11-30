namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 26 (30 Nov 2026), Set up OBS and the camera source.
/// #24: Set up OBS could never finish while OBS's Virtual Camera was on,
/// because OBS refuses a new picture size then, and it said so in OBS's own
/// words. #4: a camera source naming a camera OBS no longer lists counted as
/// "has a camera". Run against the stand-in OBS only, never the real one.
/// </summary>
public sealed class BugHunt26_ObsSetupTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private static ObsSetupInputs Inputs() => new()
    {
        SamePc = true,
        OverlayUrl = "http://localhost:8080/overlay/auto",
        Quality = StreamQuality.For(20, true),
        OutputMode = ObsOutputMode.Simple,
        CurrentCollection = "Untitled",
        Collections = ["Untitled"],
    };

    private static ObsSetup.Choices Choices(StreamQualityChoice? quality) =>
        new(true, "http://localhost:8080/overlay/auto", "cam-1", false, quality, null);

    // ---------------------------------------------------------------- #24

    [Fact]
    public void BugHunt26_24_Nothing_is_planned_while_the_virtual_camera_is_on_and_the_words_name_it()
    {
        var plan = ObsSetupPlan.Build(Inputs() with { ObsVirtualCamera = true });

        Assert.Empty(plan.Steps);
        Assert.Equal(ObsSetupPlan.VirtualCameraOn, plan.Refusal);
        Assert.Contains("Stop Virtual Camera", plan.Refusal!);

        // Off: planned as before.
        Assert.Null(ObsSetupPlan.Build(Inputs()).Refusal);
    }

    [Fact]
    public void BugHunt26_24_With_no_picture_size_to_set_the_virtual_camera_is_no_obstacle()
    {
        var plan = ObsSetupPlan.Build(Inputs() with { ObsVirtualCamera = true, Quality = null });

        Assert.Null(plan.Refusal);
        Assert.DoesNotContain(plan.Steps, s => s.RequestType == "SetVideoSettings");
    }

    [Fact]
    public async Task BugHunt26_24_Set_up_obs_with_the_virtual_camera_on_changes_nothing_and_says_to_stop_it()
    {
        using var obs = StreamSetupObsSetupTests.StatefulObs(out _);
        obs.Answers["GetVirtualCamStatus"] = (true, 100, "", new { outputActive = true });
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var report = await ObsSetup.RunAsync(link, Choices(StreamQuality.For(20, true)), null, CancellationToken.None);

        Assert.False(report.Done);
        Assert.Equal(ObsSetupPlan.VirtualCameraOn, report.Words);

        // Before: the collection and every scene were made, then the picture size was refused.
        Assert.All(obs.RequestTypes, t => Assert.StartsWith("Get", t));
    }

    [Fact]
    public async Task BugHunt26_24_An_output_the_look_could_not_see_stops_the_set_up_in_plain_words_and_never_as_set_up()
    {
        // The Replay Buffer, say: OBS answers SetVideoSettings with 500, "an output is running".
        using var obs = StreamSetupObsSetupTests.StatefulObs(out _);
        obs.Answers["SetVideoSettings"] = (false, ObsSetupPlan.OutputRunning, "An output is currently active, so this cannot be done.", null);
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var report = await ObsSetup.RunAsync(link, Choices(StreamQuality.For(20, true)), null, CancellationToken.None);

        Assert.False(report.Done);
        Assert.Equal("Set the picture to 1080p60 didn't work. " + ObsSetupPlan.SomethingStillRunning, report.Words);
        Assert.DoesNotContain("OBS is set up", report.Words);
        Assert.DoesNotContain("SetCurrentProgramScene", obs.RequestTypes);
    }

    // ---------------------------------------------------------------- #4

    private static readonly IReadOnlyList<ObsCamera> Seen =
    [
        new("Elgato Facecam 4K", "facecam", true),
        new("Logitech C920", "c920", false),
    ];

    [Fact]
    public void BugHunt26_4_A_camera_obs_no_longer_lists_is_not_a_camera()
    {
        // Any device id at all used to count as "has a camera".
        Assert.Equal(ObsCameraState.NotListed, ObsSetup.CameraStateOf("unplugged", Seen));

        // Listed but greyed out (OBS keeps a missing camera in the list that way).
        Assert.Equal(ObsCameraState.NotListed, ObsSetup.CameraStateOf("c920", Seen));

        // OBS answered, and sees no camera at all.
        Assert.Equal(ObsCameraState.NotListed, ObsSetup.CameraStateOf("facecam", []));

        Assert.Equal(ObsCameraState.Listed, ObsSetup.CameraStateOf("facecam", Seen));
        Assert.Equal(ObsCameraState.NoDevice, ObsSetup.CameraStateOf("", Seen));
        Assert.Equal(ObsCameraState.NoDevice, ObsSetup.CameraStateOf("", null));
    }

    [Fact]
    public void BugHunt26_4_A_list_that_was_not_read_never_unpicks_a_good_camera()
    {
        Assert.Equal(ObsCameraState.ListNotRead, ObsSetup.CameraStateOf("facecam", null));
        Assert.NotEqual(ObsCameraState.NotListed, ObsSetup.CameraStateOf("unplugged", null));

        // The source itself not known: nothing is said either way.
        Assert.Equal(ObsCameraState.NotKnown, ObsSetup.CameraStateOf(null, Seen));
        Assert.Equal(ObsCameraState.NotKnown, ObsSetup.CameraStateOf(null, null));
    }

    private static FakeObs CameraObs(string device)
    {
        var obs = new FakeObs();
        obs.Answers["GetInputSettings"] = (true, 100, "", new { inputKind = "dshow_input", inputSettings = new { video_device_id = device } });
        obs.Answers["GetInputList"] = (true, 100, "", new { inputs = new[] { new { inputName = ObsSetupPlan.CameraInput, inputKind = "dshow_input" } } });
        obs.Answers["GetInputPropertiesListPropertyItems"] = (true, 100, "", new
        {
            propertyItems = new object[]
            {
                new { itemEnabled = true, itemName = "Elgato Facecam 4K", itemValue = "facecam" },
                new { itemEnabled = false, itemName = "Logitech C920", itemValue = "c920" },
            },
        });
        return obs;
    }

    [Theory]
    [InlineData("facecam", ObsCameraState.Listed)]
    [InlineData("c920", ObsCameraState.NotListed)]
    [InlineData("left-at-the-old-venue", ObsCameraState.NotListed)]
    [InlineData("", ObsCameraState.NoDevice)]
    public async Task BugHunt26_4_The_camera_source_is_read_against_obss_own_list_with_gets_only(string device, ObsCameraState expected)
    {
        using var obs = CameraObs(device);
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var look = await ObsSetup.CameraStateAsync(link, CancellationToken.None);

        Assert.Equal(expected, look.State);
        Assert.Equal(device, look.Device);
        Assert.Equal(2, look.Cameras!.Count);
        Assert.All(obs.RequestTypes, t => Assert.StartsWith("Get", t));
    }

    [Fact]
    public async Task BugHunt26_4_A_camera_list_obs_did_not_give_is_not_read_which_is_not_the_same_as_not_listed()
    {
        using var obs = CameraObs("facecam");
        obs.Answers["GetInputPropertiesListPropertyItems"] = (false, 600, "No source was found.", null);
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var look = await ObsSetup.CameraStateAsync(link, CancellationToken.None);

        Assert.Equal(ObsCameraState.ListNotRead, look.State);
        Assert.Null(look.Cameras);
        Assert.Null(await ObsSetup.CameraListAsync(link, CancellationToken.None));

        // The list the Camera box fills from is still just empty, as before.
        Assert.Empty(await ObsSetup.CamerasAsync(link, CancellationToken.None));

        // An answer with an empty list in it IS read: OBS sees no camera.
        obs.Answers["GetInputPropertiesListPropertyItems"] = (true, 100, "", new { propertyItems = Array.Empty<object>() });
        var none = await ObsSetup.CameraStateAsync(link, CancellationToken.None);
        Assert.Equal(ObsCameraState.NotListed, none.State);
        Assert.Empty(none.Cameras!);
    }

    [Fact]
    public async Task BugHunt26_4_No_camera_source_is_not_known()
    {
        using var obs = new FakeObs();
        obs.Answers["GetInputSettings"] = (false, 600, "No source was found by the name of `HeatCaller camera`.", null);
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var look = await ObsSetup.CameraStateAsync(link, CancellationToken.None);

        Assert.Equal(ObsCameraState.NotKnown, look.State);
        Assert.Null(look.Device);
        Assert.DoesNotContain("GetInputPropertiesListPropertyItems", obs.RequestTypes);
    }
}
