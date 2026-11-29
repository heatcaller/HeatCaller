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

    /// <summary>HeatCaller's scene collection is the one OBS is using (the once-a-minute look).</summary>
    public Func<bool> ObsCollectionCurrent { get; init; } = () => false;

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

    /// <summary>Starts OBS on this laptop and waits for it to answer: null once connected, else the words saying why not.</summary>
    public Func<CancellationToken, Task<string?>> StartObs { get; init; } = _ => Task.FromResult<string?>("HeatCaller can't start OBS here.");

    /// <summary>Whether the internet is there (NetCheck): asked before YouTube.</summary>
    public Func<CancellationToken, Task<NetCheck.Result>> Online { get; init; } = _ => Task.FromResult(NetCheck.Result.Online);

    /// <summary>Measures the upload in Mbps (UploadCheck), or null when it couldn't.</summary>
    public Func<CancellationToken, Task<double?>> MeasureUpload { get; init; } = _ => Task.FromResult<double?>(null);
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
    private string _keyShownForStream = string.Empty;
    private volatile bool _testing;
    private (string NightId, int Peak) _peak = (string.Empty, 0);

    public StreamNightFlow(StreamNightParts parts, IStreamNightScreen screen)
    {
        _p = parts;
        _screen = screen;
    }

    private AppSettings S => _p.Settings;

    /// <summary>What the Going live card says now.</summary>
    public string LiveWords { get; private set; } = string.Empty;

    /// <summary>OBS is held on Be right back: the race's own scene switches wait (MainForm.Video).</summary>
    public bool BeRightBack { get; private set; }

    /// <summary>Test the stream is running: the relay is asked every 5 s instead of 30.</summary>
    public bool Testing => _testing;

    /// <summary>When Test the stream last passed, for Ready to race's stream line.</summary>
    public DateTime? TestedUtc { get; private set; }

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
    public bool YouTubeBusy => _night is { State: YouTubeNightState.Preparing or YouTubeNightState.WaitingForLive or YouTubeNightState.Live };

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
        var key = string.Join("|", plan.NightId, plan.StreamId, plan.Privacy, plan.MadeForKids, plan.Latency, plan.Title);

        if (_night is { } current && (key == _planKey || current.State is YouTubeNightState.Preparing or YouTubeNightState.WaitingForLive or YouTubeNightState.Live))
        {
            return current;
        }

        if (plan.NightId != _nightId)
        {
            api.Http.Guard.Reset();
            _nightId = plan.NightId;
        }

        var night = new YouTubeNight(api, _p.NightStore(), plan);

        // Both fire while the night holds its lock, on whatever thread
        // called it: only hand over to the window's thread here.
        night.WentLive += () => _p.Post(() => OnYouTubeWentLive(night));
        night.Changed += () => _p.Post(() =>
        {
            // S5.17: kept here, for the race night, so a broadcast object made
            // again (a new sign-in, a changed setting) doesn't lose it.
            _peak = StreamWiring.KeepPeak(_peak, plan.NightId, night.PeakViewers);

            if (night.Words is { Length: > 0 } w && ReferenceEquals(night, _night))
            {
                _screen.SayYouTube(w);
            }
        });
        _night = night;
        _planKey = key;
        return night;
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
            SayLive($"YouTube is live, since {AppTime.TimeOfDay(since.ToLocalTime())}. Races line up from YouTube's own start.");
        }
    }

    /// <summary>What YouTube is owed now (YouTubeNight.Due decides), while waiting for live or live.</summary>
    public Task TickYouTubeAsync(CancellationToken token) =>
        _night is { State: YouTubeNightState.WaitingForLive or YouTubeNightState.Live } night ? night.TickAsync(token) : Task.CompletedTask;

    // ---------------------------------------------------------------- Set up OBS (S3)

    /// <summary>
    /// Set up OBS (S3): asks first, then runs ObsSetup with a line a step.
    /// Refused while streaming (ObsSetupPlan.Build): changing the collection
    /// or the video settings live drops the stream.
    /// </summary>
    public async Task<bool> SetUpObsAsync(bool askFirst, CancellationToken token, StreamQualityChoice? quality = null)
    {
        if (ConnectedObs() is not { } obs)
        {
            return false;
        }

        var samePc = obs.ObsIsThisPc;

        if (_p.LaptopAddress(samePc) is not { } laptop)
        {
            Refuse("Start the phone pages server on Local Screens first, so OBS has HeatCaller's graphics to show.");
            return false;
        }

        // Asked before the question, not after the yes: OBS can't be set up mid-stream.
        if (obs.Status.Streaming || obs.Status.Recording)
        {
            Refuse(obs.Status.Streaming
                ? "OBS is streaming, so HeatCaller can't change its scenes now. Stop the stream in OBS, then press Set up OBS again."
                : "OBS is recording, so HeatCaller can't change its scenes now. Stop the recording in OBS, then press Set up OBS again.");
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

        var camera = _p.CameraDeviceId() is { Length: > 0 } boxed ? boxed
            : S.StreamCameraDeviceId is { Length: > 0 } saved ? saved
            : null;
        var choices = SetupChoices(samePc, laptop, camera, _p.Tonight()?.Live == true, quality ?? PickedQuality(), S.StreamMixEnabled, S.StreamOverlayId);

        var lines = new List<string>();
        _screen.SayObs("Setting up OBS...");
        // WHY (28 Nov 2026, the build's look-back): Progress<T> posts each step
        // to the thread pool, so a step's "done" could land after the
        // summary - the page ended on "Show Starting soon: done." under
        // "OBS is set up for HeatCaller." Said in order, as it happens.
        var progress = new InOrderProgress<ObsStepResult>(step =>
        {
            string said;

            lock (lines)
            {
                lines.Add(step.Words);
                said = string.Join(Environment.NewLine, lines.TakeLast(8));
            }

            _screen.SayObs(said);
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
            StreamWiring.FillSceneNames(S);
            S.Save();
            SetUpThisRun = true;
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

    /// <summary>Set up OBS finished since HeatCaller opened: the collection is in use, before the once-a-minute look says so.</summary>
    public bool SetUpThisRun { get; private set; }

    /// <summary>What the last Set up OBS ended on.</summary>
    public string LastSetUpWords { get; private set; } = string.Empty;

    /// <summary>
    /// One-click plan C1, C2, C4: HeatCaller's camera source gets a camera
    /// when it has none - the saved one, or the one CameraPick is sure of -
    /// and the pick is remembered. Null when the source has a camera (or now
    /// does); else what the director has to do.
    /// </summary>
    public async Task<string?> FillCameraAsync(IStreamObs obs, CancellationToken token)
    {
        var device = await Task.Run(() => ObsSetup.CameraSourceDeviceAsync(obs, token), token);

        // Not known (no answer, or no camera source yet): nothing to fill.
        if (device is null)
        {
            return null;
        }

        var cameras = await Task.Run(() => ObsSetup.CamerasAsync(obs, token), token);

        if (device.Length > 0)
        {
            var current = cameras.FirstOrDefault(c => c.DeviceId == device);
            Remember(current);
            _screen.ShowCameras(cameras, current);
            return null;
        }

        var picked = CameraPick.Choose(cameras, S.StreamCameraDeviceId);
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

    public async Task GoLiveAsync(CancellationToken token)
    {
        if (!await GetReadyAsync(token))
        {
            return;
        }

        var obs = _p.Obs();
        var status = obs?.Status ?? ObsStatus.Off;

        if (TierTwo && _p.YouTube() is { } api)
        {
            SayLive("Getting the club's YouTube stream ready...");
            var title = _p.Plan().Title;
            YouTubeStream stream;

            try
            {
                stream = await Task.Run(() => YouTubeNight.EnsureStreamAsync(api, S.YouTubeReusableStreamId, title, token), token);
            }
            catch (YouTubeException ex)
            {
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
                _screen.ShowStreamKey(stream.RtmpsAddress, stream.StreamKey);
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
                SayLive((night.Words ?? YouTubeWords.SomethingElse) + " " + WithoutSigningIn);
                return;
            }

            await StartObsForGoLiveAsync(obs, status, token, "YouTube goes live a few seconds after OBS starts sending; the piece takes the video by itself.");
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
    /// <summary>The stop when the phone pages server didn't start or doesn't answer (one-click plan G2, NE11).</summary>
    internal const string ServerDidNotStart = "The phone pages server didn't start, so OBS would have no graphics or sound. Open Local Screens to see why (another program may be using its port), then press Go live again.";

    /// <summary>
    /// THE AUTO SPEED CHECK (29 Nov 2026, Asher: "Add the auto speed check"):
    /// measures the upload when UploadCheck.Needed says so, and keeps it.
    /// </summary>
    public async Task<double?> MeasureUploadIfNeededAsync(Action<string> say, CancellationToken token) =>
        UploadCheck.Needed(S.StreamQualityName, S.StreamUploadMbps, S.StreamUploadMeasuredUtc, _p.UtcNow())
            ? await MeasureUploadAsync(say, token)
            : null;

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
    public Task<bool> FixWhatItCanAsync(CancellationToken token) => GetReadyAsync(token);

    private async Task<bool> GetReadyAsync(CancellationToken token)
    {
        bool Stop(string words)
        {
            SayLive(words);
            _screen.Tell(words, "Go live");
            return false;
        }

        var samePc = _p.ObsOnThisPc();
        var obs = _p.Obs();

        // What it's about to do, said first (OneClick.StepsFor is the same order as below).
        var plan = OneClick.Summary(OneClick.StepsFor(new OneClick.Facts
        {
            VideoOn = S.VideoEnabled,
            ServerRunning = _p.LaptopAddress(samePc) is not null,
            ObsOnThisPc = samePc,
            ObsConnected = obs is { Status.Connected: true },
            ObsSetUp = _p.ObsCollectionCurrent() || SetUpThisRun,
            ObsStreaming = obs is { Status.Streaming: true } or { Status.Recording: true },
        }));

        if (plan.Length > 0)
        {
            SayLive(plan);
        }

        if (!S.VideoEnabled)
        {
            SayLive(OneClick.Words(OneClick.Step.TurnOnVideo));
            S.VideoEnabled = true;
            S.Save();
            _screen.VideoFieldsChanged();
        }

        // NE1: before anything is made on YouTube.
        if (TierTwo)
        {
            var net = await _p.Online(token);

            if (net != NetCheck.Result.Online)
            {
                return Stop(NetCheck.Words(net));
            }
        }

        if (_p.LaptopAddress(samePc) is null)
        {
            SayLive(OneClick.Words(OneClick.Step.StartServer));

            if (!_p.StartServer() || _p.LaptopAddress(samePc) is null)
            {
                return Stop(ServerDidNotStart);
            }

            // NE11: running isn't enough - another program on its port means OBS gets nothing.
            if (!await _p.PageAnswers("overlay/" + OverlayLayouts.AutoId, token))
            {
                return Stop(ServerDidNotStart);
            }
        }

        obs = _p.Obs();

        if (obs is not { Status.Connected: true })
        {
            if (!samePc)
            {
                // A second PC is started there, by a person; the key steps below say what to do.
                return true;
            }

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

        if (obs.Status.Streaming || obs.Status.Recording)
        {
            // Left alone: setting OBS up mid-stream would drop the stream.
            return true;
        }

        // WHY (29 Nov 2026, the build's review): measured whether or not OBS
        // is about to be set up - a club that set OBS up before has a blank
        // upload too, and a later night's venue is a different line.
        var measured = await MeasureUploadIfNeededAsync(SayLive, token);

        if (!_p.ObsCollectionCurrent() && !SetUpThisRun)
        {
            SayLive(OneClick.Words(OneClick.Step.SetUpObs));
            var (quality, note) = OneClick.QualityFor(S.StreamQualityName, S.StreamUploadMbps);

            if (!await SetUpObsAsync(askFirst: false, token, quality))
            {
                return Stop("Set up OBS didn't finish: " + (LastSetUpWords.Length > 0 ? LastSetUpWords : "see the Camera and OBS row.") + " Then press Go live again.");
            }

            if (note is not null)
            {
                SayLive(note);
            }
        }
        else if (measured is not null && !SetUpThisRun && PickedQuality() is { } fresh)
        {
            // OBS set up already: the new quality goes in as Lower the quality puts one in, by Set up OBS.
            SayLive($"Putting {fresh.Name} into OBS...");

            if (!await SetUpObsAsync(askFirst: false, token, fresh))
            {
                return Stop("Set up OBS didn't finish: " + (LastSetUpWords.Length > 0 ? LastSetUpWords : "see the Camera and OBS row.") + " Then press Go live again.");
            }
        }

        if (await FillCameraAsync(obs, token) is { } doubt)
        {
            return Stop(doubt);
        }

        return true;
    }

    /// <summary>OBS onto Starting soon (P8), then its stream started when the club lets HeatCaller (decision 3).</summary>
    private async Task StartObsForGoLiveAsync(IStreamObs? obs, ObsStatus status, CancellationToken token, string then)
    {
        if (obs is not null && status.Connected && _p.ObsCollectionCurrent())
        {
            obs.SwitchTo(ObsSetupPlan.StartingSoon);
        }

        if (status.Streaming)
        {
            SayLive("OBS is already streaming. " + then);
            return;
        }

        if (S.ObsStartStopWithGoLive && obs is not null && status.Connected)
        {
            var started = await Task.Run(() => ObsSetup.StartStreamAsync(obs, token), token);
            SayLive(started.Words + " " + then);
            return;
        }

        SayLive("Now press Start Streaming in OBS. " + then);
    }

    // ---------------------------------------------------------------- Stop (S5.7, S5.15, P8)

    public async Task StopStreamAsync(CancellationToken token)
    {
        if (!S.VideoEnabled)
        {
            return;
        }

        if (!_screen.Confirm("Stop tonight's stream?", "Stop"))
        {
            return;
        }

        var obs = _p.Obs();
        var status = obs?.Status ?? ObsStatus.Off;
        var piece = _p.Tonight()?.Pieces.LastOrDefault(p => !p.Test);

        // P8: the close first, so viewers see it before the picture goes.
        if (obs is not null && status.Connected && _p.ObsCollectionCurrent())
        {
            obs.SwitchTo(ObsSetupPlan.ThatsIt);
            SayLive("OBS shows That's it for tonight...");
            await _p.Delay(TimeSpan.FromSeconds(5), token);
        }

        var said = new List<string>();
        var night = _night;

        if (TierTwo && night is not null && night.Broadcast is not null)
        {
            var ended = await Task.Run(() => night.StopAsync(token), token);
            said.Add(ended ? night.Words ?? "Tonight's YouTube broadcast has ended." : night.Words ?? YouTubeWords.SomethingElse);
        }

        if (S.ObsStartStopWithGoLive && obs is not null && status.Streaming)
        {
            said.Add((await Task.Run(() => ObsSetup.StopStreamAsync(obs, token), token)).Words);
        }
        else if (status.Streaming)
        {
            said.Add(TierTwo ? "OBS is still streaming: press Stop Streaming in OBS." : "Press Stop Streaming in OBS, and end the stream in YouTube Studio.");
        }

        _screen.HideStreamKey();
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
        var hidden = _p.Tonight()?.HiddenRaces ?? [];
        var races = _p.Races()
            .Where(s => s.StartedAtUtc >= piece.StartedUtc.AddMinutes(-5) && !hidden.Contains(s.Id))
            .Select(s => new StreamWiring.RaceOnLaptop(string.IsNullOrWhiteSpace(s.Label) ? "Race" : s.Label.Trim(), s.StartedAtUtc))
            .ToList();
        var results = StreamWiring.LivePageAddress(S.RelayBaseUrl, S.RelayClub) is { Length: > 0 } live
            ? live[..^"/live".Length] + "/results"
            : null;
        var tierTwo = TierTwo && night is { VideoId: { } } && night.VideoId == piece.VideoId && night.ActualStartUtc is not null;
        var block = tierTwo
            ? StreamWiring.ChaptersBlock(races, piece.StartedUtc, piece.EndedUtc, night!.ActualStartUtc!.Value, night.GoogleClockOffset, piece.NudgeSeconds, S.VideoLeadInSeconds, results)
            : StreamWiring.ChaptersBlock(races, piece.StartedUtc, piece.EndedUtc, piece.StartedUtc, null, piece.NudgeSeconds, S.VideoLeadInSeconds, results);

        if (block.Length == 0)
        {
            return;
        }

        if (tierTwo && _p.YouTube() is { } api && night!.VideoId is { } video)
        {
            try
            {
                if (await Task.Run(() => api.UpdateDescriptionAsync(video, existing => YouTubeChapters.MergeInto(existing, block), token), token))
                {
                    _screen.SetChapters(block, showCopyButton: false);
                    SayLive(Then(LiveWords, "The chapters are in the video's description on YouTube."));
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

    public async Task TestTheStreamAsync(CancellationToken token)
    {
        if (!S.VideoEnabled || _p.Tonight() is not { } tonight)
        {
            SayLive("Turn on race video first: press Turn it on at the top of the Stream page.");
            return;
        }

        // L23: the test hides the open piece from phones while it runs.
        if (tonight.Pieces.LastOrDefault() is { EndedUtc: null, Test: false, VideoId.Length: > 0 }
            && !_screen.Confirm(
                "Tonight's stream is live with its link. Testing hides it from drivers' phones for up to two minutes. Test anyway?",
                "Test the stream"))
        {
            return;
        }

        var obs = _p.Obs();
        var startedObs = false;
        var marked = -1;
        _screen.ShowTesting(true);
        SayLive("Testing the stream, from the camera to drivers' phones. This takes about a minute.");

        if (obs is { Status: { Connected: true, Streaming: false } })
        {
            if (S.ObsStartStopWithGoLive)
            {
                startedObs = (await Task.Run(() => ObsSetup.StartStreamAsync(obs, token), token)).Done;
            }
            else
            {
                SayLive("Press Start Streaming in OBS (to the club's test stream, or tonight's), and the test carries on.");
            }
        }

        _testing = true;
        long firstBytes = -1;
        bool? overlay = null, sound = null;
        var started = _p.UtcNow();
        (bool? Passed, string Words) verdict = (null, string.Empty);

        try
        {
            while (true)
            {
                await _p.Delay(TimeSpan.FromSeconds(2), token);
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

                overlay = overlay == true || await _p.PageAnswers($"overlay/{OverlayLayouts.AutoId}", token);
                sound = !S.StreamMixEnabled ? null : sound == true ? true : await _p.PageAnswers(ObsSetupPlan.StreamAudioPath.TrimStart('/'), token);

                var facts = new StreamWiring.TestFacts
                {
                    ObsConnected = status.Connected,
                    ObsStreaming = status.Streaming,
                    ObsBytesGrowing = firstBytes >= 0 && status.Bytes > firstBytes,
                    OverlayAnswered = overlay,
                    SoundAnswered = sound,
                    YouTubeConfirmed = _screen.YouTubeStudioShowsPicture,
                    VideoId = open?.VideoId ?? string.Empty,
                    LinkCheck = _p.LinkCheck(open?.VideoId ?? string.Empty),
                    RelayLiveVideo = _p.RelayLiveVideo(),
                    PublishingOn = S.RelayEnabled,
                };

                var lines = StreamWiring.TestLines(facts);
                _screen.ShowTestLines(
                    string.Join(Environment.NewLine, lines.Select(l => (l.Passed switch { true => "✓ ", false => "✗ ", _ => "… " }) + l.Words)),
                    StreamTonight.TestVideoLink(StreamWiring.LivePageAddress(S.RelayBaseUrl, S.RelayClub), tonight.TestToken));
                verdict = StreamWiring.TestVerdict(lines, timeUp: _p.UtcNow() - started >= TimeSpan.FromMinutes(2));

                if (verdict.Passed is not null)
                {
                    break;
                }
            }
        }
        finally
        {
            _testing = false;

            if (startedObs && obs is not null)
            {
                // The test's own piece stays a test piece: phones never see it.
                await Task.Run(() => ObsSetup.StopStreamAsync(obs, CancellationToken.None), CancellationToken.None);
            }
            else if (marked >= 0)
            {
                tonight.SetPieceTest(marked, false);
            }

            _screen.ShowTesting(false);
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

/// <summary>An IProgress that hands each report on at once, on the reporting thread, so reports keep their order (unlike Progress&lt;T&gt;).</summary>
internal sealed class InOrderProgress<T>(Action<T> handler) : IProgress<T>
{
    public void Report(T value) => handler(value);
}
