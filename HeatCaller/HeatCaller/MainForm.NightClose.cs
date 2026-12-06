namespace HeatCaller;

/// <summary>
/// The facts behind the close-the-night checklist (11 Nov 2026, race-night
/// build plan, Phase 2 - see NightClose). Here because MainForm is what can
/// see the rentals, the relay, the night emails and the backups at once.
/// </summary>
public partial class MainForm
{
    /// <summary>How long a night-email count is reused: planning one builds every email, and the card refreshes often.</summary>
    private static readonly TimeSpan NightEmailCountFor = TimeSpan.FromSeconds(60);

    private (DateTime AtUtc, int? Count, string Stamp)? _nightEmailCount;

    /// <summary>
    /// What a kept night-email count was counted against: who has been sent
    /// tonight's, and how many races the day has. The count is only reused
    /// while this still reads the same - it used to be kept the full minute
    /// regardless, so the checklist went on saying "12 night emails to send"
    /// just after they went, and missed a race filed inside the minute.
    /// </summary>
    internal static string NightEmailCountStamp(AppSettings settings, int racesFiled) =>
        $"{settings.NightEmailSentFor}|{settings.NightEmailSentTo?.Count ?? 0}|{racesFiled}";

    /// <summary>What is still to do tonight, given the day's saved races.</summary>
    private NightClose.Facts NightClosingFacts(IReadOnlyList<SessionRecord> daySessions, RaceEvent? day)
    {
        // The day asked about - the closing checklist keeps to tonight after
        // Close Day, when it's no longer the active one.
        day ??= _raceEvents.Active;

        var rentalsOut = _rentals.OutNow
            .Select(unit => string.IsNullOrWhiteSpace(unit.CurrentHolderName) ? unit.DisplayName : unit.CurrentHolderName)
            .ToList();

        // Only with publishing on: with it off, "not on the website" is the
        // club's choice, not something left undone.
        int? notOnline = null;

        if (_relayPublisher.Status is { Enabled: true, Configured: true })
        {
            notOnline = daySessions.Count(s => !s.IsNotScored() && _relayPublisher.ResultIsOwed(s.Id));
        }

        return new NightClose.Facts(
            rentalsOut,
            NightEmailsToSend(daySessions.Count),
            notOnline,
            _settings.LastAutoBackupUtc,
            day is { IsLegacy: false, IsOpen: true },
            OwingTonight(daySessions, day),
            VideoLeftTonight());
    }

    /// <summary>
    /// The drivers who raced tonight and still owe their entry (11 Nov 2026,
    /// Phase 4), or null when tonight's race day has no entry fee.
    /// </summary>
    private IReadOnlyList<string>? OwingTonight(IReadOnlyList<SessionRecord> daySessions, RaceEvent? raceDay)
    {
        // A night that charges through its classes only counts too (12 Nov 2026, setup plan step 8).
        var classNamed = DeskMoney.ClassLookup(_raceClasses.All);

        if (raceDay is not { IsLegacy: false } day || !DeskMoney.Charges(day, classNamed, _raceClasses.All))
        {
            return null;
        }

        return daySessions
            .Where(s => !s.IsNotScored())
            .SelectMany(s => s.Results.Select(r => r.Transponder))
            .Where(t => !string.IsNullOrWhiteSpace(t) && !GhostService.IsGhost(t))
            .Select(t => _profiles.PrimaryForAlternate(t) ?? t)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(t => _profiles.Get(t))
            .OfType<DriverProfile>()
            .Where(p => DeskMoney.StillOwed(_payments.Get(day.Id, p.Transponder), CheckInControl.FeeFor(p, day, classNamed)) > 0)
            .Select(p => string.IsNullOrWhiteSpace(p.DriverName) ? p.Transponder : p.DriverName)
            .ToList();
    }

    /// <summary>
    /// Night emails still to send, or null when they are switched off or
    /// can't go out (no mailbox set up). Reused for a minute - see
    /// NightEmailCountFor - unless emails have gone or a race has been filed
    /// since (NightEmailCountStamp).
    /// </summary>
    private int? NightEmailsToSend(int racesFiled)
    {
        var now = DateTime.UtcNow;
        var stamp = NightEmailCountStamp(_settings, racesFiled);

        if (_nightEmailCount is { } cached && now - cached.AtUtc < NightEmailCountFor
            && string.Equals(cached.Stamp, stamp, StringComparison.Ordinal))
        {
            return cached.Count;
        }

        int? count;

        try
        {
            var plan = PlanNightEmails();
            count = plan.Problem is null ? plan.Messages.Count : null;
        }
        catch (Exception ex)
        {
            OnClientRawMessage($"{AppTime.LogStampNow()}  [program] Couldn't count tonight's night emails: {ex.Message}");
            count = null;
        }

        _nightEmailCount = (now, count, stamp);
        return count;
    }

    private CloseNightForm? _closeNight;

