namespace HeatCaller;

/// <summary>
/// OBS as the Stream page's buttons use it: requests, the latest snapshot,
/// and a scene switch. ObsLink is the real one; the tests use an ObsLink
/// pointed at the stand-in OBS server.
/// </summary>
internal interface IStreamObs : IObsRequests
{
    ObsStatus Status { get; }

    /// <summary>Asks OBS to show a scene. Never waits and never throws.</summary>
    void SwitchTo(string scene);

    /// <summary>The director asked for the stream to stop, so the stop that follows isn't OBS giving up (bug hunt 30 C2).</summary>
    void StopIsWanted() { }

    /// <summary>
    /// Knocks on OBS again now, even after it refused the password (ObsLink.TryNow,
    /// bug hunt 30 C1). Never waits and never throws.
    /// </summary>
    void TryNow(TimeSpan? keenFor = null) { }
}

/// <summary>
/// What the Stream page's flows say and ask through the window: the Going
/// live card's line, the OBS and YouTube cards' lines, the yes/no
/// questions, the stream key behind Show, and the Test the stream lines.
/// MainForm puts each on the screen; the tests write them down.
/// </summary>
internal interface IStreamNightScreen
{
    void SayLive(string words);

    void SayObs(string words);

    void SayYouTube(string words);

    /// <summary>A yes/no question. True for yes.</summary>
    bool Confirm(string question, string title);

    /// <summary>
    /// Says why a button did nothing, where the director is looking - a box,
    /// not a line further down the page.
    /// WHY (28 Nov 2026, Asher: "the setup buttons for obs summon a pop up
    /// window confirmation. I hit yes and nothing on screen changes"): Set
    /// up OBS refused because OBS was streaming, and said so only in the OBS
    /// card, out of view below the signal path.
    /// </summary>
    void Tell(string words, string title) { }

    /// <summary>Asks for the club's Stream URL and stream key (Use the club's stream key instead). Null when cancelled.</summary>
    (string Server, string Key)? AskForClubStreamKey();

    /// <summary>The key for OBS on a second PC, hidden until Show.</summary>
    void ShowStreamKey(string server, string key);

    void HideStreamKey();

    /// <summary>The Be right back button's words: "Back to the race" while it's on.</summary>
    void ShowBeRightBack(bool on);

    /// <summary>The night's chapters, and whether Copy chapters is needed (Tier 1, or YouTube didn't take them).</summary>
    void SetChapters(string block, bool showCopyButton);

    /// <summary>Test the stream is running (the "YouTube Studio shows the picture" tick shown, unticked) or done (hidden).</summary>
    void ShowTesting(bool on);

    /// <summary>Shows or hides the "YouTube Studio shows the picture" box while a test runs (stream reliability phase 1: hidden when YouTube is asked instead).</summary>
    void ShowStudioTick(bool on) { }

    /// <summary>The director ticked "YouTube Studio shows the picture".</summary>
    bool YouTubeStudioShowsPicture { get; }

    /// <summary>Test the stream's lines so far, and the director's link to Live with the test piece (null before there is one).</summary>
    void ShowTestLines(string lines, string? phoneLink);

    /// <summary>OBS was set up or given a key: look at OBS again on the next tick.</summary>
    void LookAtObsSoon();

    /// <summary>The scene names were filled in: the Race video card reads them again.</summary>
    void VideoFieldsChanged();

    /// <summary>The open piece got its video: ask YouTube and the relay about it on the next pass.</summary>
    void CheckTheLinkSoon();

    /// <summary>The open piece became a test: ask the relay's video/live on the next pass.</summary>
    void AskTheRelaySoon();

    /// <summary>The cameras OBS can see, and the one picked (null: a person has to pick), for the Camera box (one-click plan C2).</summary>
    void ShowCameras(IReadOnlyList<ObsCamera> cameras, ObsCamera? picked) { }

    /// <summary>The upload speed was measured (UploadCheck): the OBS card's box shows it.</summary>
    void ShowUpload(double mbps) { }

    /// <summary>
    /// A step of a long run started, became the person's turn, or stopped
    /// (30 Nov 2026, plans/stream-wait-motion-plan.md): the page's lights,
    /// line and button show it. Said through the same in-order path as SayLive.
    /// </summary>
    void RunStep(StreamRun.Report report) { }

    /// <summary>What Go live or Fix all expects to do, before it starts (StreamRun.PlanFor).</summary>
    void RunPlan(IReadOnlyList<StreamRun.Id> plan) { }
}

/// <summary>Everything the Stream page's flows are worked out from, handed in so the tests can give stand-ins.</summary>
internal sealed class StreamNightParts
{
    public required AppSettings Settings { get; init; }

    /// <summary>The OBS link, or null before Race video built it.</summary>
    public required Func<IStreamObs?> Obs { get; init; }

    public required Func<StreamTonight?> Tonight { get; init; }

    /// <summary>The YouTube calls, or null when this laptop can't sign in.</summary>
    public Func<YouTubeLive?> YouTube { get; init; } = () => null;

    /// <summary>Someone is signed in with YouTube on this laptop (with YouTube above: Tier 2).</summary>
    public Func<bool> SignedIn { get; init; } = () => false;

    /// <summary>Tonight's broadcast plan from the settings as they are now.</summary>
    public required Func<YouTubeNightPlan> Plan { get; init; }

    public Func<IYouTubeNightStore> NightStore { get; init; } = () => new YouTubeNightFile();

    /// <summary>Where tonight's most-watching figure is kept across a restart (bug hunt 32 N7, ViewersPeakNote).</summary>
    public Func<string> PeakNotePath { get; init; } = () => ViewersPeakNote.DefaultPath;

    /// <summary>HeatCaller's scene collection is the one OBS is using (the once-a-minute look).</summary>
    public Func<bool> ObsCollectionCurrent { get; init; } = () => false;

    /// <summary>
    /// Whether HeatCaller's collection in OBS holds everything Set up OBS
    /// makes (the once-a-minute look). True: all there. False: in use with
    /// something missing, or not set up. Null: not known.
    /// WHY (30 Nov 2026, bug hunt 26 #2): "set up" was only the collection's
    /// name, so a Set up OBS that stopped half-way counted as set up.
    /// </summary>
    public Func<bool?> ObsSetUpWhole { get; init; } = () => null;

    /// <summary>The scene for the race's state now: Back to the race goes there.</summary>
    public Func<string> RaceScene { get; init; } = () => ObsSetupPlan.Racing;

    /// <summary>The laptop's address for OBS (true: OBS on this PC), or null with the phone pages server off.</summary>
    public Func<bool, string?> LaptopAddress { get; init; } = _ => null;

    public Func<string?> CameraDeviceId { get; init; } = () => null;

    /// <summary>Tonight's saved races, for the chapters.</summary>
    public Func<IEnumerable<StreamNightFlow.SavedRace>> Races { get; init; } = () => [];

    /// <summary>What the laptop's own check found for a video id.</summary>
    public Func<string, StreamChain.VideoCheck> LinkCheck { get; init; } = _ => StreamChain.VideoCheck.NotAsked;

    /// <summary>The video the relay's video/live last answered, or null.</summary>
    public Func<string?> RelayLiveVideo { get; init; } = () => null;

    /// <summary>Whether the laptop's web server answers a page (a path without the leading slash), as OBS would ask it.</summary>
    public Func<string, CancellationToken, Task<bool>> PageAnswers { get; init; } = (_, _) => Task.FromResult(false);

    public Func<DateTime> UtcNow { get; init; } = () => DateTime.UtcNow;

    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = (wait, token) => Task.Delay(wait, token);

    /// <summary>Onto the window's thread: YouTube's WentLive and Changed fire on whatever thread asked.</summary>
    public Action<Action> Post { get; init; } = action => action();

    // --- One click (29 Nov 2026, plans/one-click-stream-plan.md) ---

    /// <summary>OBS is meant to be on this laptop (the OBS card's address), connected or not.</summary>
    public Func<bool> ObsOnThisPc { get; init; } = () => true;

    /// <summary>Starts the phone pages server; true when it's running after.</summary>
    public Func<bool> StartServer { get; init; } = () => false;

    /// <summary>
    /// The phone pages server is running. WHY (30 Nov 2026, bug hunt 26
    /// #23): LaptopAddress can now be null with the server running, when OBS
    /// is on another PC and the laptop has no address that PC can reach, and
    /// that is not "the server is off".
    /// </summary>
    public Func<bool> ServerRunning { get; init; } = () => false;

    /// <summary>
    /// With OBS on another PC: what Windows has that decides whether that PC
    /// can reach this laptop's graphics and sound (NetworkReach), as last
    /// read - cheap, for words and plans; null when it isn't known (1 Dec 2026).
    /// </summary>
    public Func<NetworkReach.Snapshot?> Reach { get; init; } = () => null;

    /// <summary>
    /// The same, read from Windows now, off the window's thread, for a step
    /// that acts on it. WHY (1 Dec 2026, the build's lookback): reading a few
    /// hundred firewall rules took most of a second, and the flows read them
    /// on the window's thread, several times a press and every two seconds
    /// through Test the stream.
    /// </summary>
    public Func<CancellationToken, Task<NetworkReach.Snapshot?>> ReadReach { get; init; } = _ => Task.FromResult<NetworkReach.Snapshot?>(null);

    /// <summary>
    /// Makes what is missing (one administrator prompt), opens the server to
    /// other devices if it ran for this laptop only, and reads Windows again,
    /// so Reach is fresh after (1 Dec 2026).
    /// </summary>
    public Func<NetworkSetup.Parts, CancellationToken, Task<NetworkSetup.Result>> LetObsPcIn { get; init; } =
        (_, _) => Task.FromResult(new NetworkSetup.Result(false, "HeatCaller can't change Windows' settings here."));

    /// <summary>When the OBS PC last asked this laptop's server for anything, or null (WebServerService.LastAskedFrom).</summary>
    public Func<DateTime?> ObsPcAskedUtc { get; init; } = () => null;

    /// <summary>Starts OBS on this laptop and waits for it to answer: null once connected, else the words saying why not.</summary>
    public Func<CancellationToken, Task<string?>> StartObs { get; init; } = _ => Task.FromResult<string?>("HeatCaller can't start OBS here.");

    /// <summary>Whether the internet is there (NetCheck): asked before YouTube.</summary>
    public Func<CancellationToken, Task<NetCheck.Result>> Online { get; init; } = _ => Task.FromResult(NetCheck.Result.Online);

    /// <summary>Measures the upload in Mbps (UploadCheck), or null when it couldn't.</summary>
    public Func<CancellationToken, Task<double?>> MeasureUpload { get; init; } = _ => Task.FromResult<double?>(null);

    /// <summary>The VPN the laptop's internet goes through, or null (VpnCheck.Now; stream reliability phase 4).</summary>
    public Func<string?> Vpn { get; init; } = () => null;
}

/// <summary>
/// THE STREAM PAGE'S BUTTONS, AS FLOWS (28 Nov 2026, stream setup plan
/// S3-S7, S11 and P8, asked for by Asher: Go live, Stop, Be right back,
/// Test the stream, Set up OBS and Use the club's stream key instead had
/// never run, not even against fakes).
/// WHY: they lived in MainForm, so only the pure rules under them
/// (StreamWiring, ObsSetupPlan, YouTubeNight.Due) were tested - the order
/// of the calls, what reached OBS and YouTube, and the words said were not.
/// Each flow is here now with everything it touches handed in, and
/// StreamSetupFlowTests runs each end to end against the stand-in OBS
/// server and the pretend Google. MainForm only presses the buttons.
///
/// Called on the window's thread: every await comes back to it (no
/// ConfigureAwait(false)), so the screen is only touched there; the
/// network work is run off it.
/// </summary>
internal sealed class StreamNightFlow
{
    /// <summary>One of tonight's saved races, for the chapters.</summary>
    internal sealed record SavedRace(string Id, string Label, DateTime StartedAtUtc);

    private readonly StreamNightParts _p;
    private readonly IStreamNightScreen _screen;
    private YouTubeNight? _night;
    private string _planKey = string.Empty;
    private string _nightId = string.Empty;

    // Bug hunt 26 #13: the race night _night was made for. Not _nightId,
    // which the page's tick moves on at 6am before NightFor is next asked.
    private string _nightMadeFor = string.Empty;

    // Bug hunt 26 #20: when YouTube's allowance was first seen to be gone
    // (within a second of it going: the page's tick looks). Null while it
    // isn't gone. Only touched on the window's thread.
    private DateTime? _quotaGoneSeenUtc;

    // Bug hunt 26 #21: when Set up OBS last finished, and what the look said
    // about OBS at that moment (SetUpThisRun).
    private DateTime? _setUpDoneUtc;
    private bool? _wholeAtSetUp;
    private string _keyShownForStream = string.Empty;
    private volatile bool _testing;

    // Bug hunt 29 #Y8: ends the running Test the stream, and its end (after its tidy-up). Window's thread only.
    private CancellationTokenSource? _testStop;
    private Task _testDone = Task.CompletedTask;

    // Bug hunt 32 N4: the running test asked OBS to start its own stream
    // (so whatever OBS sends is the test's), and when the test began.
    private volatile bool _testOwnStream;
    private DateTime _testBegan;

    // Bug hunt 32 lookback NL2: the running test went ahead without YouTube
    // saying tonight's broadcast had let go of the stream ("Test anyway?", or
    // signed out with tonight's broadcast saved), so it may have put it on air.
    private volatile bool _testUnchecked;
    private (string NightId, int Peak) _peak = (string.Empty, 0);

    // Bug hunt 25 #12, #16: the video this laptop's own Stop ended, and the
    // one YouTube ended by itself. Only touched on the window's thread.
    private string? _stoppedVideo;
    private string? _endedVideo;

    // Bug hunt 25 #44, lookback: whether OBS was streaming at the last
    // YouTube tick. Only touched in TickYouTubeAsync, one call at a time.
    private bool _obsWasSending;

    public StreamNightFlow(StreamNightParts parts, IStreamNightScreen screen)
    {
        _p = parts;
        _screen = screen;

        // WHY (1 Dec 2026, bug hunt 32 N7): the peak was kept in memory only,
        // so a restart mid-stream started it again from 0, and one after Stop
        // left none: the sponsor report and the closing checklist undercounted
        // the night or left the viewers out. Read back from its note.
        _peak = ViewersPeakNote.Read(_p.PeakNotePath());
    }

    private AppSettings S => _p.Settings;

    /// <summary>What the Going live card says now.</summary>
    public string LiveWords { get; private set; } = string.Empty;

    /// <summary>OBS is held on Be right back: the race's own scene switches wait (MainForm.Video).</summary>
    public bool BeRightBack { get; private set; }

    /// <summary>Test the stream is running: the relay is asked every 5 s instead of 30.</summary>
    public bool Testing => _testing;

    /// <summary>
    /// Stop now would only end Test the stream (bug hunt 32 N4, N5): a test
    /// runs and nothing of tonight's does - OBS sends only the test's own
    /// stream (or nothing), no piece was open before the test began, and
    /// nothing of tonight's or yesterday's is going out on YouTube. The
    /// Stream page reads it before Stop, so no Stream ended line follows.
    /// </summary>
    public bool StopEndsOnlyTheTest =>
        StreamNightRules.StopEndsOnlyTheTest(
            _testStop is not null,
            _testOwnStream,
            _p.Obs()?.Status.Streaming == true,
            _p.Tonight()?.Pieces.Any(piece => piece.EndedUtc is null && piece.StartedUtc < _testBegan) == true,
            _night?.State,
            YesterdaysStillLive);

    /// <summary>When Test the stream last passed, for Ready to race's stream line.</summary>
    public DateTime? TestedUtc { get; private set; }

    /// <summary>
    /// Forgets that Test the stream passed (the temporary Start the setup
    /// again, 3 Dec 2026 lookback): while it was set, the Stream page ticked
    /// the guide's last step again on its next second, and Ready to race
    /// still said the stream was tested.
    /// </summary>
    public void ForgetTest() => TestedUtc = null;

    /// <summary>Tonight's broadcast object, or null before one was needed.</summary>
    public YouTubeNight? Night => _night;

    /// <summary>
    /// Tonight's peak viewers for the sponsor report and the closing
    /// checklist (S5.17), or null when not signed in, not tonight's, or none.
    /// </summary>
    public int? PeakViewersTonight(DateTime nowLocal) =>
        StreamWiring.PeakToSay(TierTwo, _peak, YouTubeNightPlan.NightIdFor(nowLocal));

    /// <summary>Signed in with YouTube on this laptop: Tier 2.</summary>
    public bool TierTwo => _p.YouTube() is not null && _p.SignedIn();

    /// <summary>Tonight's broadcast is on its way or live: the channel and the sign-in mustn't change under it.</summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 30 N1): a night left saying the allowance is
    /// gone (HeatCaller restarted mid-stream while it was) counted as not
    /// busy, so Sign out, Switch channel and saving the Advanced sign-in
    /// details were let through with the stream still going out, and each
    /// dropped tonight's broadcast: Stop then never ended it on YouTube.
    /// </remarks>
    public bool YouTubeBusy => StreamNightRules.YouTubeBusyFor(_night?.State, _p.Tonight()?.Live == true);

    /// <summary>Waiting for live or live: the one-second tick asks YouTube what's owed.</summary>
    public bool YouTubeWatching => _night is { State: YouTubeNightState.WaitingForLive or YouTubeNightState.Live };

    /// <summary>The quality Set up OBS gives OBS: the club's pick, or from the upload speed.</summary>
    public StreamQualityChoice? PickedQuality() =>
        StreamWiring.QualityFor(S.StreamQualityName, S.StreamUploadMbps, gpuEncoder: false);

    public void SayLive(string words)
    {
        LiveWords = words;
        _screen.SayLive(words);
    }

    public void SetBeRightBack(bool on)
    {
        BeRightBack = on;
        _screen.ShowBeRightBack(on);

        if (on)
        {
            TopTailWanted = ObsSetupPlan.BeRightBack;
        }
        else if (TopTailWanted == ObsSetupPlan.BeRightBack)
        {
            TopTailWanted = string.Empty;
        }
    }

    /// <summary>
    /// The opening or closing scene the night wants on OBS now (Starting
    /// soon, Be right back, That's it for tonight), or empty for the race's
    /// own scenes.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 27 lookback): a scene sent into a dead link
    /// was put back on reconnect exactly as it was, even when the night had
    /// moved on without asking OBS again - Go live and Stop only switch OBS
    /// while the link is up. So Be right back came back after Stop (with
    /// HeatCaller showing it off), and That's it for tonight opened the next
    /// Go live's stream. The reconnect now asks for what this says
    /// (ObsLink.SceneAfterReconnect), set whether or not OBS was reachable.
    /// WHY (1 Dec 2026, bug hunt 29 C1, lookback): That's it for tonight
    /// stayed wanted until a race scene was sent, so with HeatCaller left
    /// open overnight the next race night still wanted last night's closing
    /// card: a link drop before OBS confirmed the switch to Starting soon
    /// put That's it for tonight back on reconnect. Only Starting soon and
    /// Be right back carry past 6am (StreamNightRules.TopTailStillWanted).
    /// </remarks>
    public string TopTailWanted
    {
        get => StreamNightRules.TopTailStillWanted(_topTailWanted, _topTailNight, StreamTonight.NightOf(_p.UtcNow()));
        private set
        {
            _topTailWanted = value;
            _topTailNight = StreamTonight.NightOf(_p.UtcNow());
        }
    }

    private string _topTailWanted = string.Empty;
    private DateTime _topTailNight;

    /// <summary>
    /// A race scene was sent to OBS: Starting soon and That's it for tonight
    /// are over, as OBS has just left them. Be right back stays until its own press.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 flow-2): only Starting soon was let go.
    /// After Stop, the race's own scene switches carry on moving OBS off That's
    /// it for tonight, but the night still "wanted" it, so a later stream
    /// started from OBS's own Start Streaming got the closing card put back
    /// over the racing on any OBS reconnect.
    /// </remarks>
    public void RaceSceneAsked()
    {
        TopTailWanted = StreamNightRules.TopTailAfterRaceScene(TopTailWanted);
    }

