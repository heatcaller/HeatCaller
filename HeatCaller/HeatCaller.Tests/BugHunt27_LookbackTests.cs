using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 27 lookback (30 Nov 2026): four reviewers who had not written the
/// fixes read them against the findings. These are the defects they found in
/// the fixes themselves.
/// </summary>
public class BugHunt27_LookbackTests
{
    // --- Camera: the laptop camera gives way after a plug-in, never for a pick made beside the club's camera ---

    [Fact]
    public void A_laptop_camera_left_from_an_earlier_session_gives_way_once_the_club_camera_is_plugged_in()
    {
        // HeatCaller opens with the Facecam out: seen away.
        var givesWay = StreamWiring.LaptopCameraGivesWay(before: false, clubListed: false, clubInObs: false);
        Assert.True(givesWay);

        // Plugged in, the laptop camera still in OBS: it gives way.
        givesWay = StreamWiring.LaptopCameraGivesWay(givesWay, clubListed: true, clubInObs: false);
        Assert.True(givesWay);

        // The Facecam is in OBS: done.
        givesWay = StreamWiring.LaptopCameraGivesWay(givesWay, clubListed: true, clubInObs: true);
        Assert.False(givesWay);

        // The director then picks the laptop camera in OBS by hand: left alone (L3).
        Assert.False(StreamWiring.LaptopCameraGivesWay(givesWay, clubListed: true, clubInObs: false));
    }

