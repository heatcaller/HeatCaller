using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using HeatCaller;
using NAudio.Wave;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// Co-announcer plan phase 2c (3 Dec 2026, Asher said yes to the Silero and
/// Whisper downloads): the announcer's talk told from engine noise by Silero,
/// and their words heard on this PC by Whisper with tonight's names, with
/// Windows' recognition and the loudness detector underneath when either
/// can't be used.
/// </summary>
public class HearingOnThisPcTests
{
    private static string RepoRoot
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "check.cmd")))
            {
                folder = folder.Parent;
            }

            return folder?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root above " + AppContext.BaseDirectory);
        }
    }

    private static string AppSource(string file) => File.ReadAllText(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", file));

    // --- The resampler -------------------------------------------------------------------

    [Fact]
    public void Sound_already_at_16k_comes_through_untouched()
    {
        var frame = new[] { 0.1f, -0.2f, 0.3f };
        Assert.Equal(frame, new MicResampler().To16k(frame, 16000));
    }

    [Fact]
    public void A_48k_stream_cut_into_frames_comes_out_as_one_stream()
    {
        var all = Enumerable.Range(0, 48000).Select(i => (float)Math.Sin(i * 2 * Math.PI * 440 / 48000)).ToArray();
        var once = new MicResampler().To16k(all, 48000);

        var cut = new MicResampler();
        var pieces = new List<float>();
        for (int i = 0; i < all.Length; i += 960)
        {
            pieces.AddRange(cut.To16k(all.AsSpan(i, 960), 48000));
        }

        Assert.InRange(once.Length, 15990, 16000);
        Assert.Equal(once.Length, pieces.Count);
        for (int i = 0; i < once.Length; i++)
        {
            Assert.Equal(once[i], pieces[i], 5);
        }
    }

    [Fact]
    public void A_steady_level_stays_the_same_level()
    {
        var output = new MicResampler().To16k(Enumerable.Repeat(0.5f, 4410).ToArray(), 44100);
        Assert.NotEmpty(output);
        Assert.All(output, s => Assert.Equal(0.5f, s, 4));
    }

    [Fact]
    public void Sound_above_what_16k_can_hold_is_mostly_taken_out_rather_than_folded_into_the_voice()
    {
        // 12 kHz at 48 kHz: a straight line between samples would fold it to 4 kHz at full strength.
        var tone = Enumerable.Range(0, 48000).Select(i => (float)Math.Sin(i * 2 * Math.PI * 12000 / 48000)).ToArray();
        var output = new MicResampler().To16k(tone, 48000);
        double rms = Math.Sqrt(output.Average(s => s * (double)s));
        Assert.True(rms < 0.35, $"rms {rms}");
    }

    [Fact]
    public void Going_up_from_8k_doubles_the_samples()
    {
        var output = new MicResampler().To16k(Enumerable.Repeat(0.25f, 800).ToArray(), 8000);
        Assert.InRange(output.Length, 1590, 1600);
    }

    [Fact]
    public void Pcm16_goes_there_and_back()
    {
        var samples = new[] { 0f, 0.5f, -0.5f, 0.999f, -1f };
        var back = MicResampler.FromPcm16(MicResampler.ToPcm16(samples));
        for (int i = 0; i < samples.Length; i++)
        {
            Assert.Equal(samples[i], back[i], 3);
        }
    }

    // --- Silero ----------------------------------------------------------------------------

    [Fact]
    public void Silero_takes_512_new_samples_with_the_64_before_them()
    {
        var w = new SileroWindower();
        Assert.Empty(w.Add(new float[300]));
        var first = w.Add(Enumerable.Range(0, 300).Select(i => (float)i).ToArray());
        var window = Assert.Single(first);
        Assert.Equal(576, window.Length);
        Assert.All(window.Take(64 + 300), s => Assert.Equal(0f, s));

        var second = Assert.Single(w.Add(new float[512]));
        // The context is the last 64 samples of the window before.
        Assert.Equal(window.Skip(512).ToArray(), second.Take(64).ToArray());
    }

    [Fact]
    public void Talk_starts_at_a_half_and_carries_on_until_it_falls_below_a_third_and_a_bit()
    {
        Assert.False(TalkHysteresis.Next(0.45f, wasTalking: false));
        Assert.True(TalkHysteresis.Next(0.5f, wasTalking: false));
        Assert.True(TalkHysteresis.Next(0.4f, wasTalking: true));
        Assert.False(TalkHysteresis.Next(0.3f, wasTalking: true));
    }

    [Fact]
    public void A_model_with_none_of_the_inputs_this_code_sends_is_refused()
    {
        Assert.NotNull(SileroModel.ShapeProblem(
            new Dictionary<string, Microsoft.ML.OnnxRuntime.NodeMetadata>(),
            new Dictionary<string, Microsoft.ML.OnnxRuntime.NodeMetadata>()));
    }

    [Fact]
    public void The_Silero_model_is_in_the_build_and_loads()
    {
        Assert.True(File.Exists(SileroModel.ModelPath), SileroModel.ModelPath);
        Assert.NotNull(SileroModel.Shared());
        Assert.Null(SileroModel.LoadProblem);
        Assert.IsType<SileroTalkDetector>(SileroTalkDetector.OrEnergy());
    }

    [Fact]
    public void Silence_is_not_talk()
    {
        var silero = new SileroTalkDetector(SileroModel.Shared()!);
        var frames = Frames(new float[16000 * 2], 16000, 320);
        Assert.Equal(0, frames.Count(f => silero.IsTalking(f, 16000)));
    }

    // PitLane's ambience is left out: it has pit chatter in it, which Silero
    // rightly takes for talk (checked 3 Dec 2026, peak 0.98).
    [Theory]
    [InlineData("Broadcast", "Ambience")]
    [InlineData("Synthwave", "Ambience")]
    [InlineData("Arcade", "CrowdRoar")]
    [InlineData("Podium", "CrowdRoar")]
    public void A_crowd_or_a_tracks_ambience_with_no_voices_in_it_is_hardly_ever_talk(string pack, string sound)
    {
        var (samples, rate) = ReadMono(Path.Combine(RepoRoot, "HeatCaller", "HeatCaller", "Assets", "SoundPacks", pack, sound + ".wav"), seconds: 8);
        var silero = new SileroTalkDetector(SileroModel.Shared()!);
        var frames = Frames(samples, rate, rate / 50);
        int talk = frames.Count(f => silero.IsTalking(f, rate));
        Assert.True(talk <= frames.Count / 5, $"{talk} of {frames.Count} frames taken for talk");
    }

    [Fact]
    public void Motor_whine_is_not_talk()
    {
        // A loudness check takes this for talk; Silero mustn't.
        var rnd = new Random(1);
        var motor = new float[48000 * 6];
        for (int i = 0; i < motor.Length; i++)
        {
            double pitch = 220 + (30 * Math.Sin(i * 2 * Math.PI * 0.5 / 48000));
            double phase = (i * pitch / 48000) % 1;
            motor[i] = (float)((0.3 * ((phase * 2) - 1)) + (0.05 * ((rnd.NextDouble() * 2) - 1)));
        }

        var silero = new SileroTalkDetector(SileroModel.Shared()!);
        var frames = Frames(motor, 48000, 960);
        int talk = frames.Count(f => silero.IsTalking(f, 48000));
        Assert.True(talk <= frames.Count / 10, $"{talk} of {frames.Count} frames taken for talk");
    }

    [Fact]
    public void A_voice_is_talk()
    {
        if (Speak("Mia Torres takes the lead going into the final lap of heat three.") is not { } voice)
        {
            return; // No Windows voice on this PC to make the sound with.
        }

        var silero = new SileroTalkDetector(SileroModel.Shared()!);
        var frames = Frames(voice, 16000, 320);
        int talk = frames.Count(f => silero.IsTalking(f, 16000));
        Assert.True(talk >= frames.Count / 3, $"only {talk} of {frames.Count} frames taken for talk");
    }

    [Fact]
    public void Starting_afresh_forgets_the_talk_under_way()
    {
        if (Speak("Mia Torres takes the lead.") is not { } voice)
        {
            return;
        }

        var silero = new SileroTalkDetector(SileroModel.Shared()!);
        foreach (var f in Frames(voice, 16000, 320))
        {
            silero.IsTalking(f, 16000);
        }

        silero.Reset();
        Assert.Equal(0f, silero.LastProbability);
        Assert.False(silero.IsTalking(new float[320], 16000));
    }

    // --- The booth mic with a detector that fails, and after being deaf ---------------------

    private sealed class OneMic : IMicSource
    {
        public int SampleRate => 16000;

        public event Action<float[]>? FrameReady;

        public event Action? Lost;

        public void Push(float level) => FrameReady?.Invoke(Enumerable.Repeat(level, 320).ToArray());

        public void Start()
        {
        }

        public void Stop()
        {
        }

        public void Unplug() => Lost?.Invoke();

        public void Dispose()
        {
        }
    }

    private sealed class BreakingDetector : ITalkDetector
    {
        public bool IsTalking(ReadOnlySpan<float> frame, int sampleRate) => throw new InvalidOperationException("model broke");
    }

    private sealed class CountingDetector : IResettableTalkDetector
    {
        public int Resets;

        public bool IsTalking(ReadOnlySpan<float> frame, int sampleRate) => frame[0] > 0.1f;

        public void Reset() => Resets++;
    }

    [Fact]
    public void A_detector_that_fails_hands_over_to_loudness_and_the_mic_keeps_listening()
    {
        var mic = new OneMic();
        long now = 0;
        using var booth = new BoothMic(_ => mic, () => new BreakingDetector(), () => now);
        string? why = null;
        booth.DetectorFellBack += w => why = w;
        var heard = new List<bool>();
        booth.FrameHeard += (_, _, talking) => heard.Add(talking);
        booth.Use(MicMode.Headset, "mic");

        mic.Push(0.5f);
        mic.Push(0.5f);

        Assert.Equal("model broke", why);
        Assert.True(booth.Listening);
        Assert.False(booth.Unplugged);
        Assert.Equal(2, heard.Count);
    }

    [Fact]
    public void After_being_deaf_the_detector_starts_afresh_once()
    {
        var mic = new OneMic();
        var detector = new CountingDetector();
        using var booth = new BoothMic(_ => mic, () => detector, () => 0);
        booth.Use(MicMode.Headset, "mic");

        mic.Push(0.5f);
        booth.Deaf = true;
        mic.Push(0.5f);
        mic.Push(0.5f);
        booth.Deaf = false;
        mic.Push(0.5f);
        mic.Push(0.5f);

        Assert.Equal(1, detector.Resets);
    }

    [Fact]
    public void Frames_while_deaf_are_not_handed_to_hearing()
    {
        var mic = new OneMic();
        using var booth = new BoothMic(_ => mic, () => new CountingDetector(), () => 0);
        int heard = 0;
        booth.FrameHeard += (_, _, _) => heard++;
        booth.Use(MicMode.Headset, "mic");

        booth.Deaf = true;
        mic.Push(0.5f);
        Assert.Equal(0, heard);
    }

    // --- Hearing words: falling back, and talkback never reaching it ----------------------

    private sealed class Recogniser : ITranscriber, IGivesUp
    {
        public int Fed;
        public bool Disposed;
        public IReadOnlyList<string> Words = Array.Empty<string>();

        public event Action<string>? Heard;

        public event Action<string>? GaveUp;

        public void Listen(IReadOnlyList<string> words) => Words = words;

        public void Feed(float[] frame, int sampleRate, bool talking) => Fed++;

        public void Say(string words) => Heard?.Invoke(words);

        public void GiveUp(string why) => GaveUp?.Invoke(why);

        public void Dispose() => Disposed = true;
    }

    [Fact]
    public void When_Whisper_gives_up_Windows_takes_over_with_the_same_names()
    {
        var whisper = new Recogniser();
        var windows = new Recogniser();
        using var hearing = new HumanHearing(() => whisper, () => windows);
        string? why = null;
        hearing.FellBack += w => why = w;
        var heard = new List<string>();
        hearing.Heard += heard.Add;
        hearing.Use(true);
        hearing.Listen(new[] { "Mia Torres" });

        whisper.GiveUp("too slow");

        Assert.Equal("too slow", why);
        Assert.Contains(windows.Words, w => w.Contains("Torres"));
        hearing.Feed(new float[320], 16000, true);
        Assert.Equal(1, windows.Fed);
        Assert.Equal(0, whisper.Fed);

        whisper.Say("left behind");
        windows.Say("Torres leads");
        Assert.Equal(new[] { "Torres leads" }, heard);

        SpinWait.SpinUntil(() => whisper.Disposed, 2000);
        Assert.True(whisper.Disposed);
    }

    [Fact]
    public void After_giving_up_it_stays_on_Windows_until_6am()
    {
        var now = new DateTime(2026, 12, 3, 21, 0, 0);
        int whisperStarted = 0;
        Recogniser? whisper = null;
        using var hearing = new HumanHearing(() =>
        {
            whisperStarted++;
            return whisper = new Recogniser();
        }, () => new Recogniser()) { Now = () => now };
        hearing.Use(true);
        whisper!.GiveUp("too slow");

        hearing.Use(false);
        hearing.Use(true);
        Assert.Equal(1, whisperStarted);

        now = new DateTime(2026, 12, 4, 6, 30, 0);
        hearing.Use(false);
        hearing.Use(true);
        Assert.Equal(2, whisperStarted);
    }

    [Fact]
    public void When_Silero_stops_hearing_goes_to_Windows_too()
    {
        var whisper = new Recogniser();
        var windows = new Recogniser();
        using var hearing = new HumanHearing(() => whisper, () => windows);
        string? why = null;
        hearing.FellBack += w => why = w;
        hearing.Use(true);

        hearing.FallBackNow("the Silero model stopped");
        hearing.Feed(new float[320], 16000, true);

        Assert.Equal("the Silero model stopped", why);
        Assert.Equal(1, windows.Fed);
    }

    [Fact]
    public void A_fall_back_as_hearing_is_turned_off_starts_nothing()
    {
        var whisper = new Recogniser();
        int windowsStarted = 0;
        using var hearing = new HumanHearing(() => whisper, () =>
        {
            windowsStarted++;
            return new Recogniser();
        });
        hearing.Use(true);
        hearing.Use(false);

        whisper.GiveUp("Whisper failed");

        Assert.Equal(0, windowsStarted);
        Assert.False(hearing.On);
    }

    [Fact]
    public void The_mark_is_told_when_hearing_falls_back()
    {
        var whisper = new Recogniser();
        using var hearing = new HumanHearing(() => whisper, () => null);
        hearing.Use(true);
        int changed = 0;
        hearing.StateChanged += () => changed++;

        whisper.GiveUp("too slow");

        Assert.True(changed >= 1);
        Assert.False(hearing.On);
        Assert.NotNull(hearing.Problem);
    }

    private sealed class SlowStarter : ITranscriber, IStarts
    {
        public readonly TaskCompletionSource Loaded = new();

        public event Action<string>? Heard { add { } remove { } }

        public bool Starting => !Loaded.Task.IsCompleted;

        public Task Ready => Loaded.Task;

        public void Listen(IReadOnlyList<string> words)
        {
        }

        public void Feed(float[] frame, int sampleRate, bool talking)
        {
        }

        public void Dispose()
        {
        }
    }

    [Fact]
    public void While_Whisper_loads_hearing_says_it_is_starting_and_says_so_again_when_ready()
    {
        var slow = new SlowStarter();
        using var hearing = new HumanHearing(() => slow);
        hearing.Use(true);
        Assert.True(hearing.Starting);
        int changed = 0;
        hearing.StateChanged += () => Interlocked.Increment(ref changed);

        slow.Loaded.SetResult();

        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref changed) > 0, 2000));
        Assert.False(hearing.Starting);
        Assert.Equal("Getting ready to hear words...", HeardWords.StartingMark);
    }

    [Fact]
    public void Giving_up_twice_only_falls_back_once()
    {
        var whisper = new Recogniser();
        int windowsStarted = 0;
        using var hearing = new HumanHearing(() => whisper, () =>
        {
            windowsStarted++;
            return new Recogniser();
        });
        hearing.Use(true);

        whisper.GiveUp("too slow");
        whisper.GiveUp("too slow again");

        Assert.Equal(1, windowsStarted);
    }

    [Fact]
    public void Talkbacks_sound_is_never_handed_to_the_recogniser()
    {
        var whisper = new Recogniser();
        using var hearing = new HumanHearing(() => whisper);
        bool asking = true;
        hearing.Ignoring = () => asking;
        hearing.Use(true);

        hearing.Feed(new float[320], 16000, true);
        Assert.Equal(0, whisper.Fed);

        asking = false;
        hearing.Feed(new float[320], 16000, true);
        Assert.Equal(1, whisper.Fed);
    }

    // --- What Whisper writes ---------------------------------------------------------------

    [Theory]
    [InlineData("[BLANK_AUDIO]")]
    [InlineData(" Thank you.")]
    [InlineData("(engine revving)")]
    [InlineData("♪♪")]
    [InlineData("  ")]
    [InlineData("Um.")]
    public void Words_Whisper_makes_up_in_noise_are_dropped(string text)
    {
        Assert.Null(WhisperText.Clean(text, new[] { "Mia Torres" }));
    }

    [Theory]
    [InlineData("Mia Torres.")]
    [InlineData("Mia")]
    [InlineData("Torres, Mia")]
    public void A_line_of_nothing_but_a_name_is_dropped(string text)
    {
        Assert.Null(WhisperText.Clean(text, new[] { "Mia Torres", "Sam Lee" }));
    }

    [Fact]
    public void A_name_with_a_place_is_kept()
    {
        Assert.Equal("Mia into third", WhisperText.Clean("Mia into third", new[] { "Mia Torres" }));
    }

    [Fact]
    public void Tonights_names_read_back_from_the_prompt_are_dropped()
    {
        Assert.Null(WhisperText.Clean("Mia Torres, Sam Lee, Siobhan Kelly.", new[] { "Mia Torres", "Sam Lee", "Siobhan Kelly" }));
    }

    [Fact]
    public void Real_words_keep_their_names_and_lose_the_brackets()
    {
        Assert.Equal("Siobhan is flying tonight", WhisperText.Clean(" Siobhan is flying [music] tonight", new[] { "Siobhan Kelly" }));
    }

    [Fact]
    public void The_prompt_names_tonights_drivers_once_each_and_stays_short()
    {
        var names = Enumerable.Range(0, 200).Select(i => "Driver Number" + i).Append("driver number0").ToList();
        var prompt = WhisperText.Prompt(names);
        Assert.StartsWith("RC car race call. Drivers: Driver Number0, Driver Number1", prompt);
        Assert.True(prompt.Length <= 601, prompt.Length.ToString());
        Assert.DoesNotContain("driver number0", prompt);
        Assert.Equal("RC car race call.", WhisperText.Prompt(Array.Empty<string>()));
    }

    // --- Cutting talk into pieces ----------------------------------------------------------

    private static readonly DateTime T0 = new(2026, 12, 3, 20, 0, 0, DateTimeKind.Utc);

    private static TalkPiece? Feed(TalkPieces pieces, bool talking, double seconds, ref DateTime now)
    {
        TalkPiece? done = null;
        for (int i = 0; i < seconds * 50; i++)
        {
            now = now.AddMilliseconds(20);
            done ??= pieces.Add(new float[320], talking, now);
        }

        return done;
    }

    [Fact]
    public void A_piece_ends_at_a_breath_with_a_little_sound_before_it()
    {
        var pieces = new TalkPieces();
        var now = T0;
        Assert.Null(Feed(pieces, false, 1, ref now));
        Assert.Null(Feed(pieces, true, 2, ref now));
        var piece = Feed(pieces, false, 1, ref now);

        Assert.NotNull(piece);
        // 0.2 s before, 2 s of talk, 0.7 s of breath.
        Assert.InRange(piece!.Samples.Length, (int)(2.85 * 16000), (int)(2.95 * 16000));
        Assert.Equal(T0.AddSeconds(0.8), piece.StartedUtc, TimeSpan.FromMilliseconds(30));
    }

    [Fact]
    public void Talk_that_goes_on_is_cut_every_five_seconds_and_carries_on()
    {
        var pieces = new TalkPieces();
        var now = T0;
        var first = Feed(pieces, true, 5.1, ref now);
        Assert.NotNull(first);
        Assert.InRange(first!.Samples.Length, 5 * 16000, (5 * 16000) + 320);

        var second = Feed(pieces, true, 5.1, ref now);
        Assert.NotNull(second);
        Assert.True(second!.StartedUtc > first.StartedUtc.AddSeconds(4.9));
    }

    [Fact]
    public void A_short_word_is_padded_to_a_second()
    {
        var pieces = new TalkPieces();
        var now = T0;
        Feed(pieces, true, 0.1, ref now);
        var piece = Feed(pieces, false, 1, ref now);
        Assert.Equal(16000, piece!.Samples.Length);
    }

    [Fact]
    public void Words_from_a_piece_begun_over_ten_seconds_ago_are_too_late()
    {
        Assert.True(TalkPieces.StillFresh(T0, T0.AddSeconds(10)));
        Assert.False(TalkPieces.StillFresh(T0, T0.AddSeconds(10.1)));
        Assert.False(TalkPieces.StillFresh(T0, T0.AddSeconds(-1)));
    }

    [Fact]
    public void Half_a_second_with_no_frames_is_a_gap()
    {
        Assert.False(TalkPieces.IsGap(default, T0, WhisperTranscriber.Gap));
        Assert.False(TalkPieces.IsGap(T0, T0.AddMilliseconds(40), WhisperTranscriber.Gap));
        Assert.True(TalkPieces.IsGap(T0, T0.AddSeconds(0.6), WhisperTranscriber.Gap));
        Assert.True(TalkPieces.IsGap(T0, T0.AddSeconds(-1), WhisperTranscriber.Gap));
    }

    [Fact]
    public void A_crash_marker_counts_only_for_the_same_version_and_model()
    {
        var text = WhisperEngine.MarkerText("2.0.0", 147964211);
        Assert.True(WhisperEngine.MarkerCounts(text, "2.0.0", 147964211));
        Assert.True(WhisperEngine.MarkerCounts(text + "\r\n", "2.0.0", 147964211));
        Assert.False(WhisperEngine.MarkerCounts(text, "2.0.1", 147964211));
        Assert.False(WhisperEngine.MarkerCounts(text, "2.0.0", 1));
        Assert.False(WhisperEngine.MarkerCounts(null, "2.0.0", 147964211));
        Assert.False(WhisperEngine.MarkerCounts("2026-12-03T20:00:00Z", "2.0.0", 147964211));
    }

    [Fact]
    public void Talkback_asks_Windows_only_when_Whisper_couldnt_listen()
    {
        Assert.True(WhisperHeard.DidNotRun.AskWindowsInstead);
        Assert.False(new WhisperHeard(null, Ran: true).AskWindowsInstead);
        Assert.False(new WhisperHeard("gap to second", Ran: true).AskWindowsInstead);
    }

    [Fact]
    public void Two_slow_runs_in_a_row_after_the_first_go_back_to_Windows()
    {
        var budget = new WhisperBudget();
        Assert.False(budget.GiveUpAfter(TimeSpan.FromSeconds(20))); // loading
        Assert.False(budget.GiveUpAfter(TimeSpan.FromSeconds(4)));
        Assert.False(budget.GiveUpAfter(TimeSpan.FromSeconds(1)));
        Assert.False(budget.GiveUpAfter(TimeSpan.FromSeconds(4)));
        Assert.True(budget.GiveUpAfter(TimeSpan.FromSeconds(4)));
    }

    // --- Whisper itself, where the model is on this PC -------------------------------------

    [Fact]
    public async Task Whisper_hears_a_name_as_it_is_on_file()
    {
        if (!WhisperEngine.Usable || Speak("Siobhan Kelly takes the lead from Mia Torres.") is not { } voice)
        {
            return; // No model (CI), an old processor, or no Windows voice to speak the line.
        }

        var heard = await WhisperEngine.HearAsync(voice, new[] { "Siobhan Kelly", "Mia Torres" }, talkback: true, TimeSpan.FromSeconds(60));
        Assert.True(heard.Ran);
        Assert.NotNull(heard.Words);
        Assert.Contains("Siobhan", heard.Words);
        Assert.Contains("Torres", heard.Words);
    }

    [Fact]
    public async Task Whisper_hears_nothing_in_silence()
    {
        if (!WhisperEngine.Usable)
        {
            return;
        }

        var heard = await WhisperEngine.HearAsync(new float[16000 * 2], new[] { "Siobhan Kelly", "Mia Torres" }, talkback: true, TimeSpan.FromSeconds(60));
        Assert.True(heard.Ran);
        Assert.Null(heard.Words);
        Assert.False(heard.AskWindowsInstead);
    }

    [Fact]
    public void Whisper_only_runs_on_a_processor_it_can_run_on_and_never_after_dying_while_loading()
    {
        var source = AppSource("WhisperHearing.cs");
        Assert.Contains("Avx2.IsSupported && Fma.IsSupported", source);
        Assert.Contains("File.Exists(LoadingMarker)", source);

        // Read once, before this run writes its own marker while loading.
        Assert.Contains("if (_diedLoadingBefore is { } known)", source);
        Assert.Contains("_diedLoadingBefore = counts;", source);
        Assert.Equal(1, source.Split("File.Exists(LoadingMarker)").Length - 1);

        // The load runs outside the lock the checks take.
        Assert.Contains("_loading ??= Task.Run(Load)", source);
    }

    [Fact]
    public void The_app_never_downloads_Whisper_or_sends_its_sound_anywhere()
    {
        foreach (var file in new[] { "WhisperHearing.cs", "WhisperRules.cs", "SileroTalkDetector.cs", "MicResampler.cs" })
        {
            var source = AppSource(file);
            Assert.DoesNotContain("HttpClient", source);
            Assert.DoesNotContain("WhisperGgmlDownloader", source);
            Assert.DoesNotContain("http://", source);
            Assert.DoesNotContain("https://", source);
        }
    }

    [Fact]
    public void The_terms_still_say_what_listening_hears_stays_on_the_club_computer()
    {
        // Whisper hears on this PC, as Windows' recognition did: the promise in the terms still holds.
        var terms = AppSource(Path.Combine("Assets", "Legal", "HeatCaller-Terms.md"));
        Assert.Contains("the microphone is turned into text on the club's computer, and none of it is sent anywhere", terms);
    }

    // --- Packaging -------------------------------------------------------------------------

    [Fact]
    public void Whispers_engine_is_in_the_build_and_shares_no_file_name_with_the_commentary_engine()
    {
        var x64 = Path.Combine(AppContext.BaseDirectory, "runtimes", "win-x64");
        foreach (var dll in new[] { "whisper.dll", "ggml-whisper.dll", "ggml-base-whisper.dll", "ggml-cpu-whisper.dll" })
        {
            Assert.True(File.Exists(Path.Combine(x64, dll)), dll);
        }

        // Every native file anywhere in the build, by name: no two different
        // files may share one, or one engine could load the other's.
        var byName = Directory.GetFiles(AppContext.BaseDirectory, "*.dll", SearchOption.AllDirectories)
            .Where(f => f.Contains(Path.DirectorySeparatorChar + "runtimes" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            .Where(f => f.Contains("win-x64", StringComparison.OrdinalIgnoreCase))
            .GroupBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase);
        var whisperNames = Directory.GetFiles(x64, "*.dll").Select(Path.GetFileName).ToList();
        foreach (var name in whisperNames)
        {
            var same = byName.Single(g => string.Equals(g.Key, name, StringComparison.OrdinalIgnoreCase));
            Assert.Single(same);
        }
    }

    [Fact]
    public async Task Whisper_and_the_commentary_engine_load_in_one_process()
    {
        if (!WhisperEngine.Usable)
        {
            return; // No model here (CI): the frozen suite copies it in.
        }

        // llama.cpp's natives first, as on a night the offline commentary ran before hearing was ticked.
        _ = LLama.Native.NativeApi.llama_max_devices();
        Assert.NotNull(await WhisperEngine.StartLoading());
        var heard = await WhisperEngine.HearAsync(new float[16000], Array.Empty<string>(), talkback: true, TimeSpan.FromSeconds(60));
        Assert.True(heard.Ran);
        Assert.True(LLama.Native.NativeApi.llama_max_devices() >= 1);
    }

    [Fact]
    public void The_publish_ships_the_Whisper_model_and_only_the_x64_engine()
    {
        var csproj = AppSource("HeatCaller.csproj");
        Assert.Contains("<Target Name=\"PublishWhisperModel\"", csproj);
        Assert.Contains("<RelativePath>whisper.bin</RelativePath>", csproj);
        Assert.Contains("<Target Name=\"DropWhisperNativesForOtherCpus\"", csproj);
        Assert.Contains("Assets\\Silero\\silero_vad.onnx", csproj);

        var fetch = File.ReadAllText(Path.Combine(RepoRoot, "fetch-whisper.cmd"));
        Assert.Contains("a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002", fetch);
        Assert.Contains("147964211", fetch);
        Assert.Contains("HeatCaller\\HeatCaller\\Assets\\Whisper\\whisper.bin", fetch);

        var ignore = File.ReadAllText(Path.Combine(RepoRoot, ".gitignore"));
        Assert.Contains("HeatCaller/HeatCaller/Assets/Whisper/", ignore);
    }

    [Fact]
    public void Every_licence_the_new_parts_ask_for_ships()
    {
        var licences = Path.Combine(AppContext.BaseDirectory, "Assets", "Licences");
        foreach (var file in new[] { "SileroVAD-LICENSE.txt", "Whisper.net-LICENSE.txt", "whisper.cpp-LICENSE.txt", "OpenAI-Whisper-LICENSE.txt" })
        {
            Assert.True(File.Exists(Path.Combine(licences, file)), file);
            Assert.StartsWith("MIT License", File.ReadAllText(Path.Combine(licences, file)));
        }
    }

    // --- Helpers ---------------------------------------------------------------------------

    private static List<float[]> Frames(float[] samples, int rate, int frame)
    {
        var frames = new List<float[]>();
        for (int i = 0; i + frame <= samples.Length; i += frame)
        {
            frames.Add(samples.AsSpan(i, frame).ToArray());
        }

        return frames;
    }

    private static (float[] Samples, int Rate) ReadMono(string path, int seconds)
    {
        using var reader = new AudioFileReader(path);
        int rate = reader.WaveFormat.SampleRate;
        int channels = reader.WaveFormat.Channels;
        var buffer = new float[rate * channels * seconds];
        int read = reader.Read(buffer, 0, buffer.Length);
        var mono = new float[read / channels];
        for (int i = 0; i < mono.Length; i++)
        {
            float sum = 0;
            for (int c = 0; c < channels; c++)
            {
                sum += buffer[(i * channels) + c];
            }

            mono[i] = sum / channels;
        }

        return (mono, rate);
    }

    /// <summary>The line spoken by a Windows voice as 16 kHz samples, or null when the PC has none.</summary>
    private static float[]? Speak(string line)
    {
        try
        {
            using var synth = new SpeechSynthesizer();
            if (synth.GetInstalledVoices().Count(v => v.Enabled) == 0)
            {
                return null;
            }

            using var stream = new MemoryStream();
            synth.SetOutputToAudioStream(stream, new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            synth.Speak(line);
            synth.SetOutputToNull();
            var voice = MicResampler.FromPcm16(stream.ToArray());

            // Half a second of quiet either side, as a mic would hear it.
            return new float[8000].Concat(voice).Concat(new float[8000]).ToArray();
        }
        catch (PlatformNotSupportedException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
