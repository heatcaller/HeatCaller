using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// 29 Nov 2026, Asher: "results notification should only go out once the race
/// director has closed the provisional period ... not only when it closes but
/// after the director signs off on any changes ... make the default
/// timer+open queries but have the option to do it 100% director approval".
/// The rule is ResultsFinal.HoldFor; MainForm marks held races "held" for the
/// relay, which alerts when the mark goes.
/// </summary>
public sealed class ResultsFinalTests
{
    private static readonly DateTime T0 = new(2026, 11, 29, 20, 0, 0, DateTimeKind.Utc);

    private static ProtestWindow.RoundWindow Window(DateTime closes, RoundKind kind = RoundKind.Qualifier, string what = "Q2") =>
        new(what, closes, kind, false, kind == RoundKind.Main ? "#a" : "Q2");

    private static ResultsFinal.Hold Hold(bool counts = true, int minutes = 5, bool directorOnly = false, ProtestWindow.RoundWindow? window = null,
        bool madeFinal = false, bool query = false, DateTime? now = null, bool noWindow = false) =>
        ResultsFinal.HoldFor(counts, minutes, directorOnly, noWindow ? null : window ?? Window(T0.AddMinutes(5)), madeFinal, query, now ?? T0);

    // ------------------------------------------------------------ the default: timer and open queries

    [Fact]
    public void Results_are_held_while_the_protest_window_is_open()
    {
        Assert.Equal(ResultsFinal.Hold.Window, Hold(now: T0.AddMinutes(4)));
    }

    [Fact]
    public void Results_go_final_once_the_window_has_run_out_with_no_query_waiting()
    {
        Assert.Equal(ResultsFinal.Hold.None, Hold(now: T0.AddMinutes(5)));
    }

    [Fact]
    public void A_query_still_waiting_holds_results_after_the_window_has_run_out()
    {
        Assert.Equal(ResultsFinal.Hold.Query, Hold(query: true, now: T0.AddMinutes(30)));
    }

    [Fact]
    public void A_round_whose_other_heats_are_still_to_run_is_held()
    {
        // Q2 Heat 1 is in but Heat 2 isn't: Heat 1's drivers must not be told yet.
        Assert.Equal(ResultsFinal.Hold.RoundRunning, Hold(noWindow: true));
    }

    [Fact]
    public void Make_Results_Final_ends_every_hold_at_once()
    {
        Assert.Equal(ResultsFinal.Hold.None, Hold(madeFinal: true, query: true, now: T0));
        Assert.Equal(ResultsFinal.Hold.None, Hold(madeFinal: true, directorOnly: true));
    }

    [Fact]
    public void With_no_protest_window_results_are_final_at_once_as_before()
    {
        Assert.Equal(ResultsFinal.Hold.None, Hold(minutes: 0, query: true, noWindow: true));
    }

    [Fact]
    public void Practice_demos_and_races_with_no_round_are_never_held()
    {
        Assert.Equal(ResultsFinal.Hold.None, Hold(counts: false, directorOnly: true, query: true, noWindow: true));
    }

    // ------------------------------------------------------------ the option: director approval only

    [Fact]
    public void Director_only_holds_results_after_the_window_until_the_director_makes_them_final()
    {
        Assert.Equal(ResultsFinal.Hold.Window, Hold(directorOnly: true, now: T0));
        Assert.Equal(ResultsFinal.Hold.Director, Hold(directorOnly: true, now: T0.AddHours(2)));
        Assert.Equal(ResultsFinal.Hold.None, Hold(directorOnly: true, madeFinal: true, now: T0.AddHours(2)));
    }

    [Fact]
    public void Director_only_holds_results_even_with_no_protest_window()
    {
        Assert.Equal(ResultsFinal.Hold.Director, Hold(minutes: 0, directorOnly: true));
    }

    [Fact]
    public void Every_hold_can_be_ended_by_the_director_but_only_real_provisional_results_show_on_the_screens()
    {
        Assert.True(ResultsFinal.CanMakeFinal(ResultsFinal.Hold.Window));
        Assert.True(ResultsFinal.CanMakeFinal(ResultsFinal.Hold.Query));
        Assert.True(ResultsFinal.CanMakeFinal(ResultsFinal.Hold.Director));

        // A round whose last heats are never run (rain, a skip) must not be held for good.
        Assert.True(ResultsFinal.CanMakeFinal(ResultsFinal.Hold.RoundRunning));
        Assert.False(ResultsFinal.ShowsProvisional(ResultsFinal.Hold.RoundRunning));
        Assert.False(ResultsFinal.CanMakeFinal(ResultsFinal.Hold.None));
    }

