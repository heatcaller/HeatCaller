namespace HeatCaller;

/// <summary>
/// What the Stream page says when YouTube refuses something (28 Nov 2026,
/// stream setup plan S5.8). WHY: Google's own messages name fields and
/// error codes ("liveStreamingNotEnabled", "invalid_grant"); a race
/// director needs to know what to do, in words he'd use. One place for
/// every sentence so the page, Race Control's notice and the tests agree.
/// </summary>
internal static class YouTubeWords
{
    internal const string LiveStreamingNotEnabled =
        "Live streaming isn't turned on for this channel yet. YouTube can take a day after you turn it on.";

    // The S4.2 sentence, word for word, so Tier 1 and Tier 2 say the same.
    internal const string EmbeddingRefused =
        "YouTube won't let this video play on other sites. In YouTube Studio, open the stream's settings and check it's Unlisted or Public and that Allow embedding is on. If those are already on, your channel may not be allowed to embed live video yet (YouTube Studio → Settings → Channel → Feature eligibility).";

    internal const string NoLivePermission =
        "This Google account isn't allowed to stream on this channel. Sign in with an account that manages the channel.";

    internal const string SignInAgain = "Sign in to YouTube again.";

    internal const string QuotaGone =
        "YouTube says HeatCaller has made too many requests today; paste the link by hand tonight.";

    internal const string NoClientConfig =
        "Sign in with YouTube isn't set up on this laptop yet. Paste tonight's YouTube link by hand, or put the club's own Google sign-in details under Advanced.";

    internal const string ClubSecretUnreadable =
        "The club's own Google sign-in secret can't be read on this laptop. Type it again under Advanced.";

    internal const string ClientFileUnreadable =
        "The Google sign-in file couldn't be read. Check the file under Advanced, or paste tonight's link by hand.";

    internal const string NoChannel =
        "This Google account has no YouTube channel yet. Make one on YouTube, then sign in again.";

    internal const string SignInCancelled = "Sign-in was cancelled in the browser.";

    internal const string SignInTimedOut =
        "Sign-in didn't finish in the browser. Press Sign in with YouTube to try again.";

    internal const string NoAnswer =
        "YouTube didn't answer. Check the laptop's internet; HeatCaller will try again.";

    internal const string SlowDown = "YouTube asked HeatCaller to slow down; it will try again in a moment.";

    /// <summary>
    /// HeatCaller itself is holding a call back after ones that didn't work
    /// (QuotaGuard's backoff): nothing was sent this time.
    /// WHY (30 Nov 2026, bug hunt 26 #19): this said SlowDown, "YouTube asked
    /// HeatCaller to slow down", when YouTube had asked nothing - the wait
    /// was HeatCaller's own, usually after the internet dropped. The longest
    /// wait is five minutes (QuotaGuard.LongestWait). It promises no try by
    /// itself, because not every caller makes one (Schedule doesn't).
    /// </summary>
    internal const string WaitingToAskAgain =
        "YouTube didn't answer or asked HeatCaller to slow down, so HeatCaller is waiting up to five minutes before it asks again. Check the laptop's internet.";

    internal const string NotGettingPicture = "YouTube isn't getting anything from OBS.";

    internal const string PoorPicture = "YouTube is getting a poor picture; lower the quality.";

    internal const string NotLiveYet =
        "YouTube hasn't gone live yet. Check OBS is streaming.";

    internal const string ChatStillOn =
        "Turn live chat off for this stream in YouTube Studio. HeatCaller can't do that for you.";

    internal const string BroadcastGone =
        "Tonight's YouTube broadcast isn't there any more. Press Go live to make a new one.";

    internal const string NeverWentLive =
        "The stream never went live, so it's still on the channel as Upcoming.";

    internal const string SomethingElse = "YouTube said no. Paste tonight's link by hand, and try again later.";

    /// <summary>
    /// After this, a second laptop signing in may sign the first one out
    /// (N9: Google keeps a limited number of refresh tokens and drops the
    /// oldest without a word).
    /// </summary>
    internal const string OtherLaptopMaySignOut =
        "Signing in here may sign the other laptop out of YouTube.";

    /// <summary>The first sign-in (P16): use a channel the club owns.</summary>
    internal const string UseClubChannel =
        "Use a channel the club owns (a Brand Account with more than one manager), not one person's own channel.";

    /// <summary>The sentence for a reason Google or HeatCaller gave.</summary>
    internal static string For(string? reason) => reason switch
    {
        "liveStreamingNotEnabled" => LiveStreamingNotEnabled,
        "invalidEmbedSetting" => EmbeddingRefused,
        "insufficientLivePermissions" or "livePermissionBlocked" or "insufficientPermissions" or "forbidden" => NoLivePermission,
        "invalid_grant" or "unauthorized_client" or "authError" or "unauthorized" => SignInAgain,
        "quotaExceeded" or "dailyLimitExceeded" => QuotaGone,
        "rateLimitExceeded" or "userRateLimitExceeded" => SlowDown,
        "waitingToAskAgain" => WaitingToAskAgain,
        "noClientConfig" => NoClientConfig,
        "noChannel" => NoChannel,
        "access_denied" => SignInCancelled,
        "signInTimedOut" => SignInTimedOut,
        "timeout" or "network" or "backendError" or "serverError" => NoAnswer,
        "broadcastNotFound" or "liveBroadcastNotFound" => BroadcastGone,
        _ => SomethingElse,
    };
}
