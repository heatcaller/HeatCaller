namespace HeatCaller;

/// <summary>
/// Holding drivers' result alerts until a round's results are final (29 Nov
/// 2026, Asher: "results notification should only go out once the race
/// director has closed the provisional period ... and after the director
/// signs off on any changes"). The rule is ResultsFinal's; this reads the
/// stores for it, marks held races on the nights and result documents the
/// relay is sent, and sends them again the moment a round goes final - by
/// the window running out with its queries answered, or by Make Results
/// Final on Next Steps.
/// </summary>
public partial class MainForm
{
    /// <summary>Guards _heldSent, which the publish paths and the tick both touch.</summary>
    private readonly object _heldGate = new();

    /// <summary>
    /// The races the relay was last sent as held, by session id, with whose
    /// copy was held: a driver's transponder for their night, "" for the
    /// race's own result document. The tick sends each again once it is
    /// final, which is what sends the alert.
    /// </summary>
    private readonly Dictionary<string, HashSet<string>> _heldSent = new(StringComparer.Ordinal);

    /// <summary>
    /// The rounds this session has seen held, as ResultsFinal.Key. Only those
    /// get "results are now final" said: a round whose window ran out while
    /// the app was shut, found final at startup, is old news (stale calls
    /// are dropped, never said late).
    /// </summary>
    private readonly HashSet<string> _roundsSeenHeld = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Looks for held rounds that have gone final. Runs only while something is held.</summary>
    private System.Windows.Forms.Timer? _heldTick;

    /// <summary>How often the tick looks: a window running out is told to the phones within this.</summary>
    private const int HeldTickMs = 10_000;

    /// <summary>One class's say on a race: why it is held (or None), its window, the queries holding it, and when it went final.</summary>
    private readonly record struct ResultsHoldInfo(ResultsFinal.Hold Hold, ProtestWindow.RoundWindow? Window, int Queries, DateTime? FinalAt, string ClassName);

    /// <summary>
    /// Why <paramref name="race"/>'s result is held for one of its classes,
    /// or None. Anything with no window to wait for - a demo, a practice, a
    /// race with no round, a race of another night, no race day open - is
    /// None, so it alerts at once as it always did. Never throws.
    /// </summary>
    private ResultsHoldInfo ResultsHoldOf(SessionRecord race, string className)
    {
        var none = new ResultsHoldInfo(ResultsFinal.Hold.None, null, 0, null, className);

        try
        {
            if (race.RoundId is not { Length: > 0 } roundId
                || _rounds?.Get(roundId) is not { } round
                || _raceProgram is null
                || _raceEvents?.Active is not { IsLegacy: false } day)
            {
                return none;
            }

            var tonight = _raceEvents.ActiveRoundScope() is not { } scope || scope.Contains(round.Id);
            var classRounds = _raceProgram.ClassRoundsTonight(className);
            var queries = round.Kind is RoundKind.Qualifier or RoundKind.Main
                ? QueriesWaitingOn(ResultsFinal.RoundsOfWindow(round, classRounds), race)
                : 0;

            var minutes = _settings.ProtestMinutesFor(day);
            var timerOff = minutes <= 0 && !_settings.ResultsFinalByDirectorOnly;
            var decision = ResultsFinal.Decide(race, round, tonight, className, classRounds, _sessionHistory.Get,
                minutes, _settings.ResultsFinalByDirectorOnly, day.FinalResults, queries, DateTime.UtcNow);

            if (decision is { Key: { } heldKey } && ResultsFinal.CanMakeFinal(decision.Hold))
            {
                lock (_heldGate)
                {
                    _roundsSeenHeld.Add(heldKey);
                }
            }

            var finalAt = decision.FinalAt;

            if (decision is { JustWentFinal: true, Key: { } key, FinalAt: { } at, Window: { } window })
            {
                // Final by the timer just now: kept, so it stays final - and
                // said, if this session saw it held.
                bool seen;

                lock (_heldGate)
                {
                    seen = _roundsSeenHeld.Contains(key);
                }

                // Not seen held since the app opened: it went final while the
                // app was shut, at the window's time - so a relay told now
                // knows it is old news and alerts nobody (look-back, 29 Nov).
                if (!seen && window.ClosesAtUtc < at)
                {
                    at = window.ClosesAtUtc;
                }

                finalAt = at;

                // With no window, only a round held before the window was
                // turned off is kept final; everything else is sent as it
                // always was, with no final time - byte for byte as before.
                if (timerOff && !seen)
                {
                    return new ResultsHoldInfo(decision.Hold, decision.Window, queries, null, className);
                }

                NoteResultsFinal(day.Id, key, at, $"{className} {window.What}".Trim(), seen ? ResultsFinal.FinalAnnouncement(className, window) : null);
            }

            return new ResultsHoldInfo(decision.Hold, decision.Window, queries, finalAt, className);
        }
        catch (Exception ex)
        {
            OnClientRawMessage($"[relay] Could not tell whether a result is final: {ex.Message}");
            return none;
        }
    }

