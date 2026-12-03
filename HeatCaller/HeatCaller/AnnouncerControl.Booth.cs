namespace HeatCaller;

/// <summary>
/// The co-announcer's card on the Announcer window: one nudge mid-race, the
/// brief before a race, the after-the-flag card after one, with Say It and
/// Not Now (plans/co-announcer-plan.md, sections 4 and 5).
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "proceed from step to step"): steps 1 to 3 made
/// the rules - who talks when, which nudge wins, what a line may say - and
/// nothing on screen used them. This is where whoever is on the mic sees
/// them: the name nobody has said, the car moving up on the far side, the
/// brief for the next heat. The rules are in BoothRoles, NudgeRules,
/// BoothStories and BoothCard; this file only feeds and shows them.
/// </remarks>
public sealed partial class AnnouncerControl
{
    /// <summary>
    /// The races still to run, the one on track first
    /// (RaceControlControl.UpcomingRaces). Null leaves the card off.
    /// </summary>
    internal Func<IReadOnlyList<UpcomingRace>>? NextRaces { get; init; }

    /// <summary>
    /// Says a line to the room; false when it was not sent. Null leaves Say
    /// It off. Wired to the announcer's voice now; the co-announcer's own
    /// voice comes in step 5.
    /// </summary>
    internal Func<string, bool>? SayToRoom { get; init; }

    private readonly BoothLive _booth = new();
    private readonly Label _lblBoothHeading = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label _lblBoothBig = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label _lblBoothSmall = new() { AutoSize = true, UseMnemonic = false };
    private readonly Button _btnSayIt = new() { Text = "Say It" };
    private readonly Button _btnNotNow = new() { Text = "Not Now" };
    private Section? _boothCard;
    private BoothCardView? _boothView;
    private DateTime _boothNight = DateTime.MinValue;
    private bool _boothWeightsLoaded;

    // Whether the card has been put on the page. Kept, not read back: Visible
    // reads false on a control whose window is not on screen.
    private bool _boothShown;

    // The brief and the after-the-flag card, worked out once per race and
    // then only shortened as lines are said or put away.
    private string _boothLinesKey = string.Empty;
    private string _boothRace = string.Empty;
    private List<BoothLine> _boothLines = new();

    /// <summary>Whether the card is on: only when the window was told what runs next.</summary>
    private bool BoothOn => NextRaces is not null;

    /// <summary>The card's own setup, from BuildLayout. Returns the card, hidden until it is on.</summary>
    private Section BuildBoothCard()
    {
        var card = new Section();

        _lblBoothHeading.ForeColor = AppTheme.TextMuted;
        _textSize.Wear(_lblBoothHeading, () => AppTheme.BodyFont);
        _textSize.Wear(_lblBoothBig, () => AppTheme.HeadingFont);
        _lblBoothSmall.ForeColor = AppTheme.TextMuted;
        _textSize.Wear(_lblBoothSmall, () => AppTheme.BodyFont);

        _btnSayIt.Click += (_, _) => SayBoothCard();
        _btnNotNow.Click += (_, _) => PutBoothCardAway();

        card.Add(_lblBoothHeading, gapBelow: UiLayout.HeadingGap);
        card.Add(_lblBoothBig, gapBelow: 0);
        card.Add(_lblBoothSmall);
        card.Add(new ButtonBar().With(_btnSayIt, _btnNotNow), gapBelow: 0);
        card.Visible = false;

        _boothCard = card;
        return card;
    }

    /// <summary>A line went out over the PA: the drivers it names count as named this race.</summary>
    private void BoothHeard(string text)
    {
        if (!BoothOn)
        {
            return;
        }

        _booth.FollowRace(_race.SessionGeneration);
        _booth.Heard(text, RacingField(_race.GetOrderedStandings()).Select(s => (s.TransponderId, NameFor(s.TransponderId))));
    }

