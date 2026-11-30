using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 26 (30 Nov 2026), the once-a-minute look at OBS.
/// #2: "set up" was HeatCaller's scene collection being there by name, so a
/// Set up OBS that stopped half-way read as set up and Go live went out on
/// half-built scenes. #3: with Stream sound unticked after a set-up that
/// muted OBS's own sound, the stream was silent and nothing could see it.
/// Held against a stand-in for OBS that only answers what it is asked.
/// </summary>
public sealed class BugHunt26_StreamObsLookTests
{
    /// <summary>Answers from a table; a type in <see cref="Silent"/> gets no answer at all.</summary>
    private sealed class PretendObs : IObsRequests
    {
        public bool ObsIsThisPc { get; init; } = true;

        public string Current { get; set; } = ObsSetupPlan.Collection;

        public List<string> Collections { get; } = ["Untitled", ObsSetupPlan.Collection];

        public List<string> Scenes { get; } = [];

        public Dictionary<string, List<string>> Items { get; } = new();

        /// <summary>Muted or not, by input name. A name not here gets an answer with no mute in it.</summary>
        public Dictionary<string, bool> Muted { get; } = new() { ["Desktop Audio"] = true, ["Mic/Aux"] = true };

        /// <summary>What GetSpecialInputs answers: OBS's Desktop Audio and mic names, null for one that isn't set.</summary>
        public object Special { get; set; } = new { desktop1 = "Desktop Audio", desktop2 = (string?)null, mic1 = "Mic/Aux" };

        public HashSet<string> Silent { get; } = [];

        public List<(string Type, string Data)> Asked { get; } = [];

        public Task<JsonElement?> RequestAsync(string type, object? data, TimeSpan timeout, CancellationToken token)
        {
            var json = data is null ? string.Empty : JsonSerializer.Serialize(data);
            Asked.Add((type, json));

            if (Silent.Contains(type))
            {
                return Task.FromResult<JsonElement?>(null);
            }

            object? answer = type switch
            {
                "GetSceneCollectionList" => new { currentSceneCollectionName = Current, sceneCollections = Collections.ToArray() },
                "GetSpecialInputs" => Special,
                "GetInputMute" => MuteOf(JsonDocument.Parse(json).RootElement.GetProperty("inputName").GetString() ?? string.Empty),
                "GetInputSettings" => new { inputSettings = new { url = "http://localhost:8080/overlay/auto" } },
                "GetSceneList" => new { scenes = Scenes.Select(s => new { sceneName = s }).ToArray() },
                "GetSceneItemList" => new
                {
                    sceneItems = ItemsOf(JsonDocument.Parse(json).RootElement.GetProperty("sceneName").GetString() ?? string.Empty)
                        .Select(s => new { sourceName = s }).ToArray(),
                },
                _ => null,
            };

            var whole = answer is null
                ? (object)new { requestType = type, requestStatus = new { result = true, code = 100 } }
                : new { requestType = type, requestStatus = new { result = true, code = 100 }, responseData = answer };

            return Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(whole));
        }

        private object MuteOf(string name) =>
            Muted.TryGetValue(name, out var muted) ? (object)new { inputMuted = muted } : new { inputName = name };

        private List<string> ItemsOf(string scene) =>
            Items.TryGetValue(scene, out var list) ? list : new List<string>();

