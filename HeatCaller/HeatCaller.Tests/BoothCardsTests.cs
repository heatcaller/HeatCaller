using HeatCaller;

namespace HeatCaller.Tests;

/// <summary>
/// Step 4 of the co-announcer (2 Dec 2026, Asher: "proceed from step to
/// step"): the brief, the after-the-flag card, the booth's memory of the race
/// and the card on the Announcer window.
/// </summary>
public class BoothCardsTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 20, 0, 0, DateTimeKind.Utc);

    private static string Name(string t) => t;

    private static DriverProfile? NoProfile(string t) => null;

    private static SessionRecord Race(DateTime startedUtc, params string[] finishOrder) => Race(startedUtc, finishOrder.Select(t => (t, 0L)).ToArray());

    private static SessionRecord Race(DateTime startedUtc, params (string Transponder, long FastLapMs)[] finishOrder) => new()
    {
        SessionType = RaceSessionType.Race,
        StartedAtUtc = startedUtc,
        // A personal best is on one layout (lookback, 2 Dec 2026).
        TrackLayoutName = "Club layout",
        Results = finishOrder.Select((r, i) => new SessionResultEntry
        {
            Position = i + 1,
            Transponder = r.Transponder,
            FastLapMs = r.FastLapMs,
        }).ToList(),
    };

    private static DateTime NightOf(DateTime utc) => utc.AddHours(-6).Date;

    // ---- The brief ----------------------------------------------------------

    [Fact]
    public void The_favourite_is_the_driver_with_the_most_wins_in_their_last_four()
    {
        var history = new[]
        {
            Race(Now.AddDays(-1), "Jake", "Mia"),
            Race(Now.AddDays(-2), "Jake", "Mia"),
            Race(Now.AddDays(-3), "Mia", "Jake"),
            Race(Now.AddDays(-4), "Jake", "Mia"),
            Race(Now.AddDays(-5), "Mia", "Jake"),
        };

        var line = BoothStories.Favourite(new[] { "Jake", "Mia" }, BoothStories.Races(history).OrderByDescending(r => r.StartedAtUtc).ToList(), Name);

        Assert.NotNull(line);
        Assert.Equal("JAKE - won 3 of the last 4", line!.Card);
        Assert.Equal("Jake has won three of their last four races.", line.Long);
    }

    [Fact]
    public void One_win_is_not_a_favourite()
    {
        var history = new[] { Race(Now.AddDays(-1), "Jake", "Mia"), Race(Now.AddDays(-2), "Mia", "Jake") };

        Assert.Null(BoothStories.Favourite(new[] { "Jake", "Mia" }, history, Name));
    }

    [Fact]
    public void The_fight_is_a_driver_who_has_never_beaten_another_in_three_races_together()
    {
        var history = new[]
        {
            Race(Now.AddDays(-1), "Jake", "Mia"),
            Race(Now.AddDays(-2), "Jake", "Tom", "Mia"),
            Race(Now.AddDays(-3), "Jake", "Mia"),
        };

        var line = BoothStories.Fight(new[] { "Mia", "Jake" }, history, Name);

        Assert.NotNull(line);
        Assert.Equal("MIA - never beaten Jake", line!.Card);
    }

    [Fact]
    public void Two_races_together_is_not_a_fight()
    {
        var history = new[] { Race(Now.AddDays(-1), "Jake", "Mia"), Race(Now.AddDays(-2), "Jake", "Mia") };

        Assert.Null(BoothStories.Fight(new[] { "Mia", "Jake" }, history, Name));
    }

    [Fact]
    public void The_person_is_a_first_race_here_or_a_driver_back_after_weeks_away()
    {
        var history = new[] { Race(Now.AddDays(-42), "Sam", "Jake") };

        var first = BoothStories.Person(new[] { "Lily" }, history, Name, NoProfile, Now);
        var back = BoothStories.Person(new[] { "Sam" }, history, Name, NoProfile, Now);

        Assert.Equal("LILY - first race here", first!.Card);
        Assert.Equal("SAM - back after six weeks", back!.Card);
    }

    [Fact]
    public void Practice_and_demos_do_not_count_in_the_brief()
    {
        var practice = Race(Now.AddDays(-1), "Jake", "Mia");
        practice.SessionType = RaceSessionType.Practice;
        var demo = Race(Now.AddDays(-2), "Jake", "Mia");
        demo.IsDemo = true;

        var brief = BoothStories.Brief(new[] { "Jake", "Mia" }, new[] { practice, demo, Race(Now.AddDays(-3), "Jake", "Mia") }, Name, NoProfile, Now);

        Assert.DoesNotContain(brief, l => l.Shape == "brief.favourite");
    }

    [Fact]
    public void The_brief_has_at_most_three_lines_each_about_a_different_driver()
    {
        var history = new[]
        {
            Race(Now.AddDays(-1), "Jake", "Mia"),
            Race(Now.AddDays(-2), "Jake", "Mia"),
            Race(Now.AddDays(-3), "Jake", "Mia"),
        };

        var brief = BoothStories.Brief(new[] { "Jake", "Mia", "Lily" }, history, Name, NoProfile, Now);

        Assert.Equal(new[] { "Jake", "Mia", "Lily" }, brief.Select(l => l.Transponder));
    }

    // ---- After the flag -----------------------------------------------------

    [Fact]
    public void A_first_win_is_said_for_a_driver_who_has_raced_here_before()
    {
        var before = Race(Now.AddDays(-7), "Jake", "Mia");
        var race = Race(Now, "Mia", "Jake");

        var card = BoothStories.AfterTheFlag(race, new[] { before, race }, Name, _ => 0, _ => true, NightOf);

        Assert.Equal("MIA - first win", card[0].Card);
    }

    [Fact]
    public void A_winner_with_no_race_here_before_is_not_called_a_first_win()
    {
        // WHY: on a new install, with no history, every winner was "first win".
        var race = Race(Now, "Mia", "Jake");

        var card = BoothStories.AfterTheFlag(race, new[] { race }, Name, _ => 0, _ => true, NightOf);

        Assert.DoesNotContain(card, l => l.Shape == "after.first-win");
    }

    [Fact]
    public void A_second_win_on_the_same_race_night_counts_across_midnight()
    {
        // 11pm and 1am local on the same 6am-to-6am night (NightOf here is UTC - 6 h).
        var earlier = Race(new DateTime(2026, 12, 2, 23, 0, 0, DateTimeKind.Utc), "Jake", "Mia");
        var race = Race(new DateTime(2026, 12, 3, 1, 0, 0, DateTimeKind.Utc), "Jake", "Mia");

        var card = BoothStories.AfterTheFlag(race, new[] { earlier, race }, Name, _ => 0, _ => true, NightOf);

        Assert.Equal("JAKE - 2nd win tonight", card[0].Card);
        Assert.Equal("That's Jake's second win tonight.", card[0].Long);
    }

    [Fact]
    public void A_pb_outside_the_top_three_gets_the_moment_down_the_order_and_one_inside_does_not()
    {
        var before = Race(Now.AddDays(-7), ("A", 10_000L), ("B", 10_000L), ("C", 10_000L), ("D", 10_000L), ("E", 10_000L));
        var race = Race(Now, ("B", 11_000L), ("A", 9_000L), ("C", 10_500L), ("D", 10_500L), ("E", 9_800L));

        var card = BoothStories.AfterTheFlag(race, new[] { before, race }, Name, _ => 0, _ => true, NightOf);

        Assert.Contains(card, l => l.Transponder == "E" && l.Shape == "after.pb");
        Assert.DoesNotContain(card, l => l.Transponder == "A" && l.Shape == "after.pb");
    }

    [Fact]
    public void The_moment_down_the_order_goes_first_to_a_driver_nobody_named()
    {
        var before = Race(Now.AddDays(-7), ("A", 9_000L), ("B", 9_000L), ("C", 9_000L), ("D", 10_000L), ("E", 10_000L));
        var race = Race(Now, ("A", 9_500L), ("B", 9_500L), ("C", 9_500L), ("D", 9_900L), ("E", 9_900L));

        var card = BoothStories.AfterTheFlag(race, new[] { before, race }, Name, _ => 0, t => t != "E", NightOf);

        Assert.Equal("E", card[0].Transponder);
    }

    // ---- The booth's memory of the race -------------------------------------

    private static readonly (string, string)[] Field = { ("Tom", "Tom"), ("Mia", "Mia") };

    [Fact]
    public void A_name_counts_as_said_only_as_a_whole_word()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);

        booth.Heard("Tomas takes the lead", Field);
        Assert.False(booth.NamedThisRace("Tom"));

        booth.Heard("And tom is through", Field);
        Assert.True(booth.NamedThisRace("Tom"));
    }

    [Fact]
    public void A_new_race_forgets_the_names_said_but_not_what_was_used_tonight()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        booth.Heard("Mia leads", Field);
        booth.UsedTonight.Add("brief.favourite:Mia");

        booth.FollowRace(2);

        Assert.False(booth.NamedThisRace("Mia"));
        Assert.Contains("brief.favourite:Mia", booth.UsedTonight);
    }

    [Fact]
    public void A_car_moving_up_outside_the_top_two_is_a_far_side_nudge()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);

        booth.Candidates(Order("A", "B", "C", "D", "Lily"), Name, Array.Empty<SessionRecord>(), 0.2, Now);
        var after = booth.Candidates(Order("A", "B", "Lily", "C", "D"), Name, Array.Empty<SessionRecord>(), 0.2, Now.AddSeconds(1));

        var nudge = Assert.Single(after, n => n.Kind == NudgeKind.FarSide);
        Assert.Equal("LILY - up to 3rd", nudge.Card);
    }

    [Fact]
    public void A_change_for_the_lead_is_not_a_far_side_nudge()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);

        booth.Candidates(Order("A", "B", "C"), Name, Array.Empty<SessionRecord>(), 0.2, Now);
        var after = booth.Candidates(Order("B", "A", "C"), Name, Array.Empty<SessionRecord>(), 0.2, Now.AddSeconds(1));

        Assert.DoesNotContain(after, n => n.Kind == NudgeKind.FarSide);
    }

    [Fact]
    public void Drivers_nobody_named_are_nudged_only_from_halfway()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        booth.Heard("A leads", new[] { ("A", "A"), ("Tom", "Tom") });

        var early = booth.Candidates(Order("A", "Tom"), Name, Array.Empty<SessionRecord>(), 0.4, Now);
        var half = booth.Candidates(Order("A", "Tom"), Name, Array.Empty<SessionRecord>(), 0.5, Now);

        Assert.DoesNotContain(early, n => n.Kind == NudgeKind.NeverNamed);
        var nudge = Assert.Single(half, n => n.Kind == NudgeKind.NeverNamed);
        Assert.Equal("TOM - not named yet. Now 2nd", nudge.Card);
    }

    [Fact]
    public void Ahead_of_someone_never_beaten_before_is_a_history_nudge()
    {
        var history = new[]
        {
            Race(Now.AddDays(-1), "Jake", "Mia"),
            Race(Now.AddDays(-2), "Jake", "Mia"),
            Race(Now.AddDays(-3), "Jake", "Mia"),
        };
        var booth = new BoothLive();
        booth.FollowRace(1);

        var candidates = booth.Candidates(Order("Mia", "Jake"), Name, history, 0.3, Now);

        var nudge = Assert.Single(candidates, n => n.Kind == NudgeKind.FirstsAndHistory);
        Assert.Equal("MIA - ahead of Jake, a first", nudge.Card);
    }

    [Fact]
    public void A_close_fight_for_the_lead_is_offered_only_under_half_a_second()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);

        var close = booth.Candidates(new[] { new BoothCar("A", 1, null), new BoothCar("B", 2, 400) }, Name, Array.Empty<SessionRecord>(), 0.3, Now);
        var apart = booth.Candidates(new[] { new BoothCar("A", 1, null), new BoothCar("B", 2, 900) }, Name, Array.Empty<SessionRecord>(), 0.3, Now);

        Assert.Contains(close, n => n.Kind == NudgeKind.LiveState);
        Assert.DoesNotContain(apart, n => n.Kind == NudgeKind.LiveState);
    }

    [Fact]
    public void Not_now_rests_the_kind_for_the_race_and_lowers_its_weight()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        var nudge = new Nudge(NudgeKind.FarSide, "up:1:Lily:3", "Lily", "up to 3rd", "Lily is up to 3rd.", Now, TimeSpan.FromSeconds(15));

        booth.NotNow(nudge);

        Assert.Equal(0.8, booth.Weights[NudgeKind.FarSide], 3);
        var again = nudge with { Key = "up:1:Lily:2" };
        Assert.Null(booth.Pick(new[] { again }, booth.Context(Now, HumanRole.Nudges, juniorHeat: false)));

        booth.FollowRace(2);
        Assert.Empty(booth.Rested);
        Assert.Equal(0.8, booth.Weights[NudgeKind.FarSide], 3);
    }

    [Fact]
    public void Without_a_mic_the_winner_counts_as_named_five_seconds_after_the_finish()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);

        var at = booth.Moment(RaceState.Finished, FlagState.Checkered, 10, null, 0, Now);
        var later = booth.Moment(RaceState.Finished, FlagState.Checkered, 10, null, 0, Now.AddSeconds(5));

        Assert.Equal(BoothPhase.Finish, BoothRoles.PhaseOf(at));
        Assert.Equal(BoothPhase.AfterFlag, BoothRoles.PhaseOf(later));
    }

    private static IReadOnlyList<BoothCar> Order(params string[] transponders) =>
        transponders.Select((t, i) => new BoothCar(t, i + 1, null)).ToList();

    // ---- The card -----------------------------------------------------------

    [Theory]
    [InlineData(HumanRole.Silent)]
    [InlineData(HumanRole.EarGapsOnly)]
    public void While_the_race_is_the_humans_the_card_says_so_and_offers_nothing(HumanRole human)
    {
        var nudge = new Nudge(NudgeKind.NeverNamed, "k", "Tom", "not named yet", "Tom, holding 5th.", Now, TimeSpan.FromSeconds(20));

        var view = BoothCard.For(human, nudge, string.Empty, Array.Empty<BoothLine>());

        Assert.Equal("The race is yours.", view.Big);
        Assert.Null(view.SayIt);
        Assert.False(view.CanNotNow);
    }

    [Fact]
    public void Mid_race_the_card_is_the_nudge_with_its_long_version_to_say()
    {
        var nudge = new Nudge(NudgeKind.NeverNamed, "k", "Tom", "not named yet. Now 5th", "Tom, holding 5th.", Now, TimeSpan.FromSeconds(20));

        var view = BoothCard.For(HumanRole.Nudges, nudge, string.Empty, Array.Empty<BoothLine>());

        Assert.Equal("TOM - not named yet. Now 5th", view.Big);
        Assert.Equal("Tom, holding 5th.", view.SayIt);
        Assert.True(view.CanNotNow);
    }

    [Fact]
    public void The_brief_shows_its_first_line_big_and_the_rest_under_it()
    {
        var lines = new[]
        {
            new BoothLine("Jake", "Jake", "won 3 of the last 4", "Jake has won three of their last four races.", "brief.favourite"),
            new BoothLine("Mia", "Mia", "never beaten Jake", "Mia has never finished ahead of Jake.", "brief.never-beaten"),
        };

        var view = BoothCard.For(HumanRole.NextBrief, null, "Heat 4", lines);

        Assert.Equal("Before Heat 4", view.Heading);
        Assert.Equal("JAKE - won 3 of the last 4", view.Big);
        Assert.Contains("MIA - never beaten Jake", view.Small);
        Assert.Equal("Jake has won three of their last four races.", view.SayIt);
    }

    [Fact]
    public void A_line_naming_a_driver_nobody_checked_by_ear_is_not_offered_to_say()
    {
        var view = new BoothCardView("Co-announcer", "MIA - ahead of Jake, a first", "Mia is ahead of Jake.", "Mia is ahead of Jake.", true);
        var drivers = new[] { ("m1", "Mia"), ("j1", "Jake"), ("t1", "Tom") };

        var notChecked = BoothCard.NamesNotChecked(view.SayIt!, drivers, t => t == "m1");
        var shown = BoothCard.WithNamesToCheck(view, notChecked);

        Assert.Equal(new[] { "Jake" }, notChecked);
        Assert.Null(shown.SayIt);
        Assert.True(shown.CanNotNow);
        Assert.Contains("Check Jake's name first (Check Names)", shown.Small);
    }

    [Fact]
    public void A_line_whose_names_are_all_checked_is_left_as_it_is()
    {
        var view = new BoothCardView("Co-announcer", "MIA - up to 3rd", "Mia is up to 3rd.", "Mia is up to 3rd.", true);

        var notChecked = BoothCard.NamesNotChecked(view.SayIt!, new[] { ("m1", "Mia") }, _ => true);

        Assert.Same(view, BoothCard.WithNamesToCheck(view, notChecked));
    }

    // ---- Not Now's weights, kept -------------------------------------------

    [Fact]
    public void Kept_weights_come_back_by_kind_name_and_bad_ones_are_dropped()
    {
        var saved = BoothWeights.Write(new Dictionary<NudgeKind, double> { [NudgeKind.FarSide] = 0.64 });
        saved["NoSuchKind"] = 0.5;
        saved[nameof(NudgeKind.LiveState)] = 0.01;
        saved[nameof(NudgeKind.Stakes)] = double.NaN;

        var read = BoothWeights.Read(saved).ToDictionary(w => w.Kind, w => w.Weight);

        Assert.Equal(0.64, read[NudgeKind.FarSide], 3);
        Assert.Equal(NudgeRules.LeastWeight, read[NudgeKind.LiveState], 3);
        Assert.False(read.ContainsKey(NudgeKind.Stakes));
        Assert.Equal(2, read.Count);
    }

    // ---- On the Announcer window --------------------------------------------

    [Fact]
    public void The_announcer_window_shows_no_card_until_it_is_told_what_runs_next()
    {
        var shown = StaThread.Run(() =>
        {
            using var announcer = Announcer(history: new List<SessionRecord>(), nextRaces: null);
            announcer.RefreshBooth();
            return announcer.BoothCardShown;
        }, TimeSpan.FromMinutes(2), () => "the Announcer window's co-announcer card, off");

        Assert.Null(shown);
    }

    [Fact]
    public void Between_races_the_announcer_window_shows_the_next_races_brief()
    {
        var history = new List<SessionRecord>
        {
            Race(DateTime.UtcNow.AddDays(-1), "Jake", "Mia"),
            Race(DateTime.UtcNow.AddDays(-2), "Jake", "Mia"),
            Race(DateTime.UtcNow.AddDays(-3), "Jake", "Mia"),
        };

        var view = StaThread.Run(() =>
        {
            using var announcer = Announcer(history, () => new[] { new UpcomingRace("Heat 4", new[] { "Jake", "Mia" }, OnTrack: false) });
            announcer.RefreshBooth();
            return announcer.BoothCardShown;
        }, TimeSpan.FromMinutes(2), () => "the Announcer window's co-announcer brief");

        Assert.NotNull(view);
        Assert.Equal("Before Heat 4", view!.Heading);
        Assert.Equal("JAKE - won 3 of the last 3", view.Big);
    }

    [Fact]
    public void Not_now_on_the_brief_puts_that_line_away_for_the_night()
    {
        var history = new List<SessionRecord>
        {
            Race(DateTime.UtcNow.AddDays(-1), "Jake", "Mia"),
            Race(DateTime.UtcNow.AddDays(-2), "Jake", "Mia"),
            Race(DateTime.UtcNow.AddDays(-3), "Jake", "Mia"),
        };

        var (big, used) = StaThread.Run(() =>
        {
            using var announcer = Announcer(history, () => new[] { new UpcomingRace("Heat 4", new[] { "Jake", "Mia" }, OnTrack: false) });
            announcer.RefreshBooth();
            announcer.PutBoothCardAway();
            return (announcer.BoothCardShown!.Big, announcer.Booth.UsedTonight.ToList());
        }, TimeSpan.FromMinutes(2), () => "Not Now on the co-announcer brief");

        Assert.Equal("MIA - never beaten Jake", big);
        Assert.Contains("brief.favourite:Jake", used);
    }

    [Fact]
    public void The_brief_stays_on_the_card_and_never_goes_to_the_ear()
    {
        // WHY (2 Dec 2026, co-announcer plan phase 2 step 4): only nudges go to
        // the earpiece; the brief is read off the card between races.
        var history = new List<SessionRecord>
        {
            Race(DateTime.UtcNow.AddDays(-1), "Jake", "Mia"),
            Race(DateTime.UtcNow.AddDays(-2), "Jake", "Mia"),
            Race(DateTime.UtcNow.AddDays(-3), "Jake", "Mia"),
        };
        var said = new List<string>();
        var earpiece = new SoundDevice("{ear}", "Headphones (USB Earpiece)");
        var ear = new BoothEar(
            t => Task.FromResult(new byte[] { 1 }),
            (_, _) => { lock (said) { said.Add("played"); } return Task.CompletedTask; },
            () => new[] { earpiece },
            () => "{speakers}",
            () => DateTime.UtcNow)
        { EarId = earpiece.Id };

        var (big, waiting) = StaThread.Run(() =>
        {
            using var announcer = Announcer(history, () => new[] { new UpcomingRace("Heat 4", new[] { "Jake", "Mia" }, OnTrack: false) }, ear);
            announcer.RefreshBooth();
            return (announcer.BoothCardShown!.Big, ear.Waiting);
        }, TimeSpan.FromMinutes(2), () => "the brief with an earpiece picked");

        Assert.Equal("JAKE - won 3 of the last 3", big);
        Assert.Null(waiting);
        Assert.Empty(said);
    }

    private static AnnouncerControl Announcer(List<SessionRecord> history, Func<IReadOnlyList<UpcomingRace>>? nextRaces, BoothEar? ear = null)
    {
        var profiles = ProfileStore.Load();

        return new AnnouncerControl(
            new RaceTiming(new RaceControlSession()),
            profiles,
            SessionHistoryStore.FromSessions(history),
            DayScheduleStore.Load(),
            new AnnouncementService(profiles, VoiceSettingsStore.Load(), SoundEffectsStore.Load()),
            commentary: null,
            settings: new AppSettings(),
            undo: new UndoService())
        {
            NextRaces = nextRaces,
            SayToRoom = _ => true,
            Earpiece = ear,
        };
    }
}
