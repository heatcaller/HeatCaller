namespace HeatCaller;

/// <summary>
/// Quiet, You Take It / I'm Back and Correction on the Announcer window
/// (plans/co-announcer-plan.md, section 8): the two biggest buttons on the
/// co-announcer card, F13 and F14 for a three-button pad, and Correction on
/// a line HeatCaller said in the feed.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "proceed from step to step"; plan step 6): the
/// rules for each are in BoothHands and BoothCorrections; this file only
/// shows and presses them. F13 to F15 because F1 to F12 are all taken by
/// Race Control and a cheap macro pad or foot switch can send them, which
/// no keyboard does by accident. F15 is kept for Talkback (phase 3).
/// </remarks>
public sealed partial class AnnouncerControl
{
    /// <summary>The pad's Quiet key.</summary>
    internal const Keys QuietKey = Keys.F13;

    /// <summary>The pad's You Take It / I'm Back key.</summary>
    internal const Keys TakeItKey = Keys.F14;

    public const string CorrectionCaption = "Correction";

    // The banner's and the ask bar's captions, named so the iPad's page shows
    // the same words (6 Dec 2026, Asher, iPad Announcer plan step 7).
    public const string SayItCaption = "Say It";
    public const string NotNowCaption = "Not Now";
    public const string RoomCaption = "HeatCaller talks to the room";
    public const string AskCaption = "Ask";
    public const string HoldToAskCaption = "Hold to ask";

    private readonly BoothHands _hands = new();
    private readonly Button _btnQuiet = new() { Text = BoothHands.QuietCaption };
    private readonly Button _btnTakeIt = new() { Text = BoothHands.YouTakeItCaption };
    private readonly Button _btnCorrection = new() { Text = CorrectionCaption, Enabled = false };

    /// <summary>The buttons' setup and the hand-over's hooks, from BuildBoothCard.</summary>
    private void BuildHands()
    {
        _textSize.Wear(_btnQuiet, () => AppTheme.HeadingFont);
        _textSize.Wear(_btnTakeIt, () => AppTheme.HeadingFont);
        _btnQuiet.Click += (_, _) => PressQuiet();
        _btnTakeIt.Click += (_, _) => PressYouTakeIt();

        _announcer.RaceCallsHandedOver = () => _hands.TakenOver;
        _announcer.HandedOverVoice = () => _settings?.CoHostVoice;
    }

    /// <summary>Correction's setup, beside Clear Points. Enabled while the line picked in the feed is one HeatCaller said this race.</summary>
    private Button BuildCorrection()
    {
        _btnCorrection.Click += (_, _) => CorrectPickedLine();
        _lstTalkingPoints.SelectedIndexChanged += (_, _) => RefreshCorrection();
        _lstTalkingPoints.DoubleClick += (_, _) => CorrectPickedLine();
        return _btnCorrection;
    }

    /// <summary>Quiet, or Talk Again. Quiet stops everything being said now.</summary>
    internal void PressQuiet()
    {
        // Not in the countdown: the drivers start on its ticks (lookback, 2 Dec 2026).
        if (_hands.PressQuiet() == HandsCut.Everything && BoothHands.MayCutTheSpeakers(_race.State))
        {
            _announcer.SilenceForTheBooth("Quiet");
        }

        // Quiet stops the earpiece too, and a chat (phase 4).
        if (_hands.Quiet)
        {
            Earpiece?.Stop();
            EndChat(ChatRules.EndedQuietPressed);
        }

        RefreshHands();
    }

    /// <summary>You Take It, or I'm Back. I'm Back stops HeatCaller at the end of the word it is on, and says nothing.</summary>
    internal void PressYouTakeIt()
    {
        if (_hands.PressYouTakeIt() == HandsCut.Everything && BoothHands.MayCutTheSpeakers(_race.State))
        {
            _announcer.SilenceForTheBooth("I'm back", atAWord: true);
        }

        if (_hands.TakenOver)
        {
            // Counted for tonight (plan section 12, 3 Dec 2026, phase 5).
            _booth.Tonight.HandOvers++;
            SaveBoothNight();

            EndChat(ChatRules.EndedYouTakeIt);
        }

        RefreshHands();
    }

    private void RefreshHands()
    {
        if (_btnQuiet.Text != _hands.QuietText)
        {
            _btnQuiet.Text = _hands.QuietText;
        }

        if (_btnTakeIt.Text != _hands.TakeText)
        {
            _btnTakeIt.Text = _hands.TakeText;
        }

        RefreshBooth();
    }

    /// <summary>What the card says above everything while Quiet or handed over, or null.</summary>
    /// <remarks>
    /// WHY (3 Dec 2026, co-announcer plan phase 5, Asher: "it's time to build
    /// the 2.0 plan using the build it skill"): I'm Back now ends HeatCaller at
    /// the end of its word, and the card still promised "straight away".
    /// </remarks>
    internal static string? HandsHeading(bool quiet, bool takenOver) =>
        quiet ? "Quiet: HeatCaller says nothing until Talk Again."
        : takenOver ? "HeatCaller has the race. I'm Back stops it at the end of its word."
        : null;

