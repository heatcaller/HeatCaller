using System.Collections.Concurrent;
using System.Globalization;
using System.Speech.AudioFormat;
using System.Speech.Recognition;

namespace HeatCaller;

/// <summary>Speech to text on this PC, fed the mic's frames.</summary>
internal interface ITranscriber : IDisposable
{
    /// <summary>A stretch of words heard. Raised on any thread.</summary>
    event Action<string>? Heard;

    /// <summary>The words worth listening for tonight: the names and the race's words.</summary>
    void Listen(IReadOnlyList<string> words);

    /// <summary>A frame of the mic, mono floats at its own rate, and whether the mic's detector heard talk in it.</summary>
    void Feed(float[] frame, int sampleRate, bool talking);
}

/// <summary>
/// The human's words as heard on this PC (co-announcer plan, phase 2b):
/// turned on and off, the night's words kept or not, and the words handed
/// on to the Announcer window.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"; he chose earlier: "option for keeping
/// transcript"): the words never leave this PC. They are used as they come
/// and then dropped, unless the club picks to keep them for the night, and
/// either way a mark on the card says HeatCaller is listening for words.
/// </remarks>
internal sealed class HumanHearing : IDisposable
{
    private readonly Func<ITranscriber?> _start;
    private readonly Func<ITranscriber?>? _fallback;
    private IReadOnlyList<string> _listening = Array.Empty<string>();
    private readonly List<(DateTime AtUtc, string Words)> _kept = new();
    private readonly object _gate = new();
    private readonly object _swap = new();
    private ITranscriber? _transcriber;
    private DateTime _keptNight;
    private DateTime? _gaveUpNight;
    private Func<DateTime> _now = () => DateTime.Now;

    /// <param name="start">Starts the recogniser, or null when this PC can't recognise speech.</param>
    /// <param name="fallback">Starts the recogniser to use when the first gives up (IGivesUp), or null for none.</param>
    public HumanHearing(Func<ITranscriber?> start, Func<ITranscriber?>? fallback = null)
    {
        _start = start;
        _fallback = fallback;
    }

    /// <summary>
    /// Hearing on this PC: Whisper when its model and Silero's are both
    /// there, otherwise Windows' own speech recognition; never in the test run.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, Asher said yes to the Whisper download; co-announcer
    /// plan phase 2c): see WhisperTranscriber. Windows' recognition stays
    /// underneath, and takes over for the night if Whisper can't keep up.
    /// </remarks>
    public static HumanHearing ForThisPc() => new(
        () => AudioBus.Silent ? null : (ITranscriber?)WhisperTranscriber.TryStart() ?? WindowsTranscriber.TryStart(),
        () => AudioBus.Silent ? null : WindowsTranscriber.TryStart());

    /// <summary>The recogniser in use went back to Windows' for the night; why, in plain words. Raised on any thread.</summary>
    public event Action<string>? FellBack;

    /// <summary>On, Problem or Starting may have changed. Raised on any thread.</summary>
    public event Action? StateChanged;

    /// <summary>The recogniser is still getting ready (Whisper loading).</summary>
    public bool Starting => _transcriber is IStarts { Starting: true };

    /// <summary>The clock, for tests of the 6am rule.</summary>
    internal Func<DateTime> Now
    {
        set => _now = value;
    }

    /// <summary>Whether words are being heard now.</summary>
    public bool On => _transcriber is not null;

    /// <summary>Why words can't be heard, in plain words, when they were asked for and can't be.</summary>
    public string? Problem { get; private set; }

    /// <summary>Keep what's heard until 6am, rather than use it and drop it.</summary>
    public bool KeepForTheNight { get; set; }

    /// <summary>Words heard. Raised on any thread.</summary>
    public event Action<string>? Heard;

    /// <summary>
    /// True while what's heard isn't the human's commentary (a talkback
    /// question): those words are neither kept nor raised.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, review of phase 3): a talkback question was dropped
    /// by the Announcer window, but only after it had been kept with the
    /// night's words, so "Keep what's heard" stored the questions too.
    /// </remarks>
    public Func<bool>? Ignoring { get; set; }

