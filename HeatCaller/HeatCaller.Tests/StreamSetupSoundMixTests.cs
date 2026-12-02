using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace HeatCaller.Tests;

/// <summary>
/// Stream setup plan S9.2 (28 Nov 2026): the stream mix is a copy of the
/// room's on-air mix, with only the music that's safe to stream under it.
/// Fed by hand here - fake bus reads, fake music and crowd reads - so no
/// sound device is opened.
/// </summary>
[Collection(nameof(StreamSetupSoundMixTests))]
public sealed class StreamSetupSoundMixTests
{
    private const int Rate = StreamMix.SampleRate;

    /// <summary>A tenth of a second of the bus, interleaved stereo.</summary>
    private const int BusRead = Rate / 10 * 2;

    [Fact]
    public void Safe_music_goes_under_the_bus_on_the_stream()
    {
        var (run, sink, _) = NewRun();

        Feed(run, AudioLevels.Music, () => true, 0.2f, seconds: 1);
        var heard = BusSilence(run, sink, reads: 3);

        Assert.True(heard.Max(Math.Abs) > 0.05f, "the safe song should be on the stream");
    }

    [Fact]
    public void Music_not_marked_safe_to_stream_is_left_off()
    {
        var (run, sink, _) = NewRun();

        Feed(run, AudioLevels.Music, () => false, 0.2f, seconds: 1);
        var heard = BusSilence(run, sink, reads: 10);

        Assert.All(heard, s => Assert.Equal(0f, s));
    }

    [Fact]
    public void Music_from_an_output_that_cannot_say_is_left_off_and_the_crowd_goes_on()
    {
        var (run, sink, _) = NewRun();

        Feed(run, AudioLevels.Music, null, 0.2f, seconds: 1);
        Assert.All(BusSilence(run, sink, reads: 10), s => Assert.Equal(0f, s));

        Feed(run, AudioLevels.Crowd, null, 0.2f, seconds: 1);
        Assert.True(BusSilence(run, sink, reads: 3).Max(Math.Abs) > 0.05f, "the crowd should be on the stream");
    }

    [Fact]
    public void A_sink_that_has_gone_is_taken_off()
    {
        var (run, sink, _) = NewRun();
        var gone = new Sink { Gone = true };
        run.Add(gone);

        Assert.Equal(2, run.Listeners);
        BusSilence(run, sink, reads: 1);

        Assert.Equal(1, run.Listeners);
        Assert.NotEmpty(sink.Pcm);
    }

    [Fact]
    public void Nothing_is_turned_into_audio_while_nobody_is_listening()
    {
        var run = new StreamMix.Run(() => DateTime.UtcNow);

        // No sink: the mixer still levels and meters (the Sound light needs
        // it), and there is nothing to hand the sound to. Enough reads to
        // come through the voice's hold (bug hunt 31 S1).
        LoudReadsPastTheHold(run);

        Assert.Equal(0, run.Listeners);
        Assert.True(run.Reading(DateTime.UtcNow).PeakDb > -20);
    }

    [Fact]
    public void The_sound_light_says_silent_after_30_seconds_with_nothing_and_not_once_there_is_sound()
    {
        var (run, sink, clock) = NewRun();

        BusSilence(run, sink, reads: 1);
        clock.Now = clock.Now.AddSeconds(29);
        Assert.False(run.Reading(clock.Now).Silent);

        clock.Now = clock.Now.AddSeconds(1);
        var reading = run.Reading(clock.Now);
        Assert.True(reading.Silent);
        Assert.Equal(30, reading.SilentSeconds, 1);

        LoudReadsPastTheHold(run);
        reading = run.Reading(clock.Now);
        Assert.False(reading.Silent);
        Assert.Equal(0.0, reading.SilentSeconds);
        Assert.True(reading.On);
        Assert.Equal(1, reading.Listeners);
    }

