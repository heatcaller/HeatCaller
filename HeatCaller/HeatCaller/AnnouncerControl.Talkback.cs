namespace HeatCaller;

/// <summary>
/// Talkback on the co-announcer card (co-announcer plan, phase 3 step 4):
/// hold "Hold to ask" (or F15, which a USB pedal or macro pad can send), ask
/// into the headset, let go, and the question goes to the ask chain.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): talkback is how booths ask the stats person -
/// off-air, never on the PA. Words heard while it is held are a question,
/// not commentary, so they are kept out of the room-hearing (2b) that marks
/// what the human has said; three seconds after letting go too, for the
/// recogniser that is still catching up (it was a second and a half until
/// the 3 Dec 2026 review of phase 3: Windows' recogniser can lag longer).
/// </remarks>
public sealed partial class AnnouncerControl
{
    private readonly Button _btnTalk = new() { Text = HoldToAskCaption, AutoSize = true };
    private readonly CheckBox _chkTalkJuniors = new() { Text = "Juniors too (sent to ElevenLabs)", AutoSize = true };
    private static readonly TimeSpan TalkbackQuietAfter = TimeSpan.FromSeconds(3);
    private DateTime _talkbackQuietUntilUtc = DateTime.MinValue;
    private bool _talkHooked;

    /// <summary>Talkback's ears; null leaves the button off the card.</summary>
    internal Talkback? Talk { get; init; }

    /// <summary>Whether words heard now are a talkback question, and so not the human's commentary.</summary>
    internal bool TalkbackHearing => Talk?.Held == true || DateTime.UtcNow < _talkbackQuietUntilUtc;

    /// <summary>The talkback button, added to the ask row.</summary>
    private void BuildTalkback(ButtonBar row)
    {
        if (Talk is null)
        {
            return;
        }

        _textSize.Wear(_btnTalk, () => AppTheme.BodyFont);
        _btnTalk.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                TalkbackDown();
            }
        };
        _btnTalk.MouseUp += async (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                await TalkbackUpQuietlyAsync();
            }
        };
        row.With(_btnTalk);

        // Beside the button it governs (3 Dec 2026, Asher: "make it an option to turn it off").
        // WHY (6 Dec 2026, Asher: "build 2 with customizable column"): set once
        // per PC, not touched mid-race, so it moved to Co-announcer Settings'
        // "Asking and the room" group (plans/announcer-layout-plan.md, section 4).
        _textSize.Wear(_chkTalkJuniors, () => AppTheme.BodyFont);
        _chkTalkJuniors.Checked = _settings?.CoAnnouncerTalkbackJuniors != false;
        _chkTalkJuniors.CheckedChanged += (_, _) =>
        {
            if (_settings is { } settings && settings.CoAnnouncerTalkbackJuniors != _chkTalkJuniors.Checked)
            {
                settings.CoAnnouncerTalkbackJuniors = _chkTalkJuniors.Checked;
                settings.Save();
            }
        };
        _setAsking.Add(_chkTalkJuniors, gapBelow: 0);

        if (Mic is { } mic && !_talkHooked)
        {
            mic.FrameForTalkback += Talk.Feed;
            _talkHooked = true;
        }
    }

    /// <summary>The key went down: listen for a question. F15 and the button both come here.</summary>
    internal void TalkbackDown()
    {
        if (Talk is not { } talk || talk.Held)
        {
            return;
        }

        if (Mic is not { Listening: true })
        {
            // WHY (6 Dec 2026): it said "Pick a mic above", but the mic is in
            // Co-announcer Settings now, not above the ask bar.
            SetText(_lblAskAnswer, "Pick a mic in Co-announcer Settings to use talkback.");
            return;
        }

        // A chat hears every question already (phase 4), on this PC only.
        if (Chatting)
        {
            SetText(_lblAskAnswer, "You're chatting - just ask. End chat to use Hold to ask.");
            return;
        }

        var entries = AskEntriesNow();
        bool juniorsHere = ScribeWords.JuniorsStayHere(_settings.CoAnnouncerTalkbackJuniors);
        bool IsJunior(string t) => _profiles.Get(t)?.IsJunior == true;

        // WHY (3 Dec 2026, review of phase 3): any junior on file, as the typed
        // path checks - a question can name a junior who isn't racing
        // tonight, and what's said can't be known before it's heard.
        bool juniorTonight = _profiles.All.Any(p => p.IsJunior)
                             || entries.Any(e => IsJunior(e.Transponder))
                             || (DriversTonight?.Invoke() ?? Array.Empty<DriverProfile?>()).Any(p => p?.IsJunior == true);
        talk.Press(
            ScribeWords.Keyterms(entries, IsJunior, juniorsHere),
            entries.Select(e => e.Name).ToList(),
            ScribeWords.CloudAllowed(juniorsHere, juniorTonight));
        SetText(_lblAskAnswer, "Listening... let go to ask.");
    }

    /// <summary>The key came up: what was heard is asked, or the card says nothing was.</summary>
    internal async Task<AskResult?> TalkbackUpAsync()
    {
        if (Talk is not { } talk)
        {
            return null;
        }

        if (!talk.Held)
        {
            // WHY (3 Dec 2026, review of phase 3): a press held past the
            // limit was dropped, and the card still said "Listening...".
            if (talk.LastPressDropped)
            {
                SetText(_lblAskAnswer, "Held too long, so that one was dropped. Hold, ask, then let go.");
            }

            return null;
        }

        _talkbackQuietUntilUtc = DateTime.UtcNow + TalkbackQuietAfter;
        SetText(_lblAskAnswer, "Working it out...");

        // Off the window's thread: this PC's own recogniser, the fallback,
        // blocks while it listens to the held audio.
        var words = await Task.Run(talk.ReleaseAsync);
        _talkbackQuietUntilUtc = DateTime.UtcNow + TalkbackQuietAfter;
        if (string.IsNullOrWhiteSpace(words))
        {
            SetText(_lblAskAnswer, "Didn't catch that. Hold, ask, then let go.");
            return null;
        }

        return await AskAsync(words);
    }

    /// <summary>
    /// TalkbackUpAsync for the key filter, which can't wait: anything that
    /// goes wrong is said on the card rather than lost.
    /// </summary>
    internal async Task TalkbackUpQuietlyAsync()
    {
        try
        {
            await TalkbackUpAsync();
        }
        catch (Exception)
        {
            SetText(_lblAskAnswer, "Talkback went wrong. Type the question instead.");
        }
    }
}

