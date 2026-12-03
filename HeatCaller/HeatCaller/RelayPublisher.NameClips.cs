using System.Net.Http.Headers;
using System.Text.Json;

namespace HeatCaller;

/// <summary>
/// Drivers' name clips on their way to the relay (3 Dec 2026, co-announcer
/// plan phase 3c) - see NameClips. One per badge, under the clip's key; the
/// relay gives the link only to that badge's own night page.
/// </summary>
public sealed partial class RelayPublisher
{
    /// <summary>
    /// The relay's clips for this club, badge to key, or null when it could
    /// not be asked (not set up, no network, an older relay).
    /// </summary>
    internal async Task<Dictionary<string, string>?> NameClipKeysAsync(CancellationToken cancel = default)
    {
        if (!CanUpload)
        {
            return null;
        }

        var target = _target;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{target.Root}/api/v1/c/{Uri.EscapeDataString(target.Club)}/names");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", target.Token);

            using var response = await UploadHttp.SendAsync(request, cancel).ConfigureAwait(false);

            return response.IsSuccessStatusCode
                ? NameKeysFrom(await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false))
                : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancel.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>The relay's {"names": {badge: key}}, real badges and keys only; null when it will not read.</summary>
    internal static Dictionary<string, string>? NameKeysFrom(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);

            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("names", out var names) || names.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var found = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var name in names.EnumerateObject())
            {
                if (DriverNight.IsADriverId(name.Name) && name.Value.ValueKind == JsonValueKind.String && NameClips.IsAKey(name.Value.GetString()))
                {
                    found[name.Name] = name.Value.GetString()!;
                }
            }

            return found;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Sends one driver's name clip. Null when it landed; otherwise why not, in the club's words.</summary>
    internal async Task<string?> UploadNameClipAsync(string badge, string key, byte[] mp3, CancellationToken cancel = default)
    {
        if (!CanUpload)
        {
            return "the relay isn't set up";
        }

        if (!DriverNight.IsADriverId(badge) || !NameClips.IsAKey(key) || mp3.Length == 0 || mp3.Length > NameClips.MaxBytes)
        {
            return "that clip can't be sent";
        }

        var target = _target;

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Put,
                $"{target.Root}/api/v1/c/{Uri.EscapeDataString(target.Club)}/name/{Uri.EscapeDataString(badge)}?key={key}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", target.Token);
            request.Content = new ByteArrayContent(mp3);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("audio/mpeg");

            using var response = await UploadHttp.SendAsync(request, cancel).ConfigureAwait(false);

            if (response.IsSuccessStatusCode)
            {
                return null;
            }

            var said = await ErrorFrom(response, cancel).ConfigureAwait(false);
            return (int)response.StatusCode == 404 && said is null
                ? "the relay does not keep name clips yet - redeploy it"
                : $"HTTP {(int)response.StatusCode}{(said is null ? string.Empty : " - " + said)}";
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancel.IsCancellationRequested)
        {
            return Plain(ex);
        }
    }

    /// <summary>Takes one driver's clip off the relay, or every clip with a null badge. True when it's gone.</summary>
    internal async Task<bool> RemoveNameClipsAsync(string? badge, CancellationToken cancel = default)
    {
        if (!CanUpload || (badge is not null && !DriverNight.IsADriverId(badge)))
        {
            return false;
        }

        var target = _target;
        var club = Uri.EscapeDataString(target.Club);

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Delete,
                badge is null ? $"{target.Root}/api/v1/c/{club}/names" : $"{target.Root}/api/v1/c/{club}/name/{Uri.EscapeDataString(badge)}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", target.Token);

            using var response = await UploadHttp.SendAsync(request, cancel).ConfigureAwait(false);

            // WHY (3 Dec 2026, review of phase 3c): the laptop now asks on
            // every pass until the clips are gone, from every start with the
            // tick off. A relay older than name clips answers 404 or 405 and
            // holds none, so that counts as gone rather than asking forever.
            return response.IsSuccessStatusCode || (int)response.StatusCode is 404 or 405;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancel.IsCancellationRequested)
        {
            return false;
        }
    }
}