    [Fact]
    public void An_off_air_line_is_left_off_the_stream_with_nobody_listening_along()
    {
        var stream = new Catcher();
        var mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2)) { ReadFully = true };
        mixer.AddMixerInput(new AudioBus.Clip(new Steady(0.1f, BusRead * 4), voice: true, offAir: false));
        mixer.AddMixerInput(new AudioBus.Clip(new Steady(0.3f, BusRead * 4), voice: true, offAir: true));
        var tapped = new AudioBus.Tapped(mixer);

        AudioBus.ListenForStream(stream);

        try
        {
            var room = new float[BusRead];
            tapped.Read(room, 0, room.Length);

            // The room hears both lines; the stream only the one cleared for it.
            Assert.All(room, s => Assert.Equal(0.4f, s, 4));
            Assert.All(stream.Heard, s => Assert.Equal(0.1f, s, 4));
            Assert.Equal(BusRead, stream.Heard.Count);
        }
        finally
        {
            AudioBus.StopListeningForStream(stream);
        }
    }

    [Fact]
    public void The_room_hears_the_same_whether_the_stream_mix_is_listening_or_not()
    {
        float[] ReadRoom(bool streaming)
        {
            var mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2)) { ReadFully = true };
            mixer.AddMixerInput(new AudioBus.Clip(new Steady(0.1f, BusRead), voice: false, offAir: false));
            mixer.AddMixerInput(new AudioBus.Clip(new Steady(0.2f, BusRead), voice: true, offAir: true));
            var tapped = new AudioBus.Tapped(mixer);
            var stream = new Catcher();

            if (streaming)
            {
                AudioBus.ListenForStream(stream);
            }

            try
            {
                var room = new float[BusRead];
                tapped.Read(room, 0, room.Length);
                return room;
            }
            finally
            {
                AudioBus.StopListeningForStream(stream);
            }
        }

        Assert.Equal(ReadRoom(streaming: false), ReadRoom(streaming: true));
    }

    [Fact]
    public void A_stream_listener_that_throws_is_taken_off_and_the_room_plays_on()
    {
        var mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2)) { ReadFully = true };
        mixer.AddMixerInput(new AudioBus.Clip(new Steady(0.1f, BusRead * 2), voice: false, offAir: false));
        var tapped = new AudioBus.Tapped(mixer);
        var thrower = new Catcher { Throw = true };
        AudioBus.ListenForStream(thrower);

        try
        {
            var room = new float[BusRead];
            Assert.Equal(BusRead, tapped.Read(room, 0, room.Length));
            Assert.All(room, s => Assert.Equal(0.1f, s, 4));

            thrower.Throw = false;
            tapped.Read(room, 0, room.Length);
            Assert.Empty(thrower.Heard);
        }
        finally
        {
            AudioBus.StopListeningForStream(thrower);
        }
    }

    private static (StreamMix.Run Run, Sink Sink, Clock Clock) NewRun()
    {
        var clock = new Clock();
        var run = new StreamMix.Run(() => clock.Now);
        var sink = new Sink();
        run.Add(sink);
        return (run, sink, clock);
    }

    /// <summary>A bed's device reads, a tenth of a second at a time, through the same gate the taps use.</summary>
    private static void Feed(StreamMix.Run run, AudioLevels.Meter meter, Func<bool>? onStream, float level, double seconds)
    {
        for (var i = 0; i < seconds * 10; i++)
        {
            var read = Stereo(level, BusRead);
            StreamMix.OfferTo(run, meter, onStream, read, 0, read.Length, Rate, 2);
        }

        // OfferTo only queues (the mixer thread's job is to take them); here
        // the test is the mixer thread.
        run.Drain();
    }

    /// <summary>Silent bus reads - the clock - and the stream's samples that came out, as floats.</summary>
    private static float[] BusSilence(StreamMix.Run run, Sink sink, int reads)
    {
        sink.Pcm.Clear();

        for (var i = 0; i < reads; i++)
        {
            run.Process(StreamMix.Run.BusSource, new float[BusRead], Rate, 2);
        }

        return sink.Pcm.SelectMany(b => Enumerable.Range(0, b.Length / 2).Select(i => BitConverter.ToInt16(b, i * 2) / 32768f)).ToArray();
    }

    private static float[] Stereo(float level, int count) => Enumerable.Repeat(level, count).ToArray();

    /// <summary>
    /// Loud bus reads until they have come out of the voice's hold
    /// (StreamSound.VoiceHold, bug hunt 31 S1): one read used to be enough,
    /// and now the bus comes out VoiceHold (0.35 s) after it goes in.
    /// </summary>
    private static void LoudReadsPastTheHold(StreamMix.Run run)
    {
        var reads = (int)Math.Ceiling(StreamSound.VoiceHold * 10) + 1;

        for (var i = 0; i < reads; i++)
        {
            run.Process(StreamMix.Run.BusSource, Stereo(0.3f, BusRead), Rate, 2);
        }
    }

    private sealed class Clock
    {
        public DateTime Now { get; set; } = new(2026, 11, 28, 19, 0, 0, DateTimeKind.Utc);
    }

    private sealed class Sink : StreamMix.ISink
    {
        public List<byte[]> Pcm { get; } = new();

        public bool Gone { get; init; }

        public bool Offer(byte[] pcm)
        {
            if (Gone)
            {
                return false;
            }

            Pcm.Add(pcm);
            return true;
        }
    }

    private sealed class Catcher : AudioBus.IMixListener
    {
        public List<float> Heard { get; } = new();

        public bool Throw { get; set; }

        public void Mixed(float[] buffer, int offset, int count)
        {
            if (Throw)
            {
                throw new InvalidOperationException("a listener that breaks");
            }

            Heard.AddRange(buffer.Skip(offset).Take(count));
        }
    }

    /// <summary>A steady level for so many samples, then the end.</summary>
    private sealed class Steady : ISampleProvider
    {
        private readonly float _level;
        private int _left;

        public Steady(float level, int samples)
        {
            _level = level;
            _left = samples;
        }

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);

        public int Read(float[] buffer, int offset, int count)
        {
            var n = Math.Min(count, _left);

            for (var i = 0; i < n; i++)
            {
                buffer[offset + i] = _level;
            }

            _left -= n;
            return n;
        }
    }
}
