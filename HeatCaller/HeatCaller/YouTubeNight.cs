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

    /// <summary>Bound; the caller starts OBS. Asking YouTube every 10 s until it's live (S5.4).</summary>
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

    /// <summary>liveBroadcasts.list: is it live yet? Every 10 s while waiting (S5.4).</summary>
    LiveCheck = 1,

    /// <summary>liveStreams.list: is YouTube getting the picture? Once, a minute after live (S5.5, S5.10).</summary>
    HealthCheck = 2,

    /// <summary>videos.list: how many are watching? Every 10 minutes while live (S5.17).</summary>
    Viewers = 4,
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

    /// <summary>Tonight's plan from the club's settings: title from the club name and the race night (6am to 6am).</summary>
    internal static YouTubeNightPlan For(AppSettings settings, string? clubName, DateTime nowLocal) => new()
    {
        Title = BroadcastTitle.For(clubName, nowLocal),
        NightId = NightIdFor(nowLocal),
        StreamId = settings.YouTubeReusableStreamId,
        Privacy = YouTubeLive.PrivacyFor(settings.YouTubePrivacy),
        MadeForKids = settings.YouTubeMadeForKids,
        Latency = YouTubeLive.LatencyFor(settings.YouTubeLatency),
    };

    internal static string NightIdFor(DateTime nowLocal) =>
        TonightAtTheTrack.NightOf(nowLocal).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// TONIGHT'S YOUTUBE BROADCAST (28 Nov 2026, stream setup plan S5.3-S5.7,
