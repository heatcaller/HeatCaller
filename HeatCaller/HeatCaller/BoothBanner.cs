using System.Drawing.Drawing2D;

namespace HeatCaller;

/// <summary>
/// The colors of the co-announcer's banner on the Announcer screen: a dark
/// band in every look, its words and its small print readable on it.
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher picked the teleprompter banner, Option 2 of six
/// layouts): the band is the sidebar's own color, which every look keeps
/// dark (Looks.Resolve), so it reads as one strong band in the light looks
/// too, as the mockup draws it. Its small print starts at the sidebar's
/// muted gray and is lifted toward the text color until it reads at 4.5:1,
/// since some looks' sidebars are lighter than others.
/// </remarks>
internal static class BannerColors
{
    /// <summary>Text on the band must read at least this well (WCAG AA for body text).</summary>
    public const double LeastContrast = 4.5;

    public static Color Back(ResolvedLook look) => look.Sidebar;

    public static Color Text(ResolvedLook look) => AppTheme.SidebarText;

    /// <summary>The heading and the small line: the sidebar's muted gray, lifted until it reads at 4.5:1 on the band.</summary>
    public static Color Muted(ResolvedLook look)
    {
        var back = Back(look);
        var text = Text(look);
        var muted = AppTheme.SidebarTextMuted;

        for (var step = 0; step < 10 && Looks.Contrast(muted, back) < LeastContrast; step++)
        {
            muted = Color.FromArgb(
                muted.R + (text.R - muted.R) / 3,
                muted.G + (text.G - muted.G) / 3,
                muted.B + (text.B - muted.B) / 3);
        }

        return Looks.Contrast(muted, back) >= LeastContrast ? muted : text;
    }
}

/// <summary>
/// The co-announcer's banner: one strong band across the Announcer screen.
/// On the left the card's heading, its big line and its small line, then
/// tonight's counts and How Did HeatCaller Do Tonight? when they show; on
/// the right Say It and Not Now stacked, a divider, then Quiet and You Take
/// It stacked, the biggest buttons on the page (plans/announcer-layout-plan.md,
/// section 2).
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher: "build 2 with customizable column"): the card was
/// a column of rows a third of the screen tall. The banner says the one line
/// to read in letters twice the body size, readable from a step back, with
/// the four buttons in reach beside it.
///
/// Placed by hand rather than by a table: the band must keep its height as
/// lines come and go (the heading one line, the big line two, the small
/// line two, whether shown or not), and a table that sizes itself grows when
/// a line wraps and doesn't shrink back (dotnet/winforms issue 10379).
/// </remarks>
internal sealed class BoothBanner : Panel
{
    /// <summary>Room inside the band's edge.</summary>
    public static readonly Padding Inset = new(20, 16, 20, 16);

    private const int Corner = 12;

    /// <summary>The narrowest the text gets beside the buttons; past that the buttons go under it.</summary>
    private const int LeastTextWidth = 300;

    private readonly List<(Label Label, int Lines, int GapBelow)> _lines = new();
    private readonly Button _nightButton;
    private readonly Button[] _talk;
    private readonly Button[] _hands;

    private ResolvedLook? _lookUsed;

    /// <summary>Whether How Did HeatCaller Do Tonight? shows. Kept, not read back from Visible, which reads false off screen.</summary>
    public bool NightShown
    {
        get => _nightShown;
        set
        {
            if (_nightShown != value)
            {
                _nightShown = value;
                _nightButton.Visible = value;
                LinesChanged();
            }
        }
    }

    private bool _nightShown;

