namespace HeatCaller;

/// <summary>
/// The stream mix's level rules (28 Nov 2026, stream setup plan S9.2 and
/// S9.6, section 10 P4).
///
/// WHY: the stream used to carry whatever the laptop played, at whatever
/// level - a loud call clipped on YouTube, and a quiet night came out
/// small next to every other stream. YouTube plays streams at about −14
/// LUFS, so the stream mix is brought there slowly (a ride on the fader,
/// never a pump), held where it is through the quiet between races, and
/// passed through a limiter so nothing goes over −1 dB.
///
/// The numbers and the rules are here, pure, away from any audio thread,
/// so the tests can hold them to it. Nothing in this file touches what the
/// room hears.
/// </summary>
internal static class StreamSound
{
    /// <summary>YouTube's loudness, in LUFS.</summary>
    internal const double TargetLufs = -14;

    /// <summary>The limiter's ceiling, in dB below full scale: room for the stream's own encoder.</summary>
    internal const double CeilingDb = -1;

    /// <summary>The most the levelling lifts a quiet mix.</summary>
    internal const double MaxGainDb = 12;

    /// <summary>The most the levelling takes off a loud one.</summary>
    internal const double MinGainDb = -12;

    /// <summary>A 100 ms block quieter than this is a pause, not sound to level by (BS.1770's absolute gate is −70; this is higher so a hall's hiss is a pause too).</summary>
    internal const double GateLufs = -45;

    /// <summary>How fast the levelling lifts, in dB a second - slow, so a pause in a line is not filled by the room's hiss.</summary>
    internal const double UpDbPerSecond = 1.5;

    /// <summary>How fast it comes down, in dB a second - quicker, so a loud stretch is caught (and the limiter catches the first moment of it).</summary>
    internal const double DownDbPerSecond = 6;

    /// <summary>How long the loudness is judged over: BS.1770's short-term window.</summary>
    internal const double WindowSeconds = 3.0;

    /// <summary>One block of the meter, in seconds.</summary>
    internal const double BlockSeconds = 0.1;

    /// <summary>Quieter than this, in dB below full scale, is no sound at all for the Sound light.</summary>
    internal const double SoundFloorDb = -50;

    /// <summary>How long with no sound before the Sound light says so: "no sound for 30 s".</summary>
    internal static readonly TimeSpan SilentAfter = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The gain for the next block, in dB. With nothing above the gate in
    /// the window the gain is held: silence is never turned up. Otherwise it
    /// moves towards the gain that would put <paramref name="inputLufs"/> -
    /// the mix's loudness before any gain - at <see cref="TargetLufs"/>, by
    /// no more than the up or down rate allows, and never past the limits.
    /// </summary>
    internal static double NextGainDb(double gainDb, double? inputLufs, double seconds)
    {
        if (double.IsNaN(gainDb) || double.IsInfinity(gainDb))
        {
            gainDb = 0;
        }

        gainDb = Math.Clamp(gainDb, MinGainDb, MaxGainDb);

        if (inputLufs is not { } heard || double.IsNaN(heard) || double.IsInfinity(heard) || seconds <= 0)
        {
            return gainDb;
        }

        var wanted = Math.Clamp(TargetLufs - heard, MinGainDb, MaxGainDb);
        var step = wanted - gainDb;
        var most = (step > 0 ? UpDbPerSecond : DownDbPerSecond) * seconds;

        return gainDb + Math.Clamp(step, -most, most);
    }

    /// <summary>
    /// Loudness in LUFS of a K-weighted mean square, as heard in stereo with
    /// the same sound in both channels - which is what the stream mix sends
    /// (BS.1770 adds the channels' powers, so twice the one channel's).
    /// Null for silence.
    /// </summary>
    internal static double? Lufs(double meanSquare) =>
        meanSquare <= 1e-12 || double.IsNaN(meanSquare) ? null : -0.691 + (10 * Math.Log10(2 * meanSquare));

    /// <summary>A level in dB below full scale for a peak (0..1); −120 for nothing.</summary>
    internal static double PeakDb(double peak) => peak <= 1e-6 ? -120 : 20 * Math.Log10(peak);

    /// <summary>A gain in dB as a multiplier.</summary>
    internal static double Gain(double db) => Math.Pow(10, db / 20);

    /// <summary>
    /// Whether the Sound light should say "no sound for 30 s": nothing above
    /// <see cref="SoundFloorDb"/> since <paramref name="lastSoundUtc"/> (or,
    /// with no sound yet, since the mix started) for <see cref="SilentAfter"/>.
    /// Whether it matters - only while racing - is the Stream page's to say.
    /// </summary>
    internal static bool IsSilent(DateTime? lastSoundUtc, DateTime startedUtc, DateTime nowUtc) =>
        nowUtc - (lastSoundUtc ?? startedUtc) >= SilentAfter;

