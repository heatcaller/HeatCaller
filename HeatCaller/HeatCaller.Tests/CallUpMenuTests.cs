namespace HeatCaller.Tests;

/// <summary>
/// Call Up's new right-click and its lines between races (28 Nov 2026,
/// Asher: "add more options to a right click on the call up button on next
/// steps. marshals by name, what race is next, what should be in inspection,
/// who should be thinking about getting going", then "make same options
/// configurable", every one on, and "its the call to the stand button on run
/// sheet"). See plans/call-up-menu-plan.md.
///
/// The rules and words are pure and tested here without a window; the two
/// buttons sharing one menu are source checks, as Race Control cannot be
/// built in a test, and the run sheet's card is built on its own.
/// </summary>
public sealed class CallUpMenuTests
{
    private static readonly DateTime T0 = new(2026, 11, 28, 19, 0, 0, DateTimeKind.Utc);

    private static GapRace Race(string id, string round, string className, DateTime? due, params string[] drivers) =>
        new(id, round, className, drivers, due);

    /// <summary>Five races to run, six minutes apart from T0 + 3 min, with marshals and two drivers still to pass tech.</summary>
    private static GapFacts Night(bool times = true, int marshals = 2) => new()
    {
        NextId = "r3",
        Round = "Heat 3",
        ClassName = "Box Stock",
        Drivers = new[] { "Sam", "Bill" },
        Marshals = Enumerable.Range(1, marshals).Select(i => ($"Marshal {i}", $"Turn {i}")).ToList(),
        TwoOutRound = "Heat 4",
        TwoOutClassName = "Mod",
        TwoOutId = "r4",
        DueUtc = times ? T0.AddMinutes(3) : null,
        Upcoming = new[]
        {
            Race("r3", "Heat 3", "Box Stock", times ? T0.AddMinutes(3) : null, "Sam", "Bill"),
            Race("r4", "Heat 4", "Mod", times ? T0.AddMinutes(9) : null, "Jo"),
            Race("r5", "Heat 5", "Buggy", times ? T0.AddMinutes(15) : null, "Pat", "Lee"),
            Race("r6", "Heat 6", "Truck", times ? T0.AddMinutes(21) : null, "Ann"),
            Race("r7", "Heat 7", "Stock", times ? T0.AddMinutes(27) : null, "Kim"),
        },
        NeedsTech = new[]
        {
            new TechDue("Joe", "Heat 4", 1, Failed: false),
            new TechDue("Frank", "Heat 3", 0, Failed: true),
        },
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
    public void Every_new_call_is_on_for_a_club_that_never_opens_the_card()
    {
        var rules = GapRules.From(new AppSettings());

        Assert.True(rules.WhatsNext);
        Assert.Equal(3, rules.WhatsNextRaces);
        Assert.True(rules.GetReady);
        Assert.Equal(15, rules.GetReadyMinutes);
        Assert.True(rules.MarshalsByName);
        Assert.True(rules.Tech);
        Assert.Equal(3, rules.TechRaces);
        Assert.Same(GapPreset.RaceDay, GapPreset.Matching(rules));
    }

    [Fact]
    public void The_new_settings_go_back_into_the_settings_and_come_out_the_same()
    {
        var settings = new AppSettings();
        var rules = GapRules.Default with
        {
            WhatsNext = false, WhatsNextRaces = 1, GetReady = false, GetReadyMinutes = 25,
            MarshalsByName = false, Tech = false, TechRaces = 2,
        };

        rules.SaveTo(settings);

        Assert.Equal(rules, GapRules.From(settings) with { CountdownMarks = rules.CountdownMarks, CustomLines = rules.CustomLines });
    }

    [Fact]
    public void Numbers_out_of_range_in_the_file_are_brought_back_in()
    {
        var rules = GapRules.From(new AppSettings { BetweenRacesWhatsNextRaces = 7, BetweenRacesGetReadyMinutes = 400, BetweenRacesTechRaces = 0 });

        Assert.Equal(3, rules.WhatsNextRaces);
        Assert.Equal(GapRules.LongestGetReady, rules.GetReadyMinutes);
        Assert.Equal(1, rules.TechRaces);
    }

    [Fact]
    public void Every_preset_turns_the_new_calls_on()
    {
        var off = GapRules.Default with { WhatsNext = false, GetReady = false, MarshalsByName = false, Tech = false };

        foreach (var preset in GapPreset.All)
        {
            var rules = preset.Over(off);
            Assert.True(rules.WhatsNext && rules.GetReady && rules.MarshalsByName && rules.Tech, preset.Name);
        }
    }

    [Fact]
    public void Get_ready_and_to_tech_are_calls_but_what_s_next_is_talk()
    {
        var quiet = GapRules.Default with { Level = GapLevel.Quiet };
        var light = GapRules.Default with { Level = GapLevel.Light };

        Assert.True(quiet.Allows(GapLine.GetReady));
        Assert.True(quiet.Allows(GapLine.Tech));
        Assert.False(quiet.Allows(GapLine.WhatsNext));
        Assert.True(light.Allows(GapLine.WhatsNext));
        Assert.False((GapRules.Default with { Tech = false }).Allows(GapLine.Tech));
    }

    // ---------------------------------------------------------------- words

    [Fact]
    public void What_s_next_names_the_races_with_their_times_still_ahead()
    {
        var facts = Night();
        var at = (int minutes) => T0.AddMinutes(minutes).ToLocalTime().ToString("t", System.Globalization.CultureInfo.CurrentCulture);

        Assert.Equal($"Next up, Heat 3 for Box Stock at about {at(3)}.", GapWords.WhatsNext(facts, 1, T0));
        Assert.Equal($"Next up, Heat 3 for Box Stock at about {at(3)}. Then Heat 4 for Mod at about {at(9)} and Heat 5 for Buggy at about {at(15)}.",
            GapWords.WhatsNext(facts, 3, T0));

        // A time already gone is left out rather than said wrong.
        Assert.StartsWith("Next up, Heat 3 for Box Stock. Then Heat 4 for Mod at about", GapWords.WhatsNext(facts, 3, T0.AddMinutes(4)), StringComparison.Ordinal);
        Assert.Equal(string.Empty, GapWords.WhatsNext(new GapFacts(), 3, T0));
    }

    [Fact]
    public void One_marshal_is_told_their_post_and_their_race()
    {
        Assert.Equal("Sam, you're marshalling Turn 1 for Heat 3. Out to your post please.", GapWords.MarshalOne("Sam", "Turn 1", "Heat 3"));
        Assert.Equal("Sam, you're marshalling Heat 3. Out to the track please.", GapWords.MarshalOne("Sam", " ", "Heat 3"));
    }

    [Fact]
    public void Marshals_by_name_speaks_to_each_up_to_four_then_reads_the_list()
    {
        var two = Night(marshals: 2);
        Assert.Equal("Heat 3 marshals. Marshal 1, you're on Turn 1. Marshal 2, you're on Turn 2. Out to your posts please.",
            GapWords.Marshals(two, GapRules.Default, T0));

        var five = Night(marshals: 5);
        Assert.StartsWith("Marshals for Heat 3: Marshal 1 on Turn 1,", GapWords.Marshals(five, GapRules.Default, T0), StringComparison.Ordinal);

        Assert.StartsWith("Marshals for Heat 3: ", GapWords.Marshals(two, GapRules.Default with { MarshalsByName = false }, T0), StringComparison.Ordinal);
    }

    [Fact]
    public void Get_ready_tells_the_races_past_two_out_inside_the_window()
    {
        var (races, byTime) = GapWords.GetReadyRaces(Night(), GapRules.Default, T0);

        Assert.True(byTime);
        Assert.Equal(new[] { "r5" }, races.Select(r => r.Id));

        // A wider window takes in more - three at most.
        var (wide, _) = GapWords.GetReadyRaces(Night(), GapRules.Default with { GetReadyMinutes = 30 }, T0);
        Assert.Equal(new[] { "r5", "r6", "r7" }, wide.Select(r => r.Id));

        // A race already told is left out.
        var (untold, _) = GapWords.GetReadyRaces(Night(), GapRules.Default with { GetReadyMinutes = 30 }, T0, id => id == "r5");
        Assert.Equal(new[] { "r6", "r7" }, untold.Select(r => r.Id));
    }

    [Fact]
    public void With_no_run_sheet_times_get_ready_is_the_race_three_out()
    {
        var (races, byTime) = GapWords.GetReadyRaces(Night(times: false), GapRules.Default, T0);

        Assert.False(byTime);
        Assert.Equal(new[] { "r5" }, races.Select(r => r.Id));
        Assert.Equal("Heat 5 for Buggy, that's Pat and Lee, you're three races away. Batteries in, cars ready.",
            GapWords.GetReady(races, byTime, 15));
    }

    [Fact]
    public void Get_ready_with_nothing_past_two_out_has_nobody_to_tell()
    {
        var facts = Night() with { Upcoming = Night().Upcoming.Take(2).ToList() };

        Assert.Empty(GapWords.GetReadyRaces(facts, GapRules.Default, T0).Races);
        Assert.Equal(string.Empty, GapWords.GetReady(Array.Empty<GapRace>(), true, 15));
    }

    [Fact]
    public void Get_ready_names_several_races_by_race()
    {
        var races = Night().Upcoming.Skip(2).Take(2).ToList();

        Assert.Equal("Heat 5 for Buggy and Heat 6 for Truck, you're on in the next 15 minutes. Start getting your cars ready.",
            GapWords.GetReady(races, byTime: true, 15));
    }

    [Fact]
    public void To_tech_says_the_failed_car_first_then_the_cars_not_looked_at()
    {
        var due = GapWords.TechDueFor(Night(), 3);

        Assert.Equal(new[] { "Frank", "Joe" }, due.Select(t => t.Name));
        Assert.Equal("Frank, your car still needs to pass tech before Heat 3. Joe, please bring your car to tech before Heat 4.",
            GapWords.ToTech(due));

        // Only as far ahead as the card says.
        Assert.Equal(new[] { "Frank" }, GapWords.TechDueFor(Night(), 1).Select(t => t.Name));
    }

    [Fact]
    public void To_tech_says_before_your_race_when_the_names_are_in_different_races_and_counts_past_four()
    {
        var two = new[] { new TechDue("Joe", "Heat 4", 1, false), new TechDue("Ann", "Heat 5", 2, false) };
        Assert.Equal("Joe and Ann, please bring your cars to tech before your race.", GapWords.ToTech(two));

        var five = Enumerable.Range(1, 5).Select(i => new TechDue($"D{i}", "Heat 4", 1, false)).ToList();
        Assert.Equal("5 drivers in the next few races still need tech. Please bring your cars to the tech table.", GapWords.ToTech(five));
        Assert.Equal(string.Empty, GapWords.ToTech(Array.Empty<TechDue>()));
    }

    // ---------------------------------------------------------------- the gap

    [Fact]
    public void The_new_calls_wait_for_the_call_up_then_go_in_order()
    {
        var facts = Night();
        var gap = OpenGap(facts);
        // Two out is still off by default, as before; on here to see where it falls.
        var rules = GapRules.Default with { SpaceSeconds = 10, QuietBeforeCallSeconds = 0, TwoOut = true };
        var now = T0.AddSeconds(15);

        Assert.Equal("the call-up goes first", gap.WhyNot(GapLine.Tech, rules, now, facts, false, false));
        Assert.Equal("the call-up goes first", gap.WhyNot(GapLine.GetReady, rules, now, facts, false, false));
        Assert.Equal("the call-up goes first", gap.WhyNot(GapLine.WhatsNext, rules, now, facts, false, false));

        var said = new List<GapLine>();

        for (var t = now; t < now.AddMinutes(2); t = t.AddSeconds(1))
        {
            if (gap.NextCall(rules, t, facts, false, false, out _) is { } kind)
            {
                GapPreview.Book(kind, rules, facts, t, gap);
                said.Add(kind);
            }
        }

        Assert.Equal(new[] { GapLine.CallUp, GapLine.Marshals, GapLine.Tech, GapLine.WhatsNext, GapLine.TwoOut, GapLine.GetReady }, said.Take(6));
    }

    [Fact]
    public void What_s_next_still_fits_a_gap_at_the_default_four_lines()
    {
        // Four lines with Normal (the defaults): the call-up, the marshals and
        // to tech are three, so What's next is the fourth - and two out and
        // get ready, which are calls, still get through after it.
        var facts = Night();
        var gap = OpenGap(facts);
        var rules = GapRules.Default with { QuietBeforeCallSeconds = 0, TwoOut = true };
        var said = new List<GapLine>();

        for (var t = T0; t < T0.AddMinutes(3); t = t.AddSeconds(1))
        {
            if (gap.NextCall(rules, t, facts, false, false, out _) is { } kind)
            {
                GapPreview.Book(kind, rules, facts, t, gap);
                said.Add(kind);
            }
        }

        Assert.Contains(GapLine.WhatsNext, said);
        Assert.Contains(GapLine.TwoOut, said);
        Assert.Contains(GapLine.GetReady, said);
    }

    [Fact]
    public void What_s_next_and_to_tech_are_once_a_gap_and_get_ready_once_a_race()
    {
        var facts = Night();
        var gap = OpenGap(facts);
        // Room for every line, so what's checked is once-a-gap, not the cap.
        var rules = GapRules.Default with { SpaceSeconds = 10, QuietBeforeCallSeconds = 0, MostLines = GapRules.MostLinesAllowed };
        var now = T0.AddMinutes(1);
        gap.Said(GapLine.CallUp, now.AddSeconds(-30));

        GapPreview.Book(GapLine.WhatsNext, rules, facts, now, gap);
        GapPreview.Book(GapLine.Tech, rules, facts, now, gap);
        GapPreview.Book(GapLine.GetReady, rules, facts, now, gap);

        var later = now.AddSeconds(30);
        Assert.Equal("already said this gap", gap.WhyNot(GapLine.WhatsNext, rules, later, facts, false, false));
        Assert.Equal("already said this gap", gap.WhyNot(GapLine.Tech, rules, later, facts, false, false));
        Assert.Equal("already told those races", gap.WhyNot(GapLine.GetReady, rules, later, facts, false, false));

        // The next gap: Heat 5 is still inside the window, and was told already.
        gap.Open("race-2", later);
        gap.NextRace("r4");
        gap.FloorFree(later);
        var next = facts with { NextId = "r4", Upcoming = facts.Upcoming.Skip(1).ToList() };
        gap.Said(GapLine.CallUp, later);

        Assert.Null(gap.WhyNot(GapLine.WhatsNext, rules, later.AddSeconds(30), next, false, false));
        Assert.Null(gap.WhyNot(GapLine.Tech, rules, later.AddSeconds(30), next, false, false));
        Assert.True(gap.GetReadySaidFor("r5"));
    }

    [Fact]
    public void To_tech_has_nothing_to_say_when_everyone_is_through()
    {
        var facts = Night() with { NeedsTech = Array.Empty<TechDue>() };
        var gap = OpenGap(facts);
        gap.Said(GapLine.CallUp, T0);

        Assert.Equal("everyone in the next races is through tech", gap.WhyNot(GapLine.Tech, GapRules.Default with { SpaceSeconds = 10 }, T0.AddSeconds(30), facts, false, false));
    }

    [Fact]
    public void Hear_the_gap_plays_the_new_calls_with_its_sample_names()
    {
        var facts = GapPreview.Sample(T0, TimeSpan.FromMinutes(3));
        var steps = GapPreview.Run(GapRules.Default, facts, T0, withTheDirector: false, commentaryOn: false, sponsorReads: false,
            onAirOpensTheNextRace: false);
        var kinds = steps.Select(s => s.Kind).ToList();

        Assert.Contains(GapLine.Tech, kinds);
        Assert.Contains(GapLine.WhatsNext, kinds);
        Assert.Contains(GapLine.GetReady, kinds);
        Assert.Contains("get ready", GapPreview.RunningOrder(steps), StringComparison.Ordinal);
        Assert.All(steps, s => Assert.False(string.IsNullOrWhiteSpace(s.Text)));
    }

    [Fact]
    public void A_pick_on_the_menu_is_said_once_for_a_few_seconds_per_item_and_name()
    {
        var gap = new GapState();
        gap.NextRace("r3");
        gap.SaidByHand("marshal:Sam", T0);

        Assert.Equal("Already said Sam's marshal call 5s ago.", gap.WhyNotSayAgain("marshal:Sam", "Sam's marshal call", T0.AddSeconds(5)));
        Assert.Null(gap.WhyNotSayAgain("marshal:Bill", "Bill's marshal call", T0.AddSeconds(5)));
        Assert.Null(gap.WhyNotSayAgain("marshal:Sam", "Sam's marshal call", T0.AddSeconds(GapState.CallUpAgainAfterSeconds)));

        // A new next race starts it again.
        gap.NextRace("r4");
        Assert.Null(gap.WhyNotSayAgain("marshal:Sam", "Sam's marshal call", T0.AddSeconds(5)));
    }

    // ---------------------------------------------------------------- the menu's words

    [Fact]
    public void The_menu_calls_one_marshal_by_name_and_refuses_one_not_posted()
    {
        var facts = Night();

        var sam = RaceControlControl.MenuCall(CallUpChoice.MarshalOne, "marshal 1", facts, GapRules.Default, T0);
        Assert.Null(sam.Refusal);
        Assert.Equal("Marshal 1, you're marshalling Turn 1 for Heat 3. Out to your post please.", sam.Text);
        Assert.Equal("Called Marshal 1 to Turn 1.", sam.Answer);

        var nobody = RaceControlControl.MenuCall(CallUpChoice.MarshalOne, "Zed", facts, GapRules.Default, T0);
        Assert.Equal("Zed isn't posted to marshal Heat 3.", nobody.Refusal);
    }

    [Fact]
    public void The_menu_s_get_ready_by_time_needs_run_sheet_times()
    {
        var refused = RaceControlControl.MenuCall(CallUpChoice.GetReadyWindow, null, Night(times: false), GapRules.Default, T0);
        Assert.Equal("The run sheet has no times for the races further out. Use Three races out instead.", refused.Refusal);

        var threeOut = RaceControlControl.MenuCall(CallUpChoice.GetReadyThreeOut, null, Night(times: false), GapRules.Default, T0);
        Assert.Null(threeOut.Refusal);
        Assert.Contains("three races away", threeOut.Text, StringComparison.Ordinal);

        var window = RaceControlControl.MenuCall(CallUpChoice.GetReadyWindow, null, Night(), GapRules.Default, T0);
        Assert.Equal("Heat 5 for Buggy, that's Pat and Lee, you're on in the next 15 minutes. Start getting your cars ready.", window.Text);

        var short_ = Night() with { Upcoming = Night().Upcoming.Take(2).ToList() };
        Assert.Equal("Nothing is three races out in the program.",
            RaceControlControl.MenuCall(CallUpChoice.GetReadyThreeOut, null, short_, GapRules.Default, T0).Refusal);
    }

    [Fact]
    public void The_menu_sends_one_driver_or_everybody_to_tech()
    {
        var facts = Night();

        var joe = RaceControlControl.MenuCall(CallUpChoice.ToTech, "joe", facts, GapRules.Default, T0);
        Assert.Equal("Joe, please bring your car to tech before Heat 4.", joe.Text);
        Assert.Equal("Sent Joe to tech.", joe.Answer);

        var all = RaceControlControl.MenuCall(CallUpChoice.ToTech, null, facts, GapRules.Default, T0);
        Assert.Equal("Sent 2 drivers to tech.", all.Answer);

        Assert.Equal("Everyone in the next three races is through tech.",
            RaceControlControl.MenuCall(CallUpChoice.ToTech, null, facts with { NeedsTech = Array.Empty<TechDue>() }, GapRules.Default, T0).Refusal);
        Assert.Equal("Ann isn't waiting on tech.", RaceControlControl.MenuCall(CallUpChoice.ToTech, "Ann", facts, GapRules.Default, T0).Refusal);
    }

    [Fact]
    public void The_menu_looks_three_races_ahead_for_tech_whatever_the_card_says()
    {
        var facts = Night();
        var all = RaceControlControl.MenuCall(CallUpChoice.ToTech, null, facts, GapRules.Default with { TechRaces = 1 }, T0);

        Assert.Contains("Joe", all.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pick_by_name_does_not_count_as_the_whole_call_but_everybody_does()
    {
        var facts = Night();
        var gap = OpenGap(facts);
        var rules = GapRules.Default with { SpaceSeconds = 10 };
        gap.Said(GapLine.CallUp, T0);

        RaceControlControl.BookMenuCall(CallUpChoice.ToTech, "Joe", facts, rules, T0, gap);
        Assert.Null(gap.WhyNot(GapLine.Tech, rules, T0.AddSeconds(30), facts, false, false));

        RaceControlControl.BookMenuCall(CallUpChoice.ToTech, null, facts, rules, T0.AddSeconds(30), gap);
        Assert.Equal("already said this gap", gap.WhyNot(GapLine.Tech, rules, T0.AddSeconds(60), facts, false, false));

        RaceControlControl.BookMenuCall(CallUpChoice.WhatsNextThree, null, facts, rules, T0.AddSeconds(60), gap);
        Assert.Equal("already said this gap", gap.WhyNot(GapLine.WhatsNext, rules, T0.AddSeconds(90), facts, false, false));

        RaceControlControl.BookMenuCall(CallUpChoice.GetReadyThreeOut, null, facts, rules, T0.AddSeconds(90), gap);
        Assert.True(gap.GetReadySaidFor("r5"));
    }

    [Fact]
    public void What_s_next_from_the_menu_refuses_an_empty_program()
    {
        Assert.Equal("The program has nothing next.",
            RaceControlControl.MenuCall(CallUpChoice.WhatsNextThree, null, new GapFacts(), GapRules.Default, T0).Refusal);
        Assert.Equal("Said the next 3 races.", RaceControlControl.MenuCall(CallUpChoice.WhatsNextThree, null, Night(), GapRules.Default, T0).Answer);
    }

    // ---------------------------------------------------------------- the two buttons

    [Fact]
    public void Call_Up_and_Call_to_the_Stand_get_the_same_menu()
    {
        var talk = Source("RaceControlControl.BetweenRaces.cs");
        Assert.Contains("_btnBarCallUp.ContextMenuStrip = CallUpMenu();", talk, StringComparison.Ordinal);
        Assert.DoesNotContain("BuildCallUpMenu", talk, StringComparison.Ordinal);

        var pages = Source("MainForm.Pages.cs");
        Assert.Contains("today.CallMenu = answered => _raceControlControl?.CallUpMenu(answered);", pages, StringComparison.Ordinal);
    }

    [Fact]
    public void Call_to_the_Stand_takes_its_menu_the_first_time_it_is_wanted() => StaThread.Run(() =>
    {
        using var card = new NowCard(() => (60, 20));
        var asked = 0;
        using var menu = new ContextMenuStrip();
        card.CallMenu = () =>
        {
            asked++;
            return menu;
        };

        Assert.Null(card.CallButton.ContextMenuStrip);
        card.EnsureCallMenu();
        card.EnsureCallMenu();

        Assert.Same(menu, card.CallButton.ContextMenuStrip);
        Assert.Equal(1, asked);
        return 0;
    }, TimeSpan.FromMinutes(1), () => "the card");

    [Fact]
    public void Call_to_the_Stand_waits_when_Race_Control_has_no_menu_yet() => StaThread.Run(() =>
    {
        using var card = new NowCard(() => (60, 20));
        card.CallMenu = () => null;

        card.EnsureCallMenu();

        Assert.Null(card.CallButton.ContextMenuStrip);
        return 0;
    }, TimeSpan.FromMinutes(1), () => "the card");

    [Fact]
    public void Each_name_on_the_menu_shows_the_words_it_will_say_and_last_time_s_names_go() => StaThread.Run(() =>
    {
        using var menu = new ContextMenuStrip { ShowItemToolTips = true };
        var marshals = new ToolStripMenuItem("Marshals");
        var all = new ToolStripMenuItem("All marshals");
        marshals.DropDownItems.Add(all);
        menu.Items.Add(marshals);
        marshals.DropDown.ShowItemToolTips = true;
        MenuTips.Attach(marshals.DropDown);
        string? picked = null;

        RaceControlControl.FillNames(marshals, all, new[]
        {
            ("Sam", "Sam - Turn 1", GapWords.MarshalOne("Sam", "Turn 1", "Heat 3")),
            ("Bill", "Bill - Turn 2", GapWords.MarshalOne("Bill", "Turn 2", "Heat 3")),
        }, name => picked = name);

        var names = marshals.DropDownItems.OfType<ToolStripMenuItem>().Where(i => !ReferenceEquals(i, all)).ToList();
        Assert.Equal(new[] { "Sam - Turn 1", "Bill - Turn 2" }, names.Select(i => i.Text));
        Assert.Equal("Sam, you're marshalling Turn 1 for Heat 3. Out to your post please.", names[0].ToolTipText);

        names[1].PerformClick();
        Assert.Equal("Bill", picked);

        // The next opening: the old names are gone, and with nobody posted only the fixed item is left.
        RaceControlControl.FillNames(marshals, all, Array.Empty<(string, string, string)>(), _ => { });
        Assert.Same(all, Assert.Single(marshals.DropDownItems.Cast<ToolStripItem>()));
        Assert.True(names.All(i => i.Owner is null), "Last opening's names are still on the menu.");
        return 0;
    }, TimeSpan.FromMinutes(1), () => "the menu");

    [Fact]
    public void Every_preset_still_calls_the_next_race_up_with_every_new_call_on()
    {
        // With get ready, to tech and what's next on in every preset, the
        // call-up itself must still go out in each one's gap.
        foreach (var preset in GapPreset.All)
        {
            var rules = preset.Over(GapRules.Default);
            var facts = GapPreview.Sample(T0, TimeSpan.FromMinutes(3));
            var steps = GapPreview.Run(rules, facts, T0, withTheDirector: true, commentaryOn: true, sponsorReads: true,
                onAirOpensTheNextRace: false);

            // Made by its own line, or by Where we are (28 Nov 2026), which makes them all.
            Assert.True(steps.Any(s => s.Kind is GapLine.CallUp or GapLine.WhereWeAre), $"{preset.Name}: {GapPreview.RunningOrder(steps)}");
            Assert.True(steps.Any(s => s.Kind is GapLine.GetReady or GapLine.WhereWeAre), $"{preset.Name}: {GapPreview.RunningOrder(steps)}");
            Assert.True(steps.Any(s => s.Kind is GapLine.Tech or GapLine.WhereWeAre), $"{preset.Name}: {GapPreview.RunningOrder(steps)}");
        }
    }

    [Fact]
    public void The_card_shows_a_tick_for_every_new_call()
    {
        var card = Source("BetweenRacesCard.cs");

        foreach (var field in new[] { "_chkWhatsNext", "_cmbWhatsNext", "_chkGetReady", "_numGetReady", "_chkMarshalsByName", "_chkTech", "_numTech" })
        {
            Assert.Contains($"what.AddField(", card, StringComparison.Ordinal);
            Assert.True(CountOf(card, field) >= 3, $"{field} is not built, loaded and read on the Between races card.");
        }
    }

    // ------------------------------------------------------------------

    private static int CountOf(string text, string what)
    {
        var count = 0;

        for (var at = text.IndexOf(what, StringComparison.Ordinal); at >= 0; at = text.IndexOf(what, at + what.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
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
