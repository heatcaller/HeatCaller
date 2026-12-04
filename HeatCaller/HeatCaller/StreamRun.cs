namespace HeatCaller;

/// <summary>
/// THE STREAM PAGE'S LONG RUNS, STEP BY STEP (30 Nov 2026, Asher: "adding a
/// working animation for the different streaming steps ... so the user knows
/// that something is being worked on or waited for, without getting antsy";
/// plans/stream-wait-motion-plan.md, option H, built).
///
/// WHY. Go live can take a minute: OBS opening (up to 45 s), the upload
/// measured (ten seconds), OBS set up, YouTube's stream and broadcast, then
/// YouTube showing the stream 10-30 s after OBS starts sending. The page said
/// one line of words and greyed the button; nothing moved, so a slow step and
/// a stuck one looked the same, and people pressed things again.
///
/// Now each long run is a list of steps, each one somebody's turn: HeatCaller
/// working, waiting on OBS, YouTube or the internet, or waiting on the
/// person. The flow says each step as it starts (IStreamNightScreen.RunStep),
/// <see cref="StreamRunTracker"/> times them, and <see cref="StreamWaitLook"/>
/// says what the page draws at any moment - all of it here, away from the
/// window, so it is tested without one.
/// </summary>
internal static class StreamRun
{
    /// <summary>Every step a long run on the Stream page can be at.</summary>
    public enum Id
    {
        // Go live and Fix all, in the order Go live does them.
        TurnOnVideo,
        Internet,
        StartServer,
        LetObsPcIn,
        StartObs,
        MeasureUpload,
        SetUpObs,
        FillCamera,
        YouTubeStream,
        KeyIntoObs,
        Broadcast,
        ObsSends,
        YouTubeShows,

        // Test the stream's checks (StreamWiring.TestLines), in its order.
        TestObs,
        TestSending,
        TestGraphics,
        TestSound,
        TestStudio,
        TestPlays,
        /// <summary>Signed in: YouTube says the club's stream gets the picture (stream reliability phase 1).</summary>
        TestYouTube,

        // Runs of one step.
        TestTheStream,
        LowerQuality,
        ClubStreamKey,
    }

    /// <summary>Whose turn a step is.</summary>
    public enum Who { HeatCaller, Obs, YouTube, Internet, Person }

    /// <summary>Where a step is.</summary>
    public enum State
    {
        /// <summary>Under way.</summary>
        Running,

        /// <summary>Finished.</summary>
        Done,

        /// <summary>Already true, so passed over (Go live skips it).</summary>
        Already,

        /// <summary>The person's turn: nothing moves until they do it.</summary>
        Person,

        /// <summary>It stopped here, with words saying why.</summary>
        Stopped,
    }

    /// <summary>A step: its short name, whose turn it is, its light on the signal path, its limit, and why it can be slow.</summary>
    public sealed record Info(Id Id, string Label, Who Who, StreamChain.LinkId Link, TimeSpan? Bound, string Why);

    /// <summary>What the flow says about a step. A null Id means the step under way (a stop says why, not where).</summary>
    public sealed record Report(Id? Id, State State, string Words = "");

    /// <summary>What the line says when Stop ended Test the stream part way.</summary>
    public const string TestStoppedWords = "Test the stream was stopped.";

    /// <summary>
    /// Test the stream ended by Stop: the step under way (running, or the
    /// person's turn) closes as stopped, so nothing is learned from it.
    /// WHY (1 Dec 2026, bug hunt 29 lookback): the test returned without a
    /// word, and the run's end took the step still running as done: the
    /// lights closed green on a test that never finished, and the time it
    /// had run when Stop was pressed went into the history the countdown
    /// learns from, so the next test promised to be over sooner.
    /// </summary>
    public static Report StoppedByStop() => new(null, State.Stopped, TestStoppedWords);

    /// <summary>YouTube showing the stream after OBS starts sending: HeatCaller waits this long, then says to look in YouTube Studio.</summary>
    public static readonly TimeSpan YouTubeShowsLimit = TimeSpan.FromSeconds(60);

    /// <summary>W13's words once <see cref="YouTubeShowsLimit"/> has passed.</summary>
    public const string YouTubeNotShownYet = "YouTube hasn't gone live yet. HeatCaller keeps asking, and moves it live itself once YouTube gets the picture.";