    /// <summary>
    /// How long the stream mix and listening along hold the bus's copy (the
    /// announcer, imaging and effects) before laying the music and the
    /// crowd under it, in seconds: 0.35 with the app's own buffers.
    ///
    /// WHY (1 Dec 2026, bug hunt 31 S1): the music and the crowd are held
    /// about <paramref name="bedLeadSeconds"/> behind their own outputs
    /// (ListenStream.Run.Bed) and the bus copy went into the mix the moment
    /// it was read, so on YouTube and on the phones the music and crowd ran
    /// about 0.35 s behind the voice. The dip under the announcer (taken
    /// from the music after it has dipped) came that much late: the first
    /// words of a ready-made call went out over music at full level, and
    /// the music came back up late at the end.
    ///
    /// How far behind, worked through: a bed plays its oldest sample once
    /// it holds its lead, counting the read that has just come in, so the
    /// sample it plays came in between its lead less one of the output's
    /// reads and its lead ago - 0.4 to 0.5 s, 0.45 on average. And the
    /// music's output reads further ahead of its speaker than the bus's
    /// does (each reads its latency less the one buffer playing:
    /// AudioLevels.Feeder, VoiceLineTiming.DeviceAheadMs) - 300 ms against
    /// 200 ms - which takes 0.1 s back. Holding the voice 0.35 s puts the two
    /// back together as the room hears them, to within half a read (0.05 s)
    /// either way while the bed holds its lead (it can creep towards
    /// BedMostSeconds if the music's sound card runs a touch fast, until a
    /// trim brings it back). The room's own sound is not touched; on the
    /// stream and the phones the voice is 0.35 s later than it was.
    /// </summary>
    internal static double VoiceHoldSeconds(double bedLeadSeconds, int bedLatencyMs, int bedBuffers, int busLatencyMs, int busBuffers)
    {
        static int ReadMs(int latencyMs, int buffers) => Math.Max(0, latencyMs) / Math.Max(1, buffers);

        static int AheadMs(int latencyMs, int buffers) =>
            Math.Max(0, latencyMs - ReadMs(latencyMs, buffers));

        var bedLagSeconds = bedLeadSeconds - (ReadMs(bedLatencyMs, bedBuffers) / 2000.0);
        var hold = bedLagSeconds - ((AheadMs(bedLatencyMs, bedBuffers) - AheadMs(busLatencyMs, busBuffers)) / 1000.0);
        return double.IsNaN(hold) ? 0 : Math.Max(0, hold);
    }

    /// <summary><see cref="VoiceHoldSeconds"/> with the app's own buffers.</summary>
    internal static readonly double VoiceHold = VoiceHoldSeconds(
        ListenStream.BedLeadSeconds, MusicPlayer.BedLatencyMs, MusicPlayer.BedBuffers, AudioBus.OutputLatencyMs, AudioBus.OutputBuffers);

    /// <summary>
    /// A fixed delay, mono, in place - see <see cref="VoiceHold"/>. Each
    /// sample out is the one that went in <see cref="Samples"/> before it;
    /// silence first. One thread's (a mixer's).
    /// </summary>
    internal sealed class Hold
    {
        private readonly float[] _ring;
        private int _at;

        public Hold(double seconds, int sampleRate)
        {
            var samples = double.IsNaN(seconds) || seconds <= 0 ? 0 : (int)Math.Round(seconds * sampleRate);
            _ring = new float[samples];
        }

        /// <summary>How far it holds, in samples.</summary>
        public int Samples => _ring.Length;

        public void Process(float[] mono)
        {
            if (_ring.Length == 0)
            {
                return;
            }

            for (var i = 0; i < mono.Length; i++)
            {
                (mono[i], _ring[_at]) = (_ring[_at], mono[i]);
                _at = _at + 1 == _ring.Length ? 0 : _at + 1;
            }
        }
    }

    /// <summary>
    /// The loudness meter: BS.1770's K-weighting, in 100 ms blocks, over the
    /// last three seconds, counting only blocks above <see cref="GateLufs"/>
    /// so the quiet between calls does not drag it down. Mono in; read as
    /// the stereo stream it becomes (see <see cref="Lufs"/>). One thread's.
    /// </summary>
    internal sealed class KMeter
    {
        private readonly Loudness.Biquad _shelf;
        private readonly Loudness.Biquad _highPass;
        private readonly int _blockSamples;
        private readonly double[] _blocks;
        private int _next;
        private int _filled;
        private double _sum;
        private int _inBlock;
        private double _peak;

