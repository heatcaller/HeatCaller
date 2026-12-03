namespace HeatCaller;

/// <summary>How a race is replayed through the booth.</summary>
/// <param name="Tick">How often the booth is asked, as the Announcer window asks it (twice a second).</param>
/// <param name="RoomSwitchOn">"HeatCaller talks to the room".</param>
/// <param name="HumanSaysNameCards">The human says the name on every "not named yet" card when it shows, as Say It would.</param>
/// <param name="AfterFlag">How long after the flag the replay carries on.</param>
/// <param name="HumanTalks">
/// When the human at the mic talks, from the start of the race (phase 2):
/// a scripted track, so turn-taking is checked without a real mic.
/// </param>
/// <param name="PlaybackDelay">
/// From deciding a line to it starting on the speakers: the voice's render
/// and the output's latency. The human can start talking inside it.
/// </param>
internal sealed record BoothReplayOptions(
    TimeSpan Tick,
    bool RoomSwitchOn = true,
    bool HumanSaysNameCards = true,
    TimeSpan? AfterFlag = null,
    IReadOnlyList<(TimeSpan From, TimeSpan To)>? HumanTalks = null,
    TimeSpan PlaybackDelay = default)
{
    public static BoothReplayOptions Default { get; } = new(TimeSpan.FromMilliseconds(500));

    /// <summary>The human is talking at this moment.</summary>
    public bool HumanTalkingAt(TimeSpan at) => HumanTalks?.Any(t => at >= t.From && at < t.To) == true;

    /// <summary>When the human last stopped talking, at or before this moment, or null.</summary>
    public TimeSpan? HumanQuietSince(TimeSpan at) =>
        HumanTalks?.Where(t => t.To <= at).Select(t => (TimeSpan?)t.To).DefaultIfEmpty(null).Max();

    /// <summary>The first moment from this one when the human isn't talking.</summary>
    public TimeSpan FirstQuietFrom(TimeSpan at)
    {
        while (HumanTalks?.FirstOrDefault(t => at >= t.From && at < t.To) is { } talk && talk != default)
        {
            at = talk.To;
        }

        return at;
    }
}

/// <summary>One moment of a replay: the part of the race, the card, and anything said.</summary>
internal sealed record BoothReplayMoment(TimeSpan At, BoothPhase Phase, string? Card, string? RoomLine, string? HumanSaid);

/// <summary>
/// What a replay found, against the plan's "done when" for phase 1: the
/// brief was there, the cards were true when shown, nothing was said to the
/// room in a silent part, every driver was named, no unchecked name went to
/// the room.
/// </summary>
internal sealed record BoothReplayReport(
    IReadOnlyList<BoothReplayMoment> Moments,
    IReadOnlyList<BoothLine> Brief,
    IReadOnlyList<BoothLine> AfterTheFlag,
    IReadOnlyList<string> NotNamed,
    IReadOnlyList<string> SaidInSilence,
    IReadOnlyList<string> UncheckedNamesSaid,
    IReadOnlyList<string> UntrueCards,
    IReadOnlyList<string>? SaidOverHuman = null,
    IReadOnlyList<string>? DroppedForHuman = null)
{
    /// <summary>Lines HeatCaller said to the room.</summary>
    public IEnumerable<string> RoomLines => Moments.Where(m => m.RoomLine is not null).Select(m => m.RoomLine!);

    /// <summary>Every check passed.</summary>
    /// <remarks>
    /// A line dropped because the human talked through its time is not a
    /// failure: that is the rule working (DroppedForHuman). A line that
    /// started while the human was talking is (SaidOverHuman).
    /// </remarks>
    public bool Passed => NotNamed.Count == 0 && SaidInSilence.Count == 0 && UncheckedNamesSaid.Count == 0 && UntrueCards.Count == 0
                          && (SaidOverHuman?.Count ?? 0) == 0;
}

