using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// The Announcer screen's clock says what is left of the race (6 Dec 2026,
/// Asher on an announcer's review: "add that all in and make the changes").
/// </summary>
public class NowClockTests
{
    private static NowClockWords Words(RaceState state, int? laps = null, TimeSpan? time = null, int leaderLaps = 0, TimeSpan elapsed = default, bool warmingUp = false, TimeSpan warmUpLeft = default) =>
        NowClock.Words(state, warmingUp, warmUpLeft, laps, time, leaderLaps, elapsed);

    [Fact]
    public void A_timed_race_says_the_time_left_big_and_the_time_gone_small()
    {
        var words = Words(RaceState.Racing, time: TimeSpan.FromMinutes(5), elapsed: TimeSpan.FromSeconds(132));

        Assert.Equal(new NowClockWords("2:48 left", "02:12 elapsed"), words);
    }

    [Fact]
    public void A_timed_race_past_its_time_says_none_left_never_less()
    {
        Assert.Equal("0:00 left", Words(RaceState.Racing, time: TimeSpan.FromMinutes(5), elapsed: TimeSpan.FromSeconds(312)).Big);
    }

    [Fact]
    public void A_race_to_a_lap_count_says_the_lap_the_leader_is_on_never_past_the_last()
    {
        Assert.Equal("Lap 14 of 20", Words(RaceState.Racing, laps: 20, leaderLaps: 13, elapsed: TimeSpan.FromMinutes(3)).Big);
        Assert.Equal("Lap 1 of 20", Words(RaceState.Racing, laps: 20, leaderLaps: 0).Big);
        Assert.Equal("Lap 20 of 20", Words(RaceState.Racing, laps: 20, leaderLaps: 20).Big);
        Assert.Equal("03:00 elapsed", Words(RaceState.Racing, laps: 20, leaderLaps: 13, elapsed: TimeSpan.FromMinutes(3)).Small);
    }

    [Fact]
    public void With_both_limits_set_it_says_whichever_will_end_the_race_as_the_time_left_calls_do()
    {
        // The lap count will end it first: the lap.
        Assert.Equal("Lap 5 of 10", NowClock.Words(RaceState.Racing, false, default, 10, TimeSpan.FromMinutes(5), 4, TimeSpan.FromMinutes(2), clockEndsIt: false).Big);

        // The clock will: the time left.
        Assert.Equal("3:00 left", NowClock.Words(RaceState.Racing, false, default, 10, TimeSpan.FromMinutes(5), 4, TimeSpan.FromMinutes(2), clockEndsIt: true).Big);

        // Before the green, the lap count, as Race Control's countdown line.
        Assert.Equal("10 laps", NowClock.Words(RaceState.Staging, false, default, 10, TimeSpan.FromMinutes(5), 0, default, clockEndsIt: true).Big);
    }

    [Theory]
    [InlineData(RaceState.Idle)]
    [InlineData(RaceState.Staging)]
    [InlineData(RaceState.Countdown)]
    public void Before_the_green_it_says_how_long_the_race_will_be(RaceState state)
    {
        Assert.Equal(new NowClockWords("5:00 race", ""), Words(state, time: TimeSpan.FromMinutes(5)));
        Assert.Equal(new NowClockWords("20 laps", ""), Words(state, laps: 20));
        Assert.Equal(new NowClockWords("1 lap", ""), Words(state, laps: 1));
        Assert.Equal(new NowClockWords("00:00", ""), Words(state));
    }

    [Fact]
    public void Practice_and_open_sessions_with_no_end_show_the_time_gone_as_always()
    {
        Assert.Equal(new NowClockWords("12:05", ""), Words(RaceState.Racing, elapsed: TimeSpan.FromSeconds(725)));
        Assert.Equal("125:00", Words(RaceState.Racing, elapsed: TimeSpan.FromMinutes(125)).Big);
    }

    [Fact]
    public void Practice_with_a_time_set_for_the_ring_shows_the_time_gone_as_the_time_left_calls_ignore_it()
    {
        Assert.Equal(new NowClockWords("03:10", ""), NowClock.Words(RaceState.Racing, false, default, null, TimeSpan.FromMinutes(10), 4, TimeSpan.FromSeconds(190), practice: true));
    }

    [Fact]
    public void Finished_shows_the_race_time_and_a_warm_up_counts_down()
    {
        Assert.Equal(new NowClockWords("05:12", ""), Words(RaceState.Finished, time: TimeSpan.FromMinutes(5), elapsed: TimeSpan.FromSeconds(312)));
        Assert.Equal(new NowClockWords("1:30 left", ""), Words(RaceState.Idle, laps: 20, warmingUp: true, warmUpLeft: TimeSpan.FromSeconds(90)));
    }

    [Fact]
    public void A_two_hour_race_is_not_wrapped_at_the_hour()
    {
        Assert.Equal("119:00 left", Words(RaceState.Racing, time: TimeSpan.FromHours(2), elapsed: TimeSpan.FromMinutes(1)).Big);
        Assert.Equal("120:00 race", Words(RaceState.Idle, time: TimeSpan.FromHours(2)).Big);
    }

    [Fact]
    public void The_widest_wordings_are_at_least_as_long_as_anything_it_says()
    {
        // The strip doesn't hop: SteadyLabel is as wide as its widest wording.
        // Monospace (the clock's Consolas), so length is width.
        var said = new[]
        {
            Words(RaceState.Racing, laps: 999, leaderLaps: 500).Big,
            Words(RaceState.Racing, time: TimeSpan.FromMinutes(100)).Big,
            Words(RaceState.Idle, laps: 999).Big,
            Words(RaceState.Idle, time: TimeSpan.FromMinutes(100)).Big,
            Words(RaceState.Racing, elapsed: TimeSpan.FromMinutes(100)).Big,
        };

        var widest = NowClock.BigWordings.Max(w => w.Length);
        Assert.All(said, s => Assert.True(s.Length <= widest, s));
        Assert.True(Words(RaceState.Racing, time: TimeSpan.FromMinutes(200), elapsed: TimeSpan.FromMinutes(100)).Small.Length <= NowClock.SmallWordings.Max(w => w.Length));
    }
}

public class NowClockOnTheAnnouncerScreenTests
{
    [Fact]
    public void The_announcer_screen_shows_the_race_length_before_the_green()
    {
        var clock = StaThread.Run(() =>
        {
            var session = new RaceControlSession { LapLimit = 20 };
            var profiles = ProfileStore.Load();
            using var host = new Form { ClientSize = new Size(1200, 900), ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000) };
            var page = new AnnouncerControl(
                new RaceTiming(session),
                profiles,
                SessionHistoryStore.FromSessions(new List<SessionRecord>()),
                DayScheduleStore.Load(),
                new AnnouncementService(profiles, VoiceSettingsStore.Load(), SoundEffectsStore.Load()),
                commentary: null,
                settings: new AppSettings(),
                undo: new UndoService())
            {
                Dock = DockStyle.Fill,
            };
            host.Controls.Add(page);
            host.Show();
            page.RefreshAll();
            var words = page.ClockNow;
            host.Hide();
            return words;
        }, TimeSpan.FromMinutes(2), () => "the announcer clock");

        Assert.Equal(new NowClockWords("20 laps", ""), clock);
    }
}
