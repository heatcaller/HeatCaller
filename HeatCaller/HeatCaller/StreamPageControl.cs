namespace HeatCaller;

/// <summary>
/// THE STREAM PAGE (28 Nov 2026, stream setup plan S1; rebuilt 29 Nov 2026,
/// Asher: "it's a mess right now. the experience has improved but it's
/// confusing", plans/stream-tab-redesign-plan.md option H with the fix
/// guide).
///
/// WHY the rebuild: the page said the same status in the signal path, a
/// callout, Every link and each card's own line; setup (about 85% of it)
/// and the night were mixed on one long scroll; and nothing showed what
/// viewers actually get - which is how a stream of the Starting soon card
/// on black looked green. Top to bottom now:
///
///   Header        the one line ("Not live · 39.4 Mbps up · 1080p30" or
///                 "LIVE 1:24:05 · 37 watching") and the one main button
///                 (StreamPageLayout.MainButtonFor), with the night's other buttons.
///   Going live    MainForm's strip: what Go live / Test the stream are
///                 doing, the stream key behind Show, chapters.
///   The guide     set-up (B's six steps) until each has been done once;
///                 then folded, or the fix guide for a problem later on.
///   Top           What people see (OBS's program, with its scene), the
///                 Graphics panel beside it, and the camera on its own.
///   The rows      one per part of the stream, opening to its settings;
///                 while live, folded into a line of lights.
///
/// What it shows comes from <see cref="InputSource"/> and
/// <see cref="FactsSource"/>, read once a second; the page only draws, and
/// every button is an event MainForm answers.
/// </summary>
internal sealed class StreamPageControl : UserControl
{
    private readonly TextSize _textSize = new();
    private readonly PageStack _page;
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 1000 };
    private string _drawn = string.Empty;

    // Header.
    private readonly Label _headerLine = new() { AutoSize = true, UseMnemonic = false };
    private readonly Button _main = new() { AutoSize = true };
    private StreamPageLayout.MainButton _mainShown = new("Go live", StreamPageLayout.MainAction.GoLive);

    // Top: what people see, the graphics, the camera.
    private readonly TopRow _top = new();
    private readonly Section _onAir = new("What people see");
    private readonly Label _onAirScene = new() { AutoSize = true, UseMnemonic = false };
    private readonly Section _graphics = new("Graphics");
    private readonly Section _camera = new("Camera");
    private readonly Button[] _scenes =
    [
        new() { Text = ObsSetupPlan.StartingSoon, AutoSize = true },
        new() { Text = ObsSetupPlan.Racing, AutoSize = true },
        new() { Text = ObsSetupPlan.BeRightBack, AutoSize = true },
    ];

    // The guide: set-up, folded, the fix guide, fixed, or stream ended.
    private readonly Section _guide = new();
    private readonly Label _guideTitle = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label _guideSub = new() { AutoSize = true, UseMnemonic = false };
    private readonly ProgressStrip _guideBar = new();
    private readonly ButtonBar _guideSteps = new(tight: true);
    private readonly Button[] _stepButtons = new Button[StreamPageLayout.AllSteps.Count];
    private readonly Label _guideNow = new() { AutoSize = true, UseMnemonic = false };
    private readonly Button _guideBack = new() { Text = "Back", AutoSize = true };
    private readonly Button _guideDo = new() { AutoSize = true };
    private readonly Button _guideSkip = new() { Text = "Done, next step", AutoSize = true };
    private readonly Button _guidePaste = new() { Text = "Paste a link each night instead", AutoSize = true, Visible = false };
    private readonly Button _guideChange = new() { Text = "Change the setup", AutoSize = true };

    // TEMPORARY (3 Dec 2026, Asher: "this is a tempoary button I want to use
    // to see the onboarding experience. once I'm done updating the UI I will
    // remove it."): signs out and forgets the setup (StreamPageLayout.ForgetSetup).
    private readonly Button _guideStartAgain = new() { Text = StartAgainText, AutoSize = true };

    /// <summary>The temporary button's words.</summary>
    internal const string StartAgainText = "Start the setup again";

    /// <summary>Start the setup again was pressed: MainForm asks, signs out and forgets the setup.</summary>
    public event Action? StartAgainRequested;

    /// <summary>Presses Start the setup again (the tests).</summary>
    internal void PressStartAgain() => _guideStartAgain.PerformClick();

    /// <summary>Whether Start the setup again shows (the tests).</summary>
    internal bool StartAgainShown => _shownNow.TryGetValue(_guideStartAgain, out var on) && on;
    private readonly TableLayoutPanel _fixList = new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        ColumnCount = 3,
        Margin = Padding.Empty,
        Tag = AppTheme.KeepBackColor,
    };
    private readonly Label[] _fixNumbers = new Label[6];
    private readonly Label[] _fixWords = new Label[6];
    private readonly Button[] _fixButtons = new Button[6];
    private readonly ButtonBar[] _fixBars = new ButtonBar[6];
    private readonly StreamChain.Fix[] _fixShown = new StreamChain.Fix[6];
    private readonly Label _stillFine = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label _flaky = new() { AutoSize = true, UseMnemonic = false };
    private readonly ButtonBar _guideButtons = new();

    /// <summary>
    /// The header's buttons. WHY (3 Dec 2026, stream reliability final lookback):
    /// during setup the header's buttons all step aside, and the row was left
    /// showing with nothing in it - an empty strip squeezed to no height
    /// (LayoutTests). It hides when none of its buttons shows.
    /// </summary>
    private readonly ButtonBar _headerButtons = new();

    // The rows.
    private readonly Dictionary<StreamPageLayout.Row, StreamRow> _rows = new();

    // WHY (30 Nov 2026, Asher: "Under the header always"): the lights showed
    // only while live, below the guide. They sit under the header now, in
    // every state, so a long run's motion is beside the button pressed.
    private readonly SignalPathControl _lights = new();

    // Motion while it works (30 Nov 2026, plans/stream-wait-motion-plan.md, option H).
    private readonly StreamWaitLine _line = new();
    private readonly StreamGoingButton _going = new();
    private readonly Button _stopTrying = new() { Text = StopTryingText, AutoSize = true, Visible = false };

    /// <summary>D1's button, and what it says once pressed, until the step under way ends.</summary>
    internal const string StopTryingText = "Stop trying";
    internal const string StoppingText = "Stopping after this step";

    /// <summary>Stop trying was pressed (D1).</summary>
    public event Action? StopTryingRequested;

    /// <summary>Whether Stop trying shows, and what it says (the tests).</summary>
    internal (bool Shown, string Text, bool Enabled) StopTryingLook => (_shownNow.TryGetValue(_stopTrying, out var on) && on, _stopTrying.Text, _stopTrying.Enabled);

    /// <summary>Presses Stop trying (the tests).</summary>
    internal void PressStopTrying() => OnStopTrying();

    private void OnStopTrying()
    {
        if (!_stopTrying.Enabled || !Run.Working)
        {
            return;
        }

        SetText(_stopTrying, StoppingText);
        _stopTrying.Enabled = false;
        StopTryingRequested?.Invoke();
    }

    /// <summary>
    /// D4 (30 Nov 2026, Asher: "All as suggested"): HeatCaller restarting the
    /// camera by itself shows on the Camera and OBS row only: its light in
    /// the working colour and the words saying which try it is. Not the
    /// line or the strip, which are for work the director started. Null
    /// gives the row back to the chain.
    /// </summary>
    public void RowWorking(StreamPageLayout.Row row, string? words)
    {
        if (_rows.TryGetValue(row, out var r) && r.WorkingWords != words)
        {
            r.WorkingWords = words;
            Redraw(force: true);
        }
    }

    internal string? RowWorkingWords(StreamPageLayout.Row row) => _rows.TryGetValue(row, out var r) ? r.WorkingWords : null;
    private readonly Label _ladder = new() { AutoSize = true, UseMnemonic = false, Visible = false };
    private readonly System.Windows.Forms.Timer _motion = new() { Interval = 33 };

    // WHY (29 Nov 2026, Asher: "where did the green flow of dots go"): once a
    // row had been opened, the page never folded back into the line of
    // lights while live, and there was no way from the lights to the rows.
    // Now the lights show whenever you're live, with a button under them for
    // the rows; closing a row lets the page fold again.
    private readonly Button _eachPart = new() { Text = "Show each part", AutoSize = true, Visible = false };
    private readonly ButtonBar _eachPartBar = new();
    private bool _rowsAsked;

    /// <summary>Whether "Hide each part" is what the button says and does: the rows were asked for, or a row was opened by hand.</summary>
    private bool EachPartHides => _rowsAsked || _openedByPerson;
    private readonly Label _notice = new() { AutoSize = true, UseMnemonic = false };

    // The Studio, when it's open in the page (plan G3).
    private readonly Section _studioBar = new() { Visible = false };
    private readonly Panel _studioHost = new() { Visible = false, Margin = Padding.Empty };
    private Control? _studio;

    // State the guide needs between ticks.
    private StreamPageLayout.Row? _open;
    private bool _openedByPerson;
    private StreamPageLayout.Step? _focus;
    private bool _guideHidden;
    private DateTime? _fixedUntilUtc;
    private int _lastFixCount;
    private readonly DateTime _startedUtc = DateTime.UtcNow;
    private IReadOnlySet<StreamPageLayout.Step> _done = new HashSet<StreamPageLayout.Step>();

    /// <summary>The night's problems (F4, F7, F8): fed once a second whether or not the page shows.</summary>
    public StreamProblemLog Problems { get; } = new();

    /// <summary>Go live as a second button, beside a fix (fix guide look-back).</summary>
    public Button GoLiveButton { get; } = new() { Text = "Go live", AutoSize = true };
    public Button TestButton { get; } = new() { Text = "Test the stream", AutoSize = true };

    /// <summary>Print the notice, at the top of the page with the streamed-event line (1 Dec 2026); it was in the Sound row.</summary>
    public Button PrintNoticeButton { get; } = new() { Text = "Print the notice", AutoSize = true };

    private readonly ButtonBar _noticeBar = new();
    public Button StopButton { get; } = new() { Text = "Stop", AutoSize = true };
    public Button BeRightBackButton { get; } = new() { Text = "Be right back", AutoSize = true };

    /// <summary>The program picture (What people see).</summary>
    public PictureBox OnAirPicture { get; } = new() { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black };

    /// <summary>What the page is worked out from, read once a second. Null draws every light off.</summary>
    public Func<StreamChain.Input>? InputSource { get; set; }

    /// <summary>The rest of what the page needs: the graphics, the saved steps, the live numbers.</summary>
    public Func<PageFacts>? FactsSource { get; set; }

    /// <summary>A fix button was pressed - a row's, a step's or the guide's.</summary>
    public event Action<StreamChain.Fix>? FixRequested;

    /// <summary>The one main button was pressed.</summary>
    public event Action<StreamPageLayout.MainButton>? MainRequested;

    /// <summary>The steps done changed: MainForm saves them.</summary>
    public event Action<IReadOnlySet<StreamPageLayout.Step>>? StepsChanged;

    /// <summary>"Paste a link each night instead" (plan L2).</summary>
    public event Action? PasteLinksChosen;

    /// <summary>A scene button under What people see.</summary>
    public event Action<string>? SceneRequested;

    /// <summary>The six statuses last drawn - for Race Control's STREAM block and the tests (L4).</summary>
    public IReadOnlyList<StreamChain.Status> Shown { get; private set; } = [];

    /// <summary>The six rows last drawn.</summary>
    public IReadOnlyList<StreamPageLayout.RowLook> RowsShown { get; private set; } = [];

    /// <summary>The main button last drawn.</summary>
    public StreamPageLayout.MainButton MainShown => _mainShown;

    /// <summary>The row open, if any.</summary>
    public StreamPageLayout.Row? OpenRow => _open;

    /// <summary>What the page needs beyond the chain's input.</summary>
    public sealed record PageFacts
    {
        public StreamPageLayout.GraphicsFacts Graphics { get; init; } = new(false, false, string.Empty, true, 0, 0);
        public IReadOnlyList<string> SavedSteps { get; init; } = [];
        public bool YouTubeChosen { get; init; }
        public bool Tested { get; init; }
        public bool BeRightBackOn { get; init; }
        public int? Watching { get; init; }
        public double UploadMbps { get; init; }
        public string? Quality { get; init; }
        public string OnAirScene { get; init; } = string.Empty;

        /// <summary>The Stream ended words (L15, F8), or empty.</summary>
        public string EndedWords { get; init; } = string.Empty;

        /// <summary>
        /// OBS is connected and has said, on this connection, that its stream
        /// is stopped (bug hunt 28 lookback): not just a link that dropped or
        /// has only just come back.
        /// </summary>
        public bool ObsSaidStreamStopped { get; init; }
    }

    public StreamPageControl()
    {
        using var building = LayoutFreeze.HoldWhileBuilding();
        Dock = DockStyle.Fill;
        BackColor = AppTheme.Background;
        _page = new PageStack();

        // Header: the one line and the buttons.
        _textSize.Wear(_headerLine, () => AppTheme.HeadingFont);
        _main.Click += (_, _) => MainRequested?.Invoke(_mainShown);
        AppTheme.StyleButton(_main, AppTheme.ButtonKind.Primary);

        foreach (var b in new[] { GoLiveButton, TestButton, StopButton, BeRightBackButton })
        {
            AppTheme.StyleButton(b, AppTheme.ButtonKind.Secondary);
        }

        // Top: what people see, its scene and the scene buttons; then the graphics; then the camera.
        OnAirPicture.Size = new Size(UiLayout.AtTextSize(420), UiLayout.AtTextSize(236));
        OnAirPicture.AccessibleName = "What people see: OBS's picture";
        _onAir.Add(OnAirPicture, stretch: false, gapBelow: UiLayout.HintGap);
        _textSize.Wear(_onAirScene, () => AppTheme.SmallFont);
        _onAirScene.ForeColor = AppTheme.TextMuted;
        _onAir.Add(_onAirScene, gapBelow: UiLayout.HintGap);

        foreach (var b in _scenes)
        {
            var scene = b.Text;
            b.Tag = scene;
            AppTheme.StyleButton(b, AppTheme.ButtonKind.Secondary);
            b.Click += (_, _) => SceneRequested?.Invoke(scene);
        }

        _onAir.Add(new ButtonBar(tight: true).With(_scenes), gapBelow: 0);
        _top.Set(_onAir, _graphics, _camera);

        // The guide.
        _textSize.Wear(_guideTitle, () => AppTheme.BoldFont);
        _textSize.Wear(_guideSub, () => AppTheme.SmallFont);
        _guideSub.ForeColor = AppTheme.TextMuted;
        _textSize.Wear(_guideNow, () => AppTheme.BodyFont);
        _textSize.Wear(_stillFine, () => AppTheme.SmallFont);
        _stillFine.ForeColor = AppTheme.TextMuted;
        _textSize.Wear(_flaky, () => AppTheme.SmallFont);
        _flaky.ForeColor = AppTheme.Warning;

        for (var i = 0; i < _stepButtons.Length; i++)
        {
            var step = StreamPageLayout.AllSteps[i];
            _stepButtons[i] = new Button { AutoSize = true, Text = StreamPageLayout.StepName(step) };
            AppTheme.StyleButton(_stepButtons[i], AppTheme.ButtonKind.Secondary);
            _stepButtons[i].Click += (_, _) => FocusStep(step);
        }

        _guideSteps.With(_stepButtons);

        _guideBack.Click += (_, _) => MoveFocus(-1);
        _guideSkip.Click += (_, _) => SkipStep();
        _guideDo.Click += (_, _) => DoStep();
        _guidePaste.Click += (_, _) => PasteLinksChosen?.Invoke();
        _guideChange.Click += (_, _) =>
        {
            // WHY (29 Nov 2026, bug hunt 25 #18): this button only ever
            // opened the steps. With all six done there was no way to close
            // them again (Done, next step is hidden for a step already
            // done), so the fix guide and the Stream ended summary never
            // showed until HeatCaller was restarted. It closes them too now.
            if (_changing)
            {
                SetUpFinished();
                return;
            }

            _guideHidden = false;
            _focus = StreamPageLayout.AllSteps[0];
            _changing = true;
            Redraw(force: true);
        };
        _guideStartAgain.Click += (_, _) => StartAgainRequested?.Invoke();
        AppTheme.StyleButton(_guideDo, AppTheme.ButtonKind.Secondary);

        foreach (var b in new[] { _guideBack, _guideSkip, _guidePaste, _guideChange, _guideStartAgain })
        {
            AppTheme.StyleButton(b, AppTheme.ButtonKind.Secondary);
        }

        _fixList.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _fixList.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        _fixList.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        for (var i = 0; i < 6; i++)
        {
            var index = i;
            _fixNumbers[i] = _textSize.Wear(new Label { AutoSize = true, Margin = new Padding(0, 6, 10, 4), UseMnemonic = false }, () => AppTheme.BoldFont);
            _fixWords[i] = _textSize.Wear(new Label { AutoSize = true, Margin = new Padding(0, 6, 8, 4), UseMnemonic = false, MaximumSize = new Size(UiLayout.AtTextSize(640), 0) }, () => AppTheme.BodyFont);
            _fixButtons[i] = new Button { AutoSize = true, Margin = new Padding(0, 0, 0, 2) };
            _fixBars[i] = new ButtonBar(tight: true).With(_fixButtons[i]);
            AppTheme.StyleButton(_fixButtons[i], AppTheme.ButtonKind.Secondary);
            _fixButtons[i].Click += (_, _) => FixRequested?.Invoke(_fixShown[index]);
            _fixList.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _fixList.Controls.Add(_fixNumbers[i], 0, i);
            _fixList.Controls.Add(_fixWords[i], 1, i);
            _fixList.Controls.Add(_fixBars[i], 2, i);
        }

        _guide.Add(_guideTitle, gapBelow: UiLayout.HintGap);
        _guide.Add(_guideSub, gapBelow: UiLayout.HintGap);
        _guide.Add(_guideBar, gapBelow: UiLayout.RowGap);
        _guide.Add(_guideSteps, gapBelow: UiLayout.RowGap);
        _guide.Add(_fixList, gapBelow: UiLayout.HintGap);
        _guide.Add(_guideNow, gapBelow: UiLayout.HintGap);
        _textSize.Wear(_notice, () => AppTheme.SmallFont);
        _guide.Add(_stillFine, gapBelow: UiLayout.HintGap);
        _guide.Add(_flaky, gapBelow: UiLayout.HintGap);
        _guide.Add(_guideButtons.With(_guideBack, _guideDo, _guideSkip, _guidePaste, _guideChange, _guideStartAgain), gapBelow: 0);

        AppTheme.StyleButton(_eachPart, AppTheme.ButtonKind.Secondary);
        _eachPart.Click += (_, _) =>
        {
            // WHY (30 Nov 2026, bug hunt 27 L9): the press flipped _rowsAsked,
            // but the button reads "Hide each part" whenever a row was opened
            // by hand too (a light click opens one). Live with the rows folded,
            // a click on the Camera light showed "Hide each part", and the
            // first press only set _rowsAsked to true: nothing folded, and a
            // second press was needed. The press now does what the button
            // says, from the same test (EachPartHides).
            _rowsAsked = !EachPartHides;

            if (!_rowsAsked)
            {
                ForgetOutsideRow();
                _open = null;
                _openedByPerson = false;
            }

            Redraw(force: true);
        };

        // The rows.
        foreach (var row in StreamPageLayout.AllRows)
        {
            var r = new StreamRow(row, _textSize);
            r.Toggled += () => ToggleRow(row);
            r.FixPressed += fix => FixRequested?.Invoke(fix);
            _rows[row] = r;
        }

        _textSize.Wear(_notice, () => AppTheme.SmallFont);
        _notice.ForeColor = AppTheme.TextMuted;
        _notice.Text = "This event is streamed: put the notice on the door, and keep the camera off the pits.";
        AppTheme.StyleButton(PrintNoticeButton, AppTheme.ButtonKind.Secondary);
        _noticeBar.With(PrintNoticeButton);

        // The Studio's bar: back to the stream (G3).
        var back = new Button { Text = "← Back to the stream", AutoSize = true };
        AppTheme.StyleButton(back, AppTheme.ButtonKind.Secondary);
        back.Click += (_, _) => StudioClosed?.Invoke();
        _studioBar.Add(new ButtonBar().With(back), gapBelow: 0);

        // WHY (1 Dec 2026, Asher): the streamed-event notice is the top of
        // the page, with Print the notice beside its words. The line sat
        // under the buttons and sent the director to a button "under Sound",
        // in a row that is shut most of the night.
        _page.Add(_notice, gapBelow: UiLayout.HintGap);
        _page.Add(_noticeBar, gapBelow: UiLayout.SectionGap);

        _page.Add(_headerLine, gapBelow: UiLayout.HintGap);
        _going.AutoSize = true;
        AppTheme.StyleButton(_stopTrying, AppTheme.ButtonKind.Secondary);
        _stopTrying.Click += (_, _) => OnStopTrying();
        _page.Add(_headerButtons.With(_main, _going, _stopTrying, GoLiveButton, TestButton, BeRightBackButton, StopButton), gapBelow: UiLayout.RowGap);

        // Under the header, always: the patience line, the lights, Show each part, and the line's words.
        _page.Add(_line, gapBelow: UiLayout.HintGap);
        _page.Add(_lights, gapBelow: UiLayout.HintGap);
        _lights.LinkClicked += OpenRowForLink;
        _page.Add(_eachPartBar.With(_eachPart), gapBelow: UiLayout.HintGap);
        _textSize.Wear(_ladder, () => AppTheme.SmallFont);
        _ladder.ForeColor = AppTheme.TextMuted;
        _page.Add(_ladder, gapBelow: UiLayout.RowGap);

        Run.Changed += OnRunChanged;
        Run.Learned += (id, took) =>
        {
            if (RunHistory?.Invoke() is { } history)
            {
                StreamStepHistory.Add(history, id, took);
                RunHistoryChanged?.Invoke();
            }
        };
        _motion.Tick += (_, _) => Animate();
        Disposed += (_, _) => _motion.Dispose();
        Controls.Add(_page);

        _tick.Tick += (_, _) => Redraw();
        _tick.Start();
        Disposed += (_, _) => _tick.Dispose();
    }

    private bool _changing;
    private bool _built;
    private bool _mainRunning;

    /// <summary>Whether the last drawing was live (Change the setup closes when that turns).</summary>
    private bool _wasLive;

    /// <summary>
    /// Go live or Fix all is running: the main button is held while it
    /// would start one of them again (StreamPageLayout.MainHeld).
    /// WHY (29 Nov 2026, bug hunt 25 #15): the button stayed pressable for
    /// the ten seconds or more Go live takes, and a second press ran it all
    /// twice at once.
    /// </summary>
    public bool MainRunning
    {
        get => _mainRunning;
        set
        {
            _mainRunning = value;
            HoldMain();
        }
    }

    /// <summary>Whether the main button can be pressed (the tests).</summary>
    internal bool MainEnabled => _main.Enabled;

    // ---------------------------------------------------------------- motion while it works

    /// <summary>The long run under way, step by step (StreamRunTracker).</summary>
    public StreamRunTracker Run { get; } = new();

    /// <summary>What this laptop has learned about each step's time (AppSettings.StreamStepHistoryMs); null learns nothing.</summary>
    public Func<Dictionary<string, List<long>>>? RunHistory { get; set; }

    /// <summary>A step's time was learned: MainForm saves the settings.</summary>
    public event Action? RunHistoryChanged;

    /// <summary>The clock the motion is drawn by (the tests give their own).</summary>
    internal Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

    /// <summary>Windows' "Show animations" (AppMotion); the tests give their own.</summary>
    internal Func<bool> MotionOn { get; set; } = () => AppMotion.On;

    /// <summary>A long run started (a press).</summary>
    public void RunStarted(StreamPageLayout.LongRun kind)
    {
        _going.Font = _main.Font;
        _going.MinimumSize = _main.Size;
        SetText(_stopTrying, StopTryingText);
        _stopTrying.Enabled = true;
        Run.Start(kind, UtcNow());
    }

    public void RunPlan(IReadOnlyList<StreamRun.Id> plan) => Run.SetPlan(plan);

    public void RunReport(StreamRun.Report report) => Run.Report(report, UtcNow());

    /// <summary>The button's work is over (YouTube showing the stream may still be waited for).</summary>
    public void RunEnded() => Run.End(UtcNow());

    /// <summary>The stream was stopped: Go live's wait on YouTube ends quietly (bug hunt 28 page-1).</summary>
    public void RunTailDropped() => Run.TailDropped(UtcNow());

    /// <summary>The look last worked out (the tests).</summary>
    internal StreamWaitLook.Look MotionShown { get; private set; } = StreamWaitLook.Look.Nothing;

    /// <summary>The timer that moves things runs (the tests: only while something moves or is waited for).</summary>
    internal bool MotionTicking => _motion.Enabled;

    /// <summary>The filling button (the tests).</summary>
    internal (bool Shown, string Caption, double Fill) GoingLook => (_shownNow.TryGetValue(_going, out var on) && on, _going.Caption, _going.Fill);

    internal string LadderWords => _ladder.Text;

    internal StreamWaitLook.Turn LineTurn => _line.Turn;

    internal (StreamChain.LinkId? Link, StreamWaitLook.Turn Turn) LightsRun => _lights.RunShown;

    private void OnRunChanged()
    {
        // The button's work starting or ending changes which button shows: a
        // full draw - unless this came from inside one (the tail's end, seen
        // by Redraw itself), which goes on to draw it.
        if (!_redrawing)
        {
            Redraw();
        }

        Animate();
    }

    private bool _redrawing;

    /// <summary>
    /// One frame of the motion. The timer runs every 33 ms only while
    /// something moves and the page shows (OBS may be encoding on this
    /// laptop: rule 8); twice a second while it waits on the person, is held
    /// still (animations off) or is hidden; and not at all once nothing is
    /// left to draw.
    /// </summary>
    internal void Animate()
    {
        var now = UtcNow();
        var look = StreamWaitLook.At(Run, now, RunHistory?.Invoke(), MotionOn());
        MotionShown = look;

        // Drawn whether or not the page shows (it's only the timer's speed
        // that waits on that), so a page shown half-way is right at once.
        _line.Show(look.Line, look.Glow);
        _lights.ShowRun(look.Link, look.LinkTurn, look.Dot, look.Moving);

        if (look.ButtonShown)
        {
            _going.Show(look.Fill, look.Caption);
        }

        SetText(_ladder, look.Ladder);

        if (_ladder.Visible != look.Ladder.Length > 0)
        {
            _ladder.Visible = look.Ladder.Length > 0;
        }

        var something = look != StreamWaitLook.Look.Nothing || Run.Working || Run.Tail;
        var interval = look.Moving && Visible ? 33 : 500;

        if (!something)
        {
            _motion.Stop();
            return;
        }

        if (_motion.Interval != interval)
        {
            _motion.Interval = interval;
        }

        if (!_motion.Enabled)
        {
            _motion.Start();
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);

        // Shown half-way through a run: drawn from the run's state at once, and the timer back to speed.
        if (Visible)
        {
            Animate();
        }
    }

    private void HoldMain()
    {
        var on = !StreamPageLayout.MainHeld(_mainRunning, _mainShown);

        if (_main.Enabled != on)
        {
            _main.Enabled = on;
        }

        // WHY (30 Nov 2026, bug hunt 25 #15, open items): Test the stream
        // and the small Go live stayed pressable while Go live, Fix all or
        // Set up OBS ran, so a test stream could be started on top of the
        // real one being made. Both are off while any of that long work
        // runs. Stop and Be right back are never touched here.
        foreach (var b in new[] { GoLiveButton, TestButton })
        {
            if (b.Enabled == _mainRunning)
            {
                b.Enabled = !_mainRunning;
            }
        }
    }

    /// <summary>Whether Test the stream and the small Go live can be pressed (the tests).</summary>
    internal bool LongButtonsEnabled => GoLiveButton.Enabled && TestButton.Enabled;

    /// <summary>The Back to the stream button above the Studio.</summary>
    public event Action? StudioClosed;

    /// <summary>MainForm's Going live strip, under the header (L7, L8, L14).</summary>
    public void HostStrip(Control strip) => _page.Add(strip, gapBelow: UiLayout.SectionGap);

    /// <summary>The Graphics panel's content (G1).</summary>
    public void HostGraphics(Control content) => _graphics.Add(content, gapBelow: 0);

    /// <summary>The camera picture and its line.</summary>
    public void HostCamera(Control picture, Control words)
    {
        _camera.Add(picture, stretch: false, gapBelow: UiLayout.HintGap);
        _camera.Add(words, gapBelow: 0);
    }

    /// <summary>A row's settings.</summary>
    public void HostRow(StreamPageLayout.Row row, Control body) => _rows[row].HostBody(body);

    /// <summary>Puts the top, the guide and the rows on the page, once the hosted parts are in.</summary>
    public void Finish()
    {
        if (_built)
        {
            return;
        }

        _built = true;

        // (The streamed-event notice was added here, under the buttons, from
        // 29 Nov 2026; it is the top of the page now - see the constructor.)
        // WHY (2 Dec 2026, Asher: "The setup bar should be above the what
        // people see window"): the guide sat under the pictures, so in setup
        // the step to do now was below a screen-high OBS picture, a scroll
        // away from the header's Go live, Test the stream and Open Club
        // Website buttons. It goes straight under the header now, and the
        // pictures under it.
        _page.Add(_guide, gapBelow: UiLayout.SectionGap);
        _page.Add(_top, gapBelow: UiLayout.SectionGap);

        foreach (var row in StreamPageLayout.AllRows)
        {
            _page.Add(_rows[row].Card, gapBelow: UiLayout.RowGap);
        }

        _page.Add(_studioBar, gapBelow: UiLayout.RowGap);
        _page.Add(_studioHost, gapBelow: 0);
        Redraw(force: true);
    }

    /// <summary>
    /// The Studio in the page (G3): the top, the guide and the rows step
    /// aside; the header (the main button, Be right back, Stop) stays.
    /// </summary>
    public void ShowStudio(Control studio, int height)
    {
        _studio = studio;
        _studioHost.Controls.Clear();
        studio.Dock = DockStyle.Fill;
        _studioHost.Height = height;
        _studioHost.Controls.Add(studio);
        SetStudioShown(true);
    }

    /// <summary>The Studio gone again: the page back as it was.</summary>
    public void HideStudio()
    {
        _studioHost.Controls.Clear();
        _studio = null;
        SetStudioShown(false);
    }

    public bool StudioShown => _studio is not null;

    private void SetStudioShown(bool on)
    {
        SuspendLayout();
        Show(_top, !on);
        Show(_guide, !on && _guideVisible);
        Show(_notice, !on);
        Show(_noticeBar, !on);

        foreach (var r in _rows.Values)
        {
            Show(r.Card, !on && _rowsVisible);
        }

        // The lights stay with the header while the Studio is open (U4).
        if (on)
        {
            Show(_eachPartBar, false);
        }

        Show(_studioBar, on);
        Show(_studioHost, on);
        ApplyShows();
        ResumeLayout();

        // Back from the Studio: the page as the night is now (the lights while live).
        if (!on)
        {
            Redraw(force: true);
        }
    }

    private bool _guideVisible = true;

    // Bug hunt 29 #P1: the step the fix guide leads with, and its live first line (set every tick while it shows).
    private StreamPageLayout.FixStep? _lead;
    private string? _liveTitle;
    private bool _rowsVisible = true;

    /// <summary>What a fix button reads.</summary>
    internal static string FixWords(StreamChain.Fix fix) => fix switch
    {
        StreamChain.Fix.OpenObsHelp => "How?",
        StreamChain.Fix.CopyObsPasswordAgain => "Paste the password",
        StreamChain.Fix.TryPort4455 => "Use 4455",
        StreamChain.Fix.SetUpObs => "Set up OBS",
        StreamChain.Fix.StartObs => "Start OBS",
        StreamChain.Fix.GetObs => "Get OBS",
        StreamChain.Fix.FindCameras => "Find cameras",
        StreamChain.Fix.StartWebServer => "Start it",
        StreamChain.Fix.RestartCamera => "Restart camera",
        StreamChain.Fix.UseClubStreamKey => "Use the club's stream key instead",
        StreamChain.Fix.PasteLink => "Paste the link",
        StreamChain.Fix.CheckLinkAgain => "Check again",
        StreamChain.Fix.SignInToYouTube => "Sign in with YouTube",
        StreamChain.Fix.TurnOnPublishing => "Open Club Website",
        StreamChain.Fix.LowerQuality => "Lower the quality",
        StreamChain.Fix.GoLiveAgain => "Go live",
        StreamChain.Fix.TurnOnStreamSound => "Turn on Stream sound",
        StreamChain.Fix.LetObsPcIn => "Let the OBS PC in",
        StreamChain.Fix.OpenNetworkSettings => "Open network settings",
        StreamChain.Fix.CopyObsPcFirewallCommand => "Copy the command for the OBS PC",
        _ => string.Empty,
    };

    /// <summary>The chain's worst link said as a heading and words (kept for Race Control's words and the tests).</summary>
    internal static (string Title, string Words, StreamChain.Light Light, StreamChain.Fix Fix) Callout(IReadOnlyList<StreamChain.Status> chain)
    {
        var worst = StreamChain.Worst(chain);

        return worst.Light switch
        {
            StreamChain.Light.Red or StreamChain.Light.Amber => (worst.Name, worst.Words, worst.Light, worst.Fix),
            StreamChain.Light.Green when chain.All(s => s.Light is StreamChain.Light.Green or StreamChain.Light.Off)
                                         && chain.Any(s => s.Link == StreamChain.LinkId.Phones && s.Light == StreamChain.Light.Green)
                => ("Everything's working", "Drivers can watch live on their phones.", StreamChain.Light.Green, StreamChain.Fix.None),
            StreamChain.Light.Green => ("Ready", "Every link so far is working. Go live when you're ready.", StreamChain.Light.Green, StreamChain.Fix.None),
            _ => ("Race video is off", "Turn on Race video below to stream the night.", StreamChain.Light.Off, StreamChain.Fix.None),
        };
    }

    /// <summary>Go live's caption, whether it can be pressed, and its weight (the old one-main-button rule, kept for the tests).</summary>
    internal static (string Text, bool Enabled, AppTheme.ButtonKind Kind) GoLiveLook(bool live, bool fixShowing) =>
        live ? ("Live", false, AppTheme.ButtonKind.Secondary)
        : fixShowing ? ("Go live", true, AppTheme.ButtonKind.Secondary)
        : ("Go live", true, AppTheme.ButtonKind.Primary);

    // ---------------------------------------------------------------- the guide's buttons

    private void FocusStep(StreamPageLayout.Step step)
    {
        _focus = step;

        if (StreamPageLayout.RowFor(step) is { } row)
        {
            ForgetOutsideRow();
            _open = row;
            _openedByPerson = true;
        }

        Redraw(force: true);
    }

    private void MoveFocus(int by)
    {
        var steps = StreamPageLayout.AllSteps;
        var at = _focus is { } f ? steps.ToList().IndexOf(f) : 0;
        FocusStep(steps[Math.Clamp(at + by, 0, steps.Count - 1)]);
    }

    /// <summary>"Done, next step": a step marked done by hand (a club streaming without HeatCaller's sound, say).</summary>
    private void SkipStep()
    {
        if (_focus is not { } step)
        {
            return;
        }

        var done = new HashSet<StreamPageLayout.Step>(_done) { step };
        _done = done;
        StepsChanged?.Invoke(done);
        _focus = StreamPageLayout.FirstToDo(done);

        if (_focus is null)
        {
            _changing = false;
        }

        Redraw(force: true);
    }

    private StreamChain.Fix _stepFix;
    private StreamPageLayout.MainAction? _stepAction;

    /// <summary>The step's button is Test the stream (step 6, 3 Dec 2026).</summary>
    private bool _stepTest;

    /// <summary>The guide's Test the stream was pressed: MainForm runs it as the header's does.</summary>
    public event Action? TestRequested;

    /// <summary>The guide's step button: shown, words, can be pressed (the tests).</summary>
    internal (bool Shown, string Text, bool Enabled) GuideDoLook => (_shownNow.TryGetValue(_guideDo, out var on) && on, _guideDo.Text, _guideDo.Enabled);

    /// <summary>Whether the header's line and main button show (the tests).</summary>
    internal (bool Line, bool Main, bool Test) HeaderLook => (
        _shownNow.TryGetValue(_headerLine, out var line) && line,
        _shownNow.TryGetValue(_main, out var m) && m,
        _shownNow.TryGetValue(TestButton, out var t) && t);

    /// <summary>Whether a scene button under What people see shows (the tests).</summary>
    internal bool SceneShown(string scene) => _scenes.Any(b => (string)b.Tag! == scene && (!_shownNow.TryGetValue(b, out var on) || on));

    /// <summary>Presses the guide's step button (the tests).</summary>
    internal void PressGuideDo() => DoStep();

    private void DoStep()
    {
        if (_stepTest)
        {
            TestRequested?.Invoke();
        }
        else if (_stepAction is { } action)
        {
            MainRequested?.Invoke(new StreamPageLayout.MainButton(_guideDo.Text, action));
        }
        else if (_stepFix != StreamChain.Fix.None)
        {
            FixRequested?.Invoke(_stepFix);
        }
    }

    // A row opened from outside the page (Paste the link), and what was open before it.
    private StreamPageLayout.Row? _outside;
    private Func<bool>? _outsideWhile;
    private (StreamPageLayout.Row? Open, bool ByPerson) _beforeOutside;
    private DateTime? _outsideUnheldSinceUtc;

    /// <summary>How long a borrowed row waits for the keyboard to come back from another program or a box.</summary>
    internal static readonly TimeSpan BorrowedRowAwayLimit = TimeSpan.FromMinutes(5);

    /// <summary>How long a borrowed row the keyboard never went into stays open.</summary>
    internal static readonly TimeSpan BorrowedRowUnusedLimit = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Whether a row borrowed for something outside the page (Paste the
    /// link) is still kept open. Handed back when it got what it came for
    /// (the piece has its link); when the keyboard, having been in the row,
    /// is on another control of the Stream page; or when the time is up -
    /// <see cref="BorrowedRowAwayLimit"/> since the keyboard was last in it,
    /// or <see cref="BorrowedRowUnusedLimit"/> if it never was.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 26 #5, lookback): the row was kept only
    /// while the keyboard was inside it. The keyboard is also "not inside
    /// it" while another program is in front or a box is up, so going to the
    /// browser to copy the link shut the row within a second, and the paste
    /// on coming back went nowhere. The keyboard being nowhere on the page
    /// hands nothing back now; only the time limit does. And a row whose box
    /// never took the keyboard is not kept for good: it has the short limit,
    /// and is not shut merely because the keyboard is still on the button
    /// that was pressed (Paste the link is on this page too).
    /// </remarks>
    internal static bool BorrowedRowKept(bool keyboardInIt, bool keyboardElsewhereOnPage, bool gotWhatItCameFor, bool keyboardWasInIt, TimeSpan sinceKeyboardInIt)
    {
        if (gotWhatItCameFor)
        {
            return false;
        }

        if (keyboardInIt)
        {
            return true;
        }

        if (keyboardWasInIt && keyboardElsewhereOnPage)
        {
            return false;
        }

        return sinceKeyboardInIt <= (keyboardWasInIt ? BorrowedRowAwayLimit : BorrowedRowUnusedLimit);
    }

    /// <summary>
    /// One borrowed row being held: remembers whether the keyboard has been
    /// in it and when it last was, and asks <see cref="BorrowedRowKept"/>.
    /// No window in it, so the tests can drive it.
    /// </summary>
    internal sealed class BorrowedRowHold
    {
        private bool _keyboardWasInIt;
        private DateTime _lastInItUtc;

        /// <param name="tookKeyboard">Whether the box took the keyboard when the row was opened.</param>
        /// <param name="nowUtc">When the row was opened.</param>
        public BorrowedRowHold(bool tookKeyboard, DateTime nowUtc)
        {
            _keyboardWasInIt = tookKeyboard;
            _lastInItUtc = nowUtc;
        }

        /// <summary>Asked once a second by the page: false hands the row back.</summary>
        public bool StillNeeded(bool keyboardInIt, bool keyboardElsewhereOnPage, bool gotWhatItCameFor, DateTime nowUtc)
        {
            if (keyboardInIt)
            {
                _keyboardWasInIt = true;
                _lastInItUtc = nowUtc;
            }

            return BorrowedRowKept(keyboardInIt, keyboardElsewhereOnPage, gotWhatItCameFor, _keyboardWasInIt, nowUtc - _lastInItUtc);
        }
    }

    /// <summary>
    /// Whether the scene buttons under What people see can be pressed: race
    /// video on, OBS connected, and HeatCaller's scenes the ones in use -
    /// whole, or with a part missing (<paramref name="obsMissing"/> names it).
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 26 #3, lookback): "set up" came to mean
    /// whole, so one missing part (HeatCaller's sound, after Stream sound
    /// was ticked mid-stream) greyed every scene button for the rest of the
    /// stream, though the scenes were all there to switch to. Only OBS not
    /// set up at all, or HeatCaller's collection not the one in use, greys
    /// them now.
    /// </remarks>
    internal static bool SceneButtonsOn(bool videoOn, StreamChain.ObsState obs, bool obsSetUp, string? obsMissing) =>
        videoOn
        && obs is StreamChain.ObsState.Connected or StreamChain.ObsState.Streaming
        && (obsSetUp || !string.IsNullOrEmpty(obsMissing));

    /// <summary>The row opened from outside the page, if one is (the tests).</summary>
    internal StreamPageLayout.Row? RowOpenedFromOutside => _outside;

    /// <summary>
    /// Opens a row for something outside the page that needs what is in it:
    /// Paste the link needs the link boxes in the Drivers' phones row.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 26 #5): nothing outside the page could open
    /// a row, so Paste the link put the keyboard in a link box inside a
    /// closed row - a hidden box takes no keyboard, and the press did nothing
    /// at all. The row is only borrowed: a row the person opened by hand is
    /// remembered and comes back when <see cref="HoldOutsideRowWhile"/>'s
    /// answer turns false, and any row the person opens or closes meanwhile
    /// is theirs, as it always was.
    /// WHY (30 Nov 2026, bug hunt 26 #5, lookback): a row borrowed with no
    /// hold set after it stayed borrowed until a row was opened or closed by
    /// hand, and the page stopped opening the row that was wrong by itself.
    /// With no hold it is handed back after <see cref="BorrowedRowUnusedLimit"/>.
    /// </remarks>
    internal void OpenRowFromOutside(StreamPageLayout.Row row)
    {
        if (_outside is null)
        {
            _beforeOutside = (_open, _openedByPerson);
        }

        _outside = row;
        _outsideWhile = null;
        _outsideUnheldSinceUtc = null;
        _open = row;
        _openedByPerson = false;
        Redraw(force: true);
    }

    /// <summary>
    /// How long the row opened from outside is kept: until <paramref name="stillNeeded"/>
    /// says no (asked once a second). Without it the row stays for
    /// <see cref="BorrowedRowUnusedLimit"/>, or until the person opens or
    /// closes a row.
    /// </summary>
    internal void HoldOutsideRowWhile(Func<bool> stillNeeded)
    {
        if (_outside is not null)
        {
            _outsideWhile = stillNeeded;
        }
    }

    /// <summary>The borrowed row given back: what the person had open by hand is open again, else the page picks as usual.</summary>
    private void HandBackOutsideRow()
    {
        _outside = null;
        _outsideWhile = null;
        _outsideUnheldSinceUtc = null;
        var before = _beforeOutside;
        _open = before.ByPerson ? before.Open : null;
        _openedByPerson = before.ByPerson && before.Open is not null;
        _beforeOutside = default;
    }

    /// <summary>The person opened or closed a row themselves: nothing is borrowed any more.</summary>
    private void ForgetOutsideRow()
    {
        _outside = null;
        _outsideWhile = null;
        _outsideUnheldSinceUtc = null;
        _beforeOutside = default;
    }

    /// <summary>
    /// A light on the signal path was clicked (30 Nov 2026, Asher): its row
    /// opens, as if opened by hand, and comes into view. A row already open
    /// stays open - the click means "show me this", never "close it".
    /// </summary>
    internal void OpenRowForLink(StreamChain.LinkId link)
    {
        // WHY (30 Nov 2026, bug hunt 28 page-4): the lights stay under the
        // header while the Studio is open, but the rows are hidden behind it.
        // A click opened the row out of sight, so nothing seemed to happen,
        // and after Back to the stream the page was found unfolded with that
        // row open. A click now closes the Studio first, as Back to the
        // stream does (the Studio saves as it goes), so the row shows. If
        // nothing closes it, the click changes nothing.
        if (StudioShown)
        {
            StudioClosed?.Invoke();

            if (StudioShown)
            {
                return;
            }
        }

        var row = StreamPageLayout.RowForLink(link);

        if (_open != row)
        {
            ToggleRow(row);
        }

        if (_rows.TryGetValue(row, out var shown) && shown.Card.Parent is not null)
        {
            ScrollIntoView(shown.Card);
        }
    }

    /// <summary>Brings a part into view in whatever scrolls the page.</summary>
    private void ScrollIntoView(Control part)
    {
        for (var up = part.Parent; up is not null; up = up.Parent)
        {
            if (up is ScrollableControl { AutoScroll: true } scroller)
            {
                scroller.ScrollControlIntoView(part);
                return;
            }
        }
    }

    private void ToggleRow(StreamPageLayout.Row row)
    {
        ForgetOutsideRow();
        _open = _open == row ? null : row;

        // A row closed again hands the page back: the guide may open its step's row, and live folds into the lights.
        _openedByPerson = _open is not null;

        // Opening a row moves the guide to its step (plan section 10).
        if (_open is { } opened && StreamPageLayout.StepFor(opened) is { } step)
        {
            _focus = step;
        }

        Redraw(force: true);
    }

    // ---------------------------------------------------------------- drawing

    /// <summary>The page worked out again and drawn when anything changed.</summary>
    internal void Redraw(bool force = false)
    {
        _redrawing = true;

        try
        {
            RedrawNow(force);
        }
        finally
        {
            _redrawing = false;
        }
    }

    private void RedrawNow(bool force)
    {
        StreamChain.Input input;
        PageFacts facts;

        try
        {
            input = InputSource?.Invoke() ?? new StreamChain.Input { NowUtc = DateTime.UtcNow };
            facts = FactsSource?.Invoke() ?? new PageFacts();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or NullReferenceException)
        {
            // A part not built yet (start-up) or going (closing): draw nothing new.
            return;
        }

        var now = input.NowUtc == default ? DateTime.UtcNow : input.NowUtc;
        var chain = StreamChain.For(input);

        // W13: Go live's work is over; YouTube showing the stream ends the run, or its limit does.
        if (Run.Tail && Run.Current is { } tail)
        {
            // WHY (30 Nov 2026, bug hunt 28 page-1): a stream that stopped
            // (Stop in OBS, OBS failing) left the page waiting on YouTube
            // for the rest of the minute, then saying to check YouTube
            // Studio. OBS no longer sending ends the wait quietly.
            // (TailOver does nothing once the wait has ended here.)
            //
            // WHY (30 Nov 2026, bug hunt 28 lookback): but only when OBS has
            // said so. A short drop of the link to OBS also read as "not
            // sending" and ended the wait as done while OBS kept sending.
            Run.TailWatchObs(input.Obs == StreamChain.ObsState.Streaming, facts.ObsSaidStreamStopped, UtcNow());

            // Bug hunt 30 P1: YouTube ended the broadcast; Go live again shows in its place.
            if (StreamPageLayout.WaitGivesWayToGoLiveAgain(input.YouTubeEndedUtc))
            {
                Run.TailDropped(UtcNow());
            }
            else if (input.BroadcastState == "live")
            {
                Run.TailOver(shown: true, UtcNow());
            }
            else if (UtcNow() - tail.StartUtc >= StreamRun.YouTubeShowsLimit)
            {
                Run.TailOver(shown: false, UtcNow(), input.TierTwoWords);
            }
        }
        Shown = chain;
        // Rule 2 (one status, said once): race video and the server come from the chain's input, never a second source.
        var rows = StreamPageLayout.Rows(chain, facts.Graphics with { VideoOn = input.VideoOn, ServerRunning = input.WebServerRunning });
        RowsShown = rows;
        var live = input.VideoOn && (input.OpenPieceSinceUtc is not null || input.Obs == StreamChain.ObsState.Streaming);
        // Bug hunt 30 P4: not Test the stream's own stream (StreamPageLayout.CountsTowardsTheNight).
        Problems.Update(rows, now, StreamPageLayout.CountsTowardsTheNight(live, Run.Kind, Run.Working, Run.EndedUtc, UtcNow()));
        var startingUp = now - _startedUtc < TimeSpan.FromMinutes(1);
        var steps = StreamPageLayout.FixSteps(rows, row => StreamPageLayout.ShouldOpen(Problems.BadSince(row), now, startingUp), StreamPageLayout.ObsItselfWrong(input));

        // The steps done: saved, plus green now (an existing club starts from what works).
        var guideFacts = new StreamPageLayout.GuideFacts
        {
            VideoOn = input.VideoOn,
            YouTubeChosen = facts.YouTubeChosen,
            ServerRunning = input.WebServerRunning,
            ObsPcKeptOut = StreamChain.ReachProblem(input),
            Camera = rows[0].Light,
            Sound = rows.Single(r => r.Row == StreamPageLayout.Row.Sound).Light,
            Tested = facts.Tested,
        };
        var done = StreamPageLayout.Done(facts.SavedSteps, guideFacts);

        if (!done.SetEquals(_done))
        {
            var grew = done.Except(_done).Any();
            _done = done;

            if (grew && done.Except(facts.SavedSteps.Select(s => Enum.TryParse<StreamPageLayout.Step>(s, out var x) ? x : (StreamPageLayout.Step?)null).OfType<StreamPageLayout.Step>()).Any())
            {
                StepsChanged?.Invoke(done);
            }
        }

        // WHY (29 Nov 2026, bug hunt 25 #18): Change the setup kept the fix
        // guide and the Stream ended line away for the rest of the run.
        // Going live, the stream ending, or a problem while live ends it.
        _changing = StreamPageLayout.StillChanging(_changing, live, _wasLive, steps.Count);
        var wasLive = _wasLive;
        _wasLive = live;
        var setUp = StreamPageLayout.SetUp(done) && !_changing;

        if (!setUp && _focus is null)
        {
            _focus = StreamPageLayout.FirstToDo(done) ?? StreamPageLayout.AllSteps[0];
        }

        // "Fixed" for ten seconds after the last problem clears (F4).
        // WHY (30 Nov 2026, bug hunt 26 #34): any drop to no problems set
        // this, so turning race video off, or the stream stopping, said
        // "Fixed: everything's working again. Go live when you're ready."
        // Only a real fix does now, and a "Fixed" already up comes down when
        // race video goes off or the stream starts or stops under it.
        if (StreamPageLayout.JustFixed(_lastFixCount, steps.Count, input.VideoOn, wasLive, live))
        {
            _fixedUntilUtc = now.AddSeconds(10);
        }
        else if (!StreamPageLayout.FixedStillTrue(input.VideoOn, wasLive, live))
        {
            _fixedUntilUtc = null;
        }

        _lastFixCount = steps.Count;
        var fixedShowing = _fixedUntilUtc is { } until && now < until;

        // Bug hunt 26 #8: a frozen picture is what viewers see only while racing.
        // WHY (30 Nov 2026, bug hunt 26, merged with the camera watch): this
        // passed the picture alone, so a camera that isn't plugged in, or
        // one OBS gives no picture of, was a red light that "viewers don't
        // see". It is given the same facts the Camera and OBS light reads.
        var picture = input.Picture;
        var viewersSeeIt = StreamPageLayout.ViewersSeeIt(steps, picture, input.Racing, input.CameraUnplugged, input.CameraShotsFailing);
        var main = StreamPageLayout.MainButtonFor(input.VideoOn, live, facts.BeRightBackOn, steps, viewersSeeIt);
        _mainShown = main;
        HoldMain();

        // WHY (30 Nov 2026, bug hunt 26 #5): a row opened from outside
        // (Paste the link) is handed back once what opened it is done with
        // it (BorrowedRowKept has the rule).
        // WHY (30 Nov 2026, bug hunt 26 #5, lookback): with no hold set the
        // row was never handed back; it has the short limit now.
        if (_outside is not null && _outsideWhile is { } stillNeeded)
        {
            if (!stillNeeded())
            {
                HandBackOutsideRow();
            }
        }
        else if (_outside is not null)
        {
            _outsideUnheldSinceUtc ??= now;

            if (now - _outsideUnheldSinceUtc.Value > BorrowedRowUnusedLimit)
            {
                HandBackOutsideRow();
            }
        }

        // The row that's open: the person's pick, else one opened from outside, else the guide's step, else the first problem.
        if (!_openedByPerson && _outside is null)
        {
            _open = !setUp && _focus is { } f && StreamPageLayout.RowFor(f) is { } stepRow ? stepRow
                : steps.Count > 0 ? steps[0].Row
                : null;
        }

        // WHY (29 Nov 2026, Asher's screen recording: the page flickered once
        // a second while live, the scroll bar flashing at its edge): the live
        // clock's seconds were part of this key, so the whole page was drawn
        // again every second. The clock is the top line's alone now.
        var liveFor = live && input.OpenPieceSinceUtc is { } since ? now - since : TimeSpan.Zero;
        SetText(_headerLine, StreamPageLayout.HeaderLine(input.VideoOn, live, liveFor, facts.Watching ?? input.Viewers, facts.UploadMbps, facts.Quality));

        // Only the fix guide's live line ("went black 20 seconds ago") counts the seconds itself.
        // WHY (1 Dec 2026, bug hunt 29 #P1): it led with steps[0] - the first
        // wrong row in page order - not the problem viewers see, and its
        // count of seconds was in the key below, so the whole page was drawn
        // again every second for as long as it showed (still each second at
        // "12 min ago"). It leads with the viewers' problem now
        // (StreamPageLayout.LeadStep), and its words are set on every tick
        // like the header line: only which step leads is in the key.
        _lead = StreamPageLayout.LeadStep(steps, live && viewersSeeIt, StreamPageLayout.PictureCounts(picture, input.Racing, input.CameraUnplugged, input.CameraShotsFailing));
        _liveTitle = setUp && live && viewersSeeIt && _lead is { } lead
            ? StreamPageLayout.LiveProblemWords(StreamPageLayout.PictureViewersSee(picture, input.Racing, input.CameraUnplugged), now - (Problems.BadSince(lead.Row) ?? now), StreamChain.SteadyWords(lead.Words))
            : null;
        // A row's own words can count too ("checked 20 s ago"): they're the
        // row's alone, set every tick; only lights, fixes and the guide's state
        // draw the page again.
        foreach (var r in rows)
        {
            _rows[r.Row].Show(r, open: _open == r.Row);
        }

        // WHY (30 Nov 2026, bug hunt 26 #31): a problem's words went into
        // this key whole, and an amber Drivers' phones light carries
        // "checked N s ago" - so the whole page was drawn again every second
        // for as long as it stayed amber. The part that counts is left out
        // (StreamChain.SteadyWords); the row's own line, set above, has it.
        var scenesOn = SceneButtonsOn(input.VideoOn, input.Obs, input.ObsSetUp, input.ObsMissing);
        var key = string.Join("|", rows.Select(r => $"{r.Light}:{r.Fix}"))
                  + "|" + string.Join(",", steps.Select(s => StreamChain.SteadyWords(s.Words)))
                  + $"|{main}|{live}|{setUp}|{_focus}|{_open}|{fixedShowing}|{_guideHidden}|{string.Join(",", steps.Select(s => s.Row))}"
                  + $"|{viewersSeeIt}"
                  // Lookback, #3: the scene buttons are set only on a full draw, so what turns them on or off is part of the key.
                  + $"|{scenesOn}"
                  // Bug hunt 26 #12, lookback: Stop is shown only on a full draw, and with race video off nothing else here changes.
                  + $"|{input.YesterdaysStillLive}"
                  + $"|{facts.OnAirScene}|{facts.EndedWords}|{facts.BeRightBackOn}|{_lead?.Row}|{_liveTitle is not null}"
                  + $"|{string.Join(",", done)}|{Problems.FlakyWords(steps.FirstOrDefault()?.Row ?? StreamPageLayout.Row.Upload, now)}"
                  + $"|{Run.Working}|{Run.Tail}|{Run.Kind}"
                  // Bug hunt 32 P5: the line of lights is drawn only here, and HeatCaller's own light can change under an unchanged Drivers' phones row.
                  + "|" + StreamPageLayout.LightsKey(chain);

        if (key == _drawn && !force)
        {
            if (_liveTitle is { } title)
            {
                SetText(_guideTitle, title);
            }

            return;
        }

        _drawn = key;
        FullDraws++;
        SuspendLayout();
        _headerLine.ForeColor = live ? AppTheme.Danger : AppTheme.TextDark;

        // The one main button, and the night's other buttons beside it.
        _main.Text = main.Text;
        AppTheme.StyleButton(_main, main.Action == StreamPageLayout.MainAction.Stop ? AppTheme.ButtonKind.Danger : AppTheme.ButtonKind.Primary);

        // While the work goes on, the button that fills stands in its place
        // (option C), to the end of the run (StreamPageLayout.GoingShown):
        // live, Stop and Be right back show beside it.
        var going = StreamPageLayout.GoingShown(Run.Working, Run.Tail);
        // During setup the guide has the step's button and words (StreamPageLayout.HeaderStepsAside).
        var aside = StreamPageLayout.HeaderStepsAside(!setUp, live);
        Show(_headerLine, !aside);
        Show(_main, !going && !aside);
        Show(_going, going);

        // D1: only for Go live and Fix all, which run step after step - and
        // only while there is work to stop (not in the wait on YouTube).
        Show(_stopTrying, Run.Working && Run.Kind is StreamPageLayout.LongRun.GoLive or StreamPageLayout.LongRun.FixAll);
        // Bug hunt 29 #P7: not beside a main button that is Go live itself (StreamPageLayout.SmallGoLiveShown).
        Show(GoLiveButton, StreamPageLayout.GoLiveShownBeside(input.VideoOn, live, main, aside));
        Show(TestButton, input.VideoOn && !live);
        Show(BeRightBackButton, live && (main.Action != StreamPageLayout.MainAction.BeRightBack || going));
        // Bug hunt 26 #12, lookback: and while yesterday's broadcast is still on YouTube, live or not (StopShown).
        Show(StopButton, StreamPageLayout.StopShown(live, input.YesterdaysStillLive, main.Action, going));

        SetText(_onAirScene, facts.OnAirScene.Length > 0
            ? (live ? "On air now: " : "OBS is showing: ") + facts.OnAirScene + (facts.OnAirScene == ObsSetupPlan.StartingSoon ? " (until the first heat is staged)" : string.Empty)
            : input.VideoOn ? "OBS isn't connected yet." : "Race video is off.");

        foreach (var b in _scenes)
        {
            // Bug hunt 26 #3, lookback: a missing part does not grey them (SceneButtonsOn).
            b.Enabled = scenesOn;
            // The scene on air is ticked, not a second main button (rule 4).
            var name = (string)b.Tag!;
            SetText(b, (name == facts.OnAirScene ? "✓ " : string.Empty) + name);
            Show(b, StreamPageLayout.SceneButtonShown(name, aside));
        }

        DrawGuide(input.VideoOn, live, setUp, done, steps, rows, fixedShowing, facts, now, picture, viewersSeeIt, input.Racing, input.CameraUnplugged);
        // The temporary Start the setup again: on the guide whenever it isn't live.
        Show(_guideStartAgain, !live);
        Show(_guideButtons, new Control[] { _guideBack, _guideDo, _guideSkip, _guidePaste, _guideChange, _guideStartAgain }.Any(c => _next.TryGetValue(c, out var on) && on));

        // While live, the rows fold into the line of lights, unless one is wrong (it opens with its fix).
        _rowsVisible = !live || steps.Count > 0 || _openedByPerson || _rowsAsked;
        _lights.Show(chain);

        foreach (var r in rows)
        {
            var row = _rows[r.Row];
            Show(row.Card, !StudioShown && (_rowsVisible || _open == r.Row));
        }

        Show(_lights, true);
        Show(_eachPartBar, !StudioShown && live && steps.Count == 0);
        Show(_eachPart, !StudioShown && live && steps.Count == 0);
        // Bug hunt 27 L9: the words come from the same test the press uses. The button only shows live with nothing wrong, where that is _rowsVisible.
        SetText(_eachPart, EachPartHides ? "Hide each part" : "Show each part");
        Show(_notice, !StudioShown && input.VideoOn && !live);
        Show(_noticeBar, !StudioShown && input.VideoOn && !live);
        Show(_guide, !StudioShown && _guideVisible);
        Show(_top, !StudioShown);
        Show(_headerButtons, HeaderButtonsShown(new Control[] { _main, _going, _stopTrying, GoLiveButton, TestButton, BeRightBackButton, StopButton }
            .Select(c => _next.TryGetValue(c, out var on) ? on : _shownNow.TryGetValue(c, out var was) && was)));
        ApplyShows();
        ResumeLayout();
    }

    /// <summary>
    /// What each part is to show after this drawing, the last word winning.
    /// WHY (29 Nov 2026, Asher's recording): the guide hid parts and showed
    /// them again in the same drawing, every second, and each flip made the
    /// cards measure themselves again - the page's height wobbled and its
    /// scroll bar flashed. Now each part's showing is worked out first and
    /// set once, only when it changes. (And a control's Visible reads false
    /// inside a hidden parent, so it's never read back to decide.)
    /// </summary>
    private readonly Dictionary<Control, bool> _next = new();

    /// <summary>What each part was last set to.</summary>
    private readonly Dictionary<Control, bool> _shownNow = new();

    private void Show(Control c, bool on) => _next[c] = on;

    /// <summary>The header's row shows only when one of its buttons does (the tests).</summary>
    internal static bool HeaderButtonsShown(IEnumerable<bool> buttonsShown) => buttonsShown.Any(on => on);

    /// <summary>Whether the header's row of buttons shows (the tests).</summary>
    internal bool HeaderButtonsLook => _shownNow.TryGetValue(_headerButtons, out var on) && on;

    private void ApplyShows()
    {
        foreach (var (c, on) in _next)
        {
            if (!_shownNow.TryGetValue(c, out var was) || was != on)
            {
                c.Visible = on;
                _shownNow[c] = on;
            }
        }

        _next.Clear();
    }

    /// <summary>Text set only when it changes (a label that's given its own text again still measures itself).</summary>
    internal static void SetText(Control c, string text)
    {
        if (c.Text != text)
        {
            c.Text = text;
        }
    }

    /// <summary>How many times the whole page has been drawn (the tests: a steady live night draws once).</summary>
    internal int FullDraws { get; private set; }

    /// <summary>Whether the line of lights is showing, and whether the rows are folded into it (the tests).</summary>
    internal (bool Lights, bool RowsFolded) LightsLook => (_shownNow.TryGetValue(_lights, out var on) && on, !_rowsVisible);

    /// <summary>What decided the last drawing (the tests say what changed).</summary>
    internal string DrawnKey => _drawn;

    private void DrawGuide(bool videoOn, bool live, bool setUp, IReadOnlySet<StreamPageLayout.Step> done, IReadOnlyList<StreamPageLayout.FixStep> steps,
        IReadOnlyList<StreamPageLayout.RowLook> rows, bool fixedShowing, PageFacts facts, DateTime now, StreamChain.Picture picture, bool viewersSeeIt, bool racing, bool cameraUnplugged)
    {
        _guideVisible = true;
        _stepAction = null;
        _stepTest = false;
        _stepFix = StreamChain.Fix.None;
        var fixMode = setUp && steps.Count > 0;
        var setUpMode = !setUp;

        Show(_guideBar, setUpMode);
        Show(_guideSteps, setUpMode);
        Show(_guideBack, setUpMode);
        Show(_guideSkip, setUpMode && _focus is { } fs && !done.Contains(fs) && fs != StreamPageLayout.Step.TurnOn);
        Show(_guideChange, (!setUpMode && !fixMode) || _changing);
        SetText(_guideChange, StreamPageLayout.ChangeButtonWords(_changing));
        Show(_fixList, fixMode);
        Show(_stillFine, fixMode);
        Show(_flaky, false);
        Show(_guidePaste, false);
        Show(_guideDo, false);
        var doText = string.Empty;
        Show(_guideNow, true);
        _guideTitle.ForeColor = AppTheme.TextDark;

        if (setUpMode)
        {
            var step = _focus ?? StreamPageLayout.AllSteps[0];
            SetText(_guideTitle, "Set up streaming");
            SetText(_guideSub, StreamPageLayout.Progress(done) + (_changing ? " · changing the setup" : string.Empty));
            _guideBar.Fraction = StreamPageLayout.AllSteps.Count(done.Contains) / (double)StreamPageLayout.AllSteps.Count;

            for (var i = 0; i < _stepButtons.Length; i++)
            {
                var s = StreamPageLayout.AllSteps[i];
                _stepButtons[i].Text = (done.Contains(s) ? "✓ " : $"{i + 1} ") + StreamPageLayout.StepName(s);
                AppTheme.StyleButton(_stepButtons[i], s == step ? AppTheme.ButtonKind.Primary : AppTheme.ButtonKind.Secondary);
            }

            // Phase 3 (3 Dec 2026): a stop is said where the director is looking (StreamPageLayout.GuideNowWords).
            var nowWords = StreamPageLayout.GuideNowWords(done.Contains(step), StreamPageLayout.StepWords(step), Run.Outcome, Run.Current?.Words, Run.EndedUtc, UtcNow());

            // The step's own button: what it needs, from its row's fix or the step itself.
            var rowLook = StreamPageLayout.RowFor(step) is { } r ? rows.Single(x => x.Row == r) : null;

            if (step == StreamPageLayout.Step.TurnOn && !videoOn)
            {
                _stepAction = StreamPageLayout.MainAction.TurnOn;
                doText = "Turn it on";
            }
            else if (step == StreamPageLayout.Step.YouTube && !done.Contains(step))
            {
                _stepFix = StreamChain.Fix.SignInToYouTube;
                doText = FixWords(_stepFix);
                Show(_guidePaste, true);
            }
            else if (rowLook is { Fix: not StreamChain.Fix.None } && rowLook.Light is StreamChain.Light.Red or StreamChain.Light.Amber)
            {
                _stepFix = rowLook.Fix;
                doText = FixWords(rowLook.Fix);
            }

            // WHY (3 Dec 2026, Asher: "doubling up is confusing"): Test the
            // stream was a header button the step pointed up to ("Press Test
            // the stream above"). It is the step's own button now, and the
            // header's steps aside while it shows.
            var headerAside = StreamPageLayout.HeaderStepsAside(setUpMode, live);

            if (step == StreamPageLayout.Step.Test && !done.Contains(step) && videoOn && !live && doText.Length == 0)
            {
                _stepTest = true;
                doText = TestButton.Text;
                Show(TestButton, !headerAside);
            }

            // Not twice: during setup the guide has the step's button (the header's steps aside); otherwise the header's is the one.
            Show(_guideDo, StreamPageLayout.GuideDoShown(doText, _stepAction is not null || _stepFix != StreamChain.Fix.None || _stepTest, headerAside, _mainShown.Text));
            _guideDo.Enabled = !_stepTest || TestButton.Enabled;
            SetText(_guideDo, doText);
            Show(_guideBack, step != StreamPageLayout.AllSteps[0]);

            SetText(_guideNow, nowWords);

            return;
        }

        if (fixMode)
        {
            // Bug hunt 29 #P1: the step viewers see, not the first in page order (StreamPageLayout.LeadStep).
            var lead = _lead ?? steps[0];
            // Bug hunt 26 #8: "went black" and "froze" are said only while the
            // picture is what counted (racing); an Upload problem between
            // races is said in its own words.
            // WHY (30 Nov 2026, bug hunt 26, merged with the camera watch):
            // this named the picture only while racing, though a black
            // picture now counts whenever live; and with the cord pulled an
            // old picture could still read frozen, so the line said "froze"
            // under a light saying the camera isn't plugged in. The one rule
            // (StreamPageLayout.PictureViewersSee): black at any time,
            // frozen only while racing, neither with the camera unplugged.
            var pictureSeen = StreamPageLayout.PictureViewersSee(picture, racing, cameraUnplugged);
            SetText(_guideTitle, live && viewersSeeIt
                ? _liveTitle ?? StreamPageLayout.LiveProblemWords(pictureSeen, now - (Problems.BadSince(lead.Row) ?? now), StreamChain.SteadyWords(lead.Words))
                : StreamPageLayout.FixTitle(steps.Count, live));
            _guideTitle.ForeColor = steps.Any(s => rows.Single(x => x.Row == s.Row).Light == StreamChain.Light.Red) ? AppTheme.Danger : AppTheme.Warning;
            // Bug hunt 29 #P2: "does them in order" only under Fix both / Fix all, never under Stop or Be right back.
            var fixGuideSub = StreamPageLayout.FixGuideSub(live && viewersSeeIt && !facts.BeRightBackOn, _mainShown);
            SetText(_guideSub, fixGuideSub);

            // Bug hunt 31 P3: after the stream, Stream ended and the night's list stay on top, the steps under them.
            // Bug hunt 31 lookback PL1: with the fix guide's own line (what Fix all does) kept under them.
            if (facts.EndedWords.Length > 0 && !live)
            {
                SetText(_guideTitle, "Stream ended");
                _guideTitle.ForeColor = AppTheme.TextDark;
                SetText(_guideSub, StreamPageLayout.EndedGuideSub(facts.EndedWords, Problems.NightWords(), steps.Count, fixGuideSub));
            }

            for (var i = 0; i < 6; i++)
            {
                var shown = i < steps.Count;
                Show(_fixNumbers[i], shown);
                Show(_fixWords[i], shown);
                var buttonShows = shown && steps[i].Fix != StreamChain.Fix.None && steps[i].WaitsFor is null;
                Show(_fixButtons[i], buttonShows);
                Show(_fixBars[i], buttonShows);

                if (!shown)
                {
                    continue;
                }

                var s = steps[i];
                SetText(_fixNumbers[i], (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                // Bug hunt 26 #31: without "checked N s ago", which this list (drawn only when something changes) would leave standing at an old count.
                SetText(_fixWords[i], StreamPageLayout.RowName(s.Row) + ": " + StreamChain.SteadyWords(s.Words)
                                    + (s.WaitsFor is { } w ? $" (checked once {StreamPageLayout.RowName(w)} is fixed)" : s.ByItself ? " HeatCaller can do this itself." : string.Empty));
                _fixShown[i] = s.Fix;
                SetText(_fixButtons[i], FixWords(s.Fix));
            }

            var fine = StreamPageLayout.StillFine(rows);
            SetText(_stillFine, fine);
            Show(_stillFine, fine.Length > 0);
            var flaky = steps.Select(s => Problems.FlakyWords(s.Row, now)).FirstOrDefault(w => w is not null);
            SetText(_flaky, flaky ?? string.Empty);
            Show(_flaky, flaky is not null);
            Show(_guideNow, false);
            return;
        }

        if (facts.EndedWords.Length > 0 && !live)
        {
            SetText(_guideTitle, "Stream ended");
            SetText(_guideSub, facts.EndedWords);
            SetText(_guideNow, StreamPageLayout.NightLine(Problems.NightWords()));
            return;
        }

        if (fixedShowing)
        {
            SetText(_guideTitle, "Fixed: everything's working again.");
            _guideTitle.ForeColor = AppTheme.Success;
            // Bug hunt 32 P1: not "Racing is on air again." under Be right back (StreamPageLayout.FixedSub).
            SetText(_guideSub, StreamPageLayout.FixedSub(live, facts.BeRightBackOn));
            Show(_guideNow, false);
            return;
        }

        // Folded: one line.
        SetText(_guideTitle, "Set up · all six done");
        SetText(_guideSub, videoOn ? (live ? "Everything's working." : "Go live when you're ready.") : "Race video is off.");
        Show(_guideNow, false);
        _guideVisible = !_guideHidden;
    }

    /// <summary>The set-up is finished: Close the setup, on the guide while Change the setup has it open.</summary>
    public void SetUpFinished()
    {
        _changing = false;
        Redraw(force: true);
    }

    /// <summary>The setup was forgotten (Start the setup again): the guide opens at its first step.</summary>
    public void SetUpForgotten()
    {
        _changing = false;
        _guideHidden = false;
        _done = new HashSet<StreamPageLayout.Step>();
        _focus = StreamPageLayout.AllSteps[0];
        Redraw(force: true);
    }
}

/// <summary>
/// The page's top: What people see, the Graphics panel beside it, and the
/// camera. Three across when they fit; on a narrower screen (1366 px, or a
/// large text size) the camera goes under What people see; narrower still,
/// one under another (plan section 10's look-back).
/// </summary>
internal sealed class TopRow : Panel
{
    private Control? _onAir;
    private Control? _graphics;
    private Control? _camera;

    public TopRow()
    {
        Margin = Padding.Empty;
        Padding = Padding.Empty;
        Tag = AppTheme.KeepBackColor;
        BackColor = AppTheme.Background;
    }

    public void Set(Control onAir, Control graphics, Control camera)
    {
        _onAir = onAir;
        _graphics = graphics;
        _camera = camera;
        Controls.AddRange([onAir, graphics, camera]);
    }

    private static int Gap => UiLayout.AtTextSize(12);

    private static int LeastGraphics => UiLayout.AtTextSize(300);

    /// <summary>Where each goes at a width, and the height it all takes.</summary>
    private (Rectangle OnAir, Rectangle Graphics, Rectangle Camera, int Height) Plan(int width)
    {
        if (_onAir is null || _graphics is null || _camera is null)
        {
            return (Rectangle.Empty, Rectangle.Empty, Rectangle.Empty, 0);
        }

        int H(Control c, int w) => c.GetPreferredSize(new Size(w, 0)).Height;
        var a = Math.Min(width, _onAir.GetPreferredSize(Size.Empty).Width);
        var c = Math.Min(width, _camera.GetPreferredSize(Size.Empty).Width);

        if (a + Gap + LeastGraphics + Gap + c <= width)
        {
            var g = width - a - c - 2 * Gap;
            var h = Math.Max(H(_onAir, a), Math.Max(H(_graphics, g), H(_camera, c)));
            return (new Rectangle(0, 0, a, h), new Rectangle(a + Gap, 0, g, h), new Rectangle(width - c, 0, c, h), h);
        }

        if (a + Gap + LeastGraphics <= width)
        {
            var g = width - a - Gap;
            var h1 = Math.Max(H(_onAir, a), H(_graphics, g));
            var hc = H(_camera, c);
            return (new Rectangle(0, 0, a, h1), new Rectangle(a + Gap, 0, g, h1), new Rectangle(0, h1 + Gap, c, hc), h1 + Gap + hc);
        }

        var ha = H(_onAir, width);
        var hg = H(_graphics, width);
        var hcam = H(_camera, width);
        return (new Rectangle(0, 0, width, ha), new Rectangle(0, ha + Gap, width, hg), new Rectangle(0, ha + hg + 2 * Gap, width, hcam), ha + hg + hcam + 2 * Gap);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var width = proposedSize.Width > 0 ? proposedSize.Width : Math.Max(Width, 1);
        return new Size(width, Plan(width).Height);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);

        if (_onAir is null || _graphics is null || _camera is null)
        {
            return;
        }

        var p = Plan(Width);
        _onAir.Bounds = p.OnAir;
        _graphics.Bounds = p.Graphics;
        _camera.Bounds = p.Camera;

        if (Height != p.Height)
        {
            Height = p.Height;
        }
    }
}

/// <summary>A thin bar for the guide's progress.</summary>
internal sealed class ProgressStrip : Control
{
    private double _fraction;

    public ProgressStrip()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = UiLayout.AtTextSize(6);
        Margin = Padding.Empty;
        Tag = AppTheme.KeepBackColor;
        AccessibleRole = AccessibleRole.ProgressBar;
    }

    public double Fraction
    {
        get => _fraction;
        set
        {
            _fraction = Math.Clamp(value, 0, 1);
            AccessibleName = $"{_fraction:P0} set up";
            Invalidate();
        }
    }

    public override Size GetPreferredSize(Size proposedSize) => new(Math.Max(10, proposedSize.Width), UiLayout.AtTextSize(6));

    protected override void OnPaint(PaintEventArgs e)
    {
        using var back = new SolidBrush(AppTheme.SecondaryButton);
        e.Graphics.FillRectangle(back, ClientRectangle);
        using var fill = new SolidBrush(AppTheme.Primary);
        e.Graphics.FillRectangle(fill, 0, 0, (int)(Width * _fraction), Height);
    }
}

