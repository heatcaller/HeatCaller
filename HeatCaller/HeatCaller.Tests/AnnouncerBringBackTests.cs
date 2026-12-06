namespace HeatCaller.Tests;

/// <summary>
/// The iPad Announcer plan, U3 (6 Dec 2026, Asher): after Not Now, Bring back
/// shows for 5 seconds and puts the card back as if Not Now had never been
/// pressed. One brush of a tablet used to lose a good nudge for the race.
/// </summary>
public sealed class AnnouncerBringBackTests : IDisposable
{
    private readonly TempAppData _data = new();

    public void Dispose() => _data.Dispose();

    private static readonly DateTime Now = new(2026, 12, 6, 20, 0, 0, DateTimeKind.Utc);

    private static Nudge Lily() =>
        new(NudgeKind.FarSide, "up:1:T1:3", "Lily", "up to 3rd", "Lily is up to 3rd.", Now, TimeSpan.FromSeconds(30));

    [Fact]
    public void Bring_back_puts_the_card_up_again_as_if_Not_Now_had_never_been_pressed()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        var nudge = Lily();
        booth.Pick(new[] { nudge }, booth.Context(Now, HumanRole.Nudges, juniorHeat: false));
        Assert.Same(nudge, booth.Showing);

        var undo = booth.NotNowWithUndo(nudge, Now);
        Assert.Null(booth.Showing);
        Assert.Contains(nudge.Kind, booth.Rested);
        Assert.Contains(nudge.Key, booth.UsedTonight);

        Assert.True(booth.BringBack(undo, Now.AddSeconds(4)));

        Assert.Same(nudge, booth.Showing);
        Assert.DoesNotContain(nudge.Kind, booth.Rested);
        Assert.DoesNotContain(nudge.Key, booth.UsedTonight);
        Assert.False(booth.Weights.ContainsKey(nudge.Kind));
        Assert.Empty(booth.Tonight.NotNow);
    }

    [Fact]
    public void A_kind_already_resting_and_its_old_weight_are_kept_as_they_were()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        var nudge = Lily();
        booth.Rested.Add(nudge.Kind);
        booth.Weights[nudge.Kind] = 0.7;
        booth.Tonight.NotNow[BoothNight.KindOf(nudge.Kind)] = 2;
        var before = new Dictionary<string, int>(booth.Tonight.NotNow);

        var undo = booth.NotNowWithUndo(nudge, Now);
        Assert.True(booth.BringBack(undo, Now.AddSeconds(1)));

        Assert.Contains(nudge.Kind, booth.Rested);
        Assert.Equal(0.7, booth.Weights[nudge.Kind]);
        Assert.Equal(before, booth.Tonight.NotNow);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    [InlineData(-1, false)]
    public void Bring_back_is_open_for_five_seconds(int seconds, bool open)
    {
        Assert.Equal(open, BoothLive.BringBackOpen(Now, Now.AddSeconds(seconds)));

        var booth = new BoothLive();
        booth.FollowRace(1);
        var undo = booth.NotNowWithUndo(Lily(), Now);
        Assert.Equal(open, booth.BringBack(undo, Now.AddSeconds(seconds)));
    }

    [Fact]
    public void Take_never_counts_below_nothing()
    {
        var counts = new Dictionary<string, int> { ["Brief"] = 1 };

        BoothNight.Take(counts, "Brief");
        BoothNight.Take(counts, "Brief");

        Assert.Empty(counts);
    }

    [Fact]
    public void On_the_iPad_Not_Now_then_Bring_back_shows_the_same_card_and_offers_Bring_back_once()
    {
        var history = new List<SessionRecord>
        {
            Race(DateTime.UtcNow.AddDays(-1), "Jake", "Mia"),
            Race(DateTime.UtcNow.AddDays(-2), "Jake", "Mia"),
            Race(DateTime.UtcNow.AddDays(-3), "Jake", "Mia"),
        };

        var (key, away, offered, back, keyAfter, again, late) = StaThread.Run(() =>
        {
            var profiles = ProfileStore.Load();
            using var announcer = new AnnouncerControl(
                new RaceTiming(new RaceControlSession()),
                profiles,
                SessionHistoryStore.FromSessions(history),
                DayScheduleStore.Load(),
                new AnnouncementService(profiles, VoiceSettingsStore.Load(), SoundEffectsStore.Load()),
                commentary: null,
                settings: new AppSettings(),
                undo: new UndoService())
            {
                NextRaces = () => new[] { new UpcomingRace("Heat 4", new[] { "Jake", "Mia" }, OnTrack: false) },
            };

            announcer.RefreshBooth();
            var key = announcer.BannerKeyNow();
            Assert.NotNull(key);

            var now = DateTime.UtcNow;
            var away = announcer.TabletPress(new AnnouncerPress("notnow", null, key, "1"), now)!;
            var offered = announcer.BuildView(now).CanBringBack;
            var back = announcer.TabletPress(new AnnouncerPress("bringback", null, null, "2"), now)!;
            var keyAfter = announcer.BannerKeyNow();
            var again = announcer.TabletPress(new AnnouncerPress("bringback", null, null, "3"), now)!;

            announcer.TabletPress(new AnnouncerPress("notnow", null, key, "4"), now);
            var late = announcer.BringBoothCardBack(DateTime.UtcNow.AddSeconds(6));
            return (key, away, offered, back, keyAfter, again, late);
        }, TimeSpan.FromMinutes(2), () => "Bring back from the iPad");

        Assert.True(away.Ok, away.Message);
        Assert.True(offered);
        Assert.True(back.Ok, back.Message);
        Assert.Equal(key, keyAfter);
        Assert.False(again.Ok);
        Assert.Equal(AnnouncerPressRules.BringBackGone, again.Message);
        Assert.False(late);
    }

    [Fact]
    public void The_page_shows_Bring_back_where_Not_Now_was_and_sends_the_press()
    {
        var page = new WebServerService(new RaceTiming(new RaceControlSession()), ProfileStore.Load(), settings: new AppSettings())
            .BuildAnnouncerPage();

        Assert.Contains("<button id=\"backBtn\" hidden>Bring back</button>", page);
        Assert.Contains("press:'bringback'", page);
        Assert.Contains("\"bringBack\":true", AnnouncerJson.Body(AnnouncerView.Empty with { CanBringBack = true }));
    }

    private static SessionRecord Race(DateTime startedUtc, params string[] finishOrder) => new()
    {
        SessionType = RaceSessionType.Race,
        StartedAtUtc = startedUtc,
        Results = finishOrder.Select((t, i) => new SessionResultEntry { Position = i + 1, Transponder = t }).ToList(),
    };
}
