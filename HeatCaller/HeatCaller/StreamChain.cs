namespace HeatCaller;

/// <summary>
/// THE STREAM CHAIN (28 Nov 2026, stream setup plan S1.2, asked for by
/// Asher: "everything needed should be in one place"). Getting a race night
/// to drivers' phones goes through six links - the camera and OBS, the
/// sound, OBS sending to YouTube, YouTube itself, HeatCaller's stream
/// pieces, and the relay's pages - and on 16 and 28 Nov 2026 each failed
/// somewhere different with nothing saying where: OBS refusing a password
/// every ten seconds, YouTube Studio showing "No data", a link never pasted,
/// a video YouTube wouldn't embed. This works out, from what each part says,
/// one light and one plain sentence a link, the worst first being what the
/// director fixes. The Stream page, Race Control's stream light, Ready to
/// race, the run sheet and the closing checklist all read it, so every place
/// says the same thing.
///
/// Pure: everything comes in through <see cref="Input"/>, nothing is read
/// here, so each state is tested without a form or a network.
/// </summary>
public static class StreamChain
{
    /// <summary>How a link is doing. Off is "not in use", never a problem.</summary>
    public enum Light { Off, Green, Amber, Red }

    /// <summary>The six links, top to bottom as the Stream page shows them.</summary>
    public enum LinkId { CameraAndObs, Sound, ObsToYouTube, YouTube, HeatCaller, Phones }

    /// <summary>What a fix button next to a red or amber light does; None when there's nothing to press.</summary>
    public enum Fix
    {
        None,
        OpenObsHelp,
        CopyObsPasswordAgain,
        TryPort4455,
        SetUpObs,
        StartWebServer,
        RestartCamera,
        UseClubStreamKey,
        PasteLink,
        CheckLinkAgain,
        SignInToYouTube,
        TurnOnPublishing,
        LowerQuality,
        StartObs,
        GetObs,
        FindCameras,
        GoLiveAgain,

        /// <summary>Ticks Stream sound on the Sound row (bug hunt 26 #3): the Sound light's fix while HeatCaller isn't making the stream's sound.</summary>
        TurnOnStreamSound,

        /// <summary>Makes what Windows is missing for the OBS PC to reach this laptop, in one administrator prompt (1 Dec 2026, NetworkReach).</summary>
        LetObsPcIn,

        /// <summary>Opens Windows' settings for the network facing the OBS PC, to set it to Private (1 Dec 2026, NetworkReach).</summary>
        OpenNetworkSettings,

        /// <summary>Copies the command that lets HeatCaller through the OBS PC's own firewall, to run there (1 Dec 2026): HeatCaller can't change another PC.</summary>
        CopyObsPcFirewallCommand,
    }

    /// <summary>One link's light, what it says, and the button beside it.</summary>
    public sealed record Status(LinkId Link, string Name, Light Light, string Words, Fix Fix = Fix.None);

    /// <summary>What the OBS link says, in kinds rather than words (ObsLink's problem kinds).</summary>
    public enum ObsState { Off, Connecting, Connected, Streaming, PasswordRefused, NotAnswering, Refused, NoRoute, TooOld }

    /// <summary>What a check of the camera picture found (ObsFrameCheck).</summary>
    public enum Picture { Unknown, Moving, Frozen, Black }

