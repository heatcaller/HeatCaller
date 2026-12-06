namespace HeatCaller;

/// <summary>One car in the running order, as the booth needs it.</summary>
/// <param name="Transponder">Who.</param>
/// <param name="Position">Where, from 1.</param>
/// <param name="GapAheadMs">The gap to the car ahead on the same lap, or null (the leader, or a lap apart).</param>
internal readonly record struct BoothCar(string Transponder, int Position, long? GapAheadMs);

/// <summary>
/// The booth's memory of the race on track and of the night: names said
/// this race, where each car was last time, what has been used tonight,
/// what Not now put away, and the card showing. Fed by the Announcer window
/// twice a second; the rules it applies are NudgeRules' and BoothRoles'.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "proceed from step to step"): the nudges need to
/// know things no single tick knows - that Tom hasn't been named since the
/// green, that Lily was 5th a moment ago and is 3rd now, that Mia has never
/// beaten Jake and is ahead of him - and NudgeRules is kept pure so it can
/// be tested, so the remembering lives here, in a class with no window.
/// </remarks>
internal sealed class BoothLive
{
    /// <summary>How long a far-side change stays worth showing.</summary>
    public static readonly TimeSpan FarSideShelf = TimeSpan.FromSeconds(15);

    /// <summary>How long a never-named card stays up before it is worked out again.</summary>
    public static readonly TimeSpan NeverNamedShelf = TimeSpan.FromSeconds(20);

    /// <summary>How long a head-to-head card stays worth showing.</summary>
    public static readonly TimeSpan HistoryShelf = TimeSpan.FromSeconds(20);

    /// <summary>How long a battle-for-the-lead card stays worth showing.</summary>
    public static readonly TimeSpan LiveShelf = TimeSpan.FromSeconds(10);

    /// <summary>A gap for the lead this close is a battle worth a card when nothing else is due.</summary>
    public const long LeadBattleMs = 500;

    private int _generation = int.MinValue;
    private readonly Dictionary<string, int> _namesSaid = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _lastPosition = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Nudge> _recent = new();
    private Dictionary<string, HashSet<string>>? _neverBeaten;
    private DateTime? _finishSeenUtc;
    private DateTime? _allInUtc;
    private bool _winnerHeard;
    private readonly List<(HeardCar Then, int Said, DateTime AtUtc)> _pendingSlips = new();

    /// <summary>Nudge keys used tonight (said, or shown and acted on).</summary>
    public HashSet<string> UsedTonight { get; } = new(StringComparer.Ordinal);

    /// <summary>Kinds put away with Not now, for the race on track.</summary>
    public HashSet<NudgeKind> Rested { get; } = new();

    /// <summary>This announcer's weights per kind; Not now lowers one. Kept in the club's settings by the window.</summary>
    public Dictionary<NudgeKind, double> Weights { get; } = new();

