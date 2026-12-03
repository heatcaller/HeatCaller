using System.Runtime.Intrinsics.X86;
using Whisper.net;

namespace HeatCaller;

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
/// Windows' recognition from then on.
/// </remarks>
internal static class WhisperEngine
{
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);
    private static readonly object LoadGate = new();
    private static WhisperFactory? _factory;
    private static string? _problem;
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
            lock (LoadGate)
            {
                if (_problem is not null)
                {
                    return _problem;
                }
            }

            if (ModelPath is null)
            {
                return "the Whisper model isn't on this PC";
            }

            if (!CpuCanRunIt)
            {
                return "this PC's processor is too old for Whisper";
            }

            return DiedLoadingBefore ? "Whisper stopped HeatCaller while loading once before, so it isn't used on this PC" : null;
        }
    }

    private static bool? _diedLoadingBefore;

    /// <summary>
    /// The marker was there before this run first loaded Whisper.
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
                return _diedLoadingBefore ??= File.Exists(LoadingMarker);
            }
        }
    }

    /// <summary>Whisper can be used here.</summary>
    public static bool Usable => WhyNot is null;

    /// <summary>Loads the model, once. Slow (a 148 MB file): never on the window's thread.</summary>
    private static WhisperFactory? Factory()
    {
        lock (LoadGate)
        {
            if (_factory is not null || _problem is not null)
            {
                return _factory;
            }

            if (WhyNot is { } why || ModelPath is not { } path)
            {
                _problem ??= "the Whisper model isn't on this PC";
                return null;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LoadingMarker)!);
                File.WriteAllText(LoadingMarker, DateTime.UtcNow.ToString("O"));
                _factory = WhisperFactory.FromPath(path);
                File.Delete(LoadingMarker);
                return _factory;
            }
            catch (Exception ex)
            {
                // A managed failure is not the crash the marker is for.
                try
                {
                    File.Delete(LoadingMarker);
                }
                catch
                {
                    // Left: Whisper is then off on this PC, the safe side.
                }

                _problem = "Whisper wouldn't load - " + ex.Message;
                return null;
            }
        }
    }

    /// <summary>Threads for one run: half the cores, one to four.</summary>
    public static int Threads => Math.Clamp(Environment.ProcessorCount / 2, 1, 4);

    /// <summary>
    /// The words in 16 kHz sound, or null. Talkback waits for its turn (up
    /// to the time given); the human's words don't wait at all, so they
    /// never hold a talkback question up and are never used late.
    /// </summary>
    public static async Task<string?> HearAsync(float[] samples16k, IReadOnlyCollection<string> names, bool talkback, TimeSpan wait, CancellationToken cancel = default)
    {
        if (!Usable)
        {
            return null;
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
            return null;
        }

        try
        {
            if (Factory() is not { } factory)
            {
                return null;
            }

            using var processor = factory.CreateBuilder()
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

            return WhisperText.Clean(string.Join(" ", parts), names);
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
                if (HearAsync(MicResampler.FromPcm16(pcm16k), names, talkback: true, TimeSpan.FromSeconds(5)).GetAwaiter().GetResult() is { } words)
                {
                    return words;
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
/// a stale card right.
/// </remarks>
internal sealed class WhisperTranscriber : ITranscriber, IGivesUp
{
    private readonly MicResampler _resampler = new();
    private readonly TalkPieces _pieces = new();
    private readonly WhisperBudget _budget = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _ready = new(0, 1);
    private readonly Thread _worker;
    private TalkPiece? _next;
    private IReadOnlyList<string> _names = Array.Empty<string>();
    private int _gaveUp;

    private WhisperTranscriber()
    {
        _worker = new Thread(Work) { IsBackground = true, Name = "HeatCaller Whisper", Priority = ThreadPriority.BelowNormal };
        _worker.Start();
    }

    public event Action<string>? Heard;

    public event Action<string>? GaveUp;

    /// <summary>Starts it, or null when Whisper or Silero can't be used here.</summary>
    public static WhisperTranscriber? TryStart() =>
        WhisperEngine.Usable && SileroModel.Shared() is not null ? new WhisperTranscriber() : null;

    public void Listen(IReadOnlyList<string> words) => Volatile.Write(ref _names, words);

    public void Feed(float[] frame, int sampleRate, bool talking)
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        if (_pieces.Add(_resampler.To16k(frame, sampleRate), talking, DateTime.UtcNow) is { } piece)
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
            string? words;
            try
            {
                words = WhisperEngine.HearAsync(piece.Samples, Volatile.Read(ref _names), talkback: false, TimeSpan.Zero, _stop.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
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

            if (_budget.GiveUpAfter(took.Elapsed))
            {
                GiveUp("Whisper is too slow on this PC to keep up");
                return;
            }

            if (words is not null && TalkPieces.StillFresh(piece.StartedUtc, DateTime.UtcNow))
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
        _worker.Join(TimeSpan.FromSeconds(2));
    }
}
