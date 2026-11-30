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
    public static bool CanMakeFinal(Hold hold) => hold is Hold.Window or Hold.Query or Hold.Director;

    /// <summary>The key a final round is kept under on the race day: its class and its window.</summary>
    public static string Key(string className, string windowKey) => $"{(className ?? string.Empty).Trim()}|{windowKey}";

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
            Hold.Query => held.QueriesWaiting == 1 ? "have a query waiting in the Inbox" : $"have {held.QueriesWaiting} queries waiting in the Inbox",
            _ => "are waiting for you to make them final",
        };

        var more = moreHeld > 0 ? $" ({moreHeld} more after this)" : string.Empty;
        return $"{head} {why}. Drivers' result alerts are held until they're final.{more}";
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
    public static IReadOnlyList<Held> StripOrder(IEnumerable<Held> held) =>
        held.Where(h => CanMakeFinal(h.Hold))
            .GroupBy(h => h.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(h => h.Window.ClosesAtUtc)
            .ThenBy(h => h.ClassName, StringComparer.OrdinalIgnoreCase)
            .ToList();
}
