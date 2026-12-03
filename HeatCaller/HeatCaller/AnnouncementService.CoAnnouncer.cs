namespace HeatCaller;

/// <summary>
/// "You take it" on the Announcer window: HeatCaller carries the race with
/// the full race call, in the co-host's voice, until "I'm back".
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "proceed from step to step"; co-announcer plan
/// section 8, step 6): the club announcer is often also the race director
/// or the one fixing a transponder. The full race call already existed, but
/// handing it over meant turning Race calls on in Voice settings, in the
/// announcer's own voice, and remembering to turn it off. Both hooks are
/// null unless the Announcer window sets them, so nothing changes for a
/// club that never presses it.
/// </remarks>
public sealed partial class AnnouncementService
{
    /// <summary>True while the race calls are handed to HeatCaller: they are on in a race whatever the Race calls switch says.</summary>
    public Func<bool>? RaceCallsHandedOver { get; set; }

    /// <summary>The voice for the announcer's own lines while they are handed over (the co-host's), or null for the announcer's.</summary>
    public Func<SecondVoice?>? HandedOverVoice { get; set; }

    /// <summary>The voice a line with no voice of its own is said in now: HeatCaller's while handed over, else the announcer's (null).</summary>
    private SecondVoice? StandInVoice() =>
        RaceCallsHandedOver?.Invoke() == true ? HandedOverVoice?.Invoke() : null;
}
