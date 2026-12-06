using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HeatCaller;

/// <summary>
/// A small embedded web server serving pages on the local network:
///
///   /        - a list of the pages below (WebServerService.Index).
///   /overlay - the results table, see-through, for an OBS browser source.
///              Live Results and the phone coach page were taken off the
///              LAN on 13 Nov 2026; this is all that is left of them.
///   /remote  - race control from a phone, so whoever's running the race
///              can throw flags while standing at the track instead of
///              being tethered to the laptop.
///   /checkin - sign-on from a phone. Drivers find their own name and tap
///              it, which is the half of check-in that does not need
///              somebody standing at the laptop doing it for them. Since
///              26 Oct 2026 each tap needs that driver's own personal
///              PIN (see _racerPinChecks).
///   /manage  - the race-day manager: set up the day, entries and
///              check-in, the programme, race control and results, from a
///              phone on the track's own Wi-Fi. One JSON endpoint
///              (/api/manage) behind the manager PIN; see RaceDayService
///              and raceday-protocol.md for what it can do.
///
/// Built on HttpListener (part of .NET itself) rather than pulling in a
/// full web framework - the surface here is a handful of endpoints, and
/// avoiding another dependency keeps the app's footprint small.
///
/// IMPORTANT: binding to a network-visible address on Windows normally
/// requires either administrator rights or a one-time URL reservation.
/// Start() surfaces that clearly rather than failing silently - see the
/// UrlReservationHint below.
/// </summary>
public sealed partial class WebServerService
{
    private readonly RaceTiming _race;
    private readonly ProfileStore _profiles;
    private readonly DayScheduleStore? _schedule;
    private readonly SponsorStore? _sponsors;
    private readonly AppSettings? _settings;
    private readonly KpiTracker _kpiTracker = new();
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;

    /// <summary>Raised for log-worthy events (started, stopped, errors) so the host can surface them in the console.</summary>
    public event Action<string>? StatusMessage;

    /// <summary>
    /// Carries out a race-control action the remote page asked for, and says
    /// what became of it. The host supplies this rather than this service
    /// calling RaceControlSession directly, because those actions have to run
    /// on the UI thread and go through the same paths as the on-screen
    /// buttons (which also handle things like cancelling a pending
    /// auto-start).
    ///
    /// The second argument is "force": the phone has asked its user whether
    /// to stage over a running race and been told yes. Without it - which is
    /// how every press arrives the first time - a stage or countdown over a
    /// running race is answered with that question (409 with "confirm")
    /// rather than run, and the page sends it again with force=1 on a yes.
    /// See HandleCommand.
    ///
    /// The third is the race that yes was about - the session generation the
    /// question carried, sent back by the page as raceGeneration - or null
    /// from a page that does not send it, which is trusted as before. A yes
    /// about one race must not abandon another that went green meanwhile.
    ///
    /// Called on the request's own thread-pool thread (see DispatchRequest),
    /// never the UI thread, and it may block for a few seconds: the host
    /// hands the command to the UI thread and waits for Race Control to
    /// finish with it, and the phone's answer waits with it.
    ///
    /// It replaces CommandReceived and CommandAccepted, which could only say
    /// whether a command had been handed to the UI thread. The phone was told
    /// "GREEN sent" for a command Race Control then refused - Stage during
    /// practice, a checkered with no race running - and whoever was holding
    /// it had no way to know.
    /// </summary>
    public Func<string, bool, int?, RemoteCommandOutcome>? RunCommand { get; set; }

    /// <summary>
    /// Call Up's right-click choices for the phone remote's MORE CALLS (see
    /// RemoteCalls), or null when the laptop couldn't answer in time. Called
    /// on the request's own thread; the host asks Race Control on the UI
    /// thread and waits for it, as for RunCommand.
    /// </summary>
    internal Func<IReadOnlyList<RemoteCall>?>? CallMenu { get; set; }

    /// <summary>
    /// The race Race Control has in hand - "Q2 Heat 1 (Stock Buggy)" - for
    /// the phone remote to say what its buttons are about to act on (27 Sep
    /// 2026). Asked on the UI thread as the LAN copy of the live state is
    /// built. Never in the relay's copy.
    /// </summary>
    public Func<string>? RaceInHand { get; set; }

    /// <summary>
    /// The races still to run, in order, for phones following a driver -
    /// when is their next race and where do they grid (PhoneFollow). Asked
    /// on the UI thread as the LAN copy of the live state is built. Never in
    /// the relay's public copy - only, per badge, in the relay's private
    /// driverlive (22 Oct 2026, driver experience), which is reachable with
    /// that driver's own badge alone.
    /// </summary>
    public Func<IReadOnlyList<UpcomingRace>>? UpcomingRaces { get; set; }

    /// <summary>
    /// Every marshal corner of the race day (MarshalAssigner.DutiesForDay),
    /// for the stream's Between races screen (overlay plan 6.7): who marshals
    /// the next races. A frozen feed threaded, like UpcomingRaces.
    /// </summary>
    public Func<IReadOnlyList<MarshalAssigner.MarshalDuty>>? MarshalDuties { get; set; }

    /// <summary>
    /// Tonight's most improved driver (MostImprovedTonight), for the stream's
    /// between-races cards. A frozen feed threaded, like MarshalDuties.
    /// </summary>
    public Func<MostImprovedTonight.Pick?>? MostImproved { get; set; }

    /// <summary>
    /// Where each driver would qualify overall if the heat ended now
    /// (QualifyingProjector), for the Qual column on these pages and the
    /// stream tower's Overall mode (overlay plan 6.4). Null outside a
    /// qualifier. A frozen feed threaded, like UpcomingRaces.
    /// </summary>
    public Func<IReadOnlyDictionary<string, QualifyingProjector.Slot>?>? QualifyingProjection { get; set; }

    /// <summary>The projection now, or null - never a throw for the board's sake.</summary>
    private IReadOnlyDictionary<string, QualifyingProjector.Slot>? ProjectionNow()
    {
        try
        {
            return QualifyingProjection?.Invoke();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// The live track map - the line and every car on it - for the Live
    /// Results page's Track page. Asked on the UI thread as the LAN copy of
    /// the live state is built. Never in the relay's copy.
    /// </summary>
    public Func<(TrackLine? Line, IReadOnlyList<TrackPositions.Car> Cars)>? TrackMap { get; set; }

    /// <summary>
    /// The championship as it would stand if the race on track ended now
    /// (ChampionshipLive), for the broadcast graphics - null when no race that
    /// counts towards one is on. Asked on the UI thread as the LAN copy of
    /// the live state is built. Never in the relay's copy.
    /// </summary>
    public Func<IfItEndedNow?>? IfItEndedNow { get; set; }

    /// <summary>
    /// The last few lines the announcer said, oldest first, for the
    /// captions strip on the OBS overlay and the broadcast graphics with
    /// ?captions=1 (22 Oct 2026, driver experience, item 9). Set by
    /// MainForm.WiFiExtras from CaptionLog.Shared. The text as heard, full
    /// names and all: the LAN pages are in the room, where the PA has
    /// already said it. Never in the relay's copy - that has its own,
    /// redacted, captions document.
    /// WHY (23 Nov 2026, bug hunt 24): but these captions are read only by
    /// the stream's pages, so juniors are put in them by the junior rule
    /// before they go out (ShortenJuniorsInCaptions) - whole lines, real and
    /// Announcer names alike.
    /// </summary>
    public Func<IReadOnlyList<CaptionLine>>? Captions { get; set; }

    /// <summary>Lines of captions the LAN state carries: the strip shows the newest, and four covers a page that missed a poll or two.</summary>
    internal const int CaptionsInState = 4;

    private volatile bool _hostReady;

    /// <summary>
    /// Whether the host window is up and able to act on a command or a
    /// check-in. Set by the host once it has been shown, cleared as it
    /// closes.
    ///
    /// Until then a request would be answered "ok" and then dropped on the
    /// floor, because there is no UI thread yet to hand it to - a phone
    /// saying "GREEN sent" for a flag that never flew. Refusing with a 503
    /// tells the truth instead.
    /// </summary>
    public bool HostReady
    {
        get => _hostReady;
        set => _hostReady = value;
    }

    /// <summary>One driver as the check-in page sees them.</summary>
    public sealed record CheckInEntry(string Transponder, string Name, string ClassName, bool CheckedIn);

    /// <summary>
    /// The roster as the check-in page is served it: each driver under an
    /// opaque id rather than their transponder, and the way back from one
    /// to the other.
    ///
    /// The ids exist because the roster is readable by any phone on the
    /// Wi-Fi, and a transponder number next to a name is a tracking key -
    /// it follows somebody from meeting to meeting, and it is also exactly
    /// what a spoofed decoder pass needs. An HMAC under a key made fresh
    /// every time the server starts says nothing about the transponder and
    /// cannot be carried from one meeting to the next.
    /// </summary>
    private sealed record RosterView(
        IReadOnlyList<CheckInEntry> Entries,
        IReadOnlyList<string> Ids,
        IReadOnlyDictionary<string, CheckInEntry> ById);

    private static readonly RosterView EmptyRoster = new(
        Array.Empty<CheckInEntry>(),
        Array.Empty<string>(),
        new Dictionary<string, CheckInEntry>(StringComparer.Ordinal));

    /// <summary>
    /// The roster the check-in page serves, published by the host.
    ///
    /// A SNAPSHOT rather than a reference to CheckInStore, and this is the
    /// important part: requests are handled on thread-pool threads while
    /// the app edits the same stores on the UI thread. CheckInStore is
    /// backed by plain dictionaries and sets - reading one while the UI
    /// thread adds to it is a data race, and the fact that it would
    /// usually get away with it is exactly what makes that kind of bug
    /// turn up once, at an event, and never in testing.
    ///
    /// Publishing an immutable list instead means the only thing shared
    /// across threads is a reference, and swapping a reference is atomic.
    /// </summary>
    private volatile IReadOnlyList<CheckInEntry> _roster = Array.Empty<CheckInEntry>();

    /// <summary>The roster under its opaque ids. Rebuilt whenever the roster or the key changes; see RosterView.</summary>
    private volatile RosterView _rosterView = EmptyRoster;

    /// <summary>The key the roster ids are made with. Replaced on every Start, so an id seen at one meeting means nothing at the next.</summary>
    private volatile byte[] _rosterKey = RandomNumberGenerator.GetBytes(32);

    /// <summary>
    /// Raised when a phone asks to check somebody in or out. Handled by the
    /// host on the UI thread, for the same reason RunCommand is - the
    /// stores belong to that thread.
    /// </summary>
    public event Action<string, bool>? CheckInRequested;

    /// <summary>
    /// Held while _roster and _rosterView are REPLACED - never while they
    /// are read, which stays a plain read of one reference. Replacing
    /// happens from two threads: the host publishing from the UI thread,
    /// and AssumeCheckIn on a request thread, and without this AssumeCheckIn
    /// could check "nobody has published since" and then write its guess
    /// over a roster the host published in between.
    /// </summary>
    private readonly object _rosterGate = new();

    /// <summary>
    /// Why a phone's check-in is refused because the current race day is
    /// closed, or null when it is open. Published with the roster - see
    /// PublishRoster.
    ///
    /// Bug hunt 14 (7 Nov 2026): a phone tapping in on a closed day was
    /// answered "ok" and shown "checked in" while the laptop refused the
    /// change (MainForm.ApplyPhoneCheckIn) - so the driver walked off
    /// thinking they were in. The request thread cannot ask the event store
    /// itself (it belongs to the UI thread), so the host says so here.
    /// </summary>
    private volatile string? _checkInDayClosedReason;

    /// <summary>
    /// Hands the check-in page a fresh roster, and why the day it is for is
    /// closed (null while it is open). Called from the UI thread.
    /// </summary>
    public void PublishRoster(IReadOnlyList<CheckInEntry> roster, string? dayClosedReason = null)
    {
        lock (_rosterGate)
        {
            _roster = roster;
            _rosterView = BuildRosterView(roster, _rosterKey);
            _checkInDayClosedReason = dayClosedReason;
        }
    }

    private static RosterView BuildRosterView(IReadOnlyList<CheckInEntry> roster, byte[] key)
    {
        var ids = new List<string>(roster.Count);
        var byId = new Dictionary<string, CheckInEntry>(StringComparer.Ordinal);

        foreach (var entry in roster)
        {
            var id = RosterId(key, entry.Transponder);
            ids.Add(id);

            // A collision in 64 bits is not going to happen on a club
            // roster, but if it did, the first driver keeps the id rather
            // than a tap on one checking in the other.
            byId.TryAdd(id, entry);
        }

        return new RosterView(roster, ids, byId);
    }

    /// <summary>
    /// The key the public board's row tags are made with (29 Oct 2026,
    /// spoken laps on My Night). Its own key, not the roster's, so a tag on
    /// the public board can never be matched against a check-in id. Made
    /// once per run, so a driver's tag holds all evening.
    /// </summary>
    private readonly byte[] _relayRowKey = RandomNumberGenerator.GetBytes(32);

    /// <summary>
    /// The tag a car's row carries on the relay's public board: sixteen hex
    /// characters that say nothing about the transponder. The driver's own
    /// night page gets the same tags in their private live entry
    /// (DriverLive), which is how it finds their row on the board without
    /// going by name. Null for a blank transponder.
    /// </summary>
    public string? RelayRowTag(string? transponder) =>
        string.IsNullOrWhiteSpace(transponder) ? null : RosterId(_relayRowKey, transponder);

    /// <summary>Sixteen hex characters of HMAC. Case and spacing in the transponder do not change it.</summary>
    private static string RosterId(byte[] key, string transponder)
    {
        var hash = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(transponder.Trim().ToUpperInvariant()));
        return Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
    }

    public bool IsRunning => _listener?.IsListening == true;
    public int Port { get; private set; }

    /// <summary>
    /// Running, but for this laptop only: Windows hasn't given HeatCaller
    /// permission to accept connections from other devices yet, so it listens
    /// on localhost alone (1 Dec 2026, plans/stream-network-setup-plan.md
    /// D3). OBS on this laptop works; phones, an OBS PC and a standby PC don't.
    /// </summary>
    public bool ThisLaptopOnly { get; private set; }

    /// <summary>Running where phones, an OBS PC and a standby PC can reach it.</summary>
    public bool ReachableByOthers => IsRunning && !ThisLaptopOnly;

    /// <summary>The Start Server status while <see cref="ThisLaptopOnly"/>.</summary>
    internal const string ThisLaptopOnlyWords =
        "Running for this laptop only: phones and other PCs can't reach it until Windows gives permission. Press Set up phone pages.";

    /// <summary>
    /// What to listen on: every address, then (only when Windows refused that
    /// for want of permission) localhost alone. Pure, for the tests.
    /// WHY (1 Dec 2026, Asher: "heatcaller should recognize that and fix it
    /// automatically"): a refused start used to be a dialog of netsh commands
    /// and no server at all, so a fresh install couldn't even stream from OBS
    /// on this laptop - which needs no permission, because localhost does not.
    /// </summary>
    internal static string? FallbackPrefix(int port, int refusedWith) =>
        refusedWith == 5 ? $"http://localhost:{port}/" : null;

    /// <summary>
    /// Opens a this-laptop-only server to other devices, once Windows has
    /// given the permission: the every-address prefix is added to the
    /// listener that is already running, which registers it at once (checked
    /// 1 Dec 2026), so phones with a page open, the roster ids and the PIN
    /// lockouts all carry on - a Stop and Start would have wiped them.
    /// True when it is reachable by others after.
    /// </summary>
    public bool OpenToOtherDevices(out string? error)
    {
        error = null;

        if (!ThisLaptopOnly || _listener is not { IsListening: true } listener)
        {
            return ReachableByOthers;
        }

        try
        {
            listener.Prefixes.Add($"http://+:{Port}/");
            ThisLaptopOnly = false;
            StatusMessage?.Invoke($"[web] Phones and other PCs can reach the server now: {LocalUrl()}");
            return true;
        }
        catch (Exception ex) when (ex is HttpListenerException or InvalidOperationException or ObjectDisposedException)
        {
            error = ex.Message;
            return false;
        }
    }

    // Who has asked this server for anything lately, by address (never
    // loopback), and when a device other than this laptop last asked for a
    // stream page (an overlay, its layout check, the stream sound). The
    // proof that an OBS on a second PC really gets the graphics: the OBS link
    // is the laptop calling OBS, so it says nothing about the other way
    // (plans/stream-network-setup-plan.md section 4).
    private readonly ConcurrentDictionary<IPAddress, long> _seenFrom = new();
    private long _streamPageFromElsewhereTicks;

    /// <summary>When any of <paramref name="addresses"/> last asked this server for anything, or null.</summary>
    public DateTime? LastAskedFrom(IEnumerable<IPAddress> addresses)
    {
        long best = 0;

        foreach (var address in addresses)
        {
            if (_seenFrom.TryGetValue(Plain(address), out var ticks) && ticks > best)
            {
                best = ticks;
            }
        }

        return best == 0 ? null : new DateTime(best, DateTimeKind.Utc);
    }

    /// <summary>When a device other than this laptop last asked for a stream page, or null.</summary>
    public DateTime? LastStreamPageFromElsewhere =>
        Interlocked.Read(ref _streamPageFromElsewhereTicks) is var t and > 0 ? new DateTime(t, DateTimeKind.Utc) : null;

    private static IPAddress Plain(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    /// <summary>Whether a path is one OBS asks for and a phone doesn't (an overlay, its layout check, the old broadcast graphics, the stream sound). Pure; paths as HandleRequest has them, lower case with no trailing slash.</summary>
    internal static bool IsStreamPagePath(string path) =>
        path == OverlayPath
        || path.StartsWith(OverlayPath + "/", StringComparison.Ordinal)
        || path == "/api/overlay-version"
        || path == "/broadcast"
        || path == StreamMix.Path;

    private void NoteWhoAsked(HttpListenerContext context, string path)
    {
        if (context.Request.RemoteEndPoint?.Address is not { } from || IPAddress.IsLoopback(Plain(from)))
        {
            return;
        }

        var now = DateTime.UtcNow.Ticks;

        // A club's Wi-Fi has a few dozen devices; a cap keeps a busy night small.
        if (_seenFrom.Count > 512)
        {
            _seenFrom.Clear();
        }

        _seenFrom[Plain(from)] = now;

        if (IsStreamPagePath(path))
        {
            Interlocked.Exchange(ref _streamPageFromElsewhereTicks, now);
        }
    }

    /// <summary>
    /// The PIN the remote-control page needs. Required: with none set, or
    /// one shorter than four digits, the remote refuses every command -
    /// see IsUsableRemotePin.
    /// </summary>
    public string Pin
    {
        get => _pin;
        set => _pin = PinChanged(_pin, value, _remotePinLockout);
    }

    private string _pin = string.Empty;

    /// <summary>
    /// A new PIN for one of the three pages: stored, and when it really is
    /// different, the phones trusted under the old one stop being trusted.
    ///
    /// Trust (see PinLockout) means "this phone knew the PIN", and lets it
    /// guess past the whole-PIN lockout. A phone that knew the OLD PIN - a
    /// marshal who has handed the remote back, the reason the PIN was
    /// changed - kept that for twelve hours after the change, with nothing
    /// but its own ten-a-go limit between it and the new one. The settings
    /// are applied again on every save, so only a real change forgets.
    /// </summary>
    private static string PinChanged(string current, string? value, PinLockout lockout)
    {
        var next = value ?? string.Empty;

        if (!string.Equals(current, next, StringComparison.Ordinal))
        {
            lockout.ForgetTrusted();
        }

        return next;
    }

    /// <summary>
    /// The PIN the check-in page needs, if any. Separate from the remote's
    /// on purpose: this one is written on the wall for drivers, and a
    /// driver who knew the remote PIN could throw a red flag from the pits.
    /// Empty means anybody on the Wi-Fi can open the list. It no longer
    /// checks anybody in on its own: each tap also needs that driver's own
    /// PIN (26 Oct 2026 - see _racerPinChecks).
    /// </summary>
    public string CheckInPin
    {
        get => _checkInPin;
        set => _checkInPin = PinChanged(_checkInPin, value, _checkInPinLockout);
    }

    private string _checkInPin = string.Empty;

    // WHY (26 Oct 2026, asked for by Asher: "is there a reason the phone
    // sign in page you can sign in/out anyone you want without a pin?"):
    // there was a reason, and it no longer holds. /checkin was built as an
    // open sign-on sheet - "drivers find their own name and tap it" - with
    // the check-in PIN above as a PIN for the WALL, shared by every driver
    // and blank (open to anybody on the Wi-Fi) unless the club set one. So
    // anybody on the track's Wi-Fi could check any driver in or out. Now
    // every check-in or check-out from that page needs THAT driver's own
    // personal PIN - the six digits RacerPins gives each racer and the club
    // emails them - checked here, on the laptop, before anything changes.
    // The wall PIN still decides who can open the list at all; the desk
    // itself and the race-day manager (/manage, behind the manager PIN) are
    // staff's way to check anybody in, and are unchanged.

    /// <summary>
    /// Each racer's personal PIN as a keyed hash, by transponder - never the
    /// PIN itself. Published by the host from the UI thread (see
    /// PublishRacerPins) and swapped whole, like the roster, so a request
    /// thread only ever reads one immutable reference.
    /// </summary>
    private volatile IReadOnlyDictionary<string, byte[]> _racerPinChecks =
        new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The key the racer PIN checks are made with: made fresh every run and never saved, so a check means nothing outside this process.</summary>
    private readonly byte[] _racerPinKey = RandomNumberGenerator.GetBytes(32);

    /// <summary>
    /// Hands the check-in page each racer's personal PIN, by transponder.
    /// Called from the UI thread with settings.RacerPins (empty when racer
    /// PINs are off). Kept only as a keyed hash: the server never holds a
    /// copy of a PIN, and nothing it writes or logs can carry one.
    /// </summary>
    public void PublishRacerPins(IReadOnlyDictionary<string, string>? pinsByTransponder)
    {
        var checks = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

        foreach (var (transponder, pin) in pinsByTransponder ?? new Dictionary<string, string>())
        {
            var key = (transponder ?? string.Empty).Trim();
            var value = (pin ?? string.Empty).Trim();

            if (key.Length > 0 && value.Length > 0)
            {
                checks[key] = RacerPinCheck(_racerPinKey, value);
            }
        }

        _racerPinChecks = checks;
    }

    private static byte[] RacerPinCheck(byte[] key, string pin) =>
        HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(pin.Trim()));

    /// <summary>What became of a racer PIN offered with a check-in tap. See CheckRacerPin.</summary>
    internal enum RacerPinVerdict
    {
        /// <summary>The driver's own PIN: the tap may go on.</summary>
        Accepted,
        /// <summary>
        /// Not their PIN - or no PIN sent, or a driver with no personal PIN
        /// at all, which are answered exactly the same (see CheckRacerPin).
        /// Counted against this device and against every device together.
        /// </summary>
        Wrong,
        /// <summary>This device has had its ten wrong PINs in five minutes.</summary>
        TooManyFromDevice,
        /// <summary>Too many wrong racer PINs from everybody at once - nobody's is taken for five minutes.</summary>
        LockedOut,
    }

    /// <summary>
    /// Whether <paramref name="offered"/> is the personal PIN of the driver
    /// with this transponder - the server-side check every phone tap on
    /// /checkin has to pass. Ten wrong from one device in five minutes and
    /// that device waits; a hundred from everybody and racer PINs are refused
    /// for five minutes (see _racerPinLockout). Compared in constant time, as
    /// keyed hashes. Internal for the tests.
    /// </summary>
    internal RacerPinVerdict CheckRacerPin(string device, string transponder, string? offered)
    {
        var pin = (offered ?? string.Empty).Trim();

        // WHY (26 Oct 2026, review): "no PIN sent" and "this driver has no
        // personal PIN" used to be answered first, uncounted and each in
        // words of its own - so a phone past the wall PIN (blank by default)
        // could learn for free which drivers have a PIN. Now every request
        // is counted first, and all three refusals are one: Wrong. The page
        // asks for a PIN on it either way.
        //
        // Counted BEFORE the comparison and handed back only when right, as
        // PinAccepted does, so a burst of guesses is held exactly as a
        // trickle is.
        var who = "racer|" + device;

        if (!_pinFailures.TryReserve(who, out var ticket))
        {
            return RacerPinVerdict.TooManyFromDevice;
        }

        if (!_racerPinLockout.TryReserve(device, out var lockoutTicket))
        {
            _pinFailures.Release(who, ticket);
            return RacerPinVerdict.LockedOut;
        }

        // A driver with no PIN is compared against a check nothing matches,
        // so they take the same path - and much the same time - as a wrong
        // PIN for a driver who has one.
        var known = _racerPinChecks.TryGetValue((transponder ?? string.Empty).Trim(), out var expected);
        var offeredCheck = RacerPinCheck(_racerPinKey, pin);

        if (known && expected is not null && pin.Length > 0 && CryptographicOperations.FixedTimeEquals(offeredCheck, expected))
        {
            _pinFailures.Release(who, ticket);

            // Forgiven, not trusted: knowing your OWN PIN says nothing about
            // anybody else's, so it must not let this phone guess past the
            // lockout the way a known wall or remote PIN does.
            _racerPinLockout.Forgive(lockoutTicket);
            return RacerPinVerdict.Accepted;
        }

        if (_racerPinLockout.ConfirmWrong())
        {
            try
            {
                StatusMessage?.Invoke($"[web] WARNING: {_racerPinLockout.MaxWrong} wrong personal check-in PINs in five minutes - somebody may be trying "
                    + "to guess one. Phones can't check anybody in or out for five minutes; the desk still can.");
            }
            catch
            {
                // A request thread; the log must not be what fails it.
            }
        }

        return RacerPinVerdict.Wrong;
    }

    /// <summary>
    /// The racer PIN check for one tap, answered on the request when it is
    /// refused. The PIN comes in its own X-Racer-Pin header - never the
    /// address, where it would sit in browser history - and is never kept.
    /// </summary>
    private bool RacerPinAccepted(HttpListenerContext context, CheckInEntry driver)
    {
        var verdict = CheckRacerPin(ClientKey(context), driver.Transponder, context.Request.Headers["X-Racer-Pin"]);

        if (verdict == RacerPinVerdict.Accepted)
        {
            return true;
        }

        var (status, error) = verdict switch
        {
            RacerPinVerdict.TooManyFromDevice => (429, "Too many wrong PINs. Wait a few minutes."),
            RacerPinVerdict.LockedOut => (429, "Too many wrong check-in PINs on this Wi-Fi. Phones can't check in for five minutes - check in at the desk."),
            // One answer for a wrong PIN, no PIN, and a driver with no PIN
            // at all - see CheckRacerPin. The hint covers the last of them
            // without saying which it was.
            _ => (403, "That isn't this driver's check-in PIN. No personal PIN? Check in at the desk."),
        };

        context.Response.StatusCode = status;
        WriteJson(context, JsonSerializer.Serialize(new { ok = false, racerPin = true, error }));
        return false;
    }

    /// <summary>
    /// Whether a PIN is good enough to guard the remote: four or more
    /// digits and nothing else. Digits because the page asks for it with a
    /// phone's number pad; four because anything shorter falls to the
    /// wrong-PIN limit in an afternoon.
    /// </summary>
    public static bool IsUsableRemotePin(string? pin) =>
        pin is { Length: >= 4 } && pin.All(char.IsAsciiDigit);

    /// <summary>
    /// The PIN /manage needs. Separate from both the others: it can touch
    /// entries, the programme and saved results, not just throw a flag or
    /// sign somebody in, so it is checked against
    /// <see cref="RaceDayService.IsUsableManagerPin"/> - six digits or
    /// more - rather than the remote's four. Empty means the race-day
    /// manager is not usable at all, the same as the remote with no PIN.
    /// </summary>
    public string ManagerPin
    {
        get => _managerPin;
        set => _managerPin = PinChanged(_managerPin, value, _managerPinLockout);
    }

    private string _managerPin = string.Empty;

    /// <summary>
    /// The race-day manager itself, handed over by MainForm once the
    /// stores and controls it needs all exist. Null until then, and
    /// briefly on shutdown - see HandleManage.
    /// </summary>
    public RaceDayService? Manager { get; set; }

    public WebServerService(RaceTiming race, ProfileStore profiles,
        DayScheduleStore? schedule = null, SponsorStore? sponsors = null, AppSettings? settings = null)
    {
        _race = race;
        _profiles = profiles;
        _schedule = schedule;
        _sponsors = sponsors;
        _settings = settings;
    }

    /// <remarks>
    /// The reservation is written as an SDDL string rather than
    /// "user=Everyone": that name is translated on non-English Windows
    /// ("Jeder", "Tout le monde"), and the English one then fails with a
    /// confusing error on exactly the laptops where nobody can read it.
    /// WD is the well-known SID for Everyone in every language.
    ///
    /// The firewall rule is the second half nobody mentions. Without it the
    /// reservation succeeds, the server starts, and every phone still times
    /// out - Windows asks about it once, and a click on the wrong button
    /// blocks it silently for good. Private profile only: the venue's Wi-Fi
    /// set as a private network is where this belongs, and a public hotspot
    /// is not.
    /// </remarks>
    public static string UrlReservationHint =>
        "Windows blocked the app from accepting connections from other devices.\r\n\r\n" +
        "Fix it once with either of these:\r\n\r\n" +
        "  \u2022 Run HeatCaller as administrator, or\r\n" +
        "  \u2022 Open an admin Command Prompt and run:\r\n" +
        "      netsh http add urlacl url=http://+:{PORT}/ sddl=D:(A;;GX;;;WD)\r\n\r\n" +
        "The second option is the better one - it's a one-time setup and " +
        "doesn't require running the whole app elevated afterward.\r\n\r\n" +
        "If phones still can't connect after that, allow the port through the firewall " +
        "(same admin Command Prompt, and set the venue's Wi-Fi as a Private network):\r\n" +
        "      netsh advfirewall firewall add rule name=\"HeatCaller web {PORT}\" dir=in action=allow " +
        "protocol=TCP localport={PORT} profile=private,domain";

    public bool Start(int port, out string? error)
    {
        Stop();

        Port = port;

        // Held in a local until it has started. A listener that failed to
        // start is closed here rather than left for the collector, which
        // would otherwise hold the port's registration until it got round
        // to it - and the next Start, on the same port, then fails too.
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://+:{port}/");
        ThisLaptopOnly = false;

        try
        {
            listener.Start();
        }
        catch (HttpListenerException ex) when (FallbackPrefix(port, ex.ErrorCode) is { } localOnly)
        {
            // No permission yet (FallbackPrefix has the why): localhost needs
            // none, so OBS on this laptop still gets its graphics and sound.
            CloseQuietly(listener);
            listener = new HttpListener();
            listener.Prefixes.Add(localOnly);

            try
            {
                listener.Start();
                ThisLaptopOnly = true;
                StatusMessage?.Invoke("[web] " + UrlReservationHint.Replace("{PORT}", port.ToString()));
            }
            catch (Exception inner) when (inner is HttpListenerException or InvalidOperationException)
            {
                // Refused on localhost too: that is another reason (the port
                // held by another program), so its own words, not the
                // permission's (review, 1 Dec 2026).
                CloseQuietly(listener);
                error = inner is HttpListenerException { ErrorCode: 5 }
                    ? UrlReservationHint.Replace("{PORT}", port.ToString())
                    : $"Couldn't start the web server on port {port}: {inner.Message}";
                return false;
            }
        }
        catch (HttpListenerException ex)
        {
            CloseQuietly(listener);
            error = $"Couldn't start the web server on port {port}: {ex.Message}";
            return false;
        }
        catch (Exception ex)
        {
            CloseQuietly(listener);
            error = $"Couldn't start the web server on port {port}: {ex.Message}";
            return false;
        }

        var cts = new CancellationTokenSource();

        _listener = listener;
        _cts = cts;

        // A fresh start is a fresh slate: somebody locked out by mistyping
        // is let back in, and the roster ids from the last run stop working.
        _pinFailures.Clear();
        _remotePinLockout.Clear();
        _checkInPinLockout.Clear();
        _managerPinLockout.Clear();
        _racerPinLockout.Clear();
        _announcerPinLockout.Clear();
        _announcerPresses.Clear();
        _checkInWrites.Clear();
        _checkInWritesAll.Clear();
        _commands.Clear();
        lock (_rosterGate)
        {
            _rosterKey = RandomNumberGenerator.GetBytes(32);
            _rosterView = BuildRosterView(_roster, _rosterKey);
        }

        // Before the listener, so the very first request already has a
        // document to serve rather than an empty one. Start is called from
        // the UI thread, which is the only thread allowed to build it.
        PublishState(force: true);

        // The listener and token handed over as they are NOW. The loop used
        // to read the fields, and a Stop then Start while it was between
        // two requests left the old loop serving from the new listener.
        _ = Task.Run(() => ListenLoopAsync(listener, cts.Token));

        StatusMessage?.Invoke(ThisLaptopOnly
            ? $"[web] Server started on port {port} for this laptop only: http://localhost:{port}/"
            : $"[web] Server started on port {port}. Pages: {LocalUrl()}  "
              + $"Remote: {LocalUrl()}remote  Check-in: {LocalUrl()}checkin");

        if (!IsUsableRemotePin(Pin))
        {
            StatusMessage?.Invoke(Pin.Length == 0
                ? "[web] The phone remote is locked: it needs a PIN of four or more digits (Local Screens page)."
                : "[web] The phone remote is locked: its PIN must be four or more digits and nothing else (Local Screens page).");
        }

        // The other half of CheckInLockedReason: said at the start, loudly,
        // because a server started automatically shows no warning dialog.
        if (CheckInClosedReason is { } locked)
        {
            StatusMessage?.Invoke("[web] " + locked);
        }

        error = null;
        return true;
    }

    /// <summary>
    /// Why the check-in pages are closed although no check-in PIN is set -
    /// or null when a blank PIN means what it says, open to anybody on the
    /// Wi-Fi.
    ///
    /// A blank check-in PIN is a choice a club can make. A check-in PIN that
    /// is blank because the laptop could not unseal its saved secrets - a
    /// backup restored onto a new laptop - is not, and the two used to look
    /// the same here: the remote and the manager, which need a PIN, failed
    /// closed, while check-in quietly opened to everyone, so nobody noticed
    /// (25 Sep security audit). Until the secrets are unlocked or a PIN is
    /// entered again, check-in stays shut and says why.
    ///
    /// <paramref name="pinNeedsEntering"/> alone (AppSettings.
    /// CheckInPinNeedsEntering, with the secrets no longer locked) means the
    /// backup's keys were given up on, so there is nothing left to unlock.
    /// It used to say to unlock them with the backup password all the same,
    /// on every phone and at every server start, until a PIN was set.
    /// </summary>
    internal static string? CheckInLockedReason(bool secretsLocked, string checkInPin, bool pinNeedsEntering = false) =>
        !string.IsNullOrEmpty(checkInPin)
            ? null
            : secretsLocked
                ? "Check-in is closed: the check-in PIN saved on this laptop couldn't be read (usually a backup restored onto another PC). "
                  + "Unlock the saved PINs with the backup password, or set the check-in PIN again on the Local Screens page."
                : pinNeedsEntering
                    ? "Check-in is closed until a check-in PIN is set again on the Local Screens page (the one from the old PC couldn't be recovered)."
                    : null;

    /// <summary>
    /// CheckInLockedReason for this server's settings and check-in PIN, as
    /// they stand. Goes by CheckInPinNeedsEntering, not just SecretsLocked:
    /// the lock is cleared by giving up on the backup's keys, or by any
    /// other secret being saved, and check-in then opened to everybody on
    /// the Wi-Fi though nobody had set its PIN again.
    /// </summary>
    internal string? CheckInClosedReason =>
        CheckInLockedReason(_settings?.SecretsLocked == true, CheckInPin, _settings?.CheckInPinNeedsEntering == true);

    /// <summary>Answers a check-in request refused by CheckInLockedReason, and says whether it may go on.</summary>
    private bool CheckInOpen(HttpListenerContext context)
    {
        if (CheckInClosedReason is not { } reason)
        {
            return true;
        }

        context.Response.StatusCode = 503;
        WriteJson(context, JsonSerializer.Serialize(new { ok = false, error = reason }));
        return false;
    }

    private static void CloseQuietly(HttpListener listener)
    {
        try
        {
            listener.Close();
        }
        catch
        {
            // It never started; there is nothing more to release.
        }
    }

    public void Stop()
    {
        var listener = _listener;
        var cts = _cts;

        _listener = null;
        _cts = null;
        ThisLaptopOnly = false;

        try
        {
            cts?.Cancel();
            if (listener?.IsListening == true)
            {
                listener.Stop();
            }
            listener?.Close();
        }
        catch
        {
            // Shutting down - nothing useful to do if this throws.
        }
        finally
        {
            cts?.Dispose();
        }
    }

    /// <summary>Best-guess URL other devices on the same network should use.</summary>
    public string LocalUrl()
    {
        var ip = GetLocalIPv4() ?? "localhost";
        return $"http://{ip}:{Port}/";
    }

    /// <summary>
    /// The address an OBS on ANOTHER PC should use for this laptop's pages,
    /// or null when there is none to give. <paramref name="seenFrom"/> is the
    /// laptop's own end of the connection talking to that OBS
    /// (ObsLink.LocalAddress), or null while the link is down.
    /// WHY (30 Nov 2026, bug hunt 26 #23): LocalUrl is a best guess for
    /// phones, and falls back to "localhost", which another PC can't use
    /// (ObsHost.HostForAnotherPc has the rule). Never "localhost".
    /// </summary>
    public string? UrlForAnotherPc(IPAddress? seenFrom) =>
        // A server for this laptop only has no address another PC can use (1 Dec 2026).
        ThisLaptopOnly ? null
        : ObsHost.HostForAnotherPc(seenFrom, GetLocalIPv4()) is { } host ? $"http://{host}:{Port}/" : null;

    /// <summary>
    /// The address phones on the same Wi-Fi should use.
    ///
    /// The network adapters are asked first. The old way - a UDP socket
    /// "connected" towards a public address, which makes Windows pick the
    /// interface it would route through - needs a default gateway to have
    /// anything to route through, and a race-day network is often a
    /// travel router with no internet behind it. There it failed, and
    /// every poster and URL on the Local Screens page said "localhost",
    /// which no phone can reach. It is still the fallback, because on a
    /// laptop with several adapters it is the best tie-breaker there is.
    /// </summary>
    public static string? GetLocalIPv4()
    {
        try
        {
            // WHY (23 Nov 2026, bug hunt 24): every address with a gateway is
            // kept, not just the first, so the route can only pick among
            // them (PickLanAddress).
            var withGateway = new List<string>();
            System.Net.IPAddress? withoutGateway = null;

            foreach (var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up
                    || nic.NetworkInterfaceType is System.Net.NetworkInformation.NetworkInterfaceType.Loopback
                        or System.Net.NetworkInformation.NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                var properties = nic.GetIPProperties();
                var hasGateway = properties.GatewayAddresses.Any(g =>
                    g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                    && !g.Address.Equals(System.Net.IPAddress.Any));

                foreach (var unicast in properties.UnicastAddresses)
                {
                    var address = unicast.Address;

                    if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork
                        || !IsPrivateIPv4(address))
                    {
                        continue;
                    }

                    if (hasGateway)
                    {
                        withGateway.Add(address.ToString());
                    }
                    else
                    {
                        withoutGateway ??= address;
                    }
                }
            }

            // With several private adapters up (Wi-Fi plus a VM switch,
            // say), the one with a gateway is the one the route agrees
            // with - ask the route first in that case, then fall back.
            if (withGateway.Count > 0)
            {
                return PickLanAddress(withGateway, RoutedIPv4());
            }

            if (withoutGateway is not null)
            {
                return withoutGateway.ToString();
            }
        }
        catch
        {
            // Adapter enumeration can fail on a locked-down machine; the
            // routing trick below still has a chance.
        }

        return RoutedIPv4();
    }

