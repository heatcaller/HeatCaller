namespace HeatCaller;

public sealed partial class MainForm
{
    /// <summary>
    /// Say It on the co-announcer's card: the line to the room, in the
    /// announcer's voice for now.
    /// </summary>
    /// <remarks>
    /// WHY (2 Dec 2026, Asher: "proceed from step to step"; co-announcer plan
    /// step 4): the card works before the co-announcer has a voice of its
    /// own. Step 5 moves this to the Co-host voice and the HeatCaller name.
    /// The window has already checked the line against BoothLineRules and the
    /// part of the race; an empty line is refused here too.
    /// </remarks>
    private bool SayCoAnnouncerLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        _announcer.SpeakReminder(line.Trim(), onAir: "Co-announcer");
        return true;
    }
}
