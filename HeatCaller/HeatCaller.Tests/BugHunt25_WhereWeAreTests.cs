namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25, the commentary's "Where we are" (29 Nov 2026). The check
/// before it plays compared a fixed list of raw facts, whatever the piece had
/// been given, so it was wrong both ways: it threw the piece away for a time
/// it never said (#3) or a change it never mentioned (#28), and it let the
/// piece play after the next race's drivers, the race two out, the get-ready
/// races or the running order had changed (#27). It was also said after Call
/// Up had been pressed during the write, calling the race twice (#8), and on
/// a finals night it counted only the heats built so far (#9).
///
/// Asher's standing rule: a stale call is a trust bug - check when heard, and
/// drop rather than say it late or wrong. The check now looks at exactly the
/// facts the piece used, no more and no less.
/// </summary>
public sealed class BugHunt25_WhereWeAreTests
{
    private static readonly DateTime T0 = new(2026, 11, 29, 19, 0, 0, DateTimeKind.Utc);

    /// <summary>When the piece is checked: twenty seconds after it was asked for, with every time it gave still ahead.</summary>
    private static readonly DateTime Later = T0.AddSeconds(20);

    private static GapFacts Night() => new()
    {
        NextId = "r3",
        Round = "Heat 3",
        ClassName = "Box Stock",
        Drivers = new[] { "Sam", "Bill" },
        Marshals = new[] { ("Jo", "Turn 1") },
        NotCheckedIn = new[] { "Frank" },
        TwoOutRound = "Heat 4",
        TwoOutClassName = "Mod",
        TwoOutId = "r4",
        DueUtc = T0.AddMinutes(3),
        Upcoming = new[]
        {
            new GapRace("r3", "Heat 3", "Box Stock", new[] { "Sam", "Bill" }, T0.AddMinutes(3)),
            new GapRace("r4", "Heat 4", "Mod", new[] { "Jo" }, T0.AddMinutes(9)),
            new GapRace("r5", "Heat 5", "Buggy", new[] { "Pat" }, T0.AddMinutes(15)),
        },
        NeedsTech = new[] { new TechDue("Joe", "Heat 4", 1, Failed: false) },
        Night = new NightWhere(14, 31, "qualifying", 6, "the mains", "A-Main for Box Stock", T0.AddMinutes(40), 6),
        CommentaryWrites = true,
    };

    /// <summary>The facts as the commentary is handed them: stamped with the card and the time.</summary>
    private static GapFacts Handed(GapFacts facts, GapRules rules, DateTime? atUtc = null) =>
        facts with { Asked = new GapAsk(rules, atUtc ?? T0) };

    private static GapRules Only(bool night = false, bool late = false, bool whatsNext = false, bool callUps = false, bool marshals = false,
        bool notCheckedIn = false, bool tech = false) =>
        GapRules.Default with
        {
            WhereWeAreNight = night, WhereWeAreLate = late, WhereWeAreWhatsNext = whatsNext, WhereWeAreCallUps = callUps,
            WhereWeAreMarshals = marshals, WhereWeAreNotCheckedIn = notCheckedIn, WhereWeAreTech = tech,
        };

    private static GapState OpenGap(GapFacts facts, GapRules rules)
    {
        var gap = new GapState();
        gap.Open("race-1", T0);
        gap.NextRace(facts.NextId);
        gap.FloorFree(T0);
        gap.Publish(rules, facts, held: false, onAirHasTheGap: false);
        return gap;
    }

    // ---------------------------------------------------------------- #3: a time it never said

    [Fact]
    public void BugHunt25_3_a_mains_time_already_behind_the_clock_when_it_was_written_does_not_drop_it()
    {
        // A night running behind: the A-Main's run-sheet time went by a minute ago, with a qualifier still to run.
        var facts = Night() with { Night = Night().Night! with { NextPartDueUtc = T0.AddMinutes(-1) } };

        // The piece never said the time...
        Assert.DoesNotContain("starting with A-Main for Box Stock at about", WhereWeAreFacts.Block(facts, GapRules.Default, T0)!.Text, StringComparison.Ordinal);

        // ...so it isn't thrown away as "the time the mains start has passed".
        Assert.Null(WhereWeAreFacts.WhyStale(Handed(facts, GapRules.Default), facts, Later));
    }

