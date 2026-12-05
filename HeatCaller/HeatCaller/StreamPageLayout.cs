namespace HeatCaller;

/// <summary>
/// THE STREAM PAGE'S LAYOUT RULES (29 Nov 2026, Asher: "it's a mess right
/// now ... it's confusing"; plans/stream-tab-redesign-plan.md, option H).
/// The page used to show the same status in the signal path, a callout,
/// Every link and each card's own line, with setup and the night mixed on
/// one long scroll. Now: what people see and the graphics at the top, a
/// guide (set-up, or the fix guide for a problem later on), and one row per
/// part of the stream that opens to its settings.
///
/// Pure: what's shown comes from <see cref="StreamChain"/>'s six statuses
/// (Race Control's STREAM block reads the same six, unchanged - plan L4,
/// L20) and a few facts; time is passed in.
/// </summary>
internal static class StreamPageLayout
{
    /// <summary>The page's rows, top to bottom.</summary>
    public enum Row { CameraAndObs, Graphics, Sound, YouTube, Upload, Phones }

    /// <summary>The set-up guide's steps, in order (plan section 10).</summary>
    public enum Step { TurnOn, YouTube, Graphics, CameraAndObs, Sound, Test }

    public static readonly IReadOnlyList<Row> AllRows = [Row.CameraAndObs, Row.Graphics, Row.Sound, Row.YouTube, Row.Upload, Row.Phones];

    public static readonly IReadOnlyList<Step> AllSteps = [Step.TurnOn, Step.YouTube, Step.Graphics, Step.CameraAndObs, Step.Sound, Step.Test];

    /// <summary>One row as drawn: its light, its one line, and its fix.</summary>
    public sealed record RowLook(Row Row, string Name, StreamChain.Light Light, string Words, StreamChain.Fix Fix);

    /// <summary>What the Graphics row is worked out from.</summary>
    /// <param name="ObsPcKeptOut">
    /// OBS is on another PC and Windows (or something between the PCs) keeps
    /// it from the graphics: the row says so, with the fix (1 Dec 2026,
    /// NetworkReach). Empty when it isn't.
    /// </param>
    public sealed record GraphicsFacts(bool VideoOn, bool ServerRunning, string LookName, bool FollowsTheRace, int Showing, int Of, string ObsPcKeptOut = "", StreamChain.Fix ObsPcFix = StreamChain.Fix.None);

    public static string RowName(Row row) => row switch
    {
        Row.CameraAndObs => "Camera and OBS",
        Row.Graphics => "Graphics",
        Row.Sound => "Sound",
        Row.YouTube => "YouTube",
        Row.Upload => "Upload",
        Row.Phones => "Drivers' phones",
        _ => string.Empty,
    };

    public static string StepName(Step step) => step switch
    {
        Step.TurnOn => "Turn it on",
        Step.YouTube => "YouTube",
        Step.Graphics => "Graphics",
        Step.CameraAndObs => "Camera and OBS",
        Step.Sound => "Sound",
        Step.Test => "Test the stream",
        _ => string.Empty,
    };

    /// <summary>
    /// The six rows from the chain's six links: OBS to YouTube is the Upload
    /// row; HeatCaller (races lined up with the video) folds into Drivers'
    /// phones, the worse of the two shown (plan L20). Graphics is its own.
    /// </summary>
    public static IReadOnlyList<RowLook> Rows(IReadOnlyList<StreamChain.Status> chain, GraphicsFacts graphics)
    {
        StreamChain.Status? Link(StreamChain.LinkId id) => chain.FirstOrDefault(s => s.Link == id);

        RowLook From(Row row, StreamChain.Status? s) =>
            s is null ? new RowLook(row, RowName(row), StreamChain.Light.Off, string.Empty, StreamChain.Fix.None)
                : new RowLook(row, RowName(row), s.Light, s.Words, s.Fix);

        var heatCaller = Link(StreamChain.LinkId.HeatCaller);
        var phones = Link(StreamChain.LinkId.Phones);
        var phonesShown = heatCaller is not null && phones is not null && Rank(heatCaller.Light) > Rank(phones.Light) ? heatCaller : phones;

        return
        [
            From(Row.CameraAndObs, Link(StreamChain.LinkId.CameraAndObs)),
            GraphicsRow(graphics),
            From(Row.Sound, Link(StreamChain.LinkId.Sound)),
            From(Row.YouTube, Link(StreamChain.LinkId.YouTube)),
            From(Row.Upload, Link(StreamChain.LinkId.ObsToYouTube)),
            From(Row.Phones, phonesShown),
        ];
    }

    /// <summary>
    /// The row a light on the signal path opens (30 Nov 2026, Asher: "add the
    /// ability to click on one of the six streaming circles and have the
    /// screen open to that step"): the same row Rows draws that link in. OBS
    /// to YouTube is the Upload row; HeatCaller folds into Drivers' phones.
    /// </summary>
    public static Row RowForLink(StreamChain.LinkId link) => link switch
    {
        StreamChain.LinkId.CameraAndObs => Row.CameraAndObs,
        StreamChain.LinkId.Sound => Row.Sound,
        StreamChain.LinkId.ObsToYouTube => Row.Upload,
        StreamChain.LinkId.YouTube => Row.YouTube,
        _ => Row.Phones,
    };

    /// <summary>
    /// Pure (bug hunt 31 P4): the row a fix pressed belongs to, for the
    /// night's list - the amber or red row showing that fix, else the row it
    /// usually belongs to.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 31 P4): this was a fixed table, but the same
    /// fix shows on more than one row - Go live on YouTube (YouTube ended the
    /// broadcast) and on Upload (OBS gave up), the club's stream key on
    /// Upload, Lower the quality on Camera and OBS, YouTube and Drivers'
    /// phones. So the row that had the problem closed with no "(fixed by)",
    /// and the note waited on the wrong row to be pinned on its next problem,
    /// whatever fixed that. The row showing the fix gets it now.
    /// </remarks>
    public static Row RowForFix(IReadOnlyList<RowLook> rows, StreamChain.Fix fix) =>
        rows.FirstOrDefault(r => r.Fix == fix && r.Light is StreamChain.Light.Red or StreamChain.Light.Amber)?.Row
        ?? fix switch
        {
            StreamChain.Fix.SignInToYouTube or StreamChain.Fix.UseClubStreamKey => Row.YouTube,
            StreamChain.Fix.LowerQuality => Row.Upload,

            // Bug hunt 26 #3: the Sound light's own fix belongs to the Sound row, not Camera and OBS.
            StreamChain.Fix.TurnOnStreamSound => Row.Sound,
            StreamChain.Fix.PasteLink or StreamChain.Fix.CheckLinkAgain or StreamChain.Fix.TurnOnPublishing => Row.Phones,
            _ => Row.CameraAndObs,
        };

