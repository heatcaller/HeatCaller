namespace HeatCaller;

/// <summary>A lookup the relay's model picked, checked by the relay against the names sent.</summary>
/// <param name="Tool">where_is, gap_between, best_lap, who_is_at, head_to_head or race_state.</param>
/// <param name="DriverA">The driver (or the first of two), as sent.</param>
/// <param name="DriverB">The second driver, for the lookups about two.</param>
/// <param name="Place">The place, for who_is_at.</param>
internal sealed record AskPick(string Tool, string? DriverA = null, string? DriverB = null, int? Place = null);

/// <summary>What the relay's first leg said.</summary>
internal enum AskPickOutcome
{
    /// <summary>Lookups to run.</summary>
    Picks,

    /// <summary>None of the lookups answers it.</summary>
    CantAnswer,

    /// <summary>The relay has no brain, or the club's plan doesn't include it.</summary>
    NotOn,

    /// <summary>The relay or the model couldn't be reached or failed.</summary>
    Failed,

    /// <summary>The club's lines for the month are used up, so no line could be written.</summary>
    MonthSpent,

    /// <summary>The club has asked the day's questions; the month is untouched.</summary>
    DaySpent,

    /// <summary>The relay was already working on two things for the club; worth one more try.</summary>
    Busy,
}

/// <summary>The first leg's answer.</summary>
internal sealed record AskPicked(AskPickOutcome Outcome, IReadOnlyList<AskPick> Picks)
{
    public static AskPicked Of(AskPickOutcome outcome) => new(outcome, Array.Empty<AskPick>());
}

/// <summary>A brain answer: the line and the facts it was written from, or the failure line to give instead.</summary>
/// <param name="Line">The line written, or the failure words.</param>
/// <param name="Facts">The facts the lookups found, which every figure in the line must come from.</param>
/// <param name="Failed">The line is a failure line, not an answer.</param>
/// <param name="RoomSafe">Every figure in the line is in the facts: it may go to the room.</param>
internal sealed record AskBrainAnswer(string Line, string Facts, bool Failed, bool RoomSafe);

/// <summary>
/// A question the fixed answers don't cover (co-announcer plan, phase 3
/// step 3): the relay's model picks lookups, this PC runs them on its own
/// timing and history, and the model writes one line from what they found.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): the model never works out a figure. It only
/// picks which lookups answer the question; the lookups are this PC's own
/// sums; and the line it writes from their facts goes to the room only if
/// every figure in it is one of those facts (CommentaryNumberCheck, the
/// check AI commentary uses). A line that fails the check still reaches the
/// announcer privately, so they can judge it. Each leg has its own time
/// limit, so a slow relay answers "can't reach" rather than late.
/// </remarks>
internal static class AskBrain
{
    /// <summary>The rules for the second leg's line.</summary>
    public const string AnswerRules =
        "You are HeatCaller, the co-announcer at a radio-controlled car race. The announcer asked a question and the timing has answered it. " +
        "Say the answer to the room in one short sentence, under twenty words, calm and plain. " +
        "Use only the facts given: every name and every figure in your sentence must be in them, said the way they are written there. " +
        "Never add a figure, a reason, a prediction or an opinion. If the facts don't answer the question, say only: I don't know that one.";

    /// <summary>How long each leg may take.</summary>
    public static readonly TimeSpan LegLimit = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Runs the two legs. <paramref name="pick"/> and <paramref name="write"/>
    /// are the relay's; they are passed in so this can be tested without one.
    /// </summary>
    /// <param name="question">The words asked.</param>
    /// <param name="race">The race on track now.</param>
    /// <param name="entries">Tonight's drivers.</param>
    /// <param name="history">The club's saved races, for head-to-heads.</param>
    /// <param name="pick">The first leg: the question and the names, to the lookups picked.</param>
    /// <param name="write">The second leg: the rules and the facts, to one line (null when nothing came back).</param>
    /// <param name="cancel">Stops both.</param>
    /// <param name="monthSpent">Whether the month's lines ran out, asked when the second leg brings nothing back.</param>
    public static async Task<AskBrainAnswer> AnswerAsync(
        string question,
        AskRace race,
        IReadOnlyList<AskEntry> entries,
        IReadOnlyList<SessionRecord> history,
        Func<string, IReadOnlyList<string>, CancellationToken, Task<AskPicked>> pick,
        Func<string, string, CancellationToken, Task<string?>> write,
        CancellationToken cancel,
        Func<bool>? monthSpent = null)
    {
        // WHY (3 Dec 2026, co-announcer plan phase 4): a driver who raced
        // earlier tonight but isn't on a grid still to run can be asked about
        // between races ("how did Jake do tonight?"), so the night's names
        // go too. A junior taken out shows as "a junior driver", never sent.
        var names = entries.Select(e => e.Name)
            .Concat(race.Night?.Names() ?? Enumerable.Empty<string>())
            .Where(n => !string.IsNullOrWhiteSpace(n) && n != JuniorStandIn)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxNames) // the relay refuses more (lookback of the phase 4 build); tonight's grids come first
            .ToList();