    [Fact]
    public void BugHunt25_3_the_next_races_own_time_kept_a_moment_after_it_passed_does_not_drop_it_either()
    {
        // DueStill keeps a passed time for 45 seconds, for the Time's up mark.
        var gone = T0.AddSeconds(-10);
        var facts = Night() with
        {
            DueUtc = gone,
            Upcoming = new[] { Night().Upcoming[0] with { DueUtc = gone }, Night().Upcoming[1], Night().Upcoming[2] },
        };

        Assert.DoesNotContain("is up next at about", WhereWeAreFacts.Block(facts, GapRules.Default, T0)!.Text, StringComparison.Ordinal);
        Assert.Null(WhereWeAreFacts.WhyStale(Handed(facts, GapRules.Default), facts, Later));
    }

    [Fact]
    public void BugHunt25_3_a_time_it_did_say_that_has_since_passed_still_drops_it()
    {
        var facts = Night() with { Night = Night().Night! with { NextPartDueUtc = T0.AddSeconds(10) } };

        Assert.Equal("the time the mains start has passed", WhereWeAreFacts.WhyStale(Handed(facts, GapRules.Default), facts, Later));
    }

    [Fact]
    public void BugHunt25_3_say_it_again_is_not_refused_for_a_time_that_was_never_in_it()
    {
        var facts = Night() with { Night = Night().Night! with { NextPartDueUtc = T0.AddMinutes(-1) } };
        var gap = OpenGap(facts, GapRules.Default);

        gap.SaidWhereWeAre(GapRules.Default, facts, T0.AddSeconds(15));

        Assert.Null(gap.WhyNotSayWhereWeAreAgain(facts, T0.AddSeconds(40)));
    }