    // ------------------------------------------------------------ the strip

    [Fact]
    public void The_strip_says_what_is_held_and_why_in_plain_words()
    {
        var query = new ResultsFinal.Held("Stock", Window(T0), ResultsFinal.Hold.Query, 2);
        var director = new ResultsFinal.Held("Mod", Window(T0, RoundKind.Main, "A-Main"), ResultsFinal.Hold.Director, 0);

        Assert.Equal("Stock Q2 results have 2 queries waiting in the Inbox. Drivers' result alerts are held until they're final.",
            ResultsFinal.StripWords(query, 0));
        Assert.Equal("Mod A-Main results are waiting for you to make them final. Drivers' result alerts are held until they're final. (1 more after this)",
            ResultsFinal.StripWords(director, 1));
        Assert.StartsWith("Stock Q2 results are provisional until ", ResultsFinal.StripWords(query with { Hold = ResultsFinal.Hold.Window }, 0));
    }

    [Fact]
    public void The_strip_shows_each_held_round_once_oldest_first_and_a_round_still_running_only_once_it_has_stalled()
    {
        var older = new ResultsFinal.Held("Stock", Window(T0), ResultsFinal.Hold.Query, 1);
        var newer = new ResultsFinal.Held("Mod", Window(T0.AddMinutes(9)), ResultsFinal.Hold.Window, 0);
        var running = new ResultsFinal.Held("Buggy", Window(T0.AddMinutes(-9)), ResultsFinal.Hold.RoundRunning, 0);

        // Nine minutes since its last heat: just the night going on.
        var order = ResultsFinal.StripOrder(new[] { newer, older, running, older }, T0);
        Assert.Equal(new[] { "Stock", "Mod" }, order.Select(h => h.ClassName));

        // Twenty minutes and more: offered, with words that say why.
        var stalled = ResultsFinal.StripOrder(new[] { newer, running }, T0.AddMinutes(11));
        Assert.Equal(new[] { "Buggy", "Mod" }, stalled.Select(h => h.ClassName));
        Assert.StartsWith("Buggy Q2 results are waiting for the rest of the round to run.", ResultsFinal.StripWords(stalled[0], 1));
    }

    [Fact]
    public void A_qualifying_round_s_window_covers_all_its_heats_and_a_main_only_itself()
    {
        var rounds = new List<RoundDefinition>
        {
            new() { Id = "q1h1", ClassName = "Stock", RoundLabel = "Q1 Heat 1", Kind = RoundKind.Qualifier },
            new() { Id = "q1h2", ClassName = "Stock", RoundLabel = "Q1 Heat 2", Kind = RoundKind.Qualifier },
            new() { Id = "q2h1", ClassName = "Stock", RoundLabel = "Q2 Heat 1", Kind = RoundKind.Qualifier },
            new() { Id = "a", ClassName = "Stock", RoundLabel = "A-Main", Kind = RoundKind.Main },
        };

        Assert.Equal(new[] { "q1h1", "q1h2" }, ResultsFinal.RoundsOfWindow(rounds[1], rounds).Select(r => r.Id));
        Assert.Equal(new[] { "a" }, ResultsFinal.RoundsOfWindow(rounds[3], rounds).Select(r => r.Id));
    }

    // ------------------------------------------------------------ kept, and sent

    [Fact]
    public void A_round_made_final_stays_final_on_the_race_day_through_a_save()
    {
        var day = new RaceEvent();
        day.FinalResults[ResultsFinal.Key("Stock", "Q2")] = T0;

        var back = JsonSerializer.Deserialize<RaceEvent>(JsonSerializer.Serialize(day))!;

        Assert.Equal(T0, back.FinalResults["Stock|Q2"]);
    }

    [Fact]
    public void The_director_only_option_is_off_by_default()
    {
        Assert.False(new AppSettings().ResultsFinalByDirectorOnly);
    }

    [Fact]
    public void A_night_race_with_nothing_to_wait_for_is_sent_byte_for_byte_as_before()
    {
        var json = JsonSerializer.Serialize(new NightRace { Sid = "s" });

        Assert.DoesNotContain("\"held\"", json);
        Assert.DoesNotContain("\"finalAt\"", json);
        Assert.Contains("\"held\":true", JsonSerializer.Serialize(new NightRace { Sid = "s", Held = true }));
    }

