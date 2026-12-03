namespace HeatCaller;

/// <summary>
/// Drivers' name clips, sent to the relay for their own night pages
/// (co-announcer plan, phase 3c) - see NameClips.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): a family hears how HeatCaller says the name
/// and can say "not quite" before the first heat. Rendered here, in the
/// room's voice, a few names at a time, only between races with the voice
/// idle, so race calls are never kept waiting; each clip is sent once and
/// sent again only when the words or the voice change. With the club's tick
/// off, the relay is asked to drop them all until it says they're gone.
/// When to do what is NameClips.PassNow and NameClips.PickToSend.
/// </remarks>
public partial class MainForm
{
    /// <summary>How often the clips are looked at.</summary>
    private static readonly TimeSpan NameClipsEvery = TimeSpan.FromMinutes(2);

    /// <summary>The most clips rendered and sent in one pass, so a full check-in is spread out.</summary>
    private const int NameClipsPerPass = 4;

    /// <summary>The longest one name may take to render before it is left for later.</summary>
    private static readonly TimeSpan NameClipRenderLimit = TimeSpan.FromSeconds(30);

    private DateTime _nameClipsDueUtc = DateTime.MinValue;
    private int _nameClipping;

    /// <summary>The relay has said every clip is gone since the tick went off, or since this run began. Set off a thread pool thread; read on the UI one.</summary>
    private volatile bool _nameClipsRemovedSinceOff;

    private string? _nameClipProblemSaid;

    /// <summary>Clips rendered this session, by key, so a name the relay lost isn't rendered again.</summary>
    private readonly Dictionary<string, byte[]> _nameClipsMade = new(StringComparer.Ordinal);

    /// <summary>Clip keys that couldn't be made or sent, waiting before they are tried again.</summary>
    private readonly Dictionary<string, NameClipMiss> _nameClipMisses = new(StringComparer.Ordinal);

    partial void RosterTickNameClips()
    {
        var now = DateTime.UtcNow;

        if (now < _nameClipsDueUtc || _closingDown)
        {
            return;
        }

        _nameClipsDueUtc = now + NameClipsEvery;
        var wanted = _settings.DriversCheckTheirName && _settings.RelayDriverRequests && _settings.PublishDriverNightsToTheRelay && _settings.RelayEnabled;

        if (wanted)
        {
            _nameClipsRemovedSinceOff = false;
        }

        switch (NameClips.PassNow(wanted, _settings.RelayEnabled, _nameClipsRemovedSinceOff, _race.State, _announcer.VoiceIsFree))
        {
            case NameClipsStep.RemoveAll:
                _ = RemoveAllNameClipsAsync();
                return;

            case NameClipsStep.Send:
                break;

            default:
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

    private async Task RemoveAllNameClipsAsync()
    {
        if (Interlocked.Exchange(ref _nameClipping, 1) == 1)
        {
            return;
        }

        try
        {
            if (await _relayPublisher.RemoveNameClipsAsync(null))
            {
                _nameClipsRemovedSinceOff = true;
            }
        }
        catch
        {
            // Asked again next pass.
        }
        finally
        {
            Interlocked.Exchange(ref _nameClipping, 0);
        }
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
                // WHY (3 Dec 2026, review of phase 3c): a relay that won't
                // list them (one not redeployed since name clips, or a sign-in
                // it refuses) ended every pass with nothing said, so a club
                // ticked the box and nothing ever happened.
                SayNameClipProblem("the relay won't list them - if it hasn't been updated since 3 December 2026, redeploy it");
                return;
            }

            var wanted = drivers.Select(d => (d.Badge, d.Key)).ToList();

            foreach (var badge in NameClips.ToRemove(wanted, held))
            {
                await _relayPublisher.RemoveNameClipsAsync(badge);
            }

            var sent = 0;
            string? problem = null;
            var now = DateTime.UtcNow;
            var misses = new Dictionary<string, NameClipMiss>(_nameClipMisses, StringComparer.Ordinal);

            foreach (var (badge, key) in NameClips.PickToSend(NameClips.ToSend(wanted, held), misses, now, NameClipsPerPass))
            {
                // Checked again before each: a race may have been staged meanwhile.
                if (!NameClips.RendersNow(_race.State, _announcer.VoiceIsFree) || _closingDown)
                {
                    break;
                }

                var driver = drivers.First(d => d.Badge == badge).Driver;

                try
                {
                    if (!_nameClipsMade.TryGetValue(key, out var mp3))
                    {
                        using var limit = new CancellationTokenSource(NameClipRenderLimit);
                        mp3 = await _announcer.RenderNameForPhoneAsync(NameChecks.HeardNow(driver, ear), limit.Token) ?? Array.Empty<byte>();

                        // WHY (3 Dec 2026, review of phase 3c): the words and
                        // the voice are read again by the render, so a voice
                        // changed in between put the new voice's audio under
                        // the old key. A clip whose key has moved is dropped.
                        if (!string.Equals(NameClips.KeyNow(driver, ear), key, StringComparison.Ordinal))
                        {
                            continue;
                        }

                        if (mp3.Length == 0 || mp3.Length > NameClips.MaxBytes)
                        {
                            problem ??= "the voice couldn't say a name just now";
                            NoteNameClipMiss(key);
                            continue;
                        }

                        _nameClipsMade[key] = mp3;
                    }

                    if (await _relayPublisher.UploadNameClipAsync(badge, key, mp3) is { } refused)
                    {
                        problem ??= refused;
                        NoteNameClipMiss(key);
                        continue;
                    }

                    _nameClipMisses.Remove(key);
                    sent++;
                }
                catch (Exception ex)
                {
                    problem ??= ex.Message;
                    NoteNameClipMiss(key);
                }
            }

            if (sent > 0)
            {
                OnClientRawMessage($"{AppTime.LogStampNow()}  [names] Sent the relay {Plural.Of(sent, "name clip")} for drivers to check how their name is said.");
            }

            if (problem is not null)
            {
                SayNameClipProblem(problem);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _nameClipping, 0);
        }
    }

    private void NoteNameClipMiss(string key) =>
        _nameClipMisses[key] = NameClips.Missed(_nameClipMisses.GetValueOrDefault(key), DateTime.UtcNow);

    /// <summary>Said once, not every two minutes while it keeps failing the same way.</summary>
    private void SayNameClipProblem(string problem)
    {
        if (string.Equals(problem, _nameClipProblemSaid, StringComparison.Ordinal))
        {
            return;
        }

        _nameClipProblemSaid = problem;
        OnClientRawMessage($"{AppTime.LogStampNow()}  [names] A name clip for drivers' phones could not be sent - {problem}. Tried again later.");
    }
}
