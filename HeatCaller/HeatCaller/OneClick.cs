using System.Net;

namespace HeatCaller;

/// <summary>
/// WHICH CAMERA (29 Nov 2026, Asher: "I'm not seeing the video feed in obs.
/// I see it in elgato's app"). Set up OBS made HeatCaller's camera source with
/// no camera in it, because the Camera box on the OBS card was blank - and
/// said nothing, and the light went green. Now the camera is picked by
/// itself whenever there's no doubt which one is meant, and remembered.
/// </summary>
internal static class CameraPick
{
    private static readonly string[] VirtualWords = ["virtual", "ndi", "snap camera", "obs-camera", "droidcam obs", "screen capture"];
    // WHY (30 Nov 2026, bug hunt 27 L18): "hd webcam" and "hp " took common
    // USB club cameras ("Logitech HD Webcam C270", "HP 320 FHD Webcam", "HP
    // Webcam HD 2300") for the laptop's own. With the laptop camera and a
    // C270 and nothing saved, Go live stopped at "pick the camera"; with the
    // C270 saved, it was never swapped back in for the laptop's. Only words
    // that name a laptop's own camera now: HP's built-in names in full, and
    // a bare "HD Webcam" only with nothing else in the name (no brand, no model).
    // WHY (30 Nov 2026, bug hunt 28 #5): many Acer, Asus and Lenovo laptops call
    // their own camera "USB2.0 HD UVC WebCam" (or VGA, or FHD), which matched
    // none of these, so a laptop plus a Facecam stopped at "Pick the camera".
    // Those exact module names only: a bare "uvc" would catch USB cameras too.
    private static readonly string[] BuiltInWords = ["integrated", "built-in", "builtin", "hp truevision", "hp true vision", "hp wide vision", "hp hd camera", "facetime", " ir ", "ir camera", "front", "rear", "user facing", "world facing", "chicony", "realtek", "usb2.0 hd uvc webcam", "usb2.0 vga uvc webcam", "usb2.0 fhd uvc webcam"];

    /// <summary>A camera that only pretends (OBS Virtual Camera, NDI, Snap, ...), which is never the one to stream.</summary>
    public static bool IsVirtual(string name)
    {
        var n = " " + name.ToLowerInvariant() + " ";
        return VirtualWords.Any(n.Contains);
    }

    /// <summary>The laptop's own camera, kept only when it's the only real one.</summary>
    public static bool IsBuiltIn(string name)
    {
        var n = " " + name.ToLowerInvariant() + " ";
        return BuiltInWords.Any(n.Contains) || IsBareHdWebcam(n) || IsHpLaptopName(n);
    }

    /// <summary>
    /// HP laptops' own cameras by their usual bare names (bug hunt 27
    /// lookback, 30 Nov 2026): dropping "hp " for the USB HP 320 also lost
    /// "HP Webcam", "HP HD Webcam" and "HP 5MP Camera", so an HP laptop plus
    /// a Facecam stopped at "Pick the camera". HP plus the word webcam or
    /// camera, with nothing but HD, FHD or a megapixel count beside it.
    /// </summary>
    private static bool IsHpLaptopName(string lowered)
    {
        var words = lowered.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length >= 2 && words[0] == "hp" && words[^1] is "webcam" or "camera"
            && words[1..^1].All(w => w is "hd" or "fhd" || (w.EndsWith("mp", StringComparison.Ordinal) && w[..^2].All(char.IsDigit) && w.Length > 2));
    }

    /// <summary>"HD Webcam" with no letters left over once those words are taken out: no brand or model beside it.</summary>
    private static bool IsBareHdWebcam(string lowered)
    {
        var at = lowered.IndexOf("hd webcam", StringComparison.Ordinal);
        return at >= 0 && !(lowered[..at] + lowered[(at + "hd webcam".Length)..]).Any(char.IsLetter);
    }

    /// <summary>
    /// The camera to use, or null when a person has to pick: the saved one
    /// while OBS still lists it; otherwise the only real camera; otherwise the
    /// only one that isn't the laptop's own.
    /// </summary>
    public static ObsCamera? Choose(IReadOnlyList<ObsCamera> cameras, string? savedDeviceId)
    {
        var usable = cameras.Where(c => c.Enabled && c.DeviceId.Length > 0).ToList();

        if (savedDeviceId is { Length: > 0 } saved && usable.FirstOrDefault(c => c.DeviceId == saved) is { } kept)
        {
            return kept;
        }

        var real = usable.Where(c => !IsVirtual(c.Name)).ToList();

        if (real.Count == 1)
        {
            return real[0];
        }

        var plugIn = real.Where(c => !IsBuiltIn(c.Name)).ToList();
        return plugIn.Count == 1 ? plugIn[0] : null;
    }
}