    // ------------------------------------------------------------ one race, as MainForm asks

    private static SessionRecord Ran(string id, string roundId, DateTime ended) =>
        new() { Id = id, RoundId = roundId, SessionType = RaceSessionType.Race, StartedAtUtc = ended.AddMinutes(-5), EndedAtUtc = ended };

    private static RoundDefinition Q(string id, string label, string? session = null) =>
        new() { Id = id, ClassName = "Stock", RoundLabel = label, Kind = RoundKind.Qualifier, LinkedSessionId = session };

    private static readonly Dictionary<string, DateTime> NoFinals = new();

    private static ResultsFinal.Decision Decide(SessionRecord race, IReadOnlyList<RoundDefinition> rounds, Dictionary<string, SessionRecord> sessions,
        DateTime now, int minutes = 5, bool directorOnly = false, IReadOnlyDictionary<string, DateTime>? finals = null, int queries = 0, bool tonight = true) =>
        ResultsFinal.Decide(race, rounds.First(r => r.Id == race.RoundId), tonight, "Stock", rounds, sessions.GetValueOrDefault, minutes, directorOnly,
            finals ?? NoFinals, queries, now);

    [Fact]
    public void A_filed_heat_is_held_until_its_round_is_in_and_its_window_runs_out()
    {
        var h1 = Ran("s1", "q1h1", T0.AddMinutes(-10));
        var h2 = Ran("s2", "q1h2", T0);
        var sessions = new Dictionary<string, SessionRecord> { ["s1"] = h1 };
        var rounds = new List<RoundDefinition> { Q("q1h1", "Q1 Heat 1", "s1"), Q("q1h2", "Q1 Heat 2") };

        // Heat 2 still to run: Heat 1's drivers wait.
        var running = Decide(h1, rounds, sessions, T0.AddMinutes(-9));
        Assert.Equal(ResultsFinal.Hold.RoundRunning, running.Hold);

        // With a stand-in window named for the round, under the round's key, so it can be made final.
        Assert.Equal("Q1", running.Window!.What);
        Assert.Equal(ResultsFinal.Key("Stock", ResultsFinal.WindowKeyOf(rounds[0], rounds)), running.Key);

        // Heat 2 just filed: the window is open for both heats.
        sessions["s2"] = h2;
        rounds[1].LinkedSessionId = "s2";
        var open = Decide(h1, rounds, sessions, T0.AddMinutes(1));
        Assert.Equal(ResultsFinal.Hold.Window, open.Hold);
        Assert.Equal(ResultsFinal.Key("Stock", open.Window!.Key), open.Key);
        Assert.Equal(ResultsFinal.Hold.Window, Decide(h2, rounds, sessions, T0.AddMinutes(1)).Hold);

        // A query waiting about Heat 2 holds the whole round after the window.
        Assert.Equal(ResultsFinal.Hold.Query, Decide(h1, rounds, sessions, T0.AddMinutes(6), queries: 1).Hold);

        // Answered: final, and to be kept final.
        var final = Decide(h1, rounds, sessions, T0.AddMinutes(6));
        Assert.Equal(ResultsFinal.Hold.None, final.Hold);
        Assert.True(final.JustWentFinal);
        Assert.Equal(T0.AddMinutes(6), final.FinalAt);
    }

    [Fact]
    public void Director_only_holds_until_the_round_is_made_final_and_it_stays_final()
    {
        var h1 = Ran("s1", "q1h1", T0);
        var sessions = new Dictionary<string, SessionRecord> { ["s1"] = h1 };
        var rounds = new List<RoundDefinition> { Q("q1h1", "Q1 Heat 1", "s1") };

        Assert.Equal(ResultsFinal.Hold.Director, Decide(h1, rounds, sessions, T0.AddHours(1), directorOnly: true).Hold);

        var finals = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase) { [ResultsFinal.Key("Stock", ResultsFinal.WindowKeyOf(rounds[0], rounds))] = T0.AddHours(1) };
        var made = Decide(h1, rounds, sessions, T0.AddHours(2), directorOnly: true, finals: finals, queries: 3);

        Assert.Equal(ResultsFinal.Hold.None, made.Hold);
        Assert.False(made.JustWentFinal);
        Assert.Equal(T0.AddHours(1), made.FinalAt);

