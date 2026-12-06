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
    /// Says a line to the room as HeatCaller, in the co-host's voice and a
    /// calmer delivery (MainForm.SayCoAnnouncerLine); false when it was not
    /// sent. Null leaves Say It and the room lines off.
    /// </summary>
    internal Func<string, bool>? SayToRoom { get; init; }

    private readonly BoothLive _booth = new();
    private readonly Label _lblBoothHeading = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label _lblBoothBig = new() { AutoSize = true, UseMnemonic = false };
    private readonly Label _lblBoothSmall = new() { AutoSize = true, UseMnemonic = false };
    private readonly Button _btnSayIt = new() { Text = SayItCaption };
    private readonly Button _btnNotNow = new() { Text = NotNowCaption };
    private readonly CheckBox _chkBoothRoom = new() { Text = RoomCaption, AutoSize = true };

    // Tonight's counts and the three questions after the last race (plan
    // section 12, 3 Dec 2026, phase 5). Shown state kept, not read back
    // from Visible, which reads false off screen.
    private readonly Label _lblBoothTonight = new() { AutoSize = true, UseMnemonic = false };
    private readonly Button _btnBoothNight = new() { Text = "How Did HeatCaller Do Tonight?" };
    private bool _boothTonightShown;
    private bool _boothAskShown;

    // When the PA last went quiet, as ticks (UTC); 0 while something is
    // being said. Written by SpeakingChanged, which can fire off the UI thread.
    private long _paQuietSinceTicks = DateTime.UtcNow.Ticks;
    private BoothBanner? _boothCard;

    /// <summary>The ask bar under the columns (6 Dec 2026, plans/announcer-layout-plan.md, section 2).</summary>
    private readonly Section _askBar = new();
    private BoothCardView? _boothView;
    private DateTime _boothNight = DateTime.MinValue;
    private bool _boothWeightsLoaded;

    // Whether the card has been put on the page. Kept, not read back: Visible
    // reads false on a control whose window is not on screen.
    private bool _boothShown;

    // The brief and the after-the-flag card, worked out once per race and
    // then only shortened as lines are said or put away.
    private string _boothLinesKey = string.Empty;

    /// <summary>The lines' key after the flag while the race isn't saved (or was a demo): no lines.</summary>
    private const string NoRaceSaved = "after:none";
    private string _boothRace = string.Empty;
    private List<BoothLine> _boothLines = new();

    /// <summary>The lines the card and the room lines are reading now, for tests.</summary>
    internal IReadOnlyList<BoothLine> BoothLinesNow => _boothLines;

    /// <summary>Whether the card is on: only when the window was told what runs next.</summary>
    private bool BoothOn => NextRaces is not null;

    /// <summary>The big line's own face: about twice the body size, bold, so it reads from a step back - see MakeBannerFont.</summary>
    private Font? _bannerBigFont;

    /// <summary>The banner, once BuildBoothCard has made it.</summary>
    private BoothBanner? _banner;

    /// <summary>
    /// The big line's face at the text size in use: twice the body's size,
    /// bold. Made again only when the text size changed, the old one
    /// disposed once the line wears the new (as MakeOwnFonts does).
    /// </summary>
    private void MakeBannerFont()
    {
        var points = AppTheme.BodyFont.SizeInPoints * 2f;

        if (_bannerBigFont is null || Math.Abs(_bannerBigFont.SizeInPoints - points) > 0.01F)
        {
            var old = _bannerBigFont;
            _bannerBigFont = new Font(AppTheme.HeadingFont.FontFamily, points, FontStyle.Bold);
            _lblBoothBig.Font = _bannerBigFont;
            old?.Dispose();
        }
    }

    /// <summary>
    /// The co-announcer's banner, from BuildLayout: the card that was a
    /// column of rows is now one band (6 Dec 2026, plans/
    /// announcer-layout-plan.md, section 2) - see BoothBanner. Hidden until
    /// it is on.
    /// </summary>
    private BoothBanner BuildBoothCard()
    {
        _textSize.Wear(_lblBoothHeading, () => AppTheme.BodyFont);
        _textSize.Keep(MakeBannerFont);
        _textSize.Wear(_lblBoothSmall, () => AppTheme.BodyFont);
        Disposed += (_, _) => _bannerBigFont?.Dispose();

        _btnSayIt.Click += (_, _) => SayBoothCard();
        _btnNotNow.Click += (_, _) => PutBoothCardAway();

        // HeatCaller's own lines to the room, off until the club turns them
        // on (step 5). Say It works either way: the human pressed it.
        _chkBoothRoom.Checked = _settings?.CoAnnouncerTalksToRoom == true;
        _textSize.Wear(_chkBoothRoom, () => AppTheme.BodyFont);
        _chkBoothRoom.CheckedChanged += (_, _) =>
        {
            if (_settings is { } settings && settings.CoAnnouncerTalksToRoom != _chkBoothRoom.Checked)
            {
                settings.CoAnnouncerTalksToRoom = _chkBoothRoom.Checked;
                settings.Save();
            }
        };

        _announcer.SpeakingChanged += speaking =>
            Interlocked.Exchange(ref _paQuietSinceTicks, speaking ? 0 : DateTime.UtcNow.Ticks);

        // Quiet and You Take It the biggest buttons on the page (step 6):
        // under pressure they are the two an announcer has to find without
        // looking. On the band's right, beside Say It and Not Now.
        BuildHands();
        _textSize.Wear(_btnSayIt, () => AppTheme.BoldFont);
        _textSize.Wear(_btnNotNow, () => AppTheme.BoldFont);

        // Say It is the one thing the band asks for (the mockup draws it filled).
        AppTheme.StyleButton(_btnSayIt, AppTheme.ButtonKind.Primary);

        _textSize.Wear(_lblBoothTonight, () => AppTheme.BodyFont);
        _lblBoothTonight.Visible = false;
        _btnBoothNight.Click += (_, _) => AskAboutTheNight();
        _btnBoothNight.Visible = false;

        var card = new BoothBanner(_lblBoothHeading, _lblBoothBig, _lblBoothSmall, _lblBoothTonight, _btnBoothNight,
            _btnSayIt, _btnNotNow, _btnQuiet, _btnTakeIt);
        _banner = card;

        // The mic, earpiece, hearing and ask rows come at the first refresh
        // (BuildBoothRowsOnce), once MainForm has handed them in.
        card.Visible = false;

        // The ask bar and its answer line, under the columns (BuildLayout
        // places them), hidden with the card until it is on.
        _textSize.Wear(_lblAskAnswer, () => AppTheme.BodyFont);
        _lblAskAnswer.ForeColor = AppTheme.TextMuted;
        _askBar.Visible = false;
        _lblAskAnswer.Visible = false;

        _boothCard = card;
        return card;
    }

    private bool _boothRowsBuilt;

    /// <summary>
    /// The rows that need what MainForm hands in - the mic, the earpiece,
    /// hearing words, talkback and chat - built once, at the card's first refresh.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, lookback of the phase 4 build): these were built in
    /// the constructor, and Mic, Earpiece, Hearing and Talk are init
    /// properties, set only after it. So in the real app the mic row, the
    /// earpiece row, the hearing row, Hold to ask and Chat were never on the
    /// card (each saw null and left itself out), and the hearing's hooks were
    /// never made. Tests set the same properties and called the rows' code
    /// directly, so nothing failed.
    /// </remarks>
    private void BuildBoothRowsOnce()
    {
        if (_boothRowsBuilt || _boothCard is not { } card)
        {
            return;
        }

        _boothRowsBuilt = true;
        card.SuspendLayout();

        // WHY (6 Dec 2026, Asher: "build 2 with customizable column"): the
        // mic, earpiece and hearing rows go into Co-announcer Settings'
        // groups (AnnouncerControl.Settings), not onto the card. Built here
        // all the same, at the first refresh, so their hooks are made
        // whether or not the window is ever opened.

        // The announcer's mic (phase 2): what HeatCaller listens to, to keep off them.
        var mic = BuildMicRow(_setMic) is not null;

        // And the earpiece nudges are said in (phase 2 step 4).
        var ear = BuildEarRow(_setEar) is not null;

        // And hearing the human's words (phase 2b).
        var hearing = BuildHearingRow(_setHearing) is not null;

        // And a question typed to HeatCaller (phase 3 step 2), Hold to ask and
        // Chat: in the ask bar under the columns since 6 Dec 2026.
        _askBar.SuspendLayout();
        BuildAskBar(_askBar);
        BuildSettingsParts(mic, ear, hearing);
        _askBar.ResumeLayout();
        card.ResumeLayout();
    }

    /// <summary>Whether the ask bar's Chat button has been put on the page, for tests.</summary>
    internal bool ChatButtonOnCard => _btnChat.Parent is not null;

    /// <summary>What the ask bar holds: the box, Ask, Chat, the chips, the room switch and the gear - for tests.</summary>
    /// <summary>The banner, for tests.</summary>
    internal BoothBanner? BannerNow => _banner;

    /// <summary>Quiet and You Take It, for tests.</summary>
    internal IReadOnlyList<Button> HandsButtons => new[] { _btnQuiet, _btnTakeIt };

    /// <summary>Puts lines on the banner as RefreshBooth would, for tests.</summary>
    internal void SetBannerLinesForTests(string big, string small)
    {
        SetText(_lblBoothBig, big);
        SetText(_lblBoothSmall, small);
        _lblBoothSmall.Visible = small.Length > 0;
    }

    internal IReadOnlyList<Control> AskBarParts => new Control[] { _txtAsk, _btnAsk, _btnChat, _chipMic, _chipEar, _chipHearing, _chkBoothRoom, _btnSettings };

    /// <summary>Whether a control is in the ask bar - for tests.</summary>
    internal bool InAskBar(Control part)
    {
        for (var at = part.Parent; at is not null; at = at.Parent)
        {
            if (ReferenceEquals(at, _askBar))
            {
                return true;
            }
        }

        return false;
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

        BuildBoothRowsOnce();
        var nowUtc = DateTime.UtcNow;
        var night = TonightAtTheTrack.NightOf(DateTime.Now);

        if (night != _boothNight)
        {
            _boothNight = night;
            _booth.NewNight();

            // Tonight's counts as kept on this PC, so a restart mid-night
            // keeps them (3 Dec 2026, phase 5).
            _booth.Tonight = BoothNightStore.Load(BoothNightKey(night));
            _hands.NewNight();
            Earpiece?.NewNight();
        }

        LoadBoothWeights();
        _booth.FollowRace(_race.SessionGeneration);

        var field = RacingField(_race.GetOrderedStandings());
        var leaderLaps = field.Count > 0 ? field[0].Laps : 0;
        TimeSpan? timeLeft = _race.TimeLimit is { } limit ? Max(TimeSpan.Zero, limit - _race.ElapsedRaceTime) : null;
        int? lapsLeft = _race.LapLimit is { } laps and > 0 ? Math.Max(0, laps - leaderLaps) : null;

        var moment = _booth.Moment(_race.State, _race.Flag, leaderLaps, timeLeft, lapsLeft, nowUtc);
        var role = BoothRoles.For(moment);

        // A race in, every car home: counted, with whether HeatCaller had it.
        if (_booth.TakeFinished())
        {
            _booth.Tonight.RaceRun(_hands.TakenOver);
            SaveBoothNight();
        }

        Nudge? nudge = null;
        IReadOnlyList<BoothLine> lines = Array.Empty<BoothLine>();
        IReadOnlyList<string> drivers = field.Select(s => s.TransponderId).ToList();

        switch (role.Human)
        {
            case HumanRole.Nudges:
            case HumanRole.SpotterOnly:
                var order = BoothOrder(field);

                // A slip is a place the human said that the order doesn't
                // back, so there is none to catch where places don't count.
                if (PlacesCount)
                {
                    _booth.CheckSlips(field.Select((s, i) => new HeardCar(s.TransponderId, NameFor(s.TransponderId), i + 1, s.Laps)).ToList(), nowUtc);
                }

                var candidates = _booth.Candidates(order, NameFor, _history.All, RaceDone(leaderLaps), nowUtc, PlacesCount);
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

        if (HandsHeading() is { } hands)
        {
            view = view with { Heading = hands };
        }

        if (!_hands.SayItAllowed)
        {
            view = view with { SayIt = null };
        }

        ShowBooth(view, role);
        FeedEar(role.Human, nudge);
        FeedHearing(drivers);
        RefreshCorrection();

        if (_hands.RoomLinesAllowed)
        {
            MaybeTalkToTheRoom(role, field, nowUtc, timeLeft);
        }
    }

    /// <summary>
    /// Whether places and gaps mean anything in the session on track: not
    /// in practice, not in a qualifier (<see cref="BoothRoles.PlacesCount"/>).
    /// </summary>
    private bool PlacesCount => BoothRoles.PlacesCount(_race.IsPracticeMode, _race.StartType == RaceStartType.Qualifier);

    /// <summary>
    /// The running order as the booth reads it. Where places don't count,
    /// no gaps are given, so no fight or gap line can be made from them
    /// (3 Dec 2026, co-announcer plan phase 5).
    /// </summary>
    private IReadOnlyList<BoothCar> BoothOrder(IReadOnlyList<RacerStanding> field)
    {
        var placesCount = PlacesCount;
        return field.Select((s, i) => new BoothCar(s.TransponderId, i + 1,
            placesCount && i > 0 && RaceGaps.Between(s, field[i - 1]) is { LapsDown: 0, GapMs: { } gap } ? gap : null)).ToList();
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
    internal IReadOnlyList<BoothLine> AfterTheFlagCard()
    {
        var all = _history.All;
        // The race just run, matched by its start - not the newest saved race,
        // which before the save is the one before (lookback, 2 Dec 2026).
        var race = BoothStories.TheRaceJustRun(all, _race.RaceStartUtc);

        if (race is null)
        {
            // WHY (2 Dec 2026, lookback review): the brief was left in
            // _boothLines, and the room lines read it after the flag - "Mia
            // has never finished ahead of Jake" to the room just after Mia
            // beat Jake, after every demo heat and every heat not saved yet.
            _boothRace = string.Empty;
            _boothGrid = Array.Empty<string>();
            if (_boothLinesKey != NoRaceSaved)
            {
                _boothLinesKey = NoRaceSaved;
                _boothLines = new List<BoothLine>();
            }

            return _boothLines;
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
                    utc => TonightAtTheTrack.NightOf(DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime()),
                    PersonalBestResets is { } resets ? resets.EffectiveCutoff : null)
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
        _boothRole = role;

        // Say It only while the room may hear the co-announcer at all, and
        // only a line short enough for this part of the race.
        var canSay = view.SayIt is { } say && SayToRoom is not null
                     && role.Room != RoomRole.Silent && StatWords.Fits(say, role.RoomLineLimit);

        _boothCanSay = canSay;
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

        ShowTheNight();

        if (!_boothShown && _boothCard is { } card)
        {
            _boothShown = true;
            card.Visible = true;
            _askBar.Visible = true;
            _lblAskAnswer.Visible = true;
        }
    }

    /// <summary>The night as its file is named: the race night (6am to 6am).</summary>
    internal static string BoothNightKey(DateTime night) => night.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Keeps tonight's counts on this PC.</summary>
    private void SaveBoothNight()
    {
        if (string.IsNullOrEmpty(_booth.Tonight.Night))
        {
            _booth.Tonight.Night = BoothNightKey(_boothNight == DateTime.MinValue ? TonightAtTheTrack.NightOf(DateTime.Now) : _boothNight);
        }

        if (!BoothNightStore.Save(_booth.Tonight))
        {
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [co-announcer] Couldn't keep tonight's counts on this PC.");
        }
    }

    /// <summary>The line about tonight, and the questions once the night's racing is done.</summary>
    private void ShowTheNight()
    {
        var summary = _booth.Tonight.Summary();
        SetText(_lblBoothTonight, summary);

        if (_boothTonightShown != summary.Length > 0)
        {
            _boothTonightShown = summary.Length > 0;
            _lblBoothTonight.Visible = _boothTonightShown;
        }

        var racesLeft = (NextRaces?.Invoke() ?? Array.Empty<UpcomingRace>()).Count > 0;
        var onTrack = _race.State is RaceState.Staging or RaceState.Countdown or RaceState.Racing;
        var ask = _booth.Tonight.TimeToAsk(racesLeft, onTrack);

        if (_boothAskShown != ask)
        {
            _boothAskShown = ask;
            if (_banner is { } banner)
            {
                banner.NightShown = ask;
            }
        }
    }

    /// <summary>The three questions about tonight, and the mic question after a night mostly handed over.</summary>
    internal void AskAboutTheNight()
    {
        using var form = new BoothNightForm(_booth.Tonight);

        if (form.ShowDialog(FindForm()) == DialogResult.OK || form.PutAway)
        {
            _booth.Tonight.AnsweredUtc = DateTime.UtcNow;
            SaveBoothNight();
            ShowTheNight();
        }
    }

    /// <summary>The part of the race the card was last worked out for.</summary>
    private BoothRole _boothRole;

    /// <summary>
    /// A line to the room as HeatCaller: the first of the night says who it
    /// is ("HeatCaller here."), when that still fits the part of the race.
    /// </summary>
    private bool SayAsHeatCaller(string line, TimeSpan limit) => SayAsHeatCaller(line, limit, out _);

    private bool SayAsHeatCaller(string line, TimeSpan limit, out string text)
    {
        text = line;

        // WHY (3 Dec 2026, lookback of the phase 4 plan): while the announcer
        // chats with HeatCaller, the co-announcer says nothing to the room.
        // Race calls aren't the co-announcer's and aren't stopped.
        if (SayToRoom is not { } say || Chatting)
        {
            return false;
        }

        var introduced = BoothRoomLines.Introduce(line, _booth.IntroducedTonight);
        text = StatWords.Fits(introduced, limit) ? introduced : line;

        if (!say(text))
        {
            return false;
        }

        _booth.IntroducedTonight |= !ReferenceEquals(text, line);
        _booth.LastRoomLineUtc = DateTime.UtcNow;

        // Counted against the two rules that should never break: nothing
        // while the race is the human's, nothing over the human (plan section 12).
        _booth.Tonight.RoomLine(_boothRole.Room == RoomRole.Silent, _announcer.HumanTalking);
        SaveBoothNight();
        return true;
    }

    /// <summary>
    /// HeatCaller's own line to the room, with the switch on: a number in a
    /// pause mid-race, the framing line and the moment down the order after
    /// the flag. Never a line naming a driver nobody has checked by ear, never
    /// a line the booth rules keep out, never over anyone else.
    /// </summary>
    private void MaybeTalkToTheRoom(BoothRole role, IReadOnlyList<RacerStanding> field, DateTime nowUtc, TimeSpan? timeLeft)
    {
        var quietTicks = Interlocked.Read(ref _paQuietSinceTicks);
        DateTime? quietSince = quietTicks > 0 ? new DateTime(quietTicks, DateTimeKind.Utc) : null;

        if (!BoothRoomLines.MaySpeak(_settings?.CoAnnouncerTalksToRoom == true && SayToRoom is not null,
                role, ShowFloor.Busy, quietSince, _booth.LastRoomLineUtc, nowUtc, timeLeft,
                humanTalking: _announcer.HumanTalking, humanQuietSinceUtc: HumanQuietSinceUtc))
        {
            return;
        }

        (string Key, string Line)? next;
        IReadOnlyList<string> drivers;

        if (role.Room == RoomRole.FramingThenDownTheOrder)
        {
            next = BoothRoomLines.AfterTheFlag(_boothLines, _booth.RoomSaid, role);
            drivers = _boothGrid;
        }
        else
        {
            var order = BoothOrder(field);
            (string, long)? fastest = _race.RaceFastestLapMs > 0 && !string.IsNullOrWhiteSpace(_race.RaceFastestLapTransponder)
                                      && !Ghosts.IsGhost(_race.RaceFastestLapTransponder)
                ? (_race.RaceFastestLapTransponder, _race.RaceFastestLapMs)
                : null;
            next = BoothRoomLines.InThePause(role, order, NameFor, fastest, _booth.RoomSaid);
            drivers = order.Select(c => c.Transponder).ToList();
        }

        if (next is not { } said
            || !BoothLineRules.MayUse(said.Line, JuniorIn(drivers))
            || (Ear is { } ear && BoothCard.NamesNotChecked(said.Line, drivers.Select(t => (t, NameFor(t))),
                t => NameChecks.IsHeardRight(_profiles.Get(t), ear)).Count > 0))
        {
            return;
        }

        // Kept as said even when it was refused, so a line that can't go out
        // isn't offered again every half second.
        _booth.RoomSaid.Add(said.Key);

        if (!SayAsHeatCaller(said.Line, role.RoomLineLimit, out var text))
        {
            return;
        }

        // For Correction: the words as they went out, which the feed shows.
        _booth.RoomLines.Add((said.Key, text));

        if (_boothLines.FirstOrDefault(l => l.Long == said.Line) is { } onCard)
        {
            // Said by HeatCaller: off the card, so Say It can't say it twice.
            _booth.UsedTonight.Add(LineKey(onCard));
            _boothLines.Remove(onCard);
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
        if (_boothView?.SayIt is not { } line || SayToRoom is null || !_btnSayIt.Enabled)
        {
            return;
        }

        if (!SayAsHeatCaller(line, _boothRole.RoomLineLimit))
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
                DateTime.UtcNow, TimeSpan.Zero), said.Transponder, fromTheBrief: true);
            _boothLines.Remove(said);
        }

        RefreshBooth();
    }

    /// <summary>Not Now: the nudge's kind rests for this race and weighs less for this announcer; a brief or after-the-flag line goes.</summary>
    internal void PutBoothCardAway(DateTime? at = null)
    {
        if (_boothView is not { CanNotNow: true })
        {
            return;
        }

        var nowUtc = at ?? DateTime.UtcNow;

        if (_booth.Showing is { } nudge && _boothView.Big == nudge.Card)
        {
            _lastNotNow = (_booth.NotNowWithUndo(nudge, nowUtc), null, nowUtc);
            SaveBoothWeights();
            SaveBoothNight();
        }
        else if (_boothLines.Count > 0)
        {
            BoothNight.Add(_booth.Tonight.NotNow, BoothNight.BriefLine);
            SaveBoothNight();
            _lastNotNow = (null, _boothLines[0], nowUtc);
            _booth.UsedTonight.Add(LineKey(_boothLines[0]));
            _boothLines.RemoveAt(0);
        }

        RefreshBooth();
    }

    /// <summary>The last Not Now, for Bring back: a nudge's undo, or the brief line it put away.</summary>
    private (BoothLive.NotNowUndo? Nudge, BoothLine? Line, DateTime AtUtc)? _lastNotNow;

    /// <summary>Whether Bring back is open: within 5 s of Not Now.</summary>
    internal bool CanBringBack(DateTime nowUtc) =>
        _lastNotNow is { } last && BoothLive.BringBackOpen(last.AtUtc, nowUtc);

    /// <summary>
    /// Bring back (the iPad's, U3): the card the last Not Now put away shows
    /// again, as if Not Now had never been pressed. See BoothLive.BringBack.
    /// </summary>
    internal bool BringBoothCardBack(DateTime nowUtc)
    {
        if (!CanBringBack(nowUtc) || _lastNotNow is not { } last)
        {
            return false;
        }

        _lastNotNow = null;

        if (last.Nudge is { } undo)
        {
            if (!_booth.BringBack(undo, nowUtc))
            {
                return false;
            }

            SaveBoothWeights();
        }
        else if (last.Line is { } line)
        {
            _boothLines.Insert(0, line);
            _booth.UsedTonight.Remove(LineKey(line));
            BoothNight.Take(_booth.Tonight.NotNow, BoothNight.BriefLine);
        }

        SaveBoothNight();
        RefreshBooth();
        return true;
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

    /// <summary>Whether "HeatCaller talks to the room" is ticked - for the tests.</summary>
    internal bool BoothTalksToRoomTicked => _chkBoothRoom.Checked;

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
