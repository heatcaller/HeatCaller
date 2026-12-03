using System.Text.RegularExpressions;

namespace HeatCaller;

/// <summary>
/// Numbers the way a loud room hears them: the co-announcer's stat lines
/// (plans/co-announcer-plan.md, section 6), as pure rules.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "proceed from step to step"): spectators stand
/// next to a track full of screaming motors. "0.412" is a number nobody
/// catches; "four tenths" is. The race calls spell numbers out for the
/// voice (RaceNumbers.LapSpoken), but nothing decided how SHORT a stat line
/// has to be, how many numbers it may carry, or which words a gap is worth,
/// so a co-announcer line could be as long and as dense as a results sheet.
/// </remarks>
internal static partial class StatWords
{
    /// <summary>
    /// How fast the co-announcer gets through words: the plan's example
    /// mid-race line, "Fastest lap of the night, by a tenth, for Mia Torres"
    /// (eleven words), in about 2.5 s. A guess until it is measured on the
    /// Co-host voice's real audio (the replay harness, step 7).
    /// </summary>
    public const double WordsPerSecond = 4.5;

    private static readonly string[] Small =
    {
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen", "twenty",
    };

    /// <summary>A whole number in words up to twenty, in figures above (a voice reads those well).</summary>
    public static string Number(int n) => n >= 0 && n < Small.Length ? Small[n] : n.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// A gap as the ear wants it: "half a car length" under a second where
    /// the layout has a car scale; otherwise "four tenths", "a second and a
    /// half", "three seconds".
    /// </summary>
    /// <param name="gapMs">The gap.</param>
    /// <param name="carLengths">The gap in car lengths (RaceCoach.CarLengths), or null when the layout has no car scale.</param>
    public static string Gap(long gapMs, double? carLengths = null)
    {
        if (gapMs < 0)
        {
            gapMs = -gapMs;
        }

        if (gapMs < 1000 && carLengths is { } lengths && lengths > 0)
        {
            return lengths < 0.75 ? "half a car length"
                : lengths < 1.5 ? "a car length"
                : $"{Number((int)Math.Round(lengths))} car lengths";
        }

        if (gapMs < 1000)
        {
            var tenths = (int)Math.Round(gapMs / 100.0, MidpointRounding.AwayFromZero);
            return tenths switch
            {
                0 => "under a tenth",
                1 => "a tenth",
                10 => "a second",
                _ => $"{Number(tenths)} tenths",
            };
        }

        if (gapMs < 10_000)
        {
            var halves = (int)Math.Round(gapMs / 500.0, MidpointRounding.AwayFromZero);
            var whole = halves / 2;
            var half = halves % 2 == 1;

            return (whole, half) switch
            {
                (1, false) => "a second",
                (1, true) => "a second and a half",
                (_, false) => $"{Number(whole)} seconds",
                _ => $"{Number(whole)} and a half seconds",
            };
        }

        return $"{Number((int)Math.Round(gapMs / 1000.0, MidpointRounding.AwayFromZero))} seconds";
    }

    /// <summary>A winning margin: "by a tenth", "by four tenths", "by under a tenth".</summary>
    public static string Margin(long ms, double? carLengths = null) => $"by {Gap(ms, carLengths)}";

    /// <summary>
    /// A lap time to two decimals, as said: 6.102 is "six point one oh",
    /// 6.15 is "six point one five", 61.4 is "a minute, one point four oh".
    /// </summary>
    public static string LapTime(long ms)
    {
        var hundredths = (long)Math.Round(ms / 10.0, MidpointRounding.AwayFromZero);
        var minutes = (int)(hundredths / 6000);
        var seconds = (int)(hundredths % 6000 / 100);
        var decimals = (int)(hundredths % 100);

        static string Digit(int d) => d == 0 ? "oh" : Small[d];

        var lap = $"{Number(seconds)} point {Digit(decimals / 10)} {Digit(decimals % 10)}";

        return minutes switch
        {
            0 => lap,
            1 => $"a minute, {lap}",
            _ => $"{Number(minutes)} minutes, {lap}",
        };
    }

    /// <summary>
    /// A lap time with its article: "a six point one oh", "an eighteen point
    /// eight two" (2 Dec 2026, replay harness: it said "a eighteen").
    /// </summary>
    public static string ALapTime(long ms)
    {
        var words = LapTime(ms);
        return words.StartsWith("eight", StringComparison.Ordinal) || words.StartsWith("eleven", StringComparison.Ordinal)
            ? $"an {words}"
            : $"a {words}";
    }

    /// <summary>How long a line takes to say, at <see cref="WordsPerSecond"/>.</summary>
    public static TimeSpan SpokenLength(string? line) =>
        TimeSpan.FromSeconds(Words(line) / WordsPerSecond);

    /// <summary>True when the line can be said within <paramref name="limit"/>. Nothing fits a zero limit.</summary>
    public static bool Fits(string? line, TimeSpan limit) =>
        limit > TimeSpan.Zero && Words(line) > 0 && SpokenLength(line) <= limit;

    /// <summary>
    /// The line to say when time is short: the one with the number if it
    /// fits; else the one that keeps the context and drops the number
    /// ("Mia's quickest of the night" beats "6.102 for Mia"); else nothing,
    /// and the stat goes to the card instead.
    /// </summary>
    public static string? Pick(string withNumber, string withoutNumber, TimeSpan limit) =>
        Fits(withNumber, limit) && OneNumber(withNumber) ? withNumber
        : Fits(withoutNumber, limit) ? withoutNumber
        : null;

    /// <summary>
    /// How many numbers a line carries. A run of number words counts once
    /// ("four tenths", "six point one oh"), as do figures ("6.102").
    /// </summary>
    public static int NumberCount(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return 0;
        }

        var count = 0;
        var inNumber = false;

        foreach (Match token in Token().Matches(line))
        {
            var word = token.Value.ToLowerInvariant();
            var isNumber = char.IsDigit(word[0]) || NumberWords.Contains(word) || (inNumber && Joiners.Contains(word));

            if (isNumber && !inNumber)
            {
                count++;
            }

            inNumber = isNumber;
        }

        return count;
    }

    /// <summary>Never two numbers in one sentence.</summary>
    public static bool OneNumber(string? line) => NumberCount(line) <= 1;

    private static int Words(string? line) =>
        string.IsNullOrWhiteSpace(line) ? 0 : line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    private static readonly HashSet<string> NumberWords = new(StringComparer.Ordinal)
    {
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen", "twenty",
        "thirty", "forty", "fifty", "hundred", "tenth", "tenths", "hundredth", "hundredths", "half",
    };

    /// <summary>Words that carry a number on rather than start one: "six POINT one OH", "a second AND a half".</summary>
    private static readonly HashSet<string> Joiners = new(StringComparer.Ordinal)
    {
        "point", "oh", "and", "a", "seconds", "second", "minute", "minutes", "car", "length", "lengths",
    };

    [GeneratedRegex(@"[0-9][0-9.:,]*|[A-Za-z']+")]
    private static partial Regex Token();
}