        internal KMeter(int sampleRate)
        {
            sampleRate = Math.Max(1, sampleRate);
            _shelf = Loudness.Biquad.HighShelf(sampleRate);
            _highPass = Loudness.Biquad.HighPass(sampleRate);
            _blockSamples = Math.Max(1, (int)(sampleRate * BlockSeconds));
            _blocks = new double[(int)Math.Round(WindowSeconds / BlockSeconds)];
        }

        /// <summary>Blocks finished so far, for the caller to act on each one.</summary>
        internal long Blocks { get; private set; }

        /// <summary>The loudest sample in the last finished block.</summary>
        internal double LastBlockPeak { get; private set; }

        /// <summary>The gated loudness over the window, or null when nothing in it was above the gate.</summary>
        internal double? Lufs
        {
            get
            {
                double sum = 0;
                var counted = 0;

                for (var i = 0; i < _filled; i++)
                {
                    if (StreamSound.Lufs(_blocks[i]) is { } block && block > GateLufs)
                    {
                        sum += _blocks[i];
                        counted++;
                    }
                }

                return counted == 0 ? null : StreamSound.Lufs(sum / counted);
            }
        }

        /// <summary>
        /// Adds one sample; true when it finished a block, so the levelling
        /// can move once a block.
        /// </summary>
        internal bool Add(float sample)
        {
            var weighted = _highPass.Next(_shelf.Next(sample));
            _sum += weighted * weighted;
            _peak = Math.Max(_peak, Math.Abs(sample));

            if (++_inBlock < _blockSamples)
            {
                return false;
            }

            _blocks[_next] = _sum / _inBlock;
            _next = (_next + 1) % _blocks.Length;
            _filled = Math.Min(_filled + 1, _blocks.Length);
            LastBlockPeak = _peak;
            _sum = 0;
            _inBlock = 0;
            _peak = 0;
            Blocks++;
            return true;
        }
    }

    /// <summary>
    /// A peak limiter: anything that would go over <see cref="CeilingDb"/> is
    /// turned down at once, and the turn-down lets go over about a tenth of
    /// a second. Nothing it gives out is ever over the ceiling. One thread's.
    /// </summary>
    internal sealed class Limiter
    {
        private readonly float _ceiling = (float)Gain(CeilingDb);
        private readonly float _release;
        private float _envelope = 1f;

        internal Limiter(int sampleRate) =>
            _release = 1f - (float)Math.Exp(-1.0 / (0.1 * Math.Max(1, sampleRate)));

        internal float Next(float sample)
        {
            _envelope += (1f - _envelope) * _release;

            var size = Math.Abs(sample);

            if (size * _envelope > _ceiling)
            {
                _envelope = _ceiling / size;
            }

            var limited = sample * _envelope;
            return Math.Clamp(limited, -_ceiling, _ceiling);
        }
    }

    /// <summary>
    /// The whole chain for the stream mix, one sample at a time: measured,
    /// levelled towards <see cref="TargetLufs"/> a block at a time (the gain
    /// glides across each block rather than stepping), then limited. Keeps
    /// the readings for the Sound light. One thread's - the stream mixer's.
    /// </summary>
    internal sealed class Leveller
    {
        private readonly KMeter _in;
        private readonly KMeter _out;
        private readonly Limiter _limiter;
        private readonly int _blockSamples;
        private double _gainDb;
        private double _from = 1;
        private double _to = 1;
        private int _at;

        internal Leveller(int sampleRate)
        {
            _in = new KMeter(sampleRate);
            _out = new KMeter(sampleRate);
            _limiter = new Limiter(sampleRate);
            _blockSamples = Math.Max(1, (int)(Math.Max(1, sampleRate) * BlockSeconds));
        }

        /// <summary>The levelling's gain now, in dB.</summary>
        internal double GainDb => _gainDb;

        /// <summary>The stream's loudness as sent, over the last three seconds; null for silence.</summary>
        internal double? OutputLufs => _out.Lufs;

        /// <summary>The loudest sample sent in the last block, in dB below full scale.</summary>
        internal double OutputPeakDb => PeakDb(_out.LastBlockPeak);

        /// <summary>Levels and limits these samples where they are.</summary>
        internal void Process(float[] mono, int count)
        {
            count = Math.Min(count, mono.Length);

            for (var i = 0; i < count; i++)
            {
                var x = mono[i];

                if (_in.Add(x))
                {
                    _gainDb = NextGainDb(_gainDb, _in.Lufs, BlockSeconds);
                    _from = _to;
                    _to = Gain(_gainDb);
                    _at = 0;
                }

                var glide = _from + ((_to - _from) * Math.Min(1.0, (double)_at++ / _blockSamples));
                var y = _limiter.Next((float)(x * glide));
                mono[i] = y;
                _out.Add(y);
            }
        }
    }
}
