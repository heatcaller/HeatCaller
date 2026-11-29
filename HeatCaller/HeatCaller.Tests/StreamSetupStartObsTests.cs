namespace HeatCaller.Tests;

/// <summary>
/// Start OBS (29 Nov 2026, Asher: "set up obs worked ... I took waiting a few
/// seconds after launching obs for it to work. can we automatically launch
/// obs?"). OBS closed on this laptop gets a Start OBS button rather than
/// "Nothing is answering"; Start OBS starts it from its own folder; the OBS
/// link then tries every second rather than waiting out a back-off that had
/// grown to 30 s; and "Start OBS with HeatCaller" starts it only when it
/// should.
/// </summary>
public class StreamSetupStartObsTests
{
    private static StreamChain.Input ClosedHere => new()
    {
        VideoOn = true,
        Obs = StreamChain.ObsState.Refused,
        ObsHost = "localhost",
        ObsPort = 4455,
        ObsOnThisPc = true,
        ObsRunningHere = false,
        ObsInstalledHere = true,
        WebServerRunning = true,
    };

    private static StreamChain.Status Obs(StreamChain.Input i) =>
        StreamChain.For(i).Single(s => s.Link == StreamChain.LinkId.CameraAndObs);

    [Theory]
    [InlineData(StreamChain.ObsState.Refused)]
    [InlineData(StreamChain.ObsState.NotAnswering)]
    [InlineData(StreamChain.ObsState.Connecting)]
    public void Obs_closed_on_this_laptop_offers_start_obs(StreamChain.ObsState state)
    {
        var link = Obs(ClosedHere with { Obs = state });

        Assert.Equal(StreamChain.Light.Red, link.Light);
        Assert.Equal(StreamChain.Fix.StartObs, link.Fix);
        Assert.StartsWith("OBS isn't open on this laptop.", link.Words);
        Assert.Equal("Start OBS", StreamPageControl.FixWords(link.Fix));
    }

    [Fact]
    public void Obs_not_installed_offers_get_obs()
    {
        var link = Obs(ClosedHere with { ObsInstalledHere = false });

        Assert.Equal(StreamChain.Fix.GetObs, link.Fix);
        Assert.Contains("obsproject.com", link.Words);
        Assert.Equal("Get OBS", StreamPageControl.FixWords(link.Fix));
    }

    [Fact]
    public void Open_obs_on_another_pc_or_a_wrong_password_say_what_they_said_before()
    {
        // OBS on another PC: HeatCaller can't see whether it's open there.
        Assert.Equal(StreamChain.Fix.OpenObsHelp,
            Obs(ClosedHere with { ObsOnThisPc = false, ObsHost = "192.168.1.50", ObsRunningHere = null }).Fix);

        // OBS open here, but its WebSocket server is off: not a Start OBS.
        Assert.Equal(StreamChain.Fix.OpenObsHelp, Obs(ClosedHere with { ObsRunningHere = true }).Fix);

        // A refused password is a password problem, whatever else.
        Assert.Equal(StreamChain.Fix.CopyObsPasswordAgain, Obs(ClosedHere with { Obs = StreamChain.ObsState.PasswordRefused }).Fix);
    }

