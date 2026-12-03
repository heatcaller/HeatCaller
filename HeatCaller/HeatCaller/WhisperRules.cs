using System.Text.RegularExpressions;

namespace HeatCaller;

/// <summary>
/// What Whisper wrote, made fit to use (co-announcer plan, phase 2c): the
/// words it invents in noise taken out, or the whole line dropped.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, Asher said yes to the Whisper download; plan phase 2c,
/// revised after its lookback): Whisper writes words into sound with no
/// words in it - "Thank you.", "[BLANK_AUDIO]", "(engine revving)" - and,
/// given tonight's names as a prompt, can write the names themselves into
/// near-silence. A name the human never said would put a card right that
/// wasn't wrong, so such a line is dropped rather than half-trusted.
/// </remarks>
internal static class WhisperText
{
    private static readonly HashSet<string> Filler = new(StringComparer.Ordinal)
    {
        "", "you", "thank you", "thanks", "thank you very much", "thanks for watching", "thank you for watching",
        "bye", "okay", "ok", "so", "oh", "um", "uh", "hmm", "mm", "yeah", "the end", "subtitles by the amara org community",
    };

    /// <summary>The words, cleaned, or null when nothing worth using is left.</summary>
    /// <param name="text">What Whisper wrote.</param>
    /// <param name="promptNames">Tonight's names, as given to Whisper in its prompt.</param>
    public static string? Clean(string? text, IReadOnlyCollection<string> promptNames)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var t = Regex.Replace(text, @"\[[^\]]*\]|\([^)]*\)|\*[^*]*\*|♪+", " ");
        t = Regex.Replace(t, @"\s+", " ").Trim();
        var plain = AskNames.Clean(t);
        if (Filler.Contains(plain) || plain.Length < 2)
        {
            return null;
        }

        // Mostly the prompt's names one after another: the prompt, read back.
        // WHY (3 Dec 2026, lookback of the phase 2c build): a line of nothing
        // but names - one name, "Mia Torres.", is the likeliest thing Whisper
        // makes up in near-silence - was kept when it was under three words,
        // and counted Mia as named. A name on its own says nothing a card
        // needs, so it goes too.
        var nameParts = promptNames
            .SelectMany(n => AskNames.Clean(n).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToHashSet(StringComparer.Ordinal);
        var words = plain.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.All(nameParts.Contains) || (words.Length >= 3 && words.Count(nameParts.Contains) >= words.Length * 0.8))
        {
            return null;
        }

        return t;
    }

    /// <summary>
    /// The prompt: a short line and tonight's names, cut to what Whisper
    /// takes (about 224 tokens; 600 characters keeps well inside it).
    /// </summary>
    public static string Prompt(IEnumerable<string> names)
    {
        var line = "RC car race call. Drivers: ";
        var picked = new List<string>();
        var length = line.Length;
        foreach (var name in names.Select(n => n.Trim()).Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (length + name.Length + 2 > 600)
            {
                break;
            }

            picked.Add(name);
            length += name.Length + 2;
        }

        return picked.Count == 0 ? "RC car race call." : line + string.Join(", ", picked) + ".";
    }
}

/// <summary>One piece of the human's talk, ready for Whisper: 16 kHz samples and when it began.</summary>
internal sealed record TalkPiece(float[] Samples, DateTime StartedUtc);

/// <summary>
/// Cuts the mic's 16 kHz sound into pieces of talk for Whisper (co-announcer
/// plan, phase 2c): at a breath, or at five seconds, whichever comes first,
/// with a little sound either side.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, lookback of the phase 2c plan): the first plan cut at a
/// turn's end or every 12 seconds against a rule that drops words older than
/// 10, so a full piece was stale before its first word was used. Pieces are
/// short, and their age is counted from when they began.
/// </remarks>
internal sealed class TalkPieces
{
    /// <summary>Quiet this long after talk ends a piece: a breath.</summary>
    public static readonly TimeSpan BreathAfter = TimeSpan.FromSeconds(0.7);

