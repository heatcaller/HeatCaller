using System.Net;
using System.Text;

namespace HeatCaller.Tests;

/// <summary>
/// A pretend Google for the stream setup plan's YouTube tests (28 Nov 2026).
/// No test reaches the real Google: every request comes here, and a request
/// for any other host fails the test. Ids and secrets are made up.
/// </summary>
internal sealed class FakeGoogle : HttpMessageHandler
{
    private static readonly HashSet<string> GoogleHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "www.googleapis.com",
        "oauth2.googleapis.com",
        "accounts.google.com",
    };

    private readonly List<(Func<Sent, bool> When, Func<Sent, HttpResponseMessage> Answer, bool Once)> _rules = new();
    private readonly FakeClock _clock;

    public FakeGoogle(FakeClock clock)
    {
        _clock = clock;
    }

    internal sealed record Sent(HttpMethod Method, string Url, string Body, string? Bearer)
    {
        public string Path => new Uri(Url).AbsolutePath;
    }

    public List<Sent> Calls { get; } = new();

    /// <summary>How long each answer takes on the fake clock.</summary>
    public TimeSpan RoundTrip { get; set; } = TimeSpan.FromMilliseconds(200);

    /// <summary>Google's clock minus the laptop's, for the Date header.</summary>
    public TimeSpan GoogleAhead { get; set; } = TimeSpan.Zero;

    public FakeGoogle On(Func<Sent, bool> when, Func<Sent, HttpResponseMessage> answer, bool once = false)
    {
        _rules.Add((when, answer, once));
        return this;
    }

    public FakeGoogle On(HttpMethod method, string pathEnds, string json, HttpStatusCode status = HttpStatusCode.OK, bool once = false) =>
        On(s => s.Method == method && s.Path.EndsWith(pathEnds, StringComparison.Ordinal), _ => Json(json, status), once);

    public int Count(HttpMethod method, string pathEnds) =>
        Calls.Count(c => c.Method == method && c.Path.EndsWith(pathEnds, StringComparison.Ordinal));

    public HttpClient Client() => new(this);

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static string Error(int code, string reason, string message = "nope", string? location = null)
    {
        var where = location is null ? string.Empty : ",\"location\":\"" + location + "\"";
        return "{\"error\":{\"code\":" + code + ",\"message\":\"" + message + "\",\"errors\":[{\"reason\":\"" + reason
            + "\",\"message\":\"" + message + "\",\"domain\":\"youtube\"" + where + "}]}}";
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var uri = request.RequestUri!;

        if (!GoogleHosts.Contains(uri.Host))
        {
            throw new InvalidOperationException($"A test tried to reach {uri.Host}.");
        }

        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(ct);
        var sent = new Sent(request.Method, uri.AbsoluteUri, body, request.Headers.Authorization?.Parameter);
        Calls.Add(sent);

        var departed = _clock.Utc;
        _clock.Advance(RoundTrip);

        for (var i = 0; i < _rules.Count; i++)
        {
            var rule = _rules[i];

            if (!rule.When(sent))
            {
                continue;
            }

            if (rule.Once)
            {
                _rules.RemoveAt(i);
            }

            var answer = rule.Answer(sent);
            // Whole seconds, truncated, as Google's Date header is.
            var stamped = departed + RoundTrip / 2 + GoogleAhead;
            answer.Headers.Date = new DateTimeOffset(stamped.Ticks - stamped.Ticks % TimeSpan.TicksPerSecond, TimeSpan.Zero);
            return answer;
        }

        throw new InvalidOperationException($"No pretend answer for {request.Method} {uri.AbsolutePath}.");
    }
}

/// <summary>A wall clock and a monotonic clock that move only when told.</summary>
internal sealed class FakeClock
{
    public DateTime Utc { get; set; } = new(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc);

    public TimeSpan Mono { get; set; } = TimeSpan.FromHours(1);

    public void Advance(TimeSpan by)
    {
        Utc += by;
        Mono += by;
    }

    public GoogleHttp Http(FakeGoogle google, QuotaGuard? guard = null) =>
        new(google.Client(), guard ?? new QuotaGuard(() => 0), () => Utc, () => Mono, (wait, _) =>
        {
            Advance(wait);
            return Task.CompletedTask;
        });
}

internal sealed class FakeAccess : IYouTubeAccess
{
    public int Forgotten { get; private set; }

    public string Token { get; set; } = "fake-access-1";

    public Task<string> GetAccessTokenAsync(CancellationToken ct, DirectorsPress? press = null) => Task.FromResult(Token);

    public void ForgetAccessToken()
    {
        Forgotten++;
        Token = "fake-access-2";
    }
}

internal sealed class MemoryNightStore : IYouTubeNightStore
{
    public YouTubeNightRecord? Record { get; set; }

    public int Saves { get; private set; }

    public YouTubeNightRecord? Load() => Record is null ? null : System.Text.Json.JsonSerializer.Deserialize<YouTubeNightRecord>(System.Text.Json.JsonSerializer.Serialize(Record));

    public void Save(YouTubeNightRecord record)
    {
        Saves++;
        Record = record;
    }

    public void Clear() => Record = null;
}
