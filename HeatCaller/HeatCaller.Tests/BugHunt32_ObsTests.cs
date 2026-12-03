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

        var settings = new AppSettings { ObsSceneRacing = "Track cam" };
        StreamWiring.FillSceneNames(settings, report.Scenes);
        Assert.Equal(ObsSetupPlan.Racing, settings.ObsSceneRacing);
    }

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
