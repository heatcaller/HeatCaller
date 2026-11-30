using System.Globalization;

namespace HeatCaller;

/// <summary>
/// "WHERE WE ARE" (28 Nov 2026, asked for by Asher: "an AI commentary segment
/// that goes through were you are in the night and the call ups. make same
/// options configerable in the voices tab"). Between races, the commentary
/// tells the room how far through the night it is and then makes the
/// call-ups, as one piece in the announcer's own voice, in place of the
/// separate written call-ups. See plans/call-up-menu-plan.md, section 2.
///
/// The facts it is handed, and the check that drops it when they have gone
/// out of date before it plays. Pure, so both are tested without a model or
/// a window. Only the parts ticked on the Between races card are handed over,
/// so a part that is off can't be said.
///
/// WHY THE CHECK: a call-up said late is a trust bug, not chatter. A driver
/// sent to the stand for a race that has changed, or told to check in after
/// they have, stops believing the PA. So a piece whose next race, names or
/// times no longer hold is dropped, not said - and the written call-ups go
/// out instead, because a call-up has to happen.
/// </summary>
internal static class WhereWeAreFacts
{
    /// <summary>The fact key: one Where we are for each next race.</summary>
    public static string KeyFor(string nextId) => $"wherewe:{nextId}";

    /// <summary>
    /// The facts block for the next race, or null when there is nothing to
    /// say: no next race, or every part switched off.
    /// </summary>
    public static FactBlock? Block(GapFacts facts, GapRules rules, DateTime nowUtc)
    {
        if (!facts.HasNext)
        {
            return null;
        }

        var lines = new List<string>();

        if (rules.WhereWeAreNight && facts.Night is { RacesPlanned: > 0 } night)
        {
            lines.Add(NightLine(night, nowUtc));
        }

        if (rules.WhereWeAreLate && facts.Night?.MinutesLate is { } late)
        {
            lines.Add(late switch
            {
                0 => "The night is running on time.",
                > 0 => $"The night is running {Plural.Of(late, "minute")} late.",
                _ => $"The night is running {Plural.Of(-late, "minute")} early.",
            });
        }

        if (rules.WhereWeAreWhatsNext && facts.Upcoming.Count > 0)
        {
            lines.Add("The running order: "
                      + string.Join("; then ", facts.Upcoming.Take(GapRules.MostRacesAhead).Select(r => Race(r) + At(r.DueUtc, nowUtc)))
                      + ".");
        }

        var calls = new List<string>();

        if (rules.WhereWeAreCallUps)
        {
            var who = facts.Drivers.Count is > 0 and <= GapWords.MostNamed ? $" ({string.Join(", ", facts.Drivers)})" : string.Empty;
            calls.Add($"{GapWords.Race(facts.Round, facts.ClassName)}{who} is up next{At(facts.DueUtc, nowUtc)}: its drivers to the drivers stand now.");

            if (facts.TwoOutId is not null)
            {
                calls.Add($"{GapWords.Race(facts.TwoOutRound, facts.TwoOutClassName)} is two races away: get the cars ready.");
            }

            var (ready, byTime) = GapWords.GetReadyRaces(facts, rules, nowUtc);

            if (ready.Count > 0)
            {
                var races = string.Join(", ", ready.Select(Race));
                calls.Add(byTime
                    ? $"On in the next {Plural.Of(rules.GetReadyMinutes, "minute")}, so start getting ready: {races}."
                    : $"Three races away, so start getting ready: {races}.");
            }
        }

        if (rules.WhereWeAreMarshals && facts.Marshals.Count > 0)
        {
            calls.Add($"Marshals for {facts.Round.Trim()}, to their posts: "
                      + string.Join(", ", facts.Marshals.Select(m => m.Post.Trim().Length > 0 ? $"{m.Name} on {m.Post.Trim()}" : m.Name)) + ".");
        }

        if (rules.WhereWeAreNotCheckedIn && facts.NotCheckedIn.Count > 0)
        {
            calls.Add(facts.NotCheckedIn.Count <= GapWords.MostNamed
                ? $"Not checked in yet for {facts.Round.Trim()}, to come to the desk: {string.Join(", ", facts.NotCheckedIn)}."
                : $"{facts.NotCheckedIn.Count} drivers in {facts.Round.Trim()} are not checked in yet, to come to the desk.");
        }

        var tech = rules.WhereWeAreTech ? GapWords.TechDueFor(facts, rules.TechRaces) : Array.Empty<TechDue>();

        if (tech.Count > 0)
        {
            calls.Add(tech.Count <= GapWords.MostNamed
                ? "Still to pass tech, to bring their cars to the tech table: "
                  + string.Join(", ", tech.Select(t => t.Failed ? $"{t.Name} (failed, before {t.Round.Trim()})" : $"{t.Name} (before {t.Round.Trim()})")) + "."
                : $"{tech.Count} drivers in the next few races still need to pass tech.");
        }

        if (calls.Count > 0)
        {
            lines.Add("CALLS, said last and exactly as given: " + string.Join(" ", calls));
        }

        return lines.Count == 0 ? null : new FactBlock(KeyFor(facts.NextId!), string.Join(" ", lines));
    }

