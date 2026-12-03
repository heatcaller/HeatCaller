namespace HeatCaller.Tests;

/// <summary>
/// Co-announcer phase 1 step 3 (plans/co-announcer-plan.md, sections 4-6):
/// which nudge the human gets (NudgeRules), the line shapes that rest
/// (LineShapes), numbers the way a loud room hears them (StatWords), and
/// what the co-announcer must never say (BoothLineRules).
/// </summary>
public sealed class BoothRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 20, 0, 0, DateTimeKind.Utc);

    private static Nudge Make(NudgeKind kind, string key = "", string name = "Mia", string shortLine = "never beaten Jake",
        string longLine = "Mia has never finished ahead of Jake.", double ageSeconds = 0, double shelfSeconds = 30, double? momentIn = null) =>
        new(kind, key.Length > 0 ? key : $"{kind}:{name}", name, shortLine, longLine,
            Now.AddSeconds(-ageSeconds), TimeSpan.FromSeconds(shelfSeconds),
            momentIn is { } m ? Now.AddSeconds(m) : null);

    private static NudgeContext Context(HumanRole human = HumanRole.Nudges, IEnumerable<string>? used = null,
        IEnumerable<NudgeKind>? rested = null, Dictionary<NudgeKind, double>? weights = null, bool busy = false, bool juniors = false) =>
        new(Now, human, new HashSet<string>(used ?? Array.Empty<string>()), new HashSet<NudgeKind>(rested ?? Array.Empty<NudgeKind>()),
            weights ?? new Dictionary<NudgeKind, double>(), busy, juniors);

    // ---- NudgeRules: the ranking -------------------------------------------

    [Fact]
    public void What_the_human_cant_see_beats_what_they_can()
    {
        var picked = NudgeRules.Pick(new[]
        {
            Make(NudgeKind.LiveState, name: "Jake", shortLine: "battle for the lead"),
            Make(NudgeKind.FarSide, name: "Lily", shortLine: "up to 3rd"),
            Make(NudgeKind.NeverNamed, name: "Tom", shortLine: "not named yet. Now 5th"),
        }, Context());

        Assert.Equal("TOM - not named yet. Now 5th", picked?.Card);
    }

    [Fact]
    public void Settling_laps_hand_the_human_the_far_side_only()
    {
        var picked = NudgeRules.Pick(new[]
        {
            Make(NudgeKind.FirstsAndHistory),
            Make(NudgeKind.FarSide, name: "Lily", shortLine: "up to 3rd"),
        }, Context(HumanRole.SpotterOnly));

        Assert.Equal(NudgeKind.FarSide, picked?.Kind);
    }

    [Theory]
    [InlineData(HumanRole.Silent)]
    [InlineData(HumanRole.EarGapsOnly)]
    [InlineData(HumanRole.BriefReminder)]
    public void The_silent_and_brief_parts_get_no_live_nudge(HumanRole human) =>
        Assert.Null(NudgeRules.Pick(new[] { Make(NudgeKind.NeverNamed) }, Context(human)));

    [Fact]
    public void A_nudge_used_tonight_or_put_away_is_not_shown_again()
    {
        var used = Make(NudgeKind.FirstsAndHistory, key: "history:mia:jake");

        Assert.Null(NudgeRules.Score(used, Context(used: new[] { "history:mia:jake" })));
        Assert.Null(NudgeRules.Score(used, Context(rested: new[] { NudgeKind.FirstsAndHistory })));
    }

    [Fact]
    public void A_stale_nudge_goes_even_when_it_is_showing()
    {
        var stale = Make(NudgeKind.Stakes, ageSeconds: 40, shelfSeconds: 30);

        Assert.Null(NudgeRules.Pick(Array.Empty<Nudge>(), Context(), showing: stale));
    }

    [Fact]
    public void A_better_nudge_replaces_the_one_showing_and_a_worse_one_does_not()
    {
        var showing = Make(NudgeKind.Stakes, name: "Sam", shortLine: "must win for the A");
        var better = Make(NudgeKind.NeverNamed, name: "Tom", shortLine: "not named yet");
        var worse = Make(NudgeKind.Housekeeping, name: "", shortLine: "Heat 4 is 2 min late");

        Assert.Same(better, NudgeRules.Pick(new[] { better }, Context(), showing));
        Assert.Same(showing, NudgeRules.Pick(new[] { worse }, Context(), showing));
    }

    [Fact]
    public void A_look_ahead_too_late_to_say_is_dropped_and_one_coming_soon_rises()
    {
        Assert.Null(NudgeRules.Score(Make(NudgeKind.ComingUp, momentIn: 2), Context()));

        var soon = NudgeRules.Score(Make(NudgeKind.ComingUp, momentIn: 10), Context());
        var later = NudgeRules.Score(Make(NudgeKind.ComingUp, momentIn: 60), Context());
        Assert.True(soon > later);
    }

    [Fact]
    public void A_busy_human_only_gets_the_top_two_kinds()
    {
        Assert.NotNull(NudgeRules.Score(Make(NudgeKind.FirstsAndHistory), Context(busy: true)));
        Assert.Null(NudgeRules.Score(Make(NudgeKind.FarSide), Context(busy: true)));
    }

    [Fact]
    public void Not_now_lowers_a_kinds_weight_but_never_to_nothing()
    {
        var weight = 1.0;
        for (var press = 0; press < 20; press++)
        {
            weight = NudgeRules.AfterNotNow(weight);
        }

        Assert.Equal(NudgeRules.LeastWeight, weight);
        Assert.True(NudgeRules.Score(Make(NudgeKind.Stakes), Context(weights: new() { [NudgeKind.Stakes] = 0.5 }))
                    < NudgeRules.Score(Make(NudgeKind.Stakes), Context()));
    }

    [Fact]
    public void The_ear_gets_at_most_one_nudge_every_eight_seconds_and_none_in_silence()
    {
        Assert.True(NudgeRules.MayUseEar(HumanRole.Nudges, null, Now));
        Assert.False(NudgeRules.MayUseEar(HumanRole.Nudges, Now.AddSeconds(-5), Now));
        Assert.True(NudgeRules.MayUseEar(HumanRole.Nudges, Now.AddSeconds(-8), Now));
        Assert.True(NudgeRules.MayUseEar(HumanRole.EarGapsOnly, null, Now));
        Assert.False(NudgeRules.MayUseEar(HumanRole.Silent, null, Now));
    }

    [Fact]
    public void A_juniors_heat_never_gets_a_nudge_about_being_lapped()
    {
        var lapped = Make(NudgeKind.FarSide, name: "Lily", shortLine: "lapped by the leader", longLine: "Lily has been lapped.");

        Assert.Null(NudgeRules.Score(lapped, Context(juniors: true)));
        Assert.NotNull(NudgeRules.Score(lapped, Context(juniors: false)));
    }

    [Fact]
    public void No_nudge_ever_hints_at_a_penalty()
    {
        var penalty = Make(NudgeKind.FarSide, name: "Sam", shortLine: "looks like a jump start", longLine: "That could be a penalty.");

        Assert.Null(NudgeRules.Score(penalty, Context()));
    }

    // ---- The name guarantee ------------------------------------------------

    [Fact]
    public void Drivers_nobody_has_named_are_listed_in_running_order()
    {
        var said = new Dictionary<string, int> { ["jake"] = 3, ["mia"] = 1, ["tom"] = 0 };

        Assert.Equal(new[] { "tom", "lily" }, NudgeRules.NotNamedYet(new[] { "jake", "tom", "mia", "lily" }, said));
    }

    [Fact]
    public void The_name_guarantee_starts_at_halfway()
    {
        Assert.False(NudgeRules.NameGuaranteeDue(0.49));
        Assert.True(NudgeRules.NameGuaranteeDue(0.5));
    }

    [Fact]
    public void An_unnamed_driver_is_named_to_the_room_in_the_last_mid_race_stretch_only()
    {
        BoothMoment Racing(double secondsLeft) => new(RaceState.Racing, FlagState.Green, 8, TimeSpan.FromSeconds(secondsLeft), null, false, false, TimeSpan.Zero);

        Assert.False(NudgeRules.NameToRoomNow(Racing(180)));
        Assert.True(NudgeRules.NameToRoomNow(Racing(110)));

        // The last minute is the human's: never in the closing silence.
        Assert.False(NudgeRules.NameToRoomNow(Racing(50)));
    }

    [Fact]
    public void The_never_named_card_says_where_they_are()
    {
        Assert.Equal("not named yet. Now 5th", NudgeRules.NotNamedShort(5));
        Assert.Equal("not named yet", NudgeRules.NotNamedShort(null));
        Assert.Equal("11th", NudgeRules.Ordinal(11));
        Assert.Equal("22nd", NudgeRules.Ordinal(22));
    }

    // ---- The moment down the order -----------------------------------------

    [Fact]
    public void The_moment_down_the_order_goes_to_someone_further_back_who_earned_it()
    {
        var picked = NudgeRules.PickDownTheOrder(new[]
        {
            new DownTheOrder("winner", 1, EarnedMoment.PersonalBest, 0, 0, true),
            new DownTheOrder("lily", 6, EarnedMoment.PersonalBest, 0, 2, true),
            new DownTheOrder("tom", 7, EarnedMoment.FirstFinish, 0, 0, true),
        });

        // Tom has had fewer lines tonight.
        Assert.Equal("tom", picked?.Transponder);
    }

    [Fact]
    public void A_driver_nobody_named_is_first_in_line_after_the_flag()
    {
        var picked = NudgeRules.PickDownTheOrder(new[]
        {
            new DownTheOrder("lily", 5, EarnedMoment.PersonalBest, 0, 0, true),
            new DownTheOrder("tom", 8, EarnedMoment.FirstCleanRace, 0, 3, false),
        });

        Assert.Equal("tom", picked?.Transponder);
    }

    [Fact]
    public void Nobody_earned_one_means_no_line_and_one_place_gained_is_not_enough()
    {
        Assert.Null(NudgeRules.PickDownTheOrder(Array.Empty<DownTheOrder>()));
        Assert.Null(NudgeRules.PickDownTheOrder(new[] { new DownTheOrder("sam", 6, EarnedMoment.PlacesGained, 1, 0, true) }));
        Assert.NotNull(NudgeRules.PickDownTheOrder(new[] { new DownTheOrder("sam", 6, EarnedMoment.PlacesGained, 2, 0, true) }));
    }

    [Fact]
    public void Without_a_mic_the_winner_counts_as_named_five_seconds_after_the_line()
    {
        Assert.False(BoothRoles.WinnerNamedWithoutMic(TimeSpan.FromSeconds(4.9)));
        Assert.True(BoothRoles.WinnerNamedWithoutMic(TimeSpan.FromSeconds(5)));
    }

    // ---- LineShapes --------------------------------------------------------

    [Fact]
    public void A_shape_rests_for_three_races()
    {
        var shapes = new LineShapes();
        shapes.Used("framing.first-win-from", 5);

        Assert.False(shapes.MayUse("framing.first-win-from", 6));
        Assert.False(shapes.MayUse("framing.first-win-from", 8));
        Assert.True(shapes.MayUse("framing.first-win-from", 9));
        Assert.True(shapes.MayUse("framing.streak", 6));
        Assert.Equal("framing.streak", shapes.FirstFree(new[] { "framing.first-win-from", "framing.streak" }, 6));
    }

    [Fact]
    public void The_ledger_survives_a_restart()
    {
        var shapes = new LineShapes();
        shapes.Used("stat.fastest-by", 2);

        var again = new LineShapes();
        again.Restore(shapes.Snapshot());

        Assert.False(again.MayUse("stat.fastest-by", 3));
    }

    // ---- StatWords ---------------------------------------------------------

    [Theory]
    [InlineData(412, "four tenths")]
    [InlineData(40, "under a tenth")]
    [InlineData(100, "a tenth")]
    [InlineData(1000, "a second")]
    [InlineData(1500, "a second and a half")]
    [InlineData(2100, "two seconds")]
    [InlineData(2600, "two and a half seconds")]
    [InlineData(12_400, "twelve seconds")]
    [InlineData(24_400, "24 seconds")]
    public void Gaps_are_said_the_way_the_ear_wants(long ms, string expected) =>
        Assert.Equal(expected, StatWords.Gap(ms));

    [Theory]
    [InlineData(0.5, "half a car length")]
    [InlineData(1.1, "a car length")]
    [InlineData(2.6, "three car lengths")]
    public void Under_a_second_with_a_car_scale_gaps_are_car_lengths(double lengths, string expected) =>
        Assert.Equal(expected, StatWords.Gap(600, lengths));

    [Fact]
    public void A_car_scale_is_not_used_for_a_gap_over_a_second() =>
        Assert.Equal("two seconds", StatWords.Gap(2000, 4.0));

    [Theory]
    [InlineData(6102, "six point one oh")]
    [InlineData(6150, "six point one five")]
    [InlineData(61_400, "a minute, one point four oh")]
    public void Lap_times_are_said_to_two_decimals(long ms, string expected) =>
        Assert.Equal(expected, StatWords.LapTime(ms));

    [Fact]
    public void A_margin_says_why_it_matters() =>
        Assert.Equal("by a tenth", StatWords.Margin(100));

    [Theory]
    [InlineData("Fastest lap of the night, by a tenth, for Mia Torres", 1)]
    [InlineData("Mia is four tenths behind Jake", 1)]
    [InlineData("Six point one oh for Mia, two tenths up on Jake", 2)]
    [InlineData("6.102 for Mia, 0.2 up on Jake", 2)]
    [InlineData("Mia's quickest of the night", 0)]
    public void It_counts_the_numbers_in_a_line(string line, int expected) =>
        Assert.Equal(expected, StatWords.NumberCount(line));

    [Fact]
    public void A_mid_race_line_fits_in_two_and_a_half_seconds_or_keeps_the_context()
    {
        var limit = TimeSpan.FromSeconds(2.5);

        Assert.True(StatWords.Fits("Fastest lap of the night, by a tenth, for Mia Torres", limit));

        Assert.Equal("Mia's quickest of the night",
            StatWords.Pick("Six point one oh for Mia Torres, the fastest lap of the whole night so far", "Mia's quickest of the night", limit));

        // Two numbers in one sentence is never said, even when it fits.
        Assert.Equal("Mia's quickest", StatWords.Pick("6.1 for Mia, 0.2 up", "Mia's quickest", limit));

        Assert.Null(StatWords.Pick("a b c d e f g h i j k l", "a b c d e f g h i j k l", limit));
        Assert.False(StatWords.Fits("anything", TimeSpan.Zero));
    }

    // ---- BoothLineRules ----------------------------------------------------

    [Theory]
    [InlineData("Lily's been lapped by the leader")]
    [InlineData("Tom, a lap down now")]
    [InlineData("Sam is three seconds to the leader")]
    [InlineData("Ava crashed at the hairpin")]
    [InlineData("Noah is struggling out there")]
    [InlineData("A bit of pressure on Mia now")]
    public void Juniors_are_spared_these_words(string line)
    {
        Assert.False(BoothLineRules.JuniorSafe(line));
        Assert.False(BoothLineRules.MayUse(line, juniorHeat: true));
    }

    [Theory]
    [InlineData("Lily's best lap of the night")]
    [InlineData("Tom up to fourth")]
    [InlineData("Slowly but surely, Mia closes in")]
    public void Ordinary_lines_are_fine_for_juniors(string line) =>
        Assert.True(BoothLineRules.JuniorSafe(line));

    [Theory]
    [InlineData("That looks like a jump start")]
    [InlineData("That'll be a penalty for Sam")]
    [InlineData("Jake could be disqualified")]
    [InlineData("A protest coming in on heat two")]
    public void The_race_directors_calls_are_never_the_co_announcers(string line) =>
        Assert.False(BoothLineRules.MayUse(line, juniorHeat: false));

    [Theory]
    [InlineData("Good spot, Dave")]
    [InlineData("Great call there")]
    public void It_never_praises_the_human(string line) =>
        Assert.False(BoothLineRules.MayUse(line, juniorHeat: false));
}
