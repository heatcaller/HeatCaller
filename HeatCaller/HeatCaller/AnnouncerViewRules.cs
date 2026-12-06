using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace HeatCaller;

/// <summary>
/// What the Announcer screen says, worked out with no window: the state word,
/// what is on deck, the running order, the next grid, the spotlight, the
/// talking points and the card's key. The PC's Announcer window and the iPad's
/// page (WebServerService.Announcer) both draw what these make.
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher, iPad Announcer plan section 3): these lived inside
/// AnnouncerControl's refresh, written straight into its labels, so they
/// could only be checked with a form and only ran while the window was open.
/// Lifted out word for word, so the PC screen's look does not change, and the
/// iPad reads the same words. The clock is NowClock's (6 Dec 2026), which the
/// plan called Left.
/// </remarks>
internal static class AnnouncerViewRules
{
    /// <summary>A gap this close to the car ahead, on the same lap, is a battle on the iPad (bold, with a bracket).</summary>
    public const long BattleMs = 1000;

    /// <summary>Over this many cars the iPad's rows tighten (full heats, U5).</summary>
    public const int TightRowsOver = 8;

    /// <summary>The talking points the iPad shows large, newest first (A9).</summary>
    public const int NewestPoints = 3;

    /// <summary>The words the spotlight says for a driver with nothing to say yet.</summary>
    public const string NoSpotlight = "No data for this driver yet.";

    /// <summary>"GREEN FLAG", "COUNTDOWN", "WARM-UP" - the state at the top of the screen, as RefreshLive always wrote it.</summary>
    public static string StateWord(RaceState state, FlagState flag, bool warmingUp) =>
        // A warm-up first: it runs between races, and IDLE or FINISHED would
        // hide that cars are on track (14 Nov 2026).
        warmingUp ? "WARM-UP" : state switch
        {
            RaceState.Racing => FlagText.Shouted(flag),
            RaceState.Countdown => "COUNTDOWN",
            RaceState.Staging => "STAGING",
            RaceState.Finished => "FINISHED",
            _ => "IDLE",
        };

    /// <summary>The state's color, by name: the PC's label color as a page's CSS variable picks it.</summary>
    public static string StateTone(FlagState flag) => flag switch
    {
        FlagState.Green => "good",
        FlagState.Yellow => "accent",
        FlagState.Red => "bad",
        FlagState.WarmUp => "warm",
        _ => "muted",
    };

    /// <summary>"ON DECK:  7:30 PM  Stock Buggy  Heat 2", or empty when nothing is left to run.</summary>
    /// <param name="shownTime">The race's time in the club's clock (DayScheduleControl.ShownTime), or null with nothing on deck.</param>
    public static string OnDeck(string? shownTime, string? className, string? description) =>
        shownTime is null
            ? string.Empty
            : $"ON DECK:  {shownTime}  {className}  {description}".TrimEnd();

    /// <summary>
    /// Between races: nothing staged, counting down or racing, and no warm-up
    /// on. The running order becomes the next grid then (A8), and Ask by
    /// typing opens (A5).
    /// </summary>
    public static bool BetweenRaces(RaceState state, bool warmingUp) =>
        !warmingUp && state is RaceState.Idle or RaceState.Finished;

    /// <summary>The gap as the iPad shows it: "1 lap" rather than "+1L", which is harder to read from a stand (A2).</summary>
    public static string TabletGap(RaceGap gap) =>
        gap.LapsDown > 0 ? (gap.LapsDown == 1 ? "1 lap" : $"{gap.LapsDown} laps")
        : RaceGaps.Format(gap);

    /// <summary>Whether a gap to the car ahead is a battle the iPad marks: the same lap, a second or less.</summary>
    public static bool IsBattle(RaceGap toCarAhead) =>
        toCarAhead is { LapsDown: 0, GapMs: { } ms } && ms <= BattleMs;

    /// <summary>Whether the iPad tightens its rows: a full heat (U5).</summary>
    public static bool TightRows(int cars) => cars > TightRowsOver;

