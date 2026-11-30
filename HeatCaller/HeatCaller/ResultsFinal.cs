namespace HeatCaller;

/// <summary>
/// When a race's result alert may go to the phones (29 Nov 2026, Asher:
/// "results notification should only go out once the race director has
/// closed the provisional period ... not only when it closes but after the
/// director signs off on any changes ... make the default timer+open queries
/// but have the option to do it 100% director approval").
///
/// WHY: "Your result is in" (and a follower's "Sam P finished 2nd") went to
/// the phones the moment a race was filed - while its result was still
/// provisional. A query upheld a minute later changed the place, and the
/// driver had already been told the wrong one. Now a qualifying round's or a
/// main's results are HELD until they are final:
///
/// - by default, once the protest window has run out AND every query asked
///   about a race in that round has been answered at the desk;
/// - with "Only the race director makes results final" on (Club Website
///   page), only once the director presses Make Results Final;
/// - either way, Make Results Final on Next Steps makes them final at once.
///
/// Once final, a round stays final (RaceEvent.FinalResults), so a later Edit
/// Result or a re-opened query never holds - or alerts - it again. The
/// laptop marks a held race "held" on the driver's night and the result
/// document; the relay alerts when that mark goes. Pure: MainForm reads the
/// stores and asks here.
/// </summary>
internal static class ResultsFinal
{
    /// <summary>Why a round's results are not final yet - or None, they are.</summary>
    public enum Hold
    {
        /// <summary>Final: the alert can go.</summary>
        None,

        /// <summary>Other heats of the round are still to run, so its window has not opened.</summary>
        RoundRunning,

        /// <summary>The protest window is still open.</summary>
        Window,

        /// <summary>A query about a race in the round is still waiting at the desk.</summary>
        Query,

        /// <summary>The club makes only the director's say-so final, and they have not given it.</summary>
        Director,
    }

    /// <summary>
    /// Why a round's results are held, or None.
    /// <paramref name="counts"/> is false for anything with no protest
    /// window to wait for (a practice, a demo, a race with no round, a race
    /// not of the race day open) - those go at once, as they always did.
    /// <paramref name="window"/> is the round's window (ProtestWindow.ForRound),
    /// null while its other heats are still to run.
    /// <paramref name="minutes"/> is the protest window in force: 0 with the
    /// timer rule means no window, final at once - as before.
    /// </summary>
    public static Hold HoldFor(bool counts, int minutes, bool directorOnly, ProtestWindow.RoundWindow? window, bool madeFinal,
        bool queryWaiting, DateTime nowUtc)
    {
        if (!counts || madeFinal)
        {
            return Hold.None;
        }

        if (!directorOnly && minutes <= 0)
        {
            return Hold.None;
        }

        if (window is null)
        {
            return Hold.RoundRunning;
        }

        if (minutes > 0 && nowUtc < window.ClosesAtUtc)
        {
            return Hold.Window;
        }

        if (queryWaiting)
        {
            return Hold.Query;
        }

        return directorOnly ? Hold.Director : Hold.None;
    }

    /// <summary>Whether a hold is the kind Make Results Final can end - a round still running cannot be made final.</summary>
    public static bool CanMakeFinal(Hold hold) => hold is Hold.Window or Hold.Query or Hold.Director or Hold.RoundRunning;

    /// <summary>Whether the screens say "provisional" for a hold: not for a round still being run, which they never did.</summary>
    public static bool ShowsProvisional(Hold hold) => hold is Hold.Window or Hold.Query or Hold.Director;

    /// <summary>A round still being run shows on the strip only once its last heat in has been waiting this long - before that it is just the night going on.</summary>
    public static readonly TimeSpan RoundRunningShownAfter = TimeSpan.FromMinutes(20);

