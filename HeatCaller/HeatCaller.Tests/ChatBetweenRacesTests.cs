namespace HeatCaller.Tests;

/// <summary>
/// Co-announcer plan phase 4: chatting with HeatCaller between races, the
/// lookups it asks, follow-ups, and the earpiece that can be stopped.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, Asher: "when done planning perform a lookback, then
/// build"): every rule the revised plan sets is pinned here - when a chat
/// may start and why it ends, what a turn is, that only questions are asked,
/// and that a chat answer never reaches the room.
/// </remarks>
public class ChatBetweenRacesTests
{
    private const int Rate = MicResampler.Rate;

    // --- ChatRules: when a chat may start -------------------------------

    [Fact]
    public void A_chat_starts_between_races_with_a_headset_Silero_and_an_earpiece() =>
        Assert.Null(ChatRules.WhyNot(BoothPhase.BetweenRaces, racing: false, MicMode.Headset, micListening: true, hearsWithSilero: true, earpieceOk: true, quiet: false, youTakeIt: false));

    [Theory]
    [InlineData(BoothPhase.CallUp, false, MicMode.Headset, true, true, true, false, false, ChatRules.OnlyBetweenRaces)]
    [InlineData(BoothPhase.BetweenRaces, true, MicMode.Headset, true, true, true, false, false, ChatRules.OnlyBetweenRaces)]
    [InlineData(BoothPhase.BetweenRaces, false, MicMode.Off, false, true, true, false, false, ChatRules.PickAMic)]
    [InlineData(BoothPhase.BetweenRaces, false, MicMode.Headset, false, true, true, false, false, ChatRules.PickAMic)]
    [InlineData(BoothPhase.BetweenRaces, false, MicMode.MixerAux, true, true, true, false, false, ChatRules.HeadsetOnly)]
    [InlineData(BoothPhase.BetweenRaces, false, MicMode.MainMix, true, true, true, false, false, ChatRules.HeadsetOnly)]
    [InlineData(BoothPhase.BetweenRaces, false, MicMode.Headset, true, false, true, false, false, ChatRules.NeedsSilero)]
    [InlineData(BoothPhase.BetweenRaces, false, MicMode.Headset, true, true, false, false, false, ChatRules.PickAnEarpiece)]
    [InlineData(BoothPhase.BetweenRaces, false, MicMode.Headset, true, true, true, true, false, ChatRules.QuietIsOn)]
    [InlineData(BoothPhase.BetweenRaces, false, MicMode.Headset, true, true, true, false, true, ChatRules.YouTakeItIsOn)]
    public void A_chat_that_cant_start_says_why(BoothPhase phase, bool racing, MicMode mode, bool listening, bool silero, bool ear, bool quiet, bool takeIt, string why) =>
        Assert.Equal(why, ChatRules.WhyNot(phase, racing, mode, listening, silero, ear, quiet, takeIt));

    // --- ChatRules: when a chat ends -------------------------------------

    private static string? End(
        BoothPhase phase = BoothPhase.BetweenRaces, bool racing = false, double quietSeconds = 1, double lastedSeconds = 10,
        bool quiet = false, bool takeIt = false, bool listening = true, bool silero = true, MicMode mode = MicMode.Headset,
        bool ear = true, int dropped = 0, int asked = 0) =>
        ChatRules.WhyEnd(phase, racing, TimeSpan.FromSeconds(quietSeconds), TimeSpan.FromSeconds(lastedSeconds), quiet, takeIt, listening, silero, mode, ear, dropped, asked);

    [Fact]
    public void A_chat_goes_on_while_nothing_ends_it() => Assert.Null(End());

    [Fact]
    public void Every_way_a_chat_ends_says_why()
    {
        Assert.Equal(ChatRules.EndedQuiet, End(quietSeconds: 30));
        Assert.Null(End(quietSeconds: 29));
        Assert.Equal(ChatRules.EndedRaceComing, End(phase: BoothPhase.CallUp));
        Assert.Equal(ChatRules.EndedRaceComing, End(racing: true));
        Assert.Equal(ChatRules.EndedQuietPressed, End(quiet: true));
        Assert.Equal(ChatRules.EndedYouTakeIt, End(takeIt: true));
        Assert.Equal(ChatRules.EndedMicGone, End(listening: false));
        Assert.Equal(ChatRules.EndedSileroStopped, End(silero: false));
        Assert.Equal(ChatRules.EndedMicGone, End(mode: MicMode.MixerAux));
        Assert.Equal(ChatRules.EndedEarGone, End(ear: false));
        Assert.Equal(ChatRules.EndedNotQuestions, End(dropped: 4));
        Assert.Null(End(dropped: 3));
        Assert.Equal(ChatRules.EndedMostQuestions, End(asked: 20));
        Assert.Equal(ChatRules.EndedLongest, End(lastedSeconds: 300));
    }

    // --- Only questions are asked ---------------------------------------

