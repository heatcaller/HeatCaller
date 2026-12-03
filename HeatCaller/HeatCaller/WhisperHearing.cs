using System.Runtime.Intrinsics.X86;
using Whisper.net;

namespace HeatCaller;

/// <summary>What one Whisper run gave: the words (null for none), and whether it ran at all.</summary>
/// <param name="Words">The cleaned words, or null when nothing worth using was heard.</param>
/// <param name="Ran">False when Whisper couldn't be used, or was busy, so nothing was listened to.</param>
internal readonly record struct WhisperHeard(string? Words, bool Ran)
{
    public static readonly WhisperHeard DidNotRun = new(null, false);

    /// <summary>
    /// Whether talkback should ask Windows' recognition instead.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, lookback of the phase 2c build): asking Windows after
    /// Whisper had rightly heard nothing let Windows put back the made-up
    /// words Whisper was brought in to stop. Windows hears only when Whisper
    /// couldn't listen.
    /// </remarks>
    public bool AskWindowsInstead => !Ran;
}

/// <summary>
/// Whisper on this PC (co-announcer plan, phase 2c): one model, loaded once,
/// used by one caller at a time - talkback's fallback first, then the words
/// the human says.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, Asher said yes to the Whisper download; plan phase 2c,
/// revised after its lookback): Windows' recognition doesn't know unusual
/// names and hears noise as words. Whisper with tonight's names in its
/// prompt writes "Siobhan" as she is on file. Nothing leaves the PC, and
/// nothing is downloaded by the app: the model is shipped beside the exe.
/// A ggml build using instructions the PC lacks kills the process, which
/// can't be caught, so it loads only on a PC with AVX2 and FMA, and a
/// marker written before the first load keeps a PC that died loading it on
/// Windows' recognition - for that version of HeatCaller and that model.
/// </remarks>
internal static class WhisperEngine
{
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);
    private static readonly object LoadGate = new();
    private static Task<WhisperFactory?>? _loading;
    private static volatile string? _problem;
    private static bool? _diedLoadingBefore;
    private static int _talkbackWaiting;

    /// <summary>The file the installer puts beside the exe.</summary>
    public static string BesideTheExe => Path.Combine(AppContext.BaseDirectory, "whisper.bin");

    /// <summary>Written before the first load, removed after it: there after a crash while loading.</summary>
    public static string LoadingMarker => Path.Combine(AppPaths.LocalRoot, "whisper-loading.marker");

    /// <summary>
    /// The model file: beside the exe, or in a source build the one
    /// fetch-whisper.cmd put under Assets. Null when there is none.
    /// </summary>
    public static string? ModelPath
    {
        get
        {
            if (File.Exists(BesideTheExe))
            {
                return BesideTheExe;
            }

            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
            {
                dir = dir.Parent;
            }

            var inRepo = dir is null ? null : Path.Combine(dir.FullName, "HeatCaller", "HeatCaller", "Assets", "Whisper", "whisper.bin");
            return inRepo is not null && File.Exists(inRepo) ? inRepo : null;
        }
    }

    /// <summary>The PC can run this build of whisper.cpp.</summary>
    public static bool CpuCanRunIt => Avx2.IsSupported && Fma.IsSupported;

    /// <summary>Why Whisper can't be used here, or null when it can (it may not be loaded yet).</summary>
    public static string? WhyNot
    {
        get
        {
            if (_problem is { } problem)
            {
                return problem;
            }

            if (ModelPath is null)
            {
                return "the Whisper model isn't on this PC";
            }

            if (!CpuCanRunIt)
            {
                return "this PC's processor is too old for Whisper";
            }

            return DiedLoadingBefore ? "Whisper stopped HeatCaller while loading once before, so this version doesn't use it on this PC" : null;
        }
    }

    /// <summary>Whisper can be used here.</summary>
    public static bool Usable => WhyNot is null;

    /// <summary>Whisper is loading now.</summary>
    public static bool Loading
    {
        get
        {
            lock (LoadGate)
            {
                return _loading is { IsCompleted: false };
            }
        }
    }

    /// <summary>What the marker holds: this version of HeatCaller and the model's size.</summary>
    internal static string MarkerText(string appVersion, long modelBytes) => appVersion + "|" + modelBytes;

    /// <summary>Whether a marker left on disk counts against this version and model.</summary>
    /// <remarks>
    /// WHY (3 Dec 2026, lookback of the phase 2c build): a marker that never
    /// went away kept Whisper off a PC for good - after a power cut while it
    /// loaded, or a test run stopped part way. It now counts only for the
    /// same version and the same model, so an update tries Whisper once more.
    /// </remarks>
    internal static bool MarkerCounts(string? markerText, string appVersion, long modelBytes) =>
        markerText is not null && markerText.Trim() == MarkerText(appVersion, modelBytes);

    private static long ModelBytes => ModelPath is { } path ? new FileInfo(path).Length : 0;

    /// <summary>
    /// The marker was there, for this version and model, before this run
    /// first loaded Whisper.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, build of phase 2c): read once, before this run writes
    /// its own marker. Read each time, the marker this run wrote while
    /// loading made any other check during the load - a talkback question,
    /// say - think Whisper had killed HeatCaller before.
    /// </remarks>
    private static bool DiedLoadingBefore
    {
        get
        {
            lock (LoadGate)
            {
                if (_diedLoadingBefore is { } known)
                {
                    return known;
                }

                string? text = null;
                try
                {
                    if (File.Exists(LoadingMarker))
                    {
                        text = File.ReadAllText(LoadingMarker);
                    }
                }
                catch (IOException)
                {
                    text = null;
                }

                bool counts = MarkerCounts(text, AppVersion.Number, ModelBytes);
                if (text is not null && !counts)
                {
                    // Left by another version or model: it says nothing about this one.
                    TryDelete(LoadingMarker);
                }

                _diedLoadingBefore = counts;
                return counts;
            }
        }
    }

    /// <summary>
    /// Starts loading the model, once, on a background thread, and returns
    /// the load. Never waits for it.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, lookback of the phase 2c build): the first build
    /// loaded the 148 MB model inside the lock every check took, so ticking
    /// Hear what I say again during the first load froze the window until it
    /// had finished. Checks now read a flag; only the load itself waits.
    /// </remarks>
    public static Task<WhisperFactory?> StartLoading()
    {
        lock (LoadGate)
        {
            return _loading ??= Task.Run(Load);
        }
    }

    private static WhisperFactory? Load()
    {
        if (WhyNot is { } why)
        {
            _problem ??= why;
            return null;
        }

        var path = ModelPath!;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LoadingMarker)!);
            File.WriteAllText(LoadingMarker, MarkerText(AppVersion.Number, ModelBytes));
            var factory = WhisperFactory.FromPath(path);
            TryDelete(LoadingMarker);
            return factory;
        }
        catch (Exception ex)
        {
            // A managed failure is not the crash the marker is for.
            TryDelete(LoadingMarker);
            _problem = "Whisper wouldn't load - " + ex.Message;
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // Left: Whisper is then off on this PC for this version, the safe side.
        }
    }

    /// <summary>
    /// Threads for one run: a quarter of the cores, one to three.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, lookback of the phase 2c build): whisper.cpp's
    /// workers are native threads, which don't take the worker's lower
    /// priority, so they run alongside the timing engine at normal priority.
    /// Fewer of them leaves cores free for timing; a club PC that can't keep
    /// up within the budget goes back to Windows' recognition.
    /// </remarks>
    public static int Threads => Math.Clamp(Environment.ProcessorCount / 4, 1, 3);

    /// <summary>
    /// The words in 16 kHz sound. Talkback waits for its turn (up to the
    /// time given); the human's words don't wait at all, so they never hold
    /// a talkback question up and are never used late.
    /// </summary>
    public static async Task<WhisperHeard> HearAsync(float[] samples16k, IReadOnlyCollection<string> names, bool talkback, TimeSpan wait, CancellationToken cancel = default)
    {
        if (!Usable)
        {
            return WhisperHeard.DidNotRun;
        }

        if (talkback)
        {
            Interlocked.Increment(ref _talkbackWaiting);
        }

        bool got;
        try
        {
            got = talkback
                ? await OneAtATime.WaitAsync(wait, cancel).ConfigureAwait(false)
                : Volatile.Read(ref _talkbackWaiting) == 0 && OneAtATime.Wait(0, CancellationToken.None);
        }
        finally
        {
            if (talkback)
            {
                Interlocked.Decrement(ref _talkbackWaiting);
            }
        }

        if (!got)
        {
            return WhisperHeard.DidNotRun;
        }

        try
        {
            var load = StartLoading();
            if (!load.IsCompleted)
            {
                // Talkback waits for the load, within its time; the human's words don't.
                if (!talkback || await Task.WhenAny(load, Task.Delay(wait, cancel)).ConfigureAwait(false) != load)
                {
                    return WhisperHeard.DidNotRun;
                }
            }

            if (await load.ConfigureAwait(false) is not { } factory)
            {
                return WhisperHeard.DidNotRun;
            }

            // WHY (3 Dec 2026, lookback of the phase 2c build): Whisper.net
            // refuses a plain Dispose while it is still working, which a
            // cancel part way through left it doing.
            await using var processor = factory.CreateBuilder()
                .WithLanguage("en")
                .WithPrompt(WhisperText.Prompt(names))
                .WithThreads(Threads)
                .WithTemperature(0)
                .WithNoContext()
                .WithSingleSegment()
                .Build();

            var parts = new List<string>();
            await foreach (var segment in processor.ProcessAsync(samples16k, cancel).ConfigureAwait(false))
            {
                if (segment.NoSpeechProbability > 0.6f)
                {
                    continue;
                }

                parts.Add(segment.Text);
            }

            return new WhisperHeard(WhisperText.Clean(string.Join(" ", parts), names), Ran: true);
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    /// <summary>
    /// Talkback's fallback: Whisper when it can be used, otherwise Windows'
    /// recognition, as before phase 2c.
    /// </summary>
    public static string? RecogniseOnce(byte[] pcm16k, IReadOnlyList<string> names)
    {
        if (Usable)
        {
            try
            {
                var heard = HearAsync(MicResampler.FromPcm16(pcm16k), names, talkback: true, TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
                if (!heard.AskWindowsInstead)
                {
                    return heard.Words;
                }
            }
            catch
            {
                // Windows' recognition, below.
            }
        }

        return WindowsTranscriber.RecogniseOnce(pcm16k, names);
    }
}

/// <summary>A recogniser that can find it isn't keeping up, so HumanHearing swaps it for Windows'.</summary>
internal interface IGivesUp
{
    /// <summary>It stopped; why, in plain words. Raised on any thread.</summary>
    event Action<string>? GaveUp;
}

/// <summary>A recogniser that takes a while to be ready.</summary>
internal interface IStarts
{
    /// <summary>Still getting ready: what it hears now isn't heard yet.</summary>
    bool Starting { get; }

    /// <summary>Done when it is ready, or has found it can't be.</summary>
    Task Ready { get; }
}

/// <summary>
/// The human's words heard by Whisper (co-announcer plan, phase 2c), in place
/// of Windows' recognition when the Whisper model and the Silero model are
/// both there.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, Asher said yes to the downloads; plan phase 2c, revised
/// after its lookback): only talk is worked out, cut at a breath or five
/// seconds, on one worker thread, one piece at a time. A piece waiting when
/// a newer one is ready is dropped, and words from a piece begun more than
/// ten seconds ago are dropped rather than used late: a late word would put
/// a stale card right. The model starts loading as soon as hearing is
/// turned on, so the first words of the night aren't late.
/// </remarks>
internal sealed class WhisperTranscriber : ITranscriber, IGivesUp, IStarts
{
    /// <summary>No frame for this long means a gap (deaf, or a talkback question): the piece under way is dropped.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(0.5);

    private readonly MicResampler _resampler = new();
    private readonly TalkPieces _pieces = new();
    private readonly WhisperBudget _budget = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _ready = new(0, 1);
    private readonly Thread _worker;
    private TalkPiece? _next;
    private IReadOnlyList<string> _names = Array.Empty<string>();
    private DateTime _lastFrameUtc;
    private int _gaveUp;

    private WhisperTranscriber()
    {
        // A load that fails gives up straight away, rather than at the first word.
        WhisperEngine.StartLoading().ContinueWith(
            load =>
            {
                if (load.IsFaulted || load.Result is null)
                {
                    GiveUp(WhisperEngine.WhyNot ?? "Whisper wouldn't load");
                }
            },
            TaskScheduler.Default);
        _worker = new Thread(Work) { IsBackground = true, Name = "HeatCaller Whisper", Priority = ThreadPriority.BelowNormal };
        _worker.Start();
    }

    public event Action<string>? Heard;

    public event Action<string>? GaveUp;

    /// <summary>Starts it, or null when Whisper or Silero can't be used here.</summary>
    public static WhisperTranscriber? TryStart() =>
        WhisperEngine.Usable && SileroModel.Shared() is not null ? new WhisperTranscriber() : null;

    public bool Starting => WhisperEngine.Loading;

    public Task Ready => WhisperEngine.StartLoading();

    public void Listen(IReadOnlyList<string> words) => Volatile.Write(ref _names, words);

    public void Feed(float[] frame, int sampleRate, bool talking)
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        // WHY (3 Dec 2026, lookback of the phase 2c build): after a gap the
        // piece under way was joined to the talk after it, with the time it
        // began, so the new words were dropped as stale.
        var now = DateTime.UtcNow;
        if (TalkPieces.IsGap(_lastFrameUtc, now, Gap))
        {
            _pieces.Reset();
            _resampler.Reset();
        }

        _lastFrameUtc = now;
        if (_pieces.Add(_resampler.To16k(frame, sampleRate), talking, now) is { } piece)
        {
            // A newer piece replaces one still waiting: the older one would be heard late.
            Interlocked.Exchange(ref _next, piece);
            if (_ready.CurrentCount == 0)
            {
                try
                {
                    _ready.Release();
                }
                catch (SemaphoreFullException)
                {
                    // Already signalled.
                }
            }
        }
    }

    private void Work()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                _ready.Wait(_stop.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (Interlocked.Exchange(ref _next, null) is not { } piece || !TalkPieces.StillFresh(piece.StartedUtc, DateTime.UtcNow))
            {
                continue;
            }

            var took = System.Diagnostics.Stopwatch.StartNew();
            WhisperHeard heard;
            try
            {
                heard = WhisperEngine.HearAsync(piece.Samples, Volatile.Read(ref _names), talkback: false, TimeSpan.Zero, _stop.Token).GetAwaiter().GetResult();
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
                // Hearing was turned off part way: a stop, not a failure.
                return;
            }
            catch (Exception ex)
            {
                GiveUp("Whisper failed - " + ex.Message);
                return;
            }

            if (WhisperEngine.WhyNot is { } why)
            {
                GiveUp(why);
                return;
            }

            // Only a run that ran counts against the budget.
            if (heard.Ran && _budget.GiveUpAfter(took.Elapsed))
            {
                GiveUp("Whisper is too slow on this PC to keep up");
                return;
            }

            if (heard.Words is { } words && TalkPieces.StillFresh(piece.StartedUtc, DateTime.UtcNow))
            {
                Heard?.Invoke(words);
            }
        }
    }

    private void GiveUp(string why)
    {
        if (Interlocked.Exchange(ref _gaveUp, 1) == 0)
        {
            GaveUp?.Invoke(why);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        if (Thread.CurrentThread != _worker)
        {
            _worker.Join(TimeSpan.FromSeconds(2));
        }
    }
}