/// <summary>
/// GO LIVE IN ONE CLICK (29 Nov 2026, Asher: "setting up the video, after
/// signing into google, should be a one click experience";
/// plans/one-click-stream-plan.md). Before, Go live refused or handed back
/// to the director at each thing not yet done: race video off, the phone
/// pages server off, OBS closed, OBS not set up, no camera. Now it does each
/// of those in turn and stops only at what a person has to do.
/// </summary>
internal static class OneClick
{
    /// <summary>One thing Go live does before YouTube, in the order it does them.</summary>
    public enum Step { TurnOnVideo, StartServer, StartObs, SetUpObs, FillCamera }

    /// <summary>What Go live is worked out from.</summary>
    public sealed record Facts
    {
        public bool VideoOn { get; init; }
        public bool ServerRunning { get; init; }
        public bool ObsOnThisPc { get; init; }
        public bool ObsConnected { get; init; }
        /// <summary>HeatCaller's scene collection is in OBS and in use.</summary>
        public bool ObsSetUp { get; init; }
        /// <summary>HeatCaller's camera source has a camera (null: not known yet).</summary>
        public bool? CameraFilled { get; init; }
        public bool ObsStreaming { get; init; }
    }

    /// <summary>
    /// What Go live has to do before YouTube, in order. OBS on another PC
    /// can't be started from here; and OBS already streaming is left alone
    /// (setting it up mid-stream would drop the stream).
    /// </summary>
    public static IReadOnlyList<Step> StepsFor(Facts f)
    {
        var steps = new List<Step>();

        if (!f.VideoOn)
        {
            steps.Add(Step.TurnOnVideo);
        }

        if (!f.ServerRunning)
        {
            steps.Add(Step.StartServer);
        }

        if (!f.ObsConnected && f.ObsOnThisPc)
        {
            steps.Add(Step.StartObs);
        }

        if (f.ObsStreaming)
        {
            return steps;
        }

        if (!f.ObsSetUp || !f.ObsConnected)
        {
            steps.Add(Step.SetUpObs);
        }

        if (f.CameraFilled == false)
        {
            steps.Add(Step.FillCamera);
        }

        return steps;
    }

