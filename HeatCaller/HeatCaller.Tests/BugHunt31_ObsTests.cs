using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 31 (1 Dec 2026), the OBS link and Set up OBS:
/// C1 no OBS address typed is OBS on this laptop for the link too;
/// C2 an OBS link problem is logged once, not on every retry;
/// C3 Set up OBS sends the 16:9 picture at a 16:9 size.
/// Pure rules and the stand-in OBS only; never a real OBS.
/// </summary>
public sealed class BugHunt31_ObsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    // ================================================================ C1: a blank OBS address

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void C1_No_OBS_address_typed_is_OBS_on_this_laptop_for_the_link(string? host)
    {
        var settings = new AppSettings { VideoEnabled = true, VideoObsHost = host!, VideoObsPort = 4455 };

        var target = ObsLink.TargetOf(settings);

        Assert.NotNull(target);
        Assert.Equal("localhost", target.Value.Host);
        Assert.True(ObsHost.IsThisPc(target.Value.Host));

        // Scene switching alone needs the link too; neither on is still off.
        settings.VideoEnabled = false;
        settings.ObsSwitchScenes = true;
        Assert.NotNull(ObsLink.TargetOf(settings));
        settings.ObsSwitchScenes = false;
        Assert.Null(ObsLink.TargetOf(settings));
    }

    [Fact]
    public void C1_A_typed_address_is_used_as_typed()
    {
        Assert.Equal("studio-pc", ObsHost.ForLink("  studio-pc "));
        Assert.Equal("studio-pc", ObsLink.TargetOf(new AppSettings { VideoEnabled = true, VideoObsHost = "studio-pc" })!.Value.Host);
    }

    [Fact]
    public async Task C1_With_no_OBS_address_typed_the_link_reaches_OBS_on_this_laptop()
    {
        using var obs = new FakeObs();
        var settings = TestLinks.Settings(obs.Port);
        settings.VideoObsHost = string.Empty;
        using var link = TestLinks.Make(settings);
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);
    }

    [Fact]
    public void C1_The_off_light_no_longer_sends_the_director_to_Advanced()
    {
        var light = StreamChain.CameraAndObs(new StreamChain.Input
        {
            NowUtc = DateTime.UtcNow, VideoOn = true, Obs = StreamChain.ObsState.Off, ObsHost = "localhost", ObsPort = 4455, ObsOnThisPc = true,
        });

        Assert.DoesNotContain("Advanced", light.Words);
        Assert.Contains("this laptop", light.Words);
        Assert.Equal(StreamChain.Fix.None, light.Fix);
    }

    // ================================================================ C2: one log line per problem

    [Fact]
    public async Task C2_Nothing_answering_is_logged_once_however_many_times_the_link_retries()
    {
        var port = FakeObs.FreePort();
        var log = new List<string>();
        using var link = TestLinks.Make(TestLinks.Settings(port), log: log);
        link.Start();

        Assert.True(await TestLinks.Within(Wait, () => link.Problem == ObsProblem.NothingAnswering), link.State);

        // RetryWait is 200 ms in TestLinks: several more rounds go by.
        await Task.Delay(1500);
        Assert.Single(Lines(log));

        // Once it connected, a later problem is logged again.
        using (var obs = new FakeObs(port: port))
        {
            Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);
        }

        Assert.True(await TestLinks.Within(Wait, () => Lines(log).Count >= 2), string.Join(" | ", Lines(log)));
    }

    private static List<string> Lines(List<string> log)
    {
        lock (log)
        {
            return log.Where(l => l.StartsWith("[video] OBS link: ", StringComparison.Ordinal)).ToList();
        }
    }

    // ================================================================ C3: the sent size is 16:9

    private static ObsSetupInputs Inputs() => new()
    {
        SamePc = true,
        OverlayUrl = "http://localhost:8080/overlay/auto",
        Quality = null,
        OutputMode = ObsOutputMode.Simple,
        CurrentCollection = "Untitled",
        Collections = ["Untitled"],
    };

    [Theory]
    [InlineData(1280, 800, 1280, 720)]
    [InlineData(1680, 1050, 1600, 900)]
    [InlineData(1440, 900, 1280, 720)]
    [InlineData(1024, 768, 960, 540)]
    [InlineData(1920, 1200, 1920, 1080)]
    [InlineData(2560, 1600, 1920, 1080)]
    [InlineData(2560, 1440, 1920, 1080)]
    [InlineData(600, 400, 640, 360)]
    public void C3_An_output_of_another_shape_or_too_big_is_sent_at_a_16x9_size(int width, int height, int sendWidth, int sendHeight) =>
        Assert.Equal((sendWidth, sendHeight), ObsSetupPlan.OutputToSet((width, height)));

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 720)]
    [InlineData(1366, 768)]
    [InlineData(854, 480)]
    public void C3_A_16x9_output_no_bigger_than_the_picture_is_the_clubs_own_choice(int width, int height) =>
        Assert.Null(ObsSetupPlan.OutputToSet((width, height)));

    [Fact]
    public void C3_OBSs_first_run_sizes_on_a_16x10_laptop_are_set_to_a_16x9_picture_sent_at_16x9()
    {
        var plan = ObsSetupPlan.Build(Inputs() with { Canvas = (1920, 1200), Output = (1280, 800) });

        var step = Assert.Single(plan.Steps, s => s.RequestType == "SetVideoSettings");
        var video = JsonSerializer.SerializeToElement(step.Data);
        Assert.Equal(1920, video.GetProperty("baseWidth").GetInt32());
        Assert.Equal(1080, video.GetProperty("baseHeight").GetInt32());
        Assert.Equal(1280, video.GetProperty("outputWidth").GetInt32());
        Assert.Equal(720, video.GetProperty("outputHeight").GetInt32());
        Assert.Equal("Set OBS's picture size to 1920×1080, sent at 1280×720", step.Words);
        Assert.True(step.Optional);
    }

    [Fact]
    public void C3_A_1920x1080_picture_sent_at_another_shape_is_set_too()
    {
        var video = JsonSerializer.SerializeToElement(Assert.Single(ObsSetupPlan.Build(Inputs() with { Canvas = (1920, 1080), Output = (1280, 800) }).Steps,
            s => s.RequestType == "SetVideoSettings").Data);
        Assert.Equal(720, video.GetProperty("outputHeight").GetInt32());

        // A 1920×1080 picture sent at 16:9, or OBS not saying the output: nothing, as before.
        Assert.DoesNotContain(ObsSetupPlan.Build(Inputs() with { Canvas = (1920, 1080), Output = (1280, 720) }).Steps, s => s.RequestType == "SetVideoSettings");
        Assert.DoesNotContain(ObsSetupPlan.Build(Inputs() with { Canvas = (1920, 1080) }).Steps, s => s.RequestType == "SetVideoSettings");
    }

    [Fact]
    public void C3_With_the_virtual_camera_on_the_wrong_shape_is_said_not_set()
    {
        var plan = ObsSetupPlan.Build(Inputs() with { ObsVirtualCamera = true, Canvas = (1920, 1080), Output = (1280, 800) });

        Assert.Null(plan.Refusal);
        Assert.DoesNotContain(plan.Steps, s => s.RequestType == "SetVideoSettings");
        Assert.Contains(plan.Steps, s => s.RequestType == ObsStep.Manual && s.Words == ObsSetupPlan.OutputLeftForVirtualCamera((1280, 800)));
    }

    [Fact]
    public void C3_A_recording_in_progress_is_never_touched()
    {
        var plan = ObsSetupPlan.Build(Inputs() with { ObsRecording = true, Canvas = (1920, 1200), Output = (1280, 800) });

        Assert.NotNull(plan.Refusal);
        Assert.DoesNotContain(plan.Steps, s => s.RequestType == "SetVideoSettings");
    }

    // ================================================================ Lookback

    [Theory]
    [InlineData(2560, 1440)]
    [InlineData(3840, 2160)]
    public void CL1_A_16x9_output_only_too_big_is_not_called_stretched_with_the_virtual_camera_on(int width, int height)
    {
        var plan = ObsSetupPlan.Build(Inputs() with { ObsVirtualCamera = true, Canvas = (1920, 1080), Output = (width, height) });

        var step = Assert.Single(plan.Steps, s => s.RequestType == ObsStep.Manual);
        Assert.DoesNotContain("stretched", step.Words);
        Assert.DoesNotContain("different shape", step.Words);
        Assert.Contains($"{width}×{height}, bigger than the picture", step.Words);
        Assert.Contains("Stop Virtual Camera", step.Words);
    }

    [Fact]
    public void CL1_No_output_size_from_OBS_is_not_said_as_0x0_or_stretched()
    {
        var plan = ObsSetupPlan.Build(Inputs() with { ObsVirtualCamera = true, Canvas = (1920, 1080), Output = (0, 0) });

        var step = Assert.Single(plan.Steps, s => s.RequestType == ObsStep.Manual);
        Assert.DoesNotContain("0×0", step.Words);
        Assert.DoesNotContain("stretched", step.Words);
        Assert.Contains("Stop Virtual Camera", step.Words);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(2560, 1600)]
    public void CL1_An_output_off_16x9_is_still_called_a_different_shape(int width, int height)
    {
        Assert.Contains("a different shape from the picture, so the stream may look stretched", ObsSetupPlan.OutputLeftForVirtualCamera((width, height)));
        Assert.True(ObsSetupPlan.IsSixteenByNine((1366, 768)));
        Assert.False(ObsSetupPlan.IsSixteenByNine((0, 0)));
    }

    [Fact]
    public void CL2_The_help_page_shows_the_off_light_words_the_app_says_now()
    {
        var docs = File.ReadAllText(Path.Combine(RepoRoot, "website", "docs", "online", "race-video.md"));
        var light = StreamChain.CameraAndObs(new StreamChain.Input
        {
            NowUtc = DateTime.UtcNow, VideoOn = true, Obs = StreamChain.ObsState.Off, ObsHost = "localhost", ObsPort = 4455, ObsOnThisPc = true,
        });

        Assert.DoesNotContain("HeatCaller isn't watching OBS.", docs);
        Assert.DoesNotContain("Say where OBS is under **Advanced**", docs);
        Assert.StartsWith("Getting ready to look for OBS on ", light.Words);
        Assert.Contains("| \"Getting ready to look for OBS on ...\" |", docs);
    }

    private static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);

            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
            {
                dir = dir.Parent;
            }

            return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root");
        }
    }
}
