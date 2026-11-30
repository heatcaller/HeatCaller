namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 #32 (29 Nov 2026): a driver's goal held for the next race
/// night was saved as "landed tonight" the moment it was offered to a
/// prompt, before the model was asked. An intro that failed or left the goal
/// out handed the note back, but the goal was already used up - so if no
/// later segment said it, nobody ever heard it. It is now saved only once a
/// written line carries it.
/// </summary>
public sealed class BugHunt25_CommentaryServiceTests : IDisposable
{
    /// <summary>Declared first: ProfileStore.Load reads from wherever AppPaths points.</summary>
    private readonly TempAppData _data = new();

    public void Dispose() => _data.Dispose();

    private static readonly DateTime Wednesday = new(2026, 11, 18);
    private static readonly DateTime SaturdayEvening = new(2026, 11, 21, 19, 0, 0);
    private static readonly DateTime NextWednesdayEvening = new(2026, 11, 25, 19, 0, 0);

    private static ProfileStore HeldGoalOnFile()
    {
        var profiles = ProfileStore.Load();
        Assert.True(profiles.TryAdd(new DriverProfile
        {
            Transponder = "100",
            DriverName = "Sam",
            CrewGoal = "Win the A-Main",
            CrewGoalNight = Wednesday,
            CrewGoalHeld = true,
        }, out _));

        return profiles;
    }

    private static CommentaryService Desk(ProfileStore profiles, List<(string Transponder, DateTime At)> told)
    {
        var desk = new CommentaryService(profiles, new AppSettings { CommentaryEnabled = true, CommentaryMaxWords = 60, DriversPickCrew = true });

        // As MainForm wires it, less the hop to the UI thread.
        desk.HeldGoalGiven = (transponder, at) =>
        {
            told.Add((transponder, at));
            DriverCrew.SaveLandedGoal(profiles, transponder, at);
        };

        return desk;
    }

    [Fact]
    public void A_held_goal_offered_to_an_intro_that_never_says_it_is_still_there_the_next_race_night()
    {
        var profiles = HeldGoalOnFile();
        var told = new List<(string Transponder, DateTime At)>();
        var desk = Desk(profiles, told);

        // Offered to Saturday's intro...
        Assert.Contains("Win the A-Main", desk.CrewNoteLines("100", "Sam", CommentaryService.CrewNote.Goal, "intro:heat1", SaturdayEvening));

        // ...which fails, or comes back without it, and hands the note back.
        desk.ReleaseNote("100", CommentaryService.CrewNote.Goal, "intro:heat1", SaturdayEvening);

        // Nothing was saved: it used to be landed on Saturday already.
        Assert.Empty(told);
        Assert.True(profiles.Get("100")!.CrewGoalHeld);
        Assert.Equal(Wednesday, profiles.Get("100")!.CrewGoalNight);

        // So the next race night still has it to say.
        Assert.Contains("Win the A-Main", desk.CrewNoteLines("100", "Sam", CommentaryService.CrewNote.Goal, "intro:heat1-next", NextWednesdayEvening));
    }

    [Fact]
    public void A_held_goal_is_saved_as_tonights_once_a_written_line_carries_it()
    {
        var profiles = HeldGoalOnFile();
        var told = new List<(string Transponder, DateTime At)>();
        var desk = Desk(profiles, told);

        Assert.Contains("Win the A-Main", desk.CrewNoteLines("100", "Sam", CommentaryService.CrewNote.Goal, "intro:heat1", SaturdayEvening));
        Assert.Empty(told);

        desk.GoalWasSaid("100", SaturdayEvening);

        Assert.Equal(("100", SaturdayEvening), Assert.Single(told));
        Assert.False(profiles.Get("100")!.CrewGoalHeld);
        Assert.Equal(new DateTime(2026, 11, 21), profiles.Get("100")!.CrewGoalNight);

        // Once a night, and nothing for a driver with no goal held or nobody at all.
        desk.GoalWasSaid("100", SaturdayEvening);
        desk.GoalWasSaid("nobody", SaturdayEvening);
        desk.GoalWasSaid(null, SaturdayEvening);
        Assert.Single(told);
    }

