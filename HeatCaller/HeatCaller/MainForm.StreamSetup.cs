using System.Text.Json;

namespace HeatCaller;

/// <summary>
/// THE STREAM PAGE'S CARDS AND BUTTONS (28 Nov 2026, stream setup plan
/// S2-S11, asked for by Asher: "everything needed should be in one place").
/// The OBS, YouTube and Sound cards hosted under the signal path, and the
/// page's Go live, Stop, Be right back and Test the stream.
///
/// What to do is decided by the pure rules (StreamWiring, StreamChain,
/// ObsSetupPlan, YouTubeNight.Due); this only presses the buttons. Rules
/// kept here: nothing waits on the network on the UI thread (every OBS and
/// YouTube call is awaited or run off it, and answers come back through
/// BeginInvoke); nothing runs while Race video is off; nothing touches the
/// timing thread; and a stream key is shown only behind Show, never logged.
/// </summary>
public sealed partial class MainForm
{
    private static readonly TimeSpan ObsAsk = TimeSpan.FromSeconds(10);

    // ---- The cards ----

    private Section? _goingLiveCard;
    private readonly Label _liveSays = StreamLine(string.Empty);
    private readonly FieldGrid _keyGrid = new() { Visible = false };
    private readonly FieldGrid _testLinkGrid = new() { Visible = false };
    private readonly TextBox _keyServer = new() { ReadOnly = true };
    private readonly TextBox _keyText = new() { ReadOnly = true, UseSystemPasswordChar = true };
    private readonly Button _copyChapters = new() { Text = "Copy chapters", AutoSize = true, Visible = false };
    private string _chaptersBlock = string.Empty;

    // Test the stream (S6).
    private readonly Label _testLines = StreamLine(string.Empty);
    private readonly CheckBox _testYouTubeShows = new ThemedCheckBox { Text = "YouTube Studio shows the picture", AutoSize = true, Visible = false };
    private readonly TextBox _testLink = new() { ReadOnly = true };
    private readonly Button _testLinkCopy = new() { Text = "Copy", AutoSize = true };
    private volatile bool _streamTesting;

    // OBS (S2, S3, S4.1, S11).
    private readonly Label _obsWhere = StreamLine(string.Empty);
    private readonly CheckBox _chkObsAutoConnect = new ThemedCheckBox { Text = "Find OBS on this laptop by itself (the port and password from OBS's own settings)", AutoSize = true };
    private readonly TextBox _txtObsPaste = new() { Multiline = true, AcceptsReturn = true, PlaceholderText = "obsws://... or OBS's three lines" };
    private readonly TextBox _txtObsIp = new();
    private readonly TextBox _txtObsPortBox = new();
    private readonly TextBox _txtObsPass = new() { UseSystemPasswordChar = true };
    private readonly ComboBox _cmbCamera = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly NumericUpDown _numUpload = new() { DecimalPlaces = 1, Minimum = 0, Maximum = 1000, Increment = 1 };
    private readonly ComboBox _cmbQuality = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _qualityWords = StreamHint(string.Empty);
    private readonly CheckBox _chkRecord = new ThemedCheckBox { Text = "Keep a recording on OBS's PC while it streams", AutoSize = true };
    private readonly CheckBox _chkAutoBrb = new ThemedCheckBox { Text = "Switch OBS to Be right back by itself if the camera freezes or goes black while racing", AutoSize = true };
    private readonly Label _diskWords = StreamHint(string.Empty);
    private readonly Button _btnSetUpObs = new() { Text = "Set up OBS", AutoSize = true };
    private readonly Button _btnClubKey = new() { Text = "Use the club's stream key instead", AutoSize = true, Visible = false };
    private readonly Label _obsSays = StreamLine(string.Empty);

    // YouTube (S5).
    private readonly Label _ytWho = StreamLine(string.Empty);
    private readonly Button _btnSignIn = new() { Text = "Sign in with YouTube", AutoSize = true };
    private readonly Button _btnSwitchChannel = new() { Text = "Switch channel", AutoSize = true, Visible = false };
    private readonly Button _btnSignOut = new() { Text = "Sign out", AutoSize = true, Visible = false };
    private readonly Button _btnSchedule = new() { Text = "Schedule tonight's stream", AutoSize = true, Visible = false };
    private readonly ComboBox _cmbLatency = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _cmbPrivacy = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox _chkKids = new ThemedCheckBox { Text = "Made for kids (YouTube's own setting; turns comments and some features off)", AutoSize = true };
    private readonly CheckBox _chkObsWithGoLive = new ThemedCheckBox { Text = "Start and stop OBS's stream with Go live", AutoSize = true };
    private readonly FieldGrid _ytAdvanced = new() { Visible = false };
    private readonly TextBox _txtClientId = new();
    private readonly TextBox _txtClientSecret = new() { UseSystemPasswordChar = true };
    private readonly TextBox _txtClientFile = new();
    private readonly Label _ytSays = StreamLine(string.Empty);

    // Sound (S9, S10).
    private readonly CheckBox _chkStreamSound = new ThemedCheckBox { Text = "Stream sound: HeatCaller makes the stream's sound - the announcer, the effects and music that's safe to stream", AutoSize = true };
    private readonly Label _soundLevel = StreamLine(string.Empty);
    private readonly Label _soundLeftOff = StreamHint(string.Empty);
    private readonly Label _soundAddress = StreamHint(string.Empty);

    private readonly System.Windows.Forms.Timer _streamSetupTimer = new() { Interval = 1000 };
    private bool _streamCardsLoading;

    // ---- What the OBS look and the camera watch found (written off the UI thread, read on it) ----

    private volatile bool _obsCollectionKnown;
    private volatile bool _obsHasCollection;
    private volatile bool _obsCollectionCurrent;
    private volatile bool _obsTakesDesktopAudio;
    private volatile bool _obsOwnYouTube;
    private volatile int _cameraPicture;
    private volatile bool _cameraWatchClear;
    private readonly CameraWatch _cameraWatch = new();
    private int _obsChoreBusy;
    private DateTime _obsLookNextUtc;
    private DateTime _cameraShotNextUtc;

    // Between OBS's snapshots (StreamWiring.KbpsBetween, SkippedPercentBetween).
    private long _bytesBefore;
    private TimeSpan? _bytesAt;
    private volatile string _cameraName = string.Empty;
    private string _keyShownForStream = string.Empty;
    private int _bitrateKbps;
    private ObsStats? _statsBefore;
    private double _skippedPercent;

    // Recording and Be right back (S11).
    private bool _wasStreaming;
    private volatile bool _weStartedRecording;
    private bool _beRightBack;
    private bool _autoBrbDone;

    // ---- YouTube (S5) ----

    private readonly GoogleHttp _ytHttp = new(new HttpClient { Timeout = TimeSpan.FromSeconds(30) });
    private volatile YouTubeAuth? _ytAuth;
    private volatile YouTubeLive? _ytApi;
    private volatile YouTubeSignedIn? _ytSignedIn;
    private volatile string? _ytProblem;
    private YouTubeNight? _ytNight;
    private string _ytPlanKey = string.Empty;
    private string _ytNightId = string.Empty;
    private int _ytTickBusy;
    private volatile bool _ytResumeDue;

    private readonly HttpClient _testHttp = new() { Timeout = TimeSpan.FromSeconds(5) };

    private static Label StreamLine(string text) => new() { Text = text, AutoSize = true, UseMnemonic = false };

    private static Label StreamHint(string text) => new()
    {
        Text = text,
        AutoSize = true,
        UseMnemonic = false,
        ForeColor = AppTheme.TextMuted,
    };

    /// <summary>Signed in with YouTube on this laptop: Tier 2.</summary>
    private bool TierTwo => _ytApi is not null && _ytSignedIn is not null;

    /// <summary>The cards, in the page's order: Going live (hidden until there's something to say), YouTube, OBS, Sound.</summary>
    private void BuildStreamCards(StreamPageControl page)
    {
        _goingLiveCard = BuildGoingLiveCard();
        page.HostCard(_goingLiveCard);
        page.HostCard(BuildYouTubeCard());
        page.HostCard(BuildObsCard());
        page.HostCard(BuildSoundCard());

        page.GoLiveButton.Click += (_, _) => StreamRun(page.GoLiveButton, GoLiveAsync);
        page.StopButton.Click += (_, _) => StreamRun(page.StopButton, StopStreamAsync);
        page.BeRightBackButton.Click += (_, _) => ToggleBeRightBack(page.BeRightBackButton);
        page.TestButton.Click += (_, _) => StreamRun(page.TestButton, TestTheStreamAsync);

        LoadStreamCards();
        _streamSetupTimer.Tick += (_, _) => StreamSetupTick();
        _streamSetupTimer.Start();
        FormClosed += (_, _) => _streamSetupTimer.Dispose();

        // Who's signed in is read from a sealed file: off the UI thread, once.
        _ = Task.Run(() => RebuildYouTubeAuth(resume: true));
    }

