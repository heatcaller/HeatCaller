namespace HeatCaller;

/// <summary>Where the announcer's mic comes in, which says what it can hear.</summary>
public enum MicMode
{
    /// <summary>No mic: HeatCaller doesn't listen. The default.</summary>
    Off,

    /// <summary>A headset or desk mic into the laptop: hears the announcer, and the speakers only faintly.</summary>
    Headset,

    /// <summary>An aux send from the mixer with only the announcer's channel in it.</summary>
    MixerAux,

    /// <summary>The mixer's main mix: the announcer and everything on the speakers, HeatCaller included.</summary>
    MainMix,
}

/// <summary>
/// The words for the mic on the Announcer window (co-announcer plan, phase 2
/// step 2): the mode picker and the listening mark.
/// </summary>
internal static class MicWords
{
    public const string NoMic = "No mic";

    /// <summary>The mode as the picker shows it.</summary>
    public static string Mode(MicMode mode) => mode switch
    {
        MicMode.Headset => "Headset or desk mic",
        MicMode.MixerAux => "Mixer aux send (announcer only)",
        MicMode.MainMix => "Mixer main mix",
        _ => "Off",
    };

    /// <summary>The modes in the order the picker lists them.</summary>
    public static IReadOnlyList<MicMode> Modes { get; } = new[] { MicMode.Off, MicMode.Headset, MicMode.MixerAux, MicMode.MainMix };

    /// <summary>
    /// The listening mark: what HeatCaller hears from the mic now, in a few
    /// words, so whoever is on the mic can see it is (or isn't) listening.
    /// </summary>
    public static string Mark(MicMode mode, bool micPicked, bool unplugged, bool talking, bool letGo, bool waitingOnYou) =>
        Status(mode, micPicked, unplugged, talking, letGo, waitingOnYou).Line;

    /// <summary>
    /// The listening mark and the mic chip's dot together, worked out in one
    /// place so the chip on the Announcer screen can never disagree with the
    /// line in Co-announcer Settings (plans/announcer-layout-plan.md, section 4).
    /// </summary>
    public static ChipStatus Status(MicMode mode, bool micPicked, bool unplugged, bool talking, bool letGo, bool waitingOnYou) =>
        mode == MicMode.Off ? new("Not listening.", ChipLevel.Off)
        : !micPicked ? new("Pick a mic to listen to.", ChipLevel.Check)
        : unplugged ? new("The mic isn't plugged in. HeatCaller isn't listening.", ChipLevel.Check)
        : letGo ? new("The mic sounds like noise. HeatCaller isn't waiting on it.", ChipLevel.Check)
        : talking && waitingOnYou ? new("Hearing you. HeatCaller is waiting.", ChipLevel.Fine)
        : talking ? new("Hearing you.", ChipLevel.Fine)
        : new("Listening.", ChipLevel.Fine);
}

/// <summary>
/// The announcer's mic, heard: frames from the mic go through the talk
/// detector into <see cref="TalkTurns"/>, and every change is raised.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"; co-announcer plan phase 2 step 2): turn-taking
/// and the ear need to know when the human is talking, and the Announcer
/// window needs to show that HeatCaller can hear them. The mic is the one
/// picked, by Windows id. When it goes - unplugged, or taken by another
/// program - HeatCaller stops listening and says so, and a turn it was in
/// the middle of ends, so the voice queue is never left waiting on a mic
/// that is gone. It never picks up another mic by itself.
/// </remarks>
internal sealed class BoothMic : IDisposable
{
    private readonly Func<string, IMicSource> _open;
    private readonly Func<ITalkDetector> _newDetector;
    private readonly Func<long> _clock;
    private readonly object _gate = new();
    private bool _wasDeaf;
    private readonly TalkTurns _turns = new();
    private IMicSource? _source;
    private ITalkDetector? _detector;
    private long _lastLevelRaisedMs = long.MinValue;

