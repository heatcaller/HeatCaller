namespace HeatCaller;

/// <summary>
/// What the co-announcer says to the room on its own, and when
/// (plans/co-announcer-plan.md, sections 4 and 6): one number in a pause
/// mid-race, one framing line after the flag and then the moment down the
/// order - only with the Co-announcer switch on, which it is not by default.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "proceed from step to step"; plan step 5): the
/// cards are for whoever is on the mic, and a club may want the second
/// voice in the room as well. Asher decided its name is "HeatCaller". The
/// room lines are off until the club turns them on, never in the start, the
/// last minute, a caution, a red flag or the finish (BoothRoles), never over
/// the announcer, and never the finish call itself - that stays with the
/// announcer's voice, whatever the switch says.
/// </remarks>
internal static class BoothRoomLines
{
    /// <summary>What the co-announcer is called, to the room and on screen.</summary>
    public const string Name = "HeatCaller";

    /// <summary>No more than one co-announcer line to the room in this long.</summary>
    public static readonly TimeSpan LeastGap = TimeSpan.FromSeconds(20);

    /// <summary>The PA has to have been quiet this long: a pause, not a breath.</summary>
    public static readonly TimeSpan QuietFor = TimeSpan.FromSeconds(3);

    /// <summary>A gap this close between two cars is worth a line mid-race.</summary>
    public const long CloseGapMs = 1000;

    /// <summary>
    /// The co-announcer's delivery: calmer than the announcer's race calls,
    /// so the two voices are told apart by more than the voice
    /// (ElevenLabs stability up, style down).
    /// </summary>
    public static readonly (double Stability, double Style) CalmDelivery = (0.7, 0.1);

