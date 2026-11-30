using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace HeatCaller;

/// <summary>
/// TONIGHT'S STREAM (14 Nov 2026, race video plan Phase 0). The club streams
/// from a second PC with OBS to its own YouTube channel; YouTube holds the
/// video. This laptop keeps only what lines the races up with it: each piece
/// of the stream - started and stopped on THIS laptop's clock (from OBS's
/// WebSocket, ObsLink, or the "Stream went live" button), so the streaming
/// PC's clock never matters - its YouTube link once pasted, and the club's
/// nudge for that piece; and the races hidden from video (a take-down).
///
/// A stream that drops and restarts is two pieces; each gets its own link,
/// matched in order. Kept in stream-tonight.json, so a restart mid-night
/// loses nothing, and pieces from an earlier day are let go, at load or later.
///
/// Thread-safe: OBS's events arrive on the link's own thread, the desk edits
/// on the UI thread, and the publisher reads on its own.
/// </summary>
public sealed class StreamTonight
{
    public sealed class Piece
    {
        [JsonPropertyName("started")] public DateTime StartedUtc { get; set; }
        [JsonPropertyName("ended")] public DateTime? EndedUtc { get; set; }
        [JsonPropertyName("videoId")] public string VideoId { get; set; } = string.Empty;
        [JsonPropertyName("nudge")] public double NudgeSeconds { get; set; }
        [JsonPropertyName("hidden")] public bool Hidden { get; set; }

        /// <summary>
        /// WHY (28 Nov 2026, stream setup plan S6 and look-back L23): the
        /// director's "Test the stream" piece reached the relay like any
        /// other, so drivers saw Watch live on a test and could get the
        /// "Videos from tonight are up" alert for it. A test piece is shown
        /// only on the director's own link (TestToken), never to drivers.
        /// </summary>
        [JsonPropertyName("test")] public bool Test { get; set; }

        /// <summary>
        /// WHY (28 Nov 2026, stream setup plan S4.3, decision 5; Asher: "show
        /// it"): when YouTube wouldn't let the video play on other sites,
        /// drivers' phones got nothing at all. Signed in to YouTube, the laptop
        /// asks YouTube itself (videos.list): true when this piece's video is
        /// Unlisted or Public with embedding off, so it plays on YouTube's own
        /// site and phones can get "Open in YouTube at this race". Never set
        /// from oEmbed alone, whose refusal can't tell a Private video (a dead
        /// link) from embedding off. Cleared when the link changes.
        /// </summary>
        [JsonPropertyName("watchOnYouTube")] public bool WatchOnYouTube { get; set; }
    }

    private sealed class Saved
    {
        [JsonPropertyName("pieces")] public List<Piece> Pieces { get; set; } = new();
        [JsonPropertyName("hidden")] public List<string> HiddenRaces { get; set; } = new();

        /// <summary>Tonight's test token (L23): made with the night's first test piece, let go with the night.</summary>
        [JsonPropertyName("testToken")] public string TestToken { get; set; } = string.Empty;

        /// <summary>
        /// When the last change to the pieces was put into a document for the
        /// relay, on this laptop's clock; null in a file from before this.
        /// WHY (30 Nov 2026, bug hunt 26 #11, lookback): the half hour a
        /// finished night is held for (EndedGrace) was counted from the
        /// piece's END TIME. When YouTube says a broadcast ended hours ago,
        /// that half hour was over before it began: the document with the end
        /// was built and the night let go in the same call, and the empty
        /// document two seconds later replaced it if it had not gone yet.
        /// The half hour now runs from this time when it is the later one.
        /// Kept in the file, not just in memory: what is waiting to be sent
        /// is lost when HeatCaller closes, so after a restart inside the half
        /// hour the night must still be here to be sent again, and loading
        /// would otherwise let it go at once. Let go with the night.
        /// </summary>
        [JsonPropertyName("changed")] public DateTime? ChangedUtc { get; set; }
    }

    // True from any change being saved until that change has been put into a
    // document for the relay (ForgetEarlierNight with documentBuilt), which
    // is when ChangedUtc is set. Only touched inside _gate.
    private bool _changeNotStamped;

    private long _version;

    /// <summary>
    /// Goes up by one on every change (28 Nov 2026, stream setup plan S4.8):
    /// the 2-second relay tick sends the stream document as soon as this
    /// moves, instead of waiting for the 30-second pass. Read from any thread.
    /// </summary>
    public long Version => Interlocked.Read(ref _version);

    private void Raise()
    {
        Interlocked.Increment(ref _version);
        Changed?.Invoke();
    }

