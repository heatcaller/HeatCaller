using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace HeatCaller;

/// <summary>Hands YouTubeLive a sign-in for each call. YouTubeAuth is the real one; tests give a fake.</summary>
internal interface IYouTubeAccess
{
    /// <param name="press">A director's own press, so a sign-in that ran out during an outage is renewed past the backoff too (bug hunt 26 #19).</param>
    Task<string> GetAccessTokenAsync(CancellationToken ct, DirectorsPress? press = null);

    /// <summary>YouTube said 401: the cached access token is no good, so the next call gets a fresh one.</summary>
    void ForgetAccessToken();
}

/// <summary>The club's reusable YouTube stream (S5.2): where OBS sends, and the key.</summary>
internal sealed class YouTubeStream
{
    public YouTubeStream(string id, string title, string streamKey, string rtmpsAddress, string rtmpAddress, string streamStatus, string healthStatus)
    {
        Id = id;
        Title = title;
        StreamKey = streamKey;
        RtmpsAddress = rtmpsAddress;
        RtmpAddress = rtmpAddress;
        StreamStatus = streamStatus;
        HealthStatus = healthStatus;
    }

    public string Id { get; }

    public string Title { get; }

    /// <summary>The stream key. Never logged, never written to crash.log, never sent in usage counts (S5.2).</summary>
    public string StreamKey { get; }

    /// <summary>The RTMPS address (port 443, which venue networks let through - N5). What OBS is given.</summary>
    public string RtmpsAddress { get; }

    /// <summary>The plain RTMP address (port 1935), only for an OBS that can't do RTMPS.</summary>
    public string RtmpAddress { get; }

    /// <summary>status.streamStatus: "active" while OBS is sending, "ready", "inactive", "error".</summary>
    public string StreamStatus { get; }

    /// <summary>status.healthStatus.status: "good", "ok", "bad" or "noData".</summary>
    public string HealthStatus { get; }

    /// <summary>The key's last four characters, all anyone is shown without pressing Show (S4.1).</summary>
    public string KeyEnding => StreamKey.Length <= 4 ? new string('•', StreamKey.Length) : "…" + StreamKey[^4..];

    /// <summary>Safe to log: never the key.</summary>
    public override string ToString() => $"YouTube stream {Id} ({StreamStatus}, {HealthStatus})";
}

/// <summary>One YouTube broadcast, as liveBroadcasts gives it. The broadcast id is also the video id.</summary>
internal sealed record YouTubeBroadcast(
    string Id,
    string Title,
    string LifeCycleStatus,
    string PrivacyStatus,
    DateTime? ScheduledStartUtc,
    DateTime? ActualStartUtc,
    DateTime? ActualEndUtc,
    string BoundStreamId)
{
    /// <summary>On air or about to be: worth re-attaching to after a restart (S5.12).</summary>
    public bool IsOnAir => LifeCycleStatus is "live" or "liveStarting" or "testing" or "testStarting";

    /// <summary>Finished or taken down: never re-used.</summary>
    public bool IsOver => LifeCycleStatus is "complete" or "revoked" or "completeStarting";

    /// <summary>snippet.description, sent back unchanged by UpdateBroadcastAsync (an update wipes what it leaves out).</summary>
    public string? Description { get; init; }

    /// <summary>snippet.scheduledEndTime, sent back unchanged by UpdateBroadcastAsync.</summary>
    public DateTime? ScheduledEndUtc { get; init; }

    /// <summary>status.selfDeclaredMadeForKids (only given to the channel's owner), else status.madeForKids; null when YouTube didn't say.</summary>
    public bool? MadeForKids { get; init; }

    /// <summary>contentDetails.latencyPreference ("ultraLow", "low", "normal"), or empty when YouTube didn't say.</summary>
    public string Latency { get; init; } = string.Empty;
}

/// <summary>A video's status and live details (videos.list part=status,liveStreamingDetails).</summary>
internal sealed record YouTubeVideoStatus(
    string Id,
    bool Embeddable,
    string PrivacyStatus,
    string UploadStatus,
    DateTime? ActualStartUtc,
    DateTime? ActualEndUtc,
    int? ConcurrentViewers);

/// <summary>The signed-in channel (S5.1, S5.9): the page always shows whose channel it is.</summary>
internal sealed record YouTubeChannel(string Id, string Title, string ThumbnailUrl);

