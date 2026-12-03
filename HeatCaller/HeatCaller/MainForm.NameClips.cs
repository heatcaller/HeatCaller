namespace HeatCaller;

/// <summary>
/// Drivers' name clips, sent to the relay for their own night pages
/// (co-announcer plan, phase 3c) - see NameClips.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): a family hears how HeatCaller says the name
/// and can say "not quite" before the first heat. Rendered here, in the
/// room's voice, one name at a time and never while a race is running, so
/// race calls are never kept waiting; each clip is sent once and sent again
/// only when the words or the voice change. With the club's tick off, the
/// relay is asked to drop them all.
/// </remarks>
public partial class MainForm
{
    /// <summary>How often the clips are looked at.</summary>
    private static readonly TimeSpan NameClipsEvery = TimeSpan.FromMinutes(2);

    /// <summary>The most clips rendered and sent in one pass, so a full check-in is spread out.</summary>
    private const int NameClipsPerPass = 4;

    private DateTime _nameClipsDueUtc = DateTime.MinValue;
    private int _nameClipping;
    private bool? _nameClipsWantedLast;
    private string? _nameClipProblemSaid;

    /// <summary>Clips rendered this session, by key, so a name the relay lost isn't rendered again.</summary>
    private readonly Dictionary<string, byte[]> _nameClipsMade = new(StringComparer.Ordinal);

    partial void RosterTickNameClips()
    {
        var now = DateTime.UtcNow;

        if (now < _nameClipsDueUtc || _closingDown)
        {
            return;
        }

        _nameClipsDueUtc = now + NameClipsEvery;
        var wanted = _settings.DriversCheckTheirName && _settings.RelayDriverRequests && _settings.PublishDriverNightsToTheRelay && _settings.RelayEnabled;

        // Off: the relay drops them all, once.
        if (!wanted)
        {
            if (_nameClipsWantedLast == true)
            {
                _ = _relayPublisher.RemoveNameClipsAsync(null);
            }

            _nameClipsWantedLast = wanted;
            return;
        }

        _nameClipsWantedLast = wanted;

        if (_race.State == RaceState.Racing)
        {
            return;
        }

        var ear = NameEarForDesk();
        var badgeOf = DriverLiveBadgeMap();
        var drivers = DriversCheckedInTonight()
            .Where(d => d is not null && !string.IsNullOrWhiteSpace(d.SpokenName) && badgeOf.ContainsKey(d.Transponder.Trim()))
            .Select(d => (Driver: d!, Badge: badgeOf[d!.Transponder.Trim()], Key: NameClips.KeyNow(d!, ear)))
            .ToList();

        _ = SendNameClipsAsync(drivers, ear);
    }

    private async Task SendNameClipsAsync(IReadOnlyList<(DriverProfile Driver, string Badge, string Key)> drivers, NameEar ear)
    {
        if (Interlocked.Exchange(ref _nameClipping, 1) == 1)
        {
            return;
        }

        try
        {
            if (await _relayPublisher.NameClipKeysAsync() is not { } held)
            {
                return;
            }

            var wanted = drivers.Select(d => (d.Badge, d.Key)).ToList();

            foreach (var badge in NameClips.ToRemove(wanted, held))
            {
                await _relayPublisher.RemoveNameClipsAsync(badge);
            }

            var sent = 0;
            string? problem = null;

            foreach (var (badge, key) in NameClips.ToSend(wanted, held).Take(NameClipsPerPass))
            {
                // Checked again before each: a race may have started meanwhile.
                if (_race.State == RaceState.Racing || _closingDown)
                {
                    break;
                }

                var driver = drivers.First(d => d.Badge == badge).Driver;

                try
                {
                    if (!_nameClipsMade.TryGetValue(key, out var mp3))
                    {
                        mp3 = await _announcer.RenderNameForPhoneAsync(NameChecks.HeardNow(driver, ear)) ?? Array.Empty<byte>();

                        if (mp3.Length == 0 || mp3.Length > NameClips.MaxBytes)
                        {
                            problem ??= "the voice couldn't say a name just now";
                            continue;
                        }

                        _nameClipsMade[key] = mp3;
                    }

                    if (await _relayPublisher.UploadNameClipAsync(badge, key, mp3) is { } refused)
                    {
                        problem ??= refused;
                        continue;
                    }

                    sent++;
                }
                catch (Exception ex)
                {
                    problem ??= ex.Message;
                }
            }

            if (sent > 0)
            {
                OnClientRawMessage($"{AppTime.LogStampNow()}  [names] Sent the relay {Plural.Of(sent, "name clip")} for drivers to check how their name is said.");
            }

            // Said once, not every two minutes while it keeps failing the same way.
            if (problem is not null && !string.Equals(problem, _nameClipProblemSaid, StringComparison.Ordinal))
            {
                _nameClipProblemSaid = problem;
                OnClientRawMessage($"{AppTime.LogStampNow()}  [names] A name clip for drivers' phones could not be sent - {problem}. Tried again later.");
            }
        }
        finally
        {
            Interlocked.Exchange(ref _nameClipping, 0);
        }
    }
}