/// <summary>
/// One row of the Stream page (plan option C): its light, its name, its one
/// line, its fix, and a button that opens it to its settings.
/// </summary>
internal sealed class StreamRow
{
    /// <summary>The row's card on the page.</summary>
    public Section Card { get; } = new();

    private readonly TableLayoutPanel _head = new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        ColumnCount = 5,
        RowCount = 1,
        Margin = Padding.Empty,
        Tag = AppTheme.KeepBackColor,
    };
    private readonly Label _dot = new() { Text = "●", AutoSize = true, Margin = new Padding(0, 6, 8, 4), UseMnemonic = false };
    private readonly Label _name = new() { AutoSize = true, Margin = new Padding(0, 6, 12, 4), UseMnemonic = false };
    private readonly Label _words = new() { AutoSize = true, Margin = new Padding(0, 6, 8, 4), UseMnemonic = false };
    private readonly Button _fix = new() { AutoSize = true, Visible = false, Margin = new Padding(0, 0, 6, 2) };
    private readonly Button _openIt = new() { AutoSize = true, Margin = new Padding(0, 0, 0, 2) };
    private Control? _body;
    private readonly ButtonBar _fixBar;
    private StreamChain.Fix _fixShown;

    public StreamPageLayout.Row Row { get; }

    public event Action? Toggled;

    public event Action<StreamChain.Fix>? FixPressed;

    public StreamRow(StreamPageLayout.Row row, TextSize textSize)
    {
        Row = row;
        _head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        _head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        textSize.Wear(_name, () => AppTheme.BoldFont);
        textSize.Wear(_words, () => AppTheme.BodyFont);
        textSize.Wear(_dot, () => AppTheme.HeadingFont);
        _dot.Margin = new Padding(0, 0, 8, 0);
        _name.Text = StreamPageLayout.RowName(row);
        _words.MaximumSize = new Size(UiLayout.AtTextSize(520), 0);
        // Rule 4 (look-back 1): the page's one main button is the header's; a row's fix is a second one.
        AppTheme.StyleButton(_fix, AppTheme.ButtonKind.Secondary);
        AppTheme.StyleButton(_openIt, AppTheme.ButtonKind.Secondary);
        _openIt.Text = "Open";
        _openIt.AccessibleName = $"Open {StreamPageLayout.RowName(row)}";
        _openIt.Click += (_, _) => Toggled?.Invoke();
        _fix.Click += (_, _) => FixPressed?.Invoke(_fixShown);
        _name.Click += (_, _) => Toggled?.Invoke();
        _words.Click += (_, _) => Toggled?.Invoke();
        _head.Controls.Add(_dot, 0, 0);
        _head.Controls.Add(_name, 1, 0);
        _head.Controls.Add(_words, 2, 0);
        // Each in a ButtonBar, which measures its button again when the text size changes (LayoutTests).
        _fixBar = new ButtonBar(tight: true).With(_fix);
        _head.Controls.Add(_fixBar, 3, 0);
        _head.Controls.Add(new ButtonBar(tight: true).With(_openIt), 4, 0);
        Card.Add(_head, gapBelow: 0);
    }

    /// <summary>The row's settings, under its line; shown while it's open.</summary>
    public void HostBody(Control body)
    {
        _body = body;
        body.Visible = false;
        body.Margin = new Padding(UiLayout.AtTextSize(20), UiLayout.RowGap, 0, 0);
        Card.Add(body, gapBelow: 0);
    }

    /// <summary>D4: HeatCaller is working on this row by itself (the camera restart); null when it isn't.</summary>
    public string? WorkingWords { get; set; }

    public void Show(StreamPageLayout.RowLook look, bool open)
    {
        var working = WorkingWords is not null;
        _dot.ForeColor = working ? StreamWaitColours.For(StreamWaitLook.Turn.Working) : look.Light switch
        {
            StreamChain.Light.Green => AppTheme.Success,
            StreamChain.Light.Amber => AppTheme.Warning,
            StreamChain.Light.Red => AppTheme.Danger,
            _ => AppTheme.TextMuted,
        };
        _dot.AccessibleName = working ? "HeatCaller is working on it" : look.Light switch
        {
            StreamChain.Light.Green => "working",
            StreamChain.Light.Amber => "needs you",
            StreamChain.Light.Red => "not working",
            _ => "off",
        };
        StreamPageControl.SetText(_words, WorkingWords ?? look.Words);
        _fixShown = look.Fix;
        StreamPageControl.SetText(_fix, StreamPageControl.FixWords(look.Fix));

        // While HeatCaller restarts the camera itself, its own button for the same thing is put away.
        var fixShows = !working && look.Fix != StreamChain.Fix.None && look.Light is StreamChain.Light.Red or StreamChain.Light.Amber;
        _fix.Visible = fixShows;
        _fixBar.Visible = fixShows;

        // L18: the row said in words for a screen reader.
        Card.AccessibleName = $"{look.Name}, {_dot.AccessibleName}: {WorkingWords ?? look.Words}";
        StreamPageControl.SetText(_openIt, open ? "Close" : "Open");
        _openIt.Visible = _body is not null;

        if (_body is not null)
        {
            _body.Visible = open;
        }
    }
}