    [Fact]
    public void A_principals_interview_is_checked_for_the_goals_own_words()
    {
        var said = new[]
        {
            new CommentaryService.InterviewExchange("How is the team feeling?", "We're calm. The plan tonight is simple - win the A-Main."),
            new CommentaryService.InterviewExchange("And the rivals?", "We respect them all."),
        };

        var notSaid = new[]
        {
            new CommentaryService.InterviewExchange("How is the team feeling?", "We're calm and ready."),
            new CommentaryService.InterviewExchange("And the rivals?", "We respect them all."),
        };

        // "We", not the driver's name: judged on the goal's words alone.
        Assert.True(CommentaryService.InterviewSaysGoal(said, "Win the A-Main"));
        Assert.False(CommentaryService.InterviewSaysGoal(notSaid, "Win the A-Main"));

        // An interview that never came back said nothing.
        Assert.False(CommentaryService.InterviewSaysGoal(null, "Win the A-Main"));
        Assert.False(CommentaryService.InterviewSaysGoal(Array.Empty<CommentaryService.InterviewExchange>(), "Win the A-Main"));
    }

    [Fact]
    public void The_goal_is_landed_where_the_line_is_seen_to_carry_it_and_not_where_it_is_offered()
    {
        var source = Source("CommentaryService.cs");

        // Offering no longer tells the window.
        var offer = source[source.IndexOf("internal string CrewNoteLines(", StringComparison.Ordinal)..];
        offer = offer[..offer.IndexOf("if (wanted.HasFlag(CrewNote.Thanks)", StringComparison.Ordinal)];
        Assert.DoesNotContain("given(profile.Transponder, now);", offer, StringComparison.Ordinal);
        Assert.DoesNotContain("FirstLandingTonight(", offer, StringComparison.Ordinal);

        // The intro lands it when the line says it, and hands it back when not.
        // (Open items, 30 Nov 2026: through GoalWritten, which lands it at once
        // with no announcer reporting and otherwise when the line is spoken.)
        Assert.Contains("GoalWritten(answer, introGoalDriver, introSegment);", source, StringComparison.Ordinal);

        // The principal's interview: landed when carried, handed back when not or when it failed.
        // Judged on the answers as they will be spoken (lookback): see the test below.
        Assert.Contains("if (InterviewSaysGoal(kept, DriverCrew.GoalTonight(_profiles.GetForAnyThread(focus), DateTime.Now)))", source, StringComparison.Ordinal);
        Assert.DoesNotContain("InterviewSaysGoal(exchanges,", source, StringComparison.Ordinal);
        Assert.Contains("GoalLine(kept, DriverCrew.GoalTonight(_profiles.GetForAnyThread(focus), DateTime.Now)),", source, StringComparison.Ordinal);
        Assert.Contains("focus, principalSegment);", source, StringComparison.Ordinal);
        Assert.Equal(2, source.Split("ReleaseNote(focus, CrewNote.Goal, principalSegment);").Length - 1);
    }

    [Fact]
    public void A_goal_said_only_in_a_sentence_listing_the_field_is_not_counted_once_that_sentence_is_cut()
    {
        string[] grid = { "Annie Wayout", "Al Gorithim", "Terry Byte", "Ela Vayter", "Dee Ploy" };
        const string Goal = "Beat Al, Terry, Ela and Dee";

        var written = new[]
        {
            new CommentaryService.InterviewExchange("How is the team feeling?", "We're ready. The plan is to beat Al, Terry, Ela and Dee."),
            new CommentaryService.InterviewExchange("Anything else?", "We'll keep it clean."),
        };

        // As the model wrote it, the goal is there...
        Assert.True(CommentaryService.InterviewSaysGoal(written, Goal));

        // ...but the sentence that says it names three of the grid, and goes before it is spoken.
        var spoken = CommentaryService.WithoutGridRollCalls(written, grid);
        Assert.Equal("We're ready.", spoken[0].Answer);
        Assert.False(CommentaryService.InterviewSaysGoal(spoken, Goal));

        // The principal's interview cuts first and checks what is left.
        var source = Source("CommentaryService.cs");
        var cut = source.IndexOf("var kept = exchanges is null ? null : WithoutGridRollCalls(exchanges, grid, log);", StringComparison.Ordinal);
        var check = source.IndexOf("if (InterviewSaysGoal(kept,", StringComparison.Ordinal);
        Assert.True(cut >= 0 && check > cut, "the goal should be looked for after the sentences listing the field are cut");
    }

