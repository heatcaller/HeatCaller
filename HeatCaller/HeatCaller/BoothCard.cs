namespace HeatCaller;

/// <summary>What the co-announcer card on the Announcer window shows now.</summary>
/// <param name="Heading">Above it: "Co-announcer", or "Before Heat 4" for a brief.</param>
/// <param name="Big">The big line: a nudge's card, or "The race is yours."</param>
/// <param name="Small">Under it in small type: the long version, or the brief's lines.</param>
/// <param name="SayIt">What Say It sends to the room, or null when it is off.</param>
/// <param name="CanNotNow">Whether Not Now is on.</param>
internal sealed record BoothCardView(string Heading, string Big, string Small, string? SayIt, bool CanNotNow);

/// <summary>
/// Which card the human sees, by what the booth may hand them in this part
/// of the race (BoothRoles): a nudge mid-race, the brief before a race, the
/// after-the-flag card after one, and nothing at all while the race is the
/// human's.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "proceed from step to step"; co-announcer plan
/// section 5): the card is the one thing the co-announcer hands the human,
/// so it has to go quiet on its own in the start and the last minute. Kept
/// out of the window so the rule can be tested without one.
/// </remarks>
internal static class BoothCard
{
    public const string Title = "Co-announcer";

    public const string RaceIsYours = "The race is yours.";

    public const string NothingNow = "Nothing to hand you right now.";

    /// <summary>The card for this moment.</summary>
    /// <param name="human">What the booth may hand the human now.</param>
    /// <param name="nudge">The nudge picked, for the parts of the race that take one.</param>
    /// <param name="race">The race a brief or after-the-flag card is about ("Heat 4"), or empty.</param>
    /// <param name="lines">The brief's or the after-the-flag card's lines not yet said or put away.</param>
    public static BoothCardView For(HumanRole human, Nudge? nudge, string race, IReadOnlyList<BoothLine> lines)
    {
        switch (human)
        {
            case HumanRole.Nudges:
            case HumanRole.SpotterOnly:
                return nudge is null
                    ? new BoothCardView(Title, NothingNow, string.Empty, null, false)
                    // A slip is the human's own, put right privately: never Say It (phase 2b).
                    : new BoothCardView(Title, nudge.Card, nudge.Long, nudge.Kind == NudgeKind.HumansSlip ? null : nudge.Long, true);

            case HumanRole.BriefReminder:
            case HumanRole.NextBrief:
                return Lines(string.IsNullOrWhiteSpace(race) ? Title : $"Before {race}", lines);

            case HumanRole.AfterFlagCard:
                return Lines(string.IsNullOrWhiteSpace(race) ? "After the flag" : $"After {race}", lines);

            default:
                // The start, the last minute or two laps, a caution, a red
                // flag, the finish: the human's. Gap updates in the ear come
                // with the co-announcer's voice (step 5), never on the card.
                return new BoothCardView(Title, RaceIsYours, string.Empty, null, false);
        }
    }

    /// <summary>
    /// The names in a line nobody has checked by ear (NameChecks), in the
    /// order given: the co-announcer won't say them to the room.
    /// </summary>
    /// <param name="line">What Say It would send.</param>
    /// <param name="drivers">The drivers the line could name, with the name as said.</param>
    /// <param name="heardRight">Whether a driver's name has been heard and marked right.</param>
    /// <remarks>
    /// WHY (2 Dec 2026, lookback review): only the full name was looked for,
    /// and the fight line and the head-to-head card say first names ("Mia and
    /// Jake, four tenths apart."), so an unchecked name went to the room. A
    /// first name now counts as the driver's name - for two drivers who share
    /// one, both have to be checked.
    /// </remarks>
    public static IReadOnlyList<string> NamesNotChecked(string line, IEnumerable<(string Transponder, string Name)> drivers, Func<string, bool> heardRight) =>
        drivers
            .Where(d => (BoothLive.Says(line, d.Name) || BoothLive.Says(line, BoothStories.FirstName(d.Name))) && !heardRight(d.Transponder))
            .Select(d => d.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>The card with Say It off and a line saying whose names to check first: "Check Tom's name first (Check Names)."</summary>
    public static BoothCardView WithNamesToCheck(BoothCardView view, IReadOnlyList<string> names)
    {
        if (names.Count == 0)
        {
            return view;
        }

        var who = names.Count == 1 ? $"{names[0]}'s name" : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}'s names";
        var note = $"Check {who} first (Check Names): a name nobody has checked isn't said to the room.";
        var small = view.Small.Length == 0 ? note : view.Small + Environment.NewLine + note;

        return view with { Small = small, SayIt = null };
    }

    private static BoothCardView Lines(string heading, IReadOnlyList<BoothLine> lines)
    {
        if (lines.Count == 0)
        {
            return new BoothCardView(heading, NothingNow, string.Empty, null, false);
        }

        var first = lines[0];
        var rest = string.Join(Environment.NewLine, lines.Skip(1).Select(l => l.Card));
        var small = rest.Length == 0 ? first.Long : first.Long + Environment.NewLine + rest;

        return new BoothCardView(heading, first.Card, small, first.Long, true);
    }
}
