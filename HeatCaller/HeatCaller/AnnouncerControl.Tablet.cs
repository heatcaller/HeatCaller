namespace HeatCaller;

/// <summary>
/// The iPad Announcer's presses, run on this window's thread through the same
/// methods as its own buttons and the pad's keys (plans/announcer-tablet-plan.md,
/// section 4, step 4).
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher: "explore and plan adding the announcer screen as a
/// web formated for an ipad as a new local screen"): there is no second way
/// to do anything. Quiet and You Take It are pressed only when they aren't
/// already what the iPad wants, so a press sent twice can never undo itself;
/// Say It and Not Now act only on the card the iPad saw; and a Hold to ask
/// held from the iPad is let go by the PC a second after its last beat, so a
/// dropped Wi-Fi link can't leave talkback listening. The iPad's own
/// arrangement never touches the PC's (SaveColumns, PutCardsBack, Arrange).
/// </remarks>
public sealed partial class AnnouncerControl
{
    /// <summary>When the iPad's Hold to ask last said it was still held, or null when the iPad isn't holding.</summary>
    private DateTime? _tabletHoldBeatUtc;

    private System.Windows.Forms.Timer? _tabletHoldWatch;

    /// <summary>Whether a Hold to ask from the iPad is held now.</summary>
    internal bool TabletHolding => _tabletHoldBeatUtc is not null;

    /// <summary>
    /// Runs a press from the iPad. On this window's thread only. Null for a
    /// press it doesn't know, which the page is told is refused.
    /// </summary>
    internal AnnouncerPressAnswer? TabletPress(AnnouncerPress press, DateTime nowUtc)
    {
        if (AnnouncerPressRules.IsSwitch(press.Press) && AnnouncerPressRules.OnOff(press.Want) is null)
        {
            return null;
        }

        var answer = press.Press switch
        {
            "sayit" => TabletSayIt(press.Card),
            "notnow" => TabletNotNow(press.Card, nowUtc),
            "bringback" => BringBoothCardBack(nowUtc)
                ? new AnnouncerPressAnswer(true, "Brought back.")
                : new AnnouncerPressAnswer(false, AnnouncerPressRules.BringBackGone),
            "quiet" => TabletQuiet(AnnouncerPressRules.OnOff(press.Want)!.Value),
            "takeit" => TabletTakeIt(AnnouncerPressRules.OnOff(press.Want)!.Value),
            "room" => TabletRoom(AnnouncerPressRules.OnOff(press.Want)!.Value),
            "correction" => TabletCorrection(press.Card),
            "arrange" => TabletArrange(press.Want, press.Card),
            "text" or "contrast" or "look" => TabletReading(press.Press, press.Want),
            "ask" => TabletAsk(press.Want),
            "holdstart" => TabletHoldStart(nowUtc),
            "hold" => TabletHoldBeat(nowUtc),
            "holdend" => TabletHoldEnd(),
            _ => null,
        };

        // The iPad's next read shows what the press did, not the view from
        // before it - the next tick could be half a second away.
        if (answer is not null)
        {
            PublishView();
        }

        return answer;
    }

    private AnnouncerPressAnswer TabletSayIt(string? card)
    {
        if (BannerKeyNow() is not { } key || !string.Equals(key, card, StringComparison.Ordinal))
        {
            return new AnnouncerPressAnswer(false, AnnouncerPressRules.CardChanged);
        }

        if (!_boothCanSay)
        {
            return new AnnouncerPressAnswer(false, "That card can't be said right now.");
        }

        SayBoothCard();

        // A said card is used, so the card showing moves on.
        return BannerKeyNow() == key
            ? new AnnouncerPressAnswer(false, "HeatCaller couldn't say that just now.")
            : new AnnouncerPressAnswer(true, "Said.");
    }

