using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HeatCaller;

/// <summary>Where a YouTubeClientConfig came from.</summary>
internal enum YouTubeClientSource
{
    /// <summary>The club's own client id and secret, typed under Advanced (decision 2's escape hatch).</summary>
    ClubAdvanced,

    /// <summary>A Google client file (the "installed" JSON) on this laptop.</summary>
    File,

    /// <summary>HeatCaller's own client, built into the installer (Release builds only).</summary>
    BuiltIn,
}

/// <summary>
/// THE GOOGLE SIGN-IN CLIENT (28 Nov 2026, stream setup plan S5.1,
/// decision 2 option C).
///
/// WHY loaded at run time: a desktop app's client secret isn't really
/// secret - anyone can pull it out of the exe - but it still must never be
/// in the repo, the tests, a log or the built binary, so it can be
/// replaced without a release and never leaks through source control. It
/// comes from, in order:
///   1. the club's own client id and secret under Advanced (the secret
///      sealed with DPAPI in settings, never plain);
///   2. the client file named under Advanced;
///   3. %APPDATA%\HeatCaller\youtube-client.json, if it is there;
///   4. HeatCaller's own client, built into the installer (Release builds,
///      from a file outside the repo - HeatCaller.csproj; 28 Nov 2026).
/// With none of them, Sign in with YouTube is unavailable and the page says
/// so in plain words (Tier 1 still works).
///
/// Not a record on purpose: a record's ToString prints every member, and
/// this one would put the secret into crash.log.
/// </summary>
internal sealed class YouTubeClientConfig
{
    internal const string DefaultAuthUri = "https://accounts.google.com/o/oauth2/auth";
    internal const string DefaultTokenUri = "https://oauth2.googleapis.com/token";
    internal const string DefaultFileName = "youtube-client.json";

    public YouTubeClientConfig(string clientId, string clientSecret, string authUri, string tokenUri, YouTubeClientSource source)
    {
        ClientId = clientId;
        ClientSecret = clientSecret;
        AuthUri = authUri;
        TokenUri = tokenUri;
        Source = source;
    }

    public string ClientId { get; }

    /// <summary>Sent to Google's token address only. Never logged, never shown.</summary>
    internal string ClientSecret { get; }

    public string AuthUri { get; }

    public string TokenUri { get; }

    public YouTubeClientSource Source { get; }

    /// <summary>The client file's usual place, under the app's data folder, read at call time (tests redirect AppPaths).</summary>
    internal static string DefaultFilePath => Path.Combine(AppPaths.Root, DefaultFileName);

    /// <summary>Safe to log: names the source and the start of the client id, never the secret.</summary>
    public override string ToString()
    {
        var shortId = ClientId.Length > 12 ? ClientId[..12] + "..." : ClientId;
        return $"YouTube client from {Source} ({shortId})";
    }

    /// <summary>Seals a club's client secret for AppSettings.YouTubeClientSecretProtected. Blank in, blank out.</summary>
    internal static string SealSecret(string? plain) => SecretBox.Seal(plain?.Trim());

    /// <summary>
    /// Reads Google's client file: {"installed": {client_id, client_secret,
    /// auth_uri, token_uri, ...}}, or the same under "web". Null when it isn't
    /// one, or when either address isn't https (a file pointing the secret at
    /// some other server is not one to trust).
    /// </summary>
    internal static YouTubeClientConfig? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var root = JsonNode.Parse(json) as JsonObject;
            var inner = root?["installed"] as JsonObject ?? root?["web"] as JsonObject;

            if (inner is null)
            {
                return null;
            }

            var id = Text(inner, "client_id");
            var secret = Text(inner, "client_secret");
            var auth = Text(inner, "auth_uri");
            var token = Text(inner, "token_uri");

            if (id.Length == 0 || secret.Length == 0)
            {
                return null;
            }

            auth = auth.Length == 0 ? DefaultAuthUri : auth;
            token = token.Length == 0 ? DefaultTokenUri : token;

            if (!IsHttps(auth) || !IsHttps(token))
            {
                return null;
            }

