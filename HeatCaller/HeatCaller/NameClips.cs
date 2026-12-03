using System.Security.Cryptography;
using System.Text;

namespace HeatCaller;

/// <summary>
/// What a driver's phone said about how HeatCaller says their name: right,
/// or not quite, for the clip with this key, and when. Kept on the driver's
/// profile (DriverProfile.NameFamily).
/// </summary>
public sealed class NameFamilySays
{
    /// <summary><see cref="NameClips.Right"/> or <see cref="NameClips.NotQuite"/>.</summary>
    public string Verdict { get; set; } = string.Empty;

    /// <summary>The clip's key - see <see cref="NameClips.Key"/>. An answer on another key is about an old clip.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>When the phone sent it.</summary>
    public DateTime AtUtc { get; set; }
}

/// <summary>
/// Drivers checking how their name is said (co-announcer plan, phase 3c),
/// as pure rules: the clip's key, which clips to send the relay or take
/// away, and what a family's answer means for the room.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"; plan phase 3c): the family knows how their
/// child's name is said, and the desk can't check every name by ear before
/// the first heat. A clip of the name in the room's voice goes to the
/// driver's own night page with "That's right" and "Not quite". A yes never
/// lets a name reach the room - only the desk's own check does that - but a
/// "not quite" keeps the co-announcer off the name until the desk has heard
/// it again, so the room isn't told a name the family says is wrong.
/// </remarks>
internal static class NameClips
{
    /// <summary>The family says the clip is right.</summary>
    public const string Right = "right";

    /// <summary>The family says the clip is not quite right.</summary>
    public const string NotQuite = "notquite";

    /// <summary>The longest clip sent: a name is a second or two.</summary>
    public const int MaxBytes = 256 * 1024;

    /// <summary>
    /// The clip's key: 12 hex characters over the words the room hears and
    /// the voice that says them, so a respelling or a new voice makes a new
    /// clip and leaves old answers behind.
    /// </summary>
    public static string Key(string heard, string voiceKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{(heard ?? string.Empty).Trim()}\n{voiceKey ?? string.Empty}"));
        return Convert.ToHexString(bytes, 0, 6).ToLowerInvariant();
    }

    /// <summary>Whether this is a clip key's shape: 12 lower-case hex characters.</summary>
    public static bool IsAKey(string? key) =>
        key is { Length: 12 } && key.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    /// <summary>The key for a driver's name as the room hears it now.</summary>
    public static string KeyNow(DriverProfile driver, NameEar ear) =>
        Key(NameChecks.HeardNow(driver, ear), ear.VoiceKey());

    /// <summary>The badges whose clip the relay doesn't have, or has for other words or another voice.</summary>
    public static IReadOnlyList<(string Badge, string Key)> ToSend(IEnumerable<(string Badge, string Key)> wanted, IReadOnlyDictionary<string, string> held) =>
        wanted.Where(w => !held.TryGetValue(w.Badge, out var key) || !string.Equals(key, w.Key, StringComparison.Ordinal))
            .GroupBy(w => w.Badge, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();

    /// <summary>The badges the relay has a clip for that nobody wants tonight.</summary>
    public static IReadOnlyList<string> ToRemove(IEnumerable<(string Badge, string Key)> wanted, IReadOnlyDictionary<string, string> held)
    {
        var keep = wanted.Select(w => w.Badge).ToHashSet(StringComparer.Ordinal);
        return held.Keys.Where(b => !keep.Contains(b)).OrderBy(b => b, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// The family's answer for the clip the room would hear now, or null
    /// when there is none or it was about an old clip.
    /// </summary>
    public static NameFamilySays? Current(DriverProfile? driver, string keyNow) =>
        driver?.NameFamily is { } said && string.Equals(said.Key, keyNow, StringComparison.Ordinal) && said.Verdict is Right or NotQuite
            ? said
            : null;

    /// <summary>
    /// A family's "not quite" still stands: it is about the clip the room
    /// would hear now, and the desk hasn't marked the name right since.
    /// </summary>
    public static bool NotQuiteStands(DriverProfile? driver, string keyNow) =>
        Current(driver, keyNow) is { Verdict: NotQuite } said
        && (driver!.NameHeard is not { } mark || mark.CheckedUtc < said.AtUtc);

    /// <summary>What Check Names shows for the family's answer: "Right", "Not quite", or nothing.</summary>
    public static string Words(DriverProfile? driver, string keyNow) => Current(driver, keyNow)?.Verdict switch
    {
        Right => "Right",
        NotQuite => "Not quite",
        _ => string.Empty,
    };

    /// <summary>The answer a phone sent, if it is one: a verdict and a key.</summary>
    public static NameFamilySays? Read(string verdict, string key, DateTime atUtc) =>
        verdict is Right or NotQuite && IsAKey(key) ? new NameFamilySays { Verdict = verdict, Key = key, AtUtc = atUtc } : null;

    /// <summary>
    /// Keeps a family's answer on the driver with this transponder, as a
    /// copy of the profile (as NameChecks.KeepOn does). False when the
    /// driver has gone.
    /// </summary>
    public static bool KeepOn(ProfileStore store, string transponder, NameFamilySays said)
    {
        if (store.Get(transponder) is not { } profile)
        {
            return false;
        }

        var copy = System.Text.Json.JsonSerializer.Deserialize<DriverProfile>(System.Text.Json.JsonSerializer.Serialize(profile));

        if (copy is null)
        {
            return false;
        }

        copy.NameFamily = said;
        store.Upsert(copy);
        return true;
    }
}
