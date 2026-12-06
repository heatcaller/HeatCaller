namespace HeatCaller;

/// <summary>The four cards under the Announcer screen's banner, which can be arranged in two columns.</summary>
internal enum AnnouncerCard
{
    RunningOrder,
    TalkingPoints,
    Spotlight,
    LastRaceSummary,
}

/// <summary>Where a card is: the left column, the right one, or hidden.</summary>
internal enum CardColumn
{
    Left,
    Right,
    Hidden,
}

/// <summary>
/// Which cards are in which column, in order, and which are hidden. Every
/// card is in exactly one of the three lists.
/// </summary>
internal sealed record AnnouncerArrangement(
    IReadOnlyList<AnnouncerCard> Left,
    IReadOnlyList<AnnouncerCard> Right,
    IReadOnlyList<AnnouncerCard> Hidden)
{
    /// <summary>The list a column's cards are in.</summary>
    public IReadOnlyList<AnnouncerCard> In(CardColumn column) => column switch
    {
        CardColumn.Left => Left,
        CardColumn.Right => Right,
        _ => Hidden,
    };

    /// <summary>The column a card is in.</summary>
    public CardColumn ColumnOf(AnnouncerCard card) =>
        Left.Contains(card) ? CardColumn.Left : Right.Contains(card) ? CardColumn.Right : CardColumn.Hidden;

    /// <summary>Same cards in the same places, list by list (records compare lists by reference).</summary>
    public bool SameAs(AnnouncerArrangement other) =>
        Left.SequenceEqual(other.Left) && Right.SequenceEqual(other.Right) && Hidden.SequenceEqual(other.Hidden);
}

/// <summary>
/// The rules for the Announcer screen's arranged columns (plans/
/// announcer-layout-plan.md, section 3): where each card goes, how the
/// arrangement is kept in the settings, and how the line between the two
/// columns shares out the width. Pure, so they are tested without a form.
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher: "build 2 with customizable column"): the
/// running order, talking points, spotlight and last race summary were fixed
/// in two bands. Announcers read the page differently: some want the order
/// wide and the talking points beside it, some never look at the spotlight.
/// Each card can now go in either column or be hidden, and the line between
/// the columns can be dragged. A broken saved value never throws and never
/// loses a card: whatever it doesn't name goes where the default puts it.
/// </remarks>
internal static class AnnouncerColumns
{
    /// <summary>The share of the width the left column takes at first: half.</summary>
    public const double DefaultShare = 0.5;

    /// <summary>The narrowest the left column's share can be dragged to.</summary>
    public const double LeastShare = 0.25;

    /// <summary>The widest the left column's share can be dragged to.</summary>
    public const double MostShare = 0.75;

    /// <summary>
    /// Today's page: the running order over the spotlight on the left, the
    /// talking points over the last race summary on the right.
    /// </summary>
    public static AnnouncerArrangement Default { get; } = new(
        new[] { AnnouncerCard.RunningOrder, AnnouncerCard.Spotlight },
        new[] { AnnouncerCard.TalkingPoints, AnnouncerCard.LastRaceSummary },
        Array.Empty<AnnouncerCard>());

    /// <summary>Every card, in the order the default lists them.</summary>
    public static IReadOnlyList<AnnouncerCard> AllCards { get; } = Enum.GetValues<AnnouncerCard>();

    /// <summary>The column a card goes back to when it is shown again or not named: where the default has it.</summary>
    public static CardColumn HomeOf(AnnouncerCard card) => Default.ColumnOf(card);

    /// <summary>The card's name in the saved string. Never changed once saved: the settings keep it.</summary>
    private static string Key(AnnouncerCard card) => card switch
    {
        AnnouncerCard.RunningOrder => "order",
        AnnouncerCard.TalkingPoints => "talk",
        AnnouncerCard.Spotlight => "spotlight",
        AnnouncerCard.LastRaceSummary => "summary",
        _ => card.ToString(),
    };

    /// <summary>A card's name in the saved string, for the iPad's page and its arrange presses (6 Dec 2026).</summary>
    public static string KeyOf(AnnouncerCard card) => Key(card);

    /// <summary>The card a saved name stands for, or null for one that isn't a card.</summary>
    public static AnnouncerCard? CardOf(string? key) => string.IsNullOrWhiteSpace(key) ? null : CardFor(key);