    /// <summary>Tonight's kept words, oldest first. Empty unless kept.</summary>
    public IReadOnlyList<(DateTime AtUtc, string Words)> KeptTonight
    {
        get
        {
            lock (_gate)
            {
                return _kept.ToList();
            }
        }
    }

    /// <summary>Turns hearing on or off.</summary>
    public void Use(bool on)
    {
        if (on == On)
        {
            return;
        }

        if (!on)
        {
            ITranscriber? old;
            lock (_swap)
            {
                old = _transcriber;
                _transcriber = null;
                Problem = null;
            }

            old?.Dispose();
            lock (_gate)
            {
                _kept.Clear();
            }

            StateChanged?.Invoke();
            return;
        }

        // WHY (3 Dec 2026, lookback of the phase 2c build): "for the rest of
        // tonight" was not kept - unticking and ticking again brought back
        // the recogniser that had given up. Until 6am it starts as the
        // fallback.
        bool gaveUpTonight = _gaveUpNight == TonightAtTheTrack.NightOf(_now()) && _fallback is not null;
        lock (_swap)
        {
            Begin(gaveUpTonight ? _fallback!() : _start());
        }

        StateChanged?.Invoke();
    }

    /// <summary>Called with _swap held.</summary>
    private void Begin(ITranscriber? transcriber)
    {
        _transcriber = transcriber;
        Problem = transcriber is null ? "This PC can't recognise speech, so HeatCaller isn't hearing words." : null;
        if (transcriber is null)
        {
            return;
        }

        transcriber.Heard += OnHeard;
        if (transcriber is IStarts { Starting: true } starts)
        {
            // The mark says "starting" until it is ready.
            starts.Ready.ContinueWith(_ => StateChanged?.Invoke(), TaskScheduler.Default);
        }

        if (transcriber is IGivesUp gives)
        {
            gives.GaveUp += why => FallBack(transcriber, why);
        }

        if (_listening.Count > 0)
        {
            transcriber.Listen(_listening);
        }
    }

    /// <summary>
    /// The recogniser gave up (Whisper too slow, or failing): Windows' takes
    /// over, with the same names, the kept words and the same listeners.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, lookback of the phase 2c build): the swap is made
    /// under a lock and only while the one giving up is still in use, so a
    /// recogniser that gives up as hearing is turned off doesn't start
    /// another that nothing would ever close.
    /// </remarks>
    private void FallBack(ITranscriber from, string why)
    {
        lock (_swap)
        {
            if (!ReferenceEquals(_transcriber, from) || _fallback is null)
            {
                return;
            }

            from.Heard -= OnHeard;
            _gaveUpNight = TonightAtTheTrack.NightOf(_now());
            Begin(_fallback());
        }

        // Off the giving-up thread: Dispose waits for that thread to end.
        _ = Task.Run(from.Dispose);
        FellBack?.Invoke(why);
        StateChanged?.Invoke();
    }

    /// <summary>
    /// Goes to the fallback now, when the recogniser in use can give up -
    /// because what feeds it has changed under it.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, lookback of the phase 2c build): Whisper is only
    /// handed what Silero takes for talk. When Silero stops and the mic goes
    /// by loudness, Whisper would be handed engine noise as talk, so hearing
    /// goes to Windows' recognition too.
    /// </remarks>
    public void FallBackNow(string why)
    {
        if (_transcriber is { } current and IGivesUp)
        {
            FallBack(current, why);
        }
    }

    /// <summary>Tonight's names and race words, for the recogniser.</summary>
    public void Listen(IEnumerable<string> names)
    {
        _listening = HeardWords.Grammar(names);
        _transcriber?.Listen(_listening);
    }

