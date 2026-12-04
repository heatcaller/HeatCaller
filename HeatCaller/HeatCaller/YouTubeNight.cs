using System.Text.Json;

namespace HeatCaller;

/// <summary>Where tonight's YouTube broadcast is (S5.3-S5.7).</summary>
internal enum YouTubeNightState
{
    /// <summary>No broadcast tonight yet.</summary>
    Off,

    /// <summary>Made in the afternoon (S5.16): on the channel as Upcoming, waiting for Go live.</summary>
    Scheduled,

    /// <summary>Go live pressed: finding or making the broadcast, binding the stream.</summary>
    Preparing,

    /// <summary>Bound; the caller starts OBS. Asking YouTube until it's live: every 10 s at first, less often the longer the wait (S5.4, LiveCheckGap).</summary>
    WaitingForLive,

    /// <summary>YouTube says live: actualStartTime and the video id are known.</summary>
    Live,

    /// <summary>Over: Stop ended it, or YouTube did.</summary>
    Ended,

    /// <summary>Something YouTube refused; Words says what. Tier 1 still works.</summary>
    Failed,

    /// <summary>The day's quota is gone: paste the link by hand tonight (S5.11).</summary>
    QuotaGone,
}

/// <summary>The Stream page's YouTube light.</summary>
internal enum YouTubeLight
{
    None,
    Green,
    Amber,
    Red,
}

/// <summary>What YouTubeNight should ask YouTube on this tick.</summary>
[Flags]
internal enum YouTubeDue
{
    Nothing = 0,

    /// <summary>liveBroadcasts.list: is it live yet? Every 10 s while waiting, less often after ten minutes (S5.4, LiveCheckGap).</summary>
    LiveCheck = 1,

    /// <summary>liveStreams.list: is YouTube getting the picture? A minute after live, and again every 10 minutes while the answer is poor (S5.5, S5.10).</summary>
    HealthCheck = 2,

    /// <summary>videos.list: how many are watching? Every 10 minutes while live (S5.17).</summary>
    Viewers = 4,

    /// <summary>liveStreams.list while waiting for live with OBS sending: is YouTube getting the picture? Every 3 s for the first 3 minutes (stream reliability phase 2).</summary>
    StreamCheck = 8,
}

/// <summary>What HeatCaller keeps about tonight's broadcast, the moment its id is known (S5.12).</summary>
internal sealed class YouTubeNightRecord
{
    /// <summary>The race night, 6am to 6am, as yyyy-MM-dd.</summary>
    public string NightId { get; set; } = string.Empty;

    public string BroadcastId { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string StreamId { get; set; } = string.Empty;

    /// <summary>The laptop that made or took it.</summary>
    public string Laptop { get; set; } = string.Empty;

    /// <summary>Go live was pressed (not only scheduled), so a restart goes back to waiting for live.</summary>
    public bool GoLivePressed { get; set; }

    public DateTime SavedUtc { get; set; }

    /// <summary>YouTube's actualStartTime (Google's clock), once live.</summary>
    public DateTime? ActualStartUtc { get; set; }

    /// <summary>
    /// The channel signed in when it was saved (bug hunt 26 #1), so it is
    /// never re-attached under another account. Empty in a record saved
    /// before this was kept, or when the channel wasn't known.
    /// </summary>
    public string ChannelId { get; set; } = string.Empty;

    /// <summary>
    /// Stop left this broadcast Upcoming and YouTube wouldn't let go of its
    /// stream (bug hunt 31 lookback NL3), so Test the stream stays held after
    /// a restart. Not a night to go back to: Stop was pressed.
    /// </summary>
    public bool StoppedStillBound { get; set; }
}

/// <summary>Whether tonight's broadcast holds the club's stream, as YouTube answered just now (YouTubeNight.LetGoOfTheStreamAsync, bug hunt 31).</summary>
internal enum YouTubeStreamHold
{
    /// <summary>Nothing holds it: a test may run.</summary>
    Free,

    /// <summary>YouTube says tonight's broadcast still waits for the stream, and wouldn't let go.</summary>
    Held,

    /// <summary>YouTube didn't answer (or said no), so it couldn't be checked.</summary>
    NoAnswer,

    /// <summary>YouTube's allowance for today is used up, so it can't be checked until YouTube's day starts over.</summary>
    AllowanceGone,
}

/// <summary>How re-attaching to the saved broadcast went (YouTubeNight.TryResumeAsync).</summary>
internal enum YouTubeResume
{
    /// <summary>The night holds the saved broadcast again (or already did).</summary>
    Attached,

    /// <summary>Nothing to go back to: no record, or it was let go, or it is another channel's. Don't ask again.</summary>
    NothingToResume,

    /// <summary>YouTube didn't answer and the record is kept: ask again after YouTubeNight.ResumeAgainAfter.</summary>
    NoAnswer,

    /// <summary>
    /// YouTube said no (sign in again, something else) and the record is
    /// kept. Asking again by the clock won't help; ask again after the next
    /// sign-in.
    /// </summary>
    Refused,

    /// <summary>
    /// The day's allowance is gone and the record is kept: ask again by the
    /// clock. Nothing is sent while the allowance is gone (the quota guard
    /// refuses unsent), so the first try that reaches YouTube is the one
    /// after YouTube's day turns (bug hunt 30 N1).
    /// </summary>
    AllowanceGone,
}

/// <summary>Where the night's record is kept. YouTubeNightFile in the app; a fake in tests.</summary>
internal interface IYouTubeNightStore
{
    YouTubeNightRecord? Load();

    void Save(YouTubeNightRecord record);

    void Clear();
}

/// <summary>
/// youtube-tonight.json under the app's data folder. Its own file, not
/// stream-tonight.json as the plan's S5.12 first said: StreamTonight owns
/// that one and rewrites it in its own shape.
/// </summary>
internal sealed class YouTubeNightFile : IYouTubeNightStore
{
    private readonly string _path;

    public YouTubeNightFile(string? path = null)
    {
        _path = path ?? DefaultPath;
    }

    internal static string DefaultPath => Path.Combine(AppPaths.Root, "youtube-tonight.json");

    public YouTubeNightRecord? Load()
    {
        try
        {
            return File.Exists(_path) ? JsonSerializer.Deserialize<YouTubeNightRecord>(SafeFile.ReadAllTextWithRetry(_path)) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Save(YouTubeNightRecord record) =>
        SafeFile.WriteAllText(_path, JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true }));

    public void Clear()
    {
        try
        {
            File.Delete(_path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left behind: Resume lets it go when its night is over.
        }
    }
}

/// <summary>Tonight's broadcast, as the club set it up. All the club's choices (L15).</summary>
internal sealed class YouTubeNightPlan
{
    public string Title { get; init; } = string.Empty;

    /// <summary>The race night (TonightAtTheTrack.NightOf) as yyyy-MM-dd.</summary>
    public string NightId { get; init; } = string.Empty;

    /// <summary>The club's reusable stream (AppSettings.YouTubeReusableStreamId), from YouTubeNight.EnsureStreamAsync.</summary>
    public string StreamId { get; init; } = string.Empty;

    public string Privacy { get; init; } = "unlisted";

    public bool MadeForKids { get; init; }

    public string Latency { get; init; } = YouTubeLive.LatencyUltraLow;

    public string Laptop { get; init; } = Environment.MachineName;

    /// <summary>The signed-in channel's id (YouTubeSignedIn.ChannelId), or empty when it isn't known (bug hunt 26 #1).</summary>
    public string ChannelId { get; init; } = string.Empty;

    /// <summary>Tonight's plan from the club's settings: title from the club name and the race night (6am to 6am).</summary>
    internal static YouTubeNightPlan For(AppSettings settings, string? clubName, DateTime nowLocal, string? channelId = null) => new()
    {
        ChannelId = channelId?.Trim() ?? string.Empty,
        Title = BroadcastTitle.For(clubName, nowLocal),
        NightId = NightIdFor(nowLocal),
        StreamId = settings.YouTubeReusableStreamId,
        Privacy = YouTubeLive.PrivacyFor(settings.YouTubePrivacy),
        MadeForKids = settings.YouTubeMadeForKids,
        Latency = YouTubeLive.LatencyFor(settings.YouTubeLatency),
    };

    internal static string NightIdFor(DateTime nowLocal) =>
        TonightAtTheTrack.NightOf(nowLocal).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The same plan with another "Who can watch" (bug hunt 29 lookback: a kept night follows the box).</summary>
    internal YouTubeNightPlan WithPrivacy(string privacy) => new()
    {
        Title = Title,
        NightId = NightId,
        StreamId = StreamId,
        Privacy = YouTubeLive.PrivacyFor(privacy),
        MadeForKids = MadeForKids,
        Latency = Latency,
        Laptop = Laptop,
        ChannelId = ChannelId,
    };

    /// <summary>
    /// The first race of the race night <paramref name="nowLocal"/> is in,
    /// on the laptop's own clock, or null when no first race is set. Pure.
    /// WHY (1 Dec 2026, bug hunt 29 #Y3): Schedule tonight's stream put the
    /// first race on today's calendar date. Pressed after midnight, the
    /// broadcast was titled for the race night that was ending (a night runs
    /// 6am to 6am, BroadcastTitle) but timed for the coming evening, so after
    /// 6am it sat on the channel as a dead Upcoming one and Go live made a
    /// second. The time now comes from the same race night as the title. A
    /// first race set before 6am is on that night's second calendar day.
    /// </summary>
    internal static DateTime? FirstRaceLocalFor(DateTime nowLocal, TimeSpan? firstRaceTimeOfDay)
    {
        if (firstRaceTimeOfDay is not { } at)
        {
            return null;
        }

        var night = TonightAtTheTrack.NightOf(nowLocal);
        var first = DateTime.SpecifyKind(night + at, nowLocal.Kind);
        return TonightAtTheTrack.NightOf(first) == night ? first : first.AddDays(1);
    }
}

/// <summary>
/// TONIGHT'S YOUTUBE BROADCAST (28 Nov 2026, stream setup plan S5.3-S5.7,
/// S5.12, S5.16, S5.17, network review N1 and N8).
///
/// WHY a state machine driven from outside: the Stream page calls TickAsync
/// on its own timer, and Due (a pure rule) says what is owed - a live
/// check every 10 s while waiting (slower after ten minutes), a health check a minute after live,
/// viewers every 10 minutes - so the tests drive it with a fake clock and
/// never sleep, and YouTube is asked only what the quota sums allow (S5.10).
///
/// Crash safety (N8): the broadcast id is saved the moment it is known; on
/// start-up ResumeAsync re-attaches to tonight's broadcast if it's still on
/// air instead of making another. A timed-out insert may have made one, so
/// it is followed by a look for tonight's title before trying again; and Go
/// live first looks for a broadcast scheduled earlier tonight (S5.16).
///
/// actualStartTime is on Google's clock; ActualStartLaptopUtc is the same
/// moment on the laptop's clock, using the offset measured from Google's
/// Date header (N1), so the races line up with the video.
///
/// Not here: OBS. The caller starts OBS after GoLiveAsync when
/// ObsStartStopWithGoLive is on (decision 3), and stops it on Stop.
/// </summary>
internal sealed class YouTubeNight
{
    internal static readonly TimeSpan LiveCheckEvery = TimeSpan.FromSeconds(10);
    internal static readonly TimeSpan HealthCheckAfter = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan ViewersEvery = TimeSpan.FromMinutes(10);