    /// <summary>The Graphics row: the look's name and how much of it shows; amber when the phone pages server (where the graphics come from) is off.</summary>
    public static RowLook GraphicsRow(GraphicsFacts g)
    {
        if (!g.VideoOn)
        {
            return new RowLook(Row.Graphics, RowName(Row.Graphics), StreamChain.Light.Off, "Race video is off.", StreamChain.Fix.None);
        }

        if (!g.ServerRunning)
        {
            return new RowLook(Row.Graphics, RowName(Row.Graphics), StreamChain.Light.Amber,
                "The graphics come from the phone pages server, which isn't running.", StreamChain.Fix.StartWebServer);
        }

        if (g.ObsPcKeptOut.Length > 0)
        {
            return new RowLook(Row.Graphics, RowName(Row.Graphics), StreamChain.Light.Amber, g.ObsPcKeptOut, g.ObsPcFix);
        }

        // WHY (1 Dec 2026, bug hunt 32 lookback OL3): the Results table has
        // no graphics, so this read "Results table · 0 of 0 graphics
        // showing", next to Look: saying it has none of its own.
        var how = g.FollowsTheRace ? "follows the race by itself"
            : g.Of == 0 ? "no graphics of its own"
            : $"{g.Showing} of {g.Of} graphics showing";
        return new RowLook(Row.Graphics, RowName(Row.Graphics), StreamChain.Light.Green, $"{g.LookName} · {how}", StreamChain.Fix.None);
    }

    /// <summary>Red over amber over green over off.</summary>
    public static int Rank(StreamChain.Light light) => light switch
    {
        StreamChain.Light.Red => 3,
        StreamChain.Light.Amber => 2,
        StreamChain.Light.Green => 1,
        _ => 0,
    };

    // ---------------------------------------------------------------- the set-up guide

    /// <summary>What the set-up guide's steps are worked out from.</summary>
    public sealed record GuideFacts
    {
        public bool VideoOn { get; init; }

        /// <summary>Signed in with YouTube, or the club chose to paste a link each night.</summary>
        public bool YouTubeChosen { get; init; }

        public bool ServerRunning { get; init; }

        /// <summary>OBS on another PC is kept from the graphics (NetworkReach): the Graphics step isn't done until it gets them (1 Dec 2026, plan L9).</summary>
        public bool ObsPcKeptOut { get; init; }

        public StreamChain.Light Camera { get; init; }
        public StreamChain.Light Sound { get; init; }

        /// <summary>Test the stream passed, or a night has been streamed before.</summary>
        public bool Tested { get; init; }
    }

    /// <summary>Whether a step is done right now.</summary>
    public static bool StepGreen(Step step, GuideFacts f) => step switch
    {
        Step.TurnOn => f.VideoOn,
        Step.YouTube => f.VideoOn && f.YouTubeChosen,
        Step.Graphics => f.VideoOn && f.ServerRunning && !f.ObsPcKeptOut,
        Step.CameraAndObs => f.VideoOn && f.Camera == StreamChain.Light.Green,
        // Sound is done when it works, or when the club streams without HeatCaller's sound (that link has nothing to say then).
        Step.Sound => f.VideoOn && f.Sound is StreamChain.Light.Green,
        Step.Test => f.Tested,
        _ => false,
    };

    /// <summary>
    /// The steps done: the ones saved as done, plus any green now. "Set up"
    /// is each step green once on this laptop, not green right now (plan
    /// section 10), so a closed OBS on a later night is a red row, not an
    /// unfinished guide. An existing club starts from what's green now.
    /// </summary>
    public static IReadOnlySet<Step> Done(IEnumerable<string> saved, GuideFacts now)
    {
        var done = new HashSet<Step>();

        foreach (var name in saved)
        {
            if (Enum.TryParse<Step>(name, out var step))
            {
                done.Add(step);
            }
        }

        foreach (var step in AllSteps.Where(s => StepGreen(s, now)))
        {
            done.Add(step);
        }

        return done;
    }

    /// <summary>Set up: every step done once.</summary>
    public static bool SetUp(IReadOnlySet<Step> done) => AllSteps.All(done.Contains);

    /// <summary>The first step not done yet, or null when set up.</summary>
    public static Step? FirstToDo(IReadOnlySet<Step> done) => AllSteps.Cast<Step?>().FirstOrDefault(s => !done.Contains(s!.Value));

    /// <summary>The row a step opens (Turn it on and Test the stream have none: the guide's own button does them).</summary>
    public static Row? RowFor(Step step) => step switch
    {
        Step.YouTube => Row.YouTube,
        Step.Graphics => Row.Graphics,
        Step.CameraAndObs => Row.CameraAndObs,
        Step.Sound => Row.Sound,
        _ => null,
    };

    /// <summary>The step a row belongs to, so opening a row moves the guide (Upload and Drivers' phones set themselves up: no step).</summary>
    public static Step? StepFor(Row row) => row switch
    {
        Row.YouTube => Step.YouTube,
        Row.Graphics => Step.Graphics,
        Row.CameraAndObs => Step.CameraAndObs,
        Row.Sound => Step.Sound,
        _ => null,
    };

    /// <summary>What the guide says to do now, for a step.</summary>
    public static string StepWords(Step step) => step switch
    {
        Step.TurnOn => "Turn on race video: HeatCaller then streams the night to YouTube and puts each race's moment on drivers' pages.",
        Step.YouTube => "Sign in with YouTube, so Go live makes tonight's broadcast by itself. Or paste a link each night instead.",
        Step.Graphics => "Pick the look for the stream. You can change this later; it shows on the demo race until the camera's in.",
        Step.CameraAndObs => "HeatCaller starts OBS, sets it up and picks the camera. Check the camera picture above is the track.",
        Step.Sound => "Stream sound: the announcer, the effects and only music that's safe to stream go to YouTube.",
        Step.Test => "Test the stream checks the whole chain in about a minute, and gives you a link to watch on your phone.",
        _ => string.Empty,
    };

    /// <summary>"3 of 6 done".</summary>
    public static string Progress(IReadOnlySet<Step> done) => $"{AllSteps.Count(done.Contains)} of {AllSteps.Count} done";

    // ---------------------------------------------------------------- the fix guide (plan F1-F9)

    /// <summary>One step of the fix guide.</summary>
    public sealed record FixStep(Row Row, string Words, StreamChain.Fix Fix, bool ByItself, Row? WaitsFor);

    /// <summary>
    /// A link must be wrong this long before the fix guide opens (F6), so OBS
    /// starting up or a one-second Wi-Fi blip doesn't flash it.
    /// </summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(5);

    /// <summary>The longer grace while HeatCaller's first minute connects everything.</summary>
    public static readonly TimeSpan StartingUpGrace = TimeSpan.FromSeconds(10);

    /// <summary>F6: open for a link wrong since <paramref name="badSinceUtc"/>?</summary>
    public static bool ShouldOpen(DateTime? badSinceUtc, DateTime nowUtc, bool startingUp) =>
        badSinceUtc is { } since && nowUtc - since >= (startingUp ? StartingUpGrace : Grace);

    /// <summary>Fixes HeatCaller can do by itself (F3): one press does all of them in order.</summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 page-3): Restart camera and Check the
    /// link again were counted here, so a lens cap and the phone pages server
    /// off gave "Fix both: does them in order". But Fix both / Fix all runs
    /// only what Go live does before YouTube (FixWhatItCanAsync), which never
    /// restarts the camera or checks the link, so the camera row was still
    /// amber after the press. Every fix left here is one that run does; the
    /// other two are their own button, one press each.
    /// </remarks>
    public static bool FixesItself(StreamChain.Fix fix) => fix is StreamChain.Fix.StartObs
        or StreamChain.Fix.SetUpObs
        or StreamChain.Fix.StartWebServer
        or StreamChain.Fix.FindCameras
        or StreamChain.Fix.LetObsPcIn;

