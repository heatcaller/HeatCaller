using System.Text.Json;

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

    // ---------------------------------------------------------------- #2, lookback: a camera put back goes behind the graphics

    /// <summary>HeatCaller's collection in use with every scene, each holding <paramref name="inEach"/>.</summary>
    private static ObsSetupInputs SetUpWith(Func<string, IReadOnlyList<string>> inEach) => Inputs() with
    {
        CurrentCollection = ObsSetupPlan.Collection,
        Collections = ["Untitled", ObsSetupPlan.Collection],
        Scenes = ObsSetupPlan.AllScenes,
        SceneItems = ObsSetupPlan.AllScenes.ToDictionary(s => s, inEach),
        Inputs = [ObsSetupPlan.CameraInput, ObsSetupPlan.OverlayInput, ObsSetupPlan.CardInput],
    };

    [Fact]
    public void BugHunt26_2_Lookback_A_camera_put_back_is_sent_behind_in_every_scene_that_already_held_something()
    {
        // The camera was deleted from every scene; the overlay and the card are still there.
        var noCamera = SetUpWith(scene => new[] { ObsSetupPlan.RaceScenes.Contains(scene) ? ObsSetupPlan.OverlayInput : ObsSetupPlan.CardInput });

        // Only Starting soon used to be done, so in a race scene the camera went on top of the overlay.
        Assert.Equal(ObsSetupPlan.CameraScenes, ObsSetupPlan.CameraGoesBehindIn(noCamera));

        // Missing from one race scene only.
        var oneGone = SetUpWith(scene => scene == ObsSetupPlan.Racing
            ? new[] { ObsSetupPlan.OverlayInput }
            : new[] { ObsSetupPlan.CameraInput, ObsSetupPlan.OverlayInput });
        Assert.Equal([ObsSetupPlan.Racing], ObsSetupPlan.CameraGoesBehindIn(oneGone));

        // The plan really adds it there (and nowhere it already is).
        Assert.Single(ObsSetupPlan.Build(oneGone).Steps, s => s.RequestType == "CreateSceneItem" && s.Words == "Add the camera to Racing");
    }

    [Fact]
    public void BugHunt26_2_Lookback_Nothing_is_moved_where_the_camera_goes_in_first_or_is_there_already()
    {
        // Whole: nothing added, nothing moved.
        Assert.Empty(ObsSetupPlan.CameraGoesBehindIn(SetUpWith(_ => [ObsSetupPlan.CameraInput, ObsSetupPlan.OverlayInput, ObsSetupPlan.CardInput])));

        // Empty scenes (a set-up that stopped after making them): the camera goes in first, so it is at the back.
        Assert.Empty(ObsSetupPlan.CameraGoesBehindIn(SetUpWith(_ => [])));

        // Another collection in use, or a new one: its scenes are made new.
        Assert.Empty(ObsSetupPlan.CameraGoesBehindIn(Inputs()));

        // A scene that isn't there is made new too.
        var noRacing = SetUpWith(_ => [ObsSetupPlan.OverlayInput]) with { Scenes = ObsSetupPlan.AllScenes.Where(s => s != ObsSetupPlan.Racing).ToList() };
        Assert.DoesNotContain(ObsSetupPlan.Racing, ObsSetupPlan.CameraGoesBehindIn(noRacing));

        // Be right back and That's it never hold the camera.
        var all = ObsSetupPlan.CameraGoesBehindIn(SetUpWith(_ => [ObsSetupPlan.CardInput]));
        Assert.DoesNotContain(ObsSetupPlan.BeRightBack, all);
        Assert.DoesNotContain(ObsSetupPlan.ThatsIt, all);
    }

    [Fact]
    public async Task BugHunt26_2_Lookback_Set_up_obs_sends_a_camera_it_put_back_behind_the_graphics_in_the_race_scenes()
    {
        // HeatCaller's collection in use, every scene there with something in it, and no camera in any.
        using var obs = new FakeObs();
        obs.Answers["GetSceneCollectionList"] = (true, 100, "", new { currentSceneCollectionName = ObsSetupPlan.Collection, sceneCollections = new[] { "Untitled", ObsSetupPlan.Collection } });
        obs.Answers["GetSceneList"] = (true, 100, "", new { scenes = ObsSetupPlan.AllScenes.Select(s => new { sceneName = s }).ToArray() });
        obs.Answers["GetInputList"] = (true, 100, "", new { inputs = new[] { new { inputName = ObsSetupPlan.CameraInput }, new { inputName = ObsSetupPlan.OverlayInput }, new { inputName = ObsSetupPlan.CardInput } } });
        obs.Answers["GetSceneItemList"] = (true, 100, "", new { sceneItems = new[] { new { sourceName = ObsSetupPlan.OverlayInput }, new { sourceName = ObsSetupPlan.CardInput } } });
        obs.Answers["GetSpecialInputs"] = (true, 100, "", new { desktop1 = "Desktop Audio", mic1 = "Mic/Aux" });
        obs.Answers["GetProfileParameter"] = (true, 100, "", new { parameterValue = "Simple", defaultParameterValue = "Simple" });
        obs.Answers["GetSceneItemId"] = (true, 100, "", new { sceneItemId = 7 });
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var report = await ObsSetup.RunAsync(link, Choices(null), null, CancellationToken.None);

        Assert.True(report.Done, report.Words);

        var requests = obs.Requests.ToList();
        string SceneOf((string Type, string Data) r) => JsonDocument.Parse(r.Data).RootElement.GetProperty("sceneName").GetString() ?? string.Empty;
        var added = requests.Where(r => r.Type == "CreateSceneItem").Select(SceneOf).ToList();
        var sentBack = requests.Where(r => r.Type == "SetSceneItemIndex").Select(SceneOf).ToList();

        Assert.Equal(ObsSetupPlan.CameraScenes.OrderBy(s => s), added.OrderBy(s => s));

        // Every scene the camera was added to, not Starting soon alone.
        Assert.Equal(ObsSetupPlan.CameraScenes.OrderBy(s => s), sentBack.OrderBy(s => s));
        Assert.All(requests.Where(r => r.Type == "SetSceneItemIndex"), r => Assert.Equal(0, JsonDocument.Parse(r.Data).RootElement.GetProperty("sceneItemIndex").GetInt32()));

        // After the adding, and said in words that are true of a race scene.
        Assert.True(requests.FindLastIndex(r => r.Type == "CreateSceneItem") < requests.FindIndex(r => r.Type == "SetSceneItemIndex"));
        Assert.Contains(report.Steps, s => s.Words == "Put the camera behind the graphics in Racing: done.");
        Assert.Contains(report.Steps, s => s.Words == "Put the camera behind the card in Starting soon: done.");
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

    // ---------------------------------------------------------------- merged with the camera watch: one rule for "is this camera in OBS's list"

    private const string FacecamOldSocket = "Elgato Facecam 4K:\\\\?\\usb#vid_0fd9&pid_0092#6&4d45f09";
    private const string FacecamNewSocket = "Elgato Facecam 4K:\\\\?\\usb#vid_0fd9&pid_0092#7&1aa2b3c";
    private const string LaptopCamera = "Integrated Camera:\\\\?\\usb#vid_04f2";

    /// <summary>The Facecam moved to another USB socket: OBS keeps the old id greyed out and lists the camera under a new one.</summary>
    private static readonly IReadOnlyList<ObsCamera> MovedSocket =
    [
        new("Integrated Camera", LaptopCamera, true),
        new("Elgato Facecam 4K", FacecamOldSocket, false),
        new("Elgato Facecam 4K", FacecamNewSocket, true),
    ];

    /// <summary>The Facecam's cord pulled: only the greyed-out entry is left.</summary>
    private static readonly IReadOnlyList<ObsCamera> CordPulled =
    [
        new("Integrated Camera", LaptopCamera, true),
        new("Elgato Facecam 4K", FacecamOldSocket, false),
    ];

    [Fact]
    public void BugHunt26_Merged_A_camera_moved_to_another_usb_socket_is_listed_to_the_look_as_it_is_plugged_in_to_the_watch()
    {
        // Before: the look wanted the exact id and said "not listed" (the light: "OBS has no camera
        // picked") while the 5-second watch, matching by name too, said plugged in over a moving picture.
        Assert.Equal(ObsCameraState.Listed, ObsSetup.CameraStateOf(FacecamOldSocket, MovedSocket));
        Assert.True(ObsSetup.CameraPluggedIn(FacecamOldSocket, MovedSocket));

        // The one rule both ask: the exact id first, else the same name, and only a camera OBS can use.
        Assert.Equal(FacecamNewSocket, ObsSetup.ListedCamera(FacecamOldSocket, MovedSocket)?.DeviceId);
        Assert.Equal(FacecamNewSocket, ObsSetup.ListedCamera(FacecamNewSocket, MovedSocket)?.DeviceId);
        Assert.Equal(LaptopCamera, ObsSetup.ListedCamera(LaptopCamera, MovedSocket)?.DeviceId);

        // The cord pulled is still not a camera, to either.
        Assert.Null(ObsSetup.ListedCamera(FacecamOldSocket, CordPulled));
        Assert.Equal(ObsCameraState.NotListed, ObsSetup.CameraStateOf(FacecamOldSocket, CordPulled));
        Assert.False(ObsSetup.CameraPluggedIn(FacecamOldSocket, CordPulled));

        // An id with no name in it only ever matches itself; no id matches nothing.
        Assert.Null(ObsSetup.ListedCamera("c920", [new("Logitech C920", "c920-other", true)]));
        Assert.Null(ObsSetup.ListedCamera(string.Empty, MovedSocket));
        Assert.Null(ObsSetup.ListedCamera(null, MovedSocket));
    }

    [Theory]
    [InlineData(FacecamOldSocket)]
    [InlineData(FacecamNewSocket)]
    [InlineData(LaptopCamera)]
    [InlineData("Logitech C920:\\\\?\\usb#vid_046d")]
    [InlineData("left-at-the-old-venue")]
    public void BugHunt26_Merged_The_look_and_the_watch_agree_about_a_camera_when_obs_lists_any(string device)
    {
        // (An empty list is left as it was: "not listed" to the look, "says nothing" to the watch.)
        foreach (var list in new[] { MovedSocket, CordPulled })
        {
            Assert.Equal(ObsSetup.CameraStateOf(device, list) == ObsCameraState.Listed, ObsSetup.CameraPluggedIn(device, list) == true);
        }
    }
}
