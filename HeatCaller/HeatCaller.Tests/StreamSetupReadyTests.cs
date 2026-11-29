namespace HeatCaller.Tests;

/// <summary>
/// Ready to race's stream line (28 Nov 2026, stream setup plan S1.4, look-back
/// L9): left off with race video off, a reminder to test the stream until
/// Test the stream passes, the worst light's words when one is red or amber.
/// </summary>
public class StreamSetupReadyTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 23, 0, 0, DateTimeKind.Utc);

    private static ReadyFacts Facts(string? streamProblem, DateTime? tested) =>
        new(null, false, null, null, null, false, null, Array.Empty<string>(), null, Now, streamProblem, tested);

    private static CloseNightChecklist.Item? StreamLine(ReadyFacts facts) =>
        ReadyChecklist.Build(facts, Now, null, new HashSet<string>()).SingleOrDefault(i => i.Key == "stream");

    [Fact]
    public void With_race_video_off_there_is_no_stream_line() => Assert.Null(StreamLine(Facts(null, null)));

    [Fact]
    public void Untested_says_test_the_stream()
    {
        var line = StreamLine(Facts(string.Empty, null))!;
        Assert.False(line.Done);
        Assert.Equal("test the stream (Stream page)", line.Words);
        Assert.Equal(CloseNightKind.Stream, line.Kind);
        Assert.Equal("Stream", CloseNightForm.GoCaption(CloseNightKind.Stream));
    }

    [Fact]
    public void Tested_with_every_light_working_is_done()
    {
        var line = StreamLine(Facts(string.Empty, Now.AddMinutes(-20)))!;
        Assert.True(line.Done);
        Assert.StartsWith("The stream was tested at ", line.Words);
    }

    [Fact]
    public void The_next_up_bar_says_all_good_or_the_worst_link()
    {
        Assert.Equal(("All good", StreamChain.Light.Green),
            MainForm.StreamBarWords(new StreamChain.Status(StreamChain.LinkId.Phones, "Drivers' phones", StreamChain.Light.Green, "Watch live is showing")));
        Assert.Equal(("YouTube: Paste tonight's YouTube link so drivers can watch live.", StreamChain.Light.Amber),
            MainForm.StreamBarWords(new StreamChain.Status(StreamChain.LinkId.YouTube, "YouTube", StreamChain.Light.Amber, "Paste tonight's YouTube link so drivers can watch live.")));
        Assert.Equal(StreamChain.Light.Off,
            MainForm.StreamBarWords(new StreamChain.Status(StreamChain.LinkId.CameraAndObs, "Camera and OBS", StreamChain.Light.Off, "Race video is off.")).Light);
    }

    [Fact]
    public void A_red_light_is_said_even_after_a_test()
    {
        var line = StreamLine(Facts("Camera and OBS: OBS refused the password.", Now.AddMinutes(-20)))!;
        Assert.False(line.Done);
        Assert.Equal("stream: Camera and OBS: OBS refused the password.", line.Words);
    }
}
