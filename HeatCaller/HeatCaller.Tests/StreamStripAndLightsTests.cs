using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// 30 Nov 2026, Asher: "add a button to dismiss the banner on race control"
/// and "click on one of the six streaming circles and have the screen open to
/// that step". Dismiss hides only the problem the director saw; a click on a
/// light on the Stream page's signal path opens that light's row.
/// </summary>
public class StreamStripAndLightsTests
{
    // Bug hunt 27 L7 and L8 (30 Nov 2026): the dismiss is now kept from the
    // lights themselves (StreamAlert.Next), not from the one strip shown, so
    // these build the six lights. What they pin is unchanged: the problem
    // seen stays hidden, anything else shows, and so does the same problem
    // back after it cleared.
    private static readonly StreamChain.Status CameraLight = new(StreamChain.LinkId.CameraAndObs, "Camera and OBS", StreamChain.Light.Red, "The camera isn't plugged in.");
    private static readonly StreamChain.Status UploadLight = new(StreamChain.LinkId.ObsToYouTube, "OBS to YouTube", StreamChain.Light.Red, "OBS lost YouTube.");

    private static IReadOnlyList<StreamChain.Status> Lights(params StreamChain.Status[] wrong) =>
        Enum.GetValues<StreamChain.LinkId>()
            .Select(l => wrong.FirstOrDefault(w => w.Link == l) ?? new StreamChain.Status(l, l.ToString(), StreamChain.Light.Green, "fine"))
            .ToList();

    private static StreamAlert.Tick Tick(IReadOnlyList<StreamChain.Status> chain, StreamAlert.Alert? dismissed) =>
        StreamAlert.Next(chain, videoOn: true, live: true, wentLiveThisRun: true, onStreamPage: false, null, shown: null, dismissed);

    private static StreamAlert.Alert Camera => StreamAlert.For(Lights(CameraLight), true, true, true, false)!;

    [Fact]
    public void Dismiss_hides_the_problem_seen_while_it_says_the_same()
    {
        var tick = Tick(Lights(CameraLight), Camera);
        Assert.Equal(Camera, tick.Dismissed);
        Assert.Null(tick.Shows);
    }

    [Fact]
    public void A_different_problem_shows_through_a_dismiss()
    {
        // The camera fixed, the upload lost: the dismiss goes, the new one shows.
        var tick = Tick(Lights(UploadLight), Camera);
        Assert.Null(tick.Dismissed);
        Assert.Contains("OBS lost YouTube", tick.Shows!.Words);

        // Both wrong: the camera stays dismissed, the upload still shows.
        tick = Tick(Lights(CameraLight, UploadLight), Camera);
        Assert.Equal(Camera, tick.Dismissed);
        Assert.Contains("OBS lost YouTube", tick.Shows!.Words);
    }

    [Fact]
    public void The_same_words_on_another_light_show_again()
    {
        var amber = Lights(CameraLight with { Light = StreamChain.Light.Amber });
        var tick = Tick(amber, Camera);
        Assert.Null(tick.Dismissed);
        Assert.Equal(StreamChain.Light.Amber, tick.Shows!.Light);
    }

    [Fact]
    public void A_dismissed_problem_back_after_it_cleared_shows_again()
    {
        // Cleared: nothing is kept.
        var tick = Tick(Lights(), Camera);
        Assert.Null(tick.Dismissed);

        // Back: it shows.
        tick = Tick(Lights(CameraLight), tick.Dismissed);
        Assert.Equal(Camera, tick.Shows);
    }

    [Theory]
    [InlineData(StreamChain.LinkId.CameraAndObs, "CameraAndObs")]
    [InlineData(StreamChain.LinkId.Sound, "Sound")]
    [InlineData(StreamChain.LinkId.ObsToYouTube, "Upload")]
    [InlineData(StreamChain.LinkId.YouTube, "YouTube")]
    [InlineData(StreamChain.LinkId.HeatCaller, "Phones")]
    [InlineData(StreamChain.LinkId.Phones, "Phones")]
    public void Each_light_opens_the_row_that_draws_it(StreamChain.LinkId link, string rowName)
    {
        var row = Enum.Parse<StreamPageLayout.Row>(rowName);
        Assert.Equal(row, StreamPageLayout.RowForLink(link));

        // The same row Rows puts that link's light in (HeatCaller folds into Drivers' phones).
        var chain = Enum.GetValues<StreamChain.LinkId>()
            .Select(l => new StreamChain.Status(l, l.ToString(), l == link ? StreamChain.Light.Red : StreamChain.Light.Green, l == link ? "this one" : "fine"))
            .ToList();
        var rows = StreamPageLayout.Rows(chain, new StreamPageLayout.GraphicsFacts(true, true, string.Empty, true, 0, 0));
        Assert.Equal(row, rows.Single(r => r.Words == "this one").Row);
    }

    [Fact]
    public void A_click_on_a_light_or_its_caption_names_that_light()
    {
        using var path = new SignalPathControl { Width = 1200 };
        var chain = Enum.GetValues<StreamChain.LinkId>()
            .Select(l => new StreamChain.Status(l, l.ToString(), StreamChain.Light.Green, "fine"))
            .ToList();
        path.Show(chain);
        var clicked = new List<StreamChain.LinkId>();
        path.LinkClicked += clicked.Add;

        // Six across: the middle of each sixth is that light.
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(chain[i].Link, path.LinkAt(new Point(1200 / 6 * i + 100, path.Height / 2)));
        }

        Assert.Null(path.LinkAt(new Point(600, path.Height + 20)));
    }

    [Fact]
    public void Nothing_to_click_before_the_lights_are_drawn()
    {
        using var path = new SignalPathControl { Width = 1200 };
        Assert.Null(path.LinkAt(new Point(100, 10)));
    }
}
