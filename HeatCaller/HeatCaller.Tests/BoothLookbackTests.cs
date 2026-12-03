using HeatCaller;

namespace HeatCaller.Tests;

/// <summary>
/// The lookback on co-announcer phase 1 (2 Dec 2026, Asher: "when done
/// perform a lookback for what was missed and loose ends").
/// </summary>
public class BoothLookbackTests
{
    private static readonly RaceFactsStamp Picked = new(Race: 7, FastestLaps: 3, LeadChanges: 2, LeaderLaps: 5, AtMs: 100_000);

    private static string? Heard(RaceFactsStamp now) =>
        AnnouncementService.WhyNoLongerTrue(BoothRoomLines.Stamp(Picked), now);

    [Fact]
    public void A_room_line_heard_straight_away_still_goes_out()
    {
        Assert.Null(Heard(Picked with { AtMs = Picked.AtMs + 2_000 }));
    }

    [Fact]
    public void A_room_line_held_up_past_its_moment_is_dropped_not_said_late()
    {
        // WHY: a gap line queued behind a long call was heard whenever it
        // came off the queue, a lap later or in the last minute.
        Assert.NotNull(Heard(Picked with { AtMs = Picked.AtMs + (long)BoothRoomLines.SayWithin.TotalMilliseconds + 1 }));
    }

    [Fact]
    public void A_room_line_is_dropped_once_the_leader_starts_another_lap()
    {
        Assert.NotNull(Heard(Picked with { LeaderLaps = Picked.LeaderLaps + 1, AtMs = Picked.AtMs + 1_000 }));
    }

    [Fact]
    public void A_room_line_is_dropped_when_the_lead_changes()
    {
        Assert.NotNull(Heard(Picked with { LeadChanges = Picked.LeadChanges + 1, AtMs = Picked.AtMs + 1_000 }));
    }

    [Fact]
    public void A_room_line_is_dropped_when_the_race_is_reset_or_a_new_one_starts()
    {
        Assert.NotNull(Heard(Picked with { Race = Picked.Race + 1, AtMs = Picked.AtMs + 1_000 }));
    }

    [Theory]
    [InlineData(RaceState.Idle, true)]
    [InlineData(RaceState.Staging, true)]
    [InlineData(RaceState.Racing, true)]
    [InlineData(RaceState.Finished, true)]
    [InlineData(RaceState.Countdown, false)]
    public void Quiet_never_cuts_the_countdown_the_drivers_start_on(RaceState state, bool cuts)
    {
        // WHY: Quiet used Reset's full stop, ticks and all.
        Assert.Equal(cuts, BoothHands.MayCutTheSpeakers(state));
    }

    [Fact]
    public void Quiet_in_the_countdown_still_keeps_HeatCaller_quiet_afterwards()
    {
        var hands = new BoothHands();

        Assert.Equal(HandsCut.Everything, hands.PressQuiet());
        Assert.False(hands.RoomLinesAllowed);
        Assert.False(hands.SayItAllowed);
    }

    [Fact]
    public void Another_cars_quicker_lap_does_not_drop_a_gap_line()
    {
        Assert.Null(Heard(Picked with { FastestLaps = Picked.FastestLaps + 1, AtMs = Picked.AtMs + 1_000 }));
    }
}