/// <summary>
/// The replay harness (plans/co-announcer-plan.md, step 7): a saved race run
/// back through BoothRoles, BoothLive, NudgeRules and BoothRoomLines, tick
/// by tick from each driver's lap times, with no window and no voice.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "proceed from step to step"): the co-announcer's
/// rules were tested one at a time. Nothing showed what a whole race would
/// look like from the booth - whether every driver gets named before the
/// flag, whether HeatCaller ever opens its mouth in the last minute, whether
/// a "up to 3rd" card is still true when it is up. A saved race keeps every
/// lap (SessionResultEntry.LapTimesMs), so any race the club has run can be
/// replayed. The PA is taken as quiet except for HeatCaller's own lines, so
/// this checks the rules, not the timing of a real night's voice.
/// </remarks>
internal static class BoothReplay
{
    /// <summary>The start the replay pretends the race had: any fixed moment does.</summary>
    private static readonly DateTime StartUtc = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Replays a race. The time limit is the winner's race time rounded down
    /// to the minute (at least one minute): the race was timed, or ran as long
    /// as its laps took.
    /// </summary>
    /// <param name="race">The saved race, with lap times.</param>
    /// <param name="history">The races before it, for the brief and the after-the-flag card.</param>
    /// <param name="nameOf">The name as the room hears it.</param>
    /// <param name="heardRight">Whether a driver's name has been checked by ear.</param>
    /// <param name="options">How to replay.</param>
    public static BoothReplayReport Run(
        SessionRecord race,
        IReadOnlyList<SessionRecord> history,
        Func<string, string> nameOf,
        Func<string, bool> heardRight,
        BoothReplayOptions? options = null)
    {
        options ??= BoothReplayOptions.Default;

        var crossings = race.Results
            .Where(r => r.Transponder.Length > 0 && r.LapTimesMs.Count > 0)
            .ToDictionary(r => r.Transponder, r => Cumulative(r.LapTimesMs), StringComparer.OrdinalIgnoreCase);
        var grid = race.Results.Select(r => r.Transponder).Where(t => t.Length > 0).ToList();
        var winnerMs = crossings.Count == 0 ? 0 : crossings.Values.Max(c => c[^1]);
        var limit = TimeSpan.FromMinutes(Math.Max(1, Math.Floor(winnerMs / 60_000.0)));

        var booth = new BoothLive();
        booth.FollowRace(1);

        var moments = new List<BoothReplayMoment>();
        var saidInSilence = new List<string>();
        var uncheckedSaid = new List<string>();
        var untrue = new List<string>();
        var saidOverHuman = new List<string>();
        var droppedForHuman = new List<string>();
        DateTime? paQuietSince = StartUtc;
        var nameField = grid.Select(t => (t, nameOf(t))).ToList();

        var brief = BoothStories.Brief(grid, history, nameOf, _ => null, StartUtc);
        var afterCard = BoothStories.AfterTheFlag(race, history.Append(race), nameOf,
            t => booth.LinesTonight.TryGetValue(t, out var n) ? n : 0, booth.NamedThisRace, utc => utc.Date);

        var end = TimeSpan.FromMilliseconds(winnerMs) + (options.AfterFlag ?? BoothRoles.AfterFlagLength);
        var leaderFinishedAt = (TimeSpan?)null;
        IReadOnlyList<string>? notNamedAtFlag = null;

        for (var at = TimeSpan.Zero; at <= end; at += options.Tick)
        {
            var nowUtc = StartUtc + at;
            var order = OrderAt(crossings, (long)at.TotalMilliseconds);
            var leaderLaps = order.Count > 0 ? LapsAt(crossings[order[0].Transponder], (long)at.TotalMilliseconds) : 0;
            var leaderDone = order.Count > 0 && LapsAt(crossings[order[0].Transponder], (long)at.TotalMilliseconds) >= crossings[order[0].Transponder].Count
                             && at >= limit;

            if (leaderDone && leaderFinishedAt is null)
            {
                leaderFinishedAt = at;
                notNamedAtFlag = NudgeRules.NotNamedYet(grid, booth.NamesSaid);
            }

            var state = leaderFinishedAt is null ? RaceState.Racing : RaceState.Finished;
            var flag = at >= limit ? FlagState.Checkered : FlagState.Green;
            var timeLeft = limit - at > TimeSpan.Zero ? limit - at : TimeSpan.Zero;

            var moment = booth.Moment(state, flag, leaderLaps, timeLeft, null, nowUtc);
            var role = BoothRoles.For(moment);
            string? card = null;
            string? humanSaid = null;
            string? roomLine = null;

            if (role.Human is HumanRole.Nudges or HumanRole.SpotterOnly)
            {
                var candidates = booth.Candidates(order, nameOf, history, Math.Clamp(at / limit, 0, 1), nowUtc);
                var nudge = booth.Pick(candidates, booth.Context(nowUtc, role.Human, juniorHeat: false));

                if (nudge is not null)
                {
                    card = nudge.Card;

                    if (!BoothLive.StillTrue(nudge, order))
                    {
                        untrue.Add($"{at:mm\\:ss} {nudge.Card}");
                    }

                    if (options.HumanSaysNameCards && nudge.Kind == NudgeKind.NeverNamed)
                    {
                        humanSaid = nudge.Long;
                        booth.Heard(nudge.Long, nameField);
                        booth.Said(nudge, nudge.Key.Split(':') is { Length: >= 3 } parts ? parts[2] : null);
                    }
                }
            }

            var humanQuiet = options.HumanQuietSince(at) is { } q ? StartUtc + q : (DateTime?)null;
            if (BoothRoomLines.MaySpeak(options.RoomSwitchOn, role, false, paQuietSince, booth.LastRoomLineUtc, nowUtc, timeLeft,
                    humanTalking: options.HumanTalkingAt(at), humanQuietSinceUtc: humanQuiet))
            {
                var next = role.Room == RoomRole.FramingThenDownTheOrder
                    ? BoothRoomLines.AfterTheFlag(afterCard, booth.RoomSaid, role)
                    : BoothRoomLines.InThePause(role, order, nameOf, Fastest(crossings, (long)at.TotalMilliseconds), booth.RoomSaid);

                if (next is { } said && BoothLineRules.MayUse(said.Line, juniorHeat: false))
                {
                    var notChecked = BoothCard.NamesNotChecked(said.Line, nameField, heardRight);

                    if (notChecked.Count == 0)
                    {
                        booth.RoomSaid.Add(said.Key);
                        booth.LastRoomLineUtc = nowUtc;

                        // The voice queue waits while the human talks, and a
                        // line still waiting when its time is up is dropped,
                        // not said late (phase 2 step 3).
                        var starts = options.FirstQuietFrom(at + options.PlaybackDelay);
                        if (starts - at > BoothRoomLines.SayWithin)
                        {
                            droppedForHuman.Add($"{at:mm\\:ss} {said.Line}");
                        }
                        else
                        {
                            if (options.HumanTalkingAt(starts))
                            {
                                saidOverHuman.Add($"{at:mm\\:ss} {said.Line}");
                            }

                            booth.Heard(said.Line, nameField);
                            paQuietSince = StartUtc + starts + StatWords.SpokenLength(said.Line);
                            roomLine = said.Line;
                        }
                    }
                }
            }

            // The check: whatever went to the room, said where it must not be.
            if (roomLine is not null)
            {
                if (role.Room is RoomRole.Silent or RoomRole.OnlyWhenAsked)
                {
                    saidInSilence.Add($"{at:mm\\:ss} {roomLine}");
                }

                foreach (var name in BoothCard.NamesNotChecked(roomLine, nameField, heardRight))
                {
                    uncheckedSaid.Add($"{at:mm\\:ss} {name}");
                }
            }

            moments.Add(new BoothReplayMoment(at, BoothRoles.PhaseOf(moment), card, roomLine, humanSaid));
        }

        return new BoothReplayReport(moments, brief, afterCard,
            notNamedAtFlag ?? NudgeRules.NotNamedYet(grid, booth.NamesSaid),
            saidInSilence, uncheckedSaid, untrue, saidOverHuman, droppedForHuman);
    }