    /// <summary>
    /// The running order, as both screens show it. The leader's gap is "-";
    /// every other car's is to the leader, as the PC's grid always had it.
    /// </summary>
    /// <param name="ordered">The standings in order (RaceTiming.GetOrderedStandings).</param>
    /// <param name="nameOf">The driver's name, or null when nobody has named the car.</param>
    /// <param name="idOf">The row's opaque id.</param>
    /// <param name="colorsOf">The car's livery colors as #RRGGBB, or none.</param>
    /// <param name="fastestTransponder">Who holds the race's fastest lap, or null.</param>
    public static IReadOnlyList<AnnouncerRow> OrderRows(
        IReadOnlyList<RacerStanding> ordered, Func<string, string?> nameOf, Func<string, string> idOf,
        Func<string, IReadOnlyList<string>> colorsOf, string? fastestTransponder)
    {
        var rows = new List<AnnouncerRow>(ordered.Count);

        for (var i = 0; i < ordered.Count; i++)
        {
            var s = ordered[i];
            var toLeader = i == 0 ? default : RaceGaps.Between(s, ordered[0]);

            rows.Add(new AnnouncerRow(
                idOf(s.TransponderId),
                i + 1,
                SafeName(nameOf(s.TransponderId), i + 1),
                s.Laps,
                i == 0 ? "-" : RaceGaps.Format(toLeader),
                i == 0 ? "-" : TabletGap(toLeader),
                LastLap(s),
                !string.IsNullOrWhiteSpace(fastestTransponder)
                    && string.Equals(s.TransponderId, fastestTransponder, StringComparison.OrdinalIgnoreCase),
                colorsOf(s.TransponderId),
                i > 0 && IsBattle(RaceGaps.Between(s, ordered[i - 1]))));
        }

        return rows;
    }

    /// <summary>The last lap as the order writes it: "12.345", or "-" before one.</summary>
    public static string LastLap(RacerStanding s) =>
        s.LapTimesMs.Count > 0 ? $"{s.LapTimesMs[^1] / 1000.0:0.000}" : "-";

    /// <summary>
    /// A name that may go to the iPad: the driver's, or "Car 3" for a car
    /// nobody has named. The PC's own grid shows the transponder there, as it
    /// always has; the iPad never does (section 5: rows carry opaque ids,
    /// never transponders, for the reason AddIdsAndGrid gives).
    /// </summary>
    public static string SafeName(string? name, int place) =>
        string.IsNullOrWhiteSpace(name) ? $"Car {place}" : name.Trim();

    /// <summary>
    /// The next heat's drivers in grid order, with their colors, and the
    /// heat's marshals ("Sam - Corner 2"), for between races (A8). Titled
    /// "Next: Heat 5".
    /// </summary>
    /// <param name="marshals">The heat's marshal corners: who, and which post.</param>
    public static (string Title, IReadOnlyList<AnnouncerGridRow> Rows, IReadOnlyList<string> Marshals) NextGrid(
        UpcomingRace? race, Func<string, string?> nameOf, Func<string, string> idOf,
        Func<string, IReadOnlyList<string>> colorsOf, IEnumerable<(string Transponder, string Post)> marshals)
    {
        if (race is null)
        {
            return (string.Empty, Array.Empty<AnnouncerGridRow>(), Array.Empty<string>());
        }

        var rows = race.Grid
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select((t, i) => new AnnouncerGridRow(idOf(t), i + 1, SafeName(nameOf(t), i + 1), colorsOf(t)))
            .ToList();

        var marshalWords = marshals
            .Where(m => !string.IsNullOrWhiteSpace(m.Transponder))
            .Select(m => (Name: nameOf(m.Transponder), m.Post))
            .Where(m => !string.IsNullOrWhiteSpace(m.Name))
            .Select(m => string.IsNullOrWhiteSpace(m.Post) ? m.Name!.Trim() : $"{m.Name!.Trim()} - {m.Post.Trim()}")
            .ToList();

        return ($"Next: {race.Title}", rows, marshalWords);
    }

    /// <summary>
    /// The last race summary's card: its caption and its words, and whether
    /// it is a race summary at all (the last talking point stands in, muted,
    /// when there is none) - as RefreshLastSummary always worked it out.
    /// </summary>
    /// <param name="commentaryAvailable">Whether AI Commentary is on, for the words before there is a summary.</param>
    public static (string Caption, string Text, bool IsRace) Summary(string? summary, string? lastLine, string? lastKind, bool commentaryAvailable)
    {
        const string caption = "LAST RACE SUMMARY";
        var line = summary ?? lastLine;

        if (line is { Length: > 0 } shown)
        {
            return summary is { Length: > 0 }
                ? (caption, $"“{shown}”", true)
                : ($"LAST LINE ({lastKind?.ToUpperInvariant()})", $"“{shown}”", false);
        }

        return (caption, AnnouncerControl.NoSummaryText(commentaryAvailable), false);
    }

