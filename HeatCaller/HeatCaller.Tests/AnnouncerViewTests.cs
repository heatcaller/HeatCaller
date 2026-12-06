using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// The iPad Announcer plan, steps 1 to 3 (6 Dec 2026): the Announcer view,
/// its rules, and its JSON. What the screen says is worked out with no
/// window, the PC's screen says what it always did, the view is current with
/// the window shut, and no transponder reaches the iPad.
/// </summary>
public sealed class AnnouncerViewTests : IDisposable
{
    private readonly TempAppData _data = new();

    public void Dispose() => _data.Dispose();

    // --- The rules -----------------------------------------------------------------------

    [Theory]
    [InlineData(RaceState.Racing, FlagState.Green, false, "GREEN FLAG")]
    [InlineData(RaceState.Racing, FlagState.Red, false, "RED FLAG")]
    [InlineData(RaceState.Countdown, FlagState.None, false, "COUNTDOWN")]
    [InlineData(RaceState.Staging, FlagState.None, false, "STAGING")]
    [InlineData(RaceState.Finished, FlagState.None, false, "FINISHED")]
    [InlineData(RaceState.Idle, FlagState.None, false, "IDLE")]
    [InlineData(RaceState.Idle, FlagState.WarmUp, true, "WARM-UP")]
    public void The_state_word_is_what_the_screen_always_said(RaceState state, FlagState flag, bool warmingUp, string expected) =>
        Assert.Equal(expected, AnnouncerViewRules.StateWord(state, flag, warmingUp));

    [Fact]
    public void On_deck_reads_as_the_screen_wrote_it_and_is_empty_with_nothing_left()
    {
        Assert.Equal("ON DECK:  7:30 PM  Stock Buggy  Heat 2", AnnouncerViewRules.OnDeck("7:30 PM", "Stock Buggy", "Heat 2"));
        Assert.Equal("ON DECK:  7:30 PM  Stock Buggy", AnnouncerViewRules.OnDeck("7:30 PM", "Stock Buggy", ""));
        Assert.Equal(string.Empty, AnnouncerViewRules.OnDeck(null, "Stock Buggy", "Heat 2"));
    }

    [Fact]
    public void A_lapped_car_reads_one_lap_on_the_ipad_and_plus_1L_on_the_pc()
    {
        Assert.Equal("1 lap", AnnouncerViewRules.TabletGap(new RaceGap(1, null)));
        Assert.Equal("2 laps", AnnouncerViewRules.TabletGap(new RaceGap(2, null)));
        Assert.Equal("+0.432", AnnouncerViewRules.TabletGap(new RaceGap(0, 432)));
        Assert.Equal("+1L", RaceGaps.Format(new RaceGap(1, null)));
    }

    [Fact]
    public void A_battle_is_a_second_or_less_on_the_same_lap()
    {
        Assert.True(AnnouncerViewRules.IsBattle(new RaceGap(0, 1000)));
        Assert.True(AnnouncerViewRules.IsBattle(new RaceGap(0, 120)));
        Assert.False(AnnouncerViewRules.IsBattle(new RaceGap(0, 1001)));
        Assert.False(AnnouncerViewRules.IsBattle(new RaceGap(1, null)));
    }

    [Fact]
    public void Rows_tighten_only_over_eight_cars()
    {
        Assert.False(AnnouncerViewRules.TightRows(8));
        Assert.True(AnnouncerViewRules.TightRows(9));
        Assert.True(AnnouncerViewRules.TightRows(12));
    }

    [Fact]
    public void Ask_by_typing_and_the_next_grid_are_only_between_races()
    {
        Assert.True(AnnouncerViewRules.BetweenRaces(RaceState.Idle, false));
        Assert.True(AnnouncerViewRules.BetweenRaces(RaceState.Finished, false));
        Assert.False(AnnouncerViewRules.BetweenRaces(RaceState.Racing, false));
        Assert.False(AnnouncerViewRules.BetweenRaces(RaceState.Staging, false));
        Assert.False(AnnouncerViewRules.BetweenRaces(RaceState.Countdown, false));
        Assert.False(AnnouncerViewRules.BetweenRaces(RaceState.Idle, true));
    }