/// <summary>What a new broadcast asks for. Every choice is the club's (L15): nothing here is guessed.</summary>
internal sealed class BroadcastRequest
{
    public string Title { get; init; } = string.Empty;

    public DateTime ScheduledStartUtc { get; init; }

    /// <summary>"unlisted", "public" or "private" (AppSettings.YouTubePrivacy).</summary>
    public string Privacy { get; init; } = "unlisted";

    public bool MadeForKids { get; init; }

    /// <summary>"ultraLow" or "low" (AppSettings.YouTubeLatency, decision 9).</summary>
    public string Latency { get; init; } = YouTubeLive.LatencyUltraLow;
}

/// <summary>A made broadcast, and what YouTube wouldn't take on the way (S0.2, S0.6f).</summary>
internal sealed class BroadcastInsertResult
{
    public BroadcastInsertResult(YouTubeBroadcast broadcast, IReadOnlyList<string> droppedOptions)
    {
        Broadcast = broadcast;
        DroppedOptions = droppedOptions;
    }

    public YouTubeBroadcast Broadcast { get; }

    /// <summary>Options YouTube refused, so the broadcast was made without them ("latencyPreference").</summary>
    public IReadOnlyList<string> DroppedOptions { get; }

    /// <summary>
    /// Always true for now (decision 7, S5.18): the YouTube Data API documents
    /// no field that makes a broadcast with chat off, so none is sent, and the
    /// Stream page says to turn chat off in YouTube Studio once
    /// (YouTubeWords.ChatStillOn). Change this only when S0.6f proves a field.
    /// </summary>
    public bool ChatLeftOn => true;
}

/// <summary>
/// THE YOUTUBE LIVE CALLS (28 Nov 2026, stream setup plan S5.2-S5.7,
/// S5.15-S5.17).
///
/// WHY typed calls: the Stream page and YouTubeNight need a handful of
/// answers (the stream's key and RTMPS address, a broadcast's life cycle
/// and actualStartTime, a video's embeddable and viewers), not Google's
/// whole JSON. Every call goes through GoogleHttp, so QuotaGuard counts it.
///
/// Inserts are never retried here (S5.12): a timed-out insert may have
/// made the broadcast, and YouTubeNight looks for it before trying again.
/// </summary>
internal sealed class YouTubeLive
{
    internal const string DefaultBaseAddress = "https://www.googleapis.com/youtube/v3/";
    internal const string LatencyUltraLow = "ultraLow";
    internal const string LatencyLow = "low";

    private readonly GoogleHttp _http;
    private readonly IYouTubeAccess _access;
    private readonly string _base;

    public YouTubeLive(GoogleHttp http, IYouTubeAccess access, string? baseAddress = null)
    {
        _http = http;
        _access = access;
        _base = (baseAddress ?? DefaultBaseAddress).TrimEnd('/') + "/";
    }

    public GoogleHttp Http => _http;

    /// <summary>Only "ultraLow" or "low" go to YouTube; anything else is the default, Ultra-low (decision 9).</summary>
    internal static string LatencyFor(string? setting) =>
        string.Equals(setting?.Trim(), LatencyLow, StringComparison.OrdinalIgnoreCase) ? LatencyLow : LatencyUltraLow;

    /// <summary>Only "public", "unlisted" or "private"; anything else is Unlisted, the club's usual choice.</summary>
    internal static string PrivacyFor(string? setting) => setting?.Trim().ToLowerInvariant() switch
    {
        "public" => "public",
        "private" => "private",
        _ => "unlisted",
    };

    // ---- The channel (S5.1) ----

    public async Task<YouTubeChannel> GetMyChannelAsync(CancellationToken ct)
    {
        var json = await GetAsync("channels.list", "channels?part=snippet&mine=true", ct).ConfigureAwait(false);
        var item = (json?["items"] as JsonArray)?.FirstOrDefault() as JsonObject
            ?? throw new YouTubeException(YouTubeFailure.Refused, "noChannel");
        var snippet = item["snippet"];
        var thumbs = snippet?["thumbnails"];
        var picture = GoogleHttp.Str(thumbs?["default"]?["url"]) ?? GoogleHttp.Str(thumbs?["medium"]?["url"]) ?? string.Empty;
        return new YouTubeChannel(GoogleHttp.Str(item["id"]) ?? string.Empty, GoogleHttp.Str(snippet?["title"]) ?? string.Empty, picture);
    }

    // ---- The club's stream (S5.2) ----

