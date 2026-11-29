using System.Text.Json;

namespace HeatCaller;

/// <summary>What the Stream page's once-a-minute look at OBS found.</summary>
/// <param name="HasCollection">HeatCaller's own scene collection is in OBS: "set up".</param>
/// <param name="CollectionCurrent">It's the collection OBS is showing, so its scenes and sources can be used.</param>
/// <param name="TakesDesktopAudio">OBS's Desktop Audio is unmuted - every Windows ding goes on the stream. Only asked when OBS is on this PC.</param>
/// <param name="OverlayUrl">The address in HeatCaller's overlay source, or empty when there's none to read.</param>
/// <param name="CardUrl">The address in HeatCaller's opening and closing card, or empty when there's none to read.</param>
internal sealed record ObsLookResult(bool HasCollection, bool CollectionCurrent, bool TakesDesktopAudio, string OverlayUrl, string CardUrl = "");

/// <summary>
/// THE ONCE-A-MINUTE LOOK AT OBS (28 Nov 2026, stream setup plan S3, S3.3,
/// S9.1). Gets only - nothing here changes OBS. The Stream page's lights
/// read it: "set up" is HeatCaller's scene collection being there, the
/// Sound light reads Desktop Audio's real mute state rather than a guess
/// (a wrong guess would be an amber light all night), and the overlay's
/// address is read so it can follow the laptop (S3.3).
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

        if (obs.ObsIsThisPc)
        {
            var special = ObsJson.Data(await obs.RequestAsync("GetSpecialInputs", null, Ask, token));

            if (special.ValueKind == JsonValueKind.Object)
            {
                var desktops = special.EnumerateObject()
                    .Where(p => p.Name.StartsWith("desktop", StringComparison.Ordinal) && p.Value.ValueKind == JsonValueKind.String)
                    .Select(p => p.Value.GetString() ?? string.Empty)
                    .Where(n => n.Length > 0)
                    .ToList();

                foreach (var name in desktops)
                {
                    var mute = ObsJson.Data(await obs.RequestAsync("GetInputMute", new { inputName = name }, Ask, token));

                    if (mute.ValueKind == JsonValueKind.Object && mute.TryGetProperty("inputMuted", out var muted) && muted.ValueKind == JsonValueKind.False)
                    {
                        takes = true;
                    }
                }
            }
        }

        var overlay = string.Empty;
        var card = string.Empty;

        if (current)
        {
            overlay = await UrlOfAsync(obs, ObsSetupPlan.OverlayInput, token);

            // WHY (28 Nov 2026, stream setup plan S3.3, look-back): the
            // opening and closing card is a page on the laptop too, but only
            // the overlay's address was read, so at a new venue's Wi-Fi
            // Starting soon, Be right back and That's it for tonight went blank.
            card = await UrlOfAsync(obs, ObsSetupPlan.CardInput, token);
        }

        return new ObsLookResult(names.Contains(ObsSetupPlan.Collection), current, takes, overlay, card);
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
