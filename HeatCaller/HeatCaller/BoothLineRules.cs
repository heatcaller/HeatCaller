using System.Text.RegularExpressions;

namespace HeatCaller;

/// <summary>
/// What the co-announcer must never say, to the room or on a card
/// (plans/co-announcer-plan.md, section 1, rules 6, 9 and 10), as pure rules.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "proceed from step to step"): three kinds of line
/// are never the co-announcer's. A child at the back hearing "lapped" or "a
/// lap down" over the PA, in front of their family. A penalty, protest or
/// jump start, which the race director words with care. And praise for the
/// human ("good spot, Dave"), which makes the tool sound like a character
/// and gets it mocked at a club track. The app had a clean tone for juniors
/// (CommentaryTones.Effective) but nothing that kept these words out of a
/// line.
/// </remarks>
internal static partial class BoothLineRules
{
    /// <summary>Never in a juniors' heat: being lapped, the gap to the leader, falling behind, crashing, being slow, pressure.</summary>
    internal static readonly string[] JuniorWords =
    {
        "lapped", "lap down", "laps down", "to the leader", "behind the leader", "off the lead",
        "falling back", "fell back", "dropped back", "drops back", "going backwards",
        "crash", "crashed", "crashes", "crashing", "slow", "slower", "slowest", "last place", "dead last",
        "pressure", "disappoint*", "struggl*", "nervous",
    };

    /// <summary>The race director's calls: never said or hinted at by the co-announcer.</summary>
    internal static readonly string[] RaceDirectorWords =
    {
        "penalty", "penalties", "penalis*", "penaliz*", "jump start", "jump-start", "jumped the start",
        "protest", "protests", "disqualif*", "dq", "dq'd", "black flag", "stop and go", "stop-and-go",
        "drive-through", "drive through", "under investigation", "steward*", "warning",
    };

    /// <summary>Praise or friendliness aimed at the human.</summary>
    internal static readonly string[] PraiseWords =
    {
        "good spot", "great spot", "well spotted", "good call", "great call", "nice call", "nice one", "well said",
    };

    /// <summary>True when a line says nothing a juniors' heat must not hear.</summary>
    public static bool JuniorSafe(string? line) => !Says(line, JuniorWords);

    /// <summary>True when a line leaves the race director's calls alone.</summary>
    public static bool LeavesRaceDirectorCalls(string? line) => !Says(line, RaceDirectorWords);

    /// <summary>True when a line doesn't praise the human.</summary>
    public static bool NoPraise(string? line) => !Says(line, PraiseWords);

    /// <summary>
    /// Whether the co-announcer may use a line at all, to the room or on a
    /// card: never a race director's call, never praise, and in a juniors'
    /// heat never the words juniors are spared.
    /// </summary>
    public static bool MayUse(string? line, bool juniorHeat) =>
        LeavesRaceDirectorCalls(line) && NoPraise(line) && (!juniorHeat || JuniorSafe(line));

    /// <summary>
    /// True when the line holds any of the phrases, whole words only, case
    /// ignored. A phrase ending in * matches any ending ("disqualif*").
    /// </summary>
    private static bool Says(string? line, IEnumerable<string> phrases)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        var text = Spaces().Replace(line, " ");

        foreach (var phrase in phrases)
        {
            var open = phrase.EndsWith('*');
            var body = Regex.Escape(open ? phrase[..^1] : phrase).Replace(@"\ ", @"\s+", StringComparison.Ordinal);
            var pattern = open ? $@"\b{body}" : $@"\b{body}\b";

            if (Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