    /// <summary>How many co-announcer lines have been about each driver tonight.</summary>
    public Dictionary<string, int> LinesTonight { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Keys of the lines HeatCaller said to the room on its own this race (BoothRoomLines).</summary>
    public HashSet<string> RoomSaid { get; } = new(StringComparer.Ordinal);

    /// <summary>The lines HeatCaller said to the room on its own this race, with their keys, for Correction.</summary>
    public List<(string Key, string Text)> RoomLines { get; } = new();

    /// <summary>The keys corrected this race: a line is corrected once at most.</summary>
    public HashSet<string> Corrected { get; } = new(StringComparer.Ordinal);

    /// <summary>How many corrections HeatCaller has said tonight (BoothCorrections.IsAFault). Kept in <see cref="Tonight"/>.</summary>
    public int CorrectionsTonight
    {
        get => Tonight.Corrections;
        set => Tonight.Corrections = value;
    }

    /// <summary>
    /// Tonight's counts (plan section 12, 3 Dec 2026, phase 5): what was
    /// said to the room and what became of each card. The window loads the
    /// night kept on this PC into it and saves it as it changes.
    /// </summary>
    public BoothNight Tonight { get; set; } = new();

    /// <summary>Set when a race reaches Finished (every car in); taken once by <see cref="TakeFinished"/>.</summary>
    private bool _justFinished;

    /// <summary>True once for each race that has just reached the finish, every car in.</summary>
    public bool TakeFinished()
    {
        var finished = _justFinished;
        _justFinished = false;
        return finished;
    }

    /// <summary>When HeatCaller last spoke to the room, by Say It or on its own.</summary>
    public DateTime? LastRoomLineUtc { get; set; }

    /// <summary>Whether HeatCaller has said who it is to the room tonight.</summary>
    public bool IntroducedTonight { get; set; }

    /// <summary>The card showing, or null.</summary>
    public Nudge? Showing { get; private set; }

    /// <summary>The race this memory is about (RaceTiming.SessionGeneration).</summary>
    public int Generation => _generation;

    /// <summary>
    /// A new race starts a new memory of the race: names said, positions,
    /// rested kinds and the card showing all go. Tonight's keys and lines stay.
    /// </summary>
    public void FollowRace(int generation)
    {
        if (generation == _generation)
        {
            return;
        }

        _generation = generation;
        _namesSaid.Clear();
        _lastPosition.Clear();
        _recent.Clear();
        _neverBeaten = null;
        _finishSeenUtc = null;
        _allInUtc = null;
        _winnerHeard = false;
        _pendingSlips.Clear();
        Rested.Clear();
        RoomSaid.Clear();
        RoomLines.Clear();
        Corrected.Clear();

        // A card still up when the race changes went unused.
        if (Showing is { } left)
        {
            BoothNight.Add(Tonight.Faded, BoothNight.KindOf(left.Kind));
        }

        Showing = null;
    }

    /// <summary>
    /// A line went out over the PA: every driver whose name is in it counts
    /// as named this race. Matched as whole words, case ignored.
    /// </summary>
    /// <param name="line">What was said.</param>
    /// <param name="field">The race's drivers, each with the words the room hears for them.</param>
    public void Heard(string? line, IEnumerable<(string Transponder, string Heard)> field)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        foreach (var (transponder, heard) in field)
        {
            if (Says(line, heard))
            {
                _namesSaid[transponder] = (_namesSaid.TryGetValue(transponder, out var n) ? n : 0) + 1;
            }
        }
    }

    /// <summary>
    /// The human said these words into the mic (phase 2b): the names in them
    /// count as named, a card they just covered goes, a place they gave that
    /// the order doesn't back becomes a slip card, and after the finish the
    /// winner's name counts as the winner named.
    /// </summary>
    /// <param name="words">What the human said.</param>
    /// <param name="field">The race's cars, each with the name the room hears and its place now.</param>
    /// <param name="finished">The leader has crossed the line.</param>
    /// <param name="nowUtc">Now.</param>
    /// <param name="placesCount">
    /// False in practice and qualifying: the order isn't the board's, so no
    /// slip is caught and the winner isn't heard from it (3 Dec 2026, phase 5).
    /// </param>
    /// <returns>True when the card showing was covered and taken away.</returns>
    public bool HumanSaid(string? words, IReadOnlyList<HeardCar> field, bool finished, DateTime nowUtc, bool placesCount = true)
    {
        if (string.IsNullOrWhiteSpace(words))
        {
            return false;
        }

        Heard(words, field.Select(c => (c.Transponder, c.Name)));

        if (placesCount && finished && HeardWords.NamesWinner(words, field.FirstOrDefault(c => c.Place == 1)))
        {
            _winnerHeard = true;
        }

        if (!finished && placesCount)
        {
            // Held until the car crosses the line again (CheckSlips): the
            // human calls a pass when they see it, the order only when the
            // car reaches the loop.
            foreach (var (car, said) in HeardWords.Slips(words, field))
            {
                _pendingSlips.RemoveAll(p => p.Then.Transponder == car.Transponder);
                _pendingSlips.Add((car, said, nowUtc));
            }
        }

        if (Showing is { } showing && showing.Kind != NudgeKind.HumansSlip && HeardWords.Covers(words, showing))
        {
            BoothNight.Add(Tonight.Covered, BoothNight.KindOf(showing.Kind));
            UsedTonight.Add(showing.Key);
            _recent.RemoveAll(n => n.Key == showing.Key);
            Showing = null;
            return true;
        }

        return false;
    }

