using System.Net;
using System.Net.Sockets;
using System.Text;

namespace HeatCaller.Tests;

/// <summary>
/// Sign in with YouTube (28 Nov 2026, stream setup plan S5.1, S5.9, S5.13,
/// S5.14) against a pretend Google. The return address is a real
/// TcpListener on 127.0.0.1, which the test plays the browser to. Every id,
/// secret and token here is made up.
/// </summary>
public sealed class StreamSetupYouTubeAuthTests : IDisposable
{
    private const string FakeSecret = "FAKE-CLIENT-SECRET";
    private const string FakeRefresh = "fake-refresh-token-1";

    private readonly TempAppData _data = new();
    private readonly FakeClock _clock = new();
    private readonly FakeGoogle _google;
    private readonly string _tokenPath;
    private readonly YouTubeClientConfig _client = new("fake-id.apps.googleusercontent.com", FakeSecret,
        YouTubeClientConfig.DefaultAuthUri, YouTubeClientConfig.DefaultTokenUri, YouTubeClientSource.File);

    public StreamSetupYouTubeAuthTests()
    {
        _google = new FakeGoogle(_clock);
        _tokenPath = Path.Combine(_data.Folder, YouTubeAuth.TokenFileName);
    }

    public void Dispose() => _data.Dispose();

    private const string ChannelJson = """
        {"items":[{"id":"UC123","snippet":{"title":"Upstate Mini Z","thumbnails":{"default":{"url":"https://yt3.test/p.jpg"}}}}]}
        """;

    private static string Tokens(string access, string? refresh = FakeRefresh) =>
        "{\"access_token\":\"" + access + "\",\"expires_in\":3599,\"token_type\":\"Bearer\",\"scope\":\"" + YouTubeAuth.Scope + "\""
        + (refresh is null ? "" : ",\"refresh_token\":\"" + refresh + "\"") + "}";

    private YouTubeAuth Auth(Func<Uri, bool> browser) => new(_client, _clock.Http(_google), _tokenPath, browser);