    /// <summary>Waiting longer than this and the page asks whether OBS is streaming.</summary>
    internal static readonly TimeSpan SlowToGoLive = TimeSpan.FromMinutes(3);

    /// <summary>How often the club's stream is asked about while OBS sends and YouTube isn't live (phase 2).</summary>
    internal static readonly TimeSpan StreamCheckEvery = TimeSpan.FromSeconds(3);

    /// <summary>How long after OBS starts sending the stream is watched that closely (phase 2).</summary>
    internal static readonly TimeSpan StreamWatchFor = TimeSpan.FromMinutes(3);

    /// <summary>OBS sending this long with YouTube not getting it: say so (phase 2).</summary>
    internal static readonly TimeSpan NoPictureAfter = TimeSpan.FromSeconds(20);

    /// <summary>YouTube getting the picture this long with the broadcast not live: HeatCaller moves it live (phase 2).</summary>
    internal static readonly TimeSpan NudgeLiveAfter = TimeSpan.FromSeconds(30);

    /// <summary>What the wait for live does after a look at the club's stream (phase 2).</summary>
    internal enum WaitStep { Wait, NoPicture, NudgeLive }

    /// <summary>
    /// What to do while waiting for live, from YouTube's answer about the
    /// club's stream, the broadcast's lifecycle, how long OBS has sent and
    /// whether this broadcast was already moved live once. Pure.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, plans/stream-reliability-plan.md phase 2; Asher: "on
    /// go live it hanged on youtube"): the wait rested on YouTube's auto start
    /// alone and never asked why it wasn't live. After a minute the page said
    /// "YouTube hasn't shown the stream yet. Check YouTube Studio.", with no
    /// reason and nothing to press. YouTube's own stream status says whether
    /// it is getting OBS's picture. If it isn't, that's said. If it is and the
    /// broadcast still isn't live, HeatCaller moves it live itself, once.
    /// </remarks>
    internal static WaitStep WaitStepFor(string? streamStatus, string broadcastLife, TimeSpan sendingFor, bool movedAlready)
    {
        var getting = string.Equals(streamStatus, "active", StringComparison.OrdinalIgnoreCase);

        if (!getting)
        {
            return streamStatus is not null && sendingFor >= NoPictureAfter ? WaitStep.NoPicture : WaitStep.Wait;
        }

        return !movedAlready && sendingFor >= NudgeLiveAfter && broadcastLife is "ready" or "created" or "testing"
            ? WaitStep.NudgeLive
            : WaitStep.Wait;
    }

    /// <summary>Waiting this long and "is it live yet?" is asked once a minute, not every 10 s.</summary>
    internal static readonly TimeSpan QuickWait = TimeSpan.FromMinutes(10);

    /// <summary>Waiting this long and it is asked every five minutes.</summary>
    internal static readonly TimeSpan LongWait = TimeSpan.FromHours(1);

    internal static readonly TimeSpan LiveCheckWhenSlow = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan LiveCheckWhenLong = TimeSpan.FromMinutes(5);

    private readonly YouTubeLive _api;
    private readonly IYouTubeNightStore _store;
    // Not readonly (bug hunt 29 lookback): Who can watch follows the box on a kept night (UsePrivacy).
    private volatile YouTubeNightPlan _plan;
    private readonly SemaphoreSlim _busy = new(1, 1);

    // Bug hunt 29 lookback: YouTube refused the latency when a broadcast was
    // made, so one reading "normal" is not one YouTube took another latency for.
    private bool _latencyNotTaken;

    private TimeSpan? _lastLiveCheck;

    // Phase 2: when OBS was seen sending during the wait, the last look at the club's stream, and the broadcast moved live by HeatCaller.
    private TimeSpan? _sendingSince;

    /// <summary>The wait for live is watching the club's stream (OBS was seen sending during it). Phase 2.</summary>
    internal bool WatchesTheStream => _sendingSince is not null;
    private TimeSpan? _lastStreamCheck;
    private string? _movedLiveId;
    private TimeSpan? _waitingSince;
    private TimeSpan? _liveAt;
    private TimeSpan? _lastViewers;
    private bool _healthChecked;

    // The last answer about the picture (S5.5), kept so the light can go
    // back to it once a call that got no answer works again; and when a
    // poor one was last heard, so it is asked again (bug hunt 25 #22).
    private YouTubeLight _healthLight = YouTubeLight.Green;
    private string? _healthWords;
    private TimeSpan? _poorHealthAt;

    // The light and words now showing came from a call that got no answer
    // (Said, TryLater), not from YouTube saying something about the night.
    private bool _saidTryLater;

    // The next "is it live yet?" is sent even while that call is backing
    // off (bug hunt 26 #19): set by Go live pressed again and by OBS seen
    // to begin streaming, the second at most once a minute (_freshAskAt).
    private bool _askFresh;
    private TimeSpan? _freshAskAt;

    public YouTubeNight(YouTubeLive api, IYouTubeNightStore store, YouTubeNightPlan plan)
    {
        _api = api;
        _store = store;
        _plan = plan;
    }

    public YouTubeNightState State { get; private set; } = YouTubeNightState.Off;

    public YouTubeBroadcast? Broadcast { get; private set; }

    /// <summary>The video id for the piece: the broadcast's id, once live.</summary>
    public string? VideoId { get; private set; }

    /// <summary>YouTube's actualStartTime, on Google's clock.</summary>
    public DateTime? ActualStartUtc { get; private set; }

    /// <summary>The same moment on the laptop's clock (N1): what the piece starts at.</summary>
    public DateTime? ActualStartLaptopUtc { get; private set; }

    /// <summary>Google's clock minus the laptop's, from the Date headers (N1). Null before any answer.</summary>
    public TimeSpan? GoogleClockOffset => _api.Http.GoogleClockOffset;

    public int? CurrentViewers { get; private set; }

    /// <summary>The most watching at once tonight (P19): for the sponsor report and the night close.</summary>
    public int PeakViewers { get; private set; }

    public YouTubeLight Light { get; private set; } = YouTubeLight.None;

    /// <summary>The plain sentence for the page, or null when there's nothing to say.</summary>
    public string? Words { get; private set; }

    /// <summary>Options YouTube wouldn't take when the broadcast was made (S0.2): say so on the page.</summary>
    public IReadOnlyList<string> DroppedOptions { get; private set; } = Array.Empty<string>();

    /// <summary>
    /// Chat couldn't be turned off by HeatCaller (decision 7): the page says
    /// to do it in YouTube Studio once. True for any broadcast held, however
    /// it was found - made now, scheduled this afternoon, or re-attached -
    /// because no documented field turns chat off (BroadcastInsertResult.ChatLeftOn).
    /// </summary>
    public bool ChatLeftOn => Broadcast is not null;

    /// <summary>Raised whenever anything above changes. On whatever thread the call ran on.</summary>
    public event Action? Changed;

    /// <summary>
    /// Raised when YouTube says live: start the piece at ActualStartLaptopUtc
    /// with VideoId. Once for each broadcast - a second time only when YouTube
    /// ended the first and Go live made another (bug hunt 25 #21).
    /// </summary>
    public event Action? WentLive;

    // ---- The pure rules ----

    /// <summary>
    /// How often "is it live yet?" is asked after waiting this long: every
    /// 10 s at first, once a minute after QuickWait, every five minutes
    /// after LongWait.
    /// WHY (29 Nov 2026, bug hunt 25 #44): it was every 10 s for as long as
    /// the night was waiting. A club that pressed Go live and never started
    /// OBS (or pasted a link by hand instead) and left HeatCaller open asked
    /// YouTube 360 times an hour, all night, out of the one daily allowance
    /// every club shares. It never gives up - OBS started late must still be
    /// seen - it only asks less often: about 110 times in the first hour and
    /// 12 an hour after that.
    /// </summary>
    internal static TimeSpan LiveCheckGap(TimeSpan waited) =>
        waited < QuickWait ? LiveCheckEvery : waited < LongWait ? LiveCheckWhenSlow : LiveCheckWhenLong;

    /// <summary>
    /// What is owed now. Times are on the monotonic clock.
    /// <paramref name="waitingSince"/> is when the wait for live began (null:
    /// asked every 10 s); <paramref name="poorHealthAt"/> is when YouTube last
    /// said the picture was poor or missing (null: it didn't).
    /// </summary>
    internal static YouTubeDue Due(
        YouTubeNightState state, TimeSpan now, TimeSpan? lastLiveCheck, TimeSpan? liveAt, bool healthChecked, TimeSpan? lastViewers,
        TimeSpan? waitingSince = null, TimeSpan? poorHealthAt = null, TimeSpan? sendingSince = null, TimeSpan? lastStreamCheck = null)
    {
        var due = YouTubeDue.Nothing;

        // Phase 2 (3 Dec 2026): while OBS sends and YouTube isn't live yet,
        // the club's stream is asked about every 3 s (1 unit each), for 3
        // minutes at most: about 60 units a Go live.
        if (state == YouTubeNightState.WaitingForLive && sendingSince is { } sending && now - sending < StreamWatchFor
            && (lastStreamCheck is null || now - lastStreamCheck >= StreamCheckEvery))
        {
            due |= YouTubeDue.StreamCheck;
        }
        var liveCheckGap = waitingSince is { } since ? LiveCheckGap(now - since) : LiveCheckEvery;

        if (state == YouTubeNightState.WaitingForLive && (lastLiveCheck is null || now - lastLiveCheck >= liveCheckGap))
        {
            due |= YouTubeDue.LiveCheck;
        }

        if (state == YouTubeNightState.Live && liveAt is { } live)
        {
            if (!healthChecked && now - live >= HealthCheckAfter)
            {
                due |= YouTubeDue.HealthCheck;
            }

            // WHY (29 Nov 2026, bug hunt 25 #22): the picture was asked about
            // once a night. One "bad" or "noData" a minute after live - OBS
            // still settling - left the light amber or red until Stop, however
            // good the stream was after. A poor answer is now asked about
            // again every ten minutes until YouTube says it's good.
            if (healthChecked && poorHealthAt is { } poor && now - poor >= ViewersEvery)
            {
                due |= YouTubeDue.HealthCheck;
            }

            if (now - (lastViewers ?? live) >= ViewersEvery)
            {
                due |= YouTubeDue.Viewers;
            }
        }

        return due;
    }

