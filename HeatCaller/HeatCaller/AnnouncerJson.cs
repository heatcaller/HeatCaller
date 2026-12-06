using System.Text.Json;

namespace HeatCaller;

/// <summary>
/// The Announcer view as published for the iPad: the view, its JSON without
/// the clock, and a version that moves only when that JSON changes.
/// </summary>
/// <param name="Version">Moves on when anything but the clock and the card's bar changes. The page asks with the last one it drew.</param>
/// <param name="Body">The view's JSON, without the live part (AnnouncerJson.Body).</param>
internal sealed record AnnouncerPublished(int Version, string Body, AnnouncerView View)
{
    public static AnnouncerPublished Empty { get; } = new(0, AnnouncerJson.Body(AnnouncerView.Empty), AnnouncerView.Empty);
}

/// <summary>
/// The iPad Announcer's JSON (plans/announcer-tablet-plan.md, section 4):
/// GET /api/announcer answers the whole view with its version, or
/// {"same":true} when nothing changed since the version the page asked with.
/// Either way it carries the live part - the clock and the card's bar - which
/// changes every tick and so is kept out of the version.
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher, iPad Announcer plan step 3): the clock goes in
/// every answer, as the PC's words, rather than the page counting on its own:
/// the PC's clock stops under a red flag (RaceControlSession.ElapsedRaceTime),
/// and a page counting from the start would run ahead of it. At one ask every
/// half second, the iPad's clock moves as the PC's does. Pure.
/// </remarks>
internal static class AnnouncerJson
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>The view without the live part, for the version and the full answer.</summary>
    public static string Body(AnnouncerView view, AnnouncerTablet? tablet = null) => JsonSerializer.Serialize(new
    {
        state = view.State,
        tone = view.StateTone,
        onDeck = view.OnDeck,
        order = view.Order.Select(r => new
        {
            id = r.Id,
            place = r.Place,
            name = r.Name,
            laps = r.Laps,
            gap = r.TabletGap,
            last = r.Last,
            fastest = r.Fastest,
            colors = r.Colors,
            battle = r.Battle,
        }),
        tight = AnnouncerViewRules.TightRows(view.BetweenRaces && view.NextGrid.Count > 0 ? view.NextGrid.Count : view.Order.Count),
        between = view.BetweenRaces,
        next = view.NextTitle,
        grid = view.NextGrid.Select(g => new { id = g.Id, slot = g.Slot, name = g.Name, colors = g.Colors }),
        marshals = view.NextMarshals,
        points = view.Points.Select(p => new
        {
            kind = p.Kind switch
            {
                AnnouncerPointKind.Suggested => "suggested",
                AnnouncerPointKind.Observation => "fact",
                _ => "said",
            },
            time = p.Time,
            text = p.Text,
            heatCaller = p.HeatCaller,
        }),
        banner = view.Banner is { } b
            ? new
            {
                key = b.Key,
                heading = b.Heading,
                big = b.Big,
                small = b.Small,
                sayIt = b.CanSayIt,
                notNow = b.CanNotNow,
                quiet = b.Quiet,
                takenOver = b.TakenOver,
                quietText = b.QuietText,
                takeText = b.TakeText,
            }
            : null,
        summaryCaption = view.SummaryCaption,
        summary = view.Summary,
        summaryIsRace = view.SummaryIsRace,
        spotlights = view.Spotlights,
        chips = view.Chips.Select(c => new { text = c.Text, off = c.Off }),
        answer = view.Answer,
        room = view.RoomOn,
        askOpen = view.AskOpen,
        bringBack = view.CanBringBack,
        race = view.Race,
        tablet = tablet is null ? null : TabletJson(tablet),
    }, Options);

    /// <summary>The tablet's own settings as the page reads them (section 3a and 6a).</summary>
    private static object TabletJson(AnnouncerTablet tablet) => new
    {
        left = tablet.Arrangement.Left.Select(AnnouncerColumns.KeyOf),
        right = tablet.Arrangement.Right.Select(AnnouncerColumns.KeyOf),
        hidden = tablet.Arrangement.Hidden.Select(AnnouncerColumns.KeyOf),
        followsPc = tablet.FollowsPc,
        share = tablet.Share,
        textSize = tablet.TextSize,
        contrast = tablet.Contrast,
        look = tablet.Look,
    };

    /// <summary>What changes every tick: the clock's two lines and how much of the card's shelf life is left.</summary>
    public static string Live(AnnouncerView view) => JsonSerializer.Serialize(new
    {
        big = view.ClockBig,
        small = view.ClockSmall,
        fresh = Math.Round(view.BannerFresh, 2),
    }, Options);

    /// <summary>
    /// The answer to GET /api/announcer?v=<paramref name="askedVersion"/>:
    /// {"same":true,...} when the page already has this version, the whole
    /// view otherwise. A version the page can't have had (from before a
    /// restart, say) gets the whole view.
    /// </summary>
    public static string Answer(AnnouncerPublished published, int? askedVersion) =>
        askedVersion == published.Version
            ? "{\"same\":true,\"v\":" + published.Version + ",\"live\":" + Live(published.View) + "}"
            : "{\"v\":" + published.Version + ",\"live\":" + Live(published.View) + ",\"view\":" + published.Body + "}";
}
