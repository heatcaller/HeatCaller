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

    internal const string SignInCancelled = "Sign-in was canceled in the browser.";

    internal const string SignInTimedOut =
        "Sign-in didn't finish in the browser. Press Sign in with YouTube to try again.";

    /// <summary>
    /// A sign-in to another channel finished while tonight's stream was on
    /// its way or live, and was not kept (bug hunt 27 L15).
    /// </summary>
    internal const string SignInWhileStreaming =
        "That sign-in was for a different channel, and tonight's stream is already going out, so HeatCaller kept the channel it had. To change the channel, press Stop first, then sign in again.";

    /// <summary>
    /// Google dropped this laptop's sign-in (bug hunt 27 M6): the YouTube
    /// row says so, with Sign in with YouTube.
    /// </summary>
    internal const string SignInLost =
        "YouTube signed HeatCaller out on this laptop. Press Sign in with YouTube, or paste tonight's link by hand.";

    /// <summary>
    /// Google dropped the sign-in while tonight's stream was going out (bug
    /// hunt 28): pasting the link isn't the way back, signing in again is.
    /// </summary>
    internal const string SignInLostWhileLive =
        "YouTube signed HeatCaller out on this laptop. The stream still plays, but the viewer count, the chapters and Stop ending it on YouTube wait until you press Sign in with YouTube.";

    /// <summary>
    /// Google dropped the sign-in while tonight's stream went out, and the
    /// director signed in with another channel (bug hunt 28 lookback): it
    /// was not taken, and nothing else is signed in.
    /// </summary>
    internal static string SignInLostOtherChannel(string channelTitle) =>
        $"That sign-in was for a different channel from tonight's stream, so it wasn't used. Sign in again with {channelTitle}.";

    /// <summary>As SignInLostOtherChannel, when the dropped channel's name isn't known.</summary>
    internal const string SignInLostOtherChannelUnnamed =
        "That sign-in was for a different channel from tonight's stream, so it wasn't used. Sign in again with the channel tonight's stream is on.";

    /// <summary>Which of the two, by whether tonight's stream is going out (bug hunt 28).</summary>
    internal static string SignInLostFor(bool streamGoingOut) => streamGoingOut ? SignInLostWhileLive : SignInLost;

    /// <summary>The video's description has no room for the chapters (bug hunt 27 L17).</summary>
    internal const string DescriptionFull =
        "There's no room left in the video's description on YouTube for the chapters. Shorten the description in YouTube Studio, then press Copy chapters and paste them in.";

    /// <summary>Only some of the night's chapters fit in the video's description (bug hunt 27 L17).</summary>
    internal static string ChaptersTrimmed(int kept, int all) =>
        $"The video's description on YouTube only had room for the first {kept} of tonight's {all} chapters, so those are in it.";

    internal const string NoAnswer =
        "YouTube didn't answer. Check the laptop's internet; HeatCaller will try again.";

    internal const string SlowDown = "YouTube asked HeatCaller to slow down; it will try again in a moment.";

    /// <summary>
    /// HeatCaller itself is holding a call back after ones that didn't work
    /// (QuotaGuard's backoff): nothing was sent this time.
    /// WHY (30 Nov 2026, bug hunt 26 #19): this said SlowDown, "YouTube asked
    /// HeatCaller to slow down", when YouTube had asked nothing - the wait
    /// was HeatCaller's own, usually after the internet dropped. The longest
    /// wait is five minutes (QuotaGuard.LongestWait).
    /// WHY (30 Nov 2026, bug hunt 26 #19, lookback): "before it asks again"
    /// is only true where HeatCaller does ask again by itself: the watch
    /// for live and going back onto tonight's broadcast after a restart.
    /// Those two say this (YouTubeNight.Said). Everything a person pressed
    /// says HoldingOff below.
    /// </summary>
    internal const string WaitingToAskAgain =
        "YouTube didn't answer or asked HeatCaller to slow down, so HeatCaller is waiting up to five minutes before it asks again. Check the laptop's internet.";

    /// <summary>
    /// The same wait, said where nothing asks again by itself: Go live, Stop,
    /// the chapters, Schedule and sign-in.
    /// WHY (30 Nov 2026, bug hunt 26 #19, lookback): those said "HeatCaller
    /// is waiting... before it asks again", and it never did. A director who
    /// pressed Go live and read that waited for something that wasn't coming.
    /// </summary>
    internal const string HoldingOff =
        "YouTube didn't answer or asked HeatCaller to slow down, so HeatCaller is holding off for up to five minutes. Check the laptop's internet, then try again in a few minutes.";

    /// <summary>
    /// A broadcast left on since yesterday is still on air (bug hunt 26 #12,
    /// lookback): it is not taken as tonight's stream.
    /// </summary>
    internal const string YesterdaysStillLive =
        "YouTube is still live with yesterday's broadcast. Press Stop to end it, then Go live for tonight's.";

    /// <summary>What Stop says once it has ended that one.</summary>
    internal const string YesterdaysEnded =
        "Yesterday's YouTube broadcast has ended. Press Go live for tonight's.";

    internal const string NotGettingPicture = "YouTube isn't getting anything from OBS.";

    internal const string PoorPicture = "YouTube is getting a poor picture; lower the quality.";

    /// <summary>Phase 2 (3 Dec 2026): OBS sends while YouTube waits for live, and YouTube says it isn't getting anything.</summary>
    internal const string NoPictureFromObs =
        "YouTube isn't getting the picture from OBS. OBS may have another stream key: press Go live again and HeatCaller puts the club's in. A VPN can also stop it.";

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

    /// <summary>The sign-in kept changing while HeatCaller asked Google for a token (bug hunt 29 #Y5).</summary>
    internal const string SignInChanged =
        "The YouTube sign-in on this laptop changed while HeatCaller was using it. Press the button again.";

    // ---- A broadcast found again that doesn't match the club's settings (bug hunt 29 #Y1) ----

    /// <summary>"Public", "Unlisted" or "Private", as the Who can watch box and YouTube Studio say it.</summary>
    internal static string PrivacyName(string? privacy) => YouTubeLive.PrivacyFor(privacy) switch
    {
        "public" => "Public",
        "private" => "Private",
        _ => "Unlisted",
    };

    /// <summary>"Ultra-low" or "Low", as the Latency box says it; anything else (YouTube's "normal") is Normal.</summary>
    internal static string LatencyName(string? latency) => latency?.Trim().ToLowerInvariant() switch
    {
        "ultralow" => "Ultra-low",
        "low" => "Low",
        _ => "Normal",
    };

    internal static string PrivacyChanged(string had, string wanted) =>
        $"Tonight's broadcast on YouTube was {PrivacyName(had)}, so HeatCaller made it {PrivacyName(wanted)}, as Who can watch says.";

    internal static string PrivacyNotChanged(string has, string wanted) =>
        $"Tonight's broadcast on YouTube is {PrivacyName(has)}, not {PrivacyName(wanted)} as Who can watch says, and HeatCaller couldn't change it. In YouTube Studio, set the stream's Visibility to {PrivacyName(wanted)}.";

    internal static string MadeForKidsDiffers(bool wanted) =>
        wanted
            ? "Tonight's broadcast on YouTube isn't marked made for kids, but HeatCaller is set to made for kids. YouTube won't let HeatCaller change that on a broadcast already made: change Audience in the stream's settings in YouTube Studio."
            : "Tonight's broadcast on YouTube is marked made for kids, but HeatCaller isn't set to made for kids. YouTube won't let HeatCaller change that on a broadcast already made: change Audience in the stream's settings in YouTube Studio.";

    // WHY (1 Dec 2026, bug hunt 29 lookback): a broadcast reading "normal"
    // (YouTube's own, never one HeatCaller asks for) was told to be deleted
    // and made again - and YouTube makes it "normal" again when it won't take
    // the latency, so the advice went round and round. Said plainly now,
    // with no advice; deleting is only advised when YouTube took another
    // latency HeatCaller asked for.
    internal static string LatencyDiffers(string has, string wanted, bool onAir) =>
        YouTubeNight.IsNormalLatency(has)
            ? $"Tonight's broadcast on YouTube has Normal latency, not {LatencyName(wanted)}: YouTube didn't take {LatencyName(wanted)} for it."
        : onAir
            ? $"Tonight's broadcast on YouTube has {LatencyName(has)} latency, not {LatencyName(wanted)}. YouTube can't change that while it's live; the next broadcast uses {LatencyName(wanted)}."
            : $"Tonight's broadcast on YouTube was made with {LatencyName(has)} latency, not {LatencyName(wanted)}. YouTube won't change that on a broadcast already made. To use {LatencyName(wanted)}, delete the Upcoming broadcast in YouTube Studio, then press Go live.";

    // ---- Made for kids or the latency changed while tonight's broadcast is on its way or live (bug hunt 29 lookback) ----

    internal static string MadeForKidsForNextStream(bool wanted) =>
        (wanted ? "The next stream will be made for kids." : "The next stream won't be made for kids.")
        + " YouTube won't let HeatCaller change that on tonight's broadcast, already made: to change it tonight, change Audience in the stream's settings in YouTube Studio.";

    internal static string LatencyForNextStream(string wanted) =>
        $"The next stream uses {LatencyName(wanted)} latency. YouTube won't change it on tonight's broadcast, already made.";

    /// <summary>The sentence for a reason Google or HeatCaller gave.</summary>
    internal static string For(string? reason) => reason switch
    {
        "liveStreamingNotEnabled" => LiveStreamingNotEnabled,
        "invalidEmbedSetting" => EmbeddingRefused,
        "insufficientLivePermissions" or "livePermissionBlocked" or "insufficientPermissions" or "forbidden" => NoLivePermission,
        "invalid_grant" or "unauthorized_client" or "authError" or "unauthorized" => SignInAgain,
        "quotaExceeded" or "dailyLimitExceeded" => QuotaGone,
        "rateLimitExceeded" or "userRateLimitExceeded" => SlowDown,
        "waitingToAskAgain" => HoldingOff,
        "yesterdayStillLive" => YesterdaysStillLive,
        "signInWhileStreaming" => SignInWhileStreaming,
        "signInChanged" => SignInChanged,
        "descriptionTooLong" => DescriptionFull,
        "noClientConfig" => NoClientConfig,
        "noChannel" => NoChannel,
        "access_denied" => SignInCancelled,
        "signInTimedOut" => SignInTimedOut,
        "timeout" or "network" or "backendError" or "serverError" => NoAnswer,
        "broadcastNotFound" or "liveBroadcastNotFound" => BroadcastGone,
        _ => SomethingElse,
    };

    // ---- YouTube's terms, beside Sign in with YouTube ----

    // WHY (5 Dec 2026, Asher, Google verification of the YouTube sign-in):
    // YouTube's developer policies (III.A.1) require an app that uses YouTube
    // API Services to show a link to YouTube's Terms of Service, and to say
    // what it does with the account. The Stream page showed neither, so
    // Google's review, or YouTube's own audit later, would refuse it. The
    // line sits under the sign-in buttons, links YouTube's terms and the
    // YouTube part of heatcaller.com/privacy.

    internal const string TermsLine =
        "Signing in means you agree to YouTube's Terms of Service. See what HeatCaller does with your YouTube account.";

    internal const string TermsLinkWords = "YouTube's Terms of Service";

    internal const string PrivacyLinkWords = "what HeatCaller does with your YouTube account";

    internal const string YouTubeTermsUrl = "https://www.youtube.com/t/terms";

    internal const string PrivacyUrl = AppSupport.DocsUrl + "/privacy#youtube";

    /// <summary>Where each link sits in <see cref="TermsLine"/>, and where it goes.</summary>
    internal static IReadOnlyList<(int Start, int Length, string Url)> TermsLinks =>
    [
        (TermsLine.IndexOf(TermsLinkWords, StringComparison.Ordinal), TermsLinkWords.Length, YouTubeTermsUrl),
        (TermsLine.IndexOf(PrivacyLinkWords, StringComparison.Ordinal), PrivacyLinkWords.Length, PrivacyUrl),
    ];
}
