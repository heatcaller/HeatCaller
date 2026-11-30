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
    /// </summary>
    public static Alert? For(IReadOnlyList<StreamChain.Status> chain, bool videoOn, bool live, bool wentLiveThisRun, bool onStreamPage)
    {
        if (!videoOn || onStreamPage || chain.Count == 0)
        {
            return null;
        }

        var worst = StreamChain.Worst(chain);
        var shows = worst.Light == StreamChain.Light.Red ? live || wentLiveThisRun
            : worst.Light == StreamChain.Light.Amber && live;

        // WHY (30 Nov 2026, bug hunt 26, merged with the camera watch): the
        // strip is only touched when what it says changes, but an amber
        // Drivers' phones light carries "checked 20 s ago", so its words
        // changed every second and the strip's text and tooltip were set
        // again every second for as long as it showed. The part that counts
        // is left out here, as on the Stream page (bug hunt 26 #31); the
        // Stream page's own row still has it.
        return shows ? new Alert(worst.Light, $"Stream · {worst.Name}: {StreamChain.SteadyWords(worst.Words)}") : null;
    }

    /// <summary>Whether the strip has just gone red (it flashes the taskbar once then).</summary>
    public static bool JustWentRed(Alert? before, Alert? now) =>
        now?.Light == StreamChain.Light.Red && before?.Light != StreamChain.Light.Red;
}
