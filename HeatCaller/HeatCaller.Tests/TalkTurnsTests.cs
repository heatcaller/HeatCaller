using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// The human's turns at the mic (co-announcer plan, phase 2 step 1): when
/// HeatCaller waits, when a breath lets a nudge into the ear, when it may
/// talk again, and when it lets go of a mic that never stops "talking".
/// </summary>
public class TalkTurnsTests
{
    private const int FrameMs = 20;

    /// <summary>Feeds talk (true) or quiet (false) for a length of time and returns every change.</summary>
    private static List<TalkChange> Run(TalkTurns turns, ref long at, bool voice, int ms)
    {
        var changes = new List<TalkChange>();
        for (int i = 0; i < ms / FrameMs; i++)
        {
            at += FrameMs;
            var c = turns.Feed(voice, at);
            if (c != TalkChange.None)
            {
                changes.Add(c);
            }
        }

        return changes;
    }

    [Fact]
    public void Talking_holds_the_turn_and_a_long_enough_quiet_hands_it_back()
    {
        var turns = new TalkTurns();
        long at = 0;

        Assert.Empty(Run(turns, ref at, false, 1000));
        Assert.Equal(new[] { TalkChange.StartedTalking }, Run(turns, ref at, true, 2000));
        Assert.True(turns.Talking);

        Assert.Equal(new[] { TalkChange.BreathPause, TalkChange.QuietAgain }, Run(turns, ref at, false, 2000));
        Assert.False(turns.Talking);
    }

    [Fact]
    public void A_breath_keeps_the_turn_with_the_human_and_is_said_once()
    {
        var turns = new TalkTurns();
        long at = 0;
        Run(turns, ref at, true, 1500);

        Assert.Equal(new[] { TalkChange.BreathPause }, Run(turns, ref at, false, 1200));
        Assert.True(turns.Talking);

        // Talking again after the breath is the same turn, not a new start.
        Assert.Empty(Run(turns, ref at, true, 1000));
        Assert.True(turns.Talking);

        // A short gap between words is no breath at all.
        Assert.Empty(Run(turns, ref at, false, 300));
    }

    [Fact]
    public void A_cough_or_a_click_shorter_than_the_onset_does_not_hold_the_queue()
    {
        var turns = new TalkTurns();
        long at = 0;

        for (int i = 0; i < 20; i++)
        {
            Assert.Empty(Run(turns, ref at, true, 100));
            Assert.Empty(Run(turns, ref at, false, 400));
        }

        Assert.False(turns.Talking);
    }

    [Fact]
    public void A_mic_that_never_stops_talking_is_let_go_of_until_it_is_quiet()
    {
        var turns = new TalkTurns();
        long at = 0;

        Assert.Equal(new[] { TalkChange.StartedTalking, TalkChange.LetGo }, Run(turns, ref at, true, 120_000));
        Assert.False(turns.Talking);
        Assert.True(turns.LetGoOf);

        // A short dip in the noise doesn't bring it back.
        Assert.Empty(Run(turns, ref at, false, 500));
        Assert.Empty(Run(turns, ref at, true, 5000));
        Assert.False(turns.Talking);

        // Real quiet does; after it, talk counts again.
        Assert.Empty(Run(turns, ref at, false, 2000));
        Assert.False(turns.LetGoOf);
        Assert.Contains(TalkChange.StartedTalking, Run(turns, ref at, true, 1000));
    }

    [Fact]
    public void Cars_going_past_make_gaps_like_breaths_and_are_still_let_go_of()
    {
        // Engine noise in bursts: a car for a second, a gap a third of a
        // second long, again and again, with never a 1.5 s pause.
        var turns = new TalkTurns();
        long at = 0;
        var all = new List<TalkChange>();

        for (int i = 0; i < 100; i++)
        {
            all.AddRange(Run(turns, ref at, true, 1000));
            all.AddRange(Run(turns, ref at, false, 300));
        }

        Assert.Contains(TalkChange.LetGo, all);
        Assert.False(turns.Talking);
    }