    /// <summary>Works the card out again and shows it. From RefreshLive, twice a second.</summary>
    internal void RefreshBooth()
    {
        if (!BoothOn || _boothCard is null)
        {
            return;
        }

        var nowUtc = DateTime.UtcNow;
        var night = TonightAtTheTrack.NightOf(DateTime.Now);

        if (night != _boothNight)
        {
            _boothNight = night;
            _booth.NewNight();
        }

        LoadBoothWeights();
        _booth.FollowRace(_race.SessionGeneration);

        var field = RacingField(_race.GetOrderedStandings());
        var leaderLaps = field.Count > 0 ? field[0].Laps : 0;
        TimeSpan? timeLeft = _race.TimeLimit is { } limit ? Max(TimeSpan.Zero, limit - _race.ElapsedRaceTime) : null;
        int? lapsLeft = _race.LapLimit is { } laps and > 0 ? Math.Max(0, laps - leaderLaps) : null;

        var moment = _booth.Moment(_race.State, _race.Flag, leaderLaps, timeLeft, lapsLeft, nowUtc);
        var role = BoothRoles.For(moment);

        Nudge? nudge = null;
        IReadOnlyList<BoothLine> lines = Array.Empty<BoothLine>();
        IReadOnlyList<string> drivers = field.Select(s => s.TransponderId).ToList();

        switch (role.Human)
        {
            case HumanRole.Nudges:
            case HumanRole.SpotterOnly:
                var order = field.Select((s, i) => new BoothCar(s.TransponderId, i + 1,
                    i > 0 && RaceGaps.Between(s, field[i - 1]) is { LapsDown: 0, GapMs: { } gap } ? gap : null)).ToList();
                var candidates = _booth.Candidates(order, NameFor, _history.All, RaceDone(leaderLaps), nowUtc);
                nudge = _booth.Pick(candidates, _booth.Context(nowUtc, role.Human, JuniorIn(drivers)));
                break;

            case HumanRole.BriefReminder:
            case HumanRole.NextBrief:
                lines = BriefFor(role.Human, nowUtc);
                drivers = _boothGrid;
                break;

            case HumanRole.AfterFlagCard:
                lines = AfterTheFlagCard();
                drivers = _boothGrid;
                break;
        }

        // A line the co-announcer must not use is never offered to say. The
        // juniors are the race's the card is about: between races that is
        // the next grid, not the cars that were last on track.
        var juniorHeat = JuniorIn(drivers);
        var kept = lines.Where(l => BoothLineRules.MayUse($"{l.Short} {l.Long}", juniorHeat)).ToList();
        var view = BoothCard.For(role.Human, nudge, _boothRace, kept);

        // No name nobody has checked by ear goes to the room (co-announcer
        // plan section 10): the card still shows, Say It is off, and it says
        // whose name to check.
        var notChecked = view.SayIt is { } line && Ear is { } ear
            ? BoothCard.NamesNotChecked(line, drivers.Select(t => (t, NameFor(t))), t => NameChecks.IsHeardRight(_profiles.Get(t), ear))
            : Array.Empty<string>();

        if (notChecked.Count > 0)
        {
            view = BoothCard.WithNamesToCheck(view, notChecked);
        }

        ShowBooth(view, role);
    }

    /// <summary>The drivers the brief or the after-the-flag card is about.</summary>
    private IReadOnlyList<string> _boothGrid = Array.Empty<string>();

    private bool JuniorIn(IEnumerable<string> drivers) => drivers.Any(t => _profiles.Get(t)?.IsJunior == true);

    /// <summary>How far through the race is, 0 to 1, by the clock or the laps, whichever is further.</summary>
    private double RaceDone(int leaderLaps)
    {
        var byTime = _race.TimeLimit is { TotalMilliseconds: > 0 } limit ? _race.ElapsedRaceTime / limit : 0;
        var byLaps = _race.LapLimit is { } laps and > 0 ? leaderLaps / (double)laps : 0;
        return Math.Clamp(Math.Max(byTime, byLaps), 0, 1);
    }

    /// <summary>The brief: for the race on the grid at call-up, for the next one between races.</summary>
    private IReadOnlyList<BoothLine> BriefFor(HumanRole human, DateTime nowUtc)
    {
        var races = NextRaces?.Invoke() ?? Array.Empty<UpcomingRace>();
        var race = human == HumanRole.BriefReminder
            ? races.FirstOrDefault(r => r.OnTrack) ?? races.FirstOrDefault()
            : races.FirstOrDefault(r => !r.OnTrack);

        if (race is null)
        {
            _boothRace = string.Empty;
            _boothGrid = Array.Empty<string>();
            return Array.Empty<BoothLine>();
        }

        _boothGrid = race.Grid;
        var key = $"brief:{race.RoundId ?? race.Title}";

        if (key != _boothLinesKey)
        {
            _boothLinesKey = key;
            _boothRace = race.Title;
            _boothLines = BoothStories.Brief(race.Grid, _history.All, NameFor, _profiles.Get, nowUtc)
                .Where(l => !_booth.UsedTonight.Contains(LineKey(l)))
                .ToList();
        }

        return _boothLines;
    }

    /// <summary>The after-the-flag card for the race just saved.</summary>
    private IReadOnlyList<BoothLine> AfterTheFlagCard()
    {
        var all = _history.All;
        var race = all.FirstOrDefault(s => s.SessionType != RaceSessionType.Practice && !s.IsDemo && s.Results.Count > 0);

        // The newest saved race only if it is the one that just finished:
        // started within the last two hours.
        if (race is null || DateTime.UtcNow - race.StartedAtUtc > TimeSpan.FromHours(2))
        {
            _boothRace = string.Empty;
            _boothGrid = Array.Empty<string>();
            return Array.Empty<BoothLine>();
        }

        _boothGrid = race.Results.Select(r => r.Transponder).Where(t => t.Length > 0).ToList();

        var key = $"after:{race.Id}";

        if (key != _boothLinesKey)
        {
            _boothLinesKey = key;
            _boothRace = string.Empty;
            _boothLines = BoothStories.AfterTheFlag(race, all, NameFor,
                    t => _booth.LinesTonight.TryGetValue(t, out var n) ? n : 0,
                    _booth.NamedThisRace,
                    utc => TonightAtTheTrack.NightOf(DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime()))
                .Where(l => !_booth.UsedTonight.Contains(LineKey(l)))
                .ToList();
        }

        return _boothLines;
    }

