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
    private static readonly StreamAlert.Alert Camera = new(StreamChain.Light.Red, "Stream · Camera and OBS: The camera isn't plugged in.");
    private static readonly StreamAlert.Alert Upload = new(StreamChain.Light.Red, "Stream · OBS to YouTube: OBS lost YouTube.");

    [Fact]
    public void Dismiss_hides_the_problem_seen_while_it_says_the_same()
    {
        var dismissed = StreamAlert.KeepDismissed(Camera, Camera);
        Assert.Equal(Camera, dismissed);
        Assert.Null(StreamAlert.Showing(Camera, dismissed));
    }

    [Fact]
    public void A_different_problem_shows_through_a_dismiss()
    {
        var dismissed = StreamAlert.KeepDismissed(Upload, Camera);
        Assert.Null(dismissed);
        Assert.Equal(Upload, StreamAlert.Showing(Upload, dismissed));
    }

    [Fact]
    public void The_same_words_on_another_light_show_again()
    {
        var amber = Camera with { Light = StreamChain.Light.Amber };
        Assert.Null(StreamAlert.KeepDismissed(amber, Camera));
        Assert.Equal(amber, StreamAlert.Showing(amber, null));
    }

    [Fact]
    public void A_dismissed_problem_back_after_it_cleared_shows_again()
    {
        // Cleared: nothing is kept.
        var dismissed = StreamAlert.KeepDismissed(null, Camera);
        Assert.Null(dismissed);

        // Back: it shows.
        dismissed = StreamAlert.KeepDismissed(Camera, dismissed);
        Assert.Equal(Camera, StreamAlert.Showing(Camera, dismissed));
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
