namespace HeatCaller.Tests;

/// <summary>
/// YouTube ended tonight's broadcast while OBS kept sending (29 Nov 2026,
/// Asher: "it still says starting soon on the app and links"). YouTube's own
/// auto-stop ended it at 4:58 PM; HeatCaller, restarted after, let go of it
/// quietly, so the light stayed green, the page said LIVE, and phones got the
/// ended video from its start - the Starting soon card. And a laptop skipping
/// frames made Be right back the main button with "Viewers see it now".
/// </summary>
public class StreamYouTubeEndedTests
{
    private static readonly DateTime Ended = new(2026, 11, 29, 21, 58, 59, DateTimeKind.Utc);

    private static StreamChain.Input Live() => new()
    {
        NowUtc = Ended.AddMinutes(25),
        VideoOn = true,
        Obs = StreamChain.ObsState.Streaming,
        ObsHost = "localhost",
        ObsOnThisPc = true,
        ObsSetUp = true,
        WebServerRunning = true,
        SignedInToYouTube = true,
        OpenPieceSinceUtc = Ended,
        LinkCheck = StreamChain.VideoCheck.Playable,
    };

    [Fact]
    public void An_ended_broadcast_while_obs_sends_is_red_with_go_live()
    {
        var link = StreamChain.For(Live() with { YouTubeEndedUtc = Ended }).Single(s => s.Link == StreamChain.LinkId.YouTube);

        Assert.Equal(StreamChain.Light.Red, link.Light);
        Assert.Equal(StreamChain.Fix.GoLiveAgain, link.Fix);
        Assert.StartsWith("YouTube ended tonight's broadcast at ", link.Words);
        Assert.EndsWith("Press Go live to start a new one.", link.Words);
        Assert.Equal("Go live", StreamPageControl.FixWords(StreamChain.Fix.GoLiveAgain));

        // Not ended: the light is as before.
        Assert.NotEqual(StreamChain.Light.Red, StreamChain.For(Live()).Single(s => s.Link == StreamChain.LinkId.YouTube).Light);
    }

    [Theory]
    [InlineData(true, "", true)]
    [InlineData(true, "A_JSVfrQYyM", true)]
    [InlineData(true, "newVideo123", false)]
    [InlineData(false, "", false)]
    public void It_is_said_while_obs_sends_and_the_open_piece_has_no_new_video(bool obsStreaming, string openVideo, bool said) =>
        Assert.Equal(said, StreamWiring.EndedWhileStreaming(("A_JSVfrQYyM", Ended), obsStreaming, openVideo) is not null);

    [Fact]
    public void Nothing_ended_says_nothing() =>
        Assert.Null(StreamWiring.EndedWhileStreaming(null, true, "A_JSVfrQYyM"));

    [Fact]
    public void While_live_go_live_is_the_main_button_when_youtube_ended_the_broadcast()
    {
        var steps = new List<StreamPageLayout.FixStep> { new(StreamPageLayout.Row.YouTube, "ended", StreamChain.Fix.GoLiveAgain, false, null) };

        var main = StreamPageLayout.MainButtonFor(videoOn: true, live: true, beRightBackOn: false, steps, viewersSeeIt: true);

        Assert.Equal(new StreamPageLayout.MainButton("Go live", StreamPageLayout.MainAction.Fix, StreamChain.Fix.GoLiveAgain), main);
    }

    [Fact]
    public void A_laptop_skipping_frames_is_not_something_viewers_are_looking_at()
    {
        var struggling = new List<StreamPageLayout.FixStep> { new(StreamPageLayout.Row.CameraAndObs, "OBS skipped 10% of frames", StreamChain.Fix.LowerQuality, false, null) };

        Assert.False(StreamPageLayout.ViewersSeeIt(struggling, StreamChain.Picture.Moving, racing: true));
        Assert.Equal(StreamPageLayout.MainAction.Stop, StreamPageLayout.MainButtonFor(true, true, false, struggling, StreamPageLayout.ViewersSeeIt(struggling, StreamChain.Picture.Moving, racing: true)).Action);

        // A black or frozen picture while racing (bug hunt 26 #8), or the stream to YouTube in trouble, still is.
        Assert.True(StreamPageLayout.ViewersSeeIt(struggling, StreamChain.Picture.Black, racing: true));
        Assert.True(StreamPageLayout.ViewersSeeIt([new(StreamPageLayout.Row.Upload, "lost YouTube", StreamChain.Fix.None, false, null)], StreamChain.Picture.Moving, racing: true));
    }
}
