using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HeatCaller;

/// <summary>How a YouTube or Google sign-in call failed, for what the caller does next.</summary>
internal enum YouTubeFailure
{
    /// <summary>The day's quota is gone: fall back to Tier 1 for the night.</summary>
    Quota,

    /// <summary>Worth trying again later: no answer, a timeout, a 5xx, a rate limit.</summary>
    TryLater,

    /// <summary>The sign-in has expired or been taken back: sign in again.</summary>
    SignInAgain,

    /// <summary>YouTube said no for a reason trying again won't fix.</summary>
    Refused,

    /// <summary>What was asked for isn't there (a broadcast deleted in YouTube Studio).</summary>
    NotFound,

    /// <summary>Sign in with YouTube isn't set up on this laptop.</summary>
    NotSetUp,
}

/// <summary>
/// A YouTube or Google sign-in call that didn't work (28 Nov 2026, stream
/// setup plan S5.8). Message is the plain sentence for the Stream page
/// (YouTubeWords); Reason is Google's own code, for the tests and the log.
/// Never carries a request or response body: those can hold the client
/// secret, a token or the stream key.
/// </summary>
internal sealed class YouTubeException : Exception
{
    public YouTubeException(YouTubeFailure failure, string reason, int? status = null, bool timedOut = false)
        : base(YouTubeWords.For(reason))
    {
        Failure = failure;
        Reason = reason;
        Status = status;
        TimedOut = timedOut;
    }

    public YouTubeFailure Failure { get; }

    /// <summary>Google's reason ("quotaExceeded", "invalid_grant"), or HeatCaller's own ("timeout", "network").</summary>
    public string Reason { get; }

    public int? Status { get; }

    /// <summary>
    /// The call may or may not have reached Google: a timeout, not a refusal.
    /// For an insert that means a broadcast may exist (S5.12).
    /// </summary>
    public bool TimedOut { get; }

    /// <summary>For a refusal: Google's location and message, which name a refused field. Never shown to anyone.</summary>
    internal string Where { get; init; } = string.Empty;
}

/// <summary>
/// One press of Go live or Stop by the director (30 Nov 2026, bug hunt 26
/// #19). Handed down to GoogleHttp.SendAsync so the first send of each call
/// name in that press goes out even while the name is backing off after an
/// outage (QuotaGuard.MayForAPress). Make a new one for each press; never
/// keep one, and never make one for anything HeatCaller does by itself.
/// </summary>
internal sealed class DirectorsPress
{
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);

    /// <summary>True the first time <paramref name="call"/> asks in this press.</summary>
    internal bool Take(string call)
    {
        lock (_used)
        {
            return _used.Add(call);
        }
    }
}

/// <summary>
/// THE ONE WAY HEATCALLER TALKS TO GOOGLE (28 Nov 2026, stream setup plan
/// S5.11, S5.12, N1, N3).
///
/// WHY one place: every YouTube and sign-in call goes through QuotaGuard
/// (backoff, three retries a minute, the quota latch), reads Google's
/// errors the same way, tells a timeout from the director cancelling, and
/// measures the laptop's clock against Google's from each answer's Date
/// header - which YouTubeNight needs to turn actualStartTime (Google's
/// clock) into the laptop's clock the green flags are stamped on (N1).
///
/// The HttpClient is injected so tests hand it a fake handler and no test
/// ever reaches Google.
/// </summary>
internal sealed class GoogleHttp
{
    /// <summary>Longer than this to wait for a backed-off call, and it is left for the caller's next turn.</summary>
    internal static readonly TimeSpan LongestInlineWait = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http;
    private readonly Func<DateTime> _utcNow;
    private readonly Func<TimeSpan> _monotonic;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly object _clockGate = new();
    private TimeSpan? _offset;
    private TimeSpan _offsetRoundTrip = TimeSpan.MaxValue;
    private TimeSpan _offsetMeasuredAt;

    public GoogleHttp(
        HttpClient http,
        QuotaGuard? guard = null,
        Func<DateTime>? utcNow = null,
        Func<TimeSpan>? monotonic = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _http = http;
        Guard = guard ?? new QuotaGuard();
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        var watch = Stopwatch.StartNew();
        _monotonic = monotonic ?? (() => watch.Elapsed);
        _delay = delay ?? ((wait, ct) => Task.Delay(wait, ct));
    }

    public QuotaGuard Guard { get; }

    /// <summary>The laptop's wall clock (UTC), as injected.</summary>
    internal DateTime UtcNow => _utcNow();

    /// <summary>The monotonic clock, as injected.</summary>
    internal TimeSpan Monotonic => _monotonic();

