namespace HeatCaller;

/// <summary>
/// Forget this driver and Export this driver's data, wired to the stores
/// this form holds (15 Nov 2026, children's-privacy plan 2.5). The work is
/// in DriverForget and DriverDataExport; the page's menu items and their
/// questions are in ProfileManagerControl.Forget.
///
/// THE RELAY. A forgotten driver's badge codes and names go into
/// AppSettings.RelayForgetsOwed at once, and are sent to the relay's
/// driver/forget straight away and then on the roster tick until it says
/// done - so a laptop offline at the time, or closed straight after, still
/// gets them off the relay the next time it can.
/// </summary>
public partial class MainForm
{
    /// <summary>When the owed relay forgets may next be tried - not more than once a minute while it keeps failing.</summary>
    private long _nextRelayForgetTick;

    /// <summary>True while a send of the owed forgets is under way.</summary>
    private bool _relayForgetSending;

    /// <summary>Every store that holds something about a driver, as this form holds them.</summary>
    internal DriverDataSources DriverDataSourcesNow() => new()
    {
        Profiles = _profiles,
        History = _sessionHistory,
        CheckIns = _checkInStore,
        Events = _raceEvents,
        Rentals = _rentals,
        Handicaps = _handicaps,
        TechInspections = _techInspections,
        SetupLog = _setupLog,
        Requests = _driverRequests,
        Payments = _payments,
        PreEntries = _preEntries,
        LapBeeps = _lapBeeps,
        Achievements = _raceControlControl?.Achievements,
        PersonalBestResets = _pbResets,
        Rivalries = _rivalryStore,
        Seasons = _seasonStore,
        Rounds = _rounds,
        Cars = _cars,
        Batteries = _batteryPacks,
        Signups = _signupDesk?.Store,
        Diary = PrincipalDiary.Load,
        Ghosts = _ghostStore,
        Settings = _settings,
    };

    /// <summary>
    /// Forgets the driver here, owes the relay the same, and starts that
    /// going. Returns what went, for the page to say.
    /// </summary>
    internal DriverForget.Outcome ForgetDriverEverywhere(DriverProfile profile)
    {
        // Their initials, when the club's pages show them by initials - read
        // before the profile goes, since that is what a follower's phone
        // followed them by. The shortened forms ("Sam P") are added by
        // RelayForgetNames; PublicName never shortens.
        var shown = PublicPrivacy.Current.PublicName(profile.DriverName, profile.Transponder);

        var outcome = DriverForget.Forget(profile, DriverDataSourcesNow());

        // Nothing can bring them back now - and an older Undo (an edit of
        // their profile, or a Delete before this) would put their details
        // straight back.
        _undo.Clear();

        // Their published results are sent again, now under the
        // placeholder - the same batch a privacy change uses.
        //
        // WHY (23 Nov 2026, bug hunt 24): with the transponders Forget also
        // renamed results on (Outcome.AlsoRepublish) - ones the driver no
        // longer holds. Only their current ones were sent again, so the
        // published copy of those older results kept their name.
        _settings.PrivacyRepublishOwed = MergePrivacyOwed(
            _settings.PrivacyRepublishOwed, profile.AllTransponderIds.Concat(outcome.AlsoRepublish).ToList());
        _privacyBatch = null;

        // WHY (29 Nov 2026, bug hunt 25 #7): this asked only whether the
        // club website was set up. After a restore, its address is paused
        // until somebody checks it on the Club Website page, and a paused
        // address reads as "not set up" - so a driver forgotten in that
        // window was never owed to the relay. Their badge codes went with
        // the profile, so nothing could send them later: the question had
        // said "It is taken off the club website too", and their records
        // online stayed for good. A paused address still owes the forget;
        // it is sent on the roster tick once the address is confirmed.
        var paused = RestoredSettings.IsHeld(RestoredSettings.Part.PublishRelay);
        var owed = OwesRelayForget(_relayPublisher.Status.Configured, paused);

        if (owed)
        {
            var names = RelayForgetNames(outcome.Names, shown);

            // WHY (24 Nov 2026, bug hunt 24 review): the relay keeps follower
            // sign-ups by the name shown, so sending "Sam P" for Sam Parker
            // also wiped the followers of Sam Pemberton, still racing, who
            // the pages show as "Sam P" too. See SparingOtherDrivers.
            names = SparingOtherDrivers(names, outcome.Names,
                _profiles.All.Where(p => !ReferenceEquals(p, profile)).SelectMany(p => new[] { p.DriverName, p.AnnouncerName }));
            _settings.RelayForgetsOwed.Add(new RelayForgetOwed { Badges = outcome.Badges.ToList(), Names = names });
        }

        _settings.Save();
        _nextRelayForgetTick = 0;
        SendOwedRelayForgets();

        OnClientRawMessage($"[privacy] A driver was forgotten; their results now read \"{outcome.Placeholder}\".");

        if (owed && paused)
        {
            OnClientRawMessage("[privacy] " + ForgetWaitsForAddress);
        }

        return outcome;
    }

