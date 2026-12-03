using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace HeatCaller.Tests;

/// <summary>
/// Stream setup plan S9.4, decision 8 (28 Nov 2026, follow-up): the club's
/// own show music, imaging pieces, effect files and crowd layers are left
/// off the stream unless HeatCaller shipped them or the club marked them
/// Safe to stream - and the Music page's Safe to stream column and button.
/// </summary>
[Collection(nameof(StreamSetupSoundMixTests))]
public sealed class StreamSetupSoundFilesTests
{
    private const int Rate = StreamMix.SampleRate;
    private const int BusRead = Rate / 10 * 2;

    private static readonly string Root = Path.Combine(Path.GetTempPath(), "HeatCallerApp", "Assets");

    // --- The file rule -------------------------------------------------------

    [Fact]
    public void HeatCallers_own_files_are_safe_to_stream()
    {
        Assert.True(StreamFiles.IsSafe(Path.Combine(Root, "SoundPacks", "Classic", "finish.wav"), Root, null));
        Assert.True(StreamFiles.IsSafe(Path.Combine(Root, "Imaging", "Broadcast", "station id.mp3"), Root, null));
        Assert.True(StreamFiles.IsSafe(Path.Combine(Root.ToUpperInvariant(), "ShowMusic", "Beds", "Hard Count.mp3"), Root, null));
    }

    [Fact]
    public void A_file_the_club_chose_is_not_safe_until_it_is_marked()
    {
        var own = Path.Combine(Path.GetTempPath(), "Club", "Thunderstruck.mp3");

        Assert.False(StreamFiles.IsSafe(own, Root, null));
        Assert.False(StreamFiles.IsSafe(own, Root, new[] { Path.Combine(Path.GetTempPath(), "Club", "Other.mp3") }));
        Assert.True(StreamFiles.IsSafe(own, Root, new[] { own.ToUpperInvariant() }));
    }

    [Fact]
    public void A_file_beside_the_assets_folder_but_not_in_it_is_not_heatcallers()
    {
        // "Assets2" starts with "Assets" but is not inside it.
        Assert.False(StreamFiles.IsSafe(Root + "2" + Path.DirectorySeparatorChar + "song.mp3", Root, null));
    }

    [Fact]
    public void No_file_is_not_safe()
    {
        Assert.False(StreamFiles.IsSafe(null, Root, null));
        Assert.False(StreamFiles.IsSafe("   ", Root, new[] { "   " }));
    }

    [Fact]
    public void Nothing_is_asked_while_the_stream_mix_is_switched_off() =>
        Assert.False(StreamFiles.LeaveOff(Path.Combine(Path.GetTempPath(), "Club", "Thunderstruck.mp3")));

    // --- The bus -------------------------------------------------------------

