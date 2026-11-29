using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace HeatCaller;

/// <summary>
/// STREAM SETUP PLAN, the laptop's calls to the relay (28 Nov 2026,
/// plans/stream-setup-plan.md S4.5 and S4.7).
///
/// The stream heartbeat (S4.7, N13). WHY: the relay showed Watch live only
/// while this laptop's race state was under two minutes old, so a stream
/// running between rounds, or while the stream itself filled the upload,
/// lost its button on every phone. Now, every 30 s while a piece is open,
/// a few bytes say so ({pieceStartedUtc, obs}), and the relay keeps Watch
/// live while that is under 90 s old, whatever the race state. An older
/// relay answers 404: the beat goes quiet for ten minutes and nothing else
/// changes - it doesn't count as the relay being down.
///
/// Ask again now (S4.5). WHY: once the relay had refused a video four
/// times (about 82 minutes in) it waited a day to ask again, so a link the
/// director fixed in YouTube Studio stayed hidden all night. When the
/// laptop's own check (YouTubeOEmbed) passes, the app asks the relay to ask
/// YouTube at once.
/// </summary>
public sealed partial class RelayPublisher
{
    /// <summary>What the heartbeat says: the open piece's start, and whether OBS says it is streaming (null: OBS not connected).</summary>
    public readonly record struct StreamBeat(DateTime PieceStartedUtc, bool? ObsStreaming);

    /// <summary>
    /// Read on the worker thread every pass: the open piece now, or null when
    /// none is open (no heartbeat then). Set by the app; must be thread-safe.
    /// </summary>
    public Func<StreamBeat?>? StreamBeatNow { get; set; }

    internal static readonly TimeSpan StreamBeatEvery = TimeSpan.FromSeconds(30);

    /// <summary>How long the beat stays quiet after an older relay says it has no such route.</summary>
    internal static readonly TimeSpan StreamBeatOldRelayWait = TimeSpan.FromMinutes(10);

    private long _nextStreamBeatTick;

    /// <summary>The heartbeat's body for the relay (relay/src/video.ts streamBeatFrom).</summary>
    internal static string StreamBeatBody(StreamBeat beat) => JsonSerializer.Serialize(new
    {
        pieceStartedUtc = DateTime.SpecifyKind(beat.PieceStartedUtc, DateTimeKind.Utc).ToString("o", System.Globalization.CultureInfo.InvariantCulture),
        obs = beat.ObsStreaming,
    });

    /// <summary>The wait before the next beat, from the relay's answer: 404 (an older relay) waits ten minutes.</summary>
    internal static TimeSpan StreamBeatWait(int? status) => status == 404 ? StreamBeatOldRelayWait : StreamBeatEvery;

    partial void CollectStreamBeatPass(CancellationToken token)
    {
        if (!_settings.VideoEnabled || Environment.TickCount64 < _nextStreamBeatTick)
        {
            return;
        }

        StreamBeat? beat;

        try
        {
            beat = StreamBeatNow?.Invoke();
        }
        catch (Exception)
        {
            beat = null;
        }

        if (beat is not { } now)
        {
            // No piece open: nothing to send, and the first beat of the next
            // piece goes on the next pass, not up to 30 s later.
            _nextStreamBeatTick = 0;
            return;
        }

        _nextStreamBeatTick = Environment.TickCount64 + (long)StreamBeatEvery.TotalMilliseconds;
        var target = _target;

        if (!IsSafeForToken(target.Root) || string.IsNullOrEmpty(target.Token))
        {
            return;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{target.Root}/api/v1/c/{Uri.EscapeDataString(target.Club)}/video/beat")
            {
                Content = new StringContent(StreamBeatBody(now), Encoding.UTF8, "application/json"),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", target.Token);
            using var response = Send(request, token);
            _nextStreamBeatTick = Environment.TickCount64 + (long)StreamBeatWait((int)response.StatusCode).TotalMilliseconds;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Tried again on the next 30 s; the race state still keeps Watch live meanwhile.
        }
    }

    /// <summary>What the relay said to "ask again now".</summary>
    /// <param name="Asked">The relay asked YouTube (false: not set up, an older relay, asked under 20 s ago, or no answer).</param>
    /// <param name="YouTubeStatus">YouTube's answer to the relay, or null when it gave none.</param>
    /// <param name="Refused">Whether the relay now counts the video refused.</param>
    public readonly record struct VideoAskAnswer(bool Asked, int? YouTubeStatus, bool Refused);

    /// <summary>The relay's answer to video/asknow, read; Asked is false for anything else.</summary>
    internal static VideoAskAnswer ParseVideoAskAnswer(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("refused", out var refused)
                && refused.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                int? status = root.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt32(out var n) ? n : null;
                return new VideoAskAnswer(true, status, refused.GetBoolean());
            }
        }
        catch (JsonException)
        {
            // Not an answer.
        }

        return new VideoAskAnswer(false, null, false);
    }

    /// <summary>What the laptop's own check tells the relay: 200, 401, or null for couldn't ask.</summary>
    internal static int? LaptopStatusFor(YouTubeVerdict verdict) => verdict switch
    {
        YouTubeVerdict.Playable => 200,
        YouTubeVerdict.Refused => 401,
        _ => null,
    };

    /// <summary>
    /// Asks the relay to check one video with YouTube now (S4.5), telling it
    /// what the laptop's own check found - a Playable here overrules a relay
    /// that couldn't ask YouTube (S4.9). Call after YouTubeOEmbed.CheckAsync
    /// passes on a link the relay had refused (DeadVideos). Off the UI
    /// thread; never throws. The relay takes one ask per video per 20 s.
    /// On an answer, DeadVideos is brought up to date at once.
    /// </summary>
    public async Task<VideoAskAnswer> AskRelayToCheckVideoAgainAsync(string videoId, YouTubeVerdict laptopVerdict, CancellationToken cancel = default)
    {
        var target = _target;

        if (StreamTonight.VideoIdFrom(videoId) is not { } id || !IsSafeForToken(target.Root) || string.IsNullOrEmpty(target.Token))
        {
            return new VideoAskAnswer(false, null, false);
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{target.Root}/api/v1/c/{Uri.EscapeDataString(target.Club)}/video/asknow")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { id, laptop = LaptopStatusFor(laptopVerdict) }), Encoding.UTF8, "application/json"),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", target.Token);
            using var response = await SendAsync(request, cancel).ConfigureAwait(false);

            // An older relay (404) or one asked under 20 s ago (429): nothing learnt.
            if (!response.IsSuccessStatusCode)
            {
                return new VideoAskAnswer(false, null, false);
            }

            var answer = ParseVideoAskAnswer(await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false));

            if (answer.Asked)
            {
                DeadVideos = WithVideo(DeadVideos, id, answer.Refused);
            }

            return answer;
        }
        catch
        {
            return new VideoAskAnswer(false, null, false);
        }
    }

    /// <summary>The refused videos with one put in or taken out.</summary>
    internal static IReadOnlyCollection<string> WithVideo(IReadOnlyCollection<string> dead, string id, bool refused)
    {
        var next = new HashSet<string>(dead, StringComparer.Ordinal);

        if (refused)
        {
            next.Add(id);
        }
        else
        {
            next.Remove(id);
        }

        return next;
    }
}
