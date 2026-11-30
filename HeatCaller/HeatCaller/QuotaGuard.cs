namespace HeatCaller;

/// <summary>What QuotaGuard says about trying a YouTube call now.</summary>
internal enum QuotaVerdict
{
    /// <summary>Go ahead.</summary>
    Go,

    /// <summary>Wait until QuotaGuard.WaitUntil before trying again (backing off after errors).</summary>
    Wait,

    /// <summary>Three retries of this call in the last minute already: don't try again yet.</summary>
    TooManyRetries,

    /// <summary>YouTube's daily quota is gone: fall back to pasting the link (Tier 1).</summary>
    QuotaGone,
}

/// <summary>
/// QUOTA GUARD (28 Nov 2026, stream setup plan S5.11, network review N3).
///
/// WHY: HeatCaller's Google project has one daily quota shared by every
/// club, and a desktop app's client id can always be pulled out of it. One
/// laptop stuck in a loop - a bad Wi-Fi night with every call failing -
/// could use up the day for every club. So each call (by name) backs off,
/// doubling the wait after each error with jitter, is never retried more
/// than three times a minute, and once YouTube says the quota itself is
/// gone (quotaExceeded, dailyLimitExceeded) every call stops and the
/// caller falls back to Tier 1 ("paste the link tonight").
///
/// Rate-limit reasons (rateLimitExceeded, userRateLimitExceeded) are only
/// "slow down", so they back off and never latch.
///
/// Pure bookkeeping: the caller passes the time on a monotonic clock (N1:
/// Windows can jump the wall clock mid-night when it syncs) and the jitter
/// source is injected, so the tests never sleep.
/// </summary>
internal sealed class QuotaGuard
{
    /// <summary>The wait after the first error. Doubled after each one after it.</summary>
    internal static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(2);

