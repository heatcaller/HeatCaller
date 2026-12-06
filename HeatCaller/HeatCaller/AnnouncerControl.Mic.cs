namespace HeatCaller;

/// <summary>
/// The mic on the Announcer window's co-announcer card: which mic, where it
/// comes in, whether it can hear the speakers, and a mark that says what
/// HeatCaller hears now (plans/co-announcer-plan.md, phase 2 step 2).
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): whoever is on the mic has to see that
/// HeatCaller can hear them before they trust it to keep off them. Off until
/// a mic and a mode are picked; the mic itself lives in MainForm
/// (StartBoothMic) so it keeps listening with this window closed.
/// </remarks>
public sealed partial class AnnouncerControl
{
    /// <summary>The announcer's mic. Null leaves the mic row off.</summary>
    internal BoothMic? Mic { get; init; }

    private readonly ComboBox _cmbMic = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _cmbMicMode = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox _chkMicCantHear = new() { Text = "This mic can't hear the speakers", AutoSize = true };
    private readonly Label _lblMicMark = new() { AutoSize = true, UseMnemonic = false };
    private (Font Font, int Count, int Width)? _micWidth;
    private (Font Font, int Count, int Width)? _micModeWidth;
    private bool _fillingMic;
    private string _micMarkShown = string.Empty;
    private bool? _micSpeakersShown;

    /// <summary>The mic row, from BuildBoothCard. Null when there is no mic to show.</summary>
    private Control? BuildMicRow(Section card)
    {
        if (Mic is not { } mic)
        {
            return null;
        }

        var lblMic = new Label { Text = "Mic:", AutoSize = true };
        var lblMode = new Label { Text = "Comes in from:", AutoSize = true };
        _textSize.Wear(lblMic, () => AppTheme.BodyFont);
        _textSize.Wear(lblMode, () => AppTheme.BodyFont);
        _textSize.Wear(_cmbMic, () => AppTheme.BodyFont);
        _textSize.Wear(_cmbMicMode, () => AppTheme.BodyFont);
        _textSize.Wear(_chkMicCantHear, () => AppTheme.BodyFont);
        _textSize.Wear(_lblMicMark, () => AppTheme.BodyFont);
        _lblMicMark.ForeColor = AppTheme.TextMuted;

        FillMicPickers();
        _cmbMic.DropDown += (_, _) => FillMicPickers();
        _cmbMic.SelectedIndexChanged += (_, _) => SaveMic();
        _cmbMicMode.SelectedIndexChanged += (_, _) => SaveMic();
        _chkMicCantHear.Checked = _settings?.CoAnnouncerMicCantHearSpeakers == true;
        _chkMicCantHear.CheckedChanged += (_, _) =>
        {
            if (_settings is { } settings && settings.CoAnnouncerMicCantHearSpeakers != _chkMicCantHear.Checked)
            {
                settings.CoAnnouncerMicCantHearSpeakers = _chkMicCantHear.Checked;
                settings.Save();
            }
        };

        mic.StateChanged += () => RunOnUiThread(RefreshMicMark);
        mic.TurnChanged += _ => RunOnUiThread(RefreshMicMark);

        // Turn-taking (phase 2 step 3): when the human last stopped, for the
        // room lines, and whether HeatCaller has a line waiting on them.
        _announcer.HumanTalkingChanged += talking =>
            Interlocked.Exchange(ref _humanQuietSinceTicks, talking ? -1 : DateTime.UtcNow.Ticks);
        _announcer.WaitingOnHumanChanged += waiting => RunOnUiThread(() =>
        {
            WaitingOnYou = waiting;
            RefreshMicMark();
        });

        var row = new FieldRow();
        row.Add(lblMic, _cmbMic, () => Math.Max(UiLayout.AtTextSize(160), Pieces.PickerWidth(_cmbMic, ref _micWidth)));
        row.Add(lblMode, _cmbMicMode, () => Pieces.PickerWidth(_cmbMicMode, ref _micModeWidth));
        card.Add(row, gapBelow: 0);
        card.Add(_chkMicCantHear, gapBelow: 0);
        card.Add(_lblMicMark);
        RefreshMicMark();
        return row;
    }