    /// <summary>A mic frame, from BoothMic.FrameHeard.</summary>
    /// <remarks>
    /// WHY (3 Dec 2026, lookback of the phase 2c plan): a talkback question
    /// was only dropped when its words came back, and words that took longer
    /// than talkback's quiet window to come back were kept as commentary.
    /// Talkback's sound is now never handed to the recogniser at all.
    /// </remarks>
    public void Feed(float[] frame, int sampleRate, bool talking)
    {
        if (Ignoring?.Invoke() == true)
        {
            return;
        }

        Volatile.Read(ref _transcriber)?.Feed(frame, sampleRate, talking);
    }

    private void OnHeard(string words)
    {
        if (string.IsNullOrWhiteSpace(words) || Ignoring?.Invoke() == true)
        {
            return;
        }

        var nowLocal = DateTime.Now;
        lock (_gate)
        {
            // A race night runs 6am to 6am: kept words go when the next one starts.
            var night = TonightAtTheTrack.NightOf(nowLocal);
            if (night != _keptNight)
            {
                _keptNight = night;
                _kept.Clear();
            }

            if (KeepForTheNight)
            {
                _kept.Add((DateTime.UtcNow, words.Trim()));
            }
            else
            {
                _kept.Clear();
            }
        }

        Heard?.Invoke(words.Trim());
    }

    public void Dispose() => Use(false);
}

/// <summary>
/// Windows' own speech recognition (System.Speech), on the mic's frames,
/// listening for tonight's names and race words, with dictation behind them.
/// Free, on this PC, and nothing sent anywhere.
/// </summary>
internal sealed class WindowsTranscriber : ITranscriber
{
    private const int Rate = 16000;
    private readonly SpeechRecognitionEngine _engine;
    private readonly FrameStream _stream = new();
    private Grammar? _names;

