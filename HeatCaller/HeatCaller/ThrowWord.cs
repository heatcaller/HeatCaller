using System.Text.RegularExpressions;

namespace HeatCaller;

/// <summary>What words said on the mic throw to HeatCaller.</summary>
internal enum ThrowKind
{
    /// <summary>Nothing: ordinary commentary.</summary>
    None,

    /// <summary>"HeatCaller, where's Mia?" - a question, answered like a typed one.</summary>
    Question,

    /// <summary>"HeatCaller, you take it" - the race handed over, as You Take It does.</summary>
    YouTakeIt,
}

/// <summary>
/// The on-air throw (co-announcer plan, phase 3b): the announcer says
/// "HeatCaller, ..." on the mic, and HeatCaller answers.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): talkback is the main way to ask; the throw is
/// for show, so it is off until the club ticks it. "HeatCaller" is said in
/// welcomes and sponsor reads ("HeatCaller timing tonight is brought to you
/// by..."), so it only counts at the very start of what was heard and only
/// when a question or a hand-over follows - anything else is commentary, not
/// a wake. The recogniser writes the name a few ways; all are taken.
/// </remarks>
internal static class ThrowWord
{
    private static readonly Regex Wake = new(
        @"^\s*(?:(?:hey|ok|okay)[\s,]+)?heat[\s-]?caller\b[\s,.!?:;-]*(?<rest>.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private static readonly Regex HandOver = new(
        @"^(?:you\s+take\s+it|take\s+it|take\s+over|over\s+to\s+you|you'?ve\s+got\s+it|you\s+have\s+it|it'?s\s+yours)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Asking = new(
        @"^(?:what|what's|whats|where|where's|wheres|who|who's|whos|how|how's|hows|which|when|has|have|is|are|was|did|does|can|any|gap|give|tell|remind)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>What a stretch of heard words throws to HeatCaller, and the question when it is one.</summary>
    public static (ThrowKind Kind, string? Question) Read(string? heard)
    {
        if (string.IsNullOrWhiteSpace(heard) || Wake.Match(heard) is not { Success: true } wake)
        {
            return (ThrowKind.None, null);
        }

        var rest = wake.Groups["rest"].Value.Trim().TrimEnd('.', '!', ' ');
        if (HandOver.IsMatch(rest))
        {
            return (ThrowKind.YouTakeIt, null);
        }

        return Asking.IsMatch(rest) && rest.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 2
            ? (ThrowKind.Question, rest)
            : (ThrowKind.None, null);
    }
}
