namespace HeatCaller;

/// <summary>The iPad Announcer's own settings as they stand: its cards, the line between its columns, and how it reads.</summary>
/// <param name="FollowsPc">True until the cards are arranged on the iPad: it shows the PC's arrangement, and follows it.</param>
/// <param name="TextSize">100, 115 or 130 (A, A+, A++).</param>
/// <param name="Contrast">"auto" (follow the iPad's Increase Contrast), "dark" or "light".</param>
/// <param name="Look">A built-in look's key, or empty for the club's look.</param>
internal sealed record AnnouncerTablet(AnnouncerArrangement Arrangement, bool FollowsPc, double Share, int TextSize, string Contrast, string Look);

/// <summary>What an arrange press did: the tablet's cards and share as they are to be kept, and what the page says.</summary>
/// <param name="Cards">The saved string (AnnouncerColumns.Write), or empty to follow the PC again.</param>
internal sealed record TabletArranged(string Cards, double Share, string Said);

/// <summary>
/// The rules for the iPad Announcer's own arrangement and reading settings
/// (plans/announcer-tablet-plan.md, sections 3a and 6a). Pure.
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher: "it should populate what the pc is showing but
/// then allow the user to cusomize them on ipad"): the iPad starts as the PC's
/// arrangement and follows it, until the first change on the iPad copies it
/// and changes the copy. Put the Cards Back on the iPad goes back to following
/// the PC, not to the built-in default. Kept on the PC, never in the iPad's
/// storage, which belongs to the PC's address and so resets at every venue.
/// The moves are AnnouncerColumns' own - there is no second copy of them.
/// </remarks>
internal static class AnnouncerTabletRules
{
    /// <summary>What Put the Cards Back says on the iPad.</summary>
    public const string BackToPc = "Back to the PC's arrangement.";

    /// <summary>The text sizes, as the relay's A, A+ and A++ have them.</summary>
    public static readonly int[] TextSizes = { 100, 115, 130 };

    /// <summary>The contrast settings: as the iPad's own setting says, or high contrast dark or light.</summary>
    public static readonly string[] Contrasts = { "auto", "dark", "light" };

    /// <summary>
    /// Whether a saved arrangement is one the iPad really made: every part
    /// L=, R= or H=, every name a card, every card exactly once, and at
    /// least one shown. AnnouncerColumns.Parse never fails, so it can't say
    /// this; a broken string falls back to the PC's arrangement, not to
    /// whatever Parse could make of it.
    /// </summary>
    public static bool IsWhole(string? saved)
    {
        if (string.IsNullOrWhiteSpace(saved))
        {
            return false;
        }

        var seen = new HashSet<AnnouncerCard>();
        var shown = 0;

        foreach (var part in saved.Split(';'))
        {
            var equals = part.IndexOf('=');
            if (equals < 0)
            {
                return false;
            }

            var list = part[..equals].Trim().ToUpperInvariant();
            if (list is not ("L" or "R" or "H"))
            {
                return false;
            }

            foreach (var key in part[(equals + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (AnnouncerColumns.CardOf(key) is not { } card || !seen.Add(card))
                {
                    return false;
                }

                shown += list == "H" ? 0 : 1;
            }
        }

        return seen.Count == AnnouncerColumns.AllCards.Count && shown > 0;
    }

    /// <summary>The iPad's settings from what the PC keeps: its own arrangement when it has a whole one, the PC's otherwise.</summary>
    public static AnnouncerTablet From(string? tabletCards, double tabletShare, string? pcCards, double pcShare,
        int textSize, string? contrast, string? look)
    {
        var follows = !IsWhole(tabletCards);

        return new AnnouncerTablet(
            AnnouncerColumns.Parse(follows ? pcCards : tabletCards),
            follows,
            AnnouncerColumns.ClampShare(follows ? pcShare : tabletShare),
            TextSizeOf(textSize),
            ContrastOf(contrast),
            LookOf(look));
    }

    /// <summary>A text size the page offers, or 100.</summary>
    public static int TextSizeOf(int size) => TextSizes.Contains(size) ? size : 100;

    /// <summary>A contrast setting the page offers, or "auto".</summary>
    public static string ContrastOf(string? contrast) =>
        Contrasts.FirstOrDefault(c => string.Equals(c, contrast?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "auto";

    /// <summary>A built-in look's key, or empty - the club's look - for anything else.</summary>
    public static string LookOf(string? look) =>
        Looks.BuiltIn.FirstOrDefault(l => string.Equals(l.Key, look?.Trim(), StringComparison.OrdinalIgnoreCase))?.Key ?? string.Empty;

    /// <summary>
    /// An arrange press from the iPad, run through AnnouncerColumns. Null for
    /// one it doesn't know. <paramref name="want"/> is moveto-left,
    /// moveto-right, up, down, hide, show, putback, or share:0.42 (the line
    /// dragged, sent once when the finger lifts).
    /// </summary>
    public static TabletArranged? Arrange(AnnouncerTablet now, string? want, string? cardKey)
    {
        var arrangement = now.Arrangement;
        var share = now.Share;
        var w = want?.Trim().ToLowerInvariant() ?? string.Empty;

        if (w == "putback")
        {
            return new TabletArranged(string.Empty, share, BackToPc);
        }

        if (w.StartsWith("share:", StringComparison.Ordinal))
        {
            return double.TryParse(w["share:".Length..], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var dragged) && !double.IsNaN(dragged)
                ? new TabletArranged(AnnouncerColumns.Write(arrangement), AnnouncerColumns.ClampShare(dragged), string.Empty)
                : null;
        }

        if (AnnouncerColumns.CardOf(cardKey) is not { } card)
        {
            return null;
        }

        AnnouncerArrangement? moved = w switch
        {
            "moveto-left" => AnnouncerColumns.MoveTo(arrangement, card, CardColumn.Left),
            "moveto-right" => AnnouncerColumns.MoveTo(arrangement, card, CardColumn.Right),
            "up" => AnnouncerColumns.MoveUp(arrangement, card),
            "down" => AnnouncerColumns.MoveDown(arrangement, card),
            "hide" => AnnouncerColumns.Hide(arrangement, card),
            "show" => AnnouncerColumns.Show(arrangement, card),
            _ => null,
        };

        return moved is null ? null : new TabletArranged(AnnouncerColumns.Write(moved), share, string.Empty);
    }
}
