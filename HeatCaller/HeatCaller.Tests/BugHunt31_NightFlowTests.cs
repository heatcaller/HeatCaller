using System.Net;
using System.Net.Sockets;
using System.Text;
using static HeatCaller.Tests.StreamSetupYouTubeCallsTests;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 31 (1 Dec 2026), the stream night's flow, fixer N:
/// N1 a camera seen in OBS's program scene is the run's first look, so a
///    Wi-Fi blip later onto a Be right back picked in OBS's own window is not
///    "from before HeatCaller restarted";
/// N2 changing Who can watch while live reads the broadcast fresh first, so
///    a title or description typed in YouTube Studio since going live stays;
/// N3 Google refusing the saved sign-in for other sign-in details
///    (unauthorized_client) signs the page out, as invalid_grant does;
/// N4 Test the stream never puts tonight's broadcast on air: Stop lets go of
///    its stream, and the test is held while YouTube still holds it;
/// N5 Ready to race counts only a test from this race night (6am to 6am);
/// N6 a fixed link the relay still refuses is asked about again every two
///    minutes, and on Check again, until the relay takes it.
/// Lookback: NL1 only YouTube's answer at the press holds the test, never
/// the night's stale copy; NL2 the words say what frees it, and the director
/// is asked when YouTube can't be; NL3 the hold outlives a restart.
/// </summary>
public sealed class BugHunt31_NightFlowTests : IDisposable
{
    private const string Title = "Club race night, Thu 12 Nov";
    private const string Tonight = "2026-11-12";

    private readonly FakeClock _clock = new();
    private readonly FakeGoogle _google;
    private readonly GoogleHttp _http;
    private readonly MemoryNightStore _store = new();
    private readonly TempAppData _data = new();

    public BugHunt31_NightFlowTests()
    {
        _google = new FakeGoogle(_clock);
        _http = _clock.Http(_google);
    }

    public void Dispose() => _data.Dispose();

    private static YouTubeNightPlan Plan() => new()
    {
        Title = Title,
        NightId = Tonight,
        StreamId = "stream-1",
        Privacy = "unlisted",
        Latency = "ultraLow",
        Laptop = "TRACK-LAPTOP",
    };

    private YouTubeNight Night() => new(new YouTubeLive(_http, new FakeAccess()), _store, Plan());

