using System.Net;
using System.Net.Sockets;
using System.Text;
using static HeatCaller.Tests.StreamSetupYouTubeCallsTests;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 27 (30 Nov 2026), YouTube, against the pretend Google and the
/// fake clock. Every id, secret and token here is made up.
/// M5  a broadcast brought back as "waiting for live" was never bound to the club's stream;
/// M6  Google dropping the sign-in left the page saying signed in;
/// L15 a sign-in that finished while the stream was going out dropped tonight's night;
/// L16 Go live forgot yesterday's broadcast before a call that may fail;
/// L17 nothing kept the description within YouTube's 5,000.
/// </summary>
public sealed class BugHunt27_YouTubeTests : IDisposable
{
    private const string Title = "Club race night, Thu 12 Nov";
    private const string Tonight = "2026-11-12";
    private const string LastNight = "2026-11-11";

    private readonly FakeClock _clock = new();
    private readonly FakeGoogle _google;
    private readonly GoogleHttp _http;
    private readonly MemoryNightStore _store = new();
    private readonly TempAppData _data = new();

    public BugHunt27_YouTubeTests()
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

    private static bool IsGet(FakeGoogle.Sent s, string id) =>
        s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("&id=" + id);

    private static bool IsListMine(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("mine=true");

    private static bool IsBind(FakeGoogle.Sent s) => s.Method == HttpMethod.Post && s.Path.EndsWith("/liveBroadcasts/bind");

    private int Binds => _google.Calls.Count(IsBind);

    private static HttpResponseMessage NoAnswer() =>
        FakeGoogle.Json(FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable);

    private void Saved(string night, bool goLivePressed = true) =>
        _store.Record = new YouTubeNightRecord { NightId = night, BroadcastId = "b1", Title = Title, StreamId = "stream-1", GoLivePressed = goLivePressed };

    // ---------------------------------------------------------------- M5

    [Fact]
    public async Task M5_A_restart_binds_a_broadcast_go_live_was_pressed_for_but_never_bound()
    {
        Saved(Tonight);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(BroadcastJson("b1", "created", Title, bound: ""))));
        _google.On(IsBind, _ => FakeGoogle.Json(BroadcastJson("b1", "ready", Title, "stream-1")));

        var night = Night();
        Assert.Equal(YouTubeResume.Attached, await night.TryResumeAsync(CancellationToken.None));

