namespace HeatCaller;

/// <summary>What a press of Quiet or You Take It / I'm Back asks the voice to do at once.</summary>
internal enum HandsCut
{
    /// <summary>Nothing to stop.</summary>
    None,

    /// <summary>Stop the line in the speakers and everything waiting, now.</summary>
    Everything,
}

/// <summary>
/// The human's two big buttons on the co-announcer (plans/co-announcer-plan.md,
/// section 8): Quiet, the kill switch, and You Take It / I'm Back, the hand-over.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "proceed from step to step"; plan step 6): under
/// pressure an announcer finds three controls, not seven. For a protest, an
/// injury or a parent at the stand, one press has to stop HeatCaller and keep
/// it stopped; for stepping away, one press hands it the race and one takes
/// it back, cutting it off at the end of its word so it never finishes a sentence over the
/// human. The human does the re-entry; HeatCaller says nothing on "I'm back".
/// </remarks>
internal sealed class BoothHands
{
    public const string QuietCaption = "Quiet";

    public const string TalkAgainCaption = "Talk Again";

    public const string YouTakeItCaption = "You Take It";

    public const string ImBackCaption = "I'm Back";

    /// <summary>HeatCaller is silenced until Talk Again.</summary>
    public bool Quiet { get; private set; }

    /// <summary>The race is HeatCaller's: the full race call, in its voice, until I'm Back.</summary>
    public bool TakenOver { get; private set; }

    /// <summary>How many times tonight the race was handed over, for the after-night question.</summary>
    public int HandedOverTonight { get; private set; }

    /// <summary>
    /// Quiet: silences HeatCaller and stops everything being said now. A
    /// second press (Talk Again) lets it talk again and stops nothing. Quiet
    /// also takes back a race handed over: a kill switch that left the race
    /// calls running would not be one.
    /// </summary>
    public HandsCut PressQuiet()
    {
        if (Quiet)
        {
            Quiet = false;
            return HandsCut.None;
        }

        Quiet = true;
        TakenOver = false;
        return HandsCut.Everything;
    }

    /// <summary>
    /// You Take It hands HeatCaller the race; I'm Back takes it back and
    /// stops it at the end of its word. Handing over also lifts Quiet: the human asked it
    /// to talk.
    /// </summary>
    public HandsCut PressYouTakeIt()
    {
        if (TakenOver)
        {
            TakenOver = false;
            return HandsCut.Everything;
        }

        Quiet = false;
        TakenOver = true;
        HandedOverTonight++;
        return HandsCut.None;
    }

    /// <summary>
    /// Whether a press that stops everything may stop the speakers now: not
    /// in the countdown, whose ticks and green the drivers start on.
    /// HeatCaller is silent there anyway (BoothRoles), and Quiet still holds
    /// it silent afterwards.
    /// </summary>
    /// <remarks>
    /// WHY (2 Dec 2026, lookback on the co-announcer steps): Quiet and I'm
    /// Back used Reset's full stop, which also cancels the countdown's ticks
    /// and cuts a flag call. Pressed in a start, the drivers lost the count
    /// they go on.
    /// </remarks>
    public static bool MayCutTheSpeakers(RaceState state) => state != RaceState.Countdown;

    /// <summary>A new night: the count starts again. The buttons stay as they are.</summary>
    public void NewNight() => HandedOverTonight = 0;

    /// <summary>HeatCaller's own lines between the race calls. Off while the race is handed over: the race call is talking.</summary>
    public bool RoomLinesAllowed => !Quiet && !TakenOver;

    /// <summary>Say It on the card: off only while Quiet.</summary>
    public bool SayItAllowed => !Quiet;

    public string QuietText => Quiet ? TalkAgainCaption : QuietCaption;

    public string TakeText => TakenOver ? ImBackCaption : YouTakeItCaption;
}

/// <summary>
/// Correction on a line HeatCaller said (plans/co-announcer-plan.md,
/// section 8): the fact worked out again from now, said as "Correction: ...",
/// or nothing when it can't be or was right.
/// </summary>
/// <remarks>
/// WHY (2 Dec 2026, Asher: "proceed from step to step"; plan step 6): a gap
/// called a second before the cars swapped is wrong by the time anyone
/// notices. Nothing let the human put it right except the mic. Corrections
/// are meant to be rare - more than one a night is a fault in the checks
/// before speaking, and is logged as one - so when the fact can't be worked
/// out again, it says nothing and the human handles it.
/// </remarks>
internal static class BoothCorrections
{
    /// <summary>More corrections than this in a night is a fault to fix, not a habit.</summary>
    public const int FaultAfter = 1;

    /// <summary>
    /// The correction for a line HeatCaller said, or null: the line isn't one
    /// it can check, the cars are no longer side by side, or it was right.
    /// </summary>
    /// <param name="key">The line's key (BoothRoomLines: "room.fight:a:b", "room.fastest:t:ms").</param>
    /// <param name="said">What it said, for comparing.</param>
    /// <param name="order">The running order now.</param>
    /// <param name="nameOf">The name as the room hears it.</param>
    /// <param name="fastest">Who has the race's fastest lap now, or null.</param>
    public static string? Correct(string key, string said, IReadOnlyList<BoothCar> order, Func<string, string> nameOf, (string Transponder, long LapMs)? fastest)
    {
        var parts = key.Split(':');

        if (parts.Length == 3 && parts[0] == "room.fight")
        {
            var ahead = order.FirstOrDefault(c => string.Equals(c.Transponder, parts[1], StringComparison.OrdinalIgnoreCase));
            var behind = order.FirstOrDefault(c => string.Equals(c.Transponder, parts[2], StringComparison.OrdinalIgnoreCase));

            // Still nose to tail on the same lap, or there's no single right figure to give.
            if (ahead.Transponder is null || behind.Transponder is null || behind.Position != ahead.Position + 1 || behind.GapAheadMs is not { } gap)
            {
                return null;
            }

            var now = $"{BoothStories.FirstName(nameOf(ahead.Transponder))} and {BoothStories.FirstName(nameOf(behind.Transponder))}, {StatWords.Gap(gap)} apart.";
            return SameFact(said, now) ? null : $"Correction: {now}";
        }

        if (parts.Length == 3 && parts[0] == "room.fastest" && fastest is { } best && best.LapMs > 0)
        {
            var now = $"Fastest lap so far, {nameOf(best.Transponder)}, {StatWords.ALapTime(best.LapMs)}.";
            return SameFact(said, now) ? null : $"Correction: {now[0].ToString().ToLowerInvariant()}{now[1..]}";
        }

        return null;
    }

    /// <summary>Whether a night's corrections have gone past one, which is a fault in the checks to fix.</summary>
    public static bool IsAFault(int correctionsTonight) => correctionsTonight > FaultAfter;

    /// <summary>
    /// Correction only while the race is running: its figures are worked out
    /// from the order now, which after the flag is the finish, not the moment
    /// the line was about (lookback review, 2 Dec 2026).
    /// </summary>
    public static bool MayCorrectIn(RaceState state) => state == RaceState.Racing;

    /// <summary>The same words, once "HeatCaller here." is taken off the front.</summary>
    private static bool SameFact(string said, string now)
    {
        var intro = $"{BoothRoomLines.Name} here. ";
        var bare = said.StartsWith(intro, StringComparison.Ordinal) ? said[intro.Length..] : said;
        return string.Equals(bare.Trim(), now, StringComparison.OrdinalIgnoreCase);
    }
}