    [Fact]
    public void A_person_who_pauses_between_sentences_is_never_let_go_of()
    {
        var turns = new TalkTurns();
        long at = 0;
        var all = new List<TalkChange>();

        // Ten minutes of calling, a 1.6 s pause every 20 s.
        for (int i = 0; i < 30; i++)
        {
            all.AddRange(Run(turns, ref at, true, 20_000));
            all.AddRange(Run(turns, ref at, false, 1600));
        }

        Assert.DoesNotContain(TalkChange.LetGo, all);
        Assert.Equal(30, all.Count(c => c == TalkChange.StartedTalking));
        Assert.Equal(30, all.Count(c => c == TalkChange.QuietAgain));
    }

    [Fact]
    public void Reset_forgets_the_turn()
    {
        var turns = new TalkTurns();
        long at = 0;
        Run(turns, ref at, true, 1000);
        Assert.True(turns.Talking);

        turns.Reset();
        Assert.False(turns.Talking);
        Assert.False(turns.LetGoOf);
        Assert.Equal(new[] { TalkChange.StartedTalking }, Run(turns, ref at, true, 1000));
    }

    [Fact]
    public void The_energy_detector_hears_a_voice_over_a_steady_room_and_not_the_room_itself()
    {
        const int rate = 16000;
        const int frame = rate / 50;
        var detector = new EnergyTalkDetector();
        var random = new Random(7);

        float[] Room() => Enumerable.Range(0, frame).Select(_ => (float)((random.NextDouble() - 0.5) * 0.02)).ToArray();
        float[] Voice(int n) => Enumerable.Range(0, frame)
            .Select(i => (float)(0.3 * Math.Sin(2 * Math.PI * 600 * (n * frame + i) / rate)) + (float)((random.NextDouble() - 0.5) * 0.02))
            .ToArray();

        int heardRoom = 0;
        for (int f = 0; f < 500; f++)
        {
            if (detector.IsTalking(Room(), rate))
            {
                heardRoom++;
            }
        }

        Assert.True(heardRoom <= 5, $"heard the room as talk in {heardRoom} of 500 frames");

        int heardVoice = 0;
        for (int f = 0; f < 50; f++)
        {
            if (detector.IsTalking(Voice(f), rate))
            {
                heardVoice++;
            }
        }

        Assert.True(heardVoice >= 48, $"heard the voice in {heardVoice} of 50 frames");
    }

    [Fact]
    public void The_energy_detector_lets_a_steady_engine_become_the_room()
    {
        const int rate = 16000;
        const int frame = rate / 50;
        var detector = new EnergyTalkDetector();

        // A loud steady hum in the voice band, switched on after a quiet room.
        float[] Quiet() => new float[frame];
        float[] Hum(int n) => Enumerable.Range(0, frame).Select(i => (float)(0.2 * Math.Sin(2 * Math.PI * 400 * (n * frame + i) / rate))).ToArray();

        for (int f = 0; f < 50; f++)
        {
            detector.IsTalking(Quiet(), rate);
        }

        // It is heard as talk at first, then, within two minutes, it is the room.
        Assert.True(detector.IsTalking(Hum(0), rate));
        bool stillTalk = true;
        for (int f = 1; f < 50 * 120; f++)
        {
            stillTalk = detector.IsTalking(Hum(f), rate);
        }

        Assert.False(stillTalk);
    }

    [Fact]
    public void The_energy_detector_hears_no_talk_in_silence_or_an_empty_frame()
    {
        var detector = new EnergyTalkDetector();
        Assert.False(detector.IsTalking(new float[320], 16000));
        Assert.False(detector.IsTalking(ReadOnlySpan<float>.Empty, 16000));
        Assert.False(detector.IsTalking(new float[320], 0));
    }
}
