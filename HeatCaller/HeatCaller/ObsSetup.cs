using System.Text.Json;

namespace HeatCaller;

/// <summary>OBS's output mode (Settings → Output → Output Mode). The bitrate lives in different places in each.</summary>
public enum ObsOutputMode
{
    Simple,
    Advanced,
}

/// <summary>
/// One request in setting OBS up: its type and data, and what it does in
/// words. <see cref="Manual"/> is HeatCaller's own and sends nothing: a step
/// the director does by hand, said in Words.
/// </summary>
public sealed record ObsStep(string RequestType, object? Data, string Words, bool Optional = false, bool AlreadyThereIsFine = false)
{
    public const string Manual = "HeatCaller.Manual";
}

/// <summary>Everything Build needs: the director's choices and what OBS has now.</summary>
public sealed record ObsSetupInputs
{
    /// <summary>OBS is on this laptop (ObsHost.IsThisPc).</summary>
    public bool SamePc { get; init; }

    /// <summary>The overlay's address: localhost on the same PC, the laptop's network address otherwise.</summary>
    public string OverlayUrl { get; init; } = string.Empty;

    /// <summary>The camera's video_device_id from OBS's list (ObsSetup.CamerasAsync), or null to pick it later.</summary>
    public string? CameraDeviceId { get; init; }

    /// <summary>A HeatCaller stream piece is open.</summary>
    public bool HeatCallerStreaming { get; init; }

    public bool ObsStreaming { get; init; }
    public bool ObsRecording { get; init; }

    /// <summary>OBS's Virtual Camera is on (GetVirtualCamStatus). OBS won't change the picture size while it is (bug hunt 26 #24).</summary>
    public bool ObsVirtualCamera { get; init; }

    /// <summary>The quality from StreamQuality.For, or null to leave OBS's video settings alone.</summary>
    public StreamQualityChoice? Quality { get; init; }

    /// <summary>OBS's canvas (base) size and its output size (GetVideoSettings); null when OBS didn't say (bug hunt 29 #C3).</summary>
    public (int Width, int Height)? Canvas { get; init; }

    /// <inheritdoc cref="Canvas"/>
    public (int Width, int Height)? Output { get; init; }

    /// <summary>OBS's frame rate (GetVideoSettings), whole frames a second; null when OBS didn't say or it isn't whole (bug hunt 32 C4).</summary>
    public int? Fps { get; init; }

    public ObsOutputMode OutputMode { get; init; }

    /// <summary>OBS's current scene collection.</summary>
    public string CurrentCollection { get; init; } = string.Empty;

    /// <summary>Every scene collection OBS has.</summary>
    public IReadOnlyList<string> Collections { get; init; } = [];

    /// <summary>The scenes in the current collection (only read when it's HeatCaller's).</summary>
    public IReadOnlyList<string> Scenes { get; init; } = [];

    /// <summary>The sources in each scene of the current collection.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> SceneItems { get; init; } = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>The inputs (sources) in the current collection.</summary>
    public IReadOnlyList<string> Inputs { get; init; } = [];

    /// <summary>OBS's Desktop Audio and Mic/Aux names (GetSpecialInputs), muted inside HeatCaller's collection.</summary>
    public IReadOnlyList<string> AudioToMute { get; init; } = ["Desktop Audio", "Mic/Aux"];

    /// <summary>
    /// The stream mix's address, laptop base URL + "/stream-audio", with the
    /// overlay's host rule: localhost when OBS is on this PC, the laptop's
    /// network address otherwise. Null: no sound source, and nothing muted.
    /// </summary>
    public string? StreamAudioUrl { get; init; }

    /// <summary>A page for Starting soon, Be right back and That's it for tonight, or null to leave them empty.</summary>
    public string? TopTailUrl { get; init; }
}

/// <summary>The ordered requests that set OBS up, or why not.</summary>
public sealed record ObsSetupPlan(IReadOnlyList<ObsStep> Steps, string? Refusal, bool LookAgainAfterFirstStep)
{
    /// <summary>HeatCaller's own scene collection. The club's own collections are never touched.</summary>
    public const string Collection = Edition.ObsCollection;

    public const string StartingSoon = "Starting soon";
    public const string Grid = "Grid";
    public const string Racing = "Racing";
    public const string Result = "Result";
    public const string BetweenRaces = "Between races";
    public const string BeRightBack = "Be right back";
    public const string ThatsIt = "That's it for tonight";

    /// <summary>Every scene, in the order they're made (and appear in OBS).</summary>
    public static readonly IReadOnlyList<string> AllScenes = [StartingSoon, Grid, Racing, Result, BetweenRaces, BeRightBack, ThatsIt];

    /// <summary>The scenes with the camera and the overlay.</summary>
    public static readonly IReadOnlyList<string> RaceScenes = [Grid, Racing, Result, BetweenRaces];

    /// <summary>
    /// The scenes with the camera: the race scenes, and Starting soon behind
    /// its card. WHY (29 Nov 2026, Asher: "I don't see the camera feed on the
    /// phone app. I just see the graphics on a black background"): Go live
    /// opens on Starting soon, which had only the card, so viewers saw the
    /// card on black until the first heat was staged. Be right back and
    /// That's it stay without it: Be right back is for when the camera is the
    /// problem.
    /// </summary>
    public static readonly IReadOnlyList<string> CameraScenes = [StartingSoon, .. RaceScenes];

    /// <summary>The opening, the pause and the close (P8).</summary>
    public static readonly IReadOnlyList<string> TopTailScenes = [StartingSoon, BeRightBack, ThatsIt];

    public const string CameraInput = "HeatCaller camera";
    public const string OverlayInput = "HeatCaller overlay";
    public const string CardInput = "HeatCaller card";
    public const string SoundInput = "HeatCaller sound";

    /// <summary>The stream mix's path on the laptop's web server (S9.2).</summary>
    public const string StreamAudioPath = "/stream-audio";

    /// <summary>The canvas HeatCaller's overlay and cards are made for (bug hunt 29 #C3).</summary>
    public const int CanvasWidth = 1920;

    /// <inheritdoc cref="CanvasWidth"/>
    public const int CanvasHeight = 1080;

    /// <summary>Whether OBS's canvas, as GetVideoSettings gave it, needs setting to 1920×1080; never when OBS didn't say.</summary>
    public static bool CanvasNeedsSetting((int Width, int Height)? canvas) =>
        canvas is { } c && (c.Width != CanvasWidth || c.Height != CanvasHeight);

    /// <summary>Whether OBS said its canvas is 1920×1080: never when it didn't say (bug hunt 30 C4, Go live's fit).</summary>
    public static bool CanvasIsReady((int Width, int Height)? canvas) =>
        canvas is { } c && !CanvasNeedsSetting(c);

    /// <summary>
    /// Whether Set up OBS sizes its sources to fill a 1920×1080 picture
    /// after its steps: the canvas was 1920×1080, OBS didn't say, or a
    /// picture size step set it. Pure.
    /// WHY (1 Dec 2026, bug hunt 29 lookback): with the picture size step
    /// optional, Set up OBS carries on when OBS refuses it, and the fill,
    /// which sizes to 1920×1080, would blow the camera past the edges of a
    /// 1280×720 canvas or leave it in a corner of a 2560×1440 one.
    /// </summary>
    public static bool FillsThePictureAfter((int Width, int Height)? canvas, IReadOnlyList<ObsStepResult> results) =>
        !CanvasNeedsSetting(canvas) || results.Any(r => r.Step.RequestType == "SetVideoSettings" && r.Done);

    /// <summary>HeatCaller's sources that fill the picture, and the scenes each is in (bug hunt 29 #C3).</summary>
    public static readonly IReadOnlyList<(string Source, IReadOnlyList<string> Scenes)> FillsThePicture =
    [
        (CameraInput, CameraScenes),
        (OverlayInput, RaceScenes),
        (CardInput, TopTailScenes),
    ];

    /// <summary>Where a source sits in a scene, from GetSceneItemTransform.</summary>
    public sealed record Placement(double X, double Y, double ScaleX, double ScaleY, double Rotation, string BoundsType, double SourceWidth, double SourceHeight);

    /// <summary>
    /// Whether HeatCaller sizes a source to fill the picture: only one sitting
    /// where OBS put it (top left, its own size, no bounds, not turned),
    /// whatever its size now. A camera OBS hasn't opened yet says its size
    /// is 0, so it is sized too.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 30 C3): a source already 1920×1080 was
    /// skipped and left with no bounds. That only looked right for the
    /// camera OBS had open then. A later camera - Go live's stand-in, a pick
    /// in the Camera box, Find cameras - only changes the device, so a 720p
    /// one sat small in the top-left corner and a 4K one showed its top-left
    /// quarter. The bounds fit any camera, and on a 1920×1080 source they
    /// change nothing on screen.
    /// </remarks>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 29 #C3): Set up OBS added the camera and the
    /// overlay but never said where they go, so OBS left each at its own
    /// size in the top-left corner: a 720p or 640×480 camera sat small in a
    /// corner of a 1920×1080 stream. One a person has moved or sized in OBS
    /// is left as they made it.
    /// </remarks>
    public static bool NeedsSizing(Placement p) =>
        p.X == 0 && p.Y == 0 && p.ScaleX == 1 && p.ScaleY == 1 && p.Rotation == 0
        && p.BoundsType == "OBS_BOUNDS_NONE";

    /// <summary>The scene item transform that fills the canvas, keeping the source's shape (alignment 5 is top left).</summary>
    public static object FillTransform => new
    {
        positionX = 0.0,
        positionY = 0.0,
        alignment = 5,
        boundsType = "OBS_BOUNDS_SCALE_INNER",
        boundsAlignment = 0,
        boundsWidth = (double)CanvasWidth,
        boundsHeight = (double)CanvasHeight,
    };

    /// <summary>OBS's request status for "that already exists".</summary>
    public const int AlreadyExists = 601;

    /// <summary>OBS's request status for "an output is running" (obs-websocket's OutputRunning).</summary>
    public const int OutputRunning = 500;

    /// <summary>Set up OBS refused because OBS's Virtual Camera is on (bug hunt 26 #24).</summary>
    public const string VirtualCameraOn =
        "OBS's Virtual Camera is on, and OBS won't change the picture size while it is. In OBS, press Stop Virtual Camera, then press Set up OBS again.";

