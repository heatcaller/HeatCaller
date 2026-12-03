using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// Asking HeatCaller a question the fixed answers don't cover (co-announcer
/// plan, phase 3 step 3).
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): the relay's model only picks lookups; this PC
/// works out every figure; and a line with a figure or a name the lookups
/// didn't find never reaches the room. These pin each of those, and that a
/// relay that is off, down or slow is said plainly rather than guessed past.
/// </remarks>
public class AskBrainTests
{
    private static readonly AskRace Race = new(
        new[]
        {
            new AskCar("t1", "Jake Lee", 1, null, 14_210),
            new AskCar("t2", "Mia Torres", 2, 1_500, 14_330),
            new AskCar("t3", "Lily Chen", 3, 2_300, 14_900),
            new AskCar("t4", "Tom Hart", 4, null, null),
        },
        TimeSpan.FromSeconds(95),
        null);

    private static readonly AskEntry[] Entries =
    {
        new("t1", "Jake Lee", null, true),
        new("t2", "Mia Torres", null, true),
        new("t3", "Lily Chen", null, true),
        new("t4", "Tom Hart", null, true),
        new("t5", "Sam Ray", null, false),
    };

    private static readonly IReadOnlyList<SessionRecord> NoHistory = Array.Empty<SessionRecord>();

    private static Func<string, IReadOnlyList<string>, CancellationToken, Task<AskPicked>> Picks(params AskPick[] picks) =>
        (_, _, _) => Task.FromResult(new AskPicked(AskPickOutcome.Picks, picks));

    private static Func<string, IReadOnlyList<string>, CancellationToken, Task<AskPicked>> Says(AskPickOutcome outcome) =>
        (_, _, _) => Task.FromResult(AskPicked.Of(outcome));

    private static Func<string, string, CancellationToken, Task<string?>> Writes(string? line, List<string>? seen = null) =>
        (_, user, _) =>
        {
            seen?.Add(user);
            return Task.FromResult(line);
        };

    private static AskBrainAnswer Ask(
        Func<string, IReadOnlyList<string>, CancellationToken, Task<AskPicked>> pick,
        Func<string, string, CancellationToken, Task<string?>> write,
        IReadOnlyList<SessionRecord>? history = null) =>
        AskBrain.AnswerAsync("how far back is Mia", Race, Entries, history ?? NoHistory, pick, write, CancellationToken.None)
            .GetAwaiter().GetResult();

    private static SessionRecord Finished(int day, params string[] order) => new()
    {
        SessionType = RaceSessionType.Race,
        StartedAtUtc = new DateTime(2026, 11, day, 20, 0, 0, DateTimeKind.Utc),
        TrackLayoutName = "Club layout",
        Results = order.Select((t, i) => new SessionResultEntry { Position = i + 1, Transponder = t }).ToList(),
    };

    // ---- What the relay said ---------------------------------------------

    [Fact]
    public void A_relay_with_no_brain_on_the_plan_answers_the_basics_only()
    {
        var answer = Ask(Says(AskPickOutcome.NotOn), Writes("never asked"));

        Assert.True(answer.Failed);
        Assert.Equal(AskFailures.BasicsOffline, answer.Line);
    }

    [Fact]
    public void A_relay_that_fails_or_throws_says_it_can_not_be_reached()
    {
        Assert.Equal(AskFailures.CantReachTheVoiceService, Ask(Says(AskPickOutcome.Failed), Writes("x")).Line);
        Assert.Equal(AskFailures.CantReachTheVoiceService, Ask((_, _, _) => throw new HttpRequestException("down"), Writes("x")).Line);
    }

    [Fact]
    public void A_question_no_lookup_answers_is_I_do_not_know_that_one()
    {
        var answer = Ask(Says(AskPickOutcome.CantAnswer), Writes("never asked"));

        Assert.True(answer.Failed);
        Assert.Equal(AskFailures.DontKnowThat, answer.Line);
    }

    [Fact]
    public void A_first_leg_slower_than_its_limit_is_cut_short_not_waited_for()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var answer = Ask(async (_, _, ct) => { await Task.Delay(Timeout.Infinite, ct); return AskPicked.Of(AskPickOutcome.Picks); }, Writes("x"));

