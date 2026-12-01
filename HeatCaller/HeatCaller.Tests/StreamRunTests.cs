using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// The Stream page's long runs, step by step, and what the page draws while
/// they go on (30 Nov 2026, plans/stream-wait-motion-plan.md, option H).
/// </summary>
public sealed class StreamRunTests
{
    private static readonly DateTime T0 = new(2026, 11, 30, 19, 0, 0, DateTimeKind.Utc);

    private static DateTime At(double seconds) => T0.AddSeconds(seconds);

    private static StreamRun.Report Run(StreamRun.Id id) => new(id, StreamRun.State.Running);

    private static Dictionary<string, List<long>> Learned(params (StreamRun.Id Id, double Seconds)[] times)
    {
        var history = new Dictionary<string, List<long>>();

        foreach (var (id, s) in times)
        {
            StreamStepHistory.Add(history, id, TimeSpan.FromSeconds(s));
        }

        return history;
    }

    // ---------------------------------------------------------------- the plan

    [Fact]
    public void Go_live_from_nothing_plans_every_step_in_go_lives_order()
    {
        var plan = StreamRun.PlanFor(new StreamRun.PlanFacts
        {
            VideoOn = false,
            SignedIn = true,
            ServerNeeded = true,
            ObsNeedsStarting = true,
            MeasureNeeded = true,
            ObsNeedsSettingUp = true,
            ObsStartsWithGoLive = true,
            GoingLive = true,
        });

        Assert.Equal(
            new[]
            {
                StreamRun.Id.TurnOnVideo, StreamRun.Id.Internet, StreamRun.Id.StartServer, StreamRun.Id.StartObs, StreamRun.Id.MeasureUpload,
                StreamRun.Id.SetUpObs, StreamRun.Id.FillCamera, StreamRun.Id.YouTubeStream, StreamRun.Id.KeyIntoObs, StreamRun.Id.Broadcast,
                StreamRun.Id.ObsSends, StreamRun.Id.YouTubeShows,
            },
            plan);
    }

    [Fact]
    public void Obs_already_streaming_is_left_alone_and_fix_all_plans_no_youtube()
    {
        var streaming = StreamRun.PlanFor(new StreamRun.PlanFacts { VideoOn = true, SignedIn = true, ObsStreaming = true, MeasureNeeded = true, ObsNeedsSettingUp = true, ObsStartsWithGoLive = true, GoingLive = true });
        Assert.Equal(new[] { StreamRun.Id.Internet, StreamRun.Id.YouTubeStream, StreamRun.Id.Broadcast }, streaming);

        var fixAll = StreamRun.PlanFor(new StreamRun.PlanFacts { VideoOn = true, SignedIn = true, ObsNeedsSettingUp = true, GoingLive = false });
        Assert.Equal(new[] { StreamRun.Id.Internet, StreamRun.Id.SetUpObs, StreamRun.Id.FillCamera }, fixAll);
    }

    [Fact]
    public void Each_step_is_somebodys_turn_and_the_person_is_never_working()
    {
        foreach (var id in Enum.GetValues<StreamRun.Id>())
        {
            var info = StreamRun.For(id);
            Assert.False(string.IsNullOrWhiteSpace(info.Label));
        }

        Assert.Equal(StreamRun.Who.Person, StreamRun.For(StreamRun.Id.TestStudio).Who);
        Assert.Equal(StreamWaitLook.Turn.Person, StreamWaitLook.TurnOf(StreamRun.Who.Person));
        Assert.Equal(StreamWaitLook.Turn.Waiting, StreamWaitLook.TurnOf(StreamRun.Who.Obs));
        Assert.Equal(TimeSpan.FromSeconds(45), StreamRun.For(StreamRun.Id.StartObs).Bound);
    }

    [Fact]
    public void Test_the_stream_is_at_its_first_check_without_an_answer()
    {
        var lines = new List<StreamWiring.TestLine>
        {
            new(StreamWiring.TestCheck.ObsConnected, true, "OBS is connected."),
            new(StreamWiring.TestCheck.ObsSending, null, "Waiting for OBS to start streaming..."),
            new(StreamWiring.TestCheck.OverlayAnswering, null, "Checking the graphics page..."),
        };

        Assert.Equal(StreamRun.Id.TestSending, StreamRun.TestStepFor(lines));
        Assert.Null(StreamRun.TestStepFor([new(StreamWiring.TestCheck.ObsConnected, true, "OBS is connected.")]));
    }

