using System.Text.Json;

namespace HeatCaller;

/// <summary>
/// What HeatCaller's scene collection holds, as the once-a-minute look read
/// it (bug hunt 26 #2): its scenes, and the sources in each of HeatCaller's
/// own scenes.
/// </summary>
internal sealed record ObsContents(IReadOnlyList<string> Scenes, IReadOnlyDictionary<string, IReadOnlyList<string>> SceneItems)
{
    /// <summary>True when <paramref name="source"/> is in any of the scenes read.</summary>
    public bool HasAnywhere(string source) => SceneItems.Values.Any(list => list.Contains(source));
}

/// <summary>Whether OBS holds what Set up OBS makes (bug hunt 26 #2; StreamObsLook.SetUpFor).</summary>
internal enum ObsSetUpState
{
    /// <summary>OBS didn't say this time (the collection is in use but its scenes weren't read). Never to be read as "not set up".</summary>
    NotKnown,

    /// <summary>HeatCaller's scene collection isn't in OBS at all.</summary>
    NotSetUp,

    /// <summary>HeatCaller's collection is in OBS but OBS is showing another one. What it holds can't be read from here.</summary>
    NotInUse,

    /// <summary>HeatCaller's collection is in use, and scenes or sources Set up OBS makes are missing: a set-up that stopped half-way.</summary>
    PartMissing,

    /// <summary>HeatCaller's collection is in use and holds every scene and source Set up OBS makes.</summary>
    Whole,
}

/// <summary>What the Stream page's once-a-minute look at OBS found.</summary>
/// <param name="HasCollection">HeatCaller's own scene collection is in OBS. By itself this is NOT "set up" (bug hunt 26 #2): see StreamObsLook.SetUpFor.</param>
/// <param name="CollectionCurrent">It's the collection OBS is showing, so its scenes and sources can be used.</param>
/// <param name="TakesDesktopAudio">OBS's Desktop Audio is unmuted - every Windows ding goes on the stream. Only asked when OBS is on this PC.</param>
/// <param name="OverlayUrl">The address in HeatCaller's overlay source, or empty when there's none to read.</param>
/// <param name="CardUrl">The address in HeatCaller's opening and closing card, or empty when there's none to read.</param>
/// <param name="Contents">The scenes and sources in HeatCaller's collection, or null when it isn't the one in use or OBS didn't say (bug hunt 26 #2).</param>
/// <param name="OwnSoundMuted">
/// OBS's own sound (Desktop Audio and the mic) inside HeatCaller's collection:
/// true when every one of them is muted, false when any is unmuted, null when
/// the collection isn't in use or OBS didn't say (bug hunt 26 #3).
/// </param>
internal sealed record ObsLookResult(
    bool HasCollection,
    bool CollectionCurrent,
    bool TakesDesktopAudio,
    string OverlayUrl,
    string CardUrl = "",
    ObsContents? Contents = null,
    bool? OwnSoundMuted = null);

/// <summary>
/// THE ONCE-A-MINUTE LOOK AT OBS (28 Nov 2026, stream setup plan S3, S3.3,
/// S9.1). Gets only - nothing here changes OBS. The Stream page's lights
/// read it: "set up" is HeatCaller's scene collection being there, the
/// Sound light reads Desktop Audio's real mute state rather than a guess
/// (a wrong guess would be an amber light all night), and the overlay's
/// address is read so it can follow the laptop (S3.3).
///
/// Bug hunt 26 (30 Nov 2026) added what the collection holds (#2: "set up"
/// is the scenes and sources being there, SetUpFor) and whether OBS's own
/// sound is muted in it (#3: a stream with no sound at all, NoSoundOnStream).
/// </summary>
internal static class StreamObsLook
{
    private static readonly TimeSpan Ask = TimeSpan.FromSeconds(10);

