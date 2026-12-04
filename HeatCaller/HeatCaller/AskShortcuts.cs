using System.Text.RegularExpressions;

namespace HeatCaller;

/// <summary>One car in the race as an asked question sees it.</summary>
/// <param name="Transponder">The car's transponder.</param>
/// <param name="Name">The name as the room hears it.</param>
/// <param name="Place">Its place now, from 1.</param>
/// <param name="GapToAheadMs">The gap to the car ahead on the same lap, or null when a lap or more down (or the leader).</param>
/// <param name="BestLapMs">Its best lap this race, or null.</param>
/// <param name="CarNumber">The car number, when the club uses them.</param>
internal sealed record AskCar(string Transponder, string Name, int Place, long? GapToAheadMs, long? BestLapMs, string? CarNumber = null);

/// <summary>The race as it stands when a question is asked.</summary>
/// <param name="Order">The running order, leader first.</param>
/// <param name="TimeLeft">Time left in a timed race, or null.</param>
/// <param name="LapsLeft">Laps left in a race run to a number of laps, or null.</param>
/// <param name="Night">The race coming up and the races run tonight, for the lookups between races (phase 4); null when not known.</param>
internal sealed record AskRace(IReadOnlyList<AskCar> Order, TimeSpan? TimeLeft, int? LapsLeft, AskNight? Night = null)
{
    /// <summary>
    /// The order as the board shows it where places don't count (practice, an
    /// own-clock qualifier): quickest best lap first, cars with no lap yet
    /// last, and no gaps, which only mean something between places.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, co-announcer plan phase 5 lookback, Asher: "it's time
    /// to build the 2.0 plan using the build it skill"): the card stopped
    /// saying places in practice, but a question still got the timing
    /// engine's order (laps, then time), so "who's third?" could name a
    /// different driver from the third on the practice board.
    /// </remarks>
    public static IReadOnlyList<AskCar> ByBestLap(IReadOnlyList<AskCar> order) =>
        order.OrderBy(c => c.BestLapMs is > 0 ? c.BestLapMs.Value : long.MaxValue)
            .Select((c, i) => c with { Place = i + 1, GapToAheadMs = null })
            .ToList();
}

/// <summary>What a question was about, kept for a follow-up.</summary>
internal enum AskKind
{
    WhoIsAt,
    GapBehind,
    FastestLap,
    LapsLeft,
    TimeLeft,
    WhereIs,
}

/// <summary>An answer: the line, what it was about, and the drivers and place in it.</summary>
internal sealed record AskAnswer(string Line, AskKind Kind, IReadOnlyList<string> Drivers, int? Place);

/// <summary>The last question, kept for 30 seconds so "and fourth?" makes sense.</summary>
internal sealed record AskMemory(AskKind Kind, int? Place, IReadOnlyList<string> Drivers, DateTime AtUtc)
{
    /// <summary>How long a question is remembered for a follow-up.</summary>
    public static readonly TimeSpan Lasts = TimeSpan.FromSeconds(30);

    /// <summary>The memory still counts at this moment.</summary>
    public bool StillFresh(DateTime nowUtc) => nowUtc - AtUtc <= Lasts && nowUtc >= AtUtc;

    public static AskMemory Of(AskAnswer answer, DateTime nowUtc) => new(answer.Kind, answer.Place, answer.Drivers, nowUtc);
}

/// <summary>
/// The fast path for asked questions (co-announcer plan, section 7 step 2):
/// the five plain questions an announcer asks most, answered with a fixed
/// sentence from the timing, with no model.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"; plan phase 3 step 2): "gap to second", "who's
/// third", "fastest lap", "laps left" and "time left" are most of what gets
/// asked, and they need an answer inside a second, every time, offline too.
/// A sentence built from the timing can't get a number wrong, so these never
/// go to the brain. Anything else returns null and goes to the brain's
/// lookups. Follow-ups ("and fourth?", "and the gap?") use the last
/// question for 30 seconds.
/// </remarks>
internal static class AskShortcuts
{
    private static readonly string[] PlaceWords =
    {
        "", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth",
        "eleventh", "twelfth", "thirteenth", "fourteenth", "fifteenth", "sixteenth", "seventeenth", "eighteenth", "nineteenth", "twentieth",
    };

    /// <summary>A place in words: "second", "twelfth"; "21st" past twenty.</summary>
    public static string Place(int place) =>
        place > 0 && place < PlaceWords.Length ? PlaceWords[place] : AMainLegs.Ordinal(place);