/// <summary>
/// F15 for talkback, held: the key going down starts it and coming up asks.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, co-announcer plan phase 3 step 4): a window hears a key
/// come up only when it has the focus, and talkback is held from any page
/// while the director's hands are elsewhere - so both edges are caught here,
/// before any control. A cheap USB pedal or macro pad can send F15, which no
/// keyboard has, so nothing else is in its way. The repeats a held key sends
/// are ignored by Talkback.Press.
/// </remarks>
internal sealed class TalkbackKeyFilter : IMessageFilter
{
    private const int WmKeyDown = 0x0100, WmKeyUp = 0x0101, WmSysKeyDown = 0x0104, WmSysKeyUp = 0x0105;
    private readonly AnnouncerControl _announcer;
    private readonly Func<bool> _blocked;
    private bool _chatKeyDown;

    /// <param name="announcer">The Announcer window.</param>
    /// <param name="blocked">True while the laptop is locked to Desk View, which F13 and F14 obey too.</param>
    public TalkbackKeyFilter(AnnouncerControl announcer, Func<bool> blocked)
    {
        _announcer = announcer;
        _blocked = blocked;
    }

    /// <summary>Which edge of F15 a message is: true down, false up, null not F15.</summary>
    internal static bool? Edge(int message, IntPtr key) =>
        (int)(long)key != (int)Keys.F15 ? null
        : message is WmKeyDown or WmSysKeyDown ? true
        : message is WmKeyUp or WmSysKeyUp ? false
        : null;

    /// <summary>Which edge of F16 (chat) a message is: true down, false up, null not F16.</summary>
    internal static bool? ChatEdge(int message, IntPtr key) =>
        (int)(long)key != (int)AnnouncerControl.ChatKey ? null
        : message is WmKeyDown or WmSysKeyDown ? true
        : message is WmKeyUp or WmSysKeyUp ? false
        : null;

    public bool PreFilterMessage(ref Message m)
    {
        if (_blocked())
        {
            return false;
        }

        // WHY (3 Dec 2026, lookback of the phase 4 plan): F16 starts or ends
        // a chat on its first key-down only - a held pedal repeats key-downs,
        // which would turn the chat on and off - and its key-up is swallowed.
        switch (ChatEdge(m.Msg, m.WParam))
        {
            case true:
                if (!_chatKeyDown)
                {
                    _chatKeyDown = true;
                    _announcer.ToggleChat();
                }

                return true;
            case false:
                _chatKeyDown = false;
                return true;
        }

        switch (Edge(m.Msg, m.WParam))
        {
            case true:
                _announcer.TalkbackDown();
                return true;
            case false:
                _ = _announcer.TalkbackUpQuietlyAsync();
                return true;
            default:
                return false;
        }
    }
}