    /// <summary>
    /// Which of the venue addresses to show: the one the route agrees with
    /// when it is one of them, otherwise the first.
    /// </summary>
    /// <remarks>
    /// WHY (23 Nov 2026, bug hunt 24): the route's answer used to be taken
    /// whatever it was. With a VPN (or a 4G dongle) holding the default
    /// route, that was the VPN's own address - one the adapter list had
    /// left out on purpose - so the Web Server page and the check-in poster
    /// showed an address no phone on the venue Wi-Fi could reach. The route
    /// is only ever a tie-break between the addresses already found.
    /// </remarks>
    /// <param name="withGateway">The private addresses of adapters that have a gateway, in the order found. Not empty.</param>
    /// <param name="routed">The address Windows would route out through, or null when it cannot say.</param>
    internal static string PickLanAddress(IReadOnlyList<string> withGateway, string? routed) =>
        routed is not null && withGateway.Contains(routed, StringComparer.Ordinal)
            ? routed
            : withGateway[0];

    /// <summary>10/8, 172.16/12 and 192.168/16 - the addresses a venue router hands out.</summary>
    private static bool IsPrivateIPv4(IPAddress address)
    {
        var b = address.GetAddressBytes();

        return b.Length == 4
               && (b[0] == 10
                   || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                   || (b[0] == 192 && b[1] == 168));
    }