    [Fact]
    public void The_order_rows_mark_the_fastest_lap_and_the_battles_and_never_carry_a_transponder()
    {
        var race = Race(("T1", 10_000), ("T2", 10_400), ("T3", 13_000));
        var ordered = race.GetOrderedStandings();
        var rows = AnnouncerViewRules.OrderRows(ordered,
            t => t == "T1" ? "Mia Torres" : t == "T2" ? "Jake Lee" : null,
            t => "id-" + t.ToLowerInvariant().Replace("t", "x"),
            _ => new[] { "#D7263D" },
            ordered[1].TransponderId);

        Assert.Equal(new[] { 1, 2, 3 }, rows.Select(r => r.Place));
        Assert.Equal("-", rows[0].Gap);
        Assert.Equal("Car 3", rows[2].Name);
        Assert.False(rows[0].Battle);
        Assert.True(rows[1].Battle);
        Assert.False(rows[2].Battle);
        Assert.True(rows[1].Fastest);
        Assert.False(rows[0].Fastest);
        Assert.DoesNotContain(rows, r => r.Name.Contains("T3") || r.Id.Contains("T"));
    }

    [Fact]
    public void A_cars_colors_are_its_livery_as_a_screen_draws_them()
    {
        Assert.Equal(new[] { "#D7263D", "#D4A72C" }, AnnouncerViewRules.LiveryHex(new[] { "red", "gold", "not a color" }));
        Assert.Empty(AnnouncerViewRules.LiveryHex(null));
    }

    [Fact]
    public void The_next_grid_is_in_grid_order_with_its_marshals()
    {
        var race = new UpcomingRace("Heat 5", new[] { "T2", "T1", "" }, OnTrack: false, RoundId: "r5");
        var (title, rows, marshals) = AnnouncerViewRules.NextGrid(race,
            t => t switch { "T1" => "Mia Torres", "T2" => "Jake Lee", "T9" => "Sam Ortiz", _ => null },
            t => "id" + t, _ => Array.Empty<string>(), new[] { ("T9", "Corner 2"), ("T8", "Corner 3") });

        Assert.Equal("Next: Heat 5", title);
        Assert.Equal(new[] { "Jake Lee", "Mia Torres" }, rows.Select(r => r.Name));
        Assert.Equal(new[] { 1, 2 }, rows.Select(r => r.Slot));
        Assert.Equal(new[] { "Sam Ortiz - Corner 2" }, marshals);
        Assert.Empty(AnnouncerViewRules.NextGrid(null, _ => null, t => t, _ => Array.Empty<string>(), Array.Empty<(string, string)>()).Rows);
    }

    [Fact]
    public void The_spotlight_says_what_it_always_said()
    {
        var race = Race(("T1", 10_000), ("T2", 10_400));
        var standing = race.GetOrderedStandings()[0];

        var lines = AnnouncerViewRules.SpotlightLines(standing, 1, standing.FastestLapMs - 250, "Short", "B6.4", "Stock Buggy", "First year\nracing");

        Assert.StartsWith("P1   ", lines[0]);
        Assert.Contains("Personal best on Short", lines[^3]);
        Assert.Contains("running 0.250s off it today", lines[^3]);
        Assert.Equal("Car: B6.4   Class: Stock Buggy", lines[^2]);
        Assert.Equal("Note: First year racing", lines[^1]);
        Assert.Equal(AnnouncerViewRules.NoSpotlight, AnnouncerViewRules.SpotlightText(AnnouncerViewRules.SpotlightLines(null, 0, 0, null, null, null, null)));
    }

    [Fact]
    public void Talking_points_keep_their_order_and_split_into_time_and_words()
    {
        var rows = AnnouncerViewRules.TalkingPointRows("What a fight", new[] { "Mia leads Jake by only 0.400s" },
            new[] { "7:42 PM   Mia takes the lead", "7:40 PM   Green flag" });

        Assert.Equal(new[] { "“What a fight”", "* Mia leads Jake by only 0.400s", "7:42 PM   Mia takes the lead", "7:40 PM   Green flag" }, rows);

        var points = AnnouncerViewRules.Points(rows, text => text == "Mia takes the lead");
        Assert.Equal(new[] { AnnouncerPointKind.Suggested, AnnouncerPointKind.Observation, AnnouncerPointKind.Said, AnnouncerPointKind.Said }, points.Select(p => p.Kind));
        Assert.Equal("7:42 PM", points[2].Time);
        Assert.Equal("Mia takes the lead", points[2].Text);
        Assert.True(points[2].HeatCaller);
        Assert.False(points[3].HeatCaller);
    }