/// S5.12, S5.16, S5.17, network review N1 and N8).
///
/// WHY a state machine driven from outside: the Stream page calls TickAsync
/// on its own timer, and Due (a pure rule) says what is owed - a live
/// check every 10 s while waiting, one health check a minute after live,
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

    private readonly YouTubeLive _api;
    private readonly IYouTubeNightStore _store;
    private readonly YouTubeNightPlan _plan;
    private readonly SemaphoreSlim _busy = new(1, 1);

    private TimeSpan? _lastLiveCheck;
    private TimeSpan? _waitingSince;
    private TimeSpan? _liveAt;
    private TimeSpan? _lastViewers;
    private bool _healthChecked;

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

    /// <summary>Raised once, when YouTube says live: start the piece at ActualStartLaptopUtc with VideoId.</summary>
    public event Action? WentLive;

    // ---- The pure rules ----

    /// <summary>What is owed now. Times are on the monotonic clock.</summary>
    internal static YouTubeDue Due(
        YouTubeNightState state, TimeSpan now, TimeSpan? lastLiveCheck, TimeSpan? liveAt, bool healthChecked, TimeSpan? lastViewers)
    {
        var due = YouTubeDue.Nothing;

        if (state == YouTubeNightState.WaitingForLive && (lastLiveCheck is null || now - lastLiveCheck >= LiveCheckEvery))
        {
            due |= YouTubeDue.LiveCheck;
        }

        if (state == YouTubeNightState.Live && liveAt is { } live)
        {
            if (!healthChecked && now - live >= HealthCheckAfter)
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
    internal static async Task<YouTubeStream> EnsureStreamAsync(YouTubeLive api, string? savedStreamId, string title, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(savedStreamId)
            && await api.GetStreamAsync(savedStreamId.Trim(), ct).ConfigureAwait(false) is { } kept)
        {
            return kept;
        }

        return await api.InsertReusableStreamAsync(title, ct).ConfigureAwait(false);
    }

    // ---- Start-up ----

    /// <summary>
    /// On start-up (S5.12): re-attaches to tonight's saved broadcast if it's
    /// still there and not over. True when it did. A record from another night,
    /// or for a broadcast that's over, is let go.
    /// </summary>
    public async Task<bool> ResumeAsync(CancellationToken ct)
    {
        await _busy.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var record = _store.Load();

            if (record is null || record.BroadcastId.Length == 0)
            {
                return false;
            }

            if (record.NightId != _plan.NightId)
            {
                _store.Clear();
                return false;
            }

            var broadcast = await _api.GetBroadcastAsync(record.BroadcastId, ct).ConfigureAwait(false);

            if (broadcast is null || broadcast.IsOver)
            {
                _store.Clear();
                return false;
            }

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

            return true;
        }
        catch (YouTubeException ex)
        {
            // The record stays, so a later try can still re-attach.
            Said(ex);
            return false;
        }
        finally
        {
            _busy.Release();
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
    public async Task<bool> GoLiveAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_plan.StreamId))
        {
            throw new InvalidOperationException("EnsureStreamAsync first: the club's stream id is needed to bind.");
        }

        await _busy.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (State is YouTubeNightState.WaitingForLive or YouTubeNightState.Live && Broadcast is not null)
            {
                // Pressed twice: already on its way.
                return true;
            }

            Set(YouTubeNightState.Preparing, YouTubeLight.None, null);

            var broadcast = await FindOrMakeAsync(_api.Http.UtcNow, goLive: true, ct).ConfigureAwait(false);

            if (broadcast.BoundStreamId != _plan.StreamId)
            {
                broadcast = await _api.BindAsync(broadcast.Id, _plan.StreamId, ct).ConfigureAwait(false);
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

    private async Task<YouTubeBroadcast> FindOrMakeAsync(DateTime startUtc, bool goLive, CancellationToken ct)
    {
        // 1. The one saved tonight, if YouTube still has it.
        var record = _store.Load();

        if (record is { BroadcastId.Length: > 0 } && record.NightId == _plan.NightId
            && await _api.GetBroadcastAsync(record.BroadcastId, ct).ConfigureAwait(false) is { IsOver: false } saved)
        {
            Keep(saved, goLive || record.GoLivePressed);
            return saved;
        }

        // 2. One made earlier tonight (scheduled in the afternoon, or by a
        //    timed-out insert), found by tonight's title.
        if (TonightsBroadcast(await _api.ListMyOpenBroadcastsAsync(ct).ConfigureAwait(false), _plan.Title) is { } found)
        {
            Keep(found, goLive);
            return found;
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
                var made = await _api.InsertBroadcastAsync(request, ct).ConfigureAwait(false);
                DroppedOptions = made.DroppedOptions;
                Keep(made.Broadcast, goLive);
                return made.Broadcast;
            }
            catch (YouTubeException ex) when (ex.TimedOut)
            {
                if (TonightsBroadcast(await _api.ListMyOpenBroadcastsAsync(ct).ConfigureAwait(false), _plan.Title) is { } after)
                {
                    Keep(after, goLive);
                    return after;
                }

                if (attempt >= 1)
                {
                    throw;
                }
            }
        }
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

        try
        {
            var now = _api.Http.Monotonic;
            var due = Due(State, now, _lastLiveCheck, _liveAt, _healthChecked, _lastViewers);

            if (Broadcast is null || due == YouTubeDue.Nothing)
            {
                return;
            }

            if (due.HasFlag(YouTubeDue.LiveCheck))
            {
                _lastLiveCheck = now;
                var broadcast = await _api.GetBroadcastAsync(Broadcast.Id, ct).ConfigureAwait(false);

                if (broadcast is null)
                {
                    _store.Clear();
                    Set(YouTubeNightState.Failed, YouTubeLight.Red, YouTubeWords.BroadcastGone);
                    return;
                }

                Broadcast = broadcast;

                if (broadcast.IsOver)
                {
                    _store.Clear();
                    Set(YouTubeNightState.Ended, YouTubeLight.None, null);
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

            if (due.HasFlag(YouTubeDue.HealthCheck))
            {
                // Marked done only once answered: a dropped call mustn't use up
                // the night's only health check.
                var stream = await _api.GetStreamAsync(_plan.StreamId, ct).ConfigureAwait(false);
                _healthChecked = true;
                var (light, words) = ForHealth(stream?.HealthStatus);
                Set(State, light == YouTubeLight.None ? Light : light, words);
            }

            if (due.HasFlag(YouTubeDue.Viewers) && VideoId is { } video)
            {
                _lastViewers = now;
                var status = await _api.GetVideoStatusAsync(video, ct).ConfigureAwait(false);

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
            Said(ex);
        }
        finally
        {
            _busy.Release();
        }
    }

    // ---- Stop (S5.7) ----

    /// <summary>
    /// Ends tonight's broadcast. One that never went live is left on the
    /// channel as Upcoming, and the page says so. True when nothing is left
    /// on air. The caller stops OBS too when ObsStartStopWithGoLive is on.
    /// </summary>
    public async Task<bool> StopAsync(CancellationToken ct)
    {
        await _busy.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (Broadcast is null)
            {
                Set(YouTubeNightState.Off, YouTubeLight.None, null);
                return true;
            }

            var now = await _api.GetBroadcastAsync(Broadcast.Id, ct).ConfigureAwait(false);
            string? words = null;

            if (now is not null && !now.IsOver)
            {
                if (now.IsOnAir)
                {
                    if (!await _api.CompleteAsync(now.Id, ct).ConfigureAwait(false))
                    {
                        Set(State, YouTubeLight.Amber, YouTubeWords.SomethingElse);
                        return false;
                    }
                }
                else
                {
                    words = YouTubeWords.NeverWentLive;
                }
            }

            _store.Clear();
            Set(YouTubeNightState.Ended, YouTubeLight.None, words);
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

    // ---- Plumbing ----

    private void StartWaiting()
    {
        _waitingSince = _api.Http.Monotonic;
        _lastLiveCheck = _waitingSince;
        Set(YouTubeNightState.WaitingForLive, YouTubeLight.Amber, null);
    }

    private void BecomeLive(YouTubeBroadcast broadcast)
    {
        var start = broadcast.ActualStartUtc ?? (_api.Http.UtcNow + (GoogleClockOffset ?? TimeSpan.Zero));

        VideoId = broadcast.Id;
        ActualStartUtc = start;
        ActualStartLaptopUtc = _api.Http.ToLaptopUtc(start);
        _liveAt = _api.Http.Monotonic;
        _healthChecked = false;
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

    private void Said(YouTubeException ex)
    {
        switch (ex.Failure)
        {
            case YouTubeFailure.Quota:
                Set(YouTubeNightState.QuotaGone, YouTubeLight.Amber, YouTubeWords.QuotaGone);
                break;

            case YouTubeFailure.TryLater:
                // Keep where it was: the next tick tries again.
                Set(State == YouTubeNightState.Preparing ? YouTubeNightState.Off : State, YouTubeLight.Amber, ex.Message);
                break;

            default:
                Set(YouTubeNightState.Failed, YouTubeLight.Red, ex.Message);
                break;
        }
    }

    private void Set(YouTubeNightState state, YouTubeLight light, string? words)
    {
        State = state;
        Light = light;
        Words = words;
        Changed?.Invoke();
    }
}