    private static readonly Regex YouTubeId = new("^[A-Za-z0-9_-]{11}$", RegexOptions.Compiled);
    private readonly object _gate = new();
    private readonly string? _path;
    private Saved _saved = new();

    // True when the file could not be read at startup: nothing is saved over
    // it this session (bug hunt 24), so a restart that can read it loses nothing.
    private readonly bool _holdWrites;

    /// <summary>Raised (on any thread) whenever a piece starts, stops or changes.</summary>
    public event Action? Changed;

    public StreamTonight(string? path = null, DateTime? nowUtc = null)
    {
        _path = path;

        if (path is not null && File.Exists(path))
        {
            // WHY (23 Nov 2026, bug hunt 24): the file was read once with a
            // bare File.ReadAllText, and any failure - most often a backup,
            // sync or virus tool holding it for a moment after a mid-night
            // restart - loaded an empty night without a word. The next OBS
            // event or desk change then saved that empty night over the real
            // file, so tonight's pieces, pasted links and hidden races were
            // gone. Now it is read with a short retry, and a file that still
            // cannot be read (or copied aside) holds every save this session,
            // as every other store in the data folder does. A list written
            // as null is repaired too: it used to throw out of this
            // constructor in LetGoOfEarlierNight.
            try
            {
                _saved = JsonSerializer.Deserialize<Saved>(SafeFile.ReadAllTextWithRetry(path)) ?? new Saved();
                _saved.Pieces ??= new();
                _saved.HiddenRaces ??= new();
                _saved.Pieces.RemoveAll(p => p is null);
                _saved.HiddenRaces.RemoveAll(s => s is null);
            }
            catch (Exception ex)
            {
                _holdWrites = SafeFile.HoldWritesAfterUnreadable(path, ex);
                _saved = new Saved();
            }
        }

        LetGoOfEarlierNight(nowUtc ?? DateTime.UtcNow);
    }

    /// <summary>
    /// Only tonight's: when every piece is an earlier race night's
    /// (EarlierNights) they are let go, and so are their hidden races. At load, and while
    /// the app runs (bug hunt 19, #10 and #32: a laptop left on overnight, or
    /// a two-day meeting), so last night's pieces never fill tonight's cap or
    /// tonight's closing checklist. The relay keeps last night's own copy.
    /// </summary>
    public void ForgetEarlierNight(DateTime nowUtc) => ForgetEarlierNight(nowUtc, documentBuilt: false);

    /// <summary>
    /// As above, for the one caller that has just built the document for the
    /// relay (MainForm.StreamDocument, <paramref name="documentBuilt"/> true):
    /// any change saved since the last document is first noted as recorded
    /// at <paramref name="nowUtc"/>, so the night is held half an hour from
    /// now, however long ago the piece is said to have ended.
    /// WHY (30 Nov 2026, bug hunt 26 #11, lookback): see Saved.ChangedUtc.
    /// Done here, in the same lock as the letting go, so a change that lands
    /// between the document being built and this call holds the night too
    /// (its own send follows on the next tick). The time comes from the
    /// caller, never from the clock in here, and noting it does not count as
    /// a change: that would send the document again, note again, and never
    /// let the night go.
    /// </summary>
    public void ForgetEarlierNight(DateTime nowUtc, bool documentBuilt)
    {
        bool letGo;

        lock (_gate)
        {
            if (documentBuilt && _changeNotStamped)
            {
                if (_saved.Pieces.Count > 0)
                {
                    _saved.ChangedUtc = nowUtc;
                    Save();
                }

                _changeNotStamped = false;
            }

            letGo = LetGoOfEarlierNight(nowUtc);

            if (letGo)
            {
                Save();

                // An empty night has nothing to hold.
                if (_saved.Pieces.Count == 0)
                {
                    _changeNotStamped = false;
                }
            }
        }

        if (letGo)
        {
            Raise();
        }
    }

    /// <summary>
    /// Where tonight's junior races are looked for from: 20 hours back, or
    /// the first piece still held when that is earlier, so a junior's race
    /// stays named in the document for as long as its piece does (#10).
    /// </summary>
    public DateTime JuniorsSinceUtc(DateTime nowUtc)
    {
        var since = nowUtc.AddHours(-20);

        lock (_gate)
        {
            var first = _saved.Pieces.Count > 0 ? _saved.Pieces.Min(p => p.StartedUtc) : since;
            return first < since ? first : since;
        }
    }

    /// <summary>The race night a moment belongs to: 6am to 6am, on this laptop's clock (CLAUDE.md).</summary>
    internal static DateTime NightOf(DateTime utc) => PlayAgain.NightOf(utc.ToLocalTime());

