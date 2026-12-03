using System.Text;
using System.Text.RegularExpressions;

namespace HeatCaller;

/// <summary>A driver an asked name might mean: tonight's entry list.</summary>
/// <param name="Transponder">The driver's transponder.</param>
/// <param name="Name">The name on file.</param>
/// <param name="CarNumber">The car number, when the club uses them.</param>
/// <param name="OnTrack">In the race on track now.</param>
internal sealed record AskEntry(string Transponder, string Name, string? CarNumber, bool OnTrack);

/// <summary>Who an asked name was matched to, and how sure the match is.</summary>
/// <param name="Transponder">The best match.</param>
/// <param name="Name">Its name on file.</param>
/// <param name="Confidence">0 to 1.</param>
/// <param name="Ambiguous">Another driver fits nearly as well.</param>
internal sealed record AskNameMatch(string Transponder, string Name, double Confidence, bool Ambiguous)
{
    /// <summary>Sure enough to say to the room. Anything less goes to the ear or the card only.</summary>
    public const double TrustFrom = 0.8;

    /// <summary>The answer may name this driver to the room.</summary>
    public bool Trusted => !Ambiguous && Confidence >= TrustFrom;
}

/// <summary>
/// Matches a name heard in a question to tonight's entry list (co-announcer
/// plan, section 7 step 4): by spelling closeness, by how it sounds, by car
/// number, with a lift for who is on track.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"; plan phase 3 step 2): speech to text writes
/// "Mya" for Mia and "Jayden" for Jaden. A wrong name said to the room is the
/// worst kind of wrong answer, so a match that isn't sure, or that two
/// drivers fit, never goes to the room: it goes to the ear as "Did you mean
/// Mia, car 7?".
/// </remarks>
internal static class AskNames
{
    /// <summary>How close two names fit, by the gap between the best match and the next.</summary>
    public const double AmbiguousWithin = 0.1;

    /// <summary>The best match for a heard name, or null when nobody fits at all.</summary>
    public static AskNameMatch? Match(string heard, IReadOnlyList<AskEntry> entries)
    {
        heard = Clean(heard);
        if (heard.Length == 0 || entries.Count == 0)
        {
            return null;
        }

        // "Car 7", "number 7": the number decides it.
        if (Regex.Match(heard, @"\b(?:car|number|no)\s?(\d{1,3})\b") is { Success: true } car)
        {
            var byNumber = entries.Where(e => string.Equals(e.CarNumber?.Trim(), car.Groups[1].Value, StringComparison.OrdinalIgnoreCase)).ToList();
            if (byNumber.Count == 1)
            {
                return new AskNameMatch(byNumber[0].Transponder, byNumber[0].Name, 1.0, false);
            }
        }

        var scored = entries
            .Select(e => (Entry: e, Score: Math.Min(1.0, Score(heard, e.Name, entries) + (e.OnTrack ? 0.05 : 0))))
            .OrderByDescending(s => s.Score)
            .ToList();

        var best = scored[0];
        if (best.Score < 0.5)
        {
            return null;
        }

        bool ambiguous = scored.Count > 1 && best.Score - scored[1].Score < AmbiguousWithin;
        return new AskNameMatch(best.Entry.Transponder, best.Entry.Name, best.Score, ambiguous);
    }

    /// <summary>The line for the ear when a name isn't sure: "Did you mean Mia, car 7?"</summary>
    public static string DidYouMean(AskNameMatch match, IReadOnlyList<AskEntry> entries)
    {
        var car = entries.FirstOrDefault(e => e.Transponder == match.Transponder)?.CarNumber;
        return string.IsNullOrWhiteSpace(car) ? $"Did you mean {match.Name}?" : $"Did you mean {match.Name}, car {car.Trim()}?";
    }

    /// <summary>How well a heard name fits one on file, 0 to 1.</summary>
    internal static double Score(string heard, string name, IReadOnlyList<AskEntry> entries)
    {
        var full = Clean(name);
        if (full.Length == 0)
        {
            return 0;
        }

        if (heard == full)
        {
            return 1.0;
        }

        var first = full.Split(' ')[0];
        var heardFirst = heard.Split(' ')[0];

        // A first name alone, when only one driver tonight has it.
        bool firstUnique = entries.Count(e => Clean(e.Name).Split(' ')[0] == first) == 1;
        if (heard == first)
        {
            return firstUnique ? 0.92 : 0.6;
        }

        double spelling = Math.Max(Closeness(heard, full), Closeness(heard, first) * (firstUnique ? 0.95 : 0.6));
        bool soundsAlike = Sound(heardFirst) == Sound(first)
                           && (heard.Split(' ').Length == 1 || Sound(heard) == Sound(full));
        double sound = soundsAlike ? (firstUnique || heard.Split(' ').Length > 1 ? 0.85 : 0.6) : 0;
        return Math.Max(spelling, sound);
    }