    // ---------------------------------------------------------------- cards

    private Section BuildGoingLiveCard()
    {
        var card = new Section("Tonight's stream: going live") { Visible = false };
        card.Add(_liveSays);

        // The stream key for OBS on a second PC (S5.2, N4): hidden until Show.
        var show = new Button { Text = "Show", AutoSize = true };
        show.Click += (_, _) => { _keyText.UseSystemPasswordChar = !_keyText.UseSystemPasswordChar; show.Text = _keyText.UseSystemPasswordChar ? "Show" : "Hide"; };
        var copyKey = new Button { Text = "Copy the key", AutoSize = true };
        copyKey.Click += (_, _) => CopyStreamText(_keyText.Text);
        var copyServer = new Button { Text = "Copy the server", AutoSize = true };
        copyServer.Click += (_, _) => CopyStreamText(_keyServer.Text);
        _keyGrid.AddRow("Server:", _keyServer, stretch: true);
        _keyGrid.AddRow("Stream Key:", _keyText, stretch: true);
        _keyGrid.AddField(new ButtonBar().With(copyServer, show, copyKey), stretch: true);
        card.Add(_keyGrid);

        _copyChapters.Click += (_, _) => CopyStreamText(_chaptersBlock);
        card.Add(new ButtonBar().With(_copyChapters));

        // Test the stream (S6).
        card.Add(_testLines);
        card.Add(_testYouTubeShows, stretch: false);
        _testLinkCopy.Click += (_, _) => CopyStreamText(_testLink.Text);
        _testLinkGrid.AddRow("Your phone:", _testLink, stretch: true);
        _testLinkGrid.AddField(new ButtonBar().With(_testLinkCopy), stretch: true);
        card.Add(_testLinkGrid, gapBelow: 0);
        return card;
    }

    private Section BuildYouTubeCard()
    {
        var card = new Section("YouTube");
        card.Add(_ytWho);

        _btnSignIn.Click += (_, _) => StreamRun(_btnSignIn, ct => SignInToYouTubeAsync(chooseAccount: false, ct));
        _btnSwitchChannel.Click += (_, _) => StreamRun(_btnSwitchChannel, ct => SignInToYouTubeAsync(chooseAccount: true, ct));
        _btnSignOut.Click += (_, _) => StreamRun(_btnSignOut, SignOutOfYouTubeAsync);
        _btnSchedule.Click += (_, _) => StreamRun(_btnSchedule, ScheduleTonightAsync);
        AppTheme.StyleButton(_btnSignIn, AppTheme.ButtonKind.Primary);
        card.Add(new ButtonBar().With(_btnSignIn, _btnSwitchChannel, _btnSignOut, _btnSchedule));

        _cmbLatency.Items.AddRange(["Ultra-low", "Low"]);
        _cmbLatency.SelectedIndexChanged += (_, _) =>
        {
            if (_streamCardsLoading) return;
            StreamWiring.SetLatency(_settings, ultraLow: _cmbLatency.SelectedIndex == 0);
            _settings.Save();
            _clubWebsite?.ReloadVideoFields();
        };
        _cmbPrivacy.Items.AddRange(["Unlisted (only people with the link)", "Public"]);
        _cmbPrivacy.SelectedIndexChanged += (_, _) =>
        {
            if (_streamCardsLoading) return;
            _settings.YouTubePrivacy = _cmbPrivacy.SelectedIndex == 1 ? "public" : "unlisted";
            _settings.Save();
        };
        _chkKids.CheckedChanged += (_, _) => { if (!_streamCardsLoading) { _settings.YouTubeMadeForKids = _chkKids.Checked; _settings.Save(); } };
        _chkObsWithGoLive.CheckedChanged += (_, _) => { if (!_streamCardsLoading) { _settings.ObsStartStopWithGoLive = _chkObsWithGoLive.Checked; _settings.Save(); } };

        var grid = new FieldGrid();
        // Stretched with the row, so the words fit at any text size, changed while running too (LayoutTests).
        grid.AddRow("Latency:", _cmbLatency, stretch: true);
        grid.AddHint("Ultra-low keeps the video a few seconds behind the timing. Low is steadier on a slow upload.");
        grid.AddRow("Who can watch:", _cmbPrivacy, stretch: true);
        grid.AddField(_chkKids);
        grid.AddField(_chkObsWithGoLive);
        grid.AddHint("Off: Go live makes the broadcast and you press Start Streaming in OBS; Stop ends the broadcast and leaves OBS streaming.");
        card.Add(grid);

        // Decision 7: chat off, which the API can't do.
        card.Add(StreamHint("Live chat: " + YouTubeWords.ChatStillOn));

        // Decision 2 (C): the club's own Google sign-in, folded away.
        var advanced = new Button { Text = "Advanced...", AutoSize = true };
        advanced.Click += (_, _) => _ytAdvanced.Visible = !_ytAdvanced.Visible;
        card.Add(new ButtonBar().With(advanced));

        _txtClientId.PlaceholderText = "the club's own Google client id";
        _txtClientSecret.PlaceholderText = "the client secret (kept sealed on this laptop)";
        _txtClientFile.PlaceholderText = "or Google's client file (.json)";
        var save = new Button { Text = "Save the sign-in details", AutoSize = true };
        save.Click += (_, _) => SaveYouTubeAdvanced();
        _ytAdvanced.AddRow("Client id:", _txtClientId, stretch: true);
        _ytAdvanced.AddRow("Client secret:", _txtClientSecret, stretch: true);
        _ytAdvanced.AddRow("Client file:", _txtClientFile, stretch: true);
        _ytAdvanced.AddHint("Only for a club with its own Google Cloud project. Blank uses HeatCaller's own.");
        _ytAdvanced.AddField(new ButtonBar().With(save), stretch: true);
        card.Add(_ytAdvanced);

        card.Add(_ytSays, gapBelow: 0);
        return card;
    }

    private Section BuildObsCard()
    {
        var card = new Section("OBS");
        card.Add(_obsWhere);
        _chkObsAutoConnect.CheckedChanged += (_, _) => { if (!_streamCardsLoading) { _settings.VideoObsAutoConnect = _chkObsAutoConnect.Checked; _settings.Save(); } };
        card.Add(_chkObsAutoConnect, stretch: false);

        // S2.2: a second PC, without typing.
        _txtObsPaste.Height = UiLayout.AtTextSize(54);
        _txtObsPaste.TextChanged += (_, _) =>
        {
            if (StreamWiring.ParseConnectInfo(_txtObsPaste.Text) is { } info)
            {
                _txtObsIp.Text = info.Host;
                _txtObsPortBox.Text = info.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
                _txtObsPass.Text = info.Password;
            }
        };
        _txtObsIp.Width = UiLayout.AtTextSize(220);
        _txtObsPortBox.Width = UiLayout.AtTextSize(80);
        _txtObsPass.Width = UiLayout.AtTextSize(220);
        var use = new Button { Text = "Use this OBS", AutoSize = true };
        use.Click += (_, _) => UsePastedObs();

        var pair = new FieldGrid();
        pair.AddRow("Paste OBS's connect info:", _txtObsPaste, stretch: true);
        pair.AddHint("OBS on a second PC: in OBS, Tools > WebSocket Server Settings > Show Connect Info, and copy it here - or type its three fields below.");
        pair.AddRow("Server IP:", _txtObsIp);
        pair.AddRow("Server Port:", _txtObsPortBox);
        pair.AddRow("Server Password:", _txtObsPass);
        pair.AddField(new ButtonBar().With(use), stretch: true);
        card.Add(pair);

        // S3.1, S3.4: the camera from OBS's list, the quality from the upload.
        var findCameras = new Button { Text = "Find cameras", AutoSize = true };
        findCameras.Click += (_, _) => StreamRun(findCameras, FindCamerasAsync);
        _cmbCamera.SelectedIndexChanged += (_, _) =>
        {
            _cameraName = (_cmbCamera.SelectedItem as CameraItem)?.Camera.Name ?? string.Empty;
            if (!_streamCardsLoading) StreamRun(null, SetCameraAsync);
        };
        _numUpload.Width = UiLayout.AtTextSize(80);
        _numUpload.ValueChanged += (_, _) => { if (!_streamCardsLoading) { _settings.StreamUploadMbps = (double)_numUpload.Value; _settings.Save(); ShowQualityWords(); } };
        _cmbQuality.Width = UiLayout.AtTextSize(240);
        _cmbQuality.Items.Add("From the upload speed");
        foreach (var q in StreamWiring.Ladder)
        {
            _cmbQuality.Items.Add(StreamWiring.QualityKey(q));
        }

        _cmbQuality.SelectedIndexChanged += (_, _) =>
        {
            if (_streamCardsLoading) return;
            _settings.StreamQualityName = _cmbQuality.SelectedIndex <= 0 ? string.Empty : (string)_cmbQuality.SelectedItem!;
            _settings.Save();
            ShowQualityWords();
        };

        var setup = new FieldGrid();
        setup.AddRow("Camera:", _cmbCamera, stretch: true);
        setup.AddField(new ButtonBar().With(findCameras), stretch: true);
        setup.AddRow("Upload speed (Mbps):", _numUpload, stretch: true);
        setup.AddHint("Run a speed test at the venue and type the upload here. The stream uses about half of it, so the club's pages still get through.");
        setup.AddRow("Quality:", _cmbQuality, stretch: true);
        setup.AddHint(_qualityWords);
        card.Add(setup);

        _chkRecord.CheckedChanged += (_, _) => { if (!_streamCardsLoading) { _settings.StreamRecordLocally = _chkRecord.Checked; _settings.Save(); } };
        _chkAutoBrb.CheckedChanged += (_, _) => { if (!_streamCardsLoading) { _settings.StreamAutoBeRightBack = _chkAutoBrb.Checked; _settings.Save(); } };
        card.Add(_chkRecord, stretch: false);
        card.Add(_diskWords);
        card.Add(_chkAutoBrb, stretch: false);

        _btnSetUpObs.Click += (_, _) => StreamRun(_btnSetUpObs, ct => SetUpObsAsync(askFirst: true, ct));
        _btnClubKey.Click += (_, _) => StreamRun(_btnClubKey, UseClubStreamKeyAsync);
        AppTheme.StyleButton(_btnSetUpObs, AppTheme.ButtonKind.Primary);
        card.Add(new ButtonBar().With(_btnSetUpObs, _btnClubKey));
        card.Add(_obsSays, gapBelow: 0);
        return card;
    }

