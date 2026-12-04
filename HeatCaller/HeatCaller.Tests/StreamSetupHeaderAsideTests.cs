using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// The header steps aside during setup (3 Dec 2026, Asher, of "Race video
/// is off" and Turn it on above Set up streaming: "doubling up is
/// confusing"). The guide has the step's own button; the header's line and
/// main button come back once the setup is done, and while live.
/// </summary>
public sealed class StreamSetupHeaderAsideTests
{
    [Fact]
    public void The_rules()
    {
        Assert.True(StreamPageLayout.HeaderStepsAside(setUpMode: true, live: false));
        Assert.False(StreamPageLayout.HeaderStepsAside(setUpMode: true, live: true));
        Assert.False(StreamPageLayout.HeaderStepsAside(setUpMode: false, live: false));

        // Before: the guide hid "Turn it on" because the header said it.
        Assert.True(StreamPageLayout.GuideDoShown("Turn it on", hasWork: true, headerAside: true, mainText: "Turn it on"));
        Assert.False(StreamPageLayout.GuideDoShown("Turn it on", hasWork: true, headerAside: false, mainText: "Turn it on"));
        Assert.False(StreamPageLayout.GuideDoShown(string.Empty, hasWork: true, headerAside: true, mainText: "Go live"));

        var goLive = new StreamPageLayout.MainButton("Go live", StreamPageLayout.MainAction.GoLive);
        Assert.True(StreamPageLayout.GoLiveShownBeside(true, false, goLive, headerAside: true));
        Assert.False(StreamPageLayout.GoLiveShownBeside(true, false, goLive, headerAside: false));
        Assert.False(StreamPageLayout.GoLiveShownBeside(false, false, goLive, headerAside: true));

        // Be right back is left out during setup; the other scenes stay.
        Assert.False(StreamPageLayout.SceneButtonShown(ObsSetupPlan.BeRightBack, headerAside: true));
        Assert.True(StreamPageLayout.SceneButtonShown(ObsSetupPlan.BeRightBack, headerAside: false));
        Assert.True(StreamPageLayout.SceneButtonShown(ObsSetupPlan.StartingSoon, headerAside: true));
        Assert.True(StreamPageLayout.SceneButtonShown(ObsSetupPlan.Racing, headerAside: true));
    }

    [Fact]
    public void Race_video_off_the_guide_has_Turn_it_on_and_the_header_has_neither()
    {
        OnPage(page =>
        {
            var (line, main, _) = page.HeaderLook;
            Assert.False(line);
            Assert.False(main);
            Assert.False(page.SceneShown(ObsSetupPlan.BeRightBack));
            Assert.True(page.SceneShown(ObsSetupPlan.Racing));

            var (shown, text, enabled) = page.GuideDoLook;
            Assert.True(shown);
            Assert.Equal("Turn it on", text);
            Assert.True(enabled);

            StreamPageLayout.MainButton? asked = null;
            page.MainRequested += b => asked = b;
            page.PressGuideDo();
            Assert.Equal(StreamPageLayout.MainAction.TurnOn, asked?.Action);
        }, now => new StreamChain.Input { NowUtc = now }, () => new StreamPageControl.PageFacts());
    }

    [Fact]
    public void Set_up_the_header_is_back()
    {
        OnPage(page =>
        {
            var (line, main, _) = page.HeaderLook;
            Assert.True(line);
            Assert.True(main);
            Assert.True(page.SceneShown(ObsSetupPlan.BeRightBack));
        }, Ready, () => new StreamPageControl.PageFacts
        {
            SavedSteps = StreamPageLayout.AllSteps.Select(s => s.ToString()).ToList(),
            YouTubeChosen = true,
            Tested = true,
        });
    }

    [Fact]
    public void Step_six_is_the_guides_Test_the_stream_and_not_the_headers()
    {
        OnPage(page =>
        {
            var (shown, text, _) = page.GuideDoLook;
            Assert.True(shown);
            Assert.Equal("Test the stream", text);
            Assert.False(page.HeaderLook.Test);

            var asked = 0;
            page.TestRequested += () => asked++;
            page.PressGuideDo();
            Assert.Equal(1, asked);
        }, Ready, () => new StreamPageControl.PageFacts
        {
            // Five done, the test still to do: the guide is on step 6.
            SavedSteps = StreamPageLayout.AllSteps.Where(s => s != StreamPageLayout.Step.Test).Select(s => s.ToString()).ToList(),
            YouTubeChosen = true,
        });
    }

    // WHY (3 Dec 2026, stream reliability final lookback): with every header
    // button stepped aside, the empty row still showed, squeezed to no height
    // (LayoutTests.EveryPageFitsAtEverySize). It hides with nothing in it.
    [Fact]
    public void Final_lookback_the_empty_header_row_hides_during_setup()
    {
        Assert.False(StreamPageControl.HeaderButtonsShown(new[] { false, false, false }));
        Assert.True(StreamPageControl.HeaderButtonsShown(new[] { false, true }));

        OnPage(page => Assert.False(page.HeaderButtonsLook), now => new StreamChain.Input { NowUtc = now }, () => new StreamPageControl.PageFacts());
    }

    [Fact]
    public void Final_lookback_the_header_row_is_back_once_set_up()
    {
        OnPage(page => Assert.True(page.HeaderButtonsLook), Ready, () => new StreamPageControl.PageFacts
        {
            SavedSteps = StreamPageLayout.AllSteps.Select(s => s.ToString()).ToList(),
            YouTubeChosen = true,
            Tested = true,
        });
    }

    private static StreamChain.Input Ready(DateTime now) => new()
    {
        NowUtc = now,
        VideoOn = true,
        Obs = StreamChain.ObsState.Connected,
        ObsHost = "localhost",
        ObsOnThisPc = true,
        ObsRunningHere = true,
        ObsInstalledHere = true,
        ObsVersion = "32.0.2",
        ObsSetUp = true,
        CameraName = "Elgato Facecam 4K",
        WebServerRunning = true,
        StreamMixOn = true,
        SignedInToYouTube = true,
        PublishingOn = true,
    };

    private static void OnPage(Action<StreamPageControl> act, Func<DateTime, StreamChain.Input> input, Func<StreamPageControl.PageFacts> facts)
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                var now = DateTime.UtcNow.AddMinutes(5);
                using var page = new StreamPageControl();
                page.UtcNow = () => now;
                page.InputSource = () => input(now);
                page.FactsSource = facts;

                foreach (var row in StreamPageLayout.AllRows)
                {
                    page.HostRow(row, new Label { Text = row.ToString() });
                }

                page.HostGraphics(new Label());
                page.HostCamera(new Panel(), new Label());
                page.Finish();
                act(page);
            }
            catch (Exception e)
            {
                failed = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failed is not null)
        {
            throw new Xunit.Sdk.XunitException(failed.ToString());
        }
    }
}