    /// <summary>Makes the club's one reusable stream, at a variable resolution so OBS's own settings decide.</summary>
    public async Task<YouTubeStream> InsertReusableStreamAsync(string title, CancellationToken ct, DirectorsPress? press = null)
    {
        var body = new JsonObject
        {
            ["snippet"] = new JsonObject { ["title"] = title },
            ["cdn"] = new JsonObject
            {
                ["ingestionType"] = "rtmp",
                ["resolution"] = "variable",
                ["frameRate"] = "variable",
            },
            ["contentDetails"] = new JsonObject { ["isReusable"] = true },
        };

        var json = await SendJsonAsync("liveStreams.insert", HttpMethod.Post, "liveStreams?part=id,snippet,cdn,contentDetails,status", body, mayRetry: false, ct, press).ConfigureAwait(false);
        return ReadStream(json as JsonObject) ?? throw new YouTubeException(YouTubeFailure.Refused, "badAnswer");
    }

    /// <summary>The stream by id, or null when it isn't there any more (deleted in YouTube Studio).</summary>
    /// <param name="press">
    /// Go live's press, or null for the once-a-night look at the picture.
    /// WHY (30 Nov 2026, bug hunt 26 #19, lookback): this is Go live's first
    /// YouTube call and it took no press, so after an outage Go live was
    /// refused unsent here before the calls that did take one were reached.
    /// </param>
    public async Task<YouTubeStream?> GetStreamAsync(string streamId, CancellationToken ct, DirectorsPress? press = null)
    {
        var json = await GetAsync("liveStreams.list", $"liveStreams?part=id,snippet,cdn,status&id={Uri.EscapeDataString(streamId)}", ct, press).ConfigureAwait(false);
        return ReadStream((json?["items"] as JsonArray)?.FirstOrDefault() as JsonObject);
    }

    // ---- Broadcasts (S5.3, S5.4, S5.7, S5.16) ----

    /// <summary>
    /// YouTube refused the latency on an insert this run, so the broadcast was
    /// made without it and reads "normal" (bug hunt 29 lookback: kept here, on
    /// the sign-in's one YouTubeLive, so a night object made again knows it).
    /// </summary>
    public bool LatencyRefused { get; private set; }

    /// <summary>
    /// Makes a broadcast. If YouTube refuses one of the options it isn't
    /// documented to take on insert (the latency, S0.2), it is tried once more
    /// without it, and the result says which was dropped. A refusal made
    /// nothing, so that second try can't make two.
    /// </summary>
    public async Task<BroadcastInsertResult> InsertBroadcastAsync(BroadcastRequest request, CancellationToken ct, DirectorsPress? press = null)
    {
        var dropped = new List<string>();

        for (var attempt = 0; ; attempt++)
        {
            var body = BroadcastBody(request, withLatency: !dropped.Contains("latencyPreference"));

            try
            {
                var json = await SendJsonAsync("liveBroadcasts.insert", HttpMethod.Post, "liveBroadcasts?part=id,snippet,status,contentDetails", body, mayRetry: false, ct, press).ConfigureAwait(false);
                var made = ReadBroadcast(json as JsonObject) ?? throw new YouTubeException(YouTubeFailure.Refused, "badAnswer");
                return new BroadcastInsertResult(made, dropped);
            }
            catch (YouTubeException ex) when (attempt == 0 && ex.Failure == YouTubeFailure.Refused && RefusedOption(ex) is { } option)
            {
                dropped.Add(option);
                LatencyRefused |= option == "latencyPreference";
            }
        }
    }

    /// <summary>
    /// Which optional field a refused insert names, or null. Google may say so
    /// in the reason ("invalidLatencyPreferenceOptions"), the location
    /// ("contentDetails.latencyPreference") or the message ("Unknown name
    /// latencyPreference").
    /// </summary>
    internal static string? RefusedOption(YouTubeException ex)
    {
        var said = ex.Reason + " " + ex.Where;
        return said.Contains("latency", StringComparison.OrdinalIgnoreCase) ? "latencyPreference" : null;
    }

