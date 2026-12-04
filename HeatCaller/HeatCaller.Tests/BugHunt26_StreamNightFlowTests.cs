using System.Text.Json;
using static HeatCaller.Tests.StreamSetupYouTubeCallsTests;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 26 (30 Nov 2026), the Stream page's buttons as flows
/// (StreamNightFlow and StreamNightRules):
/// #2, #21 Go live sets OBS up again when something Set up OBS makes is
///     missing, and "set up this run" lasts only until the look answers;
/// #4  a camera OBS no longer lists is not "has a camera", and is not
///     written back by Set up OBS;
/// #7  a test that failed before its piece was marked leaves a test piece;
/// #13 a night left waiting for live is not used again on a later race night;
/// #15 a Stop before YouTube went live does not mark the broadcast Go live
///     uses again;
/// #16 Go live takes a left-over Be right back off;
/// #20 a used-up allowance is let go when YouTube's day turns (midnight
///     Pacific time), not at 6am here.
///
/// Never the real OBS or Google: a FakeObs on a free port behind
/// TestLinks.Make, and the pretend Google.
/// </summary>
public sealed class BugHunt26_StreamNightFlowTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Video = "abcDEF12345";
    private const string Club = "Thunder Valley RC";
    private const string Facecam = "Elgato Facecam 4K:\\\\?\\usb#vid_0fd9&pid_0092";

    private static DateTime Utc(int year, int month, int day, int hour, int minute = 0) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    /// <summary>The window, written down.</summary>
    private sealed class Screen : IStreamNightScreen
    {
        public List<string> Live { get; } = new();
        public List<string> Obs { get; } = new();
        public List<string> YouTube { get; } = new();
        public List<string> Told { get; } = new();
        public bool BeRightBackShown { get; private set; }
        public (string Server, string Key)? KeyShown { get; private set; }
        public (IReadOnlyList<ObsCamera> Cameras, ObsCamera? Picked)? CamerasShown { get; private set; }

        public void SayLive(string words) { lock (Live) { Live.Add(words); } }

        public void SayObs(string words) { lock (Obs) { Obs.Add(words); } }

        public void SayYouTube(string words) { lock (YouTube) { YouTube.Add(words); } }

        /// <summary>The questions asked (each answered Yes).</summary>
        public List<string> Asked { get; } = new();

        public bool Confirm(string question, string title)
        {
            lock (Asked) { Asked.Add(question); }
            return true;
        }

        public void Tell(string words, string title) { lock (Told) { Told.Add(words); } }

        public (string Server, string Key)? AskForClubStreamKey() => null;

        public void ShowStreamKey(string server, string key) => KeyShown = (server, key);

        public void HideStreamKey() => KeyShown = null;

        public void ShowBeRightBack(bool on) => BeRightBackShown = on;

        public void SetChapters(string block, bool showCopyButton) { }

        public void ShowTesting(bool on) { }

        public bool YouTubeStudioShowsPicture => false;

        public void ShowTestLines(string lines, string? phoneLink) { }

        public void LookAtObsSoon() { }

        public void VideoFieldsChanged() { }

        public void CheckTheLinkSoon() { }

        public void AskTheRelaySoon() { }

        public void ShowCameras(IReadOnlyList<ObsCamera> cameras, ObsCamera? picked) => CamerasShown = (cameras, picked);
    }

    // ================================================================ #20: YouTube's day

    [Theory]
    // Winter: Pacific time is 8 hours behind UTC, so its midnight is 08:00 UTC.
    [InlineData(2026, 11, 30, 7, 59, 2026, 11, 29)]
    [InlineData(2026, 11, 30, 8, 0, 2026, 11, 30)]
    [InlineData(2027, 1, 1, 3, 0, 2026, 12, 31)]
    // Summer: 7 hours behind, so its midnight is 07:00 UTC.
    [InlineData(2026, 7, 4, 6, 59, 2026, 7, 3)]
    [InlineData(2026, 7, 4, 7, 0, 2026, 7, 4)]
    // The clocks go forward at 2am on the second Sunday of March (8 Mar 2026, 10:00 UTC)...
    [InlineData(2026, 3, 8, 7, 59, 2026, 3, 7)]
    [InlineData(2026, 3, 8, 8, 0, 2026, 3, 8)]
    [InlineData(2026, 3, 9, 6, 59, 2026, 3, 8)]
    [InlineData(2026, 3, 9, 7, 0, 2026, 3, 9)]
    // ...and back at 2am on the first Sunday of November (1 Nov 2026, 09:00 UTC).
    [InlineData(2026, 11, 1, 6, 59, 2026, 10, 31)]
    [InlineData(2026, 11, 1, 7, 0, 2026, 11, 1)]
    [InlineData(2026, 11, 2, 7, 59, 2026, 11, 1)]
    [InlineData(2026, 11, 2, 8, 0, 2026, 11, 2)]
    public void BugHunt26_20_YouTubes_day_is_the_date_in_pacific_time_daylight_saving_included(
        int y, int mo, int d, int h, int mi, int dayY, int dayMo, int dayD) =>
        Assert.Equal(new DateOnly(dayY, dayMo, dayD), StreamNightRules.YouTubeDayOf(Utc(y, mo, d, h, mi)));

    [Fact]
    public void BugHunt26_20_YouTubes_day_matches_windows_own_pacific_time_every_half_hour_for_three_years()
    {
        var pacific = TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");

        for (var at = Utc(2026, 1, 1, 0); at < Utc(2029, 1, 1, 0); at = at.AddMinutes(30))
        {
            var theirs = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(at, pacific));

            if (theirs != StreamNightRules.YouTubeDayOf(at))
            {
                Assert.Fail($"YouTube's day at {at:u} should be {theirs}, not {StreamNightRules.YouTubeDayOf(at)}.");
            }
        }
    }

    [Fact]
    public void BugHunt26_20_YouTubes_day_has_turned_only_a_few_minutes_past_pacific_midnight()
    {
        var seen = Utc(2026, 11, 29, 21);

        Assert.False(StreamNightRules.YouTubeDayTurned(seen, Utc(2026, 11, 30, 7, 59)));

        // Just past midnight there: a laptop clock a little fast must not ask early.
        Assert.False(StreamNightRules.YouTubeDayTurned(seen, Utc(2026, 11, 30, 8, 4)));
        Assert.True(StreamNightRules.YouTubeDayTurned(seen, Utc(2026, 11, 30, 8, 5)));

        // A clock that went backwards never counts.
        Assert.False(StreamNightRules.YouTubeDayTurned(seen, Utc(2026, 11, 28, 21)));
    }

    [Fact]
    public void BugHunt26_20_A_used_up_allowance_is_not_let_go_by_the_new_race_night_only_by_youtubes_day_turning()
    {
        // A club in Britain: the allowance runs out on Saturday evening.
        var guard = new QuotaGuard(() => 0);
        var held = "2026-11-28";
        DateTime? seen = null;
        guard.QuotaUsedUp();

        Assert.False(StreamNightRules.NewNightStartsTheGuard(ref held, ref seen, "2026-11-28", Utc(2026, 11, 28, 21), guard));
        Assert.Equal(Utc(2026, 11, 28, 21), seen);

        // 6am Sunday there: a new race night, but YouTube's day has two hours to run.
        // Before, the allowance was let go here, the first call was refused, and it stayed gone until Monday 6am.
        Assert.False(StreamNightRules.NewNightStartsTheGuard(ref held, ref seen, "2026-11-29", Utc(2026, 11, 29, 6), guard));
        Assert.True(guard.QuotaGone);
        Assert.False(StreamNightRules.NewNightStartsTheGuard(ref held, ref seen, "2026-11-29", Utc(2026, 11, 29, 7, 59), guard));
        Assert.True(guard.QuotaGone);

        // 8am there is midnight Pacific time: now it may ask again.
        Assert.True(StreamNightRules.NewNightStartsTheGuard(ref held, ref seen, "2026-11-29", Utc(2026, 11, 29, 8, 5), guard));
        Assert.False(guard.QuotaGone);
        Assert.Null(seen);
        Assert.Equal("2026-11-29", held);

        // YouTube still says no (the one call that finds out): held off until its next day, not asked again and again.
        guard.QuotaUsedUp();
        Assert.False(StreamNightRules.NewNightStartsTheGuard(ref held, ref seen, "2026-11-29", Utc(2026, 11, 29, 8, 6), guard));
        Assert.False(StreamNightRules.NewNightStartsTheGuard(ref held, ref seen, "2026-11-30", Utc(2026, 11, 30, 6), guard));
        Assert.True(guard.QuotaGone);
        Assert.True(StreamNightRules.NewNightStartsTheGuard(ref held, ref seen, "2026-11-30", Utc(2026, 11, 30, 8, 5), guard));
        Assert.False(guard.QuotaGone);
    }

    [Fact]
    public void BugHunt26_20_In_australia_the_allowance_is_back_that_evening_not_at_six_the_next_morning()
    {
        // Sydney is 11 hours ahead of UTC in November: midnight Pacific time is 7pm there.
        var guard = new QuotaGuard(() => 0);
        var held = "2026-11-28";
        DateTime? seen = null;
        guard.QuotaUsedUp();

        // 2pm Saturday in Sydney.
        Assert.False(StreamNightRules.NewNightStartsTheGuard(ref held, ref seen, "2026-11-28", Utc(2026, 11, 28, 3), guard));

        // 7:05pm the same race night.
        Assert.True(StreamNightRules.NewNightStartsTheGuard(ref held, ref seen, "2026-11-28", Utc(2026, 11, 28, 8, 5), guard));
        Assert.False(guard.QuotaGone);
    }

    [Fact]
    public async Task BugHunt26_20_The_pages_tick_lets_the_allowance_go_when_youtubes_day_turns_and_says_so_truly()
    {
        var clock = new FakeClock();
        var api = new YouTubeLive(clock.Http(new FakeGoogle(clock)), new FakeAccess());
        var settings = new AppSettings { VideoEnabled = true, YouTubeReusableStreamId = "stream-1" };
        var now = Utc(2026, 11, 28, 21);
        var screen = new Screen();
        var flow = new StreamNightFlow(new StreamNightParts
        {
            Settings = settings,
            Obs = () => null,
            Tonight = () => null,
            YouTube = () => api,
            SignedIn = () => true,
            Plan = () => YouTubeNightPlan.For(settings, Club, now.ToLocalTime()),
            NightStore = () => new MemoryNightStore(),
            UtcNow = () => now,
        }, screen);

        flow.NewNightStartsAgain(now.ToLocalTime());
        var night = flow.NightFor();
        api.Http.Guard.QuotaUsedUp();
        Assert.False(await night!.GoLiveAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.QuotaGone, night.State);
        flow.NewNightStartsAgain(now.ToLocalTime());

        // Whatever the laptop's own clock calls the next morning, YouTube's day has not turned.
        now = Utc(2026, 11, 29, 7, 30);
        flow.NewNightStartsAgain(now.ToLocalTime());
        Assert.True(api.Http.Guard.QuotaGone);
        Assert.Same(night, flow.Night);
        Assert.DoesNotContain(StreamNightFlow.NewNightWords, screen.YouTube);

        // It has now.
        now = Utc(2026, 11, 29, 8, 10);
        flow.NewNightStartsAgain(now.ToLocalTime());
        Assert.False(api.Http.Guard.QuotaGone);
        Assert.Null(flow.Night);
        Assert.Equal(StreamNightFlow.NewNightWords, screen.YouTube[^1]);

        // The words are true whenever that falls in the race night.
        Assert.DoesNotContain("race night", StreamNightFlow.NewNightWords);
    }

    // ================================================================ #13: a night from an earlier race night

    [Theory]
    // The same plan: always kept.
    [InlineData(true, "Off", true, false, false, true)]
    [InlineData(true, "Ended", true, false, false, true)]
    // A setting changed while going live or live, the same race night: never swapped.
    [InlineData(false, "Preparing", true, false, false, true)]
    [InlineData(false, "WaitingForLive", true, false, false, true)]
    [InlineData(false, "Live", true, false, false, true)]
    // A new race night, nothing streaming: last night's is not used again.
    [InlineData(false, "Preparing", false, false, false, false)]
    [InlineData(false, "WaitingForLive", false, false, false, false)]
    [InlineData(false, "Live", false, false, false, false)]
    // Still streaming past 6am: Stop and the chapters need it.
    [InlineData(false, "WaitingForLive", false, true, false, true)]
    [InlineData(false, "Live", false, true, false, true)]
    // Lookback: live past 6am, OBS's stream stopped a moment ago and its piece still carries the video.
    // Before, this was let go, and Go live opened a second piece that was never joined back.
    [InlineData(false, "Live", false, false, true, true)]
    // Only a Live night: one that never went live has no video for a piece to carry.
    [InlineData(false, "WaitingForLive", false, false, true, false)]
    [InlineData(false, "Preparing", false, false, true, false)]
    [InlineData(false, "Ended", false, false, true, false)]
    // Not on its way: made again whenever the plan changed, as before.
    [InlineData(false, "Off", true, false, false, false)]
    [InlineData(false, "Ended", true, true, false, false)]
    [InlineData(false, "QuotaGone", true, false, false, false)]
    public void BugHunt26_13_A_night_on_its_way_is_kept_through_a_change_only_on_its_own_race_night(
        bool samePlan, string state, bool sameRaceNight, bool pieceOpen, bool endedPieceStillCarries, bool kept) =>
        Assert.Equal(kept, StreamNightRules.KeepsTheNight(samePlan, Enum.Parse<YouTubeNightState>(state), sameRaceNight, pieceOpen, endedPieceStillCarries));

    [Fact]
    public void BugHunt26_13_Lookback_An_ended_piece_carries_the_night_only_inside_the_five_minutes_a_new_piece_would_join_it()
    {
        var began = Utc(2026, 11, 28, 22);
        var ended = Utc(2026, 11, 29, 14, 10);

        IReadOnlyList<StreamTonight.Piece> Pieces(string video = Video, DateTime? endedUtc = null, bool test = false, bool open = false) =>
            [new StreamTonight.Piece { StartedUtc = began, EndedUtc = open ? null : endedUtc ?? ended, VideoId = video, Test = test }];

        // Stopped a moment ago: Go live carries on in the same broadcast.
        Assert.True(StreamNightRules.EndedPieceStillCarries(Pieces(), Video, began, ended.AddSeconds(20)));
        Assert.True(StreamNightRules.EndedPieceStillCarries(Pieces(), Video, began, ended + StreamTonight.JoinWindow - TimeSpan.FromSeconds(1)));

        // Five minutes on a new piece lets the earlier night go and stands alone, so the night is not kept for it
        // (the half hour the ended piece is held for sending does not count).
        Assert.False(StreamNightRules.EndedPieceStillCarries(Pieces(), Video, began, ended + StreamTonight.JoinWindow));
        Assert.False(StreamNightRules.EndedPieceStillCarries(Pieces(), Video, began, ended.AddMinutes(10)));
        Assert.True(StreamTonight.JoinWindow < StreamTonight.EndedGrace);

        // Not this night's video, no video, a test piece, a piece still open, or nothing held: not kept by this.
        Assert.False(StreamNightRules.EndedPieceStillCarries(Pieces("otherVid123"), Video, began, ended.AddSeconds(20)));
        Assert.False(StreamNightRules.EndedPieceStillCarries(Pieces(string.Empty), string.Empty, began, ended.AddSeconds(20)));
        Assert.False(StreamNightRules.EndedPieceStillCarries(Pieces(), null, began, ended.AddSeconds(20)));
        Assert.False(StreamNightRules.EndedPieceStillCarries(Pieces(test: true), Video, began, ended.AddSeconds(20)));
        Assert.False(StreamNightRules.EndedPieceStillCarries(Pieces(open: true), Video, began, ended.AddSeconds(20)));
        Assert.False(StreamNightRules.EndedPieceStillCarries([], Video, began, ended.AddSeconds(20)));
        Assert.False(StreamNightRules.EndedPieceStillCarries(null, Video, began, ended.AddSeconds(20)));

        // A broadcast on air 20 hours or more: its piece is an earlier night's and is thrown away, so never kept.
        Assert.False(StreamNightRules.EndedPieceStillCarries(Pieces(endedUtc: began.AddHours(21)), Video, began, began.AddHours(21).AddSeconds(20)));
        Assert.True(StreamNightRules.EndedPieceStillCarries(Pieces(endedUtc: began.AddHours(19)), Video, began, began.AddHours(19).AddSeconds(20)));
    }

    [Fact]
    public async Task BugHunt26_13_Lookback_Go_live_after_a_brief_obs_stop_past_6am_keeps_the_live_night_and_not_five_minutes_on()
    {
        var tonight = new StreamTonight();
        var rig = new YouTubeOnly { Tonight = tonight };
        var since = rig.Clock.Utc.AddMinutes(-10).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);

        // Tonight's broadcast is already live on YouTube when Go live finds it by its title.
        rig.Google.On(IsListMine, _ => FakeGoogle.Json(Items(BroadcastJson(Video, "live", rig.Title, "stream-1", actualStart: since))));
        await rig.Flow.GoLiveAsync(CancellationToken.None);
        await rig.Flow.GoLiveAsync(CancellationToken.None);

        var night = rig.Flow.Night!;
        Assert.True(night.State == YouTubeNightState.Live, rig.Flow.LiveWords);
        var piece = Assert.Single(tonight.Pieces);
        Assert.Equal(Video, piece.VideoId);

        // Past 6am the next morning (a new race night for the plan), OBS's stream stops for a moment.
        rig.When = new DateTime(2026, 11, 29, 7, 0, 0, DateTimeKind.Local);
        tonight.Stopped(rig.Clock.Utc);
        Assert.False(tonight.Live);

        // Go live is pressed within the minute: the same night object, so the same broadcast carries on.
        // Before: a new object took the broadcast again and opened a second piece at the first one's end.
        rig.Clock.Advance(TimeSpan.FromSeconds(40));
        Assert.Same(night, rig.Flow.NightFor());

        // Just inside the five minutes a new piece would still join: kept.
        rig.Clock.Advance(StreamTonight.JoinWindow - TimeSpan.FromSeconds(50));
        Assert.Same(night, rig.Flow.NightFor());

        // Past them a new piece stands alone, and a kept night would never give it its video: let go.
        rig.Clock.Advance(TimeSpan.FromSeconds(30));
        var fresh = rig.Flow.NightFor();
        Assert.NotSame(night, fresh);
        Assert.NotEqual(YouTubeNightState.Live, fresh!.State);
    }

    private static bool IsListMine(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("mine=true");

    private static bool IsGetById(FakeGoogle.Sent s) => s.Method == HttpMethod.Get && s.Path.EndsWith("/liveBroadcasts") && s.Url.Contains("&id=");

    private static string Inserted(string title) =>
        "{\"id\":\"" + Video + "\",\"snippet\":{\"title\":\"" + title + "\",\"scheduledStartTime\":\"2026-11-28T00:00:00Z\"},"
        + "\"status\":{\"lifeCycleStatus\":\"created\",\"privacyStatus\":\"unlisted\",\"selfDeclaredMadeForKids\":false},"
        + "\"contentDetails\":{\"latencyPreference\":\"ultraLow\",\"enableEmbed\":true,\"enableAutoStart\":true,\"enableAutoStop\":true,\"boundStreamId\":\"\"}}";

    /// <summary>
    /// Signed in, OBS on a second PC HeatCaller never reaches (so nothing is
    /// asked of OBS), and a pretend Google that makes and binds tonight's
    /// broadcast. The plan's race night follows <see cref="When"/>.
    /// </summary>
    private sealed class YouTubeOnly
    {
        public YouTubeOnly()
        {
            Google = new FakeGoogle(Clock);
            Api = new YouTubeLive(Clock.Http(Google), new FakeAccess());
            Flow = new StreamNightFlow(new StreamNightParts
            {
                Settings = Settings,
                Obs = () => null,
                Tonight = () => Tonight,
                YouTube = () => Api,
                SignedIn = () => true,
                Plan = () => YouTubeNightPlan.For(Settings, Club, When, Channel),
                NightStore = () => Store,
                LaptopAddress = _ => "http://192.168.1.20:8080/",
                ObsOnThisPc = () => false,
                UtcNow = () => Clock.Utc,
                Delay = (_, _) => Task.CompletedTask,
            }, Screen);

            Google.On(HttpMethod.Get, "/liveStreams", Items(StreamJson));
            Google.On(HttpMethod.Post, "/liveBroadcasts", Inserted(Title));
            Google.On(HttpMethod.Post, "/liveBroadcasts/bind", BroadcastJson(Video, "ready", Title, "stream-1"));
        }

        public AppSettings Settings { get; } = new() { VideoEnabled = true, YouTubeReusableStreamId = "stream-1" };
        public FakeClock Clock { get; } = new();
        public FakeGoogle Google { get; }
        public YouTubeLive Api { get; }
        public MemoryNightStore Store { get; } = new();
        public Screen Screen { get; } = new();
        public StreamNightFlow Flow { get; }

        /// <summary>Saturday evening, well inside one race night whatever the laptop's time zone.</summary>
        public DateTime When { get; set; } = new(2026, 11, 28, 19, 0, 0, DateTimeKind.Local);

        /// <summary>The signed-in channel's id, once the main window has read it.</summary>
        public string? Channel { get; set; }

        /// <summary>Tonight's pieces, for the tests that need them; none otherwise, as before.</summary>
        public StreamTonight? Tonight { get; set; }

        public string Title => YouTubeNightPlan.For(Settings, Club, When).Title;

        /// <summary>Go live, twice: the first press shows the key for the second PC, the second makes the broadcast and waits for live.</summary>
        public async Task GoLiveAsync()
        {
            await Flow.GoLiveAsync(CancellationToken.None);

            if (Flow.Night is not { State: YouTubeNightState.WaitingForLive })
            {
                await Flow.GoLiveAsync(CancellationToken.None);
            }

            Assert.True(Flow.Night is { State: YouTubeNightState.WaitingForLive }, Flow.LiveWords);
        }
    }

    [Fact]
    public async Task BugHunt26_13_A_night_left_waiting_for_live_is_not_used_again_on_the_next_race_night()
    {
        var rig = new YouTubeOnly();
        rig.Google.On(IsListMine, _ => FakeGoogle.Json(Items()));
        await rig.GoLiveAsync();
        var lastNight = rig.Flow.Night!;

        // A setting changed while it waits, the same race night: the object is never swapped.
        rig.Settings.YouTubeMadeForKids = true;
        Assert.Same(lastNight, rig.Flow.NightFor());
        rig.Settings.YouTubeMadeForKids = false;

        // Later the same race night (after midnight is still that night).
        rig.When = new DateTime(2026, 11, 29, 2, 0, 0, DateTimeKind.Local);
        Assert.Same(lastNight, rig.Flow.NightFor());

        // OBS was never started, Stop never pressed, HeatCaller left open: the next race night.
        rig.When = new DateTime(2026, 11, 29, 19, 0, 0, DateTimeKind.Local);
        var tonight = rig.Flow.NightFor();

        Assert.NotNull(tonight);
        Assert.NotSame(lastNight, tonight);
        Assert.Same(tonight, rig.Flow.Night);
        Assert.NotEqual(YouTubeNightState.WaitingForLive, tonight!.State);
        Assert.False(rig.Flow.YouTubeBusy);
    }

    // ================================================================ #15: a Stop before YouTube went live

    [Fact]
    public void BugHunt26_15_The_broadcast_go_live_is_taking_live_is_no_longer_the_one_stopped_here()
    {
        Assert.Null(StreamNightRules.StoppedVideoAfterGoLive(Video, Video));

        // Another broadcast (the stopped one really ended; this is a new one): the note stays.
        Assert.Equal(Video, StreamNightRules.StoppedVideoAfterGoLive(Video, "newVideo123"));
        Assert.Equal(Video, StreamNightRules.StoppedVideoAfterGoLive(Video, null));
        Assert.Null(StreamNightRules.StoppedVideoAfterGoLive(null, Video));
        Assert.Null(StreamNightRules.StoppedVideoAfterGoLive(null, null));
    }

    [Fact]
    public async Task BugHunt26_15_Stop_before_youtube_went_live_then_go_live_again_leaves_nothing_marked_stopped_here()
    {
        var rig = new YouTubeOnly();

        // No broadcast yet for the first Go live; after it, YouTube has tonight's, never live.
        rig.Google.On(IsListMine, _ => FakeGoogle.Json(Items()), once: true);
        rig.Google.On(IsListMine, _ => FakeGoogle.Json(Items(BroadcastJson(Video, "ready", rig.Title, "stream-1"))));
        rig.Google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson(Video, "ready", rig.Title, "stream-1"))));
        await rig.GoLiveAsync();

        // OBS never reached YouTube (a wrong key): Stop, with the broadcast still Upcoming.
        Assert.True(await rig.Flow.StopStreamAsync(CancellationToken.None));
        Assert.Equal(YouTubeNightState.Ended, rig.Flow.Night!.State);
        Assert.Contains(YouTubeWords.NeverWentLive, rig.Flow.LiveWords);

        // Bug hunt 25 #12 still holds: while stopped, it is this laptop's Stop.
        Assert.True(rig.Flow.StoppedHere(Video));

        // The key is put right; Go live again takes the same broadcast.
        await rig.GoLiveAsync();
        Assert.Equal(Video, rig.Flow.Night!.Broadcast!.Id);
        Assert.Equal(1, rig.Google.Count(HttpMethod.Post, "/liveBroadcasts"));

        // Before: still "stopped here", so the piece never got its video after an OBS stop and start,
        // and YouTube ending the broadcast by itself was ignored.
        Assert.False(rig.Flow.StoppedHere(Video));
    }

    [Fact]
    public void BugHunt26_15_Bug_hunt_25_12_is_kept_the_video_is_noted_before_youtube_is_asked()
    {
        var source = Source("StreamNightFlow.cs");
        var stop = Between(source, "public async Task<bool> StopStreamAsync(", "private async Task WriteChaptersAsync(");

        Assert.True(
            stop.IndexOf("_stoppedVideo = video;", StringComparison.Ordinal) < stop.IndexOf("night.StopAsync(token)", StringComparison.Ordinal));

        var carryOn = Between(source, "private void CarryOnInTheSameBroadcast(", "public void NoteYouTubeEnded(");
        Assert.Contains("video == _stoppedVideo || video == _endedVideo", carryOn);

        // And the note is let go in Go live, only once YouTube has the broadcast ready.
        var goLive = Between(source, "public async Task GoLiveAsync(", "internal const string ServerDidNotStart");
        // (Lookback, #19: Go live's one press is handed in, so the pinned call has it.)
        // (Bug hunt 30 N3: and whether a Stop has gone ahead since.)
        var asked = goLive.IndexOf("night.GoLiveAsync(token, press, StopCame)", StringComparison.Ordinal);
        Assert.True(asked >= 0, "Go live hands its press to night.GoLiveAsync.");
        Assert.True(asked < goLive.IndexOf("StreamNightRules.StoppedVideoAfterGoLive(", StringComparison.Ordinal));
    }

    // ================================================================ OBS: a stand-in, a real link, and the flow

    private sealed class ObsRig : IDisposable
    {
        public ObsRig(FakeObs obs, bool samePc = true)
        {
            Fake = obs;
            Settings = TestLinks.Settings(obs.Port);
            Settings.RelayEnabled = true;
            Settings.RelayBaseUrl = "https://relay.example.test";
            Settings.RelayClub = "thunder-valley";
            Link = TestLinks.Make(Settings, Tonight, samePc: samePc);
            Flow = new StreamNightFlow(new StreamNightParts
            {
                Settings = Settings,
                Obs = () => Link,
                Tonight = () => Tonight,
                Plan = () => YouTubeNightPlan.For(Settings, Club, DateTime.Now),
                ObsCollectionCurrent = () => CollectionCurrent,
                ObsSetUpWhole = () => Whole,
                LaptopAddress = _ => Laptop,
                ObsOnThisPc = () => samePc,
                ServerRunning = () => ServerUp,
                StartServer = () => { ServerStarts++; return ServerUp; },
                PageAnswers = (path, token) => PageAnswers(path, token),
                MeasureUpload = _ => Task.FromResult(Upload),
                UtcNow = () => Now(),
                Delay = (_, _) => Task.CompletedTask,
            }, Screen);
        }

        public FakeObs Fake { get; }
        public AppSettings Settings { get; }
        public StreamTonight Tonight { get; } = new();
        public ObsLink Link { get; }
        public Screen Screen { get; } = new();
        public StreamNightFlow Flow { get; }
        public bool CollectionCurrent { get; set; } = true;
        public bool? Whole { get; set; }
        public string? Laptop { get; set; } = "http://localhost:8080/";
        public bool ServerUp { get; set; } = true;
        public int ServerStarts { get; private set; }

        /// <summary>What measuring the upload finds (null: it couldn't, as before).</summary>
        public double? Upload { get; set; }
        public Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;
        public Func<string, CancellationToken, Task<bool>> PageAnswers { get; set; } = (_, _) => Task.FromResult(true);

        public async Task ConnectedAsync()
        {
            Link.Start();
            Assert.True(await TestLinks.Within(Wait, () => Link.Status.Connected), Link.State);
        }

        public int Count(string type) => Fake.Requests.Count(r => r.Type == type);

        public bool SceneAsked(string scene) =>
            Fake.Requests.Where(r => r.Type == "SetCurrentProgramScene")
                .Any(r => JsonDocument.Parse(r.Data).RootElement.GetProperty("sceneName").GetString() == scene);

        public string? CameraSet() =>
            Fake.Requests.Where(r => r.Type == "SetInputSettings").Select(r => JsonDocument.Parse(r.Data).RootElement)
                .Where(d => d.GetProperty("inputName").GetString() == ObsSetupPlan.CameraInput && d.GetProperty("inputSettings").TryGetProperty("video_device_id", out _))
                .Select(d => d.GetProperty("inputSettings").GetProperty("video_device_id").GetString())
                .LastOrDefault();

        public void Dispose()
        {
            Link.Dispose();
            Fake.Dispose();
        }
    }

    // ================================================================ #16: Be right back left on

    [Theory]
    // Go live has just put Starting soon on: whatever was showing, it isn't Be right back.
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, true)]
    // OBS not set up for HeatCaller, connected and not streaming: the stream it was put on for has ended.
    [InlineData(false, true, false, true)]
    // Still streaming with no Starting soon to show: left as it is.
    [InlineData(false, true, true, false)]
    // OBS not reachable: nothing is known.
    [InlineData(false, false, false, false)]
    public void BugHunt26_16_Go_live_takes_be_right_back_off_when_starting_soon_is_on_or_the_stream_has_ended(
        bool startingSoonShown, bool obsConnected, bool obsStreaming, bool off) =>
        Assert.Equal(off, StreamNightRules.GoLiveTakesBeRightBackOff(startingSoonShown, obsConnected, obsStreaming));

    [Fact]
    public async Task BugHunt26_16_Be_right_back_left_on_from_a_stream_that_ended_in_obs_is_off_after_go_live()
    {
        using var rig = new ObsRig(new FakeObs());
        rig.Settings.ObsStartStopWithGoLive = false;
        await rig.ConnectedAsync();

        // Put on by hand during the last stream, which then ended from OBS's own Stop Streaming.
        rig.Flow.ToggleBeRightBack();
        Assert.True(rig.Flow.BeRightBack);

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.True(await TestLinks.Within(Wait, () => rig.SceneAsked(ObsSetupPlan.StartingSoon)));

        // Before: still on, so the race's scene switches were held and viewers sat on Starting soon.
        Assert.False(rig.Flow.BeRightBack);
        Assert.False(rig.Screen.BeRightBackShown);
    }

    [Fact]
    public void BugHunt26_16_The_flag_is_cleared_in_go_live_not_in_the_scene_switch_guard()
    {
        var start = Between(Source("StreamNightFlow.cs"), "private async Task StartObsForGoLiveAsync(", "public async Task<bool> StopStreamAsync(");

        Assert.Contains("StreamNightRules.GoLiveTakesBeRightBackOff(", start);
        Assert.True(
            start.IndexOf("SwitchTo(ObsSetupPlan.StartingSoon)", StringComparison.Ordinal) < start.IndexOf("SetBeRightBack(false)", StringComparison.Ordinal));
    }

    // ================================================================ #2, #21: is OBS set up

    [Theory]
    // HeatCaller's collection is not the one in use: set up (as before).
    [InlineData(false, null, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, false, true)]
    // In use, and the look says something Set up OBS makes is missing: set up again (#2).
    [InlineData(true, false, false, true)]
    // In use and whole, or not known yet: a club that is properly set up is left alone.
    [InlineData(true, true, false, false)]
    [InlineData(true, null, false, false)]
    // Set up OBS has only just finished and the look hasn't caught up: not run twice.
    [InlineData(false, null, true, false)]
    [InlineData(false, false, true, false)]
    [InlineData(true, false, true, false)]
    public void BugHunt26_2_Go_live_sets_obs_up_when_the_collection_is_not_current_or_is_missing_something(
        bool collectionCurrent, bool? whole, bool setUpJustNow, bool setsUp) =>
        Assert.Equal(setsUp, StreamNightRules.GoLiveSetsUpObs(collectionCurrent, whole, setUpJustNow));

    [Fact]
    public void BugHunt26_21_Set_up_this_run_stands_in_for_the_look_only_until_the_look_answers()
    {
        var done = Utc(2026, 11, 30, 19);

        // Never set up this run.
        Assert.False(StreamNightRules.SetUpStillBridges(null, null, null, done));

        // Just finished, the look not yet run (it says what it said before, or nothing).
        Assert.True(StreamNightRules.SetUpStillBridges(done, null, null, done));
        Assert.True(StreamNightRules.SetUpStillBridges(done, false, false, done.AddSeconds(30)));
        Assert.True(StreamNightRules.SetUpStillBridges(done, false, null, done.AddSeconds(30)));

        // The look has answered since: its answer is the answer.
        Assert.False(StreamNightRules.SetUpStillBridges(done, null, false, done.AddSeconds(5)));
        Assert.False(StreamNightRules.SetUpStillBridges(done, false, true, done.AddSeconds(5)));

        // Before: it lasted for as long as HeatCaller stayed open.
        Assert.False(StreamNightRules.SetUpStillBridges(done, null, null, done + StreamNightRules.SetUpBridge));
        Assert.False(StreamNightRules.SetUpStillBridges(done, true, true, done.AddHours(3)));

        // The look runs every minute: the stand-in outlasts one look, and not much more.
        Assert.InRange(StreamNightRules.SetUpBridge, TimeSpan.FromSeconds(61), TimeSpan.FromMinutes(3));

        // A clock put back never brings it back.
        Assert.False(StreamNightRules.SetUpStillBridges(done, null, null, done.AddHours(-1)));
    }

    [Fact]
    public async Task BugHunt26_2_21_Go_live_sets_up_an_obs_that_is_missing_something_once_and_again_when_obs_goes_back_to_the_clubs_scenes()
    {
        using var rig = new ObsRig(StreamSetupObsSetupTests.StatefulObs(out _));
        var now = Utc(2026, 11, 30, 19);
        rig.Now = () => now;
        rig.Settings.ObsStartStopWithGoLive = false;
        rig.Settings.StreamQualityName = "720p30";
        await rig.ConnectedAsync();

        // A club that is properly set up: nothing is run.
        rig.CollectionCurrent = true;
        rig.Whole = true;
        await rig.Flow.GoLiveAsync(CancellationToken.None);
        Assert.Equal(0, rig.Count("SetVideoSettings"));
        Assert.False(rig.Flow.SetUpThisRun);

        // #2: an earlier Set up OBS stopped half-way. The collection is in use, with things missing.
        rig.Whole = false;
        await rig.Flow.GoLiveAsync(CancellationToken.None);
        Assert.Equal(1, rig.Count("SetVideoSettings"));
        Assert.Empty(rig.Screen.Told);
        Assert.True(rig.Flow.SetUpThisRun);

        // Pressed again before the look has caught up: not set up twice.
        now = now.AddSeconds(20);
        await rig.Flow.GoLiveAsync(CancellationToken.None);
        Assert.Equal(1, rig.Count("SetVideoSettings"));

        // The look catches up and says it is all there.
        rig.Whole = true;
        Assert.False(rig.Flow.SetUpThisRun);

        // #21: later, OBS is switched back to the club's own scenes with HeatCaller left open.
        now = now.AddMinutes(40);
        rig.CollectionCurrent = false;
        rig.Whole = false;
        await rig.Flow.GoLiveAsync(CancellationToken.None);

        // Before: "set up this run" was still true, Go live skipped it, and the stream went out on the club's scenes.
        Assert.Equal(2, rig.Count("SetVideoSettings"));
    }

    [Fact]
    public async Task BugHunt26_2_Go_live_leaves_an_obs_that_is_streaming_alone_even_with_something_missing()
    {
        using var rig = new ObsRig(StreamSetupObsSetupTests.StatefulObs(out _));
        rig.Whole = false;
        rig.Fake.Streaming = true;
        await rig.ConnectedAsync();
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.Streaming));

        await rig.Flow.GoLiveAsync(CancellationToken.None);

        Assert.Equal(0, rig.Count("SetVideoSettings"));
        Assert.Equal(0, rig.Count("CreateSceneCollection"));
        Assert.Empty(rig.Screen.Told);
        Assert.StartsWith("OBS is already streaming.", rig.Flow.LiveWords);
    }

    [Fact]
    public void BugHunt26_2_The_flows_platform_answers_not_known_unless_the_window_says()
    {
        var settings = new AppSettings();
        var parts = new StreamNightParts
        {
            Settings = settings,
            Obs = () => null,
            Tonight = () => null,
            Plan = () => YouTubeNightPlan.For(settings, Club, DateTime.Now),
        };

        Assert.Null(parts.ObsSetUpWhole());
    }

    // ================================================================ #23: no address for an OBS on another PC

    [Theory]
    [InlineData(false, true, null, true)]
    // The server is off: that is the other case, with its own words.
    [InlineData(false, false, null, false)]
    // OBS on this laptop always has localhost.
    [InlineData(true, true, null, false)]
    [InlineData(false, true, "http://192.168.1.20:8080/", false)]
    public void BugHunt26_23_No_address_for_the_obs_pc_is_not_the_server_being_off(bool samePc, bool serverRunning, string? laptop, bool noAddress) =>
        Assert.Equal(noAddress, StreamNightRules.NoAddressToGive(samePc, serverRunning, laptop));

    [Fact]
    public void BugHunt26_23_The_flow_says_it_in_the_main_windows_own_sentence()
    {
        Assert.Contains("\"" + StreamNightRules.NoAddressForObsPc + "\"", Source("MainForm.StreamSetup.cs"));
        Assert.EndsWith("then press Go live again.", StreamNightRules.NoAddressForObsPcGoLive);
        Assert.StartsWith(
            StreamNightRules.NoAddressForObsPc[..StreamNightRules.NoAddressForObsPc.IndexOf("then press", StringComparison.Ordinal)],
            StreamNightRules.NoAddressForObsPcGoLive);
    }

    [Fact]
    public async Task BugHunt26_23_Set_up_obs_with_the_server_running_and_no_address_does_not_say_start_the_server()
    {
        using var rig = new ObsRig(new FakeObs(), samePc: false);
        rig.Laptop = null;
        await rig.ConnectedAsync();

        Assert.False(await rig.Flow.SetUpObsAsync(askFirst: true, CancellationToken.None));
        Assert.Equal(new[] { StreamNightRules.NoAddressForObsPc }, rig.Screen.Told);

        // The server really off: the words it always had.
        rig.ServerUp = false;
        Assert.False(await rig.Flow.SetUpObsAsync(askFirst: true, CancellationToken.None));
        Assert.StartsWith("Start the phone pages server on Local Screens first", rig.Screen.Told[^1]);
    }

    [Fact]
    public async Task BugHunt26_23_Fix_all_with_the_server_running_and_no_address_does_not_start_the_server_or_say_it_did_not_start()
    {
        using var rig = new ObsRig(new FakeObs(), samePc: false);
        rig.Laptop = null;
        rig.CollectionCurrent = false;
        await rig.ConnectedAsync();

        Assert.False(await rig.Flow.FixWhatItCanAsync(CancellationToken.None));

        Assert.Equal(0, rig.ServerStarts);
        Assert.Equal(new[] { StreamNightRules.NoAddressForObsPcGoLive }, rig.Screen.Told);

        // An OBS PC that is set up already has its address: nothing stops.
        rig.CollectionCurrent = true;
        rig.Whole = true;
        rig.Settings.StreamQualityName = "720p30";
        Assert.True(await rig.Flow.FixWhatItCanAsync(CancellationToken.None));
        Assert.Single(rig.Screen.Told);

        // The server really off and not starting: the words it always had.
        rig.ServerUp = false;
        Assert.False(await rig.Flow.FixWhatItCanAsync(CancellationToken.None));
        Assert.Equal(StreamNightFlow.ServerDidNotStart, rig.Screen.Told[^1]);
        Assert.Equal(1, rig.ServerStarts);
    }

    // ================================================================ #1: the channel in the plan

    [Fact]
    public async Task BugHunt26_1_A_night_made_before_the_channel_was_read_is_made_again_but_never_while_going_live()
    {
        var rig = new YouTubeOnly();
        rig.Google.On(IsListMine, _ => FakeGoogle.Json(Items()));

        // Made before the signed-in channel was read: no channel in its plan.
        var early = rig.Flow.NightFor();
        Assert.NotNull(early);

        // The channel is read: the night is made again, with it.
        rig.Channel = "UC-the-club";
        var withChannel = rig.Flow.NightFor();
        Assert.NotSame(early, withChannel);
        Assert.Same(withChannel, rig.Flow.NightFor());

        // On its way to live, a change of channel in the plan never swaps it (#13's rule).
        await rig.GoLiveAsync();
        Assert.Same(withChannel, rig.Flow.Night);
        rig.Channel = "UC-another";
        Assert.Same(withChannel, rig.Flow.NightFor());
    }

    // ================================================================ #4: the camera

    private static FakeObs CameraObs(string device, bool listAnswers = true)
    {
        var obs = new FakeObs();
        obs.Answers["GetInputSettings"] = (true, 100, "", new { inputKind = "dshow_input", inputSettings = new { video_device_id = device } });
        obs.Answers["GetInputList"] = (true, 100, "", new { inputs = new[] { new { inputName = ObsSetupPlan.CameraInput, inputKind = "dshow_input" } } });
        if (listAnswers)
        {
            obs.Answers["GetInputPropertiesListPropertyItems"] = (true, 100, "", new
            {
                propertyItems = new object[]
                {
                    new { itemEnabled = true, itemName = "Elgato Facecam 4K", itemValue = Facecam },
                    new { itemEnabled = false, itemName = "Logitech C920", itemValue = "c920" },
                },
            });
        }
        else
        {
            obs.Answers["GetInputPropertiesListPropertyItems"] = (false, 600, "No source was found.", null);
        }

        return obs;
    }

    [Theory]
    [InlineData("left-at-the-old-venue")]
    // Listed, but greyed out: another program has it, or it is unplugged.
    [InlineData("c920")]
    public async Task BugHunt26_4_A_camera_obs_no_longer_lists_is_picked_again_not_counted_as_a_camera(string stale)
    {
        using var rig = new ObsRig(CameraObs(stale));
        rig.Settings.StreamCameraDeviceId = stale;
        await rig.ConnectedAsync();

        rig.Settings.StreamCameraName = "The club's camera";

        var doubt = await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None);

        // Before: "fine", nothing set, and viewers saw the graphics on black.
        Assert.Null(doubt);
        Assert.Equal(Facecam, rig.CameraSet());
        Assert.Equal(Facecam, rig.Screen.CamerasShown?.Picked?.DeviceId);

        // CHANGED in the lookback (#4): this test pinned the stand-in being remembered in the saved
        // camera's place (StreamCameraDeviceId and StreamCameraName became the Facecam's). That forgot the
        // club's camera for good. The stand-in goes into OBS so the stream has a picture, and the saved
        // camera stays saved.
        Assert.Equal(stale, rig.Settings.StreamCameraDeviceId);
        Assert.Equal("The club's camera", rig.Settings.StreamCameraName);
        Assert.Contains("Your camera (The club's camera) isn't plugged in", rig.Screen.Obs[^1]);
        Assert.Contains("OBS is showing Elgato Facecam 4K until it's back", rig.Screen.Obs[^1]);
    }

    private static void CamerasNow(FakeObs obs, string inTheSource, params (string Name, string Id, bool Enabled)[] cameras)
    {
        obs.Answers["GetInputSettings"] = (true, 100, "", new { inputKind = "dshow_input", inputSettings = new { video_device_id = inTheSource } });
        obs.Answers["GetInputPropertiesListPropertyItems"] = (true, 100, "", new
        {
            propertyItems = cameras.Select(c => new { itemEnabled = c.Enabled, itemName = c.Name, itemValue = c.Id }).ToArray(),
        });
    }

    [Fact]
    public async Task BugHunt26_4_Lookback_The_ticks_own_fill_never_puts_another_camera_in_the_saved_ones_place()
    {
        // HeatCaller and OBS opened before the club's camera was plugged in: OBS lists only the other one.
        using var rig = new ObsRig(CameraObs("c920"));
        rig.Settings.StreamCameraDeviceId = "c920";
        rig.Settings.StreamCameraName = "Logitech C920";
        await rig.ConnectedAsync();

        var doubt = await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None, pickIfMissing: false);

        // Before: the Facecam went into OBS and was saved as the club's camera, with nobody asking.
        Assert.Null(rig.CameraSet());
        Assert.Equal("c920", rig.Settings.StreamCameraDeviceId);
        Assert.Equal("Logitech C920", rig.Settings.StreamCameraName);
        // CHANGED (30 Nov 2026, stream follow-ups, asked by Asher): this pinned "Your camera (Logitech C920)
        // isn't plugged in, or OBS was opened before it was. Plug it in, then press Find cameras in the
        // Camera and OBS row." The line is now the Camera and OBS light's own sentence, and names the camera
        // Find cameras would put in (OBS lists the Facecam here).
        Assert.Equal("The camera (Logitech C920) isn't plugged in, or Windows can't see it. Plug it back in, or press Find cameras in the Stream page's Camera and OBS row to put Elgato Facecam 4K on the stream until it's back.", doubt);
        Assert.Equal(StreamChain.CameraUnpluggedWords("Logitech C920", "Elgato Facecam 4K"), doubt);
        Assert.Null(rig.Screen.CamerasShown?.Picked);

        // No saved camera at all (a first set-up): the tick still fills an empty source with the one there's no doubt about.
        rig.Settings.StreamCameraDeviceId = string.Empty;
        rig.Settings.StreamCameraName = string.Empty;
        Assert.Null(await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None, pickIfMissing: false));
        Assert.Equal(Facecam, rig.CameraSet());
        Assert.Equal(Facecam, rig.Settings.StreamCameraDeviceId);
    }

    [Fact]
    public async Task BugHunt26_4_Lookback_A_stand_in_is_not_remembered_and_the_saved_camera_goes_back_in_when_obs_lists_it_again()
    {
        using var rig = new ObsRig(CameraObs("c920"));
        rig.Settings.StreamCameraDeviceId = "c920";
        rig.Settings.StreamCameraName = "Logitech C920";
        await rig.ConnectedAsync();

        // Go live: the stream needs a picture, so the only other camera stands in.
        Assert.Null(await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None));
        Assert.Equal(Facecam, rig.CameraSet());
        Assert.Equal("c920", rig.Settings.StreamCameraDeviceId);

        // The stand-in is now what OBS's source names. Looked at again, by the tick or by Go live,
        // it is still not remembered (before: this pass saved it over the club's camera).
        CamerasNow(rig.Fake, Facecam, ("Elgato Facecam 4K", Facecam, true), ("Logitech C920", "c920", false));
        var away = await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None, pickIfMissing: false);
        Assert.Contains("Your camera (Logitech C920) isn't plugged in", away);
        Assert.Contains("OBS is showing Elgato Facecam 4K until it's back", away);
        Assert.Null(await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None));
        Assert.Equal("c920", rig.Settings.StreamCameraDeviceId);
        Assert.Equal("Logitech C920", rig.Settings.StreamCameraName);
        Assert.Equal(Facecam, rig.CameraSet());

        // The club's camera is plugged in: it goes back into OBS, even from the tick.
        CamerasNow(rig.Fake, Facecam, ("Elgato Facecam 4K", Facecam, true), ("Logitech C920", "c920", true));
        Assert.Null(await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None, pickIfMissing: false));
        Assert.Equal("c920", rig.CameraSet());
        Assert.Equal("c920", rig.Settings.StreamCameraDeviceId);
        Assert.Equal("The camera is Logitech C920 again.", rig.Screen.Obs[^1]);
        Assert.Equal("c920", rig.Screen.CamerasShown?.Picked?.DeviceId);
    }

    [Fact]
    public void BugHunt26_4_Lookback_Which_camera_in_obs_gives_way_to_the_saved_one()
    {
        const string laptop = "Integrated Camera:\\\\?\\usb#vid_04f2";
        IReadOnlyList<ObsCamera> seen = [new("Elgato Facecam 4K", Facecam, true), new("Integrated Camera", laptop, true), new("Logitech C920", "c920", true)];
        IReadOnlyList<ObsCamera> unplugged = [new("Elgato Facecam 4K", Facecam, false), new("Integrated Camera", laptop, true)];

        // The saved camera is away only when one is saved and OBS can't use it.
        Assert.True(StreamNightRules.SavedCameraIsAway(Facecam, unplugged));
        Assert.True(StreamNightRules.SavedCameraIsAway("left-at-the-old-venue", seen));
        Assert.False(StreamNightRules.SavedCameraIsAway(Facecam, seen));
        Assert.False(StreamNightRules.SavedCameraIsAway(string.Empty, seen));
        Assert.False(StreamNightRules.SavedCameraIsAway(null, unplugged));

        // The stand-in HeatCaller put in gives way once the saved one is listed again.
        Assert.True(StreamNightRules.GoesBackToSavedCamera("c920", "c920", Facecam, seen));

        // After a restart the stand-in isn't known: the laptop's own camera still gives way to a saved plug-in camera.
        Assert.True(StreamNightRules.GoesBackToSavedCamera(laptop, null, Facecam, seen));

        // Another plug-in camera in OBS was picked by a person: left alone.
        Assert.False(StreamNightRules.GoesBackToSavedCamera("c920", null, Facecam, seen));

        // Never while the saved one is still away, when it is already the one in OBS, or with none saved.
        Assert.False(StreamNightRules.GoesBackToSavedCamera(laptop, laptop, Facecam, unplugged));
        Assert.False(StreamNightRules.GoesBackToSavedCamera(Facecam, null, Facecam, seen));
        Assert.False(StreamNightRules.GoesBackToSavedCamera(laptop, laptop, string.Empty, seen));

        // The words read right with no name saved.
        // CHANGED (30 Nov 2026, stream follow-ups, asked by Asher): with nothing showing in its place this
        // began "Your camera isn't plugged in, or OBS was opened before it was." It is the light's sentence now.
        Assert.Equal("The camera isn't plugged in, or Windows can't see it. Plug it back in.", StreamNightRules.CameraAwayWords(string.Empty, null));
        Assert.StartsWith("Your camera (Elgato Facecam 4K) isn't plugged in", StreamNightRules.CameraAwayWords("Elgato Facecam 4K", "Integrated Camera"));
    }

    // ================================================================ #23, lookback: Set up OBS refused inside Go live

    [Fact]
    public void BugHunt26_23_Lookback_Go_live_quotes_the_refusal_not_what_an_earlier_set_up_ended_on()
    {
        // Refused: said as it was, ending on the button that was pressed.
        Assert.Equal(StreamNightRules.NoAddressForObsPcGoLive, StreamNightRules.SetUpStoppedGoLive(StreamNightRules.NoAddressForObsPc, string.Empty));
        Assert.Equal(
            "OBS isn't connected. Open OBS, and say where it is in the Camera and OBS row. Then press Go live again.",
            StreamNightRules.SetUpStoppedGoLive("OBS isn't connected. Open OBS, and say where it is in the Camera and OBS row.", "OBS is set up for HeatCaller."));

        // Began and did not finish: what it ended on, as before.
        Assert.Equal(
            "Set up OBS didn't finish: OBS didn't answer. Then press Go live again.",
            StreamNightRules.SetUpStoppedGoLive(string.Empty, "OBS didn't answer."));
        Assert.Equal(
            "Set up OBS didn't finish: see the Camera and OBS row. Then press Go live again.",
            StreamNightRules.SetUpStoppedGoLive(string.Empty, string.Empty));

        // Never both buttons in one sentence.
        Assert.DoesNotContain("Set up OBS again", StreamNightRules.SetUpStoppedGoLive(StreamNightRules.NoAddressForObsPc, string.Empty));
    }

    [Fact]
    public async Task BugHunt26_23_Lookback_An_obs_pc_set_up_already_gets_the_new_quality_with_no_address_to_give()
    {
        // OBS on another PC, set up already, the server running, and no address that PC can reach.
        using var fake = new FakeObs();
        using var rig = new ObsRig(fake, samePc: false);
        rig.Laptop = null;
        rig.CollectionCurrent = true;
        rig.Whole = true;
        await rig.ConnectedAsync();

        // The upload is measured, so Go live puts the new quality into OBS.
        // Bug hunt 32 C3: this pinned the whole of Set up OBS running here and
        // being refused for want of an address. Only the quality goes in now,
        // which needs no address (the OBS PC has its own already).
        rig.Upload = 12;
        await rig.Flow.FixWhatItCanAsync(CancellationToken.None);

        Assert.Contains(fake.RequestTypes, t => t == "SetVideoSettings");
        Assert.Equal(string.Empty, rig.Flow.LastSetUpRefusal);
        Assert.DoesNotContain(rig.Screen.Told, w => w == StreamNightRules.NoAddressForObsPcGoLive);
        Assert.DoesNotContain(rig.Screen.Told, w => w.StartsWith("Set up OBS didn't finish", StringComparison.Ordinal));
    }

    // ================================================================ #19, lookback: Go live's first YouTube call

    [Fact]
    public async Task BugHunt26_19_Lookback_Go_live_after_an_outage_is_not_refused_at_its_first_youtube_call()
    {
        var rig = new YouTubeOnly();
        rig.Google.On(IsListMine, _ => FakeGoogle.Json(Items()));

        // The race night is already known to the guard, so Go live does not start it again.
        rig.Flow.NewNightStartsAgain(rig.When);

        // An outage left "the club's stream" and "tonight's broadcast" backing off for minutes.
        for (var i = 0; i < 8; i++)
        {
            rig.Api.Http.Guard.Failed("liveStreams.list", rig.Clock.Mono);
            rig.Api.Http.Guard.Failed("liveBroadcasts.list", rig.Clock.Mono);
        }

        // Before: refused unsent at the club's stream, with "waiting... before it asks again".
        await rig.GoLiveAsync();

        Assert.Equal(1, rig.Google.Count(HttpMethod.Post, "/liveBroadcasts"));

        // One press for the whole Go live, made in the flow and handed on.
        var goLive = Between(Source("StreamNightFlow.cs"), "public async Task GoLiveAsync(", "internal const string ServerDidNotStart");
        Assert.Equal(1, goLive.Split("new DirectorsPress()").Length - 1);
        Assert.Contains("YouTubeNight.EnsureStreamAsync(api, S.YouTubeReusableStreamId, title, token, press)", goLive);
    }

    // ================================================================ #12, lookback: yesterday's broadcast left on

    [Fact]
    public void BugHunt26_12_Lookback_A_start_that_is_not_today_is_said_with_its_day()
    {
        var now = new DateTime(2026, 11, 30, 9, 15, 0);
        var today = new DateTime(2026, 11, 30, 0, 20, 0);
        var lastNight = new DateTime(2026, 11, 29, 23, 40, 0);
        var saturday = new DateTime(2026, 11, 28, 14, 0, 0);

        Assert.Equal(AppTime.TimeOfDay(today), StreamNightRules.SinceWords(today, now));

        // Before: the bare time, as if it were today.
        Assert.Equal(AppTime.TimeOfDay(lastNight) + " yesterday", StreamNightRules.SinceWords(lastNight, now));
        Assert.StartsWith(AppTime.TimeOfDay(saturday) + " on ", StreamNightRules.SinceWords(saturday, now));
        Assert.Contains("28", StreamNightRules.SinceWords(saturday, now));

        Assert.Contains("StreamNightRules.SinceWords(since.ToLocalTime(), _p.UtcNow().ToLocalTime())", Source("StreamNightFlow.cs"));
    }

    [Fact]
    public async Task BugHunt26_12_Lookback_Go_live_does_not_take_yesterdays_broadcast_says_so_and_stop_ends_it()
    {
        var rig = new YouTubeOnly();

        // Saved under the race night before, still on air, and it went live 21 hours ago.
        rig.Store.Record = new YouTubeNightRecord { NightId = "2026-11-27", BroadcastId = Video, Title = "Yesterday", StreamId = "stream-1", GoLivePressed = true };
        var since = rig.Clock.Utc.AddHours(-21).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
        rig.Google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson(Video, "live", "Yesterday", "stream-1", actualStart: since))));
        rig.Google.On(HttpMethod.Post, "/liveBroadcasts/transition", BroadcastJson(Video, "complete", "Yesterday", "stream-1"));

        // Twice: the first press shows the key for the second PC.
        await rig.Flow.GoLiveAsync(CancellationToken.None);
        await rig.Flow.GoLiveAsync(CancellationToken.None);

        // Before: taken as tonight's stream ("YouTube is live, since 2:00 PM"), with a piece the 20-hour rule threw away.
        Assert.Equal(YouTubeWords.YesterdaysStillLive, rig.Flow.LiveWords);
        Assert.Equal("YouTube is still live with yesterday's broadcast. Press Stop to end it, then Go live for tonight's.", rig.Flow.LiveWords);
        Assert.True(rig.Flow.YesterdaysStillLive);
        Assert.False(rig.Flow.YouTubeBusy);
        Assert.Null(rig.Flow.Night!.Broadcast);
        Assert.Null(rig.Flow.Night.VideoId);
        Assert.Equal(0, rig.Google.Count(HttpMethod.Post, "/liveBroadcasts"));
        Assert.Equal(Video, rig.Store.Record!.BroadcastId);

        // Stop can end it.
        Assert.True(await rig.Flow.StopStreamAsync(CancellationToken.None));
        Assert.Equal(1, rig.Google.Count(HttpMethod.Post, "/liveBroadcasts/transition"));
        Assert.False(rig.Flow.YesterdaysStillLive);
        Assert.Null(rig.Store.Record);
        Assert.Contains(YouTubeWords.YesterdaysEnded, rig.Flow.LiveWords);

        // And Go live then makes tonight's.
        rig.Google.On(IsListMine, _ => FakeGoogle.Json(Items()));
        await rig.GoLiveAsync();
        Assert.Equal(1, rig.Google.Count(HttpMethod.Post, "/liveBroadcasts"));
    }

    [Fact]
    public async Task BugHunt26_12_Lookback_Stop_ends_yesterdays_broadcast_with_race_video_off_and_no_piece_open()
    {
        var rig = new YouTubeOnly();

        rig.Store.Record = new YouTubeNightRecord { NightId = "2026-11-27", BroadcastId = Video, Title = "Yesterday", StreamId = "stream-1", GoLivePressed = true };
        var since = rig.Clock.Utc.AddHours(-21).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
        rig.Google.On(IsGetById, _ => FakeGoogle.Json(Items(BroadcastJson(Video, "live", "Yesterday", "stream-1", actualStart: since))));
        rig.Google.On(HttpMethod.Post, "/liveBroadcasts/transition", BroadcastJson(Video, "complete", "Yesterday", "stream-1"));

        await rig.Flow.GoLiveAsync(CancellationToken.None);
        await rig.Flow.GoLiveAsync(CancellationToken.None);
        Assert.True(rig.Flow.YesterdaysStillLive);

        // No OBS, no piece of tonight's open, and race video turned off since.
        // Before: Stop came straight back and yesterday's broadcast stayed on air.
        rig.Settings.VideoEnabled = false;
        Assert.True(await rig.Flow.StopStreamAsync(CancellationToken.None));

        Assert.Equal(1, rig.Google.Count(HttpMethod.Post, "/liveBroadcasts/transition"));
        Assert.False(rig.Flow.YesterdaysStillLive);
        Assert.Null(rig.Store.Record);
        Assert.Contains(YouTubeWords.YesterdaysEnded, rig.Flow.LiveWords);

        // It asked about what it was going to end, not about tonight's stream.
        Assert.Equal("End yesterday's YouTube broadcast?", Assert.Single(rig.Screen.Asked));

        // With it gone and race video still off, Stop is turned away as before, unasked.
        Assert.False(await rig.Flow.StopStreamAsync(CancellationToken.None));
        Assert.Single(rig.Screen.Asked);
    }

    [Fact]
    public void BugHunt26_12_Lookback_Stop_asks_about_yesterdays_broadcast_only_when_nothing_of_tonights_is_on()
    {
        Assert.Equal("Stop tonight's stream?", StreamNightRules.StopQuestion(yesterdaysStillLive: false, tonightsOn: true));
        Assert.Equal("Stop tonight's stream?", StreamNightRules.StopQuestion(yesterdaysStillLive: false, tonightsOn: false));
        Assert.Equal("Stop tonight's stream?", StreamNightRules.StopQuestion(yesterdaysStillLive: true, tonightsOn: true));
        Assert.Equal("End yesterday's YouTube broadcast?", StreamNightRules.StopQuestion(yesterdaysStillLive: true, tonightsOn: false));

        var stop = Between(Source("StreamNightFlow.cs"), "public async Task<bool> StopStreamAsync(", "private async Task WriteChaptersAsync(");
        Assert.Contains("if (!S.VideoEnabled && !yesterdays)", stop);
        Assert.Contains("StreamNightRules.StopQuestion(yesterdays, tonightsOn)", stop);
    }

    [Fact]
    public async Task BugHunt26_4_A_camera_obs_lists_is_left_alone_and_remembered()
    {
        using var rig = new ObsRig(CameraObs(Facecam));
        await rig.ConnectedAsync();

        Assert.Null(await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None));

        Assert.Null(rig.CameraSet());
        Assert.Equal(Facecam, rig.Settings.StreamCameraDeviceId);
        Assert.Equal(Facecam, rig.Screen.CamerasShown?.Picked?.DeviceId);
    }

    [Fact]
    public async Task BugHunt26_4_A_camera_list_that_was_not_read_never_unpicks_a_good_camera()
    {
        using var rig = new ObsRig(CameraObs("the-good-camera", listAnswers: false));
        rig.Settings.StreamCameraDeviceId = "the-good-camera";
        rig.Settings.StreamCameraName = "The good camera";
        await rig.ConnectedAsync();

        Assert.Null(await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None));

        Assert.Null(rig.CameraSet());
        Assert.Null(rig.Screen.CamerasShown);
        Assert.Equal("the-good-camera", rig.Settings.StreamCameraDeviceId);
        Assert.Equal("The good camera", rig.Settings.StreamCameraName);
    }

    [Fact]
    public async Task BugHunt26_4_No_camera_in_the_source_and_no_list_from_obs_stops_with_words_that_are_true()
    {
        using var rig = new ObsRig(CameraObs(string.Empty, listAnswers: false));
        await rig.ConnectedAsync();

        var doubt = await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None);

        Assert.Equal(StreamNightRules.NoCameraAndNoList, doubt);
        Assert.DoesNotContain("can't see a camera", doubt);
        Assert.Null(rig.CameraSet());
    }

    [Fact]
    public void BugHunt26_4_Set_up_obs_does_not_write_back_a_camera_obss_list_does_not_hold()
    {
        IReadOnlyList<ObsCamera> seen = [new("Elgato Facecam 4K", Facecam, true), new("Logitech C920", "c920", false)];

        // The box's pick, else the saved one, as before.
        Assert.Equal(Facecam, StreamNightRules.CameraToWriteBack(Facecam, "saved", seen));
        Assert.Equal(Facecam, StreamNightRules.CameraToWriteBack(null, Facecam, seen));
        Assert.Equal(Facecam, StreamNightRules.CameraToWriteBack(string.Empty, Facecam, seen));

        // Not in OBS's list, or greyed out in it: not written back.
        Assert.Null(StreamNightRules.CameraToWriteBack(null, "left-at-the-old-venue", seen));
        Assert.Null(StreamNightRules.CameraToWriteBack("c920", null, seen));
        Assert.Null(StreamNightRules.CameraToWriteBack(null, "gone", []));

        // A stale pick in the box does not hide a good saved one.
        Assert.Equal(Facecam, StreamNightRules.CameraToWriteBack("left-at-the-old-venue", Facecam, seen));

        // The list was not read: nothing is known against the camera, so it is written as before.
        Assert.Equal("left-at-the-old-venue", StreamNightRules.CameraToWriteBack(null, "left-at-the-old-venue", null));
        Assert.Equal("boxed", StreamNightRules.CameraToWriteBack("boxed", "saved", null));

        Assert.Null(StreamNightRules.CameraToWriteBack(null, null, seen));
        Assert.Null(StreamNightRules.CameraToWriteBack(string.Empty, string.Empty, null));

        // Set up OBS asks the rule, with OBS's own list, before it builds what to make.
        var setUp = Between(Source("StreamNightFlow.cs"), "public async Task<bool> SetUpObsAsync(", "public async Task<string?> FillCameraAsync(");
        Assert.True(
            setUp.IndexOf("StreamNightRules.CameraToWriteBack(", StringComparison.Ordinal) < setUp.IndexOf("SetupChoices(samePc, laptop, camera,", StringComparison.Ordinal));
        Assert.Contains("ObsSetup.CameraListAsync(obs, token)", setUp);
    }

    // ================================================================ #7: a failed test's piece

    [Fact]
    public async Task BugHunt26_7_A_test_that_fails_before_its_piece_is_marked_still_leaves_a_test_piece()
    {
        using var rig = new ObsRig(new FakeObs());
        rig.Settings.ObsStartStopWithGoLive = true;
        rig.Settings.RelayEnabled = false;
        await rig.ConnectedAsync();

        // OBS's stream is seen to start only after the test's first look at tonight's pieces.
        var opened = false;
        rig.PageAnswers = async (_, _) =>
        {
            if (!opened)
            {
                opened = true;
                await rig.Fake.SendEventAsync("StreamStateChanged", new { outputActive = true, outputState = "OBS_WEBSOCKET_OUTPUT_STARTED" });
                Assert.True(await TestLinks.Within(Wait, () => rig.Tonight.Pieces.Count == 1));
            }

            return false;
        };

        await rig.Flow.TestTheStreamAsync(CancellationToken.None);

        Assert.StartsWith("The test didn't pass:", rig.Flow.LiveWords);
        Assert.Equal(1, rig.Count("StartStream"));
        Assert.Equal(1, rig.Count("StopStream"));

        // Before: an ordinary piece with no link, counted by the page for the rest of the night.
        var piece = Assert.Single(rig.Tonight.Pieces);
        Assert.True(piece.Test);
        Assert.False(StreamTonight.StillNeedsLink(piece));
    }

    [Fact]
    public async Task BugHunt26_7_A_test_run_over_a_stream_already_going_marks_nothing_for_good()
    {
        // The director's own stream, started before the test: it is the real one again afterwards.
        using var rig = new ObsRig(new FakeObs());
        rig.Settings.ObsStartStopWithGoLive = true;
        rig.Settings.RelayEnabled = false;
        await rig.ConnectedAsync();
        await rig.Fake.StreamStateAsync(true);
        Assert.True(await TestLinks.Within(Wait, () => rig.Link.Status.Streaming && rig.Tonight.Live));

        await rig.Flow.TestTheStreamAsync(CancellationToken.None);

        Assert.Equal(0, rig.Count("StartStream"));
        Assert.Equal(0, rig.Count("StopStream"));
        Assert.False(rig.Tonight.Pieces[^1].Test);
    }

    // ================================================================ The source, for what needs a window

    private static string RepoRoot
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);

            while (folder is not null)
            {
                if (File.Exists(Path.Combine(folder.FullName, "check.cmd")))
                {
                    return folder.FullName;
                }

                folder = folder.Parent;
            }

            throw new DirectoryNotFoundException("No folder with check.cmd in it above " + AppContext.BaseDirectory);
        }
    }

    private static string Source(string fileName) =>
        File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", fileName));

    private static string Between(string source, string from, string to)
    {
        var start = source.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{from}' is not in the source any more.");
        var end = source.IndexOf(to, start, StringComparison.Ordinal);
        Assert.True(end > start, $"'{to}' is not after '{from}' in the source any more.");
        return source[start..end];
    }

    // ---------------------------------------------------------------- merged with the camera watch: the club's camera in another USB socket

    private const string FacecamNewSocket = Facecam + "#7&1aa2b3c";
    private const string LaptopCamera = "Integrated Camera:\\\\?\\usb#vid_04f2";

    [Fact]
    public void BugHunt26_Merged_The_saved_camera_in_another_usb_socket_is_not_away_and_not_a_stand_in()
    {
        // OBS keeps the old id greyed out and lists the same camera under a new one.
        IReadOnlyList<ObsCamera> moved = [new("Integrated Camera", LaptopCamera, true), new("Elgato Facecam 4K", Facecam, false), new("Elgato Facecam 4K", FacecamNewSocket, true)];
        IReadOnlyList<ObsCamera> pulled = [new("Integrated Camera", LaptopCamera, true), new("Elgato Facecam 4K", Facecam, false)];

        // Before: the exact id was wanted, so the club's own camera read as away.
        Assert.False(StreamNightRules.SavedCameraIsAway(Facecam, moved));
        Assert.True(StreamNightRules.SavedCameraIsAway(Facecam, pulled));

        // The laptop's camera standing in gives way to it, found under its new id.
        Assert.True(StreamNightRules.GoesBackToSavedCamera(LaptopCamera, LaptopCamera, Facecam, moved));
        Assert.True(StreamNightRules.GoesBackToSavedCamera(LaptopCamera, null, Facecam, moved));
        Assert.False(StreamNightRules.GoesBackToSavedCamera(LaptopCamera, LaptopCamera, Facecam, pulled));

        // The same camera under its old and new id is not something to go back to, either way round.
        Assert.False(StreamNightRules.GoesBackToSavedCamera(FacecamNewSocket, null, Facecam, moved));
        Assert.False(StreamNightRules.GoesBackToSavedCamera(Facecam, null, FacecamNewSocket, moved));

        // Set up OBS writes it back under the id OBS lists it by now.
        Assert.Equal(FacecamNewSocket, StreamNightRules.CameraToWriteBack(null, Facecam, moved));
        Assert.Null(StreamNightRules.CameraToWriteBack(null, Facecam, pulled));
    }

    [Fact]
    public async Task BugHunt26_Merged_The_clubs_camera_in_another_usb_socket_is_remembered_under_its_new_id()
    {
        using var rig = new ObsRig(CameraObs(Facecam));
        rig.Settings.StreamCameraDeviceId = Facecam;
        rig.Settings.StreamCameraName = "Elgato Facecam 4K";
        await rig.ConnectedAsync();

        // The source still names the old id; OBS finds the camera by its name.
        CamerasNow(rig.Fake, Facecam, ("Integrated Camera", LaptopCamera, true), ("Elgato Facecam 4K", Facecam, false), ("Elgato Facecam 4K", FacecamNewSocket, true));

        // Before: "Your camera isn't plugged in", the laptop's camera put in its place by Go live, and nothing remembered.
        Assert.Null(await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None, pickIfMissing: false));
        Assert.Null(await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None));
        Assert.Null(rig.CameraSet());
        Assert.Equal(FacecamNewSocket, rig.Settings.StreamCameraDeviceId);
        Assert.Equal("Elgato Facecam 4K", rig.Settings.StreamCameraName);
        Assert.Equal(FacecamNewSocket, rig.Screen.CamerasShown?.Picked?.DeviceId);
    }

    [Fact]
    public async Task BugHunt26_Merged_The_clubs_camera_back_in_another_usb_socket_takes_the_laptop_cameras_place()
    {
        using var rig = new ObsRig(CameraObs(LaptopCamera));
        rig.Settings.StreamCameraDeviceId = Facecam;
        rig.Settings.StreamCameraName = "Elgato Facecam 4K";
        await rig.ConnectedAsync();

        // The laptop's own camera is in OBS; the club's camera is plugged in again, in another socket.
        CamerasNow(rig.Fake, LaptopCamera, ("Integrated Camera", LaptopCamera, true), ("Elgato Facecam 4K", Facecam, false), ("Elgato Facecam 4K", FacecamNewSocket, true));

        // Before: not found by its old id, so the laptop's camera stayed and was saved over the club's.
        Assert.Null(await rig.Flow.FillCameraAsync(rig.Link, CancellationToken.None, pickIfMissing: false));
        Assert.Equal(FacecamNewSocket, rig.CameraSet());
        Assert.Equal(FacecamNewSocket, rig.Settings.StreamCameraDeviceId);
        Assert.Equal("The camera is Elgato Facecam 4K again.", rig.Screen.Obs[^1]);
    }
}
