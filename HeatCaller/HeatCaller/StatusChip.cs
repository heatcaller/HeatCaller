using System.Drawing.Drawing2D;

namespace HeatCaller;

/// <summary>What a status chip's dot says: fine (green), something to check (amber), or off (gray).</summary>
internal enum ChipLevel
{
    Off,
    Fine,
    Check,
}

/// <summary>A row's line in Co-announcer Settings and the chip's dot for it, worked out together.</summary>
internal readonly record struct ChipStatus(string Line, ChipLevel Level);

/// <summary>
/// A small pill in the Announcer screen's ask bar: a dot and a short word
/// ("Mic", "Earpiece", "Hearing"). Clicking it opens Co-announcer Settings
/// at its part. The row's own line is its tooltip, and what a screen
/// reader says.
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher: "build 2 with customizable column"): the mic,
/// earpiece and hearing rows moved off the Announcer screen into a window
/// of their own (plans/announcer-layout-plan.md, section 4). What the
/// announcer still needs mid-race is whether each is working, at a glance,
/// so each leaves a chip behind. Drawn here rather than a styled Button, so
/// the theme pass can't size it like a full button.
/// </remarks>
internal sealed class StatusChip : Control
{
    private readonly ToolTip _tip = new();
    private ChipStatus _status = new(string.Empty, ChipLevel.Off);
    private bool _hover;

    public StatusChip(string word)
    {
        Text = word;
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.PushButton;
        Margin = new Padding(0, 0, UiLayout.ButtonGap, 0);
        Tag = AppTheme.KeepBackColor;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
        Disposed += (_, _) => _tip.Dispose();
    }

    /// <summary>The level and the line it shows now.</summary>
    public ChipStatus Status => _status;

    /// <summary>Shows a new level and line; nothing is redrawn when neither changed.</summary>
    public void Show(ChipStatus status)
    {
        if (status == _status)
        {
            return;
        }

        _status = status;
        var said = status.Line.Length > 0 ? status.Line : "Off.";
        _tip.SetToolTip(this, said);
        AccessibleName = $"{Text}: {said}";
        Invalidate();
    }

    /// <summary>The dot's color for a level, from the look in use.</summary>
    public static Color DotColor(ChipLevel level) => level switch
    {
        ChipLevel.Fine => AppTheme.Success,
        ChipLevel.Check => AppTheme.Warning,
        _ => AppTheme.TextMuted,
    };

    private int Dot => Math.Max(6, Font.Height / 2);

    private int SidePad => Font.Height / 2;

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        return new Size(SidePad + Dot + SidePad / 2 + text.Width + SidePad, Math.Max(UiLayout.AtTextSize(32), text.Height + SidePad));
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        Size = GetPreferredSize(Size.Empty);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Size = GetPreferredSize(Size.Empty);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    /// <summary>Space and Enter press it, as they do a button.</summary>
    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Space or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);

        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            OnClick(EventArgs.Empty);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var behind = new SolidBrush(Parent?.BackColor ?? AppTheme.Background))
        {
            g.FillRectangle(behind, ClientRectangle);
        }

        var pill = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = Pill(pill))
        using (var fill = new SolidBrush(_hover ? AppTheme.SecondaryButtonHover : AppTheme.SecondaryButton))
        {
            g.FillPath(fill, path);

            if (Focused && ShowFocusCues)
            {
                using var ring = new Pen(AppTheme.Primary, 2f);
                g.DrawPath(ring, path);
            }
        }

        var dot = Dot;
        using (var brush = new SolidBrush(DotColor(_status.Level)))
        {
            g.FillEllipse(brush, SidePad, (Height - dot) / 2f, dot, dot);
        }

        var textLeft = SidePad + dot + SidePad / 2;
        TextRenderer.DrawText(g, Text, Font, new Rectangle(textLeft, 0, Width - textLeft, Height), AppTheme.TextDark,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
    }

    private static GraphicsPath Pill(RectangleF r)
    {
        var path = new GraphicsPath();
        var d = Math.Min(r.Height, r.Width);
        path.AddArc(r.Left, r.Top, d, d, 90, 180);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 180);
        path.CloseFigure();
        return path;
    }
}