    /// <summary>
    /// The director picked a scene with What people see's buttons (Be right
    /// back goes through SetBeRightBack, not here).
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 flow-2): the scene buttons switched OBS
    /// without telling the night. Starting soon stayed "wanted" all night
    /// after Go live (with automatic switching off, nothing else cleared it),
    /// so a Racing press lost while the link to OBS was dropping was made up
    /// as Starting soon on reconnect, and viewers watched the card through
    /// the race. A Starting soon picked by hand and lost was made up as the
    /// race's scene, or nothing.
    /// </remarks>
    public void SceneAskedByHand(string scene)
    {
        TopTailWanted = StreamNightRules.TopTailAfterHandPick(TopTailWanted, scene);
    }

    /// <summary>A new sign-in, a sign-out or new sign-in details: tonight's broadcast object is made again.</summary>
    public void ForgetNight()
    {
        _night = null;
        _planKey = string.Empty;
    }

    /// <summary>The OBS link when it's connected; otherwise says so on the OBS card and gives null.</summary>
    public IStreamObs? ConnectedObs()
    {
        if (!S.VideoEnabled)
        {
            Refuse("Turn on race video first: press Turn it on at the top of the Stream page.");
            return null;
        }

        if (_p.Obs() is not { Status.Connected: true } obs)
        {
            Refuse("OBS isn't connected. Open OBS, and say where it is in the Camera and OBS row.");
            return null;
        }

        return obs;
    }

    /// <summary>Why a button can't go on: on the OBS card, and in a box so it's seen (28 Nov 2026, Asher's first try).</summary>
    private void Refuse(string words)
    {
        _refusedWith = words;
        StepStopped(words);
        _screen.SayObs(words);
        _screen.Tell(words, "Stream");
    }

    // ---------------------------------------------------------------- YouTube's night

    /// <summary>
    /// Tonight's broadcast object, made again when the plan changed (the
    /// club's stream id, latency, privacy, made for kids, or a new race
    /// night) - but never in the middle of going live. A new night starts
    /// the quota guard again (one a night).
    /// WHY (28 Nov 2026, stream setup plan S5.3): YouTubeNight takes its
    /// plan when it's made, so one made before the club's stream existed
    /// could never bind it.
    /// </summary>
    public YouTubeNight? NightFor()
    {
        if (_p.YouTube() is not { } api)
        {
            return null;
        }

        var plan = _p.Plan();
        // WHY (30 Nov 2026, bug hunt 26 #1): the signed-in channel was not in
        // the key, so a night object made before the channel was read kept
        // an empty channel id for good, and a record saved under another
        // channel could not be told apart. (While going live or live it is
        // still never swapped: KeepsTheNight below.)
        var key = string.Join("|", plan.NightId, plan.StreamId, plan.Privacy, plan.MadeForKids, plan.Latency, plan.Title, plan.ChannelId);

        // WHY (30 Nov 2026, bug hunt 26 #13): a night on its way or live was
        // kept whatever had changed, the race night included. Go live pressed
        // with OBS never started, no Stop, and HeatCaller left open: the next
        // race night's Go live was answered "already on its way" by last
        // night's object, and OBS took last night's broadcast live under last
        // night's title. Now it is kept through a change of plan only on the
        // race night it was made for - or while a piece of its stream is
        // still open, as Stop and the chapters need it then.
        //
        // WHY (30 Nov 2026, bug hunt 26 #13, lookback): that let a Live night
        // go the moment its piece ended after 6am. OBS's stream stopped for
        // a moment, the director pressed Go live, and a new object took the
        // same broadcast and "went live" again: a second piece was opened
        // at the first one's end with the same video, never joined back,
        // and every later race's Watch button opened early by the length of
        // the first piece. A Live night is now also kept while the piece
        // that just ended still carries its video
        // (StreamNightRules.EndedPieceStillCarries), so Go live carries on
        // in the same broadcast and the piece is joined back.
        if (_night is { } current
            && StreamNightRules.KeepsTheNight(
                key == _planKey, current.State, plan.NightId == _nightMadeFor, _p.Tonight()?.Live == true,
                StreamNightRules.EndedPieceStillCarries(_p.Tonight()?.Pieces, current.VideoId, current.ActualStartLaptopUtc, _p.UtcNow())))
        {
            // Bug hunt 29 lookback: kept through a change of Who can watch, it follows it (before a Go live checks the broadcast).
            KeptNightFollowsTheClub();
            return current;
        }

        StreamNightRules.NewNightStartsTheGuard(ref _nightId, ref _quotaGoneSeenUtc, plan.NightId, _p.UtcNow(), api.Http.Guard);

        var night = new YouTubeNight(api, _p.NightStore(), plan);

        // Both fire while the night holds its lock, on whatever thread
        // called it: only hand over to the window's thread here.
        night.WentLive += () => _p.Post(() => OnYouTubeWentLive(night));
        night.Changed += () => _p.Post(() =>
        {
            // S5.17: kept here, for the race night, so a broadcast object made
            // again (a new sign-in, a changed setting) doesn't lose it.
            var peak = StreamWiring.KeepPeak(_peak, plan.NightId, night.PeakViewers);

            // Bug hunt 32 N7: kept on disk whenever it rises, so a restart keeps it.
            if (peak != _peak)
            {
                _peak = peak;
                ViewersPeakNote.Write(_p.PeakNotePath(), peak);
            }

            if (night.Words is { Length: > 0 } w && ReferenceEquals(night, _night))
            {
                _screen.SayYouTube(w);

                // WHY (30 Nov 2026, bug hunt 26 #12, lookback): found after a
                // restart, nothing was pressed, so this is the only place it
                // is said. On the Going live card too, where Stop is.
                if (w == YouTubeWords.YesterdaysStillLive && LiveWords != w)
                {
                    SayLive(w);
                }
                else if (StreamNightRules.LiveWordsOnceEnded(LiveWords, w) is { } ended)
                {
                    // Bug hunt 32 lookback NL1: Stop's promise to end it, kept.
                    SayLive(ended);
                }
            }
        });
        _night = night;
        _planKey = key;
        _nightMadeFor = plan.NightId;
        _planMadeWith = plan;
        _planSeen = plan;
        return night;
    }

    /// <summary>
    /// What the YouTube card says when YouTube's day has turned and a used-up allowance is let go.
    /// WHY (30 Nov 2026, bug hunt 26 #20): it said "It's a new race night",
    /// which is not when YouTube's allowance comes back (for a club in
    /// Australia that is about 6pm, in the middle of the race night).
    /// </summary>
    internal const string NewNightWords = "YouTube's day has started again, so HeatCaller can ask YouTube again.";

    /// <summary>
    /// The Stream page's one-second tick: YouTube's allowance is started
    /// again once YouTube's own day has turned (StreamNightRules.
    /// NewNightStartsTheGuard), and a broadcast object left saying the
    /// allowance is gone is then let go.
    /// WHY (29 Nov 2026, bug hunt 25 #43): the allowance was only started
    /// again inside Go live (and NightFor). With HeatCaller left open from a
    /// night it ran out, the YouTube row stayed amber with "too many requests
    /// today" and the background watch skipped its calls the whole next night,
    /// until Go live was pressed. Only on the window's thread, as NightFor.
    /// </summary>
    public void NewNightStartsAgain(DateTime nowLocal)
    {
        if (_p.YouTube() is not { } api)
        {
            return;
        }

        StreamNightRules.NewNightStartsTheGuard(ref _nightId, ref _quotaGoneSeenUtc, YouTubeNightPlan.NightIdFor(nowLocal), _p.UtcNow(), api.Http.Guard);

        if (StreamNightRules.LetsGoOfTheNight(_night?.State, api.Http.Guard.QuotaGone, _p.Tonight()?.Live == true))
        {
            // NightFor makes tonight's when it is next needed.
            _night = null;
            _planKey = string.Empty;
            _screen.SayYouTube(NewNightWords);
        }

        KeptNightFollowsTheClub();
    }

    // Bug hunt 29 lookback: the plan the night was made with, and the one
    // whose change was last dealt with (KeptNightFollowsTheClub). Window's thread only.
    private YouTubeNightPlan? _planMadeWith;
    private YouTubeNightPlan? _planSeen;
    private bool _following;

    /// <summary>
    /// The club changed Who can watch, Made for kids or the latency while
    /// tonight's night is kept through it (on its way or live): the new Who
    /// can watch goes to tonight's broadcast (YouTubeNight.FollowPrivacyAsync),
    /// and a changed Made for kids or latency is said as being for the next
    /// stream. On the page's tick, and whenever the night is asked for.
    /// WHY (1 Dec 2026, bug hunt 29 lookback): a kept night held the plan it
    /// was made with. Unlisted picked once live, because juniors were seen
    /// on the grid, never reached YouTube and nothing said so, though the
    /// box could still be changed.
    /// </summary>
    private void KeptNightFollowsTheClub()
    {
        if (_following || _night is not { } night || _planMadeWith is not { } madeWith || _p.YouTube() is null
            || night.State is not (YouTubeNightState.Preparing or YouTubeNightState.WaitingForLive or YouTubeNightState.Live))
        {
            return;
        }

        var plan = _p.Plan();
        var change = StreamNightRules.KeptNightChangeFor(madeWith, _planSeen ?? madeWith, plan);
        _planSeen = plan;

        if (!change.Any)
        {
            return;
        }

        if (change.Privacy)
        {
            // At once, on this thread: a Go live pressed now checks the broadcast against the new choice.
            night.UsePrivacy(plan.Privacy);
        }

        _following = true;
        _ = FollowAsync(night, plan, change);
    }

    private async Task FollowAsync(YouTubeNight night, YouTubeNightPlan plan, StreamNightRules.KeptNightChange change)
    {
        var said = new List<string>();

        try
        {
            if (change.Privacy && await Task.Run(() => night.FollowPrivacyAsync(plan.Privacy, CancellationToken.None)) is { } words)
            {
                said.Add(words);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            // Nothing sent: the next change tries again.
        }
        finally
        {
            _following = false;
        }

        if (change.KidsForNextStream)
        {
            said.Add(YouTubeWords.MadeForKidsForNextStream(plan.MadeForKids));
        }

        if (change.LatencyForNextStream)
        {
            said.Add(YouTubeWords.LatencyForNextStream(plan.Latency));
        }

        if (said.Count > 0 && ReferenceEquals(night, _night))
        {
            _screen.SayYouTube(string.Join(" ", said));
        }
    }

    /// <summary>S5.4: YouTube is live - the piece takes its video and YouTube's own start.</summary>
    private void OnYouTubeWentLive(YouTubeNight night)
    {
        if (!ReferenceEquals(night, _night) || night.VideoId is not { } video)
        {
            return;
        }

        if ((night.ActualStartLaptopUtc ?? night.ActualStartUtc) is { } since)
        {
            _p.Tonight()?.FromYouTube(video, since, _p.UtcNow());
            _screen.CheckTheLinkSoon();

            // WHY (30 Nov 2026, bug hunt 26 #12, lookback): a bare time. A
            // stream taken up again after midnight, or after a restart the
            // next morning, said "since 11:40 PM" as if that were today.
            SayLive($"YouTube is live, since {StreamNightRules.SinceWords(since.ToLocalTime(), _p.UtcNow().ToLocalTime())}. Races line up from YouTube's own start.");
        }
    }

    /// <summary>
    /// YouTube is still live with a broadcast left on since yesterday, which
    /// was not taken as tonight's (bug hunt 26 #12, lookback). The page says
    /// "Press Stop to end it", so Stop has to be there to press while this
    /// is true, whether or not OBS is streaming or a piece is open.
    /// </summary>
    public bool YesterdaysStillLive => _night?.Yesterdays is not null;

    /// <summary>What YouTube is owed now (YouTubeNight.Due decides), while waiting for live or live.</summary>
    public async Task TickYouTubeAsync(CancellationToken token)
    {
        if (_night is not { State: YouTubeNightState.WaitingForLive or YouTubeNightState.Live } night)
        {
            return;
        }

        // WHY (29 Nov 2026, bug hunt 25 #44, lookback): after a long wait
        // "is it live yet?" is asked only once a minute, then every five. OBS
        // started by hand that late went unseen for that long. When OBS is
        // seen to begin streaming while the night waits, the quick asking
        // starts again (YouTubeNight.ObsStartedSendingAsync).
        var sending = _p.Obs() is { Status: { Connected: true, Streaming: true } };

        if (!sending)
        {
            _obsWasSending = false;
        }
        // WHY (3 Dec 2026, stream reliability phase 2): with OBS already
        // streaming when Go live was pressed (the night it hung), OBS was
        // never seen to "begin", so the night never knew it was sending and
        // never looked at the club's stream. A wait that isn't watching it yet
        // is told too.
        else if (!_obsWasSending || (night.State == YouTubeNightState.WaitingForLive && !night.WatchesTheStream))
        {
            _obsWasSending = night.State != YouTubeNightState.WaitingForLive || await night.ObsStartedSendingAsync(token);
        }

        await night.TickAsync(token);

        // Bug hunt 25 #16: looked at here, off the window's thread (the pieces
        // are safe to read from any), and only handed over when there is
        // something to do.
        if (night is { State: YouTubeNightState.Live, VideoId: { } video }
            && _p.Tonight() is { } tonight && StreamTonight.SameBroadcastCarriesOn(tonight.Pieces, video))
        {
            _p.Post(() => CarryOnInTheSameBroadcast(night));
        }
    }

    /// <summary>
    /// WHY (29 Nov 2026, bug hunt 25 #16): OBS's stream stopped and started
    /// again while tonight's YouTube broadcast stayed live (a wrong click, or
    /// OBS restarted inside a minute). The piece ended and a new one opened
    /// with no video, and nothing ever gave it one: a piece's video is set
    /// only when YouTube goes live, and it was live already. Phones lost
    /// Watch live and every later race had no Watch button until HeatCaller
    /// was restarted. Now the stream carries on as the piece it was
    /// (StreamTonight.JoinBackOnto). Never for a broadcast that has ended -
    /// by Stop here, or by YouTube - or while Test the stream runs.
    /// </summary>
    private void CarryOnInTheSameBroadcast(YouTubeNight night)
    {
        if (!ReferenceEquals(night, _night) || _testing
            || night is not { State: YouTubeNightState.Live, VideoId: { } video }
            || video == _stoppedVideo || video == _endedVideo)
        {
            return;
        }

        if (_p.Tonight()?.JoinBackOnto(video) == true)
        {
            _screen.CheckTheLinkSoon();
            SayLive("OBS is streaming again inside the same YouTube broadcast, so tonight's stream carries on as one piece.");
        }
    }

    /// <summary>
    /// YouTube ended <paramref name="video"/> by itself (the Stream page's
    /// once-a-minute look): an empty piece opened after it is never joined
    /// back onto it (bug hunt 25 #16).
    /// </summary>
    public void NoteYouTubeEnded(string video)
    {
        _endedVideo = video;

        // Bug hunt 29 #Y4: its chapters are owed. Written once the piece has
        // ended: the caller ends it straight after this, so it is posted.
        if (ChapterVideo.Of(_night) is { } ended && ended.VideoId == video)
        {
            _chaptersOwed = ended;
            _p.Post(() => _ = WriteOwedChaptersAsync(CancellationToken.None));
        }
    }

    /// <summary>
    /// Whether this laptop's own Stop ended <paramref name="video"/>, or is
    /// ending it now (bug hunt 25 #12): that is not YouTube ending tonight's
    /// broadcast unasked.
    /// </summary>
    public bool StoppedHere(string video) => video.Length > 0 && video == _stoppedVideo;

    // ---------------------------------------------------------------- Set up OBS (S3)

    /// <summary>
    /// Set up OBS (S3): asks first, then runs ObsSetup with a line a step.
    /// Refused while streaming (ObsSetupPlan.Build): changing the collection
    /// or the video settings live drops the stream.
    /// </summary>
    /// <summary>Asked when Set up OBS is pressed while a piece of tonight's stream is out on YouTube (phase 3).</summary>
    internal const string SetUpStopsLiveQuestion =
        "OBS is streaming tonight's race to YouTube. Setting up OBS stops the stream for about a minute. Stop it and set up OBS?";

    /// <summary>Said as Set up OBS stops a stream nobody is watching (phase 3).</summary>
    internal const string SetUpStopsStrayWords = "OBS was streaming, but not tonight's race on YouTube. Stopping it to set up OBS...";

    /// <summary>Said when OBS didn't stop.</summary>
    internal const string SetUpCouldNotStop = "OBS is streaming and didn't stop. Stop the stream in OBS, then press Set up OBS again.";

    /// <param name="mayStopStream">
    /// Pressed by the director (the button, the guide's step): an OBS that is
    /// streaming is stopped first, asking when tonight's stream is out
    /// (stream reliability phase 3). Go live never stops it this way.
    /// </param>
    public async Task<bool> SetUpObsAsync(bool askFirst, CancellationToken token, StreamQualityChoice? quality = null, bool mayStopStream = false)
    {
        // WHY (30 Nov 2026, bug hunt 26 #23, lookback): a Set up OBS that was
        // refused before it began left "what the last Set up OBS ended on"
        // as it was, so Go live quoted the run before: "Set up OBS didn't
        // finish: OBS is set up for HeatCaller." Each run now starts with
        // nothing said, and a refusal is kept as what this run was refused
        // with (LastSetUpRefusal).
        LastSetUpWords = string.Empty;
        LastSetUpRefusal = string.Empty;
        _refusedWith = string.Empty;

        if (ConnectedObs() is not { } obs)
        {
            LastSetUpRefusal = _refusedWith;
            return false;
        }

        var samePc = obs.ObsIsThisPc;

        // 1 Dec 2026 (NetworkReach): OBS on another PC is given this laptop's
        // address for the graphics and sound, so Windows must let it in
        // first. Not while OBS streams or records: Set up OBS is refused then
        // anyway (below), and a prompt for a press that does nothing is noise.
        if (!samePc && !obs.Status.Streaming && !obs.Status.Recording && await LetObsPcInAsync(token) is { } keptOut)
        {
            Refuse(keptOut);
            LastSetUpRefusal = _refusedWith;
            return false;
        }

        if (_p.LaptopAddress(samePc) is not { } laptop)
        {
            // WHY (30 Nov 2026, bug hunt 26 #23): with OBS on another PC there
            // can be no address to give it while the server is running, and
            // "Start the phone pages server" was then untrue.
            Refuse(StreamNightRules.NoAddressToGive(samePc, _p.ServerRunning(), null)
                ? StreamNightRules.NoAddressForObsPc
                : "Start the phone pages server on Local Screens first, so OBS has HeatCaller's graphics to show.");
            LastSetUpRefusal = _refusedWith;
            return false;
        }

        // WHY (3 Dec 2026, plans/stream-reliability-plan.md phase 3, F4; Asher:
        // "first it hanged on setup on obs (obs was open and streaming)"): Set
        // up OBS refused whenever OBS was streaming, even a test of HeatCaller's
        // own or a stream started in OBS that nobody was watching, and the
        // guide's step stayed undone. A press now stops a stream that isn't
        // tonight's and carries on, and asks before stopping one that is.
        if (mayStopStream && obs.Status.Streaming)
        {
            var tonightsOut = _p.Tonight()?.Pieces.LastOrDefault() is { EndedUtc: null, Test: false, VideoId.Length: > 0 };

            if (tonightsOut && !_screen.Confirm(SetUpStopsLiveQuestion, "Set up OBS"))
            {
                return false;
            }

            _screen.SayObs(tonightsOut ? "Stopping the stream to set up OBS..." : SetUpStopsStrayWords);
            StreamJournal.Note(tonightsOut ? "Set up OBS stops tonight's stream (asked)." : "Set up OBS stops a stream that isn't tonight's.");
            await Task.Run(() => ObsSetup.StopStreamAsync(obs, token), token);

            for (var i = 0; i < 20 && obs.Status.Streaming; i++)
            {
                await _p.Delay(TimeSpan.FromMilliseconds(500), token);
            }

            if (obs.Status.Streaming)
            {
                Refuse(SetUpCouldNotStop);
                LastSetUpRefusal = _refusedWith;
                return false;
            }

            // WHY (3 Dec 2026, phase 3 lookback): a recording HeatCaller
            // started with the stream ("Record on this PC too") is stopped
            // just after the stream, so OBS still read as recording here and
            // the check below refused. A few seconds are given for it to stop;
            // the club's own recording still refuses, as before.
            for (var i = 0; i < 10 && obs.Status.Recording; i++)
            {
                await _p.Delay(TimeSpan.FromMilliseconds(500), token);
            }

            // Asked once already: the question below would be a second one.
            askFirst = askFirst && !tonightsOut;
        }

        // Asked before the question, not after the yes: OBS can't be set up mid-stream.
        if (obs.Status.Streaming || obs.Status.Recording)
        {
            Refuse(obs.Status.Streaming
                ? "OBS is streaming, so HeatCaller can't change its scenes now. Stop the stream in OBS, then press Set up OBS again."
                : "OBS is recording, so HeatCaller can't change its scenes now. Stop the recording in OBS, then press Set up OBS again.");
            LastSetUpRefusal = _refusedWith;
            return false;
        }

        if (askFirst && !_screen.Confirm(
                "Set up OBS for HeatCaller? This adds a HeatCaller scene collection; your own scenes stay as they are.",
                "Set up OBS"))
        {
            return false;
        }

        // WHY (29 Nov 2026, Asher: "I'm not seeing the video feed in obs"): a
        // blank Camera box made a camera source with no camera. The box's
        // pick, else the saved camera; and the camera source is filled after
        // (FillCameraAsync) if it's still empty.
        // The auto speed check (29 Nov 2026): measured first when nothing else sets the quality.
        if (quality is null)
        {
            await MeasureUploadIfNeededAsync(_screen.SayObs, token);
        }

        // Set up OBS itself starts now, after any measure (plans/stream-wait-motion-plan.md).
        Step(StreamRun.Id.SetUpObs);

        var camera = _p.CameraDeviceId() is { Length: > 0 } boxed ? boxed
            : S.StreamCameraDeviceId is { Length: > 0 } saved ? saved
            : null;

        // WHY (30 Nov 2026, bug hunt 26 #4): the camera in the box or saved
        // from an earlier night was written into OBS whether or not OBS still
        // had it - unplugged, in another USB port, or left behind when OBS
        // moved PCs - so viewers got the graphics on black. A camera OBS's
        // list, when it was read, does not hold is not written back; the
        // camera source is then filled after (FillCameraAsync). A list that
        // was not read says nothing against the camera.
        if (camera is not null)
        {
            var listed = await Task.Run(() => ObsSetup.CameraListAsync(obs, token), token);
            camera = StreamNightRules.CameraToWriteBack(_p.CameraDeviceId(), S.StreamCameraDeviceId, listed);
        }

        var choices = SetupChoices(samePc, laptop, camera, _p.Tonight()?.Live == true, quality ?? PickedQuality(), S.StreamMixEnabled, S.StreamOverlayId);

        var lines = new List<string>();
        _screen.SayObs("Setting up OBS...");
        // WHY (28 Nov 2026, the build's look-back): Progress<T> posts each step
        // to the thread pool, so a step's "done" could land after the
        // summary - the page ended on "Show Starting soon: done." under
        // "OBS is set up for HeatCaller." Said in order, as it happens.
        //
        // WHY (29 Nov 2026, bug hunt 25 #40): that put each step's line on
        // the OBS card from the thread-pool thread ObsSetup runs on - the
        // label's text and its layout changed off the window's thread, which
        // WinForms throws on under a debugger and can draw wrongly without
        // one. Each line is handed to the window's thread now. They still
        // arrive in order, and each reads the lines as they stand when it
        // runs, so one arriving late can't put an old step under the summary.
        var progress = new InOrderProgress<ObsStepResult>(step =>
        {
            lock (lines)
            {
                lines.Add(step.Words);
            }

            _p.Post(() =>
            {
                string said;

                lock (lines)
                {
                    said = string.Join(Environment.NewLine, lines.TakeLast(8));
                }

                _screen.SayObs(said);
            });
        });

        var report = await Task.Run(() => ObsSetup.RunAsync(obs, choices, progress, token), token);

        lock (lines)
        {
            lines.Add(report.Words);
            _screen.SayObs(string.Join(Environment.NewLine, lines.TakeLast(8)));
        }

        if (!report.Done)
        {
            _screen.Tell(report.Words, "Set up OBS");
        }

        LastSetUpWords = report.Words;

        if (report.Done)
        {
            StreamWiring.FillSceneNames(S, report.Scenes);
            S.Save();
            _wholeAtSetUp = _p.ObsSetUpWhole();
            _setUpDoneUtc = _p.UtcNow();
            _screen.VideoFieldsChanged();
            _screen.LookAtObsSoon();

            if (await FillCameraAsync(obs, token) is { } doubt)
            {
                lock (lines)
                {
                    lines.Add(doubt);
                    _screen.SayObs(string.Join(Environment.NewLine, lines.TakeLast(8)));
                }
            }
        }

        return report.Done;
    }

    /// <summary>
    /// Set up OBS has just finished: the collection is in use, before the
    /// once-a-minute look says so.
    /// WHY (30 Nov 2026, bug hunt 26 #21): this was set once and never
    /// cleared, so after one Set up OBS, Go live never set OBS up again for
    /// as long as HeatCaller stayed open - not when OBS was switched back to
    /// the club's own scenes, nor when it was restarted on them - and the
    /// stream went out on those. It only ever stood in for the look until
    /// the look had an answer, so now it lasts only that long
    /// (StreamNightRules.SetUpStillBridges).
    /// </summary>
    public bool SetUpThisRun => StreamNightRules.SetUpStillBridges(_setUpDoneUtc, _wholeAtSetUp, _p.ObsSetUpWhole(), _p.UtcNow());

    /// <summary>What the last Set up OBS ended on; empty when it never got as far as OBS.</summary>
    public string LastSetUpWords { get; private set; } = string.Empty;

    /// <summary>Why the last Set up OBS was refused before it began; empty when it wasn't (bug hunt 26 #23, lookback).</summary>
    public string LastSetUpRefusal { get; private set; } = string.Empty;

    // What Refuse last said, so SetUpObsAsync can keep its own refusal.
    private string _refusedWith = string.Empty;

    // Bug hunt 26 #4, lookback: the camera this flow put into OBS to stand in
    // for the club's own while that one was away. Only for this run of
    // HeatCaller, and only touched on the window's thread.
    private string? _standInCamera;

    /// <summary>The stand-in camera HeatCaller put in OBS this run while the club's was away, or null (for the camera watch's swap back).</summary>
    internal string? StandInCamera => _standInCamera;

    /// <summary>
    /// A camera the main window put into OBS as HeatCaller's own pick while the
    /// club's saved camera was away (Find cameras).
    ///
    /// WHY (30 Nov 2026, bug hunt 26 #4, lookback): only a stand-in this flow
    /// put in itself was known as one. One put in by Find cameras was taken
    /// for the director's own choice once the club's camera was listed again,
    /// and saved over the club's.
    /// </summary>
    public void NoteStandInCamera(string? deviceId)
    {
        _standInCamera = string.IsNullOrEmpty(deviceId) ? null : deviceId;
        _standInAwaitingPicture = false;
    }

    // WHY (30 Nov 2026, bug hunt 27 M2): the swap back forgot the stand-in
    // the moment the club's camera was put back, before it had given a
    // picture. A club camera listed but held by another app, or still
    // waking, gave black, and nothing knew which camera had been working.
    // The stand-in is now kept until the club's camera gives a moving
    // picture (SavedCameraGavePicture).
    private bool _standInAwaitingPicture;

    /// <summary>The club's camera was put back in place of the stand-in and hasn't yet given a moving picture.</summary>
    internal bool StandInAwaitingPicture => _standInAwaitingPicture;

    /// <summary>Whether the last FillCameraAsync put the club's saved camera back in place of a stand-in (bug hunt 27 M2).</summary>
    internal bool SavedCameraPutBack { get; private set; }

    /// <summary>The club's camera, put back, has given a moving picture: the stand-in is forgotten now (bug hunt 27 M2).</summary>
    public void SavedCameraGavePicture()
    {
        if (_standInAwaitingPicture)
        {
            _standInAwaitingPicture = false;
            _standInCamera = null;
        }
    }

    /// <summary>
    /// One-click plan C1, C2, C4: HeatCaller's camera source gets a camera
    /// when it has none - the saved one, or the one CameraPick is sure of -
    /// and the pick is remembered. Null when the source has a camera (or now
    /// does); else what the director has to do.
    ///
    /// WHY (30 Nov 2026, bug hunt 26 #4, lookback): when the club's saved
    /// camera was the one OBS did not list (unplugged, or OBS opened before
    /// it was plugged in), the only other real camera - the laptop's own -
    /// was put into OBS and remembered in its place, even from the tick that
    /// nobody asked for. The club's camera was forgotten: plugging it in
    /// later did not bring it back, the light was green, and viewers got
    /// the desk webcam. Now the saved camera is never overwritten by a
    /// stand-in, and it goes back into OBS as soon as OBS lists it again.
    /// </summary>
    /// <param name="pickIfMissing">
    /// True (Go live, Set up OBS): a stand-in may be put into OBS so the
    /// stream has a picture. False (the tick's own fill): with the saved
    /// camera away nothing is written to OBS and nothing is remembered, and
    /// the words say the camera isn't plugged in.
    /// </param>
    /// <param name="laptopCameraGivesWay">See StreamNightRules.GoesBackToSavedCamera (bug hunt 27 L3): false from the camera watch's swap back.</param>
    public async Task<string?> FillCameraAsync(IStreamObs obs, CancellationToken token, bool pickIfMissing = true, bool laptopCameraGivesWay = true)
    {
        SavedCameraPutBack = false;
        var device = await Task.Run(() => ObsSetup.CameraSourceDeviceAsync(obs, token), token);

        // Not known (no answer, or no camera source yet): nothing to fill.
        if (device is null)
        {
            return null;
        }

        // WHY (30 Nov 2026, bug hunt 26 #4): any camera named in the source
        // counted as "has a camera", whether or not OBS still listed it. One
        // picked on an earlier night and since unplugged, moved to another
        // USB port, or left behind when OBS moved PCs let Go live through,
        // and viewers saw the graphics on black. Now a camera OBS's list does
        // not hold (or holds greyed out) is treated as no camera and picked
        // again below. Only when the list was read: OBS not answering must
        // never unpick a good camera, so that says nothing and changes nothing.
        var listed = await Task.Run(() => ObsSetup.CameraListAsync(obs, token), token);
        var state = ObsSetup.CameraStateOf(device, listed);

        if (state == ObsCameraState.ListNotRead)
        {
            return null;
        }

        if (listed is null)
        {
            // The source names no camera, and OBS gave no list to pick from.
            return StreamNightRules.NoCameraAndNoList;
        }

        var cameras = listed;
        var saved = S.StreamCameraDeviceId ?? string.Empty;

        // Bug hunt 26 #4, lookback: the club's own camera is saved, and OBS
        // doesn't list it (or lists it greyed out) just now.
        var savedAway = StreamNightRules.SavedCameraIsAway(saved, cameras);

        if (state == ObsCameraState.Listed)
        {
            // WHY (30 Nov 2026, bug hunt 26, merged with the camera watch):
            // these looked the camera up by its exact id. With the club's
            // camera moved to another USB socket (OBS lists it under a new
            // id and finds it by name) nothing was found: the Camera box
            // showed no pick, and the club's camera coming back in another
            // socket never took the stand-in's place. Now the one rule
            // (ObsSetup.ListedCamera), so the camera found by name is the
            // club's own and is remembered under its new id - not a stand-in.
            var current = ObsSetup.ListedCamera(device, cameras);

            // The club's camera is back: it goes into OBS again in place of the stand-in.
            if (StreamNightRules.GoesBackToSavedCamera(device, _standInCamera, saved, cameras, laptopCameraGivesWay)
                && ObsSetup.ListedCamera(saved, cameras) is { } back)
            {
                var put = await Task.Run(() => ObsSetup.SetCameraAsync(obs, back.DeviceId, token), token);

                if (put.Done)
                {
                    // WHY (30 Nov 2026, bug hunt 27 lookback): the stand-in
                    // was kept until the club's camera gave a picture, but
                    // nothing ever put it back - keeping it only meant that
                    // a director who then picked the laptop camera in OBS by
                    // hand (the club's camera black, held by another app) had
                    // it swapped out again every 5 s. Once the club's camera
                    // is back the stand-in is forgotten, as before M2.
                    _standInCamera = null;
                    _standInAwaitingPicture = false;
                    SavedCameraPutBack = true;
                    Remember(back);
                    _screen.ShowCameras(cameras, back);
                    _screen.SayObs($"The camera is {back.Name} again.");
                    return null;
                }

                // It didn't take: the stand-in stays, and the saved camera stays saved.
                _screen.ShowCameras(cameras, current);
                return null;
            }

            // A camera in OBS while the saved one is away is a stand-in (or
            // one picked in OBS itself): never remembered in its place.
            if (!savedAway)
            {
                if (!_standInAwaitingPicture)
                {
                    _standInCamera = null;
                }

                Remember(current);
            }

            _screen.ShowCameras(cameras, current);
            return savedAway && !pickIfMissing
                ? StreamNightRules.CameraAwayWords(S.StreamCameraName, current?.Name)
                : null;
        }

        // The tick's own fill never puts another camera in the saved one's place.
        if (savedAway && !pickIfMissing)
        {
            _screen.ShowCameras(cameras, null);
            // 30 Nov 2026 (asked by Asher after bug hunt 26): Find cameras is only offered when OBS lists a camera it could put in.
            return StreamNightRules.CameraAwayWords(S.StreamCameraName, null, StreamNightRules.CameraToFind(saved, cameras));
        }

        // Bug hunt 26, merged with the camera watch: the saved camera listed
        // under another id (another USB socket) is still the saved camera,
        // and is the pick before any other.
        var picked = ObsSetup.ListedCamera(saved, cameras) ?? CameraPick.Choose(cameras, S.StreamCameraDeviceId);
        _screen.ShowCameras(cameras, picked);

        if (picked is null)
        {
            return cameras.Any(c => c.Enabled) ? OneClick.PickTheCamera : OneClick.NoCamera;
        }

        var set = await Task.Run(() => ObsSetup.SetCameraAsync(obs, picked.DeviceId, token), token);

        if (!set.Done)
        {
            return set.Words;
        }

        if (savedAway)
        {
            // A stand-in, so the stream has a picture: said, and not remembered.
            _standInCamera = picked.DeviceId;
            _standInAwaitingPicture = false;
            _screen.SayObs(StreamNightRules.CameraAwayWords(S.StreamCameraName, picked.Name));
            return null;
        }

        if (!_standInAwaitingPicture)
        {
            _standInCamera = null;
        }

        Remember(picked);
        _screen.SayObs($"The camera is {picked.Name}.");
        return null;
    }

    private void Remember(ObsCamera? camera)
    {
        if (camera is not null && (S.StreamCameraDeviceId != camera.DeviceId || S.StreamCameraName != camera.Name))
        {
            S.StreamCameraDeviceId = camera.DeviceId;
            S.StreamCameraName = camera.Name;
            S.Save();
        }
    }

    /// <summary>
    /// What Set up OBS asks for: the race overlay, the opening and closing
    /// card, the camera, the quality and HeatCaller's sound, all from the
    /// laptop's address.
    /// WHY (28 Nov 2026, stream setup plan S3, found by the docs review):
    /// the card's address was never passed, so Starting soon, Be right back
    /// and That's it for tonight came out as empty scenes - the camera-less
    /// black the viewers saw at the start and end. They now show the
    /// Between races layout (what's next, the basics, the sponsors).
    /// </summary>
    internal static ObsSetup.Choices SetupChoices(bool samePc, string laptop, string? cameraDeviceId, bool heatCallerStreaming, StreamQualityChoice? quality, bool streamSound, string? lookId = null)
    {
        var root = laptop.TrimEnd('/');

        // G2 (29 Nov 2026): the look picked on the Stream page, not always Race night (auto).
        return new ObsSetup.Choices(
            samePc,
            StreamWiring.LookUrl(root, lookId),
            cameraDeviceId,
            heatCallerStreaming,
            quality,
            streamSound ? ObsSetupPlan.StreamAudioUrlFor(laptop) : null,
            root + "/overlay/" + OverlayLayouts.BetweenId);
    }

    // ---------------------------------------------------------------- Use the club's stream key instead (S4.1)

    /// <summary>
    /// S4.1: OBS is signed in to YouTube with its own account, which makes
    /// its own broadcast - the 16 Nov "No data". The club's stream key goes
    /// to OBS instead, on this laptop only (N4); never kept, never logged.
    /// </summary>
    public async Task UseClubStreamKeyAsync(CancellationToken token)
    {
        if (ConnectedObs() is not { } obs)
        {
            return;
        }

        if (!obs.ObsIsThisPc)
        {
            _screen.SayObs("OBS is on another PC, so HeatCaller won't send the key over the network. In OBS: Settings > Stream > Service: Custom, then paste the Stream URL and Stream Key from YouTube Studio.");
            return;
        }

        if (_screen.AskForClubStreamKey() is not { } given)
        {
            return;
        }

        var result = await Task.Run(() => ObsSetup.PushStreamKeyAsync(obs, given.Server, given.Key, token), token);
        _screen.SayObs(result.Words);
        _screen.LookAtObsSoon();
    }

    // ---------------------------------------------------------------- Go live (S5.2-S5.4, P8, decision 3)

    /// <summary>
    /// What still works when YouTube won't make tonight's broadcast.
    /// WHY (28 Nov 2026, stream setup plan, found by the docs review): it
    /// said "Tier 1 still works", the plan's own name, which no director knows.
    /// </summary>
    internal const string WithoutSigningIn = "You can still stream without HeatCaller signing in to YouTube: start OBS, and paste tonight's link from YouTube Studio below.";

    // Bug hunt 30 N3 (1 Dec 2026): Stops that went ahead (StopStreamAsync), for a Go live still working to see.
    private int _stopsGoneAhead;

    /// <summary>What the run strip says when a Stop went ahead while Go live was still working (bug hunt 30 N3).</summary>
    internal const string GoLiveStoppedByStop = "Stop was pressed, so Go live stopped here. Press Go live to start again.";

    /// <summary>What Go live says when OBS stopped streaming while it worked (bug hunt 30 N3).</summary>
    internal const string ObsStoppedDuringGoLive = "OBS stopped streaming while Go live was working. Press Go live again.";

    public async Task GoLiveAsync(CancellationToken token)
    {
        // WHY (1 Dec 2026, bug hunt 30 N3): Stop pressed while Go live was
        // still working (Go live again after YouTube ended the broadcast, on a
        // slow venue line) never reached it. Go live carried on from what it
        // read before the press: it made a new broadcast that sat Upcoming on
        // the channel, and said "OBS is already streaming..." after Stop had
        // stopped OBS. A Stop that went ahead now ends Go live at its next
        // step, quietly: Stop's own words are the ones left.
        var stops = Volatile.Read(ref _stopsGoneAhead);
        bool StopCame() => StreamNightRules.StopCameDuringGoLive(stops, Volatile.Read(ref _stopsGoneAhead));

        void EndForStop() => StepStopped(GoLiveStoppedByStop);

        if (!await GetReadyAsync(token, goingLive: true))
        {
            return;
        }

        if (StopCame())
        {
            EndForStop();
            return;
        }

        // Phase 4 (3 Dec 2026): once a run, the stream going out through a VPN is said.
        SayVpnOnce();

        var obs = _p.Obs();
        var status = obs?.Status ?? ObsStatus.Off;

        // Bug hunt 30 N3: OBS read as streaming at the start (so its key was
        // never checked) and not streaming now must not be started from here.
        bool ObsStoppedSince() => StreamNightRules.ObsStoppedDuringGoLive(status.Streaming, obs?.Status);

        if (TierTwo && _p.YouTube() is { } api)
        {
            Step(StreamRun.Id.YouTubeStream);
            SayLive("Getting the club's YouTube stream ready...");
            var title = _p.Plan().Title;
            YouTubeStream stream;

            // WHY (29 Nov 2026, bug hunt 25 #43): a new night's allowance was
            // only started again inside NightFor, further down, and the call
            // just below is refused before it is sent while the guard still
            // says yesterday's allowance is gone. With HeatCaller left open
            // from a night the allowance ran out, Go live said "too many
            // requests today" every night after, until a restart.
            //
            // WHY (30 Nov 2026, bug hunt 26 #20): and it was started again by
            // the race night (6am here), which is not when YouTube's day
            // turns. See StreamNightRules.NewNightStartsTheGuard.
            StreamNightRules.NewNightStartsTheGuard(ref _nightId, ref _quotaGoneSeenUtc, _p.Plan().NightId, _p.UtcNow(), api.Http.Guard);

            // WHY (30 Nov 2026, bug hunt 26 #19, lookback): the director's
            // press was only made inside night.GoLiveAsync, further down.
            // The call just below is Go live's first, and it went without
            // one: after an outage (the sign-in run out, or this call backing
            // off) Go live was refused unsent before the press was reached.
            // One press for the whole of this Go live, so it is still one
            // fresh send for each call name, and never past a used-up
            // allowance.
            var press = new DirectorsPress();

            try
            {
                stream = await Task.Run(() => YouTubeNight.EnsureStreamAsync(api, S.YouTubeReusableStreamId, title, token, press), token);
            }
            catch (YouTubeException ex)
            {
                StepStopped(YouTubeWords.For(ex.Reason));
                SayLive(YouTubeWords.For(ex.Reason) + " " + WithoutSigningIn);
                return;
            }

            if (stream.Id != S.YouTubeReusableStreamId)
            {
                S.YouTubeReusableStreamId = stream.Id;
                S.Save();
            }

            // S5.2, N4: the key goes to OBS only over loopback; a second PC
            // gets it shown, and OBS isn't started until it has it.
            var here = obs is { Status.Connected: true, ObsIsThisPc: true };
            // Phase 2 (3 Dec 2026): read while OBS streams too (a read changes nothing), so a wrong key is caught (GoLiveObsStepFor).
            var has = here ? await Task.Run(() => ObsSetup.ServiceAsync(obs!, token), token) : null;
            // WHY (1 Dec 2026, bug hunt 29 #Y7): "key shown for this stream"
            // lived only in memory. With OBS on a second PC, the first Go live
            // of every HeatCaller run showed the key again and stopped with
            // "paste the Server and Stream Key... then press Go live again",
            // though the same words say OBS keeps them from night to night.
            // It is remembered in the settings now, once Go live has carried
            // on past it; a new stream (a new key) is still shown.
            var step = StreamWiring.GoLiveObsStepFor(
                status.Streaming, here, StreamWiring.KeyAlreadyInObs(has, stream.RtmpsAddress, stream.StreamKey),
                StreamNightRules.KeyShownBefore(_keyShownForStream, S.YouTubeKeyShownForStreamId, stream.Id, S.VideoObsHost),
                keyRead: has is not null);

            // Phase 0 (3 Dec 2026): what Go live found in OBS, and what it does next - the key masked.
            StreamJournal.Note(StreamJournal.KeyCheckLine(
                status.Streaming, here, has is null ? null : StreamWiring.KeyAlreadyInObs(has, stream.RtmpsAddress, stream.StreamKey), stream.StreamKey, step.ToString()));

            // Bug hunt 29 lookback: kept with the OBS PC's address (StreamNightRules.KeyShownFor).
            var shownFor = StreamNightRules.KeyShownFor(stream.Id, S.VideoObsHost);

            if (step == StreamWiring.GoLiveObsStep.Go && !here && _keyShownForStream == shownFor && S.YouTubeKeyShownForStreamId != shownFor)
            {
                S.YouTubeKeyShownForStreamId = shownFor;
                S.Save();
            }

            if (step == StreamWiring.GoLiveObsStep.RestartWithKey)
            {
                // Phase 2: a piece of tonight's stream already out on YouTube
                // means people may be watching what OBS sends now: ask first.
                if (_p.Tonight()?.Pieces.LastOrDefault() is { EndedUtc: null, Test: false, VideoId.Length: > 0 }
                    && !_screen.Confirm(RestartWithKeyQuestion, "Go live"))
                {
                    StepStopped(RestartWithKeyRefused, person: true);
                    SayLive(RestartWithKeyRefused);
                    return;
                }

                Step(StreamRun.Id.KeyIntoObs);
                SayLive(RestartWithKeyWords);

                if (!await RestartObsWithKeyAsync(obs!, stream, token))
                {
                    StepStopped(RestartWithKeyFailed);
                    SayLive(RestartWithKeyFailed);
                    return;
                }

                // OBS isn't streaming now: from here Go live goes on as for an
                // OBS that wasn't, and starts it again further down.
                status = obs!.Status;
            }
            else if (step == StreamWiring.GoLiveObsStep.PushKey)
            {
                Step(StreamRun.Id.KeyIntoObs);
                var pushed = await Task.Run(() => ObsSetup.PushStreamKeyAsync(obs!, stream.RtmpsAddress, stream.StreamKey, token), token);

                if (!pushed.Done)
                {
                    StepStopped(pushed.Words);
                    SayLive(pushed.Words);
                    return;
                }
            }
            else if (step == StreamWiring.GoLiveObsStep.ShowKeyAndWait)
            {
                _screen.ShowStreamKey(stream.RtmpsAddress, stream.StreamKey);
                _keyShownForStream = shownFor;
                _screen.RunStep(new StreamRun.Report(StreamRun.Id.KeyIntoObs, StreamRun.State.Person, "Paste the Server and Stream Key into OBS on the other PC."));
                SayLive("OBS is on another PC: in OBS, Settings > Stream, choose Custom and paste the Server and Stream Key below, press OK, then press Go live again. OBS keeps them from night to night.");
                return;
            }

            if (NightFor() is not { } night)
            {
                return;
            }

            // Bug hunt 29 #Y4: chapters still owed to a video YouTube ended
            // go in before Go live lets go of it for a new broadcast.
            await WriteOwedChaptersAsync(token);

            // Bug hunt 30 N3: no broadcast is made after a Stop went ahead.
            if (StopCame())
            {
                EndForStop();
                return;
            }

            Step(StreamRun.Id.Broadcast);
            SayLive("Making tonight's broadcast on YouTube...");
            var ready = await Task.Run(() => night.GoLiveAsync(token, press, StopCame), token);

            // Bug hunt 30 N3: a Stop that went ahead meanwhile ends what was made (or is ending it now).
            if (StopCame())
            {
                EndForStop();
                return;
            }

            if (!ready)
            {
                // WHY (30 Nov 2026, bug hunt 26 #12, lookback): a broadcast
                // left on since yesterday is not taken as tonight's. Said by
                // itself: "you can still stream without signing in" is no
                // help while OBS is still sending to yesterday's broadcast.
                StepStopped(night.Yesterdays is not null ? YouTubeWords.YesterdaysStillLive : night.Words ?? YouTubeWords.SomethingElse);
                SayLive(night.Yesterdays is not null
                    ? YouTubeWords.YesterdaysStillLive
                    : (night.Words ?? YouTubeWords.SomethingElse) + " " + WithoutSigningIn);
                return;
            }

            // WHY (30 Nov 2026, bug hunt 26 #15): a Stop pressed before
            // YouTube ever went live (OBS never reached YouTube: a wrong key,
            // a second PC never started) leaves the broadcast on the channel
            // as Upcoming, and Go live takes that same broadcast live. It
            // was still noted as "stopped here" for the rest of the run, so
            // after any OBS stop and start the new piece never got its video
            // (no Watch live, no Watch buttons), and YouTube ending the
            // broadcast by itself went unnoticed. The broadcast Go live is
            // taking live is not one that was stopped here.
            _stoppedVideo = StreamNightRules.StoppedVideoAfterGoLive(_stoppedVideo, night.Broadcast?.Id);

            // WHY (1 Dec 2026, bug hunt 29 #Y1): a broadcast found again
            // (scheduled this afternoon) was taken with whatever "Who can
            // watch", made for kids and latency it was made with, and nothing
            // said so. Go live now changes what YouTube lets it and says the
            // rest, on the YouTube card and on the Going live card.
            var note = night.PlanNote;

            if (note is { Length: > 0 })
            {
                _screen.SayYouTube(note);
            }

            if (ObsStoppedSince())
            {
                StepStopped(ObsStoppedDuringGoLive);
                SayLive(ObsStoppedDuringGoLive);
                return;
            }

            await StartObsForGoLiveAsync(obs, status, token, Then(note ?? string.Empty, "YouTube goes live a few seconds after OBS starts sending; the piece takes the video by itself."));
            return;
        }

        if (StopCame())
        {
            EndForStop();
            return;
        }

        if (ObsStoppedSince())
        {
            StepStopped(ObsStoppedDuringGoLive);
            SayLive(ObsStoppedDuringGoLive);
            return;
        }

        await StartObsForGoLiveAsync(obs, status, token, "When YouTube Studio shows the stream, paste its link into tonight's piece in the Drivers' phones row.");
    }

    /// <summary>
    /// Everything before YouTube, in one click (29 Nov 2026, Asher; plans/one-click-stream-plan.md):
    /// race video on, the internet there, the phone pages server, OBS open
    /// and connected, OBS set up, a camera in it. Each is skipped when it's
    /// already true; the first that needs a person stops Go live, said on the
    /// Going live card and in a box, and the steps done so far stay done.
    /// </summary>
    /// <summary>What Go live, Set up OBS and Test the stream say as Windows' prompt comes up.</summary>
    internal const string LettingObsPcInWords =
        "Windows will ask once to let the OBS PC load HeatCaller's graphics and sound from this laptop. Allow it.";

    /// <summary>
    /// LET THE OBS PC IN (1 Dec 2026, Asher: "if the firewall rule hasn't
    /// been completed, heatcaller should recognize that and fix it
    /// automatically"; plans/stream-network-setup-plan.md).
    /// With OBS on another PC: what Windows is missing for that PC to reach
    /// this laptop is made, in one administrator prompt, as part of the press
    /// that needs it - the director's only job is to say yes to Windows. Only
    /// the missing half is made, never a delete-and-remake of a part that
    /// works (a running server keeps its permission). What HeatCaller can't
    /// make itself (another program's block rule, a Public network) stops
    /// the run with words when the network is known to be the one to the OBS
    /// PC, and is only said when it's a guess.
    /// Null when the run can carry on; otherwise why it can't.
    /// </summary>
    internal async Task<string?> LetObsPcInAsync(CancellationToken token)
    {
        if (_p.ObsOnThisPc() || await _p.ReadReach(token) is not { } before)
        {
            return null;
        }

        var missing = NetworkReach.Missing(before);

        if (missing != NetworkSetup.Parts.None)
        {
            Step(StreamRun.Id.LetObsPcIn);
            SayLive(LettingObsPcInWords);

            var result = await _p.LetObsPcIn(missing, token);

            if (!result.Done)
            {
                return result.Message;
            }

            before = await _p.ReadReach(token) ?? before;

            // A change Windows took that still leaves the OBS PC out must not
            // send the director round to the same prompt again (review, 1 Dec 2026).
            if (NetworkReach.Missing(before) != NetworkSetup.Parts.None)
            {
                return NetworkReach.StillKeptOutWords(before.Port);
            }
        }

        return NetworkReach.For(before) switch
        {
            NetworkReach.Verdict.ThisLaptopOnly or NetworkReach.Verdict.NoRule or NetworkReach.Verdict.Blocked => NetworkReach.Words(NetworkReach.For(before), before.Port),
            NetworkReach.Verdict.PublicNetwork when before.FacingSure => NetworkReach.Words(NetworkReach.Verdict.PublicNetwork, before.Port),
            NetworkReach.Verdict.PublicNetwork => Said(NetworkReach.Words(NetworkReach.Verdict.PublicNetwork, before.Port, facingSure: false)),
            _ => null,
        };

        string? Said(string words)
        {
            SayLive(words);
            return null;
        }
    }

    /// <summary>The stop when the phone pages server didn't start or doesn't answer (one-click plan G2, NE11).</summary>
    internal const string ServerDidNotStart = "The phone pages server didn't start, so OBS would have no graphics or sound. Open Local Screens to see why (another program may be using its port), then press Go live again.";

    /// <summary>
    /// THE AUTO SPEED CHECK (29 Nov 2026, Asher: "Add the auto speed check"):
    /// measures the upload when UploadCheck.Needed says so, and keeps it.
    /// </summary>
    public async Task<double?> MeasureUploadIfNeededAsync(Action<string> say, CancellationToken token)
    {
        if (!UploadCheck.Needed(S.StreamQualityName, S.StreamUploadMbps, S.StreamUploadMeasuredUtc, _p.UtcNow()))
        {
            return null;
        }

        Step(StreamRun.Id.MeasureUpload);
        return await MeasureUploadAsync(say, token);
    }

    /// <summary>Measure refused: ten seconds of test data would take the upload from the stream.</summary>
    internal const string NotWhileStreaming = "OBS is streaming, so measuring now would take the upload from the stream. Measure after the stream stops.";

    /// <summary>Measures the upload now (the OBS card's Measure button), keeps it, and says what it found.</summary>
    public async Task<double?> MeasureUploadAsync(Action<string> say, CancellationToken token)
    {
        if (_p.Obs() is { Status.Streaming: true })
        {
            say(NotWhileStreaming);
            return null;
        }

        say(UploadCheck.MeasuringWords);
        var mbps = await _p.MeasureUpload(token) is { } got && got > 0 ? got : (double?)null;

        if (mbps is { } found)
        {
            S.StreamUploadMbps = found;
            S.StreamUploadMeasuredUtc = _p.UtcNow();
            S.Save();
            _screen.ShowUpload(found);
        }

        // WHY (29 Nov 2026, the build's review): a failed measure kept the
        // last one without saying so. Said, so the quality isn't a mystery.
        say(mbps is null && S.StreamUploadMbps > 0
            ? $"{UploadCheck.Words(null, null)} Using the last one, {S.StreamUploadMbps:0.#} Mbps."
            : UploadCheck.Words(mbps, mbps is null ? null : PickedQuality(),
                pickedByName: StreamWiring.QualityFor(S.StreamQualityName, 0, gpuEncoder: false) is not null));
        return mbps;
    }

    /// <summary>
    /// F3 (29 Nov 2026, the fix guide): Fix both / Fix all - what Go live
    /// does before YouTube, in order, stopping only at a step that needs a
    /// person. It doesn't go live.
    /// </summary>
    public Task<bool> FixWhatItCanAsync(CancellationToken token) => GetReadyAsync(token, goingLive: false);

    /// <summary>A step of the run started (plans/stream-wait-motion-plan.md).</summary>
    private void Step(StreamRun.Id id)
    {
        // D1 (30 Nov 2026, Asher: "All as suggested"): Stop trying acts here,
        // as the next step would start - never part-way through one, so OBS is
        // never left half set up. YouTube showing the stream is the tail after
        // OBS is already sending: too late to stop trying, so it is let be.
        if (_stopTryingAsked && id != StreamRun.Id.YouTubeShows)
        {
            _stopTryingAsked = false;

            // WHY (30 Nov 2026, bug hunt 28 flow-5): the stop was said only
            // after this throw, with no step named, so it landed on the step
            // before - one that had just finished cleanly. The Upload light
            // got a red cross after a good measure, as if the check had
            // failed. Said here on the step that never started, the one
            // before is marked done (and its time learned); the page's own
            // later stop with the same words then changes nothing.
            _screen.RunStep(new StreamRun.Report(id, StreamRun.State.Stopped, StoppedTryingWords));
            throw new StreamStoppedTrying();
        }

        _screen.RunStep(new StreamRun.Report(id, StreamRun.State.Running));
    }

    private volatile bool _stopTryingAsked;

    /// <summary>Said when Stop trying came while OBS was already starting the stream (bug hunt 30 P5).</summary>
    internal const string TooLateToStopTryingWords = "Too late to stop trying: OBS had already started the stream, so it is live. Press Stop to end it.";

    /// <summary>
    /// Stop trying was pressed: Go live or Fix all stops as its next step
    /// would start. Each step is safe to run again (one-click NE6), so
    /// pressing Go live again carries on from there.
    /// </summary>
    public void StopTrying() => _stopTryingAsked = true;

    /// <summary>A long run is starting: a Stop trying pressed too late for the last one (its final step) doesn't stop this one.</summary>
    public void ForgetStopTrying() => _stopTryingAsked = false;

    /// <summary>What the strip says once it has stopped trying.</summary>
    internal const string StoppedTryingWords = "Stopped. Everything done so far stays done: press Go live again to carry on.";

    /// <summary>The run stopped at the step under way, saying why; <paramref name="person"/> when it waits on the person to do something.</summary>
    private void StepStopped(string words, bool person = false) =>
        _screen.RunStep(new StreamRun.Report(null, person ? StreamRun.State.Person : StreamRun.State.Stopped, words));

    private async Task<bool> GetReadyAsync(CancellationToken token, bool goingLive)
    {
        // A Stop trying left over from a run that had already finished doesn't stop this one.
        _stopTryingAsked = false;

        bool Stop(string words, bool person = false)
        {
            StepStopped(words, person);
            SayLive(words);

            // WHY (30 Nov 2026, bug hunt 28 lookback): a Fix both / Fix all
            // that stopped showed its box titled "Go live", as if Go live had
            // been pressed.
            _screen.Tell(words, goingLive ? "Go live" : "Fix");
            return false;
        }

        var samePc = _p.ObsOnThisPc();
        var obs = _p.Obs();

        // WHY (30 Nov 2026, bug hunt 28 flow-3): recording counted as
        // streaming, so the plan showed no camera, key or start steps though
        // Go live then did put the key in and start the stream. Only an OBS
        // that is streaming is left alone now; one that is only recording
        // and needs setting up stops at Set up OBS (below).
        //
        // WHY (30 Nov 2026, bug hunt 28 lookback): with OBS only recording
        // and set up already, the upload was still measured and kept, but
        // the quality it picked was never put into OBS (OBS can't be set up
        // while it records). Kept, it also stopped the next Go live from
        // measuring, so the stream went out at the old quality on a weaker
        // line. While OBS records the upload isn't measured at all: the
        // first run after the recording stops measures it and puts it in.
        var recordingNow = obs is { Status: { Connected: true, Streaming: false, Recording: true } };

        // What the run expects to do, so the page can sum the time left and
        // show what it passes over as already done.
        _screen.RunPlan(StreamRun.PlanFor(new StreamRun.PlanFacts
        {
            VideoOn = S.VideoEnabled,
            SignedIn = TierTwo,
            ServerNeeded = _p.LaptopAddress(samePc) is null && !_p.ServerRunning(),
            ObsPcNeedsLettingIn = !samePc && _p.Reach() is { } reach && NetworkReach.Missing(reach) != NetworkSetup.Parts.None,
            ObsNeedsStarting = samePc && obs is not { Status.Connected: true },
            MeasureNeeded = !recordingNow && UploadCheck.Needed(S.StreamQualityName, S.StreamUploadMbps, S.StreamUploadMeasuredUtc, _p.UtcNow()),
            ObsNeedsSettingUp = StreamNightRules.GoLiveSetsUpObs(_p.ObsCollectionCurrent(), _p.ObsSetUpWhole(), SetUpThisRun),
            ObsStreaming = obs is { Status.Streaming: true },
            ObsStartsWithGoLive = S.ObsStartStopWithGoLive,
            GoingLive = goingLive,
        }));

        // What it's about to do, said first (OneClick.StepsFor is the same order as below).
        var plan = OneClick.Summary(OneClick.StepsFor(new OneClick.Facts
        {
            VideoOn = S.VideoEnabled,
            ServerRunning = _p.LaptopAddress(samePc) is not null || _p.ServerRunning(),
            ObsOnThisPc = samePc,
            ObsConnected = obs is { Status.Connected: true },
            ObsSetUp = !StreamNightRules.GoLiveSetsUpObs(_p.ObsCollectionCurrent(), _p.ObsSetUpWhole(), SetUpThisRun),
            ObsStreaming = obs is { Status.Streaming: true },
        }));

        if (plan.Length > 0)
        {
            SayLive(plan);
        }

        if (!S.VideoEnabled)
        {
            Step(StreamRun.Id.TurnOnVideo);
            SayLive(OneClick.Words(OneClick.Step.TurnOnVideo));
            S.VideoEnabled = true;
            S.Save();
            _screen.VideoFieldsChanged();
        }

        // NE1: before anything is made on YouTube.
        if (TierTwo)
        {
            Step(StreamRun.Id.Internet);
            var net = await _p.Online(token);

            if (net != NetCheck.Result.Online)
            {
                return Stop(NetCheck.Words(net));
            }
        }

        // WHY (30 Nov 2026, bug hunt 26 #23): no address for OBS was always
        // taken for "the phone pages server is off". With OBS on another PC
        // the server can be running and the laptop still have no address
        // that PC can reach it at: Go live then tried to start a server that
        // was running and said it didn't start. That case is told apart
        // here, and said in its own words below once OBS is connected (an
        // OBS PC not yet connected needs no address from this step).
        if (_p.LaptopAddress(samePc) is null && !StreamNightRules.NoAddressToGive(samePc, _p.ServerRunning(), null))
        {
            Step(StreamRun.Id.StartServer);
            SayLive(OneClick.Words(OneClick.Step.StartServer));

            if (!_p.StartServer()
                || (_p.LaptopAddress(samePc) is null && !StreamNightRules.NoAddressToGive(samePc, _p.ServerRunning(), null)))
            {
                return Stop(ServerDidNotStart);
            }

            // NE11: running isn't enough - another program on its port means OBS gets nothing.
            if (!await _p.PageAnswers("overlay/" + OverlayLayouts.AutoId, token))
            {
                return Stop(ServerDidNotStart);
            }
        }

        // 1 Dec 2026 (NetworkReach): an OBS PC Windows keeps out of this
        // laptop is let in here, before OBS is set up with this laptop's
        // address - whether or not that PC is connected yet.
        if (await LetObsPcInAsync(token) is { } keptOut)
        {
            return Stop(keptOut, person: true);
        }

        obs = _p.Obs();

        if (obs is not { Status.Connected: true })
        {
            if (!samePc)
            {
                // WHY (1 Dec 2026, bug hunt 30 lookback CL1): the knock after a
                // refused password came only with TryNow, and with OBS on a
                // second PC nothing called it - Start OBS and the start-up
                // launch only act on an OBS on this laptop. A director who
                // unticked Enable Authentication on the OBS PC, or gave OBS
                // HeatCaller's password, still got "OBS refused the password"
                // on every Go live until HeatCaller was restarted. Go live (and
                // Fix both / Fix all) knock once now.
                obs?.TryNow();

                // A second PC is started there, by a person; the key steps below say what to do.
                return true;
            }


            Step(StreamRun.Id.StartObs);
            SayLive(OneClick.Words(OneClick.Step.StartObs));

            if (await _p.StartObs(token) is { } why)
            {
                return Stop(why);
            }

            obs = _p.Obs();

            if (obs is not { Status.Connected: true })
            {
                return Stop(OneClick.ObsDidNotAnswer);
            }
        }

        if (obs.Status.Streaming)
        {
            // Left alone: setting OBS up mid-stream would drop the stream.
            return true;
        }

        // WHY (30 Nov 2026, bug hunt 28 flow-3): an OBS that was only
        // recording was let through here as if streaming, with no words. Go
        // live then put the key in and started the stream with Set up OBS and
        // the camera skipped, so it could go out on the club's own scenes or a
        // half set-up collection with no picture, and Fix all said it was done
        // having done nothing. OBS can't be set up while it records, so that
        // stops, saying so; when it is set up already, the camera is still
        // filled below.
        var recording = obs.Status.Recording;

        if (recording && StreamNightRules.GoLiveSetsUpObs(_p.ObsCollectionCurrent(), _p.ObsSetUpWhole(), SetUpThisRun))
        {
            Step(StreamRun.Id.SetUpObs);

            // WHY (30 Nov 2026, bug hunt 28 lookback): Fix both / Fix all
            // stopping here said "then press Go live again" too. Go live
            // makes tonight's broadcast and starts the stream, so a director
            // fixing things early who did as told went live.
            return Stop(goingLive ? StreamNightRules.RecordingStopsSetUp : StreamNightRules.RecordingStopsSetUpFix);
        }

        // Bug hunt 26 #23: OBS on another PC, the server running, and no
        // address to give that PC. Only a stop when OBS has to be set up: an
        // OBS PC that is set up already has its address and needs none.
        if (StreamNightRules.NoAddressToGive(samePc, _p.ServerRunning(), _p.LaptopAddress(samePc))
            && StreamNightRules.GoLiveSetsUpObs(_p.ObsCollectionCurrent(), _p.ObsSetUpWhole(), SetUpThisRun))
        {
            return Stop(StreamNightRules.NoAddressForObsPcGoLive);
        }

        // WHY (29 Nov 2026, the build's review): measured whether or not OBS
        // is about to be set up - a club that set OBS up before has a blank
        // upload too, and a later night's venue is a different line.
        // Bug hunt 28 lookback: not while OBS records (see recordingNow above).
        var measured = recording ? null : await MeasureUploadIfNeededAsync(SayLive, token);

        // WHY (30 Nov 2026, bug hunt 26 #2): Set up OBS was run only when
        // HeatCaller's collection was not the one in use. A Set up OBS that
        // stopped half-way (the link to a second PC dropped, a step got no
        // answer, the collection was slow to load) had already made or
        // switched to the collection, so the next Go live skipped it and the
        // stream went out on scenes with no graphics, card or sound - or on
        // an empty scene. Now it is also run when the look says something
        // Set up OBS makes is missing. A club that is properly set up is
        // left alone, and so is an OBS that is streaming (above); one that is
        // only recording stopped above if it needed this.
        if (StreamNightRules.GoLiveSetsUpObs(_p.ObsCollectionCurrent(), _p.ObsSetUpWhole(), SetUpThisRun))
        {
            SayLive(OneClick.Words(OneClick.Step.SetUpObs));
            var (quality, note) = OneClick.QualityFor(S.StreamQualityName, S.StreamUploadMbps);

            if (!await SetUpObsAsync(askFirst: false, token, quality))
            {
                return Stop(StreamNightRules.SetUpStoppedGoLive(LastSetUpRefusal, LastSetUpWords));
            }

            if (note is not null)
            {
                SayLive(note);
            }
        }
        else if (measured is not null && !recording && !SetUpThisRun && PickedQuality() is { } fresh)
        {
            // OBS set up already: only the new quality goes in.
            // WHY (1 Dec 2026, bug hunt 32 C3): this ran the whole of Set up
            // OBS about once a race night (the measure goes stale after 8
            // hours), with nobody pressing it. That ticked "Switch OBS scenes
            // with the race" again after the director unticked it, and muted
            // OBS's Desktop Audio and Mic/Aux again after a club unmuted its
            // commentator's mic, with no word. Now only the picture and the
            // bitrate are put in, and only where OBS doesn't have them yet.
            SayLive($"Putting {fresh.Name} into OBS...");
            var put = await Task.Run(() => ObsSetup.PutQualityAsync(obs, fresh, token), token);

            if (!put.Done)
            {
                return Stop(StreamNightRules.SetUpStoppedGoLive(put.Refusal, put.Words));
            }

            if (put.Steps.Count > 0)
            {
                // What changed, and in Advanced output mode the bitrate to set by hand, on the OBS row.
                _screen.SayObs(put.Words);
            }
        }

        // WHY (1 Dec 2026, bug hunt 30 C4): the fill came only with a whole
        // Set up OBS, which Go live skips on a whole collection, so a club
        // set up before it went in kept a small camera in a corner with a
        // green light. Quietly, and never a stop.
        if (StreamNightRules.GoLiveFitsThePicture(_p.ObsCollectionCurrent(), _p.ObsSetUpWhole(), SetUpThisRun, recording))
        {
            await Task.Run(() => ObsSetup.FitThePictureAsync(obs, token), token);
        }

        Step(StreamRun.Id.FillCamera);

        if (await FillCameraAsync(obs, token) is { } doubt)
        {
            return Stop(doubt, person: true);
        }

        return true;
    }

    /// <summary>OBS onto Starting soon (P8), then its stream started when the club lets HeatCaller (decision 3).</summary>
    private async Task StartObsForGoLiveAsync(IStreamObs? obs, ObsStatus status, CancellationToken token, string then)
    {
        // WHY (30 Nov 2026, bug hunt 28 flow-1): Go live is offered while OBS
        // is still sending (YouTube ended tonight's broadcast by itself), and
        // this put OBS on Starting soon whatever it was sending. Viewers of
        // the new broadcast saw the opening card over the race, and with
        // automatic scene switching off it stayed there until Racing was
        // pressed. An OBS that is already streaming keeps its picture now,
        // and the night doesn't "want" Starting soon either.
        //
        // WHY (30 Nov 2026, bug hunt 28 lookback): that only covered OBS
        // still sending. When OBS lost YouTube mid-race, tried again and gave
        // up, the OBS to YouTube light offers Go live, and this put the
        // stream back on Starting soon in the middle of a heat - and the
        // night "wanted" it, so with automatic switching off it stayed until
        // Racing was pressed. Coming back after OBS gave up keeps OBS's
        // picture and what the night wanted, as a stream still sending does.
        var cameBack = StreamNightRules.GoLiveAfterObsGaveUp(status.GaveUpUtc, TopTailWanted, _p.UtcNow());
        var startingSoon = !cameBack
            && StreamNightRules.GoLiveShowsStartingSoon(obs is not null && status.Connected, status.Streaming, _p.ObsCollectionCurrent());

        // Bug hunt 27 lookback: the night wants Starting soon now, reachable or not (TopTailWanted).
        if (!status.Streaming && !cameBack)
        {
            TopTailWanted = ObsSetupPlan.StartingSoon;
        }

        if (startingSoon)
        {
            obs!.SwitchTo(ObsSetupPlan.StartingSoon);
        }

        // WHY (30 Nov 2026, bug hunt 26 #16): Be right back was only taken
        // off by Stop here or a second press. When the stream ended any
        // other way - Stop Streaming in OBS, OBS closed or crashed, YouTube
        // ending it - it stayed "on" in HeatCaller, and on the next Go live
        // the race's scene switches were held: viewers sat on Starting soon
        // through the racing. OBS shows Starting soon now, or a new stream
        // is about to start, so Be right back is not on.
        if (BeRightBack && StreamNightRules.GoLiveTakesBeRightBackOff(startingSoon, status.Connected, status.Streaming, cameBack))
        {
            SetBeRightBack(false);
        }

        if (status.Streaming)
        {
            // Bug hunt 30 P5: no step comes after this either, so a Stop trying not yet acted on is said to be too late.
            var tooLateAlready = _stopTryingAsked;
            _stopTryingAsked = false;
            SayLive((tooLateAlready ? TooLateToStopTryingWords + " " : string.Empty) + "OBS is already streaming. " + then);
            return;
        }

        if (S.ObsStartStopWithGoLive && obs is not null && status.Connected)
        {
            Step(StreamRun.Id.ObsSends);
            var started = await Task.Run(() => ObsSetup.StartStreamAsync(obs, token), token);

            if (!started.Done)
            {
                StepStopped(started.Words);
            }
            else if (TierTwo)
            {
                // W13: YouTube shows the stream 10-30 s after OBS starts
                // sending. The run ends here, but the page keeps the lights
                // and the line going until YouTube says it's live.
                Step(StreamRun.Id.YouTubeShows);
            }

            // WHY (1 Dec 2026, bug hunt 30 P5): Stop trying pressed while OBS
            // was starting the stream said "Stopping after this step", but no
            // step that stops comes after this one, so the stream went live
            // with Go live's usual words and nothing said the stop came too
            // late. It is said now, with what does end it. The stream itself
            // is let be, as D1 decided.
            var tooLate = started.Done && _stopTryingAsked;

            if (tooLate)
            {
                _stopTryingAsked = false;
            }

            SayLive((tooLate ? TooLateToStopTryingWords + " " : string.Empty) + started.Words + " " + then);
            return;
        }

        _screen.RunStep(new StreamRun.Report(StreamRun.Id.ObsSends, StreamRun.State.Person, "Press Start Streaming in OBS."));
        SayLive("Now press Start Streaming in OBS. " + then);
    }

    // ---------------------------------------------------------------- Stop (S5.7, S5.15, P8)

    /// <summary>The longest Stop waits for a running Test the stream to tidy up (bug hunt 29 #Y8).</summary>
    internal static readonly TimeSpan TestEndsWithin = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Ends Test the stream if it is running, and waits for it to tidy up.
    /// It then says nothing: Stop's words are the ones left (bug hunt 29 #Y8).
    /// </summary>
    internal async Task EndTheTestAsync()
    {
        if (_testStop is not { } stop)
        {
            return;
        }

        var done = _testDone;
        stop.Cancel();

        // Never held for good: a test that broke off before its tidy-up has nothing left to wait for.
        await Task.WhenAny(done, Task.Delay(TestEndsWithin));
    }

    /// <summary>
    /// Stop: asks first, then ends tonight's stream (or a broadcast left on
    /// since yesterday). True when it went ahead; false when the director
    /// answered No, or race video is off with no such broadcast to end.
    /// WHY (29 Nov 2026, bug hunt 25 #39): this came back the same way for
    /// No as for Yes, so the Stream page noted "Stop was asked" either way,
    /// and a Stop cancelled at 40 minutes showed "Stream ended" when the
    /// stream later ended by itself.
    /// </summary>
    public async Task<bool> StopStreamAsync(CancellationToken token)
    {
        // WHY (30 Nov 2026, bug hunt 26 #12, lookback): with race video
        // turned off after Go live had said "YouTube is still live with
        // yesterday's broadcast. Press Stop to end it", Stop came straight
        // back from here and yesterday's broadcast stayed on air. Race video
        // off still turns Stop away, except while that broadcast is there to
        // end. And the question said "Stop tonight's stream?" of a broadcast
        // that is not tonight's, with nothing of tonight's streaming.
        var yesterdays = YesterdaysStillLive;

        if (!S.VideoEnabled && !yesterdays)
        {
            return false;
        }

        var tonightsOn = _p.Tonight() is { Live: true } || _p.Obs()?.Status.Streaming == true;

        // WHY (1 Dec 2026, bug hunt 32 N4, N5): a Stop pressed during Test the
        // stream, with nothing of tonight's running, asked "Stop tonight's
        // stream?", put OBS on That's it for tonight, sent OBS a second stop
        // for the test stream the test had just stopped ("Stopping the stream
        // didn't work."), and the page then wrote a Stream ended summary for
        // the test. It only ends the test now (StopEndsOnlyTheTest).
        var testOnly = StopEndsOnlyTheTest;
        var testsOwnStream = _testOwnStream;

        // Bug hunt 32 lookback NL2: a test YouTube never cleared may have put
        // tonight's broadcast on air; signed in, Stop ends it there too.
        var testUnchecked = testOnly && _testUnchecked;
        var testNight = _night;
        var testEndsOnYouTube = testUnchecked && TierTwo && testNight is not null
            && ((testNight.Broadcast ?? testNight.Yesterdays)?.Id ?? testNight.SavedGoLiveId) is not null;

        if (!_screen.Confirm(testOnly ? StreamNightRules.StopTheTestQuestionFor(testUnchecked, testEndsOnYouTube) : StreamNightRules.StopQuestion(yesterdays, tonightsOn), "Stop"))
        {
            return false;
        }

        if (!testOnly)
        {
            Interlocked.Increment(ref _stopsGoneAhead); // Bug hunt 30 N3: a Go live still working stops where it is.
        }

        // Bug hunt 29 #Y8: a test still running ends first, and its tidy-up
        // (OBS's test stream stopped, its piece marked a test) is done before
        // OBS and the pieces are read below.
        await EndTheTestAsync();

        if (testOnly)
        {
            string? fromYouTube = null;

            if (testEndsOnYouTube)
            {
                // Ended if the test put it on air, let go of the stream if not (YouTubeNight.StopAsync).
                var ended = await Task.Run(() => testNight!.StopAsync(token), token);
                fromYouTube = testNight!.Words ?? (ended ? YouTubeNight.EndedOnceStartedWords : YouTubeWords.SomethingElse);
            }

            SayLive(StreamNightRules.TestStoppedWordsFor(testUnchecked, fromYouTube));
            return true;
        }

        var obs = _p.Obs();
        var status = obs?.Status ?? ObsStatus.Off;

        // Bug hunt 32 N4: the test stopped its own stream just now, and OBS's
        // word that it stopped can come after this read.
        if (testsOwnStream)
        {
            status = status with { Streaming = false };
        }
        var piece = _p.Tonight()?.Pieces.LastOrDefault(p => !p.Test);

        // Bug hunt 27 lookback: the night wants That's it for tonight now, reachable or not (TopTailWanted).
        TopTailWanted = ObsSetupPlan.ThatsIt;

        // WHY (1 Dec 2026, bug hunt 30 C2): a Stop pressed while OBS was
        // reconnecting was taken for OBS giving up, and the OBS to YouTube
        // light offered Go live in red for half an hour. Said before the stop
        // reaches OBS, so the stop it sends back - from HeatCaller or OBS's own
        // Stop Streaming - is known to be meant.
        obs?.StopIsWanted();

        // P8: the close first, so viewers see it before the picture goes.
        if (obs is not null && status.Connected && _p.ObsCollectionCurrent())
        {
            obs.SwitchTo(ObsSetupPlan.ThatsIt);
            SayLive("OBS shows That's it for tonight...");
            await _p.Delay(TimeSpan.FromSeconds(5), token);
        }

        var said = new List<string>();
        var night = _night;
        var endedOnYouTube = false;

        // Bug hunt 26 #12, lookback: or yesterday's, left on and not taken as
        // tonight's - the page says "Press Stop to end it".
        // Bug hunt 32 N2: or tonight's, named only by the saved record (SavedGoLiveId).
        if (TierTwo && night is not null && ((night.Broadcast ?? night.Yesterdays)?.Id ?? night.SavedGoLiveId) is { } onYouTube)
        {
            // WHY (29 Nov 2026, bug hunt 25 #12): the Stream page's
            // once-a-minute look could not tell this Stop from YouTube ending
            // the broadcast by itself. With "Start and stop OBS's stream with
            // Go live" unticked, a director slow to stop OBS got a red
            // "YouTube ended tonight's broadcast... Press Go live" straight
            // after a deliberate Stop, and an empty extra piece the closing
            // checklist then wanted a link for. The video is remembered as
            // ended here - from before the call, as the look can see the end
            // while this still waits on YouTube - and let go if it didn't end.
            var video = night.Yesterdays?.Id ?? night.VideoId ?? onYouTube;
            _stoppedVideo = video;
            endedOnYouTube = await Task.Run(() => night.StopAsync(token), token);

            // Bug hunt 32 lookback NL1: one YouTube was still starting is
            // ended here as soon as it has, so it stays this Stop's.
            if (!endedOnYouTube && !night.EndsOnceStarted)
            {
                _stoppedVideo = null;
            }

            said.Add(endedOnYouTube ? night.Words ?? "Tonight's YouTube broadcast has ended." : night.Words ?? YouTubeWords.SomethingElse);
        }

        if (S.ObsStartStopWithGoLive && obs is not null && status.Streaming)
        {
            said.Add((await Task.Run(() => ObsSetup.StopStreamAsync(obs, token), token)).Words);
        }
        else if (status.Streaming)
        {
            said.Add(TierTwo ? "OBS is still streaming: press Stop Streaming in OBS." : "Press Stop Streaming in OBS, and end the stream in YouTube Studio.");
        }

        // WHY (29 Nov 2026, bug hunt 25 #17): a piece only ever ended on
        // OBS's own word (or the "Stream stopped" button, hidden when signed
        // in). With OBS crashed, its PC switched off, or OBS on a second PC
        // HeatCaller never reached, Stop asked a dead link to stop and the
        // piece stayed open: the page counted LIVE for the rest of the night
        // and after a restart, and nothing on the laptop could end it. Stop
        // now ends the piece itself when it ended the YouTube broadcast, or
        // when OBS can't be reached. (Not signed in with OBS connected, the
        // piece still ends on OBS's word, as the director is told to stop it.)
        var obsReachable = obs is not null && status.Connected;

        if (StreamNightRules.StopEndsThePiece(endedOnYouTube, obsReachable) && _p.Tonight() is { Live: true } tonight)
        {
            tonight.Stopped(_p.UtcNow());

            if (!obsReachable)
            {
                // WHY (29 Nov 2026, bug hunt 25 #17, lookback): this said
                // "it has ended tonight's stream here" whether or not the
                // YouTube broadcast was ended. A club not signed in whose
                // OBS PC dropped off the Wi-Fi was never told to end the
                // stream in YouTube Studio (the "else if" above is skipped
                // once a lost link no longer counts as streaming), so the
                // broadcast could stay live after the night looked ended.
                said.Add(StreamNightRules.StoppedWithoutObsWords(endedOnYouTube));
            }
        }

        _screen.HideStreamKey();
        SetBeRightBack(false);
        SayLive(string.Join(" ", said));

        // Bug hunt 29 #Y4: an earlier video YouTube ended by itself tonight gets its chapters first.
        var owedWritten = await WriteOwedChaptersAsync(token);

        if (piece is not null && (owedWritten is null || piece.VideoId != owedWritten))
        {
            await WriteChaptersAsync(piece, ChapterVideo.Of(night), token);
        }

        return true;
    }

    /// <summary>The video the chapters go into, as it was when it was live: its id, its actualStartTime and Google's clock offset.</summary>
    internal sealed record ChapterVideo(string VideoId, DateTime ActualStartUtc, TimeSpan? GoogleClockOffset)
    {
        /// <summary>The night's video, or null when it has none (never live, or a pasted link).</summary>
        public static ChapterVideo? Of(YouTubeNight? night) =>
            night is { VideoId: { } video, ActualStartUtc: { } start } ? new ChapterVideo(video, start, night.GoogleClockOffset) : null;
    }

    // Bug hunt 29 #Y4: the video YouTube ended by itself, kept for its chapters. Window's thread only.
    private ChapterVideo? _chaptersOwed;

    /// <summary>
    /// Writes the chapters owed to a video YouTube ended by itself, once its
    /// piece has ended. The video written, or null when there was nothing to
    /// write yet.
    /// WHY (1 Dec 2026, bug hunt 29 #Y4): chapters were only ever written by
    /// Stop, for the last piece and the night's current video. When YouTube
    /// ended tonight's broadcast by itself and the director pressed Go live
    /// for a new one, Go live let go of the first video, and that first video
    /// never got its chapters - not even Copy chapters. They are written now
    /// as soon as YouTube's end is seen (NoteYouTubeEnded), and Go live and
    /// Stop write any still owed.
    /// </summary>
    internal async Task<string?> WriteOwedChaptersAsync(CancellationToken token)
    {
        if (_chaptersOwed is not { } owed
            || _p.Tonight()?.Pieces.LastOrDefault(p => !p.Test && p.VideoId == owed.VideoId) is not { EndedUtc: not null } piece)
        {
            return null;
        }

        _chaptersOwed = null;
        await WriteChaptersAsync(piece, owed, token);
        return owed.VideoId;
    }

    /// <summary>
    /// S5.15: the night's chapters. Tier 2 writes them into the video's
    /// description (once a night, merged so a second Stop doesn't double
    /// them); Tier 1, or a Tier 2 write that didn't take, gets Copy chapters.
    /// </summary>
    private async Task WriteChaptersAsync(StreamTonight.Piece piece, ChapterVideo? night, CancellationToken token)
    {
        var hidden = _p.Tonight()?.HiddenRaces ?? [];
        var races = _p.Races()
            .Where(s => s.StartedAtUtc >= piece.StartedUtc.AddMinutes(-5) && !hidden.Contains(s.Id))
            .Select(s => new StreamWiring.RaceOnLaptop(string.IsNullOrWhiteSpace(s.Label) ? "Race" : s.Label.Trim(), s.StartedAtUtc))
            .ToList();
        var results = StreamWiring.LivePageAddress(S.RelayBaseUrl, S.RelayClub) is { Length: > 0 } live
            ? live[..^"/live".Length] + "/results"
            : null;
        var tierTwo = TierTwo && night is not null && night.VideoId == piece.VideoId;
        var block = tierTwo
            ? StreamWiring.ChaptersBlock(races, piece.StartedUtc, piece.EndedUtc, night!.ActualStartUtc, night.GoogleClockOffset, piece.NudgeSeconds, S.VideoLeadInSeconds, results)
            : StreamWiring.ChaptersBlock(races, piece.StartedUtc, piece.EndedUtc, piece.StartedUtc, null, piece.NudgeSeconds, S.VideoLeadInSeconds, results);

        if (block.Length == 0)
        {
            return;
        }

        if (tierTwo && _p.YouTube() is { } api && night!.VideoId is { } video)
        {
            try
            {
                // WHY (30 Nov 2026, bug hunt 27 L17): the whole block was
                // merged in whatever its length, and a long meeting's was
                // refused by YouTube with the wrong advice. Kept within the
                // limit now, and said when the list had to be cut.
                var fitted = default(YouTubeChapters.Fitted);

                if (await Task.Run(() => api.UpdateDescriptionAsync(video, existing =>
                {
                    fitted = YouTubeChapters.MergeWithin(existing, block);
                    return fitted.Description;
                }, token), token))
                {
                    if (fitted.ChaptersAll > 0 && fitted.ChaptersKept == 0)
                    {
                        _screen.SetChapters(block, showCopyButton: true);
                        SayLive(Then(LiveWords, YouTubeWords.DescriptionFull));
                        return;
                    }

                    // Cut short, the whole list stays on Copy chapters.
                    _screen.SetChapters(block, showCopyButton: fitted.Trimmed);
                    SayLive(Then(LiveWords, fitted.Trimmed
                        ? YouTubeWords.ChaptersTrimmed(fitted.ChaptersKept, fitted.ChaptersAll)
                        : "The chapters are in the video's description on YouTube."));
                    return;
                }
            }
            catch (YouTubeException ex)
            {
                SayLive(Then(LiveWords, YouTubeWords.For(ex.Reason)));
            }
        }

        _screen.SetChapters(block, showCopyButton: true);
        SayLive(Then(LiveWords, "Press Copy chapters and paste them into the video's description in YouTube Studio."));
    }

    /// <summary>
    /// One line after another. WHY (28 Nov 2026, stream setup plan S5.15,
    /// found running Stop against fakes): a Stop with nothing to say first
    /// left the chapters line starting with a space.
    /// </summary>
    private static string Then(string before, string after) =>
        before.Trim().Length == 0 ? after : before.TrimEnd() + " " + after;

    // ---------------------------------------------------------------- Be right back (P8)

    /// <summary>Be right back, and back to the race scene on the second press.</summary>
    public void ToggleBeRightBack()
    {
        if (!S.VideoEnabled || _p.Obs() is not { Status.Connected: true } obs)
        {
            SayLive("OBS isn't connected.");
            return;
        }

        if (!_p.ObsCollectionCurrent())
        {
            SayLive("OBS has no Be right back scene yet: press Set up OBS in the Camera and OBS row first.");
            return;
        }

        if (!BeRightBack)
        {
            obs.SwitchTo(ObsSetupPlan.BeRightBack);
            SetBeRightBack(true);
            SayLive("OBS shows Be right back.");
        }
        else
        {
            var scene = _p.RaceScene();
            obs.SwitchTo(scene is { Length: > 0 } ? scene : ObsSetupPlan.Racing);
            SetBeRightBack(false);
            SayLive("Back to the race.");
        }
    }

    // ---------------------------------------------------------------- Test the stream (S6, L23)

    /// <summary>Asked before OBS is restarted with the club's key while a piece of tonight's stream is out (phase 2).</summary>
    internal const string RestartWithKeyQuestion =
        "OBS is streaming to a different stream key, so tonight's YouTube broadcast isn't getting the picture. Stop OBS's stream for a few seconds, put the club's key in and start it again?";

    /// <summary>Said when the director says no to that.</summary>
    internal const string RestartWithKeyRefused =
        "OBS is still streaming to a different stream key, so tonight's broadcast won't get the picture. Press Go live again when it can be restarted.";

    /// <summary>Said as Go live restarts OBS with the club's key (phase 2).</summary>
    internal const string RestartWithKeyWords =
        "OBS was streaming to a different stream key. Stopping it for a few seconds to put the club's key in, then starting it again...";

    /// <summary>Said when OBS didn't stop, or didn't take the key.</summary>
    internal const string RestartWithKeyFailed =
        "OBS is streaming to a different stream key and HeatCaller couldn't change it. In OBS press Stop Streaming, then press Go live again.";

    /// <summary>Stops OBS's stream, waits up to 10 s for it to stop, and puts the club's key in. True when OBS has the key and isn't streaming (phase 2).</summary>
    private async Task<bool> RestartObsWithKeyAsync(IStreamObs obs, YouTubeStream stream, CancellationToken token)
    {
        await Task.Run(() => ObsSetup.StopStreamAsync(obs, token), token);

        for (var i = 0; i < 20 && obs.Status.Streaming; i++)
        {
            await _p.Delay(TimeSpan.FromMilliseconds(500), token);
        }

        if (obs.Status.Streaming)
        {
            return false;
        }

        var pushed = await Task.Run(() => ObsSetup.PushStreamKeyAsync(obs, stream.RtmpsAddress, stream.StreamKey, token), token);
        return pushed.Done;
    }

    /// <summary>
    /// The club's YouTube stream for a signed-in test, with its key put in
    /// OBS on this PC when OBS has another and isn't streaming; or the words
    /// for why it couldn't be had (stream reliability phase 1).
    /// </summary>
    private async Task<(YouTubeStream? Stream, string? Refused)> ClubStreamForTestAsync(YouTubeLive api, IStreamObs? obs, CancellationToken token)
    {
        YouTubeStream stream;

        try
        {
            stream = await Task.Run(() => YouTubeNight.EnsureStreamAsync(api, S.YouTubeReusableStreamId, _p.Plan().Title, token, new DirectorsPress()), token);
        }
        catch (YouTubeException ex)
        {
            return (null, YouTubeWords.For(ex.Reason));
        }

        if (stream.Id != S.YouTubeReusableStreamId)
        {
            S.YouTubeReusableStreamId = stream.Id;
            S.Save();
        }

        if (obs is { Status: { Connected: true, Streaming: false }, ObsIsThisPc: true })
        {
            var has = await Task.Run(() => ObsSetup.ServiceAsync(obs, token), token);
            var inObs = StreamWiring.KeyAlreadyInObs(has, stream.RtmpsAddress, stream.StreamKey);
            StreamJournal.Note(StreamJournal.KeyCheckLine(false, true, has is null ? null : inObs, stream.StreamKey, inObs ? "test" : "key into OBS, then test"));

            if (!inObs)
            {
                var pushed = await Task.Run(() => ObsSetup.PushStreamKeyAsync(obs, stream.RtmpsAddress, stream.StreamKey, token), token);

                if (!pushed.Done)
                {
                    return (null, pushed.Words);
                }
            }
        }

        return (stream, null);
    }

    /// <summary>
    /// Says once a run, on the OBS card and in the record, that the stream
    /// goes out through a VPN (phase 4, VpnCheck). Asked when Go live or Test
    /// the stream is pressed, so a VPN turned on later is caught next time.
    /// </summary>
    private void SayVpnOnce()
    {
        if (_vpnSaid || _p.Vpn() is not { } vpn)
        {
            return;
        }

        _vpnSaid = true;
        _screen.SayObs(VpnCheck.Words(vpn));
        StreamJournal.Note("The internet goes through a VPN: " + vpn + ".");
    }

    private bool _vpnSaid;

    public async Task TestTheStreamAsync(CancellationToken token)
    {
        if (!S.VideoEnabled || _p.Tonight() is not { } tonight)
        {
            SayLive("Turn on race video first: press Turn it on at the top of the Stream page.");
            return;
        }

        // WHY (1 Dec 2026, bug hunt 31 N4): the test never looked at tonight's
        // broadcast. Go live had bound it to the club's key, set to start and
        // stop by itself, so a test with it still waiting (OBS failed to
        // start, or Stop before it went live) put it on air under tonight's
        // title, and YouTube ended it when the test stopped.
        // WHY (1 Dec 2026, bug hunt 31 lookback NL1, NL2): held by the
        // night's own copy of the broadcast, which was never let go, so one
        // deleted in YouTube Studio or found over held the test all night;
        // and the words said to try again or delete it, which changed
        // nothing. YouTube is asked at the press now, whenever anything may
        // hold the stream, and let go of it if it still does, so trying again
        // and deleting it both work. When YouTube can't be asked, the
        // director is asked instead.
        // WHY (1 Dec 2026, bug hunt 32 N1): signed in, but before the
        // start-up look-up had made tonight's night, nothing was asked and the
        // test went out with tonight's saved broadcast still bound. The night
        // is made here, as Go live makes it, so its saved record is asked about.
        var hold = (TierTwo ? NightFor() : _night) is { } night ? await night.LetGoOfTheStreamAsync(token) : YouTubeStreamHold.Free;

        if (StreamNightRules.TestHeldFor(_night?.State, hold) is { } held
            && (StreamNightRules.TestAskWithoutYouTube(_night?.State, hold) is not { } ask || !_screen.Confirm(ask, "Test the stream")))
        {
            SayLive(held);
            return;
        }

        // WHY (1 Dec 2026, bug hunt 32 lookback NL2): a Stop during a test
        // that went ahead with "Test anyway?", or signed out with tonight's
        // broadcast saved, said "Nothing went out on tonight's broadcast" and
        // never ended it on YouTube, though the test's stream on the club's
        // key may have put it on air. Kept, so that Stop says what it knows.
        _testUnchecked = StreamNightRules.TestWentUnchecked(
            hold,
            !TierTwo && _night is null && YouTubeNight.StreamHoldToAsk(null, null, _p.NightStore().Load(), _p.Plan().NightId, null) is not null);

        // L23: the test hides the open piece from phones while it runs.
        if (tonight.Pieces.LastOrDefault() is { EndedUtc: null, Test: false, VideoId.Length: > 0 }
            && !_screen.Confirm(
                "Tonight's stream is live with its link. Testing hides it from drivers' phones for up to two minutes. Test anyway?",
                "Test the stream"))
        {
            return;
        }

        // 1 Dec 2026 (NetworkReach): the test would only find the OBS PC
        // kept out after a minute; it is let in first, as Go live does.
        var obsElsewhere = !_p.ObsOnThisPc();

        if (obsElsewhere && await LetObsPcInAsync(token) is { } keptOut)
        {
            SayLive(keptOut);
            _screen.Tell(keptOut, "Test the stream");
            return;
        }

        var obs = _p.Obs();
        var startedObs = false;
        var marked = -1;
        _screen.ShowTesting(true);
        SayVpnOnce();

        // Bug hunt 29 #Y8: from here, so a Stop while OBS starts is seen too.
        using var stop = new CancellationTokenSource();
        var testEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _testStop = stop;
        _testDone = testEnded.Task;
        SayLive("Testing the stream, from the camera to drivers' phones. This takes about a minute.");

        // Bug hunt 26 #7: from before OBS is asked to start, so the piece the test's own stream opens is after it.
        var testBegan = _p.UtcNow();
        _testBegan = testBegan;
        _testOwnStream = false;

        // Phase 1 (3 Dec 2026, plans/stream-reliability-plan.md): signed in,
        // the test checks the club's own YouTube stream, so it needs that
        // stream and its key in OBS first, as Go live does. Nothing public is
        // made: a stream is only a key, with no broadcast on it.
        // WHY (3 Dec 2026, phase 1 lookback): when YouTube gave no answer at
        // the press and the director said Test anyway, tonight's broadcast
        // may still be bound and go live, and YouTube may not answer this
        // either. That test keeps the old checks (the box and the link).
        var (clubStream, youTubeRefused) = TierTwo && !_testUnchecked && _p.YouTube() is { } api
            ? await ClubStreamForTestAsync(api, obs, token)
            : (null, null);
        _screen.ShowStudioTick(clubStream is null && youTubeRefused is null);

        if (obs is { Status: { Connected: true, Streaming: false } })
        {
            if (S.ObsStartStopWithGoLive)
            {
                _testOwnStream = true; // Bug hunt 32 N4: from before OBS is asked, so a Stop while it starts knows.
                startedObs = (await Task.Run(() => ObsSetup.StartStreamAsync(obs, token), token)).Done;
            }
            else
            {
                SayLive("Press Start Streaming in OBS (to the club's test stream, or tonight's), and the test carries on.");
            }
        }

        // WHY (1 Dec 2026, bug hunt 29 #Y8): nothing in this loop noticed a
        // Stop. It ran to its two minutes, held Go live with "Wait for Test
        // the stream to finish", then said "The test didn't pass: Not
        // finished in time" over Stop's own words. Stop now ends the test
        // (EndTheTestAsync): the loop leaves at once, tidies up as before,
        // and says nothing. (Set up above, before OBS is asked to start.)
        _testing = true;
        long firstBytes = -1;
        StreamRun.Report? said = null;
        bool? overlay = null, sound = null;
        var started = _p.UtcNow();
        DateTime? sendingSince = null, askedYouTube = null;
        string? streamStatus = null;
        (bool? Passed, string Words) verdict = (null, string.Empty);

        try
        {
            while (true)
            {
                if (stop.IsCancellationRequested)
                {
                    break;
                }

                try
                {
                    using var either = CancellationTokenSource.CreateLinkedTokenSource(token, stop.Token);
                    await _p.Delay(TimeSpan.FromSeconds(2), either.Token);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested && !token.IsCancellationRequested)
                {
                    break;
                }

                if (stop.IsCancellationRequested)
                {
                    break;
                }

                var status = obs?.Status ?? ObsStatus.Off;
                var pieces = tonight.Pieces;
                var index = pieces.Count - 1;
                var open = index >= 0 && pieces[index].EndedUtc is null ? pieces[index] : null;

                // L23: the test's piece shows only on the director's own link.
                if (open is not null && !open.Test && marked < 0)
                {
                    tonight.SetPieceTest(index, true);
                    marked = index;
                    _screen.AskTheRelaySoon();
                }

                if (status.Streaming && firstBytes < 0)
                {
                    firstBytes = status.Bytes;
                }

                // Phase 1: once OBS's bytes grow, YouTube is asked about the
                // club's stream every 4 s or so (1 unit of the day's allowance each).
                var growing = firstBytes >= 0 && status.Bytes > firstBytes;
                sendingSince = growing ? sendingSince ?? _p.UtcNow() : null;

                if (clubStream is not null && growing && streamStatus != "active"
                    && (askedYouTube is null || _p.UtcNow() - askedYouTube >= TimeSpan.FromSeconds(4)) && _p.YouTube() is { } asking)
                {
                    askedYouTube = _p.UtcNow();

                    try
                    {
                        streamStatus = (await Task.Run(() => asking.GetStreamAsync(clubStream.Id, token), token))?.StreamStatus ?? streamStatus;
                    }
                    catch (YouTubeException)
                    {
                        // Written by the flight recorder; asked again next time round.
                    }
                }

                overlay = overlay == true || await _p.PageAnswers($"overlay/{OverlayLayouts.AutoId}", token);
                sound = !S.StreamMixEnabled ? null : sound == true ? true : await _p.PageAnswers(ObsSetupPlan.StreamAudioPath.TrimStart('/'), token);

                // L10: with OBS on another PC, the graphics pass only once
                // that PC has asked this laptop for them since the test began.
                var asked = _p.ObsPcAskedUtc();
                var loaded = asked is { } a && a >= testBegan ? true
                    : _p.UtcNow() - testBegan >= NetworkReach.SeenWithin ? false
                    : (bool?)null;
                var reach = obsElsewhere && _p.Reach() is { } snap ? NetworkReach.For(snap) : NetworkReach.Verdict.NotKnown;

                var facts = new StreamWiring.TestFacts
                {
                    ObsConnected = status.Connected,
                    ObsStreaming = status.Streaming,
                    ObsBytesGrowing = firstBytes >= 0 && status.Bytes > firstBytes,
                    OverlayAnswered = overlay,
                    ObsPcElsewhere = obsElsewhere,
                    ObsPcLoaded = loaded,
                    ObsPcKeptOutWords = reach is NetworkReach.Verdict.Fine or NetworkReach.Verdict.NotKnown or NetworkReach.Verdict.NotSeen
                        ? string.Empty
                        : NetworkReach.Words(reach, _p.Reach()?.Port ?? 8080),
                    SoundAnswered = sound,
                    YouTubeConfirmed = _screen.YouTubeStudioShowsPicture,
                    VideoId = open?.VideoId ?? string.Empty,
                    LinkCheck = _p.LinkCheck(open?.VideoId ?? string.Empty),
                    RelayLiveVideo = _p.RelayLiveVideo(),
                    PublishingOn = S.RelayEnabled,
                    SignedIn = clubStream is not null || youTubeRefused is not null,
                    YouTubeGetsPicture = youTubeRefused is not null ? false : StreamWiring.YouTubeGetsPictureFrom(streamStatus, _p.UtcNow() - sendingSince),
                    YouTubeRefused = youTubeRefused,
                };

                var lines = StreamWiring.TestLines(facts);
                // Phase 0: the test's checks, each time one changes.
                StreamJournal.Changed("test", "Test the stream: " + string.Join(" ", lines.Select(l => (l.Passed switch { true => "[ok]", false => "[no]", _ => "[..]" }) + " " + l.Words)));
                _screen.ShowTestLines(
                    string.Join(Environment.NewLine, lines.Select(l => (l.Passed switch { true => "✓ ", false => "✗ ", _ => "… " }) + l.Words)),
                    StreamTonight.TestVideoLink(StreamWiring.LivePageAddress(S.RelayBaseUrl, S.RelayClub), tonight.TestToken));
                verdict = StreamWiring.TestVerdict(lines, timeUp: _p.UtcNow() - started >= TimeSpan.FromMinutes(2));

                // The check it's at, for the page's lights and line
                // (plans/stream-wait-motion-plan.md). Ticking "YouTube Studio
                // shows the picture" is the person's turn, and so is
                // pressing Start Streaming when HeatCaller doesn't start OBS.
                if (verdict.Passed is null && StreamRun.TestStepFor(lines) is { } at)
                {
                    var persons = at == StreamRun.Id.TestStudio || (at == StreamRun.Id.TestSending && !startedObs && !status.Streaming);
                    var now = new StreamRun.Report(at, persons ? StreamRun.State.Person : StreamRun.State.Running);

                    if (now != said)
                    {
                        _screen.RunStep(now);
                        said = now;
                    }
                }
                else if (verdict.Passed == false)
                {
                    StepStopped(verdict.Words);
                }
                else if (verdict.Passed == true && StreamNightRules.TestPassedOnPersonsTurn(said) is { } done)
                {
                    // WHY (30 Nov 2026, bug hunt 28 flow-4): the run only turns
                    // a running step done as it ends. When the director's tick
                    // in YouTube Studio was the last check to pass, that step
                    // was left as the person's turn, so for a minute after
                    // "Stream tested" the line and the YouTube light still
                    // said the test was waiting on the director.
                    _screen.RunStep(done);
                    said = done;
                }

                if (verdict.Passed is not null)
                {
                    break;
                }
            }
        }
        finally
        {
            _testing = false;
            _testOwnStream = false;
            _testUnchecked = false;

            if (startedObs && obs is not null)
            {
                // The test's own piece stays a test piece: phones never see it.
                await Task.Run(() => ObsSetup.StopStreamAsync(obs, CancellationToken.None), CancellationToken.None);

                // WHY (30 Nov 2026, bug hunt 26 #7): the piece is marked a
                // test by the loop above, two seconds in at the soonest. A
                // test that failed on its first look (publishing off, the
                // graphics page not answering) ended before that, and its
                // piece was left looking like a real one with no link: the
                // page said "One piece of tonight's stream has no YouTube
                // link" and offered Paste the link for the rest of the night.
                // Every piece the test's own stream opened is marked here.
                tonight.MarkTestSince(testBegan);
            }
            else if (marked >= 0)
            {
                tonight.SetPieceTest(marked, false);
            }

            _screen.ShowTesting(false);

            if (ReferenceEquals(_testStop, stop))
            {
                _testStop = null;
            }

            testEnded.TrySetResult();
        }

        // Bug hunt 29 #Y8: stopped by Stop, whose own words stay.
        if (stop.IsCancellationRequested)
        {
            // Bug hunt 29 lookback: the step it was at closes as stopped, not done (StreamRun.StoppedByStop).
            _screen.RunStep(StreamRun.StoppedByStop());
            return;
        }

        if (verdict.Passed == true)
        {
            TestedUtc = _p.UtcNow();
            SayLive($"Stream tested at {AppTime.TimeOfDay(_p.UtcNow().ToLocalTime())}: {verdict.Words}");
        }
        else
        {
            SayLive("The test didn't pass: " + verdict.Words);
        }
    }
}