    /// <summary>What Set up OBS says when the Virtual Camera is on and OBS's picture size isn't 1920×1080 (bug hunt 29 lookback).</summary>
    public static string CanvasLeftForVirtualCamera((int Width, int Height) canvas) =>
        $"OBS's picture size was left at {canvas.Width}×{canvas.Height}, because OBS won't change it while its Virtual Camera is on. To make it {CanvasWidth}×{CanvasHeight}, press Stop Virtual Camera in OBS, then press Set up OBS again.";

    /// <summary>What Set up OBS says when the Virtual Camera is on and only OBS's sent size needs changing (bug hunt 31 C3).</summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 31 lookback CL1): these words always said the
    /// sent size was "a different shape from the picture, so the stream may
    /// look stretched", but OutputToSet also asks for a change when a 16:9
    /// output is only bigger than the picture (2560×1440), or when OBS gives
    /// no size at all (0×0). Both were told about a stretch that isn't there.
    /// Now "different shape" is only said when the shape is off 16:9.
    /// </remarks>
    public static string OutputLeftForVirtualCamera((int Width, int Height) output)
    {
        const string StopFirst = "OBS won't change it while its Virtual Camera is on: press Stop Virtual Camera in OBS, then press Set up OBS again.";

        if (output.Width <= 0 || output.Height <= 0)
        {
            return $"OBS has no size set to send the picture at. {StopFirst}";
        }

        return IsSixteenByNine(output)
            ? $"OBS sends the picture at {output.Width}×{output.Height}, bigger than the picture itself, so it is blown up on the way out. {StopFirst}"
            : $"OBS sends the picture at {output.Width}×{output.Height}, a different shape from the picture, so the stream may look stretched. {StopFirst}";
    }

    /// <summary>True when a size is 16:9 to within 1% (so 1366×768 counts). Pure.</summary>
    public static bool IsSixteenByNine((int Width, int Height) size) =>
        size.Width > 0 && size.Height > 0
        && Math.Abs((long)size.Width * 9 - (long)size.Height * 16) * 100 <= (long)size.Height * 16;

    /// <summary>The 16:9 sizes Set up OBS sends at, biggest first (bug hunt 31 C3).</summary>
    public static readonly IReadOnlyList<(int Width, int Height)> SendSizes = [(1920, 1080), (1600, 900), (1280, 720), (960, 540), (640, 360)];

    /// <summary>
    /// The size OBS should send the 1920×1080 picture at, when OBS's output
    /// (scaled) size, as GetVideoSettings gave it, needs changing; null to
    /// leave it. Bigger than the picture: 1920×1080. Not 16:9 (more than 1%
    /// out, so 1366×768 is left): the biggest of SendSizes that fits inside
    /// it, or the smallest. Pure.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 31 C3): with no quality known, Set up OBS
    /// made the picture 16:9 but only changed the output when it was bigger,
    /// so OBS's own first-run sizes on a 16:10 laptop (1920×1200 picture,
    /// 1280×800 output) became a 1920×1080 picture squashed into 1280×800:
    /// the stream went out stretched, and nothing the director sees showed
    /// it. A 1920×1080 picture with an output of another shape was never
    /// looked at at all. A recording or a stream in progress is never
    /// touched: Build refuses while either is on.
    /// </remarks>
    public static (int Width, int Height)? OutputToSet((int Width, int Height) output)
    {
        if (output.Width > CanvasWidth || output.Height > CanvasHeight || output.Width <= 0 || output.Height <= 0)
        {
            return (CanvasWidth, CanvasHeight);
        }

        if (IsSixteenByNine(output))
        {
            return null;
        }

        foreach (var size in SendSizes)
        {
            if (size.Width <= output.Width && size.Height <= output.Height)
            {
                return size;
            }
        }

        return SendSizes[^1];
    }

    /// <summary>
    /// What "Set the picture to ..." says when OBS refuses it because
    /// something is still running that the look before didn't see (bug hunt
    /// 26 #24): OBS's own words there are "an output is running", which
    /// tells a director nothing.
    /// </summary>
    public const string SomethingStillRunning =
        "OBS won't change the picture size while something in OBS is still running: its Virtual Camera, its Replay Buffer, a recording or a stream. Stop it in OBS, then press Set up OBS again.";

    /// <summary>
    /// WHAT SET UP OBS MAKES THAT ISN'T THERE (30 Nov 2026, bug hunt 26 #2).
    /// Pure: from the scenes and the sources in each scene of HeatCaller's
    /// collection, every scene and every source-in-a-scene that Build would
    /// still have to add, in plain words ("the Racing scene", "the overlay in
    /// Grid"). Empty when the collection holds everything.
    ///
    /// WHY: "set up" was HeatCaller's scene collection being there by name.
    /// A Set up OBS that stopped half-way (the link dropped, a step went
    /// unanswered, OBS was slow to load the new collection) leaves that
    /// collection in place with scenes or sources missing, and from the next
    /// look on it read as set up: Go live skipped Set up OBS and the stream
    /// went out on scenes with no graphics, no card or no sound.
    ///
    /// The camera, the overlay and the card are always made; HeatCaller's
    /// sound only when Stream sound is on (<paramref name="streamSound"/>),
    /// so a club that never ticked it is whole without it. What a club added
    /// of its own is not looked at. The quality and OBS's own mutes can't be
    /// read back from here and are not part of this.
    /// </summary>
    public static IReadOnlyList<string> Missing(
        IReadOnlyList<string> scenes,
        IReadOnlyDictionary<string, IReadOnlyList<string>> sceneItems,
        bool streamSound)
    {
        var missing = new List<string>();

        foreach (var scene in AllScenes.Where(s => !scenes.Contains(s)))
        {
            missing.Add($"the {scene} scene");
        }

        void Need(string source, IReadOnlyList<string> inScenes, string what)
        {
            // A scene that isn't there is already said once, above.
            foreach (var scene in inScenes.Where(s => scenes.Contains(s)))
            {
                if (!sceneItems.TryGetValue(scene, out var list) || !list.Contains(source))
                {
                    missing.Add($"{what} in {scene}");
                }
            }
        }

        Need(CameraInput, CameraScenes, "the camera");
        Need(OverlayInput, RaceScenes, "the overlay");
        Need(CardInput, TopTailScenes, "the opening and closing card");

        if (streamSound)
        {
            Need(SoundInput, AllScenes, "HeatCaller's sound");
        }

        return missing;
    }

    /// <summary>
    /// THE SCENES WHERE THE CAMERA, ONCE ADDED, HAS TO BE SENT TO THE BACK
    /// (30 Nov 2026, bug hunt 26 #2, lookback). Pure, over what OBS held
    /// when the steps were planned: every camera scene of HeatCaller's
    /// collection that is there, already holds something, and has no camera.
    ///
    /// WHY: Set up OBS now also runs to put back a missing part. OBS puts a
    /// source added to a scene on top of what the scene already holds, and
    /// only Starting soon had its camera sent to the back afterwards. A
    /// camera put back into Grid, Racing, Result or Between races sat over
    /// the overlay, so the stream showed the camera with no graphics while
    /// the light said all was set up. A scene made new, or one with nothing
    /// in it, gets the camera first and needs nothing.
    /// </summary>
    public static IReadOnlyList<string> CameraGoesBehindIn(ObsSetupInputs inputs)
    {
        if (!string.Equals(inputs.CurrentCollection, Collection, StringComparison.Ordinal))
        {
            return [];
        }

        return CameraScenes
            .Where(scene => inputs.Scenes.Contains(scene)
                && inputs.SceneItems.TryGetValue(scene, out var list)
                && list.Count > 0
                && !list.Contains(CameraInput))
            .ToList();
    }