    /// <summary>
    /// Tonight's broadcast among the channel's open ones: same title (the title
    /// names the night), not over; one already on air first.
    /// </summary>
    internal static YouTubeBroadcast? TonightsBroadcast(IEnumerable<YouTubeBroadcast> open, string title) =>
        open.Where(b => !b.IsOver && string.Equals(b.Title.Trim(), title.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(b => b.IsOnAir)
            .ThenByDescending(b => b.ScheduledStartUtc ?? DateTime.MinValue)
            .FirstOrDefault();

    /// <summary>The light and words for a stream's health (S5.5).</summary>
    internal static (YouTubeLight Light, string? Words) ForHealth(string? health) => health switch
    {
        "noData" => (YouTubeLight.Red, YouTubeWords.NotGettingPicture),
        "bad" => (YouTubeLight.Amber, YouTubeWords.PoorPicture),
        "good" or "ok" => (YouTubeLight.Green, null),
        _ => (YouTubeLight.None, null),
    };

    // ---- The club's stream (S5.2) ----

    /// <summary>
    /// The club's one reusable stream: the saved one if YouTube still has it,
    /// else a new one. The caller saves its Id in YouTubeReusableStreamId and
    /// gives OBS its RtmpsAddress and StreamKey (over loopback only - N4).
    /// </summary>
    /// <param name="press">Go live's press (bug hunt 26 #19, lookback): this is its first YouTube call, so it gets the press's fresh send too.</param>
    internal static async Task<YouTubeStream> EnsureStreamAsync(YouTubeLive api, string? savedStreamId, string title, CancellationToken ct, DirectorsPress? press = null)
    {
        if (!string.IsNullOrWhiteSpace(savedStreamId)
            && await api.GetStreamAsync(savedStreamId.Trim(), ct, press).ConfigureAwait(false) is { } kept)
        {
            return kept;
        }

        return await api.InsertReusableStreamAsync(title, ct, press).ConfigureAwait(false);
    }

    // ---- A broadcast left on since yesterday (bug hunt 26 #12, lookback) ----

    /// <summary>
    /// How long a broadcast from the race night before can have been on air
    /// and still be taken as tonight's stream. The same 20 hours after which
    /// StreamTonight lets go of a piece left open from an earlier night
    /// (StreamTonight.EarlierNights).
    /// </summary>
    internal static readonly TimeSpan LeftOnAfter = TimeSpan.FromHours(20);

    /// <summary>
    /// True when a saved broadcast is one left on since yesterday: it is the
    /// race night before's, it is on air, and it started LeftOnAfter ago or
    /// more. Both times on the laptop's clock. Pure.
    /// WHY (30 Nov 2026, bug hunt 26 #12, lookback): the fix for a stream
    /// running past 6am took any broadcast from the night before that was
    /// still on air. One left on since yesterday afternoon was taken too,
    /// but the piece made for it is over 20 hours old, which StreamTonight
    /// throws away as an earlier night's: the page said "YouTube is live"
    /// and phones got no Watch live and no Watch buttons. A stream that
    /// began under 20 hours ago is still taken, as before.
    /// </summary>
    /// <param name="tonights">The saved record is this race night's own.</param>
    internal static bool LeftOnFromYesterday(bool tonights, bool onAir, DateTime? startedLaptopUtc, DateTime nowUtc) =>
        !tonights && onAir && startedLaptopUtc is { } started && nowUtc - started >= LeftOnAfter;

    private bool IsLeftOnFromYesterday(bool tonights, YouTubeBroadcast broadcast) =>
        LeftOnFromYesterday(
            tonights,
            broadcast.IsOnAir,
            broadcast.ActualStartUtc is { } start ? _api.Http.ToLaptopUtc(start) : null,
            _api.Http.UtcNow);

    /// <summary>
    /// Yesterday's broadcast, still on air, that was NOT taken as tonight's
    /// (LeftOnFromYesterday); null when there is none. Kept apart from
    /// Broadcast so nothing reads it as tonight's stream, and held so Stop
    /// can end it (StopAsync).
    /// </summary>
    public YouTubeBroadcast? Yesterdays { get; private set; }

    // ---- Start-up ----

    /// <summary>
    /// On start-up (S5.12): re-attaches to tonight's saved broadcast if it's
    /// still there and not over. True when it did. A record from an earlier
    /// night whose broadcast is no longer on air, or for a broadcast that's
    /// over, is let go. TryResumeAsync says which way a false went.
    /// </summary>
    public async Task<bool> ResumeAsync(CancellationToken ct) =>
        await TryResumeAsync(ct).ConfigureAwait(false) == YouTubeResume.Attached;

    /// <summary>
    /// ResumeAsync, saying how it went, so the caller knows whether to ask
    /// again. Safe to call at any time and more than once: a night already
    /// going live, waiting or live is left exactly as it is.
    ///
    /// WHY (30 Nov 2026, bug hunt 26 #14): ResumeAsync answered false both
    /// when there was nothing to go back to and when YouTube simply didn't
    /// answer, so its one caller tried once. HeatCaller restarted mid-stream
    /// before the internet was back stayed off tonight's broadcast all night
    /// - no viewer count, Stop never reached YouTube, no chapters - under the
    /// words "HeatCaller will try again", which it never did. NoAnswer now
    /// means "ask again after ResumeAgainAfter"; every call still goes through
    /// the quota guard like any other.
    ///
    /// WHY (30 Nov 2026, bug hunt 26 #12): a record from another race night
    /// was let go before YouTube was asked. A restart after 6am, with the
    /// stream that began before 6am still live, dropped it, and the next Go
    /// live made a second broadcast beside it. A record from the night just
    /// before is now asked about once, and kept only if YouTube says that
    /// broadcast is still on air. An older one, or one not on air, is let go
    /// as before.
    ///
    /// WHY (30 Nov 2026, bug hunt 26 #1): a record saved under one channel
    /// is not asked about, taken or thrown away while another channel is
    /// signed in. Asked as the wrong account YouTube says "not there", which
    /// used to let the record go for the right account too.
    /// </summary>
    public async Task<YouTubeResume> TryResumeAsync(CancellationToken ct)
    {
        await _busy.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            // Go live got there first (or an earlier try did): taking the
            // broadcast again would start the piece and the checks again.
            if (Broadcast is not null && State is YouTubeNightState.Preparing or YouTubeNightState.WaitingForLive or YouTubeNightState.Live)
            {
                return YouTubeResume.Attached;
            }

            var record = _store.Load();

            if (record is null || record.BroadcastId.Length == 0)
            {
                NothingToGoBackTo();
                return YouTubeResume.NothingToResume;
            }

            var tonights = record.NightId == _plan.NightId;

            if (!tonights && !IsTheNightBefore(record.NightId, _plan.NightId))
            {
                _store.Clear();
                NothingToGoBackTo();
                return YouTubeResume.NothingToResume;
            }

            if (AnotherChannels(record.ChannelId, _plan.ChannelId))
            {
                NothingToGoBackTo();
                return YouTubeResume.NothingToResume;
            }

            // WHY (1 Dec 2026, bug hunt 31 lookback NL3): the hold from a Stop
            // YouTube wouldn't let go of was kept only in memory, and Stop let
            // the record go. Restarted, the night had nothing to hold, and
            // Test the stream put tonight's broadcast on air, still bound to
            // the club's key. Held again here before anything is asked, so no
            // answer still holds it; the test asks YouTube first. Not taken
            // back as tonight's night: Stop was pressed.
            if (record.StoppedStillBound)
            {
                _stillBoundId = record.BroadcastId;
                NothingToGoBackTo();
                return YouTubeResume.NothingToResume;
            }

            var broadcast = await _api.GetBroadcastAsync(record.BroadcastId, ct).ConfigureAwait(false);

            if (broadcast is null || broadcast.IsOver || (!tonights && !broadcast.IsOnAir))
            {
                _store.Clear();
                NothingToGoBackTo();
                return YouTubeResume.NothingToResume;
            }

            // WHY (30 Nov 2026, bug hunt 26 #12, lookback): see
            // LeftOnFromYesterday. Not taken as tonight's: no video, no
            // "went live", no piece. The record stays and the broadcast is
            // held so Stop can end it, and the page says what to do. Refused,
            // not NoAnswer: asking again by the clock would change nothing.
            if (IsLeftOnFromYesterday(tonights, broadcast))
            {
                Yesterdays = broadcast;
                Set(YouTubeNightState.Failed, YouTubeLight.Red, YouTubeWords.YesterdaysStillLive);
                return YouTubeResume.Refused;
            }

            // WHY (30 Nov 2026, bug hunt 27 M5): a broadcast saved with Go
            // live pressed but never bound to the club's stream (the bind got
            // no answer on venue Wi-Fi, or HeatCaller closed just before it)
            // came back as "waiting for live" with nothing bound. OBS sent to
            // the club's stream, YouTube never went live, and every Go live
            // said it was already on its way. It is bound here first; if the
            // bind fails the record stays and the night stays off, so the
            // next try (or Go live) binds it.
            if (NeedsBinding(broadcast, record.GoLivePressed, _plan.StreamId))
            {
                broadcast = await _api.BindAsync(broadcast.Id, _plan.StreamId, ct).ConfigureAwait(false);
            }

            Yesterdays = null;
            Broadcast = broadcast;

            if (broadcast.LifeCycleStatus == "live")
            {
                BecomeLive(broadcast);
            }
            else if (broadcast.IsOnAir || record.GoLivePressed)
            {
                StartWaiting();
            }
            else
            {
                Set(YouTubeNightState.Scheduled, YouTubeLight.None, null);
            }

            return YouTubeResume.Attached;
        }
        catch (YouTubeException ex)
        {
            // The record stays, so a later try can still re-attach.
            // WHY (1 Dec 2026, bug hunt 30 N1): the day's allowance gone was
            // answered Refused, which is never asked again by the clock, only
            // after the next sign-in. HeatCaller restarted mid-stream while
            // the allowance was gone never went back onto tonight's broadcast
            // once YouTube's day turned: no viewer count, Stop never ended the
            // broadcast on YouTube, and no chapters in the description.
            Said(ex, asksAgain: true);
            return ex.Failure switch
            {
                YouTubeFailure.TryLater => YouTubeResume.NoAnswer,
                YouTubeFailure.Quota => YouTubeResume.AllowanceGone,
                _ => YouTubeResume.Refused,
            };
        }
        finally
        {
            _busy.Release();
        }
    }

    /// <summary>
    /// How long to wait before the next TryResumeAsync after <paramref name="tries"/>
    /// in a row answered NoAnswer: a minute and a half, two minutes, then
    /// every five. Never sooner, so a laptop with no internet asks a handful
    /// of times an hour, not in a loop (bug hunt 26 #14). The first is longer
    /// than the quota guard's one-minute retry window, so the try is really
    /// sent, and five minutes is the guard's longest wait.
    /// </summary>
    internal static TimeSpan ResumeAgainAfter(int tries) => tries switch
    {
        <= 1 => TimeSpan.FromSeconds(90),
        2 => TimeSpan.FromMinutes(2),
        _ => TimeSpan.FromMinutes(5),
    };

    /// <summary>
    /// True when <paramref name="recordNight"/> (yyyy-MM-dd) is the race night
    /// just before <paramref name="planNight"/>: the only earlier night whose
    /// broadcast can still be on air (bug hunt 26 #12).
    /// </summary>
    internal static bool IsTheNightBefore(string? recordNight, string? planNight)
    {
        const string format = "yyyy-MM-dd";
        var culture = System.Globalization.CultureInfo.InvariantCulture;

        return DateTime.TryParseExact(recordNight, format, culture, System.Globalization.DateTimeStyles.None, out var record)
            && DateTime.TryParseExact(planNight, format, culture, System.Globalization.DateTimeStyles.None, out var plan)
            && plan.Date - record.Date == TimeSpan.FromDays(1);
    }

    /// <summary>
    /// True when a record was saved under one channel and another is signed
    /// in now. An empty id on either side can't tell, so it is false (bug
    /// hunt 26 #1).
    /// </summary>
    internal static bool AnotherChannels(string? recordChannel, string? signedInChannel) =>
        !string.IsNullOrWhiteSpace(recordChannel) && !string.IsNullOrWhiteSpace(signedInChannel)
        && !string.Equals(recordChannel.Trim(), signedInChannel.Trim(), StringComparison.Ordinal);

    /// <summary>
    /// True when a broadcast that is to go live is not bound to the club's
    /// stream (bug hunt 27 M5): Go live was pressed for it, it isn't on air
    /// (one on air or live is already taking a stream, and YouTube won't
    /// rebind it), and its bound stream is not the plan's. Pure.
    /// </summary>
    internal static bool NeedsBinding(YouTubeBroadcast broadcast, bool goLivePressed, string? planStreamId) =>
        goLivePressed
        && !string.IsNullOrWhiteSpace(planStreamId)
        && !broadcast.IsOnAir
        && !broadcast.IsOver
        && broadcast.LifeCycleStatus != "live"
        && !string.Equals(broadcast.BoundStreamId, planStreamId, StringComparison.Ordinal);

    // An earlier try said "YouTube didn't answer... HeatCaller will try
    // again" on a night that is still off. There is nothing left to try
    // for, so the words go (bug hunt 26 #14).
    private void NothingToGoBackTo()
    {
        if (_saidTryLater && State == YouTubeNightState.Off)
        {
            Set(YouTubeNightState.Off, YouTubeLight.None, null);
        }
    }

    // ---- Scheduling (S5.16) ----

    /// <summary>
    /// Makes tonight's broadcast ahead of time, so it shows on the channel as
    /// Upcoming with its link. Go live later binds this one. Re-uses one
    /// already made tonight. True when there is one.
    /// </summary>
    public async Task<bool> ScheduleAsync(DateTime startUtc, CancellationToken ct)
    {
        await _busy.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var broadcast = await FindOrMakeAsync(startUtc, goLive: false, ct).ConfigureAwait(false);
            Broadcast = broadcast;

            if (State is YouTubeNightState.Off or YouTubeNightState.Failed or YouTubeNightState.Ended)
            {
                Set(YouTubeNightState.Scheduled, YouTubeLight.None, null);
            }

            return true;
        }
        catch (YouTubeException ex)
        {
            Said(ex);
            return false;
        }
        finally
        {
            _busy.Release();
        }
    }

