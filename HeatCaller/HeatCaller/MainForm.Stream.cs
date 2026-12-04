using System.Runtime.CompilerServices;

namespace HeatCaller;

/// <summary>
/// THE STREAM PAGE'S WIRING (28 Nov 2026, stream setup plan S1). The page
/// (StreamPageControl) only draws; this works out what its six lights are
/// from the parts that know - the OBS link, tonight's pieces, the phone
/// pages server, the relay - and answers its buttons.
/// </summary>
public sealed partial class MainForm
{
    private readonly Panel pageStream = new();
    private StreamPageControl? _streamPage;
    private Section? _raceVideoCard;
    private RelaySettingsControl? _clubWebsite;

    private void BuildStreamPage()
    {
        ConfigurePage(pageStream);
        pageStream.Dock = DockStyle.Fill;
        pageStream.BackColor = AppTheme.Background;
        pageStream.Visible = false;

        var page = new StreamPageControl { InputSource = StreamInput };
        page.FixRequested += fix =>
        {
            // Phase 0 (3 Dec 2026): every fix pressed, a row's, a step's or the guide's.
            StreamJournal.Note($"Pressed: {StreamPageControl.FixWords(fix)} (fix {fix}).");
            // WHY (30 Nov 2026, bug hunt 25 #15, open items): a row's Set up
            // OBS, Lower the quality, club's stream key or Go live pressed
            // while Go live (or other long work) still ran was written down
            // as a fix tried, though it is turned away now and nothing is
            // tried. OnStreamFix still gets the press, and says what to wait for.
            if (!StreamPageLayout.FixHeld(_streamMainRunning, fix))
            {
                page.Problems.Fixing(RowOf(fix), StreamPageControl.FixWords(fix));
            }

            OnStreamFix(fix);
        };
        _streamPage = page;

        // The rows' settings (MainForm.StreamSetup), then Race video as Drivers' phones.
        BuildStreamCards(page);

        if (_raceVideoCard is { } card)
        {
            card.Padding = Padding.Empty;
            page.HostRow(StreamPageLayout.Row.Phones, card);
        }

        // Plan section 12: the scene names by hand, under Camera and OBS's Advanced.
        if (_clubWebsite?.SceneGrid is { } scenes)
        {
            _obsAdvanced.Add(scenes, gapBelow: 0);
        }

        page.Finish();
        pageStream.Controls.Add(page);
        _streamPage = page;

        _streamWatch = Task.Run(() => WatchStreamAsync(_streamWatchStop.Token));
        FormClosed += (_, _) => _streamWatchStop.Cancel();
    }

    // --- What the laptop asks YouTube and the relay about tonight's stream (S4.2, S4.5, S4.8) ---

    private readonly CancellationTokenSource _streamWatchStop = new();
    private Task? _streamWatch;
    private readonly HttpClient _oembedHttp = YouTubeOEmbed.NewClient();
    private readonly HttpClient _relayLiveHttp = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>The video the laptop last asked YouTube about, and YouTube's answer.</summary>
    private volatile string _checkedVideo = string.Empty;
    private volatile StrongBox<YouTubeVerdict?> _checkedVerdict = new(null);
    private DateTime _checkedUtc;

    /// <summary>What the relay's video/live last answered, and when; null until asked.</summary>
    private volatile string? _relayLiveVideo;
    private DateTime? _relayLiveAskedUtc;
    private DateTime _relayLiveNextUtc;

    /// <summary>Whether the relay's video/live last said its live video is open-only (S4.3).</summary>
    private volatile bool _relayLiveOpenOnly;

    /// <summary>When each refused video was last asked about with videos.list (S4.3). Only the watch's own thread uses it.</summary>
    private readonly Dictionary<string, DateTime> _openOnYouTubeAsked = new(StringComparer.Ordinal);

    /// <summary>When the open piece's video was last asked about with videos.list (ended or not).</summary>
    private DateTime _endCheckNextUtc;