    /// <summary>
    /// F1: one step per row that's wrong (and past its grace), in row order.
    /// Rows that need OBS wait for the Camera and OBS step while OBS itself
    /// is the problem.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 27 L10): any amber or red Camera and OBS
    /// row held the Sound, Upload and Graphics steps back, so a black camera
    /// (the lens cap on) with Stream sound off showed "Sound: ... (checked
    /// once Camera and OBS is fixed)" and no Turn on Stream sound button,
    /// though OBS was there to take it. They wait now only while OBS itself
    /// can't be reached or isn't set up (<paramref name="obsItselfWrong"/>,
    /// ObsItselfWrong). That can't be told from the row: Fix.None sits on
    /// "Connecting to OBS" and on a camera that is unplugged alike, and the
    /// row names the camera before it says OBS isn't set up.
    /// </remarks>
    /// <param name="obsItselfWrong">OBS can't be reached or isn't set up (ObsItselfWrong).</param>
    public static IReadOnlyList<FixStep> FixSteps(IReadOnlyList<RowLook> rows, Func<Row, bool> pastGrace, bool obsItselfWrong)
    {
        var wrong = rows.Where(r => r.Light is StreamChain.Light.Red or StreamChain.Light.Amber && pastGrace(r.Row)).ToList();
        var obsWrong = obsItselfWrong && wrong.Any(r => r.Row == Row.CameraAndObs);

        return wrong.Select(r => new FixStep(
            r.Row,
            r.Words,
            r.Fix,
            FixesItself(r.Fix),
            obsWrong && r.Row is Row.Sound or Row.Upload or Row.Graphics ? Row.CameraAndObs : null)).ToList();
    }

    /// <summary>
    /// OBS itself can't be reached (not open, not installed, not watched,
    /// connecting, refused, too old...) or isn't set up with HeatCaller's
    /// scenes and parts: the steps that need OBS wait for it (FixSteps).
    /// A camera problem with OBS there and set up is not this.
    /// </summary>
    public static bool ObsItselfWrong(StreamChain.Input i) =>
        i.Obs is not (StreamChain.ObsState.Connected or StreamChain.ObsState.Streaming) || !i.ObsSetUp;

    /// <summary>F2: the rows still fine, said in one line.</summary>
    public static string StillFine(IReadOnlyList<RowLook> rows)
    {
        var fine = rows.Where(r => r.Light == StreamChain.Light.Green).Select(r => r.Name).ToList();
        return fine.Count == 0 ? string.Empty : "Still fine: " + string.Join(" · ", fine);
    }

    /// <summary>"2 things need you before going live" / "...while live".</summary>
    public static string FixTitle(int count, bool live) =>
        (count == 1 ? "1 thing needs you" : $"{count} things need you") + (live ? " while live" : " before going live");

    // ---------------------------------------------------------------- the one main button (rule 4, F3, F5)

    public enum MainAction { TurnOn, GoLive, Fix, FixAll, BeRightBack, Stop }

    /// <summary>What the main button reads and does.</summary>
    public sealed record MainButton(string Text, MainAction Action, StreamChain.Fix Fix = StreamChain.Fix.None);

    /// <summary>
    /// The page's one main button. Video off: Turn it on. Live with what
    /// viewers see broken (F5): Be right back, unless it's on already. Live
    /// otherwise: Stop. Not live with problems: Fix both / Fix all N when
    /// HeatCaller can do every one (F3), else the first step's own fix.
    /// Otherwise Go live.
    /// </summary>
    public static MainButton MainButtonFor(bool videoOn, bool live, bool beRightBackOn, IReadOnlyList<FixStep> steps, bool viewersSeeIt)
    {
        if (!videoOn)
        {
            return new MainButton("Turn it on", MainAction.TurnOn);
        }

        // YouTube ended the broadcast while OBS sends: nobody sees the stream
        // until a new one is made, and Be right back wouldn't reach them.
        if (live && steps.FirstOrDefault(s => s.Fix == StreamChain.Fix.GoLiveAgain) is { } again)
        {
            return new MainButton(StreamPageControl.FixWords(again.Fix), MainAction.Fix, again.Fix);
        }

        if (live)
        {
            return viewersSeeIt && !beRightBackOn
                ? new MainButton("Be right back", MainAction.BeRightBack)
                : new MainButton("Stop", MainAction.Stop);
        }

        if (steps.Count == 0)
        {
            return new MainButton("Go live", MainAction.GoLive);
        }

        if (steps.Count >= 2 && steps.All(s => s.ByItself))
        {
            return new MainButton(steps.Count == 2 ? "Fix both" : $"Fix all {steps.Count}", MainAction.FixAll);
        }

        // WHY (1 Dec 2026, bug hunt 32 P3): a step waiting on Camera and OBS
        // (its own button hidden, "checked once Camera and OBS is fixed") was
        // still taken here, so with OBS closed or not set up the big button
        // said Turn on Stream sound, not Start OBS or Set up OBS, the guide's
        // own step 1. A waiting step is never the main button's.
        var first = steps.FirstOrDefault(s => !s.ByItself && s.WaitsFor is null && s.Fix != StreamChain.Fix.None)
                    ?? steps.FirstOrDefault(s => s.WaitsFor is null)
                    ?? steps[0];
        return first.Fix == StreamChain.Fix.None
            ? new MainButton("Go live", MainAction.GoLive)
            : new MainButton(StreamPageControl.FixWords(first.Fix), MainAction.Fix, first.Fix);
    }

    /// <summary>
    /// Whether the Stop button beside the main button shows: while live
    /// (unless the main button is Stop itself), and while YouTube is still
    /// live with a broadcast left on since yesterday.
    /// WHY (30 Nov 2026, bug hunt 26 #12, lookback): Stop only showed while
    /// the page counted as live - OBS streaming, or a piece open. A
    /// broadcast left on since yesterday is neither: with OBS closed or out
    /// of reach, the YouTube light said "Press Stop to end it, then Go live
    /// for tonight's" and there was no Stop anywhere on the page. It shows
    /// now for as long as that is true, with race video on or off.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, Asher: "the moving go live button isn't visible
    /// through the whole thing"): <paramref name="going"/> is the filling
    /// button standing in for the main button. It now stays up to the end
    /// of Go live, live or not, so when the main button would be Stop, Stop
    /// shows here beside it instead.
    /// </remarks>
    public static bool StopShown(bool live, bool yesterdaysStillLive, MainAction main, bool going = false) =>
        (live || yesterdaysStillLive) && (main != MainAction.Stop || going);

    /// <summary>
    /// Whether the filling button stands in for the main button: from the
    /// press until YouTube shows the stream (the run's work and its tail),
    /// whatever the main button would say.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, Asher: "the moving go live button isn't visible
    /// through the whole thing. It disappeared."): it was never shown in
    /// place of Stop, and not in the tail. Go live's last two steps start
    /// OBS streaming, which makes the page live and the main button Stop,
    /// so the filling button vanished at about 80%, with "OBS sends" and
    /// "YouTube live" still to come, and Stop stood in its place.
    /// </remarks>
    public static bool GoingShown(bool working, bool tail) => working || tail;

    /// <summary>
    /// Pure (bug hunt 30 P1): Go live's wait on YouTube ends, quietly, when
    /// YouTube has ended the broadcast while OBS sends: there is nothing
    /// left for YouTube to show, and Go live (a new broadcast) is the fix.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 30 P1): the wait ended only on "live", on
    /// OBS stopping or after its minute. A broadcast YouTube ended inside
    /// that minute left the filling button counting down to "YouTube live"
    /// in place of the main button, so the Go live that makes a new
    /// broadcast stayed hidden for up to a minute while viewers saw
    /// nothing, and then the line said to check YouTube Studio.
    /// </remarks>
    public static bool WaitGivesWayToGoLiveAgain(DateTime? youTubeEndedUtc) => youTubeEndedUtc is not null;

