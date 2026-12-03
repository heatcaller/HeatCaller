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
    public void A_room_line_is_dropped_once_someone_sets_a_quicker_fastest_lap()
    {
        // WHY (lookback review): "Fastest lap so far, Mia" could be heard after Jake went quicker.
        Assert.NotNull(Heard(Picked with { FastestLaps = Picked.FastestLaps + 1, AtMs = Picked.AtMs + 1_000 }));
    }

    [Fact]
    public void No_race_line_starts_so_late_it_runs_into_the_last_minute()
    {
        var role = BoothRoles.For(BoothPhase.MidRace);
        var now = new DateTime(2026, 12, 2, 20, 0, 0, DateTimeKind.Utc);
        bool May(TimeSpan left) => BoothRoomLines.MaySpeak(true, role, false, now.AddSeconds(-10), null, now, left);

        Assert.True(May(TimeSpan.FromSeconds(90)));
        Assert.False(May(BoothRoles.ClosingTime + BoothRoomLines.SayWithin));
        Assert.False(May(TimeSpan.FromSeconds(62)));
    }

    [Theory]
    [InlineData(RaceState.Racing, true)]
    [InlineData(RaceState.Finished, false)]
    [InlineData(RaceState.Idle, false)]
    [InlineData(RaceState.Staging, false)]
    public void A_correction_is_only_made_while_the_race_it_corrects_is_running(RaceState state, bool may)
    {
        // WHY (lookback review): after the flag, Correction "corrected" a
        // mid-race gap that was right with the finishing gap.
        Assert.Equal(may, BoothCorrections.MayCorrectIn(state));
    }

    // ---- Names ------------------------------------------------------------------

    [Fact]
    public void A_line_that_says_only_first_names_still_needs_those_names_checked()
    {
        // WHY (lookback review): the check looked for "Mia Thompson" in "Mia
        // and Jake, four tenths apart." and found nothing to stop.
        var drivers = new[] { ("t1", "Mia Thompson"), ("t2", "Jake Lee") };

        var notChecked = BoothCard.NamesNotChecked("Mia and Jake, four tenths apart.", drivers, t => t == "t2");

        Assert.Equal(new[] { "Mia Thompson" }, notChecked);
    }

    [Fact]
    public void HeatCaller_says_the_Announcer_name_not_the_spelling_on_the_board()
    {
        // WHY (lookback review): "Zhock" was marked heard right, and HeatCaller said "Jacques".
        var drivers = new[] { ("Jacques Lefevre", "Zhock Luh-fev"), ("Mia Thompson", ""), ("Jake Lee", "") };

        Assert.Equal("Zhock Luh-fev leads Mia Thompson by four tenths.",
            BoothRoomLines.AsSpoken("Jacques Lefevre leads Mia Thompson by four tenths.", drivers));
        Assert.Equal("Zhock and Mia, four tenths apart.",
            BoothRoomLines.AsSpoken("Jacques and Mia, four tenths apart.", drivers));
    }

    [Fact]
    public void A_first_name_two_drivers_share_is_left_as_it_is()
    {
        var drivers = new[] { ("Sam Hart", "Sahm Hart"), ("Sam Cole", "") };

        Assert.Equal("Sam and Mia, four tenths apart.", BoothRoomLines.AsSpoken("Sam and Mia, four tenths apart.", drivers));
        Assert.Equal("Sahm Hart wins it.", BoothRoomLines.AsSpoken("Sam Hart wins it.", drivers));
    }

    [Fact]
    public void A_name_inside_another_word_is_never_changed()
    {
        var drivers = new[] { ("Al Ray", "Alan Ray") };

        Assert.Equal("Ally's lap was quick.", BoothRoomLines.AsSpoken("Ally's lap was quick.", drivers));
        Assert.Equal("Alan's lap was quick.", BoothRoomLines.AsSpoken("Al's lap was quick.", drivers));
    }

    [Fact]
    public void After_the_flag_with_no_saved_race_the_room_lines_have_nothing_to_read()
    {
        // WHY (lookback review): the brief stayed in the lines the room lines
        // read, so after a demo heat (never saved) HeatCaller could read the
        // pre-race brief to the room.
        var history = new List<SessionRecord>
        {
            Raced(DateTime.UtcNow.AddDays(-1), "Club", ("Jake", 9_000), ("Mia", 9_100)),
            Raced(DateTime.UtcNow.AddDays(-2), "Club", ("Jake", 9_000), ("Mia", 9_100)),
        };

        var (brief, after) = StaThread.Run(() =>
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
                SayToRoom = _ => true,
            };

            announcer.RefreshBooth();
            var briefCount = announcer.BoothLinesNow.Count;
            announcer.AfterTheFlagCard();
            return (briefCount, announcer.BoothLinesNow.Count);
        }, TimeSpan.FromMinutes(2), () => "After the flag, no saved race");

        Assert.True(brief > 0);
        Assert.Equal(0, after);
    }

    // ---- Personal bests after the flag -----------------------------------------

    private static SessionRecord Raced(DateTime startedUtc, string layout, params (string T, long Ms)[] order) => new()
    {
        SessionType = RaceSessionType.Race,
        StartedAtUtc = startedUtc,
        TrackLayoutName = layout,
        Results = order.Select((r, i) => new SessionResultEntry { Position = i + 1, Transponder = r.T, DriverName = r.T, FastLapMs = r.Ms, Laps = 10 }).ToList(),
    };

    private static readonly DateTime Tonight = new(2026, 12, 2, 20, 0, 0, DateTimeKind.Utc);

    private static IReadOnlyList<BoothLine> AfterTheFlag(SessionRecord race, IEnumerable<SessionRecord> before, Func<string, string, DateTime?>? cutoff = null) =>
        BoothStories.AfterTheFlag(race, before.Append(race).ToList(), t => t, _ => 0, _ => true, utc => utc.AddHours(-6).Date, cutoff);

    private static SessionRecord ThisRace(string layout) =>
        Raced(Tonight, layout, ("A", 9_000), ("B", 9_100), ("C", 9_200), ("E", 9_800));

    [Fact]
    public void A_lap_on_another_layout_is_not_the_best_to_beat()
    {
        // WHY (lookback review): E's 10.0 on the old layout made a 9.8 on the new one "a personal best".
        var oldLayout = Raced(Tonight.AddDays(-7), "Old layout", ("A", 9_000), ("B", 9_000), ("C", 9_000), ("E", 10_000));

        Assert.DoesNotContain(AfterTheFlag(ThisRace("New layout"), new[] { oldLayout }), l => l.Shape == "after.pb");
        Assert.Contains(AfterTheFlag(ThisRace("Old layout"), new[] { oldLayout }), l => l.Transponder == "E" && l.Shape == "after.pb");
    }

    [Fact]
    public void A_best_the_club_reset_is_not_the_best_to_beat()
    {
        var lastWeek = Raced(Tonight.AddDays(-7), "Club", ("A", 9_000), ("B", 9_000), ("C", 9_000), ("E", 9_500));
        var yesterday = Raced(Tonight.AddDays(-1), "Club", ("A", 9_000), ("B", 9_000), ("C", 9_000), ("E", 9_700));

        // Without the reset, 9.8 is no best (9.5 last week). With E's best reset
        // two days ago, the bar is yesterday's 9.7 - still not beaten.
        Assert.DoesNotContain(AfterTheFlag(ThisRace("Club"), new[] { lastWeek, yesterday }), l => l.Shape == "after.pb");

        var faster = Raced(Tonight, "Club", ("A", 9_000), ("B", 9_100), ("C", 9_200), ("E", 9_600));
        DateTime? Reset(string driver, string layout) => driver == "E" ? Tonight.AddDays(-2) : null;

        Assert.DoesNotContain(AfterTheFlag(faster, new[] { lastWeek, yesterday }), l => l.Shape == "after.pb");
        Assert.Contains(AfterTheFlag(faster, new[] { lastWeek, yesterday }, Reset), l => l.Transponder == "E" && l.Shape == "after.pb");
    }
}