        // WHY (3 Dec 2026, review of phase 3): the relay refuses a question
        // with no names in it, and one past 300 characters, and the human
        // was told "can't reach". Both are answered here instead.
        if (question.Length > MaxQuestionChars)
        {
            return Failure(AskFailures.TooLong);
        }

        if (names.Count == 0)
        {
            return Failure(race.Order.Count > 0 && race.Order.All(c => c.Name == JuniorStandIn) ? AskFailures.JuniorsStayHere : AskFailures.DontKnowThat);
        }

        var started = DateTime.UtcNow;
        AskPicked picked = await PickAsync().ConfigureAwait(false);

        // WHY (3 Dec 2026, review of phase 3): "busy" means the relay was
        // already doing two things for the club - a moment later it usually
        // isn't. One more try, if there's time left in the leg.
        if (picked.Outcome == AskPickOutcome.Busy && DateTime.UtcNow - started < LegLimit / 2)
        {
            try
            {
                await Task.Delay(BusyRetryAfter, cancel).ConfigureAwait(false);
                picked = await PickAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                picked = AskPicked.Of(AskPickOutcome.Failed);
            }
        }

        switch (picked.Outcome)
        {
            case AskPickOutcome.NotOn:
                return Failure(AskFailures.BasicsOffline);
            case AskPickOutcome.Failed or AskPickOutcome.Busy:
                return Failure(AskFailures.CantReachTheVoiceService);
            case AskPickOutcome.DaySpent:
                return Failure(AskFailures.DayUsedUp);
            case AskPickOutcome.CantAnswer:
                return Failure(AskFailures.DontKnowThat);
            case AskPickOutcome.MonthSpent:
                return Failure(AskFailures.MonthUsedUp);
        }

        var facts = Facts(picked.Picks, race, entries, history);
        if (facts.Length == 0)
        {
            return Failure(AskFailures.DontKnowThat);
        }

