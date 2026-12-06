namespace HeatCaller;

/// <summary>
/// The rules for the announcer's ear: the private earpiece HeatCaller
/// whispers nudges into (co-announcer plan, phase 2 step 4).
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): a nudge in the ear is only safe if it can
/// never reach the speakers. So the ear is a device picked by its Windows id,
/// and it is refused - not swapped for the default - when it is missing or
/// is the speakers' own output. A nudge talked over the human is lost, so
/// they go in at a breath, the name first, and no more than one every 8 s,
/// and never in the parts of the race the human must be left alone in.
/// </remarks>
internal static class EarRules
{
    /// <summary>The least time between two nudges in the ear.</summary>
    public static readonly TimeSpan LeastGap = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Whether a race card may be offered to the ear now: only in the parts
    /// of the race that are for nudges, and not while Quiet is on or
    /// HeatCaller has the race.
    /// </summary>
    /// <remarks>
    /// WHY (3 Dec 2026, lookback of the co-announcer phases): Quiet is for
    /// a protest, an injury or a parent at the stand (plan section 8) and
    /// silences the co-announcer until pressed again, but the earpiece kept
    /// saying cards through it. With You Take It the human isn't calling
    /// the race, so a nudge to them is chatter.
    /// </remarks>
    public static bool MayOffer(HumanRole role, bool quiet, bool takenOver) =>
        !quiet && !takenOver && role is HumanRole.Nudges or HumanRole.SpotterOnly;

    /// <summary>The ear picker's first choice: nothing goes to an ear.</summary>
    public const string NoEar = "No earpiece";

    /// <summary>Why the ear can't be used when it is the output the speakers play from.</summary>
    /// <remarks>
    /// WHY (6 Dec 2026, Asher, looking at the 2.0 preview's Announcer
    /// screen): it said "The earpiece is the speakers' output, so the room
    /// would hear it. Pick another output.", which is right but doesn't say
    /// why HeatCaller thinks so: it takes Windows' default output to be the
    /// speakers, since its voice plays there. Now it says so, and the two
    /// ways out.
    /// </remarks>
    public const string SpeakersLine =
        "This is Windows' default output, where HeatCaller's voice plays, so the room would hear the nudges. Pick another output, or make the speakers the default in Windows.";

    /// <summary>Shown under the ear picker when the mic and the ear look like one Bluetooth headset.</summary>
    public const string BluetoothWarning =
        "The mic and the earpiece look like one Bluetooth headset. Its sound drops to phone-call quality while its mic is open. Use a wired earpiece, or a mic of its own.";

    /// <summary>
    /// Why the chosen ear can't be used, in the words the Announcer window
    /// shows, or null when it can. Never falls back to another output.
    /// </summary>
    /// <param name="earId">The ear's saved Windows id; empty for none.</param>
    /// <param name="outputs">The outputs plugged in now.</param>
    /// <param name="speakersId">The output the speakers play from (Windows' default), or null if unknown.</param>
    public static string? WhyNotUsable(string? earId, IReadOnlyList<SoundDevice> outputs, string? speakersId)
    {
        if (string.IsNullOrWhiteSpace(earId))
        {
            return "No earpiece picked.";
        }

        if (!outputs.Any(o => string.Equals(o.Id, earId, StringComparison.OrdinalIgnoreCase)))
        {
            return "The earpiece isn't plugged in. Nothing goes to the ear until it is.";
        }

        if (speakersId is not null && string.Equals(earId, speakersId, StringComparison.OrdinalIgnoreCase))
        {
            return SpeakersLine;
        }

        return null;
    }

    /// <summary>
    /// Whether a nudge may go in the ear now: at a breath, or with the human
    /// quiet; never in a silent part; never within 8 s of the last.
    /// </summary>
    public static bool MayNudge(HumanRole role, bool humanTalking, bool atABreath, DateTime? lastNudgeUtc, DateTime nowUtc) =>
        role is HumanRole.Nudges or HumanRole.SpotterOnly or HumanRole.EarGapsOnly
        && (!humanTalking || atABreath)
        && (lastNudgeUtc is not { } last || nowUtc - last >= LeastGap);

    /// <summary>
    /// The nudge as said in the ear: the driver's name first, so the human
    /// can start saying it before the rest arrives, then the short line.
    /// </summary>
    public static string Words(string? name, string line)
    {
        line = line.Trim();
        if (string.IsNullOrWhiteSpace(name) || line.StartsWith(name, StringComparison.OrdinalIgnoreCase))
        {
            return line;
        }

        return $"{name.Trim()}. {line}";
    }

    /// <summary>
    /// True when the mic and the ear look like one Bluetooth headset. Its
    /// sound drops to phone-call quality the moment its mic is opened, and
    /// the ear goes with it.
    /// </summary>
    public static bool SameBluetoothHeadset(string? micName, string? earName)
    {
        if (string.IsNullOrWhiteSpace(micName) || string.IsNullOrWhiteSpace(earName))
        {
            return false;
        }

        static bool LooksBluetooth(string n) =>
            n.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Headset", StringComparison.OrdinalIgnoreCase) && n.Contains("AG Audio", StringComparison.OrdinalIgnoreCase);

        if (!LooksBluetooth(micName) && !LooksBluetooth(earName))
        {
            return false;
        }

        return string.Equals(DeviceBase(micName), DeviceBase(earName), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The headset's own name inside Windows' "Headset (Jabra Evolve 65 Hands-Free)" wording.</summary>
    internal static string DeviceBase(string name)
    {
        var inner = name;
        int open = name.IndexOf('(');
        int close = name.LastIndexOf(')');
        if (open >= 0 && close > open)
        {
            inner = name[(open + 1)..close];
        }

        foreach (var tail in new[] { "Hands-Free AG Audio", "Hands-Free", "Stereo", "Bluetooth" })
        {
            inner = inner.Replace(tail, string.Empty, StringComparison.OrdinalIgnoreCase);
        }

        return inner.Trim();
    }
}
