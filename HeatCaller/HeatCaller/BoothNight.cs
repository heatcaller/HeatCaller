using System.Text.Json;

namespace HeatCaller;

/// <summary>
/// The co-announcer's night, counted: what it said to the room, what the
/// announcer did with its cards, the hand-overs and the corrections, and the
/// announcer's three answers after the last race. Kept on this PC, one file
/// a night (<see cref="BoothNightStore"/>). Holds no driver's name.
/// </summary>
/// <remarks>
/// WHY (3 Dec 2026, co-announcer plan phase 5, Asher: "it's time to build
/// the 2.0 plan using the build it skill"): plan section 12 measures the
/// co-announcer by these. Before, HandedOverTonight and CorrectionsTonight
/// were counted and never shown, a second correction went only to the
/// console, and nothing else was counted at all, so a beta night left
/// nothing behind to judge it by. Sending it to Asher is held for him: it
/// stays on this PC until he decides how it travels.
/// </remarks>
internal sealed class BoothNight
{
    /// <summary>The race night (6am to 6am), as yyyy-MM-dd.</summary>
    public string Night { get; set; } = string.Empty;

    /// <summary>HeatCaller's own lines said to the room, Say It and Correction included.</summary>
    public int RoomLines { get; set; }

    /// <summary>Room lines said while the race was the human's (the start, the closing laps, the finish). Should be none.</summary>
    public int SaidInSilentPhase { get; set; }

    /// <summary>Room lines started while the announcer was talking. Should be none.</summary>
    public int StartedOverTheAnnouncer { get; set; }

    /// <summary>"Correction: ..." lines said. One a night is honest; more is a fault (plan section 8).</summary>
    public int Corrections { get; set; }

    /// <summary>Presses of You Take It.</summary>
    public int HandOvers { get; set; }

    /// <summary>Races that reached the finish tonight with the booth on.</summary>
    public int Races { get; set; }

    /// <summary>Of those, the ones HeatCaller had at the finish (You Take It).</summary>
    public int RacesHandedOver { get; set; }

    /// <summary>Say It per kind of card.</summary>
    public Dictionary<string, int> SaidIt { get; set; } = new();

    /// <summary>Not Now per kind of card.</summary>
    public Dictionary<string, int> NotNow { get; set; } = new();

    /// <summary>Cards that went by themselves, unused, per kind: no longer true, or out of time.</summary>
    public Dictionary<string, int> Faded { get; set; } = new();

    /// <summary>Cards taken away because the announcer said it first, per kind.</summary>
    public Dictionary<string, int> Covered { get; set; } = new();

    /// <summary>Did HeatCaller help tonight: one of <see cref="HelpedChoices"/>, or null before it's answered.</summary>
    public string? Helped { get; set; }

    /// <summary>Did it get in the way: one of <see cref="InTheWayChoices"/>, or null.</summary>
    public string? GotInTheWay { get; set; }

    /// <summary>What was missing, in the announcer's own words.</summary>
    public string? Missing { get; set; }

    /// <summary>Asked only after a night mostly on You Take It: would help finding someone for the mic be useful. "Yes", "No" or null.</summary>
    public string? WantsMicHelp { get; set; }

    /// <summary>When the questions were answered (or put away for the night).</summary>
    public DateTime? AnsweredUtc { get; set; }

    public static readonly string[] HelpedChoices = { "Yes", "A little", "No" };

    public static readonly string[] InTheWayChoices = { "No", "A little", "Yes" };

    /// <summary>The kinds of card the counts are kept by, in words.</summary>
    public static string KindOf(NudgeKind kind) => kind switch
    {
        NudgeKind.NeverNamed => "Not named yet",
        NudgeKind.FirstsAndHistory => "Firsts and history",
        NudgeKind.Stakes => "What's at stake",
        NudgeKind.FarSide => "Moving up",
        NudgeKind.ComingUp => "Coming up",
        NudgeKind.RecordComing => "Record on the way",
        NudgeKind.HumansSlip => "Your slip",
        NudgeKind.Housekeeping => "The night's running",
        _ => "Live",
    };

    /// <summary>A line of the brief, or of the after-the-flag card.</summary>
    public const string BriefLine = "Brief";

    public static void Add(Dictionary<string, int> counts, string kind) =>
        counts[kind] = (counts.TryGetValue(kind, out var n) ? n : 0) + 1;

