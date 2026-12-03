namespace HeatCaller;

/// <summary>One line of a brief or an after-the-flag card: the name first, then a few words of fact, then the long version.</summary>
/// <param name="Transponder">Who it is about, or empty for a line about nobody in particular.</param>
/// <param name="Name">The name as the human will say it.</param>
/// <param name="Short">Three to five words of fact.</param>
/// <param name="Long">The long version: what Say it sends to the room.</param>
/// <param name="Shape">Which shape of line it is, for the LineShapes ledger ("brief.favourite").</param>
internal sealed record BoothLine(string Transponder, string Name, string Short, string Long, string Shape)
{
    /// <summary>The card's big line: "JAKE - won 3 of the last 4".</summary>
    public string Card => string.IsNullOrWhiteSpace(Name) ? Short : $"{Name.Trim().ToUpperInvariant()} - {Short}";
}

/// <summary>
/// The stories the co-announcer hands the human before and after a race,
/// worked out from the saved races (plans/co-announcer-plan.md, section 4):
/// the pre-race brief's favourite, fight and person, and the after-the-flag
/// card's winner, PBs down the order and the moment down the order.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "proceed from step to step"): the most useful
/// nudge is the brief for the next heat, read a heat early while the human
/// has a moment. The history was all saved (SessionHistoryStore) but
/// nothing turned it into "Jake: won 3 of the last 4" or "Mia has never
/// beaten Jake" for whoever is on the mic.
/// </remarks>
internal static class BoothStories
{
    /// <summary>How many of a driver's last races the favourite is judged on.</summary>
    public const int FormRaces = 4;

    /// <summary>A head-to-head needs at least this many races together to be a story.</summary>
    public const int LeastShared = 3;

    /// <summary>Away this long, and coming back is a story.</summary>
    public static readonly TimeSpan LongAway = TimeSpan.FromDays(28);

    /// <summary>A brief or an after-the-flag card has at most this many lines.</summary>
    public const int CardLines = 3;

    /// <summary>The races that count: not practice, not a demo, with results.</summary>
    public static IEnumerable<SessionRecord> Races(IEnumerable<SessionRecord> history) =>
        history.Where(s => s.SessionType != RaceSessionType.Practice && !s.IsDemo && s.Results.Count > 0);

    /// <summary>Where a driver finished in a race, or null when they weren't in it.</summary>
    public static int? PlaceIn(SessionRecord race, string transponder) =>
        race.Results.FirstOrDefault(r => string.Equals(r.Transponder, transponder, StringComparison.OrdinalIgnoreCase)) is { Position: > 0 } r
            ? r.Position
            : null;

    /// <summary>
    /// The pre-race brief for a grid: the favourite and why, the fight, and
    /// the person - at most three lines, each about a different driver where
    /// it can be. Lines whose shape is resting are left out.
    /// </summary>
    /// <param name="grid">The race's drivers, by transponder.</param>
    /// <param name="history">The saved races, any order.</param>
    /// <param name="nameOf">The name the human will say for a transponder.</param>
    /// <param name="profileOf">A driver's profile, for a newcomer or a novice.</param>
    /// <param name="nowUtc">Now, for "back after six weeks".</param>
    public static IReadOnlyList<BoothLine> Brief(
        IReadOnlyList<string> grid,
        IEnumerable<SessionRecord> history,
        Func<string, string> nameOf,
        Func<string, DriverProfile?> profileOf,
        DateTime nowUtc)
    {
        var races = Races(history).OrderByDescending(s => s.StartedAtUtc).ToList();
        var lines = new List<BoothLine>();

        if (Favourite(grid, races, nameOf) is { } favourite)
        {
            lines.Add(favourite);
        }

        if (Fight(grid, races, nameOf, lines.Select(l => l.Transponder)) is { } fight)
        {
            lines.Add(fight);
        }

        if (Person(grid, races, nameOf, profileOf, nowUtc, lines.Select(l => l.Transponder)) is { } person)
        {
            lines.Add(person);
        }

        return lines.Take(CardLines).ToList();
    }

