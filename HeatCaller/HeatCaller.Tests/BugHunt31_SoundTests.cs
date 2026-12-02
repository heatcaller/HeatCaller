namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 31 (1 Dec 2026), the stream's sound - fixer S.
///
/// S1: on the stream and on listening along, the music and the crowd ran
/// about 0.35 s behind the announcer, so the dip under a ready-made call
/// came after its first words. The voice is now held to meet them
/// (StreamSound.VoiceHold); the room's own sound is not touched.
/// </summary>
public sealed class BugHunt31_SoundTests
{
    private const int Rate = StreamMix.SampleRate;

    /// <summary>One output read: a tenth of a second, mono.</summary>
    private const int Tenth = Rate / 10;

    [Fact]
    public void S1_the_voice_is_held_by_the_beds_lag_less_how_far_ahead_the_music_reads()
    {
        // Bed lead 0.5 s, less half a 100 ms read (0.45 s on average),
        // less the music reading 300 ms ahead of its speaker against the
        // bus's 200 ms.
        Assert.Equal(0.35, StreamSound.VoiceHoldSeconds(0.5, 400, 4, 300, 3), 6);
        Assert.Equal(
            StreamSound.VoiceHoldSeconds(ListenStream.BedLeadSeconds, MusicPlayer.BedLatencyMs, MusicPlayer.BedBuffers, AudioBus.OutputLatencyMs, AudioBus.OutputBuffers),
            StreamSound.VoiceHold,
            6);
        Assert.True(StreamSound.VoiceHold > 0.2, "the voice should be held, or the dip comes late on the stream");

        // Never a negative hold, whatever the buffers.
        Assert.Equal(0.0, StreamSound.VoiceHoldSeconds(0.1, 2000, 2, 100, 1));
    }

    [Fact]
    public void S1_a_hold_delays_by_exactly_its_length_across_uneven_reads_and_none_passes_straight_through()
    {
        var hold = new StreamSound.Hold(0.01, 1000);
        Assert.Equal(10, hold.Samples);

        var input = Enumerable.Range(1, 37).Select(i => (float)i).ToArray();
        var output = new List<float>();
        var at = 0;

        foreach (var size in new[] { 3, 11, 1, 15, 7 })
        {
            var read = input.Skip(at).Take(size).ToArray();
            hold.Process(read);
            output.AddRange(read);
            at += size;
        }

        Assert.Equal(Enumerable.Repeat(0f, 10).Concat(input.Take(27)), output);

        var none = new StreamSound.Hold(0, 1000);
        var same = new[] { 0.5f, -0.5f };
        none.Process(same);
        Assert.Equal(new[] { 0.5f, -0.5f }, same);
    }

    [Fact]
    public void S1_a_bus_read_comes_out_of_the_stream_mix_after_the_voice_hold()
    {
        var run = new StreamMix.Run(() => DateTime.UtcNow);
        var sink = new Sink();
        run.Add(sink);

        for (var i = 0; i < 10; i++)
        {
            run.Process(StreamMix.Run.BusSource, Stereo(i >= 2 ? 0.3f : 0f), Rate, 2);
        }

        var heard = sink.Left();
        var first = Array.FindIndex(heard, s => s > 0.1f);

        Assert.Equal((2 * Tenth) + new StreamSound.Hold(StreamSound.VoiceHold, Rate).Samples, first);
    }

    /// <summary>
    /// The room as the devices read it: the music's output reads 0.3 s
    /// before its speaker plays, the bus's 0.2 s. A ready-made call's words
    /// and the music's dip both reach the room at 2.0 s and both end at
    /// 3.5 s. On the stream the two must line up too - before the fix the
    /// call's first 0.3 to 0.4 s went out over the music at full level, and
    /// the music stayed down that long after it ended.
    ///
    /// The stream's leveller changes the overall level as it goes, so the
    /// test does not judge by how loud a sample is. The music is a tone at a
    /// quarter of the sample rate and the voice one at half of it; the two
    /// are pulled apart again from what the stream sends, and the test finds
    /// where the voice starts and stops and where the music steps down and
    /// back up.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void S1_the_music_dip_lands_with_the_words_on_the_stream(bool musicReadFirst)
    {
        const float music = 0.08f, dipped = 0.02f, voice = 0.12f;
        var run = new StreamMix.Run(() => DateTime.UtcNow);
        var sink = new Sink();
        run.Add(sink);

        static bool Calling(double roomSeconds) => roomSeconds >= 1.999 && roomSeconds < 3.499;

        for (var tick = 0; tick < 70; tick++)
        {
            var first = (long)tick * Tenth;
            var musicRead = Tone(first, Calling((tick * 0.1) + 0.3) ? dipped : music, f => (f / 2) % 2 == 0 ? 1 : -1);
            var busRead = Tone(first, Calling((tick * 0.1) + 0.2) ? voice : 0f, f => f % 2 == 0 ? 1 : -1);

            if (musicReadFirst)
            {
                run.Process(StreamMix.Run.MusicSource, musicRead, Rate, 2);
            }

            run.Process(StreamMix.Run.BusSource, busRead, Rate, 2);

            if (!musicReadFirst)
            {
                run.Process(StreamMix.Run.MusicSource, musicRead, Rate, 2);
            }
        }

        var heard = sink.Left();

        // Four samples at a time: how loud the music's tone is (either
        // phase of it) and how loud the voice's tone is.
        var windows = heard.Length / 4;
        var m = new double[windows];
        var v = new double[windows];

        for (var w = 0; w < windows; w++)
        {
            var (a, b, c, d) = (heard[w * 4], heard[(w * 4) + 1], heard[(w * 4) + 2], heard[(w * 4) + 3]);
            var cos = (a + b - c - d) / 4.0;
            var sin = (a - b - c + d) / 4.0;
            m[w] = Math.Sqrt((cos * cos) + (sin * sin));
            v[w] = Math.Abs(a - b + c - d) / 4.0;
        }

        var loudest = v.Max();
        Assert.True(loudest > 0.05, "the call should be on the stream");

        var voiceOn = Array.FindIndex(v, x => x > loudest * 0.3);
        var voiceOff = Array.FindIndex(v, voiceOn, x => x < loudest * 0.3);

        // The music steps down to a quarter and back up; a few windows back
        // is well clear of the window the step falls in.
        const int back = 4;
        var start = (int)(1.0 * Rate / 4);
        var dipOn = Enumerable.Range(start, windows - start).First(w => m[w] < m[w - back] * 0.5);
        var musicBack = Enumerable.Range(dipOn + back, windows - dipOn - back).First(w => m[w] > m[w - back] * 2);

        var most = 0.06 * Rate / 4;

        Assert.True(Math.Abs(dipOn - voiceOn) <= most, $"the music dipped {(dipOn - voiceOn) * 4.0 / Rate:0.00} s after the call started");
        Assert.True(Math.Abs(musicBack - voiceOff) <= most, $"the music came back {(musicBack - voiceOff) * 4.0 / Rate:0.00} s after the call ended");
    }

