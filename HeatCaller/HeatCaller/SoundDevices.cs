using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace HeatCaller;

/// <summary>A mic or a sound output the PC has, by its Windows id and the name people see.</summary>
internal sealed record SoundDevice(string Id, string Name);

/// <summary>
/// The PC's mics and outputs, by Windows id, for the mic and the ear
/// (co-announcer plan, phase 2 steps 2 and 4). Never throws: a PC whose
/// sound system won't answer just has none. In the test run
/// (AudioBus.Silent) it has none either, unless a test hands it some, so
/// the suite never opens a real mic.
/// </summary>
internal static class SoundDevices
{
    /// <summary>Set by the tests, so the suite never opens a real device.</summary>
    internal static Func<DataFlow, IReadOnlyList<SoundDevice>>? ListForTests { get; set; }

    /// <summary>Set by the tests: the speakers' output id.</summary>
    internal static Func<string?>? SpeakersForTests { get; set; }

    public static IReadOnlyList<SoundDevice> Mics() => List(DataFlow.Capture);

    public static IReadOnlyList<SoundDevice> Outputs() => List(DataFlow.Render);

    /// <summary>The output the speakers play from: Windows' default, which is what HeatCaller's voice uses.</summary>
    public static string? SpeakersId()
    {
        if (SpeakersForTests is { } fake)
        {
            return fake();
        }

        if (AudioBus.Silent)
        {
            return null;
        }

        try
        {
            using var e = new MMDeviceEnumerator();
            return e.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
                ? e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID
                : null;
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyList<SoundDevice> List(DataFlow flow)
    {
        if (ListForTests is { } fake)
        {
            return fake(flow);
        }

        if (AudioBus.Silent)
        {
            return Array.Empty<SoundDevice>();
        }

        try
        {
            using var e = new MMDeviceEnumerator();
            return e.EnumerateAudioEndPoints(flow, DeviceState.Active)
                .Select(d => new SoundDevice(d.ID, d.FriendlyName))
                .ToList();
        }
        catch
        {
            return Array.Empty<SoundDevice>();
        }
    }

    /// <summary>Opens a device by id, or null when it isn't there now.</summary>
    internal static MMDevice? Find(string id)
    {
        if (AudioBus.Silent || string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        try
        {
            using var e = new MMDeviceEnumerator();
            var d = e.GetDevice(id);
            return d.State == DeviceState.Active ? d : null;
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>
/// The announcer's mic, by Windows id, as mono frames of 20 ms.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase ... without seeking
/// approval"; co-announcer plan phase 2 step 2): HeatCaller has to know when
/// the human is talking to keep off them. It listens only to the mic picked
/// on the Announcer window, and when that mic is unplugged it says so (Lost)
/// and stops: it never picks up another mic by itself.
/// </remarks>
internal sealed class MicListener : IMicSource
{
    private readonly string _deviceId;
    private WasapiCapture? _capture;
    private float[] _carry = Array.Empty<float>();
    private int _frameSamples;
    private int _channels;

    public MicListener(string deviceId)
    {
        _deviceId = deviceId;
    }

    public int SampleRate { get; private set; }

    public event Action<float[]>? FrameReady;

    public event Action? Lost;

    public void Start()
    {
        if (_capture is not null)
        {
            return;
        }

        var device = SoundDevices.Find(_deviceId) ?? throw new InvalidOperationException("That mic isn't plugged in.");
        var capture = new WasapiCapture(device, useEventSync: true, audioBufferMillisecondsLength: 50);
        var format = capture.WaveFormat;
        SampleRate = format.SampleRate;
        _channels = format.Channels;
        _frameSamples = SampleRate / 50;
        capture.DataAvailable += (_, e) => OnData(e.Buffer, e.BytesRecorded, format);
        capture.RecordingStopped += (_, e) =>
        {
            if (e.Exception is not null)
            {
                Lost?.Invoke();
            }
        };

        _capture = capture;
        capture.StartRecording();
    }

    private void OnData(byte[] buffer, int bytes, WaveFormat format)
    {
        var mono = ToMono(buffer, bytes, format);
        var all = new float[_carry.Length + mono.Length];
        _carry.CopyTo(all, 0);
        mono.CopyTo(all, _carry.Length);

        int at = 0;
        while (all.Length - at >= _frameSamples)
        {
            FrameReady?.Invoke(all[at..(at + _frameSamples)]);
            at += _frameSamples;
        }

        _carry = all[at..];
    }

    /// <summary>The device's samples as mono floats: the mix format is float or 16-bit.</summary>
    internal static float[] ToMono(byte[] buffer, int bytes, WaveFormat format)
    {
        int channels = Math.Max(1, format.Channels);
        bool isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat
                       || (format.Encoding == WaveFormatEncoding.Extensible && format.BitsPerSample == 32);
        int bytesPerSample = format.BitsPerSample / 8;
        if (bytesPerSample <= 0)
        {
            return Array.Empty<float>();
        }

        int frames = bytes / (bytesPerSample * channels);
        var mono = new float[frames];
        for (int f = 0; f < frames; f++)
        {
            float sum = 0;
            for (int c = 0; c < channels; c++)
            {
                int i = (f * channels + c) * bytesPerSample;
                sum += isFloat && bytesPerSample == 4
                    ? BitConverter.ToSingle(buffer, i)
                    : bytesPerSample == 2 ? BitConverter.ToInt16(buffer, i) / 32768f
                    : 0f;
            }

            mono[f] = sum / channels;
        }

        return mono;
    }

    public void Stop()
    {
        var capture = _capture;
        _capture = null;
        try
        {
            capture?.StopRecording();
        }
        catch
        {
        }

        capture?.Dispose();
        _carry = Array.Empty<float>();
    }

    public void Dispose() => Stop();
}