    /// <summary>
    /// Whether a piece is an earlier race night's. WHY (30 Nov 2026, Asher:
    /// "the app isn't pasting the youtube link automaticly"): this was "every
    /// piece started more than 20 hours ago", and yesterday's last stream
    /// began at 5:30 PM, today's at 12:31 PM - 19 hours. So yesterday's ten
    /// pieces were kept, today's stream found the night's cap of ten full and
    /// got no piece, and YouTube's link for it went into yesterday's ended
    /// piece instead. A race night is 6am to 6am. A piece still open counts
    /// as tonight's while it started inside 20 hours (a stream running past
    /// 6am isn't cut off), and one left open longer is an earlier night's.
    ///
    /// WHY (30 Nov 2026, bug hunt 26 #11): an ended piece was judged by when
    /// it STARTED, so a stream that began before 6am and stopped after it
    /// became an earlier night's the moment it stopped. The next send to the
    /// relay forgot the night first, so the relay never heard the piece had
    /// ended (it kept it open, and "Videos from tonight are up" never went);
    /// and OBS stopping and starting again after 6am wiped the night's
    /// pieces, hidden races and test link, so the new piece stood alone and
    /// was never joined back onto its broadcast. An ended piece that started
    /// in an earlier race night now stays tonight's for half an hour after
    /// it ended (EndedGrace), and is let go after that as it always was.
    /// Not until the next 6am: a lid closed while live on Saturday and opened
    /// on Sunday morning would then hold Saturday's pieces all Sunday, and
    /// Sunday's stream would get Saturday's night, its ten pieces and its
    /// link - what the 6am rule above was written to stop. Yesterday's
    /// pieces ended hours ago, so they still go at 6am; the 20 hours are
    /// still only for a piece left open.
    ///
    /// WHY (30 Nov 2026, bug hunt 26 #11, lookback): that half hour did two
    /// jobs and was wrong for both. It also decided whether a NEW stream
    /// joined the earlier night (see StartsItsOwnNight), and it was counted
    /// from the piece's end time even when the end was only heard of hours
    /// later (see the overload below). It is now only for getting the end
    /// sent.
    /// </summary>
    internal static bool EarlierNights(Piece p, DateTime nowUtc) => EarlierNights(p, nowUtc, null);

    /// <summary>
    /// As above, with when the last change was put into a document for the
    /// relay (Saved.ChangedUtc): the half hour runs from the later of that
    /// and the piece's end.
    /// WHY (30 Nov 2026, bug hunt 26 #11, lookback): YouTube can say a
    /// broadcast ended hours ago. Counted from that end time, the half hour
    /// was already over, so the night was let go in the same call that built
    /// the document with the end in it, and the empty document that followed
    /// could replace it before it was sent.
    /// </summary>
    internal static bool EarlierNights(Piece p, DateTime nowUtc, DateTime? changedUtc) =>
        NightOf(p.StartedUtc) < NightOf(nowUtc)
        && (p.EndedUtc is { } ended
            ? nowUtc - (changedUtc is { } changed && changed > ended ? changed : ended) >= EndedGrace
            : nowUtc - p.StartedUtc >= TimeSpan.FromHours(20));

    /// <summary>
    /// How long a piece from an earlier race night is kept after its end was
    /// recorded, so the end reaches the relay (30 Nov 2026, bug hunt 26 #11).
    /// Half an hour: the end goes on the next 2-second tick and everything is
    /// sent again every ten minutes, so that is three sends even over a poor
    /// connection. Far shorter than a race night. Whether a NEW stream joins
    /// these pieces is not decided by this (lookback): see JoinWindow.
    /// </summary>
    internal static readonly TimeSpan EndedGrace = TimeSpan.FromMinutes(30);

