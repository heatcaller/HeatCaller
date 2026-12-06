namespace HeatCaller;

/// <summary>
/// Hearing the human's words on the co-announcer card (co-announcer plan,
/// phase 2b): the switch, the keep-for-the-night switch, the listening mark,
/// and what the words do to the card.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): see HeardWords. Off until the club ticks it,
/// and the mark is shown whenever words are being heard, kept or not.
/// </remarks>
public sealed partial class AnnouncerControl
{
    /// <summary>The last question thrown on the mic, for tests.</summary>
    internal Task<AskResult>? LastThrow { get; private set; }

    /// <summary>The human's words, heard on this PC. Null leaves the row off.</summary>
    internal HumanHearing? Hearing { get; init; }

    private readonly CheckBox _chkHearWords = new() { Text = "Hear what I say (on this PC only)", AutoSize = true };
    private readonly CheckBox _chkKeepWords = new() { Text = "Keep what's heard until 6am", AutoSize = true };
    private readonly CheckBox _chkThrowWord = new() { Text = "Answer \"HeatCaller, ...\" said on the mic", AutoSize = true };
    private readonly Label _lblHearingMark = new() { AutoSize = true, UseMnemonic = false };
    private string _hearingMarkShown = string.Empty;
    private string _hearingNamesKey = string.Empty;

    /// <summary>The hearing row, from BuildBoothCard. Null when there is nothing to hear with.</summary>
    private Control? BuildHearingRow(Section card)
    {
        if (Hearing is not { } hearing || Mic is not { } mic)
        {
            return null;
        }

        _textSize.Wear(_chkHearWords, () => AppTheme.BodyFont);
        _textSize.Wear(_chkKeepWords, () => AppTheme.BodyFont);
        _textSize.Wear(_chkThrowWord, () => AppTheme.BodyFont);
        _textSize.Wear(_lblHearingMark, () => AppTheme.BodyFont);
        _lblHearingMark.ForeColor = AppTheme.TextMuted;

        _chkHearWords.Checked = _settings?.CoAnnouncerHearWords == true;
        _chkKeepWords.Checked = _settings?.CoAnnouncerKeepHeardWords == true;
        _chkThrowWord.Checked = _settings?.CoAnnouncerThrowWord == true;
        _chkHearWords.CheckedChanged += (_, _) => SaveHearing();
        _chkKeepWords.CheckedChanged += (_, _) => SaveHearing();
        _chkThrowWord.CheckedChanged += (_, _) => SaveHearing();
        // A chat (phase 4) is talk to HeatCaller, not the night's commentary,
        // and isn't kept; "HeatCaller, ..." doesn't fire during it either.
        hearing.Ignoring = () => TalkbackHearing || Chatting;
        hearing.Heard += words => RunOnUiThread(() =>
        {
            HumanSaid(words);
            RefreshHearingMark();
        });
        mic.StateChanged += () => RunOnUiThread(RefreshHearingMark);

        // WHY (3 Dec 2026, lookback of the phase 2c build): a fall back to
        // Windows' recognition, or Whisper finishing loading, changed what
        // the mark should say, and nothing refreshed it.
        hearing.StateChanged += () => RunOnUiThread(RefreshHearingMark);

        card.Add(_chkHearWords, gapBelow: 0);
        card.Add(_chkKeepWords, gapBelow: 0);
        card.Add(_chkThrowWord, gapBelow: 0);
        card.Add(_lblHearingMark);
        RefreshHearingMark();
        return _chkHearWords;
    }

    private void SaveHearing()
    {
        if (_settings is not { } settings || Hearing is not { } hearing)
        {
            return;
        }

        if (settings.CoAnnouncerHearWords != _chkHearWords.Checked
            || settings.CoAnnouncerKeepHeardWords != _chkKeepWords.Checked
            || settings.CoAnnouncerThrowWord != _chkThrowWord.Checked)
        {
            settings.CoAnnouncerHearWords = _chkHearWords.Checked;
            settings.CoAnnouncerKeepHeardWords = _chkKeepWords.Checked;
            settings.CoAnnouncerThrowWord = _chkThrowWord.Checked;
            settings.Save();
        }

        hearing.KeepForTheNight = _chkKeepWords.Checked;
        hearing.Use(_chkHearWords.Checked);
        _hearingNamesKey = string.Empty;
        RefreshHearingMark();
    }

