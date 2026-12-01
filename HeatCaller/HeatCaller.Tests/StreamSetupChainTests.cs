namespace HeatCaller.Tests;

/// <summary>
/// The stream chain (28 Nov 2026, stream setup plan S1.2): one light and one
/// sentence per link, for every failure seen on 16 and 28 Nov 2026 and the
/// healthy chain.
/// </summary>
public class StreamSetupChainTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 20, 40, 0, DateTimeKind.Utc);

    /// <summary>A healthy streaming night on one laptop, every link green.</summary>
    private static StreamChain.Input Healthy => new()
    {
        NowUtc = Now,
        VideoOn = true,
        Obs = StreamChain.ObsState.Streaming,
        ObsHost = "localhost",
        ObsOnThisPc = true,
        ObsVersion = "33.0.3",
        ObsSetUp = true,
        CameraName = "Elgato Facecam 4K",
        Picture = StreamChain.Picture.Moving,
        WebServerRunning = true,
        StreamMixOn = true,
        BitrateKbps = 9000,
        LinkCheck = StreamChain.VideoCheck.Playable,
        OpenPieceSinceUtc = Now.AddMinutes(-20),
        OpenPieceVideoId = "z1VDKrXxHw8",
        Racing = true,
        PublishingOn = true,
        RelayLiveVideo = "z1VDKrXxHw8",
        RelayAskedUtc = Now.AddSeconds(-20),
    };

    private static StreamChain.Status Link(StreamChain.Input i, StreamChain.LinkId id) =>
        StreamChain.For(i).Single(s => s.Link == id);

    [Fact]
    public void A_healthy_night_is_green_all_the_way_down()
    {
        var chain = StreamChain.For(Healthy);
        Assert.Equal(6, chain.Count);
        Assert.All(chain, s => Assert.Equal(StreamChain.Light.Green, s.Light));
        Assert.Equal(["Camera and OBS", "Sound", "OBS to YouTube", "YouTube", "HeatCaller", "Drivers' phones"], chain.Select(s => s.Name));
        Assert.Contains("Watch live is showing", Link(Healthy, StreamChain.LinkId.Phones).Words);
        Assert.Contains("OBS 33.0.3 on this laptop", Link(Healthy, StreamChain.LinkId.CameraAndObs).Words);
    }

    [Fact]
    public void Video_off_is_every_light_off_never_a_problem()
    {
        var chain = StreamChain.For(Healthy with { VideoOn = false });
        Assert.All(chain, s => Assert.Equal(StreamChain.Light.Off, s.Light));
    }

    [Fact]
    public void The_16_Nov_wrong_password_is_red_with_where_to_copy_it_again()
    {
        var s = Link(Healthy with { Obs = StreamChain.ObsState.PasswordRefused }, StreamChain.LinkId.CameraAndObs);
        Assert.Equal(StreamChain.Light.Red, s.Light);
        Assert.Contains("Show Connect Info", s.Words);
        Assert.Equal(StreamChain.Fix.CopyObsPasswordAgain, s.Fix);
    }

    [Fact]
    public void The_16_Nov_port_4450_says_the_port_and_offers_4455()
    {
        var s = Link(Healthy with { Obs = StreamChain.ObsState.NotAnswering, ObsHost = "192.168.1.142", ObsPort = 4450, ObsOnThisPc = false },
            StreamChain.LinkId.CameraAndObs);
        Assert.Equal(StreamChain.Light.Red, s.Light);
        Assert.Contains("192.168.1.142:4450", s.Words);
        Assert.Contains("OBS normally uses 4455", s.Words);
        Assert.Equal(StreamChain.Fix.TryPort4455, s.Fix);
    }

    [Fact]
    public void A_public_network_is_named_when_the_other_pc_does_not_answer()
    {
        var s = Link(Healthy with { Obs = StreamChain.ObsState.NotAnswering, ObsHost = "192.168.1.40", ObsOnThisPc = false, NetworkIsPublic = true },
            StreamChain.LinkId.CameraAndObs);
        Assert.Contains("Public", s.Words);
    }

    [Fact]
    public void Refused_and_no_route_are_said_differently()
    {
        var refused = Link(Healthy with { Obs = StreamChain.ObsState.Refused, ObsHost = "192.168.1.40", ObsOnThisPc = false }, StreamChain.LinkId.CameraAndObs);
        var noRoute = Link(Healthy with { Obs = StreamChain.ObsState.NoRoute, ObsHost = "192.168.1.40", ObsOnThisPc = false }, StreamChain.LinkId.CameraAndObs);
        Assert.Contains("WebSocket server is off", refused.Words);
        Assert.Contains("can't reach", noRoute.Words);
        Assert.NotEqual(refused.Words, noRoute.Words);
    }

    [Fact]
    public void The_16_Nov_no_data_is_spotted_as_obs_on_its_own_youtube_account()
    {
        var s = Link(Healthy with { ObsOnOwnYouTubeAccount = true }, StreamChain.LinkId.ObsToYouTube);
        Assert.Equal(StreamChain.Light.Amber, s.Light);
        Assert.Contains("own broadcast", s.Words);
        Assert.Equal(StreamChain.Fix.UseClubStreamKey, s.Fix);
    }

    [Fact]
    public void The_16_Nov_refused_video_says_unlisted_embedding_and_feature_eligibility()
    {
        var s = Link(Healthy with { LinkCheck = StreamChain.VideoCheck.Refused }, StreamChain.LinkId.YouTube);
        Assert.Equal(StreamChain.Light.Red, s.Light);
        Assert.Contains("Allow embedding", s.Words);
        Assert.Contains("Feature eligibility", s.Words);
    }

    [Fact]
    public void The_28_Nov_afternoon_no_link_turns_amber_after_two_minutes()
    {
        var justStarted = Healthy with { OpenPieceVideoId = string.Empty, OpenPieceSinceUtc = Now.AddSeconds(-30), LinkCheck = StreamChain.VideoCheck.NotAsked };
        var twoMinutes = justStarted with { OpenPieceSinceUtc = Now.AddMinutes(-2) };

        Assert.Equal("Waiting for tonight's YouTube link.", Link(justStarted, StreamChain.LinkId.YouTube).Words);
        var s = Link(twoMinutes, StreamChain.LinkId.YouTube);
        Assert.Equal(StreamChain.Light.Amber, s.Light);
        Assert.Equal("Paste tonight's YouTube link so drivers can watch live.", s.Words);
        Assert.Equal(StreamChain.Fix.PasteLink, s.Fix);
    }

    [Fact]
    public void A_frozen_or_black_camera_is_red_while_live_racing_or_not()
    {
        Assert.Equal(StreamChain.Light.Red, Link(Healthy with { Picture = StreamChain.Picture.Frozen }, StreamChain.LinkId.CameraAndObs).Light);
        Assert.Equal(StreamChain.Light.Red, Link(Healthy with { Picture = StreamChain.Picture.Black }, StreamChain.LinkId.CameraAndObs).Light);
        // 30 Nov 2026 (the pulled cord on Starting soon): live between races is red too; before going live, amber.
        Assert.Equal(StreamChain.Light.Red, Link(Healthy with { Picture = StreamChain.Picture.Frozen, Racing = false }, StreamChain.LinkId.CameraAndObs).Light);
        Assert.Equal(StreamChain.Light.Amber, Link(Healthy with { Picture = StreamChain.Picture.Black, Racing = false, Obs = StreamChain.ObsState.Connected, OpenPieceSinceUtc = null }, StreamChain.LinkId.CameraAndObs).Light);
    }

    [Fact]
    public void The_web_server_off_means_no_graphics()
    {
        var s = Link(Healthy with { WebServerRunning = false }, StreamChain.LinkId.CameraAndObs);
        Assert.Equal(StreamChain.Light.Red, s.Light);
        Assert.Equal(StreamChain.Fix.StartWebServer, s.Fix);
    }

    [Fact]
    public void A_struggling_laptop_is_amber_on_the_same_pc_only()
    {
        Assert.Equal(StreamChain.Light.Amber, Link(Healthy with { SkippedFramesPercent = 4 }, StreamChain.LinkId.CameraAndObs).Light);
        Assert.Equal(StreamChain.Light.Green, Link(Healthy with { SkippedFramesPercent = 4, ObsOnThisPc = false, ObsHost = "192.168.1.40" }, StreamChain.LinkId.CameraAndObs).Light);
    }

    [Fact]
    public void Desktop_audio_on_the_same_pc_is_amber_and_unsafe_songs_are_counted()
    {
        Assert.Equal(StreamChain.Light.Amber, Link(Healthy with { ObsTakesDesktopAudio = true }, StreamChain.LinkId.Sound).Light);
        Assert.Contains("4 songs won't go on the stream", Link(Healthy with { UnsafeSongs = 4 }, StreamChain.LinkId.Sound).Words);
        Assert.Equal(StreamChain.Light.Red, Link(Healthy with { SilentSeconds = 35 }, StreamChain.LinkId.Sound).Light);
    }

    [Fact]
    public void Congestion_and_reconnecting_and_a_full_uplink()
    {
        Assert.Equal(StreamChain.Light.Red, Link(Healthy with { ObsReconnecting = true }, StreamChain.LinkId.ObsToYouTube).Light);
        Assert.Equal(StreamChain.Light.Amber, Link(Healthy with { Congestion = 0.7 }, StreamChain.LinkId.ObsToYouTube).Light);
        Assert.Equal(StreamChain.Light.Amber, Link(Healthy with { RelayPostSeconds = 4 }, StreamChain.LinkId.HeatCaller).Light);
    }

    [Fact]
    public void Tier_two_health_and_quota()
    {
        Assert.Equal(StreamChain.Light.Red, Link(Healthy with { SignedInToYouTube = true, StreamHealth = "noData" }, StreamChain.LinkId.YouTube).Light);
        var quota = Link(Healthy with { SignedInToYouTube = true, QuotaGone = true }, StreamChain.LinkId.YouTube);
        Assert.Equal(StreamChain.Light.Amber, quota.Light);
        // Bug hunt 29 #P6: Healthy has tonight's link in, so there is nothing to paste - this pinned Paste the link, which was wrong.
        Assert.Equal(StreamChain.Fix.None, quota.Fix);
        Assert.Equal(StreamChain.Fix.PasteLink, Link(Healthy with { SignedInToYouTube = true, QuotaGone = true, OpenPieceVideoId = string.Empty }, StreamChain.LinkId.YouTube).Fix);
        Assert.Contains("YouTube's own start",
            Link(Healthy with { SignedInToYouTube = true, BroadcastState = "live" }, StreamChain.LinkId.HeatCaller).Words);
    }

    [Fact]
    public void Publishing_off_and_phones_not_seeing_it_yet()
    {
        Assert.Equal(StreamChain.Light.Red, Link(Healthy with { PublishingOn = false }, StreamChain.LinkId.Phones).Light);
        var notYet = Link(Healthy with { RelayLiveVideo = string.Empty }, StreamChain.LinkId.Phones);
        Assert.Equal(StreamChain.Light.Amber, notYet.Light);
        Assert.Contains("within a minute", notYet.Words);
    }

    [Fact]
    public void The_worst_light_leads_and_off_counts_as_nothing()
    {
        var chain = StreamChain.For(Healthy with { PublishingOn = false, Congestion = 0.7 });
        Assert.Equal(StreamChain.LinkId.Phones, StreamChain.Worst(chain).Link);

        var allOff = StreamChain.For(Healthy with { VideoOn = false });
        Assert.Equal(StreamChain.Light.Off, StreamChain.Worst(allOff).Light);
    }
}