    /// <summary>"Q3", "Race 2", "qualifying" or the heat's own label - what a round is called before its window opens.</summary>
    private static string RoundName(RoundDefinition round, IReadOnlyList<RoundDefinition> classDayRounds)
    {
        var label = string.IsNullOrWhiteSpace(round.RoundLabel) ? "the round" : round.RoundLabel.Trim();

        if (round.Kind != RoundKind.Qualifier)
        {
            return label;
        }

        return HeatBalanceForm.RoundKeyFor(round, classDayRounds) switch
        {
            null => label,
            "" => "qualifying",
            var key => label.StartsWith("Race", StringComparison.OrdinalIgnoreCase) ? $"Race {key[1..]}" : key,
        };
    }

    /// <summary>The key a final round is kept under on the race day: its class and its window.</summary>
    public static string Key(string className, string windowKey) => $"{(className ?? string.Empty).Trim()}|{windowKey}";

    /// <summary>
    /// The window key of the round a race is in, read from the round itself
    /// - the same key ProtestWindow.ForRound gives its window ("Q2", or "#"
    /// and the round's id for a main or a heat of its own). Read without the
    /// window, so a round made final stays final when a heat of it is
    /// deleted and put back, run again or added, and its window goes away
    /// for a while: its drivers must not be held, and told, a second time.
    /// </summary>
    /// <summary>
    /// When a round went final, by any key it has had - or null. An
    /// unnumbered qualifier's key is "Q" while every qualifier of the class is
    /// unnumbered and its own "#" key once a numbered round is added beside
    /// it (look-back, 29 Nov 2026), so both are looked for: either way it
    /// stays final, and nobody is told twice.
    /// </summary>
    public static DateTime? FinalOf(IReadOnlyDictionary<string, DateTime> finals, string className, RoundDefinition round, IReadOnlyList<RoundDefinition> classDayRounds)
    {
        var keys = new List<string> { Key(className, WindowKeyOf(round, classDayRounds)) };

        if (round.Kind == RoundKind.Qualifier && HeatBalanceForm.RoundKeyFor(round, new[] { round }) is { Length: 0 })
        {
            keys.Add(Key(className, "Q"));
            keys.Add(Key(className, "#" + round.Id));
        }

        foreach (var key in keys)
        {
            if (finals.TryGetValue(key, out var at))
            {
                return at;
            }
        }

        return null;
    }

    public static string WindowKeyOf(RoundDefinition round, IReadOnlyList<RoundDefinition> classDayRounds)
    {
        if (round.Kind != RoundKind.Qualifier)
        {
            return "#" + round.Id;
        }

        var key = HeatBalanceForm.RoundKeyFor(round, classDayRounds);
        return key is null ? "#" + round.Id : "Q" + key;
    }

    /// <summary>One class's say on one race: why it is held (or None), its window, and when it went final.</summary>
    public readonly record struct Decision(Hold Hold, ProtestWindow.RoundWindow? Window, string? Key, DateTime? FinalAt, bool JustWentFinal);

