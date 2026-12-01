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
    /// <summary>What the strip shows: its light (red or amber), its words, and the link it is about (null when not known).</summary>
    public sealed record Alert(StreamChain.Light Light, string Words, StreamChain.LinkId? Link = null);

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
    /// <param name="dismissed">The problem the director dismissed, still the same problem (KeepDismissed); null for none.</param>
    public static Alert? For(IReadOnlyList<StreamChain.Status> chain, bool videoOn, bool live, bool wentLiveThisRun, bool onStreamPage,
        IReadOnlyDictionary<StreamChain.LinkId, string>? seenAtGoingLive = null, Alert? dismissed = null)
    {
        if (!videoOn || onStreamPage || chain.Count == 0)
        {
            return null;
        }

        // WHY (30 Nov 2026, bug hunt 27 L7): the dismissed light is left out
        // here, before the worst is picked, so a worse problem on another
        // link coming and going no longer ends the dismiss. Before, the strip
        // compared only the one worst light with the dismissed one, so any
        // other light taking the strip for a moment brought the dismissed
        // problem straight back once it went.
        var mayShow = MayShow(chain, live, wentLiveThisRun, seenAtGoingLive).Where(s => !SameProblem(s, dismissed)).ToList();
        var shows = mayShow.Count > 0;
        var worst = shows ? StreamChain.Worst(mayShow) : chain[0];

        // WHY (30 Nov 2026, bug hunt 26, merged with the camera watch): the
        // strip is only touched when what it says changes, but an amber
        // Drivers' phones light carries "checked 20 s ago", so its words
        // changed every second and the strip's text and tooltip were set
        // again every second for as long as it showed. The part that counts
        // is left out here, as on the Stream page (bug hunt 26 #31); the
        // Stream page's own row still has it.
        return shows ? new Alert(worst.Light, StripWords(worst), worst.Link) : null;
    }

    /// <summary>The lights the strip may show, the Stream page or not: a red once the stream has been live, an amber new since going live.</summary>
    private static IEnumerable<StreamChain.Status> MayShow(IReadOnlyList<StreamChain.Status> chain, bool live, bool wentLiveThisRun,
        IReadOnlyDictionary<StreamChain.LinkId, string>? seenAtGoingLive) =>
        chain.Where(s => s.Light == StreamChain.Light.Red ? live || wentLiveThisRun
            : s.Light == StreamChain.Light.Amber && live && !SeenBefore(s, seenAtGoingLive));

    /// <summary>What the strip says for a light.</summary>
    private static string StripWords(StreamChain.Status light) => $"Stream · {light.Name}: {StreamChain.SteadyWords(light.Words)}";

    /// <summary>Whole numbers in a light's words: "31", "2.5", "3,000", "8:15".</summary>
    private static readonly System.Text.RegularExpressions.Regex Numbers =
        new(@"\d+(?:[.,:]\d+)*", System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Words with every number taken out, so a count that ticks is still the same problem.</summary>
    internal static string WithoutNumbers(string words) => Numbers.Replace(words, "#");

    /// <summary>
    /// Whether a light now is the problem the director dismissed: the same
    /// link, the same light, and the same words once numbers are taken out.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 27 L8): Dismiss compared the strip's exact
    /// words, and some lights carry a number that changes every second or
    /// so: "no sound for 31 seconds", "skipped 2.5% of frames", "posts take
    /// 4 s". So "The stream has had no sound for 31 seconds while racing"
    /// came back a second after Dismiss as "32 seconds", and flashed the
    /// taskbar again. The numbers are taken out of all the words rather
    /// than a list of lights, so words that come from elsewhere (YouTube's
    /// own) are covered too. The light stays in: the same camera words go
    /// from amber to red once a race is on air, and that shows again. A
    /// different problem on the same link has other words, and shows.
    /// </remarks>
    internal static bool SameProblem(StreamChain.Status light, Alert? dismissed) =>
        dismissed is not null
        && (dismissed.Link is not { } link || link == light.Link)
        && light.Light == dismissed.Light
        && WithoutNumbers(StripWords(light)) == WithoutNumbers(dismissed.Words);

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
    /// The strip the director dismissed, kept while that light is still the
    /// same problem (SameProblem) and the strip could still show it; null
    /// once the problem changes or clears.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, Asher: "add a button to dismiss the banner on race
    /// control"): the strip could only go by fixing the problem, so one the
    /// director had seen and chose to leave (a camera being swapped, a stream
    /// stopped on purpose) sat across Race Control until it cleared. Dismiss
    /// hides that one problem only: a different problem, a change of light,
    /// or the same problem back after it cleared, shows again, so a dismiss
    /// never hides something new.
    /// WHY (30 Nov 2026, bug hunt 27 L7): the dismiss was kept only while the
    /// strip showed that very problem, and the strip never shows on the
    /// Stream page. So opening Stream (or pressing Open Stream) to look at
    /// the problem forgot the dismiss, and coming back put the same strip up
    /// again, flashing the taskbar if it was red. This asks the lights
    /// themselves, the Stream page or not: the dismiss ends only when the
    /// problem changes, or clears for real (the light stops being red or
    /// amber, or an amber once the stream is no longer live), or race video
    /// is turned off. A red that stays after the stream stops still shows
    /// on the strip, so its dismiss stays too: ending it there would undo a
    /// Dismiss pressed after the stream stopped.
    /// </remarks>
    public static Alert? KeepDismissed(IReadOnlyList<StreamChain.Status> chain, bool videoOn, bool live, bool wentLiveThisRun,
        IReadOnlyDictionary<StreamChain.LinkId, string>? seenAtGoingLive, Alert? dismissed) =>
        dismissed is not null && videoOn && MayShow(chain, live, wentLiveThisRun, seenAtGoingLive).Any(s => SameProblem(s, dismissed))
            ? dismissed
            : null;

    /// <summary>One tick of the strip: what it shows, the dismiss still kept, and whether it has just gone red (the taskbar flashes once then).</summary>
    public sealed record Tick(Alert? Shows, Alert? Dismissed, bool Flash);

    /// <summary>
    /// One tick of the strip, worked out from the lights, what it showed last
    /// tick (<paramref name="shown"/>) and the dismiss (<paramref name="dismissed"/>).
    /// The window keeps Shows and Dismissed and hands them back next tick.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 27 L7 and L8): the window worked out the
    /// strip, then the dismiss from the strip, so a strip hidden only because
    /// the Stream page was showing ended the dismiss. Here the dismiss is
    /// kept from the lights first, and only then is the strip hidden for the
    /// Stream page. A dismissed problem never shows, so it never flashes the
    /// taskbar a second time.
    /// </remarks>
    public static Tick Next(IReadOnlyList<StreamChain.Status> chain, bool videoOn, bool live, bool wentLiveThisRun, bool onStreamPage,
        IReadOnlyDictionary<StreamChain.LinkId, string>? seenAtGoingLive, Alert? shown, Alert? dismissed)
    {
        var kept = KeepDismissed(chain, videoOn, live, wentLiveThisRun, seenAtGoingLive, dismissed);
        var shows = For(chain, videoOn, live, wentLiveThisRun, onStreamPage, seenAtGoingLive, kept);
        return new Tick(shows, kept, JustWentRed(shown, shows));
    }

    /// <summary>
    /// Whether the stream has been live this run, for the strip's reds
    /// (<see cref="For"/>'s wentLiveThisRun), one tick on. And whether a
    /// Stop that went ahead is still waiting for OBS to stop sending.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 #P8): the window only ever set this, so
    /// after the director pressed Stop and then closed OBS, the red "Stream ·
    /// Camera and OBS: OBS isn't open..." covered Race Control on every page
    /// through the prizes until Dismiss. Now the director's own Stop clears
    /// it once OBS has stopped sending (OBS still sends through the Stop's
    /// own pause, so it can't be cleared at the press), and so does the 6am
    /// turn of the race night. A stream that dropped by itself keeps it:
    /// its reds are what the director has to see.
    /// </remarks>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 lookback): the Stop was kept as a plain
    /// yes/no that only OBS stopping used up. A Stop that went ahead with OBS
    /// still sending (Start and stop OBS's stream with Go live unticked, and
    /// OBS left running) kept it for good, so a later Go live, or the same
    /// stream hours on, that then dropped by itself lost its red strip. The
    /// Stop is kept as when it went ahead now, and lets go of the strip only
    /// if OBS stops sending within <see cref="StopLetsGoWithin"/> (time to
    /// press Stop Streaming in OBS when told to); the window also forgets it
    /// at every Go live.
    /// </remarks>
    /// <param name="wentLive">Last tick's answer.</param>
    /// <param name="streaming">OBS is sending now (<see cref="StreamingForTheStrip"/>).</param>
    /// <param name="stopWentAheadUtc">When the director's Stop went ahead, if OBS hasn't been seen to stop since.</param>
    /// <param name="newRaceNight">The race night (6am to 6am) has turned since the stream was last seen live.</param>
    /// <param name="nowUtc">Now.</param>
    public static (bool WentLive, DateTime? StopWentAheadUtc) WentLiveThisRun(bool wentLive, bool streaming, DateTime? stopWentAheadUtc, bool newRaceNight, DateTime nowUtc)
    {
        var stop = stopWentAheadUtc is { } at && nowUtc - at <= StopLetsGoWithin ? stopWentAheadUtc : null;

        if (streaming)
        {
            return (true, stop);
        }

        if (stop is not null || newRaceNight)
        {
            return (false, null);
        }

        return (wentLive, null);
    }

    /// <summary>How long after the director's Stop OBS may go on sending and its stop still count as the director's (bug hunt 29 lookback).</summary>
    public static readonly TimeSpan StopLetsGoWithin = TimeSpan.FromMinutes(5);

    /// <summary>How long after Test the stream ends OBS's sending is still taken for the test's (OBS's word that it stopped can be a moment late).</summary>
    public static readonly TimeSpan TestTail = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Whether OBS sending counts towards <see cref="WentLiveThisRun"/>:
    /// not while Test the stream runs, nor just after it.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 lookback): Test the stream starts OBS's
    /// stream itself and stops it again, and that counted as going live, so
    /// after a test that ended by itself the strip's reds stayed up on every
    /// page (OBS closed later: "Stream · Camera and OBS: OBS isn't open...").
    /// A test run over a stream already live leaves what it had: this only
    /// keeps the test from counting as going live.
    /// </remarks>
    public static bool StreamingForTheStrip(bool streaming, bool testRunning, DateTime? testEndedUtc, DateTime nowUtc) =>
        streaming && !testRunning && !(testEndedUtc is { } ended && nowUtc - ended < TestTail);

    /// <summary>Whether the strip has just gone red (it flashes the taskbar once then).</summary>
    public static bool JustWentRed(Alert? before, Alert? now) =>
        now?.Light == StreamChain.Light.Red && before?.Light != StreamChain.Light.Red;
}
