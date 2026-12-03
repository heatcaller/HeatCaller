using HeatCaller;

namespace HeatCaller.Tests;

/// <summary>
/// Step 5 of the co-announcer (2 Dec 2026, Asher: "proceed from step to
/// step"): HeatCaller's own lines to the room, off by default, never in the
/// human's parts of the race, never over the announcer.
/// </summary>
public class BoothRoomLinesTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 20, 0, 0, DateTimeKind.Utc);

    private static readonly BoothRole MidRace = BoothRoles.For(BoothPhase.MidRace);

    private static readonly IReadOnlySet<string> Nothing = new HashSet<string>();

    private static string Name(string t) => t;

    [Fact]
    public void The_co_announcer_is_called_HeatCaller()
    {
        Assert.Equal("HeatCaller", BoothRoomLines.Name);
        Assert.Equal("HeatCaller here. Mia and Jake, four tenths apart.", BoothRoomLines.Introduce("Mia and Jake, four tenths apart.", introducedTonight: false));
        Assert.Equal("Mia leads.", BoothRoomLines.Introduce("Mia leads.", introducedTonight: true));
    }

    [Fact]
    public void Nothing_is_said_to_the_room_with_the_switch_off()
    {
        Assert.False(BoothRoomLines.MaySpeak(false, MidRace, false, Now.AddSeconds(-10), null, Now));
        Assert.True(BoothRoomLines.MaySpeak(true, MidRace, false, Now.AddSeconds(-10), null, Now));
    }

    [Fact]
    public void The_switch_starts_off()
    {
        Assert.False(new AppSettings().CoAnnouncerTalksToRoom);
    }

    [Theory]
    [InlineData(BoothPhase.Start)]
    [InlineData(BoothPhase.Closing)]
    [InlineData(BoothPhase.Finish)]
    [InlineData(BoothPhase.CallUp)]
    public void Nothing_is_said_to_the_room_in_the_humans_parts_of_the_race(BoothPhase phase)
    {
        Assert.False(BoothRoomLines.MaySpeak(true, BoothRoles.For(phase), false, Now.AddSeconds(-10), null, Now));
    }

    [Fact]
    public void Nothing_is_said_over_the_announcer_or_a_segment_or_too_soon_after_the_last()
    {
        Assert.False(BoothRoomLines.MaySpeak(true, MidRace, false, null, null, Now));
        Assert.False(BoothRoomLines.MaySpeak(true, MidRace, false, Now.AddSeconds(-2), null, Now));
        Assert.False(BoothRoomLines.MaySpeak(true, MidRace, true, Now.AddSeconds(-10), null, Now));
        Assert.False(BoothRoomLines.MaySpeak(true, MidRace, false, Now.AddSeconds(-10), Now.AddSeconds(-15), Now));
        Assert.True(BoothRoomLines.MaySpeak(true, MidRace, false, Now.AddSeconds(-10), Now.AddSeconds(-25), Now));
    }

    [Fact]
    public void A_pause_mid_race_gets_the_closest_fight_on_the_same_lap()
    {
        var order = new[]
        {
            new BoothCar("Mia", 1, null),
            new BoothCar("Jake", 2, 1500),
            new BoothCar("Tom", 3, 400),
        };

        var line = BoothRoomLines.InThePause(MidRace, order, Name, null, Nothing);

        Assert.Equal("Jake and Tom, four tenths apart.", line!.Value.Line);
    }

    [Fact]
    public void A_line_said_this_race_is_not_said_again()
    {
        var order = new[] { new BoothCar("Mia", 1, null), new BoothCar("Jake", 2, 400) };
        var said = new HashSet<string> { "room.fight:Mia:Jake" };

        Assert.Null(BoothRoomLines.InThePause(BoothRoles.For(BoothPhase.Settling), order, Name, null, said));
    }

    [Fact]
    public void With_no_fight_mid_race_it_is_the_fastest_lap_and_in_the_settling_laps_nothing()
    {
        var order = new[] { new BoothCar("Mia", 1, null), new BoothCar("Jake", 2, 3000) };

        var mid = BoothRoomLines.InThePause(MidRace, order, Name, ("Mia", 6102), Nothing);
        var settling = BoothRoomLines.InThePause(BoothRoles.For(BoothPhase.Settling), order, Name, ("Mia", 6102), Nothing);

        Assert.Equal("Fastest lap so far, Mia, a six point one oh.", mid!.Value.Line);
        Assert.Null(settling);
    }

    [Fact]
    public void After_the_flag_it_frames_the_winner_then_the_moment_down_the_order_once_each()
    {
        var card = new[]
        {
            new BoothLine("Mia", "Mia", "first win", "That's the first win for Mia.", "after.first-win"),
            new BoothLine("Tom", "Tom", "PB, by a tenth", "A personal best for Tom, by a tenth.", "after.pb"),
        };
        var role = BoothRoles.For(BoothPhase.AfterFlag);
        var said = new HashSet<string>();

        var first = BoothRoomLines.AfterTheFlag(card, said, role)!.Value;
        said.Add(first.Key);
        var second = BoothRoomLines.AfterTheFlag(card, said, role)!.Value;
        said.Add(second.Key);

        Assert.Equal("That's the first win for Mia.", first.Line);
        Assert.Equal("A personal best for Tom, by a tenth.", second.Line);
        Assert.Null(BoothRoomLines.AfterTheFlag(card, said, role));
    }

    [Fact]
    public void A_line_with_two_numbers_or_too_long_for_the_part_of_the_race_is_not_said()
    {
        var card = new[]
        {
            new BoothLine("Mia", "Mia", "x", "Mia won by four tenths in her third race of twelve tonight at the club.", "after.x"),
        };

        Assert.Null(BoothRoomLines.AfterTheFlag(card, Nothing, BoothRoles.For(BoothPhase.AfterFlag)));
    }

    [Fact]
    public void Say_it_introduces_HeatCaller_once_a_night_and_says_nothing_on_its_own_between_races()
    {
        var history = new List<SessionRecord>
        {
            Race(DateTime.UtcNow.AddDays(-1), "Jake", "Mia"),
            Race(DateTime.UtcNow.AddDays(-2), "Jake", "Mia"),
            Race(DateTime.UtcNow.AddDays(-3), "Jake", "Mia"),
        };
        var said = new List<string>();

        var (ticked, before, lines) = StaThread.Run(() =>
        {
            var profiles = ProfileStore.Load();
            using var announcer = new AnnouncerControl(
                new RaceTiming(new RaceControlSession()),
                profiles,
                SessionHistoryStore.FromSessions(history),
                DayScheduleStore.Load(),
                new AnnouncementService(profiles, VoiceSettingsStore.Load(), SoundEffectsStore.Load()),
                commentary: null,
                settings: new AppSettings { CoAnnouncerTalksToRoom = true },
                undo: new UndoService())
            {
                NextRaces = () => new[] { new UpcomingRace("Heat 4", new[] { "Jake", "Mia" }, OnTrack: false) },
                SayToRoom = line => { said.Add(line); return true; },
            };

            // Between races, with the switch on: HeatCaller says nothing of its own.
            announcer.RefreshBooth();
            announcer.RefreshBooth();
            var count = said.Count;

            announcer.SayBoothCard();
            announcer.SayBoothCard();
            return (announcer.BoothTalksToRoomTicked, count, said.ToList());
        }, TimeSpan.FromMinutes(2), () => "Say It as HeatCaller");

        Assert.True(ticked);
        Assert.Equal(0, before);
        Assert.Equal(
            new[] { "HeatCaller here. Jake has won three of their last three races.", "Mia has never finished ahead of Jake, in three races together." },
            lines);
    }

    private static SessionRecord Race(DateTime startedUtc, params string[] finishOrder) => new()
    {
        SessionType = RaceSessionType.Race,
        StartedAtUtc = startedUtc,
        Results = finishOrder.Select((t, i) => new SessionResultEntry { Position = i + 1, Transponder = t }).ToList(),
    };
}