    [Fact]
    public void BugHunt25_3_say_it_again_is_judged_by_the_time_it_was_written_not_the_time_it_finished_playing()
    {
        // Written at T0 with "the mains at about ..." 20 seconds ahead; it finished playing after that time had gone.
        var facts = Night() with { Night = Night().Night! with { NextPartDueUtc = T0.AddSeconds(20) } };
        var gap = OpenGap(facts, GapRules.Default);
        var handed = gap.ForWhereWeAre(T0).Facts;

        gap.SaidByTheDirector(GapLine.WhereWeAre, T0.AddSeconds(30), handed);

        // The recording says that time, so playing it again would say it late.
        Assert.Equal("It's out of date: the time the mains start has passed.", gap.WhyNotSayWhereWeAreAgain(facts, T0.AddSeconds(40)));
        Assert.Contains("GapState.Shared.SaidByTheDirector(GapState.LineFor(said.Kind), DateTime.UtcNow, said.GapAsked);",
            Source("AnnouncerControl.Director.cs"), StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- #28: a change it never mentioned

    [Fact]
    public void BugHunt25_28_a_check_in_a_tech_pass_or_a_marshal_change_does_not_drop_a_piece_whose_part_was_unticked()
    {
        var rules = GapRules.Default with { WhereWeAreNotCheckedIn = false, WhereWeAreTech = false, WhereWeAreMarshals = false };
        var asked = Handed(Night(), rules);

        Assert.Null(WhereWeAreFacts.WhyStale(asked, Night() with { NotCheckedIn = Array.Empty<string>() }, Later));
        Assert.Null(WhereWeAreFacts.WhyStale(asked, Night() with { NeedsTech = Array.Empty<TechDue>() }, Later));
        Assert.Null(WhereWeAreFacts.WhyStale(asked, Night() with { Marshals = new[] { ("Ann", "Turn 1") } }, Later));

        // Ticked, each still drops it.
        var all = Handed(Night(), GapRules.Default);
        Assert.Equal("Frank has checked in since", WhereWeAreFacts.WhyStale(all, Night() with { NotCheckedIn = Array.Empty<string>() }, Later));
        Assert.Equal("Joe has been through tech since", WhereWeAreFacts.WhyStale(all, Night() with { NeedsTech = Array.Empty<TechDue>() }, Later));
        Assert.Equal("the marshals have changed", WhereWeAreFacts.WhyStale(all, Night() with { Marshals = new[] { ("Ann", "Turn 1") } }, Later));
    }

    [Fact]
    public void BugHunt25_28_a_tech_pass_for_a_driver_further_out_than_the_piece_names_does_not_drop_it()
    {
        // The card's To tech reaches the next race only; Joe is in the race after it, so the piece never named him.
        var rules = GapRules.Default with { TechRaces = 1 };

        Assert.DoesNotContain("Joe", WhereWeAreFacts.Block(Night(), rules, T0)!.Text, StringComparison.Ordinal);
        Assert.Null(WhereWeAreFacts.WhyStale(Handed(Night(), rules), Night() with { NeedsTech = Array.Empty<TechDue>() }, Later));
    }

    [Fact]
    public void BugHunt25_28_a_time_that_moves_does_not_drop_a_piece_that_gave_no_times()
    {
        var rules = Only(marshals: true, notCheckedIn: true, tech: true);
        var moved = Night() with
        {
            DueUtc = T0.AddMinutes(8),
            Night = Night().Night! with { NextPartDueUtc = T0.AddMinutes(50), MinutesLate = 11 },
        };

        Assert.Null(WhereWeAreFacts.WhyStale(Handed(Night(), rules), moved, Later));
    }

    [Fact]
    public void BugHunt25_28_say_it_again_is_judged_by_the_parts_that_were_in_it()
    {
        var rules = GapRules.Default with { WhereWeAreNotCheckedIn = false };
        var gap = OpenGap(Night(), rules);

        gap.SaidWhereWeAre(rules, Night(), T0.AddSeconds(15));

        Assert.Null(gap.WhyNotSayWhereWeAreAgain(Night() with { NotCheckedIn = Array.Empty<string>() }, T0.AddSeconds(30)));
    }

    // ---------------------------------------------------------------- #27: what it says but was never checked

    [Fact]
    public void BugHunt25_27_a_driver_moved_out_of_the_next_race_drops_it()
    {
        var asked = Handed(Night(), GapRules.Default);

        Assert.Equal("the drivers in Heat 3 have changed", WhereWeAreFacts.WhyStale(asked, Night() with { Drivers = new[] { "Sam" } }, Later));

        // With the call-ups unticked the drivers were never named.
        Assert.Null(WhereWeAreFacts.WhyStale(Handed(Night(), Only(night: true, late: true)), Night() with { Drivers = new[] { "Sam" } }, Later));
    }

    [Fact]
    public void BugHunt25_27_a_different_race_two_out_drops_it()
    {
        var asked = Handed(Night(), GapRules.Default);
        var now = Night() with { TwoOutId = "r9", TwoOutRound = "Heat 9", TwoOutClassName = "Truck" };

        Assert.Equal("the race two away has changed", WhereWeAreFacts.WhyStale(asked, now, Later));
    }

    [Fact]
    public void BugHunt25_27_a_race_it_told_to_get_ready_that_has_gone_from_the_program_drops_it()
    {
        Assert.Contains("start getting ready: Heat 5 for Buggy.", WhereWeAreFacts.Block(Night(), GapRules.Default, T0)!.Text, StringComparison.Ordinal);

        var asked = Handed(Night(), Only(callUps: true));
        var now = Night() with { Upcoming = new[] { Night().Upcoming[0], Night().Upcoming[1] } };

        Assert.Equal("the races told to get ready have changed", WhereWeAreFacts.WhyStale(asked, now, Later));
    }

    [Fact]
    public void BugHunt25_27_a_running_order_that_changed_drops_it()
    {
        var asked = Handed(Night(), Only(whatsNext: true));
        var swapped = Night() with { Upcoming = new[] { Night().Upcoming[0], Night().Upcoming[2], Night().Upcoming[1] } };

        Assert.Equal("the running order has changed", WhereWeAreFacts.WhyStale(asked, swapped, Later));
    }

    [Fact]
    public void BugHunt25_27_a_time_in_the_running_order_that_moved_drops_it_but_an_estimate_sliding_a_minute_does_not()
    {
        var asked = Handed(Night(), Only(whatsNext: true));

        GapFacts With(TimeSpan later) => Night() with
        {
            Upcoming = new[] { Night().Upcoming[0], Night().Upcoming[1] with { DueUtc = T0.AddMinutes(9) + later }, Night().Upcoming[2] },
        };

        Assert.Equal("the time given for Heat 4 has moved", WhereWeAreFacts.WhyStale(asked, With(TimeSpan.FromMinutes(5)), Later));

        // The phones' estimate for a race past the next slides with the clock, and is said as "at about".
        Assert.Null(WhereWeAreFacts.WhyStale(asked, With(TimeSpan.FromSeconds(50)), Later));

        // The next race's own time is exact to the minute.
        var nextMoved = Night() with { Upcoming = new[] { Night().Upcoming[0] with { DueUtc = T0.AddMinutes(4) }, Night().Upcoming[1], Night().Upcoming[2] } };
        Assert.Equal("the next race's time has moved", WhereWeAreFacts.WhyStale(asked, nextMoved, Later));
    }

    [Fact]
    public void BugHunt25_27_where_the_night_is_and_how_late_it_runs_are_checked_when_they_were_said()
    {
        var count = Night() with { Night = Night().Night! with { RacesPlanned = 42 } };
        var later = Night() with { Night = Night().Night! with { MinutesLate = 9 } };

        Assert.Equal("how far through the night it is has changed", WhereWeAreFacts.WhyStale(Handed(Night(), Only(night: true)), count, Later));
        Assert.Null(WhereWeAreFacts.WhyStale(Handed(Night(), Only(late: true)), count, Later));

        Assert.Equal("how late the night is running has changed", WhereWeAreFacts.WhyStale(Handed(Night(), Only(late: true)), later, Later));
        Assert.Null(WhereWeAreFacts.WhyStale(Handed(Night(), Only(night: true)), later, Later));
    }

    // ---------------------------------------------------------------- exactly what it used

    /// <summary>One thing changed while the piece was being written, each a change some part of the piece would say.</summary>
    private static IEnumerable<(string What, GapFacts Now)> Changes()
    {
        var night = Night();

        yield return ("a driver left the next race", night with { Drivers = new[] { "Sam" } });
        yield return ("the marshals changed", night with { Marshals = new[] { ("Ann", "Turn 1") } });
        yield return ("Frank checked in", night with { NotCheckedIn = Array.Empty<string>() });
        yield return ("Joe passed tech", night with { NeedsTech = Array.Empty<TechDue>() });
        yield return ("another race is two out", night with { TwoOutId = "r9", TwoOutRound = "Heat 9", TwoOutClassName = "Truck" });
        yield return ("the next race's time moved", night with { DueUtc = T0.AddMinutes(6) });
        yield return ("the race told to get ready went", night with { Upcoming = new[] { night.Upcoming[0], night.Upcoming[1] } });
        yield return ("the running order changed", night with { Upcoming = new[] { night.Upcoming[0], night.Upcoming[2], night.Upcoming[1] } });
        yield return ("a later race's time moved", night with { Upcoming = new[] { night.Upcoming[0], night.Upcoming[1] with { DueUtc = T0.AddMinutes(14) }, night.Upcoming[2] } });
        yield return ("the mains' time moved", night with { Night = night.Night! with { NextPartDueUtc = T0.AddMinutes(50) } });
        yield return ("the night's count changed", night with { Night = night.Night! with { RacesPlanned = 42 } });
        yield return ("the night is later", night with { Night = night.Night! with { MinutesLate = 9 } });
    }

    private static IEnumerable<GapRules> Cards()
    {
        yield return GapRules.Default;
        yield return Only(night: true);
        yield return Only(late: true);
        yield return Only(whatsNext: true);
        yield return Only(callUps: true);
        yield return Only(marshals: true);
        yield return Only(notCheckedIn: true);
        yield return Only(tech: true);
        yield return Only(night: true, late: true, whatsNext: true);
        yield return Only(marshals: true, notCheckedIn: true, tech: true);
    }

    [Fact]
    public void BugHunt25_no_more_a_change_that_leaves_the_pieces_facts_as_they_were_never_drops_it()
    {
        foreach (var rules in Cards())
        {
            var said = WhereWeAreFacts.Block(Night(), rules, T0)!.Text;

            foreach (var (what, now) in Changes())
            {
                if (string.Equals(said, WhereWeAreFacts.Block(now, rules, T0)?.Text, StringComparison.Ordinal))
                {
                    Assert.True(WhereWeAreFacts.WhyStale(Handed(Night(), rules), now, Later) is null,
                        $"Dropped for something the piece never said: {what}.");
                }
            }
        }
    }

    [Fact]
    public void BugHunt25_no_less_with_every_part_ticked_each_change_to_what_it_says_drops_it()
    {
        var said = WhereWeAreFacts.Block(Night(), GapRules.Default, T0)!.Text;

        foreach (var (what, now) in Changes())
        {
            // Each of these is in the words when every part is on.
            Assert.NotEqual(said, WhereWeAreFacts.Block(now, GapRules.Default, T0)?.Text);
            Assert.True(WhereWeAreFacts.WhyStale(Handed(Night(), GapRules.Default), now, Later) is not null, $"Still said after: {what}.");
        }
    }

    [Fact]
    public void BugHunt25_nothing_changed_it_is_said()
    {
        foreach (var rules in Cards())
        {
            Assert.Null(WhereWeAreFacts.WhyStale(Handed(Night(), rules), Night(), Later));
        }
    }

    // ---------------------------------------------------------------- #8: Call Up pressed during the write

    [Fact]
    public void BugHunt25_8_a_call_up_said_while_it_was_being_written_drops_it()
    {
        var gap = OpenGap(Night(), GapRules.Default);
        var handed = gap.ForWhereWeAre(T0.AddSeconds(11)).Facts;

        Assert.Equal(GapRules.Default, handed.Asked!.Rules);
        Assert.Equal(T0.AddSeconds(11), handed.Asked.AtUtc);
        Assert.Null(gap.WhyNotAfterTheWrite(handed));

        // Call Up, F12 or the phone, a few seconds into the write.
        gap.Said(GapLine.CallUp, T0.AddSeconds(15));
        gap.Said(GapLine.Marshals, T0.AddSeconds(15));

        Assert.Equal("the next race was called up while it was being written", gap.WhyNotAfterTheWrite(handed));
    }

    [Fact]
    public void BugHunt25_8_marshals_not_checked_in_or_to_tech_called_from_the_menu_during_the_write_drop_it()
    {
        foreach (var (line, why) in new[]
                 {
                     (GapLine.Marshals, "the marshals were called while it was being written"),
                     (GapLine.NotCheckedIn, "the drivers not checked in were called while it was being written"),
                     (GapLine.Tech, "the drivers still to pass tech were called while it was being written"),
                 })
        {
            var gap = OpenGap(Night(), GapRules.Default);
            var handed = gap.ForWhereWeAre(T0.AddSeconds(11)).Facts;

            gap.Said(line, T0.AddSeconds(15));

            Assert.Equal(why, gap.WhyNotAfterTheWrite(handed));
        }
    }

    [Fact]
    public void BugHunt25_8_what_was_called_before_the_write_began_or_is_not_in_the_piece_does_not_drop_it()
    {
        // The marshals had gone before it was asked for: known then, and nothing new since.
        var before = OpenGap(Night(), GapRules.Default);
        before.Said(GapLine.Marshals, T0.AddSeconds(5));
        var handed = before.ForWhereWeAre(T0.AddSeconds(11)).Facts;
        Assert.Null(before.WhyNotAfterTheWrite(handed));

        // The marshals part is unticked: the piece doesn't call them, so a marshal call during the write is no repeat.
        var rules = GapRules.Default with { WhereWeAreMarshals = false };
        var unticked = OpenGap(Night(), rules);
        handed = unticked.ForWhereWeAre(T0.AddSeconds(11)).Facts;
        unticked.Said(GapLine.Marshals, T0.AddSeconds(15));
        Assert.Null(unticked.WhyNotAfterTheWrite(handed));

        // Facts with no stamp (the preview) are never refused here.
        Assert.Null(unticked.WhyNotAfterTheWrite(Night()));
    }

    [Fact]
    public void BugHunt25_8_the_announcer_screen_asks_after_the_write_with_the_stamped_facts()
    {
        var announcer = Source("AnnouncerControl.Director.cs");

        Assert.Contains("_director.WhereWeAreNow = () => GapState.Shared.ForWhereWeAre(DateTime.UtcNow);", announcer, StringComparison.Ordinal);

        var whyNotNow = announcer[announcer.IndexOf("private string? WhyNotNow(SpokenSegment? said)", StringComparison.Ordinal)..];
        Assert.Contains("GapState.Shared.WhyNotAfterTheWrite(written) is { } gone", whyNotNow, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- #8, lookback: the automatic lines wait for it

    private const string MarshalsWait = "Where we are is being written - the marshals wait for it";
    private const string NotCheckedInWaits = "Where we are is being written - not checked in waits for it";
    private const string ToTechWaits = "Where we are is being written - to tech waits for it";

    /// <summary>Past the quiet after the recap, with nothing said yet: the moment the write and the automatic lines both come due.</summary>
    private static readonly DateTime Due = T0.AddSeconds(11);

    [Fact]
    public void BugHunt25_8_lookback_with_call_ups_unticked_the_automatic_lines_wait_for_the_piece_instead_of_binning_it()
    {
        // Where we are makes the call: the written call-up is unticked, so nothing held the marshals behind it.
        var rules = GapRules.Default with { CallUps = false, NotCheckedIn = true };
        var facts = Night();
        var gap = OpenGap(facts, rules);

        // Due at the same moment the write can start.
        Assert.Null(gap.WhyNot(GapLine.Marshals, rules, Due, facts, false, false));

        var handed = gap.ForWhereWeAre(Due).Facts;
        gap.ClaimWhereWeAre(Due);

        // Race Control's next tick, a second into the write.
        var tick = Due.AddSeconds(1);
        Assert.Equal(MarshalsWait, gap.WhyNot(GapLine.Marshals, rules, tick, facts, false, false));
        Assert.Equal(NotCheckedInWaits, gap.WhyNot(GapLine.NotCheckedIn, rules, tick, facts, false, false));
        Assert.Equal(ToTechWaits, gap.WhyNot(GapLine.Tech, rules, tick, facts, false, false));

        var next = gap.NextCall(rules, tick, facts, false, false, out _);
        Assert.NotEqual(GapLine.Marshals, next);
        Assert.NotEqual(GapLine.NotCheckedIn, next);
        Assert.NotEqual(GapLine.Tech, next);

        // So nothing it says has gone out, and the piece that was paid for is said...
        Assert.Null(gap.WhyNotAfterTheWrite(handed));
        gap.SaidByTheDirector(GapLine.WhereWeAre, Due.AddSeconds(14), handed);

        // ...and it is the call to the stand and the marshals' call, once.
        var later = Due.AddMinutes(1);
        Assert.True(gap.CallUpSaid);
        Assert.Equal("the marshals have been called", gap.WhyNot(GapLine.Marshals, rules, later, facts, false, false));
        Assert.Equal("already said", gap.WhyNot(GapLine.NotCheckedIn, rules, later, facts, false, false));
        Assert.Equal("already said this gap", gap.WhyNot(GapLine.Tech, rules, later, facts, false, false));
    }

    [Fact]
    public void BugHunt25_8_lookback_the_wait_ends_when_the_piece_is_let_go_or_takes_too_long_and_is_only_for_a_ticked_part()
    {
        var rules = GapRules.Default with { CallUps = false, NotCheckedIn = true };
        var facts = Night();

        // The write failed: the lines go at once.
        var letGo = OpenGap(facts, rules);
        letGo.ClaimWhereWeAre(Due);
        letGo.WhereWeAreLetGo();
        Assert.Null(letGo.WhyNot(GapLine.Marshals, rules, Due.AddSeconds(1), facts, false, false));
        Assert.Null(letGo.WhyNot(GapLine.NotCheckedIn, rules, Due.AddSeconds(1), facts, false, false));
        Assert.Null(letGo.WhyNot(GapLine.Tech, rules, Due.AddSeconds(1), facts, false, false));

        // It never came: they wait no longer than the call-up does.
        var slow = OpenGap(facts, rules);
        slow.ClaimWhereWeAre(Due);
        Assert.Equal(MarshalsWait, slow.WhyNot(GapLine.Marshals, rules, Due + GapState.WhereWeAreWait - TimeSpan.FromSeconds(1), facts, false, false));
        Assert.Null(slow.WhyNot(GapLine.Marshals, rules, Due + GapState.WhereWeAreWait, facts, false, false));

        // Where we are doesn't call the marshals on this card, so their own line has nothing to wait for.
        var without = rules with { WhereWeAreMarshals = false };
        var unticked = OpenGap(facts, without);
        unticked.ClaimWhereWeAre(Due);
        Assert.Null(unticked.WhyNot(GapLine.Marshals, without, Due.AddSeconds(1), facts, false, false));
        Assert.Equal(NotCheckedInWaits, unticked.WhyNot(GapLine.NotCheckedIn, without, Due.AddSeconds(1), facts, false, false));

        // Nothing is being written: no wait at all.
        var idle = OpenGap(facts, rules);
        Assert.Null(idle.WhyNot(GapLine.Tech, rules, Due.AddSeconds(1), facts, false, false));
    }

    [Fact]
    public void BugHunt25_8_lookback_with_where_we_ares_call_ups_part_unticked_the_marshals_after_the_written_call_up_wait_too()
    {
        // The written call-up doesn't wait for the piece on this card, and the marshals used to follow it straight out.
        var rules = GapRules.Default with { WhereWeAreCallUps = false };
        var facts = Night();
        var gap = OpenGap(facts, rules);

        var handed = gap.ForWhereWeAre(Due).Facts;
        gap.ClaimWhereWeAre(Due);

        Assert.Null(gap.WhyNot(GapLine.CallUp, rules, Due.AddSeconds(1), facts, false, false));
        gap.Said(GapLine.CallUp, Due.AddSeconds(1));

        Assert.Equal(MarshalsWait, gap.WhyNot(GapLine.Marshals, rules, Due.AddSeconds(2), facts, false, false));

        // The piece doesn't call the race up, so the written call-up is no reason to drop it.
        Assert.Null(gap.WhyNotAfterTheWrite(handed));
    }

    [Fact]
    public void BugHunt25_8_lookback_a_call_picked_by_hand_during_the_write_still_drops_it()
    {
        var rules = GapRules.Default with { CallUps = false };
        var gap = OpenGap(Night(), rules);
        var handed = gap.ForWhereWeAre(Due).Facts;
        gap.ClaimWhereWeAre(Due);

        // Call Up's menu books its picks without asking WhyNot.
        gap.Said(GapLine.Marshals, Due.AddSeconds(4));

        Assert.Equal("the marshals were called while it was being written", gap.WhyNotAfterTheWrite(handed));
    }

    // ---------------------------------------------------------------- #28, lookback: booked from what it was written from

    [Fact]
    public void BugHunt25_28_lookback_marshals_posted_while_it_was_being_written_are_not_booked_as_called()
    {
        // Written with nobody posted, nobody missing from the desk and nobody due at tech.
        var rules = GapRules.Default with { NotCheckedIn = true };
        var bare = Night() with
        {
            Marshals = Array.Empty<(string, string)>(), NotCheckedIn = Array.Empty<string>(), NeedsTech = Array.Empty<TechDue>(),
        };
        var gap = OpenGap(bare, rules);
        var handed = gap.ForWhereWeAre(Due).Facts;

        // During the write the marshals are posted, Frank is found not checked in and Joe is sent to tech.
        var now = Night();
        gap.Publish(rules, now, held: false, onAirHasTheGap: false);

        // The piece named none of them, so it still plays...
        Assert.Null(WhereWeAreFacts.WhyStale(handed, now, Due.AddSeconds(14)));
        Assert.Null(gap.WhyNotAfterTheWrite(handed));
        gap.SaidByTheDirector(GapLine.WhereWeAre, Due.AddSeconds(14), handed);

        // ...and it is booked as the call-up it made, not as calls it never made.
        var later = Due.AddMinutes(1);
        Assert.Equal(1, gap.CallUps);
        Assert.Null(gap.WhyNot(GapLine.Marshals, rules, later, now, false, false));
        Assert.Null(gap.WhyNot(GapLine.NotCheckedIn, rules, later, now, false, false));
        Assert.Null(gap.WhyNot(GapLine.Tech, rules, later, now, false, false));

        // What it did say is still booked.
        Assert.Equal("already said this gap", gap.WhyNot(GapLine.WhatsNext, rules, later, now, false, false));
        Assert.True(gap.GetReadySaidFor("r5"));
    }

    [Fact]
    public void BugHunt25_28_lookback_a_part_unticked_when_it_was_written_is_not_booked_because_it_is_ticked_by_the_time_it_ends()
    {
        var written = GapRules.Default with { WhereWeAreMarshals = false };
        var gap = OpenGap(Night(), written);
        var handed = gap.ForWhereWeAre(Due).Facts;

        // The Marshals part is ticked on the card while the piece is written.
        gap.Publish(GapRules.Default, Night(), held: false, onAirHasTheGap: false);
        gap.SaidByTheDirector(GapLine.WhereWeAre, Due.AddSeconds(14), handed);

        Assert.Null(gap.WhyNot(GapLine.Marshals, GapRules.Default, Due.AddMinutes(1), Night(), false, false));
    }

    [Fact]
    public void BugHunt25_28_lookback_a_piece_written_for_another_race_does_not_count_as_this_races_call_up()
    {
        var gap = OpenGap(Night(), GapRules.Default);
        var handed = gap.ForWhereWeAre(Due).Facts;

        // The program moved on while it played.
        gap.NextRace("r4");
        gap.SaidByTheDirector(GapLine.WhereWeAre, Due.AddSeconds(14), handed);

        Assert.Equal(0, gap.CallUps);
        Assert.False(gap.CallUpSaid);
    }

    // ---------------------------------------------------------------- #9: the finals not built yet

    private static RoundDefinition Round(string id, RoundKind kind, bool run, string label = "Heat") =>
        new() { Id = id, Kind = kind, RoundLabel = label, ClassName = "Stock", LinkedSessionId = run ? "s" + id : null };

    [Fact]
    public void BugHunt25_9_with_the_finals_still_to_build_no_total_is_said_and_the_mains_are_named_as_next()
    {
        var heats = new[]
        {
            Round("q1", RoundKind.Qualifier, true), Round("q2", RoundKind.Qualifier, true), Round("q3", RoundKind.Qualifier, false),
        };

        var night = RaceControlControl.NightWhereOf(heats, 6, _ => null, mainsToBuild: true);

        Assert.Equal(new NightWhere(2, 3, "qualifying", 1, "the mains", string.Empty, null, 6, MoreToBuild: true), night);
        Assert.Equal("2 races run tonight so far. Now in qualifying: 1 race left, then the mains.", WhereWeAreFacts.NightLine(night, T0));

        var text = WhereWeAreFacts.Block(Night() with { Night = night }, GapRules.Default, T0)!.Text;
        Assert.StartsWith("2 races run tonight so far.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("2 of 3", text, StringComparison.Ordinal);
    }

    [Fact]
    public void BugHunt25_9_a_club_night_and_a_night_with_its_finals_built_still_say_the_total()
    {
        var heats = new[] { Round("q1", RoundKind.Qualifier, true), Round("q2", RoundKind.Qualifier, false) };
        var clubNight = RaceControlControl.NightWhereOf(heats, null, _ => null);

        Assert.False(clubNight.MoreToBuild);
        Assert.Equal("1 of 2 races run tonight. Now in qualifying: 1 race left.", WhereWeAreFacts.NightLine(clubNight, T0));
    }

    [Fact]
    public void BugHunt25_9_one_class_in_its_mains_while_anothers_are_still_to_build_gives_no_count_of_races_left()
    {
        var program = new[]
        {
            Round("q1", RoundKind.Qualifier, true), Round("q2", RoundKind.Qualifier, true), Round("m1", RoundKind.Main, false, "A-Main"),
        };

        var night = RaceControlControl.NightWhereOf(program, null, _ => null, mainsToBuild: true);

        Assert.Equal("2 races run tonight so far. Now in the mains.", WhereWeAreFacts.NightLine(night, T0));
    }

    [Fact]
    public void BugHunt25_9_race_control_asks_whether_a_class_is_still_waiting_for_its_finals()
    {
        var gap = Source("RaceControlControl.BetweenRaces.cs");
        var now = gap[gap.IndexOf("private NightWhere NightWhereNow(DateTime now)", StringComparison.Ordinal)..];
        now = now[..now.IndexOf("internal static NightWhere NightWhereOf(", StringComparison.Ordinal)];

        Assert.Contains("_events?.Current is { IsLegacy: false, IsClubNight: false }", now, StringComparison.Ordinal);
        Assert.Contains("RaceProgramControl.ClassesAwaitingMains(program, _profiles).Count > 0", now, StringComparison.Ordinal);
        Assert.Contains("?.AddMinutes(Gap.PushedBackMinutes), mainsToBuild);", now, StringComparison.Ordinal);
    }

    private static string Source(string fileName)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);

        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "check.cmd")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return File.ReadAllText(Path.Combine(folder!.FullName, "HeatCaller", "HeatCaller", fileName)).Replace("\r\n", "\n");
    }
}
