namespace HeatCaller;

/// <summary>
/// RACE VIDEO ON YOUTUBE (14 Nov 2026, plans/race-video-access-plan.md).
/// Tonight's stream (StreamTonight) is kept here and watched through OBS's
/// WebSocket (ObsLink); the publisher sends it to the relay as the private
/// "stream" document, from which the relay works out each race's moment in
/// the club's YouTube video. The Club Website page's Race video card reads
/// and edits it through RelaySettingsControl.Stream and .Obs.
/// </summary>
public sealed partial class MainForm
{
    private StreamTonight? _streamTonight;
    private ObsLink? _obsLink;

    partial void WireRaceVideo()
    {
        _streamTonight = new StreamTonight(StreamTonight.DefaultPath);
        _obsLink = new ObsLink(() => _settings, _streamTonight, line => OnClientRawMessage($"{AppTime.LogStampNow()}  {line}"));
        _obsLink.Start();
        StartObsWithHeatCaller();

        // Switch OBS scenes with the race (stream overlay plan 6.1): only
        // when the club turned it on, never for practice or a demo, and the
        // scene for each part of the night as the club named it.
        _race.StateChanged += state =>
        {
            // WHY (28 Nov 2026, stream setup plan P8): not while the Stream
            // page holds OBS on Be right back - the next race state used to
            // take the stream straight back to a frozen camera.
            if (ObsScenes.ToSend(_settings, state, _race.IsPracticeMode, _race.IsDemoMode, _streamFlow?.BeRightBack == true) is { Length: > 0 } scene)
            {
                _obsLink?.SwitchTo(scene);
                _streamFlow?.RaceSceneAsked();
            }
        };

        // WHY (30 Nov 2026, asked by Asher after bug hunt 26): a scene asked
        // for while the OBS link was down was lost, and OBS stayed on the old
        // one until the next change of race state. When the link comes back
        // after missing one, OBS is asked for the scene the race is at now,
        // by the same rule - so never while Be right back is held.
        _obsLink.SceneOnReconnect = () =>
            ObsScenes.ToSend(_settings, _race.State, _race.IsPracticeMode, _race.IsDemoMode, _streamFlow?.BeRightBack == true);

        // Bug hunt 27 lookback (30 Nov 2026): what the night wants now wins over a stale opening or closing scene.
        _obsLink.TopTailOnReconnect = () => _streamFlow?.TopTailWanted;
        RelaySettingsControl.Stream = _streamTonight;
        RelaySettingsControl.Obs = _obsLink;
        RelaySettingsControl.DeadVideos = () => _relayPublisher.DeadVideos;
        RelaySettingsControl.RacesTonight = VideoRacesTonight;

        // A driver's "ask the club to hide this video", approved on the
        // Driver Requests window (V6): that race's video goes everywhere at
        // once, the next time the stream document is sent.
        if (_driverRequestDesk is { } desk)
        {
            desk.HideRaceVideo = sid => _streamTonight?.SetRaceHidden(sid, hidden: true);
        }
        FormClosed += (_, _) => _obsLink?.Dispose();
    }

    /// <summary>
    /// "Start OBS with HeatCaller" (29 Nov 2026, Asher): OBS opens as
    /// HeatCaller does, and the link connects as soon as it answers. Quietly
    /// does nothing when OBS is open already, isn't installed, or is on
    /// another PC - the Stream page's light says which.
    /// </summary>
    private void StartObsWithHeatCaller()
    {
        if (!_settings.StartObsWithHeatCaller)
        {
            return;
        }

        var exe = ObsLauncher.FindOnThisPc();
        if (ObsLauncher.ShouldStartWithHeatCaller(
                _settings.StartObsWithHeatCaller,
                _settings.VideoEnabled,
                ObsHost.IsThisPc(_settings.VideoObsHost),
                ObsLauncher.IsRunning(),
                exe)
            && ObsLauncher.Start(exe!) is null)
        {
            OnClientRawMessage($"{AppTime.LogStampNow()}  [video] Started OBS with HeatCaller ({exe}).");
            _obsLink?.TryNow();
        }
    }