    /// <summary>1 minus the edit distance over the longer length.</summary>
    internal static double Closeness(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0)
        {
            return 0;
        }

        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++)
        {
            d[i, 0] = i;
        }

        for (int j = 0; j <= b.Length; j++)
        {
            d[0, j] = j;
        }

        for (int i = 1; i <= a.Length; i++)
        {
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
            }
        }

        return 1.0 - (double)d[a.Length, b.Length] / Math.Max(a.Length, b.Length);
    }

    /// <summary>
    /// A rough sound key for a word or name: letters that sound alike folded
    /// together, a run of vowels kept as its first and doubled letters
    /// dropped ("Mia" and "Mya", "Jaden" and "Jayden", "Kyle"
    /// and "Kile" match). The vowels stay, so "Tim" is not "Tom" and "Lily"
    /// is not "Lola", and "Jake" is not "Jack".
    /// </summary>
    /// <remarks>
    /// WHY (2 Dec 2026, lookback of the draft): the first key dropped every
    /// vowel after the first letter, so Tim and Tom - two drivers a club can
    /// easily have - came out the same and the room could have been told
    /// about the wrong one.
    /// </remarks>
    internal static string Sound(string words)
    {
        var sb = new StringBuilder();
        foreach (var word in words.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var w = word.Replace("ph", "f").Replace("ck", "k").Replace("gh", "").Replace("th", "t")
                .Replace("y", "i").Replace("c", "k").Replace("q", "k").Replace("z", "s").Replace("x", "ks");
            char? last = null;
            bool lastVowel = false;
            for (int i = 0; i < w.Length; i++)
            {
                char ch = w[i];
                bool vowel = "aeiou".Contains(ch);
                if ((i > 0 && ch is 'h' or 'w') || (vowel && lastVowel) || ch == last)
                {
                    continue;
                }

                sb.Append(ch);
                last = ch;
                lastVowel = vowel;
            }

            sb.Append(' ');
        }

        return sb.ToString().Trim();
    }

    /// <summary>
    /// Everyday words and racing words that are never taken for a name, even
    /// when they sound like one ("the" and Theo, "in" and Ian, "race" and Grace).
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, review of phase 3): the junior check matched by sound
    /// alone, so "who's in the lead" sounded like Ian and Theo and a club with
    /// those juniors got "basics only" for every question.
    /// </remarks>
    internal static readonly HashSet<string> CommonWords = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "and", "or", "but", "in", "on", "at", "to", "of", "for", "by", "up", "out", "off", "over", "under",
        "from", "with", "about", "into", "than", "then", "now", "so", "me", "my", "mine", "i", "im", "you", "your", "he", "she",
        "his", "her", "him", "they", "them", "their", "there", "we", "us", "our", "it", "its", "is", "are", "was", "were", "be",
        "been", "has", "have", "had", "do", "does", "did", "can", "could", "will", "would", "who", "whos", "what", "whats",
        "where", "wheres", "when", "how", "hows", "why", "which", "this", "that", "these", "those", "s", "ever", "never", "not",
        "no", "yes", "much", "many", "long", "far", "just", "only", "please", "tell", "say", "said", "mean", "ok", "okay",
        "race", "races", "lap", "laps", "best", "fast", "faster", "fastest", "quick", "quickest", "lead", "leads", "leader",
        "leading", "time", "left", "car", "cars", "first", "second", "third", "fourth", "fifth", "last", "ahead", "behind",
        "back", "front", "place", "heat", "heats", "main", "mains", "final", "track", "gap", "gaps", "between", "doing",
        "beat", "beaten", "beats", "win", "won", "wins", "room", "ear", "air", "number", "go", "going", "get", "got", "more",
        "less", "next", "after", "before", "tonight", "night", "minute", "minutes", "seconds", "heatcaller", "hey",
    };

    /// <summary>
    /// Whether a question names one of these people: a word that is one of
    /// their names, or sounds like one, or (for a long name) is spelt nearly
    /// the same. An everyday word only counts when it is the name itself
    /// (a driver called Will), never for sounding like one.
    /// </summary>
    internal static bool Mentions(string question, IEnumerable<string> names)
    {
        var words = Clean(question).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return false;
        }

        return names
            .SelectMany(n => Clean(n).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(part => part.Length > 1)
            .Any(part => words.Any(w => w == part
                                        || (!CommonWords.Contains(w) && part.Length >= 3 && w.Length >= 3 && Sound(w) == Sound(part))
                                        || (!CommonWords.Contains(w) && part.Length >= 5 && Closeness(w, part) >= 0.8)));
    }

    /// <summary>Lower case letters, digits and single spaces.</summary>
    internal static string Clean(string s) =>
        Regex.Replace(Regex.Replace(s.ToLowerInvariant(), @"[^a-z0-9 ]", " "), @"\s+", " ").Trim();
}
