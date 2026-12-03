using System.Text.RegularExpressions;

namespace HeatCaller;

/// <summary>Where an answer goes.</summary>
internal enum AskTo
{
    /// <summary>Said to the room in the co-host's voice.</summary>
    Room,

    /// <summary>Said in the announcer's ear only.</summary>
    Ear,

    /// <summary>Shown on the Announcer window's card only.</summary>
    Card,
}

/// <summary>What asking came to: the answer and where it goes, or a failure line.</summary>
/// <param name="Line">What is said or shown.</param>
/// <param name="To">Where it goes.</param>
/// <param name="Answer">The answer, when there is one (for the follow-up memory).</param>
/// <param name="ForTheBrain">The question has no fixed answer and goes to the brain's lookups.</param>
internal sealed record AskResult(string Line, AskTo To, AskAnswer? Answer, bool ForTheBrain = false);

/// <summary>The words for when asking goes wrong. Never silence.</summary>
internal static class AskFailures
{
    public const string DidntCatchThat = "Didn't catch that.";

    public const string CantReachTheVoiceService = "Can't reach the voice service.";

    public const string BasicsOffline = "I can only do the basics offline.";

    public const string NoRaceOn = "There's no race on to ask about.";

    public const string DontKnowWho = "I don't know who that is.";

    public const string DontKnowThat = "I don't know that one.";

    /// <summary>The club's relay lines for the month are used up.</summary>
    public const string MonthUsedUp = "This month's relay lines are used up.";
}

/// <summary>
/// The whole of answering a typed (or heard) question without the model
/// (co-announcer plan, section 7 and phase 3 step 2): the fast path, the
/// lookups that only need a name, the follow-up memory, and where the answer
/// goes.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): a box on the Announcer window takes a typed
/// question, so asking works before there is a mic, and the same chain runs
/// on the words talkback hears later. A name that isn't sure never reaches
/// the room; nothing goes to the room in the parts of the race that are the
/// human's; and when there's no answer, the failure says so.
/// </remarks>
internal static class AskChain
{
    /// <summary>Answers a question, or says it's for the brain.</summary>
    /// <param name="question">The words asked.</param>
    /// <param name="race">The race now, or null between races.</param>
    /// <param name="entries">Tonight's drivers, for names.</param>
    /// <param name="memory">The last question, if still fresh.</param>
    /// <param name="room">What the booth may say to the room now.</param>
    /// <param name="earReady">The ear is picked and usable.</param>
    /// <param name="askedForEar">The human asked for the ear only ("just me").</param>
    public static AskResult Answer(string question, AskRace? race, IReadOnlyList<AskEntry> entries, AskMemory? memory,
        RoomRole room, bool earReady, bool askedForEar = false)
    {
        AskTo Private() => earReady ? AskTo.Ear : AskTo.Card;

        if (string.IsNullOrWhiteSpace(question) || AskShortcuts.Plain(question).Length == 0)
        {
            return new AskResult(AskFailures.DidntCatchThat, Private(), null);
        }

        askedForEar |= Regex.IsMatch(question, @"\b(just me|only me|in my ear)\b", RegexOptions.IgnoreCase);

        if (race is null || race.Order.Count == 0)
        {
            return new AskResult(AskFailures.NoRaceOn, Private(), null);
        }

        AskNameMatch? unsure = null;
        var answer = AskShortcuts.Answer(question, race, memory) ?? Named(question, race, entries, memory, out unsure);

        if (unsure is not null)
        {
            // A name heard but not sure: asked back in the ear, never guessed at the room.
            return new AskResult(AskNames.DidYouMean(unsure, entries), Private(), null);
        }

        if (answer is null)
        {
            return new AskResult(string.Empty, Private(), null, ForTheBrain: true);
        }

        return new AskResult(answer.Line, To(room, earReady, askedForEar), answer);
    }

    /// <summary>
    /// Whether a room answer is kept from the room: Quiet is on, the booth
    /// rules keep the line out, or it names a driver nobody has checked by
    /// ear. A kept-back answer goes to the ear, or the card, instead.
    /// </summary>
    public static bool KeptFromTheRoom(bool quiet, bool lineAllowed, int namesNotChecked) =>
        quiet || !lineAllowed || namesNotChecked > 0;