    /// <param name="open">Opens the mic with this id; throws when it isn't there.</param>
    /// <param name="newDetector">A fresh talk detector for each mic.</param>
    /// <param name="clock">Milliseconds, for the turns. TimingClock.NowMs when null.</param>
    public BoothMic(Func<string, IMicSource> open, Func<ITalkDetector> newDetector, Func<long>? clock = null)
    {
        _open = open;
        _newDetector = newDetector;
        _clock = clock ?? (() => TimingClock.NowMs);
    }

    /// <summary>
    /// The app's mic: Windows' own, heard by the Silero model, or by
    /// loudness in the voice band when the model can't be used (phase 2c).
    /// </summary>
    public static BoothMic ForThisPc() => new(id => new MicListener(id), SileroTalkDetector.OrEnergy);

    /// <summary>Talk is told by the Silero model this session, not by loudness.</summary>
    public bool HearsWithSilero => _detector is SileroTalkDetector;

    /// <summary>The detector failed and loudness took over for this session; raised once, with why, on the mic's thread.</summary>
    public event Action<string>? DetectorFellBack;

    public MicMode Mode { get; private set; }

    public string DeviceId { get; private set; } = string.Empty;

    /// <summary>The mic picked isn't there, or went away.</summary>
    public bool Unplugged { get; private set; }

    /// <summary>The human has the turn.</summary>
    public bool Talking
    {
        get
        {
            lock (_gate)
            {
                return _turns.Talking;
            }
        }
    }

    /// <summary>The mic was let go of as noise.</summary>
    public bool LetGoOf
    {
        get
        {
            lock (_gate)
            {
                return _turns.LetGoOf;
            }
        }
    }

    /// <summary>Listening to a mic now.</summary>
    public bool Listening => _source is not null;

    /// <summary>The mic's level, in dB, for the level mark.</summary>
    public double LevelDb { get; private set; } = -120;

    /// <summary>
    /// While true, frames are not heard and the turn stays as it was: set
    /// while HeatCaller is on the speakers and the mic can hear them (step 3).
    /// </summary>
    public bool Deaf { get; set; }

    /// <summary>The turn changed. Raised on the mic's own thread.</summary>
    public event Action<TalkChange>? TurnChanged;

    /// <summary>Listening started or stopped, or the mic went away. Raised on any thread.</summary>
    public event Action? StateChanged;

    /// <summary>The level moved; raised at most ten times a second, on the mic's thread.</summary>
    public event Action<double>? LevelChanged;

    /// <summary>
    /// A frame the mic heard (not while deaf), with its sample rate and
    /// whether the detector heard talk in it. On the mic's thread.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, lookback of the phase 2c plan): the words heard on
    /// this PC are only worked out from talk, so a transcriber is never
    /// handed an engine to make words out of. The frame used to be raised
    /// before the detector ran, with nothing to say whether it was talk.
    /// </remarks>
    public event Action<float[], int, bool>? FrameHeard;

    /// <summary>
    /// Every frame, deaf or not, for talkback: a question asked while
    /// HeatCaller is on the speakers is still a question.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, review of phase 3): talkback took FrameHeard, which
    /// stops while HeatCaller speaks, so a question asked over a HeatCaller
    /// line lost its middle and came out as nonsense or nothing.
    /// </remarks>
    public event Action<float[], int>? FrameForTalkback;

    /// <summary>
    /// Listens to this mic in this mode, or stops listening for Off or no
    /// mic. Picking the same again changes nothing.
    /// </summary>
    public void Use(MicMode mode, string? deviceId)
    {
        deviceId = deviceId?.Trim() ?? string.Empty;
        if (mode == Mode && deviceId == DeviceId && (Listening || mode == MicMode.Off || deviceId.Length == 0 || Unplugged))
        {
            return;
        }

        StopListening(endTheTurn: true);
        Mode = mode;
        DeviceId = deviceId;
        Unplugged = false;

        if (mode != MicMode.Off && deviceId.Length > 0)
        {
            try
            {
                var source = _open(deviceId);
                _detector = _newDetector();
                source.FrameReady += frame => Heard(source, frame);
                source.Lost += () => WentAway(source);
                _source = source;
                source.Start();
            }
            catch
            {
                StopListening(endTheTurn: false);
                Unplugged = true;
            }
        }

        StateChanged?.Invoke();
    }