    /// <summary>The mics plugged in now, and the one picked even when it isn't.</summary>
    private void FillMicPickers()
    {
        _fillingMic = true;
        try
        {
            var pickedId = _settings?.CoAnnouncerMicId ?? string.Empty;
            var mics = SoundDevices.Mics().ToList();
            if (pickedId.Length > 0 && !mics.Any(m => string.Equals(m.Id, pickedId, StringComparison.OrdinalIgnoreCase)))
            {
                // Kept in the list, so an unplugged mic still shows as the one picked.
                mics.Add(new SoundDevice(pickedId, "The picked mic (not plugged in)"));
            }

            _cmbMic.Items.Clear();
            _cmbMic.Items.Add(new MicChoice(string.Empty, MicWords.NoMic));
            foreach (var m in mics)
            {
                _cmbMic.Items.Add(new MicChoice(m.Id, m.Name));
            }

            _cmbMic.SelectedIndex = Math.Max(0, _cmbMic.Items.Cast<MicChoice>().ToList().FindIndex(c => string.Equals(c.Id, pickedId, StringComparison.OrdinalIgnoreCase)));
            _micWidth = null;

            if (_cmbMicMode.Items.Count == 0)
            {
                foreach (var mode in MicWords.Modes)
                {
                    _cmbMicMode.Items.Add(new MicModeChoice(mode));
                }
            }

            var pickedMode = _settings?.CoAnnouncerMicMode ?? MicMode.Off;
            _cmbMicMode.SelectedIndex = Math.Max(0, MicWords.Modes.ToList().IndexOf(pickedMode));
        }
        finally
        {
            _fillingMic = false;
        }
    }

    private void SaveMic()
    {
        if (_fillingMic || _settings is not { } settings || Mic is not { } mic)
        {
            return;
        }

        var id = (_cmbMic.SelectedItem as MicChoice)?.Id ?? string.Empty;
        var mode = (_cmbMicMode.SelectedItem as MicModeChoice)?.Mode ?? MicMode.Off;
        if (settings.CoAnnouncerMicId != id || settings.CoAnnouncerMicMode != mode)
        {
            settings.CoAnnouncerMicId = id;
            settings.CoAnnouncerMicMode = mode;
            settings.Save();
        }

        mic.Use(mode, id);
        RefreshMicMark();
    }

    /// <summary>What HeatCaller hears from the mic, for the mark under the pickers.</summary>
    internal string MicMarkNow => MicStatusNow.Line;

    /// <summary>The mark and the mic chip's dot together - see MicWords.Status.</summary>
    internal ChipStatus MicStatusNow => Mic is { } mic
        ? MicWords.Status(mic.Mode, mic.DeviceId.Length > 0, mic.Unplugged, mic.Talking, mic.LetGoOf, WaitingOnYou)
        : new(string.Empty, ChipLevel.Off);

    /// <summary>HeatCaller has a line waiting on the human (step 3).</summary>
    private bool WaitingOnYou { get; set; }

    // When the human last stopped talking, as ticks (UTC): 0 before they
    // ever have, -1 while they are. Written by HumanTalkingChanged, off the UI thread.
    private long _humanQuietSinceTicks;

    /// <summary>When the human last stopped talking; null if never (or talking, which MaySpeak checks itself).</summary>
    private DateTime? HumanQuietSinceUtc => Interlocked.Read(ref _humanQuietSinceTicks) is var t && t > 0
        ? new DateTime(t, DateTimeKind.Utc)
        : null;

    private void RefreshMicMark()
    {
        var status = MicStatusNow;
        if (status.Line != _micMarkShown)
        {
            _micMarkShown = status.Line;
            _lblMicMark.Text = status.Line;
        }

        _chipMic.Show(status);

        // The speakers line only means something with a mic picked, and never for the main mix, which always hears them.
        // Kept, not read back: Visible reads false on a window not on screen.
        bool showSpeakers = Mic is { Mode: not MicMode.Off and not MicMode.MainMix };
        if (_micSpeakersShown != showSpeakers)
        {
            _micSpeakersShown = showSpeakers;
            _chkMicCantHear.Visible = showSpeakers;
        }
    }

    /// <summary>A mic in the picker.</summary>
    private sealed record MicChoice(string Id, string Name)
    {
        public override string ToString() => Name;
    }

    /// <summary>A mode in the picker.</summary>
    private sealed record MicModeChoice(MicMode Mode)
    {
        public override string ToString() => MicWords.Mode(Mode);
    }
}
