namespace HeatCaller;

/// <summary>
/// Asking HeatCaller a question on the co-announcer card (co-announcer plan,
/// phase 3 step 2): a box and Ask, the answer worked out by AskChain, and
/// sent to the room, the ear or the card.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): a typed box makes asking work before there is
/// a mic, and talkback (step 4) feeds the same chain. An answer only reaches
/// the room through every check a room line has: not while Quiet is on, not
/// in a part of the race that is the human's, not a line the booth rules keep
/// out, not a name nobody has checked by ear, and dropped rather than said
/// late (the room line's freshness stamp). Anything refused goes to the ear,
/// or to the card, so the human still gets the answer.
/// </remarks>
public sealed partial class AnnouncerControl
{
    private readonly TextBox _txtAsk = new() { PlaceholderText = "Ask HeatCaller: gap to second, where's Mia..." };
    private readonly Button _btnAsk = new() { Text = AskCaption, AutoSize = true };
    private readonly Label _lblAskAnswer = new() { AutoSize = true, UseMnemonic = false };
    private AskMemory? _askMemory;

    /// <summary>The last question and when it was asked, for a follow-up's context (phase 4).</summary>
    private (string Question, DateTime AtUtc)? _lastQuestion;

    /// <summary>Asks the brain a question the fixed answers don't cover (AskBrain's two legs); null when there is no brain to ask.</summary>
    internal Func<string, AskRace, IReadOnlyList<AskEntry>, CancellationToken, Task<AskBrainAnswer>>? AskTheBrain { get; init; }

    /// <summary>The last answer and where it went, for tests.</summary>
    internal AskResult? LastAsk { get; private set; }

