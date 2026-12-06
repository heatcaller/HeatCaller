namespace HeatCaller;

/// <summary>The Announcer screen's clock: the big line, and the small one beside it.</summary>
internal readonly record struct NowClockWords(string Big, string Small);

/// <summary>
/// What the Announcer screen's clock says: what is LEFT of the race, in big
/// letters, by whichever way the race is set to end, with the time gone
/// beside it, smaller.
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher, on an announcer's review of the iPad Announcer
/// plan: "add that all in and make the changes"): the clock showed the time
/// gone, but an announcer paces the race by what is left - "two minutes to
/// go", "six laps left". The clock made them do the sum.
///
/// A race run to a lap count says the lap the real leader is on; one run to a
/// time says the time left. With both, it says whichever will end the race:
/// the time-left calls' rule (AnnouncerControl.ClockEndsTheRace, from
/// RaceHorizon.ClockEndsIt), so the clock and the voice never disagree.
/// Before the green, with both, the lap count, as Race Control's countdown
/// line counts laps first (RaceControlSession.GetCountdownText). Practice and open sessions with neither
/// show the time gone, as the clock always did.
/// </remarks>
internal static class NowClock
{
    /// <summary>Every line the big clock can say at its widest, so it never changes width (SteadyLabel).</summary>
    public static readonly string[] BigWordings = { "00:00", "000:00", "100:00 left", "Lap 999 of 999", "999 laps", "100:00 race" };

    /// <summary>Every line the small one can say at its widest.</summary>
    public static readonly string[] SmallWordings = { "100:00 elapsed", "000:00 elapsed" };

    /// <param name="state">The race's state.</param>
    /// <param name="warmingUp">A warm-up on: its own time left.</param>
    /// <param name="warmUpLeft">The warm-up's time left.</param>
    /// <param name="lapLimit">The race's lap count, if it is run to one.</param>
    /// <param name="timeLimit">The race's length, if it is run to a time.</param>
    /// <param name="leaderLaps">Laps the real leader has done (RaceLeader).</param>
    /// <param name="elapsed">The race's time gone.</param>
    /// <param name="practice">Practice: it sets a time limit only to drive Race Control's ring, as the time-left calls know (TimeLeftCalls.Next), so it shows the time gone.</param>
    /// <param name="clockEndsIt">With both limits set: whether the clock will end the race before the lap count (ClockEndsTheRace).</param>
    public static NowClockWords Words(RaceState state, bool warmingUp, TimeSpan warmUpLeft, int? lapLimit, TimeSpan? timeLimit, int leaderLaps, TimeSpan elapsed, bool clockEndsIt = false, bool practice = false)
    {
        // The warm-up counts down, as Race Control's clock does; the state
        // beside it already says WARM-UP.
        if (warmingUp)
        {
            return new($"{Minutes(warmUpLeft)} left", string.Empty);
        }

        if (practice)
        {
            return new(Elapsed(elapsed), string.Empty);
        }

        var laps = lapLimit is > 0 ? lapLimit : null;
        var time = timeLimit is { TotalMilliseconds: > 0 } ? timeLimit : null;

        switch (state)
        {
            // Before the green: how long the race will be.
            case RaceState.Idle or RaceState.Staging or RaceState.Countdown:
                return laps is { } count ? new(count == 1 ? "1 lap" : $"{count} laps", string.Empty)
                    : time is { } length ? new($"{Minutes(length)} race", string.Empty)
                    : new(Elapsed(elapsed), string.Empty);

            case RaceState.Racing:
                var gone = $"{Elapsed(elapsed)} elapsed";

                if (laps is { } limit && !(time is not null && clockEndsIt))
                {
                    // The lap the leader is on, never past the last.
                    var on = Math.Clamp(leaderLaps + 1, 1, limit);
                    return new($"Lap {on} of {limit}", gone);
                }

                if (time is { } limitTime)
                {
                    var left = limitTime - elapsed;
                    return new($"{Minutes(left < TimeSpan.Zero ? TimeSpan.Zero : left)} left", gone);
                }

                return new(Elapsed(elapsed), string.Empty);

            // Finished: the race's time, as the clock always showed. The
            // state beside it says FINISHED.
            default:
                return new(Elapsed(elapsed), string.Empty);
        }
    }

    /// <summary>"2:48": minutes from the total (never wrapped at the hour), seconds two digits.</summary>
    private static string Minutes(TimeSpan span) => $"{(int)span.TotalMinutes}:{span.Seconds:00}";

    /// <summary>The time gone as the clock always wrote it: "05:12".</summary>
    private static string Elapsed(TimeSpan span) => $"{(int)span.TotalMinutes:00}:{span.Seconds:00}";
}