    /// <summary>
    /// The places the human gave, checked again now: a slip becomes a card
    /// only once its car has crossed the line since and the place is still
    /// wrong (HeardWords.SlipNow). From the Announcer window, twice a second.
    /// </summary>
    public void CheckSlips(IReadOnlyList<HeardCar> field, DateTime nowUtc)
    {
        for (int i = _pendingSlips.Count - 1; i >= 0; i--)
        {
            var (then, said, at) = _pendingSlips[i];
            var now = field.FirstOrDefault(c => string.Equals(c.Transponder, then.Transponder, StringComparison.OrdinalIgnoreCase));
            var state = HeardWords.SlipNow(then, said, now, nowUtc - at);
            if (state == SlipState.Wait)
            {
                continue;
            }

            _pendingSlips.RemoveAt(i);
            if (state == SlipState.Show && now is not null)
            {
                var slip = HeardWords.SlipNudge(now, said, _generation, nowUtc);
                if (!UsedTonight.Contains(slip.Key) && _recent.All(n => n.Key != slip.Key))
                {
                    _recent.Add(slip);
                }
            }
        }
    }

    /// <summary>Places the human gave that are waiting for their car to cross the line, for tests.</summary>
    internal int SlipsWaiting => _pendingSlips.Count;

    /// <summary>Whether the winner's name has been heard from the human since the finish.</summary>
    public bool WinnerHeard => _winnerHeard;

    /// <summary>Whether a driver's name has been said this race.</summary>
    public bool NamedThisRace(string transponder) => _namesSaid.TryGetValue(transponder, out var n) && n > 0;

    /// <summary>The names said this race, for NudgeRules.NotNamedYet.</summary>
    public IReadOnlyDictionary<string, int> NamesSaid => _namesSaid;

    /// <summary>
    /// The booth's moment: the race's state, with the winner counted as
    /// named 5 s after the finish when there is no mic to hear it.
    /// </summary>
    public BoothMoment Moment(RaceState state, FlagState flag, int leaderLapsDone, TimeSpan? timeLeft, int? lapsLeft, DateTime nowUtc)
    {
        var finishing = state == RaceState.Finished || (state == RaceState.Racing && flag == FlagState.Checkered);

        if (finishing)
        {
            _finishSeenUtc ??= nowUtc;
        }
        else if (state != RaceState.Finished)
        {
            _finishSeenUtc = null;
        }

        // WHY (3 Dec 2026, co-announcer plan phase 5): the after-the-flag
        // 45 s ran from the checkered, so a field still coming in (up to the
        // 60 s grace) used them up while the race wasn't over, and the
        // after-the-flag part was skipped. The race reaches Finished once
        // every car has taken the flag; the 45 s run from then. The winner
        // still counts as named 5 s after the checkered, without a mic.
        if (state == RaceState.Finished)
        {
            if (_allInUtc is null)
            {
                _allInUtc = nowUtc;
                _justFinished = true;
            }
        }
        else
        {
            _allInUtc = null;
        }

        var since = _finishSeenUtc is { } seen ? nowUtc - seen : TimeSpan.Zero;
        var sinceAllIn = _allInUtc is { } allIn ? nowUtc - allIn : TimeSpan.Zero;

        return new BoothMoment(state, flag, leaderLapsDone, timeLeft, lapsLeft,
            BigMoment: false,
            WinnerNamed: finishing && (_winnerHeard || BoothRoles.WinnerNamedWithoutMic(since)),
            SinceFinish: sinceAllIn);
    }

