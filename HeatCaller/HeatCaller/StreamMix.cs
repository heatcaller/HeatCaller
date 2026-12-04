using System.Collections.Concurrent;
using System.Net;

namespace HeatCaller;

/// <summary>
/// What the Stream page's Sound light reads (28 Nov 2026, stream setup plan S9.6).
/// </summary>
/// <param name="On">Whether the stream mix is running at all.</param>
/// <param name="LoudnessLufs">The stream's loudness as sent, over the last three seconds; null for silence.</param>
/// <param name="PeakDb">The loudest moment of the last tenth of a second, in dB below full scale (−120 for nothing).</param>
/// <param name="GainDb">How far the levelling has the mix turned up (or down) to reach −14 LUFS.</param>
/// <param name="Silent">No sound for 30 s - see StreamSound.IsSilent. The page shows it red only while racing.</param>
/// <param name="SilentSeconds">How long there has been no sound, in seconds; 0 while there is.</param>
/// <param name="Listeners">How many OBS media sources (or anything else) are playing <see cref="StreamMix.Path"/> now.</param>
internal sealed record StreamSoundReading(bool On, double? LoudnessLufs, double PeakDb, double GainDb, bool Silent, double SilentSeconds, int Listeners)
{
    /// <summary>The stream mix is off.</summary>
    public static readonly StreamSoundReading Off = new(false, null, -120, 0, false, 0, 0);
}

/// <summary>
/// THE STREAM MIX (28 Nov 2026, stream setup plan S9.2 and S9.3, section 10
/// P4 and P5): the sound for the club's YouTube stream, made by HeatCaller
/// rather than by OBS hearing the whole laptop.
///
/// WHY. OBS on the timing laptop took Desktop Audio and Mic/Aux, so the
/// stream carried every Windows ding plus the laptop's mic hearing the PA
/// again a moment late, at no set level, and every song the club plays -
/// which is how a channel loses its live streaming to Content ID. On a
/// second PC nothing carried HeatCaller's sound to OBS at all.
///
/// WHAT IT IS. A COPY, taken the way listening along takes one
/// (ListenStream): the bus's on-air mix (announcer, imaging, tones and
/// effects, less anything played off air - an announcer line counts as on
/// air here when it is cleared for the public, whether or not anyone is
/// listening along: 29 Nov 2026, bug hunt 25 #2, see
/// AudioBus.LeftOffTheStream), with the crowd and only the
/// music that is Safe to stream (StreamMusic) laid under it, levelled to
/// about −14 LUFS and limited (StreamSound.Leveller). The room's outputs are
/// not touched: the bus and the two beds hand over a copy of each read on
/// their own device threads - a copy and a queue add, nothing else - and
/// everything else happens on this class's threads, below normal priority.
/// Off, it is a null check per read.
///
/// HOW IT LEAVES. As live audio from the laptop's web server at
/// <see cref="Path"/> - a WAV that never ends, 44.1 kHz 16-bit stereo -
/// which an OBS media source plays, on a second PC or on this one. OBS's
/// Application Audio Capture of HeatCaller would hear the room's outputs,
/// unsafe songs and all, so it is not the way.
///
/// Inert unless race video is on and the stream mix is too
/// (AppSettings.VideoEnabled and StreamMixEnabled) - see the wanted test.
/// </summary>
internal sealed class StreamMix : IDisposable
{
    /// <summary>The web server's address for the stream mix.</summary>
    public const string Path = "/stream-audio";

    /// <summary>The bus's rate, so its reads need no resampling.</summary>
    public const int SampleRate = AudioBus.MixSampleRate;

    /// <summary>The most media sources served at once: one OBS, a spare, and a phone checking it.</summary>
    internal const int MostListeners = 4;

    /// <summary>How much a listener may fall behind, in bus reads (a tenth of a second or so each), before reads are dropped for it rather than waited for.</summary>
    internal const int ListenerQueue = 64;

    /// <summary>The one running, for <see cref="Offer"/> - the music and crowd taps are static.</summary>
    private static volatile Run? _live;

    /// <summary>The one the app made, for the web server and the Stream page; null in the tests and before start-up.</summary>
    public static StreamMix? Current { get; private set; }