    /// <summary>
    /// The tail's words once the limit passed: what YouTube itself says is
    /// wrong when it says anything, else that HeatCaller keeps asking.
    /// WHY (3 Dec 2026, stream reliability phase 2): it said "Check YouTube
    /// Studio" with no reason and nothing to press.
    /// </summary>
    public static string TailWords(string? youTubeSays) => youTubeSays is { Length: > 0 } says ? says : YouTubeNotShownYet;

    private const string WhyObsStarts = "OBS loads its plugins and browser sources on a first start, and Windows may be asking about OBS and the network.";
    private const string WhyYouTube = "YouTube is slow to answer tonight.";

    public static Info For(Id id) => id switch
    {
        Id.TurnOnVideo => new(id, "Race video", Who.HeatCaller, StreamChain.LinkId.HeatCaller, null, string.Empty),
        Id.Internet => new(id, "Internet", Who.Internet, StreamChain.LinkId.ObsToYouTube, TimeSpan.FromSeconds(5), "Venue Wi-Fi with a sign-in page answers slowly, or not at all."),
        Id.StartServer => new(id, "Phone pages", Who.HeatCaller, StreamChain.LinkId.HeatCaller, null, "Another program may be using the phone pages server's port."),
        Id.LetObsPcIn => new(id, "OBS PC access", Who.Person, StreamChain.LinkId.CameraAndObs, null, "Windows is waiting for someone to allow the change."),
        Id.StartObs => new(id, "Start OBS", Who.Obs, StreamChain.LinkId.CameraAndObs, OneClick.ObsWait, WhyObsStarts),
        Id.MeasureUpload => new(id, "Upload speed", Who.Internet, StreamChain.LinkId.ObsToYouTube, null, "The venue's line is slow to take the test data."),
        Id.SetUpObs => new(id, "Set up OBS", Who.Obs, StreamChain.LinkId.CameraAndObs, null, "OBS is loading HeatCaller's scenes; a slow laptop takes longer the first time."),
        Id.FillCamera => new(id, "Camera", Who.Obs, StreamChain.LinkId.CameraAndObs, null, "OBS is slow to list the cameras."),
        Id.YouTubeStream => new(id, "YouTube stream", Who.YouTube, StreamChain.LinkId.YouTube, null, WhyYouTube),
        Id.KeyIntoObs => new(id, "Key into OBS", Who.Obs, StreamChain.LinkId.CameraAndObs, null, string.Empty),
        Id.Broadcast => new(id, "Broadcast", Who.YouTube, StreamChain.LinkId.YouTube, null, WhyYouTube),
        Id.ObsSends => new(id, "OBS sends", Who.Obs, StreamChain.LinkId.ObsToYouTube, null, string.Empty),
        Id.YouTubeShows => new(id, "YouTube live", Who.YouTube, StreamChain.LinkId.YouTube, YouTubeShowsLimit, "YouTube takes 10 to 30 seconds to show a new stream. Nothing to do."),
        Id.TestObs => new(id, "OBS connected", Who.Obs, StreamChain.LinkId.CameraAndObs, null, string.Empty),
        Id.TestSending => new(id, "OBS sending", Who.Obs, StreamChain.LinkId.ObsToYouTube, TimeSpan.FromMinutes(2), "OBS takes a few seconds to start sending."),
        Id.TestGraphics => new(id, "Graphics page", Who.HeatCaller, StreamChain.LinkId.HeatCaller, null, string.Empty),
        Id.TestSound => new(id, "Stream sound", Who.HeatCaller, StreamChain.LinkId.Sound, null, string.Empty),
        Id.TestStudio => new(id, "YouTube Studio", Who.Person, StreamChain.LinkId.YouTube, null, string.Empty),
        Id.TestYouTube => new(id, "YouTube gets it", Who.YouTube, StreamChain.LinkId.YouTube, null, "YouTube takes 10 to 30 seconds to notice a new stream."),
        Id.TestPlays => new(id, "Plays on phones", Who.YouTube, StreamChain.LinkId.Phones, TimeSpan.FromMinutes(2), "YouTube takes a while to say whether a new video plays on other sites."),
        Id.TestTheStream => new(id, "Testing", Who.HeatCaller, StreamChain.LinkId.HeatCaller, TimeSpan.FromMinutes(2), string.Empty),
        Id.LowerQuality => new(id, "Lower the quality", Who.Obs, StreamChain.LinkId.ObsToYouTube, null, string.Empty),
        Id.ClubStreamKey => new(id, "Club's stream key", Who.Obs, StreamChain.LinkId.CameraAndObs, null, string.Empty),
        _ => new(id, id.ToString(), Who.HeatCaller, StreamChain.LinkId.HeatCaller, null, string.Empty),
    };