    /// <summary>The Going live card's first line: what Go live is about to do, or empty when it's all ready.</summary>
    public static string Summary(IReadOnlyList<Step> steps)
    {
        var parts = steps.Select(s => s switch
        {
            Step.TurnOnVideo => "turn on race video",
            Step.StartServer => "start the phone pages server",
            Step.StartObs => "start OBS",
            Step.SetUpObs => "set up OBS",
            Step.FillCamera => "pick the camera",
            _ => string.Empty,
        }).Where(p => p.Length > 0).ToList();

        return parts.Count == 0 ? string.Empty
            : "Go live will " + (parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1]) + " first.";
    }

    /// <summary>What the Going live card says as each step starts.</summary>
    public static string Words(Step step) => step switch
    {
        Step.TurnOnVideo => "Turning on race video...",
        Step.StartServer => "Starting the phone pages server (OBS's graphics and sound come from it)...",
        Step.StartObs => "Starting OBS...",
        Step.SetUpObs => "Setting up OBS for HeatCaller...",
        Step.FillCamera => "Picking the camera...",
        _ => string.Empty,
    };

    /// <summary>How long Go live waits for OBS to answer after starting it (plan NE4).</summary>
    public static readonly TimeSpan ObsWait = TimeSpan.FromSeconds(45);

    /// <summary>The stop when OBS opened but never answered (NE4, NE5).</summary>
    public const string ObsDidNotAnswer =
        "OBS opened, but HeatCaller can't reach it. In OBS, check Tools > WebSocket Server Settings > Enable WebSocket server is ticked, and answer Windows if it asks about OBS and the network. Then press Go live again.";

    /// <summary>How long Go live's Start OBS wait gives the link before it trusts a refused password or a too-old OBS (one may be left from before OBS was started).</summary>
    public static readonly TimeSpan ObsProblemTrustedAfter = TimeSpan.FromSeconds(5);

    /// <summary>
    /// What Go live's Start OBS wait says when OBS can't be reached, from
    /// what the link last found; null for no stop yet.
    /// </summary>
    /// <remarks>
    /// WHY (30 Nov 2026, bug hunt 28 #4): the wait always ran its 45 s and
    /// then said to tick Enable WebSocket server, whatever the link had
    /// found. With a wrong saved password the link stops trying until the
    /// password changes, so the wait could never work, and the director was
    /// told to tick a box that was already ticked. A refused password, or an
    /// OBS too old for HeatCaller, now stops the wait in the OBS card's own
    /// words once the link has had <see cref="ObsProblemTrustedAfter"/>;
    /// anything else at the end of the wait is still <see cref="ObsDidNotAnswer"/>.
    /// </remarks>
    /// <param name="waitOver">The full wait has run out.</param>
    public static string? ObsWaitStop(ObsProblem problem, string? obsVersion, TimeSpan waited, bool waitOver)
    {
        if (waited >= ObsProblemTrustedAfter)
        {
            switch (problem)
            {
                case ObsProblem.PasswordRefused:
                    return "OBS refused the password. In OBS, open Tools > WebSocket Server Settings > Show Connect Info and copy it again, then press Go live again.";
                case ObsProblem.TooOld:
                    return $"This OBS ({(obsVersion is { Length: > 0 } v ? v : "an old version")}) is too old. HeatCaller needs OBS 28 or later.";
            }
        }

        return waitOver ? ObsDidNotAnswer : null;
    }

    /// <summary>The stop when there's more than one camera and none chosen.</summary>
    public const string PickTheCamera =
        "There's more than one camera. Pick the one to stream in Camera: in the Camera and OBS row, then press Go live again.";

    /// <summary>The stop when OBS sees no camera at all.</summary>
    public const string NoCamera =
        "OBS can't see a camera. Plug the camera in (and close any app showing its picture), then press Go live again.";

    /// <summary>
    /// The quality for Go live (plan NE3): the club's pick, or from the upload
    /// typed; with neither, 720p30 rather than nothing, and it says so.
    /// </summary>
    public static (StreamQualityChoice Quality, string? Note) QualityFor(string? pickedName, double uploadMbps)
    {
        if (StreamWiring.QualityFor(pickedName, uploadMbps, gpuEncoder: false) is { } known)
        {
            return (known, null);
        }

        var guess = StreamWiring.LowerThan(null)!;
        return (guess, $"Upload speed not known: streaming at {guess.Name}. Press Measure in the Upload row, or type the venue's upload.");
    }
}

/// <summary>
/// IS THE INTERNET THERE (29 Nov 2026, one-click plan NE1). Venue Wi-Fi with
/// a "click to accept" page answers every address with its own page, so the
/// first sign used to be a puzzling YouTube error after OBS had been set up.
/// Go live asks Google first.
/// </summary>
internal static class NetCheck
{
    /// <summary>Google's own "no content" address: anything but a 204 is something in the way.</summary>
    public const string ProbeUrl = "https://www.gstatic.com/generate_204";

    public enum Result { Online, SignInPage, Offline }

    /// <summary>What an answer means: 204 is Google; any other answer is a sign-in page in the way; none is offline.</summary>
    public static Result From(HttpStatusCode? status) => status switch
    {
        HttpStatusCode.NoContent => Result.Online,
        null => Result.Offline,
        _ => Result.SignInPage,
    };

    public static string Words(Result result) => result switch
    {
        Result.SignInPage => "The venue's Wi-Fi wants a sign-in first. Open a browser on this laptop, accept the Wi-Fi's page, then press Go live again.",
        Result.Offline => "This laptop isn't reaching the internet. Check the Wi-Fi or cable, then press Go live again.",
        _ => string.Empty,
    };

    /// <summary>Asks Google, 5 s at most. Never throws.</summary>
    public static async Task<Result> AskAsync(HttpClient http, CancellationToken token)
    {
        try
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
            wait.CancelAfter(TimeSpan.FromSeconds(5));
            using var answer = await http.GetAsync(ProbeUrl, HttpCompletionOption.ResponseHeadersRead, wait.Token);
            return From(answer.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !token.IsCancellationRequested)
        {
            return Result.Offline;
        }
    }
}
