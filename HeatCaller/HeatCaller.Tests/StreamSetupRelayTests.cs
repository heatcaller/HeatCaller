using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HeatCaller.Tests;

/// <summary>
/// Stream setup plan, the laptop's calls to the relay (28 Nov 2026,
/// plans/stream-setup-plan.md S4.2, S4.5, S4.7, S4.8, S4.9, L23): the
/// laptop's own YouTube check, ask again now, the stream heartbeat, stream
/// changes going at once, and the director's test piece.
/// </summary>
public sealed class StreamSetupRelayTests
{
    private static readonly DateTime At = new(2026, 11, 28, 19, 0, 0, DateTimeKind.Utc);

    // ---------------------------------------------------- the laptop's own check (S4.2, S4.9)

    [Theory]
    [InlineData(200, YouTubeVerdict.Playable)]
    [InlineData(401, YouTubeVerdict.Refused)]
    [InlineData(404, YouTubeVerdict.Refused)]
    [InlineData(403, YouTubeVerdict.CouldNotAsk)]
    [InlineData(429, YouTubeVerdict.CouldNotAsk)]
    [InlineData(500, YouTubeVerdict.CouldNotAsk)]
    [InlineData(503, YouTubeVerdict.CouldNotAsk)]
    [InlineData(302, YouTubeVerdict.CouldNotAsk)]
    [InlineData(null, YouTubeVerdict.CouldNotAsk)]
    public void Only_401_and_404_are_a_refusal(int? status, YouTubeVerdict verdict) =>
        Assert.Equal(verdict, YouTubeOEmbed.VerdictFor(status));