    [Fact]
    public void Obs_is_looked_for_where_its_installer_put_it_first()
    {
        var list = ObsLauncher.Candidates(@"D:\Apps\OBS", @"C:\Program Files", @"C:\Program Files (x86)", "c:/program files (x86)/steam");

        Assert.Equal(@"D:\Apps\OBS\bin\64bit\obs64.exe", list[0]);
        Assert.Equal(@"C:\Program Files\obs-studio\bin\64bit\obs64.exe", list[1]);
        Assert.Contains(list, p => p.Contains(@"steamapps\common\OBS Studio", StringComparison.OrdinalIgnoreCase)
            || p.Contains("steamapps", StringComparison.OrdinalIgnoreCase));

        // The usual install: the registry names Program Files' own folder, which is looked at once.
        var usual = ObsLauncher.Candidates(@"C:\Program Files\obs-studio", @"C:\Program Files", null, " ");
        Assert.Single(usual);

        Assert.Equal(list[1], ObsLauncher.First(list, p => p.StartsWith(@"C:\Program Files\", StringComparison.Ordinal)));
        Assert.Null(ObsLauncher.First(list, _ => false));
    }

    [Fact]
    public void Obs_starts_from_its_own_folder_and_skips_the_safe_mode_question()
    {
        var info = ObsLauncher.StartInfo(@"C:\Program Files\obs-studio\bin\64bit\obs64.exe");

        Assert.Equal(@"C:\Program Files\obs-studio\bin\64bit", info.WorkingDirectory);
        Assert.Contains("--disable-shutdown-check", info.Arguments);
    }

    [Theory]
    [InlineData(true, true, true, false, true, true)]
    [InlineData(false, true, true, false, true, false)] // the switch is off
    [InlineData(true, false, true, false, true, false)] // race video is off
    [InlineData(true, true, false, false, true, false)] // OBS is on another PC
    [InlineData(true, true, true, true, true, false)]   // OBS is open already
    [InlineData(true, true, true, false, false, false)] // OBS isn't installed
    public void Start_obs_with_heatcaller_only_when_it_should(bool on, bool video, bool here, bool running, bool installed, bool start) =>
        Assert.Equal(start, ObsLauncher.ShouldStartWithHeatCaller(on, video, here, running, installed ? @"C:\obs64.exe" : null));

    // 29 Nov 2026, Asher: "I'm not seeing it" - the OBS card had no Start OBS, and Set up OBS said "Open OBS".
    [Theory]
    [InlineData(true, true, false, false, true, "StartObs")]
    [InlineData(true, true, false, false, false, "GetObs")]
    [InlineData(true, true, true, false, true, "None")]  // connected
    [InlineData(true, true, false, true, true, "None")]  // open, not connected yet
    [InlineData(true, false, false, false, true, "None")] // OBS on another PC
    [InlineData(false, true, false, false, true, "None")] // race video off
    public void The_obs_card_offers_start_obs_while_obs_is_closed_here(bool video, bool here, bool connected, bool running, bool installed, string button) =>
        Assert.Equal(Enum.Parse<ObsLauncher.CardButton>(button), ObsLauncher.CardButtonFor(video, here, connected, running, installed));

    [Fact]
    public void Set_up_obs_starts_obs_first_only_when_it_is_closed_here_and_installed()
    {
        Assert.True(ObsLauncher.SetUpStartsObsFirst(true, true, false, false, true));
        Assert.False(ObsLauncher.SetUpStartsObsFirst(true, true, false, false, false));
        Assert.False(ObsLauncher.SetUpStartsObsFirst(true, true, true, false, true));
        Assert.False(ObsLauncher.SetUpStartsObsFirst(true, false, false, false, true));
    }

    [Fact]
    public void The_switch_is_off_until_the_club_turns_it_on()
    {
        Assert.False(new AppSettings().StartObsWithHeatCaller);
    }

    [Fact]
    public async Task After_try_now_the_link_reaches_an_obs_that_just_opened_without_waiting_out_the_back_off()
    {
        var port = FakeObs.FreePort();
        var settings = TestLinks.Settings(port);
        using var link = new ObsLink(() => settings, new StreamTonight(), null, new ObsLinkOptions
        {
            ReadConfig = () => null,
            IsThisPc = _ => true,
            HeartbeatEvery = TimeSpan.FromMilliseconds(250),
            StatsEvery = TimeSpan.FromMilliseconds(300),
            ConnectTimeout = TimeSpan.FromSeconds(2),
            SettingsCheck = TimeSpan.FromMilliseconds(100),
            // The back-off after OBS was closed a while: far longer than the test.
            RetryWait = _ => TimeSpan.FromMinutes(10),
            KeenWait = TimeSpan.FromMilliseconds(100),
            UsualPort = null,
        });
        link.Start();

        // Nothing there yet: the first try fails, and the link sits in its long wait.
        Assert.True(await TestLinks.Within(TimeSpan.FromSeconds(10), () => link.Problem != ObsProblem.None), link.State);

        // OBS opens. Without a nudge the link doesn't see it.
        using var obs = new FakeObs(port: port);
        await Task.Delay(1000);
        Assert.False(link.Status.Connected);

        // Start OBS nudges it: connected in moments, not ten minutes.
        link.TryNow();
        Assert.True(await TestLinks.Within(TimeSpan.FromSeconds(10), () => link.Status.Connected), link.State);
    }

    [Fact]
    public async Task While_keen_it_keeps_trying_every_moment_until_obs_answers()
    {
        var port = FakeObs.FreePort();
        var settings = TestLinks.Settings(port);
        using var link = new ObsLink(() => settings, new StreamTonight(), null, new ObsLinkOptions
        {
            ReadConfig = () => null,
            IsThisPc = _ => true,
            HeartbeatEvery = TimeSpan.FromMilliseconds(250),
            StatsEvery = TimeSpan.FromMilliseconds(300),
            ConnectTimeout = TimeSpan.FromSeconds(2),
            SettingsCheck = TimeSpan.FromMilliseconds(100),
            RetryWait = _ => TimeSpan.FromMinutes(10),
            KeenWait = TimeSpan.FromMilliseconds(100),
            UsualPort = null,
        });

        // Started with HeatCaller: OBS takes a few seconds to open its WebSocket server.
        link.TryNow();
        link.Start();
        Assert.True(await TestLinks.Within(TimeSpan.FromSeconds(10), () => link.Problem != ObsProblem.None), link.State);
        await Task.Delay(1500);

        using var obs = new FakeObs(port: port);
        Assert.True(await TestLinks.Within(TimeSpan.FromSeconds(10), () => link.Status.Connected), link.State);
    }
}
