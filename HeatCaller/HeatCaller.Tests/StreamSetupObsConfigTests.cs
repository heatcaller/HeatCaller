namespace HeatCaller.Tests;

/// <summary>
/// Stream setup plan S2.1, S0.7, S0.7b and S4.1 (28 Nov 2026): OBS's own
/// settings files, read on this laptop - obs-websocket's port and password,
/// and whether the profile streams with a key or OBS's own YouTube account.
/// The shapes are the ones on Asher's laptop (OBS 33.0.3, obs-websocket 5.7.6).
/// </summary>
public class StreamSetupObsConfigTests
{
    [Fact]
    public void Obs_websockets_config_json_is_read()
    {
        var config = ObsConfigFile.Parse("""
            {
              "alerts_enabled": true,
              "auth_required": true,
              "first_load": false,
              "server_enabled": true,
              "server_password": "Zq81x0uLmP2s",
              "server_port": 4455
            }
            """);

        Assert.NotNull(config);
        Assert.True(config.ServerEnabled);
        Assert.Equal(4455, config.Port);
        Assert.True(config.AuthRequired);
        Assert.Equal("Zq81x0uLmP2s", config.Password);
    }

    [Fact]
    public void A_server_that_is_off_or_has_no_password_says_so()
    {
        var config = ObsConfigFile.Parse("""{"server_enabled":false,"server_port":4460,"auth_required":false}""")!;

        Assert.False(config.ServerEnabled);
        Assert.Equal(4460, config.Port);
        Assert.False(config.AuthRequired);
        Assert.Equal(string.Empty, config.Password);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"server_enabled":true}""")]
    [InlineData("""{"server_port":0}""")]
    [InlineData("""{"server_port":"not a port"}""")]
    public void A_half_written_or_other_file_is_nothing(string json)
    {
        Assert.Null(ObsConfigFile.Parse(json));
    }

    [Fact]
    public void A_missing_file_is_nothing_not_an_error()
    {
        var path = Path.Combine(Path.GetTempPath(), "hc-no-such-" + Guid.NewGuid().ToString("N"), "config.json");
        Assert.Null(ObsConfigFile.TryRead(path));
        Assert.Null(ObsConfigFile.TryReadProfile(Path.GetDirectoryName(path)));
    }

    [Fact]
    public void The_file_is_read_from_disk_even_while_obs_holds_it_open()
    {
        var folder = Directory.CreateTempSubdirectory("hc-obs-config-").FullName;

        try
        {
            var path = Path.Combine(folder, "config.json");
            File.WriteAllText(path, """{"server_enabled":true,"server_port":4455,"auth_required":true,"server_password":"pw"}""");
            using var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

            Assert.Equal("pw", ObsConfigFile.TryRead(path)!.Password);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private const string AshersBasicIni = """
        [General]
        Name=Untitled

        [Output]
        Mode=Simple
        Reconnect=true
        RetryDelay=2
        MaxRetries=25

        [SimpleOutput]
        FilePath=C:\\Users\\asher\\Videos
        VBitrate=6000
        StreamEncoder=qsv

