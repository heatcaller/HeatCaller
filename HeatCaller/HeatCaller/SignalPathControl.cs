using System.Drawing.Drawing2D;

namespace HeatCaller;

/// <summary>
/// THE SIGNAL PATH (28 Nov 2026, stream setup plan S1, asked for by Asher:
/// "make it look/work like you would pay $10k for it"). The six links of
/// the stream chain drawn as a broadcast engineer draws a signal chain: a
/// node for each, left to right, joined by a line that is lit as far as the
/// signal gets. A director sees in one glance where the night stops - the
/// first node that isn't green - without reading six sentences.
///
/// Draw-only, like NextUpBar: StreamPageControl hands it the statuses. As
/// wide as the page; at a narrow width (or a large text size) it folds to
/// two rows of three, so a node's caption is never cut.
/// </summary>
internal sealed class SignalPathControl : Control
{
    private static readonly string[] Captions = ["Camera", "Sound", "Upload", "YouTube", "HeatCaller", "Phones"];
    private IReadOnlyList<StreamChain.Status> _chain = [];

    public SignalPathControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Tag = AppTheme.KeepBackColor;
        AccessibleRole = AccessibleRole.Diagram;
        AccessibleName = "The stream's signal path";
        Margin = Padding.Empty;
        FitHeight();
    }

    /// <summary>
    /// A light was clicked (30 Nov 2026, Asher: "click on one of the six
    /// streaming circles and have the screen open to that step"): the page
    /// opens that link's row. Before, the lights only drew.
    /// </summary>
    public event Action<StreamChain.LinkId>? LinkClicked;

    /// <summary>The light under a point, by its node or its caption; null between them.</summary>
    internal StreamChain.LinkId? LinkAt(Point p)
    {
        if (_chain.Count == 0)
        {
            return null;
        }

        var perRow = Folded(Width) ? 3 : 6;
        var cell = Width / (float)perRow;

        for (var i = 0; i < 6 && i < _chain.Count; i++)
        {
            var row = i / perRow;
            var area = new RectangleF(cell * (i % perRow), 4 + row * RowHeight - 4, cell, RowHeight);

            if (area.Contains(p))
            {
                return _chain[i].Link;
            }
        }

        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = LinkAt(e.Location) is null ? Cursors.Default : Cursors.Hand;
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);

        if (e.Button == MouseButtons.Left && LinkAt(e.Location) is { } link)
        {
            LinkClicked?.Invoke(link);
        }
    }

    // The part a long run is working on (30 Nov 2026, plans/stream-wait-motion-plan.md, option B).
    private StreamChain.LinkId? _runLink;
    private StreamWaitLook.Turn _runTurn;
    private double _dot;
    private bool _dotsMove;

    /// <summary>
    /// The part a long run is at, whose turn it is, and where its dots are
    /// on the wire into it (0 to 1). Null link: no run, the lights as the
    /// chain says. Only repainted when something changed.
    /// </summary>
    public void ShowRun(StreamChain.LinkId? link, StreamWaitLook.Turn turn, double dot, bool moving)
    {
        if (link == _runLink && turn == _runTurn && moving == _dotsMove && Math.Abs(dot - _dot) < 0.003)
        {
            return;
        }

        var said = link != _runLink || turn != _runTurn;
        _runLink = link;
        _runTurn = turn;
        _dot = dot;
        _dotsMove = moving;

        // A screen reader hears which part is being worked on when it changes, never each frame.
        if (said)
        {
            AccessibleName = link is { } l && turn != StreamWaitLook.Turn.None
                ? $"The stream's signal path: {Captions[(int)l]}, {TurnWords(turn)}"
                : "The stream's signal path";
            AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
        }

        Invalidate();
    }

    internal (StreamChain.LinkId? Link, StreamWaitLook.Turn Turn) RunShown => (_runLink, _runTurn);

    private static string TurnWords(StreamWaitLook.Turn turn) => turn switch
    {
        StreamWaitLook.Turn.Working => "HeatCaller is working on it",
        StreamWaitLook.Turn.Waiting => "waiting",
        StreamWaitLook.Turn.Person => "needs you",
        StreamWaitLook.Turn.Stopped => "stopped",
        _ => string.Empty,
    };

    /// <summary>The statuses to draw, in page order.</summary>
    public void Show(IReadOnlyList<StreamChain.Status> chain)
    {
        _chain = chain;
        AccessibleDescription = string.Join("; ", chain.Select(s => $"{s.Name}: {s.Light}"));
        FitHeight();
        Invalidate();
    }

    /// <summary>
    /// As tall as its one or two rows of nodes at the width it was given.
    /// WHY (28 Nov 2026, stream setup plan S1, found taking the Stream page's
    /// pictures): the card's column uses a part's own height, and a bare
    /// Control starts 0 tall, so the signal path - the page's centrepiece -
    /// was never on screen at all; GetPreferredSize was never asked.
    /// </summary>
    private void FitHeight()
    {
        var height = GetPreferredSize(new Size(Width, 0)).Height;

        if (Height != height)
        {
            Height = height;
        }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        FitHeight();
    }

    /// <summary>A node's circle across, at the text size in use.</summary>
    private int Node => Math.Max(26, AppTheme.TitleFont.Height + 6);

    /// <summary>Two rows of three when six nodes and their captions don't fit across.</summary>
    private bool Folded(int width) =>
        width < Captions.Max(c => TextRenderer.MeasureText(c, AppTheme.SmallFont).Width + 24) * 6;

    private int RowHeight => Node + AppTheme.SmallFont.Height + 14;

    public override Size GetPreferredSize(Size proposedSize)
    {
        var width = proposedSize.Width is > 0 and < int.MaxValue / 4 ? proposedSize.Width : Width;
        return new Size(width, (Folded(width) ? 2 : 1) * RowHeight + 8);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var behind = new SolidBrush(Parent?.BackColor ?? AppTheme.Surface))
        {
            g.FillRectangle(behind, ClientRectangle);
        }

        if (_chain.Count == 0)
        {
            return;
        }

        var folded = Folded(Width);
        var perRow = folded ? 3 : 6;
        var cell = Width / (float)perRow;
        var centres = new PointF[6];

        for (var i = 0; i < 6; i++)
        {
            var row = i / perRow;
            var col = i % perRow;
            centres[i] = new PointF(cell * col + cell / 2f, 4 + row * RowHeight + Node / 2f);
        }

        // The line, lit as far as the signal gets: green up to the first
        // link that isn't green, then the muted line of a path not reached.
        var reached = 0;
        while (reached < _chain.Count && _chain[reached].Light == StreamChain.Light.Green) reached++;

        for (var i = 0; i < 5; i++)
        {
            var a = centres[i];
            var b = centres[i + 1];

            // A segment is lit when the signal has got through both of its nodes.
            var lit = i + 1 < reached;
            using var pen = new Pen(lit ? AppTheme.Success : AppTheme.Border, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round };

            if (Math.Abs(a.Y - b.Y) < 0.5f)
            {
                g.DrawLine(pen, a.X + Node / 2f + 4, a.Y, b.X - Node / 2f - 4, b.Y);
            }
            else
            {
                // Folded: down from the end of the first row to the start of the second.
                var mid = (a.Y + b.Y) / 2f;
                g.DrawLines(pen, [new PointF(a.X, a.Y + Node / 2f + 2), new PointF(a.X, mid), new PointF(b.X, mid), new PointF(b.X, b.Y - Node / 2f - 2)]);
            }
        }

        var runAt = _runLink is { } rl && _runTurn != StreamWaitLook.Turn.None ? (int)rl : -1;

        if (runAt >= 0 && _runTurn is StreamWaitLook.Turn.Working or StreamWaitLook.Turn.Waiting)
        {
            DrawDots(g, centres, runAt);
        }

        for (var i = 0; i < 6 && i < _chain.Count; i++)
        {
            var s = _chain[i];
            var c = centres[i];
            var colour = s.Light switch
            {
                StreamChain.Light.Green => AppTheme.Success,
                StreamChain.Light.Amber => AppTheme.Warning,
                StreamChain.Light.Red => AppTheme.Danger,
                _ => AppTheme.TextMuted,
            };
            var box = new RectangleF(c.X - Node / 2f, c.Y - Node / 2f, Node, Node);

            // WHY (30 Nov 2026, the build's first picture): the part a run is
            // working on kept the chain's amber "!", which reads "needs you"
            // while HeatCaller is fixing it. It takes the run's colour then.
            var running = i == runAt;

            if (running)
            {
                colour = StreamWaitColours.For(_runTurn);
            }

            if (s.Light == StreamChain.Light.Off && !running)
            {
                using var ring = new Pen(colour, 2f);
                g.DrawEllipse(ring, box);
            }
            else
            {
                // A soft halo behind a lit node, then the node itself.
                using (var halo = new SolidBrush(Color.FromArgb(46, colour)))
                {
                    g.FillEllipse(halo, RectangleF.Inflate(box, 5, 5));
                }

                using var fill = new SolidBrush(colour);
                g.FillEllipse(fill, box);
            }

            if (i == runAt)
            {
                var turnColour = StreamWaitColours.For(_runTurn);
                var breath = _dotsMove ? 0.5 - 0.5 * Math.Cos(2 * Math.PI * _dot) : 0.6;
                using (var glow = new SolidBrush(Color.FromArgb((int)(40 + 70 * breath), turnColour)))
                {
                    g.FillEllipse(glow, RectangleF.Inflate(box, 6 + 3 * (float)breath, 6 + 3 * (float)breath));
                }

                using var ring = new Pen(turnColour, 3f);
                g.DrawEllipse(ring, RectangleF.Inflate(box, 2, 2));
            }

            var mark = running ? _runTurn switch
            {
                StreamWaitLook.Turn.Person => "!",
                StreamWaitLook.Turn.Stopped => "✕",
                _ => "…",
            } : s.Light switch
            {
                StreamChain.Light.Green => "✓",
                StreamChain.Light.Amber => "!",
                StreamChain.Light.Red => "✕",
                _ => (i + 1).ToString(),
            };
            TextRenderer.DrawText(g, mark, AppTheme.BoldFont, Rectangle.Round(box),
                s.Light == StreamChain.Light.Off && !running ? AppTheme.TextMuted : AppTheme.Background,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            var caption = new Rectangle((int)(c.X - cell / 2f), (int)(box.Bottom + 6), (int)cell, AppTheme.SmallFont.Height + 4);
            TextRenderer.DrawText(g, Captions[i], AppTheme.SmallFont, caption,
                s.Light == StreamChain.Light.Off ? AppTheme.TextMuted : AppTheme.TextDark,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// Three dots on the wire into the part being worked on: solid while
    /// HeatCaller works, hollow while it waits. Into Camera, the first part,
    /// they come from its right. Still, and dashed, with animations off.
    /// </summary>
    private void DrawDots(Graphics g, PointF[] centres, int at)
    {
        var from = at == 0 ? 1 : at - 1;
        var a = centres[from];
        var b = centres[at];

        if (Math.Abs(a.Y - b.Y) > 0.5f)
        {
            return; // Folded onto two rows: the ring alone says it.
        }

        var dir = Math.Sign(b.X - a.X);
        var x0 = a.X + dir * (Node / 2f + 6);
        var x1 = b.X - dir * (Node / 2f + 8);
        var colour = StreamWaitColours.For(_runTurn);
        var size = Math.Max(6f, Node / 4f);

        if (!_dotsMove)
        {
            using var dashed = new Pen(colour, 3f) { DashStyle = DashStyle.Dash };
            g.DrawLine(dashed, x0, a.Y, x1, b.Y);
            return;
        }

        for (var j = 0; j < 3; j++)
        {
            var t = (_dot + j / 3.0) % 1.0;
            var x = (float)(x0 + (x1 - x0) * t);
            var alpha = (int)(255 * (0.35 + 0.65 * Math.Sin(Math.PI * t)));
            var dot = new RectangleF(x - size / 2, a.Y - size / 2, size, size);

            if (_runTurn == StreamWaitLook.Turn.Working)
            {
                using var fill = new SolidBrush(Color.FromArgb(alpha, colour));
                g.FillEllipse(fill, dot);
            }
            else
            {
                using var ring = new Pen(Color.FromArgb(alpha, colour), 2f);
                g.DrawEllipse(ring, dot);
            }
        }
    }
}
