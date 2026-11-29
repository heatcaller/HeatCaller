using System.Net;
using System.Text.Json.Nodes;

namespace HeatCaller.Tests;

/// <summary>
/// The stream setup plan's YouTube calls (28 Nov 2026, S5.2-S5.7,
/// S5.11, S5.15-S5.17) against a pretend Google: what is sent, and what
/// HeatCaller does with each answer.
/// </summary>
public sealed class StreamSetupYouTubeCallsTests
{
    private readonly FakeClock _clock = new();
    private readonly FakeGoogle _google;
    private readonly FakeAccess _access = new();

    public StreamSetupYouTubeCallsTests()
    {
        _google = new FakeGoogle(_clock);
    }

    private YouTubeLive Live(QuotaGuard? guard = null) => new(_clock.Http(_google, guard), _access);

    internal const string StreamJson = """
        {"id":"stream-1","snippet":{"title":"HeatCaller"},"cdn":{"ingestionType":"rtmp","ingestionInfo":{"streamName":"fake-key-1234","ingestionAddress":"rtmp://a.rtmp.youtube.com/live2","rtmpsIngestionAddress":"rtmps://a.rtmps.youtube.com/live2"}},"status":{"streamStatus":"ready","healthStatus":{"status":"noData"}}}
        """;

    internal static string BroadcastJson(string id, string status, string title = "Club race night, Thu 12 Nov", string bound = "", string? actualStart = null) =>
        "{\"id\":\"" + id + "\",\"snippet\":{\"title\":\"" + title + "\",\"scheduledStartTime\":\"2026-11-28T00:00:00Z\""
        + (actualStart is null ? "" : ",\"actualStartTime\":\"" + actualStart + "\"")
        + "},\"status\":{\"lifeCycleStatus\":\"" + status + "\",\"privacyStatus\":\"unlisted\"},\"contentDetails\":{\"boundStreamId\":\"" + bound + "\"}}";

    internal static string Items(params string[] items) => "{\"items\":[" + string.Join(",", items) + "]}";