    /// <summary>The step a run of one step is at from its press (Set up OBS, Measure...), or null for a run the flow tells step by step.</summary>
    public static Id? OnlyStep(StreamPageLayout.LongRun run) => run switch
    {
        StreamPageLayout.LongRun.SetUpObs => Id.SetUpObs,
        StreamPageLayout.LongRun.MeasureUpload => Id.MeasureUpload,
        StreamPageLayout.LongRun.LowerQuality => Id.LowerQuality,
        StreamPageLayout.LongRun.ClubStreamKey => Id.ClubStreamKey,
        _ => null,
    };

    /// <summary>What Test the stream's lines say it is at: the first check not yet passed (null once every check has an answer).</summary>
    public static Id? TestStepFor(IReadOnlyList<StreamWiring.TestLine> lines)
    {
        foreach (var line in lines)
        {
            if (line.Passed is null)
            {
                return line.Check switch
                {
                    StreamWiring.TestCheck.ObsConnected => Id.TestObs,
                    StreamWiring.TestCheck.ObsSending => Id.TestSending,
                    StreamWiring.TestCheck.OverlayAnswering => Id.TestGraphics,
                    StreamWiring.TestCheck.SoundAnswering => Id.TestSound,
                    StreamWiring.TestCheck.YouTubeShowsPicture => Id.TestStudio,
                    StreamWiring.TestCheck.YouTubeGetsPicture => Id.TestYouTube,
                    StreamWiring.TestCheck.LinkPlayable or StreamWiring.TestCheck.PhonesSeeIt => Id.TestPlays,
                    _ => Id.TestTheStream,
                };
            }
        }

        return null;
    }

    /// <summary>
    /// What Go live (or Fix all) will do, worked out before it starts, so
    /// the time left can be summed and the steps it passes over shown as
    /// already done. A guess at the start: a step it does that isn't here is
    /// added when it starts, and one here it doesn't do is "already".
    /// </summary>
    public sealed record PlanFacts
    {
        public bool VideoOn { get; init; }
        public bool SignedIn { get; init; }
        public bool ServerNeeded { get; init; }

        /// <summary>OBS is on another PC and Windows is missing something it needs to reach this laptop (NetworkReach.Missing).</summary>
        public bool ObsPcNeedsLettingIn { get; init; }

        public bool ObsNeedsStarting { get; init; }
        public bool MeasureNeeded { get; init; }
        public bool ObsNeedsSettingUp { get; init; }
        public bool ObsStreaming { get; init; }
        public bool ObsStartsWithGoLive { get; init; }
        public bool GoingLive { get; init; }
    }

    public static IReadOnlyList<Id> PlanFor(PlanFacts f)
    {
        var steps = new List<Id>();

        void Add(bool when, Id id)
        {
            if (when)
            {
                steps.Add(id);
            }
        }

        Add(!f.VideoOn, Id.TurnOnVideo);
        Add(f.SignedIn, Id.Internet);
        Add(f.ServerNeeded, Id.StartServer);
        Add(f.ObsPcNeedsLettingIn, Id.LetObsPcIn);
        Add(f.ObsNeedsStarting, Id.StartObs);

        // OBS streaming or recording is left alone: no measure, no set up, no camera (one-click G4a).
        Add(!f.ObsStreaming && f.MeasureNeeded, Id.MeasureUpload);
        Add(!f.ObsStreaming && f.ObsNeedsSettingUp, Id.SetUpObs);
        Add(!f.ObsStreaming, Id.FillCamera);

        if (f.GoingLive)
        {
            Add(f.SignedIn, Id.YouTubeStream);
            Add(f.SignedIn && !f.ObsStreaming, Id.KeyIntoObs);
            Add(f.SignedIn, Id.Broadcast);
            Add(!f.ObsStreaming && f.ObsStartsWithGoLive, Id.ObsSends);
            Add(f.SignedIn && !f.ObsStreaming && f.ObsStartsWithGoLive, Id.YouTubeShows);
        }

        return steps;
    }
}

