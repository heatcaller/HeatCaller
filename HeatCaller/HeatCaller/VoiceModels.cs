namespace HeatCaller;

/// <summary>
/// Which race moments can trigger a spoken announcement. Names match dictionary
/// keys in VoiceProfile.Events, so keep them stable once saved profiles exist.
///
/// RaceStaging, CountdownStarted, RaceStarted, RacerPassedGate(->FastLap/LapCompleted),
/// RaceTimeOver, and RaceCompleted are real Neon Timing Protocol race events
/// (see events/race.md in the neon-timing-protocol repo). LeaderChange is NOT
/// a protocol event - Next Level Timing doesn't send one - it's derived here
/// by watching standings ourselves and noticing when P1 changes hands.
/// </summary>
public enum AnnouncementEventType
{
    RaceStaging,
    CountdownStarted,
    RaceStarted,
    /// <summary>Fastest lap of the RACE so far - rare, and worth calling.</summary>
    FastLap,

    /// <summary>
    /// A driver beating their own previous best this race. Separate from
    /// FastLap because they're different events: several drivers set
    /// personal bests early on while only one can hold the race's fastest
    /// lap. Folding them together made the fast-lap call near-constant.
    /// </summary>
    PersonalBestLap,

    /// <summary>A car crossed the line before the green flag dropped.</summary>
    JumpStart,

    TrackRecord,
    LeaderChange,
    LapCompleted,
    LapTime,
    Streak,
    RaceTimeOver,
    RaceCompleted,
    YellowFlag,
    RedFlag,
    GreenFlagResumed,

    /// <summary>Not a template-based event like the others - see AnnouncementService.SpeakReminder, which bypasses the configured-lines system entirely since reminder text is fully dynamic ("5 minutes to Stock Buggy A-Main").</summary>
    Reminder,

    /// <summary>
    /// A rundown of the current running order - "P1 Sam, P2 Bill, P3
    /// Frank". Appended at the END: these persist as integers, so inserting
    /// anywhere else would silently reassign every later member in existing
    /// settings files.
    /// </summary>
    PositionReport,

    /// <summary>
    /// Two cars on the same lap running close together. Appended at the END
    /// like every other addition - these persist as integers.
    /// </summary>
    CloseBattle,

    /// <summary>The leader putting a lap on someone.</summary>
    Lapped,

    /// <summary>You got past a ghost car. Appended at the END like every other addition.</summary>
    GhostPassed,

    /// <summary>A ghost car got past you.</summary>
    PassedByGhost,

    /// <summary>
    /// A driver's clean run passing everyone else's - the longest streak in
    /// the field changing hands. Appended at the END like every other
    /// addition, since these persist as integers.
    /// </summary>
    StreakLead,

    /// <summary>
    /// A staggered driver's turn to go. Appended at the END like every other
    /// addition, since these persist as integers.
    /// </summary>
    DriverRelease,

    /// <summary>
    /// A driver just unlocked a badge. Appended at the END like every other
    /// addition, since these persist as integers.
    /// </summary>
    AchievementUnlocked,

    /// <summary>
    /// Somebody circulating at the pace of the track record without having
    /// taken it - the lap before the one that matters. Appended at the END
    /// like every other addition, since these persist as integers.
    /// </summary>
    RecordPace,

    /// <summary>The leader has started the final lap of a lap-limited race. Fires once. Appended at the END - these persist as integers. Placeholders: {driver} {car} {team} {sponsors}.</summary>
    LastLap,

    /// <summary>A timed race has one minute left. Fires once. Appended at the END. No placeholders.</summary>
    FinalMinute,

    /// <summary>A qualifier's running order changed at the top - a new provisional pole. Fires only during qualifying. Appended at the END. Placeholders: {driver} {car} {team} {sponsors} {time}.</summary>
    ProvisionalPole,

    /// <summary>A driver improved their own best in a qualifier without taking provisional pole. Fires only during qualifying. Appended at the END. Placeholders: {driver} {car} {team} {sponsors} {time}.</summary>
    QualifyingImprovement,

    /// <summary>A round is being called to the grid as it starts. Appended at the END. Placeholders: {class} {round} {marshals}.</summary>
    GridCall,

    /// <summary>A driver beat the session's quickest time through a sector (split loop). Appended at the END. Placeholders: {driver} {car} {team} {sponsors} {sector} {sectortime}.</summary>
    FastestSector,

    /// <summary>A driver crossed the split loop up on their own best lap - on for a personal best. Appended at the END. Placeholders: {driver} {car} {team} {sponsors} {split} {gap}.</summary>
    SplitPace,

    /// <summary>A driver crossed the split loop ahead of the track record lap at that point. Appended at the END. Placeholders: {driver} {car} {team} {sponsors} {split} {gap}.</summary>
    SplitRecordPace,

    /// <summary>
    /// The time to the split loop, read out as each car crosses it - the
    /// split loop's "Lap time only" (22 Oct 2026). Appended at the END -
    /// these persist as integers. Placeholders: {driver} {car} {team}
    /// {sponsors} {split} {splittime}.
    /// </summary>
    SplitTime,

    /// <summary>
    /// For the one driver being coached at the split (Race Control's
    /// right-click), how they stand against their own best lap at the
    /// split - "Up a tenth at the split" (22 Oct 2026). Appended at the
    /// END. Placeholders: {driver} {car} {team} {sponsors} {split} {delta}.
    /// </summary>
    SplitDelta,

    /// <summary>
    /// Two cars fighting for a place, timed apart at the split loop - "At
    /// the split, Sam's two tenths up on Bill" (22 Oct 2026). Appended at
    /// the END. Placeholders: {driver} {car} {team} {sponsors} for the car
    /// in front, {rival} for the one behind, {gap} {split} {battle}.
    /// </summary>
    SplitBattle,

    /// <summary>
    /// After a race run with a split loop, who was quickest through each
    /// sector - said with the result at the flag (22 Oct 2026). Appended at
    /// the END. Placeholder: {sectors}.
    /// </summary>
    SectorsRecap,

    /// <summary>
    /// The coached driver's lap against the target lap set for them on Race
    /// Control's right-click - "On target", "Two tenths off", "A tenth
    /// under" (22 Oct 2026). Appended at the END - these persist as
    /// integers. Placeholders: {driver} {car} {team} {sponsors} {pace}
    /// {target} {laptime}.
    /// </summary>
    TargetPace,

    /// <summary>
    /// The coached driver's consistency: every few clean laps, how far apart
    /// the last few were - "Last five within a tenth - that's your rhythm"
    /// (22 Oct 2026). Appended at the END. Placeholders: {driver} {car}
    /// {team} {sponsors} {consistency} {spread} {laps}.
    /// </summary>
    ConsistencyCoach,

    /// <summary>
    /// The coached driver against their own-best ghost on track, at the line
    /// - "Two tenths behind your ghost", "A tenth ahead of your ghost" (22 Oct
    /// 2026). Appended at the END. Placeholders: {driver} {car} {team}
    /// {sponsors} {ghostgap} {gap}.
    /// </summary>
    GhostGap,

    /// <summary>
    /// A timed race's minutes left - "Five minutes to go" - at each whole
    /// minute from two up, every minute or only the last few
    /// (<see cref="AnnouncementEventConfig.MinutesLeftFrom"/>). One minute is
    /// <see cref="FinalMinute"/>'s. Asked for by Asher (28 Oct 2026).
    /// Appended at the END - these persist as integers. Placeholder:
    /// {minutes}.
    /// </summary>
    MinutesLeft,

    /// <summary>
    /// The time left through a timed race's last minute, every fifteen
    /// seconds - "Forty-five seconds", "Thirty seconds", "Fifteen seconds"
    /// (28 Oct 2026). The minute itself is <see cref="FinalMinute"/>'s.
    /// Appended at the END. Placeholder: {seconds}.
    /// </summary>
    FinalSeconds,

    /// <summary>
    /// The winner named the moment the finish call has been said (10 Nov
    /// 2026) - rendered on the last lap for the top two, so it follows the
    /// finish call without a pause. See AnnouncementService.Winner.
    /// Appended at the END. Placeholders: {winner} (also {driver}).
    /// </summary>
    WinnerCalled,

    /// <summary>
    /// Personal bests lost behind a line, said together once it ends (10 Nov
    /// 2026) - "Personal bests for Dee and Al!". See
    /// AnnouncementService.CombinedCalls. Appended at the END. Placeholder:
    /// {drivers}.
    /// </summary>
    PersonalBestsTogether,

    /// <summary>
    /// A personal best that is also the driver's quickest lap ever on the
    /// layout picked in Race Control (10 Nov 2026) - said instead of the
    /// personal best. See BestEverHere. Appended at the END. Placeholders:
    /// {driver} {car} {team} {sponsors} {time} {previous}.
    /// </summary>
    BestEverHere,

    /// <summary>
    /// The gap between P2 and the leader, called each time P2 crosses within
    /// a second of them in the race's final laps or final minute (11 Nov
    /// 2026). See AnnouncementService.FinalLapsGap. Appended at the END.
    /// Placeholders: {driver} {car} {team} {sponsors} for the chaser,
    /// {rival} for the leader, {gap}.
    /// </summary>
    FinalLapsGap,

    /// <summary>
    /// A personal best quicker than the driver's best on their last night on
    /// this layout (11 Nov 2026) - said instead of the personal best, once a
    /// night. See DriverHistory. Appended at the END. Placeholders: {driver}
    /// {car} {team} {sponsors} {time} {previous} {margin}.
    /// </summary>
    BeatLastTimeOut,

    /// <summary>
    /// A personal best quicker than any of the driver's last few nights here,
    /// after a run of slower ones (11 Nov 2026) - said instead of the
    /// personal best, once a night. See DriverHistory. Appended at the END.
    /// Placeholders as BeatLastTimeOut.
    /// </summary>
    BackOnForm,

    /// <summary>
    /// A driver's 50th or hundredth race at the club, or their thousandth lap
    /// (11 Nov 2026). See AnnouncementService.DriverHistory. Appended at the
    /// END. Placeholders: {driver} {car} {team} {sponsors} {milestone}.
    /// </summary>
    Milestone,

    /// <summary>
    /// Two rivals from the Rivalries page within a second on track (11 Nov
    /// 2026) - in place of the plain battle line. Appended at the END.
    /// Placeholders: {driver} (the chaser) {rival} {car} {battle}.
    /// </summary>
    RivalsSideBySide,
}

public sealed class AnnouncementEventConfig
{
    public bool Enabled { get; set; }

    /// <summary>
    /// Whether this announcement fires during PRACTICE.
    ///
    /// Practice is a different situation from a race: lines that build
    /// atmosphere in a main are just chatter over an open lapping session,
    /// and clubs run practice for far longer. Null means "same as the race
    /// setting", which is what every existing settings file deserializes
    /// to - so nothing changes until someone deliberately splits them.
    /// </summary>
    public bool? EnabledInPractice { get; set; }

    /// <summary>
    /// For PositionReport: how many leader laps between reports. A report
    /// is long compared to other announcements, so firing it every lap
    /// would leave no room for anything else.
    /// </summary>
    public int PositionReportEveryLaps { get; set; } = 5;

    /// <summary>For PositionReport: how far down the order to read, e.g. 3 for the top three.</summary>
    public int PositionReportDepth { get; set; } = 3;

    /// <summary>
    /// For PositionReport: whether the gaps (each car's gap to the leader,
    /// exactly - see RaceNumbers.GapExactly) are said at all. Off, the order
    /// is read as places alone - "Sam leads, Bill second, Frank third". On,
    /// they are said in {gaps}, wherever the club put it in its phrasing,
    /// or after each name when the line has no {gaps}.
    ///
    /// OFF by default. A running order is already the longest line the
    /// announcer reads, and a figure after every name is another second or
    /// two of talking per place; on a short indoor lap that is the next lap
    /// gone.
    ///
    /// WHY OFF MEANS NONE (9 Nov 2026): off used to mean "after each name"
    /// rather than "in {gaps}", so with the box - "Say each car's gap to
    /// the leader" - unticked, the gaps were still said. Settings saved
    /// before then read as off too, so they now hear places only.
    ///
    /// With {gaps} the gap comes OUT of the running order and the times are
    /// said once, in the club's own words. Said in both, the announcer gave every
    /// interval twice in one breath. See
    /// AnnouncementService.MaybeAnnouncePositions, where both are worded.
    /// </summary>
    public bool PositionReportSayGaps { get; set; }

    /// <summary>
    /// Speaking-rate multiplier for THIS announcement, relative to the
    /// profile's Speed. 1.0 leaves it alone.
    ///
    /// Speed is otherwise global, which suits a two-word lap call but
    /// rushes the longest lines - a position report reading four drivers
    /// at 1.1x rattles through in a way nobody can follow. This lets the
    /// long ones slow down without dragging out everything else.
    /// </summary>
    public double SpeedMultiplier { get; set; } = 1.0;

