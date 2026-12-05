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

    // WHY (30 Nov 2026, bug hunt 26 #26): the Stream ended line said "Copy
    // chapters is in the strip above" whenever any chapters had ever been
    // made this run: also when they went straight into the video's
    // description (no button), and after a later Stop with no chapters, when
    // the button still held an earlier piece's. Kept here now: whether the
    // button is showing (the control's own Visible reads false whenever the
    // page is on another tab), and which piece its chapters are for.
    private bool _copyChaptersShown;
    private DateTime? _chaptersForPieceUtc;

    /// <summary>
    /// True only while the Copy chapters button is showing chapters for the
    /// stream that just ended (bug hunt 26 #26). The Stream ended line reads this.
    /// </summary>
    private bool CopyChaptersOffered
    {
        get
        {
            var last = LastRealPiece();
            return ChaptersOfferedFor(_copyChaptersShown, _chaptersBlock, _chaptersForPieceUtc, last?.StartedUtc);
        }
    }

    private StreamTonight.Piece? LastRealPiece() => _streamTonight?.Pieces.LastOrDefault(p => !p.Test);

    /// <summary>
    /// Whether Copy chapters is on offer for the stream that just ended:
    /// the button shows, it holds chapters, and they were made for the last
    /// piece of tonight's stream - not an earlier one. Pure.
    /// </summary>
    internal static bool ChaptersOfferedFor(bool buttonShown, string? block, DateTime? chaptersForPieceUtc, DateTime? lastPieceStartedUtc) =>
        buttonShown && !string.IsNullOrEmpty(block) && chaptersForPieceUtc is { } made && lastPieceStartedUtc is { } last && made == last;

    /// <summary>
    /// Whether the Copy chapters button stays on the page: while its chapters
    /// are for the last piece, or a newer piece is still running (the
    /// director may not have pasted the earlier ones yet). Once a newer piece
    /// has ended and brought no chapters of its own, the earlier piece's come
    /// off the page. Pure.
    /// </summary>
    internal static bool ChaptersButtonStays(bool buttonShown, DateTime? chaptersForPieceUtc, DateTime? lastPieceStartedUtc, bool lastPieceEnded) =>
        buttonShown && chaptersForPieceUtc is { } made && lastPieceStartedUtc is { } last && (made == last || !lastPieceEnded);

    /// <summary>Once a second: an earlier piece's chapters come off the page when a later piece has ended without any (bug hunt 26 #26).</summary>
    private void KeepChaptersHonest()
    {
        if (!_copyChaptersShown)
        {
            return;
        }

        var last = LastRealPiece();

        if (!ChaptersButtonStays(_copyChaptersShown, _chaptersForPieceUtc, last?.StartedUtc, last?.EndedUtc is not null))
        {
            DropChapters();
        }
    }

    private void DropChapters()
    {
        _copyChaptersShown = false;
        _copyChapters.Visible = false;
        _chaptersBlock = string.Empty;
        _chaptersForPieceUtc = null;
    }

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

    /// <summary>
    /// D3 (30 Nov 2026, Asher: "All as suggested"): while the sign-in waits
    /// on the browser it doesn't move (it's the director's turn), so a closed
    /// browser tab looked like nothing happening. Open it again stops the
    /// waiting sign-in and opens Google's page once more, as Yes to the
    /// "still waiting" question does.
    /// </summary>
    private readonly Button _btnSignInAgain = new() { Text = "Open it again", AutoSize = true, Visible = false };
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

    /// <summary>
    /// OBS's own sound is muted in HeatCaller's scenes and HeatCaller's
    /// sound isn't playing into them either: the stream may have no sound
    /// (bug hunt 26 #3; StreamObsLook.NoSoundOnStream). The Sound light reads it.
    /// </summary>
    private volatile bool _obsNoSoundOnStream;

    // WHY (30 Nov 2026, bug hunt 26 #2 and #3, lookback): "set up" came to
    // mean whole, so one part missing from HeatCaller's scenes (HeatCaller's
    // sound, after Stream sound was ticked mid-stream) read the same as no
    // scenes at all: the light said OBS was "streaming without HeatCaller's
    // scenes, camera and graphics", which was untrue, and the scene buttons
    // went grey for the rest of the stream. The look now also keeps what is
    // missing, in plain words, for the light to name (StreamInput reads it
    // into StreamChain.Input.ObsMissing). Empty when the collection is
    // whole, not there, or not the one in use; left as it was when OBS
    // didn't say (MissingWordsAfterLook).
    private volatile string _obsMissingWords = string.Empty;

    /// <summary>The laptop's address the last look would have given OBS, or null before the first look of a run (bug hunt 26 #23; ObsHost.FollowIsDue).</summary>
    private volatile string? _followBaseBefore;
    private volatile bool _obsOwnYouTube;
    private volatile int _cameraPicture;
    private volatile bool _cameraWatchClear;
    private readonly CameraWatch _cameraWatch = new();
    private int _obsChoreBusy;
    private DateTime _obsLookNextUtc;
    private DateTime _cameraShotNextUtc;
    // 30 Nov 2026: the camera not in OBS's list, and screenshots failing in a row.
    private volatile bool _cameraUnplugged;

    // 30 Nov 2026 (asked by Asher after bug hunt 26): with the camera unplugged, what Find cameras could put in its place (StreamNightRules.CameraToFind); null for nothing.
    private volatile string? _cameraOther;
    private volatile string _cameraAwayName = string.Empty;
    private volatile int _cameraShotsFailed;

    // 30 Nov 2026 (Asher, with Elgato Studio holding the Facecam): an app that may be holding the camera, named on the light (StreamWiring.CameraAppOpen).
    private volatile string _cameraHeldBy = string.Empty;

    // Bug hunt 28 #1 (30 Nov 2026): the last shot of the camera while OBS wasn't showing it, and when (StreamWiring.NotShownPicture). The camera watch's own.
    private CameraFrame? _notShownFrame;
    private DateTime? _notShownUtc;

    // Bug hunt 28 #2 (30 Nov 2026): OBS's program scene read by the camera watch with the camera not shown, for the tick;
    // whether Starting soon was decided on this connection; and whether this run has seen OBS streaming (StreamWiring.PreLiveShowsStartingSoon).
    private volatile string? _notShownProgramScene;

    // WHY (1 Dec 2026, bug hunt 29 lookback): "decided" was a yes or no let go only when OBS went away, so with
    // HeatCaller and OBS both left running overnight the next night's first look never happened. Kept now as the
    // race night it was decided in (StreamTonight.NightOf, 6am to 6am; 0 for not decided), read from two threads.
    private long _preLiveDecidedNightTicks;

    private DateTime? PreLiveDecidedNight
    {
        get => Interlocked.Read(ref _preLiveDecidedNightTicks) is var ticks and not 0 ? new DateTime(ticks) : null;
        set => Interlocked.Exchange(ref _preLiveDecidedNightTicks, value?.Ticks ?? 0);
    }

    /// <summary>Whether Starting soon before going live is decided for the race night it is now (StreamWiring.PreLiveDecidedTonight).</summary>
    private bool PreLiveDecidedNow(DateTime nowNight) => StreamWiring.PreLiveDecidedTonight(PreLiveDecidedNight, nowNight);

    // Bug hunt 29 #C1a (1 Dec 2026): the race night the stream was last seen started in this run, and the
    // opening or closing card the night wanted at the last tick (StreamWiring.NightStartedAfterTick), in place of a
    // "seen this run" that was never let go at 6am.
    private DateTime? _streamStartedNight;
    private string _topTailSeen = string.Empty;

    // 30 Nov 2026 (Asher): Camera card pictures missed in a row (StreamWiring.CameraCardShowsPicture).
    private int _cameraCardFails;

    // 30 Nov 2026 (Asher: "I had to click find cameras for the elgato to show"): the club's camera is back in OBS's list while a stand-in is in the source, and whether the swap back was asked for.
    private volatile bool _cameraBackDue;

    // Bug hunt 27 M2, L2 (30 Nov 2026): a swap back running, when one may next be tried, and whether the on-air words were said for this return (StreamWiring.CameraBackStepFor).
    private bool _cameraBackRunning;

    // Bug hunt 27 lookback (30 Nov 2026): this run has seen the club's camera away, so a laptop camera in OBS gives way when it comes back (StreamWiring.LaptopCameraGivesWay).
    private volatile bool _cameraBackLaptopGivesWay;
    private DateTime _cameraBackNextUtc = DateTime.MinValue;
    private bool _cameraBackSaidOnAir;

    // The camera the camera watch last saw named in HeatCaller's camera source (bug hunt 27 M2: whose picture is moving).
    private volatile string _cameraInObs = string.Empty;

    // 30 Nov 2026 (Asher): restarts HeatCaller made by itself for the camera's current problem
    // (StreamWiring.AutoRestartCameraDue; bug hunt 27 M1: counted by StreamWiring.AutoRestartCountAfter).
    private StreamWiring.AutoRestartCount _autoRestart = StreamWiring.AutoRestartCount.Fresh;

    // Bug hunt 28 lookback: the app last named as using the camera, and whether a try was given back this spell (StreamWiring.AutoRestartAfterAppGone).
    private string _autoRestartHeldBy = string.Empty;
    private bool _autoRestartGivenBack;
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

    // Bug hunt 29 #C2 (1 Dec 2026): _weStartedRecording is kept on disk too (ObsRecordingNote), read back once;
    // whether OBS has been seen recording since HeatCaller started it, and whether OBS's answers have been in once
    // this run (StreamWiring.RecordingOursAfter). Only touched on the window's thread, but for the start's own answer.
    private bool _recordNoteRead;
    private bool _recordSeenSinceStart;
    private bool _recordAnsweredThisRun;

    // Bug hunt 29 #C6 (1 Dec 2026): the auto restart's tries were given back once for OBS going away this spell (StreamWiring.AutoRestartAfterObsGone).
    private bool _autoRestartObsGaveBack;

    /// <summary>Where the note that HeatCaller started OBS's recording is kept (tests point it elsewhere).</summary>
    internal string RecordingNotePath { get; set; } = ObsRecordingNote.DefaultPath;

    /// <summary>
    /// Reads the note back once a run: HeatCaller started OBS's recording,
    /// before a restart (bug hunt 29 #C2) - taken only for the recording it
    /// was written for (StreamWiring.RecordingNoteTaken).
    /// </summary>
    private void ReadRecordingNoteOnce(ObsStatus status)
    {
        if (_recordNoteRead)
        {
            return;
        }

        _recordNoteRead = true;

        // WHY (1 Dec 2026, bug hunt 29 lookback): any recording OBS had within
        // 20 hours of the note was taken for HeatCaller's, so the club's own,
        // started the next afternoon, was stopped with the stream.
        var taken = StreamWiring.RecordingNoteTaken(ObsRecordingNote.Read(RecordingNotePath), DateTime.UtcNow, status.Recording, status.RecordingSinceUtc);
        NoteRecordingOurs(taken);
    }

    // Bug hunt 29 lookback: the flag and the note on disk change together, never one thread's flag with another's note.
    private readonly object _recordNoteLock = new();

    /// <summary>
    /// Sets whether HeatCaller started OBS's recording, and the note on disk
    /// with it, as one step: not ours removes the note; ours writes
    /// <paramref name="startedUtc"/> as its time, or keeps the note that
    /// is there when it is null (one read back).
    /// WHY (1 Dec 2026, bug hunt 29 lookback): the start's answer set the
    /// flag and wrote the note on another thread from the tick's own let-go
    /// and stop, so one could land between the other's two halves: the flag
    /// off with the note still on disk, or on with the note gone.
    /// </summary>
    private void NoteRecordingOurs(bool ours, DateTime? startedUtc = null)
    {
        lock (_recordNoteLock)
        {
            _weStartedRecording = ours;

            if (!ours || startedUtc is not null)
            {
                ObsRecordingNote.Write(RecordingNotePath, ours ? startedUtc : null);
            }
        }
    }

    // ---- YouTube (S5) ----

    private readonly GoogleHttp _ytHttp = new(new HttpClient { Timeout = TimeSpan.FromSeconds(30) });
    private volatile YouTubeAuth? _ytAuth;
    private volatile YouTubeLive? _ytApi;
    private volatile YouTubeSignedIn? _ytSignedIn;
    private volatile string? _ytProblem;
    private int _ytTickBusy;
    private volatile bool _ytResumeDue;

    // Bug hunt 27 M6: Google dropped the sign-in, and nobody has signed in
    // or out since. The YouTube row says so, with Sign in with YouTube.
    private volatile bool _ytSignInLost;

    // WHY (30 Nov 2026, bug hunt 28 M6 lookback): the channel whose sign-in
    // Google dropped. Without it, signing back in mid-stream knew no channel
    // to match, so it was either refused or told the director the stream
    // carried on with a pasted link. Cleared wherever _ytSignInLost is.
    private volatile string? _ytLostChannelId;

    // WHY (30 Nov 2026, bug hunt 28 lookback): its name, so a sign-in to
    // another channel can say which one to sign in with, rather than that
    // HeatCaller "kept the channel it had" with nothing signed in.
    private volatile string? _ytLostChannelTitle;

    // Bug hunt 26 #14: how many tries in a row YouTube didn't answer, and
    // when the next is due. Only touched on the window's thread.
    private int _ytResumeTries;
    private DateTime _ytResumeNextUtc;

    // Bug hunt 26 #28: the sign-in that is waiting for the browser (null
    // when none is), and a press that asked for it to be started again.
    // Only touched on the window's thread.
    private CancellationTokenSource? _signInWait;
    private bool _signInAgain;
    private bool _signInAgainChoose;

    private readonly HttpClient _testHttp = new() { Timeout = TimeSpan.FromSeconds(5) };

    private static Label StreamLine(string text) => new() { Text = text, AutoSize = true, UseMnemonic = false };

    /// <summary>The line under the sign-in buttons that links YouTube's terms and HeatCaller's YouTube privacy wording.</summary>
    private static LinkLabel YouTubeTermsLink()
    {
        var link = new LinkLabel
        {
            Text = YouTubeWords.TermsLine,
            AutoSize = true,
            UseMnemonic = false,
            LinkColor = AppTheme.Accent,
            ActiveLinkColor = AppTheme.Accent,
            VisitedLinkColor = AppTheme.Accent,
        };

        link.Links.Clear();

        foreach (var (start, length, url) in YouTubeWords.TermsLinks)
        {
            link.Links.Add(start, length, url);
        }

        link.LinkClicked += (_, e) =>
        {
            if (e.Link?.LinkData is string url)
            {
                AppSupport.Open(url);
            }
        };

        return link;
    }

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
        // Bug hunt 29 lookback: the saved camera's twin, as known from earlier runs, before Go live can ask (NoteCameraTwin).
        NoteCameraTwin(null);

        _streamFlow = new StreamNightFlow(new StreamNightParts
        {
            Settings = _settings,
            Obs = () => _obsLink,
            Tonight = () => _streamTonight,
            YouTube = () => _ytApi,
            SignedIn = () => _ytSignedIn is not null,
            // WHY (30 Nov 2026, bug hunt 26 #1): the plan didn't say whose
            // channel it was for, so a broadcast saved under one channel
            // could be asked about, taken or thrown away as another. With
            // the signed-in channel's id in it, the same channel signing in
            // again goes back onto tonight's broadcast and another doesn't.
            Plan = () => YouTubeNightPlan.For(_settings, PinMailer.ClubName(_settings), DateTime.Now, _ytSignedIn?.ChannelId),
            ObsCollectionCurrent = () => _obsCollectionCurrent,

            // Bug hunt 26 #2: whether OBS holds everything Set up OBS makes, as the last look read it.
            ObsSetUpWhole = () => SetUpWholeNow(_obsCollectionKnown, _obsHasCollection),
            RaceScene = () => ObsScenes.For(_settings, _race.State),
            LaptopAddress = OverlayBase,
            // WHY (30 Nov 2026, bug hunt 26 #23): with OBS on another PC the
            // laptop can have no address to give it while the server runs.
            // The flow took "no address" for "the server is off" and said to
            // start a server that was already running.
            ServerRunning = () => _webServer.IsRunning,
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

            // 1 Dec 2026 (NetworkReach): the last read for words and plans; a fresh one, off this thread, for the steps that act on it.
            Reach = () => ReachSnapshot(),
            ReadReach = ReadReachAsync,
            LetObsPcIn = LetOthersInAsync,
            ObsPcAskedUtc = ObsPcAskedUtc,
            Online = ct => NetCheck.AskAsync(NetHttp, ct),
            MeasureUpload = ct => UploadCheck.MeasureAsync((bytes, t) => UploadCheck.SendAsync(UploadHttp, bytes, t), ct),
            // Stream reliability phase 4 (3 Dec 2026): said once when the stream goes through a VPN.
            Vpn = VpnCheck.Now,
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
        page.HostRow(StreamPageLayout.Row.Graphics, StreamHint("Pick and edit the look beside What people see, near the top of this page."));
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
        // Phase 0 (3 Dec 2026): each press goes to the flight recorder first, by its own handler.
        page.GoLiveButton.Click += (_, _) => StreamJournal.Note("Pressed: Go live (beside the main button).");
        page.GoLiveButton.Click += (_, _) => StreamRunMain(Flow.GoLiveAsync, page.GoLiveButton);
        // Bug hunt 29 #P4: the same Stop as the main button's (StreamStop), not the flow's alone.
        page.StopButton.Click += (_, _) => StreamJournal.Note("Pressed: Stop.");
        page.StopButton.Click += (_, _) => StreamStop(page.StopButton);
        page.BeRightBackButton.Click += (_, _) =>
        {
            // Bug hunt 30 P3: held against a double-click, with the main button's (PressBeRightBack).
            StreamJournal.Note("Pressed: Be right back.");
            PressBeRightBack();
            page.BeRightBackButton.Focus();
        };
        // WHY (30 Nov 2026, bug hunt 25 #15, open items): Test the stream
        // only held itself, so it could be started on top of a Go live still
        // running (a test stream started in OBS while tonight's broadcast
        // was being made), and Go live on top of a test. One at a time now.
        page.TestButton.Click += (_, _) => StreamJournal.Note("Pressed: Test the stream.");
        page.TestButton.Click += (_, _) => StreamRunMain(Flow.TestTheStreamAsync, page.TestButton, StreamPageLayout.LongRun.TestTheStream);
        // The guide's step 6 button (3 Dec 2026): the same run, held by the same button.
        page.TestRequested += () => { StreamJournal.Note("Pressed: Test the stream (the guide's step 6)."); StreamRunMain(Flow.TestTheStreamAsync, page.TestButton, StreamPageLayout.LongRun.TestTheStream); };

        // Print the notice is at the top of the page (1 Dec 2026, Asher); it was a button in the Sound row.
        page.PrintNoticeButton.Click += (_, _) => PrintStreamedNotice();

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

        // WHY (30 Nov 2026, bug hunt 26 #28): each of these was turned off
        // while its sign-in waited for the browser - five minutes when the
        // browser tab had been closed - and a press in that time, here or on
        // the YouTube row's own Sign in, was dropped without a word. They
        // stay on now, and a press while one is waiting is answered
        // (SignInToYouTubeAsync holds it to one sign-in at a time itself).
        _btnSignIn.Click += (_, _) => StreamRun(null, ct => SignInToYouTubeAsync(chooseAccount: false, ct));
        _btnSwitchChannel.Click += (_, _) => StreamRun(null, ct => SignInToYouTubeAsync(chooseAccount: true, ct));
        _btnSignOut.Click += (_, _) => StreamRun(_btnSignOut, SignOutOfYouTubeAsync);
        _btnSchedule.Click += (_, _) => StreamRun(_btnSchedule, ScheduleTonightAsync);
        AppTheme.StyleButton(_btnSignIn, AppTheme.ButtonKind.Primary);
        AppTheme.StyleButton(_btnSignInAgain, AppTheme.ButtonKind.Secondary);
        _btnSignInAgain.Click += (_, _) => OpenSignInAgain();
        card.Add(new ButtonBar().With(_btnSignIn, _btnSignInAgain, _btnSwitchChannel, _btnSignOut, _btnSchedule));

        // WHY (5 Dec 2026, Asher, Google verification): YouTube requires a
        // link to its Terms of Service where the app signs in to YouTube, and
        // the page had none. See YouTubeWords.TermsLine.
        card.Add(YouTubeTermsLink());


        // WHY (1 Dec 2026, Asher): Show what viewers see was here - a small
        // player of tonight's YouTube video. It was a second copy of What
        // people see at the top of the page, which shows the same picture as
        // it leaves OBS, so it is gone.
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
        // Bug hunt 26 #3: OBS is looked at again at once, so the Sound light
        // ("the stream may have no sound") and "set up" don't lag up to a
        // minute behind the tick.
        _chkStreamSound.CheckedChanged += (_, _) => { if (!_streamCardsLoading) { _settings.StreamMixEnabled = _chkStreamSound.Checked; _settings.Save(); _obsLookNextUtc = DateTime.MinValue; } };
        card.Add(_chkStreamSound, stretch: false);
        card.Add(_soundLevel);
        card.Add(_soundLeftOff);
        card.Add(_soundAddress);

        // S10: protect the channel. (Print the notice was a button here; it
        // is at the top of the page with the notice's line, 1 Dec 2026.)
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
            KeepChaptersHonest();
            LetLastNightsStripGo(status.Streaming);

            // 30 Nov 2026: a stream problem across the top of every page.
            UpdateStreamAlert(status.Streaming);

            if (!videoOn)
            {
                _bitrateKbps = 0;
                _bytesAt = null;

                // WHY (30 Nov 2026, bug hunt 26 #27): this returned before
                // the only place the last pictures were cleared, and that
                // place only cleared them when OBS went away. With Race
                // video turned off the header said so while What people see
                // kept its last frame, captioned "OBS is showing: Racing",
                // and the camera's last picture went on being handed to the
                // graphics editor and the web server. Cleared here every
                // second while it is off (a picture that was already on its
                // way from OBS is cleared the second after it lands); still
                // nothing is asked of OBS while Race video is off.
                // (ClearStreamPictures is beside StreamPageTick, which
                // clears the same things when OBS goes away.)
                ClearStreamPictures();
                return;
            }

            // Bug hunt 25 #19: since when OBS, streaming, has taken none of HeatCaller's sound.
            NoteSoundListeners(status.Connected && status.Streaming, now);

            // WHY (29 Nov 2026, bug hunt 25 #43): a new race night's YouTube
            // allowance was only started again when Go live was pressed. With
            // HeatCaller left open from a night the allowance ran out, the
            // YouTube row stayed amber ("too many requests today") and the
            // background watch skipped its calls all the next night, until
            // that press. Asked here every tick: backoff left over is cleared
            // when the race night changes, and a used-up allowance is let go
            // when YouTube's own day turns (bug hunt 26 #20), not at 6am.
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
            // WHY (30 Nov 2026, bug hunt 26 #22): for a moment after every
            // reconnect OBS's status reads "connected, not streaming, not
            // recording" until each of the two answers arrives. A tick
            // landing between them read a stream still running as stopped:
            // HeatCaller stopped its own recording mid-stream and started a
            // second file, or asked for a recording OBS already had and
            // left "Starting the recording didn't work" on the card. The
            // rule waits now until both answers are in on this connection.
            if (obs is not null && status.Connected && status.StreamAndRecordKnown)
            {
                // WHY (1 Dec 2026, bug hunt 29 #C2): the note that HeatCaller
                // started the recording was only in memory and only let go by
                // HeatCaller's own stop: forgotten by a restart mid-stream (OBS
                // then recorded all night, and Set up OBS was refused), and kept
                // when OBS closing ended the recording (so the club's own later
                // recording was stopped). Read back from disk once, and let go
                // when OBS says it isn't recording (StreamWiring.RecordingOursAfter).
                // Bug hunt 29 lookback: only for the recording the note was written for (StreamWiring.RecordingNoteTaken).
                ReadRecordingNoteOnce(status);
                var wasOurs = _weStartedRecording;
                (var ours, _recordSeenSinceStart) = StreamWiring.RecordingOursAfter(wasOurs, _recordSeenSinceStart, !_recordAnsweredThisRun, status.Recording);
                _recordAnsweredThisRun = true;

                if (wasOurs && !ours)
                {
                    NoteRecordingOurs(false);
                }

                var step = StreamWiring.RecordStepFor(_settings.StreamRecordLocally, _wasStreaming, status.Streaming, status.Recording, _weStartedRecording);
                // WHY (30 Nov 2026, bug hunt 26 #16): Be right back stayed "on"
                // in HeatCaller when the stream ended from OBS's own Stop
                // Streaming, OBS closing, or YouTube ending it. The button
                // went on reading "Back to the race" with nothing streaming,
                // and the next stream sat on Starting soon through the racing
                // because scene switching was still held. A stream seen to
                // stop takes it off.
                // WHY (30 Nov 2026, bug hunt 26 #16, lookback): it was taken
                // off on every stop, also while OBS was still showing the Be
                // right back scene (the stream dropped, a wrong click on
                // Stop Streaming, OBS restarted). When that stream started
                // again HeatCaller's own Be right back never put the race
                // back as the camera moved again (the flag it needs had
                // gone), so viewers stayed on Be right back; the page
                // offered "Be right back" as if it were off; and a
                // director's own was switched away by the next race state
                // while they were still fixing. OBS is asked now what it is
                // showing (asked fresh: the page's own note of the scene is
                // only kept up while the Stream page is on screen), and Be
                // right back comes off only when OBS says it is showing
                // something else. No answer leaves it on: Go live's own
                // clear, Stop and Back to the race still take it off.
                if (StreamStopAsksObsItsScene(_wasStreaming, status.Streaming, Flow.BeRightBack))
                {
                    var stopped = obs;
                    _ = StreamBackground(async ct =>
                    {
                        var scene = await ProgramSceneAsync(stopped, ct);
                        StreamPost(() =>
                        {
                            if (StreamStoppedTakesBeRightBackOff(wasStreaming: true, streamingNow: false, Flow.BeRightBack, scene))
                            {
                                Flow.SetBeRightBack(false);
                            }
                        });
                    });
                }

                _wasStreaming = status.Streaming;

                if (step == StreamWiring.RecordStep.Start)
                {
                    _ = StreamBackground(async ct =>
                    {
                        var r = await ObsSetup.StartRecordAsync(obs, ct);

                        // Only ever set: a failed second start mustn't forget one HeatCaller started.
                        if (r.Done)
                        {
                            // Bug hunt 29 #C2: kept on disk, so a restart mid-stream still stops it; not let go until OBS is seen recording.
                            // Bug hunt 29 lookback: the flag and the note together (NoteRecordingOurs).
                            NoteRecordingOurs(true, DateTime.UtcNow);
                        }

                        StreamPost(() => _obsSays.Text = r.Words);
                    });
                }
                else if (step == StreamWiring.RecordStep.Stop)
                {
                    NoteRecordingOurs(false);
                    _recordSeenSinceStart = false;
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
                _cameraOther = null;
                _cameraAwayName = string.Empty;
                _cameraShotsFailed = 0;
                _cameraHeldBy = string.Empty;
                _cameraBackDue = false;
                _cameraBackNextUtc = DateTime.MinValue;
                _cameraBackSaidOnAir = false;
                _cameraInObs = string.Empty;
                _cameraListBefore = null;
                _cameraInObsBefore = null;

                // Bug hunt 28 #2: the next connection gets its own look at OBS's scene.
                PreLiveDecidedNight = null;
                _notShownProgramScene = null;

                // WHY (1 Dec 2026, bug hunt 29 #C6): the auto restart's count
                // outlived OBS, so with its tries used up the same camera
                // problem in the reopened OBS got no restart by itself. The
                // tries are given back once a spell of trouble (so a link that
                // keeps dropping can't restart the camera for ever).
                (_autoRestart, _autoRestartObsGaveBack) = StreamWiring.AutoRestartAfterObsGone(_autoRestart, _autoRestartObsGaveBack);
            }

            // WHY (30 Nov 2026, bug hunt 28 #2): OBS opened on last night's
            // That's it for tonight, which has no camera, so nothing about
            // the camera was checked before going live and the auto Restart
            // camera never ran. Once a connection, before anything is
            // streamed in this run, Starting soon goes up so the camera is
            // checked (StreamWiring.PreLiveShowsStartingSoon).
            // Bug hunt 28 lookback: a recording seen this run counts too (its closing card is tonight's own).
            // WHY (1 Dec 2026, bug hunt 29 #C1a): kept as the race night it was
            // seen in, so it lets go at 6am; the card the night asked for counts
            // from when it was asked, not for as long as it is remembered.
            var nightNow = StreamTonight.NightOf(now);
            _streamStartedNight = StreamWiring.NightStartedAfterTick(_streamStartedNight, nightNow, status.Streaming || status.Recording, _topTailSeen, Flow.TopTailWanted);
            _topTailSeen = Flow.TopTailWanted;

            if (obs is not null && status.Connected && _notShownProgramScene is { } seenScene && status.StreamAndRecordKnown)
            {
                _notShownProgramScene = null;

                // WHY (1 Dec 2026, bug hunt 30 N2): Be right back lived only in
                // memory. HeatCaller restarted mid-stream with it on air came
                // back with it off, and the next heat staged or started took
                // OBS off Be right back by itself, showing viewers what the
                // director was hiding. OBS still on Be right back while
                // streaming, at the first look of this run, is held again; the
                // director takes it off with Back to the race, as before.
                if (BeRightBackTakenUpAtStart(seenScene, status.Streaming, Flow.BeRightBack, _brbLookedAtStart))
                {
                    // WHY (1 Dec 2026, bug hunt 30 lookback NL3): every one was
                    // taken up as the director's, HeatCaller's own for a frozen
                    // camera too, so the race never came back by itself when the
                    // picture did, and only a log line said so. HeatCaller's own,
                    // by its note, stays its own; either way the page says which.
                    var ours = AutoBeRightBackOursAtStart(ObsRecordingNote.Read(AutoBrbNotePath), DateTime.UtcNow, status.Duration, _settings.StreamAutoBeRightBack);
                    _autoBrbOn = ours;
                    _autoBrbDone |= ours;
                    Flow.SetBeRightBack(true);
                    SayLive(ours ? BeRightBackKeptOurs : BeRightBackKeptDirectors);
                    OnClientRawMessage($"{AppTime.LogStampNow()}  [video] OBS was still on Be right back: {(ours ? "HeatCaller's own" : "held until Back to the race")}.");
                }
                else if (!_brbLookedAtStart && !_autoBrbOn)
                {
                    ForgetAutoBrbNote(); // Bug hunt 30 lookback NL3: a note from an earlier stream goes.
                }

                _brbLookedAtStart = true;
                var preLiveDecided = PreLiveDecidedNow(nightNow);
                var nightStarted = StreamWiring.NightStartedTonight(_streamStartedNight, nightNow,
                    _streamTonight?.PiecesTonight(now).Count(p => StreamTonight.NightOf(p.StartedUtc) == nightNow) ?? 0, _weStartedRecording);
                var startingSoon = StreamWiring.PreLiveShowsStartingSoon(preLiveDecided, status.StreamAndRecordKnown, status.Streaming, status.Recording,
                    seenScene, Flow.BeRightBack, _autoBrbOn, nightStarted, _streamMainRunning);

                // WHY (1 Dec 2026, bug hunt 29 #C1b): used up on every look, also
                // when the only "no" was a long run going (Fix all starting OBS),
                // so OBS stayed on That's it for tonight. Decided after the run.
                var dueWithoutLongRun = StreamWiring.PreLiveShowsStartingSoon(preLiveDecided, status.StreamAndRecordKnown, status.Streaming, status.Recording,
                    seenScene, Flow.BeRightBack, _autoBrbOn, nightStarted, longRunGoing: false);
                PreLiveDecidedNight = StreamWiring.PreLiveNightAfter(StreamWiring.PreLiveDecidedAfterLook(dueWithoutLongRun, _streamMainRunning), nightNow);

                // WHY (30 Nov 2026, bug hunt 28 lookback): OBS was switched with
                // automatic scene switching off; now only with it on, else the
                // director is told to press Starting soon (StreamWiring.PreLiveStepFor).
                var step = StreamWiring.PreLiveStepFor(startingSoon, _settings.ObsSwitchScenes);

                if (step == StreamWiring.PreLiveStep.SwitchToStartingSoon)
                {
                    obs.SwitchTo(ObsSetupPlan.StartingSoon);
                }

                if (step != StreamWiring.PreLiveStep.None)
                {
                    var words = step == StreamWiring.PreLiveStep.SwitchToStartingSoon
                        ? StreamWiring.PreLiveStartingSoonWords(seenScene)
                        : StreamWiring.PreLivePressStartingSoonWords(seenScene);
                    _obsSays.Text = words;
                    OnClientRawMessage($"{AppTime.LogStampNow()}  [video] {words}");
                }
            }

            // WHY (30 Nov 2026, Asher: "I had to click find cameras for the
            // elgato to show"): the club's camera plugged back in only went
            // back into OBS on a press or the next connection to OBS, so the
            // laptop's webcam (the stand-in) stayed on the stream. The camera
            // watch now sees the club's camera back in OBS's list within 5 s,
            // and the same fill a connection runs puts it back. It only ever
            // puts the club's own saved camera back
            // (StreamNightRules.GoesBackToSavedCamera); a camera a person
            // picked in OBS is left alone. Bug hunt 27 (M2, L2, L3): never
            // on air, again every 30 s when it didn't happen, and only for a
            // stand-in HeatCaller put in (StreamWiring.CameraBackStepFor).
            // 30 Nov 2026 (Asher: "can we auto click restart camera for the
            // user when it's amber?"): HeatCaller presses Restart camera
            // itself for an amber camera light, a few times at most
            // (StreamWiring.AutoRestartCameraDue).
            var cameraInput = obs is not null && status.Connected ? StreamInput() : null;

            if (cameraInput is not null && !_cameraUnplugged)
            {
                var cameraLight = StreamChain.CameraAndObs(cameraInput);

                // WHY (30 Nov 2026, bug hunt 27 M1): the count was reset on
                // any tick the light stopped asking for a restart, and the
                // restart itself makes the picture "not known yet", so it was
                // always try 1 of 3, every few seconds. Counted by the pure
                // rule now, which resets only on a moving picture or a new problem.
                _autoRestart = StreamWiring.AutoRestartCountAfter(_autoRestart, cameraLight, cameraInput.Picture, cameraInput.CameraShotsFailing);
                _autoRestartObsGaveBack = StreamWiring.AutoRestartObsGivenBackAfter(_autoRestart, _autoRestartObsGaveBack);

                // Bug hunt 28 lookback: an app named that didn't hold the restart back, now closed, gives one try back.
                var heldByNow = cameraInput.ObsOnThisPc ? _cameraHeldBy : string.Empty;
                (_autoRestart, _autoRestartGivenBack, _autoRestartHeldBy) = StreamWiring.AutoRestartAfterAppGone(_autoRestart, _autoRestartGivenBack, _autoRestartHeldBy, heldByNow,
                    StreamWiring.CameraProblemOf(cameraLight, cameraInput.Picture, cameraInput.CameraShotsFailing) != StreamWiring.CameraProblem.None);

                // Bug hunt 27 L4: an app here only holds the camera with OBS on this laptop.
                // Bug hunt 27 L5: never under Go live, Set up OBS or Fix all.
                if (StreamWiring.AutoRestartMayRun(_streamMainRunning)
                    // Bug hunt 28 #3: only an app on the known camera-app list holds the restart back.
                    && StreamWiring.AutoRestartCameraDue(cameraLight, StreamWiring.AppBlocksAutoRestart(StreamWiring.AppHoldsCamera(cameraInput.ObsOnThisPc, _cameraHeldBy), _cameraHeldBy), _autoRestart.Tries, _autoRestart.LastUtc, now))
                {
                    _autoRestart = _autoRestart with { Tries = _autoRestart.Tries + 1, LastUtc = now };
                    var tryNumber = _autoRestart.Tries;
                    OnClientRawMessage($"{AppTime.LogStampNow()}  [video] HeatCaller is restarting the camera by itself (try {tryNumber} of {StreamWiring.AutoRestartTries}). The light said: {cameraLight.Words}");
                    StreamRun(null, async ct =>
                    {
                        // WHY (30 Nov 2026, bug hunt 27 L5): "restarted the
                        // camera by itself" was said whatever OBS answered.
                        // The words come from what happened now, and a long
                        // run started meanwhile keeps its own progress line.
                        _streamPage?.RowWorking(StreamPageLayout.Row.CameraAndObs, StreamWiring.AutoRestartingWords(tryNumber));

                        ObsResult? result;

                        try
                        {
                            result = await RestartCameraQuietAsync(ct);
                        }
                        finally
                        {
                            _streamPage?.RowWorking(StreamPageLayout.Row.CameraAndObs, null);
                        }

                        if (StreamWiring.AutoRestartWords(tryNumber, result) is { } words)
                        {
                            OnClientRawMessage($"{AppTime.LogStampNow()}  [video] {words}");

                            if (StreamWiring.AutoRestartMayRun(_streamMainRunning))
                            {
                                _obsSays.Text = words;
                            }
                        }
                    });
                }
            }

            // Bug hunt 27 M2: the club's camera put back has given a moving picture, so the stand-in is forgotten.
            if (_streamFlow is { StandInAwaitingPicture: true } flow && (StreamChain.Picture)_cameraPicture == StreamChain.Picture.Moving
                && _cameraInObs.Length > 0 && _cameraInObs != flow.StandInCamera)
            {
                flow.SavedCameraGavePicture();
            }

            var backStep = cameraInput is null
                ? StreamWiring.CameraBackStep.None
                : StreamWiring.CameraBackStepFor(_cameraBackDue, StreamChain.CameraOnAir(cameraInput), _cameraBackRunning, _cameraBackSaidOnAir, _cameraBackNextUtc, now);

            if (!_cameraBackDue)
            {
                _cameraBackNextUtc = DateTime.MinValue;
                _cameraBackSaidOnAir = false;
            }

            if (backStep == StreamWiring.CameraBackStep.SayFindCameras)
            {
                // Bug hunt 27 M2: on air the working stand-in stays; the director is told once.
                _cameraBackSaidOnAir = true;
                var words = StreamWiring.CameraBackOnAirWords(_settings.StreamCameraName ?? string.Empty);
                _obsSays.Text = words;
                OnClientRawMessage($"{AppTime.LogStampNow()}  [video] {words}");
            }
            else if (backStep == StreamWiring.CameraBackStep.SwapBack && obs is not null)
            {
                // Bug hunt 27 L2: one that doesn't happen is tried again later, not given up on.
                _cameraBackRunning = true;
                _cameraBackNextUtc = now + StreamWiring.CameraBackRetry;
                StreamRun(null, async ct =>
                {
                    try
                    {
                        // Bug hunt 27 L3: the watch only swaps back a stand-in HeatCaller put in.
                        var doubt = await Flow.FillCameraAsync(obs, ct, pickIfMissing: false, laptopCameraGivesWay: _cameraBackLaptopGivesWay);

                        if (Flow.SavedCameraPutBack)
                        {
                            // WHY (30 Nov 2026, bug hunt 27 M2): the camera
                            // watch kept judging the club's camera against
                            // the stand-in's old pictures. Cleared, as a
                            // camera put in from the Camera box clears it.
                            _cameraWatchClear = true;
                            _cameraPicture = (int)StreamChain.Picture.Unknown;
                            _cameraBackDue = false;
                        }

                        if (doubt is not null)
                        {
                            _obsSays.Text = doubt;
                        }

                        _obsLookNextUtc = DateTime.MinValue;
                    }
                    finally
                    {
                        _cameraBackRunning = false;
                    }
                });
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
                // Once per freeze, whoever put Be right back on.
                _autoBrbDone = true;

                // WHY (30 Nov 2026, bug hunt 26 #25): a Be right back the
                // director had put on by hand was taken over here as
                // HeatCaller's own when the camera froze, so when the
                // picture came back HeatCaller put the race on air by
                // itself - in the middle of whatever the director had gone
                // to Be right back to fix. One already on is the director's
                // and is left alone: only they take it off. The freeze still
                // counts as dealt with, so pressing Back to the race while
                // the picture is still stopped isn't undone at once.
                if (AutoBeRightBackGoesOn(ruleSaysGo: true, onAlready: Flow.BeRightBack))
                {
                    obs.SwitchTo(ObsSetupPlan.BeRightBack);

                    // F5 (29 Nov 2026, the fix guide): HeatCaller put it on, so it takes it off when the picture's back.
                    _autoBrbOn = true;
                    SayLive("The camera picture stopped, so OBS shows Be right back. HeatCaller puts the race back on when the picture's back.");
                    Flow.SetBeRightBack(true);
                }
            }

            StreamPageTick(obs, status.Connected, picture, now);

            // C3, C4 (one-click plan): once a connection, the Camera box is filled
            // from OBS and an empty camera source gets the camera there's no doubt about.
            if (obs is not null && status.Connected && !status.Streaming && !_camerasListed && (_obsCollectionCurrent || Flow.SetUpThisRun))
            {
                _camerasListed = true;
                StreamRun(null, async ct =>
                {
                    // WHY (30 Nov 2026, bug hunt 26 #4, lookback): this fill
                    // is nobody's press. With HeatCaller and OBS opened
                    // before the club's camera was plugged in, it put the
                    // only camera OBS listed - the laptop's own webcam - in
                    // the source and remembered it over the club's camera:
                    // a green light, and viewers got the desk. Unasked, a
                    // saved camera OBS doesn't list is now left alone and
                    // said to be not plugged in (the fill is told not to pick). A
                    // press by the director (Find cameras, the Camera box,
                    // Go live) still picks.
                    if (await Flow.FillCameraAsync(obs, ct, pickIfMissing: false) is { } doubt)
                    {
                        _obsSays.Text = doubt;
                    }
                    else
                    {
                        // WHY (30 Nov 2026, bug hunt 26 #4): "nothing to do"
                        // also comes back when OBS didn't answer, or didn't
                        // give its camera list, and this took it for "has a
                        // camera" and cleared the missing flag on no
                        // evidence. The look reads the source and the list
                        // itself and decides; it is asked to look now.
                        _obsLookNextUtc = DateTime.MinValue;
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
                // WHY (30 Nov 2026, bug hunt 26 #2 and #21, lookback): the
                // next look was put a minute on even when this one never
                // started because an OBS chore was still running. A "look
                // now" asked for in that moment (Set up OBS finishing, the
                // Stream sound tick) was lost, and the card said "not set up
                // yet" for up to a minute after "OBS is set up for
                // HeatCaller." The minute is only counted from a look that
                // really started; one that didn't is tried again next second.
                _obsLookNextUtc = NextLookAfter(ObsChore(obs, LookAtObsAsync), now, _obsLookNextUtc);
            }
            else if (!status.Connected)
            {
                _obsLookNextUtc = DateTime.MinValue;

                // Nothing is known about OBS's sound while it can't be asked.
                _obsNoSoundOnStream = false;
            }

            // S5.12: after a restart, back onto tonight's broadcast rather than a new one.
            // WHY (30 Nov 2026, bug hunt 26 #14): this was tried once. With
            // HeatCaller restarted mid-stream before the internet was back,
            // YouTube didn't answer and nothing asked again: no viewer
            // count, Stop never reached YouTube and no chapters, all night,
            // under the words "HeatCaller will try again". It does now:
            // when YouTube didn't answer, again after a minute and a half,
            // then two minutes, then every five (YouTubeNight.ResumeAgainAfter).
            // A refusal (sign in again) is not asked again by the clock, only
            // after the next sign-in. The day's allowance gone is asked again
            // every five minutes (bug hunt 30 N1, ResumeNext).
            if (_ytResumeDue && now >= _ytResumeNextUtc && _ytSignedIn is not null && Flow.NightFor() is { } resumed)
            {
                _ytResumeDue = false;
                _ = StreamBackground(async ct =>
                {
                    YouTubeResume how;

                    try
                    {
                        how = await resumed.TryResumeAsync(ct);
                    }
                    catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or JsonException
                        || (ex is OperationCanceledException && !ct.IsCancellationRequested))
                    {
                        // Nothing came back at all: the same as YouTube not answering.
                        how = YouTubeResume.NoAnswer;
                    }

                    StreamPost(() => AfterResumeTry(resumed, how));
                });
            }

            TickYouTube();
        }
        catch (Exception)
        {
            // A part not built yet, or closing, or anything else: the next
            // tick tries again. Never thrown into the window's message loop.
        }
    }

    /// <summary>
    /// Whether HeatCaller's own Be right back goes on now (bug hunt 26 #25):
    /// the camera rule says go (StreamWiring.ShouldGoBeRightBack) and Be
    /// right back isn't on already. One that is on already was put there by
    /// the director, and is theirs to take off. Pure.
    /// </summary>
    internal static bool AutoBeRightBackGoesOn(bool ruleSaysGo, bool onAlready) => ruleSaysGo && !onAlready;

    // Bug hunt 30 N2 (1 Dec 2026): whether this run has had its first look at OBS's program scene. Set on the window's thread and by the camera watch (bug hunt 31 N1).
    private volatile bool _brbLookedAtStart;

    /// <summary>
    /// Whether Be right back already on air is taken up at the first look at
    /// OBS's program scene in this run (bug hunt 30 N2): OBS shows Be right
    /// back while streaming, HeatCaller isn't holding it, and this is the
    /// first look. Only the first: a later reconnect in the same run keeps
    /// what HeatCaller holds, so a Back to the race made up after a drop is
    /// not undone. Pure.
    /// </summary>
    internal static bool BeRightBackTakenUpAtStart(string? programScene, bool streaming, bool held, bool lookedBefore) =>
        !lookedBefore && streaming && !held && programScene == ObsSetupPlan.BeRightBack;

    /// <summary>What the page says when Be right back HeatCaller put on before a restart is still on air (bug hunt 30 lookback NL3).</summary>
    internal const string BeRightBackKeptOurs = "OBS is still on Be right back from before HeatCaller restarted. HeatCaller puts the race back on when the camera picture's back.";

    /// <summary>What the page says when the director's Be right back is still on air after a restart (bug hunt 30 lookback NL3).</summary>
    internal const string BeRightBackKeptDirectors = "OBS is still on Be right back from before HeatCaller restarted. It stays on until you press Back to the race.";

    /// <summary>How far a note's time may sit outside the stream OBS is sending and still be about it (bug hunt 30 lookback NL3).</summary>
    internal static readonly TimeSpan AutoBrbNoteSlack = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Whether Be right back found on air at the first look is HeatCaller's
    /// own, put on for a frozen camera before a restart (bug hunt 30 lookback
    /// NL3): its note is there, written while the stream OBS is sending now
    /// was going (now less OBS's outputDuration), and automatic Be right
    /// back is still on. Anything else is the director's: only Back to the
    /// race takes it off (bug hunt 26 #25). Not known how long OBS has been
    /// streaming: the director's. Pure.
    /// </summary>
    internal static bool AutoBeRightBackOursAtStart(DateTime? noteUtc, DateTime nowUtc, TimeSpan obsStreamingFor, bool autoRuleOn) =>
        autoRuleOn && noteUtc is { } at && obsStreamingFor > TimeSpan.Zero
        && at >= nowUtc - obsStreamingFor - AutoBrbNoteSlack && at <= nowUtc + AutoBrbNoteSlack;

    /// <summary>
    /// When the once-a-minute look is next due (bug hunt 26 #2/#21,
    /// lookback): a minute on from a look that really started; unchanged
    /// when it didn't start, so it is tried again on the next tick and a
    /// "look now" asked for meanwhile is not lost. Pure.
    /// </summary>
    internal static DateTime NextLookAfter(bool lookStarted, DateTime now, DateTime dueBefore) =>
        lookStarted ? now.AddMinutes(1) : dueBefore;

    /// <summary>OBS's program scene as it is now, or null when OBS didn't say. One Get.</summary>
    private static async Task<string?> ProgramSceneAsync(IObsRequests obs, CancellationToken token)
    {
        var current = await obs.RequestAsync("GetCurrentProgramScene", null, ObsAsk, token);
        return ObsJson.Succeeded(current) && ObsJson.Text(ObsJson.Data(current), "currentProgramSceneName") is { Length: > 0 } scene ? scene : null;
    }

    /// <summary>How long after a try refused for the day's allowance the next is due (bug hunt 30 N1).</summary>
    internal static readonly TimeSpan AllowanceGoneAskAgain = TimeSpan.FromMinutes(5);

    /// <summary>
    /// What to do after a try at going back onto tonight's broadcast (bug
    /// hunt 26 #14): ask again only when YouTube didn't answer, after
    /// YouTubeNight.ResumeAgainAfter, or when the day's allowance is gone,
    /// after AllowanceGoneAskAgain (bug hunt 30 N1); any other answer ends
    /// the asking and starts the count again. Pure.
    /// </summary>
    /// <param name="triesBefore">How many tries in a row had gone unanswered before this one.</param>
    internal static (bool Again, int Tries, TimeSpan Wait) ResumeNext(YouTubeResume how, int triesBefore)
    {
        // WHY (1 Dec 2026, bug hunt 30 N1): the day's allowance gone was a
        // refusal, never asked again by the clock, so a restart mid-stream
        // while it was gone stayed off tonight's broadcast all night. It is
        // asked again every five minutes now: the quota guard refuses unsent
        // until YouTube's day turns, so nothing is spent asking.
        if (how == YouTubeResume.AllowanceGone)
        {
            return (true, 0, AllowanceGoneAskAgain);
        }

        if (how != YouTubeResume.NoAnswer)
        {
            return (false, 0, TimeSpan.Zero);
        }

        var tries = Math.Max(0, triesBefore) + 1;
        return (true, tries, YouTubeNight.ResumeAgainAfter(tries));
    }

    /// <summary>On the window's thread: how the try went, and when the next is due if YouTube didn't answer.</summary>
    private void AfterResumeTry(YouTubeNight asked, YouTubeResume how)
    {
        // A sign-in, a sign-out or new sign-in details since: that try was
        // for a broadcast object HeatCaller no longer uses, and whatever
        // replaced it has asked (or will ask) for itself.
        if (_streamFlow is not { } flow || !ReferenceEquals(flow.Night, asked))
        {
            // Unanswered (or the allowance gone, bug hunt 30 N1), and nothing has asked for the new one yet: the next tick does, once.
            if (how is YouTubeResume.NoAnswer or YouTubeResume.AllowanceGone)
            {
                _ytResumeDue = true;
            }

            return;
        }

        var next = ResumeNext(how, _ytResumeTries);
        _ytResumeTries = next.Tries;

        if (next.Again)
        {
            _ytResumeNextUtc = DateTime.UtcNow + next.Wait;
            _ytResumeDue = true;
        }
    }

    /// <summary>Asks for a try at going back onto tonight's broadcast on the next tick, the count started again (bug hunt 26 #1, #14).</summary>
    private void AskForResumeNow()
    {
        _ytResumeTries = 0;
        _ytResumeNextUtc = DateTime.MinValue;
        _ytResumeDue = true;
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
        // Bug hunt 27 M6: say why it is signed out when Google dropped it.
        // Bug hunt 28: while the stream goes out, pasting the link isn't the way back.
        // WHY (30 Nov 2026, bug hunt 28 lookback): this asked YouTubeBusy()
        // while the row asked "live with a video", so about ten minutes after
        // the drop (tonight's night failed, busy went false) the card said
        // "paste tonight's link" beside a row saying to sign in, and while
        // waiting for YouTube it said "the stream still plays" before
        // anything played. Both now use StreamChain.SignInLostWhileLiveFor.
        SetText(_ytWho, signedIn is null && _ytSignInLost
            ? YouTubeWords.SignInLostFor(SignInLostWhileLiveNow())
            : StreamWiring.SignInWords(signedIn, _ytAuth is null ? _ytProblem : null, Environment.MachineName));
        _btnSignIn.Visible = signedIn is null;
        _btnSwitchChannel.Visible = signedIn is not null;
        _btnSignOut.Visible = signedIn is not null;
        _btnSchedule.Visible = ScheduleShows(signedIn is not null, YouTubeBusy());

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
        SetText(_soundLeftOff, StreamMusic.LeftOffWords(SongsThePlayerPlays()) ?? "Every song is marked safe to stream.");
        SetText(_soundAddress, _settings.StreamMixEnabled && _webServer.IsRunning
            // WHY (1 Dec 2026, plans/stream-network-setup-plan.md L14): this
            // always said localhost, the wrong address to type into OBS on
            // another PC. It is the address Set up OBS gives OBS (OverlayBase).
            ? "OBS takes it from " + ObsSetupPlan.StreamAudioUrlFor((OverlayBase(!ObsElsewhere) ?? $"http://localhost:{_webServer.Port}/").TrimEnd('/')) + " (Set up OBS adds it)."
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

    /// <summary>
    /// One OBS chore at a time, off the UI thread; a chore still running
    /// skips the next. True when this one was started, false when it was
    /// skipped (bug hunt 26 #2/#21, lookback: the look's next time is only
    /// put on when the look really started).
    /// </summary>
    private bool ObsChore(IObsRequests obs, Func<IObsRequests, CancellationToken, Task> chore)
    {
        if (Interlocked.Exchange(ref _obsChoreBusy, 1) == 1)
        {
            return false;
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
        return true;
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

        // WHY (30 Nov 2026, bug hunt 26 #2): "set up" was HeatCaller's scene
        // collection being in OBS by name. A Set up OBS that stopped
        // half-way leaves the collection there with scenes or sources
        // missing; this look then read it as set up, the Camera and OBS
        // light went green and Go live skipped Set up OBS and went out on
        // half-built scenes. Set up now means the collection is in use and
        // holds everything Set up OBS makes (StreamObsLook.SetUpFor). When
        // OBS didn't say what the collection holds, what was known before
        // stands: a club that is set up isn't called "not set up" for one
        // slow answer.
        if (SetUpAfterLook(StreamObsLook.SetUpFor(look, _settings.StreamMixEnabled)) is { } whole)
        {
            _obsHasCollection = whole;
            _obsCollectionKnown = true;
        }

        // Bug hunt 26 #2/#3, lookback: what is missing, in words, for the light to name (see _obsMissingWords).
        _obsMissingWords = MissingWordsAfterLook(
            StreamObsLook.SetUpFor(look, _settings.StreamMixEnabled),
            StreamObsLook.MissingFor(look, _settings.StreamMixEnabled),
            _obsMissingWords);

        _obsCollectionCurrent = look.CollectionCurrent;

        // C5: an empty camera source is a missing picture, not a green light.
        // WHY (30 Nov 2026, bug hunt 26 #4): only a camera source naming no
        // camera at all counted as missing. One naming a camera OBS no
        // longer lists (unplugged, another USB port, OBS moved to another
        // PC) kept the light green, and viewers got the graphics on black.
        // Missing now also means OBS's list was read and the camera isn't in
        // it, or is greyed out. When the source or the list couldn't be
        // read, the flag stays as it was: an answer that didn't arrive says
        // nothing against a good camera.
        if (!look.CollectionCurrent)
        {
            _cameraSourceEmpty = false;
        }
        else if (CameraMissingFor((await ObsSetup.CameraStateAsync(obs, token)).State) is { } missing)
        {
            _cameraSourceEmpty = missing;
        }

        _obsTakesDesktopAudio = look.TakesDesktopAudio;

        // Bug hunt 26 #3: OBS's own sound muted and HeatCaller's not playing into it.
        _obsNoSoundOnStream = NoSoundAfterLook(look, _settings.StreamMixEnabled && StreamMix.Current?.Running == true, _obsNoSoundOnStream);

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
        // WHY (30 Nov 2026, bug hunt 26 #23): with OBS on a second PC, every
        // look wrote HeatCaller's guess at the laptop's address back over
        // whatever the source held. A director who had put the right
        // address into OBS by hand (the laptop's address on the cable, say)
        // had it undone within a minute, every minute. A source is only
        // rewritten now when the address it holds no longer reaches this
        // laptop, or the address HeatCaller would give has itself changed
        // since the last look (ObsHost.FollowIsDue). On the same PC it
        // follows as before.
        var samePc = obs.ObsIsThisPc;
        var wantedBase = OverlayBase(samePc);
        var baseBefore = _followBaseBefore;
        var port = _webServer.Port;
        var allFollowed = true;

        foreach (var (input, wanted) in StreamWiring.FollowedSources(look, wantedBase))
        {
            if (!FollowDue(samePc, input == ObsSetupPlan.CardInput ? look.CardUrl : look.OverlayUrl, wantedBase, baseBefore, port))
            {
                continue;
            }

            var moved = await ObsSetup.FollowOverlayAsync(obs, wanted, token, input);
            allFollowed &= moved.Done;
            StreamPost(() => _obsSays.Text = moved.Words);
        }

        // WHY (29 Nov 2026, bug hunt 25 #19): the overlay and the card
        // followed the laptop to a new address and OBS's HeatCaller sound
        // source did not - nothing here looked at it. With OBS on a second
        // PC the graphics came back by themselves and the stream went out
        // with no HeatCaller sound. It follows now, in the same look.
        // Bug hunt 26 #23: and is left alone like the other two when a
        // person put one of the laptop's own addresses in it.
        if (await SoundFollowDueAsync(obs, look, samePc, wantedBase, baseBefore, port, token)
            && await StreamWiring.FollowSoundAsync(obs, look, OverlayBase(obs.ObsIsThisPc), token) is { } sound)
        {
            allFollowed &= sound.Done;
            StreamPost(() => _obsSays.Text = sound.Words);
        }

        // Kept only once every source due has taken it: a write OBS didn't
        // answer is tried again at the next look, not taken for a hand-correction.
        if (wantedBase is not null && allFollowed)
        {
            _followBaseBefore = wantedBase;
        }
    }

    /// <summary>
    /// What the look's answer makes of "set up" (bug hunt 26 #2): true only
    /// when HeatCaller's collection is in use and whole; false when it isn't
    /// there, isn't the one in use, or has parts missing; null when OBS
    /// didn't say, so the caller keeps what it knew. Pure.
    /// </summary>
    internal static bool? SetUpAfterLook(ObsSetUpState state) => state switch
    {
        ObsSetUpState.Whole => true,
        ObsSetUpState.NotKnown => null,
        _ => false,
    };

    /// <summary>
    /// What HeatCaller's collection is missing, in words, after a look (bug
    /// hunt 26 #2/#3, lookback): the parts when it is in use with a part
    /// missing; empty when it is whole, not there, or not the one in use;
    /// as it was when OBS didn't say. Pure.
    /// </summary>
    internal static string MissingWordsAfterLook(ObsSetUpState state, IReadOnlyList<string> missing, string before) => state switch
    {
        ObsSetUpState.PartMissing => MissingInWords(missing),
        ObsSetUpState.NotKnown => before,
        _ => string.Empty,
    };

    /// <summary>
    /// ObsSetupPlan.Missing's list as a few words to go inside a sentence,
    /// with no full stop: a part missing from one scene keeps its scene
    /// ("the overlay in Grid"), a part missing from several is said once
    /// ("HeatCaller's sound", not once for each of seven scenes), and past
    /// three things the rest are counted ("... and 2 more"). Pure.
    /// </summary>
    internal static string MissingInWords(IReadOnlyList<string> missing)
    {
        const string In = " in ";
        var said = new List<string>();

        foreach (var item in missing)
        {
            var at = item.IndexOf(In, StringComparison.Ordinal);
            var words = item;

            if (at > 0)
            {
                var part = item[..at];

                if (missing.Count(m => m.StartsWith(part + In, StringComparison.Ordinal)) > 1)
                {
                    words = part;
                }
            }

            if (!said.Contains(words))
            {
                said.Add(words);
            }
        }

        const int Most = 3;

        if (said.Count > Most)
        {
            return $"{string.Join(", ", said.Take(Most))} and {said.Count - Most} more";
        }

        return said.Count switch
        {
            0 => string.Empty,
            1 => said[0],
            _ => $"{string.Join(", ", said.Take(said.Count - 1))} and {said[^1]}",
        };
    }

    /// <summary>What Go live is told (StreamNightParts.ObsSetUpWhole): the last known answer, or null before any look has said. Pure.</summary>
    internal static bool? SetUpWholeNow(bool known, bool whole) => known ? whole : null;

    /// <summary>
    /// Whether the camera counts as missing (bug hunt 26 #4): yes when the
    /// source names no camera, or names one OBS's list (really read) doesn't
    /// offer; no when OBS lists it; null when the source or the list wasn't
    /// read, so the caller keeps what it knew. Pure.
    /// </summary>
    internal static bool? CameraMissingFor(ObsCameraState state) => state switch
    {
        ObsCameraState.NoDevice or ObsCameraState.NotListed => true,
        ObsCameraState.Listed => false,
        _ => null,
    };

    /// <summary>
    /// The "stream may have no sound" flag after a look (bug hunt 26 #3):
    /// StreamObsLook.NoSoundOnStream's answer, except that when HeatCaller's
    /// collection is in use and OBS didn't say whether its own sound is
    /// muted, the flag stays as it was. Pure.
    /// </summary>
    /// <param name="streamSound">Stream sound is ticked and the mix is running.</param>
    internal static bool NoSoundAfterLook(ObsLookResult look, bool streamSound, bool before) =>
        look.CollectionCurrent && look.OwnSoundMuted is null ? before : StreamObsLook.NoSoundOnStream(look, streamSound);

    /// <summary>
    /// Whether the once-a-minute look may rewrite one of OBS's HeatCaller
    /// sources (bug hunt 26 #23). OBS on this laptop: always, as before
    /// (localhost is never a hand-correction). OBS on another PC: only when
    /// ObsHost.FollowIsDue says so. Pure, given the laptop's own addresses.
    /// </summary>
    internal static bool FollowDue(bool samePc, string? obsHas, string? wantedBase, string? baseBefore, int port, IEnumerable<System.Net.IPAddress>? ownAddresses = null) =>
        samePc
        || wantedBase is null
        || (ownAddresses is null
            ? ObsHost.FollowIsDue(obsHas, wantedBase, baseBefore, port)
            : ObsHost.FollowIsDue(obsHas, wantedBase, baseBefore, port, ownAddresses));

    /// <summary>True when the laptop's address HeatCaller would give OBS isn't the one it would have given at the last look (none yet counts as changed). Pure.</summary>
    internal static bool FollowBaseChanged(string wantedBase, string? baseBefore) =>
        !string.Equals((baseBefore ?? string.Empty).Trim().TrimEnd('/'), wantedBase.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// FollowDue for OBS's HeatCaller sound source, whose address the look
    /// doesn't carry: read here (one Get) only when OBS is on another PC and
    /// the address HeatCaller would give hasn't changed, which is the one
    /// case where what the source holds decides it.
    /// </summary>
    private static async Task<bool> SoundFollowDueAsync(IObsRequests obs, ObsLookResult look, bool samePc, string? wantedBase, string? baseBefore, int port, CancellationToken token)
    {
        if (samePc || wantedBase is null || !look.CollectionCurrent || FollowBaseChanged(wantedBase, baseBefore))
        {
            // Same PC, nothing to give, or the wanted address changed: FollowSoundAsync decides as it always did.
            return true;
        }

        var settings = ObsJson.Data(await obs.RequestAsync("GetInputSettings", new { inputName = ObsSetupPlan.SoundInput }, ObsAsk, token));
        var has = settings.ValueKind == JsonValueKind.Object && settings.TryGetProperty("inputSettings", out var inside)
            ? ObsJson.Text(inside, "input")
            : string.Empty;

        return FollowDue(samePc, has, wantedBase, baseBefore, port);
    }

    /// <summary>The Camera card is showing "No picture from OBS" (set again only when that changes).</summary>
    private bool _cameraCardBlank;

    /// <summary>The Camera card with no picture: the card's colour and "No picture from OBS" in the middle.</summary>
    private static Bitmap NoPictureCard(Size size)
    {
        var width = Math.Max(size.Width, 160);
        var height = Math.Max(size.Height, 90);
        var image = new Bitmap(width, height);
        using var g = Graphics.FromImage(image);
        g.Clear(AppTheme.SecondaryButton);
        TextRenderer.DrawText(g, StreamWiring.NoPictureWords, AppTheme.BoldFont, new Rectangle(0, 0, width, height), AppTheme.TextMuted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        return image;
    }

    /// <summary>C6: a 320-wide picture of the camera source onto the OBS card. Never throws.</summary>
    private async Task UpdateCameraPreviewAsync(IObsRequests obs)
    {
        try
        {
            var token = _streamWatchStop.Token;
            var shot = await Task.Run(() => ObsSetup.CameraScreenshotAsync(obs, token, 320), token);
            var got = ObsFrameCheck.ImageBytes(shot);
            _cameraCardFails = got is null ? Math.Min(_cameraCardFails + 1, 1000) : 0;

            // WHY (30 Nov 2026, Asher, with Elgato Studio holding the Facecam):
            // a failed picture left the last good one up, so the card showed
            // a live-looking camera beside a light saying OBS had none.
            if (!StreamWiring.CameraCardShowsPicture(got is not null, _cameraCardFails, _cameraShotsFailed, _cameraUnplugged))
            {
                if (!IsDisposed && StreamPicturesWanted() && !_cameraCardBlank)
                {
                    _cameraCardBlank = true;
                    var old = _cameraPreview.Image;
                    _cameraPreview.Image = NoPictureCard(_cameraPreview.ClientSize);
                    old?.Dispose();
                }

                return;
            }

            // Bug hunt 26 #27: a picture that lands after Race video was turned off, or after OBS went, isn't shown.
            if (got is { } bytes && !IsDisposed && StreamPicturesWanted())
            {
                _cameraCardBlank = false;
                _cameraStill = bytes;

                // WHY (30 Nov 2026, bug hunt 26 #30): the picture box was
                // handed a Bitmap still reading from a stream that was
                // closed as this method ended. Windows wants that stream
                // open for as long as the picture lives, and a picture
                // drawn after it has gone can fail with a "generic error"
                // (the track pictures hit exactly this). The picture is
                // copied into one of its own first, as What people see does.
                using var stream = new MemoryStream(bytes);
                using var decoded = new Bitmap(stream);
                var image = new Bitmap(decoded);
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
            (_notShownFrame, _notShownUtc) = (null, null);
        }

        // Not known (OBS didn't say) keeps what was last known.
        var plug = await ObsSetup.CameraPlugAsync(obs, token);

        // Bug hunt 29 lookback: the saved camera's twin learnt from the list before the list is judged (NoteCameraTwin).
        if (plug.Cameras is { } seen)
        {
            NoteCameraTwin(seen);
        }

        if (plug.PluggedIn is { } pluggedIn)
        {
            _cameraUnplugged = !pluggedIn;

            // WHY (30 Nov 2026, asked by Asher after bug hunt 26): the light
            // said "press Restart camera" for an unplugged camera whatever
            // else OBS listed. From the list this watch has just read (no
            // further request): what Find cameras could put in its place,
            // or null for nothing, when the light says only to plug it in.
            _cameraOther = pluggedIn ? null : StreamNightRules.CameraToFind(_settings.StreamCameraDeviceId, plug.Cameras);

            // The unplugged camera's own name, for when the Camera box has
            // none to give: the box only lists cameras OBS can use, so with
            // the camera away from the start the light said "The camera
            // isn't plugged in" beside a row line that named it.
            _cameraAwayName = pluggedIn ? string.Empty : ObsSetup.CameraNameOf(plug.Device ?? string.Empty);

            // WHY (30 Nov 2026, bug hunt 26, merged with the camera watch):
            // the camera was decided twice. This watch cleared "isn't
            // plugged in" within 5 s of the cord going back, but the
            // once-a-minute look's own flag ("no camera picked", set
            // because OBS listed the camera greyed out) stayed up for up to
            // a minute: the light dropped from red "The camera isn't
            // plugged in" to amber "OBS has no camera picked" over a
            // picture that was back. A camera this watch finds plugged in
            // is by the same rule (ObsSetup.ListedCamera) one the look
            // calls listed, so that flag comes down here too.
            _cameraSourceEmpty = CameraMissingAfterWatch(pluggedIn, _cameraSourceEmpty);

            _cameraInObs = plug.Device ?? string.Empty;

            // The club's camera back in the list with a stand-in in OBS: the tick puts it back (_cameraBackDue).
            // Bug hunt 27 L3: only a stand-in HeatCaller put in; a laptop camera picked in OBS by hand is left alone.
            // WHY (30 Nov 2026, bug hunt 27 lookback): with L3 alone, a laptop
            // camera left in OBS from an earlier session (HeatCaller opened,
            // then the club's camera plugged in) was never swapped out by
            // itself - Asher's "I had to click find cameras" again. The laptop
            // camera gives way when this run has seen the club's camera away
            // and it has come back (a plug-in), never for a pick made while
            // the club's camera was already there (StreamWiring.LaptopCameraGivesWay).
            if (plug.Cameras is { } listed)
            {
                var clubListed = ObsSetup.ListedCamera(_settings.StreamCameraDeviceId, listed) is { } club;
                var clubInObs = clubListed && ObsSetup.ListedCamera(plug.Device, listed) == ObsSetup.ListedCamera(_settings.StreamCameraDeviceId, listed);
                _cameraBackLaptopGivesWay = StreamWiring.LaptopCameraGivesWay(_cameraBackLaptopGivesWay, clubListed, clubInObs);
            }

            // WHY (3 Dec 2026, Asher: "pluging in my camera is not auto
            // switching to it in the app"): the Camera box follows OBS's
            // list as this watch reads it, and a camera plugged in goes
            // into OBS by itself (StreamWiring.CameraBoxStale,
            // PluggedInCameraTakesOver).
            if (plug.Cameras is { } nowListed)
            {
                FollowCameraList(nowListed, plug.Device);
            }

            _cameraBackDue = pluggedIn && plug.Cameras is { } cameras
                && StreamNightRules.GoesBackToSavedCamera(plug.Device, _streamFlow?.StandInCamera, _settings.StreamCameraDeviceId, cameras, laptopCameraGivesWay: _cameraBackLaptopGivesWay);
        }

        // WHY (30 Nov 2026, the cord pulled): a camera source OBS isn't
        // drawing can hand back an old picture, which isn't frozen.
        var cameraShown = await ObsSetup.CameraActiveAsync(obs, token);

        // WHY (30 Nov 2026, bug hunt 28 lookback): the first watch OBS answers
        // decides Starting soon before going live, camera shown or not
        // (StreamWiring.PreLiveAfterWatch); it used to wait for the camera to
        // leave the program scene, maybe hours later.
        // Bug hunt 29 lookback: decided for the race night it is now, not for as long as OBS stays open.
        var watchNight = StreamTonight.NightOf(DateTime.UtcNow);
        var (preLiveDone, readScene) = StreamWiring.PreLiveAfterWatch(PreLiveDecidedNow(watchNight), cameraShown);
        PreLiveDecidedNight = StreamWiring.PreLiveNightAfter(preLiveDone, watchNight);

        // WHY (1 Dec 2026, bug hunt 31 N1): the first look was marked only
        // where OBS's scene was read, which is only with the camera not
        // shown. Started on a race scene, it was never marked, so a Wi-Fi
        // blip later with Be right back picked in OBS's own window counted
        // as the first look, and the page said "from before HeatCaller
        // restarted" when it hadn't. The camera shown is a first look too.
        // Only ever set here, never cleared: this runs off the window's
        // thread, and must not undo the tick's own mark.
        if (StreamWiring.BeRightBackLookedAfterWatch(false, cameraShown))
        {
            _brbLookedAtStart = true;
        }

        if (cameraShown == false)
        {
            _cameraWatch.Clear();

            // WHY (30 Nov 2026, bug hunt 28 #1, #2): no shot was taken here,
            // so with Be right back or That's it for tonight up (neither has
            // the camera) the picture could never read moving: HeatCaller's
            // own Be right back never put the race back by itself. A shot is
            // taken and only a picture that changed since the last one counts
            // (StreamWiring.NotShownPicture); anything else stays not known.
            var notShown = ObsFrameCheck.Decode(await ObsSetup.CameraScreenshotAsync(obs, token));
            var takenUtc = DateTime.UtcNow;
            var (earlier, earlierUtc) = (_notShownFrame, _notShownUtc);
            // Bug hunt 32 P1: a frozen or black picture stays so until a shot off air shows it moving
            // (StreamChain.PictureWhileNotShown), and failing shots stay failing until one comes back.
            _cameraPicture = (int)StreamChain.PictureWhileNotShown((StreamChain.Picture)_cameraPicture,
                StreamWiring.NotShownPicture(earlier, earlierUtc, notShown, takenUtc));

            if (notShown is not null)
            {
                _cameraShotsFailed = 0;
            }

            _notShownFrame = notShown;
            _notShownUtc = notShown is null ? null : takenUtc;

            if ((StreamChain.Picture)_cameraPicture == StreamChain.Picture.Moving)
            {
                _cameraHeldBy = string.Empty;
            }

            // Bug hunt 28 #2: OBS's program scene, once a connection, for the tick to decide on Starting soon.
            if (readScene)
            {
                _notShownProgramScene = await ProgramSceneAsync(obs, token);
            }

            return;
        }

        // Bug hunt 28 #1: shots of the camera while OBS wasn't showing it are never judged against one that it is.
        (_notShownFrame, _notShownUtc) = (null, null);

        var shot = await ObsSetup.CameraScreenshotAsync(obs, token);
        var frame = ObsFrameCheck.Decode(shot);

        // WHY (30 Nov 2026): a failed shot kept the last answer, so a camera
        // OBS could no longer picture stayed "moving" for ever.
        if (frame is null)
        {
            _cameraShotsFailed = Math.Min(_cameraShotsFailed + 1, 1000);
            _cameraHeldBy = CameraHeldByNow();
            return;
        }

        _cameraShotsFailed = 0;
        _cameraPicture = (int)StreamWiring.PictureFor(_cameraWatch.Add(DateTime.UtcNow, frame));

        // Looked for only while the picture is wrong: a moving picture names nothing.
        _cameraHeldBy = (StreamChain.Picture)_cameraPicture == StreamChain.Picture.Black ? CameraHeldByNow() : string.Empty;
    }

    /// <summary>
    /// The app using the camera on this laptop now, or empty; always empty
    /// with OBS on another PC (bug hunt 27 L4: an app here can't hold that
    /// PC's camera, and it blocked the auto restart there).
    /// </summary>
    private string CameraHeldByNow() =>
        ObsHost.IsThisPc((_settings.VideoObsHost ?? string.Empty).Trim()) ? CameraAppInUseNow() : string.Empty;

    /// <summary>Windows's record of which apps use the webcam (read only).</summary>
    private const string WebcamConsentKey = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam";

    /// <summary>
    /// The app other than OBS using the camera on this laptop right now
    /// (StreamWiring.CameraAppInUse), or empty. Never throws.
    /// WHY (30 Nov 2026, bug hunt 27 M7): this went by the programs that
    /// were running, so Teams or Camera Hub sitting in the tray counted as
    /// holding the camera all evening. Windows's own record of camera use
    /// says which app has it now. Read only; when it can't be read, nothing
    /// is named (never a guess from what is running).
    /// </summary>
    private string CameraAppInUseNow()
    {
        // Bug hunt 28 #3: no browser is blamed while HeatCaller's own finish camera page is open.
        var finishPageOpen = StreamWiring.FinishCameraPageOpen(_webServer.CameraPageAskedUtc, DateTime.UtcNow);

        try
        {
            using var webcam = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(WebcamConsentKey, writable: false);

            if (webcam is null)
            {
                return string.Empty;
            }

            var uses = new List<StreamWiring.CameraUse>();
            AddCameraUses(webcam, uses);

            using (var nonPackaged = webcam.OpenSubKey("NonPackaged", writable: false))
            {
                if (nonPackaged is not null)
                {
                    AddCameraUses(nonPackaged, uses);
                }
            }

            return StreamWiring.CameraAppInUse(uses, finishPageOpen) ?? string.Empty;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException or ObjectDisposedException)
        {
            return string.Empty;
        }
    }

    /// <summary>Each app under one key of the record, with its last start and stop (0 when not there).</summary>
    private static void AddCameraUses(Microsoft.Win32.RegistryKey parent, List<StreamWiring.CameraUse> uses)
    {
        foreach (var name in parent.GetSubKeyNames())
        {
            if (string.Equals(name, "NonPackaged", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            using var app = parent.OpenSubKey(name, writable: false);

            if (app is not null)
            {
                uses.Add(new StreamWiring.CameraUse(name, app.GetValue("LastUsedTimeStart") is long start ? start : 0, app.GetValue("LastUsedTimeStop") is long stop ? stop : 0));
            }
        }
    }

    /// <summary>A line in the log each time the camera's picture or plug changes, so the next pulled cord is on record.</summary>
    private void LogCameraChanges(StreamChain.Picture picture)
    {
        var now = (picture, _cameraUnplugged, StreamWiring.CameraShotsFailing(_cameraShotsFailed));

        if (now != _cameraLogged && StreamWiring.CameraLogLine(_cameraLogged, now, _cameraName) is { } line)
        {
            OnClientRawMessage($"{AppTime.LogStampNow()}  [video] {line}");
        }

        // WHY (30 Nov 2026, bug hunt 26, merged with the camera watch): the
        // plug is seen here within 5 s, but what the once-a-minute look
        // holds about the camera ("no camera picked") was up to a minute
        // old, so the two disagreed on the light for that long after the
        // cord went in or out. A change of plug asks the look to look now
        // (kept until a look really starts: NextLookAfter).
        _obsLookNextUtc = LookDueAfterPlug(_cameraLogged.Unplugged, now.Item2, _obsLookNextUtc);

        _cameraLogged = now;
    }

    /// <summary>
    /// When the once-a-minute look is due once the camera watch has seen the
    /// plug (bug hunt 26, merged with the camera watch): at once when the
    /// camera has just been unplugged or plugged in again, else unchanged. Pure.
    /// </summary>
    internal static DateTime LookDueAfterPlug(bool unpluggedBefore, bool unpluggedNow, DateTime dueBefore) =>
        unpluggedBefore != unpluggedNow ? DateTime.MinValue : dueBefore;

    /// <summary>
    /// The look's "no camera picked" flag after the 5-second camera watch
    /// has an answer (bug hunt 26, merged with the camera watch): down when
    /// the watch found the camera plugged in; otherwise as it was (a camera
    /// source naming no camera, or one not in OBS's list, is the look's to
    /// say). Pure.
    /// </summary>
    internal static bool CameraMissingAfterWatch(bool pluggedIn, bool before) => !pluggedIn && before;

    /// <summary>The laptop's address for OBS: localhost when OBS is on this PC, the network address otherwise. Null with the server off.</summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 26 #23): an OBS on a second PC was given
    /// the laptop's best-guess address. With two networks up the guess could
    /// name the one the OBS PC isn't on, and with no private address at all
    /// (a direct cable) it was "localhost", which on the other PC is the
    /// other PC: OBS showed nothing and nothing said why. It is now the
    /// laptop's own end of the connection already talking to OBS, then the
    /// guess, and never localhost - so it can be null with the server
    /// running (NoAddressForObsPc says so in words).
    /// </remarks>
    private string? OverlayBase(bool samePc) =>
        !_webServer.IsRunning ? null : samePc ? $"http://localhost:{_webServer.Port}/" : _webServer.UrlForAnotherPc(_obsLink?.LocalAddress);

    /// <summary>What Set up OBS says when the phone pages server is running but the laptop has no address to give an OBS on another PC (bug hunt 26 #23).</summary>
    internal const string NoAddressForObsPc = "This laptop has no network address the OBS PC can reach it at. Put this laptop and the OBS PC on the same network (the same Wi-Fi, or a cable between them), then press Set up OBS again.";

    /// <summary>True when OBS is on another PC, the phone pages server is running, and there is still no address to give that PC (bug hunt 26 #23). Pure.</summary>
    internal static bool NoAddressToGive(bool samePc, bool serverRunning, string? laptopBase) => !samePc && serverRunning && laptopBase is null;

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
        NoteCameraTwin(cameras);

        // One-click plan C1/C2: the saved camera, or the one there's no doubt about, is selected.
        // Bug hunt 26, merged with the camera watch: the saved camera listed
        // under another id (another USB socket) is still the saved camera
        // (ObsSetup.ListedCamera), and is the pick before any other.
        var picked = ObsSetup.ListedCamera(_settings.StreamCameraDeviceId, cameras) ?? CameraPick.Choose(cameras, _settings.StreamCameraDeviceId);
        FillCameraBox(cameras, picked);

        _obsSays.Text = cameras.Count == 0
            ? "OBS can't see a camera. Plug the camera in, add a Video Capture Device in OBS once, then press Find cameras again."
            : picked is not null
                ? $"The camera is {picked.Name}. Set up OBS puts it in every race scene."
                : "Pick the camera. Set up OBS puts it in every race scene.";

        // WHY (30 Nov 2026, asked by Asher after bug hunt 26): with the
        // club's camera unplugged and nothing else listed, this said "Pick
        // the camera" over an empty Camera box, while the light said to
        // plug it back in. The light's own sentence is said here too.
        if (picked is null && StreamNightRules.FindCamerasSaysPlugItIn(_settings.StreamCameraDeviceId, cameras))
        {
            _obsSays.Text = StreamNightRules.CameraAwayWords(_settings.StreamCameraName, null);
        }

        // Picked by itself, and HeatCaller's collection in use: straight into OBS.
        // Bug hunt 26 #4, lookback: as HeatCaller's own pick, with the list
        // it was picked from, so a stand-in is not saved over the club's camera.
        if (picked is not null)
        {
            await PutCameraAsync(cameras, token);
        }
    }

    /// <summary>
    /// Whether a camera just put into OBS from the Camera box is saved as
    /// the club's camera: always when the director chose it in the box; when
    /// HeatCaller picked it (Find cameras), only if the club's saved camera
    /// is not away. Pure.
    /// WHY (30 Nov 2026, bug hunt 26 #4, lookback): with the club's saved
    /// camera unplugged, the page says "Plug it in, then press Find cameras".
    /// Find cameras pressed before it was plugged in picked the only other
    /// camera - the laptop's own - put it into OBS and saved it over the
    /// club's, so the club's camera was forgotten and plugging it in later
    /// did not bring it back. Go live already leaves the saved camera alone
    /// when it puts a stand-in in (StreamNightFlow.FillCameraAsync); Find
    /// cameras now does the same, and says the same words.
    /// </summary>
    /// <param name="ownPickFrom">OBS's list HeatCaller picked from, or null when the director chose the camera in the Camera box.</param>
    /// <param name="saved">The club's saved camera (AppSettings.StreamCameraDeviceId).</param>
    internal static bool CameraPickIsSaved(IReadOnlyList<ObsCamera>? ownPickFrom, string? saved) =>
        ownPickFrom is null || !StreamNightRules.SavedCameraIsAway(saved, ownPickFrom);

    /// <summary>
    /// What OBS's camera list says about the saved camera's twin
    /// (StreamWiring.CameraTwinAfter), into ObsSetup.CameraWithATwin at once
    /// and saved when it changes; null cameras primes it from settings.
    /// WHY (1 Dec 2026, bug hunt 29 lookback): see AppSettings.StreamCameraTwinOf.
    /// Any thread: the save itself goes to the window's thread.
    /// </summary>
    private void NoteCameraTwin(IReadOnlyList<ObsCamera>? cameras)
    {
        var known = _settings.StreamCameraTwinOf;
        var twin = StreamWiring.CameraTwinAfter(known, _settings.StreamCameraDeviceId, cameras);
        ObsSetup.CameraWithATwin = twin;

        if ((twin ?? string.Empty) != (known ?? string.Empty))
        {
            StreamPost(() =>
            {
                _settings.StreamCameraTwinOf = twin ?? string.Empty;
                _settings.Save();
            });
        }
    }

    // The camera list and the camera in OBS at the camera watch's last look (3 Dec 2026); null after OBS goes.
    private IReadOnlyList<ObsCamera>? _cameraListBefore;
    private string? _cameraInObsBefore;

    /// <summary>
    /// After a camera watch: a camera plugged in goes into OBS, and the
    /// Camera box shows OBS's list again when it changed. Any thread.
    /// </summary>
    private void FollowCameraList(IReadOnlyList<ObsCamera> listed, string? inObs)
    {
        var before = _cameraListBefore;
        var stale = StreamWiring.CameraBoxStale(before, _cameraInObsBefore, listed, inObs);
        var takesOver = StreamWiring.PluggedInCameraTakesOver(before, listed, inObs, _settings.StreamCameraDeviceId);
        _cameraListBefore = listed;
        _cameraInObsBefore = inObs;

        if (stale)
        {
            StreamJournal.Changed("camera list", StreamWiring.CameraListLine(listed, inObs));
        }

        if (!stale && takesOver is null)
        {
            return;
        }

        StreamPost(() =>
        {
            // Never on air: the camera going out stays until a break (as the swap back, bug hunt 27 M2).
            if (takesOver is not null && !_streamMainRunning && StreamInput() is { } input && !StreamChain.CameraOnAir(input))
            {
                StreamJournal.Note($"{takesOver.Name} was plugged in: HeatCaller puts it into OBS.");
                FillCameraBox(listed, takesOver);
                // As HeatCaller's own pick: saved as the club's camera unless the club's saved one is away (CameraPickIsSaved).
                StreamRun(null, ct => PutCameraAsync(listed, ct));
                return;
            }

            FillCameraBox(listed, ObsSetup.ListedCamera(inObs, listed));
        });
    }

    /// <summary>The Camera box from OBS's list, with <paramref name="picked"/> selected (no OBS call for the selection).</summary>
    private void FillCameraBox(IReadOnlyList<ObsCamera> cameras, ObsCamera? picked)
    {
        _streamCardsLoading = true;

        try
        {
            _cmbCamera.Items.Clear();

            // Bug hunt 29 #C5: two cameras of the same name are told apart in the box (StreamWiring.CameraLabels).
            var enabled = cameras.Where(c => c.Enabled).ToList();
            var labels = StreamWiring.CameraLabels(enabled);

            for (var i = 0; i < enabled.Count; i++)
            {
                var camera = enabled[i];
                var item = new CameraItem(camera, labels[i]);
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

    /// <summary>The director chose a camera in the Camera box: into OBS, and saved as the club's camera.</summary>
    private Task SetCameraAsync(CancellationToken token) => PutCameraAsync(null, token);

    /// <summary>
    /// The camera selected in the Camera box goes into OBS.
    /// <paramref name="ownPickFrom"/> is OBS's list when HeatCaller made the
    /// selection itself (Find cameras), null when the director did.
    /// </summary>
    private async Task PutCameraAsync(IReadOnlyList<ObsCamera>? ownPickFrom, CancellationToken token)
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
            // WHY (30 Nov 2026, bug hunt 26 #4, lookback): every camera put
            // into OBS from here was saved as the club's, HeatCaller's own
            // stand-in for an unplugged camera included (CameraPickIsSaved).
            // The stand-in is in OBS so the stream has a picture; the club's
            // camera stays saved, and the words say which is which.
            if (CameraPickIsSaved(ownPickFrom, _settings.StreamCameraDeviceId))
            {
                _settings.StreamCameraDeviceId = picked.Camera.DeviceId;
                _settings.StreamCameraName = picked.Camera.Name;
                NoteCameraTwin(ownPickFrom);
                _settings.Save();

                // WHY (30 Nov 2026, bug hunt 27 L3): a stand-in from earlier
                // stayed remembered after the director saved a camera here,
                // so that camera picked again later, by hand in OBS, was
                // taken for HeatCaller's stand-in and swapped out.
                Flow.NoteStandInCamera(null);
            }
            else
            {
                _obsSays.Text = StreamNightRules.CameraAwayWords(_settings.StreamCameraName, picked.Camera.Name);
                Flow.NoteStandInCamera(picked.Camera.DeviceId);
            }

            _cameraSourceEmpty = false;
        }
    }

    // WHY (1 Dec 2026, bug hunt 29 #C5): it showed only the camera's name, so two
    // "USB Video Device" read the same. The label numbers the second; the saved
    // name (StreamCameraName) stays the camera's own.
    private sealed record CameraItem(ObsCamera Camera, string Label)
    {
        public override string ToString() => Label;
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

            // WHY (30 Nov 2026, bug hunt 27 M6): Google dropping the sign-in
            // deleted it from this laptop, but the page's own "signed in" was
            // never cleared: it kept saying "Signed in as ...", hid Sign in
            // with YouTube, and every Go live refused with "Sign in to YouTube
            // again" instead of falling back to pasting the link. Now the
            // page is signed out the moment it happens.
            auth.SignInLost += () => YouTubeSignInLost(auth);
            _ytAuth = auth;
            _ytApi = new YouTubeLive(_ytHttp, auth);
            _ytSignedIn = auth.SignedIn;
            _ytSignInLost = false;
            _ytLostChannelId = null;
            _ytLostChannelTitle = null;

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
    /// Google refused this laptop's sign-in and it was deleted (bug hunt 27
    /// M6). Any thread. Signed out as far as the page knows, so the card shows
    /// Sign in with YouTube, the YouTube row gets its Sign in fix, and Go live
    /// goes the way it does when nobody signed in (start OBS, paste the link).
    /// Tonight's night object is left alone: what it holds is still what
    /// YouTube has, and the same channel signing in again goes back onto it.
    /// </summary>
    private void YouTubeSignInLost(YouTubeAuth from)
    {
        if (!ReferenceEquals(_ytAuth, from))
        {
            return;
        }

        // Bug hunt 28: kept, so the same channel signing in again goes back onto tonight's night.
        _ytLostChannelId = _ytSignedIn?.ChannelId ?? _ytLostChannelId;
        _ytLostChannelTitle = _ytSignedIn?.ChannelTitle ?? _ytLostChannelTitle;
        _ytSignedIn = null;
        _ytSignInLost = true;
        _ytResumeDue = false;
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

    /// <summary>What a press says while a sign-in is still waiting for the browser (bug hunt 26 #28).</summary>
    internal const string SignInStillWaitingAsk = "HeatCaller is still waiting for your browser to finish signing in to YouTube.\n\nIf that browser tab was closed, press Yes and the sign-in opens again. Press No to keep waiting.";

    /// <summary>The YouTube row's line after No.</summary>
    internal const string SignInStillWaiting = "Still waiting for the browser to finish signing in to YouTube...";

    /// <summary>What a Sign in with YouTube (or Switch channel) press does.</summary>
    internal enum SignInPress
    {
        /// <summary>No sign-in is waiting: start one.</summary>
        Start,

        /// <summary>One is waiting: say so and ask whether to start again.</summary>
        AskToStartAgain,
    }

    /// <summary>What comes of the "still waiting" question.</summary>
    internal enum SignInWaitAnswer
    {
        /// <summary>No: the waiting sign-in goes on, with its full five minutes.</summary>
        KeepWaiting,

        /// <summary>Yes: the waiting sign-in is stopped and, once it has let go of its listener, one new one starts.</summary>
        StopItAndStartAgain,

        /// <summary>It finished (or gave up) while the question was up: nothing more to do.</summary>
        Nothing,
    }

    /// <summary>
    /// A press is never dropped (bug hunt 26 #28) and never starts a second
    /// sign-in beside one that is waiting: it starts one, or asks. Pure.
    /// </summary>
    internal static SignInPress SignInPressFor(bool oneIsWaiting) => oneIsWaiting ? SignInPress.AskToStartAgain : SignInPress.Start;

    /// <summary>Pure: what the answer to the "still waiting" question does, given whether that sign-in is still waiting once it is answered.</summary>
    internal static SignInWaitAnswer SignInWaitAnswerFor(bool saidYes, bool stillWaiting) =>
        !stillWaiting ? SignInWaitAnswer.Nothing : saidYes ? SignInWaitAnswer.StopItAndStartAgain : SignInWaitAnswer.KeepWaiting;

    /// <summary>What becomes of a sign-in that has just come back from the browser (bug hunt 27 L15).</summary>
    internal enum SignInFinish
    {
        /// <summary>Nothing is going out: take it, make tonight's night again and go back onto a saved broadcast.</summary>
        TakeIt,

        /// <summary>Tonight's stream is going out and it is the same channel: take it and keep tonight's night as it is.</summary>
        KeepTonightsNight,

        /// <summary>Tonight's stream is going out and it is another channel (or the old one isn't known): don't take it.</summary>
        Refuse,
    }

    /// <summary>
    /// Pure: whether a sign-in that finished now is taken. <paramref name="streamGoingOut"/>
    /// is Go live running, or tonight's broadcast on its way or live.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 27 lookback): with nobody signed in before
    /// (Go live going out through the paste-the-link path), the sign-in was
    /// refused with words about keeping "the channel it had" - there was
    /// none - and the director's consent was thrown away. With no channel
    /// before there is no night on YouTube to lose: it is taken, keeping
    /// tonight's night as it is.
    /// </remarks>
    internal static SignInFinish SignInFinishFor(bool streamGoingOut, string? channelBefore, string? channelNow) =>
        !streamGoingOut
            ? SignInFinish.TakeIt
            : string.IsNullOrWhiteSpace(channelBefore)
                ? SignInFinish.KeepTonightsNight
            : !string.IsNullOrWhiteSpace(channelBefore) && string.Equals(channelBefore.Trim(), channelNow?.Trim(), StringComparison.Ordinal)
                ? SignInFinish.KeepTonightsNight
                : SignInFinish.Refuse;

    /// <summary>
    /// Pure (bug hunt 28): whether a Sign in with YouTube press is refused
    /// because tonight's broadcast is on its way or live. Not when Google
    /// dropped the sign-in and nobody is signed in: there is no channel to
    /// change, and the card asked for that press.
    /// </summary>
    internal static bool SignInPressRefusedFor(bool youTubeBusy, bool signedIn, bool signInLost) =>
        youTubeBusy && (signedIn || !signInLost);

    /// <summary>Pure (bug hunt 28): what the card says when a sign-in keeps tonight's night.</summary>
    internal static string SignInKeptWords(bool hadChannel, string channelTitle) =>
        hadChannel
            ? $"Signed in again. Tonight's stream carries on to {channelTitle}."
            : $"Signed in as {channelTitle}. Tonight's stream carries on with the link you paste; the next Go live uses YouTube.";

    /// <summary>Said when Schedule tonight's stream is pressed while tonight's stream is on its way or live (bug hunt 28).</summary>
    internal const string ScheduleWhileStreaming = "Tonight's stream is already going out, so there's nothing to schedule.";

    /// <summary>Pure (bug hunt 28): why Schedule tonight's stream does nothing, or null when it may go ahead.</summary>
    internal static string? ScheduleRefusalFor(bool videoOn, bool youTubeBusy) =>
        !videoOn ? "Turn on Race video first."
        : youTubeBusy ? ScheduleWhileStreaming
        : null;

    /// <summary>Pure (bug hunt 28): Schedule tonight's stream shows while signed in, and not while tonight's stream goes out.</summary>
    internal static bool ScheduleShows(bool signedIn, bool youTubeBusy) => signedIn && !youTubeBusy;
    /// <summary>
    /// Pure (bug hunt 28 lookback): tonight's YouTube night is one to get
    /// back onto by signing in again: a broadcast HeatCaller made, on its
    /// way, live, or failed (the viewers check fails once Google drops the
    /// sign-in), and it is the open piece's video. Not a pasted link.
    /// </summary>
    internal static bool YouTubeNightOnFor(YouTubeNightState state, string? nightVideoId, string openPieceVideoId) =>
        state is YouTubeNightState.Preparing or YouTubeNightState.WaitingForLive or YouTubeNightState.Live or YouTubeNightState.Failed
        && !string.IsNullOrEmpty(nightVideoId)
        && string.Equals(nightVideoId, openPieceVideoId, StringComparison.Ordinal);

    private bool YouTubeNightOnNow(string openPieceVideoId) =>
        _streamFlow?.Night is { } night
        && YouTubeNightOnFor(night.State, night.VideoId ?? night.Broadcast?.Id, openPieceVideoId);

    /// <summary>The row's "while live" rule, read for the YouTube card (bug hunt 28 lookback).</summary>
    private bool SignInLostWhileLiveNow()
    {
        var open = _streamTonight?.Pieces.LastOrDefault(p => p.EndedUtc is null);
        var video = open?.VideoId ?? string.Empty;
        var obs = StreamWiring.ObsStateFor(_obsLink?.State, _obsLink?.Problem ?? ObsProblem.None);
        return StreamChain.SignInLostWhileLiveFor(StreamChain.LiveFor(open?.StartedUtc, obs), video, YouTubeNightOnNow(video));
    }

    /// <summary>
    /// Pure (bug hunt 28 lookback): the channel a sign-in now is matched
    /// against while the stream goes out: who is signed in, or else the
    /// channel Google dropped, but only while tonight's YouTube night is
    /// busy. With no YouTube night (Go live through the paste-the-link path)
    /// there is no night to lose, so no channel before, as hunt 27's
    /// lookback rule has it.
    /// </summary>
    internal static string? ChannelBeforeFor(string? signedInChannel, string? lostChannel, bool youTubeBusy) =>
        signedInChannel ?? (youTubeBusy ? lostChannel : null);

    /// <summary>
    /// Pure (bug hunt 29 #Y6): tonight's YouTube night has Failed (about ten
    /// minutes after Google dropped the sign-in mid-stream, the viewers check
    /// gives up), but it is the open piece's broadcast and OBS still sends to
    /// it. Not "busy" (YouTubeBusy leaves Failed out), yet a sign-in now must
    /// still be the same channel.
    /// </summary>
    internal static bool FailedNightStillGoingOutFor(YouTubeNightState state, bool nightIsOpenPieces, bool obsStreaming) =>
        state == YouTubeNightState.Failed && nightIsOpenPieces && obsStreaming;

    /// <summary>
    /// Pure (bug hunt 29 #Y6): SignInFinishFor, and with a Failed night still
    /// going out, another channel is refused while the same channel is taken
    /// the usual way (a fresh night that goes back onto the saved broadcast;
    /// keeping the Failed night would never re-attach it).
    /// WHY (1 Dec 2026, bug hunt 29 #Y6): once the night had Failed, the
    /// lost channel no longer counted and the sign-in was simply taken. A
    /// wrong account said "Tonight streams to {it}" while OBS still sent to
    /// the first channel's broadcast, which HeatCaller then forgot.
    /// </summary>
    internal static SignInFinish SignInFinishFor(bool streamGoingOut, string? channelBefore, string? channelNow, bool failedNightGoingOut) =>
        !streamGoingOut && failedNightGoingOut && !string.IsNullOrWhiteSpace(channelBefore)
        && !string.Equals(channelBefore.Trim(), channelNow?.Trim(), StringComparison.Ordinal)
            ? SignInFinish.Refuse
            : SignInFinishFor(streamGoingOut, channelBefore, channelNow);

    /// <summary>The window's FailedNightStillGoingOutFor, read now.</summary>
    private bool FailedNightStillGoingOut()
    {
        var open = _streamTonight?.Pieces.LastOrDefault(p => p.EndedUtc is null);
        return _streamFlow?.Night is { } night
            && FailedNightStillGoingOutFor(night.State, YouTubeNightOnNow(open?.VideoId ?? string.Empty), _obsLink?.Status.Streaming == true);
    }

    /// <summary>
    /// Pure (bug hunt 28 lookback): what the card says when a sign-in was
    /// refused while the stream goes out. With the sign-in lost nothing was
    /// kept, so it says which channel to sign in with instead.
    /// </summary>
    internal static string SignInRefusedWords(string? reason, bool signInWasLost, string? lostChannelTitle) =>
        reason == "signInWhileStreaming" && signInWasLost
            ? string.IsNullOrWhiteSpace(lostChannelTitle)
                ? YouTubeWords.SignInLostOtherChannelUnnamed
                : YouTubeWords.SignInLostOtherChannel(lostChannelTitle.Trim())
            : YouTubeWords.For(reason);

    /// <summary>Go live is running, or tonight's broadcast is on its way or live.</summary>
    private bool StreamGoingOut() =>
        YouTubeBusy() || (_streamMainRunning && _streamLongRun == StreamPageLayout.LongRun.GoLive);

    // Asked from the sign-in's own thread, so read on the window's (bug hunt 27 L15).
    private SignInFinish SignInFinishNow(string? channelBefore, string channelNow)
    {
        try
        {
            // Bug hunt 29 #Y6: a Failed night whose stream still goes out counts too.
            return InvokeRequired
                ? Invoke(() => SignInFinishFor(StreamGoingOut(), channelBefore, channelNow, FailedNightStillGoingOut()))
                : SignInFinishFor(StreamGoingOut(), channelBefore, channelNow, FailedNightStillGoingOut());
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
        {
            // Closing: nothing is changed.
            return SignInFinish.Refuse;
        }
    }

    /// <summary>D3: the waiting sign-in stopped and started again, opening the browser once more.</summary>
    private void OpenSignInAgain()
    {
        if (_signInWait is not { } waiting)
        {
            return;
        }

        _signInAgain = true;
        _signInAgainChoose = _signInChoosing;
        waiting.Cancel();
    }

    /// <summary>Whether the waiting sign-in asked to choose the account, for Open it again.</summary>
    private bool _signInChoosing;

    private async Task SignInToYouTubeAsync(bool chooseAccount, CancellationToken token)
    {
        // WHY (30 Nov 2026, bug hunt 26 #28): a sign-in whose browser tab
        // was closed goes on waiting for five minutes, and every press in
        // that time was dropped without a word (its button was off, and the
        // YouTube row's own Sign in went through the same held button).
        // A press now says HeatCaller is still waiting and offers to start
        // again. Yes stops the waiting sign-in; the new one is started by
        // the SAME call that was waiting, after the old one has let go of
        // its listener, so there are never two listening at once. A slow
        // real sign-in keeps its five minutes unless the director says Yes.
        if (SignInPressFor(_signInWait is not null) == SignInPress.AskToStartAgain)
        {
            var waiting = _signInWait;
            var yes = AppDialog.Show(this, SignInStillWaitingAsk, "Sign in with YouTube", MessageBoxButtons.YesNo) == DialogResult.Yes;

            switch (SignInWaitAnswerFor(yes, _signInWait is not null && ReferenceEquals(_signInWait, waiting)))
            {
                case SignInWaitAnswer.StopItAndStartAgain:
                    _signInAgain = true;
                    _signInAgainChoose = chooseAccount;
                    waiting!.Cancel();
                    break;
                case SignInWaitAnswer.KeepWaiting:
                    _ytSays.Text = SignInStillWaiting;
                    break;
            }

            return;
        }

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

        // WHY (30 Nov 2026, bug hunt 28): with Google's sign-in dropped
        // mid-stream, the card said "Press Sign in with YouTube" and this
        // press answered "Stop tonight's stream before changing the channel"
        // for up to ten minutes, until tonight's night failed by itself.
        // Nobody is signed in then, so there is no channel to change: the
        // press goes through, and the lost channel is matched below.
        if (SignInPressRefusedFor(YouTubeBusy(), who is not null, _ytSignInLost))
        {
            _ytSays.Text = "Stop tonight's stream before changing the channel.";
            return;
        }

        // WHY (30 Nov 2026, bug hunt 28 lookback): the lost channel counted
        // whatever the state. A sign-in that died at start-up is remembered
        // all night, so during Go live through the paste-the-link path (no
        // YouTube night) another account was refused as "a different
        // channel", and the same one was told the stream "carries on to" it
        // while the link still had to be pasted. Only while busy now.
        var channelBefore = ChannelBeforeFor(who?.ChannelId, _ytLostChannelId, YouTubeBusy());

        // Bug hunt 29 #Y6: the lost channel counts too while a Failed night's stream still goes out.
        channelBefore ??= ChannelBeforeFor(null, _ytLostChannelId, FailedNightStillGoingOut());
        var lostChannelTitle = who is null && channelBefore is not null ? _ytLostChannelTitle : null;
        var signInWasLost = who is null && channelBefore is not null;

        if (AppDialog.Show(this, note + "Your browser opens at Google's sign-in; come back here when it says so.", "Sign in with YouTube", MessageBoxButtons.OKCancel) != DialogResult.OK)
        {
            return;
        }

        // One sign-in at a time; again only when a press asked for it (bug hunt 26 #28).
        while (true)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
            _signInWait = wait;
            _signInAgain = false;
            _signInChoosing = chooseAccount;
            _btnSignInAgain.Visible = true;

            try
            {
                _ytSays.Text = "Waiting for the browser...";

                // WHY (30 Nov 2026, bug hunt 27 L15): the "stop the stream
                // first" check above is made at the press, but the browser can
                // take minutes. A sign-in that finished after Go live had
                // started dropped tonight's night: Stop no longer ended the
                // broadcast, the viewer count stopped and no chapters were
                // written. Now, while the stream is on its way or live, the
                // same channel is taken and tonight's night kept, and another
                // channel is not taken at all (the old sign-in stays).
                var finish = SignInFinish.TakeIt;
                var channel = await auth.SignInAsync(chooseAccount, wait.Token, mayTake: picked =>
                {
                    finish = SignInFinishNow(channelBefore, picked.Id);
                    return finish != SignInFinish.Refuse;
                });
                _ytSignedIn = await Task.Run(() => auth.SignedIn, token);
                _ytSignInLost = false;
                _ytLostChannelId = null;
                _ytLostChannelTitle = null;

                if (finish == SignInFinish.KeepTonightsNight)
                {
                    // Bug hunt 28: the lost channel back counts as signed in again, not as a pasted link.
                    _ytSays.Text = SignInKeptWords(channelBefore is not null, channel.Title);
                    return;
                }

                Flow.ForgetNight();

                // WHY (30 Nov 2026, bug hunt 26 #1): the broadcast object
                // was dropped here and nothing went back for tonight's
                // broadcast. A sign-in that ran out mid-stream ("Sign in to
                // YouTube again") was put right as told, and HeatCaller then
                // forgot the live broadcast for the rest of the night: no
                // viewer count, Stop never reached YouTube, no chapters.
                // The fresh object is now asked to go back onto a saved,
                // unfinished broadcast. It only takes one saved under this
                // same channel (the plan carries the channel's id), so a
                // real switch of channel still starts clean.
                AskForResumeNow();
                _ytSays.Text = $"Signed in. Tonight streams to {channel.Title}.";
                return;
            }
            catch (YouTubeException ex)
            {
                // WHY (30 Nov 2026, bug hunt 28 lookback): with Google's
                // sign-in dropped, another channel was refused with "HeatCaller
                // kept the channel it had... press Stop first", though nothing
                // was kept and the way back is the right account, not Stop.
                _ytSays.Text = SignInRefusedWords(ex.Reason, signInWasLost, lostChannelTitle);
                return;
            }
            catch (OperationCanceledException) when (_signInAgain && !token.IsCancellationRequested)
            {
                // The director asked for it to be started again. The old
                // sign-in has ended, so its listener is closed; round again
                // for the new one, as the last press asked for it.
                chooseAccount = _signInAgainChoose;
            }
            finally
            {
                if (ReferenceEquals(_signInWait, wait))
                {
                    _signInWait = null;
                    _btnSignInAgain.Visible = false;
                }
            }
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
        _ytSignInLost = false;
        _ytLostChannelId = null;
        _ytLostChannelTitle = null;
        Flow.ForgetNight();

        // Bug hunt 26 #1, #14: nobody is signed in, so nothing goes back onto a broadcast until the next sign-in asks.
        _ytResumeDue = false;
        _ytResumeTries = 0;
        _ytResumeNextUtc = DateTime.MinValue;
        _ytSays.Text = "Signed out: the sign-in is gone from this laptop.";
    }

    /// <summary>S5.16: tonight's broadcast made ahead, at the first race or an hour from now.</summary>
    private async Task ScheduleTonightAsync(CancellationToken token)
    {
        // WHY (30 Nov 2026, bug hunt 28): pressed while waiting for live or
        // live, it said tonight's stream was "on the channel as Upcoming"
        // with the stream on air, and if YouTube had ended the broadcast
        // unnoticed it made a second, empty Upcoming one and put it in place
        // of the live one, so Stop then said the stream "never went live".
        var refused = ScheduleRefusalFor(_settings.VideoEnabled, YouTubeBusy());

        if (refused is not null || Flow.NightFor() is not { } night)
        {
            _ytSays.Text = refused ?? _ytProblem ?? YouTubeWords.NoClientConfig;
            return;
        }

        // Bug hunt 29 #Y3: the first race of the race night the title names (6am to 6am), not of today's calendar date.
        DateTime? first = YouTubeNightPlan.FirstRaceLocalFor(DateTime.Now, _raceEvents.Active?.FirstRaceLocalTime)?.ToUniversalTime();
        var start = StreamWiring.ScheduleStartUtc(first, DateTime.UtcNow);
        var ok = await Task.Run(() => night.ScheduleAsync(start, token), token);
        _ytSays.Text = ScheduledWords(ok, night.Broadcast?.ScheduledStartUtc, start, night.PlanNote, night.Words);
    }

    /// <summary>
    /// Pure: what the card says after Schedule tonight's stream.
    /// WHY (1 Dec 2026, bug hunt 29 #Y2): it said "from" the start just
    /// worked out, while a broadcast scheduled earlier kept its old time on
    /// YouTube. The time said is now the broadcast's own (moved to the new
    /// start when YouTube took the change), and anything about the broadcast
    /// that doesn't match the club's settings is said after it (#Y1).
    /// </summary>
    internal static string ScheduledWords(bool ok, DateTime? broadcastStartUtc, DateTime askedStartUtc, string? planNote, string? nightWords)
    {
        if (!ok)
        {
            return nightWords ?? YouTubeWords.SomethingElse;
        }

        var from = (broadcastStartUtc ?? askedStartUtc).ToLocalTime();
        var said = $"Tonight's stream is on the channel as Upcoming, from {AppTime.TimeOfDay(from)}. Go live uses it.";
        return string.IsNullOrWhiteSpace(planNote) ? said : said + " " + planNote;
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

        // WHY (30 Nov 2026, bug hunt 26 #1): Save dropped the broadcast
        // object like a sign-in did, and nothing went back for tonight's
        // broadcast. Pressed with the details unchanged while the YouTube
        // row was red, it lost the live broadcast for the night. The fresh
        // object is asked to go back onto it once the details are read: it
        // only takes a broadcast saved under the channel still signed in,
        // and with details that no longer work YouTube refuses and nothing
        // is asked again until the next sign-in.
        // Not asked until the details have been read again (RebuildYouTubeAuth
        // asks then): a try left waiting from before must not run against
        // the old details in between.
        _ytResumeDue = false;
        _ytResumeTries = 0;
        _ytResumeNextUtc = DateTime.MinValue;
        _ = Task.Run(() => RebuildYouTubeAuth(resume: true));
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
                // Bug hunt 26 #28: never turned away without a word while a sign-in waits for the browser.
                StreamRun(null, ct => SignInToYouTubeAsync(chooseAccount: false, ct));
                return true;

            // WHY (30 Nov 2026, bug hunt 26 #3): with Stream sound unticked
            // the Sound light offered Set up OBS, which changes nothing
            // about the sound then. Its button is now this: Stream sound
            // ticked (the tick's own handler saves it), and OBS looked at
            // again straight away, so the row says what is still to do.
            case StreamChain.Fix.TurnOnStreamSound:
                _chkStreamSound.Checked = true;
                _obsLookNextUtc = DateTime.MinValue;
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

        if (SaysNoAddressForObsPc())
        {
            return;
        }

        // Phase 3 (3 Dec 2026): the director's press may stop a stream that isn't tonight's.
        await Flow.SetUpObsAsync(askFirst: true, token, mayStopStream: true);
    }

    /// <summary>
    /// WHY (30 Nov 2026, bug hunt 26 #23): with OBS on another PC and no
    /// address to give it, Set up OBS would refuse with "Start the phone
    /// pages server on Local Screens first", which isn't true - the server
    /// is running; it is the network that's missing. Said in its own words,
    /// on the card and in a box. True when it was said (so nothing is set up).
    /// </summary>
    private bool SaysNoAddressForObsPc()
    {
        if (_obsLink is not { Status.Connected: true } obs
            || !_settings.VideoEnabled
            || !NoAddressToGive(obs.ObsIsThisPc, _webServer.IsRunning, OverlayBase(obs.ObsIsThisPc)))
        {
            return false;
        }

        _obsSays.Text = NoAddressForObsPc;
        AppDialog.Show(this, NoAddressForObsPc, "Set up OBS");
        return true;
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
        var from = DateTime.UtcNow;
        var until = from + OneClick.ObsWait;

        // WHY (30 Nov 2026, bug hunt 28 #4): the wait ignored what the link
        // found and always ended on "tick Enable WebSocket server"; a refused
        // password or a too-old OBS now stops it in its own words (OneClick.ObsWaitStop).
        while (_obsLink?.Status.Connected != true && DateTime.UtcNow < until)
        {
            if (_obsLink is { } waiting && OneClick.ObsWaitStop(waiting.Problem, waiting.Status.ObsVersion, DateTime.UtcNow - from, waitOver: false) is { } stop)
            {
                return stop;
            }

            await Task.Delay(500, token);
        }

        return _obsLink?.Status.Connected == true ? null
            : OneClick.ObsWaitStop(_obsLink?.Problem ?? ObsProblem.None, _obsLink?.Status.ObsVersion, DateTime.UtcNow - from, waitOver: true);
    }

    /// <summary>Restart camera, pressed: what OBS answered is said.</summary>
    private async Task RestartCameraAsync(CancellationToken token)
    {
        if (await RestartCameraQuietAsync(token) is { } result)
        {
            _obsSays.Text = result.Words;
        }
    }

    /// <summary>
    /// The camera source off and on again; what OBS answered, or null with
    /// no OBS to ask. Says nothing itself (bug hunt 27 L5: the auto restart
    /// says what happened in its own words).
    /// </summary>
    private async Task<ObsResult?> RestartCameraQuietAsync(CancellationToken token)
    {
        if (ConnectedObs() is not { } obs)
        {
            return null;
        }

        _cameraWatchClear = true;
        _cameraPicture = (int)StreamChain.Picture.Unknown;
        return await Task.Run(() => ObsSetup.RestartCameraAsync(obs, token), token);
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

        // Bug hunt 26 #23: OBS on another PC with no address to give it has its own words.
        if (SaysNoAddressForObsPc())
        {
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
            _stripWrittenUtc = DateTime.UtcNow;
        }
    }

    /// <summary>When the Tonight's stream: going live strip was last written (bug hunt 32 P6).</summary>
    private DateTime? _stripWrittenUtc;

    /// <summary>
    /// Once a second: the going live strip's line, the test's check list and
    /// its phone link go with the race night they were written in.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 32 P6): nothing ever cleared the line or
    /// hid the strip, so with HeatCaller left open the next evening's Stream
    /// page still had "Tonight's stream: going live" under the header with
    /// last night's last words, the test's ticks and crosses and its phone
    /// link. A race night runs 6am to 6am (StreamPageLayout.StripKept). The
    /// line is cleared through the flow (SayLive), so it knows nothing is
    /// said; the strip stays while the stream key or Copy chapters is on it.
    /// WHY (1 Dec 2026, bug hunt 32 lookback PL1): a club not signed in to
    /// YouTube is always offered Copy chapters at Stop, and that button stayed
    /// into the next evening, so the strip was left up with last night's
    /// chapters and an empty line. And the look was taken once only, so the
    /// strip stayed up even after the key or the button went. Last night's
    /// chapters now go with its night, and the strip comes off whenever
    /// nothing of its night is kept and nothing is left on it
    /// (StreamPageLayout.StripHides).
    /// </remarks>
    private void LetLastNightsStripGo(bool streaming)
    {
        var kept = StreamPageLayout.StripKept(streaming || _streamTonight?.Live == true, _streamMainRunning, _stripWrittenUtc, DateTime.UtcNow);

        if (_stripWrittenUtc is not null && !kept)
        {
            _stripWrittenUtc = null;
            SayLive(string.Empty);
            _testLines.Text = string.Empty;
            _testLink.Text = string.Empty;
            _testLinkGrid.Visible = false;

            if (_copyChaptersShown)
            {
                DropChapters();
            }
        }

        // Read from what was set, not Visible, which reads false while the Stream page itself is hidden.
        if (_goingLiveCard is { } card && StreamPageLayout.StripHides(kept, _keyText.Text.Length > 0, _copyChaptersShown))
        {
            card.Visible = false;
        }
    }

    /// <summary>
    /// The Stream page's flows (StreamNightFlow) on this window: each call
    /// comes on the window's thread, since the flows are started from its
    /// buttons and come back to it after every await.
    /// </summary>
    private sealed class StreamScreen(MainForm form) : IStreamNightScreen
    {
        // Phase 0 (3 Dec 2026, plans/stream-reliability-plan.md): what the
        // page says, each step it shows, every box and question, into the
        // session log - what the director saw, in order, for afterwards.
        public void SayLive(string words)
        {
            StreamJournal.Changed("going live card", "Going live card: " + words);
            form.ShowLiveWords(words);
        }

        public void SayObs(string words)
        {
            StreamJournal.Changed("obs card", "OBS card: " + words);
            form._obsSays.Text = words;
        }

        public void ShowCameras(IReadOnlyList<ObsCamera> cameras, ObsCamera? picked) => form.FillCameraBox(cameras, picked);

        public void ShowUpload(double mbps) => form.ShowMeasuredUpload(mbps);

        // On the window's thread, in order, as SayLive is (plans/stream-wait-motion-plan.md).
        public void RunStep(StreamRun.Report report)
        {
            StreamJournal.Changed("step", StreamJournal.StepLine(report));
            form._streamPage?.RunReport(report);
        }

        public void RunPlan(IReadOnlyList<StreamRun.Id> plan) => form._streamPage?.RunPlan(plan);

        public void Tell(string words, string title)
        {
            StreamJournal.Note($"Box \"{title}\": {words}");

            if (form.InvokeRequired)
            {
                form.BeginInvoke(() => AppDialog.Show(form, words, title));
                return;
            }

            AppDialog.Show(form, words, title);
        }

        public void SayYouTube(string words)
        {
            StreamJournal.Changed("youtube card", "YouTube card: " + words);
            SetText(form._ytSays, words);
        }

        public bool Confirm(string question, string title)
        {
            var yes = AppDialog.Show(form, question, title, MessageBoxButtons.YesNo) == DialogResult.Yes;
            StreamJournal.Note($"Asked \"{title}\": {question} - {(yes ? "Yes" : "No")}.");
            return yes;
        }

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
                form._stripWrittenUtc = DateTime.UtcNow;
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
            // WHY (30 Nov 2026, bug hunt 26 #26): the button was only ever
            // turned on here, never off, and nothing noted which piece the
            // chapters were for. Chapters that went into the video's
            // description left an earlier piece's button (and the "Copy
            // chapters is in the strip above" line) behind. The button now
            // shows only when it is needed for these chapters, and they are
            // tied to the piece just ended (CopyChaptersOffered).
            form._chaptersBlock = block;
            form._chaptersForPieceUtc = form.LastRealPiece()?.StartedUtc;
            form._copyChaptersShown = showCopyButton && block.Length > 0;
            form._copyChapters.Visible = form._copyChaptersShown;
        }

        public void ShowTesting(bool on)
        {
            if (on)
            {
                form._testYouTubeShows.Checked = false;
                form._goingLiveCard!.Visible = true;
                form._stripWrittenUtc = DateTime.UtcNow;
            }

            form._testYouTubeShows.Visible = on;
        }

        // Phase 1 (3 Dec 2026): signed in, YouTube itself says whether it gets the picture, so there's no box to tick.
        public void ShowStudioTick(bool on) => form._testYouTubeShows.Visible = on;

        public bool YouTubeStudioShowsPicture => form._testYouTubeShows.Checked;

        public void ShowTestLines(string lines, string? phoneLink)
        {
            form._testLines.Text = lines;
            form._testLink.Text = phoneLink ?? string.Empty;
            form._testLinkGrid.Visible = phoneLink is not null;
            form._stripWrittenUtc = DateTime.UtcNow;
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

    /// <summary>
    /// Whether the tick asks OBS what it is showing: only on the tick the
    /// stream is seen to stop, and only when Be right back is on (bug hunt
    /// 26 #16). The answer goes to StreamStoppedTakesBeRightBackOff. Pure.
    /// </summary>
    internal static bool StreamStopAsksObsItsScene(bool wasStreaming, bool streamingNow, bool beRightBackOn) =>
        wasStreaming && !streamingNow && beRightBackOn;

    /// <summary>
    /// Whether a stream just seen to stop takes Be right back off (bug hunt
    /// 26 #16): only for the stop itself, only when it is on, and - the
    /// lookback - only when OBS says it is showing some other scene. While
    /// OBS still shows Be right back it stays on, so when the stream starts
    /// again HeatCaller's own still puts the race back by itself and a
    /// director's own still holds the race's scene switches. A scene OBS
    /// didn't give (<paramref name="programScene"/> null or empty) proves
    /// nothing and leaves it on. Pure.
    /// </summary>
    internal static bool StreamStoppedTakesBeRightBackOff(bool wasStreaming, bool streamingNow, bool beRightBackOn, string? programScene) =>
        wasStreaming && !streamingNow && beRightBackOn
        && programScene is { Length: > 0 }
        && !string.Equals(programScene, ObsSetupPlan.BeRightBack, StringComparison.Ordinal);
}