        Assert.Equal(AskFailures.CantReachTheVoiceService, answer.Line);
        Assert.True(watch.Elapsed < AskBrain.LegLimit + TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void The_names_sent_are_tonights_drivers_and_nothing_about_the_race()
    {
        IReadOnlyList<string>? sent = null;
        Ask((_, names, _) => { sent = names; return Task.FromResult(AskPicked.Of(AskPickOutcome.CantAnswer)); }, Writes("x"));

        Assert.Equal(new[] { "Jake Lee", "Mia Torres", "Lily Chen", "Tom Hart", "Sam Ray" }, sent);
    }

    // ---- The line and its checks -------------------------------------------

    [Fact]
    public void A_line_whose_figures_are_all_in_the_facts_may_go_to_the_room()
    {
        var seen = new List<string>();
        var answer = Ask(Picks(new AskPick("where_is", "Mia Torres")), Writes("Mia Torres is 2nd, 1.5 seconds behind Jake Lee.", seen));

        Assert.False(answer.Failed);
        Assert.True(answer.RoomSafe);
        Assert.Contains("1.5 seconds behind Jake Lee", Assert.Single(seen));
    }

    [Fact]
    public void A_line_with_a_figure_the_lookups_did_not_find_stays_out_of_the_room()
    {
        var answer = Ask(Picks(new AskPick("where_is", "Mia Torres")), Writes("Mia Torres is 2nd, 3.8 seconds behind Jake Lee."));

        Assert.False(answer.Failed);
        Assert.False(answer.RoomSafe);
    }

    [Fact]
    public void A_line_naming_a_driver_the_lookups_did_not_find_stays_out_of_the_room()
    {
        var answer = Ask(Picks(new AskPick("where_is", "Mia Torres")), Writes("Mia Torres is 2nd, chasing Lily Chen."));

        Assert.False(answer.RoomSafe);
        Assert.Equal("Lily Chen", AskBrain.UnknownName("Mia is chasing Lily.", "Mia Torres is 2nd.", Entries.Select(e => e.Name)));
    }

    [Fact]
    public void A_model_that_says_it_does_not_know_is_I_do_not_know_that_one()
    {
        Assert.Equal(AskFailures.DontKnowThat, Ask(Picks(new AskPick("race_state")), Writes("I don't know that one.")).Line);
    }

    [Fact]
    public void A_second_leg_that_writes_nothing_says_it_can_not_be_reached()
    {
        Assert.Equal(AskFailures.CantReachTheVoiceService, Ask(Picks(new AskPick("race_state")), Writes(null)).Line);
    }

    // ---- The lookups ------------------------------------------------------

    [Fact]
    public void Where_is_gives_the_place_and_the_gap_to_the_car_ahead()
    {
        var facts = AskBrain.Facts(new[] { new AskPick("where_is", "Mia Torres") }, Race, Entries, NoHistory);

        Assert.StartsWith("Mia Torres is 2nd, 1.5 seconds behind Jake Lee", facts);
    }

    [Fact]
    public void The_gap_between_two_drivers_adds_up_the_cars_between_them()
    {
        var facts = AskBrain.Facts(new[] { new AskPick("gap_between", "Lily Chen", "Jake Lee") }, Race, Entries, NoHistory);

        Assert.StartsWith("Lily Chen (3rd) is 3.8 seconds behind Jake Lee (1st)", facts);
    }

    [Fact]
    public void A_driver_a_lap_or_more_down_is_said_as_that_not_as_a_gap()
    {
        var facts = AskBrain.Facts(new[] { new AskPick("gap_between", "Jake Lee", "Tom Hart") }, Race, Entries, NoHistory);

        Assert.Equal("Tom Hart is a lap or more behind Jake Lee.", facts);
    }

    [Fact]
    public void Who_is_at_a_place_nobody_holds_says_how_many_cars_there_are()
    {
        var facts = AskBrain.Facts(new[] { new AskPick("who_is_at", Place: 9) }, Race, Entries, NoHistory);

        Assert.Equal("Nobody is in place 9; there are 4 cars.", facts);
    }

    [Fact]
    public void The_race_as_a_whole_gives_the_leader_the_time_left_and_the_fastest_lap()
    {
        var facts = AskBrain.Facts(new[] { new AskPick("race_state") }, Race, Entries, NoHistory);

        Assert.Contains("Jake Lee leads.", facts);
        Assert.Contains("Time left: 1 minutes 35 seconds.", facts);
        Assert.Contains("Fastest lap so far: Jake Lee, 14.210 seconds", facts);
    }

    [Fact]
    public void A_head_to_head_counts_the_clubs_saved_races_with_both_in()
    {
        var history = new[]
        {
            Finished(1, "t2", "t1"),
            Finished(8, "t1", "t2"),
            Finished(15, "t2", "t3", "t1"),
            Finished(22, "t3", "t5"),
        };

        var facts = AskBrain.Facts(new[] { new AskPick("head_to_head", "Mia Torres", "Jake Lee") }, Race, Entries, history);

        Assert.Equal("Mia Torres and Jake Lee have raced each other 3 times; Mia Torres finished ahead 2 times and Jake Lee 1 times.", facts);
    }

    [Fact]
    public void A_lookup_about_a_driver_not_in_the_race_says_so_and_never_guesses()
    {
        var facts = AskBrain.Facts(new[] { new AskPick("where_is", "Sam Ray"), new AskPick("best_lap", "Sam Ray") }, Race, Entries, NoHistory);

        Assert.Equal("Sam Ray isn't in the race on track.", facts);
    }

    // ---- Juniors ------------------------------------------------------------

    [Fact]
    public void With_juniors_kept_on_this_PC_no_junior_name_is_sent()
    {
        var (race, entries) = AskBrain.WithoutJuniors(Race, Entries, t => t == "t2");

        Assert.DoesNotContain(entries, e => e.Name == "Mia Torres");
        Assert.Equal(AskBrain.JuniorStandIn, race.Order[1].Name);
        Assert.Equal(2, race.Order[1].Place);
        Assert.DoesNotContain("Mia", AskBrain.Facts(new[] { new AskPick("race_state"), new AskPick("where_is", "Lily Chen") }, race, entries, NoHistory));
    }

    [Theory]
    [InlineData("how far back is Mia", true)]
    [InlineData("where's mia torres", true)]
    [InlineData("where's Jake", false)]
    [InlineData("how's Miami going", false)]
    public void A_question_naming_a_junior_is_told_apart_by_whole_words(string question, bool names) =>
        Assert.Equal(names, AskBrain.NamesAJunior(question, new[] { "Mia Torres" }));

    // ---- Reading the relay ------------------------------------------------

    [Fact]
    public void The_relays_picks_are_read_with_their_drivers_and_places()
    {
        var picked = RelayCommentaryClient.ReadAskAnswer(200, """{"ok":true,"picks":[{"tool":"gap_between","args":{"driver_a":"Mia Torres","driver_b":"Jake Lee"}},{"tool":"who_is_at","args":{"place":3}}]}""");

        Assert.Equal(AskPickOutcome.Picks, picked.Outcome);
        Assert.Equal(new AskPick("gap_between", "Mia Torres", "Jake Lee"), picked.Picks[0]);
        Assert.Equal(new AskPick("who_is_at", Place: 3), picked.Picks[1]);
    }

    [Theory]
    [InlineData(200, """{"ok":true,"picks":[],"cantAnswer":true}""", "CantAnswer")]
    [InlineData(403, """{"ok":false,"refusal":"not-included"}""", "NotOn")]
    [InlineData(503, """{"ok":false,"refusal":"off"}""", "NotOn")]
    [InlineData(429, """{"ok":false,"refusal":"busy"}""", "Busy")]
    [InlineData(429, """{"ok":false,"refusal":"allowance"}""", "MonthSpent")]
    [InlineData(429, """{"ok":false,"refusal":"day-cap"}""", "DaySpent")]
    [InlineData(502, """{"ok":false,"refusal":"upstream"}""", "Failed")]
    [InlineData(500, "upstream", "Failed")]
    [InlineData(200, """{"ok":true}""", "Failed")]
    [InlineData(200, """{"ok":true,"picks":[{"tool":"where_is"}]}""", "Failed")]
    [InlineData(200, "[1,2]", "Failed")]
    public void Anything_else_from_the_relay_is_read_plainly_and_never_as_a_pick(int status, string body, string outcome) =>
        Assert.Equal(Enum.Parse<AskPickOutcome>(outcome), RelayCommentaryClient.ReadAskAnswer(status, body).Outcome);
}

/// <summary>
/// The review of phase 3 (2 Dec 2026): what slipped past the first tests.
/// </summary>
/// <remarks>
/// WHY: a misheard junior's name went to the relay as heard; the stand-in
/// for a junior could reach the room; a spent month was said as "can't
/// reach"; and a short right answer without a full stop came back from
/// the relay as nothing. Run alone: they swap the relay client's HTTP.
/// </remarks>
[Collection(AskBrainReviewTests.Name)]
public sealed class AskBrainReviewTests : IDisposable
{
    public const string Name = "Ask brain relay";

