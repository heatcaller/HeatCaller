using System.Globalization;
using System.Net;
using System.Text;

namespace HeatCaller;

/// <summary>
/// THE STREAM PAGE'S RULES (28 Nov 2026, stream setup plan S2-S11). The
/// Stream page's cards (MainForm.StreamSetup) only press buttons and draw;
/// what OBS's connect info says, how fast OBS is really sending, what goes
/// into the chapters, whether Test the stream passed and the like are
/// decided here, pure, so each is tested without a form, an OBS or YouTube.
/// </summary>
internal static class StreamWiring
{
    // ---- S2.2: OBS's connect info, pasted ----

    /// <summary>Where OBS's WebSocket server is, as OBS's Show Connect Info gives it.</summary>
    internal sealed record ConnectInfo(string Host, int Port, string Password);

    /// <summary>
    /// What a director pasted from OBS's Tools > WebSocket Server Settings >
    /// Show Connect Info: an obsws://host:port/password address, OBS's three
    /// lines ("Server IP: ...", "Server Port: ...", "Server Password: ..."),
    /// the three values on their own one after the other, or host:port.
    /// Null when no host can be found in it.
    /// WHY (28 Nov 2026, stream setup plan S2.2): with OBS on a second PC,
    /// HeatCaller can't read OBS's settings file, and typing an address, a
    /// port and a 16-letter password into three boxes went wrong on 16 Nov.
    /// </summary>
    internal static ConnectInfo? ParseConnectInfo(string? pasted)
    {
        var text = (pasted ?? string.Empty).Trim();

        if (text.Length == 0)
        {
            return null;
        }

        if (text.StartsWith("obsws://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("ws://", StringComparison.OrdinalIgnoreCase))
        {
            var rest = text[(text.IndexOf("//", StringComparison.Ordinal) + 2)..].Trim();
            var slash = rest.IndexOf('/');
            var hostPort = slash >= 0 ? rest[..slash] : rest;
            var password = slash >= 0 ? Uri.UnescapeDataString(rest[(slash + 1)..]) : string.Empty;
            return HostAndPort(hostPort) is { } hp ? new ConnectInfo(hp.Host, hp.Port, password) : null;
        }

        var lines = text.Replace("\r\n", "\n").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        string? host = null, port = null, pass = null;
        var loose = new List<string>();

        foreach (var line in lines)
        {
            var colon = line.IndexOf(':');
            // Only OBS's own labels ("Server IP", "Server Port", "Server
            // Password"): "obs-pc:4455" is a host and port, not a label.
            var label = colon > 0 && line[..colon].All(c => char.IsLetter(c) || c == ' ') ? line[..colon].Trim().ToLowerInvariant() : string.Empty;
            var value = label.Length > 0 ? line[(colon + 1)..].Trim() : line;

            if (label.Contains("ip") || label.Contains("host") || label.Contains("address"))
            {
                host = value;
            }
            else if (label.Contains("port"))
            {
                port = value;
            }
            else if (label.Contains("password"))
            {
                pass = value;
            }
            else
            {
                loose.Add(line);
            }
        }

        // The three values pasted on their own, in OBS's order: IP, port, password.
        if (host is null && loose.Count > 0)
        {
            if (HostAndPort(loose[0]) is { } first && loose[0].Contains(':'))
            {
                return new ConnectInfo(first.Host, first.Port, pass ?? (loose.Count > 1 ? loose[1] : string.Empty));
            }

            host = loose[0];
            port ??= loose.Count > 1 ? loose[1] : null;
            pass ??= loose.Count > 2 ? loose[2] : null;
        }

        return FromFields(host, port, pass);
    }

    /// <summary>The three fields Show Connect Info lists, in OBS's order. Null without a usable host or with a port that isn't one.</summary>
    internal static ConnectInfo? FromFields(string? serverIp, string? serverPort, string? serverPassword)
    {
        var host = (serverIp ?? string.Empty).Trim();

        if (host.Length == 0 || host.Any(char.IsWhiteSpace) || host.Contains('/'))
        {
            return null;
        }

        var port = ObsLink.UsualPort;

        if (!string.IsNullOrWhiteSpace(serverPort))
        {
            if (!int.TryParse(serverPort.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535)
            {
                return null;
            }
        }

        return new ConnectInfo(host, port, (serverPassword ?? string.Empty).Trim());
    }

    private static (string Host, int Port)? HostAndPort(string text)
    {
        text = text.Trim();

        if (text.Length == 0)
        {
            return null;
        }

        // [::1]:4455 or a bare IPv6 address.
        if (text.StartsWith('['))
        {
            var close = text.IndexOf(']');

            if (close < 0)
            {
                return null;
            }

            var inside = text[1..close];
            var after = text[(close + 1)..].TrimStart(':');
            return FromFields(inside, after.Length > 0 ? after : null, null) is { } v6 ? (v6.Host, v6.Port) : null;
        }

        if (text.Count(c => c == ':') == 1)
        {
            var at = text.IndexOf(':');
            return FromFields(text[..at], text[(at + 1)..], null) is { } hp ? (hp.Host, hp.Port) : null;
        }

        return IPAddress.TryParse(text, out _) || !text.Contains(':')
            ? FromFields(text, null, null) is { } h ? (h.Host, h.Port) : null
            : null;
    }

    // ---- S3.6, S11: what OBS is doing, between two of its snapshots ----

    /// <summary>
    /// The upload, in kbps, between two of OBS's GetStreamStatus answers:
    /// bytes sent over OBS's own stream time between them (outputBytes and
    /// outputDuration come in the same answer, so they always agree). Null
    /// when no stream time passed, the count went backwards (OBS restarted
    /// the stream), or nothing is known.
    /// WHY (28 Nov 2026, stream setup plan S1): OBS's outputBytes is a
    /// running total, and its answers come every 15 s, so the page's Upload
    /// tile is worked out between two distinct answers and the last value
    /// held, rather than flickering to "-" between them. Not the laptop's
    /// clock: the 30 s GetStats answer moves "last heard" too, which made the
    /// figure drop to 0 and then double.
    /// </summary>
    internal static int? KbpsBetween(long bytesBefore, TimeSpan? durationBefore, long bytesNow, TimeSpan durationNow)
    {
        if (durationBefore is not { } before || durationNow <= before || bytesNow < bytesBefore)
        {
            return null;
        }

        var seconds = (durationNow - before).TotalSeconds;
        return (int)Math.Round((bytesNow - bytesBefore) * 8 / 1000.0 / seconds);
    }

    // ---- S5.2, decision 3: what Go live does with OBS ----

    /// <summary>What Go live does about the stream key and OBS's Start.</summary>
    internal enum GoLiveObsStep
    {
        /// <summary>OBS has the key (or is already streaming): carry on.</summary>
        Go,
        /// <summary>OBS is on this laptop: give it the key over loopback, then carry on.</summary>
        PushKey,
        /// <summary>OBS is on another PC: show the key and stop there, so OBS isn't started before it has it.</summary>
        ShowKeyAndWait,
        /// <summary>OBS on this laptop is streaming to another key: stop it, give it the club's key, start again (stream reliability phase 2).</summary>
        RestartWithKey,
    }

    /// <summary>
    /// WHY (28 Nov 2026, stream setup plan S5.2 / N4): the key goes to OBS
    /// only over loopback; on a second PC it's shown for the director to
    /// paste. Starting OBS in the same press would send the picture wherever
    /// OBS pointed before - the 16 Nov "No data" again - so that press stops
    /// once the key is shown, and the next Go live (key shown already for
    /// this stream) carries on.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, plans/stream-reliability-plan.md phase 2, finding F3):
    /// with OBS already streaming, the key was never checked. OBS streaming
    /// to an old stream, a key typed by hand or a stream from before a new
    /// sign-in meant tonight's broadcast never got the picture, and Go live
    /// waited on YouTube. When OBS on this laptop is streaming and its key
    /// could be read (<paramref name="keyRead"/>) and isn't the club's, it is
    /// restarted with the club's key.
    /// </remarks>
    internal static GoLiveObsStep GoLiveObsStepFor(bool obsStreaming, bool obsConnectedHere, bool keyAlreadyInObs, bool keyShownForThisStream, bool keyRead = false)
    {
        if (keyAlreadyInObs)
        {
            return GoLiveObsStep.Go;
        }

        if (obsStreaming)
        {
            return obsConnectedHere && keyRead ? GoLiveObsStep.RestartWithKey : GoLiveObsStep.Go;
        }

        if (obsConnectedHere)
        {
            return GoLiveObsStep.PushKey;
        }

        return keyShownForThisStream ? GoLiveObsStep.Go : GoLiveObsStep.ShowKeyAndWait;
    }

    /// <summary>
    /// OBS already streams to the club's stream: the same server and a key
    /// ending in the same four characters (all OBS ever tells HeatCaller of
    /// it, N4). Then it isn't sent again.
    /// </summary>
    internal static bool KeyAlreadyInObs(ObsServiceSummary? obsHas, string server, string key) =>
        obsHas is { HasKey: true, KeyLast4.Length: 4 }
        && string.Equals(obsHas.Server.Trim().TrimEnd('/'), server.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase)
        && key.EndsWith(obsHas.KeyLast4, StringComparison.Ordinal);

    /// <summary>
    /// Frames OBS skipped between two GetStats answers, as a percentage, so
    /// one bad patch early in the night doesn't keep the light amber all
    /// night (OBS's counts run from when it started). The whole count when
    /// there's no earlier answer, or the counts went backwards.
    /// </summary>
    internal static double SkippedPercentBetween(ObsStats? before, ObsStats now)
    {
        if (before is null || now.OutputTotalFrames < before.OutputTotalFrames || now.RenderTotalFrames < before.RenderTotalFrames)
        {
            return now.SkippedPercent;
        }

        var outputTotal = now.OutputTotalFrames - before.OutputTotalFrames;
        var renderTotal = now.RenderTotalFrames - before.RenderTotalFrames;
        return Math.Max(
            outputTotal > 0 ? 100.0 * Math.Max(0, now.OutputSkippedFrames - before.OutputSkippedFrames) / outputTotal : 0,
            renderTotal > 0 ? 100.0 * Math.Max(0, now.RenderSkippedFrames - before.RenderSkippedFrames) / renderTotal : 0);
    }

    /// <summary>
    /// The OBS link's state and problem as StreamChain's kinds: the problem
    /// kind when there is one (each said in its own words, S2.9), else what
    /// the state string says.
    /// </summary>
    internal static StreamChain.ObsState ObsStateFor(string? state, ObsProblem problem) => problem switch
    {
        ObsProblem.PasswordRefused => StreamChain.ObsState.PasswordRefused,
        ObsProblem.NothingAnswering => StreamChain.ObsState.NotAnswering,
        ObsProblem.ConnectionRefused => StreamChain.ObsState.Refused,
        ObsProblem.NoRoute => StreamChain.ObsState.NoRoute,
        ObsProblem.TooOld => StreamChain.ObsState.TooOld,
        ObsProblem.StoppedAnswering or ObsProblem.ClosedByObs when state is not ("connected" or "streaming" or "connecting") => StreamChain.ObsState.NotAnswering,
        _ => MainForm.ObsStateOf(state),
    };

    /// <summary>What the camera check found, as StreamChain's kinds.</summary>
    internal static StreamChain.Picture PictureFor(CameraPicture picture) => picture switch
    {
        CameraPicture.Moving => StreamChain.Picture.Moving,
        CameraPicture.Frozen => StreamChain.Picture.Frozen,
        CameraPicture.Black => StreamChain.Picture.Black,
        _ => StreamChain.Picture.Unknown,
    };

    /// <summary>How many camera shots in a row OBS may fail to give before the light says so (15 s at one every 5 s).</summary>
    internal const int ShotsFailedBeforeSaying = 3;

    /// <summary>Whether that many failed shots in a row is a problem to show (30 Nov 2026).</summary>
    internal static bool CameraShotsFailing(int failedInARow) => failedInARow >= ShotsFailedBeforeSaying;

    /// <summary>How many Camera card pictures in a row OBS may fail to give before the card says so (10 s at one every 5 s).</summary>
    internal const int CardShotsFailedBeforeBlank = 2;

    /// <summary>
    /// Whether the Camera card shows OBS's picture, or "No picture from OBS".
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, Asher, with Elgato Studio holding the Facecam): the
    /// card kept the last picture it got, so it showed the director a live
    /// looking camera while OBS had had nothing for minutes and the light
    /// beside it said so. A picture is shown only while OBS is giving one:
    /// not after two misses in a row, not while the camera watch has seen
    /// several misses of its own, and never for a camera that isn't plugged
    /// in (OBS can hand back an old frame for a camera it isn't drawing).
    /// WHY (30 Nov 2026, bug hunt 27 L1): a miss always answered false, so
    /// the card blanked after one missed picture, not two, and
    /// <see cref="CardShotsFailedBeforeBlank"/> did nothing: one slow OBS
    /// screenshot on a busy laptop flashed "No picture from OBS" over a
    /// camera that was fine, beside a green light. A single miss now keeps
    /// what the card shows (true, with nothing new to draw); the card blanks
    /// only after that many misses in a row, an unplugged camera, or the
    /// watch failing.
    /// </remarks>
    /// <returns>False: blank the card. True: show the new picture, or keep what is there when there is none.</returns>
    internal static bool CameraCardShowsPicture(bool gotShot, int cardFailsInARow, int watchFailsInARow, bool unplugged) =>
        !unplugged && !CameraShotsFailing(watchFailsInARow) && (gotShot || cardFailsInARow < CardShotsFailedBeforeBlank);

    /// <summary>How many times HeatCaller restarts the camera by itself for one problem before leaving it to the director.</summary>
    internal const int AutoRestartTries = 3;

    /// <summary>How long after one restart HeatCaller waits for the picture before trying again.</summary>
    internal static readonly TimeSpan AutoRestartEvery = TimeSpan.FromSeconds(30);

    /// <summary>Whether the Camera and OBS light is one HeatCaller may fix by restarting the camera itself: amber or red, with Restart camera.</summary>
    /// <remarks>
    /// WHY (3 Dec 2026, Asher, live with the Facecam frozen after it was
    /// unplugged and plugged in again: "didn't auto restart the camera"):
    /// this was amber only, so a restart's second of black never reached
    /// viewers. But on air the light is red, and a frozen picture there
    /// stayed frozen on the stream until the director pressed Restart
    /// camera. A second of black is better than a frozen stream, so red
    /// with Restart camera restarts it too, with the same three tries.
    /// </remarks>
    internal static bool AutoRestartWanted(StreamChain.Status cameraLight) =>
        cameraLight.Light is StreamChain.Light.Amber or StreamChain.Light.Red && cameraLight.Fix == StreamChain.Fix.RestartCamera;

    /// <summary>
    /// Whether HeatCaller presses Restart camera itself now.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, Asher: "can we auto click restart camera for the
    /// user when it's amber?"): a camera with no picture, a black one or a
    /// frozen one waited for the director to press Restart camera, which
    /// usually wakes it. Amber at first; red (on air) too since 3 Dec 2026
    /// (see AutoRestartWanted). Not while an app on this
    /// laptop may be holding the camera (a restart can't take it back): once
    /// that app is closed, the restart runs by itself. At most
    /// <see cref="AutoRestartTries"/> tries, <see cref="AutoRestartEvery"/>
    /// apart, for one problem, then the button is left to the director; the
    /// count starts again only as <see cref="AutoRestartCountAfter"/> says.
    /// </remarks>
    /// <param name="tries">Restarts already made for this problem.</param>
    /// <param name="lastUtc">When the last one was made, or null.</param>
    internal static bool AutoRestartCameraDue(StreamChain.Status cameraLight, bool appHoldingCamera, int tries, DateTime? lastUtc, DateTime nowUtc) =>
        AutoRestartWanted(cameraLight) && !appHoldingCamera && tries < AutoRestartTries
        && (lastUtc is not { } last || nowUtc - last >= AutoRestartEvery);

    /// <summary>What the camera's problem is, for counting the restarts made for it (bug hunt 27 M1).</summary>
    [Flags]
    internal enum CameraProblem { None = 0, Frozen = 1, Black = 2, NoPicture = 4 }

    /// <summary>The problem the Camera and OBS light is asking a restart for, in the light's own order; None when it asks for none.</summary>
    internal static CameraProblem CameraProblemOf(StreamChain.Status cameraLight, StreamChain.Picture picture, bool shotsFailing) =>
        !AutoRestartWanted(cameraLight) ? CameraProblem.None
        : picture == StreamChain.Picture.Frozen ? CameraProblem.Frozen
        : picture == StreamChain.Picture.Black ? CameraProblem.Black
        : shotsFailing ? CameraProblem.NoPicture
        : CameraProblem.None;

    /// <summary>
    /// The auto restart's count for the camera's current spell of trouble:
    /// tries made for the latest problem, when the last was, the latest
    /// problem, and every problem counted since the camera was last fine.
    /// </summary>
    internal readonly record struct AutoRestartCount(int Tries, DateTime? LastUtc, CameraProblem For, CameraProblem Seen = CameraProblem.None)
    {
        public static AutoRestartCount Fresh => new(0, null, CameraProblem.None);
    }

    /// <summary>
    /// The auto restart's count after one tick of the camera watch.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 27 M1): the count and the spacing were
    /// reset on every tick the light stopped asking for a restart. A restart
    /// itself makes the picture "not known yet", and the light asks for
    /// nothing then, so the count was back to 0 five seconds after every
    /// try; one dark frame read black again at once, and with the lens cap
    /// on or the track lights off the camera was switched off and on about
    /// every 5 s all evening, always "try 1 of 3", never left to the
    /// director. Now the count only starts again when the camera is really
    /// fine (a moving picture, and the light asking for nothing), or when
    /// the problem changes to one not yet tried for since the camera was
    /// last fine (black to frozen, say): a problem come round again in the
    /// same spell gets no more tries, so a camera that goes black, then gives no picture,
    /// then black again can't be restarted for ever. Not known yet, or red
    /// on air, keeps the count.
    /// </remarks>
    internal static AutoRestartCount AutoRestartCountAfter(AutoRestartCount count, StreamChain.Status cameraLight, StreamChain.Picture picture, bool shotsFailing)
    {
        if (picture == StreamChain.Picture.Moving && !AutoRestartWanted(cameraLight))
        {
            return AutoRestartCount.Fresh;
        }

        var problem = CameraProblemOf(cameraLight, picture, shotsFailing);

        if (problem == CameraProblem.None || problem == count.For)
        {
            return count;
        }

        // The first problem of a spell is only named; a new one gets its own
        // tries; one tried for already this spell has none left.
        if (count.For == CameraProblem.None)
        {
            return count with { For = problem, Seen = count.Seen | problem };
        }

        return (count.Seen & problem) != 0
            ? count with { Tries = AutoRestartTries, For = problem }
            : new AutoRestartCount(0, count.LastUtc, problem, count.Seen | problem);
    }

    /// <summary>
    /// Whether an app holding the camera counts, for the light's words and
    /// for holding back the auto restart.
    /// WHY (30 Nov 2026, bug hunt 27 L4): it was looked for, and blocked
    /// the auto restart, with OBS on another PC too, where an app open on
    /// this laptop can't hold OBS's camera: with Teams open on the timing
    /// laptop the streaming PC's black camera was never restarted, and
    /// nothing said why. Only with OBS on this laptop now.
    /// </summary>
    internal static bool AppHoldsCamera(bool obsOnThisPc, string heldBy) => obsOnThisPc && heldBy.Length > 0;

    /// <summary>
    /// Whether the auto restart may run now that it is due: not while Go
    /// live, Set up OBS or Fix all is running.
    /// WHY (30 Nov 2026, bug hunt 27 L5): it ran in the middle of those and
    /// wrote over their progress line, and restarted the camera under a
    /// Set up OBS that was putting it in.
    /// </summary>
    internal static bool AutoRestartMayRun(bool longRunGoing) => !longRunGoing;

    /// <summary>
    /// What HeatCaller says when it restarts the camera itself, from what
    /// OBS answered; null to say nothing (no OBS to ask).
    /// WHY (30 Nov 2026, bug hunt 27 L5): "HeatCaller restarted the camera
    /// by itself" was said whatever happened, after OBS said no too.
    /// </summary>
    internal static string? AutoRestartWords(int tryNumber, ObsResult? result) => result switch
    {
        null => null,
        { Done: true } => AutoRestartWords(tryNumber),
        _ => $"HeatCaller tried to restart the camera by itself (try {tryNumber} of {AutoRestartTries}). {result.Words}",
    };

    /// <summary>What HeatCaller says when it restarts the camera itself.</summary>
    /// <summary>D4: the Camera and OBS row's words while HeatCaller restarts the camera by itself.</summary>
    internal static string AutoRestartingWords(int tryNumber) =>
        $"Restarting the camera (try {tryNumber} of {AutoRestartTries})...";

    internal static string AutoRestartWords(int tryNumber) =>
        $"HeatCaller restarted the camera by itself (try {tryNumber} of {AutoRestartTries}).";

    // ---- The club's camera back while a stand-in is on the stream (bug hunt 27 M2, L2) ----

    /// <summary>What the tick does about the club's camera being back in OBS's list with a stand-in in its place.</summary>
    internal enum CameraBackStep { None, SwapBack, SayFindCameras }

    /// <summary>How long after a swap back that didn't happen HeatCaller tries again.</summary>
    internal static readonly TimeSpan CameraBackRetry = TimeSpan.FromSeconds(30);

    /// <summary>
    /// What the tick does with the club's camera back in OBS's list.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 27 M2): the swap back ran while live. It
    /// only needs OBS to list the camera, not to give a picture, so a
    /// Facecam plugged back in with Elgato Studio holding it took a working
    /// stand-in off the stream for black, mid-race, behind a red light the
    /// auto restart won't touch. On air (live, an open piece, or a race
    /// running: the red light's test) nothing is swapped: the director is
    /// told once that the club's camera is back and Find cameras puts it on
    /// between races. Off air it is swapped.
    /// WHY (30 Nov 2026, bug hunt 27 L2): one try per return was spent even
    /// when nothing was swapped (OBS didn't answer, or refused the put), and
    /// was never made again, so the laptop webcam stayed on the stream all
    /// night beside a green light. A swap back still due is tried again
    /// every <see cref="CameraBackRetry"/>.
    /// </remarks>
    /// <param name="nextTryUtc">When the swap back may next be tried (DateTime.MinValue: now).</param>
    /// <param name="saidOnAir">The on-air words have been said for this return.</param>
    internal static CameraBackStep CameraBackStepFor(bool backDue, bool onAir, bool running, bool saidOnAir, DateTime nextTryUtc, DateTime nowUtc) =>
        !backDue || running ? CameraBackStep.None
        : onAir ? (saidOnAir ? CameraBackStep.None : CameraBackStep.SayFindCameras)
        : nowUtc >= nextTryUtc ? CameraBackStep.SwapBack
        : CameraBackStep.None;

    /// <summary>
    /// Whether a laptop camera in OBS gives way to the club's camera, after
    /// one camera watch (bug hunt 27 lookback, 30 Nov 2026): yes once this
    /// run has seen the club's camera away (not in OBS's list), until the
    /// club's camera is the one in OBS again. A laptop camera picked by hand
    /// while the club's camera was there all along is left alone (L3); one
    /// in OBS from an earlier session gives way when the club's camera is
    /// plugged in (Asher: "I had to click find cameras for the elgato").
    /// Pure.
    /// </summary>
    internal static bool LaptopCameraGivesWay(bool before, bool clubListed, bool clubInObs) =>
        !clubListed || (!clubInObs && before);

    /// <summary>
    /// Whether the Camera box is filled again from the list the camera watch
    /// has just read: the first list since connecting, a camera plugged in
    /// or pulled out, or another camera in OBS's source. Pure.
    /// WHY (3 Dec 2026, Asher: "pluging in my camera is not auto switching to
    /// it in the app"): the box was filled once per connection to OBS. With
    /// the Facecam plugged in after that, OBS showed it again by itself, but
    /// the box kept the list from before, with nothing picked.
    /// </summary>
    internal static bool CameraBoxStale(IReadOnlyList<ObsCamera>? before, string? inObsBefore, IReadOnlyList<ObsCamera> now, string? inObsNow) =>
        before is null || (inObsBefore ?? string.Empty) != (inObsNow ?? string.Empty)
        || !UsableCameraIds(before).SetEquals(UsableCameraIds(now));

    private static HashSet<string> UsableCameraIds(IReadOnlyList<ObsCamera> cameras) =>
        cameras.Where(c => c.Enabled && c.DeviceId.Length > 0).Select(c => c.DeviceId).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The camera just plugged in that goes into OBS by itself, or null. Pure.
    /// WHY (3 Dec 2026, Asher: "it should be auto"): a camera plugged in only
    /// went into OBS when it was the club's saved camera coming back in place
    /// of HeatCaller's stand-in. One plugged in while OBS showed the laptop's
    /// own camera, or no camera, stayed in the box unpicked. Now it goes in,
    /// when: it wasn't in the last list (a plug-in, never a camera that was
    /// there all along); it isn't a laptop camera; it's the only new one;
    /// OBS isn't already showing a camera that isn't the laptop's; and the
    /// club's own saved camera isn't listed (putting that back is the swap
    /// back's job, under bug hunt 27 L3's rules).
    /// </summary>
    internal static ObsCamera? PluggedInCameraTakesOver(IReadOnlyList<ObsCamera>? before, IReadOnlyList<ObsCamera> now, string? inObs, string? saved)
    {
        if (before is null)
        {
            return null;
        }

        if (ObsSetup.ListedCamera(inObs, now) is { } showing && !CameraPick.IsBuiltIn(showing.Name))
        {
            return null;
        }

        if (ObsSetup.ListedCamera(saved, now) is { } club && !CameraPick.IsBuiltIn(club.Name))
        {
            return null;
        }

        var seen = UsableCameraIds(before);
        var fresh = now.Where(c => c.Enabled && c.DeviceId.Length > 0 && !seen.Contains(c.DeviceId) && !CameraPick.IsBuiltIn(c.Name)).ToList();
        return fresh.Count == 1 ? fresh[0] : null;
    }

    /// <summary>The record's line for OBS's camera list (3 Dec 2026): what it lists, and which camera OBS shows.</summary>
    internal static string CameraListLine(IReadOnlyList<ObsCamera> cameras, string? inObs)
    {
        var usable = cameras.Where(c => c.Enabled && c.DeviceId.Length > 0).Select(c => c.Name).ToList();
        var showing = ObsSetup.ListedCamera(inObs, cameras)?.Name;
        return $"OBS lists {(usable.Count == 0 ? "no camera" : string.Join(", ", usable))}; it shows {showing ?? "no camera"}.";
    }

    /// <summary>What the director is told when the club's camera is back while on air (bug hunt 27 M2).</summary>
    internal static string CameraBackOnAirWords(string clubCameraName) =>
        $"{(clubCameraName.Length > 0 ? $"Your camera ({clubCameraName})" : "Your camera")} is back. The stream stays on the camera it's on now: press Find cameras between races to put yours back.";

    /// <summary>The words on the Camera card when it has no picture to show.</summary>
    internal const string NoPictureWords = "No picture from OBS";

    /// <summary>
    /// Apps that take a webcam for themselves, by the program's file name
    /// (without .exe) or the start of its Windows package name, and what to
    /// call them.
    /// </summary>
    private static readonly (string Program, string Name)[] CameraApps =
    [
        ("Elgato.Studio", "Elgato Studio"),
        ("Elgato Studio", "Elgato Studio"),
        ("Camera Hub", "Elgato Camera Hub"),
        ("Microsoft.WindowsCamera", "the Windows Camera app"),
        ("WindowsCamera", "the Windows Camera app"),
        ("MSTeams", "Microsoft Teams"),
        ("ms-teams", "Microsoft Teams"),
        ("Teams", "Microsoft Teams"),
        ("Zoom", "Zoom"),
        ("Microsoft.SkypeApp", "Skype"),
        ("Skype", "Skype"),
        ("NVIDIA Broadcast", "NVIDIA Broadcast"),
        ("LogiTune", "Logi Tune"),
        ("Logi Capture", "Logi Capture"),
    ];

    /// <summary>OBS's own programs: OBS using the camera is what's wanted, never the app to close.</summary>
    private static readonly string[] ObsPrograms = ["obs64", "obs32", "obs"];

    /// <summary>
    /// One app in Windows's record of camera use: its key name (a package
    /// name for a Store app, or under NonPackaged the program's path with #
    /// for \), and the LastUsedTimeStart and LastUsedTimeStop it was given.
    /// </summary>
    internal readonly record struct CameraUse(string KeyName, long Start, long Stop)
    {
        /// <summary>A Store app's key is its package name; a program's is its path, with # for \.</summary>
        public bool Packaged => !KeyName.Contains('#');
    }

    /// <summary>
    /// The app other than OBS that is using the camera right now, by
    /// Windows's own record of camera use; null for none.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, Asher: closing Elgato Studio brought the picture
    /// back): Windows lets one app at a time use most webcams. With Elgato
    /// Studio open the Facecam gave OBS nothing, and the light said only
    /// "check the camera is plugged in, or press Restart camera", neither of
    /// which could help. Only read when OBS is on this laptop: an app open
    /// here can't hold a camera on another PC.
    /// WHY (30 Nov 2026, bug hunt 27 M7): any listed app that was merely
    /// running counted as holding the camera. The new Teams, Zoom, Elgato
    /// Camera Hub, Logi Tune and NVIDIA Broadcast sit in the tray all day,
    /// so a lens cap left on said "Microsoft Teams is open and may be using
    /// the camera" instead of "check its cover is off", and the auto restart
    /// never ran. Now only an app Windows records as using the camera at
    /// this moment (started, and not stopped: a stop time of 0) is named,
    /// by its friendly name, or its file name for one not on the list.
    /// </remarks>
    internal static string? CameraAppInUse(IEnumerable<CameraUse> uses)
    {
        foreach (var use in uses)
        {
            if (use.Start == 0 || use.Stop != 0 || ProgramOf(use) is not { Length: > 0 } program
                || ObsPrograms.Any(o => string.Equals(o, program, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var known = CameraApps.FirstOrDefault(a => use.Packaged
                ? program.StartsWith(a.Program, StringComparison.OrdinalIgnoreCase)
                : string.Equals(a.Program, program, StringComparison.OrdinalIgnoreCase));

            // WHY (30 Nov 2026, bug hunt 27 lookback): an app not on the
            // list was named by its bare file name ("Msedge is using the
            // camera"). It is called another app now, with the name in
            // brackets so the director can still find it.
            return known.Name ?? $"another app ({program})";
        }

        return null;
    }

    /// <summary>Web browsers by program name: HeatCaller's own finish camera page runs in one.</summary>
    private static readonly string[] BrowserPrograms = ["chrome", "msedge", "firefox", "brave", "opera", "vivaldi"];

    /// <summary>
    /// The app other than OBS using the camera right now, as
    /// <see cref="CameraAppInUse(IEnumerable{CameraUse})"/>, but a camera
    /// maker's app first, then one on the known list; while HeatCaller's own
    /// finish camera page is open a browser is passed over for any other
    /// app, and named as that page when it is the only one.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 #3): Windows's record says which apps
    /// use a webcam, not which webcam. HeatCaller's own finish camera page
    /// keeps the finish-line webcam open in the browser all night, so the
    /// first record found was the browser: a black stream camera was
    /// blamed on "another app (chrome)", and closing the browser only lost
    /// the photo finish. With that page open, browsers are passed over.
    /// And the first record found was named even with Elgato Studio further
    /// down the list, so the app really holding the stream camera could be
    /// missed: an app on the known list is named before any other.
    /// </remarks>
    internal static string? CameraAppInUse(IEnumerable<CameraUse> uses, bool finishCameraPageOpen)
    {
        var all = uses.Where(u => u.Start != 0 && u.Stop == 0 && ProgramOf(u) is { Length: > 0 } program
            && !ObsPrograms.Any(o => string.Equals(o, program, StringComparison.OrdinalIgnoreCase))).ToList();
        var inUse = all.Where(u => !(finishCameraPageOpen && IsBrowser(u))).ToList();

        // WHY (30 Nov 2026, bug hunt 28 lookback): with the finish camera
        // page open every browser was dropped, even with nothing else using
        // a camera - but that page falls back to any camera when its own
        // isn't found, so it can take the stream camera, and then the light
        // said only to check the cable and cover. A browser on its own is
        // named now, as the finish camera page, as a hint.
        if (inUse.Count == 0 && all.Count > 0)
        {
            return FinishPageBrowserName(ProgramOf(all[0])!);
        }

        // WHY (30 Nov 2026, bug hunt 28 lookback): an app that takes the
        // club's camera for itself is named before a call app, so Zoom on
        // the laptop webcam can't hide Elgato Studio holding the Facecam
        // (and let the restart run against it).
        var named = inUse.Select(u => CameraAppInUse([u])).ToList();
        return named.FirstOrDefault(AppTakesCamera)
            ?? named.FirstOrDefault(IsKnownCameraApp)
            ?? CameraAppInUse(inUse);
    }

    private static bool IsBrowser(CameraUse use) =>
        ProgramOf(use) is { } program && BrowserPrograms.Any(b => string.Equals(b, program, StringComparison.OrdinalIgnoreCase));

    private const string FinishPageBrowserStart = "the browser with HeatCaller's finish camera page (";

    /// <summary>What a browser using a camera is called while HeatCaller's own finish camera page is open (bug hunt 28 lookback).</summary>
    internal static string FinishPageBrowserName(string program) => FinishPageBrowserStart + program + ")";

    /// <summary>Whether a name the camera check gave is an app on the known list (Elgato Studio, Teams, Zoom...), not "another app (...)".</summary>
    internal static bool IsKnownCameraApp(string? heldBy) =>
        heldBy is { Length: > 0 } && CameraApps.Any(a => a.Name == heldBy);

    /// <summary>
    /// Apps made to drive a club's own camera (the Facecam's Elgato apps,
    /// Logitech's, NVIDIA Broadcast): one using a camera most likely has
    /// the stream camera. Calls and the Windows Camera app are not here:
    /// they usually have the laptop's own webcam.
    /// </summary>
    private static readonly string[] CameraTakers = ["Elgato Studio", "Elgato Camera Hub", "NVIDIA Broadcast", "Logi Tune", "Logi Capture"];

    /// <summary>Whether a name the camera check gave is an app that takes the club's camera for itself, not a call app or another app.</summary>
    internal static bool AppTakesCamera(string? heldBy) =>
        heldBy is { Length: > 0 } && CameraTakers.Contains(heldBy);

    /// <summary>
    /// Whether the app named as using the camera holds back HeatCaller's
    /// own Restart camera: only an app that takes the club's camera for
    /// itself (Elgato Studio, Camera Hub, Logi Tune, NVIDIA Broadcast).
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 #3; narrows bug hunt 27 M7): any app
    /// Windows recorded as using any webcam blocked the auto restart -
    /// HeatCaller's own finish camera page in the browser, or a call on the
    /// laptop's built-in webcam - though neither has the stream camera, so
    /// a black stream camera was never restarted by itself. An app not on
    /// the list is still named on the light as a hint; it no longer stops
    /// the restart.
    /// WHY (30 Nov 2026, bug hunt 28 lookback): Teams, Zoom, Skype and the
    /// Windows Camera app still blocked it, so a Teams or Zoom call on the
    /// laptop's own webcam still held the restart back for a capped
    /// Facecam and was blamed for it. Windows can't say which camera an app
    /// has, and those usually have the laptop's own, so they are a hint
    /// now and the restart runs; only the camera makers' apps block.
    /// </remarks>
    /// <param name="appHoldsCamera">AppHoldsCamera's answer (OBS on this laptop and an app named).</param>
    internal static bool AppBlocksAutoRestart(bool appHoldsCamera, string heldBy) =>
        appHoldsCamera && AppTakesCamera(heldBy);

    /// <summary>
    /// The Camera and OBS light's words about an app using a camera, put
    /// after "The camera picture is black." and the like; null to name none.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 lookback): every app named got "is
    /// using the camera: close it, then press Restart camera", while for
    /// any app but a camera maker's HeatCaller was restarting the camera by
    /// itself on the same row. The words follow the restart's rule now: a
    /// camera maker's app is told to be closed; any other app is a "may
    /// be" hint, for if the picture doesn't come back; and the finish
    /// camera page's browser is never told to be closed (that loses the
    /// photo finish).
    /// </remarks>
    internal static string? CameraHeldByWords(bool obsOnThisPc, string heldBy)
    {
        if (!AppHoldsCamera(obsOnThisPc, heldBy))
        {
            return null;
        }

        if (AppTakesCamera(heldBy))
        {
            return $"{Capital(heldBy)} is using the camera: close it, then press Restart camera.";
        }

        if (heldBy.StartsWith(FinishPageBrowserStart, StringComparison.Ordinal))
        {
            return "HeatCaller's finish camera page may have taken this camera when it couldn't find its own: plug the finish-line camera in and reload that page, then press Restart camera.";
        }

        return $"{Capital(heldBy)} may be using it: if the picture doesn't come back, close that app, then press Restart camera.";
    }

    private static string Capital(string words) => words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];

    /// <summary>
    /// The auto restart's count after a camera watch, from the app named
    /// as using the camera before and now: one try back when an app was
    /// named, every try is used up, and now no app is; once a spell.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 lookback): with an app named that
    /// doesn't hold the restart back, the three tries could all be spent
    /// while it really had the camera, and when the director closed it
    /// nothing restarted the camera by itself (under bug hunt 27 the
    /// restart had waited for the app to close). The app going away gives
    /// one try back, once a spell of trouble, so a Windows record that
    /// comes and goes can't restart the camera for ever. Only a watch with
    /// the camera still in trouble counts: a restart's own "not known yet"
    /// names no app, and that is not the app closing.
    /// </remarks>
    /// <param name="givenBack">A try was already given back in this spell of trouble.</param>
    /// <param name="heldByBefore">The app named at the last watch with the camera in trouble.</param>
    /// <param name="stillInTrouble">The camera still has a problem the restart is for (CameraProblemOf is not None).</param>
    /// <returns>The count, whether a try has been given back, and the app to remember for next time.</returns>
    internal static (AutoRestartCount Count, bool GivenBack, string HeldBy) AutoRestartAfterAppGone(AutoRestartCount count, bool givenBack,
        string heldByBefore, string heldByNow, bool stillInTrouble)
    {
        // A fresh count is a new spell (the camera was fine): it may be given one back again.
        if (count.For == CameraProblem.None && count.Tries == 0)
        {
            return (count, false, string.Empty);
        }

        if (!stillInTrouble)
        {
            return (count, givenBack, heldByBefore);
        }

        return !givenBack && heldByBefore.Length > 0 && heldByNow.Length == 0 && count.Tries >= AutoRestartTries
            ? (count with { Tries = AutoRestartTries - 1 }, true, heldByNow)
            : (count, givenBack, heldByNow);
    }

    /// <summary>
    /// The auto restart's count when OBS goes away (closed, or the link
    /// dropped): the tries made for this spell are given back once, so the
    /// OBS that comes back gets its own; the spacing and the problems seen
    /// are kept.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 #C6): the count was kept through OBS
    /// closing and opening again. With the three tries used up on one OBS,
    /// the same black or frozen camera in the reopened OBS - often the very
    /// reason the director restarted OBS - got no restart by itself, and
    /// the light just waited for a press. Bug hunt 27 M1's cap is there so
    /// the camera can't be switched off and on all evening; giving the
    /// tries back only once a spell (until the camera is fine again) keeps
    /// that: a link that drops again and again gets three more tries in
    /// all, never three more on every drop, still 30 s apart.
    /// </remarks>
    /// <param name="givenBack">The tries were already given back for OBS going away in this spell.</param>
    /// <returns>The count, and whether they have been given back in this spell.</returns>
    internal static (AutoRestartCount Count, bool GivenBack) AutoRestartAfterObsGone(AutoRestartCount count, bool givenBack)
    {
        // A fresh count is a new spell (the camera was fine): nothing to give back yet.
        if (count == AutoRestartCount.Fresh)
        {
            return (count, false);
        }

        if (givenBack || count.Tries == 0)
        {
            return (count, givenBack);
        }

        return (count with { Tries = 0, For = CameraProblem.None }, true);
    }

    /// <summary>Whether the tries given back for OBS going away may be given back again: only in a new spell, once the camera was fine (bug hunt 29 #C6).</summary>
    internal static bool AutoRestartObsGivenBackAfter(AutoRestartCount count, bool givenBack) =>
        givenBack && count != AutoRestartCount.Fresh;

    /// <summary>How long after the finish camera page last asked for shots it still counts as open (it asks four times a second).</summary>
    internal static readonly TimeSpan FinishCameraPageGoneAfter = TimeSpan.FromSeconds(10);

    /// <summary>Whether HeatCaller's own finish camera page is open now, from when it last asked for shots (null: never). Pure.</summary>
    internal static bool FinishCameraPageOpen(DateTime? lastAskedUtc, DateTime nowUtc) =>
        lastAskedUtc is { } last && nowUtc - last <= FinishCameraPageGoneAfter;

    /// <summary>How far apart two shots of a camera OBS isn't showing may be and still be compared.</summary>
    internal static readonly TimeSpan NotShownShotsApart = TimeSpan.FromSeconds(15);

    /// <summary>
    /// What a camera OBS isn't showing (not in the program scene) is doing,
    /// from two shots of it: Moving only when the picture changed between
    /// them, else not known.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 #1 and #2): a camera not in the
    /// program scene took no shot at all and read "not known". Be right
    /// back and That's it for tonight are made without the camera, so with
    /// HeatCaller's own Be right back up the picture could never read
    /// moving again, and the race was never put back by itself; and before
    /// going live, with OBS opened on last night's closing card, the camera
    /// was never looked at. A camera OBS isn't showing can hand back an old
    /// picture, which mustn't read frozen or black, so only a picture that
    /// changes between shots counts here, and only from shots close
    /// together (an old shot from a Be right back minutes ago proves
    /// nothing). Black, the same picture twice, or no shot stay not known.
    /// </remarks>
    internal static StreamChain.Picture NotShownPicture(CameraFrame? earlier, DateTime? earlierUtc, CameraFrame? later, DateTime laterUtc) =>
        earlier is not null && later is not null && earlierUtc is { } at
        && laterUtc - at <= NotShownShotsApart && laterUtc > at
        && ObsFrameCheck.Judge(earlier, later) == CameraPicture.Moving
            ? StreamChain.Picture.Moving
            : StreamChain.Picture.Unknown;

    /// <summary>
    /// Whether HeatCaller switches OBS to Starting soon once, before going
    /// live, so the camera is in the program scene and its checks run.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 #2): OBS opens on the scene it last
    /// showed, which after a streamed night is That's it for tonight. The
    /// camera isn't in it, so a black or frozen camera, or one Elgato
    /// Studio was holding, showed nothing wrong before going live and the
    /// auto Restart camera never ran; the black picture was first seen on
    /// Starting soon, in front of viewers. Now, once a connection, with OBS
    /// neither streaming nor recording (and both answers heard), showing
    /// That's it for tonight or a Be right back HeatCaller isn't holding,
    /// and nothing streamed or asked of the night yet in this run (so a
    /// closing card from tonight's own Stop is left up), HeatCaller puts
    /// Starting soon up. Never while Go live, Set up OBS or Fix all runs.
    /// </remarks>
    /// <param name="programScene">OBS's program scene, read fresh; null when OBS didn't say.</param>
    /// <param name="nightStartedThisRun">OBS was seen streaming or recording in this run, or the night asked for an opening or closing card (Go live, Stop, Be right back).</param>
    internal static bool PreLiveShowsStartingSoon(bool doneThisConnection, bool streamAndRecordKnown, bool streaming, bool recording,
        string? programScene, bool beRightBackHeld, bool autoBeRightBackOn, bool nightStartedThisRun, bool longRunGoing) =>
        !doneThisConnection && streamAndRecordKnown && !streaming && !recording
        && !beRightBackHeld && !autoBeRightBackOn && !nightStartedThisRun && !longRunGoing
        && (programScene == ObsSetupPlan.ThatsIt || programScene == ObsSetupPlan.BeRightBack);

    /// <summary>What the tick does when Starting soon is due before going live.</summary>
    internal enum PreLiveStep { None, SwitchToStartingSoon, SayPressStartingSoon }

    /// <summary>
    /// What the tick does with Starting soon due before going live: switch
    /// OBS only with automatic scene switching on, else say so.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 lookback): the switch checked no
    /// setting, so with automatic scene switching off - "a club with
    /// somebody on OBS keeps doing it by hand" - HeatCaller still moved
    /// OBS's picture by itself. With it off, the director is told to
    /// press Starting soon instead, and OBS is left alone.
    /// </remarks>
    /// <param name="switchScenesOn">The setting Switch OBS scenes with the race (AppSettings.ObsSwitchScenes).</param>
    internal static PreLiveStep PreLiveStepFor(bool due, bool switchScenesOn) =>
        !due ? PreLiveStep.None : switchScenesOn ? PreLiveStep.SwitchToStartingSoon : PreLiveStep.SayPressStartingSoon;

    /// <summary>
    /// The camera watch's part in the pre-live decision: whether it is
    /// decided by this watch (done), and whether OBS's program scene is
    /// read for the tick to decide on.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 lookback): "once a connection" was
    /// only marked when the camera was seen not shown, so with the camera
    /// in the program scene at connect the decision waited, maybe for
    /// hours, and fired the first time OBS was on That's it for tonight or
    /// Be right back - one an OBS operator picked, or one left up after a
    /// recording. Now the first watch OBS answers decides it: camera shown,
    /// done with no switch; not shown, the scene is read and the tick
    /// decides at once. A watch where OBS didn't say leaves it for the next.
    /// </remarks>
    /// <param name="cameraShown">Whether the camera is in OBS's program scene; null when OBS didn't say.</param>
    internal static (bool Done, bool ReadScene) PreLiveAfterWatch(bool done, bool? cameraShown) =>
        done ? (true, false)
        : cameraShown == true ? (true, false)
        : cameraShown == false ? (false, true)
        : (false, false);

    /// <summary>
    /// Whether this run has had its first look at OBS's program scene for
    /// Be right back (bug hunt 30 N2), after a camera watch: the camera in
    /// the program scene is a look too, as Be right back has no camera.
    /// Not shown leaves it to the tick, which reads the scene. Pure.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 31 N1): only a read scene counted, so a run
    /// that began on a race scene never had its first look, and the first
    /// reconnect onto a Be right back picked in OBS's own window was taken
    /// up as "from before HeatCaller restarted".
    /// </remarks>
    internal static bool BeRightBackLookedAfterWatch(bool lookedBefore, bool? cameraShown) =>
        lookedBefore || cameraShown == true;

    /// <summary>
    /// Whether the open piece's link is checked with YouTube again on this
    /// pass of the stream watch (S4.2): a new video; one not playable, every
    /// two minutes; or one playable that the relay still counts refused,
    /// every two minutes, so the ask to the relay to look again (S4.5) is
    /// sent again until it takes. Pure.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 31 N6): a playable video was never due
    /// again, so the one ask that followed was all there was. Lost to a
    /// full upload, the relay kept the video refused, maybe for a day, and
    /// Check again did nothing.
    /// </remarks>
    internal static bool LinkCheckDue(string id, string checkedId, YouTubeVerdict? verdict, bool relayRefusesIt, TimeSpan sinceChecked) =>
        id != checkedId
        || ((verdict != YouTubeVerdict.Playable || relayRefusesIt) && sinceChecked >= TimeSpan.FromMinutes(2));

    /// <summary>
    /// Whether the pre-live decision is used up by this tick's look, from
    /// what the rule says with the long run left out of it.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 #C1b): it was used up on every look,
    /// also when the only "no" was a Fix all, Set up OBS or Go live still
    /// running. Fix all starts OBS, the camera watch reads OBS's scene in
    /// the middle of the run, the rule said no because of the run, and OBS
    /// stayed on That's it for tonight with the camera never checked. Now a
    /// look that would have put Starting soon up but for the long run
    /// leaves it undecided, and the first look after the run decides.
    /// </remarks>
    /// <param name="dueWithoutLongRun">PreLiveShowsStartingSoon with longRunGoing false.</param>
    internal static bool PreLiveDecidedAfterLook(bool dueWithoutLongRun, bool longRunGoing) =>
        !(dueWithoutLongRun && longRunGoing);

    /// <summary>
    /// The race night (StreamTonight.NightOf) the stream was last seen
    /// started in: OBS streaming or recording, or the night newly asking
    /// for an opening or closing card; else as before.
    /// </summary>
    /// <param name="topTailBefore">The opening or closing card the night wanted at the last tick (StreamNightFlow.TopTailWanted).</param>
    internal static DateTime? NightStartedAfterTick(DateTime? startedNight, DateTime nowNight, bool streamingOrRecording,
        string topTailBefore, string topTailNow) =>
        streamingOrRecording || (topTailNow.Length > 0 && !string.Equals(topTailBefore, topTailNow, StringComparison.Ordinal))
            ? nowNight
            : startedNight;

    /// <summary>
    /// Whether tonight's stream has started, for the pre-live Starting soon
    /// (PreLiveShowsStartingSoon's nightStartedThisRun).
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 #C1a): "seen this run" was only ever
    /// set, never let go at 6am, and the closing card the night asked for
    /// (That's it for tonight, after Stop) was kept too. With HeatCaller
    /// left open overnight - a two-day meeting - the second day's OBS
    /// opening on the first day's That's it for tonight was never switched
    /// to Starting soon, so the camera was never checked before going live
    /// (a lens cap, a black picture, Elgato Studio holding it). Hunt 28
    /// promised "only when nothing has started tonight". Now it is keyed
    /// to the race night, 6am to 6am. The other way round: after a
    /// HeatCaller restart later the same night, after a Stop, nothing in
    /// memory said tonight had started, and the closing card was swapped
    /// for Starting soon; a piece of tonight's stream (kept on disk) or a
    /// recording HeatCaller started tonight (kept on disk) says so now.
    /// </remarks>
    /// <param name="startedNight">The race night the stream was last seen started in this run (NightStartedAfterTick), or null.</param>
    /// <param name="piecesTonight">Pieces of tonight's stream kept on disk (StreamTonight), tests included.</param>
    /// <param name="ourRecordingTonight">A recording HeatCaller started, kept on disk (ObsRecordingNote).</param>
    internal static bool NightStartedTonight(DateTime? startedNight, DateTime nowNight, int piecesTonight, bool ourRecordingTonight) =>
        startedNight == nowNight || piecesTonight > 0 || ourRecordingTonight;

    /// <summary>How long a note that HeatCaller started OBS's recording is believed after a restart (as long as a stream piece left open, StreamTonight).</summary>
    internal static readonly TimeSpan RecordingNoteLasts = TimeSpan.FromHours(20);

    /// <summary>Whether a note, read from disk, that HeatCaller started OBS's recording at <paramref name="startedUtc"/> still counts (bug hunt 29 #C2).</summary>
    internal static bool RecordingNoteHolds(DateTime? startedUtc, DateTime nowUtc) =>
        startedUtc is { } at && nowUtc >= at && nowUtc - at < RecordingNoteLasts;

    /// <summary>
    /// Whether HeatCaller still counts OBS's recording as its own after one
    /// tick with both of OBS's answers in, and whether OBS has been seen
    /// recording since HeatCaller started it.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 #C2): "HeatCaller started the
    /// recording" lived only in memory and was never let go except by
    /// HeatCaller's own stop. Restarted mid-stream, HeatCaller forgot it,
    /// so after Stop nothing stopped the recording (OBS recorded all
    /// night), and the next Go live that needed Set up OBS was refused with
    /// "Stop OBS's recording first". The other way round: OBS closing
    /// mid-stream ended HeatCaller's recording but the note stayed, so a
    /// recording the club started itself later was stopped by HeatCaller
    /// when the stream stopped. The note is kept on disk now (see
    /// ObsRecordingNote), and let go when OBS, answering, isn't recording
    /// after it was seen recording - OBS closed, or stopped from OBS - or
    /// at the first answer after HeatCaller starts with OBS not recording.
    /// Not let go just after HeatCaller asked OBS to start: OBS's own word
    /// that it is recording can come a moment after its answer to the ask.
    /// </remarks>
    /// <param name="firstAnswerThisRun">This is the first tick since HeatCaller started with both of OBS's answers in.</param>
    internal static (bool Ours, bool SeenRecording) RecordingOursAfter(bool ours, bool seenRecording, bool firstAnswerThisRun, bool obsRecording)
    {
        if (!ours)
        {
            return (false, false);
        }

        if (obsRecording)
        {
            return (true, true);
        }

        return seenRecording || firstAnswerThisRun ? (false, false) : (true, false);
    }

    /// <summary>How far apart the note's time and the start of OBS's recording can be and still be the same recording (bug hunt 29 lookback).</summary>
    internal static readonly TimeSpan RecordingNoteMatchesWithin = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Whether a note read back from disk after a restart is taken: it still
    /// holds (RecordingNoteHolds), OBS is recording, and that recording
    /// started (now less GetRecordStatus' outputDuration, ObsStatus.RecordingSinceUtc)
    /// within about a minute of the note's time. Not known when it started: not taken. Pure.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 lookback): #C2 held only the note's time,
    /// believed for 20 hours. HeatCaller's recording stopped from OBS while
    /// HeatCaller was closed, and the club's own recording started the next
    /// afternoon, was taken for HeatCaller's when HeatCaller opened, and
    /// stopped with the stream. Only the recording the note was written for
    /// is taken now; any other lets the note go. When OBS doesn't say how
    /// long it has been recording, the recording is left as the club's: a
    /// recording of HeatCaller's left running is the smaller harm than
    /// stopping one the club started.
    /// </remarks>
    internal static bool RecordingNoteTaken(DateTime? noteUtc, DateTime nowUtc, bool obsRecording, DateTime? recordingSinceUtc) =>
        RecordingNoteHolds(noteUtc, nowUtc) && obsRecording && recordingSinceUtc is { } since
        && (since - noteUtc!.Value).Duration() <= RecordingNoteMatchesWithin;

    /// <summary>
    /// The club's saved camera, when OBS's list shows it usable beside
    /// another usable camera of the same name; else what was known, while it
    /// is still about the saved camera. Null: no twin known. Pure.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 lookback): #C5 found the saved camera by
    /// name when only one usable camera had it, so with the club's camera
    /// unplugged its twin was taken for it. Learnt only while both are
    /// plugged in: a list with the saved camera greyed out and one of its
    /// name usable is also what the same camera moved to another USB socket
    /// looks like, so it can't say there's a twin. Forgotten when another
    /// camera is saved.
    /// </remarks>
    /// <param name="known">What was known (AppSettings.StreamCameraTwinOf).</param>
    /// <param name="saved">The club's saved camera (AppSettings.StreamCameraDeviceId).</param>
    /// <param name="cameras">OBS's list, or null when it wasn't read.</param>
    internal static string? CameraTwinAfter(string? known, string? saved, IReadOnlyList<ObsCamera>? cameras)
    {
        if (saved is not { Length: > 0 })
        {
            return null;
        }

        var stillKnown = known == saved ? saved : null;
        var name = ObsSetup.CameraNameOf(saved);

        if (cameras is null || name.Length == 0)
        {
            return stillKnown;
        }

        var twinListed = cameras.Any(c => c.Enabled && c.DeviceId == saved)
            && cameras.Any(c => c.Enabled && c.DeviceId != saved && ObsSetup.CameraNameOf(c.DeviceId) == name);
        return twinListed ? saved : stillKnown;
    }

    /// <summary>
    /// Whether Starting soon before going live has been decided for the race
    /// night <paramref name="nowNight"/>: decided in it (6am to 6am). Pure.
    /// WHY (1 Dec 2026, bug hunt 29 lookback): the decision was a yes or no
    /// let go only when OBS went away, so with HeatCaller and OBS both left
    /// running overnight the next night's first look never happened.
    /// </summary>
    /// <param name="decidedNight">The race night it was decided in (StreamTonight.NightOf), or null.</param>
    internal static bool PreLiveDecidedTonight(DateTime? decidedNight, DateTime nowNight) =>
        decidedNight == nowNight;

    /// <summary>What is kept after a decision: the race night it was made in, or null for not decided.</summary>
    internal static DateTime? PreLiveNightAfter(bool decided, DateTime nowNight) =>
        decided ? nowNight : null;

    /// <summary>
    /// What the Camera box shows for each camera in OBS's list: its name,
    /// and for a second (third...) camera with the same name, the name with
    /// its number, as "USB Video Device (2)".
    /// WHY (1 Dec 2026, bug hunt 29 #C5): two cameras with the same name
    /// (two "USB Video Device", say) were listed as the same words twice,
    /// so the director couldn't tell which one was being picked.
    /// </summary>
    internal static IReadOnlyList<string> CameraLabels(IReadOnlyList<ObsCamera> cameras)
    {
        var counts = cameras.GroupBy(c => c.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var labels = new List<string>(cameras.Count);

        foreach (var camera in cameras)
        {
            var n = seen[camera.Name] = seen.GetValueOrDefault(camera.Name) + 1;
            labels.Add(counts[camera.Name] > 1 && n > 1 ? $"{camera.Name} ({n})" : camera.Name);
        }

        return labels;
    }

    /// <summary>What HeatCaller says when it puts Starting soon up before going live (bug hunt 28 #2).</summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 lookback): it said "Nobody is watching
    /// yet", but OBS's virtual camera isn't checked, so that could be false.
    /// </remarks>
    internal static string PreLiveStartingSoonWords(string scene) =>
        $"OBS opened on {scene}, which has no camera, so HeatCaller put Starting soon up to check the camera before you go live. OBS wasn't streaming or recording.";

    /// <summary>What HeatCaller says instead when automatic scene switching is off (bug hunt 28 lookback).</summary>
    internal static string PreLivePressStartingSoonWords(string scene) =>
        $"OBS opened on {scene}, which has no camera, so the camera can't be checked. Before you go live, press Starting soon under What people see.";

    /// <summary>
    /// The program a record of camera use is for: the file name without
    /// .exe for a program ("C:#Program Files#Zoom#bin#Zoom.exe" is Zoom), or
    /// the package name before its publisher id for a Store app
    /// ("MSTeams_8wekyb3d8bbwe" is MSTeams).
    /// </summary>
    internal static string ProgramOf(CameraUse use)
    {
        var name = use.KeyName.Trim();

        if (use.Packaged)
        {
            var cut = name.IndexOf('_');
            return cut > 0 ? name[..cut] : name;
        }

        var file = name[(name.LastIndexOfAny(['#', '\\', '/']) + 1)..];
        return file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file;
    }

    /// <summary>
    /// The log line for a change in what the camera check knows (30 Nov 2026:
    /// the pulled cord left nothing in the log), or null when nothing worth a
    /// line changed (not known yet, or back to not known).
    /// </summary>
    internal static string? CameraLogLine(
        (StreamChain.Picture Picture, bool Unplugged, bool Failing) before,
        (StreamChain.Picture Picture, bool Unplugged, bool Failing) after,
        string cameraName)
    {
        var camera = cameraName.Length > 0 ? $"The camera ({cameraName})" : "The camera";

        if (after.Unplugged != before.Unplugged)
        {
            return after.Unplugged ? $"{camera} isn't in OBS's list of cameras: unplugged?" : $"{camera} is plugged in again.";
        }

        if (after.Failing != before.Failing)
        {
            return after.Failing ? "OBS isn't giving HeatCaller a picture from the camera." : "OBS is giving a camera picture again.";
        }

        if (after.Picture == before.Picture || after.Picture == StreamChain.Picture.Unknown)
        {
            return null;
        }

        return after.Picture switch
        {
            StreamChain.Picture.Frozen => "The camera picture has frozen.",
            StreamChain.Picture.Black => "The camera picture is black.",
            _ => before.Picture is StreamChain.Picture.Frozen or StreamChain.Picture.Black ? "The camera picture is moving again." : null,
        };
    }

    // ---- S3.4: quality ----

    /// <summary>The qualities the picker offers, best first. The last is the floor.</summary>
    internal static readonly IReadOnlyList<StreamQualityChoice> Ladder =
    [
        new(1920, 1080, 60, 9000, 2, false),
        new(1920, 1080, 30, 6000, 2, false),
        new(1280, 720, 30, 3000, 2, false),
        new(1280, 720, 30, 1500, 2, true),
    ];

    /// <summary>
    /// The quality to set: the one picked by name, or from the upload speed
    /// when none is picked (or the name isn't one HeatCaller knows). Null when
    /// neither is known, so OBS's own video settings are left alone.
    /// </summary>
    internal static StreamQualityChoice? QualityFor(string? pickedName, double uploadMbps, bool gpuEncoder)
    {
        var name = (pickedName ?? string.Empty).Trim();

        if (name.Length > 0 && Ladder.FirstOrDefault(q => QualityKey(q) == name) is { } picked)
        {
            return picked;
        }

        return uploadMbps > 0 ? StreamQuality.For(uploadMbps, gpuEncoder) : null;
    }

    /// <summary>A quality's saved name: "1080p60", or "720p30 1500" for the floor.</summary>
    internal static string QualityKey(StreamQualityChoice q) => q.TooSlow ? $"{q.Name} {q.VideoKbps}" : q.Name;

    /// <summary>
    /// The next quality down from <paramref name="current"/> (Lower the
    /// quality), or null when it's already at the floor. With nothing known,
    /// 720p30 - the step that most often steadies a struggling upload.
    /// </summary>
    internal static StreamQualityChoice? LowerThan(StreamQualityChoice? current)
    {
        if (current is null)
        {
            return Ladder[2];
        }

        return Ladder.FirstOrDefault(q => q.VideoKbps < current.VideoKbps);
    }

    /// <summary>"OBS's disk has 120 GB free: about 30 hours of recording at 1080p30." Empty when not known.</summary>
    internal static string FreeDiskWords(double? availableMb, StreamQualityChoice? quality)
    {
        if (availableMb is not { } mb || mb <= 0)
        {
            return string.Empty;
        }

        var gb = mb / 1024;
        var free = gb >= 10 ? $"{gb:0} GB" : $"{gb:0.#} GB";

        if (quality is null || quality.GigabytesPerHour <= 0)
        {
            return $"OBS's disk has {free} free.";
        }

        var hours = gb / quality.GigabytesPerHour;
        var words = hours < 1 ? "under an hour" : hours < 2 ? "about an hour" : $"about {Math.Floor(hours):0} hours";
        return $"OBS's disk has {free} free: {words} of recording at {quality.Name}."
               + (hours < 4 ? " That may not last the night." : string.Empty);
    }

    // ---- S3.3: the overlay's address follows the laptop ----

    /// <summary>
    /// When YouTube ended tonight's broadcast while OBS keeps sending, for the
    /// YouTube light; null once OBS stops, or once the open piece has a video
    /// other than the ended one (Go live made a new broadcast).
    /// </summary>
    internal static DateTime? EndedWhileStreaming((string Video, DateTime EndedUtc)? ended, bool obsStreaming, string? openPieceVideo) =>
        ended is { } e && obsStreaming && (string.IsNullOrEmpty(openPieceVideo) || openPieceVideo == e.Video) ? e.EndedUtc : null;

    /// <summary>The address of a look (an overlay layout) on the laptop's server; blank is Race night (auto).</summary>
    internal static string LookUrl(string laptopBaseUrl, string? layoutId) =>
        laptopBaseUrl.Trim().TrimEnd('/') + "/overlay/" + (string.IsNullOrWhiteSpace(layoutId) ? OverlayLayouts.AutoId : layoutId.Trim());

    /// <summary>L15: the Stream ended state's line - how long it ran, the most watching, and the chapters.</summary>
    internal static string EndedWords(DateTime? startedUtc, DateTime endedUtc, int? peakViewers, bool chapters)
    {
        var parts = new List<string>();

        if (startedUtc is { } start && endedUtc > start)
        {
            var ran = endedUtc - start;
            parts.Add("Ran " + (ran.TotalHours >= 1 ? ran.ToString(@"h\:mm\:ss") : ran.ToString(@"m\:ss")));
        }

        if (peakViewers is { } peak)
        {
            parts.Add($"most watching {peak}");
        }

        if (chapters)
        {
            parts.Add("Copy chapters is in the strip above");
        }

        parts.Add("OBS's recording, if it kept one, is in OBS's recording folder");
        return string.Join(" · ", parts) + ".";
    }

    /// <summary>
    /// The address OBS's overlay source should have now: the same overlay
    /// page (its path, so a layout picked on Local Screens stays picked) on
    /// the laptop's address of the moment. Null when nothing needs changing,
    /// or the source holds something that isn't one of HeatCaller's overlay
    /// pages (the club's own page is left alone).
    /// </summary>
    internal static string? FollowedOverlayUrl(string? obsHas, string? laptopBaseUrl)
    {
        if (string.IsNullOrWhiteSpace(laptopBaseUrl)
            || !Uri.TryCreate((obsHas ?? string.Empty).Trim(), UriKind.Absolute, out var has)
            || has.Scheme is not ("http" or "https")
            || !has.AbsolutePath.StartsWith("/overlay/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var wanted = laptopBaseUrl.Trim().TrimEnd('/') + has.PathAndQuery;
        return ObsSetup.OverlayNeedsUpdate(obsHas, wanted) ? wanted : null;
    }

    /// <summary>
    /// Every HeatCaller browser source whose laptop address is out of date,
    /// with the address it should have: the overlay, and the opening and
    /// closing card (/overlay/between). Empty outside HeatCaller's own
    /// collection or with nothing to change.
    /// WHY (28 Nov 2026, stream setup plan S3.3, look-back): only the
    /// overlay followed the laptop; the card Set up OBS adds to Starting
    /// soon, Be right back and That's it for tonight kept the old address.
    /// </summary>
    internal static IReadOnlyList<(string Input, string Url)> FollowedSources(ObsLookResult look, string? laptopBaseUrl)
    {
        var moves = new List<(string Input, string Url)>();

        if (!look.CollectionCurrent)
        {
            return moves;
        }

        if (FollowedOverlayUrl(look.OverlayUrl, laptopBaseUrl) is { } overlay)
        {
            moves.Add((ObsSetupPlan.OverlayInput, overlay));
        }

        if (FollowedOverlayUrl(look.CardUrl, laptopBaseUrl) is { } card)
        {
            moves.Add((ObsSetupPlan.CardInput, card));
        }

        return moves;
    }

    /// <summary>
    /// The address OBS's "HeatCaller sound" source should have now: the
    /// stream mix on the laptop's address of the moment. Null when nothing
    /// needs changing, or the source holds something that isn't HeatCaller's
    /// stream mix (a club's own sound address is left alone).
    /// WHY (29 Nov 2026, bug hunt 25 #19): the overlay and the card followed
    /// the laptop to a new address (another venue, a new lease from the
    /// router) and the sound source did not - nothing ever looked at it. With
    /// OBS on a second PC the graphics came back by themselves and the stream
    /// went out with no HeatCaller sound, the source still asking the old
    /// address. Kept apart from FollowedSources on purpose: its caller writes
    /// a browser source's "url", and this source keeps its address in "input".
    /// </summary>
    internal static string? FollowedSoundUrl(string? obsHas, string? laptopBaseUrl)
    {
        if (string.IsNullOrWhiteSpace(laptopBaseUrl)
            || !Uri.TryCreate((obsHas ?? string.Empty).Trim(), UriKind.Absolute, out var has)
            || has.Scheme is not ("http" or "https")
            || !string.Equals(has.AbsolutePath.TrimEnd('/'), ObsSetupPlan.StreamAudioPath, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var wanted = ObsSetupPlan.StreamAudioUrlFor(laptopBaseUrl);
        return ObsSetup.OverlayNeedsUpdate(obsHas, wanted) ? wanted : null;
    }

    private static readonly TimeSpan ObsSoundAsk = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Reads the address in OBS's "HeatCaller sound" source and, when the
    /// laptop has moved (FollowedSoundUrl), gives it the new one. For the
    /// once-a-minute look, beside the overlay and the card; only inside
    /// HeatCaller's own collection. Null when there was nothing to change.
    /// </summary>
    internal static async Task<ObsResult?> FollowSoundAsync(IObsRequests obs, ObsLookResult look, string? laptopBaseUrl, CancellationToken token)
    {
        if (!look.CollectionCurrent || string.IsNullOrWhiteSpace(laptopBaseUrl))
        {
            return null;
        }

        var settings = ObsJson.Data(await obs.RequestAsync("GetInputSettings", new { inputName = ObsSetupPlan.SoundInput }, ObsSoundAsk, token));
        var has = settings.ValueKind == System.Text.Json.JsonValueKind.Object && settings.TryGetProperty("inputSettings", out var inside)
            ? ObsJson.Text(inside, "input")
            : string.Empty;

        if (FollowedSoundUrl(has, laptopBaseUrl) is not { } wanted)
        {
            return null;
        }

        var answer = await obs.RequestAsync("SetInputSettings", new
        {
            inputName = ObsSetupPlan.SoundInput,
            inputSettings = new Dictionary<string, object?> { ["input"] = wanted },
            overlay = true,
        }, ObsSoundAsk, token);

        return ObsJson.Succeeded(answer)
            ? new ObsResult(true, "OBS's HeatCaller sound has the laptop's new address.")
            : new ObsResult(false, SoundDidNotFollowWords);
    }

    /// <summary>
    /// What the OBS card says when OBS refused the sound source's new address.
    /// WHY (29 Nov 2026, bug hunt 25 #19, lookback): it ended "Press Set up
    /// OBS." But this runs from the once-a-minute look while OBS is
    /// streaming too, and Set up OBS is refused while streaming, so a
    /// director who did as told mid-stream was only told it can't be done,
    /// and the same words came back every minute. The words now hold whether
    /// OBS is streaming or not.
    /// </summary>
    internal const string SoundDidNotFollowWords = "OBS didn't take the laptop's new address for HeatCaller's sound, so the stream may have no HeatCaller sound. In OBS, check the HeatCaller sound source. Set up OBS puts it right, once OBS is not streaming.";

    // ---- S4.7 and S6: the relay's video/live ----

    /// <summary>
    /// The relay's public video/live address for the club, with tonight's
    /// test token when the open piece is a test (S6, L23): without it the
    /// relay never shows a test piece, so Test the stream could never see
    /// its own picture reach the phones. Null without a relay set up.
    /// </summary>
    internal static string? RelayLiveAddress(string? relayBaseUrl, string? club, string? testToken)
    {
        var root = (relayBaseUrl ?? string.Empty).Trim().TrimEnd('/');
        var name = (club ?? string.Empty).Trim();

        if (root.Length == 0 || name.Length == 0)
        {
            return null;
        }

        var address = $"{root}/api/v1/c/{Uri.EscapeDataString(name)}/video/live";
        return string.IsNullOrEmpty(testToken) ? address : address + "?test=" + Uri.EscapeDataString(testToken);
    }

    /// <summary>The club's Live page on the relay, which the director's test link opens. Empty without a relay.</summary>
    internal static string LivePageAddress(string? relayBaseUrl, string? club)
    {
        var root = (relayBaseUrl ?? string.Empty).Trim().TrimEnd('/');
        var name = (club ?? string.Empty).Trim();
        return root.Length == 0 || name.Length == 0 ? string.Empty : $"{root}/c/{Uri.EscapeDataString(name)}/live";
    }

    // ---- S5.15: chapters ----

    /// <summary>One race for the chapters, on the laptop's clock.</summary>
    internal readonly record struct RaceOnLaptop(string Title, DateTime GreenFlagLaptopUtc);

    /// <summary>
    /// Tonight's races as YouTubeChapters wants them: on Google's clock
    /// (laptop time plus the measured offset, N1 - GoogleHttp.ToLaptopUtc
    /// takes it off again), only the races inside the piece.
    /// </summary>
    internal static IReadOnlyList<ChapterRace> ChapterRaces(
        IEnumerable<RaceOnLaptop> races, DateTime pieceStartLaptopUtc, DateTime? pieceEndLaptopUtc, TimeSpan? googleClockOffset)
    {
        var offset = googleClockOffset ?? TimeSpan.Zero;
        return races
            .Where(r => r.GreenFlagLaptopUtc >= pieceStartLaptopUtc.AddMinutes(-5)
                        && (pieceEndLaptopUtc is null || r.GreenFlagLaptopUtc <= pieceEndLaptopUtc))
            .Select(r => new ChapterRace(r.Title, r.GreenFlagLaptopUtc + offset))
            .ToList();
    }

    /// <summary>
    /// The chapter block for a piece, the same moments the race links use:
    /// green flag - piece start - lead-in + the club's nudge. Tier 2 passes
    /// YouTube's own start (Google's clock) and the offset; Tier 1 the
    /// piece's start on the laptop's clock and no offset.
    /// </summary>
    internal static string ChaptersBlock(
        IEnumerable<RaceOnLaptop> races, DateTime pieceStartLaptopUtc, DateTime? pieceEndLaptopUtc, DateTime videoStartUtc,
        TimeSpan? googleClockOffset, double nudgeSeconds, int leadInSeconds, string? resultsLink)
    {
        var chapterRaces = ChapterRaces(races, pieceStartLaptopUtc, pieceEndLaptopUtc, googleClockOffset);

        // A nudge of +5 s moves every race 5 s later in the video: the same
        // as the video having started 5 s earlier.
        var start = videoStartUtc - TimeSpan.FromSeconds(nudgeSeconds);
        return YouTubeChapters.Block(chapterRaces, start, TimeSpan.FromSeconds(Math.Clamp(leadInSeconds, 0, 30)), resultsLink);
    }

    // ---- S5.16: Schedule tonight's stream ----

    /// <summary>
    /// When Schedule tonight's stream says the broadcast starts: the first
    /// race of the night when that's still ahead (at least ten minutes off),
    /// else an hour from now.
    /// </summary>
    internal static DateTime ScheduleStartUtc(DateTime? firstRaceUtc, DateTime nowUtc) =>
        firstRaceUtc is { } first && first >= nowUtc.AddMinutes(10) && first <= nowUtc.AddHours(20) ? first : nowUtc.AddHours(1);

    // ---- S6: Test the stream ----

    /// <summary>One check of Test the stream.</summary>
    internal enum TestCheck
    {
        ObsConnected,
        ObsSending,
        OverlayAnswering,
        SoundAnswering,
        YouTubeShowsPicture,
        /// <summary>Signed in: YouTube says the club's stream is getting the picture (stream reliability phase 1).</summary>
        YouTubeGetsPicture,
        LinkPlayable,
        PhonesSeeIt,
    }

    /// <summary>What Test the stream has found so far. Null is "not known yet".</summary>
    internal sealed record TestFacts
    {
        public bool ObsConnected { get; init; }
        public bool ObsStreaming { get; init; }
        /// <summary>OBS's byte count grew while streaming.</summary>
        public bool ObsBytesGrowing { get; init; }
        public bool? OverlayAnswered { get; init; }

        /// <summary>
        /// OBS is on another PC: the graphics line passes only once that PC
        /// has loaded them (<see cref="ObsPcLoaded"/>). WHY (1 Dec 2026,
        /// plans/stream-network-setup-plan.md L10): the page was asked from
        /// this laptop, which no firewall stops, so the test passed while
        /// the OBS PC was kept out.
        /// </summary>
        public bool ObsPcElsewhere { get; init; }

        /// <summary>The OBS PC has asked for the laptop's pages during the test (true), hasn't in 30 s (false), or not yet (null).</summary>
        public bool? ObsPcLoaded { get; init; }

        /// <summary>Why the OBS PC is kept out, when HeatCaller knows (NetworkReach.Words); empty when it doesn't.</summary>
        public string ObsPcKeptOutWords { get; init; } = string.Empty;

        /// <summary>Null when the stream sound is off (nothing to check).</summary>
        public bool? SoundAnswered { get; init; }
        /// <summary>The director ticked "YouTube Studio shows the picture".</summary>
        public bool YouTubeConfirmed { get; init; }
        public string VideoId { get; init; } = string.Empty;
        public StreamChain.VideoCheck LinkCheck { get; init; }
        /// <summary>The video the relay's video/live answered (with the test token), null when not asked.</summary>
        public string? RelayLiveVideo { get; init; }
        public bool PublishingOn { get; init; }

        /// <summary>Signed in with YouTube: the test asks YouTube about the club's stream instead of a tick and a video link.</summary>
        public bool SignedIn { get; init; }

        /// <summary>Signed in: YouTube is getting the picture (true), gave up waiting for it (false), or not known yet (null). See <see cref="YouTubeGetsPictureFrom"/>.</summary>
        public bool? YouTubeGetsPicture { get; init; }

        /// <summary>Signed in: why the club's stream couldn't be had or its key put in OBS, shown in place of the YouTube check.</summary>
        public string? YouTubeRefused { get; init; }
    }

    /// <summary>How long OBS may send before a signed-in test says YouTube isn't getting the picture.</summary>
    internal static readonly TimeSpan YouTubeGetsPictureLimit = TimeSpan.FromSeconds(40);

    /// <summary>
    /// Whether YouTube is getting the picture, from its answer about the
    /// club's stream (liveStreams streamStatus) and how long OBS has been
    /// sending: true once it says "active"; false when OBS has sent for
    /// <see cref="YouTubeGetsPictureLimit"/> and it still doesn't; else null.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, plans/stream-reliability-plan.md phase 1; Asher: "I
    /// can't get streaming working now"): a signed-in club's test could never
    /// pass. It lets go of tonight's broadcast first, so no video is made and
    /// no link comes, but two of its checks waited for one, and a third waited
    /// for a box ticked by hand. YouTube itself says whether the club's stream
    /// is getting the picture, with no broadcast and nothing public.
    /// </remarks>
    internal static bool? YouTubeGetsPictureFrom(string? streamStatus, TimeSpan? sendingFor) =>
        string.Equals(streamStatus, "active", StringComparison.OrdinalIgnoreCase) ? true
        : sendingFor is { } sent && sent >= YouTubeGetsPictureLimit ? false
        : null;

    /// <summary>The words when OBS sends but YouTube's stream isn't getting it.</summary>
    internal const string YouTubeNotGettingWords =
        "OBS is sending, but YouTube isn't getting the picture. In OBS, Settings > Stream should say YouTube with the club's key (Go live puts it in); a VPN can also stop it.";

    /// <summary>One line of Test the stream's results.</summary>
    internal sealed record TestLine(TestCheck Check, bool? Passed, string Words);

    /// <summary>
    /// Every check of Test the stream in order, each passed, failed or still
    /// waiting, with the words for it.
    /// WHY (28 Nov 2026, stream setup plan S6): on 16 and 28 Nov the first a
    /// director knew of a broken link was a race night with no video. One
    /// button before doors open runs the whole chain and says where it breaks.
    /// </summary>
    internal static IReadOnlyList<TestLine> TestLines(TestFacts f)
    {
        var lines = new List<TestLine>
        {
            f.ObsConnected
                ? new(TestCheck.ObsConnected, true, "OBS is connected.")
                : new(TestCheck.ObsConnected, false, "OBS isn't connected. Open OBS and check the Camera and OBS row."),
            !f.ObsStreaming
                ? new(TestCheck.ObsSending, null, "Waiting for OBS to start streaming...")
                : f.ObsBytesGrowing
                    ? new(TestCheck.ObsSending, true, "OBS is sending a picture.")
                    : new(TestCheck.ObsSending, null, "OBS is streaming; checking it's sending..."),
            f.OverlayAnswered switch
            {
                true when f.ObsPcElsewhere => f.ObsPcLoaded switch
                {
                    true => new(TestCheck.OverlayAnswering, true, "The graphics page answers, and the OBS PC is loading it."),
                    false => new(TestCheck.OverlayAnswering, false, "The graphics page answers here, but the OBS PC hasn't loaded it. "
                        + (f.ObsPcKeptOutWords.Length > 0 ? f.ObsPcKeptOutWords : "Check both PCs are on the same network, and that OBS is on HeatCaller's scenes.")),
                    _ => new(TestCheck.OverlayAnswering, null, "Checking the OBS PC loads the graphics..."),
                },
                true => new(TestCheck.OverlayAnswering, true, "The graphics page answers."),
                false => new(TestCheck.OverlayAnswering, false, "The graphics page didn't answer. Start the phone pages server on Local Screens."),
                _ => new(TestCheck.OverlayAnswering, null, "Checking the graphics page..."),
            },
        };

        if (f.SoundAnswered is { } sound)
        {
            lines.Add(sound
                ? new(TestCheck.SoundAnswering, true, "The stream sound answers.")
                : new(TestCheck.SoundAnswering, false, "The stream sound didn't answer. Check Stream sound is on and the phone pages server is running."));
        }

        if (f.SignedIn)
        {
            // Phase 1: YouTube's own answer, and the club's pages only need
            // to be on; Go live puts tonight's video on them.
            lines.Add(f.YouTubeGetsPicture switch
            {
                true => new(TestCheck.YouTubeGetsPicture, true, "YouTube is getting the picture."),
                false => new(TestCheck.YouTubeGetsPicture, false, f.YouTubeRefused ?? YouTubeNotGettingWords),
                _ => new(TestCheck.YouTubeGetsPicture, null, f.ObsBytesGrowing ? "Asking YouTube whether it's getting the picture..." : "Waiting for OBS before asking YouTube..."),
            });

            lines.Add(f.PublishingOn
                ? new(TestCheck.PhonesSeeIt, true, "Online publishing is on, so Go live puts the video on the club's pages.")
                : new(TestCheck.PhonesSeeIt, false, "Online publishing is off, so no phone sees the video. Turn it on on the Club Website page."));

            return lines;
        }

        lines.Add(f.YouTubeConfirmed
            ? new(TestCheck.YouTubeShowsPicture, true, "YouTube Studio shows the picture.")
            : new(TestCheck.YouTubeShowsPicture, null, "Check YouTube Studio shows the picture, then tick the box below."));

        lines.Add(f.VideoId.Length == 0
            ? new(TestCheck.LinkPlayable, null, "Waiting for tonight's YouTube link...")
            : f.LinkCheck switch
            {
                StreamChain.VideoCheck.Playable => new(TestCheck.LinkPlayable, true, "YouTube lets the video play on drivers' phones."),
                StreamChain.VideoCheck.Refused => new(TestCheck.LinkPlayable, false, YouTubeWords.EmbeddingRefused),
                _ => new(TestCheck.LinkPlayable, null, "Asking YouTube whether the video plays on other sites..."),
            });

        lines.Add(!f.PublishingOn
            ? new(TestCheck.PhonesSeeIt, false, "Online publishing is off, so no phone sees the video. Turn it on on the Club Website page.")
            : f.VideoId.Length > 0 && f.RelayLiveVideo == f.VideoId
                ? new(TestCheck.PhonesSeeIt, true, "The club's pages are showing it: open the link below on your phone to watch it play.")
                : new(TestCheck.PhonesSeeIt, null, "Waiting for the club's pages to show it..."));

        return lines;
    }

    /// <summary>
    /// The verdict: passed when every check passed; failed at the first red
    /// one, or when time ran out with checks still waiting; else still going.
    /// </summary>
    internal static (bool? Passed, string Words) TestVerdict(IReadOnlyList<TestLine> lines, bool timeUp)
    {
        if (lines.FirstOrDefault(l => l.Passed == false) is { } red)
        {
            return (false, red.Words);
        }

        if (lines.All(l => l.Passed == true))
        {
            // Phase 1: a signed-in test goes as far as YouTube, not the phones.
            return (true, lines.Any(l => l.Check == TestCheck.YouTubeGetsPicture)
                ? "Everything works, from the camera to YouTube."
                : "Everything works, from the camera to drivers' phones.");
        }

        var waiting = lines.First(l => l.Passed is null);
        return timeUp ? (false, "Not finished in time: " + waiting.Words) : (null, waiting.Words);
    }

    // ---- S11: watch the output ----

    /// <summary>
    /// Whether to switch OBS to Be right back by itself (S11.1): only when the
    /// club ticked it, while racing, once per freeze or blackout - never again
    /// and again while it stays frozen, and never between races.
    /// </summary>
    internal static bool ShouldGoBeRightBack(bool settingOn, bool racing, StreamChain.Picture picture, bool alreadyDidForThisOne) =>
        settingOn && racing && !alreadyDidForThisOne && picture is StreamChain.Picture.Frozen or StreamChain.Picture.Black;

    /// <summary>What to do about OBS's recording as the stream starts and stops (S11.2).</summary>
    internal enum RecordStep { Nothing, Start, Stop }

    /// <summary>
    /// Start recording when the stream starts (setting on, OBS not already
    /// recording); stop it when the stream stops - only a recording
    /// HeatCaller started, never the club's own.
    /// </summary>
    internal static RecordStep RecordStepFor(bool settingOn, bool wasStreaming, bool streamingNow, bool obsRecording, bool weStartedIt)
    {
        if (!wasStreaming && streamingNow && settingOn && !obsRecording)
        {
            return RecordStep.Start;
        }

        if (wasStreaming && !streamingNow && weStartedIt && obsRecording)
        {
            return RecordStep.Stop;
        }

        return RecordStep.Nothing;
    }

    // ---- S10.3: This event is streamed ----

    /// <summary>
    /// The name the notice is filled in with: the YouTube channel that streams
    /// it when signed in, else the club's mail name, else the club's name from
    /// its relay id (28 Nov 2026, Asher: it "should say heatcaller", the channel).
    /// </summary>
    internal static string NoticeName(string? channelTitle, string? mailFromName, string? clubFromRelay)
    {
        foreach (var name in new[] { channelTitle, mailFromName, clubFromRelay })
        {
            if (!string.IsNullOrWhiteSpace(name))
            {
                return name.Trim();
            }
        }

        return string.Empty;
    }

    /// <summary>The door notice, as a one-page web page to print.</summary>
    internal static string StreamedNoticeHtml(string? clubName)
    {
        var club = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(clubName) ? "This club" : clubName.Trim());
        var text = new StringBuilder();
        text.Append("<!doctype html><html><head><meta charset=\"utf-8\"><title>This event is streamed</title>");
        text.Append("<style>body{font-family:Segoe UI,Arial,sans-serif;margin:12mm;text-align:center}h1{font-size:54pt;margin:30mm 0 10mm}");
        text.Append("p{font-size:20pt;line-height:1.4;margin:6mm auto;max-width:170mm}@page{size:A4 portrait;margin:10mm}</style></head><body>");
        text.Append("<h1>This event is streamed</h1>");
        text.Append("<p>").Append(club).Append(" streams tonight's racing live on YouTube, and each race's video goes on the drivers' pages.</p>");
        text.Append("<p>The camera looks at the track, not the pits. If you or your child would rather not be on the stream, tell the race director.</p>");
        text.Append("<script>window.onload=function(){window.print();};</script></body></html>");
        return text.ToString();
    }

    // ---- S5: the settings both cards keep in step ----

    /// <summary>
    /// The YouTube card's latency and the Race video card's Ultra-low tick
    /// are one choice: set both (the tick tells phones how far behind the
    /// video runs).
    /// </summary>
    internal static void SetLatency(AppSettings settings, bool ultraLow)
    {
        settings.YouTubeLatency = ultraLow ? YouTubeLive.LatencyUltraLow : YouTubeLive.LatencyLow;
        settings.VideoUltraLowLatency = ultraLow;
    }

    /// <summary>
    /// After Set up OBS, scene switching names HeatCaller's own scenes
    /// (S3.2), so nothing is typed. A club's own name stays only when OBS's
    /// HeatCaller collection has that scene (<paramref name="scenesInObs"/>,
    /// ObsSetupReport.Scenes).
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 32 C2): only blank names were filled, so
    /// names a club had typed for scenes in its own collection (the way to
    /// switch scenes before Set up OBS existed) were kept after Set up OBS
    /// moved OBS onto the HeatCaller collection, which doesn't have them.
    /// OBS refused every switch, with only a log line to say so: viewers sat
    /// on Starting soon all night, and Back to the race left them on Be right
    /// back. A name OBS has (a scene the club made in the HeatCaller
    /// collection) still stays.
    /// </remarks>
    internal static void FillSceneNames(AppSettings settings, IReadOnlyCollection<string> scenesInObs)
    {
        settings.ObsSwitchScenes = true;
        settings.ObsSceneStaging = SceneToKeep(settings.ObsSceneStaging, ObsSetupPlan.Grid, scenesInObs);
        settings.ObsSceneRacing = SceneToKeep(settings.ObsSceneRacing, ObsSetupPlan.Racing, scenesInObs);
        settings.ObsSceneFinished = SceneToKeep(settings.ObsSceneFinished, ObsSetupPlan.Result, scenesInObs);
        settings.ObsSceneBetween = SceneToKeep(settings.ObsSceneBetween, ObsSetupPlan.BetweenRaces, scenesInObs);
    }

    /// <summary>A club's scene name when OBS has that scene (as ObsScenes.For sends it, trimmed), else HeatCaller's own (bug hunt 32 C2). Pure.</summary>
    internal static string SceneToKeep(string? typed, string heatCallers, IReadOnlyCollection<string> scenesInObs) =>
        typed?.Trim() is { Length: > 0 } name && scenesInObs.Contains(name, StringComparer.Ordinal) ? typed : heatCallers;

    /// <summary>The YouTube card's sign-in line.</summary>
    internal static string SignInWords(YouTubeSignedIn? who, string? cannotSignIn, string thisLaptop)
    {
        if (who is null)
        {
            return cannotSignIn ?? "Not signed in. Sign in with YouTube and HeatCaller makes tonight's broadcast, gives OBS the key and knows when it's live; or paste tonight's link by hand.";
        }

        var title = who.ChannelTitle.Length > 0 ? who.ChannelTitle : "the club's channel";
        var laptop = who.Laptop.Length > 0 ? who.Laptop : thisLaptop;

        // WHY (28 Nov 2026, stream setup plan S5.13, look-back): the sentence
        // existed but the card never said it, so a sign-in carried over from
        // another laptop (a copied data folder, a restored backup) looked
        // just like this laptop's own - and signing in again here could
        // quietly sign that laptop out (N9).
        return who.FromOtherLaptop(thisLaptop)
            ? $"Signed in as {title} on {laptop}. {YouTubeWords.OtherLaptopMaySignOut}"
            : $"Signed in as {title} on {laptop}.";
    }

    /// <summary>
    /// What Sign in with YouTube says before the browser opens (S5.13,
    /// S10.4): the club's channel on a first sign-in, and that it may sign
    /// the other laptop out when it would replace a sign-in made there.
    /// Empty, or ending in a space.
    /// </summary>
    internal static string SignInNote(YouTubeSignedIn? who, string thisLaptop)
    {
        var note = who is null ? YouTubeWords.UseClubChannel + " " : string.Empty;

        if (who?.FromOtherLaptop(thisLaptop) == true)
        {
            note += YouTubeWords.OtherLaptopMaySignOut + " ";
        }

        return note;
    }

    // ---- S11.4: what viewers see ----

    /// <summary>The laptop's page that holds the small player (WebServerService answers it).</summary>
    internal const string ViewersPath = "/stream/viewers";

    /// <summary>
    /// What the viewers page may load: its own inline style, and YouTube's
    /// privacy-enhanced player in a frame - nothing else.
    /// </summary>
    internal const string ViewersPagePolicy =
        "default-src 'none'; style-src 'unsafe-inline'; frame-src https://www.youtube-nocookie.com; frame-ancestors 'none'";

    /// <summary>
    /// The video to show: the open stream piece's, else the one YouTube went
    /// live with tonight, else the latest piece that has one. Null: nothing
    /// to show yet.
    /// </summary>
    internal static string? TonightsVideoId(IReadOnlyList<StreamTonight.Piece>? pieces, string? youTubeNightVideo)
    {
        var list = pieces ?? Array.Empty<StreamTonight.Piece>();

        if (list.Count > 0 && list[^1].EndedUtc is null && StreamTonight.VideoIdFrom(list[^1].VideoId) is { } open)
        {
            return open;
        }

        return StreamTonight.VideoIdFrom(youTubeNightVideo)
            ?? list.Reverse().Select(p => StreamTonight.VideoIdFrom(p.VideoId)).FirstOrDefault(id => id is not null);
    }

    /// <summary>YouTube's privacy-enhanced player for the video, muted, playing at once. Null for anything that isn't a video id.</summary>
    internal static string? ViewersEmbedUrl(string? videoId) =>
        StreamTonight.VideoIdFrom(videoId) is { } id && id == videoId?.Trim()
            ? $"https://www.youtube-nocookie.com/embed/{id}?autoplay=1&mute=1&playsinline=1"
            : null;

    /// <summary>The video on YouTube itself, for the browser when there's no player in the window.</summary>
    internal static string WatchUrl(string videoId) => "https://www.youtube.com/watch?v=" + Uri.EscapeDataString(videoId.Trim());

    /// <summary>The viewers page on the laptop's own server, or null with the server off or no video.</summary>
    internal static string? ViewersPageAddress(string? laptopBaseUrl, string? videoId) =>
        string.IsNullOrWhiteSpace(laptopBaseUrl) || ViewersEmbedUrl(videoId) is null
            ? null
            : laptopBaseUrl.Trim().TrimEnd('/') + ViewersPath + "?v=" + Uri.EscapeDataString(videoId!.Trim());

    /// <summary>
    /// The page the small player opens: YouTube's player filling it, on
    /// black. Null for anything that isn't a video id, so nothing else can
    /// be put in the frame.
    /// WHY (28 Nov 2026, stream setup plan S11.4): YouTube's player refuses
    /// to play without a page address to say where it is shown, so it is
    /// held by a page on the laptop's own server rather than written
    /// straight into the window.
    /// </summary>
    internal static string? ViewersPageHtml(string? videoId)
    {
        if (ViewersEmbedUrl(videoId) is not { } embed)
        {
            return null;
        }

        return "<!doctype html><html><head><meta charset=\"utf-8\"><meta name=\"referrer\" content=\"strict-origin-when-cross-origin\">"
            + "<title>What viewers see</title>"
            + "<style>html,body{margin:0;height:100%;background:#000;overflow:hidden}iframe{border:0;width:100%;height:100%;display:block}</style>"
            + "</head><body>"
            + $"<iframe src=\"{WebUtility.HtmlEncode(embed)}\" title=\"What viewers see\" allow=\"autoplay; encrypted-media; picture-in-picture\" "
            + "referrerpolicy=\"strict-origin-when-cross-origin\" allowfullscreen></iframe>"
            + "</body></html>";
    }

    // ---- S5.17: tonight's peak viewers ----

    /// <summary>
    /// The peak kept for the race night: the most watching at once, across
    /// every broadcast object made tonight. A new race night starts again.
    /// WHY (28 Nov 2026, stream setup plan S5.17, look-back): YouTubeNight
    /// kept the peak, but a new sign-in or a changed setting makes a new
    /// one (ForgetNight), which lost it, and nothing read it anyway.
    /// </summary>
    internal static (string NightId, int Peak) KeepPeak((string NightId, int Peak) kept, string nightId, int seen)
    {
        var start = string.Equals(kept.NightId, nightId, StringComparison.Ordinal) ? kept.Peak : 0;
        return (nightId, Math.Max(start, Math.Max(0, seen)));
    }

    /// <summary>
    /// Whether a Stop that goes ahead waits to write the Stream ended line
    /// (StreamPageLayout.StopNotesTheEnd), never for a Stop that only ends
    /// Test the stream (bug hunt 32 N5). Pure.
    /// </summary>
    internal static bool StopNotesTonightsEnd(bool pieceOpen, bool obsSending, bool stopEndsOnlyTheTest) =>
        !stopEndsOnlyTheTest && StreamPageLayout.StopNotesTheEnd(pieceOpen, obsSending);

    /// <summary>
    /// The peak to put in the sponsor report and the closing checklist, or
    /// null: only signed in (the number is YouTube's), only for tonight, and
    /// only once someone watched. A zero isn't something to tell a sponsor.
    /// </summary>
    internal static int? PeakToSay(bool signedIn, (string NightId, int Peak) kept, string tonightId) =>
        signedIn && kept.Peak > 0 && string.Equals(kept.NightId, tonightId, StringComparison.Ordinal) ? kept.Peak : null;
}

/// <summary>
/// TONIGHT'S MOST WATCHING (1 Dec 2026, bug hunt 32 N7): the race night and
/// its peak viewers, kept in youtube-peak.txt as "yyyy-MM-dd peak", so a
/// HeatCaller restart mid-stream, or after Stop, still has the night's
/// figure for the sponsor report and the closing checklist. Not in
/// youtube-tonight.json: that is let go at Stop. Never throws: a note that
/// can't be read or written is the same as none, as it was before it was
/// kept on disk.
/// </summary>
internal static class ViewersPeakNote
{
    public static string DefaultPath => Path.Combine(AppPaths.Root, "youtube-peak.txt");

    /// <summary>The note's night and peak, or (empty, 0) for no note (or one that can't be read).</summary>
    public static (string NightId, int Peak) Read(string path)
    {
        try
        {
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : (string.Empty, 0);
        }
        catch (Exception)
        {
            return (string.Empty, 0);
        }
    }

    /// <summary>The note's text read back, or (empty, 0) when it isn't one. Pure.</summary>
    internal static (string NightId, int Peak) Parse(string? text)
    {
        var parts = (text ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2 && parts[0].Length > 0 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var peak)
            ? (parts[0], peak)
            : (string.Empty, 0);
    }

    /// <summary>The note's text for a night and its peak. Pure.</summary>
    internal static string Text((string NightId, int Peak) kept) =>
        kept.NightId + " " + Math.Max(0, kept.Peak).ToString(CultureInfo.InvariantCulture);

    public static void Write(string path, (string NightId, int Peak) kept)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, Text(kept));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception)
        {
            // Kept in memory for this run all the same.
        }
    }
}

/// <summary>
/// THE NOTE THAT HEATCALLER STARTED OBS'S RECORDING (1 Dec 2026, bug hunt
/// 29 #C2): when it was started, kept in obs-recording.txt so a HeatCaller
/// restart mid-stream still knows the recording is its own to stop. No file
/// means no recording of HeatCaller's. Whether a note read back still counts
/// is StreamWiring.RecordingNoteHolds; when it is let go is
/// StreamWiring.RecordingOursAfter. Never throws: a note that can't be read
/// or written is the same as none, as it was before it was kept on disk.
/// </summary>
internal static class ObsRecordingNote
{
    public static string DefaultPath => Path.Combine(AppPaths.Root, "obs-recording.txt");

    /// <summary>When HeatCaller started the recording, or null for no note (or one that can't be read).</summary>
    public static DateTime? Read(string path)
    {
        try
        {
            return File.Exists(path)
                && DateTime.TryParse(File.ReadAllText(path).Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
                ? at.ToUniversalTime()
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Writes the note (a start time), or removes it (null).</summary>
    public static void Write(string path, DateTime? startedUtc)
    {
        try
        {
            if (startedUtc is not { } at)
            {
                File.Delete(path);
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, at.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception)
        {
            // Kept in memory for this run all the same.
        }
    }
}
