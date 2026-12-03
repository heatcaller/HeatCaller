using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// Asking HeatCaller a question (co-announcer plan, phase 3 step 2): the five
/// plain questions answered from the timing, names matched with a
/// confidence, follow-ups for 30 seconds, and where each answer goes.
/// </summary>
public class AskChainTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 20, 0, 0, DateTimeKind.Utc);

    private static AskRace Race(TimeSpan? timeLeft = null, int? lapsLeft = null) => new(new[]
    {
        new AskCar("T1", "Mia Torres", 1, null, 6_102, "7"),
        new AskCar("T2", "Jake Lee", 2, 1_500, 6_150, "12"),
        new AskCar("T3", "Lily Chen", 3, 400, 6_300, "3"),
        new AskCar("T4", "Sam Ortiz", 4, null, 6_900, "44"),
    }, timeLeft ?? TimeSpan.FromSeconds(130), lapsLeft);

    private static readonly AskEntry[] Entries =
    {
        new("T1", "Mia Torres", "7", true),
        new("T2", "Jake Lee", "12", true),
        new("T3", "Lily Chen", "3", true),
        new("T4", "Sam Ortiz", "44", true),
        new("T9", "Jayden Price", "9", false),
    };

    [Theory]
    [InlineData("gap to second?", "Jake Lee is a second and a half behind Mia Torres, in second.")]
    [InlineData("What's the gap to 2nd", "Jake Lee is a second and a half behind Mia Torres, in second.")]
    [InlineData("who's third", "Lily Chen is third.")]
    [InlineData("Who is in P3?", "Lily Chen is third.")]
    [InlineData("who's leading", "Mia Torres leads.")]
    [InlineData("fastest lap", "Fastest lap: Mia Torres, six point one oh.")]
    [InlineData("time left?", "Two minutes ten left.")]
    [InlineData("HeatCaller, how much time is left", "Two minutes ten left.")]
    [InlineData("gap to fourth", "Sam Ortiz, in fourth, is a lap or more behind Lily Chen.")]
    public void The_five_plain_questions_are_answered_from_the_timing(string question, string expected)
    {
        Assert.Equal(expected, AskShortcuts.Answer(question, Race())?.Line);
    }

    [Fact]
    public void Laps_left_answers_a_race_run_to_laps_and_time_left_a_timed_one()
    {
        var laps = Race(lapsLeft: 3) with { TimeLeft = null };
        Assert.Equal("Three laps to go.", AskShortcuts.Answer("laps left", laps)?.Line);
        Assert.Equal("Three laps to go.", AskShortcuts.Answer("time left", laps)?.Line);
        Assert.Equal("One lap to go.", AskShortcuts.Answer("how many laps", Race(lapsLeft: 1) with { TimeLeft = null })?.Line);
        Assert.Equal("A minute left.", AskShortcuts.Answer("time left", Race(TimeSpan.FromSeconds(65)))?.Line);
        Assert.Equal("Under ten seconds left.", AskShortcuts.Answer("time left", Race(TimeSpan.FromSeconds(4)))?.Line);
    }

    [Fact]
    public void A_question_that_isnt_one_of_the_five_goes_to_the_brain()
    {
        Assert.Null(AskShortcuts.Answer("who has won the most this season", Race()));
        var result = AskChain.Answer("who has won the most this season", Race(), Entries, null, RoomRole.GapsAndPace, earReady: true);
        Assert.True(result.ForTheBrain);
    }

    [Fact]
    public void A_follow_up_uses_the_last_question_for_thirty_seconds()
    {
        var first = AskShortcuts.Answer("who's third", Race())!;
        var memory = AskMemory.Of(first, Now);

        Assert.Equal("Sam Ortiz is fourth.", AskShortcuts.Answer("and fourth?", Race(), memory)?.Line);
        Assert.True(memory.StillFresh(Now.AddSeconds(30)));
        Assert.False(memory.StillFresh(Now.AddSeconds(31)));

        var gap = AskMemory.Of(AskShortcuts.Answer("gap to second", Race())!, Now);
        Assert.Equal("Lily Chen is four tenths behind Jake Lee, in third.", AskShortcuts.Answer("and third?", Race(), gap)?.Line);
    }

    [Fact]
    public void A_car_number_is_not_read_as_a_place()
    {
        Assert.Null(AskShortcuts.PlaceIn(AskShortcuts.Plain("where is car 7")));
        Assert.Equal(7, AskShortcuts.PlaceIn(AskShortcuts.Plain("who's 7th")));
    }

    [Fact]
    public void Where_is_a_driver_and_the_gap_between_two_are_answered_by_name()
    {
        Assert.Equal("Lily Chen is third, four tenths behind Jake Lee.",
            AskChain.Answer("where's Lily", Race(), Entries, null, RoomRole.GapsAndPace, true).Line);
        Assert.Equal("Lily Chen is two seconds behind Mia Torres.",
            AskChain.Answer("gap between Mia and Lily", Race(), Entries, null, RoomRole.GapsAndPace, true).Line);
        Assert.Equal("Jake Lee's best is a six point one five.",
            AskChain.Answer("Jake's best lap", Race(), Entries, null, RoomRole.GapsAndPace, true).Line);
    }

    [Fact]
    public void What_about_him_follows_the_last_driver_asked_about()
    {
        var where = AskChain.Answer("where's Lily", Race(), Entries, null, RoomRole.GapsAndPace, true);
        var memory = AskMemory.Of(where.Answer!, Now);
        Assert.Equal("Lily Chen is third, four tenths behind Jake Lee.",
            AskChain.Answer("what about her", Race(), Entries, memory, RoomRole.GapsAndPace, true).Line);
    }

    [Theory]
    [InlineData("Mya", "T1")]
    [InlineData("mia torres", "T1")]
    [InlineData("Jaden", "T9")]
    [InlineData("car 44", "T4")]
    [InlineData("Lilly Chen", "T3")]
    public void Names_heard_a_little_wrong_still_match_the_right_driver(string heard, string transponder)
    {
        var match = AskNames.Match(heard, Entries);
        Assert.NotNull(match);
        Assert.Equal(transponder, match!.Transponder);
    }

    [Fact]
    public void A_name_that_two_drivers_fit_is_asked_back_in_the_ear_never_said_to_the_room()
    {
        var entries = new[]
        {
            new AskEntry("T1", "Mia Torres", "7", true),
            new AskEntry("T2", "Mia Lee", "12", true),
        };
        var race = new AskRace(new[] { new AskCar("T1", "Mia Torres", 1, null, 6_000), new AskCar("T2", "Mia Lee", 2, 900, 6_100) }, TimeSpan.FromMinutes(2), null);

        var result = AskChain.Answer("where's Mia", race, entries, null, RoomRole.GapsAndPace, earReady: true);
        Assert.Equal(AskTo.Ear, result.To);
        Assert.StartsWith("Did you mean Mia", result.Line);
    }

    [Fact]
    public void A_name_nobody_has_goes_to_the_brain_and_a_vague_one_is_not_trusted()
    {
        Assert.Null(AskNames.Match("Bartholomew", Entries));
        var vague = AskNames.Match("Ja", Entries);
        Assert.True(vague is null || !vague.Trusted);
    }

    [Fact]
    public void Answers_go_to_the_room_only_when_asked_for_where_the_room_may_hear_and_never_when_asked_for_the_ear()
    {
        // WHY (3 Dec 2026, review of phase 3): "only the human by default, or
        // the room when they ask for that" - a typed check of a gap went to
        // the whole track.
        Assert.Equal(AskTo.Ear, AskChain.To(RoomRole.GapsAndPace, earReady: true, askedForEar: false, askedForRoom: false));
        Assert.Equal(AskTo.Card, AskChain.To(RoomRole.GapsAndPace, earReady: false, askedForEar: false, askedForRoom: false));
        Assert.Equal(AskTo.Room, AskChain.To(RoomRole.GapsAndPace, earReady: true, askedForEar: false, askedForRoom: true));
        Assert.Equal(AskTo.Room, AskChain.To(RoomRole.OnlyWhenAsked, earReady: true, askedForEar: false, askedForRoom: true));
        Assert.Equal(AskTo.Ear, AskChain.To(RoomRole.Silent, earReady: true, askedForEar: false, askedForRoom: true));
        Assert.Equal(AskTo.Card, AskChain.To(RoomRole.Silent, earReady: false, askedForEar: false, askedForRoom: true));
        Assert.Equal(AskTo.Ear, AskChain.To(RoomRole.GapsAndPace, earReady: true, askedForEar: true, askedForRoom: true));

        Assert.Equal(AskTo.Ear, AskChain.Answer("who's third", Race(), Entries, null, RoomRole.GapsAndPace, earReady: true).To);
        Assert.Equal(AskTo.Room, AskChain.Answer("who's third, tell the room", Race(), Entries, null, RoomRole.GapsAndPace, earReady: true).To);
        Assert.Equal(AskTo.Room, AskChain.Answer("who's third", Race(), Entries, null, RoomRole.GapsAndPace, earReady: true, thrown: true).To);
        Assert.Equal(AskTo.Ear, AskChain.Answer("who's third, out loud, just me", Race(), Entries, null, RoomRole.GapsAndPace, earReady: true).To);

        var justMe = AskChain.Answer("who's third, just me", Race(), Entries, null, RoomRole.GapsAndPace, earReady: true);
        Assert.Equal(AskTo.Ear, justMe.To);
    }

    [Fact]
    public void Failures_say_so_and_are_never_silent()
    {
        Assert.Equal(AskFailures.DidntCatchThat, AskChain.Answer("   ", Race(), Entries, null, RoomRole.GapsAndPace, true).Line);
        Assert.Equal(AskFailures.DidntCatchThat, AskChain.Answer("um, uh", Race(), Entries, null, RoomRole.GapsAndPace, true).Line);
        Assert.Equal(AskFailures.NoRaceOn, AskChain.Answer("who's third", null, Entries, null, RoomRole.GapsAndPace, true).Line);
        Assert.Equal(AskFailures.NoRaceOn, AskChain.Answer("gap to second", null, Entries, null, RoomRole.GapsAndPace, true).Line);
    }

    [Fact]
    public void Between_races_a_question_that_isnt_about_the_race_now_goes_to_the_brain()
    {
        // WHY (3 Dec 2026, review of phase 3): the guide's own example, "has
        // Tom ever beaten Sam", was answered "There's no race on" between races.
        var result = AskChain.Answer("has Mia ever beaten Jake", null, Entries, null, RoomRole.GapsAndPace, true);
        Assert.True(result.ForTheBrain);
        Assert.False(result.AskedForRoom);
        Assert.True(AskChain.Answer("has Mia ever beaten Jake, tell the room", null, Entries, null, RoomRole.GapsAndPace, true).AskedForRoom);
    }

    [Theory]
    [InlineData("how far back is Mia from the lead")]
    [InlineData("Mia's gap to the leader")]
    [InlineData("Mia's gap to first")]
    public void A_gap_question_that_names_a_driver_is_about_that_driver_not_the_place(string question)
    {
        // WHY (3 Dec 2026, review of phase 3): "lead" made the fixed answer
        // give second place's gap, whoever was asked about.
        var race = new AskRace(new[]
        {
            new AskCar("T2", "Jake Lee", 1, null, 6_000),
            new AskCar("T3", "Lily Chen", 2, 1_000, 6_100),
            new AskCar("T1", "Mia Torres", 3, 500, 6_200),
        }, TimeSpan.FromMinutes(2), null);

        var result = AskChain.Answer(question, race, Entries, null, RoomRole.GapsAndPace, earReady: true);

        Assert.Equal("Mia Torres is a second and a half behind Jake Lee.", result.Line);
    }

    [Fact]
    public void A_place_question_with_no_name_still_takes_the_fast_path()
    {
        var result = AskChain.Answer("gap to the leader", Race(), Entries, null, RoomRole.GapsAndPace, earReady: true);
        Assert.Equal(AskKind.GapBehind, result.Answer!.Kind);
        Assert.Equal(2, result.Answer.Place);
    }

    [Theory]
    [InlineData("who's in the lead", "Ian")]
    [InlineData("the gap to third", "Theo")]
    [InlineData("so who's second", "Zoe")]
    [InlineData("what's my best lap", "Mia")]
    [InlineData("how's the race going", "Grace")]
    public void Everyday_words_that_sound_like_a_name_are_not_that_name(string question, string name)
    {
        // WHY (3 Dec 2026, review of phase 3): a club with these juniors got
        // "basics only" for every question.
        Assert.False(AskNames.Mentions(question, new[] { name }));
    }

    [Theory]
    [InlineData("where's Mya", "Mia")]
    [InlineData("where's Will", "Will Hart")]
    [InlineData("how's Jayden doing", "Jaden")]
    public void A_name_said_or_misheard_is_still_a_name(string question, string name) =>
        Assert.True(AskNames.Mentions(question, new[] { name }));

    [Fact]
    public void A_brain_answer_goes_private_when_the_order_has_moved_since_asking()
    {
        var asked = Race();
        Assert.False(AskChain.OrderMoved(asked, Race()));
        var swapped = asked with { Order = asked.Order.Select(c => c.Place switch { 1 => c with { Place = 2 }, 2 => c with { Place = 1 }, _ => c }).OrderBy(c => c.Place).ToList() };
        Assert.True(AskChain.OrderMoved(asked, swapped));
        Assert.True(AskChain.OrderMoved(asked, null));
        Assert.False(AskChain.OrderMoved(new AskRace(Array.Empty<AskCar>(), null, null), null));
    }

    [Fact]
    public void Laps_and_time_at_nought_say_the_race_is_done_not_that_it_has_a_lap_left()
    {
        // WHY (3 Dec 2026, review of phase 3): no laps left said "Last lap."
        // after the leader had finished, and a clock at nought said "Under
        // ten seconds left."
        Assert.Equal("The leader's finished.", AskShortcuts.Answer("laps left", Race() with { TimeLeft = null, LapsLeft = 0 })?.Line);
        Assert.Equal("Time's up.", AskShortcuts.Answer("time left", Race() with { TimeLeft = TimeSpan.Zero })?.Line);
        Assert.Equal("Under ten seconds left.", AskShortcuts.Answer("time left", Race() with { TimeLeft = TimeSpan.FromSeconds(4) })?.Line);
    }

    [Theory]
    [InlineData("Tim", "Tom")]
    [InlineData("Lily", "Lola")]
    [InlineData("Jake", "Jack")]
    public void Names_that_differ_by_a_vowel_or_a_letter_do_not_sound_alike(string a, string b)
    {
        // WHY (2 Dec 2026, lookback of the draft): the first sound key dropped
        // the vowels, so Tim and Tom matched and the room could be told about
        // the wrong driver.
        Assert.NotEqual(AskNames.Sound(a.ToLowerInvariant()), AskNames.Sound(b.ToLowerInvariant()));
    }

    [Theory]
    [InlineData("mia", "mya")]
    [InlineData("jaden", "jayden")]
    [InlineData("kyle", "kile")]
    public void Spellings_of_one_name_still_sound_alike(string a, string b) =>
        Assert.Equal(AskNames.Sound(a), AskNames.Sound(b));

    [Fact]
    public void Tim_asked_about_with_Tom_racing_is_never_said_to_the_room_as_Tom()
    {
        var race = new AskRace(new[] { new AskCar("A", "Tom Hart", 1, null, 6_000), new AskCar("B", "Mia Torres", 2, 800, 6_100) }, TimeSpan.FromMinutes(2), null);
        var entries = new[] { new AskEntry("A", "Tom Hart", null, true), new AskEntry("B", "Mia Torres", null, true) };

        var result = AskChain.Answer("where's Tim", race, entries, null, RoomRole.GapsAndPace, earReady: true);

        Assert.NotEqual(AskTo.Room, result.To);
    }

    [Theory]
    [InlineData(true, true, 0, true)]
    [InlineData(false, false, 0, true)]
    [InlineData(false, true, 1, true)]
    [InlineData(false, true, 0, false)]
    public void An_answer_is_kept_from_the_room_by_Quiet_the_booth_rules_or_an_unchecked_name(bool quiet, bool allowed, int unchecked_, bool kept) =>
        Assert.Equal(kept, AskChain.KeptFromTheRoom(quiet, allowed, unchecked_));

    [Fact]
    public void Asking_between_races_says_so_on_the_card_and_nothing_to_the_room()
    {
        var said = new List<string>();
        var result = StaThread.Run(() =>
        {
            var profiles = ProfileStore.Load();
            using var announcer = new AnnouncerControl(
                new RaceTiming(new RaceControlSession()),
                profiles,
                SessionHistoryStore.FromSessions(new List<SessionRecord>()),
                DayScheduleStore.Load(),
                new AnnouncementService(profiles, VoiceSettingsStore.Load(), SoundEffectsStore.Load()),
                commentary: null,
                settings: new AppSettings(),
                undo: new UndoService())
            {
                NextRaces = () => new[] { new UpcomingRace("Heat 4", new[] { "Jake", "Mia" }, OnTrack: false) },
                SayToRoom = line => { said.Add(line); return true; },
            };

            announcer.RefreshBooth();
            return announcer.AskAsync("who's third").GetAwaiter().GetResult();
        }, TimeSpan.FromMinutes(2), () => "asking between races");

        Assert.Equal(AskFailures.NoRaceOn, result.Line);
        Assert.Equal(AskTo.Card, result.To);
        Assert.Empty(said);
    }
}