    // ---- Go live (S5.3) ----

    /// <summary>
    /// Finds tonight's broadcast (saved, scheduled earlier tonight) or makes
    /// one, and binds the club's stream to it. Then the caller starts OBS;
    /// TickAsync watches for live. True when it's ready for OBS.
    /// </summary>
    /// <param name="press">
    /// The director's press this is part of, when the caller made one for
    /// calls of its own before this (the Stream page's Go live asks for the
    /// club's stream first); null makes one here.
    /// </param>
    /// <param name="stopped">
    /// True once a Stop has gone ahead since the caller's Go live began (bug
    /// hunt 30 N3); null for none.
    /// </param>
    public async Task<bool> GoLiveAsync(CancellationToken ct, DirectorsPress? press = null, Func<bool>? stopped = null)
    {
        if (string.IsNullOrWhiteSpace(_plan.StreamId))
        {
            throw new InvalidOperationException("EnsureStreamAsync first: the club's stream id is needed to bind.");
        }

        await _busy.WaitAsync(ct).ConfigureAwait(false);

        // WHY (1 Dec 2026, bug hunt 30 N3): a Stop that took this night first
        // (Go live waited here behind it) was never seen, so Go live then
        // found or made a new broadcast and bound it, which sat Upcoming on
        // the channel with OBS stopped. Nothing is asked or changed now.
        if (stopped?.Invoke() == true)
        {
            _busy.Release();
            return false;
        }

        // WHY (30 Nov 2026, bug hunt 26 #19): the director's own press. After
        // an outage the calls below were refused unsent for up to five
        // minutes, behind the backoff the unattended asking had run up.
        // WHY (30 Nov 2026, bug hunt 26 #19, lookback): a press was made
        // here, after Go live's first YouTube call had already gone without
        // one. The caller's is used now, so the whole of one Go live is one
        // press: still one fresh send for each call name, and no more.
        press ??= new DirectorsPress();
        _stillBoundId = null; // Bug hunt 31 N4: Go live means to put it on air.
        _endOnceStarted = null; // Bug hunt 32 N3: so does a Go live after a Stop YouTube was still starting.

        // WHY (1 Dec 2026, bug hunt 29 lookback): only FindOrMake cleared the
        // note, and Go live pressed again on a night already Live returns
        // before it. The last press's "HeatCaller made it Unlisted" was said
        // again on the Going live card for a broadcast changed long before.
        PlanNote = null;

        try
        {
            if (State is YouTubeNightState.WaitingForLive or YouTubeNightState.Live && Broadcast is not null)
            {
                // WHY (29 Nov 2026, bug hunt 25 #21): this returned "already
                // on its way" whenever the night was Live. But the night only
                // learns YouTube ended the broadcast at its viewers check,
                // every ten minutes, while the Stream page's own check turns
                // the light red within a minute and says "Press Go live to
                // start a new one." So that press did nothing for up to ten
                // minutes and phones kept no video. While Live, Go live now
                // asks YouTube whether the broadcast is over; if it is, it is
                // let go and a new one is made below.
                // WHY (1 Dec 2026, bug hunt 29 lookback): a broadcast waiting
                // for live was never looked for, only a Live one. Deleted in
                // YouTube Studio while waiting, Go live answered "already on
                // its way" for it every press (and checked it against Who can
                // watch, an update YouTube then refused), and YouTube never
                // went live. It is asked about too now; gone or over, it is
                // let go and tonight's is found or made again below. No
                // answer still counts as "still there".
                if (!await OverOnYouTubeAsync(Broadcast.Id, ct, press).ConfigureAwait(false))
                {
                    // WHY (30 Nov 2026, bug hunt 27 M5): "already on its way"
                    // was said without looking at the binding. A broadcast
                    // waiting for live that was never bound to the club's
                    // stream (brought back after a restart, or a bind that
                    // got no answer) stayed unbound for every press, and
                    // YouTube never went live however long OBS streamed.
                    // Go live binds it now, then waits as before.
                    // WHY (1 Dec 2026, bug hunt 29 #Y1, lookback): a broadcast
                    // brought back after a restart as waiting for live never
                    // went through FindOrMake, so a Who can watch changed before
                    // the restart was never checked. Checked here too.
                    if (State == YouTubeNightState.WaitingForLive)
                    {
                        Broadcast = await MatchPlanAsync(Broadcast, null, ct, press).ConfigureAwait(false);
                    }

                    if (State == YouTubeNightState.WaitingForLive && NeedsBinding(Broadcast, goLivePressed: true, _plan.StreamId))
                    {
                        Broadcast = await _api.BindAsync(Broadcast.Id, _plan.StreamId, ct, press).ConfigureAwait(false);
                    }

                    // Pressed twice: already on its way. The caller starts
                    // OBS next, so "is it live yet?" is asked quickly again.
                    AskQuicklyAgain();

                    // The press's one fresh send goes to that asking (#19).
                    _askFresh = State == YouTubeNightState.WaitingForLive;
                    return true;
                }

                _store.Clear();
            }

            // WHY (29 Nov 2026, bug hunt 25 #21, lookback): only the
            // saved record was let go. The video id, its start times and
            // its viewer count stayed the ended broadcast's until the
            // new one was seen live - for good if it never was. Show
            // viewers opened the ended video, the count shown was the
            // old one, and a Stop while waiting noted the old video as
            // the one stopped here. (The night's peak stays: it is for
            // the whole night.)
            // WHY (30 Nov 2026, bug hunt 26 #18): this sat inside the branch
            // above, so it ran only when YouTube had ended a live broadcast.
            // Go live after HeatCaller's own Stop (a break, then on again the
            // same night), or after the night had seen the end or failed,
            // kept the first broadcast's video, start and viewer count while
            // waiting on the second, and the count for ten minutes after it
            // was live. Now every Go live that starts afresh lets them go.
            // Here, not in Stop: the chapters are written after Stop and
            // read the video and its start.
            VideoId = null;
            ActualStartUtc = null;
            ActualStartLaptopUtc = null;
            CurrentViewers = null;
            _liveAt = null;
            _lastViewers = null;

            Set(YouTubeNightState.Preparing, YouTubeLight.None, null);

            var broadcast = await FindOrMakeAsync(_api.Http.UtcNow, goLive: true, ct, press).ConfigureAwait(false);

            if (broadcast.BoundStreamId != _plan.StreamId)
            {
                broadcast = await _api.BindAsync(broadcast.Id, _plan.StreamId, ct, press).ConfigureAwait(false);
            }

            Broadcast = broadcast;

            if (broadcast.LifeCycleStatus == "live")
            {
                BecomeLive(broadcast);
            }
            else
            {
                StartWaiting();
            }

            return true;
        }
        catch (YouTubeException ex)
        {
            Said(ex);
            return false;
        }
        finally
        {
            _busy.Release();
        }
    }

    /// <summary>
    /// Whether YouTube says this broadcast is over or gone. No answer counts
    /// as "still on": a press on a bad connection must not throw away a
    /// broadcast that is live.
    /// </summary>
    private async Task<bool> OverOnYouTubeAsync(string broadcastId, CancellationToken ct, DirectorsPress? press)
    {
        try
        {
            var now = await _api.GetBroadcastAsync(broadcastId, ct, press).ConfigureAwait(false);
            return now is null || now.IsOver;
        }
        catch (YouTubeException)
        {
            return false;
        }
    }

    // ---- A broadcast found again, against the club's settings (bug hunt 29 #Y1, #Y2) ----

    /// <summary>What about a broadcast found again doesn't match tonight's plan.</summary>
    internal sealed record PlanMatch(bool SendPrivacy, bool SendStart, bool KidsDiffer, bool LatencyDiffers)
    {
        /// <summary>One liveBroadcasts.update is owed: the privacy, the start, or both.</summary>
        public bool SendUpdate => SendPrivacy || SendStart;
    }

