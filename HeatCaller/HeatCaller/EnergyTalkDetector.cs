namespace HeatCaller;

/// <summary>
/// Hears talking as loudness in the voice band (about 250 to 3,500 Hz) above
/// a noise floor that follows the room.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase ... without seeking
/// approval"; co-announcer plan phase 2 step 1): the planned Silero model has
/// to be downloaded, and that needs Asher's yes. Until then this detector
/// needs nothing new on the PC. The floor drops quickly and rises slowly, so a
/// steady engine or crowd becomes "the room" over several seconds while a
/// voice, which comes and goes, stays above it. It is cruder than a model; the
/// talk limit in <see cref="TalkTurns"/> is the backstop when it is fooled.
/// </remarks>
internal sealed class EnergyTalkDetector : ITalkDetector
{
    /// <summary>How far over the room's floor a frame has to be to count as talk.</summary>
    public double MarginDb { get; init; } = 9;

    /// <summary>Quieter than this is never talk, however quiet the room.</summary>
    public double QuietestTalkDb { get; init; } = -50;

    /// <summary>The quietest the room's floor goes.</summary>
    private const double LowestFloorDb = -90;

    private double? _floorDb;
    private float _hpLastIn;
    private float _hpLastOut;
    private float _lpLast;

    /// <summary>The room's level now, for the level mark.</summary>
    public double FloorDb => _floorDb ?? -120;

    /// <summary>The last frame's level in the voice band.</summary>
    public double LastDb { get; private set; } = -120;

    public bool IsTalking(ReadOnlySpan<float> frame, int sampleRate)
    {
        if (frame.IsEmpty || sampleRate <= 0)
        {
            return false;
        }

        double dt = 1.0 / sampleRate;
        double hpRc = 1.0 / (2 * Math.PI * 250);
        double lpRc = 1.0 / (2 * Math.PI * 3500);
        float hpA = (float)(hpRc / (hpRc + dt));
        float lpA = (float)(dt / (lpRc + dt));

        double sum = 0;
        foreach (float x in frame)
        {
            float hp = hpA * (_hpLastOut + x - _hpLastIn);
            _hpLastIn = x;
            _hpLastOut = hp;
            _lpLast += lpA * (hp - _lpLast);
            sum += _lpLast * (double)_lpLast;
        }

        double rms = Math.Sqrt(sum / frame.Length);
        double db = 20 * Math.Log10(rms + 1e-9);
        LastDb = db;

        // The first frame is taken as the room. If the mic came on mid-sentence,
        // the first quiet frame pulls the floor down within a tenth of a second.
        double floor = _floorDb ?? db;
        bool talking = db >= QuietestTalkDb && db >= floor + MarginDb;

        // The floor follows the room: quickly down, slowly up, and slower
        // still while someone talks, so a long sentence doesn't become the room.
        double frameSeconds = frame.Length * dt;
        if (db < floor)
        {
            floor += (db - floor) * Math.Min(1, frameSeconds / 0.1);
        }
        else
        {
            double riseSeconds = talking ? 40 : 8;
            floor += (db - floor) * Math.Min(1, frameSeconds / riseSeconds);
        }

        // No quieter than a real room: digital silence would put the floor
        // so low that a steady engine switched on afterwards took minutes to
        // become the room.
        _floorDb = Math.Max(floor, LowestFloorDb);
        return talking;
    }
}
