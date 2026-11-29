namespace HeatCaller;

/// <summary>
/// Standalone race control window: staging/countdown/flags, the race clock,
/// and the live leaderboard. Operates entirely on a shared RaceControlSession
/// instance owned by MainForm, so it works identically no matter which
/// connection is feeding it lap events (currently only the direct EasyLap
/// decoder actually drives RaceControlSession - Next Level Timing runs its
/// own physical race control and this app stays read-only for that path -
/// but this window itself has no idea which one it is, by design).
///
/// Completed races are saved to the same SessionHistoryStore used
/// elsewhere in the app, tagged as Race sessions.
/// </summary>
public sealed partial class RaceControlControl : UserControl
{
    private readonly RaceTiming _race;
    private readonly AnnouncementService _announcer;
    private readonly ProfileStore _profiles;
    private readonly RaceClassStore _raceClasses;
    private readonly TrackLayoutStore _trackLayouts;
    private readonly SessionHistoryStore _sessionHistory;
    private readonly AppSettings _settings;
    private readonly DayScheduleStore? _daySchedule;
    private readonly SponsorStore? _sponsors;
    private readonly UndoService _undo;
    private readonly RoundDefinitionStore? _rounds;

    /// <summary>Supplies whichever race-program round is currently picked in the Round: box on the Race Control page (owned by MainForm), so a finished race can be tied back to its heat.</summary>
    private readonly Func<RoundDefinition?>? _activeRound;
    private readonly CommentaryService? _commentary;
    private readonly KpiTracker _kpiTracker = new();

    /// <summary>
    /// Completed once the flag lines (the Technical Lead interview, the
    /// throw into the stop set and the recap) have been asked of the model,
    /// so the next race's write-aheads queue behind them, not ahead.
    ///
    /// WHY (20 Oct 2026): a filing starts the write-aheads (WriteTheNextIntroAhead)
    /// a moment BEFORE SpeakRaceSummary asks for the flag lines, and the
    /// built-in model answers one request at a time - so the interview and
    /// the throw, wanted in seconds, waited behind three write-aheads and
    /// were skipped as not ready. Reset by each new filing, released by
    /// SpeakRaceSummary; starts completed so nothing waits before the first.
    /// </summary>
    private TaskCompletionSource _flagLinesAsked = CompletedGate();