    /// <summary>
    /// Pure (bug hunt 32 P1): the camera's picture while OBS isn't showing it
    /// (Be right back, That's it for tonight), from the last picture known
    /// and what the shots taken off air found (StreamWiring.NotShownPicture).
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 32 P1): off air the shots can only ever say
    /// the picture moves or that nothing is known, so a frozen or black
    /// camera turned "not known" within five seconds of Be right back going
    /// on. Not known is green, so the Camera and OBS light went green, the
    /// fix guide said "Fixed: everything's working again. Racing is on air
    /// again." and a director who believed it and pressed Back to the race
    /// put the broken picture back on air. The last bad picture is kept
    /// until a shot shows it moving again.
    /// </remarks>
    public static Picture PictureWhileNotShown(Picture before, Picture offAir) =>
        offAir == Picture.Moving ? Picture.Moving
        : before is Picture.Frozen or Picture.Black ? before
        : Picture.Unknown;

    /// <summary>What YouTube said about the piece's video when asked (oEmbed, or the API in Tier 2).</summary>
    public enum VideoCheck { NotAsked, Playable, Refused, CouldNotAsk }

    /// <summary>Everything the chain is worked out from. Defaults are "nothing known".</summary>
    public sealed record Input
    {
        public DateTime NowUtc { get; init; }
        public bool VideoOn { get; init; }

        // --- Camera and OBS ---
        public ObsState Obs { get; init; }
        public string ObsHost { get; init; } = string.Empty;
        public int ObsPort { get; init; } = 4455;
        public bool ObsOnThisPc { get; init; }
        public string ObsVersion { get; init; } = string.Empty;
        public bool ObsSetUp { get; init; }
        /// <summary>
        /// The plain words for what HeatCaller's collection is missing when
        /// it is the one in use but a part Set up OBS makes isn't there
        /// ("HeatCaller's sound", "the overlay in Grid"); empty when it is
        /// whole, not known, or not the collection in use (bug hunt 26 #2
        /// and #3, lookback). Only read while <see cref="ObsSetUp"/> is false.
        /// </summary>
        public string ObsMissing { get; init; } = string.Empty;
        public string CameraName { get; init; } = string.Empty;
        public Picture Picture { get; init; }
        public bool WebServerRunning { get; init; }

        /// <summary>The phone pages server's port, for the words.</summary>
        public int WebPort { get; init; } = 8080;

        /// <summary>
        /// With OBS on another PC: what keeps it from reaching this laptop's
        /// graphics and sound (NetworkReach.For). Fine or NotKnown say
        /// nothing. WHY (1 Dec 2026, Asher): the OBS link is the laptop
        /// calling OBS, so it connected and this light stayed green while the
        /// firewall kept OBS from the graphics.
        /// </summary>
        public NetworkReach.Verdict Reach { get; init; }

        /// <summary>Reach's network is the one the OBS link uses (false: a guess, said as "may").</summary>
        public bool ReachSure { get; init; } = true;

        public bool? NetworkIsPublic { get; init; }
        /// <summary>With OBS meant to be on this laptop: whether OBS is open here (null when OBS is on another PC, or not known).</summary>
        public bool? ObsRunningHere { get; init; }
        /// <summary>Whether OBS is installed on this laptop (Start OBS can find it).</summary>
        public bool ObsInstalledHere { get; init; }
        /// <summary>HeatCaller's camera source has no camera in it (one-click plan C5).</summary>
        public bool CameraMissing { get; init; }
        /// <summary>The camera HeatCaller's camera source uses isn't in OBS's list of cameras: unplugged, or Windows lost it (30 Nov 2026).</summary>
        public bool CameraUnplugged { get; init; }
        /// <summary>
        /// Only read while <see cref="CameraUnplugged"/> is true: what Find
        /// cameras could put on the stream in the camera's place, from the
        /// same list of OBS's the camera watch has just read
        /// (StreamNightRules.CameraToFind). Null: OBS lists no other camera,
        /// so no button helps. A name: the camera Find cameras would put in
        /// by itself. Empty: OBS lists others and a person has to pick.
        /// </summary>
        public string? OtherCamera { get; init; }
        /// <summary>OBS has failed to give a picture of the camera several times running (30 Nov 2026).</summary>
        public bool CameraShotsFailing { get; init; }
        /// <summary>An app open on this laptop that may be holding the camera (StreamWiring.CameraAppOpen), or empty (30 Nov 2026).</summary>
        public string CameraHeldBy { get; init; } = string.Empty;
        /// <summary>When OBS lost YouTube, tried again, gave up and stopped the stream, or null (30 Nov 2026).</summary>
        public DateTime? ObsGaveUpUtc { get; init; }
        /// <summary>Share of frames OBS skipped while rendering or encoding over the last minute, 0-100.</summary>
        public double SkippedFramesPercent { get; init; }

        // --- Sound ---
        public bool StreamMixOn { get; init; }
        /// <summary>
        /// The Stream sound setting itself is ticked (AppSettings.StreamMixEnabled),
        /// whether or not the mix has started running yet (bug hunt 26 #3,
        /// lookback). <see cref="StreamMixOn"/> true says it is ticked too.
        /// </summary>
        public bool StreamSoundTicked { get; init; }
        public bool ObsTakesDesktopAudio { get; init; }
        public int UnsafeSongs { get; init; }
        public double SilentSeconds { get; init; }
        /// <summary>
        /// How many are taking HeatCaller's stream sound from the laptop (OBS's
        /// HeatCaller sound source is one); null when not known, or the stream
        /// sound is off. 0 only once nobody has for a little while
        /// (<see cref="SoundListenersToSay"/>).
        /// </summary>
        public int? SoundListeners { get; init; }
        /// <summary>
        /// OBS is using HeatCaller's scenes with its own sound (Desktop Audio,
        /// the mic) muted, and Stream sound is unticked - so neither OBS's
        /// sound nor HeatCaller's goes out (bug hunt 26 #3). From the
        /// once-a-minute look; false when not known. It can't see sound a
        /// camera or another source carries by itself, so the light says the
        /// stream MAY have no sound.
        /// </summary>
        public bool NoSoundOnStream { get; init; }

        // --- OBS to YouTube ---
        public bool ObsReconnecting { get; init; }
        public double Congestion { get; init; }
        public int BitrateKbps { get; init; }
        public bool ObsOnOwnYouTubeAccount { get; init; }

        // --- YouTube ---
        public bool SignedInToYouTube { get; init; }
        /// <summary>Tier 2's broadcast state ("created", "ready", "testing", "live", "complete"), empty in Tier 1.</summary>
        public string BroadcastState { get; init; } = string.Empty;
        /// <summary>Tier 2's stream health ("good", "ok", "bad", "noData"), empty when not known.</summary>
        public string StreamHealth { get; init; } = string.Empty;
        public bool QuotaGone { get; init; }

        /// <summary>When YouTube ended tonight's broadcast while OBS kept sending, or null (29 Nov 2026).</summary>
        public DateTime? YouTubeEndedUtc { get; init; }
        public VideoCheck LinkCheck { get; init; }
        /// <summary>Signed in, YouTube says the open piece's video plays on YouTube's own site but not on others (S4.3).</summary>
        public bool OpenPieceWatchOnYouTube { get; init; }

        // --- HeatCaller ---
        public DateTime? OpenPieceSinceUtc { get; init; }
        public string OpenPieceVideoId { get; init; } = string.Empty;
        /// <summary>The open piece is ticked Hide on the Drivers' phones row, so the relay leaves it out of live (bug hunt 26 #31).</summary>
        public bool OpenPieceHidden { get; init; }
        public int PiecesWithoutLink { get; init; }
        /// <summary>Tonight's pieces that have ended, the director's test left out (bug hunt 29 lookback: the YouTube light with the allowance gone).</summary>
        public int PiecesEnded { get; init; }
        public bool Racing { get; init; }
        /// <summary>How long the laptop's last post to the relay took; null when not known.</summary>
        public double? RelayPostSeconds { get; init; }

        // --- Phones ---
        public bool PublishingOn { get; init; }
        /// <summary>The video the relay's video/live answered with, empty for none; null when not asked yet.</summary>
        public string? RelayLiveVideo { get; init; }
        public DateTime? RelayAskedUtc { get; init; }
        /// <summary>The relay said its live video is open-only: phones show Open in YouTube, not Watch live (S4.3).</summary>
        public bool RelayLiveOpenOnly { get; init; }

        /// <summary>People watching live (Tier 2, YouTube's concurrentViewers), null when not known.</summary>
        public int? Viewers { get; init; }

        /// <summary>Tier 2's own word on tonight's broadcast (YouTubeNight.Light and .Words) - said on the YouTube link when it is amber or red.</summary>
        public Light TierTwoLight { get; init; }
        public string TierTwoWords { get; init; } = string.Empty;

        /// <summary>
        /// Google dropped this laptop's YouTube sign-in and nobody has signed
        /// in again since (bug hunt 27 M6): the YouTube row says so, with
        /// Sign in with YouTube.
        /// </summary>
        public bool YouTubeSignInLost { get; init; }

        /// <summary>
        /// Tonight's YouTube night holds a broadcast HeatCaller made, on its
        /// way, live or failed, and it is the open piece's video (bug hunt 28
        /// lookback): a sign-in again goes back onto it. False for a stream
        /// gone out through a pasted link.
        /// </summary>
        public bool YouTubeNightOn { get; init; }

        /// <summary>
        /// Signed in, and YouTube is still live with a broadcast left on
        /// since yesterday that Go live would not take as tonight's
        /// (StreamNightFlow.YesterdaysStillLive). The YouTube light then
        /// says "Press Stop to end it", so the Stream page shows Stop while
        /// this is true, live or not (bug hunt 26 #12, lookback).
        /// </summary>
        public bool YesterdaysStillLive { get; init; }
    }

    /// <summary>The four tiles across the top of the Stream page (S1, the $10k pass): value and caption each.</summary>
    public static IReadOnlyList<(string Value, string Caption)> Tiles(Input i)
    {
        var live = i.VideoOn && (i.OpenPieceSinceUtc is not null || i.Obs == ObsState.Streaming);
        var onAir = !i.VideoOn ? "Off" : live ? (i.ObsReconnecting ? "Reconnecting" : "LIVE") : i.BroadcastState is "testing" or "testStarting" ? "Testing" : "Not live";
        var liveFor = live && i.OpenPieceSinceUtc is { } since ? Duration(i.NowUtc - since) : "-";
        var upload = live && i.BitrateKbps > 0 ? $"{i.BitrateKbps:#,0} kbps" : "-";
        var watching = i.Viewers is { } v ? v.ToString("#,0") : live && i.RelayLiveVideo is { Length: > 0 } ? "On phones" : "-";
        return [(onAir, "On air"), (liveFor, "Live for"), (upload, "Upload"), (watching, i.Viewers is null ? "Drivers" : "Watching")];
    }

    /// <summary>"1:02:07" or "4:09" - an hour or more shows its hours.</summary>
    internal static string Duration(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    /// <summary>Six statuses, in page order.</summary>
    public static IReadOnlyList<Status> For(Input i) =>
    [
        CameraAndObs(i),
        Sound(i),
        ObsToYouTube(i),
        YouTube(i),
        HeatCallerLink(i),
        Phones(i),
    ];

    /// <summary>The worst light of the six (Off counts as nothing), for Race Control's stream light.</summary>
    public static Status Worst(IReadOnlyList<Status> chain) =>
        chain.Where(s => s.Light != Light.Off).OrderByDescending(s => s.Light).ThenBy(s => s.Link).FirstOrDefault()
        ?? chain[0];

    /// <summary>The Camera and OBS light when OBS on another PC doesn't answer at all.</summary>
    internal static string ObsPcNotAnsweringWords(string host, int port) =>
        $"Nothing is answering at {host}:{port}. On the OBS PC, check OBS is open with Tools > WebSocket Server Settings > Enable WebSocket server ticked. "
        + "If it is, that PC's firewall is keeping HeatCaller out: when Windows there asks about OBS, allow it, or press Copy the command for the OBS PC "
        + "and run it there in a Command Prompt opened as administrator.";

    /// <summary>OBS is on another PC and something keeps it from this laptop's graphics and sound (NetworkReach).</summary>
    internal static bool ReachProblem(Input i) =>
        i.VideoOn && !i.ObsOnThisPc && i.Reach is not (NetworkReach.Verdict.Fine or NetworkReach.Verdict.NotKnown);

    /// <summary>The Sound light while the OBS PC can't reach this laptop.</summary>
    internal const string ObsPcKeptOutSoundWords =
        "The OBS PC can't reach this laptop, so it can't take HeatCaller's sound. Camera and OBS says why.";

    /// <summary>
    /// The light Race Control's STREAM block and Ready to race's stream line
    /// read: the worst light, or YouTube's normal wait when nothing is worse.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 30 lookback PL1): P2 made YouTube's normal
    /// wait an Off light so it stayed out of the night's problems and the
    /// fix guide, and Worst skips Off lights. That also took the wait off
    /// Race Control: for up to a minute after every Go live the STREAM block
    /// read green "All good" (Drivers' phones can already be green) while
    /// viewers could see nothing, so a director could start the heat thinking
    /// it was on YouTube. Race Control is told again, amber, as it was before
    /// P2; the Stream page, its alert strip and the night's list still treat
    /// the wait as no problem.
    /// </remarks>
    public static Status WorstForRaceControl(IReadOnlyList<Status> chain)
    {
        var worst = Worst(chain);
        if (worst.Light is Light.Red or Light.Amber)
        {
            return worst;
        }

        var starting = chain.FirstOrDefault(s => s.Link == LinkId.YouTube && s.Light == Light.Off && s.Words == WaitingForYouTubeWords);
        return starting is null ? worst : starting with { Light = Light.Amber };
    }

    /// <summary>Whether a piece is open, i.e. HeatCaller thinks the stream is on.</summary>
    private static bool Live(Input i) => i.OpenPieceSinceUtc is not null || i.Obs == ObsState.Streaming;

    /// <summary>
    /// Whether viewers may be watching the camera now: live, a piece open,
    /// or a race running. The Camera and OBS light's red test, and (bug hunt
    /// 27 M2, 30 Nov 2026) when the club's camera is not swapped back in.
    /// </summary>
    internal static bool CameraOnAir(Input i) => Live(i) || i.Racing;

    internal static Status CameraAndObs(Input i)
    {
        const string name = "Camera and OBS";
        var where = i.ObsOnThisPc ? "this laptop" : $"{i.ObsHost}:{i.ObsPort}";

        if (!i.VideoOn)
        {
            return new(LinkId.CameraAndObs, name, Light.Off, "Race video is off.");
        }

        // WHY (29 Nov 2026, Asher, Start OBS): with OBS closed on this laptop
        // the light said "Nothing is answering ... Is OBS open?" and its button
        // opened the guide. HeatCaller can see OBS isn't open, so it says so,
        // and the button starts it (or, when it isn't installed, gets it).
        if (i.ObsOnThisPc && i.ObsRunningHere == false
            && i.Obs is ObsState.NotAnswering or ObsState.Refused or ObsState.Connecting)
        {
            return i.ObsInstalledHere
                ? new(LinkId.CameraAndObs, name, Light.Red,
                    "OBS isn't open on this laptop. Press Start OBS: HeatCaller connects as soon as it opens.", Fix.StartObs)
                : new(LinkId.CameraAndObs, name, Light.Red,
                    "OBS isn't installed on this laptop. It's free from obsproject.com; HeatCaller finds it once it's installed.", Fix.GetObs);
        }

        switch (i.Obs)
        {
            case ObsState.Off:
                // WHY (1 Dec 2026, bug hunt 31 C1): with race video on, the
                // link is only off for a moment now (a blank "OBS on:" is this
                // laptop), and the old words sent the director to Advanced,
                // which starts closed for OBS on this laptop and needs nothing typed.
                return new(LinkId.CameraAndObs, name, Light.Amber, $"Getting ready to look for OBS on {where}...");
            case ObsState.Connecting:
                return new(LinkId.CameraAndObs, name, Light.Amber, $"Connecting to OBS on {where}...");
            case ObsState.PasswordRefused:
                return new(LinkId.CameraAndObs, name, Light.Red,
                    "OBS refused the password. In OBS, open Tools > WebSocket Server Settings > Show Connect Info and copy it again.",
                    Fix.CopyObsPasswordAgain);
            // WHY (1 Dec 2026, Asher: "does the firewall rule have to be setup
            // on the streaming PC? how do we account for that?"): HeatCaller
            // calls OBS on the OBS PC's port, so that PC's own firewall must
            // let it in - and a Windows firewall drops a call without a word,
            // which is exactly "nothing is answering". HeatCaller can't change
            // another PC, so the light says so and hands over the one command
            // to run there.
            case ObsState.NotAnswering when !i.ObsOnThisPc && i.ObsPort == 4455:
                return new(LinkId.CameraAndObs, name, Light.Red,
                    ObsPcNotAnsweringWords(i.ObsHost, i.ObsPort)
                    + (i.NetworkIsPublic == true ? " Windows treats this Wi-Fi as Public, which blocks the other PC: change it to Private in Settings > Network, on both PCs." : string.Empty),
                    Fix.CopyObsPcFirewallCommand);
            case ObsState.NotAnswering:
                return new(LinkId.CameraAndObs, name, Light.Red,
                    i.ObsPort != 4455
                        ? $"Nothing is answering at {i.ObsHost}:{i.ObsPort}. OBS normally uses 4455."
                        : $"Nothing is answering at {i.ObsHost}:{i.ObsPort}. Is OBS open, with Tools > WebSocket Server Settings > Enable WebSocket server ticked?"
                          + (i.NetworkIsPublic == true && !i.ObsOnThisPc ? " Windows treats this Wi-Fi as Public, which blocks the other PC: change it to Private in Settings > Network." : string.Empty),
                    i.ObsPort != 4455 ? Fix.TryPort4455 : Fix.OpenObsHelp);
            case ObsState.Refused:
                return new(LinkId.CameraAndObs, name, Light.Red,
                    $"The PC at {i.ObsHost} is there, but OBS's WebSocket server is off. In OBS: Tools > WebSocket Server Settings > tick Enable WebSocket server.",
                    Fix.OpenObsHelp);
            case ObsState.NoRoute:
                return new(LinkId.CameraAndObs, name, Light.Red,
                    $"HeatCaller can't reach {i.ObsHost} at all. Check the address, and that both PCs are on the same network. Guest Wi-Fi often keeps devices apart: a cable or a small travel router fixes that.",
                    Fix.OpenObsHelp);
            case ObsState.TooOld:
                return new(LinkId.CameraAndObs, name, Light.Red,
                    $"This OBS ({(i.ObsVersion.Length > 0 ? i.ObsVersion : "an old version")}) is too old. HeatCaller needs OBS 28 or later.");
        }

        if (!i.WebServerRunning)
        {
            return new(LinkId.CameraAndObs, name, Light.Red,
                "The phone pages server is off, so OBS shows the camera with no graphics. Start it.", Fix.StartWebServer);
        }

        if (ReachProblem(i))
        {
            return new(LinkId.CameraAndObs, name, CameraOnAir(i) ? Light.Red : Light.Amber,
                NetworkReach.Words(i.Reach, i.WebPort, i.ReachSure), NetworkReach.FixFor(i.Reach));
        }

        // WHY (30 Nov 2026, Asher: "i yanked out the camera cord and the app
        // didn't say anything. it needs to be trustworthy"): a frozen or black
        // picture was only a problem while a race was running, so on Starting
        // soon or between races, live on YouTube, the light stayed green - and
        // nothing looked at whether the camera was there at all. Now red
        // whenever the stream is on (or racing), amber before going live.
        var onAir = CameraOnAir(i);
        var bad = onAir ? Light.Red : Light.Amber;

        // WHY (30 Nov 2026, asked by Asher after bug hunt 26): an unplugged
        // camera always had Restart camera beside it, and before going live
        // Restart camera became the page's main button - which cannot help a
        // camera that isn't plugged in - while the Camera and OBS row's own
        // line said to plug it in and press Find cameras. One set of words
        // now (CameraUnpluggedWords), by what OBS can see: no other camera,
        // "plug it back in" and no button; another camera listed, Find
        // cameras, which puts that one on the stream and keeps the club's
        // camera saved (bug hunt 26 #4). Restart camera stays for a camera
        // that is plugged in with no picture, below.
        if (i.CameraUnplugged)
        {
            return new(LinkId.CameraAndObs, name, bad, CameraUnpluggedWords(i.CameraName, i.OtherCamera),
                i.OtherCamera is null ? Fix.None : Fix.FindCameras);
        }

        if (i.Picture == Picture.Frozen)
        {
            return new(LinkId.CameraAndObs, name, bad,
                "The camera picture has frozen. Unplug and plug the camera in again, or press Restart camera.", Fix.RestartCamera);
        }

        // WHY (30 Nov 2026, Asher: closing Elgato Studio brought the picture
        // back): with another app holding the camera, the words said to
        // check the cable or press Restart camera, and neither helps. The app
        // is named first (only for OBS on this laptop, where it can be the
        // one holding it).
        // WHY (30 Nov 2026, bug hunt 27 M7): the app named is now one
        // Windows says is using the camera at this moment, not one that is
        // merely open, so the words say so plainly.
        // WHY (30 Nov 2026, bug hunt 28 lookback): every app was told to be
        // closed before pressing Restart camera, while HeatCaller restarted
        // the camera itself for all but the camera makers' apps; the words
        // follow the restart's own rule now (StreamWiring.CameraHeldByWords).
        var heldBy = StreamWiring.CameraHeldByWords(i.ObsOnThisPc, i.CameraHeldBy);

        if (i.Picture == Picture.Black)
        {
            return new(LinkId.CameraAndObs, name, bad,
                heldBy is null ? "The camera picture is black. Check the camera is plugged in and its cover is off." : "The camera picture is black. " + heldBy,
                Fix.RestartCamera);
        }

        if (i.CameraShotsFailing)
        {
            return new(LinkId.CameraAndObs, name, bad,
                heldBy is null
                    ? "OBS isn't giving HeatCaller a picture from the camera. Check the camera is plugged in, or press Restart camera."
                    : "OBS isn't giving HeatCaller a picture from the camera. " + heldBy,
                Fix.RestartCamera);
        }

        if (i.ObsOnThisPc && i.SkippedFramesPercent >= 2)
        {
            return new(LinkId.CameraAndObs, name, Light.Amber,
                $"This laptop is struggling to stream and time at once: OBS skipped {i.SkippedFramesPercent:0.#}% of frames. Lower the quality, or stream from a second PC.",
                Fix.LowerQuality);
        }

        var obs = i.ObsVersion.Length > 0 ? "OBS " + i.ObsVersion : "OBS";

        // WHY (30 Nov 2026, bug hunt 26 #2 and #3, lookback): "set up" now
        // means whole, so the two "not set up" lights below also showed when
        // HeatCaller's scenes were all there and one part was missing -
        // ticking Stream sound while live, as the Sound light itself says to,
        // leaves HeatCaller's sound owed - and they said OBS "is streaming
        // without HeatCaller's scenes, camera and graphics", which was not
        // true. With the part known, the light says the scenes are there and
        // names what is missing. Still amber; the button only while Set up
        // OBS can run (it is refused while OBS streams, bug hunt 26 #33).
        if (!i.ObsSetUp && i.ObsMissing.Length > 0)
        {
            return i.Obs == ObsState.Streaming
                ? new(LinkId.CameraAndObs, name, Light.Amber, PartMissingWords(obs, where, i.ObsMissing, streaming: true))
                : new(LinkId.CameraAndObs, name, Light.Amber, PartMissingWords(obs, where, i.ObsMissing, streaming: false), Fix.SetUpObs);
        }

        // WHY (30 Nov 2026, bug hunt 26 #33): while OBS streamed, this light
        // still said "Press Set up OBS" with the button beside it, and the fix
        // guide added "HeatCaller can do this itself" - but Set up OBS is
        // always refused while OBS streams, so the press did nothing but get
        // written down as a fix tried. Still amber; the button and the promise
        // wait until the stream has stopped.
        if (!i.ObsSetUp && i.Obs == ObsState.Streaming)
        {
            return new(LinkId.CameraAndObs, name, Light.Amber,
                $"{obs} on {where} is streaming without HeatCaller's scenes, camera and graphics. Once the stream has stopped, Set up OBS adds them.");
        }

        if (!i.ObsSetUp)
        {
            return new(LinkId.CameraAndObs, name, Light.Amber,
                $"{obs} on {where} is connected. Press Set up OBS to add HeatCaller's scenes, camera and graphics.",
                Fix.SetUpObs);
        }

        // WHY (29 Nov 2026, Asher: "I'm not seeing the video feed in obs"):
        // the camera source had no camera, and this light said green.
        if (i.CameraMissing)
        {
            return new(LinkId.CameraAndObs, name, Light.Amber,
                "OBS has no camera picked, so the stream would show no picture. Pick it in Camera: in the Camera and OBS row.", Fix.FindCameras);
        }

        var camera = i.CameraName.Length > 0 ? " · " + i.CameraName : string.Empty;
        var moving = i.Picture == Picture.Moving ? ", picture moving" : string.Empty;
        return new(LinkId.CameraAndObs, name, Light.Green, $"{obs} on {where} · HeatCaller scenes set up{camera}{moving}");
    }

    /// <summary>
    /// What the Camera and OBS light says when HeatCaller's scenes are in use
    /// and a part Set up OBS makes is missing (bug hunt 26 #2, lookback).
    /// <paramref name="obs"/> is "OBS 32.0.2", <paramref name="where"/> "this
    /// laptop" or the address, <paramref name="missing"/> the part in plain
    /// words. While OBS streams it says when, not "Press": Set up OBS is
    /// refused then.
    /// </summary>
    internal static string PartMissingWords(string obs, string where, string missing, bool streaming)
    {
        var part = missing.Trim().TrimEnd('.');
        return streaming
            ? $"{obs} on {where} is streaming with HeatCaller's scenes, but something Set up OBS makes is missing: {part}. Once the stream has stopped, Set up OBS adds it."
            : $"{obs} on {where} has HeatCaller's scenes, but something Set up OBS makes is missing: {part}. Press Set up OBS to add it.";
    }

    /// <summary>What the Sound light says when OBS is streaming and nothing takes HeatCaller's stream sound (bug hunt 25 #19).</summary>
    internal const string NobodyTakingSoundWords =
        "OBS isn't taking HeatCaller's sound, so the stream is going out without it. In OBS, check the HeatCaller sound source; once the stream has stopped, Set up OBS puts it right.";

    /// <summary>How long nothing may take the stream sound before the Sound light says so: longer than OBS takes to ask again after a dropped connection.</summary>
    internal static readonly TimeSpan SoundUntakenGrace = TimeSpan.FromSeconds(20);

    /// <summary>
    /// The listener count the Sound light is told (<see cref="Input.SoundListeners"/>):
    /// the count itself while anything is taking the sound, 0 once nothing
    /// has since <paramref name="noneSinceUtc"/> for SoundUntakenGrace, and
    /// null (not known, the light stays as it was) in between or with the
    /// stream sound not running. So a second's gap while OBS asks again is
    /// never an amber light (bug hunt 25 #19).
    /// </summary>
    internal static int? SoundListenersToSay(bool mixRunning, int listeners, DateTime? noneSinceUtc, DateTime nowUtc) =>
        !mixRunning ? (int?)null
        : listeners > 0 ? listeners
        : noneSinceUtc is { } since && nowUtc - since >= SoundUntakenGrace ? 0
        : (int?)null;

    /// <summary>
    /// What the Sound light says when OBS's own sound is muted and Stream sound is off (bug hunt 26 #3).
    /// WHY (30 Nov 2026, bug hunt 26 #3, lookback): it said "in this row",
    /// and the same words show in Ready to race and Race Control's STREAM
    /// block, where there is no row. The row is named, so it is true anywhere.
    /// </summary>
    internal const string NoSoundOnStreamWords =
        "The stream may have no sound: OBS's own sound is muted and HeatCaller's Stream sound is off. "
        + "Turn on Stream sound in the Stream page's Sound row to send the announcer, the effects and music that's safe to stream. "
        + "Or unmute Desktop Audio or the mic in OBS: that sends everything in the room, music not marked safe to stream included.";

    /// <summary>Stream sound is ticked: the setting itself, or the mix running (which only a ticked box does).</summary>
    private static bool SoundTicked(Input i) => i.StreamSoundTicked || i.StreamMixOn;

    /// <summary>What follows WholeSoundWords while Stream sound is ticked and the stream sound hasn't started yet (bug hunt 26 #3, lookback).</summary>
    internal const string SoundStartingWords =
        "HeatCaller's stream sound is starting. Once it has, Set up OBS takes HeatCaller's sound only.";

    /// <summary>The same while OBS streams, when Set up OBS has to wait for the stream to stop.</summary>
    internal const string SoundStartingWhileStreamingWords =
        "HeatCaller's stream sound is starting. Once the stream has stopped, Set up OBS takes HeatCaller's sound only.";

    /// <summary>What the Sound light says by itself while Stream sound is ticked and the stream sound hasn't started yet.</summary>
    internal const string SoundStartingAloneWords = "HeatCaller's stream sound is starting.";

    /// <summary>What every "OBS takes the laptop's whole sound" line starts with.</summary>
    internal const string WholeSoundWords = "OBS takes this laptop's whole sound, so every Windows ding goes on the stream.";

    /// <summary>
    /// The Sound light while OBS takes the laptop's whole sound: amber in
    /// every case, with a fix that works in the state it shows in.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 26 #3 and #33): this always said "Set up
    /// OBS takes HeatCaller's sound only" with a Set up OBS button. With
    /// Stream sound unticked (the default) Set up OBS adds no HeatCaller
    /// sound and mutes nothing, so every club on defaults had an amber light
    /// its own button could never clear. And while OBS streamed, Set up OBS
    /// is refused, so the button did nothing then either. Now: Stream sound
    /// off, the fix is turning it on (Set up OBS follows, as this light's
    /// next fix); streaming, there is no button, and the words say when.
    /// </remarks>
    private static Status WholeSound(Input i)
    {
        const string name = "Sound";
        var streaming = i.Obs == ObsState.Streaming;

        // WHY (30 Nov 2026, bug hunt 26 #3, lookback): this asked whether
        // the stream sound was RUNNING, not whether Stream sound was ticked.
        // Ticked and not yet running it said "turn on Stream sound"
        // beside a ticked box, with a button that did nothing. The button
        // and those words are now only for an unticked box. "In this row"
        // also became the row's name: these words show in Ready to race and
        // Race Control's STREAM block too, where there is no row.
        if (!SoundTicked(i))
        {
            return streaming
                ? new(LinkId.Sound, name, Light.Amber,
                    WholeSoundWords + " To send HeatCaller's sound only, turn on Stream sound in the Stream page's Sound row, then press Set up OBS once the stream has stopped.")
                : new(LinkId.Sound, name, Light.Amber,
                    WholeSoundWords + " To send HeatCaller's sound only, turn on Stream sound, then press Set up OBS.",
                    Fix.TurnOnStreamSound);
        }

        // Ticked, and the stream sound hasn't started yet: nothing to press.
        if (!i.StreamMixOn)
        {
            return new(LinkId.Sound, name, Light.Amber, WholeSoundWords + " " + (streaming ? SoundStartingWhileStreamingWords : SoundStartingWords));
        }

        return streaming
            ? new(LinkId.Sound, name, Light.Amber,
                WholeSoundWords + " Once the stream has stopped, Set up OBS takes HeatCaller's sound only.")
            : new(LinkId.Sound, name, Light.Amber,
                WholeSoundWords + " Set up OBS takes HeatCaller's sound only.",
                Fix.SetUpObs);
    }

    internal static Status Sound(Input i)
    {
        const string name = "Sound";

        if (!i.VideoOn)
        {
            return new(LinkId.Sound, name, Light.Off, "Race video is off.");
        }

        if (i.ObsTakesDesktopAudio && i.ObsOnThisPc)
        {
            return WholeSound(i);
        }

        if (i.Racing && i.SilentSeconds >= 30)
        {
            return new(LinkId.Sound, name, Light.Red,
                $"The stream has had no sound for {i.SilentSeconds:0} seconds while racing.");
        }

        // WHY (30 Nov 2026, bug hunt 26 #3): Set up OBS with Stream sound
        // ticked mutes OBS's own sound (Desktop Audio and the mic), so only
        // HeatCaller's goes out. Stream sound unticked afterwards left both
        // off - a silent stream - while this light was grey and said only
        // "HeatCaller's stream sound is off." Amber now, with the two ways
        // out. HeatCaller never unmutes OBS's sound itself: that would put
        // the room's music, not marked safe to stream, on the stream unasked.
        // After the whole-sound and the 30-seconds-silent states (neither can
        // be true with this one: one needs Desktop Audio unmuted, the other
        // the stream sound running), and before "is off", which it replaces.
        // The tick works while OBS streams, so the button is there then too.
        // Bug hunt 26 #3, lookback: asked of the tick itself, so a ticked box
        // whose sound hasn't started is never told to "turn on Stream sound".
        if (i.NoSoundOnStream && !SoundTicked(i) && i.Obs is ObsState.Connected or ObsState.Streaming)
        {
            return new(LinkId.Sound, name, Light.Amber, NoSoundOnStreamWords, Fix.TurnOnStreamSound);
        }

        if (!i.StreamMixOn)
        {
            // WHY (30 Nov 2026, bug hunt 26 #3, lookback): ticked and not
            // yet running said "is off" beside a ticked box.
            return new(LinkId.Sound, name, Light.Off, SoundTicked(i) ? SoundStartingAloneWords : "HeatCaller's stream sound is off.");
        }

        // WHY (29 Nov 2026, bug hunt 25 #19): this light never looked at
        // whether anything was taking the stream sound. With OBS streaming
        // and its HeatCaller sound source asking an old address (the laptop
        // moved to another network), or not there at all, the stream went
        // out without HeatCaller's sound under a green "HeatCaller's stream
        // sound"; only the row's small print said "OBS isn't listening yet".
        // No button: Set up OBS is refused while OBS streams.
        if (i.Obs == ObsState.Streaming && i.SoundListeners is 0)
        {
            // WHY (1 Dec 2026, plans/stream-network-setup-plan.md L1): with
            // the OBS PC kept out by Windows this said only that nothing was
            // taking the sound, never why. The Camera and OBS light names it.
            return new(LinkId.Sound, name, Light.Amber, ReachProblem(i) ? ObsPcKeptOutSoundWords : NobodyTakingSoundWords);
        }

        var unsafeSongs = i.UnsafeSongs switch
        {
            0 => string.Empty,
            1 => " · 1 song won't go on the stream (not marked safe to stream)",
            var n => $" · {n} songs won't go on the stream (not marked safe to stream)",
        };
        return new(LinkId.Sound, name, Light.Green, "HeatCaller's stream sound" + unsafeSongs);
    }

    internal static Status ObsToYouTube(Input i)
    {
        const string name = "OBS to YouTube";

        if (!i.VideoOn || i.Obs is not (ObsState.Connected or ObsState.Streaming))
        {
            return new(LinkId.ObsToYouTube, name, Light.Off, i.VideoOn ? "Waiting for OBS." : "Race video is off.");
        }

        if (i.ObsOnOwnYouTubeAccount && !i.SignedInToYouTube)
        {
            return new(LinkId.ObsToYouTube, name, Light.Amber,
                "OBS makes its own broadcast when it's signed in to YouTube, so the YouTube Studio page you're looking at won't get the picture.",
                Fix.UseClubStreamKey);
        }

        // WHY (30 Nov 2026, Asher: "at every step on the chain it should be
        // monitoring"): when OBS lost YouTube, tried again and gave up, the
        // stream stopped and this light just went to "OBS isn't streaming",
        // the same as a stop on purpose. Red, with Go live, for half an hour.
        if (i.Obs != ObsState.Streaming && i.ObsGaveUpUtc is { } gaveUp && i.NowUtc - gaveUp < GaveUpShownFor)
        {
            return new(LinkId.ObsToYouTube, name, Light.Red, GaveUpWords(gaveUp), Fix.GoLiveAgain);
        }

        if (i.Obs != ObsState.Streaming)
        {
            return new(LinkId.ObsToYouTube, name, Light.Off, "OBS isn't streaming.");
        }

        if (i.ObsReconnecting)
        {
            return new(LinkId.ObsToYouTube, name, Light.Red, "OBS lost YouTube and is reconnecting.");
        }

        if (i.Congestion >= 0.5)
        {
            return new(LinkId.ObsToYouTube, name, Light.Amber,
                "The upload can't keep up with the stream. Lower the quality.", Fix.LowerQuality);
        }

        var rate = i.BitrateKbps > 0 ? $"Sending {i.BitrateKbps:#,0} kbps" : "Sending";
        return new(LinkId.ObsToYouTube, name, Light.Green, rate + " to YouTube");
    }

    /// <summary>How long "OBS gave up" stays on the OBS to YouTube light after the stream stopped.</summary>
    internal static readonly TimeSpan GaveUpShownFor = TimeSpan.FromMinutes(30);

    /// <summary>What the OBS to YouTube light says when OBS gave up reconnecting and stopped the stream.</summary>
    internal static string GaveUpWords(DateTime gaveUpUtc) =>
        $"OBS lost YouTube, tried again, and gave up at {AppTime.TimeOfDay(gaveUpUtc.ToLocalTime())}, so the stream stopped. Check the internet, then press Go live.";

    /// <summary>The words with their first letter a capital ("the Windows Camera app" starting a sentence).</summary>
    private static string Capital(string words) => words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];

    /// <summary>
    /// THE ONE SENTENCE FOR AN UNPLUGGED CAMERA: what the Camera and OBS
    /// light says when the camera isn't in OBS's list of cameras, and what
    /// the Camera and OBS row's own line and Find cameras say for the same
    /// thing (StreamNightRules.CameraAwayWords hands over to this).
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, asked by Asher after bug hunt 26): the light said
    /// "Plug it back in; if the picture doesn't come back, press Restart
    /// camera" while the row's line, a few inches below, said "Plug it in,
    /// then press Find cameras" - two instructions for one unplugged camera,
    /// and neither button brings back a camera that isn't there. Now by what
    /// OBS can see (<paramref name="otherCamera"/>, StreamChain.Input.OtherCamera):
    /// nothing else listed, only "Plug it back in"; another camera listed,
    /// Find cameras is offered, and the words say what it does. The row is
    /// named in full because these words also show off the Stream page (the
    /// strip on every page, Race Control's STREAM block, Ready to race).
    /// </remarks>
    /// <param name="cameraName">The camera's name, or empty when it isn't known.</param>
    /// <param name="otherCamera">Null: no other camera. A name: the one Find cameras would put in. Empty: others are listed, and a person picks.</param>
    internal static string CameraUnpluggedWords(string cameraName, string? otherCamera = null)
    {
        var away = $"The camera{(cameraName.Length > 0 ? $" ({cameraName})" : string.Empty)} isn't plugged in, or Windows can't see it.";

        return otherCamera is null ? $"{away} Plug it back in."
            : otherCamera.Length > 0 ? $"{away} Plug it back in, or press Find cameras in the Stream page's Camera and OBS row to put {otherCamera} on the stream until it's back."
            : $"{away} Plug it back in, or press Find cameras in the Stream page's Camera and OBS row, then pick another camera in that row.";
    }

    /// <summary>What the YouTube light says when YouTube ended the broadcast but OBS still sends.</summary>
    internal static string EndedWhileStreamingWords(DateTime endedUtc) =>
        $"YouTube ended tonight's broadcast at {AppTime.TimeOfDay(endedUtc.ToLocalTime())}, though OBS is still sending, so viewers and phones see the ended video. Press Go live to start a new one.";

    /// <summary>
    /// What is still remembered of "YouTube ended tonight's broadcast"
    /// (<paramref name="ended"/>: the video and when), given how things
    /// stand now; null once it is over and done with.
    /// WHY (30 Nov 2026, bug hunt 26 #17): the main window set this when
    /// YouTube ended a broadcast and never cleared it. So for the rest of
    /// the run - the next night too, with HeatCaller left open - the
    /// YouTube light went red with the old end time and "Press Go live"
    /// whenever OBS was streaming with no video on the open piece, or with
    /// no piece open: the seconds between OBS starting and YouTube going
    /// live on every later Go live, the whole time after a Stop that leaves
    /// OBS streaming, and any later stream started in OBS by hand.
    /// It is true only of the stream it happened to: OBS still sending into
    /// the empty piece that opened when the video ended (or, with no piece
    /// open, nothing having happened to tonight's pieces since). Forgotten
    /// when OBS says it has stopped streaming; when the open piece has
    /// another video (Go live made a new broadcast); when the open piece is
    /// a new one that did not start at the ended time; when no piece is
    /// open and the last one did not end at the ended time (a Stop here
    /// ended the empty piece later) or a new race night has begun.
    /// Never forgotten by time alone while OBS still sends into that piece:
    /// that is still what viewers and phones see.
    /// </summary>
    /// <param name="obsSaysNotStreaming">OBS is connected and has said, on this connection, that it isn't streaming. Not a lost link: that says nothing.</param>
    /// <param name="openVideo">The open piece's video (empty for none yet); ignored with no piece open.</param>
    /// <param name="openSinceUtc">When the open piece started, or null with no piece open.</param>
    /// <param name="lastPieceEndedUtc">When tonight's last piece ended; null when it is open or there are no pieces.</param>
    /// <param name="newRaceNight">The end was in an earlier race night (6am to 6am) than now.</param>
    internal static (string Video, DateTime EndedUtc)? EndedToRemember(
        (string Video, DateTime EndedUtc)? ended, bool obsSaysNotStreaming, string? openVideo, DateTime? openSinceUtc, DateTime? lastPieceEndedUtc, bool newRaceNight)
    {
        if (ended is not { } e || obsSaysNotStreaming)
        {
            return null;
        }

        if (openSinceUtc is { } since)
        {
            return string.IsNullOrEmpty(openVideo)
                ? SameMoment(since, e.EndedUtc) ? ended : null
                : openVideo == e.Video ? ended : null;
        }

        return !newRaceNight && lastPieceEndedUtc is { } last && SameMoment(last, e.EndedUtc) ? ended : null;
    }

    /// <summary>The same moment, give or take what saving a time to the second could round off.</summary>
    private static bool SameMoment(DateTime a, DateTime b) => (a - b).Duration() < TimeSpan.FromSeconds(1);

    /// <summary>The YouTube light's words while OBS sends and YouTube hasn't shown the stream yet.</summary>
    internal const string WaitingForYouTubeWords = "Waiting for YouTube to go live...";

    /// <summary>
    /// Pure (bug hunt 30 P2): OBS has sent for less time than YouTube ever
    /// takes to show a new stream (StreamRun.YouTubeShowsLimit, the same
    /// minute Go live waits), so YouTube not live yet is the normal wait,
    /// not a problem. With no piece open to tell when sending began, it
    /// can't be told, and counts as a problem as before.
    /// </summary>
    internal static bool YouTubeStillShowing(DateTime? sendingSinceUtc, DateTime nowUtc) =>
        sendingSinceUtc is { } since && nowUtc - since < StreamRun.YouTubeShowsLimit;

    /// <summary>The first words of the YouTube light once YouTube's daily allowance is used up.</summary>
    internal const string QuotaGoneWords = "YouTube says HeatCaller has made too many requests today.";

    /// <summary>
    /// The YouTube light with the day's allowance used up (bug hunt 29 #P6):
    /// Paste the link only while a piece is open without its link.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 lookback): with no piece open this always
    /// said "Once the stream starts, paste tonight's link by hand.", after
    /// tonight's stream had ended too. Once tonight has an ended piece it says
    /// the stream has ended, and where a missing link goes: the Drivers'
    /// phones row offers Paste the link for an ended piece without one, so
    /// this light carries no button of its own.
    /// </remarks>
    /// <param name="pieceOpen">A piece of tonight's stream is open.</param>
    /// <param name="pieceHasLink">The open piece has its YouTube link.</param>
    /// <param name="piecesEnded">Tonight's pieces that have ended, the director's test left out.</param>
    /// <param name="piecesWithoutLink">Ended pieces still needing a link (StreamTonight.StillNeedsLink).</param>
    internal static Status QuotaGoneLight(bool pieceOpen, bool pieceHasLink, int piecesEnded = 0, int piecesWithoutLink = 0) =>
        pieceOpen && !pieceHasLink
            ? new(LinkId.YouTube, "YouTube", Light.Amber, QuotaGoneWords + " Paste tonight's link by hand.", Fix.PasteLink)
            : pieceOpen
                ? new(LinkId.YouTube, "YouTube", Light.Amber, QuotaGoneWords + " Tonight's link is in already.")
                : piecesEnded > 0
                    ? new(LinkId.YouTube, "YouTube", Light.Amber, QuotaGoneWords + (piecesWithoutLink > 0 ? QuotaGoneEndedNoLinkWords : QuotaGoneEndedWords))
                    : new(LinkId.YouTube, "YouTube", Light.Amber, QuotaGoneWords + " Once the stream starts, paste tonight's link by hand.");

    /// <summary>After <see cref="QuotaGoneWords"/>, once tonight's stream has ended with a piece still needing its link.</summary>
    internal const string QuotaGoneEndedNoLinkWords = " Tonight's stream has ended. Press Paste the link in the Drivers' phones row for its link.";

    /// <summary>After <see cref="QuotaGoneWords"/>, once tonight's stream has ended with every link in.</summary>
    internal const string QuotaGoneEndedWords = " Tonight's stream has ended, and its link is in.";

    internal static Status YouTube(Input i)
    {
        const string name = "YouTube";

        if (!i.VideoOn)
        {
            return new(LinkId.YouTube, name, Light.Off, "Race video is off.");
        }

        // WHY (1 Dec 2026, bug hunt 29 #P6): this carried Paste the link at
        // any time, so before going live it was the main button, and
        // pressing it said "No piece of tonight's stream yet...". Paste the
        // link is offered only while a piece is open without its link (the
        // only time there is a box to paste into); otherwise the light says
        // what is true without it.
        if (i.QuotaGone)
        {
            return QuotaGoneLight(i.OpenPieceSinceUtc is not null, i.OpenPieceVideoId.Length > 0, i.PiecesEnded, i.PiecesWithoutLink);
        }

        // WHY (29 Nov 2026, Asher: "it still says starting soon on the app and
        // links"): YouTube ended tonight's broadcast by itself at 4:58 PM while
        // OBS kept streaming, and nothing said so - the light stayed green, the
        // page said LIVE, and phones got the ended video from its start (the
        // Starting soon card). Red, with Go live, which makes a new one.
        if (i.YouTubeEndedUtc is { } ended)
        {
            return new(LinkId.YouTube, name, Light.Red, EndedWhileStreamingWords(ended), Fix.GoLiveAgain);
        }

        // Tier 2 knows best when it has something to say (YouTubeWords).
        if (i.SignedInToYouTube && i.TierTwoLight is Light.Red or Light.Amber && i.TierTwoWords.Length > 0)
        {
            return new(LinkId.YouTube, name, i.TierTwoLight, i.TierTwoWords,
                i.TierTwoWords.Contains("Sign in", StringComparison.Ordinal) ? Fix.SignInToYouTube : Fix.None);
        }

        if (i.StreamHealth == "noData" && Live(i))
        {
            return new(LinkId.YouTube, name, Light.Red, "YouTube isn't getting anything from OBS.");
        }

        if (i.StreamHealth == "bad")
        {
            return new(LinkId.YouTube, name, Light.Amber, "YouTube is getting a poor picture. Lower the quality.", Fix.LowerQuality);
        }

        // WHY (28 Nov 2026, stream setup plan S4.3, decision 5): signed in,
        // YouTube has said this video plays on its own site, so drivers aren't
        // left with nothing: their phones get Open in YouTube at this race.
        // Amber, not red, and still the way to the player on HeatCaller's pages.
        // Only once the relay itself says phones have the link, so the words
        // are never ahead of the phones (a relay from before, or one that
        // hasn't refused the video yet, shows nothing).
        if (i.LinkCheck == VideoCheck.Refused && i.OpenPieceWatchOnYouTube && i.RelayLiveOpenOnly && i.RelayLiveVideo == i.OpenPieceVideoId)
        {
            return new(LinkId.YouTube, name, Light.Amber,
                "YouTube won't let this video play on other sites, so drivers' phones show Open in YouTube at this race instead. "
                + "To play it on HeatCaller's pages, turn on Allow embedding in the stream's settings in YouTube Studio.",
                Fix.CheckLinkAgain);
        }

        if (i.LinkCheck == VideoCheck.Refused)
        {
            return new(LinkId.YouTube, name, Light.Red,
                "YouTube won't let this video play on other sites. In YouTube Studio, open the stream's settings and check it's Unlisted or Public and that Allow embedding is on. "
                + "If those are already on, your channel may not be allowed to embed live video yet (YouTube Studio > Settings > Channel > Feature eligibility).",
                Fix.CheckLinkAgain);
        }

        if (i.BroadcastState is "created" or "ready" or "testStarting" or "liveStarting" && Live(i))
        {
            // WHY (1 Dec 2026, bug hunt 30 P2): this was amber from the
            // first second OBS sent. YouTube takes 10 to 30 seconds to show
            // a new stream and is asked every 10, so on every signed-in Go
            // live the wait outlasted the grace: the page unfolded its rows
            // with "1 thing needs you while live", said "Fixed" when YouTube
            // went live, and the Stream ended guide listed "1 problem
            // tonight: YouTube 0:15" though nothing was wrong. The normal
            // wait is not a problem now (YouTubeStillShowing); amber only
            // once it has gone on longer than YouTube ever takes.
            return new(LinkId.YouTube, name, YouTubeStillShowing(i.OpenPieceSinceUtc, i.NowUtc) ? Light.Off : Light.Amber, WaitingForYouTubeWords);
        }

        // WHY (30 Nov 2026, bug hunt 27 M6): with the sign-in dropped by
        // Google the row said "Not live." with no button (the Tier 2 words
        // above are only read while signed in), so nothing on the page led
        // back to Sign in with YouTube. Only while there is no video yet: a
        // pasted link is still what phones play.
        // WHY (30 Nov 2026, bug hunt 27 lookback): this also held while live,
        // above the row that asks for tonight's link, so a stream gone out
        // through the paste-the-link path kept only a Sign in button all
        // night and never offered Paste the link. Before going live only.
        // WHY (30 Nov 2026, bug hunt 28): but live WITH a video (a broadcast
        // HeatCaller made), the row fell through to the green "Live, plays
        // on other sites" line, so a sign-in Google dropped mid-stream showed
        // nothing: the viewer count stopped, Stop no longer ended it on
        // YouTube and no chapters were written. Now it says so, with Sign
        // in. Live with no video yet still asks for tonight's link.
        if (SignInLostRowShows(i))
        {
            return new(LinkId.YouTube, name, Light.Amber,
                YouTubeWords.SignInLostFor(SignInLostWhileLive(i)), Fix.SignInToYouTube);
        }

        if (!Live(i) && i.OpenPieceVideoId.Length == 0)
        {
            return new(LinkId.YouTube, name, Light.Off,
                i.SignedInToYouTube ? "Signed in. Go live starts tonight's broadcast." : "Not live.");
        }

        if (i.OpenPieceVideoId.Length == 0)
        {
            var since = i.OpenPieceSinceUtc is { } s ? i.NowUtc - s : TimeSpan.Zero;
            return since >= TimeSpan.FromMinutes(2)
                ? new(LinkId.YouTube, name, Light.Amber, "Paste tonight's YouTube link so drivers can watch live.", Fix.PasteLink)
                : new(LinkId.YouTube, name, Light.Amber, "Waiting for tonight's YouTube link.", Fix.PasteLink);
        }

        if (i.LinkCheck == VideoCheck.CouldNotAsk)
        {
            return new(LinkId.YouTube, name, Light.Amber, "HeatCaller couldn't ask YouTube about this video just now. It tries again.", Fix.CheckLinkAgain);
        }

        var state = i.BroadcastState == "live" ? "Live" : Live(i) ? "Live" : "Video";
        var shortId = i.OpenPieceVideoId.Length > 4 ? i.OpenPieceVideoId[..4] + "…" : i.OpenPieceVideoId;
        return new(LinkId.YouTube, name, i.LinkCheck == VideoCheck.Playable ? Light.Green : Light.Amber,
            i.LinkCheck == VideoCheck.Playable ? $"{state}, plays on other sites · video {shortId}" : $"{state} · video {shortId} · checking it plays...");
    }

    /// <summary>
    /// Pure: whether the YouTube row says Google dropped the sign-in (bug
    /// hunts 27 and 28): before going live with no video, or live with one.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 lookback): "live with a video" took any
    /// video, a pasted link too. A sign-in that died before the night then
    /// left the row amber all night over a pasted stream phones played fine,
    /// promising a viewer count, chapters and Stop on YouTube that signing in
    /// never brings (there is no HeatCaller broadcast to go back onto). Now
    /// only with tonight's YouTube night on that video (SignInLostWhileLive);
    /// a pasted link stays green, as hunt 27's lookback kept it.
    /// </remarks>
    internal static bool SignInLostRowShows(Input i) =>
        i.YouTubeSignInLost && !i.SignedInToYouTube
        && (i.OpenPieceVideoId.Length == 0 ? !Live(i) : SignInLostWhileLive(i));

    /// <summary>
    /// Pure (bug hunt 28 lookback): the one "while live" rule for a dropped
    /// sign-in, used by the YouTube row and the YouTube card alike: live,
    /// with a video, and that video is tonight's YouTube night to get back
    /// onto. Then signing in again is the way back, not pasting the link.
    /// </summary>
    internal static bool SignInLostWhileLiveFor(bool live, string openPieceVideoId, bool youTubeNightOn) =>
        live && openPieceVideoId.Length > 0 && youTubeNightOn;

    private static bool SignInLostWhileLive(Input i) =>
        SignInLostWhileLiveFor(Live(i), i.OpenPieceVideoId, i.YouTubeNightOn);

    /// <summary>The same "live" the rows use (Live), for the YouTube card's read (bug hunt 28 lookback).</summary>
    internal static bool LiveFor(DateTime? openPieceSinceUtc, ObsState obs) =>
        Live(new Input { OpenPieceSinceUtc = openPieceSinceUtc, Obs = obs });

    internal static Status HeatCallerLink(Input i)
    {
        const string name = "HeatCaller";

        if (!i.VideoOn)
        {
            return new(LinkId.HeatCaller, name, Light.Off, "Race video is off.");
        }

        if (i.RelayPostSeconds is >= 3 && i.Obs == ObsState.Streaming)
        {
            return new(LinkId.HeatCaller, name, Light.Amber,
                $"The video is using all the upload: HeatCaller's posts to the club's pages take {i.RelayPostSeconds:0} s. Lower the quality.",
                Fix.LowerQuality);
        }

        if (i.OpenPieceSinceUtc is { } since)
        {
            var when = AppTime.TimeOfDay(since.ToLocalTime());

            // Bug hunt 26 #31: the Drivers' phones row shows this line while
            // the phones light is off, so a hidden piece is said here too.
            if (i.OpenPieceHidden)
            {
                return new(LinkId.HeatCaller, name, Light.Green, $"Tonight's stream since {when} · hidden from phones (Hide is ticked in this row)");
            }

            return new(LinkId.HeatCaller, name, Light.Green,
                i.SignedInToYouTube && i.BroadcastState == "live"
                    ? $"Tonight's stream since {when} · races line up from YouTube's own start"
                    : $"Tonight's stream since {when}");
        }

        if (i.PiecesWithoutLink > 0)
        {
            return new(LinkId.HeatCaller, name, Light.Amber,
                i.PiecesWithoutLink == 1 ? "One piece of tonight's stream has no YouTube link." : $"{i.PiecesWithoutLink} pieces of tonight's stream have no YouTube link.",
                Fix.PasteLink);
        }

        return new(LinkId.HeatCaller, name, Light.Off, "Nothing streamed tonight yet.");
    }

    internal static Status Phones(Input i)
    {
        const string name = "Drivers' phones";

        if (!i.VideoOn)
        {
            return new(LinkId.Phones, name, Light.Off, "Race video is off.");
        }

        if (!i.PublishingOn)
        {
            return new(LinkId.Phones, name, Light.Red,
                "Online publishing is off, so no phone sees the video. Turn it on on the Club Website page.", Fix.TurnOnPublishing);
        }

        if (i.OpenPieceSinceUtc is null || i.OpenPieceVideoId.Length == 0)
        {
            return new(LinkId.Phones, name, Light.Off, "Phones show video once tonight's link is in.");
        }

        // WHY (30 Nov 2026, bug hunt 26 #31): with the live piece ticked
        // Hide, the relay leaves it out of live, so phones never show it -
        // and this light said "Phones will see it within a minute" in amber
        // all night, with the fix guide open on a step nothing could clear.
        // Hiding it was the director's own choice: off, not a problem, and
        // the words say how to bring it back.
        if (i.OpenPieceHidden)
        {
            return new(LinkId.Phones, name, Light.Off, HiddenPieceWords);
        }

        if (i.RelayLiveVideo is null || i.RelayAskedUtc is null)
        {
            return new(LinkId.Phones, name, Light.Amber, "Phones will see it within a minute...");
        }

        var ago = Math.Max(0, (i.NowUtc - i.RelayAskedUtc.Value).TotalSeconds);
        var agoWords = ago < 90 ? $"{ago:0} s ago" : $"{ago / 60:0} min ago";

        // S4.3 (28 Nov 2026): phones have the stream, as a link to YouTube.
        if (i.RelayLiveVideo == i.OpenPieceVideoId && i.RelayLiveOpenOnly)
        {
            return new(LinkId.Phones, name, Light.Amber, $"Phones show Open in YouTube, not the player{CheckedMark}{agoWords}");
        }

        return i.RelayLiveVideo == i.OpenPieceVideoId
            ? new(LinkId.Phones, name, Light.Green, $"Watch live is showing{CheckedMark}{agoWords}")
            : new(LinkId.Phones, name, Light.Amber, $"Phones will see it within a minute{CheckedMark}{agoWords}");
    }

    /// <summary>What the Drivers' phones light says while the live piece is ticked Hide.</summary>
    internal const string HiddenPieceWords =
        "Tonight's stream is hidden, so phones don't show it. Untick Hide beside it in this row to show it.";

    /// <summary>What comes before "20 s ago" on a light whose words say when it was last checked.</summary>
    internal const string CheckedMark = " · checked ";

    /// <summary>
    /// A light's words without "checked 20 s ago": what it says, less the
    /// part that counts.
    /// WHY (30 Nov 2026, bug hunt 26 #31): the Stream page drew the whole
    /// page again whenever a problem's words changed, and an amber Drivers'
    /// phones light carries "checked N s ago" - so the page was drawn again
    /// every second for as long as that light stayed amber. The row's own
    /// line still counts; what decides a full drawing, and the fix guide's
    /// list, use these.
    /// </summary>
    internal static string SteadyWords(string words)
    {
        var at = words.IndexOf(CheckedMark, StringComparison.Ordinal);
        return at < 0 ? words : words[..at];
    }
}
