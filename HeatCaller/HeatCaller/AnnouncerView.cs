namespace HeatCaller;

/// <summary>One car in the running order, as both Announcer screens draw it.</summary>
/// <param name="Id">An opaque id for the row (AnnouncerViewRules.RowId), never the transponder.</param>
/// <param name="Place">1 for the leader.</param>
/// <param name="Name">The driver's name, or "Car 3" on the iPad for a car nobody has named - never a transponder there.</param>
/// <param name="Laps">Laps done.</param>
/// <param name="Gap">The gap as the PC's grid writes it: "-", "+0.432", "+1L".</param>
/// <param name="TabletGap">The gap as the iPad writes it: "-", "+0.432", "1 lap".</param>
/// <param name="Last">The last lap, "12.345", or "-".</param>
/// <param name="Fastest">Whether this car holds the race's fastest lap.</param>
/// <param name="Colors">The car's livery colors, as #RRGGBB, main color first - or none.</param>
/// <param name="Battle">Within a second of the car ahead, on the same lap.</param>
internal sealed record AnnouncerRow(
    string Id, int Place, string Name, int Laps, string Gap, string TabletGap, string Last,
    bool Fastest, IReadOnlyList<string> Colors, bool Battle);

/// <summary>One driver on the next heat's grid, for between races.</summary>
internal sealed record AnnouncerGridRow(string Id, int Slot, string Name, IReadOnlyList<string> Colors);

/// <summary>What kind of talking point a row is: the written suggestion, a fact worked out now, or a line already said.</summary>
internal enum AnnouncerPointKind
{
    Suggested,
    Observation,
    Said,
}

/// <summary>One talking point.</summary>
/// <param name="Row">The row exactly as the PC's list shows it.</param>
/// <param name="Time">The time a said line went out ("7:42 PM"), or empty.</param>
/// <param name="Text">The words, without the time or the marks.</param>
/// <param name="HeatCaller">Whether HeatCaller said it to the room and Correction can take it now.</param>
internal sealed record AnnouncerPoint(string Row, AnnouncerPointKind Kind, string Time, string Text, bool HeatCaller);

/// <summary>The co-announcer's banner and the hands, as both screens show them.</summary>
/// <param name="Key">The card's key (AnnouncerViewRules.CardKey): what Say It and Not Now name.</param>
internal sealed record AnnouncerBanner(
    string Key, string Heading, string Big, string Small, bool CanSayIt, bool CanNotNow,
    bool Quiet, bool TakenOver, string QuietText, string TakeText);

/// <summary>A status chip that needs looking at (amber or off), for the iPad's foot bar.</summary>
internal sealed record AnnouncerChip(string Text, bool Off);

/// <summary>
/// Everything the Announcer screen shows, worked out once per tick, for the
/// PC's window and the iPad's page to draw (plans/announcer-tablet-plan.md,
/// section 3).
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher: "explore and plan adding the announcer screen as a
/// web formated for an ipad"): what the window says was worked out inside the
/// control, straight into its labels, and only while the window was open. The
/// iPad has to work with the PC's window shut, so the words are made here
/// first, every tick, and both screens draw the same record. Immutable: the
/// web server reads it from any thread.
/// </remarks>
/// <param name="BannerFresh">How much of the card's shelf life is left, 1 to 0 - the bar under the banner. 0 with no nudge showing.</param>
/// <param name="Spotlights">Each car's spotlight lines, by its row id. Built once a second, not every tick.</param>
/// <param name="Race">The race (RaceControlSession.SessionGeneration) the view is about.</param>
internal sealed record AnnouncerView(
    string State,
    string StateTone,
    string ClockBig,
    string ClockSmall,
    string OnDeck,
    IReadOnlyList<AnnouncerRow> Order,
    bool BetweenRaces,
    string NextTitle,
    IReadOnlyList<AnnouncerGridRow> NextGrid,
    IReadOnlyList<string> NextMarshals,
    IReadOnlyList<AnnouncerPoint> Points,
    AnnouncerBanner? Banner,
    double BannerFresh,
    string SummaryCaption,
    string Summary,
    bool SummaryIsRace,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Spotlights,
    IReadOnlyList<AnnouncerChip> Chips,
    string Answer,
    bool RoomOn,
    bool AskOpen,
    int Race)
{
    /// <summary>Bring back is open: a Not Now in the last 5 seconds can be undone (U3).</summary>
    public bool CanBringBack { get; init; }

    /// <summary>Nothing yet: before the first tick.</summary>
    public static AnnouncerView Empty { get; } = new(
        "IDLE", "muted", "00:00", string.Empty, string.Empty,
        Array.Empty<AnnouncerRow>(), true, string.Empty, Array.Empty<AnnouncerGridRow>(), Array.Empty<string>(),
        Array.Empty<AnnouncerPoint>(), null, 0, "LAST RACE SUMMARY", string.Empty, false,
        new Dictionary<string, IReadOnlyList<string>>(), Array.Empty<AnnouncerChip>(),
        string.Empty, false, true, 0);
}
