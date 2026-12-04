using System.Collections.Concurrent;

namespace HeatCaller;

/// <summary>
/// THE STREAM'S FLIGHT RECORDER (3 Dec 2026, plans/stream-reliability-plan.md
/// phase 0; Asher: "I can't get streaming working now. first it hanged on
/// setup on obs ... then on go live it hanged on youtube").
/// </summary>
/// <remarks>
/// WHY: that night's session log said only "The stream went live" and "The
/// stream stopped". Nothing said which button was pressed, which step of Go
/// live or Test the stream it was at, what it refused, or what YouTube
/// answered (the broadcast's lifecycle, the stream it was bound to, whether
/// YouTube was getting the picture). So the hang could not be explained
/// afterwards. Each of those now goes into the session log as a
/// "[stream]" line, and into Save Support Info with it.
///
/// A line is written only when what it says changed since the last line on
/// the same subject, so a broadcast asked about every few seconds writes
/// one line per change, not one per question. Stream keys are never written
/// whole (<see cref="MaskKey"/>).
/// </remarks>
internal static class StreamJournal
{
    private static readonly ConcurrentDictionary<string, string> Last = new(StringComparer.Ordinal);

    /// <summary>Where lines go: the session log. The tests swap it.</summary>
    internal static Action<string> Sink { get; set; } = SessionLog.Write;

    /// <summary>The prefix every line starts with, so a search finds the stream's whole story.</summary>
    internal const string Tag = "[stream]";

    /// <summary>Writes a line every time.</summary>
    public static void Note(string words)
    {
        if (string.IsNullOrWhiteSpace(words))
        {
            return;
        }

        try
        {
            Sink($"{Tag} {OneLine(words)}");
        }
        catch
        {
            // Logging must never be the thing that breaks the stream.
        }
    }

    /// <summary>Writes a line only when <paramref name="now"/> differs from the last one written about <paramref name="subject"/>.</summary>
    public static void Changed(string subject, string now, bool onlyIfSeen = false)
    {
        if (string.IsNullOrWhiteSpace(now))
        {
            return;
        }

        var line = OneLine(now);
        var seen = Last.TryGetValue(subject, out var was);

        if (seen && was == line)
        {
            return;
        }

        // WHY (3 Dec 2026, phase 0 lookback): the open-broadcasts list reads up
        // to 50 of the channel's broadcasts, old finished ones included, and
        // the first draft wrote a line for every one of them. A finished
        // broadcast this run never saw isn't news; one seen live and now over is.
        if (onlyIfSeen && !seen)
        {
            return;
        }

        Last[subject] = line;

        // Not a cache to grow all night: the subjects are a handful (a
        // broadcast, a stream, a step, the OBS key), but a new broadcast id
        // each Go live adds one, so a very long run is trimmed.
        if (Last.Count > 200)
        {
            Last.Clear();
            Last[subject] = line;
        }

        Note(line);
    }

    /// <summary>Forgets what was last said, so the next change is written again (the tests).</summary>
    internal static void Forget() => Last.Clear();

    /// <summary>A stream key as it may be written: its first four characters and its length, never the rest.</summary>
    public static string MaskKey(string? key) =>
        string.IsNullOrEmpty(key) ? "(none)"
        : key.Length <= 4 ? $"(****, {key.Length})"
        : $"({key[..4]}…, {key.Length})";

    /// <summary>What YouTube said about a broadcast, in one line.</summary>
    // WHY (3 Dec 2026, stream reliability final lookback): the times were HH:mm:ss
    // with no date, which a log read the next day can't place. The whole UTC time now.
    public static string BroadcastLine(YouTubeBroadcast b) =>
        $"YouTube broadcast {b.Id}: {Or(b.LifeCycleStatus, "no status")}, {Or(b.PrivacyStatus, "no privacy")}, "
        + (b.BoundStreamId.Length > 0 ? $"bound to stream {b.BoundStreamId}" : "bound to no stream")
        + (b.ActualStartUtc is { } s ? ", live since " + s.ToString("u", System.Globalization.CultureInfo.InvariantCulture) : string.Empty)
        + (b.ActualEndUtc is { } e ? ", ended " + e.ToString("u", System.Globalization.CultureInfo.InvariantCulture) : string.Empty)
        + ".";

    /// <summary>What YouTube said about a stream, in one line (its key masked).</summary>
    public static string StreamLine(YouTubeStream s) =>
        $"YouTube stream {s.Id}: {Or(s.StreamStatus, "no status")}, health {Or(s.HealthStatus, "unknown")}, key {MaskKey(s.StreamKey)}.";

    /// <summary>A YouTube call that failed.</summary>
    public static string RefusedLine(string call, YouTubeException ex) =>
        $"YouTube {call} failed: {ex.Reason}" + (ex.Status is { } code ? $" (HTTP {code})" : string.Empty) + (ex.TimedOut ? ", timed out" : string.Empty) + ".";

    /// <summary>A run step the page shows (Go live, Test the stream, Set up OBS, Fix all).</summary>
    public static string StepLine(StreamRun.Report report) =>
        (report.Id is { } step ? $"Step {step}: {report.State}" : $"Run {report.State}")
        + (report.Words is { Length: > 0 } words ? $" - {words}" : string.Empty) + ".";

    /// <summary>Whether the key in OBS is the club's, as Go live found it.</summary>
    public static string KeyCheckLine(bool obsStreaming, bool obsHere, bool? keyInObs, string clubKey, string step) =>
        $"Go live's OBS check: OBS {(obsStreaming ? "streaming" : "not streaming")}, {(obsHere ? "on this PC" : "on another PC")}, "
        + (keyInObs switch { true => "has the club's key", false => "has another key", _ => "key not read" })
        + $" (club's {MaskKey(clubKey)}); next: {step}.";

    /// <summary>OBS's link and output, in one line: only the facts that change rarely (not bytes or frames).</summary>
    public static string ObsLine(ObsStatus s) =>
        !s.Connected ? "OBS: not connected."
        : "OBS: connected, "
          + (!s.StreamKnown ? "stream not known yet" : s.Reconnecting ? "reconnecting to the stream server" : s.Streaming ? "streaming" : "not streaming")
          + (s.RecordKnown && s.Recording ? ", recording" : string.Empty) + ".";

    private static string Or(string value, string none) => value.Length > 0 ? value : none;

    private static string OneLine(string words) =>
        words.Replace("\r\n", " / ", StringComparison.Ordinal).Replace('\n', ' ').Replace('\r', ' ').Trim();
}
