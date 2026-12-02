using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HeatCaller;

/// <summary>
/// SIGN IN WITH YOUTUBE (28 Nov 2026, stream setup plan S5.1, S5.9, S5.13,
/// S5.14, network review N9 and N10).
///
/// WHY each piece:
///   - Google's desktop flow: the system browser opens Google's own page,
///     which returns to http://127.0.0.1:&lt;port&gt;/ with a code. HeatCaller
///     never sees the password.
///   - PKCE S256 and a random state, so a code caught on the way can't be
///     used, and a stray request can't sign the laptop in to someone else.
///   - The return address is a bare TcpListener on 127.0.0.1 with a random
///     port (N10). HttpListener with "+" would need a URL reservation and an
///     admin prompt; "localhost" can resolve to ::1 first.
///   - One scope, youtube.force-ssl: everything S5 does, nothing more.
///   - The refresh token is kept on this laptop only, sealed with DPAPI for
///     this Windows user (SecretBox), never sent to the relay. A new laptop
///     or a new Windows user needs a fresh sign-in (N9).
///   - invalid_grant (Google dropped the token - it keeps only so many per
///     account, and a Testing-status project's expire after about a week)
///     deletes the local token and says "Sign in to YouTube again".
///   - Sign out deletes the local token even if Google can't be reached to
///     revoke it, so a new director never inherits the old one's channel.
/// </summary>
internal sealed class YouTubeAuth : IYouTubeAccess
{
    internal const string Scope = "https://www.googleapis.com/auth/youtube.force-ssl";
    internal const string RevokeAddress = "https://oauth2.googleapis.com/revoke";
    internal const string TokenFileName = "youtube-sign-in.dat";

    /// <summary>How long the browser has to come back before the sign-in gives up.</summary>
    internal static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(5);

    private readonly YouTubeClientConfig _client;
    private readonly GoogleHttp _http;
    private readonly string _tokenPath;
    private readonly Func<Uri, bool> _openBrowser;
    private readonly object _gate = new();
    private string? _accessToken;
    private DateTime _accessTokenExpiresUtc;

    /// <param name="tokenPath">Where the sealed refresh token is kept; DefaultTokenPath in the app.</param>
    /// <param name="openBrowser">Opens the system browser at a page; false when it couldn't. The shell when null.</param>
    public YouTubeAuth(YouTubeClientConfig client, GoogleHttp http, string tokenPath, Func<Uri, bool>? openBrowser = null)
    {
        _client = client;
        _http = http;
        _tokenPath = tokenPath;
        _openBrowser = openBrowser ?? OpenInShell;
    }

    /// <summary>The token file's usual place, under the app's data folder, read at call time.</summary>
    internal static string DefaultTokenPath => Path.Combine(AppPaths.Root, TokenFileName);

    public GoogleHttp Http => _http;

    /// <summary>
    /// What this laptop holds: whose channel, which laptop signed in and when.
    /// Null when signed out, or when the token can't be opened here (another
    /// Windows user or PC - N9). Never includes the token itself.
    /// </summary>
    public YouTubeSignedIn? SignedIn => ReadSaved()?.Who;

    public bool IsSignedIn => SignedIn is not null;

    /// <summary>
    /// Raised when Google refused the saved sign-in (invalid_grant) and it was
    /// deleted from this laptop: nobody is signed in any more (bug hunt 27
    /// M6). On whatever thread the call ran on. Carries nothing secret.
    /// </summary>
    public event Action? SignInLost;

    // ---- Signing in ----