    public BoothBanner(Label heading, Label big, Label small, Label tonight, Button night,
        Button sayIt, Button notNow, Button quiet, Button takeIt)
    {
        Margin = Padding.Empty;
        Padding = Inset;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Tag = AppTheme.KeepBackColor;
        DoubleBuffered = true;
        ResizeRedraw = true;

        // The heading one line, the big line two, the small line two - kept
        // whatever they say, so the band never hops as nudges come and go
        // (the spotlight's rule, ReserveLines). Tonight's counts only after
        // the last race.
        _lines.Add((heading, 1, UiLayout.AtTextSize(4)));
        _lines.Add((big, 2, UiLayout.AtTextSize(4)));
        _lines.Add((small, 2, 0));
        _lines.Add((tonight, 0, 0));
        _nightButton = night;
        _talk = new[] { sayIt, notNow };
        _hands = new[] { quiet, takeIt };

        foreach (var (label, _, _) in _lines)
        {
            label.AutoSize = false;
            label.Margin = Padding.Empty;
            label.UseMnemonic = false;
            Controls.Add(label);
        }

        foreach (var button in _talk.Concat(_hands).Append(night))
        {
            button.AutoSize = false;
            button.Margin = Padding.Empty;
            Controls.Add(button);
            button.TextChanged += (_, _) => PerformLayout();
            button.FontChanged += (_, _) => PerformLayout();
            button.VisibleChanged += (_, _) => PerformLayout();
        }

        foreach (var (label, _, _) in _lines)
        {
            label.TextChanged += (_, _) => LinesChanged();
            label.FontChanged += (_, _) => LinesChanged();
            label.VisibleChanged += (_, _) => LinesChanged();
        }

        ApplyColors();
    }

