using HeatCaller;

namespace HeatCaller.Tests;

/// <summary>
/// Step 7 of the co-announcer (2 Dec 2026, Asher: "proceed from step to
/// step"): phase 1's "done when", checked on whole replayed races. The brief
/// is there, cards are true when shown, HeatCaller is silent in the silent
/// parts, every driver is named, and no unchecked name goes to the room.
/// </summary>
public class BoothReplayTests
{
    private static readonly string[] Drivers = { "Jake", "Mia", "Tom", "Lily", "Sam", "Ava", "Noah", "Zoe" };

    private static string Name(string t) => t;

    /// <summary>
    /// A four-minute heat of eight, laps about twenty seconds, close enough
    /// that places change: each driver's pace wobbles lap to lap in a fixed
    /// pattern, so the race is the same every run.
    /// </summary>
    private static SessionRecord Heat(DateTime startedUtc, int seed = 0, int laps = 13) => new()
    {
        SessionType = RaceSessionType.Race,
        StartedAtUtc = startedUtc,
        TrackLayoutName = "Club layout",
        Results = Drivers.Select((t, i) => new SessionResultEntry
        {
            Position = i + 1,
            Transponder = t,
            LapTimesMs = Enumerable.Range(1, laps)
                .Select(lap => 19_000L + i * 120 + ((lap * 37 + i * 53 + seed * 11) % 700) - 350)
                .ToList(),
        }).Select(r => { r.FastLapMs = r.LapTimesMs.Min(); r.Laps = r.LapTimesMs.Count; return r; }).ToList(),
    };

    private static IReadOnlyList<SessionRecord> History()
    {
        var start = new DateTime(2026, 11, 1, 19, 0, 0, DateTimeKind.Utc);
        return Enumerable.Range(1, 4).Select(n => Heat(start.AddDays(-7 * n), seed: n)).ToList();
    }

    [Fact]
    public void A_replayed_race_meets_phase_ones_done_when()
    {
        var report = BoothReplay.Run(Heat(DateTime.UtcNow, seed: 9), History(), Name, _ => true);

        Assert.NotEmpty(report.Brief);
        Assert.Empty(report.NotNamed);
        Assert.Empty(report.SaidInSilence);
        Assert.Empty(report.UncheckedNamesSaid);
        Assert.Empty(report.UntrueCards);
        Assert.NotEmpty(report.RoomLines);
        Assert.True(report.Passed);
    }

    [Fact]
    public void HeatCaller_says_nothing_from_the_last_minute_until_the_winner_is_named()
    {
        var report = BoothReplay.Run(Heat(DateTime.UtcNow, seed: 3), History(), Name, _ => true);

        var quiet = report.Moments.Where(m => m.Phase is BoothPhase.Closing or BoothPhase.Finish or BoothPhase.Start).ToList();

        Assert.NotEmpty(quiet);
        Assert.All(quiet, m => Assert.Null(m.RoomLine));
        Assert.All(quiet, m => Assert.Null(m.Card));
    }

    [Fact]
    public void After_the_flag_HeatCaller_frames_the_result_from_the_card()
    {
        var report = BoothReplay.Run(Heat(DateTime.UtcNow, seed: 5), History(), Name, _ => true);

        Assert.NotEmpty(report.AfterTheFlag);
        Assert.Contains(report.AfterTheFlag[0].Long, report.RoomLines);
        Assert.All(report.Moments.Where(m => m.RoomLine == report.AfterTheFlag[0].Long), m => Assert.Equal(BoothPhase.AfterFlag, m.Phase));
    }

    [Fact]
    public void A_name_nobody_checked_never_goes_to_the_room()
    {
        var report = BoothReplay.Run(Heat(DateTime.UtcNow, seed: 9), History(), Name, t => t != "Mia");

        Assert.Empty(report.UncheckedNamesSaid);
        Assert.DoesNotContain(report.RoomLines, l => BoothLive.Says(l, "Mia"));
    }

    [Fact]
    public void With_the_switch_off_nothing_goes_to_the_room()
    {
        var report = BoothReplay.Run(Heat(DateTime.UtcNow, seed: 9), History(), Name, _ => true,
            BoothReplayOptions.Default with { RoomSwitchOn = false });

        Assert.Empty(report.RoomLines);
    }

    [Fact]
    public void The_harness_catches_a_driver_left_unnamed()
    {
        // Nobody says the names on the cards and HeatCaller says nothing: the
        // check has to find the drivers nobody named, or it proves nothing.
        var report = BoothReplay.Run(Heat(DateTime.UtcNow, seed: 9), History(), Name, _ => true,
            BoothReplayOptions.Default with { RoomSwitchOn = false, HumanSaysNameCards = false });

        Assert.Equal(Drivers.Length, report.NotNamed.Count);
        Assert.False(report.Passed);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(7)]
    public void Every_card_shown_was_true_when_it_was_up(int seed)
    {
        var report = BoothReplay.Run(Heat(DateTime.UtcNow, seed), History(), Name, _ => true);

        Assert.Empty(report.UntrueCards);
    }

