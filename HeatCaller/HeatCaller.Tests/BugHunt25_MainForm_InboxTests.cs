namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 #30 (29 Nov 2026), the spare inbox: building it holds the
/// window for about a second, so it is never built while a car could be on
/// the track - but a warm-up was not counted, because it is not a race
/// state of its own. The warm-up clock and the board stalled, then jumped.
/// </summary>
public sealed class BugHunt25_MainForm_InboxTests
{
    [Theory]
    [InlineData(RaceState.Idle)]
    [InlineData(RaceState.Finished)]
    public void A_warm_up_counts_as_cars_on_the_track(RaceState state)
    {
        Assert.True(MainForm.CarsCouldBeOnTrack(practice: false, warmingUp: true, state));
        Assert.False(MainForm.CarsCouldBeOnTrack(practice: false, warmingUp: false, state));
    }

    [Theory]
    [InlineData(RaceState.Staging)]
    [InlineData(RaceState.Countdown)]
    [InlineData(RaceState.Racing)]
    public void A_race_staged_counting_down_or_running_still_does(RaceState state)
    {
        Assert.True(MainForm.CarsCouldBeOnTrack(practice: false, warmingUp: false, state));
    }

    [Fact]
    public void Practice_still_does()
    {
        Assert.True(MainForm.CarsCouldBeOnTrack(practice: true, warmingUp: false, RaceState.Idle));
    }

    [Fact]
    public void No_spare_is_made_during_a_warm_up_however_quiet_the_pc_is()
    {
        var onTrack = MainForm.CarsCouldBeOnTrack(practice: false, warmingUp: true, RaceState.Idle);

        Assert.False(FocusView.SpareInboxWanted(spareReady: false, inboxOpen: false, onTrack, closingDown: false, TimeSpan.FromMinutes(5)));
        Assert.True(FocusView.SpareInboxWanted(spareReady: false, inboxOpen: false, raceOnTrack: false, closingDown: false, TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void The_spares_timer_asks_that_rule()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.Inbox.cs"));

        Assert.Contains("var raceOnTrack = CarsCouldBeOnTrack(_race.IsPracticeMode, _race.IsWarmingUp, _race.State);", source);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root.");
    }
}