    /// <summary>Resolves the speaking rate for this announcement against a profile speed.</summary>
    public double SpeedFor(double profileSpeed) =>
        Math.Clamp(profileSpeed * Math.Clamp(SpeedMultiplier, 0.5, 1.5), 0.7, 1.2);

    /// <summary>
    /// For LapTime: announce only every Nth lap, per driver.
    ///
    /// 1 announces every lap, which is the old behaviour. Higher values
    /// skip laps in between - on a short track with a full grid, a spoken
    /// time on every pass is more talking than the laps leave room for,
    /// but dropping the announcement entirely loses information the
    /// drivers actually use.
    ///
    /// Counted PER DRIVER rather than across the field: "every 3rd lap"
    /// should mean each racer hears their own time every third lap, not
    /// one time called for every third pass by anyone.
    /// </summary>
    public int LapTimeEveryNLaps { get; set; } = 1;

    /// <summary>
    /// For SplitTime: read only every Nth split crossing, per driver - the
    /// same idea, and the same per-driver count, as LapTimeEveryNLaps
    /// (22 Oct 2026). 1 reads every one.
    /// </summary>
    public int SplitTimeEveryNLaps { get; set; } = 1;

    /// <summary>
    /// For TargetPace: say the coached driver's pace against their target
    /// only every Nth lap (22 Oct 2026) - the lap time's own idea. 1 says
    /// it every lap.
    /// </summary>
    public int TargetPaceEveryNLaps { get; set; } = 1;

    /// <summary>
    /// For ConsistencyCoach: how many clean laps make a block - the line is
    /// said once a block, about that block (22 Oct 2026). Five by default:
    /// fewer is a coincidence, more is a long wait to hear anything.
    /// </summary>
    public int ConsistencyEveryLaps { get; set; } = 5;

    /// <summary>
    /// For MinutesLeft: call only the last this many minutes of a timed
    /// race - 5 says five, four, three and two minutes to go. 0 calls every
    /// minute (28 Oct 2026). One minute is always Final minute's, whatever
    /// this says.
    ///
    /// Five by default, which is also what a settings file saved before
    /// this existed reads as: a ten-minute main called every minute is nine
    /// calls before the last minute even starts.
    /// </summary>
    public int MinutesLeftFrom { get; set; } = 5;

    /// <summary>Whether MinutesLeft says <paramref name="minutes"/> to go, by <see cref="MinutesLeftFrom"/>.</summary>
    public bool SaysMinutesLeft(int minutes) =>
        minutes >= 2 && (MinutesLeftFrom <= 0 || minutes <= MinutesLeftFrom);

    /// <summary>Resolves the right flag for the current context.</summary>
    public bool IsEnabledFor(bool practice) =>
        practice ? EnabledInPractice ?? Enabled : Enabled;

    // Multiple phrasing variants for the same moment - one is picked at
    // RANDOM each time this event fires. Without this, an event that can
    // legitimately fire many times in a row (new fastest lap, lap after
    // lap, while a driver is on a hot streak) reads out the exact same
    // sentence over and over, which sounds like a broken record even
    // though each trigger is genuine. Falls back to the single legacy
    // Template value below if this is empty, so older saved settings
    // files still work without any manual migration.
    public List<string> Templates { get; set; } = new();

    /// <summary>Legacy single-template field, kept only so settings files saved before Templates existed still deserialize with their wording intact.</summary>
    public string Template { get; set; } = string.Empty;

    /// <summary>Returns the configured phrasing variants, falling back to the legacy single Template if Templates is empty.</summary>
    public IReadOnlyList<string> EffectiveTemplates =>
        Templates.Count > 0 ? Templates : (string.IsNullOrWhiteSpace(Template) ? Array.Empty<string>() : new[] { Template });

    // Meaningful for AnnouncementEventType.LapCompleted and FastLap - see
    // the UI and AnnouncementService for how these are used. Auto-appends
    // the relevant time to whichever random template line was chosen, for
    // anyone who wants the number spoken without writing {laptime}/{time}
    // into every variant by hand.
    public bool IncludeLapTime { get; set; }
    public bool OnlyBestLap { get; set; }

    // Only meaningful for AnnouncementEventType.LapTime. When true, the
    // announcement is "Lap time: 5 point 23 seconds." When false, it's just
    // "5 point 23 seconds." - a quieter option for tracks with short laps,
    // where even the two extra words add up across a whole race.
    public bool SayLapTimeLabel { get; set; } = true;

    // Only meaningful for AnnouncementEventType.LapTime. When true, prepends
    // the driver's name before the time - e.g. "Sam, 5 point 23 seconds."
    // instead of just the bare number. Useful once more than one racer is
    // on track and a bare time alone doesn't say who it belongs to.
    public bool IncludeDriverNameInLapTime { get; set; }

    /// <summary>
    /// Only meaningful for AnnouncementEventType.LeaderChange. Adds the
    /// broadcast's count to the call from the second change of a race on -
    /// "That's the fourth lead change, among three drivers." - unless the
    /// chosen line already says {leadchanges} itself.
    ///
    /// ON by default, and a settings file saved before it existed reads as
    /// on too (the initialiser runs for a property the file does not
    /// mention), because the count is the part of a lead change call that
    /// only a booth watching the whole race could give.
    /// </summary>
    public bool IncludeLeadChangeCount { get; set; } = true;

    /// <summary>
    /// Whether this announcement is allowed while a yellow or red flag is
    /// out.
    ///
    /// Off by default for everything. Under caution the drivers are being
    /// given instructions, and lap times, streaks and running orders
    /// talking over them is both noise and a safety problem. The flag calls
    /// themselves are never subject to this.
    /// </summary>
    public bool AllowUnderCaution { get; set; }

    /// <summary>
    /// Only meaningful for AnnouncementEventType.Streak. When true, only the
    /// driver on the longest clean run in the field is announced, and the
    /// rest stay quiet however long their own streaks are.
    /// </summary>
    public bool OnlyLongestStreak { get; set; }

    /// <summary>
    /// Only meaningful for AnnouncementEventType.Streak. Adds the next-best
    /// streak to the line - "nine for Sam, Bill is on eight" - so a streak
    /// battle is audible rather than sounding like one driver on their own.
    /// </summary>
    public bool MentionStreakChaser { get; set; }

    // Only meaningful for AnnouncementEventType.Streak. 1 = announce every
    // lap the streak continues (once past the threshold set in Sound
    // Effects); higher values announce less often - e.g. 3 only announces
    // every third lap of an ongoing streak, instead of every single one.
    public int StreakAnnounceEveryN { get; set; } = 1;

    /// <summary>
    /// The same cadence for PRACTICE. Null means "same as the race value".
    /// </summary>
    public int? StreakAnnounceEveryNInPractice { get; set; }

    /// <summary>Resolves the right cadence for the current context.</summary>
    public int StreakAnnounceEveryNFor(bool practice) =>
        Math.Max(1, practice ? StreakAnnounceEveryNInPractice ?? StreakAnnounceEveryN : StreakAnnounceEveryN);

    // How much this announcement type "matters" relative to the others
    // when several could all fire for the same lap (see
    // VoiceProfile.MaxAnnouncementsPerLap). Higher wins. Only meaningful
    // for the per-lap event types (FastLap, LeaderChange, LapCompleted,
    // LapTime, Streak) - lifecycle events (race staging, countdown, race
    // started/completed) always announce regardless of weight, since they
    // happen once each and were never the source of per-lap pile-ups.
    public int Weight { get; set; } = 50;
}

/// <summary>
/// What speaks the announcements - chosen at the top of Voice Settings.
///
/// Persists as an INTEGER, like every other enum in these settings: add
/// new members at the END only, or every saved choice after the insertion
/// point silently changes meaning.
/// </summary>
public enum VoiceEngine
{
    /// <summary>The club's own ElevenLabs account - its key, its voices, its credits.</summary>
    ElevenLabs = 0,

    // 1 was the free Windows speech voice (System.Speech / SAPI 5),
    // retired on 10 Oct 2026 - see VoiceEngines.RetiredWindows below, the
    // only thing that still knows the number. It was both a choice a club
    // could pick and the voice that spoke whenever nothing else could, and
    // Kokoro
    // is now both: it sounds like a person rather than a 1998 car satnav,
    // it costs nothing either, and keeping two free voices meant every
    // "what speaks when" question had two answers.

    /// <summary>
    /// The HeatCaller voice: ElevenLabs, spoken through the club's relay on
    /// HeatCaller's own account. No key, and nothing to set up
    /// beyond the relay the club already has.
    ///
    /// Everything that costs a character is fixed in this mode - the
    /// announcer's wording, the voice's settings, the model - because the
    /// club is not the one paying. A club that wants its own words, its own
    /// voice or the Test buttons uses its own key, or the free Kokoro voice,
    /// where both are theirs to spend.
    /// </summary>
    HeatCaller = 2,

    /// <summary>
    /// Kokoro: a free, natural-sounding voice that runs on this PC. No
    /// account, no internet once downloaded, and nothing billed however much
    /// the announcer talks. It ships in the installer, and Voice Settings
    /// fetches it when it is missing (see KokoroSpeech).
    ///
    /// Since 10 Oct 2026 this is also the voice that speaks whenever the
    /// chosen one cannot: no ElevenLabs key, the quota gone, the relay out of
    /// reach or out of allowance. There is nothing underneath it - if the
    /// model is not on the PC the announcer cannot speak at all, and says
    /// so loudly rather than going quiet (AnnouncementService.CanSpeak).
    /// </summary>
    Kokoro = 3,
}

/// <summary>
/// The engine numbers that are no longer offered but are still spoken for.
///
/// <see cref="VoiceEngine"/> is persisted as a NUMBER - "Engine" in
/// voice-settings.json - so those numbers are a storage format, not a
/// presentation detail. They never change and are never reused, exactly as
/// the decoder numbers don't (see DecoderConnection, which keeps the
/// retired Next Level Timing decoder as a number for the same reason).
///
/// A number no enum member answers to still deserialises - System.Text.Json
/// does not check that an integer names a member - so this is what tells a
/// retired choice apart from a file written by a newer version. Both
/// <see cref="VoiceProfile.EffectiveEngine"/> and VoiceSettingsStore read
/// it; see each for why it has to be both.
/// </summary>
internal static class VoiceEngines
{
    /// <summary>
    /// The free Windows speech voice. Retired on 10 Oct 2026 and no longer
    /// offered. Kept only so a 1 read back from an older voice-settings.json
    /// is recognised - it is treated as <see cref="VoiceEngine.Kokoro"/>,
    /// which is the free voice now.
    /// </summary>
    internal const int RetiredWindows = 1;
}

/// <summary>
/// A second speaker - the mechanic in the recap's interview (27 Sep 2026) -
/// as a voice for each engine, since the club can switch engine at any time.
/// Only the one for the engine in use is used; a blank one leaves that part
/// of the announcer's own voice as it is.
///
/// KOKORO FOR ANYONE (25 Oct 2026, asked for by Asher): with
/// <paramref name="KokoroAlways"/> the speaker talks in their Kokoro voice
/// whatever engine the announcer uses - a co-host on this PC's free voice
/// beside an ElevenLabs announcer. See VoiceProfile.CloneWithVoice.
/// </summary>
/// <param name="KokoroAlways">
/// Speak in <paramref name="KokoroVoiceName"/> with every engine, not only
/// with Kokoro chosen on the Voice tab.
/// </param>
/// <param name="KokoroStandInVoiceName">
/// The Kokoro voice this speaker switches to when ElevenLabs (or the
/// HeatCaller voice) can't speak - the allowance run out, typically. Blank
/// falls back to <paramref name="KokoroVoiceName"/>. See StandInKokoroVoice.
/// </param>
public sealed record SecondVoice(
    string ElevenLabsVoiceId,
    string ElevenLabsVoiceName,
    string HeatCallerVoice,
    string HeatCallerVoiceName,
    string HeatCallerRev,
    string KokoroVoiceName = "",
    bool KokoroAlways = false,
    string KokoroStandInVoiceName = "")
{
    /// <summary>
    /// The Kokoro voice this speaker stands in with - their own stand-in
    /// pick, or failing that their Kokoro voice. Empty when neither is set,
    /// and the announcer's stand-in voice is used.
    /// </summary>
    /// <remarks>
    /// EACH OF THE CAST IN A KOKORO VOICE OF THEIR OWN (5 Nov 2026, asked
    /// for by Asher: "when eleven labs allowance runs out each cast member
    /// should have their own kokoro voice that is configurable underneath
    /// the eleven labs"). Until then a stand-in line for the co-host or the
    /// Technical Lead came out in the announcer's Kokoro voice unless a
    /// Kokoro voice had once been picked for them with Kokoro chosen, so an
    /// interview became the announcer talking to himself.
    /// </remarks>
    public string StandInKokoroVoice =>
        !string.IsNullOrWhiteSpace(KokoroStandInVoiceName) ? KokoroStandInVoiceName.Trim() : KokoroVoiceName?.Trim() ?? string.Empty;

    /// <summary>Whether a voice has been picked for this engine - otherwise the announcer's own is used.</summary>
    public bool IsSetFor(VoiceEngine engine) => SpeaksKokoroWith(engine) || engine switch
    {
        VoiceEngine.ElevenLabs => !string.IsNullOrWhiteSpace(ElevenLabsVoiceId),
        VoiceEngine.HeatCaller => !string.IsNullOrWhiteSpace(HeatCallerVoice),
        VoiceEngine.Kokoro => !string.IsNullOrWhiteSpace(KokoroVoiceName),
        _ => false,
    };

    /// <summary>
    /// Whether this speaker talks in their Kokoro voice while the announcer
    /// uses <paramref name="engine"/> - a Kokoro voice picked for every
    /// engine, with one named. Kokoro itself is answered by the plain rule.
    /// </summary>
    public bool SpeaksKokoroWith(VoiceEngine engine) =>
        KokoroAlways && engine != VoiceEngine.Kokoro && !string.IsNullOrWhiteSpace(KokoroVoiceName);

    /// <summary>The picked voice's name for this engine, for the page and the console; empty when none is.</summary>
    public string NameFor(VoiceEngine engine) => SpeaksKokoroWith(engine)
        ? KokoroSpeech.Describe(KokoroVoiceName) + " (Kokoro)"
        : engine switch
    {
        VoiceEngine.ElevenLabs => ElevenLabsVoiceName,
        VoiceEngine.HeatCaller => HeatCallerVoiceName,
        VoiceEngine.Kokoro => KokoroSpeech.Describe(KokoroVoiceName),
        _ => string.Empty,
    };
}