    private static string? RoutedIPv4()
    {
        try
        {
            // Opening a UDP socket toward a public address doesn't actually
            // send anything, but it makes the OS pick the interface it would
            // route through - which is the address other devices on the LAN
            // can reach, rather than a loopback or virtual adapter.
            using var socket = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Dgram, 0);
            socket.Connect("8.8.8.8", 65530);
            return (socket.LocalEndPoint as IPEndPoint)?.Address.ToString();
        }
        catch
        {
            return null;
        }
    }

    private async Task ListenLoopAsync(HttpListener listener, CancellationToken token)
    {
        // Failures in a row, for the backoff below. Any accepted request
        // puts it back to zero.
        var failuresInARow = 0;

        while (!token.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
                failuresInARow = 0;
            }
            catch (ObjectDisposedException)
            {
                return; // listener closed by Stop
            }
            catch (Exception ex)
            {
                // Only a stopped listener ends the loop. Any failure used to,
                // and this is the ONLY loop accepting requests: one phone
                // dropping its connection at the wrong moment (http.sys
                // reports that as an error here, 1229 and friends) left the
                // server listening, the Local Screens page saying "Running",
                // and every phone in the building timing out until somebody
                // restarted it.
                if (token.IsCancellationRequested || !listener.IsListening)
                {
                    return;
                }

                failuresInARow++;

                try
                {
                    LogRequestFailure($"Couldn't accept a connection: {ex.Message}");
                }
                catch
                {
                    // The log must never be what stops the server.
                }

                // One failure is a phone that went away; carry straight on.
                // Several in a row is something wrong with the listener
                // itself, and retrying flat out would spin a core and fill
                // the log - so wait, a little longer each time, up to two
                // seconds.
                if (failuresInARow > 1)
                {
                    var wait = TimeSpan.FromMilliseconds(Math.Min(2000, 50 << Math.Min(failuresInARow, 6)));

                    try
                    {
                        await Task.Delay(wait, token);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    catch (ObjectDisposedException)
                    {
                        return;
                    }
                }

                continue;
            }

            try
            {
                DispatchRequest(context, token);
            }
            catch
            {
                // Handing a request to the thread pool does not fail in any
                // way worth stopping the server for. If it ever did, this
                // one request is lost and the next is still accepted.
            }
        }
    }

    /// <summary>
    /// Handles one request on the thread pool. Everything it can throw is
    /// caught inside, so no request can take the accept loop down with it.
    /// </summary>
    private void DispatchRequest(HttpListenerContext context, CancellationToken token)
    {
        _ = Task.Run(() =>
        {
            try
            {
                HandleRequest(context);
            }
            catch (Exception ex)
            {
                // Answer, and close - FIRST. A request that threw used
                // to be left open - never answered, never closed - so
                // the phone that asked hung until its browser gave up.
                // On a page that polls every second that is a board
                // that freezes, not one that skips a frame. The log
                // line used to come before this, and a log handler that
                // threw meant the phone never heard back at all.
                try
                {
                    context.Response.StatusCode = 500;
                    context.Response.Close();
                }
                catch
                {
                    // Headers already sent, or the client already went.
                    // Either way there is nothing left to tell it.
                }

                try
                {
                    LogRequestFailure(ex.Message);
                }
                catch
                {
                    // A request thread is no place to let the log take
                    // the process down.
                }
            }
        }, token);
    }

    private readonly object _failureLogGate = new();
    private string? _lastFailure;
    private DateTime _lastFailureLoggedUtc = DateTime.MinValue;
    private int _failuresSinceLogged;

    /// <summary>
    /// One line per distinct failure every ten seconds, with a count of how
    /// many were swallowed. The pages poll once a second from every phone in
    /// the building, so one fault in the state document used to be twenty
    /// identical console lines a second - burying everything else in the
    /// log, on the one night somebody needed to read it.
    /// </summary>
    private void LogRequestFailure(string message)
    {
        string line;

        lock (_failureLogGate)
        {
            var now = DateTime.UtcNow;

            if (message == _lastFailure && now - _lastFailureLoggedUtc < TimeSpan.FromSeconds(10))
            {
                _failuresSinceLogged++;
                return;
            }

            // The count belongs to the message it was counting, so it is
            // only reported when that same message comes round again.
            line = message == _lastFailure && _failuresSinceLogged > 0
                ? $"[web] Request failed: {message} (and {_failuresSinceLogged} more times since it was last shown)"
                : $"[web] Request failed: {message}";

            _lastFailure = message;
            _lastFailureLoggedUtc = now;
            _failuresSinceLogged = 0;
        }

        StatusMessage?.Invoke(line);
    }

    /// <summary>
    /// Whether a request was addressed to this laptop by a name that can
    /// only mean this laptop.
    ///
    /// The defence against DNS rebinding. A web page on some other site
    /// can point a name it controls at this laptop's address, and a phone
    /// on the club Wi-Fi that opens that page would then let it read the
    /// roster and send commands as though it were one of these pages. What
    /// gives it away is the Host header, which carries the name the browser
    /// used: an IP address, "localhost", this PC's own name, or a name that
    /// only exists on a local network is fine - a public domain never is.
    /// </summary>
    internal static bool IsLocalHost(string? hostHeader)
    {
        if (string.IsNullOrWhiteSpace(hostHeader))
        {
            return false;
        }

        var host = hostHeader.Trim();

        if (host.StartsWith('['))
        {
            var close = host.IndexOf(']');

            if (close < 0)
            {
                return false;
            }

            host = host[1..close];
        }
        else if (host.IndexOf(':') is var colon and >= 0)
        {
            host = host[..colon];
        }

        host = host.TrimEnd('.').ToLowerInvariant();

        if (host.Length == 0)
        {
            return false;
        }

        if (IPAddress.TryParse(host, out _) || host == "localhost"
            || host == Environment.MachineName.ToLowerInvariant())
        {
            return true;
        }

        // A single-label name ("timing") and the local-only suffixes are
        // names a router or mDNS hands out on the club's own network, and
        // that nobody on the internet can register.
        return !host.Contains('.')
               || host.EndsWith(".local", StringComparison.Ordinal)
               || host.EndsWith(".lan", StringComparison.Ordinal)
               || host.EndsWith(".home", StringComparison.Ordinal)
               || host.EndsWith(".internal", StringComparison.Ordinal)
               || host.EndsWith(".localdomain", StringComparison.Ordinal)
               || host.EndsWith(".home.arpa", StringComparison.Ordinal);
    }

    /// <summary>
    /// Who may put the page at <paramref name="path"/> in a frame: this
    /// server's own pages for a stream overlay picture (/overlay and
    /// /overlay/&lt;layout&gt;), nobody for anything else.
    /// </summary>
    /// <remarks>
    /// WHY (23 Nov 2026, bug hunt 24): every answer said "never in a frame",
    /// this server's own pages included. But Pick a look draws each layout
    /// as a small live frame of its overlay page, and the phone view frames
    /// the overlay inside itself, so both showed empty boxes. The overlay
    /// pictures are look-only - nothing on them can be pressed - so letting
    /// this server (and only this server) frame them gives nothing away.
    /// The remote, the manager, check-in and the rest stay unframeable.
    /// </remarks>
    internal static (string XFrameOptions, string FrameAncestors) FramePolicyFor(string? path)
    {
        var p = (path ?? string.Empty).TrimEnd('/').ToLowerInvariant();

        return p == OverlayPath || p.StartsWith(OverlayPath + "/", StringComparison.Ordinal)
            ? ("SAMEORIGIN", "'self'")
            : ("DENY", "'none'");
    }

    /// <summary>The Content-Security-Policy every answer carries, ending with who may frame it (<see cref="FramePolicyFor"/>).</summary>
    internal static string ContentSecurityPolicy(string frameAncestors) =>
        "default-src 'self'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; "
        + "img-src 'self' data:; connect-src 'self'; frame-ancestors " + frameAncestors;

    /// <summary>
    /// On every answer: nothing may frame these pages (a remote laid under
    /// a decoy page is a remote somebody else is pressing), nothing is
    /// cached, and a response is only ever what its type says it is.
    /// </summary>
    private static void AddSecurityHeaders(HttpListenerResponse response)
    {
        response.Headers["X-Content-Type-Options"] = "nosniff";
        response.Headers["X-Frame-Options"] = "DENY";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers["Cache-Control"] = "no-store";

        // The pages are self-contained - inline script and style, images
        // from this server or data: - so this costs them nothing and takes
        // away everything else: a name that slipped past the escaping could
        // not load a script from elsewhere, or send the roster or a PIN
        // anywhere but back here. 'unsafe-inline' is needed by the pages'
        // own inline script and handlers; nothing here uses eval.
        response.Headers["Content-Security-Policy"] = ContentSecurityPolicy("'none'");
    }

    /// <summary>
    /// A request that changes something - a flag, a check-in - has to be a
    /// POST carrying a header of this app's own.
    ///
    /// That header is the whole CSRF defence. A GET that throws a red flag
    /// can be fired by any web page a phone on the club Wi-Fi happens to
    /// open, with nothing more than an image tag pointing at this laptop.
    /// A custom header is something no other site's page can add without
    /// first asking this server's permission - and this server never
    /// gives it, because it never answers that question.
    /// </summary>
    private static bool IsAppWrite(HttpListenerContext context)
    {
        var request = context.Request;

        if (string.Equals(request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase)
            && request.Headers["X-HeatCaller"] == "1")
        {
            return true;
        }

        context.Response.StatusCode = 405;
        WriteJson(context, "{\"ok\":false,\"error\":\"This page is out of date - reload it and try again.\"}");
        return false;
    }

    /// <summary>
    /// Counts attempts per client inside a sliding window, and says when a
    /// client has had its share.
    ///
    /// Check and record happen under ONE lock, as one step. They used to be
    /// two - "has this phone had ten wrong PINs?" and, later, "note another
    /// wrong one" - and a script firing fifty guesses at once got all fifty
    /// past the first question before any of them reached the second.
    /// </summary>
    internal sealed class AttemptLimiter
    {
        private readonly int _max;
        private readonly TimeSpan _window;
        private readonly int _capacity;
        private readonly Dictionary<string, List<DateTime>> _attempts = new(StringComparer.Ordinal);
        private readonly object _gate = new();

        public AttemptLimiter(int max, TimeSpan window, int capacity)
        {
            _max = max;
            _window = window;
            _capacity = capacity;
        }

        /// <summary>
        /// Records an attempt and returns true, or returns false without
        /// recording when the client is already at its limit.
        /// <paramref name="ticket"/> identifies the attempt for Release.
        /// </summary>
        public bool TryReserve(string who, out DateTime ticket)
        {
            var now = DateTime.UtcNow;
            ticket = now;

            lock (_gate)
            {
                if (_attempts.TryGetValue(who, out var times))
                {
                    times.RemoveAll(t => now - t > _window);

                    if (times.Count >= _max)
                    {
                        return false;
                    }
                }
                else
                {
                    MakeRoom(now);
                    times = new List<DateTime>();
                    _attempts[who] = times;
                }

                times.Add(now);
                return true;
            }
        }

        /// <summary>Takes back an attempt that turned out to be fine - a right PIN is not a failure.</summary>
        public void Release(string who, DateTime ticket)
        {
            lock (_gate)
            {
                if (_attempts.TryGetValue(who, out var times))
                {
                    times.Remove(ticket);

                    if (times.Count == 0)
                    {
                        _attempts.Remove(who);
                    }
                }
            }
        }

        public void Clear()
        {
            lock (_gate)
            {
                _attempts.Clear();
            }
        }

        /// <summary>
        /// Keeps the table bounded without ever forgetting everybody at
        /// once. It used to be cleared wholesale at a thousand entries -
        /// which meant a script could wipe its own record, and everybody
        /// else's, by arriving from a thousand and one addresses. Now the
        /// expired go first, and only then the longest-quiet.
        /// </summary>
        private void MakeRoom(DateTime now)
        {
            if (_attempts.Count < _capacity)
            {
                return;
            }

            foreach (var key in _attempts.Keys.ToList())
            {
                var times = _attempts[key];
                times.RemoveAll(t => now - t > _window);

                if (times.Count == 0)
                {
                    _attempts.Remove(key);
                }
            }

            while (_attempts.Count >= _capacity)
            {
                var quietest = _attempts.MinBy(pair => pair.Value.Count == 0 ? DateTime.MinValue : pair.Value.Max()).Key;
                _attempts.Remove(quietest);
            }
        }
    }

    /// <summary>
    /// Ten wrong PINs from one device in five minutes, and it waits.
    /// Without this a four-digit PIN is ten thousand requests - about a
    /// minute's work for a script on the same Wi-Fi.
    /// </summary>
    private readonly AttemptLimiter _pinFailures = new(10, TimeSpan.FromMinutes(5), 1000);

    /// <summary>
    /// Thirty check-in changes a minute from one device. A desk tablet
    /// signing a queue in is nowhere near it; a script toggling somebody in
    /// and out to hammer the laptop's disk is stopped well short.
    /// </summary>
    private readonly AttemptLimiter _checkInWrites = new(30, TimeSpan.FromMinutes(1), 1000);

    /// <summary>
    /// Check-in changes from every device together: 120 a minute. Two a
    /// second is a queue at the desk moving faster than any real one; the
    /// ceiling is there for addresses that keep changing. See
    /// ReserveCheckInWrite.
    /// </summary>
    private readonly AttemptLimiter _checkInWritesAll = new(120, TimeSpan.FromMinutes(1), 1);

    /// <summary>
    /// The race-control buttons' brake: one command at a time, and so many
    /// a minute per device and from all of them together. See
    /// RemoteCommandGate, HandleCommand and - for the Race tab's flags on
    /// /manage, which share it - HandleManageAsync.
    /// </summary>
    private readonly RemoteCommandGate _commands = new();

    /// <summary>
    /// The longest anything holds <see cref="_commands"/>: three seconds,
    /// the same bound MainForm's RunCommand puts on /api/command. /manage's
    /// race.flag lets go of the gate after this too, rather than holding it
    /// for HandleJsonAsync's ten-plus-sixty-second timeouts.
    /// </summary>
    private static readonly TimeSpan CommandGateHold = TimeSpan.FromSeconds(3);

    /// <summary>
    /// <see cref="RemoteCommandGate.TryBegin"/>, except that a RED or YELLOW
    /// is never turned away just because some OTHER command is in progress:
    /// it waits its turn - at most <see cref="CommandGateHold"/> and a
    /// little - and then goes. A marshal's RED used to be refused "NOT sent"
    /// while a GREEN or a Race-tab flag was still being carried out, and if
    /// that one then timed out neither flag reached the track. The same flag
    /// already going out is still answered at once (two marshals pressing RED
    /// together is one red flag), and the per-minute counts still apply.
    /// Called on a request thread, never the UI thread.
    /// </summary>
    private RemoteCommandGate.Answer BeginCommand(string device, string command, out string? running)
    {
        var answer = _commands.TryBegin(device, command, out running);

        if (answer != RemoteCommandGate.Answer.Busy || command is not ("RED" or "YELLOW"))
        {
            return answer;
        }

        var giveUp = DateTime.UtcNow + CommandGateHold + TimeSpan.FromSeconds(2);

        while (answer == RemoteCommandGate.Answer.Busy
            && !string.Equals(running, command, StringComparison.Ordinal)
            && DateTime.UtcNow < giveUp)
        {
            Thread.Sleep(50);
            answer = _commands.TryBegin(device, command, out running);
        }

        return answer;
    }

    /// <summary>
    /// Who a request is from, for counting: the device's own address.
    ///
    /// IPv6 addresses are counted whole. They used to be counted by /64,
    /// on the theory that one /64 is one device - true on the internet,
    /// false on a club's Wi-Fi, where every phone shares the network's /64
    /// and every phone's link-local fe80:: address is in the same one. One
    /// phone mistyping ten times then locked out every other IPv6 phone in
    /// the building. A device that keeps changing its address to dodge the
    /// count is what the whole-PIN limit (PinLockout) is for. An IPv4
    /// address that arrives dressed as IPv6 (::ffff:192.168.1.20) is the
    /// same phone as the plain one and is counted with it.
    /// </summary>
    private static string ClientKey(HttpListenerContext context)
    {
        var address = context.Request.RemoteEndPoint?.Address;

        if (address is null)
        {
            return "unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
        {
            // The scope (%12) is the laptop's own interface number, not
            // part of who is asking; the bytes alone are the address.
            return Convert.ToHexString(address.GetAddressBytes());
        }

        return address.ToString();
    }

    /// <summary>
    /// A limit on wrong guesses at one PIN from everybody at once, on top
    /// of the per-device one.
    ///
    /// The per-device limit counts by address, and a device can change its
    /// address - a laptop script can give itself dozens of IPv4 aliases,
    /// and an IPv6 phone can make up a new address whenever it likes. At
    /// ten guesses per address, a four-digit remote PIN falls to a few
    /// hundred of them. So wrong guesses are also counted for the PIN as a
    /// whole: fifty in five minutes for the remote (two hundred for the
    /// check-in page's PIN), from anywhere, and that page stops
    /// taking PINs for five minutes.
    ///
    /// Except from a device that has got this PIN right recently. It
    /// already knows the PIN, so it cannot be the one guessing it, and the
    /// race director's phone keeps working while somebody else's script is
    /// being kept out. The people it does stop are those who have not yet
    /// typed the PIN in, for five minutes, which is the price of the four
    /// digits holding.
    ///
    /// How many wrong guesses that takes is set per PIN (maxWrong) - see
    /// the two instances below for why they differ.
    /// </summary>
    private sealed class PinLockout
    {
        private const int MaxTrusted = 1000;
        private static readonly TimeSpan Window = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan LockFor = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan TrustFor = TimeSpan.FromHours(12);

        private readonly List<DateTime> _attempts = new();
        private readonly Dictionary<string, DateTime> _trusted = new(StringComparer.Ordinal);
        private readonly object _gate = new();
        private DateTime _lockedUntilUtc = DateTime.MinValue;
        private readonly int _maxWrong;

        public PinLockout(int maxWrong)
        {
            _maxWrong = maxWrong;
        }

        /// <summary>How many wrong guesses in five minutes lock this PIN. For the console warning.</summary>
        public int MaxWrong => _maxWrong;

        /// <summary>
        /// Counts an attempt as wrong until Release says otherwise, and
        /// returns true - or returns false, counting nothing, when this PIN
        /// is locked and <paramref name="who"/> is not a device that knows
        /// it. Counted before the comparison, for the same reason the
        /// per-device limit is: a burst of simultaneous guesses must not
        /// all get past the check before any of them is counted.
        /// </summary>
        public bool TryReserve(string who, out DateTime ticket)
        {
            var now = DateTime.UtcNow;
            ticket = now;

            lock (_gate)
            {
                _attempts.RemoveAll(t => now - t > Window);

                var trusted = _trusted.TryGetValue(who, out var knewItUtc) && now - knewItUtc <= TrustFor;

                if (!trusted && (now < _lockedUntilUtc || _attempts.Count >= _maxWrong))
                {
                    return false;
                }

                _attempts.Add(now);
                return true;
            }
        }

        /// <summary>The attempt was the right PIN: not a wrong guess, and the device is trusted from now on.</summary>
        public void Release(string who, DateTime ticket)
        {
            lock (_gate)
            {
                _attempts.Remove(ticket);

                if (!_trusted.ContainsKey(who) && _trusted.Count >= MaxTrusted)
                {
                    // Bounded like the other tables: the one trusted
                    // longest ago goes first.
                    var oldest = _trusted.MinBy(pair => pair.Value).Key;
                    _trusted.Remove(oldest);
                }

                _trusted[who] = DateTime.UtcNow;
            }
        }

        /// <summary>
        /// The attempt was right, so it is not counted as a wrong guess - but
        /// the device is NOT trusted for it (26 Oct 2026). For racer PINs,
        /// where knowing one PIN proves nothing about the others.
        /// </summary>
        public void Forgive(DateTime ticket)
        {
            lock (_gate)
            {
                _attempts.Remove(ticket);
            }
        }

        /// <summary>
        /// The attempt was wrong, and stays counted. True when it is the one
        /// that locks the PIN, so the caller can say so once in the console.
        /// </summary>
        public bool ConfirmWrong()
        {
            var now = DateTime.UtcNow;

            lock (_gate)
            {
                _attempts.RemoveAll(t => now - t > Window);

                if (_attempts.Count < _maxWrong || now < _lockedUntilUtc)
                {
                    return false;
                }

                // A fresh count once the lock lifts, rather than the lock
                // lifting straight into a full count.
                _lockedUntilUtc = now + LockFor;
                _attempts.Clear();
                return true;
            }
        }

        public void Clear()
        {
            lock (_gate)
            {
                _attempts.Clear();
                _trusted.Clear();
                _lockedUntilUtc = DateTime.MinValue;
            }
        }

        /// <summary>The PIN has changed: nobody knows the new one yet. The count and any lock stay as they are.</summary>
        public void ForgetTrusted()
        {
            lock (_gate)
            {
                _trusted.Clear();
            }
        }
    }

    /// <summary>
    /// The whole-PIN limit for the phone remote's PIN. See PinLockout.
    /// Kept strict: this PIN throws flags, and nobody but the race
    /// director's own phone should ever be sending it.
    /// </summary>
    private readonly PinLockout _remotePinLockout = new(50);

    /// <summary>
    /// The whole-PIN limit for the check-in page's PIN, counted apart from
    /// the remote's, and four times as generous. This PIN is written on the
    /// wall for drivers by design, so it guards far less - and the honest
    /// mistakes against it come in crowds: a QR poster at the drivers'
    /// briefing, fifty phones opening the page at once, some of them still
    /// remembering last meeting's PIN. At fifty, those alone locked
    /// check-in for everybody who had not yet typed the PIN in.
    /// </summary>
    private readonly PinLockout _checkInPinLockout = new(200);

    /// <summary>
    /// The whole-PIN limit for the race-day manager's PIN, counted apart
    /// from the other two. Kept as strict as the remote's: this PIN can
    /// touch entries, the programme and saved results, so it deserves the
    /// same suspicion as one that can throw a flag.
    /// </summary>
    private readonly PinLockout _managerPinLockout = new(50);

    /// <summary>
    /// The whole-PIN limit for racers' personal PINs on /checkin (26 Oct
    /// 2026): a hundred wrong in five minutes, from everybody together, and
    /// no phone may check anybody in or out for five minutes. Between the
    /// remote's fifty and the wall PIN's two hundred: a racer PIN is six
    /// digits and only ever typed by its own driver, so honest mistakes come
    /// one at a time, not in crowds. Unlike the other three it never trusts
    /// a device (see CheckRacerPin) - a driver who knows their own PIN is
    /// no less a stranger to everybody else's.
    /// </summary>
    private readonly PinLockout _racerPinLockout = new(100);

    /// <summary>
    /// Compares a PIN without saying anything about it through timing.
    /// Both sides are hashed first, so the comparison is always of two
    /// 32-byte values - comparing the raw strings let the time taken reveal
    /// the PIN's length, since unequal lengths were rejected at once.
    /// </summary>
    private static bool PinMatches(string offered, string expected) =>
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(offered)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));

    /// <summary>
    /// Checks the PIN a request carries, in its X-Pin header - never the
    /// address, where it would sit in every browser's history.
    ///
    /// <paramref name="expected"/> is the PIN for THIS page: the remote and
    /// the check-in page each have their own, and each has its own count
    /// of wrong guesses (<paramref name="scope"/>), so a driver fumbling
    /// the check-in PIN does not lock the race director out of the remote.
    ///
    /// <paramref name="required"/> is for the remote and the race-day
    /// manager: with no usable PIN set they refuse outright rather than
    /// letting anybody on the Wi-Fi throw flags or touch the programme.
    /// Check-in stays open without one, as it always has.
    ///
    /// <paramref name="isUsable"/> is what "usable" means for this scope -
    /// <see cref="IsUsableRemotePin"/> (four digits or more) unless the
    /// caller passes something stricter, such as the manager's six.
    /// </summary>
    private bool PinAccepted(
        HttpListenerContext context, string expected, bool required, string scope, Func<string?, bool>? isUsable = null)
    {
        isUsable ??= IsUsableRemotePin;

        // What this scope is called back to the person holding the phone,
        // for the three messages below that name it.
        var label = scope switch
        {
            "remote" => "remote",
            "manager" => "manager",
            "standby" => "standby PC",
            "announcer" => "Announcer",
            _ => "check-in",
        };

        if (required && !isUsable(expected))
        {
            context.Response.StatusCode = 403;
            WriteJson(context, string.IsNullOrEmpty(expected)
                ? $"{{\"ok\":false,\"error\":\"The {label} needs a PIN. Set one on the laptop's Local Screens page first.\"}}"
                : $"{{\"ok\":false,\"error\":\"The {label} PIN on the laptop is too short or has something other than digits. Fix it on the Local Screens page.\"}}");
            return false;
        }

        if (string.IsNullOrEmpty(expected))
        {
            return true;
        }

        var offered = context.Request.Headers["X-Pin"] ?? string.Empty;

        // No PIN at all is not a guess - it is a phone that has not been
        // given one yet, usually the check-in page opening for the first
        // time. It is answered before either limit is touched: counted,
        // fifty phones opening the page from the poster at the drivers'
        // briefing locked check-in for everybody. An empty PIN can never
        // match a set one, so saying so tells nobody anything.
        if (offered.Length == 0)
        {
            context.Response.StatusCode = 403;
            WriteJson(context, $"{{\"ok\":false,\"pin\":true,\"needPin\":true,\"error\":\"Enter the {label} PIN.\"}}");
            return false;
        }

        var device = ClientKey(context);
        var who = scope + "|" + device;
        var lockout = scope switch
        {
            "remote" => _remotePinLockout,
            "manager" => _managerPinLockout,
            "standby" => _standbyPinLockout,
            "announcer" => _announcerPinLockout,
            _ => _checkInPinLockout,
        };

        // Counted as a failure BEFORE the comparison, and handed back only
        // if it was right - so a burst of simultaneous guesses is limited
        // exactly as a slow trickle of them is.
        if (!_pinFailures.TryReserve(who, out var ticket))
        {
            context.Response.StatusCode = 429;
            WriteJson(context, "{\"ok\":false,\"error\":\"Too many wrong PINs. Wait a few minutes.\"}");
            return false;
        }

        // Then against the PIN as a whole - see PinLockout. Refused here, it
        // was never a guess, so this device's own count gets it back.
        if (!lockout.TryReserve(device, out var lockoutTicket))
        {
            _pinFailures.Release(who, ticket);
            context.Response.StatusCode = 429;
            WriteJson(context, "{\"ok\":false,\"error\":\"Too many wrong PINs on this Wi-Fi. The PIN is not being accepted for five minutes.\"}");
            return false;
        }

        if (PinMatches(offered, expected))
        {
            _pinFailures.Release(who, ticket);
            lockout.Release(device, lockoutTicket);
            return true;
        }

        if (lockout.ConfirmWrong())
        {
            try
            {
                StatusMessage?.Invoke(scope switch
                {
                    "remote" => $"[web] WARNING: {lockout.MaxWrong} wrong remote PINs in five minutes - somebody may be trying to guess it. "
                        + "The remote PIN is refused for five minutes, except on phones that already entered it. "
                        + "Consider a longer PIN on the Local Screens page.",
                    "manager" => $"[web] WARNING: {lockout.MaxWrong} wrong manager PINs in five minutes - somebody may be trying to guess it. "
                        + "The manager PIN is refused for five minutes, except on phones that already entered it. "
                        + "Consider a longer PIN on the Local Screens page.",
                    "standby" => $"[web] WARNING: {lockout.MaxWrong} wrong standby PC PINs in five minutes - something on this network "
                        + "may be trying to copy the race data. The standby PIN is refused for five minutes. "
                        + "Check which PCs are set up as a standby on Backup & Restore.",
                    "announcer" => $"[web] WARNING: {lockout.MaxWrong} wrong Announcer PINs in five minutes - somebody may be trying to guess it. "
                        + "The Announcer PIN is refused for five minutes, except on devices that already entered it. "
                        + "Consider a longer PIN on the Local Screens page.",
                    _ => $"[web] WARNING: {lockout.MaxWrong} wrong check-in PINs in five minutes. "
                        + "The check-in PIN is refused for five minutes, except on phones that already entered it.",
                });
            }
            catch
            {
                // A request thread; the log must not be what fails it.
            }
        }

        context.Response.StatusCode = 403;
        WriteJson(context, "{\"ok\":false,\"pin\":true,\"error\":\"Wrong PIN\"}");
        return false;
    }

    /// <summary>
    /// Refuses a command or a check-in while the laptop cannot act on it.
    /// See HostReady.
    /// </summary>
    private bool HostAccepting(HttpListenerContext context)
    {
        if (HostReady)
        {
            return true;
        }

        context.Response.StatusCode = 503;
        WriteJson(context, "{\"ok\":false,\"error\":\"Laptop still starting - try again in a moment.\"}");
        return false;
    }

    private void HandleRequest(HttpListenerContext context)
    {
        AddSecurityHeaders(context.Response);

        if (!IsLocalHost(context.Request.Headers["Host"]))
        {
            context.Response.StatusCode = 421;
            WriteText(context, "This address is not served here.");
            return;
        }

        var path = context.Request.Url?.AbsolutePath.TrimEnd('/').ToLowerInvariant() ?? "/";
        NoteWhoAsked(context, path);

        // WHY (23 Nov 2026, bug hunt 24): the overlay pictures may be framed
        // by this server's own pages - Pick a look and the phone view were
        // empty boxes under the blanket "never" above. See FramePolicyFor.
        var (xFrame, ancestors) = FramePolicyFor(path);

        if (xFrame != "DENY")
        {
            context.Response.Headers["X-Frame-Options"] = xFrame;
            context.Response.Headers["Content-Security-Policy"] = ContentSecurityPolicy(ancestors);
        }

        // A sponsor's logo (14 Nov 2026, stream overlay plan section 1), for
        // the stream's graphics: /sponsor-logo/sponsor-logo-<12 hex>.png. Only
        // a name SponsorLogo itself makes is ever turned into a file, and
        // only a real PNG of a logo's size is served (SponsorLogo.PngBytes).
        if (path.StartsWith(SponsorLogoPath, StringComparison.Ordinal))
        {
            HandleSponsorLogo(context, path[SponsorLogoPath.Length..]);
            return;
        }

        // What viewers see (28 Nov 2026, stream setup plan S11.4): the Stream
        // page's small player holds YouTube's own player in this page,
        // because YouTube's player won't play without a page address to say
        // where it is shown. For this laptop only, and only ever a video id
        // in the frame (StreamWiring.ViewersPageHtml). Its own referrer and
        // frame rules, since every other page here sends no referrer and
        // frames nothing.
        if (path == StreamWiring.ViewersPath)
        {
            if (!context.Request.IsLocal || StreamWiring.ViewersPageHtml(context.Request.QueryString["v"]) is not { } viewers)
            {
                context.Response.StatusCode = 404;
                WriteText(context, "Not found.");
                return;
            }

            context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            context.Response.Headers["Content-Security-Policy"] = StreamWiring.ViewersPagePolicy;
            WriteHtml(context, viewers);
            return;
        }

        // Every layout as a live thumbnail, for the editor's Pick a look
        // (17 Nov 2026, WebServerService.OverlayEdit). Only looks at layouts.
        if (path == OverlayGalleryPath)
        {
            IReadOnlyList<OverlayLayout> own;

            try
            {
                own = CustomOverlayList?.Invoke() ?? Array.Empty<OverlayLayout>();
            }
            catch
            {
                own = Array.Empty<OverlayLayout>();
            }

            WriteHtml(context, BuildOverlayGalleryPage(OverlayLayouts.BuiltIns
                .Where(l => l.Id != OverlayLayouts.ResultsId)
                .Select(l => (l.Id, l.Name, l.About ?? string.Empty, true))
                .Concat(own.Select(l => (l.Id, l.Name, l.About ?? string.Empty, false)))));
            return;
        }

        // A stream overlay layout by its address (14 Nov 2026, stream overlay
        // plan section 3): /overlay/broadcast, /overlay/lower-third, ... The
        // Results table is the overlay page it has always been.
        if (path.StartsWith(OverlayPath + "/", StringComparison.Ordinal))
        {
            var id = path[(OverlayPath.Length + 1)..];

            if (id == OverlayLayouts.ResultsId)
            {
                WriteHtml(context, BuildOverlayPage());
            }
            else if (OverlayLayoutFor(id) is { } layout)
            {
                WriteHtml(context, BuildBroadcastPage(layout));
            }
            else
            {
                // An OBS source left pointing at a layout that has gone:
                // a sentence, never a blank source nobody can explain.
                context.Response.StatusCode = 404;
                WriteText(context, "This overlay isn't in HeatCaller any more. Pick another on the Web Server page and copy its address.");
            }

            return;
        }

        switch (path)
        {
            case "":
            case "/":
                // Live Results is gone from the LAN (13 Nov 2026) - the root
                // is a list of the pages left (WebServerService.Index). An OBS
                // scene still pointed at the old /?overlay=1 keeps working.
                WriteHtml(context, context.Request.QueryString["overlay"] is not null
                    ? BuildOverlayPage()
                    : BuildIndexPage());
                break;
            case OverlayPath:
                // The OBS overlay: the results table, see-through, no chrome.
                WriteHtml(context, BuildOverlayPage());
                break;
            case "/remote":
                WriteHtml(context, BuildRemotePage());
                break;
            case CameraStillPath:
                HandleCameraStill(context);
                break;
            case "/checkin":
                WriteHtml(context, BuildCheckInPage());
                break;
            case "/manage":
                WriteHtml(context, BuildManagePage());
                break;
            case WarmStandby.SnapshotPath:
                // The warm standby's copy (11 Nov 2026, Phase 6.2) - see
                // WebServerService.Standby.
                HandleStandbySnapshot(context);
                break;
            case "/api/manage":
                // HandleRequest runs on its own thread-pool thread per
                // request (see DispatchRequest) with no synchronization
                // context to deadlock against, so waiting here for the
                // async manager call keeps this method's contract - answer
                // written before it returns - the same for every case in
                // this switch.
                HandleManageAsync(context).GetAwaiter().GetResult();
                break;
            case "/api/roster":
                // Behind the check-in PIN when there is one: the list of who
                // is here is exactly what that PIN is protecting.
                if (CheckInOpen(context) && PinAccepted(context, CheckInPin, required: false, scope: "checkin"))
                {
                    WriteJson(context, BuildRosterJson());
                }

                break;
            case "/api/checkin":
                HandleCheckIn(context);
                break;
            case "/api/state":
                // The published copy, never a fresh build. See PublishState.
                //
                // No PIN and no gate, by design: it is the spectator board.
                // So nothing in it may be worth a PIN - every id in it is
                // the roster's own opaque one rather than a transponder,
                // for the reason AddIdsAndGrid gives.
                // A stream page with its sponsor graphic up says so (overlay
                // plan section 5): the logo up now is counted as on screen.
                // And the "presented by" graphics it has just put up, by
                // moment name - counted for that moment's sponsor. Both only
                // while OBS is streaming (bug hunt 29 #R1, see
                // SponsorStream.Counts). A ?demo=1 page never asks at all.
                // ?prog=1: OBS has told the page it is on the program (bug
                // hunt 29 lookback).
                CountWhatTheStreamShowed(context.Request.QueryString["sponsor"], context.Request.QueryString["shown"],
                    _sponsorUpId, _presentedIds, DateTime.UtcNow, context.Request.QueryString["prog"] == "1");

                WriteJson(context, _publishedState);
                break;
            case "/api/overlay-version":
                // An open overlay of the club's own asks every few seconds
                // whether its layout has changed (stream overlay plan
                // section 4), and redraws itself when it has.
                {
                    var id = context.Request.QueryString["id"] ?? string.Empty;
                    var known = OverlayLayoutFor(id) is not null;
                    int version;

                    try
                    {
                        version = CustomOverlayVersion?.Invoke(id) ?? 0;
                    }
                    catch
                    {
                        version = 0;
                    }

                    WriteJson(context, "{\"v\":" + version + ",\"here\":" + (known ? "true" : "false") + "}");
                }

                break;
            case "/api/look":
                // Which look the pages would be built with now - see
                // LookWatchScript. Kept out of /api/state on purpose: that
                // document is also what the relay publishes.
                WriteJson(context, "{\"v\":\"" + CurrentPageLook().Fingerprint + "\"}");
                break;
            case "/api/command":
                HandleCommand(context);
                break;
            case "/api/callmenu":
                HandleCallMenu(context);
                break;
            case AnnouncerPath:
                WriteHtml(context, BuildAnnouncerPage());
                break;
            case AnnouncerIconPath:
                HandleAnnouncerIcon(context);
                break;
            case "/api/announcer":
                // The iPad Announcer (6 Dec 2026, Asher) - see WebServerService.Announcer.
                HandleAnnouncerView(context);
                break;
            case "/api/announcer/press":
                HandleAnnouncerPress(context);
                break;
            case "/logo.png":
                HandleLogo(context);
                break;
            case "/shoutout":
                // The room's way into the broadcast - see
                // WebServerService.Notes. Served even when the club has it
                // switched off, with the page saying so, because a club
                // that printed the address on a poster should get an
                // explanation rather than a 404.
                WriteHtml(context, BuildNotePage());
                break;
            case "/api/note":
                HandleClubNote(context);
                break;
            case "/vote":
                // The room's vote on who wins - see
                // WebServerService.Vote. Served even when the club has it
                // switched off, with the page saying no vote is running,
                // for the same reason /shoutout is.
                WriteHtml(context, BuildVotePage());
                break;
            case "/api/vote/ballot":
                HandleVoteBallot(context);
                break;
            case "/api/vote":
                HandleRoomVote(context);
                break;
            case "/broadcast":
                // The broadcast graphics for OBS - see WebServerService.Camera.
                WriteHtml(context, BuildBroadcastPage());
                break;
            case "/camera":
            case "/api/camera/shots":
            case "/api/camera/frame":
                // The photo-finish camera, on this PC only - see WebServerService.Camera.
                HandleCamera(context, path);
                break;
            case StreamMix.Path:
                // WHY (28 Nov 2026, stream setup plan S9.3): the stream's
                // own sound, for an OBS media source on the streaming PC (or
                // this one) - see StreamMix. Played on a thread of its own,
                // so this request thread returns at once and the response
                // stays open until OBS lets it go.
                if (StreamMix.Current is not { } streamMix || !streamMix.Running)
                {
                    context.Response.StatusCode = 404;
                    WriteText(context, "The stream sound is off. Turn on race video and the stream mix in HeatCaller.");
                }
                else if (!streamMix.TryServe(context))
                {
                    context.Response.StatusCode = 503;
                    WriteText(context, $"The stream sound is already playing in {StreamMix.MostListeners} places. Close one and try again.");
                }

                break;
            default:
                context.Response.StatusCode = 404;
                WriteText(context, "Not found");
                break;
        }
    }

    /// <summary>
    /// The phone remote's MORE CALLS list (29 Nov 2026, call-up menu plan
    /// step 6): Call Up's right-click choices as the laptop has them now.
    /// Behind the remote's PIN, like the commands, as it names marshals and
    /// the drivers still to go through tech. Asked again each time MORE CALLS
    /// is opened, so a list is never one from an earlier race.
    /// </summary>
    private void HandleCallMenu(HttpListenerContext context)
    {
        if (!IsAppWrite(context) || !PinAccepted(context, Pin, required: true, scope: "remote")
            || !HostAccepting(context))
        {
            return;
        }

        IReadOnlyList<RemoteCall>? calls;

        try
        {
            calls = CallMenu?.Invoke();
        }
        catch
        {
            calls = null;
        }

        if (calls is null)
        {
            context.Response.StatusCode = 503;
            WriteJson(context, "{\"ok\":false,\"error\":\"The laptop couldn't list the calls just now. Try again.\"}");
            return;
        }

        WriteJson(context, CallMenuJson(calls));
    }

    /// <summary>MORE CALLS' list as the page reads it.</summary>
    internal static string CallMenuJson(IReadOnlyList<RemoteCall> calls) => JsonSerializer.Serialize(new
    {
        ok = true,
        calls = calls.Select(c => new { action = c.Action, group = c.Group, label = c.Label, on = c.Enabled, words = c.Words }),
    });

    private void HandleCommand(HttpListenerContext context)
    {
        if (!IsAppWrite(context) || !PinAccepted(context, Pin, required: true, scope: "remote")
            || !HostAccepting(context))
        {
            return;
        }

        var query = context.Request.QueryString;
        var action = query["action"];

        var allowed = new[] { "stage", "countdown", "green", "yellow", "red", "checkered", "reset", "sayagain", "skip", "holdtalk", "callup", "autohold", "autoplus", "autonow", "marshalsin" };
        // MORE CALLS' picks ("callup:marshal:Sam") are checked whole by RemoteCalls.Parse.
        if (action is null || (!allowed.Contains(action) && RemoteCalls.Parse(action) is null))
        {
            context.Response.StatusCode = 400;
            WriteJson(context, "{\"ok\":false,\"error\":\"Unknown action\"}");
            return;
        }

        var force = query["force"] == "1";

        // The race the phone's yes was about, when the page says: the
        // question below carries the race it was asked about, and the page
        // sends that back with force=1. Optional - an older page's force=1
        // is taken as before.
        int? shownRace = int.TryParse(query["raceGeneration"], System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var parsedRace)
            ? parsedRace
            : null;

        // Read once, from this request thread; the host checks again on the
        // UI thread before acting.
        var raceNow = _race.SessionGeneration;

        // A yes about a race that is no longer the one on track is no yes
        // for this one: asked again, about this one.
        var confirmedHere = force && (shownRace is not { } shown || shown == raceNow);

        // Staging or counting down over a running race wipes its standings,
        // and a button on a phone in a pocket is one brush away from it. The
        // page sends every press without force=1 first; over a running race
        // it is answered with this question, which the page puts to its user,
        // and it sends the command again with force=1 on a yes. The page used
        // to ask first, from the state it last saw - and practice, which runs
        // in the Racing state too, was asked about a race that wasn't there.
        // Not for practice: Race Control refuses Stage and Countdown then,
        // and says why. Read from a request thread, but these are single
        // reads, and the host checks again on the UI thread before acting.
        if (!confirmedHere && (action is "stage" or "countdown") && _race.State == RaceState.Racing && !_race.IsPracticeMode)
        {
            context.Response.StatusCode = 409;
            WriteJson(context, JsonSerializer.Serialize(new
            {
                ok = false,
                confirm = true,
                error = _race.IsDemoMode
                    ? "A demo is running - this would end it."
                    : "A race is running - this would wipe its standings.",
                raceGeneration = raceNow,
            }));
            return;
        }

        // Read once: the host can set or clear it from its own thread while
        // this request is on its way through.
        var run = RunCommand;

        if (run is null)
        {
            context.Response.StatusCode = 503;
            WriteJson(context, "{\"ok\":false,\"error\":\"Laptop still starting - try again in a moment.\"}");
            return;
        }

        var name = action.ToUpperInvariant();
        var confirmed = force ? " (confirmed over a running race)" : string.Empty;

        // Here, just before Race Control is asked - the checks above cost
        // the laptop nothing, and the question over a running race is free
        // to ask. There used to be no limit at all: see RemoteCommandGate.
        switch (BeginCommand(ClientKey(context), name, out var running))
        {
            case RemoteCommandGate.Answer.Busy:
                context.Response.StatusCode = 503;
                context.Response.AddHeader("Retry-After", "1");
                WriteJson(context, JsonSerializer.Serialize(new
                {
                    ok = false,
                    error = $"NOT sent - the laptop is still carrying out {running}. "
                        + "Check the flag, then press again if it is still needed.",
                }));
                StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [web] Remote command: {action}{confirmed} - turned away, {running} was still being carried out.");
                return;

            case RemoteCommandGate.Answer.TooMany:
                context.Response.StatusCode = 429;
                context.Response.AddHeader("Retry-After", "60");
                WriteJson(context, "{\"ok\":false,\"error\":\"NOT sent - too many commands in the last minute. Wait a minute, and check the laptop.\"}");
                StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [web] Remote command: {action}{confirmed} - turned away, too many commands in the last minute.");
                return;
        }

        RemoteCommandOutcome outcome;

        try
        {
            // On this request's own thread, and it can take a few seconds:
            // the host waits for Race Control to finish with the command, so
            // the phone can be told what it did. See RunCommand.
            outcome = run(action, force, shownRace);
        }
        catch (Exception ex)
        {
            // Whether it ran before it failed is not something this can
            // know, so the phone is told neither - only to look.
            context.Response.StatusCode = 500;
            WriteJson(context, JsonSerializer.Serialize(new
            {
                ok = false,
                error = "The laptop hit a problem with that command. Check the laptop before trying again.",
            }));
            StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [web] Remote command: {action}{confirmed} - failed on the laptop ({ex.Message}). The phone was told to check the laptop.");
            return;
        }
        finally
        {
            // Whatever became of it, this phone is about to be answered -
            // the next command may go.
            _commands.End();
        }

        // The phone used to be answered {"ok":true} - shown as "GREEN sent" -
        // as soon as the command had been handed to the UI thread, whatever
        // Race Control did with it next, so a command it refused still read
        // as sent. Each answer now says what became of it, in Race Control's
        // own words; a host that gave none gets a plain sentence for the
        // phone rather than a blank line. The page puts the command's name
        // in front of a refusal or a wait itself ("GREEN not done: ..."), so
        // those sentences do not repeat it.
        var said = string.IsNullOrWhiteSpace(outcome.Message) ? null : outcome.Message.Trim();

        int status;
        string answer;
        string logged;

        switch (outcome.Status)
        {
            case RemoteCommandStatus.Done:
                said ??= $"{name} done.";
                status = 200;
                answer = JsonSerializer.Serialize(new { ok = true, message = said });
                logged = $"done. The phone was told \"{said}\"";
                break;

            case RemoteCommandStatus.Refused:
                // 409 like the "a race is running" answer above, but never
                // with "confirm": that flag is how the page tells the two
                // apart. That one asks the phone a question; this one is
                // final, and the phone shows the command as NOT done.
                said ??= "Race Control did not do it - check the laptop to see why.";
                status = 409;
                answer = JsonSerializer.Serialize(new { ok = false, refused = true, error = said });
                logged = $"refused. The phone was told \"{said}\"";
                break;

            case RemoteCommandStatus.Waiting:
                // It reached Race Control, which had not finished with it
                // when the phone had to be answered - usually a question on
                // the laptop. Sent, then, but what happens is up to the laptop.
                said ??= "Race Control has not finished with it - check the laptop.";
                status = 202;
                answer = JsonSerializer.Serialize(new { ok = true, waiting = true, message = said });
                logged = $"still waiting on the laptop. The phone was told \"{said}\"";
                break;

            case RemoteCommandStatus.NeedsConfirm:
                // A race went green while the command was on its way: the
                // same question the check above asks, so the page asks its
                // user and sends it again with force=1 on a yes.
                said ??= "A race is running - this would wipe its standings.";
                status = 409;
                answer = JsonSerializer.Serialize(new { ok = false, confirm = true, error = said, raceGeneration = _race.SessionGeneration });
                logged = $"needs the phone's yes - a race is running. The phone was asked \"{said}\"";
                break;

            case RemoteCommandStatus.NotDelivered:
                said ??= "The laptop could not take that command just now - it was NOT sent. Try again.";
                status = 503;
                answer = JsonSerializer.Serialize(new { ok = false, error = said });
                logged = $"the laptop could not take it just then. The phone was told \"{said}\"";
                break;

            default:
                // An answer this version does not know. Claimed neither way.
                said = "The laptop did not say what became of that command. Check the laptop before trying again.";
                status = 500;
                answer = JsonSerializer.Serialize(new { ok = false, error = said });
                logged = $"race control answered {outcome.Status}, which this version does not know. The phone was told to check the laptop.";
                break;
        }

        // Answered first and logged after, so the log can never be what
        // keeps the phone from hearing back.
        context.Response.StatusCode = status;
        WriteJson(context, answer);
        StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [web] Remote command: {action}{confirmed} - {logged}");
    }

    private string BuildRosterJson()
    {
        // Read once into a local: the field can be swapped by the UI thread
        // between two reads, and a list that changed halfway through being
        // serialised is the kind of fault nobody ever reproduces.
        var view = _rosterView;
        var roster = view.Entries;

        return JsonSerializer.Serialize(new
        {
            // An opaque id, never the transponder - see RosterView.
            drivers = roster.Select((d, i) => new
            {
                t = view.Ids[i],
                n = d.Name,
                c = d.ClassName,
                @in = d.CheckedIn,
            }),
            checkedIn = roster.Count(d => d.CheckedIn),
            total = roster.Count,
        });
    }

    /// <summary>
    /// Takes one check-in write slot for this request - this phone's share,
    /// and everybody's together - or answers 429 and returns false.
    ///
    /// The all-devices ceiling is the backstop the per-device count needs:
    /// the count is by address, an address is cheap to change on a venue's
    /// Wi-Fi, and with a blank check-in PIN there is no PIN limit behind it.
    /// Every accepted change is a flushed write on the UI thread, so a
    /// script toggling somebody in and out from a few dozen addresses
    /// starved the race tick (25 Sep security audit).
    /// </summary>
    private bool ReserveCheckInWrite(HttpListenerContext context)
    {
        var device = ClientKey(context);

        if (!_checkInWrites.TryReserve(device, out var ticket))
        {
            context.Response.StatusCode = 429;
            WriteJson(context, "{\"ok\":false,\"error\":\"Too many changes from this phone. Wait a minute.\"}");
            return false;
        }

        if (!_checkInWritesAll.TryReserve("all", out _))
        {
            // Not this phone's doing - its own count is given back.
            _checkInWrites.Release(device, ticket);
            context.Response.StatusCode = 429;
            WriteJson(context, "{\"ok\":false,\"error\":\"The laptop is taking a lot of check-ins right now. Try again in a minute, or check in at the desk.\"}");
            return false;
        }

        return true;
    }

    private void HandleCheckIn(HttpListenerContext context)
    {
        if (!IsAppWrite(context) || !CheckInOpen(context)
            || !PinAccepted(context, CheckInPin, required: false, scope: "checkin")
            || !HostAccepting(context))
        {
            return;
        }

        var query = context.Request.QueryString;

        var raw = (query["t"] ?? string.Empty).Trim();

        if (raw.Length == 0)
        {
            context.Response.StatusCode = 400;
            WriteJson(context, "{\"ok\":false,\"error\":\"No driver\"}");
            return;
        }

        var view = _rosterView;

        // A row on the page sends the opaque id it was given. A phone that
        // managed to read a printed badge sends the badge payload as it
        // was scanned - the MZRD: form or an online badge link - and that
        // is unwrapped here rather than in the page, which keeps one
        // definition of what a badge is: the same one the USB scanner on
        // the Entries page uses. A bare transponder number is no longer
        // accepted; no page this server serves is given one as an id any
        // more. That claim was wrong for a while: /api/state, which needs
        // no PIN, keyed its rows, its map cars and its follow list by
        // transponder until 9 Oct 2026 - see AddIdsAndGrid.
        // Set once this request has used up a write slot, so a badge that
        // turns out to be a real change is not charged twice.
        var reserved = false;

        if (!view.ById.TryGetValue(raw.ToLowerInvariant(), out var known))
        {
            // A badge payload carries the transponder itself - the durable
            // number the opaque ids exist to keep off the wire. Answered
            // "not on this list" or "already so" for free, it was an oracle:
            // probe a number, meeting after meeting, and learn whether that
            // car is here tonight (25 Sep security audit). Every answer to
            // this path now costs a slot, whatever it turns out to be.
            if (!ReserveCheckInWrite(context))
            {
                return;
            }

            reserved = true;

            var transponder = QrBadgeRenderer.ParsePayload(raw);

            known = string.IsNullOrWhiteSpace(transponder)
                ? null
                : view.Entries.FirstOrDefault(d =>
                    string.Equals(d.Transponder, transponder, StringComparison.OrdinalIgnoreCase));
        }

        if (known is null)
        {
            context.Response.StatusCode = 404;
            WriteJson(context, "{\"ok\":false,\"error\":\"Not a driver on this list\"}");
            return;
        }

        // That driver's own PIN, before anything is changed or even said
        // about them (26 Oct 2026 - see _racerPinChecks): the wall PIN
        // above only opens the list, and a QR badge carries the transponder,
        // which is no secret. Before "already so", too, or that answer would
        // tell a stranger whether somebody is here.
        if (!RacerPinAccepted(context, known))
        {
            return;
        }

        var wanted = !string.Equals(query["state"], "out", StringComparison.OrdinalIgnoreCase);

        // Already so: nothing to do, and nothing to write. A double tap, or
        // a badge scanned twice, used to be a disk write and a rebuild of
        // the Entries page each time.
        if (known.CheckedIn == wanted)
        {
            WriteJson(context, "{\"ok\":true}");
            return;
        }

        // Bug hunt 14 (7 Nov 2026): not onto a closed day - see
        // _checkInDayClosedReason. Refused here, before it is handed over or
        // assumed, so the phone says why instead of "checked in". After the
        // driver's own PIN, as every answer about a driver is. The laptop
        // still refuses it too (MainForm.ApplyPhoneCheckIn), for a day
        // closed since the last publish.
        if (_checkInDayClosedReason is { } dayClosed)
        {
            context.Response.StatusCode = 503;
            WriteJson(context, JsonSerializer.Serialize(new { ok = false, error = dayClosed }));
            return;
        }

        if (!reserved && !ReserveCheckInWrite(context))
        {
            return;
        }

        var handler = CheckInRequested;

        if (handler is null)
        {
            context.Response.StatusCode = 503;
            WriteJson(context, "{\"ok\":false,\"error\":\"Laptop still starting - try again in a moment.\"}");
            return;
        }

        handler(known.Transponder, wanted);
        AssumeCheckIn(view, known, wanted);
        StatusMessage?.Invoke($"[web] {known.Name} checked {(wanted ? "in" : "out")} from a phone.");

        // Optimistic: the change is applied on the UI thread a moment from
        // now, and the page's next poll is what confirms it. Saying "ok"
        // here means "accepted", which is the only honest thing a
        // fire-and-forget endpoint can say.
        WriteJson(context, "{\"ok\":true}");
    }

    /// <summary>
    /// Marks a driver in or out in this server's own copy of the roster, as
    /// the host is about to in its store.
    ///
    /// The "already so" check above reads this copy, and the host's
    /// republish can be a moment behind. Without this, a quick in-then-out
    /// from one phone found the copy still saying "out" and answered the
    /// out as already done - while the store had them in. The host's next
    /// publish replaces this with the real thing either way.
    /// </summary>
    private void AssumeCheckIn(RosterView view, CheckInEntry known, bool wanted)
    {
        // Under the gate, so the check and the replace are one step - see
        // _rosterGate.
        lock (_rosterGate)
        {
            var current = _rosterView;

            // Only on the copy this request read, or on one made from it by
            // another phone's tap a moment ago - those share its id list,
            // and building on them keeps both taps rather than letting the
            // second quietly undo the first. Anything else is a roster the
            // host has published since, which is better than this guess.
            if (!ReferenceEquals(current.Ids, view.Ids))
            {
                return;
            }

            var index = -1;

            for (var i = 0; i < view.Entries.Count; i++)
            {
                if (ReferenceEquals(view.Entries[i], known))
                {
                    index = i;
                    break;
                }
            }

            if (index < 0 || index >= current.Entries.Count)
            {
                return;
            }

            var entries = current.Entries.ToList();
            entries[index] = entries[index] with { CheckedIn = wanted };

            var byId = new Dictionary<string, CheckInEntry>(StringComparer.Ordinal);

            for (var i = 0; i < entries.Count; i++)
            {
                byId.TryAdd(current.Ids[i], entries[i]);
            }

            _roster = entries;
            _rosterView = new RosterView(entries, current.Ids, byId);
        }
    }

    /// <summary>
    /// The most a /manage request's body is read before it is refused. Well
    /// above RaceDayService.MaxRequestChars (64K characters, checked once
    /// the body is parsed) - this is the transport's own, cheaper backstop
    /// so nobody has to buffer an unbounded body to find out it is too big.
    /// </summary>
    private const int MaxManageBodyBytes = 256 * 1024;

    /// <summary>
    /// The race-day manager's one JSON endpoint. Thin on purpose - the only
    /// thing this method decides is who may ask (the CSRF header, the
    /// manager PIN, a body that isn't absurd, and for race.flag the same
    /// RemoteCommandGate as /api/command); what a request means,
    /// whether it needs a yes first, and whether the laptop is too busy for
    /// it are all RaceDayService.HandleJsonAsync's job, and it always
    /// answers with well-formed JSON, never an exception - so whatever it
    /// comes back with is written straight to the phone.
    /// </summary>
    private async Task HandleManageAsync(HttpListenerContext context)
    {
        if (!IsAppWrite(context)
            || !PinAccepted(context, ManagerPin, required: true, scope: "manager", isUsable: RaceDayService.IsUsableManagerPin)
            || !HostAccepting(context))
        {
            return;
        }

        // Set once, by MainForm, before the window is ever shown - see
        // WireRaceDayService - so this is really a guard against a future
        // caller that starts the server without it, not something a phone
        // should ever see in practice.
        if (Manager is not { } manager)
        {
            context.Response.StatusCode = 503;
            WriteJson(context, "{\"ok\":false,\"error\":\"The race-day manager isn't ready yet - try again in a moment.\"}");
            return;
        }

        string? body;

        try
        {
            body = await ReadCappedBodyAsync(context.Request, MaxManageBodyBytes).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or HttpListenerException)
        {
            // The phone went away mid-upload - not worth a 500 and a log
            // line, since there is nobody left to read either. Aborted
            // rather than just left, so the listener lets go of the request.
            try
            {
                context.Response.Abort();
            }
            catch
            {
                // Already gone.
            }

            return;
        }

        if (body is null)
        {
            context.Response.StatusCode = 413;
            WriteJson(context, "{\"ok\":false,\"error\":\"That request was too big.\"}");
            return;
        }

        // A flag from the Race tab goes through the same gate as the flag
        // remote's (/api/command): one command at a time across both pages,
        // and the same per-device and all-devices counts. This endpoint used
        // to have none. Each race.flag is answered "sent" at once and posts
        // Race Control's trigger to the UI thread unconditionally, so a
        // marshal tapping RED five times on laggy Wi-Fi got five red flags,
        // five announcements and five forced journal writes mid-race - and a
        // script with the manager PIN could queue hundreds ahead of the race
        // tick, the very flood RemoteCommandGate closed on /api/command. The
        // rest of /manage is left as it was: those ops change the program or
        // results, not the race on track, and RaceDayService checks them.
        var (isFlag, flagName, requestId) = ManageFlagRequest(body);
        var gated = false;

        if (isFlag)
        {
            switch (BeginCommand(ClientKey(context), flagName, out var running))
            {
                case RemoteCommandGate.Answer.Busy:
                    context.Response.StatusCode = 503;
                    context.Response.AddHeader("Retry-After", "1");
                    WriteJson(context, JsonSerializer.Serialize(new
                    {
                        id = requestId,
                        ok = false,

                        // The laptop was reached and said no: the page keeps
                        // the line up rather than letting its next poll wipe
                        // it (see sayFailure in the page).
                        notSent = true,
                        error = $"NOT sent - the laptop is still carrying out {running}. "
                            + "Check the flag, then press again if it is still needed.",
                    }));
                    StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [web] Race-day manager flag: {flagName} - turned away, {running} was still being carried out.");
                    return;

                case RemoteCommandGate.Answer.TooMany:
                    context.Response.StatusCode = 429;
                    context.Response.AddHeader("Retry-After", "60");
                    WriteJson(context, JsonSerializer.Serialize(new
                    {
                        id = requestId,
                        ok = false,
                        notSent = true,
                        error = "NOT sent - too many commands in the last minute. Wait a minute, and check the laptop.",
                    }));
                    StatusMessage?.Invoke($"{AppTime.LogStampNow()}  [web] Race-day manager flag: {flagName} - turned away, too many commands in the last minute.");
                    return;
            }

            gated = true;
        }

        // The server's own stop token: if the laptop stops the web server
        // mid-request, this unblocks rather than riding out its own
        // ten-to-seventy-second timeouts for an answer nobody can send any
        // more.
        Task<string> pending;

        try
        {
            // Inside the try: reading the token of a server being stopped
            // can throw, and the gate must still be let go.
            pending = manager.HandleJsonAsync(body, RaceDayChannel.WiFi, _cts?.Token ?? CancellationToken.None);

            // Held until the op has run on the UI thread (which posts the
            // flag's trigger there before it answers, so the next command's
            // op lands behind it) - but no longer than CommandGateHold. It
            // used to be held for the whole of HandleJsonAsync, up to ten
            // seconds and then sixty more on a busy laptop, and a RED from
            // the flag remote in that window was refused. Now, as on
            // /api/command, a laptop that is not keeping up gets at most one
            // flag every three seconds.
            if (gated)
            {
                await Task.WhenAny(pending, Task.Delay(CommandGateHold)).ConfigureAwait(false);
            }
        }
        finally
        {
            // Exactly once - End does not know whose command it is ending,
            // so letting go again later could open the gate under the next
            // one.
            if (gated)
            {
                _commands.End();
            }
        }

        var answer = await pending.ConfigureAwait(false);

        WriteJson(context, answer);
    }

    /// <summary>
    /// Whether a /manage body asks for race.flag, and if so the flag as the
    /// phone shows it ("RED") and the request's id to echo back. Only a peek
    /// for the gate - anything unreadable is left for RaceDayService to turn
    /// down in its own words.
    /// </summary>
    internal static (bool IsFlag, string Name, string? Id) ManageFlagRequest(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 16 });
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("op", out var op) || op.ValueKind != JsonValueKind.String
                || op.GetString()?.Trim() != "race.flag")
            {
                return (false, string.Empty, null);
            }

            string? id = null;

            if (root.TryGetProperty("id", out var idValue))
            {
                id = idValue.ValueKind switch
                {
                    JsonValueKind.String => idValue.GetString(),
                    JsonValueKind.Number => idValue.GetRawText(),
                    _ => null,
                };

                if (id is { Length: > 100 })
                {
                    id = id[..100];
                }
            }

            var name = root.TryGetProperty("args", out var args) && args.ValueKind == JsonValueKind.Object
                && args.TryGetProperty("flag", out var flag) && flag.ValueKind == JsonValueKind.String
                ? (flag.GetString() ?? string.Empty).Trim().ToUpperInvariant()
                : string.Empty;

            // Counted even with no readable flag: it is still a race.flag
            // request, and a junk one should not be a way round the count.
            return (true, name.Length is > 0 and <= 20 ? name : "a flag", id);
        }
        catch (JsonException)
        {
            return (false, string.Empty, null);
        }
    }

    /// <summary>
    /// Reads a request body up to <paramref name="maxBytes"/> and stops,
    /// returning null rather than the (start of a) body that turns out to
    /// be bigger. Nothing before /manage ever read a request body in this
    /// server, so there was no existing helper to share.
    /// </summary>
    private static async Task<string?> ReadCappedBodyAsync(HttpListenerRequest request, int maxBytes)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        var stream = request.InputStream;

        while (true)
        {
            var read = await stream.ReadAsync(chunk, 0, chunk.Length).ConfigureAwait(false);

            if (read == 0)
            {
                break;
            }

            buffer.Write(chunk, 0, read);

            if (buffer.Length > maxBytes)
            {
                return null;
            }
        }

        // Always UTF-8 regardless of what the request claims: every caller
        // is this page's own fetch(), whose body is JSON.stringify's output,
        // which is UTF-8 whatever charset (if any) the browser happens to
        // put on the Content-Type header.
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }
    /// <summary>
    /// The club logo for the pages' header bar. Only ever the logo file the
    /// app made (ClubLogo.PngBytes checks the stored name and that it really
    /// is a PNG), so a settings file naming some other file cannot turn this
    /// into a way to read it. Sent as image/png because nosniff means a
    /// browser takes the type at its word. Any query string (the pages add
    /// ?v= so a new logo is never mistaken for the old one) is ignored.
    /// </summary>
    /// <summary>
    /// The club's own overlay layouts (section 4), by id - set by MainForm
    /// once the store is loaded. Read on the server's thread: the store
    /// hands back copies, never the layouts it is editing.
    /// </summary>
    internal Func<string, OverlayLayout?>? CustomOverlay { get; set; }

    /// <summary>The club's own layouts, in order, for the editor's Pick a look (/overlay-gallery).</summary>
    internal Func<IReadOnlyList<OverlayLayout>>? CustomOverlayList { get; set; }

    /// <summary>How many times one of the club's own layouts has changed - an open overlay page redraws when it moves (section 4).</summary>
    internal Func<string, int>? CustomOverlayVersion { get; set; }

    /// <summary>A layout by its address part: a preset, else one of the club's own, else null.</summary>
    internal OverlayLayout? OverlayLayoutFor(string id)
    {
        if (OverlayLayouts.BuiltIn(id) is { } preset)
        {
            return preset;
        }

        try
        {
            return CustomOverlay?.Invoke(id);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Where sponsor logos are served from - see HandleSponsorLogo.</summary>
    internal const string SponsorLogoPath = "/sponsor-logo/";

    /// <summary>The address of a sponsor's logo on this server, or empty when the name isn't one SponsorLogo makes.</summary>
    internal static string SponsorLogoUrl(string? fileName) =>
        SponsorLogo.IsLogoName(fileName) ? SponsorLogoPath + fileName : string.Empty;

    private static void HandleSponsorLogo(HttpListenerContext context, string fileName)
    {
        var bytes = SponsorLogo.PngBytes(fileName);

        if (bytes is null)
        {
            context.Response.StatusCode = 404;
            WriteText(context, "Not found");
            return;
        }

        // A name is never reused (each upload makes a new one), so a stream
        // source may keep it as long as it likes.
        context.Response.ContentType = "image/png";
        context.Response.Headers["Cache-Control"] = "public, max-age=86400, immutable";
        context.Response.ContentLength64 = bytes.Length;
        context.Response.OutputStream.Write(bytes, 0, bytes.Length);
        context.Response.OutputStream.Close();
    }

    /// <summary>
    /// The camera's last picture (29 Nov 2026, Stream page overhaul G6): the
    /// Studio's preview draws the graphics over it (&amp;behind=camera), so
    /// "will the leaderboard cover the start line?" is answered by looking.
    /// From the laptop's own copy of OBS's camera picture; never cached.
    /// </summary>
    public const string CameraStillPath = "/stream/camera.png";

    /// <summary>Whether the camera's last picture may be handed over: only to this PC itself. See HandleCameraStill.</summary>
    internal static bool CameraStillAllowed(bool fromThisPc) => fromThisPc;

    /// <summary>The camera's last picture as PNG bytes, or null when there's none yet.</summary>
    public Func<byte[]?>? CameraStill { get; set; }

    private void HandleCameraStill(HttpListenerContext context)
    {
        // WHY (29 Nov 2026, bug hunt 25 #6): the picture was handed to
        // anybody who asked. A phone on the club Wi-Fi could open this
        // address and watch the camera - the pits, the drivers' stand,
        // juniors among them - refreshed every few seconds whenever OBS was
        // connected: before Go live, during Be right back, after the stream
        // had stopped. The only reader is the Studio's preview on this
        // laptop, which asks through localhost, so like the finish camera
        // (HandleCamera) it answers this PC and nothing else - and says
        // "not found", the same as when there is no picture.
        if (!CameraStillAllowed(FromThisPc(context)))
        {
            context.Response.StatusCode = 404;
            WriteText(context, "Not found");
            return;
        }

        var bytes = CameraStill?.Invoke();

        if (bytes is null)
        {
            context.Response.StatusCode = 404;
            WriteText(context, "Not found");
            return;
        }

        context.Response.ContentType = "image/png";
        context.Response.Headers["Cache-Control"] = "no-store";
        context.Response.ContentLength64 = bytes.Length;
        context.Response.OutputStream.Write(bytes, 0, bytes.Length);
        context.Response.OutputStream.Close();
    }

    private void HandleLogo(HttpListenerContext context)
    {
        var bytes = _settings is null ? null : ClubLogo.PngBytes(_settings.RelayLogoFile);

        if (bytes is null)
        {
            context.Response.StatusCode = 404;
            WriteText(context, "Not found");
            return;
        }

        context.Response.ContentType = "image/png";
        context.Response.ContentLength64 = bytes.Length;
        context.Response.OutputStream.Write(bytes, 0, bytes.Length);
        context.Response.OutputStream.Close();
    }

    /// <summary>
    /// The name to show for a transponder, or - when nobody has named it -
    /// the raw id on the LAN pages and "Unnamed driver" on the relay copy.
    /// The LAN pages are only reachable from the venue's Wi-Fi, and the
    /// person reading them may be the one holding that transponder; the
    /// relay is the whole internet, where a number next to a car is a
    /// tracking key.
    /// </summary>
    private string DisplayNameFor(string transponder, bool publicCopy = false)
    {
        // Names, not the store: threaded this may be off the UI thread (24
        // Oct 2026, timing layer, P8 - see WebServerService.LiveInputs).
        var profile = Names.Get(transponder);

        if (!string.IsNullOrWhiteSpace(profile?.DriverName))
        {
            return profile!.DriverName;
        }

        return publicCopy ? RelayDocuments.UnnamedDriver : transponder;
    }

    /// <summary>Guards a build of the live-state document. See BuildStateJson.</summary>
    private readonly object _stateGate = new();

    /// <summary>
    /// The last state document built - on the UI thread, or threaded by
    /// MainForm.LiveState off it - for request threads to serve.
    ///
    /// Volatile, and replaced whole: a reader gets either the previous
    /// document or the new one, never half of either.
    /// </summary>
    private volatile string _publishedState = "{}";

    /// <summary>
    /// Rebuilds the document /api/state serves. Inline, UI thread only.
    /// Threaded (timing on its own thread), from MainForm.LiveState's
    /// worker off the UI as well - see the remarks.
    ///
    /// Requests used to build it themselves, on a thread-pool thread. That
    /// meant every phone in the building was walking the race session's
    /// standings several times a second while the lap pipeline was adding
    /// to them - and the standings are a plain dictionary, so
    /// "Collection was modified" was one lap away at any moment. What a
    /// spectator saw was the page going blank mid-race, which is the one
    /// time anybody is looking at it.
    ///
    /// Building on a timer instead costs a document nobody reads when the
    /// page is closed, and the page polls once a second anyway, so nothing
    /// on screen is any staler than it was.
    /// </summary>
    /// <remarks>
    /// WHY (24 Oct 2026, timing layer, P8): built on the UI thread, the
    /// document froze whenever the window did - and with timing on its own
    /// thread the race goes on regardless, so every phone and the relay
    /// showed a race that had stopped. Threaded, MainForm builds it from a
    /// thread-pool timer instead (MainForm.LiveState): the race is read from
    /// the timing thread, the profiles from their frozen view, and what only
    /// the window can read from what it last captured (CaptureUiSide and the
    /// frozen feeds). Built and published inside _stateGate (BuildAndPublish),
    /// so a forced publish from the window and the worker's never land out
    /// of order. Inline it is the same build on the UI thread as before.
    /// </remarks>
    public void PublishState(bool force = false)
    {
        if (!force && !IsRunning)
        {
            return;
        }

        try
        {
            BuildAndPublish();
        }
        catch (Exception ex)
        {
            // Kept, rather than thrown into a UI timer where it would take
            // the app down. The page goes on serving the last good copy.
            StatusMessage?.Invoke($"[web] Couldn't refresh the live state: {ex.Message}");
        }
    }

    private AchievementStore? _achievements;
    private DateTime _achievementsReadUtc = DateTime.MinValue;
    private (string Path, DateTime WriteUtc, long Length) _achievementsStamp;
    private bool _achievementsLoadFailed;
    private DateTime _achievementsLoadUtc;
    private int _achievementsFailedLoads;

    /// <summary>
    /// How long to wait before reading an unreadable achievements file
    /// again (22 Oct 2026, known issues): 15 seconds after the first
    /// failure, doubling to the old 5 minutes. A backup tool's lock is
    /// usually gone in seconds, and the pages showed no badges at all for
    /// the whole 5 minutes after one locked read.
    /// </summary>
    internal static TimeSpan AchievementRetryAfter(int failedLoads)
    {
        if (failedLoads <= 1)
        {
            return TimeSpan.FromSeconds(15);
        }

        var seconds = 15.0 * Math.Pow(2, Math.Min(failedLoads - 1, 10));
        return TimeSpan.FromSeconds(Math.Min(seconds, 300));
    }

    /// <summary>
    /// Earned badges, re-read from disk at most every few seconds.
    ///
    /// Loading them per request was tolerable when a request was the only
    /// thing asking. The document is built on a timer now, and reading a
    /// file from the UI thread twice a second is how a race night acquires
    /// a stutter. A badge awarded between reads appears within a few
    /// seconds, which is soon enough for a spectator page.
    /// </summary>
    private AchievementStore EarnedBadges()
    {
        if (_achievements is null || DateTime.UtcNow - _achievementsReadUtc > TimeSpan.FromSeconds(5))
        {
            // WHY (20 Oct 2026): this used to reload every 5 s regardless.
            // A damaged achievements.json does not throw - Load() keeps a
            // full copy of it aside and puts a storage warning on the
            // console, then hands back an empty store - so a truncated file
            // made a new "achievements.json.unreadable-*" copy and a new
            // console line every 5 s all night, on the UI thread. Now the
            // file is only re-read when it has actually changed (its path,
            // write time or length differ), and a load that failed is
            // retried on a short clock that backs off to 5 minutes (for a
            // file a backup tool had locked - AchievementRetryAfter). A healthy file is still picked up within 5 s of a write.
            var path = Path.Combine(AppPaths.Root, "achievements.json");
            (string Path, DateTime WriteUtc, long Length) stamp = (path, DateTime.MinValue, 0);

            try
            {
                var fi = new FileInfo(path);

                if (fi.Exists)
                {
                    stamp = (path, fi.LastWriteTimeUtc, fi.Length);
                }
            }
            catch
            {
                // Couldn't look at it: treat it as missing; Load() decides.
            }

            // The retry is timed from the last real load
            // (_achievementsLoadUtc), not from the last look at the file, so
            // the look itself still happens at most every 5 s even while a
            // load is failing.
            var retryFailed = _achievementsLoadFailed
                && DateTime.UtcNow - _achievementsLoadUtc > AchievementRetryAfter(_achievementsFailedLoads);

            if (_achievements is null || stamp != _achievementsStamp || retryFailed)
            {
                var loaded = AchievementStore.Load();

                // A LOCKED READ KEEPS THE LAST GOOD COPY (22 Oct 2026): the
                // badges did not go anywhere because a backup tool held the
                // file for a moment, so the pages go on showing them.
                _achievements = loaded.LoadedUnreadable && _achievements is { LoadedUnreadable: false } lastGood
                    ? lastGood
                    : loaded;
                _achievementsStamp = stamp;
                // Only a file that could not be read at all (LoadedUnreadable:
                // locked or refused) is retried on the backing-off clock. A file
                // that read but would not parse is left until it changes:
                // retrying it would only keep another copy of it every 5
                // minutes, and any rewrite moves the stamp anyway. Nor is a
                // healthy "[]" a failure (20 Oct 2026).
                _achievementsLoadFailed = loaded.LoadedUnreadable;
                _achievementsFailedLoads = _achievementsLoadFailed ? _achievementsFailedLoads + 1 : 0;
                _achievementsLoadUtc = DateTime.UtcNow;
            }

            _achievementsReadUtc = DateTime.UtcNow;
        }

        return _achievements;
    }

    /// <summary>
    /// The live race as one JSON document - the same one the results page
    /// and the OBS overlay are served.
    ///
    /// Serialised, because building it MUTATES state: KpiTracker.Observe
    /// records per-driver history as it goes. Requests already arrive on
    /// thread-pool threads, so two phones polling at once have always been
    /// able to interleave inside it; the relay publisher now calls this
    /// from the UI thread as well, which turns a race that was unlikely
    /// into one that happens every second. The lock is uncontended a
    /// handful of times a second and costs nothing measurable.
    ///
    /// It does NOT make reading the race session safe - that belongs to
    /// the UI thread and this has always read it from elsewhere. The fix
    /// for that is to build here once per tick and serve a published
    /// snapshot, the way the roster already works, which is a bigger
    /// change than this one.
    /// </summary>
    /// <param name="abbreviateNames">Shorten driver names to a first name and an initial. For the public relay copy only.</param>
    /// <param name="forRelay">
    /// The public relay copy. No transponder number leaves in it: an unnamed
    /// driver is "Unnamed driver" rather than their id, and the Transponder
    /// column is dropped whatever columns the club picked for the LAN page.
    /// </param>
    /// <summary>
    /// The next race's countdown for the phones (RaceControlControl.CountdownForPhones),
    /// read from whichever thread builds the state. Null leaves it out.
    /// 12 Nov 2026, setup plan step 8.
    /// </summary>
    public Func<PhoneCountdown?>? NextRaceCountdown { get; set; }

    public string BuildStateJson(bool abbreviateNames = false, bool forRelay = false)
    {
        lock (_stateGate)
        {
            return BuildStateJsonCore(abbreviateNames, forRelay);
        }
    }

    private string BuildStateJsonCore(bool abbreviateNames, bool forRelay)
    {
        // WHY (24 Oct 2026, timing layer, P8): threaded this may run off the
        // UI thread (MainForm.LiveState). What only the window may read comes
        // from its last capture (ui - see WebServerService.LiveInputs), and
        // the race is read in one trip to the timing thread, from one moment
        // (view). Inline both are read here and now, on the UI thread, at
        // the same points as always: ui is today's reads, and view is null.
        var ui = CurrentUiSide();
        var view = _race.IsThreaded ? _race.ReadLiveView() : null;

        var ordered = view?.Ordered ?? _race.GetOrderedStandings();

        // Decided here because here is where the whole field is. Two
        // drivers whose names differ only in their last word would
        // otherwise be shortened, separately, into the same name. The
        // relay copy always gets a map, shortened or not, because the map
        // is also what keeps an unnamed driver's id out of the Driver
        // column.
        var shortened = abbreviateNames || forRelay ? ShortNames(ordered, abbreviateNames, forRelay) : null;

        // Session-wide fastest lap, so the page can highlight whoever holds it.
        //
        // Never a ghost's while there is a real car out - the rule the race's
        // own fastest lap follows (RaceControlSession.ProcessLapEvent). A
        // Quick Rival laps faster than its driver by design, and its lap
        // used to be highlighted here as the session's quickest, with every
        // real driver's Best Pace Gap measured from a lap nobody drove,
        // while the PA called a real driver's lap as the fastest. A field of
        // nothing but ghosts still shows its own best.
        var realCarsRacing = ordered.Any(s => !Ghosts.IsGhost(s.TransponderId));
        var bestLapMs = ordered.Where(s => s.FastestLapMs > 0 && !(realCarsRacing && Ghosts.IsGhost(s.TransponderId)))
            .Select(s => s.FastestLapMs)
            .DefaultIfEmpty(0)
            .Min();

        _kpiTracker.Observe(ordered, view?.Generation ?? _race.SessionGeneration);

        var columns = RelayColumns.Resolve(ui.WebKpis, ui.RelayKpis, forRelay);

        var context = new KpiContext
        {
            Ordered = ordered,
            Profiles = Names,
            Tracker = _kpiTracker,
            FastestOverall = bestLapMs,
            Projection = ProjectionNow(),
            StreakThreshold = view?.StreakThreshold ?? _race.StreakThreshold,
            SectorLengthsFeet = view is null ? _race.SectorLengthsFeet : view.SectorLengthsFeet,

            // Re-read per request rather than held: the web server and Race
            // Control are separate objects, and a badge awarded between
            // requests has to show up without restarting the server.
            Achievements = EarnedBadges(),
            DisplayNames = shortened,
            PublicCopy = forRelay,
        };

        // Rows are emitted as parallel arrays of cell values matching the
        // column list, so the page can render whatever selection is active
        // without knowing anything about individual KPIs.
        var standings = ordered.Select((s, i) => new
        {
            cells = columns.Select(k =>
            {
                var value = k.Compute(s, i, context);
                return new { text = value.Text, emphasis = value.Emphasis.ToString().ToLowerInvariant() };
            }).ToList(),

            // The chart pages need the shape of a driver's race, not just
            // the current numbers. Sent alongside the cells rather than from
            // a second endpoint so a phone on club wifi makes one request a
            // second, not two.
            //
            // The start lap is dropped here rather than on the page: it runs
            // from the green to the line and isn't a lap time, and left in
            // it drags the first point of every line off the bottom of the
            // chart and flattens everything after it.
            // The same name the Driver column shows, from the same map.
            name = shortened is not null && shortened.TryGetValue(s.TransponderId, out var shortName)
                ? shortName
                : DisplayNameFor(s.TransponderId, forRelay),
            laps = RaceGaps.FlyingLaps(s).ToList(),
            best = s.FastestLapMs,
        }).ToList();

        var onDeck = ui.OnDeck;

        var document = new
        {
            state = (view?.State ?? _race.State).ToString(),
            flag = (view?.Flag ?? _race.Flag).ToString(),
            countdown = view is null ? _race.GetCountdownText() : view.Countdown,
            onDeck,
            columns = columns.Select(k => k.Label).ToList(),
            standings,
        };

        // The relay's copy keeps the format the relay knows, with two things
        // added to each row (29 Oct 2026, spoken laps on My Night):
        //  - "tag", the car's opaque row tag (RelayRowTag), so a driver's own
        //    night page can find their row without going by name. Never on a
        //    ghost, which is nobody's car;
        //  - "ahead", the gap to the car in front in the board's own words
        //    ("+0.41", "+1L"), so the gap can be read out even when the club
        //    doesn't show an Interval column. Anyone can already work it out
        //    from the board. Not on the leader.
        //  - "lap", how many times the car has crossed the line, the start lap
        //    included - its lap times, not Laps, which a penalty can move
        //    (3 Nov 2026, Asher: "add Lap 1"). "laps" leaves the start lap
        //    out - it runs from the green and isn't a lap time - so without
        //    this a phone can't tell a car that has done its first lap from
        //    one still on the grid, and never says "Lap 1".
        //  - "leader", the gap to P1 in the same words as "ahead" (3 Nov
        //    2026, Asher: "time to P1"), so a phone can say "four seconds
        //    off the lead" whatever columns the club shows. Not on the
        //    leader. The gap to the car behind needs nothing new: it is the
        //    next row's "ahead".
        if (forRelay)
        {
            var relayNode = JsonSerializer.SerializeToNode(document)!.AsObject();

            if (relayNode["standings"] is System.Text.Json.Nodes.JsonArray rows)
            {
                // Each car's own clock zero, for "lapping" - see LeaderBehind.Approach.
                var startType = _race.StartType;
                var staggerClock = _race.StaggerClockMode;

                for (var i = 0; i < ordered.Count && i < rows.Count; i++)
                {
                    if (rows[i] is not System.Text.Json.Nodes.JsonObject row)
                    {
                        continue;
                    }

                    var car = ordered[i];

                    if (!Ghosts.IsGhost(car.TransponderId) && RelayRowTag(car.TransponderId) is { } tag)
                    {
                        row["tag"] = tag;
                    }

                    row["lap"] = car.LapTimesMs.Count;

                    if (i > 0 && RaceGaps.Format(RaceGaps.Between(car, ordered[i - 1])) is var ahead && ahead != "-")
                    {
                        row["ahead"] = ahead;
                    }

                    if (i > 0 && RaceGaps.Format(RaceGaps.Between(car, ordered[0])) is var leader && leader != "-")
                    {
                        row["leader"] = leader;
                    }

                    // "lapping" (11 Nov 2026, build plan 7.3): the leader is
                    // about to lap this car - which approach it is, one more
                    // than the laps already down - so the driver's lap voice
                    // can say "Leader behind" once. See LeaderBehind. Only
                    // when it is so; never on the leader. Against the first
                    // real car, never a ghost - see LeaderBehind.Approach.
                    //
                    // WHY (23 Nov 2026, bug hunt 24, F153): the race's flag
                    // state is passed in. Without it a leader who had taken
                    // the checkered flag still counted as closing in, so a
                    // backmarker's phone said "Leader behind" for a car that
                    // had stopped racing.
                    if (i > 0 && LeaderBehind.Approach(car, ordered, startType, staggerClock, _race.HasTakenFlag) is { } lapping)
                    {
                        row["lapping"] = lapping;
                    }
                }
            }

            // WHAT THE * MEANS (7 Nov 2026, known issues): the Laps column
            // reads "12*" for a count with laps race control counted by hand,
            // and the relay draws its own pages, so it is told there is a
            // mark to explain and writes the legend itself. Only when the
            // column is on the board and somebody's count carries the mark.
            if (columns.Any(k => k.Key == "laps") && ordered.Any(s => HandCountedLaps.During(s) > 0))
            {
                relayNode["handCounted"] = true;
            }

            // A timed race's length in seconds (5 Nov 2026, Asher: "on flag
            // card on relay make a progress bar for a timed race as well as
            // the lap number race"). The countdown says only the time left
            // ("07:30 REMAINING"); with the length too the flag card can fill
            // a bar from it, as it does from "5 LAPS TO GO". Not for a lap
            // race, whose countdown is laps and wins (GetCountdownText).
            if (_race.LapLimit is null && _race.TimeLimit is { } timeLimit && timeLimit > TimeSpan.Zero)
            {
                relayNode["raceSecs"] = (int)Math.Round(timeLimit.TotalSeconds);
            }

            // The next race's countdown between races (12 Nov 2026, setup
            // plan step 8): the Big Screen band's "NEXT RACE IN 1:42", for
            // the relay's Live and Schedule pages to count down themselves -
            // the start time, never the time left, so a phone keeps counting
            // between publishes. Only while nothing is on track.
            if ((view?.State ?? _race.State) is RaceState.Idle or RaceState.Finished
                && NextRaceCountdown?.Invoke() is { } next)
            {
                relayNode["nextStart"] = new System.Text.Json.Nodes.JsonObject
                {
                    ["state"] = next.State,
                    ["at"] = next.AtUtc?.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
                };
            }

            // The live track map on the relay's Live tab (4 Nov 2026, Asher:
            // "the live track map should be on the live tab"). Guarded: the
            // live state must not go stale for the sake of a picture.
            try
            {
                AddRelayTrackMap(relayNode);
            }
            catch
            {
                relayNode["map"] = null;
            }

            return relayNode.ToJsonString();
        }

        // The LAN copy also says which race Race Control has in hand, for
        // the phone remote. Guarded: the live state must not go stale for
        // the sake of a heading.
        string race;

        try
        {
            race = RaceInHand?.Invoke() ?? string.Empty;
        }
        catch
        {
            race = string.Empty;
        }

        var node = JsonSerializer.SerializeToNode(document)!.AsObject();
        node["race"] = race;

        // WHY (23 Nov 2026, bug hunt 24): the state and flag in words for
        // the overlay's and the remote's heading, which printed the enum
        // names ("Idle - None flag", "Idle - WarmUp flag"). LAN copy only.
        node["stateWords"] = StateWords(view?.State ?? _race.State, view?.Flag ?? _race.Flag);

        // 22 Oct 2026 (driver experience, item 9): the last few lines the
        // announcer said, for the captions strip (?captions=1). Left out
        // when nothing has been said. Guarded: the board must not go stale
        // for the sake of a caption.
        IReadOnlyList<CaptionLine> captionLines = Array.Empty<CaptionLine>();

        try
        {
            var said = Captions?.Invoke() ?? Array.Empty<CaptionLine>();
            var last = said.Skip(Math.Max(0, said.Count - CaptionsInState)).ToList();

            if (last.Count > 0)
            {
                captionLines = last;
                node["captions"] = new System.Text.Json.Nodes.JsonArray(last
                    .Select(l => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
                    {
                        ["n"] = l.N,
                        ["t"] = l.Text,
                    })
                    .ToArray());
            }
        }
        catch
        {
            // The board without the captions, rather than no board.
        }

        // 22 Oct 2026: the key to the * a lap count carries when race
        // control counted some of it by hand (HandCountedLaps). LAN copy
        // only - the relay's document keeps the format the relay knows.
        if (ordered.Any(s => HandCountedLaps.During(s) > 0))
        {
            node["byHand"] = HandCountedLaps.Legend;
        }

        // The key the ids below are made with, read once for the whole
        // document. The board, the pylon and the grid all have to call one
        // driver by one id or the page cannot match them up, and a Start
        // between two reads of the key would key them differently.
        var rosterKey = _rosterKey;

        // Each row's opaque id, laps and gap ahead, the grid of the race on
        // track and the names - what the broadcast graphics match cars by
        // (AddIdsAndGrid). Guarded like the heading above: the board must
        // not go stale for the sake of the extras.
        try
        {
            AddIdsAndGrid(node, ordered, rosterKey);
        }
        catch
        {
            // The board without the extras, rather than no board.
        }

        try
        {
            AddIfItEndedNow(node);
        }
        catch
        {
            // The board without the championship, rather than no board.
        }

        try
        {
            AddBroadcast(node, ordered, rosterKey, ui, view);
        }
        catch
        {
            // The board without the broadcast extras, rather than no board.
        }

        // WHY (23 Nov 2026, bug hunt 24): the junior rule needs the name map
        // to work from, and when the extras above could not be built there
        // was none - so the captions went out as heard. An empty one lets the
        // juniors named in them be found and swapped all the same.
        if (captionLines.Count > 0 && node["streamNames"] is not System.Text.Json.Nodes.JsonObject)
        {
            node["streamNames"] = new System.Text.Json.Nodes.JsonObject();
        }

        AddJuniorsNamedInText(node, captionLines);
        ShortenJuniorsInCaptions(node, captionLines);

        return node.ToJsonString();
    }

    /// <summary>
    /// The most points of the track's line the relay copy carries. The
    /// frame goes up once a second while a race is on, so a plan drawn with
    /// thousands of points is thinned to this many, evenly along the line,
    /// keeping its first and last (the finish line, start and end).
    /// </summary>
    internal const int RelayMapPoints = 240;

    /// <summary>
    /// The live track map for the relay copy of the state (4 Nov 2026): the
    /// racing line, the split loops and each car's place on it, with three
    /// rules the public internet asks for. (The Wi-Fi copy had its own map
    /// for the Live Results page, until that page went on 13 Nov 2026.)
    ///
    /// EACH CAR BY ITS ROW'S TAG, never its transponder or the roster's id -
    /// the same opaque <see cref="RelayRowTag"/> the board row carries, so the
    /// page names a dot from its row and nothing new about a car goes out.
    /// A car with no tag is left off the map, as it has none on its row.
    ///
    /// NO GHOSTS: a ghost has no row on the relay's board either.
    ///
    /// A THINNER LINE: see <see cref="RelayMapPoints"/>.
    /// </summary>
    private void AddRelayTrackMap(System.Text.Json.Nodes.JsonObject node)
    {
        var (line, cars) = TrackMap?.Invoke() ?? (null, Array.Empty<TrackPositions.Car>());

        if (line is null)
        {
            node["map"] = null;
            return;
        }

        static double Round(float value) => Math.Round(value, 3);

        var source = line.Points;
        var points = new System.Text.Json.Nodes.JsonArray();

        foreach (var p in ThinnedLine(source.Count, RelayMapPoints).Select(i => source[i]))
        {
            points.Add(new System.Text.Json.Nodes.JsonArray(Round(p.X), Round(p.Y)));
        }

        var splits = new System.Text.Json.Nodes.JsonArray(line.SplitAt
            .Select(f => (System.Text.Json.Nodes.JsonNode?)Round(f))
            .ToArray());

        var placed = new System.Text.Json.Nodes.JsonArray();

        foreach (var c in cars)
        {
            if (Ghosts.IsGhost(c.Transponder) || RelayRowTag(c.Transponder) is not { } tag)
            {
                continue;
            }

            placed.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["tag"] = tag,
                ["pos"] = c.Position,
                ["f"] = Round(c.Fraction),
                ["rate"] = Math.Round(c.Rate, 5),
                ["cap"] = Round(c.Cap),
                ["stop"] = c.Stopped,
            });
        }

        node["map"] = new System.Text.Json.Nodes.JsonObject
        {
            ["pts"] = points,
            ["splits"] = splits,
            ["cars"] = placed,
        };
    }

    /// <summary>
    /// Which of <paramref name="count"/> points to keep so no more than
    /// <paramref name="most"/> remain: evenly spaced indexes, the first and
    /// the last always among them. Every index when there are few enough.
    /// </summary>
    internal static IReadOnlyList<int> ThinnedLine(int count, int most)
    {
        if (count <= 0)
        {
            return Array.Empty<int>();
        }

        if (count <= most || most < 2)
        {
            return Enumerable.Range(0, count).ToList();
        }

        var kept = new List<int>(most);

        for (var k = 0; k < most; k++)
        {
            var index = (int)Math.Round(k * (count - 1) / (double)(most - 1));

            if (kept.Count == 0 || kept[^1] != index)
            {
                kept.Add(index);
            }
        }

        return kept;
    }

    /// <summary>
    /// Adds the championship as it would stand if the race ended now: its
    /// name, the headline, and the top of the table with each move. Null
    /// when no race that counts towards one is on.
    /// </summary>
    private void AddIfItEndedNow(System.Text.Json.Nodes.JsonObject node)
    {
        if (IfItEndedNow?.Invoke() is not { } table)
        {
            node["champ"] = null;
            return;
        }

        node["champ"] = new System.Text.Json.Nodes.JsonObject
        {
            ["season"] = table.SeasonName,
            ["headline"] = table.Headline,
            ["rows"] = new System.Text.Json.Nodes.JsonArray(table.Rows
                .Select(r => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
                {
                    ["pos"] = r.Position,
                    ["name"] = r.DriverName,
                    ["pts"] = r.Points,
                    ["move"] = ChampionshipLive.Arrow(r).Trim(),
                    ["racing"] = r.InThisRace,
                })
                .ToArray()),
        };
    }

    /// <summary>
    /// Adds what the broadcast graphics match cars by to the LAN copy of the
    /// live state: an id on each row, each car's laps and gap ahead ("cards"),
    /// who is gridded in the race on track and where ("callups"), and the
    /// names to go with the ids ("people").
    ///
    /// This was the follow-a-driver data for the Live Results page, and the
    /// broadcast graphics read the same fields. When that page went (13 Nov
    /// 2026), what only the follow card read went with it: the position,
    /// last and best lap and gap behind on each card, this race's warnings
    /// and penalty time, tonight's penalty lines, the call-up's words, its
    /// "staged" and its expected start, and when each transponder was last
    /// heard ("Check my transponder"). The driver's own night page on the
    /// relay still has all of it - see DriverLive.
    ///
    /// Every id here is the roster's own opaque id (RosterId), not the
    /// driver's transponder. It was the transponder until 9 Oct 2026, and
    /// because /api/state is served to any phone on the club Wi-Fi with no
    /// PIN and no gate, the people list below handed out a transponder next
    /// to a full name, for everyone on the board and everyone gridded in
    /// every race still to come - the exact mapping /api/roster spends the
    /// check-in PIN and these same ids to keep off the wire (see RosterView
    /// for why that mapping matters). The pages only ever match one id in a
    /// document against another in the same document, so which id it is
    /// makes no difference to them.
    /// </summary>
    private void AddIdsAndGrid(System.Text.Json.Nodes.JsonObject node, IReadOnlyList<RacerStanding> ordered, byte[] rosterKey)
    {
        if (node["standings"] is System.Text.Json.Nodes.JsonArray rows)
        {
            for (var i = 0; i < rows.Count && i < ordered.Count; i++)
            {
                if (rows[i] is System.Text.Json.Nodes.JsonObject row)
                {
                    row["id"] = RosterId(rosterKey, ordered[i].TransponderId);

                    // Said outright, because the broadcast page used to tell
                    // a ghost from a real car by the GHOST- on its id and an
                    // opaque id has no prefix to read. Without it a Quick
                    // Rival's lap takes the fastest-lap graphic on the
                    // stream, which is the one thing a ghost's lap must
                    // never do. Only on a ghost's row: nearly every row is
                    // a real car.
                    if (Ghosts.IsGhost(ordered[i].TransponderId))
                    {
                        row["ghost"] = true;
                    }
                }
            }
        }

        // Laps for the tower and the results, the gap ahead for the battle bar.
        var cards = new System.Text.Json.Nodes.JsonObject();

        // With the checkered out (stream overlay plan 6.3), each car finishes
        // on its own next crossing: "done" once it has, and its result the
        // RC way (6.2), "23/5:02.341", for the tower to freeze on.
        var finishing = _race.IsFinishing;
        var byId = new Dictionary<string, RacerStanding>(StringComparer.OrdinalIgnoreCase);

        foreach (var car in ordered)
        {
            byId.TryAdd(car.TransponderId, car);
        }

        foreach (var (id, card) in PhoneFollow.Cards(ordered))
        {
            var entry = new System.Text.Json.Nodes.JsonObject
            {
                ["laps"] = card.Laps,
                ["ahead"] = card.Ahead,
            };

            if (byId.TryGetValue(id, out var car) && KpiCatalog.ResultText(car) is var result && result != "-")
            {
                entry["result"] = result;
            }

            if (finishing && _race.HasTakenFlag(id))
            {
                entry["done"] = true;
            }

            cards[RosterId(rosterKey, id)] = entry;
        }

        node["cards"] = cards;
        node["finishing"] = finishing;

        IReadOnlyList<UpcomingRace> upcoming;

        try
        {
            upcoming = UpcomingRaces?.Invoke() ?? Array.Empty<UpcomingRace>();
        }
        catch
        {
            upcoming = Array.Empty<UpcomingRace>();
        }

        // The grid: who is in the race on track ("now") and their slot.
        var callUps = new System.Text.Json.Nodes.JsonObject();

        foreach (var (id, callUp) in PhoneFollow.CallUps(upcoming))
        {
            callUps[RosterId(rosterKey, id)] = new System.Text.Json.Nodes.JsonObject
            {
                ["slot"] = callUp.Slot,
                ["now"] = callUp.OnTrack,
            };
        }

        node["callups"] = callUps;

        // Everyone on the board or due in a race to come, by name, for the
        // ids above.
        var people = ordered.Select(s => s.TransponderId)
            .Concat(upcoming.SelectMany(r => r.Grid))
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(id => (Id: RosterId(rosterKey, id), Name: DisplayNameFor(id, false)))
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(p => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject { ["id"] = p.Id, ["name"] = p.Name })
            .ToArray();

        node["people"] = new System.Text.Json.Nodes.JsonArray(people);

        node["upNext"] = UpNext(upcoming);

        // JUNIORS ON THE STREAM (overlay plan 7.5): every junior on the
        // board, in the races to come or marshalling them, by full name and
        // what the stream calls them instead ("Mia K"). The stream's page
        // uses it for every name it draws and inside the lines it shows -
        // a moment's banner, the captions - which say names in full.
        node["streamNames"] = StreamNames(ordered, upcoming);
    }

    private System.Text.Json.Nodes.JsonObject StreamNames(IReadOnlyList<RacerStanding> ordered, IReadOnlyList<UpcomingRace> upcoming)
    {
        var map = new System.Text.Json.Nodes.JsonObject();

        try
        {
            IReadOnlyList<MarshalAssigner.MarshalDuty> duties;

            try
            {
                duties = MarshalDuties?.Invoke() ?? Array.Empty<MarshalAssigner.MarshalDuty>();
            }
            catch
            {
                duties = Array.Empty<MarshalAssigner.MarshalDuty>();
            }

            var juniorIds = ordered.Select(s => s.TransponderId)
                .Concat(upcoming.SelectMany(r => r.Grid))
                .Concat(duties.Select(d => d.Transponder))
                .Where(id => !string.IsNullOrWhiteSpace(id) && Names.Get(id) is { IsJunior: true })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var juniors = juniorIds.Select(id => DisplayNameFor(id, false)).ToList();

            // "On stream: Not at all" (15 Nov 2026, children's privacy plan
            // 4.2): no name at all for them - "Car 4" - on every name the
            // page draws and inside its lines.
            var offStream = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var id in juniorIds)
            {
                if (Names.Get(id) is { JuniorOffStream: true } hidden)
                {
                    offStream.TryAdd(DisplayNameFor(id, false).Trim(), JuniorNames.OffStreamName(hidden.RaceNumber));
                }
            }

            foreach (var (full, shown) in JuniorNames.ForStream(juniors, _settings?.JuniorNamesOnStream, offStream))
            {
                map[full] = shown;
            }
        }
        catch
        {
            // Names are worth a board; the board is not worth losing for them.
        }

        return map;
    }

    /// <summary>
    /// Adds to node["streamNames"] every junior named in a line of words the
    /// stream shows - the "if it ended now" headline, tonight's bests, the
    /// moment banners, the captions - who is not on it already.
    /// </summary>
    /// <remarks>
    /// WHY (15 Nov 2026, bug hunt 21): StreamNames only knows the juniors on
    /// the board, in the next races or marshalling them. A junior who had
    /// finished for the night still had their "First podium" in Tonight's
    /// bests, and the championship headline names the driver the lead is
    /// taken from, who need not be racing at all - and both went out on the
    /// stream in full. Only juniors whose name is in the text are added, so
    /// the club's whole junior list never goes out in the document.
    /// </remarks>
    /// <param name="captions">The caption pieces node["captions"] was made from; each is judged by the whole line it came from (WHY, 23 Nov 2026, bug hunt 24: a piece cut inside a name held neither half as the name, so the junior was never added).</param>
    private void AddJuniorsNamedInText(System.Text.Json.Nodes.JsonObject node, IReadOnlyList<CaptionLine> captions)
    {
        try
        {
            if (node["streamNames"] is not System.Text.Json.Nodes.JsonObject map)
            {
                return;
            }

            var texts = new List<string>();

            void Take(System.Text.Json.Nodes.JsonNode? value)
            {
                if (value is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<string>(out var t) && !string.IsNullOrWhiteSpace(t))
                {
                    texts.Add(t);
                }
            }

            void TakeEach(System.Text.Json.Nodes.JsonNode? list, string field)
            {
                if (list is System.Text.Json.Nodes.JsonArray items)
                {
                    foreach (var item in items)
                    {
                        Take(item?[field]);
                    }
                }
            }

            Take(node["champ"]?["headline"]);
            TakeEach(node["bests"], "line");
            TakeEach(node["moments"], "line");
            Take(node["moment"]?["line"]);
            TakeEach(node["captions"], "t");

            foreach (var line in captions)
            {
                if (!string.IsNullOrWhiteSpace(line.Said))
                {
                    texts.Add(line.Said);
                }
            }

            if (texts.Count == 0)
            {
                return;
            }

            // WHY (23 Nov 2026, bug hunt 24): a caption says the name the
            // voice was given - a junior's Announcer name ("Meeya Kent") -
            // and only the real name was looked for, so that junior never
            // made the map and went out on the stream as said. Whole words
            // for the Announcer name, so a short nickname inside another
            // word does not put a junior's name in the document.
            var namedJuniors = _profiles.AllIncludingGhostsForAnyThread
                .Where(p => p.IsJunior && !string.IsNullOrWhiteSpace(p.DriverName))
                .Where(p => !map.ContainsKey(p.DriverName.Trim()) && texts.Any(t =>
                    t.Contains(p.DriverName.Trim(), StringComparison.Ordinal)
                    || (!string.IsNullOrWhiteSpace(p.AnnouncerName) && NamedAsAWord(t, p.AnnouncerName.Trim()))))
                .ToList();
            var named = namedJuniors.Select(p => p.DriverName.Trim()).ToList();

            if (named.Count == 0)
            {
                return;
            }

            // Those off the stream keep "Car 4" (15 Nov 2026, children's
            // privacy plan 4.2) - the ones already in the map as they were.
            var offStream = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var hidden in namedJuniors.Where(p => p.JuniorOffStream))
            {
                offStream.TryAdd(hidden.DriverName.Trim(), JuniorNames.OffStreamName(hidden.RaceNumber));
            }

            foreach (var kv in map)
            {
                if (kv.Value is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<string>(out var was)
                    && _profiles.AllIncludingGhostsForAnyThread.Any(p => p.JuniorOffStream && string.Equals(p.DriverName?.Trim(), kv.Key, StringComparison.Ordinal)))
                {
                    offStream.TryAdd(kv.Key, was);
                }
            }

            // The whole map again, with them in: "Mia K" beside "Mia Ke" is
            // worked out across every junior the stream names.
            var all = map.Select(kv => kv.Key).Concat(named).ToList();
            map.Clear();

            foreach (var (full, shown) in JuniorNames.ForStream(all, _settings?.JuniorNamesOnStream, offStream))
            {
                map[full] = shown;
            }
        }
        catch
        {
            // Names are worth a board; the board is not worth losing for them.
        }
    }

    /// <summary>
    /// Puts the junior rule into the caption pieces on the laptop, before
    /// they go out: each piece of node["captions"] becomes the same piece of
    /// its WHOLE line with the juniors' stream names in it.
    /// </summary>
    /// <remarks>
    /// WHY (23 Nov 2026, bug hunt 24): the captions went out as heard and
    /// only the stream's page swapped names, one piece at a time and real
    /// names only. A line over 140 characters (a running order, the driver
    /// introductions) is captioned in pieces cut at its words, and a cut
    /// between "...Mia" and "Kent..." held the name in neither piece, so
    /// nothing was swapped; and a junior with an Announcer name was
    /// captioned by it, which no swap knew. Either way a child's surname -
    /// or the name of a child kept off the stream altogether - went out on
    /// the club's stream. The public captions had the cut fixed on 6 Nov
    /// (MainForm.PublicPiece); this does the same for the stream. Only the
    /// stream's pages read these captions; the room's Big Screen reads its
    /// own.
    /// </remarks>
    private void ShortenJuniorsInCaptions(System.Text.Json.Nodes.JsonObject node, IReadOnlyList<CaptionLine> captions)
    {
        try
        {
            if (captions.Count == 0
                || node["captions"] is not System.Text.Json.Nodes.JsonArray
                || node["streamNames"] is not System.Text.Json.Nodes.JsonObject map
                || map.Count == 0)
            {
                return;
            }

            var streamNames = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var kv in map)
            {
                if (kv.Value is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<string>(out var shown))
                {
                    streamNames[kv.Key] = shown;
                }
            }

            var swaps = StreamCaptionSwaps(streamNames, _profiles.AllIncludingGhostsForAnyThread);

            // A piece the shortened line no longer reaches is left out, as
            // the public captions do, rather than shown as an empty strip.
            node["captions"] = new System.Text.Json.Nodes.JsonArray(captions
                .Select(l => (N: l.N, T: StreamCaptionPiece(l, swaps)))
                .Where(p => p.T.Length > 0)
                .Select(p => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
                {
                    ["n"] = p.N,
                    ["t"] = p.T,
                })
                .ToArray());
        }
        catch
        {
            // Never the captions as heard when the swap could not be made:
            // a child's name is not worth a caption.
            node.Remove("captions");
        }
    }

    /// <summary>
    /// What each name in a caption becomes on the stream: every junior in
    /// <paramref name="streamNames"/> by their real name AND their Announcer
    /// name, and everyone else's names as themselves - so a junior's
    /// nickname that is a word of someone else's name ("Sam" in "Sam
    /// Jones") is not swapped inside it.
    /// </summary>
    /// <param name="streamNames">Each junior's full name and what the stream calls them (node["streamNames"]).</param>
    internal static IReadOnlyDictionary<string, string> StreamCaptionSwaps(
        IReadOnlyDictionary<string, string> streamNames,
        IEnumerable<DriverProfile> profiles)
    {
        var swaps = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (full, shown) in streamNames)
        {
            if (!string.IsNullOrWhiteSpace(full))
            {
                swaps.TryAdd(full.Trim(), shown);
            }
        }

        var all = profiles.ToList();

        foreach (var p in all)
        {
            if (p.IsJunior
                && !string.IsNullOrWhiteSpace(p.DriverName)
                && !string.IsNullOrWhiteSpace(p.AnnouncerName)
                && streamNames.TryGetValue(p.DriverName.Trim(), out var shown))
            {
                swaps.TryAdd(p.AnnouncerName.Trim(), shown);
            }
        }

        foreach (var p in all)
        {
            foreach (var name in new[] { p.DriverName, p.AnnouncerName })
            {
                if (!string.IsNullOrWhiteSpace(name))
                {
                    swaps.TryAdd(name.Trim(), name.Trim());
                }
            }
        }

        return swaps;
    }

    /// <summary>
    /// A line with each name in <paramref name="swaps"/> swapped, in one
    /// pass, whole words only and longest first - the boundary rule
    /// AnnouncementService.WithScreenNames uses, so "Mia Kent's" is a name
    /// and the O of O'Brien is not.
    /// </summary>
    internal static string ForStreamCaption(string text, IReadOnlyDictionary<string, string> swaps)
    {
        if (string.IsNullOrEmpty(text) || swaps.Count == 0)
        {
            return text;
        }

        var present = swaps
            .Where(kv => text.Contains(kv.Key, StringComparison.Ordinal))
            .ToList();

        if (present.All(kv => string.Equals(kv.Key, kv.Value, StringComparison.Ordinal)))
        {
            return text;
        }

        var choices = string.Join("|", present
            .Select(kv => kv.Key)
            .OrderByDescending(k => k.Length)
            .ThenBy(k => k, StringComparer.Ordinal)
            .Select(System.Text.RegularExpressions.Regex.Escape));

        return System.Text.RegularExpressions.Regex.Replace(
            text,
            $@"(?<![\w'])(?:{choices})(?!\w|'(?![sS]\b))",
            m => swaps[m.Value]);
    }

    /// <summary>
    /// One caption piece as the stream shows it: the piece at the same place
    /// in its whole line with the names swapped (<see cref="ForStreamCaption"/>)
    /// and cut again by CaptionLog's own rule - as MainForm.PublicPiece does
    /// for the public captions. Empty when the shortened line no longer
    /// reaches this piece; the line's last piece carries whatever is left.
    /// </summary>
    internal static string StreamCaptionPiece(CaptionLine line, IReadOnlyDictionary<string, string> swaps)
    {
        var whole = line.WholeText is null ? null : CaptionLog.Pieces(line.WholeText);

        if (whole is null || whole.Count <= 1)
        {
            return ForStreamCaption(line.Text, swaps);
        }

        var cut = CaptionLog.Pieces(ForStreamCaption(line.WholeText!, swaps));
        var i = line.PieceIndex;

        return i >= cut.Count || i >= whole.Count
            ? string.Empty
            : i == whole.Count - 1 ? string.Join(" ", cut.Skip(i)) : cut[i];
    }

    /// <summary>Whether <paramref name="name"/> is in <paramref name="text"/> as whole words (a possessive counts).</summary>
    private static bool NamedAsAWord(string text, string name) =>
        name.Length > 0
        && text.Contains(name, StringComparison.Ordinal)
        && System.Text.RegularExpressions.Regex.IsMatch(
            text,
            $@"(?<![\w']){System.Text.RegularExpressions.Regex.Escape(name)}(?!\w|'(?![sS]\b))");

    /// <summary>
    /// THE NEXT THREE RACES (14 Nov 2026, stream overlay plan 6.7), for the
    /// Between races screen: each race's title, its rough start ("about
    /// 7:40 PM", this laptop's clock - see UpNextWhen), who drives it, and who marshals it -
    /// what the pits and the people at home both look for between races.
    /// The race on track is left out: it is not one to wait for.
    /// </summary>
    private System.Text.Json.Nodes.JsonArray UpNext(IReadOnlyList<UpcomingRace> upcoming)
    {
        IReadOnlyList<MarshalAssigner.MarshalDuty> duties;

        try
        {
            duties = MarshalDuties?.Invoke() ?? Array.Empty<MarshalAssigner.MarshalDuty>();
        }
        catch
        {
            duties = Array.Empty<MarshalAssigner.MarshalDuty>();
        }

        var list = new System.Text.Json.Nodes.JsonArray();

        foreach (var race in upcoming.Where(r => !r.OnTrack).Take(3))
        {
            var drivers = new System.Text.Json.Nodes.JsonArray(race.Grid
                .Where(id => !string.IsNullOrWhiteSpace(id) && !Ghosts.IsGhost(id))
                .Select(id => (System.Text.Json.Nodes.JsonNode)DisplayNameFor(id, false))
                .ToArray());

            var marshals = new System.Text.Json.Nodes.JsonArray(duties
                .Where(d => race.RoundId is not null && string.Equals(d.RoundId, race.RoundId, StringComparison.Ordinal))
                .Select(d => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject
                {
                    ["name"] = DisplayNameFor(d.Transponder, false),
                    ["post"] = d.PostName,
                })
                .ToArray());

            var (etaWords, etaInstant) = UpNextWhen(race.EtaUtc);

            list.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["title"] = race.Title,
                ["eta"] = etaWords,
                ["etaUtc"] = etaInstant,
                ["drivers"] = drivers,
                ["marshals"] = marshals,
            });
        }

        return list;
    }

    /// <summary>
    /// A race's rough start for the Between races screen, two ways: the
    /// words a viewer reads ("about 7:40 PM", or "about 19:40" with the
    /// 24-hour box on Themes ticked) and the moment itself, for the page to
    /// count the minutes to. Both empty when nobody can say.
    /// </summary>
    /// <remarks>
    /// WHY (23 Nov 2026, bug hunt 24): the words were always 24-hour
    /// ("about 19:40") whatever the club chose on Themes, while the heat
    /// sheet and the phones said "about 7:40 PM" for the same race. And the
    /// words were all the page had: it read the hour and minute back out of
    /// them onto today's date, so at 23:50 a race due at 00:05 looked like
    /// one from 23 hours ago and the "New to RC racing?" cards were held
    /// back for the whole break. The page now counts from the moment.
    /// </remarks>
    internal static (string Eta, string EtaUtc) UpNextWhen(DateTime? etaUtc)
    {
        if (etaUtc is not { } eta)
        {
            return (string.Empty, string.Empty);
        }

        // A time of no stated kind is UTC here, as it always was (the old
        // ToLocalTime read it so): said once, so the words and the moment agree.
        var utc = eta.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(eta, DateTimeKind.Utc) : eta.ToUniversalTime();

        return ("about " + AppTime.TimeOfDay(utc.ToLocalTime()),
            utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Shortened names for everyone on track, keyed by transponder.
    ///
    /// Keyed by transponder rather than by name because two drivers can
    /// share a name; a transponder is the one thing that cannot collide.
    /// </summary>
    private IReadOnlyDictionary<string, string> ShortNames(IReadOnlyList<RacerStanding> ordered, bool abbreviate, bool publicCopy)
    {
        var full = ordered.Select(s => DisplayNameFor(s.TransponderId, publicCopy)).ToList();

        // Initials-only is for the copy bound for the relay, matched by
        // transponder too; the Wi-Fi pages are in the room and keep the
        // names everyone there hears on the PA (design 1.4.7; 22 Oct 2026,
        // driver experience).
        var chosen = publicCopy
            ? RelayPublisher.DisplayNames(full, abbreviate, ordered.Select(s => (string?)s.TransponderId).ToList())
            : RelayPublisher.DisplayNamesForTheRoom(full, abbreviate);

        var map = new Dictionary<string, string>(StringComparer.Ordinal);

        for (var i = 0; i < ordered.Count; i++)
        {
            // The placeholder for a car with no name is not a name, and
            // shortened to "Unnamed d" it reads like one.
            map[ordered[i].TransponderId] = full[i] == RelayDocuments.UnnamedDriver ? full[i] : chosen[i];
        }

        return map;
    }

    private static void WriteHtml(HttpListenerContext context, string html)
    {
        context.Response.ContentType = "text/html; charset=utf-8";
        WriteBody(context, WithClock(html));
    }

    /// <summary>
    /// The page with the club's 12/24-hour choice handed to its scripts as
    /// window.HC24 (12 Nov 2026: every time a person reads follows the
    /// 24-hour tick on Themes - AppTime.Use24Hour - phones included), just
    /// inside the head. A page with no head is sent as it is.
    /// </summary>
    internal static string WithClock(string html)
    {
        var at = html.IndexOf("<head>", StringComparison.OrdinalIgnoreCase);

        return at < 0
            ? html
            : html.Insert(at + "<head>".Length, $"<script>window.HC24={(AppTime.Use24Hour ? "true" : "false")};</script>");
    }

    private static void WriteJson(HttpListenerContext context, string json)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        WriteBody(context, json);
    }

    private static void WriteText(HttpListenerContext context, string text)
    {
        context.Response.ContentType = "text/plain; charset=utf-8";
        WriteBody(context, text);
    }

    private static void WriteBody(HttpListenerContext context, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        context.Response.ContentLength64 = bytes.Length;
        context.Response.OutputStream.Write(bytes, 0, bytes.Length);
        context.Response.OutputStream.Close();
    }

    // --- Pages -------------------------------------------------------------
    // Kept as self-contained strings with inline CSS/JS rather than separate
    // asset files, so there's nothing extra to copy alongside the .exe and
    // no chance of the app running without its own web assets present.

    /// <summary>
    /// What a page takes from the crowd-screen look (Themes → Looks), worked
    /// out once per request so a change shows on the next page load:
    /// Scheme is "light" or "dark" (the html class and color-scheme), Root
    /// the :root block of colour variables every page's CSS is written
    /// against, ThemeColor the phone's address-bar colour, and Logo the
    /// header's logo image, or empty. Fingerprint is twelve hex digits
    /// standing for all of that together: a page carries the one it was
    /// built with, and /api/look answers with the current one, so a page
    /// nobody reloads (an OBS source, a TV) can tell it is out of date.
    /// </summary>
    private sealed record PageLook(string Scheme, string Root, string ThemeColor, string Logo)
    {
        public string Fingerprint { get; } = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(Scheme + "|" + Root + "|" + ThemeColor + "|" + Logo)))
            [..12].ToLowerInvariant();
    }

    /// <summary>
    /// Keeps a page on the current crowd-screen look without anyone touching
    /// it. The pages are built with the look baked in, which is right for a
    /// phone that reloads all the time and wrong for an OBS browser source or
    /// a TV left on Live Results all day: a new look or logo never reached
    /// them. Every five seconds this asks /api/look for the fingerprint the
    /// page would be built with now, and reloads when it differs from the one
    /// on the body tag (the address, ?overlay=1 included, is kept).
    ///
    /// Not while somebody is using the page: a focused box, or whatever the
    /// page's own lookBusy() says (the check-in page: a name half-searched,
    /// the camera open) holds the reload until it is idle again. A failed or
    /// odd answer is ignored rather than acted on, so the laptop being away
    /// can never set a page reloading over and over.
    /// </summary>
    private const string LookWatchScript = """
        (function(){
          var built = document.body.getAttribute('data-look') || '';
          var stale = false;
          function busy(){
            var a = document.activeElement;
            if (a && /^(INPUT|TEXTAREA|SELECT)$/.test(a.tagName)) { return true; }
            try { if (typeof lookBusy === 'function' && lookBusy()) { return true; } } catch(e) {}
            return false;
          }
          async function check(){
            if (!stale) {
              try {
                var r = await fetch('/api/look', { cache: 'no-store' });
                if (!r.ok) { return; }
                var d = await r.json();
                if (!d || typeof d.v !== 'string' || !/^[0-9a-f]{12}$/.test(d.v) || d.v === built) { return; }
                stale = true;
              } catch(e) { return; }
            }
            if (!busy()) { location.reload(); }
          }
          if (/^[0-9a-f]{12}$/.test(built)) { setInterval(check, 5000); }
        })();
        """;

    /// <summary>
    /// Builds the PageLook for this request. Runs on a request thread:
    /// Looks.ForDisplays only reads (the custom-look list is swapped whole,
    /// never changed in place) and ClubLogo's answers are cached under a
    /// lock. Every value that goes into the page is either one of the look's
    /// colours - always #RRGGBB, see ResolvedLook.Hex - an rgba() made here
    /// from numbers, or a logo name that passed ClubLogo.IsLogoName, so
    /// nothing a settings file says can break out of the CSS or the markup.
    /// </summary>
    private PageLook CurrentPageLook() => PageLookFor(_settings is null ? AppTheme.Active : Looks.ForDisplays(_settings));

    /// <summary>
    /// The PageLook for one look: the crowd screens' for every page, or a
    /// built-in one the iPad Announcer picked for itself (6 Dec 2026, Asher,
    /// iPad Announcer plan section 6a). The logo is the club's either way.
    /// </summary>
    private PageLook PageLookFor(ResolvedLook look)
    {
        var hex = look.Hex;
        var light = look.Light;

        var vars = new StringBuilder(":root{");

        void Var(string name, string value) =>
            vars.Append("--").Append(name).Append(':').Append(value).Append(';');

        // The same eleven, under the same names, as the online pages - so a
        // stylesheet rule reads the same in either place.
        Var("bg", hex.Bg);
        Var("surface", hex.Surface);
        Var("row-alt", hex.RowAlt);
        Var("primary", hex.Primary);
        Var("on-primary", hex.OnPrimary);
        Var("accent", hex.Accent);
        Var("text", hex.Text);
        Var("muted", hex.Muted);
        Var("border", hex.Border);
        Var("good", hex.Good);
        Var("bad", hex.Bad);

        // Worked out here rather than with color-mix() in the page: an
        // older phone browser that doesn't know color-mix() would drop the
        // whole rule and leave the colour missing.
        //   hair   - the line between table rows, a shade quieter than a border
        //   raised - a chip, an idle dot, the edge of a box you type in
        //   soft   - chart names and legends: between hint and text
        Var("hair", Looks.ToHex(Looks.Mix(look.Border, look.Background, 0.3)));
        Var("raised", Looks.ToHex(Looks.Mix(look.Surface, look.Text, light ? 0.12 : 0.14)));
        Var("soft", Looks.ToHex(Looks.Mix(look.Muted, look.Text, 0.45)));

        // The leader's row, and a driver who is checked in: a wash of the
        // primary colour, a little stronger on a light page where a faint
        // tint vanishes into white.
        Var("p1-tint", Rgba(look.Primary, light ? "0.09" : "0.06"));
        Var("on-tint", Rgba(look.Primary, light ? "0.13" : "0.10"));
        Var("on-edge", Looks.ToHex(Looks.Mix(look.Surface, look.Primary, 0.45)));

        // OBS overlay: the look's own background, see-through, so the text
        // colours still have what they were chosen against behind them.
        Var("glass-bg", Rgba(look.Background, "0.86"));
        Var("glass-cell", Rgba(look.Background, "0.78"));
        Var("glass-p1", Rgba(Looks.Mix(look.Background, look.Primary, 0.12), "0.82"));
        Var("glass-surface", Rgba(look.Surface, "0.86"));

        // HeatCaller's sun in the footer: the look's primary, or on Synthwave
        // (Classic's look) the yellow-to-orange sunset - see HeatCallerMark.IsSunset.
        Var("hcsun", HeatCallerMark.IsSunset(look.Primary) ? HeatCallerMark.SunsetFill : "currentColor");

        var logo = string.Empty;

        // Read once: the setting can be changed on the UI thread while this
        // page is being built.
        var file = _settings?.RelayLogoFile;

        if (_settings is not null && _settings.ShowLogoOnScreens && ClubLogo.PngBytes(file) is not null)
        {
            // The header bar is the page background, so that is what the
            // logo has to stand out from.
            var plate = ClubLogo.PlateFor(file, look.Background);

            if (plate is Color plateColor)
            {
                Var("plate", Looks.ToHex(plateColor));
            }

            // ?v= the file's name: each import gets a new one, so a phone
            // can never show last season's logo from its own cache. alt is
            // empty because the page title follows it.
            logo = "<img class=\"logo" + (plate is null ? string.Empty : " plate")
                   + "\" src=\"/logo.png?v=" + WebUtility.UrlEncode(file) + "\" alt=\"\">";
        }

        var scheme = light ? "light" : "dark";
        vars.Append("color-scheme:").Append(scheme).Append(";}");

        return new PageLook(scheme, vars.ToString(), hex.Bg, logo);
    }

    /// <summary>rgba() text from a colour and an alpha written the CSS way, so no culture's decimal comma can creep in.</summary>
    private static string Rgba(Color color, string alpha) =>
        "rgba(" + color.R + "," + color.G + "," + color.B + "," + alpha + ")";

    // Every colour here is a variable from the page's :root block (see
    // CurrentPageLook), so the look decides them all.
    private const string SharedStyle = """
        * { box-sizing: border-box; }
        :root { --cond: 'Bahnschrift','Segoe UI Variable Display','Roboto Condensed','Helvetica Neue',system-ui,sans-serif; }
        body { margin:0; font-family: 'Segoe UI', system-ui, sans-serif; background:var(--bg); color:var(--text); }
        h1 { margin:0; font-family:var(--cond); font-stretch:condensed; font-size:22px;
             font-weight:700; letter-spacing:.14em; display:flex; align-items:center; gap:12px; }
        /* The club logo, left of the page title. Sized for a phone first,
           then bigger on a laptop, TV or stream where it is seen from further
           away. Square because the logo file is square. */
        .logo { width:40px; height:40px; flex:0 0 auto; object-fit:contain; border-radius:8px; }
        .logo.plate { background:var(--plate); padding:3px; }
        @media (min-width:700px) { .logo { width:56px; height:56px; border-radius:10px; } }
        @media (min-width:1100px) { .logo { width:72px; height:72px; border-radius:12px; } }
        .bar { background:var(--bg); padding:15px 18px; display:flex; justify-content:space-between;
               align-items:center; border-bottom:1px solid var(--border); }
        .state { font-family:var(--cond); font-stretch:condensed; font-weight:700; color:var(--primary);
                 font-size:17px; letter-spacing:.1em; }
        .countdown { font-family:var(--cond); font-stretch:condensed; font-size:30px; color:var(--text);
                     font-weight:700; line-height:1; }
        table { width:100%; border-collapse:collapse; }
        th { background:var(--bg); color:var(--muted); text-align:left; padding:9px 12px;
             font-size:10px; font-weight:700; letter-spacing:.16em; text-transform:uppercase;
             border-bottom:1px solid var(--border); }
        td { padding:13px 12px; border-bottom:1px solid var(--hair); font-size:21px;
             font-family:var(--cond); font-stretch:condensed; font-weight:600; }
        .pos { width:56px; font-weight:700; color:var(--muted); font-size:25px; }
        tr.p1 td { background:var(--p1-tint); }
        tr.p1 .pos { color:var(--primary); }
        .empty { padding:40px; text-align:center; color:var(--muted); }
        .handnote { padding:6px 12px; color:var(--muted); font-size:.85em; }

        canvas { width:100%; display:block; }
        """
        // HeatCaller's sign-off at the foot of every page (31 Oct 2026),
        // the relay pages' footer mark - see HeatCallerMark.PageFooterHtml.
        + HeatCallerMark.PageFooterStyle;

    /// <summary>
    /// The stream pages' snText: a line of words with every junior's name in
    /// SN (d.streamNames) swapped for what the stream calls them ("Mia K",
    /// "Car 4"). Shared by the OBS overlay and the stream page. Each page
    /// declares SN and calls snKeepNames(d) after setting it on each poll.
    /// </summary>
    /// <remarks>
    /// WHY (23 Nov 2026, bug hunt 24): the swap was split/join on the bare
    /// text, so a junior's name was swapped inside any longer word or name
    /// that held it: with a junior kept off the stream called "Al" (Car 7),
    /// "Alan Reed" on the board read "Car 7an Reed" and a caption "Almost
    /// there" read "Car 7most there"; and junior "Tom Baker" made his father
    /// "Tom Baker Sr" read "Tom B Sr". Now a name is swapped only as a whole
    /// name (no letter or digit either side), in one pass, longest first,
    /// and the names of everyone else the page knows (the board's rows and
    /// d.people) are kept as themselves, as StreamCaptionSwaps does for the
    /// captions on the laptop. If the browser cannot build the pattern, the
    /// old swap is used: too much swapped is the safe side for a child.
    /// </remarks>
    internal const string StreamNameSwapScript = """
        let SN_SELF = [];
        function snKeepNames(d){
          const own = [];
          ((d && d.people) || []).forEach(p => { if (p && p.name) own.push(String(p.name)); });
          ((d && d.standings) || []).forEach(s => { if (s && s.name) own.push(String(s.name)); });
          SN_SELF = own;
        }
        function snText(text){
          const t = String(text == null ? '' : text);
          const keys = Object.keys(SN).filter(k => k);
          if (!keys.length) return t;
          try {
            const has = k => Object.prototype.hasOwnProperty.call(SN, k);
            const all = keys.concat(SN_SELF.filter(k => k && !has(k)));
            const choices = all.sort((a, b) => b.length - a.length)
              .map(k => k.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join('|');
            const re = new RegExp('(?:' + choices + ')(?![\\p{L}\\p{N}])', 'gu');
            const word = /[\p{L}\p{N}]/u;
            return t.replace(re, (m, at) => word.test(t.charAt(at - 1)) || !has(m) ? m : String(SN[m]));
          } catch (e) {
            let s = t;
            keys.sort((a, b) => b.length - a.length).forEach(full => { s = s.split(full).join(String(SN[full])); });
            return s;
          }
        }
        """;

    /// <summary>
    /// The race's state and flag as the OBS overlay and the phone remote
    /// put them in their heading: "Racing - Green flag", "Not racing",
    /// "Warm-up - not counted". Sent as stateWords in the LAN document; the
    /// state and flag fields stay the enum names the pages work from.
    /// </summary>
    /// <remarks>
    /// WHY (23 Nov 2026, bug hunt 24): both pages printed the enum names as
    /// they were, so between races the stream's heading read "Idle - None
    /// flag", and during a warm-up - which leaves the race Idle or Finished
    /// by design - "Idle - WarmUp flag" while cars were plainly on track.
    /// The relay's flag card already had words for these.
    /// </remarks>
    internal static string StateWords(RaceState state, FlagState flag)
    {
        if (flag == FlagState.WarmUp)
        {
            return "Warm-up - not counted";
        }

        var words = state == RaceState.Idle ? "Not racing" : state.ToString();

        return flag == FlagState.None ? words : $"{words} - {FlagText.Name(flag)} flag";
    }

    /// <summary>
    /// THE OBS OVERLAY (/overlay, and the old /?overlay=1): the results
    /// table on a see-through background, for an OBS browser source.
    ///
    /// All that is left of the Live Results page, which was taken off the
    /// LAN with the phone coach page on 13 Nov 2026 (Asher). The overlay was
    /// always that page with its chrome hidden, so the rest - following a
    /// driver, lap times in your ear, the charts, the track map, the sponsor
    /// slides and the championship line - never showed in OBS and went with
    /// it. What it shows: the race state and clock, the ON DECK line, the
    /// table in the Web Columns, the key to a hand-counted lap's *, and the
    /// announcer's words with ?captions=1.
    ///
    /// Internal rather than private so the tests can read its script.
    /// </summary>
    internal string BuildOverlayPage()
    {
        var look = CurrentPageLook();

        return $$"""
        <!DOCTYPE html><html class="{{look.Scheme}}"><head>
        <meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <meta name="color-scheme" content="{{look.Scheme}}"><meta name="theme-color" content="{{look.ThemeColor}}">
        <title>OBS Overlay</title><style>{{look.Root}}{{SharedStyle}}
        /* Highlight is the accent, as on the Big Screen and the online
           pages; good is the look's own green. */
        .good { color:var(--good); font-weight:700; }
        .highlight { color:var(--accent); font-weight:700; }
        .bad { color:var(--bad); font-weight:700; }
        /* Transparent background and no chrome, so it composites cleanly
           over a video feed instead of covering it. */
        body.overlay { background:transparent; }
        body.overlay .bar { background:var(--glass-bg); }
        body.overlay td { background:var(--glass-cell) !important; }
        body.overlay tr.p1 td { background:var(--glass-p1) !important; }
        body.overlay th { background:var(--glass-bg); }
        .ondeck { background:var(--glass-surface); color:var(--accent); padding:11px 18px; font-weight:700;
                  border-bottom:1px solid var(--border); font-size:15px; }
        /* Captions (?captions=1): the line the announcer just said, for
           anyone who can't hear the PA. */
        #captions { display:none; position:fixed; left:50%; bottom:52px; transform:translateX(-50%); z-index:98;
                    width:max-content; max-width:min(92vw, 1000px); padding:10px 18px; border-radius:10px;
                    background:var(--glass-bg); color:var(--text); font-size:22px; font-weight:600; line-height:1.3;
                    text-align:center; transition:opacity .6s; }
        #captions.on { display:block; }
        #captions.fade { opacity:0; }
        </style></head><body class="overlay" data-look="{{look.Fingerprint}}">
        <div class="bar"><h1>{{look.Logo}}LIVE RESULTS</h1>
          <div><span class="state" id="state">-</span> &nbsp; <span class="countdown" id="countdown"></span></div>
        </div>
        <div class="ondeck" id="ondeck" style="display:none"></div>
        <table><thead><tr id="head"></tr></thead><tbody id="rows"></tbody></table>
        <div class="empty" id="empty">Waiting for lap data...</div>
        <div class="handnote" id="handnote" style="display:none"></div>
        <div id="captions" aria-live="polite"></div>
        {{HeatCallerMark.PageFooterHtml}}
        <script>
        // The rows are built with innerHTML, and a driver name is whatever
        // somebody typed into a profile. Without this, a driver called
        // "Ash <3 Racing" rendered as "Ash " - the rest swallowed as a tag -
        // and a name containing a script tag ran in the OBS source.
        function esc(v){ return String(v==null?'':v).replace(/[&<>"']/g, function(c){
          return {'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]; }); }

        // A junior's name as the stream shows it, "Mia K" (overlay plan 7.5),
        // whole names only (bug hunt 24 - see StreamNameSwapScript).
        let SN = {};
        {{StreamNameSwapScript}}

        // One poll at a time, and none left hanging: on poor Wi-Fi an older
        // answer could arrive after a newer one, and hung requests used up
        // the browser's connections.
        let ticking = false;
        async function tick(){
          if (ticking) return;
          ticking = true;
          const stop = new AbortController(), timer = setTimeout(() => stop.abort(), 3000);
          try{
            const r = await fetch('/api/state', { signal: stop.signal }); const d = await r.json();
            // Juniors' names as the stream shows them (overlay plan 7.5).
            SN = d.streamNames && typeof d.streamNames === 'object' ? d.streamNames : {};
            snKeepNames(d);
            showCaptions(d.captions);
            // PROVISIONAL until the protest window closes (overlay plan 6.9).
            const until = Date.parse(d.provisionalUntil || '');
            const prov = d.state === 'Finished' && Number.isFinite(until) && Date.now() < until ? ' - PROVISIONAL' : '';
            // Words, never the enum names (bug hunt 24 - see StateWords).
            document.getElementById('state').textContent = (d.stateWords || '-') + prov;
            document.getElementById('countdown').textContent = d.countdown || '';

            const od = document.getElementById('ondeck');
            if (d.onDeck) { od.textContent = 'ON DECK:  ' + d.onDeck; od.style.display = 'block'; }
            else { od.style.display = 'none'; }

            document.getElementById('head').innerHTML =
              (d.columns||[]).map((c,i) => `<th class="${i===0?'pos':''}">${esc(c)}</th>`).join('');
            document.getElementById('rows').innerHTML = d.standings.map((s,ri) =>
              `<tr class="${ri===0?'p1':''}">` + s.cells.map((c,i) =>
                `<td class="${i===0?'pos':''} ${c.emphasis!=='none'?esc(c.emphasis):''}">${esc(snText(c.text))}</td>`
              ).join('') + '</tr>').join('');
            document.getElementById('empty').style.display = d.standings.length ? 'none' : 'block';

            // What a * after a lap count means, when one is on the board.
            const hn = document.getElementById('handnote');
            if (d.byHand) { hn.textContent = d.byHand; hn.style.display = 'block'; }
            else { hn.style.display = 'none'; }
          }catch(e){}
          finally { clearTimeout(timer); ticking = false; }
        }

        // --- Captions (?captions=1) --------------------------------------
        // The newest line the announcer said, faded after eight seconds.
        // Only a line said while the page is open: the first answer is taken
        // as already said, so reloading the source mid-race puts nothing
        // old back up.
        const captionsOn = new URLSearchParams(location.search).get('captions') === '1';
        const CAPTION_MS = 8000;
        let captionSeen = -1, captionTimer = 0;
        function showCaptions(list){
          if (!captionsOn) return;
          const lines = Array.isArray(list) ? list : [];
          const newest = lines.length ? lines[lines.length - 1] : null;
          if (captionSeen < 0){ captionSeen = newest ? newest.n : 0; return; }
          // A different number rather than a bigger one: the count starts
          // again when HeatCaller does, and a page left open must not go
          // quiet until it catches up.
          if (!newest || newest.n === captionSeen) return;
          captionSeen = newest.n;
          const el = document.getElementById('captions');
          el.textContent = snText(newest.t);
          el.classList.remove('fade'); el.classList.add('on');
          clearTimeout(captionTimer);
          captionTimer = setTimeout(() => el.classList.add('fade'), CAPTION_MS);
        }

        tick(); setInterval(tick, 1000);
        </script><script>{{LookWatchScript}}</script></body></html>
        """;
    }

    /// <summary>
    /// Sign-on from a phone: the driver finds their own name and taps it.
    ///
    /// A LIST rather than a camera, and that is a decision rather than a
    /// shortcut. This server speaks plain HTTP on a LAN address, and every
    /// current browser refuses getUserMedia outside a secure context - so a
    /// camera button on this page would be a button that does nothing on
    /// every phone at the track. The scan path that DOES work is the USB
    /// scanner on the Entries page, where somebody is standing anyway.
    ///
    /// The camera is still wired up behind a feature check, so it appears
    /// by itself if this is ever served over https, and stays invisible
    /// rather than broken until then.
    ///
    /// Internal rather than private so the tests can read its script
    /// (BugHunt4WebTests).
    /// </summary>
    internal string BuildCheckInPage()
    {
        var look = CurrentPageLook();

        return $$"""
        <!DOCTYPE html><html class="{{look.Scheme}}"><head>
        <meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <meta name="color-scheme" content="{{look.Scheme}}"><meta name="theme-color" content="{{look.ThemeColor}}">
        <title>Check In</title><style>{{look.Root}}{{SharedStyle}}
        .wrap { padding:14px; max-width:560px; margin:0 auto; }
        .pin, .find { width:100%; padding:13px; font-size:17px; border-radius:8px;
                      border:1px solid var(--raised); background:var(--surface); color:var(--text); margin-bottom:10px; }
        .msg { text-align:center; padding:8px; font-weight:700; min-height:20px; font-size:15px; }
        .row { width:100%; display:flex; align-items:center; justify-content:space-between;
               gap:10px; padding:15px 14px; margin:7px 0; border:1px solid var(--raised);
               border-radius:10px; background:var(--surface); color:var(--text); text-align:left;
               font-family:inherit; cursor:pointer; }
        .row.on { background:var(--on-tint); border-color:var(--on-edge); }
        .row:active { opacity:.7; }
        .lt { display:flex; flex-direction:column; gap:3px; min-width:0; }
        .nm { font-size:18px; font-weight:700; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
        .cl { font-size:12px; color:var(--muted); letter-spacing:.06em; text-transform:uppercase; }
        .chip { flex:0 0 auto; font-size:11px; font-weight:700; letter-spacing:.14em;
                padding:6px 10px; border-radius:20px; background:var(--raised); color:var(--muted); }
        .row.on .chip { background:var(--primary); color:var(--on-primary); }
        /* Centred explicitly. A phone browser with a large accessibility
           text size, or a button that ends up taller than one line, does
           not reliably centre a button's label on its own - and a caption
           sitting against one edge of a big coloured block is the first
           thing anyone notices. */
        .cam { display:none; width:100%; padding:14px; margin-bottom:10px; border:none;
               border-radius:10px; background:var(--primary); color:var(--on-primary); font-size:16px; font-weight:700;
               font-family:inherit; text-align:center; line-height:1.25;
               align-items:center; justify-content:center; }
        .cam.on { display:flex; }
        #camwrap { display:none; margin-bottom:10px; }
        #vid { width:100%; border-radius:10px; background:#000; }
        </style></head><body data-look="{{look.Fingerprint}}">
        <div class="bar"><h1>{{look.Logo}}CHECK IN</h1><span class="state" id="count">-</span></div>
        <div class="wrap">
          <input class="pin" id="pin" placeholder="Check-in PIN (leave blank if none)" inputmode="numeric">
          <button class="cam" id="cam">SCAN A QR CHECK-IN</button>
          <div id="camwrap"><video id="vid" playsinline muted></video>
            <button class="cam on" id="camclose" style="background:#4a4a4a;color:#fff">CLOSE CAMERA</button></div>
          <input class="find" id="find" placeholder="Find your name" autocomplete="off">
          <div class="msg" id="msg"></div>
          <div id="list"></div>
        </div>
        {{HeatCallerMark.PageFooterHtml}}
        <script>
        // Everything below builds rows with innerHTML, and a driver name is
        // whatever somebody typed into a profile. Without this, a driver
        // called "Ash <3 Racing" rendered as "Ash " - the rest swallowed as
        // a tag - and a name containing a script tag ran on every phone on
        // the club wifi and on the OBS overlay. The check-in page in this
        // same file uses textContent and was never exposed; these pages
        // build markup, so they escape instead.
        function esc(v){ return String(v==null?'':v).replace(/[&<>"']/g, function(c){
          return {'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]; }); }
        var pinBox = document.getElementById('pin');
        var find = document.getElementById('find');
        var list = document.getElementById('list');
        var msg = document.getElementById('msg');
        var data = [];
        // A key of its own. The remote and this page used to share one, so
        // a phone that had ever opened the remote handed its PIN to this
        // page - and a driver borrowing that phone could read it back.
        try { pinBox.value = localStorage.getItem('mzrd_checkin_pin') || ''; } catch(e) {}
        // The PIN that was last refused. Polling stops while the box still
        // holds it: every refused poll is a wrong guess to the laptop, and
        // a page left open with a stale PIN would lock its own phone out.
        var badPin = null;
        // Whether this check-in has a PIN, as of when the page was served.
        // With one set, an empty box is never sent: the page asks for the
        // PIN instead. The laptop does not count an empty PIN as a wrong
        // guess any more, but there is no point asking a question whose
        // answer is already known on every poll.
        var pinNeeded = {{(string.IsNullOrEmpty(CheckInPin) ? "false" : "true")}};
        // When an empty box last checked whether a PIN is still needed -
        // see load(). Starts now: the page was just served with the
        // answer, so the first look is thirty seconds away, not at once.
        var lastEmptyProbe = Date.now();
        pinBox.addEventListener('change', function(){
          try { localStorage.setItem('mzrd_checkin_pin', pinBox.value); } catch(e) {}
          badPin = null;
          load();
        });
        find.addEventListener('input', render);
        function say(text, good){
          msg.textContent = text;
          msg.style.color = good ? 'var(--good)' : 'var(--bad)';
        }
        function render(){
          var term = find.value.trim().toLowerCase();
          list.innerHTML = '';
          var shown = data.filter(function(d){
            return !term || (d.n + ' ' + (d.c||'')).toLowerCase().indexOf(term) >= 0;
          });
          if (!shown.length) {
            var e = document.createElement('div');
            e.className = 'empty';
            e.textContent = data.length ? 'Nobody matches that.' : 'No drivers on the list yet.';
            list.appendChild(e);
            return;
          }
          shown.forEach(function(d){
            var row = document.createElement('button');
            row.className = 'row' + (d.in ? ' on' : '');
            var left = document.createElement('span'); left.className = 'lt';
            var nm = document.createElement('span'); nm.className = 'nm'; nm.textContent = d.n;
            var cl = document.createElement('span'); cl.className = 'cl'; cl.textContent = d.c || 'No class';
            left.appendChild(nm); left.appendChild(cl);
            var chip = document.createElement('span'); chip.className = 'chip';
            chip.textContent = d.in ? 'HERE' : 'TAP';
            row.appendChild(left); row.appendChild(chip);
            row.onclick = function(){ toggle(d); };
            list.appendChild(row);
          });
        }
        function askForPin(){
          data = [];
          render();
          say('Enter the check-in PIN above', false);
        }
        // One look at a time, and given up on after five seconds: a new one
        // every four seconds whether or not the last had come back piled up
        // on weak Wi-Fi, and a tap then waited behind them.
        var loading = false;
        async function load(){
          if (loading) { return; }
          if (badPin !== null && pinBox.value === badPin) { return; }
          if (pinNeeded && pinBox.value === '') {
            askForPin();
            // Once every thirty seconds it looks again, in case the laptop
            // has since cleared the PIN - otherwise this page would ask for
            // a PIN that no longer exists until somebody reloaded it. An
            // empty PIN is not counted as a guess, so the look costs
            // nothing but the request.
            if (Date.now() - lastEmptyProbe < 30000) { return; }
            lastEmptyProbe = Date.now();
          }
          loading = true;
          // The PIN this look sends. The box can change while it is out,
          // and the look the change asks for is then dropped (one at a
          // time, above). A refusal used to be put down to the box as it
          // was when the answer came - the right PIN, just typed, refused
          // and never tried until the page was reloaded. Now it is the sent
          // PIN's, and a box changed meanwhile is looked at once this is back.
          var sentPin = pinBox.value;
          var stop = new AbortController(), timer = setTimeout(function(){ stop.abort(); }, 5000);
          try {
            var r = await fetch('/api/roster', { headers: { 'X-Pin': sentPin }, signal: stop.signal });
            var d = await r.json();
            // No PIN typed, and the laptop wants one (set since this page
            // loaded, perhaps): ask for it, and stop sending the empty box.
            if (!r.ok && d.needPin) { pinNeeded = true; askForPin(); return; }
            if (r.ok && pinBox.value === '') { pinNeeded = false; }
            if (!r.ok) {
              if (r.status === 403 || r.status === 429) { badPin = sentPin; }
              // Locked out rather than wrong: the lock lifts by itself, so
              // polling resumes by itself a minute later.
              if (r.status === 429) { setTimeout(function(){ badPin = null; }, 60000); }
              data = [];
              render();
              say(d.error || 'Enter the check-in PIN', false);
              return;
            }
            data = d.drivers || [];
            document.getElementById('count').textContent = d.checkedIn + ' / ' + d.total + ' HERE';
            render();
          } catch(e) {}
          finally {
            clearTimeout(timer);
            loading = false;
            if (pinBox.value !== sentPin) { setTimeout(load, 0); }
          }
        }
        // WHY (26 Oct 2026, asked for by Asher: "is there a reason the phone
        // sign in page you can sign in/out anyone you want without a pin?"):
        // every check-in or check-out from this page needs THAT driver's own
        // personal PIN, and the laptop refuses the tap without it. Asked for
        // on every tap and never kept - not in storage, not in the address;
        // it goes once, in its own header, to the laptop and nowhere else.
        function askRacerPin(name, want){
          var p = '';
          try { p = window.prompt((name ? name + "'s" : 'Your') + ' own check-in PIN, to check ' + (name ? 'them' : 'you') + ' ' + want + ':') || ''; } catch(e) { p = ''; }
          p = String(p).trim();
          return p === '' ? null : p;
        }
        async function toggle(d){
          // Out asks first. A tap on the wrong row while scrolling used to
          // sign somebody off without a word, and they found out when
          // their heat went without them.
          if (d.in && !confirm('Check ' + d.n + ' out?')) { return; }
          var want = d.in ? 'out' : 'in';
          var racerPin = askRacerPin(d.n, want);
          if (racerPin === null) { say('Not changed - ' + d.n + "'s own check-in PIN is needed.", false); return; }
          d.in = !d.in;
          render();
          try {
            var r = await fetch('/api/checkin?t=' + encodeURIComponent(d.t) + '&state=' + want,
                              { method: 'POST', headers: { 'X-HeatCaller': '1', 'X-Pin': pinBox.value, 'X-Racer-Pin': racerPin } });
            var j = await r.json();
            if (!j.ok) { d.in = !d.in; render(); say(j.error || 'Failed', false); return; }
            say(d.n + (d.in ? ' checked in' : ' checked out'), true);
          } catch(e) { d.in = !d.in; render(); say('Connection lost', false); }
          setTimeout(load, 500);
        }
        async function send(payload){
          var racerPin = askRacerPin('', 'in');
          if (racerPin === null) { say('Not changed - your own check-in PIN is needed.', false); return; }
          try {
            var r = await fetch('/api/checkin?t=' + encodeURIComponent(payload) + '&state=in',
                              { method: 'POST', headers: { 'X-HeatCaller': '1', 'X-Pin': pinBox.value, 'X-Racer-Pin': racerPin } });
            var j = await r.json();
            say(j.ok ? 'Checked in' : (j.error || 'Failed'), j.ok);
          } catch(e) { say('Connection lost', false); }
          setTimeout(load, 500);
        }
        var camBtn = document.getElementById('cam');
        var camWrap = document.getElementById('camwrap');
        if (window.isSecureContext && ('BarcodeDetector' in window) && navigator.mediaDevices) {
          camBtn.classList.add('on');
          camBtn.onclick = scan;
        }
        async function scan(){
          var v = document.getElementById('vid');
          try {
            var stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' } });
            v.srcObject = stream;
            camWrap.style.display = 'block';
            await v.play();
            var det = new BarcodeDetector({ formats: ['qr_code'] });
            var stop = function(){
              stream.getTracks().forEach(function(t){ t.stop(); });
              camWrap.style.display = 'none';
            };
            document.getElementById('camclose').onclick = stop;
            var loop = async function(){
              if (camWrap.style.display === 'none') { return; }
              try {
                var codes = await det.detect(v);
                if (codes.length) { stop(); send(codes[0].rawValue); return; }
              } catch(e) {}
              requestAnimationFrame(loop);
            };
            loop();
          } catch(e) { say('Camera not available', false); }
        }
        // Holds back the page's look-change reload (LookWatchScript) while a
        // driver is part way through: a name typed into the search, or the
        // camera open. (A box with the cursor in it - the PIN being typed -
        // counts as busy too; once entered, the PIN is saved and survives one.)
        function lookBusy(){
          return find.value.trim() !== '' || camWrap.style.display === 'block';
        }
        load(); setInterval(load, 4000);
        </script><script>{{LookWatchScript}}</script></body></html>
        """;
    }

    // Internal rather than private so the tests can read its script (BugHunt4WebTests).
    internal string BuildRemotePage()
    {
        var look = CurrentPageLook();

        return $$"""
        <!DOCTYPE html><html class="{{look.Scheme}}"><head>
        <meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <meta name="color-scheme" content="{{look.Scheme}}"><meta name="theme-color" content="{{look.ThemeColor}}">
        <title>Race Remote</title><style>{{look.Root}}{{SharedStyle}}
        .wrap { padding:16px; max-width:520px; margin:0 auto; }
        /* STAGE and COUNTDOWN in a plain button from the look - never its
           primary colour, which in some looks is green or red and would pass
           for a flag at a glance. The flag buttons keep their own flag
           colours whatever the look: those are signals, not decoration. */
        button { width:100%; padding:20px; margin:8px 0; font-size:19px; font-weight:700;
                 border:1px solid var(--border); border-radius:10px; color:var(--text); background:var(--raised);
                 cursor:pointer; font-family:inherit; text-align:center; line-height:1.2; }
        button:active { opacity:.7; }
        .green,.yellow,.red,.checkered,.reset { color:#fff; border-color:transparent; }
        .green{background:#1f9d55}.yellow{background:#c99700}.red{background:#cc2e4d}
        .checkered{background:#4a4a4a}.reset{background:#7a2233}
        .pin { width:100%; padding:14px; font-size:17px; border-radius:8px; border:1px solid var(--raised);
               background:var(--surface); color:var(--text); margin-bottom:10px; }
        /* What became of the last button pressed. Two lines are kept for it
           whether or not it has anything to say: the laptop's answer can run
           to two now, and a line that grew when the answer came in would move
           every button under the thumb about to press the next one. */
        .msg { display:flex; align-items:center; justify-content:center; text-align:center;
               padding:3px 4px; font-weight:700; line-height:1.2; min-height:calc(2.4em + 6px); }
        .msg .why { font-weight:400; }
        .grid2 { display:grid; grid-template-columns:1fr 1fr; gap:8px; }
        /* The between-race talk (31 Oct 2026): Skip, Hold Talk and Call Up,
           as the laptop's flag row has them after the flag. */
        .grid3 { display:grid; grid-template-columns:1fr 1fr 1fr; gap:8px; }
        .grid3 button { padding:16px 6px; font-size:16px; }
        /* Which race the buttons act on (27 Sep 2026). One line, always
           there - a line that appeared, or grew, would move every button
           under the thumb. A long name ends in an ellipsis instead. */
        .race { display:flex; align-items:baseline; gap:8px; padding:2px 2px 12px; min-height:1.4em; }
        .race .lbl { flex:0 0 auto; font-size:11px; font-weight:700; letter-spacing:.09em; color:var(--muted); }
        .race .name { flex:1 1 auto; min-width:0; font-size:18px; font-weight:700;
                      overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
        /* MORE CALLS (29 Nov 2026): Call Up's right-click choices from the
           laptop, as a sheet over the page. A phone has no pointer to hover,
           so each choice shows the words it will say under its name, or why
           it can't go, greyed. */
        .calls { position:fixed; inset:0; z-index:10; background:rgba(0,0,0,.55); overflow-y:auto; }
        .calls[hidden] { display:none; }
        .calls .sheet { max-width:520px; margin:0 auto; min-height:100%; background:var(--surface); padding:12px 16px 30px; }
        .calls .top { display:flex; align-items:center; justify-content:space-between; gap:10px;
                      font-size:13px; font-weight:700; letter-spacing:.09em; color:var(--muted); }
        .calls .top button { width:auto; margin:0; padding:10px 16px; font-size:15px; }
        .calls h2 { font-size:11px; font-weight:700; letter-spacing:.09em; color:var(--muted); margin:16px 2px 4px; text-transform:uppercase; }
        .calls .pick { text-align:left; padding:13px 14px; margin:6px 0; font-size:17px; }
        .calls .pick .say { display:block; font-size:13px; font-weight:400; color:var(--muted); margin-top:4px; }
        .calls .pick:disabled { opacity:.5; cursor:default; }
        .calls .gap { height:14px; border-top:1px solid var(--border); margin-top:16px; }
        .callmsg { min-height:1.3em; padding:8px 2px 0; font-weight:700; }
        </style></head><body data-look="{{look.Fingerprint}}">
        <div class="bar"><h1>{{look.Logo}}RACE REMOTE</h1><span class="state" id="state">-</span></div>
        <div class="wrap">
          <div class="race"><span class="lbl">CONTROLLING</span><span class="name" id="race">-</span></div>
          <input class="pin" id="pin" placeholder="Remote PIN (set on the laptop)" inputmode="numeric">
          <div class="msg" id="msg" role="status" aria-live="polite"></div>
          <button onclick="go('stage')">STAGE</button>
          <button onclick="go('countdown')">COUNTDOWN</button>
          <button class="green" onclick="go('green')">GREEN - START</button>
          <div class="grid2">
            <button class="yellow" onclick="go('yellow')">YELLOW</button>
            <button class="red" onclick="go('red')">RED</button>
          </div>
          <button class="checkered" onclick="go('checkered')">CHECKERED</button>
          <button class="reset" onclick="if(confirm('Reset the race?'))go('reset')">RESET</button>
          <div class="race" style="padding-top:14px"><span class="lbl">BETWEEN RACES</span></div>
          <div class="grid3">
            <button onclick="go('skip')">SKIP</button>
            <button onclick="go('holdtalk')">HOLD TALK</button>
            <button onclick="go('callup')">CALL UP</button>
          </div>
          <div class="grid3">
            <button onclick="go('autohold')">HOLD START</button>
            <button onclick="go('autoplus')">+1 MIN</button>
            <button onclick="go('autonow')">START NOW</button>
          </div>
          <div class="grid3">
            <button onclick="go('marshalsin')">MARSHALS IN</button>
            <button onclick="go('sayagain')">SAY AGAIN</button>
            <button onclick="openCalls()" aria-haspopup="dialog">MORE CALLS</button>
          </div>
          <table style="margin-top:18px"><thead><tr id="head"></tr></thead>
          <tbody id="rows"></tbody></table>
        </div>
        <div class="calls" id="calls" role="dialog" aria-modal="true" aria-labelledby="callsTitle" hidden>
          <div class="sheet">
            <div class="top"><span id="callsTitle">MORE CALLS</span><button class="shut" onclick="closeCalls()">CLOSE</button></div>
            <div class="callmsg" id="callMsg"></div>
            <div id="callList"></div>
          </div>
        </div>
        {{HeatCallerMark.PageFooterHtml}}
        <script>
        // Everything below builds rows with innerHTML, and a driver name is
        // whatever somebody typed into a profile. Without this, a driver
        // called "Ash <3 Racing" rendered as "Ash " - the rest swallowed as
        // a tag - and a name containing a script tag ran on every phone on
        // the club wifi and on the OBS overlay. The check-in page in this
        // same file uses textContent and was never exposed; these pages
        // build markup, so they escape instead.
        function esc(v){ return String(v==null?'':v).replace(/[&<>"']/g, function(c){
          return {'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]; }); }
        const pinBox = document.getElementById('pin');
        // Wrapped: storage throws outright in some private-browsing modes,
        // and an exception here stopped the whole script - every button on
        // the remote dead, with nothing on screen to say why. Its own key,
        // too: the check-in page must never be able to read this one.
        try { pinBox.value = localStorage.getItem('mzrd_remote_pin') || ''; } catch(e) {}
        pinBox.addEventListener('change', () => { try { localStorage.setItem('mzrd_remote_pin', pinBox.value); } catch(e) {} });
        // What the laptop said about the last button pressed. It used to say
        // "GREEN sent" as soon as the command reached the laptop, and a
        // command Race Control then refused - Stage during practice, a
        // checkered with no race running - still read as sent. The laptop now
        // waits for Race Control and answers with what it did: done (200),
        // refused (409 with "refused"), or sent but still waiting on the
        // laptop (202). Each press takes a number and only the latest may
        // write the line: an answer can take a few seconds, and a slow one
        // must not land over a newer press and describe the wrong button.
        let lastPress = 0;
        // A bold verdict and, after it, the laptop's reason in plain type:
        // "CHECKERED not done: No race is running.". Built with textContent,
        // like everything else the laptop says.
        function show(press, verdict, reason, tone){
          if (press !== lastPress) { return; }
          const msg = document.getElementById('msg');
          const line = document.createElement('span');
          line.textContent = verdict;
          if (reason) {
            const why = document.createElement('span');
            why.className = 'why';
            why.textContent = ' ' + reason;
            line.appendChild(why);
          }
          msg.textContent = '';
          msg.appendChild(line);
          msg.style.color = tone === 'good' ? 'var(--good)' : tone === 'bad' ? 'var(--bad)'
                          : tone === 'wait' ? 'var(--text)' : 'var(--muted)';
        }
        // Every press goes to the laptop as it is. Over a running race the
        // laptop answers with a question (409 with "confirm"), which is put
        // to whoever pressed, and on a yes the command goes again with
        // force=1. The page used to ask first, from the state it had last
        // polled - and during practice, which runs in the Racing state too,
        // it asked about a race that wasn't there, then the laptop refused.
        // The yes carries the race the question was about (raceGeneration),
        // so it can only abandon that race - if another has gone green since,
        // the laptop asks again.
        // label: what a MORE CALLS pick is called, for its answer line.
        async function go(a, force, race, label){
          const name = label || ({ holdtalk: 'HOLD TALK', callup: 'CALL UP', autohold: 'HOLD START', autoplus: '+1 MIN', autonow: 'START NOW', marshalsin: 'MARSHALS IN', sayagain: 'SAY AGAIN' })[a] || a.toUpperCase();
          const press = ++lastPress;
          show(press, 'Sending ' + name + '…', '', 'busy');
          let r, d = null;
          // Given up on after twelve seconds - the laptop answers within about
          // eight (BeginCommand and RunCommand) - so a press stuck behind a
          // dead connection says so, rather than "Sending" until the Wi-Fi
          // comes back and then going late.
          const stop = new AbortController(), timer = setTimeout(() => stop.abort(), 12000);
          try{
            // Encoded: a MORE CALLS pick can carry a name ("callup:marshal:Sam O'Neil").
            r = await fetch('/api/command?action=' + encodeURIComponent(a) + (force ? '&force=1' : '')
                            + (force && typeof race === 'number' ? '&raceGeneration=' + race : ''),
                            { method: 'POST', headers: { 'X-HeatCaller': '1', 'X-Pin': pinBox.value }, signal: stop.signal });
          }catch(e){
            clearTimeout(timer);
            // It may have got there before the connection went.
            show(press, 'Connection lost.', 'Check the laptop to see whether ' + name + ' went.', 'bad');
            return;
          }
          try { d = await r.json(); } catch(e) {}
          clearTimeout(timer);
          if (!d) { show(press, 'No answer this page can read.', 'Check the laptop to see whether ' + name + ' went.', 'bad'); return; }
          // A race is running: ask, and send it again on a yes. A yes that
          // comes back with the question again is asked again only when the
          // question is about a different race from the one just agreed to -
          // a new race went green while the first question was open - so the
          // marshal gets to say yes or no about the race now on track. The
          // same race again can't happen from the laptop, but if it did,
          // asking again would only loop, so that falls through to the error
          // below. A question with no race number is never re-sent forced,
          // since a forced press with no number would abandon whatever race
          // is on track without anyone being asked about it.
          const askedAgain = force && typeof d.raceGeneration === 'number' && d.raceGeneration !== race;
          if (!d.ok && d.confirm && (!force || askedAgain)) {
            if (confirm((d.error || 'A race is running.') + ' Carry on?')) { go(a, true, d.raceGeneration, label); }
            else { show(press, name + ' canceled.', 'Nothing was changed.', 'busy'); }
            return;
          }
          if (d.ok && d.waiting) { show(press, name + ' sent:', d.message || 'waiting on the laptop.', 'wait'); }
          else if (d.ok) { show(press, d.message || (name + ' done.'), '', 'good'); }
          else if (d.refused) { show(press, name + ' not done:', d.error || '', 'bad'); }
          else { show(press, name + ':', d.error || 'Failed', 'bad'); }
        }
        // MORE CALLS (29 Nov 2026, call-up menu plan step 6): Call Up's
        // right-click choices, asked of the laptop each time it opens so no
        // name is from an earlier race. Built with textContent: the names
        // are whatever was typed. A pick closes the sheet and goes like any
        // other button, its answer on the line above the buttons.
        const callsBox = document.getElementById('calls');
        function callNote(text, bad){
          const m = document.getElementById('callMsg');
          m.textContent = text || '';
          m.style.color = bad ? 'var(--bad)' : 'var(--muted)';
        }
        function closeCalls(){ callsBox.hidden = true; }
        callsBox.addEventListener('click', e => { if (e.target === callsBox) { closeCalls(); } });
        async function openCalls(){
          const list = document.getElementById('callList');
          list.textContent = '';
          callNote('Asking the laptop…');
          callsBox.hidden = false;
          let d = null;
          const stop = new AbortController(), timer = setTimeout(() => stop.abort(), 8000);
          try{
            const r = await fetch('/api/callmenu', { method: 'POST', headers: { 'X-HeatCaller': '1', 'X-Pin': pinBox.value }, signal: stop.signal });
            try { d = await r.json(); } catch(e) {}
          }catch(e){}
          clearTimeout(timer);
          if (!d || !d.ok) { callNote((d && d.error) || 'The laptop didn\'t answer. Try again.', true); return; }
          callNote('');
          let group = null;
          (d.calls || []).forEach(c => {
            // A heading for each of the menu's submenus; its own items have
            // none, only a gap after a submenu, so they don't read as its last.
            if (c.group !== group) {
              group = c.group;
              const h = document.createElement(group ? 'h2' : 'div');
              if (group) { h.textContent = group; } else if (list.children.length) { h.className = 'gap'; }
              list.appendChild(h);
            }
            const b = document.createElement('button');
            b.className = 'pick';
            b.disabled = !c.on;
            b.textContent = c.label;
            const say = document.createElement('span');
            say.className = 'say';
            say.textContent = c.words;
            b.appendChild(say);
            b.addEventListener('click', () => { closeCalls(); go(c.action, false, undefined, c.label); });
            list.appendChild(b);
          });
        }
        // One poll at a time, and none left hanging, as on the live results
        // page: a new one every second and a half whether or not the last
        // came back used up the phone's connections to the laptop on weak
        // Wi-Fi, and a flag pressed then waited behind them.
        let ticking = false;
        async function tick(){
          if (ticking) return;
          ticking = true;
          const stop = new AbortController(), timer = setTimeout(() => stop.abort(), 3000);
          try{
            const r = await fetch('/api/state', { signal: stop.signal }); const d = await r.json();
            // Words, never the enum names (bug hunt 24 - see StateWords).
            document.getElementById('state').textContent = d.stateWords || '-';
            // As text, never markup: a race name is whatever was typed.
            const race = document.getElementById('race');
            race.textContent = d.race || '-';
            race.title = d.race || '';
            document.getElementById('head').innerHTML =
              (d.columns||[]).map((c,i) => `<th class="${i===0?'pos':''}">${esc(c)}</th>`).join('');
            document.getElementById('rows').innerHTML = d.standings.map(s =>
              '<tr>' + s.cells.map((c,i) => `<td class="${i===0?'pos':''}">${esc(c.text)}</td>`).join('') + '</tr>').join('');
          }catch(e){}
          finally { clearTimeout(timer); ticking = false; }
        }
        tick(); setInterval(tick, 1500);
        </script><script>{{LookWatchScript}}</script></body></html>
        """;
    }

    /// <summary>
    /// The race-day manager's page: five tabs (Today, Entries, Program,
    /// Race, Results) built entirely from RaceDayService's ops through the
    /// one /api/manage endpoint - see HandleManageAsync. This transport is
    /// always Wi-Fi, so race control always shows, but the script still
    /// asks hello rather than assuming, the same as a relay-served copy of
    /// this page would have to. See raceday-protocol.md for every op this
    /// script calls and what each answers.
    ///
    /// Internal rather than private so the tests can read its script
    /// (BugHunt4WebTests).
    /// </summary>
    internal string BuildManagePage()
    {
        var look = CurrentPageLook();

        return $$"""
        <!DOCTYPE html><html class="{{look.Scheme}}"><head>
        <meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <meta name="color-scheme" content="{{look.Scheme}}"><meta name="theme-color" content="{{look.ThemeColor}}">
        <title>Race Day Manager</title><style>{{look.Root}}{{SharedStyle}}
        .wrap { padding:14px 14px 60px; max-width:640px; margin:0 auto; }
        .pin { width:100%; padding:13px; font-size:17px; border-radius:8px; border:1px solid var(--raised);
               background:var(--surface); color:var(--text); margin-bottom:10px; }
        .find { width:100%; padding:13px; font-size:16px; border-radius:8px; border:1px solid var(--raised);
                background:var(--surface); color:var(--text); margin-bottom:10px; }
        /* The status line, as a toast pinned to the foot of the screen - over
           the page, never part of its layout. It used to be a line above the
           tabs: every message pushed the tab bar down (a long one by three
           lines), and one that came while a long list was scrolled was off
           the top of the screen where nobody saw it. It never takes a tap. */
        .msg { position:fixed; left:12px; right:12px; bottom:14px; z-index:5; max-width:560px; margin:0 auto;
               padding:11px 14px; border-radius:10px; background:var(--surface); border:1px solid var(--border);
               box-shadow:0 6px 22px rgba(0,0,0,.3); text-align:center; font-weight:700; font-size:15px;
               pointer-events:none; }
        .msg:empty { display:none; }

        .tabs { display:flex; background:var(--surface); border-bottom:1px solid var(--border);
                overflow-x:auto; position:sticky; top:0; z-index:2; }
        .navbtn { flex:1 0 auto; padding:13px 8px; background:none; border:none; color:var(--muted);
                  font-weight:700; font-size:11px; letter-spacing:.07em; text-transform:uppercase;
                  cursor:pointer; font-family:inherit; border-bottom:2px solid transparent; white-space:nowrap; }
        .navbtn.on { color:var(--primary); border-bottom-color:var(--primary); }

        .row { width:100%; display:flex; align-items:center; justify-content:space-between;
               gap:10px; padding:13px 14px; margin:7px 0; border:1px solid var(--raised);
               border-radius:10px; background:var(--surface); color:var(--text); text-align:left;
               font-family:inherit; cursor:pointer; }
        .row.static { cursor:default; }
        .row:not(.static):active { opacity:.7; }
        .row.on { background:var(--on-tint); border-color:var(--on-edge); }
        .lt { display:flex; flex-direction:column; gap:3px; min-width:0; }
        .nm { font-size:16px; font-weight:700; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
        .cl { font-size:12px; color:var(--muted); letter-spacing:.05em; }
        .rt { display:flex; align-items:center; gap:8px; flex:0 0 auto; }
        .packline { display:flex; align-items:center; justify-content:space-between; gap:10px;
                    margin:-3px 4px 9px; font-size:12px; color:var(--muted); letter-spacing:.05em; }
        .packline select { min-height:40px; max-width:60%; font-size:16px; }

        .chip { flex:0 0 auto; font-size:11px; font-weight:700; letter-spacing:.09em;
                padding:6px 10px; border-radius:20px; background:var(--raised); color:var(--muted);
                border:none; font-family:inherit; cursor:pointer; }
        .row.on .chip { background:var(--primary); color:var(--on-primary); }
        .chip.go { background:var(--primary); color:var(--on-primary); }
        .chip.status-onTrack { background:var(--bad); color:#fff; }
        .chip.status-next { background:var(--primary); color:var(--on-primary); }
        .chip.status-recorded { background:var(--good); color:#0a2e17; }
        /* A result row's winner: a small caption over the name, in plain
           text. It used to be a grey pill like a status chip, which read as
           a button - and with no winner it was an empty pill. */
        .win { display:flex; flex-direction:column; align-items:flex-end; gap:2px; min-width:0; text-align:right; }
        .win .wl { font-size:10px; font-weight:700; letter-spacing:.09em; text-transform:uppercase; color:var(--muted); }
        .win .wn { font-size:14px; font-weight:700; max-width:100%; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }

        .kv { display:flex; justify-content:space-between; align-items:baseline; gap:10px;
              padding:9px 0; border-bottom:1px solid var(--hair); font-size:15px; }
        .kv .lbl { color:var(--muted); font-size:11px; text-transform:uppercase; letter-spacing:.06em; }
        .kv b { font-weight:700; }
        .sub { font-size:12px; color:var(--muted); padding:0 0 9px; border-bottom:1px solid var(--hair); margin-bottom:4px; }
        .banner { margin:10px 0; padding:12px 14px; border-radius:10px; background:var(--on-tint); border:1px solid var(--on-edge); }
        .empty { padding:24px; text-align:center; color:var(--muted); }

        .btn { display:inline-block; padding:13px 16px; margin:4px 6px 4px 0; font-size:15px; font-weight:700;
               border:1px solid var(--border); border-radius:10px; color:var(--text); background:var(--raised);
               cursor:pointer; font-family:inherit; text-align:center; }
        .btn:active { opacity:.7; }
        .btn.small { padding:9px 14px; font-size:13px; margin:4px 6px 4px 0; }
        .btn.danger { background:#7a2233; color:#fff; border-color:transparent; }
        .btn.wide { display:block; width:100%; margin:8px 0; }
        .btn.green,.btn.yellow,.btn.red,.btn.checkered { color:#fff; border-color:transparent; }
        .btn.green { background:#1f9d55; } .btn.yellow { background:#c99700; }
        .btn.red { background:#cc2e4d; } .btn.checkered { background:#4a4a4a; }
        .grid2 { display:grid; grid-template-columns:1fr 1fr; gap:8px; }
        /* The hand-scoring grid (11 Nov 2026, decoder-down mode): one big
           button per car, two to a row, a tap a lap. */
        .handGrid { display:grid; grid-template-columns:1fr 1fr; gap:8px; margin:8px 0; }
        .handCar { min-height:84px; padding:10px 6px; border:0; border-radius:12px; background:#2456c9; color:#fff;
                   font-family:inherit; font-weight:700; cursor:pointer; touch-action:manipulation; }
        .handCar .n { display:block; font-size:16px; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
        .handCar .l { display:block; font-size:30px; margin-top:4px; }
        .handCar.hit { background:#1f9d55; } .handCar.miss { background:#c99700; }

        .rowActions { display:flex; gap:8px; margin-top:10px; flex-wrap:wrap; align-items:center; }
        /* The Program tab's toolbar: the class picker full width on a line of
           its own, and its two buttons sharing the line under it half and
           half, tall enough to hit with a thumb. They used to share one
           wrapping row, and on a phone Bump Ups fell onto a line by itself.
           16px in the picker, because iOS zooms the page into any smaller. */
        .progTools { display:grid; grid-template-columns:1fr 1fr; gap:8px; margin-top:10px; }
        .progTools select { grid-column:1 / -1; width:100%; min-height:44px; font-size:16px; }
        .progTools .btn { width:100%; min-height:44px; margin:0; }
        .detail { margin-top:14px; padding:14px; border:1px solid var(--border); border-radius:10px; background:var(--surface); }
        .detail h3 { margin:0 0 10px; font-size:16px; }
        .detail h4 { margin:14px 0 6px; font-size:11px; text-transform:uppercase; letter-spacing:.06em; color:var(--muted); }

        select { font-family:inherit; font-size:14px; padding:10px; border-radius:8px;
                 border:1px solid var(--raised); background:var(--surface); color:var(--text); }
        label.chk { display:flex; align-items:center; gap:8px; font-size:14px; color:var(--muted); margin:10px 0; }
        </style></head><body data-look="{{look.Fingerprint}}">
        <div class="bar"><h1>{{look.Logo}}MANAGE</h1></div>
        <div class="wrap" style="padding-bottom:0">
          <input class="pin" id="pin" type="password" placeholder="Manager PIN" inputmode="numeric" pattern="[0-9]*" autocomplete="off">
          <div class="msg" id="msg" role="status" aria-live="polite"></div>
        </div>
        <div class="tabs">
          <button class="navbtn on" id="nav-today" data-tab="today">Today</button>
          <button class="navbtn" id="nav-entries" data-tab="entries">Entries</button>
          <button class="navbtn" id="nav-program" data-tab="program">Program</button>
          <button class="navbtn" id="nav-race" data-tab="race">Race</button>
          <button class="navbtn" id="nav-results" data-tab="results">Results</button>
        </div>
        <div class="wrap">
          <div id="tab-today">
            <div id="todayBody"></div>
            <button class="btn wide" id="btnNewDay">New Race Day…</button>
            <button class="btn wide" id="btnBuildQualifying">Build Qualifying</button>
            <div class="sub" id="undoList">Nothing to undo.</div>
          </div>

          <div id="tab-entries" style="display:none">
            <input class="find" id="entrySearch" placeholder="Find a driver" autocomplete="off">
            <div id="entryList"></div>
            <button class="btn wide" id="btnAddDriver">Add Driver…</button>
          </div>

          <div id="tab-program" style="display:none">
            <div class="progTools">
              <select id="selClass"></select>
              <button class="btn small" id="btnSeedMains">Seed Mains</button>
              <button class="btn small" id="btnBumpUps">Bump Ups</button>
            </div>
            <div id="programList"></div>
            <div id="heatDetail" class="detail" style="display:none"></div>
          </div>

          <div id="tab-race" style="display:none">
            <div class="kv"><span class="lbl">State</span><b id="raceState">-</b></div>
            <button class="btn wide" id="btnStartNext">Start Next</button>
            <button class="btn wide" id="btnFlag-stage">STAGE</button>
            <button class="btn wide" id="btnFlag-countdown">COUNTDOWN</button>
            <button class="btn wide green" id="btnFlag-green">GREEN - START</button>
            <div class="grid2">
              <button class="btn yellow" id="btnFlag-yellow">YELLOW</button>
              <button class="btn red" id="btnFlag-red">RED</button>
            </div>
            <button class="btn wide checkered" id="btnFlag-checkered">CHECKERED</button>
            <button class="btn wide" id="btnReset">RESET</button>
            <div id="handBox" style="display:none">
              <div class="kv"><span class="lbl">Decoder down?</span><b id="handState">-</b></div>
              <button class="btn wide red" id="btnHandOn">SCORE BY HAND</button>
              <div id="handGrid" class="handGrid"></div>
              <div class="grid2" id="handTools" style="display:none">
                <button class="btn" id="btnHandUndo">Undo last tap</button>
                <button class="btn" id="btnHandOff">Stop hand scoring</button>
              </div>
              <div id="handAddBox" style="display:none">
                <select id="handAddPick"></select>
                <button class="btn wide" id="btnHandAdd">Add this car</button>
              </div>
            </div>
          </div>

          <div id="tab-results" style="display:none">
            <label class="chk"><input type="checkbox" id="resultsTodayOnly" checked> Today's races only</label>
            <div id="resultsList"></div>
            <div id="resultDetail" class="detail" style="display:none"></div>
          </div>
        </div>
        {{HeatCallerMark.PageFooterHtml}}
        <script>
        function esc(v){ return String(v==null?'':v).replace(/[&<>"']/g, function(c){
          return {'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]; }); }
        var pinBox = document.getElementById('pin');
        try { pinBox.value = localStorage.getItem('mzrd_manage_pin') || ''; } catch(e) {}
        // Whether the laptop last turned the PIN down as wrong, so the line
        // goes on saying so once the box has been emptied - see sayFailure.
        var pinWasWrong = false;
        // Tried as soon as it has been typed (the box loses the cursor, or
        // Enter), rather than whenever the next poll came round. After Enter
        // the cursor is let go of too, which puts the keyboard away and lets
        // the tab fill in - neither happens while the box has it.
        pinBox.addEventListener('change', function(){
          if (document.activeElement === pinBox) { pinBox.blur(); }
          pinWasWrong = false;
          try { localStorage.setItem('mzrd_manage_pin', pinBox.value); } catch(e) {}
          loadHello().then(function(){ refreshActive(); });
        });
        // Empties the box and the copy this phone keeps. For a PIN the laptop
        // says is wrong, and for a manager the laptop has switched off: the
        // PIN is no use either way. A wrong one used to stay in the box, in
        // clear, and go out again with every poll - each one a wrong guess
        // to the laptop - until this phone had locked itself out.
        function forgetPin(){
          pinBox.value = '';
          try { localStorage.removeItem('mzrd_manage_pin'); } catch(e) {}
        }
        var msgBox = document.getElementById('msg');
        var msgTimer = null;
        // What the status line is showing: '' (nothing); 'done', a success,
        // which goes by itself after four seconds; 'error', something the
        // laptop turned down, which stays until the next action; or 'gate',
        // the laptop not reached at all (the PIN, the connection), which
        // stays while that lasts and goes as soon as an answer gets through.
        // A tab change clears any of them. The line used to keep whatever
        // it was last given for ever: a green "Checked in." still there on
        // Program and Results, and "Enter the manager PIN." still showing
        // after the PIN had been entered and the page had filled in.
        var msgKind = '';
        function say(text, good, kind){
          clearTimeout(msgTimer);
          msgTimer = null;
          msgBox.textContent = text || '';
          msgBox.style.color = good ? 'var(--good)' : 'var(--bad)';
          msgKind = text ? (kind || (good ? 'done' : 'error')) : '';
          if (text && good) { msgTimer = setTimeout(function(){ say(''); }, 4000); }
        }
        // A failed answer. Anything but a 200 is the laptop not reached
        // (a PIN, the connection, the laptop starting up); a 200 that says
        // no is the laptop turning the request down. So is a Race-tab flag
        // answered "NOT sent" (d.notSent - a 503 or 429 from the flag gate):
        // as a 'gate' message the next poll's good answer wiped it within
        // four seconds, and the marshal never saw that the flag had not gone.
        function sayFailure(d, fallback){
          var text = d.error || fallback || 'Failed';
          if (d.needPin && pinWasWrong) { text = 'Wrong PIN. Enter the manager PIN again.'; }
          say(text, false, (d._status === 200 || d.notSent) ? 'error' : 'gate');
        }
        // How long a read that refreshes the page is waited for: past the ten
        // seconds the laptop takes to say it couldn't get to a request
        // (RaceDayService.AnswerTimeout).
        var READ_WAIT = 15000;
        // waitMs gives up on the request after that long - for those reads
        // only. Never for a change: one can take over a minute on the laptop,
        // and "Connection lost" while it went through would invite a second go.
        function call(op, args, confirmToken, waitMs){
          var body = { op: op, args: args || {}, confirm: confirmToken || null };
          // The PIN as it was sent: an answer about it is only acted on while
          // the box still holds it, never over a PIN typed in since.
          var sentPin = pinBox.value;
          var stop = new AbortController(), timer = waitMs ? setTimeout(function(){ stop.abort(); }, waitMs) : 0;
          return fetch('/api/manage', { method: 'POST', headers: { 'X-HeatCaller': '1', 'X-Pin': sentPin, 'Content-Type': 'application/json' }, body: JSON.stringify(body), signal: stop.signal })
            .then(function(r){ return r.json().then(function(d){ d._status = r.status; return d; }); })
            .catch(function(){ return { ok: false, error: 'Connection lost' }; })
            .then(function(d){ clearTimeout(timer); checkGate(d, sentPin); return d; });
        }
        function checkGate(d, sentPin){
          if (d._status === 200) {
            if (msgKind === 'gate') { say(''); }
            return;
          }
          // A 403 that is not "enter the PIN": the PIN was wrong (d.pin), or
          // the laptop has no usable manager PIN - the manager is switched
          // off there. See forgetPin.
          if (d._status === 403 && !d.needPin && sentPin !== '' && pinBox.value === sentPin) {
            forgetPin();
            pinWasWrong = !!d.pin;
          }
        }
        // The shared two-step confirm flow every Change/RaceControl op uses (see
        // raceday-protocol.md section 3): call once, and if the laptop asks a
        // question, show it with confirm() and call again with the token it gave.
        // A transport never needs to know in advance which ops ask - and args is
        // reused untouched on the second call, since the laptop binds the token to
        // the exact arguments it was asked about.
        function doOp(op, args, onDone){
          // A new action: whatever the line said about the last one is over.
          say('');
          call(op, args).then(function(d){ handleOpResult(op, args, d, onDone); });
        }
        function handleOpResult(op, args, d, onDone){
          if (d.needsConfirm) {
            if (confirm(d.message || 'Are you sure?')) {
              call(op, args, d.confirmToken).then(function(d2){ finishOp(d2, onDone); });
            }
            return;
          }
          finishOp(d, onDone);
        }
        function finishOp(d, onDone){
          if (!d.ok) { sayFailure(d); return; }
          say(d.message || 'Done', true);
          if (onDone) { onDone(d); }
        }
        function fieldBusy(){
          var a = document.activeElement;
          return !!(a && /^(INPUT|TEXTAREA|SELECT)$/.test(a.tagName));
        }

        // --- Tabs --------------------------------------------------------------
        var TABS = ['today', 'entries', 'program', 'race', 'results'];
        var active = 'today';
        var caps = { raceControl: true, allowResultEditing: false };
        function showTab(name){
          active = name;
          say('');
          // A box still being typed in on a tab that is about to be hidden.
          // Some phones (Safari) leave it focused when a tab button is
          // tapped, and refreshActive - here and on every poll - took that
          // for typing and never loaded the tab just opened.
          var typing = document.activeElement;
          TABS.forEach(function(t){
            var page = document.getElementById('tab-' + t);
            var nav = document.getElementById('nav-' + t);
            if (page && t !== name && typing && typing.blur && page.contains(typing)) { typing.blur(); }
            if (page) { page.style.display = (t === name) ? 'block' : 'none'; }
            if (nav) { nav.className = 'navbtn' + (t === name ? ' on' : ''); }
          });
          refreshActive();
        }
        function refreshActive(){
          if (fieldBusy()) { return; }
          if (active === 'today') { return refreshToday(); }
          else if (active === 'entries') { return refreshEntries(); }
          else if (active === 'program') { return refreshProgram(); }
          else if (active === 'race') { return refreshRace(); }
          else if (active === 'results') { return refreshResults(); }
        }
        document.querySelectorAll('.navbtn').forEach(function(btn){
          btn.addEventListener('click', function(){ showTab(btn.getAttribute('data-tab')); });
        });

        function loadHello(){
          return call('hello', {}, null, READ_WAIT).then(function(d){
            if (!d.ok) { sayFailure(d, 'Could not reach the laptop'); return d; }
            caps.raceControl = !!d.data.raceControl;
            caps.allowResultEditing = !!d.data.allowResultEditing;
            var navRace = document.getElementById('nav-race');
            if (navRace) { navRace.style.display = caps.raceControl ? '' : 'none'; }
            if (!caps.raceControl && active === 'race') { showTab('today'); }
            // Whether a given RESULT can be corrected is per-session (a demo or
            // practice never can) and is decided by results.get's own canEdit -
            // see renderResultDetail. caps.allowResultEditing is only the club-wide
            // switch, kept here so a future tab can read it without another round
            // trip.
            return d;
          });
        }

        // --- Today ---------------------------------------------------------------
        // Shape (RaceDayOpsToday.TodaySummary): { raceDay, classes:[{name,drivers,
        // checkedIn}], counts:{drivers,checkedIn,rounds,recorded}, race:{state,flag,
        // ...}, nextStep:{headline,detail,...}, nextRound, runSheetNext, undo,
        // allowResultEditing, busy }.
        function refreshToday(){
          return call('today.summary', {}, null, READ_WAIT).then(function(d){
            if (!d.ok) { sayFailure(d); return; }
            renderToday(d.data);
          });
        }
        function renderToday(d){
          var box = document.getElementById('todayBody');
          var day = d.raceDay;
          var rows = [];

          rows.push('<div class="kv"><span class="lbl">Race day</span><b>' + esc(day ? day.name : 'None open') + '</b></div>');
          rows.push('<div class="kv"><span class="lbl">Classes racing</span><b>'
            + esc(((day && day.classNames) || []).join(', ') || 'None') + '</b></div>');

          var checkedIn = 0, entered = 0, perClass = [];
          // Number() and esc() on counts too, as the relay's copy of this
          // page does: a string where a number was expected would otherwise
          // be markup, and += with one in it builds a string, not a sum.
          (d.classes || []).forEach(function(c){
            checkedIn += Number(c.checkedIn) || 0;
            entered += Number(c.drivers) || 0;
            perClass.push(c.name + ' ' + c.checkedIn + '/' + c.drivers);
          });
          rows.push('<div class="kv"><span class="lbl">Checked in</span><b>' + esc(checkedIn) + ' / ' + esc(entered) + '</b></div>');
          if (perClass.length > 1) {
            rows.push('<div class="sub">' + esc(perClass.join(', ')) + '</div>');
          }

          var counts = d.counts || {};
          rows.push('<div class="kv"><span class="lbl">Rounds recorded</span><b>' + esc(counts.recorded || 0) + ' / ' + esc(counts.rounds || 0) + '</b></div>');
          rows.push('<div class="kv"><span class="lbl">Laptop</span><b>' + (d.busy ? 'Busy with a question' : 'Ready') + '</b></div>');

          if (d.nextStep && (d.nextStep.headline || d.nextStep.detail)) {
            rows.push('<div class="banner"><b>' + esc(d.nextStep.headline || '') + '</b>'
              + (d.nextStep.detail ? '<br>' + esc(d.nextStep.detail) : '') + '</div>');
          }

          box.innerHTML = rows.join('');

          var undoBox = document.getElementById('undoList');
          var pending = d.undo || [];
          undoBox.textContent = pending.length ? ('Undo stack (on the laptop only): ' + pending.join(' • ')) : 'Nothing to undo.';
        }
        function newDay(){
          var name = prompt('Name for the new race day (blank = today\'s date):', '');
          if (name === null) { return; }
          doOp('day.create', { name: name }, refreshToday);
        }
        document.getElementById('btnNewDay').addEventListener('click', newDay);
        document.getElementById('btnBuildQualifying').addEventListener('click', function(){
          doOp('program.buildQualifying', {}, function(){ refreshToday(); if (active === 'program') { refreshProgram(); } });
        });

        // --- Entries ---------------------------------------------------------------
        var entriesData = [];
        function refreshEntries(){
          var q = document.getElementById('entrySearch').value.trim();
          return call('drivers.search', { query: q, limit: 200 }, null, READ_WAIT).then(function(d){
            if (!d.ok) { sayFailure(d); return; }
            entriesData = d.data.drivers || [];
            renderEntries();
          });
        }
        function renderEntries(){
          var list = document.getElementById('entryList');
          list.innerHTML = '';
          if (!entriesData.length) {
            list.innerHTML = '<div class="empty">No drivers match.</div>';
            return;
          }
          entriesData.forEach(function(row){
            var el = document.createElement('button');
            el.className = 'row' + (row.checkedIn ? ' on' : '');
            el.innerHTML =
              '<span class="lt"><span class="nm">' + esc(row.name) + '</span>' +
              '<span class="cl">' + esc(row.className || 'No class') + (row.car ? ' • ' + esc(row.car) : '') + '</span></span>' +
              '<span class="chip">' + (row.checkedIn ? 'HERE' : 'TAP') + '</span>';
            el.addEventListener('click', function(){ toggleCheckIn(row); });
            list.appendChild(el);
            addPackLine(list, row);
          });
        }
        // The pack in the driver's car - what each race they run is recorded
        // on. Only for a driver with packs to choose from (theirs or the
        // club's): driver.setPack, as Use This One on Driver Hub does.
        function addPackLine(list, row){
          var packs = row.packs || [];
          if (!packs.length) { return; }
          var line = document.createElement('div');
          line.className = 'packline';
          var caption = document.createElement('span');
          caption.textContent = 'Pack in the car';
          var sel = document.createElement('select');
          var opts = ['<option value="">None</option>'];
          packs.forEach(function(p){
            opts.push('<option value="' + esc(p.id) + '"' + (p.id === row.packId ? ' selected' : '') + '>'
              + esc(p.label) + (p.club ? ' (club)' : '') + '</option>');
          });
          sel.innerHTML = opts.join('');
          sel.value = row.packId || '';
          sel.addEventListener('change', function(){
            // doOp, less its confirm (this op never asks), so that a refusal
            // puts the list back on the pack that is really in the car.
            var args = { driverId: row.id, packId: sel.value };
            say('');
            call('driver.setPack', args).then(function(d){
              handleOpResult('driver.setPack', args, d, refreshEntries);
              if (!d.ok) { sel.value = row.packId || ''; }
            });
          });
          line.appendChild(caption);
          line.appendChild(sel);
          list.appendChild(line);
        }
        function toggleCheckIn(row){
          doOp('checkin.set', { driverId: row.id, checkedIn: !row.checkedIn }, refreshEntries);
        }
        document.getElementById('entrySearch').addEventListener('input', refreshEntries);
        document.getElementById('btnAddDriver').addEventListener('click', function(){
          var transponder = prompt('Transponder number:');
          if (!transponder) { return; }
          var name = prompt('Driver name (optional):', '') || '';
          var className = prompt('Class (optional):', '') || '';
          doOp('driver.add', { transponder: transponder, name: name, className: className }, refreshEntries);
        });

        // --- Program -----------------------------------------------------------------
        // Shape (RaceDayOpsProgram): program.list -> {classes:[string], rounds:[
        // RoundRow]}; RoundRow has {id,label,className,drivers,status}. program.heat
        // -> {round: RoundRow, locked, drivers:[in-heat], available:[not yet in]}.
        var programRounds = [];
        var programClasses = [];
        function refreshProgram(){
          return call('program.list', {}, null, READ_WAIT).then(function(d){
            if (!d.ok) { sayFailure(d); return; }
            programRounds = d.data.rounds || [];
            programClasses = d.data.classes || [];
            renderClassPicker();
            renderProgram();
          });
        }
        function renderClassPicker(){
          var sel = document.getElementById('selClass');
          var current = sel.value;
          sel.innerHTML = '';
          programClasses.forEach(function(name){
            var opt = document.createElement('option');
            opt.value = name; opt.textContent = name;
            sel.appendChild(opt);
          });
          if (programClasses.indexOf(current) >= 0) { sel.value = current; }
        }
        function statusWord(r){
          if (r.status === 'onTrack') { return 'ON TRACK'; }
          if (r.status === 'next') { return 'NEXT'; }
          if (r.status === 'recorded') { return 'DONE'; }
          return 'SCHEDULED';
        }
        function renderProgram(){
          var list = document.getElementById('programList');
          list.innerHTML = '';
          if (!programRounds.length) {
            list.innerHTML = '<div class="empty">Nothing on the program yet.</div>';
            return;
          }
          programRounds.forEach(function(r){
            var el = document.createElement('div');
            el.className = 'row roundRow';

            var left = document.createElement('span'); left.className = 'lt';
            var nm = document.createElement('span'); nm.className = 'nm'; nm.textContent = r.label;
            var cl = document.createElement('span'); cl.className = 'cl';
            cl.textContent = r.className + ' • ' + r.drivers + ' driver' + (r.drivers === 1 ? '' : 's');
            left.appendChild(nm); left.appendChild(cl);
            el.appendChild(left);

            var right = document.createElement('span'); right.className = 'rt';

            if (caps.raceControl && (r.status === 'scheduled' || r.status === 'next')) {
              var startBtn = document.createElement('button');
              startBtn.className = 'chip go'; startBtn.textContent = 'START';
              startBtn.addEventListener('click', function(ev){
                ev.stopPropagation();
                doOp('race.startRound', { roundId: r.id }, function(){
                  refreshProgram();
                  if (active === 'race') { refreshRace(); }
                });
              });
              right.appendChild(startBtn);
            }

            var chip = document.createElement('span');
            chip.className = 'chip status-' + r.status;
            chip.textContent = statusWord(r);
            right.appendChild(chip);

            el.appendChild(right);
            el.addEventListener('click', function(){ openHeat(r.id); });
            list.appendChild(el);
          });
        }
        function openHeat(roundId){
          call('program.heat', { roundId: roundId }).then(function(d){
            if (!d.ok) { sayFailure(d); return; }
            renderHeat(d.data);
          });
        }
        function driverLine(entry, extra){
          var row = document.createElement('div'); row.className = 'row static';
          var left = document.createElement('span'); left.className = 'lt';
          var nm = document.createElement('span'); nm.className = 'nm'; nm.textContent = entry.name;
          var cl = document.createElement('span'); cl.className = 'cl';
          cl.textContent = entry.checkedIn ? 'checked in' : 'not checked in';
          left.appendChild(nm); left.appendChild(cl);
          row.appendChild(left);
          if (extra) { row.appendChild(extra); }
          return row;
        }
        function renderHeat(d){
          var box = document.getElementById('heatDetail');
          box.innerHTML = '';

          var h3 = document.createElement('h3');
          h3.textContent = d.round.label + ' — ' + d.round.className;
          box.appendChild(h3);

          if (d.locked) {
            var lockedNote = document.createElement('div');
            lockedNote.className = 'sub';
            lockedNote.textContent = 'This round has been run, so its drivers are locked.';
            box.appendChild(lockedNote);
          }

          (d.drivers || []).forEach(function(entry){
            var btn = null;
            if (!d.locked) {
              btn = document.createElement('button');
              btn.className = 'chip'; btn.textContent = 'Remove';
              btn.addEventListener('click', function(){
                doOp('program.moveDriver', { driverId: entry.id, fromRoundId: d.round.id },
                  function(){ openHeat(d.round.id); refreshProgram(); });
              });
            }
            box.appendChild(driverLine(entry, btn));
          });

          if (!(d.drivers || []).length) {
            var noneRow = document.createElement('div'); noneRow.className = 'empty';
            noneRow.textContent = 'Nobody is in this heat yet.';
            box.appendChild(noneRow);
          }

          if (!d.locked && (d.available || []).length) {
            var h4 = document.createElement('h4'); h4.textContent = 'Add to this heat';
            box.appendChild(h4);

            d.available.forEach(function(entry){
              var btn = document.createElement('button');
              btn.className = 'chip go'; btn.textContent = 'Add';
              btn.addEventListener('click', function(){
                doOp('program.moveDriver', { driverId: entry.id, toRoundId: d.round.id },
                  function(){ openHeat(d.round.id); refreshProgram(); });
              });
              box.appendChild(driverLine(entry, btn));
            });
          }

          var actions = document.createElement('div'); actions.className = 'rowActions';

          var btnDelete = document.createElement('button');
          btnDelete.className = 'btn small danger'; btnDelete.textContent = 'Delete round';
          btnDelete.addEventListener('click', function(){ deleteRound(d.round.id); });
          actions.appendChild(btnDelete);

          var btnReorder = document.createElement('button');
          btnReorder.className = 'btn small'; btnReorder.textContent = 'Reorder…';
          btnReorder.addEventListener('click', function(){ showReorderPicker(d.round.id); });
          actions.appendChild(btnReorder);

          box.appendChild(actions);
          box.style.display = 'block';
        }
        function deleteRound(roundId){
          doOp('program.deleteRound', { roundId: roundId }, function(){
            document.getElementById('heatDetail').style.display = 'none';
            refreshProgram();
          });
        }
        function showReorderPicker(roundId){
          var round = programRounds.find(function(r){ return r.id === roundId; });
          if (!round) { return; }

          var others = programRounds.filter(function(r){ return r.className === round.className && r.id !== roundId; });

          var wrap = document.createElement('div'); wrap.className = 'rowActions';
          var sel = document.createElement('select');

          var optEnd = document.createElement('option');
          optEnd.value = ''; optEnd.textContent = 'End of the program';
          sel.appendChild(optEnd);

          others.forEach(function(r){
            var opt = document.createElement('option');
            opt.value = r.id; opt.textContent = 'Before ' + r.label;
            sel.appendChild(opt);
          });

          var go = document.createElement('button');
          go.className = 'btn small'; go.textContent = 'Move here';
          go.addEventListener('click', function(){
            doOp('program.moveRound', { roundId: roundId, beforeRoundId: sel.value || null }, function(){
              document.getElementById('heatDetail').style.display = 'none';
              refreshProgram();
            });
          });

          wrap.appendChild(sel);
          wrap.appendChild(go);
          document.getElementById('heatDetail').appendChild(wrap);
        }
        document.getElementById('btnSeedMains').addEventListener('click', function(){
          var className = document.getElementById('selClass').value;
          if (!className) { say('No class to seed mains for', false); return; }
          doOp('program.seedMains', { className: className }, refreshProgram);
        });
        document.getElementById('btnBumpUps').addEventListener('click', function(){
          var className = document.getElementById('selClass').value;
          if (!className) { say('No class to bump up', false); return; }
          doOp('program.bumpUps', { className: className }, refreshProgram);
        });

        // --- Race (Wi-Fi only) ----------------------------------------------------
        // today.summary's race block: {state, flag, raceGeneration, practice,
        // demo, roundId, roundLabel, className} - there is no separate "race
        // state" op.
        // The race last shown here, sent with every flag: a stage or countdown
        // that would abandon a running race is only taken as about THAT race,
        // and the laptop says to look again if another has taken its place.
        var shownRaceGeneration = null;
        function refreshRace(){
          return call('today.summary', {}, null, READ_WAIT).then(function(d){
            if (!d.ok) { return; }
            var race = d.data.race || {};
            shownRaceGeneration = typeof race.raceGeneration === 'number' ? race.raceGeneration : null;
            var label = (race.state || 'idle').toUpperCase() + (race.flag && race.flag !== 'none' ? ' – ' + race.flag.toUpperCase() : '');
            if (race.roundLabel) { label += '  (' + race.roundLabel + (race.className ? ', ' + race.className : '') + ')'; }
            if (d.data.busy) { label += '  • laptop busy'; }
            document.getElementById('raceState').textContent = label;
          }).then(function(){ return refreshHand(); });
        }
        function flag(name){
          var args = { flag: name };
          if (shownRaceGeneration !== null) { args.raceGeneration = shownRaceGeneration; }
          doOp('race.flag', args, refreshRace);
        }
        document.getElementById('btnStartNext').addEventListener('click', function(){
          doOp('race.startNext', {}, refreshRace);
        });
        ['stage', 'countdown', 'green', 'yellow', 'red', 'checkered'].forEach(function(name){
          var btn = document.getElementById('btnFlag-' + name);
          if (btn) { btn.addEventListener('click', function(){ flag(name); }); }
        });
        document.getElementById('btnReset').addEventListener('click', function(){
          if (confirm('Reset the race? The board is cleared.')) { flag('reset'); }
        });

        // --- Scoring by hand (Wi-Fi only, 11 Nov 2026) ---------------------------
        // race.handCars -> {on, offer, racing, cars:[{id,name,laps,lapsText}]};
        // race.handLap {driverId, delta} -> {id, laps, lapsText}. Shown while a
        // race runs; the grid only while hand scoring is on. The cars come in
        // an order that never changes, so a button never moves under a thumb.
        var handTaps = [];
        var handShownKey = '';
        var handRace = null;
        function refreshHand(){
          return call('race.handCars', {}, null, READ_WAIT).then(function(d){
            var box = document.getElementById('handBox');
            // Undo last tap only ever takes back a tap from this race while
            // hand scoring is on: the last race's taps (or ones from before it
            // was switched off) belong to other laps (bug hunt 18).
            if (d.ok && d.data && (!d.data.racing || !d.data.on || d.data.raceGeneration !== handRace)) { handTaps = []; }
            if (d.ok && d.data) { handRace = d.data.raceGeneration; }
            if (!d.ok || !d.data || !d.data.racing) { box.style.display = 'none'; return; }
            var data = d.data;
            box.style.display = 'block';
            document.getElementById('handState').textContent = data.on ? 'Scoring by hand' : (data.offer ? 'Laps are not being counted' : 'Decoder counting');
            document.getElementById('btnHandOn').style.display = data.on ? 'none' : 'block';
            document.getElementById('handTools').style.display = data.on ? 'grid' : 'none';
            var grid = document.getElementById('handGrid');
            // A car the decoder never saw (11 Nov 2026): this heat's roster
            // first, then every known transponder - race.handAdd.
            var addable = data.on ? (data.addable || []) : [];
            document.getElementById('handAddBox').style.display = addable.length ? 'block' : 'none';
            var pick = document.getElementById('handAddPick');
            var pickKey = addable.map(function(a){ return a.id; }).join('|');
            if (pick.getAttribute('data-key') !== pickKey) {
              var was = pick.value;
              pick.innerHTML = '<option value="">Add a car that never crossed the line...</option>' + addable.map(function(a){
                return '<option value="' + esc(a.id) + '">' + esc(a.name) + (a.onRoster ? ' (in this heat)' : '') + '</option>';
              }).join('');
              pick.value = addable.some(function(a){ return a.id === was; }) ? was : '';
              pick.setAttribute('data-key', pickKey);
            }
            if (!data.on) { grid.innerHTML = ''; handShownKey = ''; return; }
            var key = (data.cars || []).map(function(c){ return c.id; }).join('|');
            if (key !== handShownKey) {
              grid.innerHTML = '';
              (data.cars || []).forEach(function(c){
                var b = document.createElement('button');
                b.className = 'handCar';
                b.id = 'hand-' + c.id;
                b.innerHTML = '<span class="n">' + esc(c.name) + '</span><span class="l">' + esc(c.lapsText) + '</span>';
                b.addEventListener('click', function(){ handLap(c.id, 1); });
                grid.appendChild(b);
              });
              if (!(data.cars || []).length) { grid.innerHTML = '<div class="empty">No car is on the board yet.</div>'; }
              handShownKey = key;
            } else {
              (data.cars || []).forEach(function(c){
                var b = document.getElementById('hand-' + c.id);
                if (b) { b.querySelector('.l').textContent = c.lapsText; }
              });
            }
          });
        }
        function handLap(id, delta, onAnswer){
          var b = document.getElementById('hand-' + id);
          call('race.handLap', { driverId: id, delta: delta }).then(function(d){
            if (onAnswer) { onAnswer(d); }
            if (!d.ok) {
              sayFailure(d);
              if (b) { b.className = 'handCar miss'; setTimeout(function(){ b.className = 'handCar'; }, 400); }
              return;
            }
            if (delta > 0) { handTaps.push(id); }
            if (b) {
              b.querySelector('.l').textContent = d.data.lapsText;
              b.className = 'handCar hit';
              setTimeout(function(){ b.className = 'handCar'; }, 300);
            }
          });
        }
        document.getElementById('btnHandOn').addEventListener('click', function(){
          doOp('race.handScoring', { on: true }, function(){ handTaps = []; refreshHand(); });
        });
        document.getElementById('btnHandOff').addEventListener('click', function(){
          if (confirm('Stop scoring by hand? Laps are counted from the loop again. The laps counted by hand stay.')) {
            doOp('race.handScoring', { on: false }, refreshHand);
          }
        });
        document.getElementById('btnHandAdd').addEventListener('click', function(){
          var id = document.getElementById('handAddPick').value;
          if (!id) { say('Pick the car to add first.'); return; }
          doOp('race.handAdd', { driverId: id }, refreshHand);
        });
        // WHY (23 Nov 2026, bug hunt 24): Undo used to pop the tap before the
        // laptop had answered, and nothing put it back when the -1 was never
        // run - the laptop too busy to get to it in ten seconds, or the PIN
        // turned away - so pressing Undo again, as the message says, took a
        // lap off the car tapped BEFORE it, and the mis-tap stayed. Now the
        // tap is only looked at, and taken off the list once the laptop has
        // taken the lap back - or refused it for good, or the connection
        // went mid-way and it may have landed. One undo at a time, so a
        // double press does not send two -1s for the same car.
        var handUndoBusy = false;
        // Whether a failed -1 was certainly never run on the laptop: an
        // answer that was not a 200 (the PIN gate, the laptop not ready,
        // a body too big - all turned away before anything runs), one the
        // laptop marks notRun, or its own words for a request it withdrew
        // or never reached ("... - nothing was changed.", "closing or still
        // starting"). A refusal from the op itself (that car isn't on the
        // board, no lap by hand to take back) drops the tap: kept, it would
        // stand in front of every earlier one.
        function handUndoNotRun(d){
          if (!d || d.ok) { return false; }
          if (d.notRun === true) { return true; }
          if (typeof d._status === 'number' && d._status !== 200) { return true; }
          return /nothing was changed|is closing|still starting/i.test(String(d.error || ''));
        }
        document.getElementById('btnHandUndo').addEventListener('click', function(){
          if (handUndoBusy || !handTaps.length) { return; }
          var taps = handTaps, at = taps.length - 1, id = taps[at];
          handUndoBusy = true;
          handLap(id, -1, function(d){
            handUndoBusy = false;
            // The same list and the same tap still there: refreshHand starts
            // a new list for another race, and a tap made meanwhile goes on
            // the end, after this one.
            if (!handUndoNotRun(d) && taps === handTaps && taps[at] === id) { taps.splice(at, 1); }
          });
        });

        // --- Results -----------------------------------------------------------------
        // results.list -> {sessions:[SessionRow]}; SessionRow has {id,label,
        // roundLabel,className,corrected,winner}. results.get -> {results:[ResultRow],
        // canEdit}; ResultRow has {position,id,name,laps,outcome,addedLaps}.
        var resultsData = [];
        function refreshResults(){
          var todayOnly = document.getElementById('resultsTodayOnly').checked;
          return call('results.list', { todayOnly: todayOnly, limit: 50 }, null, READ_WAIT).then(function(d){
            if (!d.ok) { sayFailure(d); return; }
            resultsData = d.data.sessions || [];
            renderResults();
          });
        }
        function renderResults(){
          var list = document.getElementById('resultsList');
          list.innerHTML = '';
          if (!resultsData.length) {
            list.innerHTML = '<div class="empty">No results yet.</div>';
            return;
          }
          resultsData.forEach(function(s){
            var el = document.createElement('button');
            el.className = 'row';
            el.innerHTML =
              '<span class="lt"><span class="nm">' + esc(s.label || s.roundLabel || 'Race') + '</span>' +
              '<span class="cl">' + esc(s.className || '') + (s.corrected ? ' • corrected' : '') + '</span></span>' +
              (s.winner ? '<span class="win"><span class="wl">Winner</span><span class="wn">' + esc(s.winner) + '</span></span>' : '');
            el.addEventListener('click', function(){ openResult(s.id); });
            list.appendChild(el);
          });
        }
        var currentResult = null;
        function openResult(sessionId){
          call('results.get', { sessionId: sessionId }).then(function(d){
            if (!d.ok) { sayFailure(d); return; }
            currentResult = { id: sessionId, canEdit: d.data.canEdit, rows: d.data.results };
            renderResultDetail(d.data);
          });
        }
        function renderResultDetail(d){
          var box = document.getElementById('resultDetail');
          box.innerHTML = '';

          var h3 = document.createElement('h3'); h3.textContent = 'Result';
          box.appendChild(h3);

          (d.results || []).forEach(function(r){
            var row = document.createElement('div'); row.className = 'kv';
            var left = document.createElement('span');
            left.textContent = 'P' + r.position + ' ' + r.name;
            var right = document.createElement('b');
            right.textContent = r.laps + ' laps' + (r.outcome ? ' • ' + r.outcome : '');
            row.appendChild(left); row.appendChild(right);
            box.appendChild(row);
          });

          var actions = document.createElement('div'); actions.className = 'rowActions';

          var btnPublish = document.createElement('button');
          btnPublish.className = 'btn small'; btnPublish.textContent = 'Publish again';
          btnPublish.addEventListener('click', publishResult);
          actions.appendChild(btnPublish);

          if (d.canEdit) {
            var btnEdit = document.createElement('button');
            btnEdit.className = 'btn small'; btnEdit.textContent = 'Edit result…';
            btnEdit.addEventListener('click', openEditResult);
            actions.appendChild(btnEdit);
          }

          box.appendChild(actions);
          box.style.display = 'block';
        }
        function publishResult(){
          if (!currentResult) { return; }
          doOp('results.publish', { sessionId: currentResult.id });
        }
        function openEditResult(){
          if (!currentResult) { return; }
          var reason = prompt('Reason for the correction (required):', '');
          if (!reason) { return; }
          var changes = [];
          for (var i = 0; i < currentResult.rows.length; i++) {
            var r = currentResult.rows[i];
            // A total, as the laptop takes it (ResultAdjust). This used to
            // call 0 no change, and a 1 typed for one more lap was read as
            // the one lap the driver already had.
            //
            // A whole number only, asked again until it is one: parseInt read
            // "two" or a slip of the thumb as 0 and quietly took every added
            // lap away. Negative is allowed - laps taken off.
            var addedLaps = null;
            for (;;) {
              var typed = prompt('Total laps added for ' + r.name + ' (now ' + (r.addedLaps || 0) + '; 0 = none):', r.addedLaps || 0);
              if (typed === null) { return; }
              if (/^\s*-?[0-9]{1,4}\s*$/.test(typed)) { addedLaps = parseInt(typed, 10); break; }
              alert('"' + typed + '" is not a whole number of laps. Type a number such as 0, 1 or -1.');
            }
            var outcome = prompt('Outcome for ' + r.name + ' (blank = finished, or DNF / DQ):', r.outcome || '');
            if (outcome === null) { return; }
            // Only the rows that changed, so a row nobody touched is never
            // sent back as an edit of itself.
            if (addedLaps === (r.addedLaps || 0) && (outcome || '') === (r.outcome || '')) { continue; }
            changes.push({ driverId: r.id, addedLaps: addedLaps, outcome: outcome || '' });
          }
          if (changes.length === 0) { alert('Nothing was changed.'); return; }
          doOp('result.adjust', { sessionId: currentResult.id, reason: reason, changes: changes },
            function(){ openResult(currentResult.id); refreshResults(); });
        }
        document.getElementById('resultsTodayOnly').addEventListener('change', refreshResults);

        // --- Boot ------------------------------------------------------------------
        loadHello().then(function(){ refreshActive(); });
        // Never while the PIN box has the cursor: a half-typed PIN used to go
        // to the laptop with the next poll, and each was counted there as a
        // wrong guess. Hello first and the tab after it, as at the start, so
        // a PIN turned down by the one is not sent again by the other.
        //
        // And one poll at a time. A new one every four seconds whether or not
        // the last had come back piled up on weak Wi-Fi, used up the phone's
        // connections to the laptop, and a Race-tab flag then waited behind
        // them. A poll's reads give up after READ_WAIT, so a hung one holds
        // the next back only that long.
        var polling = false;
        setInterval(function(){
          if (document.activeElement === pinBox || polling) { return; }
          polling = true;
          loadHello().then(function(){ return refreshActive(); })
            .then(function(){ polling = false; }, function(){ polling = false; });
        }, 4000);
        function lookBusy(){
          return fieldBusy()
            || document.getElementById('heatDetail').style.display === 'block'
            || document.getElementById('resultDetail').style.display === 'block';
        }
        </script><script>{{LookWatchScript}}</script></body></html>
        """;
    }
}