    /// <summary>
    /// The line as HeatCaller says it: each driver's name as the announcer
    /// says it (the Announcer name on the profile), the full name and, where
    /// only one driver on file goes by it, the first name. Screens keep the
    /// line as written.
    /// </summary>
    /// <param name="line">The line as written, with driver names.</param>
    /// <param name="drivers">Every driver on file: the driver name and the Announcer name ("" for none).</param>
    /// <remarks>
    /// WHY (2 Dec 2026, lookback review): the booth's lines are written with
    /// driver names and nothing put the Announcer name in, so HeatCaller said
    /// "Jacques" where the name marked heard right in Check Names was "Zhock".
    /// The race calls and AI lines already say the Announcer name.
    /// </remarks>
    public static string AsSpoken(string line, IEnumerable<(string Driver, string Spoken)> drivers)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return line;
        }

        var all = drivers
            .Select(d => (Driver: AnnouncementService.SingleSpaced(d.Driver), Spoken: AnnouncementService.SingleSpaced(d.Spoken)))
            .Where(d => d.Driver.Length > 0)
            .Distinct()
            .ToList();

        var respelt = all
            .Where(d => d.Spoken.Length > 0 && !string.Equals(d.Driver, d.Spoken, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var text = line;

        foreach (var d in respelt.OrderByDescending(d => d.Driver.Length))
        {
            text = ReplaceWholeName(text, d.Driver, d.Spoken);
        }

        var goBy = all
            .GroupBy(d => BoothStories.FirstName(d.Driver), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        foreach (var d in respelt)
        {
            var first = BoothStories.FirstName(d.Driver);
            var spokenFirst = BoothStories.FirstName(d.Spoken);

            if (first.Length > 0 && goBy.TryGetValue(first, out var count) && count == 1
                && !string.Equals(first, spokenFirst, StringComparison.OrdinalIgnoreCase))
            {
                text = ReplaceWholeName(text, first, spokenFirst);
            }
        }

        return text;
    }

    private static string ReplaceWholeName(string text, string name, string with) =>
        System.Text.RegularExpressions.Regex.Replace(
            text,
            $@"(?<![\p{{L}}\p{{N}}]){System.Text.RegularExpressions.Regex.Escape(name)}(?![\p{{L}}\p{{N}}])",
            with.Replace("$", "$$"),
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>A line of HeatCaller's has to start this soon after it was picked, or it is dropped.</summary>
    public static readonly TimeSpan SayWithin = TimeSpan.FromSeconds(6);

    /// <summary>
    /// The freshness stamp a HeatCaller line goes out with, from the race as
    /// it is <paramref name="now"/>: dropped unsaid once
    /// <see cref="SayWithin"/> has gone, the lead has changed, the leader has
    /// started another lap, or the race is over or reset.
    /// </summary>
    /// <remarks>
    /// WHY (2 Dec 2026, lookback on the co-announcer steps; Asher's rule:
    /// trust over chatter): a room line was checked when it was picked and
    /// never again. Queued behind a long call, "two tenths between them"
    /// could be heard a lap later with the cars apart, or after the last
    /// minute began, when HeatCaller is meant to be silent (MaySpeak also
    /// stops race lines SayWithin before it). It now carries the same stamp
    /// an AI line does, which the voice queue checks as it is queued, while it
    /// waits and as it comes off. A new fastest lap or a lap taken off drops
    /// it too: "fastest lap so far, Mia" must not be heard after Jake has
    /// gone quicker, and a gap line lost to that is only a line unsaid.
    /// </remarks>
    public static RaceFactsStamp Stamp(RaceFactsStamp now) => now with
    {
        SayByMs = now.AtMs + (long)SayWithin.TotalMilliseconds,
        LeaderLapsAllowed = 1,
        LeadMatters = true,
        LapTimesMatter = true,
        FromTemplate = false,
    };

    /// <summary>
    /// True when the co-announcer may say a line of its own now: the switch
    /// on, a part of the race that gives it the room, nobody else talking for
    /// a few seconds, and its last line long enough ago.
    /// </summary>
    /// <param name="switchOn">The Co-announcer switch (AppSettings.CoAnnouncerTalksToRoom).</param>
    /// <param name="role">What the booth may do now (BoothRoles).</param>
    /// <param name="floorBusy">A broadcast segment holds the floor (ShowFloor.Busy).</param>
    /// <param name="paQuietSinceUtc">When the PA last went quiet; null while something is being said.</param>
    /// <param name="lastRoomLineUtc">When the co-announcer last spoke to the room, or null.</param>
    /// <param name="nowUtc">Now.</param>
    /// <param name="timeLeft">
    /// Time left in a timed race, or null. WHY (2 Dec 2026, lookback review):
    /// a line picked at 1:02 to go could still be starting inside the last
    /// minute, which is the human's. A race line now needs the whole of
    /// <see cref="SayWithin"/> before the last minute begins.
    /// </param>
    /// <param name="humanTalking">
    /// The human at the mic is talking, as the mic hears it (phase 2). WHY
    /// (2 Dec 2026, Asher: "Start the next phase ... without seeking
    /// approval"): the PA's own quiet only knew about HeatCaller's voice, so a
    /// line could start over the human. No line of its own while they talk.
    /// </param>
    /// <param name="humanQuietSinceUtc">When the human last stopped talking, or null with no mic: they need the same few seconds of quiet as the PA.</param>
    public static bool MaySpeak(bool switchOn, BoothRole role, bool floorBusy, DateTime? paQuietSinceUtc, DateTime? lastRoomLineUtc, DateTime nowUtc,
        TimeSpan? timeLeft = null, bool humanTalking = false, DateTime? humanQuietSinceUtc = null) =>
        switchOn
        && !humanTalking
        && (humanQuietSinceUtc is not { } humanQuiet || nowUtc - humanQuiet >= QuietFor)
        && role.Room is RoomRole.GapsAndPace or RoomRole.OneStatIfGap or RoomRole.FramingThenDownTheOrder
        && !(role.Room is RoomRole.GapsAndPace or RoomRole.OneStatIfGap
             && timeLeft is { } left && left <= BoothRoles.ClosingTime + SayWithin)
        && !floorBusy
        && paQuietSinceUtc is { } quiet && nowUtc - quiet >= QuietFor
        && (lastRoomLineUtc is not { } last || nowUtc - last >= LeastGap);

    /// <summary>
    /// The line for a pause in the race: the closest fight on the same lap,
    /// under a second ("Mia and Jake, four tenths apart."); mid-race, with no
    /// fight, who has the fastest lap. One number, short enough for the
    /// part of the race, a line not already said this race - or null.
    /// </summary>
    /// <param name="role">What the booth may do now.</param>
    /// <param name="order">The running order, with the gap to the car ahead.</param>
    /// <param name="nameOf">The name as the room hears it.</param>
    /// <param name="fastest">Who has the race's fastest lap and what it is, or null.</param>
    /// <param name="saidThisRace">Keys of the lines the co-announcer has said this race.</param>
    public static (string Key, string Line)? InThePause(
        BoothRole role,
        IReadOnlyList<BoothCar> order,
        Func<string, string> nameOf,
        (string Transponder, long LapMs)? fastest,
        IReadOnlySet<string> saidThisRace)
    {
        if (role.Room is not (RoomRole.GapsAndPace or RoomRole.OneStatIfGap))
        {
            return null;
        }

        // The settling laps get one stat in all (2 Dec 2026, replay harness:
        // it said two). Nothing else is said to the room before them, so any
        // line already said this race was that one.
        if (role.Room == RoomRole.OneStatIfGap && saidThisRace.Count > 0)
        {
            return null;
        }

        var fight = order
            .Where(c => c.Position > 1 && c.GapAheadMs is { } gap && gap < CloseGapMs)
            .OrderBy(c => c.GapAheadMs)
            .FirstOrDefault();

        if (fight.Transponder is not null && order.FirstOrDefault(c => c.Position == fight.Position - 1) is { Transponder: not null } ahead)
        {
            var key = $"room.fight:{ahead.Transponder}:{fight.Transponder}";
            var line = $"{BoothStories.FirstName(nameOf(ahead.Transponder))} and {BoothStories.FirstName(nameOf(fight.Transponder))}, {StatWords.Gap(fight.GapAheadMs!.Value)} apart.";

            if (!saidThisRace.Contains(key) && Sayable(line, role))
            {
                return (key, line);
            }
        }

        // Settling gets one stat and only if there is a gap worth one.
        if (role.Room != RoomRole.GapsAndPace || fastest is not { } best || best.LapMs <= 0)
        {
            return null;
        }

        var fastKey = $"room.fastest:{best.Transponder}:{best.LapMs}";
        var fastLine = $"Fastest lap so far, {nameOf(best.Transponder)}, {StatWords.ALapTime(best.LapMs)}.";

        return !saidThisRace.Contains(fastKey) && Sayable(fastLine, role) ? (fastKey, fastLine) : null;
    }

    /// <summary>
    /// After the flag: the framing line first (the after-the-flag card's
    /// line about the winner), then the moment down the order. Each once.
    /// </summary>
    /// <param name="card">The after-the-flag card's lines, the winner's first when there is one.</param>
    /// <param name="saidThisRace">Keys already said this race.</param>
    /// <param name="role">What the booth may do now.</param>
    public static (string Key, string Line)? AfterTheFlag(IReadOnlyList<BoothLine> card, IReadOnlySet<string> saidThisRace, BoothRole role)
    {
        if (role.Room != RoomRole.FramingThenDownTheOrder)
        {
            return null;
        }

        foreach (var line in card.Take(2))
        {
            var key = $"room.{line.Shape}:{line.Transponder}";

            if (!saidThisRace.Contains(key) && Sayable(line.Long, role))
            {
                return (key, line.Long);
            }
        }

        return null;
    }

    /// <summary>
    /// The first line HeatCaller says to the room on a night says who it is:
    /// "HeatCaller here. Mia and Jake, four tenths apart."
    /// </summary>
    public static string Introduce(string line, bool introducedTonight) =>
        introducedTonight ? line : $"{Name} here. {line}";

    /// <summary>One number at most, short enough for the part of the race.</summary>
    private static bool Sayable(string line, BoothRole role) =>
        StatWords.OneNumber(line) && StatWords.Fits(line, role.RoomLineLimit);
}
