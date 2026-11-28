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
/// words. Two types are HeatCaller's own and send nothing as they stand:
/// <see cref="Manual"/> (a step the director does by hand, said in Words)
/// and <see cref="PickAppAudio"/> (find HeatCaller in the sound source's
/// list of windows, then set it).
/// </summary>
public sealed record ObsStep(string RequestType, object? Data, string Words, bool Optional = false, bool AlreadyThereIsFine = false)
{
    public const string Manual = "HeatCaller.Manual";
    public const string PickAppAudio = "HeatCaller.PickAppAudio";
}

/// <summary>Everything Build needs: the director's choices and what OBS has now.</summary>
public sealed record ObsSetupInputs
{
    /// <summary>OBS is on this laptop (ObsHost.IsThisPc): HeatCaller's own sound can be captured.</summary>
    public bool SamePc { get; init; }

    /// <summary>The overlay's address: localhost on the same PC, the laptop's network address otherwise.</summary>
    public string OverlayUrl { get; init; } = string.Empty;

    /// <summary>The camera's video_device_id from OBS's list (ObsSetup.CamerasAsync), or null to pick it later.</summary>
    public string? CameraDeviceId { get; init; }

    /// <summary>A HeatCaller stream piece is open.</summary>
    public bool HeatCallerStreaming { get; init; }

    public bool ObsStreaming { get; init; }
    public bool ObsRecording { get; init; }

    /// <summary>The quality from StreamQuality.For, or null to leave OBS's video settings alone.</summary>
    public StreamQualityChoice? Quality { get; init; }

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

    /// <summary>OBS's Desktop Audio and Mic/Aux names (GetSpecialInputs), muted inside HeatCaller's collection on the same PC.</summary>
    public IReadOnlyList<string> AudioToMute { get; init; } = ["Desktop Audio", "Mic/Aux"];

    /// <summary>HeatCaller's program file, which the sound source captures.</summary>
    public string AppExecutable { get; init; } = "HeatCaller.exe";

    /// <summary>The sound source's window value, when already known ("title:class:exe"). Null: found after the source is made.</summary>
    public string? AppAudioWindow { get; init; }

    /// <summary>A page for Starting soon, Be right back and That's it for tonight, or null to leave them empty.</summary>
    public string? TopTailUrl { get; init; }
}

/// <summary>The ordered requests that set OBS up, or why not.</summary>
public sealed record ObsSetupPlan(IReadOnlyList<ObsStep> Steps, string? Refusal, bool LookAgainAfterFirstStep)
{
    /// <summary>HeatCaller's own scene collection. The club's own collections are never touched.</summary>
    public const string Collection = "HeatCaller";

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

    /// <summary>The opening, the pause and the close (P8).</summary>
    public static readonly IReadOnlyList<string> TopTailScenes = [StartingSoon, BeRightBack, ThatsIt];

    public const string CameraInput = "HeatCaller camera";
    public const string OverlayInput = "HeatCaller overlay";
    public const string CardInput = "HeatCaller card";
    public const string SoundInput = "HeatCaller sound";

    /// <summary>The sound source's property that names the window it captures (OBS's win-wasapi "window" list).</summary>
    public const string AppAudioWindowProperty = "window";

    /// <summary>OBS's window-matching priority: 2 is "match the program file" (WINDOW_PRIORITY_EXE).</summary>
    public const int MatchByExecutable = 2;