    internal static JsonObject BroadcastBody(BroadcastRequest request, bool withLatency)
    {
        var details = new JsonObject
        {
            ["enableEmbed"] = true,
            ["enableAutoStart"] = true,
            ["enableAutoStop"] = true,

            // WHY (28 Nov 2026, S0 probe on the real service): this exact set,
            // ultraLow included and no scheduledEndTime, was accepted on
            // insert. Never add closedCaptionsType: with ultraLow YouTube
            // refuses it (invalidLatencyPreferenceOptions).
            ["enableDvr"] = true,
            ["monitorStream"] = new JsonObject { ["enableMonitorStream"] = false },
        };

        if (withLatency)
        {
            details["latencyPreference"] = LatencyFor(request.Latency);
        }

        return new JsonObject
        {
            ["snippet"] = new JsonObject
            {
                ["title"] = request.Title,
                ["scheduledStartTime"] = GoogleHttp.IsoUtc(request.ScheduledStartUtc),
            },
            ["status"] = new JsonObject
            {
                ["privacyStatus"] = PrivacyFor(request.Privacy),
                ["selfDeclaredMadeForKids"] = request.MadeForKids,
            },
            ["contentDetails"] = details,
        };
    }

    public async Task<YouTubeBroadcast> BindAsync(string broadcastId, string streamId, CancellationToken ct, DirectorsPress? press = null)
    {
        var path = $"liveBroadcasts/bind?id={Uri.EscapeDataString(broadcastId)}&streamId={Uri.EscapeDataString(streamId)}&part=id,snippet,status,contentDetails";
        var json = await SendJsonAsync("liveBroadcasts.bind", HttpMethod.Post, path, null, mayRetry: true, ct, press).ConfigureAwait(false);
        return ReadBroadcast(json as JsonObject) ?? throw new YouTubeException(YouTubeFailure.Refused, "badAnswer");
    }

    /// <summary>
    /// Lets go of the broadcast's stream (liveBroadcasts.bind with no
    /// streamId, which Google's reference says removes the binding), so a
    /// stream sent on the club's key no longer starts it by itself (bug hunt 31 N4).
    /// </summary>
    public async Task<YouTubeBroadcast> UnbindAsync(string broadcastId, CancellationToken ct, DirectorsPress? press = null)
    {
        var path = $"liveBroadcasts/bind?id={Uri.EscapeDataString(broadcastId)}&part=id,snippet,status,contentDetails";
        var json = await SendJsonAsync("liveBroadcasts.bind", HttpMethod.Post, path, null, mayRetry: true, ct, press).ConfigureAwait(false);
        return ReadBroadcast(json as JsonObject) ?? throw new YouTubeException(YouTubeFailure.Refused, "badAnswer");
    }

    /// <summary>
    /// Changes a broadcast already made: who can watch and/or its start
    /// (liveBroadcasts.update, part=snippet,status). Gives back the broadcast
    /// as it was with the new privacy and start, so the parts not asked for
    /// (the bound stream, the latency) are not lost from it.
    /// WHY (1 Dec 2026, bug hunt 29 #Y1, #Y2): the club's "Who can watch"
    /// and the scheduled start only ever went to YouTube when a broadcast was
    /// made. Per Google's update page: snippet.scheduledStartTime is always
    /// required, a mutable field left out is wiped (so the title, description
    /// and end time are sent back as they were), status.privacyStatus is the
    /// only status field an update takes, and a new start must be in the
    /// future (a broadcast on air or past its start gets its own start back
    /// unchanged: YouTubeNight.UpdateStartFor, bug hunt 29 lookback).
    /// Not retried: like an insert it changes the broadcast, and the caller
    /// says plainly when it didn't take.
    /// </summary>
    public async Task<YouTubeBroadcast> UpdateBroadcastAsync(YouTubeBroadcast broadcast, string privacy, DateTime startUtc, CancellationToken ct, DirectorsPress? press = null)
    {
        var json = await SendJsonAsync("liveBroadcasts.update", HttpMethod.Put, "liveBroadcasts?part=id,snippet,status", UpdateBody(broadcast, privacy, startUtc), mayRetry: false, ct, press).ConfigureAwait(false);
        var answered = ReadBroadcast(json as JsonObject) ?? throw new YouTubeException(YouTubeFailure.Refused, "badAnswer");

        return broadcast with
        {
            PrivacyStatus = answered.PrivacyStatus.Length > 0 ? answered.PrivacyStatus : PrivacyFor(privacy),
            ScheduledStartUtc = answered.ScheduledStartUtc ?? startUtc,
        };
    }