    /// <summary>Null when OBS didn't answer the first question.</summary>
    internal static async Task<ObsLookResult?> LookAsync(IObsRequests obs, CancellationToken token)
    {
        var collections = await obs.RequestAsync("GetSceneCollectionList", null, Ask, token);

        if (!ObsJson.Succeeded(collections))
        {
            return null;
        }

        var data = ObsJson.Data(collections);
        var names = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("sceneCollections", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString() ?? string.Empty).ToList()
            : [];
        var current = ObsJson.Text(data, "currentSceneCollectionName") == ObsSetupPlan.Collection;
        var takes = false;
        bool? ownSoundMuted = null;

        // WHY (30 Nov 2026, bug hunt 26 #3): only Desktop Audio on this PC
        // was asked about. Set up OBS with Stream sound ticked mutes Desktop
        // Audio and the mic inside HeatCaller's collection, on this PC and a
        // second one alike; with Stream sound unticked afterwards nothing
        // plays into OBS at all and nothing here could see it. So inside
        // HeatCaller's collection the mic is asked about too (only when no
        // Desktop Audio is unmuted, which already answers it), and a second
        // PC is asked. Still Gets only: nothing is unmuted from here, because
        // that would put the room's music on the stream unasked.
        if (obs.ObsIsThisPc || current)
        {
            var special = ObsJson.Data(await obs.RequestAsync("GetSpecialInputs", null, Ask, token));

            if (special.ValueKind == JsonValueKind.Object)
            {
                var desktops = SpecialNames(special, "desktop");
                var anyUnmuted = false;
                var anyUnknown = false;

                foreach (var name in desktops)
                {
                    switch (await MutedAsync(obs, name, token))
                    {
                        case false:
                            anyUnmuted = true;
                            takes = obs.ObsIsThisPc;
                            break;
                        case null:
                            anyUnknown = true;
                            break;
                    }
                }

                var mics = SpecialNames(special, "mic").Except(desktops).ToList();

                if (current && !anyUnmuted)
                {
                    foreach (var name in mics)
                    {
                        switch (await MutedAsync(obs, name, token))
                        {
                            case false:
                                anyUnmuted = true;
                                break;
                            case null:
                                anyUnknown = true;
                                break;
                        }
                    }
                }

                if (current)
                {
                    // One unmuted settles it; otherwise an answer that didn't arrive leaves it not known.
                    // WHY (30 Nov 2026, bug hunt 26 #3, lookback): with no
                    // Desktop Audio and no mic set in OBS at all, nothing was
                    // found unmuted, so this said "muted" - a standing amber
                    // "OBS's own sound is muted" for a club whose camera
                    // carries the sound and never had either. Nothing to ask
                    // about is not known, not muted.
                    ownSoundMuted = OwnSoundMutedFor(anyUnmuted, anyUnknown, desktops.Count + mics.Count);
                }
            }
        }

        var overlay = string.Empty;
        var card = string.Empty;
        ObsContents? contents = null;

        if (current)
        {
            overlay = await UrlOfAsync(obs, ObsSetupPlan.OverlayInput, token);

            // WHY (28 Nov 2026, stream setup plan S3.3, look-back): the
            // opening and closing card is a page on the laptop too, but only
            // the overlay's address was read, so at a new venue's Wi-Fi
            // Starting soon, Be right back and That's it for tonight went blank.
            card = await UrlOfAsync(obs, ObsSetupPlan.CardInput, token);

            // Bug hunt 26 #2: what the collection really holds.
            contents = await ContentsAsync(obs, token);
        }

        return new ObsLookResult(names.Contains(ObsSetupPlan.Collection), current, takes, overlay, card, contents, ownSoundMuted);
    }

    /// <summary>
    /// Whether OBS's own sound (Desktop Audio and the mic) is muted, from
    /// what was asked: false as soon as one is unmuted; null (not known)
    /// when an answer didn't arrive, or when OBS has neither set at all
    /// (<paramref name="inputs"/> is 0), so there was nothing to ask about;
    /// true only when there is at least one and every one is muted. Pure.
    /// </summary>
    internal static bool? OwnSoundMutedFor(bool anyUnmuted, bool anyUnknown, int inputs) =>
        anyUnmuted ? false
        : anyUnknown || inputs == 0 ? (bool?)null
        : true;

    /// <summary>
    /// WHETHER OBS IS SET UP FOR HEATCALLER (30 Nov 2026, bug hunt 26 #2).
    /// Pure, over what the look read and the choice in force.
    ///
    /// WHY: "set up" was HeatCaller's scene collection being in OBS by name.
    /// A Set up OBS that stopped half-way leaves the collection there with
    /// scenes or sources missing; the next look read it as set up, the Camera
    /// and OBS light went green, and Go live skipped Set up OBS and went out
    /// on half-built scenes. Now it is Whole only when every scene and every
    /// source Set up OBS makes is there (ObsSetupPlan.Missing), with
    /// HeatCaller's sound counted only while Stream sound is on.
    ///
    /// An answer that didn't arrive is NotKnown, never "not set up": a club
    /// that is properly set up must not be set up again (or have its light
    /// go amber) because OBS was slow for one look. The caller keeps what it
    /// knew before on NotKnown.
    /// </summary>
    /// <param name="streamSound">Stream sound is ticked (AppSettings.StreamMixEnabled), so Set up OBS makes HeatCaller's sound source.</param>
    internal static ObsSetUpState SetUpFor(ObsLookResult look, bool streamSound)
    {
        if (!look.HasCollection && !look.CollectionCurrent)
        {
            return ObsSetUpState.NotSetUp;
        }

        if (!look.CollectionCurrent)
        {
            return ObsSetUpState.NotInUse;
        }

        if (look.Contents is not { } contents)
        {
            return ObsSetUpState.NotKnown;
        }

        return ObsSetupPlan.Missing(contents.Scenes, contents.SceneItems, streamSound).Count == 0
            ? ObsSetUpState.Whole
            : ObsSetUpState.PartMissing;
    }

    /// <summary>What Set up OBS would still have to add, in plain words; empty when nothing, or when the look couldn't say.</summary>
    internal static IReadOnlyList<string> MissingFor(ObsLookResult look, bool streamSound) =>
        look.CollectionCurrent && look.Contents is { } contents
            ? ObsSetupPlan.Missing(contents.Scenes, contents.SceneItems, streamSound)
            : [];

