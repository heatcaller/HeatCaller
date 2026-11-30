namespace HeatCaller;

/// <summary>
/// The stream strip across the top of the window, on every page (30 Nov 2026).
///
/// WHY (30 Nov 2026, Asher: "i yanked out the camera cord and the app didn't
/// say anything. it needs to be trustworthy. at every step on the chain it
/// should be monitoring for something to go wrong so that the race director
/// or whoever is on the stream can see it and fix it fast"): a stream problem
/// showed on the Stream page and in Race Control's STREAM block only, so on
/// any other page nobody saw it. Worked out here, away from the window, so
/// the rule is tested without one.
/// </summary>
public static class StreamAlert
{
    /// <summary>What the strip shows: its light (red or amber) and its words.</summary>
    public sealed record Alert(StreamChain.Light Light, string Words);

    /// <summary>
    /// The strip, or null for none. Never with race video off (a club that
    /// doesn't stream never sees it), nor on the Stream page itself (its own
    /// lights say it). While the stream is on, red or amber shows; before
    /// going live only red, and only once the stream has been live since
    /// HeatCaller opened - so setting up at home isn't nagged on every page.
    /// An amber that was already there at going live does not show.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, asked by Asher after bug hunt 26): every amber light
    /// showed while live. A club on default settings with OBS on this laptop
    /// has an amber Sound light for the whole stream ("OBS takes this
    /// laptop's whole sound"), so the strip was up on every page all night
    /// and stopped being noticed. A red still always shows. An amber shows
    /// only if it is new since going live: one that was already there, saying
    /// the same thing, when the stream went live
    /// (<paramref name="seenAtGoingLive"/>, kept by SeenAtGoingLive) is one
    /// the director has seen, and stays off the strip. The old rule also
    /// took the worst light of all six first, so with this rule alone a seen
    /// amber Sound would have hidden a new amber further down; the lights
    /// that may show are picked first, then the worst of those.
    /// </remarks>
    /// <param name="seenAtGoingLive">The amber lights seen at going live and what each said (SeenAtGoingLive); null for none.</param>
    public static Alert? For(IReadOnlyList<StreamChain.Status> chain, bool videoOn, bool live, bool wentLiveThisRun, bool onStreamPage,
        IReadOnlyDictionary<StreamChain.LinkId, string>? seenAtGoingLive = null)
    {
        if (!videoOn || onStreamPage || chain.Count == 0)
        {
            return null;
        }

        var mayShow = chain.Where(s => s.Light == StreamChain.Light.Red ? live || wentLiveThisRun
            : s.Light == StreamChain.Light.Amber && live && !SeenBefore(s, seenAtGoingLive)).ToList();
        var shows = mayShow.Count > 0;
        var worst = shows ? StreamChain.Worst(mayShow) : chain[0];

        // WHY (30 Nov 2026, bug hunt 26, merged with the camera watch): the
        // strip is only touched when what it says changes, but an amber
        // Drivers' phones light carries "checked 20 s ago", so its words
        // changed every second and the strip's text and tooltip were set
        // again every second for as long as it showed. The part that counts
        // is left out here, as on the Stream page (bug hunt 26 #31); the
        // Stream page's own row still has it.
        return shows ? new Alert(worst.Light, $"Stream · {worst.Name}: {StreamChain.SteadyWords(worst.Words)}") : null;
    }

    /// <summary>An amber light that was amber, saying the same thing, when the stream went live.</summary>
    private static bool SeenBefore(StreamChain.Status light, IReadOnlyDictionary<StreamChain.LinkId, string>? seenAtGoingLive) =>
        seenAtGoingLive is not null
        && seenAtGoingLive.TryGetValue(light.Link, out var said)
        && said == StreamChain.SteadyWords(light.Words);

    /// <summary>
    /// How long after the page first counts as live the stream is still
    /// "going live" for the strip: OBS starting to send, tonight's piece
    /// opening and YouTube going live land a few seconds apart, in either
    /// order, and some lights change their words between the two (the Sound
    /// light says "once the stream has stopped" only once OBS is sending).
    /// </summary>
    public static readonly TimeSpan GoingLiveTakes = TimeSpan.FromMinutes(1);

    /// <summary>Whether the stream, live since <paramref name="liveSinceUtc"/> (null: not live), is still going live.</summary>
    public static bool StillGoingLive(DateTime? liveSinceUtc, DateTime nowUtc) =>
        liveSinceUtc is { } since && nowUtc - since < GoingLiveTakes;

