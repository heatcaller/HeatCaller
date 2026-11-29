namespace HeatCaller.Tests;

/// <summary>
/// Stream setup plan S3.4 (28 Nov 2026): the stream's quality from the
/// upload speed, capped at about 55% of it so the timing still gets out (N7).
/// </summary>
public class StreamSetupObsQualityTests
{
    [Theory]
    [InlineData(50, true, 1080, 60, 9000)]
    [InlineData(16.4, true, 1080, 60, 9000)]
    [InlineData(16, true, 1080, 30, 6000)]
    [InlineData(50, false, 1080, 30, 6000)]
    [InlineData(11, true, 1080, 30, 6000)]
    [InlineData(10.5, true, 720, 30, 3000)]
    [InlineData(5.5, false, 720, 30, 3000)]
    public void The_table(double uploadMbps, bool gpu, int height, int fps, int kbps)
    {
        var quality = StreamQuality.For(uploadMbps, gpu);

        Assert.Equal(height, quality.Height);
        Assert.Equal(fps, quality.Fps);
        Assert.Equal(kbps, quality.VideoKbps);
        Assert.Equal(2, quality.KeyframeSeconds);
        Assert.False(quality.TooSlow);
        Assert.True(quality.VideoKbps <= uploadMbps * 1000 * 0.55);
    }

    [Theory]
    [InlineData(4, 2200)]
    [InlineData(2, 1500)]
    [InlineData(0, 1500)]
    [InlineData(double.NaN, 1500)]
    public void A_slow_upload_says_so_and_still_gets_720p(double uploadMbps, int kbps)
    {
        var quality = StreamQuality.For(uploadMbps, gpuEncoderAvailable: true);

        Assert.True(quality.TooSlow);
        Assert.Equal(720, quality.Height);
        Assert.Equal(kbps, quality.VideoKbps);
        Assert.Contains("too slow", quality.Words);
    }

    [Fact]
    public void It_says_the_upload_needed_and_the_data_an_hour()
    {
        var best = StreamQuality.For(20, true);

        Assert.Equal(16.4, StreamQuality.UploadNeededMbps(best));
        Assert.Equal("1080p60", best.Name);
        Assert.Equal(4.1, best.GigabytesPerHour);
        Assert.Equal("1080p60 at 9000 Kbps (about 4.1 GB an hour).", best.Words);
        Assert.Equal(1.4, StreamQuality.For(6, false).GigabytesPerHour);
    }
}
