namespace HeatCaller.Tests;

/// <summary>
/// Gaps the build's look-back found (28 Nov 2026, stream setup plan): the
/// hand piece buttons while the OBS link is up (S2.7), and Windows' Public
/// network as a reason the other PC doesn't answer (S2.9).
/// </summary>
public class StreamSetupLookBackTests
{
    [Theory]
    [InlineData("connected", false)]
    [InlineData("streaming", false)]
    [InlineData("off", true)]
    [InlineData("connecting", true)]
    [InlineData("OBS refused the password.", true)]
    [InlineData(null, true)]
    public void The_hand_piece_buttons_show_only_without_the_obs_link(string? state, bool shown) =>
        Assert.Equal(shown, RelaySettingsControl.ManualPieceButtonsShown(state));

    [Theory]
    // 28 Nov 2026, Asher: the notice said "Horizon Test" (the relay id) and "should say heatcaller" (the channel).
    [InlineData("HeatCaller", "", "Horizon Test", "HeatCaller")]
    [InlineData(null, "Upstate Mini Z RC", "Horizon Test", "Upstate Mini Z RC")]
    [InlineData(" ", "", "Horizon Test", "Horizon Test")]
    [InlineData(null, null, null, "")]
    public void The_notice_is_filled_in_with_the_channel_then_the_clubs_names(string? channel, string? mail, string? relay, string expected) =>
        Assert.Equal(expected, StreamWiring.NoticeName(channel, mail, relay));

    [Fact]
    public void A_public_network_is_any_connected_one_in_the_public_category()
    {
        Assert.True(NetworkProfile.IsPublicFrom([1, 0]));
        Assert.False(NetworkProfile.IsPublicFrom([1, 2]));
        Assert.Null(NetworkProfile.IsPublicFrom([]));
    }

    [Fact]
    public void Asking_windows_never_throws()
    {
        var answer = NetworkProfile.ConnectedNetworkIsPublic();

        // Asked again within the minute: the kept answer, not a second ask.
        Assert.Equal(answer, NetworkProfile.ConnectedNetworkIsPublic());
    }
}
