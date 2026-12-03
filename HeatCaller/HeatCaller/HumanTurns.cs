namespace HeatCaller;

/// <summary>
/// When HeatCaller waits for the human at the mic (co-announcer plan, phase 2
/// step 3). The voice queue and the windows only ask; the rules are here.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "Start the next phase and move from phase to phase
/// without seeking approval"): two voices over each other on a PA is the
/// worst thing a co-announcer can do, so HeatCaller's lines wait while the
/// human talks. But the start, the flags, the countdown, the finish and a
/// driver's release are safety and timing calls that must never sit behind
/// a sentence, and a wait that never ended would be a silent HeatCaller, so
/// each line waits 20 s at most. Most lines go stale long before that and
/// are dropped by their own freshness check rather than said late.
/// </remarks>
internal static class HumanTurns
{
    /// <summary>The longest one line waits for the human before going anyway. Each line waits its own.</summary>
    public static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Calls that never wait for the human: the start and staging, a jump
    /// start, the flags, the end of the time, the finish and the winner,
    /// the last seconds, and a release - an instruction to a driver sitting
    /// on the line waiting for it.
    /// </summary>
    public static bool NeverWaits(AnnouncementEventType type) => type is
        AnnouncementEventType.RaceStaging or
        AnnouncementEventType.CountdownStarted or
        AnnouncementEventType.RaceStarted or
        AnnouncementEventType.JumpStart or
        AnnouncementEventType.YellowFlag or
        AnnouncementEventType.RedFlag or
        AnnouncementEventType.GreenFlagResumed or
        AnnouncementEventType.RaceTimeOver or
        AnnouncementEventType.RaceCompleted or
        AnnouncementEventType.WinnerCalled or
        AnnouncementEventType.FinalSeconds or
        AnnouncementEventType.DriverRelease;

    /// <summary>
    /// Whether the next line keeps waiting: the human is talking, nothing
    /// queued is a call that never waits, and this line hasn't waited its limit.
    /// </summary>
    /// <param name="humanTalking">The human has the turn.</param>
    /// <param name="queued">Everything in the voice queue now, the next line included.</param>
    /// <param name="waitedSoFar">How long the next line has waited.</param>
    public static bool KeepWaiting(bool humanTalking, IEnumerable<AnnouncementEventType> queued, TimeSpan waitedSoFar) =>
        humanTalking
        && waitedSoFar < LongestWait
        && !queued.Any(NeverWaits);

    /// <summary>
    /// Whether the mic is heard now. While HeatCaller is on the speakers, a
    /// mic that can hear them would take HeatCaller for the human, so the mic
    /// is not heard and the turn stays as it was - unless the club says the
    /// mic can't hear the speakers. The main mix always hears them.
    /// </summary>
    public static bool MicHeard(MicMode mode, bool heatCallerSpeaking, bool micCantHearSpeakers) =>
        mode != MicMode.Off
        && (!heatCallerSpeaking || (micCantHearSpeakers && mode != MicMode.MainMix));

    /// <summary>The music and the crowd sound sit lower while either voice is talking.</summary>
    public static bool DuckTheBed(bool heatCallerSpeaking, bool humanTalking) => heatCallerSpeaking || humanTalking;
}