        string? line;
        try
        {
            using var leg = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            leg.CancelAfter(LegLimit);
            line = await write(AnswerRules, $"Question: {question}\n<facts>\n{facts}\n</facts>", leg.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            line = null;
        }

        if (string.IsNullOrWhiteSpace(line))
        {
            // The month ran out between the legs (review of phase 3): say so, not "can't reach".
            return Failure(monthSpent?.Invoke() == true ? AskFailures.MonthUsedUp : AskFailures.CantReachTheVoiceService);
        }

        line = line.Trim();
        if (line.Replace('’', '\'').Contains("don't know that one", StringComparison.OrdinalIgnoreCase))
        {
            return Failure(AskFailures.DontKnowThat);
        }

        // WHY (2 Dec 2026, review of phase 3): "a junior driver" is how a
        // junior is sent with their name kept on this PC - true, but not a
        // line for the room, which knows who it is.
        var roomSafe = CommentaryNumberCheck.Unsupported(line, facts) is null
                       && UnknownName(line, facts, names) is null
                       && !line.Contains(JuniorStandIn, StringComparison.OrdinalIgnoreCase);
        return new AskBrainAnswer(line, facts, Failed: false, RoomSafe: roomSafe);

        AskBrainAnswer Failure(string words) => new(words, string.Empty, Failed: true, RoomSafe: false);

        async Task<AskPicked> PickAsync()
        {
            try
            {
                using var leg = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                leg.CancelAfter(LegLimit);
                return await pick(question, names, leg.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                return AskPicked.Of(AskPickOutcome.Failed);
            }
        }
    }

    /// <summary>The most names the relay takes with a question (ASK_MAX_NAMES).</summary>
    internal const int MaxNames = 80;

    /// <summary>The longest question the relay takes.</summary>
    internal const int MaxQuestionChars = 300;

    /// <summary>How long to wait before asking again when the relay was busy.</summary>
    internal static readonly TimeSpan BusyRetryAfter = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// A driver's name in the line that isn't in the facts - one of tonight's
    /// names the lookups never found, so the model brought it in - or null.
    /// </summary>
    internal static string? UnknownName(string line, string facts, IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            foreach (var part in name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length > 1))
            {
                if (WholeWord(line, part) && !WholeWord(facts, part))
                {
                    return name;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a question names one of these juniors, by any part of their
    /// name - or a word that sounds like one, as speech to text may have
    /// written it ("Mya" for Mia).
    /// </summary>
    /// <remarks>
    /// WHY (2 Dec 2026, review of phase 3): a whole-word match let a
    /// misheard junior's name go to the relay as it was heard.
    /// </remarks>
    internal static bool NamesAJunior(string question, IEnumerable<string> juniorNames) =>
        AskNames.Mentions(question, juniorNames);

    /// <summary>
    /// The race and the names with every junior taken out: their entries
    /// dropped, and their cars kept in the order (so places and gaps stay
    /// right) under "a junior driver", which no lookup can be asked about.
    /// </summary>
    internal static (AskRace Race, IReadOnlyList<AskEntry> Entries) WithoutJuniors(AskRace race, IReadOnlyList<AskEntry> entries, Func<string, bool> isJunior) =>
        (race with
        {
            Order = race.Order.Select(c => isJunior(c.Transponder) ? c with { Name = JuniorStandIn } : c).ToList(),
            Night = race.Night?.WithoutJuniors(isJunior),
        },
         entries.Where(e => !isJunior(e.Transponder)).ToList());

    /// <summary>What a junior is called in anything sent to the relay with "Offline voices for juniors" on.</summary>
    internal const string JuniorStandIn = "a junior driver";

    private static bool WholeWord(string text, string word) =>
        System.Text.RegularExpressions.Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}']){System.Text.RegularExpressions.Regex.Escape(word)}(?![\p{{L}}\p{{N}}])", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>
    /// What the picked lookups find, one fact a line, with each figure as a
    /// number and in the words HeatCaller says it. Empty when none of them
    /// found anything.
    /// </summary>
    internal static string Facts(IReadOnlyList<AskPick> picks, AskRace race, IReadOnlyList<AskEntry> entries, IReadOnlyList<SessionRecord> history)
    {
        var lines = new List<string>();
        AskCar? Car(string? name) => name is null
            ? null
            : race.Order.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        string? Transponder(string? name) => name is null
            ? null
            : entries.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase))?.Transponder;

        foreach (var p in picks)
        {
            switch (p.Tool)
            {
                case "where_is" when Car(p.DriverA) is { } car:
                    lines.Add(WhereIs(car, race));
                    break;

                case "where_is":
                    lines.Add($"{p.DriverA} isn't in the race on track.");
                    break;

                case "who_is_at" when p.Place is { } place:
                    lines.Add(race.Order.FirstOrDefault(c => c.Place == place) is { } at
                        ? WhereIs(at, race)
                        : $"Nobody is in place {place}; there are {race.Order.Count} cars.");
                    break;

                case "best_lap" when Car(p.DriverA) is { } car:
                    lines.Add(car.BestLapMs is { } ms
                        ? $"{car.Name}'s best lap this race: {ms / 1000.0:0.000} seconds (said \"{StatWords.LapTime(ms)}\")."
                        : $"{car.Name} hasn't set a lap time yet this race.");
                    break;

                case "gap_between" when Car(p.DriverA) is { } a && Car(p.DriverB) is { } b:
                    lines.Add(Gap(a, b, race));
                    break;

                case "head_to_head" when Transponder(p.DriverA) is { } ta && Transponder(p.DriverB) is { } tb:
                    var (together, aAhead) = BoothStories.HeadToHead(BoothStories.Races(history).ToList(), ta, tb);
                    lines.Add(together == 0
                        ? $"{p.DriverA} and {p.DriverB} haven't raced each other in the club's saved races."
                        : $"{p.DriverA} and {p.DriverB} have raced each other {together} times; {p.DriverA} finished ahead {aAhead} times and {p.DriverB} {together - aAhead} times.");
                    break;

                // WHY (3 Dec 2026, co-announcer plan phase 4): the lookups for
                // chatting between races - the race coming up, the one just
                // run, and one driver's night since 6am.
                case "next_race":
                    lines.Add(race.Night?.Next is { } next
                        ? $"Next race: {next.Title}. Grid, pole first: {string.Join(", ", next.Grid.Select((e, i) => $"{i + 1}. {e.Name}"))}."
                        : "No race is lined up next.");
                    break;

                case "last_result":
                    lines.Add(race.Night?.Tonight.LastOrDefault() is { } last
                        ? $"Last race: {last.Title}. Finish: {string.Join("; ", last.Finish.Take(AskNight.MostFinishers).Select(Finished))}."
                        : "No race has finished tonight yet.");
                    break;

                case "driver_tonight" when p.DriverA is { } driver:
                    var mine = (race.Night?.Tonight ?? Array.Empty<AskRaceRun>())
                        .Select(run => (run, finish: run.Finish.FirstOrDefault(f => string.Equals(f.Name, driver, StringComparison.OrdinalIgnoreCase))))
                        .Where(x => x.finish is not null)
                        .ToList();
                    lines.Add(mine.Count == 0
                        ? $"{driver} hasn't raced tonight."
                        : $"{driver} tonight: {string.Join("; ", mine.Select(x => $"{x.run.Title}, {AMainLegs.Ordinal(x.finish!.Place)} of {x.run.Finish.Count}{BestLap(x.finish.BestLapMs)}"))}.");
                    break;

                case "race_state":
                    if (race.Order.FirstOrDefault(c => c.Place == 1) is { } leader)
                    {
                        lines.Add($"{leader.Name} leads.");
                    }

                    if (race.TimeLeft is { } left)
                    {
                        lines.Add($"Time left: {(int)left.TotalMinutes} minutes {left.Seconds} seconds.");
                    }

                    if (race.LapsLeft is { } laps)
                    {
                        lines.Add($"Laps left: {laps}.");
                    }

                    if (race.Order.Where(c => c.BestLapMs is > 0).OrderBy(c => c.BestLapMs).FirstOrDefault() is { } quickest)
                    {
                        lines.Add($"Fastest lap so far: {quickest.Name}, {quickest.BestLapMs!.Value / 1000.0:0.000} seconds (said \"{StatWords.LapTime(quickest.BestLapMs.Value)}\").");
                    }

                    break;
            }
        }

        return string.Join("\n", lines.Distinct());
    }