    /// <summary>
    /// Where an answer goes: the room unless the human asked for the ear,
    /// or the race is in a part that is the human's.
    /// </summary>
    public static AskTo To(RoomRole room, bool earReady, bool askedForEar)
    {
        bool roomMayHear = room is RoomRole.OnlyWhenAsked or RoomRole.OneStatIfGap or RoomRole.GapsAndPace
            or RoomRole.FramingThenDownTheOrder or RoomRole.ClubSegments;
        return !askedForEar && roomMayHear ? AskTo.Room : earReady ? AskTo.Ear : AskTo.Card;
    }

    /// <summary>
    /// The questions that need only a name: "where's Mia", "gap between Mia
    /// and Jake", "Mia's best lap", and "what about him" after one of them.
    /// </summary>
    private static AskAnswer? Named(string question, AskRace race, IReadOnlyList<AskEntry> entries, AskMemory? memory, out AskNameMatch? unsure)
    {
        unsure = null;
        var q = AskShortcuts.Plain(question);
        var cars = race.Order.ToDictionary(c => c.Transponder, StringComparer.OrdinalIgnoreCase);

        AskCar? Car(string words, out AskNameMatch? notSure)
        {
            notSure = null;
            if (Regex.IsMatch(words, @"^(him|her|them|that driver|they)$") && memory?.Drivers.Count > 0
                && cars.TryGetValue(memory.Drivers[0], out var remembered))
            {
                return remembered;
            }

            var match = AskNames.Match(words, entries);
            if (match is null)
            {
                return null;
            }

            if (!match.Trusted)
            {
                notSure = match;
                return null;
            }

            return cars.TryGetValue(match.Transponder, out var car) ? car : null;
        }

        // "gap between Mia and Jake", "how far is Mia behind Jake"
        if (Regex.Match(q, @"\b(?:gap|how far)\b.*?\b(?:between|is)\s+(.+?)\s+(?:and|behind|from|to)\s+(.+)$") is { Success: true } two)
        {
            var a = Car(two.Groups[1].Value, out var na);
            var b = Car(two.Groups[2].Value, out var nb);
            unsure = na ?? nb;
            return a is null || b is null ? null : GapBetween(a, b, race);
        }

        // "where's Mia", "where is Mia", "what about him"
        if (Regex.Match(q, @"^(?:where's|wheres|where is|where|and|what about|how about|how's|hows|how is)\s+(.+?)(?:\s+doing)?$") is { Success: true } one)
        {
            var car = Car(one.Groups[1].Value, out unsure);
            return car is null ? null : WhereIs(car, race);
        }

        // "Mia's best lap"
        if (Regex.Match(q, @"^(.+?)'?s? (?:best|fastest|quickest) lap$") is { Success: true } best)
        {
            var car = Car(best.Groups[1].Value, out unsure);
            return car?.BestLapMs is { } ms
                ? new AskAnswer($"{car.Name}'s best is {StatWords.ALapTime(ms)}.", AskKind.FastestLap, new[] { car.Transponder }, car.Place)
                : null;
        }

        return null;
    }

    private static AskAnswer WhereIs(AskCar car, AskRace race)
    {
        var ahead = race.Order.FirstOrDefault(c => c.Place == car.Place - 1);
        var line = car.Place == 1
            ? $"{car.Name} leads."
            : ahead is not null && car.GapToAheadMs is { } gap
                ? $"{car.Name} is {AskShortcuts.Place(car.Place)}, {StatWords.Gap(gap)} behind {ahead.Name}."
                : $"{car.Name} is {AskShortcuts.Place(car.Place)}.";
        return new AskAnswer(line, AskKind.WhereIs, new[] { car.Transponder }, car.Place);
    }

    /// <summary>The gap between two cars, added up from the gaps between the places in between.</summary>
    private static AskAnswer? GapBetween(AskCar a, AskCar b, AskRace race)
    {
        var (front, back) = a.Place < b.Place ? (a, b) : (b, a);
        if (front.Transponder == back.Transponder)
        {
            return null;
        }

        long total = 0;
        foreach (var car in race.Order.Where(c => c.Place > front.Place && c.Place <= back.Place))
        {
            if (car.GapToAheadMs is not { } g)
            {
                return new AskAnswer($"{back.Name} is a lap or more behind {front.Name}.", AskKind.GapBehind,
                    new[] { back.Transponder, front.Transponder }, back.Place);
            }

            total += g;
        }

        return new AskAnswer($"{back.Name} is {StatWords.Gap(total)} behind {front.Name}.", AskKind.GapBehind,
            new[] { back.Transponder, front.Transponder }, back.Place);
    }
}
