namespace HeatCaller;

/// <summary>The race coming up, as a question sees it: its title and its grid, pole first.</summary>
internal sealed record AskNextRace(string Title, IReadOnlyList<AskEntry> Grid);

/// <summary>One driver's finish in a race run tonight.</summary>
/// <param name="Place">Where they finished, from 1.</param>
/// <param name="BestLapMs">Their best lap in it, or null.</param>
internal sealed record AskFinish(string Transponder, string Name, int Place, int Laps, long? BestLapMs);

/// <summary>A race run tonight: its title and its finishing order, winner first.</summary>
internal sealed record AskRaceRun(string Title, DateTime StartedUtc, IReadOnlyList<AskFinish> Finish);

/// <summary>
/// The night around the race on track: the race coming up, and the races
/// run since 6am, oldest first. What next_race, last_result and
/// driver_tonight look up.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, co-announcer plan phase 4, Asher: "Start the next phase
/// and move from phase to phase without seeking approval"): chatting between
/// races asks about the race coming up and the one just run, which the race
/// on track can't answer. Built here, on this PC, with names already as the
/// room hears them, so a junior can be taken out before anything is sent.
/// </remarks>
internal sealed record AskNight(AskNextRace? Next, IReadOnlyList<AskRaceRun> Tonight)
{
    /// <summary>Nothing coming up and nothing run.</summary>
    public static readonly AskNight Empty = new(null, Array.Empty<AskRaceRun>());

    /// <summary>The most finishers a result lists - a lookup is one short fact, not a results sheet.</summary>
    internal const int MostFinishers = 10;

    /// <summary>
    /// The night from the races still to run and tonight's saved races.
    /// The next race is the first not on track; tonight's races are the
    /// ones that count (not practice, not demos, with results), oldest first.
    /// </summary>
    /// <param name="nameFor">The name the room hears for a transponder; empty when unknown, and the saved name is used.</param>
    public static AskNight Of(IReadOnlyList<UpcomingRace>? coming, IReadOnlyList<SessionRecord>? tonight, Func<string, string> nameFor)
    {
        // WHY (3 Dec 2026, lookback of the phase 4 build): NameFor gives the
        // transponder number for a driver with no profile, never empty, so
        // the saved name was never used and "1234567" went to the brain.
        string Name(string transponder, string saved)
        {
            var heard = nameFor(transponder);
            return heard.Length > 0 && !string.Equals(heard, transponder, StringComparison.OrdinalIgnoreCase) ? heard
                : saved.Length > 0 ? saved
                : heard;
        }

        var next = (coming ?? Array.Empty<UpcomingRace>()).FirstOrDefault(r => !r.OnTrack && r.Grid.Count > 0) is { } r
            ? new AskNextRace(r.Title, r.Grid.Select(t => new AskEntry(t, Name(t, string.Empty), null, false)).Where(e => e.Name.Length > 0).ToList())
            : null;

        var runs = BoothStories.Races(tonight ?? Array.Empty<SessionRecord>())
            .OrderBy(s => s.StartedAtUtc)
            .Select(s => new AskRaceRun(
                string.IsNullOrWhiteSpace(s.Label) ? "the last race" : s.Label,
                s.StartedAtUtc,
                s.Results.Where(x => x.Position > 0)
                    .OrderBy(x => x.Position)
                    .Select(x => new AskFinish(x.Transponder, Name(x.Transponder, x.DriverName), x.Position, x.Laps, x.FastLapMs > 0 ? x.FastLapMs : null))
                    .Where(f => !string.IsNullOrWhiteSpace(f.Name))
                    .ToList()))
            .Where(run => run.Finish.Count > 0)
            .ToList();

        return new AskNight(next, runs);
    }

    /// <summary>
    /// Every name in the night, for the relay's list of names a question
    /// may mean: a driver who raced earlier but isn't on a grid still to run.
    /// </summary>
    public IEnumerable<string> Names() =>
        (Next?.Grid.Select(e => e.Name) ?? Enumerable.Empty<string>())
            .Concat(Tonight.SelectMany(r => r.Finish).Select(f => f.Name))
            .Where(n => !string.IsNullOrWhiteSpace(n) && n != AskBrain.JuniorStandIn);

    /// <summary>
    /// The night with every junior's name swapped for "a junior driver",
    /// kept in place so a grid or a finishing order still counts right.
    /// </summary>
    public AskNight WithoutJuniors(Func<string, bool> isJunior) => new(
        Next is { } n ? n with { Grid = n.Grid.Select(e => isJunior(e.Transponder) ? e with { Name = AskBrain.JuniorStandIn } : e).ToList() } : null,
        Tonight.Select(run => run with { Finish = run.Finish.Select(f => isJunior(f.Transponder) ? f with { Name = AskBrain.JuniorStandIn } : f).ToList() }).ToList());
}