    /// <summary>What the mark under the switches says: listening and kept or not, or why it can't.</summary>
    internal string HearingMarkNow => HearingStatusNow.Line;

    /// <summary>
    /// The mark and the hearing chip's dot together (6 Dec 2026, plans/
    /// announcer-layout-plan.md, section 4): words not heard is off, a
    /// problem, no mic or still getting ready is something to check.
    /// </summary>
    internal const string HearingNeedsAMic = "Pick a mic under Your mic to hear words.";

    internal ChipStatus HearingStatusNow => Hearing switch
    {
        // Shown while a chat is on, even with hearing words off (phase 4 lookback).
        _ when Chatting => new(ChatRules.OnLine, ChipLevel.Fine),
        { Problem: { } problem } => new(problem, ChipLevel.Check),
        // WHY (6 Dec 2026, lookback of the Announcer layout build): it said
        // "Pick a mic above", which the Hearing chip's tip in the ask bar
        // shows too, where nothing is above. Named, so it reads in both places.
        { On: true } when Mic is not { Listening: true } => new(HearingNeedsAMic, ChipLevel.Check),
        { On: true, Starting: true } => new(HeardWords.StartingMark, ChipLevel.Check),
        // Kept words are shown, the last of them, so keeping them is something you can see.
        { On: true, KeepForTheNight: true, KeptTonight: [.., var last] } => new($"{HeardWords.ListeningMark(true)} Last heard: \"{last.Words}\"", ChipLevel.Fine),
        { On: true } h => new(HeardWords.ListeningMark(h.KeepForTheNight), ChipLevel.Fine),
        _ => new(string.Empty, ChipLevel.Off),
    };

    private void RefreshHearingMark()
    {
        var status = HearingStatusNow;
        if (status.Line != _hearingMarkShown)
        {
            _hearingMarkShown = status.Line;
            _lblHearingMark.Text = status.Line;
        }

        _chipHearing.Show(status);

        // Keeping only means something while words are heard.
        _chkKeepWords.Enabled = _chkHearWords.Checked;
    }

    /// <summary>From RefreshBooth: the names the recogniser listens for, when they change.</summary>
    private void FeedHearing(IEnumerable<string> drivers)
    {
        if (Hearing is not { On: true } hearing)
        {
            return;
        }

        var names = drivers.Concat(_boothGrid).Select(NameFor).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var key = string.Join("|", names);
        if (key != _hearingNamesKey)
        {
            _hearingNamesKey = key;
            hearing.Listen(names);
        }
    }

    /// <summary>
    /// The human said something: the booth hears it (names, a covered card,
    /// a slip, the winner), and the card is worked out again if it changed.
    /// </summary>
    internal void HumanSaid(string words)
    {
        // A talkback question isn't commentary (see AnnouncerControl.Talkback).
        if (!BoothOn || TalkbackHearing)
        {
            return;
        }

        // The on-air throw (phase 3b), when ticked: see ThrowWord.
        if (_settings?.CoAnnouncerThrowWord == true)
        {
            var (kind, question) = ThrowWord.Read(words);
            if (kind == ThrowKind.Question)
            {
                LastThrow = AskAsync(question!, thrown: true);
                return;
            }

            if (kind == ThrowKind.YouTakeIt)
            {
                // Only ever hands over: I'm Back is a press, never a word
                // the PA could say by accident.
                if (!_hands.TakenOver)
                {
                    PressYouTakeIt();
                }

                return;
            }
        }

        _booth.FollowRace(_race.SessionGeneration);
        var field = RacingField(_race.GetOrderedStandings())
            .Select((s, i) => new HeardCar(s.TransponderId, NameFor(s.TransponderId), i + 1, s.Laps))
            .ToList();
        var finished = _race.State == RaceState.Finished || (_race.State == RaceState.Racing && _race.Flag == FlagState.Checkered);

        if (_booth.HumanSaid(words, field, finished, DateTime.UtcNow, PlacesCount))
        {
            RefreshBooth();
        }
    }
}