/// <summary>
/// What this laptop has learned about how long each step takes: the last
/// five times of each, newest last, in AppSettings.StreamStepHistoryMs.
/// Learned, not guessed, as On Air's countdown is (OnAirReadyHistoryMs).
/// </summary>
internal static class StreamStepHistory
{
    /// <summary>How many times of each step are kept.</summary>
    public const int Kept = 5;

    public static void Add(Dictionary<string, List<long>> history, StreamRun.Id id, TimeSpan took)
    {
        var key = id.ToString();

        if (!history.TryGetValue(key, out var times) || times is null)
        {
            times = new List<long>();
            history[key] = times;
        }

        times.Add((long)Math.Max(0, took.TotalMilliseconds));

        while (times.Count > Kept)
        {
            times.RemoveAt(0);
        }
    }

    /// <summary>
    /// How long the step usually takes here: the middle of its last five
    /// (a median, so one night on a slow venue line doesn't move it far).
    /// Null before it has been timed once.
    /// </summary>
    public static TimeSpan? Usual(IReadOnlyDictionary<string, List<long>>? history, StreamRun.Id id)
    {
        if (history is null || !history.TryGetValue(id.ToString(), out var times) || times is not { Count: > 0 })
        {
            return null;
        }

        var sorted = times.OrderBy(t => t).ToList();
        var mid = sorted.Count / 2;
        var ms = sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
        return TimeSpan.FromMilliseconds(ms);
    }
}

/// <summary>
/// One long run, timed: which steps it has done, which it is at, and how it
/// ended. Fed on the window's thread, in order (the flow's steps come through
/// the same in-order path as its words).
/// </summary>
internal sealed class StreamRunTracker
{
    /// <summary>A step of this run, with when it started and ended.</summary>
    public sealed record Step(StreamRun.Id Id, StreamRun.State State, DateTime StartUtc, DateTime? EndUtc, string Words)
    {
        public StreamRun.Info Info => StreamRun.For(Id);
    }

    private readonly List<Step> _steps = new();
    private IReadOnlyList<StreamRun.Id> _plan = [];

    // The step a run of one step starts at from its press, before the flow
    // has said anything. WHY (30 Nov 2026, the build's look-back): Set up OBS
    // pressed by hand measures the upload first, and the press's Set up OBS
    // step was taken as done when the measure began - learned at a few
    // milliseconds, so the next countdown promised a set-up in no time. Until
    // the flow says a step itself, the press's step is only a placeholder:
    // another step replaces it, unlearned.
    private bool _placeholder;

    // OBS was seen sending while the tail waited on YouTube (TailWatchObs).
    private bool _tailSawStreaming;

    /// <summary>A step ran to its end: how long it took, for the history.</summary>
    public event Action<StreamRun.Id, TimeSpan>? Learned;

    /// <summary>Something changed that the page draws (not each frame: a step starting, ending or changing state).</summary>
    public event Action? Changed;

    public StreamPageLayout.LongRun Kind { get; private set; }

    public DateTime StartUtc { get; private set; }

    /// <summary>The button's work is still going (from the press to the end of its work).</summary>
    public bool Working { get; private set; }

    /// <summary>
    /// The work is over but YouTube hasn't shown the stream yet (W13): the
    /// line, the lights and the filling button keep going (1 Dec 2026).
    /// </summary>
    public bool Tail => !Working && Current is { Id: StreamRun.Id.YouTubeShows, State: StreamRun.State.Running };

    /// <summary>When the run ended (the work and any tail), or null while it goes on.</summary>
    public DateTime? EndedUtc { get; private set; }

    public IReadOnlyList<Step> Steps => _steps;

    public IReadOnlyList<StreamRun.Id> Plan => _plan;

    /// <summary>The step under way, waiting on the person, or the one it stopped at; null before the first.</summary>
    public Step? Current => _steps.Count == 0 ? null : _steps[^1];

    /// <summary>How the run ended: Done, Person or Stopped. Null while it goes on.</summary>
    public StreamRun.State? Outcome { get; private set; }

    /// <summary>A long run started (a press). The one step of a run of one step starts with it.</summary>
    public void Start(StreamPageLayout.LongRun kind, DateTime now)
    {
        _steps.Clear();
        _plan = [];
        Kind = kind;
        StartUtc = now;
        Working = true;
        EndedUtc = null;
        Outcome = null;

        _placeholder = false;
        _tailSawStreaming = false;

        if (StreamRun.OnlyStep(kind) is { } only)
        {
            _plan = [only];
            _steps.Add(new Step(only, StreamRun.State.Running, now, null, string.Empty));
            _placeholder = true;
        }
        else if (kind == StreamPageLayout.LongRun.TestTheStream)
        {
            _steps.Add(new Step(StreamRun.Id.TestTheStream, StreamRun.State.Running, now, null, string.Empty));
            _placeholder = true;
        }

        Changed?.Invoke();
    }

