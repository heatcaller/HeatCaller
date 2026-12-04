using System.Net;
using System.Text.Json;
using static HeatCaller.Tests.StreamSetupYouTubeCallsTests;

namespace HeatCaller.Tests;

/// <summary>
/// The Stream page's buttons end to end (28 Nov 2026, stream setup plan
/// S3-S7, S11, P8): Set up OBS, Go live (Tier 1 and Tier 2, OBS here or on
/// a second PC), Stop and its chapters, Be right back, Test the stream and
/// Use the club's stream key instead, each run through StreamNightFlow
/// against the stand-in OBS server (a real ObsLink on its own free port) and
/// the pretend Google.
/// WHY: until now these flows had never run, not even against fakes - only
/// the pure rules under them were tested.
///
/// Never the real OBS: every link is made by TestLinks.Make (OBS's own
/// settings file is never read, and there's no 4455 fallback), pointed at
/// a FakeObs on a free port.
/// </summary>
public sealed class StreamSetupFlowTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Video = "abcDEF12345";
    private const string Club = "Thunder Valley RC";

    /// <summary>The window, written down: what was said, asked and shown.</summary>
    private sealed class Screen : IStreamNightScreen
    {
        private readonly object _gate = new();

        public List<string> Live { get; } = new();
        public List<string> Obs { get; } = new();
        public List<string> YouTube { get; } = new();
        public List<string> Asked { get; } = new();
        public List<string> TestLines { get; } = new();
        public bool Answer { get; set; } = true;
        public (string Server, string Key)? KeyToGive { get; set; }
        public int KeyAsks { get; private set; }
        public (string Server, string Key)? KeyShown { get; private set; }
        public bool BeRightBackShown { get; private set; }
        public string Chapters { get; private set; } = string.Empty;
        public bool CopyChaptersShown { get; private set; }
        public bool Testing { get; private set; }
        public bool StudioShowsPicture { get; set; }
        public string? PhoneLink { get; private set; }
        public int LookAgain { get; private set; }
        public int FieldsChanged { get; private set; }
        public int LinkChecks { get; private set; }
        public int RelayAsks { get; private set; }

        public string LastObs { get { lock (_gate) { return Obs.LastOrDefault() ?? string.Empty; } } }

        public void SayLive(string words) { lock (_gate) { Live.Add(words); } }

        public void SayObs(string words) { lock (_gate) { Obs.Add(words); } }

        public void SayYouTube(string words) { lock (_gate) { YouTube.Add(words); } }

        public bool Confirm(string question, string title)
        {
            lock (_gate) { Asked.Add(title); }
            return Answer;
        }

        /// <summary>What was said in a box (Tell) - the words a director sees when a button can't go on.</summary>
        public List<string> Told { get; } = new();

        public void Tell(string words, string title) { lock (_gate) { Told.Add(words); } }

        public (string Server, string Key)? AskForClubStreamKey()
        {
            KeyAsks++;
            return KeyToGive;
        }

        public void ShowStreamKey(string server, string key) => KeyShown = (server, key);

        public void HideStreamKey() => KeyShown = null;

        public void ShowBeRightBack(bool on) => BeRightBackShown = on;

        public void SetChapters(string block, bool showCopyButton)
        {
            Chapters = block;
            CopyChaptersShown |= showCopyButton;
        }

        public void ShowTesting(bool on) => Testing = on;

        public bool YouTubeStudioShowsPicture => StudioShowsPicture;

        public void ShowTestLines(string lines, string? phoneLink)
        {
            lock (_gate) { TestLines.Add(lines); }
            PhoneLink = phoneLink;
        }

        public void LookAtObsSoon() => LookAgain++;

        public void VideoFieldsChanged() => FieldsChanged++;

        public void CheckTheLinkSoon() => LinkChecks++;

        public void AskTheRelaySoon() => RelayAsks++;

        public (IReadOnlyList<ObsCamera> Cameras, ObsCamera? Picked)? CamerasShown { get; private set; }

        public void ShowCameras(IReadOnlyList<ObsCamera> cameras, ObsCamera? picked) => CamerasShown = (cameras, picked);

        /// <summary>The steps the flow said, in order, and the plan it expected (plans/stream-wait-motion-plan.md).</summary>
        public List<StreamRun.Report> Steps { get; } = new();

        public IReadOnlyList<StreamRun.Id> Plan { get; private set; } = [];

        public void RunStep(StreamRun.Report report)
        {
            lock (_gate) { Steps.Add(report); }
            OnStep?.Invoke(report);
        }

        /// <summary>Something the test does as a step is said (D1: press Stop trying mid-run).</summary>
        public Action<StreamRun.Report>? OnStep { get; set; }

        public void RunPlan(IReadOnlyList<StreamRun.Id> plan) => Plan = plan;

        public double? UploadShown { get; private set; }

        public void ShowUpload(double mbps) => UploadShown = mbps;
    }

    /// <summary>A stand-in OBS, a real link to it, tonight's pieces, a pretend Google, and the flow over them.</summary>
    private sealed class Rig : IDisposable
    {
        public Rig(FakeObs obs, bool samePc = true, bool signedIn = false, Action<Rig>? tune = null)
        {
            Fake = obs;
            Settings = TestLinks.Settings(obs.Port);
            Settings.RelayEnabled = true;
            Settings.RelayBaseUrl = "https://relay.example.test";
            Settings.RelayClub = "thunder-valley";
            Clock.Utc = new DateTime(DateTime.UtcNow.Ticks - DateTime.UtcNow.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
            Google = new FakeGoogle(Clock);
            Api = new YouTubeLive(Clock.Http(Google), new FakeAccess());
            Link = TestLinks.Make(Settings, Tonight, samePc: samePc);
            SignedIn = signedIn;
            StartObs = StartTheLinkAsync;
            tune?.Invoke(this);
            Flow = new StreamNightFlow(new StreamNightParts
            {
                Settings = Settings,
                Obs = () => Link,
                Tonight = () => Tonight,
                YouTube = () => SignedIn ? Api : null,
                SignedIn = () => SignedIn,
                Plan = () => YouTubeNightPlan.For(Settings, Club, Clock.Utc.ToLocalTime()),
                NightStore = () => Store,
                ObsCollectionCurrent = () => CollectionCurrent,
                RaceScene = () => ObsSetupPlan.Grid,
                LaptopAddress = _ => Laptop,
                ObsOnThisPc = () => samePc,
                StartServer = () => { ServerStarts++; Laptop = "http://localhost:8080/"; return true; },
                StartObs = ct => StartObs(ct),
                Online = _ => Task.FromResult(Net),
                MeasureUpload = _ => { Measures++; return Task.FromResult(Upload); },
                CameraDeviceId = () => "cam-1",
                Races = () => Races,
                LinkCheck = id => id == Video ? StreamChain.VideoCheck.Playable : StreamChain.VideoCheck.NotAsked,
                RelayLiveVideo = () => RelayLive,
                PageAnswers = (path, _) => Task.FromResult(PageAnswers(path)),
                UtcNow = () => Clock.Utc,
                Delay = async (wait, token) =>
                {
                    Clock.Advance(wait);
                    await Task.Delay(40, token);
                },
            }, Screen);
        }

        public FakeObs Fake { get; }
        public AppSettings Settings { get; }
        public StreamTonight Tonight { get; } = new();
        public FakeClock Clock { get; } = new();
        public FakeGoogle Google { get; }
        public YouTubeLive Api { get; }
        public MemoryNightStore Store { get; } = new();
        public ObsLink Link { get; }
        public Screen Screen { get; } = new();
        public StreamNightFlow Flow { get; }
        public bool SignedIn { get; set; }
        public bool CollectionCurrent { get; set; } = true;
        public List<StreamNightFlow.SavedRace> Races { get; } = new();
        public string? RelayLive { get; set; }
        public Func<string, bool> PageAnswers { get; set; } = _ => true;

        // One click (29 Nov 2026).
        public string? Laptop { get; set; } = "http://localhost:8080/";
        public int ServerStarts { get; private set; }
        public NetCheck.Result Net { get; set; } = NetCheck.Result.Online;
        public int ObsStarts { get; private set; }

        // The auto speed check (29 Nov 2026): what a measure finds (null: it couldn't).
        public double? Upload { get; set; }
        public int Measures { get; private set; }

        /// <summary>Start OBS: here, the link is started and waited for, as MainForm's StartObsAndWaitAsync does.</summary>
        public Func<CancellationToken, Task<string?>> StartObs { get; set; }

        private async Task<string?> StartTheLinkAsync(CancellationToken token)
        {
            ObsStarts++;
            Link.Start();
            Link.TryNow();
            return await TestLinks.Within(Wait, () => Link.Status.Connected) ? null : OneClick.ObsDidNotAnswer;
        }

        public string Title => YouTubeNightPlan.For(Settings, Club, Clock.Utc.ToLocalTime()).Title;

        public async Task ConnectedAsync()
        {
            Link.Start();
            Assert.True(await TestLinks.Within(Wait, () => Link.Status.Connected), Link.State);
        }

        public async Task StreamingAsync()
        {
            await Fake.StreamStateAsync(true);
            Assert.True(await TestLinks.Within(Wait, () => Link.Status.Streaming && Tonight.Live), Link.State);
        }

        /// <summary>Three races 5, 10 and 15 minutes into the open piece: enough for YouTube's chapters.</summary>
        public void RacesInThePiece()
        {
            var start = Tonight.Pieces[^1].StartedUtc;
            Races.Add(new("r1", "Heat 1", start.AddMinutes(5)));
            Races.Add(new("r2", "Heat 2", start.AddMinutes(10)));
            Races.Add(new("r3", "A Main", start.AddMinutes(15)));
        }

        public List<(string Type, string Data)> Sent(string type) => Fake.Requests.Where(r => r.Type == type).ToList();

        public bool SceneAsked(string scene) =>
            Sent("SetCurrentProgramScene").Any(r => JsonDocument.Parse(r.Data).RootElement.GetProperty("sceneName").GetString() == scene);

        public void Dispose()
        {
            Link.Dispose();
            Fake.Dispose();
        }
    }

    private static bool IsListMine(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("mine=true");

    private static bool IsGetById(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("&id=");

    /// <summary>What insert answered in the S0 probe: the latency and embedding echoed back.</summary>
    private static string Inserted(string title) =>
        "{\"id\":\"" + Video + "\",\"snippet\":{\"title\":\"" + title + "\",\"scheduledStartTime\":\"2026-11-28T00:00:00Z\"},"
        + "\"status\":{\"lifeCycleStatus\":\"created\",\"privacyStatus\":\"unlisted\",\"selfDeclaredMadeForKids\":false},"
        + "\"contentDetails\":{\"latencyPreference\":\"ultraLow\",\"enableEmbed\":true,\"enableAutoStart\":true,\"enableAutoStop\":true,\"boundStreamId\":\"\"}}";

    /// <summary>The pretend Google for Go live: no club stream yet, no broadcast yet, insert and bind answer.</summary>
    private static void GoLiveAnswers(Rig rig)
    {
        rig.Google.On(HttpMethod.Post, "/liveStreams", StreamJson);
        rig.Google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson));
        rig.Google.On(IsListMine, _ => FakeGoogle.Json(Items()));
        rig.Google.On(HttpMethod.Post, "/liveBroadcasts", Inserted(rig.Title));
        rig.Google.On(HttpMethod.Post, "/liveBroadcasts/bind", BroadcastJson(Video, "ready", rig.Title, "stream-1"));
    }

    /// <summary>YouTube says live from now: the next look sees it.</summary>
    private static async Task YouTubeGoesLiveAsync(Rig rig)
    {
        var since = rig.Clock.Utc.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
        rig.Google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson(Video, "live", rig.Title, "stream-1", actualStart: since))));
        rig.Clock.Advance(TimeSpan.FromSeconds(11));
        await rig.Flow.TickYouTubeAsync(CancellationToken.None);
        Assert.Equal(YouTubeNightState.Live, rig.Flow.Night!.State);
    }

    private static JsonElement Data((string Type, string Data) request) => JsonDocument.Parse(request.Data).RootElement;

    // ---------------------------------------------------------------- Set up OBS

    [Fact]
    public async Task Phase3_Set_up_obs_pressed_while_obs_streams_something_else_stops_it_and_sets_up()
    {
        // Stream reliability phase 3 (3 Dec 2026): it used to refuse, and the guide's step stayed undone.
        var obs = StreamSetupObsSetupTests.StatefulObs(out _);
        obs.FollowsStartStop = true;
        obs.Streaming = true;
        using var rig = new Rig(obs);
        rig.Settings.StreamUploadMbps = 20;
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status is { StreamKnown: true, Streaming: true }));

        await rig.Flow.SetUpObsAsync(askFirst: true, CancellationToken.None, mayStopStream: true);

        Assert.Single(rig.Sent("StopStream"));
        Assert.Contains(StreamNightFlow.SetUpStopsStrayWords, rig.Screen.Obs);
        Assert.Single(rig.Sent("CreateSceneCollection"));
        Assert.Equal(new[] { "Set up OBS" }, rig.Screen.Asked);
    }

    [Fact]
    public async Task Phase3_Set_up_obs_asks_before_stopping_tonights_stream_and_a_no_leaves_it_streaming()
    {
        var obs = StreamSetupObsSetupTests.StatefulObs(out _);
        obs.FollowsStartStop = true;
        obs.Streaming = true;
        using var rig = new Rig(obs);
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status is { StreamKnown: true, Streaming: true }));
        Assert.True(await TestLinks.Within(Wait, () => rig.Tonight.Live));
        Assert.True(rig.Tonight.SetLink(0, "https://youtu.be/abcdefghijk"));
        rig.Screen.Answer = false;

        Assert.False(await rig.Flow.SetUpObsAsync(askFirst: true, CancellationToken.None, mayStopStream: true));

        Assert.Equal(new[] { "Set up OBS" }, rig.Screen.Asked);
        Assert.Empty(rig.Sent("StopStream"));
        Assert.Empty(rig.Sent("CreateSceneCollection"));
    }

    [Fact]
    public async Task Phase3_Go_lives_own_set_up_still_never_stops_a_stream()
    {
        var obs = StreamSetupObsSetupTests.StatefulObs(out _);
        obs.FollowsStartStop = true;
        obs.Streaming = true;
        using var rig = new Rig(obs);
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status is { StreamKnown: true, Streaming: true }));

        Assert.False(await rig.Flow.SetUpObsAsync(askFirst: false, CancellationToken.None));
        Assert.Empty(rig.Sent("StopStream"));
    }

    [Fact]
    public async Task Set_up_obs_makes_the_heatcaller_collection_scenes_sources_mutes_and_quality()
    {
        using var rig = new Rig(StreamSetupObsSetupTests.StatefulObs(out var scenesNow));
        rig.Settings.StreamMixEnabled = true;
        rig.Settings.StreamUploadMbps = 20;
        await rig.ConnectedAsync();

        await rig.Flow.SetUpObsAsync(askFirst: true, CancellationToken.None);

        Assert.Equal(new[] { "Set up OBS" }, rig.Screen.Asked);
        Assert.True(await TestLinks.Within(Wait, () => rig.Screen.LastObs.EndsWith("OBS is set up for HeatCaller.", StringComparison.Ordinal)), rig.Screen.LastObs);

        Assert.Equal(ObsSetupPlan.Collection, Data(rig.Sent("CreateSceneCollection").Single()).GetProperty("sceneCollectionName").GetString());
        Assert.True(await TestLinks.Within(Wait, () =>
        {
            try { return scenesNow().SequenceEqual(ObsSetupPlan.AllScenes); }
            catch (InvalidOperationException) { return false; }
        }));
        Assert.Equal(7, ObsSetupPlan.AllScenes.Count);

        var inputs = rig.Sent("CreateInput").Select(Data).ToDictionary(d => d.GetProperty("inputName").GetString()!);
        Assert.Equal("dshow_input", inputs[ObsSetupPlan.CameraInput].GetProperty("inputKind").GetString());
        Assert.Equal("cam-1", inputs[ObsSetupPlan.CameraInput].GetProperty("inputSettings").GetProperty("video_device_id").GetString());
        Assert.Equal("browser_source", inputs[ObsSetupPlan.OverlayInput].GetProperty("inputKind").GetString());
        Assert.Equal("http://localhost:8080/overlay/auto", inputs[ObsSetupPlan.OverlayInput].GetProperty("inputSettings").GetProperty("url").GetString());
        Assert.Equal("ffmpeg_source", inputs[ObsSetupPlan.SoundInput].GetProperty("inputKind").GetString());
        Assert.Equal("http://localhost:8080/stream-audio", inputs[ObsSetupPlan.SoundInput].GetProperty("inputSettings").GetProperty("input").GetString());

        // WHY (28 Nov 2026, docs review): Starting soon, Be right back and That's it for tonight were empty scenes.
        Assert.Equal("browser_source", inputs[ObsSetupPlan.CardInput].GetProperty("inputKind").GetString());
        Assert.Equal("http://localhost:8080/overlay/between", inputs[ObsSetupPlan.CardInput].GetProperty("inputSettings").GetProperty("url").GetString());
        var cardIn = inputs[ObsSetupPlan.CardInput].GetProperty("sceneName").GetString();
        Assert.Contains(cardIn, ObsSetupPlan.TopTailScenes);
        Assert.Equal(ObsSetupPlan.TopTailScenes.Count, rig.Sent("CreateSceneItem").Select(Data)
            .Count(d => d.GetProperty("sourceName").GetString() == ObsSetupPlan.CardInput) + 1);

        var muted = rig.Sent("SetInputMute").Select(Data).Where(d => d.GetProperty("inputMuted").GetBoolean()).Select(d => d.GetProperty("inputName").GetString()).ToList();
        Assert.Contains("Desktop Audio", muted);
        Assert.Contains("Mic/Aux", muted);
        Assert.Single(rig.Sent("SetVideoSettings"));
        Assert.Contains(rig.Sent("SetProfileParameter"), r => r.Data.Contains("VBitrate", StringComparison.Ordinal));

        // Done: the scene names are filled in and the Race video card reads them.
        Assert.True(rig.Settings.ObsSwitchScenes);
        Assert.Equal(ObsSetupPlan.Racing, rig.Settings.ObsSceneRacing);
        Assert.Equal(1, rig.Screen.FieldsChanged);
        Assert.Equal(1, rig.Screen.LookAgain);
        Assert.DoesNotContain(rig.Fake.Requests, r => r.Type is "StartStream" or "StopStream" or "SetStreamServiceSettings");
    }

    [Fact]
    public async Task Set_up_obs_puts_the_camera_behind_the_card_on_starting_soon()
    {
        // WHY (29 Nov 2026, Asher: "I just see the graphics on a black background"):
        // on an OBS set up before, the camera added to Starting soon would land on top of the card.
        using var rig = new Rig(StreamSetupObsSetupTests.StatefulObs(out _));
        rig.Fake.Answers["GetSceneItemId"] = (true, 100, "", new { sceneItemId = 7 });
        await rig.ConnectedAsync();

        await rig.Flow.SetUpObsAsync(askFirst: false, CancellationToken.None);

        Assert.True(await TestLinks.Within(Wait, () => rig.Screen.LastObs.EndsWith("OBS is set up for HeatCaller.", StringComparison.Ordinal)), rig.Screen.LastObs);
        var asked = Data(rig.Sent("GetSceneItemId").Single());
        Assert.Equal(ObsSetupPlan.StartingSoon, asked.GetProperty("sceneName").GetString());
        Assert.Equal(ObsSetupPlan.CameraInput, asked.GetProperty("sourceName").GetString());
        var moved = Data(rig.Sent("SetSceneItemIndex").Single());
        Assert.Equal(ObsSetupPlan.StartingSoon, moved.GetProperty("sceneName").GetString());
        Assert.Equal(7, moved.GetProperty("sceneItemId").GetInt32());
        Assert.Equal(0, moved.GetProperty("sceneItemIndex").GetInt32());
        Assert.Contains(rig.Screen.Obs, w => w.Contains("Put the camera behind the card in Starting soon: done.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Measure_says_when_a_picked_quality_wins_over_the_speed()
    {
        // WHY (29 Nov 2026, Asher tried Measure): 39.4 Mbps "streaming at 720p30" with 720p30 picked, and nothing said why.
        using var rig = new Rig(StreamSetupObsSetupTests.StatefulObs(out _));
        rig.Settings.StreamQualityName = "720p30";
        rig.Upload = 39.4;
        var said = new List<string>();

        await rig.Flow.MeasureUploadAsync(said.Add, CancellationToken.None);

        Assert.Equal("Upload measured at 39.4 Mbps. Quality: is set to 720p30, so that's what streams; set it to From the upload speed to stream at 1080p30.", said[^1]);

        // Picked the same as the speed gives: nothing to explain.
        rig.Settings.StreamQualityName = "1080p30";
        await rig.Flow.MeasureUploadAsync(said.Add, CancellationToken.None);
        Assert.Equal("Upload measured at 39.4 Mbps: streaming at 1080p30.", said[^1]);
    }

    [Fact]
    public async Task Set_up_obs_is_refused_while_obs_streams_and_sends_only_gets()
    {
        using var rig = new Rig(StreamSetupObsSetupTests.StatefulObs(out _));
        rig.Fake.Streaming = true;
        await rig.ConnectedAsync();

        // OBS's own heartbeat has to have said it's streaming first.
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.Streaming));

        await rig.Flow.SetUpObsAsync(askFirst: true, CancellationToken.None);

        // WHY (28 Nov 2026, Asher: "I hit yes and nothing on screen changes"):
        // refused before the question, in a box, not after the yes in a line out of view.
        Assert.Empty(rig.Screen.Asked);
        Assert.Single(rig.Screen.Told);
        Assert.StartsWith("OBS is streaming", rig.Screen.Told[0]);
        Assert.All(rig.Fake.RequestTypes, t => Assert.StartsWith("Get", t));
        Assert.Equal(0, rig.Screen.FieldsChanged);
    }

    [Fact]
    public async Task Set_up_obs_answered_no_sends_nothing()
    {
        using var rig = new Rig(StreamSetupObsSetupTests.StatefulObs(out _));
        rig.Screen.Answer = false;
        await rig.ConnectedAsync();

        await rig.Flow.SetUpObsAsync(askFirst: true, CancellationToken.None);

        Assert.All(rig.Fake.RequestTypes, t => Assert.StartsWith("Get", t));
        Assert.Empty(rig.Screen.Obs);
    }

    [Fact]
    public void Set_up_obs_gives_the_opening_and_closing_card_the_between_races_layout()
    {
        var choices = StreamNightFlow.SetupChoices(false, "http://192.168.1.142:8080/", null, false, null, streamSound: false);

        Assert.Equal("http://192.168.1.142:8080/overlay/auto", choices.OverlayUrl);
        Assert.Equal("http://192.168.1.142:8080/overlay/between", choices.TopTailUrl);
        Assert.NotNull(OverlayLayouts.BuiltIn(OverlayLayouts.BetweenId));
        Assert.Null(choices.StreamAudioUrl);
    }

    [Fact]
    public void A_fresh_install_streams_at_ultra_low_latency_on_both_cards_and_a_saved_choice_is_kept()
    {
        // WHY (28 Nov 2026, docs review, decision 9): the Race video tick was off while the YouTube card said Ultra-low.
        var fresh = new AppSettings();
        Assert.True(fresh.VideoUltraLowLatency);
        Assert.Equal(YouTubeLive.LatencyUltraLow, YouTubeLive.LatencyFor(fresh.YouTubeLatency));

        // Written as Save writes it (every value, defaults included), read as Load reads it.
        var off = new AppSettings();
        StreamWiring.SetLatency(off, ultraLow: false);
        var saved = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(off, new JsonSerializerOptions { WriteIndented = true }))!;
        Assert.False(saved.VideoUltraLowLatency);
        Assert.Equal(YouTubeLive.LatencyLow, saved.YouTubeLatency);
    }

    // ---------------------------------------------------------------- Go live, Tier 1

    [Fact]
    public async Task Tier_1_go_live_with_the_switch_on_starts_obs_and_the_piece_opens_on_obss_word()
    {
        using var rig = new Rig(new FakeObs { FollowsStartStop = true });
        rig.Settings.ObsStartStopWithGoLive = true;
        await rig.ConnectedAsync();

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Single(rig.Sent("StartStream"));
        Assert.True(await TestLinks.Within(Wait, () => rig.SceneAsked(ObsSetupPlan.StartingSoon)));
        Assert.StartsWith("OBS is starting the stream. When YouTube Studio shows the stream, paste its link", rig.Flow.LiveWords);
        Assert.True(await TestLinks.Within(Wait, () => rig.Tonight.Live));
        Assert.Empty(rig.Google.Calls);
    }

    [Fact]
    public async Task Tier_1_go_live_with_the_switch_off_leaves_obs_to_the_director()
    {
        using var rig = new Rig(new FakeObs());
        rig.Settings.ObsStartStopWithGoLive = false;
        await rig.ConnectedAsync();

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Empty(rig.Sent("StartStream"));
        Assert.StartsWith("Now press Start Streaming in OBS.", rig.Flow.LiveWords);
        Assert.False(rig.Tonight.Live);

        // The director presses Start Streaming in OBS: the piece opens.
        await rig.StreamingAsync();
        Assert.Single(rig.Tonight.Pieces);
    }

    [Fact]
    public async Task Go_live_with_race_video_off_turns_it_on_and_carries_on()
    {
        // WHY (29 Nov 2026, one-click plan G1): it used to stop at "Turn on Race video first".
        using var rig = new Rig(new FakeObs { FollowsStartStop = true });
        rig.Settings.VideoEnabled = false;
        rig.Settings.ObsStartStopWithGoLive = true;

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.True(rig.Settings.VideoEnabled);
        Assert.Equal(1, rig.Screen.FieldsChanged);
        Assert.Equal(1, rig.ObsStarts);
        Assert.Single(rig.Sent("StartStream"));
    }

    // ---------------------------------------------------------------- Go live, Tier 2

    [Fact]
    public async Task Tier_2_go_live_on_this_pc_gives_obs_the_key_makes_the_broadcast_starts_obs_and_takes_youtubes_start()
    {
        using var rig = new Rig(new FakeObs { FollowsStartStop = true }, samePc: true, signedIn: true);
        rig.Settings.ObsStartStopWithGoLive = true;
        GoLiveAnswers(rig);
        await rig.ConnectedAsync();

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        // The club's stream, made and kept.
        Assert.Equal("stream-1", rig.Settings.YouTubeReusableStreamId);

        // The key went to OBS over loopback, as rtmp_custom with the RTMPS server.
        var pushed = Data(rig.Sent("SetStreamServiceSettings").Single());
        Assert.Equal("rtmp_custom", pushed.GetProperty("streamServiceType").GetString());
        Assert.Equal("rtmps://a.rtmps.youtube.com/live2", pushed.GetProperty("streamServiceSettings").GetProperty("server").GetString());
        Assert.Equal("fake-key-1234", pushed.GetProperty("streamServiceSettings").GetProperty("key").GetString());
        Assert.Null(rig.Screen.KeyShown);

        // Tonight's broadcast made and bound, then OBS started.
        Assert.Equal(1, rig.Google.Count(HttpMethod.Post, "/liveBroadcasts"));
        Assert.Contains(rig.Google.Calls, c => c.Path.EndsWith("/liveBroadcasts/bind") && c.Url.Contains("streamId=stream-1"));
        Assert.Contains("\"ultraLow\"", rig.Google.Calls.Single(c => c.Method == HttpMethod.Post && c.Path.EndsWith("/liveBroadcasts")).Body);
        Assert.Single(rig.Sent("StartStream"));
        var types = rig.Fake.RequestTypes.ToList();
        Assert.True(types.IndexOf("SetStreamServiceSettings") < types.IndexOf("StartStream"));
        Assert.Equal(YouTubeNightState.WaitingForLive, rig.Flow.Night!.State);
        Assert.True(rig.Flow.YouTubeBusy);
        Assert.EndsWith("the piece takes the video by itself.", rig.Flow.LiveWords);
        Assert.True(await TestLinks.Within(Wait, () => rig.Tonight.Live));

        // YouTube goes live: the open piece takes the video and YouTube's own start.
        await YouTubeGoesLiveAsync(rig);
        var piece = rig.Tonight.Pieces.Single();
        Assert.Equal(Video, piece.VideoId);
        Assert.Equal(rig.Flow.Night!.ActualStartLaptopUtc, piece.StartedUtc);
        Assert.Equal(1, rig.Screen.LinkChecks);
        Assert.StartsWith("YouTube is live, since ", rig.Flow.LiveWords);
    }

    [Fact]
    public async Task Phase2_Go_live_with_obs_already_streaming_to_another_key_restarts_it_with_the_clubs()
    {
        // Stream reliability phase 2 (3 Dec 2026): before it, OBS already
        // streaming meant its key was never looked at.
        var obs = new FakeObs { FollowsStartStop = true, Streaming = true };
        obs.Answers["GetStreamServiceSettings"] = (true, 100, "", new
        {
            streamServiceType = "rtmp_custom",
            streamServiceSettings = new { server = "rtmps://a.rtmps.youtube.com/live2", key = "an-old-key-9999" },
        });
        using var rig = new Rig(obs, samePc: true, signedIn: true);
        rig.Settings.ObsStartStopWithGoLive = true;
        GoLiveAnswers(rig);
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status is { StreamKnown: true, Streaming: true }));

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        // Stopped, given the club's key, started again: in that order, with no question (nothing of tonight's was out).
        var types = rig.Fake.RequestTypes.ToList();
        Assert.True(types.IndexOf("StopStream") >= 0, string.Join(",", types));
        Assert.True(types.IndexOf("StopStream") < types.IndexOf("SetStreamServiceSettings"));
        Assert.True(types.IndexOf("SetStreamServiceSettings") < types.LastIndexOf("StartStream"));
        Assert.Equal("fake-key-1234", Data(rig.Sent("SetStreamServiceSettings").Single()).GetProperty("streamServiceSettings").GetProperty("key").GetString());
        Assert.Contains(StreamNightFlow.RestartWithKeyWords, rig.Screen.Live);
        Assert.Equal(YouTubeNightState.WaitingForLive, rig.Flow.Night!.State);
    }

    [Fact]
    public async Task Phase2_Go_live_with_obs_already_streaming_the_clubs_key_leaves_it_alone()
    {
        var obs = new FakeObs { FollowsStartStop = true, Streaming = true };
        obs.Answers["GetStreamServiceSettings"] = (true, 100, "", new
        {
            streamServiceType = "rtmp_custom",
            streamServiceSettings = new { server = "rtmps://a.rtmps.youtube.com/live2", key = "fake-key-1234" },
        });
        using var rig = new Rig(obs, samePc: true, signedIn: true);
        rig.Settings.ObsStartStopWithGoLive = true;
        GoLiveAnswers(rig);
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status is { StreamKnown: true, Streaming: true }));

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Empty(rig.Sent("StopStream"));
        Assert.Empty(rig.Sent("SetStreamServiceSettings"));
    }

    [Fact]
    public async Task Tier_2_go_live_with_obs_on_another_pc_shows_the_key_and_starts_obs_only_on_the_second_press()
    {
        using var rig = new Rig(new FakeObs { FollowsStartStop = true }, samePc: false, signedIn: true);
        rig.Settings.ObsStartStopWithGoLive = true;
        GoLiveAnswers(rig);
        await rig.ConnectedAsync();

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        // The key is shown, never sent over the network, and OBS isn't started.
        Assert.Equal(("rtmps://a.rtmps.youtube.com/live2", "fake-key-1234"), rig.Screen.KeyShown);
        Assert.StartsWith("OBS is on another PC: in OBS, Settings > Stream", rig.Flow.LiveWords);
        Assert.Empty(rig.Sent("StartStream"));
        Assert.Equal(0, rig.Google.Count(HttpMethod.Post, "/liveBroadcasts"));

        // Pasted into OBS; Go live again.
        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Single(rig.Sent("StartStream"));
        Assert.Equal(1, rig.Google.Count(HttpMethod.Post, "/liveBroadcasts"));
        Assert.Equal(1, rig.Google.Count(HttpMethod.Post, "/liveStreams"));
        Assert.DoesNotContain(rig.Fake.Requests, r => r.Type is "SetStreamServiceSettings" or "GetStreamServiceSettings");
        Assert.DoesNotContain(rig.Fake.Requests, r => r.Data.Contains("fake-key-1234", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Tier_2_go_live_when_youtube_refuses_the_stream_says_tier_1_still_works_and_leaves_obs_alone()
    {
        using var rig = new Rig(new FakeObs(), signedIn: true);
        rig.Google.On(HttpMethod.Post, "/liveStreams", FakeGoogle.Error(403, "liveStreamingNotEnabled"), HttpStatusCode.Forbidden);
        await rig.ConnectedAsync();

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.EndsWith(StreamNightFlow.WithoutSigningIn, rig.Flow.LiveWords);
        Assert.DoesNotContain("Tier", rig.Flow.LiveWords, StringComparison.Ordinal);
        Assert.Empty(rig.Sent("StartStream"));
        Assert.Empty(rig.Sent("SetStreamServiceSettings"));
    }

    // ---------------------------------------------------------------- Stop

    [Fact]
    public async Task Tier_1_stop_shows_thats_it_stops_obs_and_offers_copy_chapters()
    {
        using var rig = new Rig(new FakeObs { FollowsStartStop = true });
        rig.Settings.ObsStartStopWithGoLive = true;
        await rig.ConnectedAsync();
        await rig.StreamingAsync();
        rig.RacesInThePiece();
        rig.Flow.SetBeRightBack(true);

        await rig.Flow.StopStreamAsync(CancellationToken.None);

        Assert.Equal(new[] { "Stop" }, rig.Screen.Asked);
        Assert.Contains("OBS shows That's it for tonight...", rig.Screen.Live);
        Assert.True(await TestLinks.Within(Wait, () => rig.SceneAsked(ObsSetupPlan.ThatsIt)));
        Assert.Single(rig.Sent("StopStream"));
        Assert.False(rig.Flow.BeRightBack);
        Assert.True(rig.Screen.CopyChaptersShown);
        Assert.Contains("Heat 1", rig.Screen.Chapters);
        Assert.Contains("A Main", rig.Screen.Chapters);
        Assert.Contains("https://relay.example.test/c/thunder-valley/results", rig.Screen.Chapters);
        Assert.Equal("OBS is stopping the stream. Press Copy chapters and paste them into the video's description in YouTube Studio.", rig.Flow.LiveWords);
        Assert.True(await TestLinks.Within(Wait, () => !rig.Tonight.Live));
        Assert.Empty(rig.Google.Calls);
    }

    [Fact]
    public async Task Stop_answered_no_changes_nothing()
    {
        using var rig = new Rig(new FakeObs { FollowsStartStop = true });
        rig.Screen.Answer = false;
        await rig.ConnectedAsync();
        await rig.StreamingAsync();

        await rig.Flow.StopStreamAsync(CancellationToken.None);

        Assert.Empty(rig.Sent("StopStream"));
        Assert.Empty(rig.Sent("SetCurrentProgramScene"));
        Assert.True(rig.Tonight.Live);
    }

    [Fact]
    public async Task Tier_1_stop_with_the_switch_off_leaves_obs_streaming_and_says_so()
    {
        using var rig = new Rig(new FakeObs());
        rig.Settings.ObsStartStopWithGoLive = false;
        rig.CollectionCurrent = false;
        await rig.ConnectedAsync();
        await rig.StreamingAsync();

        await rig.Flow.StopStreamAsync(CancellationToken.None);

        Assert.Empty(rig.Sent("StopStream"));
        Assert.Empty(rig.Sent("SetCurrentProgramScene"));
        // With no races the chapters are only the results link, still offered to copy.
        Assert.Equal("Press Stop Streaming in OBS, and end the stream in YouTube Studio. Press Copy chapters and paste them into the video's description in YouTube Studio.", rig.Flow.LiveWords);
    }

    /// <summary>Tier 2 live, then Stop's YouTube answers: the broadcast is live, transition answers complete.</summary>
    private static async Task<Rig> TierTwoLiveAsync()
    {
        var rig = new Rig(new FakeObs { FollowsStartStop = true }, samePc: true, signedIn: true);
        rig.Settings.ObsStartStopWithGoLive = true;
        GoLiveAnswers(rig);
        await rig.ConnectedAsync();
        await rig.Flow.GoLiveAsync(CancellationToken.None);
        Assert.True(await TestLinks.Within(Wait, () => rig.Tonight.Live));
        await YouTubeGoesLiveAsync(rig);
        rig.RacesInThePiece();
        rig.Google.On(HttpMethod.Post, "/liveBroadcasts/transition", BroadcastJson(Video, "complete", rig.Title, "stream-1"));
        return rig;
    }

    private static bool IsVideoSnippet(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/videos") && s.Url.Contains("part=snippet");

    [Fact]
    public async Task Tier_2_stop_ends_the_broadcast_stops_obs_and_writes_the_chapters_into_the_description()
    {
        using var rig = await TierTwoLiveAsync();
        rig.Google.On(IsVideoSnippet, _ => FakeGoogle.Json("{\"items\":[{\"id\":\"" + Video + "\",\"snippet\":{\"title\":\"" + rig.Title + "\",\"categoryId\":\"17\",\"description\":\"Thunder Valley's Saturday racing.\"}}]}"));
        rig.Google.On(HttpMethod.Put, "/videos", "{\"id\":\"" + Video + "\"}");

        await rig.Flow.StopStreamAsync(CancellationToken.None);

        Assert.True(await TestLinks.Within(Wait, () => rig.SceneAsked(ObsSetupPlan.ThatsIt)));
        Assert.Equal(1, rig.Google.Count(HttpMethod.Post, "/liveBroadcasts/transition"));
        Assert.Contains(rig.Google.Calls, c => c.Path.EndsWith("/liveBroadcasts/transition") && c.Url.Contains("broadcastStatus=complete"));
        Assert.Equal(YouTubeNightState.Ended, rig.Flow.Night!.State);
        Assert.Single(rig.Sent("StopStream"));

        var update = rig.Google.Calls.Single(c => c.Method == HttpMethod.Put);
        var description = JsonDocument.Parse(update.Body).RootElement.GetProperty("snippet").GetProperty("description").GetString()!;
        Assert.StartsWith("Thunder Valley's Saturday racing.", description);
        Assert.Contains("0:00 ", description);
        Assert.Contains("A Main", description);
        Assert.False(rig.Screen.CopyChaptersShown);
        Assert.EndsWith("The chapters are in the video's description on YouTube.", rig.Flow.LiveWords);
    }

    [Fact]
    public async Task Tier_2_stop_whose_chapter_write_youtube_refuses_offers_copy_chapters()
    {
        using var rig = await TierTwoLiveAsync();
        rig.Google.On(IsVideoSnippet, _ => FakeGoogle.Json("{\"items\":[{\"id\":\"" + Video + "\",\"snippet\":{\"title\":\"" + rig.Title + "\",\"categoryId\":\"17\",\"description\":\"\"}}]}"));
        rig.Google.On(HttpMethod.Put, "/videos", FakeGoogle.Error(403, "forbidden"), HttpStatusCode.Forbidden);

        await rig.Flow.StopStreamAsync(CancellationToken.None);

        Assert.Equal(1, rig.Google.Count(HttpMethod.Put, "/videos"));
        Assert.True(rig.Screen.CopyChaptersShown);
        Assert.Contains("A Main", rig.Screen.Chapters);
        Assert.EndsWith("Press Copy chapters and paste them into the video's description in YouTube Studio.", rig.Flow.LiveWords);
    }

    // ---------------------------------------------------------------- Be right back

    [Fact]
    public async Task Be_right_back_switches_obs_and_back_to_the_races_own_scene()
    {
        using var rig = new Rig(new FakeObs());
        await rig.ConnectedAsync();

        rig.Flow.ToggleBeRightBack();

        Assert.True(rig.Flow.BeRightBack);
        Assert.True(rig.Screen.BeRightBackShown);
        Assert.Equal("OBS shows Be right back.", rig.Flow.LiveWords);
        Assert.True(await TestLinks.Within(Wait, () => rig.SceneAsked(ObsSetupPlan.BeRightBack)));

        rig.Flow.ToggleBeRightBack();

        Assert.False(rig.Flow.BeRightBack);
        Assert.False(rig.Screen.BeRightBackShown);
        Assert.Equal("Back to the race.", rig.Flow.LiveWords);
        Assert.True(await TestLinks.Within(Wait, () => rig.SceneAsked(ObsSetupPlan.Grid)));
    }

    [Fact]
    public async Task Be_right_back_before_obs_is_set_up_says_to_set_it_up()
    {
        using var rig = new Rig(new FakeObs());
        rig.CollectionCurrent = false;
        await rig.ConnectedAsync();

        rig.Flow.ToggleBeRightBack();

        Assert.False(rig.Flow.BeRightBack);
        Assert.StartsWith("OBS has no Be right back scene yet", rig.Flow.LiveWords);
        Assert.Empty(rig.Sent("SetCurrentProgramScene"));
    }

    // ---------------------------------------------------------------- Test the stream

    [Fact]
    public async Task Test_the_stream_passes_when_every_check_does_and_marks_the_piece_a_test_only_while_it_runs()
    {
        using var rig = new Rig(new FakeObs { BytesPerAnswer = 50_000 });
        await rig.ConnectedAsync();
        await rig.StreamingAsync();
        Assert.True(rig.Tonight.SetLink(0, Video));
        rig.RelayLive = Video;
        rig.Screen.StudioShowsPicture = true;
        var pieceWasTest = false;
        rig.PageAnswers = _ =>
        {
            pieceWasTest |= rig.Tonight.Pieces[^1].Test;
            return true;
        };

        await rig.Flow.TestTheStreamAsync(CancellationToken.None);

        Assert.Equal(new[] { "Test the stream" }, rig.Screen.Asked);
        Assert.True(pieceWasTest);
        Assert.False(rig.Tonight.Pieces[^1].Test);
        Assert.Equal(1, rig.Screen.RelayAsks);
        Assert.NotNull(rig.Flow.TestedUtc);
        Assert.StartsWith("Stream tested at ", rig.Flow.LiveWords);
        Assert.EndsWith("Everything works, from the camera to drivers' phones.", rig.Flow.LiveWords);
        Assert.StartsWith("https://relay.example.test/c/thunder-valley/live?testvideo=", rig.Screen.PhoneLink);
        Assert.Contains("✓ OBS is sending a picture.", rig.Screen.TestLines[^1]);
        Assert.False(rig.Screen.Testing);
        Assert.False(rig.Flow.Testing);

        // OBS was streaming before: the test leaves it streaming.
        Assert.Empty(rig.Sent("StopStream"));
    }

    [Fact]
    public async Task Test_the_stream_fails_at_the_first_red_check_and_keeps_no_tested_time()
    {
        using var rig = new Rig(new FakeObs { BytesPerAnswer = 50_000 });
        rig.PageAnswers = _ => false;
        await rig.ConnectedAsync();
        await rig.StreamingAsync();

        await rig.Flow.TestTheStreamAsync(CancellationToken.None);

        Assert.Null(rig.Flow.TestedUtc);
        Assert.Equal("The test didn't pass: The graphics page didn't answer. Start the phone pages server on Local Screens.", rig.Flow.LiveWords);
        Assert.Contains("✗ The graphics page didn't answer.", rig.Screen.TestLines[^1]);
        Assert.False(rig.Tonight.Pieces[^1].Test);
    }

    [Fact]
    public async Task Test_the_stream_that_started_obs_stops_it_after_and_its_piece_stays_a_test()
    {
        using var rig = new Rig(new FakeObs { FollowsStartStop = true, BytesPerAnswer = 50_000 });
        rig.Settings.ObsStartStopWithGoLive = true;
        rig.Screen.StudioShowsPicture = true;
        await rig.ConnectedAsync();

        await rig.Flow.TestTheStreamAsync(CancellationToken.None);

        // No link for the test's piece, so it runs out of time.
        Assert.Single(rig.Sent("StartStream"));
        Assert.Single(rig.Sent("StopStream"));
        Assert.StartsWith("The test didn't pass: Not finished in time: Waiting for tonight's YouTube link", rig.Flow.LiveWords);
        Assert.Null(rig.Flow.TestedUtc);
        Assert.True(rig.Tonight.Pieces.Single().Test);
        Assert.True(await TestLinks.Within(Wait, () => !rig.Tonight.Live));
    }

    [Fact]
    public async Task Test_the_stream_with_publishing_off_fails_at_once()
    {
        using var rig = new Rig(new FakeObs());
        rig.Settings.RelayEnabled = false;
        rig.Settings.ObsStartStopWithGoLive = false;
        await rig.ConnectedAsync();

        await rig.Flow.TestTheStreamAsync(CancellationToken.None);

        Assert.Empty(rig.Sent("StartStream"));
        Assert.StartsWith("The test didn't pass: Online publishing is off", rig.Flow.LiveWords);
    }

    // ---------------------------------------------------------------- Use the club's stream key instead

    [Fact]
    public async Task The_clubs_stream_key_is_refused_when_obs_is_on_another_pc()
    {
        using var rig = new Rig(new FakeObs(), samePc: false);
        rig.Screen.KeyToGive = ("rtmps://a.rtmps.youtube.com/live2", "club-key-5678");
        await rig.ConnectedAsync();

        await rig.Flow.UseClubStreamKeyAsync(CancellationToken.None);

        Assert.StartsWith("OBS is on another PC, so HeatCaller won't send the key over the network.", rig.Screen.LastObs);
        Assert.Equal(0, rig.Screen.KeyAsks);
        Assert.Empty(rig.Sent("SetStreamServiceSettings"));
    }

    [Fact]
    public async Task The_clubs_stream_key_goes_to_obs_on_this_pc()
    {
        using var rig = new Rig(new FakeObs(), samePc: true);
        rig.Screen.KeyToGive = ("rtmps://a.rtmps.youtube.com/live2", "club-key-5678");
        await rig.ConnectedAsync();

        await rig.Flow.UseClubStreamKeyAsync(CancellationToken.None);

        var pushed = Data(rig.Sent("SetStreamServiceSettings").Single());
        Assert.Equal("rtmp_custom", pushed.GetProperty("streamServiceType").GetString());
        Assert.Equal("club-key-5678", pushed.GetProperty("streamServiceSettings").GetProperty("key").GetString());
        Assert.Equal("OBS has the club's stream key.", rig.Screen.LastObs);
        Assert.Equal(1, rig.Screen.LookAgain);
    }

    [Fact]
    public async Task The_clubs_stream_key_cancelled_sends_nothing()
    {
        using var rig = new Rig(new FakeObs(), samePc: true);
        await rig.ConnectedAsync();

        await rig.Flow.UseClubStreamKeyAsync(CancellationToken.None);

        Assert.Equal(1, rig.Screen.KeyAsks);
        Assert.Empty(rig.Sent("SetStreamServiceSettings"));
    }

    [Fact]
    public async Task Obs_buttons_with_obs_not_connected_say_so()
    {
        using var rig = new Rig(new FakeObs());

        await rig.Flow.SetUpObsAsync(askFirst: true, CancellationToken.None);

        Assert.Equal("OBS isn't connected. Open OBS, and say where it is in the Camera and OBS row.", rig.Screen.LastObs);
        Assert.Empty(rig.Screen.Asked);

        // Said in a box too (28 Nov 2026: a line out of view looked like nothing happening).
        Assert.Equal(new[] { "OBS isn't connected. Open OBS, and say where it is in the Camera and OBS row." }, rig.Screen.Told);
    }

    // ---------------------------------------------------------------- Go live in one click (29 Nov 2026, plans/one-click-stream-plan.md)

    private const string Facecam = "Elgato Facecam 4K:\\\\?\\usb#vid_0fd9&pid_0092";
    private const string Laptopcam = "Integrated Camera:\\\\?\\usb#vid_04f2";

    /// <summary>OBS as Asher's was: HeatCaller's camera source there but empty, and these cameras to pick from.</summary>
    private static void CamerasInObs(Rig rig, params (string Name, string Id)[] cameras)
    {
        rig.Fake.Answers["GetInputSettings"] = (true, 100, "", new { inputKind = "dshow_input", inputSettings = new { } });
        rig.Fake.Answers["GetInputPropertiesListPropertyItems"] = (true, 100, "", new
        {
            propertyItems = cameras.Select(c => new { itemEnabled = true, itemName = c.Name, itemValue = c.Id }).ToArray(),
        });
    }

    private static string? CameraSet(Rig rig) =>
        rig.Sent("SetInputSettings").Select(Data)
            .Where(d => d.GetProperty("inputName").GetString() == ObsSetupPlan.CameraInput && d.GetProperty("inputSettings").TryGetProperty("video_device_id", out _))
            .Select(d => d.GetProperty("inputSettings").GetProperty("video_device_id").GetString())
            .LastOrDefault();

    [Fact]
    public async Task One_click_from_nothing_open_turns_on_video_starts_obs_sets_it_up_picks_the_camera_and_goes_live()
    {
        var fake = StreamSetupObsSetupTests.StatefulObs(out _);
        fake.FollowsStartStop = true;
        using var rig = new Rig(fake, samePc: true, signedIn: true);
        rig.Settings.VideoEnabled = false;
        rig.Settings.ObsStartStopWithGoLive = true;
        rig.CollectionCurrent = false;
        CamerasInObs(rig, ("OBS Virtual Camera", "obs-virtual"), ("Integrated Camera", Laptopcam), ("Elgato Facecam 4K", Facecam));
        GoLiveAnswers(rig);

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        // One press: no Set up OBS question, nothing in a box.
        Assert.Empty(rig.Screen.Asked);
        Assert.Empty(rig.Screen.Told);
        Assert.True(rig.Settings.VideoEnabled);
        Assert.Equal(1, rig.ObsStarts);

        // OBS set up, the camera there's no doubt about picked and remembered.
        Assert.Single(rig.Sent("CreateSceneCollection"));
        Assert.Equal(Facecam, CameraSet(rig));
        Assert.Equal(Facecam, rig.Settings.StreamCameraDeviceId);
        Assert.Equal("Elgato Facecam 4K", rig.Settings.StreamCameraName);
        Assert.Equal(Facecam, rig.Screen.CamerasShown?.Picked?.DeviceId);

        // NE3: no upload typed and it couldn't be measured - 720p30, and it says so.
        Assert.Equal(1, rig.Measures);
        Assert.Single(rig.Sent("SetVideoSettings"));
        Assert.Contains(rig.Screen.Live, w => w.StartsWith("Upload speed not known: streaming at 720p30.", StringComparison.Ordinal));

        // Then YouTube and OBS's stream, in that order (NE13: YouTube first, before OBS sends anything).
        Assert.Equal(1, rig.Google.Count(HttpMethod.Post, "/liveBroadcasts"));
        Assert.Single(rig.Sent("StartStream"));
        var types = rig.Fake.RequestTypes.ToList();
        Assert.True(types.IndexOf("CreateSceneCollection") < types.IndexOf("SetStreamServiceSettings"));
        Assert.True(types.IndexOf("SetStreamServiceSettings") < types.IndexOf("StartStream"));
        Assert.EndsWith("the piece takes the video by itself.", rig.Flow.LiveWords);
    }

    // ---------------------------------------------------------------- The auto speed check (29 Nov 2026)

    private static Rig SpeedRig(double? measured)
    {
        var fake = StreamSetupObsSetupTests.StatefulObs(out _);
        fake.FollowsStartStop = true;
        var rig = new Rig(fake, samePc: true, signedIn: true);
        rig.Settings.ObsStartStopWithGoLive = true;
        rig.CollectionCurrent = false;
        rig.Upload = measured;
        CamerasInObs(rig, ("Elgato Facecam 4K", Facecam));
        GoLiveAnswers(rig);
        return rig;
    }

    private static string VideoBitrate(Rig rig) =>
        rig.Sent("SetProfileParameter").Select(Data)
            .Single(d => d.GetProperty("parameterName").GetString() == "VBitrate")
            .GetProperty("parameterValue").GetString()!;

    [Fact]
    public async Task Go_live_measures_a_blank_upload_keeps_it_and_streams_at_what_it_found()
    {
        using var rig = SpeedRig(measured: 20);

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Equal(1, rig.Measures);
        Assert.Equal(20, rig.Settings.StreamUploadMbps);
        Assert.InRange(rig.Settings.StreamUploadMeasuredUtc!.Value, rig.Clock.Utc - TimeSpan.FromMinutes(5), rig.Clock.Utc);
        Assert.Equal(20, rig.Screen.UploadShown);
        Assert.Contains(UploadCheck.MeasuringWords, rig.Screen.Live);
        Assert.Contains("Upload measured at 20 Mbps: streaming at 1080p30.", rig.Screen.Live);
        Assert.DoesNotContain(rig.Screen.Live, w => w.StartsWith("Upload speed not known", StringComparison.Ordinal));

        // 20 Mbps up: 1080p30 at 6000 Kbps, not the 720p30 guess.
        Assert.Equal("6000", VideoBitrate(rig));
        Assert.Single(rig.Sent("StartStream"));
    }

    [Fact]
    public async Task A_typed_upload_is_never_measured_over()
    {
        using var rig = SpeedRig(measured: 50);
        rig.Settings.StreamUploadMbps = 8;
        rig.Settings.StreamUploadMeasuredUtc = null;

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Equal(0, rig.Measures);
        Assert.Equal(8, rig.Settings.StreamUploadMbps);
        Assert.Equal("3000", VideoBitrate(rig));
    }

    [Fact]
    public async Task A_measured_upload_is_measured_again_on_a_later_night_but_not_the_same_evening()
    {
        using (var later = SpeedRig(measured: 20))
        {
            later.Settings.StreamUploadMbps = 6;
            later.Settings.StreamUploadMeasuredUtc = later.Clock.Utc - TimeSpan.FromHours(9);

            await later.Flow.GoLiveAsync(CancellationToken.None);

            Assert.Equal(1, later.Measures);
            Assert.Equal(20, later.Settings.StreamUploadMbps);
        }

        using var same = SpeedRig(measured: 20);
        same.Settings.StreamUploadMbps = 6;
        same.Settings.StreamUploadMeasuredUtc = same.Clock.Utc - TimeSpan.FromHours(2);

        await same.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Equal(0, same.Measures);
        Assert.Equal(6, same.Settings.StreamUploadMbps);
    }

    [Fact]
    public async Task A_quality_picked_by_name_needs_no_measure()
    {
        using var rig = SpeedRig(measured: 50);
        rig.Settings.StreamQualityName = "720p30";

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Equal(0, rig.Measures);
        Assert.Equal("3000", VideoBitrate(rig));
    }

    [Fact]
    public async Task A_measure_that_fails_keeps_nothing_and_go_live_carries_on_at_720p30()
    {
        using var rig = SpeedRig(measured: null);

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Equal(1, rig.Measures);
        Assert.Equal(0, rig.Settings.StreamUploadMbps);
        Assert.Null(rig.Settings.StreamUploadMeasuredUtc);
        Assert.Null(rig.Screen.UploadShown);
        Assert.Contains("The upload speed couldn't be measured.", rig.Screen.Live);
        Assert.Contains(rig.Screen.Live, w => w.StartsWith("Upload speed not known: streaming at 720p30.", StringComparison.Ordinal));
        Assert.Single(rig.Sent("StartStream"));
    }

    [Fact]
    public async Task Set_up_obs_by_hand_measures_a_blank_upload_first_and_says_so_on_the_obs_card()
    {
        using var rig = new Rig(StreamSetupObsSetupTests.StatefulObs(out _));
        rig.Upload = 12;
        await rig.ConnectedAsync();

        await rig.Flow.SetUpObsAsync(askFirst: false, CancellationToken.None);

        Assert.Equal(1, rig.Measures);
        Assert.Contains(UploadCheck.MeasuringWords, rig.Screen.Obs);
        Assert.Equal(12, rig.Settings.StreamUploadMbps);
        Assert.Equal("6000", VideoBitrate(rig));
    }

    [Fact]
    public async Task An_obs_set_up_before_with_a_blank_upload_is_measured_and_gets_the_new_quality()
    {
        // WHY (29 Nov 2026, the build's review): Asher's OBS was set up already
        // with 0.0 in the box; measuring only before a first Set up OBS skipped him.
        using var rig = SpeedRig(measured: 20);
        rig.CollectionCurrent = true;
        // Set up before: its camera source has the camera picked (bug hunt 32 C3: the quality alone goes in now, not a whole Set up OBS that filled it).
        rig.Fake.Answers["GetInputSettings"] = (true, 100, "", new { inputKind = "dshow_input", inputSettings = new { video_device_id = Facecam } });

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Equal(1, rig.Measures);
        Assert.Contains("Putting 1080p30 into OBS...", rig.Screen.Live);
        Assert.Equal("6000", VideoBitrate(rig));
        Assert.Single(rig.Sent("StartStream"));
        var types = rig.Fake.RequestTypes.ToList();
        Assert.True(types.IndexOf("SetProfileParameter") < types.IndexOf("StartStream"));
    }

    [Fact]
    public async Task BugHunt32_C3_Go_lives_nightly_quality_leaves_scene_switching_and_the_mutes_as_the_director_left_them()
    {
        // Before: the whole of Set up OBS ran, ticking scene switching again and muting Mic/Aux again.
        using var rig = SpeedRig(measured: 20);
        rig.CollectionCurrent = true;
        // Set up before: its camera source has the camera picked (bug hunt 32 C3: the quality alone goes in now, not a whole Set up OBS that filled it).
        rig.Fake.Answers["GetInputSettings"] = (true, 100, "", new { inputKind = "dshow_input", inputSettings = new { video_device_id = Facecam } });
        rig.Settings.StreamMixEnabled = true;
        rig.Settings.ObsSwitchScenes = false;

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Contains("Putting 1080p30 into OBS...", rig.Screen.Live);
        Assert.False(rig.Settings.ObsSwitchScenes);
        Assert.Empty(rig.Sent("SetInputMute"));
        Assert.Empty(rig.Sent("CreateScene"));
        Assert.Equal("6000", VideoBitrate(rig));
        Assert.Single(rig.Sent("SetVideoSettings"));
        Assert.Single(rig.Sent("StartStream"));
    }

    [Fact]
    public async Task BugHunt32_C4_Go_live_with_the_virtual_camera_on_and_OBS_already_at_the_quality_goes_live()
    {
        // Before: refused with "OBS's Virtual Camera is on", though nothing needed changing.
        using var rig = SpeedRig(measured: 12);
        rig.CollectionCurrent = true;
        // Set up before: its camera source has the camera picked (bug hunt 32 C3: the quality alone goes in now, not a whole Set up OBS that filled it).
        rig.Fake.Answers["GetInputSettings"] = (true, 100, "", new { inputKind = "dshow_input", inputSettings = new { video_device_id = Facecam } });
        rig.Fake.Answers["GetVirtualCamStatus"] = (true, 100, "", new { outputActive = true });
        rig.Fake.Answers["GetVideoSettings"] = (true, 100, "", new { baseWidth = 1920, baseHeight = 1080, outputWidth = 1920, outputHeight = 1080, fpsNumerator = 30, fpsDenominator = 1 });

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Contains("Putting 1080p30 into OBS...", rig.Screen.Live);
        Assert.DoesNotContain(rig.Screen.Live, w => w.Contains("Virtual Camera", StringComparison.Ordinal));
        Assert.Empty(rig.Sent("SetVideoSettings"));
        Assert.Single(rig.Sent("StartStream"));
    }

    [Fact]
    public async Task An_obs_set_up_before_with_nothing_new_measured_is_left_alone()
    {
        using var rig = SpeedRig(measured: null);
        rig.CollectionCurrent = true;

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Equal(1, rig.Measures);
        Assert.Empty(rig.Sent("CreateSceneCollection"));
        Assert.Empty(rig.Sent("SetVideoSettings"));
        Assert.DoesNotContain(rig.Screen.Live, w => w.StartsWith("Putting ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Measure_is_refused_while_obs_streams()
    {
        using var rig = new Rig(StreamSetupObsSetupTests.StatefulObs(out _));
        rig.Fake.Streaming = true;
        rig.Upload = 30;
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.Streaming));
        var said = new List<string>();

        Assert.Null(await rig.Flow.MeasureUploadAsync(said.Add, CancellationToken.None));

        Assert.Equal(0, rig.Measures);
        Assert.Equal([StreamNightFlow.NotWhileStreaming], said);
    }

    [Fact]
    public async Task A_failed_measure_says_it_is_using_the_last_speed()
    {
        using var rig = new Rig(StreamSetupObsSetupTests.StatefulObs(out _));
        rig.Settings.StreamUploadMbps = 6;
        rig.Upload = null;
        var said = new List<string>();

        await rig.Flow.MeasureUploadAsync(said.Add, CancellationToken.None);

        Assert.Equal(6, rig.Settings.StreamUploadMbps);
        Assert.Equal("The upload speed couldn't be measured. Using the last one, 6 Mbps.", said[^1]);
    }

    [Fact]
    public async Task Measure_on_the_obs_card_measures_even_over_a_typed_speed()
    {
        using var rig = new Rig(StreamSetupObsSetupTests.StatefulObs(out _));
        rig.Settings.StreamUploadMbps = 4;
        rig.Upload = 30;
        var said = new List<string>();

        Assert.Equal(30, await rig.Flow.MeasureUploadAsync(said.Add, CancellationToken.None));

        Assert.Equal(30, rig.Settings.StreamUploadMbps);
        Assert.NotNull(rig.Settings.StreamUploadMeasuredUtc);
        Assert.Equal([UploadCheck.MeasuringWords, "Upload measured at 30 Mbps: streaming at 1080p30."], said);
    }

    [Fact]
    public async Task One_click_with_two_plug_in_cameras_stops_to_ask_and_the_second_press_carries_on_without_making_anything_twice()
    {
        var fake = StreamSetupObsSetupTests.StatefulObs(out _);
        fake.FollowsStartStop = true;
        using var rig = new Rig(fake, samePc: true, signedIn: true);
        rig.Settings.ObsStartStopWithGoLive = true;
        rig.CollectionCurrent = false;
        CamerasInObs(rig, ("Elgato Facecam 4K", Facecam), ("Logitech C920", "c920"));
        GoLiveAnswers(rig);

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Equal(new[] { OneClick.PickTheCamera }, rig.Screen.Told);
        Assert.Equal(OneClick.PickTheCamera, rig.Flow.LiveWords);
        Assert.Null(CameraSet(rig));
        Assert.Empty(rig.Sent("StartStream"));
        Assert.Empty(rig.Sent("SetStreamServiceSettings"));
        Assert.Empty(rig.Google.Calls);

        // The director picks the C920 on the OBS card; Go live again.
        rig.Settings.StreamCameraDeviceId = "c920";
        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Equal("c920", CameraSet(rig));
        Assert.Single(rig.Sent("CreateSceneCollection"));
        Assert.Equal(1, rig.Google.Count(HttpMethod.Post, "/liveBroadcasts"));
        Assert.Single(rig.Sent("StartStream"));
    }

    // ---------------------------------------------------------------- Motion while it works (30 Nov 2026, plans/stream-wait-motion-plan.md)

    private static StreamRun.Id?[] Started(Rig rig) =>
        rig.Screen.Steps.Where(s => s.State == StreamRun.State.Running).Select(s => s.Id).ToArray();

    [Fact]
    public async Task Go_live_from_nothing_says_each_step_in_order_and_ends_waiting_for_youtube_to_show_it()
    {
        var fake = StreamSetupObsSetupTests.StatefulObs(out _);
        fake.FollowsStartStop = true;
        using var rig = new Rig(fake, samePc: true, signedIn: true);
        rig.Settings.VideoEnabled = false;
        rig.Settings.ObsStartStopWithGoLive = true;
        rig.CollectionCurrent = false;
        CamerasInObs(rig, ("Elgato Facecam 4K", Facecam));
        GoLiveAnswers(rig);

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        var started = Started(rig);
        var order = new StreamRun.Id?[]
        {
            StreamRun.Id.TurnOnVideo, StreamRun.Id.Internet, StreamRun.Id.StartObs, StreamRun.Id.MeasureUpload, StreamRun.Id.SetUpObs,
            StreamRun.Id.FillCamera, StreamRun.Id.YouTubeStream, StreamRun.Id.Broadcast, StreamRun.Id.ObsSends, StreamRun.Id.YouTubeShows,
        };
        Assert.Equal(order, started.Where(order.Contains).ToArray());
        Assert.Equal(StreamRun.Id.YouTubeShows, started[^1]);
        Assert.DoesNotContain(rig.Screen.Steps, s => s.State is StreamRun.State.Stopped or StreamRun.State.Person);

        // The plan it expected says the same order, so the page can count down the steps still to come.
        Assert.Equal(order.Select(o => o!.Value), rig.Screen.Plan.Where(p => order.Contains(p)));
    }

    [Fact]
    public async Task Two_cameras_end_the_run_on_the_persons_turn_and_nothing_is_said_after_it()
    {
        var fake = StreamSetupObsSetupTests.StatefulObs(out _);
        fake.FollowsStartStop = true;
        using var rig = new Rig(fake, samePc: true, signedIn: true);
        rig.Settings.ObsStartStopWithGoLive = true;
        rig.CollectionCurrent = false;
        CamerasInObs(rig, ("Elgato Facecam 4K", Facecam), ("Logitech C920", "c920"));
        GoLiveAnswers(rig);

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        var last = rig.Screen.Steps[^1];
        Assert.Equal(StreamRun.State.Person, last.State);
        Assert.Equal(OneClick.PickTheCamera, last.Words);
        Assert.Equal(StreamRun.Id.FillCamera, Started(rig)[^1]);
    }

    [Fact]
    public async Task Stop_trying_stops_go_live_as_the_next_step_starts_and_makes_nothing_on_youtube()
    {
        // D1 (30 Nov 2026, Asher: "All as suggested"): between steps only.
        var fake = StreamSetupObsSetupTests.StatefulObs(out _);
        fake.FollowsStartStop = true;
        using var rig = new Rig(fake, samePc: true, signedIn: true);
        rig.Settings.ObsStartStopWithGoLive = true;
        rig.CollectionCurrent = false;
        CamerasInObs(rig, ("Elgato Facecam 4K", Facecam));
        GoLiveAnswers(rig);
        rig.Screen.OnStep = r =>
        {
            if (r is { Id: StreamRun.Id.FillCamera, State: StreamRun.State.Running })
            {
                rig.Flow.StopTrying();
            }
        };

        await Assert.ThrowsAsync<StreamStoppedTrying>(() => rig.Flow.GoLiveAsync(CancellationToken.None));

        // The camera step it was at finished; nothing after it started.
        Assert.Equal(StreamRun.Id.FillCamera, Started(rig)[^1]);
        Assert.Equal(Facecam, CameraSet(rig));
        Assert.Equal(0, rig.Google.Count(HttpMethod.Post, "/liveBroadcasts"));
        Assert.Empty(rig.Sent("StartStream"));

        // Pressed again, it carries on to the end; nothing is made twice.
        rig.Screen.OnStep = null;
        await rig.Flow.GoLiveAsync(CancellationToken.None);
        Assert.Single(rig.Sent("CreateSceneCollection"));
        Assert.Single(rig.Sent("StartStream"));
    }

    [Fact]
    public async Task A_stop_trying_left_from_a_finished_run_does_not_stop_the_next_one()
    {
        var fake = StreamSetupObsSetupTests.StatefulObs(out _);
        fake.FollowsStartStop = true;
        using var rig = new Rig(fake, samePc: true, signedIn: true);
        rig.Settings.ObsStartStopWithGoLive = true;
        rig.CollectionCurrent = false;
        CamerasInObs(rig, ("Elgato Facecam 4K", Facecam));
        GoLiveAnswers(rig);

        rig.Flow.StopTrying();
        rig.Flow.ForgetStopTrying();
        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Single(rig.Sent("StartStream"));
    }

    [Fact]
    public async Task Offline_stops_the_internet_step_with_its_words()
    {
        using var rig = new Rig(new FakeObs(), samePc: true, signedIn: true);
        rig.Net = NetCheck.Result.SignInPage;
        GoLiveAnswers(rig);

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Equal(StreamRun.Id.Internet, Started(rig)[^1]);
        Assert.Equal(new StreamRun.Report(null, StreamRun.State.Stopped, NetCheck.Words(NetCheck.Result.SignInPage)), rig.Screen.Steps[^1]);
    }

    [Fact]
    public async Task One_click_offline_stops_before_obs_or_youtube_is_touched()
    {
        using var rig = new Rig(new FakeObs(), samePc: true, signedIn: true);
        rig.Net = NetCheck.Result.SignInPage;
        GoLiveAnswers(rig);

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Equal(new[] { NetCheck.Words(NetCheck.Result.SignInPage) }, rig.Screen.Told);
        Assert.Equal(0, rig.ObsStarts);
        Assert.Empty(rig.Google.Calls);
        Assert.Empty(rig.Fake.Requests);
    }

    [Fact]
    public async Task One_click_starts_the_phone_pages_server_when_it_is_off()
    {
        using var rig = new Rig(new FakeObs { FollowsStartStop = true });
        rig.Settings.ObsStartStopWithGoLive = true;
        rig.Laptop = null;
        await rig.ConnectedAsync();

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Equal(1, rig.ServerStarts);
        Assert.Contains(OneClick.Words(OneClick.Step.StartServer), rig.Screen.Live);
        Assert.Single(rig.Sent("StartStream"));
    }

    [Fact]
    public async Task One_click_stops_when_the_server_starts_but_its_pages_dont_answer()
    {
        // NE11: another program on the port - running, but OBS would get nothing.
        using var rig = new Rig(new FakeObs());
        rig.Laptop = null;
        rig.PageAnswers = _ => false;

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Equal(new[] { StreamNightFlow.ServerDidNotStart }, rig.Screen.Told);
        Assert.Equal(0, rig.ObsStarts);
    }

    [Fact]
    public async Task One_click_stops_with_start_obss_own_words_when_obs_wont_start()
    {
        using var rig = new Rig(new FakeObs());
        rig.StartObs = _ => Task.FromResult<string?>("OBS isn't installed on this laptop. Press Get OBS in the Camera and OBS row, install it, then try again.");

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.StartsWith("OBS isn't installed on this laptop.", Assert.Single(rig.Screen.Told));
        Assert.Empty(rig.Fake.Requests);
    }

    [Fact]
    public async Task One_click_leaves_an_obs_that_is_already_streaming_alone()
    {
        var fake = StreamSetupObsSetupTests.StatefulObs(out _);
        using var rig = new Rig(fake);
        rig.CollectionCurrent = false;
        await rig.ConnectedAsync();
        await rig.StreamingAsync();

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Empty(rig.Sent("CreateSceneCollection"));
        Assert.Empty(rig.Screen.Told);
        Assert.StartsWith("OBS is already streaming.", rig.Flow.LiveWords);
    }

    [Fact]
    public async Task Set_up_obs_on_its_own_fills_an_empty_camera_with_the_only_real_camera()
    {
        // WHY (29 Nov 2026, Asher: "I'm not seeing the video feed in obs"): a blank Camera box made an empty camera source.
        var fake = StreamSetupObsSetupTests.StatefulObs(out _);
        using var rig = new Rig(fake);
        CamerasInObs(rig, ("OBS Virtual Camera", "obs-virtual"), ("Elgato Facecam 4K", Facecam));
        await rig.ConnectedAsync();

        Assert.True(await rig.Flow.SetUpObsAsync(askFirst: true, CancellationToken.None));

        Assert.Equal(Facecam, CameraSet(rig));
        Assert.Equal("The camera is Elgato Facecam 4K.", rig.Screen.LastObs);
    }

    // ---------------------------------------------------------------- The Stream page overhaul (29 Nov 2026, option H)

    [Fact]
    public async Task Set_up_obs_puts_the_look_picked_on_the_stream_page_into_obs()
    {
        // G2: a club's own look used to never reach OBS - Set up OBS always put Race night (auto) in.
        using var rig = new Rig(StreamSetupObsSetupTests.StatefulObs(out _));
        rig.Settings.StreamOverlayId = "upstate";
        await rig.ConnectedAsync();

        await rig.Flow.SetUpObsAsync(askFirst: false, CancellationToken.None);

        var overlay = rig.Sent("CreateInput").Select(Data).Single(d => d.GetProperty("inputName").GetString() == ObsSetupPlan.OverlayInput);
        Assert.Equal("http://localhost:8080/overlay/upstate", overlay.GetProperty("inputSettings").GetProperty("url").GetString());
    }

    [Fact]
    public async Task Fix_both_starts_obs_and_sets_it_up_but_never_goes_live()
    {
        // F3: the fix guide's one button does what Go live does before YouTube, and stops there.
        var fake = StreamSetupObsSetupTests.StatefulObs(out _);
        using var rig = new Rig(fake, samePc: true, signedIn: true);
        rig.CollectionCurrent = false;
        CamerasInObs(rig, ("Elgato Facecam 4K", Facecam));

        Assert.True(await rig.Flow.FixWhatItCanAsync(CancellationToken.None));

        Assert.Equal(1, rig.ObsStarts);
        Assert.Single(rig.Sent("CreateSceneCollection"));
        Assert.Equal(0, rig.Google.Count(HttpMethod.Post, "/liveBroadcasts"));
        Assert.Empty(rig.Sent("StartStream"));
        Assert.Empty(rig.Sent("SetStreamServiceSettings"));
    }

    [Fact]
    public async Task What_people_see_asks_obs_for_its_program_scene_and_a_picture_of_it_with_gets_only()
    {
        using var rig = new Rig(StreamSetupObsSetupTests.StatefulObs(out _));
        rig.Fake.Answers["GetCurrentProgramScene"] = (true, 100, "", new { currentProgramSceneName = "Starting soon" });
        rig.Fake.Answers["GetSourceScreenshot"] = (true, 100, "", new { imageData = "data:image/png;base64,iVBORw0KGgo=" });
        await rig.ConnectedAsync();

        var (scene, image) = await ObsSetup.ProgramShotAsync(rig.Link, CancellationToken.None, 420);

        Assert.Equal("Starting soon", scene);
        Assert.StartsWith("data:image/png", image);
        var asked = Data(rig.Sent("GetSourceScreenshot").Single());
        Assert.Equal("Starting soon", asked.GetProperty("sourceName").GetString());
        Assert.Equal(420, asked.GetProperty("imageWidth").GetInt32());
        Assert.All(rig.Fake.Requests, r => Assert.StartsWith("Get", r.Type));
    }

    [Fact]
    public async Task What_people_see_says_nothing_when_obs_gives_no_scene()
    {
        using var rig = new Rig(StreamSetupObsSetupTests.StatefulObs(out _));
        rig.Fake.Answers["GetCurrentProgramScene"] = (false, 600, "nope", null);
        await rig.ConnectedAsync();

        Assert.Equal((null, null), await ObsSetup.ProgramShotAsync(rig.Link, CancellationToken.None, 420));
        Assert.Empty(rig.Sent("GetSourceScreenshot"));
    }
}