    /// <summary>
    /// Everything MainForm reads for one race and one of its classes, turned
    /// into a Decision. <paramref name="round"/> is the race's round, null
    /// for none; <paramref name="tonight"/> whether it is a round of the race
    /// day open (false with none open). <paramref name="finals"/> is the day's
    /// RaceEvent.FinalResults. <paramref name="queriesWaiting"/> counts the
    /// waiting queries about any race of the round's window. JustWentFinal
    /// says to keep it final now (the window ran out with nothing waiting).
    /// </summary>
    public static Decision Decide(SessionRecord race, RoundDefinition? round, bool tonight, string className,
        IReadOnlyList<RoundDefinition> classDayRounds, Func<string, SessionRecord?> sessionOf, int minutes, bool directorOnly,
        IReadOnlyDictionary<string, DateTime> finals, int queriesWaiting, DateTime nowUtc)
    {
        var none = new Decision(Hold.None, null, null, null, false);

        if (race.IsNotScored() || round is not { Kind: RoundKind.Qualifier or RoundKind.Main } || !tonight)
        {
            return none;
        }

        // Final once is final for good - looked up from the round, before
        // anything about its window, so a heat deleted and put back (or run
        // again) never holds a final round's drivers a second time.
        var key = Key(className, WindowKeyOf(round, classDayRounds));

        if (FinalOf(finals, className, round, classDayRounds) is { } madeFinalAt)
        {
            // A heat run again after the round went final is news from when
            // it ended (bug-hunt look-back, 29 Nov 2026): the round's old
            // final time made its followers' alert look stale.
            return none with { Key = key, FinalAt = race.EndedAtUtc > madeFinalAt ? race.EndedAtUtc : madeFinalAt };
        }

        // No window and no director (29 Nov 2026, look-back): final at once,
        // as before - but under the round's key, so MainForm can keep a
        // round final that was held before the window was turned to 0; then
        // turning it back on never holds, and alerts, that round again.
        if (minutes <= 0 && !directorOnly)
        {
            var named = ProtestWindow.ForRound(round, classDayRounds, sessionOf, 1, race)
                        ?? new ProtestWindow.RoundWindow(RoundName(round, classDayRounds), race.EndedAtUtc, round.Kind, false, WindowKeyOf(round, classDayRounds));

            return new Decision(Hold.None, named, key, nowUtc, true);
        }

        // At least a minute, so a director-only club with no timer still gets
        // the round's window (its name): HoldFor reads the closing time only
        // when there is a timer.
        var window = ProtestWindow.ForRound(round, classDayRounds, sessionOf, Math.Max(1, minutes), race);
        var hold = HoldFor(true, minutes, directorOnly, window, false, queriesWaiting > 0, nowUtc);

        // A round with heats still to run has no window yet. It gets a stand-in
        // (named for the round, timed from this race's end) so the strip can
        // offer Make Results Final for a round whose last heats are never run
        // - rained off, skipped - which would otherwise be held for good.
        window ??= new ProtestWindow.RoundWindow(RoundName(round, classDayRounds), race.EndedAtUtc, round.Kind, false, WindowKeyOf(round, classDayRounds));

        return hold == Hold.None
            ? new Decision(Hold.None, window, key, nowUtc, true)
            : new Decision(hold, window, key, null, false);
    }

    /// <summary>A round held right now, for Next Steps' strip.</summary>
    public sealed record Held(string ClassName, ProtestWindow.RoundWindow Window, Hold Hold, int QueriesWaiting)
    {
        public string Key => ResultsFinal.Key(ClassName, Window.Key);
    }

    /// <summary>
    /// The strip's words for a held round: "Stock Q2 results are provisional
    /// until 8:42 PM - result alerts to phones wait until then." Plain words,
    /// saying what the director can do about it.
    /// </summary>
    public static string StripWords(Held held, int moreHeld)
    {
        var name = string.IsNullOrWhiteSpace(held.ClassName) ? string.Empty : held.ClassName.Trim() + " ";
        var head = $"{name}{held.Window.What} results";

        var why = held.Hold switch
        {
            Hold.Window => $"are provisional until {AppTime.TimeOfDay(held.Window.ClosesAtUtc.ToLocalTime())}",
            Hold.RoundRunning => "are waiting for the rest of the round to run",
            Hold.Query => held.QueriesWaiting == 1 ? "have a query waiting in the Inbox" : $"have {held.QueriesWaiting} queries waiting in the Inbox",
            _ => "are waiting for you to make them final",
        };

        var more = moreHeld > 0 ? $" ({moreHeld} more after this)" : string.Empty;
        return $"{head} {why}. Drivers' result alerts are held until they're final.{more}";
    }

    // ------------------------------------------------------------ the words everywhere else
    //
    // WHY (29 Nov 2026, Asher: "how do we do this ... yes same branch, and
    // announce when results are final"): the phones, the Big Screen and the
    // announcer said "provisional until 20:42" or "for five minutes" from
    // the clock alone - so with a query still open, with the director yet to
    // sign off, or after an early Make Results Final, they said something
    // untrue. They now say the round's own state.

    /// <summary>The phones' qualifying line for a held round - null once it is final (or never held).</summary>
    public static string? PhoneWords(Hold hold, DateTime closesAtUtc) => hold switch
    {
        Hold.Window => ProtestWindow.PhoneWords(closesAtUtc),
        Hold.Query => QueryPhoneWords,
        Hold.Director => DirectorPhoneWords,
        _ => null,
    };

