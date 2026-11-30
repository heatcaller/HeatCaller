namespace HeatCaller;

/// <summary>
/// One of Call Up's right-click choices as the phone remote shows it: the
/// command the phone sends, the heading it sits under, its words, whether it
/// can go now, and what it will say (or why it can't).
/// </summary>
internal sealed record RemoteCall(string Action, string Group, string Label, bool Enabled, string Words);

/// <summary>
/// CALL UP'S CHOICES ON THE PHONE REMOTE (29 Nov 2026, Asher: step 6 of the
/// call-up menu plan, "yes, build it").
///
/// WHY: Call Up's right-click on the laptop (what's next, get ready, each
/// marshal by name, to tech, not checked in, Say Where We Are again) was
/// only on the laptop. A race director who has handed the desk to a phone,
/// or who is standing at the drivers' stand, had only the plain CALL UP.
/// The phone's MORE CALLS now asks the laptop for the same choices, built
/// here from the same rules and words as the menu (RaceControlControl.MenuCall),
/// and sends the one picked back as <c>callup:&lt;pick&gt;</c> or
/// <c>callup:&lt;pick&gt;:&lt;name&gt;</c>, which Race Control runs through
/// the same CallUpNow as the menu.
/// </summary>
internal static class RemoteCalls
{
    /// <summary>What every one of these commands starts with.</summary>
    internal const string Prefix = "callup:";

    /// <summary>The longest name a phone may send. A marshal's or driver's name, never a sentence.</summary>
    internal const int LongestName = 80;

    /// <summary>The picks that need a name after them.</summary>
    private static readonly string[] Named = { "marshal", "techone" };

    /// <summary>The picks that take none.</summary>
    private static readonly string[] Plain = { "pushback", "next1", "next3", "twoout", "ready3", "readywindow", "marshals", "tech", "notin", "wherewe" };

