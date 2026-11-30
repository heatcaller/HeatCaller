using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// Stream setup plan S9 and S10.1 (28 Nov 2026): the Safe to stream rule, the
/// Stream page's words for the songs left off, and the stream mix's level
/// rules - all pure, so they are held here without any sound device.
/// </summary>
public sealed class StreamSetupSoundTests
{
    private const int Rate = StreamMix.SampleRate;

    // --- Safe to stream ----------------------------------------------------

    [Fact]
    public void HeatCallers_own_beds_are_safe_to_stream_until_somebody_says_otherwise()
    {
        // Bug hunt 25 #50: one of ours is told by its shipped file name, not by the Included label alone.
        Assert.True(StreamMusic.IsSafe(new MusicTrack { Title = "Prime Time", FilePath = "C:/Music/Broadcast Song 1.mp3", IsBuiltIn = true }));
        Assert.False(StreamMusic.IsSafe(new MusicTrack { Title = "Prime Time", FilePath = "C:/Music/Broadcast Song 1.mp3", IsBuiltIn = true, SafeToStream = false }));
    }

    [Fact]
    public void A_file_the_club_added_is_not_safe_to_stream_until_it_is_ticked()
    {
        Assert.False(StreamMusic.IsSafe(new MusicTrack { Title = "Thunderstruck" }));
        Assert.True(StreamMusic.IsSafe(new MusicTrack { Title = "Our own jingle", SafeToStream = true }));
    }

    [Fact]
    public void Music_nobody_can_name_is_not_safe_to_stream() =>
        Assert.False(StreamMusic.IsSafe(null));

    [Fact]
    public void The_tick_is_kept_in_music_json_and_an_old_file_without_it_reads_as_the_default()
    {
        var settings = new MusicSettings
        {
            Tracks =
            {
                new MusicTrack { Title = "Mine", SafeToStream = true },
                new MusicTrack { Title = "Pit Lane Song 1", IsBuiltIn = true, SafeToStream = false },
                new MusicTrack { Title = "Untouched", FilePath = "C:/Music/Podium Song 1.mp3", IsBuiltIn = true },
            },
        };

        var back = JsonSerializer.Deserialize<MusicSettings>(JsonSerializer.Serialize(settings))!;

        Assert.Equal(new bool?[] { true, false, null }, back.Tracks.Select(t => t.SafeToStream).ToArray());
        Assert.Equal(new[] { true, false, true }, back.Tracks.Select(StreamMusic.IsSafe).ToArray());

        // A music.json written before the tick existed.
        var old = JsonSerializer.Deserialize<MusicSettings>(
            "{\"Tracks\":[{\"Title\":\"Broadcast Song 1\",\"FilePath\":\"C:/Music/Broadcast Song 1.mp3\",\"IsBuiltIn\":true},{\"Title\":\"Club song\",\"IsBuiltIn\":false}]}")!;

        Assert.All(old.Tracks, t => Assert.Null(t.SafeToStream));
        Assert.Equal(new[] { true, false }, old.Tracks.Select(StreamMusic.IsSafe).ToArray());
    }

    [Fact]
    public void The_stream_page_counts_the_songs_left_off()
    {
        var tracks = new[]
        {
            new MusicTrack { Title = "Chrome Apex", FilePath = "C:/Music/Classic Song 1.mp3", IsBuiltIn = true },
            new MusicTrack { Title = "A" },
            new MusicTrack { Title = "B" },
            new MusicTrack { Title = "C", SafeToStream = true },
            new MusicTrack { Title = "D" },
            new MusicTrack { Title = "E" },
        };

        Assert.Equal(4, StreamMusic.LeftOffCount(tracks));
        Assert.Equal("4 songs won't go on the stream (not marked safe to stream)", StreamMusic.LeftOffWords(tracks));
        Assert.Equal("1 song won't go on the stream (not marked safe to stream)", StreamMusic.LeftOffWords(1));
    }

    [Fact]
    public void Nothing_is_said_when_every_song_is_safe()
    {
        Assert.Null(StreamMusic.LeftOffWords(new[] { new MusicTrack { FilePath = "C:/Music/Pit Lane Song 2.mp3", IsBuiltIn = true } }));
        Assert.Null(StreamMusic.LeftOffWords(0));
        Assert.Null(StreamMusic.LeftOffWords((IEnumerable<MusicTrack?>?)null));
    }

    [Fact]
    public void Music_that_cannot_say_whether_it_is_safe_stays_off_the_stream_and_the_crowd_goes_on()
    {
        Assert.False(StreamMix.OnStream(music: true, onStream: null));
        Assert.True(StreamMix.OnStream(music: false, onStream: null));
        Assert.True(StreamMix.OnStream(music: true, onStream: () => true));
        Assert.False(StreamMix.OnStream(music: true, onStream: () => throw new InvalidOperationException()));
    }

    // --- Level rules ---------------------------------------------------------

    [Fact]
    public void Silence_is_never_turned_up()
    {
        Assert.Equal(3.0, StreamSound.NextGainDb(3.0, null, 0.1));
        Assert.Equal(StreamSound.MaxGainDb, StreamSound.NextGainDb(40, null, 0.1));
    }

    [Fact]
    public void The_gain_rides_up_slowly_and_comes_down_quicker()
    {
        // Quiet: wants +10 dB, gets only the up rate's worth in a tenth of a second.
        Assert.Equal(StreamSound.UpDbPerSecond * 0.1, StreamSound.NextGainDb(0, -24, 0.1), 6);

        // Loud: wants -10 dB, comes down at the down rate.
        Assert.Equal(-StreamSound.DownDbPerSecond * 0.1, StreamSound.NextGainDb(0, -4, 0.1), 6);

        // Close enough: lands exactly.
        Assert.Equal(0.05, StreamSound.NextGainDb(0, -14.05, 1), 6);
    }

