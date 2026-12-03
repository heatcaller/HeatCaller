namespace HeatCaller;

/// <summary>
/// What a nudge to the human is about, in the order they matter
/// (plans/co-announcer-plan.md, section 5): what the human can't see first,
/// what they can see last.
/// </summary>
internal enum NudgeKind
{
    /// <summary>A driver nobody has named this race (the name guarantee).</summary>
    NeverNamed = 1,

    /// <summary>A first, or history: "never beaten Jake", "first A-Main".</summary>
    FirstsAndHistory = 2,

    /// <summary>What is at stake: "must win for the A".</summary>
    Stakes = 3,

    /// <summary>Something away from where the human is looking: "up to 3rd".</summary>
    FarSide = 4,

    /// <summary>Something about to happen: "catches leader last lap".</summary>
    ComingUp = 5,

    /// <summary>A record or a personal best on the way.</summary>
    RecordComing = 6,

    /// <summary>The human said something the facts don't back (needs the mic, phase 2b).</summary>
    HumansSlip = 7,

    /// <summary>The night's running: "Heat 4 is 2 min late".</summary>
    Housekeeping = 8,

    /// <summary>What the human can see anyway: a battle up front. Only when nothing above is due.</summary>
    LiveState = 9,
}

/// <summary>
/// One nudge for the human: a card, and perhaps a few words in the ear.
/// </summary>
/// <param name="Kind">What it is about.</param>
/// <param name="Key">What makes it the same nudge as another: its kind and its drivers ("history:mia:jake"). A key used tonight is not used again.</param>
/// <param name="Name">The driver it is about, as the human will say it - first on the card, in capitals.</param>
/// <param name="Short">Three to five words of fact: "never beaten Jake". Never a sentence to read out.</param>
/// <param name="Long">The long version, under it in small type, and what Say it sends to the room.</param>
/// <param name="MadeUtc">When it was made.</param>
/// <param name="ShelfLife">How long it stays true enough to show.</param>
/// <param name="MomentUtc">For a look-ahead, when the thing it is about will happen; null otherwise.</param>
internal sealed record Nudge(
    NudgeKind Kind,
    string Key,
    string Name,
    string Short,
    string Long,
    DateTime MadeUtc,
    TimeSpan ShelfLife,
    DateTime? MomentUtc = null)
{
    /// <summary>The card's big line: the name in capitals, then the fact. "MIA - never beaten Jake".</summary>
    public string Card => string.IsNullOrWhiteSpace(Name) ? Short : $"{Name.Trim().ToUpperInvariant()} - {Short}";

    /// <summary>True once its shelf life has run out.</summary>
    public bool IsStale(DateTime nowUtc) => nowUtc - MadeUtc > ShelfLife;
}

/// <summary>What a nudge is weighed against.</summary>
/// <param name="NowUtc">Now.</param>
/// <param name="Human">What the human may be handed in this part of the race (BoothRoles).</param>
/// <param name="UsedTonight">Nudge keys already used tonight, by either voice.</param>
/// <param name="Rested">Kinds put away for this race with Not now.</param>
/// <param name="Weights">This announcer's weight per kind (Not now lowers one); a kind not in it weighs 1.</param>
/// <param name="HumanBusy">The human is in the middle of something: only the top two kinds get through.</param>
/// <param name="JuniorHeat">A juniors' heat: the junior words are kept out (BoothLineRules).</param>
internal readonly record struct NudgeContext(
    DateTime NowUtc,
    HumanRole Human,
    IReadOnlySet<string> UsedTonight,
    IReadOnlySet<NudgeKind> Rested,
    IReadOnlyDictionary<NudgeKind, double> Weights,
    bool HumanBusy,
    bool JuniorHeat);

/// <summary>Something a driver further back did that earns them a line after the flag.</summary>
internal enum EarnedMoment
{
    PersonalBest,
    FirstFinish,
    PlacesGained,
    FirstCleanRace,
}

