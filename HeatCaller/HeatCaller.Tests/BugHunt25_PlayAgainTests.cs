namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 (29 Nov 2026), Play Again: a streamed line was looked up for
/// replay under different words from the ones it was saved under (#23); the
/// winner's line was kept as a "Finish" line, so "Play winner" never showed
/// (#24); a replayed race call was checked for being out of date when the
/// button was pressed, not when it was heard (#45); flag calls, the winner
/// and prepared lines were replayed at full level instead of the Mixer's
/// announcer level (#46); and between-race calls queued under a name were
/// kept as "Commentary" (#47).
/// </summary>
public sealed class BugHunt25_PlayAgainTests
{
    private static readonly DateTime Evening = new(2026, 11, 29, 20, 41, 12);

    private static RaceFactsStamp Race(long race, int leaderLaps) => new(race, 0, 0, leaderLaps, 0);

    private static SaidLine Line(long n, SaidKind kind, string words, long race = 3, int leaderLaps = 14, string? label = null, string? libraryText = null) =>
        new(n, words, words, kind, "Finley", Evening.AddSeconds(n), Race(race, leaderLaps), null, new byte[] { 1 }, null, label, n, libraryText);

    // --- #23: a streamed line is found under the words it was saved under ----------

    [Fact]
    public void A_streamed_line_is_looked_up_under_the_words_its_take_was_saved_under()
    {
        var streamed = Line(1, SaidKind.CallUp, "Samantha Parker, to the A-Main.", libraryText: "Sam P, to the Ay-Main.");

        Assert.Equal("Sam P, to the Ay-Main.", PlayAgain.LibraryWords(streamed));

        // The words the privacy check and the list read are still the line's own.
        Assert.Equal("Samantha Parker, to the A-Main.", streamed.Text);

        // A line whose words the voice was sent unchanged is found under its own.
        Assert.Equal("Green flag!", PlayAgain.LibraryWords(Line(2, SaidKind.Start, "Green flag!")));
        Assert.Equal("Green flag!", PlayAgain.LibraryWords(Line(3, SaidKind.Start, "Green flag!", libraryText: string.Empty)));
    }

    [Fact]
    public void The_streamed_path_keeps_those_words_and_the_replay_uses_them()
    {
        var streaming = Source("AnnouncementService.Streaming.cs");

        // Saved under cloudText, and kept with it.
        Assert.Contains("VoiceLibrary.Shared.Save(profile, cloudText, EncodeWav(pcm, StreamedPcmFormat));", streaming, StringComparison.Ordinal);
        Assert.Contains("NoteSaid(text, null, profile, announcingLogPrefix, libraryText: cloudText);", streaming, StringComparison.Ordinal);

        var replay = Source("AnnouncementService.PlayAgain.cs");
        Assert.Contains("TryLoadAsync(profile, PlayAgain.LibraryWords(line));", replay, StringComparison.Ordinal);
        Assert.DoesNotContain("TryLoadAsync(profile, line.Text)", replay, StringComparison.Ordinal);
    }

    // --- #24: the winner named as the flag call is kept as the winner -------------

    [Fact]
    public void The_winners_line_said_as_the_flag_call_is_kept_as_the_winner()
    {
        var prefix = PlayAgain.FlagTakePrefix(AnnouncementEventType.RaceCompleted, namesTheWinner: true);

        Assert.Equal(SaidKind.Winner, PlayAgain.KindOf(AnnouncementEventType.RaceCompleted, null, prefix));

        // A finish call that names nobody is still the finish, and a flag is a flag.
        Assert.Equal(SaidKind.Finish, PlayAgain.KindOf(
            AnnouncementEventType.RaceCompleted, null, PlayAgain.FlagTakePrefix(AnnouncementEventType.RaceCompleted, namesTheWinner: false)));
        Assert.Equal("[voice] RedFlag", PlayAgain.FlagTakePrefix(AnnouncementEventType.RedFlag, namesTheWinner: false));
        Assert.Equal(SaidKind.Flag, PlayAgain.KindOf(AnnouncementEventType.RedFlag, null, "[voice] RedFlag"));
    }