    /// <summary>One read of a tone, stereo: <paramref name="sign"/> of each frame, counted from the start of the run.</summary>
    private static float[] Tone(long firstFrame, float level, Func<long, int> sign)
    {
        var read = new float[Tenth * 2];

        for (var f = 0; f < Tenth; f++)
        {
            read[f * 2] = read[(f * 2) + 1] = level * sign(firstFrame + f);
        }

        return read;
    }

    [Fact]
    public void S1_a_caption_on_the_phones_is_timed_to_the_held_words()
    {
        var sent = new List<ListenSegment>();
        var run = new ListenStream.Run(segment =>
        {
            lock (sent)
            {
                sent.Add(segment);
            }
        });

        run.Caption("Green flag!");
        run.Start();

        try
        {
            for (var i = 0; i < 80; i++)
            {
                run.Mixed(Stereo(0.4f * (i % 2 == 0 ? 1 : -1)), 0, Tenth * 2);
            }

            var until = DateTime.UtcNow.AddSeconds(30);

            while (DateTime.UtcNow < until)
            {
                lock (sent)
                {
                    if (sent.Count >= 1)
                    {
                        break;
                    }
                }

                Thread.Sleep(50);
            }
        }
        finally
        {
            run.Stop();
        }

        ListenCaption caption;

        lock (sent)
        {
            Assert.NotEmpty(sent);
            caption = Assert.Single(sent[0].Captions);
        }

        Assert.Equal("Green flag!", caption.Text);
        Assert.InRange(caption.AtSeconds, StreamSound.VoiceHold - 0.06, StreamSound.VoiceHold + 0.06);
    }

    /// <summary>
    /// Listening along holds the voice too. A call from 2.0 s to 2.7 s on
    /// the bus, then quiet: held, it runs on past the 3 s cut into the
    /// second segment, which is sent; not held, that segment is quiet and
    /// thrown away. A last call at 10 s marks the end.
    /// </summary>
    [Fact]
    public void S1_listening_along_holds_the_voice_as_the_stream_does()
    {
        var sent = new List<ListenSegment>();
        var run = new ListenStream.Run(segment =>
        {
            lock (sent)
            {
                sent.Add(segment);
            }
        });

        run.Start();

        try
        {
            for (var i = 0; i < 140; i++)
            {
                var calling = (i >= 20 && i < 27) || (i >= 100 && i < 105);
                run.Mixed(Stereo(calling ? 0.4f * (i % 2 == 0 ? 1 : -1) : 0f), 0, Tenth * 2);
            }

            var until = DateTime.UtcNow.AddSeconds(30);

            while (DateTime.UtcNow < until)
            {
                lock (sent)
                {
                    if (sent.Any(s => s.Number >= 3))
                    {
                        break;
                    }
                }

                Thread.Sleep(50);
            }
        }
        finally
        {
            run.Stop();
        }

        lock (sent)
        {
            Assert.Contains(sent, s => s.Number >= 3);
            Assert.True(sent.Count(s => s.Number < 3) >= 2, $"only segments {string.Join(", ", sent.Select(s => s.Number))} were sent: the call was not held");
        }
    }

    private static float[] Stereo(float level) => Enumerable.Repeat(level, Tenth * 2).ToArray();

    private sealed class Sink : StreamMix.ISink
    {
        private readonly List<byte[]> _pcm = new();

        public bool Offer(byte[] pcm)
        {
            _pcm.Add(pcm);
            return true;
        }

        /// <summary>The left channel of everything sent, as floats.</summary>
        public float[] Left() =>
            _pcm.SelectMany(b => Enumerable.Range(0, b.Length / 4).Select(i => BitConverter.ToInt16(b, i * 4) / 32768f)).ToArray();
    }
}
