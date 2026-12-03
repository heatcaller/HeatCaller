using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// What the human's words mean to the co-announcer (plan phase 2b): names
/// count as named, a covered card goes, a wrong place is a private slip
/// card, and the winner is named by the human's words.
/// </summary>
public class HeardWordsTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 20, 0, 0, DateTimeKind.Utc);

    private static readonly IReadOnlyList<HeardCar> Field = new[]
    {
        new HeardCar("t1", "Jake", 1),
        new HeardCar("t2", "Mia", 2),
        new HeardCar("t3", "Tom", 3),
        new HeardCar("t4", "Lily Rose", 4),
    };

    [Fact]
    public void Names_the_human_said_are_found_as_whole_words()
    {
        Assert.Equal(new[] { "t2", "t4" }, HeardWords.Named("and Mia now chasing Lily Rose", Field));
        Assert.Empty(HeardWords.Named("Tomorrow is a long way off", Field));
    }

    [Fact]
    public void A_never_named_card_is_covered_by_saying_the_name()
    {
        var card = new Nudge(NudgeKind.NeverNamed, "named:1:t3", "Tom", "not named yet. Now 3rd", "Tom, holding 3rd.", Now, TimeSpan.FromSeconds(20));
        Assert.True(HeardWords.Covers("there's Tom tucked in behind", card));
        Assert.False(HeardWords.Covers("there's Jake out front", card));
    }

    [Fact]
    public void Any_other_card_needs_the_name_and_one_of_its_facts()
    {
        var card = new Nudge(NudgeKind.FarSide, "up:1:t3:3", "Tom", "up to 3rd", "Tom is up to 3rd.", Now, TimeSpan.FromSeconds(15));
        Assert.True(HeardWords.Covers("Tom up into third now", card));
        Assert.False(HeardWords.Covers("Tom has been quiet tonight", card));

        var h2h = new Nudge(NudgeKind.FirstsAndHistory, "h2h:1:t2:t1", "Mia", "never beaten Jake", "x", Now, TimeSpan.FromSeconds(20));
        Assert.True(HeardWords.Covers("Mia has never beaten Jake you know", h2h));
    }

    [Theory]
    [InlineData("Tom into second", "t3", 2)]
    [InlineData("and Mia leads", "t2", 1)]
    [InlineData("Lily Rose is up to 3rd", "t4", 3)]
    public void A_place_the_order_does_not_back_is_a_slip(string words, string transponder, int said)
    {
        var slip = Assert.Single(HeardWords.Slips(words, Field));
        Assert.Equal(transponder, slip.Car.Transponder);
        Assert.Equal(said, slip.SaidPlace);
    }

    [Theory]
    [InlineData("Tom in third")]
    [InlineData("Jake leads")]
    [InlineData("Tom was quick in practice, third time out")]
    [InlineData("Tom behind Mia in second")]
    [InlineData("Jake into ninth")]
    public void A_right_place_or_no_claim_is_not_a_slip(string words) =>
        Assert.Empty(HeardWords.Slips(words, Field));

    [Fact]
    public void A_slip_card_is_private_and_never_offered_to_say()
    {
        var slip = HeardWords.SlipNudge(Field[2], 2, 7, Now);
        Assert.Equal("TOM - not 2nd - 3rd", slip.Card);

        var view = BoothCard.For(HumanRole.Nudges, slip, "Heat 1", Array.Empty<BoothLine>());
        Assert.Null(view.SayIt);
    }

    [Fact]
    public void The_winner_is_named_by_the_winners_name()
    {
        Assert.True(HeardWords.NamesWinner("and Jake takes it", Field[0]));
        Assert.False(HeardWords.NamesWinner("what a race", Field[0]));
        Assert.False(HeardWords.NamesWinner("Jake", null));
    }

    [Fact]
    public void The_grammar_has_tonights_names_and_the_race_words_once()
    {
        var words = HeardWords.Grammar(new[] { "Jake", "jake", " Mia ", "" });
        Assert.Contains("Jake", words);
        Assert.Contains("Mia", words);
        Assert.Equal(2, words.Count);
        Assert.Contains("third", HeardWords.CallWords);
        Assert.Contains("leads", HeardWords.CallWords);
        Assert.Contains("into", HeardWords.LinkWords);
    }

    [Fact]
    public void The_booth_counts_the_humans_names_and_drops_a_covered_card()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        var order = new List<BoothCar> { new("t1", 1, null), new("t2", 2, 900), new("t3", 3, 900) };
        var context = booth.Context(Now, HumanRole.Nudges, juniorHeat: false);

        // Past halfway nobody has named Tom: the card says so.
        var shown = booth.Pick(booth.Candidates(order, t => Field.First(c => c.Transponder == t).Name, Array.Empty<SessionRecord>(), 0.6, Now), context);
        Assert.NotNull(shown);
        var who = shown!.Name;

        var covered = booth.HumanSaid($"there goes {who}", Field.Take(3).ToList(), finished: false, Now);

        Assert.True(covered);
        Assert.Null(booth.Showing);
        Assert.Contains(shown.Key, booth.UsedTonight);
        Assert.True(booth.NamedThisRace(Field.First(c => c.Name == who).Transponder));
    }

    [Fact]
    public void A_slip_waits_for_the_car_to_cross_the_line_and_shows_only_if_still_wrong()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        string NameOf(string t) => Field.First(c => c.Transponder == t).Name;
        var order = new List<BoothCar> { new("t1", 1, null), new("t2", 2, 900), new("t3", 3, 900) };
        var onLap5 = new List<HeardCar> { new("t1", "Jake", 1, 5), new("t2", "Mia", 2, 5), new("t3", "Tom", 3, 5) };

        booth.HumanSaid("Tom into second", onLap5, finished: false, Now);

        // Mid-lap: the human may have seen a pass the loop hasn't. Nothing yet.
        booth.CheckSlips(onLap5, Now.AddSeconds(2));
        Assert.Equal(1, booth.SlipsWaiting);
        Assert.DoesNotContain(booth.Candidates(order, NameOf, Array.Empty<SessionRecord>(), 0.1, Now), n => n.Kind == NudgeKind.HumansSlip);

        // Tom crosses the line still 3rd: now it is a slip.
        var onLap6 = new List<HeardCar> { new("t1", "Jake", 1, 6), new("t2", "Mia", 2, 6), new("t3", "Tom", 3, 6) };
        booth.CheckSlips(onLap6, Now.AddSeconds(6));
        Assert.Equal(0, booth.SlipsWaiting);
        Assert.Contains(booth.Candidates(order, NameOf, Array.Empty<SessionRecord>(), 0.1, Now), n => n.Kind == NudgeKind.HumansSlip);

        // Tom gets past Mia: what the human said is true now, and the slip goes.
        var later = new List<BoothCar> { new("t1", 1, null), new("t3", 2, 900), new("t2", 3, 900) };
        Assert.DoesNotContain(booth.Candidates(later, NameOf, Array.Empty<SessionRecord>(), 0.1, Now), n => n.Kind == NudgeKind.HumansSlip);
    }

    [Fact]
    public void A_pass_the_human_called_before_the_loop_saw_it_is_never_a_slip()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        string NameOf(string t) => Field.First(c => c.Transponder == t).Name;
        var onLap5 = new List<HeardCar> { new("t1", "Jake", 1, 5), new("t2", "Mia", 2, 5), new("t3", "Tom", 3, 5) };
        booth.HumanSaid("Tom into second", onLap5, finished: false, Now);

        // Tom crosses the line in 2nd: the human was right.
        var onLap6 = new List<HeardCar> { new("t1", "Jake", 1, 6), new("t3", "Tom", 2, 6), new("t2", "Mia", 3, 5) };
        booth.CheckSlips(onLap6, Now.AddSeconds(5));

        Assert.Equal(0, booth.SlipsWaiting);
        var order = new List<BoothCar> { new("t1", 1, null), new("t3", 2, 900), new("t2", 3, 900) };
        Assert.DoesNotContain(booth.Candidates(order, NameOf, Array.Empty<SessionRecord>(), 0.1, Now), n => n.Kind == NudgeKind.HumansSlip);
    }

    [Theory]
    [InlineData(3, 5, 3, 6, 10, "Show")]
    [InlineData(3, 5, 3, 5, 10, "Wait")]
    [InlineData(3, 5, 2, 5, 10, "Drop")]
    [InlineData(3, 5, 3, 5, 50, "Drop")]
    public void A_slip_is_shown_waits_or_goes(int placeThen, int lapsThen, int placeNow, int lapsNow, int waitedSeconds, string expected) =>
        Assert.Equal(Enum.Parse<SlipState>(expected), HeardWords.SlipNow(new HeardCar("t3", "Tom", placeThen, lapsThen), 2, new HeardCar("t3", "Tom", placeNow, lapsNow), TimeSpan.FromSeconds(waitedSeconds)));

    [Fact]
    public void The_human_naming_the_winner_hands_over_the_after_the_flag_card_at_once()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        Assert.False(booth.Moment(RaceState.Finished, FlagState.Checkered, 10, null, null, Now).WinnerNamed);

        booth.HumanSaid("Jake wins it", Field.ToList(), finished: true, Now);

        Assert.True(booth.Moment(RaceState.Finished, FlagState.Checkered, 10, null, null, Now.AddSeconds(1)).WinnerNamed);

        // A new race forgets it.
        booth.FollowRace(2);
        Assert.False(booth.WinnerHeard);
    }

    [Fact]
    public void Words_are_used_then_dropped_unless_kept_for_the_night()
    {
        var fake = new FakeTranscriber();
        using var hearing = new HumanHearing(() => fake);
        var heard = new List<string>();
        hearing.Heard += heard.Add;

        hearing.Use(true);
        fake.Say("Jake leads");
        Assert.Equal(new[] { "Jake leads" }, heard);
        Assert.Empty(hearing.KeptTonight);

        hearing.KeepForTheNight = true;
        fake.Say("Mia second");
        Assert.Equal("Mia second", Assert.Single(hearing.KeptTonight).Words);

        hearing.Use(false);
        Assert.True(fake.Disposed);
        Assert.Empty(hearing.KeptTonight);
    }

    [Fact]
    public void A_pc_that_cant_recognise_speech_says_so()
    {
        using var hearing = new HumanHearing(() => null);
        hearing.Use(true);
        Assert.False(hearing.On);
        Assert.Contains("can't recognise speech", hearing.Problem);
    }

    [Fact]
    public void The_test_run_never_starts_a_real_recogniser()
    {
        using var hearing = HumanHearing.ForThisPc();
        hearing.Use(true);
        Assert.False(hearing.On);
    }

    [Fact]
    public void The_listening_mark_says_whether_words_are_kept()
    {
        Assert.Contains("aren't kept", HeardWords.ListeningMark(false));
        Assert.Contains("until 6am", HeardWords.ListeningMark(true));
    }

    [Fact]
    public void A_48k_frame_becomes_16k_sixteen_bit()
    {
        var frame = Enumerable.Repeat(0.5f, 960).ToArray();
        var bytes = WindowsTranscriber.To16k(frame, 48000);
        Assert.Equal(320 * 2, bytes.Length);
        Assert.Equal((short)(0.5 * 32767), BitConverter.ToInt16(bytes, 0));
    }

    [Fact]
    public void The_mic_hands_on_frames_only_while_not_deaf()
    {
        var source = new FrameSource();
        var mic = new BoothMic(_ => source, () => new EnergyTalkDetector(), () => 0);
        mic.Use(MicMode.Headset, "mic");
        int frames = 0;
        mic.FrameHeard += (_, _, _) => frames++;

        source.Send(new float[960]);
        mic.Deaf = true;
        source.Send(new float[960]);

        Assert.Equal(1, frames);
    }

    private sealed class FakeTranscriber : ITranscriber
    {
        public bool Disposed { get; private set; }

        public event Action<string>? Heard;

        public void Say(string words) => Heard?.Invoke(words);

        public void Listen(IReadOnlyList<string> words)
        {
        }

        public int Fed { get; private set; }

        public void Feed(float[] frame, int sampleRate, bool talking) => Fed++;

        public void Dispose() => Disposed = true;
    }

    private sealed class FrameSource : IMicSource
    {
        public int SampleRate => 48000;

        public event Action<float[]>? FrameReady;

        public event Action? Lost;

        public void Send(float[] frame) => FrameReady?.Invoke(frame);

        public void Start()
        {
        }

        public void Stop()
        {
        }

        public void Dispose() => Lost?.Invoke();
    }
}