    /// <summary>
    /// THE REQUESTS THAT SET OBS UP FOR HEATCALLER (28 Nov 2026, stream setup
    /// plan S3, S9.3, S11.3, P8). Pure: the same inputs give the same steps,
    /// so the whole sequence is tested without an OBS.
    ///
    /// WHY (28 Nov 2026, stream setup plan S3 / L21): changing the scene
    /// collection or the video settings while OBS is live drops the stream,
    /// so nothing is planned while it streams or records. Everything goes
    /// into a scene collection of HeatCaller's own, so the club's own scenes
    /// are never touched, and running it again only adds what's missing.
    /// </summary>
    public static ObsSetupPlan Build(ObsSetupInputs inputs)
    {
        if (inputs.ObsStreaming || inputs.HeatCallerStreaming)
        {
            return Refused("Stop the stream first.");
        }

        if (inputs.ObsRecording)
        {
            return Refused("Stop OBS's recording first.");
        }

        // WHY (30 Nov 2026, bug hunt 26 #24): only streaming and recording
        // were refused here. With OBS's Virtual Camera on (a club that also
        // sends OBS into a video call), every step ran until "Set the
        // picture to ..." and OBS refused that one, so Set up OBS could never
        // finish: the scenes were made, but the bitrate, Automatically
        // reconnect and Show Starting soon were never reached, and the words
        // were OBS's own, which don't name the Virtual Camera. Now it is said
        // before anything is changed, and only when the picture size is going
        // to be set at all. This rests on OBS's documented behaviour
        // (obs-websocket's SetVideoSettings answers "an output is running",
        // status 500, while any output is active, and the Virtual Camera is
        // an output); it has not been tried against a real OBS.
        // Bug hunt 29 #C3: the picture size is also set when OBS's canvas isn't 1920×1080.
        // WHY (1 Dec 2026, bug hunt 29 lookback): that refused Set up OBS
        // for the canvas alone, where it used to finish. Only a quality asked
        // for refuses now; the canvas is left, and said so (CanvasLeftForVirtualCamera).
        // WHY (1 Dec 2026, bug hunt 32 C4): a quality OBS already had was
        // refused and sent all the same. Go live puts the quality in again on
        // any night it measures the upload, so a club that keeps the Virtual
        // Camera or another output on was stopped by Go live every race
        // night, though OBS was already at that quality and nothing needed
        // changing. Only a picture that has to change is refused or sent now.
        if (inputs.ObsVirtualCamera && inputs.Quality is { } asked && !HasQuality(inputs, asked))
        {
            return Refused(VirtualCameraOn);
        }

        if (string.IsNullOrWhiteSpace(inputs.OverlayUrl))
        {
            return Refused("HeatCaller doesn't have the overlay's address yet. Turn on the phone pages server first.");
        }

        var steps = new List<ObsStep>();
        var current = string.Equals(inputs.CurrentCollection, Collection, StringComparison.Ordinal);
        var scenes = inputs.Scenes;
        var items = inputs.SceneItems;
        var existingInputs = inputs.Inputs;
        var fresh = false;

        if (!current)
        {
            if (inputs.Collections.Contains(Collection))
            {
                // Already made on an earlier run: switch to it, then look at
                // what it has before planning the rest.
                steps.Add(new ObsStep("SetCurrentSceneCollection", new { sceneCollectionName = Collection },
                    "Switch OBS to the HeatCaller scene collection"));
                return new ObsSetupPlan(steps, null, LookAgainAfterFirstStep: true);
            }

            steps.Add(new ObsStep("CreateSceneCollection", new { sceneCollectionName = Collection },
                "Make a HeatCaller scene collection (your own scenes stay as they are)"));

            // A new collection starts with one empty scene called "Scene".
            fresh = true;
            scenes = ["Scene"];
            items = new Dictionary<string, IReadOnlyList<string>> { ["Scene"] = [] };
            existingInputs = [];
        }

        foreach (var scene in AllScenes.Where(s => !scenes.Contains(s)))
        {
            steps.Add(new ObsStep("CreateScene", new { sceneName = scene }, $"Make the {scene} scene", AlreadyThereIsFine: true));
        }

        bool Has(string scene, string source) => items.TryGetValue(scene, out var list) && list.Contains(source);

        // The camera goes in before the overlay, so the overlay draws on top.
        var cameraSettings = inputs.CameraDeviceId is { Length: > 0 } device
            ? new Dictionary<string, object?> { ["video_device_id"] = device }
            : new Dictionary<string, object?>();
        AddSource(steps, existingInputs, Has, CameraInput, "dshow_input", cameraSettings, CameraScenes, "the camera",
            updateExisting: cameraSettings.Count > 0);

        var overlaySettings = new Dictionary<string, object?>
        {
            ["url"] = inputs.OverlayUrl.Trim(),
            ["width"] = 1920,
            ["height"] = 1080,
            ["fps_custom"] = true,
            ["fps"] = 60,
            // Kept running while hidden, so it's ready the moment its scene shows.
            ["shutdown"] = false,
        };
        AddSource(steps, existingInputs, Has, OverlayInput, "browser_source", overlaySettings, RaceScenes, "the overlay", updateExisting: true);

        if (inputs.TopTailUrl is { Length: > 0 } card)
        {
            var cardSettings = new Dictionary<string, object?>
            {
                ["url"] = card.Trim(),
                ["width"] = 1920,
                ["height"] = 1080,
                ["shutdown"] = false,
                // WHY (1 Dec 2026, bug hunt 30 O2): one card is in all three
                // scenes, and it could not tell Be right back from Starting
                // soon or That's it for tonight, so it never said "be right
                // back". OBS's "Read access to user information" (2) lets the
                // page ask which scene is on. Nothing more: it can't change OBS.
                ["webpage_control_level"] = 2,
            };
            AddSource(steps, existingInputs, Has, CardInput, "browser_source", cardSettings, TopTailScenes, "the opening and closing card", updateExisting: true);
        }

        if (inputs.StreamAudioUrl is { Length: > 0 } audioUrl)
        {
            // WHY (28 Nov 2026, stream setup plan S9.1-S9.3): OBS took
            // Desktop Audio and Mic/Aux, so the stream carried every Windows
            // ding and the laptop's mic heard the PA again a moment late (an
            // echo). Capturing HeatCaller's own program sound was tried in the
            // plan, but that hears the room's outputs, music not safe to
            // stream included, with no limiter. So OBS plays HeatCaller's
            // stream mix (an endless 44.1 kHz WAV from the laptop's web
            // server) as a Media Source in every scene, on the same PC and a
            // second PC alike, and the two are muted inside this collection only.
            var soundSettings = new Dictionary<string, object?>
            {
                ["is_local_file"] = false,
                ["input"] = audioUrl.Trim(),
                ["restart_on_activate"] = false,
                ["close_when_inactive"] = false,
            };

            var soundExists = existingInputs.Contains(SoundInput);
            AddSource(steps, existingInputs, Has, SoundInput, "ffmpeg_source", soundSettings, AllScenes, "HeatCaller's sound", updateExisting: true);

            if (!soundExists)
            {
                // Never played into the laptop's own speakers as well.
                steps.Add(new ObsStep("SetInputAudioMonitorType", new { inputName = SoundInput, monitorType = "OBS_MONITORING_TYPE_NONE" },
                    "Keep HeatCaller's sound off this PC's speakers", Optional: true));
            }

            foreach (var name in inputs.AudioToMute.Where(n => n.Length > 0).Distinct())
            {
                steps.Add(new ObsStep("SetInputMute", new { inputName = name, inputMuted = true },
                    $"Mute {name} in the HeatCaller scenes", Optional: true));
            }
        }

        if (inputs.Quality is { } quality)
        {
            AddQualitySteps(steps, inputs, quality, quiet: false, simpleKbps: null);
        }
        else if (CanvasNeedsSetting(inputs.Canvas) || (inputs.Output is { } shown && OutputToSet(shown) is not null))
        {
            // WHY (1 Dec 2026, bug hunt 29 #C3): the canvas was only set to
            // 1920×1080 with a quality known, so with the upload check failed
            // a canvas of, say, 2560×1440 was left: the overlay and the cards
            // (made 1920×1080) stopped short of the edges. The canvas is set
            // now whenever it isn't 1920×1080; the output size is left as it
            // is unless it is bigger than the canvas (OBS would blow the
            // picture up to send it).
            var video = new Dictionary<string, object?> { ["baseWidth"] = CanvasWidth, ["baseHeight"] = CanvasHeight };
            var words = $"Set OBS's picture size to {CanvasWidth}×{CanvasHeight}";

            // Bug hunt 31 C3: an output of another shape is set too (OutputToSet).
            var sendAt = inputs.Output is { } output ? OutputToSet(output) : (CanvasWidth, CanvasHeight);
            if (sendAt is { } send)
            {
                video["outputWidth"] = send.Width;
                video["outputHeight"] = send.Height;

                if (send != (CanvasWidth, CanvasHeight))
                {
                    words += $", sent at {send.Width}×{send.Height}";
                }
            }

            // WHY (1 Dec 2026, bug hunt 29 lookback): this step wasn't
            // optional, so OBS refusing it (an output running: the Replay
            // Buffer, an NDI output) stopped Set up OBS where it used to
            // finish, and Go live kept running a Set up OBS that couldn't.
            // The canvas is a nicety with no quality asked for: Set up OBS
            // carries on, and says the picture size wasn't changed
            // (ObsSetupReport.Words). With the Virtual Camera on, it isn't
            // asked for at all, and the words say why.
            if (inputs.ObsVirtualCamera)
            {
                steps.Add(new ObsStep(ObsStep.Manual, null, CanvasNeedsSetting(inputs.Canvas)
                    ? CanvasLeftForVirtualCamera(inputs.Canvas!.Value)
                    : OutputLeftForVirtualCamera(inputs.Output!.Value)));
            }
            else
            {
                steps.Add(new ObsStep("SetVideoSettings", video, words, Optional: true));
            }
        }

        // WHY (28 Nov 2026, stream setup plan S3.5): OBS gives up on a dropped
        // connection unless Automatically reconnect is on.
        steps.Add(new ObsStep("SetProfileParameter", Parameter("Output", "Reconnect", "true"), "Turn on OBS's Automatically reconnect"));

        if (fresh || (scenes.Contains("Scene") && items.TryGetValue("Scene", out var leftover) && leftover.Count == 0))
        {
            steps.Add(new ObsStep("RemoveScene", new { sceneName = "Scene" }, "Remove the empty scene OBS made", Optional: true));
        }

        // Go live opens on Starting soon (S11.3).
        steps.Add(new ObsStep("SetCurrentProgramScene", new { sceneName = StartingSoon }, $"Show {StartingSoon}"));

        return new ObsSetupPlan(steps, null, LookAgainAfterFirstStep: fresh);
    }

    private static ObsSetupPlan Refused(string words) => new([], words, false);

    /// <summary>
    /// Whether OBS's picture is already at <paramref name="quality"/>: a
    /// 1920×1080 canvas, sent at the quality's size and frame rate. Never
    /// when OBS didn't say (bug hunt 32 C4). Pure.
    /// </summary>
    public static bool HasQuality(ObsSetupInputs inputs, StreamQualityChoice quality) =>
        CanvasIsReady(inputs.Canvas)
        && inputs.Output == (quality.Width, quality.Height)
        && inputs.Fps == quality.Fps;