    /// <summary>The driver on the grid with the most wins in their last few races: "won 3 of the last 4". Two wins at least.</summary>
    public static BoothLine? Favourite(IReadOnlyList<string> grid, IReadOnlyList<SessionRecord> racesNewestFirst, Func<string, string> nameOf)
    {
        BoothLine? best = null;
        var bestWins = 1;

        foreach (var driver in grid)
        {
            var form = racesNewestFirst.Where(r => PlaceIn(r, driver) is not null).Take(FormRaces).ToList();
            var wins = form.Count(r => PlaceIn(r, driver) == 1);

            if (wins > bestWins)
            {
                bestWins = wins;
                var name = nameOf(driver);
                best = new BoothLine(driver, name,
                    $"won {wins} of the last {form.Count}",
                    $"{name} has won {StatWords.Number(wins)} of their last {StatWords.Number(form.Count)} races.",
                    "brief.favourite");
            }
        }

        return best;
    }

    /// <summary>
    /// The fight: two drivers on the grid where one has never finished ahead
    /// of the other in at least three races together. "never beaten Jake".
    /// </summary>
    public static BoothLine? Fight(IReadOnlyList<string> grid, IReadOnlyList<SessionRecord> races, Func<string, string> nameOf, IEnumerable<string>? alreadyIn = null)
    {
        var taken = new HashSet<string>(alreadyIn ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        (string Under, string Over, int Shared)? best = null;

        for (var i = 0; i < grid.Count; i++)
        {
            for (var j = 0; j < grid.Count; j++)
            {
                if (i == j)
                {
                    continue;
                }

                var under = grid[i];
                var over = grid[j];
                var (shared, underAhead) = HeadToHead(races, under, over);

                if (shared >= LeastShared && underAhead == 0 && (best is null || shared > best.Value.Shared)
                    && !taken.Contains(under))
                {
                    best = (under, over, shared);
                }
            }
        }

        if (best is not { } fight)
        {
            return null;
        }

        var underName = nameOf(fight.Under);
        var overName = nameOf(fight.Over);

        return new BoothLine(fight.Under, underName,
            $"never beaten {FirstName(overName)}",
            $"{underName} has never finished ahead of {overName}, in {StatWords.Number(fight.Shared)} races together.",
            "brief.never-beaten");
    }

    /// <summary>How many races two drivers were in together, and in how many <paramref name="a"/> finished ahead.</summary>
    public static (int Shared, int AAhead) HeadToHead(IEnumerable<SessionRecord> races, string a, string b)
    {
        var shared = 0;
        var ahead = 0;

        foreach (var race in races)
        {
            if (PlaceIn(race, a) is { } pa && PlaceIn(race, b) is { } pb)
            {
                shared++;

                if (pa < pb)
                {
                    ahead++;
                }
            }
        }

        return (shared, ahead);
    }

    /// <summary>The person: a first race here, back after a long time away, or new to racing.</summary>
    public static BoothLine? Person(
        IReadOnlyList<string> grid,
        IReadOnlyList<SessionRecord> racesNewestFirst,
        Func<string, string> nameOf,
        Func<string, DriverProfile?> profileOf,
        DateTime nowUtc,
        IEnumerable<string>? alreadyIn = null)
    {
        var taken = new HashSet<string>(alreadyIn ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);

        foreach (var driver in grid.Where(d => !taken.Contains(d)))
        {
            var name = nameOf(driver);
            var last = racesNewestFirst.FirstOrDefault(r => PlaceIn(r, driver) is not null);

            if (last is null)
            {
                return new BoothLine(driver, name, "first race here", $"It's {name}'s first race here.", "brief.first-race");
            }

            if (nowUtc - last.StartedAtUtc >= LongAway)
            {
                var weeks = (int)((nowUtc - last.StartedAtUtc).TotalDays / 7);
                return new BoothLine(driver, name, $"back after {StatWords.Number(weeks)} weeks",
                    $"{name} is back after {StatWords.Number(weeks)} weeks away.", "brief.back");
            }
        }

        foreach (var driver in grid.Where(d => !taken.Contains(d)))
        {
            if (profileOf(driver) is { IsNovice: true })
            {
                var name = nameOf(driver);
                return new BoothLine(driver, name, "new to racing", $"{name} is new to racing.", "brief.novice");
            }
        }

        return null;
    }

    /// <summary>
    /// The after-the-flag card for a race just finished: the winner's story
    /// (a first win, or wins tonight), and the moment down the order (a PB
    /// or a first finish outside the top three). Nothing that isn't real:
    /// with nothing to say, the card is empty.
    /// </summary>
    /// <param name="race">The race just finished.</param>
    /// <param name="history">The saved races, the finished one included or not.</param>
    /// <param name="nameOf">The name the human will say for a transponder.</param>
    /// <param name="linesTonight">How many co-announcer lines have been about a driver tonight.</param>
    /// <param name="namedThisRace">Whether a driver's name was said during the race.</param>
    /// <param name="nightOf">The race night a time falls in (6am to 6am) - TonightAtTheTrack.NightOf, in local time.</param>
    public static IReadOnlyList<BoothLine> AfterTheFlag(
        SessionRecord race,
        IEnumerable<SessionRecord> history,
        Func<string, string> nameOf,
        Func<string, int> linesTonight,
        Func<string, bool> namedThisRace,
        Func<DateTime, DateTime> nightOf,
        Func<string, string, DateTime?>? pbCutoffFor = null)
    {
        var before = Races(history).Where(s => s.Id != race.Id && s.StartedAtUtc < race.StartedAtUtc).ToList();
        var lines = new List<BoothLine>();

        if (race.Results.FirstOrDefault(r => r.Position == 1) is { } winner && winner.Transponder.Length > 0)
        {
            var name = nameOf(winner.Transponder);
            var everWon = before.Any(s => PlaceIn(s, winner.Transponder) == 1);
            var night = nightOf(race.StartedAtUtc);
            var winsTonight = 1 + before.Count(s => nightOf(s.StartedAtUtc) == night && PlaceIn(s, winner.Transponder) == 1);

            // A winner with no race here before isn't a first win we know of:
            // on a new install every winner would be "first win".
            var racedHere = before.Any(s => PlaceIn(s, winner.Transponder) is not null);

            if (!everWon && racedHere)
            {
                lines.Add(new BoothLine(winner.Transponder, name, "first win", $"That's the first win for {name}.", "after.first-win"));
            }
            else if (winsTonight >= 2)
            {
                lines.Add(new BoothLine(winner.Transponder, name, $"{NudgeRules.Ordinal(winsTonight)} win tonight",
                    $"That's {name}'s {OrdinalWord(winsTonight)} win tonight.", "after.wins-tonight"));
            }
        }

        var earned = new List<(DownTheOrder Pick, BoothLine Line)>();

        foreach (var result in race.Results.Where(r => r.Position > 3 && r.Transponder.Length > 0))
        {
            var name = nameOf(result.Transponder);
            // WHY (2 Dec 2026, lookback review): the best was the lowest lap
            // ever, on any layout and through a club's PB reset, so a new
            // layout or a reset gave "a personal best" the PB page didn't
            // show. Now: this layout only (none named, no PB line), and races
            // at or before the driver's reset left out, as PaceHistory does.
            var layout = race.TrackLayoutName?.Trim() ?? string.Empty;
            var previousBest = layout.Length == 0 ? 0 : before
                .Where(s => string.Equals(s.TrackLayoutName?.Trim(), layout, StringComparison.OrdinalIgnoreCase))
                .SelectMany(s => s.Results.Select(r => (Race: s, Result: r)))
                .Where(x => string.Equals(x.Result.Transponder, result.Transponder, StringComparison.OrdinalIgnoreCase) && x.Result.FastLapMs > 0)
                .Where(x => pbCutoffFor?.Invoke(x.Result.DriverName ?? string.Empty, x.Race.TrackLayoutName ?? string.Empty) is not { } cutoff
                            || x.Race.StartedAtUtc > cutoff)
                .Select(x => x.Result.FastLapMs)
                .DefaultIfEmpty(0)
                .Min();
            var raced = before.Any(s => PlaceIn(s, result.Transponder) is not null);

            if (previousBest > 0 && result.FastLapMs > 0 && result.FastLapMs < previousBest)
            {
                var by = previousBest - result.FastLapMs;
                earned.Add((new DownTheOrder(result.Transponder, result.Position, EarnedMoment.PersonalBest, 0,
                        linesTonight(result.Transponder), namedThisRace(result.Transponder)),
                    new BoothLine(result.Transponder, name, $"PB, {StatWords.Margin(by)}",
                        $"A personal best for {name}, {StatWords.Margin(by)}.", "after.pb")));
            }
            else if (!raced)
            {
                earned.Add((new DownTheOrder(result.Transponder, result.Position, EarnedMoment.FirstFinish, 0,
                        linesTonight(result.Transponder), namedThisRace(result.Transponder)),
                    new BoothLine(result.Transponder, name, "first finish", $"A first finish for {name}.", "after.first-finish")));
            }
        }

        if (NudgeRules.PickDownTheOrder(earned.Select(e => e.Pick)) is { } picked)
        {
            lines.Add(earned.First(e => ReferenceEquals(e.Pick, picked)).Line);
        }

        // The other PBs down the order, while there's room on the card.
        foreach (var (_, line) in earned.Where(e => e.Line.Shape == "after.pb"))
        {
            if (lines.Count >= CardLines)
            {
                break;
            }

            if (!lines.Contains(line))
            {
                lines.Add(line);
            }
        }

        return lines.Take(CardLines).ToList();
    }

    /// <summary>The first word of a name: "never beaten Jake", not "never beaten Jake Mason".</summary>
    public static string FirstName(string name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        var space = trimmed.IndexOf(' ');
        return space > 0 ? trimmed[..space] : trimmed;
    }

    /// <summary>How far a saved race's start may be from the race on track's and still be that race.</summary>
    public static readonly TimeSpan SameStart = TimeSpan.FromMinutes(2);

    /// <summary>
    /// The saved race that is the one just run: a race (not practice or a
    /// demo) with results, started within two minutes of the race on track.
    /// Null until it has been saved.
    /// </summary>
    /// <remarks>
    /// WHY (2 Dec 2026, lookback on the co-announcer steps): the
    /// after-the-flag card took the newest saved race from the last two
    /// hours. In the moment between the flag and the save, that was the
    /// race before, so the card could give the last heat's winner as this
    /// one's.
    /// </remarks>
    /// <param name="historyNewestFirst">The saved races, newest first (SessionHistoryStore.All).</param>
    /// <param name="raceStartUtc">When the race on track started (RaceTiming.RaceStartUtc), or null.</param>
    public static SessionRecord? TheRaceJustRun(IEnumerable<SessionRecord> historyNewestFirst, DateTime? raceStartUtc) =>
        raceStartUtc is { } start
            ? Races(historyNewestFirst).FirstOrDefault(s => (s.StartedAtUtc - start).Duration() <= SameStart)
            : null;

    private static string OrdinalWord(int n) => n switch
    {
        1 => "first",
        2 => "second",
        3 => "third",
        4 => "fourth",
        5 => "fifth",
        6 => "sixth",
        7 => "seventh",
        8 => "eighth",
        9 => "ninth",
        10 => "tenth",
        _ => NudgeRules.Ordinal(n),
    };
}
