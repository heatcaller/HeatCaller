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
    public void Only_a_hold_the_director_can_end_is_offered_on_the_strip()
    {
        Assert.True(ResultsFinal.CanMakeFinal(ResultsFinal.Hold.Window));
        Assert.True(ResultsFinal.CanMakeFinal(ResultsFinal.Hold.Query));
        Assert.True(ResultsFinal.CanMakeFinal(ResultsFinal.Hold.Director));
        Assert.False(ResultsFinal.CanMakeFinal(ResultsFinal.Hold.RoundRunning));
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
    public void The_strip_shows_each_held_round_once_oldest_first_and_never_a_round_still_running()
    {
        var older = new ResultsFinal.Held("Stock", Window(T0), ResultsFinal.Hold.Query, 1);
        var newer = new ResultsFinal.Held("Mod", Window(T0.AddMinutes(9)), ResultsFinal.Hold.Window, 0);
        var running = new ResultsFinal.Held("Buggy", Window(T0.AddMinutes(-9)), ResultsFinal.Hold.RoundRunning, 0);

        var order = ResultsFinal.StripOrder(new[] { newer, older, running, older });

        Assert.Equal(new[] { "Stock", "Mod" }, order.Select(h => h.ClassName));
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
}