    // ---- Open items (30 Nov 2026): the goal lands when its line is SPOKEN ----
    //
    // A line written with the goal in it still counted as the goal said, and
    // a written line can be dropped at the speaker - a flag clearing the
    // queue, a mute, the countdown. The goal was used up unheard.

    private const string IntroLine = "Welcome back to the track! Heat three is on the grid, and Sam says the plan is to win the A-Main tonight.";

    [Fact]
    public void A_written_line_that_is_dropped_unsaid_lands_nothing_and_hands_the_note_back()
    {
        var profiles = HeldGoalOnFile();
        var told = new List<(string Transponder, DateTime At)>();
        var desk = Desk(profiles, told);
        desk.AnnouncerReportsLines = true;

        Assert.Contains("Win the A-Main", desk.CrewNoteLines("100", "Sam", CommentaryService.CrewNote.Goal, "intro:heat1", SaturdayEvening));
        desk.GoalWritten(IntroLine, "100", "intro:heat1", SaturdayEvening);

        // Written is not said: nothing is saved yet, and nobody else may have the note meanwhile.
        Assert.Empty(told);
        Assert.Equal(string.Empty, desk.CrewNoteLines("100", "Sam", CommentaryService.CrewNote.Goal, "principal:heat1", SaturdayEvening));

        // The announcer is handed the line, and a flag clears it from the queue.
        var watch = desk.GoalCarriedBy(IntroLine, SaturdayEvening);
        Assert.NotNull(watch);
        watch!.Value.Lost();

        // It used to be landed on Saturday already. Still held, and the next segment to ask has it.
        Assert.Empty(told);
        Assert.True(profiles.Get("100")!.CrewGoalHeld);
        Assert.Equal(Wednesday, profiles.Get("100")!.CrewGoalNight);
        Assert.Contains("Win the A-Main", desk.CrewNoteLines("100", "Sam", CommentaryService.CrewNote.Goal, "principal:heat1", SaturdayEvening));

        // Lost settled it: a late "spoken" for the same line lands nothing.
        watch.Value.Spoken();
        Assert.Empty(told);
    }

    [Fact]
    public void A_written_line_lands_the_goal_once_when_the_announcer_has_spoken_it()
    {
        var profiles = HeldGoalOnFile();
        var told = new List<(string Transponder, DateTime At)>();
        var desk = Desk(profiles, told);
        desk.AnnouncerReportsLines = true;

        Assert.Contains("Win the A-Main", desk.CrewNoteLines("100", "Sam", CommentaryService.CrewNote.Goal, "intro:heat1", SaturdayEvening));
        desk.GoalWritten(IntroLine, "100", "intro:heat1", SaturdayEvening);
        Assert.Empty(told);

        // A line that is not the intro is nobody's.
        Assert.Null(desk.GoalCarriedBy("Two minutes to the start of heat three.", SaturdayEvening));
        Assert.Null(desk.GoalCarriedBy(null, SaturdayEvening));

        var watch = desk.GoalCarriedBy(IntroLine, SaturdayEvening);
        Assert.NotNull(watch);
        watch!.Value.Spoken();

        Assert.Equal(("100", SaturdayEvening), Assert.Single(told));
        Assert.False(profiles.Get("100")!.CrewGoalHeld);

        // Spoken settled it: the ways out after that (the work's own finally,
        // a refusal at the door) give nothing back, and it is not told twice.
        watch.Value.Lost();
        watch.Value.Spoken();
        Assert.Single(told);
        Assert.Equal(string.Empty, desk.CrewNoteLines("100", "Sam", CommentaryService.CrewNote.Goal, "principal:heat1", SaturdayEvening));

        // And the line is asked about once: said again (Repeat), it is nobody's.
        Assert.Null(desk.GoalCarriedBy(IntroLine, SaturdayEvening));
    }

    [Fact]
    public void With_no_announcer_reporting_a_written_line_lands_the_goal_as_it_did()
    {
        var profiles = HeldGoalOnFile();
        var told = new List<(string Transponder, DateTime At)>();
        var desk = Desk(profiles, told);

        // Nobody would ever say "spoken", so waiting for it would quote the goal every race night.
        Assert.False(desk.AnnouncerReportsLines);
        Assert.Contains("Win the A-Main", desk.CrewNoteLines("100", "Sam", CommentaryService.CrewNote.Goal, "intro:heat1", SaturdayEvening));
        desk.GoalWritten(IntroLine, "100", "intro:heat1", SaturdayEvening);

        Assert.Equal(("100", SaturdayEvening), Assert.Single(told));
        Assert.Null(desk.GoalCarriedBy(IntroLine, SaturdayEvening));
    }