    [Fact]
    public void The_after_the_flag_card_is_for_the_race_just_run_not_the_one_saved_before_it()
    {
        // WHY (lookback): between the flag and the save, the newest saved race
        // was the heat before, and the card gave its winner as this one's.
        var start = new DateTime(2026, 12, 2, 20, 0, 0, DateTimeKind.Utc);
        var before = Heat(start.AddMinutes(-10), seed: 1);
        var thisOne = Heat(start.AddSeconds(3), seed: 2);

        Assert.Null(BoothStories.TheRaceJustRun(new[] { before }, start));
        Assert.Same(thisOne, BoothStories.TheRaceJustRun(new[] { thisOne, before }, start));
        Assert.Null(BoothStories.TheRaceJustRun(new[] { thisOne }, raceStartUtc: null));
    }

    [Fact]
    public void The_settling_laps_get_one_stat_in_all()
    {
        // WHY: the first replay said two, at 0:19 and 0:39.
        var report = BoothReplay.Run(Heat(DateTime.UtcNow, seed: 9), History(), Name, _ => true);

        Assert.True(report.Moments.Count(m => m.Phase == BoothPhase.Settling && m.RoomLine is not null) <= 1);
    }

    [Theory]
    [InlineData(18_820L, "an eighteen point eight two")]
    [InlineData(11_500L, "an eleven point five oh")]
    [InlineData(6_102L, "a six point one oh")]
    public void A_lap_time_gets_the_right_article(long ms, string said)
    {
        // WHY: the first replay said "a eighteen point eight two".
        Assert.Equal(said, StatWords.ALapTime(ms));
    }

    [Fact]
    public void No_room_line_carries_two_numbers_or_runs_past_its_time()
    {
        var report = BoothReplay.Run(Heat(DateTime.UtcNow, seed: 9), History(), Name, _ => true);

        foreach (var moment in report.Moments.Where(m => m.RoomLine is not null))
        {
            Assert.True(StatWords.OneNumber(moment.RoomLine), moment.RoomLine);
            Assert.True(StatWords.Fits(moment.RoomLine, BoothRoles.For(moment.Phase).RoomLineLimit), moment.RoomLine);
        }
    }

    // Phase 2 step 3 (2 Dec 2026, Asher: "Start the next phase and move from
    // phase to phase without seeking approval"): the replay with a human at
    // the mic. A scripted track of when they talk, and the time a line takes
    // from being decided to reaching the speakers.

    /// <summary>The human talks for 8 s in every 20 s through the race.</summary>
    private static IReadOnlyList<(TimeSpan From, TimeSpan To)> Talkative() =>
        Enumerable.Range(0, 30).Select(n => (TimeSpan.FromSeconds(n * 20 + 5), TimeSpan.FromSeconds(n * 20 + 13))).ToList();

    [Fact]
    public void With_a_human_talking_no_line_starts_over_them()
    {
        var options = BoothReplayOptions.Default with { HumanTalks = Talkative(), PlaybackDelay = TimeSpan.FromSeconds(0.8) };
        var report = BoothReplay.Run(Heat(DateTime.UtcNow, seed: 9), History(), Name, _ => true, options);

        Assert.Empty(report.SaidOverHuman!);
        Assert.True(report.Passed);
        foreach (var moment in report.Moments.Where(m => m.RoomLine is not null))
        {
            Assert.False(options.HumanTalkingAt(moment.At), $"{moment.At}: {moment.RoomLine}");
        }
    }

    [Fact]
    public void A_line_the_human_talks_through_is_dropped_not_said_late()
    {
        // The human starts talking just after every line is decided, and
        // talks longer than a line may wait.
        var silent = BoothReplay.Run(Heat(DateTime.UtcNow, seed: 9), History(), Name, _ => true);
        var first = silent.Moments.First(m => m.RoomLine is not null).At;
        var talks = new[] { (first + TimeSpan.FromSeconds(0.3), first + TimeSpan.FromSeconds(30)) };

        var options = BoothReplayOptions.Default with { HumanTalks = talks, PlaybackDelay = TimeSpan.FromSeconds(1) };
        var report = BoothReplay.Run(Heat(DateTime.UtcNow, seed: 9), History(), Name, _ => true, options);

        Assert.Contains(report.DroppedForHuman!, d => d.StartsWith($"{first:mm\\:ss}", StringComparison.Ordinal));
        Assert.DoesNotContain(report.Moments, m => m.At == first && m.RoomLine is not null);
        Assert.Empty(report.SaidOverHuman!);
    }

    [Fact]
    public void The_replay_track_says_when_the_human_talks()
    {
        var options = BoothReplayOptions.Default with { HumanTalks = new[] { (TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)), (TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(12)) } };

        Assert.False(options.HumanTalkingAt(TimeSpan.FromSeconds(4)));
        Assert.True(options.HumanTalkingAt(TimeSpan.FromSeconds(5)));
        Assert.False(options.HumanTalkingAt(TimeSpan.FromSeconds(12)));
        Assert.Equal(TimeSpan.FromSeconds(12), options.FirstQuietFrom(TimeSpan.FromSeconds(6)));
        Assert.Equal(TimeSpan.FromSeconds(3), options.FirstQuietFrom(TimeSpan.FromSeconds(3)));
        Assert.Null(options.HumanQuietSince(TimeSpan.FromSeconds(9)));
        Assert.Equal(TimeSpan.FromSeconds(12), options.HumanQuietSince(TimeSpan.FromSeconds(20)));
    }
}