    /// <summary>
    /// The video YouTube ended while OBS kept sending, and when. Only while
    /// that is still how things stand: YouTubeEndedRemembered says, the
    /// one-second tick and a Stop here clear it (bug hunt 26 #17).
    /// </summary>
    private (string Video, DateTime EndedUtc)? _ytEnded;

    /// <summary>
    /// YouTube ended the open piece's video. While OBS still sends, that piece
    /// ends then and a new one starts, with no video yet, so phones stop being
    /// sent to the ended one; Go live makes a new broadcast and the new piece
    /// takes it. Said once in the console.
    /// </summary>
    /// <remarks>
    /// WHY (29 Nov 2026, bug hunt 25 #12, #14, #17): this acted on the video's
    /// id and OBS's last "streaming" alone. HeatCaller's own Stop, a link to
    /// an earlier stream pasted into the open piece, and an OBS that had gone
    /// for the night were all taken for YouTube ending tonight's broadcast
    /// while OBS kept sending. StreamNightRules.WhenYouTubeEnded now decides,
    /// from the open piece as it stands on this thread, and
    /// <paramref name="endedUtc"/> is on this laptop's clock.
    /// </remarks>
    private void OnYouTubeEnded(string video, DateTime endedUtc)
    {
        if (_streamTonight is not { } tonight)
        {
            return;
        }

        var open = tonight.Pieces.LastOrDefault(p => p.EndedUtc is null);
        var obs = _obsLink?.Status ?? ObsStatus.Off;
        var step = StreamNightRules.WhenYouTubeEnded(
            video, endedUtc, open?.VideoId, open?.StartedUtc, _ytEnded?.Video,
            _streamFlow?.StoppedHere(video) == true, obs.Connected && obs.Streaming, DateTime.UtcNow);

        if (step == StreamNightRules.EndedStep.Nothing)
        {
            return;
        }

        _ytEnded = (video, endedUtc);

        // Before the pieces change: the new, empty piece must not be joined
        // back onto the video that has just ended (bug hunt 25 #16).
        _streamFlow?.NoteYouTubeEnded(video);
        tonight.Stopped(endedUtc);

        if (step == StreamNightRules.EndedStep.EndPieceAndStartNew)
        {
            tonight.Started(endedUtc);
        }

        OnClientRawMessage($"{AppTime.LogStampNow()}  [youtube] YouTube ended tonight's broadcast ({video}) at {AppTime.TimeOfDay(endedUtc.ToLocalTime())}"
            + (step == StreamNightRules.EndedStep.EndPieceAndStartNew ? " while OBS kept sending." : "; OBS was not sending, so tonight's stream has ended."));
    }

    /// <summary>Asks for a check of the open piece's link on the next pass (Check again).</summary>
    private void CheckStreamLinkNow()
    {
        _checkedUtc = DateTime.MinValue;
        _relayLiveNextUtc = DateTime.MinValue;
    }

