namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 (29 Nov 2026), #42: when the OBS link dropped mid-stream (OBS
/// crashed, its PC was switched off, the Wi-Fi went), the status still said
/// OBS was streaming and recording. Measure answered "OBS is streaming, so
/// measuring now would take the upload from the stream", and Go live with OBS
/// on another PC said "OBS is already streaming."
/// </summary>
public sealed class BugHunt25_ObsLinkTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    [Fact]
    public void BugHunt25_42_A_dropped_link_no_longer_says_obs_is_streaming_or_recording()
    {
        var heard = new DateTime(2026, 11, 29, 20, 0, 0, DateTimeKind.Utc);
        var streaming = ObsStatus.Off with
        {
            Connected = true,
            Streaming = true,
            Reconnecting = true,
            Recording = true,
            Congestion = 0.4,
            Bytes = 123456,
            Duration = TimeSpan.FromMinutes(90),
            ObsVersion = "33.0.3",
            LastRecordPath = @"D:\Videos\night.mkv",
            HeardUtc = heard,
        };

        var gone = streaming.LinkGone();

        Assert.False(gone.Connected);
        Assert.False(gone.Streaming);
        Assert.False(gone.Reconnecting);
        Assert.False(gone.Recording);
        Assert.Equal(0, gone.Congestion);

        // What OBS last said it had done is kept.
        Assert.Equal(123456, gone.Bytes);
        Assert.Equal(TimeSpan.FromMinutes(90), gone.Duration);
        Assert.Equal("33.0.3", gone.ObsVersion);
        Assert.Equal(@"D:\Videos\night.mkv", gone.LastRecordPath);
        Assert.Equal(heard, gone.HeardUtc);
    }

    [Fact]
    public async Task BugHunt25_42_Obs_going_away_mid_stream_leaves_a_status_that_is_not_streaming()
    {
        var fake = new FakeObs();
        var tonight = new StreamTonight();
        using var link = TestLinks.Make(TestLinks.Settings(fake.Port), tonight);

        try
        {
            link.Start();
            Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);
            await fake.StreamStateAsync(true);
            Assert.True(await TestLinks.Within(Wait, () => link.Status.Streaming && tonight.Live), link.State);
        }
        finally
        {
            // OBS is gone, with no stop said first.
            fake.Dispose();
        }

        Assert.True(await TestLinks.Within(Wait, () => !link.Status.Connected), link.State);
        Assert.False(link.Status.Streaming);
        Assert.False(link.Status.Recording);

        // The piece is left for OBS coming back, Stop, or YouTube's word to end (#17).
        Assert.True(tonight.Live);
    }
}