    /// <summary>
    /// The steps that put a quality into OBS: the picture, unless OBS has it
    /// already (bug hunt 32 C4), and the bitrate. Set up OBS (not
    /// <paramref name="quiet"/>) always gives the bitrate; Go live's quiet
    /// run only when OBS's Simple-mode bitrate (<paramref name="simpleKbps"/>)
    /// differs. In Advanced mode the bitrate to set by hand is always given.
    /// The 720p30 choices differ only by bitrate.
    /// </summary>
    private static void AddQualitySteps(List<ObsStep> steps, ObsSetupInputs inputs, StreamQualityChoice quality, bool quiet, int? simpleKbps)
    {
        var picture = HasQuality(inputs, quality);

        if (!picture)
        {
            steps.Add(new ObsStep("SetVideoSettings", new
            {
                baseWidth = 1920,
                baseHeight = 1080,
                outputWidth = quality.Width,
                outputHeight = quality.Height,
                fpsNumerator = quality.Fps,
                fpsDenominator = 1,
            }, $"Set the picture to {quality.Name}"));
        }

        if (inputs.OutputMode == ObsOutputMode.Simple)
        {
            if (!quiet || simpleKbps != quality.VideoKbps)
            {
                steps.Add(new ObsStep("SetProfileParameter", Parameter("SimpleOutput", "VBitrate", quality.VideoKbps.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    $"Set the video bitrate to {quality.VideoKbps} Kbps"));
            }
        }
        else
        {
            // WHY (1 Dec 2026, bug hunt 32 lookback CL1): Go live's quiet run
            // gave this line only when the picture changed. HeatCaller can't
            // read OBS's Advanced-mode bitrate, and the 720p30 choices differ
            // only by bitrate, so a slower upload tonight (720p30 at 2000 Kbps
            // after 3000 Kbps last time) changed nothing, said nothing, and OBS
            // kept sending the old, higher bitrate. Always say it here.
            // Advanced mode keeps the bitrate and keyframe interval in the
            // encoder's own settings (streamEncoder.json), which obs-websocket
            // can't reach (S0.7a).
            steps.Add(new ObsStep(ObsStep.Manual, null,
                $"OBS is in Advanced output mode, so set these yourself in Settings → Output → Streaming: Bitrate {quality.VideoKbps} Kbps, Keyframe Interval {quality.KeyframeSeconds} s."));
        }
    }

    /// <summary>
    /// GO LIVE'S NIGHTLY QUALITY (bug hunt 32 C3): only the quality goes in,
    /// on an OBS that is set up already, and only what OBS doesn't have yet;
    /// an empty plan when OBS has it all. Pure.
    /// </summary>
    /// <param name="simpleKbps">OBS's Simple-mode bitrate, or null when it wasn't read.</param>
    public static ObsSetupPlan QualityOnly(ObsSetupInputs inputs, StreamQualityChoice quality, int? simpleKbps)
    {
        if (inputs.ObsStreaming || inputs.HeatCallerStreaming)
        {
            return Refused("Stop the stream first.");
        }

        if (inputs.ObsRecording)
        {
            return Refused("Stop OBS's recording first.");
        }

        if (inputs.ObsVirtualCamera && !HasQuality(inputs, quality))
        {
            return Refused(VirtualCameraOn);
        }

        var steps = new List<ObsStep>();
        AddQualitySteps(steps, inputs, quality, quiet: true, simpleKbps);
        return new ObsSetupPlan(steps, null, LookAgainAfterFirstStep: false);
    }

    private static object Parameter(string category, string name, string value) =>
        new { parameterCategory = category, parameterName = name, parameterValue = value };

    /// <summary>One source: made in the first scene that needs it, then added to the rest; or its settings brought up to date when it's there already.</summary>
    private static void AddSource(
        List<ObsStep> steps,
        IReadOnlyList<string> existingInputs,
        Func<string, string, bool> has,
        string name,
        string kind,
        Dictionary<string, object?> settings,
        IReadOnlyList<string> inScenes,
        string what,
        bool updateExisting)
    {
        var exists = existingInputs.Contains(name);
        var missing = inScenes.Where(scene => !has(scene, name)).ToList();

        if (!exists)
        {
            var first = missing.Count > 0 ? missing[0] : inScenes[0];
            steps.Add(new ObsStep("CreateInput", new
            {
                sceneName = first,
                inputName = name,
                inputKind = kind,
                inputSettings = settings,
                sceneItemEnabled = true,
            }, $"Add {what} to {first}"));
            missing.Remove(first);
        }
        else if (updateExisting)
        {
            steps.Add(new ObsStep("SetInputSettings", new { inputName = name, inputSettings = settings, overlay = true }, $"Bring {what} up to date"));
        }

        foreach (var scene in missing)
        {
            steps.Add(new ObsStep("CreateSceneItem", new { sceneName = scene, sourceName = name, sceneItemEnabled = true }, $"Add {what} to {scene}"));
        }
    }

    /// <summary>
    /// The stream mix's address for a laptop base URL ("http://localhost:8080"
    /// on this PC, "http://192.168.1.142:8080" for a second PC).
    /// </summary>
    public static string StreamAudioUrlFor(string laptopBaseUrl) =>
        laptopBaseUrl.Trim().TrimEnd('/') + StreamAudioPath;
}

/// <summary>A camera OBS can see: its name, its video_device_id, and whether it's free to use.</summary>
public sealed record ObsCamera(string Name, string DeviceId, bool Enabled);

/// <summary>How HeatCaller's camera source stands against OBS's camera list (bug hunt 26 #4; ObsSetup.CameraStateOf).</summary>
public enum ObsCameraState
{
    /// <summary>The camera source isn't there, or OBS didn't answer. Says nothing either way.</summary>
    NotKnown,

    /// <summary>The source names no camera at all (the 29 Nov 2026 black picture).</summary>
    NoDevice,

    /// <summary>The source names a camera OBS lists and can use.</summary>
    Listed,

    /// <summary>OBS's list was read, and the camera the source names isn't in it, or is in it greyed out: unplugged, or another PC. (The same camera in another USB socket is found by its name and is Listed: ObsSetup.ListedCamera.)</summary>
    NotListed,

    /// <summary>The source names a camera, but OBS's list was not read this time. NOT the same as NotListed: nothing is known against the camera.</summary>
    ListNotRead,
}

/// <summary>What ObsSetup.CameraStateAsync read: the state, the device the source names (null: not known), and OBS's list (null: not read).</summary>
public sealed record ObsCameraLook(ObsCameraState State, string? Device, IReadOnlyList<ObsCamera>? Cameras);

/// <summary>What one OBS action came to, in words, with OBS's file path when it gave one.</summary>
public sealed record ObsResult(bool Done, string Words, string? Path = null);

/// <summary>One step of setting OBS up, and how it went.</summary>
public sealed record ObsStepResult(ObsStep Step, bool Done, string Words);

/// <summary>How setting OBS up went.</summary>
public sealed record ObsSetupReport(bool Done, string? Refusal, IReadOnlyList<ObsStepResult> Steps)
{
    /// <summary>
    /// The scenes OBS's HeatCaller collection has once a run is done: what it
    /// had, and HeatCaller's own (bug hunt 32 C2). Empty when it didn't finish.
    /// </summary>
    public IReadOnlyList<string> Scenes { get; init; } = [];

    /// <summary>One line for the Stream page.</summary>
    public string Words => Refusal
        ?? (Done
            // Bug hunt 29 lookback: a picture size OBS refused is said too, not left out of "set up".
            ? string.Join(" ", new[] { "OBS is set up for HeatCaller." }.Concat(Steps
                .Where(s => s.Step.RequestType == ObsStep.Manual || (s.Step.RequestType == "SetVideoSettings" && !s.Done))
                .Select(s => s.Words)))
            : Steps.LastOrDefault(s => !s.Done && !s.Step.Optional)?.Words ?? "OBS isn't set up yet.");
}

/// <summary>
/// HEATCALLER SETS UP OBS (28 Nov 2026, stream setup plan S3, S5.2, S11.1,
/// S11.2). Runs ObsSetupPlan's steps through the OBS link one at a time and
/// says how each went, plus the small actions the Stream page needs: the
/// camera list, the overlay address following the laptop, recording, the
/// stream key on this laptop only, and starting and stopping the stream.
/// Never sends anything the director didn't ask for; the Stream page asks
/// first ("Set up OBS for HeatCaller? ...").
/// </summary>
public static class ObsSetup
{
    private static readonly TimeSpan StepWait = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan CollectionWait = TimeSpan.FromSeconds(30);

    /// <summary>OBS's request status for "not ready yet", just after a collection switch.</summary>
    private const int NotReady = 207;

    /// <summary>The director's choices for setting OBS up.</summary>
    public sealed record Choices(
        bool SamePc,
        string OverlayUrl,
        string? CameraDeviceId,
        bool HeatCallerStreaming,
        StreamQualityChoice? Quality,
        string? StreamAudioUrl,
        string? TopTailUrl = null);

    /// <summary>Reads what OBS has now (Gets only) and puts it with the choices. Null when OBS doesn't answer.</summary>
    public static async Task<ObsSetupInputs?> LookAsync(IObsRequests obs, Choices choices, CancellationToken token)
    {
        var stream = await obs.RequestAsync("GetStreamStatus", null, StepWait, token);
        var record = await obs.RequestAsync("GetRecordStatus", null, StepWait, token);
        var collections = await obs.RequestAsync("GetSceneCollectionList", null, StepWait, token);

        if (!ObsJson.Succeeded(stream) || !ObsJson.Succeeded(collections))
        {
            return null;
        }

        var special = await obs.RequestAsync("GetSpecialInputs", null, StepWait, token);

        // Bug hunt 26 #24: a Get. An OBS that doesn't answer it reads as "off".
        var virtualCamera = await obs.RequestAsync("GetVirtualCamStatus", null, StepWait, token);
        var mode =await obs.RequestAsync("GetProfileParameter", new { parameterCategory = "Output", parameterName = "Mode" }, StepWait, token);
        var current = ObsJson.Text(ObsJson.Data(collections), "currentSceneCollectionName");

        // Bug hunt 29 #C3: a Get. An OBS that doesn't answer it leaves the canvas alone, as before.
        var video = ObsJson.Data(await obs.RequestAsync("GetVideoSettings", null, StepWait, token));

        var inputs = new ObsSetupInputs
        {
            SamePc = choices.SamePc,
            OverlayUrl = choices.OverlayUrl,
            CameraDeviceId = choices.CameraDeviceId,
            HeatCallerStreaming = choices.HeatCallerStreaming,
            Quality = choices.Quality,
            TopTailUrl = choices.TopTailUrl,
            StreamAudioUrl = choices.StreamAudioUrl,
            ObsStreaming = Active(stream),
            ObsRecording = Active(record),
            ObsVirtualCamera = Active(virtualCamera),
            Canvas = SizeOf(video, "baseWidth", "baseHeight"),
            Output = SizeOf(video, "outputWidth", "outputHeight"),
            Fps = FpsOf(video),
            OutputMode = string.Equals(ObsJson.Text(ObsJson.Data(mode), "parameterValue"), "Advanced", StringComparison.OrdinalIgnoreCase)
                ? ObsOutputMode.Advanced
                : ObsOutputMode.Simple,
            CurrentCollection = current,
            Collections = Strings(ObsJson.Data(collections), "sceneCollections", null),
            AudioToMute = SpecialAudio(ObsJson.Data(special)),
        };

        if (current != ObsSetupPlan.Collection)
        {
            return inputs;
        }

        var scenes = Strings(ObsJson.Data(await obs.RequestAsync("GetSceneList", null, StepWait, token)), "scenes", "sceneName");
        var all = Strings(ObsJson.Data(await obs.RequestAsync("GetInputList", null, StepWait, token)), "inputs", "inputName");
        var items = new Dictionary<string, IReadOnlyList<string>>();

        foreach (var scene in scenes.Where(s => ObsSetupPlan.AllScenes.Contains(s) || s == "Scene"))
        {
            items[scene] = Strings(ObsJson.Data(await obs.RequestAsync("GetSceneItemList", new { sceneName = scene }, StepWait, token)), "sceneItems", "sourceName");
        }

        return inputs with { Scenes = scenes, Inputs = all, SceneItems = items };
    }

