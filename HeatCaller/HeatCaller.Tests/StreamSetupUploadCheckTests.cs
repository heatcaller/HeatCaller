namespace HeatCaller.Tests;

/// <summary>
/// The auto speed check (29 Nov 2026, Asher: "Add the auto speed check";
/// plans/one-click-stream-plan.md NE3): the pure rules under UploadCheck -
/// how much is sent, what speed that makes, and when to measure at all. The
/// flows (Go live, Set up OBS, Measure) run in StreamSetupFlowTests.
/// </summary>
public class StreamSetupUploadCheckTests
{
    private static UploadCheck.Sample S(long bytes, double seconds) => new(bytes, TimeSpan.FromSeconds(seconds));

    /// <summary>A pretend line of <paramref name="mbps"/> up with a round trip of <paramref name="rttSeconds"/>.</summary>
    private static Func<long, CancellationToken, Task<TimeSpan?>> Line(double mbps, double rttSeconds, List<long>? sizes = null) =>
        (bytes, _) =>
        {
            sizes?.Add(bytes);
            return Task.FromResult<TimeSpan?>(TimeSpan.FromSeconds(rttSeconds + bytes * 8.0 / (mbps * 1_000_000)));
        };

    [Fact]
    public void One_send_is_bytes_over_time_in_megabits()
    {
        Assert.Equal(8.0, UploadCheck.Mbps(S(1_000_000, 1)), 3);
        Assert.Equal(0, UploadCheck.Mbps(S(1_000_000, 0)));
    }

    [Fact]
    public void Sends_start_small_double_while_quick_and_stop_at_the_budget()
    {
        Assert.Equal(UploadCheck.FirstBytes, UploadCheck.NextBytes([]));
        Assert.Equal(UploadCheck.FirstBytes * 2, UploadCheck.NextBytes([S(UploadCheck.FirstBytes, 0.2)]));

        // A slow send: the same size again, not bigger.
        Assert.Equal(UploadCheck.FirstBytes, UploadCheck.NextBytes([S(UploadCheck.FirstBytes, 2)]));

        // Never above the most.
        Assert.Equal(UploadCheck.MostBytes, UploadCheck.NextBytes([S(UploadCheck.MostBytes, 0.5)]));

        // Out of time.
        Assert.Equal(0, UploadCheck.NextBytes([S(1, 5), S(1, 3.1)]));
    }

    [Theory]
    [InlineData(2.0, 0.05)]
    [InlineData(10.0, 0.05)]
    [InlineData(40.0, 0.03)]
    [InlineData(200.0, 0.02)]
    public async Task A_measure_finds_the_line_within_a_fifth_and_never_runs_long(double mbps, double rtt)
    {
        var sizes = new List<long>();
        var found = await UploadCheck.MeasureAsync(Line(mbps, rtt, sizes), CancellationToken.None);

        Assert.NotNull(found);
        Assert.InRange(found!.Value, mbps * 0.8, mbps * 1.01);
        Assert.InRange(sizes.Count, 3, UploadCheck.MostSends);

        // The whole measure, from the sizes sent: about the budget, never far past it.
        var took = sizes.Sum(b => rtt + b * 8.0 / (mbps * 1_000_000));
        Assert.True(took < UploadCheck.Budget.TotalSeconds * 2.5, $"{took:0.0} s");
    }

    [Fact]
    public async Task A_line_that_stops_answering_gives_what_it_had_or_nothing()
    {
        var calls = 0;
        Task<TimeSpan?> FailsAtOnce(long bytes, CancellationToken token) => Task.FromResult<TimeSpan?>(null);
        Assert.Null(await UploadCheck.MeasureAsync(FailsAtOnce, CancellationToken.None));

        Task<TimeSpan?> FailsLater(long bytes, CancellationToken token) =>
            Task.FromResult<TimeSpan?>(++calls > 4 ? null : TimeSpan.FromSeconds(bytes * 8.0 / 10_000_000));
        Assert.Equal(10, await UploadCheck.MeasureAsync(FailsLater, CancellationToken.None) ?? 0, 0);
    }

    [Fact]
    public void The_first_send_is_never_counted_and_quick_ones_give_way_to_long_ones()
    {
        // Only the opening send: too little to go on.
        Assert.Null(UploadCheck.Estimate([S(256 * 1024, 0.5)]));

        // The opener (slow, it opened the connection) is left out.
        Assert.Equal(16, UploadCheck.Estimate([S(1_000_000, 4), S(2_000_000, 1), S(2_000_000, 1)]));

        // Two long sends: the quick one (mostly round trip) doesn't count.
        Assert.Equal(8, UploadCheck.Estimate([S(1, 1), S(100_000, 0.4), S(1_000_000, 1), S(1_000_000, 1)]));
    }

    [Fact]
    public void Measure_when_blank_or_measured_on_an_earlier_night_never_over_a_typed_speed_or_a_picked_quality()
    {
        var now = new DateTime(2026, 11, 29, 19, 0, 0, DateTimeKind.Utc);

        Assert.True(UploadCheck.Needed(null, 0, null, now));
        Assert.True(UploadCheck.Needed("", 6, now - TimeSpan.FromHours(9), now));
        Assert.False(UploadCheck.Needed("", 6, now - TimeSpan.FromHours(2), now));
        Assert.False(UploadCheck.Needed("", 6, null, now));
        Assert.False(UploadCheck.Needed("1080p30", 0, null, now));

        // A saved name HeatCaller doesn't know is no pick.
        Assert.True(UploadCheck.Needed("4k120", 0, null, now));
    }

    [Fact]
    public void What_it_says_after()
    {
        Assert.Equal("The upload speed couldn't be measured.", UploadCheck.Words(null, null));
        Assert.Equal("Upload measured at 12.5 Mbps: streaming at 1080p30.", UploadCheck.Words(12.5, StreamQuality.For(12.5, false)));
        Assert.Contains("a cable or a stronger Wi-Fi spot", UploadCheck.Words(2, StreamQuality.For(2, false)));
        Assert.StartsWith("https://speed.cloudflare.com/", UploadCheck.ProbeUrl);
    }

    [Fact]
    public void The_measure_time_is_remembered_with_the_settings()
    {
        Assert.Null(new AppSettings().StreamUploadMeasuredUtc);
    }
}
