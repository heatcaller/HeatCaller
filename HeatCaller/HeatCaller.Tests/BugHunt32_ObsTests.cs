namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 32 (1 Dec 2026), the OBS link and Set up OBS:
/// C1 an OBS too old to use is logged once, not "connected" every round;
/// C2 Set up OBS's scene names are scenes OBS's HeatCaller collection has;
/// C3 Go live's nightly quality check puts only the quality in;
/// C4 a quality OBS already has is not sent again.
/// Pure rules and the stand-in OBS only; never a real OBS.
/// </summary>
public sealed class BugHunt32_ObsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    // ================================================================ C1: too old, logged once

    [Fact]
    public void C1_Only_a_round_that_ended_too_old_waits_for_the_version()
    {
        Assert.True(ObsLink.HoldConnectedUntilVersion(ObsProblem.TooOld));
        Assert.False(ObsLink.HoldConnectedUntilVersion(ObsProblem.None));
        Assert.False(ObsLink.HoldConnectedUntilVersion(ObsProblem.NothingAnswering));
    }

    [Fact]
    public async Task C1_A_too_old_OBS_is_not_logged_as_connected_on_every_round_of_tries()
    {
        using var obs = new FakeObs { ObsVersion = "27.2.4" };
        var log = new List<string>();
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port), log: log);
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.Problem == ObsProblem.TooOld), link.State);

        // RetryWait is 200 ms in TestLinks: several more rounds connect and are refused.
        var identifiedAtFirst = obs.Identified;
        var lightCameOn = false;
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(2);

        while (DateTime.UtcNow < until)
        {
            lightCameOn |= link.Status.Connected || link.Problem == ObsProblem.None;
            await Task.Delay(10);
        }

        Assert.True(obs.Identified >= identifiedAtFirst + 3, $"only {obs.Identified} connections");
        Assert.False(lightCameOn);
        Assert.Single(Lines(log, "[video] OBS link: "));
        Assert.True(Lines(log, "[video] OBS link connected.").Count <= 1, string.Join(" | ", Lines(log, "[video]")));

        // OBS updated in place: the next round connects, and says so.
        obs.ObsVersion = "31.0.0";
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected && link.Problem == ObsProblem.None), link.State);
        Assert.Equal("connected", link.State);
        Assert.Equal("31.0.0", link.Status.ObsVersion);
        Assert.True(await TestLinks.Within(Wait, () => Lines(log, "[video] OBS link connected.").Count >= 1));
    }

    // ================================================================ C2: scene names OBS has

    [Fact]
    public void C2_A_scene_name_typed_for_the_clubs_own_collection_becomes_HeatCallers_after_Set_up_OBS()
    {
        // Typed before Set up OBS existed, for scenes in the club's own collection.
        var settings = new AppSettings
        {
            ObsSwitchScenes = true,
            ObsSceneStaging = "Pits",
            ObsSceneRacing = "Track cam",
            ObsSceneFinished = "Podium",
            ObsSceneBetween = "Logo",
        };

        StreamWiring.FillSceneNames(settings, ObsSetupPlan.AllScenes);

        Assert.True(settings.ObsSwitchScenes);
        Assert.Equal(ObsSetupPlan.Grid, settings.ObsSceneStaging);
        Assert.Equal(ObsSetupPlan.Racing, settings.ObsSceneRacing);
        Assert.Equal(ObsSetupPlan.Result, settings.ObsSceneFinished);
        Assert.Equal(ObsSetupPlan.BetweenRaces, settings.ObsSceneBetween);
        Assert.Equal(ObsSetupPlan.Racing, ObsScenes.ToSend(settings, RaceState.Racing, practice: false, demo: false, beRightBack: false));
    }

    [Theory]
    [InlineData("Track cam", "Track cam")]
    [InlineData(" Track cam ", " Track cam ")]
    [InlineData("track cam", "Racing")]
    [InlineData("Pits", "Racing")]
    [InlineData("", "Racing")]
    [InlineData(null, "Racing")]
    public void C2_A_clubs_own_name_stays_only_when_OBS_has_that_scene(string? typed, string kept)
    {
        IReadOnlyCollection<string> scenes = [.. ObsSetupPlan.AllScenes, "Track cam"];
        Assert.Equal(kept, StreamWiring.SceneToKeep(typed, ObsSetupPlan.Racing, scenes));
    }

    [Fact]
    public async Task C2_A_finished_Set_up_OBS_says_which_scenes_the_HeatCaller_collection_has()
    {
        using var obs = StreamSetupObsSetupTests.StatefulObs(out _);
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var report = await ObsSetup.RunAsync(link, new ObsSetup.Choices(true, "http://localhost:8080/overlay/auto", null, false, null, null), null, CancellationToken.None);

        Assert.True(report.Done, report.Words);
        Assert.All(ObsSetupPlan.AllScenes, scene => Assert.Contains(scene, report.Scenes));
        Assert.DoesNotContain("Track cam", report.Scenes);

        // OBS's default scene, removed by this run, is no longer there to switch to.
        Assert.DoesNotContain("Scene", report.Scenes);

        var settings = new AppSettings { ObsSceneStaging = "Scene", ObsSceneRacing = "Track cam" };
        StreamWiring.FillSceneNames(settings, report.Scenes);
        Assert.Equal(ObsSetupPlan.Grid, settings.ObsSceneStaging);
        Assert.Equal(ObsSetupPlan.Racing, settings.ObsSceneRacing);
    }

    // ================================================================ C3 and C4: only the quality, only when it differs

    private static readonly StreamQualityChoice P1080p30 = StreamQuality.For(12, true);

    private static ObsSetupInputs AtQuality(StreamQualityChoice q) => new()
    {
        SamePc = true,
        OverlayUrl = "http://localhost:8080/overlay/auto",
        Quality = q,
        OutputMode = ObsOutputMode.Simple,
        CurrentCollection = ObsSetupPlan.Collection,
        Collections = [ObsSetupPlan.Collection],
        Scenes = ObsSetupPlan.AllScenes,
        Canvas = (1920, 1080),
        Output = (q.Width, q.Height),
        Fps = q.Fps,
        StreamAudioUrl = "http://localhost:8080/stream-audio",
    };

    [Fact]
    public void C4_OBS_at_the_quality_is_known_only_when_it_said_its_canvas_size_and_frame_rate()
    {
        Assert.Equal("1080p30", P1080p30.Name);
        Assert.True(ObsSetupPlan.HasQuality(AtQuality(P1080p30), P1080p30));
        Assert.False(ObsSetupPlan.HasQuality(AtQuality(P1080p30) with { Fps = 60 }, P1080p30));
        Assert.False(ObsSetupPlan.HasQuality(AtQuality(P1080p30) with { Fps = null }, P1080p30));
        Assert.False(ObsSetupPlan.HasQuality(AtQuality(P1080p30) with { Output = (1280, 720) }, P1080p30));
        Assert.False(ObsSetupPlan.HasQuality(AtQuality(P1080p30) with { Canvas = (2560, 1440) }, P1080p30));
        Assert.False(ObsSetupPlan.HasQuality(AtQuality(P1080p30) with { Canvas = null }, P1080p30));
    }

    [Fact]
    public void C4_Set_up_OBS_with_the_virtual_camera_on_and_OBS_already_at_the_quality_is_not_refused_or_sent_it()
    {
        var plan = ObsSetupPlan.Build(AtQuality(P1080p30) with { ObsVirtualCamera = true });

        Assert.Null(plan.Refusal);
        Assert.DoesNotContain(plan.Steps, s => s.RequestType == "SetVideoSettings");
        Assert.Contains(plan.Steps, s => s.RequestType == "SetProfileParameter" && s.Words == "Set the video bitrate to 6000 Kbps");

        // A picture that has to change is still refused, as bug hunt 26 #24 decided.
        Assert.Equal(ObsSetupPlan.VirtualCameraOn, ObsSetupPlan.Build(AtQuality(P1080p30) with { ObsVirtualCamera = true, Fps = 60 }).Refusal);
        Assert.Contains(ObsSetupPlan.Build(AtQuality(P1080p30) with { Fps = 60 }).Steps, s => s.RequestType == "SetVideoSettings");
    }

    [Fact]
    public void C3_Go_lives_nightly_quality_plans_only_the_picture_and_the_bitrate()
    {
        var plan = ObsSetupPlan.QualityOnly(AtQuality(P1080p30) with { Fps = 60 }, P1080p30, simpleKbps: 9000);

        Assert.Null(plan.Refusal);
        Assert.Equal(new[] { "SetVideoSettings", "SetProfileParameter" }, plan.Steps.Select(s => s.RequestType));
        Assert.DoesNotContain(plan.Steps, s => s.RequestType is "SetInputMute" or "SetCurrentProgramScene" or "CreateScene");
    }

    [Fact]
    public void C3_An_OBS_that_has_the_quality_and_bitrate_already_is_sent_nothing()
    {
        Assert.Empty(ObsSetupPlan.QualityOnly(AtQuality(P1080p30), P1080p30, simpleKbps: 6000).Steps);
        Assert.Empty(ObsSetupPlan.QualityOnly(AtQuality(P1080p30) with { ObsVirtualCamera = true }, P1080p30, simpleKbps: 6000).Steps);

        // Same picture, another bitrate (the 720p30 choices differ only by it): just the bitrate.
        Assert.Equal(new[] { "SetProfileParameter" }, ObsSetupPlan.QualityOnly(AtQuality(P1080p30), P1080p30, simpleKbps: 4500).Steps.Select(s => s.RequestType));

        // Advanced mode: the bitrate to set by hand, every time (lookback CL1).
        Assert.Equal(new[] { ObsStep.Manual }, ObsSetupPlan.QualityOnly(AtQuality(P1080p30) with { OutputMode = ObsOutputMode.Advanced }, P1080p30, null).Steps.Select(s => s.RequestType));
        Assert.Contains(ObsSetupPlan.QualityOnly(AtQuality(P1080p30) with { OutputMode = ObsOutputMode.Advanced, Fps = 60 }, P1080p30, null).Steps, s => s.RequestType == ObsStep.Manual);
    }

    [Fact]
    public void CL1_Advanced_mode_at_the_same_720p30_picture_is_still_told_tonights_lower_bitrate()
    {
        // Last night 720p30 at 3000 Kbps went in; tonight's slower upload picks 720p30 at about 2000.
        var last = StreamQuality.For(6, false);
        var tonight = StreamQuality.For(3.7, false);
        Assert.Equal(last.Name, tonight.Name);
        Assert.Equal(3000, last.VideoKbps);
        Assert.True(tonight.VideoKbps < last.VideoKbps);

        var plan = ObsSetupPlan.QualityOnly(AtQuality(last) with { OutputMode = ObsOutputMode.Advanced }, tonight, null);

        Assert.Null(plan.Refusal);
        Assert.DoesNotContain(plan.Steps, s => s.RequestType == "SetVideoSettings");
        var manual = Assert.Single(plan.Steps, s => s.RequestType == ObsStep.Manual);
        Assert.Contains($"Bitrate {tonight.VideoKbps} Kbps", manual.Words, StringComparison.Ordinal);
    }

    [Fact]
    public void CL2_FpsOf_carries_its_own_doc_comment_and_SizeOf_keeps_its_one()
    {
        var source = Source("ObsSetup.cs").Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.DoesNotContain("</summary>\n    /// <summary>GetVideoSettings' frame rate", source, StringComparison.Ordinal);
        Assert.Contains("or null when either isn't a whole number above 0.</summary>\n    private static (int Width, int Height)? SizeOf(", source, StringComparison.Ordinal);
    }

    [Fact]
    public void C3_Go_lives_nightly_quality_is_still_refused_while_OBS_streams_or_records_or_the_virtual_camera_needs_stopping()
    {
        Assert.Equal("Stop the stream first.", ObsSetupPlan.QualityOnly(AtQuality(P1080p30) with { ObsStreaming = true }, P1080p30, 0).Refusal);
        Assert.Equal("Stop OBS's recording first.", ObsSetupPlan.QualityOnly(AtQuality(P1080p30) with { ObsRecording = true }, P1080p30, 0).Refusal);
        Assert.Equal(ObsSetupPlan.VirtualCameraOn, ObsSetupPlan.QualityOnly(AtQuality(P1080p30) with { ObsVirtualCamera = true, Output = (1280, 720) }, P1080p30, 6000).Refusal);
    }

    [Fact]
    public async Task C3_Putting_the_quality_in_reads_OBS_and_sends_only_what_differs()
    {
        using var obs = StreamSetupObsSetupTests.StatefulObs(out _);
        obs.Answers["GetVideoSettings"] = (true, 100, "", new { baseWidth = 1920, baseHeight = 1080, outputWidth = 1920, outputHeight = 1080, fpsNumerator = 60, fpsDenominator = 1 });
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port));
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var report = await ObsSetup.PutQualityAsync(link, P1080p30, CancellationToken.None);

        Assert.True(report.Done, report.Words);
        var sent = obs.RequestTypes.Where(t => !t.StartsWith("Get", StringComparison.Ordinal)).ToList();
        Assert.Equal(new[] { "SetVideoSettings", "SetProfileParameter" }, sent);
    }

    [Fact]
    public void C3_Go_live_no_longer_runs_the_whole_of_Set_up_OBS_to_put_a_new_quality_in() =>
        Assert.DoesNotContain("SetUpObsAsync(askFirst: false, token, fresh)", Source("StreamNightFlow.cs"), StringComparison.Ordinal);

    [Fact]
    public void C2_The_finished_run_hands_its_scenes_to_the_scene_names() =>
        Assert.Contains("StreamWiring.FillSceneNames(S, report.Scenes);", Source("StreamNightFlow.cs"), StringComparison.Ordinal);

    private static string Source(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir.FullName, "HeatCaller", "HeatCaller", file));
    }

    private static List<string> Lines(List<string> log, string start)
    {
        lock (log)
        {
            return log.Where(l => l.StartsWith(start, StringComparison.Ordinal)).ToList();
        }
    }
}