    /// <summary>
    /// The whole sign-in: listens on 127.0.0.1, opens the browser, waits for
    /// Google to come back, swaps the code for tokens, keeps the refresh
    /// token sealed, and returns the channel. <paramref name="chooseAccount"/>
    /// is Switch channel: Google asks which account (or Brand Account) to use.
    /// </summary>
    /// <param name="mayTake">
    /// Asked once the new channel is known and before anything is saved:
    /// false keeps the sign-in this laptop had and throws "signInWhileStreaming"
    /// (bug hunt 27 L15). Null takes any channel.
    /// </param>
    public async Task<YouTubeChannel> SignInAsync(bool chooseAccount, CancellationToken ct, TimeSpan? timeout = null, Func<YouTubeChannel, bool>? mayTake = null)
    {
        var verifier = NewVerifier();
        var state = NewState();

        using var callback = LoopbackCallback.Start();
        var redirect = callback.RedirectUri;
        var url = BuildAuthUrl(_client, redirect, state, ChallengeFor(verifier), chooseAccount);

        if (!_openBrowser(url))
        {
            throw new YouTubeException(YouTubeFailure.Refused, "browserDidNotOpen");
        }

        var code = await callback.WaitForCodeAsync(state, timeout ?? SignInTimeout, ct).ConfigureAwait(false);
        var tokens = await TokenCallAsync(new Dictionary<string, string>
        {
            ["code"] = code,
            ["client_id"] = _client.ClientId,
            ["client_secret"] = _client.ClientSecret,
            ["redirect_uri"] = redirect,
            ["grant_type"] = "authorization_code",
            ["code_verifier"] = verifier,
        }, mayRetry: false, ct).ConfigureAwait(false);

        var refresh = GoogleHttp.Str(tokens["refresh_token"]);

        if (string.IsNullOrEmpty(refresh))
        {
            // prompt=consent should always bring one (to prove, S0). Without
            // it this laptop would be signed out within the hour.
            throw new YouTubeException(YouTubeFailure.SignInAgain, "noRefreshToken");
        }

        // The channel is asked with the new token alone, and the new token
        // only becomes this laptop's once the sign-in is saved. Cached first,
        // a Switch channel that failed half-way would leave the page naming
        // the old channel while calls went out as the new account (S5.9).
        var access = GoogleHttp.Str(tokens["access_token"]) ?? throw new YouTubeException(YouTubeFailure.Refused, "badAnswer");
        var channel = await new YouTubeLive(_http, new JustThisToken(access)).GetMyChannelAsync(ct).ConfigureAwait(false);

        // WHY (30 Nov 2026, bug hunt 27 L15): a sign-in that finished after
        // Go live had started was saved whatever the channel, and the page
        // then dropped tonight's night. Asked here, before the save, so a
        // refused one leaves the old sign-in exactly as it was.
        if (mayTake is not null && !mayTake(channel))
        {
            throw new YouTubeException(YouTubeFailure.Refused, "signInWhileStreaming");
        }

        Save(new SavedSignIn
        {
            RefreshToken = refresh,
            ChannelId = channel.Id,
            ChannelTitle = channel.Title,
            ChannelPicture = channel.ThumbnailUrl,
            Laptop = Environment.MachineName,
            SignedInUtc = _http.UtcNow,
        });

        KeepAccessToken(tokens);
        return channel;
    }

    private sealed class JustThisToken : IYouTubeAccess
    {
        private readonly string _token;

        public JustThisToken(string token)
        {
            _token = token;
        }

        public Task<string> GetAccessTokenAsync(CancellationToken ct, DirectorsPress? press = null) => Task.FromResult(_token);

        public void ForgetAccessToken()
        {
        }
    }

    /// <summary>
    /// Google's sign-in page address. prompt=consent so a refresh token always
    /// comes back, even for an account that said yes before; select_account
    /// as well for Switch channel.
    /// </summary>
    internal static Uri BuildAuthUrl(YouTubeClientConfig client, string redirectUri, string state, string challenge, bool chooseAccount)
    {
        var query = new[]
        {
            ("response_type", "code"),
            ("client_id", client.ClientId),
            ("redirect_uri", redirectUri),
            ("scope", Scope),
            ("state", state),
            ("code_challenge", challenge),
            ("code_challenge_method", "S256"),
            ("access_type", "offline"),
            ("prompt", chooseAccount ? "select_account consent" : "consent"),
        };

        var text = string.Join("&", query.Select(q => $"{q.Item1}={Uri.EscapeDataString(q.Item2)}"));
        var separator = client.AuthUri.Contains('?') ? "&" : "?";
        return new Uri(client.AuthUri + separator + text);
    }