    /// <summary>
    /// Whether a forgotten driver is owed to the relay: when the club
    /// website is set up, and also while its address is only paused after a
    /// restore (RestoredSettings.Part.PublishRelay) - paused is not "never
    /// set up", and the forget goes once the address is confirmed. A club
    /// with no website at all owes nothing.
    /// </summary>
    internal static bool OwesRelayForget(bool relayConfigured, bool addressPausedAfterRestore) =>
        relayConfigured || addressPausedAfterRestore;

    /// <summary>The console line when a forget has to wait for the paused address.</summary>
    internal const string ForgetWaitsForAddress =
        "The club website's address is paused after a restore, so the forgotten driver is still online. "
        + "They are taken off as soon as the address is checked on the Club Website page (Save or Test Connection).";

    /// <summary>
    /// The names the relay is told to forget a driver's follower sign-ups
    /// by: their names in full, their initials when they are shown by
    /// initials, and then each name as the club's pages shorten it - "Sam P",
    /// "Sam Pa", "Sam Par" - shortest first, up to what one call carries.
    /// </summary>
    /// <remarks>
    /// WHY (23 Nov 2026, bug hunt 24): only the full names and the initials
    /// were sent. With "Shorten published names" on (the default) a phone
    /// follows "Sam P", the name the Schedule page lists, and the relay keeps
    /// the sign-ups under exactly that. Asked to forget "Sam Parker" it found
    /// nothing, said done, and kept the shortened name with the phones
    /// following it. The shortest forms go first because they are the ones
    /// the pages show; a longer one is only shown beside another driver with
    /// the same first letters.
    /// </remarks>
    internal static List<string> RelayForgetNames(IEnumerable<string> fullNames, string? shown, int most = RelayPublisher.ForgetMaxNames)
    {
        var full = fullNames.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var forms = full.Select(n => PublicPrivacy.PublicFormsOf(n)).ToList();
        var longest = forms.Count == 0 ? 0 : forms.Max(f => f.Count);

        // Turn about, so two names (their own and the announcer's) each get
        // their shortest forms in before either gets its longest.
        var shortened = Enumerable.Range(0, longest).SelectMany(i => forms.Where(f => i < f.Count).Select(f => f[i]));

        return full
            .Append(shown ?? string.Empty)
            .Concat(shortened)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(Math.Max(0, most))
            .ToList();
    }

    /// <summary>
    /// <paramref name="names"/> without the shortened forms another current
    /// driver can be published as: "Sam P" stays out when Sam Pemberton is
    /// still on the books, because the club's pages can show him by exactly
    /// that (PublicPrivacy.PublicFormsOf, which is how the pages shorten) and
    /// the relay would forget his followers along with Sam Parker's. The
    /// forgotten driver's own full names, and their initials, are always kept.
    /// </summary>
    /// <remarks>
    /// WHY (24 Nov 2026, bug hunt 24 review): RelayForgetNames sent every
    /// shortened form, whoever else it belonged to.
    /// </remarks>
    internal static List<string> SparingOtherDrivers(
        IEnumerable<string> names, IEnumerable<string> forgottenFullNames, IEnumerable<string?> otherDrivers)
    {
        var own = new HashSet<string>(
            forgottenFullNames.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()),
            StringComparer.OrdinalIgnoreCase);
        var ownForms = new HashSet<string>(own.SelectMany(n => PublicPrivacy.PublicFormsOf(n)), StringComparer.OrdinalIgnoreCase);
        var taken = new HashSet<string>(otherDrivers.SelectMany(n => PublicPrivacy.PublicFormsOf(n)), StringComparer.OrdinalIgnoreCase);

        // Only a shortened form of their own name is left out - never their
        // full name, nor the initials they were shown by.
        return names.Where(n => own.Contains(n) || !ownForms.Contains(n) || !taken.Contains(n)).ToList();
    }

    /// <summary>The export page for a driver.</summary>
    internal string ExportDriverData(DriverProfile profile) =>
        DriverDataExport.Html(profile, DriverDataSourcesNow(), string.Empty, DateTime.Now);

    /// <summary>On the roster tick: any forgets the relay is still owed.</summary>
    partial void RosterTickForget() => SendOwedRelayForgets();

    private async void SendOwedRelayForgets()
    {
        if (_relayForgetSending || _closingDown || _settings.RelayForgetsOwed.Count == 0
            || Environment.TickCount64 < _nextRelayForgetTick || !_relayPublisher.Status.Configured)
        {
            return;
        }

        _relayForgetSending = true;

        try
        {
            foreach (var owed in _settings.RelayForgetsOwed.ToList())
            {
                var answer = await _relayPublisher.ForgetDriverAsync(owed.Badges, owed.Names);

                if (!answer.Ok)
                {
                    _nextRelayForgetTick = Environment.TickCount64 + 60_000;
                    OnClientRawMessage($"[privacy] {answer.Message}");
                    return;
                }

                _settings.RelayForgetsOwed.Remove(owed);
                _settings.Save();
                OnClientRawMessage("[privacy] A forgotten driver was removed from the club website.");
            }
        }
        catch (Exception ex)
        {
            _nextRelayForgetTick = Environment.TickCount64 + 60_000;
            OnClientRawMessage($"[privacy] Couldn't remove a forgotten driver from the club website yet: {ex.Message}");
        }
        finally
        {
            _relayForgetSending = false;
        }
    }
}
