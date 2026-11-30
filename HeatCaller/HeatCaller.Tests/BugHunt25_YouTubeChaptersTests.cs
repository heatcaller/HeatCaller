namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 (29 Nov 2026) #20: the chapters written a second time (a
/// second Stop) were doubled on any stream over an hour, because the block
/// HeatCaller wrote before was only found by a line starting "0:00 " and an
/// over-the-hour list opens "0:00:00 Starting soon". YouTube then showed no
/// chapters at all.
/// </summary>
public sealed class BugHunt25_YouTubeChaptersTests
{
    private static readonly DateTime Start = new(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc);

    private static ChapterRace Race(string title, int secondsIn) => new(title, Start.AddSeconds(secondsIn));

    /// <summary>A night whose last race is past the hour, as Lines stamps it.</summary>
    private static string LongNight(string? resultsLink) => YouTubeChapters.Block(
        new[] { Race("Heat 1", 300), Race("Heat 2", 1800), Race("A Main", 4000) }, Start, TimeSpan.Zero, resultsLink);

    [Fact]
    public void A_night_past_the_hour_is_stamped_with_hours_on_every_line()
    {
        // What makes the bug: the first line is not "0:00 ...".
        Assert.StartsWith("0:00:00 Starting soon\n0:05:00 Heat 1\n", LongNight(null));
    }

    [Fact]
    public void Writing_an_over_the_hour_list_twice_does_not_double_it()
    {
        var block = LongNight("https://x.test/r");
        var once = YouTubeChapters.MergeInto("Thanks for watching Upstate Mini Z!", block);
        var twice = YouTubeChapters.MergeInto(once, block);

        Assert.Equal("Thanks for watching Upstate Mini Z!\n\n" + block, once);
        Assert.Equal(once, twice);
        Assert.Single(twice.Split('\n'), l => l.StartsWith("0:00:00 ", StringComparison.Ordinal));
    }

    [Fact]
    public void Nor_with_no_results_link_and_nothing_of_the_clubs_above()
    {
        var block = LongNight(null);
        var once = YouTubeChapters.MergeInto(null, block);
        var twice = YouTubeChapters.MergeInto(once, block);

        Assert.Equal(block, once);
        Assert.Equal(once, twice);
    }

    [Fact]
    public void A_short_list_written_before_is_replaced_by_the_long_one_the_night_grew_into()
    {
        var early = "0:00 Starting soon\n5:00 Heat 1\n30:00 Heat 2\n\nRace results: https://x.test/r";
        var late = LongNight("https://x.test/r");

        var first = YouTubeChapters.MergeInto("Our words.", early);
        var second = YouTubeChapters.MergeInto(first, late);
        var third = YouTubeChapters.MergeInto(second, late);

        Assert.Equal("Our words.\n\n" + late, second);
        Assert.Equal(second, third);
    }
}
