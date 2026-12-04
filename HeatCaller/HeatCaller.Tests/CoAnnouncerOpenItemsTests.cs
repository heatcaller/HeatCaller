using HeatCaller;

namespace HeatCaller.Tests;

/// <summary>
/// Co-announcer plan phase 5, the open items (3 Dec 2026, Asher: "it's time
/// to build the 2.0 plan using the build it skill").
/// </summary>
public class CoAnnouncerOpenItemsTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 20, 0, 0, DateTimeKind.Utc);

    private static string Name(string t) => t;

    private static IReadOnlyList<BoothCar> Order(params string[] transponders) =>
        transponders.Select((t, i) => new BoothCar(t, i + 1, i > 0 ? 300 : null)).ToList();

    // ---- Step 1: practice and qualifying ------------------------------------

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    public void Places_count_only_in_a_race_that_is_not_practice_or_a_qualifier(bool practice, bool qualifier, bool counts) =>
        Assert.Equal(counts, BoothRoles.PlacesCount(practice, qualifier));

    [Fact]
    public void Where_places_do_not_count_a_car_moving_up_is_no_nudge()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);

        booth.Candidates(Order("A", "B", "C", "D", "Lily"), Name, Array.Empty<SessionRecord>(), 0.2, Now, placesCount: false);
        var after = booth.Candidates(Order("A", "B", "Lily", "C", "D"), Name, Array.Empty<SessionRecord>(), 0.2, Now.AddSeconds(1), placesCount: false);

        Assert.Empty(after);
    }

    [Fact]
    public void Where_places_do_not_count_there_is_no_lead_battle_or_never_beaten_card()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        var lost = new SessionRecord
        {
            SessionType = RaceSessionType.Race,
            StartedAtUtc = Now.AddDays(-7),
            Results = new() { new() { Position = 1, Transponder = "Jake" }, new() { Position = 2, Transponder = "Mia" } },
        };

        var candidates = booth.Candidates(Order("Mia", "Jake"), Name, new[] { lost }, 0.3, Now, placesCount: false);

        Assert.DoesNotContain(candidates, n => n.Kind is NudgeKind.LiveState or NudgeKind.FirstsAndHistory or NudgeKind.FarSide);
    }

    [Fact]
    public void Where_places_do_not_count_a_driver_nobody_named_is_still_nudged_with_no_place()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        booth.Heard("A is quick", new[] { ("A", "A"), ("Tom", "Tom") });

        var half = booth.Candidates(Order("A", "Tom"), Name, Array.Empty<SessionRecord>(), 0.5, Now, placesCount: false);

        var nudge = Assert.Single(half);
        Assert.Equal(NudgeKind.NeverNamed, nudge.Kind);
        Assert.Equal("TOM - not named yet", nudge.Card);
        Assert.DoesNotContain("2nd", nudge.Long);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void A_place_the_human_says_is_a_slip_only_where_places_count(bool placesCount, bool slip)
    {
        var booth = new BoothLive();
        booth.FollowRace(1);
        var onLap5 = new List<HeardCar> { new("t1", "Jake", 1, 5), new("t2", "Mia", 2, 5), new("t3", "Tom", 3, 5) };
        var onLap6 = new List<HeardCar> { new("t1", "Jake", 1, 6), new("t2", "Mia", 2, 6), new("t3", "Tom", 3, 6) };

        booth.HumanSaid("Tom into second", onLap5, finished: false, Now, placesCount);
        booth.CheckSlips(onLap6, Now.AddSeconds(6));

        var order = Order("t1", "t2", "t3");
        Assert.Equal(slip, booth.Candidates(order, Name, Array.Empty<SessionRecord>(), 0.1, Now).Any(n => n.Kind == NudgeKind.HumansSlip));
    }

    [Fact]
    public void A_race_still_gets_its_place_nudges()
    {
        var booth = new BoothLive();
        booth.FollowRace(1);

        booth.Candidates(Order("A", "B", "C", "D", "Lily"), Name, Array.Empty<SessionRecord>(), 0.2, Now);
        var after = booth.Candidates(Order("A", "B", "Lily", "C", "D"), Name, Array.Empty<SessionRecord>(), 0.2, Now.AddSeconds(1));

        Assert.Contains(after, n => n.Kind == NudgeKind.FarSide);
    }

    [Fact]
    public void The_window_asks_for_practice_and_the_qualifier_and_gives_no_gaps_where_places_do_not_count()
    {
        var source = AppSource("AnnouncerControl.Booth.cs");

        Assert.Contains("BoothRoles.PlacesCount(_race.IsPracticeMode, _race.StartType == RaceStartType.Qualifier)", source);
        Assert.Contains("placesCount && i > 0 && RaceGaps.Between", source);
        Assert.DoesNotContain("new BoothCar(s.TransponderId, i + 1,\n                    i > 0", source);
    }

    /// <summary>A file of the app's source, found from the repo root (the folder with check.cmd).</summary>
    private static string AppSource(string file)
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
