namespace HeatCaller;

/// <summary>
/// OPEN IN YOUTUBE AT THIS RACE (28 Nov 2026, stream setup plan S4.3,
/// decision 5; Asher: "show it").
///
/// WHY: when YouTube wouldn't let tonight's video play on other sites, the
/// relay dropped it and drivers' phones showed nothing at all, not even a
/// link. A link is only fair when the video is known to play on YouTube
/// itself: oEmbed's refusal can't tell embedding off from Private, and a
/// Private video's link opens a dead page. Signed in to YouTube (Tier 2),
/// the laptop asks YouTube's videos.list, which says both: a video that is
/// Unlisted or Public with embedding off is marked on its pieces
/// (StreamTonight.Piece.WatchOnYouTube), and the relay then gives phones
/// "Open in YouTube at this race". Without the sign-in (Tier 1) nothing is
/// marked, and the Stream page's words say to turn on Allow embedding.
/// Pure rules, plus one pass the Stream page's watch runs.
/// </summary>
internal static class StreamOpenOnYouTube
{
    /// <summary>How often one refused video is asked about again: 1 unit of the day's 10,000 each time.</summary>
    public static readonly TimeSpan AskEvery = TimeSpan.FromMinutes(5);

    /// <summary>Whether YouTube's own answer says the video plays on YouTube's site but not on others.</summary>
    public static bool PlaysOnlyOnYouTube(YouTubeVideoStatus? status) =>
        status is { Embeddable: false } && status.PrivacyStatus is "unlisted" or "public";

    /// <summary>
    /// What one pass does with each of tonight's videos: ask YouTube (refused,
    /// and not asked in the last five minutes), clear the mark without asking
    /// (it plays on other sites now), or leave it. Test pieces never reach a
    /// driver, so they're never asked about.
    /// </summary>
    public static IReadOnlyList<(string VideoId, Step Step)> Plan(
        IEnumerable<StreamTonight.Piece> pieces,
        Func<string, StreamChain.VideoCheck> check,
        IReadOnlyDictionary<string, DateTime> askedUtc,
        DateTime nowUtc)
    {
        var plan = new List<(string, Step)>();

        foreach (var id in pieces.Where(p => !p.Test && p.VideoId.Length > 0).Select(p => p.VideoId).Distinct(StringComparer.Ordinal))
        {
            var said = check(id);

            if (said == StreamChain.VideoCheck.Playable)
            {
                plan.Add((id, Step.Clear));
            }
            else if (said == StreamChain.VideoCheck.Refused
                     && (!askedUtc.TryGetValue(id, out var at) || nowUtc - at >= AskEvery || at > nowUtc))
            {
                plan.Add((id, Step.Ask));
            }
        }

        return plan;
    }

    public enum Step { Ask, Clear }

    /// <summary>
    /// One pass: asks YouTube about each refused video that is due and marks
    /// or clears its pieces. A call that fails leaves the mark as it was; the
    /// next pass asks again. Returns how many videos YouTube was asked about.
    /// </summary>
    public static async Task<int> CheckAsync(
        YouTubeLive api,
        StreamTonight tonight,
        Func<string, StreamChain.VideoCheck> check,
        Dictionary<string, DateTime> askedUtc,
        DateTime nowUtc,
        CancellationToken ct)
    {
        var asked = 0;

        foreach (var (id, step) in Plan(tonight.Pieces, check, askedUtc, nowUtc))
        {
            if (step == Step.Clear)
            {
                tonight.SetWatchOnYouTube(id, false);
                continue;
            }

            askedUtc[id] = nowUtc;
            asked++;
            YouTubeVideoStatus? status;

            try
            {
                status = await api.GetVideoStatusAsync(id, ct).ConfigureAwait(false);
            }
            catch (YouTubeException)
            {
                continue;
            }

            tonight.SetWatchOnYouTube(id, PlaysOnlyOnYouTube(status));
        }

        return asked;
    }
}