    /// <summary>
    /// Pure: what of <paramref name="broadcast"/> differs from <paramref name="plan"/>.
    /// Only what YouTube said is compared: a field it left out is not taken
    /// as different, so nothing is sent on a guess. The start is only moved
    /// when one is asked for (Schedule pressed again, not Go live) and the
    /// broadcast isn't on air; a broadcast that is over is left alone.
    /// WHY (1 Dec 2026, bug hunt 29 #Y1): "Who can watch", "Made for kids"
    /// and the latency went to YouTube only when a broadcast was made. One
    /// found again (saved tonight, or by tonight's title) was taken as it
    /// was: a club that scheduled in the afternoon as Public, then picked
    /// Unlisted because juniors race, went live Public with nothing saying so.
    /// </summary>
    /// <param name="latencyNotTaken">
    /// YouTube refused the latency when HeatCaller made a broadcast tonight
    /// (the insert was sent again without it). A broadcast reading "normal"
    /// is then not said to differ: every new one is made the same way.
    /// WHY (1 Dec 2026, bug hunt 29 lookback): it was said to differ, with
    /// "delete the Upcoming broadcast ... then press Go live" - which made
    /// another "normal" one, and the same advice again.
    /// </param>
    internal static PlanMatch MatchAgainstPlan(YouTubeBroadcast broadcast, YouTubeNightPlan plan, DateTime? wantedStartUtc, bool latencyNotTaken = false)
    {
        if (broadcast.IsOver)
        {
            return new PlanMatch(false, false, false, false);
        }

        var privacy = broadcast.PrivacyStatus.Length > 0
            && !string.Equals(broadcast.PrivacyStatus, YouTubeLive.PrivacyFor(plan.Privacy), StringComparison.OrdinalIgnoreCase);

        // WHY (1 Dec 2026, bug hunt 29 #Y2): Schedule pressed again worked out
        // a new start, but the broadcast scheduled before kept its old one
        // on YouTube while the card said the new time.
        var start = wantedStartUtc is { } wanted
            && !broadcast.IsOnAir && broadcast.LifeCycleStatus != "live"
            && (broadcast.ScheduledStartUtc is not { } had || (had - wanted).Duration() >= TimeSpan.FromMinutes(1));

        var kids = broadcast.MadeForKids is { } k && k != plan.MadeForKids;
        var latency = broadcast.Latency.Length > 0
            && !string.Equals(broadcast.Latency, YouTubeLive.LatencyFor(plan.Latency), StringComparison.OrdinalIgnoreCase)
            && !(latencyNotTaken && IsNormalLatency(broadcast.Latency));

        return new PlanMatch(privacy, start, kids, latency);
    }

    /// <summary>YouTube's own "normal": never one HeatCaller asks for (the Latency box has Ultra-low and Low).</summary>
    internal static bool IsNormalLatency(string? latency) => string.Equals(latency?.Trim(), "normal", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Pure: the start an update sends. Google wants one on every update: the
    /// one asked for while it is ahead and the broadcast isn't on air, else
    /// the broadcast's own unchanged, else (it has none) two minutes from now
    /// (Google's clock).
    /// WHY (1 Dec 2026, bug hunt 29 lookback): a privacy change on a
    /// broadcast that was live, testing or past its start sent a start two
    /// minutes from now. Nothing needed moving, and YouTube may refuse a new
    /// start on one already on air - which made the privacy change fail
    /// with it ("couldn't change it" while juniors were on the grid). Its
    /// own start goes back as it was now.
    /// </summary>
    internal static DateTime UpdateStartFor(YouTubeBroadcast broadcast, DateTime? wantedStartUtc, DateTime googleNowUtc) =>
        wantedStartUtc is { } wanted && wanted > googleNowUtc && !broadcast.IsOnAir && broadcast.LifeCycleStatus != "live" ? wanted
        : broadcast.ScheduledStartUtc is { } had ? had
        : googleNowUtc.AddMinutes(2);

    /// <summary>
    /// What tonight's broadcast had that the club's settings don't, and what
    /// HeatCaller did about it, in plain words; null when it all matches.
    /// Set each time Go live or Schedule finds or makes the broadcast (bug hunt 29 #Y1).
    /// </summary>
    public string? PlanNote { get; private set; }

    /// <summary>YouTube refused the latency on a broadcast HeatCaller made tonight, on this night or another one this run (bug hunt 29 lookback).</summary>
    private bool LatencyNotTaken => _latencyNotTaken || _api.LatencyRefused;

    /// <summary>
    /// The club changed "Who can watch" while this night was on its way or
    /// live (the night is kept through it, StreamNightRules.KeepsTheNight):
    /// tonight's broadcast is changed to it, and from now on this night
    /// checks and makes broadcasts with it. The words for the YouTube card,
    /// or null when nothing was sent (no broadcast yet, or YouTube already
    /// has it so). One liveBroadcasts.update, only on a real change.
    /// WHY (1 Dec 2026, bug hunt 29 lookback): the kept night held the plan
    /// it was made with. Unlisted picked once live (juniors seen on the
    /// grid) never reached YouTube and nothing was said, though the box
    /// could still be changed - and a Go live pressed again "brought the
    /// broadcast into line" with the old choice.
    /// </summary>
    public async Task<string?> FollowPrivacyAsync(string privacy, CancellationToken ct)
    {
        var wanted = YouTubeLive.PrivacyFor(privacy);
        UsePrivacy(wanted);
        await _busy.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            // Re-read after the wait: a Go live may have found or let go of it meanwhile.
            if (Broadcast is not { } broadcast || broadcast.IsOver
                || !MatchAgainstPlan(broadcast, _plan, null, LatencyNotTaken).SendPrivacy)
            {
                return null;
            }

            var googleNow = _api.Http.UtcNow + (GoogleClockOffset ?? TimeSpan.Zero);

            try
            {
                // WHY (1 Dec 2026, bug hunt 31 N2): the update sent back the
                // title and description HeatCaller last read, maybe at going
                // live hours before, and an update wipes what it isn't given:
                // sponsor links or a new title typed in YouTube Studio since
                // were undone without a word. Read fresh just before, and
                // sent only if the fresh copy still needs the change.
                var press = new DirectorsPress();

                if (await _api.GetBroadcastAsync(broadcast.Id, ct, press).ConfigureAwait(false) is not { IsOver: false } fresh)
                {
                    return null;
                }

                if (!MatchAgainstPlan(fresh, _plan, null, LatencyNotTaken).SendPrivacy)
                {
                    Broadcast = fresh;
                    return null;
                }

                broadcast = fresh;
                Broadcast = await _api.UpdateBroadcastAsync(fresh, wanted, UpdateStartFor(fresh, null, googleNow), ct, press).ConfigureAwait(false);
                return YouTubeWords.PrivacyChanged(fresh.PrivacyStatus, wanted);
            }
            catch (YouTubeException)
            {
                // Said, never Said(ex): a refused change must not fail a night that is live.
                return YouTubeWords.PrivacyNotChanged(broadcast.PrivacyStatus, wanted);
            }
        }
        finally
        {
            _busy.Release();
        }
    }

    /// <summary>
    /// From now on this night checks and makes broadcasts with this Who can
    /// watch, before anything is sent: a Go live pressed while the change is
    /// on its way never brings the broadcast back to the old one.
    /// </summary>
    public void UsePrivacy(string privacy)
    {
        if (!string.Equals(_plan.Privacy, YouTubeLive.PrivacyFor(privacy), StringComparison.Ordinal))
        {
            _plan = _plan.WithPrivacy(privacy);
        }
    }

    // Brings a broadcast found again into line with the plan where YouTube
    // lets it, and says plainly what it couldn't (bug hunt 29 #Y1, #Y2).
    private async Task<YouTubeBroadcast> MatchPlanAsync(YouTubeBroadcast broadcast, DateTime? wantedStartUtc, CancellationToken ct, DirectorsPress? press)
    {
        var match = MatchAgainstPlan(broadcast, _plan, wantedStartUtc, LatencyNotTaken);
        var notes = new List<string>();

        if (match.SendUpdate)
        {
            var privacy = match.SendPrivacy || broadcast.PrivacyStatus.Length == 0 ? _plan.Privacy : broadcast.PrivacyStatus;
            var googleNow = _api.Http.UtcNow + (GoogleClockOffset ?? TimeSpan.Zero);

            try
            {
                var had = broadcast.PrivacyStatus;
                broadcast = await _api.UpdateBroadcastAsync(broadcast, privacy, UpdateStartFor(broadcast, match.SendStart ? wantedStartUtc : null, googleNow), ct, press).ConfigureAwait(false);

                if (match.SendPrivacy)
                {
                    notes.Add(YouTubeWords.PrivacyChanged(had, _plan.Privacy));
                }
            }
            catch (YouTubeException ex) when (ex.Failure != YouTubeFailure.Quota)
            {
                // The broadcast stays as YouTube has it, and its own start is what the card says.
                if (match.SendPrivacy)
                {
                    notes.Add(YouTubeWords.PrivacyNotChanged(broadcast.PrivacyStatus, _plan.Privacy));
                }
            }
        }

        if (match.KidsDiffer)
        {
            notes.Add(YouTubeWords.MadeForKidsDiffers(_plan.MadeForKids));
        }

        if (match.LatencyDiffers)
        {
            notes.Add(YouTubeWords.LatencyDiffers(broadcast.Latency, _plan.Latency, broadcast.IsOnAir || broadcast.LifeCycleStatus == "live"));
        }

        PlanNote = notes.Count == 0 ? null : string.Join(" ", notes);
        return broadcast;
    }