    /// <summary>The body of UpdateBroadcastAsync: everything the two parts hold that must be kept, and the two changes.</summary>
    internal static JsonObject UpdateBody(YouTubeBroadcast broadcast, string privacy, DateTime startUtc)
    {
        var snippet = new JsonObject
        {
            ["title"] = broadcast.Title,
            ["scheduledStartTime"] = GoogleHttp.IsoUtc(startUtc),
        };

        if (broadcast.Description is { } description)
        {
            snippet["description"] = description;
        }

        if (broadcast.ScheduledEndUtc is { } end && end > startUtc)
        {
            snippet["scheduledEndTime"] = GoogleHttp.IsoUtc(end);
        }

        return new JsonObject
        {
            ["id"] = broadcast.Id,
            ["snippet"] = snippet,
            ["status"] = StatusForUpdate(broadcast, privacy),
        };
    }

    // Google's update page lists privacyStatus as the only status field an
    // update takes; the brief for bug hunt 29 read it as taking made for kids
    // too. Sent back as it is when known, so under either reading an update
    // never clears it.
    private static JsonObject StatusForUpdate(YouTubeBroadcast broadcast, string privacy)
    {
        var status = new JsonObject { ["privacyStatus"] = PrivacyFor(privacy) };

        if (broadcast.MadeForKids is { } kids)
        {
            status["selfDeclaredMadeForKids"] = kids;
        }

        return status;
    }

    /// <summary>The broadcast by id, or null when it isn't there any more.</summary>
    public async Task<YouTubeBroadcast?> GetBroadcastAsync(string broadcastId, CancellationToken ct, DirectorsPress? press = null)
    {
        var json = await GetAsync("liveBroadcasts.list", $"liveBroadcasts?part=id,snippet,status,contentDetails&id={Uri.EscapeDataString(broadcastId)}", ct, press).ConfigureAwait(false);
        return ReadBroadcast((json?["items"] as JsonArray)?.FirstOrDefault() as JsonObject);
    }

    /// <summary>
    /// This channel's broadcasts that aren't over: upcoming and active. Asked
    /// as mine=true and sorted out here, because id, mine and broadcastStatus
    /// may not be combined (to prove, S0).
    /// </summary>
    public async Task<IReadOnlyList<YouTubeBroadcast>> ListMyOpenBroadcastsAsync(CancellationToken ct, DirectorsPress? press = null)
    {
        var json = await GetAsync("liveBroadcasts.list", "liveBroadcasts?part=id,snippet,status,contentDetails&mine=true&maxResults=50", ct, press).ConfigureAwait(false);
        return (json?["items"] as JsonArray ?? new JsonArray())
            .OfType<JsonObject>()
            .Select(ReadBroadcast)
            .Where(b => b is not null && !b.IsOver)
            .Select(b => b!)
            .ToList();
    }

    /// <summary>
    /// Moves the broadcast live (stream reliability phase 2), for when YouTube
    /// is getting the picture but its auto start hasn't. The broadcast as
    /// YouTube answers, or null. Not retried: a second ask could be refused
    /// as redundant after the first worked.
    /// </summary>
    public async Task<YouTubeBroadcast?> TransitionLiveAsync(string broadcastId, CancellationToken ct, DirectorsPress? press = null)
    {
        var path = $"liveBroadcasts/transition?broadcastStatus=live&id={Uri.EscapeDataString(broadcastId)}&part=id,snippet,status,contentDetails";
        var json = await SendJsonAsync("liveBroadcasts.transition", HttpMethod.Post, path, null, mayRetry: false, ct, press).ConfigureAwait(false);
        return ReadBroadcast(json as JsonObject);
    }

    /// <summary>
    /// Ends the broadcast (S5.7). True when it is now over - including when
    /// YouTube had already ended it (enableAutoStop), which it reports as a
    /// redundant or invalid transition.
    /// </summary>
    public async Task<bool> CompleteAsync(string broadcastId, CancellationToken ct, DirectorsPress? press = null)
    {
        var path = $"liveBroadcasts/transition?broadcastStatus=complete&id={Uri.EscapeDataString(broadcastId)}&part=id,snippet,status,contentDetails";

        try
        {
            await SendJsonAsync("liveBroadcasts.transition", HttpMethod.Post, path, null, mayRetry: true, ct, press).ConfigureAwait(false);
            return true;
        }
        catch (YouTubeException ex) when (ex.Reason is "redundantTransition" or "invalidTransition" || ex.Failure == YouTubeFailure.NotFound)
        {
            var now = ex.Failure == YouTubeFailure.NotFound ? null : await GetBroadcastAsync(broadcastId, ct, press).ConfigureAwait(false);
            return now is null || now.IsOver;
        }
    }