    [Fact]
    public void The_watch_uses_the_plug_in_rule_for_both_its_check_and_its_swap()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.StreamSetup.cs"));
        Assert.Contains("_cameraBackLaptopGivesWay = StreamWiring.LaptopCameraGivesWay(_cameraBackLaptopGivesWay, clubListed, clubInObs);", source);
        Assert.Contains("laptopCameraGivesWay: _cameraBackLaptopGivesWay);", source);
        Assert.DoesNotContain("laptopCameraGivesWay: false", source);
    }

    [Fact]
    public void The_stand_in_is_forgotten_once_the_club_camera_is_put_back()
    {
        // Keeping it only re-armed the swap against a laptop camera picked by hand.
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "StreamNightFlow.cs"));
        Assert.DoesNotContain("_standInAwaitingPicture = _standInCamera is not null;", source);
    }

    [Theory]
    [InlineData("HP Webcam")]
    [InlineData("HP HD Webcam")]
    [InlineData("HP 5MP Camera")]
    [InlineData("HP FHD Camera")]
    [InlineData("HP True Vision 5MP Camera")]
    public void HP_laptops_own_cameras_are_the_laptops(string name)
    {
        Assert.True(CameraPick.IsBuiltIn(name));
    }

    [Theory]
    [InlineData("HP 320 FHD Webcam")]
    [InlineData("HP Webcam HD 2300")]
    [InlineData("Logitech HD Webcam C270")]
    [InlineData("Elgato Facecam 4K")]
    public void USB_cameras_are_not_the_laptops(string name)
    {
        Assert.False(CameraPick.IsBuiltIn(name));
    }

    [Fact]
    public void An_app_not_on_the_list_is_another_app_with_its_name_in_brackets()
    {
        var named = StreamWiring.CameraAppInUse([new StreamWiring.CameraUse(@"C:#Program Files (x86)#Microsoft#Edge#Application#msedge.exe", 133_000_000_000_000_000, 0)]);
        Assert.Equal("another app (msedge)", named);

        var light = StreamChain.CameraAndObs(new StreamChain.Input
        {
            NowUtc = DateTime.UtcNow, VideoOn = true, Obs = StreamChain.ObsState.Connected, ObsHost = "localhost", ObsOnThisPc = true,
            ObsSetUp = true, CameraName = "Elgato Facecam 4K", CameraShotsFailing = true, CameraHeldBy = named!, WebServerRunning = true,
        });
        Assert.StartsWith("OBS isn't giving HeatCaller a picture from the camera. Another app (msedge) may be using it", light.Words); // bug hunt 28 lookback: a hint now
    }

    // --- OBS: what the night wants now wins over a stale opening or closing scene ---

    [Fact]
    public void Be_right_back_lost_in_a_dead_link_then_Stop_puts_up_thats_it_for_tonight()
    {
        Assert.Equal(ObsSetupPlan.ThatsIt, ObsLink.SceneAfterReconnect(ObsSetupPlan.BeRightBack, "Between races", ObsSetupPlan.ThatsIt));
    }

    [Fact]
    public void Thats_it_for_tonight_lost_in_a_dead_link_then_Go_live_opens_on_starting_soon()
    {
        Assert.Equal(ObsSetupPlan.StartingSoon, ObsLink.SceneAfterReconnect(ObsSetupPlan.ThatsIt, string.Empty, ObsSetupPlan.StartingSoon));
    }

    [Fact]
    public void Be_right_back_lost_then_back_to_the_race_goes_to_the_race_scene()
    {
        Assert.Equal("Racing", ObsLink.SceneAfterReconnect(ObsSetupPlan.BeRightBack, "Racing", topTailNow: string.Empty));

        // Switching off (no race scene to send): OBS is left alone.
        Assert.Equal(string.Empty, ObsLink.SceneAfterReconnect(ObsSetupPlan.BeRightBack, null, topTailNow: string.Empty));
    }

    [Fact]
    public void With_no_night_known_the_old_rule_holds()
    {
        Assert.Equal(ObsSetupPlan.BeRightBack, ObsLink.SceneAfterReconnect(ObsSetupPlan.BeRightBack, "Racing", topTailNow: null));
    }

    [Fact]
    public async Task The_night_knows_what_it_wants_whether_or_not_OBS_was_reachable()
    {
        var settings = new AppSettings { VideoEnabled = true };
        var tonight = new StreamTonight(null, DateTime.UtcNow);
        tonight.Started(DateTime.UtcNow.AddMinutes(-30));
        var flow = new StreamNightFlow(new StreamNightParts
        {
            Settings = settings,
            Obs = () => null,
            Tonight = () => tonight,
            Plan = () => YouTubeNightPlan.For(settings, "Thunder Valley RC", DateTime.Now),
        }, new QuietScreen());

        flow.SetBeRightBack(true);
        Assert.Equal(ObsSetupPlan.BeRightBack, flow.TopTailWanted);

        flow.SetBeRightBack(false);
        Assert.Equal(string.Empty, flow.TopTailWanted);

        flow.SetBeRightBack(true);
        await flow.StopStreamAsync(CancellationToken.None);

        // Stop takes Be right back off after asking for the close: the close stays.
        Assert.Equal(ObsSetupPlan.ThatsIt, flow.TopTailWanted);

        // Bug hunt 28 flow-2: a race scene sent to OBS after the night is over
        // has moved OBS off That's it for tonight, so the night lets it go too
        // (this used to pin that it stayed, which put the closing card back
        // over a later stream's racing on reconnect).
        flow.RaceSceneAsked();
        Assert.Equal(string.Empty, flow.TopTailWanted);
    }

    [Fact]
    public async Task A_refused_off_is_said_as_itself_not_as_a_camera_left_off()
    {
        var obs = new RefusingObs();
        var result = await ObsSetup.RestartCameraAsync(obs, CancellationToken.None, TimeSpan.FromMilliseconds(10));
        Assert.False(result.Done);
        Assert.DoesNotContain("may have the camera turned off", result.Words);
        Assert.Contains("No input", result.Words);
    }

    // --- YouTube ---

    [Fact]
    public void A_lost_sign_in_while_live_leaves_the_row_to_ask_for_tonights_link()
    {
        var live = new StreamChain.Input
        {
            NowUtc = DateTime.UtcNow, VideoOn = true, Obs = StreamChain.ObsState.Streaming, ObsSetUp = true,
            YouTubeSignInLost = true, SignedInToYouTube = false, OpenPieceSinceUtc = DateTime.UtcNow.AddMinutes(-3),
        };
        var row = StreamChain.For(live).Single(s => s.Link == StreamChain.LinkId.YouTube);
        Assert.NotEqual(YouTubeWords.SignInLost, row.Words);
    }

    [Fact]
    public void A_sign_in_with_nobody_signed_in_before_is_taken_while_the_stream_goes_out()
    {
        Assert.Equal(MainForm.SignInFinish.KeepTonightsNight, MainForm.SignInFinishFor(streamGoingOut: true, channelBefore: null, channelNow: "UC-new"));
        Assert.Equal(MainForm.SignInFinish.Refuse, MainForm.SignInFinishFor(true, "UC-old", "UC-new"));
        Assert.Equal(MainForm.SignInFinish.KeepTonightsNight, MainForm.SignInFinishFor(true, "UC-old", "UC-old"));
    }

    private sealed class RefusingObs : IObsRequests
    {
        public bool ObsIsThisPc => true;

        public Task<JsonElement?> RequestAsync(string type, object? data, TimeSpan timeout, CancellationToken token) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { requestType = type, requestStatus = new { result = false, code = 600, comment = "No input" } }));

        public Task<JsonElement?> WaitForEventAsync(string eventType, Func<JsonElement, bool>? match, TimeSpan timeout, CancellationToken token) =>
            Task.FromResult<JsonElement?>(null);
    }

    private sealed class QuietScreen : IStreamNightScreen
    {
        public void SayLive(string words) { }
        public void SayObs(string words) { }
        public void SayYouTube(string words) { }
        public bool Confirm(string question, string title) => true;
        public (string Server, string Key)? AskForClubStreamKey() => null;
        public void ShowStreamKey(string server, string key) { }
        public void HideStreamKey() { }
        public void ShowBeRightBack(bool on) { }
        public void SetChapters(string block, bool showCopyButton) { }
        public void ShowTesting(bool on) { }
        public bool YouTubeStudioShowsPicture => false;
        public void ShowTestLines(string lines, string? phoneLink) { }
        public void LookAtObsSoon() { }
        public void VideoFieldsChanged() { }
        public void CheckTheLinkSoon() { }
        public void AskTheRelaySoon() { }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root");
    }
}