    [Fact]
    public void The_gain_never_passes_its_limits()
    {
        var gain = 0.0;

        for (var i = 0; i < 1000; i++)
        {
            gain = StreamSound.NextGainDb(gain, -60, 0.1);
        }

        Assert.Equal(StreamSound.MaxGainDb, gain, 6);

        for (var i = 0; i < 1000; i++)
        {
            gain = StreamSound.NextGainDb(gain, 10, 0.1);
        }

        Assert.Equal(StreamSound.MinGainDb, gain, 6);
    }

    [Fact]
    public void No_sound_for_30_seconds_is_silent_and_less_is_not()
    {
        var started = new DateTime(2026, 11, 28, 19, 0, 0, DateTimeKind.Utc);

        Assert.False(StreamSound.IsSilent(null, started, started.AddSeconds(29)));
        Assert.True(StreamSound.IsSilent(null, started, started.AddSeconds(30)));
        Assert.False(StreamSound.IsSilent(started.AddSeconds(20), started, started.AddSeconds(49)));
        Assert.True(StreamSound.IsSilent(started.AddSeconds(20), started, started.AddSeconds(50)));
    }

    [Fact]
    public void A_steady_mix_is_brought_to_minus_14_LUFS()
    {
        var leveller = new StreamSound.Leveller(Rate);

        // About -24.4 LUFS in: wants about +10 dB, which takes seven seconds to ride up.
        var sine = Sine(0.06, seconds: 20);
        leveller.Process(sine, sine.Length);

        Assert.InRange(leveller.GainDb, 9, 11.5);
        Assert.InRange(leveller.OutputLufs!.Value, StreamSound.TargetLufs - 0.3, StreamSound.TargetLufs + 0.3);
    }

    [Fact]
    public void A_very_quiet_mix_is_lifted_no_more_than_the_limit()
    {
        var leveller = new StreamSound.Leveller(Rate);
        var sine = Sine(0.01, seconds: 20);
        leveller.Process(sine, sine.Length);

        Assert.Equal(StreamSound.MaxGainDb, leveller.GainDb, 6);
        Assert.True(leveller.OutputLufs < StreamSound.TargetLufs - 6);
    }

    [Fact]
    public void Silence_leaves_the_gain_where_it_was()
    {
        var leveller = new StreamSound.Leveller(Rate);
        var quiet = new float[Rate * 10];
        leveller.Process(quiet, quiet.Length);

        Assert.Equal(0.0, leveller.GainDb);
        Assert.Null(leveller.OutputLufs);
    }

    [Fact]
    public void A_loud_call_after_a_quiet_stretch_never_goes_over_the_ceiling()
    {
        var leveller = new StreamSound.Leveller(Rate);

        // Quiet long enough to be turned all the way up...
        var quiet = Sine(0.01, seconds: 12);
        leveller.Process(quiet, quiet.Length);
        Assert.Equal(StreamSound.MaxGainDb, leveller.GainDb, 6);

        // ...then a call near full scale: the limiter holds it under -1 dB.
        var loud = Sine(0.95, seconds: 3);
        leveller.Process(loud, loud.Length);

        var ceiling = (float)StreamSound.Gain(StreamSound.CeilingDb);
        Assert.All(loud, s => Assert.True(Math.Abs(s) <= ceiling + 1e-6f, $"{s} is over the ceiling"));
    }

    [Fact]
    public void The_limiter_lets_quiet_sound_through_untouched()
    {
        var limiter = new StreamSound.Limiter(Rate);

        foreach (var s in Sine(0.5, seconds: 1))
        {
            Assert.Equal(s, limiter.Next(s), 6);
        }
    }

    [Fact]
    public void The_limiter_holds_anything_under_the_ceiling()
    {
        var limiter = new StreamSound.Limiter(Rate);
        var ceiling = (float)StreamSound.Gain(StreamSound.CeilingDb);

        foreach (var s in Sine(3.0, seconds: 1))
        {
            Assert.True(Math.Abs(limiter.Next(s)) <= ceiling + 1e-6f);
        }
    }

    [Fact]
    public void The_stream_audio_is_a_wav_that_never_ends()
    {
        var header = StreamMix.WavHeader();

        Assert.Equal(44, header.Length);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(header, 0, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(header, 8, 4));
        Assert.Equal(2, BitConverter.ToInt16(header, 22));
        Assert.Equal(Rate, BitConverter.ToInt32(header, 24));
        Assert.Equal(16, BitConverter.ToInt16(header, 34));
        Assert.Equal(uint.MaxValue, BitConverter.ToUInt32(header, 40));
    }

    [Fact]
    public void The_stream_audio_carries_the_same_sound_in_both_channels()
    {
        var pcm = StreamMix.Run.ToStereoPcm16(new[] { 0.5f, -1f });

        Assert.Equal(8, pcm.Length);
        Assert.Equal(BitConverter.ToInt16(pcm, 0), BitConverter.ToInt16(pcm, 2));
        Assert.Equal((short)Math.Round(0.5 * short.MaxValue), BitConverter.ToInt16(pcm, 0));
        Assert.Equal((short)-short.MaxValue, BitConverter.ToInt16(pcm, 4));
        Assert.Equal(BitConverter.ToInt16(pcm, 4), BitConverter.ToInt16(pcm, 6));
    }

    internal static float[] Sine(double amplitude, double seconds, double hz = 1000)
    {
        var samples = new float[(int)(seconds * Rate)];

        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (float)(amplitude * Math.Sin(2 * Math.PI * hz * i / Rate));
        }

        return samples;
    }
}