    /// <summary>How long a press of Be right back holds off the next one (bug hunt 30 P3).</summary>
    public static readonly TimeSpan BeRightBackHold = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Pure (bug hunt 30 P3): whether a press of Be right back (the main
    /// button's or the small one's) does anything, given when the last one
    /// that did was.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 30 P3): each Click turned Be right back
    /// on or off, and a double-click is two Clicks (the main button still
    /// reads Be right back until the next once-a-second draw). So a
    /// director who double-clicked it on a black camera had OBS flash Be
    /// right back and put viewers straight back on the broken picture,
    /// with "Back to the race." on the line. A second press inside the
    /// hold, longer than a double-click and the draw, is let be.
    /// </remarks>
    public static bool BeRightBackPressCounts(DateTime? lastPressUtc, DateTime nowUtc) =>
        lastPressUtc is not { } last || nowUtc - last >= BeRightBackHold || nowUtc < last;

    /// <summary>
    /// Pure (bug hunt 31 P1): whether a Stop on the main button counts, given
    /// when a press of Be right back last did something.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 31 P1): with Be right back on, the main
    /// button reads Stop from the next once-a-second draw (MainButtonFor), and
    /// a press goes by what the button read at that draw. So when the draw
    /// fell between the two clicks of a double-click on Be right back, the
    /// second click was a Stop and the hold above never saw it: the director
    /// got "Stop tonight's stream?" straight away, one Enter from ending it.
    /// A main-button Stop inside the same hold is let be too.
    /// </remarks>
    public static bool MainStopPressCounts(DateTime? lastBeRightBackUtc, DateTime nowUtc) =>
        BeRightBackPressCounts(lastBeRightBackUtc, nowUtc);

    /// <summary>
    /// Pure (bug hunt 32 P2): whether a press of a scene button under What
    /// people see counts, given when a press of Be right back (or of Racing
    /// taking it off) last did something. Inside the same hold it is the
    /// second click of a double-click and is let be.
    /// </summary>
    public static bool ScenePressCounts(DateTime? lastBeRightBackUtc, DateTime nowUtc) =>
        BeRightBackPressCounts(lastBeRightBackUtc, nowUtc);

    /// <summary>
    /// Pure (bug hunt 30 P4): whether what the rows say now counts towards
    /// the night's problem list - live, and not Test the stream's own
    /// stream (while it runs, or while it is still ending after).
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 30 P4): the page counts OBS sending as
    /// live, so a test in the afternoon put its problems into the Stream
    /// ended guide's "problems tonight" after the night's real stream.
    /// </remarks>
    public static bool CountsTowardsTheNight(bool live, LongRun runKind, bool runWorking, DateTime? runEndedUtc, DateTime nowUtc) =>
        live && !(runKind == LongRun.TestTheStream
                  && (runWorking || runEndedUtc is not { } ended || nowUtc - ended < StreamNightFlow.TestEndsWithin));

    /// <summary>
    /// F5: a problem viewers are looking at right now - the picture black or
    /// frozen, or the stream to YouTube in trouble. WHY (29 Nov 2026, Asher's
    /// screen): any Camera and OBS problem counted, so "OBS skipped 10% of
    /// frames" made Be right back the main button with "Viewers see it now",
    /// while viewers were watching the race.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 26 #8): a black or frozen picture counted
    /// at any time, though the Camera and OBS light and the automatic Be
    /// right back only count it while racing. Between races, a camera on an
    /// empty track is a still picture: the main button turned from Stop to
    /// Be right back with every light green, and with any other row amber
    /// the guide said "The camera picture froze N seconds ago. Viewers see
    /// it now." Now the picture counts only while racing; the Upload row
    /// counts at any time, as before.
    /// </remarks>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 26, merged with the camera watch): #8
    /// rested on the Camera and OBS light counting the picture only while
    /// racing. The camera watch then made that light red for an unplugged
    /// camera, a black picture, and OBS giving no picture of the camera,
    /// whenever the stream is on - and this still said viewers did not see
    /// it: a red light, with Stop as the main button and no "Viewers see it
    /// now". This also knew nothing of the plug or the failing pictures. A
    /// camera that isn't plugged in, a black picture and failing pictures
    /// now count at any time (the page asks only while live); a FROZEN
    /// picture still counts only while racing, since a camera on an empty
    /// track between races is a still picture.
    /// </remarks>
    /// <param name="cameraUnplugged">StreamChain.Input.CameraUnplugged, as the light reads it.</param>
    /// <param name="cameraShotsFailing">StreamChain.Input.CameraShotsFailing, as the light reads it.</param>
    public static bool ViewersSeeIt(IReadOnlyList<FixStep> steps, StreamChain.Picture picture, bool racing, bool cameraUnplugged = false, bool cameraShotsFailing = false) =>
        PictureCounts(picture, racing, cameraUnplugged, cameraShotsFailing)
        || steps.Any(s => s.Row is Row.Upload);

    /// <summary>
    /// Whether the camera's picture is itself something viewers see wrong
    /// (ViewersSeeIt's picture half): a camera that isn't plugged in,
    /// failing pictures, a black picture, or a frozen one while racing.
    /// </summary>
    public static bool PictureCounts(StreamChain.Picture picture, bool racing, bool cameraUnplugged, bool cameraShotsFailing) =>
        cameraUnplugged
        || cameraShotsFailing
        || picture is StreamChain.Picture.Black
        || (racing && picture is StreamChain.Picture.Frozen);

    /// <summary>
    /// The step the fix guide leads with: while live with a problem viewers
    /// see, that problem - the Camera and OBS step when the picture is why,
    /// else the Upload step; otherwise the first step in page order.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 #P1): the guide's title while live was
    /// always the first wrong row in page order, so an amber Sound row
    /// ("OBS takes this laptop's whole sound...") or "OBS skipped N% of
    /// frames" became the title above "Viewers see it now. Put Be right back
    /// on while you fix it.", while the upload trouble viewers were really
    /// looking at sat second in the list.
    /// </remarks>
    public static FixStep? LeadStep(IReadOnlyList<FixStep> steps, bool liveAndViewersSeeIt, bool pictureCounts)
    {
        if (steps.Count == 0)
        {
            return null;
        }

        if (!liveAndViewersSeeIt)
        {
            return steps[0];
        }

        return (pictureCounts ? steps.FirstOrDefault(s => s.Row == Row.CameraAndObs) : null)
               ?? steps.FirstOrDefault(s => s.Row == Row.Upload)
               ?? steps[0];
    }

    /// <summary>
    /// The fix guide's second line: viewers see it, else that the main
    /// button does the steps in order, else that each ticks off.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 #P2): "{main} does them in order and
    /// stops only if one needs you." showed whenever every step was one
    /// HeatCaller could do - also while live, with the main button reading
    /// Stop or Be right back. Following it ended the stream. It shows only
    /// when the main button is Fix both / Fix all now.
    /// </remarks>
    public static string FixGuideSub(bool viewersSeeItNow, MainButton main) =>
        viewersSeeItNow ? "Viewers see it now. Put Be right back on while you fix it."
        : main.Action == MainAction.FixAll ? $"{main.Text} does them in order and stops only if one needs you."
        : "Each step ticks off as it turns green.";

