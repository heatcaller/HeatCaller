namespace HeatCaller.Tests;

/// <summary>
/// "Where we are" (28 Nov 2026, Asher: "an AI commentary segment that goes
/// through were you are in the night and the call ups. make same options
/// configerable in the voices tab"), with his answers: it stands in for that
/// gap's call-ups, with a way to say them again, and it is on everywhere but
/// Just the call-ups. See plans/call-up-menu-plan.md, section 2.
///
/// The facts, the check before it plays, the call-up waiting for it and what
/// it books are pure and tested here; the director's and the Announcer
/// screen's wiring are source checks, as neither can be built in a test.
/// </summary>
public sealed class WhereWeAreTests
{
    private static readonly DateTime T0 = new(2026, 11, 28, 19, 0, 0, DateTimeKind.Utc);

    private static string At(int minutes) =>
        T0.AddMinutes(minutes).ToLocalTime().ToString("t", System.Globalization.CultureInfo.CurrentCulture);

    private static GapFacts Night(bool commentary = true) => new()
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
        CommentaryWrites = commentary,
    };

    private static GapState OpenGap(GapFacts facts)
    {
        var gap = new GapState();
        gap.Open("race-1", T0);
        gap.NextRace(facts.NextId);
        gap.FloorFree(T0);
        return gap;
    }

    // ---------------------------------------------------------------- settings

    [Fact]
    public void It_is_on_with_every_part_for_a_club_that_never_opens_the_card_and_the_call_up_is_not_said_again()
    {
        var rules = GapRules.From(new AppSettings());

        Assert.True(rules.WhereWeAre && rules.WhereWeAreNight && rules.WhereWeAreLate && rules.WhereWeAreWhatsNext
                    && rules.WhereWeAreCallUps && rules.WhereWeAreMarshals && rules.WhereWeAreNotCheckedIn && rules.WhereWeAreTech);
        Assert.False(rules.WhereWeAreCallUpAgain);
        Assert.Same(GapPreset.RaceDay, GapPreset.Matching(rules));
    }

    [Fact]
    public void Every_preset_has_it_on_but_Just_the_call_ups()
    {
        foreach (var preset in GapPreset.All)
        {
            Assert.Equal(preset != GapPreset.JustCallUps, preset.Over(GapRules.Default with { WhereWeAre = false }).WhereWeAre);
        }
    }

    [Fact]
    public void Its_settings_go_back_into_the_settings_and_come_out_the_same()
    {
        var settings = new AppSettings();
        var rules = GapRules.Default with
        {
            WhereWeAre = false, WhereWeAreNight = false, WhereWeAreLate = false, WhereWeAreWhatsNext = false, WhereWeAreCallUps = false,
            WhereWeAreMarshals = false, WhereWeAreNotCheckedIn = false, WhereWeAreTech = false, WhereWeAreCallUpAgain = true,
        };

        rules.SaveTo(settings);

        Assert.Equal(rules, GapRules.From(settings) with { CountdownMarks = rules.CountdownMarks, CustomLines = rules.CustomLines });
    }

    [Fact]
    public void It_is_talk_so_Quiet_leaves_it_out_and_Light_keeps_it()
    {
        Assert.False((GapRules.Default with { Level = GapLevel.Quiet }).Allows(GapLine.WhereWeAre));
        Assert.True((GapRules.Default with { Level = GapLevel.Light }).Allows(GapLine.WhereWeAre));
        Assert.Equal(GapLine.WhereWeAre, GapState.LineFor(SegmentKind.WhereWeAre));
    }

    // ---------------------------------------------------------------- the facts

    [Fact]
    public void The_facts_say_where_the_night_is_then_the_calls_last()
    {
        var block = WhereWeAreFacts.Block(Night(), GapRules.Default, T0)!;
        var text = block.Text;

        Assert.Equal("wherewe:r3", block.Key);
        Assert.StartsWith($"14 of 31 races run tonight. Now in qualifying: 6 races left, then the mains, starting with A-Main for Box Stock at about {At(40)}.", text, StringComparison.Ordinal);
        Assert.Contains("The night is running 6 minutes late.", text, StringComparison.Ordinal);
        Assert.Contains($"The running order: Heat 3 for Box Stock at about {At(3)}; then Heat 4 for Mod at about {At(9)}; then Heat 5 for Buggy", text, StringComparison.Ordinal);

        var calls = text[text.IndexOf("CALLS", StringComparison.Ordinal)..];
        Assert.StartsWith($"CALLS, said last and exactly as given: Heat 3 for Box Stock (Sam, Bill) is up next at about {At(3)}: its drivers to the drivers stand now.", calls, StringComparison.Ordinal);
        Assert.Contains("Heat 4 for Mod is two races away", calls, StringComparison.Ordinal);
        Assert.Contains("On in the next 15 minutes, so start getting ready: Heat 5 for Buggy.", calls, StringComparison.Ordinal);
        Assert.Contains("Marshals for Heat 3, to their posts: Jo on Turn 1.", calls, StringComparison.Ordinal);
        Assert.Contains("Not checked in yet for Heat 3, to come to the desk: Frank.", calls, StringComparison.Ordinal);
        Assert.Contains("Still to pass tech, to bring their cars to the tech table: Joe (before Heat 4).", calls, StringComparison.Ordinal);
    }

    [Fact]
    public void A_part_switched_off_is_never_handed_to_the_model()
    {
        var rules = GapRules.Default with { WhereWeAreLate = false, WhereWeAreNotCheckedIn = false, WhereWeAreTech = false, WhereWeAreMarshals = false };
        var text = WhereWeAreFacts.Block(Night(), rules, T0)!.Text;

        Assert.DoesNotContain("late", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Frank", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Joe", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Jo on Turn 1", text, StringComparison.Ordinal);

        var none = rules with { WhereWeAreNight = false, WhereWeAreWhatsNext = false, WhereWeAreCallUps = false };
        Assert.Null(WhereWeAreFacts.Block(Night(), none, T0));
        Assert.Null(WhereWeAreFacts.Block(new GapFacts(), GapRules.Default, T0));
    }

    [Fact]
    public void Early_and_on_time_are_said_as_such()
    {
        Assert.Contains("running 4 minutes early",
            WhereWeAreFacts.Block(Night() with { Night = Night().Night! with { MinutesLate = -4 } }, GapRules.Default, T0)!.Text, StringComparison.Ordinal);
        Assert.Contains("running on time",
            WhereWeAreFacts.Block(Night() with { Night = Night().Night! with { MinutesLate = 0 } }, GapRules.Default, T0)!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Where_the_night_is_comes_from_the_program()
    {
        RoundDefinition Round(string id, RoundKind kind, bool run, string label = "Heat") =>
            new() { Id = id, Kind = kind, RoundLabel = label, ClassName = "Stock", LinkedSessionId = run ? "s" + id : null };

        var quals = new[]
        {
            Round("q1", RoundKind.Qualifier, true), Round("q2", RoundKind.Qualifier, false), Round("p", RoundKind.Practice, false),
            Round("m1", RoundKind.Main, false, "A-Main"),
        };

        var night = RaceControlControl.NightWhereOf(quals, 6, id => id == "m1" ? T0.AddMinutes(40) : null);
        Assert.Equal(new NightWhere(1, 3, "qualifying", 1, "the mains", "A-Main for Stock", T0.AddMinutes(40), 6), night);

        var mains = new[] { Round("q1", RoundKind.Qualifier, true), Round("m1", RoundKind.Main, false), Round("m2", RoundKind.Main, false) };
        Assert.Equal(new NightWhere(1, 3, "the mains", 2, string.Empty, string.Empty, null, null), RaceControlControl.NightWhereOf(mains, null, _ => null));

        var done = new[] { Round("q1", RoundKind.Qualifier, true) };
        Assert.Equal(string.Empty, RaceControlControl.NightWhereOf(done, null, _ => null).Part);
    }

    // ---------------------------------------------------------------- the check before it plays

    [Fact]
    public void It_still_holds_when_nothing_it_says_has_moved()
    {
        Assert.Null(WhereWeAreFacts.WhyStale(Night(), Night(), T0.AddSeconds(20)));
    }

    [Fact]
    public void It_is_dropped_when_the_next_race_a_name_or_a_time_has_moved_on()
    {
        var asked = Night();
        var now = T0.AddSeconds(20);

        Assert.Equal("the next race is Heat 4 now", WhereWeAreFacts.WhyStale(asked, asked with { NextId = "r4", Round = "Heat 4" }, now));
        Assert.Equal("Frank has checked in since", WhereWeAreFacts.WhyStale(asked, asked with { NotCheckedIn = Array.Empty<string>() }, now));
        Assert.Equal("Joe has been through tech since", WhereWeAreFacts.WhyStale(asked, asked with { NeedsTech = Array.Empty<TechDue>() }, now));
        Assert.Equal("the marshals have changed", WhereWeAreFacts.WhyStale(asked, asked with { Marshals = new[] { ("Ann", "Turn 1") } }, now));
        Assert.Equal("the next race's time has moved", WhereWeAreFacts.WhyStale(asked, asked with { DueUtc = T0.AddMinutes(5) }, now));
        Assert.Equal("the next race's time has passed", WhereWeAreFacts.WhyStale(asked, asked, T0.AddMinutes(3)));
        Assert.Equal("the time the mains start has moved",
            WhereWeAreFacts.WhyStale(asked, asked with { Night = asked.Night! with { NextPartDueUtc = T0.AddMinutes(45) } }, now));
    }

    // ---------------------------------------------------------------- the call-up waits for it

    [Fact]
    public void The_call_up_waits_a_moment_for_it_then_goes_if_nothing_is_written()
    {
        var facts = Night();
        var gap = OpenGap(facts);
        var rules = GapRules.Default;
        var quietEnds = T0.AddSeconds(rules.QuietAfterRecapSeconds);

        Assert.Equal("waiting a moment for Where we are", gap.WhyNot(GapLine.CallUp, rules, quietEnds.AddSeconds(1), facts, false, false));
        Assert.Null(gap.WhyNot(GapLine.CallUp, rules, quietEnds + GapState.WhereWeAreGrace, facts, false, false));
    }

    [Fact]
    public void The_call_up_doesnt_wait_without_a_commentary_or_with_it_switched_off()
    {
        var at = T0.AddSeconds(11);

        Assert.Null(OpenGap(Night(commentary: false)).WhyNot(GapLine.CallUp, GapRules.Default, at, Night(commentary: false), false, false));
        Assert.Null(OpenGap(Night()).WhyNot(GapLine.CallUp, GapRules.Default with { WhereWeAre = false }, at, Night(), false, false));
        Assert.Null(OpenGap(Night()).WhyNot(GapLine.CallUp, GapRules.Default with { WhereWeAreCallUps = false }, at, Night(), false, false));
        Assert.Null(OpenGap(Night()).WhyNot(GapLine.CallUp, GapRules.Default, at, Night(), false, onAirHasTheGap: true));
    }

    [Fact]
    public void While_it_is_written_the_call_up_waits_and_a_failed_write_lets_it_go_at_once()
    {
        var facts = Night();
        var gap = OpenGap(facts);
        var rules = GapRules.Default;
        var claimed = T0.AddSeconds(11);
        gap.ClaimWhereWeAre(claimed);

        Assert.Equal("Where we are is being written - the call-up waits for it",
            gap.WhyNot(GapLine.CallUp, rules, claimed.AddSeconds(20), facts, false, false));
        Assert.Null(gap.WhyNot(GapLine.CallUp, rules, claimed + GapState.WhereWeAreWait, facts, false, false));

        gap.ClaimWhereWeAre(claimed.AddSeconds(40));
        gap.WhereWeAreLetGo();
        Assert.Null(gap.WhyNot(GapLine.CallUp, rules, claimed.AddSeconds(41), facts, false, false));
        Assert.Equal("already said for this race", gap.WhyNot(GapLine.WhereWeAre, rules, claimed.AddSeconds(41), facts, false, false));
    }

    [Fact]
    public void It_isnt_held_behind_the_call_up_but_is_dropped_once_the_call_up_has_gone()
    {
        var facts = Night();
        var gap = OpenGap(facts);
        var at = T0.AddSeconds(11);

        Assert.Null(gap.WhyNot(GapLine.WhereWeAre, GapRules.Default, at, facts, false, false));

        gap.Said(GapLine.CallUp, at);
        Assert.Equal("the call-up has gone already", gap.WhyNot(GapLine.WhereWeAre, GapRules.Default, at.AddSeconds(40), facts, false, false));
    }

    [Fact]
    public void Heard_it_books_every_call_it_made_so_none_is_said_again()
    {
        var facts = Night();
        var gap = OpenGap(facts);
        var rules = GapRules.Default with { TwoOut = true, NotCheckedIn = true, MostLines = GapRules.MostLinesAllowed };
        var at = T0.AddSeconds(15);

        gap.SaidWhereWeAre(rules, facts, at);
        var later = at.AddMinutes(1);

        Assert.True(gap.CallUpSaid);
        Assert.Equal(1, gap.CallUps);
        Assert.Equal("the marshals have been called", gap.WhyNot(GapLine.Marshals, rules, later, facts, false, false));
        Assert.Equal("already said", gap.WhyNot(GapLine.NotCheckedIn, rules, later, facts, false, false));
        Assert.Equal("already said this gap", gap.WhyNot(GapLine.Tech, rules, later, facts, false, false));
        Assert.Equal("already said this gap", gap.WhyNot(GapLine.WhatsNext, rules, later, facts, false, false));
        Assert.Equal("already said for that race", gap.WhyNot(GapLine.TwoOut, rules, later, facts, false, false));
        Assert.True(gap.GetReadySaidFor("r5"));
        Assert.True(gap.WhereWeAreSaid);
    }

    [Fact]
    public void With_say_the_call_up_again_ticked_the_written_call_up_still_follows()
    {
        var facts = Night();
        var gap = OpenGap(facts);
        var rules = GapRules.Default with { WhereWeAreCallUpAgain = true };
        var at = T0.AddSeconds(15);

        gap.SaidWhereWeAre(rules, facts, at);

        Assert.False(gap.CallUpSaid);
        Assert.Null(gap.WhyNot(GapLine.CallUp, rules, at.AddSeconds(rules.SpaceSeconds), facts, false, false));
    }

    [Fact]
    public void Call_Up_pressed_straight_after_it_is_said_as_a_repeat_not_refused()
    {
        var facts = Night();
        var gap = OpenGap(facts);
        var at = T0.AddSeconds(15);

        gap.SaidWhereWeAre(GapRules.Default, facts, at);

        Assert.Null(gap.WhyNotCallUpAgain("Heat 3", at.AddSeconds(5)));
        Assert.True(gap.CallUpSaid);

        // The written call-up it then says is guarded as always.
        gap.Said(GapLine.CallUp, at.AddSeconds(5));
        Assert.Equal("Already called up Heat 3 5s ago.", gap.WhyNotCallUpAgain("Heat 3", at.AddSeconds(10)));
    }

    [Fact]
    public void Coming_up_next_stands_down_once_it_has_given_the_running_order()
    {
        var facts = Night();
        var gap = OpenGap(facts);
        var rules = GapRules.Default with { SpaceSeconds = 10 };
        var at = T0.AddSeconds(15);

        gap.SaidWhereWeAre(rules, facts, at);
        Assert.Equal("Where we are has said what's next", gap.WhyNot(GapLine.ComingUpNext, rules, at.AddSeconds(30), facts, false, false));

        var withoutTheOrder = OpenGap(facts);
        withoutTheOrder.SaidWhereWeAre(rules with { WhereWeAreWhatsNext = false }, facts, at);
        Assert.Null(withoutTheOrder.WhyNot(GapLine.ComingUpNext, rules with { WhereWeAreWhatsNext = false }, at.AddSeconds(30), facts, false, false));
    }

    [Fact]
    public void The_brief_leaves_the_length_to_the_card()
    {
        Assert.DoesNotContain("sentence", WhereWeAreFacts.Brief, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("exact", WhereWeAreFacts.Brief, StringComparison.Ordinal);
    }

    [Fact]
    public void Say_it_again_only_once_it_was_heard_and_while_it_is_still_true()
    {
        var facts = Night();
        var gap = OpenGap(facts);

        Assert.Equal("Where we are hasn't been said for the next race.", gap.WhyNotSayWhereWeAreAgain(facts, T0));

        gap.SaidWhereWeAre(GapRules.Default, facts, T0.AddSeconds(15));
        Assert.Null(gap.WhyNotSayWhereWeAreAgain(facts, T0.AddSeconds(30)));
        Assert.Equal("It's out of date: Frank has checked in since.",
            gap.WhyNotSayWhereWeAreAgain(facts with { NotCheckedIn = Array.Empty<string>() }, T0.AddSeconds(30)));

        // A new next race starts it again.
        gap.NextRace("r4");
        Assert.False(gap.WhereWeAreSaid);
    }

    [Fact]
    public void Say_it_again_plays_the_last_where_we_are_whole_and_in_order()
    {
        var label = ShowBlock.NameFor(SegmentKind.WhereWeAre);
        SaidLine Line(long n, string? named, long group) =>
            new(n, "w" + n, "w" + n, SaidKind.Commentary, "Finley", DateTime.Now, new RaceFactsStamp(1, 0, 0, 0, 0), null, new byte[] { 1 }, null, named, group);

        var log = new[] { Line(9, "Form Guide", 9), Line(8, label, 7), Line(7, label, 7), Line(5, label, 5) };

        Assert.Equal(new long[] { 7, 8 }, RaceControlControl.WhereWeAreLines(log).Select(l => l.N));
        Assert.Empty(RaceControlControl.WhereWeAreLines(new[] { Line(1, "Form Guide", 1) }));
        Assert.Equal("Where We Are", label);
    }

    // ---------------------------------------------------------------- Hear the gap

    [Fact]
    public void Hear_the_gap_plays_it_in_place_of_the_call_up()
    {
        var facts = GapPreview.Sample(T0, TimeSpan.FromMinutes(3));
        var steps = GapPreview.Run(GapRules.Default, facts, T0, withTheDirector: true, commentaryOn: true, sponsorReads: false,
            onAirOpensTheNextRace: false);

        Assert.Equal(GapLine.WhereWeAre, steps[0].Kind);
        Assert.True(steps[0].WrittenByTheModel);
        Assert.DoesNotContain(steps, s => s.Kind == GapLine.CallUp && s.At < TimeSpan.FromSeconds(GapRules.Default.CallUpRepeatSeconds));
    }

    [Fact]
    public void Hear_the_gap_with_say_the_call_up_again_has_the_call_up_after_it()
    {
        var facts = GapPreview.Sample(T0, TimeSpan.FromMinutes(3));
        var kinds = GapPreview.Run(GapRules.Default with { WhereWeAreCallUpAgain = true }, facts, T0, withTheDirector: true, commentaryOn: true,
            sponsorReads: false, onAirOpensTheNextRace: false).Select(s => s.Kind).ToList();

        Assert.Equal(GapLine.WhereWeAre, kinds[0]);
        Assert.Equal(GapLine.CallUp, kinds[1]);
    }

    [Fact]
    public void Hear_the_gap_without_the_commentary_calls_up_as_before()
    {
        var facts = GapPreview.Sample(T0, TimeSpan.FromMinutes(3));
        var steps = GapPreview.Run(GapRules.Default, facts, T0, withTheDirector: true, commentaryOn: false, sponsorReads: false,
            onAirOpensTheNextRace: false);

        Assert.Equal(GapLine.CallUp, steps[0].Kind);
        Assert.DoesNotContain(steps, s => s.Kind == GapLine.WhereWeAre);
    }

    // ---------------------------------------------------------------- the wiring

    [Fact]
    public void Its_life_is_shorter_than_the_call_ups_wait_so_a_late_one_is_dropped_not_said_after_the_call_up()
    {
        var spec = CommentaryBudget.Spec(SegmentKind.WhereWeAre);

        Assert.Equal(SegmentTier.Core, spec.Tier);
        Assert.True(spec.NeedsBy < GapState.WhereWeAreWait);
        Assert.Contains(SegmentKind.WhereWeAre, CommentaryControl.NotOffered);
        Assert.False(CommentaryDirector.InRace(SegmentKind.WhereWeAre));
    }

    [Fact]
    public void The_director_holds_the_call_up_while_it_writes_and_lets_go_when_it_gives_up()
    {
        var director = Source("CommentaryDirector.cs");
        Assert.Contains("WriteStarted?.Invoke(kind);", director, StringComparison.Ordinal);
        Assert.Contains("WriteGaveUp?.Invoke(kind);", director, StringComparison.Ordinal);
        Assert.Contains("written = written with { GapAsked = _whereWeAreAsked };", director, StringComparison.Ordinal);

        var announcer = Source("AnnouncerControl.Director.cs");
        Assert.Contains("GapState.Shared.ClaimWhereWeAre(DateTime.UtcNow);", announcer, StringComparison.Ordinal);
        Assert.Contains("GapState.Shared.WhereWeAreLetGo();", announcer, StringComparison.Ordinal);
        Assert.Contains("WhereWeAreFacts.WhyStale(asked, GapState.Shared.PublishedNow().Facts, DateTime.UtcNow)", announcer, StringComparison.Ordinal);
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