    /// <summary>The place a question names ("third", "3rd", "P3", "3"), or null.</summary>
    internal static int? PlaceIn(string q)
    {
        for (int i = PlaceWords.Length - 1; i >= 1; i--)
        {
            if (Regex.IsMatch(q, $@"\b{PlaceWords[i]}\b"))
            {
                return i;
            }
        }

        // "Car 7" is a car, not a place.
        if (Regex.Match(q, @"\bp\s?(\d{1,2})\b|(?<!\b(?:car|number|no)\s?)\b(\d{1,2})(?:st|nd|rd|th)?\b(?!\s*(?:seconds?|laps?|minutes?))") is { Success: true } m)
        {
            return int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        if (Regex.IsMatch(q, @"\b(leader|leading|front|lead)\b"))
        {
            return 1;
        }

        return Regex.IsMatch(q, @"\blast\b(?!\s+lap)") ? int.MaxValue : null;
    }

    /// <summary>The question in lower case with the filler taken off.</summary>
    internal static string Plain(string question)
    {
        var q = question.ToLowerInvariant().Replace("’", "'", StringComparison.Ordinal);
        q = Regex.Replace(q, @"[?!.,]", " ");
        q = Regex.Replace(q, @"^\s*(hey\s+)?heatcaller\b", " ");
        q = Regex.Replace(q, @"\b(please|just|um+|uh+|so|ok|okay|tell me|can you tell me|what's|whats|what is)\b", " ");
        return Regex.Replace(q, @"\s+", " ").Trim();
    }

    /// <summary>
    /// The fixed answer to a plain question, or null when it isn't one of
    /// the five (or a follow-up to one) and goes to the brain.
    /// </summary>
    /// <param name="question">The words asked.</param>
    /// <param name="race">The race now.</param>
    /// <param name="memory">The last question, if still fresh.</param>
    /// <param name="namesADriver">
    /// The question names a driver, so "gap" and "who" questions are about
    /// that driver and are left to the name lookups.
    /// </param>
    public static AskAnswer? Answer(string question, AskRace race, AskMemory? memory = null, bool namesADriver = false)
    {
        if (string.IsNullOrWhiteSpace(question))
        {
            return null;
        }

        var q = Plain(question);
        var place = PlaceIn(q);
        if (place == int.MaxValue)
        {
            place = race.Order.Count;
        }

        bool asksGap = Regex.IsMatch(q, @"\b(gap|margin|behind|ahead by|lead by|how far)\b");
        // Anchored, so "Jake's best lap" is left to the name lookups.
        bool asksFastest = Regex.IsMatch(q, @"^(?:the |who has the |who's got the |whos got the |who's got |who has )?(?:fastest|quickest|best) lap\b");
        bool asksLaps = Regex.IsMatch(q, @"\b(laps? (left|to go|remaining)|how many laps)\b");
        bool asksTime = Regex.IsMatch(q, @"\b(time (left|to go|remaining)|how long (left|to go)|how much time|minutes? (left|to go))\b");
        bool asksWho = Regex.IsMatch(q, @"\b(who|who's|whos|who is)\b");

        // A follow-up: "and fourth?", "and the gap?", "what about fifth".
        bool followUp = memory is not null && Regex.IsMatch(q, @"^(and|what about|how about)\b");
        if (followUp && !asksGap && !asksFastest && !asksLaps && !asksTime && !asksWho)
        {
            asksGap = memory!.Kind == AskKind.GapBehind;
            asksWho = memory.Kind is AskKind.WhoIsAt or AskKind.WhereIs;
        }

        if (followUp && asksGap && place is null && memory!.Place is { } p)
        {
            place = p;
        }

        if (asksFastest)
        {
            return Fastest(race);
        }

        if (asksLaps || (asksTime && race.TimeLeft is null && race.LapsLeft is not null))
        {
            return race.LapsLeft is { } laps ? LapsLeft(laps) : race.TimeLeft is { } t ? TimeLeft(t) : null;
        }

        if (asksTime)
        {
            return race.TimeLeft is { } t ? TimeLeft(t) : race.LapsLeft is { } laps ? LapsLeft(laps) : null;
        }

        if (namesADriver)
        {
            return null;
        }

        if (asksGap && place is { } gapPlace)
        {
            return GapBehind(race, gapPlace == 1 ? 2 : gapPlace);
        }

        if (asksWho && place is { } whoPlace)
        {
            return WhoIsAt(race, whoPlace);
        }

        // "And fourth?" after "who's third": who, without the word.
        if (followUp && place is { } bare && memory!.Kind == AskKind.WhoIsAt)
        {
            return WhoIsAt(race, bare);
        }

        return null;
    }

    /// <summary>
    /// The question is about the race on track now (a gap, a place, laps or
    /// time left, the fastest lap), so between races it has no answer.
    /// </summary>
    internal static bool AboutTheRaceNow(string plain) =>
        Regex.IsMatch(plain, @"\b(gap|margin|behind|ahead|how far|laps? (left|to go|remaining)|how many laps|time (left|to go|remaining)|how long|how much time|minutes? (left|to go)|fastest lap|quickest lap|best lap|where's|wheres|where is|leader|leading|lead)\b")
        || (Regex.IsMatch(plain, @"\b(who|who's|whos)\b") && PlaceIn(plain) is not null);

    private static AskAnswer? WhoIsAt(AskRace race, int place)
    {
        var car = race.Order.FirstOrDefault(c => c.Place == place);
        if (car is null)
        {
            return null;
        }

        var line = place == 1 ? $"{car.Name} leads." : $"{car.Name} is {Place(place)}.";
        return new AskAnswer(line, AskKind.WhoIsAt, new[] { car.Transponder }, place);
    }

    /// <summary>"Jake is a second and a half behind Mia, in second." The gap from a place to the car ahead.</summary>
    private static AskAnswer? GapBehind(AskRace race, int place)
    {
        var car = race.Order.FirstOrDefault(c => c.Place == place);
        var ahead = race.Order.FirstOrDefault(c => c.Place == place - 1);
        if (car is null || ahead is null)
        {
            return null;
        }

        var line = car.GapToAheadMs is { } gap
            ? $"{car.Name} is {StatWords.Gap(gap)} behind {ahead.Name}, in {Place(place)}."
            : $"{car.Name}, in {Place(place)}, is a lap or more behind {ahead.Name}.";
        return new AskAnswer(line, AskKind.GapBehind, new[] { car.Transponder, ahead.Transponder }, place);
    }

    private static AskAnswer? Fastest(AskRace race)
    {
        var best = race.Order.Where(c => c.BestLapMs is > 0).OrderBy(c => c.BestLapMs).FirstOrDefault();
        return best is null
            ? null
            : new AskAnswer($"Fastest lap: {best.Name}, {StatWords.LapTime(best.BestLapMs!.Value)}.", AskKind.FastestLap, new[] { best.Transponder }, best.Place);
    }

    /// <summary>The line with a capital letter, for a number in words at the front.</summary>
    internal static string Sentence(string line) =>
        line.Length == 0 ? line : char.ToUpperInvariant(line[0]) + line[1..];

    // WHY (3 Dec 2026, review of phase 3): no laps left means the leader
    // has finished, but it was said as "Last lap."; and a clock at nought
    // said "Under ten seconds left." when time was up.
    private static AskAnswer LapsLeft(int laps) => new(
        laps <= 0 ? "The leader's finished." : laps == 1 ? "One lap to go." : Sentence($"{StatWords.Number(laps)} laps to go."),
        AskKind.LapsLeft, Array.Empty<string>(), null);

    private static AskAnswer TimeLeft(TimeSpan left)
    {
        // Rounded down, as a clock reads: "a minute twenty" is still under it.
        int minutes = (int)left.TotalMinutes;
        int seconds = left.Seconds / 10 * 10;
        string line = (minutes, seconds) switch
        {
            (0, 0) when left <= TimeSpan.Zero => "Time's up.",
            (0, 0) => "Under ten seconds left.",
            (0, _) => $"{StatWords.Number(seconds)} seconds left.",
            (1, 0) => "A minute left.",
            (1, _) => $"A minute {StatWords.Number(seconds)} left.",
            (_, 0) => $"{StatWords.Number(minutes)} minutes left.",
            _ => $"{StatWords.Number(minutes)} minutes {StatWords.Number(seconds)} left.",
        };

        return new AskAnswer(Sentence(line), AskKind.TimeLeft, Array.Empty<string>(), null);
    }
}

/// <summary>
/// A follow-up sent to the brain with the question before it, so "and
/// second?" or "has he ever beaten Tom?" can be worked out.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, lookback of the phase 4 plan): the follow-up memory
/// (AskMemory) is written only for the fixed answers, so "and second?"
/// after a brain answer had nothing to follow, and "him" named nobody. The
/// relay's rules say to use the earlier question only to tell who or what
/// a follow-up means. Kept inside the relay's 300 characters: when both
/// don't fit, the question goes alone.
/// </remarks>
internal static class AskFollowUps
{
    private static readonly Regex FollowUp = new(
        @"^\s*(?:and|what about|how about)\b|\b(?:he|she|him|her|his|hers|they|them|their)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Whether a question leans on the one before it.</summary>
    public static bool IsFollowUp(string question) => FollowUp.IsMatch(question);

    /// <summary>
    /// The question, followed by "Earlier question: ..." when it is a
    /// follow-up to one asked within 30 seconds and both fit; otherwise
    /// the question as it was.
    /// </summary>
    public static string WithContext(string question, (string Question, DateTime AtUtc)? earlier, DateTime nowUtc)
    {
        if (earlier is not { } before
            || !IsFollowUp(question)
            || nowUtc < before.AtUtc
            || nowUtc - before.AtUtc > AskMemory.Lasts
            || string.Equals(before.Question.Trim(), question.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return question;
        }

        var joined = $"{question.Trim()}\nEarlier question: {before.Question.Trim()}";
        return joined.Length <= AskBrain.MaxQuestionChars ? joined : question;
    }
}