    private readonly Func<bool> _wanted;
    private readonly Action<string>? _log;
    private readonly Func<DateTime> _clock;
    private readonly Thread _keeper;
    private readonly ManualResetEventSlim _poke = new(false);
    private volatile bool _disposed;
    private volatile Run? _run;

    /// <param name="wanted">Whether the stream mix should run - race video on and the stream mix on. Asked every second.</param>
    /// <param name="log">Where a problem is said.</param>
    /// <param name="clock">The time, for the silence flag; UTC.</param>
    public StreamMix(Func<bool> wanted, Action<string>? log, Func<DateTime>? clock = null)
    {
        _wanted = wanted;
        _log = log;
        _clock = clock ?? (() => DateTime.UtcNow);
        _keeper = new Thread(Keep) { IsBackground = true, Name = "Stream mix", Priority = ThreadPriority.BelowNormal };
        _keeper.Start();
        Current = this;
    }

    /// <summary>Whether the stream mix is running now.</summary>
    public bool Running => _run is not null;

    /// <summary>
    /// Whether the club has the stream mix switched on (race video and the
    /// stream mix both on) - what a sound starting asks before it looks at
    /// its file (StreamFiles.LeaveOff). False with no stream mix made.
    /// </summary>
    internal static bool SwitchedOn
    {
        get
        {
            try
            {
                return Current is { } mix && mix._wanted();
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>The Sound light's reading now. Any thread.</summary>
    public StreamSoundReading Reading() => _run?.Reading(_clock()) ?? StreamSoundReading.Off;

    /// <summary>
    /// Starts playing the stream mix to this request, on a thread of its
    /// own, and returns at once. False - and the request untouched, for the
    /// caller to answer - when the mix is off or enough are listening.
    /// </summary>
    public bool TryServe(HttpListenerContext context)
    {
        if (_run is not { } run || run.Listeners >= MostListeners)
        {
            return false;
        }

        var listener = new MediaListener(context, run);
        run.Add(listener);
        listener.Start();
        return true;
    }

    /// <summary>
    /// One read of the music's or the crowd's output, from AudioLevels.Tap -
    /// THE DEVICE'S OWN THREAD. A null check and a return unless the stream
    /// mix is running; then a copy and a queue add. Music goes in only when
    /// its track is Safe to stream (<paramref name="onStream"/>; music that
    /// cannot say is left out). Never throws.
    /// </summary>
    internal static void Offer(AudioLevels.Meter meter, Func<bool>? onStream, float[] buffer, int offset, int count, int sampleRate, int channels)
    {
        if (_live is { } run)
        {
            OfferTo(run, meter, onStream, buffer, offset, count, sampleRate, channels);
        }
    }

    /// <summary><see cref="Offer"/> to a given run - what the tests call.</summary>
    internal static void OfferTo(Run run, AudioLevels.Meter meter, Func<bool>? onStream, float[] buffer, int offset, int count, int sampleRate, int channels)
    {
        try
        {
            var music = ReferenceEquals(meter, AudioLevels.Music);
            var source = music ? Run.MusicSource
                : ReferenceEquals(meter, AudioLevels.Crowd) ? Run.CrowdSource
                : -1;

            if (source < 0 || !OnStream(music, onStream))
            {
                return;
            }

            run.Take(source, buffer, offset, count, sampleRate, channels);
        }
        catch
        {
            // The room plays on.
        }
    }

    /// <summary>Whether a bed's read may go on the stream - see <see cref="Offer"/>.</summary>
    internal static bool OnStream(bool music, Func<bool>? onStream)
    {
        if (onStream is null)
        {
            return !music;
        }

        try
        {
            return onStream();
        }
        catch
        {
            return false;
        }
    }

    private void Keep()
    {
        while (!_disposed)
        {
            try
            {
                var want = _wanted();
                var run = _run;

                if (want && run is null)
                {
                    _run = Begin();
                    _log?.Invoke("[stream] The stream mix is on: HeatCaller's sound for OBS at " + Path + ".");
                }
                else if (!want && run is not null)
                {
                    Stop(run);
                    _run = null;
                    _log?.Invoke("[stream] The stream mix is off.");
                }
                else if (want)
                {
                    // The bus is the clock, as for listening along: a speaker
                    // dropping out closes it until the next sound, so open it
                    // again. Returns at once while it is open.
                    AudioBus.Warm();
                }
            }
            catch (Exception ex)
            {
                _log?.Invoke($"[stream] The stream mix stopped: {ex.Message}");
            }

            _poke.Wait(1000);
            _poke.Reset();
        }

        if (_run is { } last)
        {
            Stop(last);
            _run = null;
        }
    }

    private Run Begin()
    {
        var run = new Run(_clock);
        run.Start();
        _live = run;
        AudioBus.ListenForStream(run);
        AudioBus.Warm();
        return run;
    }

    private static void Stop(Run run)
    {
        AudioBus.StopListeningForStream(run);

        if (ReferenceEquals(_live, run))
        {
            _live = null;
        }

        run.Stop();
    }

    public void Dispose()
    {
        _disposed = true;
        _poke.Set();
        _keeper.Join(TimeSpan.FromSeconds(3));

        if (ReferenceEquals(Current, this))
        {
            Current = null;
        }
    }

    /// <summary>Somewhere the finished stream mix goes: 16-bit stereo PCM, little-endian, a bus read at a time.</summary>
    internal interface ISink
    {
        /// <summary>Takes a copy it may keep. False when it is gone and should be taken off. Never blocks; never throws.</summary>
        bool Offer(byte[] pcm);
    }

    /// <summary>
    /// One stream mix, from being switched on to being switched off. Its
    /// mixing runs on its own thread; <see cref="Process"/> is that
    /// thread's work, and is what the tests call.
    /// </summary>
    internal sealed class Run : AudioBus.IMixListener
    {
        internal const int BusSource = 0;
        internal const int MusicSource = 1;
        internal const int CrowdSource = 2;

        private readonly Func<DateTime> _clock;
        private readonly BlockingCollection<Chunk> _in = new(boundedCapacity: 128);
        private readonly ListenStream.Run.Bed[] _beds = { new(), new() };
        private readonly RecapBed.Resampler[] _resamplers = { new(SampleRate), new(SampleRate), new(SampleRate) };
        private readonly StreamSound.Leveller _leveller = new(SampleRate);

        // WHY (1 Dec 2026, bug hunt 31 S1): the voice held to meet the
        // music and crowd, which the beds hold - see StreamSound.VoiceHold.
        private readonly StreamSound.Hold _voiceHold = new(StreamSound.VoiceHold, SampleRate);
        private readonly List<ISink> _sinks = new();
        private readonly object _sinksGate = new();
        private readonly DateTime _startedUtc;
        private Thread? _mixer;
        private volatile bool _stopping;

        // The Sound light's readings, written by the mixer, read by anybody.
        private long _lastSoundTicks;
        private double _lufs = double.NaN;
        private double _peakDb = -120;
        private double _gainDb;
        private int _dropped;

        public Run(Func<DateTime> clock)
        {
            _clock = clock;
            _startedUtc = clock();
        }

        /// <summary>How many are listening now.</summary>
        public int Listeners
        {
            get
            {
                lock (_sinksGate)
                {
                    return _sinks.Count;
                }
            }
        }

        /// <summary>Device reads dropped because the mixer fell behind - each a hole in the stream.</summary>
        internal int Dropped => Volatile.Read(ref _dropped);

        public void Start()
        {
            _mixer = new Thread(Mix) { IsBackground = true, Name = "Stream mixer", Priority = ThreadPriority.BelowNormal };
            _mixer.Start();
        }

        public void Stop()
        {
            _stopping = true;
            _in.CompleteAdding();
            _mixer?.Join(TimeSpan.FromSeconds(2));

            List<ISink> gone;

            lock (_sinksGate)
            {
                gone = _sinks.ToList();
                _sinks.Clear();
            }

            foreach (var sink in gone)
            {
                (sink as IDisposable)?.Dispose();
            }
        }

        public void Add(ISink sink)
        {
            lock (_sinksGate)
            {
                _sinks.Add(sink);
            }
        }

        public void Remove(ISink sink)
        {
            lock (_sinksGate)
            {
                _sinks.Remove(sink);
            }
        }

        /// <summary>The bus's on-air mix - THE DEVICE'S OWN THREAD. A copy and a queue add.</summary>
        public void Mixed(float[] buffer, int offset, int count) =>
            Take(BusSource, buffer, offset, count, AudioBus.MixSampleRate, AudioBus.MixChannels);

        /// <summary>A copy of a device's read, queued for the mixer. Dropped, not waited for, when the queue is full.</summary>
        public void Take(int source, float[] buffer, int offset, int count, int sampleRate, int channels)
        {
            try
            {
                if (_stopping || count <= 0 || offset < 0 || offset + count > buffer.Length)
                {
                    return;
                }

                var copy = new float[count];
                Array.Copy(buffer, offset, copy, 0, count);

                if (!_in.TryAdd(new Chunk(source, copy, sampleRate, Math.Max(1, channels))))
                {
                    Interlocked.Increment(ref _dropped);
                }
            }
            catch
            {
                // Closed a moment ago, or anything else: the room plays on.
            }
        }

        /// <summary>The Sound light's reading at <paramref name="nowUtc"/>.</summary>
        public StreamSoundReading Reading(DateTime nowUtc)
        {
            var ticks = Interlocked.Read(ref _lastSoundTicks);
            DateTime? lastSound = ticks == 0 ? null : new DateTime(ticks, DateTimeKind.Utc);
            var silent = StreamSound.IsSilent(lastSound, _startedUtc, nowUtc);
            var quietFor = nowUtc - (lastSound ?? _startedUtc);
            var lufs = Volatile.Read(ref _lufs);

            return new StreamSoundReading(
                true,
                double.IsNaN(lufs) ? null : lufs,
                Volatile.Read(ref _peakDb),
                Volatile.Read(ref _gainDb),
                silent,
                quietFor.TotalSeconds >= 0.5 ? quietFor.TotalSeconds : 0,
                Listeners);
        }

        /// <summary>Mixes whatever is queued, on the calling thread - for the tests, whose runs are never started.</summary>
        internal void Drain()
        {
            while (_in.TryTake(out var chunk))
            {
                Process(chunk.Source, chunk.Samples, chunk.Rate, chunk.Channels);
            }
        }

        private void Mix()
        {
            try
            {
                foreach (var chunk in _in.GetConsumingEnumerable())
                {
                    Process(chunk.Source, chunk.Samples, chunk.Rate, chunk.Channels);
                }
            }
            catch
            {
                // Off the room's path: the stream goes quiet, and the Sound
                // light says so in 30 s.
            }
        }

        /// <summary>
        /// One read from one source, on the mixer's thread. A bed is held; a
        /// bus read is the clock - the beds are laid under it, the whole is
        /// levelled and limited, measured, and handed to every listener.
        /// </summary>
        internal void Process(int source, float[] samples, int rate, int channels)
        {
            var mono = _resamplers[source].Next(samples, samples.Length, channels, rate);

            if (source != BusSource)
            {
                _beds[source - 1].Add(mono, rate);
                return;
            }

            // WHY (1 Dec 2026, bug hunt 31 S1): held first, so the music's
            // dip under a call lands with the words, not 0.35 s after them.
            _voiceHold.Process(mono);

            foreach (var bed in _beds)
            {
                bed.Under(mono);
            }

            _leveller.Process(mono, mono.Length);

            var floor = (float)StreamSound.Gain(StreamSound.SoundFloorDb);
            var loud = false;

            for (var i = 0; i < mono.Length && !loud; i++)
            {
                loud = Math.Abs(mono[i]) > floor;
            }

            if (loud)
            {
                Interlocked.Exchange(ref _lastSoundTicks, _clock().Ticks);
            }

            Volatile.Write(ref _lufs, _leveller.OutputLufs ?? double.NaN);
            Volatile.Write(ref _peakDb, _leveller.OutputPeakDb);
            Volatile.Write(ref _gainDb, _leveller.GainDb);

            ISink[] sinks;

            lock (_sinksGate)
            {
                if (_sinks.Count == 0)
                {
                    return;
                }

                sinks = _sinks.ToArray();
            }

            var pcm = ToStereoPcm16(mono);

            foreach (var sink in sinks)
            {
                if (!sink.Offer(pcm))
                {
                    Remove(sink);
                }
            }
        }

        /// <summary>Mono floats as 16-bit little-endian stereo, the same sound in both channels.</summary>
        internal static byte[] ToStereoPcm16(float[] mono)
        {
            var bytes = new byte[mono.Length * 4];

            for (var i = 0; i < mono.Length; i++)
            {
                var s = (short)Math.Clamp((int)MathF.Round(mono[i] * short.MaxValue), short.MinValue, short.MaxValue);
                var at = i * 4;
                bytes[at] = (byte)(s & 0xFF);
                bytes[at + 1] = (byte)((s >> 8) & 0xFF);
                bytes[at + 2] = bytes[at];
                bytes[at + 3] = bytes[at + 1];
            }

            return bytes;
        }

        private readonly record struct Chunk(int Source, float[] Samples, int Rate, int Channels);
    }

    /// <summary>
    /// The WAV header for a stream that never ends: 44.1 kHz, 16-bit,
    /// stereo, with both lengths at their largest, which players (OBS's
    /// media source among them) read as "until the connection closes".
    /// </summary>
    internal static byte[] WavHeader()
    {
        const int channels = 2;
        const int bits = 16;
        var header = new byte[44];

        void Text(int at, string s)
        {
            for (var i = 0; i < 4; i++)
            {
                header[at + i] = (byte)s[i];
            }
        }

        void Int(int at, uint value) => BitConverter.TryWriteBytes(header.AsSpan(at, 4), value);
        void Short(int at, ushort value) => BitConverter.TryWriteBytes(header.AsSpan(at, 2), value);

        Text(0, "RIFF");
        Int(4, uint.MaxValue);
        Text(8, "WAVE");
        Text(12, "fmt ");
        Int(16, 16);
        Short(20, 1);
        Short(22, channels);
        Int(24, SampleRate);
        Int(28, SampleRate * channels * bits / 8);
        Short(32, channels * bits / 8);
        Short(34, bits);
        Text(36, "data");
        Int(40, uint.MaxValue);
        return header;
    }

    /// <summary>
    /// One media source playing <see cref="Path"/>: its own thread writes
    /// what the mixer hands it, and a listener that falls behind loses
    /// reads rather than holding anything up.
    /// </summary>
    private sealed class MediaListener : ISink, IDisposable
    {
        private readonly HttpListenerContext _context;
        private readonly Run _run;
        private readonly BlockingCollection<byte[]> _queue = new(boundedCapacity: ListenerQueue);
        private volatile bool _gone;

        public MediaListener(HttpListenerContext context, Run run)
        {
            _context = context;
            _run = run;
        }

        public void Start() =>
            new Thread(Write) { IsBackground = true, Name = "Stream mix listener", Priority = ThreadPriority.BelowNormal }.Start();

        public bool Offer(byte[] pcm)
        {
            if (_gone)
            {
                return false;
            }

            try
            {
                // Full: this listener is behind, and loses this read.
                _queue.TryAdd(pcm);
            }
            catch
            {
                return false;
            }

            return true;
        }

        private void Write()
        {
            try
            {
                var response = _context.Response;
                response.StatusCode = 200;
                response.ContentType = "audio/wav";
                response.SendChunked = true;
                response.Headers["Cache-Control"] = "no-store";

                var output = response.OutputStream;
                output.Write(WavHeader());

                while (!_gone)
                {
                    if (!_queue.TryTake(out var pcm, 1000))
                    {
                        if (_queue.IsAddingCompleted)
                        {
                            break;
                        }

                        continue;
                    }

                    output.Write(pcm);
                }
            }
            catch
            {
                // OBS closed the source, or the network went: nothing to say.
            }
            finally
            {
                _gone = true;
                _run.Remove(this);

                try
                {
                    _context.Response.Close();
                }
                catch
                {
                }
            }
        }

        public void Dispose()
        {
            _gone = true;

            try
            {
                _queue.CompleteAdding();
            }
            catch
            {
            }
        }
    }
}