    /// <summary>A PKCE code verifier: 32 random bytes, base64url (43 characters, RFC 7636).</summary>
    internal static string NewVerifier() => Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>The S256 challenge for a verifier: base64url(SHA-256(verifier)).</summary>
    internal static string ChallengeFor(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    internal static string NewState() => Base64Url(RandomNumberGenerator.GetBytes(24));

    internal static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    // ---- Access tokens ----

    /// <summary>A current access token: the cached one, or a fresh one from the refresh token.</summary>
    public async Task<string> GetAccessTokenAsync(CancellationToken ct, DirectorsPress? press = null)
    {
        // WHY (1 Dec 2026, bug hunt 29 #Y5): a refresh that was out while a
        // Switch channel finished kept the old channel's token (and, if
        // Google sent a new refresh token, saved the old channel back over
        // the new sign-in). Go live then made tonight's broadcast on the old
        // channel while the card named the new one. Only the invalid_grant
        // path asked whether the sign-in was still the saved one. Now the
        // answer is only kept while it is; otherwise it is thrown away and
        // the token asked for again, from what is saved now.
        for (var round = 1; ; round++)
        {
            if (await TryRefreshAsync(ct, press).ConfigureAwait(false) is { } access)
            {
                return access;
            }

            if (round >= MostRefreshRounds)
            {
                throw new YouTubeException(YouTubeFailure.TryLater, "signInChanged");
            }
        }
    }

    /// <summary>How many times a refresh is asked when the sign-in keeps changing under it (bug hunt 29 #Y5).</summary>
    internal const int MostRefreshRounds = 3;

    /// <summary>
    /// Pure: a refresh's answer belongs to this laptop's sign-in only when the
    /// refresh token it was asked with is still the saved one (bug hunt 29 #Y5).
    /// </summary>
    internal static bool StillTheSavedSignIn(string? savedNow, string askedWith) =>
        savedNow is { Length: > 0 } && string.Equals(savedNow, askedWith, StringComparison.Ordinal);

    /// <summary>
    /// Whether Google's refusal of a refresh means the saved sign-in can
    /// never work again, so it is deleted and the page signed out (bug hunt
    /// 27 M6): dropped by Google (invalid_grant), or made for other sign-in
    /// details than the ones saved under Advanced now (unauthorized_client).
    /// Pure.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 31 N3): only invalid_grant signed out. A
    /// club that saved its own Google sign-in details (or cleared them)
    /// while signed in kept a sign-in Google refuses for the new details:
    /// the card still said "Signed in as ...", Sign in with YouTube stayed
    /// hidden, and every Go live said "Sign in to YouTube again".
    /// </remarks>
    internal static bool RefusalDropsTheSignIn(string reason) => reason is "invalid_grant" or "unauthorized_client";

    // A current access token, or null when the sign-in changed while Google was asked.
    private async Task<string?> TryRefreshAsync(CancellationToken ct, DirectorsPress? press)
    {
        lock (_gate)
        {
            if (_accessToken is not null && _http.UtcNow < _accessTokenExpiresUtc)
            {
                return _accessToken;
            }
        }

        var saved = ReadSaved() ?? throw new YouTubeException(YouTubeFailure.SignInAgain, "invalid_grant");
        JsonObject tokens;

        try
        {
            tokens = await TokenCallAsync(new Dictionary<string, string>
            {
                ["client_id"] = _client.ClientId,
                ["client_secret"] = _client.ClientSecret,
                ["refresh_token"] = saved.RefreshToken,
                ["grant_type"] = "refresh_token",
            }, mayRetry: true, ct, press).ConfigureAwait(false);
        }
        catch (YouTubeException ex) when (RefusalDropsTheSignIn(ex.Reason))
        {
            // Google has dropped it: keeping it would only fail again.
            // WHY (30 Nov 2026, bug hunt 27 M6): deleted only if it is still
            // the one Google refused. A Sign in with YouTube that finished
            // while this call was out has saved a new one, which must stay.
            if (ReadSaved()?.RefreshToken == saved.RefreshToken)
            {
                DeleteSaved();
                ForgetAccessToken();

                // WHY (30 Nov 2026, bug hunt 27 M6): the saved sign-in was
                // deleted and nothing told the page, which kept its own
                // "signed in": the card said "Signed in as ...", Sign in with
                // YouTube stayed hidden, and every Go live after refused with
                // "Sign in to YouTube again" instead of falling back to
                // pasting the link. Whoever shows the sign-in hears it here.
                SignInLost?.Invoke();
            }

            throw;
        }

        // Bug hunt 29 #Y5: a Sign in with YouTube finished while this was
        // out. Its token is the one to use; this answer is the old channel's.
        if (!StillTheSavedSignIn(ReadSaved()?.RefreshToken, saved.RefreshToken))
        {
            return null;
        }

        // A refresh answer carries no new refresh token (usually): the saved
        // one is kept. If Google ever sends one, it replaces the old.
        if (GoogleHttp.Str(tokens["refresh_token"]) is { Length: > 0 } turned)
        {
            saved.RefreshToken = turned;
            Save(saved);
        }

        return KeepAccessToken(tokens);
    }

    public void ForgetAccessToken()
    {
        lock (_gate)
        {
            _accessToken = null;
        }
    }

    // ---- Signing out ----

    /// <summary>
    /// Deletes the token from this laptop, then asks Google to revoke it.
    /// The local copy goes first and whatever happens: a revoke that can't
    /// reach Google mustn't leave the old director signed in.
    /// </summary>
    public async Task SignOutAsync(CancellationToken ct)
    {
        var saved = ReadSaved();
        DeleteSaved();
        ForgetAccessToken();

        if (saved is null)
        {
            return;
        }

        try
        {
            // The token goes in the body, never the address (addresses get logged).
            await _http.SendAsync("oauth.revoke", () => GoogleHttp.Form(RevokeAddress, new Dictionary<string, string>
            {
                ["token"] = saved.RefreshToken,
            }), mayRetry: false, ct).ConfigureAwait(false);
        }
        catch (YouTubeException)
        {
            // Signed out here all the same; Google's copy dies with time.
        }
    }

    public Task<YouTubeChannel> GetChannelAsync(CancellationToken ct) => new YouTubeLive(_http, this).GetMyChannelAsync(ct);

    // ---- Plumbing ----

    private async Task<JsonObject> TokenCallAsync(Dictionary<string, string> fields, bool mayRetry, CancellationToken ct, DirectorsPress? press = null)
    {
        var json = await _http.SendAsync("oauth.token", () => GoogleHttp.Form(_client.TokenUri, fields), mayRetry, ct, press).ConfigureAwait(false);
        return json as JsonObject ?? throw new YouTubeException(YouTubeFailure.Refused, "badAnswer");
    }

    private string KeepAccessToken(JsonObject tokens)
    {
        var access = GoogleHttp.Str(tokens["access_token"]) ?? throw new YouTubeException(YouTubeFailure.Refused, "badAnswer");
        var seconds = tokens["expires_in"] is JsonValue v && v.TryGetValue<int>(out var s) ? s : 3600;

        lock (_gate)
        {
            _accessToken = access;

            // A minute early, so a token never expires between here and Google.
            _accessTokenExpiresUtc = _http.UtcNow + TimeSpan.FromSeconds(Math.Max(0, seconds - 60));
        }

        return access;
    }

    private sealed class SavedSignIn
    {
        public string RefreshToken { get; set; } = string.Empty;
        public string ChannelId { get; set; } = string.Empty;
        public string ChannelTitle { get; set; } = string.Empty;
        public string ChannelPicture { get; set; } = string.Empty;
        public string Laptop { get; set; } = string.Empty;
        public DateTime SignedInUtc { get; set; }

        public YouTubeSignedIn Who => new(ChannelId, ChannelTitle, ChannelPicture, Laptop, SignedInUtc);
    }

    private void Save(SavedSignIn saved)
    {
        // Sealed whole, so not even the channel name sits in plain text.
        if (!SafeFile.WriteAllText(_tokenPath, SecretBox.Seal(JsonSerializer.Serialize(saved))))
        {
            throw new YouTubeException(YouTubeFailure.Refused, "couldNotSave");
        }
    }

    private SavedSignIn? ReadSaved()
    {
        try
        {
            if (!File.Exists(_tokenPath))
            {
                return null;
            }

            var saved = JsonSerializer.Deserialize<SavedSignIn>(SecretBox.Open(SafeFile.ReadAllTextWithRetry(_tokenPath).Trim()));
            return saved is { RefreshToken.Length: > 0 } ? saved : null;
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or IOException or UnauthorizedAccessException)
        {
            // Sealed by another Windows user or PC (N9), or damaged: signed out.
            return null;
        }
    }

    private void DeleteSaved()
    {
        try
        {
            File.Delete(_tokenPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Overwrite what can't be deleted, so nothing usable is left.
            SafeFile.WriteAllText(_tokenPath, string.Empty);
        }
    }

    private static bool OpenInShell(Uri url)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}

/// <summary>Who is signed in on this laptop (S5.9, S5.13). No token in it.</summary>
internal sealed record YouTubeSignedIn(string ChannelId, string ChannelTitle, string ChannelPicture, string Laptop, DateTime SignedInUtc)
{
    /// <summary>True when the sign-in was made on another PC: say a second laptop signing in may sign this one out.</summary>
    public bool FromOtherLaptop(string thisLaptop) =>
        Laptop.Length > 0 && !string.Equals(Laptop, thisLaptop, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Google's return address for the sign-in (N10): a bare TcpListener on
/// 127.0.0.1 with a port Windows picks, so no URL reservation and no admin
/// prompt. Browsers also ask it for /favicon.ico and open spare
/// connections, so it answers each request and waits for the one carrying
/// the right state.
/// </summary>
internal sealed class LoopbackCallback : IDisposable
{
    private readonly TcpListener _listener;

    private LoopbackCallback(TcpListener listener)
    {
        _listener = listener;
    }

    public static LoopbackCallback Start()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return new LoopbackCallback(listener);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public string RedirectUri => $"http://127.0.0.1:{Port}/";

    /// <summary>One connection that sends nothing is given up on after this.</summary>
    internal static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The code from the request that carries <paramref name="expectedState"/>.
    /// Each connection is read on its own: browsers open spare connections
    /// and send nothing on them, and read one at a time the real answer
    /// would sit behind such a one until the sign-in timed out.
    /// </summary>
    public async Task<string> WaitForCodeAsync(string expectedState, TimeSpan timeout, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        var done = new TaskCompletionSource<CallbackAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task HandleAsync(TcpClient client)
        {
            using (client)
            using (var reading = CancellationTokenSource.CreateLinkedTokenSource(limit.Token))
            {
                reading.CancelAfter(ReadLimit);

                try
                {
                    var stream = client.GetStream();
                    var target = await ReadRequestTargetAsync(stream, reading.Token).ConfigureAwait(false);
                    var answer = ReadCallback(target, expectedState);
                    await WriteAnswerAsync(stream, answer.Kind, reading.Token).ConfigureAwait(false);

                    if (answer.Kind != CallbackKind.NotOurs)
                    {
                        done.TrySetResult(answer);
                    }
                }
                catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
                {
                    // That connection only; keep waiting for the real one.
                }
            }
        }

        try
        {
            while (!done.Task.IsCompleted)
            {
                var accept = _listener.AcceptTcpClientAsync(limit.Token).AsTask();
                var first = await Task.WhenAny(accept, done.Task).ConfigureAwait(false);

                if (first != accept)
                {
                    // Stop the waiting accept; nothing more is wanted.
                    limit.Cancel();
                    _ = accept.ContinueWith(t => t.Exception, TaskScheduler.Default);
                    break;
                }

                _ = HandleAsync(await accept.ConfigureAwait(false));
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && !done.Task.IsCompleted)
        {
            throw new YouTubeException(YouTubeFailure.Refused, "signInTimedOut");
        }

        ct.ThrowIfCancellationRequested();
        var result = await done.Task.ConfigureAwait(false);

        return result.Kind == CallbackKind.Code
            ? result.Value
            : throw new YouTubeException(YouTubeFailure.Refused, result.Value == "access_denied" ? "access_denied" : result.Value);
    }

    internal enum CallbackKind
    {
        /// <summary>Not the sign-in coming back (a favicon, a wrong state): answer it and keep waiting.</summary>
        NotOurs,

        Code,

        Error,
    }

    internal readonly record struct CallbackAnswer(CallbackKind Kind, string Value);

    /// <summary>
    /// What one request to the return address was: the code, Google's error,
    /// or not the sign-in at all. Only a request with the state we sent
    /// counts, so another page on this PC can't hand us its own code.
    /// </summary>
    internal static CallbackAnswer ReadCallback(string? target, string expectedState)
    {
        if (string.IsNullOrEmpty(target) || !target.StartsWith('/'))
        {
            return new(CallbackKind.NotOurs, string.Empty);
        }

        var question = target.IndexOf('?');
        var path = question < 0 ? target : target[..question];

        if (path != "/" || question < 0)
        {
            return new(CallbackKind.NotOurs, string.Empty);
        }

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var pair in target[(question + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            var name = Uri.UnescapeDataString((eq < 0 ? pair : pair[..eq]).Replace('+', ' '));
            var value = eq < 0 ? string.Empty : Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
            fields.TryAdd(name, value);
        }

        if (!fields.TryGetValue("state", out var state)
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(state), Encoding.UTF8.GetBytes(expectedState)))
        {
            return new(CallbackKind.NotOurs, string.Empty);
        }

        if (fields.TryGetValue("error", out var error) && error.Length > 0)
        {
            return new(CallbackKind.Error, error);
        }

        return fields.TryGetValue("code", out var code) && code.Length > 0
            ? new(CallbackKind.Code, code)
            : new(CallbackKind.NotOurs, string.Empty);
    }

    // The request line's target ("/?code=..&state=.."), reading no more than
    // 8 KB of headers.
    private static async Task<string?> ReadRequestTargetAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[8192];
        var read = 0;

        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read), ct).ConfigureAwait(false);

            if (n == 0)
            {
                break;
            }

            read += n;

            if (Encoding.ASCII.GetString(buffer, 0, read).Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                break;
            }
        }

        var text = Encoding.ASCII.GetString(buffer, 0, read);
        var firstLine = text.Split("\r\n", 2)[0].Split(' ');
        return firstLine.Length >= 2 && firstLine[0] == "GET" ? firstLine[1] : null;
    }

    private static async Task WriteAnswerAsync(NetworkStream stream, CallbackKind kind, CancellationToken ct)
    {
        var (status, words) = kind switch
        {
            CallbackKind.Code => ("200 OK", "You're signed in to YouTube. You can close this tab and go back to HeatCaller."),
            CallbackKind.Error => ("200 OK", "Sign-in didn't finish. You can close this tab and go back to HeatCaller."),
            _ => ("404 Not Found", "Not found."),
        };

        var html = $"<!doctype html><meta charset=\"utf-8\"><title>HeatCaller</title><p style=\"font:16px sans-serif\">{words}</p>";
        var body = Encoding.UTF8.GetBytes(html);
        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n");

        try
        {
            await stream.WriteAsync(head, ct).ConfigureAwait(false);
            await stream.WriteAsync(body, ct).ConfigureAwait(false);
        }
        catch (IOException)
        {
            // The browser hung up first; the code is what mattered.
        }
    }

    public void Dispose() => _listener.Stop();
}