    private Section BuildSoundCard()
    {
        var card = new Section("Sound");
        _chkStreamSound.CheckedChanged += (_, _) => { if (!_streamCardsLoading) { _settings.StreamMixEnabled = _chkStreamSound.Checked; _settings.Save(); } };
        card.Add(_chkStreamSound, stretch: false);
        card.Add(_soundLevel);
        card.Add(_soundLeftOff);
        card.Add(_soundAddress);

        // S10: protect the channel.
        card.Add(StreamLine("This event is streamed: put the notice on the door, and keep the camera off the pits."));
        var print = new Button { Text = "Print the notice", AutoSize = true };
        print.Click += (_, _) => PrintStreamedNotice();
        card.Add(new ButtonBar().With(print));
        card.Add(StreamHint("The channel: " + YouTubeWords.UseClubChannel), gapBelow: 0);
        return card;
    }

    /// <summary>Every card's boxes from settings.</summary>
    private void LoadStreamCards()
    {
        _streamCardsLoading = true;

        try
        {
            _chkObsAutoConnect.Checked = _settings.VideoObsAutoConnect;
            _txtObsIp.Text = _settings.VideoObsHost;
            _txtObsPortBox.Text = _settings.VideoObsPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _numUpload.Value = (decimal)Math.Clamp(_settings.StreamUploadMbps, 0, 1000);
            var quality = _cmbQuality.Items.IndexOf(_settings.StreamQualityName ?? string.Empty);
            _cmbQuality.SelectedIndex = quality > 0 ? quality : 0;
            _chkRecord.Checked = _settings.StreamRecordLocally;
            _chkAutoBrb.Checked = _settings.StreamAutoBeRightBack;
            _cmbLatency.SelectedIndex = YouTubeLive.LatencyFor(_settings.YouTubeLatency) == YouTubeLive.LatencyLow ? 1 : 0;
            _cmbPrivacy.SelectedIndex = YouTubeLive.PrivacyFor(_settings.YouTubePrivacy) == "public" ? 1 : 0;
            _chkKids.Checked = _settings.YouTubeMadeForKids;
            _chkObsWithGoLive.Checked = _settings.ObsStartStopWithGoLive;
            _txtClientId.Text = _settings.YouTubeClientId;
            _txtClientFile.Text = _settings.YouTubeClientFile;
            _chkStreamSound.Checked = _settings.StreamMixEnabled;
        }
        finally
        {
            _streamCardsLoading = false;
        }

        ShowQualityWords();
    }

    private StreamQualityChoice? PickedQuality() =>
        StreamWiring.QualityFor(_settings.StreamQualityName, _settings.StreamUploadMbps, gpuEncoder: false);

    private void ShowQualityWords() =>
        _qualityWords.Text = PickedQuality() is { } q
            ? q.Words + (q.TooSlow ? string.Empty : $" Needs about {StreamQuality.UploadNeededMbps(q):0.#} Mbps up.")
            : "Type the upload speed, or pick a quality; until then Set up OBS leaves OBS's own video settings alone.";

    // ---------------------------------------------------------------- the one-second tick

    /// <summary>
    /// Once a second on the UI thread: the numbers worked out between OBS's
    /// snapshots, the words on the cards, and the chores due - each chore
    /// runs off this thread.
    /// </summary>
    private void StreamSetupTick()
    {
        try
        {
            var now = DateTime.UtcNow;
            var obs = _obsLink;
            var status = obs?.Status ?? ObsStatus.Off;
            var videoOn = _settings.VideoEnabled;

            ShowStreamCardWords(status, videoOn);

            if (!videoOn)
            {
                _bitrateKbps = 0;
                _bytesAt = null;
                return;
            }

            // The upload between two distinct answers, the last value held.
            if (status.Streaming && status.Duration != _bytesAt)
            {
                if (StreamWiring.KbpsBetween(_bytesBefore, _bytesAt, status.Bytes, status.Duration) is { } kbps)
                {
                    _bitrateKbps = kbps;
                }

                _bytesBefore = status.Bytes;
                _bytesAt = status.Duration;
            }
            else if (!status.Streaming)
            {
                _bitrateKbps = 0;
                _bytesAt = null;
            }

            if (status.Stats is { } stats && stats.AtUtc != _statsBefore?.AtUtc)
            {
                _skippedPercent = StreamWiring.SkippedPercentBetween(_statsBefore, stats);
                _statsBefore = stats;
            }

            // S11.2: a copy on disk, started with the stream.
            if (obs is not null && status.Connected)
            {
                var step = StreamWiring.RecordStepFor(_settings.StreamRecordLocally, _wasStreaming, status.Streaming, status.Recording, _weStartedRecording);
                _wasStreaming = status.Streaming;

                if (step == StreamWiring.RecordStep.Start)
                {
                    _ = StreamBackground(async ct =>
                    {
                        var r = await ObsSetup.StartRecordAsync(obs, ct);

                        // Only ever set: a failed second start mustn't forget one HeatCaller started.
                        if (r.Done)
                        {
                            _weStartedRecording = true;
                        }

                        StreamPost(() => _obsSays.Text = r.Words);
                    });
                }
                else if (step == StreamWiring.RecordStep.Stop)
                {
                    _weStartedRecording = false;
                    _ = StreamBackground(async ct =>
                    {
                        var r = await ObsSetup.StopRecordAsync(obs, ct);
                        StreamPost(() => _obsSays.Text = r.Words);
                    });
                }
            }

            // S11.1: is the camera picture moving? Every 10 s while streaming.
            if (obs is not null && status.Streaming && _obsCollectionCurrent && now >= _cameraShotNextUtc)
            {
                _cameraShotNextUtc = now.AddSeconds(10);
                ObsChore(obs, WatchCameraAsync);
            }
            else if (!status.Streaming)
            {
                _cameraPicture = (int)StreamChain.Picture.Unknown;
                _cameraWatchClear = true;
            }

            var picture = (StreamChain.Picture)_cameraPicture;

            if (picture == StreamChain.Picture.Moving)
            {
                _autoBrbDone = false;
            }

            if (obs is not null && StreamWiring.ShouldGoBeRightBack(_settings.StreamAutoBeRightBack, _race.State is RaceState.Racing, picture, _autoBrbDone))
            {
                _autoBrbDone = true;
                obs.SwitchTo(ObsSetupPlan.BeRightBack);
                SayLive("The camera picture stopped, so OBS shows Be right back. Press Back to the race when it's fixed.");
                SetBeRightBack(true);
            }

            // Once a minute: what OBS has (Gets only), and the overlay following the laptop.
            if (obs is not null && status.Connected && now >= _obsLookNextUtc)
            {
                _obsLookNextUtc = now.AddMinutes(1);
                ObsChore(obs, LookAtObsAsync);
            }
            else if (!status.Connected)
            {
                _obsLookNextUtc = DateTime.MinValue;
            }

            // S5.12: after a restart, back onto tonight's broadcast rather than a new one.
            if (_ytResumeDue && _ytSignedIn is not null && NightFor() is { } resumed)
            {
                _ytResumeDue = false;
                _ = StreamBackground(ct => resumed.ResumeAsync(ct));
            }

            TickYouTube();
        }
        catch (Exception)
        {
            // A part not built yet, or closing, or anything else: the next
            // tick tries again. Never thrown into the window's message loop.
        }
    }