        // A heat run again after that is news from when it ended, not the old final time.
        var rerun = Ran("s9", "q1h1", T0.AddHours(3));
        Assert.Equal(T0.AddHours(3), Decide(rerun, rounds, sessions, T0.AddHours(3), directorOnly: true, finals: finals).FinalAt);
    }

    [Fact]
    public void A_final_round_stays_final_when_a_heat_is_added_or_put_back_and_has_still_to_run()
    {
        // Q1 was final; then a heat was added to it (or deleted and put back) and
        // hasn't run. Without the round's own key that read "round still running"
        // and held - then alerted - its drivers a second time.
        var h1 = Ran("s1", "q1h1", T0);
        var sessions = new Dictionary<string, SessionRecord> { ["s1"] = h1 };
        var rounds = new List<RoundDefinition> { Q("q1h1", "Q1 Heat 1", "s1"), Q("q1h2", "Q1 Heat 2") };
        var finals = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase) { [ResultsFinal.Key("Stock", ResultsFinal.WindowKeyOf(rounds[0], rounds))] = T0 };

        Assert.Equal(ResultsFinal.Hold.None, Decide(h1, rounds, sessions, T0.AddMinutes(20), finals: finals).Hold);
    }

    [Fact]
    public void Demos_practice_and_another_night_s_races_are_never_held()
    {
        var h1 = Ran("s1", "q1h1", T0);
        var sessions = new Dictionary<string, SessionRecord> { ["s1"] = h1 };
        var rounds = new List<RoundDefinition> { Q("q1h1", "Q1 Heat 1", "s1") };

        Assert.Equal(ResultsFinal.Hold.None, Decide(h1, rounds, sessions, T0, directorOnly: true, tonight: false).Hold);

        var practice = new List<RoundDefinition> { new() { Id = "q1h1", ClassName = "Stock", Kind = RoundKind.Practice, LinkedSessionId = "s1" } };
        Assert.Equal(ResultsFinal.Hold.None, Decide(h1, practice, sessions, T0, directorOnly: true).Hold);

        Assert.Equal(ResultsFinal.Hold.None, Decide(h1, rounds, sessions, T0, minutes: 0).Hold);
    }

    [Fact]
    public void Renaming_a_class_keeps_its_final_rounds_final()
    {
        using var data = new TempAppData();
        var events = RaceEventStore.Load();
        var tonight = new RaceEvent { Name = "Tuesday", ClassNames = new List<string> { "Stock", "Mod" } };
        tonight.FinalResults[ResultsFinal.Key("Stock", "Q1")] = T0;
        tonight.FinalResults[ResultsFinal.Key("Mod", "#a")] = T0;
        events.Upsert(tonight);

        events.RenameClass("stock", "Stock 17.5");

        var saved = RaceEventStore.Load().Get(tonight.Id)!;
        Assert.True(saved.FinalResults.ContainsKey("Stock 17.5|Q1"));
        Assert.True(saved.FinalResults.ContainsKey("Mod|#a"));
        Assert.False(saved.FinalResults.ContainsKey("Stock|Q1"));
    }

    // ------------------------------------------------------------ wiring

    [Fact]
    public void Nights_and_result_documents_carry_the_hold_and_Next_Steps_has_the_strip()
    {
        var relay = Source("MainForm.Relay.cs");
        Assert.Contains("WithResultHolds(who, WithQueryWindows(who, DriverNightExtras.Races(", relay);
        Assert.Contains("var hold = ResultDocumentHold(session);", relay);
        Assert.Contains("Held = hold.Held,", relay);

        var pages = Source("MainForm.Pages.cs");
        Assert.Contains("today.HeldResults = HeldResultsNow;", pages);
        Assert.Contains("today.MakeResultsFinalRequested += MakeResultsFinal;", pages);

        // The tick sends a held race again once final - which is what alerts.
        var glue = Source("MainForm.ResultsFinal.cs");
        Assert.Contains("PublishSessionToRelay(session);", glue);
        Assert.Contains("PublishNightsFor(drivers);", glue);
        Assert.Contains("ResultsFinal.Decide(", glue);

        Assert.Contains("_chkDirectorFinal.Text = \"Only the race director makes results final\";", Source("RelaySettingsControl.cs"));
    }

    // ------------------------------------------------------------ the words on the phones, the Big Screen and from the announcer

    [Fact]
    public void The_phones_and_the_Big_Screen_say_the_round_s_own_state()
    {
        Assert.StartsWith("Provisional until ", ResultsFinal.PhoneWords(ResultsFinal.Hold.Window, T0));
        Assert.Equal("Provisional - a query is being checked", ResultsFinal.PhoneWords(ResultsFinal.Hold.Query, T0));
        Assert.Equal("Provisional until the race director makes it final", ResultsFinal.PhoneWords(ResultsFinal.Hold.Director, T0));
        Assert.Null(ResultsFinal.PhoneWords(ResultsFinal.Hold.None, T0));
        Assert.Null(ResultsFinal.PhoneWords(ResultsFinal.Hold.RoundRunning, T0));

        Assert.StartsWith("PROVISIONAL UNTIL ", ResultsFinal.BoardWords(ResultsFinal.Hold.Window, T0));
        Assert.Equal("PROVISIONAL - QUERY BEING CHECKED", ResultsFinal.BoardWords(ResultsFinal.Hold.Query, T0));
        Assert.Equal("PROVISIONAL - AWAITING RACE DIRECTOR", ResultsFinal.BoardWords(ResultsFinal.Hold.Director, T0));
        Assert.Null(ResultsFinal.BoardWords(ResultsFinal.Hold.None, T0));

        // Only a hold past the time keeps the phone's line up after it.
        Assert.False(ResultsFinal.HeldPastTheTime(ResultsFinal.Hold.Window));
        Assert.True(ResultsFinal.HeldPastTheTime(ResultsFinal.Hold.Query));
        Assert.True(ResultsFinal.HeldPastTheTime(ResultsFinal.Hold.Director));
    }

    [Fact]
    public void The_screens_speak_for_a_round_in_its_window_first_then_a_query_then_the_director()
    {
        var early = Window(T0);
        var late = Window(T0.AddMinutes(9));

        Assert.Equal((ResultsFinal.Hold.Window, late), ResultsFinal.MostProvisional(new (ResultsFinal.Hold, ProtestWindow.RoundWindow?)[]
        {
            (ResultsFinal.Hold.Director, early), (ResultsFinal.Hold.Window, early), (ResultsFinal.Hold.Window, late), (ResultsFinal.Hold.Query, late),
        }));
        Assert.Equal(ResultsFinal.Hold.Query, ResultsFinal.MostProvisional(new (ResultsFinal.Hold, ProtestWindow.RoundWindow?)[]
        {
            (ResultsFinal.Hold.Director, early), (ResultsFinal.Hold.Query, early),
        })!.Value.Hold);

        // Final, or a round still running: nothing to say.
        Assert.Null(ResultsFinal.MostProvisional(new (ResultsFinal.Hold, ProtestWindow.RoundWindow?)[]
        {
            (ResultsFinal.Hold.None, early), (ResultsFinal.Hold.RoundRunning, null),
        }));
    }

    [Fact]
    public void The_announcer_says_when_a_round_s_results_are_final()
    {
        Assert.Equal("Q2 results for Stock are now final.", ResultsFinal.FinalAnnouncement("Stock", Window(T0)));
        Assert.Equal("The A-Main results for Mod are now final.", ResultsFinal.FinalAnnouncement("Mod", Window(T0, RoundKind.Main, "A-Main")));
        Assert.Equal("Qualifying results for Stock are now final.", ResultsFinal.FinalAnnouncement("Stock", Window(T0, what: "qualifying")));
    }

    [Fact]
    public void With_director_only_the_announcer_does_not_promise_a_number_of_minutes()
    {
        var q1 = new ProtestWindow.RoundWindow("Q1", T0, RoundKind.Qualifier, false, "QQ1");

        Assert.Equal("That's Q1 done for Stock. Results are provisional for five minutes - any queries to the race desk, please.",
            ProtestWindow.Announcement("Stock", 5, q1));
        Assert.Equal("That's Q1 done for Stock. Results are provisional until the race director makes them final - any queries to the race desk, please.",
            ProtestWindow.Announcement("Stock", 5, q1, directorOnly: true));
        Assert.Equal("That's qualifying done for Stock. Results are provisional until the race director makes them final - any queries to the race desk, please.",
            ProtestWindow.Announcement("Stock", 5, directorOnly: true));
    }

    [Fact]
    public void The_screens_and_the_final_call_are_wired_to_the_round_s_state()
    {
        var protest = Source("MainForm.ProtestWindow.cs");
        Assert.Contains("ResultsFinal.PhoneWords(held.Hold, held.Window.ClosesAtUtc)", protest);
        Assert.Contains("ResultsFinal.BoardWords(held.Hold, held.Window.ClosesAtUtc)", protest);
        Assert.Contains("ProtestWindow.Announcement(className, minutes, window, _settings.ResultsFinalByDirectorOnly)", protest);
        Assert.Contains("if (ResultsHoldFor(session, who).FinalAt is { } final && final < closes)", protest);

        var glue = Source("MainForm.ResultsFinal.cs");
        Assert.Contains("seen ? ResultsFinal.FinalAnnouncement(className, window) : null", glue);
        Assert.Contains("_announcer?.SpeakReminder(announcement, showOnScreens: true, onAir: \"Notice\");", glue);

        Assert.Contains("provisionalHeld,", Source("MainForm.Relay.cs"));
    }

    // ------------------------------------------------------------ look-back: the last three gaps

    [Fact]
    public void A_round_held_before_the_window_was_turned_to_0_stays_final_when_it_is_turned_back_on()
    {
        var h1 = Ran("s1", "q1h1", T0);
        var sessions = new Dictionary<string, SessionRecord> { ["s1"] = h1 };
        var rounds = new List<RoundDefinition> { Q("q1h1", "Q1 Heat 1", "s1") };

        // Window turned to 0: final at once, under the round's key, so it can be kept.
        var off = Decide(h1, rounds, sessions, T0.AddMinutes(1), minutes: 0);
        Assert.Equal(ResultsFinal.Hold.None, off.Hold);
        Assert.True(off.JustWentFinal);
        Assert.Equal(ResultsFinal.Key("Stock", ResultsFinal.WindowKeyOf(rounds[0], rounds)), off.Key);

        // Kept (MainForm does, for a round it saw held), then the window back on: still final.
        var finals = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase) { [off.Key!] = T0.AddMinutes(1) };
        Assert.Equal(ResultsFinal.Hold.None, Decide(h1, rounds, sessions, T0.AddMinutes(2), minutes: 5, finals: finals).Hold);
        Assert.Equal(ResultsFinal.Hold.Window, Decide(h1, rounds, sessions, T0.AddMinutes(2), minutes: 5).Hold);
    }

    [Fact]
    public void An_unnumbered_heat_stays_final_when_a_numbered_round_is_added_beside_it()
    {
        var h1 = Ran("s1", "h1", T0);
        var sessions = new Dictionary<string, SessionRecord> { ["s1"] = h1 };
        var alone = new List<RoundDefinition> { Q("h1", "Heat 1", "s1") };

        var final = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase)
        {
            [ResultsFinal.Key("Stock", ResultsFinal.WindowKeyOf(alone[0], alone))] = T0.AddMinutes(5),
        };

        // A numbered round added later gives the heat a key of its own - it must still read as final.
        var beside = new List<RoundDefinition> { alone[0], Q("q2h1", "Q2 Heat 1") };
        Assert.NotEqual(ResultsFinal.WindowKeyOf(alone[0], alone), ResultsFinal.WindowKeyOf(beside[0], beside));
        Assert.Equal(ResultsFinal.Hold.None, Decide(h1, beside, sessions, T0.AddMinutes(6), finals: final).Hold);
        Assert.Equal(T0.AddMinutes(5), ResultsFinal.FinalOf(final, "Stock", beside[0], beside));
    }

    [Fact]
    public void Director_only_with_no_timer_still_announces_the_round_as_provisional()
    {
        var protest = Source("MainForm.ProtestWindow.cs");
        Assert.Contains("?? (_settings.ResultsFinalByDirectorOnly && _raceProgram.ProtestMinutesTonight <= 0", protest);
        Assert.Contains("ProtestWindow.ForRound(round, _raceProgram.ClassRoundsTonight(className), _sessionHistory.Get, ProtestWindow.MostMinutes, record)", protest);

        // And it says no number of minutes.
        var q1 = new ProtestWindow.RoundWindow("Q1", T0, RoundKind.Qualifier, false, "QQ1");
        Assert.DoesNotContain("minute", ProtestWindow.Announcement("Stock", 0, q1, directorOnly: true));

        // With no window, only a round held before is kept final - the rest go as before, with no final time.
        Assert.Contains("if (timerOff && !seen)", Source("MainForm.ResultsFinal.cs"));
    }

    private static string Source(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return File.ReadAllText(Path.Combine(dir!.FullName, "HeatCaller", "HeatCaller", file));
    }
}