    /// <summary>
    /// Google's clock minus the laptop's (N1), or null before any answer
    /// carried a Date header. Positive: Google is ahead. A laptop time is
    /// googleTime - offset; see ToLaptopUtc.
    /// </summary>
    public TimeSpan? GoogleClockOffset
    {
        get
        {
            lock (_clockGate)
            {
                return _offset;
            }
        }
    }

    /// <summary>A time on Google's clock, on the laptop's clock (unchanged when no offset is known yet).</summary>
    public DateTime ToLaptopUtc(DateTime googleUtc) => googleUtc - (GoogleClockOffset ?? TimeSpan.Zero);

    /// <summary>
    /// The offset one answer gives: Google stamped <paramref name="date"/>
    /// somewhere in the round trip, taken as its middle. The Date header is
    /// whole seconds, truncated, so the true stamp is up to a second later:
    /// half a second is added so the estimate is centred, not always early.
    /// </summary>
    internal static TimeSpan OffsetFrom(DateTimeOffset date, DateTime sentUtc, TimeSpan roundTrip)
    {
        var googleAtMiddle = date.UtcDateTime + TimeSpan.FromMilliseconds(500);
        var laptopAtMiddle = sentUtc + roundTrip / 2;
        return googleAtMiddle - laptopAtMiddle;
    }

    /// <summary>
    /// Sends one call. <paramref name="mayRetry"/>: a call that's safe to
    /// repeat (a read, a bind, a transition) is retried after errors worth
    /// retrying, within QuotaGuard's limits. Never set for an insert: a
    /// retried insert can make two broadcasts (S5.12).
    /// Returns the answer's JSON, or null for an empty answer.
    /// </summary>
    /// <param name="press">
    /// A director's own press (Go live, Stop), or null for anything HeatCaller
    /// does by itself: the first send of each call name in the press goes out
    /// even while that name is backing off (bug hunt 26 #19).
    /// </param>
    public async Task<JsonNode?> SendAsync(string call, Func<HttpRequestMessage> make, bool mayRetry, CancellationToken ct, DirectorsPress? press = null)
    {
        YouTubeException? last = null;
        var sent = false;

        for (var attempt = 0; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            var now = _monotonic();
            var verdict = Guard.May(call, now);

            // WHY (30 Nov 2026, bug hunt 26 #19): see QuotaGuard.MayForAPress.
            // Only before anything has been sent here, so a call that then
            // fails is retried under the usual rules, and only once for each
            // call name in one press.
            if (!sent && verdict is QuotaVerdict.Wait or QuotaVerdict.TooManyRetries && press is not null && press.Take(call))
            {
                verdict = Guard.MayForAPress(call, now);
            }

            switch (verdict)
            {
                case QuotaVerdict.QuotaGone:
                    throw new YouTubeException(YouTubeFailure.Quota, "quotaExceeded");

                case QuotaVerdict.TooManyRetries:
                    // WHY (30 Nov 2026, bug hunt 26 #19): with nothing sent
                    // this said "rateLimitExceeded", so the page read "YouTube
                    // asked HeatCaller to slow down" when the wait was
                    // HeatCaller's own. Its own reason, with true words.
                    throw last ?? new YouTubeException(YouTubeFailure.TryLater, "waitingToAskAgain");

                case QuotaVerdict.Wait:
                    var wait = Guard.WaitUntil(call) - _monotonic();

                    if ((attempt > 0 && !mayRetry) || wait > LongestInlineWait)
                    {
                        throw last ?? new YouTubeException(YouTubeFailure.TryLater, "waitingToAskAgain");
                    }

                    await _delay(wait, ct).ConfigureAwait(false);
                    attempt--;
                    continue;
            }

            sent = true;

            try
            {
                return await SendOnceAsync(call, make, ct).ConfigureAwait(false);
            }
            catch (YouTubeException ex) when (ex.Failure == YouTubeFailure.TryLater)
            {
                Guard.Failed(call, _monotonic());
                last = ex;

                if (!mayRetry || attempt >= QuotaGuard.MostRetriesAMinute)
                {
                    throw;
                }
            }
        }
    }