    [Fact]
    public void A_sound_left_off_the_stream_is_still_heard_in_the_room_and_by_listeners()
    {
        var stream = new Catcher();
        var listening = new Catcher();
        var mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2)) { ReadFully = true };
        mixer.AddMixerInput(new AudioBus.Clip(new Steady(0.1f, BusRead), voice: true, offAir: false));
        mixer.AddMixerInput(new AudioBus.Clip(new Steady(0.3f, BusRead), voice: false, offAir: false, streamOff: true));
        var tapped = new AudioBus.Tapped(mixer);

        AudioBus.ListenForStream(stream);
        AudioBus.ListenOnAir(listening);

        try
        {
            var room = new float[BusRead];
            tapped.Read(room, 0, room.Length);

            Assert.All(room, s => Assert.Equal(0.4f, s, 4));
            Assert.All(listening.Heard, s => Assert.Equal(0.4f, s, 4));

            // The announcer stays on; the club's file does not.
            Assert.All(stream.Heard, s => Assert.Equal(0.1f, s, 4));
            Assert.Equal(BusRead, stream.Heard.Count);
        }
        finally
        {
            AudioBus.StopListeningForStream(stream);
            AudioBus.StopListeningOnAir(listening);
        }
    }

    [Fact]
    public void A_sound_both_off_air_and_off_the_stream_is_taken_out_once()
    {
        var stream = new Catcher();
        var mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2)) { ReadFully = true };
        mixer.AddMixerInput(new AudioBus.Clip(new Steady(0.1f, BusRead), voice: true, offAir: false));
        mixer.AddMixerInput(new AudioBus.Clip(new Steady(0.3f, BusRead), voice: false, offAir: true, streamOff: true));
        var tapped = new AudioBus.Tapped(mixer);

        AudioBus.ListenForStream(stream);

        try
        {
            tapped.Read(new float[BusRead], 0, BusRead);
            Assert.All(stream.Heard, s => Assert.Equal(0.1f, s, 4));
        }
        finally
        {
            AudioBus.StopListeningForStream(stream);
        }
    }

    [Fact]
    public void Listening_along_is_given_what_it_always_was_whether_the_stream_mix_listens_or_not()
    {
        List<float> Listen(bool streaming)
        {
            var listening = new Catcher();
            var stream = new Catcher();
            var mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2)) { ReadFully = true };
            mixer.AddMixerInput(new AudioBus.Clip(new Steady(0.1f, BusRead), voice: true, offAir: false));
            mixer.AddMixerInput(new AudioBus.Clip(new Steady(0.2f, BusRead), voice: true, offAir: true));
            mixer.AddMixerInput(new AudioBus.Clip(new Steady(0.3f, BusRead), voice: false, offAir: false, streamOff: true));
            var tapped = new AudioBus.Tapped(mixer);

            AudioBus.ListenOnAir(listening);

            if (streaming)
            {
                AudioBus.ListenForStream(stream);
            }

            try
            {
                tapped.Read(new float[BusRead], 0, BusRead);
                return listening.Heard;
            }
            finally
            {
                AudioBus.StopListeningOnAir(listening);
                AudioBus.StopListeningForStream(stream);
            }
        }

        var without = Listen(streaming: false);
        Assert.All(without, s => Assert.Equal(0.4f, s, 4));
        Assert.Equal(without, Listen(streaming: true));
    }

    // --- The Music page -------------------------------------------------------

    [Fact]
    public void The_music_page_column_says_yes_or_no()
    {
        Assert.Equal("Yes", StreamMusic.Column(new MusicTrack { FilePath = "C:/Music/Podium Song 3.mp3", IsBuiltIn = true }));
        Assert.Equal("No", StreamMusic.Column(new MusicTrack()));
        Assert.Equal("Yes", StreamMusic.Column(new MusicTrack { SafeToStream = true }));
    }

    [Fact]
    public void One_press_leaves_the_selected_songs_agreeing_and_a_second_undoes_it()
    {
        var own = new MusicTrack { Title = "Ours" };
        var bed = new MusicTrack { Title = "Neon Drive", IsBuiltIn = true };
        var selected = new[] { own, bed };

        Assert.True(StreamMusic.ToggleSafeToStream(selected));
        Assert.True(own.SafeToStream);
        Assert.True(bed.SafeToStream);

        Assert.False(StreamMusic.ToggleSafeToStream(selected));
        Assert.False(StreamMusic.IsSafe(own));
        Assert.False(StreamMusic.IsSafe(bed));
    }

    [Fact]
    public void The_music_page_says_what_the_press_did_in_plain_words()
    {
        Assert.Equal("Marked safe to stream - it goes on the stream's sound.", StreamMusic.ToggledWords(1, true));
        Assert.Equal("Marked not safe to stream - it plays in the room only.", StreamMusic.ToggledWords(1, false));
        Assert.Equal("3 songs marked safe to stream.", StreamMusic.ToggledWords(3, true));
        Assert.Contains("room only", StreamMusic.Hint, StringComparison.Ordinal);
    }

    // WHY (2 Dec 2026, bug hunt 32): the listener slots are app-wide, and an earlier test in the full
    // suite can leave HeatCaller's real sound output reading on its device thread. That output hands its
    // silence to whatever listens, so this catcher heard zeros ahead of the test's own read, and
    // "listening along is given what it always was" failed in the full suite only (it passed alone).
    // Only the test's own thread's reads count.
    private sealed class Catcher : AudioBus.IMixListener
    {
        private readonly int _thread = Environment.CurrentManagedThreadId;

        public List<float> Heard { get; } = new();

        public void Mixed(float[] buffer, int offset, int count)
        {
            if (Environment.CurrentManagedThreadId == _thread)
            {
                Heard.AddRange(buffer.Skip(offset).Take(count));
            }
        }
    }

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
