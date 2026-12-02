using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// Stream setup plan S3, S9.3, S11.2, S11.3 and S5.2 (28 Nov 2026):
/// HeatCaller sets OBS up in a scene collection of its own, never while OBS
/// is live, and the stream key goes to OBS only on this laptop. All of it is
/// run against a stand-in OBS, never the real one.
/// </summary>
public class StreamSetupObsSetupTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private static ObsSetupInputs Fresh(bool samePc = true) => new()
    {
        SamePc = samePc,
        OverlayUrl = samePc ? "http://localhost:8080/overlay/auto" : "http://192.168.1.142:8080/overlay/auto",
        StreamAudioUrl = ObsSetupPlan.StreamAudioUrlFor(samePc ? "http://localhost:8080" : "http://192.168.1.142:8080/"),
        CameraDeviceId = "Elgato Facecam 4K:\\\\?\\usb#22vid_0fd9",
        Quality = StreamQuality.For(20, true),
        OutputMode = ObsOutputMode.Simple,
        CurrentCollection = "Untitled",
        Collections = ["Untitled"],
        AudioToMute = ["Desktop Audio", "Mic/Aux"],
    };

    private static string Json(object? data) => JsonSerializer.Serialize(data);

    private static List<string> Lines(ObsSetupPlan plan) =>
        plan.Steps.Select(s => s.RequestType + " " + Json(s.Data)).ToList();

    [Theory]
    [InlineData(true, false, false, "Stop the stream first.")]
    [InlineData(false, true, false, "Stop the stream first.")]
    [InlineData(false, false, true, "Stop OBS's recording first.")]
    public void Nothing_is_planned_while_obs_is_live(bool obsStreaming, bool heatCallerStreaming, bool recording, string words)
    {
        var plan = ObsSetupPlan.Build(Fresh() with { ObsStreaming = obsStreaming, HeatCallerStreaming = heatCallerStreaming, ObsRecording = recording });

        Assert.Equal(words, plan.Refusal);
        Assert.Empty(plan.Steps);
    }

    [Fact]
    public void A_fresh_obs_gets_its_own_collection_with_every_scene_first()
    {
        var plan = ObsSetupPlan.Build(Fresh());
        var steps = plan.Steps;

        Assert.Null(plan.Refusal);
        Assert.True(plan.LookAgainAfterFirstStep);
        Assert.Equal("CreateSceneCollection", steps[0].RequestType);
        Assert.Contains($"\"sceneCollectionName\":\"{ObsSetupPlan.Collection}\"", Json(steps[0].Data));

        var made = steps.Where(s => s.RequestType == "CreateScene").Select(s => JsonSerializer.SerializeToElement(s.Data).GetProperty("sceneName").GetString()).ToList();
        Assert.Equal(["Starting soon", "Grid", "Racing", "Result", "Between races", "Be right back", "That's it for tonight"], made);

        // The user's own collection is never named in any step.
        Assert.DoesNotContain(Lines(plan), l => l.Contains("Untitled"));
    }

    [Fact]
    public void The_camera_goes_in_before_the_overlay_in_every_race_scene()
    {
        var lines = Lines(ObsSetupPlan.Build(Fresh()));

        int Index(string start, string contains) => lines.FindIndex(l => l.StartsWith(start) && l.Contains(contains));

        var camera = Index("CreateInput", "\"inputKind\":\"dshow_input\"");
        var overlay = Index("CreateInput", "\"inputKind\":\"browser_source\"");
        Assert.True(camera >= 0 && overlay > camera);
        // WHY (29 Nov 2026, Asher: "graphics on a black background"): Starting soon has the camera too, made there first.
        Assert.Contains("\"sceneName\":\"Starting soon\"", lines[camera]);
        Assert.Contains("\"video_device_id\":\"Elgato Facecam 4K", lines[camera]);

        Assert.Contains(lines, l => l.StartsWith("CreateSceneItem") && l.Contains("\"sceneName\":\"Grid\"") && l.Contains("HeatCaller camera"));

        foreach (var scene in new[] { "Racing", "Result", "Between races" })
        {
            var cam = lines.FindIndex(l => l.StartsWith("CreateSceneItem") && l.Contains($"\"sceneName\":\"{scene}\"") && l.Contains("HeatCaller camera"));
            var over = lines.FindIndex(l => l.StartsWith("CreateSceneItem") && l.Contains($"\"sceneName\":\"{scene}\"") && l.Contains("HeatCaller overlay"));
            Assert.True(cam >= 0 && over > cam, scene);
        }

        // Not in the pause or the close: "Be right back" is for when the camera fails.
        Assert.DoesNotContain(lines, l => l.Contains("HeatCaller camera") && l.Contains("Be right back"));
        Assert.DoesNotContain(lines, l => l.Contains("HeatCaller camera") && l.Contains("That's it for tonight"));
    }

    [Fact]
    public void An_obs_set_up_before_gets_the_camera_added_to_starting_soon()
    {
        // Asher's OBS on 29 Nov 2026: set up when Starting soon had only the card and the sound.
        var before = ObsSetupPlan.AllScenes.ToDictionary(s => s, s => (IReadOnlyList<string>)(ObsSetupPlan.RaceScenes.Contains(s)
            ? [ObsSetupPlan.CameraInput, ObsSetupPlan.OverlayInput, ObsSetupPlan.SoundInput]
            : [ObsSetupPlan.CardInput, ObsSetupPlan.SoundInput]));

        var lines = Lines(ObsSetupPlan.Build(Fresh() with
        {
            CurrentCollection = ObsSetupPlan.Collection,
            Collections = ["Untitled", ObsSetupPlan.Collection],
            Scenes = ObsSetupPlan.AllScenes.ToList(),
            Inputs = [ObsSetupPlan.CameraInput, ObsSetupPlan.OverlayInput, ObsSetupPlan.CardInput, ObsSetupPlan.SoundInput, "Desktop Audio", "Mic/Aux"],
            SceneItems = before,
        }));

        var added = Assert.Single(lines, l => l.StartsWith("CreateSceneItem") && l.Contains(ObsSetupPlan.CameraInput));
        Assert.Contains("\"sceneName\":\"Starting soon\"", added);
        Assert.Equal(["Starting soon", "Grid", "Racing", "Result", "Between races"], ObsSetupPlan.CameraScenes);
    }

    [Fact]
    public void The_overlay_is_1920_by_1080_at_60_and_keeps_running_hidden()
    {
        var overlay = ObsSetupPlan.Build(Fresh()).Steps.Single(s => s.RequestType == "CreateInput" && Json(s.Data).Contains("browser_source"));
        var settings = JsonSerializer.SerializeToElement(overlay.Data).GetProperty("inputSettings");

        Assert.Equal("http://localhost:8080/overlay/auto", settings.GetProperty("url").GetString());
        Assert.Equal(1920, settings.GetProperty("width").GetInt32());
        Assert.Equal(1080, settings.GetProperty("height").GetInt32());
        Assert.Equal(60, settings.GetProperty("fps").GetInt32());
        Assert.True(settings.GetProperty("fps_custom").GetBoolean());
        Assert.False(settings.GetProperty("shutdown").GetBoolean());
    }

    [Theory]
    [InlineData(true, "http://localhost:8080/stream-audio")]
    [InlineData(false, "http://192.168.1.142:8080/stream-audio")]
    public void Heatcallers_stream_mix_replaces_desktop_audio_and_the_mic_on_either_layout(bool samePc, string url)
    {
        var plan = ObsSetupPlan.Build(Fresh(samePc));
        var lines = Lines(plan);

        // A media source playing the laptop's stream mix, never a capture of
        // HeatCaller's program sound (that hears unsafe music, with no limiter).
        Assert.DoesNotContain(lines, l => l.Contains("wasapi_process_output_capture"));
        var sound = plan.Steps.Single(s => s.RequestType == "CreateInput" && Json(s.Data).Contains("ffmpeg_source"));
        var data = JsonSerializer.SerializeToElement(sound.Data);
        Assert.Equal("HeatCaller sound", data.GetProperty("inputName").GetString());
        var settings = data.GetProperty("inputSettings");
        Assert.False(settings.GetProperty("is_local_file").GetBoolean());
        Assert.Equal(url, settings.GetProperty("input").GetString());
        Assert.False(settings.GetProperty("restart_on_activate").GetBoolean());
        Assert.False(settings.GetProperty("close_when_inactive").GetBoolean());

        Assert.Equal(6, lines.Count(l => l.StartsWith("CreateSceneItem") && l.Contains("HeatCaller sound")));
        Assert.Contains(lines, l => l == "SetInputAudioMonitorType {\"inputName\":\"HeatCaller sound\",\"monitorType\":\"OBS_MONITORING_TYPE_NONE\"}");
        Assert.Contains(lines, l => l == "SetInputMute {\"inputName\":\"Desktop Audio\",\"inputMuted\":true}");
        Assert.Contains(lines, l => l == "SetInputMute {\"inputName\":\"Mic/Aux\",\"inputMuted\":true}");
    }

    [Fact]
    public void Without_a_stream_mix_address_the_sound_is_left_alone()
    {
        var lines = Lines(ObsSetupPlan.Build(Fresh() with { StreamAudioUrl = null }));

        Assert.DoesNotContain(lines, l => l.Contains("ffmpeg_source") || l.StartsWith("SetInputMute"));
    }

    [Fact]
    public void Simple_mode_gets_the_bitrate_and_advanced_mode_is_told_what_to_type()
    {
        var simple = Lines(ObsSetupPlan.Build(Fresh()));
        Assert.Contains("SetVideoSettings {\"baseWidth\":1920,\"baseHeight\":1080,\"outputWidth\":1920,\"outputHeight\":1080,\"fpsNumerator\":60,\"fpsDenominator\":1}", simple);
        Assert.Contains("SetProfileParameter {\"parameterCategory\":\"SimpleOutput\",\"parameterName\":\"VBitrate\",\"parameterValue\":\"9000\"}", simple);
        Assert.Contains("SetProfileParameter {\"parameterCategory\":\"Output\",\"parameterName\":\"Reconnect\",\"parameterValue\":\"true\"}", simple);

        var advanced = ObsSetupPlan.Build(Fresh() with { OutputMode = ObsOutputMode.Advanced });
        Assert.DoesNotContain(advanced.Steps, s => Json(s.Data).Contains("VBitrate"));
        var manual = advanced.Steps.Single(s => s.RequestType == ObsStep.Manual);
        Assert.Contains("Bitrate 9000 Kbps, Keyframe Interval 2 s", manual.Words);

        var slower = Lines(ObsSetupPlan.Build(Fresh() with { Quality = StreamQuality.For(8, false) }));
        Assert.Contains(slower, l => l.StartsWith("SetVideoSettings") && l.Contains("\"outputWidth\":1280") && l.Contains("\"fpsNumerator\":30"));
    }

    [Fact]
    public void It_opens_on_starting_soon_and_tidies_the_empty_scene()
    {
        var steps = ObsSetupPlan.Build(Fresh()).Steps;

        Assert.Equal("SetCurrentProgramScene", steps[^1].RequestType);
        Assert.Contains("Starting soon", Json(steps[^1].Data));
        Assert.Contains(steps, s => s.RequestType == "RemoveScene" && Json(s.Data).Contains("\"Scene\"") && s.Optional);
    }

    [Fact]
    public void An_earlier_heatcaller_collection_is_switched_to_then_looked_at()
    {
        var plan = ObsSetupPlan.Build(Fresh() with { Collections = ["Untitled", ObsSetupPlan.Collection] });

        Assert.True(plan.LookAgainAfterFirstStep);
        Assert.Single(plan.Steps);
        Assert.Equal("SetCurrentSceneCollection", plan.Steps[0].RequestType);
    }

    [Fact]
    public void Doing_it_again_only_adds_whats_missing()
    {
        var everything = ObsSetupPlan.AllScenes.ToDictionary(s => s, s => (IReadOnlyList<string>)(ObsSetupPlan.RaceScenes.Contains(s)
            ? [ObsSetupPlan.CameraInput, ObsSetupPlan.OverlayInput, ObsSetupPlan.SoundInput]
            : s == ObsSetupPlan.StartingSoon ? [ObsSetupPlan.CameraInput, ObsSetupPlan.SoundInput] : [ObsSetupPlan.SoundInput]));
        everything["Racing"] = [ObsSetupPlan.CameraInput, ObsSetupPlan.SoundInput];

        var plan = ObsSetupPlan.Build(Fresh() with
        {
            CurrentCollection = ObsSetupPlan.Collection,
            Collections = ["Untitled", ObsSetupPlan.Collection],
            Scenes = ObsSetupPlan.AllScenes.ToList(),
            Inputs = [ObsSetupPlan.CameraInput, ObsSetupPlan.OverlayInput, ObsSetupPlan.SoundInput, "Desktop Audio", "Mic/Aux"],
            SceneItems = everything,
        });
        var lines = Lines(plan);

        Assert.False(plan.LookAgainAfterFirstStep);
        Assert.DoesNotContain(lines, l => l.StartsWith("CreateScene ") || l.StartsWith("CreateSceneCollection") || l.StartsWith("CreateInput") || l.StartsWith("RemoveScene"));
        Assert.Single(lines, l => l.StartsWith("CreateSceneItem"));
        Assert.Contains(lines, l => l.StartsWith("CreateSceneItem") && l.Contains("\"sceneName\":\"Racing\"") && l.Contains(ObsSetupPlan.OverlayInput));

        // The overlay's address and the camera are brought up to date.
        Assert.Contains(lines, l => l.StartsWith("SetInputSettings") && l.Contains(ObsSetupPlan.OverlayInput) && l.Contains("overlay/auto"));
        Assert.Contains(lines, l => l.StartsWith("SetInputSettings") && l.Contains(ObsSetupPlan.CameraInput));
    }

    [Fact]
    public void A_missing_overlay_address_is_refused()
    {
        Assert.NotNull(ObsSetupPlan.Build(Fresh() with { OverlayUrl = " " }).Refusal);
    }

    // --- Run against a stand-in OBS -----------------------------------------

    /// <summary>A stand-in OBS that keeps scene collections, scenes and inputs, enough to set up twice.</summary>
    internal static FakeObs StatefulObs(out Func<IReadOnlyList<string>> scenesNow)
    {
        var obs = new FakeObs();
        var collection = "Untitled";
        var collections = new List<string> { "Untitled" };
        var scenes = new Dictionary<string, List<string>> { ["Untitled"] = ["Scene"] };
        var items = new Dictionary<string, List<string>>();
        var inputs = new List<string>();

        void Refresh()
        {
            obs.Answers["GetSceneCollectionList"] = (true, 100, "", new { currentSceneCollectionName = collection, sceneCollections = collections.ToArray() });
            obs.Answers["GetSceneList"] = (true, 100, "", new { scenes = scenes[collection].Select(s => new { sceneName = s }).ToArray() });
            obs.Answers["GetInputList"] = (true, 100, "", new { inputs = inputs.Select(i => new { inputName = i }).ToArray() });
            obs.Answers["GetSceneItemList"] = (true, 100, "", new { sceneItems = Array.Empty<object>() });
        }

        obs.Answers["GetSpecialInputs"] = (true, 100, "", new { desktop1 = "Desktop Audio", desktop2 = (string?)null, mic1 = "Mic/Aux" });
        obs.Answers["GetProfileParameter"] = (true, 100, "", new { parameterValue = "Simple", defaultParameterValue = "Simple" });
        obs.Answers["GetInputPropertiesListPropertyItems"] = (true, 100, "", new
        {
            propertyItems = new[] { new { itemEnabled = true, itemName = "[HeatCaller.exe]: HeatCaller", itemValue = "HeatCaller:WindowsForms10:HeatCaller.exe" } },
        });
        Refresh();

        // The fake answers from its table; this keeps the table true as each request is taken in.
        //
        // WHY (30 Nov 2026, flaky CI since PR 397): the table was kept true by
        // a loop on its own thread that read the requests every 5 ms, after
        // the fake had already answered them. The flow sends CreateInput and
        // then GetInputList straight away; on a busy CI machine the loop had
        // not caught up, so GetInputList still listed no camera source, the
        // camera list came back as "not read", and Go live stopped at "OBS
        // didn't give its list of cameras" - a different few StreamSetupFlow
        // tests failing on each run, never on a quiet PC. Now the table
        // changes before the request is answered, as OBS's own state does.
        var gate = new object();

        obs.Taken = (type, data) =>
        {
            lock (gate)
            {
                var d = data.Length > 0 ? JsonDocument.Parse(data).RootElement : default;

                switch (type)
                {
                    case "CreateSceneCollection":
                        collection = d.GetProperty("sceneCollectionName").GetString()!;
                        collections.Add(collection);
                        scenes[collection] = ["Scene"];
                        break;
                    case "SetCurrentSceneCollection":
                        collection = d.GetProperty("sceneCollectionName").GetString()!;
                        break;
                    case "CreateScene":
                        scenes[collection].Add(d.GetProperty("sceneName").GetString()!);
                        break;
                    case "RemoveScene":
                        scenes[collection].Remove(d.GetProperty("sceneName").GetString()!);
                        break;
                    case "CreateInput":
                        inputs.Add(d.GetProperty("inputName").GetString()!);
                        break;
                }

                Refresh();
            }
        };

        scenesNow = () => scenes[collection];
        return obs;
    }

    [Fact]
    public async Task The_stand_in_obs_changes_its_state_before_it_answers_so_the_next_request_sees_it()
    {
        // WHY (30 Nov 2026, flaky CI since PR 397): StatefulObs caught up on a
        // loop of its own after answering, so a GetInputList sent straight
        // after CreateInput could still list nothing on a busy machine.
        using var obs = StatefulObs(out _);
        var settings = TestLinks.Settings(obs.Port);
        using var link = TestLinks.Make(settings, samePc: true);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        for (var i = 0; i < 20; i++)
        {
            var name = "Camera " + i;
            Assert.True(ObsJson.Succeeded(await link.RequestAsync("CreateInput", new { sceneName = "Scene", inputName = name, inputKind = "dshow_input" }, Wait, CancellationToken.None)));

            // Read with no wait at all: the table is already true when the answer arrives.
            Assert.Contains(name, JsonSerializer.Serialize(obs.Answers["GetInputList"].Data), StringComparison.Ordinal);

            var list = await link.RequestAsync("GetInputList", new { inputKind = "dshow_input" }, Wait, CancellationToken.None);
            Assert.Contains(name, ObsJson.Data(list).GetRawText(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Setting_up_runs_every_step_through_the_link_and_says_how_each_went()
    {
        using var obs = StatefulObs(out var scenesNow);
        var settings = TestLinks.Settings(obs.Port);
        using var link = TestLinks.Make(settings, samePc: true);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var said = new List<ObsStepResult>();
        var report = await ObsSetup.RunAsync(link, new ObsSetup.Choices(true, "http://localhost:8080/overlay/auto", "cam-1", false, StreamQuality.For(20, true), "http://localhost:8080/stream-audio"),
            new Progress<ObsStepResult>(r => { lock (said) { said.Add(r); } }), CancellationToken.None);

        Assert.True(report.Done, report.Words);
        Assert.Equal("OBS is set up for HeatCaller.", report.Words);
        Assert.All(report.Steps, s => Assert.True(s.Done, s.Words));
        Assert.Contains(report.Steps, s => s.Words == "Make the Racing scene: done.");

        var types = obs.RequestTypes.ToList();
        Assert.True(types.IndexOf("CreateSceneCollection") < types.IndexOf("CreateScene"));
        Assert.Contains("SetInputMute", types);
        Assert.Contains("SetVideoSettings", types);
        Assert.Equal("SetCurrentProgramScene", types.Last(t => !t.StartsWith("Get")));
        Assert.True(await TestLinks.Within(Wait, () =>
        {
            try { return scenesNow().SequenceEqual(ObsSetupPlan.AllScenes); }
            catch (InvalidOperationException) { return false; }
        }));
        Assert.DoesNotContain(obs.Requests, r => r.Type is "StartStream" or "StopStream" or "SetStreamServiceSettings");
    }

    [Fact]
    public async Task Setting_up_while_obs_streams_sends_nothing_but_looks()
    {
        using var obs = StatefulObs(out _);
        obs.Streaming = true;
        var settings = TestLinks.Settings(obs.Port);
        using var link = TestLinks.Make(settings);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var report = await ObsSetup.RunAsync(link, new ObsSetup.Choices(true, "http://localhost:8080/overlay/auto", null, false, null, null), null, CancellationToken.None);

        Assert.False(report.Done);
        Assert.Equal("Stop the stream first.", report.Words);
        Assert.All(obs.RequestTypes, t => Assert.StartsWith("Get", t));
    }

    [Fact]
    public async Task A_step_obs_refuses_stops_the_setup_with_obss_words()
    {
        using var obs = StatefulObs(out _);
        obs.Answers["SetVideoSettings"] = (false, 702, "Base resolution is not valid.", null);
        var settings = TestLinks.Settings(obs.Port);
        using var link = TestLinks.Make(settings);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var report = await ObsSetup.RunAsync(link, new ObsSetup.Choices(false, "http://192.168.1.142:8080/overlay/auto", null, false, StreamQuality.For(20, true), "http://192.168.1.142:8080/stream-audio"), null, CancellationToken.None);

        Assert.False(report.Done);
        Assert.Equal("Set the picture to 1080p60 didn't work. OBS said: Base resolution is not valid.", report.Words);
        Assert.DoesNotContain("SetCurrentProgramScene", obs.RequestTypes);
    }

    [Fact]
    public async Task The_stream_key_goes_to_obs_only_on_this_laptop()
    {
        using var obs = new FakeObs();
        var settings = TestLinks.Settings(obs.Port);

        using (var away = TestLinks.Make(settings, samePc: false))
        {
            away.Start();
            Assert.True(await TestLinks.Within(Wait, () => away.Status.Connected), away.State);

            var refused = await ObsSetup.PushStreamKeyAsync(away, "rtmps://a.rtmps.youtube.com:443/live2", "club-key-0000", CancellationToken.None);
            Assert.False(refused.Done);
            Assert.Contains("Copy it and paste it into OBS", refused.Words);
            Assert.DoesNotContain(obs.Requests, r => r.Data.Contains("club-key"));
        }

        using var here = TestLinks.Make(settings, samePc: true);
        here.Start();
        Assert.True(await TestLinks.Within(Wait, () => here.Status.Connected), here.State);

        var pushed = await ObsSetup.PushStreamKeyAsync(here, "rtmps://a.rtmps.youtube.com:443/live2", "club-key-0000", CancellationToken.None);
        Assert.True(pushed.Done, pushed.Words);
        var sent = obs.Requests.Single(r => r.Type == "SetStreamServiceSettings");
        Assert.Contains("\"streamServiceType\":\"rtmp_custom\"", sent.Data);
        Assert.Contains("\"server\":\"rtmps://a.rtmps.youtube.com:443/live2\"", sent.Data);
    }

    [Fact]
    public async Task Cameras_come_from_obss_own_list()
    {
        using var obs = new FakeObs();
        obs.Answers["GetInputList"] = (true, 100, "", new { inputs = new[] { new { inputName = "Video Capture Device", inputKind = "dshow_input" } } });
        obs.Answers["GetInputPropertiesListPropertyItems"] = (true, 100, "", new
        {
            propertyItems = new object[]
            {
                new { itemEnabled = true, itemName = "HP True Vision 5MP Camera", itemValue = "HP True Vision 5MP Camera:\\\\?\\display#22int3480" },
                new { itemEnabled = false, itemName = "Elgato Facecam 4K", itemValue = "Elgato Facecam 4K:\\\\?\\usb#22vid_0fd9" },
            },
        });
        var settings = TestLinks.Settings(obs.Port);
        using var link = TestLinks.Make(settings);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var cameras = await ObsSetup.CamerasAsync(link, CancellationToken.None);

        Assert.Equal(["HP True Vision 5MP Camera", "Elgato Facecam 4K"], cameras.Select(c => c.Name));
        Assert.False(cameras[1].Enabled);
        var asked = obs.Requests.Single(r => r.Type == "GetInputPropertiesListPropertyItems");
        Assert.Contains("\"inputName\":\"Video Capture Device\"", asked.Data);
        Assert.Contains("\"propertyName\":\"video_device_id\"", asked.Data);
    }

    [Fact]
    public async Task Recording_starts_and_stops_with_obss_file_path()
    {
        using var obs = new FakeObs();
        obs.Answers["StopRecord"] = (true, 100, "", new { outputPath = @"C:\Videos\2026-11-28 19-00-00.mp4" });
        var settings = TestLinks.Settings(obs.Port);
        using var link = TestLinks.Make(settings);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var starting = ObsSetup.StartRecordAsync(link, CancellationToken.None);
        Assert.True(await TestLinks.Within(Wait, () => obs.RequestTypes.Contains("StartRecord")));
        await obs.SendEventAsync("RecordStateChanged", new { outputActive = true, outputState = "OBS_WEBSOCKET_OUTPUT_STARTED", outputPath = @"C:\Videos\2026-11-28 19-00-00.mp4" });

        var started = await starting;
        Assert.True(started.Done);
        Assert.Equal(@"C:\Videos\2026-11-28 19-00-00.mp4", started.Path);

        var stopped = await ObsSetup.StopRecordAsync(link, CancellationToken.None);
        Assert.Equal(@"C:\Videos\2026-11-28 19-00-00.mp4", stopped.Path);
        Assert.Equal(@"C:\Videos\2026-11-28 19-00-00.mp4", link.Status.LastRecordPath);
    }

    [Fact]
    public async Task The_overlay_follows_the_laptop_and_the_stream_starts_and_stops()
    {
        using var obs = new FakeObs();
        var settings = TestLinks.Settings(obs.Port);
        using var link = TestLinks.Make(settings, samePc: false);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        Assert.True(ObsSetup.OverlayNeedsUpdate("http://192.168.1.142:8080/overlay/auto", "http://10.0.0.5:8080/overlay/auto"));
        Assert.False(ObsSetup.OverlayNeedsUpdate("http://10.0.0.5:8080/overlay/auto/", "http://10.0.0.5:8080/overlay/auto"));

        Assert.True((await ObsSetup.FollowOverlayAsync(link, "http://10.0.0.5:8080/overlay/auto", CancellationToken.None)).Done);
        var follow = obs.Requests.Single(r => r.Type == "SetInputSettings");
        Assert.Contains("\"inputName\":\"HeatCaller overlay\"", follow.Data);
        Assert.Contains("\"url\":\"http://10.0.0.5:8080/overlay/auto\"", follow.Data);

        Assert.True((await ObsSetup.StartStreamAsync(link, CancellationToken.None)).Done);
        Assert.True((await ObsSetup.StopStreamAsync(link, CancellationToken.None)).Done);
        Assert.Contains("StartStream", obs.RequestTypes);
        Assert.Contains("StopStream", obs.RequestTypes);
    }

    [Fact]
    public void Special_inputs_give_the_names_to_mute()
    {
        using var special = JsonDocument.Parse("""{"desktop1":"Desktop Audio","desktop2":null,"mic1":"Mic/Aux","mic2":null,"mic3":null,"mic4":null}""");
        Assert.Equal(["Desktop Audio", "Mic/Aux"], ObsSetup.SpecialAudio(special.RootElement));
    }
}