    [Fact]
    public void After_the_flag_the_button_plays_the_winner_not_the_finish_call_or_an_old_call_up()
    {
        // As the default settings leave the log: the call-up for this race,
        // the winner named after the fanfare, then the finish call's own words.
        var callUp = Line(1, SaidKind.CallUp, "Heat 4, to the drivers' stand.");
        var winner = Line(2, PlayAgain.KindOf(AnnouncementEventType.RaceCompleted, null, PlayAgain.FlagTakePrefix(AnnouncementEventType.RaceCompleted, true)), "Victory for Maya Ortiz!");
        var finish = Line(3, SaidKind.Finish, "That's the finish!");
        IReadOnlyList<SaidLine> log = new[] { finish, winner, callUp };

        var press = PlayAgain.MainPress(log, PlayAgainPhase.AfterTheFlag, muted: false, Race(3, 14), raceOverSince: true);

        Assert.Equal("Play winner", press.Caption);
        Assert.True(press.Enabled);
        Assert.Same(winner, Assert.Single(press.Lines));
    }

    [Fact]
    public void The_flag_path_says_when_its_take_names_the_winner()
    {
        Assert.Contains("SpeakFlagTake(AnnouncementEventType.RaceCompleted, text, take, profile, config, how, namesTheWinner: true);", Source("AnnouncementService.Winner.cs"), StringComparison.Ordinal);
        Assert.Contains("NoteSaid(text, made.Value.Audio, null, PlayAgain.FlagTakePrefix(type, namesTheWinner), type);", Source("AnnouncementService.PreparedLines.cs"), StringComparison.Ordinal);
    }

    // --- #45: checked when heard, not only when pressed ---------------------------

    [Fact]
    public void A_race_call_the_race_has_moved_past_is_dropped_from_what_is_played()
    {
        var gap = Line(5, SaidKind.RaceCall, "Maya leads by two seconds.", race: 3, leaderLaps: 14);
        var notice = Line(6, SaidKind.Notice, "The canteen is open.");
        IReadOnlyList<SaidLine> lines = new[] { gap, notice };

        // Still on the lap it was said on: both play.
        Assert.Equal(2, PlayAgain.StillTrue(lines, Race(3, 14), raceOverSince: false).Count);

        // The leader has started another lap since: the gap is no longer true.
        Assert.Same(notice, Assert.Single(PlayAgain.StillTrue(lines, Race(3, 15), raceOverSince: false)));

        // A new race, or the flag.
        Assert.Same(notice, Assert.Single(PlayAgain.StillTrue(lines, Race(4, 0), raceOverSince: false)));
        Assert.Same(notice, Assert.Single(PlayAgain.StillTrue(lines, Race(3, 14), raceOverSince: true)));

        // Nothing but the race call: nothing left to play.
        Assert.Empty(PlayAgain.StillTrue(new[] { gap }, Race(3, 15), raceOverSince: false));
    }

    [Fact]
    public void The_announcer_checks_each_line_again_once_it_has_the_speaker()
    {
        var replay = Source("AnnouncementService.PlayAgain.cs");

        var speaker = replay.IndexOf("await _audioPlaybackLock.WaitAsync();", StringComparison.Ordinal);
        var check = replay.IndexOf("if (PlayAgain.WhyOutOfDate(line, RaceFactsNow(), raceOver) is not null)", StringComparison.Ordinal);
        var play = replay.IndexOf("await PlayAsync(audio, volume,", StringComparison.Ordinal);

        // With the speaker in hand, and before a word of it is heard.
        Assert.True(speaker >= 0 && check > speaker && play > check, "the replay should be checked between getting the speaker and playing");

        // And a row of the list is checked again at the press, not only when the menu was drawn.
        var page = Source("RaceControlControl.PlayAgain.cs");
        Assert.Contains("var stillTrue = PlayAgain.StillTrue(lines, _announcer.RaceFactsNow(), over);", page, StringComparison.Ordinal);
        Assert.Contains("_announcer.PlayAgainLines(lines, over)", page, StringComparison.Ordinal);
    }