        // Before: waiting for live with nothing bound, so YouTube never went live.
        Assert.Equal(1, Binds);
        Assert.Contains(_google.Calls, c => IsBind(c) && c.Url.Contains("id=b1") && c.Url.Contains("streamId=stream-1"));
        Assert.Equal("stream-1", night.Broadcast!.BoundStreamId);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
    }

    [Fact]
    public async Task M5_A_restart_whose_bind_gets_no_answer_keeps_the_record_and_tries_again()
    {
        Saved(Tonight);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(BroadcastJson("b1", "created", Title, bound: ""))));
        _google.On(IsBind, _ => NoAnswer());

        var night = Night();
        Assert.Equal(YouTubeResume.NoAnswer, await night.TryResumeAsync(CancellationToken.None));

        Assert.Equal(YouTubeNightState.Off, night.State);
        Assert.Null(night.Broadcast);
        Assert.Equal("b1", _store.Record!.BroadcastId);
    }

    [Fact]
    public async Task M5_A_restart_does_not_bind_one_already_bound_or_one_go_live_was_never_pressed_for()
    {
        Saved(Tonight);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, "stream-1"))), once: true);
        Assert.Equal(YouTubeResume.Attached, await Night().TryResumeAsync(CancellationToken.None));

        Saved(Tonight, goLivePressed: false);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(BroadcastJson("b1", "created", Title, bound: ""))));
        var scheduled = Night();
        Assert.Equal(YouTubeResume.Attached, await scheduled.TryResumeAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.Scheduled, scheduled.State);

        Assert.Equal(0, Binds);
    }

    [Fact]
    public async Task M5_Go_live_pressed_again_binds_a_waiting_broadcast_that_is_not_bound()
    {
        // The bind answered without binding (or the night came back unbound): waiting, unbound.
        _google.On(IsListMine, _ => FakeGoogle.Json(Items()));
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("b1", "created", Title), once: true);
        _google.On(IsBind, _ => FakeGoogle.Json(BroadcastJson("b1", "ready", Title, bound: "")), once: true);

        var night = Night();
        Assert.True(await night.GoLiveAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);
        Assert.Equal(string.Empty, night.Broadcast!.BoundStreamId);

        // Bug hunt 29 lookback: a press while waiting first asks whether the broadcast is still there.
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(BroadcastJson("b1", "ready", Title, bound: ""))));

        // Before: "already on its way", and nothing bound however often it was pressed.
        _google.On(IsBind, _ => FakeGoogle.Json(BroadcastJson("b1", "ready", Title, "stream-1")));
        Assert.True(await night.GoLiveAsync(CancellationToken.None));

        Assert.Equal(2, Binds);
        Assert.Equal("stream-1", night.Broadcast!.BoundStreamId);
        Assert.Equal(YouTubeNightState.WaitingForLive, night.State);

        // Bound now: a third press binds nothing more.
        Assert.True(await night.GoLiveAsync(CancellationToken.None));
        Assert.Equal(2, Binds);
    }

    [Theory]
    [InlineData("created", "", true, "stream-1", true)]
    [InlineData("ready", "other-stream", true, "stream-1", true)]
    [InlineData("ready", "stream-1", true, "stream-1", false)]
    [InlineData("ready", "", false, "stream-1", false)]
    [InlineData("ready", "", true, "", false)]
    [InlineData("live", "", true, "stream-1", false)]
    [InlineData("testing", "", true, "stream-1", false)]
    [InlineData("complete", "", true, "stream-1", false)]
    public void M5_Needs_binding_only_when_go_live_wants_it_and_youtube_would_take_it(
        string status, string bound, bool pressed, string plan, bool needs)
    {
        var broadcast = new YouTubeBroadcast("b1", Title, status, "unlisted", null, null, null, bound);
        Assert.Equal(needs, YouTubeNight.NeedsBinding(broadcast, pressed, plan));
    }

    // ---------------------------------------------------------------- L16

    private string LiveSince(TimeSpan ago) =>
        BroadcastJson("b1", "live", Title, "stream-1",
            actualStart: (_clock.Utc - ago).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public async Task L16_Go_live_that_gets_no_answer_still_knows_yesterdays_broadcast()
    {
        Saved(LastNight);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(LiveSince(TimeSpan.FromHours(21)))), once: true);

        var night = Night();
        Assert.False(await night.GoLiveAsync(CancellationToken.None));
        Assert.Equal("b1", night.Yesterdays!.Id);

        // Pressed again on venue Wi-Fi: YouTube doesn't answer.
        _google.On(s => IsGet(s, "b1"), _ => NoAnswer());
        Assert.False(await night.GoLiveAsync(CancellationToken.None));

        // Before: Yesterdays was null here, and Stop skipped YouTube.
        Assert.Equal("b1", night.Yesterdays!.Id);
    }

    [Fact]
    public async Task L16_Yesterdays_broadcast_ended_in_youtube_studio_is_let_go_once_youtube_says_so()
    {
        Saved(LastNight);
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(LiveSince(TimeSpan.FromHours(21)))), once: true);

        var night = Night();
        Assert.False(await night.GoLiveAsync(CancellationToken.None));
        Assert.NotNull(night.Yesterdays);

        // Ended by hand; then the look for tonight's gets no answer.
        _google.On(s => IsGet(s, "b1"), _ => FakeGoogle.Json(Items(BroadcastJson("b1", "complete", Title, "stream-1"))));
        _google.On(IsListMine, _ => NoAnswer());
        Assert.False(await night.GoLiveAsync(CancellationToken.None));

        Assert.Null(night.Yesterdays);
    }

    // ---------------------------------------------------------------- L17

    private static readonly DateTime Start = new(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc);

    private static string Meeting(int races, string? results) => YouTubeChapters.Block(
        Enumerable.Range(1, races).Select(n => new ChapterRace($"Race {n}: Stock Buggy A Main round {n}", Start.AddMinutes(2 + n * 3))),
        Start, TimeSpan.Zero, results);

    [Fact]
    public void L17_A_150_race_meeting_is_trimmed_to_fit_and_still_starts_at_0_00_in_order()
    {
        var block = Meeting(150, "https://x.test/r");
        var existing = "Thanks for watching!";
        Assert.True(Encoding.UTF8.GetByteCount(YouTubeChapters.MergeInto(existing, block)) > YouTubeChapters.DescriptionLimit);

        var fitted = YouTubeChapters.MergeWithin(existing, block);

        Assert.True(Encoding.UTF8.GetByteCount(fitted.Description) <= YouTubeChapters.DescriptionLimit);
        Assert.True(fitted.Trimmed);
        Assert.Equal(151, fitted.ChaptersAll);
        Assert.InRange(fitted.ChaptersKept, YouTubeChapters.FewestChapters, 150);
        Assert.StartsWith("Thanks for watching!\n\n0:00:00 Starting soon\n", fitted.Description);
        Assert.EndsWith("\n\nRace results: https://x.test/r", fitted.Description);

        // The first lines of the whole list, in the same order.
        var whole = block.Split('\n').Take(fitted.ChaptersKept).ToList();
        var kept = fitted.Description.Split('\n').Skip(2).Take(fitted.ChaptersKept).ToList();
        Assert.Equal(whole, kept);

        // Written again (a second Stop), it doesn't double.
        Assert.Equal(fitted.Description, YouTubeChapters.MergeWithin(fitted.Description, block).Description);
    }

    [Fact]
    public void L17_A_list_that_fits_is_written_whole()
    {
        var block = Meeting(10, "https://x.test/r");
        var fitted = YouTubeChapters.MergeWithin("Hello", block);

        Assert.False(fitted.Trimmed);
        Assert.Equal(YouTubeChapters.MergeInto("Hello", block), fitted.Description);
    }

    [Fact]
    public void L17_A_description_with_no_room_keeps_the_clubs_words_and_no_chapters()
    {
        var existing = new string('x', 4990);
        var fitted = YouTubeChapters.MergeWithin(existing, Meeting(20, "https://x.test/r"));

        Assert.Equal(0, fitted.ChaptersKept);
        Assert.Equal(existing, fitted.Description);
    }

    [Fact]
    public async Task L17_A_description_over_the_limit_is_not_sent_and_says_why()
    {
        _google.On(HttpMethod.Get, "/videos", """
            {"items":[{"id":"b1","snippet":{"title":"Club race night","categoryId":"17","description":"Hello"}}]}
            """);
        _google.On(HttpMethod.Put, "/videos", "{}");
        var live = new YouTubeLive(_http, new FakeAccess());

        var ex = await Assert.ThrowsAsync<YouTubeException>(() =>
            live.UpdateDescriptionAsync("b1", _ => new string('x', YouTubeChapters.DescriptionLimit + 1), CancellationToken.None));

        Assert.Equal(YouTubeWords.DescriptionFull, ex.Message);
        Assert.DoesNotContain("link by hand", ex.Message);
        Assert.DoesNotContain(_google.Calls, c => c.Method == HttpMethod.Put);
    }

    [Fact]
    public void L17_The_trimmed_words_are_plain()
    {
        Assert.Equal(
            "The video's description on YouTube only had room for the first 40 of tonight's 151 chapters, so those are in it.",
            YouTubeWords.ChaptersTrimmed(40, 151));
    }

    // ---------------------------------------------------------------- M6 and L15: signing in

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

    private async Task<YouTubeAuth> SignedInAsync(string channelId = "UC-A", string title = "Club A")
    {
        _google.On(HttpMethod.Post, "/token", Tokens("fake-access-1", FakeRefresh), once: true);
        _google.On(HttpMethod.Get, "/channels", Channel(channelId, title), once: true);
        var auth = new YouTubeAuth(_client, _http, TokenPath, Browser);
        await auth.SignInAsync(chooseAccount: false, CancellationToken.None);
        return auth;
    }

    [Fact]
    public async Task M6_Google_refusing_the_sign_in_says_so_once_and_signs_out()
    {
        var auth = await SignedInAsync();
        var lost = 0;
        auth.SignInLost += () => lost++;

        _google.On(HttpMethod.Post, "/token", "{\"error\":\"invalid_grant\"}", HttpStatusCode.BadRequest);
        auth.ForgetAccessToken();
        var ex = await Assert.ThrowsAsync<YouTubeException>(() => auth.GetAccessTokenAsync(CancellationToken.None));

        Assert.Equal(YouTubeFailure.SignInAgain, ex.Failure);
        Assert.Equal(1, lost);
        Assert.False(auth.IsSignedIn);

        // Asked again with nothing saved: no second "lost".
        await Assert.ThrowsAsync<YouTubeException>(() => auth.GetAccessTokenAsync(CancellationToken.None));
        Assert.Equal(1, lost);
    }

    [Fact]
    public async Task M6_No_answer_from_google_is_not_a_lost_sign_in()
    {
        var auth = await SignedInAsync();
        var lost = 0;
        auth.SignInLost += () => lost++;

        _google.On(HttpMethod.Post, "/token", FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable);
        auth.ForgetAccessToken();
        await Assert.ThrowsAsync<YouTubeException>(() => auth.GetAccessTokenAsync(CancellationToken.None));

        Assert.Equal(0, lost);
        Assert.True(auth.IsSignedIn);
    }

    private static StreamChain.Status YouTubeRow(bool lost, bool signedIn, string video = "") =>
        StreamChain.YouTube(new StreamChain.Input
        {
            NowUtc = Start,
            VideoOn = true,
            SignedInToYouTube = signedIn,
            YouTubeSignInLost = lost,
            TierTwoLight = StreamChain.Light.Red,
            TierTwoWords = YouTubeWords.SignInAgain,
            OpenPieceVideoId = video,
        });

    [Fact]
    public void M6_The_youtube_row_offers_sign_in_once_google_dropped_it()
    {
        var row = YouTubeRow(lost: true, signedIn: false);

        // Before: "Not live." with no button.
        Assert.Equal(StreamChain.Fix.SignInToYouTube, row.Fix);
        Assert.Equal(StreamChain.Light.Amber, row.Light);
        Assert.Equal(YouTubeWords.SignInLost, row.Words);

        // Not when it wasn't dropped, nor over a pasted link phones are playing.
        Assert.Equal(StreamChain.Fix.None, YouTubeRow(lost: false, signedIn: false).Fix);
        Assert.NotEqual(YouTubeWords.SignInLost, YouTubeRow(lost: true, signedIn: false, video: "abcdefghijk").Words);
    }

    [Theory]
    [InlineData(false, "UC-A", "UC-B", "TakeIt")]
    [InlineData(false, null, "UC-B", "TakeIt")]
    [InlineData(true, "UC-A", "UC-A", "KeepTonightsNight")]
    [InlineData(true, "UC-A", "UC-B", "Refuse")]
    // CHANGED (bug hunt 27 lookback): nobody signed in before, so no channel to keep: taken.
    [InlineData(true, null, "UC-A", "KeepTonightsNight")]
    public void L15_A_sign_in_that_finishes_while_the_stream_goes_out_keeps_tonights_night(
        bool goingOut, string? before, string now, string finish)
    {
        Assert.Equal(finish, MainForm.SignInFinishFor(goingOut, before, now).ToString());
    }

    [Fact]
    public async Task L15_A_refused_sign_in_keeps_the_old_one_and_says_what_to_do()
    {
        var auth = await SignedInAsync("UC-A", "Club A");

        _google.On(HttpMethod.Post, "/token", Tokens("fake-access-2", "fake-refresh-token-2"), once: true);
        _google.On(HttpMethod.Get, "/channels", Channel("UC-B", "Club B"), once: true);
        YouTubeChannel? asked = null;

        var ex = await Assert.ThrowsAsync<YouTubeException>(() => auth.SignInAsync(true, CancellationToken.None, mayTake: c =>
        {
            asked = c;
            return false;
        }));

        Assert.Equal("UC-B", asked!.Id);
        Assert.Equal(YouTubeWords.SignInWhileStreaming, ex.Message);
        Assert.Contains("press Stop first", ex.Message);
        Assert.Equal("UC-A", auth.SignedIn!.ChannelId);

        // The calls still go out as Club A's sign-in.
        Assert.Equal("fake-access-1", await auth.GetAccessTokenAsync(CancellationToken.None));
    }
}