    public const string QueryPhoneWords = "Provisional - a query is being checked";
    public const string DirectorPhoneWords = "Provisional until the race director makes it final";

    /// <summary>The Big Screen's finished-board line for a held round - null once it is final.</summary>
    public static string? BoardWords(Hold hold, DateTime closesAtUtc) => hold switch
    {
        Hold.Window => ProtestWindow.BoardWords(closesAtUtc),
        Hold.Query => "PROVISIONAL - QUERY BEING CHECKED",
        Hold.Director => "PROVISIONAL - AWAITING RACE DIRECTOR",
        _ => null,
    };

    /// <summary>Whether the line stays up after the window's time is past: the phones take it down at that time otherwise.</summary>
    public static bool HeldPastTheTime(Hold hold) => hold is Hold.Query or Hold.Director;

    /// <summary>
    /// Of a class's held rounds (or a heat's classes), the one the screens
    /// speak for: one in its window first (the latest closing), then one with
    /// a query waiting, then one waiting for the director. Null with none held.
    /// </summary>
    public static (Hold Hold, ProtestWindow.RoundWindow Window)? MostProvisional(IEnumerable<(Hold Hold, ProtestWindow.RoundWindow? Window)> rounds)
    {
        var held = rounds
            .Where(r => r.Window is not null && ShowsProvisional(r.Hold))
            .Select(r => (r.Hold, Window: r.Window!))
            .ToList();

        if (held.Count == 0)
        {
            return null;
        }

        static int Rank(Hold h) => h switch { Hold.Window => 0, Hold.Query => 1, _ => 2 };

        return held.OrderBy(r => Rank(r.Hold)).ThenByDescending(r => r.Window.ClosesAtUtc).First();
    }

    /// <summary>
    /// The announcer's line once a round goes final: "Q2 results for Stock
    /// are now final." - "The A-Main results for Stock...", "Qualifying
    /// results for Stock...".
    /// </summary>
    public static string FinalAnnouncement(string className, ProtestWindow.RoundWindow window)
    {
        var name = string.IsNullOrWhiteSpace(className) ? string.Empty : $" for {className.Trim()}";
        var what = window.Kind == RoundKind.Main ? $"the {window.What}" : window.What;
        var line = $"{what} results{name} are now final.";

        return char.ToUpperInvariant(line[0]) + line[1..];
    }

    /// <summary>The caption of the strip's button.</summary>
    public const string MakeFinalCaption = "Make Results Final";

    /// <summary>
    /// The rounds that share <paramref name="round"/>'s window, for counting
    /// the queries that hold it: the main alone, or every heat of the
    /// qualifying round (the same grouping ProtestWindow.ForRound reads).
    /// </summary>
    public static IReadOnlyList<RoundDefinition> RoundsOfWindow(RoundDefinition round, IReadOnlyList<RoundDefinition> classDayRounds)
    {
        if (round.Kind != RoundKind.Qualifier)
        {
            return new[] { round };
        }

        var key = HeatBalanceForm.RoundKeyFor(round, classDayRounds);

        return key is null
            ? new[] { round }
            : classDayRounds.Where(r => r.Kind == RoundKind.Qualifier && HeatBalanceForm.RoundKeyFor(r, classDayRounds) == key).ToList();
    }

    /// <summary>
    /// The held rounds in the order the strip shows them: the one that can
    /// be made final and has waited longest first, then the rest.
    /// </summary>
    public static IReadOnlyList<Held> StripOrder(IEnumerable<Held> held, DateTime nowUtc) =>
        held.Where(h => CanMakeFinal(h.Hold) && (h.Hold != Hold.RoundRunning || nowUtc - h.Window.ClosesAtUtc >= RoundRunningShownAfter))
            .GroupBy(h => h.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(h => h.Window.ClosesAtUtc)
            .ThenBy(h => h.ClassName, StringComparer.OrdinalIgnoreCase)
            .ToList();
}
