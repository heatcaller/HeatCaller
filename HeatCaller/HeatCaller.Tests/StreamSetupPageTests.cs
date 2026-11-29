namespace HeatCaller.Tests;

/// <summary>
/// The Stream page's tiles and callout (28 Nov 2026, stream setup plan S1, the
/// "$10k" pass): the night at a glance, and one problem said once.
/// </summary>
public class StreamSetupPageTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 20, 40, 0, DateTimeKind.Utc);

    [Fact]
    public void Live_tiles_show_on_air_how_long_the_upload_and_who_is_watching()
    {
        var tiles = StreamChain.Tiles(new StreamChain.Input
        {
            NowUtc = Now, VideoOn = true, Obs = StreamChain.ObsState.Streaming,
            OpenPieceSinceUtc = Now.AddMinutes(-62).AddSeconds(-7), BitrateKbps = 9000, Viewers = 37,
        });

        Assert.Equal(("LIVE", "On air"), tiles[0]);
        Assert.Equal(("1:02:07", "Live for"), tiles[1]);
        Assert.Equal(("9,000 kbps", "Upload"), tiles[2]);
        Assert.Equal(("37", "Watching"), tiles[3]);
    }

    [Fact]
    public void Off_air_tiles_are_dashes()
    {
        var tiles = StreamChain.Tiles(new StreamChain.Input { NowUtc = Now, VideoOn = true });
        Assert.Equal("Not live", tiles[0].Value);
        Assert.All(tiles.Skip(1), t => Assert.Equal("-", t.Value));
        Assert.Equal("Off", StreamChain.Tiles(new StreamChain.Input { NowUtc = Now }).First().Value);
    }

    [Fact]
    public void The_callout_says_the_worst_link_with_its_fix()
    {
        var chain = StreamChain.For(new StreamChain.Input
        {
            NowUtc = Now, VideoOn = true, Obs = StreamChain.ObsState.PasswordRefused, PublishingOn = true,
        });
        var callout = StreamPageControl.Callout(chain);

        Assert.Equal("Camera and OBS", callout.Title);
        Assert.Equal(StreamChain.Light.Red, callout.Light);
        Assert.Equal(StreamChain.Fix.CopyObsPasswordAgain, callout.Fix);
        Assert.Equal("Paste the password", StreamPageControl.FixWords(callout.Fix));
    }

    [Fact]
    public void Every_fix_has_words_on_its_button()
    {
        foreach (var fix in Enum.GetValues<StreamChain.Fix>().Where(f => f != StreamChain.Fix.None))
        {
            Assert.False(string.IsNullOrWhiteSpace(StreamPageControl.FixWords(fix)), fix.ToString());
        }
    }

    [Fact]
    public void The_signal_path_is_as_tall_as_its_nodes_at_any_width()
    {
        // WHY (28 Nov 2026): it was 0 tall in the card, so the page never showed it.
        using var path = new SignalPathControl();
        Assert.True(path.Height > 0);

        path.Width = 1300;
        var oneRow = path.Height;
        Assert.Equal(path.GetPreferredSize(new Size(1300, 0)).Height, oneRow);

        path.Width = 200;
        Assert.True(path.Height > oneRow, "two rows of three when six don't fit across");
    }

    [Fact]
    public void Only_one_main_button_at_a_time()
    {
        Assert.Equal(("Go live", true, AppTheme.ButtonKind.Primary), StreamPageControl.GoLiveLook(live: false, fixShowing: false));
        Assert.Equal(AppTheme.ButtonKind.Secondary, StreamPageControl.GoLiveLook(live: false, fixShowing: true).Kind);
        Assert.Equal(("Live", false, AppTheme.ButtonKind.Secondary), StreamPageControl.GoLiveLook(live: true, fixShowing: false));
    }

    [Fact]
    public void Video_off_says_so()
    {
        var callout = StreamPageControl.Callout(StreamChain.For(new StreamChain.Input { NowUtc = Now }));
        Assert.Equal("Race video is off", callout.Title);
        Assert.Equal(StreamChain.Fix.None, callout.Fix);
    }
}
