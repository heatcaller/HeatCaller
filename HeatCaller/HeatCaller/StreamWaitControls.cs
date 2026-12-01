using System.Drawing.Drawing2D;

namespace HeatCaller;

/// <summary>Colours of whose turn it is (plans/stream-wait-motion-plan.md rule 2).</summary>
internal static class StreamWaitColours
{
    /// <summary>
    /// WHY (30 Nov 2026, the plan's look-back L2): not Primary for working.
    /// In Midnight and Daylight Primary is orange, beside Warning's amber,
    /// so "working" read as "needs you". Accent for working, the muted text
    /// colour for waiting, Warning only for the person's turn. The words and
    /// the motion's shape say it too, for a club's own look.
    /// </summary>
    public static Color For(StreamWaitLook.Turn turn) => turn switch
    {
        StreamWaitLook.Turn.Working => AppTheme.Accent,
        StreamWaitLook.Turn.Waiting => AppTheme.TextMuted,
        StreamWaitLook.Turn.Person => AppTheme.Warning,
        StreamWaitLook.Turn.Stopped => AppTheme.Danger,
        _ => AppTheme.Border,
    };
}

/// <summary>
/// THE PATIENCE LINE (option E in plans/stream-wait-motion-plan.md): a thin
/// line under the Stream page's header. While HeatCaller works a soft glow
/// travels along it; while it waits on OBS or YouTube the glow sits at the
/// right end and breathes; on the person's turn or a stop it is one still
/// colour. Seen from anywhere on the page as "still going".
/// </summary>
internal sealed class StreamWaitLine : Control
{
    private StreamWaitLook.Turn _turn;
    private double _glow;

    public StreamWaitLine()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Tag = AppTheme.KeepBackColor;
        Margin = Padding.Empty;
        Height = LineHeight;
        AccessibleRole = AccessibleRole.Indicator;
        AccessibleName = "Stream page activity";
    }

    private static int LineHeight => Math.Max(3, UiLayout.AtTextSize(4));

    public override Size GetPreferredSize(Size proposedSize) => new(Math.Max(10, proposedSize.Width), LineHeight);

    /// <summary>What the line shows now (only repainted when it changed).</summary>
    public void Show(StreamWaitLook.Turn turn, double glow)
    {
        if (turn == _turn && Math.Abs(glow - _glow) < 0.002)
        {
            return;
        }

        _turn = turn;
        _glow = glow;
        Invalidate();
    }

    internal StreamWaitLook.Turn Turn => _turn;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var r = ClientRectangle;

        using (var back = new SolidBrush(AppTheme.Border))
        {
            g.FillRectangle(back, r);
        }

        if (_turn == StreamWaitLook.Turn.None || r.Width <= 0)
        {
            return;
        }

        var colour = StreamWaitColours.For(_turn);

        switch (_turn)
        {
            case StreamWaitLook.Turn.Working when _glow < 1:
            {
                // A glow a fifth of the width, travelling edge to edge.
                var width = Math.Max(24, r.Width / 5);
                var x = (int)(-width + (r.Width + width) * _glow);
                var band = new Rectangle(x, 0, width, r.Height);
                using var brush = new LinearGradientBrush(new Rectangle(x - 1, 0, width + 2, r.Height), Color.Transparent, Color.Transparent, LinearGradientMode.Horizontal)
                {
                    InterpolationColors = new ColorBlend
                    {
                        Colors = [Color.FromArgb(0, colour), colour, Color.FromArgb(0, colour)],
                        Positions = [0f, 0.5f, 1f],
                    },
                };
                g.FillRectangle(brush, band);
                break;
            }

            case StreamWaitLook.Turn.Waiting when _glow < 1:
            {
                // It sits at the right end and breathes.
                var width = Math.Max(24, r.Width / 4);
                var band = new Rectangle(r.Width - width, 0, width, r.Height);
                var alpha = (int)(90 + 165 * Math.Clamp(_glow, 0, 1));
                using var brush = new LinearGradientBrush(new Rectangle(band.X - 1, 0, band.Width + 2, r.Height), Color.FromArgb(0, colour), Color.FromArgb(alpha, colour), LinearGradientMode.Horizontal);
                g.FillRectangle(brush, band);
                break;
            }

            default:
            {
                // Still: the person's turn, a stop, or animations off.
                using var brush = new SolidBrush(_turn is StreamWaitLook.Turn.Working or StreamWaitLook.Turn.Waiting ? Color.FromArgb(150, colour) : colour);
                g.FillRectangle(brush, r);
                break;
            }
        }
    }
}

/// <summary>
/// The main button while its work goes on (option C): it fills from the left
/// as the work gets done and says the step and, once this laptop has timed
/// it, about how long is left. Drawn by HeatCaller, because WinForms greys a
/// disabled button's whole face. It can't be pressed: the work is held
/// (StreamPageLayout.MainHeld), and Stop and Be right back stay beside it.
/// </summary>
internal sealed class StreamGoingButton : Control
{
    private double _fill;
    private string _caption = string.Empty;

    public StreamGoingButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Tag = AppTheme.KeepBackColor;
        TabStop = false;
        AccessibleRole = AccessibleRole.ProgressBar;
        Visible = false;
    }

    /// <summary>The widest caption it is sized for, so the button doesn't change width as the words change.</summary>
    private const string Widest = "About 99 s · Plays on phones";

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Widest, Font);
        return new Size(Math.Max(MinimumSize.Width, text.Width + 28), Math.Max(MinimumSize.Height, text.Height + 14));
    }

    public string Caption => _caption;

    public double Fill => _fill;

    public void Show(double fill, string caption)
    {
        if (Math.Abs(fill - _fill) < 0.002 && caption == _caption)
        {
            return;
        }

        // A screen reader hears the step change, not each frame (rule 9, phase 5).
        var said = caption != _caption;
        _fill = Math.Clamp(fill, 0, 1);
        _caption = caption;

        if (said)
        {
            AccessibleName = caption;
            AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
        }

        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var r = ClientRectangle;

        using (var behind = new SolidBrush(Parent?.BackColor ?? AppTheme.Background))
        {
            g.FillRectangle(behind, r);
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = Rounded(new Rectangle(0, 0, r.Width - 1, r.Height - 1), 4);

        using (var face = new SolidBrush(AppTheme.PrimaryTint))
        {
            g.FillPath(face, shape);
        }

        var filled = (int)(r.Width * _fill);

        // WHY (30 Nov 2026, the build's first picture): TextRenderer ignores a
        // Graphics clip, so the filled part's white words were drawn across
        // the whole button and couldn't be read on the pale part. The words
        // are drawn with GDI+ now, which keeps to the clip.
        using var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var area = new RectangleF(6, 0, r.Width - 12, r.Height);

        using (var dark = new SolidBrush(AppTheme.TextDark))
        {
            g.DrawString(_caption, Font, dark, area, centred);
        }

        if (filled > 0)
        {
            var state = g.Save();
            g.SetClip(new Rectangle(0, 0, filled, r.Height));
            using (var fill = new SolidBrush(AppTheme.Primary))
            {
                g.FillPath(fill, shape);
            }

            using (var light = new SolidBrush(AppTheme.OnPrimary))
            {
                g.DrawString(_caption, Font, light, area, centred);
            }

            g.Restore(state);
        }

        using var edge = new Pen(AppTheme.Primary, 1f);
        g.DrawPath(edge, shape);
    }

    private static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