    /// <summary>
    /// Whether the small Go live beside the main button shows: race video on,
    /// not live, and the main button a fix - unless that fix is Go live itself.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 #P7): after OBS gave up on YouTube the
    /// main button's fix is Go live (Fix.GoLiveAgain), and the small Go live
    /// showed beside it as well: two identical "Go live" buttons.
    /// </remarks>
    public static bool SmallGoLiveShown(bool videoOn, bool live, MainButton main) =>
        videoOn && !live && (main.Action is MainAction.Fix or MainAction.FixAll) && main.Fix != StreamChain.Fix.GoLiveAgain;

    /// <summary>
    /// The picture the fix guide's first line may name ("went black", "froze")
    /// by the same rule as ViewersSeeIt (bug hunt 26 #8, merged with the
    /// camera watch): none while the camera isn't plugged in (the light's
    /// own words say that, and an old picture may still read frozen); black
    /// at any time; frozen only while racing. Pure.
    /// </summary>
    public static StreamChain.Picture PictureViewersSee(StreamChain.Picture picture, bool racing, bool cameraUnplugged) =>
        cameraUnplugged ? StreamChain.Picture.Unknown
        : picture is StreamChain.Picture.Black ? picture
        : racing && picture is StreamChain.Picture.Frozen ? picture
        : StreamChain.Picture.Unknown;

    /// <summary>
    /// F4: whether the last problem has just been fixed, so the guide says
    /// "Fixed: everything's working again" for ten seconds.
    /// WHY (30 Nov 2026, bug hunt 26 #34): the count of problems dropping to
    /// none was taken for a fix whatever emptied it. Turning race video off
    /// (every light goes off) and the stream stopping or starting (lights
    /// that only matter one side of it go off) both showed "Fixed:
    /// everything's working again. Go live when you're ready." with nothing
    /// fixed. Only a drop with race video still on, and the stream neither
    /// started nor stopped at that moment, is a fix.
    /// </summary>
    public static bool JustFixed(int problemsBefore, int problemsNow, bool videoOn, bool wasLive, bool live) =>
        problemsBefore > 0 && problemsNow == 0 && videoOn && wasLive == live;