    /// <summary>Sets OBS up: looks, plans, and runs each step, saying how each went. Stops at the first step that fails and matters.</summary>
    public static async Task<ObsSetupReport> RunAsync(IObsRequests obs, Choices choices, IProgress<ObsStepResult>? progress, CancellationToken token)
    {
        if (await LookAsync(obs, choices, token) is not { } inputs)
        {
            return new ObsSetupReport(false, "OBS didn't answer. Is the OBS link connected?", []);
        }

        var plan = ObsSetupPlan.Build(inputs);

        if (plan.Refusal is { } refusal)
        {
            return new ObsSetupReport(false, refusal, []);
        }

        var results = new List<ObsStepResult>();

        // What OBS held when the steps that run below were planned (bug hunt 26 #2, lookback).
        var planned = inputs;

        if (plan.LookAgainAfterFirstStep)
        {
            var switched = await RunStepAsync(obs, plan.Steps[0], CollectionWait, token);
            results.Add(switched);
            progress?.Report(switched);

            if (!switched.Done)
            {
                return new ObsSetupReport(false, null, results);
            }

            // OBS may still be loading the collection: look until it says so.
            ObsSetupInputs? after = null;

            for (var tries = 0; tries < 10; tries++)
            {
                after = await LookAsync(obs, choices, token);

                if (after?.CurrentCollection == ObsSetupPlan.Collection)
                {
                    break;
                }

                await Task.Delay(500, token);
            }

            if (after is null || after.CurrentCollection != ObsSetupPlan.Collection)
            {
                return new ObsSetupReport(false, "OBS didn't switch to the HeatCaller scene collection.", results);
            }

            plan = ObsSetupPlan.Build(after);
            planned = after;

            if (plan.Refusal is { } late)
            {
                return new ObsSetupReport(false, late, results);
            }
        }

        foreach (var step in plan.Steps)
        {
            var result = await RunStepAsync(obs, step, StepWait, token);
            results.Add(result);
            progress?.Report(result);

            if (!result.Done && !step.Optional && step.RequestType != ObsStep.Manual)
            {
                return new ObsSetupReport(false, null, results);
            }
        }

        if (await CameraToTheBackAsync(obs, ObsSetupPlan.StartingSoon, token) is { } back)
        {
            results.Add(back);
            progress?.Report(back);
        }

        // WHY (30 Nov 2026, bug hunt 26 #2, lookback): only Starting soon
        // was done. A camera this run put back into a race scene that
        // already held the overlay went on top of it and hid the graphics.
        // Every other scene the camera was added to, behind what was there.
        foreach (var scene in ObsSetupPlan.CameraGoesBehindIn(planned).Where(s => s != ObsSetupPlan.StartingSoon))
        {
            if (await CameraToTheBackAsync(obs, scene, token) is { } behind)
            {
                results.Add(behind);
                progress?.Report(behind);
            }
        }

        // Bug hunt 29 #C3: the camera, the overlay and the card fill the picture, not sit small in a corner.
        // Bug hunt 29 lookback: only on a canvas that is 1920×1080 now (ObsSetupPlan.FillsThePictureAfter).
        foreach (var scene in ObsSetupPlan.FillsThePictureAfter(planned.Canvas, results) ? ObsSetupPlan.AllScenes : Array.Empty<string>())
        {
            foreach (var filled in await FillThePictureAsync(obs, scene, token))
            {
                results.Add(filled);
                progress?.Report(filled);
            }
        }

        // Bug hunt 32 C2: the scenes scene switching can name from now on;
        // not OBS's empty "Scene" once this run removed it.
        var removedEmpty = results.Any(r => r.Done && r.Step.RequestType == "RemoveScene");
        return new ObsSetupReport(true, null, results)
        {
            Scenes = [.. planned.Scenes.Where(s => !(removedEmpty && s == "Scene")).Union(ObsSetupPlan.AllScenes, StringComparer.Ordinal)],
        };
    }