    [Fact]
    public void The_refusal_says_what_to_check_in_the_plans_words()
    {
        Assert.Equal(
            "YouTube won't let this video play on other sites. In YouTube Studio, open the stream's settings and check it's Unlisted or Public and that Allow embedding is on. If those are already on, your channel may not be allowed to embed live video yet (YouTube Studio → Settings → Channel → Feature eligibility).",
            YouTubeOEmbed.Words(YouTubeVerdict.Refused));

        foreach (var verdict in Enum.GetValues<YouTubeVerdict>())
        {
            Assert.DoesNotContain("oEmbed", YouTubeOEmbed.Words(verdict), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("40", YouTubeOEmbed.Words(verdict), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Asks_YouTubes_public_address_for_the_video()
    {
        Assert.Equal("https://www.youtube.com/oembed?format=json&url=https%3A%2F%2Fwww.youtube.com%2Fwatch%3Fv%3DdQw4w9WgXcQ", YouTubeOEmbed.AddressFor("dQw4w9WgXcQ"));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, YouTubeVerdict.Playable)]
    [InlineData(HttpStatusCode.Unauthorized, YouTubeVerdict.Refused)]
    [InlineData(HttpStatusCode.NotFound, YouTubeVerdict.Refused)]
    [InlineData(HttpStatusCode.Forbidden, YouTubeVerdict.CouldNotAsk)]
    [InlineData(HttpStatusCode.TooManyRequests, YouTubeVerdict.CouldNotAsk)]
    [InlineData(HttpStatusCode.Found, YouTubeVerdict.CouldNotAsk)]
    public async Task Checks_a_pasted_link_with_YouTube(HttpStatusCode status, YouTubeVerdict verdict)
    {
        var asked = new List<Uri>();
        using var http = new HttpClient(new Answer(r => { asked.Add(r.RequestUri!); return new HttpResponseMessage(status) { RequestMessage = r }; }));

        Assert.Equal(verdict, await YouTubeOEmbed.CheckAsync(http, "https://youtu.be/dQw4w9WgXcQ?si=abc", CancellationToken.None));
        Assert.Equal(YouTubeOEmbed.AddressFor("dQw4w9WgXcQ"), Assert.Single(asked).ToString());
    }

    [Fact]
    public async Task No_answer_is_couldnt_ask_and_a_followed_redirect_never_counts_as_playable()
    {
        using var down = new HttpClient(new Answer(_ => throw new HttpRequestException("no route")));
        Assert.Equal(YouTubeVerdict.CouldNotAsk, await YouTubeOEmbed.CheckAsync(down, "dQw4w9WgXcQ", CancellationToken.None));

        // A client that followed YouTube to a consent page got a 200 from somewhere that isn't oEmbed.
        using var consent = new HttpClient(new Answer(r => new HttpResponseMessage(HttpStatusCode.OK)
        {
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://consent.youtube.com/m?continue=x"),
        }));
        Assert.Equal(YouTubeVerdict.CouldNotAsk, await YouTubeOEmbed.CheckAsync(consent, "dQw4w9WgXcQ", CancellationToken.None));
    }

    [Fact]
    public async Task A_link_that_isnt_a_YouTube_video_is_refused_without_asking()
    {
        var asked = 0;
        using var http = new HttpClient(new Answer(_ => { asked++; return new HttpResponseMessage(HttpStatusCode.OK); }));
        Assert.Equal(YouTubeVerdict.Refused, await YouTubeOEmbed.CheckAsync(http, "https://vimeo.com/123456789", CancellationToken.None));
        Assert.Equal(0, asked);
    }

    // ---------------------------------------------------- ask again now (S4.5)

    [Fact]
    public void Tells_the_relay_what_the_laptops_own_check_found()
    {
        Assert.Equal(200, RelayPublisher.LaptopStatusFor(YouTubeVerdict.Playable));
        Assert.Equal(401, RelayPublisher.LaptopStatusFor(YouTubeVerdict.Refused));
        Assert.Null(RelayPublisher.LaptopStatusFor(YouTubeVerdict.CouldNotAsk));
    }

    [Fact]
    public void Reads_the_relays_answer()
    {
        Assert.Equal(new RelayPublisher.VideoAskAnswer(true, 200, false), RelayPublisher.ParseVideoAskAnswer("""{"ok":true,"id":"dQw4w9WgXcQ","status":200,"refused":false}"""));
        Assert.Equal(new RelayPublisher.VideoAskAnswer(true, null, true), RelayPublisher.ParseVideoAskAnswer("""{"ok":true,"id":"dQw4w9WgXcQ","status":null,"refused":true}"""));
        Assert.False(RelayPublisher.ParseVideoAskAnswer("""{"ok":false,"error":"Asked a moment ago."}""").Asked);
        Assert.False(RelayPublisher.ParseVideoAskAnswer("not json").Asked);
    }

    [Fact]
    public void A_cleared_video_comes_off_the_refused_list_at_once()
    {
        IReadOnlyCollection<string> dead = new[] { "dQw4w9WgXcQ", "AAAAAAAAAAA" };
        Assert.Equal(new[] { "AAAAAAAAAAA" }, RelayPublisher.WithVideo(dead, "dQw4w9WgXcQ", refused: false));
        Assert.Contains("BBBBBBBBBBB", RelayPublisher.WithVideo(dead, "BBBBBBBBBBB", refused: true));
    }

    [Fact]
    public async Task Asks_nothing_when_publishing_isnt_set_up()
    {
        using var publisher = new RelayPublisher(new AppSettings { RelayEnabled = false });
        var answer = await publisher.AskRelayToCheckVideoAgainAsync("dQw4w9WgXcQ", YouTubeVerdict.Playable);
        Assert.False(answer.Asked);
    }

    // ---------------------------------------------------- the stream heartbeat (S4.7)

    [Fact]
    public void The_heartbeat_names_the_open_piece_and_whether_OBS_is_streaming()
    {
        using var doc = JsonDocument.Parse(RelayPublisher.StreamBeatBody(new RelayPublisher.StreamBeat(At, true)));
        Assert.Equal(At, DateTime.Parse(doc.RootElement.GetProperty("pieceStartedUtc").GetString()!, null, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime());
        Assert.True(doc.RootElement.GetProperty("obs").GetBoolean());

        using var unknown = JsonDocument.Parse(RelayPublisher.StreamBeatBody(new RelayPublisher.StreamBeat(At, null)));
        Assert.Equal(JsonValueKind.Null, unknown.RootElement.GetProperty("obs").ValueKind);
    }

    [Fact]
    public void Beats_every_30_seconds_and_goes_quiet_for_ten_minutes_on_an_older_relay()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), RelayPublisher.StreamBeatWait(200));
        Assert.Equal(TimeSpan.FromSeconds(30), RelayPublisher.StreamBeatWait(503));
        Assert.Equal(TimeSpan.FromSeconds(30), RelayPublisher.StreamBeatWait(null));
        Assert.Equal(TimeSpan.FromMinutes(10), RelayPublisher.StreamBeatWait(404));
    }

    [Fact]
    public void Only_an_open_piece_has_a_heartbeat()
    {
        var stream = new StreamTonight(nowUtc: At);
        Assert.Null(stream.OpenPieceStartedUtc);
        stream.Started(At);
        Assert.Equal(At, stream.OpenPieceStartedUtc);
        stream.Stopped(At.AddMinutes(30));
        Assert.Null(stream.OpenPieceStartedUtc);
    }

    // ---------------------------------------------------- changes go at once (S4.8)

    [Fact]
    public void Every_change_moves_the_version_so_the_next_tick_sends_it()
    {
        var stream = new StreamTonight(nowUtc: At);
        var v0 = stream.Version;
        stream.Started(At);
        var v1 = stream.Version;
        Assert.True(v1 > v0);
        Assert.True(stream.SetLink(0, "https://youtu.be/dQw4w9WgXcQ"));
        Assert.True(stream.Version > v1);

        var v2 = stream.Version;
        Assert.True(stream.SetLink(0, "dQw4w9WgXcQ"), "the same link again");
        Assert.Equal(v2, stream.Version);

        stream.Nudge(0, 2);
        stream.SetPieceHidden(0, true);
        stream.SetRaceHidden("11111111111111111111111111111111", true);
        stream.Stopped(At.AddMinutes(30));
        Assert.Equal(v2 + 4, stream.Version);
    }

    // ---------------------------------------------------- the director's test piece (L23)

    [Fact]
    public void A_test_piece_carries_its_flag_and_the_nights_token_to_the_relay()
    {
        var stream = new StreamTonight(nowUtc: At);
        stream.Started(At);
        Assert.Equal(string.Empty, stream.TestToken);

        stream.SetPieceTest(0, true);
        var token = stream.TestToken;
        Assert.Matches(new Regex("^[A-Za-z0-9]{24}$"), token);

        using var doc = JsonDocument.Parse(stream.Document(new AppSettings { VideoEnabled = true }, Array.Empty<string>()));
        Assert.True(doc.RootElement.GetProperty("pieces")[0].GetProperty("test").GetBoolean());
        Assert.Equal(token, doc.RootElement.GetProperty("testToken").GetString());

        stream.SetPieceTest(0, false);
        // The director's link keeps working all night.
        Assert.Equal(token, stream.TestToken);
        using var real = JsonDocument.Parse(stream.Document(new AppSettings { VideoEnabled = true }, Array.Empty<string>()));
        Assert.False(real.RootElement.GetProperty("pieces")[0].GetProperty("test").GetBoolean());
    }

    [Fact]
    public void A_real_piece_is_a_real_one_and_no_test_means_no_token()
    {
        var stream = new StreamTonight(nowUtc: At);
        stream.Started(At);
        using var doc = JsonDocument.Parse(stream.Document(new AppSettings { VideoEnabled = true }, Array.Empty<string>()));
        Assert.False(doc.RootElement.GetProperty("pieces")[0].GetProperty("test").GetBoolean());
        Assert.Equal(string.Empty, doc.RootElement.GetProperty("testToken").GetString());
    }

    [Fact]
    public void Each_night_has_its_own_token_and_a_restart_keeps_it()
    {
        var path = Path.Combine(Path.GetTempPath(), $"hc-stream-setup-{Guid.NewGuid():N}.json");

        try
        {
            var stream = new StreamTonight(path, At);
            stream.Started(At);
            stream.SetPieceTest(0, true);
            var token = stream.TestToken;

            var again = new StreamTonight(path, At.AddHours(1));
            Assert.Equal(token, again.TestToken);
            Assert.True(again.Pieces[0].Test);

            // The next night lets go of the token with the pieces.
            var tomorrow = new StreamTonight(path, At.AddHours(21));
            Assert.Equal(string.Empty, tomorrow.TestToken);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Makes_the_directors_link_to_Live()
    {
        Assert.Equal("https://relay.example/c/acme-rc/live?testvideo=Abc123Abc123Abc123Abc123", StreamTonight.TestVideoLink("https://relay.example/c/acme-rc/live", "Abc123Abc123Abc123Abc123"));
        Assert.Equal("https://relay.example/c/acme-rc/live?x=1&testvideo=Abc123Abc123Abc123Abc123", StreamTonight.TestVideoLink("https://relay.example/c/acme-rc/live?x=1", "Abc123Abc123Abc123Abc123"));
        Assert.Null(StreamTonight.TestVideoLink("https://relay.example/c/acme-rc/live", string.Empty));
    }

    [Fact]
    public void Tokens_are_random()
    {
        Assert.NotEqual(StreamTonight.NewTestToken(), StreamTonight.NewTestToken());
    }

    private sealed class Answer(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = answer(request);
            response.RequestMessage ??= request;
            return Task.FromResult(response);
        }
    }
}
