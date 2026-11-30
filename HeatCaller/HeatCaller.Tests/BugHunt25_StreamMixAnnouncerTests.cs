using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 #2 (29 Nov 2026): the stream's sound had no announcer unless
/// Listen Live was also on and its stream was up. Every announcer line plays
/// "off air" unless listening along clears it, and off air was off the
/// stream mix too - so with the default settings YouTube heard the tones,
/// the crowd and the music and none of the calls. The stream mix now has its
/// own answer for a line, by the same privacy rule as listening along.
/// </summary>
[Collection(nameof(StreamSetupSoundMixTests))]
public sealed class BugHunt25_StreamMixAnnouncerTests : IDisposable
{
    private const int Rate = StreamMix.SampleRate;
    private const int BusRead = Rate / 10 * 2;

    private readonly TempAppData _data = new();

    public void Dispose() => _data.Dispose();

    // --- The bus's rule --------------------------------------------------------

    [Theory]
    // On air everywhere: carried.
    [InlineData(false, false, false, false)]
    // Off air and nobody cleared it for the stream (a driver's own clip, a test by hand): left off, as before.
    [InlineData(true, false, false, true)]
    // Off air - nobody is listening along - but cleared for the stream: carried. This was the bug.
    [InlineData(true, false, true, false)]
    // A file not Safe to stream is left off whatever else is said.
    [InlineData(false, true, false, true)]
    [InlineData(false, true, true, true)]
    [InlineData(true, true, true, true)]
    public void The_stream_mix_leaves_a_sound_out_only_when_it_must(bool offAir, bool streamOff, bool onStream, bool leftOff)
    {
        Assert.Equal(leftOff, AudioBus.LeftOffTheStream(offAir, streamOff, onStream));
    }