    // ---------------------------------------------------------------- the history

    [Fact]
    public void The_history_keeps_five_and_says_the_middle_one()
    {
        var history = Learned(
            (StreamRun.Id.StartObs, 9), (StreamRun.Id.StartObs, 40), (StreamRun.Id.StartObs, 10),
            (StreamRun.Id.StartObs, 11), (StreamRun.Id.StartObs, 8), (StreamRun.Id.StartObs, 12));

        Assert.Equal(StreamStepHistory.Kept, history["StartObs"].Count);
        Assert.Equal(TimeSpan.FromSeconds(11), StreamStepHistory.Usual(history, StreamRun.Id.StartObs));
        Assert.Null(StreamStepHistory.Usual(history, StreamRun.Id.SetUpObs));
        Assert.Null(StreamStepHistory.Usual(null, StreamRun.Id.SetUpObs));
    }

    // ---------------------------------------------------------------- the tracker

    [Fact]
    public void Steps_go_past_in_order_skipped_ones_are_already_and_each_one_that_ran_is_learned()
    {
        var run = new StreamRunTracker();
        var learned = new List<(StreamRun.Id, TimeSpan)>();
        run.Learned += (id, took) => learned.Add((id, took));

        run.Start(StreamPageLayout.LongRun.GoLive, At(0));
        run.SetPlan([StreamRun.Id.Internet, StreamRun.Id.StartServer, StreamRun.Id.StartObs, StreamRun.Id.FillCamera]);
        run.Report(Run(StreamRun.Id.Internet), At(0));
        run.Report(Run(StreamRun.Id.StartObs), At(1));
        run.Report(Run(StreamRun.Id.FillCamera), At(10));
        run.End(At(11));

        Assert.Equal(
            new[] { StreamRun.State.Done, StreamRun.State.Already, StreamRun.State.Done, StreamRun.State.Done },
            run.Steps.Select(s => s.State));
        Assert.Equal(StreamRun.Id.StartServer, run.Steps[1].Id);
        Assert.Equal(StreamRun.State.Done, run.Outcome);
        Assert.Equal(new[] { StreamRun.Id.Internet, StreamRun.Id.StartObs, StreamRun.Id.FillCamera }, learned.Select(l => l.Item1));
        Assert.Equal(TimeSpan.FromSeconds(9), learned[1].Item2);
    }

    [Fact]
    public void A_stop_stops_the_step_under_way_and_is_not_learned()
    {
        var run = new StreamRunTracker();
        var learned = 0;
        run.Learned += (_, _) => learned++;

        run.Start(StreamPageLayout.LongRun.GoLive, At(0));
        run.Report(Run(StreamRun.Id.Internet), At(0));
        run.Report(new StreamRun.Report(null, StreamRun.State.Stopped, "This laptop isn't reaching the internet."), At(5));
        run.End(At(5));

        Assert.Equal(StreamRun.State.Stopped, run.Outcome);
        Assert.Equal(StreamRun.Id.Internet, run.Current!.Id);
        Assert.Equal(0, learned);
    }

    [Fact]
    public void A_report_after_the_run_ended_changes_nothing()
    {
        var run = new StreamRunTracker();
        run.Start(StreamPageLayout.LongRun.GoLive, At(0));
        run.Report(Run(StreamRun.Id.Internet), At(0));
        run.End(At(1));

        run.Report(Run(StreamRun.Id.StartObs), At(2));

        Assert.Single(run.Steps);
    }

    [Fact]
    public void A_run_of_one_step_is_at_that_step_from_the_press()
    {
        var run = new StreamRunTracker();
        run.Start(StreamPageLayout.LongRun.SetUpObs, At(0));

        Assert.Equal(StreamRun.Id.SetUpObs, run.Current!.Id);
        Assert.Equal(StreamRun.State.Running, run.Current.State);
    }

    [Fact]
    public void Set_up_obs_by_hand_that_measures_first_learns_each_its_own_time()
    {
        // The build's look-back: the press's Set up OBS was taken as done when the measure began.
        var run = new StreamRunTracker();
        var learned = new List<(StreamRun.Id Id, TimeSpan Took)>();
        run.Learned += (id, took) => learned.Add((id, took));

        run.Start(StreamPageLayout.LongRun.SetUpObs, At(0));
        run.Report(Run(StreamRun.Id.MeasureUpload), At(0.1));
        run.Report(Run(StreamRun.Id.SetUpObs), At(10));
        run.End(At(18));

        Assert.Equal(new[] { (StreamRun.Id.MeasureUpload, TimeSpan.FromSeconds(9.9)), (StreamRun.Id.SetUpObs, TimeSpan.FromSeconds(8)) }, learned);
        Assert.Equal(new[] { StreamRun.Id.MeasureUpload, StreamRun.Id.SetUpObs }, run.Steps.Select(s => s.Id));
    }