    /// <summary>
    /// Go live's nightly quality (bug hunt 32 C3): puts only the quality into
    /// an OBS that is set up already, and only what OBS doesn't have yet
    /// (ObsSetupPlan.QualityOnly). Nothing else in OBS is touched: not the
    /// mutes, not the scenes, not the scene switching.
    /// </summary>
    public static async Task<ObsSetupReport> PutQualityAsync(IObsRequests obs, StreamQualityChoice quality, CancellationToken token)
    {
        var stream = await obs.RequestAsync("GetStreamStatus", null, StepWait, token);

        if (!ObsJson.Succeeded(stream))
        {
            return new ObsSetupReport(false, "OBS didn't answer. Is the OBS link connected?", []);
        }

        var record = await obs.RequestAsync("GetRecordStatus", null, StepWait, token);
        var virtualCamera = await obs.RequestAsync("GetVirtualCamStatus", null, StepWait, token);
        var mode = await obs.RequestAsync("GetProfileParameter", new { parameterCategory = "Output", parameterName = "Mode" }, StepWait, token);
        var video = ObsJson.Data(await obs.RequestAsync("GetVideoSettings", null, StepWait, token));
        var outputMode = string.Equals(ObsJson.Text(ObsJson.Data(mode), "parameterValue"), "Advanced", StringComparison.OrdinalIgnoreCase)
            ? ObsOutputMode.Advanced
            : ObsOutputMode.Simple;
        int? kbps = null;

        if (outputMode == ObsOutputMode.Simple)
        {
            var bitrate = await obs.RequestAsync("GetProfileParameter", new { parameterCategory = "SimpleOutput", parameterName = "VBitrate" }, StepWait, token);
            kbps = int.TryParse(ObsJson.Text(ObsJson.Data(bitrate), "parameterValue"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var k) ? k : null;
        }

        var inputs = new ObsSetupInputs
        {
            Quality = quality,
            ObsStreaming = Active(stream),
            ObsRecording = Active(record),
            ObsVirtualCamera = Active(virtualCamera),
            Canvas = SizeOf(video, "baseWidth", "baseHeight"),
            Output = SizeOf(video, "outputWidth", "outputHeight"),
            Fps = FpsOf(video),
            OutputMode = outputMode,
        };

        var plan = ObsSetupPlan.QualityOnly(inputs, quality, kbps);

        if (plan.Refusal is { } refusal)
        {
            return new ObsSetupReport(false, refusal, []);
        }

        var results = new List<ObsStepResult>();

        foreach (var step in plan.Steps)
        {
            var result = await RunStepAsync(obs, step, StepWait, token);
            results.Add(result);

            if (!result.Done && !step.Optional && step.RequestType != ObsStep.Manual)
            {
                return new ObsSetupReport(false, null, results);
            }
        }

        return new ObsSetupReport(true, null, results);
    }

    /// <summary>
    /// Sizes HeatCaller's camera, overlay and card in <paramref name="scene"/>
    /// to fill the picture where each sits as OBS put it
    /// (ObsSetupPlan.NeedsSizing), from one GetSceneItemList (which gives
    /// each item's id and where it sits). Nothing when OBS didn't say, or
    /// nothing needs it; never stops Set up OBS (bug hunt 29 #C3).
    /// </summary>
    public static async Task<IReadOnlyList<ObsStepResult>> FillThePictureAsync(IObsRequests obs, string scene, CancellationToken token)
    {
        var fills = ObsSetupPlan.FillsThePicture.Where(f => f.Scenes.Contains(scene)).Select(f => f.Source).ToList();

        if (fills.Count == 0)
        {
            return [];
        }

        var list = await obs.RequestAsync("GetSceneItemList", new { sceneName = scene }, StepWait, token);

        if (!ObsJson.Succeeded(list)
            || ObsJson.Data(list) is not { ValueKind: JsonValueKind.Object } data
            || !data.TryGetProperty("sceneItems", out var items)
            || items.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var done = new List<ObsStepResult>();

        foreach (var item in items.EnumerateArray())
        {
            var source = ObsJson.Text(item, "sourceName");

            if (!fills.Contains(source) || !item.TryGetProperty("sceneItemId", out var id) || id.ValueKind != JsonValueKind.Number)
            {
                continue;
            }

            // obs-websocket's protocol doc doesn't list a scene item's fields, so
            // an item without its transform is asked for it (GetSceneItemTransform).
            // Not tried against a real OBS (1 Dec 2026).
            if (!item.TryGetProperty("sceneItemTransform", out var t) || t.ValueKind != JsonValueKind.Object)
            {
                var asked = await obs.RequestAsync("GetSceneItemTransform", new { sceneName = scene, sceneItemId = id.GetInt32() }, StepWait, token);

                if (!ObsJson.Succeeded(asked)
                    || ObsJson.Data(asked) is not { ValueKind: JsonValueKind.Object } answered
                    || !answered.TryGetProperty("sceneItemTransform", out t) || t.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }
            }

            var placed = new ObsSetupPlan.Placement(Number(t, "positionX"), Number(t, "positionY"), Number(t, "scaleX"), Number(t, "scaleY"),
                Number(t, "rotation"), ObsJson.Text(t, "boundsType"), Number(t, "sourceWidth"), Number(t, "sourceHeight"));

            if (!ObsSetupPlan.NeedsSizing(placed))
            {
                continue;
            }

            var what = source == ObsSetupPlan.CameraInput ? "the camera" : source == ObsSetupPlan.OverlayInput ? "the graphics" : "the card";
            var step = new ObsStep("SetSceneItemTransform", new { sceneName = scene, sceneItemId = id.GetInt32(), sceneItemTransform = ObsSetupPlan.FillTransform },
                $"Make {what} fill the picture in {scene}", Optional: true);
            done.Add(await RunStepAsync(obs, step, StepWait, token));
        }

        return done;
    }

    /// <summary>
    /// Go live on an OBS that is set up already: HeatCaller's camera,
    /// overlay and card fill the picture in every scene, as Set up OBS does
    /// it (FillThePictureAsync) - but only on a canvas OBS says is 1920×1080
    /// now (ObsSetupPlan.CanvasIsReady). Nothing when it isn't, or OBS
    /// didn't say; never stops Go live.
    /// </summary>
    /// <remarks>
    /// WHY (1 Dec 2026, bug hunt 30 C4): the fill came only with a whole Set
    /// up OBS, and Go live skips that on a collection that is whole. A club
    /// set up before the fill went in kept its small camera in a corner
    /// night after night with a green light, unless someone pressed Set up
    /// OBS by hand. A canvas of another size still needs Set up OBS pressed.
    /// </remarks>
    public static async Task<IReadOnlyList<ObsStepResult>> FitThePictureAsync(IObsRequests obs, CancellationToken token)
    {
        var video = ObsJson.Data(await obs.RequestAsync("GetVideoSettings", null, StepWait, token));

        if (!ObsSetupPlan.CanvasIsReady(SizeOf(video, "baseWidth", "baseHeight")))
        {
            return [];
        }

        var done = new List<ObsStepResult>();

        foreach (var scene in ObsSetupPlan.AllScenes)
        {
            done.AddRange(await FillThePictureAsync(obs, scene, token));
        }

        return done;
    }

    /// <summary>
    /// The camera to the back of <paramref name="scene"/>, so the card draws
    /// over it (29 Nov 2026): a scene set up before had the card already, and
    /// a source added after goes on top. Null when the camera isn't in it;
    /// never stops Set up OBS.
    /// </summary>
    public static async Task<ObsStepResult?> CameraToTheBackAsync(IObsRequests obs, string scene, CancellationToken token)
    {
        var found = await obs.RequestAsync("GetSceneItemId", new { sceneName = scene, sourceName = ObsSetupPlan.CameraInput }, StepWait, token);

        if (!ObsJson.Succeeded(found)
            || found is not { } answer
            || !answer.TryGetProperty("responseData", out var data)
            || !data.TryGetProperty("sceneItemId", out var id)
            || id.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        // Bug hunt 26 #2, lookback: a race scene has the graphics over the camera, not the card.
        var over = ObsSetupPlan.RaceScenes.Contains(scene) ? "graphics" : "card";
        var step = new ObsStep("SetSceneItemIndex", new { sceneName = scene, sceneItemId = id.GetInt32(), sceneItemIndex = 0 },
            $"Put the camera behind the {over} in {scene}", Optional: true);
        return await RunStepAsync(obs, step, StepWait, token);
    }

    /// <summary>One step, tried again a few times while OBS says it isn't ready.</summary>
    public static async Task<ObsStepResult> RunStepAsync(IObsRequests obs, ObsStep step, TimeSpan wait, CancellationToken token)
    {
        if (step.RequestType == ObsStep.Manual)
        {
            return new ObsStepResult(step, false, step.Words);
        }

        JsonElement? answer = null;

        for (var tries = 0; tries < 5; tries++)
        {
            answer = await obs.RequestAsync(step.RequestType, step.Data, wait, token);

            if (ObsJson.Code(answer) != NotReady)
            {
                break;
            }

            await Task.Delay(500, token);
        }

        if (ObsJson.Succeeded(answer) || (step.AlreadyThereIsFine && ObsJson.Code(answer) == ObsSetupPlan.AlreadyExists))
        {
            return new ObsStepResult(step, true, step.Words + ": done.");
        }

        // WHY (30 Nov 2026, bug hunt 26 #24): OBS refuses a new picture size
        // while any of its outputs is running, and says only "an output is
        // running". The Virtual Camera is refused before anything starts
        // (ObsSetupPlan.Build); this is for one the look couldn't see, or
        // one started while Set up OBS ran. The step still fails and Set up
        // OBS still stops, so it never says "OBS is set up" with the quality
        // not applied; it now says what to stop.
        if (step.RequestType == "SetVideoSettings" && ObsJson.Code(answer) == ObsSetupPlan.OutputRunning)
        {
            return new ObsStepResult(step, false, $"{step.Words} didn't work. {ObsSetupPlan.SomethingStillRunning}");
        }

        return new ObsStepResult(step, false, Failed(step.Words, answer));
    }

    /// <summary>"Add the camera to Racing didn't work: OBS said ...", or that OBS didn't answer.</summary>
    public static string Failed(string words, JsonElement? answer) =>
        answer is null
            ? $"{words} didn't work: OBS didn't answer."
            : ObsJson.Comment(answer) is { Length: > 0 } said
                ? $"{words} didn't work. OBS said: {said}"
                : $"{words} didn't work.";

    /// <summary>
    /// The cameras OBS can see (S3.1: picked from a list, not typed), from a
    /// camera source's video_device_id list: HeatCaller's own, or else any
    /// camera source in OBS's current collection. Empty when there's none.
    /// </summary>
    public static async Task<IReadOnlyList<ObsCamera>> CamerasAsync(IObsRequests obs, CancellationToken token) =>
        await CameraListAsync(obs, token) ?? [];

    /// <summary>
    /// The cameras OBS can see, or NULL when the list was not read: OBS
    /// didn't answer, there is no camera source to ask, or the answer had no
    /// list in it. An empty list means OBS answered and sees no camera.
    /// WHY (30 Nov 2026, bug hunt 26 #4): CamerasAsync gives an empty list
    /// for both, and "this camera isn't in the list" can only be said when
    /// there was a list. An unanswered request must never unpick a good camera.
    /// </summary>
    public static async Task<IReadOnlyList<ObsCamera>?> CameraListAsync(IObsRequests obs, CancellationToken token)
    {
        var name = ObsSetupPlan.CameraInput;
        var all = await obs.RequestAsync("GetInputList", new { inputKind = "dshow_input" }, StepWait, token);

        if (!ObsJson.Succeeded(all))
        {
            return null;
        }

        var cameras = Strings(ObsJson.Data(all), "inputs", "inputName");

        if (!cameras.Contains(name))
        {
            if (cameras.Count == 0)
            {
                return null;
            }

            name = cameras[0];
        }

        var list = await obs.RequestAsync("GetInputPropertiesListPropertyItems", new { inputName = name, propertyName = "video_device_id" }, StepWait, token);

        return ObsJson.Succeeded(list)
            && ObsJson.Data(list) is { ValueKind: JsonValueKind.Object } data
            && data.TryGetProperty("propertyItems", out var items) && items.ValueKind == JsonValueKind.Array
            ? Cameras(data)
            : null;
    }

    /// <summary>
    /// HOW HEATCALLER'S CAMERA SOURCE STANDS (30 Nov 2026, bug hunt 26 #4).
    /// Pure: from the device the source names (CameraSourceDeviceAsync) and
    /// OBS's camera list (CameraListAsync, null when it wasn't read).
    ///
    /// WHY: any device id at all counted as "has a camera". A camera picked
    /// on an earlier night and since unplugged, moved to another USB port,
    /// or left behind when OBS moved PCs kept the Camera and OBS light green
    /// and let Go live through, and viewers saw the graphics on black. OBS
    /// lists such a camera as not there, or lists it greyed out. This does
    /// not look at the camera's picture at all: what OBS's screenshot gives
    /// for a source with no camera behind it isn't known.
    /// </summary>
    /// <param name="sourceDevice">Null: the source isn't there or OBS didn't answer. Empty: the source names no camera.</param>
    /// <param name="cameras">OBS's list, or null when it was not read.</param>
    public static ObsCameraState CameraStateOf(string? sourceDevice, IReadOnlyList<ObsCamera>? cameras)
    {
        if (sourceDevice is null)
        {
            return ObsCameraState.NotKnown;
        }

        if (sourceDevice.Length == 0)
        {
            return ObsCameraState.NoDevice;
        }

        if (cameras is null)
        {
            return ObsCameraState.ListNotRead;
        }

        // WHY (30 Nov 2026, bug hunt 26, merged with the camera watch): this
        // matched the camera by its exact id only, while the 5-second watch
        // (CameraPluggedIn) also took the same camera under another id. A
        // camera moved to another USB socket read "no camera picked" here
        // over a picture the watch called plugged in and moving. Both now
        // ask the one rule, ListedCamera.
        return ListedCamera(sourceDevice, cameras) is not null ? ObsCameraState.Listed : ObsCameraState.NotListed;
    }

    /// <summary>
    /// Reads the camera source's device and OBS's camera list (three Gets)
    /// and says how the source stands (CameraStateOf). The list is only asked
    /// for when the source names a device or names none.
    /// </summary>
    public static async Task<ObsCameraLook> CameraStateAsync(IObsRequests obs, CancellationToken token)
    {
        var device = await CameraSourceDeviceAsync(obs, token);

        if (device is null)
        {
            return new ObsCameraLook(ObsCameraState.NotKnown, null, null);
        }

        var cameras = await CameraListAsync(obs, token);
        return new ObsCameraLook(CameraStateOf(device, cameras), device, cameras);
    }

    /// <summary>GetInputPropertiesListPropertyItems' propertyItems as cameras.</summary>
    public static IReadOnlyList<ObsCamera> Cameras(JsonElement responseData)
    {
        if (responseData.ValueKind != JsonValueKind.Object || !responseData.TryGetProperty("propertyItems", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return items.EnumerateArray()
            .Select(i => new ObsCamera(ObsJson.Text(i, "itemName"), ObsJson.Text(i, "itemValue"), !i.TryGetProperty("itemEnabled", out var e) || e.ValueKind != JsonValueKind.False))
            .Where(c => c.DeviceId.Length > 0)
            .ToList();
    }

    /// <summary>Points HeatCaller's camera source at <paramref name="deviceId"/>.</summary>
    public static async Task<ObsResult> SetCameraAsync(IObsRequests obs, string deviceId, CancellationToken token)
    {
        var answer = await obs.RequestAsync("SetInputSettings", new
        {
            inputName = ObsSetupPlan.CameraInput,
            inputSettings = new Dictionary<string, object?> { ["video_device_id"] = deviceId },
            overlay = true,
        }, StepWait, token);

        return ObsJson.Succeeded(answer) ? new ObsResult(true, "The camera is set.") : new ObsResult(false, Failed("Setting the camera", answer));
    }

    /// <summary>
    /// "Restart camera" (S11.1): the camera source off and on again, which
    /// wakes most USB cameras that have frozen.
    /// </summary>
    public static async Task<ObsResult> RestartCameraAsync(IObsRequests obs, CancellationToken token, TimeSpan? pause = null)
    {
        token.ThrowIfCancellationRequested();

        // WHY (30 Nov 2026, bug hunt 27 L11): a restart cut short between
        // "off" and "on" (HeatCaller closing, the link dropping, a timeout)
        // left active: false saved in the camera's settings, which can mean
        // a black camera after the next OBS start that Restart camera then
        // couldn't undo. Once "off" has been sent, "on" is always sent too,
        // and once more on its own short wait if the first "on" didn't land.
        JsonElement? off = null;
        JsonElement? on = null;
        var cut = false;

        try
        {
            off = await obs.RequestAsync("SetInputSettings", CameraActive(false), StepWait, token);
            await Task.Delay(pause ?? TimeSpan.FromSeconds(1), token);
            on = await obs.RequestAsync("SetInputSettings", CameraActive(true), StepWait, token);
        }
        catch (OperationCanceledException)
        {
            cut = true;
        }

        if (!ObsJson.Succeeded(on))
        {
            // Not the cancelled token: this one is only for putting the camera back on.
            using var last = new CancellationTokenSource(OnAgainWait);

            try
            {
                on = await obs.RequestAsync("SetInputSettings", CameraActive(true), OnAgainWait, last.Token);
            }
            catch (OperationCanceledException)
            {
                on = null;
            }
        }

        // WHY (30 Nov 2026, bug hunt 27 lookback): an "off" OBS refused (no
        // camera source by that name, say) also gets "on" refused, and that
        // was reported as "OBS may have the camera turned off" - wrong, as it
        // was never turned off, and OBS's own reason was lost. A refused
        // "off" (an answer that says no, not no answer) is said as itself.
        if (!cut && off is not null && !ObsJson.Succeeded(off) && !ObsJson.Succeeded(on))
        {
            return new ObsResult(false, Failed("Restarting the camera", off));
        }

        if (!ObsJson.Succeeded(on))
        {
            return new ObsResult(false, CameraMayBeOff);
        }

        token.ThrowIfCancellationRequested();

        return cut || ObsJson.Succeeded(off)
            ? new ObsResult(true, "The camera was restarted.")
            : new ObsResult(false, Failed("Restarting the camera", off));
    }

    /// <summary>How long the last try at putting the camera back on waits for OBS (bug hunt 27 L11).</summary>
    internal static readonly TimeSpan OnAgainWait = TimeSpan.FromSeconds(3);

    /// <summary>What Restart camera says when OBS never said the camera was back on (bug hunt 27 L11).</summary>
    internal const string CameraMayBeOff =
        "Restarting the camera didn't finish: OBS may have the camera turned off. Press Restart camera again, or turn the camera on in OBS.";

    private static object CameraActive(bool active) =>
        new { inputName = ObsSetupPlan.CameraInput, inputSettings = new { active }, overlay = true };

    /// <summary>
    /// The overlay's address follows the laptop (S3.3): when the laptop's
    /// network address changes, HeatCaller's overlay source gets the new one.
    /// WHY (28 Nov 2026, stream setup plan S3.3 / L5): at a different venue's
    /// Wi-Fi the overlay silently showed nothing.
    /// </summary>
    /// <param name="inputName">The overlay source, or (S3.3 look-back, 28 Nov 2026) the opening and closing card.</param>
    public static async Task<ObsResult> FollowOverlayAsync(IObsRequests obs, string overlayUrl, CancellationToken token, string inputName = ObsSetupPlan.OverlayInput)
    {
        var answer = await obs.RequestAsync("SetInputSettings", new
        {
            inputName,
            inputSettings = new Dictionary<string, object?> { ["url"] = overlayUrl.Trim() },
            overlay = true,
        }, StepWait, token);

        var what = inputName == ObsSetupPlan.CardInput ? "opening and closing card" : "overlay";

        return ObsJson.Succeeded(answer)
            ? new ObsResult(true, $"OBS's {what} has the laptop's new address.")
            : new ObsResult(false, Failed($"Updating the {what}'s address", answer));
    }

    /// <summary>Whether the overlay source needs the new address: only when it's really different.</summary>
    public static bool OverlayNeedsUpdate(string? obsHas, string wanted) =>
        !string.Equals((obsHas ?? string.Empty).Trim().TrimEnd('/'), wanted.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Starts OBS's recording (S11.2) and waits for OBS to say where it goes.
    /// WHY (28 Nov 2026, stream setup plan S11.2 / P7): a dropped upload or
    /// a rights claim left a night with no video and no way back.
    /// </summary>
    public static async Task<ObsResult> StartRecordAsync(IObsRequests obs, CancellationToken token)
    {
        var started = obs.WaitForEventAsync("RecordStateChanged", e => ObsJson.Text(e, "outputState") == "OBS_WEBSOCKET_OUTPUT_STARTED", StepWait, token);
        var answer = await obs.RequestAsync("StartRecord", null, StepWait, token);

        if (!ObsJson.Succeeded(answer))
        {
            return new ObsResult(false, Failed("Starting the recording", answer));
        }

        var path = await started is { } e ? ObsJson.Text(e, "outputPath") : string.Empty;
        return new ObsResult(true, path.Length > 0 ? $"OBS is recording to {path}." : "OBS is recording.", path.Length > 0 ? path : null);
    }

    /// <summary>Stops OBS's recording; OBS answers with the file's path, which goes on the piece.</summary>
    public static async Task<ObsResult> StopRecordAsync(IObsRequests obs, CancellationToken token)
    {
        var answer = await obs.RequestAsync("StopRecord", null, StepWait, token);

        if (!ObsJson.Succeeded(answer))
        {
            return new ObsResult(false, Failed("Stopping the recording", answer));
        }

        var path = ObsJson.Text(ObsJson.Data(answer), "outputPath");

        if (obs is ObsLink link)
        {
            link.NoteRecordPath(path);
        }

        return new ObsResult(true, path.Length > 0 ? $"The recording is in {path}." : "The recording stopped.", path.Length > 0 ? path : null);
    }

    /// <summary>
    /// Gives OBS the club's stream key (S5.2): rtmp_custom with the server
    /// and key. WHY (28 Nov 2026, stream setup plan S5.2 / N4): only when OBS
    /// is on this laptop; obs-websocket isn't encrypted, so on a second PC the
    /// Stream page shows the key for the director to paste instead.
    /// </summary>
    public static async Task<ObsResult> PushStreamKeyAsync(IObsRequests obs, string server, string key, CancellationToken token)
    {
        if (!obs.ObsIsThisPc)
        {
            return new ObsResult(false, "OBS is on another PC, so HeatCaller won't send the key over the network. Copy it and paste it into OBS: Settings → Stream → Stream Key.");
        }

        var answer = await obs.RequestAsync("SetStreamServiceSettings", new
        {
            streamServiceType = "rtmp_custom",
            streamServiceSettings = new { server, key },
        }, StepWait, token);

        return ObsJson.Succeeded(answer)
            ? new ObsResult(true, "OBS has the club's stream key.")
            : new ObsResult(false, Failed("Giving OBS the stream key", answer));
    }

    /// <summary>Where OBS sends its stream, without the key (S4.1). Null when OBS didn't say (or is on another PC).</summary>
    public static async Task<ObsServiceSummary?> ServiceAsync(IObsRequests obs, CancellationToken token)
    {
        var answer = await obs.RequestAsync("GetStreamServiceSettings", null, StepWait, token);

        if (!ObsJson.Succeeded(answer))
        {
            return null;
        }

        var data = ObsJson.Data(answer);
        return new ObsServiceSummary(
            ObsJson.Text(data, "streamServiceType"),
            ObsJson.Text(data, "service"),
            ObsJson.Text(data, "server"),
            data.ValueKind == JsonValueKind.Object && data.TryGetProperty("hasKey", out var k) && k.ValueKind == JsonValueKind.True,
            ObsJson.Text(data, "keyLast4"));
    }

    /// <summary>Starts OBS's stream (decision 3: only when "Start and stop OBS's stream with Go live" is on).</summary>
    public static async Task<ObsResult> StartStreamAsync(IObsRequests obs, CancellationToken token)
    {
        var answer = await obs.RequestAsync("StartStream", null, StepWait, token);
        return ObsJson.Succeeded(answer) ? new ObsResult(true, "OBS is starting the stream.") : new ObsResult(false, Failed("Starting the stream", answer));
    }

    /// <summary>Stops OBS's stream.</summary>
    public static async Task<ObsResult> StopStreamAsync(IObsRequests obs, CancellationToken token)
    {
        var answer = await obs.RequestAsync("StopStream", null, StepWait, token);
        return ObsJson.Succeeded(answer) ? new ObsResult(true, "OBS is stopping the stream.") : new ObsResult(false, Failed("Stopping the stream", answer));
    }

    /// <summary>
    /// The camera HeatCaller's camera source uses: its video_device_id, empty
    /// when it has none (the 29 Nov 2026 black picture), or null when the
    /// source isn't there or OBS didn't answer.
    /// </summary>
    public static async Task<string?> CameraSourceDeviceAsync(IObsRequests obs, CancellationToken token)
    {
        var answer = await obs.RequestAsync("GetInputSettings", new { inputName = ObsSetupPlan.CameraInput }, StepWait, token);

        if (!ObsJson.Succeeded(answer))
        {
            return null;
        }

        // An answer without settings says nothing either way.
        var data = ObsJson.Data(answer);
        return data.ValueKind == JsonValueKind.Object && data.TryGetProperty("inputSettings", out var settings) && settings.ValueKind == JsonValueKind.Object
            ? ObsJson.Text(settings, "video_device_id")
            : null;
    }

    /// <summary>
    /// Whether the camera HeatCaller's camera source uses is plugged in (30 Nov
    /// 2026, Asher pulled the cord and nothing said so): true when OBS's list
    /// of cameras has it, false when it doesn't, null when OBS didn't say or
    /// the source has no camera picked (CameraMissing says that). Gets only.
    /// </summary>
    public static async Task<bool?> CameraPluggedInAsync(IObsRequests obs, CancellationToken token) =>
        (await CameraPlugAsync(obs, token)).PluggedIn;

    /// <summary>
    /// CameraPluggedInAsync's answer together with OBS's camera list it was
    /// worked out from (null when there is no answer). The same two Gets.
    /// WHY (30 Nov 2026, asked by Asher after bug hunt 26): the 5-second
    /// camera watch read OBS's list and threw it away, so the Camera and OBS
    /// light could not tell an unplugged camera with nothing else to use
    /// (plug it in; no button helps) from one with another camera listed
    /// (Find cameras). The list is handed back, with no further request.
    /// </summary>
    /// <returns>The plug, OBS's list, and the camera the source names (for its name, CameraNameOf).</returns>
    public static async Task<(bool? PluggedIn, IReadOnlyList<ObsCamera>? Cameras, string? Device)> CameraPlugAsync(IObsRequests obs, CancellationToken token)
    {
        if (await CameraSourceDeviceAsync(obs, token) is not { Length: > 0 } device)
        {
            return (null, null, null);
        }

        var list = await obs.RequestAsync("GetInputPropertiesListPropertyItems", new { inputName = ObsSetupPlan.CameraInput, propertyName = "video_device_id" }, StepWait, token);

        if (!ObsJson.Succeeded(list))
        {
            return (null, null, device);
        }

        var cameras = Cameras(ObsJson.Data(list));
        return (CameraPluggedIn(device, cameras), cameras, device);
    }

    /// <summary>
    /// Whether <paramref name="deviceId"/> is among the cameras OBS lists. The
    /// same name counts too: the same camera in another USB socket has another
    /// id, and OBS finds it by name. An empty list says nothing (null).
    /// </summary>
    public static bool? CameraPluggedIn(string deviceId, IReadOnlyList<ObsCamera> cameras)
    {
        if (cameras.Count == 0)
        {
            // OBS lists no cameras at all: either every camera's gone or it
            // didn't answer properly - the picture check decides.
            return null;
        }

        // WHY (30 Nov 2026, Asher's real cord pull): OBS doesn't take an
        // unplugged camera off the list. It keeps the one the source is set to,
        // greyed out (itemEnabled false), so counting any match as plugged in
        // never noticed the pull. Only a camera OBS can use counts.
        // Bug hunt 26, merged with the camera watch: the match itself is ListedCamera, the one rule for every caller.
        return ListedCamera(deviceId, cameras) is not null;
    }

    /// <summary>
    /// THE ONE RULE FOR "IS THIS CAMERA IN OBS'S LIST": the camera OBS lists
    /// and can use (not greyed out) for <paramref name="deviceId"/> - the one
    /// with that exact id, else one of the same name (CameraNameOf), since
    /// the same camera in another USB socket has another id and OBS finds it
    /// by name; never by name for the camera known to have a twin
    /// (CameraWithATwin). Null when there is none, or no id was given. Reads
    /// nothing but its arguments and CameraWithATwin.
    ///
    /// WHY (30 Nov 2026, bug hunt 26, merged with the camera watch): the
    /// match was made three times by two rules. The watch (CameraPluggedIn)
    /// took the id or the same name; the once-a-minute look (CameraStateOf)
    /// and Go live (StreamNightRules.SavedCameraIsAway) took the exact id
    /// only. So a camera moved to another socket was "plugged in" to one and
    /// "no camera picked" to the other, over a moving picture, and Go live
    /// treated the club's own camera as a stand-in. All three ask this now.
    /// </summary>
    public static ObsCamera? ListedCamera(string? deviceId, IReadOnlyList<ObsCamera> cameras)
    {
        if (deviceId is not { Length: > 0 })
        {
            return null;
        }

        if (cameras.FirstOrDefault(c => c.Enabled && c.DeviceId == deviceId) is { } exact)
        {
            return exact;
        }

        // WHY (1 Dec 2026, bug hunt 29 #C5): the first camera of the same name
        // was taken. With two cameras of one name (two "USB Video Device"),
        // that was a guess between them, and the other camera could be taken
        // for the club's own. Found by name now only when exactly one camera
        // OBS can use has that name (a greyed-out entry is OBS remembering
        // the camera that went, so it doesn't count).
        var name = CameraNameOf(deviceId);

        if (name.Length == 0)
        {
            return null;
        }

        // WHY (1 Dec 2026, bug hunt 29 lookback): #C5 still found the camera
        // by name when only one usable camera had it. With the club's camera
        // unplugged (greyed out) and its twin plugged in, that one was the
        // twin: the light said plugged in, and Set up OBS wrote the twin into
        // the source as the club's. A camera OBS has once listed beside a
        // usable twin (CameraWithATwin) is never found by name now: its own
        // id greyed out means it's away. Without a known twin it is found by
        // name as before, the same camera in another USB socket.
        if (deviceId == CameraWithATwin)
        {
            return null;
        }

        var sameName = cameras.Where(c => c.Enabled && CameraNameOf(c.DeviceId) == name).ToList();
        return sameName.Count == 1 ? sameName[0] : null;
    }

    private static string? _cameraWithATwin;

    /// <summary>
    /// The club's saved camera when OBS has once listed it beside a usable
    /// camera of the same name (AppSettings.StreamCameraTwinOf, learnt by
    /// StreamWiring.CameraTwinAfter), or null. Set by the Stream page from
    /// settings and from each camera list it reads; read by ListedCamera,
    /// which every caller asks, from any thread (bug hunt 29 lookback).
    /// </summary>
    public static string? CameraWithATwin
    {
        get => Volatile.Read(ref _cameraWithATwin);
        set => Volatile.Write(ref _cameraWithATwin, value is { Length: > 0 } ? value : null);
    }

    /// <summary>The camera's name from a video_device_id ("Elgato Facecam 4K:\\?\usb..." is "Elgato Facecam 4K").</summary>
    public static string CameraNameOf(string deviceId)
    {
        var colon = deviceId.IndexOf(':');
        return colon > 0 ? deviceId[..colon] : string.Empty;
    }

    /// <summary>
    /// Whether OBS is drawing the camera source now (GetSourceActive's
    /// videoActive), or null when it didn't say. A source OBS isn't drawing
    /// can give an old picture, which mustn't be called frozen.
    /// </summary>
    public static async Task<bool?> CameraActiveAsync(IObsRequests obs, CancellationToken token)
    {
        var answer = await obs.RequestAsync("GetSourceActive", new { sourceName = ObsSetupPlan.CameraInput }, StepWait, token);
        return ObsJson.Succeeded(answer) && ObsJson.Data(answer) is { ValueKind: JsonValueKind.Object } data
            && data.TryGetProperty("videoActive", out var a) && a.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? a.GetBoolean()
            : null;
    }

    /// <summary>
    /// What people see (29 Nov 2026, Stream page L1): OBS's program scene,
    /// and a picture of it. Gets only. Nulls when OBS doesn't say.
    /// </summary>
    public static async Task<(string? Scene, string? Image)> ProgramShotAsync(IObsRequests obs, CancellationToken token, int width)
    {
        var current = await obs.RequestAsync("GetCurrentProgramScene", null, StepWait, token);
        var scene = ObsJson.Succeeded(current) ? ObsJson.Text(ObsJson.Data(current), "currentProgramSceneName") : null;

        if (scene is not { Length: > 0 })
        {
            return (null, null);
        }

        var answer = await obs.RequestAsync("GetSourceScreenshot", new { sourceName = scene, imageFormat = "png", imageWidth = width }, StepWait, token);
        return (scene, ObsJson.Succeeded(answer) ? ObsJson.Text(ObsJson.Data(answer), "imageData") : null);
    }

    /// <summary>A small screenshot of the camera source (S11.1), as OBS's imageData, or null.</summary>
    public static async Task<string?> CameraScreenshotAsync(IObsRequests obs, CancellationToken token, int width = ObsFrameCheck.ShotWidth)
    {
        var answer = await obs.RequestAsync("GetSourceScreenshot", new
        {
            sourceName = ObsSetupPlan.CameraInput,
            imageFormat = "png",
            imageWidth = width,
        }, StepWait, token);

        return ObsJson.Succeeded(answer) ? ObsJson.Text(ObsJson.Data(answer), "imageData") : null;
    }

    /// <summary>GetVideoSettings' frame rate when it is whole frames a second (bug hunt 32 C4).</summary>
    private static int? FpsOf(JsonElement video) =>
        SizeOf(video, "fpsNumerator", "fpsDenominator") is { } f && f.Width % f.Height == 0 ? f.Width / f.Height : null;

    /// <summary>A width and height from an answer's data (GetVideoSettings), or null when either isn't a whole number above 0.</summary>
    private static (int Width, int Height)? SizeOf(JsonElement data, string width, string height) =>
        data.ValueKind == JsonValueKind.Object
        && data.TryGetProperty(width, out var w) && w.ValueKind == JsonValueKind.Number && w.TryGetInt32(out var wn) && wn > 0
        && data.TryGetProperty(height, out var h) && h.ValueKind == JsonValueKind.Number && h.TryGetInt32(out var hn) && hn > 0
            ? (wn, hn)
            : null;

    private static double Number(JsonElement data, string name) =>
        data.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    private static bool Active(JsonElement? answer) =>
        ObsJson.Data(answer) is { ValueKind: JsonValueKind.Object } data && data.TryGetProperty("outputActive", out var a) && a.ValueKind == JsonValueKind.True;

    /// <summary>GetSpecialInputs' desktop and mic names that are set.</summary>
    public static IReadOnlyList<string> SpecialAudio(JsonElement responseData)
    {
        if (responseData.ValueKind != JsonValueKind.Object)
        {
            return ["Desktop Audio", "Mic/Aux"];
        }

        return responseData.EnumerateObject()
            .Where(p => (p.Name.StartsWith("desktop", StringComparison.Ordinal) || p.Name.StartsWith("mic", StringComparison.Ordinal)) && p.Value.ValueKind == JsonValueKind.String)
            .Select(p => p.Value.GetString() ?? string.Empty)
            .Where(n => n.Length > 0)
            .ToList();
    }

    /// <summary>An array's strings, or one string field of each of its objects.</summary>
    private static IReadOnlyList<string> Strings(JsonElement data, string array, string? field)
    {
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty(array, out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return list.EnumerateArray()
            .Select(e => field is null ? (e.ValueKind == JsonValueKind.String ? e.GetString() ?? string.Empty : string.Empty) : ObsJson.Text(e, field))
            .Where(s => s.Length > 0)
            .ToList();
    }
}