    /// <summary>The queries still waiting at the desk about any race of a window's rounds.</summary>
    private int QueriesWaitingOn(IReadOnlyList<RoundDefinition> rounds, SessionRecord race)
    {
        if (_driverRequests is null)
        {
            return 0;
        }

        var races = rounds
            .Where(r => r.IsRecorded && r.LinkedSessionId is { Length: > 0 })
            .Select(r => r.LinkedSessionId!)
            .Append(race.Id)
            .ToHashSet(StringComparer.Ordinal);

        return _driverRequests.Waiting.Count(r => r.Kind == DriverAsk.Query && races.Contains(r.Text("race")));
    }

    /// <summary>Keeps a round final on its race day, on this thread: the store is the window's.</summary>
    private void NoteResultsFinal(string dayId, string key, DateTime atUtc, string words, string? announcement)
    {
        void Note()
        {
            if (_raceEvents?.Get(dayId) is { } day && day.FinalResults.TryAdd(key, atUtc))
            {
                _raceEvents.Save();
                OnClientRawMessage($"{AppTime.LogStampNow()}  [program] {words} results are final - drivers' result alerts can go.");

                // Asked for on 29 Nov 2026: the room hears it too.
                if (announcement is not null)
                {
                    _announcer?.SpeakReminder(announcement, showOnScreens: true, onAir: "Notice");
                }
            }
        }

        if (InvokeRequired)
        {
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(Note);
            }
        }
        else
        {
            Note();
        }
    }

    /// <summary>
    /// A race's hold for one driver - their own class's window - or, with no
    /// driver, for its result document: held while any class in it is.
    /// </summary>
    private ResultsHoldInfo ResultsHoldFor(SessionRecord race, string? who)
    {
        if (race.RoundId is not { Length: > 0 } roundId || _rounds?.Get(roundId) is not { } round)
        {
            return new ResultsHoldInfo(ResultsFinal.Hold.None, null, 0, null, string.Empty);
        }

        if (who is not null)
        {
            return ResultsHoldOf(race, MixedHeats.ClassOfDriver(round, who, _profiles));
        }

        var all = MixedHeats.ClassesOf(round).Select(c => ResultsHoldOf(race, c)).ToList();

        if (all.Count == 0)
        {
            return ResultsHoldOf(race, string.Empty);
        }

        var held = all.FirstOrDefault(i => i.Hold != ResultsFinal.Hold.None);

        return held.Hold != ResultsFinal.Hold.None
            ? held
            : all[0] with { FinalAt = all.Select(i => i.FinalAt).Max() };
    }

    /// <summary>Remembers that the relay was sent this race held, for this copy, and starts the tick.</summary>
    private void NoteHeldSent(string sessionId, string copy)
    {
        lock (_heldGate)
        {
            if (!_heldSent.TryGetValue(sessionId, out var copies))
            {
                _heldSent[sessionId] = copies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            copies.Add(copy);
        }

        void Start()
        {
            if (_heldTick is null)
            {
                _heldTick = new System.Windows.Forms.Timer { Interval = HeldTickMs };
                _heldTick.Tick += (_, _) => SendWhatWentFinal();
                Disposed += (_, _) => _heldTick?.Dispose();
            }

            _heldTick.Start();
        }

        if (InvokeRequired)
        {
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(Start);
            }
        }
        else
        {
            Start();
        }
    }

    /// <summary>The hold marks for a driver's night: each race held while their class's round is.</summary>
    private IReadOnlyList<NightRace> WithResultHolds(string who, IReadOnlyList<NightRace> races)
    {
        if (races.Count == 0)
        {
            return races;
        }

        try
        {
            return races.Select(race =>
            {
                if (race.Kind is not null || _sessionHistory.Get(race.Sid) is not { } session)
                {
                    return race;
                }

                var info = ResultsHoldFor(session, who);

                if (info.Hold != ResultsFinal.Hold.None)
                {
                    NoteHeldSent(session.Id, who);
                    return race with { Held = true };
                }

                return info.FinalAt is { } at ? race with { FinalAt = at.ToString("o") } : race;
            }).ToList();
        }
        catch (Exception ex)
        {
            OnClientRawMessage($"[relay] A driver's night went without its result holds: {ex.Message}");
            return races;
        }
    }

    /// <summary>The result document's hold mark and final time, as (held, finalAt) - both null for a race with nothing to wait for.</summary>
    private (bool? Held, string? FinalAt) ResultDocumentHold(SessionRecord session)
    {
        var info = ResultsHoldFor(session, null);

        if (info.Hold != ResultsFinal.Hold.None)
        {
            NoteHeldSent(session.Id, string.Empty);
            return (true, null);
        }

        return (null, info.FinalAt?.ToString("o"));
    }

    /// <summary>
    /// The tick: every race the relay was sent held is looked at again, and
    /// any copy now final is sent again - which is what sends the alert.
    /// Next Steps' strip is brought up to date too.
    /// </summary>
    private void SendWhatWentFinal()
    {
        try
        {
            List<(string Sid, string[] Copies)> held;

            lock (_heldGate)
            {
                held = _heldSent.Select(p => (p.Key, p.Value.ToArray())).ToList();
            }

            var results = new List<SessionRecord>();
            var drivers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (sid, copies) in held)
            {
                var session = _sessionHistory.Get(sid);
                var final = new List<string>();

                foreach (var copy in copies)
                {
                    if (session is null || ResultsHoldFor(session, copy.Length == 0 ? null : copy).Hold == ResultsFinal.Hold.None)
                    {
                        final.Add(copy);

                        if (session is not null)
                        {
                            if (copy.Length == 0)
                            {
                                results.Add(session);
                            }
                            else
                            {
                                drivers.Add(copy);
                            }
                        }
                    }
                }

                lock (_heldGate)
                {
                    if (_heldSent.TryGetValue(sid, out var still))
                    {
                        still.ExceptWith(final);

                        if (still.Count == 0)
                        {
                            _heldSent.Remove(sid);
                        }
                    }
                }
            }

            foreach (var session in results)
            {
                PublishSessionToRelay(session);
            }

            if (drivers.Count > 0)
            {
                PublishNightsFor(drivers);
            }

            lock (_heldGate)
            {
                if (_heldSent.Count == 0)
                {
                    _heldTick?.Stop();
                }
            }

            _todayControl?.RefreshHeldResults();
        }
        catch (Exception ex)
        {
            OnClientRawMessage($"[relay] Could not send the results that went final: {ex.Message}");
        }
    }

    /// <summary>The rounds held right now that the director can make final, for Next Steps' strip.</summary>
    private IReadOnlyList<ResultsFinal.Held> HeldResultsNow()
    {
        try
        {
            HashSet<string> sids;

            lock (_heldGate)
            {
                sids = _heldSent.Keys.ToHashSet(StringComparer.Ordinal);
            }

            // And tonight's own races (look-back, 29 Nov 2026): what was held
            // lives only in memory, refilled by sending to the relay - so after
            // a restart with no relay the strip was empty, and a director-only
            // round could never be made final. Each one found held is watched
            // from then on, so the tick sends - and says - it once final.
            if (_raceEvents?.ActiveRoundScope() is { } scope)
            {
                foreach (var round in _rounds.All.Where(r => r.Kind is RoundKind.Qualifier or RoundKind.Main && r.IsRecorded && scope.Contains(r.Id)))
                {
                    if (round.LinkedSessionId is { Length: > 0 } linked && !sids.Contains(linked)
                        && _sessionHistory.Get(linked) is { } session
                        && ResultsHoldFor(session, null).Hold != ResultsFinal.Hold.None)
                    {
                        sids.Add(linked);
                        NoteHeldSent(linked, string.Empty);
                    }
                }
            }

            var held = new List<ResultsFinal.Held>();

            foreach (var sid in sids)
            {
                if (_sessionHistory.Get(sid) is not { RoundId: { Length: > 0 } roundId } session || _rounds?.Get(roundId) is not { } round)
                {
                    continue;
                }

                foreach (var className in MixedHeats.ClassesOf(round).DefaultIfEmpty(string.Empty))
                {
                    var info = ResultsHoldOf(session, className);

                    if (info.Window is { } window && ResultsFinal.CanMakeFinal(info.Hold))
                    {
                        held.Add(new ResultsFinal.Held(className, window, info.Hold, info.Queries));
                    }
                }
            }

            return ResultsFinal.StripOrder(held, DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            OnClientRawMessage($"[program] Could not list the results waiting to go final: {ex.Message}");
            return Array.Empty<ResultsFinal.Held>();
        }
    }

    /// <summary>Make Results Final: the director's say-so, kept on the race day, and the held alerts sent at once.</summary>
    private void MakeResultsFinal(ResultsFinal.Held held)
    {
        if (_raceEvents?.Active is not { IsLegacy: false } day)
        {
            return;
        }

        NoteResultsFinal(day.Id, held.Key, DateTime.UtcNow, $"{held.ClassName} {held.Window.What}".Trim(), ResultsFinal.FinalAnnouncement(held.ClassName, held.Window));
        SendWhatWentFinal();
    }
}
