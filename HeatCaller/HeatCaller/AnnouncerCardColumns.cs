using System.Drawing.Drawing2D;

namespace HeatCaller;

/// <summary>
/// The Announcer window's cards in two columns you arrange: each card in the
/// left column, the right one or hidden, in the order set
/// (AnnouncerArrangement), with a line between the columns that can be
/// dragged (plans/announcer-layout-plan.md, section 3).
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher: "build 2 with customizable column"): the page had
/// two fixed bands, the running order beside the talking points and the
/// spotlight beside the last summary. What an announcer wants in view
/// differs by club and by screen, so the cards go where they're put.
///
/// The rules (where a card goes, how wide each column is, where a drag
/// stops) are AnnouncerColumns', tested without a form. This only places
/// the cards by them:
///   - The running order and the talking points take the height their
///     column has left (shared equally when both are in one); the spotlight
///     and the summary are as tall as their lines.
///   - When both columns end with a card that is as tall as its lines, the
///     two are made the same height, so the bottom row ends level, as the
///     page's lower band always did.
///   - A column with no card in it is not shown: the other takes the whole
///     width, and there's no line to drag.
/// Placed by hand rather than by a table, for the reason Beside gives: a
/// table that sizes itself grows when a line wraps and doesn't shrink back.
/// </remarks>
internal sealed class AnnouncerCardColumns : Panel
{
    private readonly IReadOnlyDictionary<AnnouncerCard, Section> _cards;
    private readonly IReadOnlyDictionary<AnnouncerCard, Func<int>> _leastWidths;

    private AnnouncerArrangement _arrangement = AnnouncerColumns.Default;
    private double _share = AnnouncerColumns.DefaultShare;

    // The drag: where in the line the mouse took hold, while it's held.
    private bool _dragging;
    private int _grabOffset;
    private bool _overLine;

    // Placing sets the cards' bounds, which lays them out, which asks this
    // to place them again: once more at most, for a card whose height its
    // new width changed.
    private bool _placing;
    private bool _placeAgain;

    /// <summary>The line between the columns was let go of at a new share - kept by the page (AppSettings.AnnouncerColumnShare).</summary>
    public event Action? ShareChanged;

    /// <param name="cards">The four cards, made by the page and re-parented here.</param>
    /// <param name="leastWidths">How narrow each card can be, asked whenever the columns are placed: what its picker, headings, buttons and caption need.</param>
    public AnnouncerCardColumns(IReadOnlyDictionary<AnnouncerCard, Section> cards, IReadOnlyDictionary<AnnouncerCard, Func<int>> leastWidths)
    {
        // Held while the window is being built - see LayoutFreeze.
        LayoutFreeze.Adopt(this);

        _cards = cards;
        _leastWidths = leastWidths;

        Margin = Padding.Empty;
        Padding = Padding.Empty;
        Tag = AppTheme.KeepBackColor;
        DoubleBuffered = true;

        foreach (var card in AnnouncerColumns.AllCards.Select(c => _cards[c]))
        {
            card.AutoSize = false;
            card.Margin = Padding.Empty;
            card.Dock = DockStyle.None;
            Controls.Add(card);

            // A line in a card wrapping, or a part in it shown, is something
            // only the card sees (as Beside's AddSideCard).
            card.Layout += (_, _) => CardLaidOut();
        }

        ShowArranged();
    }

    /// <summary>The gap between the two columns, where the line is.</summary>
    public static int Gutter => UiLayout.RowGap;

    /// <summary>The gap between two cards in a column, as the page's bands always had.</summary>
    public static int CardGap => UiLayout.SectionGap;

    /// <summary>Where the cards are. Setting it moves them at once.</summary>
    public AnnouncerArrangement Arrangement
    {
        get => _arrangement;
        set
        {
            if (_arrangement.SameAs(value))
            {
                return;
            }

            _arrangement = value;
            ShowArranged();
            Pieces.FillPageOf(this)?.LeastHeightMayHaveChanged();
            PerformLayout();
            Invalidate();
        }
    }

    /// <summary>The left column's share of the width (AnnouncerColumns.ClampShare).</summary>
    public double Share
    {
        get => _share;
        set
        {
            var share = AnnouncerColumns.ClampShare(value);
            if (share.Equals(_share))
            {
                return;
            }

            _share = share;
            PerformLayout();
            Invalidate();
        }
    }

    /// <summary>The least height this can do with at <paramref name="width"/>: the taller column, its filling cards at their least.</summary>
    public int LeastHeight(int width)
    {
        var (left, right) = ColumnWidths(width);
        var shown = AnnouncerColumns.ColumnsShown(_arrangement);
        var lastLevel = LevelHeight(left, right);

        return Math.Max(
            shown.Left ? ColumnLeast(CardColumn.Left, left, lastLevel) : 0,
            shown.Right ? ColumnLeast(CardColumn.Right, right, lastLevel) : 0);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var width = proposedSize.Width is > 0 and < int.MaxValue / 4 ? proposedSize.Width : Width;
        return new Size(width, LeastHeight(width));
    }

