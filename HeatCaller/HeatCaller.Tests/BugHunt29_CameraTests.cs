using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 29 (1 Dec 2026), the camera watch, the OBS tick and Set up OBS:
/// C1 the pre-live Starting soon is keyed to the race night, and a long run
///    going doesn't use the decision up;
/// C2 the note that HeatCaller started OBS's recording outlives a restart,
///    and is let go when OBS isn't recording;
/// C3 Set up OBS sets a 1920×1080 canvas and makes the camera fill it;
/// C4 an old heartbeat answer can't undo a newer stream event;
/// C5 two cameras of the same name are told apart, and never guessed between;
/// C6 OBS going away gives the auto restart's tries back once a spell.
/// Pure rules and the stand-in OBS only; never a real OBS.
/// </summary>
public sealed class BugHunt29_CameraTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    // Saturday evening, and Sunday morning after 6am, on this laptop's clock.
    private static readonly DateTime SaturdayEvening = new DateTime(2026, 12, 5, 19, 0, 0, DateTimeKind.Local).ToUniversalTime();
    private static readonly DateTime SundayMorning = new DateTime(2026, 12, 6, 9, 0, 0, DateTimeKind.Local).ToUniversalTime();
    private static readonly DateTime SaturdayLate = new DateTime(2026, 12, 6, 1, 0, 0, DateTimeKind.Local).ToUniversalTime();

    private static bool PreLive(bool started, bool longRun = false, string scene = ObsSetupPlan.ThatsIt) =>
        StreamWiring.PreLiveShowsStartingSoon(false, true, false, false, scene, false, false, started, longRun);

    // ================================================================ C1a: keyed to the race night

    [Fact]
    public void C1a_Left_open_overnight_the_second_days_OBS_on_last_nights_closing_card_goes_to_Starting_soon()
    {
        var saturday = StreamTonight.NightOf(SaturdayEvening);
        var sunday = StreamTonight.NightOf(SundayMorning);

        // Saturday: streamed, then Stop asked for That's it for tonight.
        var started = StreamWiring.NightStartedAfterTick(null, saturday, streamingOrRecording: true, string.Empty, ObsSetupPlan.StartingSoon);
        started = StreamWiring.NightStartedAfterTick(started, saturday, streamingOrRecording: false, ObsSetupPlan.StartingSoon, ObsSetupPlan.ThatsIt);
        Assert.Equal(saturday, started);

        // Still Saturday's night at 1am: tonight's own closing card stays up.
        Assert.True(StreamWiring.NightStartedTonight(started, StreamTonight.NightOf(SaturdayLate), 0, false));

        // Sunday 9am: the closing card is still remembered, but it was asked for last night.
        started = StreamWiring.NightStartedAfterTick(started, sunday, streamingOrRecording: false, ObsSetupPlan.ThatsIt, ObsSetupPlan.ThatsIt);
        Assert.Equal(saturday, started);
        var startedTonight = StreamWiring.NightStartedTonight(started, sunday, piecesTonight: 0, ourRecordingTonight: false);
        Assert.False(startedTonight);

        // Before: "seen this run" was never let go, so this was false and the camera was never checked.
        Assert.True(PreLive(startedTonight));
    }

    [Fact]
    public void C1a_After_a_restart_later_the_same_night_a_piece_of_tonights_stream_counts_as_started()
    {
        // Nothing in memory after the restart; the piece is kept on disk.
        Assert.True(StreamWiring.NightStartedTonight(null, StreamTonight.NightOf(SaturdayLate), piecesTonight: 1, ourRecordingTonight: false));
        Assert.True(StreamWiring.NightStartedTonight(null, StreamTonight.NightOf(SaturdayLate), piecesTonight: 0, ourRecordingTonight: true));
        Assert.False(PreLive(started: true));

        // Nothing at all: a fresh night.
        Assert.False(StreamWiring.NightStartedTonight(null, StreamTonight.NightOf(SaturdayLate), 0, false));
    }

    [Fact]
    public void C1a_The_tick_keys_started_to_the_night_and_counts_only_tonights_pieces()
    {
        var setup = Source("MainForm.StreamSetup.cs");
        Assert.DoesNotContain("_streamSeenThisRun", setup, StringComparison.Ordinal);
        Assert.Contains("_streamStartedNight = StreamWiring.NightStartedAfterTick(_streamStartedNight, nightNow, status.Streaming || status.Recording, _topTailSeen, Flow.TopTailWanted);", setup, StringComparison.Ordinal);
        Assert.Contains("_streamTonight?.PiecesTonight(now).Count(p => StreamTonight.NightOf(p.StartedUtc) == nightNow) ?? 0, _weStartedRecording);", setup, StringComparison.Ordinal);
    }

    // ================================================================ C1b: a long run doesn't use the decision up

    [Fact]
    public void C1b_A_look_during_Fix_all_leaves_it_undecided_and_the_first_look_after_decides()
    {
        // During Fix all: the rule says no only because of the run.
        Assert.False(PreLive(started: false, longRun: true));
        var dueWithoutRun = PreLive(started: false, longRun: false);
        Assert.False(StreamWiring.PreLiveDecidedAfterLook(dueWithoutRun, longRunGoing: true));

        // So the next watch reads the scene again (PreLiveAfterWatch with done false and the camera not shown).
        Assert.Equal((false, true), StreamWiring.PreLiveAfterWatch(false, cameraShown: false));

        // After the run: put up, and decided.
        Assert.True(PreLive(started: false, longRun: false));
        Assert.True(StreamWiring.PreLiveDecidedAfterLook(dueWithoutRun, longRunGoing: false));

        // Any other "no" is decided as before, run or not.
        Assert.True(StreamWiring.PreLiveDecidedAfterLook(PreLive(started: true), longRunGoing: true));
        Assert.True(StreamWiring.PreLiveDecidedAfterLook(PreLive(false, scene: ObsSetupPlan.StartingSoon), longRunGoing: true));
    }

    [Fact]
    public void C1b_The_tick_no_longer_marks_it_decided_on_every_look()
    {
        var setup = Source("MainForm.StreamSetup.cs");
        Assert.Contains("PreLiveDecidedNight = StreamWiring.PreLiveNightAfter(StreamWiring.PreLiveDecidedAfterLook(dueWithoutLongRun, _streamMainRunning), nightNow);", setup, StringComparison.Ordinal);
        Assert.DoesNotContain("PreLiveDecidedNight = nightNow;", setup, StringComparison.Ordinal);
    }

    // ================================================================ C2: the recording note

    [Fact]
    public void C2_After_a_restart_mid_stream_HeatCallers_recording_is_still_its_own_to_stop()
    {
        // The note read back; OBS still recording at the first answer.
        var (ours, seen) = StreamWiring.RecordingOursAfter(ours: true, seenRecording: false, firstAnswerThisRun: true, obsRecording: true);
        Assert.True(ours);
        Assert.True(seen);

        // So Stop stops it (before: weStartedIt was false after the restart, and OBS recorded all night).
        Assert.Equal(StreamWiring.RecordStep.Stop, StreamWiring.RecordStepFor(true, wasStreaming: true, streamingNow: false, obsRecording: true, weStartedIt: ours));
    }

    [Fact]
    public void C2_OBS_closing_mid_stream_lets_the_note_go_so_the_clubs_own_recording_is_left_alone()
    {
        var (ours, seen) = StreamWiring.RecordingOursAfter(true, false, false, obsRecording: true);

        // OBS closed and came back, not recording.
        (ours, seen) = StreamWiring.RecordingOursAfter(ours, seen, false, obsRecording: false);
        Assert.False(ours);
        Assert.False(seen);

        // The club starts its own recording, then the stream stops: HeatCaller leaves it.
        (ours, _) = StreamWiring.RecordingOursAfter(ours, seen, false, obsRecording: true);
        Assert.Equal(StreamWiring.RecordStep.Nothing, StreamWiring.RecordStepFor(true, true, false, true, ours));
    }

    [Fact]
    public void C2_Not_let_go_in_the_moment_between_the_start_being_answered_and_OBS_saying_it_records()
    {
        Assert.Equal((true, false), StreamWiring.RecordingOursAfter(true, false, firstAnswerThisRun: false, obsRecording: false));

        // But at the first answer after HeatCaller starts with OBS not recording, an old note goes.
        Assert.Equal((false, false), StreamWiring.RecordingOursAfter(true, false, firstAnswerThisRun: true, obsRecording: false));
    }

    [Fact]
    public void C2_The_note_is_kept_on_disk_and_only_believed_for_20_hours()
    {
        var folder = Path.Combine(Path.GetTempPath(), "hc-bh29-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(folder, "obs-recording.txt");

        try
        {
            Assert.Null(ObsRecordingNote.Read(path));
            ObsRecordingNote.Write(path, SaturdayEvening);
            Assert.Equal(SaturdayEvening, ObsRecordingNote.Read(path));
            ObsRecordingNote.Write(path, null);
            Assert.False(File.Exists(path));

            File.WriteAllText(path, "not a time");
            Assert.Null(ObsRecordingNote.Read(path));
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }

        Assert.True(StreamWiring.RecordingNoteHolds(SaturdayEvening, SaturdayEvening.AddHours(19)));
        Assert.False(StreamWiring.RecordingNoteHolds(SaturdayEvening, SaturdayEvening.AddHours(21)));
        Assert.False(StreamWiring.RecordingNoteHolds(SaturdayEvening, SaturdayEvening.AddHours(-1)));
        Assert.False(StreamWiring.RecordingNoteHolds(null, SaturdayEvening));
    }

    [Fact]
    public void C2_The_tick_writes_the_note_with_the_start_and_removes_it_with_the_stop()
    {
        var setup = Source("MainForm.StreamSetup.cs");
        Assert.Contains("NoteRecordingOurs(true, DateTime.UtcNow);", setup, StringComparison.Ordinal);
        Assert.Contains("StreamWiring.RecordingOursAfter(wasOurs, _recordSeenSinceStart, !_recordAnsweredThisRun, status.Recording);", setup, StringComparison.Ordinal);
        Assert.Contains("ReadRecordingNoteOnce(status);", setup, StringComparison.Ordinal);
    }

    // ================================================================ C3: the canvas and the camera's size

    private static ObsSetupInputs Inputs() => new()
    {
        SamePc = true,
        OverlayUrl = "http://localhost:8080/overlay/auto",
        Quality = null,
        OutputMode = ObsOutputMode.Simple,
        CurrentCollection = "Untitled",
        Collections = ["Untitled"],
    };

    private static JsonElement VideoStep(ObsSetupPlan plan) =>
        JsonSerializer.SerializeToElement(Assert.Single(plan.Steps, s => s.RequestType == "SetVideoSettings").Data);

    [Fact]
    public void C3_With_no_quality_known_a_canvas_that_isnt_1920x1080_is_set_to_it()
    {
        var plan = ObsSetupPlan.Build(Inputs() with { Canvas = (2560, 1440), Output = (2560, 1440) });
        var video = VideoStep(plan);
        Assert.Equal(1920, video.GetProperty("baseWidth").GetInt32());
        Assert.Equal(1080, video.GetProperty("baseHeight").GetInt32());

        // A bigger output would blow the picture up: brought down to the canvas.
        Assert.Equal(1920, video.GetProperty("outputWidth").GetInt32());
        Assert.Contains(plan.Steps, s => s.Words == "Set OBS's picture size to 1920×1080");

        // A smaller output is the club's own choice: left.
        var smaller = VideoStep(ObsSetupPlan.Build(Inputs() with { Canvas = (1280, 720), Output = (1280, 720) }));
        Assert.False(smaller.TryGetProperty("outputWidth", out _));

        // Already 1920×1080, or OBS didn't say: nothing, as before.
        Assert.DoesNotContain(ObsSetupPlan.Build(Inputs() with { Canvas = (1920, 1080) }).Steps, s => s.RequestType == "SetVideoSettings");
        Assert.DoesNotContain(ObsSetupPlan.Build(Inputs()).Steps, s => s.RequestType == "SetVideoSettings");
    }

    [Fact]
    public void C3_The_virtual_camera_never_refuses_Set_up_OBS_for_the_canvas_alone()
    {
        // Bug hunt 29 lookback: the canvas alone refused Set up OBS (where it used to finish); now it is left, and said so.
        var plan = ObsSetupPlan.Build(Inputs() with { ObsVirtualCamera = true, Canvas = (2560, 1440) });
        Assert.Null(plan.Refusal);
        Assert.DoesNotContain(plan.Steps, s => s.RequestType == "SetVideoSettings");
        Assert.Contains(plan.Steps, s => s.RequestType == ObsStep.Manual && s.Words == ObsSetupPlan.CanvasLeftForVirtualCamera((2560, 1440)));
        Assert.Null(ObsSetupPlan.Build(Inputs() with { ObsVirtualCamera = true, Canvas = (1920, 1080) }).Refusal);
    }

    private static ObsSetupPlan.Placement AsOBSPutIt(double width, double height) => new(0, 0, 1, 1, 0, "OBS_BOUNDS_NONE", width, height);

    [Fact]
    public void C3_Only_a_source_where_OBS_put_it_is_sized_full_size_or_not()
    {
        Assert.True(ObsSetupPlan.NeedsSizing(AsOBSPutIt(1280, 720)));
        Assert.True(ObsSetupPlan.NeedsSizing(AsOBSPutIt(640, 480)));
        Assert.True(ObsSetupPlan.NeedsSizing(AsOBSPutIt(0, 0))); // a camera OBS hasn't opened yet
        // Bug hunt 30 C3: was False (left with no bounds), so a later camera of another size sat in a corner.
        Assert.True(ObsSetupPlan.NeedsSizing(AsOBSPutIt(1920, 1080)));

        // Moved, sized or given bounds by a person in OBS: left as they made it.
        Assert.False(ObsSetupPlan.NeedsSizing(AsOBSPutIt(1280, 720) with { X = 100 }));
        Assert.False(ObsSetupPlan.NeedsSizing(AsOBSPutIt(1280, 720) with { ScaleX = 0.5, ScaleY = 0.5 }));
        Assert.False(ObsSetupPlan.NeedsSizing(AsOBSPutIt(1280, 720) with { BoundsType = "OBS_BOUNDS_SCALE_INNER" }));
        Assert.False(ObsSetupPlan.NeedsSizing(AsOBSPutIt(1280, 720) with { Rotation = 90 }));
    }

    /// <summary>A stand-in OBS for one scene item: its id, where it sits, and every request it is sent.</summary>
    private sealed class PlacedObs(ObsSetupPlan.Placement placed, bool listGivesTransform = true) : IObsRequests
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
                positionX = placed.X, positionY = placed.Y, scaleX = placed.ScaleX, scaleY = placed.ScaleY, rotation = placed.Rotation,
                boundsType = placed.BoundsType, sourceWidth = placed.SourceWidth, sourceHeight = placed.SourceHeight,
            };

            // Racing holds the camera (id 7) and the overlay, full size and already given its bounds (id 8).
            // Bug hunt 30 C3: with no bounds a full-size overlay is sized now too, so it has them here.
            object? answer = type switch
            {
                "GetSceneItemList" => new
                {
                    sceneItems = new object[]
                    {
                        listGivesTransform
                            ? new { sceneItemId = 7, sourceName = ObsSetupPlan.CameraInput, sceneItemTransform = (object?)transform }
                            : new { sceneItemId = 7, sourceName = ObsSetupPlan.CameraInput, sceneItemTransform = (object?)null },
                        new { sceneItemId = 8, sourceName = ObsSetupPlan.OverlayInput, sceneItemTransform = transform with { sourceWidth = 1920.0, sourceHeight = 1080.0, boundsType = "OBS_BOUNDS_SCALE_INNER" } },
                        new { sceneItemId = 9, sourceName = "The club's own logo", sceneItemTransform = transform },
                    },
                },
                "GetSceneItemTransform" => new { sceneItemTransform = transform },
                _ => new { },
            };

            return Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { requestType = type, requestStatus = new { result = true, code = 100 }, responseData = answer }));
        }

        public Task<JsonElement?> WaitForEventAsync(string eventType, Func<JsonElement, bool>? match, TimeSpan timeout, CancellationToken token) =>
            Task.FromResult<JsonElement?>(null);
    }

    [Fact]
    public async Task C3_A_720p_camera_is_made_to_fill_the_1920x1080_picture()
    {
        var obs = new PlacedObs(AsOBSPutIt(1280, 720));
        // Only HeatCaller's camera needs it: the overlay already has its bounds, and the club's own logo isn't HeatCaller's.
        var result = Assert.Single(await ObsSetup.FillThePictureAsync(obs, ObsSetupPlan.Racing, CancellationToken.None));

        Assert.True(result.Done, result.Words);
        Assert.Equal("Make the camera fill the picture in Racing: done.", result.Words);

        var set = Assert.Single(obs.Sent, s => s.Type == "SetSceneItemTransform").Data;
        Assert.Equal(7, set.GetProperty("sceneItemId").GetInt32());
        var t = set.GetProperty("sceneItemTransform");
        Assert.Equal("OBS_BOUNDS_SCALE_INNER", t.GetProperty("boundsType").GetString());
        Assert.Equal(1920, t.GetProperty("boundsWidth").GetDouble());
        Assert.Equal(1080, t.GetProperty("boundsHeight").GetDouble());
        Assert.Equal(5, t.GetProperty("alignment").GetInt32());
        Assert.Equal(0, t.GetProperty("positionX").GetDouble());
    }

    [Fact]
    public async Task C3_An_OBS_whose_list_leaves_out_where_the_camera_sits_is_asked_for_it()
    {
        var obs = new PlacedObs(AsOBSPutIt(640, 480), listGivesTransform: false);
        var result = Assert.Single(await ObsSetup.FillThePictureAsync(obs, ObsSetupPlan.Racing, CancellationToken.None));

        Assert.True(result.Done, result.Words);
        Assert.Equal(7, Assert.Single(obs.Sent, s => s.Type == "GetSceneItemTransform").Data.GetProperty("sceneItemId").GetInt32());
        Assert.Single(obs.Sent, s => s.Type == "SetSceneItemTransform");
    }

    [Fact]
    public async Task C3_A_camera_a_person_placed_is_left_alone()
    {
        var obs = new PlacedObs(AsOBSPutIt(1280, 720) with { X = 1400, ScaleX = 0.3, ScaleY = 0.3 });
        Assert.Empty(await ObsSetup.FillThePictureAsync(obs, ObsSetupPlan.Racing, CancellationToken.None));
        Assert.DoesNotContain(obs.Sent, s => s.Type == "SetSceneItemTransform");
    }

    [Fact]
    public async Task C3_Set_up_OBS_reads_the_canvas_and_sets_it_with_no_quality_known()
    {
        using var obs = StreamSetupObsSetupTests.StatefulObs(out _);
        obs.Answers["GetVideoSettings"] = (true, 100, "", new { baseWidth = 2560, baseHeight = 1440, outputWidth = 1280, outputHeight = 720, fpsNumerator = 60, fpsDenominator = 1 });
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var report = await ObsSetup.RunAsync(link, new ObsSetup.Choices(true, "http://localhost:8080/overlay/auto", "cam-1", false, null, null), null, CancellationToken.None);

        Assert.True(report.Done, report.Words);
        var video = Assert.Single(obs.Requests, r => r.Type == "SetVideoSettings");
        var data = JsonDocument.Parse(video.Data).RootElement;
        Assert.Equal(1920, data.GetProperty("baseWidth").GetInt32());
        Assert.False(data.TryGetProperty("outputWidth", out _));
    }

    // ================================================================ C4: an old heartbeat answer

    [Fact]
    public void C4_An_answer_asked_for_before_a_stream_event_is_dropped()
    {
        Assert.True(ObsLink.StreamAnswerStillCurrent(3, 3));
        Assert.False(ObsLink.StreamAnswerStillCurrent(3, 4));
    }

    [Fact]
    public async Task C4_A_heartbeat_answer_from_before_the_stop_doesnt_open_a_phantom_piece()
    {
        using var obs = new FakeObs { Streaming = true };
        var tonight = new StreamTonight();
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port), tonight);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected && link.Status.Streaming), link.State);
        Assert.True(await TestLinks.Within(Wait, () => tonight.Pieces.Count == 1));

        // The next heartbeat is answered "streaming" but late, and the stop event overtakes it.
        var armed = 1;
        obs.Delays["GetStreamStatus"] = TimeSpan.FromMilliseconds(150);
        obs.Taken = (type, data) =>
        {
            if (type == "GetStreamStatus" && Interlocked.Exchange(ref armed, 0) == 1)
            {
                _ = Task.Run(async () =>
                {
                    await Task.Delay(40);
                    await obs.StreamStateAsync(false);
                    obs.Delays.TryRemove("GetStreamStatus", out _);
                });
            }
        };

        Assert.True(await TestLinks.Within(Wait, () => armed == 0 && tonight.Pieces.Count > 0 && tonight.Pieces[^1].EndedUtc is not null));

        // Long enough for the late answer and two more heartbeats.
        await Task.Delay(900);

        // Before: the late answer said streaming again, so a second piece opened (and closed 15 s later, with no link).
        Assert.Single(tonight.Pieces);
        Assert.NotNull(tonight.Pieces[0].EndedUtc);
        Assert.False(link.Status.Streaming);
        Assert.Equal("connected", link.State);
    }

    // ================================================================ C5: two cameras of one name

    private static readonly ObsCamera UsbOne = new("USB Video Device", @"USB Video Device:\\?\usb#vid_1&pid_1#one", true);
    private static readonly ObsCamera UsbTwo = new("USB Video Device", @"USB Video Device:\\?\usb#vid_1&pid_1#two", true);
    private static readonly ObsCamera Laptop = new("Integrated Camera", @"Integrated Camera:\\?\usb#laptop", true);

    [Fact]
    public void C5_The_Camera_box_numbers_a_second_camera_of_the_same_name()
    {
        Assert.Equal(["USB Video Device", "Integrated Camera", "USB Video Device (2)"], StreamWiring.CameraLabels([UsbOne, Laptop, UsbTwo]));
        Assert.Equal(["Integrated Camera"], StreamWiring.CameraLabels([Laptop]));
        Assert.Empty(StreamWiring.CameraLabels([]));

        var setup = Source("MainForm.StreamSetup.cs");
        Assert.Contains("public override string ToString() => Label;", setup, StringComparison.Ordinal);
        Assert.Contains("new CameraItem(camera, labels[i]);", setup, StringComparison.Ordinal);
    }

    [Fact]
    public void C5_A_camera_is_only_found_by_name_when_one_camera_has_that_name()
    {
        var savedOld = @"USB Video Device:\\?\usb#vid_1&pid_1#old-socket";

        // Two of the name, neither the saved id: no guess (before: the first was taken as the club's).
        Assert.Null(ObsSetup.ListedCamera(savedOld, [UsbOne, UsbTwo, Laptop]));

        // Its own id is still found among two.
        Assert.Equal(UsbTwo, ObsSetup.ListedCamera(UsbTwo.DeviceId, [UsbOne, UsbTwo]));

        // One of the name (moved to another socket): found by name, as before; a greyed-out entry doesn't count.
        Assert.Equal(UsbOne, ObsSetup.ListedCamera(savedOld, [UsbOne, Laptop]));
        Assert.Equal(UsbOne, ObsSetup.ListedCamera(savedOld, [UsbOne, UsbTwo with { Enabled = false }]));
    }

    // ================================================================ C6: OBS going away

    [Fact]
    public void C6_OBS_reopened_gets_the_auto_restarts_tries_back_once_a_spell()
    {
        var used = new StreamWiring.AutoRestartCount(StreamWiring.AutoRestartTries, SaturdayEvening, StreamWiring.CameraProblem.Black, StreamWiring.CameraProblem.Black);

        var (count, gaveBack) = StreamWiring.AutoRestartAfterObsGone(used, givenBack: false);
        Assert.True(gaveBack);
        Assert.Equal(0, count.Tries);
        Assert.Equal(StreamWiring.CameraProblem.None, count.For);
        Assert.Equal(SaturdayEvening, count.LastUtc); // still 30 s apart

        // Every tick OBS stays away gives nothing more.
        Assert.Equal((count, true), StreamWiring.AutoRestartAfterObsGone(count, true));

        // The same black camera on the reopened OBS: named, with its tries to come.
        var light = new StreamChain.Status(StreamChain.LinkId.CameraAndObs, "Camera and OBS", StreamChain.Light.Amber, "The camera's picture is black.", StreamChain.Fix.RestartCamera);
        count = StreamWiring.AutoRestartCountAfter(count, light, StreamChain.Picture.Black, false);
        Assert.Equal(0, count.Tries);
        Assert.True(StreamWiring.AutoRestartCameraDue(light, false, count.Tries, count.LastUtc, SaturdayEvening.AddSeconds(31)));

        // Used up again and OBS goes again: no more this spell (bug hunt 27 M1's cap).
        count = count with { Tries = StreamWiring.AutoRestartTries };
        Assert.True(StreamWiring.AutoRestartObsGivenBackAfter(count, gaveBack));
        Assert.Equal(StreamWiring.AutoRestartTries, StreamWiring.AutoRestartAfterObsGone(count, true).Count.Tries);

        // The camera fine again starts a new spell.
        Assert.False(StreamWiring.AutoRestartObsGivenBackAfter(StreamWiring.AutoRestartCount.Fresh, true));
        Assert.Equal((StreamWiring.AutoRestartCount.Fresh, false), StreamWiring.AutoRestartAfterObsGone(StreamWiring.AutoRestartCount.Fresh, false));
    }

    // ================================================================ Lookback (1 Dec 2026)

    // Unique ids, so the shared CameraWithATwin can't touch another test's cameras.
    private static readonly ObsCamera TwinA = new("Lookback Twin Cam", @"Lookback Twin Cam:\\?\usb#lookback#a", true);
    private static readonly ObsCamera TwinB = new("Lookback Twin Cam", @"Lookback Twin Cam:\\?\usb#lookback#b", true);
    private static readonly ObsCamera TwinAMoved = new("Lookback Twin Cam", @"Lookback Twin Cam:\\?\usb#lookback#a-other-socket", true);

    [Fact]
    public void Lookback_C1_A_twin_is_learnt_only_while_both_are_plugged_in_and_forgotten_with_another_camera()
    {
        // Both plugged in, usable: the saved one has a twin.
        Assert.Equal(TwinA.DeviceId, StreamWiring.CameraTwinAfter(null, TwinA.DeviceId, [TwinA, TwinB, Laptop]));

        // The saved one greyed out beside one of its name: that is also a move to another socket, so it says nothing new.
        Assert.Null(StreamWiring.CameraTwinAfter(null, TwinA.DeviceId, [TwinA with { Enabled = false }, TwinB]));
        Assert.Equal(TwinA.DeviceId, StreamWiring.CameraTwinAfter(TwinA.DeviceId, TwinA.DeviceId, [TwinA with { Enabled = false }, TwinB]));

        // Kept with no list, and with the twin unplugged.
        Assert.Equal(TwinA.DeviceId, StreamWiring.CameraTwinAfter(TwinA.DeviceId, TwinA.DeviceId, null));
        Assert.Equal(TwinA.DeviceId, StreamWiring.CameraTwinAfter(TwinA.DeviceId, TwinA.DeviceId, [TwinA]));

        // Another camera saved: what was known was about the old one.
        Assert.Null(StreamWiring.CameraTwinAfter(TwinA.DeviceId, Laptop.DeviceId, [Laptop]));
        Assert.Null(StreamWiring.CameraTwinAfter(TwinA.DeviceId, string.Empty, [TwinA, TwinB]));
    }

    [Fact]
    public void Lookback_C1_The_saved_camera_with_a_known_twin_unplugged_is_away_not_its_twin()
    {
        var listed = new List<ObsCamera> { TwinA with { Enabled = false }, TwinB, Laptop };

        try
        {
            // Before: with no twin known, the twin is found by name (this is also a move to another socket).
            ObsSetup.CameraWithATwin = null;
            Assert.Equal(TwinB, ObsSetup.ListedCamera(TwinA.DeviceId, listed));
            Assert.True(ObsSetup.CameraPluggedIn(TwinA.DeviceId, listed));

            // Known to have a twin: away. The light says unplugged, and Set up OBS doesn't write the twin in.
            ObsSetup.CameraWithATwin = StreamWiring.CameraTwinAfter(null, TwinA.DeviceId, [TwinA, TwinB, Laptop]);
            Assert.Null(ObsSetup.ListedCamera(TwinA.DeviceId, listed));
            Assert.False(ObsSetup.CameraPluggedIn(TwinA.DeviceId, listed));
            Assert.True(StreamNightRules.SavedCameraIsAway(TwinA.DeviceId, listed));
            Assert.Null(StreamNightRules.CameraToWriteBack(null, TwinA.DeviceId, listed));

            // Plugged back in, it is its own again; and the twin is found by its own id.
            Assert.Equal(TwinA, ObsSetup.ListedCamera(TwinA.DeviceId, [TwinA, TwinB]));
            Assert.Equal(TwinA.DeviceId, StreamNightRules.CameraToWriteBack(null, TwinA.DeviceId, [TwinA, TwinB]));
            Assert.Equal(TwinB, ObsSetup.ListedCamera(TwinB.DeviceId, listed));

            // A camera without a known twin keeps the socket rule.
            Assert.Equal(TwinAMoved, ObsSetup.ListedCamera(@"Lookback Twin Cam:\\?\usb#lookback#c", [TwinAMoved]));
        }
        finally
        {
            ObsSetup.CameraWithATwin = null;
        }
    }

    [Fact]
    public void Lookback_C1_The_twin_is_kept_in_settings_and_learnt_wherever_the_Stream_page_reads_OBS_cameras()
    {
        Assert.Contains(nameof(AppSettings.StreamCameraTwinOf), Source("SettingsTable.cs"), StringComparison.Ordinal);

        var setup = Source("MainForm.StreamSetup.cs");
        Assert.Contains("var twin = StreamWiring.CameraTwinAfter(known, _settings.StreamCameraDeviceId, cameras);", setup, StringComparison.Ordinal);
        Assert.Contains("ObsSetup.CameraWithATwin = twin;", setup, StringComparison.Ordinal);
        Assert.Contains("NoteCameraTwin(null);\n\n        _streamFlow = new StreamNightFlow(", setup, StringComparison.Ordinal);
        Assert.Contains("NoteCameraTwin(seen);", Between(setup, "private async Task WatchCameraAsync(", "private string CameraHeldByNow()"), StringComparison.Ordinal);
        Assert.Contains("NoteCameraTwin(cameras);", Between(setup, "private async Task FindCamerasAsync(", "internal static bool CameraPickIsSaved("), StringComparison.Ordinal);
        Assert.Contains("NoteCameraTwin(ownPickFrom);", setup, StringComparison.Ordinal);
    }

    [Fact]
    public void Lookback_C2_The_canvas_alone_is_an_optional_step()
    {
        var step = Assert.Single(ObsSetupPlan.Build(Inputs() with { Canvas = (2560, 1440) }).Steps, s => s.RequestType == "SetVideoSettings");
        Assert.True(step.Optional);

        // A quality asked for is still a step Set up OBS can't do without.
        var quality = Inputs() with { Quality = StreamQuality.For(20, true) };
        Assert.False(Assert.Single(ObsSetupPlan.Build(quality).Steps, s => s.RequestType == "SetVideoSettings").Optional);
    }

    [Fact]
    public async Task Lookback_C2_OBS_refusing_the_canvas_lets_Set_up_OBS_finish_and_says_the_size_wasnt_changed()
    {
        using var obs = StreamSetupObsSetupTests.StatefulObs(out _);
        obs.Answers["GetVideoSettings"] = (true, 100, "", new { baseWidth = 2560, baseHeight = 1440, outputWidth = 1280, outputHeight = 720, fpsNumerator = 60, fpsDenominator = 1 });
        obs.Answers["SetVideoSettings"] = (false, ObsSetupPlan.OutputRunning, "An output is currently active, so this cannot be done.", null);
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var report = await ObsSetup.RunAsync(link, new ObsSetup.Choices(true, "http://localhost:8080/overlay/auto", "cam-1", false, null, null), null, CancellationToken.None);

        // Before: Set up OBS stopped here, so Starting soon and Automatically reconnect were never reached.
        Assert.True(report.Done, report.Words);
        Assert.Contains(obs.Requests, r => r.Type == "SetCurrentProgramScene");
        Assert.StartsWith("OBS is set up for HeatCaller.", report.Words, StringComparison.Ordinal);
        Assert.Contains("Set OBS's picture size to 1920×1080 didn't work. " + ObsSetupPlan.SomethingStillRunning, report.Words, StringComparison.Ordinal);

        // The canvas is still 2560×1440, so nothing is sized for 1920×1080 on it.
        Assert.DoesNotContain(obs.Requests, r => r.Type == "SetSceneItemTransform");
    }

    [Fact]
    public void Lookback_C2_The_picture_is_only_filled_on_a_canvas_that_is_1920x1080_now()
    {
        var setVideo = new ObsStep("SetVideoSettings", null, "Set OBS's picture size to 1920×1080", Optional: true);

        Assert.True(ObsSetupPlan.FillsThePictureAfter((1920, 1080), []));
        Assert.True(ObsSetupPlan.FillsThePictureAfter(null, []));
        Assert.True(ObsSetupPlan.FillsThePictureAfter((2560, 1440), [new ObsStepResult(setVideo, true, "done")]));
        Assert.False(ObsSetupPlan.FillsThePictureAfter((2560, 1440), [new ObsStepResult(setVideo, false, "didn't work")]));
        Assert.False(ObsSetupPlan.FillsThePictureAfter((1280, 720), []));
    }

    [Fact]
    public void Lookback_C3_A_note_is_only_taken_for_the_recording_it_was_written_for()
    {
        var note = SaturdayEvening;

        // HeatCaller restarted mid-stream: OBS's recording started when the note was written.
        Assert.True(StreamWiring.RecordingNoteTaken(note, note.AddHours(2), obsRecording: true, recordingSinceUtc: note.AddSeconds(-2)));

        // The club's own recording, started the next afternoon before HeatCaller opened: not HeatCaller's (before: taken, and stopped with the stream).
        Assert.False(StreamWiring.RecordingNoteTaken(note, note.AddHours(19), obsRecording: true, recordingSinceUtc: note.AddHours(18)));

        // OBS not saying since when, not recording, or the note too old: not taken.
        Assert.False(StreamWiring.RecordingNoteTaken(note, note.AddHours(2), true, null));
        Assert.False(StreamWiring.RecordingNoteTaken(note, note.AddHours(2), false, null));
        Assert.False(StreamWiring.RecordingNoteTaken(note, note.AddHours(21), true, note));
        Assert.False(StreamWiring.RecordingNoteTaken(null, note, true, note));
    }

    [Fact]
    public void Lookback_C3_OBS_record_status_says_since_when()
    {
        var now = SaturdayEvening;
        using var recording = JsonDocument.Parse("""{"outputActive":true,"outputDuration":7200000}""");
        var status = Assert.IsType<ObsStatus>(ObsStatus.Off.WithRecordStatus(recording.RootElement, now));
        Assert.True(status.Recording);
        Assert.True(status.RecordKnown);
        Assert.Equal(now.AddHours(-2), status.RecordingSinceUtc);

        using var stopped = JsonDocument.Parse("""{"outputActive":false,"outputDuration":0}""");
        Assert.Null(status.WithRecordStatus(stopped.RootElement, now)!.RecordingSinceUtc);

        // No duration: what was known is kept while it records; nothing known otherwise.
        using var bare = JsonDocument.Parse("""{"outputActive":true}""");
        Assert.Equal(now.AddHours(-2), status.WithRecordStatus(bare.RootElement, now)!.RecordingSinceUtc);
        Assert.Null(ObsStatus.Off.WithRecordStatus(bare.RootElement, now)!.RecordingSinceUtc);

        using var other = JsonDocument.Parse("""{"something":1}""");
        Assert.Null(ObsStatus.Off.WithRecordStatus(other.RootElement, now));
        Assert.Null(status.LinkGone().RecordingSinceUtc);
    }

    [Fact]
    public void Lookback_C3_The_flag_and_the_note_change_together_and_the_read_back_checks_the_recording()
    {
        var setup = Source("MainForm.StreamSetup.cs");
        Assert.Contains("StreamWiring.RecordingNoteTaken(ObsRecordingNote.Read(RecordingNotePath), DateTime.UtcNow, status.Recording, status.RecordingSinceUtc);", setup, StringComparison.Ordinal);
        Assert.Contains("lock (_recordNoteLock)", setup, StringComparison.Ordinal);

        // Only NoteRecordingOurs sets the flag or writes the note.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(setup, @"_weStartedRecording = "));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(setup, @"ObsRecordingNote\.Write\("));
        Assert.Contains("SetStatus(s => s.WithRecordStatus(data, heard) ?? s);", Source("ObsLink.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void Lookback_C4_The_pre_live_decision_is_for_the_race_night_it_was_made_in()
    {
        var saturday = StreamTonight.NightOf(SaturdayEvening);
        var sunday = StreamTonight.NightOf(SundayMorning);

        // Decided on Saturday night, still Saturday's night at 1am.
        var decided = StreamWiring.PreLiveNightAfter(true, saturday);
        Assert.True(StreamWiring.PreLiveDecidedTonight(decided, StreamTonight.NightOf(SaturdayLate)));

        // Sunday after 6am, HeatCaller and OBS left running: undecided, so the first look happens again.
        Assert.False(StreamWiring.PreLiveDecidedTonight(decided, sunday));
        Assert.Equal((false, true), StreamWiring.PreLiveAfterWatch(StreamWiring.PreLiveDecidedTonight(decided, sunday), cameraShown: false));

        // Left undecided (a long run going) is nothing on any night.
        Assert.Null(StreamWiring.PreLiveNightAfter(false, saturday));
        Assert.False(StreamWiring.PreLiveDecidedTonight(null, saturday));
    }

    [Fact]
    public void Lookback_C4_The_tick_and_the_watch_ask_for_the_night_it_is_now()
    {
        var setup = Source("MainForm.StreamSetup.cs");
        Assert.DoesNotContain("_preLiveSceneDone", setup, StringComparison.Ordinal);
        Assert.Contains("var preLiveDecided = PreLiveDecidedNow(nightNow);", setup, StringComparison.Ordinal);
        Assert.Contains("PreLiveDecidedNight = StreamWiring.PreLiveNightAfter(preLiveDone, watchNight);", setup, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- helpers

    private static string Between(string text, string from, string to)
    {
        var start = text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Couldn't find {from}");
        var end = text.IndexOf(to, start + from.Length, StringComparison.Ordinal);
        Assert.True(end > start, $"Couldn't find {to}");
        return text[start..end];
    }

    private static string Source(string file) =>
        File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", file));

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