    [Fact]
    public void A_run_of_one_step_refused_at_once_learns_nothing()
    {
        var run = new StreamRunTracker();
        var learned = 0;
        run.Learned += (_, _) => learned++;

        run.Start(StreamPageLayout.LongRun.SetUpObs, At(0));
        run.Report(new StreamRun.Report(null, StreamRun.State.Stopped, "OBS is streaming, so HeatCaller can't change its scenes now."), At(0.05));
        run.End(At(0.05));

        Assert.Equal(0, learned);
        Assert.Equal(StreamRun.State.Stopped, run.Outcome);
    }

    [Fact]
    public void Youtube_showing_the_stream_outlasts_the_work_until_youtube_shows_it_or_the_limit()
    {
        var run = new StreamRunTracker();
        run.Start(StreamPageLayout.LongRun.GoLive, At(0));
        run.Report(Run(StreamRun.Id.ObsSends), At(0));
        run.Report(Run(StreamRun.Id.YouTubeShows), At(1));
        run.End(At(1));

        Assert.False(run.Working);
        Assert.True(run.Tail);
        Assert.Null(run.EndedUtc);

        run.TailOver(shown: true, At(15));
        Assert.False(run.Tail);
        Assert.Equal(StreamRun.State.Done, run.Outcome);

        var late = new StreamRunTracker();
        late.Start(StreamPageLayout.LongRun.GoLive, At(0));
        late.Report(Run(StreamRun.Id.YouTubeShows), At(0));
        late.End(At(0));
        late.TailOver(shown: false, At(60));
        Assert.Equal(StreamRun.State.Person, late.Outcome);
        Assert.Equal(StreamRun.YouTubeNotShownYet, late.Current!.Words);
    }

    // ---------------------------------------------------------------- the look

    [Fact]
    public void The_ladder_says_more_only_as_a_step_runs_late()
    {
        var obs = StreamRun.For(StreamRun.Id.StartObs);
        var usual = TimeSpan.FromSeconds(10);

        Assert.Equal("Waiting on OBS.", StreamWaitLook.Ladder(obs, TimeSpan.FromSeconds(14), usual));

        var late = StreamWaitLook.Ladder(obs, TimeSpan.FromSeconds(16), usual);
        Assert.StartsWith("Waiting on OBS. Taking longer than usual. OBS loads its plugins", late);
        Assert.EndsWith("HeatCaller gives it up to 45 s.", late);

        // Never late before 3 s, however quick it usually is; with nothing learned, half its limit.
        Assert.Equal(TimeSpan.FromSeconds(3), StreamWaitLook.LateAfter(TimeSpan.FromSeconds(1), null));
        Assert.Equal(TimeSpan.FromSeconds(22.5), StreamWaitLook.LateAfter(null, TimeSpan.FromSeconds(45)));
        Assert.Equal(string.Empty, StreamWaitLook.Ladder(StreamRun.For(StreamRun.Id.SetUpObs) with { Who = StreamRun.Who.HeatCaller }, TimeSpan.FromSeconds(2), null));
    }

    [Fact]
    public void The_button_counts_down_only_from_learned_times_and_stops_counting_past_one()
    {
        var history = Learned((StreamRun.Id.StartObs, 10), (StreamRun.Id.FillCamera, 2));
        var run = new StreamRunTracker();
        run.Start(StreamPageLayout.LongRun.GoLive, At(0));
        run.SetPlan([StreamRun.Id.StartObs, StreamRun.Id.FillCamera]);
        run.Report(Run(StreamRun.Id.StartObs), At(0));

        Assert.Equal("About 8 s · Start OBS", StreamWaitLook.Caption(run, At(4), history));

        // Past its usual time: no promise it can't keep, just the step.
        Assert.Equal("Start OBS...", StreamWaitLook.Caption(run, At(11), history));

        // A step never timed here: no countdown at all.
        Assert.Equal("Start OBS...", StreamWaitLook.Caption(run, At(4), Learned((StreamRun.Id.StartObs, 10))));
    }

