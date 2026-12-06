using System.Security.Cryptography;

namespace HeatCaller;

/// <summary>
/// The Announcer view (AnnouncerView), built every tick and kept for the
/// iPad's page to read from any thread (plans/announcer-tablet-plan.md,
/// section 3, step 2).
/// </summary>
/// <remarks>
/// WHY (6 Dec 2026, Asher: "explore and plan adding the announcer screen as a
/// web formated for an ipad as a new local screen"): RefreshLive stopped at
/// "if (!Visible)", so with this window shut nothing past the co-announcer
/// was worked out at all, and an iPad reading the window's labels would have
/// shown a frozen order. The view is built before that check, handed over as
/// one immutable record (the same hand-off as WebServerService.LiveInputs),
/// and the web server reads the reference.
/// </remarks>
public sealed partial class AnnouncerControl
{
    /// <summary>The marshal corners of the race day (MarshalAssigner.DutiesForDay), for the next grid between races. Null leaves them out.</summary>
    internal Func<IReadOnlyList<MarshalAssigner.MarshalDuty>>? MarshalDuties { get; init; }

    /// <summary>The key the rows' ids are made with: fresh every run, so an id means nothing outside it.</summary>
    private readonly byte[] _rowKey = RandomNumberGenerator.GetBytes(32);

    private volatile AnnouncerPublished _published = AnnouncerPublished.Empty;

    /// <summary>Whether Say It could send the card now (ShowBooth's own answer).</summary>
    private bool _boothCanSay;

    /// <summary>Every car's spotlight lines, by row id, and when they were last built - once a second, not every tick (section 3).</summary>
    private IReadOnlyDictionary<string, IReadOnlyList<string>> _spotlights = new Dictionary<string, IReadOnlyList<string>>();
    private DateTime _spotlightsBuiltUtc = DateTime.MinValue;
    private int _spotlightsRace = -1;
    private int _spotlightsCars = -1;

    /// <summary>How often every car's spotlight is built again.</summary>
    internal static readonly TimeSpan SpotlightsEvery = TimeSpan.FromSeconds(1);

    /// <summary>The view as last published, with its version. Safe from any thread.</summary>
    internal AnnouncerPublished PublishedView => _published;

    /// <summary>The view as last published. Safe from any thread.</summary>
    internal AnnouncerView ViewNow => _published.View;

    /// <summary>The clock's two lines now (NowClock), for this window and the iPad.</summary>
    private NowClockWords ClockWordsNow() =>
        NowClock.Words(_race.State, _race.IsWarmingUp, _race.WarmUpRemaining, _race.LapLimit, _race.TimeLimit,
            _race.RaceLeader()?.Laps ?? 0, _race.ElapsedRaceTime,
            clockEndsIt: _race.State == RaceState.Racing && _race.LapLimit is > 0 && _race.TimeLimit is not null && ClockEndsTheRace(),
            practice: _race.IsPracticeMode);

    /// <summary>
    /// What is on deck. WHY (23 Nov 2026, bug hunt 24): the stored "HH:mm"
    /// was shown as it is kept, so a 12-hour club read "ON DECK:  19:30" here
    /// beside 7:30 PM on the Schedule page. Shown in the club's clock.
    /// </summary>
    private string OnDeckNow()
    {
        var next = _schedule.All.FirstOrDefault(e => !e.IsComplete);
        return next is null
            ? string.Empty
            : AnnouncerViewRules.OnDeck(DayScheduleControl.ShownTime(next.ScheduledTime), next.ClassName, next.Description);
    }

    /// <summary>The last summary's card now.</summary>
    private (string Caption, string Text, bool IsRace) SummaryNow() =>
        AnnouncerViewRules.Summary(_commentary?.LastRaceSummary, _commentary?.LastLine, _commentary?.LastLineKind,
            _commentary?.IsAvailable == true);

    /// <summary>A driver's name for the iPad, or null for a car nobody has named.</summary>
    private string? TabletNameOf(string transponder) =>
        _profiles.Get(transponder)?.DriverName is { Length: > 0 } name && !string.IsNullOrWhiteSpace(name) ? name : null;