    [Fact]
    public void An_announcer_line_cleared_for_the_stream_reaches_it_with_nobody_listening_along()
    {
        var stream = new Catcher();
        var listening = new Catcher();
        var mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2)) { ReadFully = true };

        // The announcer with Listen Live off: off air, cleared for the stream.
        mixer.AddMixerInput(new AudioBus.Clip(new Steady(0.1f, BusRead), voice: true, offAir: true, streamOff: false, onStream: true));

        // A line withheld for privacy: off air and not cleared.
        mixer.AddMixerInput(new AudioBus.Clip(new Steady(0.2f, BusRead), voice: true, offAir: true));
        var tapped = new AudioBus.Tapped(mixer);

        AudioBus.ListenForStream(stream);
        AudioBus.ListenOnAir(listening);

        try
        {
            var room = new float[BusRead];
            tapped.Read(room, 0, room.Length);

            // The room hears both.
            Assert.All(room, s => Assert.Equal(0.3f, s, 4));

            // The stream hears the cleared line and not the withheld one.
            Assert.Equal(BusRead, stream.Heard.Count);
            Assert.All(stream.Heard, s => Assert.Equal(0.1f, s, 4));

            // Listening along is given exactly what it always was: neither.
            Assert.All(listening.Heard, s => Assert.Equal(0f, s, 4));
        }
        finally
        {
            AudioBus.StopListeningForStream(stream);
            AudioBus.StopListeningOnAir(listening);
        }
    }

    // --- The announcer's decision ----------------------------------------------

    [Fact]
    public void The_stream_carries_a_line_only_while_it_is_on_and_the_privacy_rule_clears_the_line()
    {
        Assert.True(AnnouncementService.StreamMixCarries(streamMixOn: true, () => "Green flag, here we go!"));

        // Cleared with nothing to show as a caption is still cleared.
        Assert.True(AnnouncementService.StreamMixCarries(streamMixOn: true, () => string.Empty));

        // Withheld for privacy: kept in the room.
        Assert.False(AnnouncementService.StreamMixCarries(streamMixOn: true, () => null));

        // A rule that fails errs on the private side.
        Assert.False(AnnouncementService.StreamMixCarries(streamMixOn: true, () => throw new InvalidOperationException("no register")));

        // Off: nothing is carried, and the rule is not even asked.
        var asked = 0;
        Assert.False(AnnouncementService.StreamMixCarries(streamMixOn: false, () =>
        {
            asked++;
            return "Green flag, here we go!";
        }));
        Assert.Equal(0, asked);
    }

    [Fact]
    public void With_listen_live_off_a_line_is_cleared_for_the_stream_and_a_penalty_call_is_not()
    {
        var announcer = new AnnouncementService(ProfileStore.Load(), VoiceSettingsStore.Load(), SoundEffectsStore.Load());

        // Nobody may listen along - the default - and no listen stream is up.
        Assert.Null(announcer.ListenersWanted);
        Assert.Null(announcer.StreamingToListeners);

        Assert.True(announcer.ClearedForTheStreamMix("[excited] Green flag, here we go!", audioShortened: null, streamMixOn: true));

        // Race control's penalty calls stay in the room - YouTube is as public as the relay.
        Assert.False(announcer.ClearedForTheStreamMix("Warning, Sam. Blocking.", audioShortened: true, streamMixOn: true));
        Assert.False(announcer.ClearedForTheStreamMix("Black flag, car 7.", audioShortened: true, streamMixOn: true));

        // And nothing is cleared while there is no stream mix.
        Assert.False(announcer.ClearedForTheStreamMix("Green flag, here we go!", audioShortened: null, streamMixOn: false));
    }

    // --- Every path to the speaker asks ---------------------------------------

    [Fact]
    public void Every_path_a_line_reaches_the_speaker_by_gives_the_stream_its_own_answer()
    {
        Assert.Contains("var onStream = forListeners && ClearedForTheStreamMix(text, AudioFromShortenedText(synthesis.Source, text));", Source("AnnouncementService.VoiceQueue.cs"), StringComparison.Ordinal);
        Assert.Contains("StillWantedUnlessOvertaken(honourMute), onAir, timing, onStream);", Source("AnnouncementService.VoiceQueue.cs"), StringComparison.Ordinal);

        Assert.Contains("var onStream = forListeners && ClearedForTheStreamMix(text, shortened);", Source("AnnouncementService.Streaming.cs"), StringComparison.Ordinal);
        Assert.Contains("StillWantedUnlessOvertaken(honourMute), onAir, timing, onStream);", Source("AnnouncementService.Streaming.cs"), StringComparison.Ordinal);

        Assert.Contains("var onStream = ClearedForTheStreamMix(text, AudioFromShortenedText(made.Value.Source, text));", Source("AnnouncementService.PreparedLines.cs"), StringComparison.Ordinal);
        Assert.Contains("&& !Muted, onAir, onStream: onStream);", Source("AnnouncementService.PreparedLines.cs"), StringComparison.Ordinal);

        Assert.Contains("var onStream = ClearedForTheStreamMix(prepared.Text, shortened);", Source("AnnouncementService.cs"), StringComparison.Ordinal);
        Assert.Contains("StillWantedUnlessOvertaken(honourMute: true), onAir, onStream);", Source("AnnouncementService.cs"), StringComparison.Ordinal);

        Assert.Contains("var onStream = ClearedForTheStreamMix(prepared.Text, shortened);", Source("AnnouncementService.DriverRelease.cs"), StringComparison.Ordinal);
        Assert.Contains("&& !Muted, onStream: onStream, onAir: onAir);", Source("AnnouncementService.DriverRelease.cs"), StringComparison.Ordinal);

        Assert.Contains("var onStream = ClearedForTheStreamMix(line.Text, null);", Source("AnnouncementService.PlayAgain.cs"), StringComparison.Ordinal);
        Assert.Contains("StillWantedUnlessOvertaken(honourMute: true), onAir, onStream: onStream);", Source("AnnouncementService.PlayAgain.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_playback_hands_the_streams_answer_to_the_bus()
    {
        var playback = Source("AnnouncementService.Playback.cs");

        // Both the whole line and the streamed one.
        Assert.Equal(2, playback.Split("onStream: onStream, allowBoost: true, voice: true, offAir: !onAir);").Length - 1);
        Assert.Contains("stillWanted: stillWanted, onStream: onStream, onAir: onAir);", playback, StringComparison.Ordinal);
        Assert.Contains("stillWanted: stillWanted, onStream: onStream, onAir: onAir);", Source("AnnouncementService.TalkUp.cs"), StringComparison.Ordinal);

        // And the bus no longer takes every off-air sound out of the stream.
        var bus = Source("AudioBus.cs");
        Assert.DoesNotContain("if ((offAir || streamOff) && _stream is not null)", bus, StringComparison.Ordinal);
        Assert.Contains("_streamOff = LeftOffTheStream(offAir, streamOff, onStream);", bus, StringComparison.Ordinal);
    }

    private static string Source(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "HeatCaller", "HeatCaller", file)).Replace("\r\n", "\n");
    }

    private sealed class Catcher : AudioBus.IMixListener
    {
        // WHY (29 Nov 2026, bug hunt 25): the bus's listener slots are static,
        // so in the full suite the real bus's own audio thread (left running
        // by an earlier test) also called this while the test was reading
        // Heard: "Collection was modified", once in 11,792 tests. Only the
        // read the test itself makes, on its own thread, is kept.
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