    /// <summary>The colors from the look in use - again if the look changed since they were set.</summary>
    private void ApplyColors()
    {
        var look = AppTheme.Active;
        if (ReferenceEquals(look, _lookUsed))
        {
            return;
        }

        _lookUsed = look;
        BackColor = BannerColors.Back(look);
        _lines[0].Label.ForeColor = BannerColors.Muted(look);
        _lines[1].Label.ForeColor = BannerColors.Text(look);
        _lines[2].Label.ForeColor = BannerColors.Muted(look);
        _lines[3].Label.ForeColor = BannerColors.Muted(look);

        foreach (var (label, _, _) in _lines)
        {
            label.BackColor = BackColor;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        ApplyColors();
        base.OnHandleCreated(e);
    }

    private void LinesChanged()
    {
        // A line wrapping onto another changes the band's height, which only
        // the page above can make room for.
        if (Pieces.FillPageOf(this) is { } page)
        {
            page.LeastHeightMayHaveChanged();
        }

        PerformLayout();
    }

    /// <summary>A button's size here: as wide as its caption in its own face, never shorter than 48px at the text size in use.</summary>
    private static Size SizeOf(Button button)
    {
        var text = TextRenderer.MeasureText(button.Text, button.Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        var least = UiLayout.ButtonSizeFor(button);
        return new Size(
            Math.Max(least.Width, text.Width + UiLayout.AtTextSize(36)),
            Math.Max(Math.Max(least.Height, text.Height + UiLayout.AtTextSize(16)), UiLayout.AtTextSize(48)));
    }

    /// <summary>How a line's text sits at a width: wrapped at words, as tall as it needs, never less than its kept lines.</summary>
    private static int HeightOf(Label label, int lines, int width)
    {
        var line = Pieces.LineHeight(label.Font);
        var kept = lines * line;

        // By its text, not Visible, which reads false while the band is off
        // screen: a line with nothing to say is the one hidden.
        if (label.Text.Length == 0 && lines == 0)
        {
            return 0;
        }

        var text = label.Text.Length > 0
            ? TextRenderer.MeasureText(label.Text, label.Font, new Size(Math.Max(1, width), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding).Height
            : 0;

        return Math.Max(kept, text);
    }

    /// <summary>Where everything goes at a width, and how tall that makes the band.</summary>
    private (int Height, List<(Control Part, Rectangle Bounds)> Places) Arrange(int width)
    {
        var places = new List<(Control, Rectangle)>();
        var inside = Math.Max(1, width - Padding.Horizontal);
        var gap = UiLayout.RowGap;
        var column = UiLayout.SectionGap;

        var talkSizes = _talk.Select(SizeOf).ToArray();
        var handSizes = _hands.Select(SizeOf).ToArray();
        var talkWidth = Math.Max(UiLayout.AtTextSize(140), talkSizes.Max(s => s.Width));
        var handWidth = Math.Max(UiLayout.AtTextSize(170), handSizes.Max(s => s.Width));
        var talkHeight = talkSizes.Sum(s => s.Height) + gap;
        var handHeight = handSizes.Sum(s => s.Height) + gap;
        var buttonsWidth = talkWidth + column + 1 + column + handWidth;
        var buttonsHeight = Math.Max(talkHeight, handHeight);

        // Beside the text while it keeps a readable width; under it on a
        // narrow window.
        var beside = inside - buttonsWidth - column >= UiLayout.AtTextSize(LeastTextWidth);
        var textWidth = beside ? inside - buttonsWidth - column : inside;

        var y = Padding.Top;
        foreach (var (label, lines, gapBelow) in _lines)
        {
            var height = HeightOf(label, lines, textWidth);
            if (height == 0)
            {
                continue;
            }

            places.Add((label, new Rectangle(Padding.Left, y, textWidth, height)));
            y += height + gapBelow;
        }

        if (NightShown)
        {
            var size = UiLayout.ButtonSizeFor(_nightButton);
            y += gap;
            places.Add((_nightButton, new Rectangle(Padding.Left, y, Math.Min(textWidth, size.Width), size.Height)));
            y += size.Height;
        }

        var textBottom = y;
        int buttonsTop;
        int buttonsLeft;

        if (beside)
        {
            var textHeight = textBottom - Padding.Top;
            buttonsTop = Padding.Top + Math.Max(0, (textHeight - buttonsHeight) / 2);
            buttonsLeft = Padding.Left + textWidth + column;
        }
        else
        {
            buttonsTop = textBottom + gap;
            buttonsLeft = Padding.Left;
        }

        Stack(_talk, talkSizes, buttonsLeft, buttonsTop + (buttonsHeight - talkHeight) / 2, talkWidth);
        Divider = new Rectangle(buttonsLeft + talkWidth + column, buttonsTop, 1, buttonsHeight);
        Stack(_hands, handSizes, buttonsLeft + talkWidth + column + 1 + column, buttonsTop + (buttonsHeight - handHeight) / 2, handWidth);

        var bottom = Math.Max(textBottom, buttonsTop + buttonsHeight);
        return (bottom + Padding.Bottom, places);

        void Stack(Button[] buttons, Size[] sizes, int left, int top, int stackWidth)
        {
            for (var i = 0; i < buttons.Length; i++)
            {
                places.Add((buttons[i], new Rectangle(left, top, stackWidth, sizes[i].Height)));
                top += sizes[i].Height + gap;
            }
        }
    }

    /// <summary>The line between Say It and Not Now and the hands, as last placed.</summary>
    private Rectangle Divider { get; set; }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var width = proposedSize.Width is > 0 and < int.MaxValue / 4 ? proposedSize.Width : Math.Max(Width, UiLayout.AtTextSize(900));
        return new Size(width, Arrange(width).Height);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        // Setting Padding in the constructor lays out before the parts are in.
        if (_lines.Count < 4)
        {
            return;
        }

        ApplyColors();
        var (_, places) = Arrange(Width);

        foreach (var (part, bounds) in places)
        {
            if (part.Bounds != bounds)
            {
                part.Bounds = bounds;
            }
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var behind = new SolidBrush(Parent?.BackColor ?? AppTheme.Background))
        {
            g.FillRectangle(behind, ClientRectangle);
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Rounded(new RectangleF(0, 0, Width - 1, Height - 1), UiLayout.AtTextSize(Corner)))
        using (var band = new SolidBrush(BackColor))
        {
            g.FillPath(band, path);
        }

        if (Divider.Height > 0)
        {
            using var line = new SolidBrush(Color.FromArgb(70, BannerColors.Text(AppTheme.Active)));
            g.FillRectangle(line, Divider);
        }
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
