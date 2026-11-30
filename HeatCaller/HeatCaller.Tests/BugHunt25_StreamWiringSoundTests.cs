using System.Text.Json;

namespace HeatCaller.Tests;

/// <summary>
/// Bug hunt 25 (29 Nov 2026) #19: with OBS on a second PC, the overlay and
/// the opening and closing card followed the laptop to a new network address
/// and OBS's "HeatCaller sound" source did not, so the stream went out with
/// no HeatCaller sound. The rule and the step that moves it are held here
/// against a stand-in for OBS that only records what it was asked.
/// </summary>
public sealed class BugHunt25_StreamWiringSoundTests
{
    private const string Old = "http://192.168.1.142:8080/stream-audio";

    private static readonly ObsLookResult Ours = new(true, true, false, "http://10.0.0.7:8080/overlay/auto", "http://10.0.0.7:8080/overlay/between");

    /// <summary>Answers GetInputSettings with the sound source's address and takes anything else.</summary>
    private sealed class PretendObs : IObsRequests
    {
        private readonly string _soundInput;
        private readonly bool _takesSet;

        public PretendObs(string soundInput, bool takesSet = true)
        {
            _soundInput = soundInput;
            _takesSet = takesSet;
        }

        public List<(string Type, string Data)> Asked { get; } = new();

        public bool ObsIsThisPc => false;

        public Task<JsonElement?> RequestAsync(string type, object? data, TimeSpan timeout, CancellationToken token)
        {
            Asked.Add((type, data is null ? string.Empty : JsonSerializer.Serialize(data)));

            object answer = type == "GetInputSettings"
                ? new
                {
                    requestType = type,
                    requestStatus = new { result = true, code = 100 },
                    responseData = new { inputKind = "ffmpeg_source", inputSettings = new { is_local_file = false, input = _soundInput } },
                }
                : new { requestType = type, requestStatus = new { result = _takesSet, code = _takesSet ? 100 : 600 } };

            return Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(answer));
        }

        public Task<JsonElement?> WaitForEventAsync(string eventType, Func<JsonElement, bool>? match, TimeSpan timeout, CancellationToken token) =>
            Task.FromResult<JsonElement?>(null);
    }

    [Fact]
    public void The_sound_source_is_owed_the_laptops_new_address()
    {
        Assert.Equal("http://10.0.0.7:8080/stream-audio", StreamWiring.FollowedSoundUrl(Old, "http://10.0.0.7:8080/"));
        Assert.Equal("http://10.0.0.7:8080/stream-audio", StreamWiring.FollowedSoundUrl(Old, "http://10.0.0.7:8080"));
    }

    [Fact]
    public void It_is_left_alone_when_current_or_not_heatcallers_or_there_is_no_address_to_give()
    {
        Assert.Null(StreamWiring.FollowedSoundUrl("http://10.0.0.7:8080/stream-audio", "http://10.0.0.7:8080/"));
        Assert.Null(StreamWiring.FollowedSoundUrl("https://club.example/our-radio.mp3", "http://10.0.0.7:8080/"));
        Assert.Null(StreamWiring.FollowedSoundUrl("http://192.168.1.142:8080/overlay/auto", "http://10.0.0.7:8080/"));
        Assert.Null(StreamWiring.FollowedSoundUrl("", "http://10.0.0.7:8080/"));
        Assert.Null(StreamWiring.FollowedSoundUrl(null, "http://10.0.0.7:8080/"));
        Assert.Null(StreamWiring.FollowedSoundUrl(Old, null));
        Assert.Null(StreamWiring.FollowedSoundUrl(Old, " "));
    }

    [Fact]
    public async Task The_once_a_minute_look_gives_the_sound_source_the_new_address_in_its_input()
    {
        var obs = new PretendObs(Old);

        var moved = await StreamWiring.FollowSoundAsync(obs, Ours, "http://10.0.0.7:8080/", CancellationToken.None);

        Assert.NotNull(moved);
        Assert.True(moved!.Done, moved.Words);
        Assert.Equal("OBS's HeatCaller sound has the laptop's new address.", moved.Words);

        Assert.Contains(obs.Asked, a => a.Type == "GetInputSettings" && a.Data.Contains(ObsSetupPlan.SoundInput));
        var set = Assert.Single(obs.Asked, a => a.Type == "SetInputSettings");
        Assert.Contains("\"inputName\":\"HeatCaller sound\"", set.Data);

        // A media source keeps its address in "input", not a browser source's "url".
        Assert.Contains("\"input\":\"http://10.0.0.7:8080/stream-audio\"", set.Data);
        Assert.DoesNotContain("\"url\"", set.Data);
    }

    [Fact]
    public async Task Nothing_is_changed_when_the_address_is_current_or_the_collection_is_not_heatcallers()
    {
        var current = new PretendObs("http://10.0.0.7:8080/stream-audio");
        Assert.Null(await StreamWiring.FollowSoundAsync(current, Ours, "http://10.0.0.7:8080/", CancellationToken.None));
        Assert.DoesNotContain(current.Asked, a => a.Type == "SetInputSettings");

        var notOurs = new PretendObs(Old);
        Assert.Null(await StreamWiring.FollowSoundAsync(notOurs, Ours with { CollectionCurrent = false }, "http://10.0.0.7:8080/", CancellationToken.None));
        Assert.Empty(notOurs.Asked);

        var serverOff = new PretendObs(Old);
        Assert.Null(await StreamWiring.FollowSoundAsync(serverOff, Ours, null, CancellationToken.None));
        Assert.Empty(serverOff.Asked);
    }

    [Fact]
    public async Task Obs_refusing_the_change_is_said_in_plain_words()
    {
        var obs = new PretendObs(Old, takesSet: false);

        var moved = await StreamWiring.FollowSoundAsync(obs, Ours, "http://10.0.0.7:8080/", CancellationToken.None);

        Assert.False(moved!.Done);
        Assert.Contains("Set up OBS", moved.Words);

        // Lookback: this is said while OBS is streaming too, when Set up OBS
        // is refused, so it must not tell the director to press it now.
        Assert.Equal(StreamWiring.SoundDidNotFollowWords, moved.Words);
        Assert.DoesNotContain("Press Set up OBS", moved.Words);
        Assert.Contains("once OBS is not streaming", moved.Words);
        Assert.Contains("In OBS, check the " + ObsSetupPlan.SoundInput + " source", moved.Words);
    }

    [Fact]
    public void The_overlay_rule_still_never_moves_the_sound_source()
    {
        // FollowedSources' caller writes a browser source's "url": the sound source must not be in it.
        Assert.DoesNotContain(StreamWiring.FollowedSources(Ours, "http://10.0.0.9:8080/"), m => m.Input == ObsSetupPlan.SoundInput);
    }
}
