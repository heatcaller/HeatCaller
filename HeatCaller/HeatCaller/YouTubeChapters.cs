using System.Globalization;
using System.Text;

namespace HeatCaller;

/// <summary>One race for the chapters: what to call it, and its green flag on Google's clock (UTC).</summary>
internal readonly struct ChapterRace
{
    public ChapterRace(string title, DateTime greenFlagUtc)
    {
        Title = title;
        GreenFlagUtc = greenFlagUtc;
    }

    public string Title { get; }

    public DateTime GreenFlagUtc { get; }
}

/// <summary>
/// CHAPTERS ON YOUTUBE (28 Nov 2026, stream setup plan S5.15, production
/// review P9).
///
/// WHY: most viewers find the night's video on YouTube, not on HeatCaller's
/// pages, and a three-hour stream with no chapters is unwatchable there.
/// After the stream, Tier 2 writes these lines into the video's
/// description; Tier 1's Copy chapters pastes the same text by hand.
///
/// YouTube's rules, which decide whether it shows chapters at all: the
/// first timestamp is 0:00, there are at least three, and each is at least
/// ten seconds after the one before. Break one and YouTube silently shows
/// none - so this keeps to them or writes no chapter lines at all, never a
/// half-right list.
///
/// Times are the green flag minus the lead-in (so a chapter opens on the
/// grid, as the race links do) measured from the broadcast's
/// actualStartTime. The race times must already be on Google's clock - the
/// caller converts the laptop's green flags with YouTubeNight's measured
/// GoogleClockOffset (N1).
/// </summary>
internal static class YouTubeChapters
{
    /// <summary>YouTube wants each chapter at least this long.</summary>
    internal static readonly TimeSpan ShortestChapter = TimeSpan.FromSeconds(10);

    /// <summary>YouTube shows no chapters with fewer than this.</summary>
    internal const int FewestChapters = 3;

    internal const string StartingSoon = "Starting soon";

    internal const string ResultsLead = "Race results: ";

    /// <summary>
    /// The chapter lines, one per line, or empty when YouTube's rules can't
    /// be met. Races before 0:00 (a race already running when the video
    /// started) open at 0:00 in place of "Starting soon". When two races are
    /// under ten seconds apart, the earlier one is kept and the later dropped.
    /// </summary>
    internal static IReadOnlyList<string> Lines(
        IEnumerable<ChapterRace> races, DateTime actualStartUtc, TimeSpan leadIn)
    {
        var points = new List<(TimeSpan At, string Title)>();

        foreach (var race in races.OrderBy(r => r.GreenFlagUtc))
        {
            var title = Clean(race.Title);

            if (title.Length == 0)
            {
                continue;
            }

            var at = race.GreenFlagUtc - leadIn - actualStartUtc;
            at = at < TimeSpan.Zero ? TimeSpan.Zero : TimeSpan.FromSeconds(Math.Floor(at.TotalSeconds));

            if (points.Count == 0)
            {
                if (at < ShortestChapter)
                {
                    // Too close to 0:00 for a Starting soon chapter of its own:
                    // the race itself is the opening chapter.
                    points.Add((TimeSpan.Zero, title));
                    continue;
                }

                points.Add((TimeSpan.Zero, StartingSoon));
            }
            else if (at == TimeSpan.Zero && points.Count == 1)
            {
                // Two races both under way before the video began: the later
                // one is what's on screen at 0:00.
                points[0] = (TimeSpan.Zero, title);
                continue;
            }

            if (at - points[^1].At < ShortestChapter)
            {
                continue;
            }

            points.Add((at, title));
        }

        if (points.Count < FewestChapters)
        {
            return Array.Empty<string>();
        }

        var hours = points[^1].At >= TimeSpan.FromHours(1);
        return points.Select(p => $"{Stamp(p.At, hours)} {p.Title}").ToList();
    }

    /// <summary>
    /// The whole block for the description: the chapter lines (if YouTube's
    /// rules allow any), then the club's results link. Empty when there is
    /// neither.
    /// </summary>
    internal static string Block(
        IEnumerable<ChapterRace> races, DateTime actualStartUtc, TimeSpan leadIn, string? resultsLink)
    {
        var text = new StringBuilder();

        foreach (var line in Lines(races, actualStartUtc, leadIn))
        {
            text.Append(line).Append('\n');
        }

        if (!string.IsNullOrWhiteSpace(resultsLink))
        {
            if (text.Length > 0)
            {
                text.Append('\n');
            }

            text.Append(ResultsLead).Append(resultsLink.Trim()).Append('\n');
        }

        return text.ToString().TrimEnd('\n');
    }