    // Plays the browser: sends each request to the return address and reads the answer.
    private static async Task<string> BrowserGetAsync(string redirect, string target)
    {
        var uri = new Uri(redirect);
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, uri.Port);
        var stream = tcp.GetStream();
        var request = Encoding.ASCII.GetBytes($"GET {target} HTTP/1.1\r\nHost: 127.0.0.1:{uri.Port}\r\n\r\n");
        await stream.WriteAsync(request);

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    private static Dictionary<string, string> Query(Uri url) => url.Query.TrimStart('?').Split('&')
        .Select(p => p.Split('=', 2))
        .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));

    private Func<Uri, bool> BrowserThat(params Func<Dictionary<string, string>, string>[] targets) => url =>
    {
        var query = Query(url);

        _ = Task.Run(async () =>
        {
            foreach (var target in targets)
            {
                await BrowserGetAsync(query["redirect_uri"], target(query));
            }
        });

        return true;
    };

    private async Task<YouTubeAuth> SignedInAsync()
    {
        _google.On(HttpMethod.Post, "/token", Tokens("fake-access-1"), once: true);
        _google.On(HttpMethod.Get, "/channels", ChannelJson);
        var auth = Auth(BrowserThat(q => $"/?state={q["state"]}&code=fake-code"));
        await auth.SignInAsync(chooseAccount: false, CancellationToken.None);
        return auth;
    }

    [Fact]
    public async Task Signing_in_returns_the_channel_and_keeps_the_token_sealed()
    {
        Uri? opened = null;
        _google.On(HttpMethod.Post, "/token", Tokens("fake-access-1"));
        _google.On(HttpMethod.Get, "/channels", ChannelJson);

        var browser = BrowserThat(
            _ => "/favicon.ico",
            q => $"/?state=not-ours&code=stolen-code",
            q => $"/?state={Uri.EscapeDataString(q["state"])}&code=fake-code&scope=x");

        var auth = Auth(url =>
        {
            opened = url;
            return browser(url);
        });

        var channel = await auth.SignInAsync(chooseAccount: false, CancellationToken.None);

        Assert.Equal("Upstate Mini Z", channel.Title);
        Assert.Equal("UC123", channel.Id);
        Assert.Equal("https://yt3.test/p.jpg", channel.ThumbnailUrl);

        // The return address is 127.0.0.1 with a port, never "localhost" or "+".
        var redirect = Query(opened!)["redirect_uri"];
        Assert.Matches(@"^http://127\.0\.0\.1:\d+/$", redirect);

        // The code swap: only the right request's code, with the PKCE verifier.
        var swap = _google.Calls.First(c => c.Method == HttpMethod.Post);
        var form = swap.Body.Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
        Assert.Equal("fake-code", form["code"]);
        Assert.Equal("authorization_code", form["grant_type"]);
        Assert.Equal(redirect, form["redirect_uri"]);
        Assert.Equal(Query(opened!)["code_challenge"], YouTubeAuth.ChallengeFor(form["code_verifier"]));

        // Kept, sealed: neither the token nor the channel name in plain text.
        var onDisk = File.ReadAllText(_tokenPath);
        Assert.DoesNotContain(FakeRefresh, onDisk);
        Assert.DoesNotContain("Upstate", onDisk);
        Assert.StartsWith("dpapi2:", onDisk);

        Assert.True(auth.IsSignedIn);
        Assert.Equal("Upstate Mini Z", auth.SignedIn!.ChannelTitle);
        Assert.Equal(Environment.MachineName, auth.SignedIn.Laptop);

        // A new YouTubeAuth (a restart) still knows.
        Assert.True(Auth(_ => false).IsSignedIn);
    }

    [Fact]
    public async Task No_secret_or_token_ever_goes_in_an_address()
    {
        var auth = await SignedInAsync();
        _google.On(HttpMethod.Post, "/revoke", "{}");
        await auth.SignOutAsync(CancellationToken.None);

        Assert.All(_google.Calls, c =>
        {
            Assert.DoesNotContain(FakeSecret, c.Url);
            Assert.DoesNotContain(FakeRefresh, c.Url);
            Assert.DoesNotContain("fake-access-1", c.Url);
        });
    }

    [Fact]
    public async Task A_spare_connection_that_sends_nothing_does_not_hold_up_the_sign_in()
    {
        _google.On(HttpMethod.Post, "/token", Tokens("fake-access-1"));
        _google.On(HttpMethod.Get, "/channels", ChannelJson);
        using var idle = new TcpClient();

        var auth = Auth(url =>
        {
            var query = Query(url);
            var port = new Uri(query["redirect_uri"]).Port;

            _ = Task.Run(async () =>
            {
                // A browser's preconnect: opened first, nothing ever sent.
                await idle.ConnectAsync(IPAddress.Loopback, port);
                await Task.Delay(100);
                await BrowserGetAsync(query["redirect_uri"], $"/?state={query["state"]}&code=fake-code");
            });

            return true;
        });

        var signIn = auth.SignInAsync(false, CancellationToken.None, TimeSpan.FromSeconds(30));
        var first = await Task.WhenAny(signIn, Task.Delay(TimeSpan.FromSeconds(5)));

        Assert.Same(signIn, first);
        Assert.Equal("UC123", (await signIn).Id);
    }

    [Fact]
    public async Task A_switch_that_fails_half_way_keeps_the_old_channel_and_its_token()
    {
        _google.On(HttpMethod.Post, "/token", Tokens("fake-access-1"), once: true);
        _google.On(HttpMethod.Get, "/channels", ChannelJson, once: true);
        var auth = Auth(BrowserThat(q => $"/?state={q["state"]}&code=fake-code"));
        await auth.SignInAsync(chooseAccount: false, CancellationToken.None);
        _google.On(HttpMethod.Post, "/token", Tokens("fake-access-NEW", "fake-refresh-NEW"), once: true);

        // The new account's channel can't be read: the switch fails.
        _google.On(s => s.Bearer == "fake-access-NEW", _ => FakeGoogle.Json(FakeGoogle.Error(403, "forbidden"), HttpStatusCode.Forbidden));
        await Assert.ThrowsAsync<YouTubeException>(() => auth.SignInAsync(chooseAccount: true, CancellationToken.None));

        Assert.Equal("Upstate Mini Z", auth.SignedIn!.ChannelTitle);

        // Calls still go out as the old account, never the half-switched one.
        Assert.Equal("fake-access-1", await auth.GetAccessTokenAsync(CancellationToken.None));
        auth.ForgetAccessToken();
        _google.On(s => s.Method == HttpMethod.Post && s.Body.Contains("refresh_token=" + FakeRefresh), _ => FakeGoogle.Json(Tokens("fake-access-OLD2", refresh: null)));
        Assert.Equal("fake-access-OLD2", await auth.GetAccessTokenAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Cancelling_in_the_browser_says_so()
    {
        var auth = Auth(BrowserThat(q => $"/?state={q["state"]}&error=access_denied"));

        var ex = await Assert.ThrowsAsync<YouTubeException>(() => auth.SignInAsync(false, CancellationToken.None));

        Assert.Equal(YouTubeWords.SignInCancelled, ex.Message);
        Assert.False(auth.IsSignedIn);
        Assert.Empty(_google.Calls);
    }

    [Fact]
    public async Task A_browser_that_never_comes_back_times_out_in_plain_words()
    {
        var auth = Auth(_ => true);

        var ex = await Assert.ThrowsAsync<YouTubeException>(() => auth.SignInAsync(false, CancellationToken.None, TimeSpan.FromMilliseconds(300)));

        Assert.Equal(YouTubeWords.SignInTimedOut, ex.Message);
    }

    [Fact]
    public async Task No_refresh_token_back_is_not_a_sign_in()
    {
        _google.On(HttpMethod.Post, "/token", Tokens("fake-access-1", refresh: null));
        var auth = Auth(BrowserThat(q => $"/?state={q["state"]}&code=fake-code"));

        await Assert.ThrowsAsync<YouTubeException>(() => auth.SignInAsync(false, CancellationToken.None));

        Assert.False(auth.IsSignedIn);
    }

    [Fact]
    public async Task The_access_token_is_reused_until_it_nearly_expires_then_refreshed()
    {
        var auth = await SignedInAsync();
        _google.On(HttpMethod.Post, "/token", Tokens("fake-access-2", refresh: null));

        Assert.Equal("fake-access-1", await auth.GetAccessTokenAsync(CancellationToken.None));

        _clock.Advance(TimeSpan.FromMinutes(59));
        Assert.Equal("fake-access-2", await auth.GetAccessTokenAsync(CancellationToken.None));

        var refresh = _google.Calls.Last(c => c.Method == HttpMethod.Post);
        Assert.Contains("grant_type=refresh_token", refresh.Body);
        Assert.Contains("refresh_token=" + FakeRefresh, refresh.Body);

        // A refresh with no new refresh token keeps the old one.
        Assert.True(auth.IsSignedIn);
    }

    [Fact]
    public async Task A_dropped_refresh_token_signs_the_laptop_out_and_says_sign_in_again()
    {
        var auth = await SignedInAsync();
        _google.On(HttpMethod.Post, "/token", "{\"error\":\"invalid_grant\",\"error_description\":\"Token has been expired or revoked.\"}", HttpStatusCode.BadRequest);
        auth.ForgetAccessToken();

        var ex = await Assert.ThrowsAsync<YouTubeException>(() => auth.GetAccessTokenAsync(CancellationToken.None));

        Assert.Equal(YouTubeFailure.SignInAgain, ex.Failure);
        Assert.Equal(YouTubeWords.SignInAgain, ex.Message);
        Assert.False(auth.IsSignedIn);
        Assert.False(File.Exists(_tokenPath));
    }

    [Fact]
    public async Task Signing_out_deletes_the_token_even_when_google_cannot_be_reached()
    {
        var auth = await SignedInAsync();
        _google.On(HttpMethod.Post, "/revoke", FakeGoogle.Error(503, "backendError"), HttpStatusCode.ServiceUnavailable);

        await auth.SignOutAsync(CancellationToken.None);

        Assert.False(auth.IsSignedIn);
        Assert.False(File.Exists(_tokenPath));

        var revoke = _google.Calls.Single(c => c.Path == "/revoke");
        Assert.Equal("https://oauth2.googleapis.com/revoke", revoke.Url);
        Assert.Equal("token=" + FakeRefresh, revoke.Body);

        await Assert.ThrowsAsync<YouTubeException>(() => auth.GetAccessTokenAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_token_sealed_by_another_windows_user_counts_as_signed_out()
    {
        File.WriteAllText(_tokenPath, "dpapi2:" + Convert.ToBase64String(new byte[64]));

        Assert.False(Auth(_ => false).IsSignedIn);
        await Assert.ThrowsAsync<YouTubeException>(() => Auth(_ => false).GetAccessTokenAsync(CancellationToken.None));
    }

    [Fact]
    public void A_sign_in_from_another_laptop_is_told_apart()
    {
        var who = new YouTubeSignedIn("UC1", "Club", "", "TRACK-LAPTOP", DateTime.UtcNow);

        Assert.True(who.FromOtherLaptop("STANDBY-PC"));
        Assert.False(who.FromOtherLaptop("track-laptop"));
    }
}
