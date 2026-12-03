namespace HeatCaller.Tests;

/// <summary>
/// The co-announcer's run of show (plans/co-announcer-plan.md, section 4):
/// who talks in each part of a race. WHY (2 Dec 2026, Asher: "start phase 1"):
/// the co-announcer must never talk over the start, the last minute or the
/// finish, which belong to the human.
/// </summary>
public sealed class BoothRolesTests
{
    private static BoothMoment Racing(int lapsDone, TimeSpan? timeLeft = null, int? lapsLeft = null,
        FlagState flag = FlagState.Green, bool bigMoment = false) =>
        new(RaceState.Racing, flag, lapsDone, timeLeft, lapsLeft, bigMoment, false, TimeSpan.Zero);

    private static BoothMoment Finished(bool winnerNamed, double secondsSince) =>
        new(RaceState.Finished, FlagState.Checkered, 12, null, null, false, winnerNamed, TimeSpan.FromSeconds(secondsSince));

    [Theory]
    [InlineData(RaceState.Idle, BoothPhase.BetweenRaces)]
    [InlineData(RaceState.Staging, BoothPhase.CallUp)]
    [InlineData(RaceState.Countdown, BoothPhase.Start)]
    public void Before_the_green_the_phase_follows_race_control(RaceState state, BoothPhase expected) =>
        Assert.Equal(expected, BoothRoles.PhaseOf(new(state, FlagState.None, 0, null, null, false, false, TimeSpan.Zero)));

    [Theory]
    [InlineData(0, BoothPhase.Start)]
    [InlineData(1, BoothPhase.Settling)]
    [InlineData(2, BoothPhase.Settling)]
    [InlineData(3, BoothPhase.MidRace)]
    [InlineData(9, BoothPhase.MidRace)]
    public void The_first_lap_is_the_start_laps_two_and_three_settle(int lapsDone, BoothPhase expected) =>
        Assert.Equal(expected, BoothRoles.PhaseOf(Racing(lapsDone, timeLeft: TimeSpan.FromMinutes(4))));

    [Fact]
    public void The_last_minute_of_a_timed_race_is_the_humans()
    {
        Assert.Equal(BoothPhase.MidRace, BoothRoles.PhaseOf(Racing(8, timeLeft: TimeSpan.FromSeconds(61))));
        Assert.Equal(BoothPhase.Closing, BoothRoles.PhaseOf(Racing(8, timeLeft: TimeSpan.FromSeconds(60))));
        Assert.False(BoothRoles.RoomMaySpeak(Racing(8, timeLeft: TimeSpan.FromSeconds(30))));
    }

    [Fact]
    public void The_last_two_laps_of_a_lap_race_are_the_humans()
    {
        Assert.Equal(BoothPhase.MidRace, BoothRoles.PhaseOf(Racing(8, lapsLeft: 3)));
        Assert.Equal(BoothPhase.Closing, BoothRoles.PhaseOf(Racing(8, lapsLeft: 2)));
        Assert.Equal(HumanRole.EarGapsOnly, BoothRoles.For(Racing(8, lapsLeft: 1)).Human);
    }

    [Fact]
    public void A_short_race_that_closes_on_lap_two_still_goes_silent()
    {
        // The closing silence wins over the settling laps.
        Assert.Equal(BoothPhase.Closing, BoothRoles.PhaseOf(Racing(1, timeLeft: TimeSpan.FromSeconds(50))));
    }

    [Theory]
    [InlineData(FlagState.Red)]
    [InlineData(FlagState.Yellow)]
    public void A_red_flag_or_a_caution_silences_the_room(FlagState flag)
    {
        var role = BoothRoles.For(Racing(6, timeLeft: TimeSpan.FromMinutes(3), flag: flag));

        Assert.Equal(RoomRole.Silent, role.Room);
        Assert.Equal(TimeSpan.Zero, role.RoomLineLimit);
    }

    [Fact]
    public void A_big_moment_mid_race_is_the_humans()
    {
        Assert.False(BoothRoles.RoomMaySpeak(Racing(6, timeLeft: TimeSpan.FromMinutes(3), bigMoment: true)));
    }

    [Fact]
    public void The_checkered_flag_is_the_finish_before_the_race_is_marked_finished() =>
        Assert.Equal(BoothPhase.Finish, BoothRoles.PhaseOf(Racing(12, flag: FlagState.Checkered)));

    [Fact]
    public void After_the_flag_it_waits_for_the_winner_to_be_named()
    {
        Assert.Equal(BoothPhase.Finish, BoothRoles.PhaseOf(Finished(winnerNamed: false, secondsSince: 20)));
        Assert.False(BoothRoles.RoomMaySpeak(Finished(winnerNamed: false, secondsSince: 20)));

        var after = BoothRoles.For(Finished(winnerNamed: true, secondsSince: 5));
        Assert.Equal(BoothPhase.AfterFlag, after.Phase);
        Assert.Equal(RoomRole.FramingThenDownTheOrder, after.Room);
        Assert.Equal(HumanRole.AfterFlagCard, after.Human);
    }

    [Fact]
    public void Once_the_after_the_flag_has_passed_the_next_brief_is_read()
    {
        var later = BoothRoles.For(Finished(winnerNamed: true, secondsSince: 45));

        Assert.Equal(BoothPhase.BetweenRaces, later.Phase);
        Assert.Equal(HumanRole.NextBrief, later.Human);
    }

    [Fact]
    public void Call_up_speaks_to_the_room_only_when_the_human_asks()
    {
        var role = BoothRoles.For(BoothPhase.CallUp);

        Assert.Equal(RoomRole.OnlyWhenAsked, role.Room);
        Assert.Equal(HumanRole.BriefReminder, role.Human);
        Assert.False(BoothRoles.RoomMaySpeak(new(RaceState.Staging, FlagState.None, 0, null, null, false, false, TimeSpan.Zero)));
    }

    [Fact]
    public void Mid_race_room_lines_are_short_and_nudges_go_to_the_human()
    {
        var role = BoothRoles.For(BoothPhase.MidRace);

        Assert.Equal(RoomRole.GapsAndPace, role.Room);
        Assert.Equal(HumanRole.Nudges, role.Human);
        Assert.Equal(TimeSpan.FromSeconds(2.5), role.RoomLineLimit);
    }

    [Fact]
    public void Every_silent_phase_gives_the_room_no_time_at_all()
    {
        foreach (var phase in Enum.GetValues<BoothPhase>())
        {
            var role = BoothRoles.For(phase);
            if (role.Room == RoomRole.Silent)
            {
                Assert.Equal(TimeSpan.Zero, role.RoomLineLimit);
            }
            else
            {
                Assert.True(role.RoomLineLimit > TimeSpan.Zero, $"{phase} has room lines but no time for them");
            }
        }
    }
}
