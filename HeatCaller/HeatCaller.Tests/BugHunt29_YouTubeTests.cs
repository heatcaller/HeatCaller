using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using static HeatCaller.Tests.StreamSetupYouTubeCallsTests;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 29 (1 Dec 2026), YouTube and the Stream page's flows, against
/// the pretend Google and the fake clock. Every id, secret and token here is
/// made up; nothing reaches YouTube.
/// Y1 "Who can watch", made for kids and latency reached YouTube only when a broadcast was made;
/// Y2 Schedule pressed again said a new start while YouTube kept the old one;
/// Y3 Schedule after midnight timed the broadcast for the next race night;
/// Y4 a video YouTube ended by itself never got its chapters;
/// Y5 a refresh racing a Switch channel kept the old channel's token;
/// Y6 after a Failed night, a wrong-account sign-in was taken while OBS still sent;
/// Y7 OBS on a second PC was shown the key again on every HeatCaller run;
/// Y8 Stop didn't end Test the stream, whose "didn't pass" replaced Stop's words.
/// </summary>
public sealed class BugHunt29_YouTubeTests : IDisposable
{
    private const string Title = "Club race night, Thu 12 Nov";
    private const string Tonight = "2026-11-12";
    private const string Video = "abcDEF12345";
    private const string Club = "Thunder Valley RC";

    private readonly FakeClock _clock = new();
    private readonly FakeGoogle _google;
    private readonly GoogleHttp _http;
    private readonly MemoryNightStore _store = new();
    private readonly TempAppData _data = new();

    public BugHunt29_YouTubeTests()
    {
        _google = new FakeGoogle(_clock);
        _http = _clock.Http(_google);
    }

    public void Dispose() => _data.Dispose();

    private static YouTubeNightPlan Plan(string privacy = "unlisted", bool kids = false, string latency = "ultraLow") => new()
    {
        Title = Title,
        NightId = Tonight,
        StreamId = "stream-1",
        Privacy = privacy,
        MadeForKids = kids,
        Latency = latency,
        Laptop = "TRACK-LAPTOP",
    };

    private YouTubeNight Night(YouTubeNightPlan? plan = null) => new(new YouTubeLive(_http, new FakeAccess()), _store, plan ?? Plan());