/// <summary>
/// The Kokoro voice each of the cast stands in with when nothing has been
/// picked for them (5 Nov 2026 - see SecondVoice.StandInKokoroVoice). One
/// each, none of them the announcer's (KokoroSpeech.DefaultVoice), so a
/// settings file from before there was the choice still sounds like five
/// different people when ElevenLabs runs out.
/// </summary>
internal static class CastStandIns
{
    internal const string RecapHost = "bm_george";
    internal const string CoHost = "am_adam";
    internal const string TechnicalLead = "am_eric";
    internal const string TeamPrincipal = "bm_lewis";
    internal const string AchievementsReader = "af_bella";

    /// <summary>
    /// The stand-in voice for a speaker: the one picked, or - for a speaker
    /// with none, which is every speaker in an older file - their Kokoro
    /// voice if they have one, and otherwise their own default.
    /// </summary>
    internal static string Resolve(string? picked, string? kokoroVoice, string fallback) =>
        !string.IsNullOrWhiteSpace(picked) ? picked.Trim()
        : !string.IsNullOrWhiteSpace(kokoroVoice) ? kokoroVoice.Trim()
        : fallback;
}

/// <summary>
/// Everything needed to turn race events into spoken announcements: the
/// ElevenLabs credentials/voice choice, voice tuning parameters, playback
/// volume, and per-event on/off + text template.
/// </summary>
public sealed class VoiceProfile
{
    /// <summary>
    /// Which generation of built-in template lines this file was written
    /// with. Defaults to 0, so any file saved before this existed is
    /// treated as out of date and gets the current lines on next load.
    /// See VoiceSettingsStore.CurrentTemplateVersion.
    /// </summary>
    public int TemplateVersion { get; set; }

    /// <summary>
    /// The ElevenLabs key, in memory only. On disk it is ApiKeySealed -
    /// sealed with Windows DPAPI to this Windows account (see SecretBox) -
    /// so neither voice-settings.json nor a copy of it carries the key in
    /// plain text.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string ApiKey { get; set; } = string.Empty;

    // Sealed text read from a file that could not be opened here - written
    // on another PC or Windows account, typically after restoring a backup
    // onto a new laptop. Written back exactly as it came while no new key
    // has been entered, so the file can still be opened on the PC that
    // sealed it, and SecretRecovery can tell the key needs getting back.
    private string _unopenedSealedKey = string.Empty;

    // The last key sealed and what it sealed to. Sealing is a DPAPI call
    // and the stores copy profiles through JSON freely, so the same key is
    // not sealed again every time; it also gives a value to fall back on
    // in the near-impossible case that DPAPI refuses to seal.
    private string _sealedFor = string.Empty;
    private string _sealed = string.Empty;

    /// <summary>
    /// True when the file held a key sealed on another PC or Windows
    /// account that could not be opened here, and no new key has been
    /// entered since.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ApiKeyLocked => _unopenedSealedKey.Length > 0 && string.IsNullOrEmpty(ApiKey);

    /// <summary>
    /// The key, sealed. Only the JSON serializer should touch this: read on
    /// save, written on load. Empty when there is no key.
    /// </summary>
    public string ApiKeySealed
    {
        get
        {
            if (string.IsNullOrEmpty(ApiKey))
            {
                // Empty unless the file's key could not be opened here, in
                // which case it goes back out untouched.
                return _unopenedSealedKey;
            }

            if (_sealed.Length > 0 && string.Equals(_sealedFor, ApiKey, StringComparison.Ordinal))
            {
                return _sealed;
            }

            try
            {
                _sealed = SecretBox.Seal(ApiKey);
                _sealedFor = ApiKey;
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                // DPAPI refusing to seal is close to unheard of. The last
                // sealed value is better than failing the whole save - and
                // plain text is not an option at all.
            }

            return _sealed;
        }
        set
        {
            _unopenedSealedKey = string.Empty;

            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            try
            {
                ApiKey = SecretBox.Open(value);
                _sealed = value;
                _sealedFor = ApiKey;
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                ApiKey = string.Empty;
                _unopenedSealedKey = value;
            }
        }
    }

    /// <summary>
    /// Takes another profile's key as it stands - including a key that is
    /// still locked to another PC - so a profile rebuilt from a theme or
    /// from the settings page doesn't quietly drop it.
    /// </summary>
    internal void CopyApiKeyFrom(VoiceProfile other)
    {
        ApiKey = other.ApiKey;
        _unopenedSealedKey = other._unopenedSealedKey;
    }

    /// <summary>Drops the key entirely, locked or not. For copies that must never carry it - themes.</summary>
    internal void ForgetApiKey()
    {
        ApiKey = string.Empty;
        _unopenedSealedKey = string.Empty;
    }

    public string VoiceId { get; set; } = string.Empty;
    public string VoiceName { get; set; } = string.Empty;
    public string ModelId { get; set; } = DefaultModelId;

    /// <summary>
    /// The ElevenLabs model for the race calls - lap times, fastest laps,
    /// lead changes, battles, the running order, the time left - or empty for
    /// <see cref="ModelId"/>, as it always was (8 Nov 2026). Everything else -
    /// the openings, interviews, recaps, AI commentary, flags - stays on
    /// ModelId. See AnnouncementService.IsRaceCall.
    /// </summary>
    /// <remarks>
    /// WHY: on a 5.5 s track, v3 took 1.8-3.3 s to render each call where
    /// Flash took under 1.5, and the lap calls that could still be said in
    /// time fell from 6 of 14 to 3 of 18. The show wants v3's delivery; the
    /// race wants the call while it is still true.
    /// </remarks>
    public string RaceCallModelId { get; set; } = string.Empty;

    /// <summary>The model a race call renders on: RaceCallModelId when one is set, else ModelId.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string RaceCallModel => string.IsNullOrWhiteSpace(RaceCallModelId) ? ModelId : RaceCallModelId.Trim();

    /// <summary>
    /// What speaks: ElevenLabs, the HeatCaller relay's voice, or Kokoro on
    /// this PC.
    ///
    /// Nullable on purpose - null is how a file written before there was
    /// more than one voice is told apart from one that chose, and
    /// VoiceSettingsStore.Load turns it into a real choice once. Code reads
    /// <see cref="EffectiveEngine"/>, never this.
    /// </summary>
    public VoiceEngine? Engine { get; set; }

    /// <summary>
    /// The engine to use. Never null: a profile that has no choice (or one
    /// this version doesn't know) is treated the way Load migrates it - see
    /// <see cref="InferEngine"/>.
    /// </summary>
    /// <remarks>
    /// The retired Windows voice is matched here BY NUMBER as well as in
    /// VoiceSettingsStore.ChooseEngineForOlderFile, which is what writes
    /// the migration to disk. Both, because a profile reaches the announcer
    /// without going through the store at all: a theme carries one, so does
    /// a restored backup, and the Voice Settings page builds a fresh one
    /// from its boxes. Left to InferEngine, a club that had a key AND chose
    /// the Windows voice would have been handed ElevenLabs - and charged
    /// for a voice it had deliberately turned off.
    /// </remarks>
    [System.Text.Json.Serialization.JsonIgnore]
    public VoiceEngine EffectiveEngine => Engine switch
    {
        VoiceEngine.ElevenLabs => VoiceEngine.ElevenLabs,
        VoiceEngine.HeatCaller => VoiceEngine.HeatCaller,
        VoiceEngine.Kokoro => VoiceEngine.Kokoro,

        // Matched through a guard rather than as a constant pattern: the
        // retired number is an int constant, and "a choice was made, and it
        // was that one" reads as what it is.
        { } chosen when (int)chosen == VoiceEngines.RetiredWindows => VoiceEngine.Kokoro,
        _ => InferEngine(),
    };

    /// <summary>
    /// Which HeatCaller voice this club has chosen, by the short id the
    /// relay's catalogue gives it ("clubhouse"). Blank until one is picked.
    /// The ElevenLabs voice behind it, its model and its settings are the
    /// relay's business and are never sent here.
    /// </summary>
    public string HeatCallerVoice { get; set; } = string.Empty;

    /// <summary>
    /// The catalogue's fingerprint for that voice, as the relay last gave
    /// it. Part of a saved line's key, so re-tuning a voice on the relay
    /// makes every laptop render its lines again rather than play takes
    /// that no longer match what the relay now speaks.
    /// </summary>
    public string HeatCallerRev { get; set; } = string.Empty;

    /// <summary>The HeatCaller voice's name, for the saved-lines list. Display only.</summary>
    public string HeatCallerVoiceName { get; set; } = string.Empty;

    /// <summary>True when a HeatCaller voice has been chosen - the relay decides whether it may still be used.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HeatCallerReady => !string.IsNullOrWhiteSpace(HeatCallerVoice);

    /// <summary>
    /// The engine for a profile that never chose one: ElevenLabs when it has
    /// a key - including one sealed on another PC, which still means "this
    /// club uses ElevenLabs" - and the free Kokoro voice otherwise.
    /// </summary>
    internal VoiceEngine InferEngine() =>
        !string.IsNullOrWhiteSpace(ApiKey) || ApiKeyLocked ? VoiceEngine.ElevenLabs : VoiceEngine.Kokoro;

    // WindowsVoiceName was here: which of Windows' own SAPI voices to speak
    // with. The Windows voice went on 10 Oct 2026, so nothing reads it. An
    // older voice-settings.json still carries the key and is passed over -
    // System.Text.Json ignores a property the class does not have, which is
    // why removing it is safe and why there is nothing to migrate: the
    // chosen VOICE is what matters, and that migration is the Engine
    // number's (see EffectiveEngine).

    /// <summary>
    /// With ElevenLabs chosen: whether the free Kokoro voice says a line
    /// ElevenLabs can't - no key, no internet, the quota used up - rather
    /// than the line being skipped. On by default, so a flag call is never
    /// silent. Means nothing with Kokoro itself chosen.
    /// </summary>
    /// <remarks>
    /// Saved under its old name. This was WindowsVoiceStandsIn, and the
    /// setting is the same question with a different voice answering it, so
    /// the JSON name is kept rather than retired: renaming it would have
    /// read as "never set" on every existing file and quietly turned the
    /// stand-in back ON for the clubs that had deliberately turned it off.
    /// </remarks>
    [System.Text.Json.Serialization.JsonPropertyName("WindowsVoiceStandsIn")]
    public bool KokoroStandsIn { get; set; } = true;

    /// <summary>
    /// The Kokoro voice to speak with, by Kokoro's own name for it
    /// ("am_michael"). Blank means KokoroSpeech.DefaultVoice. Kept whichever
    /// engine is chosen, so switching back doesn't mean choosing again.
    /// </summary>
    public string KokoroVoiceName { get; set; } = string.Empty;