    public async Task DeleteBroadcastAsync(string broadcastId, CancellationToken ct)
    {
        try
        {
            await SendJsonAsync("liveBroadcasts.delete", HttpMethod.Delete, $"liveBroadcasts?id={Uri.EscapeDataString(broadcastId)}", null, mayRetry: true, ct).ConfigureAwait(false);
        }
        catch (YouTubeException ex) when (ex.Failure == YouTubeFailure.NotFound)
        {
            // Already gone: that's what was wanted.
        }
    }

    // ---- Videos (S4.3, S5.15, S5.17) ----

    /// <summary>The video's embeddable, privacy and live details, or null when it isn't there.</summary>
    public async Task<YouTubeVideoStatus?> GetVideoStatusAsync(string videoId, CancellationToken ct)
    {
        var json = await GetAsync("videos.list", $"videos?part=status,liveStreamingDetails&id={Uri.EscapeDataString(videoId)}", ct).ConfigureAwait(false);

        if ((json?["items"] as JsonArray)?.FirstOrDefault() is not JsonObject item)
        {
            return null;
        }

        var status = item["status"];
        var live = item["liveStreamingDetails"];
        int? viewers = int.TryParse(GoogleHttp.Str(live?["concurrentViewers"]), out var n) ? n : null;
        var embeddable = status?["embeddable"] is JsonValue e && e.TryGetValue<bool>(out var yes) && yes;

        return new YouTubeVideoStatus(
            GoogleHttp.Str(item["id"]) ?? videoId,
            embeddable,
            GoogleHttp.Str(status?["privacyStatus"]) ?? string.Empty,
            GoogleHttp.Str(status?["uploadStatus"]) ?? string.Empty,
            GoogleHttp.Utc(live?["actualStartTime"]),
            GoogleHttp.Utc(live?["actualEndTime"]),
            viewers);
    }