    /// <summary>
    /// The amber lights the director saw at going live, and what each said
    /// (without "checked 20 s ago": StreamChain.SteadyWords), worked out
    /// again on every reading of the lights. Pure: the window keeps what
    /// this returns and hands it back next time, and to For.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, asked by Asher after bug hunt 26): the strip showed
    /// every amber light while live, so a warning that was there before Go
    /// live was pressed stayed across every page all night. The rule, a
    /// light at a time (the six links of StreamChain):
    ///  - Not live: nothing is kept, so a later stream starts again.
    ///  - The first reading while live, and each one while the stream is
    ///    still going live (<paramref name="goingLive"/>, StillGoingLive):
    ///    every light that is amber now is taken as seen, with its words.
    ///    One reading alone was not enough: the page counts as live from
    ///    the moment OBS sends OR tonight's piece opens, whichever is
    ///    first, and the Sound light's words change when the other lands,
    ///    so the very warning this is for would have looked new a second
    ///    after going live.
    ///  - After that nothing is ever added. A light that stops being amber
    ///    (green, off or red) is forgotten, so amber again later is new.
    ///    While it stays amber its first words are kept: with other words
    ///    it is a different problem and shows; back to the first words it
    ///    is the one already seen. Dropping it on a change of words instead
    ///    would have put the default Sound warning on every page for the
    ///    rest of the night after one lost connection to OBS, which changes
    ///    that light's words for a few seconds and back.
    /// HeatCaller restarted in the middle of a stream has no "lights at
    /// going live". The first reading taken while already live, and the
    /// minute after it, is used instead: OBS is still connecting and being
    /// looked at then, so the lights are not yet what they were. The other
    /// choice, showing every amber after a restart, is the all-night strip
    /// again; the cost of this one is that an amber which began while
    /// HeatCaller was closed is not on the strip (it is still on the Stream
    /// page and in Race Control's STREAM block), and a red always shows.
    /// </remarks>
    /// <param name="seen">What this returned last time; null before the first reading.</param>
    /// <param name="chain">The lights now.</param>
    /// <param name="live">The page counts as live now (a piece of tonight's stream is open, or OBS is streaming).</param>
    /// <param name="goingLive">Live, and still within GoingLiveTakes of first counting as live.</param>
    public static IReadOnlyDictionary<StreamChain.LinkId, string>? SeenAtGoingLive(
        IReadOnlyDictionary<StreamChain.LinkId, string>? seen, IReadOnlyList<StreamChain.Status> chain, bool live, bool goingLive)
    {
        if (!live)
        {
            return null;
        }

        var amberNow = new Dictionary<StreamChain.LinkId, string>();

        foreach (var light in chain.Where(s => s.Light == StreamChain.Light.Amber))
        {
            amberNow[light.Link] = StreamChain.SteadyWords(light.Words);
        }

        if (seen is null || goingLive)
        {
            return amberNow;
        }

        var still = new Dictionary<StreamChain.LinkId, string>();

        foreach (var (link, said) in seen)
        {
            if (amberNow.ContainsKey(link))
            {
                still[link] = said;
            }
        }

        return still;
    }

    /// <summary>
    /// The strip the director dismissed, kept while the strip would still say
    /// exactly that; null once it says anything else or goes.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, Asher: "add a button to dismiss the banner on race
    /// control"): the strip could only go by fixing the problem, so one the
    /// director had seen and chose to leave (a camera being swapped, a stream
    /// stopped on purpose) sat across Race Control until it cleared. Dismiss
    /// hides that one problem only: a different problem, a change of light,
    /// or the same problem back after it cleared, shows again, so a dismiss
    /// never hides something new.
    /// </remarks>
    public static Alert? KeepDismissed(Alert? alert, Alert? dismissed) =>
        alert is not null && alert == dismissed ? dismissed : null;

    /// <summary>What the strip shows once a dismissed one (KeepDismissed) is taken off.</summary>
    public static Alert? Showing(Alert? alert, Alert? dismissed) =>
        alert is not null && alert == dismissed ? null : alert;

    /// <summary>Whether the strip has just gone red (it flashes the taskbar once then).</summary>
    public static bool JustWentRed(Alert? before, Alert? now) =>
        now?.Light == StreamChain.Light.Red && before?.Light != StreamChain.Light.Red;
}