    [Fact]
    public void A_row_whose_line_has_gone_is_told_there_is_nothing_to_play_not_that_the_race_moved_on()
    {
        // Lookback: the chosen line dropped off the list while the menu stayed
        // open, so nothing is handed in - and nothing comes back as still true.
        IReadOnlyList<SaidLine> log = new[] { Line(9, SaidKind.Notice, "The canteen is open.") };
        var gone = PlayAgain.WithItsExchange(log, Line(1, SaidKind.CallUp, "Heat 4, to the drivers' stand."));

        Assert.Empty(gone);
        Assert.Empty(PlayAgain.StillTrue(gone, Race(4, 0), raceOverSince: false));

        // "Moved on" is only for lines that were there to check; an empty
        // list goes on to the announcer, which says there's nothing to play again.
        var page = Source("RaceControlControl.PlayAgain.cs");
        Assert.Contains("if (lines.Count > 0 && stillTrue.Count == 0)", page, StringComparison.Ordinal);
        Assert.DoesNotContain("if (stillTrue.Count == 0)", page, StringComparison.Ordinal);

        var replay = Source("AnnouncementService.PlayAgain.cs");
        var empty = replay.IndexOf("if (lines.Count == 0)", StringComparison.Ordinal);
        var first = replay.IndexOf("var first = lines[0];", StringComparison.Ordinal);
        Assert.True(empty >= 0 && first > empty, "the announcer should answer an empty list before reading its first line");
        Assert.Contains("return \"there's nothing to play again\";", replay, StringComparison.Ordinal);
    }

    // --- #46: at the Mixer's announcer level --------------------------------------

    [Fact]
    public void A_line_kept_without_its_voice_is_played_again_at_the_mixers_announcer_level()
    {
        // A flag call, the winner, a prepared line: no voice kept. The Mixer's announcer strip is at 60.
        Assert.Equal(0.6, PlayAgain.ReplayLevel(linesOwn: null, announcerNow: 0.6));

        // A queued line keeps its own voice's level.
        Assert.Equal(0.8, PlayAgain.ReplayLevel(linesOwn: 0.8, announcerNow: 0.6));

        var replay = Source("AnnouncementService.PlayAgain.cs");
        Assert.Contains("AnnouncementGain(PlayAgain.ReplayLevel(line.Profile?.Volume, _voiceStore.Current.Volume));", replay, StringComparison.Ordinal);
        Assert.DoesNotContain("line.Profile?.Volume ?? 1.0", replay, StringComparison.Ordinal);
    }

    // --- #47: named between-race calls are notices --------------------------------

    [Theory]
    [InlineData("Countdown")]
    [InlineData("Marshals")]
    [InlineData("Two races out")]
    [InlineData("Not checked in")]
    [InlineData("Break")]
    [InlineData("Long break")]
    [InlineData("Roll call")]
    [InlineData("Welcome")]
    [InlineData("What's next")]
    [InlineData("Get ready")]
    [InlineData("To tech")]
    [InlineData("Coming up next")]
    [InlineData("Club notice")]
    public void A_between_race_call_queued_under_its_name_is_a_notice_not_commentary(string name)
    {
        Assert.Equal(SaidKind.Notice, PlayAgain.KindOf(AnnouncementEventType.Reminder, name, "[voice] Reminder"));
    }

    [Fact]
    public void A_commentary_segment_and_a_call_up_are_still_what_they_were()
    {
        Assert.Equal(SaidKind.Commentary, PlayAgain.KindOf(AnnouncementEventType.Reminder, "Race preview", "[voice] Reminder"));
        Assert.Equal(SaidKind.Commentary, PlayAgain.KindOf(AnnouncementEventType.Reminder, "Team Principal", "[voice] Reminder (prepared)"));
        Assert.Equal(SaidKind.CallUp, PlayAgain.KindOf(AnnouncementEventType.Reminder, "Call-up", "[voice] Reminder"));
        Assert.Equal(SaidKind.Notice, PlayAgain.KindOf(AnnouncementEventType.Reminder, "Notice", "[voice] Reminder"));
    }

    [Fact]
    public void Two_marshals_calls_a_moment_apart_are_not_one_exchange()
    {
        var kind = PlayAgain.KindOf(AnnouncementEventType.Reminder, "Marshals", "[voice] Reminder");
        var first = new SaidLine(1, "Marshals for heat 4.", "Marshals for heat 4.", kind, "Finley", Evening, Race(3, 0), null, new byte[] { 1 }, null, "Marshals", 1);
        IReadOnlyList<SaidLine> log = new[] { first };

        // Ten seconds later, under the same name: a group of its own.
        Assert.Equal(2, PlayAgain.GroupFor(log, kind, "Marshals", Evening.AddSeconds(10), 2));
    }

    private static string Source(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "HeatCaller", "HeatCaller", file)).Replace("\r\n", "\n");
    }
}
