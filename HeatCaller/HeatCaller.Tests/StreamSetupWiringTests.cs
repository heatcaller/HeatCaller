namespace HeatCaller.Tests;

/// <summary>
/// The Stream page's rules (28 Nov 2026, stream setup plan S2-S11):
/// StreamWiring, which the page's cards press their buttons through.
/// </summary>
public class StreamSetupWiringTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 20, 0, 0, DateTimeKind.Utc);

    // ---- S2.2: OBS's connect info ----

    [Theory]
    [InlineData("obsws://192.168.1.40:4455/s3cretPass", "192.168.1.40", 4455, "s3cretPass")]
    [InlineData("  obsws://obs-pc:4460  ", "obs-pc", 4460, "")]
    [InlineData("obsws://[fe80::1]:4455/pw", "fe80::1", 4455, "pw")]
    [InlineData("Server IP: 192.168.1.40\nServer Port: 4455\nServer Password: abcDEF123", "192.168.1.40", 4455, "abcDEF123")]
    [InlineData("Server IP: 10.0.0.5\r\nServer Password: pw", "10.0.0.5", 4455, "pw")]
    [InlineData("192.168.1.40\n4455\nabcDEF123", "192.168.1.40", 4455, "abcDEF123")]
    [InlineData("obs-pc:4455", "obs-pc", 4455, "")]
    [InlineData("192.168.1.40", "192.168.1.40", 4455, "")]
    public void Connect_info_is_read_from_what_OBS_shows(string pasted, string host, int port, string password)
    {
        var info = StreamWiring.ParseConnectInfo(pasted);
        Assert.NotNull(info);
        Assert.Equal(host, info!.Host);
        Assert.Equal(port, info.Port);
        Assert.Equal(password, info.Password);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("obsws://192.168.1.40:99999/pw")]
    [InlineData("Server IP: 192.168.1.40\nServer Port: forty")]
    [InlineData("not an address at all")]
    public void Connect_info_that_isnt_is_refused(string pasted) =>
        Assert.Null(StreamWiring.ParseConnectInfo(pasted));

    [Fact]
    public void The_three_fields_fill_in_the_usual_port()
    {
        Assert.Equal(new StreamWiring.ConnectInfo("192.168.1.40", 4455, "pw"), StreamWiring.FromFields(" 192.168.1.40 ", "", " pw "));
        Assert.Null(StreamWiring.FromFields("", "4455", "pw"));
        Assert.Null(StreamWiring.FromFields("192.168.1.40", "0", "pw"));
    }

    // ---- S1 tiles / S3.6: OBS between snapshots ----

    [Fact]
    public void Upload_is_worked_out_between_two_answers()
    {
        // 9,000 kbps for 15 s of OBS's stream time is 16,875,000 bytes.
        var at = TimeSpan.FromMinutes(10);
        Assert.Equal(9000, StreamWiring.KbpsBetween(1_000_000, at, 17_875_000, at + TimeSpan.FromSeconds(15)));
        Assert.Null(StreamWiring.KbpsBetween(1_000_000, at, 2_000_000, at));
        Assert.Null(StreamWiring.KbpsBetween(5_000_000, at, 100, at + TimeSpan.FromSeconds(15)));
        Assert.Null(StreamWiring.KbpsBetween(0, null, 100, at));
    }

    // ---- S5.2, decision 3: Go live and the key ----

    [Theory]
    [InlineData(true, false, false, false, "Go")]
    [InlineData(false, true, true, false, "Go")]
    [InlineData(false, true, false, false, "PushKey")]
    [InlineData(false, false, false, false, "ShowKeyAndWait")]
    [InlineData(false, false, false, true, "Go")]
    public void Go_live_never_starts_a_second_pcs_OBS_before_it_has_the_key(bool streaming, bool here, bool keyInObs, bool shown, string expected) =>
        Assert.Equal(expected, StreamWiring.GoLiveObsStepFor(streaming, here, keyInObs, shown).ToString());

    [Fact]
    public void The_key_isnt_sent_again_when_OBS_already_has_it()
    {
        const string server = "rtmps://a.rtmps.youtube.com:443/live2";
        Assert.True(StreamWiring.KeyAlreadyInObs(new ObsServiceSummary("rtmp_custom", "", server + "/", true, "7k2q"), server, "abcd-efgh-7k2q"));
        Assert.False(StreamWiring.KeyAlreadyInObs(new ObsServiceSummary("rtmp_custom", "", server, true, "0000"), server, "abcd-efgh-7k2q"));
        Assert.False(StreamWiring.KeyAlreadyInObs(new ObsServiceSummary("rtmp_common", "YouTube - RTMPS", "auto", true, "7k2q"), server, "abcd-efgh-7k2q"));
        Assert.False(StreamWiring.KeyAlreadyInObs(new ObsServiceSummary("rtmp_custom", "", server, true, ""), server, "abcd-efgh-7k2q"));
        Assert.False(StreamWiring.KeyAlreadyInObs(null, server, "abcd-efgh-7k2q"));
    }

    [Fact]
    public void Skipped_frames_count_since_the_last_answer_not_since_OBS_started()
    {
        // A bad patch early on: 600 of 3,000 skipped.
        var early = new ObsStats(10, 0, 3000, 600, 3000, 1000, Now);
        // Since then, none of 1,800 more.
        var later = new ObsStats(10, 0, 4800, 600, 4800, 1000, Now.AddSeconds(30));

        Assert.Equal(20, StreamWiring.SkippedPercentBetween(null, early), 3);
        Assert.Equal(0, StreamWiring.SkippedPercentBetween(early, later), 3);

        // OBS restarted: the counts went back, so the new ones stand alone.
        var restarted = new ObsStats(10, 0, 100, 5, 100, 1000, Now.AddSeconds(60));
        Assert.Equal(5, StreamWiring.SkippedPercentBetween(later, restarted), 3);
    }

    [Theory]
    [InlineData("connected", ObsProblem.None, StreamChain.ObsState.Connected)]
    [InlineData("streaming", ObsProblem.None, StreamChain.ObsState.Streaming)]
    [InlineData("OBS refused", ObsProblem.PasswordRefused, StreamChain.ObsState.PasswordRefused)]
    [InlineData("nothing", ObsProblem.NothingAnswering, StreamChain.ObsState.NotAnswering)]
    [InlineData("x", ObsProblem.ConnectionRefused, StreamChain.ObsState.Refused)]
    [InlineData("x", ObsProblem.NoRoute, StreamChain.ObsState.NoRoute)]
    [InlineData("x", ObsProblem.TooOld, StreamChain.ObsState.TooOld)]
    [InlineData("x", ObsProblem.StoppedAnswering, StreamChain.ObsState.NotAnswering)]
    [InlineData("connecting", ObsProblem.ClosedByObs, StreamChain.ObsState.Connecting)]
    [InlineData("off", ObsProblem.None, StreamChain.ObsState.Off)]
    public void The_OBS_link_problem_picks_the_light(string state, ObsProblem problem, StreamChain.ObsState expected) =>
        Assert.Equal(expected, StreamWiring.ObsStateFor(state, problem));

    // ---- S3.4: quality ----

    [Fact]
    public void Lower_the_quality_steps_down_the_ladder_to_the_floor()
    {
        var q = StreamWiring.Ladder[0];
        var names = new List<string>();

        while (StreamWiring.LowerThan(q) is { } lower)
        {
            names.Add(StreamWiring.QualityKey(lower));
            q = lower;
        }

        Assert.Equal(new[] { "1080p30", "720p30", "720p30 1500" }, names);
        Assert.Equal("720p30", StreamWiring.LowerThan(null)!.Name);
    }

    [Fact]
    public void A_picked_quality_wins_over_the_upload_speed()
    {
        Assert.Equal("720p30", StreamWiring.QualityFor("720p30", 50, gpuEncoder: true)!.Name);
        Assert.Equal("1080p30", StreamWiring.QualityFor("", 12, gpuEncoder: false)!.Name);
        Assert.Equal("1080p30", StreamWiring.QualityFor("nonsense", 12, gpuEncoder: false)!.Name);
        Assert.Null(StreamWiring.QualityFor("", 0, gpuEncoder: false));
    }

    [Fact]
    public void Free_disk_says_how_long_a_recording_lasts()
    {
        var q = StreamWiring.Ladder[1]; // about 2.8 GB an hour
        Assert.Equal(string.Empty, StreamWiring.FreeDiskWords(null, q));
        Assert.StartsWith("OBS's disk has 100 GB free: about 35 hours", StreamWiring.FreeDiskWords(100 * 1024, q));
        Assert.EndsWith("That may not last the night.", StreamWiring.FreeDiskWords(5 * 1024, q));
        Assert.Equal("OBS's disk has 100 GB free.", StreamWiring.FreeDiskWords(100 * 1024, null));
    }

    // ---- S3.3 ----

    [Fact]
    public void The_overlay_follows_the_laptop_but_keeps_its_page()
    {
        Assert.Equal("http://192.168.0.20:8080/overlay/results",
            StreamWiring.FollowedOverlayUrl("http://192.168.1.142:8080/overlay/results", "http://192.168.0.20:8080/"));
        Assert.Null(StreamWiring.FollowedOverlayUrl("http://192.168.0.20:8080/overlay/auto", "http://192.168.0.20:8080"));
        Assert.Null(StreamWiring.FollowedOverlayUrl("https://club.example/my-graphics", "http://192.168.0.20:8080/"));
        Assert.Null(StreamWiring.FollowedOverlayUrl("", "http://192.168.0.20:8080/"));
        Assert.Null(StreamWiring.FollowedOverlayUrl("http://192.168.1.142:8080/overlay/auto", null));
    }

    // ---- S4.7 / S6: the relay ----

    [Fact]
    public void The_relay_is_asked_with_the_test_token_while_testing()
    {
        Assert.Equal("https://r.example/api/v1/c/thunder/video/live", StreamWiring.RelayLiveAddress("https://r.example/", "thunder", null));
        Assert.Equal("https://r.example/api/v1/c/thunder/video/live?test=abc123", StreamWiring.RelayLiveAddress("https://r.example", "thunder", "abc123"));
        Assert.Null(StreamWiring.RelayLiveAddress("", "thunder", null));
        Assert.Equal("https://r.example/c/thunder/live", StreamWiring.LivePageAddress("https://r.example/", " thunder "));
    }

    // ---- S5.15: chapters ----

    private static readonly StreamWiring.RaceOnLaptop[] Races =
    [
        new("Stock Q1 Heat 1", Now.AddMinutes(5)),
        new("Stock Q1 Heat 2", Now.AddMinutes(12)),
        new("Mod Q1 Heat 1", Now.AddMinutes(20)),
        new("Yesterday's race", Now.AddHours(-20)),
    ];

    [Fact]
    public void Tier_one_chapters_use_the_piece_and_lead_in_like_the_race_links()
    {
        var block = StreamWiring.ChaptersBlock(Races, Now, null, Now, null, 0, 10, null);
        Assert.Equal("0:00 Starting soon\n4:50 Stock Q1 Heat 1\n11:50 Stock Q1 Heat 2\n19:50 Mod Q1 Heat 1", block);
    }

    [Fact]
    public void Tier_two_chapters_move_the_laptop_clock_onto_Googles()
    {
        // Google's clock is 3 s ahead of the laptop's, and YouTube says it went
        // live at 20:00:03 on its own clock - the same moment as 20:00:00 here.
        var block = StreamWiring.ChaptersBlock(Races, Now, null, Now.AddSeconds(3), TimeSpan.FromSeconds(3), 0, 10, "https://r.example/c/thunder/night");
        Assert.StartsWith("0:00 Starting soon\n4:50 Stock Q1 Heat 1", block);
        Assert.EndsWith("Race results: https://r.example/c/thunder/night", block);
    }

    [Fact]
    public void A_nudge_moves_the_chapters_as_it_moves_the_links()
    {
        var block = StreamWiring.ChaptersBlock(Races, Now, null, Now, null, 5, 10, null);
        Assert.Contains("4:55 Stock Q1 Heat 1", block);
    }

    [Fact]
    public void Only_races_inside_the_piece_are_chapters()
    {
        var races = StreamWiring.ChapterRaces(Races, Now, Now.AddMinutes(15), null);
        Assert.Equal(new[] { "Stock Q1 Heat 1", "Stock Q1 Heat 2" }, races.Select(r => r.Title));
    }

    // ---- S5.16 ----

    [Fact]
    public void Scheduling_uses_the_first_race_when_its_ahead_else_an_hour_from_now()
    {
        Assert.Equal(Now.AddHours(2), StreamWiring.ScheduleStartUtc(Now.AddHours(2), Now));
        Assert.Equal(Now.AddHours(1), StreamWiring.ScheduleStartUtc(Now.AddMinutes(3), Now));
        Assert.Equal(Now.AddHours(1), StreamWiring.ScheduleStartUtc(null, Now));
    }

    // ---- S6: Test the stream ----

    private static StreamWiring.TestFacts AllGood => new()
    {
        ObsConnected = true, ObsStreaming = true, ObsBytesGrowing = true, OverlayAnswered = true, SoundAnswered = true,
        YouTubeConfirmed = true, VideoId = "z1VDKrXxHw8", LinkCheck = StreamChain.VideoCheck.Playable,
        RelayLiveVideo = "z1VDKrXxHw8", PublishingOn = true,
    };

    [Fact]
    public void Test_passes_only_when_every_check_passes()
    {
        Assert.True(StreamWiring.TestVerdict(StreamWiring.TestLines(AllGood), timeUp: false).Passed);

        var waiting = StreamWiring.TestVerdict(StreamWiring.TestLines(AllGood with { YouTubeConfirmed = false }), timeUp: false);
        Assert.Null(waiting.Passed);
        Assert.Contains("YouTube Studio", waiting.Words);

        var late = StreamWiring.TestVerdict(StreamWiring.TestLines(AllGood with { RelayLiveVideo = null }), timeUp: true);
        Assert.False(late.Passed);
        Assert.StartsWith("Not finished in time", late.Words);
    }

    [Fact]
    public void Test_says_the_first_red_check()
    {
        var verdict = StreamWiring.TestVerdict(StreamWiring.TestLines(AllGood with { LinkCheck = StreamChain.VideoCheck.Refused }), timeUp: false);
        Assert.False(verdict.Passed);
        Assert.Equal(YouTubeWords.EmbeddingRefused, verdict.Words);

        var obs = StreamWiring.TestVerdict(StreamWiring.TestLines(AllGood with { ObsConnected = false, PublishingOn = false }), timeUp: false);
        Assert.StartsWith("OBS isn't connected", obs.Words);
    }

    [Fact]
    public void Test_skips_the_sound_when_stream_sound_is_off()
    {
        var lines = StreamWiring.TestLines(AllGood with { SoundAnswered = null });
        Assert.DoesNotContain(lines, l => l.Check == StreamWiring.TestCheck.SoundAnswering);
        Assert.True(StreamWiring.TestVerdict(lines, timeUp: false).Passed);
    }

    // ---- S11 ----

    [Fact]
    public void Be_right_back_goes_up_once_a_freeze_while_racing_and_only_when_ticked()
    {
        Assert.True(StreamWiring.ShouldGoBeRightBack(true, true, StreamChain.Picture.Frozen, false));
        Assert.True(StreamWiring.ShouldGoBeRightBack(true, true, StreamChain.Picture.Black, false));
        Assert.False(StreamWiring.ShouldGoBeRightBack(true, true, StreamChain.Picture.Frozen, true));
        Assert.False(StreamWiring.ShouldGoBeRightBack(false, true, StreamChain.Picture.Frozen, false));
        Assert.False(StreamWiring.ShouldGoBeRightBack(true, false, StreamChain.Picture.Frozen, false));
        Assert.False(StreamWiring.ShouldGoBeRightBack(true, true, StreamChain.Picture.Moving, false));
    }

    [Fact]
    public void Recording_starts_with_the_stream_and_stops_only_HeatCallers_own()
    {
        Assert.Equal(StreamWiring.RecordStep.Start, StreamWiring.RecordStepFor(true, false, true, false, false));
        Assert.Equal(StreamWiring.RecordStep.Nothing, StreamWiring.RecordStepFor(false, false, true, false, false));
        Assert.Equal(StreamWiring.RecordStep.Nothing, StreamWiring.RecordStepFor(true, false, true, obsRecording: true, false));
        Assert.Equal(StreamWiring.RecordStep.Stop, StreamWiring.RecordStepFor(true, true, false, true, weStartedIt: true));
        Assert.Equal(StreamWiring.RecordStep.Nothing, StreamWiring.RecordStepFor(true, true, false, true, weStartedIt: false));
        Assert.Equal(StreamWiring.RecordStep.Nothing, StreamWiring.RecordStepFor(true, true, true, true, true));
    }

    // ---- S10.3, S5 settings, sign-in words ----

    [Fact]
    public void The_door_notice_names_the_club_and_the_pits()
    {
        var html = StreamWiring.StreamedNoticeHtml("Thunder Valley <RC>");
        Assert.Contains("This event is streamed", html);
        Assert.Contains("Thunder Valley &lt;RC&gt;", html);
        Assert.Contains("not the pits", html);
        Assert.Contains("This club", StreamWiring.StreamedNoticeHtml(" "));
    }

    [Fact]
    public void Latency_keeps_the_race_video_tick_in_step()
    {
        var settings = new AppSettings();
        StreamWiring.SetLatency(settings, ultraLow: false);
        Assert.Equal(YouTubeLive.LatencyLow, settings.YouTubeLatency);
        Assert.False(settings.VideoUltraLowLatency);
        StreamWiring.SetLatency(settings, ultraLow: true);
        Assert.Equal(YouTubeLive.LatencyUltraLow, settings.YouTubeLatency);
        Assert.True(settings.VideoUltraLowLatency);
    }

    [Fact]
    public void Set_up_OBS_fills_in_scene_switching_but_keeps_a_clubs_own_names()
    {
        // Bug hunt 32 C2: kept only when OBS's HeatCaller collection has the scene
        // (it used to be kept whatever OBS had; see BugHunt32_ObsTests).
        var settings = new AppSettings { ObsSceneRacing = "Track cam" };
        StreamWiring.FillSceneNames(settings, [.. ObsSetupPlan.AllScenes, "Track cam"]);
        Assert.True(settings.ObsSwitchScenes);
        Assert.Equal("Grid", settings.ObsSceneStaging);
        Assert.Equal("Track cam", settings.ObsSceneRacing);
        Assert.Equal("Result", settings.ObsSceneFinished);
        Assert.Equal("Between races", settings.ObsSceneBetween);
    }

    [Fact]
    public void The_new_choices_default_safe()
    {
        var settings = new AppSettings();
        Assert.False(settings.StreamAutoBeRightBack);
        Assert.True(settings.StreamRecordLocally);
        Assert.Equal(0, settings.StreamUploadMbps);
        Assert.Equal(string.Empty, settings.StreamQualityName);
    }

    [Fact]
    public void Sign_in_line_says_whose_channel_on_which_laptop()
    {
        var who = new YouTubeSignedIn("UC1", "Thunder Valley RC", "", "TIMING-PC", Now);
        Assert.Equal("Signed in as Thunder Valley RC on TIMING-PC.", StreamWiring.SignInWords(who, null, "TIMING-PC"));
        Assert.Equal(YouTubeWords.NoClientConfig, StreamWiring.SignInWords(null, YouTubeWords.NoClientConfig, "THIS-PC"));
        Assert.StartsWith("Not signed in.", StreamWiring.SignInWords(null, null, "THIS-PC"));
    }
}
