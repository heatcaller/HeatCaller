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

    /// <summary>Go live, Stop, Be right back, Test the stream, Set up OBS and the club's key, as flows (StreamNightFlow).</summary>
    private StreamNightFlow? _streamFlow;

    private StreamNightFlow Flow => _streamFlow ?? throw new InvalidOperationException("The Stream page isn't built yet.");

    // OBS (S2, S3, S4.1, S11).
    private readonly Label _obsWhere = StreamLine(string.Empty);
    private readonly CheckBox _chkObsAutoConnect = new ThemedCheckBox { Text = "Find OBS on this laptop by itself (the port and password from OBS's own settings)", AutoSize = true };
    private readonly CheckBox _chkStartObs = new ThemedCheckBox { Text = "Start OBS with HeatCaller (when OBS is on this laptop)", AutoSize = true };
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
    private readonly Button _btnStartObs = new() { Text = "Start OBS", AutoSize = true, Visible = false };

    // One-click plan C5, C6: whether HeatCaller's camera source is empty (the once-a-minute look), and a picture of it.
    private bool _cameraSourceEmpty;
    private readonly PictureBox _cameraPreview = new() { SizeMode = PictureBoxSizeMode.Zoom, Visible = false };
    private DateTime _previewNextUtc;
    private int _previewBusy;
    private readonly Button _btnClubKey = new() { Text = "Use the club's stream key instead", AutoSize = true, Visible = false };
    private readonly Label _obsSays = StreamLine(string.Empty);

    /// <summary>The Upload row's Measure button, once built: off while other long work runs (bug hunt 25 #15, open items).</summary>
    private Button? _btnMeasure;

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

    // What viewers see (S11.4): closed until pressed.
    private readonly Button _btnViewers = new() { Text = ShowViewersCaption, AutoSize = true };
    private readonly StreamViewersPlayer _viewers = new();
    private const string ShowViewersCaption = "Show what viewers see";
    private const string HideViewersCaption = "Hide what viewers see";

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
    // 30 Nov 2026: the camera not in OBS's list, and screenshots failing in a row.
    private volatile bool _cameraUnplugged;
    private volatile int _cameraShotsFailed;
    private (StreamChain.Picture Picture, bool Unplugged, bool Failing) _cameraLogged = (StreamChain.Picture.Unknown, false, false);

    // Between OBS's snapshots (StreamWiring.KbpsBetween, SkippedPercentBetween).
    private long _bytesBefore;
    private TimeSpan? _bytesAt;
    private volatile string _cameraName = string.Empty;
    private int _bitrateKbps;
    private ObsStats? _statsBefore;
    private double _skippedPercent;

    // Recording and Be right back (S11).
    private bool _wasStreaming;
    private volatile bool _weStartedRecording;
    private bool _autoBrbDone;

    // ---- YouTube (S5) ----

    private readonly GoogleHttp _ytHttp = new(new HttpClient { Timeout = TimeSpan.FromSeconds(30) });
    private volatile YouTubeAuth? _ytAuth;
    private volatile YouTubeLive? _ytApi;
    private volatile YouTubeSignedIn? _ytSignedIn;
    private volatile string? _ytProblem;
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
        _streamFlow = new StreamNightFlow(new StreamNightParts
        {
            Settings = _settings,
            Obs = () => _obsLink,
            Tonight = () => _streamTonight,
            YouTube = () => _ytApi,
            SignedIn = () => _ytSignedIn is not null,
            Plan = () => YouTubeNightPlan.For(_settings, PinMailer.ClubName(_settings), DateTime.Now),
            ObsCollectionCurrent = () => _obsCollectionCurrent,
            RaceScene = () => ObsScenes.For(_settings, _race.State),
            LaptopAddress = OverlayBase,
            CameraDeviceId = () => (_cmbCamera.SelectedItem as CameraItem)?.Camera.DeviceId,
            Races = () => _sessionHistory.SavedView().Saved.Select(s => new StreamNightFlow.SavedRace(s.Id, s.Label, s.StartedAtUtc)),
            LinkCheck = LinkCheckFor,
            RelayLiveVideo = () => _relayLiveVideo,
            PageAnswers = AnswersAsync,
            Post = StreamPost,

            // One click (29 Nov 2026, plans/one-click-stream-plan.md).
            ObsOnThisPc = () => ObsHost.IsThisPc((_settings.VideoObsHost ?? string.Empty).Trim()),
            StartServer = () =>
            {
                _localScreens?.StartServerFromElsewhere();
                return _webServer.IsRunning;
            },
            StartObs = StartObsAndWaitAsync,
            Online = ct => NetCheck.AskAsync(NetHttp, ct),
            MeasureUpload = ct => UploadCheck.MeasureAsync((bytes, t) => UploadCheck.SendAsync(UploadHttp, bytes, t), ct),
        }, new StreamScreen(this));

        // WHY (29 Nov 2026, Stream page overhaul, option H): the cards were
        // stacked one after another under the signal path. Each is now the
        // settings of its row, the Going live card a strip under the header,
        // and the camera picture at the top beside What people see.
        _goingLiveCard = BuildGoingLiveCard();
        page.HostStrip(_goingLiveCard);
        page.HostRow(StreamPageLayout.Row.YouTube, BuildYouTubeCard());
        page.HostRow(StreamPageLayout.Row.CameraAndObs, BuildObsCard());
        page.HostRow(StreamPageLayout.Row.Upload, BuildUploadBody());
        page.HostRow(StreamPageLayout.Row.Sound, BuildSoundCard());
        page.HostRow(StreamPageLayout.Row.Graphics, StreamHint("Pick and edit the look at the top of this page, beside What people see."));
        page.HostGraphics(BuildGraphicsPanel());
        _cameraPreview.Size = new Size(UiLayout.AtTextSize(220), UiLayout.AtTextSize(124));
        _cameraPreview.BackColor = Color.Black;
        _cameraPreview.Visible = true;
        var cameraWords = StreamHint("The camera on its own, whatever scene is on air.");
        cameraWords.MaximumSize = new Size(_cameraPreview.Width, 0);
        page.HostCamera(_cameraPreview, cameraWords);
        WireStreamPage(page);

        // WHY (29 Nov 2026, bug hunt 25 #15): this button only held itself,
        // so it could start Go live on top of a Fix all (or the main Go
        // live) still running. One at a time with the main button now; it
        // still goes off while its own Go live runs.
        page.GoLiveButton.Click += (_, _) => StreamRunMain(Flow.GoLiveAsync, page.GoLiveButton);
        page.StopButton.Click += (_, _) => StreamRun(page.StopButton, Flow.StopStreamAsync);
        page.BeRightBackButton.Click += (_, _) =>
        {
            Flow.ToggleBeRightBack();
            page.BeRightBackButton.Focus();
        };
        // WHY (30 Nov 2026, bug hunt 25 #15, open items): Test the stream
        // only held itself, so it could be started on top of a Go live still
        // running (a test stream started in OBS while tonight's broadcast
        // was being made), and Go live on top of a test. One at a time now.
        page.TestButton.Click += (_, _) => StreamRunMain(Flow.TestTheStreamAsync, page.TestButton, StreamPageLayout.LongRun.TestTheStream);

        LoadStreamCards();
        BuildStreamAlert();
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
        var card = new Section { Padding = Padding.Empty };
        card.Add(_ytWho);

        _btnSignIn.Click += (_, _) => StreamRun(_btnSignIn, ct => SignInToYouTubeAsync(chooseAccount: false, ct));
        _btnSwitchChannel.Click += (_, _) => StreamRun(_btnSwitchChannel, ct => SignInToYouTubeAsync(chooseAccount: true, ct));
        _btnSignOut.Click += (_, _) => StreamRun(_btnSignOut, SignOutOfYouTubeAsync);
        _btnSchedule.Click += (_, _) => StreamRun(_btnSchedule, ScheduleTonightAsync);
        AppTheme.StyleButton(_btnSignIn, AppTheme.ButtonKind.Primary);
        card.Add(new ButtonBar().With(_btnSignIn, _btnSwitchChannel, _btnSignOut, _btnSchedule));

        // S11.4: tonight's live video, small and muted, only once pressed.
        _btnViewers.Click += async (_, _) => await ToggleViewersAsync();
        card.Add(new ButtonBar().With(_btnViewers));
        card.Add(_viewers, stretch: false);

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
        // L17 (29 Nov 2026, Stream page overhaul): YouTube's rarely changed settings, here.
        _ytAdvanced.AddField(_chkKids);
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
        var card = new Section { Padding = Padding.Empty };
        card.Add(_obsWhere);
        _chkObsAutoConnect.CheckedChanged += (_, _) => { if (!_streamCardsLoading) { _settings.VideoObsAutoConnect = _chkObsAutoConnect.Checked; _settings.Save(); } };

        // Start OBS (29 Nov 2026, Asher): OBS opens with HeatCaller.
        _chkStartObs.CheckedChanged += (_, _) => { if (!_streamCardsLoading) { _settings.StartObsWithHeatCaller = _chkStartObs.Checked; _settings.Save(); } };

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

        // S3.1: the camera from OBS's list.
        var findCameras = new Button { Text = "Find cameras", AutoSize = true };
        findCameras.Click += (_, _) => StreamRun(findCameras, FindCamerasAsync);
        _cmbCamera.SelectedIndexChanged += (_, _) =>
        {
            _cameraName = (_cmbCamera.SelectedItem as CameraItem)?.Camera.Name ?? string.Empty;
            if (!_streamCardsLoading) StreamRun(null, SetCameraAsync);
        };
        var setup = new FieldGrid();
        setup.AddRow("Camera:", _cmbCamera, stretch: true);
        setup.AddField(new ButtonBar().With(findCameras), stretch: true);
        setup.AddHint("The camera's picture is at the top of the page. The quality and the upload speed are on the Upload row.");
        card.Add(setup);
        card.Add(_chkStartObs, stretch: false);

        _chkRecord.CheckedChanged += (_, _) => { if (!_streamCardsLoading) { _settings.StreamRecordLocally = _chkRecord.Checked; _settings.Save(); } };
        _chkAutoBrb.CheckedChanged += (_, _) => { if (!_streamCardsLoading) { _settings.StreamAutoBeRightBack = _chkAutoBrb.Checked; _settings.Save(); } };
        card.Add(_chkRecord, stretch: false);
        card.Add(_diskWords);

        // WHY (30 Nov 2026, bug hunt 25 #15, open items): Set up OBS only
        // held itself, so it could run on top of a Go live or a Fix all that
        // was setting OBS up or starting its stream, and Go live on top of
        // it. One at a time with them now (StreamRunMain).
        _btnSetUpObs.Click += (_, _) => StreamRunMain(SetUpObsStartingItFirstAsync, _btnSetUpObs, StreamPageLayout.LongRun.SetUpObs);
        _btnStartObs.Click += (_, _) =>
        {
            if (_btnStartObs.Tag is ObsLauncher.CardButton.GetObs)
            {
                AppSupport.Open(ObsLauncher.DownloadUrl);
            }
            else
            {
                StartObsHere();
            }
        };
        AppTheme.StyleButton(_btnStartObs, AppTheme.ButtonKind.Primary);
        // Open items, as above: this puts a stream key into OBS, where Go live puts YouTube's.
        _btnClubKey.Click += (_, _) => StreamRunMain(Flow.UseClubStreamKeyAsync, _btnClubKey, StreamPageLayout.LongRun.ClubStreamKey);
        AppTheme.StyleButton(_btnSetUpObs, AppTheme.ButtonKind.Primary);
        card.Add(new ButtonBar().With(_btnStartObs, _btnSetUpObs));
        card.Add(_obsSays);

        // Advanced (plan rule 7, L3): a second PC's pairing, finding OBS by
        // itself, Be right back by itself, the club's own stream key, and the
        // scene names by hand (Set up OBS fills them). Open by itself for a
        // club whose OBS is on another PC - it needs the pairing every night.
        _obsAdvanced.Add(pair);
        _obsAdvanced.Add(_chkObsAutoConnect, stretch: false);
        _obsAdvanced.Add(_chkAutoBrb, stretch: false);
        _obsAdvanced.Add(new ButtonBar().With(_btnClubKey));
        var advanced = new Button { Text = "Advanced...", AutoSize = true };
        advanced.Click += (_, _) => _obsAdvanced.Visible = !_obsAdvanced.Visible;
        card.Add(new ButtonBar().With(advanced));
        card.Add(_obsAdvanced, gapBelow: 0);
        _obsAdvanced.Visible = !ObsHost.IsThisPc((_settings.VideoObsHost ?? string.Empty).Trim());
        return card;
    }

    /// <summary>OBS card's Advanced: shut until asked for (or OBS is on another PC).</summary>
    private readonly Section _obsAdvanced = new() { Padding = Padding.Empty };

    /// <summary>The Upload row: the speed, Measure, and the quality (S3.4, the auto speed check).</summary>
    private Section BuildUploadBody()
    {
        _numUpload.Width = UiLayout.AtTextSize(80);
        // A typed speed is the club's: the auto speed check never measures over it.
        _numUpload.ValueChanged += (_, _) => { if (!_streamCardsLoading) { _settings.StreamUploadMbps = (double)_numUpload.Value; _settings.StreamUploadMeasuredUtc = null; _settings.Save(); ShowQualityWords(); } };
        var measure = new Button { Text = "Measure", AutoSize = true };
        // WHY (30 Nov 2026, bug hunt 25 #15, open items): Measure only held
        // itself, so it could run while Go live or Set up OBS was measuring
        // too: two measurements sharing the line, each reading about half the
        // speed, and a lower quality picked than the line can carry.
        _btnMeasure = measure;
        measure.Click += (_, _) => StreamRunMain(async ct => await Flow.MeasureUploadAsync(words => _uploadSays.Text = words, ct), measure, StreamPageLayout.LongRun.MeasureUpload);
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

        var card = new Section { Padding = Padding.Empty };
        var grid = new FieldGrid();
        grid.AddRow("Upload speed (Mbps):", _numUpload, stretch: true);
        grid.AddField(new ButtonBar().With(measure), stretch: true);
        grid.AddHint("Measure finds it in about ten seconds, and Go live measures it by itself when it's blank; or type the upload from a speed test. The stream uses about half of it, so the club's pages still get through.");
        grid.AddRow("Quality:", _cmbQuality, stretch: true);
        grid.AddHint(_qualityWords);
        card.Add(grid);
        card.Add(_uploadSays, gapBelow: 0);
        return card;
    }

    private readonly Label _uploadSays = StreamLine(string.Empty);

    private Section BuildSoundCard()
    {
        var card = new Section { Padding = Padding.Empty };
        _chkStreamSound.CheckedChanged += (_, _) => { if (!_streamCardsLoading) { _settings.StreamMixEnabled = _chkStreamSound.Checked; _settings.Save(); } };
        card.Add(_chkStreamSound, stretch: false);
        card.Add(_soundLevel);
        card.Add(_soundLeftOff);
        card.Add(_soundAddress);

        // S10: protect the channel (the page says the door notice once, under the rows).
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
            _chkStartObs.Checked = _settings.StartObsWithHeatCaller;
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
            : "Press Measure, type the upload speed, or pick a quality. Set up OBS measures it by itself when it's blank.";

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

            // 30 Nov 2026: a stream problem across the top of every page.
            UpdateStreamAlert(status.Streaming);

            if (!videoOn)
            {
                _bitrateKbps = 0;
                _bytesAt = null;
                return;
            }

            // Bug hunt 25 #19: since when OBS, streaming, has taken none of HeatCaller's sound.
            NoteSoundListeners(status.Connected && status.Streaming, now);

            // WHY (29 Nov 2026, bug hunt 25 #43): a new race night's YouTube
            // allowance was only started again when Go live was pressed. With
            // HeatCaller left open from a night the allowance ran out, the
            // YouTube row stayed amber ("too many requests today") and the
            // background watch skipped its calls all the next night, until
            // that press. Started here when the race night changes (6am).
            Flow.NewNightStartsAgain(DateTime.Now);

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

            // S11.1: is the camera there, and its picture moving?
            // WHY (30 Nov 2026, Asher: "i yanked out the camera cord and the
            // app didn't say anything"): this looked only while streaming,
            // every 10 s, and never asked whether the camera was plugged in.
            // Now every 5 s whenever OBS is connected, live or not, so a
            // pulled cord shows on the Camera and OBS light within seconds.
            if (obs is not null && status.Connected && _obsCollectionCurrent && now >= _cameraShotNextUtc)
            {
                _cameraShotNextUtc = now.AddSeconds(5);
                ObsChore(obs, WatchCameraAsync);
            }
            else if (!status.Connected)
            {
                _cameraPicture = (int)StreamChain.Picture.Unknown;
                _cameraWatchClear = true;
                _cameraUnplugged = false;
                _cameraShotsFailed = 0;
            }

            var picture = (StreamChain.Picture)_cameraPicture;
            LogCameraChanges(picture);

            // A camera that isn't plugged in is a black picture for Be right back.
            if (_cameraUnplugged)
            {
                picture = StreamChain.Picture.Black;
            }

            if (picture == StreamChain.Picture.Moving)
            {
                _autoBrbDone = false;
            }

            if (obs is not null && StreamWiring.ShouldGoBeRightBack(_settings.StreamAutoBeRightBack, _race.State is RaceState.Racing, picture, _autoBrbDone))
            {
                _autoBrbDone = true;
                obs.SwitchTo(ObsSetupPlan.BeRightBack);

                // F5 (29 Nov 2026, the fix guide): HeatCaller put it on, so it takes it off when the picture's back.
                _autoBrbOn = true;
                SayLive("The camera picture stopped, so OBS shows Be right back. HeatCaller puts the race back on when the picture's back.");
                Flow.SetBeRightBack(true);
            }

            StreamPageTick(obs, status.Connected, picture, now);

            // C3, C4 (one-click plan): once a connection, the Camera box is filled
            // from OBS and an empty camera source gets the camera there's no doubt about.
            if (obs is not null && status.Connected && !status.Streaming && !_camerasListed && (_obsCollectionCurrent || Flow.SetUpThisRun))
            {
                _camerasListed = true;
                StreamRun(null, async ct =>
                {
                    if (await Flow.FillCameraAsync(obs, ct) is { } doubt)
                    {
                        _obsSays.Text = doubt;
                    }
                    else
                    {
                        _cameraSourceEmpty = false;
                    }
                });
            }
            else if (!status.Connected)
            {
                _camerasListed = false;
            }

            // C6, NE10: the camera's picture every 5 s, small, only while the Stream page shows.
            var previewing = obs is not null && status.Connected && pageStream.Visible && (_obsCollectionCurrent || Flow.SetUpThisRun);
            // The picture stays on the page (black until OBS answers), so the top of the page doesn't jump.

            if (previewing && now >= _previewNextUtc && Interlocked.Exchange(ref _previewBusy, 1) == 0)
            {
                _previewNextUtc = now.AddSeconds(5);
                _ = UpdateCameraPreviewAsync(obs!);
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
            if (_ytResumeDue && _ytSignedIn is not null && Flow.NightFor() is { } resumed)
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
            ? "Race video is off: press Turn it on at the top of this page."
            : $"OBS on: {where}" + (status.Connected ? $" · {version} connected" + (_obsCollectionKnown ? _obsHasCollection ? " · HeatCaller scenes set up" : " · not set up yet" : string.Empty) : string.Empty));

        _btnClubKey.Visible = videoOn && _obsOwnYouTube;

        // Start OBS on the card itself (29 Nov 2026, Asher: "I'm not seeing it").
        var startButton = ObsLauncher.CardButtonFor(videoOn, samePc, status.Connected,
            samePc && videoOn && ObsLauncher.IsRunning(), samePc && videoOn && ObsLauncher.FindOnThisPc() is not null);
        if (!Equals(_btnStartObs.Tag, startButton))
        {
            // OBS opened (by Start OBS or by hand): "isn't open" is no longer true.
            if (startButton == ObsLauncher.CardButton.None && _btnStartObs.Tag is ObsLauncher.CardButton.StartObs or ObsLauncher.CardButton.GetObs
                && _obsSays.Text.StartsWith("OBS isn't ", StringComparison.Ordinal))
            {
                SetText(_obsSays, string.Empty);
            }

            _btnStartObs.Tag = startButton;
            _btnStartObs.Text = startButton == ObsLauncher.CardButton.GetObs ? "Get OBS" : "Start OBS";
            _btnStartObs.Visible = startButton != ObsLauncher.CardButton.None;

            // One pink button at a time: Set up OBS steps back while OBS isn't open.
            AppTheme.StyleButton(_btnSetUpObs, startButton == ObsLauncher.CardButton.None ? AppTheme.ButtonKind.Primary : AppTheme.ButtonKind.Secondary);

            if (startButton != ObsLauncher.CardButton.None && !_obsStarting)
            {
                SetText(_obsSays, startButton == ObsLauncher.CardButton.StartObs
                    ? "OBS isn't open on this laptop. Press Start OBS."
                    : "OBS isn't installed on this laptop. It's free from obsproject.com: press Get OBS.");
            }
        }

        if (status.Connected && _obsStarting)
        {
            _obsStarting = false;

            if (_obsSays.Text.StartsWith("Starting OBS", StringComparison.Ordinal) || _obsSays.Text.StartsWith("OBS is open. Connecting", StringComparison.Ordinal))
            {
                SetText(_obsSays, "OBS is connected.");
            }
        }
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
    /// Once a minute (Gets only, plus the overlay's, the card's and the sound
    /// source's address when the laptop's has changed): whether HeatCaller's scene collection is there and in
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

        // C5: an empty camera source is a missing picture, not a green light.
        _cameraSourceEmpty = look.CollectionCurrent && await ObsSetup.CameraSourceDeviceAsync(obs, token) is { Length: 0 };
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

        // S3.3: the overlay and the opening and closing card follow the
        // laptop - only in HeatCaller's own collection, and only when the
        // address OBS has is really out of date.
        foreach (var (input, wanted) in StreamWiring.FollowedSources(look, OverlayBase(obs.ObsIsThisPc)))
        {
            var moved = await ObsSetup.FollowOverlayAsync(obs, wanted, token, input);
            StreamPost(() => _obsSays.Text = moved.Words);
        }

        // WHY (29 Nov 2026, bug hunt 25 #19): the overlay and the card
        // followed the laptop to a new address and OBS's HeatCaller sound
        // source did not - nothing here looked at it. With OBS on a second
        // PC the graphics came back by themselves and the stream went out
        // with no HeatCaller sound. It follows now, in the same look.
        if (await StreamWiring.FollowSoundAsync(obs, look, OverlayBase(obs.ObsIsThisPc), token) is { } sound)
        {
            StreamPost(() => _obsSays.Text = sound.Words);
        }
    }

    /// <summary>C6: a 320-wide picture of the camera source onto the OBS card. Never throws.</summary>
    private async Task UpdateCameraPreviewAsync(IObsRequests obs)
    {
        try
        {
            var token = _streamWatchStop.Token;
            var shot = await Task.Run(() => ObsSetup.CameraScreenshotAsync(obs, token, 320), token);

            if (ObsFrameCheck.ImageBytes(shot) is { } bytes && !IsDisposed)
            {
                _cameraStill = bytes;
                using var stream = new MemoryStream(bytes);
                var image = new Bitmap(stream);
                var old = _cameraPreview.Image;
                _cameraPreview.Image = image;
                old?.Dispose();
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ArgumentException or System.Runtime.InteropServices.ExternalException or InvalidOperationException or IOException)
        {
            // The next tick tries again.
        }
        finally
        {
            Interlocked.Exchange(ref _previewBusy, 0);
        }
    }

    /// <summary>
    /// Every 5 s with OBS connected (S11.1, 30 Nov 2026): is the camera in
    /// OBS's list, and a small shot of the camera source, judged against one
    /// 20 s older. Gets only.
    /// </summary>
    private async Task WatchCameraAsync(IObsRequests obs, CancellationToken token)
    {
        if (_cameraWatchClear)
        {
            _cameraWatchClear = false;
            _cameraWatch.Clear();
        }

        // Not known (OBS didn't say) keeps what was last known.
        if (await ObsSetup.CameraPluggedInAsync(obs, token) is { } pluggedIn)
        {
            _cameraUnplugged = !pluggedIn;
        }

        // WHY (30 Nov 2026, the cord pulled): a camera source OBS isn't
        // drawing can hand back an old picture, which isn't frozen.
        if (await ObsSetup.CameraActiveAsync(obs, token) == false)
        {
            _cameraPicture = (int)StreamChain.Picture.Unknown;
            _cameraWatch.Clear();
            _cameraShotsFailed = 0;
            return;
        }

        var shot = await ObsSetup.CameraScreenshotAsync(obs, token);
        var frame = ObsFrameCheck.Decode(shot);

        // WHY (30 Nov 2026): a failed shot kept the last answer, so a camera
        // OBS could no longer picture stayed "moving" for ever.
        if (frame is null)
        {
            _cameraShotsFailed = Math.Min(_cameraShotsFailed + 1, 1000);
            return;
        }

        _cameraShotsFailed = 0;
        _cameraPicture = (int)StreamWiring.PictureFor(_cameraWatch.Add(DateTime.UtcNow, frame));
    }

    /// <summary>A line in the log each time the camera's picture or plug changes, so the next pulled cord is on record.</summary>
    private void LogCameraChanges(StreamChain.Picture picture)
    {
        var now = (picture, _cameraUnplugged, StreamWiring.CameraShotsFailing(_cameraShotsFailed));

        if (now != _cameraLogged && StreamWiring.CameraLogLine(_cameraLogged, now, _cameraName) is { } line)
        {
            OnClientRawMessage($"{AppTime.LogStampNow()}  [video] {line}");
        }

        _cameraLogged = now;
    }

    /// <summary>The laptop's address for OBS: localhost when OBS is on this PC, the network address otherwise. Null with the server off.</summary>
    private string? OverlayBase(bool samePc) =>
        !_webServer.IsRunning ? null : samePc ? $"http://localhost:{_webServer.Port}/" : _webServer.LocalUrl();

    // ---------------------------------------------------------------- OBS card buttons

    /// <summary>S2.2: the pasted (or typed) connect info becomes where HeatCaller looks for OBS.</summary>
    private IStreamObs? ConnectedObs() => Flow.ConnectedObs();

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

        // One-click plan C1/C2: the saved camera, or the one there's no doubt about, is selected.
        var picked = CameraPick.Choose(cameras, _settings.StreamCameraDeviceId);
        FillCameraBox(cameras, picked);

        _obsSays.Text = cameras.Count == 0
            ? "OBS can't see a camera. Plug the camera in, add a Video Capture Device in OBS once, then press Find cameras again."
            : picked is not null
                ? $"The camera is {picked.Name}. Set up OBS puts it in every race scene."
                : "Pick the camera. Set up OBS puts it in every race scene.";

        // Picked by itself, and HeatCaller's collection in use: straight into OBS.
        if (picked is not null)
        {
            await SetCameraAsync(token);
        }
    }

    /// <summary>The Camera box from OBS's list, with <paramref name="picked"/> selected (no OBS call for the selection).</summary>
    private void FillCameraBox(IReadOnlyList<ObsCamera> cameras, ObsCamera? picked)
    {
        _streamCardsLoading = true;

        try
        {
            _cmbCamera.Items.Clear();

            foreach (var camera in cameras.Where(c => c.Enabled))
            {
                var item = new CameraItem(camera);
                _cmbCamera.Items.Add(item);

                if (picked is not null && camera.DeviceId == picked.DeviceId)
                {
                    _cmbCamera.SelectedItem = item;
                }
            }

            _cameraName = (_cmbCamera.SelectedItem as CameraItem)?.Camera.Name ?? string.Empty;
        }
        finally
        {
            _streamCardsLoading = false;
        }

        _camerasListed = true;
    }

    // The Camera box has been filled from OBS since it last connected (one-click plan C3).
    private bool _camerasListed;

    private async Task SetCameraAsync(CancellationToken token)
    {
        if (_cmbCamera.SelectedItem is not CameraItem picked || !_obsCollectionCurrent || ConnectedObs() is not { } obs)
        {
            return;
        }

        _cameraWatchClear = true;
        var result = await Task.Run(() => ObsSetup.SetCameraAsync(obs, picked.Camera.DeviceId, token), token);
        _obsSays.Text = result.Words;

        if (result.Done)
        {
            _settings.StreamCameraDeviceId = picked.Camera.DeviceId;
            _settings.StreamCameraName = picked.Camera.Name;
            _settings.Save();
            _cameraSourceEmpty = false;
        }
    }

    private sealed record CameraItem(ObsCamera Camera)
    {
        public override string ToString() => Camera.Name;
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

    /// <summary>About once a second while waiting for live or live; YouTubeNight.Due decides what's asked.</summary>
    private void TickYouTube()
    {
        if (_streamFlow is not { YouTubeWatching: true } flow
            || Interlocked.Exchange(ref _ytTickBusy, 1) == 1)
        {
            return;
        }

        var token = _streamWatchStop.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await flow.TickYouTubeAsync(token);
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
            // WHY (28 Nov 2026, Asher: "SIGN IN to youtube button doesn't do
            // anything"): it only wrote the same line the card already
            // showed. Said in a box, so a press always answers.
            _ytSays.Text = _ytProblem ?? YouTubeWords.NoClientConfig;
            AppDialog.Show(this, _ytSays.Text, "Sign in with YouTube");
            return;
        }

        // S5.13 and S10.4: whose channel, and that a second laptop may sign the first out.
        var who = _ytSignedIn;
        var note = StreamWiring.SignInNote(who, Environment.MachineName);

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
            Flow.ForgetNight();
            _ytSays.Text = $"Signed in. Tonight streams to {channel.Title}.";
        }
        catch (YouTubeException ex)
        {
            _ytSays.Text = YouTubeWords.For(ex.Reason);
        }
    }

    /// <summary>
    /// Show what viewers see (28 Nov 2026, stream setup plan S11.4): tonight's
    /// video in the small player, or in the browser when the player can't
    /// open here (no WebView2, or the Wi-Fi server off). Pressed again, it
    /// closes and nothing more is fetched.
    /// </summary>
    private async Task ToggleViewersAsync()
    {
        if (_viewers.Open)
        {
            _viewers.Close();
            _btnViewers.Text = ShowViewersCaption;
            return;
        }

        if (StreamWiring.TonightsVideoId(_streamTonight?.Pieces, _streamFlow?.Night?.VideoId) is not { } video)
        {
            _ytSays.Text = "There's no video for tonight yet. Go live, or paste tonight's YouTube link in the Drivers' phones row.";
            return;
        }

        _btnViewers.Enabled = false;

        try
        {
            if (StreamWiring.ViewersPageAddress(OverlayBase(samePc: true), video) is { } page && await _viewers.OpenAsync(page))
            {
                _btnViewers.Text = HideViewersCaption;
                return;
            }

            AppSupport.Open(StreamWiring.WatchUrl(video));
            _ytSays.Text = "Tonight's video opened in the browser: the small player needs Microsoft Edge WebView2 and the Wi-Fi server.";
        }
        finally
        {
            _btnViewers.Enabled = true;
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
        Flow.ForgetNight();
        _ytSays.Text = "Signed out: the sign-in is gone from this laptop.";
    }

    /// <summary>S5.16: tonight's broadcast made ahead, at the first race or an hour from now.</summary>
    private async Task ScheduleTonightAsync(CancellationToken token)
    {
        if (!_settings.VideoEnabled || Flow.NightFor() is not { } night)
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
    private bool YouTubeBusy() => Flow.YouTubeBusy;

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
        Flow.ForgetNight();
        _ytSays.Text = "Saved. HeatCaller reads the sign-in details again.";
        _ = Task.Run(() => RebuildYouTubeAuth(resume: false));
    }

    // ---------------------------------------------------------------- Go live, Stop, Be right back (S5.3-S5.7, S7, P8)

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

    // ---------------------------------------------------------------- the remaining fixes (S1)

    /// <summary>The Stream page's fix buttons that need this file's parts.</summary>
    private bool OnStreamSetupFix(StreamChain.Fix fix)
    {
        switch (fix)
        {
            // WHY (30 Nov 2026, bug hunt 25 #15, open items): the rows' Set
            // up OBS, club's stream key and Lower the quality (which runs Set
            // up OBS) held nothing but their own button, so each could run on
            // top of a Go live, a Fix all or a test still going. One at a
            // time with them now; a press meanwhile is told what to wait for.
            case StreamChain.Fix.SetUpObs:
                StreamRunMain(SetUpObsStartingItFirstAsync, _btnSetUpObs, StreamPageLayout.LongRun.SetUpObs);
                return true;
            case StreamChain.Fix.RestartCamera:
                StreamRun(null, RestartCameraAsync);
                return true;
            case StreamChain.Fix.UseClubStreamKey:
                StreamRunMain(Flow.UseClubStreamKeyAsync, _btnClubKey, StreamPageLayout.LongRun.ClubStreamKey);
                return true;
            case StreamChain.Fix.PasteLink:
                if (_clubWebsite?.FocusOpenPieceLink() != true)
                {
                    SayLive("No piece of tonight's stream yet: start the stream, and a piece with a link box appears in the Drivers' phones row.");
                }

                return true;
            case StreamChain.Fix.SignInToYouTube:
                StreamRun(_btnSignIn, ct => SignInToYouTubeAsync(chooseAccount: false, ct));
                return true;
            case StreamChain.Fix.LowerQuality:
                StreamRunMain(LowerQualityAsync, what: StreamPageLayout.LongRun.LowerQuality);
                return true;
            case StreamChain.Fix.StartObs:
                StartObsHere();
                return true;
            case StreamChain.Fix.GetObs:
                AppSupport.Open(ObsLauncher.DownloadUrl);
                return true;
            case StreamChain.Fix.FindCameras:
                StreamRun(null, FindCamerasAsync);
                _cmbCamera.Focus();
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Start OBS (29 Nov 2026, Asher): OBS on this laptop is started from its
    /// own folder, and the OBS link tries every second until it answers.
    /// </summary>
    private void StartObsHere() => StartObsHere(out _);

    // Between Start OBS and OBS answering: the card says "Starting OBS...", not "isn't open".
    private bool _obsStarting;

    /// <summary>Start OBS; <paramref name="starting"/> is whether OBS is now open or opening.</summary>
    private void StartObsHere(out bool starting)
    {
        starting = false;

        if (ObsLauncher.IsRunning())
        {
            _obsLink?.TryNow();
            _obsSays.Text = "OBS is open. Connecting...";
            starting = true;
            return;
        }

        if (ObsLauncher.FindOnThisPc() is not { } exe)
        {
            AppDialog.Show(this, "HeatCaller can't find OBS on this laptop. It's free from obsproject.com: install it, then press Start OBS again.", "Start OBS");
            return;
        }

        if (ObsLauncher.Start(exe) is { } problem)
        {
            AppDialog.Show(this, problem, "Start OBS");
            return;
        }

        _obsLink?.TryNow();
        _obsStarting = true;
        starting = true;
        _obsSays.Text = "Starting OBS... HeatCaller connects as soon as it opens, usually within ten seconds.";
    }

    /// <summary>
    /// Set up OBS. WHY (29 Nov 2026, Asher): with OBS closed on this laptop it
    /// said "OBS isn't connected. Open OBS, and say where it is on the OBS
    /// card." Now it starts OBS, waits up to half a minute for it to answer,
    /// then sets it up.
    /// </summary>
    private async Task SetUpObsStartingItFirstAsync(CancellationToken token)
    {
        var host = (_settings.VideoObsHost ?? string.Empty).Trim();
        var samePc = ObsHost.IsThisPc(host);
        var connected = _obsLink?.Status.Connected == true;

        if (ObsLauncher.SetUpStartsObsFirst(_settings.VideoEnabled, samePc, connected,
                samePc && ObsLauncher.IsRunning(), samePc && ObsLauncher.FindOnThisPc() is not null)
            && await StartObsAndWaitAsync(token) is { } why)
        {
            _obsSays.Text = why;
            AppDialog.Show(this, why, "Set up OBS");
            return;
        }

        await Flow.SetUpObsAsync(askFirst: true, token);
    }

    /// <summary>For Go live's own checks: one client, kept (NetCheck asks Google once a Go live).</summary>
    private static readonly HttpClient NetHttp = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>The auto speed check's own client: a send on a slow line can take a while.</summary>
    private static readonly HttpClient UploadHttp = new() { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>A measured upload into the OBS card's box, without counting as typed.</summary>
    private void ShowMeasuredUpload(double mbps)
    {
        _streamCardsLoading = true;

        try
        {
            _numUpload.Value = (decimal)Math.Clamp(mbps, 0, 1000);
        }
        finally
        {
            _streamCardsLoading = false;
        }

        ShowQualityWords();
    }

    /// <summary>
    /// Start OBS on this laptop if it isn't open, then wait up to
    /// OneClick.ObsWait for the link to connect (one-click plan G3, NE4).
    /// Null once connected; else what to do, said plainly.
    /// </summary>
    private async Task<string?> StartObsAndWaitAsync(CancellationToken token)
    {
        if (_obsLink?.Status.Connected == true)
        {
            return null;
        }

        if (!ObsLauncher.IsRunning())
        {
            if (ObsLauncher.FindOnThisPc() is not { } exe)
            {
                return "OBS isn't installed on this laptop. Press Get OBS in the Camera and OBS row, install it, then try again.";
            }

            if (ObsLauncher.Start(exe) is { } problem)
            {
                return problem;
            }

            _obsStarting = true;
            _obsSays.Text = "Starting OBS... HeatCaller connects as soon as it opens, usually within ten seconds.";
        }

        _obsLink?.TryNow();
        var until = DateTime.UtcNow + OneClick.ObsWait;

        while (_obsLink?.Status.Connected != true && DateTime.UtcNow < until)
        {
            await Task.Delay(500, token);
        }

        return _obsLink?.Status.Connected == true ? null : OneClick.ObsDidNotAnswer;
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

        await Flow.SetUpObsAsync(askFirst: false, token);
    }

    // ---------------------------------------------------------------- Sound (S10.3)

    private void PrintStreamedNotice()
    {
        // WHY (28 Nov 2026, Asher: "the this event is streamed print out say
        // horizon test. it should say heatcaller"): the name came from the
        // relay's club id made readable ("horizon-test"). The stream goes out
        // on the club's YouTube channel, so that channel's name is the one
        // that streams; and the name is asked, filled in, so it can be put right.
        var guess = StreamWiring.NoticeName(_ytSignedIn?.ChannelTitle, _settings.SmtpFromName, PinMailer.ClubName(_settings));
        using var ask = new TextPromptForm("Print the notice", "Name on the notice:", guess);

        if (ask.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(ask.Answer))
        {
            return;
        }

        try
        {
            var path = Path.Combine(AppPaths.Root, "This event is streamed.html");
            SafeFile.WriteAllText(path, StreamWiring.StreamedNoticeHtml(ask.Answer));
            AppSupport.Open(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDialog.Show(this, "The notice couldn't be saved: " + ex.Message, "Print the notice");
        }
    }

    // ---------------------------------------------------------------- plumbing

    /// <summary>The Going live card's line, through the flow so it knows what was said last (the chapters add to it).</summary>
    private void SayLive(string words)
    {
        if (_streamFlow is { } flow)
        {
            flow.SayLive(words);
        }
        else
        {
            ShowLiveWords(words);
        }
    }

    private void ShowLiveWords(string words)
    {
        _liveSays.Text = words;

        if (_goingLiveCard is { } card && words.Length > 0)
        {
            card.Visible = true;
        }
    }

    /// <summary>
    /// The Stream page's flows (StreamNightFlow) on this window: each call
    /// comes on the window's thread, since the flows are started from its
    /// buttons and come back to it after every await.
    /// </summary>
    private sealed class StreamScreen(MainForm form) : IStreamNightScreen
    {
        public void SayLive(string words) => form.ShowLiveWords(words);

        public void SayObs(string words) => form._obsSays.Text = words;

        public void ShowCameras(IReadOnlyList<ObsCamera> cameras, ObsCamera? picked) => form.FillCameraBox(cameras, picked);

        public void ShowUpload(double mbps) => form.ShowMeasuredUpload(mbps);

        public void Tell(string words, string title)
        {
            if (form.InvokeRequired)
            {
                form.BeginInvoke(() => AppDialog.Show(form, words, title));
                return;
            }

            AppDialog.Show(form, words, title);
        }

        public void SayYouTube(string words) => SetText(form._ytSays, words);

        public bool Confirm(string question, string title) =>
            AppDialog.Show(form, question, title, MessageBoxButtons.YesNo) == DialogResult.Yes;

        public (string Server, string Key)? AskForClubStreamKey()
        {
            using var ask = new StreamKeyForm();

            if (ask.ShowDialog(form) != DialogResult.OK)
            {
                return null;
            }

            var given = (ask.Server, ask.Key);
            ask.Clear();
            return given;
        }

        public void ShowStreamKey(string server, string key)
        {
            form._keyServer.Text = server;
            form._keyText.Text = key;
            form._keyText.UseSystemPasswordChar = true;
            form._keyGrid.Visible = true;

            if (form._goingLiveCard is { } card)
            {
                card.Visible = true;
            }
        }

        public void HideStreamKey()
        {
            form._keyText.Text = string.Empty;
            form._keyServer.Text = string.Empty;
            form._keyGrid.Visible = false;
        }

        public void ShowBeRightBack(bool on)
        {
            if (form._streamPage is { } page)
            {
                page.BeRightBackButton.Text = on ? "Back to the race" : "Be right back";
            }
        }

        public void SetChapters(string block, bool showCopyButton)
        {
            form._chaptersBlock = block;

            if (showCopyButton)
            {
                form._copyChapters.Visible = true;
            }
        }

        public void ShowTesting(bool on)
        {
            if (on)
            {
                form._testYouTubeShows.Checked = false;
                form._goingLiveCard!.Visible = true;
            }

            form._testYouTubeShows.Visible = on;
        }

        public bool YouTubeStudioShowsPicture => form._testYouTubeShows.Checked;

        public void ShowTestLines(string lines, string? phoneLink)
        {
            form._testLines.Text = lines;
            form._testLink.Text = phoneLink ?? string.Empty;
            form._testLinkGrid.Visible = phoneLink is not null;
        }

        public void LookAtObsSoon() => form._obsLookNextUtc = DateTime.MinValue;

        public void VideoFieldsChanged() => form._clubWebsite?.ReloadVideoFields();

        public void CheckTheLinkSoon() => form.CheckStreamLinkNow();

        public void AskTheRelaySoon() => form._relayLiveNextUtc = DateTime.MinValue;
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