    /// <summary>"14 of 31 races run. In qualifying: 6 races left, then the mains, starting with A-Main for Stock at about 9:15 PM."</summary>
    internal static string NightLine(NightWhere night, DateTime nowUtc)
    {
        // WHY (29 Nov 2026, bug hunt 25 #9): with finals still to be built the
        // program holds only the heats, so "19 of 20 races run tonight" told
        // the room the night was nearly over with every main still to come.
        // No total is said until the finals are in the program - how many
        // there will be is only an estimate until then - and the mains are
        // named as what comes next.
        var line = night.MoreToBuild
            ? $"{Plural.Of(night.RacesRun, "race")} run tonight so far."
            : $"{night.RacesRun} of {Plural.Of(night.RacesPlanned, "race")} run tonight.";

        if (night.Part.Length == 0)
        {
            return line;
        }

        // In the mains with another class's finals still to be built: the
        // races left can't be counted yet either.
        if (night.MoreToBuild && night.NextPart.Length == 0)
        {
            return line + $" Now in {night.Part}.";
        }

        line += $" Now in {night.Part}: {Plural.Of(night.LeftInPart, "race")} left";

        if (night.NextPart.Length > 0)
        {
            line += $", then {night.NextPart}";

            if (night.NextPartStarts.Length > 0)
            {
                line += $", starting with {night.NextPartStarts}{At(night.NextPartDueUtc, nowUtc)}";
            }
        }

        return line + ".";
    }

    /// <summary>Whether <see cref="NightLine"/> gives the next part's start, so its time can be in the words.</summary>
    private static bool NamesNextPartStart(NightWhere night) =>
        night.Part.Length > 0 && night.NextPart.Length > 0 && night.NextPartStarts.Length > 0;

