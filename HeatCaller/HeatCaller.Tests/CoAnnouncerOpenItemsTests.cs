using HeatCaller;

namespace HeatCaller.Tests;

/// <summary>
/// Co-announcer plan phase 5, the open items (3 Dec 2026, Asher: "it's time
/// to build the 2.0 plan using the build it skill").
/// </summary>
public class CoAnnouncerOpenItemsTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 20, 0, 0, DateTimeKind.Utc);

    private static string Name(string t) => t;

    private static IReadOnlyList<BoothCar> Order(params string[] transponders) =>
        transponders.Select((t, i) => new BoothCar(t, i + 1, i > 0 ? 300 : null)).ToList();

    // ---- Step 1: practice and qualifying ------------------------------------

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    public void Places_count_only_in_a_race_that_is_not_practice_or_a_qualifier(bool practice, bool qualifier, bool counts) =>
        Assert.Equal(counts, BoothRoles.PlacesCount(practice, qualifier));

    [Fact]
    public void Where_places_do_not_count_a_car_moving_up_is_no_nudge()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);

        booth.Candidates(Order("A", "B", "C", "D", "Lily"), Name, Array.Empty<SessionRecord>(), 0.2, Now, placesCount: false);
        var after = booth.Candidates(Order("A", "B", "Lily", "C", "D"), Name, Array.Empty<SessionRecord>(), 0.2, Now.AddSeconds(1), placesCount: false);

        Assert.Empty(after);
    }

    [Fact]
    public void Where_places_do_not_count_there_is_no_lead_battle_or_never_beaten_card()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        var lost = new SessionRecord
        {
            SessionType = RaceSessionType.Race,
            StartedAtUtc = Now.AddDays(-7),
            Results = new() { new() { Position = 1, Transponder = "Jake" }, new() { Position = 2, Transponder = "Mia" } },
        };

        var candidates = booth.Candidates(Order("Mia", "Jake"), Name, new[] { lost }, 0.3, Now, placesCount: false);

        Assert.DoesNotContain(candidates, n => n.Kind is NudgeKind.LiveState or NudgeKind.FirstsAndHistory or NudgeKind.FarSide);
    }

    [Fact]
    public void Where_places_do_not_count_a_driver_nobody_named_is_still_nudged_with_no_place()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        booth.Heard("A is quick", new[] { ("A", "A"), ("Tom", "Tom") });

        var half = booth.Candidates(Order("A", "Tom"), Name, Array.Empty<SessionRecord>(), 0.5, Now, placesCount: false);

        var nudge = Assert.Single(half);
        Assert.Equal(NudgeKind.NeverNamed, nudge.Kind);
        Assert.Equal("TOM - not named yet", nudge.Card);
        Assert.DoesNotContain("2nd", nudge.Long);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void A_place_the_human_says_is_a_slip_only_where_places_count(bool placesCount, bool slip)
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        var onLap5 = new List<HeardCar> { new("t1", "Jake", 1, 5), new("t2", "Mia", 2, 5), new("t3", "Tom", 3, 5) };
        var onLap6 = new List<HeardCar> { new("t1", "Jake", 1, 6), new("t2", "Mia", 2, 6), new("t3", "Tom", 3, 6) };

        booth.HumanSaid("Tom into second", onLap5, finished: false, Now, placesCount);
        booth.CheckSlips(onLap6, Now.AddSeconds(6));

        var order = Order("t1", "t2", "t3");
        Assert.Equal(slip, booth.Candidates(order, Name, Array.Empty<SessionRecord>(), 0.1, Now).Any(n => n.Kind == NudgeKind.HumansSlip));
    }

    [Fact]
    public void A_race_still_gets_its_place_nudges()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);

        booth.Candidates(Order("A", "B", "C", "D", "Lily"), Name, Array.Empty<SessionRecord>(), 0.2, Now);
        var after = booth.Candidates(Order("A", "B", "Lily", "C", "D"), Name, Array.Empty<SessionRecord>(), 0.2, Now.AddSeconds(1));

        Assert.Contains(after, n => n.Kind == NudgeKind.FarSide);
    }

    [Fact]
    public void The_window_asks_for_practice_and_the_qualifier_and_gives_no_gaps_where_places_do_not_count()
    {
        var source = AppSource("AnnouncerControl.Booth.cs");

        Assert.Contains("BoothRoles.PlacesCount(_race.IsPracticeMode, _race.StartType == RaceStartType.Qualifier)", source);
        Assert.Contains("placesCount && i > 0 && RaceGaps.Between", source);
        Assert.DoesNotContain("new BoothCar(s.TransponderId, i + 1,\n                    i > 0", source);
    }

    // ---- Step 2: after the flag from the last car in -------------------------

    [Fact]
    public void The_after_the_flag_part_runs_from_when_every_car_is_in_not_from_the_checkered()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);

        // The checkered is out, and the field takes 50 s to come in.
        var checkered = booth.Moment(RaceState.Racing, FlagState.Checkered, 10, null, 0, Now);
        var stillComingIn = booth.Moment(RaceState.Racing, FlagState.Checkered, 10, null, 0, Now.AddSeconds(50));
        var allIn = booth.Moment(RaceState.Finished, FlagState.Checkered, 10, null, 0, Now.AddSeconds(51));
        var later = booth.Moment(RaceState.Finished, FlagState.Checkered, 10, null, 0, Now.AddSeconds(51 + 44));
        var over = booth.Moment(RaceState.Finished, FlagState.Checkered, 10, null, 0, Now.AddSeconds(51 + 46));

        Assert.Equal(BoothPhase.Finish, BoothRoles.PhaseOf(checkered));
        Assert.Equal(BoothPhase.Finish, BoothRoles.PhaseOf(stillComingIn));
        Assert.Equal(BoothPhase.AfterFlag, BoothRoles.PhaseOf(allIn));
        Assert.Equal(BoothPhase.AfterFlag, BoothRoles.PhaseOf(later));
        Assert.Equal(BoothPhase.BetweenRaces, BoothRoles.PhaseOf(over));
    }

    [Fact]
    public void Without_a_mic_the_winner_still_counts_as_named_five_seconds_after_the_checkered()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);

        booth.Moment(RaceState.Racing, FlagState.Checkered, 10, null, 0, Now);
        var allIn = booth.Moment(RaceState.Finished, FlagState.Checkered, 10, null, 0, Now.AddSeconds(6));

        Assert.True(allIn.WinnerNamed);
        Assert.Equal(TimeSpan.Zero, allIn.SinceFinish);
    }

    [Fact]
    public void A_new_race_starts_the_after_the_flag_clock_again()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        booth.Moment(RaceState.Finished, FlagState.Checkered, 10, null, 0, Now);

        booth.Moment(RaceState.Racing, FlagState.Green, 1, null, 9, Now.AddMinutes(5));
        booth.Moment(RaceState.Racing, FlagState.Checkered, 10, null, 0, Now.AddMinutes(10));
        var next = booth.Moment(RaceState.Finished, FlagState.Checkered, 10, null, 0, Now.AddMinutes(10).AddSeconds(10));

        Assert.Equal(TimeSpan.Zero, next.SinceFinish);
        Assert.Equal(BoothPhase.AfterFlag, BoothRoles.PhaseOf(next));
    }

    // ---- Step 3: Quiet spares a race-control call -----------------------------

    /// <summary>A real announcer with nothing switched on, its data in a folder of its own.</summary>
    private static AnnouncementService QuietAnnouncer()
    {
        var voice = VoiceSettingsStore.Load();
        foreach (var config in voice.Current.Events.Values)
        {
            config.Enabled = false;
            config.EnabledInPractice = false;
        }

        var sounds = SoundEffectsStore.Load();
        foreach (var effect in sounds.Current.Effects.Values)
        {
            effect.Enabled = false;
        }

        return new AnnouncementService(ProfileStore.Load(), voice, sounds);
    }

    /// <summary>Makes a race-control call through the announcer's own path, held until <paramref name="done"/> completes.</summary>
    private static void CallARedFlag(AnnouncementService announcer, Task done) =>
        typeof(AnnouncementService).GetMethod("SpeakInterrupting", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(announcer, new object[] { AnnouncementEventType.RedFlag, new Func<Task>(() => done) });

    private static int InterruptGeneration(AnnouncementService announcer) =>
        (int)typeof(AnnouncementService).GetField("_interruptGeneration", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(announcer)!;

    [Fact]
    public void Quiet_leaves_a_flag_call_being_made_alone_but_still_stops_the_reads()
    {
        using var data = new TempAppData();
        var announcer = QuietAnnouncer();
        var flag = new TaskCompletionSource();

        CallARedFlag(announcer, flag.Task);
        Assert.True(announcer.RaceControlCallUnderway);
        var before = InterruptGeneration(announcer);
        var silenced = announcer.SilencedGeneration;

        announcer.SilenceForTheBooth("Quiet");

        Assert.Equal(before, InterruptGeneration(announcer));
        Assert.Equal(silenced + 1, announcer.SilencedGeneration);

        flag.SetResult();
        Assert.True(SpinWait.SpinUntil(() => !announcer.RaceControlCallUnderway, TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void With_no_race_control_call_underway_Quiet_is_the_full_stop()
    {
        using var data = new TempAppData();
        var announcer = QuietAnnouncer();
        var before = InterruptGeneration(announcer);

        Assert.False(announcer.RaceControlCallUnderway);
        announcer.SilenceForTheBooth("Quiet");

        Assert.Equal(before + 1, InterruptGeneration(announcer));
    }

    [Fact]
    public void Reset_still_cuts_a_flag_call()
    {
        using var data = new TempAppData();
        var announcer = QuietAnnouncer();
        var flag = new TaskCompletionSource();

        CallARedFlag(announcer, flag.Task);
        var before = InterruptGeneration(announcer);
        announcer.SilenceNow("Reset");

        Assert.Equal(before + 1, InterruptGeneration(announcer));
        flag.SetResult();
    }

    [Fact]
    public void Quiet_and_Im_Back_use_the_booths_cut_not_Resets()
    {
        var hands = AppSource("AnnouncerControl.Hands.cs");

        Assert.Contains("_announcer.SilenceForTheBooth(\"Quiet\");", hands);
        Assert.Contains("_announcer.SilenceForTheBooth(\"I'm back\", atAWord: true);", hands);
        Assert.DoesNotContain("_announcer.SilenceNow(", hands);
    }

    // ---- Step 4: I'm Back at the end of a word -------------------------------

    private const int Rate = 48_000;

    /// <summary>Mono sound: a loud tone for each "word" in seconds, a quiet gap for each negative length.</summary>
    private static float[] Speech(params double[] pieces)
    {
        var samples = new List<float>();

        foreach (var piece in pieces)
        {
            var n = (int)(Rate * Math.Abs(piece));

            for (var i = 0; i < n; i++)
            {
                samples.Add(piece > 0 ? 0.5f * (float)Math.Sin(2 * Math.PI * 220 * i / Rate) : 0.001f);
            }
        }

        return samples.ToArray();
    }

    /// <summary>Feeds a sound through in 10 ms buffers, as the mixer would, and says how many samples were played.</summary>
    private static int Played(WordEnd end, float[] sound, int channels = 1)
    {
        var played = 0;
        var chunk = Rate / 100 * channels;

        for (var at = 0; at < sound.Length && !end.Done; at += chunk)
        {
            var count = Math.Min(chunk, sound.Length - at);
            var kept = end.Shape(sound, at, count);
            played += kept;

            if (kept < count)
            {
                break;
            }
        }

        return played;
    }

    [Fact]
    public void Im_Back_plays_on_to_the_gap_after_the_word_then_fades()
    {
        // 150 ms of the word left, a 100 ms gap, then the next word.
        var sound = Speech(0.15, -0.1, 0.5);
        var end = new WordEnd(Rate, 1);

        var played = Played(end, sound);

        Assert.True(end.Done);
        var gapAt = (int)(Rate * 0.15);
        var fade = (int)(Rate * WordEnd.FadeLength.TotalSeconds);
        Assert.InRange(played, gapAt, gapAt + Rate / 100 + fade);

        // Nothing of the next word is heard.
        Assert.True(WordEnd.Level(sound, gapAt + Rate / 50, Rate / 100) < WordEnd.Silence);
    }

    [Fact]
    public void Im_Back_in_a_gap_fades_at_once()
    {
        var sound = Speech(-0.2, 0.5);
        var end = new WordEnd(Rate, 1);

        var played = Played(end, sound);

        Assert.True(end.Done);
        Assert.True(played <= Rate / 100 + (int)(Rate * WordEnd.FadeLength.TotalSeconds));
    }

    [Fact]
    public void A_word_with_no_gap_still_ends_by_the_longest_wait()
    {
        var sound = Speech(2.0);
        var end = new WordEnd(Rate, 1);

        var played = Played(end, sound);

        Assert.True(end.Done);
        Assert.True(played <= (int)(Rate * (WordEnd.MostWait.TotalSeconds + WordEnd.FadeLength.TotalSeconds)) + Rate / 100);
    }

    [Fact]
    public void The_fade_has_no_click_each_sample_is_no_louder_than_the_one_before_it_would_be()
    {
        var sound = Speech(2.0);
        var copy = (float[])sound.Clone();
        var end = new WordEnd(Rate, 1);

        var played = Played(end, sound);
        var fadeFrom = played - (int)(Rate * WordEnd.FadeLength.TotalSeconds);

        // Through the fade, the gain only falls.
        var lastGain = 1.0;
        for (var i = fadeFrom; i < played; i++)
        {
            if (Math.Abs(copy[i]) > 0.05)
            {
                var gain = sound[i] / copy[i];
                Assert.True(gain <= lastGain + 1e-4);
                lastGain = gain;
            }
        }

        Assert.True(lastGain < 0.2);
    }

    [Fact]
    public void Stereo_is_shaped_frame_by_frame()
    {
        var mono = Speech(0.15, -0.1, 0.5);
        var stereo = mono.SelectMany(s => new[] { s, s }).ToArray();
        var end = new WordEnd(Rate, 2);

        var played = Played(end, stereo, channels: 2);

        Assert.True(end.Done);
        Assert.Equal(0, played % 2);
        Assert.InRange(played / 2, (int)(Rate * 0.15), (int)(Rate * 0.15) + Rate / 100 + (int)(Rate * WordEnd.FadeLength.TotalSeconds));
    }

    private sealed class Samples(float[] sound) : NAudio.Wave.ISampleProvider
    {
        private int _at;

        public NAudio.Wave.WaveFormat WaveFormat { get; } = NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(Rate, 1);

        public int Read(float[] buffer, int offset, int count)
        {
            var n = Math.Min(count, sound.Length - _at);
            Array.Copy(sound, _at, buffer, offset, n);
            _at += n;
            return n;
        }
    }

    [Fact]
    public void A_voice_clip_asked_to_end_at_a_word_finishes_by_itself()
    {
        var clip = new AudioBus.Clip(new Samples(Speech(0.15, -0.1, 3.0)), voice: true, offAir: false);
        var buffer = new float[Rate / 100];

        Assert.Equal(buffer.Length, clip.Read(buffer, 0, buffer.Length));
        clip.EndAtAWord();

        var reads = 0;
        while (clip.Read(buffer, 0, buffer.Length) == buffer.Length && reads < 1000)
        {
            reads++;
        }

        Assert.True(clip.Task.IsCompleted);
        Assert.InRange(reads, 10, 20);
        Assert.Equal(0, clip.Read(buffer, 0, buffer.Length));
    }

    // ---- Step 5: lines made ahead, in the voice that has the race --------------

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    public void A_winners_line_made_in_another_voice_is_made_again(bool madeHandedOver, bool handedOverNow, bool again) =>
        Assert.Equal(again, AnnouncementService.WinnerCallMadeInAnotherVoice(madeHandedOver, handedOverNow));

    /// <summary>Puts a ready-made Yellow flag line in place, matching the voice now, the way PrimeFlagLines does.</summary>
    private static void PrepareAYellowFlag(AnnouncementService announcer)
    {
        const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        const System.Reflection.BindingFlags PrivateStatic = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var type = typeof(AnnouncementService);
        var profile = VoiceSettingsStore.Load().Current;
        var config = profile.Events[nameof(AnnouncementEventType.YellowFlag)];
        var signature = (string)type.GetMethod("VoiceSignature", PrivateStatic)!.Invoke(null, new object[] { profile, config })!;
        var lineType = type.GetNestedType("PreparedLine", System.Reflection.BindingFlags.NonPublic)!;
        var source = Enum.Parse(type.GetNestedType("LineSource", System.Reflection.BindingFlags.NonPublic)!, "ElevenLabs");
        var line = Activator.CreateInstance(lineType, "Yellow flag.", new byte[] { 0 }, signature, source)!;
        var lines = (System.Collections.IDictionary)type.GetField("_flagLines", Private)!.GetValue(announcer)!;
        lines[AnnouncementEventType.YellowFlag] = line;
    }

    private static bool TrySpeakPreparedYellow(AnnouncementService announcer)
    {
        var profile = VoiceSettingsStore.Load().Current;
        var config = profile.Events[nameof(AnnouncementEventType.YellowFlag)];
        return (bool)typeof(AnnouncementService).GetMethod("TrySpeakPreparedFlag", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(announcer, new object[] { AnnouncementEventType.YellowFlag, config })!;
    }

    [Fact]
    public void While_handed_over_a_flag_line_made_ready_in_the_announcers_voice_is_not_played()
    {
        using var data = new TempAppData();
        var announcer = QuietAnnouncer();
        announcer.RaceCallsHandedOver = () => true;
        announcer.HandedOverVoice = () => new SecondVoice("cohost-voice", "Co-host", string.Empty, string.Empty, string.Empty);
        PrepareAYellowFlag(announcer);

        Assert.False(TrySpeakPreparedYellow(announcer));
    }

    [Fact]
    public void Not_handed_over_the_flag_line_made_ready_is_played_as_before()
    {
        using var data = new TempAppData();
        var announcer = QuietAnnouncer();
        announcer.RaceCallsHandedOver = () => false;
        announcer.HandedOverVoice = () => new SecondVoice("cohost-voice", "Co-host", string.Empty, string.Empty, string.Empty);
        PrepareAYellowFlag(announcer);

        Assert.True(TrySpeakPreparedYellow(announcer));
    }

    [Fact]
    public void A_line_made_ahead_is_asked_for_in_HeatCallers_voice_while_handed_over_and_the_winners_call_checks_it()
    {
        var ahead = AppSource("AnnouncementService.RenderAhead.cs");
        var winner = AppSource("AnnouncementService.Winner.cs");

        Assert.Contains("if (StandInVoice() is { } standIn)\n        {\n            profile = profile.CloneWithVoice(standIn);", ahead);
        Assert.Contains("WinnerCallMadeInAnotherVoice(madeHandedOver, StandInVoice() is not null)", winner);
        Assert.Contains("_winnerCallsMadeHandedOver[transponder] = handedOver;", winner);
    }

    /// <summary>A file of the app's source, found from the repo root (the folder with check.cmd).</summary>
    private static string AppSource(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "HeatCaller", "HeatCaller", file)).Replace("\r\n", "\n");
    }
}