    /// <summary>
    /// How soon after an earlier race night's last piece ended a new piece
    /// still belongs with it (30 Nov 2026, bug hunt 26 #11, lookback). Five
    /// minutes: a wrong click on Stop Streaming is put right in seconds,
    /// restarting OBS takes under a minute and restarting the streaming PC a
    /// few. Nobody ends one day's racing and starts the next day's stream
    /// inside five minutes.
    /// </summary>
    internal static readonly TimeSpan JoinWindow = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Whether a stream starting at <paramref name="atUtc"/> gets a night of
    /// its own, so the pieces held are let go first: every piece held began
    /// in an earlier race night (and one still open has been open 20 hours),
    /// and the last one did not end inside JoinWindow before the start.
    /// A start at or before the last end counts as inside it: OBS's own
    /// account of a drop ends one piece and starts the next at one moment.
    /// Counted from the piece's END, never from when the end was recorded:
    /// a broadcast YouTube says ended hours ago is not one to join.
    /// WHY (30 Nov 2026, bug hunt 26 #11, lookback): the first fix let the
    /// half hour for sending the end (EndedGrace) decide this too. A lid
    /// closed live on Saturday and opened at 9:00 on Sunday ended Saturday's
    /// last piece at 9:00, and Sunday's stream at 9:10 was added to
    /// Saturday's night. With today's piece among them the pieces were never
    /// all an earlier night's again, so Saturday's were held all Sunday:
    /// with ten of them the new stream got no piece and no link at all, and
    /// the relay kept Sunday's video under Saturday's night. The same from
    /// "Stream stopped" then "Stream went live" on Sunday morning. Outside
    /// the five minutes the earlier night now goes first, as it did before
    /// that fix.
    /// </summary>
    internal static bool StartsItsOwnNight(IReadOnlyList<Piece> pieces, DateTime atUtc) =>
        pieces.Count > 0
        && !(pieces[^1].EndedUtc is { } lastEnded && atUtc - lastEnded < JoinWindow)
        && pieces.All(p => NightOf(p.StartedUtc) < NightOf(atUtc)
            && (p.EndedUtc is not null || atUtc - p.StartedUtc >= TimeSpan.FromHours(20)));

    /// <summary>
    /// Tonight's pieces as they stand at <paramref name="nowUtc"/>: none when
    /// every piece held is an earlier night's, without letting anything go.
    /// WHY (30 Nov 2026, bug hunt 26 #11): the closing checklist called
    /// ForgetEarlierNight to get this, which could let a night go before its
    /// last piece's end had been sent to the relay. Letting go is now done in
    /// one place, after the document is built (MainForm.StreamDocument).
    /// </summary>
    public IReadOnlyList<Piece> PiecesTonight(DateTime nowUtc)
    {
        lock (_gate)
        {
            if (_saved.Pieces.Count > 0 && _saved.Pieces.All(p => EarlierNights(p, nowUtc, _saved.ChangedUtc)))
            {
                return Array.Empty<Piece>();
            }

            return _saved.Pieces.Select(Copy).ToList();
        }
    }

    /// <summary>
    /// Whether an ended piece still needs its YouTube link pasted: it has
    /// ended, has no video, isn't hidden, and isn't the director's test.
    /// WHY (30 Nov 2026, bug hunt 26 #7): the Stream page and the closing
    /// checklist each counted "pieces with no link" their own way, and both
    /// counted the piece a failed Test the stream left behind, so the page
    /// said "One piece of tonight's stream has no YouTube link" and offered
    /// Paste the link for the rest of the night, for a video nobody was meant
    /// to see. A test piece the director carried on as the real stream is
    /// marked real again (Test is false), so it still counts.
    /// </summary>
    internal static bool StillNeedsLink(Piece p) =>
        p.EndedUtc is not null && !p.Hidden && !p.Test && string.IsNullOrEmpty(p.VideoId);

    /// <summary>
    /// The closing checklist's "paste the YouTube link for N stream pieces"
    /// (bug hunt 26 #7): the ended pieces that still need a link, and, as the
    /// checklist always has, a piece still streaming with no link yet - but
    /// never the director's test, running or left behind.
    /// </summary>
    internal static int UnlinkedAtClose(IEnumerable<Piece> pieces) =>
        pieces.Count(p => StillNeedsLink(p) || (p.EndedUtc is null && !p.Hidden && !p.Test && string.IsNullOrEmpty(p.VideoId)));

    /// <summary>
    /// Marks every piece that started at or after <paramref name="sinceUtc"/>
    /// as the director's test, open or ended. For Test the stream when it
    /// started OBS's stream itself and the test finished before its piece
    /// was marked. False when there was nothing to mark.
    /// WHY (30 Nov 2026, bug hunt 26 #7): a test that failed on its first
    /// look ended before the piece was marked, so its leftover piece looked
    /// like a real one with no link.
    /// </summary>
    public bool MarkTestSince(DateTime sinceUtc)
    {
        lock (_gate)
        {
            var changed = false;

            foreach (var p in _saved.Pieces)
            {
                if (p.StartedUtc >= sinceUtc && !p.Test)
                {
                    p.Test = true;
                    changed = true;
                }
            }

            if (!changed)
            {
                return false;
            }

            if ((_saved.TestToken ?? string.Empty).Length == 0)
            {
                _saved.TestToken = NewTestToken();
            }

            Save();
        }

        Raise();
        return true;
    }