            return new YouTubeClientConfig(id, secret, auth, token, YouTubeClientSource.File);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            // A value of the wrong kind (a number for client_id).
            return null;
        }
    }

    /// <summary>The answer to "can this laptop sign in to YouTube?": a client, or the plain words for why not.</summary>
    internal sealed class Resolution
    {
        public Resolution(YouTubeClientConfig? config, string? problem)
        {
            Config = config;
            Problem = problem;
        }

        public YouTubeClientConfig? Config { get; }

        /// <summary>Plain words for the Stream page when Config is null.</summary>
        public string? Problem { get; }

        public bool CanSignIn => Config is not null;
    }

    /// <summary>The client for this laptop's settings, looking for the default file at call time.</summary>
    internal static Resolution Resolve(AppSettings settings) =>
        Resolve(settings.YouTubeClientId, settings.YouTubeClientSecretProtected, settings.YouTubeClientFile,
            DefaultFilePath, ReadIfThere, SecretBox.Open, ReadBuiltIn);

    /// <summary>The name the installer's client is built in under (HeatCaller.csproj, Release only).</summary>
    internal const string BuiltInResource = "HeatCaller.YouTubeClient.json";

    /// <summary>
    /// WHY (28 Nov 2026, Asher: "build A, installer is built on this laptop"):
    /// HeatCaller's own client, built into Release builds from a file outside
    /// the repo, so a club signs in with no file to copy. Null in Debug and
    /// test builds, which never carry it.
    /// </summary>
    private static string? ReadBuiltIn()
    {
        using var stream = typeof(YouTubeClientConfig).Assembly.GetManifestResourceStream(BuiltInResource);

        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// The pure rule. <paramref name="readFile"/> returns null for a file
    /// that isn't there and throws for one that can't be read;
    /// <paramref name="openSecret"/> throws CryptographicException for a
    /// secret sealed by another Windows user or PC.
    /// </summary>
    internal static Resolution Resolve(
        string? clubClientId,
        string? clubSecretSealed,
        string? clientFile,
        string defaultFile,
        Func<string, string?> readFile,
        Func<string, string> openSecret,
        Func<string?>? builtIn = null)
    {
        var clubId = (clubClientId ?? string.Empty).Trim();

        if (clubId.Length > 0)
        {
            // The club chose its own client: never fall back to HeatCaller's
            // without saying, or its broadcasts would quietly come out of a
            // different Google project's quota.
            string secret;

            try
            {
                secret = string.IsNullOrEmpty(clubSecretSealed) ? string.Empty : openSecret(clubSecretSealed).Trim();
            }
            catch (CryptographicException)
            {
                secret = string.Empty;
            }

            return secret.Length == 0
                ? new Resolution(null, YouTubeWords.ClubSecretUnreadable)
                : new Resolution(new YouTubeClientConfig(clubId, secret, DefaultAuthUri, DefaultTokenUri, YouTubeClientSource.ClubAdvanced), null);
        }

        var named = (clientFile ?? string.Empty).Trim().Trim('"');
        var path = named.Length > 0 ? named : defaultFile;
        string? json;

        try
        {
            json = readFile(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new Resolution(null, YouTubeWords.ClientFileUnreadable);
        }

        if (json is null)
        {
            // A file the club named that isn't there is a mistake worth
            // telling, and never falls back. With no file at all, the client
            // built into the installer is the last place to look.
            if (named.Length > 0)
            {
                return new Resolution(null, YouTubeWords.ClientFileUnreadable);
            }

            return builtIn?.Invoke() is { } inside && Parse(inside) is { } ours
                ? new Resolution(new YouTubeClientConfig(ours.ClientId, ours.ClientSecret, ours.AuthUri, ours.TokenUri, YouTubeClientSource.BuiltIn), null)
                : new Resolution(null, YouTubeWords.NoClientConfig);
        }

        var parsed = Parse(json);
        return parsed is null
            ? new Resolution(null, YouTubeWords.ClientFileUnreadable)
            : new Resolution(parsed, null);
    }

    private static string? ReadIfThere(string path) =>
        File.Exists(path) ? SafeFile.ReadAllTextWithRetry(path) : null;

    private static string Text(JsonObject node, string name) =>
        node[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text.Trim() : string.Empty;

    private static bool IsHttps(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}