/// <summary>A driver who earned the moment down the order.</summary>
/// <param name="Transponder">Who.</param>
/// <param name="Position">Where they finished.</param>
/// <param name="Moment">What they did.</param>
/// <param name="PlacesGained">For <see cref="EarnedMoment.PlacesGained"/>, how many (two or more counts).</param>
/// <param name="LinesTonight">How many co-announcer lines have been about them tonight.</param>
/// <param name="NamedThisRace">Whether anybody said their name during the race.</param>
internal sealed record DownTheOrder(
    string Transponder,
    int Position,
    EarnedMoment Moment,
    int PlacesGained,
    int LinesTonight,
    bool NamedThisRace);

/// <summary>
/// Which nudge the human gets, and when (plans/co-announcer-plan.md,
/// section 5): the ranking, the scoring, the name guarantee and the moment
/// down the order, as pure rules next to BoothRoles.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "proceed from step to step"): Asher said the
/// nudges matter most. A spotter earns their seat with what the announcer
/// can't see - a driver nobody has named, a first, what's at stake - not
/// with the battle up front the announcer is already calling. The
/// Announcer window's talking points listed what happened, newest first,
/// with no idea which of them the human could already see, and nothing
/// made sure every driver heard their name.
/// </remarks>
internal static class NudgeRules
{
    /// <summary>A look-ahead must reach the human with at least this long to say it before the moment.</summary>
    public static readonly TimeSpan TimeToSayIt = TimeSpan.FromSeconds(3);

    /// <summary>A look-ahead this close to its moment scores higher: it matters now.</summary>
    public static readonly TimeSpan Soon = TimeSpan.FromSeconds(20);

    /// <summary>No more than one ear nudge in this long.</summary>
    public static readonly TimeSpan EarGap = TimeSpan.FromSeconds(8);

    /// <summary>Not now lowers a kind's weight for this announcer by this much, never below <see cref="LeastWeight"/>.</summary>
    public const double NotNowFactor = 0.8;

    public const double LeastWeight = 0.3;

    /// <summary>From this far through a race, a driver nobody has named goes to the top of the card.</summary>
    public const double NameGuaranteeFrom = 0.5;

    /// <summary>
    /// How long before the closing silence the co-announcer may name an
    /// unnamed driver to the room: in the last mid-race pauses, so it is
    /// done before the race becomes the human's.
    /// </summary>
    public static readonly TimeSpan NameToRoomWindow = TimeSpan.FromMinutes(1);

    /// <summary>For a race to a lap count, the laps before the closing silence the co-announcer may name an unnamed driver.</summary>
    public const int NameToRoomLaps = 2;

    /// <summary>True when the human may be handed a nudge of this kind in this part of the race.</summary>
    public static bool KindAllowed(NudgeKind kind, HumanRole human) => human switch
    {
        HumanRole.Nudges => true,

        // Settling: far-side spotting only.
        HumanRole.SpotterOnly => kind == NudgeKind.FarSide,
        _ => false,
    };

    /// <summary>
    /// How much a nudge is worth now, or null when it must not be shown:
    /// the wrong part of the race, stale, used tonight, put away with Not
    /// now, too late to say before its moment, a line the co-announcer must
    /// not use, or the human too busy for anything below the top two.
    /// </summary>
    public static double? Score(Nudge nudge, NudgeContext context)
    {
        if (!KindAllowed(nudge.Kind, context.Human)
            || nudge.IsStale(context.NowUtc)
            || context.UsedTonight.Contains(nudge.Key)
            || context.Rested.Contains(nudge.Kind)
            || !BoothLineRules.MayUse($"{nudge.Short} {nudge.Long}", context.JuniorHeat)
            || (context.HumanBusy && (int)nudge.Kind > (int)NudgeKind.FirstsAndHistory))
        {
            return null;
        }

        var score = (10 - (int)nudge.Kind) * 10.0;

        if (nudge.MomentUtc is { } moment)
        {
            var until = moment - context.NowUtc;

            if (until < TimeToSayIt)
            {
                return null;
            }

            if (until <= Soon)
            {
                score += 5;
            }
        }

        var weight = context.Weights.TryGetValue(nudge.Kind, out var w) ? w : 1.0;
        return score * weight;
    }