    /// <summary>
    /// The nudges the running order offers now: the drivers nobody has named
    /// (from halfway), a car moving up outside the top two, a driver ahead of
    /// someone they have never beaten, and a close fight for the lead.
    /// </summary>
    /// <param name="order">The running order.</param>
    /// <param name="nameOf">The name the human will say.</param>
    /// <param name="races">The saved races, for head-to-heads.</param>
    /// <param name="raceDone">How far through the race is, 0 to 1.</param>
    /// <param name="nowUtc">Now.</param>
    /// <param name="placesCount">
    /// False in practice and qualifying (<see cref="BoothRoles.PlacesCount"/>):
    /// only the name guarantee is offered, with no place in it.
    /// </param>
    public IReadOnlyList<Nudge> Candidates(
        IReadOnlyList<BoothCar> order,
        Func<string, string> nameOf,
        IReadOnlyList<SessionRecord> races,
        double raceDone,
        DateTime nowUtc,
        bool placesCount = true)
    {
        _recent.RemoveAll(n => n.IsStale(nowUtc));

        // WHY (3 Dec 2026, co-announcer plan phase 5): in practice and
        // qualifying the order here isn't the board's, so nothing that rests
        // on a place or a gap is offered. A driver nobody has named still is.
        if (!placesCount)
        {
            _recent.Clear();
            return NudgeRules.NameGuaranteeDue(raceDone)
                ? NudgeRules.NotNamedYet(order.Select(c => c.Transponder), _namesSaid)
                    .Select(t => new Nudge(NudgeKind.NeverNamed, $"named:{_generation}:{t}", nameOf(t),
                        NudgeRules.NotNamedShort(null), $"{nameOf(t)}, out on track.", nowUtc, NeverNamedShelf))
                    .ToList()
                : Array.Empty<Nudge>();
        }

        // WHY (2 Dec 2026, replay harness): an "up to 3rd" card stayed up for
        // its whole shelf life after the car dropped back to 4th, and "ahead
        // of Jake" after Jake got back past. A card has to be true while it
        // is up, so one the order no longer bears out goes.
        _recent.RemoveAll(n => !StillTrue(n, order));

        // Cars moving up outside the top two: the far side.
        foreach (var car in order)
        {
            if (car.Position >= 3 && _lastPosition.TryGetValue(car.Transponder, out var was) && was > car.Position)
            {
                var name = nameOf(car.Transponder);
                var key = $"up:{_generation}:{car.Transponder}:{car.Position}";

                if (_recent.All(n => n.Key != key))
                {
                    _recent.Add(new Nudge(NudgeKind.FarSide, key, name, $"up to {NudgeRules.Ordinal(car.Position)}",
                        $"{name} is up to {NudgeRules.Ordinal(car.Position)}.", nowUtc, FarSideShelf));
                }
            }
        }

        foreach (var car in order)
        {
            _lastPosition[car.Transponder] = car.Position;
        }

        // A driver now ahead of someone they have never beaten.
        _neverBeaten ??= NeverBeaten(order.Select(c => c.Transponder).ToList(), races);

        for (var i = 0; i + 1 < order.Count; i++)
        {
            var ahead = order[i].Transponder;
            var behind = order[i + 1].Transponder;

            if (_neverBeaten.TryGetValue(ahead, out var over) && over.Contains(behind))
            {
                var name = nameOf(ahead);
                var other = BoothStories.FirstName(nameOf(behind));
                var key = $"h2h:{_generation}:{ahead}:{behind}";

                if (_recent.All(n => n.Key != key))
                {
                    _recent.Add(new Nudge(NudgeKind.FirstsAndHistory, key, name, $"ahead of {other}, a first",
                        $"{name} is ahead of {other}, and has never finished ahead of {other} before.", nowUtc, HistoryShelf));
                }
            }
        }

        var candidates = new List<Nudge>(_recent);

        // The name guarantee, from halfway.
        if (NudgeRules.NameGuaranteeDue(raceDone))
        {
            foreach (var transponder in NudgeRules.NotNamedYet(order.Select(c => c.Transponder), _namesSaid))
            {
                var car = order.First(c => string.Equals(c.Transponder, transponder, StringComparison.OrdinalIgnoreCase));
                var name = nameOf(transponder);
                candidates.Add(new Nudge(NudgeKind.NeverNamed, $"named:{_generation}:{transponder}", name,
                    NudgeRules.NotNamedShort(car.Position), $"{name}, holding {NudgeRules.Ordinal(car.Position)}.",
                    nowUtc, NeverNamedShelf));
            }
        }

        // A close fight for the lead: only when nothing above it is due.
        if (order.Count >= 2 && order[1].GapAheadMs is { } lead && lead < LeadBattleMs)
        {
            var name = nameOf(order[0].Transponder);
            candidates.Add(new Nudge(NudgeKind.LiveState, $"lead:{_generation}", name,
                $"{StatWords.Gap(lead)} ahead of {BoothStories.FirstName(nameOf(order[1].Transponder))}",
                $"{name} leads {nameOf(order[1].Transponder)} by {StatWords.Gap(lead)}.", nowUtc, LiveShelf));
        }

        return candidates;
    }

