namespace HeatCaller;

/// <summary>
/// The Announcer window's reminder of tonight's names nobody has checked
/// by ear yet: "4 names not checked yet. Check them now."
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "do step 2"; co-announcer plan section 10):
/// before the first heat, whoever is on the mic should know which of
/// tonight's names nobody has listened to, and fix them from here. The
/// co-announcer won't say those names to the room.
/// </remarks>
public sealed partial class AnnouncerControl
{
    /// <summary>How the app hears a name. Null leaves the reminder off.</summary>
    internal NameEar? Ear { get; init; }

    /// <summary>Tonight's drivers, as their profiles - the check-in sheet. Null leaves the reminder off.</summary>
    internal Func<IReadOnlyList<DriverProfile?>>? DriversTonight { get; init; }

    /// <summary>Opens Check Names... on tonight's drivers, owned by this window.</summary>
    internal Action<IWin32Window>? CheckNames { get; init; }

    /// <summary>The reminder, hidden while every name tonight is checked.</summary>
    private readonly LinkLabel _lnkNamesToCheck = new() { AutoSize = true, Visible = false, UseMnemonic = false };

    /// <summary>How often the reminder is worked out: it reads every profile checked in, and the page refreshes twice a second.</summary>
    private static readonly TimeSpan NameReminderEvery = TimeSpan.FromSeconds(3);

    private DateTime _nameReminderAtUtc = DateTime.MinValue;

    /// <summary>The reminder's own setup, from BuildLayout.</summary>
    private void BuildNameReminder()
    {
        _lnkNamesToCheck.LinkColor = AppTheme.Accent;
        _lnkNamesToCheck.ActiveLinkColor = AppTheme.Accent;
        _textSize.Wear(_lnkNamesToCheck, () => AppTheme.BodyFont);
        _lnkNamesToCheck.LinkClicked += (_, _) =>
        {
            if (CheckNames is { } open)
            {
                open(FindForm() ?? (IWin32Window)this);
                RefreshNameReminder(force: true);
            }
        };
    }

    /// <summary>
    /// Shows how many of tonight's names have not been heard right, or hides
    /// the line when none. At most every few seconds unless forced.
    /// </summary>
    internal void RefreshNameReminder(bool force = false)
    {
        var now = DateTime.UtcNow;

        if (!force && now - _nameReminderAtUtc < NameReminderEvery)
        {
            return;
        }

        _nameReminderAtUtc = now;

        var text = Ear is { } ear && DriversTonight is { } tonight
            ? NameChecks.Reminder(NameChecks.NotHeardRight(tonight(), ear).Count)
            : string.Empty;

        if (!string.Equals(_lnkNamesToCheck.Text, text, StringComparison.Ordinal))
        {
            _lnkNamesToCheck.Text = text;
        }

        var show = text.Length > 0 && CheckNames is not null;

        if (_lnkNamesToCheck.Visible != show)
        {
            _lnkNamesToCheck.Visible = show;
        }
    }

    /// <summary>What the reminder says now - for the tests.</summary>
    internal string NameReminderText => _lnkNamesToCheck.Visible ? _lnkNamesToCheck.Text : string.Empty;
}