    /// <summary>
    /// Whether this profile's model understands inline emotion tags like
    /// [excited] or [laughs].
    ///
    /// Only v3 does. On every other model a tag is read out as literal
    /// text - "open bracket, excited" - so tags must be stripped rather
    /// than sent, which is what SanitiseForModel below does.
    ///
    /// Never with Kokoro, whatever model is set for ElevenLabs: it reads a
    /// tag out as words too. That also stops the AI recap
    /// writing tags for a voice that can't use them (MainForm feeds this to
    /// CommentaryService).
    /// </summary>
    /// <remarks>
    /// True for the HeatCaller voice whatever model it uses: the relay
    /// knows which model each of its voices is, and takes the tags out
    /// itself for the ones that would read them aloud. The laptop is not
    /// told the model, so it sends the line as written and lets the relay
    /// decide.
    /// </remarks>
    public bool SupportsAudioTags =>
        EffectiveEngine == VoiceEngine.HeatCaller
        || (EffectiveEngine == VoiceEngine.ElevenLabs
            && ReadsAudioTags(ModelId));

    /// <summary>
    /// Whether an ElevenLabs model performs audio tags like [excited] instead
    /// of reading them out: the v3 and v4 families (eleven_v3, eleven_v4,
    /// eleven_v4_turbo). They are also the models that ignore Speed and take
    /// no Style. The relay's readsAudioTags is the same rule.
    /// </summary>
    internal static bool ReadsAudioTags(string? modelId) =>
        !string.IsNullOrEmpty(modelId)
        && (modelId.Contains("v3", StringComparison.OrdinalIgnoreCase)
            || modelId.Contains("v4", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The model every new profile starts on, and every saved one was moved
    /// to (10 Nov 2026, template version 4): Eleven v4 Turbo. It reads audio
    /// tags, carries a tag's emotion forward, and is quick enough for race
    /// calls - the reason eleven_flash_v2_5 was the race-call pick.
    /// </summary>
    internal const string DefaultModelId = "eleven_v4_turbo";

    /// <summary>
    /// Whether an ElevenLabs model is one of the v4 family (eleven_v4,
    /// eleven_v4_turbo). Those play a tag harder than v3 did and carry its
    /// emotion on to the sentences after it, so one tag at the front of a
    /// passage is enough - where v3 let it fade and needed one per sentence.
    /// </summary>
    internal static bool IsV4Model(string? modelId) =>
        !string.IsNullOrEmpty(modelId) && modelId.Contains("v4", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether this voice carries a tag's emotion forward on its own (see
    /// IsV4Model). The HeatCaller voice renders on the relay's v4 Turbo.
    /// </summary>
    public bool CarriesTagsForward =>
        EffectiveEngine == VoiceEngine.HeatCaller
        || (EffectiveEngine == VoiceEngine.ElevenLabs && IsV4Model(ModelId));

    /// <summary>
    /// Prepares text for this model: keeps audio tags when the model can
    /// use them, strips them when it can't.
    ///
    /// Stripping matters more than it sounds. A template written with tags
    /// still has to work if someone switches back to v2, and having the
    /// announcer literally say "bracket excited bracket" mid-race is a far
    /// worse failure than losing the emotion.
    /// </summary>
    public string SanitiseForModel(string text) =>
        string.IsNullOrEmpty(text) || SupportsAudioTags ? text : StripAudioTags(text);

    /// <summary>
    /// Takes the [audio tags] out of a line and tidies the spaces they
    /// leave. Shared by SanitiseForModel and the Kokoro voice, which always
    /// strips them - it has no way to perform one, only to read it out.
    ///
    /// The result is part of a saved line's key (see VoiceLibrary), so this
    /// must go on producing exactly what SanitiseForModel always produced.
    /// </summary>
    public static string StripAudioTags(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var stripped = System.Text.RegularExpressions.Regex.Replace(text, @"\[[a-zA-Z ]{1,24}\]", string.Empty);

        while (stripped.Contains("  "))
        {
            stripped = stripped.Replace("  ", " ");
        }

        return stripped.Trim();
    }

    // ElevenLabs voice_settings - see https://elevenlabs.io/docs/api-reference/text-to-speech
    public double Stability { get; set; } = 0.5;

    /// <summary>
    /// A copy with different delivery settings, for a single announcement
    /// that wants more (or less) expression than the profile's norm.
    ///
    /// Returns a copy rather than mutating, so an override can't leak into
    /// subsequent announcements.
    /// </summary>
    public VoiceProfile CloneForDelivery(double stability, double style, double? speed = null) => new()
    {
        ApiKey = ApiKey,
        VoiceId = VoiceId,

        // Display only - it changes nothing that is sent - but the saved-
        // voice library lists each line with the voice that spoke it.
        VoiceName = VoiceName,
        ModelId = ModelId,
        Stability = Math.Clamp(stability, 0, 1),
        SimilarityBoost = SimilarityBoost,
        Style = Math.Clamp(style, 0, 1),
        SpeakerBoost = SpeakerBoost,
        Speed = speed is { } s ? Math.Clamp(s, 0.7, 1.2) : Speed,
        Volume = Volume,
        TextNormalization = TextNormalization,
        LanguageCode = LanguageCode,
        OutputFormat = OutputFormat,

        // Field by field, so a new setting has to be added here by hand: a
        // copy without these would speak every line that has its own speed
        // with ElevenLabs, whatever was chosen. The engine goes over as the
        // resolved choice - this copy has no key of its own to infer from.
        Engine = EffectiveEngine,
        KokoroStandsIn = KokoroStandsIn,
        KokoroVoiceName = KokoroVoiceName,

        // The HeatCaller voice and its revision go too: they are what a
        // saved line is keyed by in this mode, so a copy without them would
        // save every line under a blank voice and play the wrong take after
        // the relay re-tuned one.
        HeatCallerVoice = HeatCallerVoice,
        HeatCallerRev = HeatCallerRev,
        HeatCallerVoiceName = HeatCallerVoiceName,
    };

    /// <summary>
    /// A copy that speaks in another voice - every picked part of
    /// <paramref name="voice"/> replacing the announcer's, the rest (key,
    /// model, delivery, speed) kept. The Kokoro voice goes over too when one
    /// is picked, so a stand-in for an ElevenLabs line is still a different
    /// voice from the announcer's.
    /// </summary>
    /// <param name="kokoroReady">
    /// Whether Kokoro can speak on this PC - null asks KokoroSpeech. A
    /// speaker given a Kokoro voice for every engine speaks in it only when
    /// it can; otherwise the line goes out as it always did, in the
    /// engine's voice for them or the announcer's, rather than not at all.
    /// </param>
    public VoiceProfile CloneWithVoice(SecondVoice voice, bool? kokoroReady = null)
    {
        var copy = CloneForDelivery(Stability, Style);

        // A Kokoro voice for every engine (25 Oct 2026): this line, and only
        // this line, goes to Kokoro - every render path reads the engine
        // from the profile it is handed (EffectiveEngine), so nothing else
        // has to know. The voice itself is set below with the others.
        if (voice.SpeaksKokoroWith(EffectiveEngine) && (kokoroReady ?? KokoroSpeech.IsAvailable))
        {
            copy.Engine = VoiceEngine.Kokoro;
        }

        if (!string.IsNullOrWhiteSpace(voice.ElevenLabsVoiceId))
        {
            copy.VoiceId = voice.ElevenLabsVoiceId;
            copy.VoiceName = voice.ElevenLabsVoiceName;
        }

        if (!string.IsNullOrWhiteSpace(voice.HeatCallerVoice))
        {
            copy.HeatCallerVoice = voice.HeatCallerVoice;
            copy.HeatCallerRev = voice.HeatCallerRev;
            copy.HeatCallerVoiceName = voice.HeatCallerVoiceName;
        }

        if (!string.IsNullOrWhiteSpace(voice.KokoroVoiceName))
        {
            copy.KokoroVoiceName = voice.KokoroVoiceName;
        }

        // Their own stand-in voice (5 Nov 2026 - see SecondVoice.StandInKokoroVoice):
        // with ElevenLabs or the HeatCaller voice speaking, the only Kokoro
        // line this copy will ever say is a stand-in one, so the Kokoro voice
        // it carries is the one picked for when ElevenLabs runs out.
        if (copy.EffectiveEngine != VoiceEngine.Kokoro && voice.StandInKokoroVoice.Length > 0)
        {
            copy.KokoroVoiceName = voice.StandInKokoroVoice;
        }

        return copy;
    }

    public double SimilarityBoost { get; set; } = 0.75;
    public double Style { get; set; } = 0.0;
    public bool SpeakerBoost { get; set; } = true;
    public double Speed { get; set; } = 1.0; // 0.7 - 1.2 per ElevenLabs docs

    // Root-level API parameters (not part of voice_settings, despite
    // sitting next to it here) - some other ElevenLabs integrations have
    // shipped bugs by nesting these under voice_settings, which silently
    // fails since the API ignores unrecognised fields there.
    //
    // Controls whether numbers, dates and similar are spelled out for
    // pronunciation. "auto" is right for almost everyone; race times and
    // lap counts are exactly the kind of text this affects.
    public string TextNormalization { get; set; } = "auto"; // auto | on | off

    // ISO 639-1 code (e.g. "en", "es") to force a language on models that
    // support one. Blank leaves it to auto-detection, which is fine for a
    // single-language club and only worth setting for a multilingual one.
    public string LanguageCode { get; set; } = string.Empty;

    // Audio codec/sample-rate/bitrate as "codec_samplerate_bitrate", e.g.
    // "mp3_44100_128". Higher options need a paid ElevenLabs tier - left at
    // ElevenLabs' own default unless changed, so a free-tier account never
    // gets a request it can't fulfil.
    public string OutputFormat { get; set; } = string.Empty;

    public double Volume { get; set; } = 1.0; // local playback volume, 0-1

    /// <summary>
    /// Whether the announcer is playing through a wireless speaker.
    ///
    /// A Bluetooth speaker powers its amplifier down between sounds and
    /// takes a moment to come back, which swallows the first fraction of a
    /// second of whatever plays next - so every line is preceded by nearly a
    /// second of silence to give it time to wake. A wired output, or one
    /// playing into OBS, needs nothing like that, and on those the padding
    /// is simply a delay on every single announcement.
    ///
    /// Defaults to true, which is the behaviour every existing setup already
    /// has. Turning it off is the one that changes something.
    /// </summary>
    public bool WirelessSpeaker { get; set; } = true;

    // Caps how many of the per-lap announcement types (FastLap,
    // LeaderChange, LapCompleted, LapTime, Streak) actually get spoken for
    // any single lap, when more than that many would otherwise fire
    // together - keeping only the highest-Weight ones (see
    // AnnouncementEventConfig.Weight). On a short track where a lap can
    // simultaneously be a new fastest lap, extend a streak, AND take the
    // lead, announcing all of that every lap is more talking than the lap
    // allows. Lifecycle events (staging, countdown, race started/time
    // over/completed) are NOT subject to this cap - they each happen once
    // and were never the source of the pile-up.
    public int MaxAnnouncementsPerLap { get; set; } = 2;

    /// <summary>
    /// RACE CALLS ON OR OFF (1 Nov 2026, asked for by Asher: "race calls
    /// should have an on off switch"): every race call in a race - the rows
    /// on Voice → Race Calls - at once, from the Voice tab. A gate over the
    /// rows, not a change to them: off silences them all, and on again they
    /// are exactly as each row was ticked. Sound effects and the AI
    /// commentary are not race calls and are not touched. On by default.
    /// </summary>
    public bool RaceCallsInRaces { get; set; } = true;

    /// <summary>The same, for practice - see <see cref="RaceCallsInRaces"/>.</summary>
    public bool RaceCallsInPractice { get; set; } = true;

    public Dictionary<string, AnnouncementEventConfig> Events { get; set; } = new();

    /// <summary>
    /// Puts back whatever a hand-edited or restored file left as null where
    /// this class promises text or a list - "Templates": null, "ModelId":
    /// null and the like. Every line picked, every model check and every
    /// saved-line key reads these as they stand, so a null one threw from
    /// inside the announcer. A null event entry is dropped here; the loaders
    /// then give it its default like any event the file is missing.
    /// </summary>
    internal void FillNulls()
    {
        VoiceId ??= string.Empty;
        VoiceName ??= string.Empty;
        // The property's own default, not empty: ElevenLabs is sent the
        // model id as it stands, and an empty one is refused on every line.
        ModelId ??= DefaultModelId;
        HeatCallerVoice ??= string.Empty;
        HeatCallerRev ??= string.Empty;
        HeatCallerVoiceName ??= string.Empty;
        TextNormalization ??= string.Empty;
        LanguageCode ??= string.Empty;
        OutputFormat ??= string.Empty;
        Events ??= new Dictionary<string, AnnouncementEventConfig>();

        foreach (var key in Events.Where(e => e.Value is null).Select(e => e.Key).ToList())
        {
            Events.Remove(key);
        }

        foreach (var config in Events.Values)
        {
            config.Templates = (config.Templates ?? new List<string>()).Where(t => t is not null).ToList();
            config.Template ??= string.Empty;
        }
    }

    public static VoiceProfile CreateDefault()
    {
        // Stamped current so a brand-new install doesn't immediately run
        // the line-upgrade pass against lines it just created.
        //
        // A new install speaks with the free Kokoro voice: it has no
        // ElevenLabs key yet, and the announcer should work out of the box.
        // The model ships in the installer, so on an ordinary install this
        // really does speak the first time anybody presses a flag.
        var p = new VoiceProfile
        {
            TemplateVersion = VoiceSettingsStore.CurrentTemplateVersion,
            Engine = VoiceEngine.Kokoro,
        };
        p.Events[nameof(AnnouncementEventType.RaceStaging)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Templates = new List<string>
            {
                "Racers, please stage your cars.",
                "Bring your cars to the grid.",
                "Staging now - line it up.",
                "Drivers to the rostrum, please.",
                "Cars on the grid - staging now.",
                "Let's get lined up for this one.",
                "Time to stage. Cars on the track, please.",
                "Grid's open - bring them up.",
                "Marshals set, drivers up. Let's stage.",
                "Places please, we're staging.",
                "Get your cars down, we're about to go.",
                "Staging is open - don't keep us waiting!",
            },
        };
        p.Events[nameof(AnnouncementEventType.CountdownStarted)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Templates = new List<string>
            {
                "Get ready, the countdown has started.",
                "Here we go - countdown's on.",
                "Countdown's running. Get ready.",
                "Hands on the triggers - countdown's running.",
                "Here we go. Stand by.",
                "Clock's ticking - get set.",
                "Countdown underway. Eyes down.",
                "Nearly there - stand by for green.",
                "Focus up, this is it.",
                "Deep breath, everyone. Countdown's on.",
                "Any second now.",
                "Settle in - we're counting down.",
            },
        };
        p.Events[nameof(AnnouncementEventType.YellowFlag)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Templates = new List<string>
            {
                "[shouting] Yellow flag. Slow down and hold your position.",
                "[shouting] Caution, caution - yellow flag is out.",
                "[shouting] Yellow flag. No passing.",
                "[shouting] Yellow! Ease off and hold station.",
                "[shouting] Caution out - hold your positions.",
                "[shouting] Yellow flag, yellow flag. Back off.",
                "[shouting] Slow it down, we're under caution.",
                "[shouting] Full course yellow - no overtaking.",
                "[shouting] Caution period. Maintain your gaps.",
                "[shouting] Yellow's out, marshals on track.",
                "[shouting] Hold what you have - yellow flag.",
                "[shouting] Steady under yellow, please.",
            },
        };
        p.Events[nameof(AnnouncementEventType.RedFlag)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Templates = new List<string>
            {
                "[shouting] Red flag! Stop your cars.",
                "[shouting] Red flag, red flag. All cars stop.",
                "[shouting] Race stopped - red flag.",
                "[shouting] Red flag! Everybody stop.",
                "[shouting] Stop the race - red flag is out.",
                "[shouting] All cars halt. Red flag.",
                "[shouting] Red flag! Hands off the triggers.",
                "[shouting] Session stopped. Red flag.",
                "[shouting] That's a red - bring them to a stop.",
                "[shouting] Red flag. Stand by for instructions.",
                "[shouting] Racing suspended - red flag.",
                "[shouting] Stop, stop, stop. Red flag.",
            },
        };
        p.Events[nameof(AnnouncementEventType.GreenFlagResumed)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Templates = new List<string>
            {
                "[shouting] Green flag, racing resumes!",
                "[shouting] We're back to green - go, go, go!",
                "[shouting] Track is clear. Green flag.",
                "[shouting] Caution's over - back to green!",
                "[shouting] Green, green, green! Racing again!",
                "[shouting] Track's clear, we are racing!",
                "[shouting] And we're back underway!",
                "[shouting] Restart! Green flag is out!",
                "[shouting] Back to racing - green flag!",
                "[shouting] That's the end of the caution. Go!",
                "[shouting] Clear track, green flag, have at it!",
                "[shouting] Racing resumes - get after it!",
            },
        };
        p.Events[nameof(AnnouncementEventType.RaceStarted)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Templates = new List<string>
            {
                "[shouting] And they're racing!",
                "[shouting] Green flag! Go go go!",
                "[shouting] Lights out, and away we go!",
                "[shouting] That's green - racing begins!",
                "[shouting] We are GO!",
                "[shouting] Green flag - the race is on!",
                "[shouting] Away they go!",
                "[shouting] And we're racing here at the track!",
                "[shouting] Triggers down, here we go!",
                "[shouting] It's green and they're away!",
                "[shouting] The race is underway!",
                "[shouting] Go! Go! Go!",
            },
        };
        p.Events[nameof(AnnouncementEventType.FastLap)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 90,
            Templates = new List<string>
            {
                "[shouting] {driver} sets the fastest lap of the race!",
                "[shouting] New fastest lap of the race - {driver}!",
                "[shouting] {driver} goes quickest of anyone - {time}!",
                "[shouting] Fastest lap of the race so far, {driver} with {time}!",
                "[shouting] {driver} turns up the pace - quickest lap we've seen!",
                "[shouting] Quickest of the race - {driver}, {time}!",
                "[shouting] {driver} tops the sheet with {time}!",
                "[shouting] Nobody's been faster - {driver} at {time}!",
                "[shouting] {driver} sets the benchmark: {time}!",
                "[shouting] That's the lap to beat - {driver}, {time}!",
                "[shouting] Fastest of anyone so far, and it's {driver}!",
                "[shouting] {driver} lays down {time} - best of the race!",
            },
        };

        // Separate from FastLap, and off by default: with a full grid,
        // several drivers improve on themselves every few laps, so having
        // this on as well as the race-best call gets noisy fast. It's here
        // for clubs that want to hear every driver's progress.
        p.Events[nameof(AnnouncementEventType.PersonalBestLap)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Weight = 45,
            Templates = new List<string>
            {
                "Personal best for {driver}!",
                "[cheerful] {driver} improves on their own time - {time}.",
                "That's {driver}'s quickest lap so far.",
                "{driver} finds a bit more - new personal best.",
                "{driver} goes quicker than before - {time}.",
                "New best for {driver}: {time}.",
                "{driver} chips away at it - personal best.",
                "Improvement from {driver} - {time}.",
                "{driver} beats their own mark.",
                "[cheerful] {driver} is finding pace - new personal best.",
                "Better again from {driver}, {time}.",
                "[cheerful] {driver} moves their own bar up.",
            },
        };
p.Events[nameof(AnnouncementEventType.JumpStart)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 95,
            Templates = new List<string>
            {
                "[shouting] Jump start! {driver} went before the green.",
                "[shouting] {driver} jumped the start!",
                "[shouting] Too early from {driver} - jump start.",
                "[shouting] {driver} moved before the green - jump start!",
                "[shouting] Jumped it! That's {driver} away early.",
                "[shouting] {driver} anticipated the start.",
                "[shouting] Early away - jump start for {driver}.",
                "[shouting] {driver} went too soon.",
                "[shouting] That's a jump start on {driver}.",
                "[shouting] {driver} beat the green flag - and not in a good way.",
                "[shouting] Flagged: {driver} jumped the start.",
                "[shouting] {driver} was off before we were racing."
            },
        };
        p.Events[nameof(AnnouncementEventType.TrackRecord)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 100,
            Templates = new List<string>
            {
                "[awe] NEW TRACK RECORD! {driver} sets an all-time best of {time}!",
                "[shouting] {driver} just set the fastest lap ever recorded on this track - {time}!",
                "[shouting] That's a new all-time track record for {driver}!",
                "[shouting] RECORD BREAKER! {driver} at {time}!",
                "[shouting] The track record is GONE - {driver}, {time}!",
                "[shouting] Nobody has ever gone faster here. {driver}, {time}!",
                "[awe] History made - {driver} takes the track record with {time}!",
                // WHY (22 Nov 2026, the owner, from the Voice of the Night video): every record line
                // names the driver. This one used to be "[awe] That is the fastest lap this track has
                // ever seen!" - with no name, so when a second driver broke a record set moments before,
                // the room heard it as more praise for the first one.
                "[awe] {driver}, {time} - that is the fastest lap this track has ever seen!",
                "[shouting] {driver} rewrites the record books - {time}!",
                "[awe] All-time best! {driver} with {time}!",
                "[shouting] The new standard is {time}, set by {driver}!",
                "[shouting] Track record falls to {driver}!"
            },
        };
        p.Events[nameof(AnnouncementEventType.LeaderChange)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 100,
            Templates = new List<string>
            {
                "[shouting] {driver} takes the lead!",
                "[shouting] New leader - it's {driver}!",
                "[shouting] {driver} moves into first place!",
                "[shouting] The lead changes hands - {driver} is out front!",
                "[shouting] {driver} is through to the front!",
                "[shouting] Lead change! {driver} now heads the field.",
                "[shouting] {driver} hits the front!",
                "[shouting] Out in front now - {driver}!",
                "[shouting] {driver} grabs P1!",
                "[shouting] That's {driver} into the lead!",
                "[shouting] {driver} leads the way!",
                "[shouting] A new name at the top - {driver}!"
            },
        };
        p.Events[nameof(AnnouncementEventType.LapCompleted)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Weight = 40,
            Templates = new List<string>
            {
                "{driver} completes lap {lap}.",
                "That's lap {lap} for {driver}.",
                "{driver}, lap {lap} done.",
                "Lap {lap} in the books for {driver}.",
                "{driver} crosses the line - lap {lap}.",
                "{driver} banks lap {lap}.",
                "Another one down for {driver} - lap {lap}.",
                "{driver} through for lap {lap}.",
                "Lap {lap} complete, {driver}.",
                "{driver} ticks off lap {lap}.",
                "That's {lap} for {driver}.",
                "{driver} rounds out lap {lap}."
            },
        };
        p.Events[nameof(AnnouncementEventType.LapTime)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Weight = 30,
            SayLapTimeLabel = true,
            Templates = new List<string> { "{laptime}" },
        };
        p.Events[nameof(AnnouncementEventType.Streak)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 70,
            Templates = new List<string>
            {
                "{driver} is on a {streak} lap streak!",
                "{driver}'s on fire - {streak} good laps in a row!",
                "Consistency from {driver} - {streak} in a row!",
                "{driver} keeps it clean, {streak} laps running!",
                "{streak} clean laps on the bounce for {driver}!",
                "{driver} is dialed in - {streak} straight!",
                "No mistakes from {driver} - {streak} in a row!",
                "Metronomic from {driver}, {streak} consecutive!",
                "{driver} strings together {streak} good ones!",
                "That's {streak} clean for {driver}!",
                "{driver} is in the groove - {streak} laps running!",
                "Rock solid from {driver} - {streak} straight!"
            },
        };
        p.Events[nameof(AnnouncementEventType.StreakLead)] = new AnnouncementEventConfig
        {
            // Off by default like the other additions - a club should choose
            // to add a new voice line rather than find one.
            Enabled = false,
            Weight = 72,
            Templates = new List<string>
            {
                "{driver} has the longest run going right now - {streak} clean laps!",
                "Longest streak on track belongs to {driver}, {streak} in a row!",
                "{driver} takes over the longest run - {streak} straight!",
                "Nobody on track is cleaner than {driver} right now - {streak}!",
                "{driver} goes clear of {rival} for the longest run, {streak} laps!",
                "{driver} heads the clean runs now - {streak} laps!",
                "{driver} leads the consistency charts, {streak} in a row!",
                "The longest streak out there is {driver}'s - {streak} laps!",
                "{driver} now has the longest clean run on track - {streak}!",
                "{driver} takes the streak lead from {rival} - {streak} laps!",
                "{streak} in a row - nobody has a longer run than {driver}!",
                "Longest run in the field - {driver}, {streak} laps!",
            },
        };
        p.Events[nameof(AnnouncementEventType.GhostPassed)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 75,
            Templates = new List<string>
            {
                "[excited] {driver} is past {rival}!",
                "[excited] There it is - {driver} takes {rival}!",
                "[excited] {driver} gets by the ghost of {rival}!",
                "[excited] {rival} is dispatched - {driver} through!",
                "[excited] {driver} hunts down {rival} and takes it!",
                "[excited] Past {rival} goes {driver}!",
                "[excited] That's {rival} beaten - {driver} ahead!",
                "[excited] {driver} clears {rival}!",
                "[excited] {driver} is through on {rival}!",
                "[excited] {rival} had no answer - {driver} by!",
                "[excited] {driver} makes the pass on {rival}!",
                "[excited] And {driver} is ahead of {rival}!",
            },
        };
        p.Events[nameof(AnnouncementEventType.PassedByGhost)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 75,
            Templates = new List<string>
            {
                "[excited] {rival} slips past {driver}!",
                "[excited] {driver} loses out to {rival}!",
                "[excited] The ghost of {rival} is by {driver}!",
                "[excited] {rival} takes the place from {driver}!",
                "[excited] {driver} is passed by {rival}!",
                "[excited] {rival} goes through on {driver}!",
                "[excited] That's {rival} ahead of {driver} now!",
                "[excited] {driver} has been caught by {rival}!",
                "[excited] {rival} finds a way past {driver}!",
                "[excited] Trouble for {driver} - {rival} is by!",
                "[excited] {rival} claims the position from {driver}!",
                "[excited] {driver} will have to respond - {rival} leads!",
            },
        };
        p.Events[nameof(AnnouncementEventType.CloseBattle)] = new AnnouncementEventConfig
        {
            // ON by default since 18 Oct 2026 - battle detection is the
            // broadcast's best storyline, and it was off, like the ambience
            // trigger it mirrors, for a club to discover. Only a new setup
            // (or Restore Default Lines) takes this; a club's saved choice
            // stands.
            Enabled = true,
            Weight = 65,
            Templates = new List<string>
            {
                "[excited] {rival} is all over the back of {driver}!",
                // The car's paint (28 Nov 2026, car livery): with none, "in {livery}" is taken out and this reads as the line above it.
                "[excited] {driver}, in {livery}, with {rival} right behind!",
                "[excited] Less than a second between {driver} and {rival}!",
                "[excited] {driver} has {rival} right there in the mirrors!",
                "[excited] This is a proper scrap - {driver} and {rival}!",
                "[excited] {rival} is hunting {driver} down!",
                "[excited] Nothing between {driver} and {rival}!",
                "[excited] {driver} can't shake {rival}!",
                "[excited] Wheel to wheel - {driver} and {rival}!",
                "[excited] {rival} is looking for a way past {driver}!",
                "[excited] That's a close one between {driver} and {rival}!",
                "[excited] {driver} under real pressure from {rival}!",
                "[excited] Watch these two - {driver} and {rival}!",
            },
        };
        p.Events[nameof(AnnouncementEventType.Lapped)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Weight = 60,
            Templates = new List<string>
            {
                "[excited] {driver} puts a lap on {rival}!",
                "[excited] {rival} has been lapped by {driver}!",
                "[excited] That's a full lap for {driver} over {rival}!",
                "[excited] {driver} comes through to lap {rival}!",
                "[excited] {rival} goes a lap down!",
                "[excited] {driver} is a lap clear of {rival} now!",
                "[excited] Blue flags for {rival} - {driver} is through!",
                "[excited] {driver} laps {rival}!",
                "[excited] A lap gained for {driver} over {rival}!",
                "[excited] {rival} loses a lap to {driver}!",
                "[excited] {driver} is lapping the field - {rival} the latest!",
                "[excited] And there goes {rival}, a lap down to {driver}!",
            },
        };
        p.Events[nameof(AnnouncementEventType.PositionReport)] = new AnnouncementEventConfig
        {
            // Off by default - this is the most intrusive announcement in
            // the set, and a club should opt into it rather than discover
            // it mid-race.
            Enabled = false,
            Weight = 55,
            PositionReportEveryLaps = 5,
            PositionReportDepth = 3,

            // Only slightly slower now. It was 0.88, which combined with the
            // old list format made it drag - the problem was never the pace
            // so much as reading row labels aloud.
            SpeedMultiplier = 0.96,
            Templates = new List<string>
            {
                "As it stands - {positions}.",
                "Here's your running order - {positions}.",
                "Out on track right now, {positions}.",
                "Let's check the order - {positions}.",
                "Where we are - {positions}.",
                "Positions as they stand - {positions}.",
                "At the front of this one, {positions}.",
                "The order right now - {positions}.",
                "Coming up to the line, {positions}.",
                "How they're running - {positions}.",
                "Take a look at this - {positions}.",
                "And the order - {positions}.",
            },
        };
        p.Events[nameof(AnnouncementEventType.RaceTimeOver)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Templates = new List<string>
            {
                "[shouting] Time's up! This is the last lap.",
                "[shouting] That's time - one more lap!",
                "[shouting] White flag - last lap!",
                "[shouting] Time has expired - last lap!",
                "[shouting] White flag is out - bring it home!",
                "[shouting] Final lap! Make it count!",
                "[shouting] That's the time. One lap to go!",
                "[shouting] Last time around, everyone!",
                "[shouting] One more lap and we're done!",
                "[shouting] Time's gone - this is the last one!",
                "[shouting] Final tour - go get it!",
                "[shouting] Last lap. Everything you've got!"
            },
        };
        p.Events[nameof(AnnouncementEventType.RaceCompleted)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Templates = new List<string>
            {
                "[cheerful] The race is complete.",
                "[cheerful] Checkered flag - that's the race!",
                "[shouting] And that's a wrap - race complete!",
                "[cheerful] Checkered flag! That's the end of it.",
                "[shouting] That's the race, everyone.",
                "[shouting] Race over - nice driving out there.",
                "[shouting] Checkered flag is out. Race complete!",
                "[shouting] And we're done - checkered flag!",
                "[shouting] That'll do it. Race finished!",
                "[cheerful] Bring them in - the race is over.",
                "[shouting] Cars in, please. That's the race.",
                "[shouting] Finished! Great racing, all."
            },
        };

        // The winner, straight after the finish call (10 Nov 2026) - see
        // AnnouncementService.Winner. Heard only with the finish call on too.
        p.Events[nameof(AnnouncementEventType.WinnerCalled)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 95,
            Templates = new List<string>
            {
                "[shouting] {winner} wins it!",
                "[shouting] And it's {winner} who takes the win!",
                "[shouting] {winner} takes the checkered flag first!",
                "[shouting] Victory for {winner}!",
                "[shouting] {winner} brings it home first!",
                // The car's paint (28 Nov 2026, car livery): with none, "in {livery}" is taken out and this reads as the line above it.
                "[shouting] {winner} wins it, in {livery}!",
            },
        };

        // Personal bests lost behind a line, said as one (10 Nov 2026) - see
        // AnnouncementService.CombinedCalls. Only ever heard with Personal
        // best lap on, since only those calls are gathered.
        p.Events[nameof(AnnouncementEventType.PersonalBestsTogether)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 55,
            Templates = new List<string>
            {
                "Personal bests for {drivers}!",
                "{drivers} all go quicker!",
                "New personal bests - {drivers}.",
                "Everyone's finding time - {drivers}!",
            },
        };

        // A driver's quickest lap ever on this layout (10 Nov 2026) - see
        // BestEverHere. On by default, unlike Personal best lap: it is rare,
        // once a driver a race at most, and it is the lap they remember.
        p.Events[nameof(AnnouncementEventType.BestEverHere)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 75,
            Templates = new List<string>
            {
                "{driver}'s quickest ever lap here - {time}!",
                "{driver} has never been faster on this track - {time}!",
                "A lifetime best here for {driver} - {time}, beating {previous}.",
                "That's the best lap {driver} has ever done here - {time}!",
            },
        };

        // The gap for the lead each lap at the end of a race (11 Nov 2026) -
        // see AnnouncementService.FinalLapsGap. Short: the next crossing is
        // seconds away.
        p.Events[nameof(AnnouncementEventType.FinalLapsGap)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 85,
            Templates = new List<string>
            {
                "[excited] {gap} - {driver} is right there!",
                "[excited] {driver}, {gap} behind {rival}!",
                "[excited] Just {gap} between them!",
                "[excited] {gap} the gap - {driver} on {rival}'s tail!",
            },
        };

        // What a driver's saved races say (11 Nov 2026) - see DriverHistory.
        // On by default: each is once a night, or once a career.
        p.Events[nameof(AnnouncementEventType.BeatLastTimeOut)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 65,
            Templates = new List<string>
            {
                "[cheerful] {driver} - quicker than last time out, by {margin}!",
                "[cheerful] {time} for {driver}, and that beats last time here.",
                "[cheerful] {driver} has found {margin} on last time out!",
                "[cheerful] Better than last time for {driver} - {time}.",
            },
        };

        p.Events[nameof(AnnouncementEventType.BackOnForm)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 70,
            Templates = new List<string>
            {
                "[cheerful] {driver}'s back on form - {time}, best in a while!",
                "[cheerful] That's more like it from {driver} - {time}.",
                "[cheerful] {driver}'s quickest here in weeks - {time}!",
                "[cheerful] Back to their best, {driver} - {time}!",
            },
        };

        p.Events[nameof(AnnouncementEventType.Milestone)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 70,
            Templates = new List<string>
            {
                "[cheerful] That's {driver}'s {milestone} at the club!",
                "[cheerful] A big one for {driver} - their {milestone} here!",
                "[cheerful] {driver} brings up their {milestone}!",
                "[cheerful] Give it up for {driver} - {milestone} at the club!",
            },
        };

        p.Events[nameof(AnnouncementEventType.RivalsSideBySide)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 80,
            Templates = new List<string>
            {
                "[excited] These two have history - {driver} right on {rival}!",
                "[excited] {driver} and {rival} - old rivals, nose to tail {battle}!",
                "[excited] It's {driver} on {rival} again - there's history here!",
                "[excited] Rivals side by side - {driver} chasing {rival}!",
                // The car's paint (28 Nov 2026, car livery): with none, "in {livery}" is taken out and this reads as the line above it.
                "[excited] {driver} in {livery} - right on {rival}, and there's history here!",
            },
        };

        p.Events[nameof(AnnouncementEventType.AchievementUnlocked)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Templates = new List<string>
            {
                "{driver} unlocks {achievement}!",
                "[cheerful] Achievement for {driver} - {achievement}.",
                "That's {achievement} for {driver}!",
                "[cheerful] {driver} has earned {achievement}.",
                "New one for {driver} - {achievement}!",
                "{achievement}! Take a bow, {driver}!"
            },
        };

        // Short by design. This is an instruction to one driver at a moment
        // that matters, and on a five-second stagger there is no room for a
        // sentence - the next car's call is already coming.
        p.Events[nameof(AnnouncementEventType.DriverRelease)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Templates = new List<string>
            {
                "{driver}, go!",
                "Go, {driver}!",
                "{driver} - away you go!",
                "{driver}, you're up!",
                "Release {driver}!",
                "{driver}, GO GO GO!",
                // The car's paint (28 Nov 2026, car livery): with none, "in {livery}" is taken out and this reads as the line above it.
                "Go {driver}, in {livery}!",
            },
        };

        p.Events[nameof(AnnouncementEventType.RecordPace)] = new AnnouncementEventConfig
        {
            // Off by default like every other addition - a club should
            // choose to add a new voice line rather than discover one.
            //
            // Weighted above a fast lap deliberately. This fires at most
            // once per driver per race and only when there is a record to
            // be near, so on the rare occasion it does fire it should not
            // lose the lap's slot to a routine lap-completed line.
            Enabled = false,
            Weight = 88,
            Templates = new List<string>
            {
                "[shouting] {driver} is on record pace - {laptime}!",
                "[shouting] That's record pace from {driver}! {laptime}!",
                "[shouting] {driver} is knocking on the door of the track record - {laptime}!",
                "[shouting] Watch {driver} - that one was a whisker off the record!",
                "[shouting] {driver} is right on the record, {laptime}!",
                "[shouting] The track record is in danger - {driver} just went {laptime}!",
                "[shouting] {driver} has found the pace of the record holder - {laptime}!",
                "[shouting] {driver} is flying! That is record pace!",
                "[shouting] {driver} is chasing the track record - {laptime}!",
                "[shouting] That's close to the record for {driver} - {laptime}!",
                "[shouting] Record pace! {driver}, {laptime}!",
                "[shouting] {driver} is within touching distance of the record!",
            },
        };

        p.Events[nameof(AnnouncementEventType.LastLap)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 95,
            Templates = new List<string>
            {
                "[excited] Last lap! {driver} leads!",
                // The car's paint (28 Nov 2026, car livery): with none, "in {livery}" is taken out and this reads as the line above it.
                "[excited] Last lap! {driver} leads, in {livery}!",
                "[excited] This is it - last lap, {driver} out front!",
                "[excited] White flag! Last lap for {driver}!",
                "[excited] Final lap! Can anyone catch {driver}?",
                "[excited] Last lap! Bring it home, {driver}!",
                "[excited] One lap to go - {driver} leads the way!",
                "[excited] Here we go - last lap! {driver} in front!",
                "[excited] The final lap is on - {driver} leads!",
                "[excited] Last time around for {driver}!",
                "[excited] One more lap - {driver} out in front!",
                "[excited] White flag flying! {driver} on the last lap!",
                "[excited] Last lap now - it's {driver}'s to lose!"
            },
        };

        p.Events[nameof(AnnouncementEventType.FinalMinute)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 90,
            Templates = new List<string>
            {
                "[excited] One minute to go!",
                "[excited] Sixty seconds left on the clock!",
                "[excited] Into the final minute!",
                "[excited] One minute remaining - make it count!",
                "[excited] The clock is running down - one minute!",
                "[excited] Final minute! Everything on the line now!",
                "[excited] One minute left! Push to the flag!",
                "[excited] Sixty seconds to go - leave it all out there!",
                "[excited] The last minute is here!",
                "[excited] One minute on the clock - this is the run home!",
                "[excited] Time is nearly up - one minute!",
                "[excited] Final sixty seconds - go, go, go!"
            },
        };

        // The time left (28 Oct 2026, asked for by Asher): the minutes, and
        // every fifteen seconds of the last one. Off by default (Asher,
        // 28 Oct): a club ticks them on. Weighted with Final minute so the
        // pacing dial treats the clock the same all the way down. Short
        // lines: on a busy track the next call is already coming.
        p.Events[nameof(AnnouncementEventType.MinutesLeft)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Weight = 90,
            MinutesLeftFrom = 5,
            Templates = new List<string>
            {
                "{minutes} minutes to go!",
                "{minutes} minutes left on the clock.",
                "{minutes} minutes remaining!",
                "We're down to {minutes} minutes.",
                "{minutes} minutes to go - plenty of racing left!",
                "{minutes} minutes left in this one.",
            },
        };

        p.Events[nameof(AnnouncementEventType.FinalSeconds)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Weight = 90,
            Templates = new List<string>
            {
                "[excited] {seconds} seconds!",
                "[excited] {seconds} seconds to go!",
                "[excited] {seconds} seconds left!",
                "[excited] {seconds} seconds on the clock!",
            },
        };

        p.Events[nameof(AnnouncementEventType.ProvisionalPole)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 92,
            Templates = new List<string>
            {
                "[shouting] Provisional pole - {driver}, {time}!",
                "[shouting] {driver} goes to the top! {time}!",
                "[shouting] {driver} takes provisional pole with a {time}!",
                "[shouting] {driver} leads qualifying, {time}!",
                "[shouting] New benchmark - {driver}, {time}!",
                "[shouting] {driver} is fastest! {time} for provisional pole!",
                "[shouting] To the top of the sheet - {driver}, {time}!",
                "[shouting] {driver} sets the mark to beat - {time}!",
                "[shouting] Provisional pole to {driver} - {time}!",
                "[shouting] {driver} jumps to P1 in qualifying! {time}!",
                "[shouting] That is the one to beat - {driver}, {time}!",
                "[shouting] {driver} leads them all - {time}!"
            },
        };

        p.Events[nameof(AnnouncementEventType.QualifyingImprovement)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Weight = 40,
            Templates = new List<string>
            {
                "{driver} improves - {time}!",
                "{driver} finds more time! {time}!",
                "Better from {driver} - {time}!",
                "Improvement for {driver} - {time}!",
                "{driver} goes quicker - {time}!",
                "{driver} moves up the order! {time}!",
                "{driver} steps it up - {time}!",
                "{driver} banks a better one - {time}!",
                "More pace from {driver} - {time}!",
                "{driver} lowers the bar - {time}!",
                "{driver} keeps pushing - {time}!",
                "Quicker again from {driver} - {time}!"
            },
        };

        p.Events[nameof(AnnouncementEventType.GridCall)] = new AnnouncementEventConfig
        {
            Enabled = true,
            Weight = 100,
            Templates = new List<string>
            {
                "{class}, {round} - to the grid!",
                "Calling {class} {round} to the grid!",
                "{round}, {class} - drivers to the grid!",
                "Next up: {class}, {round}. To the grid!",
                "{class} {round} - grid up! Marshals: {marshals}.",
                "Grid up for {class}, {round}!",
                "{class}, {round} - to your grid spots!",
                "It is {class}, {round} - to the grid, please!",
                "Drivers for {class} {round} - to the grid!",
                "{round} is next - {class}, grid up!",
                "To the grid! {class}, {round}!",
                "{class} {round} on deck - to the grid!"
            },
        };

        // The split loop's calls. Off by default, like every addition, and
        // only ever fired with a split loop connected.
        p.Events[nameof(AnnouncementEventType.FastestSector)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Weight = 60,
            Templates = new List<string>
            {
                "{driver} goes fastest through sector {sector} - {sectortime}!",
                "Quickest sector {sector} of the session for {driver}, {sectortime}.",
                "{driver} - best sector {sector} so far!",
                "Best sector {sector} yet - {driver}, {sectortime}!",
                "{driver} is quickest through sector {sector} - {sectortime}.",
                "Purple sector {sector} for {driver}!",
                "Sector {sector} - {driver} goes fastest, {sectortime}.",
                "{driver} flies through sector {sector} - {sectortime}!",
                "Fastest sector {sector} now belongs to {driver}.",
                "{driver} lowers the best sector {sector} - {sectortime}!",
                "Top time in sector {sector} for {driver}, {sectortime}.",
                "Nobody has gone through sector {sector} quicker than {driver}!",
            },
        };

        p.Events[nameof(AnnouncementEventType.SplitPace)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Weight = 60,
            Templates = new List<string>
            {
                "{driver} is {gap} up on their best at the split - on for a personal best!",
                "{driver} is {gap} up at the split. Watch this lap!",
                "Up at the split for {driver} - this could be a best!",
                "{driver} is {gap} up at the split!",
                "{driver} up by {gap} at the split - a best could be on.",
                "Green split for {driver} - {gap} up!",
                "Watch {driver} - {gap} up on their best so far.",
                "{driver} is on a flier - {gap} up at the split!",
                "{gap} up at the split for {driver}. Can they hold it?",
                "Personal best pace from {driver} at the split!",
                "{driver} is ahead of their best at the split - {gap}.",
                "Up at the split - {driver} could go quicker here!",
            },
        };

        p.Events[nameof(AnnouncementEventType.SplitRecordPace)] = new AnnouncementEventConfig
        {
            Enabled = false,
            Weight = 88,
            Templates = new List<string>
            {
                "[shouting] {driver} is {gap} up on the track record at the split!",
                "[shouting] {driver} is ahead of record pace at the split - {gap} up!",
                "[shouting] Record pace at the split for {driver}!",
                "[shouting] {driver} is up on the record at the split - {gap}!",
                "[shouting] Track record pace at the split for {driver} - {gap} up!",
                "[shouting] {driver} is ahead of the record at the split!",
                "[shouting] The record is under threat - {driver}, {gap} up at the split!",
                "[shouting] {gap} up on the record for {driver} at the split!",
                "[shouting] Record pace! {driver} is {gap} up at the split!",
                "[shouting] Watch this lap - {driver} is ahead of the record!",
                "[shouting] {driver} is on track for a record - {gap} up at the split!",
                "[shouting] {driver} is up on the record - can they hold it?",
            },
        };

        // THE SPOKEN SPLIT TIMES (22 Oct 2026). The three read in practice
        // and not in races until a club ticks them: practice is where a
        // driver wants their split, and a race has plenty to say already.
        // The sectors at the flag start off - it is a race line, so
        // "practice only" means nothing for it. None says anything without
        // a split loop.
        p.Events[nameof(AnnouncementEventType.SplitTime)] = new AnnouncementEventConfig
        {
            Enabled = false,
            EnabledInPractice = true,
            Weight = 30,
            Templates = new List<string> { "{splittime} at the split." },
        };

        p.Events[nameof(AnnouncementEventType.SplitDelta)] = new AnnouncementEventConfig
        {
            Enabled = false,
            EnabledInPractice = true,
            Weight = 75,
            Templates = new List<string> { "{delta} at the split." },
        };

        p.Events[nameof(AnnouncementEventType.SplitBattle)] = new AnnouncementEventConfig
        {
            Enabled = false,
            EnabledInPractice = true,
            Weight = 55,
            Templates = new List<string>
            {
                "At the split, {driver}'s {gap} up on {rival}.",
                "{driver} has {gap} on {rival} at the split.",
                "At the split it's {driver}, {gap} clear of {rival}.",
                "{gap} between {driver} and {rival} at the split.",
                "{rival} is {gap} behind {driver} at the split!",
                "Through the split, {driver} leads {rival} by {gap}.",
            },
        };

        p.Events[nameof(AnnouncementEventType.SectorsRecap)] = new AnnouncementEventConfig
        {
            Enabled = false,
            EnabledInPractice = false,
            Weight = 50,
            Templates = new List<string>
            {
                "Quickest through {sectors}.",
                "The quickest through {sectors}.",
            },
        };

        // COACHING (22 Oct 2026). For the one driver Race Control is
        // coaching - nobody else ever hears these. On in practice and off
        // in races until a club ticks them, as the split coach is: practice
        // is where a driver is being coached, and a race has its own talk.
        // Short on purpose - the driver is listening for it on the straight.
        p.Events[nameof(AnnouncementEventType.TargetPace)] = new AnnouncementEventConfig
        {
            Enabled = false,
            EnabledInPractice = true,
            Weight = 75,
            Templates = new List<string> { "{pace}." },
        };

        p.Events[nameof(AnnouncementEventType.ConsistencyCoach)] = new AnnouncementEventConfig
        {
            Enabled = false,
            EnabledInPractice = true,
            Weight = 60,
            Templates = new List<string> { "{consistency}." },
        };

        // The gap to their own-best ghost (22 Oct 2026) - on in practice and
        // off in races like the rest of the coaching.
        p.Events[nameof(AnnouncementEventType.GhostGap)] = new AnnouncementEventConfig
        {
            Enabled = false,
            EnabledInPractice = true,
            Weight = 70,
            Templates = new List<string> { "{ghostgap}." },
        };

        return p;
    }

    /// <summary>Human-friendly label + hint for building the settings UI.</summary>
    public static (string Label, string Hint) Describe(AnnouncementEventType type) => type switch
    {
        AnnouncementEventType.RaceStaging => ("Race staging", "Cars called to the grid before a race."),
        AnnouncementEventType.CountdownStarted => ("Countdown started", "The race countdown clock has begun."),
        AnnouncementEventType.RaceStarted => ("Race started", "Green flag - racing begins."),
        AnnouncementEventType.FastLap => ("Fast lap (race best)", "A racer just posted the fastest lap of the RACE - quicker than anyone else so far. One line below is picked at random each time. Placeholders: {driver} {car} {livery} {team} {sponsors} {time}. Check \"Include lap time\" below to auto-append it if your chosen line doesn't already mention {time}."),
        AnnouncementEventType.JumpStart => ("Jump start", "A car crossed the line before the green flag dropped. Placeholders: {driver} {car} {livery} {team} {sponsors}. Whether a penalty is applied automatically is set per class on the Classes page."),
        AnnouncementEventType.PersonalBestLap => ("Personal best lap", "A racer beat their OWN previous best this race, without necessarily being quickest overall. Off by default - with a full grid this fires often. Placeholders: {driver} {car} {livery} {team} {sponsors} {time}."),
        AnnouncementEventType.TrackRecord => ("Track record", "The all-time fastest lap ever recorded on the selected track layout (in Race Control) was just broken - rarer and bigger than a regular fast lap. One line below is picked at random each time. Placeholders: {driver} {car} {livery} {team} {sponsors} {time}."),
        AnnouncementEventType.LeaderChange => ("Leader change", "P1 changed hands (worked out from the running order). One line below is picked at random each time. Placeholders: {driver} {car} {livery} {team} {sponsors} for the new leader; {previous} for who they took it from and {previouslaps} for how many laps that driver has led this race (\"6 laps\"); {leadchanges} for which change this is (\"fourth\") and {leaders} for how many drivers have led (\"three\") - both empty on the first change, so a clause round them drops out; {backinfront} (\"back in front for the second time\") for a driver retaking it. Tick the box below to have the count added for you."),
        AnnouncementEventType.LapCompleted => ("Every lap completed", "Fires on every finish-line pass. One line below is picked at random each time. Placeholders: {driver} {car} {livery} {team} {sponsors} {lap} {time} {laptime}. Use the toggles below to include the lap time automatically or restrict this to only new best laps."),
        AnnouncementEventType.LapTime => ("Lap time only", "A quieter alternative to \"Every lap completed\": announces just the lap time after every lap, with no driver name or lap number. Good for fast tracks where the full announcement is more talking than the lap allows. Use the setting below to announce only every Nth lap per driver, skipping the ones in between."),
        AnnouncementEventType.Streak => ("Consistency streak", "Fires once a racer's consecutive-good-lap streak reaches the threshold set on Sounds → Effects, and again each lap it continues (or every Nth lap, using the setting below, for a quieter option on fast tracks). Use \"only the longest streak\" to hear about the leader of the clean runs and nobody else. One line below is picked at random each time. Placeholders: {driver} {car} {livery} {team} {sponsors} {streak}"),
        AnnouncementEventType.StreakLead => ("Longest streak taken over", "A driver's clean run passes every other run CURRENTLY going, so the longest streak on track changes hands. It is the longest run in progress, not the longest anyone has managed all race - a driver whose 12-lap run ended is no longer in the comparison. Fires once when it changes hands, not every lap. Placeholders: {driver} {car} {livery} {team} {sponsors} {streak} for the new leader, {rival} and {rivalstreak} for whoever they passed."),
        AnnouncementEventType.RaceTimeOver => ("Race time over", "The race time limit was reached - last lap warning."),
        AnnouncementEventType.RaceCompleted => ("Race completed", "The race has finished. Comes in over the last moment and a half of a finish sound three seconds or longer, which is lowered under it. Put {winner} in a line - \"Checkered flag - {winner} takes it!\" - and the finish names the winner itself: one line, made ready on the last lap, said in place of the finish and then Winner named. Lines without {winner} are said in practice and when nobody led."),
        AnnouncementEventType.WinnerCalled => ("Winner named", "Said the moment the finish call has been - the winner's name, while the room is still cheering. Made ready on the last lap (or when time is up) for the top two, so there is no pause after the finish call. Only with Race completed on too. The unofficial result is still read after the cheering. Placeholders: {winner} (or {driver}) and {livery}."),
        AnnouncementEventType.FinalLapsGap => ("Final laps gap", "In a race's last three laps, or its final minute, the gap for the lead called each time the car in second crosses within a second of the leader - \"Point four, he's right there!\". Said within two and a half seconds of the crossing or not at all. Placeholders: {driver} {car} {livery} {team} {sponsors} for the chaser, {rival} for the leader, {gap}."),
        AnnouncementEventType.BestEverHere => ("Fastest ever here (driver)", "A personal best that is also the driver's quickest lap EVER on the track layout picked in Race Control - said instead of the personal best, whether or not Personal best lap is on. Once per driver per race. Needs a layout picked and at least one earlier race for that driver on it; not for demos, rentals or excluded guests. Placeholders: {driver} {car} {livery} {team} {sponsors} {time} for the new lap, {previous} for their old best."),
        AnnouncementEventType.BeatLastTimeOut => ("Quicker than last time out", "A personal best quicker than the driver's best lap on their last night on the track layout picked in Race Control - said instead of the personal best, whether or not Personal best lap is on. Once per driver per night. Not for demos, rentals or excluded guests. Placeholders: {driver} {car} {livery} {team} {sponsors} {time} for the new lap, {previous} for last time's best, {margin} for how much quicker."),
        AnnouncementEventType.BackOnForm => ("Back on form", "A personal best quicker than any of the driver's last three nights on this layout, when all three were slower than their best before them - their best in a while. Said instead of the personal best (and instead of Quicker than last time out). Once per driver per night. Placeholders as Quicker than last time out."),
        AnnouncementEventType.Milestone => ("Milestones", "A driver's 50th race at the club, every hundredth after it, or every thousandth lap (practice counts). The race is said early in it, the lap on the lap itself. Once each, counted from Race History; not for demos, rentals or excluded guests. Placeholders: {driver} {car} {livery} {team} {sponsors} {milestone} - \"hundredth race\", \"two thousandth lap\"."),
        AnnouncementEventType.RivalsSideBySide => ("Rivals side by side", "Two drivers from the Rivalries page within a second of each other on track - said in place of the Close battle line, once per pair per race. Your rivalry line still plays if one passes the other. Placeholders: {driver} (the one chasing), {rival}, {car}, {livery}, {battle} (\"for the lead\", \"for third\")."),
        AnnouncementEventType.PersonalBestsTogether => ("Personal bests together", "When two or three drivers' personal bests are lost because the announcer was mid-line, they are said together once it ends - \"Personal bests for Dee and Al!\" - while those laps are still news. Only with Personal best lap on. Placeholder: {drivers}."),
        AnnouncementEventType.AchievementUnlocked => ("Achievement unlocked", "A driver just earned an achievement. Fires after a race, once the result is saved and the achievements have been worked out - at most a few per race, so a big night doesn't turn into a list. Placeholders: {driver} {car} {livery} {team} {sponsors} {achievement}."),
        AnnouncementEventType.LastLap => ("Last lap", "The leader starts the final lap of a lap-limited race. Fires once. Placeholders: {driver} {car} {livery} {team} {sponsors}."),
        AnnouncementEventType.FinalMinute => ("Final minute", "A timed race has one minute left. Fires once. No placeholders."),
        AnnouncementEventType.MinutesLeft => ("Minutes left", "A timed race's time left, at each whole minute from two up - \"Five minutes to go\". Use the setting below to call only the last few minutes, or every minute. One minute to go is Final minute's. Placeholder: {minutes}."),
        AnnouncementEventType.FinalSeconds => ("Last minute countdown", "Through a timed race's last minute, the time left every 15 seconds - 45, 30 and 15 seconds. The minute itself is Final minute's. Placeholder: {seconds}."),
        AnnouncementEventType.ProvisionalPole => ("Provisional pole (qualifying)", "The top of the qualifying order changes hands. Fires only during a qualifying session. Placeholders: {driver} {car} {livery} {team} {sponsors} {time}."),
        AnnouncementEventType.QualifyingImprovement => ("Qualifying improvement", "A driver improves their own best in a qualifier without taking provisional pole. Off by default. Placeholders: {driver} {car} {livery} {team} {sponsors} {time}."),
        AnnouncementEventType.GridCall => ("Grid call", "A round is called to the grid as it starts. Placeholders: {class} {round} {marshals}."),
        AnnouncementEventType.RecordPace => ("On record pace", "A driver just lapped within two percent of the all-time record for the track layout selected in Race Control, WITHOUT beating it - the lap that says the record is about to go. Needs a layout selected and a record already standing on it. Fires at most once per driver per race, and never before their third counted lap, so one towed lap doesn't set it off. Actually beating the record fires \"Track record\" instead. Placeholders: {driver} {car} {livery} {team} {sponsors} {laptime} for the lap just set, {time} for their best of the race."),
        AnnouncementEventType.DriverRelease => ("Staggered start release", "A staggered driver's turn to go, called the moment their delay is up - and each time you release someone by hand. Only ever fires on a staggered or hand-released start. Keep the lines short: on a five-second stagger the next car's call is already coming. Placeholders: {driver} {car} {livery} {team} {sponsors}."),
        AnnouncementEventType.GhostPassed => ("Passed a ghost", "You got past one of your virtual opponents. Placeholders: {driver} for you, {rival} for the ghost."),
        AnnouncementEventType.PassedByGhost => ("Passed by a ghost", "A virtual opponent got past you - the one that actually stings. Placeholders: {driver} for you, {rival} for the ghost."),
        AnnouncementEventType.CloseBattle => ("Close battle", "Two drivers on the same lap running within a second of each other. Fires once per pair per race - a long scrap would otherwise trigger this every lap. Placeholders: {driver} {car} {livery} {team} {sponsors} for the car in front, {rival} for the one chasing, {battle} for what it is for (\"for the lead\", \"for third\"). A fight for the lead that the line does not mention starts \"Battle for the lead!\"."),
        AnnouncementEventType.Lapped => ("Car gets lapped", "The leader puts a full lap on another driver. Placeholders: {driver} {car} {livery} {team} {sponsors} for the leader, {rival} for the car being lapped."),
        AnnouncementEventType.PositionReport => ("Position report", "Reads out the current running order during a race - \"Sam leads, Bill second, Frank third\". Use the settings below to choose how often it fires and how far down the order it reads. The driver names are inserted automatically, so a line here is the WRAPPER around them - use {positions} for where the list goes. It is read once the last car it names has crossed the line too, so the order is up to date. Tick \"Say each car's gap to the leader\" to have each car given its gap exactly, to the thousandth, the same as the board's Gap to P1 - \"Bill one point two three four back\", and \"a lap down\" for anyone who is. With it ticked, put {gaps} in the line to have the order read as places and the gaps said after it."),
        AnnouncementEventType.YellowFlag => ("Yellow flag", "A yellow/caution flag was called during the race."),
        AnnouncementEventType.RedFlag => ("Red flag", "A red flag was called - racing is stopped."),
        AnnouncementEventType.FastestSector => ("Fastest sector", "With a split loop: a driver goes quicker through a sector than anyone has this session - the line to the split is sector 1, the split back to the line sector 2. Not for the first sector times of a session, which are fastest by default. Placeholders: {driver} {car} {livery} {team} {sponsors} {sector} (its number) {sectortime}."),
        AnnouncementEventType.SplitPace => ("Up at the split", "With a split loop: a driver crosses the split loop at least a tenth up on their own best lap to that point - the lap that might be a personal best, called before it is done. At most once every five laps per driver. Placeholders: {driver} {car} {livery} {team} {sponsors} {split} {gap}."),
        AnnouncementEventType.SplitRecordPace => ("Record pace at the split", "With a split loop: a driver crosses the split loop ahead of the track record lap at that point. Needs the record set with sector times (a record set before the split loop has none). At most once every five laps per driver. Placeholders: {driver} {car} {livery} {team} {sponsors} {split} {gap}."),
        AnnouncementEventType.SplitTime => ("Split time", "With a split loop: each car's time from the line to the split loop, read as it crosses - the split loop's \"Lap time only\". On in practice, off in races, until you tick them. Use the setting below to read only every Nth one per driver. Placeholders: {driver} {car} {livery} {team} {sponsors} {split} {splittime}."),
        AnnouncementEventType.SplitDelta => ("Split coach (up or down)", "With a split loop: for the driver you coach with Coach (name) > At the split on Race Control's right-click menu, how they stand at the split against their own best lap of the session - \"Up a tenth\", \"Down two tenths\", \"Level\". Every split crossing, until you stop coaching them, the race is reset, or the race they were picked for ends (in practice, until Reset). A driver with nothing to hear yet still gets their Split time. Silent until they have a best lap with a split time. With Tones instead of words ticked for them, a tone plays instead. Placeholders: {driver} {car} {livery} {team} {sponsors} {split} {delta}."),
        AnnouncementEventType.SplitBattle => ("Battle gap at the split", "With a split loop: two cars on the same lap less than a second apart, timed at the split - so the room hears a gap closing in the middle of a lap. At most once every five laps per pair, and only when the gap has moved since it was last said. Placeholders: {driver} {car} {livery} {team} {sponsors} for the car in front, {rival} for the one behind, {gap}, {split}, {battle} (\"for the lead\", \"for third\" - empty in practice)."),
        AnnouncementEventType.TargetPace => ("Target lap (coach)", "For the driver you coach with Coach (name) > Target lap... on Race Control's right-click menu: each lap against the target you set - \"On target\" (within a twentieth), \"Two tenths off\", \"A tenth under\". A lap half as long again as their best (a spin, a stop) is not said. With Tones instead of words ticked for them, a tone plays instead. Use the setting below to say it only every Nth lap. Placeholders: {driver} {car} {livery} {team} {sponsors} {pace} {target} {laptime}."),
        AnnouncementEventType.ConsistencyCoach => ("Consistency (coach)", "For the driver you coach with Coach (name) > Consistency on Race Control's right-click menu: once every few clean laps, how far apart those laps were - \"Last five within a tenth - that's your rhythm\", \"Spread's four tenths over the last five - settle it down\" - and whether that is tighter or looser than the block before. A lap half as long again as their best (a spin, a stop) is left out. Use the setting below for how many laps make a block. Placeholders: {driver} {car} {livery} {team} {sponsors} {consistency} {spread} {laps}."),
        AnnouncementEventType.GhostGap => ("Gap to their ghost (coach)", "For the driver you coach with Coach (name) > Gap to their ghost on Race Control's right-click menu, once they have an own-best ghost on track (Chase (name)'s best): at the line, how far behind or ahead of the ghost they are on the track - \"Two tenths behind your ghost\", \"A tenth ahead of your ghost\", \"Level with your ghost\". Placeholders: {driver} {car} {livery} {team} {sponsors} {ghostgap} {gap}."),
        AnnouncementEventType.SectorsRecap => ("Sectors at the flag", "With a split loop: after a race, who was quickest through each sector, said straight after the unofficial result - \"Quickest through sector one was Sam, sector two Bill.\" When one driver was quickest through every sector it says so instead (\"Sam was quickest through both sectors.\"), whatever the line. Off until you tick it. Placeholder: {sectors}."),
        AnnouncementEventType.GreenFlagResumed => ("Green flag (resumed)", "Racing resumed after a yellow or red. Separate from \"Race started\" so the restart can be worded differently from the initial start."),
        _ => (type.ToString(), string.Empty),
    };
}