    /// <summary>Each lap's crossing, in ms from the start.</summary>
    private static List<long> Cumulative(IEnumerable<long> laps)
    {
        var at = 0L;
        return laps.Select(l => at += l).ToList();
    }

    private static int LapsAt(List<long> crossings, long ms)
    {
        var n = 0;

        while (n < crossings.Count && crossings[n] <= ms)
        {
            n++;
        }

        return n;
    }

    /// <summary>The running order at a moment: most laps, then who crossed first; the gap to the car ahead when on the same lap.</summary>
    internal static IReadOnlyList<BoothCar> OrderAt(IReadOnlyDictionary<string, List<long>> crossings, long ms)
    {
        var standing = crossings
            .Select(kv => (Transponder: kv.Key, Laps: LapsAt(kv.Value, ms), Crossings: kv.Value))
            .OrderByDescending(s => s.Laps)
            .ThenBy(s => s.Laps == 0 ? long.MaxValue : s.Crossings[s.Laps - 1])
            .ThenBy(s => s.Transponder, StringComparer.Ordinal)
            .ToList();

        return standing.Select((s, i) =>
        {
            long? gap = null;

            if (i > 0 && s.Laps > 0 && standing[i - 1].Laps == s.Laps)
            {
                gap = s.Crossings[s.Laps - 1] - standing[i - 1].Crossings[s.Laps - 1];
            }

            return new BoothCar(s.Transponder, i + 1, gap);
        }).ToList();
    }

    /// <summary>The fastest lap so far, and whose.</summary>
    private static (string Transponder, long LapMs)? Fastest(IReadOnlyDictionary<string, List<long>> crossings, long ms)
    {
        (string, long)? best = null;

        foreach (var (transponder, at) in crossings)
        {
            for (var i = 1; i < at.Count && at[i] <= ms; i++)
            {
                var lap = at[i] - at[i - 1];

                if (best is not { } b || lap < b.Item2)
                {
                    best = (transponder, lap);
                }
            }
        }

        return best;
    }
}