    /// <summary>
    /// WHY (28 Nov 2026, stream setup plan S4.2 and S4.8): on 16 Nov a pasted
    /// link YouTube wouldn't embed was only found out by the relay's next
    /// look, and the director by a phone with no button. The laptop now asks
    /// YouTube itself the moment a piece gets its link (and every two minutes
    /// while it isn't playable), tells the relay to look again when YouTube
    /// says yes, and asks the relay's own video/live every 30 s while a piece
    /// is open, so the phones light says what phones really see.
    /// Off the UI thread and never touching timing; every failure is "not known".
    /// </summary>
    private async Task WatchStreamAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(3), token);
                var now = DateTime.UtcNow;
                var open = _streamTonight?.Pieces.LastOrDefault(p => p.EndedUtc is null);

                // WHY (28 Nov 2026, stream setup plan S4.3, decision 5): signed
                // in, ask YouTube itself whether a refused video plays on
                // YouTube's own site, so phones get Open in YouTube at this
                // race rather than nothing. Before the open-piece check, so an
                // ended piece's video is marked and cleared too.
                if (_settings.VideoEnabled && TierTwo && _ytApi is { } api && _streamTonight is { } tonight && !_ytHttp.Guard.QuotaGone)
                {
                    await StreamOpenOnYouTube.CheckAsync(api, tonight, LinkCheckFor, _openOnYouTubeAsked, now, token);
                }

                // WHY (29 Nov 2026, Asher: "it still says starting soon on the app
                // and links"): YouTube ended tonight's broadcast while OBS kept
                // sending, and HeatCaller, restarted after, let go of it without a
                // word. Signed in, it asks YouTube once a minute whether the open
                // piece's video has ended (one unit of the day's allowance).
                if (_settings.VideoEnabled && TierTwo && _ytApi is { } endApi && open is { VideoId.Length: > 0 } piece
                    && now >= _endCheckNextUtc && !_ytHttp.Guard.QuotaGone)
                {
                    _endCheckNextUtc = now.AddMinutes(1);

                    // WHY (29 Nov 2026, bug hunt 25 #13): this call was bare,
                    // and a YouTube call that fails throws YouTubeException,
                    // which the loop below did not catch - one Wi-Fi blip
                    // ended this watch until HeatCaller was restarted.
                    // EndedAtAsync answers "not known" instead, so the rest of
                    // this pass (the link check, the relay's answer) still runs.
                    if (await StreamNightRules.EndedAtAsync(endApi, piece.VideoId, token) is { } endedAt)
                    {
                        var video = piece.VideoId;
                        StreamPost(() => OnYouTubeEnded(video, endedAt));
                    }
                }

                if (!_settings.VideoEnabled || open is null)
                {
                    _relayLiveVideo = null;
                    continue;
                }

                if (open.VideoId is { Length: > 0 } id)
                {
                    // WHY (1 Dec 2026, bug hunt 31 N6): once Playable, never
                    // due again, so one ask to the relay lost to a full upload
                    // left phones without the fixed video for the night, and
                    // Check again did nothing. Due also while the relay still
                    // counts it refused, every two minutes, and so on Check again.
                    var due = StreamWiring.LinkCheckDue(id, _checkedVideo, _checkedVerdict.Value, _relayPublisher.DeadVideos.Contains(id), now - _checkedUtc);

                    if (due)
                    {
                        _checkedUtc = now;
                        var verdict = await YouTubeOEmbed.CheckAsync(_oembedHttp, id, token);
                        _checkedVideo = id;
                        _checkedVerdict = new StrongBox<YouTubeVerdict?>(verdict);

                        if (verdict == YouTubeVerdict.Playable && _relayPublisher.DeadVideos.Contains(id))
                        {
                            await _relayPublisher.AskRelayToCheckVideoAgainAsync(id, verdict, token);
                        }
                    }
                }

                // WHY (28 Nov 2026, stream setup plan S6, L23): the relay shows
                // a test piece only to its token, so without it Test the
                // stream could never see its own picture reach the phones.
                // Asked every 5 s while testing, so the test takes a minute.
                var testToken = open.Test ? _streamTonight?.TestToken : null;

                if (_settings.RelayEnabled && now >= _relayLiveNextUtc
                    && StreamWiring.RelayLiveAddress(_settings.RelayBaseUrl, _settings.RelayClub, testToken) is { } address)
                {
                    _relayLiveNextUtc = now.AddSeconds(_streamFlow?.Testing == true ? 5 : 30);
                    using var answer = await _relayLiveHttp.GetAsync(address, token);

                    if (answer.IsSuccessStatusCode)
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(await answer.Content.ReadAsStringAsync(token));
                        _relayLiveVideo = doc.RootElement.TryGetProperty("live", out var live) && live.ValueKind == System.Text.Json.JsonValueKind.String
                            ? live.GetString() ?? string.Empty
                            : string.Empty;
                        _relayLiveOpenOnly = doc.RootElement.TryGetProperty("openOnly", out var only) && only.ValueKind == System.Text.Json.JsonValueKind.True;
                        _relayLiveAskedUtc = DateTime.UtcNow;
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (StreamNightRules.WatchCarriesOnAfter(ex))
            {
                // Not known this time; the next pass asks again. (Bug hunt 25
                // #13: a failed YouTube call is one of these too, and must
                // never end the watch.)
            }
        }
    }

    /// <summary>What the laptop's own check found for <paramref name="videoId"/>, as StreamChain's kinds.</summary>
    private StreamChain.VideoCheck LinkCheckFor(string videoId)
    {
        if (videoId.Length == 0)
        {
            return StreamChain.VideoCheck.NotAsked;
        }

        if (videoId == _checkedVideo && _checkedVerdict.Value is { } verdict)
        {
            return verdict switch
            {
                YouTubeVerdict.Playable => StreamChain.VideoCheck.Playable,
                YouTubeVerdict.Refused => StreamChain.VideoCheck.Refused,
                _ => StreamChain.VideoCheck.CouldNotAsk,
            };
        }

        return _relayPublisher.DeadVideos.Contains(videoId) ? StreamChain.VideoCheck.Refused : StreamChain.VideoCheck.NotAsked;
    }

    /// <summary>What the OBS link's State says, as StreamChain's kinds.</summary>
    internal static StreamChain.ObsState ObsStateOf(string? state) => state switch
    {
        null or "" or "off" => StreamChain.ObsState.Off,
        "connecting" => StreamChain.ObsState.Connecting,
        "connected" => StreamChain.ObsState.Connected,
        "streaming" => StreamChain.ObsState.Streaming,
        var s when s.Contains("password", StringComparison.OrdinalIgnoreCase) => StreamChain.ObsState.PasswordRefused,
        var s when s.Contains("refused", StringComparison.OrdinalIgnoreCase) && !s.Contains("password", StringComparison.OrdinalIgnoreCase) => StreamChain.ObsState.Refused,
        var s when s.Contains("can't reach", StringComparison.OrdinalIgnoreCase) || s.Contains("no route", StringComparison.OrdinalIgnoreCase) => StreamChain.ObsState.NoRoute,
        var s when s.Contains("too old", StringComparison.OrdinalIgnoreCase) => StreamChain.ObsState.TooOld,
        _ => StreamChain.ObsState.NotAnswering,
    };

    /// <summary>
    /// Since when nothing has taken the stream sound while OBS streams, as
    /// UTC ticks; 0 while something is, or it doesn't matter. Kept by the
    /// one-second tick (NoteSoundListeners), read wherever the lights are.
    /// </summary>
    private long _soundUntakenSinceTicks;

    /// <summary>
    /// The one-second tick's part of the Sound light (bug hunt 25 #19):
    /// notes when OBS, streaming, stopped taking HeatCaller's stream sound.
    /// </summary>
    private void NoteSoundListeners(bool obsStreaming, DateTime nowUtc)
    {
        var mix = StreamMix.Current;
        var untaken = obsStreaming && _settings.StreamMixEnabled && mix?.Running == true && mix.Reading().Listeners == 0;

        if (!untaken)
        {
            Interlocked.Exchange(ref _soundUntakenSinceTicks, 0);
        }
        else
        {
            Interlocked.CompareExchange(ref _soundUntakenSinceTicks, nowUtc.Ticks, 0);
        }
    }

    /// <summary>What the Sound light is told about who is taking the stream sound (StreamChain.SoundListenersToSay).</summary>
    private int? SoundListenersNow(DateTime nowUtc)
    {
        var mix = StreamMix.Current;
        var running = _settings.StreamMixEnabled && mix?.Running == true;
        var since = Interlocked.Read(ref _soundUntakenSinceTicks);

        return StreamChain.SoundListenersToSay(
            running,
            running ? mix!.Reading().Listeners : 0,
            since == 0 ? (DateTime?)null : new DateTime(since, DateTimeKind.Utc),
            nowUtc);
    }

    /// <summary>Everything the Stream page's lights are worked out from, now.</summary>
    private StreamChain.Input StreamInput()
    {
        var now = DateTime.UtcNow;
        var pieces = _streamTonight?.Pieces ?? Array.Empty<StreamTonight.Piece>();
        var open = pieces.LastOrDefault(p => p.EndedUtc is null);
        var host = (_settings.VideoObsHost ?? string.Empty).Trim();
        var obs = _obsLink?.Status ?? ObsStatus.Off;
        var night = _streamFlow?.Night;
        var signedIn = TierTwo;
        var reach = ReachSnapshot();

        return new StreamChain.Input
        {
            NowUtc = now,
            VideoOn = _settings.VideoEnabled,
            Obs = StreamWiring.ObsStateFor(_obsLink?.State, _obsLink?.Problem ?? ObsProblem.None),
            ObsHost = host.Length > 0 ? host : "localhost",
            ObsPort = _settings.VideoObsPort,
            ObsOnThisPc = ObsHost.IsThisPc(host),
            ObsVersion = obs.ObsVersion ?? string.Empty,
            // WHY (28 Nov 2026, stream setup plan S3): set up means
            // HeatCaller's own scene collection is in OBS, as the once-a-minute
            // look found; until the first look, the scene switching tick.
            ObsSetUp = _obsCollectionKnown ? _obsHasCollection : _settings.ObsSwitchScenes,

            // WHY (30 Nov 2026, bug hunt 26 #2 and #3, lookback): a part
            // missing from HeatCaller's scenes read as "not set up" and the
            // light said OBS had none of HeatCaller's scenes, camera or
            // graphics. What the once-a-minute look found missing is passed
            // on, so the light names it.
            ObsMissing = _obsMissingWords,
            // 30 Nov 2026 (asked by Asher after bug hunt 26): an unplugged camera isn't in the Camera box, so its name comes from the camera watch.
            CameraName = StreamNightRules.CameraNameToSay(_cameraName, _cameraUnplugged, _cameraAwayName),
            Picture = (StreamChain.Picture)_cameraPicture,
            SkippedFramesPercent = _skippedPercent,
            WebServerRunning = _webServer.IsRunning,
            WebPort = WebPortNow,

            // 1 Dec 2026 (NetworkReach): what keeps OBS on another PC from this laptop's graphics and sound.
            Reach = reach is null ? NetworkReach.Verdict.NotKnown : NetworkReach.For(reach),
            ReachSure = reach?.FacingSure != false,

            // S2.9: only matters with OBS on another PC; asked once a minute at most.
            NetworkIsPublic = ObsHost.IsThisPc(host) ? null : NetworkProfile.ConnectedNetworkIsPublic(),

            // Start OBS (29 Nov 2026): only looked at with OBS meant to be on this laptop.
            ObsRunningHere = ObsHost.IsThisPc(host) && _settings.VideoEnabled ? ObsLauncher.IsRunning() : null,
            ObsInstalledHere = ObsHost.IsThisPc(host) && _settings.VideoEnabled && ObsLauncher.FindOnThisPc() is not null,
            CameraMissing = _cameraSourceEmpty && (_obsLink?.Status.Connected == true),

            // 30 Nov 2026 (the pulled cord): the camera's plug and OBS's pictures of it, and OBS giving up on YouTube.
            CameraUnplugged = _cameraUnplugged && (_obsLink?.Status.Connected == true),

            // 30 Nov 2026 (asked by Asher after bug hunt 26): what Find cameras could put in an unplugged camera's place, so the light offers it only then.
            OtherCamera = _cameraUnplugged && (_obsLink?.Status.Connected == true) ? _cameraOther : null,
            CameraShotsFailing = StreamWiring.CameraShotsFailing(_cameraShotsFailed) && (_obsLink?.Status.Connected == true),

            // 30 Nov 2026 (Asher, with Elgato Studio holding the Facecam): the app that may be holding the camera.
            CameraHeldBy = _obsLink?.Status.Connected == true ? _cameraHeldBy : string.Empty,
            ObsGaveUpUtc = _obsLink?.Status.GaveUpUtc,

            // S4.10: how long the laptop's last post to the relay took.
            RelayPostSeconds = double.IsNaN(_relayPublisher.LastPostSeconds) ? null : _relayPublisher.LastPostSeconds,

            // OBS to YouTube (S3.6, S4.1): between OBS's own snapshots.
            ObsTakesDesktopAudio = _obsTakesDesktopAudio,
            ObsReconnecting = obs.Reconnecting,
            Congestion = obs.Congestion,
            BitrateKbps = obs.Streaming ? _bitrateKbps : 0,
            ObsOnOwnYouTubeAccount = _obsOwnYouTube,

            // YouTube, Tier 2 (S5).
            SignedInToYouTube = signedIn,
            BroadcastState = signedIn ? night?.Broadcast?.LifeCycleStatus ?? string.Empty : string.Empty,
            QuotaGone = night?.State == YouTubeNightState.QuotaGone || _ytHttp.Guard.QuotaGone,
            // Bug hunt 26 #17: only what is still remembered of it, as things stand now.
            YouTubeEndedUtc = StreamWiring.EndedWhileStreaming(YouTubeEndedRemembered(), _obsLink?.Status.Streaming == true, _streamTonight?.Pieces.LastOrDefault(p => p.EndedUtc is null)?.VideoId),
            Viewers = signedIn ? night?.CurrentViewers : null,
            TierTwoLight = night?.Light switch
            {
                YouTubeLight.Red => StreamChain.Light.Red,
                YouTubeLight.Amber => StreamChain.Light.Amber,
                YouTubeLight.Green => StreamChain.Light.Green,
                _ => StreamChain.Light.Off,
            },
            TierTwoWords = night?.Words ?? string.Empty,

            // Bug hunt 27 M6: Google dropped the sign-in; the row offers Sign in with YouTube.
            YouTubeSignInLost = _ytSignInLost && !signedIn,

            // Bug hunt 28 lookback: a HeatCaller broadcast to get back onto, not a pasted link.
            YouTubeNightOn = YouTubeNightOnNow(open?.VideoId ?? string.Empty),

            // WHY (30 Nov 2026, bug hunt 26 #12, lookback): the page was
            // never told that yesterday's broadcast is still on YouTube, so
            // "Press Stop to end it" pointed at a Stop that only shows while
            // OBS streams or a piece is open. Only while signed in: that is
            // when the light says it, and when Stop can end it.
            YesterdaysStillLive = signedIn && _streamFlow?.YesterdaysStillLive == true,
            OpenPieceSinceUtc = open?.StartedUtc,
            OpenPieceVideoId = open?.VideoId ?? string.Empty,

            // Bug hunt 26 #31: a live piece ticked Hide is left out of live by the relay.
            OpenPieceHidden = open?.Hidden == true,

            // WHY (30 Nov 2026, bug hunt 26 #7): this counted every ended
            // piece with no link, the director's own Test the stream piece
            // included, so one test left "One piece of tonight's stream has
            // no YouTube link" up all night. StreamTonight's rule leaves
            // the test out.
            PiecesWithoutLink = pieces.Count(StreamTonight.StillNeedsLink),

            // Bug hunt 29 lookback: tonight's only (not an earlier night's still held), and never the test's.
            PiecesEnded = (_streamTonight?.PiecesTonight(now) ?? []).Count(p => p.EndedUtc is not null && !p.Test),
            LinkCheck = LinkCheckFor(open?.VideoId ?? string.Empty),
            OpenPieceWatchOnYouTube = open?.WatchOnYouTube == true,
            RelayLiveOpenOnly = _relayLiveOpenOnly,
            Racing = _race.State is RaceState.Racing,
            PublishingOn = _settings.RelayEnabled,
            RelayLiveVideo = _relayLiveVideo,
            RelayAskedUtc = _relayLiveAskedUtc,

            // Sound (S9): HeatCaller's own stream mix, and the songs it leaves off.
            StreamMixOn = _settings.StreamMixEnabled && StreamMix.Current?.Running == true,

            // WHY (30 Nov 2026, bug hunt 26 #3, lookback): the lights only
            // had "ticked and running", so a ticked box whose sound had not
            // started yet was told to turn on Stream sound. The tick itself.
            StreamSoundTicked = _settings.StreamMixEnabled,

            // Bug hunt 25 #19: whether anything (OBS) is taking that sound.
            SoundListeners = SoundListenersNow(now),

            // WHY (30 Nov 2026, bug hunt 26 #3): OBS's own sound muted (Set
            // up OBS does that with Stream sound ticked) and Stream sound
            // then unticked was a silent stream under a grey Sound light.
            // From the once-a-minute look; only with OBS there, and only
            // while Stream sound is unticked - the look can be a minute
            // behind a tick, and the light must not go on asking for one
            // that has been made.
            NoSoundOnStream = _obsNoSoundOnStream && obs.Connected && !_settings.StreamMixEnabled,
            SilentSeconds = StreamMix.Current?.Running == true ? StreamMix.Current.Reading().SilentSeconds : 0,
            // Bug hunt 29 #P9: only the songs the player would play (it never plays the rest).
            UnsafeSongs = StreamMusic.LeftOffCount(SongsThePlayerPlays()),
        };
    }

    /// <summary>The songs the music player would play tonight (StreamMusic.TracksThePlayerPlays has the rule).</summary>
    private IEnumerable<MusicTrack> SongsThePlayerPlays() =>
        StreamMusic.TracksThePlayerPlays(_musicStore.Current.Tracks, _musicStore.Current.PlayThemeMusic == true, _music.Theme);

    /// <summary>The Next Up bar's STREAM block (S7.1): "All good" when nothing is wrong, else the worst link's name and words.</summary>
    internal static (string Words, StreamChain.Light Light) StreamBarWords(StreamChain.Status worst) =>
        worst.Light switch
        {
            StreamChain.Light.Red or StreamChain.Light.Amber => ($"{worst.Name}: {worst.Words}", worst.Light),
            StreamChain.Light.Green => ("All good", StreamChain.Light.Green),
            _ => ("Not streaming", StreamChain.Light.Off),
        };

    /// <summary>When Test the stream last passed (S6), for Ready to race's stream line. Tonight only.</summary>
    private DateTime? StreamTestedUtc => _streamFlow?.TestedUtc;

    /// <summary>Ready to race's stream line (S1.4): null with race video off, empty when no light is red or amber, else the worst light's words.</summary>
    private string? StreamProblemForReady()
    {
        if (!_settings.VideoEnabled)
        {
            return null;
        }

        var worst = StreamChain.WorstForRaceControl(StreamChain.For(StreamInput()));
        return worst.Light is StreamChain.Light.Red or StreamChain.Light.Amber ? $"{worst.Name}: {worst.Words}" : string.Empty;
    }

    /// <summary>
    /// Paste the password (bug hunt 29 #P3): the Camera and OBS row opened,
    /// Advanced shown, and the keyboard in "Server Password:" with what is
    /// there selected. The row is borrowed the way Paste the link borrows
    /// Drivers' phones (StreamPageControl.BorrowedRowHold), and handed back
    /// once OBS takes the password or the director has moved on.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 lookback): this put the keyboard in
    /// "Paste OBS's connect info:". OBS's Show Connect Info copies each field
    /// on its own, so the director pasted just the password there, which
    /// reads a single line as the server's address: the password went into
    /// "Server IP:", Use this OBS saved it as the address, and the light then
    /// showed it on screen ("Nothing is answering at ...:4455"). The keyboard
    /// goes into "Server Password:" now, as the help page says.
    /// </remarks>
    private void FocusObsPasswordBox()
    {
        if (_streamPage is not { IsDisposed: false } page)
        {
            return;
        }

        // In this order: a box in a hidden row, or a hidden Advanced, takes no keyboard.
        page.OpenRowFromOutside(StreamPageLayout.Row.CameraAndObs);
        _obsAdvanced.Visible = true;

        for (var parent = _txtObsPass.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is ScrollableControl { AutoScroll: true } scroller)
            {
                scroller.ScrollControlIntoView(_txtObsPass);
                break;
            }
        }

        var tookKeyboard = _txtObsPass.Focus();
        _txtObsPass.SelectAll();
        var hold = new StreamPageControl.BorrowedRowHold(tookKeyboard, DateTime.UtcNow);
        page.HoldOutsideRowWhile(() =>
        {
            if (page.IsDisposed || _obsAdvanced.IsDisposed)
            {
                return false;
            }

            var inIt = _obsAdvanced.ContainsFocus;
            var refused = StreamWiring.ObsStateFor(_obsLink?.State, _obsLink?.Problem ?? ObsProblem.None) == StreamChain.ObsState.PasswordRefused;
            return hold.StillNeeded(
                keyboardInIt: inIt,
                keyboardElsewhereOnPage: !inIt && page.ContainsFocus,
                gotWhatItCameFor: !refused,
                nowUtc: DateTime.UtcNow);
        });
    }

    /// <summary>A fix button beside one of the Stream page's lights.</summary>
    private void OnStreamFix(StreamChain.Fix fix)
    {
        switch (fix)
        {
            case StreamChain.Fix.StartWebServer:
                _localScreens?.StartServerFromElsewhere();
                break;
            case StreamChain.Fix.LetObsPcIn:
                LetObsPcInFromLight();
                break;
            case StreamChain.Fix.OpenNetworkSettings:
                OpenNetworkSettingsForObsPc();
                break;
            case StreamChain.Fix.CopyObsPcFirewallCommand:
                CopyObsPcFirewallCommand();
                break;
            case StreamChain.Fix.TurnOnPublishing:
                GoToPage("Club Website");
                break;
            case StreamChain.Fix.TryPort4455:
                _settings.VideoObsPort = 4455;
                _settings.Save();
                break;
            case StreamChain.Fix.GoLiveAgain:
                // WHY (29 Nov 2026, bug hunt 25 #15): the YouTube light's own
                // Go live held nothing, so it could run on top of a Go live
                // or a Fix all still going. One at a time, as the main button.
                StreamRunMain(Flow.GoLiveAsync);
                break;
            case StreamChain.Fix.CheckLinkAgain:
                CheckStreamLinkNow();
                break;
            case StreamChain.Fix.OpenObsHelp:
                AppSupport.OpenGuide(GuidePages.For("Stream"));
                break;
            case StreamChain.Fix.CopyObsPasswordAgain:
                // WHY (1 Dec 2026, bug hunt 29 #P3): "Paste the password"
                // opened the help page in the browser, the same as How?, so
                // the director copied OBS's connect info and had nowhere in
                // sight to paste it. It opens Advanced in the Camera and OBS
                // row now, with the keyboard in "Server Password:" (bug hunt
                // 29 lookback: not the connect info box, which takes a lone
                // pasted password for the server's address).
                FocusObsPasswordBox();
                break;
            default:
                // Set up OBS, Restart camera, the club's stream key, Paste the
                // link, Sign in with YouTube, Lower the quality, Turn on Stream
                // sound (StreamSetup).
                OnStreamSetupFix(fix);
                break;
        }
    }

    /// <summary>
    /// What is still remembered of YouTube ending tonight's broadcast, as
    /// OBS and tonight's pieces stand now (StreamChain.EndedToRemember has
    /// the rule and the why). Reads only: the one-second tick
    /// (StreamPageTick) writes the answer back, so once forgotten it stays
    /// forgotten.
    /// </summary>
    private (string Video, DateTime EndedUtc)? YouTubeEndedRemembered()
    {
        if (_ytEnded is not { } ended)
        {
            return null;
        }

        var pieces = _streamTonight?.Pieces ?? Array.Empty<StreamTonight.Piece>();
        var open = pieces.LastOrDefault(p => p.EndedUtc is null);
        var obs = _obsLink?.Status ?? ObsStatus.Off;

        return StreamChain.EndedToRemember(
            ended,
            obs.Connected && obs.StreamKnown && !obs.Streaming,
            open?.VideoId,
            open?.StartedUtc,
            pieces.LastOrDefault()?.EndedUtc,
            StreamTonight.NightOf(ended.EndedUtc) < StreamTonight.NightOf(DateTime.UtcNow));
    }
}
