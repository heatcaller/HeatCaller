namespace HeatCaller;

/// <summary>
/// Co-announcer Settings: the mic, the earpiece, hearing what the announcer
/// says, and asking and the room, in four groups with captions, opened from
/// the gear or a status chip on the Announcer screen (plans/
/// announcer-layout-plan.md, section 4).
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher: "this is a lot of real estate for settings that
/// can be put on another menu", then "build 2 with customizable column"):
/// these rows were on the co-announcer card, two thirds of the screen above
/// the running order. The groups are the Announcer screen's own (with their
/// fields, hooks and saves); this window only holds them. Closing it hides
/// it, so it never takes those fields down with it.
/// </remarks>
internal sealed class CoAnnouncerSettingsForm : Form
{
    /// <summary>The window's width inside its frame, at the normal text size.</summary>
    private const int WindowWidth = 620;

    private readonly PageStack _body;

    public CoAnnouncerSettingsForm(IReadOnlyList<Section> groups)
    {
        using var hold = LayoutFreeze.HoldWhileBuilding();

        Text = AnnouncerControl.SettingsWindowTitle;
        Font = AppTheme.BodyFont;
        BackColor = AppTheme.Background;

        var page = new FillPage();
        _body = DialogFit.Body(page, gapBelow: UiLayout.RowGap);

        for (var i = 0; i < groups.Count; i++)
        {
            _body.Add(groups[i], gapBelow: i == groups.Count - 1 ? 0 : UiLayout.RowGap);
        }

        var done = new Button { Text = "Done" };
        done.Click += (_, _) => Hide();
        page.Add(new ButtonBar(alignRight: true).With(done), gapBelow: 0);

        Controls.Add(page);

        AcceptButton = done;
        CancelButton = done;

        AppTheme.ApplyRecursively(this);
        AppTheme.StyleButton(done, AppTheme.ButtonKind.Primary);

        hold.Dispose();
        DialogFit.Keep(this, page, width: WindowWidth, body: _body);
    }

    /// <summary>Brings a group into view: the one a chip opened the window at.</summary>
    internal void ScrollTo(Control group)
    {
        if (ReferenceEquals(group.Parent, _body) && group.Visible)
        {
            _body.ScrollControlIntoView(group);
            group.SelectNextControl(group, forward: true, tabStopOnly: true, nested: true, wrap: false);
        }
    }

    /// <summary>
    /// The X and Esc hide the window rather than close it: the rows in it
    /// are the Announcer screen's, which must outlive it. A real shutdown is
    /// let through.
    /// </summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason is CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnFormClosing(e);
    }
}