    /// <summary>How far an "at about" time for a race past the next can drift before the piece is wrong - see <see cref="WhyStale"/>.</summary>
    internal static readonly TimeSpan AboutSlack = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Why a Where we are written from <paramref name="asked"/> is no longer
    /// true by <paramref name="now"/>, in the console's words - or null when
    /// it still is. It looks at exactly what <see cref="Block"/> put in the
    /// piece, part by part and behind the same ticks: the next race and its
    /// drivers, the race two out, the races told to get ready, the running
    /// order, the marshals, who it named as not checked in or still to pass
    /// tech, where the night is, and every time it gave - which has to be
    /// still to come and still the same to the minute.
    /// </summary>
    /// <remarks>
    /// WHY (29 Nov 2026, bug hunt 25 #3, #27, #28). It compared a fixed list
    /// of raw facts, whatever the piece had been given, and that was wrong
    /// both ways:
    ///   - #3: a time already behind the clock when the piece was written is
    ///     left out of the words (At), but the check still called it "has
    ///     passed" - so on a night running behind, Where we are was written,
    ///     paid for and thrown away for a time it never said.
    ///   - #28: a check-in, a tech pass or a marshal change dropped a piece
    ///     whose Not checked in, To tech or Marshals part was unticked, or
    ///     for a driver further out than the piece names.
    ///   - #27: it never looked at the next race's drivers, the race two out,
    ///     the get-ready races or the running order, all said by name - so a
    ///     driver moved out of the heat was still sent to the stand for it.
    /// The card and the time the piece was written with ride on the asked
    /// facts (<see cref="GapFacts.Asked"/>, stamped by GapState.ForWhereWeAre).
    /// Facts with no stamp are judged as every part on and every time said.
    ///
    /// The times of races PAST the next are the phones' estimates and can
    /// slide with the clock (RaceEta), and they are said as "at about": they
    /// hold while within <see cref="AboutSlack"/> of what was said. The next
    /// race's own time and the next part's are exact to the minute.
    /// </remarks>
    public static string? WhyStale(GapFacts asked, GapFacts now, DateTime nowUtc)
    {
        var rules = asked.Asked?.Rules ?? GapRules.Default;
        var askedUtc = asked.Asked?.AtUtc ?? DateTime.MinValue;

        if (!string.Equals(asked.NextId, now.NextId, StringComparison.Ordinal))
        {
            return now.HasNext ? $"the next race is {now.Round.Trim()} now" : "the program has nothing next now";
        }

        // ---- The calls: the next race by name, its drivers, two out, get ready.
        if (rules.WhereWeAreCallUps)
        {
            if (!string.Equals(GapWords.Race(asked.Round, asked.ClassName), GapWords.Race(now.Round, now.ClassName), StringComparison.Ordinal))
            {
                return $"the next race is {GapWords.Race(now.Round, now.ClassName)} now";
            }

            // Named only when there are few enough to name (Block).
            if (asked.Drivers.Count is > 0 and <= GapWords.MostNamed && !asked.Drivers.SequenceEqual(now.Drivers, StringComparer.Ordinal))
            {
                return $"the drivers in {asked.Round.Trim()} have changed";
            }

            if (asked.TwoOutId is not null
                && (!string.Equals(asked.TwoOutId, now.TwoOutId, StringComparison.Ordinal)
                    || !string.Equals(GapWords.Race(asked.TwoOutRound, asked.TwoOutClassName), GapWords.Race(now.TwoOutRound, now.TwoOutClassName),
                        StringComparison.Ordinal)))
            {
                return "the race two away has changed";
            }

            // Each race it told to get ready is still past two out - and the
            // one told it is three away still is. Worked out as Block did, at
            // the time the piece was written (with no stamp, now).
            var (ready, byTime) = GapWords.GetReadyRaces(asked, rules, asked.Asked is null ? nowUtc : askedUtc);
            var further = now.Upcoming.Skip(2).ToList();

            for (var i = 0; i < ready.Count; i++)
            {
                var told = ready[i];
                var still = byTime
                    ? further.FirstOrDefault(r => string.Equals(r.Id, told.Id, StringComparison.Ordinal))
                    : further.ElementAtOrDefault(i);

                if (still is null || !string.Equals(still.Id, told.Id, StringComparison.Ordinal)
                                  || !string.Equals(Race(still), Race(told), StringComparison.Ordinal))
                {
                    return "the races told to get ready have changed";
                }
            }
        }

        // ---- The running order, by race; its times are with the times below.
        var orderSaid = rules.WhereWeAreWhatsNext && asked.Upcoming.Count > 0;
        var order = orderSaid ? asked.Upcoming.Take(GapRules.MostRacesAhead).ToList() : new List<GapRace>();
        var orderNow = now.Upcoming.Take(GapRules.MostRacesAhead).ToList();

        if (orderSaid && !order.Select(r => (r.Id, Race(r))).SequenceEqual(orderNow.Select(r => (r.Id, Race(r)))))
        {
            return "the running order has changed";
        }

        // ---- The marshals, not checked in, to tech: each only when its part was ticked.
        if (rules.WhereWeAreMarshals && asked.Marshals.Count > 0 && !asked.Marshals.SequenceEqual(now.Marshals))
        {
            return "the marshals have changed";
        }

        if (rules.WhereWeAreNotCheckedIn
            && asked.NotCheckedIn.FirstOrDefault(name => !now.NotCheckedIn.Contains(name, StringComparer.Ordinal)) is { } arrived)
        {
            return $"{arrived} has checked in since";
        }

        // Only the drivers it named: those in the races the card's To tech reaches (Block).
        if (rules.WhereWeAreTech
            && GapWords.TechDueFor(asked, rules.TechRaces)
                .FirstOrDefault(t => !now.NeedsTech.Any(n => string.Equals(n.Name, t.Name, StringComparison.Ordinal))) is { } through)
        {
            return $"{through.Name} has been through tech since";
        }

        // ---- The times. The next race's is in the call and at the head of the running order.
        if (rules.WhereWeAreCallUps && TimeMoved(asked.DueUtc, now.DueUtc, askedUtc, nowUtc) is { } moved)
        {
            return $"the next race's time {moved}";
        }

        // (The running order is the same races in the same order by here, so the two lists line up.)
        if (orderSaid && TimeMoved(order[0].DueUtc, orderNow[0].DueUtc, askedUtc, nowUtc) is { } headMoved)
        {
            return $"the next race's time {headMoved}";
        }

        for (var i = 1; orderSaid && i < order.Count; i++)
        {
            if (order[i].DueUtc is not { } said || said <= askedUtc)
            {
                continue;
            }

            if (said <= nowUtc)
            {
                return $"the time given for {order[i].Round.Trim()} has passed";
            }

            if (orderNow[i].DueUtc is not { } current || (current - said).Duration() > AboutSlack)
            {
                return $"the time given for {order[i].Round.Trim()} has moved";
            }
        }

        // ---- Where the night is, and how late it is running.
        if (rules.WhereWeAreNight && asked.Night is { RacesPlanned: > 0 } night)
        {
            if (NamesNextPartStart(night) && TimeMoved(night.NextPartDueUtc, now.Night?.NextPartDueUtc, askedUtc, nowUtc) is { } partMoved)
            {
                return $"the time {night.NextPart} start {partMoved}";
            }

            // Both read at one moment and with the same time, so only the
            // counts and the parts can differ.
            if (now.Night is not { } nightNow
                || !string.Equals(NightLine(night with { NextPartDueUtc = null }, nowUtc), NightLine(nightNow with { NextPartDueUtc = null }, nowUtc),
                    StringComparison.Ordinal))
            {
                return "how far through the night it is has changed";
            }
        }

        if (rules.WhereWeAreLate && asked.Night?.MinutesLate is { } late && now.Night?.MinutesLate != late)
        {
            return "how late the night is running has changed";
        }

        return null;
    }