    private string? HandsHeading() => HandsHeading(_hands.Quiet, _hands.TakenOver);

    /// <summary>The line picked in the feed, without its time.</summary>
    private string? PickedFeedText()
    {
        if (_lstTalkingPoints.SelectedItem?.ToString() is not { } item)
        {
            return null;
        }

        var at = item.IndexOf("   ", StringComparison.Ordinal);
        return at >= 0 ? item[(at + 3)..].Trim() : item.Trim();
    }

    /// <summary>The line HeatCaller said this race that the feed's pick is, not yet corrected.</summary>
    private (string Key, string Text)? PickedRoomLine() =>
        PickedFeedText() is { } text
            ? _booth.RoomLines.LastOrDefault(l => string.Equals(l.Text, text, StringComparison.Ordinal) && !_booth.Corrected.Contains(l.Key)) is { Key: not null } line ? line : null
            : null;

    private void RefreshCorrection()
    {
        var can = PickedRoomLine() is not null && SayToRoom is not null && !_hands.Quiet;

        if (_btnCorrection.Enabled != can)
        {
            _btnCorrection.Enabled = can;
        }
    }

    /// <summary>
    /// Correction: the fact worked out again from now and said as
    /// "Correction: ...", or nothing when it can't be or was right. Never in
    /// a part of the race the room can't hear HeatCaller.
    /// </summary>
    internal void CorrectPickedLine()
    {
        if (PickedRoomLine() is { } line)
        {
            CorrectRoomLine(line);
        }
    }

    /// <summary>
    /// Correction for one line HeatCaller said this race: the feed's pick on
    /// the PC, or the line tapped on the iPad (6 Dec 2026, Asher, iPad
    /// Announcer plan section 4) - the iPad has no ListBox selection to read.
    /// </summary>
    private void CorrectRoomLine((string Key, string Text) line)
    {
        if (_hands.Quiet || _boothRole.Room == RoomRole.Silent)
        {
            return;
        }

        var field = RacingField(_race.GetOrderedStandings());
        var order = BoothOrder(field);
        (string, long)? fastest = _race.RaceFastestLapMs > 0 && !string.IsNullOrWhiteSpace(_race.RaceFastestLapTransponder)
                                  && !Ghosts.IsGhost(_race.RaceFastestLapTransponder)
            ? (_race.RaceFastestLapTransponder, _race.RaceFastestLapMs)
            : null;

        _booth.Corrected.Add(line.Key);

        // WHY (2 Dec 2026, lookback review): a correction is about the race
        // still running - after the flag it "corrected" a mid-race gap with
        // the finishing gap - and goes through the same checks as every other
        // line of HeatCaller's: the booth's words and names checked by ear.
        if (!BoothCorrections.MayCorrectIn(_race.State)
            || BoothCorrections.Correct(line.Key, line.Text, order, NameFor, fastest) is not { } correction
            || !BoothLineRules.MayUse(correction, JuniorIn(order.Select(c => c.Transponder)))
            || (Ear is { } ear && BoothCard.NamesNotChecked(correction, order.Select(c => (c.Transponder, NameFor(c.Transponder))),
                t => NameChecks.IsHeardRight(_profiles.Get(t), ear)).Count > 0))
        {
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [co-announcer] Correction: nothing to say - the line was right, or the cars have moved apart.");
            RefreshCorrection();
            return;
        }

        var limit = _boothRole.RoomLineLimit > BoothRoles.AfterFlagLineLimit ? _boothRole.RoomLineLimit : BoothRoles.AfterFlagLineLimit;

        if (SayAsHeatCaller(correction, limit))
        {
            _booth.CorrectionsTonight++;

            if (BoothCorrections.IsAFault(_booth.CorrectionsTonight))
            {
                StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [co-announcer] {_booth.CorrectionsTonight} corrections tonight. One a night is honest; more means HeatCaller is speaking when it shouldn't be sure.");
            }
        }

        RefreshCorrection();
    }

    /// <summary>The pad's keys, wherever the focus is in this window.</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (HandsKey(keyData))
        {
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>F13 is Quiet, F14 You Take It / I'm Back - bare keys only. True when it was one.</summary>
    internal bool HandsKey(Keys keyData)
    {
        if (!BoothOn)
        {
            return false;
        }

        switch (keyData)
        {
            case QuietKey:
                PressQuiet();
                return true;

            case TakeItKey:
                PressYouTakeIt();
                return true;

            default:
                return false;
        }
    }

    /// <summary>The hand-over and Quiet - for the tests.</summary>
    internal BoothHands Hands => _hands;
}