    /// <summary>What Go live or Fix all expects to do (StreamRun.PlanFor).</summary>
    public void SetPlan(IReadOnlyList<StreamRun.Id> plan)
    {
        if (!Working)
        {
            return;
        }

        _plan = plan;
        Changed?.Invoke();
    }

    /// <summary>What the flow said about a step.</summary>
    public void Report(StreamRun.Report report, DateTime now)
    {
        // A step said after the run is over (a late report) changes nothing,
        // except the tail's own end.
        if (!Working && !Tail)
        {
            return;
        }

        var id = report.Id ?? Current?.Id;

        if (id is null)
        {
            // A stop before any step began (Go live refused at once): the run's first step stops.
            if (report.State is StreamRun.State.Stopped or StreamRun.State.Person)
            {
                var first = _plan.Count > 0 ? _plan[0] : StreamRun.Id.TurnOnVideo;
                _steps.Add(new Step(first, report.State, now, now, report.Words));
                Changed?.Invoke();
            }

            return;
        }

        var current = Current;

        // The press's own step, replaced by the first step the flow says (unless it's the same one).
        if (_placeholder && report.Id is not null)
        {
            _placeholder = false;

            if (current is not null && current.Id != id)
            {
                _steps.RemoveAt(_steps.Count - 1);
                current = Current;
            }
        }

        if (current is not null && current.Id == id)
        {
            if (current.State == report.State && current.Words == report.Words)
            {
                return;
            }

            // The same step, now in a new state (the person's turn, back to running, done, stopped).
            var ends = report.State is StreamRun.State.Done or StreamRun.State.Stopped;

            if (report.State == StreamRun.State.Done && current.State == StreamRun.State.Running)
            {
                Learned?.Invoke(current.Id, now - current.StartUtc);
            }

            _steps[^1] = current with { State = report.State, EndUtc = ends ? now : null, Words = report.Words };
            Changed?.Invoke();
            return;
        }

        // A new step starts: the one before it is done (it got this far).
        if (current is { State: StreamRun.State.Running or StreamRun.State.Person })
        {
            if (current.State == StreamRun.State.Running)
            {
                Learned?.Invoke(current.Id, now - current.StartUtc);
            }

            _steps[^1] = current with { State = StreamRun.State.Done, EndUtc = now };
        }

        // The planned steps it passed over were already true.
        var planned = _plan.ToList();
        var at = planned.IndexOf(id.Value);

        if (at >= 0)
        {
            for (var i = 0; i < at; i++)
            {
                if (_steps.All(s => s.Id != planned[i]))
                {
                    _steps.Insert(_steps.Count, new Step(planned[i], StreamRun.State.Already, now, now, string.Empty));
                }
            }
        }

        _steps.Add(new Step(id.Value, report.State, now, report.State is StreamRun.State.Done or StreamRun.State.Stopped ? now : null, report.Words));
        Changed?.Invoke();
    }

    /// <summary>The button's work is over. YouTube showing the stream may still be waited for (Tail).</summary>
    public void End(DateTime now)
    {
        if (!Working)
        {
            return;
        }

        Working = false;

        if (Tail)
        {
            Changed?.Invoke();
            return;
        }

        Finish(now);
    }

    /// <summary>The tail's end: YouTube shows the stream, or the limit passed (it says to check YouTube Studio).</summary>
    public void TailOver(bool shown, DateTime now, string? why = null)
    {
        if (!Tail)
        {
            return;
        }

        var tail = Current!;

        if (shown)
        {
            Learned?.Invoke(tail.Id, now - tail.StartUtc);
            _steps[^1] = tail with { State = StreamRun.State.Done, EndUtc = now };
        }
        else
        {
            _steps[^1] = tail with { State = StreamRun.State.Person, EndUtc = now, Words = StreamRun.TailWords(why) };
        }

        Finish(now);
    }

