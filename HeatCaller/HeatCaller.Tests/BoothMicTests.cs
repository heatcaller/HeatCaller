using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// The announcer's mic (co-announcer plan, phase 2 step 2): off by default,
/// listening only to the mic picked, letting go when it is unplugged, and
/// never leaving a turn open behind a mic that has gone.
/// </summary>
public class BoothMicTests
{
    /// <summary>A mic that hands over whatever frames the test pushes.</summary>
    private sealed class FakeMic : IMicSource
    {
        public int SampleRate => 16000;

        public bool Started { get; private set; }

        public bool Disposed { get; private set; }

        public event Action<float[]>? FrameReady;

        public event Action? Lost;

        public void Push(bool talk) => FrameReady?.Invoke(new[] { talk ? 1f : 0f });

        public void Unplug() => Lost?.Invoke();

        public void Start() => Started = true;

        public void Stop() => Started = false;

        public void Dispose() => Disposed = true;
    }

    /// <summary>Talk when the frame's first sample is loud.</summary>
    private sealed class FakeDetector : ITalkDetector
    {
        public bool IsTalking(ReadOnlySpan<float> frame, int sampleRate) => frame.Length > 0 && frame[0] > 0.5f;
    }

    private sealed class Rig
    {
        public long Now;
        public readonly List<FakeMic> Opened = new();
        public readonly List<TalkChange> Changes = new();
        public bool Refuse;
        public readonly BoothMic Mic;

        public Rig()
        {
            Mic = new BoothMic(id =>
            {
                if (Refuse)
                {
                    throw new InvalidOperationException("not here");
                }

                var m = new FakeMic();
                Opened.Add(m);
                return m;
            }, () => new FakeDetector(), () => Now);
            Mic.TurnChanged += Changes.Add;
        }

        public FakeMic Last => Opened[^1];

        public void Talk(bool talk, int ms)
        {
            for (int i = 0; i < ms / 20; i++)
            {
                Now += 20;
                Last.Push(talk);
            }
        }
    }

    [Fact]
    public void The_mic_is_off_until_one_is_picked()
    {
        var settings = new AppSettings();
        Assert.Equal(MicMode.Off, settings.CoAnnouncerMicMode);
        Assert.Equal(string.Empty, settings.CoAnnouncerMicId);
        Assert.False(settings.CoAnnouncerMicCantHearSpeakers);

        var rig = new Rig();
        rig.Mic.Use(MicMode.Off, "mic-1");
        rig.Mic.Use(MicMode.Headset, "");
        Assert.Empty(rig.Opened);
        Assert.False(rig.Mic.Listening);
    }

    [Fact]
    public void A_picked_mic_is_listened_to_and_the_turns_are_raised()
    {
        var rig = new Rig();
        rig.Mic.Use(MicMode.Headset, "mic-1");
        Assert.True(rig.Mic.Listening);
        Assert.True(rig.Last.Started);

        rig.Talk(true, 1000);
        Assert.True(rig.Mic.Talking);
        rig.Talk(false, 2000);
        Assert.False(rig.Mic.Talking);
        Assert.Equal(new[] { TalkChange.StartedTalking, TalkChange.BreathPause, TalkChange.QuietAgain }, rig.Changes);
    }

    [Fact]
    public void An_unplugged_mic_ends_the_turn_and_stops_listening_and_is_never_swapped()
    {
        var rig = new Rig();
        rig.Mic.Use(MicMode.Headset, "mic-1");
        rig.Talk(true, 1000);
        var mic = rig.Last;

        mic.Unplug();
        Assert.True(rig.Mic.Unplugged);
        Assert.False(rig.Mic.Listening);
        Assert.False(rig.Mic.Talking);
        Assert.Equal(TalkChange.QuietAgain, rig.Changes[^1]);
        Assert.True(mic.Disposed);
        Assert.Single(rig.Opened);

        // Its frames, should any still come, are not heard.
        mic.Push(true);
        Assert.False(rig.Mic.Talking);
    }

    [Fact]
    public void A_mic_that_isnt_there_is_marked_unplugged_and_tried_again_when_asked()
    {
        var rig = new Rig { Refuse = true };
        rig.Mic.Use(MicMode.Headset, "mic-1");
        Assert.True(rig.Mic.Unplugged);
        Assert.False(rig.Mic.Listening);

        rig.Refuse = false;
        rig.Mic.TryAgain();
        Assert.False(rig.Mic.Unplugged);
        Assert.True(rig.Mic.Listening);
        Assert.Equal(MicMode.Headset, rig.Mic.Mode);
        Assert.Equal("mic-1", rig.Mic.DeviceId);
    }

    [Fact]
    public void Picking_the_same_mic_again_does_not_reopen_it_and_a_new_one_closes_the_old()
    {
        var rig = new Rig();
        rig.Mic.Use(MicMode.Headset, "mic-1");
        rig.Mic.Use(MicMode.Headset, "mic-1");
        Assert.Single(rig.Opened);

        var first = rig.Last;
        rig.Mic.Use(MicMode.MixerAux, "mic-2");
        Assert.True(first.Disposed);
        Assert.Equal(2, rig.Opened.Count);

        rig.Mic.Use(MicMode.Off, "mic-2");
        Assert.True(rig.Last.Disposed);
        Assert.False(rig.Mic.Listening);
    }

    [Fact]
    public void A_deaf_mic_keeps_the_turn_as_it_was()
    {
        var rig = new Rig();
        rig.Mic.Use(MicMode.MainMix, "mic-1");
        rig.Talk(true, 1000);

        // HeatCaller on the speakers: the main mix would hear it, so the turn stays as it was.
        rig.Mic.Deaf = true;
        rig.Talk(false, 5000);
        Assert.True(rig.Mic.Talking);

        rig.Mic.Deaf = false;
        rig.Talk(false, 2000);
        Assert.False(rig.Mic.Talking);
    }

    [Theory]
    [InlineData(MicMode.Off, true, false, false, false, false, "Not listening.")]
    [InlineData(MicMode.Headset, false, false, false, false, false, "Pick a mic to listen to.")]
    [InlineData(MicMode.Headset, true, true, false, false, false, "The mic isn't plugged in. HeatCaller isn't listening.")]
    [InlineData(MicMode.Headset, true, false, false, true, false, "The mic sounds like noise. HeatCaller isn't waiting on it.")]
    [InlineData(MicMode.Headset, true, false, true, false, false, "Hearing you.")]
    [InlineData(MicMode.Headset, true, false, true, false, true, "Hearing you. HeatCaller is waiting.")]
    [InlineData(MicMode.MixerAux, true, false, false, false, false, "Listening.")]
    public void The_mark_says_what_HeatCaller_hears(MicMode mode, bool picked, bool unplugged, bool talking, bool letGo, bool waiting, string expected)
    {
        Assert.Equal(expected, MicWords.Mark(mode, picked, unplugged, talking, letGo, waiting));
    }

    [Fact]
    public void The_test_run_never_sees_a_real_mic()
    {
        Assert.True(AudioBus.Silent);
        Assert.Empty(SoundDevices.Mics());
        Assert.Empty(SoundDevices.Outputs());
        Assert.Null(SoundDevices.SpeakersId());
        Assert.Null(SoundDevices.Find("anything"));
    }
}
