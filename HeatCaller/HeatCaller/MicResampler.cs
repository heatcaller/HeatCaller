namespace HeatCaller;

/// <summary>
/// A mic's frames, at whatever rate the mic runs, as 16 kHz mono - the rate
/// Silero and Whisper both take. It keeps its place from one frame to the
/// next, so a stream cut into frames comes out as one stream.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, Asher said yes to the Silero and Whisper downloads;
/// co-announcer plan phase 2c, revised after its lookback): the first
/// resampler (WindowsTranscriber.To16k) drew a straight line between samples
/// with no filter, so a 48 kHz mic's sound above 8 kHz folded back into the
/// voice band as noise, and each frame started afresh, so every frame's
/// edge was a small click. Going down, each output sample is the average of
/// the input samples around it (a box filter as wide as the step), which
/// takes most of the fold-back out; going up, it draws the line.
/// </remarks>
internal sealed class MicResampler
{
    /// <summary>The rate everything comes out at.</summary>
    public const int Rate = 16000;

    private readonly List<float> _pending = new();
    private double _at;
    private int _rate;

    /// <summary>Forget the stream so far: the next frame starts afresh.</summary>
    public void Reset()
    {
        _pending.Clear();
        _at = 0;
        _rate = 0;
    }

    /// <summary>This frame's share of the 16 kHz stream. Empty when the frame was too short to finish a sample.</summary>
    public float[] To16k(ReadOnlySpan<float> frame, int sampleRate)
    {
        if (sampleRate <= 0 || frame.IsEmpty)
        {
            return Array.Empty<float>();
        }

        if (sampleRate == Rate && _pending.Count == 0)
        {
            return frame.ToArray();
        }

        if (sampleRate != _rate)
        {
            Reset();
            _rate = sampleRate;
        }

        foreach (var s in frame)
        {
            _pending.Add(s);
        }

        double step = (double)sampleRate / Rate;
        double half = step / 2;
        var output = new List<float>((int)(frame.Length / step) + 2);

        while (true)
        {
            if (step > 1)
            {
                int from = Math.Max(0, (int)Math.Floor(_at - half));
                int to = (int)Math.Floor(_at + half);
                if (to >= _pending.Count)
                {
                    break;
                }

                double sum = 0;
                for (int i = from; i <= to; i++)
                {
                    sum += _pending[i];
                }

                output.Add((float)(sum / (to - from + 1)));
            }
            else
            {
                int a = (int)Math.Floor(_at);
                if (a + 1 >= _pending.Count)
                {
                    break;
                }

                output.Add((float)(_pending[a] + (_pending[a + 1] - _pending[a]) * (_at - a)));
            }

            _at += step;
        }

        // Drop what no later sample needs.
        int drop = Math.Max(0, (int)Math.Floor(_at - half) - 1);
        if (drop > 0)
        {
            _pending.RemoveRange(0, Math.Min(drop, _pending.Count));
            _at -= drop;
        }

        return output.ToArray();
    }

    /// <summary>16 kHz floats as 16-bit little-endian samples, for Windows' recogniser.</summary>
    public static byte[] ToPcm16(ReadOnlySpan<float> samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short v = (short)Math.Clamp(samples[i] * 32767.0, short.MinValue, short.MaxValue);
            bytes[i * 2] = (byte)v;
            bytes[(i * 2) + 1] = (byte)(v >> 8);
        }

        return bytes;
    }

    /// <summary>16-bit little-endian samples as floats, -1 to 1.</summary>
    public static float[] FromPcm16(byte[] pcm)
    {
        var samples = new float[pcm.Length / 2];
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)(pcm[i * 2] | (pcm[(i * 2) + 1] << 8)) / 32768f;
        }

        return samples;
    }
}