    /// <summary>The line between the columns, as it is placed now. Empty while only one column shows.</summary>
    internal Rectangle LineBounds
    {
        get
        {
            if (!AnnouncerColumns.CanDrag(_arrangement))
            {
                return Rectangle.Empty;
            }

            var (left, _) = ColumnWidths(ClientSize.Width);
            return new Rectangle(left, 0, Gutter, ClientSize.Height);
        }
    }

    /// <summary>Drags the line so the left column is <paramref name="leftWidth"/> wide, as a mouse drag would, and lets go - for tests.</summary>
    internal void DragLineTo(int leftWidth)
    {
        if (DragTo(leftWidth))
        {
            ShareChanged?.Invoke();
        }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        // A card that grew changes the least the page can do with; the page
        // is told first (FillPage.LeastHeightMayHaveChanged).
        Pieces.FillPageOf(this)?.LeastHeightMayHaveChanged();
        Place();
        base.OnLayout(levent);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_dragging)
        {
            DragTo(e.X - _grabOffset);
            return;
        }

        var over = HitsLine(e.Location);
        if (over != _overLine)
        {
            _overLine = over;
            Cursor = over ? Cursors.VSplit : Cursors.Default;
            Invalidate(GripArea());
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);

        if (e.Button == MouseButtons.Left && HitsLine(e.Location))
        {
            _dragging = true;
            _grabOffset = e.X - LineBounds.Left;
            Capture = true;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);

        if (_dragging)
        {
            _dragging = false;
            Capture = false;
            ShareChanged?.Invoke();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);

        if (_overLine && !_dragging)
        {
            _overLine = false;
            Cursor = Cursors.Default;
            Invalidate(GripArea());
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        var line = LineBounds;
        if (line.IsEmpty)
        {
            return;
        }

        // A short grip in the middle of the gap, so the line can be found;
        // stronger while the mouse is on it.
        var grip = GripArea();
        var alpha = _overLine || _dragging ? 200 : 90;
        using var pen = new Pen(Color.FromArgb(alpha, AppTheme.TextMuted), Math.Max(2, UiLayout.AtTextSize(2)))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var x = grip.Left + grip.Width / 2f;
        e.Graphics.DrawLine(pen, x, grip.Top, x, grip.Bottom);
    }

    /// <summary>Where the grip is drawn: the line's middle, about 40px tall.</summary>
    private Rectangle GripArea()
    {
        var line = LineBounds;
        if (line.IsEmpty)
        {
            return Rectangle.Empty;
        }

        var tall = UiLayout.AtTextSize(40);
        return new Rectangle(line.Left, line.Top + Math.Max(0, (line.Height - tall) / 2), line.Width, Math.Min(tall, line.Height));
    }

    /// <summary>Whether a point is on the line: the gap, and a few pixels either side so it's easy to take hold of.</summary>
    private bool HitsLine(Point point)
    {
        var line = LineBounds;
        if (line.IsEmpty)
        {
            return false;
        }

        line.Inflate(UiLayout.AtTextSize(4), 0);
        return line.Contains(point);
    }

    /// <summary>The line moved by the mouse: a new share, where AnnouncerColumns lets it stop. Whether it moved.</summary>
    private bool DragTo(int leftWidth)
    {
        var room = Math.Max(0, ClientSize.Width - Gutter);
        var share = AnnouncerColumns.ShareFromDrag(room, leftWidth, ColumnLeastWidth(CardColumn.Left), ColumnLeastWidth(CardColumn.Right), _share);

        if (share.Equals(_share))
        {
            return false;
        }

        Share = share;
        return true;
    }

    /// <summary>Only the cards in a column show; the hidden ones are off the page.</summary>
    private void ShowArranged()
    {
        // Set every time, never read back: Visible reads false on a card whose
        // window is not on screen, so a card being hidden there looked hidden
        // already and stayed (lookback, 6 Dec 2026).
        foreach (var card in AnnouncerColumns.AllCards)
        {
            _cards[card].Visible = _arrangement.ColumnOf(card) != CardColumn.Hidden;
        }

        // Tab goes down the left column, then down the right, as the eye
        // reads them, wherever the cards were put.
        var tab = 0;
        foreach (var card in _arrangement.Left.Concat(_arrangement.Right).Concat(_arrangement.Hidden))
        {
            _cards[card].TabIndex = tab++;
        }
    }