    /// <summary>OBS's request status for "that already exists".</summary>
    public const int AlreadyExists = 601;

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
        AddSource(steps, existingInputs, Has, CameraInput, "dshow_input", cameraSettings, RaceScenes, "the camera",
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
            };
            AddSource(steps, existingInputs, Has, CardInput, "browser_source", cardSettings, TopTailScenes, "the opening and closing card", updateExisting: true);
        }

        if (inputs.SamePc)
        {
            // WHY (28 Nov 2026, stream setup plan S9.1, S9.3): OBS took
            // Desktop Audio and Mic/Aux, so the stream carried every Windows
            // ding and the laptop's mic heard the PA again a moment late (an
            // echo). HeatCaller's own sound alone, in every scene, and the
            // two muted inside this collection only.
            var soundSettings = new Dictionary<string, object?> { ["priority"] = MatchByExecutable };

            if (inputs.AppAudioWindow is { Length: > 0 } window)
            {
                soundSettings[AppAudioWindowProperty] = window;
            }

            var soundExists = existingInputs.Contains(SoundInput);
            AddSource(steps, existingInputs, Has, SoundInput, "wasapi_process_output_capture", soundSettings, AllScenes, "HeatCaller's sound",
                updateExisting: inputs.AppAudioWindow is { Length: > 0 });

            if (inputs.AppAudioWindow is not { Length: > 0 } && !soundExists)
            {
                steps.Add(new ObsStep(ObsStep.PickAppAudio, new { inputName = SoundInput, executable = inputs.AppExecutable },
                    "Point HeatCaller's sound at HeatCaller", Optional: true));
            }

            foreach (var name in inputs.AudioToMute.Where(n => n.Length > 0).Distinct())
            {
                steps.Add(new ObsStep("SetInputMute", new { inputName = name, inputMuted = true },
                    $"Mute {name} in the HeatCaller scenes", Optional: true));
            }
        }

        if (inputs.Quality is { } quality)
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

            if (inputs.OutputMode == ObsOutputMode.Simple)
            {
                steps.Add(new ObsStep("SetProfileParameter", Parameter("SimpleOutput", "VBitrate", quality.VideoKbps.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    $"Set the video bitrate to {quality.VideoKbps} Kbps"));
            }
            else
            {
                // Advanced mode keeps the bitrate and keyframe interval in the
                // encoder's own settings (streamEncoder.json), which obs-websocket
                // can't reach (S0.7a).
                steps.Add(new ObsStep(ObsStep.Manual, null,
                    $"OBS is in Advanced output mode, so set these yourself in Settings → Output → Streaming: Bitrate {quality.VideoKbps} Kbps, Keyframe Interval {quality.KeyframeSeconds} s."));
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
    /// The sound source's window value for <paramref name="executable"/> from
    /// GetInputPropertiesListPropertyItems: OBS lists each as
    /// "title:class:program.exe" (with ':' inside a part written #3A).
    /// Null when HeatCaller isn't in the list.
    /// </summary>
    public static string? PickWindow(JsonElement responseData, string executable)
    {
        if (responseData.ValueKind != JsonValueKind.Object || !responseData.TryGetProperty("propertyItems", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var item in items.EnumerateArray())
        {
            var value = ObsJson.Text(item, "itemValue");
            var exe = value.Split(':')[^1].Replace("#3A", ":", StringComparison.Ordinal);

            if (value.Length > 0 && string.Equals(exe, executable, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
        }

        return null;
    }
}

/// <summary>A camera OBS can see: its name, its video_device_id, and whether it's free to use.</summary>
public sealed record ObsCamera(string Name, string DeviceId, bool Enabled);

/// <summary>What one OBS action came to, in words, with OBS's file path when it gave one.</summary>
public sealed record ObsResult(bool Done, string Words, string? Path = null);

/// <summary>One step of setting OBS up, and how it went.</summary>
public sealed record ObsStepResult(ObsStep Step, bool Done, string Words);

/// <summary>How setting OBS up went.</summary>
public sealed record ObsSetupReport(bool Done, string? Refusal, IReadOnlyList<ObsStepResult> Steps)
{
    /// <summary>One line for the Stream page.</summary>
    public string Words => Refusal
        ?? (Done
            ? string.Join(" ", new[] { "OBS is set up for HeatCaller." }.Concat(Steps.Where(s => s.Step.RequestType == ObsStep.Manual).Select(s => s.Words)))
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
        string? TopTailUrl = null,
        string AppExecutable = "HeatCaller.exe");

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
        var mode = await obs.RequestAsync("GetProfileParameter", new { parameterCategory = "Output", parameterName = "Mode" }, StepWait, token);
        var current = ObsJson.Text(ObsJson.Data(collections), "currentSceneCollectionName");

        var inputs = new ObsSetupInputs
        {
            SamePc = choices.SamePc,
            OverlayUrl = choices.OverlayUrl,
            CameraDeviceId = choices.CameraDeviceId,
            HeatCallerStreaming = choices.HeatCallerStreaming,
            Quality = choices.Quality,
            TopTailUrl = choices.TopTailUrl,
            AppExecutable = choices.AppExecutable,
            ObsStreaming = Active(stream),
            ObsRecording = Active(record),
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

        return new ObsSetupReport(true, null, results);
    }

    /// <summary>One step, tried again a few times while OBS says it isn't ready.</summary>
    public static async Task<ObsStepResult> RunStepAsync(IObsRequests obs, ObsStep step, TimeSpan wait, CancellationToken token)
    {
        if (step.RequestType == ObsStep.Manual)
        {
            return new ObsStepResult(step, false, step.Words);
        }

        if (step.RequestType == ObsStep.PickAppAudio)
        {
            return await PickAppAudioAsync(obs, step, token);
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

        return new ObsStepResult(step, false, Failed(step.Words, answer));
    }

    private static async Task<ObsStepResult> PickAppAudioAsync(IObsRequests obs, ObsStep step, CancellationToken token)
    {
        var data = JsonSerializer.SerializeToElement(step.Data);
        var name = ObsJson.Text(data, "inputName");
        var exe = ObsJson.Text(data, "executable");
        var list = await obs.RequestAsync("GetInputPropertiesListPropertyItems",
            new { inputName = name, propertyName = ObsSetupPlan.AppAudioWindowProperty }, StepWait, token);

        if (ObsSetupPlan.PickWindow(ObsJson.Data(list), exe) is not { } window)
        {
            return new ObsStepResult(step, false,
                $"OBS doesn't list HeatCaller as a sound to capture yet. In OBS, open {name} and pick HeatCaller.");
        }

        var set = await obs.RequestAsync("SetInputSettings", new
        {
            inputName = name,
            inputSettings = new Dictionary<string, object?> { [ObsSetupPlan.AppAudioWindowProperty] = window, ["priority"] = ObsSetupPlan.MatchByExecutable },
            overlay = true,
        }, StepWait, token);

        return ObsJson.Succeeded(set)
            ? new ObsStepResult(step, true, step.Words + ": done.")
            : new ObsStepResult(step, false, Failed(step.Words, set));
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
    public static async Task<IReadOnlyList<ObsCamera>> CamerasAsync(IObsRequests obs, CancellationToken token)
    {
        var name = ObsSetupPlan.CameraInput;
        var all = await obs.RequestAsync("GetInputList", new { inputKind = "dshow_input" }, StepWait, token);
        var cameras = Strings(ObsJson.Data(all), "inputs", "inputName");

        if (!cameras.Contains(name))
        {
            if (cameras.Count == 0)
            {
                return [];
            }

            name = cameras[0];
        }

        var list = await obs.RequestAsync("GetInputPropertiesListPropertyItems", new { inputName = name, propertyName = "video_device_id" }, StepWait, token);
        return Cameras(ObsJson.Data(list));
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
    public static async Task<ObsResult> RestartCameraAsync(IObsRequests obs, CancellationToken token)
    {
        var off = await obs.RequestAsync("SetInputSettings", new { inputName = ObsSetupPlan.CameraInput, inputSettings = new { active = false }, overlay = true }, StepWait, token);
        await Task.Delay(1000, token);
        var on = await obs.RequestAsync("SetInputSettings", new { inputName = ObsSetupPlan.CameraInput, inputSettings = new { active = true }, overlay = true }, StepWait, token);

        return ObsJson.Succeeded(off) && ObsJson.Succeeded(on)
            ? new ObsResult(true, "The camera was restarted.")
            : new ObsResult(false, Failed("Restarting the camera", ObsJson.Succeeded(off) ? on : off));
    }

    /// <summary>
    /// The overlay's address follows the laptop (S3.3): when the laptop's
    /// network address changes, HeatCaller's overlay source gets the new one.
    /// WHY (28 Nov 2026, stream setup plan S3.3 / L5): at a different venue's
    /// Wi-Fi the overlay silently showed nothing.
    /// </summary>
    public static async Task<ObsResult> FollowOverlayAsync(IObsRequests obs, string overlayUrl, CancellationToken token)
    {
        var answer = await obs.RequestAsync("SetInputSettings", new
        {
            inputName = ObsSetupPlan.OverlayInput,
            inputSettings = new Dictionary<string, object?> { ["url"] = overlayUrl.Trim() },
            overlay = true,
        }, StepWait, token);

        return ObsJson.Succeeded(answer)
            ? new ObsResult(true, "OBS's overlay has the laptop's new address.")
            : new ObsResult(false, Failed("Updating the overlay's address", answer));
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

    /// <summary>A small screenshot of the camera source (S11.1), as OBS's imageData, or null.</summary>
    public static async Task<string?> CameraScreenshotAsync(IObsRequests obs, CancellationToken token)
    {
        var answer = await obs.RequestAsync("GetSourceScreenshot", new
        {
            sourceName = ObsSetupPlan.CameraInput,
            imageFormat = "png",
            imageWidth = ObsFrameCheck.ShotWidth,
        }, StepWait, token);

        return ObsJson.Succeeded(answer) ? ObsJson.Text(ObsJson.Data(answer), "imageData") : null;
    }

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