    private static AnnouncerCard? CardFor(string key) =>
        AllCards.Cast<AnnouncerCard?>().FirstOrDefault(c => string.Equals(Key(c!.Value), key.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The arrangement as the settings keep it: "L=order,spotlight;R=talk,summary;H=".
    /// </summary>
    public static string Write(AnnouncerArrangement arrangement) =>
        string.Join(";",
            "L=" + string.Join(",", arrangement.Left.Select(Key)),
            "R=" + string.Join(",", arrangement.Right.Select(Key)),
            "H=" + string.Join(",", arrangement.Hidden.Select(Key)));

    /// <summary>
    /// The arrangement from the settings. Never throws: a missing, unknown or
    /// broken part is skipped, a card named twice keeps its first place, and
    /// a card not named goes where the default puts it. Every card ends up
    /// exactly once. With every card hidden, the default.
    /// </summary>
    public static AnnouncerArrangement Parse(string? saved)
    {
        if (string.IsNullOrWhiteSpace(saved))
        {
            return Default;
        }

        var left = new List<AnnouncerCard>();
        var right = new List<AnnouncerCard>();
        var hidden = new List<AnnouncerCard>();
        var placed = new HashSet<AnnouncerCard>();

        foreach (var part in saved.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = part.IndexOf('=');
            if (equals < 0)
            {
                continue;
            }

            var list = part[..equals].Trim().ToUpperInvariant() switch
            {
                "L" => left,
                "R" => right,
                "H" => hidden,
                _ => null,
            };

            if (list is null)
            {
                continue;
            }

            foreach (var key in part[(equals + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (CardFor(key) is { } card && placed.Add(card))
                {
                    list.Add(card);
                }
            }
        }

        // Not named (a card added after the string was saved, or a broken
        // string): where the default puts it, after what was named there.
        foreach (var card in AllCards.Where(c => !placed.Contains(c)))
        {
            (HomeOf(card) == CardColumn.Left ? left : right).Add(card);
        }

        return left.Count + right.Count == 0 ? Default : new AnnouncerArrangement(left, right, hidden);
    }

    /// <summary>The card moved to the end of a column; unchanged if it is already in that column.</summary>
    public static AnnouncerArrangement MoveTo(AnnouncerArrangement arrangement, AnnouncerCard card, CardColumn column)
    {
        if (arrangement.ColumnOf(card) == column)
        {
            return arrangement;
        }

        if (column == CardColumn.Hidden)
        {
            return Hide(arrangement, card);
        }

        var lists = Lists(arrangement);
        foreach (var list in lists.Values)
        {
            list.Remove(card);
        }

        lists[column].Add(card);
        return From(lists);
    }

    /// <summary>Whether the card can go up its column: shown, and not already at the top.</summary>
    public static bool CanMoveUp(AnnouncerArrangement arrangement, AnnouncerCard card) =>
        arrangement.ColumnOf(card) is var column && column != CardColumn.Hidden && IndexIn(arrangement, card, column) > 0;

    /// <summary>Whether the card can go down its column: shown, and not already at the bottom.</summary>
    public static bool CanMoveDown(AnnouncerArrangement arrangement, AnnouncerCard card) =>
        arrangement.ColumnOf(card) is var column && column != CardColumn.Hidden
        && IndexIn(arrangement, card, column) < arrangement.In(column).Count - 1;

    /// <summary>The card one place up its column; unchanged at the top or hidden.</summary>
    public static AnnouncerArrangement MoveUp(AnnouncerArrangement arrangement, AnnouncerCard card) =>
        CanMoveUp(arrangement, card) ? Swap(arrangement, card, -1) : arrangement;

    /// <summary>The card one place down its column; unchanged at the bottom or hidden.</summary>
    public static AnnouncerArrangement MoveDown(AnnouncerArrangement arrangement, AnnouncerCard card) =>
        CanMoveDown(arrangement, card) ? Swap(arrangement, card, +1) : arrangement;

    /// <summary>
    /// Whether the card can be hidden: shown, and not the last card shown. A
    /// page with every card hidden would have no caption left to right-click
    /// to bring one back, and without the co-announcer no gear either.
    /// </summary>
    public static bool CanHide(AnnouncerArrangement arrangement, AnnouncerCard card) =>
        arrangement.ColumnOf(card) != CardColumn.Hidden && arrangement.Left.Count + arrangement.Right.Count > 1;

    /// <summary>The card hidden; unchanged if it can't be (see CanHide).</summary>
    public static AnnouncerArrangement Hide(AnnouncerArrangement arrangement, AnnouncerCard card)
    {
        if (!CanHide(arrangement, card))
        {
            return arrangement;
        }

        var lists = Lists(arrangement);
        lists[arrangement.ColumnOf(card)].Remove(card);
        lists[CardColumn.Hidden].Add(card);
        return From(lists);
    }

    /// <summary>A hidden card shown again, at the end of the column the default has it in; unchanged if it is shown.</summary>
    public static AnnouncerArrangement Show(AnnouncerArrangement arrangement, AnnouncerCard card)
    {
        if (arrangement.ColumnOf(card) != CardColumn.Hidden)
        {
            return arrangement;
        }

        var lists = Lists(arrangement);
        lists[CardColumn.Hidden].Remove(card);
        lists[HomeOf(card)].Add(card);
        return From(lists);
    }

    /// <summary>Which of the two columns show: a column with no card in it is not shown, and the other takes the whole width.</summary>
    public static (bool Left, bool Right) ColumnsShown(AnnouncerArrangement arrangement) =>
        (arrangement.Left.Count > 0, arrangement.Right.Count > 0);

    /// <summary>Whether the line between the columns can be dragged: only with both columns shown.</summary>
    public static bool CanDrag(AnnouncerArrangement arrangement) =>
        ColumnsShown(arrangement) is (true, true);

    /// <summary>Whether a card takes the height its column has left (the running order and the talking points) rather than being as tall as its lines.</summary>
    public static bool Fills(AnnouncerCard card) => card is AnnouncerCard.RunningOrder or AnnouncerCard.TalkingPoints;

    /// <summary>The share kept between 0.25 and 0.75; anything not a number is the default, half.</summary>
    public static double ClampShare(double share) =>
        double.IsNaN(share) || double.IsInfinity(share) ? DefaultShare : Math.Clamp(share, LeastShare, MostShare);

    /// <summary>
    /// The two columns' widths in <paramref name="room"/> (the width less the
    /// gap between them), with the left one at its share. Never under what
    /// either column's cards need (their least) while there is room for
    /// both; with less room than both need, each gives up the same part of
    /// its least, as the page's columns always have. Widths add up to room.
    /// </summary>
    public static (int Left, int Right) Widths(int room, double share, int leftLeast, int rightLeast)
    {
        room = Math.Max(0, room);
        leftLeast = Math.Max(0, leftLeast);
        rightLeast = Math.Max(0, rightLeast);

        if (leftLeast + rightLeast >= room)
        {
            var squeezed = leftLeast + rightLeast == 0 ? room / 2 : (int)((long)leftLeast * room / (leftLeast + rightLeast));
            return (squeezed, room - squeezed);
        }

        var left = (int)Math.Round(room * ClampShare(share), MidpointRounding.AwayFromZero);
        left = Math.Clamp(left, leftLeast, room - rightLeast);
        return (left, room - left);
    }

    /// <summary>
    /// The share the line is dragged to: the left column <paramref name="leftWidth"/>
    /// wide. Stops at 0.25 and 0.75, and where either column would be under
    /// its least. Unchanged when there isn't room for both leasts.
    /// </summary>
    public static double ShareFromDrag(int room, int leftWidth, int leftLeast, int rightLeast, double current)
    {
        if (room <= 0 || Math.Max(0, leftLeast) + Math.Max(0, rightLeast) >= room)
        {
            return ClampShare(current);
        }

        // The 0.25-0.75 clamp can put a share under a column's least on a
        // narrow window; Widths keeps the least then, so the line still
        // stops where the cards need it to.
        var left = Math.Clamp(leftWidth, Math.Max(0, leftLeast), room - Math.Max(0, rightLeast));
        return ClampShare(left / (double)room);
    }

    private static int IndexIn(AnnouncerArrangement arrangement, AnnouncerCard card, CardColumn column)
    {
        var list = arrangement.In(column);
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == card)
            {
                return i;
            }
        }

        return -1;
    }

    private static AnnouncerArrangement Swap(AnnouncerArrangement arrangement, AnnouncerCard card, int by)
    {
        var column = arrangement.ColumnOf(card);
        var lists = Lists(arrangement);
        var list = lists[column];
        var at = list.IndexOf(card);
        (list[at], list[at + by]) = (list[at + by], list[at]);
        return From(lists);
    }

    private static Dictionary<CardColumn, List<AnnouncerCard>> Lists(AnnouncerArrangement arrangement) => new()
    {
        [CardColumn.Left] = arrangement.Left.ToList(),
        [CardColumn.Right] = arrangement.Right.ToList(),
        [CardColumn.Hidden] = arrangement.Hidden.ToList(),
    };

    private static AnnouncerArrangement From(Dictionary<CardColumn, List<AnnouncerCard>> lists) =>
        new(lists[CardColumn.Left], lists[CardColumn.Right], lists[CardColumn.Hidden]);
}