    private readonly TempAppData _data = new();
    private readonly HttpClient _realHttp = RelayCommentaryClient.Http;

    public void Dispose()
    {
        RelayCommentaryClient.Http = _realHttp;
        _data.Dispose();
    }

    private sealed class FakeRelay(string body) : HttpMessageHandler
    {
        public readonly List<string> Paths = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
                RequestMessage = request,
            });
        }
    }

    private static RelayCommentaryClient Client() => new(new AppSettings
    {
        RelayBaseUrl = "http://localhost:8787",
        RelayClub = "testclub",
        RelayToken = "club-token",
    });

    [Theory]
    [InlineData("Mia leads")]
    [InlineData("Mia leads.")]
    public async Task A_short_answer_comes_back_from_the_relay_with_or_without_a_full_stop(string written)
    {
        var relay = new FakeRelay($$"""{"ok":true,"text":"{{written}}","used":3,"allowance":400}""");
        RelayCommentaryClient.Http = new HttpClient(relay);

        var line = await Client().WriteAnswerAsync(AskBrain.AnswerRules, "Question: who leads\n<facts>\nMia Torres leads.\n</facts>", CancellationToken.None);

        Assert.Equal(written, line);
        Assert.Equal("/api/v1/c/testclub/brain/write", Assert.Single(relay.Paths));
    }

    [Fact]
    public async Task Talkback_and_asking_go_to_their_own_relay_routes()
    {
        var relay = new FakeRelay("""{"ok":true,"token":"sutkn_abc12345","model":"scribe_v2_realtime","picks":[],"cantAnswer":true}""");
        RelayCommentaryClient.Http = new HttpClient(relay);

        Assert.Equal(("sutkn_abc12345", "scribe_v2_realtime"), await Client().ListenTokenAsync(CancellationToken.None));
        Assert.Equal(AskPickOutcome.CantAnswer, (await Client().AskPicksAsync("who leads", new[] { "Mia" }, CancellationToken.None)).Outcome);
        Assert.Equal(new[] { "/api/v1/c/testclub/brain/listen", "/api/v1/c/testclub/brain/ask" }, relay.Paths);
    }

    [Fact]
    public void A_spent_month_is_said_as_that_not_as_unreachable()
    {
        var answer = AskBrain.AnswerAsync(
            "who's quickest", new AskRace(Array.Empty<AskCar>(), null, null), new[] { new AskEntry("t1", "Mia", null, true) }, Array.Empty<SessionRecord>(),
            (_, _, _) => Task.FromResult(AskPicked.Of(AskPickOutcome.MonthSpent)),
            (_, _, _) => Task.FromResult<string?>("never asked"),
            CancellationToken.None).GetAwaiter().GetResult();

        Assert.Equal(AskFailures.MonthUsedUp, answer.Line);
    }

    [Fact]
    public void A_line_naming_the_junior_stand_in_stays_out_of_the_room()
    {
        var race = new AskRace(new[] { new AskCar("t1", AskBrain.JuniorStandIn, 1, null, 14_000), new AskCar("t2", "Sam Ray", 2, 900, 14_100) }, null, null);
        var answer = AskBrain.AnswerAsync(
            "who leads", race, new[] { new AskEntry("t2", "Sam Ray", null, true) }, Array.Empty<SessionRecord>(),
            (_, _, _) => Task.FromResult(new AskPicked(AskPickOutcome.Picks, new[] { new AskPick("race_state") })),
            (_, _, _) => Task.FromResult<string?>("A junior driver leads."),
            CancellationToken.None).GetAwaiter().GetResult();

        Assert.False(answer.Failed);
        Assert.False(answer.RoomSafe);
    }

    [Theory]
    [InlineData("where's Mya", true)]
    [InlineData("how far back is torez", true)]
    [InlineData("where's Jake", false)]
    [InlineData("how's Miami going", false)]
    public void A_misheard_junior_name_still_counts_as_naming_them(string question, bool names) =>
        Assert.Equal(names, AskBrain.NamesAJunior(question, new[] { "Mia Torres" }));
}

