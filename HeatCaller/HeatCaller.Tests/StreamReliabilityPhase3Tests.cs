using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// Phase 3 of plans/stream-reliability-plan.md (3 Dec 2026): Set up OBS
/// doesn't refuse what it can fix, and a stop is said on the guide's own
/// Now line. The whole Set up OBS runs are in StreamSetupFlowTests (Phase3_...).
/// </summary>
public sealed class StreamReliabilityPhase3Tests
{
    private static readonly DateTime Now = new(2026, 12, 3, 18, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_stop_shows_on_the_guides_now_line_for_a_minute()
    {
        Assert.Equal("Stopped: OBS didn't stop.",
            StreamPageLayout.GuideNowWords(false, "Set up OBS.", StreamRun.State.Stopped, "OBS didn't stop.", Now.AddSeconds(-5), Now));
        Assert.Equal("Your turn: Press Start Streaming in OBS.",
            StreamPageLayout.GuideNowWords(false, "Set up OBS.", StreamRun.State.Person, "Press Start Streaming in OBS.", Now.AddSeconds(-59), Now));

        // After the minute, or a run that went fine, or one still going: the step's own words.
        Assert.Equal("Now: Set up OBS.", StreamPageLayout.GuideNowWords(false, "Set up OBS.", StreamRun.State.Stopped, "OBS didn't stop.", Now.AddMinutes(-1), Now));
        Assert.Equal("Done: Set up OBS.", StreamPageLayout.GuideNowWords(true, "Set up OBS.", StreamRun.State.Done, "All done.", Now, Now));
        Assert.Equal("Now: Set up OBS.", StreamPageLayout.GuideNowWords(false, "Set up OBS.", null, null, null, Now));
        Assert.Equal("Now: Set up OBS.", StreamPageLayout.GuideNowWords(false, "Set up OBS.", StreamRun.State.Stopped, "", Now, Now));
    }

    [Fact]
    public void The_guide_draws_its_now_line_from_the_rule_and_the_buttons_may_stop_a_stray_stream()
    {
        var page = Source("StreamPageControl.cs");
        Assert.Contains("var nowWords = StreamPageLayout.GuideNowWords(done.Contains(step), StreamPageLayout.StepWords(step), Run.Outcome, Run.Current?.Words, Run.EndedUtc, UtcNow());", page, StringComparison.Ordinal);

        var setup = Source("MainForm.StreamSetup.cs");
        Assert.Contains("await Flow.SetUpObsAsync(askFirst: true, token, mayStopStream: true);", setup, StringComparison.Ordinal);

        // Lookback: HeatCaller's own recording, stopped just after the stream, is given a few seconds.
        Assert.Contains("for (var i = 0; i < 10 && obs.Status.Recording; i++)", Source("StreamNightFlow.cs"), StringComparison.Ordinal);

        // Go live's own Set up OBS never stops a stream.
        Assert.Contains("if (!await SetUpObsAsync(askFirst: false, token, quality))", Source("StreamNightFlow.cs"), StringComparison.Ordinal);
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