    /// <summary>
    /// "has passed" or "has moved", or null when the time said is still right
    /// - or none was said: there was none, or it was not ahead of
    /// <paramref name="askedUtc"/>, when the piece was written, so At left it
    /// out of the words (bug hunt 25 #3).
    /// </summary>
    private static string? TimeMoved(DateTime? asked, DateTime? now, DateTime askedUtc, DateTime nowUtc)
    {
        if (asked is not { } said || said <= askedUtc)
        {
            return null;
        }

        // It was said, and has come and gone since: a number the room would hear wrong.
        if (said <= nowUtc)
        {
            return "has passed";
        }

        return now is not { } current || !string.Equals(Clock(said), Clock(current), StringComparison.Ordinal)
            ? "has moved"
            : null;
    }

    private static string Race(GapRace race) => GapWords.Race(race.Round, race.ClassName);

    /// <summary>" at about 7:40 PM" while the time is ahead, or nothing.</summary>
    private static string At(DateTime? dueUtc, DateTime nowUtc) =>
        dueUtc is { } due && due > nowUtc ? " at about " + Clock(due) : string.Empty;

    private static string Clock(DateTime utc) => utc.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);

    /// <summary>
    /// What the model is told to do with the facts - kept here beside them,
    /// read by CommentaryService's brief for the kind.
    /// </summary>
    public const string Brief =
        // No sentence count here: the Between races card's Longest a line can
        // run is added to every line in the gap (GapState.LengthFor), and a
        // number here would argue with it.
        "Tell the room where the night is, then make the calls - as the track announcer, keeping it brisk. "
        + "Start with how far through the night it is, from the first lines above. Finish with the CALLS, in the order given: "
        + "the next race to the drivers stand first. Every race, name, post and time is exact: say each one as written, and "
        + "never add a race, a driver, a marshal or a time that is not listed, or leave out a name in the CALLS. Do not say who "
        + "might win, and do not call anything a result.";
}