    private async Task<JsonNode?> SendOnceAsync(string call, Func<HttpRequestMessage> make, CancellationToken ct)
    {
        using var request = make();
        var sentUtc = _utcNow();
        var sentAt = _monotonic();
        HttpResponseMessage response;

        try
        {
            response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            // HttpClient's own timeout, not the director cancelling.
            throw new YouTubeException(YouTubeFailure.TryLater, "timeout", timedOut: true);
        }
        catch (HttpRequestException)
        {
            throw new YouTubeException(YouTubeFailure.TryLater, "network", timedOut: true);
        }

        using (response)
        {
            Measure(response, sentUtc, _monotonic() - sentAt);

            var text = response.Content is null ? string.Empty : await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var status = (int)response.StatusCode;

            if (response.IsSuccessStatusCode)
            {
                Guard.Succeeded(call);
                return string.IsNullOrWhiteSpace(text) ? null : ParseOrNull(text);
            }

            var (reason, _, _) = ReadError(text);
            reason ??= status switch
            {
                401 => "unauthorized",
                403 => "forbidden",
                404 => "notFound",
                429 => "rateLimitExceeded",
                >= 500 => "serverError",
                _ => "badRequest",
            };

            if (QuotaGuard.IsQuotaGone(reason))
            {
                Guard.QuotaUsedUp();
                throw new YouTubeException(YouTubeFailure.Quota, reason, status);
            }

            if (QuotaGuard.IsRateLimit(reason) || status == 429 || status >= 500 || reason == "backendError")
            {
                throw new YouTubeException(YouTubeFailure.TryLater, reason, status);
            }

            if (reason is "invalid_grant" or "unauthorized_client" || status == 401)
            {
                throw new YouTubeException(YouTubeFailure.SignInAgain, reason, status);
            }

            if (status == 404 || reason.EndsWith("NotFound", StringComparison.Ordinal))
            {
                throw new YouTubeException(YouTubeFailure.NotFound, reason, status);
            }

            throw new YouTubeException(YouTubeFailure.Refused, reason, status) { Where = WhereOf(text) };
        }
    }

    // Google's "location"/"message" for a refused field, kept apart from the
    // exception's message (which is the plain sentence). Only the field name
    // matters, for BroadcastInsert's retry-without (S0.2).
    private static string WhereOf(string text)
    {
        var (_, message, location) = ReadError(text);
        return $"{location} {message}".Trim();
    }

    /// <summary>
    /// Google's reason, message and location from an error answer. YouTube
    /// gives {"error":{"code":403,"message":..,"errors":[{"reason":..,
    /// "location":..}]}}; the sign-in addresses give {"error":"invalid_grant",
    /// "error_description":..}. Nulls when it is neither.
    /// </summary>
    internal static (string? Reason, string? Message, string? Location) ReadError(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || ParseOrNull(text) is not JsonObject root)
        {
            return (null, null, null);
        }

        var error = root["error"];

        if (error is JsonValue plain && plain.TryGetValue<string>(out var oauthReason))
        {
            return (oauthReason, Str(root["error_description"]), null);
        }

        if (error is not JsonObject api)
        {
            return (null, null, null);
        }

        var first = (api["errors"] as JsonArray)?.FirstOrDefault() as JsonObject;
        var reason = Str(first?["reason"]);

        // Newer Google answers put the reason under details[].reason instead.
        if (reason is null && api["details"] is JsonArray details)
        {
            reason = details.OfType<JsonObject>().Select(d => Str(d["reason"])).FirstOrDefault(r => r is not null);
        }

        return (reason, Str(api["message"]) ?? Str(first?["message"]), Str(first?["location"]));
    }

    private void Measure(HttpResponseMessage response, DateTime sentUtc, TimeSpan roundTrip)
    {
        if (response.Headers.Date is not { } date)
        {
            return;
        }

        var offset = OffsetFrom(date, sentUtc, roundTrip);
        var now = _monotonic();

        lock (_clockGate)
        {
            // The answer with the shortest round trip says the most. But a
            // measurement over ten minutes old gives way to a new one,
            // because Windows can step the wall clock mid-night when it
            // syncs (N1), and an old offset would then be wrong.
            if (_offset is null || roundTrip <= _offsetRoundTrip || now - _offsetMeasuredAt > TimeSpan.FromMinutes(10))
            {
                _offset = offset;
                _offsetRoundTrip = roundTrip;
                _offsetMeasuredAt = now;
            }
        }
    }

    internal static JsonNode? ParseOrNull(string text)
    {
        try
        {
            return JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static string? Str(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    internal static DateTime? Utc(JsonNode? node) =>
        Str(node) is { } text && DateTime.TryParse(text, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var when)
            ? when
            : null;

    internal static string IsoUtc(DateTime utc) =>
        utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    internal static HttpRequestMessage Form(string address, IEnumerable<KeyValuePair<string, string>> fields) =>
        new(HttpMethod.Post, address) { Content = new FormUrlEncodedContent(fields) };

    internal static bool IsStatus(YouTubeException ex, HttpStatusCode status) => ex.Status == (int)status;
}