    private bool LetGoOfEarlierNight(DateTime nowUtc, bool forNewPiece = false)
    {
        // A piece that ended before it started (the link put into an ended
        // piece, 29-30 Nov 2026) is mended to its end: it's that night's.
        var mended = false;

        foreach (var p in _saved.Pieces)
        {
            if (p.EndedUtc is { } ended && ended < p.StartedUtc)
            {
                p.StartedUtc = ended;
                mended = true;
            }
        }

        // WHY (30 Nov 2026, bug hunt 26 #11, lookback): a new piece asked the
        // same question as everything else, "is the half hour for sending
        // the end over?", so a stream started inside that half hour joined
        // yesterday's night. A new piece now asks its own (StartsItsOwnNight).
        var over = forNewPiece
            ? StartsItsOwnNight(_saved.Pieces, nowUtc)
            : _saved.Pieces.Count > 0 && _saved.Pieces.All(p => EarlierNights(p, nowUtc, _saved.ChangedUtc));

        if (over)
        {
            _saved = new Saved();
            return true;
        }

        return mended;
    }

    /// <summary>The default file, beside settings.json.</summary>
    public static string DefaultPath => Path.Combine(AppPaths.Root, "stream-tonight.json");

    public IReadOnlyList<Piece> Pieces
    {
        get { lock (_gate) { return _saved.Pieces.Select(Copy).ToList(); } }
    }

    public IReadOnlyCollection<string> HiddenRaces
    {
        get { lock (_gate) { return _saved.HiddenRaces.ToList(); } }
    }

    /// <summary>Whether a piece is streaming now.</summary>
    public bool Live
    {
        get { lock (_gate) { return _saved.Pieces.Count > 0 && _saved.Pieces[^1].EndedUtc is null; } }
    }

    /// <summary>The stream went live: a new piece, unless one is open already.</summary>
    public void Started(DateTime atUtc)
    {
        lock (_gate)
        {
            // A new night's stream never waits behind last night's pieces.
            // WHY (30 Nov 2026, bug hunt 26 #11, lookback): it did, for half
            // an hour after last night's last piece ended (StartsItsOwnNight).
            LetGoOfEarlierNight(atUtc, forNewPiece: true);

            if (_saved.Pieces.Count > 0 && _saved.Pieces[^1].EndedUtc is null)
            {
                return;
            }

            if (_saved.Pieces.Count >= 10)
            {
                return;
            }

            _saved.Pieces.Add(new Piece { StartedUtc = atUtc });
            Save();
        }

        Raise();
    }

    /// <summary>The stream stopped: the open piece ends.</summary>
    public void Stopped(DateTime atUtc)
    {
        lock (_gate)
        {
            if (_saved.Pieces.Count == 0 || _saved.Pieces[^1].EndedUtc is not null)
            {
                return;
            }

            _saved.Pieces[^1].EndedUtc = atUtc < _saved.Pieces[^1].StartedUtc ? _saved.Pieces[^1].StartedUtc : atUtc;
            Save();
        }

        Raise();
    }

    /// <summary>
    /// What OBS says when the link (re)connects, from GetStreamStatus (bug
    /// hunt 19, #6): a stop or a restart while the link was down sent no
    /// event. Not streaming: the open piece ends now, the best this laptop
    /// knows. Streaming since well after the open piece began: the stream
    /// dropped and restarted, so that piece ends and a new one starts then.
    /// No piece open: the new one starts when OBS went live (bug hunt 20),
    /// or from now when OBS doesn't say or says a time that can't be right.
    /// </summary>
    public void ObsSays(bool streaming, DateTime? liveSinceUtc, DateTime nowUtc)
    {
        if (!streaming)
        {
            Stopped(nowUtc);
            return;
        }

        DateTime? openSince;
        DateTime? lastEnded;

        lock (_gate)
        {
            openSince = _saved.Pieces.Count > 0 && _saved.Pieces[^1].EndedUtc is null ? _saved.Pieces[^1].StartedUtc : null;
            lastEnded = _saved.Pieces.Count > 0 ? _saved.Pieces[^1].EndedUtc : null;
        }

        if (openSince is { } open && liveSinceUtc is { } since && since > open.AddSeconds(30) && since <= nowUtc)
        {
            Stopped(since);
            Started(since);
            return;
        }

        // No piece open (bug hunt 20): the video began when OBS went live,
        // not when the link came up, or every race's link opens early by the
        // gap. Never before the last piece ended, and never in the future.
        if (openSince is null && liveSinceUtc is { } live && live <= nowUtc && (lastEnded is null || live >= lastEnded))
        {
            Started(live);
            return;
        }

        Started(nowUtc);
    }