    /// <summary>The wait never grows past this.</summary>
    internal static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);

    /// <summary>The window MostRetriesAMinute counts over.</summary>
    internal static readonly TimeSpan RetryWindow = TimeSpan.FromMinutes(1);

    /// <summary>Never more than this many retries of one call in RetryWindow (S5.11).</summary>
    internal const int MostRetriesAMinute = 3;

    private readonly object _gate = new();
    private readonly Func<double> _jitter;
    private readonly Dictionary<string, CallState> _calls = new(StringComparer.Ordinal);

    private sealed class CallState
    {
        public int Failures;
        public TimeSpan WaitUntil;
        public readonly List<TimeSpan> Retries = new();
    }

    /// <param name="jitter">A number from 0 to 1 for each wait; Random.Shared.NextDouble when null.</param>
    public QuotaGuard(Func<double>? jitter = null)
    {
        _jitter = jitter ?? Random.Shared.NextDouble;
    }

    /// <summary>True once YouTube has said the day's quota is gone. Stays so until Reset.</summary>
    public bool QuotaGone { get; private set; }

    /// <summary>Raised once, when the quota goes.</summary>
    public event Action? QuotaWentAway;

    /// <summary>When <paramref name="call"/> may next be tried, on the caller's monotonic clock.</summary>
    public TimeSpan WaitUntil(string call)
    {
        lock (_gate)
        {
            return _calls.TryGetValue(call, out var state) ? state.WaitUntil : TimeSpan.Zero;
        }
    }

    /// <summary>
    /// Whether <paramref name="call"/> may be tried at <paramref name="now"/>.
    /// A Go after an error counts as a retry, so ask only when about to send.
    /// </summary>
    public QuotaVerdict May(string call, TimeSpan now)
    {
        lock (_gate)
        {
            if (QuotaGone)
            {
                return QuotaVerdict.QuotaGone;
            }

            if (!_calls.TryGetValue(call, out var state) || state.Failures == 0)
            {
                return QuotaVerdict.Go;
            }

            if (now < state.WaitUntil)
            {
                return QuotaVerdict.Wait;
            }

            state.Retries.RemoveAll(at => now - at >= RetryWindow);

            if (state.Retries.Count >= MostRetriesAMinute)
            {
                return QuotaVerdict.TooManyRetries;
            }

            state.Retries.Add(now);
            return QuotaVerdict.Go;
        }
    }

    /// <summary>
    /// Whether <paramref name="call"/> may be sent at <paramref name="now"/>
    /// for a director's own press (Go live, Stop): Go unless the day's quota
    /// is gone. Ask only after May has said Wait or TooManyRetries, and only
    /// once for each press.
    /// WHY (30 Nov 2026, bug hunt 26 #19): a call's backoff is kept by its
    /// name, and the director's Go live and Stop use the same name as the
    /// unattended "is it live yet?" asking. A few minutes of dead Wi-Fi while
    /// waiting left a wait of up to five minutes, and once the internet was
    /// back a Go live or a Stop was refused without ever being sent. The
    /// backoff is there so a laptop left alone can't use up every club's
    /// allowance; one send for a press by a person does not do that. It is
    /// counted with the retries, the wait is left as it was, and if it fails
    /// the backoff goes on from where it was.
    /// </summary>
    public QuotaVerdict MayForAPress(string call, TimeSpan now)
    {
        lock (_gate)
        {
            if (QuotaGone)
            {
                return QuotaVerdict.QuotaGone;
            }

            if (_calls.TryGetValue(call, out var state) && state.Failures > 0)
            {
                state.Retries.RemoveAll(at => now - at >= RetryWindow);
                state.Retries.Add(now);
            }

            return QuotaVerdict.Go;
        }
    }

    /// <summary>The call failed in a way worth trying again later (a dropped connection, a 5xx, a rate limit).</summary>
    public void Failed(string call, TimeSpan now)
    {
        lock (_gate)
        {
            if (!_calls.TryGetValue(call, out var state))
            {
                state = new CallState();
                _calls[call] = state;
            }

            state.Failures++;
            state.WaitUntil = now + WaitAfter(state.Failures, _jitter());
        }
    }

    /// <summary>The call worked: its backoff starts again from the beginning.</summary>
    public void Succeeded(string call)
    {
        lock (_gate)
        {
            _calls.Remove(call);
        }
    }

    /// <summary>YouTube said quotaExceeded or dailyLimitExceeded.</summary>
    public void QuotaUsedUp()
    {
        bool first;

        lock (_gate)
        {
            first = !QuotaGone;
            QuotaGone = true;
        }

        if (first)
        {
            QuotaWentAway?.Invoke();
        }
    }

    /// <summary>A new day's quota (or a test): everything may be tried again.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            QuotaGone = false;
            _calls.Clear();
        }
    }

    /// <summary>
    /// The wait after the <paramref name="failures"/>th error in a row:
    /// FirstWait doubled each time, capped at LongestWait, then "equal
    /// jitter" - half of it fixed, the other half random - so a room full of
    /// laptops that failed together don't all come back on the same second.
    /// </summary>
    internal static TimeSpan WaitAfter(int failures, double jitter)
    {
        if (failures <= 0)
        {
            return TimeSpan.Zero;
        }

        var doubled = FirstWait.TotalSeconds * Math.Pow(2, Math.Min(failures - 1, 20));
        var capped = Math.Min(doubled, LongestWait.TotalSeconds);
        var j = Math.Clamp(jitter, 0, 1);
        return TimeSpan.FromSeconds(capped / 2 + capped / 2 * j);
    }

    /// <summary>True for the reasons that mean the day's quota is gone (S5.11), not just "slow down".</summary>
    internal static bool IsQuotaGone(string? reason) =>
        reason is "quotaExceeded" or "dailyLimitExceeded";

    /// <summary>True for the reasons that only mean "slow down": back off, never latch.</summary>
    internal static bool IsRateLimit(string? reason) =>
        reason is "rateLimitExceeded" or "userRateLimitExceeded";
}
