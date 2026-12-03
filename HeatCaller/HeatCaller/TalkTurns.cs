namespace HeatCaller;

/// <summary>What one frame from the mic changed about the human's turn.</summary>
internal enum TalkChange
{
    /// <summary>Nothing new.</summary>
    None,

    /// <summary>The human started talking: HeatCaller waits.</summary>
    StartedTalking,

    /// <summary>A breath between phrases: still the human's turn, but a nudge may go in the ear now.</summary>
    BreathPause,

    /// <summary>The human has been quiet long enough: HeatCaller may talk again.</summary>
    QuietAgain,

    /// <summary>
    /// The mic has heard one turn for longer than anyone holds the floor
    /// without a pause, so it is an engine, crowd noise or a stuck mic.
    /// HeatCaller stops waiting on it until the mic is quiet again.
    /// </summary>
    LetGo,
}

/// <summary>Says whether one frame of mic sound has a voice in it.</summary>
internal interface ITalkDetector
{
    /// <summary>True when the frame has someone talking in it.</summary>
    bool IsTalking(ReadOnlySpan<float> frame, int sampleRate);
}

/// <summary>Frames of sound from the announcer's mic, so tests need no sound device.</summary>
internal interface IMicSource : IDisposable
{
    /// <summary>Samples a second.</summary>
    int SampleRate { get; }

    /// <summary>A frame of mono samples, -1 to 1.</summary>
    event Action<float[]>? FrameReady;

    /// <summary>The mic went away (unplugged, or taken by another program).</summary>
    event Action? Lost;

    void Start();

    void Stop();
}

/// <summary>
/// Turns "is there a voice in this frame" into the human's turns at the mic
/// (plans/co-announcer-plan.md, phase 2 step 1).
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): HeatCaller must never talk over the human, and
/// must never be stuck waiting on a mic that hears an engine all night. A
/// breath (0.7 s) keeps the turn with the human; 1.5 s of quiet hands it
/// back. A turn with no 1.5 s pause in it for 90 s is taken as noise, and
/// HeatCaller lets go of it (fails open) until the mic goes quiet. The limit
/// counts from the start of the turn, not from the last breath: cars going
/// past make gaps in the noise much like breaths, and a limit that started
/// again at every gap would never let go of them. An announcer can call a
/// race for 90 s without a pause; the voice queue's own limit
/// (HumanTurns.LongestWait) is what stops HeatCaller going quiet behind
/// that. Both numbers are guesses until they are measured on a real track.
/// </remarks>
internal sealed class TalkTurns
{
    /// <summary>A gap this long is a breath, not the end of the turn.</summary>
    public static readonly TimeSpan BreathPause = TimeSpan.FromSeconds(0.7);

    /// <summary>A gap this long hands the turn back.</summary>
    public static readonly TimeSpan QuietAgainAfter = TimeSpan.FromSeconds(1.5);

    /// <summary>A turn this long with no 1.5 s pause is noise, not a person.</summary>
    public static readonly TimeSpan TalkLimit = TimeSpan.FromSeconds(90);

    /// <summary>A voice has to last this long to count, so a cough or a click doesn't hold the queue.</summary>
    public static readonly TimeSpan Onset = TimeSpan.FromMilliseconds(150);

    private long? _voiceSinceMs;
    private long _lastVoiceMs;
    private long _turnStartMs;
    private bool _breathSaid;

    /// <summary>The human has the turn.</summary>
    public bool Talking { get; private set; }

    /// <summary>The mic was let go of as noise; it counts again once it is quiet.</summary>
    public bool LetGoOf { get; private set; }

    /// <summary>Feeds one frame's answer, at a time in ms, and says what changed.</summary>
    public TalkChange Feed(bool voice, long atMs)
    {
        if (voice)
        {
            _voiceSinceMs ??= atMs;
            _lastVoiceMs = atMs;
            _breathSaid = false;

            if (LetGoOf)
            {
                return TalkChange.None;
            }

            if (!Talking && atMs - _voiceSinceMs.Value >= Onset.TotalMilliseconds)
            {
                Talking = true;
                _turnStartMs = _voiceSinceMs.Value;
                return TalkChange.StartedTalking;
            }

            if (Talking && atMs - _turnStartMs >= TalkLimit.TotalMilliseconds)
            {
                Talking = false;
                LetGoOf = true;
                return TalkChange.LetGo;
            }

            return TalkChange.None;
        }

        long gap = atMs - _lastVoiceMs;
        if (gap >= QuietAgainAfter.TotalMilliseconds)
        {
            _voiceSinceMs = null;
            if (LetGoOf)
            {
                LetGoOf = false;
                return TalkChange.None;
            }

            if (Talking)
            {
                Talking = false;
                return TalkChange.QuietAgain;
            }

            return TalkChange.None;
        }

        if (!Talking)
        {
            // A blip shorter than the onset, then quiet: start counting again.
            if (gap > Onset.TotalMilliseconds)
            {
                _voiceSinceMs = null;
            }

            return TalkChange.None;
        }

        if (!_breathSaid && gap >= BreathPause.TotalMilliseconds)
        {
            _breathSaid = true;
            return TalkChange.BreathPause;
        }

        return TalkChange.None;
    }

    /// <summary>Forgets the turn: the mic was switched off, changed or unplugged.</summary>
    public void Reset()
    {
        _voiceSinceMs = null;
        _lastVoiceMs = 0;
        _turnStartMs = 0;
        _breathSaid = false;
        Talking = false;
        LetGoOf = false;
    }
}
