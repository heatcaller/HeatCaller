using System.Diagnostics;
using System.Text;

using LLama;
using LLama.Common;
using LLama.Sampling;

namespace HeatCaller;

/// <summary>
/// Writes commentary with a small model running INSIDE this process, from a
/// file shipped beside HeatCaller.exe.
///
/// This is the offline brain, and "offline" is the whole design brief. The
/// relay writes better lines through a model no race laptop could run, and
/// it is what writes whenever the club has internet. This exists for the
/// night the track Wi-Fi is down - which is precisely why the model file is
/// BUNDLED rather than downloaded on first run. A club whose internet is
/// unreliable is the club that needs this most, and it is also the club that
/// would never successfully fetch it. See fetch-llm.cmd and the
/// PublishLocalModel target in the csproj.
///
/// It replaces <see cref="LocalLlmClient"/>, which needed Ollama: a separate
/// install, a command prompt, and "ollama pull" before the best feature in
/// the app did anything. Nobody at a club should have to do that. Ollama
/// stays available as a setting for people who already run it, and the two
/// are interchangeable through <see cref="ICommentaryBrain"/>.
///
/// Everything here is best-effort, exactly as the interface demands: every
/// path returns null rather than throwing, so CommentaryService never needs
/// a second failure path. Commentary is the garnish, and a brain that is
/// slow, missing or broken must cost a race night nothing but the colour.
/// </summary>
public sealed class BundledLlmClient : ICommentaryBrain, IDisposable
{
    /// <summary>
    /// What the model file is called wherever it lives.
    ///
    /// Deliberately the app's own name for it rather than the model's, so
    /// swapping which model ships is a change to fetch-llm.cmd and nothing
    /// else. The console says which file it loaded, so a swapped model is
    /// still findable.
    /// </summary>
    public const string ModelFileName = "commentary.gguf";

    /// <summary>
    /// Anything smaller than this is a broken download or a git-lfs pointer,
    /// not a model. Same reasoning as KokoroSpeech.SmallestRealModel: loading
    /// a truncated file fails in a way that is much harder to read than
    /// simply refusing it. The model shipped today is about 440 MB; this is
    /// set well below that so a deliberately smaller model still passes.
    /// </summary>
    private const long SmallestRealModel = 100L * 1024 * 1024;

    /// <summary>
    /// Below this much total RAM the model is not even attempted.
    ///
    /// The file is ~440 MB and the context costs more on top, and a track PC
    /// is also running the timing decoders, the voice and the big screen. A
    /// machine this small is better off with no colour than with HeatCaller
    /// swapping to disk mid-race.
    /// </summary>
    private const long LeastUsefulRam = 2L * 1024 * 1024 * 1024;

    /// <summary>
    /// How much room the prompt and answer get. The briefs carry a good deal
    /// of race fact, so this is not as small as a 0.6B model's own minimum
    /// would allow - but every token here costs RAM in the KV cache, and
    /// this is a race PC.
    /// </summary>
    private const uint ContextSize = 4096;