    /// <summary>
    /// Pure (bug hunt 32 P5): the line of lights' part of the page's draw
    /// key: each link and its light, never its words (bug hunt 26 #31: words
    /// carrying "checked N s ago" drew the whole page every second).
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 32 P5): the key was built from the six rows
    /// only, and HeatCaller's link folds into the Drivers' phones row, which
    /// shows the worse of the two. With phones amber, HeatCaller going amber
    /// and back changed no row, so the page was never drawn again and the
    /// HeatCaller light under the header stayed on its old colour.
    /// </remarks>
    public static string LightsKey(IReadOnlyList<StreamChain.Status> chain) =>
        string.Join(",", chain.Select(s => $"{s.Link}:{s.Light}"));

    /// <summary>
    /// Pure (bug hunt 32 P1): the line under "Fixed: everything's working
    /// again."
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 32 P1): it said "Racing is on air again."
    /// whenever live, with Be right back still on air, so the director was
    /// told the race was back when viewers still saw Be right back.
    /// </remarks>
    public static string FixedSub(bool live, bool beRightBackOn) =>
        !live ? "Go live when you're ready."
        : beRightBackOn ? "Be right back is still on air. Press Back to the race when you're ready."
        : "Racing is on air again.";

    /// <summary>Whether a "Fixed" line already showing stays up: not once race video is off or the stream has started or stopped under it.</summary>
    public static bool FixedStillTrue(bool videoOn, bool wasLive, bool live) => videoOn && wasLive == live;

    /// <summary>F5's first line while live: what viewers see, and for how long.</summary>
    public static string LiveProblemWords(StreamChain.Picture picture, TimeSpan forHowLong, string words)
    {
        var ago = forHowLong < TimeSpan.FromMinutes(1) ? $"{Math.Max(1, (int)forHowLong.TotalSeconds)} seconds ago" : $"{(int)forHowLong.TotalMinutes} min ago";

        return picture switch
        {
            StreamChain.Picture.Black => $"The camera went black {ago}.",
            StreamChain.Picture.Frozen => $"The camera picture froze {ago}.",
            _ => $"{words.TrimEnd('.')} ({ago}).",
        };
    }

    /// <summary>F5: back to the race by itself only when HeatCaller put Be right back on, and the picture moves again.</summary>
    public static bool BackToTheRaceByItself(bool beRightBackOn, bool heatCallerPutItOn, StreamChain.Picture picture) =>
        beRightBackOn && heatCallerPutItOn && picture == StreamChain.Picture.Moving;

    /// <summary>
    /// Whether the main button is held: Go live or Fix all is still running
    /// and the button would start one of them again.
    /// WHY (29 Nov 2026, bug hunt 25 #15): nothing held the main button
    /// while Go live ran (ten seconds or more on a new night), so a second
    /// press ran the whole of it twice at once - two upload measurements
    /// sharing the line, Set up OBS twice, YouTube and OBS's stream started
    /// twice. Only those two are held: Be right back and Stop stay
    /// pressable whatever is running.
    /// </summary>
    public static bool MainHeld(bool running, MainAction action) =>
        running && (action is MainAction.GoLive or MainAction.FixAll);

    /// <summary>The same for the button as drawn: its Go live after YouTube ended the broadcast is a fix by name, and Go live all the same.</summary>
    public static bool MainHeld(bool running, MainButton main) =>
        MainHeld(running, main.Action) || (main.Action == MainAction.Fix && FixHeld(running, main.Fix));

    /// <summary>
    /// One Stop at a time, from either Stop (the main button's or the small
    /// one beside it). Not the long-work hold: Stop still goes ahead while
    /// Go live or Fix all runs.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 #P5): nothing held the main button's
    /// Stop. Through the five seconds of That's it for tonight and the call
    /// ending YouTube's broadcast, a second press asked again and ran a
    /// second Stop, which ended with "Stopping the stream didn't work. OBS
    /// said: ..." after a stop that had worked. A press while a Stop runs
    /// is let go now, doing nothing.
    /// </remarks>
    public sealed class StopHold
    {
        /// <summary>Whether a Stop is running now.</summary>
        public bool Running { get; private set; }

        /// <summary>Runs <paramref name="stop"/> unless a Stop is already running; false when it was let go.</summary>
        public async Task<bool> RunAsync(Func<Task> stop)
        {
            if (Running)
            {
                return false;
            }

            Running = true;

            try
            {
                await stop();
                return true;
            }
            finally
            {
                Running = false;
            }
        }
    }

    /// <summary>
    /// The Stream page's long work that drives OBS, YouTube or the upload
    /// line, and so runs one at a time whichever button or row starts it.
    /// WHY (30 Nov 2026, bug hunt 25 #15, open items): only Go live and Fix
    /// all were held against each other. Set up OBS and Test the stream held
    /// only their own button, so either could be started on top of a Go live
    /// still running (OBS set up again while Go live started its stream, a
    /// test stream started while tonight's broadcast was being made), and Go
    /// live on top of either. Lower the quality runs Set up OBS, the club's
    /// stream key goes into the same place in OBS as Go live's, and Measure
    /// shares the upload line with Go live's own measurement, so they wait
    /// their turn too. Stop, Be right back and the scene buttons are not
    /// here and are never held.
    /// </summary>
    public enum LongRun { None, GoLive, FixAll, SetUpObs, TestTheStream, LowerQuality, ClubStreamKey, MeasureUpload }

    /// <summary>What Stop trying says after Fix both / Fix all (bug hunt 28 page-2).</summary>
    internal const string FixAllStoppedTryingWords = "Stopped. Everything done so far stays done, and nothing went live: press the Fix button again to carry on.";

    /// <summary>
    /// What Stop trying says, by the run it stopped.
    /// WHY (30 Nov 2026, bug hunt 28 page-2): Fix both and Fix all said
    /// "press Go live again to carry on" too. Go live doesn't only finish the
    /// fixes: it makes tonight's YouTube broadcast and starts the stream, so a
    /// director setting up early who did as told went live on Starting soon.
    /// </summary>
    public static string StoppedTryingWords(LongRun what) =>
        what == LongRun.FixAll ? FixAllStoppedTryingWords : StreamNightFlow.StoppedTryingWords;

    /// <summary>The long work a fix button starts, or None for a quick fix (Find cameras, Restart camera, Sign in, Start OBS...).</summary>
    public static LongRun LongRunFor(StreamChain.Fix fix) => fix switch
    {
        StreamChain.Fix.GoLiveAgain => LongRun.GoLive,
        StreamChain.Fix.SetUpObs => LongRun.SetUpObs,
        StreamChain.Fix.LowerQuality => LongRun.LowerQuality,
        StreamChain.Fix.UseClubStreamKey => LongRun.ClubStreamKey,
        _ => LongRun.None,
    };

    /// <summary>Whether a fix button is held: long work is running and this fix would start more of it.</summary>
    public static bool FixHeld(bool running, StreamChain.Fix fix) =>
        running && LongRunFor(fix) != LongRun.None;

    /// <summary>Whether a press that asks for <paramref name="asked"/> is turned away because <paramref name="running"/> has not finished.</summary>
    public static bool LongRunHeld(LongRun running, LongRun asked) =>
        running != LongRun.None && asked != LongRun.None;

    /// <summary>What a turned-away press is told, by the name on the button that started what is running. Empty when nothing is.</summary>
    public static string WaitWords(LongRun running) => running switch
    {
        LongRun.GoLive => "Wait for Go live to finish.",
        LongRun.FixAll => "Wait for the fixes to finish.",
        LongRun.SetUpObs => "Wait for Set up OBS to finish.",
        LongRun.TestTheStream => "Wait for Test the stream to finish.",
        LongRun.LowerQuality => "Wait for Lower the quality to finish.",
        LongRun.ClubStreamKey => "Wait for the club's stream key to go into OBS.",
        LongRun.MeasureUpload => "Wait for the upload speed to be measured.",
        _ => string.Empty,
    };

    /// <summary>
    /// Whether the guide is still open for Change the setup.
    /// WHY (29 Nov 2026, bug hunt 25 #18): once Change the setup was pressed
    /// nothing could close the guide again, so the fix guide ("Viewers see
    /// it now. Put Be right back on while you fix it") never showed for the
    /// rest of the run, nor the Stream ended line after Stop. Going live,
    /// the stream ending, or a problem while live closes it by itself;
    /// Close the setup closes it by hand.
    /// </summary>
    public static bool StillChanging(bool changing, bool live, bool wasLive, int problems) =>
        changing && live == wasLive && !(live && problems > 0);

    /// <summary>The folded guide's button, which opens the set-up steps again and closes them.</summary>
    public static string ChangeButtonWords(bool changing) => changing ? "Close the setup" : "Change the setup";

    /// <summary>
    /// Pure (3 Dec 2026, Asher, of the header's "Race video is off" and Turn
    /// it on above Set up streaming: "during setup the circled buttons and
    /// info should be presented. doubling up is confusing"): whether the
    /// header's line and main button step aside for the guide, which then
    /// has the step's own button. Before, the guide hid its button whenever
    /// it read the same as the header's, so the step said "Now: Turn on
    /// race video" with its button somewhere else, and the header's line
    /// said the same thing again. While live the header is the night's.
    /// </summary>
    public static bool HeaderStepsAside(bool setUpMode, bool live) => setUpMode && !live;

    /// <summary>
    /// Pure (3 Dec 2026, Asher: "the be right back button should not be
    /// visible during setup"): the scene buttons under What people see,
    /// with Be right back left out while the guide is setting up. Nobody is
    /// watching a stream to be told it's coming back; it returns once the
    /// setup is done.
    /// </summary>
    public static bool SceneButtonShown(string scene, bool headerAside) =>
        !(headerAside && scene == ObsSetupPlan.BeRightBack);

    /// <summary>Whether the guide's step button shows: it has work, and the header isn't showing the same button.</summary>
    public static bool GuideDoShown(string doText, bool hasWork, bool headerAside, string mainText) =>
        doText.Length > 0 && hasWork && (headerAside || doText != mainText);

    /// <summary>
    /// The small Go live while the header steps aside (setup): the main
    /// button is hidden, so when it would have been Go live the small one
    /// stands in, as it does beside a fix.
    /// </summary>
    public static bool GoLiveShownBeside(bool videoOn, bool live, MainButton main, bool headerAside) =>
        SmallGoLiveShown(videoOn, live, main) || (headerAside && videoOn && !live && main.Action == MainAction.GoLive);

    /// <summary>
    /// Pure (3 Dec 2026, Asher: "sign out of everything. this is a tempoary
    /// button I want to use to see the onboarding experience. once I'm done
    /// updating the UI I will remove it."): what Start the setup again
    /// forgets, so the guide is back where a club's first run starts. The
    /// caller signs out of YouTube as well.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, stream reliability phase 1): the first version
    /// forgot the club's YouTube stream too, because a saved stream counted
    /// as tested and step 6 could never show. Each press then made a new
    /// stream and key, left the old one on the channel, and left OBS on the
    /// wrong key until Go live put the new one in, which was part of that
    /// night's trouble. Only a passed test ticks step 6 now
    /// (<see cref="CountsAsTested"/>), so the stream is kept.
    /// </remarks>
    public static void ForgetSetup(AppSettings settings)
    {
        settings.VideoEnabled = false;
        settings.StreamSetupSteps = new();
        settings.StreamTestPassed = false;
        settings.StreamPasteLinks = false;
    }

    /// <summary>How long a stop stays on the guide's Now line after its run ended.</summary>
    internal static readonly TimeSpan StopShownOnGuideFor = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The guide's Now line during setup: the step's words, or for a minute
    /// after a run stopped or left it to the director, why.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, plans/stream-reliability-plan.md phase 3): a refusal
    /// (Set up OBS while OBS streamed, Go live stopping at a step) went on the
    /// OBS card, a box and the strip, but the guide the director was
    /// following kept saying "Now: ..." as if nothing had happened, so it
    /// read as a hang.
    /// </remarks>
    public static string GuideNowWords(bool stepDone, string stepWords, StreamRun.State? outcome, string? lastWords, DateTime? endedUtc, DateTime nowUtc) =>
        outcome is StreamRun.State.Stopped or StreamRun.State.Person && lastWords is { Length: > 0 } words && endedUtc is { } ended && nowUtc - ended < StopShownOnGuideFor
            ? (outcome == StreamRun.State.Stopped ? "Stopped: " : "Your turn: ") + words
            : (stepDone ? "Done: " : "Now: ") + stepWords;

    /// <summary>
    /// Whether the guide's last step is done for good: a test passed, or a
    /// real (not test) piece of tonight's stream went out with a YouTube video.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, plans/stream-reliability-plan.md phase 1): step 6
    /// also ticked while the club had a saved YouTube stream, so it showed
    /// done with no test ever passing (it ticked at 5:25 on 3 Dec, five
    /// failed tests in). Clubs that were streaming before the guide keep
    /// their tick once, through <see cref="CarryOverTestedOnce"/>.
    /// </remarks>
    public static bool CountsAsTested(bool testPassedThisRun, bool realVideoTonight) => testPassedThisRun || realVideoTonight;

    /// <summary>
    /// Once per laptop: a club that already had a saved YouTube stream when
    /// step 6 stopped counting it keeps step 6 ticked. True when it changed
    /// the settings (so the caller saves them).
    /// </summary>
    public static bool CarryOverTestedOnce(AppSettings settings)
    {
        if (settings.StreamTestCarriedOver)
        {
            return false;
        }

        settings.StreamTestCarriedOver = true;
        settings.StreamTestPassed |= settings.YouTubeReusableStreamId.Length > 0;
        return true;
    }

    /// <summary>
    /// When the stream that Stop was pressed on ended, or null while it's
    /// still running.
    /// WHY (29 Nov 2026, bug hunt 25 #39): the Stream ended line was written
    /// the moment the Stop question was answered, whatever the answer. No at
    /// 40 minutes showed "Ran 40:12" when the stream ended hours later. Now
    /// the line waits for the stream to end and uses the time it really did.
    /// </summary>
    public static DateTime? EndedAfterStop(bool live, DateTime? pieceEndedUtc, DateTime nowUtc) =>
        live ? null : pieceEndedUtc ?? nowUtc;

    /// <summary>
    /// Whether a Stop that went ahead is waiting to write the Stream ended
    /// line: only when tonight's piece was open or OBS was sending at the press.
    /// WHY (1 Dec 2026, bug hunt 29 lookback): with the small Stop going the
    /// main button's way (#P4), the Stop used to end yesterday's broadcast
    /// still on YouTube noted a Stop with nothing of tonight's running, so
    /// before tonight's stream the guide said "Stream ended · most watching
    /// ..." and "No problems tonight." A Stop of tonight's stream notes it.
    /// </summary>
    public static bool StopNotesTheEnd(bool tonightsPieceOpen, bool obsSending) =>
        tonightsPieceOpen || obsSending;

    /// <summary>
    /// Pure (bug hunt 31 P2, P6): whether the Stream ended line written when
    /// the stream ended at <paramref name="endedUtc"/> still stands - not
    /// once something streams again, and not into the next race night.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 31 P2 and P6): the line was let go only when
    /// something streamed again or Go live was pressed, never at 6am. With
    /// HeatCaller left open, the next evening's guide said "Stream ended" with
    /// last night's run time and most watching, and - its problems already
    /// let go at 6am (bug hunt 30 P4) - "No problems tonight." under it,
    /// though that stream had them. A race night runs 6am to 6am
    /// (StreamTonight.NightOf); the line goes with the night it was written in.
    /// </remarks>
    public static bool EndedWordsKept(bool streaming, bool stopAsked, DateTime? endedUtc, DateTime nowUtc) =>
        !(streaming && !stopAsked)
        && endedUtc is { } ended
        && StreamTonight.NightOf(nowUtc) <= StreamTonight.NightOf(ended);

    /// <summary>
    /// Pure (bug hunt 32 P6): whether the Tonight's stream: going live strip
    /// keeps what it says: while a stream goes out or Go live, Fix all or a
    /// test is running, and otherwise only in the race night (6am to 6am) it
    /// was written in.
    /// </summary>
    public static bool StripKept(bool streaming, bool running, DateTime? writtenUtc, DateTime nowUtc) =>
        streaming
        || running
        || writtenUtc is { } written && StreamTonight.NightOf(nowUtc) <= StreamTonight.NightOf(written);

    /// <summary>
    /// Pure (bug hunt 32 lookback PL1): whether the going live strip comes
    /// off the page: once its race night is over (nothing it says is kept)
    /// and neither a stream key nor Copy chapters is left on it.
    /// </summary>
    public static bool StripHides(bool kept, bool keyShown, bool chaptersShown) => !kept && !keyShown && !chaptersShown;

    /// <summary>The night's list under Stream ended, or that there were none.</summary>
    public static string NightLine(string nightWords) => nightWords.Length > 0 ? nightWords : "No problems tonight.";

    /// <summary>
    /// Pure (bug hunt 31 P3): the line under "Stream ended" when a light is
    /// still amber or red after the stream: how it went, the night's list,
    /// and then what needs the director before going live again (the fix
    /// steps follow it).
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 31 P3): the fix guide came before Stream
    /// ended, so any light amber or red after Stop - OBS closed at the end of
    /// the night, or a same-laptop club's amber Sound light - swapped how long
    /// the stream ran, the most watching and the night's problem list for "1
    /// thing needs you before going live". The list the club fixes things
    /// from before next week then couldn't be seen at all. Stream ended stays
    /// on top now, with the fix steps under it.
    /// WHY (1 Dec 2026, bug hunt 31 lookback PL1): putting Stream ended on
    /// top replaced the fix guide's own line (FixGuideSub), so with two
    /// lights wrong after Stop the main button read Fix all and nothing said
    /// what it does, and with one, "Each step ticks off as it turns green."
    /// was gone. That line now follows "N things need you before going live:".
    /// </remarks>
    public static string EndedGuideSub(string endedWords, string nightWords, int fixCount, string fixGuideSub) =>
        endedWords + Environment.NewLine + NightLine(nightWords)
        + (fixCount > 0
            ? Environment.NewLine + FixTitle(fixCount, live: false) + ":"
              + (fixGuideSub.Length > 0 ? Environment.NewLine + fixGuideSub : string.Empty)
            : string.Empty);

    /// <summary>
    /// The look to put on the stream when the Studio swaps one look for
    /// another under it (a preset for the club's copy on its first change,
    /// or the copy for the preset again on Undo), or null when the stream is
    /// on a different look and stays as it is.
    /// WHY (29 Nov 2026, bug hunt 25 #4): a preset edited from the Stream
    /// page went into a copy the stream never showed - OBS kept the
    /// unchanged preset until the director found the copy in Look:.
    /// </summary>
    public static string? LookAfterSwap(string? savedLookId, string fromId, string toId)
    {
        var onStream = string.IsNullOrWhiteSpace(savedLookId) ? OverlayLayouts.AutoId : savedLookId.Trim();
        return onStream == fromId && toId.Length > 0 && toId != fromId ? toId : null;
    }

    /// <summary>The header's short line: "Not live · 39.4 Mbps up · 1080p30", or what's live.</summary>
    public static string HeaderLine(bool videoOn, bool live, TimeSpan liveFor, int? watching, double uploadMbps, string? quality)
    {
        if (!videoOn)
        {
            return "Race video is off";
        }

        if (live)
        {
            var parts = new List<string> { "LIVE " + (liveFor.TotalHours >= 1 ? liveFor.ToString(@"h\:mm\:ss") : liveFor.ToString(@"m\:ss")) };

            if (watching is { } w)
            {
                parts.Add($"{w} watching");
            }

            return string.Join(" · ", parts);
        }

        var line = new List<string> { "Not live" };

        if (uploadMbps > 0)
        {
            line.Add($"{uploadMbps:0.#} Mbps up");
        }

        if (quality is { Length: > 0 })
        {
            line.Add(quality);
        }

        return string.Join(" · ", line);
    }
}