    /// <summary>
    /// A driver's spotlight lines, as the PC's spotlight always wrote them:
    /// where they are and their laps, their last three laps, their personal
    /// best on this layout against today's best, their car and class, and
    /// the club's note on them. Empty when there is nothing to say.
    /// </summary>
    /// <param name="standing">Their standing in the race on track, or null.</param>
    /// <param name="position">Their place in it.</param>
    /// <param name="bestBeforeMs">Their personal best before tonight on this layout, in ms, or 0 (PersonalBestBeforeTonight).</param>
    /// <param name="layoutName">The layout's name, or empty.</param>
    public static IReadOnlyList<string> SpotlightLines(RacerStanding? standing, int position, long bestBeforeMs,
        string? layoutName, string? carModel, string? className, string? notes)
    {
        var lines = new List<string>();

        if (standing is not null)
        {
            var s = standing;
            lines.Add($"P{position}   {Plural.Of(s.Laps, "lap")}"
                      + (s.FastestLapMs > 0 ? $"   best this race {s.FastestLapMs / 1000.0:0.000}s" : ""));

            if (s.LapTimesMs.Count >= 3)
            {
                var recent = s.LapTimesMs.TakeLast(3).ToList();
                lines.Add($"Last three: {string.Join(", ", recent.Select(l => $"{l / 1000.0:0.000}"))}");
            }
        }

        var onLayout = layoutName?.Trim() is { Length: > 0 } layout ? $" on {layout}" : string.Empty;

        if (bestBeforeMs > 0)
        {
            var delta = standing?.FastestLapMs > 0 ? standing.FastestLapMs - bestBeforeMs : 0;

            lines.Add(delta switch
            {
                < 0 => $"Personal best{onLayout} {bestBeforeMs / 1000.0:0.000}s - and they've just beaten it.",
                0 => $"Personal best{onLayout} {bestBeforeMs / 1000.0:0.000}s.",
                _ => $"Personal best{onLayout} {bestBeforeMs / 1000.0:0.000}s - running {delta / 1000.0:0.000}s off it today.",
            });
        }

        if (!string.IsNullOrWhiteSpace(carModel))
        {
            lines.Add($"Car: {carModel}" + (string.IsNullOrWhiteSpace(className) ? "" : $"   Class: {className}"));
        }

        if (!string.IsNullOrWhiteSpace(notes))
        {
            lines.Add($"Note: {notes.Replace('\r', ' ').Replace('\n', ' ')}");
        }

        return lines;
    }

    /// <summary>The spotlight's text from its lines: one per line, or "No data for this driver yet."</summary>
    public static string SpotlightText(IReadOnlyList<string> lines) =>
        lines.Count == 0 ? NoSpotlight : string.Join(Environment.NewLine, lines);

    /// <summary>
    /// Things worth mentioning right now, from the standings, as the PC's
    /// talking points always worked them out (GenerateObservations): a close
    /// fight for the lead, anyone lapped, the race's fastest lap, and close
    /// battles further down - six at most. Ghosts left out. Only while racing.
    /// </summary>
    public static IReadOnlyList<string> Observations(RaceState state, IReadOnlyList<RacerStanding> ordered,
        Func<string, string> nameOf, long fastestLapMs, string? fastestTransponder)
    {
        var points = new List<string>();

        if (state != RaceState.Racing || ordered.Count == 0)
        {
            return points;
        }

        if (ordered.Count >= 2 && RaceGaps.Between(ordered[1], ordered[0]) is { LapsDown: 0, GapMs: { } leadGapMs } && leadGapMs < 2000)
        {
            // To the thousandth, as the board's Gap to P1 shows it (1 Nov 2026).
            points.Add($"{nameOf(ordered[0].TransponderId)} leads {nameOf(ordered[1].TransponderId)} by only {leadGapMs / 1000.0:0.000}s");
        }

        if (ordered.Count >= 2 && RaceGaps.Between(ordered[^1], ordered[0]).LapsDown is var lapsDown and >= 1)
        {
            points.Add($"{nameOf(ordered[^1].TransponderId)} is {lapsDown} lap{(lapsDown == 1 ? "" : "s")} down");
        }

        if (fastestLapMs > 0 && !string.IsNullOrWhiteSpace(fastestTransponder) && !Ghosts.IsGhost(fastestTransponder))
        {
            points.Add($"Fastest lap: {nameOf(fastestTransponder)} at {fastestLapMs / 1000.0:0.000}s");
        }

        for (var i = 1; i < ordered.Count - 1 && points.Count < 6; i++)
        {
            if (RaceGaps.Between(ordered[i + 1], ordered[i]) is not { LapsDown: 0, GapMs: { } battleGapMs })
            {
                continue;
            }

            var gap = battleGapMs / 1000.0;
            if (gap < 1.0)
            {
                points.Add($"P{i + 1} battle: {nameOf(ordered[i].TransponderId)} and {nameOf(ordered[i + 1].TransponderId)} split by {gap:0.000}s");
            }
        }

        return points;
    }