    /// <summary>
    /// The description with <paramref name="block"/> in it, replacing any
    /// block HeatCaller wrote before (from the first "0:00 " or "0:00:00 "
    /// line, or the results line, to the results line), so writing the chapters twice -
    /// a retry, a second Stop - never doubles them. The club's own words
    /// above the block are kept.
    /// </summary>
    internal static string MergeInto(string? existing, string block)
    {
        var lines = (existing ?? string.Empty).Replace("\r\n", "\n").Split('\n').ToList();
        // WHY (29 Nov 2026, bug hunt 25 #20): only "0:00 " was looked for. A
        // night whose last chapter is past the hour is stamped h:mm:ss on
        // every line (Lines), so its block opens "0:00:00 Starting soon",
        // which was never found: a second Stop took out the results line
        // only and wrote the whole list again under the first, and YouTube
        // then showed no chapters at all.
        var start = lines.FindIndex(l =>
            l.StartsWith("0:00 ", StringComparison.Ordinal) || l.StartsWith("0:00:00 ", StringComparison.Ordinal));
        var end = lines.FindLastIndex(l => l.StartsWith(ResultsLead, StringComparison.Ordinal));

        if (start < 0)
        {
            start = end;
        }

        if (start >= 0)
        {
            var last = end >= start ? end : lines.Count - 1;
            lines.RemoveRange(start, last - start + 1);
        }

        var kept = string.Join("\n", lines).Trim('\n', ' ');

        if (block.Length == 0)
        {
            return kept;
        }

        return kept.Length == 0 ? block : kept + "\n\n" + block;
    }

    /// <summary>The most a video's description may hold: 5,000 bytes of UTF-8, by YouTube's own rule.</summary>
    internal const int DescriptionLimit = 5000;

    /// <summary>The description to send, and how many of the night's chapter lines are in it.</summary>
    internal readonly record struct Fitted(string Description, int ChaptersKept, int ChaptersAll)
    {
        public bool Trimmed => ChaptersKept < ChaptersAll;
    }

    /// <summary>True when YouTube would take this as a description (DescriptionLimit).</summary>
    internal static bool FitsDescription(string description, int limit = DescriptionLimit) =>
        Encoding.UTF8.GetByteCount(description) <= limit;

    /// <summary>
    /// MergeInto, kept within YouTube's description limit. When the whole
    /// block doesn't fit, chapters are taken off the end until it does: the
    /// list still starts at 0:00 and stays in order. Fewer than three is no
    /// list (YouTube shows none), so then only the results line goes in, or
    /// nothing of HeatCaller's. Pure.
    /// WHY (30 Nov 2026, bug hunt 27 L17): nothing kept the description
    /// within 5,000. A 150-race meeting's chapters were refused by YouTube
    /// and the page said "YouTube said no. Paste tonight's link by hand...",
    /// which was the wrong advice: the link was fine, the list was too long.
    /// </summary>
    internal static Fitted MergeWithin(string? existing, string block, int limit = DescriptionLimit)
    {
        var lines = block.Split('\n');
        var chapters = lines.Where(l => l.Length > 0 && !l.StartsWith(ResultsLead, StringComparison.Ordinal)).ToList();
        var results = lines.FirstOrDefault(l => l.StartsWith(ResultsLead, StringComparison.Ordinal));

        var whole = MergeInto(existing, block);

        if (FitsDescription(whole, limit))
        {
            return new(whole, chapters.Count, chapters.Count);
        }

        for (var keep = chapters.Count - 1; keep >= FewestChapters; keep--)
        {
            var merged = MergeInto(existing, BlockOf(chapters.Take(keep), results));

            if (FitsDescription(merged, limit))
            {
                return new(merged, keep, chapters.Count);
            }
        }

        var resultsOnly = MergeInto(existing, results ?? string.Empty);
        return FitsDescription(resultsOnly, limit) || results is null
            ? new(resultsOnly, 0, chapters.Count)
            : new(MergeInto(existing, string.Empty), 0, chapters.Count);
    }

    // The same shape as Block: the chapter lines, a blank line, the results line.
    private static string BlockOf(IEnumerable<string> chapters, string? results)
    {
        var text = string.Join("\n", chapters);
        return results is null ? text : text.Length == 0 ? results : text + "\n\n" + results;
    }

    /// <summary>m:ss, or h:mm:ss when the list runs past an hour (every line the same, as YouTube likes).</summary>
    internal static string Stamp(TimeSpan at, bool hours) => hours
        ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", (int)at.TotalHours, at.Minutes, at.Seconds)
        : string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", (int)at.TotalMinutes, at.Seconds);

    // One line each, and no angle brackets: YouTube refuses a description
    // with < or > in it.
    private static string Clean(string? title) =>
        (title ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Replace("<", string.Empty).Replace(">", string.Empty).Trim();
}