/// <summary>
/// THE NIGHT'S PROBLEMS (29 Nov 2026, plan F4, F6, F7, F8). Fed once a
/// second with the rows; remembers when each row went wrong, how long each
/// problem lasted and what fixed it, and whether a row keeps dropping.
/// Time is passed in, so it's tested without a clock.
/// </summary>
internal sealed class StreamProblemLog
{
    /// <summary>One problem: which row, what it said, when, and what fixed it.</summary>
    public sealed record Problem(StreamPageLayout.Row Row, string Words, DateTime StartUtc, DateTime? EndUtc, string FixedBy);

    private readonly Dictionary<StreamPageLayout.Row, DateTime> _badSince = new();
    private readonly List<Problem> _problems = new();
    private readonly Dictionary<StreamPageLayout.Row, string> _lastFix = new();

    /// <summary>When the stream that counts towards the night went live, or null while it isn't (bug hunt 31 P5).</summary>
    private DateTime? _liveSince;

    /// <summary>A problem counts towards the night's list only once it's lasted the grace (a blip isn't one).</summary>
    public IReadOnlyList<Problem> Problems => _problems;

    /// <summary>When a row went wrong, or null while it's fine.</summary>
    public DateTime? BadSince(StreamPageLayout.Row row) => _badSince.TryGetValue(row, out var since) ? since : null;