    private static BroadcastRequest Request => new()
    {
        Title = "Club race night, Thu 12 Nov",
        ScheduledStartUtc = new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc),
        Privacy = "unlisted",
        MadeForKids = true,
        Latency = "ultraLow",
    };

    [Fact]
    public async Task The_clubs_stream_is_reusable_and_gives_obs_the_rtmps_address()
    {
        _google.On(HttpMethod.Post, "/liveStreams", StreamJson);

        var stream = await Live().InsertReusableStreamAsync("HeatCaller", CancellationToken.None);

        Assert.Equal("rtmps://a.rtmps.youtube.com/live2", stream.RtmpsAddress);
        Assert.Equal("fake-key-1234", stream.StreamKey);
        Assert.Equal("noData", stream.HealthStatus);

        var sent = JsonNode.Parse(_google.Calls.Single().Body)!;
        Assert.True(sent["contentDetails"]!["isReusable"]!.GetValue<bool>());
        Assert.Equal("variable", sent["cdn"]!["resolution"]!.GetValue<string>());
        Assert.Equal("rtmp", sent["cdn"]!["ingestionType"]!.GetValue<string>());
        Assert.Equal("fake-access-1", _google.Calls.Single().Bearer);
    }

    [Fact]
    public async Task A_broadcast_is_made_with_the_clubs_choices()
    {
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("b1", "created"));

        var made = await Live().InsertBroadcastAsync(Request, CancellationToken.None);

        Assert.Equal("b1", made.Broadcast.Id);
        Assert.Empty(made.DroppedOptions);
        Assert.True(made.ChatLeftOn);

        var sent = JsonNode.Parse(_google.Calls.Single().Body)!;
        Assert.Equal("Club race night, Thu 12 Nov", sent["snippet"]!["title"]!.GetValue<string>());
        Assert.Equal("2026-11-28T00:00:00.000Z", sent["snippet"]!["scheduledStartTime"]!.GetValue<string>());
        Assert.Equal("unlisted", sent["status"]!["privacyStatus"]!.GetValue<string>());
        Assert.True(sent["status"]!["selfDeclaredMadeForKids"]!.GetValue<bool>());

        var details = sent["contentDetails"]!;
        Assert.True(details["enableEmbed"]!.GetValue<bool>());
        Assert.True(details["enableAutoStart"]!.GetValue<bool>());
        Assert.True(details["enableAutoStop"]!.GetValue<bool>());
        Assert.True(details["enableDvr"]!.GetValue<bool>());
        Assert.Equal("ultraLow", details["latencyPreference"]!.GetValue<string>());
        Assert.False(details["monitorStream"]!["enableMonitorStream"]!.GetValue<bool>());
    }

    // Shapes recorded from the real service in the S0 probe (28 Nov 2026),
    // ids made up.
    private const string RecordedInsert = """
        {"kind":"youtube#liveBroadcast","id":"rec-b1","snippet":{"publishedAt":"2026-11-28T20:00:00Z","title":"Club race night, Thu 12 Nov","scheduledStartTime":"2026-11-28T20:05:00Z"},"status":{"lifeCycleStatus":"created","privacyStatus":"private","recordingStatus":"notRecording","madeForKids":false,"selfDeclaredMadeForKids":false},"contentDetails":{"enableEmbed":true,"enableDvr":true,"recordFromStart":true,"enableClosedCaptions":false,"closedCaptionsType":"closedCaptionsDisabled","enableLowLatency":false,"latencyPreference":"ultraLow","projection":"rectangular","enableAutoStart":true,"enableAutoStop":true,"monitorStream":{"enableMonitorStream":false,"broadcastStreamDelayMs":0}}}
        """;

    private const string RecordedBind = """
        {"kind":"youtube#liveBroadcast","id":"rec-b1","contentDetails":{"boundStreamId":"stream-1","enableEmbed":true,"latencyPreference":"ultraLow","enableAutoStart":true,"enableAutoStop":true}}
        """;

    [Fact]
    public async Task The_recorded_insert_and_bind_answers_are_read()
    {
        _google.On(HttpMethod.Post, "/liveBroadcasts", RecordedInsert);
        _google.On(HttpMethod.Post, "/liveBroadcasts/bind", RecordedBind);
        var live = Live();

        var made = await live.InsertBroadcastAsync(Request, CancellationToken.None);
        var bound = await live.BindAsync("rec-b1", "stream-1", CancellationToken.None);

        Assert.Equal("created", made.Broadcast.LifeCycleStatus);
        Assert.Empty(made.DroppedOptions);
        Assert.Equal("stream-1", bound.BoundStreamId);

        // No scheduledEndTime and no captions: the probe proved neither is needed,
        // and captions with ultraLow are refused.
        var sent = JsonNode.Parse(_google.Calls[0].Body)!;
        Assert.Null(sent["snippet"]!["scheduledEndTime"]);
        Assert.Null(sent["contentDetails"]!["closedCaptionsType"]);
    }

    [Fact]
    public async Task The_real_latency_refusal_is_dropped_once_and_said()
    {
        _google.On(HttpMethod.Post, "/liveBroadcasts",
            FakeGoogle.Error(400, "invalidLatencyPreferenceOptions", "Latency preference not supported with other options selected"),
            HttpStatusCode.BadRequest, once: true);
        _google.On(HttpMethod.Post, "/liveBroadcasts", RecordedInsert);

        var made = await Live().InsertBroadcastAsync(Request, CancellationToken.None);

        Assert.Equal(new[] { "latencyPreference" }, made.DroppedOptions);
    }

    [Fact]
    public async Task A_delete_answered_204_is_done()
    {
        _google.On(s => s.Method == HttpMethod.Delete, _ => new HttpResponseMessage(HttpStatusCode.NoContent));

        await Live().DeleteBroadcastAsync("rec-b1", CancellationToken.None);

        Assert.Contains("id=rec-b1", _google.Calls.Single().Url);
    }

    [Fact]
    public async Task A_refused_latency_is_dropped_once_and_said()
    {
        _google.On(HttpMethod.Post, "/liveBroadcasts", FakeGoogle.Error(400, "invalidLatencyPreferenceOptions"), HttpStatusCode.BadRequest, once: true);
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("b1", "created"));

        var made = await Live().InsertBroadcastAsync(Request, CancellationToken.None);

        Assert.Equal(new[] { "latencyPreference" }, made.DroppedOptions);
        Assert.Equal(2, _google.Count(HttpMethod.Post, "/liveBroadcasts"));
        Assert.Null(JsonNode.Parse(_google.Calls[1].Body)!["contentDetails"]!["latencyPreference"]);
    }

    [Fact]
    public async Task An_unknown_field_named_in_the_message_is_dropped_too()
    {
        _google.On(HttpMethod.Post, "/liveBroadcasts", FakeGoogle.Error(400, "invalid", "Unknown name latencyPreference"), HttpStatusCode.BadRequest, once: true);
        _google.On(HttpMethod.Post, "/liveBroadcasts", BroadcastJson("b1", "created"));

        var made = await Live().InsertBroadcastAsync(Request, CancellationToken.None);

        Assert.Equal(new[] { "latencyPreference" }, made.DroppedOptions);
    }

    [Fact]
    public async Task Any_other_refusal_is_not_tried_again()
    {
        _google.On(HttpMethod.Post, "/liveBroadcasts", FakeGoogle.Error(403, "liveStreamingNotEnabled"), HttpStatusCode.Forbidden);

        var ex = await Assert.ThrowsAsync<YouTubeException>(() => Live().InsertBroadcastAsync(Request, CancellationToken.None));

        Assert.Equal(YouTubeFailure.Refused, ex.Failure);
        Assert.Equal(YouTubeWords.LiveStreamingNotEnabled, ex.Message);
        Assert.Single(_google.Calls);
    }

    [Fact]
    public async Task An_insert_that_hits_a_server_error_is_never_retried()
    {
        _google.On(HttpMethod.Post, "/liveBroadcasts", FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable);

        var ex = await Assert.ThrowsAsync<YouTubeException>(() => Live().InsertBroadcastAsync(Request, CancellationToken.None));

        Assert.Equal(YouTubeFailure.TryLater, ex.Failure);
        Assert.Single(_google.Calls);
    }

    [Fact]
    public async Task A_timed_out_insert_says_it_timed_out()
    {
        _google.On(_ => true, _ => throw new TaskCanceledException("pretend timeout"));

        var ex = await Assert.ThrowsAsync<YouTubeException>(() => Live().InsertBroadcastAsync(Request, CancellationToken.None));

        Assert.True(ex.TimedOut);
        Assert.Single(_google.Calls);
    }

    [Fact]
    public async Task The_director_cancelling_is_not_a_timeout()
    {
        using var cancel = new CancellationTokenSource();
        _google.On(_ => true, _ =>
        {
            cancel.Cancel();
            throw new TaskCanceledException();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Live().GetBroadcastAsync("b1", cancel.Token));
    }

    [Fact]
    public async Task A_read_is_retried_with_backoff_but_never_more_than_three_times()
    {
        _google.On(HttpMethod.Get, "/liveBroadcasts", FakeGoogle.Error(500, "backendError"), HttpStatusCode.InternalServerError);
        var before = _clock.Mono;

        await Assert.ThrowsAsync<YouTubeException>(() => Live().GetBroadcastAsync("b1", CancellationToken.None));

        Assert.Equal(1 + QuotaGuard.MostRetriesAMinute, _google.Calls.Count);

        // Waited 1 s, 2 s, 4 s between them (jitter 0), plus the round trips.
        Assert.True(_clock.Mono - before >= TimeSpan.FromSeconds(7));
    }

    [Fact]
    public async Task A_read_that_comes_good_on_a_retry_is_answered()
    {
        _google.On(HttpMethod.Get, "/liveBroadcasts", FakeGoogle.Error(500, "backendError"), HttpStatusCode.InternalServerError, once: true);
        _google.On(HttpMethod.Get, "/liveBroadcasts", Items(BroadcastJson("b1", "live")));

        var b = await Live().GetBroadcastAsync("b1", CancellationToken.None);

        Assert.Equal("live", b!.LifeCycleStatus);
        Assert.Equal(2, _google.Calls.Count);
    }

    [Fact]
    public async Task Quota_gone_latches_and_no_more_calls_go_out()
    {
        var guard = new QuotaGuard(() => 0);
        _google.On(HttpMethod.Get, "/liveBroadcasts", FakeGoogle.Error(403, "quotaExceeded"), HttpStatusCode.Forbidden);
        var live = Live(guard);

        var first = await Assert.ThrowsAsync<YouTubeException>(() => live.GetBroadcastAsync("b1", CancellationToken.None));
        var second = await Assert.ThrowsAsync<YouTubeException>(() => live.GetVideoStatusAsync("b1", CancellationToken.None));

        Assert.Equal(YouTubeFailure.Quota, first.Failure);
        Assert.Equal(YouTubeFailure.Quota, second.Failure);
        Assert.Equal(YouTubeWords.QuotaGone, second.Message);
        Assert.True(guard.QuotaGone);
        Assert.Single(_google.Calls);
    }

    [Fact]
    public async Task A_rate_limit_backs_off_but_does_not_latch()
    {
        var guard = new QuotaGuard(() => 0);
        _google.On(HttpMethod.Get, "/liveBroadcasts", FakeGoogle.Error(403, "rateLimitExceeded"), HttpStatusCode.Forbidden, once: true);
        _google.On(HttpMethod.Get, "/liveBroadcasts", Items(BroadcastJson("b1", "ready")));

        var b = await Live(guard).GetBroadcastAsync("b1", CancellationToken.None);

        Assert.NotNull(b);
        Assert.False(guard.QuotaGone);
    }

    [Fact]
    public async Task A_401_gets_one_fresh_sign_in_then_tries_again()
    {
        _google.On(s => s.Bearer == "fake-access-1", _ => FakeGoogle.Json(FakeGoogle.Error(401, "authError"), HttpStatusCode.Unauthorized));
        _google.On(HttpMethod.Get, "/liveBroadcasts", Items(BroadcastJson("b1", "ready")));

        var b = await Live().GetBroadcastAsync("b1", CancellationToken.None);

        Assert.NotNull(b);
        Assert.Equal(1, _access.Forgotten);
        Assert.Equal("fake-access-2", _google.Calls[^1].Bearer);
    }

    [Fact]
    public async Task Bind_sends_the_broadcast_and_the_stream()
    {
        _google.On(HttpMethod.Post, "/liveBroadcasts/bind", BroadcastJson("b1", "ready", bound: "stream-1"));

        var b = await Live().BindAsync("b1", "stream-1", CancellationToken.None);

        Assert.Equal("stream-1", b.BoundStreamId);
        Assert.Contains("id=b1", _google.Calls.Single().Url);
        Assert.Contains("streamId=stream-1", _google.Calls.Single().Url);
    }

    [Fact]
    public async Task Open_broadcasts_leave_out_the_finished_ones()
    {
        _google.On(HttpMethod.Get, "/liveBroadcasts", Items(BroadcastJson("a", "complete"), BroadcastJson("b", "ready"), BroadcastJson("c", "live"), BroadcastJson("d", "revoked")));

        var open = await Live().ListMyOpenBroadcastsAsync(CancellationToken.None);

        Assert.Equal(new[] { "b", "c" }, open.Select(b => b.Id));
        Assert.Contains("mine=true", _google.Calls.Single().Url);
    }

    [Fact]
    public async Task Ending_a_broadcast_youtube_already_ended_counts_as_ended()
    {
        _google.On(HttpMethod.Post, "/liveBroadcasts/transition", FakeGoogle.Error(403, "redundantTransition"), HttpStatusCode.Forbidden);
        _google.On(HttpMethod.Get, "/liveBroadcasts", Items(BroadcastJson("b1", "complete")));

        Assert.True(await Live().CompleteAsync("b1", CancellationToken.None));
        Assert.Contains("broadcastStatus=complete", _google.Calls[0].Url);
    }

    [Fact]
    public async Task Video_status_reads_embeddable_and_viewers()
    {
        _google.On(HttpMethod.Get, "/videos", """
            {"items":[{"id":"b1","status":{"embeddable":true,"privacyStatus":"unlisted","uploadStatus":"uploaded"},"liveStreamingDetails":{"actualStartTime":"2026-11-28T01:02:03Z","concurrentViewers":"37"}}]}
            """);

        var v = await Live().GetVideoStatusAsync("b1", CancellationToken.None);

        Assert.True(v!.Embeddable);
        Assert.Equal("unlisted", v.PrivacyStatus);
        Assert.Equal(37, v.ConcurrentViewers);
        Assert.Equal(new DateTime(2026, 11, 28, 1, 2, 3, DateTimeKind.Utc), v.ActualStartUtc);
        Assert.Contains("part=status,liveStreamingDetails", Uri.UnescapeDataString(_google.Calls.Single().Url));
    }

    [Fact]
    public async Task The_chapters_update_keeps_title_category_and_tags()
    {
        _google.On(HttpMethod.Get, "/videos", """
            {"items":[{"id":"b1","snippet":{"title":"Club race night","categoryId":"17","tags":["rc"],"description":"Hello","thumbnails":{},"channelId":"UC1"}}]}
            """);
        _google.On(HttpMethod.Put, "/videos", "{}");

        Assert.True(await Live().UpdateDescriptionAsync("b1", old => old + "\n\n0:00 Starting soon", CancellationToken.None));

        var put = _google.Calls.Single(c => c.Method == HttpMethod.Put);
        var snippet = JsonNode.Parse(put.Body)!["snippet"]!;
        Assert.Equal("Club race night", snippet["title"]!.GetValue<string>());
        Assert.Equal("17", snippet["categoryId"]!.GetValue<string>());
        Assert.Equal("rc", snippet["tags"]![0]!.GetValue<string>());
        Assert.Equal("Hello\n\n0:00 Starting soon", snippet["description"]!.GetValue<string>());
        Assert.Null(snippet["thumbnails"]);
        Assert.Contains("part=snippet", put.Url);
    }

    [Fact]
    public async Task The_channel_is_the_signed_in_ones()
    {
        _google.On(HttpMethod.Get, "/channels", """
            {"items":[{"id":"UC123","snippet":{"title":"Upstate Mini Z","thumbnails":{"default":{"url":"https://yt3.test/p.jpg"}}}}]}
            """);

        var channel = await Live().GetMyChannelAsync(CancellationToken.None);

        Assert.Equal(new YouTubeChannel("UC123", "Upstate Mini Z", "https://yt3.test/p.jpg"), channel);
        Assert.Contains("mine=true", _google.Calls.Single().Url);
    }

    [Fact]
    public async Task An_account_with_no_channel_says_so()
    {
        _google.On(HttpMethod.Get, "/channels", "{\"items\":[]}");

        var ex = await Assert.ThrowsAsync<YouTubeException>(() => Live().GetMyChannelAsync(CancellationToken.None));

        Assert.Equal(YouTubeWords.NoChannel, ex.Message);
    }

    [Fact]
    public async Task Googles_clock_is_measured_from_the_date_header()
    {
        _google.GoogleAhead = TimeSpan.FromSeconds(7);
        _google.On(HttpMethod.Get, "/liveBroadcasts", Items(BroadcastJson("b1", "ready")));
        var live = Live();

        await live.GetBroadcastAsync("b1", CancellationToken.None);

        // The fake stamps whole seconds (as Google does) plus the 7 s, and
        // the estimate is centred: within a second of the truth.
        var offset = live.Http.GoogleClockOffset!.Value;
        Assert.InRange(offset.TotalSeconds, 6.4, 7.6);

        var googleTime = new DateTime(2026, 11, 28, 1, 0, 7, DateTimeKind.Utc);
        Assert.Equal(googleTime - offset, live.Http.ToLaptopUtc(googleTime));
    }
}