    private async Task<YouTubeBroadcast> FindOrMakeAsync(DateTime startUtc, bool goLive, CancellationToken ct, DirectorsPress? press = null)
    {
        PlanNote = null;

        // 1. The one saved tonight, if YouTube still has it.
        // WHY (30 Nov 2026, bug hunt 26 #12, #1): the same two rules as
        // TryResumeAsync, so a Go live pressed before the re-attach has
        // happened does not make a second broadcast beside one still live
        // from before 6am, and never takes one saved under another channel.
        // WHY (30 Nov 2026, bug hunt 27 L16): Yesterdays was let go here,
        // before the call just below that may get no answer. Go live pressed
        // over "Press Stop to end it" on venue Wi-Fi forgot yesterday's
        // broadcast, so Stop then skipped YouTube and it stayed live while
        // OBS sent. It is let go only once one of the ways below has found
        // or made tonight's (Took).
        var record = _store.Load();

        if (record is { BroadcastId.Length: > 0 } && !AnotherChannels(record.ChannelId, _plan.ChannelId))
        {
            var tonights = record.NightId == _plan.NightId;

            if (tonights || IsTheNightBefore(record.NightId, _plan.NightId))
            {
                var saved = await _api.GetBroadcastAsync(record.BroadcastId, ct, press).ConfigureAwait(false);

                if (saved is { IsOver: false } && (tonights || saved.IsOnAir))
                {
                    // WHY (30 Nov 2026, bug hunt 26 #12, lookback): see
                    // LeftOnFromYesterday. It is held so Stop can end it, and
                    // nothing is made beside it: OBS is still sending to the
                    // club's one stream, which a second broadcast would take.
                    if (IsLeftOnFromYesterday(tonights, saved))
                    {
                        Yesterdays = saved;
                        throw new YouTubeException(YouTubeFailure.Refused, "yesterdayStillLive");
                    }

                    // Bug hunt 29 #Y1, #Y2: the club's settings, and a new start when Schedule asks for one.
                    saved = await MatchPlanAsync(saved, goLive ? null : startUtc, ct, press).ConfigureAwait(false);
                    return Took(saved, goLive || record.GoLivePressed);
                }

                // YouTube answered, and the one held as yesterday's is over
                // or gone (ended in YouTube Studio, say): nothing to Stop.
                if (Yesterdays?.Id == record.BroadcastId)
                {
                    Yesterdays = null;
                }
            }
        }

        // 2. One made earlier tonight (scheduled in the afternoon, or by a
        //    timed-out insert), found by tonight's title.
        if (TonightsBroadcast(await _api.ListMyOpenBroadcastsAsync(ct, press).ConfigureAwait(false), _plan.Title) is { } found)
        {
            // Bug hunt 29 #Y1, #Y2: made earlier, perhaps with other settings.
            found = await MatchPlanAsync(found, goLive ? null : startUtc, ct, press).ConfigureAwait(false);
            return Took(found, goLive);
        }

        // 3. A new one. An insert isn't safe to retry: if it timed out, it may
        //    have worked, so look for it before trying once more (S5.12).
        var request = new BroadcastRequest
        {
            Title = _plan.Title,
            ScheduledStartUtc = startUtc,
            Privacy = _plan.Privacy,
            MadeForKids = _plan.MadeForKids,
            Latency = _plan.Latency,
        };

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var made = await _api.InsertBroadcastAsync(request, ct, press).ConfigureAwait(false);
                DroppedOptions = made.DroppedOptions;
                _latencyNotTaken |= made.DroppedOptions.Contains("latencyPreference");
                return Took(made.Broadcast, goLive);
            }
            catch (YouTubeException ex) when (ex.TimedOut)
            {
                if (TonightsBroadcast(await _api.ListMyOpenBroadcastsAsync(ct, press).ConfigureAwait(false), _plan.Title) is { } after)
                {
                    return Took(after, goLive);
                }

                if (attempt >= 1)
                {
                    throw;
                }
            }
        }
    }

    // Tonight's is found or made: only now is yesterday's let go (bug hunt 27 L16).
    private YouTubeBroadcast Took(YouTubeBroadcast broadcast, bool goLive)
    {
        Yesterdays = null;
        Keep(broadcast, goLive);
        return broadcast;
    }

    // Saved the moment the id is known (S5.12).
    private void Keep(YouTubeBroadcast broadcast, bool goLive)
    {
        _store.Save(new YouTubeNightRecord
        {
            NightId = _plan.NightId,
            BroadcastId = broadcast.Id,
            Title = broadcast.Title,
            StreamId = _plan.StreamId,
            Laptop = _plan.Laptop,
            GoLivePressed = goLive,
            SavedUtc = _api.Http.UtcNow,
            ActualStartUtc = broadcast.ActualStartUtc,
            ChannelId = _plan.ChannelId,
        });
    }

    // ---- While it runs (S5.4, S5.5, S5.17) ----

    /// <summary>
    /// Asks YouTube whatever is owed now (Due). Call it every second or so; it
    /// does nothing most of the time, and nothing at all while another call
    /// is still running.
    /// </summary>
    public async Task TickAsync(CancellationToken ct)
    {
        if (!await _busy.WaitAsync(0, ct).ConfigureAwait(false))
        {
            return;
        }

        // Bug hunt 30 N1: when the viewers ask last went, and whether it went this tick.
        (TimeSpan? At, bool Asked) viewersBefore = (null, false);

        try
        {
            var now = _api.Http.Monotonic;
            var due = Due(State, now, _lastLiveCheck, _liveAt, _healthChecked, _lastViewers, _waitingSince, _poorHealthAt, _sendingSince, _lastStreamCheck);

            if (Broadcast is null || due == YouTubeDue.Nothing)
            {
                return;
            }

            if (due.HasFlag(YouTubeDue.LiveCheck))
            {
                _lastLiveCheck = now;

                // WHY (30 Nov 2026, bug hunt 26 #19): after an outage this
                // asking was held back for up to five minutes by its own
                // backoff, so a stream that went live when the Wi-Fi came
                // back was not seen for that long. The first ask after Go
                // live is pressed again, or after OBS is seen to begin
                // streaming, is sent whatever the backoff says. Every other
                // ask keeps the backoff and the three-a-minute limit.
                var fresh = _askFresh ? new DirectorsPress() : null;
                _askFresh = false;
                var broadcast = await _api.GetBroadcastAsync(Broadcast.Id, ct, fresh).ConfigureAwait(false);

                if (broadcast is null)
                {
                    // WHY (1 Dec 2026, bug hunt 31 lookback NL1): the copy
                    // still read Upcoming and bound, so Test the stream was
                    // held all night by a broadcast deleted in YouTube Studio.
                    Broadcast = Broadcast with { BoundStreamId = string.Empty };
                    _store.Clear();
                    Set(YouTubeNightState.Failed, YouTubeLight.Red, YouTubeWords.BroadcastGone);
                    return;
                }

                Broadcast = broadcast;
                Recovered();

                if (broadcast.IsOver)
                {
                    // WHY (1 Dec 2026, bug hunt 32 lookback NL1): a broadcast
                    // Stop found still starting, then over (YouTube ended it
                    // itself), ended with no words, so both cards kept "HeatCaller
                    // ends it as soon as YouTube has" all night. Said ended now.
                    var stopWaited = _endOnceStarted == broadcast.Id;
                    _endOnceStarted = null;
                    _store.Clear();
                    Set(YouTubeNightState.Ended, YouTubeLight.None, stopWaited ? EndedOnceStartedWords : null);
                }
                else if (_endOnceStarted == broadcast.Id)
                {
                    // Bug hunt 32 N3: Stop was pressed while YouTube was still
                    // starting it. Ended now YouTube has, never taken as live:
                    // no piece, no Watch live.
                    if (!StillStarting(broadcast))
                    {
                        await StopHeldAsync(null, ct).ConfigureAwait(false);
                    }
                }
                else if (broadcast.LifeCycleStatus == "live")
                {
                    BecomeLive(broadcast);
                }
                else if (_waitingSince is { } since && now - since >= SlowToGoLive)
                {
                    Set(State, YouTubeLight.Amber, YouTubeWords.NotLiveYet);
                }
            }

            // Phase 2 lookback: not while YouTube isn't answering (an outage
            // already said). Asking about the stream then only spends a send
            // past the backoff that the live check is kept to.
            if (due.HasFlag(YouTubeDue.StreamCheck) && State == YouTubeNightState.WaitingForLive && _sendingSince is { } sending && !_saidTryLater)
            {
                await WatchTheStreamAsync(now, now - sending, ct).ConfigureAwait(false);
            }

            if (due.HasFlag(YouTubeDue.HealthCheck))
            {
                // Marked done only once answered: a dropped call mustn't use up
                // the night's only health check.
                if (_healthChecked)
                {
                    // Asking again after a poor answer: one that gets no
                    // answer waits its ten minutes like any other.
                    _poorHealthAt = now;
                }

                var stream = await _api.GetStreamAsync(_plan.StreamId, ct).ConfigureAwait(false);
                _healthChecked = true;
                var (light, words) = ForHealth(stream?.HealthStatus);

                // An answer that says nothing about the picture keeps the last one that did.
                if (light != YouTubeLight.None)
                {
                    _healthLight = light;
                    _healthWords = words;
                }

                _poorHealthAt = _healthLight is YouTubeLight.Amber or YouTubeLight.Red ? now : null;
                Set(State, _healthLight, _healthWords);
            }

            if (due.HasFlag(YouTubeDue.Viewers) && VideoId is { } video)
            {
                viewersBefore = (_lastViewers, true);
                _lastViewers = now;
                var status = await _api.GetVideoStatusAsync(video, ct).ConfigureAwait(false);
                Recovered();

                if (status?.ConcurrentViewers is { } viewers)
                {
                    CurrentViewers = viewers;
                    PeakViewers = Math.Max(PeakViewers, viewers);
                    Changed?.Invoke();
                }

                if (status?.ActualEndUtc is not null)
                {
                    // YouTube ended it itself (enableAutoStop, OBS gone too long).
                    _store.Clear();
                    Set(YouTubeNightState.Ended, YouTubeLight.None, null);
                }
            }
        }
        catch (YouTubeException ex)
        {
            // WHY (1 Dec 2026, bug hunt 30 N1): a viewers ask refused for the
            // day's allowance still counted as asked, so once YouTube's day
            // turned the count and the light waited up to ten minutes more.
            // It stays due: while the allowance is gone the quota guard
            // refuses it unsent, and the first tick after it is back asks.
            if (ex.Failure == YouTubeFailure.Quota && viewersBefore.Asked)
            {
                _lastViewers = viewersBefore.At;
            }

            Said(ex, asksAgain: true);
        }
        finally
        {
            _busy.Release();
        }
    }

    // ---- Stop (S5.7) ----

    /// <summary>
    /// Stop left tonight's broadcast Upcoming and YouTube wouldn't let go of
    /// its stream, so anything sent on the club's key would put it on air
    /// (bug hunt 31 N4). Test the stream is held while it is (asking YouTube
    /// again first, LetGoOfTheStreamAsync); Go live clears it.
    /// </summary>
    public bool StillBound => _stillBoundId is not null;

    private volatile string? _stillBoundId;