    [Fact]
    public void Two_cards_with_the_same_words_in_different_races_have_different_keys()
    {
        var first = AnnouncerViewRules.CardKey("Co-announcer", "MIA - never beaten Jake", 4);
        var again = AnnouncerViewRules.CardKey("Co-announcer", "MIA - never beaten Jake", 4);
        var nextRace = AnnouncerViewRules.CardKey("Co-announcer", "MIA - never beaten Jake", 5);

        Assert.Equal(first, again);
        Assert.NotEqual(first, nextRace);
        Assert.NotEqual(first, AnnouncerViewRules.CardKey("Co-announcer", "JAKE - two wins tonight", 4));
    }

    [Fact]
    public void A_transponder_in_a_line_is_taken_out_whole_words_only()
    {
        Assert.Equal("a car takes the lead", AnnouncerViewRules.WithoutTransponders("4471203 takes the lead", new[] { "4471203" }));
        Assert.Equal("Car 44712039 leads", AnnouncerViewRules.WithoutTransponders("Car 44712039 leads", new[] { "4471203" }));
    }

    [Fact]
    public void The_summary_card_falls_back_to_the_last_line_muted()
    {
        Assert.Equal(("LAST RACE SUMMARY", "“Mia won.”", true), AnnouncerViewRules.Summary("Mia won.", "x", "intro", true));
        Assert.Equal(("LAST LINE (INTRO)", "“Welcome.”", false), AnnouncerViewRules.Summary(null, "Welcome.", "intro", true));
        Assert.Equal(("LAST RACE SUMMARY", AnnouncerControl.NoSummaryText(false), false), AnnouncerViewRules.Summary(null, null, null, false));
    }

    [Fact]
    public void Only_a_chip_that_needs_looking_at_reaches_the_ipad()
    {
        Assert.Null(AnnouncerViewRules.Chip("Mic", new ChipStatus("Hearing you", ChipLevel.Fine), present: true));
        Assert.Null(AnnouncerViewRules.Chip("Mic", new ChipStatus("Off", ChipLevel.Off), present: false));
        Assert.Equal(new AnnouncerChip("Mic", false), AnnouncerViewRules.Chip("Mic", new ChipStatus("Unplugged", ChipLevel.Check), present: true));
        Assert.Equal(new AnnouncerChip("Earpiece", true), AnnouncerViewRules.Chip("Earpiece", new ChipStatus("Off", ChipLevel.Off), present: true));
    }

    // --- The JSON -------------------------------------------------------------------------

    [Fact]
    public void A_page_with_the_version_gets_same_and_the_clock_and_any_other_gets_the_whole_view()
    {
        var view = AnnouncerView.Empty with { ClockBig = "2:48 left", ClockSmall = "02:12 elapsed" };
        var published = new AnnouncerPublished(7, AnnouncerJson.Body(view), view);

        using var same = JsonDocument.Parse(AnnouncerJson.Answer(published, 7));
        Assert.True(same.RootElement.GetProperty("same").GetBoolean());
        Assert.Equal("2:48 left", same.RootElement.GetProperty("live").GetProperty("big").GetString());
        Assert.False(same.RootElement.TryGetProperty("view", out _));

        using var whole = JsonDocument.Parse(AnnouncerJson.Answer(published, 6));
        Assert.Equal(7, whole.RootElement.GetProperty("v").GetInt32());
        Assert.Equal("IDLE", whole.RootElement.GetProperty("view").GetProperty("state").GetString());

        using var first = JsonDocument.Parse(AnnouncerJson.Answer(published, null));
        Assert.True(first.RootElement.TryGetProperty("view", out _));
    }

    [Fact]
    public void The_clock_is_not_in_the_versioned_body()
    {
        var a = AnnouncerView.Empty with { ClockBig = "2:48 left" };
        var b = AnnouncerView.Empty with { ClockBig = "2:47 left", BannerFresh = 0.4 };

        Assert.Equal(AnnouncerJson.Body(a), AnnouncerJson.Body(b));
        Assert.NotEqual(AnnouncerJson.Body(a), AnnouncerJson.Body(a with { OnDeck = "ON DECK:  7:30 PM" }));
    }

    // --- The view on the control ---------------------------------------------------------

