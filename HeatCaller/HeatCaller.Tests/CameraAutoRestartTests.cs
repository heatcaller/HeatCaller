namespace HeatCaller.Tests;

/// <summary>
/// 30 Nov 2026, Asher: "can we auto click restart camera for the user when
/// it's amber?" HeatCaller presses Restart camera itself for an amber camera
/// light, a few times at most (on air too since 3 Dec 2026), and not while an app may
/// be holding the camera.
/// </summary>
public class CameraAutoRestartTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 19, 0, 0, DateTimeKind.Utc);

    private static StreamChain.Input SettingUp => new()
    {
        NowUtc = Now,
        VideoOn = true,
        Obs = StreamChain.ObsState.Connected,
        ObsHost = "localhost",
        ObsOnThisPc = true,
        ObsVersion = "33.0.3",
        ObsSetUp = true,
        CameraName = "Elgato Facecam 4K",
        Picture = StreamChain.Picture.Moving,
        WebServerRunning = true,
        StreamMixOn = true,
    };

    private static StreamChain.Status Light(StreamChain.Input i) => StreamChain.CameraAndObs(i);

    [Fact]
    public void An_amber_light_with_no_picture_restarts_the_camera()
    {
        var light = Light(SettingUp with { CameraShotsFailing = true });
        Assert.Equal(StreamChain.Light.Amber, light.Light);
        Assert.True(StreamWiring.AutoRestartCameraDue(light, appHoldingCamera: false, tries: 0, lastUtc: null, Now));
    }

    [Theory]
    [InlineData(StreamChain.Picture.Frozen)]
    [InlineData(StreamChain.Picture.Black)]
    public void A_frozen_or_black_picture_before_going_live_restarts_it(StreamChain.Picture picture)
    {
        Assert.True(StreamWiring.AutoRestartCameraDue(Light(SettingUp with { Picture = picture }), false, 0, null, Now));
    }

    // CHANGED (3 Dec 2026, Asher, live with a frozen Facecam: "didn't auto
    // restart the camera"): never on air was the rule, so the frozen picture
    // stayed on the stream. Red with Restart camera restarts it too.
    [Fact]
    public void On_air_where_the_light_is_red_a_frozen_or_missing_picture_restarts_too()
    {
        var live = SettingUp with { Obs = StreamChain.ObsState.Streaming, OpenPieceSinceUtc = Now.AddMinutes(-5), CameraShotsFailing = true };
        Assert.Equal(StreamChain.Light.Red, Light(live).Light);
        Assert.True(StreamWiring.AutoRestartCameraDue(Light(live), false, 0, null, Now));

        var frozenLive = SettingUp with { Obs = StreamChain.ObsState.Streaming, OpenPieceSinceUtc = Now.AddMinutes(-5), Picture = StreamChain.Picture.Frozen };
        Assert.Equal(StreamChain.Light.Red, Light(frozenLive).Light);
        Assert.Equal(StreamChain.Fix.RestartCamera, Light(frozenLive).Fix);
        Assert.True(StreamWiring.AutoRestartCameraDue(Light(frozenLive), false, 0, null, Now));

        var racing = SettingUp with { Racing = true, Picture = StreamChain.Picture.Frozen };
        Assert.True(StreamWiring.AutoRestartCameraDue(Light(racing), false, 0, null, Now));

        // Still three tries at most, and never for an unplugged camera on air.
        Assert.False(StreamWiring.AutoRestartCameraDue(Light(frozenLive), false, StreamWiring.AutoRestartTries, Now.AddMinutes(-5), Now));
        Assert.False(StreamWiring.AutoRestartCameraDue(Light(frozenLive with { CameraUnplugged = true }), false, 0, null, Now));
    }

    [Fact]
    public void Not_while_an_app_may_be_holding_the_camera()
    {
        var light = Light(SettingUp with { CameraShotsFailing = true, CameraHeldBy = "Elgato Studio" });
        Assert.False(StreamWiring.AutoRestartCameraDue(light, appHoldingCamera: true, 0, null, Now));
    }

    [Fact]
    public void Not_for_a_camera_that_is_not_plugged_in_or_a_green_light()
    {
        Assert.False(StreamWiring.AutoRestartCameraDue(Light(SettingUp with { CameraUnplugged = true }), false, 0, null, Now));
        Assert.False(StreamWiring.AutoRestartCameraDue(Light(SettingUp), false, 0, null, Now));
    }

    [Fact]
    public void Tries_again_only_after_half_a_minute_and_three_times_at_most()
    {
        var light = Light(SettingUp with { CameraShotsFailing = true });
        Assert.False(StreamWiring.AutoRestartCameraDue(light, false, 1, Now, Now.AddSeconds(29)));
        Assert.True(StreamWiring.AutoRestartCameraDue(light, false, 1, Now, Now.AddSeconds(30)));
        Assert.False(StreamWiring.AutoRestartCameraDue(light, false, StreamWiring.AutoRestartTries, Now, Now.AddMinutes(10)));
    }

    [Fact]
    public void Only_a_camera_really_fine_again_starts_the_count_again()
    {
        // CHANGED (30 Nov 2026, bug hunt 27 M1): any light that stopped
        // asking for a restart started the count again, and the restart
        // itself makes the picture "not known yet", so the count never got
        // past 1. A picture not known yet keeps the count; a moving one
        // with the light asking for nothing starts it again.
        Assert.False(StreamWiring.AutoRestartWanted(Light(SettingUp)));
        Assert.True(StreamWiring.AutoRestartWanted(Light(SettingUp with { CameraShotsFailing = true })));

        var spent = new StreamWiring.AutoRestartCount(2, Now, StreamWiring.CameraProblem.NoPicture, StreamWiring.CameraProblem.NoPicture);
        var unknown = SettingUp with { Picture = StreamChain.Picture.Unknown };
        Assert.Equal(spent, StreamWiring.AutoRestartCountAfter(spent, Light(unknown), unknown.Picture, false));
        Assert.Equal(StreamWiring.AutoRestartCount.Fresh, StreamWiring.AutoRestartCountAfter(spent, Light(SettingUp), StreamChain.Picture.Moving, false));
    }

    [Fact]
    public void It_says_it_did_it()
    {
        Assert.Equal("HeatCaller restarted the camera by itself (try 2 of 3).", StreamWiring.AutoRestartWords(2));
    }
}