/// <summary>
/// The rules under the Stream page's end states and its background watch
/// (29 Nov 2026, bug hunt 25), kept away from the window so they can be
/// tested without one.
/// </summary>
internal static class StreamNightRules
{
    /// <summary>What of the club's YouTube choices changed for a kept night (bug hunt 29 lookback).</summary>
    internal sealed record KeptNightChange(bool Privacy, bool KidsForNextStream, bool LatencyForNextStream)
    {
        public bool Any => Privacy || KidsForNextStream || LatencyForNextStream;
    }

    /// <summary>
    /// Pure (bug hunt 29 lookback): what changed between the plan last dealt
    /// with (<paramref name="seen"/>) and the club's settings now, for a night
    /// kept through it. Who can watch goes to tonight's broadcast whenever it
    /// changes (the night only sends it when YouTube has another). Made for
    /// kids and the latency, which YouTube won't change on a broadcast
    /// already made, are said as for the next stream - once each change,
    /// and not at all when put back to what tonight's was made with
    /// (<paramref name="madeWith"/>). Nothing else counts (the race night,
    /// the title): those make a new night once this one is over.
    /// </summary>
    internal static KeptNightChange KeptNightChangeFor(YouTubeNightPlan madeWith, YouTubeNightPlan seen, YouTubeNightPlan now)
    {
        var privacy = !string.Equals(YouTubeLive.PrivacyFor(seen.Privacy), YouTubeLive.PrivacyFor(now.Privacy), StringComparison.Ordinal);
        var kids = now.MadeForKids != seen.MadeForKids && now.MadeForKids != madeWith.MadeForKids;
        var latency = YouTubeLive.LatencyFor(now.Latency) is var wanted
            && wanted != YouTubeLive.LatencyFor(seen.Latency) && wanted != YouTubeLive.LatencyFor(madeWith.Latency);
        return new KeptNightChange(privacy, kids, latency);
    }