    private WindowsTranscriber(SpeechRecognitionEngine engine)
    {
        _engine = engine;
        _engine.SpeechRecognized += (_, e) =>
        {
            if (e.Result is { Confidence: >= 0.5f } r)
            {
                Heard?.Invoke(r.Text);
            }
        };
        _engine.LoadGrammar(new DictationGrammar());
        _engine.SetInputToAudioStream(_stream, new SpeechAudioFormatInfo(Rate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
        _engine.RecognizeAsync(RecognizeMode.Multiple);
    }

    public event Action<string>? Heard;

    /// <summary>
    /// Talkback's fallback (2 Dec 2026, co-announcer plan phase 3 step 4):
    /// one held question, 16 kHz 16-bit mono, heard by this PC with
    /// tonight's names as a grammar - or null when nothing was made out or
    /// there is no English recogniser.
    /// </summary>
    public static string? RecogniseOnce(byte[] pcm16k, IReadOnlyList<string> names)
    {
        try
        {
            var info = SpeechRecognitionEngine.InstalledRecognizers()
                .FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en");
            if (info is null)
            {
                return null;
            }

            // WHY (3 Dec 2026, review of phase 3): a grammar of "anything,
            // a name, anything" matches its wildcards as garbage, so the words
            // around the name were lost ("where's Mia" came back as "Mia"),
            // and one Recognize stops at the first pause, so "how far back
            // is Mia ... from the lead" lost its end. Dictation alone, with
            // tonight's names as a grammar of their own for a name said on
            // its own, heard phrase by phrase to the end of the audio.
            using var engine = new SpeechRecognitionEngine(info);
            engine.LoadGrammar(new DictationGrammar());
            if (names.Count > 0)
            {
                engine.LoadGrammar(new Grammar(new GrammarBuilder(new Choices(names.ToArray())) { Culture = info.Culture }) { Name = "tonight's names" });
            }

            using var audio = new MemoryStream(pcm16k);
            engine.SetInputToAudioStream(audio, new SpeechAudioFormatInfo(Rate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            var phrases = new List<string>();
            var took = System.Diagnostics.Stopwatch.StartNew();
            while (took.Elapsed < TimeSpan.FromSeconds(10) && audio.Position < audio.Length)
            {
                var r = engine.Recognize(TimeSpan.FromSeconds(5));
                if (r is null)
                {
                    break;
                }

                if (r.Confidence >= 0.3f && !string.IsNullOrWhiteSpace(r.Text))
                {
                    phrases.Add(r.Text.Trim());
                }
            }

            return phrases.Count == 0 ? null : string.Join(" ", phrases);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Starts it, or null when this PC has no English recogniser.</summary>
    public static WindowsTranscriber? TryStart()
    {
        try
        {
            var info = SpeechRecognitionEngine.InstalledRecognizers()
                .FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en");
            return info is null ? null : new WindowsTranscriber(new SpeechRecognitionEngine(info));
        }
        catch
        {
            return null;
        }
    }

    public void Listen(IReadOnlyList<string> words)
    {
        if (words.Count == 0)
        {
            return;
        }

        try
        {
            // WHY (2 Dec 2026, review of phase 2b): a plain list of names only
            // matches an utterance that is one name and nothing else, so a
            // name inside a sentence fell to dictation, which doesn't know
            // unusual names. This matches a name anywhere in what is said,
            // with the call after it when there is one: "... Tom into third ...".
            var culture = _engine.RecognizerInfo.Culture;
            var call = new GrammarBuilder { Culture = culture };
            call.Append(new GrammarBuilder(new Choices(HeardWords.LinkWords.ToArray())), 0, 2);
            call.Append(new Choices(HeardWords.CallWords.ToArray()));

            var anything = new GrammarBuilder { Culture = culture };
            anything.AppendWildcard();

            var builder = new GrammarBuilder { Culture = culture };
            builder.Append(anything, 0, 1);
            builder.Append(new Choices(words.ToArray()));
            builder.Append(call, 0, 1);
            builder.Append(anything, 0, 1);
            var grammar = new Grammar(builder) { Weight = 1.0f, Name = "tonight's names" };
            if (_names is not null)
            {
                _engine.UnloadGrammar(_names);
            }

            _engine.LoadGrammar(grammar);
            _names = grammar;
        }
        catch
        {
            // Dictation still hears them; the names grammar only makes them surer.
        }
    }

    // WHY (3 Dec 2026, phase 2c): one resampler for the stream, so its
    // frames join up instead of each starting afresh.
    private readonly MicResampler _resampler = new();

    public void Feed(float[] frame, int sampleRate, bool talking) => _stream.Write(MicResampler.ToPcm16(_resampler.To16k(frame, sampleRate)));

    /// <summary>A mono frame at any rate as 16 kHz, 16-bit samples - one frame on its own (see MicResampler).</summary>
    internal static byte[] To16k(float[] frame, int sampleRate) => MicResampler.ToPcm16(new MicResampler().To16k(frame, sampleRate));

    public void Dispose()
    {
        try
        {
            _engine.RecognizeAsyncCancel();
        }
        catch
        {
        }

        _stream.Close();
        _engine.Dispose();
    }

    /// <summary>A stream the recogniser reads, blocking until the mic writes more.</summary>
    private sealed class FrameStream : Stream
    {
        private readonly BlockingCollection<byte[]> _chunks = new(boundedCapacity: 500);
        private byte[] _current = Array.Empty<byte>();
        private int _at;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }

        public void Write(byte[] chunk)
        {
            if (chunk.Length > 0 && !_chunks.IsAddingCompleted)
            {
                // A recogniser that has fallen behind drops the newest audio rather than hold up the mic's thread.
                _chunks.TryAdd(chunk);
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            while (_at >= _current.Length)
            {
                if (!_chunks.TryTake(out var next, Timeout.Infinite))
                {
                    return 0;
                }

                _current = next;
                _at = 0;
            }

            int n = Math.Min(count, _current.Length - _at);
            Array.Copy(_current, _at, buffer, offset, n);
            _at += n;
            return n;
        }

        public override void Close()
        {
            _chunks.CompleteAdding();
            base.Close();
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
