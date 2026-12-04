namespace HeatCaller;

/// <summary>
/// Where a race is, from the booth's side: who talks in each part of it.
/// The rows of the co-announcer plan's run of show (plans/co-announcer-plan.md, section 4).
/// </summary>
public enum BoothPhase
{
    /// <summary>No race staged: results, housekeeping, the next heat's brief.</summary>
    BetweenRaces,

    /// <summary>Staged and on the grid: the human does the introductions.</summary>
    CallUp,

    /// <summary>The countdown and the first lap: the human calls the start.</summary>
    Start,

    /// <summary>Laps 2 and 3: who got away, who's in trouble.</summary>
    Settling,

    /// <summary>The body of the race: stories, names, and the co-announcer's numbers in the pauses.</summary>
    MidRace,

    /// <summary>The last minute or the last two laps, a caution, a red flag or a big moment: the human's.</summary>
    Closing,

    /// <summary>From the flag until the human has named the winner.</summary>
    Finish,

    /// <summary>The winner named: one framing line, then the moment down the order.</summary>
    AfterFlag,
}

/// <summary>What the co-announcer may say to the room in a booth phase.</summary>
public enum RoomRole
{
    /// <summary>Nothing at all, at any density and for any call.</summary>
    Silent,

    /// <summary>Nothing of its own; the storyline only when the human presses Say it.</summary>
    OnlyWhenAsked,

    /// <summary>One stat, and only if there is a gap worth one.</summary>
    OneStatIfGap,

    /// <summary>Gaps and pace in the pauses, one number at a time.</summary>
    GapsAndPace,

    /// <summary>One framing line, then the moment down the order.</summary>
    FramingThenDownTheOrder,

    /// <summary>The between-race segments the club already has on, if any.</summary>
    ClubSegments,
}

/// <summary>What the co-announcer may hand the human (card or ear) in a booth phase.</summary>
public enum HumanRole
{
    /// <summary>Nothing: the human is calling it.</summary>
    Silent,

    /// <summary>The pre-race brief again, as a reminder.</summary>
    BriefReminder,

    /// <summary>Far-side spotting only.</summary>
    SpotterOnly,

    /// <summary>Nudges, the name guarantee and far-side spotting.</summary>
    Nudges,

    /// <summary>Gap updates in the ear only ("under half a second").</summary>
    EarGapsOnly,

    /// <summary>The after-the-flag card.</summary>
    AfterFlagCard,

    /// <summary>The next heat's brief: this is when it is read.</summary>
    NextBrief,
}

/// <summary>
/// The moment the booth is asked about. Everything the run of show needs,
/// and nothing from a window, so the rules can be tested without one.
/// </summary>
/// <param name="State">The race control state.</param>
/// <param name="Flag">The flag out now.</param>
/// <param name="LeaderLapsDone">Laps the leader has completed (0 on the first lap).</param>
/// <param name="TimeLeft">Time left in a timed race; null when the race is not timed.</param>
/// <param name="LapsLeft">Laps left for the leader in a race to a lap count; null when it is not one.</param>
/// <param name="BigMoment">A lead change, a crash involving the leader, or anything else the human should carry alone.</param>
/// <param name="WinnerNamed">The human (or the main announcer's finish call) has named the winner.</param>
/// <param name="SinceFinish">How long since the race finished, every car in (BoothLive.Moment); ignored unless it has.</param>
public readonly record struct BoothMoment(
    RaceState State,
    FlagState Flag,
    int LeaderLapsDone,
    TimeSpan? TimeLeft,
    int? LapsLeft,
    bool BigMoment,
    bool WinnerNamed,
    TimeSpan SinceFinish);

/// <summary>What the co-announcer may do now: to the room, to the human, and for how long a room line may run.</summary>
/// <param name="Phase">The booth phase.</param>
/// <param name="Room">What it may say to the room.</param>
/// <param name="Human">What it may hand the human.</param>
/// <param name="RoomLineLimit">The longest a room line may run; zero when the room gets nothing of its own.</param>
public readonly record struct BoothRole(BoothPhase Phase, RoomRole Room, HumanRole Human, TimeSpan RoomLineLimit);

/// <summary>
/// Who talks when, in each part of a race: the co-announcer plan's run of
/// show as a pure rule (plans/co-announcer-plan.md, section 4).
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "start phase 1"): the co-announcer must never talk
/// over the moments that belong to the human. A single density setting can't
/// say "silent from the last minute until the winner is named, whatever
/// happens", so the pacing comes from the race phase. Until now nothing in
/// HeatCaller knew which part of a race it was in from the booth's side;
/// every call decided for itself.
/// </remarks>
public static class BoothRoles
{
    /// <summary>The longest a room line may run mid-race: a loud room, about ten words.</summary>
    public static readonly TimeSpan RaceLineLimit = TimeSpan.FromSeconds(2.5);

    /// <summary>The longest the framing line after the flag may run.</summary>
    public static readonly TimeSpan AfterFlagLineLimit = TimeSpan.FromSeconds(5);

    /// <summary>The longest a between-race line may run.</summary>
    public static readonly TimeSpan BetweenRacesLineLimit = TimeSpan.FromSeconds(10);