    private void ShowStreamCardWords(ObsStatus status, bool videoOn)
    {
        var host = (_settings.VideoObsHost ?? string.Empty).Trim();
        var samePc = ObsHost.IsThisPc(host);
        var where = samePc ? "this laptop" : $"{host}:{_settings.VideoObsPort}";
        var version = status.ObsVersion is { Length: > 0 } v ? $"OBS {v}" : "OBS";
        SetText(_obsWhere, !videoOn
            ? "Race video is off: turn it on in the Race video card at the bottom of this page."
            : $"OBS on: {where}" + (status.Connected ? $" · {version} connected" + (_obsCollectionKnown ? _obsHasCollection ? " · HeatCaller scenes set up" : " · not set up yet" : string.Empty) : string.Empty));

        _btnClubKey.Visible = videoOn && _obsOwnYouTube;
        SetText(_diskWords, _settings.StreamRecordLocally ? StreamWiring.FreeDiskWords(status.Stats?.AvailableDiskMb, PickedQuality()) : string.Empty);

        // YouTube.
        var signedIn = _ytSignedIn;
        SetText(_ytWho, StreamWiring.SignInWords(signedIn, _ytAuth is null ? _ytProblem : null, Environment.MachineName));
        _btnSignIn.Visible = signedIn is null;
        _btnSwitchChannel.Visible = signedIn is not null;
        _btnSignOut.Visible = signedIn is not null;
        _btnSchedule.Visible = signedIn is not null;

        // The Race video card's Ultra-low tick is the same choice (StreamWiring.SetLatency).
        var latency = YouTubeLive.LatencyFor(_settings.YouTubeLatency) == YouTubeLive.LatencyLow ? 1 : 0;

        if (_cmbLatency.SelectedIndex != latency && !_cmbLatency.DroppedDown)
        {
            _streamCardsLoading = true;
            _cmbLatency.SelectedIndex = latency;
            _streamCardsLoading = false;
        }

        // Sound.
        var mix = StreamMix.Current;
        var reading = mix?.Running == true ? mix.Reading() : StreamSoundReading.Off;
        SetText(_soundLevel, !(_settings.StreamMixEnabled && videoOn)
            ? "The stream sound is off: OBS takes whatever sound it's set to."
            : !reading.On
                ? "The stream sound is starting..."
                : reading.Silent
                    ? $"No sound for {reading.SilentSeconds:0} s."
                    : $"Level {reading.LoudnessLufs:0} LUFS · peak {reading.PeakDb:0} dB" + (reading.Listeners > 0 ? $" · OBS is listening" : " · OBS isn't listening yet"));
        SetText(_soundLeftOff, StreamMusic.LeftOffWords(_musicStore.Current.Tracks) ?? "Every song is marked safe to stream.");
        SetText(_soundAddress, _settings.StreamMixEnabled && _webServer.IsRunning
            ? "OBS takes it from " + ObsSetupPlan.StreamAudioUrlFor($"http://localhost:{_webServer.Port}") + " (Set up OBS adds it)."
            : string.Empty);
    }

    private static void SetText(Label label, string text)
    {
        if (label.Text != text)
        {
            label.Text = text;
        }
    }

    // ---------------------------------------------------------------- OBS chores (off the UI thread)

