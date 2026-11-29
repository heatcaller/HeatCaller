using System.Diagnostics;

namespace HeatCaller;

/// <summary>
/// THE UPLOAD SPEED, MEASURED (29 Nov 2026, Asher: "Add the auto speed
/// check"; plans/one-click-stream-plan.md NE3). Before, the stream's quality
/// came from an upload speed a person had to measure elsewhere and type on
/// the OBS card; left at 0, Go live streamed at 720p30 whatever the venue
/// had. Now Go live (and Set up OBS) measure it by sending throwaway data to
/// Cloudflare's speed test, about ten seconds, and keep the answer.
///
/// Only made-up bytes are sent: nothing about the club, the night or the
/// laptop. A speed a person typed is never overwritten; a measured one is
/// measured again after <see cref="StaleAfter"/>, since that's usually a
/// different night and maybe a different venue.
/// </summary>
internal static class UploadCheck
{
    /// <summary>Cloudflare's own speed-test upload address: it takes a POST and throws it away.</summary>
    public const string ProbeUrl = "https://speed.cloudflare.com/__up";

    /// <summary>The first send: small, to open the connection (its time isn't counted).</summary>
    public const long FirstBytes = 256 * 1024;

    /// <summary>No single send is bigger than this.</summary>
    public const long MostBytes = 8L * 1024 * 1024;

    /// <summary>Sends stop once they've taken this long in all.</summary>
    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(8);

    /// <summary>A send under this long is too quick to time well, so the next is twice the size.</summary>
    public static readonly TimeSpan GrowUnder = TimeSpan.FromSeconds(1.5);

    /// <summary>The most sends.</summary>
    public const int MostSends = 10;

    /// <summary>A measured speed is measured again after this.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromHours(8);

    /// <summary>One timed send.</summary>
    public readonly record struct Sample(long Bytes, TimeSpan Took);

    /// <summary>Megabits a second for one send.</summary>
    public static double Mbps(Sample s) =>
        s.Took > TimeSpan.Zero ? s.Bytes * 8.0 / s.Took.TotalSeconds / 1_000_000 : 0;

    /// <summary>
    /// How big the next send is, or 0 to stop: the first is small; then twice
    /// the last while sends are quick; stopped by the time budget or the count.
    /// </summary>
    public static long NextBytes(IReadOnlyList<Sample> sent)
    {
        if (sent.Count == 0)
        {
            return FirstBytes;
        }

        var spent = TimeSpan.FromTicks(sent.Sum(s => s.Took.Ticks));

        if (sent.Count >= MostSends || spent >= Budget)
        {
            return 0;
        }

        var last = sent[^1];
        return last.Took < GrowUnder ? Math.Min(MostBytes, last.Bytes * 2) : last.Bytes;
    }

    /// <summary>
    /// The upload in Mbps, or null when there's too little to go on: the
    /// middle of the timed sends after the first (which also opens the
    /// connection), counting only sends of a second or more when there are
    /// two such - a quick send is mostly the trip there and back. Rounded
    /// down to a tenth.
    /// </summary>
    public static double? Estimate(IReadOnlyList<Sample> sent)
    {
        var timed = sent.Skip(1).Where(s => s.Bytes > 0 && s.Took > TimeSpan.Zero).ToList();
        var long1 = timed.Where(s => s.Took >= TimeSpan.FromSeconds(1)).ToList();

        if (long1.Count >= 2)
        {
            timed = long1;
        }

        if (timed.Count < 2)
        {
            return null;
        }

        var speeds = timed.Select(Mbps).OrderBy(m => m).ToList();
        var middle = speeds.Count % 2 == 1
            ? speeds[speeds.Count / 2]
            : (speeds[speeds.Count / 2 - 1] + speeds[speeds.Count / 2]) / 2;
        return Math.Floor(middle * 10) / 10;
    }

    /// <summary>
    /// Measure before setting up OBS? Not when a quality is picked by name
    /// (the speed isn't used), not when a person typed the speed, and not when
    /// it was measured within <see cref="StaleAfter"/>.
    /// </summary>
    public static bool Needed(string? pickedQualityName, double uploadMbps, DateTime? measuredUtc, DateTime nowUtc)
    {
        if (StreamWiring.QualityFor(pickedQualityName, 0, gpuEncoder: false) is not null)
        {
            return false;
        }

        if (uploadMbps <= 0)
        {
            return true;
        }

        return measuredUtc is { } at && nowUtc - at >= StaleAfter;
    }

    /// <summary>What the Going live card says while it measures.</summary>
    public const string MeasuringWords = "Measuring the upload speed (about ten seconds)...";

    /// <summary>
    /// What it says after. WHY (29 Nov 2026, Asher tried Measure): 39.4 Mbps
    /// "streaming at 720p30" read as a mistake - Quality: had 720p30 picked,
    /// which wins over the speed, and nothing said so.
    /// </summary>
    public static string Words(double? mbps, StreamQualityChoice? quality, bool pickedByName = false) => mbps switch
    {
        null => "The upload speed couldn't be measured.",
        _ when quality is null => $"Upload measured at {mbps:0.#} Mbps.",
        _ when pickedByName && StreamQuality.For(mbps!.Value, false).Name != quality.Name => $"Upload measured at {mbps:0.#} Mbps. Quality: is set to {quality.Name}, so that's what streams; set it to From the upload speed to stream at {StreamQuality.For(mbps!.Value, false).Name}.",
        _ => $"Upload measured at {mbps:0.#} Mbps: streaming at {quality.Name}." + (quality.TooSlow ? " That's slow for a steady stream; a cable or a stronger Wi-Fi spot would help." : string.Empty),
    };

    /// <summary>
    /// Measures, by <paramref name="send"/> (which sends that many bytes and
    /// says how long it took, or null when it failed). Never throws for a
    /// failed send; the caller's cancel still cancels.
    /// </summary>
    public static async Task<double?> MeasureAsync(Func<long, CancellationToken, Task<TimeSpan?>> send, CancellationToken token)
    {
        var sent = new List<Sample>();

        while (NextBytes(sent) is var bytes and > 0)
        {
            token.ThrowIfCancellationRequested();

            if (await send(bytes, token) is not { } took)
            {
                break;
            }

            sent.Add(new Sample(bytes, took));
        }

        return Estimate(sent);
    }

    /// <summary>One real send to <see cref="ProbeUrl"/> of made-up bytes, timed; null when it failed.</summary>
    public static async Task<TimeSpan?> SendAsync(HttpClient http, long bytes, CancellationToken token)
    {
        try
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
            wait.CancelAfter(TimeSpan.FromSeconds(20));
            var junk = new byte[bytes];
            Random.Shared.NextBytes(junk);
            using var body = new ByteArrayContent(junk);
            body.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            var clock = Stopwatch.StartNew();
            using var answer = await http.PostAsync(ProbeUrl, body, wait.Token);
            clock.Stop();
            return answer.IsSuccessStatusCode ? clock.Elapsed : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !token.IsCancellationRequested)
        {
            return null;
        }
    }
}
