using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace HeatCaller;

/// <summary>Silero's say on a stretch of sound becomes a talk / no talk that doesn't flicker.</summary>
internal static class TalkHysteresis
{
    /// <summary>Talk starts at this probability.</summary>
    public const float StartAt = 0.5f;

    /// <summary>Talk under way goes on until the probability falls below this.</summary>
    public const float EndBelow = 0.35f;

    /// <summary>Talking after this window, given whether it was talking before.</summary>
    public static bool Next(float probability, bool wasTalking) =>
        wasTalking ? probability >= EndBelow : probability >= StartAt;
}

/// <summary>
/// 16 kHz sound cut into the windows Silero v5 takes: 512 new samples with
/// the 64 before them as context, 576 in all.
/// </summary>
internal sealed class SileroWindower
{
    public const int Window = 512;
    public const int Context = 64;

    private readonly List<float> _pending = new();
    private readonly float[] _context = new float[Context];

    public void Reset()
    {
        _pending.Clear();
        Array.Clear(_context);
    }

    /// <summary>The whole windows these samples complete, each 576 long.</summary>
    public List<float[]> Add(ReadOnlySpan<float> samples16k)
    {
        foreach (var s in samples16k)
        {
            _pending.Add(s);
        }

        var windows = new List<float[]>();
        while (_pending.Count >= Window)
        {
            var w = new float[Context + Window];
            _context.CopyTo(w, 0);
            _pending.CopyTo(0, w, Context, Window);
            _pending.RemoveRange(0, Window);
            Array.Copy(w, Window, _context, 0, Context);
            windows.Add(w);
        }

        return windows;
    }
}

/// <summary>
/// The Silero VAD model, loaded once and shared: whether a 32 ms window of
/// 16 kHz sound has a voice in it.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, Asher said yes to the Silero download; co-announcer plan
/// phase 2c): loudness can't tell a voice from motor whine. The model's
/// inputs and outputs are checked against what this code sends before it is
/// used (lookback of the plan): a wrong input fails quietly toward "never
/// talking", which would leave HeatCaller talking over the announcer. One
/// thread and no spinning, so it never spreads over the timing engine's
/// cores.
/// </remarks>
internal sealed class SileroModel
{
    /// <summary>Where the model sits beside the exe.</summary>
    public static string ModelPath => Path.Combine(AppContext.BaseDirectory, "Assets", "Silero", "silero_vad.onnx");

    private static readonly object LoadGate = new();
    private static SileroModel? _shared;
    private static string? _loadProblem;

    private readonly InferenceSession _session;
    private readonly bool _rateIsScalar;

    private SileroModel(InferenceSession session, bool rateIsScalar)
    {
        _session = session;
        _rateIsScalar = rateIsScalar;
    }

    /// <summary>Why the model couldn't be used, or null.</summary>
    public static string? LoadProblem
    {
        get
        {
            lock (LoadGate)
            {
                return _loadProblem;
            }
        }
    }

    /// <summary>The shared model, or null when it isn't there or isn't the one this code was written for.</summary>
    public static SileroModel? Shared()
    {
        lock (LoadGate)
        {
            if (_shared is not null || _loadProblem is not null)
            {
                return _shared;
            }

            try
            {
                if (!File.Exists(ModelPath))
                {
                    _loadProblem = "the Silero model isn't beside HeatCaller";
                    return null;
                }

                var options = new SessionOptions
                {
                    IntraOpNumThreads = 1,
                    InterOpNumThreads = 1,
                    ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
                };
                options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
                options.AddSessionConfigEntry("session.inter_op.allow_spinning", "0");

                var session = new InferenceSession(ModelPath, options);
                if (ShapeProblem(session.InputMetadata, session.OutputMetadata) is { } problem)
                {
                    session.Dispose();
                    _loadProblem = problem;
                    return null;
                }

                _shared = new SileroModel(session, session.InputMetadata["sr"].Dimensions.Length == 0);
                return _shared;
            }
            catch (Exception ex)
            {
                _loadProblem = "the Silero model wouldn't load - " + ex.Message;
                return null;
            }
        }
    }