[CollectionDefinition(AskBrainReviewTests.Name, DisableParallelization = true)]
public sealed class AskBrainReviewCollection
{
}

/// <summary>
/// The build lookback of phases 3 and 3b (3 Dec 2026): failures said as
/// what they are, and a busy relay tried once more.
/// </summary>
public class AskBrainLookbackTests
{
    private static readonly AskRace Race = new(
        new[] { new AskCar("t1", "Jake Lee", 1, null, 14_210), new AskCar("t2", "Mia Torres", 2, 1_500, 14_330) },
        TimeSpan.FromSeconds(95),
        null);

    private static readonly AskEntry[] Entries = { new("t1", "Jake Lee", null, true), new("t2", "Mia Torres", null, true) };

    private static AskBrainAnswer Ask(
        string question,
        AskRace race,
        IReadOnlyList<AskEntry> entries,
        Func<string, IReadOnlyList<string>, CancellationToken, Task<AskPicked>> pick,
        Func<string, string, CancellationToken, Task<string?>> write,
        Func<bool>? monthSpent = null) =>
        AskBrain.AnswerAsync(question, race, entries, Array.Empty<SessionRecord>(), pick, write, CancellationToken.None, monthSpent)
            .GetAwaiter().GetResult();

    private static Task<AskPicked> WhereIsMia() =>
        Task.FromResult(new AskPicked(AskPickOutcome.Picks, new[] { new AskPick("where_is", "Mia Torres") }));

