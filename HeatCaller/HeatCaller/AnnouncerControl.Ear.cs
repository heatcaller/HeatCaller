namespace HeatCaller;

/// <summary>
/// The earpiece on the Announcer window's co-announcer card: which output
/// nudges are said in, why it can't be used if it can't, and a warning when
/// it shares a Bluetooth headset with the mic (co-announcer plan, phase 2
/// step 4).
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): the card is only read when the announcer
/// looks down; the ear reaches them mid-sentence. Off until an earpiece is
/// picked, and only nudges go there - the brief and the after-the-flag card
/// stay on the card.
/// </remarks>
public sealed partial class AnnouncerControl
{
    /// <summary>The earpiece nudges are said in. Null leaves the ear row off.</summary>
    internal BoothEar? Earpiece { get; init; }

    private readonly ComboBox _cmbEar = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _lblEarMark = new() { AutoSize = true, UseMnemonic = false };
    private (Font Font, int Count, int Width)? _earWidth;
    private bool _fillingEar;
    private string _earMarkShown = string.Empty;
    private HumanRole _earRole = HumanRole.Silent;

    /// <summary>The ear row, from BuildBoothCard. Null when there is no ear to show.</summary>
    private Control? BuildEarRow(Section card)
    {
        if (Earpiece is not { } ear)
        {
            return null;
        }

        var lblEar = new Label { Text = "Earpiece:", AutoSize = true };
        _textSize.Wear(lblEar, () => AppTheme.BodyFont);
        _textSize.Wear(_cmbEar, () => AppTheme.BodyFont);
        _textSize.Wear(_lblEarMark, () => AppTheme.BodyFont);
        _lblEarMark.ForeColor = AppTheme.TextMuted;

        ear.EarId = _settings?.CoAnnouncerEarId ?? string.Empty;
        FillEarPicker();
        _cmbEar.DropDown += (_, _) => FillEarPicker();
        _cmbEar.SelectedIndexChanged += (_, _) => SaveEar();
        ear.ProblemChanged += () => RunOnUiThread(RefreshEarMark);

        // A breath is the moment to slip a nudge in (TalkTurns.BreathPause).
        if (Mic is { } mic)
        {
            mic.TurnChanged += change =>
            {
                if (change == TalkChange.BreathPause)
                {
                    RunOnUiThread(() => ear.TryNow(_earRole, humanTalking: true, atABreath: true));
                }
            };
        }

        var row = new FieldRow();
        row.Add(lblEar, _cmbEar, () => Math.Max(UiLayout.AtTextSize(160), Pieces.PickerWidth(_cmbEar, ref _earWidth)));
        card.Add(row, gapBelow: 0);
        card.Add(_lblEarMark);
        ear.CheckDevice();
        RefreshEarMark();
        return row;
    }

    /// <summary>
    /// From RefreshBooth: hands the ear the nudge the card shows, and says it
    /// now if the human is quiet. Only nudges go to the ear.
    /// </summary>
    private void FeedEar(HumanRole role, Nudge? nudge)
    {
        if (Earpiece is not { } ear)
        {
            return;
        }

        _earRole = role;
        ear.Offer(EarRules.MayOffer(role, _hands.Quiet, _hands.TakenOver) ? nudge : null);
        ear.TryNow(role, _announcer.HumanTalking, atABreath: false);
    }

    /// <summary>The outputs plugged in now, and the one picked even when it isn't.</summary>
    private void FillEarPicker()
    {
        _fillingEar = true;
        try
        {
            var pickedId = _settings?.CoAnnouncerEarId ?? string.Empty;
            var outputs = SoundDevices.Outputs().ToList();
            if (pickedId.Length > 0 && !outputs.Any(o => string.Equals(o.Id, pickedId, StringComparison.OrdinalIgnoreCase)))
            {
                outputs.Add(new SoundDevice(pickedId, "The picked earpiece (not plugged in)"));
            }

            _cmbEar.Items.Clear();
            _cmbEar.Items.Add(new EarChoice(string.Empty, EarRules.NoEar));
            foreach (var o in outputs)
            {
                _cmbEar.Items.Add(new EarChoice(o.Id, o.Name));
            }

            _cmbEar.SelectedIndex = Math.Max(0, _cmbEar.Items.Cast<EarChoice>().ToList().FindIndex(c => string.Equals(c.Id, pickedId, StringComparison.OrdinalIgnoreCase)));
            _earWidth = null;
        }
        finally
        {
            _fillingEar = false;
        }
    }

    private void SaveEar()
    {
        if (_fillingEar || _settings is not { } settings || Earpiece is not { } ear)
        {
            return;
        }

        var id = (_cmbEar.SelectedItem as EarChoice)?.Id ?? string.Empty;
        if (settings.CoAnnouncerEarId != id)
        {
            settings.CoAnnouncerEarId = id;
            settings.Save();
        }

        ear.EarId = id;
        ear.CheckDevice();
        RefreshEarMark();
    }

    /// <summary>What the ear row says now: why the ear can't be used, the Bluetooth warning, or nothing.</summary>
    internal string EarMarkNow => EarStatusNow.Line;

    /// <summary>
    /// The ear row's line and the earpiece chip's dot together (6 Dec 2026,
    /// plans/announcer-layout-plan.md, section 4): none picked is off, a
    /// problem or the Bluetooth warning is something to check.
    /// </summary>
    internal ChipStatus EarStatusNow
    {
        get
        {
            if (Earpiece is not { } ear || string.IsNullOrWhiteSpace(ear.EarId))
            {
                return new(string.Empty, ChipLevel.Off);
            }

            if (ear.Problem is { } problem)
            {
                return new(problem, ChipLevel.Check);
            }

            var micId = _settings?.CoAnnouncerMicId ?? string.Empty;
            string? micName = micId.Length == 0 ? null : SoundDevices.Mics().FirstOrDefault(m => string.Equals(m.Id, micId, StringComparison.OrdinalIgnoreCase))?.Name;
            string? earName = SoundDevices.Outputs().FirstOrDefault(o => string.Equals(o.Id, ear.EarId, StringComparison.OrdinalIgnoreCase))?.Name;
            return EarRules.SameBluetoothHeadset(micName, earName)
                ? new(EarRules.BluetoothWarning, ChipLevel.Check)
                : new("Nudges go to the earpiece.", ChipLevel.Fine);
        }
    }

    private void RefreshEarMark()
    {
        var status = EarStatusNow;
        if (status.Line != _earMarkShown)
        {
            _earMarkShown = status.Line;
            _lblEarMark.Text = status.Line;
        }

        _chipEar.Show(status);
    }

    /// <summary>An output in the ear picker.</summary>
    private sealed record EarChoice(string Id, string Name)
    {
        public override string ToString() => Name;
    }
}