    /// <summary>
    /// Opens the closing checklist (11 Nov 2026 - see CloseNightForm), or
    /// brings it forward when it is already open.
    /// </summary>
    private void OpenCloseNight()
    {
        if (_raceProgram is not { } program)
        {
            return;
        }

        if (_closeNight is { IsDisposed: false } open)
        {
            // Open for another night (a new day started since): start again.
            if (open.DayId != program.ActiveDayId)
            {
                open.Close();
            }
            else
            {
                open.Reload();
                open.Activate();
                return;
            }
        }

        var dayId = program.ActiveDayId;

        var form = new CloseNightForm(
            () => program.ClosingChecklist(dayId),
            (key, done) => program.TickClosingItem(key, done, dayId),
            kind => CloseNightGo(program, kind, dayId),
            () => _settings.CloseNightOwnItems,
            lines =>
            {
                _settings.CloseNightOwnItems = lines;
                _settings.Save();
                program.RefreshAll();
                _todayControl?.RefreshAll();
            })
        {
            DayId = dayId,

            // How the night went (12 Nov 2026, setup plan step 8).
            PaceLine = () => program.ClosingPaceLine(dayId),
        };

        form.FormClosed += (_, _) => _closeNight = null;
        _closeNight = form;
        form.Show(this);
    }

    /// <summary>
    /// Closes tonight's race day from the closing checklist - its Close Day
    /// button, or a tick on that line (6 Dec 2026, Asher). The same guards as
    /// Setup's and the Calendar's Close Day (RaceDayEventControl.AskToCloseDay:
    /// refused with a race on track, asked with No as the default), and the
    /// same undo.
    ///
    /// WHY: the line used to send the director to Setup, and a tick on it
    /// was saved as if done. Ticking the whole list and pressing Close left
    /// the night open, with the window saying it was wrapped up.
    /// </summary>
    private void CloseDayFromChecklist(string? dayId)
    {
        if (dayId is null || _raceEvents.Get(dayId) is not { IsLegacy: false, IsOpen: true } raceDay)
        {
            ReloadCloseNightSoon();
            return;
        }

        IWin32Window owner = _closeNight is { IsDisposed: false } window ? window : this;

        if (!RaceDayEventControl.AskToCloseDay(owner, raceDay, _rounds))
        {
            return;
        }

        // Closing the current day leaves none current; the undo makes it
        // current again only if nothing else has been since - as Setup's does.
        var wasActive = string.Equals(_raceEvents.Active?.Id, dayId, StringComparison.Ordinal);

        _undo.Capture($"Close race day '{raceDay.DisplayName}'", () =>
        {
            _raceEvents.Reopen(dayId);

            if (wasActive && _raceEvents.Active is null && _raceEvents.Get(dayId) is not null)
            {
                _raceEvents.SetActive(dayId);
            }

            if (!IsDisposed)
            {
                RefreshCurrentPage();
                _closeNight?.Reload();
            }
        });

        _raceEvents.Close(dayId);
        RefreshCurrentPage();
        OnClientRawMessage($"{AppTime.LogStampNow()}  [program] Closing checklist: closed race day {raceDay.DisplayName}");
        ReloadCloseNightSoon();
    }

    /// <summary>
    /// Reads the closing checklist again once the click that got here has
    /// finished: reading it now would rebuild its rows, and dispose the very
    /// button or box whose click is still running.
    /// </summary>
    private void ReloadCloseNightSoon()
    {
        if (!IsDisposed && IsHandleCreated)
        {
            BeginInvoke(() => _closeNight?.Reload());
        }
    }

    /// <summary>The button beside a line of the closing checklist: the screen that sorts it, or for the backup, a backup.</summary>
    private async void CloseNightGo(RaceProgramControl program, CloseNightKind kind, string? dayId)
    {
        switch (kind)
        {
            case CloseNightKind.Rentals:
                GoToPage("Rentals");
                break;

            case CloseNightKind.Money:
                GoToPage("Race Day");
                program.ShowEntriesTab();
                break;

            case CloseNightKind.Website:
            case CloseNightKind.NightEmails:
                GoToPage("Club Website");
                break;

            // The Race video card is on the Stream page (28 Nov 2026, stream setup plan S1.1).
            case CloseNightKind.Video:
                GoToPage("Stream");
                break;

            case CloseNightKind.CloseDay:
                CloseDayFromChecklist(dayId);
                break;

            case CloseNightKind.Backup:
                // A backup now, to the usual folder - the same zip Backup &
                // Restore's Back Up Now makes. Ticked off once it's taken.
                try
                {
                    var folder = BackupService.SafeBackupFolder(_settings.AutoBackupFolder);
                    var secrets = BackupService.CaptureSecrets();
                    var path = await Task.Run(() => BackupService.CreateBackup(folder, automatic: false, secrets));
                    OnClientRawMessage($"{AppTime.LogStampNow()}  [program] Closing checklist: backed up to {path}");
                    program.TickClosingItem("backup", true, dayId);
                    _closeNight?.Reload();
                }
                catch (Exception ex)
                {
                    OnClientRawMessage($"{AppTime.LogStampNow()}  [program] Closing checklist: backup failed: {ex.Message}");
                    MessageBox.Show(this, "The backup couldn't be taken: " + ex.Message, "Close the Night", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }

                break;
        }
    }
}