    private static string Finished(AskFinish f) =>
        $"{AMainLegs.Ordinal(f.Place)} {f.Name} ({f.Laps} laps{BestLap(f.BestLapMs)})";

    private static string BestLap(long? ms) =>
        ms is { } best ? $", best lap {best / 1000.0:0.000} seconds (said \"{StatWords.LapTime(best)}\")" : string.Empty;

    private static string WhereIs(AskCar car, AskRace race)
    {
        var ahead = race.Order.FirstOrDefault(c => c.Place == car.Place - 1);
        return car.Place == 1
            ? $"{car.Name} is 1st, leading."
            : ahead is not null && car.GapToAheadMs is { } gap
                ? $"{car.Name} is {AMainLegs.Ordinal(car.Place)}, {gap / 1000.0:0.0} seconds behind {ahead.Name} (said \"{StatWords.Gap(gap)}\")."
                : $"{car.Name} is {AMainLegs.Ordinal(car.Place)}.";
    }

    private static string Gap(AskCar a, AskCar b, AskRace race)
    {
        var (front, back) = a.Place < b.Place ? (a, b) : (b, a);
        long total = 0;
        foreach (var car in race.Order.Where(c => c.Place > front.Place && c.Place <= back.Place))
        {
            if (car.GapToAheadMs is not { } g)
            {
                return $"{back.Name} is a lap or more behind {front.Name}.";
            }

            total += g;
        }

        return $"{back.Name} ({AMainLegs.Ordinal(back.Place)}) is {total / 1000.0:0.0} seconds behind {front.Name} ({AMainLegs.Ordinal(front.Place)}) (said \"{StatWords.Gap(total)}\").";
    }
}
