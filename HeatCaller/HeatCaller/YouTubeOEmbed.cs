using System.Net;

namespace HeatCaller;

/// <summary>What YouTube says about one video when asked from this laptop.</summary>
public enum YouTubeVerdict
{
    /// <summary>YouTube will play it on other sites.</summary>
    Playable,

    /// <summary>A 401 or 404: private, embedding off, or no such video.</summary>
    Refused,

    /// <summary>No answer, or one that says nothing about the video (403, 429, 5xx, a redirect).</summary>
    CouldNotAsk,
}

/// <summary>
/// CHECK A PASTED LINK ON THE LAPTOP (28 Nov 2026, stream setup plan S4.2).
/// WHY: the relay asked YouTube about a pasted link on its own schedule, from
/// a datacenter address YouTube bot-checks, so the director found out the
/// link wouldn't play only when a driver said so. The laptop now asks
/// YouTube's public oEmbed address itself the moment the link is pasted,
/// from the club's own connection, and says what's wrong in plain words.
/// When it plays and the relay had refused it, the caller then asks the
/// relay to check again at once (RelayPublisher.AskRelayToCheckVideoAgainAsync, S4.5).
///
/// Pure rules (VerdictFor, Words) are kept apart from the asking so they
/// can be tested without the network.
/// </summary>
public static class YouTubeOEmbed
{
    /// <summary>The sentence S4.2 gives the director when YouTube refuses the video, word for word.</summary>
    public const string RefusedWords =
        "YouTube won't let this video play on other sites. In YouTube Studio, open the stream's settings and check it's Unlisted or Public and that Allow embedding is on. If those are already on, your channel may not be allowed to embed live video yet (YouTube Studio → Settings → Channel → Feature eligibility).";

    /// <summary>What the director is told when the link plays.</summary>
    public const string PlayableWords = "YouTube will play this video for drivers.";

    /// <summary>What the director is told when YouTube didn't answer.</summary>
    public const string CouldNotAskWords = "Couldn't reach YouTube to check this link. HeatCaller will try again.";

    /// <summary>The oEmbed address for one video id.</summary>
    public static string AddressFor(string videoId) =>
        "https://www.youtube.com/oembed?format=json&url=" + Uri.EscapeDataString("https://www.youtube.com/watch?v=" + videoId);

    /// <summary>
    /// What an HTTP status from oEmbed means. Only 401 and 404 are a verdict
    /// on the video (S4.9); a 403 or 429 is YouTube's bot check, and null is
    /// no answer at all.
    /// </summary>
    public static YouTubeVerdict VerdictFor(int? status) => status switch
    {
        200 => YouTubeVerdict.Playable,
        401 or 404 => YouTubeVerdict.Refused,
        _ => YouTubeVerdict.CouldNotAsk,
    };

    /// <summary>The words for the director, plain English.</summary>
    public static string Words(YouTubeVerdict verdict) => verdict switch
    {
        YouTubeVerdict.Playable => PlayableWords,
        YouTubeVerdict.Refused => RefusedWords,
        _ => CouldNotAskWords,
    };

    /// <summary>
    /// Asks YouTube about one video, at most five seconds. The client must
    /// not follow redirects (HttpClientHandler.AllowAutoRedirect = false), as
    /// the relay doesn't: a redirect (to a consent or sign-in page) is
    /// "couldn't ask", never "playable". A link that isn't a YouTube video
    /// is refused without asking.
    /// </summary>
    public static async Task<YouTubeVerdict> CheckAsync(HttpClient http, string linkOrId, CancellationToken token)
    {
        if (StreamTonight.VideoIdFrom(linkOrId) is not { } id)
        {
            return YouTubeVerdict.Refused;
        }

        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(5));
            using var request = new HttpRequestMessage(HttpMethod.Get, AddressFor(id));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);

            // A client that followed a redirect lands somewhere that isn't oEmbed.
            if (response.RequestMessage?.RequestUri is { } landed && !landed.AbsolutePath.Equals("/oembed", StringComparison.Ordinal))
            {
                return YouTubeVerdict.CouldNotAsk;
            }

            return VerdictFor((int)response.StatusCode);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return YouTubeVerdict.CouldNotAsk;
        }
    }

    /// <summary>A client made for these checks: no redirects followed, no cookies kept.</summary>
    public static HttpClient NewClient() => new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All })
    {
        Timeout = TimeSpan.FromSeconds(10),
    };
}