    /// <summary>
    /// Where a downloaded model lands, for the portable zip and for anyone
    /// swapping a bigger one in by hand. The bundled copy beside the exe is
    /// preferred; this is the fallback, the same two-path arrangement
    /// KokoroSpeech uses for the voice.
    /// </summary>
    private static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Edition.FolderName,
        "LocalModel");

    /// <summary>Beside HeatCaller.exe - what the installer puts there.</summary>
    internal static string BundledModelPath => Path.Combine(AppContext.BaseDirectory, ModelFileName);

    /// <summary>In LocalAppData - never written to by the publish.</summary>
    internal static string DownloadedModelPath => Path.Combine(Folder, ModelFileName);

    /// <summary>
    /// A model file named on the Commentary page, for a club with a strong
    /// PC that wants a bigger one. Empty on every normal install.
    /// </summary>
    public string? ModelPathOverride { get; init; }

    /// <summary>
    /// Hard ceiling per request, as LocalLlmClient has. Commentary that
    /// arrives after the moment has passed is worse than none, so a slow
    /// model is a failure rather than something to wait for.
    /// </summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>
    /// How many threads inference may use. Half the machine's cores, at most
    /// four: this runs beside the decoder reads, the voice and the screen,
    /// and taking every core to write one sentence is how a lap gets missed.
    /// </summary>
    public int Threads { get; init; } = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);

    /// <inheritdoc />
    public event Action<string>? StatusMessage;

    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// ONE INFERENCE AT A TIME. This is not an optimisation; without it the
    /// app dies.
    ///
    /// Commentary is written concurrently by design - FallbackCommentaryBrain
    /// says so itself ("a race intro written while a cold open is in flight")
    /// - and that was free when the local brain was Ollama, because
    /// concurrency was a separate process's problem. Running two inferences
    /// at once in THIS process is not free: it thrashes the CPU the race is
    /// also using, every line blows its deadline, and llama.cpp eventually
    /// takes the whole app down with it. A race night that saw this got a
    /// recap that took 64.9 seconds against a 1.2-second baseline, two
    /// timeouts, and then a crash on the next race.
    ///
    /// So lines queue. A line still waiting when its deadline passes gives
    /// up and falls through to the templates, which is exactly what should
    /// happen to a line nobody is waiting for any more - commentary is the
    /// garnish, and the race comes first.
    ///
    /// STATIC, ONE PER PROCESS (14 Oct 2026). It was per client, but the
    /// weights it protects are per process, and the Commentary page builds
    /// a new client on every settings change and warms it up at once - so
    /// the new client's warm-up ran beside the old client's line, which is
    /// the very concurrency this exists to stop. Worse, a changed model file
    /// swaps the shared weights and disposes the old ones, and that swap
    /// happens inside this gate; with one gate per client it could free the
    /// weights out from under another client's executor still writing. One
    /// gate for the whole process means no line is ever being written while
    /// the weights are swapped.
    /// </summary>
    private static readonly SemaphoreSlim _oneAtATime = new(1, 1);

    /// <summary>
    /// Settings the weights were loaded with, kept so each call can make its
    /// own executor from them. A StatelessExecutor is a thin wrapper that
    /// builds a fresh context per call, so making one per line costs nothing
    /// and shares no state between lines.
    /// </summary>
    private ModelParams? _parameters;

    /// <summary>
    /// Which shared weights this client chose (see <see cref="WeightsKey"/>),
    /// set once it has been handed them. The static set can be swapped by
    /// another client, so the fast path checks the set is still this one
    /// (10 Nov 2026, bug hunt 16).
    /// </summary>
    private string? _weightsKey;

    /// <summary>
    /// The key one loaded set of weights is shared under. Threads and context
    /// size are in it as well as the path: they are baked into the loaded
    /// model, so a client asking for different ones cannot be handed this copy.
    /// </summary>
    private string WeightsKey(string path) => string.Join('\u001f', path, ContextSize, Threads);

    /// <summary>
    /// True when a client may write with the weights the process holds
    /// without going through the load path: they must be the ones it chose,
    /// and no other load may be pending - that load has to hear about this
    /// request first (10 Nov 2026, bug hunt 16).
    /// </summary>
    internal static bool CanUseHeldWeights(string? loadedKey, string? clientKey, bool loadPending) =>
        clientKey is not null && loadedKey == clientKey && !loadPending;

    /// <summary>
    /// True when asking for the model already held means a different load
    /// still under way has been overtaken and must not install itself - it
    /// would dispose the held weights under a line using them
    /// (10 Nov 2026, bug hunt 16).
    /// </summary>
    internal static bool OvertakesPendingLoad(string? loadedKey, string? loadingKey, string key) =>
        loadedKey == key && loadingKey is not null && loadingKey != key;

    // ------------------------------------------------------------------
    // The weights are loaded ONCE PER PROCESS, not once per client.
    //
    // This is the fix for a bug worth describing, because the shape of it
    // will come back. The Commentary page rebuilds its brain whenever
    // anything changes, which was free for years: the local brain was an
    // HTTP client holding an endpoint string, and building a hundred of
    // them cost nothing. The built-in model broke that assumption without
    // changing the code that relied on it - every rebuild read 440 MB off
    // disk and held a second copy of the weights while the first was
    // collected. The console showed it plainly: "Loaded commentary.gguf"
    // five times in a minute from nothing but moving around the app.
    //
    // Caching per client only moved the problem, since whoever holds the
    // client decides how long it lives. Caching here ends it. A
    // LLamaWeights is immutable and read-only once loaded, and
    // StatelessExecutor makes a fresh context per call anyway, so every
    // client in the process can share one set safely - which is how
    // llama.cpp is meant to be used. Building a BundledLlmClient is cheap
    // again, which restores the assumption the whole page rests on.
    //
    // They are deliberately never released. ~500 MB resident for the
    // session is the right trade on a race PC: it is exactly what Ollama's
    // 30-minute keep_alive was emulating, and it means the first segment of
    // the night does not pay a cold load. Switching to a different model
    // file swaps them; nothing else unloads them.
    // ------------------------------------------------------------------
    private static readonly SemaphoreSlim LoadGate = new(1, 1);
    private static string? _loadedKey;
    private static LLamaWeights? _loadedWeights;

    /// <summary>
    /// The load under way, if one is, and the key it is loading - shared by
    /// every caller who wants that model (22 Oct 2026, known issues). Only
    /// touched under LoadGate.
    ///
    /// WHY: the load used to run INSIDE LoadGate, awaited by whoever got
    /// there first, and Task.Run's token only stops a load that has not
    /// begun. A cold load can take a minute on a slow PC, and the caller's
    /// timeout - a segment that must be written before the next race - was
    /// simply not heard until it had finished. Now the load runs on its own
    /// and each caller waits on it with its own token (WaitAsync), so a
    /// caller that gives up stops waiting at once, and the load carries on
    /// for the next one rather than being started again.
    /// </summary>
    private static Task<LLamaWeights>? _loading;
    private static string? _loadingKey;

    /// <summary>
    /// The process's weights when they are the ones this key asks for and
    /// no load is pending, or null - the check the callers make without
    /// LoadGate.
    ///
    /// The ORDER of the three reads is the point: pending load first, the
    /// weights last. LoadSharedAsync installs the other way round (weights,
    /// key, then clears the pending load), so seeing "nothing pending" here
    /// means that install had finished and the key and weights read after
    /// it are the new ones - never the set it is about to dispose.
    /// </summary>
    private static LLamaWeights? HeldWeightsFor(string? clientKey)
    {
        var pending = Volatile.Read(ref _loading) is not null;
        var loadedKey = Volatile.Read(ref _loadedKey);
        var held = Volatile.Read(ref _loadedWeights);

        return CanUseHeldWeights(loadedKey, clientKey, pending) ? held : null;
    }

    /// <summary>
    /// Set when loading failed in a way that will not get better by trying
    /// again: no model file, not enough RAM, or the native library refusing
    /// to load on this CPU. Checked before every call so a machine that
    /// cannot run this pays the cost once rather than per line.
    /// </summary>
    private bool _unavailable;
    private string? _unavailableWhy;

    /// <summary>
    /// Set when the warm-up's own timed line came back slower than a live
    /// call is allowed to take. See <see cref="TooSlow"/>.
    /// </summary>
    private bool _tooSlow;
    private TimeSpan _measured;

    /// <summary>
    /// True when this machine has been measured and cannot write a line
    /// inside the live budget.
    ///
    /// This is the answer to not knowing what hardware a club has. Rather
    /// than guess a minimum specification and publish it, the warm-up writes
    /// one throwaway line and times it on the actual PC. A machine that
    /// misses the budget turns the local brain off and says so on the
    /// Commentary page - which is far better than every Core segment waiting
    /// the full timeout and then falling through to nothing anyway, all
    /// night, with no explanation.
    /// </summary>
    public bool TooSlow => _tooSlow;

    /// <summary>How long the measured line took. Zero until warm-up has run.</summary>
    public TimeSpan Measured => _measured;

    /// <summary>Why this machine cannot use the built-in model. Null when it can, or when nothing has been tried yet.</summary>
    public string? Unavailable => _unavailableWhy;

    /// <inheritdoc />
    public string Describe => _tooSlow
        ? "the built-in model (too slow on this PC)"
        : _unavailableWhy is not null
            ? $"the built-in model ({_unavailableWhy})"
            : "the built-in model";

    /// <summary>
    /// Which model file this will load, or null when there isn't one.
    /// Bundled first, then downloaded, with a hand-named override ahead of
    /// both.
    /// </summary>
    internal string? ResolveModelPath()
    {
        if (!string.IsNullOrWhiteSpace(ModelPathOverride) && IsRealModel(ModelPathOverride))
        {
            return ModelPathOverride;
        }

        if (IsRealModel(BundledModelPath))
        {
            return BundledModelPath;
        }

        return IsRealModel(DownloadedModelPath) ? DownloadedModelPath : null;
    }

    /// <summary>True when there is a model file big enough to be real.</summary>
    internal static bool IsModelAvailable =>
        IsRealModel(BundledModelPath) || IsRealModel(DownloadedModelPath);

    /// <summary>
    /// IsModelAvailable, counting a model file named on the Commentary page
    /// as well - the same three places ResolveModelPath looks. What decides
    /// whether there is a model on this PC to take over when the relay's
    /// month runs out.
    /// </summary>
    internal static bool IsModelAvailableWith(string? overridePath) =>
        (!string.IsNullOrWhiteSpace(overridePath) && IsRealModel(overridePath)) || IsModelAvailable;

    private static bool IsRealModel(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            var file = new FileInfo(path);
            return file.Exists && file.Length >= SmallestRealModel;
        }
        catch
        {
            // An unreadable path is a missing model as far as this is
            // concerned - there is nothing a race night can do about it.
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<string?> GenerateAsync(
        string systemPrompt,
        string userPrompt,
        int maxTokens,
        double temperature = 0.7,
        CancellationToken ct = default,
        TimeSpan? timeout = null)
    {
        if (_unavailable || _tooSlow)
        {
            return null;
        }

        var effectiveTimeout = timeout ?? Timeout;

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(effectiveTimeout);

        try
        {
            var (text, hitLimit) = await RunGuardedAsync(
                systemPrompt,
                userPrompt,
                maxTokens,
                temperature,
                timeoutCts.Token).ConfigureAwait(false);

            // The token budget is a safety net, not the length asked for -
            // but a model that runs long stops mid-sentence, and the
            // announcer then reads "...and we can't wait to" and stops.
            if (hitLimit && text is not null)
            {
                var whole = LlmText.UpToLastWholeSentence(text);

                StatusMessage?.Invoke(whole is null
                    ? "[llm] The answer ran past its length limit before finishing a sentence - not used."
                    : "[llm] The answer ran past its length limit - kept it up to the last complete sentence.");

                text = whole;
            }

            // The brief's own shape decides how the answer may be tidied: a
            // tagged two-hander has to keep its tags and its line breaks.
            return LlmText.CleanLine(text, maxTokens, LlmText.AsksForTaggedTurns(userPrompt));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            StatusMessage?.Invoke($"[llm] Timed out after {effectiveTimeout.TotalSeconds:0.#}s - falling back to templates.");
            return null;
        }
        catch (OperationCanceledException)
        {
            // Called off by the caller - a round intro past its budget, or
            // the recap's interview once the next race is called. Not a
            // failure: the caller says why in its own words.
            StatusMessage?.Invoke("[llm] Request called off before the model answered.");
            return null;
        }
        catch (Exception ex)
        {
            StatusMessage?.Invoke($"[llm] {ex.GetType().Name}: {ex.Message} - falling back to templates.");
            return null;
        }
    }

    /// <summary>
    /// Waits its turn, then writes one line. Everything that reaches the
    /// model goes through here - see the note on _oneAtATime for why that
    /// matters more than it looks.
    /// </summary>
    /// <param name="timed">
    /// Warm-up's stopwatch, when it is measuring. Started only once the turn
    /// has come and the weights are loaded, so it times the writing alone.
    /// </param>
    private async Task<(string? Text, bool HitLimit)> RunGuardedAsync(
        string systemPrompt,
        string userPrompt,
        int maxTokens,
        double temperature,
        CancellationToken ct,
        Stopwatch? timed = null)
    {
        // The deadline covers the queueing as well as the writing, on
        // purpose: a line that spent its whole budget waiting for another
        // one is a line whose moment has passed.
        await _oneAtATime.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            var ready = await GetWeightsAsync(ct).ConfigureAwait(false);

            if (ready is null)
            {
                return (null, false);
            }

            var (weights, parameters) = ready.Value;

            timed?.Restart();

            return await RunAsync(
                new StatelessExecutor(weights, parameters),
                systemPrompt,
                userPrompt,
                maxTokens,
                temperature,
                ct).ConfigureAwait(false);
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    /// <summary>
    /// Generates once and says whether it stopped because it ran out of
    /// tokens. Split out so warm-up can time a real line through exactly the
    /// same path a race night uses.
    /// </summary>
    private static async Task<(string? Text, bool HitLimit)> RunAsync(
        StatelessExecutor executor,
        string systemPrompt,
        string userPrompt,
        int maxTokens,
        double temperature,
        CancellationToken ct)
    {
        var inference = new InferenceParams
        {
            MaxTokens = maxTokens,

            // The chat tags themselves, so generation stops at the end of
            // the assistant's turn instead of carrying on and inventing the
            // next one - which small models do constantly.
            AntiPrompts = new[] { "<|im_end|>", "<|im_start|>" },

            // Keeps the special tokens out of the text. They are stop
            // markers, not words, and they must never reach the voice.
            DecodeSpecialTokens = false,

            // A fresh pipeline per call: Temperature is init-only, and the
            // "phrasing variety" setting is a per-call argument.
            SamplingPipeline = new DefaultSamplingPipeline
            {
                Temperature = (float)temperature,

                // Small models repeat themselves across a night far more
                // than a large one does - the same phrasing three heats
                // running is the thing most likely to break the illusion.
                RepeatPenalty = 1.1f,
            },
        };

        return await CollectAsync(
            executor.InferAsync(BuildPrompt(systemPrompt, userPrompt), inference, ct),
            maxTokens,
            ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Gathers the model's tokens into one line and says whether it stopped
    /// because it ran out of tokens.
    /// </summary>
    internal static async Task<(string? Text, bool HitLimit)> CollectAsync(
        IAsyncEnumerable<string> tokens,
        int maxTokens,
        CancellationToken ct)
    {
        var built = new StringBuilder();
        var produced = 0;

        await foreach (var token in tokens.ConfigureAwait(false))
        {
            built.Append(token);
            produced++;
        }

        // WHY (23 Nov 2026, bug hunt 24): LLamaSharp 0.27.0 does not throw
        // when a line runs out of time - it only checks the token between
        // words and ends the stream quietly. The old code took that as a
        // finished line, so a deadline that passed mid-write sent the half
        // sentence ("...and Sam Smith is") to the PA and the captions, with
        // no "Timed out" on the console and no templates used. Throwing here
        // sends a deadline or a call-off down the same paths as before.
        ct.ThrowIfCancellationRequested();

        return (StripThinking(built.ToString()), produced >= maxTokens);
    }

    /// <summary>
    /// A pre-filled empty think block should stop this model reasoning
    /// out loud, but a model is not a contract: if a block appears
    /// anyway, the thinking is not commentary and must not be spoken.
    /// Everything up to a closing tag goes, and so does everything from a
    /// fresh opening tag on (17 Oct 2026, Bug Hunt 8, A08-3: an unclosed
    /// "&lt;think&gt;Okay the user wants..." went out as commentary).
    /// </summary>
    internal static string StripThinking(string text)
    {
        var close = text.IndexOf("</think>", StringComparison.OrdinalIgnoreCase);
        if (close >= 0)
        {
            text = text[(close + "</think>".Length)..];
        }

        var open = text.IndexOf("<think>", StringComparison.OrdinalIgnoreCase);
        if (open >= 0)
        {
            text = text[..open];
        }

        return text;
    }

    /// <summary>
    /// Wraps the brief in the chat format the model was trained on (ChatML),
    /// because a stateless executor is handed a raw string and applies no
    /// template of its own. Getting this wrong does not fail loudly - it
    /// just produces noticeably worse lines, which is the hardest kind of
    /// bug to spot in commentary.
    ///
    /// Two things stop the model reasoning out loud. Qwen3 is a hybrid
    /// model: left alone it writes a &lt;think&gt; block first, which would eat
    /// the entire token budget before a word of commentary. "/no_think" is
    /// the documented switch, and pre-filling an already-closed think block
    /// in the assistant's turn is the deterministic one. Both are here on
    /// purpose; they cost nothing and they fail independently.
    /// </summary>
    private static string BuildPrompt(string systemPrompt, string userPrompt) =>
        $"<|im_start|>system\n{systemPrompt}<|im_end|>\n" +
        $"<|im_start|>user\n{userPrompt}\n\n/no_think<|im_end|>\n" +
        "<|im_start|>assistant\n<think>\n\n</think>\n\n";

    /// <summary>
    /// The executor, loading the model on first use. Guarded, so two lines
    /// asked for at once load it once rather than twice - which on a 440 MB
    /// model would be both slow and a way to run a small PC out of memory.
    /// </summary>
    private async Task<(LLamaWeights Weights, ModelParams Parameters)?> GetWeightsAsync(CancellationToken ct)
    {
        // Only the weights THIS client chose, and only while no other load is
        // pending (10 Nov 2026, bug hunt 16). The static set can be swapped
        // by another client's load, and this used to hand back whatever was
        // held - so a client whose settings name the bundled model went on
        // writing every line with someone else's override all night. While
        // a load is pending, the slow path's SharedWeightsAsync must see this
        // client's request, so it can mark that load overtaken.
        var held = HeldWeightsFor(_weightsKey);

        if (held is not null && _parameters is not null)
        {
            return (held, _parameters);
        }

        await _gate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            held = HeldWeightsFor(_weightsKey);

            if (held is not null && _parameters is not null)
            {
                return (held, _parameters);
            }

            if (_unavailable)
            {
                return null;
            }

            var path = ResolveModelPath();

            if (path is null)
            {
                MarkUnavailable(IsAnyFileThere()
                    ? "the model file is there but too small to be real"
                    : "no model file is installed");
                return null;
            }

            // Asked before loading rather than discovered by failing: a
            // machine this small will swap rather than refuse, and swapping
            // mid-race is the worst outcome available.
            var ram = TotalRamBytes();

            if (ram > 0 && ram < LeastUsefulRam)
            {
                MarkUnavailable($"this PC has {ram / (1024 * 1024 * 1024.0):0.#} GB of memory, too little to run it beside a race");
                return null;
            }

            var parameters = new ModelParams(path)
            {
                ContextSize = ContextSize,

                // Explicitly none. The default is 20, which on the CPU
                // backend asks for an offload that cannot happen - and a
                // club PC's integrated graphics would be slower than the
                // CPU for a model this size even where it could.
                GpuLayerCount = 0,

                Threads = Threads,
                BatchThreads = Threads,
            };

            var weights = await SharedWeightsAsync(path, parameters, ct).ConfigureAwait(false);

            _parameters = parameters;
            _weightsKey = WeightsKey(path);

            return (weights, parameters);
        }
        catch (OperationCanceledException)
        {
            // Not a permanent failure - the caller gave up on this one line.
            throw;
        }
        catch (DllNotFoundException ex)
        {
            // The native library would not load. Overwhelmingly this is a
            // CPU too old for the instruction sets the backend ships, which
            // no amount of retrying will change.
            MarkUnavailable($"this PC's processor cannot run it ({ex.GetType().Name})");
            return null;
        }
        catch (TypeInitializationException ex)
        {
            MarkUnavailable($"the model engine would not start on this PC ({ex.InnerException?.Message ?? ex.Message})");
            return null;
        }
        catch (Exception ex)
        {
            MarkUnavailable($"{ex.GetType().Name}: {ex.Message}");
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The process's one set of weights for this model file, loading them if
    /// nothing has yet. See the note on the static fields above for why this
    /// is not per client.
    /// </summary>
    private async Task<LLamaWeights> SharedWeightsAsync(string path, ModelParams parameters, CancellationToken ct)
    {
        // Threads and context size are in the key as well as the path: they
        // are baked into the loaded model, so a client asking for different
        // ones cannot be handed this copy.
        var key = WeightsKey(path);

        // Ungated only while nothing is loading: a pending load has to hear
        // about this request (below), so that case takes the gate.
        if (HeldWeightsFor(key) is { } held)
        {
            return held;
        }

        Task<LLamaWeights> load;

        await LoadGate.WaitAsync(ct).ConfigureAwait(false);

        try
        {
            if (_loadedKey == key && _loadedWeights is not null)
            {
                // The model already held is now the latest request, so a
                // load of a different one still under way is OVERTAKEN
                // (10 Nov 2026, bug hunt 16). Without this, a line that timed
                // out waiting for a big override left its load running; the
                // operator cleared the path, the new client was served the
                // held weights at once and started writing, and then the
                // stale load landed, installed itself and disposed the
                // weights mid-line. Clearing the pending key makes that load
                // hand its weights to its own waiters and install nothing.
                if (OvertakesPendingLoad(_loadedKey, _loadingKey, key))
                {
                    _loading = null;
                    _loadingKey = null;
                }

                return _loadedWeights;
            }

            // One load per model, however many callers want it - see _loading.
            if (_loading is null || _loadingKey != key)
            {
                _loadingKey = key;
                _loading = LoadSharedAsync(path, parameters, key);
            }

            load = _loading;
        }
        finally
        {
            LoadGate.Release();
        }

        // This caller's own token: given up on, it stops waiting now, and
        // the load goes on for whoever asks next.
        return await load.WaitAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads one model's weights off disk and makes them the process's set -
    /// on its own, not inside any caller's wait (see _loading).
    /// </summary>
    private async Task<LLamaWeights> LoadSharedAsync(string path, ModelParams parameters, string key)
    {
        LLamaWeights weights;

        try
        {
            // Synchronous load on a worker thread rather than the async
            // overload: this must not block the UI thread, and the
            // synchronous call is the one that has been in LLamaSharp
            // unchanged across versions. No token: nobody's timeout is a
            // reason to throw away a load half done.
            weights = await Task.Run(() => LLamaWeights.LoadFromFile(parameters)).ConfigureAwait(false);
        }
        catch
        {
            await LoadGate.WaitAsync().ConfigureAwait(false);

            try
            {
                // Tried again by the next caller, not handed the same failure for ever.
                if (_loadingKey == key)
                {
                    _loading = null;
                    _loadingKey = null;
                }
            }
            finally
            {
                LoadGate.Release();
            }

            throw;
        }

        await LoadGate.WaitAsync().ConfigureAwait(false);

        try
        {
            // OVERTAKEN: a different model was asked for while this one was
            // loading (22 Oct 2026, review). Only the LATEST request becomes
            // the process's set - so two loads finishing out of order can
            // never have the one that lands second dispose the other's
            // weights under a caller still using them. These go to the
            // callers that asked for them and are not installed, and nothing
            // disposes them here: a rare model swap mid-load costs a copy of
            // the weights until the app closes, not a crash mid-line.
            if (_loadingKey != key)
            {
                StatusMessage?.Invoke($"[llm] Loaded {Path.GetFileName(path)}, but another model was chosen meanwhile - that one is the one kept.");
                return weights;
            }

            // A different model than the one held - swapped on the
            // Commentary page. Let the old one go; nothing else can be
            // holding it, since every executor is rebuilt from this.
            var previous = _loadedWeights;

            // THE NEW SET FIRST, THE PENDING LOAD CLEARED LAST - and
            // HeldWeightsFor reads them in the opposite order. The pending
            // load used to be cleared first, so a line starting at that
            // instant could see "nothing loading" with the old weights and
            // key still in place, take them, and have them disposed below
            // a moment later.
            Volatile.Write(ref _loadedWeights, weights);
            Volatile.Write(ref _loadedKey, key);

            _loadingKey = null;
            Volatile.Write(ref _loading, null);

            if (previous is not null && !ReferenceEquals(previous, weights))
            {
                try
                {
                    previous.Dispose();
                }
                catch
                {
                    // Nothing useful to do if the native side objects.
                }
            }
        }
        finally
        {
            LoadGate.Release();
        }

        StatusMessage?.Invoke($"[llm] Loaded {Path.GetFileName(path)} on {Threads} thread(s).");

        return weights;
    }

    /// <summary>True when a file is sitting in one of the model places but failed the size floor.</summary>
    private bool IsAnyFileThere()
    {
        try
        {
            return File.Exists(BundledModelPath)
                || File.Exists(DownloadedModelPath)
                || (!string.IsNullOrWhiteSpace(ModelPathOverride) && File.Exists(ModelPathOverride));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Whether a warm-up actually ran the model and so has anything to
    /// report. Once the model is marked unavailable the weights were never
    /// loaded, and MarkUnavailable has already said why.
    /// </summary>
    internal static bool WarmUpRanTheModel(bool unavailable) => !unavailable;

    private void MarkUnavailable(string why)
    {
        _unavailable = true;
        _unavailableWhy = why;
        StatusMessage?.Invoke($"[llm] The built-in model is not being used: {why}.");
    }

    /// <summary>
    /// What this machine has, in bytes, or 0 when it cannot be worked out.
    /// GC.GetGCMemoryInfo reports the memory this process may use, which on
    /// a normal Windows PC is its physical RAM - and needs no P/Invoke.
    /// </summary>
    private static long TotalRamBytes()
    {
        try
        {
            return GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>
    /// Loads the model and times one real line on this PC.
    ///
    /// Two jobs. The first is the same one Ollama's warm-up had: loading a
    /// model takes seconds, and a race's intro must not be the request that
    /// pays for it. The second is the measurement, and it is why this class
    /// can be shipped to hardware nobody has seen - rather than publishing a
    /// minimum specification and hoping, the app finds out what this
    /// particular PC can do and turns the feature off if the answer is "not
    /// enough". Runs in the background with nothing waiting on it, so it can
    /// afford to be far more patient than a live call.
    /// </summary>
    public async Task WarmUpAsync(CancellationToken ct = default)
    {
        if (_unavailable || _tooSlow)
        {
            return;
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromMinutes(3));

        try
        {
            // A real brief, not an empty prompt: an empty one would load the
            // model and measure nothing, and the measurement is half the
            // point. Short and fixed so the timing means the same thing on
            // every machine. Through the same queue as a live line, so a
            // warm-up started while a race is being written waits rather
            // than running beside it.
            //
            // The clock is started inside, once the turn has come and the
            // weights are in memory (14 Oct 2026). Started out here it timed
            // the cold load of 440 MB off disk and any line queued ahead as
            // well, so a PC that writes in two seconds but loads in twenty
            // was judged "too slow" and had the built-in model switched off
            // for the night - for a cost a live line never pays.
            var clock = new Stopwatch();

            var line = await RunGuardedAsync(
                "You are a race announcer. Answer in one short sentence.",
                "Say that the next race is about to start.",
                maxTokens: 40,
                temperature: 0.7,
                timeoutCts.Token,
                clock).ConfigureAwait(false);

            clock.Stop();

            // WHY (23 Nov 2026, bug hunt 24): when there is no model to load
            // (no file, too little memory, an engine that will not start),
            // MarkUnavailable has already said why - and the old code went on
            // to say "Warmed up in 0s but wrote nothing - the model may not be
            // the one this expects", pointing the director at swapping a model
            // file that was never run. Nothing was warmed, so nothing more is
            // said and no timing is recorded.
            if (!WarmUpRanTheModel(_unavailable))
            {
                return;
            }

            _measured = clock.Elapsed;

            if (string.IsNullOrWhiteSpace(line.Text))
            {
                StatusMessage?.Invoke($"[llm] Warmed up in {_measured.TotalSeconds:0.#}s but wrote nothing - the model may not be the one this expects.");
                return;
            }

            if (_measured > Timeout)
            {
                _tooSlow = true;

                StatusMessage?.Invoke(
                    $"[llm] This PC took {_measured.TotalSeconds:0.#}s to write one line, past the {Timeout.TotalSeconds:0.#}s a live call is given. " +
                    "The built-in model is switched off rather than making every segment wait and then say nothing. " +
                    "Give it longer on the AI Commentary tab if you would rather it tried.");

                return;
            }

            StatusMessage?.Invoke($"[llm] Ready - wrote a test line in {_measured.TotalSeconds:0.#}s.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            StatusMessage?.Invoke("[llm] Warm-up gave up after 3 minutes - this PC is very likely too slow to use the built-in model.");
        }
        catch (OperationCanceledException)
        {
            // Called off deliberately - settings changed, or the app is
            // closing. Nothing to report.
        }
        catch (Exception ex)
        {
            StatusMessage?.Invoke($"[llm] Warm-up failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>The Test button on the Commentary page. Null when it did not work.</summary>
    public async Task<string?> TestAsync(CancellationToken ct = default) =>
        await GenerateAsync(
            "You are a test. Reply with exactly: OK",
            "Reply with exactly: OK",
            maxTokens: 10,
            ct: ct).ConfigureAwait(false);

    /// <summary>
    /// Drops this client's executor. The WEIGHTS are not released here, and
    /// that is deliberate - they belong to the process, not to this object
    /// (see the note on the static fields). Disposing them here is what made
    /// a rebuilt client reload 440 MB.
    ///
    /// The semaphore is left undisposed on purpose too. It costs nothing,
    /// and a disposed one turns a harmless use-after-dispose - which a
    /// settings page that rebuilds freely can easily produce - into an
    /// exception on a race night.
    /// </summary>
    public void Dispose() => _parameters = null;
}
