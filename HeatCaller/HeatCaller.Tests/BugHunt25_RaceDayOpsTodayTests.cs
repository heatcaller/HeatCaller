namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 #26, the race-day manager's Today answer through the relay:
/// the post-the-heats step still sent an unnamed driver's whole transponder
/// in its papers sentence ("1 driver's papers aren't in order: 7654321
/// (Waiver missing)."). Hunt 24 swapped the not-heard list in the same step,
/// and only when there was one; with every car heard the step went out as the
/// desk wrote it.
/// </summary>
public sealed class BugHunt25_RaceDayOpsTodayTests : IDisposable
{
    private readonly TempAppData _data = new();

    public void Dispose() => _data.Dispose();

    private const string Start = "Posting prints the heat sheets and the marshal list for the board. First up: Q1 Heat 1.";

    private static ProfileStore Profiles()
    {
        var profiles = ProfileStore.Load();
        Assert.True(profiles.TryAdd(new DriverProfile { Transponder = "7654321" }, out _));
        Assert.True(profiles.TryAdd(new DriverProfile { Transponder = "1122334" }, out _));
        Assert.True(profiles.TryAdd(new DriverProfile { Transponder = "4440001", DriverName = "Bea" }, out _));
        return profiles;
    }

    private static ProgramStep PostHeats(string detail) =>
        new(ProgramStage.PostHeats, "Tonight's heats are built - post them next.", detail, ProgramCaptions.PostHeats);

    private static IReadOnlyList<string> Missing { get; } = new[] { "Waiver missing" };

    [Fact]
    public void BugHunt25_26_the_papers_sentence_through_the_relay_shows_only_the_end_of_an_unnamed_drivers_transponder()
    {
        var papers = DeskPapers.PostingWords(new[] { ("7654321", Missing) });
        Assert.Equal("1 driver's papers aren't in order: 7654321 (Waiver missing).", papers);

        // Every car heard, so there is no not-heard list - the case that went out untouched.
        var step = PostHeats($"{Start} {papers} Racing done about 9:40 PM.");

        var relay = RaceDayService.StepForPhone(step, RaceDayChannel.Relay, Profiles(), Array.Empty<LateArrivals.Arrival>(), Array.Empty<string>());

        Assert.DoesNotContain("7654321", relay.Detail);
        Assert.Equal($"{Start} 1 driver's papers aren't in order: ...321 (Waiver missing). Racing done about 9:40 PM.", relay.Detail);
        Assert.Equal(step.Headline, relay.Headline);
        Assert.Equal(ProgramStage.PostHeats, relay.Stage);
    }

    [Fact]
    public void BugHunt25_26_every_unnamed_driver_in_the_list_is_masked_and_names_are_kept()
    {
        var papers = DeskPapers.PostingWords(new[] { ("1122334", Missing), ("Bea", Missing), ("7654321", Missing) });
        var step = PostHeats($"{Start} {papers}");

        var relay = RaceDayService.StepForPhone(step, RaceDayChannel.Relay, Profiles(), Array.Empty<LateArrivals.Arrival>(), Array.Empty<string>());

        Assert.Equal($"{Start} 3 drivers' papers aren't in order: ...334 (Waiver missing), Bea (Waiver missing) and ...321 (Waiver missing).",
            relay.Detail);
    }

    [Fact]
    public void BugHunt25_26_a_driver_whose_name_is_only_the_transponder_again_is_masked_too()
    {
        var profiles = Profiles();
        Assert.True(profiles.TryAdd(new DriverProfile { Transponder = "9988776", DriverName = "9988776" }, out _));
        var step = PostHeats($"{Start} {DeskPapers.PostingWords(new[] { ("9988776", Missing) })}");

        var relay = RaceDayService.StepForPhone(step, RaceDayChannel.Relay, profiles, Array.Empty<LateArrivals.Arrival>(), Array.Empty<string>());

        Assert.Equal($"{Start} 1 driver's papers aren't in order: ...776 (Waiver missing).", relay.Detail);
    }

    [Fact]
    public void BugHunt25_26_the_not_heard_list_and_the_papers_sentence_are_both_swapped()
    {
        var profiles = Profiles();
        var notHeard = new[] { "4440001", "7654321" };
        var deskNotHeard = HeatPosting.NotHeardWords(new[] { "Bea", "7654321" });
        var papers = DeskPapers.PostingWords(new[] { ("7654321", Missing) });
        var step = PostHeats($"{Start} {deskNotHeard} {papers}");

        var relay = RaceDayService.StepForPhone(step, RaceDayChannel.Relay, profiles, Array.Empty<LateArrivals.Arrival>(), notHeard);

        Assert.DoesNotContain("7654321", relay.Detail);
        Assert.Contains("Bea and ...321", relay.Detail);
        Assert.EndsWith("1 driver's papers aren't in order: ...321 (Waiver missing).", relay.Detail);
    }

    [Fact]
    public void BugHunt25_26_on_the_wifi_and_with_everyone_named_the_step_is_left_as_the_desk_wrote_it()
    {
        var profiles = Profiles();
        var unnamed = PostHeats($"{Start} {DeskPapers.PostingWords(new[] { ("7654321", Missing) })}");
        Assert.Same(unnamed, RaceDayService.StepForPhone(unnamed, RaceDayChannel.WiFi, profiles, Array.Empty<LateArrivals.Arrival>(), Array.Empty<string>()));

        var named = PostHeats($"{Start} {DeskPapers.PostingWords(new[] { ("Bea", Missing) })}");
        Assert.Same(named, RaceDayService.StepForPhone(named, RaceDayChannel.Relay, profiles, Array.Empty<LateArrivals.Arrival>(), Array.Empty<string>()));

        var noPapers = PostHeats(Start);
        Assert.Same(noPapers, RaceDayService.StepForPhone(noPapers, RaceDayChannel.Relay, profiles, Array.Empty<LateArrivals.Arrival>(), Array.Empty<string>()));
    }

    [Fact]
    public void BugHunt25_26_a_transponder_written_some_other_way_cuts_the_list_and_keeps_the_count()
    {
        // Not how the desk writes it today - but a number must not go out because the wording moved.
        var step = PostHeats($"{Start} 1 driver's papers aren't in order: car 7654321 - Waiver missing.");

        var relay = RaceDayService.StepForPhone(step, RaceDayChannel.Relay, Profiles(), Array.Empty<LateArrivals.Arrival>(), Array.Empty<string>());

        Assert.Equal($"{Start} 1 driver's papers aren't in order.", relay.Detail);
    }
}