    private AnnouncerPressAnswer TabletNotNow(string? card, DateTime nowUtc)
    {
        if (BannerKeyNow() is not { } key || !string.Equals(key, card, StringComparison.Ordinal))
        {
            return new AnnouncerPressAnswer(false, AnnouncerPressRules.CardChanged);
        }

        PutBoothCardAway(nowUtc);
        return new AnnouncerPressAnswer(true, "Not now.");
    }

    private AnnouncerPressAnswer TabletQuiet(bool want)
    {
        if (AnnouncerPressRules.NeedsPress(_hands.Quiet, want))
        {
            PressQuiet();
        }

        return new AnnouncerPressAnswer(_hands.Quiet == want, _hands.QuietText);
    }

    private AnnouncerPressAnswer TabletTakeIt(bool want)
    {
        if (AnnouncerPressRules.NeedsPress(_hands.TakenOver, want))
        {
            PressYouTakeIt();
        }

        return new AnnouncerPressAnswer(_hands.TakenOver == want, _hands.TakeText);
    }

    private AnnouncerPressAnswer TabletRoom(bool want)
    {
        // The PC's own switch, so the PC shows it and saves it the same way.
        _chkBoothRoom.Checked = want;
        return new AnnouncerPressAnswer(true, want ? "HeatCaller talks to the room." : "HeatCaller won't talk to the room.");
    }

    private AnnouncerPressAnswer TabletCorrection(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new AnnouncerPressAnswer(false, "Pick a line HeatCaller said.");
        }

        // The iPad saw the line with any transponder taken out, so it is
        // matched the same way.
        var transponders = _race.GetOrderedStandings().Select(s => s.TransponderId).ToList();
        var line = _booth.RoomLines.LastOrDefault(l =>
            l.Key is not null
            && !_booth.Corrected.Contains(l.Key)
            && string.Equals(AnnouncerViewRules.WithoutTransponders(l.Text, transponders), text, StringComparison.Ordinal));

        if (line.Key is null || SayToRoom is null || _hands.Quiet)
        {
            return new AnnouncerPressAnswer(false, "That line can't be corrected now.");
        }

        var before = _booth.CorrectionsTonight;
        CorrectRoomLine(line);