    /// <summary>One fewer: a Not Now that was brought back (6 Dec 2026, Asher, iPad Announcer plan U3). Never below nothing.</summary>
    public static void Take(Dictionary<string, int> counts, string kind)
    {
        if (!counts.TryGetValue(kind, out var n))
        {
            return;
        }

        if (n <= 1)
        {
            counts.Remove(kind);
        }
        else
        {
            counts[kind] = n - 1;
        }
    }

    /// <summary>A room line went out: counted, and against the rules it should never break.</summary>
    public void RoomLine(bool silentPhase, bool announcerTalking)
    {
        RoomLines++;

        if (silentPhase)
        {
            SaidInSilentPhase++;
        }

        if (announcerTalking)
        {
            StartedOverTheAnnouncer++;
        }
    }

    /// <summary>A race reached the finish, with HeatCaller holding it or not.</summary>
    public void RaceRun(bool handedOver)
    {
        Races++;

        if (handedOver)
        {
            RacesHandedOver++;
        }
    }

    /// <summary>
    /// The card's line about tonight: what a human should see without
    /// asking. Empty before HeatCaller has done anything.
    /// </summary>
    public string Summary()
    {
        var parts = new List<string>();

        if (RoomLines > 0)
        {
            parts.Add(Plural.Of(RoomLines, "line") + " to the room");
        }

        if (Corrections > 0)
        {
            parts.Add(Plural.Of(Corrections, "correction"));
        }

        if (HandOvers > 0)
        {
            parts.Add(HandOvers == 1 ? "handed over once" : $"handed over {HandOvers} times");
        }

        var said = SaidIt.Values.Sum();

        if (said > 0)
        {
            parts.Add($"{said} said from the card");
        }

        if (parts.Count == 0)
        {
            return string.Empty;
        }

        var line = "Tonight: " + string.Join(", ", parts) + ".";

        // The faults, said plainly: the counts that should stay at nought.
        if (BoothCorrections.IsAFault(Corrections))
        {
            line += " More than one correction means HeatCaller spoke when it shouldn't have been sure.";
        }

        if (StartedOverTheAnnouncer > 0)
        {
            line += $" It started {Plural.Of(StartedOverTheAnnouncer, "line")} while you were talking.";
        }

        if (SaidInSilentPhase > 0)
        {
            line += $" It said {Plural.Of(SaidInSilentPhase, "line")} while the race was yours.";
        }

        return line;
    }

    /// <summary>
    /// Whether to ask the three questions now: the night's racing is done
    /// (a race was run, none is left to run and none is on track), and they
    /// haven't been answered tonight.
    /// </summary>
    public bool TimeToAsk(bool racesLeft, bool raceOnTrack) =>
        Races > 0 && !racesLeft && !raceOnTrack && AnsweredUtc is null;

    /// <summary>
    /// Whether to ask about help finding someone for the mic: HeatCaller had
    /// more than half of tonight's races (plan section 8: You Take It is for
    /// stepping away, not for running a night with nobody on the mic).
    /// </summary>
    public bool AskAboutTheMic => Races > 0 && RacesHandedOver * 2 > Races;
}

/// <summary>
/// One file a night under the data folder's "booth-nights", named by the
/// night. Read back after a restart, so a night's counts survive it.
/// </summary>
internal static class BoothNightStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string Folder => Path.Combine(AppPaths.Root, "booth-nights");

    public static string FileFor(string night) => Path.Combine(Folder, night + ".json");

    /// <summary>The night as kept, or a new one when nothing is kept (or the file can't be read).</summary>
    public static BoothNight Load(string night)
    {
        try
        {
            var file = FileFor(night);

            if (File.Exists(file) && JsonSerializer.Deserialize<BoothNight>(File.ReadAllText(file)) is { } kept && kept.Night == night)
            {
                return kept;
            }
        }
        catch (Exception)
        {
            // A damaged file starts the night's counts again; it never stops the booth.
        }

        return new BoothNight { Night = night };
    }

    /// <summary>Keeps the night. False when it couldn't be written.</summary>
    public static bool Save(BoothNight night)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            return SafeFile.WriteAllText(FileFor(night.Night), JsonSerializer.Serialize(night, Options));
        }
        catch (Exception)
        {
            return false;
        }
    }
}