    /// <summary>
    /// Asks YouTube, before Test the stream, whether tonight's broadcast
    /// still holds the club's stream, and lets go of it if it does (bug hunt
    /// 31 N4). Free when nothing is held: let go now, never bound, deleted
    /// in YouTube Studio, or over. Nothing is asked, and nothing let go,
    /// while Go live is on its way or live: that is the stream it is for.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 31 lookback NL1): only a hold from a
    /// refused Stop was asked about again. A hold read off the night's own
    /// copy of the broadcast (Failed or QuotaGone with it Upcoming and bound)
    /// never was, and that copy is never let go: a broadcast deleted in
    /// YouTube Studio while Go live waited, or one Stop found gone, over or
    /// just ended, still read "ready" and bound, so the test was refused for
    /// the rest of the night with nothing holding the stream. Every hold is
    /// asked about now, and only YouTube's answer holds the test.
    /// </remarks>
    public async Task<YouTubeStreamHold> LetGoOfTheStreamAsync(CancellationToken ct)
    {
        await _busy.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (State is YouTubeNightState.Preparing or YouTubeNightState.WaitingForLive or YouTubeNightState.Live)
            {
                return YouTubeStreamHold.Free;
            }

            // Bug hunt 31 lookback NL3: the marked record too, so a Go live
            // after a restart that cleared the hold in memory and then got no
            // answer doesn't let the test start the broadcast still bound.
            // WHY (1 Dec 2026, bug hunt 32 N1, N2): only those three. Go live
            // saves tonight's record before it binds, and the night takes its
            // copy only once the bind answers. A restart whose look-up got no
            // answer, or a bind whose answer was lost, left the broadcast
            // bound with no copy and an unmarked record, so the test went out
            // on the club's key and started tonight's broadcast with no
            // question. Tonight's record with Go live pressed is asked about too.
            var saved = _store.Load();
            var id = StreamHoldToAsk(_stillBoundId, Broadcast, saved, _plan.NightId, _plan.ChannelId);

            if (id is null)
            {
                return YouTubeStreamHold.Free;
            }

            var press = new DirectorsPress();
            var now = await _api.GetBroadcastAsync(id, ct, press).ConfigureAwait(false);

            if (now is not null && !now.IsOver && !now.IsOnAir && now.BoundStreamId is { Length: > 0 })
            {
                try
                {
                    now = await _api.UnbindAsync(id, ct, press).ConfigureAwait(false);
                }
                catch (YouTubeException)
                {
                    // YouTube answered that it holds the stream, and wouldn't let go.
                    return YouTubeStreamHold.Held;
                }
            }

            if (StillHeldAfterStop(now))
            {
                return YouTubeStreamHold.Held;
            }

            _stillBoundId = null;

            // So the night's own copy no longer holds the test either (StreamNightRules.HoldsTheStream).
            if (Broadcast is { } mine && mine.Id == id)
            {
                Broadcast = mine with { BoundStreamId = string.Empty };
            }

            // Bug hunt 31 lookback NL3: the hold kept for a restart is let go too.
            if (_store.Load() is { StoppedStillBound: true } record && record.BroadcastId == id)
            {
                _store.Clear();
            }
            else if (_store.Load() is { GoLivePressed: true } pressed && pressed.BroadcastId == id)
            {
                // Bug hunt 32 N1, N2: let go of its stream, it is no longer
                // waiting to go live, so the next look-up (or a restart) does
                // not bind it to the club's key again while the test sends.
                // Go live binds it again.
                pressed.GoLivePressed = false;
                _store.Save(pressed);
            }

            return YouTubeStreamHold.Free;
        }
        catch (YouTubeException ex)
        {
            // Still held: the test waits, and says why (bug hunt 31 lookback NL2).
            return ex.Failure == YouTubeFailure.Quota ? YouTubeStreamHold.AllowanceGone : YouTubeStreamHold.NoAnswer;
        }
        finally
        {
            _busy.Release();
        }
    }

    /// <summary>
    /// Whether a broadcast YouTube gave back still holds the club's stream,
    /// so a stream sent on the club's key would start it (bug hunt 31 N4).
    /// Gone or over holds nothing. Pure.
    /// </summary>
    internal static bool StillHeldAfterStop(YouTubeBroadcast? now) =>
        now is { IsOver: false } && (now.IsOnAir || now.BoundStreamId is { Length: > 0 });

    /// <summary>
    /// The broadcast to ask YouTube about before Test the stream, or null for
    /// none (bug hunt 32 N1, N2): a refused Stop's hold, the night's own copy
    /// still Upcoming and bound, a saved record Stop marked, or tonight's saved
    /// record with Go live pressed (bound on YouTube though the night never
    /// took its copy). Never another channel's record, nor another night's. Pure.
    /// </summary>
    internal static string? StreamHoldToAsk(
        string? stillBoundId, YouTubeBroadcast? broadcast, YouTubeNightRecord? record, string nightId, string? channelId) =>
        stillBoundId
        ?? (StreamNightRules.HoldsTheStream(broadcast) ? broadcast!.Id : null)
        ?? (record is { BroadcastId.Length: > 0 } r && !AnotherChannels(r.ChannelId, channelId)
            && (r.StoppedStillBound || (r.GoLivePressed && r.NightId == nightId)) ? r.BroadcastId : null);

    /// <summary>
    /// Tonight's broadcast as the saved record names it, when Go live was
    /// pressed for it but the night holds no copy (bug hunt 32 N2): a bind
    /// whose answer was lost, or a restart whose look-up got no answer. Stop
    /// ends it on YouTube all the same.
    /// </summary>
    public string? SavedGoLiveId =>
        Broadcast is null && Yesterdays is null && _store.Load() is { GoLivePressed: true, BroadcastId.Length: > 0 } r
        && r.NightId == _plan.NightId && !AnotherChannels(r.ChannelId, _plan.ChannelId) ? r.BroadcastId : null;

    /// <summary>
    /// YouTube is starting this broadcast but it isn't live yet (bug hunt 32
    /// N3): YouTube won't end it until it is. Pure.
    /// </summary>
    internal static bool StillStarting(YouTubeBroadcast? broadcast) =>
        broadcast?.LifeCycleStatus is "liveStarting" or "testStarting";

    /// <summary>Stop's words while YouTube is still starting tonight's broadcast (bug hunt 32 N3).</summary>
    internal const string StillStartingWords =
        "YouTube was still starting tonight's broadcast, so it couldn't end it yet. HeatCaller ends it as soon as YouTube has.";

    /// <summary>The words once a broadcast Stop found still starting has ended (bug hunt 32 lookback NL1).</summary>
    internal const string EndedOnceStartedWords = "Tonight's YouTube broadcast has ended.";

    /// <summary>Stop found tonight's broadcast still starting and ends it once YouTube has (bug hunt 32 N3, lookback NL1).</summary>
    public bool EndsOnceStarted => _endOnceStarted is not null;

    // Bug hunt 32 N3: a Stop came while YouTube was still starting this
    // broadcast; the live check ends it the moment YouTube has started it,
    // instead of taking it as live. Go live clears it.
    private volatile string? _endOnceStarted;

    /// <summary>
    /// Ends tonight's broadcast. One that never went live is left on the
    /// channel as Upcoming, and the page says so. True when nothing is left
    /// on air. The caller stops OBS too when ObsStartStopWithGoLive is on.
    /// </summary>
    public async Task<bool> StopAsync(CancellationToken ct)
    {
        await _busy.WaitAsync(ct).ConfigureAwait(false);

        // WHY (30 Nov 2026, bug hunt 26 #19): the director's own press. After
        // an outage Stop was refused unsent for up to five minutes, behind
        // the backoff the unattended asking had run up, and the broadcast
        // stayed on air.
        var press = new DirectorsPress();

        try
        {
            return await StopHeldAsync(press, ct).ConfigureAwait(false);
        }
        finally
        {
            _busy.Release();
        }
    }

    /// <summary>StopAsync's work, with the night's lock held: by Stop, or by the live check ending a broadcast Stop found still starting (bug hunt 32 N3).</summary>
    private async Task<bool> StopHeldAsync(DirectorsPress? press, CancellationToken ct)
    {
        try
        {
            // WHY (30 Nov 2026, bug hunt 26 #12, lookback): a broadcast left
            // on since yesterday is not tonight's (it is never in Broadcast),
            // and the page tells the director to press Stop to end it. Stop
            // ends it.
            var yesterdays = Yesterdays is not null;

            // Bug hunt 32 lookback NL1: the end Stop waited for, so it is said.
            var stopWaited = !yesterdays && _endOnceStarted is { } waited && waited == Broadcast?.Id;

            // WHY (1 Dec 2026, bug hunt 32 N2): with no copy of tonight's
            // broadcast (a bind whose answer was lost, or a restart whose
            // look-up got no answer) Stop never reached YouTube and kept the
            // record, so the broadcast stayed bound to the club's key and the
            // next start-up took the night back as waiting to go live,
            // though Stop was pressed. The saved record names it.
            var heldId = (Yesterdays ?? Broadcast)?.Id ?? SavedGoLiveId;

            if (heldId is null)
            {
                Set(YouTubeNightState.Off, YouTubeLight.None, null);
                return true;
            }

            var now = await _api.GetBroadcastAsync(heldId, ct, press).ConfigureAwait(false);
            string? words = yesterdays ? YouTubeWords.YesterdaysEnded : null;

            if (now is not null && !now.IsOver)
            {
                if (now.IsOnAir)
                {
                    if (!await _api.CompleteAsync(now.Id, ct, press).ConfigureAwait(false))
                    {
                        // WHY (1 Dec 2026, bug hunt 32 N3): YouTube only ends a
                        // broadcast that is live, so a Stop in the seconds it
                        // was still starting was refused with "Paste tonight's
                        // link by hand", which nothing was wrong with. Then the
                        // live check saw it go live, opened a piece and gave
                        // phones Watch live for a stream already stopped. It is
                        // ended as soon as YouTube has started it now.
                        var after = yesterdays ? null : await _api.GetBroadcastAsync(now.Id, ct, press).ConfigureAwait(false);

                        if (StillStarting(after))
                        {
                            Broadcast = after;
                            _endOnceStarted = after!.Id;
                            _waitingSince = _api.Http.Monotonic;
                            _lastLiveCheck = _waitingSince;
                            Set(YouTubeNightState.WaitingForLive, YouTubeLight.Amber, StillStartingWords);
                            return false;
                        }

                        Set(State, YouTubeLight.Amber, YouTubeWords.SomethingElse);
                        return false;
                    }
                }
                else
                {
                    words = YouTubeWords.NeverWentLive;

                    // WHY (1 Dec 2026, bug hunt 31 N4): left bound to the
                    // club's stream, set to start and stop by itself, so a
                    // Test the stream after Stop put tonight's broadcast on
                    // air under tonight's title and YouTube ended it when the
                    // test stopped. Let go of its stream; Go live binds it
                    // again. If YouTube won't, the test is held (StillBound).
                    if (now.BoundStreamId is { Length: > 0 })
                    {
                        try
                        {
                            var unbound = await _api.UnbindAsync(now.Id, ct, press).ConfigureAwait(false);
                            _stillBoundId = StillHeldAfterStop(unbound) ? now.Id : null;

                            if (!yesterdays && Broadcast is { } mine && mine.Id == now.Id)
                            {
                                Broadcast = mine with { BoundStreamId = unbound.BoundStreamId };
                            }
                        }
                        catch (YouTubeException)
                        {
                            _stillBoundId = now.Id;
                        }
                    }
                }
            }

            // WHY (1 Dec 2026, bug hunt 31 lookback NL1): found gone or over,
            // or just ended (YouTube started it before the live check saw
            // it), the night's copy still read Upcoming and bound, and held
            // Test the stream all night with nothing holding the stream.
            // Only a refused let-go holds it now (StillBound).
            if (!yesterdays && Broadcast is { BoundStreamId.Length: > 0 } copy && _stillBoundId != copy.Id)
            {
                Broadcast = copy with { BoundStreamId = string.Empty };
            }

            // WHY (1 Dec 2026, bug hunt 31 lookback NL3): the record was let
            // go even when YouTube wouldn't let go of the stream, so after a
            // restart nothing held Test the stream. Kept, marked, until the
            // test sees it let go (LetGoOfTheStreamAsync) or Go live takes it.
            if (!yesterdays && _stillBoundId is { } stillBound)
            {
                _store.Save(new YouTubeNightRecord
                {
                    NightId = _plan.NightId,
                    BroadcastId = stillBound,
                    Title = now?.Title ?? string.Empty,
                    StreamId = _plan.StreamId,
                    Laptop = _plan.Laptop,
                    GoLivePressed = false,
                    SavedUtc = _api.Http.UtcNow,
                    ChannelId = _plan.ChannelId,
                    StoppedStillBound = true,
                });
            }
            else
            {
                _store.Clear();
            }

            Yesterdays = null;
            _endOnceStarted = null;

            // WHY (1 Dec 2026, bug hunt 32 lookback NL1): the live check ended
            // a broadcast Stop found still starting with no words: it had
            // gone live first, so nothing was said, and both cards kept
            // "HeatCaller ends it as soon as YouTube has" for the rest of the
            // night. The director may have pressed Stop again or gone to
            // YouTube Studio. Said ended now.
            if (stopWaited && words is null)
            {
                words = EndedOnceStartedWords;
            }

            Set(YouTubeNightState.Ended, YouTubeLight.None, words);
            return true;
        }
        catch (YouTubeException ex)
        {
            Said(ex, stopPressed: true);
            return false;
        }
    }

    // ---- Plumbing ----

    private void StartWaiting()
    {
        // Phase 2: a new wait isn't watched until OBS is seen sending for it (ObsStartedSendingAsync).
        _sendingSince = null;
        _waitingSince = _api.Http.Monotonic;
        _lastLiveCheck = _waitingSince;
        Set(YouTubeNightState.WaitingForLive, YouTubeLight.Amber, null);
    }

    /// <summary>
    /// OBS has just been started (or Go live pressed again) while waiting
    /// for live: the wait counts from now, so YouTube is asked every 10 s
    /// again. Does nothing unless the night is waiting for live.
    /// WHY (29 Nov 2026, bug hunt 25 #44, lookback): the slower asking was
    /// counted from the first Go live and never started again. With OBS
    /// started ten minutes late YouTube was live for up to a minute - five
    /// after an hour's wait - before HeatCaller asked: the light stayed
    /// amber with "check OBS is streaming", the piece had no video and
    /// phones had no Watch live, though Go live had just said "a few
    /// seconds". The last ask is left as it was, so one already owed is not
    /// put off; a director who never starts OBS still gets the slow asking,
    /// as nothing here runs by itself.
    /// </summary>
    private void AskQuicklyAgain()
    {
        if (State != YouTubeNightState.WaitingForLive)
        {
            return;
        }

        _waitingSince = _api.Http.Monotonic;

        // "Not live yet, check OBS" was about the wait that has just ended.
        if (Words == YouTubeWords.NotLiveYet)
        {
            Set(State, YouTubeLight.Amber, null);
        }
    }

    /// <summary>
    /// The same for OBS started by hand: the flow calls this when it sees
    /// OBS begin to stream. False when the night was busy with another
    /// call, so the caller asks again on its next tick.
    /// </summary>
    internal async Task<bool> ObsStartedSendingAsync(CancellationToken ct)
    {
        if (!await _busy.WaitAsync(0, ct).ConfigureAwait(false))
        {
            return false;
        }

        try
        {
            AskQuicklyAgain();

            // Phase 2: the club's stream is watched from now (WaitStepFor).
            if (State == YouTubeNightState.WaitingForLive)
            {
                _sendingSince = _api.Http.Monotonic;
                _lastStreamCheck = null;
            }

            // Bug hunt 26 #19: OBS beginning to stream earns the next "is it
            // live yet?" one send past the backoff - but OBS can stop and
            // start by itself on a bad connection, so never more than once
            // in the guard's retry window.
            var now = _api.Http.Monotonic;

            if (State == YouTubeNightState.WaitingForLive && (_freshAskAt is not { } last || now - last >= QuotaGuard.RetryWindow))
            {
                _askFresh = true;
                _freshAskAt = now;
            }

            return true;
        }
        finally
        {
            _busy.Release();
        }
    }

    /// <summary>One look at the club's stream while waiting for live (phase 2, WaitStepFor).</summary>
    private async Task WatchTheStreamAsync(TimeSpan now, TimeSpan sendingFor, CancellationToken ct)
    {
        _lastStreamCheck = now;
        var stream = await _api.GetStreamAsync(_plan.StreamId, ct).ConfigureAwait(false);

        if (Broadcast is not { } broadcast)
        {
            return;
        }

        // The picture came back: the red "not getting it" was about before
        // (phase 2 lookback: also when this same look moves it live).
        if (Words == YouTubeWords.NoPictureFromObs && string.Equals(stream?.StreamStatus, "active", StringComparison.OrdinalIgnoreCase))
        {
            Set(State, YouTubeLight.Amber, null);
        }

        switch (WaitStepFor(stream?.StreamStatus, broadcast.LifeCycleStatus, sendingFor, _movedLiveId == broadcast.Id))
        {
            case WaitStep.NoPicture:
                Set(State, YouTubeLight.Red, YouTubeWords.NoPictureFromObs);
                break;

            case WaitStep.NudgeLive:
                _movedLiveId = broadcast.Id;
                StreamJournal.Note($"YouTube has the picture but broadcast {broadcast.Id} is {broadcast.LifeCycleStatus}: HeatCaller moves it live.");

                try
                {
                    if (await _api.TransitionLiveAsync(broadcast.Id, ct).ConfigureAwait(false) is { } moved)
                    {
                        Broadcast = moved;

                        if (moved.LifeCycleStatus == "live")
                        {
                            BecomeLive(moved);
                        }
                    }
                }
                catch (YouTubeException)
                {
                    // Written by the flight recorder. YouTube's auto start may
                    // still take it live; the asking goes on.
                }

                break;

            default:
                break;
        }
    }

    private void BecomeLive(YouTubeBroadcast broadcast)
    {
        var start = broadcast.ActualStartUtc ?? (_api.Http.UtcNow + (GoogleClockOffset ?? TimeSpan.Zero));

        VideoId = broadcast.Id;
        ActualStartUtc = start;
        ActualStartLaptopUtc = _api.Http.ToLaptopUtc(start);
        _liveAt = _api.Http.Monotonic;
        _healthChecked = false;
        _healthLight = YouTubeLight.Green;
        _healthWords = null;
        _poorHealthAt = null;
        _lastViewers = null;

        var record = _store.Load();

        if (record is not null && record.BroadcastId == broadcast.Id)
        {
            record.ActualStartUtc = start;
            record.GoLivePressed = true;
            _store.Save(record);
        }

        Set(YouTubeNightState.Live, YouTubeLight.Green, null);
        WentLive?.Invoke();
    }

    /// <param name="asksAgain">
    /// HeatCaller asks again by itself after this (the tick, and going back
    /// onto tonight's broadcast). False for anything a person pressed.
    /// WHY (30 Nov 2026, bug hunt 26 #19, lookback): a call held back by
    /// HeatCaller's own wait said "waiting... before it asks again" after Go
    /// live, Stop and Schedule too, where nothing asks again.
    /// </param>
    /// <param name="stopPressed">The director's Stop was refused (bug hunt 30 lookback NL2).</param>
    private void Said(YouTubeException ex, bool asksAgain = false, bool stopPressed = false)
    {
        switch (ex.Failure)
        {
            case YouTubeFailure.Quota:
                // WHY (1 Dec 2026, bug hunt 30 N1): this set QuotaGone whatever
                // the night was, a Live one included, and nothing ever set it
                // back: the tick only asks a night waiting for live or live,
                // so the viewer count froze and the YouTube row stayed amber
                // for the rest of the night after YouTube's day turned, and
                // Sign out and Switch channel were let through mid-stream. A
                // night on its way or on air keeps its state now, with the
                // allowance words; the first answer after YouTube's day turns
                // puts the light back (Recovered).
                var after = StateAfterQuota(State, Broadcast is not null, stopPressed);

                if (after != State || Light != YouTubeLight.Amber || Words != YouTubeWords.QuotaGone)
                {
                    Set(after, YouTubeLight.Amber, YouTubeWords.QuotaGone);
                }

                _saidTryLater = after != YouTubeNightState.QuotaGone;
                break;

            case YouTubeFailure.TryLater:
                // Keep where it was: the next tick tries again.
                Set(
                    State == YouTubeNightState.Preparing ? YouTubeNightState.Off : State,
                    YouTubeLight.Amber,
                    asksAgain && ex.Reason == "waitingToAskAgain" ? YouTubeWords.WaitingToAskAgain : ex.Message);
                _saidTryLater = true;
                break;

            default:
                Set(YouTubeNightState.Failed, YouTubeLight.Red, ex.Message);
                break;
        }
    }

    /// <summary>
    /// YouTube answered again after a call that got no answer: the light goes
    /// back to what the night really is.
    /// WHY (29 Nov 2026, bug hunt 25 #22): one viewers check that got no
    /// answer set the light amber with "YouTube didn't answer... HeatCaller
    /// will try again", and nothing ever set it back - the checks after it
    /// worked and only updated the viewer count. The Stream page, Race
    /// Control's stream light and Ready to race said it for the rest of the
    /// night over a stream that was fine.
    /// </summary>
    private void Recovered()
    {
        if (!_saidTryLater)
        {
            return;
        }

        if (State == YouTubeNightState.Live)
        {
            Set(State, _healthLight, _healthWords);
        }
        else if (State == YouTubeNightState.WaitingForLive)
        {
            Set(State, YouTubeLight.Amber, null);
        }
    }

    /// <summary>
    /// The night's state once YouTube says the day's allowance is gone (bug
    /// hunt 30 N1): a broadcast waiting for live or live stays so, as it is
    /// still on its way or on air; anything else is QuotaGone. Pure.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 30 lookback NL2): a Stop refused for the
    /// allowance kept a Live night Live too. Stop still stopped OBS and the
    /// piece ended, but a Live night is always busy and never let go, so
    /// Sign out, Switch channel, the Advanced sign-in details and Schedule
    /// were refused for the rest of the night with nothing going out. A Stop
    /// refused for the allowance leaves the night saying the allowance is
    /// gone, as before N1: busy only while a piece of tonight's stream is
    /// open (StreamNightRules.YouTubeBusyFor), the record kept so a later
    /// Stop can still end the broadcast.
    /// </remarks>
    internal static YouTubeNightState StateAfterQuota(YouTubeNightState state, bool holdsBroadcast, bool stopPressed = false) =>
        !stopPressed && holdsBroadcast && state is YouTubeNightState.WaitingForLive or YouTubeNightState.Live ? state : YouTubeNightState.QuotaGone;

    private void Set(YouTubeNightState state, YouTubeLight light, string? words)
    {
        _saidTryLater = false;
        State = state;
        Light = light;
        Words = words;

        // Phase 0 (3 Dec 2026): tonight's YouTube night as HeatCaller sees it, when it changes.
        StreamJournal.Changed("youtube night", $"YouTube night: {state}, light {light}" + (Broadcast is { } b ? $", broadcast {b.Id}" : string.Empty) + (words is { Length: > 0 } w ? $" - {w}" : string.Empty) + ".");
        Changed?.Invoke();
    }
}