    /// <summary>How narrow a column can be: the widest least of the cards in it.</summary>
    private int ColumnLeastWidth(CardColumn column) =>
        _arrangement.In(column).Select(c => _leastWidths[c]()).DefaultIfEmpty(0).Max();

    /// <summary>The two columns' widths at <paramref name="width"/>; one column shown has all of it.</summary>
    private (int Left, int Right) ColumnWidths(int width)
    {
        var shown = AnnouncerColumns.ColumnsShown(_arrangement);
        width = Math.Max(0, width);

        if (!shown.Left)
        {
            return (0, width);
        }

        if (!shown.Right)
        {
            return (width, 0);
        }

        return AnnouncerColumns.Widths(width - Gutter, _share, ColumnLeastWidth(CardColumn.Left), ColumnLeastWidth(CardColumn.Right));
    }

    /// <summary>A card's own height at a width: as tall as its lines (Section.GetPreferredSize).</summary>
    private int OwnHeight(AnnouncerCard card, int width) =>
        _cards[card].GetPreferredSize(new Size(Math.Max(1, width), 0)).Height;

    /// <summary>
    /// The height the last cards of both columns share, when both columns
    /// show and both end with a card as tall as its lines; 0 otherwise.
    /// </summary>
    private int LevelHeight(int leftWidth, int rightWidth)
    {
        var shown = AnnouncerColumns.ColumnsShown(_arrangement);
        if (!shown.Left || !shown.Right)
        {
            return 0;
        }

        var left = _arrangement.Left[^1];
        var right = _arrangement.Right[^1];

        if (AnnouncerColumns.Fills(left) || AnnouncerColumns.Fills(right))
        {
            return 0;
        }

        return Math.Max(OwnHeight(left, leftWidth), OwnHeight(right, rightWidth));
    }

    /// <summary>A card's height in its column, the filling ones at their least.</summary>
    private int LeastOf(AnnouncerCard card, int width, bool last, int level) =>
        AnnouncerColumns.Fills(card)
            ? _cards[card].LeastHeight(Math.Max(1, width))
            : last && level > 0 ? level : OwnHeight(card, width);

    private int ColumnLeast(CardColumn column, int width, int level)
    {
        var cards = _arrangement.In(column);
        var total = 0;

        for (var i = 0; i < cards.Count; i++)
        {
            total += LeastOf(cards[i], width, i == cards.Count - 1, level) + (i < cards.Count - 1 ? CardGap : 0);
        }

        return total;
    }

    private void CardLaidOut()
    {
        if (_placing)
        {
            _placeAgain = true;
            return;
        }

        PerformLayout();
    }

    private void Place()
    {
        if (_placing)
        {
            _placeAgain = true;
            return;
        }

        _placing = true;
        try
        {
            for (var pass = 0; pass < 2; pass++)
            {
                _placeAgain = false;
                PlaceOnce();
                if (!_placeAgain)
                {
                    break;
                }
            }
        }
        finally
        {
            _placing = false;
        }
    }

    private void PlaceOnce()
    {
        var client = ClientSize;
        var (leftWidth, rightWidth) = ColumnWidths(client.Width);
        var level = LevelHeight(leftWidth, rightWidth);

        PlaceColumn(CardColumn.Left, 0, leftWidth);
        PlaceColumn(CardColumn.Right, client.Width - rightWidth, rightWidth);

        void PlaceColumn(CardColumn column, int left, int width)
        {
            var cards = _arrangement.In(column);
            if (cards.Count == 0)
            {
                return;
            }

            // What the filling cards share: whatever the others leave of the
            // height this has, on top of their least.
            var least = ColumnLeast(column, width, level);
            var fills = cards.Count(AnnouncerColumns.Fills);
            var spare = Math.Max(0, client.Height - least);
            var y = 0;
            var filled = 0;

            for (var i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                var height = LeastOf(card, width, i == cards.Count - 1, level);

                if (AnnouncerColumns.Fills(card) && fills > 0)
                {
                    // Shared equally; the last one takes what dividing left over.
                    filled++;
                    height += filled == fills ? spare - spare / fills * (fills - 1) : spare / fills;
                }

                var bounds = new Rectangle(left, y, Math.Max(1, width), Math.Max(1, height));
                if (_cards[card].Bounds != bounds)
                {
                    _cards[card].Bounds = bounds;
                }

                y += height + CardGap;
            }

            // A column with no card that fills: its last card (as tall as its
            // lines) goes to the bottom, so the bottom row ends level with
            // the other column's.
            if (fills == 0 && cards.Count > 0 && level > 0)
            {
                var last = _cards[cards[^1]];
                var bottom = new Rectangle(last.Left, Math.Max(last.Top, client.Height - last.Height), last.Width, last.Height);
                if (last.Bounds != bottom)
                {
                    last.Bounds = bottom;
                }
            }
        }
    }
}