    private static bool IsGetById(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("&id=");

    private static bool IsBind(FakeGoogle.Sent s) => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts/bind");

    private static bool IsUpdate(FakeGoogle.Sent s) => s.Method == HttpMethod.Put && s.Path.EndsWith("/liveBroadcasts");

    private void SavedTonight() =>
        _store.Record = new YouTubeNightRecord { NightId = Tonight, BroadcastId = "b1", Title = Title, StreamId = "stream-1", GoLivePressed = true };

    private static string WithDescription(string json, string description) =>
        json.Replace("\"snippet\":{", "\"snippet\":{\"description\":\"" + description + "\",", StringComparison.Ordinal);

    private static string Source(string fileName) =>
        File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", fileName));

    private static string RepoRoot
    {
        get
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "check.cmd")))
                {
                    return folder.FullName;
                }
            }

            throw new DirectoryNotFoundException("Couldn't find the repo root (the folder with check.cmd) above " + AppContext.BaseDirectory);
        }
    }

    private static string Between(string source, string from, string until)
    {
        var start = source.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"\"{from}\" is not in the file any more - this test needs its name updated.");
        var end = source.IndexOf(until, start + from.Length, StringComparison.Ordinal);
        Assert.True(end >= 0, $"\"{until}\" is not in the file any more - this test needs its name updated.");
        return source[start..end];
    }

    // ================================================================ N1: Be right back's first look

    [Theory]
    // Before: only a read scene counted, so the camera shown left it false all night.
    [InlineData(false, true, true)]
    // Not shown: the tick reads the scene and marks it there.
    [InlineData(false, false, false)]
    // OBS didn't answer: not a look.
    [InlineData(false, null, false)]
    // Once looked, it stays looked.
    [InlineData(true, false, true)]
    [InlineData(true, null, true)]
    public void BugHunt31_N1_The_camera_shown_is_the_first_look(bool lookedBefore, bool? cameraShown, bool looked) =>
        Assert.Equal(looked, StreamWiring.BeRightBackLookedAfterWatch(lookedBefore, cameraShown));

    [Fact]
    public void BugHunt31_N1_A_blip_onto_be_right_back_after_a_race_scene_start_is_not_taken_up_as_a_restart()
    {
        // The run began on a race scene: the camera was shown at the first watch.
        var looked = StreamWiring.BeRightBackLookedAfterWatch(false, cameraShown: true);

        // Later the director picks Be right back in OBS's own window; the link drops and comes back.
        Assert.False(MainForm.BeRightBackTakenUpAtStart(ObsSetupPlan.BeRightBack, streaming: true, held: false, lookedBefore: looked));

        // A real restart onto Be right back (no camera at the first watch) is still taken up.
        var restart = StreamWiring.BeRightBackLookedAfterWatch(false, cameraShown: false);
        Assert.True(MainForm.BeRightBackTakenUpAtStart(ObsSetupPlan.BeRightBack, streaming: true, held: false, lookedBefore: restart));
    }

    [Fact]
    public void BugHunt31_N1_The_camera_watch_marks_the_first_look()
    {
        var watch = Between(Source("MainForm.StreamSetup.cs"), "private async Task WatchCameraAsync(", "if (cameraShown == false)");
        // Only ever set true there: it runs off the window's thread and must not undo the tick's mark.
        Assert.Contains("if (StreamWiring.BeRightBackLookedAfterWatch(false, cameraShown))", watch);
        Assert.Contains("_brbLookedAtStart = true;", watch);
        Assert.DoesNotContain("_brbLookedAtStart = StreamWiring", watch);
    }

    // ================================================================ N2: Who can watch keeps Studio's edits

    [Fact]
    public async Task BugHunt31_N2_Changing_who_can_watch_while_live_keeps_the_title_and_description_typed_in_studio()
    {
        SavedTonight();
        var youTubeHas = BroadcastJson("b1", "live", Title, "stream-1", actualStart: "2026-11-28T00:00:20Z");
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(youTubeHas)));
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson.Replace("noData", "good")));
        _google.On(IsUpdate, s => FakeGoogle.Json(s.Body));

        var night = Night();
        await night.ResumeAsync(CancellationToken.None);
        Assert.Equal(YouTubeNightState.Live, night.State);

        // An hour in, the director renames it and adds sponsor links in YouTube Studio.
        youTubeHas = WithDescription(BroadcastJson("b1", "live", "Thunder Valley finals night", "stream-1", actualStart: "2026-11-28T00:00:20Z"), "Sponsors: the hobby shop");

        Assert.NotNull(await night.FollowPrivacyAsync("public", CancellationToken.None));

        // Before: the copy read at going live went back, with no description and the old title.
        var update = Assert.Single(_google.Calls, IsUpdate);
        Assert.Contains("Thunder Valley finals night", update.Body);
        Assert.Contains("Sponsors: the hobby shop", update.Body);
        Assert.Contains("\"public\"", update.Body);
        Assert.DoesNotContain(Title, update.Body);
    }

    [Fact]
    public async Task BugHunt31_N2_Already_changed_in_studio_sends_nothing()
    {
        SavedTonight();
        var youTubeHas = BroadcastJson("b1", "live", Title, "stream-1", actualStart: "2026-11-28T00:00:20Z");
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(youTubeHas)));
        _google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson.Replace("noData", "good")));

        var night = Night();
        await night.ResumeAsync(CancellationToken.None);

        youTubeHas = youTubeHas.Replace("\"unlisted\"", "\"public\"", StringComparison.Ordinal);

        Assert.Null(await night.FollowPrivacyAsync("public", CancellationToken.None));
        Assert.DoesNotContain(_google.Calls, IsUpdate);
        Assert.Equal("public", night.Broadcast!.PrivacyStatus);
    }

    // ================================================================ N3: a sign-in made for other details

    [Theory]
    [InlineData("invalid_grant", true)]
    // Before: kept, so the card said "Signed in as ..." and every Go live failed.
    [InlineData("unauthorized_client", true)]
    [InlineData("backendError", false)]
    [InlineData("rateLimitExceeded", false)]
    [InlineData("", false)]
    public void BugHunt31_N3_Which_refusals_drop_the_saved_sign_in(string reason, bool drops) =>
        Assert.Equal(drops, YouTubeAuth.RefusalDropsTheSignIn(reason));

    private const string FakeRefresh = "fake-refresh-token-1";

    private readonly YouTubeClientConfig _client = new("fake-id.apps.googleusercontent.com", "FAKE-CLIENT-SECRET",
        YouTubeClientConfig.DefaultAuthUri, YouTubeClientConfig.DefaultTokenUri, YouTubeClientSource.File);

    private string TokenPath => Path.Combine(_data.Folder, YouTubeAuth.TokenFileName);

    private static string Tokens(string access, string refresh) =>
        "{\"access_token\":\"" + access + "\",\"expires_in\":3599,\"token_type\":\"Bearer\",\"refresh_token\":\"" + refresh + "\"}";

    private static string Channel(string id, string title) =>
        "{\"items\":[{\"id\":\"" + id + "\",\"snippet\":{\"title\":\"" + title + "\",\"thumbnails\":{}}}]}";

    // Plays the browser: comes back to the return address with a code.
    private static bool Browser(Uri url)
    {
        var query = url.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));

        _ = Task.Run(async () =>
        {
            var back = new Uri(query["redirect_uri"]);
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(IPAddress.Loopback, back.Port);
            var stream = tcp.GetStream();
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"GET /?state={Uri.EscapeDataString(query["state"])}&code=fake-code HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n"));
            using var reader = new StreamReader(stream);
            await reader.ReadToEndAsync();
        });

        return true;
    }

    [Fact]
    public async Task BugHunt31_N3_A_sign_in_google_refuses_for_new_sign_in_details_signs_the_page_out()
    {
        _google.On(HttpMethod.Post, "/token", Tokens("fake-access-1", FakeRefresh), once: true);
        _google.On(HttpMethod.Get, "/channels", Channel("UC-A", "Club A"), once: true);
        var auth = new YouTubeAuth(_client, _http, TokenPath, Browser);
        await auth.SignInAsync(chooseAccount: false, CancellationToken.None);
        Assert.True(auth.IsSignedIn);

        var lost = 0;
        auth.SignInLost += () => lost++;

        // The club saved its own sign-in details under Advanced; Google won't refresh the old sign-in with them.
        _google.On(HttpMethod.Post, "/token", "{\"error\":\"unauthorized_client\"}", HttpStatusCode.Unauthorized);
        auth.ForgetAccessToken();
        var ex = await Assert.ThrowsAsync<YouTubeException>(() => auth.GetAccessTokenAsync(CancellationToken.None));

        Assert.Equal(YouTubeFailure.SignInAgain, ex.Failure);
        Assert.Equal(1, lost);
        Assert.False(auth.IsSignedIn);
        Assert.False(File.Exists(TokenPath));
    }

    // ================================================================ N4: Test the stream stays a test

    [Theory]
    [InlineData((int)YouTubeNightState.WaitingForLive, (int)YouTubeStreamHold.Free, StreamNightRules.TestWaitsForStop)]
    [InlineData((int)YouTubeNightState.Preparing, (int)YouTubeStreamHold.Free, StreamNightRules.TestWaitsForStop)]
    [InlineData((int)YouTubeNightState.Ended, (int)YouTubeStreamHold.Held, StreamNightRules.TestWaitsForStudio)]
    [InlineData((int)YouTubeNightState.Ended, (int)YouTubeStreamHold.Free, null)]
    [InlineData((int)YouTubeNightState.Scheduled, (int)YouTubeStreamHold.Free, null)]
    [InlineData((int)YouTubeNightState.Off, (int)YouTubeStreamHold.Free, null)]
    public void BugHunt31_N4_When_the_test_is_held(int state, int hold, string? held) =>
        Assert.Equal(held, StreamNightRules.TestHeldFor((YouTubeNightState)state, (YouTubeStreamHold)hold));

    [Theory]
    // A Stop refused for YouTube's allowance, or a night failed after the bind: YouTube's answer holds it.
    [InlineData((int)YouTubeNightState.QuotaGone, (int)YouTubeStreamHold.Held, StreamNightRules.TestWaitsForStudio)]
    [InlineData((int)YouTubeNightState.Failed, (int)YouTubeStreamHold.Held, StreamNightRules.TestWaitsForStudio)]
    [InlineData((int)YouTubeNightState.Ended, (int)YouTubeStreamHold.Held, StreamNightRules.TestWaitsForStudio)]
    // Lookback NL2: YouTube couldn't be asked, and the words say so.
    [InlineData((int)YouTubeNightState.Failed, (int)YouTubeStreamHold.NoAnswer, StreamNightRules.TestWaitsForAnAnswer)]
    [InlineData((int)YouTubeNightState.QuotaGone, (int)YouTubeStreamHold.AllowanceGone, StreamNightRules.TestWaitsForTheAllowance)]
    [InlineData((int)YouTubeNightState.QuotaGone, (int)YouTubeStreamHold.Free, null)]
    // Live: the test asks first, as before (L23).
    [InlineData((int)YouTubeNightState.Live, (int)YouTubeStreamHold.Held, null)]
    public void BugHunt31_N4_A_broadcast_still_bound_holds_the_test_whatever_the_state(int state, int hold, string? held) =>
        Assert.Equal(held, StreamNightRules.TestHeldFor((YouTubeNightState)state, (YouTubeStreamHold)hold));

    [Fact]
    public void BugHunt31_N4_No_youtube_night_never_holds_the_test() =>
        Assert.Null(StreamNightRules.TestHeldFor(null, YouTubeStreamHold.Free));

    [Fact]
    public void BugHunt31_N4_Held_before_obs_is_asked_to_start()
    {
        var test = Between(Source("StreamNightFlow.cs"), "public async Task TestTheStreamAsync(", "internal static class StreamNightRules");
        var held = test.IndexOf("StreamNightRules.TestHeldFor(", StringComparison.Ordinal);
        Assert.True(held >= 0);
        Assert.True(held < test.IndexOf("ObsSetup.StartStreamAsync(", StringComparison.Ordinal));
        Assert.True(held < test.IndexOf("_testing = true;", StringComparison.Ordinal));
    }

    private async Task<YouTubeNight> WaitingNightAsync()
    {
        SavedTonight();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))), once: true);
        var night = Night();
        await night.ResumeAsync(CancellationToken.None);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        return night;
    }

    private static Task<YouTubeStreamHold> HoldAsync(YouTubeNight night) => night.LetGoOfTheStreamAsync(CancellationToken.None);

    [Fact]
    public async Task BugHunt31_N4_Stop_before_youtube_went_live_lets_go_of_the_clubs_stream()
    {
        var night = await WaitingNightAsync();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))));
        _google.On(IsBind, _ => FakeGoogle.Json(BroadcastJson("b1", "ready", Title, "")));

        Assert.True(await night.StopAsync(CancellationToken.None));

        // Before: left bound, set to start and stop by itself on the club's key.
        var bind = Assert.Single(_google.Calls, IsBind);
        Assert.Contains("id=b1", bind.Url);
        Assert.DoesNotContain("streamId", bind.Url);
        Assert.Equal(YouTubeNightState.Ended, night.State);
        Assert.Equal(YouTubeWords.NeverWentLive, night.Words);
        Assert.False(night.StillBound);
        Assert.Null(_store.Record);

        // Nothing to ask about: the test runs without asking YouTube again.
        var sent = _google.Calls.Count;
        Assert.Null(StreamNightRules.TestHeldFor(night.State, await HoldAsync(night)));
        Assert.Equal(sent, _google.Calls.Count);
    }

    [Fact]
    public async Task BugHunt31_N4_YouTube_not_letting_go_holds_the_test_until_it_does()
    {
        var night = await WaitingNightAsync();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))), once: true);
        _google.On(IsBind, _ => FakeGoogle.Json(FakeGoogle.Error(403, "forbidden"), HttpStatusCode.Forbidden), once: true);

        // Stop still ends tonight's night; the broadcast stays held to the stream.
        Assert.True(await night.StopAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.Ended, night.State);
        Assert.True(night.StillBound);

        // Asked again at the next Test the stream, and YouTube still says no: still held.
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))), once: true);
        _google.On(IsBind, _ => FakeGoogle.Json(FakeGoogle.Error(403, "forbidden"), HttpStatusCode.Forbidden), once: true);
        var hold = await HoldAsync(night);
        Assert.Equal(YouTubeStreamHold.Held, hold);
        Assert.Equal(StreamNightRules.TestWaitsForStudio, StreamNightRules.TestHeldFor(night.State, hold));
        Assert.True(night.StillBound);

        // The director deletes it in YouTube Studio: the next test runs.
        _google.On(IsGetById, _ => FakeGoogle.Json(Items()));
        hold = await HoldAsync(night);
        Assert.Equal(YouTubeStreamHold.Free, hold);
        Assert.False(night.StillBound);
        Assert.Null(StreamNightRules.TestHeldFor(night.State, hold));
    }

    [Fact]
    public async Task BugHunt31_N4_A_stop_refused_for_the_allowance_still_holds_the_test()
    {
        var night = await WaitingNightAsync();
        _http.Guard.QuotaUsedUp();

        Assert.False(await night.StopAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.QuotaGone, night.State);

        // Before: QuotaGone wasn't held, and the test started the bound broadcast.
        // Lookback NL2: YouTube can't be asked, and the words and the question say so.
        var hold = await HoldAsync(night);
        Assert.Equal(YouTubeStreamHold.AllowanceGone, hold);
        Assert.Equal(StreamNightRules.TestWaitsForTheAllowance, StreamNightRules.TestHeldFor(night.State, hold));
        Assert.Equal(StreamNightRules.TestAskUnderTheAllowance, StreamNightRules.TestAskWithoutYouTube(night.State, hold));
    }

    [Fact]
    public void BugHunt31_N4_What_still_holds_the_stream()
    {
        Assert.False(YouTubeNight.StillHeldAfterStop(null));
        Assert.False(YouTubeNight.StillHeldAfterStop(Read(BroadcastJson("b1", "ready", Title, ""))));
        Assert.False(YouTubeNight.StillHeldAfterStop(Read(BroadcastJson("b1", "complete", Title, "stream-1"))));
        Assert.True(YouTubeNight.StillHeldAfterStop(Read(BroadcastJson("b1", "ready", Title, "stream-1"))));
        Assert.True(YouTubeNight.StillHeldAfterStop(Read(BroadcastJson("b1", "live", Title, ""))));

        Assert.False(StreamNightRules.HoldsTheStream(null));
        Assert.True(StreamNightRules.HoldsTheStream(Read(BroadcastJson("b1", "ready", Title, "stream-1"))));
        Assert.False(StreamNightRules.HoldsTheStream(Read(BroadcastJson("b1", "ready", Title, ""))));
        Assert.False(StreamNightRules.HoldsTheStream(Read(BroadcastJson("b1", "live", Title, "stream-1"))));
        Assert.False(StreamNightRules.HoldsTheStream(Read(BroadcastJson("b1", "complete", Title, "stream-1"))));

        static YouTubeBroadcast Read(string json) =>
            YouTubeLive.ReadBroadcast(System.Text.Json.Nodes.JsonNode.Parse(json) as System.Text.Json.Nodes.JsonObject)!;
    }

    // ================================================================ N4 lookback NL1: only YouTube's answer holds the test

    [Fact]
    public async Task BugHunt31_NL1_A_broadcast_deleted_while_go_live_waits_does_not_hold_the_test()
    {
        var night = await WaitingNightAsync();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items()));

        // The live check finds it deleted in YouTube Studio.
        for (var i = 0; i < 30 && night.State == YouTubeNightState.WaitingForLive; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await night.TickAsync(CancellationToken.None);
        }

        Assert.Equal(YouTubeNightState.Failed, night.State);
        Assert.Equal(YouTubeWords.BroadcastGone, night.Words);

        // Before: the copy still read "ready" and bound, and the test was refused all night.
        Assert.False(StreamNightRules.HoldsTheStream(night.Broadcast));
        var sent = _google.Calls.Count;
        Assert.Null(StreamNightRules.TestHeldFor(night.State, await HoldAsync(night)));
        Assert.Equal(sent, _google.Calls.Count);
    }

    [Theory]
    // Gone: deleted in YouTube Studio before Stop.
    [InlineData(null)]
    // Over: ended in YouTube Studio before Stop.
    [InlineData("complete")]
    public async Task BugHunt31_NL1_Stop_finding_it_gone_or_over_does_not_hold_the_test(string? lifeCycle)
    {
        var night = await WaitingNightAsync();
        var items = lifeCycle is null ? Items() : Items(BroadcastJson("b1", lifeCycle, Title, "stream-1"));
        _google.On(IsGetById, _ => FakeGoogle.Json(items));

        Assert.True(await night.StopAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.Ended, night.State);

        Assert.False(StreamNightRules.HoldsTheStream(night.Broadcast));
        Assert.False(night.StillBound);
        Assert.Null(StreamNightRules.TestHeldFor(night.State, await HoldAsync(night)));
    }

    [Fact]
    public async Task BugHunt31_NL1_Stop_just_after_youtube_started_it_does_not_hold_the_test()
    {
        var night = await WaitingNightAsync();
        // YouTube started it before the live check saw it; Stop ends it.
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "live", Title, "stream-1"))), once: true);
        _google.On(s => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts/transition"),
            _ => FakeGoogle.Json(BroadcastJson("b1", "complete", Title, "stream-1")));

        Assert.True(await night.StopAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.Ended, night.State);

        // Before: the copy still read "ready" with stream-1 bound, and nothing read YouTube again.
        Assert.False(StreamNightRules.HoldsTheStream(night.Broadcast));
        Assert.Null(StreamNightRules.TestHeldFor(night.State, await HoldAsync(night)));
    }

    [Fact]
    public async Task BugHunt31_NL1_A_stale_copy_is_asked_about_and_let_go_when_youtube_has_deleted_it()
    {
        // A Stop refused for the allowance leaves the copy Upcoming and bound.
        var night = await WaitingNightAsync();
        _http.Guard.QuotaUsedUp();
        Assert.False(await night.StopAsync(CancellationToken.None));
        Assert.True(StreamNightRules.HoldsTheStream(night.Broadcast));

        // YouTube's day turns; the director has deleted it in YouTube Studio meanwhile.
        _http.Guard.Reset();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items()));

        // Before: held by the copy for the rest of the run, whatever YouTube said.
        Assert.Equal(YouTubeStreamHold.Free, await HoldAsync(night));
        Assert.False(StreamNightRules.HoldsTheStream(night.Broadcast));
    }

    [Fact]
    public async Task BugHunt31_NL1_Nothing_is_asked_or_let_go_while_go_live_waits()
    {
        var night = await WaitingNightAsync();
        var sent = _google.Calls.Count;

        // The broadcast waiting for the stream is Go live's: never unbound by a test press.
        var hold = await HoldAsync(night);
        Assert.Equal(YouTubeStreamHold.Free, hold);
        Assert.Equal(sent, _google.Calls.Count);
        Assert.Equal(StreamNightRules.TestWaitsForStop, StreamNightRules.TestHeldFor(night.State, hold));
    }

    // ================================================================ N4 lookback NL2: the words say what frees the test

    [Fact]
    public void BugHunt31_NL2_The_words_never_send_the_director_to_go_live()
    {
        foreach (var words in new[]
        {
            StreamNightRules.TestWaitsForStudio,
            StreamNightRules.TestWaitsForAnAnswer,
            StreamNightRules.TestWaitsForTheAllowance,
            StreamNightRules.TestAskWithNoAnswer,
            StreamNightRules.TestAskUnderTheAllowance,
        })
        {
            Assert.DoesNotContain("Go live", words);
        }

        // Under the allowance, waiting a minute changes nothing: not promised.
        Assert.DoesNotContain("in a minute", StreamNightRules.TestWaitsForTheAllowance);
        Assert.DoesNotContain("in a minute", StreamNightRules.TestAskUnderTheAllowance);
    }

    [Theory]
    [InlineData((int)YouTubeNightState.Failed, (int)YouTubeStreamHold.NoAnswer, StreamNightRules.TestAskWithNoAnswer)]
    [InlineData((int)YouTubeNightState.QuotaGone, (int)YouTubeStreamHold.AllowanceGone, StreamNightRules.TestAskUnderTheAllowance)]
    // YouTube answered that it still holds it: nothing to ask, it would go on air.
    [InlineData((int)YouTubeNightState.Ended, (int)YouTubeStreamHold.Held, null)]
    [InlineData((int)YouTubeNightState.Ended, (int)YouTubeStreamHold.Free, null)]
    // Go live is on its way: Stop first, never asked.
    [InlineData((int)YouTubeNightState.WaitingForLive, (int)YouTubeStreamHold.NoAnswer, null)]
    public void BugHunt31_NL2_The_director_is_asked_only_when_youtube_cant_be(int state, int hold, string? ask) =>
        Assert.Equal(ask, StreamNightRules.TestAskWithoutYouTube((YouTubeNightState)state, (YouTubeStreamHold)hold));

    [Fact]
    public async Task BugHunt31_NL2_No_answer_from_youtube_holds_the_test_with_its_own_words()
    {
        var night = await WaitingNightAsync();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))), once: true);
        _google.On(IsBind, _ => FakeGoogle.Json(FakeGoogle.Error(403, "forbidden"), HttpStatusCode.Forbidden), once: true);
        Assert.True(await night.StopAsync(CancellationToken.None));

        _google.On(IsGetById, _ => FakeGoogle.Json(FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable));
        var hold = await HoldAsync(night);
        Assert.Equal(YouTubeStreamHold.NoAnswer, hold);
        Assert.Equal(StreamNightRules.TestWaitsForAnAnswer, StreamNightRules.TestHeldFor(night.State, hold));
        Assert.True(night.StillBound);
    }

    [Fact]
    public void BugHunt31_NL2_The_question_comes_before_the_test_runs()
    {
        var test = Between(Source("StreamNightFlow.cs"), "public async Task TestTheStreamAsync(", "internal static class StreamNightRules");
        var ask = test.IndexOf("StreamNightRules.TestAskWithoutYouTube(", StringComparison.Ordinal);
        Assert.True(ask >= 0);
        Assert.Contains("_screen.Confirm(ask, \"Test the stream\")", test);
        Assert.True(ask < test.IndexOf("ObsSetup.StartStreamAsync(", StringComparison.Ordinal));
    }

    // ================================================================ N4 lookback NL3: the hold outlives a restart

    private async Task<YouTubeNight> StoppedStillBoundAsync()
    {
        var night = await WaitingNightAsync();
        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))), once: true);
        _google.On(IsBind, _ => FakeGoogle.Json(FakeGoogle.Error(403, "forbidden"), HttpStatusCode.Forbidden), once: true);
        Assert.True(await night.StopAsync(CancellationToken.None));
        Assert.True(night.StillBound);
        return night;
    }

    [Fact]
    public async Task BugHunt31_NL3_A_stop_youtube_wouldnt_let_go_of_keeps_its_record_marked()
    {
        await StoppedStillBoundAsync();

        // Before: Stop let the record go, so a restart forgot the hold.
        var record = Assert.IsType<YouTubeNightRecord>(_store.Record);
        Assert.Equal("b1", record.BroadcastId);
        Assert.True(record.StoppedStillBound);
        Assert.False(record.GoLivePressed);
    }

    [Fact]
    public async Task BugHunt31_NL3_After_a_restart_the_test_is_still_held_even_with_no_answer()
    {
        await StoppedStillBoundAsync();

        // HeatCaller closes and opens again: the start-up resume asks nothing.
        var again = Night();
        var sent = _google.Calls.Count;
        Assert.False(await again.ResumeAsync(CancellationToken.None));
        Assert.Equal(sent, _google.Calls.Count);
        Assert.NotEqual(YouTubeNightState.WaitingForLive, again.State);
        Assert.True(again.StillBound);

        // Before: the test ran and put tonight's broadcast on air. Now no answer still holds it.
        _google.On(IsGetById, _ => FakeGoogle.Json(FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable));
        Assert.Equal(YouTubeStreamHold.NoAnswer, await HoldAsync(again));
        Assert.NotNull(_store.Record);
    }

    [Fact]
    public async Task BugHunt31_NL3_A_go_live_with_no_answer_after_a_restart_still_holds_the_test()
    {
        await StoppedStillBoundAsync();
        var again = Night();
        await again.ResumeAsync(CancellationToken.None);

        // Go live clears the hold in memory, then YouTube doesn't answer.
        _google.On(IsGetById, _ => FakeGoogle.Json(FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable));
        _google.On(s => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts"),
            _ => FakeGoogle.Json(FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable));
        await again.GoLiveAsync(CancellationToken.None);
        Assert.False(again.StillBound);

        // The marked record still holds it.
        Assert.NotEqual(YouTubeStreamHold.Free, await HoldAsync(again));
    }

    [Fact]
    public async Task BugHunt31_NL3_After_a_restart_the_hold_goes_once_youtube_lets_go()
    {
        await StoppedStillBoundAsync();
        var again = Night();
        await again.ResumeAsync(CancellationToken.None);

        _google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))), once: true);
        _google.On(IsBind, _ => FakeGoogle.Json(BroadcastJson("b1", "ready", Title, "")), once: true);

        Assert.Equal(YouTubeStreamHold.Free, await HoldAsync(again));
        Assert.False(again.StillBound);
        Assert.Null(_store.Record);
    }

    // ================================================================ N5: tested tonight, 6am to 6am

    private static ReadyFacts Facts(DateTime? testedUtc) => new(
        DecoderConnected: true, DecoderHeardTonight: true, PhoneServerRunning: true, WebsiteOnline: true, VoiceProblem: null,
        HeatsBuilt: true, HeatsPosted: true, NotHeard: Array.Empty<string>(), PapersNotInOrder: null, LastBackupUtc: null,
        StreamProblem: string.Empty, StreamTestedUtc: testedUtc);

    private static CloseNightChecklist.Item StreamLine(DateTime? testedUtc, DateTime nowUtc) =>
        ReadyChecklist.Build(Facts(testedUtc), nowUtc, null, new HashSet<string>()).Single(i => i.Key == "stream");

    [Fact]
    public void BugHunt31_N5_Last_nights_test_does_not_tick_the_next_race_night()
    {
        var tested = new DateTime(2026, 11, 12, 19, 12, 0, DateTimeKind.Local).ToUniversalTime();
        var nextNight = new DateTime(2026, 11, 13, 18, 0, 0, DateTimeKind.Local).ToUniversalTime();

        // Before: ticked, "tested at 7:12 PM" from yesterday.
        Assert.False(StreamLine(tested, nextNight).Done);
        Assert.Null(ReadyChecklist.TestedTonight(tested, nextNight));
    }

    [Fact]
    public void BugHunt31_N5_A_test_tonight_still_ticks_it_past_midnight()
    {
        var tested = new DateTime(2026, 11, 12, 19, 12, 0, DateTimeKind.Local).ToUniversalTime();

        Assert.True(StreamLine(tested, new DateTime(2026, 11, 12, 21, 0, 0, DateTimeKind.Local).ToUniversalTime()).Done);
        // Still the same race night at 2am (it runs 6am to 6am).
        Assert.Equal(tested, ReadyChecklist.TestedTonight(tested, new DateTime(2026, 11, 13, 2, 0, 0, DateTimeKind.Local).ToUniversalTime()));
        Assert.Null(ReadyChecklist.TestedTonight(tested, new DateTime(2026, 11, 13, 6, 30, 0, DateTimeKind.Local).ToUniversalTime()));
        Assert.Null(ReadyChecklist.TestedTonight(null, tested));
    }

    // ================================================================ N6: the relay asked again

    [Fact]
    public void BugHunt31_N6_A_playable_link_the_relay_still_refuses_is_asked_about_again_every_two_minutes()
    {
        var two = TimeSpan.FromMinutes(2);

        // Before: never due again once Playable, so one lost ask was all there was.
        Assert.True(StreamWiring.LinkCheckDue("v1", "v1", YouTubeVerdict.Playable, relayRefusesIt: true, two));
        Assert.False(StreamWiring.LinkCheckDue("v1", "v1", YouTubeVerdict.Playable, relayRefusesIt: true, TimeSpan.FromSeconds(30)));

        // Taken by the relay: left alone.
        Assert.False(StreamWiring.LinkCheckDue("v1", "v1", YouTubeVerdict.Playable, relayRefusesIt: false, TimeSpan.FromHours(1)));

        // As before: a new video at once, one not playable every two minutes.
        Assert.True(StreamWiring.LinkCheckDue("v2", "v1", YouTubeVerdict.Playable, relayRefusesIt: false, TimeSpan.Zero));
        Assert.True(StreamWiring.LinkCheckDue("v1", "v1", null, relayRefusesIt: false, two));
        Assert.False(StreamWiring.LinkCheckDue("v1", "v1", null, relayRefusesIt: false, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void BugHunt31_N6_Check_again_sends_the_ask_again()
    {
        // CheckStreamLinkNow puts the last check at DateTime.MinValue.
        var sinceChecked = new DateTime(2026, 11, 12, 20, 0, 0, DateTimeKind.Utc) - DateTime.MinValue;
        Assert.True(StreamWiring.LinkCheckDue("v1", "v1", YouTubeVerdict.Playable, relayRefusesIt: true, sinceChecked));

        var watch = Source("MainForm.Stream.cs");
        Assert.Contains("StreamWiring.LinkCheckDue(id, _checkedVideo, _checkedVerdict.Value, _relayPublisher.DeadVideos.Contains(id), now - _checkedUtc)", watch);
    }
}