    /// <summary>
    /// The tail ends quietly: the stream was stopped (Stop, or OBS no longer
    /// sending), so there is nothing left for YouTube to show.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 page-1): the tail ended only when
    /// YouTube went live or its minute ran out, and Stop never touched it.
    /// A director who pressed Go live, saw the wrong camera and pressed Stop
    /// kept "Waiting on YouTube." and the sidebar's working dot for the rest
    /// of the minute, then got "YouTube hasn't shown the stream yet. Check
    /// YouTube Studio." in amber for another minute, about a stream they had
    /// ended on purpose. Now the step closes as done, with no words, nothing
    /// learned (YouTube never showed it, so the time means nothing) and no
    /// person's turn, and the run ends: nothing is left on the line.
    /// </remarks>
    public void TailDropped(DateTime now)
    {
        if (!Tail)
        {
            return;
        }

        _steps[^1] = Current! with { State = StreamRun.State.Done, EndUtc = now, Words = string.Empty };
        Finish(now);
    }

    /// <summary>
    /// What OBS is doing while the tail waits (each redraw): once OBS has been
    /// seen sending, OBS no longer sending ends the tail quietly
    /// (<see cref="TailDropped"/>). Before OBS is first seen sending nothing
    /// changes, because a stream OBS has only just been asked to start takes
    /// a moment to show as sending. For a caller that only knows "sending or
    /// not"; the page uses the overload that is told whether OBS said its
    /// stream stopped.
    /// </summary>
    public void TailWatchObs(bool obsStreaming, DateTime now) =>
        TailWatchObs(obsStreaming, obsSaidStopped: !obsStreaming, now);

    /// <summary>
    /// The same, ending the tail only when OBS, still connected, has said its
    /// stream is stopped (<paramref name="obsSaidStopped"/>).
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 lookback): "not sending" was read from
    /// the OBS link's state, and a short drop of the link reads "connecting",
    /// then "connected" before OBS has said whether it streams. So a Wi-Fi
    /// blip to the OBS PC in Go live's first minute ended the wait on
    /// YouTube as done, with no words, while OBS kept sending - and "YouTube
    /// hasn't shown the stream yet. Check YouTube Studio." was never said
    /// when YouTube didn't show it. A link that is down or just back is
    /// "don't know" now, and the wait carries on.
    /// </remarks>
    public void TailWatchObs(bool obsStreaming, bool obsSaidStopped, DateTime now)
    {
        if (!Tail)
        {
            return;
        }

        if (obsStreaming)
        {
            _tailSawStreaming = true;
            return;
        }

        if (_tailSawStreaming && obsSaidStopped)
        {
            TailDropped(now);
        }
    }

    private void Finish(DateTime now)
    {
        var last = Current;

        if (last is { State: StreamRun.State.Running })
        {
            Learned?.Invoke(last.Id, now - last.StartUtc);
            _steps[^1] = last with { State = StreamRun.State.Done, EndUtc = now };
            last = Current;
        }

        Outcome = last?.State switch
        {
            StreamRun.State.Stopped => StreamRun.State.Stopped,
            StreamRun.State.Person => StreamRun.State.Person,
            _ => StreamRun.State.Done,
        };
        EndedUtc = now;
        Changed?.Invoke();
    }
}

/// <summary>
/// WHAT THE PAGE DRAWS WHILE A LONG RUN GOES ON, at one moment (option H:
/// the lights, the button's learned fill, the patience line and its words).
/// A pure function of the run and the time, so a page shown half-way through
/// draws right at once, and the rules are tested without a window.
/// </summary>
internal static class StreamWaitLook
{
    /// <summary>Whose turn it is, as the line and the light draw it.</summary>
    public enum Turn { None, Working, Waiting, Person, Stopped }

    /// <summary>A working pass along the line, in seconds (rule 4: nothing faster than 1.1 s, no spinning).</summary>
    public const double WorkingPass = 2.4;

    /// <summary>A waiting breath, in seconds.</summary>
    public const double WaitingBreath = 2.6;

    /// <summary>Each dot's trip along a wire into the working part, in seconds; three are on the wire at once.</summary>
    public const double WorkingDot = 2.4;

    public const double WaitingDot = 3.6;

