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
        var line = $"{night.RacesRun} of {Plural.Of(night.RacesPlanned, "race")} run tonight.";

        if (night.Part.Length == 0)
        {
            return line;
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

    /// <summary>
    /// Why a Where we are written from <paramref name="asked"/> is no longer
    /// true by <paramref name="now"/>, in the console's words - or null when
    /// it still is. The next race is the same, nobody it names as not checked
    /// in has checked in or as still to pass tech has passed, the marshals are
    /// the same, and every time it gives is still to come and still the same
    /// to the minute.
    /// </summary>
    public static string? WhyStale(GapFacts asked, GapFacts now, DateTime nowUtc)
    {
        if (!string.Equals(asked.NextId, now.NextId, StringComparison.Ordinal))
        {
            return now.HasNext ? $"the next race is {now.Round.Trim()} now" : "the program has nothing next now";
        }

        if (asked.NotCheckedIn.FirstOrDefault(name => !now.NotCheckedIn.Contains(name, StringComparer.Ordinal)) is { } arrived)
        {
            return $"{arrived} has checked in since";
        }

        if (asked.NeedsTech.FirstOrDefault(t => !now.NeedsTech.Any(n => string.Equals(n.Name, t.Name, StringComparison.Ordinal))) is { } through)
        {
            return $"{through.Name} has been through tech since";
        }

        if (!asked.Marshals.SequenceEqual(now.Marshals))
        {
            return "the marshals have changed";
        }

        if (TimeMoved(asked.DueUtc, now.DueUtc, nowUtc) is { } moved)
        {
            return $"the next race's time {moved}";
        }

        if (TimeMoved(asked.Night?.NextPartDueUtc, now.Night?.NextPartDueUtc, nowUtc) is { } partMoved)
        {
            return $"the time {asked.Night!.NextPart} start {partMoved}";
        }

        return null;
    }

    /// <summary>"has passed" or "has moved", or null when the time said is still right (or none was said).</summary>
    private static string? TimeMoved(DateTime? asked, DateTime? now, DateTime nowUtc)
    {
        if (asked is not { } said)
        {
            return null;
        }

        // A time only goes in the words while it is ahead (At), so one that
        // has come and gone is a number the room would hear wrong.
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