    /// <summary>
    /// The one card to show: the best nudge, unless the one showing is still
    /// good and at least as good. Null when nothing may be shown, including
    /// when the one showing has gone stale.
    /// </summary>
    public static Nudge? Pick(IEnumerable<Nudge> candidates, NudgeContext context, Nudge? showing = null)
    {
        Nudge? best = null;
        var bestScore = double.MinValue;

        foreach (var candidate in candidates)
        {
            if (Score(candidate, context) is { } score && score > bestScore)
            {
                best = candidate;
                bestScore = score;
            }
        }

        if (showing is not null && Score(showing, context) is { } kept && kept >= bestScore)
        {
            return showing;
        }

        return best;
    }

    /// <summary>True when an ear nudge may go now: the part of the race allows the human a word, and the last one was long enough ago.</summary>
    public static bool MayUseEar(HumanRole human, DateTime? lastEarUtc, DateTime nowUtc) =>
        human is HumanRole.Nudges or HumanRole.SpotterOnly or HumanRole.EarGapsOnly
        && (lastEarUtc is not { } last || nowUtc - last >= EarGap);

    /// <summary>Not now: the kind's weight for this announcer after one more Not now.</summary>
    public static double AfterNotNow(double weight) => Math.Max(LeastWeight, weight * NotNowFactor);

    // ---- The name guarantee -----------------------------------------------

    /// <summary>
    /// The drivers in the race nobody has named yet, in the order given
    /// (the running order, so the card can say where they are).
    /// </summary>
    /// <param name="field">The race's drivers, by transponder.</param>
    /// <param name="namesSaid">How many times each driver's name has been said this race, by any voice.</param>
    public static IReadOnlyList<string> NotNamedYet(IEnumerable<string> field, IReadOnlyDictionary<string, int> namesSaid) =>
        field.Where(t => !namesSaid.TryGetValue(t, out var said) || said <= 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>True once a race is far enough through for the name guarantee to put unnamed drivers top of the card.</summary>
    public static bool NameGuaranteeDue(double raceDone) => raceDone >= NameGuaranteeFrom;

    /// <summary>
    /// True when the co-announcer should name an unnamed driver to the room
    /// now: mid-race, in its last stretch before the closing silence.
    /// Never in a silent phase.
    /// </summary>
    public static bool NameToRoomNow(BoothMoment now)
    {
        if (BoothRoles.PhaseOf(now) != BoothPhase.MidRace)
        {
            return false;
        }

        return (now.TimeLeft is { } time && time <= BoothRoles.ClosingTime + NameToRoomWindow)
               || (now.LapsLeft is { } laps && laps <= BoothRoles.ClosingLaps + NameToRoomLaps);
    }

    /// <summary>The card for a driver nobody has named: "TOM - not named yet. Now 5th".</summary>
    public static string NotNamedShort(int? position) =>
        position is { } p and > 0 ? $"not named yet. Now {Ordinal(p)}" : "not named yet";

    // ---- The moment down the order ----------------------------------------

    /// <summary>
    /// Who gets the moment down the order after the flag: a driver outside
    /// the top three who did something real. A driver nobody named in the
    /// race first, then whoever has had fewer lines tonight, then the higher
    /// finisher. Null when nobody earned one: there is no consolation line.
    /// </summary>
    public static DownTheOrder? PickDownTheOrder(IEnumerable<DownTheOrder> candidates) =>
        candidates
            .Where(c => c.Position > 3)
            .Where(c => c.Moment != EarnedMoment.PlacesGained || c.PlacesGained >= 2)
            .OrderBy(c => c.NamedThisRace)
            .ThenBy(c => c.LinesTonight)
            .ThenBy(c => c.Position)
            .FirstOrDefault();

    /// <summary>"1st", "2nd", "3rd", "11th".</summary>
    public static string Ordinal(int n)
    {
        var tens = n % 100;
        var suffix = tens is >= 11 and <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return $"{n}{suffix}";
    }
}