    /// <summary>
    /// THE STREAM HAS NO SOUND OF ITS OWN TO SEND (30 Nov 2026, bug hunt 26
    /// #3). Pure. True only when all of this is known: HeatCaller's scene
    /// collection is the one in use, every one of OBS's own sound inputs
    /// (Desktop Audio, the mic) is muted in it, and HeatCaller's sound isn't
    /// playing into it either - Stream sound is unticked (the mix is off, so
    /// the sound source has nothing to play even if it is still in the
    /// scenes), or it is ticked and the scenes hold no HeatCaller sound source.
    ///
    /// WHY: Set up OBS with Stream sound ticked mutes OBS's own sound, so
    /// only HeatCaller's mix goes out. Untick Stream sound afterwards and
    /// nothing goes out: the stream was silent while the Sound light was
    /// grey and the card said "OBS takes whatever sound it's set to".
    /// HeatCaller does not unmute OBS's sound to cure it - that would put
    /// the room's music, not marked safe to stream, on the stream unasked.
    /// It is for a light to say, and for the director to choose: tick
    /// Stream sound, or unmute Desktop Audio or the mic in OBS.
    ///
    /// Not seen from here: sound a source carries by itself (a camera with
    /// its own microphone, a source the club added). So this says OBS's own
    /// sound and HeatCaller's are both off, which a light should word as
    /// "may have no sound" unless it knows more.
    /// </summary>
    /// <param name="streamSound">Stream sound is ticked and the mix is running.</param>
    internal static bool NoSoundOnStream(ObsLookResult look, bool streamSound)
    {
        if (!look.CollectionCurrent || look.OwnSoundMuted != true)
        {
            return false;
        }

        if (!streamSound)
        {
            return true;
        }

        // Stream sound is on: silent only when the scenes are known to hold no HeatCaller sound source.
        return look.Contents is { } contents && !contents.HasAnywhere(ObsSetupPlan.SoundInput);
    }

    /// <summary>
    /// The scenes of the collection in use and the sources in each of
    /// HeatCaller's own scenes: one GetSceneList and one GetSceneItemList a
    /// scene (eight Gets at most). Null when any of them didn't answer with
    /// a list - "not known", never "empty".
    /// </summary>
    private static async Task<ObsContents?> ContentsAsync(IObsRequests obs, CancellationToken token)
    {
        if (Names(await obs.RequestAsync("GetSceneList", null, Ask, token), "scenes", "sceneName") is not { } scenes)
        {
            return null;
        }

        var items = new Dictionary<string, IReadOnlyList<string>>();

        foreach (var scene in scenes.Where(s => ObsSetupPlan.AllScenes.Contains(s)))
        {
            if (Names(await obs.RequestAsync("GetSceneItemList", new { sceneName = scene }, Ask, token), "sceneItems", "sourceName") is not { } sources)
            {
                return null;
            }

            items[scene] = sources;
        }

        return new ObsContents(scenes, items);
    }

    /// <summary>One string field of each object in an answer's array, or null when the request failed or the answer has no such array.</summary>
    private static IReadOnlyList<string>? Names(JsonElement? answer, string array, string field)
    {
        if (!ObsJson.Succeeded(answer)
            || ObsJson.Data(answer) is not { ValueKind: JsonValueKind.Object } data
            || !data.TryGetProperty(array, out var list)
            || list.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        return list.EnumerateArray().Select(e => ObsJson.Text(e, field)).Where(s => s.Length > 0).ToList();
    }

    /// <summary>GetSpecialInputs' names that are set and whose key starts with <paramref name="prefix"/> ("desktop", "mic").</summary>
    private static List<string> SpecialNames(JsonElement special, string prefix) =>
        special.EnumerateObject()
            .Where(p => p.Name.StartsWith(prefix, StringComparison.Ordinal) && p.Value.ValueKind == JsonValueKind.String)
            .Select(p => p.Value.GetString() ?? string.Empty)
            .Where(n => n.Length > 0)
            .Distinct()
            .ToList();

    /// <summary>Whether one input is muted, or null when OBS didn't say.</summary>
    private static async Task<bool?> MutedAsync(IObsRequests obs, string inputName, CancellationToken token)
    {
        var mute = ObsJson.Data(await obs.RequestAsync("GetInputMute", new { inputName }, Ask, token));

        if (mute.ValueKind != JsonValueKind.Object || !mute.TryGetProperty("inputMuted", out var muted))
        {
            return null;
        }

        return muted.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => (bool?)null,
        };
    }

    /// <summary>A browser source's address, or empty when OBS has no such source or no address in it.</summary>
    private static async Task<string> UrlOfAsync(IObsRequests obs, string inputName, CancellationToken token)
    {
        var settings = ObsJson.Data(await obs.RequestAsync("GetInputSettings", new { inputName }, Ask, token));

        return settings.ValueKind == JsonValueKind.Object && settings.TryGetProperty("inputSettings", out var inside)
            ? ObsJson.Text(inside, "url")
            : string.Empty;
    }
}
