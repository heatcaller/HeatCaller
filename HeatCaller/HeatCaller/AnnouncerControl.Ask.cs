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
    private readonly Button _btnAsk = new() { Text = "Ask", AutoSize = true };
    private readonly Label _lblAskAnswer = new() { AutoSize = true, UseMnemonic = false };
    private AskMemory? _askMemory;

    /// <summary>Asks the brain a question the fixed answers don't cover (AskBrain's two legs); null when there is no brain to ask.</summary>
    internal Func<string, AskRace, IReadOnlyList<AskEntry>, CancellationToken, Task<AskBrainAnswer>>? AskTheBrain { get; init; }

    /// <summary>The last answer and where it went, for tests.</summary>
    internal AskResult? LastAsk { get; private set; }

    /// <summary>The ask row, from BuildBoothCard.</summary>
    private Control BuildAskRow(Section card)
    {
        _textSize.Wear(_txtAsk, () => AppTheme.BodyFont);
        _textSize.Wear(_btnAsk, () => AppTheme.BodyFont);
        _textSize.Wear(_lblAskAnswer, () => AppTheme.BodyFont);
        _lblAskAnswer.ForeColor = AppTheme.TextMuted;

        _btnAsk.Click += async (_, _) => await AskAsync(_txtAsk.Text);
        _txtAsk.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await AskAsync(_txtAsk.Text);
            }
        };

        var row = new FieldRow();
        row.Add(null, _txtAsk, () => UiLayout.AtTextSize(320));
        row.Add(null, _btnAsk);
        BuildTalkback(row);
        card.Add(row, gapBelow: 0);
        card.Add(_lblAskAnswer);
        return row;
    }

    /// <summary>A question is being answered (the brain can take seconds).</summary>
    private bool _asking;

    /// <summary>
    /// Answers a question, typed or heard, and sends the answer where it may go.
    /// </summary>
    /// <param name="question">The words asked.</param>
    /// <param name="thrown">Asked on air ("HeatCaller, ..."), so the answer is for the room.</param>
    internal async Task<AskResult> AskAsync(string question, bool thrown = false)
    {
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
            var race = AskRaceNow();
            var entries = AskEntriesNow();
            var memory = _askMemory is { } m && m.StillFresh(nowUtc) ? m : null;

            var result = AskChain.Answer(question, race, entries, memory, _boothRole.Room, earReady, thrown: thrown);

            if (result.ForTheBrain)
            {
                var asked = race ?? new AskRace(Array.Empty<AskCar>(), null, null);
                result = await AskBrainAsync(question, asked, entries, earReady, result.AskedForRoom);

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

            result = Deliver(result, entries, earReady);
            LastAsk = result;
            _txtAsk.Clear();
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
    private AskResult Deliver(AskResult result, IReadOnlyList<AskEntry> entries, bool earReady)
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

        if (to == AskTo.Ear && Earpiece?.Answer(line) != true)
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
        return new AskRace(order, timeLeft, lapsLeft);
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