    [Fact]
    public void A_busy_relay_is_asked_once_more_before_saying_it_cant_be_reached()
    {
        // WHY: asks shared the relay's two slots with lines being written, so
        // a question during a recap came back "can't reach the voice service".
        int asked = 0;
        var answer = Ask("where's Mia", Race, Entries,
            (_, _, _) => ++asked == 1 ? Task.FromResult(AskPicked.Of(AskPickOutcome.Busy)) : WhereIsMia(),
            (_, _, _) => Task.FromResult<string?>("Mia Torres is 2nd."));

        Assert.Equal(2, asked);
        Assert.False(answer.Failed);
    }

    [Fact]
    public void A_relay_busy_twice_says_it_cant_be_reached()
    {
        var answer = Ask("where's Mia", Race, Entries,
            (_, _, _) => Task.FromResult(AskPicked.Of(AskPickOutcome.Busy)),
            (_, _, _) => Task.FromResult<string?>("never"));

        Assert.Equal(AskFailures.CantReachTheVoiceService, answer.Line);
    }

    [Fact]
    public void A_race_of_juniors_only_with_their_names_kept_here_says_so_rather_than_cant_reach()
    {
        // WHY: with every car a junior, no names were left to send, the relay
        // refused the question, and the human was told "can't reach".
        var juniors = new AskRace(new[] { new AskCar("t1", AskBrain.JuniorStandIn, 1, null, 14_000) }, null, null);
        var answer = Ask("who's been quickest tonight", juniors, Array.Empty<AskEntry>(),
            (_, _, _) => throw new InvalidOperationException("never asked"),
            (_, _, _) => Task.FromResult<string?>("never"));

        Assert.Equal(AskFailures.JuniorsStayHere, answer.Line);
    }

    [Fact]
    public void A_question_too_long_for_the_relay_is_said_to_be_too_long()
    {
        var answer = Ask(new string('a', AskBrain.MaxQuestionChars + 1), Race, Entries,
            (_, _, _) => throw new InvalidOperationException("never asked"),
            (_, _, _) => Task.FromResult<string?>("never"));

        Assert.Equal(AskFailures.TooLong, answer.Line);
    }

    [Fact]
    public void The_month_running_out_between_the_legs_is_said_as_that()
    {
        var answer = Ask("where's Mia", Race, Entries, (_, _, _) => WhereIsMia(), (_, _, _) => Task.FromResult<string?>(null), () => true);
        Assert.Equal(AskFailures.MonthUsedUp, answer.Line);
    }

    [Fact]
    public void A_day_of_questions_used_up_is_said_as_that()
    {
        var answer = Ask("where's Mia", Race, Entries, (_, _, _) => Task.FromResult(AskPicked.Of(AskPickOutcome.DaySpent)), (_, _, _) => Task.FromResult<string?>("never"));
        Assert.Equal(AskFailures.DayUsedUp, answer.Line);
    }

    [Fact]
    public void I_dont_know_with_a_curly_apostrophe_is_still_I_dont_know()
    {
        var answer = Ask("where's Mia", Race, Entries, (_, _, _) => WhereIsMia(), (_, _, _) => Task.FromResult<string?>("I don’t know that one."));
        Assert.Equal(AskFailures.DontKnowThat, answer.Line);
    }
}
