namespace HeatCaller;

/// <summary>
/// Ends a voice line at the end of the word it is on: it plays on to the
/// next dip in its sound (the gap after a word), at most <see cref="MostWait"/>,
/// then fades out over <see cref="FadeLength"/> so it doesn't click.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, co-announcer plan phase 5, Asher: "it's time to build
/// the 2.0 plan using the build it skill"): plan section 8 says I'm Back
/// "stops the co-announcer at the end of the word it's on, not the end of
/// its sentence". It cut the sound at once, mid-syllable, which on a PA is
/// a click and half a word. Words in speech are rarely longer than a third
/// of a second, so a dip comes soon; if it doesn't, the line goes anyway.
/// Pure and fed one buffer at a time from the audio thread (AudioBus.Clip),
/// so it is tested without a sound card.
/// </remarks>
internal sealed class WordEnd
{
    /// <summary>The longest it plays on looking for the end of a word.</summary>
    public static readonly TimeSpan MostWait = TimeSpan.FromMilliseconds(400);

    /// <summary>The fade once the word has ended.</summary>
    public static readonly TimeSpan FadeLength = TimeSpan.FromMilliseconds(12);

    /// <summary>Loudness is judged over pieces this long.</summary>
    public static readonly TimeSpan PieceLength = TimeSpan.FromMilliseconds(10);

    /// <summary>A piece this much quieter than the loudest heard since the stop was asked for is a gap between words.</summary>
    public const float GapShare = 0.15f;

    /// <summary>A piece below this level (about -40 dB) is a gap whatever came before it.</summary>
    public const float Silence = 0.01f;

    private readonly int _channels;
    private readonly int _pieceFrames;
    private readonly int _mostFrames;
    private readonly int _fadeFrames;

    private int _framesSeen;
    private float _loudest;
    private int _fadeLeft = -1;

    public WordEnd(int sampleRate, int channels)
    {
        _channels = Math.Max(1, channels);
        var rate = Math.Max(1, sampleRate);
        _pieceFrames = Math.Max(1, (int)(rate * PieceLength.TotalSeconds));
        _mostFrames = Math.Max(1, (int)(rate * MostWait.TotalSeconds));
        _fadeFrames = Math.Max(1, (int)(rate * FadeLength.TotalSeconds));
    }

    /// <summary>True once the line has ended: nothing more is to be played.</summary>
    public bool Done { get; private set; }

    /// <summary>True once a gap was found (or the wait ran out) and the fade has begun.</summary>
    public bool Fading => _fadeLeft >= 0;

    /// <summary>
    /// Shapes the next buffer of the line: played as it is while the word
    /// goes on, faded once it ends, cut short after the fade.
    /// </summary>
    /// <returns>How many of the <paramref name="count"/> samples to play; fewer than <paramref name="count"/> once done.</returns>
    public int Shape(float[] buffer, int offset, int count)
    {
        if (Done)
        {
            return 0;
        }

        var frames = count / _channels;
        var frame = 0;

        while (frame < frames)
        {
            if (_fadeLeft < 0)
            {
                // Still in the word: judge the next piece.
                var piece = Math.Min(_pieceFrames, frames - frame);
                var level = Level(buffer, offset + frame * _channels, piece * _channels);
                _loudest = Math.Max(_loudest, level);
                _framesSeen += piece;

                if (level < Silence || (level < _loudest * GapShare) || _framesSeen >= _mostFrames)
                {
                    // The gap starts this piece: fade from its first frame.
                    _fadeLeft = _fadeFrames;
                    continue;
                }

                frame += piece;
                continue;
            }

            if (_fadeLeft == 0)
            {
                Done = true;
                return frame * _channels;
            }

            var gain = _fadeLeft / (float)_fadeFrames;

            for (var c = 0; c < _channels; c++)
            {
                buffer[offset + frame * _channels + c] *= gain;
            }

            _fadeLeft--;
            frame++;
        }

        if (_fadeLeft == 0)
        {
            Done = true;
        }

        return frames * _channels;
    }

    /// <summary>The root-mean-square level of a run of samples.</summary>
    internal static float Level(float[] buffer, int offset, int count)
    {
        if (count <= 0)
        {
            return 0;
        }

        double sum = 0;

        for (var i = 0; i < count; i++)
        {
            var s = buffer[offset + i];
            sum += s * s;
        }

        return (float)Math.Sqrt(sum / count);
    }
}
