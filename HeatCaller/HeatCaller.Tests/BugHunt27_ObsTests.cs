using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 27 (30 Nov 2026), OBS.
/// M4: #397 made up a scene only when it was asked for while the link's state
/// said down. After a Wi-Fi drop the state stays "connected" for up to a
/// minute, so Staging, Racing, Be right back and That's it for tonight went
/// into the dead socket and were never made up. Now the last scene asked for
/// stays unconfirmed until OBS says yes to it, and a reconnect makes it up.
/// L11: a Restart camera cut short between "off" and "on" left the camera
/// saved as turned off in OBS.
/// </summary>
public sealed class BugHunt27_ObsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    // ------------------------------------------------------------ M4, the rule

    [Fact]
    public void M4_a_race_scene_never_confirmed_is_made_up_with_the_races_scene_now()
    {
        Assert.Equal("Result", ObsLink.SceneAfterReconnect("Racing", "Result"));
        Assert.Equal("Racing", ObsLink.SceneAfterReconnect(" Racing ", "Racing"));
    }

    [Theory]
    [InlineData(ObsSetupPlan.BeRightBack, "")]
    [InlineData(ObsSetupPlan.BeRightBack, null)]
    [InlineData(ObsSetupPlan.ThatsIt, "Between")]
    [InlineData(ObsSetupPlan.StartingSoon, "Between")]
    public void M4_be_right_back_and_thats_it_for_tonight_are_asked_for_again_as_they_were(string unconfirmed, string? sceneNow)
    {
        // The race's scene now is blank while Be right back is held, and the
        // between-races scene after Stop: neither may stand in for them.
        Assert.Equal(unconfirmed, ObsLink.SceneAfterReconnect(unconfirmed, sceneNow));
    }

    [Fact]
    public void M4_a_confirmed_scene_leaves_obs_alone_on_reconnect()
    {
        Assert.Equal(string.Empty, ObsLink.SceneAfterReconnect(string.Empty, "Racing"));
        Assert.Equal(string.Empty, ObsLink.SceneAfterReconnect(null, ObsSetupPlan.BeRightBack));
    }

    [Fact]
    public void M4_only_obs_saying_yes_to_one_of_our_scene_switches_confirms_it()
    {
        using var yes = JsonDocument.Parse("{\"op\":7,\"d\":{\"requestType\":\"SetCurrentProgramScene\",\"requestId\":\"hc-scene-12\",\"requestStatus\":{\"result\":true,\"code\":100}}}");
        using var no = JsonDocument.Parse("{\"op\":7,\"d\":{\"requestType\":\"SetCurrentProgramScene\",\"requestId\":\"hc-scene-12\",\"requestStatus\":{\"result\":false,\"code\":600,\"comment\":\"No scene\"}}}");
        using var other = JsonDocument.Parse("{\"op\":7,\"d\":{\"requestType\":\"GetStats\",\"requestId\":\"hc-req-3\",\"requestStatus\":{\"result\":true,\"code\":100}}}");
        using var anEvent = JsonDocument.Parse("{\"op\":5,\"d\":{\"eventType\":\"StreamStateChanged\"}}");

        Assert.Equal(12L, ObsLink.SceneConfirmed(yes.RootElement));
        Assert.Null(ObsLink.SceneConfirmed(no.RootElement));
        Assert.Null(ObsLink.SceneConfirmed(other.RootElement));
        Assert.Null(ObsLink.SceneConfirmed(anEvent.RootElement));
    }

    [Fact]
    public void M4_a_late_yes_to_an_older_scene_never_clears_a_newer_one()
    {
        using var link = TestLinks.Make(TestLinks.Settings(FakeObs.FreePort()), new StreamTonight());

        // Not started, so both are only noted: asks 1 and 2.
        link.SwitchTo("Grid");
        link.SwitchTo("Racing");

        link.Confirm(1);
        Assert.Equal("Racing", link.UnconfirmedScene);

        link.Confirm(2);
        Assert.Equal(string.Empty, link.UnconfirmedScene);
    }

    // ------------------------------------------------------------ M4, against a stand-in OBS

    /// <summary>
    /// Connects, then OBS stops answering (the Wi-Fi to its PC dropped) while
    /// the link still says connected; <paramref name="ask"/> is sent then.
    /// OBS answers again once the link has noticed, and the requests made
    /// after that are handed back.
    /// </summary>
    private static async Task<List<(string Type, string Data)>> AfterADeadMinuteAsync(Action<ObsLink> ask, Func<string?> sceneNow, Action<ObsLink>? check = null)
    {
        using var obs = new FakeObs();
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port), new StreamTonight());
        link.SceneOnReconnect = sceneNow;
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        obs.Answering = false;
        Assert.Equal("connected", link.State);
        ask(link);
        Assert.NotEqual(string.Empty, link.UnconfirmedScene);

        // Two heartbeats with no answer and the link knows it is dead.
        Assert.True(await TestLinks.Within(Wait, () => !link.Status.Connected), link.State);
        var before = obs.Requests.Count;
        obs.Answering = true;

        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected && obs.Connections >= 2), link.State);
        Assert.True(await TestLinks.Within(Wait, () => link.UnconfirmedScene.Length == 0), "Still waiting on " + link.UnconfirmedScene);
        check?.Invoke(link);

        return obs.Requests.Skip(before).ToList();
    }

    private static IEnumerable<string> ScenesSent(IEnumerable<(string Type, string Data)> requests) =>
        requests.Where(r => r.Type == "SetCurrentProgramScene").Select(r => r.Data);

    [Fact]
    public async Task M4_a_scene_sent_into_a_link_not_yet_known_dead_is_made_up_with_the_races_scene_now()
    {
        // Racing went into the dead link; by the time it is back the race has finished.
        var after = await AfterADeadMinuteAsync(link => link.SwitchTo("Racing"), () => "Result");

        var sent = ScenesSent(after).ToList();
        Assert.Contains(sent, d => d.Contains("Result"));
        Assert.DoesNotContain(sent, d => d.Contains("Racing"));
    }

    [Fact]
    public async Task M4_be_right_back_sent_into_a_dead_link_is_sent_again_when_it_is_back()
    {
        // Be right back is held, so the race's own rule says blank.
        var after = await AfterADeadMinuteAsync(link => link.SwitchTo(ObsSetupPlan.BeRightBack), () => string.Empty);

        Assert.Contains(ScenesSent(after), d => d.Contains(ObsSetupPlan.BeRightBack));
    }

    [Fact]
    public async Task M4_thats_it_for_tonight_sent_into_a_dead_link_is_sent_again_not_the_between_races_scene()
    {
        var after = await AfterADeadMinuteAsync(link => link.SwitchTo(ObsSetupPlan.ThatsIt), () => "Between");

        var sent = ScenesSent(after).ToList();
        Assert.Contains(sent, d => d.Contains("That's it for tonight") || d.Contains("That\\u0027s it for tonight"));
        Assert.DoesNotContain(sent, d => d.Contains("Between"));
    }

    [Fact]
    public async Task M4_a_scene_obs_said_yes_to_is_not_sent_again_after_a_drop()
    {
        using var obs = new FakeObs();
        var asked = 0;
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port), new StreamTonight());
        link.SceneOnReconnect = () =>
        {
            asked++;
            return "Racing";
        };
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        link.SwitchTo("Racing");
        Assert.True(await TestLinks.Within(Wait, () => link.UnconfirmedScene.Length == 0), "OBS's yes was not heard");

        obs.Drop();
        Assert.True(await TestLinks.Within(Wait, () => obs.Connections >= 2 && link.Status.Connected), link.State);
        var before = obs.Requests.Count;
        await Task.Delay(TimeSpan.FromSeconds(1));

        Assert.Equal(0, asked);
        Assert.Empty(ScenesSent(obs.Requests.Skip(before)));
    }

    [Fact]
    public async Task M4_a_scene_obs_refused_stays_unconfirmed()
    {
        using var obs = new FakeObs();
        obs.Answers["SetCurrentProgramScene"] = (false, 600, "No source was found by the name of `Racing`.", null);
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port), new StreamTonight());
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        link.SwitchTo("Racing");
        Assert.True(await TestLinks.Within(Wait, () => obs.RequestTypes.Contains("SetCurrentProgramScene")));
        await Task.Delay(TimeSpan.FromMilliseconds(500));

        Assert.Equal("Racing", link.UnconfirmedScene);
    }

    // ------------------------------------------------------------ L11

    /// <summary>Restart camera's stand-in for OBS: each SetInputSettings answered by <see cref="Answer"/>, by call number.</summary>
    private sealed class CameraObs : IObsRequests
    {
        public bool ObsIsThisPc => true;

        public List<(bool Active, TimeSpan Timeout, bool Cancelled)> Calls { get; } = [];

        /// <summary>By call number (0 is "off"): ok, refused, null for no answer, or throws.</summary>
        public Func<int, CancellationToken, Task<JsonElement?>> Answer { get; set; } = (_, _) => Task.FromResult(Ok());

        public CancellationTokenSource? CancelAfterOff { get; set; }

        public async Task<JsonElement?> RequestAsync(string type, object? data, TimeSpan timeout, CancellationToken token)
        {
            var json = JsonSerializer.Serialize(data);
            var active = json.Contains("\"active\":true", StringComparison.Ordinal);
            Calls.Add((active, timeout, token.IsCancellationRequested));
            var n = Calls.Count - 1;
            var got = await Answer(n, token);

            if (n == 0)
            {
                CancelAfterOff?.Cancel();
            }

            return got;
        }

        public Task<JsonElement?> WaitForEventAsync(string eventType, Func<JsonElement, bool>? match, TimeSpan timeout, CancellationToken token) =>
            Task.FromResult<JsonElement?>(null);

        public static JsonElement? Ok() =>
            JsonSerializer.SerializeToElement(new { requestType = "SetInputSettings", requestStatus = new { result = true, code = 100 } });

        public static JsonElement? Refused() =>
            JsonSerializer.SerializeToElement(new { requestType = "SetInputSettings", requestStatus = new { result = false, code = 600, comment = "No input" } });
    }

    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(10);

    [Fact]
    public async Task L11_a_restart_that_works_is_off_then_on_and_nothing_more()
    {
        var obs = new CameraObs();

        var result = await ObsSetup.RestartCameraAsync(obs, CancellationToken.None, Short);

        Assert.True(result.Done);
        Assert.Equal("The camera was restarted.", result.Words);
        Assert.Equal(new[] { false, true }, obs.Calls.Select(c => c.Active));
    }

    [Fact]
    public async Task L11_a_restart_cancelled_in_the_pause_still_turns_the_camera_back_on()
    {
        using var cancel = new CancellationTokenSource();
        var obs = new CameraObs { CancelAfterOff = cancel };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ObsSetup.RestartCameraAsync(obs, cancel.Token, TimeSpan.FromSeconds(30)));

        Assert.Equal(new[] { false, true }, obs.Calls.Select(c => c.Active));
        // The "on" went with a token of its own, not the cancelled one, and a short wait.
        Assert.False(obs.Calls[1].Cancelled);
        Assert.Equal(ObsSetup.OnAgainWait, obs.Calls[1].Timeout);
    }

    [Fact]
    public async Task L11_an_on_that_gets_no_answer_is_tried_once_more()
    {
        var obs = new CameraObs { Answer = (n, _) => Task.FromResult(n == 1 ? null : CameraObs.Ok()) };

        var result = await ObsSetup.RestartCameraAsync(obs, CancellationToken.None, Short);

        Assert.True(result.Done, result.Words);
        Assert.Equal(new[] { false, true, true }, obs.Calls.Select(c => c.Active));
    }

    [Fact]
    public async Task L11_an_on_that_never_lands_says_the_camera_may_be_off()
    {
        var obs = new CameraObs { Answer = (n, _) => Task.FromResult(n == 0 ? CameraObs.Ok() : CameraObs.Refused()) };

        var result = await ObsSetup.RestartCameraAsync(obs, CancellationToken.None, Short);

        Assert.False(result.Done);
        Assert.Equal(ObsSetup.CameraMayBeOff, result.Words);
        Assert.Equal(new[] { false, true, true }, obs.Calls.Select(c => c.Active));
    }

    [Fact]
    public async Task L11_an_off_cut_short_by_closing_still_sends_on_and_says_so_when_on_fails()
    {
        using var cancel = new CancellationTokenSource();
        var obs = new CameraObs
        {
            Answer = (n, token) =>
            {
                if (n == 0)
                {
                    cancel.Cancel();
                    throw new OperationCanceledException(token);
                }

                return Task.FromResult<JsonElement?>(null);
            },
        };

        var result = await ObsSetup.RestartCameraAsync(obs, cancel.Token, Short);

        Assert.False(result.Done);
        Assert.Equal(ObsSetup.CameraMayBeOff, result.Words);
        Assert.Equal(new[] { false, true }, obs.Calls.Select(c => c.Active));
        Assert.False(obs.Calls[1].Cancelled);
    }

    [Fact]
    public async Task L11_a_restart_cancelled_before_it_starts_sends_nothing()
    {
        var obs = new CameraObs();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ObsSetup.RestartCameraAsync(obs, new CancellationToken(canceled: true), Short));

        Assert.Empty(obs.Calls);
    }
}
