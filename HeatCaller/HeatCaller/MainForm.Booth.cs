namespace HeatCaller;

public sealed partial class MainForm
{
    /// <summary>
    /// A line from the co-announcer's card, or HeatCaller's own line with
    /// "HeatCaller talks to the room" on: said in the co-host's voice
    /// (Voice → Cast) with a calmer delivery than the race calls.
    /// </summary>
    /// <remarks>
    /// WHY (2 Dec 2026, Asher: "proceed from step to step"; co-announcer plan
    /// step 5): step 4 said the card's lines in the announcer's own voice, so
    /// the room heard one person talking to themselves. HeatCaller now has
    /// the co-host's voice and a steadier delivery, and goes on screens as
    /// "HeatCaller". With no co-host voice picked for the engine in use, the
    /// announcer's voice reads it, as it does the co-host's half of an
    /// exchange - still calmer, and better than silence. The window has
    /// already checked the line against BoothLineRules, the part of the
    /// race and the names checked by ear; an empty line is refused here too.
    /// </remarks>
    private bool SayCoAnnouncerLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        // On screens and in the Announcer window's feed, so what HeatCaller
        // said can be seen - and corrected (step 6).
        // Dropped rather than heard late (lookback, 2 Dec 2026): see BoothRoomLines.Stamp.
        _announcer.SpeakReminder(line.Trim(), BoothRoomLines.CalmDelivery, _settings.CoHostVoice, showOnScreens: true, onAir: BoothRoomLines.Name,
            facts: BoothRoomLines.Stamp(_announcer.RaceFactsNow()),
            // Said with the Announcer names, as the race calls are (lookback, 2 Dec 2026).
            spokenText: BoothRoomLines.AsSpoken(line.Trim(), _profiles.All.Select(p => (p.DriverName ?? string.Empty, p.SpokenName ?? string.Empty))));
        return true;
    }
}