    [Fact]
    public void The_view_is_current_with_the_announcer_window_shut()
    {
        var seen = StaThread.Run(() =>
        {
            var (announcer, race, _) = Make();
            using var _ = announcer;

            // A control with no parent says it is visible; hide it, as a shut window is.
            announcer.Visible = false;
            Assert.False(announcer.Visible);
            announcer.RefreshLive();
            var before = announcer.PublishedView;

            race.Stage();
            race.GreenFlag(0);
            Cross(race, "4471203", 5_000);
            Cross(race, "5512340", 5_200);
            Cross(race, "4471203", 15_000);
            announcer.RefreshLive();

            return (Before: before, After: announcer.PublishedView);
        }, TimeSpan.FromMinutes(2), () => "the Announcer view with its window shut");

        Assert.Equal("GREEN FLAG", seen.After.View.State);
        Assert.Equal(2, seen.After.View.Order.Count);
        Assert.Equal("Mia Torres", seen.After.View.Order[0].Name);
        Assert.True(seen.After.Version > seen.Before.Version);
    }

    [Fact]
    public void Spotlights_are_per_car_by_row_id_and_nothing_in_the_view_carries_a_transponder()
    {
        var (json, view) = StaThread.Run(() =>
        {
            var (announcer, race, _) = Make();
            using var _ = announcer;

            race.Stage();
            race.GreenFlag(0);
            Cross(race, "4471203", 5_000);
            Cross(race, "5512340", 5_200);
            Cross(race, "4471203", 15_000);
            Cross(race, "5512340", 15_600);
            announcer.PublishView();

            return (AnnouncerJson.Answer(announcer.PublishedView, null), announcer.ViewNow);
        }, TimeSpan.FromMinutes(2), () => "the spotlights in the view");

        Assert.Equal(view.Order.Select(r => r.Id).OrderBy(i => i), view.Spotlights.Keys.OrderBy(k => k));
        Assert.All(view.Spotlights.Values, lines => Assert.NotEmpty(lines));

        // The car with no profile is "Car 2", never its transponder.
        Assert.Contains(view.Order, r => r.Name == "Car 2");
        Assert.DoesNotContain("4471203", json);
        Assert.DoesNotContain("5512340", json);
    }

    [Fact]
    public void The_version_holds_while_only_the_clock_moves()
    {
        var (first, second) = StaThread.Run(() =>
        {
            var (announcer, _, _) = Make();
            using var _ = announcer;
            announcer.PublishView();
            var a = announcer.PublishedView.Version;
            announcer.PublishView();
            return (a, announcer.PublishedView.Version);
        }, TimeSpan.FromMinutes(2), () => "the view's version");

        Assert.Equal(first, second);
    }

    // --- Helpers --------------------------------------------------------------------------

    private static RaceTiming Race(params (string Car, uint FirstLapAt)[] cars)
    {
        var race = new RaceTiming(new RaceControlSession { IsDemoMode = true });
        race.Stage();
        race.GreenFlag(0);

        foreach (var (car, at) in cars)
        {
            Cross(race, car, at / 2);
        }

        foreach (var (car, at) in cars)
        {
            Cross(race, car, at / 2 + at);
        }

        return race;
    }

    private static void Cross(RaceTiming race, string car, uint at) =>
        race.ProcessLapEvent(new DirectLapEvent { TransponderId = car, DeviceTimeMs = at, SignalHits = 5, SignalStrength = 100 });

    /// <summary>An Announcer window with one named driver and one car nobody has named, never shown.</summary>
    internal static (AnnouncerControl Announcer, RaceTiming Race, AppSettings Settings) Make(Func<string, bool>? sayToRoom = null, AppSettings? settings = null)
    {
        var profiles = ProfileStore.Load();
        profiles.Upsert(new DriverProfile { Transponder = "4471203", DriverName = "Mia Torres" });
        var race = new RaceTiming(new RaceControlSession { IsDemoMode = true });
        settings ??= new AppSettings();

        var announcer = new AnnouncerControl(
            race,
            profiles,
            SessionHistoryStore.FromSessions(new List<SessionRecord>()),
            DayScheduleStore.Load(),
            new AnnouncementService(profiles, VoiceSettingsStore.Load(), SoundEffectsStore.Load()),
            commentary: null,
            settings: settings,
            undo: new UndoService())
        {
            NextRaces = () => Array.Empty<UpcomingRace>(),
            SayToRoom = sayToRoom ?? (_ => true),
        };

        return (announcer, race, settings);
    }
}
