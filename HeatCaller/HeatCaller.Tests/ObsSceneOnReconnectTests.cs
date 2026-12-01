namespace HeatCaller.Tests;

/// <summary>
/// 30 Nov 2026, asked by Asher after bug hunt 26 (bug hunt 24 had left it
/// open on a split): a scene change asked for while the OBS link was down was
/// thrown away, and nothing set the scene when the link came back. With OBS
/// on a second PC and the Wi-Fi dropping across the start, viewers sat on the
/// old scene until the next change of race state.
/// </summary>
public sealed class ObsSceneOnReconnectTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private static AppSettings Scenes(bool on = true) => new()
    {
        ObsSwitchScenes = on,
        ObsSceneStaging = "Grid",
        ObsSceneRacing = "Racing",
        ObsSceneFinished = "Result",
        ObsSceneBetween = "Between",
    };

    [Fact]
    public void The_scene_to_send_is_the_race_states_only_when_switching_is_on_and_nothing_holds_it()
    {
        Assert.Equal("Racing", ObsScenes.ToSend(Scenes(), RaceState.Racing, practice: false, demo: false, beRightBack: false));
        Assert.Equal("Grid", ObsScenes.ToSend(Scenes(), RaceState.Staging, practice: false, demo: false, beRightBack: false));

        // The club never turned it on, practice, a demo, and Be right back held on the Stream page.
        Assert.Equal(string.Empty, ObsScenes.ToSend(Scenes(on: false), RaceState.Racing, practice: false, demo: false, beRightBack: false));
        Assert.Equal(string.Empty, ObsScenes.ToSend(Scenes(), RaceState.Racing, practice: true, demo: false, beRightBack: false));
        Assert.Equal(string.Empty, ObsScenes.ToSend(Scenes(), RaceState.Racing, practice: false, demo: true, beRightBack: false));
        Assert.Equal(string.Empty, ObsScenes.ToSend(Scenes(), RaceState.Racing, practice: false, demo: false, beRightBack: true));
    }

    [Fact]
    public void A_link_that_comes_back_asks_for_a_scene_only_when_one_was_missed()
    {
        Assert.Equal("Racing", ObsLink.SceneAfterReconnect(unconfirmed: "Grid", " Racing "));

        // Nothing was missed: OBS is left on Starting soon, or whatever the director picked.
        Assert.Equal(string.Empty, ObsLink.SceneAfterReconnect(unconfirmed: "", "Racing"));
        Assert.Equal(string.Empty, ObsLink.SceneAfterReconnect(unconfirmed: null, "Racing"));

        // Missed, but nothing is to be sent now (switching was turned off).
        Assert.Equal(string.Empty, ObsLink.SceneAfterReconnect(unconfirmed: "Grid", ""));
        Assert.Equal(string.Empty, ObsLink.SceneAfterReconnect(unconfirmed: "Grid", null));
    }

    [Fact]
    public async Task A_scene_asked_for_while_the_link_was_down_is_made_up_for_with_the_races_scene_as_it_is_now()
    {
        var first = new FakeObs();
        var port = first.Port;
        var sceneNow = "Result";
        using var link = TestLinks.Make(TestLinks.Settings(port), new StreamTonight());
        link.SceneOnReconnect = () => sceneNow;

        try
        {
            link.Start();
            Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);
        }
        finally
        {
            // OBS's PC drops off the network.
            first.Dispose();
        }

        Assert.True(await TestLinks.Within(Wait, () => !link.Status.Connected), link.State);

        // The race goes green while the link is down: this used to be thrown away.
        link.SwitchTo("Racing");

        // By the time the link is back the race has finished.
        using var second = new FakeObs(port: port);
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        Assert.True(
            await TestLinks.Within(Wait, () => second.Requests.Any(r => r.Type == "SetCurrentProgramScene" && r.Data.Contains("Result"))),
            string.Join(", ", second.RequestTypes));
        Assert.DoesNotContain(second.Requests, r => r.Type == "SetCurrentProgramScene" && r.Data.Contains("Racing"));
    }

    [Fact]
    public async Task A_link_that_comes_back_with_nothing_missed_leaves_obs_on_its_scene()
    {
        var first = new FakeObs();
        var port = first.Port;
        var asked = 0;
        using var link = TestLinks.Make(TestLinks.Settings(port), new StreamTonight());
        link.SceneOnReconnect = () =>
        {
            asked++;
            return "Racing";
        };

        try
        {
            link.Start();
            Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);
        }
        finally
        {
            first.Dispose();
        }

        Assert.True(await TestLinks.Within(Wait, () => !link.Status.Connected), link.State);

        using var second = new FakeObs(port: port);
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        // Long enough for a scene to have been sent if one were going to be.
        await Task.Delay(TimeSpan.FromSeconds(1));

        Assert.Equal(0, asked);
        Assert.DoesNotContain("SetCurrentProgramScene", second.RequestTypes);
    }

    [Fact]
    public void The_window_uses_one_rule_for_a_change_of_race_state_and_for_the_link_coming_back()
    {
        var window = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.Video.cs"));

        Assert.Contains("ObsScenes.ToSend(_settings, state, _race.IsPracticeMode, _race.IsDemoMode, _streamFlow?.BeRightBack == true)", window, StringComparison.Ordinal);
        Assert.Contains("_obsLink.SceneOnReconnect = () =>", window, StringComparison.Ordinal);
        Assert.Contains("ObsScenes.ToSend(_settings, _race.State, _race.IsPracticeMode, _race.IsDemoMode, _streamFlow?.BeRightBack == true);", window, StringComparison.Ordinal);
    }

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);

        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "check.cmd")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root");
    }
}