    [Fact]
    public void The_fill_never_runs_ahead_of_the_step_under_way()
    {
        var history = Learned((StreamRun.Id.StartObs, 10), (StreamRun.Id.FillCamera, 10));
        var run = new StreamRunTracker();
        run.Start(StreamPageLayout.LongRun.GoLive, At(0));
        run.SetPlan([StreamRun.Id.StartObs, StreamRun.Id.FillCamera]);
        run.Report(Run(StreamRun.Id.StartObs), At(0));

        Assert.Equal(0.25, StreamWaitLook.Fill(run, At(5), history), 3);

        // Long past its usual time it still stops at 90% of its own half.
        Assert.Equal(0.45, StreamWaitLook.Fill(run, At(40), history), 3);

        run.Report(Run(StreamRun.Id.FillCamera), At(40));
        Assert.Equal(0.5, StreamWaitLook.Fill(run, At(40), history), 3);
    }

    [Fact]
    public void The_persons_turn_and_a_stop_move_nothing_and_count_nothing()
    {
        var history = Learned((StreamRun.Id.TestStudio, 8));
        var run = new StreamRunTracker();
        run.Start(StreamPageLayout.LongRun.TestTheStream, At(0));
        run.Report(new StreamRun.Report(StreamRun.Id.TestStudio, StreamRun.State.Person), At(1));

        var look = StreamWaitLook.At(run, At(3), history, motion: true);
        Assert.Equal(StreamWaitLook.Turn.Person, look.Line);
        Assert.False(look.Moving);
        Assert.Equal("YouTube Studio: your turn", look.Caption);
        Assert.Equal(string.Empty, look.Ladder);

        var stopped = new StreamRunTracker();
        stopped.Start(StreamPageLayout.LongRun.GoLive, At(0));
        stopped.Report(Run(StreamRun.Id.Internet), At(0));
        stopped.Report(new StreamRun.Report(null, StreamRun.State.Stopped, "Offline."), At(5));
        stopped.End(At(5));

        var after = StreamWaitLook.At(stopped, At(6), null, motion: true);
        Assert.Equal(StreamWaitLook.Turn.Stopped, after.Line);
        Assert.False(after.Moving);
        Assert.False(after.ButtonShown);

        // A minute later the line is plain again.
        Assert.Equal(StreamWaitLook.Look.Nothing, StreamWaitLook.At(stopped, At(70), null, motion: true));
    }

    [Fact]
    public void Working_travels_and_waiting_breathes_unless_windows_animations_are_off()
    {
        var run = new StreamRunTracker();
        run.Start(StreamPageLayout.LongRun.GoLive, At(0));
        run.Report(Run(StreamRun.Id.TurnOnVideo), At(0));

        var a = StreamWaitLook.At(run, At(0.6), null, motion: true);
        var b = StreamWaitLook.At(run, At(1.2), null, motion: true);
        Assert.Equal(StreamWaitLook.Turn.Working, a.Line);
        Assert.True(a.Moving);
        Assert.Equal(0.25, a.Glow, 3);
        Assert.Equal(0.5, b.Glow, 3);
        Assert.Equal(StreamChain.LinkId.HeatCaller, a.Link);

        run.Report(Run(StreamRun.Id.StartObs), At(2));
        var waiting = StreamWaitLook.At(run, At(2), null, motion: true);
        Assert.Equal(StreamWaitLook.Turn.Waiting, waiting.Line);
        Assert.Equal(StreamChain.LinkId.CameraAndObs, waiting.Link);

        var still = StreamWaitLook.At(run, At(3), null, motion: false);
        Assert.False(still.Moving);
        Assert.Equal(1, still.Glow);
        Assert.Equal(0, still.Dot);
        Assert.Equal(StreamWaitLook.Turn.Waiting, still.Line);
    }

    [Fact]
    public void Nothing_moves_faster_than_rule_four_allows()
    {
        Assert.True(StreamWaitLook.WorkingPass >= 1.1);
        Assert.True(StreamWaitLook.WaitingBreath >= 1.1);

        // Three dots on a wire: one arrives every trip / 3, no quicker than 0.8 s.
        Assert.True(StreamWaitLook.WorkingDot / 3 >= 0.8 - 1e-9);
        Assert.True(StreamWaitLook.WaitingDot > StreamWaitLook.WorkingDot);
    }
}