    /// <summary>
    /// The pick and name in one of these commands, or null for anything
    /// else: an unknown pick, a name on a pick that takes none, a missing,
    /// over-long or control-character name.
    /// </summary>
    internal static (string Pick, string? Who)? Parse(string? action)
    {
        if (action is null || !action.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = action[Prefix.Length..];
        var colon = rest.IndexOf(':');
        var pick = colon < 0 ? rest : rest[..colon];
        var who = colon < 0 ? null : rest[(colon + 1)..];

        if (Plain.Contains(pick, StringComparer.Ordinal))
        {
            return who is null ? (pick, null) : null;
        }

        if (Named.Contains(pick, StringComparer.Ordinal)
            && who is { Length: > 0 and <= LongestName } && who.Trim().Length > 0 && !who.Any(char.IsControl))
        {
            return (pick, who);
        }

        return null;
    }

    /// <summary>The command for one pick, with its name when it takes one.</summary>
    internal static string ActionFor(string pick, string? who = null) =>
        who is null ? Prefix + pick : $"{Prefix}{pick}:{who}";

    /// <summary>
    /// The choices in the menu's order, each under its submenu's name (an
    /// item on the menu itself has none), as the laptop's menu shows them
    /// when it opens: greyed with why when they can't go, left out where the
    /// menu hides them (To tech with nobody to inspect, Not checked in with
    /// everybody in, Say Where We Are again before it has been said). While
    /// a race is on track (<paramref name="raceOnTrack"/>, the reason) every
    /// call is greyed with it, as Race Control refuses them then; only
    /// pushing the next race back still goes.
    /// </summary>
    internal static IReadOnlyList<RemoteCall> Of(GapFacts facts, GapRules rules, DateTime nowUtc,
        bool whereWeAreSaid, string? whyNotWhereWeAreAgain, bool muted, string? raceOnTrack = null)
    {
        var calls = new List<RemoteCall>();

        void Add(string group, string pick, string label, RaceControlControl.MenuLine line, string? who = null) =>
            calls.Add(new RemoteCall(ActionFor(pick, who), group, label, line.Refusal is null, line.Refusal ?? line.Text));

        const string onTheMenu = "", whatsNext = "What's next", getReady = "Get ready", marshals = "Marshals", tech = "To tech";

        calls.Add(new RemoteCall(ActionFor("pushback"), onTheMenu, "Push the next race back 1 minute", facts.HasNext,
            facts.HasNext ? "Moves the next race's time, the countdown and the next call-up back a minute." : "The program has nothing next."));

        Add(whatsNext, "next1", "Next race only", RaceControlControl.MenuCall(CallUpChoice.WhatsNextOne, null, facts, rules, nowUtc));
        Add(whatsNext, "next3", "Next three races", RaceControlControl.MenuCall(CallUpChoice.WhatsNextThree, null, facts, rules, nowUtc));

        calls.Add(facts.TwoOutId is null
            ? new RemoteCall(ActionFor("twoout"), onTheMenu, "Call up two races out", false, "Nothing is two races out in the program.")
            : new RemoteCall(ActionFor("twoout"), onTheMenu, "Call up two races out", true, GapWords.TwoOut(facts.TwoOutRound, facts.TwoOutClassName)));

        Add(getReady, "ready3", "Three races out", RaceControlControl.MenuCall(CallUpChoice.GetReadyThreeOut, null, facts, rules, nowUtc));
        Add(getReady, "readywindow", $"Everyone in the next {Plural.Of(rules.GetReadyMinutes, "minute")}",
            RaceControlControl.MenuCall(CallUpChoice.GetReadyWindow, null, facts, rules, nowUtc));

        var posted = facts.HasNext ? facts.Marshals : Array.Empty<(string Name, string Post)>();
        calls.Add(new RemoteCall(ActionFor("marshals"), marshals,
            facts.HasNext ? $"All marshals for {facts.Round.Trim()}" : "All marshals", posted.Count > 0,
            posted.Count > 0 ? GapWords.Marshals(facts, rules, nowUtc) : "Nobody is posted to marshal the next race."));

        // WHY (29 Nov 2026, bug hunt 25 #25): the phone sent back only the
        // name the announcer says, so with two marshals said the same way
        // "Chris - Turn 4" showed, said and called Turn 1 - the first Chris's
        // post. A shared name is now sent with its post (MarshalPick), which
        // MenuCall finds the one marshal by.
        foreach (var marshal in posted)
        {
            var pick = RaceControlControl.MarshalPick(marshal, posted);

            if (!Sendable(pick))
            {
                continue;
            }

            Add(marshals, "marshal", marshal.Post.Trim().Length > 0 ? $"{marshal.Name} - {marshal.Post.Trim()}" : marshal.Name,
                RaceControlControl.MenuCall(CallUpChoice.MarshalOne, pick, facts, rules, nowUtc), pick);
        }

        // Only while somebody in the next races still needs tech, as on the laptop.
        var needsTech = GapWords.TechDueFor(facts, RaceControlControl.MenuTechRaces);

        if (needsTech.Count > 0)
        {
            Add(tech, "tech", "Everyone still to inspect (next 3 races)", RaceControlControl.MenuCall(CallUpChoice.ToTech, null, facts, rules, nowUtc));

            foreach (var t in needsTech.Where(t => Sendable(t.Name)))
            {
                Add(tech, "techone", t.Failed ? $"{t.Name} ({t.Round.Trim()}, failed)" : $"{t.Name} ({t.Round.Trim()})",
                    RaceControlControl.MenuCall(CallUpChoice.ToTech, t.Name, facts, rules, nowUtc), t.Name);
            }
        }

        if (facts.HasNext && facts.NotCheckedIn.Count > 0)
        {
            calls.Add(new RemoteCall(ActionFor("notin"), onTheMenu, "Not checked in", true, GapWords.NotCheckedIn(facts)));
        }

        if (whereWeAreSaid)
        {
            var why = whyNotWhereWeAreAgain ?? (muted ? "The announcer is muted on the Mixer." : null);
            calls.Add(new RemoteCall(ActionFor("wherewe"), onTheMenu, "Say Where We Are again", why is null,
                why ?? "Plays Where we are again, as the room heard it."));
        }

        return raceOnTrack is null
            ? calls
            : calls.Select(c => c.Action == ActionFor("pushback") ? c : c with { Enabled = false, Words = raceOnTrack }).ToList();
    }

    /// <summary>A name the phone can send back and Parse will take: never one too long, blank or with a control character in it.</summary>
    private static bool Sendable(string name) =>
        name.Trim().Length > 0 && name.Length <= LongestName && !name.Any(char.IsControl);
}
