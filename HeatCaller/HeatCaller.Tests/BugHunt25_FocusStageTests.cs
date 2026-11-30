namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 #29 (29 Nov 2026), the Focus stage: when it took longer than
/// its wait to come up, Focus gave up on it and changed the view itself -
/// but the stage still came up afterwards, over the window, with the
/// picture from before the change, and sat there until its six-second cap.
/// A stage that was given up on now never plays.
/// </summary>
public sealed class BugHunt25_FocusStageTests
{
    private static bool AStageIsUp()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                return Application.OpenForms.OfType<FocusStage>().Any(s => !s.IsDisposed && s.Visible);
            }
            catch (InvalidOperationException)
            {
                // The list changed as it was read (a stage coming or going): read again.
                Thread.Sleep(20);
            }
        }

        return true;
    }

    [Fact]
    public void A_stage_given_up_on_does_not_come_up_afterwards()
    {
        var told = 0;

        // No time at all to come up: given up on at once, as the app does
        // when two seconds pass on a PC under heavy load.
        var stage = FocusStage.Begin(
            new Rectangle(60, 60, 320, 200),
            entering: true,
            toMain: action => action(),
            done: () => Interlocked.Increment(ref told),
            take: () => (new Bitmap(320, 200), new FocusScene(0, 0, Rectangle.Empty, Array.Empty<FocusPiece>(), Rectangle.Empty, Rectangle.Empty)),
            upWithin: TimeSpan.Zero);

        if (stage is not null)
        {
            // It came up within no time at all, so it was not given up on
            // and there is nothing to check this run.
            stage.CallOff();
            return;
        }

        // Long enough for a stage that was going to come up to have done
        // so, and far short of the six seconds one used to stay for.
        Thread.Sleep(1500);

        Assert.False(AStageIsUp(), "the stage came up after Focus had given up on it");
        Assert.Equal(0, Volatile.Read(ref told));
    }

    [Fact]
    public void The_stages_thread_checks_it_was_not_given_up_on_before_showing_it()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "FocusStage.cs"));

        var checkedAt = source.IndexOf("if (Volatile.Read(ref givenUp) != 0)", StringComparison.Ordinal);
        var shownAt = source.IndexOf("Application.Run(made);", StringComparison.Ordinal);
        var givenUpAt = source.IndexOf("Volatile.Write(ref givenUp, 1);", StringComparison.Ordinal);
        var calledOffAt = source.IndexOf("Volatile.Read(ref stage)?.Abandon();", StringComparison.Ordinal);

        Assert.True(checkedAt > 0 && shownAt > checkedAt, "checked before the stage is shown");
        Assert.True(givenUpAt > shownAt && calledOffAt > givenUpAt, "and one already on its way up is called off");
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
