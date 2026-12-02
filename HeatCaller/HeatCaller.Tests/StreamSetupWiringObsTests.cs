namespace HeatCaller.Tests;

/// <summary>
/// The Stream page's once-a-minute look at OBS, and the overlay following
/// the laptop (28 Nov 2026, stream setup plan S3, S3.3, S9.1) - against the
/// stand-in OBS only, never the real one on this PC.
/// </summary>
public class StreamSetupWiringObsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private static FakeObs HeatCallerObs(bool desktopMuted)
    {
        var obs = new FakeObs();
        obs.Answers["GetSceneCollectionList"] = (true, 100, "", new { currentSceneCollectionName = ObsSetupPlan.Collection, sceneCollections = new[] { "Untitled", ObsSetupPlan.Collection } });
        obs.Answers["GetSpecialInputs"] = (true, 100, "", new { desktop1 = "Desktop Audio", desktop2 = (string?)null, mic1 = "Mic/Aux" });
        obs.Answers["GetInputMute"] = (true, 100, "", new { inputMuted = desktopMuted });
        obs.Answers["GetInputSettings"] = (true, 100, "", new { inputKind = "browser_source", inputSettings = new { url = "http://192.168.1.142:8080/overlay/auto", width = 1920 } });
        return obs;
    }

    [Fact]
    public async Task The_look_reads_the_collection_the_desktop_sound_and_the_overlay_with_gets_only()
    {
        using var obs = HeatCallerObs(desktopMuted: false);
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port), samePc: true);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var look = await StreamObsLook.LookAsync(link, CancellationToken.None);

        Assert.NotNull(look);
        Assert.True(look!.HasCollection);
        Assert.True(look.CollectionCurrent);
        Assert.True(look.TakesDesktopAudio);
        Assert.Equal("http://192.168.1.142:8080/overlay/auto", look.OverlayUrl);

        // Only Desktop Audio is asked about, and nothing is changed.
        Assert.Contains(obs.Requests, r => r.Type == "GetInputMute" && r.Data.Contains("Desktop Audio"));
        Assert.DoesNotContain(obs.Requests, r => r.Type == "GetInputMute" && r.Data.Contains("Mic/Aux"));
        Assert.All(obs.RequestTypes, t => Assert.StartsWith("Get", t));
    }

    [Fact]
    public async Task A_muted_desktop_is_not_taken_and_a_second_pc_is_not_asked()
    {
        using var obs = HeatCallerObs(desktopMuted: true);

        using (var here = TestLinks.Make(TestLinks.Settings(obs.Port), samePc: true))
        {
            here.Start();
            Assert.True(await TestLinks.Within(Wait, () => here.Status.Connected), here.State);
            Assert.False((await StreamObsLook.LookAsync(here, CancellationToken.None))!.TakesDesktopAudio);
        }

        while (obs.Requests.TryDequeue(out _))
        {
        }

        using var away = TestLinks.Make(TestLinks.Settings(obs.Port), samePc: false);
        away.Start();
        Assert.True(await TestLinks.Within(Wait, () => away.Status.Connected), away.State);
        var look = await StreamObsLook.LookAsync(away, CancellationToken.None);

        Assert.False(look!.TakesDesktopAudio);

        // Bug hunt 26 #3 (30 Nov 2026): a second PC inside HeatCaller's own
        // collection IS asked now, so a stream with every sound muted can be
        // seen there too. It still never reads as "takes this laptop's sound".
        // (Before: Assert.DoesNotContain("GetSpecialInputs", obs.RequestTypes).)
        Assert.True(look.OwnSoundMuted);
        Assert.All(obs.RequestTypes, t => Assert.StartsWith("Get", t));
    }

    [Fact]
    public async Task A_club_collection_is_not_set_up_and_its_sources_are_left_alone()
    {
        using var obs = HeatCallerObs(desktopMuted: true);
        obs.Answers["GetSceneCollectionList"] = (true, 100, "", new { currentSceneCollectionName = "Untitled", sceneCollections = new[] { "Untitled" } });
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port), samePc: true);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var look = await StreamObsLook.LookAsync(link, CancellationToken.None);

        Assert.False(look!.HasCollection);
        Assert.False(look.CollectionCurrent);
        Assert.Equal(string.Empty, look.OverlayUrl);
        Assert.DoesNotContain("GetInputSettings", obs.RequestTypes);
    }

    [Fact]
    public async Task The_overlay_follows_a_new_venue_address_end_to_end()
    {
        using var obs = HeatCallerObs(desktopMuted: true);
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port), samePc: false);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var look = await StreamObsLook.LookAsync(link, CancellationToken.None);
        var wanted = StreamWiring.FollowedOverlayUrl(look!.OverlayUrl, "http://10.0.0.7:8080/");
        Assert.Equal("http://10.0.0.7:8080/overlay/auto", wanted);

        var moved = await ObsSetup.FollowOverlayAsync(link, wanted!, CancellationToken.None);

        Assert.True(moved.Done, moved.Words);
        var set = obs.Requests.Single(r => r.Type == "SetInputSettings");
        Assert.Contains("\"inputName\":\"HeatCaller overlay\"", set.Data);
        Assert.Contains("http://10.0.0.7:8080/overlay/auto", set.Data);
    }

    /// <summary>
    /// S3.3 look-back (28 Nov 2026): the opening and closing card Set up OBS
    /// adds is a laptop page too, and follows a new venue's address like the overlay.
    /// </summary>
    [Fact]
    public async Task The_opening_and_closing_card_follows_a_new_venue_address_too()
    {
        using var obs = HeatCallerObs(desktopMuted: true);
        obs.AnswerFor = (type, data) => type == "GetInputSettings" && data.Contains(ObsSetupPlan.CardInput)
            ? (true, 100, "", new { inputKind = "browser_source", inputSettings = new { url = "http://192.168.1.142:8080/overlay/between", width = 1920 } })
            : null;
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port), samePc: false);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        var look = await StreamObsLook.LookAsync(link, CancellationToken.None);
        Assert.Equal("http://192.168.1.142:8080/overlay/between", look!.CardUrl);
        Assert.All(obs.RequestTypes, t => Assert.StartsWith("Get", t));

        var moves = StreamWiring.FollowedSources(look, "http://10.0.0.7:8080/");
        Assert.Equal(
            [(ObsSetupPlan.OverlayInput, "http://10.0.0.7:8080/overlay/auto"), (ObsSetupPlan.CardInput, "http://10.0.0.7:8080/overlay/between")],
            moves);

        foreach (var (input, url) in moves)
        {
            var moved = await ObsSetup.FollowOverlayAsync(link, url, CancellationToken.None, input);
            Assert.True(moved.Done, moved.Words);
        }

        var card = obs.Requests.Single(r => r.Type == "SetInputSettings" && r.Data.Contains(ObsSetupPlan.CardInput));
        Assert.Contains("http://10.0.0.7:8080/overlay/between", card.Data);
        Assert.Equal(2, obs.Requests.Count(r => r.Type == "SetInputSettings"));
    }

    [Fact]
    public void The_card_is_left_alone_when_its_address_is_current_or_not_the_laptops()
    {
        var current = new ObsLookResult(true, true, false, "http://10.0.0.7:8080/overlay/auto", "http://10.0.0.7:8080/overlay/between");
        Assert.Empty(StreamWiring.FollowedSources(current, "http://10.0.0.7:8080/"));

        var clubs = current with { CardUrl = "https://club.example/opening" };
        Assert.Equal([(ObsSetupPlan.OverlayInput, "http://10.0.0.9:8080/overlay/auto")], StreamWiring.FollowedSources(clubs, "http://10.0.0.9:8080/"));

        var notOurs = current with { CollectionCurrent = false };
        Assert.Empty(StreamWiring.FollowedSources(notOurs, "http://10.0.0.9:8080/"));

        var noCard = current with { CardUrl = "" };
        Assert.Single(StreamWiring.FollowedSources(noCard, "http://10.0.0.9:8080/"));
    }

    [Fact]
    public async Task No_answer_is_no_look()
    {
        using var obs = new FakeObs();
        obs.Answers["GetSceneCollectionList"] = (false, 500, "not now", null);
        using var link = TestLinks.Make(TestLinks.Settings(obs.Port), samePc: true);
        link.Start();
        Assert.True(await TestLinks.Within(Wait, () => link.Status.Connected), link.State);

        Assert.Null(await StreamObsLook.LookAsync(link, CancellationToken.None));
    }
}