        return _booth.CorrectionsTonight > before
            ? new AnnouncerPressAnswer(true, "Correction said.")
            : new AnnouncerPressAnswer(true, "Nothing to correct: the line was right, or the cars have moved apart.");
    }

    private AnnouncerPressAnswer? TabletArrange(string? want, string? card)
    {
        if (AnnouncerTabletRules.Arrange(TabletNow(), want, card) is not { } arranged)
        {
            return null;
        }

        if (_settings is { } settings)
        {
            settings.AnnouncerTabletCards = arranged.Cards;
            settings.AnnouncerTabletShare = arranged.Share;
            settings.Save();
        }

        return new AnnouncerPressAnswer(true, arranged.Said);
    }

    private AnnouncerPressAnswer? TabletReading(string press, string? want)
    {
        if (_settings is not { } settings)
        {
            return new AnnouncerPressAnswer(false, "The PC couldn't keep that.");
        }

        switch (press)
        {
            case "text":
                if (!int.TryParse(want, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var size)
                    || !AnnouncerTabletRules.TextSizes.Contains(size))
                {
                    return null;
                }

                settings.AnnouncerTabletTextSize = size;
                break;

            case "contrast":
                if (!AnnouncerTabletRules.Contrasts.Contains(want?.Trim().ToLowerInvariant()))
                {
                    return null;
                }

                settings.AnnouncerTabletContrast = AnnouncerTabletRules.ContrastOf(want);
                break;

            default:
                // An unknown look is the club's look, as the rule says.
                settings.AnnouncerTabletLook = AnnouncerTabletRules.LookOf(want);
                break;
        }

        settings.Save();
        return new AnnouncerPressAnswer(true, string.Empty);
    }

    private AnnouncerPressAnswer TabletAsk(string? question)
    {
        // Typing needs two hands and the keyboard covers half the screen
        // (announcer review A5): mid-race the iPad asks with Hold to ask.
        if (!AnnouncerViewRules.BetweenRaces(_race.State, _race.IsWarmingUp))
        {
            return new AnnouncerPressAnswer(false, AnnouncerPressRules.AskBetweenRaces);
        }

        var words = question?.Trim() ?? string.Empty;
        if (words.Length == 0)
        {
            return new AnnouncerPressAnswer(false, "Type a question first.");
        }

        if (words.Length > AnnouncerPressRules.MaxQuestion)
        {
            words = words[..AnnouncerPressRules.MaxQuestion];
        }

        // The answer can take seconds (the brain), so the iPad reads it from
        // the view's answer line, as the PC's card shows it.
        _ = AskFromTabletAsync(words);
        return new AnnouncerPressAnswer(true, "Working it out...");
    }

    private async Task AskFromTabletAsync(string words)
    {
        try
        {
            await AskAsync(words);
        }
        catch (Exception)
        {
            SetText(_lblAskAnswer, "That question went wrong. Ask it again.");
        }
    }

    private AnnouncerPressAnswer TabletHoldStart(DateTime nowUtc)
    {
        if (Talk is not { Held: true })
        {
            TalkbackDown();
        }

        if (Talk is not { Held: true })
        {
            // TalkbackDown said why on the answer line (no mic, a chat).
            return new AnnouncerPressAnswer(false, _lblAskAnswer.Text);
        }

        _tabletHoldBeatUtc = nowUtc;
        WatchTabletHold();
        return new AnnouncerPressAnswer(true, "Listening... let go to ask.");
    }

    private AnnouncerPressAnswer TabletHoldBeat(DateTime nowUtc)
    {
        if (_tabletHoldBeatUtc is null)
        {
            return new AnnouncerPressAnswer(false, "That hold had ended. Hold again to ask.");
        }

        _tabletHoldBeatUtc = nowUtc;
        return new AnnouncerPressAnswer(true, "Listening... let go to ask.");
    }

    private AnnouncerPressAnswer TabletHoldEnd()
    {
        if (_tabletHoldBeatUtc is null)
        {
            return new AnnouncerPressAnswer(true, string.Empty);
        }

        LetGoOfTabletHold();
        return new AnnouncerPressAnswer(true, "Working it out...");
    }

    /// <summary>
    /// Lets go of the iPad's Hold to ask when its last beat is a second old.
    /// From the watch's tick; a test can call it with its own time.
    /// </summary>
    internal void CheckTabletHold(DateTime nowUtc)
    {
        if (_tabletHoldBeatUtc is { } beat && AnnouncerPressRules.HoldLetGo(beat, nowUtc))
        {
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [announcer] The iPad's Hold to ask went quiet for a second, so it was let go.");
            LetGoOfTabletHold();
        }
    }

    private void LetGoOfTabletHold()
    {
        _tabletHoldBeatUtc = null;
        _tabletHoldWatch?.Stop();

        // Asked as when the key comes up; anything that fails is said on the card.
        _ = TalkbackUpQuietlyAsync();
    }

    /// <summary>A quick watch while the iPad holds: the half-second tick would let go up to 1.5 s late.</summary>
    private void WatchTabletHold()
    {
        if (_tabletHoldWatch is null)
        {
            _tabletHoldWatch = new System.Windows.Forms.Timer { Interval = 200 };
            _tabletHoldWatch.Tick += (_, _) => CheckTabletHold(DateTime.UtcNow);
            Disposed += (_, _) => _tabletHoldWatch.Dispose();
        }

        _tabletHoldWatch.Start();
    }

    /// <summary>For tests: as if the iPad were holding, from <paramref name="beatUtc"/>.</summary>
    internal void HoldFromTabletForTest(DateTime beatUtc) => _tabletHoldBeatUtc = beatUtc;
}