    /// <summary>What makes a brief or after-the-flag line the same line again tonight: its shape and its driver.</summary>
    private static string LineKey(BoothLine line) => $"{line.Shape}:{line.Transponder}";

    private void ShowBooth(BoothCardView view, BoothRole role)
    {
        _boothView = view;

        // Say It only while the room may hear the co-announcer at all, and
        // only a line short enough for this part of the race.
        var canSay = view.SayIt is { } say && SayToRoom is not null
                     && role.Room != RoomRole.Silent && StatWords.Fits(say, role.RoomLineLimit);

        SetText(_lblBoothHeading, view.Heading);
        SetText(_lblBoothBig, view.Big);
        SetText(_lblBoothSmall, view.Small);
        _lblBoothSmall.Visible = view.Small.Length > 0;

        if (_btnSayIt.Enabled != canSay)
        {
            _btnSayIt.Enabled = canSay;
        }

        if (_btnNotNow.Enabled != view.CanNotNow)
        {
            _btnNotNow.Enabled = view.CanNotNow;
        }

        if (!_boothShown && _boothCard is { } card)
        {
            _boothShown = true;
            card.Visible = true;
        }
    }

    private static void SetText(Label label, string text)
    {
        if (!string.Equals(label.Text, text, StringComparison.Ordinal))
        {
            label.Text = text;
        }
    }

    /// <summary>Say It: the card's line to the room, then the card is used.</summary>
    internal void SayBoothCard()
    {
        if (_boothView?.SayIt is not { } line || SayToRoom is not { } say || !_btnSayIt.Enabled)
        {
            return;
        }

        if (!say(line))
        {
            return;
        }

        if (_booth.Showing is { } nudge && nudge.Long == line)
        {
            _booth.Said(nudge, TransponderOf(nudge));
        }
        else if (_boothLines.FirstOrDefault(l => l.Long == line) is { } said)
        {
            _booth.UsedTonight.Add(LineKey(said));
            _booth.Said(new Nudge(NudgeKind.FirstsAndHistory, LineKey(said), said.Name, said.Short, said.Long,
                DateTime.UtcNow, TimeSpan.Zero), said.Transponder);
            _boothLines.Remove(said);
        }

        RefreshBooth();
    }

    /// <summary>Not Now: the nudge's kind rests for this race and weighs less for this announcer; a brief or after-the-flag line goes.</summary>
    internal void PutBoothCardAway()
    {
        if (_boothView is not { CanNotNow: true })
        {
            return;
        }

        if (_booth.Showing is { } nudge && _boothView.Big == nudge.Card)
        {
            _booth.NotNow(nudge);
            SaveBoothWeights();
        }
        else if (_boothLines.Count > 0)
        {
            _booth.UsedTonight.Add(LineKey(_boothLines[0]));
            _boothLines.RemoveAt(0);
        }

        RefreshBooth();
    }

    /// <summary>The driver a nudge is about, from its key ("up:7:ABC123:3").</summary>
    private static string? TransponderOf(Nudge nudge)
    {
        var parts = nudge.Key.Split(':');
        return parts.Length >= 3 ? parts[2] : null;
    }

    private void LoadBoothWeights()
    {
        if (_boothWeightsLoaded)
        {
            return;
        }

        _boothWeightsLoaded = true;

        foreach (var (kind, weight) in BoothWeights.Read(_settings?.CoAnnouncerNotNowWeights))
        {
            _booth.Weights[kind] = weight;
        }
    }

    private void SaveBoothWeights()
    {
        if (_settings is null)
        {
            return;
        }

        _settings.CoAnnouncerNotNowWeights = BoothWeights.Write(_booth.Weights);
        _settings.Save();
    }

    /// <summary>What the card shows now - for the tests.</summary>
    internal BoothCardView? BoothCardShown => _boothShown ? _boothView : null;

    /// <summary>The booth's memory - for the tests.</summary>
    internal BoothLive Booth => _booth;

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
}

/// <summary>Not Now's weights as the settings keep them: by the kind's name, so a renumbered kind can't pick up another's weight.</summary>
internal static class BoothWeights
{
    public static IEnumerable<(NudgeKind Kind, double Weight)> Read(IReadOnlyDictionary<string, double>? saved)
    {
        if (saved is null)
        {
            yield break;
        }

        foreach (var (name, weight) in saved)
        {
            if (Enum.TryParse<NudgeKind>(name, ignoreCase: false, out var kind) && Enum.IsDefined(kind)
                && !double.IsNaN(weight) && !double.IsInfinity(weight))
            {
                yield return (kind, Math.Clamp(weight, NudgeRules.LeastWeight, 1.0));
            }
        }
    }

    public static Dictionary<string, double> Write(IReadOnlyDictionary<NudgeKind, double> weights) =>
        weights.ToDictionary(w => w.Key.ToString(), w => w.Value, StringComparer.Ordinal);
}
