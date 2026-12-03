namespace HeatCaller;

/// <summary>
/// A driver's name as it was heard and confirmed right: the exact words
/// the room was going to hear, in which voice, when, and where it was
/// checked. Kept on the driver's profile (DriverProfile.NameHeard).
/// </summary>
public sealed class NameHeardRight
{
    /// <summary>The words that were heard, as the room hears them (after any shortening for an online voice).</summary>
    public string Heard { get; set; } = string.Empty;

    /// <summary>The voice that said them - see <see cref="NameChecks.VoiceKey"/>.</summary>
    public string Voice { get; set; } = string.Empty;

    /// <summary>When it was confirmed.</summary>
    public DateTime CheckedUtc { get; set; }

    /// <summary>Where it was confirmed: "Name Check" or "Driver profile".</summary>
    public string Where { get; set; } = string.Empty;
}

/// <summary>
/// How the app hears a name: the words the room would hear for a spoken
/// name, and which voice is speaking. Handed to the windows that can mark
/// a name heard right, so they never need the announcer itself.
/// </summary>
/// <param name="HeardAs">The words the room hears for a spoken name - AnnouncementService.NameAsTheRoomHearsIt.</param>
/// <param name="VoiceKey">The voice speaking now - <see cref="NameChecks.VoiceKey"/> of the club's voice.</param>
internal sealed record NameEar(Func<string, string> HeardAs, Func<string> VoiceKey);

/// <summary>
/// The "heard and right" mark on a driver's name (plans/co-announcer-plan.md,
/// section 10), as pure rules.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "do step 2"): getting a child's name wrong in
/// front of their family is the mistake a club announcer never lives down,
/// and a machine voice getting it wrong twice a heat is worse. Name Check
/// could read every name, but nothing remembered which ones somebody had
/// listened to and found right, so the co-announcer could not tell a
/// checked name from a guess.
///
/// The mark keeps the words and the voice it was heard in, and only counts
/// while both still match. So a new respelling, a different voice, or a
/// change in how the name is shortened for an online voice all clear it,
/// with nothing having to remember to clear it.
/// </remarks>
internal static class NameChecks
{
    /// <summary>Where a mark set in the Name Check window says it came from.</summary>
    public const string FromNameCheck = "Name Check";

    /// <summary>Where a mark set on a driver's profile says it came from.</summary>
    public const string FromProfile = "Driver profile";

    /// <summary>
    /// Which voice a name is heard in: the engine and the voice chosen in it,
    /// so a name checked in one voice is not taken as checked in another.
    /// </summary>
    public static string VoiceKey(VoiceProfile? voice)
    {
        if (voice is null)
        {
            return string.Empty;
        }

        var engine = voice.EffectiveEngine;

        if (engine == VoiceEngine.Kokoro)
        {
            var name = string.IsNullOrWhiteSpace(voice.KokoroVoiceName) ? KokoroSpeech.DefaultVoice : voice.KokoroVoiceName.Trim();
            return $"kokoro:{name}";
        }

        return engine switch
        {
            VoiceEngine.ElevenLabs => $"elevenlabs:{voice.VoiceId?.Trim()}",

            // The relay's fingerprint too: re-tuning a voice on the relay can
            // change how a name comes out.
            VoiceEngine.HeatCaller => $"heatcaller:{voice.HeatCallerVoice?.Trim()}:{voice.HeatCallerRev?.Trim()}",
            _ => engine.ToString(),
        };
    }

    /// <summary>A new mark for the words <paramref name="heard"/> in <paramref name="voiceKey"/>, now.</summary>
    public static NameHeardRight Mark(string heard, string voiceKey, DateTime utc, string where) => new()
    {
        Heard = (heard ?? string.Empty).Trim(),
        Voice = voiceKey ?? string.Empty,
        CheckedUtc = utc,
        Where = where,
    };

    /// <summary>
    /// True when the driver's name has been heard and confirmed right in the
    /// words and the voice the room would hear now.
    /// </summary>
    /// <param name="driver">The driver.</param>
    /// <param name="heard">The words the room would hear for them now - <see cref="HeardNow"/>.</param>
    /// <param name="voiceKey">The voice speaking now.</param>
    /// <remarks>
    /// WHY (3 Dec 2026, co-announcer plan phase 3c, after its lookback): a
    /// family's "not quite" on the clip the room would hear, sent after the
    /// desk's mark, takes the name back to not checked until the desk hears
    /// it again - the room isn't told a name the family says is wrong.
    /// </remarks>
    public static bool IsHeardRight(DriverProfile? driver, string heard, string voiceKey) =>
        driver?.NameHeard is { } mark
        && mark.Heard.Length > 0
        && string.Equals(mark.Heard, (heard ?? string.Empty).Trim(), StringComparison.Ordinal)
        && string.Equals(mark.Voice, voiceKey ?? string.Empty, StringComparison.Ordinal)
        && !NameClips.NotQuiteStands(driver, NameClips.Key(heard ?? string.Empty, voiceKey ?? string.Empty));

    /// <summary>The words the room would hear for this driver now: their spoken name, through the ear.</summary>
    public static string HeardNow(DriverProfile driver, NameEar ear) =>
        ear.HeardAs((driver.SpokenName ?? string.Empty).Trim()).Trim();

    /// <summary>True when the driver's name is heard right now, by this ear.</summary>
    public static bool IsHeardRight(DriverProfile? driver, NameEar ear) =>
        driver is not null && IsHeardRight(driver, HeardNow(driver, ear), ear.VoiceKey());

    /// <summary>
    /// Tonight's drivers whose names have not been heard right, in the order
    /// given, each once. A driver with nothing to say is left out: Name
    /// Check shows them, and there is no name to hear.
    /// </summary>
    public static IReadOnlyList<DriverProfile> NotHeardRight(IEnumerable<DriverProfile?>? tonight, NameEar ear)
    {
        var left = new List<DriverProfile>();

        if (tonight is null)
        {
            return left;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var voice = ear.VoiceKey();

        foreach (var driver in tonight)
        {
            if (driver is null || string.IsNullOrWhiteSpace(driver.SpokenName))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(driver.Transponder) && !seen.Add(driver.Transponder.Trim()))
            {
                continue;
            }

            if (!IsHeardRight(driver, HeardNow(driver, ear), voice))
            {
                left.Add(driver);
            }
        }

        return left;
    }

    /// <summary>
    /// Keeps a mark on the driver with this transponder. A copy is saved, as
    /// the profile dialog saves one, so the store sees an edit rather than
    /// its own object changed under it. Nothing happens for a driver who has
    /// gone.
    /// </summary>
    public static void KeepOn(ProfileStore store, string transponder, NameHeardRight mark)
    {
        if (store.Get(transponder) is not { } profile)
        {
            return;
        }

        var copy = System.Text.Json.JsonSerializer.Deserialize<DriverProfile>(System.Text.Json.JsonSerializer.Serialize(profile));

        if (copy is null)
        {
            return;
        }

        copy.NameHeard = mark;
        store.Upsert(copy);
    }

    /// <summary>
    /// The line on the Announcer window: "4 names not checked yet. Check
    /// them now." Empty when every name is checked.
    /// </summary>
    public static string Reminder(int notChecked) => notChecked switch
    {
        <= 0 => string.Empty,
        1 => "1 name not checked yet. Check it now.",
        _ => $"{notChecked} names not checked yet. Check them now.",
    };
}