    [Theory]
    [InlineData("who's on pole for the next one")]
    [InlineData("and second?")]
    [InlineData("Mia's best lap tonight?")]
    [InlineData("has he ever beaten Tom")]
    [InlineData("how did Jake do tonight")]
    public void Words_that_sound_like_a_question_are_asked(string words) =>
        Assert.True(ChatRules.LooksLikeAQuestion(words));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("what")]
    [InlineData("marshal to turn three please")]
    [InlineData("the A main is up next, drivers to the stand")]
    [InlineData("in first place Mia Torres")]
    public void Words_that_arent_a_question_are_dropped(string? words) =>
        Assert.False(ChatRules.LooksLikeAQuestion(words));

    // --- ChatTurns: what a turn is --------------------------------------

    private static ChatTurn? Feed(ChatTurns turns, double seconds, bool talking, ref DateTime now)
    {
        ChatTurn? done = null;
        var frame = new float[Rate / 50];
        for (int i = 0; i < seconds * 50; i++)
        {
            now = now.AddMilliseconds(20);
            done = turns.Add(frame, talking, now) ?? done;
        }

        return done;
    }

    [Fact]
    public void A_pause_of_0_8_seconds_ends_a_turn()
    {
        var turns = new ChatTurns();
        var now = new DateTime(2026, 12, 3, 20, 0, 0, DateTimeKind.Utc);
        Assert.Null(Feed(turns, 1.5, talking: true, ref now));
        Assert.Null(Feed(turns, 0.6, talking: false, ref now));
        var turn = Feed(turns, 0.3, talking: false, ref now);
        Assert.NotNull(turn);
        Assert.True(turn!.Samples.Length >= 1.5 * Rate);
    }

    [Fact]
    public void A_cough_is_no_turn()
    {
        var turns = new ChatTurns();
        var now = DateTime.UtcNow;
        Feed(turns, 0.3, talking: true, ref now);
        Assert.Null(Feed(turns, 1, talking: false, ref now));
    }

    [Fact]
    public void Talk_over_ten_seconds_is_dropped_not_cut_and_the_next_turn_is_heard()
    {
        var turns = new ChatTurns();
        var now = DateTime.UtcNow;
        Assert.Null(Feed(turns, 11, talking: true, ref now));
        Assert.Null(Feed(turns, 1, talking: false, ref now));

        Feed(turns, 1, talking: true, ref now);
        Assert.NotNull(Feed(turns, 1, talking: false, ref now));
    }

    [Fact]
    public void A_short_question_is_padded_to_a_second_for_Whisper()
    {
        var turns = new ChatTurns();
        var now = DateTime.UtcNow;
        Feed(turns, 0.5, talking: true, ref now);
        var turn = Feed(turns, 0.9, talking: false, ref now);
        Assert.True(turn!.Samples.Length >= Rate);
    }

    // --- ChatSession: hearing and asking --------------------------------

    private sealed class SessionRig
    {
        public DateTime Now = new(2026, 12, 3, 20, 0, 0, DateTimeKind.Utc);
        public readonly List<string> Asked = new();
        public readonly Queue<WhisperHeard> WhisperSays = new();
        public string? WindowsSays = "who won the last race";
        public int WindowsAsked;
        public bool EarBusy;
        public TimeSpan WhisperTakes = TimeSpan.Zero;
        public TaskCompletionSource? HoldAsk;
        public ChatSession Session { get; }

        public SessionRig(TimeSpan? slowAfter = null)
        {
            Session = new ChatSession(
                async (_, _, cancel) =>
                {
                    if (WhisperTakes > TimeSpan.Zero)
                    {
                        await Task.Delay(WhisperTakes, cancel);
                    }

                    lock (WhisperSays)
                    {
                        return WhisperSays.Count > 0 ? WhisperSays.Dequeue() : new WhisperHeard("who's on pole", true);
                    }
                },
                (_, _) =>
                {
                    Interlocked.Increment(ref WindowsAsked);
                    return WindowsSays;
                },
                async words =>
                {
                    lock (Asked)
                    {
                        Asked.Add(words);
                    }

                    if (HoldAsk is { } hold)
                    {
                        await hold.Task;
                    }
                },
                () => EarBusy,
                () => Now)
            {
                SlowAfter = slowAfter ?? ChatSession.SlowRun,
            };
        }

        public void Say(double seconds = 1, bool pauseAfter = true)
        {
            var frame = new float[Rate / 50];
            for (int i = 0; i < seconds * 50; i++)
            {
                Now = Now.AddMilliseconds(20);
                Session.Feed(frame, Rate, talking: true);
            }

            if (pauseAfter)
            {
                for (int i = 0; i < 50; i++)
                {
                    Now = Now.AddMilliseconds(20);
                    Session.Feed(frame, Rate, talking: false);
                }
            }
        }

        public int AskedCount
        {
            get
            {
                lock (Asked)
                {
                    return Asked.Count;
                }
            }
        }

        public void WaitFor(Func<bool> done)
        {
            var until = DateTime.UtcNow.AddSeconds(10);
            while (!done() && DateTime.UtcNow < until)
            {
                Thread.Sleep(10);
            }

            Assert.True(done(), "timed out");
        }
    }

    [Fact]
    public void A_question_said_and_paused_is_heard_by_Whisper_and_asked()
    {
        var rig = new SessionRig();
        rig.WhisperSays.Enqueue(new WhisperHeard(" Who's on pole for the next one? ", true));
        rig.Say();
        rig.WaitFor(() => rig.AskedCount == 1);

        Assert.Equal("Who's on pole for the next one?", rig.Asked[0]);
        Assert.Equal(0, rig.WindowsAsked);
        Assert.Equal(1, rig.Session.Asked);
    }

    [Fact]
    public void Something_that_isnt_a_question_is_dropped_and_counted()
    {
        var rig = new SessionRig();
        rig.WhisperSays.Enqueue(new WhisperHeard("marshal to turn three please", true));
        rig.Say();
        rig.WaitFor(() => rig.Session.DroppedInARow == 1);

        Assert.Equal(0, rig.AskedCount);

        rig.WhisperSays.Enqueue(new WhisperHeard("who won that one", true));
        rig.Say();
        rig.WaitFor(() => rig.AskedCount == 1);
        Assert.Equal(0, rig.Session.DroppedInARow);
    }

    [Fact]
    public void Windows_hears_a_turn_only_when_Whisper_couldnt_listen()
    {
        var rig = new SessionRig();
        rig.WhisperSays.Enqueue(WhisperHeard.DidNotRun);
        rig.Say();
        rig.WaitFor(() => rig.AskedCount == 1);

        Assert.Equal(1, rig.WindowsAsked);
        Assert.Equal("who won the last race", rig.Asked[0]);

        // Whisper ran and heard nothing: that's nothing heard, not a reason to ask Windows.
        rig.WhisperSays.Enqueue(new WhisperHeard(null, true));
        rig.Say();
        rig.WaitFor(() => rig.Session.DroppedInARow == 1);
        Assert.Equal(1, rig.WindowsAsked);
    }

    [Fact]
    public void Whisper_slow_twice_moves_the_rest_of_the_chat_to_Windows()
    {
        var rig = new SessionRig(slowAfter: TimeSpan.FromMilliseconds(50)) { WhisperTakes = TimeSpan.FromMilliseconds(120) };
        string? note = null;
        rig.Session.Note += n => note = n;

        rig.Say();
        rig.WaitFor(() => rig.AskedCount == 1);
        Assert.False(rig.Session.OnWindows);

        rig.Say();
        rig.WaitFor(() => rig.AskedCount == 2);
        Assert.True(rig.Session.OnWindows);
        Assert.NotNull(note);

        rig.Say();
        rig.WaitFor(() => rig.AskedCount == 3);
        Assert.Equal(1, rig.WindowsAsked);
    }

    [Fact]
    public void A_turn_heard_while_one_is_answered_waits_and_a_third_replaces_the_second()
    {
        var rig = new SessionRig { HoldAsk = new TaskCompletionSource() };
        rig.WhisperSays.Enqueue(new WhisperHeard("who's first", true));
        rig.WhisperSays.Enqueue(new WhisperHeard("who's third", true));
        rig.Say();
        rig.WaitFor(() => rig.AskedCount == 1);

        rig.Say(); // second: waits
        rig.Say(); // third: replaces it
        rig.HoldAsk.SetResult();
        rig.WaitFor(() => rig.AskedCount == 2);
        Thread.Sleep(100);

        Assert.Equal(2, rig.AskedCount);
        Assert.Equal("who's third", rig.Asked[1]);
    }

    [Fact]
    public void A_turn_that_waited_over_ten_seconds_is_dropped()
    {
        var rig = new SessionRig { HoldAsk = new TaskCompletionSource() };
        rig.Say();
        rig.WaitFor(() => rig.AskedCount == 1);
        rig.Say();

        rig.Now = rig.Now.AddSeconds(11);
        rig.HoldAsk.SetResult();
        Thread.Sleep(200);

        Assert.Equal(1, rig.AskedCount);
    }

    [Fact]
    public void Nothing_is_heard_while_the_earpiece_speaks_or_just_after()
    {
        var rig = new SessionRig { EarBusy = true };
        rig.Say(pauseAfter: false);
        rig.EarBusy = false;

        // The answer leaking into the mic ends within 0.5 s of the ear: still nothing.
        rig.Say(seconds: 0.3, pauseAfter: true);
        Thread.Sleep(200);
        Assert.Equal(0, rig.AskedCount);

        rig.Say();
        rig.WaitFor(() => rig.AskedCount == 1);
    }

    [Fact]
    public void A_turn_cut_by_the_mic_going_deaf_is_dropped()
    {
        var rig = new SessionRig();
        rig.Say(pauseAfter: false);

        // No frames for a second: HeatCaller spoke to the room and the mic was deaf.
        rig.Now = rig.Now.AddSeconds(1);
        var frame = new float[Rate / 50];
        for (int i = 0; i < 50; i++)
        {
            rig.Now = rig.Now.AddMilliseconds(20);
            rig.Session.Feed(frame, Rate, talking: false);
        }

        Thread.Sleep(200);
        Assert.Equal(0, rig.AskedCount);
    }

    [Fact]
    public void A_stopped_chat_hears_nothing_more()
    {
        var rig = new SessionRig();
        rig.Session.Dispose();
        rig.Say();
        Thread.Sleep(200);
        Assert.Equal(0, rig.AskedCount);
    }

    // --- The lookups between races ---------------------------------------

    private static SessionRecord Raced(string label, DateTime startedUtc, params (string T, string Name, int Place, int Laps, long Best)[] results) => new()
    {
        Label = label,
        StartedAtUtc = startedUtc,
        SessionType = RaceSessionType.Race,
        Results = results.Select(r => new SessionResultEntry { Transponder = r.T, DriverName = r.Name, Position = r.Place, Laps = r.Laps, FastLapMs = r.Best }).ToList(),
    };

    private static readonly DateTime Eight = new(2026, 12, 3, 20, 0, 0, DateTimeKind.Utc);

    private static AskNight Night() => AskNight.Of(
        new[]
        {
            new UpcomingRace("Heat 3", new[] { "C" }, OnTrack: true),
            new UpcomingRace("A Main", new[] { "B", "A", "J" }, OnTrack: false),
        },
        new[]
        {
            Raced("Heat 2", Eight.AddMinutes(10), ("A", "Mia Torres", 2, 12, 14_210), ("B", "Jake Lee", 1, 12, 14_105)),
            Raced("Heat 1", Eight, ("A", "Mia Torres", 1, 11, 14_500), ("C", "Lily Chen", 2, 11, 0)),
        },
        t => t switch { "A" => "Mia Torres", "B" => "Jake Lee", "J" => "Sam Kent", _ => string.Empty });

    [Fact]
    public void The_next_race_is_the_first_not_on_track_with_its_grid_pole_first()
    {
        var facts = AskBrain.Facts(new[] { new AskPick("next_race", null, null, null) }, new AskRace(Array.Empty<AskCar>(), null, null, Night()), Array.Empty<AskEntry>(), Array.Empty<SessionRecord>());
        Assert.Equal("Next race: A Main. Grid, pole first: 1. Jake Lee, 2. Mia Torres, 3. Sam Kent.", facts);
    }

    [Fact]
    public void The_last_result_is_the_race_saved_last_labelled_last_race()
    {
        var facts = AskBrain.Facts(new[] { new AskPick("last_result", null, null, null) }, new AskRace(Array.Empty<AskCar>(), null, null, Night()), Array.Empty<AskEntry>(), Array.Empty<SessionRecord>());
        Assert.StartsWith("Last race: Heat 2. Finish: 1st Jake Lee (12 laps, best lap 14.105 seconds", facts);
        Assert.Contains("2nd Mia Torres (12 laps, best lap 14.210 seconds", facts);
    }

    [Fact]
    public void A_drivers_night_lists_each_finish_and_best_lap_and_says_when_they_havent_raced()
    {
        var race = new AskRace(Array.Empty<AskCar>(), null, null, Night());
        var facts = AskBrain.Facts(new[] { new AskPick("driver_tonight", "Mia Torres", null, null) }, race, Array.Empty<AskEntry>(), Array.Empty<SessionRecord>());
        Assert.StartsWith("Mia Torres tonight: Heat 1, 1st of 2, best lap 14.500 seconds", facts);
        Assert.Contains("; Heat 2, 2nd of 2, best lap 14.210 seconds", facts);

        Assert.Equal("Sam Kent hasn't raced tonight.", AskBrain.Facts(new[] { new AskPick("driver_tonight", "Sam Kent", null, null) }, race, Array.Empty<AskEntry>(), Array.Empty<SessionRecord>()));

        // A best lap of nought is no best lap, not "0 seconds".
        Assert.DoesNotContain("0.000", AskBrain.Facts(new[] { new AskPick("driver_tonight", "Lily Chen", null, null) }, race, Array.Empty<AskEntry>(), Array.Empty<SessionRecord>()));
    }

    [Fact]
    public void With_nothing_known_the_lookups_say_so_rather_than_guess()
    {
        var race = new AskRace(Array.Empty<AskCar>(), null, null);
        Assert.Equal("No race is lined up next.", AskBrain.Facts(new[] { new AskPick("next_race", null, null, null) }, race, Array.Empty<AskEntry>(), Array.Empty<SessionRecord>()));
        Assert.Equal("No race has finished tonight yet.", AskBrain.Facts(new[] { new AskPick("last_result", null, null, null) }, race, Array.Empty<AskEntry>(), Array.Empty<SessionRecord>()));
    }

    [Fact]
    public void Practice_demos_and_empty_races_are_not_tonights_races()
    {
        var night = AskNight.Of(null, new[]
        {
            new SessionRecord { Label = "Practice", StartedAtUtc = Eight, SessionType = RaceSessionType.Practice, Results = { new SessionResultEntry { Transponder = "A", DriverName = "Mia", Position = 1 } } },
            new SessionRecord { Label = "Empty", StartedAtUtc = Eight, SessionType = RaceSessionType.Race },
        }, _ => string.Empty);

        Assert.Empty(night.Tonight);
        Assert.Null(night.Next);
    }

    [Fact]
    public void A_driver_who_raced_earlier_is_a_name_the_relay_may_hear()
    {
        Assert.Contains("Lily Chen", Night().Names());
    }

    [Fact]
    public void Juniors_are_taken_out_of_the_night_with_their_places_kept()
    {
        var (race, _) = AskBrain.WithoutJuniors(new AskRace(Array.Empty<AskCar>(), null, null, Night()), Array.Empty<AskEntry>(), t => t == "A");

        Assert.DoesNotContain("Mia Torres", race.Night!.Names());
        var facts = AskBrain.Facts(new[] { new AskPick("last_result", null, null, null), new AskPick("next_race", null, null, null) }, race, Array.Empty<AskEntry>(), Array.Empty<SessionRecord>());
        Assert.DoesNotContain("Mia", facts);
        Assert.Contains("2nd a junior driver", facts);
        Assert.Contains("2. a junior driver", facts);
    }

    [Fact]
    public async Task The_nights_names_go_to_the_relay_but_a_junior_stand_in_never_does()
    {
        IReadOnlyList<string>? sent = null;
        var (race, entries) = AskBrain.WithoutJuniors(new AskRace(Array.Empty<AskCar>(), null, null, Night()), Array.Empty<AskEntry>(), t => t == "A");
        await AskBrain.AnswerAsync("how did Lily do tonight", race, entries, Array.Empty<SessionRecord>(),
            (_, names, _) =>
            {
                sent = names;
                return Task.FromResult(AskPicked.Of(AskPickOutcome.CantAnswer));
            },
            (_, _, _) => Task.FromResult<string?>(null),
            CancellationToken.None);

        Assert.NotNull(sent);
        Assert.Contains("Lily Chen", sent!);
        Assert.DoesNotContain(AskBrain.JuniorStandIn, sent!);
        Assert.DoesNotContain("Mia Torres", sent!);
    }

    // --- Follow-ups ------------------------------------------------------

    [Fact]
    public void A_follow_up_within_30_seconds_goes_with_the_question_before_it()
    {
        var earlier = ("who's on pole for the A main", Eight);
        Assert.Equal("and second?\nEarlier question: who's on pole for the A main", AskFollowUps.WithContext("and second?", earlier, Eight.AddSeconds(10)));
        Assert.Equal("has he ever beaten Tom\nEarlier question: who's on pole for the A main", AskFollowUps.WithContext("has he ever beaten Tom", earlier, Eight.AddSeconds(29)));
    }

    [Fact]
    public void A_question_that_stands_alone_or_comes_late_goes_alone()
    {
        var earlier = ("who's on pole for the A main", Eight);
        Assert.Equal("who won heat 2", AskFollowUps.WithContext("who won heat 2", earlier, Eight.AddSeconds(5)));
        Assert.Equal("and second?", AskFollowUps.WithContext("and second?", earlier, Eight.AddSeconds(31)));
        Assert.Equal("and second?", AskFollowUps.WithContext("and second?", null, Eight));
    }

    [Fact]
    public void A_follow_up_that_wouldnt_fit_in_300_characters_goes_alone()
    {
        var earlier = (new string('x', 290), Eight);
        Assert.Equal("and second?", AskFollowUps.WithContext("and second?", earlier, Eight.AddSeconds(1)));
    }

    // --- The earpiece can be stopped ------------------------------------

    private static readonly SoundDevice Speakers = new("spk", "Speakers");
    private static readonly SoundDevice EarDevice = new("ear", "Earpiece");

    private static (BoothEar Ear, List<string> Started, List<string> Finished) EarThatWaits()
    {
        var started = new List<string>();
        var finished = new List<string>();
        var ear = new BoothEar(
            text => Task.FromResult(System.Text.Encoding.UTF8.GetBytes(text)),
            async (wav, _, cancel) =>
            {
                var words = System.Text.Encoding.UTF8.GetString(wav);
                lock (started)
                {
                    started.Add(words);
                }

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), cancel);
                    lock (finished)
                    {
                        finished.Add(words);
                    }
                }
                catch (OperationCanceledException)
                {
                    // stopped
                }
            },
            () => new[] { Speakers, EarDevice },
            () => Speakers.Id,
            () => DateTime.UtcNow)
        {
            EarId = EarDevice.Id,
        };
        return (ear, started, finished);
    }

    private static void WaitUntil(Func<bool> done)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (!done() && DateTime.UtcNow < until)
        {
            Thread.Sleep(10);
        }

        Assert.True(done(), "timed out");
    }

    [Fact]
    public void Stop_ends_the_line_being_said_and_the_ear_is_free_again()
    {
        var (ear, started, finished) = EarThatWaits();
        string? problem = null;
        ear.ProblemChanged += () => problem = ear.Problem;

        Assert.True(ear.Answer("Mia leads"));
        WaitUntil(() => started.Count == 1);
        Assert.True(ear.Saying);

        ear.Stop();
        WaitUntil(() => !ear.Saying);
        Assert.Empty(finished);
        Assert.Null(problem);
        Assert.True(ear.Answer("Jake second"));
    }

    [Fact]
    public void A_chat_answer_interrupts_the_last_one_but_an_ordinary_answer_waits_its_turn()
    {
        var (ear, started, _) = EarThatWaits();
        Assert.True(ear.Answer("first"));
        WaitUntil(() => started.Count == 1);

        Assert.False(ear.Answer("second"));
        Assert.True(ear.Answer("third", interrupt: true));
        WaitUntil(() => started.Count == 2);
        Assert.Equal("third", started[1]);

        // The stopped line finishing doesn't mark the ear free while "third" plays.
        Thread.Sleep(100);
        Assert.True(ear.Saying);
        ear.Stop();
    }

    // --- F16 --------------------------------------------------------------

    [Fact]
    public void F16_is_the_chat_key_down_and_up()
    {
        Assert.True(TalkbackKeyFilter.ChatEdge(0x0100, (IntPtr)(int)Keys.F16));
        Assert.False(TalkbackKeyFilter.ChatEdge(0x0101, (IntPtr)(int)Keys.F16));
        Assert.Null(TalkbackKeyFilter.ChatEdge(0x0100, (IntPtr)(int)Keys.F15));
    }

    [Fact]
    public void A_held_F16_toggles_once_and_its_key_up_is_swallowed()
    {
        var src = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "AnnouncerControl.Talkback.cs"));
        Assert.Contains("if (!_chatKeyDown)", src);
        Assert.Contains("_chatKeyDown = false;\n                return true;", src.Replace("\r\n", "\n"));
    }

    // --- The terms and the docs ------------------------------------------

    [Fact]
    public void The_terms_say_what_a_chat_sends_and_moved_on_a_revision()
    {
        Assert.Contains("- **Chatting between races.** Only while the announcer has **Chat** on, the microphone is turned into text on the club's computer, and the sound is not sent anywhere.", Terms.Text, StringComparison.Ordinal);
        Assert.Contains("may go to **Anthropic**, as for a typed question", Terms.Text, StringComparison.Ordinal);
        Assert.Contains("revision 3", Terms.Edition, StringComparison.Ordinal);
        Assert.Contains("(2.0 preview, revision 3)", Terms.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_docs_name_the_buttons_and_the_mic_modes_as_the_code_does()
    {
        var voice = File.ReadAllText(Path.Combine(RepoRoot(), "website", "docs", "announcer", "voice.md"));
        Assert.Contains("#### Chatting between races", voice);
        Assert.Contains($"**{ChatRules.StartCaption}**", voice);
        Assert.Contains($"**{ChatRules.EndCaption}**", voice);
        Assert.Contains(ChatRules.OnLine, voice);
        Assert.Contains($"**{MicWords.Mode(MicMode.Headset)}**", voice);
        Assert.Contains($"**{MicWords.Mode(MicMode.MixerAux)}**", voice);
        Assert.Contains($"**{MicWords.Mode(MicMode.MainMix)}**", voice);
    }

    // --- On the card ------------------------------------------------------

    private sealed class StillMic : IMicSource
    {
        public int SampleRate => 16000;

        public event Action<float[]>? FrameReady;

        public event Action? Lost;

        public void Push() => FrameReady?.Invoke(new float[320]);

        public void Start()
        {
        }

        public void Stop()
        {
        }

        public void Gone() => Lost?.Invoke();

        public void Dispose()
        {
        }
    }

    private static AnnouncerControl Card(List<string> said, BoothEar ear, BoothMic? mic, Func<string, AskRace, IReadOnlyList<AskEntry>, CancellationToken, Task<AskBrainAnswer>>? brain = null)
    {
        var profiles = ProfileStore.Load();
        return new AnnouncerControl(
            new RaceTiming(new RaceControlSession()),
            profiles,
            SessionHistoryStore.FromSessions(new List<SessionRecord>()),
            DayScheduleStore.Load(),
            new AnnouncementService(profiles, VoiceSettingsStore.Load(), SoundEffectsStore.Load()),
            commentary: null,
            settings: new AppSettings(),
            undo: new UndoService())
        {
            SayToRoom = line => { said.Add(line); return true; },
            Earpiece = ear,
            Mic = mic,
            AskTheBrain = brain,
        };
    }

    [Fact]
    public void A_chat_answer_never_goes_to_the_room_even_when_asked_to()
    {
        if (SileroModel.Shared() is not { } model)
        {
            Assert.Fail(SileroModel.LoadProblem ?? "Silero didn't load");
            return;
        }

        var said = new List<string>();
        var (ear, started, _) = EarThatWaits();
        var source = new StillMic();
        int brainAsked = 0;
        var (chatResult, saidAfterChat) = StaThread.Run(() =>
        {
            using var mic = new BoothMic(_ => source, () => new SileroTalkDetector(model));
            mic.Use(MicMode.Headset, "mic");
            using var card = BuiltLikeMainForm(ear, mic, (_, _, _, _) =>
            {
                brainAsked++;
                return Task.FromResult(new AskBrainAnswer("Jake Lee won it.", "Jake Lee won.", Failed: false, RoomSafe: true));
            }, said);
            card.RefreshBooth();
            Assert.True(card.StartChat(), card.ChatWhyNot() ?? "started");
            var chat = card.AskAsync("tell the room has Jake ever beaten Tom", chat: true).GetAwaiter().GetResult();
            return (chat, said.Count);
        }, TimeSpan.FromMinutes(2), () => "a chat answer to the room");

        Assert.Equal(1, brainAsked);
        Assert.Equal(AskTo.Ear, chatResult.To);
        Assert.Equal(0, saidAfterChat);
        WaitUntil(() => started.Contains("Jake Lee won it."));
        ear.Stop();
    }

    [Fact]
    public void A_chat_starts_on_the_card_shows_the_mark_and_Quiet_ends_it()
    {
        if (SileroModel.Shared() is not { } model)
        {
            Assert.Fail(SileroModel.LoadProblem ?? "Silero didn't load");
            return;
        }

        var said = new List<string>();
        var (ear, _, _) = EarThatWaits();
        var source = new StillMic();
        var (started, mark, ignoringWhileOn, endedWith, chattingAfter) = StaThread.Run(() =>
        {
            using var mic = new BoothMic(_ => source, () => new SileroTalkDetector(model));
            mic.Use(MicMode.Headset, "mic");
            using var card = Card(said, ear, mic);
            card.RefreshBooth();
            var ok = card.StartChat();
            var shown = card.HearingMarkNow;
            var chatting = card.Chatting;
            card.PressQuiet();
            return (ok, shown, chatting, card.ChatEndedBecause, card.Chatting);
        }, TimeSpan.FromMinutes(2), () => "a chat on the card");

        Assert.True(started);
        Assert.Equal(ChatRules.OnLine, mark);
        Assert.True(ignoringWhileOn);
        Assert.Equal(ChatRules.EndedQuietPressed, endedWith);
        Assert.False(chattingAfter);
    }

    [Fact]
    public void A_chat_wont_start_on_the_aux_send_and_the_card_says_why()
    {
        if (SileroModel.Shared() is not { } model)
        {
            Assert.Fail(SileroModel.LoadProblem ?? "Silero didn't load");
            return;
        }

        var (ear, _, _) = EarThatWaits();
        var source = new StillMic();
        var (started, why) = StaThread.Run(() =>
        {
            using var mic = new BoothMic(_ => source, () => new SileroTalkDetector(model));
            mic.Use(MicMode.MixerAux, "mic");
            using var card = Card(new List<string>(), ear, mic);
            card.RefreshBooth();
            return (card.StartChat(), card.ChatWhyNot());
        }, TimeSpan.FromMinutes(2), () => "a chat on the aux send");

        Assert.False(started);
        Assert.Equal(ChatRules.HeadsetOnly, why);
    }

    private static AnnouncerControl BuiltLikeMainForm(BoothEar ear, BoothMic mic, Func<string, AskRace, IReadOnlyList<AskEntry>, CancellationToken, Task<AskBrainAnswer>>? brain = null, List<string>? said = null)
    {
        var profiles = ProfileStore.Load();
        return new AnnouncerControl(
            new RaceTiming(new RaceControlSession()),
            profiles,
            SessionHistoryStore.FromSessions(new List<SessionRecord>()),
            DayScheduleStore.Load(),
            new AnnouncementService(profiles, VoiceSettingsStore.Load(), SoundEffectsStore.Load()),
            commentary: null,
            // The rows pick the mic and earpiece from the settings, as on a club PC.
            settings: new AppSettings { CoAnnouncerEarId = EarDevice.Id, CoAnnouncerMicMode = MicMode.Headset, CoAnnouncerMicId = "mic" },
            undo: new UndoService())
        {
            NextRaces = () => new[] { new UpcomingRace("Heat 4", new[] { "A", "B" }, OnTrack: false) },
            SayToRoom = line => { said?.Add(line); return true; },
            Earpiece = ear,
            Mic = mic,
            AskTheBrain = brain,
        };
    }

    [Fact]
    public void The_mic_and_chat_rows_are_on_the_card_when_built_the_way_MainForm_builds_it()
    {
        // WHY (3 Dec 2026, lookback of the phase 4 build): the rows used to be
        // built in the constructor, before Mic and Earpiece were set, so the
        // real app never showed them.
        var (ear, _, _) = EarThatWaits();
        var source = new StillMic();
        var (before, after) = StaThread.Run(() =>
        {
            using var mic = new BoothMic(_ => source, () => new EnergyTalkDetector());
            using var card = BuiltLikeMainForm(ear, mic);
            var was = card.ChatButtonOnCard;
            card.RefreshBooth();
            return (was, card.ChatButtonOnCard);
        }, TimeSpan.FromMinutes(2), () => "rows on the card");

        Assert.False(before);
        Assert.True(after);
    }

    [Fact]
    public void The_once_a_second_check_ends_a_chat_when_the_mic_goes()
    {
        if (SileroModel.Shared() is not { } model)
        {
            Assert.Fail(SileroModel.LoadProblem ?? "Silero didn't load");
            return;
        }

        var (ear, _, _) = EarThatWaits();
        var source = new StillMic();
        var ended = StaThread.Run(() =>
        {
            using var mic = new BoothMic(_ => source, () => new SileroTalkDetector(model));
            mic.Use(MicMode.Headset, "mic");
            using var card = BuiltLikeMainForm(ear, mic);
            card.RefreshBooth();
            Assert.True(card.StartChat(), card.ChatWhyNot() ?? "started");
            card.ChatTick();
            Assert.True(card.Chatting);
            source.Gone();
            card.ChatTick();
            return card.ChatEndedBecause;
        }, TimeSpan.FromMinutes(2), () => "the chat check");

        Assert.Equal(ChatRules.EndedMicGone, ended);
    }

    [Fact]
    public void An_answer_that_comes_back_after_the_chat_ended_is_dropped()
    {
        if (SileroModel.Shared() is not { } model)
        {
            Assert.Fail(SileroModel.LoadProblem ?? "Silero didn't load");
            return;
        }

        var (ear, started, _) = EarThatWaits();
        var source = new StillMic();
        var gate = new TaskCompletionSource<AskBrainAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (result, reason) = StaThread.Run(() =>
        {
            using var mic = new BoothMic(_ => source, () => new SileroTalkDetector(model));
            mic.Use(MicMode.Headset, "mic");
            AnnouncerControl? made = null;
            using var card = made = BuiltLikeMainForm(ear, mic, (_, _, _, _) =>
            {
                made!.EndChat(ChatRules.EndedRaceComing);
                return Task.FromResult(new AskBrainAnswer("Jake Lee won it.", "Jake Lee won.", Failed: false, RoomSafe: true));
            });
            card.RefreshBooth();
            Assert.True(card.StartChat(), card.ChatWhyNot() ?? "started");
            var r = card.AskAsync("has Jake ever beaten Tom", chat: true).GetAwaiter().GetResult();
            return (r, card.ChatEndedBecause);
        }, TimeSpan.FromMinutes(2), () => "a late chat answer");

        Assert.Equal(AskTo.Card, result.To);
        Assert.Equal(ChatRules.EndedRaceComing, reason);
        Thread.Sleep(200);
        Assert.DoesNotContain("Jake Lee won it.", started);
    }

    [Fact]
    public void A_driver_with_no_profile_goes_by_the_saved_name_not_the_transponder()
    {
        var night = AskNight.Of(null, new[] { Raced("Heat 1", Eight, ("9876543", "Ava Price", 1, 10, 15_000)) }, t => t);
        Assert.Equal("Ava Price", night.Tonight[0].Finish[0].Name);
    }

    [Fact]
    public async Task At_most_80_names_go_to_the_relay()
    {
        var entries = Enumerable.Range(1, 120).Select(i => new AskEntry($"T{i}", $"Driver {i}", null, false)).ToList();
        int sent = 0;
        await AskBrain.AnswerAsync("who's in the next race", new AskRace(Array.Empty<AskCar>(), null, null), entries, Array.Empty<SessionRecord>(),
            (_, names, _) =>
            {
                sent = names.Count;
                return Task.FromResult(AskPicked.Of(AskPickOutcome.CantAnswer));
            },
            (_, _, _) => Task.FromResult<string?>(null),
            CancellationToken.None);
        Assert.Equal(AskBrain.MaxNames, sent);
    }

    [Fact]
    public void While_a_chat_is_on_the_co_announcer_says_nothing_to_the_room_and_the_mic_isnt_commentary()
    {
        var root = RepoRoot();
        var booth = File.ReadAllText(Path.Combine(root, "HeatCaller", "HeatCaller", "AnnouncerControl.Booth.cs"));
        var hearing = File.ReadAllText(Path.Combine(root, "HeatCaller", "HeatCaller", "AnnouncerControl.Hearing.cs"));
        var micWiring = File.ReadAllText(Path.Combine(root, "HeatCaller", "HeatCaller", "MainForm.Mic.cs"));
        Assert.Contains("if (SayToRoom is not { } say || Chatting)", booth);
        Assert.Contains("hearing.Ignoring = () => TalkbackHearing || Chatting;", hearing);
        Assert.Contains("bool OnAir() => mic.Talking && _announcerControl?.Chatting != true;", micWiring);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root");
    }
}