    /// <summary>A YouTube link (or bare id) for piece <paramref name="index"/>. False when it isn't one.</summary>
    public bool SetLink(int index, string link)
    {
        var id = VideoIdFrom(link);

        if (id is null && link.Trim().Length > 0)
        {
            return false;
        }

        lock (_gate)
        {
            if (index < 0 || index >= _saved.Pieces.Count)
            {
                return false;
            }

            // Unchanged (the box left without an edit): nothing to save, and
            // no redraw to swallow the click that moved the focus (#49).
            if (_saved.Pieces[index].VideoId == (id ?? string.Empty))
            {
                return true;
            }

            _saved.Pieces[index].VideoId = id ?? string.Empty;

            // S4.3: what YouTube said was about the old video, not this one.
            _saved.Pieces[index].WatchOnYouTube = false;
            Save();
        }

        Raise();
        return true;
    }

    /// <summary>
    /// What YouTube itself says about <paramref name="videoId"/> (S4.3): whether
    /// it plays on YouTube's own site but not on others. Marks every piece with
    /// that video, as one video can span pieces. False when nothing changed.
    /// </summary>
    public bool SetWatchOnYouTube(string videoId, bool watchOnYouTube)
    {
        lock (_gate)
        {
            var changed = false;

            foreach (var p in _saved.Pieces)
            {
                if (p.VideoId.Length > 0 && p.VideoId == videoId && p.WatchOnYouTube != watchOnYouTube)
                {
                    p.WatchOnYouTube = watchOnYouTube;
                    changed = true;
                }
            }

            if (!changed)
            {
                return false;
            }

            Save();
        }

        Raise();
        return true;
    }

    /// <summary>
    /// Tier 2's word on the open piece (28 Nov 2026, stream setup plan S5.4):
    /// the video YouTube made for tonight's broadcast, and the moment YouTube
    /// says it went live, already on this laptop's clock. Opens a piece if
    /// none is open (OBS's link may be away).
    /// WHY: the piece started when OBS started sending, and on 16 Nov that was
    /// 8 minutes before YouTube was live, so every race would have opened
    /// early. YouTube's own start is what 0:00 of the video is, and the link
    /// no longer has to be pasted.
    /// A later start than the piece's never moves it back before an earlier
    /// piece's end, and a start in the future is ignored.
    /// </summary>
    public void FromYouTube(string videoId, DateTime liveSinceUtc, DateTime nowUtc)
    {
        if (VideoIdFrom(videoId) is not { } id || liveSinceUtc > nowUtc.AddSeconds(5))
        {
            return;
        }

        if (!Live)
        {
            Started(liveSinceUtc);
        }

        lock (_gate)
        {
            if (_saved.Pieces.Count == 0)
            {
                return;
            }

            var open = _saved.Pieces[^1];

            // Never into a piece that has ended (the night's cap was full, so
            // no new one opened): that wrote tonight's video and start into
            // yesterday's last piece, which ended before it began.
            if (open.EndedUtc is not null)
            {
                return;
            }

            var floor = _saved.Pieces.Count > 1 && _saved.Pieces[^2].EndedUtc is { } before ? before : DateTime.MinValue;
            var start = liveSinceUtc < floor ? floor : liveSinceUtc;

            if (open.VideoId == id && open.StartedUtc == start)
            {
                return;
            }

            // S4.3: a different video starts with nothing known about it.
            if (open.VideoId != id)
            {
                open.WatchOnYouTube = false;
            }

            open.VideoId = id;
            open.StartedUtc = start;
            Save();
        }

        Raise();
    }

    /// <summary>
    /// Whether the open piece is OBS sending again inside the broadcast the
    /// piece before it was showing: the last piece is open with no video and
    /// is not a test, and the one before ended with <paramref name="videoId"/>.
    /// </summary>
    internal static bool SameBroadcastCarriesOn(IReadOnlyList<Piece> pieces, string? videoId) =>
        !string.IsNullOrEmpty(videoId)
        && pieces.Count >= 2
        && pieces[^1] is { EndedUtc: null, VideoId.Length: 0, Test: false }
        && pieces[^2] is { EndedUtc: not null, Test: false } before
        && before.VideoId == videoId;