    /// <summary>The longest piece.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromSeconds(5);

    /// <summary>Words from a piece that began longer ago than this are dropped, not used late.</summary>
    public static readonly TimeSpan FreshFor = TimeSpan.FromSeconds(10);

    /// <summary>Kept from before the talk began, so its first sound isn't cut.</summary>
    private const int PreRoll = MicResampler.Rate / 5;

    /// <summary>A piece shorter than this is padded with quiet: Whisper does badly on very short sound.</summary>
    private const int Shortest = MicResampler.Rate;

    private readonly Queue<float> _before = new();
    private readonly List<float> _piece = new();
    private DateTime _startedUtc;
    private int _quietSamples;
    private bool _inPiece;

    /// <summary>Whether no frame came for long enough that the piece under way should be dropped.</summary>
    public static bool IsGap(DateTime lastFrameUtc, DateTime nowUtc, TimeSpan gap) =>
        lastFrameUtc != default && (nowUtc - lastFrameUtc > gap || nowUtc < lastFrameUtc);

    /// <summary>Whether words from a piece begun at this time can still be used.</summary>
    public static bool StillFresh(DateTime startedUtc, DateTime nowUtc) =>
        nowUtc >= startedUtc && nowUtc - startedUtc <= FreshFor;

    /// <summary>Forget any piece under way.</summary>
    public void Reset()
    {
        _before.Clear();
        _piece.Clear();
        _inPiece = false;
        _quietSamples = 0;
    }

    /// <summary>16 kHz samples and whether they were talk; returns the piece they finish, if any.</summary>
    public TalkPiece? Add(ReadOnlySpan<float> samples, bool talking, DateTime nowUtc)
    {
        if (!_inPiece)
        {
            if (!talking)
            {
                foreach (var s in samples)
                {
                    _before.Enqueue(s);
                    if (_before.Count > PreRoll)
                    {
                        _before.Dequeue();
                    }
                }

                return null;
            }

            _inPiece = true;
            _quietSamples = 0;
            _startedUtc = nowUtc - TimeSpan.FromSeconds((double)_before.Count / MicResampler.Rate);
            _piece.AddRange(_before);
            _before.Clear();
        }

        _piece.AddRange(samples.ToArray());
        _quietSamples = talking ? 0 : _quietSamples + samples.Length;

        bool breath = _quietSamples >= BreathAfter.TotalSeconds * MicResampler.Rate;
        bool full = _piece.Count >= Longest.TotalSeconds * MicResampler.Rate;
        if (!breath && !full)
        {
            return null;
        }

        var done = _piece.Count < Shortest ? _piece.Concat(new float[Shortest - _piece.Count]).ToArray() : _piece.ToArray();
        var piece = new TalkPiece(done, _startedUtc);
        _piece.Clear();
        _inPiece = full && talking;
        _quietSamples = 0;
        if (_inPiece)
        {
            _startedUtc = nowUtc;
        }

        return piece;
    }
}

/// <summary>
/// Whether Whisper keeps up on this PC (co-announcer plan, phase 2c): after
/// the first run, which warms the model up, two runs in a row over three
/// seconds and hearing goes back to Windows' recognition for the night.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, lookback of the phase 2c plan): whisper.cpp pads every
/// piece to its 30-second window, so a short piece costs about what a long
/// one does, and "slower than the sound it holds" would have given up on
/// fine PCs. A fixed budget instead. Timing comes first on a club PC.
/// </remarks>
internal sealed class WhisperBudget
{
    public static readonly TimeSpan Over = TimeSpan.FromSeconds(3);

    private int _runs;
    private int _slowInARow;

    /// <summary>Notes a run; true when hearing should go back to Windows.</summary>
    public bool GiveUpAfter(TimeSpan took)
    {
        _runs++;
        if (_runs == 1)
        {
            return false;
        }

        _slowInARow = took > Over ? _slowInARow + 1 : 0;
        return _slowInARow >= 2;
    }
}