    /// <summary>Tries the picked mic again, after it was unplugged and put back.</summary>
    public void TryAgain()
    {
        if (!Unplugged)
        {
            return;
        }

        var (mode, id) = (Mode, DeviceId);
        Mode = MicMode.Off;
        DeviceId = string.Empty;
        Use(mode, id);
    }

    private void Heard(IMicSource source, float[] frame)
    {
        if (!ReferenceEquals(source, _source) || _detector is not { } detector)
        {
            return;
        }

        double sum = 0;
        foreach (var s in frame)
        {
            sum += s * (double)s;
        }

        LevelDb = frame.Length == 0 ? -120 : 20 * Math.Log10(Math.Sqrt(sum / frame.Length) + 1e-9);
        var now = _clock();
        if (now - _lastLevelRaisedMs >= 100)
        {
            _lastLevelRaisedMs = now;
            LevelChanged?.Invoke(LevelDb);
        }

        FrameForTalkback?.Invoke(frame, source.SampleRate);

        if (Deaf)
        {
            _wasDeaf = true;
            return;
        }

        // WHY (3 Dec 2026, phase 2c): sound from before HeatCaller spoke says
        // nothing about the sound after it, so the model starts afresh.
        if (_wasDeaf)
        {
            _wasDeaf = false;
            (detector as IResettableTalkDetector)?.Reset();
        }

        // WHY (3 Dec 2026, lookback of the phase 2c plan): the detector runs
        // outside the lock the window's Talking getter takes, and an error
        // in it never reaches the mic's capture, which it would stop as if
        // the mic were unplugged. A failing model hands over to loudness
        // for the rest of the session.
        bool talking;
        try
        {
            talking = detector.IsTalking(frame, source.SampleRate);
        }
        catch (Exception ex)
        {
            var energy = new EnergyTalkDetector();
            _detector = energy;
            DetectorFellBack?.Invoke(ex.Message);
            talking = energy.IsTalking(frame, source.SampleRate);
        }

        // Phase 2b: the words in it, when hearing words is on. Never while
        // deaf, so HeatCaller's own voice is not taken for the human's words.
        FrameHeard?.Invoke(frame, source.SampleRate, talking);

        TalkChange change;
        lock (_gate)
        {
            change = _turns.Feed(talking, now);
        }

        if (change != TalkChange.None)
        {
            TurnChanged?.Invoke(change);
        }
    }

    private void WentAway(IMicSource source)
    {
        if (!ReferenceEquals(source, _source))
        {
            return;
        }

        StopListening(endTheTurn: true);
        Unplugged = true;
        StateChanged?.Invoke();
    }

    /// <summary>Stops listening. A turn under way ends, so nothing is left waiting on it.</summary>
    private void StopListening(bool endTheTurn)
    {
        var source = Interlocked.Exchange(ref _source, null);
        _detector = null;
        try
        {
            source?.Dispose();
        }
        catch
        {
            // A mic already gone can fail to stop; it's stopped either way.
        }

        bool wasTalking;
        lock (_gate)
        {
            wasTalking = _turns.Talking;
            _turns.Reset();
        }

        LevelDb = -120;
        if (endTheTurn && wasTalking)
        {
            TurnChanged?.Invoke(TalkChange.QuietAgain);
        }
    }

    public void Dispose()
    {
        StopListening(endTheTurn: true);
        Mode = MicMode.Off;
        DeviceId = string.Empty;
    }
}