    /// <summary>Picks the card to show now, and remembers it. The card showing goes once it is no longer offered (stale, or no longer true).</summary>
    public Nudge? Pick(IEnumerable<Nudge> candidates, NudgeContext context)
    {
        var offered = candidates as IReadOnlyCollection<Nudge> ?? candidates.ToList();

        if (Showing is { } showing && offered.All(c => c.Key != showing.Key))
        {
            // Gone by itself, unused: no longer true, or out of time.
            BoothNight.Add(Tonight.Faded, BoothNight.KindOf(showing.Kind));
            Showing = null;
        }

        Showing = NudgeRules.Pick(offered, context, Showing);
        return Showing;
    }

    /// <summary>Whether a far-side or head-to-head nudge is still true of the order: "up to 3rd" is still 3rd, "ahead of Jake" still ahead.</summary>
    internal static bool StillTrue(Nudge nudge, IReadOnlyList<BoothCar> order)
    {
        var parts = nudge.Key.Split(':');

        BoothCar? Car(string transponder) =>
            order.Where(c => string.Equals(c.Transponder, transponder, StringComparison.OrdinalIgnoreCase)).Select(c => (BoothCar?)c).FirstOrDefault();

        return nudge.Kind switch
        {
            NudgeKind.FarSide when parts.Length >= 4 && int.TryParse(parts[3], out var place) => Car(parts[2])?.Position == place,
            // A slip stays up while the human's place is still wrong.
            NudgeKind.HumansSlip when parts.Length >= 4 && int.TryParse(parts[3], out var said) => Car(parts[2]) is { } c && c.Position != said,
            NudgeKind.FirstsAndHistory when parts.Length >= 4 && parts[0] == "h2h" =>
                Car(parts[2]) is { } a && Car(parts[3]) is { } b && a.Position < b.Position,
            _ => true,
        };
    }

    /// <summary>The context NudgeRules weighs a nudge in, from this memory.</summary>
    public NudgeContext Context(DateTime nowUtc, HumanRole human, bool juniorHeat, bool humanBusy = false) =>
        new(nowUtc, human, UsedTonight, Rested, Weights, humanBusy, juniorHeat);

    /// <summary>Say it: the nudge is used for tonight, and counts as a line about its driver.</summary>
    /// <param name="fromTheBrief">A line of the brief or the after-the-flag card, counted as one.</param>
    public void Said(Nudge nudge, string? transponder, bool fromTheBrief = false)
    {
        BoothNight.Add(Tonight.SaidIt, fromTheBrief ? BoothNight.BriefLine : BoothNight.KindOf(nudge.Kind));
        UsedTonight.Add(nudge.Key);

        if (!string.IsNullOrWhiteSpace(transponder))
        {
            LinesTonight[transponder] = (LinesTonight.TryGetValue(transponder, out var n) ? n : 0) + 1;
            _namesSaid[transponder] = (_namesSaid.TryGetValue(transponder, out var said) ? said : 0) + 1;
        }

        if (ReferenceEquals(Showing, nudge))
        {
            Showing = null;
        }
    }

    /// <summary>Not now: the kind rests for this race and weighs less for this announcer.</summary>
    public void NotNow(Nudge nudge)
    {
        BoothNight.Add(Tonight.NotNow, BoothNight.KindOf(nudge.Kind));
        UsedTonight.Add(nudge.Key);
        Rested.Add(nudge.Kind);
        Weights[nudge.Kind] = NudgeRules.AfterNotNow(Weights.TryGetValue(nudge.Kind, out var w) ? w : 1.0);

        if (ReferenceEquals(Showing, nudge))
        {
            Showing = null;
        }
    }