    /// <summary>
    /// The ask bar, pinned under the columns: the ask box across the width
    /// with Ask, Hold to ask and Chat beside it, then the status chips, the
    /// room switch and the gear. The answer line goes under the bar (see
    /// BuildLayout). From BuildBoothRowsOnce.
    /// </summary>
    /// <remarks>
    /// WHY (6 Dec 2026, Asher: "build 2 with customizable column"): these
    /// were the last rows of the co-announcer card, under the setup rows. In
    /// the new layout the card is the banner, and asking is a bar of its own
    /// at the bottom, where a search box is looked for (plans/
    /// announcer-layout-plan.md, section 2).
    /// </remarks>
    private void BuildAskBar(Section bar)
    {
        _textSize.Wear(_txtAsk, () => AppTheme.BodyFont);
        _textSize.Wear(_btnAsk, () => AppTheme.BodyFont);

        _btnAsk.Click += async (_, _) => await AskAsync(_txtAsk.Text);
        _txtAsk.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await AskAsync(_txtAsk.Text);
            }
        };

        var buttons = new ButtonBar().With(_btnAsk);
        BuildTalkback(buttons);
        BuildChat(buttons);

        // The box takes the width the buttons leave.
        var line = new TableLayoutPanel
        {
            ColumnCount = 2,
            RowCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            Tag = AppTheme.KeepBackColor,
        };
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        line.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _txtAsk.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _txtAsk.Margin = new Padding(0, 0, UiLayout.ButtonGap, 0);
        _txtAsk.MinimumSize = new Size(UiLayout.AtTextSize(200), 0);
        buttons.Anchor = AnchorStyles.Right;
        buttons.Margin = Padding.Empty;
        line.Controls.Add(_txtAsk, 0, 0);
        line.Controls.Add(buttons, 1, 0);

        bar.Add(line);
        bar.Add(new SplitBar(
            new ButtonBar().With(_chipMic, _chipEar, _chipHearing),
            new ButtonBar(alignRight: true).With(_btnSettings, _chkBoothRoom)), gapBelow: 0);
    }

    /// <summary>A question is being answered (the brain can take seconds).</summary>
    private bool _asking;

    /// <summary>
    /// Answers a question, typed or heard, and sends the answer where it may go.
    /// </summary>
    /// <param name="question">The words asked.</param>
    /// <param name="thrown">Asked on air ("HeatCaller, ..."), so the answer is for the room.</param>
    /// <param name="chat">Asked in a chat between races: the answer is only for the ear or the card.</param>
    internal async Task<AskResult> AskAsync(string question, bool thrown = false, bool chat = false)
    {
        // WHY (3 Dec 2026, lookback of the phase 4 plan): a chat question
        // heard while a typed one is being answered waits for it, rather
        // than being turned away with "still working".
        var askedInChat = chat ? _chat : null;
        if (chat)
        {
            var waitUntil = DateTime.UtcNow + ChatSession.FreshFor;
            while (_asking && DateTime.UtcNow < waitUntil)
            {
                await Task.Delay(100);
            }
        }

        bool earReady = Earpiece is { } ear && !string.IsNullOrWhiteSpace(ear.EarId) && ear.CheckDevice();

        // WHY (3 Dec 2026, review of phase 3): a second question while the
        // brain was still on the first ran both, and the first answer could
        // land after the second, or overwrite its follow-up memory.
        if (_asking)
        {
            var busy = new AskResult(AskFailures.StillWorking, earReady ? AskTo.Ear : AskTo.Card, null);
            SetText(_lblAskAnswer, busy.Line);
            LastAsk = busy;
            return busy;
        }

        _asking = true;
        try
        {
            var nowUtc = DateTime.UtcNow;
            // WHY (3 Dec 2026, lookback of the phase 4 build): after the flag
            // the finished race's order is still the standings, and a chat
            // question like "who's third in the next one?" was answered from
            // it as if it were live. In a chat a finished race is the last
            // race, which last_result answers, labelled so.
            var race = chat && _race.State is RaceState.Finished or RaceState.Idle ? null : AskRaceNow();
            var entries = AskEntriesNow();
            var memory = _askMemory is { } m && m.StillFresh(nowUtc) ? m : null;

            var result = AskChain.Answer(question, race, entries, memory, _boothRole.Room, earReady, thrown: thrown && !chat);

            if (result.ForTheBrain)
            {
                // A follow-up goes with the question before it (phase 4), so
                // "and second?" or "has he beaten Tom?" means something.
                var withContext = AskFollowUps.WithContext(question, _lastQuestion, nowUtc);

                // The night goes with it (phase 4): the race coming up and
                // the ones run tonight, for the lookups between races.
                var asked = (race ?? new AskRace(Array.Empty<AskCar>(), null, null)) with { Night = AskNightNow() };
                result = await AskBrainAsync(withContext, asked, entries, earReady, result.AskedForRoom && !chat);

                // WHY (3 Dec 2026, review of phase 3): the brain's facts are the
                // race as it was when asked. If the order has changed by the
                // time the line is back, it goes to the human, not the room.
                if (result.To == AskTo.Room && AskChain.OrderMoved(asked, AskRaceNow()))
                {
                    result = result with { To = earReady ? AskTo.Ear : AskTo.Card };
                }
            }

            if (result.Answer is { } answer)
            {
                _askMemory = AskMemory.Of(answer, nowUtc);
            }

            _lastQuestion = (question, nowUtc);

            // WHY (3 Dec 2026, lookback of the phase 4 build): the brain can
            // take seconds. An answer that comes back after its chat ended
            // (the next race staged, Quiet) is dropped: said then, it cut
            // into the call-up and wrote over why the chat ended.
            if (chat && (askedInChat is null || !ReferenceEquals(_chat, askedInChat)))
            {
                LastAsk = result with { To = AskTo.Card };
                return LastAsk;
            }

            // WHY (3 Dec 2026, co-announcer plan phase 4): a chat answer never
            // goes to the room, whatever it says - the chat isn't on air. An
            // answer still being said in the ear stops for the new one.
            if (chat)
            {
                if (result.To == AskTo.Room)
                {
                    result = result with { To = earReady ? AskTo.Ear : AskTo.Card };
                }
            }

            result = Deliver(result, entries, earReady, chat);
            LastAsk = result;

            // A chat question never clears what's being typed.
            if (!chat)
            {
                _txtAsk.Clear();
            }

            return result;
        }
        finally
        {
            _asking = false;
        }
    }

    /// <summary>The brain's line for a question the fixed answers don't cover, or a failure that says so.</summary>
    private async Task<AskResult> AskBrainAsync(string question, AskRace race, IReadOnlyList<AskEntry> entries, bool earReady, bool askedForRoom)
    {
        AskTo Private() => earReady ? AskTo.Ear : AskTo.Card;

        if (AskTheBrain is not { } brain)
        {
            return new AskResult(AskFailures.BasicsOffline, Private(), null);
        }

        // WHY (2 Dec 2026, Asher: "juniors use but can be turned off"; the
        // children's privacy plan): with "Offline voices for juniors" on, no
        // junior's name goes to the relay. A question that names one is
        // answered as the basics only; any other has the juniors taken out
        // of the names and the race before it leaves this PC.
        if (_settings.OfflineVoicesForJuniors)
        {
            bool IsJunior(string transponder) => _profiles.Get(transponder)?.IsJunior == true;
            // Every junior on file, not just tonight's grids (review of phase 3):
            // a question can name any driver.
            var juniors = _profiles.All.Where(p => p.IsJunior).Select(p => p.DriverName).Concat(entries.Where(e => IsJunior(e.Transponder)).Select(e => e.Name));
            if (AskBrain.NamesAJunior(question, juniors))
            {
                return new AskResult(AskFailures.JuniorsStayHere, Private(), null);
            }

            (race, entries) = AskBrain.WithoutJuniors(race, entries, IsJunior);
        }

        try
        {
            using var cancel = new CancellationTokenSource(AskTiming.BrainLimit);
            var answer = await brain(question, race, entries, cancel.Token);

            // WHY (2 Dec 2026, Asher: "Start the next phase and move from phase
            // to phase without seeking approval"): a brain line with a figure
            // or a name the lookups didn't find never reaches the room; the
            // announcer still gets it privately, to judge for themselves.
            return answer.Failed || string.IsNullOrWhiteSpace(answer.Line)
                ? new AskResult(answer.Failed ? answer.Line : AskFailures.DontKnowThat, Private(), null)
                : new AskResult(answer.Line.Trim(), answer.RoomSafe ? AskChain.To(_boothRole.Room, earReady, askedForEar: false, askedForRoom) : Private(), null);
        }
        catch (Exception)
        {
            return new AskResult(AskFailures.CantReachTheVoiceService, Private(), null);
        }
    }

    /// <summary>
    /// Sends an answer where it goes. A room answer that any room check
    /// refuses goes to the ear or the card instead, never nowhere.
    /// </summary>
    private AskResult Deliver(AskResult result, IReadOnlyList<AskEntry> entries, bool earReady, bool chat = false)
    {
        var line = result.Line;
        if (string.IsNullOrWhiteSpace(line))
        {
            return result;
        }

        var to = result.To;
        if (to == AskTo.Room)
        {
            // Every driver tonight, not just the race on track: a brain line
            // may name someone from the next grid or a head-to-head.
            var drivers = entries.Select(e => e.Transponder).ToList();
            var notChecked = Ear is { } nameEar
                ? BoothCard.NamesNotChecked(line, drivers.Select(t => (t, NameFor(t))), t => NameChecks.IsHeardRight(_profiles.Get(t), nameEar)).Count
                : 0;
            bool refused = AskChain.KeptFromTheRoom(!_hands.SayItAllowed, BoothLineRules.MayUse(line, JuniorIn(drivers)), notChecked)
                           || !SayAsHeatCaller(line, AskTiming.RoomLimit);
            if (refused)
            {
                to = earReady ? AskTo.Ear : AskTo.Card;
            }
        }

        if (to == AskTo.Ear && Earpiece?.Answer(line, interrupt: chat) != true)
        {
            to = AskTo.Card;
        }

        SetText(_lblAskAnswer, to switch
        {
            AskTo.Room => $"Said to the room: {line}",
            AskTo.Ear => $"In your ear: {line}",
            _ => line,
        });

        return result with { To = to };
    }

    /// <summary>The race on track as a question sees it, or null between races.</summary>
    private AskRace? AskRaceNow()
    {
        var field = RacingField(_race.GetOrderedStandings());
        if (field.Count == 0)
        {
            return null;
        }

        var leaderLaps = field[0].Laps;
        var order = field.Select((s, i) => new AskCar(
            s.TransponderId,
            NameFor(s.TransponderId),
            i + 1,
            i > 0 && RaceGaps.Between(s, field[i - 1]) is { LapsDown: 0, GapMs: { } gap } ? gap : null,
            s.FastestLapMs > 0 ? s.FastestLapMs : null)).ToList();
        TimeSpan? timeLeft = _race.TimeLimit is { } limit ? Max(TimeSpan.Zero, limit - _race.ElapsedRaceTime) : null;
        int? lapsLeft = _race.LapLimit is { } laps and > 0 ? Math.Max(0, laps - leaderLaps) : null;
        // WHY (3 Dec 2026, final lookback): practice only. A qualifier's board is
        // ranked by laps then time (or the best run of laps), not by one best
        // lap, so best-lap order named the wrong driver there.
        return new AskRace(_race.IsPracticeMode ? AskRace.ByBestLap(order) : order, timeLeft, lapsLeft);
    }

    /// <summary>The race coming up and tonight's races, as a question sees them.</summary>
    private AskNight AskNightNow()
    {
        try
        {
            return AskNight.Of(NextRaces?.Invoke(), RacesTonight?.Invoke(), NameFor);
        }
        catch (Exception)
        {
            // A question still gets the race on track if the night can't be read.
            return AskNight.Empty;
        }
    }

    /// <summary>Tonight's drivers a name could mean: the race on track, then the grids coming up.</summary>
    private IReadOnlyList<AskEntry> AskEntriesNow()
    {
        var onTrack = RacingField(_race.GetOrderedStandings()).Select(s => s.TransponderId).ToList();
        var coming = (NextRaces?.Invoke() ?? Array.Empty<UpcomingRace>()).SelectMany(r => r.Grid);
        return onTrack.Select(t => new AskEntry(t, NameFor(t), null, true))
            .Concat(coming.Where(t => !onTrack.Contains(t, StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(t => new AskEntry(t, NameFor(t), null, false)))
            .Where(e => !string.IsNullOrWhiteSpace(e.Name))
            .ToList();
    }
}

/// <summary>How long asking may take, and how long an answer to the room may run.</summary>
internal static class AskTiming
{
    /// <summary>The longest the brain is waited for before saying it can't be reached.</summary>
    /// <remarks>Room for AskBrain's two legs of four seconds each; each leg also stops itself.</remarks>
    public static readonly TimeSpan BrainLimit = TimeSpan.FromSeconds(9);

    /// <summary>An asked answer to the room is one short sentence.</summary>
    public static readonly TimeSpan RoomLimit = TimeSpan.FromSeconds(6);
}