    /// <summary>How long a stop or a wait on the person stays drawn on the line after the run (the strip's words stay as long as they did).</summary>
    public static readonly TimeSpan EndShown = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The look at one moment.
    /// Line: whose turn, and where the glow is (0 to 1 along it while
    /// working; how bright it is at the right end while waiting).
    /// Link / LinkTurn / Dot: the light being worked on, and the dots'
    /// place on the wire into it (0 to 1).
    /// Fill / Caption: the main button while the work goes on.
    /// Ladder: the words under the header, which say more only as a step
    /// runs late. Moving: something is moving, so the page keeps its timer.
    /// </summary>
    public readonly record struct Look(
        Turn Line,
        double Glow,
        StreamChain.LinkId? Link,
        Turn LinkTurn,
        double Dot,
        bool ButtonShown,
        double Fill,
        string Caption,
        string Ladder,
        bool Moving)
    {
        public static readonly Look Nothing = new(Turn.None, 0, null, Turn.None, 0, false, 0, string.Empty, string.Empty, false);
    }

    public static Turn TurnOf(StreamRun.Who who) => who switch
    {
        StreamRun.Who.HeatCaller => Turn.Working,
        StreamRun.Who.Person => Turn.Person,
        _ => Turn.Waiting,
    };

    /// <summary>Who a waiting step is waiting on, as the ladder says it.</summary>
    public static string WaitingOn(StreamRun.Who who) => who switch
    {
        StreamRun.Who.Obs => "Waiting on OBS.",
        StreamRun.Who.YouTube => "Waiting on YouTube.",
        StreamRun.Who.Internet => "Waiting on the internet.",
        _ => string.Empty,
    };

    /// <summary>
    /// When a step counts as late: half again its usual time, never before
    /// 3 s. With nothing learned yet, half its limit, or 15 s with no limit.
    /// </summary>
    public static TimeSpan LateAfter(TimeSpan? usual, TimeSpan? bound)
    {
        var floor = TimeSpan.FromSeconds(3);

        if (usual is { } u)
        {
            var late = TimeSpan.FromTicks((long)(u.Ticks * 1.5));
            return late > floor ? late : floor;
        }

        return bound is { } b ? TimeSpan.FromTicks(Math.Max(floor.Ticks, b.Ticks / 2)) : TimeSpan.FromSeconds(15);
    }

    /// <summary>The ladder: the turn's words, then "Taking longer than usual" and why, then the limit.</summary>
    public static string Ladder(StreamRun.Info info, TimeSpan elapsed, TimeSpan? usual)
    {
        var lines = new List<string>();

        if (WaitingOn(info.Who) is { Length: > 0 } on)
        {
            lines.Add(on);
        }

        if (elapsed > LateAfter(usual, info.Bound))
        {
            lines.Add(("Taking longer than usual. " + info.Why).Trim());

            if (info.Bound is { } b)
            {
                lines.Add($"HeatCaller gives it up to {(int)b.TotalSeconds} s.");
            }
        }

        return string.Join(" ", lines);
    }

    /// <summary>
    /// The time left, in whole seconds, from what this laptop has learned:
    /// the step under way's usual time less what it has had, and the usual
    /// time of each planned step still to come. Null when any of them hasn't
    /// been timed yet, or the step under way has run past its usual time
    /// (then the button just names the step: no promise it can't keep).
    /// </summary>
    public static int? SecondsLeft(StreamRunTracker run, DateTime now, IReadOnlyDictionary<string, List<long>>? history)
    {
        if (run.Current is not { State: StreamRun.State.Running } current)
        {
            return null;
        }

        if (StreamStepHistory.Usual(history, current.Id) is not { } usual)
        {
            return null;
        }

        var had = now - current.StartUtc;

        if (had > usual)
        {
            return null;
        }

        var left = usual - had;

        foreach (var id in StillToCome(run))
        {
            if (StreamStepHistory.Usual(history, id) is not { } u)
            {
                return null;
            }

            left += u;
        }

        return Math.Max(1, (int)Math.Ceiling(left.TotalSeconds));
    }

    /// <summary>The planned steps after the one under way that haven't happened.</summary>
    private static IEnumerable<StreamRun.Id> StillToCome(StreamRunTracker run)
    {
        var current = run.Current?.Id;
        var plan = run.Plan;
        var at = current is null ? -1 : plan.ToList().IndexOf(current.Value);

        for (var i = at + 1; i < plan.Count; i++)
        {
            if (run.Steps.All(s => s.Id != plan[i]))
            {
                yield return plan[i];
            }
        }
    }

