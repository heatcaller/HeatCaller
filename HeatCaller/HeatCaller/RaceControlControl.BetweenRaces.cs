namespace HeatCaller;

/// <summary>What Call Up says - the button's press, and its right-click menu.</summary>
internal enum CallUpChoice
{
    /// <summary>The next race's call-up, with its marshals when Marshals to their posts is ticked.</summary>
    Next,

    /// <summary>The race after next: "Heat 4 drivers, you're two races away."</summary>
    TwoOut,

    /// <summary>The next race's marshals alone.</summary>
    MarshalsOnly,

    /// <summary>Who in the next race has not checked in.</summary>
    NotCheckedIn,

    // The rest (28 Nov 2026, Asher: "marshals by name, what race is next,
    // what should be in inspection, who should be thinking about getting
    // going"). Appended: the phone remote's "callup" is Next.

    /// <summary>One marshal of the next race, by name - CallUpNow's <c>who</c>.</summary>
    MarshalOne,

    /// <summary>"Next up, Heat 3 for Box Stock." - the next race only.</summary>
    WhatsNextOne,

    /// <summary>The next three races, with their times.</summary>
    WhatsNextThree,

    /// <summary>The race three out: "you're three races away".</summary>
    GetReadyThreeOut,

    /// <summary>Every race due in Get ready's window (the card's minutes).</summary>
    GetReadyWindow,

    /// <summary>Everybody in the next three races still to pass tech - or one of them, by CallUpNow's <c>who</c>.</summary>
    ToTech,
}

/// <summary>
/// THE GAP BETWEEN RACES, CALLED FROM RACE CONTROL (31 Oct 2026, asked for by
/// Asher - see GapRules for the whole of it).
///
/// The Announcer screen's director fills the gap with what it writes or
/// picks - Coming up next, the segments, a sponsor read, the hand-over. What
/// it never did was call the next race: "Heat 3, you're up next, head to the
/// drivers stand" was said only by somebody starting the Timetable countdown
/// by hand, while the phone in the driver's pocket had been flashing "You're
/// up next" for minutes. This page knows the program, the check-in desk, the
/// marshals and the run sheet, so it makes those calls itself, once a
/// second on the clock tick, by the same GapState the director asks - so the
/// two count toward one cap and keep one spacing.
///
/// Everything here is written by HeatCaller, not a model, and costs nothing.
/// It goes out through SpeakReminder with the captions on, which is the path
/// the Timetable's reminders take to the Big Screen and Listen Along.
///
/// And the flag row's three buttons after the flag - Skip, Hold Talk and Call
/// Up (F9, F10, F12) - which replaced Next Heat and Results there.
/// </summary>
public sealed partial class RaceControlControl
{
    /// <summary>The night's gap, shared with the Announcer screen's director.</summary>
    private static GapState Gap => GapState.Shared;

    /// <summary>Hold Talk pressed - kept here as well as on the announcer strip, which lets go of a hold when commentary is off.</summary>
    private bool _talkHeld;

    /// <summary>The next race's facts, worked out at most every few seconds - the marshals are a roster to build.</summary>
    private (string? NextId, DateTime ReadUtc, GapFacts Facts)? _gapFacts;

    /// <summary>The race Where we are last called up, so RaceCalledUp is raised once for it.</summary>
    private string? _calledByWhereWeAre;

    /// <summary>What the Broadcast window last said about the gap, so it is only redrawn on a change.</summary>
    private string? _gapSaid;

    /// <summary>The round the last filed race was run for, and that race's generation (bug hunt 24, see RoundJustRun).</summary>
    private (string? RoundId, int Generation)? _gapFiled;

    /// <summary>Hold Talk is on, from the flag row, F10, the phone or the Broadcast window's Hold.</summary>
    internal bool TalkHeld => _talkHeld || _announcerStrip.Holding;

    /// <summary>The Between races settings, with tonight's race day's preset over them when it has one.</summary>
    private GapRules GapRulesNow() => GapRules.From(_settings, _events?.Current?.BetweenRacesPreset);

    /// <summary>
    /// Once a second, from the clock tick: opens and closes the gap with the
    /// race, tells it whether the floor is free, and says the next of Race
    /// Control's lines when one is due - a countdown mark first, then the
    /// call-up and the rest in GapState.CallOrder.
    /// </summary>
    private void BetweenRacesTick()
    {
        var now = DateTime.UtcNow;

        // The gap is after a race and before the next is called. Not in
        // practice, a warm-up (free laps are before a Stage, not a gap), or
        // while On Air is opening the next race.
        if (_race.State != RaceState.Finished || _race.IsPracticeMode || _race.IsWarmingUp || OnAirRunning)
        {
            Gap.Close();
            CloseAutoStart();
            ForgetNextStart();
            ShowGapInBroadcast(string.Empty);
            return;
        }

        Gap.Open(_race.SessionGeneration.ToString(System.Globalization.CultureInfo.InvariantCulture), now);

        var rules = GapRulesNow();
        var facts = GapFactsNow(now);
        Gap.NextRace(facts.NextId);

        // More time a driver was given before their race was next (12 Nov
        // 2026): on now it is, before Auto start and the call-ups read the
        // push-back.
        if (ApplyOwedMoreTime(now, facts.NextId))
        {
            facts = GapFactsNow(now);
        }

        // The recap show counts as on air from the flag - between its parts
        // too, while the next part is written - so the quiet after it is
        // after the show, not after the finish call.
        var busy = _speaking || _announcer.IsTalking || ShowFloor.Busy
                   || Volatile.Read(ref _recapShow) is { Stop.IsCancellationRequested: false };

        if (busy)
        {
            Gap.FloorBusy();
        }
        else
        {
            Gap.FloorFree(now);
        }

        var held = TalkHeld;
        var onAirHasTheGap = OnAirFollowsTheRecap;

        // For the Announcer screen's director, judged by the same reading.
        Gap.Publish(rules, facts, held, onAirHasTheGap);

        // Where we are made the call-up (28 Nov 2026): the race was called
        // then, as SayGapLine says for a written call-up, so NightPace still
        // cuts the gap at it.
        if (rules.WhereWeAreCallUps && Gap.WhereWeAreSaid && facts.NextId is { } calledId
            && !string.Equals(_calledByWhereWeAre, calledId, StringComparison.Ordinal))
        {
            _calledByWhereWeAre = calledId;
            RaceCalledUp?.Invoke(calledId);
        }

        ShowGapInBroadcast(Gap.DueNext(rules, now, facts, held, onAirHasTheGap));

        // Auto start (11 Nov 2026): counts the gap down and starts the next
        // race. Before the muted return: a muted announcer still runs races.
        AutoStartTick(now, facts, busy);

        // The next race's real start, for the night plan's times (12 Nov 2026).
        NoteNextStart(now, facts);

        if (_race.State != RaceState.Finished)
        {
            // It started the race.
            return;
        }

        if (_announcer.Muted || busy)
        {
            return;
        }

        // A welcome for drivers new to racing, once a night (setup plan D12).
        // WHY (bug hunt 17): down here, behind the returns above and Hold
        // Talk. It ran before them, so a muted announcer marked the newcomers
        // welcomed without a word being heard, Hold Talk did not hold it, and
        // on the tick Auto start started the race it welcomed the race
        // after's newcomers a race early.
        if (!held)
        {
            WelcomeNewDrivers(busy);
        }

        if (Gap.MarkDue(rules, now, facts, held) is { } mark)
        {
            // WHY (23 Nov 2026, bug hunt 24): the due passed explicitly, so the mark is tied
            // to the race time MarkDue was just asked about rather than relying on its fallback.
            Gap.SaidMark(mark, now, facts.DueUtc);
            SayGapLine(GapWords.Mark(mark, facts.Round), "Countdown");
            return;
        }

        var call = Gap.NextCall(rules, now, facts, held, onAirHasTheGap, out var heldBack);

        if (call is not { } kind)
        {
            TellWhyNoCallUp(heldBack, facts);
            return;
        }

        SayCall(kind, rules, facts, now);
    }

