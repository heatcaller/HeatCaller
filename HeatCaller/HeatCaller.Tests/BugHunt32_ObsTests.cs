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

    private static List<string> Lines(List<string> log, string start)
    {
        lock (log)
        {
            return log.Where(l => l.StartsWith(start, StringComparison.Ordinal)).ToList();
        }
    }
}