        public Task<JsonElement?> WaitForEventAsync(string eventType, Func<JsonElement, bool>? match, TimeSpan timeout, CancellationToken token) =>
            Task.FromResult<JsonElement?>(null);
    }

    /// <summary>A stand-in holding everything Set up OBS makes, with or without HeatCaller's sound.</summary>
    private static PretendObs SetUp(bool withSound, bool samePc = true)
    {
        var obs = new PretendObs { ObsIsThisPc = samePc };

        foreach (var scene in ObsSetupPlan.AllScenes)
        {
            obs.Scenes.Add(scene);
            var items = new List<string>();

            if (ObsSetupPlan.CameraScenes.Contains(scene)) { items.Add(ObsSetupPlan.CameraInput); }
            if (ObsSetupPlan.RaceScenes.Contains(scene)) { items.Add(ObsSetupPlan.OverlayInput); }
            if (ObsSetupPlan.TopTailScenes.Contains(scene)) { items.Add(ObsSetupPlan.CardInput); }
            if (withSound) { items.Add(ObsSetupPlan.SoundInput); }

            obs.Items[scene] = items;
        }

        return obs;
    }

    private static async Task<ObsLookResult> LookAt(PretendObs obs) =>
        (await StreamObsLook.LookAsync(obs, CancellationToken.None))!;

    // ---------------------------------------------------------------- #2

    [Fact]
    public async Task BugHunt26_2_A_club_that_is_properly_set_up_reads_as_set_up()
    {
        // Stream sound never ticked: no sound source was made, and none is owed.
        var quiet = await LookAt(SetUp(withSound: false));
        Assert.Equal(ObsSetUpState.Whole, StreamObsLook.SetUpFor(quiet, streamSound: false));
        Assert.Empty(StreamObsLook.MissingFor(quiet, streamSound: false));

        var loud = await LookAt(SetUp(withSound: true));
        Assert.Equal(ObsSetUpState.Whole, StreamObsLook.SetUpFor(loud, streamSound: true));

        // A sound source left from when Stream sound was on is not held against it.
        Assert.Equal(ObsSetUpState.Whole, StreamObsLook.SetUpFor(loud, streamSound: false));
    }

    [Fact]
    public async Task BugHunt26_2_A_set_up_that_stopped_after_the_camera_is_not_set_up()
    {
        // The collection, the scenes and the camera were made; the link dropped before the overlay.
        var obs = SetUp(withSound: false);

        foreach (var items in obs.Items.Values)
        {
            items.RemoveAll(i => i != ObsSetupPlan.CameraInput);
        }

        var look = await LookAt(obs);

        // The collection's name alone used to be "set up".
        Assert.True(look.HasCollection);
        Assert.True(look.CollectionCurrent);
        Assert.Equal(ObsSetUpState.PartMissing, StreamObsLook.SetUpFor(look, streamSound: false));

        var missing = StreamObsLook.MissingFor(look, streamSound: false);
        Assert.Contains("the overlay in Grid", missing);
        Assert.Contains("the opening and closing card in Starting soon", missing);
        Assert.DoesNotContain(missing, m => m.Contains("camera", StringComparison.Ordinal));
        Assert.DoesNotContain(missing, m => m.Contains("sound", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BugHunt26_2_A_collection_obs_was_slow_to_load_holds_one_empty_scene_and_is_not_set_up()
    {
        var obs = new PretendObs();
        obs.Scenes.Add("Scene");

        var look = await LookAt(obs);

        Assert.Equal(ObsSetUpState.PartMissing, StreamObsLook.SetUpFor(look, streamSound: false));
        Assert.Contains("the Racing scene", StreamObsLook.MissingFor(look, streamSound: false));
    }

    [Fact]
    public async Task BugHunt26_2_Stream_sound_on_owes_heatcallers_sound_in_every_scene()
    {
        var obs = SetUp(withSound: true);
        obs.Items[ObsSetupPlan.ThatsIt].Remove(ObsSetupPlan.SoundInput);

        var look = await LookAt(obs);

        Assert.Equal(ObsSetUpState.PartMissing, StreamObsLook.SetUpFor(look, streamSound: true));
        Assert.Equal(["HeatCaller's sound in That's it for tonight"], StreamObsLook.MissingFor(look, streamSound: true));
        Assert.Equal(ObsSetUpState.Whole, StreamObsLook.SetUpFor(look, streamSound: false));
    }

    [Theory]
    [InlineData("GetSceneList")]
    [InlineData("GetSceneItemList")]
    public async Task BugHunt26_2_An_answer_that_did_not_arrive_is_not_known_and_never_not_set_up(string silent)
    {
        var obs = SetUp(withSound: true);
        obs.Silent.Add(silent);

        var look = await LookAt(obs);

        Assert.Null(look.Contents);
        Assert.Equal(ObsSetUpState.NotKnown, StreamObsLook.SetUpFor(look, streamSound: true));
        Assert.Empty(StreamObsLook.MissingFor(look, streamSound: true));
    }

    [Fact]
    public async Task BugHunt26_2_No_collection_is_not_set_up_and_another_collection_in_use_is_not_read()
    {
        var none = SetUp(withSound: false);
        none.Current = "Untitled";
        none.Collections.Remove(ObsSetupPlan.Collection);
        Assert.Equal(ObsSetUpState.NotSetUp, StreamObsLook.SetUpFor(await LookAt(none), streamSound: false));

        var clubs = SetUp(withSound: false);
        clubs.Current = "Untitled";
        var look = await LookAt(clubs);
        Assert.Equal(ObsSetUpState.NotInUse, StreamObsLook.SetUpFor(look, streamSound: false));

        // The club's own collection is not looked into.
        Assert.DoesNotContain(clubs.Asked, a => a.Type is "GetSceneList" or "GetSceneItemList");
    }

    [Fact]
    public async Task BugHunt26_2_The_look_is_gets_only_and_small_enough_for_once_a_minute()
    {
        var obs = SetUp(withSound: true);

        await LookAt(obs);

        Assert.All(obs.Asked, a => Assert.StartsWith("Get", a.Type));
        Assert.Single(obs.Asked, a => a.Type == "GetSceneList");
        Assert.Equal(ObsSetupPlan.AllScenes.Count, obs.Asked.Count(a => a.Type == "GetSceneItemList"));
        Assert.True(obs.Asked.Count <= 16, $"{obs.Asked.Count} requests");
    }

    [Fact]
    public void BugHunt26_2_The_rule_is_pure_over_what_obs_answered()
    {
        var scenes = ObsSetupPlan.AllScenes;
        var none = new Dictionary<string, IReadOnlyList<string>>();

        // Every scene there, nothing in them: each source in each of its scenes is owed.
        var missing = ObsSetupPlan.Missing(scenes, none, streamSound: true);
        Assert.Equal(
            ObsSetupPlan.CameraScenes.Count + ObsSetupPlan.RaceScenes.Count + ObsSetupPlan.TopTailScenes.Count + ObsSetupPlan.AllScenes.Count,
            missing.Count);

        // No scenes at all: only the scenes are said, once each.
        Assert.Equal(ObsSetupPlan.AllScenes.Select(s => $"the {s} scene"), ObsSetupPlan.Missing([], none, streamSound: true));
    }

    // ---------------------------------------------------------------- #3

    [Fact]
    public async Task BugHunt26_3_Stream_sound_unticked_after_a_set_up_that_muted_obs_is_seen_as_no_sound()
    {
        // Set up with Stream sound ticked: both muted, the sound source in every scene. Then unticked.
        var look = await LookAt(SetUp(withSound: true));

        Assert.True(look.OwnSoundMuted);
        Assert.True(StreamObsLook.NoSoundOnStream(look, streamSound: false));

        // With Stream sound on and its source there, the stream has HeatCaller's sound.
        Assert.False(StreamObsLook.NoSoundOnStream(look, streamSound: true));
    }

    [Fact]
    public async Task BugHunt26_3_It_is_seen_on_a_second_pc_too_and_nothing_is_unmuted()
    {
        var obs = SetUp(withSound: true, samePc: false);

        var look = await LookAt(obs);

        Assert.False(look.TakesDesktopAudio);
        Assert.True(StreamObsLook.NoSoundOnStream(look, streamSound: false));
        Assert.All(obs.Asked, a => Assert.StartsWith("Get", a.Type));
    }

    [Theory]
    [InlineData("Desktop Audio")]
    [InlineData("Mic/Aux")]
    public async Task BugHunt26_3_Either_of_obss_own_sounds_unmuted_is_sound(string unmuted)
    {
        var obs = SetUp(withSound: false);
        obs.Muted[unmuted] = false;

        var look = await LookAt(obs);

        Assert.False(look.OwnSoundMuted);
        Assert.False(StreamObsLook.NoSoundOnStream(look, streamSound: false));
    }

    [Fact]
    public async Task BugHunt26_3_A_mute_obs_did_not_answer_is_not_known_and_says_nothing()
    {
        var unanswered = SetUp(withSound: false);
        unanswered.Silent.Add("GetInputMute");
        var look = await LookAt(unanswered);
        Assert.Null(look.OwnSoundMuted);
        Assert.False(StreamObsLook.NoSoundOnStream(look, streamSound: false));

        // An answer with no mute in it is no answer either.
        var odd = SetUp(withSound: false);
        odd.Muted.Remove("Mic/Aux");
        Assert.Null((await LookAt(odd)).OwnSoundMuted);

        var noSpecial = SetUp(withSound: false);
        noSpecial.Silent.Add("GetSpecialInputs");
        Assert.Null((await LookAt(noSpecial)).OwnSoundMuted);
    }

    [Fact]
    public async Task BugHunt26_3_Lookback_With_no_desktop_audio_and_no_mic_set_in_obs_muted_is_not_known()
    {
        // A club whose camera carries the sound: OBS has neither set. Nothing unmuted used to read as "muted".
        var obs = SetUp(withSound: false);
        obs.Special = new { desktop1 = (string?)null, desktop2 = (string?)null, mic1 = (string?)null, mic2 = (string?)null };

        var look = await LookAt(obs);

        Assert.Null(look.OwnSoundMuted);
        Assert.False(StreamObsLook.NoSoundOnStream(look, streamSound: false));
        Assert.DoesNotContain(obs.Asked, a => a.Type == "GetInputMute");

        // Only a mic set, and muted: that is known, and it is muted.
        var micOnly = SetUp(withSound: false);
        micOnly.Special = new { desktop1 = (string?)null, mic1 = "Mic/Aux" };
        Assert.True((await LookAt(micOnly)).OwnSoundMuted);

        // The rule by itself.
        Assert.Null(StreamObsLook.OwnSoundMutedFor(anyUnmuted: false, anyUnknown: false, inputs: 0));
        Assert.True(StreamObsLook.OwnSoundMutedFor(false, false, inputs: 1));
        Assert.Null(StreamObsLook.OwnSoundMutedFor(false, anyUnknown: true, inputs: 2));
        Assert.False(StreamObsLook.OwnSoundMutedFor(anyUnmuted: true, true, 2));
    }

    [Fact]
    public void BugHunt26_3_The_rule_is_pure_and_only_speaks_inside_heatcallers_collection()
    {
        var items = new Dictionary<string, IReadOnlyList<string>> { [ObsSetupPlan.Racing] = [ObsSetupPlan.CameraInput] };
        var noSource = new ObsLookResult(true, true, false, "", "", new ObsContents([ObsSetupPlan.Racing], items), OwnSoundMuted: true);

        // Stream sound on, OBS muted, and no HeatCaller sound source in the scenes: nothing to hear.
        Assert.True(StreamObsLook.NoSoundOnStream(noSource, streamSound: true));

        // The scenes not read: not known, so not said.
        Assert.False(StreamObsLook.NoSoundOnStream(noSource with { Contents = null }, streamSound: true));

        // The club's own collection: its sound is its own business.
        Assert.False(StreamObsLook.NoSoundOnStream(noSource with { CollectionCurrent = false }, streamSound: false));

        // The old five-part result still builds, and says nothing it doesn't know.
        var old = new ObsLookResult(true, true, false, "http://10.0.0.7:8080/overlay/auto", "");
        Assert.False(StreamObsLook.NoSoundOnStream(old, streamSound: false));
        Assert.Equal(ObsSetUpState.NotKnown, StreamObsLook.SetUpFor(old, streamSound: false));
    }
}