    /// <summary>How long after Not Now the card can be brought back (the iPad Announcer plan, U3).</summary>
    public static readonly TimeSpan BringBackFor = TimeSpan.FromSeconds(5);

    /// <summary>What one Not Now changed, so Bring back can put it as it was.</summary>
    internal sealed record NotNowUndo(Nudge Nudge, bool WasRested, double? WeightBefore, DateTime AtUtc);

    /// <summary>Whether a Not Now at <paramref name="atUtc"/> can still be brought back.</summary>
    public static bool BringBackOpen(DateTime atUtc, DateTime nowUtc) => nowUtc >= atUtc && nowUtc - atUtc <= BringBackFor;

    /// <summary>Not now, keeping what it changed for Bring back.</summary>
    internal NotNowUndo NotNowWithUndo(Nudge nudge, DateTime nowUtc)
    {
        var undo = new NotNowUndo(nudge, Rested.Contains(nudge.Kind), Weights.TryGetValue(nudge.Kind, out var w) ? w : null, nowUtc);
        NotNow(nudge);
        return undo;
    }

    /// <summary>
    /// Bring back: the card a Not Now put away shows again, and the Not Now
    /// is as if it never was (the kind no longer rests, its weight is back,
    /// and tonight's count of Not Nows is one less).
    /// </summary>
    /// <remarks>
    /// WHY (6 Dec 2026, Asher, iPad Announcer plan U3): one brush of Not Now on
    /// a tablet and a good nudge was gone for the race, and its kind weighed
    /// less for this announcer from then on. A card that came up in its place
    /// in the meantime steps back down (it was never said, so it can come again).
    /// Refused after <see cref="BringBackFor"/>: the moment has moved on.
    /// </remarks>
    internal bool BringBack(NotNowUndo undo, DateTime nowUtc)
    {
        if (!BringBackOpen(undo.AtUtc, nowUtc))
        {
            return false;
        }

        UsedTonight.Remove(undo.Nudge.Key);

        if (!undo.WasRested)
        {
            Rested.Remove(undo.Nudge.Kind);
        }

        if (undo.WeightBefore is { } weight)
        {
            Weights[undo.Nudge.Kind] = weight;
        }
        else
        {
            Weights.Remove(undo.Nudge.Kind);
        }

        BoothNight.Take(Tonight.NotNow, BoothNight.KindOf(undo.Nudge.Kind));
        Showing = undo.Nudge;
        return true;
    }

    /// <summary>A new night: tonight's keys and lines go. The weights are the announcer's and stay.</summary>
    public void NewNight()
    {
        UsedTonight.Clear();
        LinesTonight.Clear();
        IntroducedTonight = false;
        Tonight = new BoothNight();
    }

    /// <summary>For each driver, the drivers in this field they have never finished ahead of in at least three races together.</summary>
    private static Dictionary<string, HashSet<string>> NeverBeaten(IReadOnlyList<string> field, IReadOnlyList<SessionRecord> races)
    {
        var map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var counted = BoothStories.Races(races).ToList();

        foreach (var a in field)
        {
            foreach (var b in field)
            {
                if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var (shared, aAhead) = BoothStories.HeadToHead(counted, a, b);

                if (shared >= BoothStories.LeastShared && aAhead == 0)
                {
                    if (!map.TryGetValue(a, out var set))
                    {
                        map[a] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    }

                    set.Add(b);
                }
            }
        }

        return map;
    }

    /// <summary>Whether a line says a name, as whole words, case ignored.</summary>
    internal static bool Says(string line, string name)
    {
        var trimmed = (name ?? string.Empty).Trim();

        if (trimmed.Length == 0)
        {
            return false;
        }

        var at = 0;

        while ((at = line.IndexOf(trimmed, at, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            var before = at == 0 || !char.IsLetterOrDigit(line[at - 1]);
            var end = at + trimmed.Length;
            var after = end >= line.Length || !char.IsLetterOrDigit(line[end]);

            if (before && after)
            {
                return true;
            }

            at = end;
        }

        return false;
    }
}