    /// <summary>One OBS chore at a time, off the UI thread; a chore still running skips the next.</summary>
    private void ObsChore(IObsRequests obs, Func<IObsRequests, CancellationToken, Task> chore)
    {
        if (Interlocked.Exchange(ref _obsChoreBusy, 1) == 1)
        {
            return;
        }

        var token = _streamWatchStop.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await chore(obs, token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or JsonException or InvalidOperationException or IOException or HttpRequestException)
            {
                // Not known this time; the next turn asks again.
            }
            finally
            {
                Volatile.Write(ref _obsChoreBusy, 0);
            }
        }, token);
    }

    /// <summary>
    /// Once a minute (Gets only, plus the overlay's address when the laptop's
    /// has changed): whether HeatCaller's scene collection is there and in
    /// use, whether OBS takes the laptop's whole sound, whether OBS is signed
    /// in to YouTube with its own account (this laptop's OBS files, S4.1).
    /// </summary>
    private async Task LookAtObsAsync(IObsRequests obs, CancellationToken token)
    {
        if (await StreamObsLook.LookAsync(obs, token) is not { } look)
        {
            return;
        }

        _obsHasCollection = look.HasCollection;
        _obsCollectionCurrent = look.CollectionCurrent;
        _obsCollectionKnown = true;
        _obsTakesDesktopAudio = look.TakesDesktopAudio;

        if (obs.ObsIsThisPc)
        {
            var facts = ObsConfigFile.TryReadProfile();
            _obsOwnYouTube = facts is { YouTubeAccountConnected: true } && facts.ServiceType != "rtmp_custom";
        }
        else
        {
            _obsOwnYouTube = false;
        }

        // S3.3: the overlay follows the laptop - only in HeatCaller's own
        // collection, and only when the address OBS has is really out of date.
        if (look.CollectionCurrent && OverlayBase(obs.ObsIsThisPc) is { } laptop
            && StreamWiring.FollowedOverlayUrl(look.OverlayUrl, laptop) is { } wanted)
        {
            var moved = await ObsSetup.FollowOverlayAsync(obs, wanted, token);
            StreamPost(() => _obsSays.Text = moved.Words);
        }
    }

    /// <summary>Every 10 s while streaming (S11.1): a small shot of the camera source, judged against one 20 s older.</summary>
    private async Task WatchCameraAsync(IObsRequests obs, CancellationToken token)
    {
        if (_cameraWatchClear)
        {
            _cameraWatchClear = false;
            _cameraWatch.Clear();
        }

        var shot = await ObsSetup.CameraScreenshotAsync(obs, token);
        var frame = ObsFrameCheck.Decode(shot);

        if (frame is not null)
        {
            _cameraPicture = (int)StreamWiring.PictureFor(_cameraWatch.Add(DateTime.UtcNow, frame));
        }
    }

    /// <summary>The laptop's address for OBS: localhost when OBS is on this PC, the network address otherwise. Null with the server off.</summary>
    private string? OverlayBase(bool samePc) =>
        !_webServer.IsRunning ? null : samePc ? $"http://localhost:{_webServer.Port}/" : _webServer.LocalUrl();

    // ---------------------------------------------------------------- OBS card buttons

    /// <summary>S2.2: the pasted (or typed) connect info becomes where HeatCaller looks for OBS.</summary>
    private void UsePastedObs()
    {
        if (StreamWiring.FromFields(_txtObsIp.Text, _txtObsPortBox.Text, _txtObsPass.Text) is not { } info)
        {
            _obsSays.Text = "That isn't an address HeatCaller can use. Copy Show Connect Info from OBS again, or type the Server IP and Server Port.";
            return;
        }

        _settings.VideoObsHost = info.Host;
        _settings.VideoObsPort = info.Port;

        // The password box is never filled from settings, so a blank one keeps the saved password.
        if (info.Password.Length > 0)
        {
            _settings.VideoObsPassword = info.Password;
        }

        _settings.Save();
        _txtObsPaste.Text = string.Empty;
        _txtObsPass.Text = string.Empty;
        _clubWebsite?.ReloadVideoFields();
        _obsSays.Text = $"HeatCaller now looks for OBS at {info.Host}:{info.Port}.";
    }

    private async Task FindCamerasAsync(CancellationToken token)
    {
        if (ConnectedObs() is not { } obs)
        {
            return;
        }

        var cameras = await Task.Run(() => ObsSetup.CamerasAsync(obs, token), token);
        _streamCardsLoading = true;

        try
        {
            _cmbCamera.Items.Clear();

            foreach (var camera in cameras.Where(c => c.Enabled))
            {
                _cmbCamera.Items.Add(new CameraItem(camera));
            }
        }
        finally
        {
            _streamCardsLoading = false;
        }

        _obsSays.Text = cameras.Count == 0
            ? "OBS can't see a camera. Plug the camera in, add a Video Capture Device in OBS once, then press Find cameras again."
            : "Pick the camera. Set up OBS puts it in every race scene.";
    }

    private async Task SetCameraAsync(CancellationToken token)
    {
        if (_cmbCamera.SelectedItem is not CameraItem picked || !_obsCollectionCurrent || ConnectedObs() is not { } obs)
        {
            return;
        }

        _cameraWatchClear = true;
        var result = await Task.Run(() => ObsSetup.SetCameraAsync(obs, picked.Camera.DeviceId, token), token);
        _obsSays.Text = result.Words;
    }

    private sealed record CameraItem(ObsCamera Camera)
    {
        public override string ToString() => Camera.Name;
    }

    /// <summary>
    /// Set up OBS (S3): asks first, then runs ObsSetup with a line a step.
    /// Refused while streaming (ObsSetupPlan.Build): changing the collection
    /// or the video settings live drops the stream.
    /// </summary>
    private async Task SetUpObsAsync(bool askFirst, CancellationToken token)
    {
        if (ConnectedObs() is not { } obs)
        {
            return;
        }

        var samePc = obs.ObsIsThisPc;

        if (OverlayBase(samePc) is not { } laptop)
        {
            _obsSays.Text = "Start the phone pages server on Local Screens first, so OBS has HeatCaller's graphics to show.";
            return;
        }

        if (askFirst && AppDialog.Show(this,
                "Set up OBS for HeatCaller? This adds a HeatCaller scene collection; your own scenes stay as they are.",
                "Set up OBS", MessageBoxButtons.YesNo) != DialogResult.Yes)
        {
            return;
        }

        var choices = new ObsSetup.Choices(
            samePc,
            laptop.TrimEnd('/') + "/overlay/" + OverlayLayouts.AutoId,
            (_cmbCamera.SelectedItem as CameraItem)?.Camera.DeviceId,
            _streamTonight?.Live == true,
            PickedQuality(),
            _settings.StreamMixEnabled ? ObsSetupPlan.StreamAudioUrlFor(laptop) : null);

        var lines = new List<string>();
        _obsSays.Text = "Setting up OBS...";
        var progress = new Progress<ObsStepResult>(step =>
        {
            lines.Add(step.Words);
            _obsSays.Text = string.Join(Environment.NewLine, lines.TakeLast(8));
        });

        var report = await Task.Run(() => ObsSetup.RunAsync(obs, choices, progress, token), token);
        lines.Add(report.Words);
        _obsSays.Text = string.Join(Environment.NewLine, lines.TakeLast(8));

        if (report.Done)
        {
            StreamWiring.FillSceneNames(_settings);
            _settings.Save();
            _clubWebsite?.ReloadVideoFields();
            _obsLookNextUtc = DateTime.MinValue;
        }
    }

    /// <summary>
    /// S4.1: OBS is signed in to YouTube with its own account, which makes
    /// its own broadcast - the 16 Nov "No data". The club's stream key goes
    /// to OBS instead, on this laptop only (N4); never kept, never logged.
    /// </summary>
    private async Task UseClubStreamKeyAsync(CancellationToken token)
    {
        if (ConnectedObs() is not { } obs)
        {
            return;
        }

        if (!obs.ObsIsThisPc)
        {
            _obsSays.Text = "OBS is on another PC, so HeatCaller won't send the key over the network. In OBS: Settings > Stream > Service: Custom, then paste the Stream URL and Stream Key from YouTube Studio.";
            return;
        }

        using var ask = new StreamKeyForm();

        if (ask.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var server = ask.Server;
        var key = ask.Key;
        ask.Clear();
        var result = await Task.Run(() => ObsSetup.PushStreamKeyAsync(obs, server, key, token), token);
        _obsSays.Text = result.Words;
        _obsLookNextUtc = DateTime.MinValue;
    }

    /// <summary>The OBS link when it's connected; otherwise says so on the OBS card and gives null.</summary>
    private ObsLink? ConnectedObs()
    {
        if (!_settings.VideoEnabled)
        {
            _obsSays.Text = "Turn on Race video first (the Race video card at the bottom of this page).";
            return null;
        }

        if (_obsLink is not { Status.Connected: true } obs)
        {
            _obsSays.Text = "OBS isn't connected. Open OBS, and say where it is above.";
            return null;
        }

        return obs;
    }

    /// <summary>Asks for a Stream URL and a stream key, the key hidden. Nothing outlives the window.</summary>
    private sealed class StreamKeyForm : Form
    {
        private readonly TextBox _server = new() { PlaceholderText = "the Stream URL from YouTube Studio (rtmps://...)" };
        private readonly TextBox _key = new() { UseSystemPasswordChar = true, PlaceholderText = "the Stream key from YouTube Studio" };

        public StreamKeyForm()
        {
            Text = "Use the club's stream key";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BackColor = AppTheme.Background;
            ForeColor = AppTheme.TextDark;
            Padding = new Padding(UiLayout.AtTextSize(12));

            var words = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(UiLayout.AtTextSize(440), 0),
                UseMnemonic = false,
                Text = "In YouTube Studio, open Go live > Stream and copy the Stream URL and the Stream key. HeatCaller gives them to OBS and keeps neither.",
            };
            _server.Width = UiLayout.AtTextSize(440);
            _key.Width = UiLayout.AtTextSize(440);
            var ok = new Button { Text = "Give them to OBS", AutoSize = true, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
            var column = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Fill };
            column.Controls.AddRange([words, _server, _key, new ButtonBar().With(ok, cancel)]);
            Controls.Add(column);
            AcceptButton = ok;
            CancelButton = cancel;
            FormClosing += (_, e) =>
            {
                if (DialogResult == DialogResult.OK && (Server.Length == 0 || Key.Length == 0))
                {
                    e.Cancel = true;
                }
            };
        }

        public string Server => _server.Text.Trim();

        public string Key => _key.Text.Trim();

        public void Clear()
        {
            _key.Text = string.Empty;
            _server.Text = string.Empty;
        }
    }

    // ---------------------------------------------------------------- YouTube (S5)

    /// <summary>
    /// Works out again whether this laptop can sign in (a file read and a
    /// sealed secret: off the UI thread), and who's signed in. With
    /// <paramref name="resume"/>, re-attaches to tonight's broadcast (S5.12).
    /// </summary>
    private void RebuildYouTubeAuth(bool resume)
    {
        try
        {
            var resolution = YouTubeClientConfig.Resolve(_settings);
            _ytProblem = resolution.Problem;

            if (resolution.Config is not { } client)
            {
                _ytAuth = null;
                _ytApi = null;
                _ytSignedIn = null;
                return;
            }

            var auth = new YouTubeAuth(client, _ytHttp, YouTubeAuth.DefaultTokenPath);
            _ytAuth = auth;
            _ytApi = new YouTubeLive(_ytHttp, auth);
            _ytSignedIn = auth.SignedIn;

            // Re-attached on the UI thread's next tick (NightFor is UI-only),
            // once Race video is on.
            _ytResumeDue = resume;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.Cryptography.CryptographicException)
        {
            _ytProblem ??= YouTubeWords.NoAnswer;
        }
    }

    /// <summary>
    /// Tonight's broadcast object, made again when the plan changed (the
    /// club's stream id, latency, privacy, made for kids, or a new race
    /// night) - but never in the middle of going live. A new night starts
    /// the quota guard again (one a night). UI thread only.
    /// WHY (28 Nov 2026, stream setup plan S5.3): YouTubeNight takes its
    /// plan when it's made, so one made before the club's stream existed
    /// could never bind it.
    /// </summary>
    private YouTubeNight? NightFor()
    {
        if (_ytApi is not { } api)
        {
            return null;
        }

        var plan = YouTubeNightPlan.For(_settings, PinMailer.ClubName(_settings), DateTime.Now);
        var key = string.Join("|", plan.NightId, plan.StreamId, plan.Privacy, plan.MadeForKids, plan.Latency, plan.Title);

        if (_ytNight is { } current && (key == _ytPlanKey || current.State is YouTubeNightState.Preparing or YouTubeNightState.WaitingForLive or YouTubeNightState.Live))
        {
            return current;
        }

        if (plan.NightId != _ytNightId)
        {
            _ytHttp.Guard.Reset();
            _ytNightId = plan.NightId;
        }

        var night = new YouTubeNight(api, new YouTubeNightFile(), plan);

        // Both fire while the night holds its lock, on whatever thread
        // called it: only hand over to the UI thread here.
        night.WentLive += () => StreamPost(() => OnYouTubeWentLive(night));
        night.Changed += () => StreamPost(() => { if (night.Words is { Length: > 0 } w && ReferenceEquals(night, _ytNight)) SetText(_ytSays, w); });
        _ytNight = night;
        _ytPlanKey = key;
        return night;
    }

    /// <summary>S5.4: YouTube is live - the piece takes its video and YouTube's own start.</summary>
    private void OnYouTubeWentLive(YouTubeNight night)
    {
        if (!ReferenceEquals(night, _ytNight) || night.VideoId is not { } video)
        {
            return;
        }

        var start = night.ActualStartLaptopUtc ?? night.ActualStartUtc;

        if (start is { } since)
        {
            _streamTonight?.FromYouTube(video, since, DateTime.UtcNow);
            CheckStreamLinkNow();
            SayLive($"YouTube is live, since {AppTime.TimeOfDay(since.ToLocalTime())}. Races line up from YouTube's own start.");
        }
    }

    /// <summary>About once a second while waiting for live or live; YouTubeNight.Due decides what's asked.</summary>
    private void TickYouTube()
    {
        if (_ytNight is not { State: YouTubeNightState.WaitingForLive or YouTubeNightState.Live } night
            || Interlocked.Exchange(ref _ytTickBusy, 1) == 1)
        {
            return;
        }

        var token = _streamWatchStop.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await night.TickAsync(token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or InvalidOperationException or JsonException)
            {
                // The next tick asks again.
            }
            finally
            {
                Volatile.Write(ref _ytTickBusy, 0);
            }
        }, token);
    }

    private async Task SignInToYouTubeAsync(bool chooseAccount, CancellationToken token)
    {
        if (_ytAuth is not { } auth)
        {
            _ytSays.Text = _ytProblem ?? YouTubeWords.NoClientConfig;
            return;
        }

        // S5.13 and S10.4: whose channel, and that a second laptop may sign the first out.
        var who = _ytSignedIn;
        var first = who is null;
        var note = first ? YouTubeWords.UseClubChannel + " " : string.Empty;

        if (who?.FromOtherLaptop(Environment.MachineName) == true)
        {
            note += YouTubeWords.OtherLaptopMaySignOut + " ";
        }

        if (YouTubeBusy())
        {
            _ytSays.Text = "Stop tonight's stream before changing the channel.";
            return;
        }

        if (AppDialog.Show(this, note + "Your browser opens at Google's sign-in; come back here when it says so.", "Sign in with YouTube", MessageBoxButtons.OKCancel) != DialogResult.OK)
        {
            return;
        }

        try
        {
            _ytSays.Text = "Waiting for the browser...";
            var channel = await auth.SignInAsync(chooseAccount, token);
            _ytSignedIn = await Task.Run(() => auth.SignedIn, token);
            _ytNight = null;
            _ytPlanKey = string.Empty;
            _ytSays.Text = $"Signed in. Tonight streams to {channel.Title}.";
        }
        catch (YouTubeException ex)
        {
            _ytSays.Text = YouTubeWords.For(ex.Reason);
        }
    }

    private async Task SignOutOfYouTubeAsync(CancellationToken token)
    {
        if (_ytAuth is not { } auth)
        {
            return;
        }

        if (YouTubeBusy())
        {
            _ytSays.Text = "Stop tonight's stream before signing out.";
            return;
        }

        await auth.SignOutAsync(token);
        _ytSignedIn = null;
        _ytNight = null;
        _ytPlanKey = string.Empty;
        _ytSays.Text = "Signed out: the sign-in is gone from this laptop.";
    }

    /// <summary>S5.16: tonight's broadcast made ahead, at the first race or an hour from now.</summary>
    private async Task ScheduleTonightAsync(CancellationToken token)
    {
        if (!_settings.VideoEnabled || NightFor() is not { } night)
        {
            _ytSays.Text = !_settings.VideoEnabled ? "Turn on Race video first." : _ytProblem ?? YouTubeWords.NoClientConfig;
            return;
        }

        DateTime? first = _raceEvents.Active?.FirstRaceLocalTime is { } at ? (DateTime.Today + at).ToUniversalTime() : null;
        var start = StreamWiring.ScheduleStartUtc(first, DateTime.UtcNow);
        var ok = await Task.Run(() => night.ScheduleAsync(start, token), token);
        _ytSays.Text = ok
            ? $"Tonight's stream is on the channel as Upcoming, from {AppTime.TimeOfDay(start.ToLocalTime())}. Go live uses it."
            : night.Words ?? YouTubeWords.SomethingElse;
    }

    /// <summary>Tonight's broadcast is on its way or live: the channel and the sign-in mustn't change under it.</summary>
    private bool YouTubeBusy() =>
        _ytNight is { State: YouTubeNightState.Preparing or YouTubeNightState.WaitingForLive or YouTubeNightState.Live };

    private void SaveYouTubeAdvanced()
    {
        if (YouTubeBusy())
        {
            _ytSays.Text = "Stop tonight's stream before changing the sign-in details.";
            return;
        }

        _settings.YouTubeClientId = _txtClientId.Text.Trim();
        _settings.YouTubeClientFile = _txtClientFile.Text.Trim().Trim('"');

        if (_txtClientSecret.Text.Trim().Length > 0)
        {
            _settings.YouTubeClientSecretProtected = YouTubeClientConfig.SealSecret(_txtClientSecret.Text);
        }
        else if (_settings.YouTubeClientId.Length == 0)
        {
            _settings.YouTubeClientSecretProtected = string.Empty;
        }

        _txtClientSecret.Text = string.Empty;
        _settings.Save();
        _ytNight = null;
        _ytPlanKey = string.Empty;
        _ytSays.Text = "Saved. HeatCaller reads the sign-in details again.";
        _ = Task.Run(() => RebuildYouTubeAuth(resume: false));
    }

    // ---------------------------------------------------------------- Go live, Stop, Be right back (S5.3-S5.7, S7, P8)

    private async Task GoLiveAsync(CancellationToken token)
    {
        if (!_settings.VideoEnabled)
        {
            SayLive("Turn on Race video first (the Race video card at the bottom of this page).");
            return;
        }

        var obs = _obsLink;
        var status = obs?.Status ?? ObsStatus.Off;

        if (TierTwo && _ytApi is { } api)
        {
            SayLive("Getting the club's YouTube stream ready...");
            var title = BroadcastTitle.For(PinMailer.ClubName(_settings), DateTime.Now);
            YouTubeStream stream;

            try
            {
                stream = await Task.Run(() => YouTubeNight.EnsureStreamAsync(api, _settings.YouTubeReusableStreamId, title, token), token);
            }
            catch (YouTubeException ex)
            {
                SayLive(YouTubeWords.For(ex.Reason) + " Tier 1 still works: start OBS and paste tonight's link below.");
                return;
            }

            if (stream.Id != _settings.YouTubeReusableStreamId)
            {
                _settings.YouTubeReusableStreamId = stream.Id;
                _settings.Save();
            }

            // S5.2, N4: the key goes to OBS only over loopback; a second PC
            // gets it shown, and OBS isn't started until it has it.
            var here = obs is { Status.Connected: true, ObsIsThisPc: true };
            var has = here && !status.Streaming ? await Task.Run(() => ObsSetup.ServiceAsync(obs!, token), token) : null;
            var step = StreamWiring.GoLiveObsStepFor(
                status.Streaming, here, StreamWiring.KeyAlreadyInObs(has, stream.RtmpsAddress, stream.StreamKey), _keyShownForStream == stream.Id);

            if (step == StreamWiring.GoLiveObsStep.PushKey)
            {
                var pushed = await Task.Run(() => ObsSetup.PushStreamKeyAsync(obs!, stream.RtmpsAddress, stream.StreamKey, token), token);

                if (!pushed.Done)
                {
                    SayLive(pushed.Words);
                    return;
                }
            }
            else if (step == StreamWiring.GoLiveObsStep.ShowKeyAndWait)
            {
                ShowStreamKey(stream.RtmpsAddress, stream.StreamKey);
                _keyShownForStream = stream.Id;
                SayLive("OBS is on another PC: in OBS, Settings > Stream, choose Custom and paste the Server and Stream Key below, press OK, then press Go live again. OBS keeps them from night to night.");
                return;
            }

            if (NightFor() is not { } night)
            {
                return;
            }

            SayLive("Making tonight's broadcast on YouTube...");
            var ready = await Task.Run(() => night.GoLiveAsync(token), token);

            if (!ready)
            {
                SayLive((night.Words ?? YouTubeWords.SomethingElse) + " Tier 1 still works: start OBS and paste tonight's link below.");
                return;
            }

            await StartObsForGoLiveAsync(obs, status, token, "YouTube goes live a few seconds after OBS starts sending; the piece takes the video by itself.");
            return;
        }

        await StartObsForGoLiveAsync(obs, status, token, "When YouTube Studio shows the stream, paste its link into tonight's piece in the Race video card below.");
    }

    /// <summary>OBS onto Starting soon (P8), then its stream started when the club lets HeatCaller (decision 3).</summary>
    private async Task StartObsForGoLiveAsync(ObsLink? obs, ObsStatus status, CancellationToken token, string then)
    {
        if (obs is not null && status.Connected && _obsCollectionCurrent)
        {
            obs.SwitchTo(ObsSetupPlan.StartingSoon);
        }

        if (status.Streaming)
        {
            SayLive("OBS is already streaming. " + then);
            return;
        }

        if (_settings.ObsStartStopWithGoLive && obs is not null && status.Connected)
        {
            var started = await Task.Run(() => ObsSetup.StartStreamAsync(obs, token), token);
            SayLive(started.Words + " " + then);
            return;
        }

        SayLive("Now press Start Streaming in OBS. " + then);
    }

    private async Task StopStreamAsync(CancellationToken token)
    {
        if (!_settings.VideoEnabled)
        {
            return;
        }

        if (AppDialog.Show(this, "Stop tonight's stream?", "Stop", MessageBoxButtons.YesNo) != DialogResult.Yes)
        {
            return;
        }

        var obs = _obsLink;
        var status = obs?.Status ?? ObsStatus.Off;
        var piece = _streamTonight?.Pieces.LastOrDefault(p => !p.Test);

        // P8: the close first, so viewers see it before the picture goes.
        if (obs is not null && status.Connected && _obsCollectionCurrent)
        {
            obs.SwitchTo(ObsSetupPlan.ThatsIt);
            SayLive("OBS shows That's it for tonight...");
            await Task.Delay(TimeSpan.FromSeconds(5), token);
        }

        var said = new List<string>();
        var night = _ytNight;

        if (TierTwo && night is not null && night.Broadcast is not null)
        {
            var ended = await Task.Run(() => night.StopAsync(token), token);
            said.Add(ended ? night.Words ?? "Tonight's YouTube broadcast has ended." : night.Words ?? YouTubeWords.SomethingElse);
        }

        if (_settings.ObsStartStopWithGoLive && obs is not null && status.Streaming)
        {
            said.Add((await Task.Run(() => ObsSetup.StopStreamAsync(obs, token), token)).Words);
        }
        else if (status.Streaming)
        {
            said.Add(TierTwo ? "OBS is still streaming: press Stop Streaming in OBS." : "Press Stop Streaming in OBS, and end the stream in YouTube Studio.");
        }

        HideStreamKey();
        SetBeRightBack(false);
        SayLive(string.Join(" ", said));

        if (piece is not null)
        {
            await WriteChaptersAsync(piece, night, token);
        }
    }

    /// <summary>
    /// S5.15: the night's chapters. Tier 2 writes them into the video's
    /// description (once a night, merged so a second Stop doesn't double
    /// them); Tier 1, or a Tier 2 write that didn't take, gets Copy chapters.
    /// </summary>
    private async Task WriteChaptersAsync(StreamTonight.Piece piece, YouTubeNight? night, CancellationToken token)
    {
        var races = _sessionHistory.SavedView().Saved
            .Where(s => s.StartedAtUtc >= piece.StartedUtc.AddMinutes(-5) && !(_streamTonight?.HiddenRaces.Contains(s.Id) ?? false))
            .Select(s => new StreamWiring.RaceOnLaptop(string.IsNullOrWhiteSpace(s.Label) ? "Race" : s.Label.Trim(), s.StartedAtUtc))
            .ToList();
        var results = StreamWiring.LivePageAddress(_settings.RelayBaseUrl, _settings.RelayClub) is { Length: > 0 } live
            ? live[..^"/live".Length] + "/results"
            : null;
        var tierTwo = TierTwo && night is { VideoId: { } } && night.VideoId == piece.VideoId && night.ActualStartUtc is not null;
        var block = tierTwo
            ? StreamWiring.ChaptersBlock(races, piece.StartedUtc, piece.EndedUtc, night!.ActualStartUtc!.Value, night.GoogleClockOffset, piece.NudgeSeconds, _settings.VideoLeadInSeconds, results)
            : StreamWiring.ChaptersBlock(races, piece.StartedUtc, piece.EndedUtc, piece.StartedUtc, null, piece.NudgeSeconds, _settings.VideoLeadInSeconds, results);

        if (block.Length == 0)
        {
            return;
        }

        _chaptersBlock = block;

        if (tierTwo && _ytApi is { } api && night!.VideoId is { } video)
        {
            try
            {
                if (await Task.Run(() => api.UpdateDescriptionAsync(video, existing => YouTubeChapters.MergeInto(existing, block), token), token))
                {
                    SayLive(_liveSays.Text + " The chapters are in the video's description on YouTube.");
                    return;
                }
            }
            catch (YouTubeException ex)
            {
                SayLive(_liveSays.Text + " " + YouTubeWords.For(ex.Reason));
            }
        }

        _copyChapters.Visible = true;
        SayLive(_liveSays.Text + " Press Copy chapters and paste them into the video's description in YouTube Studio.");
    }

    /// <summary>P8: Be right back, and back to the race scene on the second press.</summary>
    private void ToggleBeRightBack(Button button)
    {
        if (!_settings.VideoEnabled || _obsLink is not { Status.Connected: true } obs)
        {
            SayLive("OBS isn't connected.");
            return;
        }

        if (!_obsCollectionCurrent)
        {
            SayLive("OBS has no Be right back scene yet: press Set up OBS on the OBS card first.");
            return;
        }

        if (!_beRightBack)
        {
            obs.SwitchTo(ObsSetupPlan.BeRightBack);
            SetBeRightBack(true);
            SayLive("OBS shows Be right back.");
        }
        else
        {
            var scene = ObsScenes.For(_settings, _race.State);
            obs.SwitchTo(scene is { Length: > 0 } ? scene : ObsSetupPlan.Racing);
            SetBeRightBack(false);
            SayLive("Back to the race.");
        }

        button.Focus();
    }

    private void SetBeRightBack(bool on)
    {
        _beRightBack = on;

        if (_streamPage is { } page)
        {
            page.BeRightBackButton.Text = on ? "Back to the race" : "Be right back";
        }
    }

    // ---------------------------------------------------------------- Test the stream (S6)

    private async Task TestTheStreamAsync(CancellationToken token)
    {
        if (!_settings.VideoEnabled || _streamTonight is not { } tonight)
        {
            SayLive("Turn on Race video first (the Race video card at the bottom of this page).");
            return;
        }

        // L23: the test hides the open piece from phones while it runs.
        if (tonight.Pieces.LastOrDefault() is { EndedUtc: null, Test: false, VideoId.Length: > 0 }
            && AppDialog.Show(this,
                "Tonight's stream is live with its link. Testing hides it from drivers' phones for up to two minutes. Test anyway?",
                "Test the stream", MessageBoxButtons.YesNo) != DialogResult.Yes)
        {
            return;
        }

        var obs = _obsLink;
        var startedObs = false;
        var marked = -1;
        _testYouTubeShows.Checked = false;
        _testYouTubeShows.Visible = true;
        _goingLiveCard!.Visible = true;
        SayLive("Testing the stream, from the camera to drivers' phones. This takes about a minute.");

        if (obs is { Status: { Connected: true, Streaming: false } })
        {
            if (_settings.ObsStartStopWithGoLive)
            {
                startedObs = (await Task.Run(() => ObsSetup.StartStreamAsync(obs, token), token)).Done;
            }
            else
            {
                SayLive("Press Start Streaming in OBS (to the club's test stream, or tonight's), and the test carries on.");
            }
        }

        _streamTesting = true;
        long firstBytes = -1;
        bool? overlay = null, sound = null;
        var started = DateTime.UtcNow;
        (bool? Passed, string Words) verdict = (null, string.Empty);

        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), token);
                var status = obs?.Status ?? ObsStatus.Off;
                var pieces = tonight.Pieces;
                var index = pieces.Count - 1;
                var open = index >= 0 && pieces[index].EndedUtc is null ? pieces[index] : null;

                // L23: the test's piece shows only on the director's own link.
                if (open is not null && !open.Test && marked < 0)
                {
                    tonight.SetPieceTest(index, true);
                    marked = index;
                    _relayLiveNextUtc = DateTime.MinValue;
                }

                if (status.Streaming && firstBytes < 0)
                {
                    firstBytes = status.Bytes;
                }

                overlay = overlay == true || await AnswersAsync($"overlay/{OverlayLayouts.AutoId}", token);
                sound = !_settings.StreamMixEnabled ? null : sound == true ? true : await AnswersAsync(ObsSetupPlan.StreamAudioPath.TrimStart('/'), token);

                var facts = new StreamWiring.TestFacts
                {
                    ObsConnected = status.Connected,
                    ObsStreaming = status.Streaming,
                    ObsBytesGrowing = firstBytes >= 0 && status.Bytes > firstBytes,
                    OverlayAnswered = overlay,
                    SoundAnswered = sound,
                    YouTubeConfirmed = _testYouTubeShows.Checked,
                    VideoId = open?.VideoId ?? string.Empty,
                    LinkCheck = LinkCheckFor(open?.VideoId ?? string.Empty),
                    RelayLiveVideo = _relayLiveVideo,
                    PublishingOn = _settings.RelayEnabled,
                };

                var lines = StreamWiring.TestLines(facts);
                _testLines.Text = string.Join(Environment.NewLine, lines.Select(l => (l.Passed switch { true => "✓ ", false => "✗ ", _ => "… " }) + l.Words));
                ShowTestLink(tonight);
                verdict = StreamWiring.TestVerdict(lines, timeUp: DateTime.UtcNow - started >= TimeSpan.FromMinutes(2));

                if (verdict.Passed is not null)
                {
                    break;
                }
            }
        }
        finally
        {
            _streamTesting = false;

            if (startedObs && obs is not null)
            {
                // The test's own piece stays a test piece: phones never see it.
                await Task.Run(() => ObsSetup.StopStreamAsync(obs, CancellationToken.None), CancellationToken.None);
            }
            else if (marked >= 0)
            {
                tonight.SetPieceTest(marked, false);
            }

            _testYouTubeShows.Visible = false;
        }

        if (verdict.Passed == true)
        {
            _streamTestedUtc = DateTime.UtcNow;
            SayLive($"Stream tested at {AppTime.TimeOfDay(DateTime.Now)}: {verdict.Words}");
        }
        else
        {
            SayLive("The test didn't pass: " + verdict.Words);
        }
    }

    /// <summary>Whether the laptop's own web server answers a page, as OBS would ask it.</summary>
    private async Task<bool> AnswersAsync(string path, CancellationToken token)
    {
        if (!_webServer.IsRunning)
        {
            return false;
        }

        try
        {
            using var answer = await _testHttp.GetAsync($"http://localhost:{_webServer.Port}/{path}", HttpCompletionOption.ResponseHeadersRead, token);
            return answer.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    /// <summary>The director's link to Live with the test piece (L23), with Copy.</summary>
    private void ShowTestLink(StreamTonight tonight)
    {
        var link = StreamTonight.TestVideoLink(StreamWiring.LivePageAddress(_settings.RelayBaseUrl, _settings.RelayClub), tonight.TestToken);
        _testLink.Text = link ?? string.Empty;
        _testLinkGrid.Visible = link is not null;
    }

    // ---------------------------------------------------------------- the remaining fixes (S1)

    /// <summary>The Stream page's fix buttons that need this file's parts.</summary>
    private bool OnStreamSetupFix(StreamChain.Fix fix)
    {
        switch (fix)
        {
            case StreamChain.Fix.SetUpObs:
                StreamRun(_btnSetUpObs, ct => SetUpObsAsync(askFirst: true, ct));
                return true;
            case StreamChain.Fix.RestartCamera:
                StreamRun(null, RestartCameraAsync);
                return true;
            case StreamChain.Fix.UseClubStreamKey:
                StreamRun(_btnClubKey, UseClubStreamKeyAsync);
                return true;
            case StreamChain.Fix.PasteLink:
                if (_clubWebsite?.FocusOpenPieceLink() != true)
                {
                    SayLive("No piece of tonight's stream yet: start the stream, and a piece with a link box appears in the Race video card.");
                }

                return true;
            case StreamChain.Fix.SignInToYouTube:
                StreamRun(_btnSignIn, ct => SignInToYouTubeAsync(chooseAccount: false, ct));
                return true;
            case StreamChain.Fix.LowerQuality:
                StreamRun(null, LowerQualityAsync);
                return true;
            default:
                return false;
        }
    }

    private async Task RestartCameraAsync(CancellationToken token)
    {
        if (ConnectedObs() is not { } obs)
        {
            return;
        }

        _cameraWatchClear = true;
        _cameraPicture = (int)StreamChain.Picture.Unknown;
        var result = await Task.Run(() => ObsSetup.RestartCameraAsync(obs, token), token);
        _obsSays.Text = result.Words;
    }

    /// <summary>
    /// Lower the quality: the next step down is picked and saved; it goes
    /// into OBS now only when OBS isn't streaming (changing video settings
    /// live drops the stream, so ObsSetupPlan refuses), else at the next start.
    /// </summary>
    private async Task LowerQualityAsync(CancellationToken token)
    {
        if (StreamWiring.LowerThan(PickedQuality()) is not { } lower)
        {
            _obsSays.Text = "The stream is already at the lowest quality. Stream from a second PC, or use a faster connection.";
            return;
        }

        _settings.StreamQualityName = StreamWiring.QualityKey(lower);
        _settings.Save();
        LoadStreamCards();

        var status = _obsLink?.Status ?? ObsStatus.Off;

        if (status.Streaming || _streamTonight?.Live == true)
        {
            _obsSays.Text = $"Picked {lower.Name} at {lower.VideoKbps} Kbps. It goes in when the stream next stops: then press Set up OBS.";
            return;
        }

        await SetUpObsAsync(askFirst: false, token);
    }

    // ---------------------------------------------------------------- Sound (S10.3)

    private void PrintStreamedNotice()
    {
        try
        {
            var path = Path.Combine(AppPaths.Root, "This event is streamed.html");
            SafeFile.WriteAllText(path, StreamWiring.StreamedNoticeHtml(PinMailer.ClubName(_settings)));
            AppSupport.Open(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDialog.Show(this, "The notice couldn't be saved: " + ex.Message, "Print the notice");
        }
    }

    // ---------------------------------------------------------------- plumbing

    private void SayLive(string words)
    {
        _liveSays.Text = words;

        if (_goingLiveCard is { } card && words.Length > 0)
        {
            card.Visible = true;
        }
    }

    private void ShowStreamKey(string server, string key)
    {
        _keyServer.Text = server;
        _keyText.Text = key;
        _keyText.UseSystemPasswordChar = true;
        _keyGrid.Visible = true;

        if (_goingLiveCard is { } card)
        {
            card.Visible = true;
        }
    }

    private void HideStreamKey()
    {
        _keyText.Text = string.Empty;
        _keyServer.Text = string.Empty;
        _keyGrid.Visible = false;
    }

    private void CopyStreamText(string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        try
        {
            Clipboard.SetText(text);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // Another program holds the clipboard: the text is on screen to copy by hand.
        }
    }

    /// <summary>
    /// A button's work: the button off while it runs, every failure said in
    /// words rather than thrown, and nothing after the window has gone.
    /// </summary>
    private async void StreamRun(Button? button, Func<CancellationToken, Task> work)
    {
        if (button is not null)
        {
            if (!button.Enabled)
            {
                return;
            }

            button.Enabled = false;
        }

        try
        {
            await work(_streamWatchStop.Token);
        }
        catch (OperationCanceledException)
        {
            // The window is closing.
        }
        catch (YouTubeException ex)
        {
            if (!IsDisposed) SayLive(YouTubeWords.For(ex.Reason));
        }
        catch (Exception ex)
        {
            // WHY (28 Nov 2026, stream setup plan S1): this is a button on a
            // timing app - nothing a network, a file or Windows throws here
            // may take the night down. Said plainly; the detail goes to the log.
            OnClientRawMessage($"{AppTime.LogStampNow()}  [stream] A Stream page button failed: {ex.GetType().Name}");

            if (!IsDisposed) SayLive("That didn't work. Check OBS is open and the laptop is online, then try again.");
        }
        finally
        {
            if (button is not null && !button.IsDisposed)
            {
                button.Enabled = true;
            }
        }
    }

    /// <summary>A background chore whose failure is only "not this time".</summary>
    private Task StreamBackground(Func<CancellationToken, Task> work)
    {
        var token = _streamWatchStop.Token;
        return Task.Run(async () =>
        {
            try
            {
                await work(token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or InvalidOperationException or JsonException)
            {
            }
        }, token);
    }

    /// <summary>Onto the UI thread, or nowhere once the window has gone.</summary>
    private void StreamPost(Action action)
    {
        try
        {
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(action);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            // Closing.
        }
    }
}
