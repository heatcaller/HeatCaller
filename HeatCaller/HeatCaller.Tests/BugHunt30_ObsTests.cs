using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 30 (1 Dec 2026), fixer C: the OBS link after a refused password
/// (C1), a stop the director asked for while OBS was reconnecting (C2), a
/// full-size camera left with no bounds (C3), and Go live filling the
/// picture on an OBS that was set up before the fill went in (C4).
/// </summary>
public sealed class BugHunt30_ObsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly DateTime Now = new(2026, 12, 1, 21, 0, 0, DateTimeKind.Utc);

    // --- C1: a refused password, then the fix made on OBS's side ------------

    [Fact]
    public void C1_After_a_refusal_a_TryNow_knocks_once_more_and_nothing_else_does()
    {
        var target = new ObsLink.Target("192.168.1.142", 4455, "pw");

        Assert.True(ObsLink.StillWaitingAfterRefusal(target, target, kicksAtRefusal: 3, kicksNow: 3));
        Assert.False(ObsLink.StillWaitingAfterRefusal(target, target, kicksAtRefusal: 3, kicksNow: 4));
        Assert.False(ObsLink.StillWaitingAfterRefusal(target, target with { Password = "new" }, 3, 3));
        Assert.False(ObsLink.StillWaitingAfterRefusal(null, target, 3, 3));
    }

    [Fact]
    public async Task C1_OBS_given_HeatCallers_password_connects_on_the_next_Go_live_or_Start_OBS()
    {
        using var obs = new FakeObs(password: "obs-side");
        var settings = TestLinks.Settings(obs.Port, "heatcaller-side");
        using var link = TestLinks.Make(settings, samePc: false);
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.Problem == ObsProblem.PasswordRefused), link.State);

        // The director sets OBS's password to the one HeatCaller has, on the OBS PC.
        obs.Password = "heatcaller-side";
        await Task.Delay(800);
        Assert.Equal(1, obs.PasswordRefusals);
        Assert.False(link.Status.Connected);

        // Before: Go live's TryNow never reached the refused wait, so this stayed refused all night.
        link.TryNow();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);
        Assert.Equal(ObsProblem.None, link.Problem);
    }

    [Fact]
    public async Task C1_A_TryNow_still_refused_knocks_once_and_then_waits_again()
    {
        using var obs = new FakeObs(password: "right");
        var settings = TestLinks.Settings(obs.Port, "wrong");
        using var link = TestLinks.Make(settings, samePc: false);
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.Problem == ObsProblem.PasswordRefused), link.State);
        link.TryNow();
        Assert.True(await TestLinks.Within(Wait, () => obs.PasswordRefusals == 2), $"{obs.PasswordRefusals} refusals");

        // Still keen for a minute after TryNow, yet no knocking every second: OBS's pop-up comes once per press.
        await Task.Delay(1500);
        Assert.Equal(2, obs.PasswordRefusals);
        Assert.Equal(ObsProblem.PasswordRefused, link.Problem);
    }

    // --- C2: Stop pressed while OBS was reconnecting ------------------------

    [Fact]
    public void C2_A_stop_the_director_asked_for_while_reconnecting_is_not_OBS_giving_up()
    {
        var reconnecting = new ObsStatus { Connected = true, Streaming = true, Reconnecting = true };

        // Before: this was "OBS lost YouTube, tried again, and gave up" for half an hour.
        var stopped = reconnecting.WithStopWanted().WithStreamEvent(false, Now);
        Assert.Null(stopped.GaveUpUtc);
        Assert.False(stopped.Streaming);

        // Not asked for: still OBS giving up.
        Assert.Equal(Now, reconnecting.WithStreamEvent(false, Now).GaveUpUtc);

        // Stop after OBS really gave up: the give-up goes, so the light stops offering Go live.
        var gaveUp = reconnecting.WithStreamEvent(false, Now);
        Assert.Null(gaveUp.WithStopWanted().GaveUpUtc);
        Assert.Equal(StreamChain.Light.Off, StreamChain.ObsToYouTube(new StreamChain.Input
        {
            VideoOn = true,
            Obs = StreamChain.ObsState.Connected,
            ObsGaveUpUtc = gaveUp.WithStopWanted().GaveUpUtc,
            NowUtc = Now.AddMinutes(1),
        }).Light);
    }

    [Fact]
    public void C2_The_wanted_stop_is_dropped_when_the_stream_starts_again()
    {
        var wanted = new ObsStatus { Connected = true, Streaming = true }.WithStopWanted();
        Assert.True(wanted.StopWanted);

        var started = wanted.WithStreamEvent(false, Now).WithStreamEvent(true, Now.AddMinutes(5));
        Assert.False(started.StopWanted);

        // So a give-up on the new stream is one again.
        var reconnecting = started with { Reconnecting = true };
        Assert.Equal(Now.AddMinutes(6), reconnecting.WithStreamEvent(false, Now.AddMinutes(6)).GaveUpUtc);

        // A start the heartbeat sees, with no event heard, drops it too; one still streaming keeps it.
        using var live = JsonDocument.Parse("""{"outputActive":true,"outputReconnecting":true}""");
        Assert.False(wanted.WithStreamEvent(false, Now).WithStreamStatus(live.RootElement, Now).StopWanted);
        Assert.True(wanted.WithStreamStatus(live.RootElement, Now).StopWanted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task C2_Against_OBS_a_stop_mid_reconnect_is_a_give_up_only_when_nobody_asked_for_it(bool asked)
    {
        using var obs = new FakeObs(password: null) { Streaming = true };
        // OBS's heartbeat answers say it is still reconnecting, as a real one would.
        obs.Answers["GetStreamStatus"] = (true, 100, "", new { outputActive = true, outputReconnecting = true, outputDuration = 60000 });
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        await obs.SendEventAsync("StreamStateChanged", new { outputActive = true, outputState = "OBS_WEBSOCKET_OUTPUT_RECONNECTING" });
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Reconnecting), link.State);

        if (asked)
        {
            // HeatCaller sending OBS StopStream counts as asking.
            await link.RequestAsync("StopStream", null, TimeSpan.FromSeconds(2), CancellationToken.None);
            Assert.True(link.Status.StopWanted);
        }

        await obs.StreamStateAsync(false);
        Assert.True(await TestLinks.Within(Wait, () => !link.Status.Streaming), link.State);

        if (asked)
        {
            Assert.Null(link.Status.GaveUpUtc);
        }
        else
        {
            Assert.NotNull(link.Status.GaveUpUtc);
        }
    }

    // --- C3: a camera that was 1920x1080 at Set up OBS ----------------------

    [Fact]
    public async Task C3_A_full_size_camera_gets_its_bounds_so_a_later_camera_fits_too()
    {
        var obs = new ScenesObs((1920, 1080), new ObsSetupPlan.Placement(0, 0, 1, 1, 0, "OBS_BOUNDS_NONE", 1920, 1080));

        // Before: skipped, so a 720p stand-in later sat small in the top-left corner.
        var result = Assert.Single(await ObsSetup.FillThePictureAsync(obs, ObsSetupPlan.Racing, CancellationToken.None));
        Assert.True(result.Done, result.Words);
        var set = Assert.Single(obs.Sent, s => s.Type == "SetSceneItemTransform").Data;
        Assert.Equal("OBS_BOUNDS_SCALE_INNER", set.GetProperty("sceneItemTransform").GetProperty("boundsType").GetString());
    }

    // --- C4: Go live on an OBS set up before the fill went in ---------------

    [Fact]
    public void C4_Go_live_fills_the_picture_only_on_a_whole_collection_not_just_set_up_and_not_recording()
    {
        Assert.True(StreamNightRules.GoLiveFitsThePicture(collectionCurrent: true, whole: true, setUpJustNow: false, recording: false));
        Assert.True(StreamNightRules.GoLiveFitsThePicture(true, null, false, false));
        Assert.False(StreamNightRules.GoLiveFitsThePicture(true, true, setUpJustNow: true, false)); // Set up OBS did it
        Assert.False(StreamNightRules.GoLiveFitsThePicture(false, true, false, false));
        Assert.False(StreamNightRules.GoLiveFitsThePicture(true, false, false, false));
        Assert.False(StreamNightRules.GoLiveFitsThePicture(true, true, false, recording: true));
    }

    [Fact]
    public async Task C4_A_small_camera_set_up_before_is_made_to_fill_every_scene_it_is_in()
    {
        var obs = new ScenesObs((1920, 1080), new ObsSetupPlan.Placement(0, 0, 1, 1, 0, "OBS_BOUNDS_NONE", 1280, 720));

        var results = await ObsSetup.FitThePictureAsync(obs, CancellationToken.None);

        var cameraScenes = ObsSetupPlan.FillsThePicture.Single(f => f.Source == ObsSetupPlan.CameraInput).Scenes;
        Assert.Equal(cameraScenes.Count, results.Count);
        Assert.All(results, r => Assert.True(r.Done, r.Words));
        Assert.Equal(cameraScenes.Count, obs.Sent.Count(s => s.Type == "SetSceneItemTransform"));
    }

    [Theory]
    [InlineData(2560, 1440)]
    [InlineData(0, 0)] // OBS didn't say
    public async Task C4_A_canvas_not_known_to_be_1920x1080_is_left_alone(int width, int height)
    {
        var obs = new ScenesObs(width > 0 ? (width, height) : null, new ObsSetupPlan.Placement(0, 0, 1, 1, 0, "OBS_BOUNDS_NONE", 1280, 720));

        Assert.Empty(await ObsSetup.FitThePictureAsync(obs, CancellationToken.None));
        Assert.DoesNotContain(obs.Sent, s => s.Type is "GetSceneItemList" or "SetSceneItemTransform");
    }

    [Fact]
    public async Task C4_A_camera_already_fitted_is_not_sent_again()
    {
        var obs = new ScenesObs((1920, 1080), new ObsSetupPlan.Placement(0, 0, 1, 1, 0, "OBS_BOUNDS_SCALE_INNER", 1280, 720));
        Assert.Empty(await ObsSetup.FitThePictureAsync(obs, CancellationToken.None));
        Assert.DoesNotContain(obs.Sent, s => s.Type == "SetSceneItemTransform");
    }

    /// <summary>A stand-in OBS: a canvas (or none said), and HeatCaller's camera (id 7) in every scene at one placement.</summary>
    private sealed class ScenesObs((int Width, int Height)? canvas, ObsSetupPlan.Placement camera) : IObsRequests
    {
        public List<(string Type, JsonElement Data)> Sent { get; } = new();

        public bool ObsIsThisPc => true;

        public Task<JsonElement?> RequestAsync(string type, object? data, TimeSpan timeout, CancellationToken token)
        {
            lock (Sent)
            {
                Sent.Add((type, JsonSerializer.SerializeToElement(data)));
            }

            var transform = new
            {
                positionX = camera.X, positionY = camera.Y, scaleX = camera.ScaleX, scaleY = camera.ScaleY, rotation = camera.Rotation,
                boundsType = camera.BoundsType, sourceWidth = camera.SourceWidth, sourceHeight = camera.SourceHeight,
            };

            object? answer = type switch
            {
                "GetVideoSettings" => canvas is { } c ? new { baseWidth = c.Width, baseHeight = c.Height, outputWidth = c.Width, outputHeight = c.Height } : new { },
                "GetSceneItemList" => new { sceneItems = new object[] { new { sceneItemId = 7, sourceName = ObsSetupPlan.CameraInput, sceneItemTransform = transform } } },
                _ => new { },
            };

            return Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { requestType = type, requestStatus = new { result = true, code = 100 }, responseData = answer }));
        }

        public Task<JsonElement?> WaitForEventAsync(string eventType, Func<JsonElement, bool>? match, TimeSpan timeout, CancellationToken token) =>
            Task.FromResult<JsonElement?>(null);
    }
}