    private string RowIdOf(string transponder) => AnnouncerViewRules.RowId(_rowKey, transponder);

    private IReadOnlyList<string> ColorsOf(string transponder)
    {
        try
        {
            return _profiles.RaceCarFor?.Invoke(transponder) is { } car
                ? AnnouncerViewRules.LiveryHex(car.LiveryColours)
                : Array.Empty<string>();
        }
        catch
        {
            // The garage is decoration here; a fault in it must not stop the view.
            return Array.Empty<string>();
        }
    }

    /// <summary>The iPad's own settings, as the PC keeps them (AnnouncerTabletRules).</summary>
    internal AnnouncerTablet TabletNow() => AnnouncerTabletRules.From(
        _settings?.AnnouncerTabletCards, _settings?.AnnouncerTabletShare ?? AnnouncerColumns.DefaultShare,
        _settings?.AnnouncerCards, _settings?.AnnouncerColumnShare ?? AnnouncerColumns.DefaultShare,
        _settings?.AnnouncerTabletTextSize ?? 100, _settings?.AnnouncerTabletContrast, _settings?.AnnouncerTabletLook);

    /// <summary>Builds the view and publishes it, moving the version on when anything but the clock changed. From RefreshLive, every tick.</summary>
    internal void PublishView()
    {
        AnnouncerView view;

        try
        {
            view = BuildView(DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            // The iPad keeps the last view (and shows its age) rather than
            // this window's tick failing with it.
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [announcer] Couldn't build the iPad's view: {ex.Message}");
            return;
        }

        var body = AnnouncerJson.Body(view, TabletNow());
        var last = _published;

        _published = string.Equals(body, last.Body, StringComparison.Ordinal)
            ? last with { View = view }
            : new AnnouncerPublished(last.Version + 1, body, view);
    }

    /// <summary>The view as things stand now.</summary>
    internal AnnouncerView BuildView(DateTime nowUtc)
    {
        var ordered = _race.GetOrderedStandings();
        var transponders = ordered.Select(s => s.TransponderId).ToList();
        string Safe(string text) => AnnouncerViewRules.WithoutTransponders(text, transponders);

        var rows = AnnouncerViewRules.OrderRows(ordered, TabletNameOf, RowIdOf, ColorsOf, _race.RaceFastestLapTransponder);

        // Between races, the next heat's grid (A8).
        var between = AnnouncerViewRules.BetweenRaces(_race.State, _race.IsWarmingUp);
        var (nextTitle, grid, marshals) = between ? NextGridNow() : (string.Empty, Array.Empty<AnnouncerGridRow>(), Array.Empty<string>());

        // The talking points as the iPad reads them: the iPad's names in the
        // facts, and any transponder in a said line taken out.
        var points = AnnouncerViewRules.Points(
                AnnouncerViewRules.TalkingPointRows(_suggestedLine,
                    GenerateObservations(t => AnnouncerViewRules.SafeName(TabletNameOf(t), PlaceOf(ordered, t))), _feed),
                CanCorrect)
            .Select(p => p with { Row = Safe(p.Row), Text = Safe(p.Text) })
            .ToList();

        var (caption, summary, isRace) = SummaryNow();
        var chips = new[]
            {
                AnnouncerViewRules.Chip("Mic", MicStatusNow, Mic is not null),
                AnnouncerViewRules.Chip("Earpiece", EarStatusNow, Earpiece is not null),
                AnnouncerViewRules.Chip("Hearing", HearingStatusNow, Hearing is not null),
            }
            .Where(c => c is not null)
            .Select(c => c!)
            .ToList();

        return new AnnouncerView(
            AnnouncerViewRules.StateWord(_race.State, _race.Flag, _race.IsWarmingUp),
            AnnouncerViewRules.StateTone(_race.Flag),
            ClockWordsNow().Big,
            ClockWordsNow().Small,
            OnDeckNow(),
            rows,
            between,
            nextTitle,
            grid,
            marshals,
            points,
            TabletBanner(Safe),
            BannerFreshNow(nowUtc),
            caption,
            Safe(summary),
            isRace,
            SpotlightsNow(ordered, nowUtc),
            chips,
            Safe(_lblAskAnswer.Text),
            _settings?.CoAnnouncerTalksToRoom == true,
            between,
            _race.SessionGeneration)
        {
            CanBringBack = BoothOn && CanBringBack(nowUtc),
        };
    }

    private static int PlaceOf(IReadOnlyList<RacerStanding> ordered, string transponder)
    {
        for (var i = 0; i < ordered.Count; i++)
        {
            if (string.Equals(ordered[i].TransponderId, transponder, StringComparison.OrdinalIgnoreCase))
            {
                return i + 1;
            }
        }

        return 0;
    }

    /// <summary>The next heat between races: its title, its grid with colors, and its marshals.</summary>
    private (string Title, IReadOnlyList<AnnouncerGridRow> Rows, IReadOnlyList<string> Marshals) NextGridNow()
    {
        var races = NextRaces?.Invoke() ?? Array.Empty<UpcomingRace>();
        var race = races.FirstOrDefault(r => !r.OnTrack);
        var duties = race?.RoundId is { } round && MarshalDuties?.Invoke() is { } all
            ? all.Where(d => d.RoundId == round).Select(d => (d.Transponder, d.PostName)).ToList()
            : new List<(string, string)>();

        return AnnouncerViewRules.NextGrid(race, TabletNameOf, RowIdOf, ColorsOf, duties);
    }

    /// <summary>The banner and the hands, or null without the co-announcer.</summary>
    private AnnouncerBanner? TabletBanner(Func<string, string> safe)
    {
        if (!BoothOn || _boothView is not { } card)
        {
            return null;
        }

        return new AnnouncerBanner(
            BannerKeyNow() ?? string.Empty,
            safe(card.Heading),
            safe(card.Big),
            safe(card.Small),
            _boothCanSay,
            card.CanNotNow,
            _hands.Quiet,
            _hands.TakenOver,
            _hands.QuietText,
            _hands.TakeText);
    }

    /// <summary>The card showing's key (AnnouncerViewRules.CardKey), or null with none.</summary>
    internal string? BannerKeyNow() =>
        _boothView is { } card ? AnnouncerViewRules.CardKey(card.Heading, card.Big, _race.SessionGeneration) : null;

    private double BannerFreshNow(DateTime nowUtc) =>
        _booth.Showing is { } nudge && _boothView is { } card && card.Big == nudge.Card
            ? AnnouncerViewRules.Fresh(nudge.MadeUtc, nudge.ShelfLife, nowUtc)
            : 0;

    /// <summary>Whether a said line is one HeatCaller said this race that Correction can take now.</summary>
    private bool CanCorrect(string text) =>
        SayToRoom is not null && !_hands.Quiet
        && _booth.RoomLines.Any(l => string.Equals(l.Text, text, StringComparison.Ordinal) && !_booth.Corrected.Contains(l.Key));

    /// <summary>
    /// Every car's spotlight, by row id: built again once a second, or at
    /// once for a new race or a car joining. The personal bests behind them
    /// are read from the director's index (PersonalBestBeforeTonight), which
    /// is only rebuilt when the layout, the night or the history changes.
    /// </summary>
    private IReadOnlyDictionary<string, IReadOnlyList<string>> SpotlightsNow(IReadOnlyList<RacerStanding> ordered, DateTime nowUtc)
    {
        if (nowUtc - _spotlightsBuiltUtc < SpotlightsEvery
            && _spotlightsRace == _race.SessionGeneration
            && _spotlightsCars == ordered.Count)
        {
            return _spotlights;
        }

        var built = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        foreach (var s in ordered)
        {
            built[RowIdOf(s.TransponderId)] = SpotlightLinesFor(s.TransponderId, ordered)
                .Select(line => AnnouncerViewRules.WithoutTransponders(line, ordered.Select(o => o.TransponderId)))
                .ToList();
        }

        _spotlights = built;
        _spotlightsBuiltUtc = nowUtc;
        _spotlightsRace = _race.SessionGeneration;
        _spotlightsCars = ordered.Count;
        return built;
    }
}
