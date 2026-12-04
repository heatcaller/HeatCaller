using HeatCaller;
using Xunit;

namespace HeatCaller.Tests;

/// <summary>
/// The temporary Start the setup again button (3 Dec 2026, Asher: "sign out
/// of everything. this is a tempoary button I want to use to see the
/// onboarding experience"). Remove with the button.
/// </summary>
public sealed class StreamSetupStartAgainTests
{
    [Fact]
    public void Forgetting_the_setup_leaves_nothing_that_ticks_a_step()
    {
        var settings = new AppSettings
        {
            VideoEnabled = true,
            StreamSetupSteps = StreamPageLayout.AllSteps.Select(s => s.ToString()).ToList(),
            StreamTestPassed = true,
            StreamPasteLinks = true,
            YouTubeReusableStreamId = "abc123",
        };

        StreamPageLayout.ForgetSetup(settings);

        Assert.False(settings.VideoEnabled);
        Assert.Empty(settings.StreamSetupSteps);
        Assert.False(settings.StreamTestPassed);
        Assert.False(settings.StreamPasteLinks);
        // Stream reliability phase 1 (3 Dec 2026): the club's stream is kept, so OBS's key stays right.
        Assert.Equal("abc123", settings.YouTubeReusableStreamId);

        // What MainForm feeds the guide from those settings, signed out, with OBS's lights still green.
        var now = new StreamPageLayout.GuideFacts
        {
            VideoOn = settings.VideoEnabled,
            YouTubeChosen = settings.StreamPasteLinks,
            ServerRunning = true,
            Camera = StreamChain.Light.Green,
            Sound = StreamChain.Light.Green,
            Tested = settings.StreamTestPassed,
        };

        var done = StreamPageLayout.Done(settings.StreamSetupSteps, now);
        Assert.Empty(done);
        Assert.Equal(StreamPageLayout.Step.TurnOn, StreamPageLayout.FirstToDo(done));
    }

    [Fact]
    public void The_button_shows_off_air_and_a_press_asks_MainForm()
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                var now = DateTime.UtcNow.AddMinutes(5);
                using var page = new StreamPageControl();
                page.UtcNow = () => now;
                page.InputSource = () => new StreamChain.Input { NowUtc = now };
                page.FactsSource = () => new StreamPageControl.PageFacts();

                foreach (var row in StreamPageLayout.AllRows)
                {
                    page.HostRow(row, new Label { Text = row.ToString() });
                }

                page.HostGraphics(new Label());
                page.HostCamera(new Panel(), new Label());
                page.Finish();

                Assert.True(page.StartAgainShown);

                var asked = 0;
                page.StartAgainRequested += () => asked++;
                page.PressStartAgain();
                Assert.Equal(1, asked);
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

    [Fact]
    public void MainForm_forgets_then_signs_out_and_refuses_while_anything_streams()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.StreamPage.cs"));
        var at = source.IndexOf("private void OnStreamStartAgain()", StringComparison.Ordinal);
        Assert.True(at >= 0);
        var body = source[at..source.IndexOf("private void OnStreamMain(", at, StringComparison.Ordinal)];

        // Lookback: OBS streaming by itself counts as live, not only YouTube being busy.
        Assert.Contains("if (_streamMainRunning || YouTubeBusy() || _streamTonight?.Live == true || _obsLink?.Status.Streaming == true)", body, StringComparison.Ordinal);

        // Lookback: forgotten first, so a failed sign-out still leaves the guide at step 1.
        var forget = body.IndexOf("StreamPageLayout.ForgetSetup(_settings);", StringComparison.Ordinal);
        var signOut = body.IndexOf("StreamRun(null, SignOutOfYouTubeAsync);", StringComparison.Ordinal);
        Assert.True(forget >= 0 && signOut > forget);
        Assert.Contains("_settings.Save();", body, StringComparison.Ordinal);

        // Lookback: this session's passed test would tick step 6 again a second later.
        Assert.Contains("_streamFlow?.ForgetTest();", body, StringComparison.Ordinal);
        Assert.Contains("_streamEndedWords = string.Empty;", body, StringComparison.Ordinal);
        Assert.Contains("_streamPage?.SetUpForgotten();", body, StringComparison.Ordinal);
    }

    [Fact]
    public void Forgetting_the_test_clears_when_it_passed()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "StreamNightFlow.cs"));
        Assert.Contains("public void ForgetTest() => TestedUtc = null;", source, StringComparison.Ordinal);

        // And the page's facts only set StreamTestPassed from TestedUtc, so a cleared one stays cleared.
        var facts = File.ReadAllText(Path.Combine(RepoRoot(), "HeatCaller", "HeatCaller", "MainForm.StreamPage.cs"));
        Assert.Contains("if (StreamPageLayout.CountsAsTested(_streamFlow?.TestedUtc is not null,", facts, StringComparison.Ordinal);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "check.cmd")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find the repo root");
    }
}