    /// <summary>What's wrong with the model's inputs and outputs for this code, or null when they're right.</summary>
    internal static string? ShapeProblem(IReadOnlyDictionary<string, NodeMetadata> inputs, IReadOnlyDictionary<string, NodeMetadata> outputs)
    {
        if (!inputs.TryGetValue("input", out var input) || input.ElementType != typeof(float) || input.Dimensions.Length != 2)
        {
            return "the Silero model doesn't take its sound as this HeatCaller expects";
        }

        if (!inputs.TryGetValue("state", out var state) || state.ElementType != typeof(float) || state.Dimensions.Length != 3
            || state.Dimensions[0] is not (2 or -1) || state.Dimensions[2] is not (128 or -1))
        {
            return "the Silero model's state isn't the shape this HeatCaller expects";
        }

        if (!inputs.TryGetValue("sr", out var rate) || rate.ElementType != typeof(long) || rate.Dimensions.Length > 1)
        {
            return "the Silero model doesn't take a sample rate as this HeatCaller expects";
        }

        if (!outputs.ContainsKey("output") || !outputs.ContainsKey("stateN"))
        {
            return "the Silero model doesn't answer as this HeatCaller expects";
        }

        return null;
    }

    /// <summary>The probability of a voice in this 576-sample window, and the state carried to the next.</summary>
    public float Run(float[] window, float[] state)
    {
        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("input", new DenseTensor<float>(window, new[] { 1, window.Length })),
            NamedOnnxValue.CreateFromTensor("state", new DenseTensor<float>(state, new[] { 2, 1, 128 })),
            NamedOnnxValue.CreateFromTensor("sr", _rateIsScalar
                ? new DenseTensor<long>(new long[] { MicResampler.Rate }, Array.Empty<int>())
                : new DenseTensor<long>(new long[] { MicResampler.Rate }, new[] { 1 })),
        };

        using var results = _session.Run(inputs);
        float probability = 0;
        foreach (var r in results)
        {
            if (r.Name == "output")
            {
                probability = r.AsTensor<float>().FirstOrDefault();
            }
            else if (r.Name == "stateN")
            {
                var next = r.AsTensor<float>().ToArray();
                Array.Copy(next, state, Math.Min(next.Length, state.Length));
            }
        }

        return probability;
    }
}

/// <summary>A detector that can start afresh, after the mic has been deaf.</summary>
internal interface IResettableTalkDetector : ITalkDetector
{
    void Reset();
}

/// <summary>
/// Talk detection by the Silero VAD model (co-announcer plan, phase 2c):
/// replaces the loudness detector when the model loads.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, Asher said yes to the Silero download; co-announcer plan
/// phase 2c): see SileroModel. A 20 ms frame often finishes no window, so it
/// keeps the last answer. Its state is per mic session, and cleared after
/// the mic has been deaf, because sound from before a gap says nothing
/// about the sound after it.
/// </remarks>
internal sealed class SileroTalkDetector : IResettableTalkDetector
{
    private readonly SileroModel _model;
    private readonly MicResampler _resampler = new();
    private readonly SileroWindower _windower = new();
    private readonly float[] _state = new float[2 * 128];
    private bool _talking;

    public SileroTalkDetector(SileroModel model)
    {
        _model = model;
    }

    /// <summary>The last window's probability, for tests and the console.</summary>
    public float LastProbability { get; private set; }

    /// <summary>A Silero detector, or the loudness one when the model can't be used.</summary>
    public static ITalkDetector OrEnergy() =>
        SileroModel.Shared() is { } model ? new SileroTalkDetector(model) : new EnergyTalkDetector();

    public bool IsTalking(ReadOnlySpan<float> frame, int sampleRate)
    {
        foreach (var window in _windower.Add(_resampler.To16k(frame, sampleRate)))
        {
            LastProbability = _model.Run(window, _state);
            _talking = TalkHysteresis.Next(LastProbability, _talking);
        }

        return _talking;
    }

    public void Reset()
    {
        _resampler.Reset();
        _windower.Reset();
        Array.Clear(_state);
        _talking = false;
        LastProbability = 0;
    }
}