    /// <summary>From the last minute of a timed race, the race is the human's.</summary>
    public static readonly TimeSpan ClosingTime = TimeSpan.FromMinutes(1);

    /// <summary>From the last two laps of a race to a lap count, the race is the human's.</summary>
    public const int ClosingLaps = 2;

    /// <summary>The settling laps end once the leader has done this many (laps 2 and 3).</summary>
    public const int SettlingLapsDone = 3;

    /// <summary>
    /// How long after the flag the after-the-flag part lasts, once the
    /// winner is named, before it is between races and the next brief is read.
    /// </summary>
    public static readonly TimeSpan AfterFlagLength = TimeSpan.FromSeconds(45);

    /// <summary>
    /// Without a mic to hear the human name the winner, it counts as named
    /// this long after the leader crosses the line (plan section 4).
    /// </summary>
    public static readonly TimeSpan WinnerNamedWithoutMicAfter = TimeSpan.FromSeconds(5);

    /// <summary>Whether the winner counts as named, with no mic: 5 s after the leader crossed the line.</summary>
    public static bool WinnerNamedWithoutMic(TimeSpan sinceLeaderFinished) => sinceLeaderFinished >= WinnerNamedWithoutMicAfter;

    /// <summary>
    /// Whether places and gaps on track mean anything in this session.
    /// Not in practice, where the board ranks by best lap, and not in a
    /// qualifier, where every driver runs their own clock from their own
    /// first crossing.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, co-announcer plan phase 5, Asher: "it's time to
    /// build the 2.0 plan using the build it skill"): the booth took places
    /// from the timing engine's order, laps then time, in every session. In
    /// practice and qualifying that order isn't the board's, so "up to 3rd",
    /// "ahead of Tom, a first", "holding 2nd", the lead gap and the fight
    /// lines could all say something the board contradicts (rule 1: never a
    /// wrong fact).
    /// </remarks>
    public static bool PlacesCount(bool practice, bool ownClockQualifier) => !practice && !ownClockQualifier;

    /// <summary>Which part of the race this is, from the booth's side.</summary>
    public static BoothPhase PhaseOf(BoothMoment now)
    {
        switch (now.State)
        {
            case RaceState.Staging:
                return BoothPhase.CallUp;

            case RaceState.Countdown:
                return BoothPhase.Start;

            case RaceState.Finished:
                if (!now.WinnerNamed)
                {
                    return BoothPhase.Finish;
                }

                return now.SinceFinish < AfterFlagLength ? BoothPhase.AfterFlag : BoothPhase.BetweenRaces;

            case RaceState.Racing:
                return RacingPhase(now);

            default:
                return BoothPhase.BetweenRaces;
        }
    }

    /// <summary>What the co-announcer may do now.</summary>
    public static BoothRole For(BoothMoment now) => For(PhaseOf(now));

    /// <summary>What the co-announcer may do in a booth phase: the run-of-show table, row by row.</summary>
    public static BoothRole For(BoothPhase phase) => phase switch
    {
        BoothPhase.CallUp => new(phase, RoomRole.OnlyWhenAsked, HumanRole.BriefReminder, RaceLineLimit),
        BoothPhase.Start => new(phase, RoomRole.Silent, HumanRole.Silent, TimeSpan.Zero),
        BoothPhase.Settling => new(phase, RoomRole.OneStatIfGap, HumanRole.SpotterOnly, RaceLineLimit),
        BoothPhase.MidRace => new(phase, RoomRole.GapsAndPace, HumanRole.Nudges, RaceLineLimit),
        BoothPhase.Closing => new(phase, RoomRole.Silent, HumanRole.EarGapsOnly, TimeSpan.Zero),
        BoothPhase.Finish => new(phase, RoomRole.Silent, HumanRole.Silent, TimeSpan.Zero),
        BoothPhase.AfterFlag => new(phase, RoomRole.FramingThenDownTheOrder, HumanRole.AfterFlagCard, AfterFlagLineLimit),
        _ => new(BoothPhase.BetweenRaces, RoomRole.ClubSegments, HumanRole.NextBrief, BetweenRacesLineLimit),
    };

    /// <summary>True when the co-announcer may say anything of its own to the room now.</summary>
    public static bool RoomMaySpeak(BoothMoment now) =>
        For(now).Room is not (RoomRole.Silent or RoomRole.OnlyWhenAsked);

    private static BoothPhase RacingPhase(BoothMoment now)
    {
        // The red flag, a caution and the big moments are the human's and the
        // race director's (plan rules 1 and 10): the co-announcer lays out.
        if (now.BigMoment || now.Flag is FlagState.Red or FlagState.Yellow or FlagState.Checkered)
        {
            return now.Flag == FlagState.Checkered ? BoothPhase.Finish : BoothPhase.Closing;
        }

        if (now.LeaderLapsDone < 1)
        {
            return BoothPhase.Start;
        }

        if ((now.TimeLeft is { } time && time <= ClosingTime)
            || (now.LapsLeft is { } laps && laps <= ClosingLaps))
        {
            return BoothPhase.Closing;
        }

        return now.LeaderLapsDone < SettlingLapsDone ? BoothPhase.Settling : BoothPhase.MidRace;
    }
}