    /// <summary>
    /// Pure (bug hunt 29 #Y7): the club's stream key has been shown for this
    /// stream before - in this run, or in an earlier one that went on past it
    /// (AppSettings.YouTubeKeyShownForStreamId) - to the same OBS PC.
    /// <paramref name="shownThisRun"/> and <paramref name="shownBefore"/> are
    /// what <see cref="KeyShownFor"/> gave when the key was shown.
    /// </summary>
    internal static bool KeyShownBefore(string? shownThisRun, string? shownBefore, string streamId, string? obsHost) =>
        streamId.Length > 0
        && KeyShownFor(streamId, obsHost) is var shown
        && (string.Equals(shownThisRun, shown, StringComparison.Ordinal) || string.Equals(shownBefore, shown, StringComparison.Ordinal));

    /// <summary>
    /// Pure: what is remembered when the key is shown - the club's stream id
    /// and the OBS PC's address it was shown for ("stream-1@192.168.1.30").
    /// WHY (1 Dec 2026, bug hunt 29 lookback): the stream id alone was
    /// remembered, so an OBS on a new second PC (Video's OBS address
    /// changed) was taken as already holding the key and never shown it:
    /// Go live went on, OBS sent nothing, and nothing said why. The OBS PC's
    /// address is part of it now, so a new OBS PC is shown the key once.
    /// (OBS installed again on the same PC keeps its address, so it is not
    /// told apart.)
    /// </summary>
    internal static string KeyShownFor(string streamId, string? obsHost) =>
        streamId + "@" + (obsHost ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>What Stop says when it ended tonight's stream without OBS (bug hunt 25 #17).</summary>
    internal const string EndedHereWords = "HeatCaller can't reach OBS, so it has ended tonight's stream here. If OBS is still streaming, press Stop Streaming in OBS.";

    /// <summary>
    /// The same Stop when the YouTube broadcast was not ended from here (not
    /// signed in, or YouTube didn't take it): only this laptop's side is
    /// closed, and the stream itself is still the director's to end.
    /// </summary>
    internal const string ClosedHereOnlyWords = "HeatCaller can't reach OBS, so it has closed tonight's stream on this laptop only. If OBS is still streaming, press Stop Streaming in OBS, and end the stream in YouTube Studio.";

    /// <summary>
    /// What Stop says when OBS can't be reached (bug hunt 25 #17, lookback):
    /// "ended" only when the YouTube broadcast really was ended from here.
    /// </summary>
    internal static string StoppedWithoutObsWords(bool endedOnYouTube) => endedOnYouTube ? EndedHereWords : ClosedHereOnlyWords;

    /// <summary>
    /// Whether Stop ends the open piece itself rather than waiting for OBS's
    /// word (bug hunt 25 #17): when it ended the YouTube broadcast, or when
    /// OBS can't be reached to be stopped or to say it has stopped.
    /// </summary>
    internal static bool StopEndsThePiece(bool endedOnYouTube, bool obsReachable) => endedOnYouTube || !obsReachable;

    /// <summary>
    /// Starts YouTube's guard again when it is due: true when it was, and
    /// <paramref name="nightId"/> is then the night held (bug hunt 25 #43).
    /// With the allowance not used up, that is each new race night, which
    /// only clears the waits left over from last night's errors. With the
    /// allowance used up, it is when YouTube's own day has turned since
    /// that was first seen (<paramref name="goneSeenUtc"/>, kept by the
    /// caller and noted here), and not before.
    /// WHY (30 Nov 2026, bug hunt 26 #20): a used-up allowance was let go at
    /// the new race night, 6am on the laptop's clock. YouTube's allowance
    /// comes back at midnight Pacific time. For a club in Britain that is
    /// 8am: the 6am start let one call through, YouTube refused it, and
    /// HeatCaller then held off until the next 6am, so a Sunday daytime
    /// meeting was refused all day though the allowance was back at 8am. For
    /// a club in Australia it comes back about 6pm, and HeatCaller held off
    /// until 6am. Nothing is asked against a spent allowance: the first call
    /// after YouTube's day turns is the only one that finds out, and if
    /// YouTube still says no, HeatCaller holds off until its next day.
    /// </summary>
    internal static bool NewNightStartsTheGuard(ref string heldNightId, ref DateTime? goneSeenUtc, string nightId, DateTime nowUtc, QuotaGuard guard)
    {
        if (guard.QuotaGone)
        {
            goneSeenUtc ??= nowUtc;

            if (!YouTubeDayTurned(goneSeenUtc.Value, nowUtc))
            {
                return false;
            }

            guard.Reset();
            goneSeenUtc = null;
            heldNightId = nightId;
            return true;
        }

        goneSeenUtc = null;

        if (nightId == heldNightId)
        {
            return false;
        }

        guard.Reset();
        heldNightId = nightId;
        return true;
    }

    /// <summary>
    /// How long past YouTube's midnight the allowance is taken to be back.
    /// A laptop clock a little fast would otherwise ask just before it is,
    /// be refused, and hold off for a whole day more.
    /// </summary>
    internal static readonly TimeSpan YouTubeDayMargin = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Whether YouTube's day has turned between <paramref name="seenUtc"/>
    /// and <paramref name="nowUtc"/> (bug hunt 26 #20), with YouTubeDayMargin
    /// to spare. Never for a clock that went backwards.
    /// </summary>
    internal static bool YouTubeDayTurned(DateTime seenUtc, DateTime nowUtc) =>
        YouTubeDayOf(nowUtc - YouTubeDayMargin) > YouTubeDayOf(seenUtc);

    /// <summary>
    /// The day on YouTube's own calendar for a UTC time: the date in Pacific
    /// time, where YouTube's daily allowance starts again at midnight (bug
    /// hunt 26 #20). Pacific time is 8 hours behind UTC, and 7 while the
    /// United States' daylight saving runs: from 2am on the second Sunday of
    /// March (10:00 UTC) to 2am on the first Sunday of November (09:00 UTC).
    /// Worked out here, not from Windows' time zones, so it is the same on
    /// every laptop wherever its own clock is set.
    /// </summary>
    internal static DateOnly YouTubeDayOf(DateTime utc)
    {
        if (utc.Kind == DateTimeKind.Local)
        {
            utc = utc.ToUniversalTime();
        }

        var summerFrom = NthSunday(utc.Year, 3, 2).AddHours(10);
        var summerTo = NthSunday(utc.Year, 11, 1).AddHours(9);
        var behind = utc >= summerFrom && utc < summerTo ? 7 : 8;
        return DateOnly.FromDateTime(utc.AddHours(-behind));
    }

    /// <summary>Midnight starting the <paramref name="nth"/> Sunday of a month.</summary>
    private static DateTime NthSunday(int year, int month, int nth)
    {
        var first = new DateTime(year, month, 1);
        var toSunday = ((int)DayOfWeek.Sunday - (int)first.DayOfWeek + 7) % 7;
        return first.AddDays(toSunday + 7 * (nth - 1));
    }

    /// <summary>
    /// True when OBS is on another PC, the phone pages server is running,
    /// and there is still no address to give that PC (bug hunt 26 #23): not
    /// the same as the server being off. The main window's own buttons use
    /// the same rule (MainForm.NoAddressToGive).
    /// </summary>
    internal static bool NoAddressToGive(bool samePc, bool serverRunning, string? laptopBase) =>
        !samePc && serverRunning && laptopBase is null;

    /// <summary>What Set up OBS says then: the main window's sentence (MainForm.NoAddressForObsPc), word for word.</summary>
    internal const string NoAddressForObsPc =
        "This laptop has no network address the OBS PC can reach it at. Put this laptop and the OBS PC on the same network (the same Wi-Fi, or a cable between them), then press Set up OBS again.";

    /// <summary>
    /// Go live or Fix all with OBS only recording and needing to be set up
    /// (bug hunt 28 flow-3): OBS can't be set up while it records.
    /// </summary>
    internal const string RecordingStopsSetUp =
        "OBS is recording, so HeatCaller can't set it up now. Stop the recording in OBS, then press Go live again.";

    /// <summary>The same, when it stops Fix both or Fix all (bug hunt 28 lookback): never sent to Go live.</summary>
    internal const string RecordingStopsSetUpFix =
        "OBS is recording, so HeatCaller can't set it up now. Stop the recording in OBS, then press the Fix button again.";

    /// <summary>
    /// Whether this Go live is the stream coming back after OBS lost YouTube,
    /// tried again and gave up (bug hunt 28 lookback): within the time the
    /// OBS to YouTube light offers Go live for it (StreamChain.GaveUpShownFor).
    /// The night is under way then, so Starting soon is not put on air -
    /// unless Stop was pressed since (the night wants That's it for
    /// tonight), when Go live opens on Starting soon as any new stream does.
    /// </summary>
    internal static bool GoLiveAfterObsGaveUp(DateTime? gaveUpUtc, string topTailWanted, DateTime nowUtc) =>
        gaveUpUtc is { } gaveUp && nowUtc - gaveUp < StreamChain.GaveUpShownFor
        && topTailWanted != ObsSetupPlan.ThatsIt;

    /// <summary>
    /// Whether Go live puts OBS on Starting soon (P8): connected, on
    /// HeatCaller's collection, and not already streaming - an OBS that is
    /// sending keeps its picture (bug hunt 28 flow-1).
    /// </summary>
    internal static bool GoLiveShowsStartingSoon(bool obsConnected, bool obsStreaming, bool collectionCurrent) =>
        obsConnected && !obsStreaming && collectionCurrent;

    /// <summary>
    /// The opening or closing card still wanted now (bug hunt 29 C1,
    /// lookback): That's it for tonight belongs to the race night it was
    /// asked on, and is let go at 6am.
    /// </summary>
    internal static string TopTailStillWanted(string wanted, DateTime askedNight, DateTime nightNow) =>
        wanted == ObsSetupPlan.ThatsIt && askedNight != nightNow ? string.Empty : wanted;

    /// <summary>
    /// What the night wants once a race scene is sent to OBS (bug hunt 28
    /// flow-2): Starting soon and That's it for tonight are over; Be right
    /// back stays until its own press.
    /// </summary>
    internal static string TopTailAfterRaceScene(string wanted) =>
        wanted == ObsSetupPlan.StartingSoon || wanted == ObsSetupPlan.ThatsIt ? string.Empty : wanted;

    /// <summary>
    /// What the night wants once the director picks a scene by hand (bug
    /// hunt 28 flow-2): an opening or closing card picked is wanted; any
    /// other scene means the race's scenes. Be right back is left to
    /// SetBeRightBack, so picking it here changes nothing.
    /// </summary>
    internal static string TopTailAfterHandPick(string wanted, string scene)
    {
        var picked = (scene ?? string.Empty).Trim();

        if (picked == ObsSetupPlan.BeRightBack)
        {
            return wanted;
        }

        return ObsSetupPlan.TopTailScenes.Contains(picked, StringComparer.Ordinal) ? picked : string.Empty;
    }

    /// <summary>
    /// Test the stream passed while the last step it said was the person's
    /// turn (bug hunt 28 flow-4): that step, now done. Null when there is
    /// nothing to put right.
    /// </summary>
    internal static StreamRun.Report? TestPassedOnPersonsTurn(StreamRun.Report? said) =>
        said is { State: StreamRun.State.Person } ? said with { State = StreamRun.State.Done } : null;

    /// <summary>The same, when it stops Go live or Fix all.</summary>
    internal const string NoAddressForObsPcGoLive =
        "This laptop has no network address the OBS PC can reach it at. Put this laptop and the OBS PC on the same network (the same Wi-Fi, or a cable between them), then press Go live again.";

    /// <summary>
    /// Whether tonight's broadcast object is kept when one is asked for (bug
    /// hunt 26 #13): always while the plan is the same; and through a change
    /// of plan while it is on its way or live, so a setting changed mid-stream
    /// never swaps it - but only on the race night it was made for, or while
    /// a piece of its stream is still open (Stop and the chapters need it).
    /// A night left waiting for live from an earlier race night is not kept.
    /// And a Live night is kept while the piece that just ended still
    /// carries its video (bug hunt 26 #13, lookback; EndedPieceStillCarries),
    /// so Go live after a brief OBS stop past 6am carries on in the same
    /// broadcast. Never a Live night with nothing of its stream held.
    /// </summary>
    internal static bool KeepsTheNight(bool samePlan, YouTubeNightState state, bool sameRaceNight, bool pieceOpen, bool endedPieceStillCarries = false) =>
        samePlan
        || (state is YouTubeNightState.Preparing or YouTubeNightState.WaitingForLive or YouTubeNightState.Live
            && (sameRaceNight || pieceOpen))
        || (state == YouTubeNightState.Live && endedPieceStillCarries);

    /// <summary>
    /// Whether tonight's last piece has ended, carries the live night's
    /// video, and a stream starting now would still join it
    /// (StreamTonight.JoinWindow, five minutes from its end) - so Go live
    /// carries on in the same broadcast and the new piece is joined back
    /// onto it (StreamTonight.JoinBackOnto). Pure.
    /// WHY (30 Nov 2026, bug hunt 26 #13, lookback): not the half hour the
    /// ended piece is held for sending (StreamTonight.EndedGrace). Past the
    /// five minutes a new piece lets the earlier night go and stands alone:
    /// kept then, the night would never "go live" again and that piece would
    /// never get its video. And never for a broadcast that began 20 hours
    /// ago or more (YouTubeNight.LeftOnAfter): its piece is an earlier
    /// night's and is thrown away.
    /// </summary>
    /// <param name="nightVideo">The live night's video id.</param>
    /// <param name="nightStartedUtc">When that broadcast went live, on the laptop's clock.</param>
    internal static bool EndedPieceStillCarries(IReadOnlyList<StreamTonight.Piece>? pieces, string? nightVideo, DateTime? nightStartedUtc, DateTime nowUtc) =>
        !string.IsNullOrEmpty(nightVideo)
        && pieces is { Count: > 0 }
        && pieces[^1] is { EndedUtc: { } ended, Test: false } last
        && last.VideoId == nightVideo
        && nowUtc - ended < StreamTonight.JoinWindow
        && !StreamTonight.StartsItsOwnNight(pieces, nowUtc)
        && !(nightStartedUtc is { } started && nowUtc - started >= YouTubeNight.LeftOnAfter);

    /// <summary>
    /// A start time for the Going live card: the time alone when it is
    /// today's, "yesterday" with it when it was yesterday's, else the day
    /// (bug hunt 26 #12, lookback). Both on the laptop's clock. Pure.
    /// </summary>
    internal static string SinceWords(DateTime sinceLocal, DateTime nowLocal)
    {
        var time = AppTime.TimeOfDay(sinceLocal);
        var days = (nowLocal.Date - sinceLocal.Date).Days;

        return days switch
        {
            0 => time,
            1 => time + " yesterday",
            _ => time + " on " + sinceLocal.ToString("dddd d MMMM", System.Globalization.CultureInfo.CurrentCulture),
        };
    }

    /// <summary>
    /// What stops Go live when Set up OBS did not go through (bug hunt 26
    /// #23, lookback): a refusal is said as it was, ending "press Go live
    /// again"; a run that began and did not finish quotes what it ended on.
    /// WHY: Go live always quoted "what the last Set up OBS ended on", which
    /// a refusal never set, so it quoted the run before: "Set up OBS didn't
    /// finish: OBS is set up for HeatCaller."
    /// </summary>
    /// <param name="refusal">StreamNightFlow.LastSetUpRefusal.</param>
    /// <param name="endedOn">StreamNightFlow.LastSetUpWords.</param>
    internal static string SetUpStoppedGoLive(string? refusal, string? endedOn)
    {
        const string setUpAgain = "press Set up OBS again.";
        const string goLiveAgain = "press Go live again.";

        if (refusal is { Length: > 0 })
        {
            return refusal.EndsWith(setUpAgain, StringComparison.Ordinal)
                ? refusal[..^setUpAgain.Length] + goLiveAgain
                : refusal + " Then " + goLiveAgain;
        }

        return "Set up OBS didn't finish: " + (endedOn is { Length: > 0 } ? endedOn : "see the Camera and OBS row.") + " Then " + goLiveAgain;
    }

    /// <summary>
    /// What Stop asks before it goes ahead (bug hunt 26 #12, lookback):
    /// "Stop tonight's stream?" as always, except when the only thing on is
    /// a YouTube broadcast left on since yesterday, which is not tonight's
    /// stream. Pure.
    /// </summary>
    /// <param name="yesterdaysStillLive">StreamNightFlow.YesterdaysStillLive.</param>
    /// <param name="tonightsOn">A piece of tonight's stream is open, or OBS is streaming.</param>
    internal static string StopQuestion(bool yesterdaysStillLive, bool tonightsOn) =>
        yesterdaysStillLive && !tonightsOn ? "End yesterday's YouTube broadcast?" : "Stop tonight's stream?";

    /// <summary>
    /// True when the club has a saved camera and OBS's list, as just read,
    /// does not hold it or holds it greyed out (bug hunt 26 #4, lookback):
    /// unplugged, or OBS opened before it was plugged in. Pure.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 26, merged with the camera watch): this
    /// wanted the saved camera's exact id. The club's camera plugged into
    /// another USB socket has another id, so it read as away: Go live and
    /// Find cameras treated the club's own camera as a stand-in and would
    /// not remember it, and the tick said "isn't plugged in" over its
    /// picture. The same name, listed and usable, counts now (the one rule,
    /// ObsSetup.ListedCamera), as it does for the camera watch.
    /// </remarks>
    internal static bool SavedCameraIsAway(string? saved, IReadOnlyList<ObsCamera> cameras) =>
        saved is { Length: > 0 } && ObsSetup.ListedCamera(saved, cameras) is null;

    /// <summary>
    /// Whether the club's saved camera goes back into OBS in place of the
    /// one the camera source names (bug hunt 26 #4, lookback): OBS lists the
    /// saved one again, and the one in OBS is the stand-in HeatCaller put
    /// there - or, after a restart when that is no longer known, the
    /// laptop's own camera while the saved one is a plug-in camera. Any
    /// other camera in OBS was picked by a person and is left alone. Pure.
    /// </summary>
    /// <param name="inObs">The camera the source names.</param>
    /// <param name="standIn">The stand-in HeatCaller put in this run, or null.</param>
    /// <param name="laptopCameraGivesWay">
    /// Whether the laptop's own camera gives way when it isn't known to be
    /// HeatCaller's stand-in. WHY (30 Nov 2026, bug hunt 27 L3): since the
    /// 5-second camera watch (#399) asked this, a laptop camera the director
    /// picked in OBS itself, because the Facecam was playing up, was undone
    /// within seconds, mid-stream too, every time. True only where it was
    /// asked before (connecting to OBS, Go live, Set up OBS); the watch
    /// passes false and swaps back only a stand-in HeatCaller put in.
    /// </param>
    internal static bool GoesBackToSavedCamera(string? inObs, string? standIn, string? saved, IReadOnlyList<ObsCamera> cameras, bool laptopCameraGivesWay = true)
    {
        // WHY (30 Nov 2026, bug hunt 26, merged with the camera watch): the
        // saved camera was looked for by its exact id. Back in another USB
        // socket it was "not away" (SavedCameraIsAway) and yet never found
        // here, so the stand-in stayed in OBS and was then remembered over
        // the club's camera. Found by the one rule now; and when the camera
        // in OBS and the saved one are the same listed camera (the same
        // camera under its old and new id), there is nothing to go back to.
        if (saved is not { Length: > 0 } || inObs is not { Length: > 0 } || inObs == saved
            || ObsSetup.ListedCamera(saved, cameras) is not { } club
            || ObsSetup.ListedCamera(inObs, cameras) == club)
        {
            return false;
        }

        if (inObs == standIn)
        {
            return true;
        }

        return laptopCameraGivesWay && cameras.FirstOrDefault(c => c.DeviceId == inObs) is { } now
            && CameraPick.IsBuiltIn(now.Name) && !CameraPick.IsBuiltIn(club.Name);
    }

    /// <summary>
    /// What is said when the club's saved camera is away (bug hunt 26 #4,
    /// lookback), with its name when one was saved, and the camera OBS is
    /// showing in its place when there is one.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, asked by Asher after bug hunt 26): with no camera
    /// in its place this always said "Plug it in, then press Find cameras",
    /// while the Camera and OBS light, for the same unplugged camera, said
    /// to press Restart camera - and with no other camera listed Find
    /// cameras has nothing to find. With nothing showing in its place it is
    /// now the light's own sentence (StreamChain.CameraUnpluggedWords), by
    /// what OBS lists (<paramref name="otherToFind"/>, CameraToFind). The
    /// words for a camera already standing in are as they were.
    /// </remarks>
    /// <param name="otherToFind">Only read with nothing showing: CameraToFind's answer. Null, no other camera, says only "Plug it back in".</param>
    internal static string CameraAwayWords(string? savedName, string? showingName, string? otherToFind = null)
    {
        var name = (savedName ?? string.Empty).Trim();
        var away = (name.Length > 0 ? $"Your camera ({name})" : "Your camera") + " isn't plugged in, or OBS was opened before it was.";
        var showing = (showingName ?? string.Empty).Trim();

        return showing.Length > 0
            ? $"{away} OBS is showing {showing} until it's back. To keep {showing} instead, pick it in Camera: in the Camera and OBS row."
            : StreamChain.CameraUnpluggedWords(name, otherToFind);
    }

    /// <summary>
    /// The camera name the Camera and OBS light is given: the Camera box's
    /// pick, or, while the camera is unplugged and the box has no pick (it
    /// only lists cameras OBS can use), the unplugged camera's own name as
    /// the camera watch read it. So the light and the row's line name the
    /// same camera (30 Nov 2026, asked by Asher after bug hunt 26). Pure.
    /// </summary>
    internal static string CameraNameToSay(string boxName, bool unplugged, string awayName) =>
        unplugged && boxName.Length == 0 ? awayName : boxName;

    /// <summary>
    /// Whether Find cameras, having found nothing to pick, says the
    /// unplugged-camera sentence instead of "Pick the camera": the club's
    /// saved camera is away, and OBS's list (not empty) holds nothing Find
    /// cameras could put in its place. Pure.
    /// WHY (30 Nov 2026, asked by Asher after bug hunt 26): with only the
    /// club's camera listed, greyed out, Find cameras said "Pick the camera.
    /// Set up OBS puts it in every race scene." over an empty Camera box - a
    /// third wording for the same unplugged camera, with nothing to pick.
    /// An empty list keeps its own words ("OBS can't see a camera...").
    /// </summary>
    internal static bool FindCamerasSaysPlugItIn(string? saved, IReadOnlyList<ObsCamera> cameras) =>
        cameras.Count > 0 && SavedCameraIsAway(saved, cameras) && CameraToFind(saved, cameras) is null;

    /// <summary>
    /// What Find cameras could put on the stream while the camera in OBS is
    /// unplugged, from OBS's list as just read (30 Nov 2026, asked by Asher
    /// after bug hunt 26; StreamChain.Input.OtherCamera). The name of the
    /// camera Find cameras would put in by itself - by its own rule: the
    /// club's saved camera when OBS lists it, else the one there's no doubt
    /// about (CameraPick.Choose). Empty when OBS lists real cameras and a
    /// person has to pick between them. Null when it lists none it can use
    /// (a pretend camera such as OBS Virtual Camera is not one), or the list
    /// wasn't read: no button helps then. Pure.
    /// </summary>
    internal static string? CameraToFind(string? saved, IReadOnlyList<ObsCamera>? cameras)
    {
        if (cameras is null)
        {
            return null;
        }

        if ((ObsSetup.ListedCamera(saved, cameras) ?? CameraPick.Choose(cameras, saved)) is { Name.Length: > 0 } pick)
        {
            return pick.Name;
        }

        return cameras.Any(c => c.Enabled && c.DeviceId.Length > 0 && !CameraPick.IsVirtual(c.Name)) ? string.Empty : null;
    }

    /// <summary>
    /// The video still noted as "stopped here" once Go live is taking
    /// <paramref name="goingLive"/> live (bug hunt 26 #15): a broadcast
    /// stopped before it ever went live is the one Go live uses again, and
    /// from then it is not a stopped one.
    /// </summary>
    internal static string? StoppedVideoAfterGoLive(string? stopped, string? goingLive) =>
        stopped is not null && stopped == goingLive ? null : stopped;

    /// <summary>
    /// Whether Go live takes Be right back off (bug hunt 26 #16): when it
    /// has just put OBS on Starting soon, or when OBS is connected and not
    /// streaming, so whatever stream Be right back was put on for has ended.
    /// With OBS not reachable nothing is known, and it is left as it is.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 32 N6): coming back after OBS gave up, OBS
    /// is connected and not streaming but still shows Be right back, and Go
    /// live leaves its picture alone. Be right back was taken off here all
    /// the same: the stream restarted on Be right back with the page's
    /// button saying "Be right back", and the race's own scene switch then
    /// took the stream off it by itself while the camera was still being
    /// fixed. It stays on then, as for a stream still sending.
    /// </remarks>
    internal static bool GoLiveTakesBeRightBackOff(bool startingSoonShown, bool obsConnected, bool obsStreaming, bool cameBackAfterObsGaveUp = false) =>
        !cameBackAfterObsGaveUp && (startingSoonShown || (obsConnected && !obsStreaming));

    /// <summary>
    /// How long a finished Set up OBS stands in for the look (bug hunt 26
    /// #21). The look is asked for at once when Set up OBS finishes and runs
    /// every minute anyway, so by now it has answered.
    /// </summary>
    internal static readonly TimeSpan SetUpBridge = TimeSpan.FromSeconds(90);

    /// <summary>
    /// Whether a Set up OBS that finished at <paramref name="doneUtc"/> still
    /// counts as "OBS is set up" ahead of the once-a-minute look (bug hunt 26
    /// #21): only for SetUpBridge, and only until the look says something
    /// other than it did when Set up OBS finished - from then the look has
    /// an answer of its own, and that is the answer.
    /// </summary>
    /// <param name="wholeThen">What the look said about OBS when Set up OBS finished.</param>
    /// <param name="wholeNow">What the look says now (null: not known).</param>
    internal static bool SetUpStillBridges(DateTime? doneUtc, bool? wholeThen, bool? wholeNow, DateTime nowUtc)
    {
        if (doneUtc is not { } done)
        {
            return false;
        }

        var since = nowUtc - done;

        if (since < TimeSpan.Zero || since >= SetUpBridge)
        {
            return false;
        }

        return wholeNow is null || wholeNow == wholeThen;
    }

    /// <summary>
    /// Whether Go live runs Set up OBS first (bug hunt 26 #2, #21): when
    /// HeatCaller's collection is not the one OBS is using, or the look says
    /// something Set up OBS makes is missing from it. Not when Set up OBS
    /// has only just finished (the look has not caught up), and not when the
    /// look says everything is there or does not know and the collection is
    /// in use: a club that is properly set up is left alone.
    /// </summary>
    /// <param name="whole">The platform's ObsSetUpWhole: true, false, or null for not known.</param>
    internal static bool GoLiveSetsUpObs(bool collectionCurrent, bool? whole, bool setUpJustNow) =>
        !setUpJustNow && (!collectionCurrent || whole == false);

    /// <summary>
    /// Whether Go live makes HeatCaller's camera, overlay and card fill the
    /// picture on its own (ObsSetup.FitThePictureAsync, bug hunt 30 C4): only
    /// when Set up OBS didn't just run (it does the fill itself), on
    /// HeatCaller's collection in use and not missing anything, and not
    /// while OBS records. OBS streaming never gets this far.
    /// </summary>
    internal static bool GoLiveFitsThePicture(bool collectionCurrent, bool? whole, bool setUpJustNow, bool recording) =>
        !setUpJustNow && collectionCurrent && whole != false && !recording;

    /// <summary>
    /// The camera Set up OBS writes into HeatCaller's camera source (bug hunt
    /// 26 #4): the one in the Camera box, else the saved one - but never one
    /// that OBS's camera list, when it was read, does not hold or holds
    /// greyed out. Null: none, and the source is filled afterwards.
    /// </summary>
    /// <param name="cameras">OBS's list (ObsSetup.CameraListAsync), or null when it was not read.</param>
    internal static string? CameraToWriteBack(string? boxed, string? saved, IReadOnlyList<ObsCamera>? cameras)
    {
        foreach (var id in new[] { boxed, saved })
        {
            if (id is { Length: > 0 } && ObsSetup.CameraStateOf(id, cameras) != ObsCameraState.NotListed)
            {
                // Bug hunt 26, merged with the camera watch: a camera found
                // by its name under a new id (another USB socket) is written
                // back under the id OBS lists it by now, not the old one.
                return cameras is null ? id : ObsSetup.ListedCamera(id, cameras)?.DeviceId ?? id;
            }
        }

        return null;
    }

    /// <summary>
    /// The stop when HeatCaller's camera source names no camera and OBS gave
    /// no list of cameras to pick one from (bug hunt 26 #4). Not "OBS can't
    /// see a camera": with no list, that isn't known.
    /// </summary>
    internal const string NoCameraAndNoList =
        "HeatCaller's camera in OBS has no camera picked, and OBS didn't give its list of cameras this time. Press Find cameras in the Camera and OBS row and pick one, then press Go live again.";

    /// <summary>
    /// Whether tonight's broadcast object is let go: it says the allowance
    /// is gone, and the allowance has been started again since (only
    /// YouTube's day turning does that; bug hunt 26 #20). Never while a
    /// piece of tonight's stream is open: Stop and the chapters still need
    /// the object (bug hunt 25 #43).
    /// </summary>
    internal static bool LetsGoOfTheNight(YouTubeNightState? state, bool guardSaysGone, bool pieceOpen) =>
        state == YouTubeNightState.QuotaGone && !guardSaysGone && !pieceOpen;

    /// <summary>
    /// Whether tonight's broadcast is on its way or live, so the channel and
    /// the sign-in mustn't change under it (StreamNightFlow.YouTubeBusy): also
    /// a night saying the allowance is gone while a piece of tonight's stream
    /// is open (bug hunt 30 N1). Pure.
    /// </summary>
    internal static bool YouTubeBusyFor(YouTubeNightState? state, bool pieceOpen) =>
        state is YouTubeNightState.Preparing or YouTubeNightState.WaitingForLive or YouTubeNightState.Live
        || (state == YouTubeNightState.QuotaGone && pieceOpen);

    /// <summary>
    /// Why Test the stream is held, or null when it may run (bug hunt 31 N4):
    /// tonight's broadcast is being made or waits on YouTube for the club's
    /// stream, or YouTube, asked just now, still holds it ready for the
    /// stream or couldn't be asked. A test sends on that stream, and would
    /// put tonight's broadcast on air. A live night's test asks first (L23). Pure.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 31 lookback NL1, NL2): the hold was read
    /// off the night's own copy of the broadcast, never asked about again,
    /// and every hold said "try again in a minute, delete it in YouTube
    /// Studio, or press Go live": none of which freed a test held by that
    /// copy, and Go live is the opposite of a test. Only YouTube's answer
    /// at the press (<paramref name="hold"/>) holds it now, and the words
    /// say what does free it.
    /// </remarks>
    internal static string? TestHeldFor(YouTubeNightState? state, YouTubeStreamHold hold = YouTubeStreamHold.Free) =>
        state is YouTubeNightState.Preparing or YouTubeNightState.WaitingForLive ? TestWaitsForStop
        : state == YouTubeNightState.Live ? null
        : hold switch
        {
            YouTubeStreamHold.Held => TestWaitsForStudio,
            YouTubeStreamHold.NoAnswer => TestWaitsForAnAnswer,
            YouTubeStreamHold.AllowanceGone => TestWaitsForTheAllowance,
            _ => null,
        };

    /// <summary>
    /// The question asked when YouTube couldn't be asked whether tonight's
    /// broadcast still holds the stream (bug hunt 31 lookback NL2), or null
    /// when there is nothing to ask. Under the allowance, YouTube can't be
    /// asked again until its day starts over, so a broadcast deleted in
    /// YouTube Studio would hold the test all night without this. Pure.
    /// </summary>
    internal static string? TestAskWithoutYouTube(YouTubeNightState? state, YouTubeStreamHold hold) =>
        TestHeldFor(state, hold) is not (TestWaitsForAnAnswer or TestWaitsForTheAllowance) ? null
        : hold == YouTubeStreamHold.AllowanceGone ? TestAskUnderTheAllowance
        : TestAskWithNoAnswer;

    /// <summary>
    /// Whether this broadcast, as HeatCaller last read it, is Upcoming and
    /// bound to a stream, so a stream sent on the club's key would start it
    /// by itself (bug hunt 31 N4). Only a reason to ask YouTube; YouTube's
    /// answer holds the test (bug hunt 31 lookback NL1). Pure.
    /// </summary>
    internal static bool HoldsTheStream(YouTubeBroadcast? broadcast) =>
        broadcast is { IsOver: false, IsOnAir: false, BoundStreamId.Length: > 0 };

    /// <summary>
    /// Whether a Stop pressed now only ends Test the stream (bug hunt 32 N4,
    /// N5): a test is running; OBS sends only the test's own stream, or
    /// nothing; no piece was open before the test began; and YouTube has
    /// nothing of tonight's going live or live, nor yesterday's left on. A
    /// test over tonight's live stream is not one: Stop stops the stream. Pure.
    /// </summary>
    internal static bool StopEndsOnlyTheTest(
        bool testRunning, bool testsOwnStream, bool obsStreaming, bool pieceOpenBeforeTest, YouTubeNightState? state, bool yesterdays) =>
        testRunning && (testsOwnStream || !obsStreaming) && !pieceOpenBeforeTest && !yesterdays
        && state is not (YouTubeNightState.Preparing or YouTubeNightState.WaitingForLive or YouTubeNightState.Live);

    internal const string StopTheTestQuestion = "Stop testing the stream? Tonight's stream hasn't started, so nothing else stops.";

    internal const string TestStoppedWords = "Testing stopped. Nothing went out on tonight's broadcast.";

    /// <summary>
    /// Whether Test the stream went ahead without YouTube saying tonight's
    /// broadcast had let go of the club's stream (bug hunt 32 lookback NL2):
    /// YouTube couldn't be asked and the director said Test anyway, or
    /// HeatCaller isn't signed in and tonight's broadcast is saved as bound. Pure.
    /// </summary>
    internal static bool TestWentUnchecked(YouTubeStreamHold hold, bool signedOutWithTonightsSaved) =>
        hold is YouTubeStreamHold.NoAnswer or YouTubeStreamHold.AllowanceGone || signedOutWithTonightsSaved;

    internal const string StopTheUncheckedTestQuestion =
        "Stop testing the stream? HeatCaller couldn't check that tonight's broadcast had let go of the stream, so the test may have put it on air.";

    /// <summary>
    /// Stop's question during a test that only ends the test (bug hunt 32 N4,
    /// lookback NL2). WHY (1 Dec 2026, bug hunt 32 lookback NL2): it said
    /// "Tonight's stream hasn't started" of a test YouTube never cleared,
    /// which may have started tonight's broadcast. Pure.
    /// </summary>
    internal static string StopTheTestQuestionFor(bool testUnchecked, bool endsOnYouTube) =>
        !testUnchecked ? StopTheTestQuestion
        : StopTheUncheckedTestQuestion + (endsOnYouTube ? " HeatCaller ends it on YouTube too." : " Look in YouTube Studio once it stops.");

    internal const string TestStoppedUncheckedWords =
        "Testing stopped. HeatCaller couldn't check tonight's broadcast on YouTube, so look in YouTube Studio that the test didn't put it on air, and end it there if it did.";

    /// <summary>
    /// What the Going live card says after a Stop that only ended the test
    /// (bug hunt 32 N4, lookback NL2): YouTube's own words when Stop asked
    /// it to end tonight's broadcast too, and never "Nothing went out" of a
    /// test YouTube never cleared. Pure.
    /// </summary>
    internal static string TestStoppedWordsFor(bool testUnchecked, string? fromYouTube) =>
        !testUnchecked ? TestStoppedWords
        : fromYouTube is { Length: > 0 } words ? "Testing stopped. " + words
        : TestStoppedUncheckedWords;

    /// <summary>
    /// The Going live card once a broadcast Stop found still starting has
    /// ended (bug hunt 32 lookback NL1), or null to leave it: Stop's promise
    /// ("HeatCaller ends it as soon as YouTube has") swapped for the end. Pure.
    /// </summary>
    internal static string? LiveWordsOnceEnded(string liveWords, string nightWords) =>
        nightWords == YouTubeNight.EndedOnceStartedWords && liveWords.Contains(YouTubeNight.StillStartingWords, StringComparison.Ordinal)
            ? liveWords.Replace(YouTubeNight.StillStartingWords, nightWords, StringComparison.Ordinal)
            : null;

    internal const string TestWaitsForStop =
        "Tonight's broadcast on YouTube is waiting for the stream, so a test now would put it on air. Press Stop first, then Test the stream.";

    internal const string TestWaitsForStudio =
        "YouTube is still holding tonight's broadcast ready for the stream and wouldn't let go of it, so a test now would put it on air. Try again in a minute, or delete tonight's broadcast in YouTube Studio and press Test the stream again.";

    internal const string TestWaitsForAnAnswer =
        "Test the stream is waiting: YouTube didn't answer, so HeatCaller couldn't check that tonight's broadcast has let go of the stream. Try again in a minute.";

    internal const string TestWaitsForTheAllowance =
        "Test the stream is waiting: YouTube's allowance for today is used up, so HeatCaller can't check that tonight's broadcast has let go of the stream until YouTube's day starts over. If you delete tonight's broadcast in YouTube Studio, press Test the stream and say yes.";

    internal const string TestAskWithNoAnswer =
        "YouTube didn't answer, so HeatCaller couldn't check that tonight's broadcast has let go of the stream. A test would put it on air unless you've deleted it in YouTube Studio. Test anyway?";

    internal const string TestAskUnderTheAllowance =
        "YouTube's allowance for today is used up, so HeatCaller can't check that tonight's broadcast has let go of the stream. A test would put it on air unless you've deleted it in YouTube Studio. Test anyway?";

    /// <summary>
    /// Whether a Stop went ahead since Go live began (bug hunt 30 N3):
    /// <paramref name="stopsAtStart"/> is the count Go live began with. Pure.
    /// </summary>
    internal static bool StopCameDuringGoLive(int stopsAtStart, int stopsNow) => stopsNow != stopsAtStart;

    /// <summary>
    /// Whether OBS, streaming when Go live began, has since said it stopped
    /// (bug hunt 30 N3): only OBS on a connection that is up, having said
    /// whether it streams, saying no. Pure.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 30 lookback NL1): this read any snapshot
    /// not streaming as stopped. A dropped link reads not streaming
    /// (ObsStatus.LinkGone), and so does a new connection before OBS has
    /// answered, so a Wi-Fi blip during the YouTube calls ended Go live with
    /// "OBS stopped streaming while Go live was working" over an OBS that
    /// was still sending to the new broadcast. With the link down Go live
    /// goes on as before and says OBS is already streaming.
    /// </remarks>
    internal static bool ObsStoppedDuringGoLive(bool streamingAtStart, ObsStatus? now) =>
        streamingAtStart && now is { Connected: true, StreamKnown: true, Streaming: false };

    /// <summary>What the Stream page does when YouTube says the open piece's video has ended.</summary>
    internal enum EndedStep
    {
        /// <summary>Not tonight's broadcast ending by itself: leave the pieces alone, and say nothing.</summary>
        Nothing,

        /// <summary>OBS isn't sending: the piece ends when the video did.</summary>
        EndPiece,

        /// <summary>OBS is still sending: the piece ends then and a new one starts, with no video yet.</summary>
        EndPieceAndStartNew,
    }

    /// <summary>
    /// What to do about YouTube saying <paramref name="video"/> ended at
    /// <paramref name="endedUtc"/> (on this laptop's clock), with the open
    /// piece as it stands now.
    /// WHY (29 Nov 2026, bug hunt 25 #12, #14, #17): the end was acted on with
    /// only the video's id and "OBS is streaming" to go by. So HeatCaller's own
    /// Stop was taken for YouTube ending the broadcast (#12); a link to last
    /// week's video pasted into the open piece dated tonight's stream to last
    /// week, and no race tonight got its video (#14); and with OBS gone for
    /// the night the piece never ended at all, or - on OBS's stale "streaming"
    /// - ended and opened a new, empty one (#17).
    /// </summary>
    /// <param name="openVideo">The open piece's video, or null with no piece open.</param>
    /// <param name="openSinceUtc">When the open piece started, or null with no piece open.</param>
    /// <param name="seenEnded">The video already acted on this run, or null.</param>
    /// <param name="stoppedHere">This laptop's own Stop ended the video.</param>
    /// <param name="obsSending">OBS is connected and says it is streaming.</param>
    internal static EndedStep WhenYouTubeEnded(
        string video, DateTime endedUtc, string? openVideo, DateTime? openSinceUtc, string? seenEnded, bool stoppedHere, bool obsSending, DateTime nowUtc)
    {
        // The piece has moved on since YouTube was asked (ended, or another link).
        if (video.Length == 0 || openSinceUtc is not { } since || openVideo != video)
        {
            return EndedStep.Nothing;
        }

        // #12: Stop here ended it; Stop ends the piece too.
        if (stoppedHere)
        {
            return EndedStep.Nothing;
        }

        // #14: a video that ended before this piece began is not what this
        // piece is showing (an earlier stream's link, pasted by mistake), and
        // an end in the future can't be right. Neither dates tonight's pieces.
        if (endedUtc < since || endedUtc > nowUtc.AddMinutes(1))
        {
            return EndedStep.Nothing;
        }

        // #17: with OBS gone there is nothing to start a new piece for.
        if (!obsSending)
        {
            return EndedStep.EndPiece;
        }

        // Once a video: a new piece is opened for the first word of it only.
        return seenEnded == video ? EndedStep.Nothing : EndedStep.EndPieceAndStartNew;
    }

    /// <summary>
    /// Whether the Stream page's background watch carries on after
    /// <paramref name="ex"/>, as "not known this time".
    /// WHY (29 Nov 2026, bug hunt 25 #13): a YouTube call that failed (the
    /// Wi-Fi gone for a moment, the day's allowance used up, the sign-in taken
    /// back) throws YouTubeException, which the watch did not catch. One such
    /// failure ended the watch until HeatCaller was restarted: the lights
    /// stopped updating, Check again did nothing, Test the stream could never
    /// pass, and YouTube ending the broadcast was no longer noticed.
    /// </summary>
    internal static bool WatchCarriesOnAfter(Exception ex) =>
        ex is YouTubeException or HttpRequestException or OperationCanceledException
            or System.Text.Json.JsonException or InvalidOperationException or IOException;

    /// <summary>
    /// When YouTube says <paramref name="video"/> ended, on this laptop's
    /// clock; null when it hasn't, isn't there, or YouTube couldn't be asked
    /// this time (bug hunt 25 #13: never thrown into the watch).
    /// </summary>
    internal static async Task<DateTime?> EndedAtAsync(YouTubeLive api, string video, CancellationToken token)
    {
        try
        {
            var status = await api.GetVideoStatusAsync(video, token).ConfigureAwait(false);
            return status?.ActualEndUtc is { } ended ? api.Http.ToLaptopUtc(ended) : (DateTime?)null;
        }
        catch (YouTubeException)
        {
            return null;
        }
    }
}

/// <summary>Go live or Fix all stopped, between steps, because Stop trying was pressed (D1).</summary>
internal sealed class StreamStoppedTrying : Exception
{
    public StreamStoppedTrying()
        : base(StreamNightFlow.StoppedTryingWords)
    {
    }
}

/// <summary>An IProgress that hands each report on at once, on the reporting thread, so reports keep their order (unlike Progress&lt;T&gt;).</summary>
internal sealed class InOrderProgress<T>(Action<T> handler) : IProgress<T>
{
    public void Report(T value) => handler(value);
}