    private static bool IsGet(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("&id=");

    private static bool IsListMine(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("mine=true");

    private static bool IsUpdate(FakeGoogle.Sent s) => s.Method == HttpMethod.Put && s.Path.EndsWith("/liveBroadcasts");

    private static bool IsBind(FakeGoogle.Sent s) => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts/bind");

    private static bool IsInsert(FakeGoogle.Sent s) => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts");

    private int Updates => _google.Calls.Count(IsUpdate);

    /// <summary>A broadcast as liveBroadcasts gives it, with the fields bug hunt 29 reads.</summary>
    private static string Broadcast(
        string id = "b1", string status = "ready", string privacy = "unlisted", bool? kids = null, string? latency = null,
        string start = "2026-11-13T00:00:00Z", string bound = "stream-1", string? description = null)
    {
        var snippet = new JsonObject { ["title"] = Title, ["scheduledStartTime"] = start };

        if (description is not null)
        {
            snippet["description"] = description;
        }

        var state = new JsonObject { ["lifeCycleStatus"] = status, ["privacyStatus"] = privacy };

        if (kids is { } k)
        {
            state["selfDeclaredMadeForKids"] = k;
        }

        var details = new JsonObject { ["boundStreamId"] = bound };

        if (latency is not null)
        {
            details["latencyPreference"] = latency;
        }

        return new JsonObject { ["id"] = id, ["snippet"] = snippet, ["status"] = state, ["contentDetails"] = details }.ToJsonString();
    }

    private void SavedTonight(string id = "b1", bool goLivePressed = false) =>
        _store.Record = new YouTubeNightRecord { NightId = Tonight, BroadcastId = id, Title = Title, StreamId = "stream-1", GoLivePressed = goLivePressed };

    private void UpdatesAnswer() =>
        _google.On(IsUpdate, s =>
        {
            // Answers with what was sent, as Google does: snippet and status only.
            var sent = JsonNode.Parse(s.Body)!.AsObject();
            var snippet = sent["snippet"]!.AsObject();
            return FakeGoogle.Json(new JsonObject
            {
                ["id"] = sent["id"]!.GetValue<string>(),
                ["snippet"] = snippet.DeepClone(),
                ["status"] = new JsonObject { ["lifeCycleStatus"] = "ready", ["privacyStatus"] = sent["status"]!["privacyStatus"]!.GetValue<string>() },
            }.ToJsonString());
        });

    // ================================================================ Y1

    [Fact]
    public void Y1_Only_what_youtube_said_is_compared_with_the_plan()
    {
        var plan = Plan();
        var b = new YouTubeBroadcast("b1", Title, "ready", "public", null, null, null, "stream-1");

        Assert.Equal(new YouTubeNight.PlanMatch(true, false, false, false), YouTubeNight.MatchAgainstPlan(b, plan, null));

        // Nothing said about the privacy, kids or latency: nothing sent on a guess.
        var silent = b with { PrivacyStatus = string.Empty };
        Assert.False(YouTubeNight.MatchAgainstPlan(silent, plan, null).SendUpdate);
        Assert.False(YouTubeNight.MatchAgainstPlan(silent, plan, null).KidsDiffer);
        Assert.False(YouTubeNight.MatchAgainstPlan(silent, plan, null).LatencyDiffers);

        var kids = b with { PrivacyStatus = "unlisted", MadeForKids = true, Latency = "low" };
        Assert.Equal(new YouTubeNight.PlanMatch(false, false, true, true), YouTubeNight.MatchAgainstPlan(kids, plan, null));
        Assert.False(YouTubeNight.MatchAgainstPlan(kids, Plan(kids: true, latency: "low"), null).KidsDiffer);

        // Over: left alone.
        Assert.Equal(new YouTubeNight.PlanMatch(false, false, false, false), YouTubeNight.MatchAgainstPlan(b with { LifeCycleStatus = "complete" }, plan, null));
    }

    [Fact]
    public async Task Y1_Go_live_on_a_broadcast_scheduled_public_makes_it_unlisted_and_says_so()
    {
        // Scheduled this afternoon as Public; the club picked Unlisted since (juniors race).
        SavedTonight();
        _google.On(IsGet, _ => FakeGoogle.Json(Items(Broadcast(privacy: "public", description: "Club notes"))));
        UpdatesAnswer();

        var night = Night();
        Assert.True(await night.GoLiveAsync(CancellationToken.None));

        // Before: no update at all, and it went live Public with nothing said.
        var update = Assert.Single(_google.Calls, IsUpdate);
        Assert.Contains("part=id,snippet,status", update.Url);
        var body = JsonNode.Parse(update.Body)!;
        Assert.Equal("unlisted", body["status"]!["privacyStatus"]!.GetValue<string>());
        Assert.Equal(Title, body["snippet"]!["title"]!.GetValue<string>());
        Assert.Equal("Club notes", body["snippet"]!["description"]!.GetValue<string>());
        Assert.NotNull(body["snippet"]!["scheduledStartTime"]);

        Assert.Equal("unlisted", night.Broadcast!.PrivacyStatus);
        Assert.Equal("stream-1", night.Broadcast.BoundStreamId);
        Assert.Equal(0, _google.Calls.Count(IsBind));
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        Assert.Contains("was Public, so HeatCaller made it Unlisted", night.PlanNote);
    }

    [Fact]
    public async Task Y1_A_broadcast_found_by_tonights_title_is_checked_too()
    {
        _google.On(IsListMine, _ => FakeGoogle.Json(Items(Broadcast(privacy: "public"))));
        UpdatesAnswer();

        var night = Night();
        Assert.True(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal(1, Updates);
        Assert.Equal(0, _google.Calls.Count(IsInsert));
        Assert.Equal("unlisted", night.Broadcast!.PrivacyStatus);
    }

    [Fact]
    public async Task Y1_An_update_youtube_refuses_is_said_plainly_and_go_live_still_goes()
    {
        SavedTonight();
        _google.On(IsGet, _ => FakeGoogle.Json(Items(Broadcast(privacy: "public"))));
        _google.On(IsUpdate, _ => FakeGoogle.Json(FakeGoogle.Error(403, "forbidden"), HttpStatusCode.Forbidden));

        var night = Night();
        Assert.True(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal("public", night.Broadcast!.PrivacyStatus);
        Assert.Contains("is Public, not Unlisted", night.PlanNote);
        Assert.Contains("YouTube Studio", night.PlanNote);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
    }

    [Fact]
    public async Task Y1_Made_for_kids_and_latency_youtube_wont_change_are_said_not_sent()
    {
        SavedTonight();
        _google.On(IsGet, _ => FakeGoogle.Json(Items(Broadcast(kids: true, latency: "low"))), once: true);

        var night = Night();
        Assert.True(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal(0, Updates);
        Assert.Contains("is marked made for kids", night.PlanNote);
        Assert.Contains("made with Low latency, not Ultra-low", night.PlanNote);

        // All as the plan says: nothing to say, nothing sent.
        _store.Record = null;
        SavedTonight();
        _google.On(IsGet, _ => FakeGoogle.Json(Items(Broadcast(kids: false, latency: "ultraLow"))));
        var matching = Night();
        Assert.True(await matching.GoLiveAsync(CancellationToken.None));
        Assert.Equal(0, Updates);
        Assert.Null(matching.PlanNote);
    }

    [Fact]
    public async Task Y1_A_broadcast_brought_back_waiting_for_live_is_checked_at_the_next_go_live()
    {
        // Go live pressed as Public, HeatCaller restarted, Who can watch changed to Unlisted.
        SavedTonight(goLivePressed: true);
        _google.On(IsGet, _ => FakeGoogle.Json(Items(Broadcast(privacy: "public", kids: false))));
        UpdatesAnswer();

        var night = Night();
        Assert.Equal(YouTubeResume.Attached, await night.TryResumeAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        Assert.Equal(0, Updates);

        // Before: "already on its way", and it went live Public.
        Assert.True(await night.GoLiveAsync(CancellationToken.None));
        var update = Assert.Single(_google.Calls, IsUpdate);
        Assert.Equal("unlisted", night.Broadcast!.PrivacyStatus);
        Assert.Contains("made it Unlisted", night.PlanNote);

        // Made for kids, when known, goes back as it was: an update never clears it.
        Assert.False(JsonNode.Parse(update.Body)!["status"]!["selfDeclaredMadeForKids"]!.GetValue<bool>());

        // Pressed again, all matches now: nothing more is sent.
        Assert.True(await night.GoLiveAsync(CancellationToken.None));
        Assert.Equal(1, Updates);
    }

    [Fact]
    public void Y8_The_test_can_be_stopped_from_before_obs_is_asked_to_start()
    {
        var test = Between(Source("StreamNightFlow.cs"), "public async Task TestTheStreamAsync(", "internal static class StreamNightRules");
        Assert.True(test.IndexOf("_testStop = stop;", StringComparison.Ordinal) < test.IndexOf("ObsSetup.StartStreamAsync(obs, token)", StringComparison.Ordinal));
    }

    [Fact]
    public void Y1_Latency_on_a_live_broadcast_is_said_as_for_the_next_one()
    {
        Assert.Contains("while it's live", YouTubeWords.LatencyDiffers("low", "ultraLow", onAir: true));
        Assert.Contains("delete the Upcoming broadcast", YouTubeWords.LatencyDiffers("low", "ultraLow", onAir: false));
        Assert.Equal("Unlisted", YouTubeWords.PrivacyName("garbage"));
    }

    [Fact]
    public void Y1_The_flow_says_the_note_on_the_youtube_card_and_the_going_live_card()
    {
        var flow = Source("StreamNightFlow.cs");
        var goLive = Between(flow, "public async Task GoLiveAsync(CancellationToken token)", "internal const string ServerDidNotStart");
        Assert.Contains("var note = night.PlanNote;", goLive);
        Assert.Contains("_screen.SayYouTube(note);", goLive);
        Assert.Contains("Then(note ?? string.Empty,", goLive);
    }

    // ================================================================ Y2

    [Fact]
    public async Task Y2_Schedule_pressed_again_moves_the_broadcast_to_the_new_start()
    {
        SavedTonight();
        _google.On(IsGet, _ => FakeGoogle.Json(Items(Broadcast(start: "2026-11-28T02:00:00Z"))));
        UpdatesAnswer();

        var night = Night();
        var newStart = new DateTime(2026, 11, 28, 3, 30, 0, DateTimeKind.Utc);
        Assert.True(await night.ScheduleAsync(newStart, CancellationToken.None));

        // Before: nothing sent, and the card said 3:30 while YouTube kept 2:00.
        var update = Assert.Single(_google.Calls, IsUpdate);
        Assert.Equal("2026-11-28T03:30:00.000Z", JsonNode.Parse(update.Body)!["snippet"]!["scheduledStartTime"]!.GetValue<string>());
        Assert.Equal(newStart, night.Broadcast!.ScheduledStartUtc);
        Assert.Equal(YouTubeNightState.Scheduled, night.State);
    }

    [Fact]
    public async Task Y2_The_same_start_or_go_live_sends_no_update()
    {
        SavedTonight();
        _google.On(IsGet, _ => FakeGoogle.Json(Items(Broadcast(start: "2026-11-28T02:00:00Z"))));

        Assert.True(await Night().ScheduleAsync(new DateTime(2026, 11, 28, 2, 0, 20, DateTimeKind.Utc), CancellationToken.None));
        Assert.True(await Night().GoLiveAsync(CancellationToken.None));

        Assert.Equal(0, Updates);
    }

    [Fact]
    public async Task Y2_A_start_youtube_wouldnt_move_is_said_as_the_broadcasts_own()
    {
        SavedTonight();
        _google.On(IsGet, _ => FakeGoogle.Json(Items(Broadcast(start: "2026-11-28T02:00:00Z"))));
        _google.On(IsUpdate, _ => FakeGoogle.Json(FakeGoogle.Error(400, "invalidScheduledStartTime"), HttpStatusCode.BadRequest));

        var night = Night();
        var asked = new DateTime(2026, 11, 28, 3, 30, 0, DateTimeKind.Utc);
        Assert.True(await night.ScheduleAsync(asked, CancellationToken.None));

        var had = new DateTime(2026, 11, 28, 2, 0, 0, DateTimeKind.Utc);
        Assert.Equal(had, night.Broadcast!.ScheduledStartUtc);
        var said = MainForm.ScheduledWords(true, night.Broadcast.ScheduledStartUtc, asked, night.PlanNote, night.Words);
        Assert.Contains(AppTime.TimeOfDay(had.ToLocalTime()), said);
    }

    [Fact]
    public void Y2_The_card_says_the_broadcasts_time_and_then_the_note()
    {
        var had = new DateTime(2026, 11, 28, 2, 0, 0, DateTimeKind.Utc);
        var asked = had.AddHours(1);

        Assert.Contains(AppTime.TimeOfDay(had.ToLocalTime()), MainForm.ScheduledWords(true, had, asked, null, null));
        Assert.Contains(AppTime.TimeOfDay(asked.ToLocalTime()), MainForm.ScheduledWords(true, null, asked, null, null));
        Assert.EndsWith(" Note.", MainForm.ScheduledWords(true, had, asked, "Note.", null));
        Assert.Equal("Refused.", MainForm.ScheduledWords(false, had, asked, null, "Refused."));
    }

    [Fact]
    public void Y2_An_update_always_sends_a_start_ahead_of_now()
    {
        var now = new DateTime(2026, 11, 28, 1, 0, 0, DateTimeKind.Utc);
        var b = new YouTubeBroadcast("b1", Title, "ready", "unlisted", now.AddHours(2), null, null, "stream-1");

        Assert.Equal(now.AddHours(3), YouTubeNight.UpdateStartFor(b, now.AddHours(3), now));
        Assert.Equal(now.AddHours(2), YouTubeNight.UpdateStartFor(b, null, now));
        Assert.Equal(now.AddMinutes(2), YouTubeNight.UpdateStartFor(b with { ScheduledStartUtc = now.AddHours(-1) }, null, now));
    }

    // ================================================================ Y3

    [Theory]
    // At 1am the race night is still Saturday's: its 7pm, not Sunday's.
    [InlineData(2026, 11, 29, 1, 0, 19, 2026, 11, 28, 19)]
    [InlineData(2026, 11, 28, 15, 0, 19, 2026, 11, 28, 19)]
    // A first race set before 6am is on the night's second calendar day.
    [InlineData(2026, 11, 28, 20, 0, 2, 2026, 11, 29, 2)]
    [InlineData(2026, 11, 29, 6, 30, 19, 2026, 11, 29, 19)]
    public void Y3_The_first_race_is_on_the_race_night_the_title_names(int y, int mo, int d, int h, int mi, int raceHour, int ey, int emo, int ed, int eh)
    {
        var now = new DateTime(y, mo, d, h, mi, 0, DateTimeKind.Local);
        var first = YouTubeNightPlan.FirstRaceLocalFor(now, TimeSpan.FromHours(raceHour));

        Assert.Equal(new DateTime(ey, emo, ed, eh, 0, 0, DateTimeKind.Local), first);
        Assert.Equal(YouTubeNightPlan.NightIdFor(now), YouTubeNightPlan.NightIdFor(first!.Value));
        Assert.Null(YouTubeNightPlan.FirstRaceLocalFor(now, null));
    }

    [Fact]
    public void Y3_Schedule_uses_the_race_night_not_todays_date()
    {
        var schedule = Between(Source("MainForm.StreamSetup.cs"), "private async Task ScheduleTonightAsync(", "internal static string ScheduledWords(");
        Assert.DoesNotContain("DateTime.Today + at", schedule);
        Assert.Contains("YouTubeNightPlan.FirstRaceLocalFor(DateTime.Now, _raceEvents.Active?.FirstRaceLocalTime)", schedule);
    }

    // ================================================================ Y5

    private const string RefreshA = "fake-refresh-A";
    private const string RefreshB = "fake-refresh-B";

    private readonly YouTubeClientConfig _client = new("fake-id.apps.googleusercontent.com", "FAKE-CLIENT-SECRET",
        YouTubeClientConfig.DefaultAuthUri, YouTubeClientConfig.DefaultTokenUri, YouTubeClientSource.File);

    private static string Tokens(string access, string? refresh = null) =>
        "{\"access_token\":\"" + access + "\",\"expires_in\":3599,\"token_type\":\"Bearer\""
        + (refresh is null ? string.Empty : ",\"refresh_token\":\"" + refresh + "\"") + "}";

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

    private async Task<YouTubeAuth> SignedInAsync(string path, string refresh, string channelId, string title)
    {
        _google.On(HttpMethod.Post, "/token", Tokens("fake-access-first", refresh), once: true);
        _google.On(HttpMethod.Get, "/channels", Channel(channelId, title), once: true);
        var auth = new YouTubeAuth(_client, _http, path, Browser);
        await auth.SignInAsync(chooseAccount: false, CancellationToken.None);
        return auth;
    }

    private static bool IsRefreshWith(FakeGoogle.Sent s, string refresh) =>
        s.Method == HttpMethod.Post && s.Path.EndsWith("/token") && s.Body.Contains("refresh_token=" + refresh);

    [Fact]
    public async Task Y5_A_refresh_that_comes_back_after_a_switch_channel_keeps_the_new_channels_token()
    {
        var pathA = Path.Combine(_data.Folder, YouTubeAuth.TokenFileName);
        var pathB = Path.Combine(_data.Folder, "switched-" + YouTubeAuth.TokenFileName);
        Directory.CreateDirectory(_data.Folder);
        await SignedInAsync(pathB, RefreshB, "UC-B", "Club B");
        var auth = await SignedInAsync(pathA, RefreshA, "UC-A", "Club A");

        // Channel A's refresh is out when the Switch channel to B is saved.
        _google.On(s => IsRefreshWith(s, RefreshA), _ =>
        {
            File.Copy(pathB, pathA, overwrite: true);
            return FakeGoogle.Json(Tokens("fake-access-A-late", "fake-refresh-A-rotated"));
        }, once: true);
        _google.On(s => IsRefreshWith(s, RefreshB), _ => FakeGoogle.Json(Tokens("fake-access-B")));

        auth.ForgetAccessToken();
        var token = await auth.GetAccessTokenAsync(CancellationToken.None);

        // Before: A's token came back and was kept, and A's rotated token was saved over B.
        Assert.Equal("fake-access-B", token);
        Assert.Equal("UC-B", auth.SignedIn!.ChannelId);
        Assert.Equal("fake-access-B", await auth.GetAccessTokenAsync(CancellationToken.None));
        Assert.Single(_google.Calls, s => IsRefreshWith(s, RefreshB));
    }

    [Fact]
    public void Y5_Only_the_saved_sign_ins_own_refresh_is_kept()
    {
        Assert.True(YouTubeAuth.StillTheSavedSignIn("r1", "r1"));
        Assert.False(YouTubeAuth.StillTheSavedSignIn("r2", "r1"));
        Assert.False(YouTubeAuth.StillTheSavedSignIn(null, "r1"));
        Assert.False(string.IsNullOrWhiteSpace(YouTubeWords.For("signInChanged")));
        Assert.NotEqual(YouTubeWords.SomethingElse, YouTubeWords.For("signInChanged"));
    }

    // ================================================================ Y6

    [Fact]
    public void Y6_A_failed_night_still_going_out_refuses_another_channel_and_takes_the_same_one()
    {
        Assert.True(MainForm.FailedNightStillGoingOutFor(YouTubeNightState.Failed, nightIsOpenPieces: true, obsStreaming: true));
        Assert.False(MainForm.FailedNightStillGoingOutFor(YouTubeNightState.Failed, true, obsStreaming: false));
        Assert.False(MainForm.FailedNightStillGoingOutFor(YouTubeNightState.Failed, nightIsOpenPieces: false, true));
        Assert.False(MainForm.FailedNightStillGoingOutFor(YouTubeNightState.Ended, true, true));

        // Before: not going out (Failed isn't "busy"), so any channel was taken.
        var before = MainForm.ChannelBeforeFor(null, "UC-lost", youTubeBusy: false) ?? MainForm.ChannelBeforeFor(null, "UC-lost", true);
        Assert.Equal(MainForm.SignInFinish.Refuse, MainForm.SignInFinishFor(false, before, "UC-other", failedNightGoingOut: true));

        // The same channel: taken the usual way, so a fresh night goes back onto the broadcast.
        Assert.Equal(MainForm.SignInFinish.TakeIt, MainForm.SignInFinishFor(false, before, "UC-lost", failedNightGoingOut: true));

        // Nothing failed and going out: as before.
        Assert.Equal(MainForm.SignInFinish.TakeIt, MainForm.SignInFinishFor(false, before, "UC-other", failedNightGoingOut: false));
        Assert.Equal(MainForm.SignInFinish.TakeIt, MainForm.SignInFinishFor(false, null, "UC-other", failedNightGoingOut: true));
        Assert.Equal(MainForm.SignInFinish.KeepTonightsNight, MainForm.SignInFinishFor(true, "UC-lost", "UC-lost", failedNightGoingOut: true));

        // The refusal names the channel to sign in with.
        Assert.Contains("Sign in again with Club A", MainForm.SignInRefusedWords("signInWhileStreaming", signInWasLost: true, "Club A"));
    }

    [Fact]
    public void Y6_The_sign_in_matches_the_lost_channel_while_a_failed_night_still_goes_out()
    {
        var setup = Source("MainForm.StreamSetup.cs");
        var signIn = Between(setup, "private async Task SignInToYouTubeAsync(", "private async Task SignOutOfYouTubeAsync(");
        Assert.Contains("channelBefore ??= ChannelBeforeFor(null, _ytLostChannelId, FailedNightStillGoingOut());", signIn);
        Assert.True(signIn.IndexOf("channelBefore ??=", StringComparison.Ordinal) < signIn.IndexOf("var signInWasLost", StringComparison.Ordinal));

        var finish = Between(setup, "private SignInFinish SignInFinishNow(", "private void OpenSignInAgain()");
        Assert.Contains("SignInFinishFor(StreamGoingOut(), channelBefore, channelNow, FailedNightStillGoingOut())", finish);
    }

    // ================================================================ Flow rigs (Y4, Y7, Y8)

    private sealed class Screen : IStreamNightScreen
    {
        public List<string> Live { get; } = new();
        public List<string> YouTube { get; } = new();
        public List<(string Block, bool Copy)> Chapters { get; } = new();
        public (string Server, string Key)? KeyShown { get; private set; }
        public int KeysShown { get; private set; }

        public void SayLive(string words) { lock (Live) { Live.Add(words); } }
        public void SayObs(string words) { }
        public void SayYouTube(string words) { lock (YouTube) { YouTube.Add(words); } }
        public bool Confirm(string question, string title) => true;
        public (string Server, string Key)? AskForClubStreamKey() => null;
        public void ShowStreamKey(string server, string key) { KeyShown = (server, key); KeysShown++; }
        public void HideStreamKey() => KeyShown = null;
        public void ShowBeRightBack(bool on) { }
        public void SetChapters(string block, bool showCopyButton) => Chapters.Add((block, showCopyButton));
        public void ShowTesting(bool on) { }
        public bool YouTubeStudioShowsPicture => false;
        public void ShowTestLines(string lines, string? phoneLink) { }
        public void LookAtObsSoon() { }
        public void VideoFieldsChanged() { }
        public void CheckTheLinkSoon() { }
        public void AskTheRelaySoon() { }
    }

    private sealed class Rig
    {
        private readonly List<Action> _posted = new();

        public Rig(AppSettings? settings = null, bool queuePosts = false, StreamTonight? tonight = null)
        {
            Settings = settings ?? new AppSettings { VideoEnabled = true, YouTubeReusableStreamId = "stream-1" };
            Google = new FakeGoogle(Clock);
            Api = new YouTubeLive(Clock.Http(Google), new FakeAccess());
            Tonight = tonight ?? new StreamTonight();
            Flow = new StreamNightFlow(new StreamNightParts
            {
                Settings = Settings,
                Obs = () => null,
                Tonight = () => Tonight,
                YouTube = () => Api,
                SignedIn = () => true,
                Plan = () => YouTubeNightPlan.For(Settings, Club, When),
                NightStore = () => Store,
                LaptopAddress = _ => "http://192.168.1.20:8080/",
                ObsOnThisPc = () => false,
                UtcNow = () => Clock.Utc,
                Delay = (_, _) => Task.CompletedTask,
                Races = () => Races,
                Post = queuePosts ? _posted.Add : action => action(),
            }, Screen);

            Google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson));
        }

        public AppSettings Settings { get; }
        public FakeClock Clock { get; } = new();
        public FakeGoogle Google { get; }
        public YouTubeLive Api { get; }
        public MemoryNightStore Store { get; } = new();
        public Screen Screen { get; } = new();
        public StreamTonight Tonight { get; }
        public StreamNightFlow Flow { get; }
        public List<StreamNightFlow.SavedRace> Races { get; } = new();
        public DateTime When { get; set; } = new(2026, 11, 28, 19, 0, 0, DateTimeKind.Local);
        public string Title => YouTubeNightPlan.For(Settings, Club, When).Title;

        public void RunPosted()
        {
            var now = _posted.ToList();
            _posted.Clear();
            now.ForEach(a => a());
        }
    }

    private static bool IsVideosGet(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/videos");

    private static bool IsVideosUpdate(FakeGoogle.Sent s) => s.Method == HttpMethod.Put && s.Path.EndsWith("/videos");

    /// <summary>Tonight's night live on <see cref="Video"/> since the clock's start, with its piece.</summary>
    private static async Task<YouTubeNight> LiveAsync(Rig rig)
    {
        rig.Store.Record = new YouTubeNightRecord
        {
            NightId = YouTubeNightPlan.NightIdFor(rig.When), BroadcastId = Video, Title = rig.Title, StreamId = "stream-1", GoLivePressed = true,
        };
        var since = GoogleHttp.IsoUtc(rig.Clock.Utc);
        rig.Google.On(s => IsGet(s), _ => FakeGoogle.Json(Items(BroadcastJson(Video, "live", rig.Title, "stream-1", actualStart: since))));
        rig.Clock.Advance(TimeSpan.FromSeconds(5));

        var night = rig.Flow.NightFor()!;
        Assert.Equal(YouTubeResume.Attached, await night.TryResumeAsync(CancellationToken.None));
        rig.RunPosted();
        Assert.Equal(YouTubeNightState.Live, night.State);
        Assert.Equal(Video, rig.Tonight.Pieces.Last().VideoId);
        return night;
    }

    private static void DescriptionsAnswer(Rig rig)
    {
        rig.Google.On(IsVideosGet, _ => FakeGoogle.Json("{\"items\":[{\"id\":\"" + Video + "\",\"snippet\":{\"title\":\"T\",\"categoryId\":\"17\",\"description\":\"\"}}]}"));
        rig.Google.On(IsVideosUpdate, _ => FakeGoogle.Json("{}"));
    }

    // Three races: YouTube wants three chapters at least.
    private static void AddRaces(Rig rig)
    {
        rig.Races.Add(new StreamNightFlow.SavedRace("r1", "Heat 1", rig.Clock.Utc.AddMinutes(5)));
        rig.Races.Add(new StreamNightFlow.SavedRace("r2", "Heat 2", rig.Clock.Utc.AddMinutes(12)));
        rig.Races.Add(new StreamNightFlow.SavedRace("r3", "Heat 3", rig.Clock.Utc.AddMinutes(20)));
    }

    // ================================================================ Y4

    [Fact]
    public async Task Y4_A_video_youtube_ends_by_itself_gets_its_chapters_once_its_piece_has_ended()
    {
        var rig = new Rig(queuePosts: true);
        await LiveAsync(rig);
        DescriptionsAnswer(rig);
        AddRaces(rig);
        rig.Clock.Advance(TimeSpan.FromMinutes(30));

        // What the Stream page does when YouTube ends it while OBS keeps sending.
        rig.Flow.NoteYouTubeEnded(Video);
        rig.Tonight.Stopped(rig.Clock.Utc);
        rig.Tonight.Started(rig.Clock.Utc);
        rig.RunPosted();
        await TestLinks.Within(TimeSpan.FromSeconds(10), () => rig.Google.Calls.Any(IsVideosUpdate));

        // Before: nothing until a Stop, which then wrote only the new, empty piece's.
        var update = Assert.Single(rig.Google.Calls, IsVideosUpdate);
        Assert.Contains("Heat 1", update.Body);

        // Owed once: Go live or Stop after it don't write it again.
        Assert.Null(await rig.Flow.WriteOwedChaptersAsync(CancellationToken.None));
        Assert.Single(rig.Google.Calls, IsVideosUpdate);
    }

    [Fact]
    public async Task Y4_Chapters_still_owed_are_written_before_go_live_lets_the_video_go()
    {
        // Here the post runs at once, before the piece has ended: still owed.
        var rig = new Rig();
        await LiveAsync(rig);
        DescriptionsAnswer(rig);
        AddRaces(rig);
        rig.Clock.Advance(TimeSpan.FromMinutes(30));

        rig.Flow.NoteYouTubeEnded(Video);
        Assert.DoesNotContain(rig.Google.Calls, IsVideosUpdate);
        rig.Tonight.Stopped(rig.Clock.Utc);

        Assert.Equal(Video, await rig.Flow.WriteOwedChaptersAsync(CancellationToken.None));
        Assert.Contains("Heat 1", Assert.Single(rig.Google.Calls, IsVideosUpdate).Body);

        var flow = Source("StreamNightFlow.cs");
        var goLive = Between(flow, "public async Task GoLiveAsync(CancellationToken token)", "internal const string ServerDidNotStart");
        Assert.True(goLive.IndexOf("await WriteOwedChaptersAsync(token);", StringComparison.Ordinal) < goLive.IndexOf("night.GoLiveAsync(token, press)", StringComparison.Ordinal));
        Assert.Contains("await WriteOwedChaptersAsync(token);", Between(flow, "public async Task<bool> StopStreamAsync(", "internal sealed record ChapterVideo("));
    }

    // ================================================================ Y7

    [Fact]
    public void Y7_A_key_shown_before_for_this_stream_counts_and_a_new_streams_does_not()
    {
        Assert.True(StreamNightRules.KeyShownBefore(string.Empty, "stream-1", "stream-1"));
        Assert.True(StreamNightRules.KeyShownBefore("stream-1", string.Empty, "stream-1"));
        Assert.False(StreamNightRules.KeyShownBefore("stream-1", "stream-1", "stream-2"));
        Assert.False(StreamNightRules.KeyShownBefore(string.Empty, string.Empty, string.Empty));
    }

    [Fact]
    public async Task Y7_Obs_on_a_second_pc_is_not_shown_the_key_again_on_the_next_heatcaller_run()
    {
        var settings = new AppSettings { VideoEnabled = true, YouTubeReusableStreamId = "stream-1" };
        var first = new Rig(settings);
        first.Google.On(IsListMine, _ => FakeGoogle.Json(Items()));
        first.Google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson(Video, "created", first.Title));
        first.Google.On(HttpMethod.Post, "/liveBroadcasts/bind", BroadcastJson(Video, "ready", first.Title, "stream-1"));

        await first.Flow.GoLiveAsync(CancellationToken.None);
        Assert.Equal(1, first.Screen.KeysShown);
        Assert.Null(first.Flow.Night?.Broadcast);

        // Shown but not yet carried on past: a run closed now asks again.
        Assert.Equal(string.Empty, settings.YouTubeKeyShownForStreamId);

        await first.Flow.GoLiveAsync(CancellationToken.None);
        Assert.Equal(YouTubeNightState.WaitingForLive, first.Flow.Night!.State);
        Assert.Equal("stream-1", settings.YouTubeKeyShownForStreamId);

        // HeatCaller closed and opened again (the same settings): straight on.
        var next = new Rig(settings);
        next.Google.On(IsListMine, _ => FakeGoogle.Json(Items(BroadcastJson(Video, "ready", next.Title, "stream-1"))));

        // Before: the key again, and "press Go live again".
        await next.Flow.GoLiveAsync(CancellationToken.None);
        Assert.Equal(0, next.Screen.KeysShown);
        Assert.Equal(YouTubeNightState.WaitingForLive, next.Flow.Night!.State);
    }

    // ================================================================ Y8

    [Fact]
    public async Task Y8_Stop_ends_test_the_stream_and_keeps_stops_own_words()
    {
        var settings = new AppSettings { VideoEnabled = true, RelayEnabled = false };
        var screen = new Screen();
        var clock = new FakeClock();
        var flow = new StreamNightFlow(new StreamNightParts
        {
            Settings = settings,
            Obs = () => null,
            Tonight = () => new StreamTonight(),
            Plan = () => YouTubeNightPlan.For(settings, Club, DateTime.Now),
            UtcNow = () => clock.Utc,

            // The fake clock never reaches the test's two minutes.
            Delay = (wait, token) => Task.Delay(TimeSpan.FromMilliseconds(5), token),
        }, screen);

        var test = flow.TestTheStreamAsync(CancellationToken.None);
        Assert.True(await TestLinks.Within(TimeSpan.FromSeconds(10), () => flow.Testing));

        Assert.True(await flow.StopStreamAsync(CancellationToken.None));

        // Before: the test ran on to its two minutes, then "The test didn't pass" replaced Stop's words.
        Assert.Same(test, await Task.WhenAny(test, Task.Delay(TimeSpan.FromSeconds(10))));
        await test;
        Assert.False(flow.Testing);
        Assert.DoesNotContain(screen.Live, w => w.Contains("didn't pass", StringComparison.Ordinal));
        Assert.DoesNotContain("test", flow.LiveWords, StringComparison.OrdinalIgnoreCase);

        // Nothing left to end: a Stop with no test running carries on as before.
        await flow.EndTheTestAsync();
    }

    // ================================================================ helpers

    private static string RepoRoot
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);

            while (folder is not null)
            {
                if (File.Exists(Path.Combine(folder.FullName, "check.cmd")))
                {
                    return folder.FullName;
                }

                folder = folder.Parent;
            }

            throw new DirectoryNotFoundException("Couldn't find the repo root (the folder with check.cmd) above " + AppContext.BaseDirectory);
        }
    }

    private static string Source(string fileName) =>
        File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", fileName));

    private static string Between(string source, string from, string until)
    {
        var start = source.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"\"{from}\" is not in the file any more - this test needs its name updated.");

        var end = source.IndexOf(until, start + from.Length, StringComparison.Ordinal);
        Assert.True(end >= 0, $"\"{until}\" is not in the file any more - this test needs its name updated.");

        return source[start..end];
    }
}