    [Fact]
    public void The_line_handed_to_the_announcer_is_known_with_the_announcers_name_put_in()
    {
        // As written, whatever the punctuation and capitals.
        Assert.True(CommentaryService.CarriesLine(IntroLine, IntroLine));
        Assert.True(CommentaryService.CarriesLine(IntroLine.ToUpperInvariant().Replace(",", " -"), IntroLine));

        // On Air puts "I'm <name>." in after the first sentence, or on the end of a one-sentence opening.
        Assert.True(CommentaryService.CarriesLine(
            "Welcome back to the track! I'm Dave Marsh. Heat three is on the grid, and Sam says the plan is to win the A-Main tonight.",
            IntroLine));
        Assert.True(CommentaryService.CarriesLine(IntroLine + " I'm Dave Marsh.", IntroLine));

        // Another line, a line cut short, a line with words changed in two places, and nothing at all are not it.
        Assert.False(CommentaryService.CarriesLine("Two minutes to the start of heat three.", IntroLine));
        Assert.False(CommentaryService.CarriesLine("Welcome back to the track!", IntroLine));
        Assert.False(CommentaryService.CarriesLine(
            "Welcome back to the circuit! Heat three is on the grid, and Sam says the plan is to win the B-Main tonight.",
            IntroLine));
        Assert.False(CommentaryService.CarriesLine(null, IntroLine));
        Assert.False(CommentaryService.CarriesLine(IntroLine, null));
        Assert.False(CommentaryService.CarriesLine(IntroLine, "  "));
    }

    [Fact]
    public void The_interview_line_that_carries_the_goal_is_the_one_the_announcer_reports_on()
    {
        var said = new[]
        {
            new CommentaryService.InterviewExchange("How is the team feeling?", "We're calm and ready."),
            new CommentaryService.InterviewExchange("What are you hoping for?", "The plan tonight is simple - win the A-Main."),
        };

        Assert.Equal("The plan tonight is simple - win the A-Main.", CommentaryService.GoalLine(said, "Win the A-Main"));

        // Its words spread over two answers: all of it has been heard by the last.
        var spread = new[]
        {
            new CommentaryService.InterviewExchange("How is the team feeling?", "We want a clean start."),
            new CommentaryService.InterviewExchange("And then?", "Then a podium would do nicely."),
        };

        Assert.Equal("Then a podium would do nicely.", CommentaryService.GoalLine(spread, "A clean getaway and a podium"));

        // Not said, or no interview: no line.
        Assert.Null(CommentaryService.GoalLine(said, "Finish every lap without crashing"));
        Assert.Null(CommentaryService.GoalLine(null, "Win the A-Main"));
    }

    [Fact]
    public void A_principals_answer_cut_by_the_countdown_hands_the_goal_back()
    {
        var profiles = HeldGoalOnFile();
        var told = new List<(string Transponder, DateTime At)>();
        var desk = Desk(profiles, told);
        desk.AnnouncerReportsLines = true;

        const string Answer = "The plan tonight is simple - win the A-Main.";

        Assert.Contains("Win the A-Main", desk.CrewNoteLines("100", "Sam", CommentaryService.CrewNote.Goal, "principal:heat1", SaturdayEvening));
        desk.GoalWritten(Answer, "100", "principal:heat1", SaturdayEvening);

        // The question before it is spoken: nothing to do with the goal.
        Assert.Null(desk.GoalCarriedBy("What are you hoping for?", SaturdayEvening));

        // The answer is cut: the next race's intro may have the goal.
        desk.GoalCarriedBy(Answer, SaturdayEvening)!.Value.Lost();
        Assert.Empty(told);
        Assert.Contains("Win the A-Main", desk.CrewNoteLines("100", "Sam", CommentaryService.CrewNote.Goal, "intro:heat2", SaturdayEvening));
    }

