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
        Assert.Contains("GoalWasSaid(introGoalDriver);", source, StringComparison.Ordinal);

        // The principal's interview: landed when carried, handed back when not or when it failed.
        // Judged on the answers as they will be spoken (lookback): see the test below.
        Assert.Contains("if (InterviewSaysGoal(kept, DriverCrew.GoalTonight(_profiles.GetForAnyThread(focus), DateTime.Now)))", source, StringComparison.Ordinal);
        Assert.DoesNotContain("InterviewSaysGoal(exchanges,", source, StringComparison.Ordinal);
        Assert.Contains("GoalWasSaid(focus);", source, StringComparison.Ordinal);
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