    /// <summary>
    /// OBS stopped and started again while YouTube kept the same broadcast
    /// (<paramref name="videoId"/>) live: the new, empty piece is dropped and
    /// the piece before it is open again, so tonight's stream is one piece
    /// with one video, as it is on YouTube. False when that isn't how things
    /// stand (SameBroadcastCarriesOn).
    /// WHY (29 Nov 2026, bug hunt 25 #16): signed in to YouTube, a wrong click
    /// on Stop Streaming or an OBS restart inside a minute ended the piece and
    /// opened a new one that never got its video - a piece's video is set
    /// only when YouTube goes live, and it was live already. Phones lost
    /// Watch live, every later race had no Watch button, and the page asked a
    /// signed-in director to paste a link.
    /// The new piece is not just given the same video: a race's place in the
    /// video is counted from its piece's start, so every race in a second
    /// piece would open early by however long the first piece ran.
    /// </summary>
    public bool JoinBackOnto(string videoId)
    {
        lock (_gate)
        {
            if (!SameBroadcastCarriesOn(_saved.Pieces, videoId))
            {
                return false;
            }

            _saved.Pieces.RemoveAt(_saved.Pieces.Count - 1);
            _saved.Pieces[^1].EndedUtc = null;
            Save();
        }

        Raise();
        return true;
    }

    /// <summary>Moves every race in piece <paramref name="index"/> by <paramref name="seconds"/> (V5).</summary>
    public void Nudge(int index, double seconds)
    {
        lock (_gate)
        {
            if (index < 0 || index >= _saved.Pieces.Count)
            {
                return;
            }

            _saved.Pieces[index].NudgeSeconds = Math.Clamp(_saved.Pieces[index].NudgeSeconds + seconds, -600, 600);
            Save();
        }

        Raise();
    }

    /// <summary>Hides every race in piece <paramref name="index"/> - a whole night when it is the only piece - or shows them again (V6).</summary>
    public void SetPieceHidden(int index, bool hidden)
    {
        lock (_gate)
        {
            if (index < 0 || index >= _saved.Pieces.Count)
            {
                return;
            }

            _saved.Pieces[index].Hidden = hidden;
            Save();
        }

        Raise();
    }

    /// <summary>
    /// Marks piece <paramref name="index"/> as the director's test, or a real
    /// piece again (S6, L23). The night's test token is made with the first
    /// test piece, so the director's link works from then on.
    /// </summary>
    public void SetPieceTest(int index, bool test)
    {
        lock (_gate)
        {
            if (index < 0 || index >= _saved.Pieces.Count || _saved.Pieces[index].Test == test)
            {
                return;
            }

            _saved.Pieces[index].Test = test;

            if (test && _saved.TestToken.Length == 0)
            {
                _saved.TestToken = NewTestToken();
            }

            Save();
        }

        Raise();
    }

    /// <summary>Tonight's test token (L23), or empty before any piece was a test. Let go with the night.</summary>
    public string TestToken
    {
        get { lock (_gate) { return _saved.TestToken ?? string.Empty; } }
    }

    /// <summary>
    /// The director's link to Live that shows the test piece (S6, L23):
    /// Live's own address with ?testvideo=&lt;token&gt;. Null before any
    /// piece was a test. Nobody without this link sees the test stream.
    /// </summary>
    public static string? TestVideoLink(string liveUrl, string token) =>
        token.Length == 0 || string.IsNullOrWhiteSpace(liveUrl)
            ? null
            : liveUrl + (liveUrl.Contains('?', StringComparison.Ordinal) ? "&" : "?") + "testvideo=" + Uri.EscapeDataString(token);

    /// <summary>24 random letters and digits: the relay takes 16 to 64 of [A-Za-z0-9_-].</summary>
    internal static string NewTestToken()
    {
        const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        return System.Security.Cryptography.RandomNumberGenerator.GetString(letters, 24);
    }

    /// <summary>
    /// When the open piece began, or null when none is open: what the
    /// stream heartbeat names (28 Nov 2026, stream setup plan S4.7).
    /// </summary>
    public DateTime? OpenPieceStartedUtc
    {
        get { lock (_gate) { return _saved.Pieces.Count > 0 && _saved.Pieces[^1].EndedUtc is null ? _saved.Pieces[^1].StartedUtc : null; } }
    }

    /// <summary>Hides one race's video everywhere, or shows it again (V6).</summary>
    public void SetRaceHidden(string sessionId, bool hidden)
    {
        lock (_gate)
        {
            _saved.HiddenRaces.RemoveAll(s => string.Equals(s, sessionId, StringComparison.OrdinalIgnoreCase));

            if (hidden)
            {
                _saved.HiddenRaces.Add(sessionId);
            }

            Save();
        }

        Raise();
    }