    [Fact]
    public void The_announcer_tells_the_lines_owner_spoken_or_lost_on_every_way_out()
    {
        var announcer = Source("AnnouncementService.cs");

        // Both ways a written line is handed over ask who is watching it, with the line as written.
        var reminder = announcer[announcer.IndexOf("public void SpeakReminder(", StringComparison.Ordinal)..];
        reminder = reminder[..reminder.IndexOf("private static void Dequeued(", StringComparison.Ordinal)];
        var prepared = announcer[announcer.IndexOf("public void SpeakPrepared(", StringComparison.Ordinal)..];
        prepared = prepared[..prepared.IndexOf("internal static string SpellOutTimesForSpeech(", StringComparison.Ordinal)];

        Assert.Contains("var watch = WatchFor(text);", reminder, StringComparison.Ordinal);
        Assert.Contains("var watch = WatchFor(prepared.DisplayText);", prepared, StringComparison.Ordinal);

        foreach (var body in new[] { reminder, prepared })
        {
            // Spoken once, past every check that drops a line...
            Assert.Equal(1, body.Split("Dequeued(watch?.Spoken);").Length - 1);

            // ...and lost when muted at the door, when the work ends unsaid, and when the queue turns it down...
            Assert.Equal(3, body.Split("Dequeued(watch?.Lost);").Length - 1);

            // ...or bins it while it waits (a flag, a countdown) - the sponsors' give-back.
            Assert.Contains("lost: watch?.Lost);", body, StringComparison.Ordinal);
        }

        // A prepared line is spoken only after its last drop check.
        Assert.True(
            prepared.IndexOf("Dequeued(watch?.Spoken);", StringComparison.Ordinal)
            > prepared.LastIndexOf("WithdrawAnnouncementText(prepared.DisplayText);", StringComparison.Ordinal),
            "a prepared line should be told spoken only once nothing can drop it");

        // And the two are joined where both are held, the commentary told second.
        var joined = Source("AnnouncerControl.Director.cs");
        var asks = joined.IndexOf("_announcer.LineWatch = text => commentary.GoalCarriedBy(text);", StringComparison.Ordinal);
        var reports = joined.IndexOf("_commentary.AnnouncerReportsLines = true;", StringComparison.Ordinal);
        Assert.True(asks >= 0 && reports > asks, "the announcer should be asking before the commentary waits on it");
    }

    [Fact]
    public void A_voice_tag_in_the_written_line_or_the_spoken_one_does_not_hide_the_line()
    {
        // The written line can carry voice tags that are taken out before it
        // is handed to the announcer, or be tagged afterwards.
        var tagged = "[excited] Welcome back to the track! [cheerful] Heat three is on the grid, and Sam says the plan is to win the A-Main tonight.";

        Assert.True(CommentaryService.CarriesLine(IntroLine, tagged));
        Assert.True(CommentaryService.CarriesLine(tagged, IntroLine));
        Assert.False(CommentaryService.CarriesLine("[excited] Two minutes to the start of heat three.", tagged));
    }

    [Fact]
    public void A_real_announcer_that_is_muted_tells_the_lines_owner_it_was_lost_and_asks_about_no_other_line()
    {
        var announcer = new AnnouncementService(ProfileStore.Load(), VoiceSettingsStore.Load(), SoundEffectsStore.Load());
        var spoken = 0;
        var lost = 0;
        var asked = new List<string>();

        announcer.LineWatch = text =>
        {
            asked.Add(text);
            return text == IntroLine ? (() => spoken++, () => lost++) : null;
        };

        announcer.Muted = true;
        announcer.SpeakReminder(IntroLine);
        announcer.SpeakReminder("Two minutes to the start of heat three.");

        Assert.Equal(0, spoken);
        Assert.Equal(1, lost);
        Assert.Equal(2, asked.Count);
    }

    [Fact]
    public void The_main_window_joins_the_announcer_to_the_commentary_as_soon_as_both_exist()
    {
        var window = Source("MainForm.cs");
        var made = window.IndexOf("_commentary = new CommentaryService(", StringComparison.Ordinal);
        var joined = window.IndexOf("_announcer.LineWatch = text => _commentary.GoalCarriedBy(text);", StringComparison.Ordinal);

        Assert.True(made >= 0 && joined > made, "joined after both are made");
        Assert.Contains("_commentary.AnnouncerReportsLines = true;", window[joined..], StringComparison.Ordinal);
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