    /// <summary>A gate already open - see _flagLinesAsked.</summary>
    private static TaskCompletionSource CompletedGate()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        gate.SetResult();
        return gate;
    }

    /// <summary>
    /// Waits, from a write-ahead's background job, for <paramref name="gate"/>
    /// (see _flagLinesAsked) - at most 45 seconds, so a filing that never
    /// reaches SpeakRaceSummary (a restored or unfiled race) cannot hold a
    /// write-ahead back for good.
    /// </summary>
    private static async Task WaitForFlagLinesAsync(Task gate)
    {
        try
        {
            await gate.WaitAsync(TimeSpan.FromSeconds(45));
        }
        catch (TimeoutException)
        {
            // Asked anyway - the gate is only about order.
        }
    }

    /// <summary>
    /// Opens <paramref name="gate"/> once every one of <paramref name="asked"/>
    /// has finished, however it finished - see _flagLinesAsked.
    /// </summary>
    private static async Task OpenWhenAskedAsync(TaskCompletionSource gate, params Task?[] asked)
    {
        try
        {
            await Task.WhenAll(asked.Where(t => t is not null).Select(t => t!));
        }
        catch
        {
            // A failed or cancelled line is still finished with the model.
        }
        finally
        {
            gate.TrySetResult();
        }
    }
    private List<KpiDefinition> _kpiColumns = new();

    /// <summary>Transponders already prompted about this session - so declining the "name this driver?" prompt doesn't make it reappear on every subsequent lap.</summary>
    private readonly HashSet<string> _promptedTransponders = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Transponders heard this session that nobody has a profile for,
    /// waiting to be named once the racing stops.
    ///
    /// A list rather than a set, so they are offered in the order they
    /// first appeared; <see cref="_promptedTransponders"/> is what keeps
    /// each one out of here twice.
    /// </summary>
    private readonly List<string> _unnamedTransponders = new();

    /// <summary>The list of transponders nobody has - see UnknownTransponders. Null until MainForm attaches it.</summary>
    private UnknownTransponders? _unknowns;

    /// <summary>The banner above the board listing them, between races.</summary>
    private readonly UnknownTransponderBanner _unknownBanner = new();

    /// <summary>
    /// Connects the page to the app's list of unknown transponders: noted
    /// here as they cross the line, shown on the banner between races.
    /// </summary>
    public void AttachUnknownTransponders(UnknownTransponders unknowns)
    {
        _unknowns = unknowns;
        _unknownBanner.ShowWhen = () =>
            !_race.IsPracticeMode && _race.State is not (RaceState.Staging or RaceState.Countdown or RaceState.Racing);
        _unknownBanner.Attach(unknowns);
    }

    /// <summary>The flag before the current one - the only way to tell an initial green apart from a restart after a caution, since both leave the race in the Racing state.</summary>
    private FlagState _previousFlag = FlagState.None;

    /// <summary>
    /// Whether the race currently running is a simulation, captured when it
    /// starts. Read at completion time instead, this depended on handler
    /// order: the demo clears IsDemoMode inside its own RaceCompleted
    /// handler, so whether this control saw true or false came down to who
    /// subscribed first.
    /// </summary>
    private bool _currentRaceIsDemo;

    /// <summary>Set while restoring a snapshot: RestoreSnapshot re-raises StateChanged/FlagChanged, which would otherwise re-announce "race started" just for undoing a reset - and, at Staging or Countdown, replay the staging call or the countdown ticks with no start sequence behind them.</summary>
    private bool _suppressFlagAnnouncements;

    // Only refreshes the clock's displayed text - the actual race-ending
    // Tick() logic (time limits etc.) runs continuously in MainForm
    // regardless of whether this window is even open, so a race in
    // progress isn't affected by someone closing this window.
    private readonly System.Windows.Forms.Timer _clockRefreshTimer = new() { Interval = 250 };

    /// <summary>
    /// When this race started, as the saved session will say.
    ///
    /// WHY (23 Oct 2026, timing layer, P2): held by the app's journal
    /// recorder now rather than by this page, so the crash journal - which
    /// MainForm writes whether or not this page is there - and the filing
    /// both read the one value. Read and written here exactly as the field it
    /// used to be.
    /// </summary>
    private DateTime? _sessionStartedAtUtc
    {
        get => _journalRecorder.SessionStartedAtUtc;
        set => _journalRecorder.SessionStartedAtUtc = value;
    }

    /// <summary>
    /// Files finished races, and keeps the ones that could not be filed until
    /// they are - the app's, owned by MainForm and handed to this page (23 Oct
    /// 2026, timing layer, P2). See RaceFilingService.
    /// </summary>
    private readonly RaceFilingService _filing;

    /// <summary>The app's crash-journal writer, which the filing service files against - see RaceJournalRecorder.</summary>
    private readonly RaceJournalRecorder _journalRecorder;

    /// <summary>
    /// The running race, written to disk as it happens.
    ///
    /// Everything else here can be done again; a race cannot. See
    /// <see cref="RaceJournal"/>. The app's one journal, which MainForm's
    /// recorder writes (23 Oct 2026, timing layer, P2).
    /// </summary>
    private RaceJournal _journal => _journalRecorder.Journal;

    /// <summary>
    /// The session generation the replay was last emptied for at its green
    /// (FollowRaceAudio). WHY (22 Oct 2026, bug hunt 9): demo, practice and
    /// rehearsal races never start a recording, which is where the replay is
    /// otherwise emptied, so Replay offered the previous race's finish as theirs.
    /// </summary>
    private int _replayRestartGeneration = -1;

    /// <summary>What the decoder has been hearing, for the pre-race check. Null when nothing is feeding it.</summary>
    private readonly TransponderWatch? _transponderWatch;

    // --- UI ---
    private readonly ComboBox _cmbTrackLayout = new();
    private readonly TextBox _txtSessionLabel = new();

    private readonly RaceClockPanel _clock;
    private readonly RaceStatStrip _statStrip;

    /// <summary>
    /// The narrowest the clock column down the right-hand side gets - the
    /// clock, the buttons under it and the stat tiles all share its width.
    /// Wider when a button's caption needs it (a larger text size). At the
    /// screen's DPI, as the clock's point-size text is.
    /// </summary>
    private static int ClockWidth => UiLayout.AtDpi(260);

    /// <summary>The clock's height. It is drawn, and drawn to fit whatever it is given. (The stat tiles under the column size themselves - see RaceStatStrip.) At the screen's DPI, as the clock's point-size text is.</summary>
    private static int ClockHeight => UiLayout.AtDpi(200);

    /// <summary>
    /// The page: the host's Session row (see ShowSessionRow), the Next Up
    /// bar, and the flags and the leaderboard beside the clock column,
    /// the leaderboard taking the height that is left. See BuildLayout.
    /// </summary>
    private readonly FillPage _page = new();

    /// <summary>
    /// The labels here that wear a face of their own - the bold captions and
    /// the small hints - and the face each wears.
    ///
    /// Everything else here takes the window's font, and follows it when
    /// the text size changes. These were given theirs outright, which is
    /// the old one once the size has changed, so they are handed the new
    /// one - see OnFontChanged.
    /// </summary>
    private readonly List<(Label Label, Func<Font> Face)> _ownFaces = new();

    /// <summary>
    /// The format in force for whatever is about to run: the active
    /// round's override, else its class's format, else the app default.
    ///
    /// Refreshed by ApplyEffectiveFormat - at build, when the page is
    /// shown, and again at the moment a start begins, because the person
    /// picking a different round between races must not race under the
    /// previous round's rules.
    /// </summary>
    private RaceFormat _fmt = new();

    /// <summary>The chip that says which format is in force and where it came from.</summary>
    private readonly Label _lblFormat = new FormatLineLabel();

    private readonly Button _btnFormat = new FormatPenSquare();

    // WHY (25 Nov 2026, Asher: "for all the tool tips here can we put them
    // behind a small circle with an i in it?"): the foot of the board's
    // explanations are in "i" circles beside each part - they used to pop up
    // off the pills, the format line and its pen whenever the mouse crossed
    // them. See InfoDot and BoardFootRow.

    /// <summary>On Air's explanation, beside its pill.</summary>
    private readonly InfoDot _infoOnAir = new() { AccessibleName = "About On Air" };

    /// <summary>Warm-up's explanation, beside its pill.</summary>
    private readonly InfoDot _infoWarmUp = new() { AccessibleName = "About Warm-up" };

    /// <summary>Auto Start's explanation, beside its pill.</summary>
    private readonly InfoDot _infoAutoStart = new() { AccessibleName = "About Auto Start" };

    /// <summary>The format line's and its pen's explanation: the whole format, where it comes from - see ApplyEffectiveFormat.</summary>
    private readonly InfoDot _infoFormat = new() { AccessibleName = "About the format" };

    private readonly Button _btnQuickRace = new();

    // --- The Next Up bar ---
    private readonly NextUpBar _nextUpBar = new();

    /// <summary>
    /// What the announcer is about to do, under the Next Up bar.
    ///
    /// Off the page until a club actually has commentary running - see
    /// AnnouncerStrip, which also explains why the race director needs
    /// this at all when everything else reports to the console.
    /// </summary>
    private readonly AnnouncerStrip _announcerStrip = new();

    /// <summary>
    /// Tonight's club notes - the asides that are not about the racing.
    ///
    /// A FUNC RATHER THAN A CONSTRUCTOR ARGUMENT, like Commentary and
    /// ShowMusic beside it: this control's constructor already takes
    /// fourteen stores, the notes are owned by MainForm, and a parameter
    /// added to that list is a parameter every test that builds one has to
    /// be told about. Null at a club running an older wiring, and then the
    /// button says nothing is waiting and opens nothing.
    /// </summary>
    internal Func<ClubNotes?>? TonightsNotes { get; set; }

    /// <summary>
    /// Tonight's room vote, for the Votes button beside the notes one and
    /// for filing the result after a race - see
    /// <see cref="RoomVote.Finished"/>.
    /// </summary>
    /// <remarks>Internal because <see cref="RoomVote"/> is, as with the notes above.</remarks>
    internal Func<RoomVote?>? TonightsVote { get; set; }

    /// <summary>
    /// How many notes are waiting for the race director to tick off, for
    /// the strip's button.
    ///
    /// Asked on Race Control's own once-a-second tick, which is why it is
    /// a count off a list already in memory and not a file read. Never
    /// throws: the strip is on the busiest screen in the app and a number
    /// beside a button is not worth a race night.
    /// </summary>
    /// <summary>
    /// How many people have voted in the poll that is open, for the number
    /// on the Votes button. Nought when none is open, and nought rather
    /// than a throw if the store cannot be read - this is on the race
    /// tick, and nothing about a vote is worth a race night for.
    /// </summary>
    private int VotesCastSoFar()
    {
        try
        {
            if (TonightsVote?.Invoke() is { } vote && vote.Taking)
            {
                return vote.Votes;
            }

            return 0;
        }
        catch
        {
            return 0;
        }
    }

    private int NotesWaitingForApproval()
    {
        try
        {
            return TonightsNotes?.Invoke()?.Counts().ToApprove ?? 0;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>
    /// The director, once MainForm has one. A function rather than the
    /// thing itself because the announcer screen builds it and this page
    /// is made first.
    /// </summary>
    public Func<CommentaryDirector?>? Commentary { get; set; }

    /// <summary>
    /// Plays the night's Tonight Open through the announcer screen, which
    /// owns its music and its recording - On Air asks for it in front of the
    /// show open (11 Nov 2026). False when it was dropped unheard.
    /// </summary>
    internal Func<SpokenSegment, Task<bool>>? PlayTonightOpen { get; set; }

    /// <summary>
    /// The show's music, once MainForm has it - a function for the same
    /// reason the director is one: the announcer screen owns it and this
    /// page is made first.
    ///
    /// Used by the recap sequence, which scores the whole post-race
    /// broadcast when the club has asked for it - see
    /// SpeakRaceSummary and ShowTreatment. Internal because ShowTreatment
    /// is; nothing outside the app sets it.
    /// </summary>
    internal Func<ShowTreatment?>? ShowMusic { get; set; }

    /// <summary>
    /// Whether the PA is saying anything right now, from the announcer's
    /// own counted signal.
    ///
    /// Volatile and nothing else: SpeakingChanged is raised from whichever
    /// thread finished a line, and the strip reads it on the UI tick a
    /// moment later. Marshalling it would mean a BeginInvoke per spoken
    /// line for a lamp that is redrawn once a second anyway.
    /// </summary>
    private volatile bool _speaking;
    private readonly Button _btnStartNext = new();
    private readonly Button _btnReseed = new();

    // THE FLAG ROW AFTER THE FLAG (25 Oct 2026, the mockup's After row;
    // 31 Oct 2026, the between-race talk): Skip, Hold Talk and Call Up, Edit
    // Result and Reset - see RaceBar.ButtonsFor. Next Heat and Results left
    // the row: Start Next on the Next Up bar does what Next Heat did, and
    // Edit Result opens the same race in Race History.

    /// <summary>Skip: a click stops the line on air, a hold ends the whole recap show - see SkipPart and SkipWholeShow. F9.</summary>
    private readonly Button _btnBarSkip = new() { Text = "Skip" };

    /// <summary>Hold Talk: no talk between races until pressed again ("Resume Talk") - see ToggleTalkHold. F10.</summary>
    private readonly Button _btnBarHoldTalk = new() { Text = "Hold Talk" };

    /// <summary>Call Up: the next race's drivers and marshals called now; right-click for more - see CallUpNow. F12.</summary>
    private readonly Button _btnBarCallUp = new() { Text = "Call Up" };

    /// <summary>Edit Result: the race just run, in Race History, with Edit Result open - see EditResultRequested.</summary>
    private readonly Button _btnBarEditResult = new() { Text = "Edit Result" };

    /// <summary>
    /// Whether the program has something for Start Next to start - a round,
    /// or a step owed before one. Worked out with the Next Up bar
    /// (UpdateNextUpBar) and read by the flag row - Call Up is greyed when
    /// there is nothing, and Stage stands in when the talk buttons are off.
    /// </summary>
    private bool _nextWaiting;

    /// <summary>Edit Result on the flag row after the flag: the host opens Edit Result on the race just run.</summary>
    internal event Action? EditResultRequested;

    /// <summary>Throttle for the bar: rebuilt once a second on the clock tick, not four times.</summary>
    private DateTime _nextUpDueUtc = DateTime.MinValue;

    private readonly RaceEventStore? _events;
    private readonly CheckInStore? _checkIns;

    /// <summary>
    /// The championships, for the recap only. Optional like the rest of
    /// these: a club with no season set up gets a recap with no title race
    /// in it, which is the same recap it got before.
    /// </summary>
    private readonly SeasonStore? _seasons;

    /// <summary>
    /// The Tech Log, for the "not through tech" warning when a heat is
    /// staged. Optional like the stores above; see TechStoreForCheck for
    /// what happens when the host does not pass it.
    /// </summary>
    private readonly TechInspectionStore? _techInspections;

    /// <summary>Raised when Start Next is pressed with a round in hand - MainForm owns the session pickers, so it applies the round and triggers the start.</summary>
    public event Action<RoundDefinition>? NextRoundStartRequested;

    /// <summary>Raised when Start Next is held with a round in hand (11 Nov 2026) - MainForm runs that round as a demo, the same way the race programme's Demo does. See StartNextHold.</summary>
    public event Action<RoundDefinition>? NextRoundDemoRequested;

    /// <summary>
    /// What the programme says the next thing to do is - the same reading
    /// Today's next-step card shows.
    ///
    /// Internal because ProgramStep is. Asked rather than worked out here:
    /// the bar used to decide "next" entirely on its own, which is how it
    /// came to offer Start Next on a main whose grid was about to change.
    /// </summary>
    internal Func<ProgramStep?>? NextStepProvider { get; set; }

    /// <summary>
    /// What is wrong with timing right now, or null - see TimingWatch. Shown
    /// first on the Next Up bar, under TIMING. Asked by the bar, worked out
    /// by the host, which owns the decoders.
    /// </summary>
    public Func<string?>? TimingProblem { get; set; }

    /// <summary>The stream's worst light for the Next Up bar's STREAM block (stream setup plan S7.1), or null with race video off.</summary>
    public Func<(string Words, StreamChain.Light Light)?>? StreamStatus { get; set; }

    /// <summary>The Next Up bar's STREAM block was clicked (S7.1).</summary>
    public event Action? StreamPageRequested
    {
        add => _nextUpBar.StreamClicked += value;
        remove => _nextUpBar.StreamClicked -= value;
    }

    /// <summary>
    /// The website-offline and standby lines for the Next Up bar, or null
    /// (11 Nov 2026, Phase 6.3 - see OfflineFirst.BarLine). Worked out by
    /// the host, which owns the relay and the standby mirror.
    /// </summary>
    public Func<string?>? ResilienceLine { get; set; }

    /// <summary>
    /// The live track map - the line of the layout being raced on and every
    /// car placed on it - for the Big Screen this page opens. Null leaves
    /// the Big Screen without one. See MainForm.TrackMap.
    /// </summary>
    public Func<(TrackLine? Line, IReadOnlyList<TrackPositions.Car> Cars)>? TrackMap { get; set; }

    /// <summary>
    /// What the Garage has on the winning car, for the mechanic in the
    /// recap's interview - see MechanicBrief. Given the saved race and the
    /// round it was run for (null for a freeform race). Worked out by the
    /// host, which owns the Garage; asked on the UI thread. Null leaves the
    /// mechanic with nothing to say about the car's setup.
    /// </summary>
    public Func<SessionRecord, RoundDefinition?, IReadOnlyList<string>>? MechanicSetupFacts { get; set; }

    /// <summary>
    /// What the club's garage and its own saved results know about the
    /// finishers' cars, for the recap (11 Oct 2026) - see
    /// CommentaryReaders.Cars. Given the saved race and the round it was
    /// run for (null for a freeform race). Worked out by the host, which
    /// owns the Garage; asked on the UI thread. Null leaves the recap
    /// saying nothing about a car, which is exactly how it read before
    /// there was any of this.
    ///
    /// ITS OWN READER BESIDE <see cref="MechanicSetupFacts"/> rather than
    /// folded into it. The mechanic's brief is the WINNER'S SETUP; this is
    /// every named finisher's car - whose it is, and whether the driver has
    /// moved class since the club last saw them. Different stores,
    /// different questions, and deliberately never allowed to say the same
    /// thing: the interview runs straight after the recap, so a recap that
    /// also announced the setup change would be the two halves of one
    /// broadcast repeating each other a minute apart. See
    /// CommentaryRaceFacts.CarRaced for why the setup log is not in there.
    /// </summary>
    public Func<SessionRecord, RoundDefinition?, IReadOnlyList<RaceCar>>? RecapCarFacts { get; set; }

    /// <summary>Raised when the bar's button is offering a programme step rather than a start. The host runs it through the programme tab.</summary>
    internal event Action<ProgramStep>? RunProgramStepRequested;

    /// <summary>
    /// The step the bar's button is currently offering, or null when it is
    /// an ordinary Start Next. Held so the click runs exactly what the
    /// caption promised.
    /// </summary>
    private ProgramStep? _barStep;

    /// <summary>
    /// When the step above was last worked out.
    ///
    /// The bar refreshes four times a second and the reading behind it is
    /// not free - it walks the day's rounds, every class's roster and
    /// every driver profile. Once a second is far faster than anybody can
    /// finish a race, and it is only asked at all while nothing is running.
    /// </summary>
    private DateTime _barStepReadUtc = DateTime.MinValue;

    // The flag row paints itself - see FlagButton. Each shows its own
    // colour under the mouse and while it is in effect, and the ordinary
    // button colour otherwise.
    // Warm-up (14 Nov 2026) in the warm-up's own blue - the clock's ring
    // during a warm-up (RaceClockPanel.WarmUpColor) - lighter than Stage's.
    private readonly FlagButton _btnWarmUp = new() { FlagColour = HeatCaller.FlagText.WarmUpColour, FlagText = Color.White };
    private readonly FlagButton _btnStage = new() { FlagColour = Color.FromArgb(47, 111, 237), FlagText = Color.White };
    private readonly FlagButton _btnCountdown = new() { FlagColour = Color.FromArgb(242, 120, 32), FlagText = Color.FromArgb(20, 20, 20) };
    private readonly FlagButton _btnGreen = new() { FlagColour = Color.FromArgb(31, 157, 85), FlagText = Color.White };
    // The start-sequence timings now come from the race format - see
    // EffectiveFormat.
    private CancellationTokenSource? _autoStartCts;

    // The warm-up's timer, and what runs when it is over (Stage, or Quick
    // Race's whole sequence). See TryBeginWarmUp.
    private CancellationTokenSource? _warmUpCts;
    private Action? _afterWarmUp;

    /// <summary>
    /// True when the warm-up now open was opened by Quick Race, false when
    /// Stage opened it. Set each time one opens, and only read while one is
    /// open. Quick Race pressed during its OWN warm-up skips the rest of it;
    /// pressed during Stage's, it used to skip that one too - which ran
    /// Stage's continuation and staged the heat in the Round box under its
    /// own format, the opposite of the freeform race that was asked for.
    /// </summary>
    private bool _warmUpOpenedByQuickRace;

    /// <summary>True only while the warm-up's own continuation is running, so the Stage it calls doesn't open a second warm-up.</summary>
    private bool _warmUpJustFinished;
    private readonly FlagButton _btnYellow = new() { FlagColour = Color.FromArgb(240, 200, 40), FlagText = Color.Black };
    private readonly FlagButton _btnRed = new() { FlagColour = Color.FromArgb(204, 46, 77), FlagText = Color.White };
    private readonly FlagButton _btnCheckered = new() { Chequered = true };
    private readonly Button _btnReset = new();
    private readonly Button _btnBigScreen = new();

    /// <summary>
    /// Where the class would qualify if the running heat ended now.
    ///
    /// Built here rather than handed in, because everything it needs is
    /// already a field on this control - and it is cached, so the
    /// leaderboard, the Big Screen and the projection window all asking on
    /// the same tick costs one calculation between them.
    /// </summary>
    private QualifyingProjector? _projector;

    /// <summary>The qualifying projection, shared with Practice so a Big Screen opened there shows the Qual column too.</summary>
    internal QualifyingProjector? Projector => _projector;

    /// <summary>
    /// The badges as they are now. AwardAchievements replaces the store after
    /// every unlock, so a page that shows them reads this each time rather
    /// than keeping the store it was given.
    /// </summary>
    internal AchievementStore Achievements => _achievements;

    /// <summary>Badges were awarded somewhere else (a practice at home): the board, the Big Screen and the projections read them afresh.</summary>
    public void ReloadAchievements()
    {
        var store = AchievementStore.Load();

        if (!store.LoadedUnreadable)
        {
            _achievements = store;
        }
    }

    /// <summary>The projection window, when it is open. One at a time.</summary>
    private QualifyingProjectionForm? _projectionWindow;
    private readonly Button _btnReadiness = new();
    private readonly Button _btnAnnouncer = new();

    /// <summary>
    /// Opens the Broadcast window (25 Oct 2026): Hold, Play again, Replay
    /// Moment, Skip, Notes and Votes, which used to be a row under the Next
    /// Up bar. Under Mission Control in the column of things that open a
    /// window. Says HELD while a hold stands - see ShowBroadcastButton.
    /// </summary>
    private readonly Button _btnBroadcast = new() { Text = BroadcastCaption };

    /// <summary>The Broadcast window, built the first time it is asked for and kept - see BroadcastWindow.</summary>
    private BroadcastWindow? _broadcastWindow;

    private const string BroadcastCaption = "Broadcast";

    /// <summary>The Broadcast button's text colour as its style left it, to go back to once no notes are waiting.</summary>
    private Color _btnBroadcastFore = AppTheme.TextDark;

    /// <summary>
    /// Opens the live qualifying projection.
    ///
    /// In the right-hand column with Big Screen, Pre-race check and
    /// Announcer, because that is the column of things that OPEN A WINDOW.
    /// It spent one build in the fix toolbar, which is captioned "for
    /// missed or double-counted passes, and on-track penalties" and is
    /// nothing to do with it - and being an eighth item in a row of seven
    /// pushed that strip onto a third line.
    /// </summary>
    private readonly Button _btnProjection = new();

    // Each flag action stored as a delegate. Triggers used to call
    // Button.PerformClick(), which silently does nothing when the control
    // isn't visible - and this page is hidden whenever the user is on any
    // other page. That quietly broke the phone remote, the Quick Race
    // button and the Open Big Screen button. Invoking the delegate runs the
    // same logic regardless of what's on screen.
    //
    // Stage and Countdown take one argument: whether the person has
    // ALREADY agreed to abandon a race that is running (the phone asks on
    // its own screen). False everywhere else, which makes them ask here.
    //
    // Stage also takes what the host needs to put back if the race it
    // abandons is restored with Undo - see CaptureAbandonedRaceUndo.
    private Action<bool, Action?>? _actStage;
    private Action<bool>? _actCountdown;
    private Action? _actGreen;
    private Action? _actYellow;
    private Action? _actRed;
    private Action? _actCheckered;
    private Action? _actReset;
    private Action? _actQuickRace;
    private Action<bool, Action?>? _actAutoStart;
    private Action? _actBigScreen;
    private readonly Label _lblRaceState = new();
    private readonly Label _lblFlag = new();

    private readonly DataGridView _dgvLeaderboard = new();

    /// <summary>Lets the host (MainForm) route messages from this control into the console on the Connection page, without this control needing direct access to MainForm itself.</summary>
    public event Action<string>? StatusMessage;

    /// <summary>
    /// Raised when everything a session had to say has been said - the
    /// recap included, or straight after the finish calls when there is no
    /// recap. This is the real end of the broadcast, which is when music
    /// should fade rather than at the checkered flag.
    /// </summary>
    public event Action? SessionAudioFinished;

    /// <summary>
    /// Raised when Race Control has stopped everything it puts out (Reset -
    /// see StopTheBroadcast), so the host stops what Race Control does not
    /// own: the music and the crowd. UI thread.
    /// </summary>
    public event Action? EverythingStopped;

    /// <summary>
    /// Raised with true while the AI recap is speaking, false when it ends.
    ///
    /// Separate from the normal speaking duck: the recap runs for half a
    /// minute, and a bed sitting at the usual announcement level competes
    /// with it the whole way through.
    /// </summary>
    public event Action<bool>? DeepDuckRequested;

    /// <summary>
    /// Raised when the track layout or session label changes here.
    ///
    /// These used to exist twice - once on the connection page and once
    /// here - which meant two fields for one value. The duplicates are
    /// hidden now, and these keep the saving code's copies in step.
    /// </summary>
    public event Action<string>? TrackLayoutChanged;

    public event Action<string>? SessionLabelChanged;

    /// <summary>Raised after a session is saved, so pages showing race-program state can refresh instead of waiting for navigation.</summary>
    public event Action? SessionSaved;

    /// <summary>
    /// Raised when the announcer's page is wanted.
    ///
    /// The control does not know how to get there - it does not know what
    /// pages exist, and should not. MainForm owns the navigation and wires
    /// this to it.
    /// </summary>
    public event Action? AnnouncerRequested;

    public RaceControlControl(RaceTiming race, AnnouncementService announcer, ProfileStore profiles, RaceClassStore raceClasses, TrackLayoutStore trackLayouts, SessionHistoryStore sessionHistory, AppSettings settings, UndoService undo, DayScheduleStore? daySchedule = null, SponsorStore? sponsors = null,
        RoundDefinitionStore? rounds = null, Func<RoundDefinition?>? activeRound = null, CommentaryService? commentary = null,
        TransponderWatch? transponderWatch = null, RaceEventStore? events = null, CheckInStore? checkIns = null,
        SeasonStore? seasons = null, TechInspectionStore? techInspections = null, RaceFilingService? filing = null)
    {
        // First, before anything below can read the session start or the
        // journal through them (23 Oct 2026, timing layer, P2).
        _filing = filing ?? throw new ArgumentNullException(nameof(filing), "Race Control files through the app's RaceFilingService - MainForm hands it over.");
        _journalRecorder = _filing.JournalRecorder;

        _race = race;
        _transponderWatch = transponderWatch;
        _announcer = announcer;
        _profiles = profiles;
        _raceClasses = raceClasses;
        _trackLayouts = trackLayouts;
        _sessionHistory = sessionHistory;
        _settings = settings;
        _daySchedule = daySchedule;
        _sponsors = sponsors;
        _undo = undo;
        _clock = new RaceClockPanel(race);
        _statStrip = new RaceStatStrip(race);
        _rounds = rounds;
        _events = events;
        _checkIns = checkIns;
        _seasons = seasons;
        _techInspections = techInspections;
        _activeRound = activeRound;
        _commentary = commentary;

        _projector = new QualifyingProjector(
            race, profiles, raceClasses, sessionHistory, rounds, events, activeRound);

        // No scrolling, minimum size or font of its own. The page inside
        // (_page, a FillPage) scrolls when the window is too short for it,
        // and needs no minimum to fall back on. And the font is the
        // window's, so a new text size reaches everything here the way it
        // reaches every other page - see OnFontChanged.
        Dock = DockStyle.Fill;

        BuildLayout();
        WireRaceControl();

        // The journal's "cannot write" and "can again" lines are MainForm's
        // to log now, since the journal is (23 Oct 2026, timing layer, P2) -
        // see MainForm.RaceJournal.

        // The broadcast floor, which only ever has anything to say when a
        // claim had to be broken - see ShowFloor. Here because this page is
        // what claims it, and assigned rather than subscribed because the
        // floor is static and this page is rebuilt with the window.
        ShowFloor.Status = message =>
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  {message}");

        // Any voice line, not just a segment: somebody about to pick up
        // the mic cares that the speakers are busy, not whose line it is.
        _announcer.SpeakingChanged += speaking => _speaking = speaking;

        _clockRefreshTimer.Tick += (_, _) =>
        {
            UpdateClockDisplay();

            // Polled on the clock tick rather than a timer per car: this
            // already runs four times a second, which is close enough for a
            // release call, and it can't leak a timer into the next race.
            //
            // WHY (23 Oct 2026, timing layer, P5): threaded, the race polls
            // them itself on the timing clock (RaceTiming.OnHostTick), so a
            // busy window can't hold a car's release - not from here.
            if (!_race.IsThreaded)
            {
                _race.PollReleases();
            }

            // A crossing the journal's throttle held back is written here, at
            // most a tick late, rather than waiting for the next crossing or
            // flag - the last laps before a crash were lost that way. Not
            // forced: Record keeps its own throttle. See RaceJournal.IsBehind.
            // (MainForm's race tick does the same, so a held-back write is
            // still made with this page gone - 23 Oct 2026, timing layer, P2.)
            // Threaded, the journal catches up on the timing tick instead
            // (RaceJournalRecorder.ListenOnTimingSide - P4b).
            if (!_race.IsThreaded && _journal.IsBehind)
            {
                WriteJournal();
            }

            // The Next Up bar rides the same tick, throttled to once a
            // second - what it says changes on the scale of minutes.
            if (DateTime.UtcNow >= _nextUpDueUtc)
            {
                _nextUpDueUtc = DateTime.UtcNow.AddSeconds(1);
                UpdateNextUpBar();

                // On the same second. "Writing" is the state worth
                // catching and a line takes seconds to write, so once a
                // second is a warning rather than a record of one.
                ShowBroadcast();

                // Between races (31 Oct 2026): the automatic call-ups,
                // marshals and countdown, and the flag row's talk buttons -
                // on the same second, after the Next Up bar has worked out
                // what is next. See RaceControlControl.BetweenRaces.
                BetweenRacesTick();
                UpdateGapButtons();
            }
        };
        _clockRefreshTimer.Start();

        // The one handler for the hidden track list (BuildLayout used to wire
        // a second). Wired after the first fill on purpose, so filling the
        // list at start-up does not write over the remembered tracks before
        // Session Setup has read its own.
        //
        // "(none)" is the list's placeholder, never a track name, so it is
        // stored as empty - as Session Setup's picker stores it. Both last-
        // track settings are kept, as the two handlers kept them: this page
        // reads its own back when the list is refilled, and
        // LastTrackLayoutName is what Session Setup and the first-run wizard
        // start from.
        RefreshTrackLayoutCombo();
        _cmbTrackLayout.SelectedIndexChanged += (_, _) =>
        {
            var selected = _cmbTrackLayout.SelectedItem as string;

            if (selected is not null)
            {
                TrackLayoutChanged?.Invoke(selected);
            }

            var trackName = selected is null or "(none)" ? string.Empty : selected;
            _settings.LastRaceControlTrackName = trackName;
            _settings.LastTrackLayoutName = trackName;
            _settings.Save();
        };
    }

    /// <summary>
    /// Keyboard-shortcut entry points (see MainForm's KeyDown handler) -
    /// each just performs the same click as the corresponding button, so
    /// there's exactly one place the actual logic lives.
    /// </summary>
    /// <param name="confirmedOverRunningRace">
    /// True only when the person has already agreed, somewhere else, to
    /// abandon a race that is running - the phone remote's "yes, really".
    /// Otherwise a running race is asked about here before it is wiped.
    /// </param>
    /// <param name="restoreHostOnUndo">
    /// Puts back the host's own session setup - the round, track and label
    /// it changed for the new race - if the race this Stage abandons is
    /// restored with Undo. Captured by the host BEFORE it changed them.
    /// Ignored when no running race is abandoned.
    /// </param>
    public void TriggerStage(bool confirmedOverRunningRace = false, Action? restoreHostOnUndo = null) =>
        _actStage?.Invoke(confirmedOverRunningRace, restoreHostOnUndo);

    /// <summary>
    /// Starts the next race the normal way (17 Oct 2026): through On Air
    /// when <see cref="StartWithOnAir"/> is ticked, and straight to Stage
    /// when it is not or On Air cannot open this race - F1, the phone's
    /// Stage, and Race Day Ops. See <see cref="StartThroughOnAir"/>.
    /// </summary>
    /// <param name="confirmedOverRunningRace">As for <see cref="TriggerStage"/>.</param>
    /// <param name="restoreHostOnUndo">As for <see cref="TriggerStage"/>.</param>
    public void TriggerStart(bool confirmedOverRunningRace = false, Action? restoreHostOnUndo = null) =>
        StartThroughOnAir(confirmedOverRunningRace, restoreHostOnUndo);

    /// <param name="confirmedOverRunningRace">As for <see cref="TriggerStage"/>.</param>
    public void TriggerCountdown(bool confirmedOverRunningRace = false) => _actCountdown?.Invoke(confirmedOverRunningRace);
    public void TriggerGreen() => _actGreen?.Invoke();
    public void TriggerYellow() => _actYellow?.Invoke();
    public void TriggerRed() => _actRed?.Invoke();
    public void TriggerCheckered() => _actCheckered?.Invoke();
    public void TriggerReset() => _actReset?.Invoke();

    /// <summary>
    /// True while <see cref="RunRemoteCommand"/> is running a command from
    /// the phone remote. The refusals it can meet on the way record why (see
    /// NoteRemoteRefusal), and practice's refusal is said to the phone rather
    /// than put up in a box on the laptop.
    /// </summary>
    private bool _runningRemoteCommand;

    /// <summary>Why the phone's command was not carried out, or null while nothing has refused it.</summary>
    private string? _remoteRefusal;

    /// <summary>True when the phone's command only cut a demo's On Air opening short (SkipOnAirToTheDemo) - bug hunt 24.</summary>
    private bool _remoteSkippedOnAirToDemo;

    /// <summary>
    /// The phone's answer for a Countdown, Green, Yellow or Red press that
    /// only skipped a demo's On Air opening, or null when the press did
    /// what its button says (or was Stage, whose "Staged." is near enough
    /// true there: the demo stages itself a moment later).
    ///
    /// WHY (23 Nov 2026, bug hunt 24): those presses throw no flag on that
    /// path, yet the phone was answered from the button - "Red flag out." -
    /// while the laptop only cut the opening and started the demo. Pure.
    /// </summary>
    internal static string? OnAirSkippedAnswer(string action, bool skippedOnAirToDemo) =>
        skippedOnAirToDemo && (action is "countdown" or "green" or "yellow" or "red")
            ? "On Air skipped - the demo is starting and goes green by itself. No flag was thrown."
            : null;

    /// <summary>
    /// Runs a race-control command from the phone remote and says what
    /// became of it, for the phone to show.
    ///
    /// The phone used to be told "sent" as soon as the command had been
    /// handed to this thread, whatever Race Control then did with it - a
    /// Stage refused during practice (behind a box on the laptop that nobody
    /// there had asked for), or a Stage over a race that had gone green since
    /// the phone last looked, still read as sent. This runs exactly what the
    /// buttons and the function keys run - the Trigger methods above - and
    /// listens for the refusals on the way.
    ///
    /// UI thread only. Returns once the command has been dealt with. A green
    /// from the start is requested here and drops when the countdown call
    /// has finished, as every green does - so "race on" is what happens next
    /// unless somebody calls it off in the meantime, which the log then says.
    /// A failure inside the command is reported to the phone and the console
    /// rather than thrown.
    /// </summary>
    /// <param name="action">stage, countdown, green, yellow, red, checkered or reset, or between races skip, holdtalk, callup, autohold (Auto start's Hold / Resume) or autoplus (+1 min) - anything else is refused.</param>
    /// <param name="confirmedOverRunningRace">
    /// The phone has asked its user whether to abandon the running race and
    /// been told yes (its force=1). Without it, a Stage or Countdown over a
    /// running race is not run: the phone is asked instead (NeedsConfirm) and
    /// sends the command again with this set on a yes. The laptop does not
    /// ask on the phone's behalf.
    /// </param>
    /// <param name="confirmedRaceGeneration">
    /// The race the phone's yes was about - the session generation it was
    /// shown - when the host knows it. A yes about one race must not abandon
    /// another that went green while the question was open; if the race has
    /// changed, the phone is asked again. Null - a page that does not send
    /// it - trusts the yes as before.
    /// </param>
    public RemoteCommandOutcome RunRemoteCommand(string action, bool confirmedOverRunningRace, int? confirmedRaceGeneration = null)
    {
        if (IsDisposed || Disposing)
        {
            return RemoteCommandOutcome.NotDelivered("The laptop is closing - it was NOT sent.");
        }

        // A slip in the host rather than anything the phone did - but the
        // race and this page are not thread-safe, so nothing is touched from
        // any other thread.
        if (InvokeRequired)
        {
            return RemoteCommandOutcome.NotDelivered("The laptop could not take that command just now - it was NOT sent. Try again.");
        }

        if (action is not ("stage" or "countdown" or "green" or "yellow" or "red" or "checkered" or "reset" or "sayagain"
                or "skip" or "holdtalk" or "callup" or "autohold" or "autoplus" or "autonow" or "marshalsin")
            && RemoteCalls.Parse(action) is null)
        {
            return RemoteCommandOutcome.Refused("Unknown command.");
        }

        if (confirmedRaceGeneration is { } shownRace && shownRace != _race.SessionGeneration)
        {
            confirmedOverRunningRace = false;
        }

        // Checked here, on the thread that owns the race: the server's own
        // check read the state from a request thread, and the race may have
        // gone green since. Staging over a running race wipes its standings,
        // so it needs the phone's "yes, really" to go ahead. The host used to
        // make this check itself before calling in, and the phone was told
        // "sent" either way.
        //
        // Not for practice, which runs in the Racing state too: Stage and
        // Countdown are refused outright then (below), and that refusal is
        // the one that says why.
        //
        // The phone is asked rather than told no: the page sends every press
        // without the "yes" first, puts the question to its user and sends the
        // command again, confirmed, on a yes - the same round trip as the
        // server's own check, which usually catches it first. A plain refusal
        // left it saying "confirm on the phone" with nothing to press.
        if (!confirmedOverRunningRace && (action is "stage" or "countdown")
            && _race.State == RaceState.Racing && !_race.IsPracticeMode)
        {
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [web] Asked the phone to confirm a remote {action.ToUpperInvariant()} - a race went green while the command was on its way.");
            return RemoteCommandOutcome.NeedsConfirm(_race.IsDemoMode
                ? "A demo is running - this would end it."
                : "A race is running - this would wipe its standings.");
        }

        // Read before the command runs - the phone's answer says which it was.
        var wasRacing = _race.State == RaceState.Racing;

        // A green over a green changes nothing now (see the Green action),
        // and the phone is told it was already green. It used to be told
        // "racing resumes", while the start was called out all over again.
        var wasGreen = wasRacing && _race.Flag == FlagState.Green;

        // Kept and put back rather than simply cleared: a box open on the
        // laptop still runs this thread's queue, so one phone command can
        // arrive inside another. Each gets its own answer.
        var outerRunning = _runningRemoteCommand;
        var outerRefusal = _remoteRefusal;
        var outerSkipped = _remoteSkippedOnAirToDemo;

        _runningRemoteCommand = true;
        _remoteRefusal = null;
        _remoteSkippedOnAirToDemo = false;

        // The between-race buttons' own answers (31 Oct 2026).
        var talkAnswer = string.Empty;

        try
        {
            // The same entry points as the function keys, so the phone runs
            // exactly what they run.
            switch (action)
            {
                // Through On Air when it is the normal start - see TriggerStart.
                case "stage": TriggerStart(confirmedOverRunningRace); break;
                case "countdown": TriggerCountdown(confirmedOverRunningRace); break;
                case "green": TriggerGreen(); break;
                case "yellow": TriggerYellow(); break;
                case "red": TriggerRed(); break;
                case "checkered": TriggerCheckered(); break;
                case "reset": TriggerReset(); break;

                // Between races (31 Oct 2026): the flag row's buttons after
                // the flag. Skip is the click - the line on air - never the
                // hold that ends the whole show.
                case "skip":
                    talkAnswer = SkipPart();

                    if (!talkAnswer.StartsWith("Skipped", StringComparison.Ordinal))
                    {
                        NoteRemoteRefusal(talkAnswer);
                    }

                    break;

                case "holdtalk":
                    talkAnswer = ToggleTalkHold()
                        ? "Talk held - nothing between races until you press it again."
                        : "Talk resumed.";
                    break;

                case "callup": talkAnswer = CallUpNow(); break;

                // MORE CALLS (29 Nov 2026, call-up menu plan step 6): one of
                // Call Up's right-click choices, picked on the phone.
                case var _ when RemoteCalls.Parse(action) is { } call:
                    talkAnswer = RunRemoteCall(call.Pick, call.Who);
                    break;

                // Play Again (25 Nov 2026): the On Air bar's main press, as S
                // presses it - see RaceControlControl.PlayAgain.
                case "sayagain":
                    talkAnswer = PlayAgainNow();

                    if (talkAnswer.StartsWith("Nothing", StringComparison.Ordinal) || talkAnswer.StartsWith("Not played", StringComparison.Ordinal))
                    {
                        NoteRemoteRefusal(talkAnswer);
                    }

                    break;

                // Auto start (11 Nov 2026): Hold / Resume, and +1 min.
                case "autohold":
                case "autoplus":
                    talkAnswer = (action == "autohold" ? RemoteAutoHold(out var autoRefused) : RemoteAutoPlus(out autoRefused)) ?? string.Empty;

                    if (autoRefused is not null)
                    {
                        NoteRemoteRefusal(autoRefused);
                    }

                    break;

                // Hand the desk over (12 Nov 2026, setup plan D8): Start now, and
                // Marshals in place, from the deputy's phone.
                case "autonow":
                case "marshalsin":
                    talkAnswer = (action == "autonow" ? RemoteAutoNow(out var nowRefused) : RemoteMarshalsIn(out nowRefused)) ?? string.Empty;

                    if (nowRefused is not null)
                    {
                        NoteRemoteRefusal(nowRefused);
                    }

                    break;
            }

            if (_remoteRefusal is { } refusal)
            {
                return RemoteCommandOutcome.Refused(refusal);
            }

            // A flag pressed in a demo's On Air opening only skips it (bug hunt 24, see OnAirSkippedAnswer).
            if (OnAirSkippedAnswer(action, _remoteSkippedOnAirToDemo) is { } skipped)
            {
                return RemoteCommandOutcome.Done(skipped);
            }

            // Read from what the command left behind, not assumed from the
            // button pressed: between races, a format with a warm-up makes
            // Stage open the warm-up and stage only when it runs out (or on
            // a second Stage). The phone used to be told "Staged." then,
            // while the laptop sat in free laps for up to several minutes,
            // and an operator going by the phone believed the grid had been
            // called. A Stage pressed DURING a warm-up skips it and stages
            // straight away, so the warm-up is over by the time this is read
            // and that press is still answered "Staged.".
            return RemoteCommandOutcome.Done(action switch
            {
                // On Air is opening the race, and Stage comes at its end -
                // so not "Staged." yet (17 Oct 2026).
                "stage" when _onAirCts is not null && !_onAirStageNow => "On Air - the race is staged when the opening is done. Press Stage again to skip to it.",
                "stage" when _race.IsWarmingUp => "Warm-up open - free laps first. Press Stage again to skip it and stage now.",
                "stage" => "Staged.",
                "countdown" => "Countdown started.",
                // A resume on the last lap puts the checkered back out, not a
                // green - see RaceControlSession.GreenFlag.
                "green" => wasGreen ? "Already green."
                    : wasRacing && _race.Flag == FlagState.Checkered ? "Checkered back out - the race is finishing."
                    : wasRacing ? "Green - racing resumes." : "Green - race on.",
                "yellow" => "Yellow flag out.",
                "red" => "Red flag out.",
                "checkered" => "Checkered flag out.",
                "reset" => "Race reset.",
                "sayagain" => talkAnswer,
                "skip" or "holdtalk" or "callup" or "autohold" or "autoplus" or "autonow" or "marshalsin" => talkAnswer,
                _ when action.StartsWith(RemoteCalls.Prefix, StringComparison.Ordinal) => talkAnswer,
                _ => "Done.",
            });
        }
        catch (Exception ex)
        {
            // As the race-day manager does with its own commands: said on the
            // phone and in the console, rather than left to escape as an
            // error box on a laptop whose operator pressed nothing.
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [web] A remote {action.ToUpperInvariant()} failed: {ex.Message}");
            return RemoteCommandOutcome.Refused($"The laptop hit a problem doing that: {ex.Message}");
        }
        finally
        {
            _runningRemoteCommand = outerRunning;
            _remoteRefusal = outerRefusal;
            _remoteSkippedOnAirToDemo = outerSkipped;
        }
    }

    /// <summary>
    /// Notes why a command from the phone was not carried out, for
    /// RunRemoteCommand's answer. Does nothing for a command from the laptop
    /// itself, whose refusals are said on the laptop as they always were.
    /// The first reason noted is the one kept.
    /// </summary>
    private void NoteRemoteRefusal(string reason)
    {
        if (_runningRemoteCommand)
        {
            _remoteRefusal ??= reason;
        }
    }

    /// <summary>
    /// Resets the race and hands back a single action that restores it,
    /// instead of capturing its own undo entry.
    ///
    /// Lets a caller fold the race reset into ONE undo step alongside its
    /// own changes - two separate captures would mean two presses of Undo
    /// to put back what felt like a single action.
    /// </summary>
    public Action ResetForCombinedUndo()
    {
        // A demo is ended first, as the Reset button does, so the simulator
        // lets go of the session instead of resetting it again later.
        var tookOverDemo = EndDemoForTakeover("reset");

        var snapshot = _race.CreateSnapshot();

        // When the race stopped counting, so the undo can leave the time it
        // was gone off the race clock - see RestoreSnapshotAfterGap.
        var snapshotTakenUtc = DateTime.UtcNow;
        var sessionStart = _sessionStartedAtUtc;
        var prompted = _promptedTransponders.ToList();

        // WHY (23 Nov 2026, bug hunt 24): the race's lead change tally, which the
        // announcer's reset clears. Put back without it, the next lead change was
        // called the first and the broadcast tower went back to one leader.
        var leadsBefore = _announcer.Leads.Snapshot();

        // What kind of race it was, as the Reset button takes it: put back
        // without it, a Quick Race came back looking like any freeform race
        // and auto-advance filed it against the next heat.
        var wasQuick = _currentRaceIsQuick;
        var wasRerun = _currentRaceIsRerun;

        // The rules the race ran under, as the Reset button takes them (see
        // CaptureRaceRulesForUndo): a format written while the session sat
        // idle must not be what the restored race finishes under.
        var restoreRules = CaptureRaceRulesForUndo();

        CancelAutoStart();
        _race.Reset();
        EndSplitCoaching("the race was reset");

        // Which session the reset left behind - see RefuseStaleResetUndo.
        var generationAfterReset = _race.SessionGeneration;

        // As the Reset button does. Left behind, the journal offered the
        // reset race back at the next launch, as though it had been lost.
        // Not while an earlier race is still waiting to be saved - see
        // RaceFilingService.FileUnfiledRaces.
        _filing.ClearJournalUnlessUnfiled();

        _promptedTransponders.Clear();
        _unnamedTransponders.Clear();
        _previousFlag = FlagState.None;
        _currentRaceIsDemo = false;
        _currentRaceIsQuick = false;
        _currentRaceIsRerun = false;
        _rerunPending = false;

        // As the Reset button does - see there. The undo below puts it back.
        _sessionStartedAtUtc = null;
        _dgvLeaderboard.Rows.Clear();
        RenderLeaderboard();
        UpdateClockDisplay(force: true);

        // Nothing of a demo to put back - restored without the simulator
        // driving it, it would sit on the board as a "real" race with fake
        // drivers in it. The caller's own part of the undo still runs.
        if (tookOverDemo)
        {
            return () => { };
        }

        return () =>
        {
            RefuseStaleResetUndo(generationAfterReset);

            // At Idle, before the snapshot raises Racing again.
            restoreRules();

            // Flag announcements suppressed while restoring, or undoing a
            // reset would re-announce the flags it passes back through.
            bool heldUnderRed;
            _suppressFlagAnnouncements = true;
            try
            {
                heldUnderRed = _race.RestoreSnapshotAfterGap(snapshot, snapshotTakenUtc);
            }
            finally
            {
                _suppressFlagAnnouncements = false;
            }

            _sessionStartedAtUtc = sessionStart;
            _currentRaceIsQuick = wasQuick;
            _currentRaceIsRerun = wasRerun;
            _promptedTransponders.Clear();
            foreach (var t in prompted)
            {
                _promptedTransponders.Add(t);
            }

            // The flag the race came back under, not the one it had before
            // the reset: a running race comes back under red, and the green
            // that restarts it has to be heard as a restart - which is
            // decided from this. The other two undo paths do the same.
            _previousFlag = _race.Flag;

            // The race is back, so its safety net is too - written now
            // rather than at its next crossing. Record itself skips an idle
            // or finished session, which has nothing to protect.
            WriteJournal(force: true);

            // See SeedAnnouncerFromRace.
            SeedAnnouncerFromRace(leadsBefore);
            RenderLeaderboard();
            UpdateClockDisplay(force: true);

            // Held under red if it was running - see RestoreSnapshotAfterGap
            // - so the director is told why, and what to press.
            if (heldUnderRed)
            {
                StatusMessage?.Invoke(
                    $"{AppTime.LogStampNow()}  [race] The race is back, held under a red flag - no laps were counted while it was gone. "
                    + "Green when the cars are ready to go again.");
            }

            NoteStartPutBack();
        };
    }

    /// <summary>
    /// Stops an undo of Reset from landing on a race that came after it.
    ///
    /// The undo entry outlives the moment - it sits on the stack, three
    /// deep, for as long as nothing pushes it off. Pressed after the next
    /// race has been staged, run or even finished, it put the OLD race
    /// back over the new one: every lap the new heat had counted, gone,
    /// with the previous heat's standings on the board in their place.
    /// Throwing is how an undo says it could not be done - UndoService
    /// reports it through UndoFailed rather than pretending it worked.
    /// </summary>
    private void RefuseStaleResetUndo(int generationAfterReset)
    {
        if (_race.SessionGeneration != generationAfterReset || _race.State != RaceState.Idle)
        {
            throw new InvalidOperationException(
                "a new race has been started since the reset, and undoing it now would overwrite that race. "
                + "Nothing was changed.");
        }
    }
    /// <param name="confirmedOverRunningRace">As for <see cref="TriggerStage"/>.</param>
    /// <param name="restoreHostOnUndo">As for <see cref="TriggerStage"/>.</param>
    public void TriggerAutoStart(bool confirmedOverRunningRace = false, Action? restoreHostOnUndo = null) =>
        _actAutoStart?.Invoke(confirmedOverRunningRace, restoreHostOnUndo);

    /// <summary>
    /// Opens the live qualifying projection, or closes it if it is already
    /// up - a toggle, because the button is the only way back out of a
    /// window somebody has pushed onto a second screen and lost.
    ///
    /// Shown non-modally and owned by this page's form, so it stays above
    /// the app without being in the way of it, and goes when the app goes.
    /// </summary>
    private void ToggleProjectionWindow()
    {
        if (_projectionWindow is { IsDisposed: false } open)
        {
            open.Close();
            _projectionWindow = null;
            return;
        }

        if (_projector is null)
        {
            return;
        }

        var window = new QualifyingProjectionForm(_projector);

        // Cleared on close however it was closed - the button, the X, or
        // the app shutting down. Without this, closing it with the X left a
        // disposed form behind and the button did nothing until it was
        // pressed twice.
        window.FormClosed += (_, _) => _projectionWindow = null;

        _projectionWindow = window;

        window.Show(FindForm());
    }


    /// <summary>Sets the track layout from Session Setup, which owns the visible control.</summary>
    public void SetTrackLayout(string name)
    {
        // This list is only filled at construction, so a layout added since
        // - in the first-run wizard, say - was not in it, and the name was
        // silently ignored: the race then saved against no track, or the
        // previous one. A miss re-reads the layouts before giving up.
        if (!_cmbTrackLayout.Items.Contains(name))
        {
            RefreshTrackLayoutCombo();
        }

        // And if it still isn't there, "(none)" rather than whatever was
        // selected before - a race filed against the wrong track puts its
        // laps into the wrong track's records, which is worse than none.
        _cmbTrackLayout.SelectedItem = _cmbTrackLayout.Items.Contains(name) ? name : "(none)";
    }

    /// <summary>
    /// Re-reads the track layouts into the hidden list this page records
    /// races against, keeping the current choice where it still exists.
    /// For the host to call when layouts are added, renamed or removed.
    /// </summary>
    public void RefreshTrackLayouts() => RefreshTrackLayoutCombo();

    /// <summary>Sets the session name from Session Setup.</summary>
    public void SetSessionLabel(string label) => _txtSessionLabel.Text = label;

    /// <summary>
    /// The announcer's row, the Broadcast window and the Broadcast button,
    /// drawn together from one reading of each value - once a second on the
    /// clock, and straight away when the window opens or Hold is pressed, so
    /// the three never disagree (a note arriving between two reads used to
    /// be able to make them).
    /// </summary>
    private void ShowBroadcast()
    {
        var director = Commentary?.Invoke();
        var notes = NotesWaitingForApproval();
        var votes = VotesCastSoFar();
        var recapRunning = Volatile.Read(ref _recapShow) is not null;
        var replaying = _replayCut is not null;

        _announcerStrip.Show(
            director,
            _settings.CommentaryEnabled,
            _speaking,
            // READ ON THE TICK, not stored from SpeakingChanged.
            // The event only says that something started or
            // stopped; what is actually in the speakers changes
            // under it as a flag call cuts in or a recap moves on
            // to its next piece. See AnnouncementService.OnAirNow.
            _announcer.OnAirNow,
            // Read on the tick like the rest: mute is a button on
            // the Mixer, which is a different page, so nothing
            // tells this row about it.
            _announcer.Muted,
            notes,
            votes,
            // How many of its own timing calls the announcer did
            // not get out this race. Read on the tick like the
            // rest - see AnnouncerStrip._load for the report that
            // put a number on this row.
            _announcer.Load,
            // The recap show is running, so Skip has something to
            // stop even in the quiet while the model writes - see
            // EndRecapShow. And a replayed moment on air, which
            // Skip rides down (22 Oct 2026).
            programmeRunning: recapRunning || replaying,
            replaying: replaying);

        // The Broadcast window says the same in full, from the same values,
        // once the row has been drawn - see BroadcastWindow. Nothing before
        // it has been opened.
        _broadcastWindow?.ShowState(
            director,
            _settings.CommentaryEnabled,
            _speaking,
            _announcer.Muted,
            notes,
            votes,
            _announcer.Load,
            recapRunning: recapRunning,
            replaying: replaying,
            momentHeld: RaceReplayBuffer.Shared.HeldSeconds >= LeastMomentSeconds);

        ShowBroadcastButton(notes);
    }

    /// <summary>
    /// The Broadcast window, opened - or brought to the front when it is open
    /// already. One window, kept for the life of this page: it holds the
    /// broadcast's own row (see BroadcastWindow). Built again, while it is
    /// shut, when the text size has changed since (Ctrl +/-): it is laid out
    /// for the size it was built at.
    /// </summary>
    private void ShowBroadcastWindow()
    {
        if (_broadcastWindow is { IsDisposed: false, Visible: false, BuiltForTextSize: false })
        {
            // Disposing the window lets go of the row first, so the row
            // carries on into the new one (BroadcastWindow.Dispose).
            _broadcastWindow.Dispose();
        }

        if (_broadcastWindow is null or { IsDisposed: true })
        {
            _broadcastWindow = new BroadcastWindow(_announcerStrip, RaceKeyFromBroadcastWindow)
            {
                SkipGapLine = SkipNextCallUp,
                CrewNotesAlert = () => _commentary?.CrewNotesAlert,
            };

            // A new window starts blank: its Between races row is filled on
            // the next tick, not when the line next changes.
            _gapSaid = null;
        }

        // The theme first - it resets every button's colours - then the row,
        // the window and the button drawn over it, so it opens showing now
        // and lit as the row should be.
        _broadcastWindow.Restyle();
        ShowBroadcast();
        _broadcastWindow.Bring(FindForm());
    }

    /// <summary>
    /// The flag keys, pressed while the Broadcast window has the focus. The
    /// window is a separate form, so they would otherwise go nowhere - and a
    /// race director who has just pressed Hold must still be able to throw a
    /// yellow with F4. The same actions MainForm's keys take (F1 to F8, and
    /// the between-race F9 Skip, F10 Hold Talk and F12 Call Up).
    /// </summary>
    private bool RaceKeyFromBroadcastWindow(Keys key)
    {
        switch (key)
        {
            // As MainForm's F1: while On Air runs, a press only says to hold 0.
            // This window passed it straight to TriggerStart, so a second
            // press here still skipped On Air after 1 Nov made that a hold.
            case Keys.F1:
                if (OnAirRunning) HintHoldToSkip(); else TriggerStart();
                return true;
            case Keys.F2: TriggerCountdown(); return true;
            case Keys.F3: TriggerGreen(); return true;
            case Keys.F4: TriggerYellow(); return true;
            case Keys.F5: TriggerRed(); return true;
            case Keys.F6: TriggerCheckered(); return true;
            case Keys.F7: TriggerResetFromKeyboard(); return true;
            case Keys.F8: TriggerQuickRace(); return true;
            case Keys.F9: SkipPart(); return true;
            case Keys.F10: ToggleTalkHold(); return true;
            case Keys.F12: CallUpNow(); return true;
            default: return false;
        }
    }

    /// <summary>
    /// The Broadcast button says what would otherwise be out of sight with
    /// the window shut: a hold standing - amber, as Hold itself is - and
    /// notes from the room waiting to be approved.
    /// </summary>
    private void ShowBroadcastButton(int notes)
    {
        var held = _announcerStrip.Holding;

        var caption = held
            ? $"{BroadcastCaption} \u00B7 HELD"
            : notes > 0
                ? $"{BroadcastCaption} \u00B7 {Plural.Of(notes, "note")}"
                : BroadcastCaption;

        if (!string.Equals(_btnBroadcast.Text, caption, StringComparison.Ordinal))
        {
            _btnBroadcast.Text = caption;
        }

        // Styled again on a change - and after a theme pass, which resets
        // every button's colours: the tag remembers the colour this set, so
        // a back colour that no longer matches it means the theme reset it.
        if (_btnBroadcast.Tag is not ValueTuple<bool, Color> styled || styled.Item1 != held || styled.Item2 != _btnBroadcast.BackColor)
        {
            AppTheme.StyleButton(_btnBroadcast, held ? AppTheme.ButtonKind.Warning : AppTheme.ButtonKind.Auto);
            _btnBroadcast.Tag = (held, _btnBroadcast.BackColor);
            _btnBroadcastFore = _btnBroadcast.ForeColor;
        }

        // Notes waiting light the caption, as the Notes button lights.
        var fore = !held && notes > 0 ? AppTheme.Accent : _btnBroadcastFore;

        if (_btnBroadcast.ForeColor != fore)
        {
            _btnBroadcast.ForeColor = fore;
        }
    }

    /// <summary>Opens the Big Screen. Routed through the same button the Race Control page uses, so the window is only ever constructed in one place.</summary>
    public void TriggerOpenBigScreen() => _actBigScreen?.Invoke();

    /// <summary>Called by the host (MainForm) when this control's tab is being torn down - e.g. only really relevant on app shutdown, since tabs otherwise stay alive for the app's lifetime.</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _clockRefreshTimer.Stop();

            // Stopped AND disposed - stopping alone still leaves the timer
            // holding a reference to this control through its Tick handler.
            _clockRefreshTimer.Dispose();

            // The hold buttons' timers (25 Oct 2026) - see RaceControlControl.Morph.
            DisposeHolds();

            CancelAutoStart();

            // Before unwiring, so the session's warm-up flag is cleared
            // along with the timer that would have ended it.
            CancelWarmUp();
            UnwireRaceControl();

            // The lap windows are windows of their own, not children of
            // this control - closing the page does not close them.
            CloseLapWindows();

            // Nor is the Broadcast window, which hides rather than closes.
            // It lets go of the row before it goes (BroadcastWindow.Dispose),
            // so the row is this page's to dispose - opened or not.
            _broadcastWindow?.Dispose();
            _broadcastWindow = null;
            _announcerStrip.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>
    /// Pushes new race-control defaults into the live numeric controls -
    /// used when applying a Venue profile. Setting .Value cascades through
    /// each control's existing ValueChanged handler, which is what
    /// actually updates _race and persists to _settings, so this doesn't
    /// need to duplicate that logic.
    /// </summary>
    public void ApplyRaceDefaults(int lapLimit, int timeLimitMinutes, int minLapTimeMs, double streakSlowMultiplier)
    {
        _settings.RaceLapLimit = Math.Clamp(lapLimit, 0, 9999);
        _settings.RaceTimeLimitMinutes = Math.Clamp(timeLimitMinutes, 0, 180);
        _settings.RaceMinLapTimeMs = Math.Clamp(minLapTimeMs, 100, 60000);

        // Venue profiles still carry the old multiplier, so it's converted
        // rather than dropped: 1.5x the last lap is the same tolerance as
        // +50%, which is what the window now asks for.
        _settings.RaceStreakWindowPercent = Math.Clamp((streakSlowMultiplier - 1.0) * 100.0, 1, 200);
        _settings.Save();

        // Venue numbers land in the APP DEFAULT. A class or round format
        // still outranks them, which is right: the venue says what the
        // building needs, the class says how its races are run.
        ApplyEffectiveFormat();
    }

    /// <summary>Raised when Quick Race needs the session dropped back to a plain Race with no program round - MainForm owns the picker.</summary>
    public event Action? QuickRaceSetupRequested;

    /// <summary>
    /// Called by Reset to unbind the race-program round and clear the
    /// session name, as part of the same undo step as the race itself.
    /// Returns the action that puts them back, or null if there was nothing
    /// bound to clear.
    /// </summary>
    /// <remarks>
    /// A hook rather than an event because Reset needs an ANSWER - the undo
    /// action - and an event with several listeners has no single one to
    /// give back. MainForm sets it, because MainForm owns the round picker
    /// and the name box; this page knows only that something out there may
    /// have a binding to let go of.
    /// </remarks>
    public Func<Action?>? ClearRoundBinding { get; set; }

    /// <summary>
    /// Reloaded whenever badges change, so the Badges column on the board
    /// shows the number people just heard announced rather than the one from
    /// when the page was built.
    /// </summary>
    private AchievementStore _achievements = AchievementStore.Load();
}