    /// <summary>The 11-character id out of any YouTube link - watch?v=, youtu.be/, /live/, /shorts/, /embed/ - or a bare id; null for anything else.</summary>
    public static string? VideoIdFrom(string? link)
    {
        var text = (link ?? string.Empty).Trim();

        if (YouTubeId.IsMatch(text))
        {
            return text;
        }

        if (!Uri.TryCreate(text.Contains("://", StringComparison.Ordinal) ? text : "https://" + text, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var host = uri.Host.ToLowerInvariant();

        if (host is "youtu.be" or "www.youtu.be")
        {
            var first = uri.AbsolutePath.Trim('/').Split('/')[0];
            return YouTubeId.IsMatch(first) ? first : null;
        }

        if (host is not ("youtube.com" or "www.youtube.com" or "m.youtube.com" or "music.youtube.com"))
        {
            return null;
        }

        foreach (var part in uri.Query.TrimStart('?').Split('&'))
        {
            if (part.StartsWith("v=", StringComparison.Ordinal) && YouTubeId.IsMatch(part[2..]))
            {
                return part[2..];
            }
        }

        var segments = uri.AbsolutePath.Trim('/').Split('/');

        return segments.Length >= 2 && segments[0] is "live" or "shorts" or "embed" && YouTubeId.IsMatch(segments[1]) ? segments[1] : null;
    }

    /// <summary>
    /// The private "stream" document for the relay (relay/src/video.ts):
    /// whether video is on, public results or own nights only, the lead-in,
    /// the pieces, and the races hidden or with a junior in them.
    /// </summary>
    public string Document(AppSettings settings, IEnumerable<string> juniorRaces)
    {
        lock (_gate)
        {
            return JsonSerializer.Serialize(new
            {
                on = settings.VideoEnabled,
                publicResults = settings.VideoOnPublicResults,
                leadIn = Math.Clamp(settings.VideoLeadInSeconds, 0, 30),
                lowLatency = settings.VideoUltraLowLatency,
                pieces = _saved.Pieces.Select(p => new
                {
                    videoId = p.VideoId,
                    startedUtc = p.StartedUtc.ToString("o", System.Globalization.CultureInfo.InvariantCulture),
                    endedUtc = p.EndedUtc?.ToString("o", System.Globalization.CultureInfo.InvariantCulture),
                    nudge = p.NudgeSeconds,
                    hidden = p.Hidden,

                    // S6, L23 (28 Nov 2026): a relay from before this field
                    // takes a test piece as a real one, so the relay goes out first.
                    test = p.Test,

                    // S4.3 (28 Nov 2026): YouTube plays it on its own site but
                    // not on others. A relay from before ignores it.
                    watchOnYouTube = p.WatchOnYouTube,
                }).ToList(),
                hidden = _saved.HiddenRaces.ToList(),
                juniors = juniorRaces.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                testToken = _saved.TestToken ?? string.Empty,
            });
        }
    }

    /// <summary>
    /// Whether a race goes on the junior list: a driver whose profile is
    /// marked junior, or anyone on a club rental (bug hunt 20). A rental is
    /// lent by name only, so its result finds the shared rental profile (or
    /// none) and nothing says whether the renter is a child - a junior
    /// trying the club out must not end up on public video, so a rental race
    /// is kept off it too.
    /// </summary>
    public static bool HasJuniorOrRental(IEnumerable<string> transponders, Func<string, DriverProfile?> profileOf, Func<string, bool> isRental) =>
        transponders.Any(t => isRental(t) || profileOf(t) is { IsJunior: true } or { IsRental: true });

    private static Piece Copy(Piece p) => new()
    {
        StartedUtc = p.StartedUtc,
        EndedUtc = p.EndedUtc,
        VideoId = p.VideoId,
        NudgeSeconds = p.NudgeSeconds,
        Hidden = p.Hidden,
        Test = p.Test,
        WatchOnYouTube = p.WatchOnYouTube,
    };

    private void Save()
    {
        // Every change comes through here, inside _gate (bug hunt 26 #11,
        // lookback): not yet put into a document for the relay.
        _changeNotStamped = true;

        if (_path is null || _holdWrites)
        {
            return;
        }

        try
        {
            // WHY (23 Nov 2026, bug hunt 24): written with File.WriteAllText
            // and File.Move, which ignored SafeFile.Freeze - so after a
            // restore or Take Over had put the restored files in, an OBS
            // event on the link's own thread could still write this
            // process's old pieces over the restored stream-tonight.json
            // before the restart. SafeFile writes nothing once frozen.
            SafeFile.WriteAllText(_path, JsonSerializer.Serialize(_saved));
        }
        catch (Exception)
        {
            // Kept in memory for tonight; written again on the next change.
        }
    }
}