    /// <summary>
    /// Rewrites the video's description (S5.15, 50 units, once a night).
    /// Fetches the snippet first and sends back its title, category, tags and
    /// languages unchanged - videos.update replaces the whole snippet, so
    /// anything left out would be wiped. False when the video isn't there.
    /// </summary>
    public async Task<bool> UpdateDescriptionAsync(string videoId, Func<string?, string> newDescription, CancellationToken ct)
    {
        var json = await GetAsync("videos.list", $"videos?part=snippet&id={Uri.EscapeDataString(videoId)}", ct).ConfigureAwait(false);

        if ((json?["items"] as JsonArray)?.FirstOrDefault() is not JsonObject item || item["snippet"] is not JsonObject snippet)
        {
            return false;
        }

        var description = newDescription(GoogleHttp.Str(snippet["description"]));

        // WHY (30 Nov 2026, bug hunt 27 L17): a description over YouTube's
        // limit was sent anyway, refused, and said as "YouTube said no.
        // Paste tonight's link by hand", the wrong advice. Not sent, and
        // said plainly. (The chapters writer trims its list to fit first:
        // YouTubeChapters.MergeWithin.)
        if (!YouTubeChapters.FitsDescription(description))
        {
            throw new YouTubeException(YouTubeFailure.Refused, "descriptionTooLong");
        }

        var body = new JsonObject
        {
            ["id"] = videoId,
            ["snippet"] = SnippetForUpdate(snippet, description),
        };

        await SendJsonAsync("videos.update", HttpMethod.Put, "videos?part=snippet", body, mayRetry: true, ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>The snippet to send back: what videos.update needs kept, with the new description.</summary>
    internal static JsonObject SnippetForUpdate(JsonObject existing, string description)
    {
        if (GoogleHttp.Str(existing["title"]) is not { Length: > 0 } || GoogleHttp.Str(existing["categoryId"]) is not { Length: > 0 })
        {
            // Sent without either, YouTube refuses the update or blanks them.
            throw new YouTubeException(YouTubeFailure.Refused, "badAnswer");
        }

        var kept = new JsonObject();

        foreach (var name in new[] { "title", "categoryId", "tags", "defaultLanguage", "defaultAudioLanguage" })
        {
            if (existing[name] is { } value)
            {
                kept[name] = value.DeepClone();
            }
        }

        kept["description"] = description;
        return kept;
    }

    // ---- Plumbing ----

    private Task<JsonNode?> GetAsync(string call, string path, CancellationToken ct, DirectorsPress? press = null) =>
        SendJsonAsync(call, HttpMethod.Get, path, null, mayRetry: true, ct, press);

    private async Task<JsonNode?> SendJsonAsync(string call, HttpMethod method, string path, JsonObject? body, bool mayRetry, CancellationToken ct, DirectorsPress? press = null)
    {
        // One fresh sign-in if YouTube says the cached one is no good: an
        // access token can expire between our check and Google's.
        for (var attempt = 0; ; attempt++)
        {
            var token = await _access.GetAccessTokenAsync(ct, press).ConfigureAwait(false);

            try
            {
                return await _http.SendAsync(call, () =>
                {
                    var request = new HttpRequestMessage(method, _base + path);
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                    if (body is not null)
                    {
                        request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
                    }

                    return request;
                }, mayRetry, ct, press).ConfigureAwait(false);
            }
            catch (YouTubeException ex) when (attempt == 0 && ex.Status == 401)
            {
                _access.ForgetAccessToken();
            }
            catch (YouTubeException ex)
            {
                // Phase 0: every refusal YouTube gives, with its reason, before the caller turns it into words.
                StreamJournal.Note(StreamJournal.RefusedLine(call, ex));
                throw;
            }
        }
    }

    internal static YouTubeBroadcast? ReadBroadcast(JsonObject? item)
    {
        if (item is null || GoogleHttp.Str(item["id"]) is not { Length: > 0 } id)
        {
            return null;
        }

        var snippet = item["snippet"];
        var status = item["status"];

        // Phase 0 (3 Dec 2026, plans/stream-reliability-plan.md): every broadcast YouTube describes goes to the flight recorder when it changed.
        var broadcast = new YouTubeBroadcast(
            id,
            GoogleHttp.Str(snippet?["title"]) ?? string.Empty,
            GoogleHttp.Str(status?["lifeCycleStatus"]) ?? string.Empty,
            GoogleHttp.Str(status?["privacyStatus"]) ?? string.Empty,
            GoogleHttp.Utc(snippet?["scheduledStartTime"]),
            GoogleHttp.Utc(snippet?["actualStartTime"]),
            GoogleHttp.Utc(snippet?["actualEndTime"]),
            GoogleHttp.Str(item["contentDetails"]?["boundStreamId"]) ?? string.Empty)
        {
            // Bug hunt 29 #Y1: read so a broadcast found again can be checked against the club's settings.
            Description = GoogleHttp.Str(snippet?["description"]),
            ScheduledEndUtc = GoogleHttp.Utc(snippet?["scheduledEndTime"]),
            MadeForKids = Flag(status?["selfDeclaredMadeForKids"]) ?? Flag(status?["madeForKids"]),
            Latency = GoogleHttp.Str(item["contentDetails"]?["latencyPreference"]) ?? string.Empty,
        };

        StreamJournal.Changed("broadcast " + id, StreamJournal.BroadcastLine(broadcast), onlyIfSeen: broadcast.IsOver);
        return broadcast;
    }

    // Google's pages show these as true/false in one place and "true"/"false" in another: either is read.
    private static bool? Flag(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<bool>(out var yes) ? yes
        : bool.TryParse(GoogleHttp.Str(node), out var said) ? said
        : null;

    internal static YouTubeStream? ReadStream(JsonObject? item)
    {
        if (item is null || GoogleHttp.Str(item["id"]) is not { Length: > 0 } id)
        {
            return null;
        }

        var ingestion = item["cdn"]?["ingestionInfo"];
        var status = item["status"];

        var stream = new YouTubeStream(
            id,
            GoogleHttp.Str(item["snippet"]?["title"]) ?? string.Empty,
            GoogleHttp.Str(ingestion?["streamName"]) ?? string.Empty,
            GoogleHttp.Str(ingestion?["rtmpsIngestionAddress"]) ?? string.Empty,
            GoogleHttp.Str(ingestion?["ingestionAddress"]) ?? string.Empty,
            GoogleHttp.Str(status?["streamStatus"]) ?? string.Empty,
            GoogleHttp.Str(status?["healthStatus"]?["status"]) ?? string.Empty);

        // Phase 0: whether YouTube is getting the picture, when it changed (the key masked).
        StreamJournal.Changed("stream " + id, StreamJournal.StreamLine(stream));
        return stream;
    }
}