    /// <summary>What the next fix of a row was (said in the night's list).</summary>
    public void Fixing(StreamPageLayout.Row row, string how) => _lastFix[row] = how;

    /// <summary>
    /// The rows as they are now. WHY (29 Nov 2026, the build's second look):
    /// OBS closed before going live counted as one of "tonight's problems";
    /// the night's list is what went wrong while live, so it's only kept then.
    /// When each row went wrong is kept either way (the fix guide's grace).
    /// </summary>
    public void Update(IReadOnlyList<StreamPageLayout.RowLook> rows, DateTime nowUtc, bool live = true)
    {
        // WHY (1 Dec 2026, bug hunt 30 P4): nothing was ever let go of, so
        // with HeatCaller left open into the next race night the Stream
        // ended guide listed last night's problems as tonight's. A race
        // night runs 6am to 6am (StreamTonight.NightOf); problems over and
        // done in an earlier one go. One still going is kept.
        _problems.RemoveAll(p => p.EndUtc is not null && StreamTonight.NightOf(p.StartUtc) < StreamTonight.NightOf(nowUtc));

        // WHY (1 Dec 2026, bug hunt 31 P5): a problem's start was when its
        // row first went wrong, live or not, so an Upload light amber from
        // setup at 5 PM and fixed a minute into a 7 PM stream was listed as
        // "Upload 121:00". The night's list counts from going live: a
        // problem from before starts when the stream did.
        if (!live)
        {
            // WHY (1 Dec 2026, bug hunt 32 P4): a problem still open at Stop
            // was ended only when its row next turned good, on air or not, so
            // a camera unplugged two minutes before Stop and plugged back in
            // twenty minutes after was listed as "Camera and OBS 22:10", the
            // time off air counted as problem time. It ends with the stream
            // now; still wrong at the next Go live, it is listed again from
            // then.
            if (_liveSince is not null)
            {
                for (var i = 0; i < _problems.Count; i++)
                {
                    if (_problems[i].EndUtc is null)
                    {
                        _problems[i] = _problems[i] with { EndUtc = nowUtc, FixedBy = StillWrongAtStop };
                    }
                }
            }

            _liveSince = null;
        }
        else
        {
            _liveSince ??= nowUtc;
        }

        foreach (var r in rows)
        {
            var bad = r.Light is StreamChain.Light.Red or StreamChain.Light.Amber;

            if (bad && !_badSince.ContainsKey(r.Row))
            {
                _badSince[r.Row] = nowUtc;
            }
            else if (bad && live && _badSince.TryGetValue(r.Row, out var since) && OnAirSince(since) is var start && nowUtc - start >= StreamPageLayout.Grace
                     && !_problems.Any(p => p.Row == r.Row && p.EndUtc is null))
            {
                // Bug hunt 31 P5: from going live, and the grace from then too (a blip on air isn't one).
                _problems.Add(new Problem(r.Row, r.Words, start, null, string.Empty));
            }
            else if (!bad && _badSince.Remove(r.Row))
            {
                var open = _problems.FindLastIndex(p => p.Row == r.Row && p.EndUtc is null);

                if (open >= 0)
                {
                    _problems[open] = _problems[open] with { EndUtc = nowUtc, FixedBy = _lastFix.GetValueOrDefault(r.Row, string.Empty) };
                }

                _lastFix.Remove(r.Row);
            }
        }
    }

    /// <summary>What the night's list says of a problem still there when the stream stopped (bug hunt 32 P4).</summary>
    public const string StillWrongAtStop = "still wrong when the stream stopped";

    /// <summary>When a row's problem started on air: when it went wrong, or when the stream went live if that was later (bug hunt 31 P5).</summary>
    private DateTime OnAirSince(DateTime badSince) => _liveSince is { } went && went > badSince ? went : badSince;

    /// <summary>F7: how many times a row went wrong in the last ten minutes.</summary>
    public int Drops(StreamPageLayout.Row row, DateTime nowUtc) =>
        _problems.Count(p => p.Row == row && nowUtc - p.StartUtc <= TimeSpan.FromMinutes(10));

    /// <summary>F7's line, or null: three drops in ten minutes.</summary>
    public string? FlakyWords(StreamPageLayout.Row row, DateTime nowUtc)
    {
        var n = Drops(row, nowUtc);

        if (n < 3)
        {
            return null;
        }

        var help = row switch
        {
            StreamPageLayout.Row.Upload => "A cable instead of Wi-Fi would help.",
            StreamPageLayout.Row.CameraAndObs => "Check the camera's cable and that no other app is using it.",
            StreamPageLayout.Row.Phones => "Check the venue's internet.",
            _ => "Keep an eye on it.",
        };

        var what = row == StreamPageLayout.Row.Upload ? "The upload" : StreamPageLayout.RowName(row);
        return $"{what} has dropped {n} times in 10 minutes. {help}";
    }

    /// <summary>F8: the night's list for the Stream ended state, or empty.</summary>
    public string NightWords()
    {
        if (_problems.Count == 0)
        {
            return string.Empty;
        }

        var items = _problems.Select(p =>
        {
            var lasted = (p.EndUtc ?? p.StartUtc) - p.StartUtc;
            var time = p.EndUtc is null ? "not fixed" : lasted.TotalMinutes >= 1 ? $"{(int)lasted.TotalMinutes}:{lasted.Seconds:00}" : $"0:{lasted.Seconds:00}";
            var by = p.FixedBy.Length > 0 ? $" ({p.FixedBy})" : string.Empty;
            return $"{StreamPageLayout.RowName(p.Row)} {time}{by}";
        });

        return (_problems.Count == 1 ? "1 problem tonight: " : $"{_problems.Count} problems tonight: ") + string.Join(", ", items);
    }
}