    /// <summary>The "stream" document: tonight's pieces, and the races hidden or with a junior in them.</summary>
    private string StreamDocument()
    {
        var stream = _streamTonight ?? new StreamTonight();

        // WHY (30 Nov 2026, bug hunt 26 #11): the night was let go BEFORE the
        // document was built, so when the last piece's end and the night
        // being over fell between two sends (a stream stopped just before
        // 6am, or one that ended in a later race night than it began), the
        // relay got an empty document and never heard the piece had ended:
        // it kept the piece open, later races could get a Watch button into
        // the old video, and "Videos from tonight are up" never went. Now the
        // document is built first, with the end in it, and the night is let
        // go after; that raises the stream's version, so the empty document
        // follows on the next tick.
        //
        // WHY (30 Nov 2026, bug hunt 26 #11, lookback): the night is held
        // half an hour so the end is sent, and that was counted from the
        // piece's end time. YouTube can say a broadcast ended hours ago, so
        // the half hour was over already: this very call built the document
        // with the end and let the night go, and the empty document on the
        // next tick replaced the first if it had not gone yet. Saying the
        // document has just been built counts the half hour from now for
        // anything changed since the last one.
        var document = stream.Document(_settings, JuniorRacesToday());
        stream.ForgetEarlierNight(DateTime.UtcNow, documentBuilt: true);
        return document;
    }

    /// <summary>
    /// For the closing checklist (look-back, 14 Nov 2026): tonight's stream
    /// pieces still without a YouTube link, and links YouTube refused. Null
    /// when race video is off or nothing was streamed.
    /// </summary>
    private NightClose.VideoLeft? VideoLeftTonight()
    {
        // WHY (30 Nov 2026, bug hunt 26 #11): this called ForgetEarlierNight,
        // which could let a night go before its last piece's end had been
        // sent to the relay. It now only looks; StreamDocument lets go. With
        // publishing off nothing is ever sent, so it lets go here as before.
        if (!_settings.RelayEnabled)
        {
            _streamTonight?.ForgetEarlierNight(DateTime.UtcNow);
        }

        var pieces = _streamTonight?.PiecesTonight(DateTime.UtcNow) ?? Array.Empty<StreamTonight.Piece>();

        if (!_settings.VideoEnabled || pieces.Count == 0)
        {
            return null;
        }

        var dead = _relayPublisher.DeadVideos;
        return new NightClose.VideoLeft(
            StreamTonight.UnlinkedAtClose(pieces),
            pieces.Count(p => !p.Hidden && p.VideoId.Length > 0 && dead.Contains(p.VideoId)));
    }

    /// <summary>Tonight's races (the last 20 hours), newest first, for the Race video card's "Hide races..." (V6).</summary>
    private IReadOnlyList<(string Id, string Label)> VideoRacesTonight()
    {
        var since = DateTime.UtcNow.AddHours(-20);
        return _sessionHistory.SavedView().Saved
            .Where(s => s.StartedAtUtc >= since)
            .OrderByDescending(s => s.StartedAtUtc)
            .Select(s => (s.Id, $"{AppTime.TimeOfDay(s.StartedAtUtc.ToLocalTime())}  {(string.IsNullOrWhiteSpace(s.Label) ? "Race" : s.Label.Trim())}"))
            .ToList();
    }

    /// <summary>
    /// Today's races with a junior in them, by session id - the relay never
    /// shows these on public results (Asher, 14 Nov 2026: "juniors stay on
    /// their own night"). From the profiles' own junior flag (the guardian's
    /// waiver), never a name - and every race with a club rental in it.
    /// </summary>
    private IEnumerable<string> JuniorRacesToday()
    {
        // As far back as the pieces held (bug hunt 19, #10): a junior race
        // that dropped out here would be dropped from the night's copy too.
        var since = _streamTonight?.JuniorsSinceUtc(DateTime.UtcNow) ?? DateTime.UtcNow.AddHours(-20);

        foreach (var session in _sessionHistory.SavedView().Saved.Where(s => s.StartedAtUtc >= since))
        {
            // A rental counts too (bug hunt 20): it is lent by name only, so
            // nothing says whether the renter is a junior.
            if (StreamTonight.HasJuniorOrRental(session.Results.Select(r => r.Transponder), _profiles.GetForAnyThread, _rentals.IsRental))
            {
                yield return session.Id;
            }
        }
    }
}
