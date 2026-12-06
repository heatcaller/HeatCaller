namespace HeatCaller;

/// <summary>Where Co-announcer Settings opens: one of its four groups.</summary>
internal enum CoAnnouncerPart
{
    Mic,
    Earpiece,
    Hearing,
    Asking,
}

/// <summary>
/// Co-announcer Settings (plans/announcer-layout-plan.md, section 4): the
/// mic, earpiece, hearing and asking rows in a window of their own, opened
/// from the gear in the ask bar or from a status chip, and the chips
/// themselves.
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher: "this is a lot of real estate for settings that
/// can be put on another menu", then "build 2 with customizable column"):
/// the rows took about two thirds of a 1080p screen before the running order
/// started, and most are set once per PC. The rows are the same fields as
/// before, with the same hooks and saves; only where they are placed
/// changed. They are built into the four groups here at the card's first
/// refresh, whether or not the window is ever opened, so their hooks are
/// made either way (the 3 Dec 2026 lookback found rows that were never
/// built). The window itself is made on first open, owned by the Announcer
/// window, and hidden rather than closed.
/// </remarks>
public sealed partial class AnnouncerControl
{
    public const string SettingsWindowTitle = "Co-announcer Settings";

    private readonly Section _setMic = new("Your mic");
    private readonly Section _setEar = new("Your earpiece");
    private readonly Section _setHearing = new("Hearing what you say");
    private readonly Section _setAsking = new("Asking and the room");

    // The room switch's twin in the settings window: the same setting as the
    // one in the ask bar, the two kept in step.
    private readonly CheckBox _chkBoothRoomSetting = new() { Text = "HeatCaller talks to the room", AutoSize = true };

    private readonly StatusChip _chipMic = new("Mic");
    private readonly StatusChip _chipEar = new("Earpiece");
    private readonly StatusChip _chipHearing = new("Hearing");
    private readonly Button _btnSettings = new() { Text = "Settings", AccessibleName = SettingsWindowTitle };
    private readonly ToolTip _settingsTip = new();

    private CoAnnouncerSettingsForm? _settingsForm;

    /// <summary>Ticks the room switch in the settings window - for tests.</summary>
    internal void TickRoomSwitchInSettings(bool on) => _chkBoothRoomSetting.Checked = on;

    /// <summary>The window, once it has been opened - for tests.</summary>
    internal CoAnnouncerSettingsForm? SettingsWindow => _settingsForm;

    /// <summary>The four groups, in the window's order - for the window and the tests.</summary>
    internal IReadOnlyList<Section> SettingsGroups => new[] { _setMic, _setEar, _setHearing, _setAsking };

    /// <summary>The chips as they show now - for tests.</summary>
    internal (ChipStatus Mic, ChipStatus Earpiece, ChipStatus Hearing) ChipsNow => (_chipMic.Status, _chipEar.Status, _chipHearing.Status);

    /// <summary>Whether a chip is in the ask bar: only for a part this PC has.</summary>
    internal (bool Mic, bool Earpiece, bool Hearing) ChipsShown => (_chipMicShown, _chipEarShown, _chipHearingShown);

    // Kept, not read back: Visible reads false off screen.
    private bool _chipMicShown;
    private bool _chipEarShown;
    private bool _chipHearingShown;

    /// <summary>The chips, the room switch's twin and the gear: their setup, from BuildBoothRowsOnce.</summary>
    private void BuildSettingsParts(bool micRow, bool earRow, bool hearingRow)
    {
        foreach (var chip in new[] { _chipMic, _chipEar, _chipHearing })
        {
            _textSize.Wear(chip, () => AppTheme.SmallFont);
        }

        _chipMic.Click += (_, _) => OpenCoAnnouncerSettings(CoAnnouncerPart.Mic);
        _chipEar.Click += (_, _) => OpenCoAnnouncerSettings(CoAnnouncerPart.Earpiece);
        _chipHearing.Click += (_, _) => OpenCoAnnouncerSettings(CoAnnouncerPart.Hearing);

        // A chip only for what this PC has; the group without rows isn't shown either.
        _chipMicShown = micRow;
        _chipEarShown = earRow;
        _chipHearingShown = hearingRow;
        _chipMic.Visible = micRow;
        _chipEar.Visible = earRow;
        _chipHearing.Visible = hearingRow;
        _setMic.Visible = micRow;
        _setEar.Visible = earRow;
        _setHearing.Visible = hearingRow;

        _textSize.Wear(_chkBoothRoomSetting, () => AppTheme.BodyFont);
        _chkBoothRoomSetting.Checked = _chkBoothRoom.Checked;
        _chkBoothRoomSetting.CheckedChanged += (_, _) => _chkBoothRoom.Checked = _chkBoothRoomSetting.Checked;
        _chkBoothRoom.CheckedChanged += (_, _) => _chkBoothRoomSetting.Checked = _chkBoothRoom.Checked;
        _setAsking.Add(_chkBoothRoomSetting, gapBelow: 0);

        _textSize.Wear(_btnSettings, () => AppTheme.BodyFont);
        _settingsTip.SetToolTip(_btnSettings, SettingsWindowTitle);
        // A menu (6 Dec 2026, plans/announcer-layout-plan.md, section 3):
        // Co-announcer Settings, and the way back for hidden cards.
        _btnSettings.Click += (_, _) => ShowGearMenu();

        foreach (var group in SettingsGroups)
        {
            _textSize.Wear(group, () => AppTheme.BodyFont);
        }

        // Nobody else disposes the groups while the window was never opened,
        // nor the window once it was: it is owned by the Announcer window,
        // which hides rather than closes, and outlives nothing here.
        Disposed += (_, _) =>
        {
            _settingsTip.Dispose();

            if (_settingsForm is { IsDisposed: false } form)
            {
                form.Dispose();
            }

            foreach (var group in SettingsGroups.Where(g => !g.IsDisposed && g.Parent is null))
            {
                group.Dispose();
            }
        };

        RefreshChips();
    }

    /// <summary>The chips again, from the rows' own lines.</summary>
    private void RefreshChips()
    {
        _chipMic.Show(MicStatusNow);
        _chipEar.Show(EarStatusNow);
        _chipHearing.Show(HearingStatusNow);
    }

    /// <summary>
    /// Opens Co-announcer Settings at a group: the gear opens it at the top,
    /// a chip at its own part. Made on first open, then shown again.
    /// </summary>
    internal void OpenCoAnnouncerSettings(CoAnnouncerPart part)
    {
        var form = MakeSettingsWindow();

        if (!form.Visible)
        {
            var owner = FindForm();
            if (owner is not null && !ReferenceEquals(form.Owner, owner) && !ReferenceEquals(form, owner))
            {
                form.Owner = owner;
            }

            form.Show();
        }

        form.ScrollTo(SettingsGroups[(int)part]);
        form.Activate();
    }

    /// <summary>The window, made from the groups the first time it is asked for; not shown.</summary>
    private CoAnnouncerSettingsForm MakeSettingsWindow()
    {
        BuildBoothRowsOnce();

        if (_settingsForm is null || _settingsForm.IsDisposed)
        {
            _settingsForm = new CoAnnouncerSettingsForm(SettingsGroups);
        }

        return _settingsForm;
    }

    /// <summary>The window, made but not shown - for the window catalog's layout checks.</summary>
    internal CoAnnouncerSettingsForm MakeSettingsWindowForTests() => MakeSettingsWindow();
}