    /// <summary>
    /// The talking points' rows as the PC's list shows them: the written
    /// suggestion first, quoted; then the facts worked out now, marked "*";
    /// then the feed of what was said, newest first.
    /// </summary>
    public static IReadOnlyList<string> TalkingPointRows(string? suggested, IReadOnlyList<string> observations, IReadOnlyList<string> feed)
    {
        var rows = new List<string>(observations.Count + feed.Count + 1);

        if (!string.IsNullOrWhiteSpace(suggested))
        {
            rows.Add($"“{suggested}”");
        }

        rows.AddRange(observations.Select(point => $"* {point}"));
        rows.AddRange(feed);
        return rows;
    }

    /// <summary>The separator between a feed line's time and its words ("7:42 PM   Mia takes the lead").</summary>
    public const string FeedSeparator = "   ";

    /// <summary>
    /// The talking points as the iPad reads them: each row split into its
    /// time and words, with whether HeatCaller said it to the room this race
    /// and it has not been corrected (<paramref name="correctable"/>).
    /// </summary>
    public static IReadOnlyList<AnnouncerPoint> Points(IReadOnlyList<string> rows, Func<string, bool> correctable) =>
        rows.Select(row =>
        {
            if (row.StartsWith('“'))
            {
                return new AnnouncerPoint(row, AnnouncerPointKind.Suggested, string.Empty, row.Trim('“', '”'), false);
            }

            if (row.StartsWith("* ", StringComparison.Ordinal))
            {
                return new AnnouncerPoint(row, AnnouncerPointKind.Observation, string.Empty, row[2..], false);
            }

            var at = row.IndexOf(FeedSeparator, StringComparison.Ordinal);
            var time = at >= 0 ? row[..at].Trim() : string.Empty;
            var text = at >= 0 ? row[(at + FeedSeparator.Length)..].Trim() : row.Trim();
            return new AnnouncerPoint(row, AnnouncerPointKind.Said, time, text, correctable(text));
        }).ToList();

    /// <summary>
    /// The key for the card showing: a short hash of its heading, its big
    /// line and the race it is in. Say It and Not Now from the iPad name the
    /// card they were pressed on, and the PC acts only if that is still the
    /// card showing (section 4). Two cards with the same words in different
    /// races have different keys. Never built from a nudge's own key, which
    /// carries the driver's transponder.
    /// </summary>
    public static string CardKey(string heading, string big, int race)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{race}\n{heading}\n{big}"));
        return Convert.ToHexString(hash, 0, 6).ToLowerInvariant();
    }

    /// <summary>A row's opaque id: twelve hex characters of HMAC under a key made fresh every run, so it says nothing about the transponder.</summary>
    public static string RowId(byte[] key, string transponder)
    {
        var hash = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes((transponder ?? string.Empty).Trim().ToUpperInvariant()));
        return Convert.ToHexString(hash, 0, 6).ToLowerInvariant();
    }

    /// <summary>
    /// Words for the iPad with any transponder in them taken out: a car
    /// nobody has named is said by its transponder in the PC's feed. Each
    /// whole-word match becomes "a car".
    /// </summary>
    public static string WithoutTransponders(string text, IEnumerable<string> transponders)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        foreach (var t in transponders)
        {
            var trimmed = t?.Trim();

            if (string.IsNullOrEmpty(trimmed) || !text.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            text = Regex.Replace(text, $@"(?<![A-Za-z0-9]){Regex.Escape(trimmed)}(?![A-Za-z0-9])", "a car", RegexOptions.IgnoreCase);
        }

        return text;
    }

    /// <summary>
    /// A status chip for the iPad's foot bar, only when it needs looking at
    /// (amber, or off): a green "Mic" doesn't help anybody call a race (A11).
    /// Null when the part isn't there at all or is fine.
    /// </summary>
    public static AnnouncerChip? Chip(string word, ChipStatus status, bool present) =>
        !present || status.Level == ChipLevel.Fine ? null : new AnnouncerChip(word, status.Level == ChipLevel.Off);

    /// <summary>A car's livery colors as a screen draws them, #RRGGBB, main color first.</summary>
    public static IReadOnlyList<string> LiveryHex(IEnumerable<string?>? colours) =>
        CarLivery.CleanColours(colours).Select(name => CarLivery.Colour(name)!.Hex).ToList();

    /// <summary>How much of a card's shelf life is left, 1 to 0, for the bar under the banner.</summary>
    public static double Fresh(DateTime madeUtc, TimeSpan shelfLife, DateTime nowUtc) =>
        shelfLife <= TimeSpan.Zero ? 0 : Math.Clamp(1 - (nowUtc - madeUtc) / shelfLife, 0, 1);
}