    /// <summary>Says one of Race Control's lines and books it with the gap.</summary>
    private void SayCall(GapLine kind, GapRules rules, GapFacts facts, DateTime now)
    {
        var text = GapPreview.TextFor(kind, rules, facts, now, Gap);
        GapPreview.Book(kind, rules, facts, now, Gap);

        if (text.Length > 0)
        {
            SayGapLine(text, GapPreview.Name(kind) switch
            {
                "call-up" => "Call-up",
                var other => char.ToUpperInvariant(other[0]) + other[1..],
            });
        }
    }

    /// <summary>A line of the gap, out through the announcer with the captions on - the Timetable reminders' path.</summary>
    private void SayGapLine(string text, string onAir)
    {
        // A call-up is booked as waiting until the announcer takes it, so
        // Call Up pressed meanwhile doesn't stack another (WhyNotCallUpAgain).
        Action? dequeued = null;

        if (onAir == "Call-up")
        {
            Gap.CallUpQueued(DateTime.UtcNow);
            dequeued = Gap.CallUpDequeued;

            // When the race was called (12 Nov 2026, setup plan step 8):
            // NightPace cuts the gap at it.
            if (_gapFacts?.Facts is { HasNext: true, NextId: { } calledId })
            {
                RaceCalledUp?.Invoke(calledId);
            }
        }

        _announcer.SpeakReminder(text, showOnScreens: true, onAir: onAir, dequeued: dequeued);
        StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [gap] {onAir}: \"{text}\"");
    }

    /// <summary>
    /// The console hears why the call-up is not going, once a gap per
    /// reason (the plan's "Call-up held - inside the quiet before the
    /// call"). Not the waits that end by themselves, which change every
    /// second, and not "something is on air", which is the normal state of
    /// half of every gap.
    /// </summary>
    private void TellWhyNoCallUp(string? heldBack, GapFacts facts)
    {
        if (heldBack is null || !facts.HasNext
            || heldBack.StartsWith("only", StringComparison.Ordinal)
            || heldBack.StartsWith("next repeat", StringComparison.Ordinal)
            || heldBack.StartsWith("something is on air", StringComparison.Ordinal)
            || heldBack.StartsWith("inside the quiet after", StringComparison.Ordinal))
        {
            return;
        }

        if (Gap.FirstTimeTold(heldBack))
        {
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [gap] Call-up for {facts.Round} held - {heldBack}.");
        }
    }

    /// <summary>
    /// The round in the Round box to pass over as the race just run, or null.
    /// Passed over while the finished race is not filed yet (its result can
    /// take a moment to be linked), while a race is waiting to be filed, or
    /// when it is the round the filed race was run for. A different round
    /// picked by hand after filing is still to run, so it is not passed over.
    /// </summary>
    /// <param name="filedThisRace">The round the finished race was filed under, or null when this race is not filed yet.</param>
    internal static string? RoundJustRun(string? boxRoundId, (string? RoundId, int Generation)? filedThisRace, bool raceWaitingToBeFiled)
    {
        if (boxRoundId is null)
        {
            return null;
        }

        return filedThisRace is not { } filed
               || raceWaitingToBeFiled
               || string.Equals(boxRoundId, filed.RoundId, StringComparison.Ordinal)
            ? boxRoundId
            : null;
    }

    /// <summary>
    /// The next race as the gap needs it: its name and class, its drivers,
    /// marshals and who has not checked in, the race after it, and when it
    /// is due by the run sheet (pushed back by the race director). The same
    /// next race Start Next would start (NextRound), so the announcer never
    /// calls one race while the button starts another.
    /// </summary>
    private GapFacts GapFactsNow(DateTime now)
    {
        var next = NextRound();

        if (next is null)
        {
            _gapFacts = null;
            return new GapFacts();
        }

        // The phone and the PA agree (the plan's section 7): the drivers'
        // phones flash "You're up next" for the first race still to run
        // that has cars on its grid (UpcomingRaces, PhoneFollow). When Start
        // Next would start a different one - a main not seeded yet, a round
        // with nobody in it - the announcer calls nothing, rather than send
        // drivers to the stand the phone says is someone else's turn.
        // The round just run is passed over, as NextRound passes it: its
        // result can take a moment to be linked to it after the flag.
        //
        // WHY (23 Nov 2026, bug hunt 24): ANY round in the Round box was
        // passed over here. A round picked by hand after the last race was
        // filed is still to run - the phones show it as next - but it was
        // dropped from both sides, so the PA called up, and Auto start
        // started, the race after it. Now the box's round is passed over
        // only while it is the race just run (see RoundJustRun); a picked
        // round makes the two disagree and the call-up is held.
        var justRun = RoundJustRun(
            _activeRound?.Invoke()?.Id,
            _gapFiled is { } filed && filed.Generation == _race.SessionGeneration ? filed : null,
            HasUnfiledRaces);
        // Eight, not four (28 Nov 2026): Get ready looks past two out, as far
        // as its window reaches.
        var upcoming = UpcomingRaces(8)
            .Where(r => !r.OnTrack && !string.Equals(r.RoundId, justRun, StringComparison.Ordinal))
            .ToList();
        var phoneNext = upcoming.Count > 0 ? upcoming[0].RoundId : null;

        if (!string.Equals(phoneNext, next.Id, StringComparison.Ordinal))
        {
            var why = GapWords.PhoneAndPaDisagree(next.RoundLabel, phoneNext is null ? null : upcoming[0].Title);

            if (Gap.FirstTimeTold(why))
            {
                StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [gap] Call-up held - {why}.");
            }

            _gapFacts = null;
            return new GapFacts();
        }

        if (_gapFacts is { } kept && kept.NextId == next.Id && now - kept.ReadUtc < TimeSpan.FromSeconds(5))
        {
            return kept.Facts with { DueUtc = DueFor(next, now) };
        }

        var roster = next.AssignedTransponders
            .Where(t => !string.IsNullOrWhiteSpace(t) && !GhostService.IsGhost(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Not checked in: only when the desk is being used tonight - somebody
        // has been ticked in. A club with no desk would otherwise hear its
        // whole field named as missing.
        var notIn = _checkIns is { Count: > 0 } desk
            ? roster.Where(t => !desk.IsCheckedIn(t)).Select(SpokenNameOf).ToList()
            : new List<string>();

        // Two races out the way the phone counts it too: the race after
        // next that has drivers ("1 race before yours" on their phones).
        var twoOutId = upcoming.Count > 1 ? upcoming[1].RoundId : null;
        var twoOut = twoOutId is null
            ? null
            : OrderedProgram().FirstOrDefault(r => string.Equals(r.Id, twoOutId, StringComparison.Ordinal));

        var facts = new GapFacts
        {
            NextId = next.Id,
            Round = next.RoundLabel,
            ClassName = next.ClassName ?? string.Empty,
            Drivers = roster.Select(SpokenNameOf).ToList(),
            Marshals = MarshalsFor(next),
            NotCheckedIn = notIn,
            TwoOutRound = twoOut?.RoundLabel ?? string.Empty,
            // "Stock and Mod" for a heat two classes share (bug hunt 23):
            // its first class alone left the other's drivers out of the call.
            TwoOutClassName = GapWords.SpokenClassOf(twoOut),
            TwoOutId = twoOut?.Id,
            Track = _events?.Current is { } day
                ? (day.TrackLayoutName.Trim().Length > 0 ? day.TrackLayoutName : day.VenueName).Trim()
                : string.Empty,
            DueUtc = DueFor(next, now),
        };

        facts = facts with
        {
            Upcoming = GapRacesOf(upcoming, next, facts.DueUtc),
            NeedsTech = TechDueOf(upcoming),
            Night = NightWhereNow(now),
            CommentaryWrites = Commentary?.Invoke() is not null && _settings.CommentaryEnabled && !_announcer.Muted,
        };

        _gapFacts = (next.Id, now, facts);
        return facts;
    }

    /// <summary>
    /// The races still to run as the gap says them (28 Nov 2026), the next
    /// first: the phones' list (<paramref name="upcoming"/>), each with its
    /// round, spoken class, drivers by their spoken names, and expected start.
    /// The next race's start is the call-ups' own (DueFor); the rest are the
    /// phones' estimate, moved by the minutes the director pushed back, as
    /// pushing the next race back pushes every race after it.
    /// </summary>
    /// <summary>
    /// Where the night is, for Where we are (28 Nov 2026): tonight's program
    /// (the rounds this page runs), how much of it has run, which part it is
    /// in, when the next part starts by the run sheet, and how late the night
    /// is running. The rule is NightWhereOf; this only reads the stores.
    /// </summary>
    private NightWhere NightWhereNow(DateTime now)
    {
        var program = OrderedProgram();
        var schedule = _daySchedule?.All ?? Array.Empty<ScheduleEntry>();
        var late = _daySchedule?.MinutesLate();

        // WHY (29 Nov 2026, bug hunt 25 #9): on a race day with finals a
        // class's mains aren't rounds until they are built from qualifying,
        // so the count was the heats alone - see NightWhereOf. The same test
        // the night's plan uses for the finals it has still to add
        // (RaceProgramControl.Plan): not a club night, and a class that
        // qualifies with no main yet.
        var mainsToBuild = false;

        try
        {
            mainsToBuild = _events?.Current is { IsLegacy: false, IsClubNight: false }
                           && RaceProgramControl.ClassesAwaitingMains(program, _profiles).Count > 0;
        }
        catch (Exception ex)
        {
            // Where we are without the mains named beats no call-up.
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [gap] Couldn't work out whether the finals are still to be built: {ex.Message}");
        }

        return NightWhereOf(program, late, id => RaceEta.ScheduledUtc(id, schedule, late, now)?.AddMinutes(Gap.PushedBackMinutes), mainsToBuild);
    }

    /// <summary>
    /// The rule behind NightWhereNow, away from the stores. The part is the
    /// next race's: qualifying while qualifiers are still to run, then the
    /// mains. Practice and the pole shootout aren't parts a room is told about.
    /// </summary>
    /// <param name="program">Tonight's rounds in running order.</param>
    /// <param name="dueUtc">A round's run-sheet time by its id, or null.</param>
    /// <param name="mainsToBuild">
    /// A class's finals are still to be built from its qualifying, so the
    /// program is not the whole night yet (bug hunt 25 #9).
    /// </param>
    internal static NightWhere NightWhereOf(IReadOnlyList<RoundDefinition> program, int? minutesLate, Func<string, DateTime?> dueUtc,
        bool mainsToBuild = false)
    {
        var raced = program.Where(r => r.Kind is RoundKind.Qualifier or RoundKind.Main).ToList();
        var left = raced.Where(r => !r.IsRecorded).ToList();
        var run = raced.Count - left.Count;

        // WHY (29 Nov 2026, bug hunt 25 #9): the races built so far were
        // handed over as the night's total. During qualifying on a finals
        // night the program holds only the heats, so the room heard "19 of 20
        // races run tonight, 1 race left in qualifying" and never "then the
        // mains", with ten finals still to come - and the total jumped once
        // they were built. With finals still to build the count is marked as
        // not the whole night (WhereWeAreFacts.NightLine then says no total),
        // and qualifying is followed by the mains whether one is built or not.
        if (left.Count == 0)
        {
            return new NightWhere(run, raced.Count, string.Empty, 0, string.Empty, string.Empty, null, minutesLate, mainsToBuild);
        }

        if (left[0].Kind == RoundKind.Qualifier)
        {
            var qualifiers = left.Count(r => r.Kind == RoundKind.Qualifier);
            var firstMain = left.FirstOrDefault(r => r.Kind == RoundKind.Main);

            return firstMain is null
                ? new NightWhere(run, raced.Count, "qualifying", qualifiers, mainsToBuild ? "the mains" : string.Empty, string.Empty, null,
                    minutesLate, mainsToBuild)
                : new NightWhere(run, raced.Count, "qualifying", qualifiers, "the mains",
                    GapWords.Race(firstMain.RoundLabel, GapWords.SpokenClassOf(firstMain)), dueUtc(firstMain.Id), minutesLate, mainsToBuild);
        }

        return new NightWhere(run, raced.Count, "the mains", left.Count(r => r.Kind == RoundKind.Main), string.Empty, string.Empty, null,
            minutesLate, mainsToBuild);
    }

    /// <summary>The program's rounds by id - the first, should an id ever be there twice.</summary>
    private Dictionary<string, RoundDefinition> ProgramById() =>
        OrderedProgram()
            .GroupBy(r => r.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

    private IReadOnlyList<GapRace> GapRacesOf(IReadOnlyList<UpcomingRace> upcoming, RoundDefinition next, DateTime? nextDue)
    {
        var program = ProgramById();
        var races = new List<GapRace>();
        var pushed = Gap.PushedBackMinutes;

        foreach (var race in upcoming)
        {
            if (race.RoundId is not { } id || !program.TryGetValue(id, out var round))
            {
                continue;
            }

            var isNext = string.Equals(id, next.Id, StringComparison.Ordinal);
            var drivers = race.Grid
                .Where(t => !string.IsNullOrWhiteSpace(t) && !GhostService.IsGhost(t))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(SpokenNameOf)
                .ToList();

            races.Add(new GapRace(id, round.RoundLabel, GapWords.SpokenClassOf(round), drivers,
                isNext ? nextDue : race.EtaUtc?.AddMinutes(pushed)));
        }

        return races;
    }

    /// <summary>
    /// Who in the next few races is not through tech at the desk (28 Nov
    /// 2026), by the same rule as the Next Up bar's "not through tech"
    /// (UninspectedOf). Only from the shared Tech Log, as that bar reads it:
    /// this runs every few seconds, and TechStoreForCheck's fallback reads
    /// the file from disk.
    /// </summary>
    private IReadOnlyList<TechDue> TechDueOf(IReadOnlyList<UpcomingRace> upcoming)
    {
        if (_techInspections is null)
        {
            return Array.Empty<TechDue>();
        }

        var program = ProgramById();
        var due = new List<TechDue>();
        var told = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (race, away) in upcoming.Take(GapRules.MostRacesAhead).Select((r, i) => (r, i)))
        {
            if (race.RoundId is not { } id || !program.TryGetValue(id, out var round))
            {
                continue;
            }

            try
            {
                foreach (var driver in UninspectedOf(round, _raceClasses.All, _techInspections,
                             t => MixedHeats.ClassOfDriver(round, t, _profiles), t => _profiles.Get(t)?.DriverName))
                {
                    // A driver in two of the races is sent once, for the first.
                    if (told.Add(driver.Transponder))
                    {
                        due.Add(new TechDue(SpokenNameOf(driver.Transponder), round.RoundLabel, away, driver.Failed));
                    }
                }
            }
            catch (Exception ex)
            {
                // A call-up without the tech line beats no call-up.
                StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [gap] Couldn't work out who still needs tech for {round.RoundLabel}: {ex.Message}");
            }
        }

        return due;
    }

    /// <summary>When the round is due by the run sheet and how late the day is running, plus any push-back - null when the sheet gives no time, or it passed more than a countdown mark's window ago (DueStill).</summary>
    private DateTime? DueFor(RoundDefinition round, DateTime now)
    {
        // Auto start's own start, when it is counting for this race: the
        // call-ups and countdown marks are then timed to the race actually
        // starting, run sheet or not (11 Nov 2026). Timed to its green, as
        // the Big Screen and the phones count, not to Auto start's Start
        // press (bug hunt 21, 15 Nov 2026), so the room hears the number it
        // reads.
        if (AutoGreenAtUtc(round.Id, now) is { } autoStart)
        {
            return DueStill(autoStart, now);
        }

        if (_daySchedule is null)
        {
            return null;
        }

        var due = RaceEta.ScheduledUtc(round.Id, _daySchedule.All, _daySchedule.MinutesLate(), now);

        if (due is not { } at)
        {
            return null;
        }

        return DueStill(at.AddMinutes(Gap.PushedBackMinutes), now);
    }

    /// <summary>
    /// The due time while it is ahead, and for GapState.MarkWindow after it
    /// passes; null after that.
    /// </summary>
    /// <remarks>
    /// 2026-11-05, Bug hunt 11: this returned null the moment the due time
    /// came, so MarkDue never saw the "Time's up" mark (0) become due and the
    /// ticked box said nothing on the night, though Hear the gap played it.
    /// The time is kept through the mark's window. Every other reader (the
    /// quiet before the call, the long break, {minutes}) checks due > now
    /// itself, so a passed time changes nothing for them.
    /// </remarks>
    internal static DateTime? DueStill(DateTime due, DateTime now) =>
        now - due < GapState.MarkWindow ? due : null;

    /// <summary>A driver as the announcer says them - the announcer name where one is set.</summary>
    private string SpokenNameOf(string transponder)
    {
        var profile = _profiles.Get(transponder);
        var name = profile?.SpokenName;

        return string.IsNullOrWhiteSpace(name)
            ? (string.IsNullOrWhiteSpace(profile?.DriverName) ? transponder : profile!.DriverName!)
            : name;
    }

    /// <summary>
    /// Who marshals the round and on which post, worked out the way the
    /// Marshals dialog and the grid call work it out (MarshalAssigner), so
    /// all three name the same people. Empty when nobody is posted.
    /// </summary>
    private IReadOnlyList<(string Name, string Post)> MarshalsFor(RoundDefinition round) =>
        MarshalPostsFor(round).Select(p => (p.Name, p.Post)).ToList();

    /// <summary>
    /// <see cref="MarshalsFor"/> with each marshal's main transponder and the
    /// transponder they were put down on (12 Nov 2026, setup plan step 8): the
    /// main matches a marshal saying from their phone they're at their post;
    /// the transponder finds their results for the club's marshal rule.
    /// </summary>
    private IReadOnlyList<(string Main, string Name, string Post, string Transponder)> MarshalPostsFor(RoundDefinition round)
    {
        if (_rounds is null)
        {
            return Array.Empty<(string, string, string, string)>();
        }

        try
        {
            var classRounds = MarshalAssigner.ClassRoundsFor(round, _rounds, _events);
            var layout = MarshalAssigner.LayoutFor(classRounds, _trackLayouts);
            var assignment = MarshalAssigner.Assign(classRounds.ToList(), layout, _profiles)
                .FirstOrDefault(a => a.Round.Id == round.Id);

            if (assignment is null)
            {
                return Array.Empty<(string, string, string, string)>();
            }

            return assignment.Posts
                .Where(p => p.IsFilled)
                .Select(p => (MainOf(p.Transponder!), SpokenNameOf(p.Transponder!), p.Name ?? string.Empty, p.Transponder!))
                .ToList();
        }
        catch (Exception ex)
        {
            // A call-up without marshals beats no call-up.
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [gap] Couldn't work out the marshals for {round.RoundLabel}: {ex.Message}");
            return Array.Empty<(string, string, string, string)>();
        }
    }

    /// <summary>Tonight's next race, for Hear the gap on the Between races card - null with nothing next.</summary>
    internal GapFacts? TonightsGapFacts()
    {
        var facts = GapFactsNow(DateTime.UtcNow);
        return facts.HasNext ? facts : null;
    }

    // ==================== The flag row's buttons ====================

    /// <summary>Why Call Up and its menu's calls wait while a race is on track.</summary>
    internal const string WaitsForTheRace = "Call Up waits until the race on track is finished.";

    /// <summary>A race (not practice) is staging, counting down or running: nothing is called over it.</summary>
    private bool RaceOnTrack => _race.State is RaceState.Staging or RaceState.Countdown or RaceState.Racing && !_race.IsPracticeMode;

    /// <summary>
    /// Call Up, F12 and the phone: the next race's call-up now, in the card's
    /// wording, with the marshals straight after when they are ticked.
    /// Counted toward Call-ups per race and restarting the repeat, so the
    /// next automatic one is a full repeat away. Said whatever the caps and
    /// quiet zones - the race director asked for it - but not while muted,
    /// not over a race on track, and not as a second call-up while the last
    /// is still waiting or under GapState.CallUpAgainAfterSeconds old.
    /// </summary>
    /// <param name="who">For MarshalOne and ToTech, the one name picked; null for ToTech is everybody.</param>
    internal string CallUpNow(CallUpChoice choice = CallUpChoice.Next, string? who = null)
    {
        if (RaceOnTrack)
        {
            return Refuse(WaitsForTheRace);
        }

        if (_announcer.Muted)
        {
            return Refuse("The announcer is muted on the Mixer.");
        }

        var now = DateTime.UtcNow;
        var rules = GapRulesNow();
        var facts = GapFactsNow(now);
        Gap.NextRace(facts.NextId);

        switch (choice)
        {
            case CallUpChoice.TwoOut:
                if (facts.TwoOutId is not { } twoOut)
                {
                    return Refuse("Nothing is two races out in the program.");
                }

                Gap.SaidTwoOut(twoOut, now);
                SayGapLine(GapWords.TwoOut(facts.TwoOutRound, facts.TwoOutClassName), "Two races out");
                return $"Called {GapWords.Race(facts.TwoOutRound, facts.TwoOutClassName)} - two races out.";

            case CallUpChoice.MarshalsOnly:
                if (!facts.HasNext || facts.Marshals.Count == 0)
                {
                    return Refuse("Nobody is posted to marshal the next race.");
                }

                Gap.Said(GapLine.Marshals, now);
                SayGapLine(GapWords.Marshals(facts, rules, now), "Marshals");
                return $"Called the marshals for {facts.Round}.";

            case CallUpChoice.NotCheckedIn:
                if (!facts.HasNext || facts.NotCheckedIn.Count == 0)
                {
                    return Refuse("Everyone in the next race is checked in.");
                }

                Gap.Said(GapLine.NotCheckedIn, now);
                SayGapLine(GapWords.NotCheckedIn(facts), "Not checked in");
                return $"Called who is not checked in for {facts.Round}.";

            case CallUpChoice.MarshalOne or CallUpChoice.WhatsNextOne or CallUpChoice.WhatsNextThree
                or CallUpChoice.GetReadyThreeOut or CallUpChoice.GetReadyWindow or CallUpChoice.ToTech:
            {
                var line = MenuCall(choice, who, facts, rules, now);

                if (line.Refusal is { } no)
                {
                    return Refuse(no);
                }

                if (Gap.WhyNotSayAgain(line.Key, line.What, now) is { } sameAgain)
                {
                    return Refuse(sameAgain);
                }

                Gap.SaidByHand(line.Key, now);
                BookMenuCall(choice, who, facts, rules, now);
                StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [gap] Call Up's menu: {line.What}{(_runningRemoteCommand ? " (on the phone)" : string.Empty)}.");
                SayGapLine(line.Text, line.OnAir);
                return line.Answer;
            }
        }

        if (!facts.HasNext)
        {
            return Refuse("The program has nothing next to call up.");
        }

        // The same press again, not a second call - see WhyNotCallUpAgain.
        if (Gap.WhyNotCallUpAgain(facts.Round, now) is { } again)
        {
            return Refuse(again);
        }

        // Said in the console, so a call-up somebody pressed can be told
        // from the automatic one (both are "[gap] Call-up:" lines).
        StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [gap] Call Up pressed{(_runningRemoteCommand ? " on the phone" : string.Empty)} - calling up {facts.Round}.");

        // WHY (23 Nov 2026, bug hunt 24): read CallUps > 0, which a Skip Next Call-up
        // also counts, so the first call-up the room heard after a skip was worded as
        // a reminder for a race it had never been told about. Read before Said below.
        var repeat = Gap.CallUpSaid;
        Gap.Said(GapLine.CallUp, now);
        SayGapLine(GapWords.CallUp(facts, rules, repeat, now), "Call-up");

        // Once a race: not again when they have already been called this
        // gap (Call Up's own "Marshals only" is there to say them again).
        if (Gap.MarshalsFollowACallUp(rules, facts))
        {
            Gap.Said(GapLine.Marshals, now);
            SayGapLine(GapWords.Marshals(facts, rules, now), "Marshals");
        }

        return $"Called up {facts.Round}.";

        string Refuse(string why)
        {
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [gap] Call Up: {why}");
            _remoteRefusal ??= _runningRemoteCommand ? why : null;
            return why;
        }
    }

    /// <summary>Call Up's right-click: Push the next race back a minute - its run-sheet time, the countdown and the next call-up with it.</summary>
    private void PushNextRaceBack()
    {
        var now = DateTime.UtcNow;
        var facts = GapFactsNow(now);
        Gap.NextRace(facts.NextId);
        Gap.PushBack(now);
        _gapFacts = null;

        // +1 min goes in the gap's log (setup plan step 8).
        if (facts.HasNext)
        {
            NoteGap(facts.NextId, GapNoteKind.PushedBack, now, TimeSpan.FromMinutes(1));
        }

        StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [gap] {(facts.HasNext ? facts.Round : "The next race")} pushed back a minute "
                              + $"({Plural.Of(Gap.PushedBackMinutes, "minute")} in all) - the call-ups and countdown move with it.");
    }

    /// <summary>
    /// Hold Talk, F10 and the phone: stops everything between races except
    /// the race itself - the director's filler, sponsor reads, the hand-over,
    /// call-ups and the automatic countdown - and lets it go again. The same
    /// hold as the Broadcast window's Hold when commentary is on, so either
    /// shows on both; with commentary off it is this page's alone.
    /// </summary>
    internal bool ToggleTalkHold()
    {
        var hold = !TalkHeld;
        _talkHeld = hold;

        if (!hold)
        {
            Gap.Resumed(DateTime.UtcNow);
        }

        // The strip keeps a hold only while commentary is on - it lets one go
        // when it hides - so it is only told then.
        if (Commentary?.Invoke() is not null && _settings.CommentaryEnabled)
        {
            _announcerStrip.SetHolding(hold);
        }
        else if (hold)
        {
            EndRecapShow("the talk was held from Race Control");
        }

        StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [gap] " + (hold
            ? "Between-race talk held - press Resume Talk or F10."
            : "Between-race talk resumed."));

        ShowTalkHold();
        UpdateOnAirBar();
        _nextUpDueUtc = DateTime.MinValue;
        return hold;
    }

    /// <summary>
    /// Skip, F9 and the phone, pressed: the line on air now stops and the
    /// show moves on to its next part - a recap goes on to the honours, the
    /// gap to its next line. Only between races: during a race the line on
    /// air can be a flag call, which nothing here may cut.
    /// </summary>
    internal string SkipPart()
    {
        if (_race.State is not (RaceState.Finished or RaceState.Idle) || _race.IsPracticeMode)
        {
            return "Skip works between races - during one, the line on air can be a flag call.";
        }

        var what = _announcer.OnAirNow;

        if (StopTheReplay() | AnnouncementService.StopCurrentPlayback())
        {
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [show] Skipped {(what is { Length: > 0 } ? what : "the line on air")} - on to the next part.");
            return $"Skipped {(what is { Length: > 0 } ? what : "the line on air")}.";
        }

        return "Nothing is on air to skip.";
    }

    /// <summary>
    /// Skip held for a second: the whole recap show ends, as the Broadcast
    /// window's Skip ends it - or, while On Air is opening the race, On Air
    /// is skipped and the race staged, as holding 0 does.
    ///
    /// WHY (16 Nov 2026, Asher: "the skip flag button doesn't skip the
    /// playing ai segment. You hold it until it's supposed to skip and it
    /// goes back to playing"). On Air's opening, driver introductions and
    /// pit lane are not a recap show or a segment block, so the hold went to
    /// SkipWhatIsOnAir, which said "none is on air" in the log and let the
    /// opening play on - four holds in a row on the night it was found.
    /// </summary>
    private void SkipWholeShow()
    {
        if (OnAirRunning)
        {
            SkipOnAirToStage();
            return;
        }

        SkipWhatIsOnAir();
    }

    /// <summary>What holding Skip does now, as the strip finishes "Keep holding to …".</summary>
    internal string SkipHoldDoing => OnAirRunning ? OnAirHoldDoing : "end the recap show";

    /// <summary>The flag row's Hold Talk as the hold stands - amber "Resume Talk" while held.</summary>
    private void ShowTalkHold()
    {
        var held = TalkHeld;
        var caption = held ? ResumeTalkCaption : HoldTalkCaption;

        if (!string.Equals(_btnBarHoldTalk.Text, caption, StringComparison.Ordinal))
        {
            _btnBarHoldTalk.Text = caption;
        }

        if (_btnBarHoldTalk.Tag is not ValueTuple<bool, Color> styled || styled.Item1 != held || styled.Item2 != _btnBarHoldTalk.BackColor)
        {
            AppTheme.StyleButton(_btnBarHoldTalk, held ? AppTheme.ButtonKind.Warning : AppTheme.ButtonKind.Auto);
            _btnBarHoldTalk.Tag = (held, _btnBarHoldTalk.BackColor);
        }
    }

    private const string HoldTalkCaption = "Hold Talk";
    private const string ResumeTalkCaption = "Resume Talk";

    /// <summary>Skip greyed out when nothing is on air, Call Up when the program has nothing next - on the clock tick.</summary>
    private void UpdateGapButtons()
    {
        var onAir = _speaking || _replayCut is not null || Volatile.Read(ref _recapShow) is { Stop.IsCancellationRequested: false };

        if (_btnBarSkip.Enabled != onAir)
        {
            _btnBarSkip.Enabled = onAir;
        }

        var next = _nextWaiting;

        if (_btnBarCallUp.Enabled != next)
        {
            _btnBarCallUp.Enabled = next;
        }

        ShowTalkHold();
    }

    /// <summary>The Broadcast window's Between races row, when it has changed.</summary>
    private void ShowGapInBroadcast(string said)
    {
        if (string.Equals(_gapSaid, said, StringComparison.Ordinal))
        {
            return;
        }

        _gapSaid = said;
        _broadcastWindow?.ShowGap(said);
    }

    /// <summary>The Broadcast window's skip for the next call-up: counted as said, and the next is a full repeat away.</summary>
    private void SkipNextCallUp()
    {
        var now = DateTime.UtcNow;
        var facts = GapFactsNow(now);

        if (!facts.HasNext)
        {
            return;
        }

        Gap.NextRace(facts.NextId);
        Gap.SkipCallUp(now);
        StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [gap] The next call-up for {facts.Round} was skipped from the Broadcast window.");
    }

    /// <summary>
    /// Say Where We Are again (28 Nov 2026, decision 3, "with the option to
    /// run again"): plays the last Where we are again from the audio the room
    /// heard, as Play Again does - so it costs nothing - but only while it is
    /// still true for the next race (GapState.WhyNotSayWhereWeAreAgain).
    /// </summary>
    internal string SayWhereWeAreAgain()
    {
        var now = DateTime.UtcNow;
        var facts = GapFactsNow(now);

        // WHY (29 Nov 2026, Asher: phone remote look back): it waited only for
        // mute and for being out of date, so from the run sheet's Call to the
        // Stand (there mid-race) or the phone's MORE CALLS it played over a
        // race on track. It waits for the race, as Call Up does.
        if (RaceOnTrack)
        {
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [gap] Say Where We Are again: {WaitsForTheRace}");
            return WaitsForTheRace;
        }

        if (_announcer.Muted)
        {
            return "The announcer is muted on the Mixer.";
        }

        if (Gap.WhyNotSayWhereWeAreAgain(facts, now) is { } why)
        {
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [gap] Say Where We Are again: {why}");
            return why;
        }

        var lines = WhereWeAreLines(_announcer.Said);

        return lines.Count == 0
            ? "Where we are isn't kept to play again any more."
            : PlayLinesAgain(lines, "Say Where We Are again");
    }

    /// <summary>
    /// The last Where we are among tonight's kept lines (newest first), as
    /// one piece: every line of its exchange, in the order they were said.
    /// Empty when there is none.
    /// </summary>
    internal static IReadOnlyList<SaidLine> WhereWeAreLines(IReadOnlyList<SaidLine> log)
    {
        var label = ShowBlock.NameFor(SegmentKind.WhereWeAre);

        return log.FirstOrDefault(l => string.Equals(l.Label, label, StringComparison.Ordinal)) is { } last
            ? log.Where(l => l.Group == last.Group).OrderBy(l => l.N).ToList()
            : Array.Empty<SaidLine>();
    }

    /// <summary>What one of Call Up's right-click items would say, or why it can't - see <see cref="MenuCall"/>.</summary>
    /// <param name="Text">The words said.</param>
    /// <param name="OnAir">What the On Air bar calls it.</param>
    /// <param name="What">The call as the console and a refusal name it: "Sam's marshal call".</param>
    /// <param name="Answer">What the button that was pressed shows back: "Called Sam to Turn 1."</param>
    /// <param name="Key">The item and the name, for WhyNotSayAgain.</param>
    /// <param name="Refusal">Why it can't go, in the words the button shows back - null when it can.</param>
    internal sealed record MenuLine(string Text, string OnAir, string What, string Answer, string Key, string? Refusal);

    /// <summary>The races To tech looks at from the menu: the next three, whatever the card says for the gap.</summary>
    internal const int MenuTechRaces = 3;

    /// <summary>
    /// What one of the new right-click items says (28 Nov 2026), worked out
    /// from the facts alone - so the menu's tips show the very words the
    /// press says, and the rules are tested without a window. Pure.
    /// </summary>
    internal static MenuLine MenuCall(CallUpChoice choice, string? who, GapFacts facts, GapRules rules, DateTime nowUtc)
    {
        MenuLine No(string why) => new(string.Empty, string.Empty, string.Empty, why, string.Empty, why);

        switch (choice)
        {
            case CallUpChoice.MarshalOne:
            {
                if (!facts.HasNext)
                {
                    return No("The program has nothing next.");
                }

                // WHY (29 Nov 2026, bug hunt 25 #25): the marshal was found by
                // the name the announcer says, and the first one with it was
                // taken. With two marshals said the same way (a father and
                // son, two called Chris) picking "Chris - Turn 4" said, and
                // answered, "Chris ... Turn 1" - the wrong corner. A shared
                // name is now picked with its post (MarshalPick), and a pick
                // that fits two different posts is refused rather than
                // guessed. The key carries the post too, so calling the
                // second isn't taken as the first said again.
                var picked = facts.Marshals
                    .Where(m => string.Equals(MarshalPick(m, facts.Marshals), who, StringComparison.OrdinalIgnoreCase))
                    .Distinct()
                    .ToList();

                if (picked.Count == 0 && facts.Marshals.Count(m => string.Equals(m.Name, who, StringComparison.OrdinalIgnoreCase)) > 1)
                {
                    return No($"More than one marshal for {facts.Round.Trim()} is called {who}. Pick the one you mean by their post.");
                }

                if (picked.Count != 1)
                {
                    return No(picked.Count == 0
                        ? $"{who} isn't posted to marshal {facts.Round.Trim()}."
                        : $"More than one marshal for {facts.Round.Trim()} is called {picked[0].Name}. Use All marshals instead.");
                }

                var marshal = picked[0];
                var where = marshal.Post.Trim().Length > 0 ? $" to {marshal.Post.Trim()}" : string.Empty;
                return new MenuLine(GapWords.MarshalOne(marshal.Name, marshal.Post, facts.Round), "Marshals", $"{marshal.Name}'s marshal call",
                    $"Called {marshal.Name}{where}.", "marshal:" + MarshalPick(marshal, facts.Marshals), null);
            }

            case CallUpChoice.WhatsNextOne or CallUpChoice.WhatsNextThree:
            {
                if (facts.Upcoming.Count == 0)
                {
                    return No("The program has nothing next.");
                }

                var races = choice == CallUpChoice.WhatsNextOne ? 1 : GapRules.MostRacesAhead;
                return new MenuLine(GapWords.WhatsNext(facts, races, nowUtc), "What's next", "what's next",
                    races == 1 ? "Said what's next." : $"Said the next {Plural.Of(Math.Min(races, facts.Upcoming.Count), "race")}.",
                    $"whatsnext:{races}", null);
            }

            case CallUpChoice.GetReadyThreeOut:
            {
                if (facts.Upcoming.Count < 3)
                {
                    return No("Nothing is three races out in the program.");
                }

                var race = facts.Upcoming[2];
                return new MenuLine(GapWords.GetReady(new[] { race }, byTime: false, rules.GetReadyMinutes), "Get ready", "get ready",
                    $"Called {GapWords.Race(race.Round, race.ClassName)} to get ready.", "getready:three", null);
            }

            case CallUpChoice.GetReadyWindow:
            {
                if (facts.Upcoming.Count < 3)
                {
                    return No("Nothing is three races out in the program.");
                }

                var (races, byTime) = GapWords.GetReadyRaces(facts, rules, nowUtc);

                if (!byTime)
                {
                    return No("The run sheet has no times for the races further out. Use Three races out instead.");
                }

                if (races.Count == 0)
                {
                    return No($"Nothing past two races out is due in the next {Plural.Of(rules.GetReadyMinutes, "minute")}.");
                }

                return new MenuLine(GapWords.GetReady(races, byTime: true, rules.GetReadyMinutes), "Get ready", "get ready",
                    $"Called {Plural.Of(races.Count, "race")} to get ready.", "getready:window", null);
            }

            case CallUpChoice.ToTech:
            {
                var due = GapWords.TechDueFor(facts, MenuTechRaces);

                if (who is not null)
                {
                    due = due.Where(t => string.Equals(t.Name, who, StringComparison.OrdinalIgnoreCase)).ToList();

                    if (due.Count == 0)
                    {
                        return No($"{who} isn't waiting on tech.");
                    }

                    return new MenuLine(GapWords.ToTech(due), "To tech", $"{due[0].Name}'s call to tech",
                        $"Sent {due[0].Name} to tech.", "tech:" + due[0].Name, null);
                }

                if (due.Count == 0)
                {
                    return No("Everyone in the next three races is through tech.");
                }

                return new MenuLine(GapWords.ToTech(due), "To tech", "the call to tech",
                    $"Sent {Plural.Of(due.Count, "driver")} to tech.", "tech:everyone", null);
            }

            default:
                return No("That isn't one of Call Up's menu items.");
        }
    }

    /// <summary>
    /// What picking one marshal sends to <see cref="MenuCall"/> (the laptop's
    /// menu and the phone's MORE CALLS alike): the name the announcer says,
    /// and - only when another marshal posted for the race is said the same
    /// way - the post after it, as the menu shows it: "Chris - Turn 4".
    /// A name nobody shares stays the bare name (bug hunt 25 #25).
    /// </summary>
    internal static string MarshalPick((string Name, string Post) marshal, IReadOnlyList<(string Name, string Post)> posted) =>
        posted.Count(m => string.Equals(m.Name, marshal.Name, StringComparison.OrdinalIgnoreCase)) > 1 && marshal.Post.Trim().Length > 0
            ? $"{marshal.Name} - {marshal.Post.Trim()}"
            : marshal.Name;

    /// <summary>
    /// Books a right-click call with the gap, so the automatic lines don't say
    /// it again this gap: What's next, Get ready by the races it told, and To
    /// tech when it sent everybody. One marshal or one driver picked by name
    /// is not the whole call - the rest of them still need it.
    /// </summary>
    internal static void BookMenuCall(CallUpChoice choice, string? who, GapFacts facts, GapRules rules, DateTime nowUtc, GapState gap)
    {
        switch (choice)
        {
            case CallUpChoice.WhatsNextOne or CallUpChoice.WhatsNextThree:
                gap.Said(GapLine.WhatsNext, nowUtc);
                break;
            case CallUpChoice.GetReadyThreeOut when facts.Upcoming.Count >= 3:
                gap.SaidGetReady(new[] { facts.Upcoming[2].Id }, nowUtc);
                break;
            case CallUpChoice.GetReadyWindow:
                gap.SaidGetReady(GapWords.GetReadyRaces(facts, rules, nowUtc).Races.Select(r => r.Id), nowUtc);
                break;
            case CallUpChoice.ToTech when who is null:
                gap.Said(GapLine.Tech, nowUtc);
                break;
        }
    }

    private void BookMenuCall(CallUpChoice choice, string? who, GapFacts facts, GapRules rules, DateTime nowUtc) =>
        BookMenuCall(choice, who, facts, rules, nowUtc, Gap);

    /// <summary>
    /// The right-click menu on Call Up and on the run sheet's Call to the
    /// Stand - one each, as a menu can only belong to one button, built here
    /// so the two are always the same menu (28 Nov 2026, Asher: "its the call
    /// to the stand button on run sheet"). <paramref name="answered"/> is
    /// given what a pick said back, for a button that shows it (the run
    /// sheet's card); Race Control's own answers go to the console.
    /// </summary>
    internal ContextMenuStrip CallUpMenu(Action<string>? answered = null)
    {
        void Answer(string said) => answered?.Invoke(said);

        var menu = new ContextMenuStrip { Font = AppTheme.BodyFont, ShowImageMargin = false, ShowItemToolTips = true };
        var pushBack = new ToolStripMenuItem("Push the next race back 1 minute", null, (_, _) =>
        {
            PushNextRaceBack();
            Answer($"Pushed the next race back a minute ({Plural.Of(Gap.PushedBackMinutes, "minute")} in all).");
        });

        var whatsNext = new ToolStripMenuItem("What's next");
        var nextOne = new ToolStripMenuItem("Next race only", null, (_, _) => Answer(CallUpNow(CallUpChoice.WhatsNextOne)));
        var nextThree = new ToolStripMenuItem("Next three races", null, (_, _) => Answer(CallUpNow(CallUpChoice.WhatsNextThree)));
        whatsNext.DropDownItems.AddRange(new ToolStripItem[] { nextOne, nextThree });

        var twoOut = new ToolStripMenuItem("Call up two races out", null, (_, _) => Answer(CallUpNow(CallUpChoice.TwoOut)));

        var getReady = new ToolStripMenuItem("Get ready");
        var threeOut = new ToolStripMenuItem("Three races out", null, (_, _) => Answer(CallUpNow(CallUpChoice.GetReadyThreeOut)));
        var window = new ToolStripMenuItem("Everyone in the next 15 minutes", null, (_, _) => Answer(CallUpNow(CallUpChoice.GetReadyWindow)));
        getReady.DropDownItems.AddRange(new ToolStripItem[] { threeOut, window });

        var marshals = new ToolStripMenuItem("Marshals");
        var allMarshals = new ToolStripMenuItem("All marshals", null, (_, _) => Answer(CallUpNow(CallUpChoice.MarshalsOnly)));
        marshals.DropDownItems.Add(allMarshals);

        var tech = new ToolStripMenuItem("To tech");
        var allTech = new ToolStripMenuItem("Everyone still to inspect (next 3 races)", null, (_, _) => Answer(CallUpNow(CallUpChoice.ToTech)));
        tech.DropDownItems.Add(allTech);

        var notIn = new ToolStripMenuItem("Not checked in", null, (_, _) => Answer(CallUpNow(CallUpChoice.NotCheckedIn)));
        var sayAgain = new ToolStripMenuItem("Say Where We Are again", null, (_, _) => Answer(SayWhereWeAreAgain()));
        var sayAgainLine = new ToolStripSeparator();

        menu.Items.AddRange(new ToolStripItem[]
        {
            pushBack, new ToolStripSeparator(), whatsNext, twoOut, getReady, new ToolStripSeparator(), marshals, tech, notIn,
            sayAgainLine, sayAgain,
        });

        // Each submenu asks for its items' tips, which MenuTips themes below.
        foreach (var sub in new[] { whatsNext, getReady, marshals, tech })
        {
            sub.DropDown.ShowItemToolTips = true;
        }

        // What each can do and say, read as the menu opens rather than kept
        // up to date every second for a menu almost never opened. The names
        // in Marshals and To tech are filled then too, so none is ever a name
        // from an earlier race.
        menu.Opening += (_, _) =>
        {
            var now = DateTime.UtcNow;
            var facts = GapFactsNow(now);
            var rules = GapRulesNow();

            void Show(ToolStripMenuItem item, MenuLine line)
            {
                item.Enabled = line.Refusal is null;
                item.ToolTipText = line.Refusal ?? line.Text;
            }

            pushBack.Enabled = facts.HasNext;

            Show(nextOne, MenuCall(CallUpChoice.WhatsNextOne, null, facts, rules, now));
            Show(nextThree, MenuCall(CallUpChoice.WhatsNextThree, null, facts, rules, now));
            whatsNext.Enabled = nextOne.Enabled;

            twoOut.Enabled = facts.TwoOutId is not null;
            twoOut.ToolTipText = facts.TwoOutId is null
                ? "Nothing is two races out in the program."
                : GapWords.TwoOut(facts.TwoOutRound, facts.TwoOutClassName);

            window.Text = $"Everyone in the next {Plural.Of(rules.GetReadyMinutes, "minute")}";
            Show(threeOut, MenuCall(CallUpChoice.GetReadyThreeOut, null, facts, rules, now));
            Show(window, MenuCall(CallUpChoice.GetReadyWindow, null, facts, rules, now));
            getReady.Enabled = threeOut.Enabled || window.Enabled;

            var posted = facts.HasNext ? facts.Marshals : Array.Empty<(string Name, string Post)>();
            FillNames(marshals, allMarshals,
                // The pick, not the bare name: two marshals said the same way are told apart by post (bug hunt 25 #25).
                posted.Select(m => (MarshalPick(m, posted), m.Post.Trim().Length > 0 ? $"{m.Name} - {m.Post.Trim()}" : m.Name, GapWords.MarshalOne(m.Name, m.Post, facts.Round))),
                pick => Answer(CallUpNow(CallUpChoice.MarshalOne, pick)));
            allMarshals.Text = facts.HasNext ? $"All marshals for {facts.Round.Trim()}" : "All marshals";
            allMarshals.Enabled = posted.Count > 0;
            allMarshals.ToolTipText = posted.Count > 0 ? GapWords.Marshals(facts, rules, now) : "Nobody is posted to marshal the next race.";
            marshals.Enabled = posted.Count > 0;

            var needsTech = GapWords.TechDueFor(facts, MenuTechRaces);
            FillNames(tech, allTech,
                needsTech.Select(t => (t.Name, t.Failed ? $"{t.Name} ({t.Round.Trim()}, failed)" : $"{t.Name} ({t.Round.Trim()})",
                    MenuCall(CallUpChoice.ToTech, t.Name, facts, rules, now).Text)),
                name => Answer(CallUpNow(CallUpChoice.ToTech, name)));
            Show(allTech, MenuCall(CallUpChoice.ToTech, null, facts, rules, now));

            // Only while somebody in the next races still needs tech - a club
            // that never inspects has no use for it.
            tech.Visible = needsTech.Count > 0;

            notIn.Visible = facts.HasNext && facts.NotCheckedIn.Count > 0;
            notIn.ToolTipText = notIn.Visible ? GapWords.NotCheckedIn(facts) : string.Empty;

            // Only once Where we are has been said for the next race; greyed with why once it isn't true any more,
            // and while a race is on track (Call to the Stand's menu opens mid-race).
            var whyNotAgain = RaceOnTrack ? WaitsForTheRace : Gap.WhyNotSayWhereWeAreAgain(facts, now);
            sayAgain.Visible = Gap.WhereWeAreSaid;
            sayAgainLine.Visible = sayAgain.Visible;
            sayAgain.Enabled = whyNotAgain is null && !_announcer.Muted;
            sayAgain.ToolTipText = whyNotAgain ?? (_announcer.Muted ? "The announcer is muted on the Mixer." : "Plays Where we are again, as the room heard it.");
        };

        AppTheme.StyleContextMenu(menu);

        foreach (var sub in new[] { whatsNext, getReady, marshals, tech })
        {
            MenuTips.Attach(sub.DropDown);
        }

        return menu;
    }

    /// <summary>
    /// Call Up's choices for the phone remote's MORE CALLS, read now as the
    /// menu reads them when it opens (see RemoteCalls). UI thread.
    /// </summary>
    internal IReadOnlyList<RemoteCall> RemoteCallMenu()
    {
        var now = DateTime.UtcNow;
        var facts = GapFactsNow(now);
        Gap.NextRace(facts.NextId);

        return RemoteCalls.Of(facts, GapRulesNow(), now, Gap.WhereWeAreSaid, Gap.WhyNotSayWhereWeAreAgain(facts, now), _announcer.Muted,
            RaceOnTrack ? WaitsForTheRace : null);
    }

    /// <summary>
    /// One of MORE CALLS' picks from the phone, run as the menu item runs it
    /// (29 Nov 2026, call-up menu plan step 6). A refusal is noted for the
    /// phone's answer, as every other between-races button's is.
    /// </summary>
    internal string RunRemoteCall(string pick, string? who)
    {
        switch (pick)
        {
            case "pushback":
            {
                if (!GapFactsNow(DateTime.UtcNow).HasNext)
                {
                    const string nothing = "The program has nothing next.";
                    NoteRemoteRefusal(nothing);
                    return nothing;
                }

                PushNextRaceBack();
                return $"Pushed the next race back a minute ({Plural.Of(Gap.PushedBackMinutes, "minute")} in all).";
            }

            case "wherewe":
            {
                var said = SayWhereWeAreAgain();

                if (!said.StartsWith("Say Where We Are again:", StringComparison.Ordinal))
                {
                    NoteRemoteRefusal(said);
                }

                return said;
            }
        }

        // CallUpNow notes its own refusals for the phone (see its Refuse).
        return CallUpNow(pick switch
        {
            "next1" => CallUpChoice.WhatsNextOne,
            "next3" => CallUpChoice.WhatsNextThree,
            "twoout" => CallUpChoice.TwoOut,
            "ready3" => CallUpChoice.GetReadyThreeOut,
            "readywindow" => CallUpChoice.GetReadyWindow,
            "marshals" => CallUpChoice.MarshalsOnly,
            "marshal" => CallUpChoice.MarshalOne,
            "tech" or "techone" => CallUpChoice.ToTech,
            "notin" => CallUpChoice.NotCheckedIn,
            _ => throw new ArgumentOutOfRangeException(nameof(pick), pick, "Not one of Call Up's choices."),
        }, pick is "marshal" or "techone" ? who : null);
    }

    /// <summary>
    /// A submenu's names, after its fixed first item and a line. The last
    /// opening's names are disposed, so a menu opened all night keeps none
    /// of them. Just the fixed item when there are no names. Each name's
    /// tip is the words it will say, as every other item's is.
    /// </summary>
    internal static void FillNames(ToolStripMenuItem sub, ToolStripMenuItem first, IEnumerable<(string Name, string Label, string Words)> names,
        Action<string> picked)
    {
        foreach (var old in sub.DropDownItems.Cast<ToolStripItem>().Where(i => !ReferenceEquals(i, first)).ToList())
        {
            sub.DropDownItems.Remove(old);
            old.Dispose();
        }

        var list = names.ToList();

        if (list.Count == 0)
        {
            return;
        }

        sub.DropDownItems.Add(new ToolStripSeparator());

        foreach (var (name, label, words) in list)
        {
            var item = new ToolStripMenuItem(label, null, (_, _) => picked(name)) { Font = AppTheme.BodyFont, ToolTipText = words };
            sub.DropDownItems.Add(item);
            MenuTips.AttachItem(sub.DropDown, item);
        }
    }

    /// <summary>
    /// Skip, Hold Talk and Call Up on the flag row after the flag. Skip is a
    /// click and a hold: a click (a hold let go early) stops the line on air,
    /// and held for the second the red flag takes, it ends the whole recap
    /// show - so the bigger of the two is never done by a stray tap.
    /// </summary>
    private void BuildTalkButtons()
    {
        var skip = new HoldToAct(_btnBarSkip, () => SkipHoldDoing, SkipWholeShow);

        skip.Changed += h => _holdStrip.Follow(h);
        skip.Changed += _ => MoveDeskIfOwed();
        skip.CalledOff += h =>
        {
            _holdStrip.Follow(h);

            // Let go over the button: the click. Dragged off it, nothing -
            // as for any button.
            if (_btnBarSkip.ClientRectangle.Contains(_btnBarSkip.PointToClient(Cursor.Position)))
            {
                SkipPart();
            }
        };

        _btnBarSkip.Paint += (_, e) => skip.PaintOver(e.Graphics, _btnBarSkip.ClientRectangle, _btnBarSkip.ForeColor, null);
        _btnBarSkip.AccessibleDescription = "Click to skip the line on air; press and hold for about a second to end the recap show.";
        _holds.Add(skip);

        _btnBarHoldTalk.Click += (_, _) => ToggleTalkHold();

        _btnBarCallUp.Click += (_, _) => CallUpNow();
        _btnBarCallUp.ContextMenuStrip = CallUpMenu();
    }
}