    /// <summary>
    /// How full the button is, 0 to 1. Honest (the On Air rule): the steps
    /// done count whole, the one under way counts at most 90% of its own
    /// share until it is actually done, and the steps to come count nothing.
    /// With learned times each step's share is its usual time; without, all
    /// steps share alike.
    /// </summary>
    public static double Fill(StreamRunTracker run, DateTime now, IReadOnlyDictionary<string, List<long>>? history)
    {
        var all = run.Steps.Select(s => s.Id).Concat(StillToCome(run)).ToList();

        if (all.Count == 0)
        {
            return 0;
        }

        var known = all.All(id => StreamStepHistory.Usual(history, id) is not null);
        double Share(StreamRun.Id id) => known ? Math.Max(0.2, StreamStepHistory.Usual(history, id)!.Value.TotalSeconds) : 1;
        var total = all.Sum(Share);
        var done = 0.0;

        foreach (var s in run.Steps)
        {
            if (s.State is StreamRun.State.Done or StreamRun.State.Already)
            {
                done += Share(s.Id);
            }
            else if (s.State == StreamRun.State.Running)
            {
                var part = known ? Math.Min((now - s.StartUtc).TotalSeconds / Share(s.Id), 0.9) : 0.5;
                done += Share(s.Id) * Math.Max(0, part);
            }
        }

        return Math.Clamp(done / total, 0, 1);
    }

    /// <summary>The main button's words while the work goes on.</summary>
    public static string Caption(StreamRunTracker run, DateTime now, IReadOnlyDictionary<string, List<long>>? history)
    {
        if (run.Current is not { } current)
        {
            return "Getting ready...";
        }

        var label = current.Info.Label;

        if (current.State == StreamRun.State.Person)
        {
            return label + ": your turn";
        }

        return SecondsLeft(run, now, history) is { } left
            ? $"About {left} s · {label}"
            : label + "...";
    }

    /// <summary>The look at <paramref name="now"/>. <paramref name="motion"/> false is Windows' "Show animations" off: nothing travels or breathes.</summary>
    public static Look At(StreamRunTracker run, DateTime now, IReadOnlyDictionary<string, List<long>>? history, bool motion)
    {
        if (run.Current is not { } current)
        {
            return run.Working ? Look.Nothing with { ButtonShown = true, Caption = "Getting ready...", Moving = motion } : Look.Nothing;
        }

        // Over: a stop or a wait on the person stays as a still line for a minute; a run that went well leaves nothing.
        if (!run.Working && !run.Tail)
        {
            if (run.EndedUtc is { } ended && now - ended < EndShown && run.Outcome is StreamRun.State.Stopped or StreamRun.State.Person)
            {
                var turn = run.Outcome == StreamRun.State.Stopped ? Turn.Stopped : Turn.Person;
                return Look.Nothing with { Line = turn, Glow = 1, Link = current.Info.Link, LinkTurn = turn, Ladder = current.Id == StreamRun.Id.YouTubeShows ? current.Words : string.Empty };
            }

            return Look.Nothing;
        }

        var info = current.Info;
        var turnNow = current.State switch
        {
            StreamRun.State.Person => Turn.Person,
            StreamRun.State.Stopped => Turn.Stopped,
            _ => TurnOf(info.Who),
        };
        var elapsed = now - current.StartUtc;
        var seconds = Math.Max(0, (now - run.StartUtc).TotalSeconds);
        var moves = motion && turnNow is Turn.Working or Turn.Waiting;

        // Working: the glow travels the line, edge to edge. Waiting: it sits at the right end and breathes.
        var glow = turnNow switch
        {
            Turn.Working => motion ? seconds % WorkingPass / WorkingPass : 1,
            Turn.Waiting => motion ? 0.5 - 0.5 * Math.Cos(2 * Math.PI * seconds / WaitingBreath) : 1,
            _ => 1,
        };
        var dotTrip = turnNow == Turn.Working ? WorkingDot : WaitingDot;
        var dot = moves ? seconds % dotTrip / dotTrip : 0;
        var usual = StreamStepHistory.Usual(history, current.Id);
        var ladder = current.State == StreamRun.State.Running ? Ladder(info, elapsed, usual) : string.Empty;

        // The filling button to the end of the run, the wait on YouTube
        // included (StreamPageLayout.GoingShown, 1 Dec 2026).
        var button = StreamPageLayout.GoingShown(run.Working, run.Tail);

        return new Look(
            turnNow,
            glow,
            info.Link,
            turnNow,
            dot,
            button,
            button ? Fill(run, now, history) : 0,
            button ? Caption(run, now, history) : string.Empty,
            ladder,
            moves);
    }
}