        [YouTube]
        ChannelName=HeatCaller
        Title=My Broadcast
        Privacy=public
        AutoStart=true
        """;

    private const string AshersServiceJson = """
        {"type":"rtmp_common","settings":{"service":"YouTube - RTMPS","protocol":"RTMPS","server":"rtmp://a.rtmp.youtube.com/live2","bwtest":false,"key":"abcd-efgh-ijkl-mnop-qrst"}}
        """;

    [Fact]
    public void Ashers_profile_streams_with_a_key_and_no_obs_youtube_account()
    {
        var facts = ObsConfigFile.ProfileFacts("Untitled", AshersBasicIni, AshersServiceJson);

        Assert.Equal("Untitled", facts.ProfileName);
        Assert.Equal("rtmp_common", facts.ServiceType);
        Assert.Equal("YouTube - RTMPS", facts.ServiceName);
        Assert.Equal("rtmp://a.rtmp.youtube.com/live2", facts.Server);
        Assert.True(facts.HasKey);
        Assert.False(facts.YouTubeAccountConnected);
        Assert.Equal("Simple", facts.OutputMode);
        Assert.Equal(6000, facts.SimpleVideoKbps);
        Assert.True(facts.Reconnect);
        Assert.Equal(2, facts.RetryDelaySeconds);
        Assert.DoesNotContain("abcd", facts.ToString());
    }

    [Fact]
    public void A_connected_obs_youtube_account_is_seen_from_its_token()
    {
        var ini = AshersBasicIni + "\nRefreshToken=1//0gabcdef\nToken=ya29.a0Af\nExpireTime=1764360000\n";
        var facts = ObsConfigFile.ProfileFacts("Untitled", ini, """{"type":"rtmp_common","settings":{"service":"YouTube - RTMPS"}}""");

        Assert.True(facts.YouTubeAccountConnected);
        Assert.False(facts.HasKey);

        // An emptied token (signed out) doesn't count.
        Assert.False(ObsConfigFile.YouTubeAccountConnected(ObsConfigFile.ParseIni("[YouTube]\nRefreshToken=\nChannelName=Club")));
    }

    [Fact]
    public void Advanced_mode_and_missing_files_are_tolerated()
    {
        var facts = ObsConfigFile.ProfileFacts("Club", "[Output]\nMode=Advanced\n", null);

        Assert.Equal("Advanced", facts.OutputMode);
        Assert.Null(facts.SimpleVideoKbps);
        Assert.Equal(string.Empty, facts.ServiceType);
        Assert.False(facts.HasKey);

        Assert.Null(ObsConfigFile.ParseService("not json"));
        Assert.Equal("Simple", ObsConfigFile.ProfileFacts("x", null, null).OutputMode);
    }

    [Fact]
    public void The_current_profile_comes_from_user_ini_then_global_ini()
    {
        const string userIni = "[General]\n[Basic]\nProfile=Race Night\nProfileDir=Race_Night\nSceneCollection=Untitled\n";
        const string globalIni = "[Basic]\nProfileDir=Older\n";

        Assert.Equal("Race_Night", ObsConfigFile.CurrentProfileDir(userIni, globalIni));
        Assert.Equal("Older", ObsConfigFile.CurrentProfileDir(null, globalIni));
        Assert.Equal("Only", ObsConfigFile.CurrentProfileDir("[Basic]\nProfile=Only\n", null));
        Assert.Null(ObsConfigFile.CurrentProfileDir("[General]\n", null));
    }

    [Fact]
    public void The_profiles_folder_follows_global_inis_locations()
    {
        var obs = Path.Combine("C:", "AppData", "obs-studio");

        Assert.Equal(Path.Combine(obs, "basic", "profiles"), ObsConfigFile.ProfilesFolder(obs, null));
        Assert.Equal(Path.Combine(@"D:\OBS", "obs-studio", "basic", "profiles"),
            ObsConfigFile.ProfilesFolder(obs, "[Locations]\nProfiles=D:\\\\OBS\n"));
    }

    [Fact]
    public void A_whole_obs_folder_on_disk_is_read()
    {
        var folder = Directory.CreateTempSubdirectory("hc-obs-folder-").FullName;

        try
        {
            File.WriteAllText(Path.Combine(folder, "user.ini"), "[Basic]\nProfile=Untitled\nProfileDir=Untitled\n");
            var profile = Path.Combine(folder, "basic", "profiles", "Untitled");
            Directory.CreateDirectory(profile);
            File.WriteAllText(Path.Combine(profile, "basic.ini"), AshersBasicIni);
            File.WriteAllText(Path.Combine(profile, "service.json"), AshersServiceJson);

            var facts = ObsConfigFile.TryReadProfile(folder);

            Assert.NotNull(facts);
            Assert.Equal("YouTube - RTMPS", facts.ServiceName);
            Assert.Equal(6000, facts.SimpleVideoKbps);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Auto_connect_is_on_by_default_and_listed_with_the_video_settings()
    {
        Assert.True(new AppSettings().VideoObsAutoConnect);
    }
}
